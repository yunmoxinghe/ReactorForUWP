# 无人值守跑「命令宿主探针」（TestShell 菜单第 26 项，W3.4 那一族的<b>第四档</b>验收）。
#
# 【四条脚本各证一层，读数不许互借】
#   diag-run.ps1            —— 压测页，等 ReactorRuns/<runId>/summary.json（只有 FactoryProbePage 写）。
#   diag-env-hooks.ps1      —— 环境钩子 + 窗口宿主层，等 env-hooks.ndjson 的 autopilot_done。
#   diag-frame-nav.ps1      —— 裸平台 Frame，量"UWP 能导航到什么"，里面有预期把进程打死的那几发。
#   diag-frame-interop.ps1  —— 接好之后的 Frame / 反向嵌入那三族。
#   本脚本                  —— 命令宿主（CommandHost）：<b>唯一一条要从外面投键的脚本</b>。
#
# 【为什么必须从外面投键】KeyboardAccelerator 的 Invoked 是平台在"这个窗口收到这条按键"
# 之后才发的。应用侧能自己改焦点（FocusToken），但没有任何合法途径给自己注入一次
# 组合键——调 Focus 再指望回调自己响是假的绿。所以这一条脚本比另外四条多两件事：
# 前台化那个窗口 + SendInput 投 Ctrl+S / Ctrl+T。页面与脚本用两个 json 握手：
# 页面写 LocalState\ch-request.json（第几步、投哪一弦），脚本投完键写 ch-reply.json
# （同号 + 前台成没成 + SendInput 返回几条）。用握手而不是固定 sleep：脚本快慢随负载变，
# 写死等待会把"键还没投进来"读成"被咽掉了"——那正是本量具最怕的假阴性。
#
# 【红线在判什么】七步各一条主判据（焦点在里/在外的三档 + 禁用那一档 + 换命令闭包那一档
# + 换快捷键定义那一档 + 内层不再声明这一弦那一档），另有四条"量具自检"红线：
# R0 七发键都要真被系统收下（投不进来时所有 delta 都读不得）；
# R11 每一步的焦点都要真落到请求的那个候选上（焦点没落位，其它结论全部作废）；
# R13 宿主 Grid 上的快捷键实例号跨重渲染必须不变、只在换定义那一步变（否则"复用换槽"
# 这个我们相对官方的偏离就是纸上的）；R14 两条焦点读数（无参 / 拿 XamlRoot 问）要一致
# ——不一致意味着库里"根为空退到窗口级"那一支真会读到别的根，那是设计缺陷不是量具噪声。
#
# 【为什么这一族绝不允许崩】不涉及导航，纯挂一棵树 + 投键。进程中途死了只能解释成
# "接线有 bug"，不是"预期内的取证"（与 diag-frame-nav.ps1 的分工差别就在这一条）。
#
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File .\diag-command-host.ps1 [-NoBuild] [-WaitSec 180] [-ForegroundWaitSec 4]
#   -ForegroundWaitSec 每一步最多花多少秒抢前台（默认 4）。本机实测：ClashUWP 占着前台时
#   前三道（SetForegroundWindow / AttachThreadInput / SwitchToThisWindow）连试 4 秒都不成，
#   第四道（把自己那扇窗口最小化再恢复）成了；再抢不动时唯一的办法是<b>人工点一下 UwpApp
#   那扇窗口</b>——那时把这一条调到 60~120 秒等人点。细节记在 ForceForeground 上面那段。
# 退出码：0 完整一轮且红线全过；1 没跑成（没证据/进程死了/没接到请求）；2 跑完了但红线有 FAIL。
param([switch]$NoBuild, [int]$WaitSec = 180, [int]$ForegroundWaitSec = 4)
$ErrorActionPreference = 'Continue'
$proj = 'D:\fluentapps\repos\test\ReactorForUWP\UwpApp\UwpApp.csproj'
$base = 'D:\fluentapps\repos\test\ReactorForUWP\UwpApp\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64'
$identity = '996f8761-686b-4dd5-b261-7301ef0e55a5'   # Package.appxmanifest / Identity Name
$evidenceName = 'command-host.ndjson'
$switchName = 'command-host-autopilot.txt'

# 1) 构建。--no-restore：包资产齐（obj/project.assets.json 在），不要为验证去碰网络。
if (-not $NoBuild) {
  $build = dotnet build $proj -p:Platform=x64 --no-restore 2>&1
  if ($LASTEXITCODE -ne 0) {
    "=== BUILD FAILED ==="
    $build | Select-String -Pattern 'error' | Select-Object -First 15
    exit 1
  }
  $build | Select-String -Pattern '警告|错误|已成功' | Select-Object -Last 3
}

# 2) 定位包。
$appx = Get-AppxPackage -Name $identity -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $appx) {
  "=== 未安装 $identity：先在 VS 里部署一次（F5 或右键部署），再重跑本脚本 ==="
  exit 1
}
"package    = $($appx.PackageFamilyName)"
if ($appx.Status -ne 'Ok') { "=== 包状态异常：$($appx.Status) ===" ; exit 1 }

$pkgDir = Join-Path $env:LOCALAPPDATA ("Packages\" + $appx.PackageFamilyName)
$localState = Join-Path $pkgDir 'LocalState'
if (-not (Test-Path $localState)) { New-Item -ItemType Directory -Force -Path $localState | Out-Null }
$evidence = Join-Path $localState $evidenceName
$request = Join-Path $localState 'ch-request.json'
$reply = Join-Path $localState 'ch-reply.json'

# 3) 杀旧进程 + 同步产物。库 DLL 是 ProjectReference 的产物，改框架代码必须一起换。
Get-Process -Name UwpApp -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 1
foreach ($f in 'UwpApp.dll', 'UwpApp.exe', 'Reactor.uwp.dll', 'Reactor.Uwp.Native.dll') {
  $src = Join-Path $base $f
  if (Test-Path $src) { Copy-Item $src (Join-Path $appx.InstallLocation $f) -Force }
  else { "=== 缺 $f，本轮没同步它 ===" }
}

# 4) 冷启动落在第 26 页；写自动驾驶开关；把上轮证据与握手文件挪走/清掉。
Set-Content -Path (Join-Path $localState 'probe-mode.txt') -Value '26' -Encoding ASCII
Set-Content -Path (Join-Path $localState $switchName) -Value 'run' -Encoding ASCII
if (Test-Path $evidence) { Move-Item $evidence (Join-Path $localState 'command-host.prev.ndjson') -Force }
Remove-Item $request -Force -ErrorAction SilentlyContinue
Remove-Item $reply -Force -ErrorAction SilentlyContinue

# 5) 投键与前台化的那份 P/Invoke。
#    【为什么不用 tools/uia 那套】那一套量的是"控件的 UIA 属性对不对"，它发不了组合键；
#    KeyboardAccelerator 只认"窗口真收到了这条按键"，所以必须走 SendInput。
#    【为什么不用 python】本机没有可用的 python（WindowsApps 空壳，退出码 49），
#    脚本一律 PowerShell。
$sender = @'
public static class ReactorKeySender
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    public struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public System.IntPtr dwExtraInfo;
    }

    // 【这条坑必须留着，改脚本的人不能再踩一次】联合体里只放 KEYBDINPUT 时
    // Marshal.SizeOf(typeof(INPUT)) = 32，而原生 INPUT 的大小由**最大的那个成员**
    // MOUSEINPUT 决定 = 40。SendInput 的 cbSize 传 32 会**一条都不投**：返回 0，
    // GetLastError = 87（ERROR_INVALID_PARAMETER）。它对量具是最坏的一种错——
    // "一条都没投进来"在证据里长得和"这一弦被咽掉了"一模一样。
    // 所以这里按原生形状把三个成员都摆出来，cbSize 一律取 Marshal.SizeOf，
    // 并把 cbSize 与返回值两列都落进证据（R0 钉的就是这两列，读数以真跑为准）。
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    public struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public System.IntPtr dwExtraInfo;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    public struct HARDWAREINPUT
    {
        public uint msg;
        public ushort paramL;
        public ushort paramH;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
    public struct InputUnion
    {
        [System.Runtime.InteropServices.FieldOffset(0)] public MOUSEINPUT mi;
        [System.Runtime.InteropServices.FieldOffset(0)] public KEYBDINPUT ki;
        [System.Runtime.InteropServices.FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    public struct INPUT
    {
        public uint type;
        public InputUnion u;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(System.IntPtr hWnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern System.IntPtr GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(System.IntPtr hWnd, int nCmdShow);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool BringWindowToTop(System.IntPtr hWnd);

    // 【只声明一份，且用 out uint】这里不能有 (IntPtr) 与 (out uint) 两份同名 DllImport：
    // 编译器把 (hWnd, 0) 那一发绑到 IntPtr 重载上时，out uint 那份就成了死码，
    // 反过来 (out pid) 那一发直接编不过（本轮第一次跑就卡在这一句）。
    // 所以统一走 out uint，调用点各备一个哑变量——传 IntPtr.Zero 那条"不要 pid"的写法在这里用不了。
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(System.IntPtr hWnd, out uint lpdwProcessId);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    // ── 找句柄：UWP 包应用的窗口拓扑与 Win32 程序不一样（以下三条都是本轮真机现读）──────
    //
    // 【一、Get-Process 的 MainWindowHandle 对它恒 0】本进程在 EnumWindows 那张"顶层窗口"表里
    //     只有两只 vis=False、rect=0 的输入法窗口（cls=MSCTFIME UI / IME）。拿 0 去
    //     SetForegroundWindow 恒假 ⇒ 每一步都读成"没抢到前台所以不投"，七步 delta 全空，
    //     在证据里长得和"整套作用域判据在工作"一模一样。所以这条路必须自己实现。
    // 【二、应用真正的窗口不是顶层窗口】现读：本进程的 UI 根是一只
    //     cls=Windows.UI.Core.CoreWindow、pid=本应用 的窗口，但它是**框架窗口的子窗口**，
    //     EnumWindows（只走顶层）永远扫不到它——所以这里对每个顶层窗口再走一遍
    //     EnumChildWindows。跨进程子窗口枚举是允许的，pid 一问就分明。
    // 【三、能被前台化的那只不属于本应用】CoreWindow 的 GA_ROOT 是
    //     cls=ApplicationFrameWindow、pid=ApplicationFrameHost.exe 的框架窗口，
    //     标题带应用名；现读前台窗口登记的就是它。所以 SetForegroundWindow 要拿 root 去调，
    //     而"按键是不是真落进本应用"这条判据也必须按 root 比，
    //     按"前台句柄 == CoreWindow"去判是恒假的。
    private delegate bool EnumWindowsProc(System.IntPtr hWnd, System.IntPtr lParam);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.I1)]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, System.IntPtr lParam);

    // 同一个委托类型：EnumChildWindows 的回调形状与 EnumWindows 一致（HWND, LPARAM）-> BOOL。
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.I1)]
    private static extern bool EnumChildWindows(System.IntPtr hWndParent, EnumWindowsProc lpEnumFunc, System.IntPtr lParam);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetClassNameW(System.IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern System.IntPtr GetAncestor(System.IntPtr hWnd, uint flags);

    // ── 抢前台的第二、第三、第四道（实测：光靠 SetForegroundWindow + AttachThreadInput 抢不动）──
    //
    // 现读：另一个 UWP（pid 属 ClashUWP）占着前台时，上面那两招连试 4 秒全失败，
    // 七发一条都没投进来。系统那条前台锁是给"外面这个进程"设的，本应用自己
    // CoreWindow.Activate() 也没把窗口抬起来（自激活=true 只说明没抛，不说明抬起来了）。
    // 所以这里补两道，都不碰别人的窗口、只动自己那一 root：
    //   · SwitchToThisWindow —— 就是 Alt+Tab 走的那条路，不受那条前台锁限制；
    //   · LockSetForegroundWindow(LSFW_UNLOCK=2) —— 解开上一个进程给自己上的锁，
    //     有些程序会显式锁住前台（不锁时这句是空操作，不报错也不影响别的程序）。
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern void SwitchToThisWindow(System.IntPtr hWnd, bool fAltTab);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool LockSetForegroundWindow(uint uLSfwFlags);

    // 委托必须存到静态字段：枚举是同步调用，但 GC 不守 C# 的规则，
    // 只作为局部变量传进去的委托可能在枚举还没走完时就被回收（那发直接是
    // ExecutionEngineException，而不是任何可读的错误）。
    private static EnumWindowsProc _keepAliveOuter;
    private static EnumWindowsProc _keepAliveInner;

    /// 找到就填这里，日志与"前台判据"都读它：core 的 GA_ROOT（那只框架窗口）。
    public static System.IntPtr lastRoot = System.IntPtr.Zero;
    public static string lastReport = "(还没找过)";

    /// <summary>这一轮前台是靠哪一招拿到的（三道都不成立时留空）。没这一列，下一轮只能猜是哪道起的作用。</summary>
    public static string lastLever = "(没抢到)";

    /// 在本应用（<paramref name="targetPid">）的窗口里找 UI 根：CoreWindow。
    public static System.IntPtr FindAppWindow(uint targetPid)
    {
        System.IntPtr core = System.IntPtr.Zero;
        lastRoot = System.IntPtr.Zero;
        _keepAliveInner = delegate(System.IntPtr kid, System.IntPtr innerLParam)
        {
            uint pid = 0;
            GetWindowThreadProcessId(kid, out pid);
            if (pid != targetPid) { return true; }
            System.Text.StringBuilder name = new System.Text.StringBuilder(256);
            GetClassNameW(kid, name, 256);
            if (name.ToString() != "Windows.UI.Core.CoreWindow") { return true; }
            core = kid;
            return false;
        };
        _keepAliveOuter = delegate(System.IntPtr top, System.IntPtr outerLParam)
        {
            if (core != System.IntPtr.Zero) { return false; }
            EnumChildWindows(top, _keepAliveInner, System.IntPtr.Zero);
            return core == System.IntPtr.Zero;
        };
        EnumWindows(_keepAliveOuter, System.IntPtr.Zero);
        if (core != System.IntPtr.Zero)
        {
            lastRoot = GetAncestor(core, 3);   // GA_ROOT：能被前台化的那只
        }
        lastReport = "core=" + core + " root=" + lastRoot;
        return core;
    }

    public static uint lastError = 0;
    public static int cbSizeUsed = 0;

    private static INPUT Key(ushort vk, bool up)
    {
        INPUT i = new INPUT();
        i.type = 1;                       // INPUT_KEYBOARD
        i.u.ki = new KEYBDINPUT();
        i.u.ki.wVk = vk;
        i.u.ki.wScan = 0;
        i.u.ki.dwFlags = up ? 2u : 0u;    // KEYEVENTF_KEYUP
        i.u.ki.time = 0;
        i.u.ki.dwExtraInfo = System.IntPtr.Zero;
        return i;
    }

    /// 投一条 Ctrl+<字母>。返回 SendInput 真正投递的事件数（4 = 全成）。
    public static uint SendCtrlLetter(char letter)
    {
        ushort vk = (ushort)System.Char.ToUpper(letter);
        INPUT[] inputs = new INPUT[4];
        inputs[0] = Key(0x11, false);     // VK_CONTROL down
        inputs[1] = Key(vk, false);
        inputs[2] = Key(vk, true);
        inputs[3] = Key(0x11, true);
        cbSizeUsed = System.Runtime.InteropServices.Marshal.SizeOf(typeof(INPUT));
        uint n = SendInput((uint)inputs.Length, inputs, cbSizeUsed);
        lastError = (uint)System.Runtime.InteropServices.Marshal.GetLastWin32Error();
        return n;
    }

    /// 把本应用弄到前台，返回"投键前这条按键是不是真的落进本应用"。
    /// 【参数是 CoreWindow，动作打在它的 GA_ROOT 上】理由见 FindAppWindow 上面那三条现读：
    /// 前台化只能对框架窗口调，而 CoreWindow 不是顶层窗口。
    /// 【判据按 root 比，不按 CoreWindow 句柄比】现读：前台登记的正是那只框架窗口，
    /// 拿"前台句柄 == CoreWindow"去判是恒假的，于是七发全读成"没抢到前台"——假阴性。
    /// 【为什么要重试到超时】前台锁（SetForegroundWindow 会被系统挡回去）是<b>间歇</b>的：
    /// 同一份脚本、同一台机器，上一轮七发全在前台，这一轮七发全没抢到——
    /// 一次性判据会把它读成"这条按键没投进来所以谁都没执行"，那是假阴性。
    /// 所以这里循环试：先直接抢，抢不到就 AttachThreadInput 借前台线程的输入队列再抢，
    /// 再不成走 SwitchToThisWindow（Alt+Tab 那条路），最后把自己那扇窗口最小化再恢复。
    /// <b>投键只在返回 true 之后发生，且只投一次</b>，
    /// 所以重试不会把某一步的 delta 加成 2。
    /// 【实测哪一道起作用】收口那一轮（它前面连着两轮都被 ClashUWP 占着前台、七发全没投）：
    /// 第 1 步前三道全不成、靠<b>第四道</b>拿到前台（读数 lever=Minimize+Restore），第 2 步起
    /// 回到<b>第一道</b>（lever=SetForegroundWindow）就够用了——窗口一旦在自己手里，系统不再挡。
    /// 反过来说：别的程序占着前台时四道都可能不成，那种轮子只能人工点一下 UwpApp
    /// （把 -ForegroundWaitSec 调大等人点），<b>绝不能把"没投进键"那一轮读成结论</b>。
    public static string lastForeInfo = "(还没抢过)";

    public static bool ForceForeground(System.IntPtr core)
    {
        return ForceForeground(core, 4000);
    }

    public static bool ForceForeground(System.IntPtr core, int timeoutMs)
    {
        if (core == System.IntPtr.Zero)
        {
            lastForeInfo = "core=0（没找到本应用的 CoreWindow）";
            return false;
        }
        System.IntPtr root = GetAncestor(core, 3);   // GA_ROOT
        if (root == System.IntPtr.Zero) { root = core; }
        lastRoot = root;

        int spent = 0;
        lastLever = "(四道都没抢到)";         // 每次进来先清，免得读到上一发那一招的名字
        LockSetForegroundWindow(2);          // LSFW_UNLOCK：解掉别人给本机上的前台锁
        while (spent < timeoutMs)
        {
            ShowWindow(root, 9);              // SW_RESTORE
            SetForegroundWindow(root);
            if (IsForeRoot(root)) { lastLever = "SetForegroundWindow"; return Report(root, true); }

            uint ignored = 0;
            uint fore = GetWindowThreadProcessId(GetForegroundWindow(), out ignored);
            uint here = GetCurrentThreadId();
            if (fore != 0 && fore != here)
            {
                AttachThreadInput(here, fore, true);
                BringWindowToTop(root);
                SetForegroundWindow(root);
                AttachThreadInput(here, fore, false);
                if (IsForeRoot(root)) { lastLever = "AttachThreadInput"; return Report(root, true); }
            }

            // 前两道都不成立时才走 Alt+Tab 那条路（它会把焦点交还给本应用的窗口，
            // 但不会往任何别的窗口按键——投键那一步另有闸门）。
            SwitchToThisWindow(root, true);
            if (IsForeRoot(root)) { lastLever = "SwitchToThisWindow"; return Report(root, true); }

            // 第四道：把<b>自己</b>那扇窗口最小化再恢复。前台窗口消失时 shell 会另挑一扇当
            // 前台，恢复之后常常就轮到我们——这一道只动自己那扇窗口，不碰占着前台的那只
            // （本机实测：ClashUWP 占前台时，前三道连试 4 秒全失败，句柄与 cbSize 都对）。
            ShowWindow(root, 6);              // SW_MINIMIZE
            System.Threading.Thread.Sleep(160);
            ShowWindow(root, 9);              // SW_RESTORE
            SetForegroundWindow(root);
            if (IsForeRoot(root)) { lastLever = "Minimize+Restore"; return Report(root, true); }

            System.Threading.Thread.Sleep(120);
            spent += 120;
        }
        Report(root, false);
        return false;
    }

    /// 把"到底谁在前台"留一行读数：抢失败时不记这一列，下一轮只能靠猜。
    private static bool Report(System.IntPtr root, bool ok)
    {
        System.IntPtr fore = GetForegroundWindow();
        uint pid = 0;
        GetWindowThreadProcessId(fore, out pid);
        System.Text.StringBuilder name = new System.Text.StringBuilder(256);
        GetClassNameW(fore, name, 256);
        lastForeInfo = "lever=" + lastLever + " root=" + root + " fore=" + fore + " forePid=" + pid
                       + " foreCls=" + name.ToString() + " ok=" + ok;
        return ok;
    }

    private static bool IsForeRoot(System.IntPtr root)
    {
        System.IntPtr fore = GetForegroundWindow();
        if (fore == System.IntPtr.Zero) { return false; }
        if (fore == root) { return true; }
        return GetAncestor(fore, 3) == root;
    }

    /// <summary>投键前最后一眼：本应用的 root 还在不在前台（抢到不等于还在手）。</summary>
    public static bool StillForeground(System.IntPtr core)
    {
        if (core == System.IntPtr.Zero) { return false; }
        System.IntPtr root = GetAncestor(core, 3);
        if (root == System.IntPtr.Zero) { root = core; }
        return IsForeRoot(root);
    }
}
'@
Add-Type -TypeDefinition $sender

# 6) 启动，然后一边应答请求一边等 probe_done。
Start-Process "shell:AppsFolder\$($appx.PackageFamilyName)!App"
$deadline = (Get-Date).AddSeconds($WaitSec)
$done = $false
$answered = 0
$injectLog = @()

function Read-Sharing($path) {
  try { return [System.IO.File]::ReadAllText($path) } catch { return $null }
}

while ((Get-Date) -lt $deadline) {
  Start-Sleep -Milliseconds 250

  $raw = Read-Sharing $request
  if ($raw) {
    $m = [regex]::Match($raw, '"step":(\d+).*?"key":"([a-z0-9+-]+)"')
    if ($m.Success -and [int]$m.Groups[1].Value -ne $answered) {
      $answered = [int]$m.Groups[1].Value
      $key = $m.Groups[2].Value
      $letter = $key.Split('+')[-1].ToUpper()
      # 句柄按 pid + 类名现找（理由见 FindAppWindow 上面那段：MainWindowHandle 对包应用恒 0）。
      # 每步重新找一次：自动驾驶期间页面不会换窗口，但首发可能在窗口还没建好的那一瞬，
      # 下一步就该找到了——写死一次会把整轮七步全读成"没抢到前台"。
      $app = Get-Process -Name UwpApp -ErrorAction SilentlyContinue |
             Sort-Object StartTime -Descending | Select-Object -First 1
      $pidOfApp = 0
      if ($app) { $pidOfApp = [uint32]$app.Id }
      $hwnd = [ReactorKeySender]::FindAppWindow($pidOfApp)
      $where = [ReactorKeySender]::lastReport
      $fg = [ReactorKeySender]::ForceForeground($hwnd, $ForegroundWaitSec * 1000)
      $foreInfo = [ReactorKeySender]::lastForeInfo
      $sent = 0
      $cb = 0
      $le = 0
      if ($fg) {
        # 【这条闸门是本脚本唯一碰到"别人窗口"的地方，不许省】前台没抢到时绝对不投：
        # 那一发 Ctrl+S 就会落进你此刻正在用的程序里。宁可这一步没有回包（页面那边
        # 记 reply_timeout、红线 R1 红），也不往本机别处按键。
        Start-Sleep -Milliseconds 120
        # 抢到手不等于还在手：这 120ms 里窗口管理器可能把前台还给别的程序。
        # 所以投之前<b>再判一次</b>，这一发才敢落地——宁可这一步空投（R0 红）也不按键给别人。
        if (-not [ReactorKeySender]::StillForeground($hwnd)) {
          $fg = $false
          "=== 第 $answered 步抢到前台后又丢了，这一发键没投 ==="
        } else {
          $sent = [ReactorKeySender]::SendCtrlLetter([char]$letter[0])
          # cbSize 与 lastError 两列都要落：投键是这套量具里唯一一条"外面进来"的路，
          # 它静默失败（返回 0）时长得和"这一弦被咽掉了"一模一样。
          $cb = [ReactorKeySender]::cbSizeUsed
          $le = [ReactorKeySender]::lastError
        }
        $foreInfo = [ReactorKeySender]::lastForeInfo
      }
      if (-not $fg) {
        "=== 第 $answered 步没能把 UwpApp 弄到前台，这一发键没投（不往本机别处按键）：$foreInfo ==="
      }
      $injectLog += "step=$answered key=$key pid=$pidOfApp $where foreground=$fg sendInput=$sent/4 cbSize=$cb lastError=$le 前台读数=$foreInfo"
      $body = '{"step":' + $answered + ',"key":"' + $key + '","foreground":' +
              ("$fg".ToLower()) + ',"sendInput":' + $sent + ',"cbSize":' + $cb +
              ',"lastError":' + $le + ',"hwnd":"' + $hwnd + '","where":"' + $where + '"}'
      $tmp = "$reply.tmp"
      try {
        [System.IO.File]::WriteAllText($tmp, $body)
        Move-Item $tmp $reply -Force
      } catch { "=== 回包写不进去：$($_.Exception.Message)" }
    }
  }

  if (Test-Path $evidence) {
    $lines = @(Get-Content $evidence -ErrorAction SilentlyContinue | Where-Object { $_.Trim() })
    if ($lines -match '"evt":"probe_done"') { $done = $true ; break }
  }
}

$p = Get-Process -Name UwpApp -ErrorAction SilentlyContinue | Sort-Object StartTime -Descending | Select-Object -First 1
$alive = [bool]$p
if ($alive) { "alive pid=$($p.Id) Responding=$($p.Responding)" } else { "EXITED（进程没了）" }
"probe_done = $done"
"应答的请求 = $answered 条"

# 收工前先把自动驾驶开关删掉（顺序有意：崩了也不把开关留在这台机器上）。
Remove-Item (Join-Path $localState $switchName) -ErrorAction SilentlyContinue

if (-not (Test-Path $evidence)) {
  "=== 没有 $evidenceName：页面没挂上、自动驾驶没启动或写盘失败 ==="
  exit 1
}

$lines = @(Get-Content $evidence | Where-Object { $_.Trim() })
"`n=== 投键回执（脚本侧）==="
$injectLog | ForEach-Object { "  $_" }

"`n=== $evidenceName（$($lines.Count) 行）==="
$lines | ForEach-Object { $_ }

$parsed = @($lines | ForEach-Object { try { $_ | ConvertFrom-Json } catch { $null } } | Where-Object { $_ })

# 7) 按事件类型摊开，脚本判据与人眼读的是同一份数。
"`n=== 每步的焦点与回包 ==="
$foc = @($parsed | Where-Object { $_.evt -eq 'focus' })
$foc | ForEach-Object { "  seq=$($_.seq) $($_.detail)" }

"`n=== 命令执行（本量具的主读数）==="
$inv = @($parsed | Where-Object { $_.evt -eq 'invoke' })
$inv | ForEach-Object { "  seq=$($_.seq) $($_.detail)" }

"`n=== 每步结果（增量与宿主现读）==="
$res = @($parsed | Where-Object { $_.evt -eq 'step_result' })
$res | ForEach-Object { "  seq=$($_.seq) $($_.detail)" }

$miss = @($parsed | Where-Object { $_.evt -in @('focus_miss', 'reply_timeout', 'host_grid_missing', 'request_failed', 'focus_read_failed') })
if ($miss.Count) {
  "`n=== 量具自报的异常 ==="
  $miss | ForEach-Object { "  seq=$($_.seq) [$($_.evt)] $($_.detail)" }
}
$doneLine = @($parsed | Where-Object { $_.evt -eq 'probe_done' })
if ($doneLine.Count) { "`nprobe_done: $($doneLine[-1].detail)" }

# 8) 红线。
"`n=== 红线 ==="
$redFail = 0
function Red($name, $ok, $note) {
  if ($ok) { "  PASS $name" }
  else { "  FAIL $name —— $note" ; $script:redFail++ }
}

# 取某一步的增量列（"delta=a+1,b+1" 那一段），没有这一步就返回 null。
function DeltaOf($step) {
  foreach ($l in $res) {
    if ($l.detail -match ('^step=' + $step + ' ')) {
      $d = [regex]::Match($l.detail, 'delta=(.*?) hits=')
      if ($d.Success) { return $d.Groups[1].Value }
    }
  }
  return $null
}

# 取某一步宿主摘要里某只宿主的<b>快捷键实例号</b>（复用还是重建就看它）。
function AccIdOf($step, $hostName) {
  foreach ($l in $res) {
    if ($l.detail -match ('^step=' + $step + ' ')) {
      $h = [regex]::Match($l.detail, ($hostName + '\{[^}]*acc=\[(0x[0-9A-Fa-f]+)'))
      if ($h.Success) { return $h.Groups[1].Value }
    }
  }
  return $null
}

# R0 投出去的七发键都要真被系统收下（SendInput 返回 4 条事件）且投之前窗口在前台。
# 【这条为什么排在最前】投键静默失败在证据里长得和"这一弦被咽掉了"一模一样，
# 而它这轮真的连着歪了两次，两次都不是库、都是量具，记在这里免得改回去：
#   ① 那份 P/Invoke **整段编译不过**（同名 DllImport 只能留一份），于是
#      [ReactorKeySender] 这个类型根本不存在，每一次调用都抛异常被 -ErrorAction Continue 咽掉，
#      前台化返回 $null、sendInput 停在初始值 0——回执里 foreground 那一列是<b>空</b>而不是 False，
#      这一下就是"类型没编出来"的形状（页面那边照样跑完七步、照样 probe_done、进程照样活着）。
#   ② 句柄找错对象：先用 Get-Process 的 MainWindowHandle（对包应用恒 0），
#      改成 EnumWindows 按 pid 挑顶层窗口后又扫不到——CoreWindow 是框架窗口的<b>子</b>窗口。
#      现读的拓扑写在 P/Invoke 那段注释里。这一条歪了时 foreground=False、回执里 where=core=0。
# cbSize 那一发（原生 INPUT 40 字节，联合体只摆 KEYBDINPUT 时 Marshal.SizeOf 给 32 ⇒
# 一条不投、GetLastError=87）是按形状摆全三个成员防的，这两轮<b>还没读到过它歪</b>：
# 现在 sendInput 与 cbSize 两列都落在证据里，歪没歪以真跑读数为准。
# 先钉住"键真的进来了"，后面每一条 delta 才读得出意义。
$badInject = @($injectLog | Where-Object { $_ -notmatch 'sendInput=4/4' -or $_ -notmatch 'foreground=True' })
Red 'R0 七发键全部真被系统收下（sendInput=4 且投之前窗口在前台）' ($injectLog.Count -eq 7 -and $badInject.Count -eq 0) `
  "回执 $($injectLog.Count)/7 条、异常 $($badInject.Count) 条 ⇒ 这一条红就别无解释：键没投进来（P/Invoke 没编出来 / 句柄找错 / cbSize / 前台 / 权限），所有 delta 读不得；先照上面 ① ② 两形状分诊，再谈结论"

# R1 跑完整轮、进程还活着、且没有任何一步等回包超时。这一族不涉及导航，
# 中途死掉只能是接线有 bug；超时则是"外部投键这条路断了"，两种都不许记成环境不稳。
$to = @($parsed | Where-Object { $_.evt -eq 'reply_timeout' })
Red 'R1 完整一轮 + 进程存活 + 七步都接到了投键回执' ($done -and $alive -and $to.Count -eq 0 -and $res.Count -eq 7) `
  "res=$($res.Count)/7 done=$done alive=$alive timeout=$($to.Count) ⇒ 少一步就是有一发键没投进来，'谁都没执行'就会读成'被咽掉'"

# R2 焦点在内层 A、命令启用 ⇒ <b>恰好</b> innerA_v1 执行一次。这一条是整个设计的前提①：
# 快捷键挂在一只 Grid 上、焦点在它的子树里，UWP 会把 Invoked 交回来。
Red 'R2 焦点在内层 A ⇒ 只有 innerA_v1 执行（挂在 Grid 上的快捷键真能收到 Invoked）' ((DeltaOf 1) -eq 'innerA_v1+1') `
  "实际 delta=$(DeltaOf 1) ⇒ 不是 'innerA_v1+1' 就分两种：为空是前提①不成立（本 handler 是死代码，得改投 ScopeOwner 或焦点控件）；带上 outer/canary 是咽事件没生效"

# R3 焦点在内层 B（命令禁用）⇒ <b>谁都不执行</b>：官方 :983-984 的次序是"先置 Handled 再看
# IsEnabled"，于是一条禁用命令照样把这一弦咽掉。
Red 'R3 焦点在禁用的内层 B ⇒ 谁都不执行，但这一弦被咽掉了（禁用仍咽）' ((DeltaOf 2) -eq '-') `
  "实际 delta=$(DeltaOf 2) ⇒ 出现 outer/canary 就是 Handled 的次序写歪了（先判 IsEnabled 后咽），这与官方语义不同形；出现 innerB_disabled 则是 IsEnabled 闸门没起作用"

# R4 焦点在外层专属区（在内层之外）⇒ 只有外层执行。
Red 'R4 焦点只在外层里 ⇒ 只有 outer 执行（内层判据不成立且不抢）' ((DeltaOf 3) -eq 'outer+1') `
  "实际 delta=$(DeltaOf 3) ⇒ 空或带 canary 都说明外层那条链没接通；带 innerA/innerB 就是作用域判据失效"

# R5 控制组：焦点在所有宿主之外 ⇒ 根上那条兜底快捷键执行。
# 【这一条为什么排在这里】它证明"键确实投进来了、而且一路路由到了根也没人截"，
# 于是 R2/R3/R4 里"canary=0"才读得出"被咽掉"，而不是"压根没送到"。
# 【判据为什么写成"只含 canary"而不是"canary+1"】第 4 步实测同一发 Ctrl+S 让 canary
# 响了<b>两次</b>（delta=canary+2）。那是"一次按键响几次"的问题，归 R16 钉；
# 这一条只管"谁响了"，两条分开才读得出各自的结论。
$d4 = DeltaOf 4
Red 'R5 焦点在所有宿主之外 ⇒ 只有根上的兜底 canary 执行（控制组：键真到了）' ($d4 -match '^canary\+\d+$') `
  "实际 delta=$d4 ⇒ 为空或含别的名字就别无解释：要么前台化/SendInput 那一环断了（看上面投键回执的 foreground 与 sendInput 两列），要么宿主在焦外还把事件咽了（我们的判据在撒谎）"

# R6 只换命令闭包、不换快捷键定义 ⇒ 执行的是新闭包，且宿主上的原生快捷键对象<b>没换</b>。
# 这一条量的是<b>我们相对官方的那一处偏离</b>（官方 clear+re-add，我们换槽），
# 静态哨兵只能钉"代码是这么写的"，只有真机能证"换了槽之后按下去执行的是新那份"。
$a4 = AccIdOf 4 'hostA'
$a5 = AccIdOf 5 'hostA'
Red 'R6 换闭包不换定义 ⇒ 执行 innerA_v2 且宿主 A 的原生快捷键对象是同一只' (((DeltaOf 5) -eq 'innerA_v2+1') -and $a4 -and ($a4 -eq $a5)) `
  "实际 delta=$(DeltaOf 5) accId step4=$a4 step5=$a5 ⇒ 实例号变了说明走的是拆了重建（换槽那条分支没跑成），行为照样对但偏离没落地；v1 还在涨说明槽没换"

# R7 换快捷键定义 ⇒ Ctrl+T 执行 v3、原生对象换新实例，且兜底那条 Ctrl+T 没响（照咽）。
$a6 = AccIdOf 6 'hostA'
Red 'R7 换定义 ⇒ Ctrl+T 执行 innerA_v3 且宿主 A 的原生快捷键对象换新' (((DeltaOf 6) -eq 'innerA_v3+1') -and $a6 -and ($a6 -ne $a5)) `
  "实际 delta=$(DeltaOf 6) accId step5=$a5 step6=$a6 ⇒ 实例号没变就是 SameDefinitions 判据把换了定义的两条当成同一定义了"

# R8 内层已经不声明 Ctrl+S ⇒ 同一条键要交给链上一位的宿主（外层）。
# 这条与 R2 对照才说明"咽不咽"是按<b>声明</b>发生的，不是按"焦点在哪只 Grid 里"发生的。
Red 'R8 内层不再声明 Ctrl+S ⇒ 外层拿到这一弦（链按声明走，不是按焦点独占）' ((DeltaOf 7) -eq 'outer+1') `
  "实际 delta=$(DeltaOf 7) ⇒ 落到 canary 说明外层没接住（链在中间被截了个空），全空说明重建之后一条都没挂上"

# R9 两条"一次都不该响"的命令。
$innerB = @($inv | Where-Object { $_.detail -match 'name=innerB_disabled' })
$sib = @($inv | Where-Object { $_.detail -match 'name=sibling' })
$innerA1Late = @($inv | Where-Object { $_.detail -match 'name=innerA_v1' -and $_.detail -match 'step=(5|6|7)' })
Red 'R9 禁用的命令一次都没执行（IsEnabled 闸门在工作）' ($innerB.Count -eq 0) `
  "响 $($innerB.Count) 次 ⇒ 官方 :984 那句先置 Handled 再看 IsEnabled 的次序被写反了，禁用命令会真的跑起来"
Red 'R10 兄弟宿主一次都没执行（焦点从没进它的子树）' ($sib.Count -eq 0) `
  "响 $($sib.Count) 次 ⇒ 作用域判据没挡住不相关的宿主，CommandHost 那条 圈在自己子树里 的卖点就是假的"

# R11 量具自检：每一步的焦点都要真落到请求的那个候选上。
$nomatch = @($foc | Where-Object { $_.detail -notmatch 'match=true' })
Red 'R11 七步的焦点全部落到请求的那个候选（焦点没落位则上面所有结论前提不成立）' ($foc.Count -eq 7 -and $nomatch.Count -eq 0) `
  "focus 行=$($foc.Count)/7 没落位=$($nomatch.Count) ⇒ FocusToken 那条路（声明式抢焦点）在真机上没工作，或四只控件里有谁被 Tab 顺序抢了焦点"

# R12 老命令不该在新步骤里复活（换槽之后 v1 不再增长）。
Red 'R12 换槽之后旧闭包 innerA_v1 不再增长' ($innerA1Late.Count -eq 0) `
  "第 5 步之后还响 innerA_v1 ⇒ 委托读的是挂载时捕获的局部变量而不是槽，InputApplier 那套换槽机制在这里没生效"

# R13 宿主实例号跨重渲染稳定：除 hostA 在第 6 步那一次，任何宿主都不该换号。
$hostStable = $true
foreach ($h in @('hostOuter', 'hostB', 'hostSibling')) {
  $ids = @()
  foreach ($s in 1..7) { $ids += (AccIdOf $s $h) }
  $uniq = @($ids | Where-Object { $_ } | Sort-Object -Unique)
  if ($uniq.Count -ne 1) { $hostStable = $false }
}
Red 'R13 三只为"定义从未变过"的宿主，其原生快捷键实例号跨七步恒定（复用没被重建成新对象）' $hostStable `
  "有宿主跨重渲染换了号 ⇒ 每帧都在拆了重建，'定义相同就复用'那条判据在真机上没成立，CommandHostHandler 的 Update 白拆一轮"

# R14 两条焦点读数要一致（库里那条判据有"根为空退到窗口级"那一支，本量具并排读了两条）。
$armDiff = @($foc | Where-Object { $_.detail -notmatch 'same=true' })
Red 'R14 无参焦点读数与拿 XamlRoot 问的那条一致（库里那条双臂判据没有分叉）' ($armDiff.Count -eq 0) `
  "$($armDiff.Count) 步不一致 ⇒ '退到窗口级'那一支会读到别的根，多窗口/岛场景下作用域判据会算错，得改库而不是改量具"

# R15 官方 :959-960 那句"真挂了才压提示串"在 UWP 对象上的落点：四只宿主都该是 Hidden。
# 【计数必须按宿主名圈定】步 7 那一行末尾还挂着 <c>rootAcc=…placement=…</c>（R16 的分诊读数），
# 用"整行里有几个 placement=Hidden"去数会把根那一处也算进去，于是 5≠4 报一条假红。
$lastHosts = ''
foreach ($l in $res) { if ($l.detail -match '^step=7 ') { $lastHosts = $l.detail } }
$hidden = ([regex]::Matches($lastHosts, 'host\w*\{[^}]*placement=Hidden')).Count
Red 'R15 四只宿主的 KeyboardAcceleratorPlacementMode 都读成 Hidden' ($hidden -eq 4) `
  "读到 $hidden/4 只 Hidden ⇒ 那句压提示串的条件写入没落到宿主 Grid 上（悬停宿主里任何控件会闪出组合键提示）"

# R16 一次按键只能响一次。这一条<b>本轮实测歪过、并且已经定案</b>：
# 第 4 步一发 Ctrl+S，canary 连响两次（invoke 两行、相隔 6ms：00:30:26.766 与 .772），根上的现读 rootAcc 读的是
# <c>n=2</c>（一份 Ctrl+S、一份 Ctrl+T，<b>不是</b>两份 Ctrl+S）⇒ 排除"重复添加"。
# 剩下的两种解释靠 <c>accel_probe</c> 分开（探针页绕开本库、在<b>同一只</b>原生对象上
# 直接再挂一条回调）：实测那一发让探针也响了<b>两回</b>，两行都是 <c>handled=False</c>。
# 若是本库重复订阅，探针只会响一回（它只挂了一次）。所以定案是<b>③平台双派发</b>：
# UWP 在没人置 <c>e.Handled</c> 时，会把同一条组合键往同一只原生 KeyboardAccelerator
# 派发两遍。四只 CommandHost 各自置了 Handled、全程每发只 +1，是同一轮里的反向对照。
# 落点：库里那条通用 fluent 路径（<c>InputApplier.Rebind</c>）原先 <c>(_, _) => invoke()</c>
# 从不置 Handled——官方两处同形都置（<c>CompositeLifecycle.cs:983</c>、
# <c>DockingNativeInterop.cs:210-215</c>），已按官方补上，钉它的是无头第廿七道
# <c>AcceleratorHandlerSwallowsTheChord</c>，运行期的凭证是下面那条 R18。
# 这一条红与 CommandHost 无关（宿主们全程 +1），它红的是"fluent KeyboardAccelerator 这条通用路"。
$perStep = @{}
foreach ($l in $inv) {
  $k = [regex]::Match($l.detail, 'step=(\d+) name=(\S+)')
  if ($k.Success) {
    $key2 = $k.Groups[1].Value + '/' + $k.Groups[2].Value
    if (-not $perStep.ContainsKey($key2)) { $perStep[$key2] = 0 }
    $perStep[$key2] = $perStep[$key2] + 1
  }
}
$dup = @($perStep.Keys | Where-Object { $perStep[$_] -gt 1 })
$rootLines = @($res | ForEach-Object { [regex]::Match($_.detail, 'rootAcc=\{?([^ ]* n=\d+)') } | Where-Object { $_.Success })
"  （现读 rootAcc：$($rootLines.Count) 条，样本 $(if ($rootLines.Count) { $rootLines[0].Groups[1].Value } else { '(无)' })）"
Red 'R16 一发按键只让一个名字响一次（不重复添加、不重复订阅）' ($dup.Count -eq 0) `
  "重复的键：$($dup -join ', ') ⇒ 一次 Ctrl+S 让回调响了多次。rootAcc 的 n=2 是 Ctrl+S/Ctrl+T 各一份，不是两份 Ctrl+S；剩下的分诊看 R18（平台双派发 vs 库内重复订阅）"

# R17 根上那条 Ctrl+T 全程没响：第 6 步那一发 Ctrl+T 落在内层 A（它那时声明的就是 Ctrl+T），
# 咽掉了就不该再往根上走。这一条与 R5 配对——R5 证"焦外能走到根"，这一条证"焦内不走根"。
$canaryT = @($inv | Where-Object { $_.detail -match 'name=canaryT' })
Red 'R17 根上那条 Ctrl+T 一次都没响（Ctrl+T 只在焦内投过，被宿主咽掉）' ($canaryT.Count -eq 0) `
  "响 $($canaryT.Count) 次 ⇒ 焦内咽事件没咽住，根那条兜底跟着跑了一遍——那正是「焦点在宿主子树里就别打扰外面」要防的事"

# R18 R16 定案（平台双派发）之后补上的<b>运行期凭证</b>：库那条通用路径按官方置了
# <c>e.Handled = true</c>（<c>InputApplier.Rebind</c>，无头第廿七道钉形状），这一条问的是
# <b>"置了到底截不截得断 UWP 那一遍重复派发"</b>——只有真机能答。
# 探针那条回调是<b>由本量具自己</b>直接挂在同一只原生对象上的（不经库），它响一回就是
# 平台真的派发了一回，所以它的次数与 <c>handled=</c> 那一列是现场读数，不靠推断。
# 三条判据：① 探针得真挂上（没挂上=实验没接上，绝不允许静默读成绿）；
# ② 整轮<b>正好响 1 回</b>（根上那条 Ctrl+S 只在第 4 步那一发该被派发到）。
#    【为什么写 =1 而不是 ≤1】≤1 会把"七发键根本没投进来"那一轮读成绿——本轮第六次跑
#    就撞上这一形状（ClashUWP 占着前台，七发全没投，R16/R18 双双假绿）。
#    "没有读数"与"读数正确"同形是这套量具反复犯过的坑，所以空转判红不判绿。
# ③ 响的那一回读到 <c>handled=true</c>（库那条订阅在先、它置的 Handled 探针才读得到）。
$probe = @($parsed | Where-Object { $_.evt -eq 'accel_probe' })
$probeAttach = @($parsed | Where-Object { $_.evt -in @('accel_probe_attached', 'accel_probe_missing') })
$probeNotHandled = @($probe | Where-Object { $_.detail -notmatch 'handled=true' })
$probeOn = ($probeAttach.Count -gt 0 -and $probeAttach[0].evt -eq 'accel_probe_attached')
$probeWhy = ''
if (-not $probeOn) {
  $probeWhy = '探针没挂上(' + $(if ($probeAttach.Count) { $probeAttach[0].detail } else { '无记录' }) + `
              ') ⇒ 这条实验没接上，不许当绿'
} elseif ($probe.Count -ne 1) {
  $probeWhy = "探针响 $($probe.Count) 回 ⇒ 0 回是这一轮根本没投进键（看 R0 那两条列），2 回是 Handled 截不断 UWP 那一遍重复派发、通用路径得自己按对象去重"
} elseif ($probeNotHandled.Count -gt 0) {
  $probeWhy = '探针读到 handled=False ⇒ 库里那句 Handled 没在派发时生效（订阅顺序或根本没走到那条分支）'
} else {
  $probeWhy = '探针响 1 回、读到 handled=true'
}
Red 'R18 置了 Handled 之后那一遍重复派发停了（探针只响一回且读到 handled=true）' `
  ($probeOn -and $probe.Count -eq 1 -and $probeNotHandled.Count -eq 0) $probeWhy

"`n红线 FAIL  = $redFail"
if (-not $alive) { "`n进程中途退出（退出码 1）" ; exit 1 }
Get-Process -Name UwpApp -ErrorAction SilentlyContinue | Stop-Process -Force
if ($redFail -gt 0) { "`n跑完了，但红线有 $redFail 条 FAIL（退出码 2）" ; exit 2 }
"`n完整一轮且红线全过（退出码 0）"
