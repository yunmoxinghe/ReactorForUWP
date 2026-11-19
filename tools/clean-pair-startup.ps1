# #45 清洁配对：生产 AOT vs 官方模板，无探针、逐槽交错、五个可观测指标。
#
# 为什么不能复用 ab-startup-phases.ps1：它读 LocalState\startup-timing.log，
#   而 §13 已把 StartupTiming 探针彻底删除。清洁验证不允许重新插桩。
#   本脚本只用外部锚点：进程创建、窗口可见、屏幕像素、真实鼠标输入、进程工作集。
#
# 零点与 v8 口径保持一致：t0 = IApplicationActivationManager.ActivateApplication
#   调用开始，ExternalMs = t0 -> 首个可见窗口（§9/v8 的 external）。
#   采样只在 visible 之后开启，因此不会污染这个主锚点。
#
# 五个指标：
#   1 CreateToVisibleMs  = 进程创建 -> 窗口可见（ExternalMs - ProcCreateMs）
#   2 VisibleToStableMs  = 窗口可见 -> 首屏内容稳定
#   3 InteractionMs      = 真实鼠标点击 -> 首个可观测画面变化
#   4 NavigationMs       = 同一次点击 -> Settings 页内容稳定
#   5 WorkingSetMb       = 首屏稳定后的进程工作集（另记导航后工作集）
#
# 稳定判据（v2，探针 v1 的教训）：
#   v1 用「全窗口 16x16 像素哈希连续相同」+ CopyFromScreen/LockBits，
#   实测单帧 ~120ms 且哈希每帧都不同（窗口存在少量持续动画像素），永远判不稳。
#   v2 改用 GDI GetPixel 直读 12x12 个相对采样点（~几 ms/帧），
#   稳定 = 连续 4 帧「与上一帧不同的采样点 <= StableTol(3)」，
#   对 1~3 个动画像素鲁棒；采样区取窗口内相对矩形，避开边框阴影与任务栏。
#
# 控制维度：
#   功能   两臂同一页面/控件/资源（NavigationView + Home/Settings），
#          UIA 定位 autoId=SettingsItem；坐标落在窗口外时用左窗格底部回退点。
#   环境   同机同系统同 SDK；窗口几何归一化到同一矩形（否则 Reactor 与官方
#          窗口尺寸不同会让像素判据与工作集不可比）。-NoNormalize 可关闭。
#   锚点   同一 t0、同一 visible 判据、同一像素判据，两臂共用同一份代码路径。
#   统计   逐槽随机交错（每槽两臂各一次，顺序随机），多轮进程级冷启动，
#          原始样本全量写 CSV；统计由 tools\clean-pair-stats.py 产出。
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File tools\clean-pair-startup.ps1 -Probe -Warmup 0
#   powershell -ExecutionPolicy Bypass -File tools\clean-pair-startup.ps1 -Slots 20 -OutCsv artifacts\clean-pair45.csv
#
# ⚠️ 本环境后台任务约 2 分钟会被杀（§10.5），完整 campaign 必须前台运行并带长超时。

param(
    [int]$Slots = 20,
    [int]$Warmup = 1,
    [int]$CaptureMs = 1300,
    [int]$NavCaptureMs = 1300,
    [int]$IntervalMs = 6,
    [int]$GridN = 12,
    [int]$StableTol = 3,
    [int]$ContentMinColors = 6,
    [int]$StableFrames = 4,
    [int]$NormalizeX = 200,
    [int]$NormalizeY = 100,
    [int]$NormalizeW = 1000,
    [int]$NormalizeH = 700,
    [switch]$NoNormalize,
    [switch]$Probe,
    [string]$OutCsv = 'artifacts\clean-pair45.csv'
)

$ErrorActionPreference = 'Stop'
trap {
    $p = Join-Path $PSScriptRoot 'clean-pair-startup.error.log'
    try { "[$(Get-Date -Format 'u')] $_`n$($_.ScriptStackTrace)" | Out-File $p -Encoding utf8 -Append } catch { }
    Write-Error $_
    break
}

$repo = Split-Path -Parent $PSScriptRoot
$outPath = if ([IO.Path]::IsPathRooted($OutCsv)) { $OutCsv } else { Join-Path $repo $OutCsv }
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $outPath) | Out-Null

Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

if (-not ('Pair45.Win32' -as [type])) {
    Add-Type @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Pair45 {
public class Win32 {
    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IApplicationActivationManager {
        int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
            [MarshalAs(UnmanagedType.LPWStr)] string arguments, int activateOptions, out uint processId);
        int ActivateForFile([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId, IntPtr itemArray,
            [MarshalAs(UnmanagedType.LPWStr)] string verb, out uint processId);
        int ActivateForProtocol([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId, IntPtr itemArray,
            IntPtr verb, out uint processId);
    }
    [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")]
    class ApplicationActivationManager {}

    public delegate bool EnumProc(IntPtr h, IntPtr p);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr p);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int max);
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")]  public static extern uint GetPixel(IntPtr dc, int x, int y);
    [DllImport("gdi32.dll")]  public static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")]  public static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int w, int h);
    [DllImport("gdi32.dll")]  public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")]  public static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")]  public static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")]  public static extern int SetStretchBltMode(IntPtr hdc, int mode);
    [DllImport("gdi32.dll")]  public static extern bool StretchBlt(IntPtr dst, int dx, int dy, int dw, int dh,
                                                                    IntPtr src, int sx, int sy, int sw, int sh, uint rop);

    public static uint Activate(string aumid, out int hr) {
        var mgr = (IApplicationActivationManager)new ApplicationActivationManager();
        uint pid;
        hr = mgr.ActivateApplication(aumid, null, 0, out pid);
        return pid;
    }

    public static void Click(int x, int y) {
        SetCursorPos(x, y);
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
        mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
    }

    private static int[] _prev;
    private static bool _hasPrev;
    public static void ResetSampler() { _hasPrev = false; }

    // 一次 StretchBlt 把采样区缩放成 n*n 的内存位图，再逐点读内存 DC。
    // 直接对屏幕 DC 调 GetPixel 会触发 DWM 逐点同步（实测 ~20ms/次，单帧 2.9s），
    // 完全不可用；内存 DC 的 GetPixel 是纯内存读取，整帧降到 ~10ms 级。
    // 缩放本身还把 47x42 像素块平均成一个采样点，天然抗噪，有利于稳定判据。
    public static int Sample(int x, int y, int w, int h, int n,
                             out int distinct, out int changed, out int hash) {
        distinct = 0; changed = 0; hash = 0;
        if (w <= 0 || h <= 0 || n <= 0) return 0;
        IntPtr screen = GetDC(IntPtr.Zero);
        IntPtr mem = CreateCompatibleDC(screen);
        IntPtr bmp = CreateCompatibleBitmap(screen, n, n);
        IntPtr old = SelectObject(mem, bmp);
        SetStretchBltMode(mem, 4);                 // HALFTONE
        StretchBlt(mem, 0, 0, n, n, screen, x, y, w, h, 0x00CC0020u); // SRCCOPY

        int[] px = new int[n * n];
        var seen = new HashSet<int>();
        int k = 0;
        uint hv = 2166136261;
        unchecked {
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++) {
                int c = (int)GetPixel(mem, i, j);
                px[k++] = c;
                seen.Add(c);
                hv = (hv ^ (uint)c) * 16777619;
            }
        }
        SelectObject(mem, old);
        DeleteObject(bmp);
        DeleteDC(mem);
        ReleaseDC(IntPtr.Zero, screen);

        distinct = seen.Count;
        hash = (int)hv;
        if (_hasPrev && _prev.Length == px.Length) {
            for (int i = 0; i < px.Length; i++) if (px[i] != _prev[i]) changed++;
        } else {
            changed = px.Length;
        }
        _prev = px; _hasPrev = true;
        return px.Length;
    }
}
}
'@
}

$arms = @(
    [pscustomobject]@{ Name = 'prod';     PackageName = 'Microsoft.UI.Reactor.UwpTemplate';   ProcessName = 'UwpTemplateReactor' },
    [pscustomobject]@{ Name = 'official'; PackageName = '28AE62C8.FurryXiyi.UWPTemplate'; ProcessName = 'UWPTemplate' }
)
foreach ($a in $arms) {
    $pkg = Get-AppxPackage -Name $a.PackageName -ErrorAction SilentlyContinue
    if (-not $pkg) { throw "包未安装：$($a.PackageName)" }
    $a | Add-Member -NotePropertyName Aumid -NotePropertyValue "$($pkg.PackageFamilyName)!App"
    $a | Add-Member -NotePropertyName Version -NotePropertyValue "$($pkg.Version)"
}

Write-Host "环境：OS build $((Get-CimInstance Win32_OperatingSystem).BuildNumber) / SDK $(dotnet --version)"
foreach ($a in $arms) { Write-Host "  $($a.Name)  $($a.Version)  $($a.Aumid)" }
Write-Host "窗口归一化：$(-not $NoNormalize)  $(if (-not $NoNormalize) { "$NormalizeW x $NormalizeH @ ($NormalizeX,$NormalizeY)" })"
Write-Host "Slots=$Slots Warmup=$Warmup CaptureMs=$CaptureMs/$NavCaptureMs Interval=$IntervalMs Grid=$GridN StableTol=$StableTol Probe=$Probe"

function Get-AppWindow([uint32]$appPid) {
    # 委托回调在不同作用域执行，pid 必须走 script 作用域。
    $script:targetPid = $appPid
    $script:foundHwnd = [IntPtr]::Zero
    $script:foundClass = ''
    $cb = [Pair45.Win32+EnumProc]{
        param([IntPtr]$h, [IntPtr]$p)
        [uint32]$wp = 0
        [void][Pair45.Win32]::GetWindowThreadProcessId($h, [ref]$wp)
        if ($wp -ne $script:targetPid -or -not [Pair45.Win32]::IsWindowVisible($h)) { return $true }
        $r = New-Object Pair45.Win32+RECT
        [void][Pair45.Win32]::GetWindowRect($h, [ref]$r)
        if (($r.Right - $r.Left) -lt 200 -or ($r.Bottom - $r.Top) -lt 200) { return $true }
        $sb = New-Object System.Text.StringBuilder 256
        [void][Pair45.Win32]::GetClassName($h, $sb, 256)
        $script:foundClass = $sb.ToString()
        $script:foundHwnd = $h
        return $false
    }
    [void][Pair45.Win32]::EnumWindows($cb, [IntPtr]::Zero)
    return $script:foundHwnd
}

function Get-WinRect([IntPtr]$h) {
    $r = New-Object Pair45.Win32+RECT
    [void][Pair45.Win32]::GetWindowRect($h, [ref]$r)
    return [pscustomobject]@{ X = $r.Left; Y = $r.Top; W = $r.Right - $r.Left; H = $r.Bottom - $r.Top }
}

function Get-UiaWinRect() {
    # 统一几何来源。CoreWindow 的 Win32 GetWindowRect 与 UIA 的屏幕坐标不是同一套
    # （实测官方臂 Win32=(0,1,750,617)、UIA=(719,85,750,617)），混用会让点击校验错位。
    # UIA 顶层 ApplicationFrameWindow 的 BoundingRectangle 与 SettingsItem rect 同坐标系。
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    foreach ($w in $root.FindAll([System.Windows.Automation.TreeScope]::Children,
                                 [System.Windows.Automation.Condition]::TrueCondition)) {
        try {
            $c = $w.Current
            if ($c.ClassName -eq 'ApplicationFrameWindow' -and $c.Name -eq 'UWP 模板') {
                $r = $c.BoundingRectangle
                if ($r.Width -ge 200 -and $r.Height -ge 200) {
                    return [pscustomobject]@{ X = [int]$r.X; Y = [int]$r.Y; W = [int]$r.Width; H = [int]$r.Height }
                }
            }
        } catch { }
    }
    return $null
}

function Get-Frame([IntPtr]$h, [double]$tRel) {
    # 采样区用相对窗口矩形：避开标题栏、边框阴影、任务栏，也让两边几何差异被归一化。
    $r = $script:sampleRect
    $rx = [int]($r.X + 0.38 * $r.W); $ry = [int]($r.Y + 0.16 * $r.H)
    $rw = [int](0.58 * $r.W);        $rh = [int](0.74 * $r.H)
    $d = 0; $ch = 0; $hsh = 0
    [void][Pair45.Win32]::Sample($rx, $ry, $rw, $rh, $GridN, [ref]$d, [ref]$ch, [ref]$hsh)
    return [pscustomobject]@{
        T = [math]::Round($tRel, 1); Hash = $hsh; Distinct = $d; Changed = $ch; Rect = $r
        SampleRect = "$rw x $rh @ ($rx,$ry)"
    }
}

function Wait-Stable([IntPtr]$h, [Diagnostics.Stopwatch]$sw, [double]$tStart, [int]$budgetMs,
                     $baselineHash, [bool]$requireChange, [int]$minDistinct) {
    # 返回 FirstChangeMs / StableMs / Frames / TimedOut / FinalHash
    # 首屏段：内容出现（distinct >= minDistinct）后，连续 StableFrames 帧
    #         changed <= StableTol 即判稳。
    # 导航段：额外要求 hash != 点击前基线，避免「画面没动」被误判成导航完成。
    $frames = New-Object System.Collections.ArrayList
    $runLen = 0
    $firstChange = $null
    $stable = $null
    $lastHash = $null
    $exitReason = 'budget'
    $lastDelta = $null
    $deadline = $tStart + $budgetMs
    while ($sw.Elapsed.TotalMilliseconds -lt $deadline) {
        $t = $sw.Elapsed.TotalMilliseconds
        $f = Get-Frame $h ($t - $tStart)
        [void]$frames.Add($f)
        $eligible = ($f.Distinct -ge $minDistinct)
        if ($requireChange) {
            $eligible = $eligible -and ($null -ne $baselineHash -and $f.Hash -ne $baselineHash)
            if ($eligible -and $null -eq $firstChange) { $firstChange = $f.T }
        }
        if (-not $eligible) { $runLen = 0 }
        elseif ($f.Changed -le $StableTol) { $runLen++ }
        else { $runLen = 0 }
        $lastHash = $f.Hash
        if ($runLen -ge $StableFrames) { $stable = $f.T; $exitReason = 'stable'; break }
        [System.Threading.Thread]::Sleep($IntervalMs)
        $lastDelta = $sw.Elapsed.TotalMilliseconds - $tStart
    }
    if ($frames.Count -eq 0) { $exitReason = 'no-iteration' }
    return [pscustomobject]@{
        FirstChangeMs = $firstChange; StableMs = $stable
        Frames = @($frames); FrameCount = $frames.Count
        TimedOut = ($null -eq $stable); FinalHash = $lastHash
        ExitReason = $exitReason; LastDelta = $lastDelta; RunLen = $runLen
        Deadline = $deadline; TStart = $tStart; LastElapsed = $sw.Elapsed.TotalMilliseconds
    }
}

function Resolve-ClickPoint($winRect, $uiaRaw) {
    # 优先用 UIA 实测的 SettingsItem 矩形中心（不做窗口归一化时它与屏幕坐标一致）。
    # 归一化会把 Settings 项裁出可见区域、UIA 矩形退化成旧布局坐标，
    # 所以只有落在当前窗口矩形内才采用；否则回退到左窗格底部相对公式。
    $x = $null; $y = $null; $src = 'relative'
    if ($uiaRaw) {
        try {
            $p = $uiaRaw.Split(',')
            if ($p.Count -eq 4) {
                $cx = [int]([double]$p[0] + [double]$p[2] / 2)
                $cy = [int]([double]$p[1] + [double]$p[3] / 2)
                $inside = ($cx -ge $winRect.X - 4) -and ($cx -le ($winRect.X + $winRect.W + 4)) -and
                          ($cy -ge $winRect.Y - 4) -and ($cy -le ($winRect.Y + $winRect.H + 4))
                if ($inside) { $x = $cx; $y = $cy; $src = 'UIA' }
            }
        } catch { }
    }
    if ($null -eq $x) {
        $x = $winRect.X + 240
        $y = $winRect.Y + $winRect.H - 63
    }
    return [pscustomobject]@{ X = $x; Y = $y; Source = $src }
}

function Get-SettingsState([IntPtr]$h) {
    # 功能对齐校验：SettingsItem 是否存在、点击后是否被选中，并给出整棵 UIA 名称集合，
    # 用于判断内容区是否真的从 Home 切到了 Settings（比 IsSelected 可靠）。
    $found = $false; $selected = $null; $raw = ''
    $names = New-Object System.Collections.ArrayList
    try {
        $el = [System.Windows.Automation.AutomationElement]::FromHandle($h)
        if ($null -ne $el) {
            $all = $el.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                               [System.Windows.Automation.Condition]::TrueCondition)
            foreach ($e in $all) {
                try {
                    $c = $e.Current
                    if ($c.Name) { [void]$names.Add($c.Name) }
                    if ($c.AutomationId -eq 'SettingsItem') {
                        $found = $true
                        $r = $c.BoundingRectangle
                        $raw = "$([int]$r.X),$([int]$r.Y),$([int]$r.Width),$([int]$r.Height)"
                        $pat = $null
                        if ($e.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$pat)) {
                            $selected = $pat.Current.IsSelected
                        }
                    }
                } catch { }
            }
        }
    } catch { }
    return [pscustomobject]@{
        Found = $found; Selected = $selected; Raw = $raw
        Names = (@($names | Sort-Object -Unique) -join '|')
        NameCount = $names.Count
    }
}

function Save-Shot([IntPtr]$h, [string]$path) {
    # 仅 -Probe 诊断用：把窗口矩形存成 PNG，肉眼确认点击是否真的换了页面。
    Add-Type -AssemblyName System.Drawing
    $r = $script:sampleRect
    $bmp = New-Object System.Drawing.Bitmap($r.W, $r.H)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $sz = New-Object System.Drawing.Size($r.W, $r.H)
    $g.CopyFromScreen($r.X, $r.Y, 0, 0, $sz)
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
}

function Measure-One([pscustomobject]$arm, [int]$slot, [int]$pos, [bool]$warmup) {
    foreach ($a in $arms) {
        Get-Process -Name $a.ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    }
    [System.Threading.Thread]::Sleep(600)

    $t0Wall = [DateTime]::UtcNow
    $sw = [Diagnostics.Stopwatch]::StartNew()
    [int]$hr = 0
    $appPid = [Pair45.Win32]::Activate($arm.Aumid, [ref]$hr)
    if ($appPid -eq 0) { throw "Activate 失败 hr=0x$('{0:X8}' -f $hr) pid=0" }

    # 阶段 A：不采样，只轮询窗口。与 v8 的 external 完全同口径。
    $hwnd = [IntPtr]::Zero
    while ($sw.Elapsed.TotalMilliseconds -lt 15000) {
        $hwnd = Get-AppWindow $appPid
        if ($hwnd -ne [IntPtr]::Zero) { break }
        [System.Threading.Thread]::Sleep(5)
    }
    $tVisible = $sw.Elapsed.TotalMilliseconds
    if ($hwnd -eq [IntPtr]::Zero) {
        $sw.Stop()
        return [pscustomobject]@{ Arm = $arm.Name; Slot = $slot; SlotPos = $pos; Warmup = $warmup; Status = 'NO_WINDOW'; Hr = $hr }
    }

    $procCreateMs = $null
    try {
        $p = Get-Process -Id $appPid -ErrorAction Stop
        $procCreateMs = [math]::Round(($p.StartTime.ToUniversalTime() - $t0Wall).TotalMilliseconds, 1)
    } catch { }

    $rawRect = Get-WinRect $hwnd
    # UWP 顶层窗口是 ApplicationFrameWindow（frame host），EnumWindows 命中的是
    # 它内部的 CoreWindow。对 CoreWindow 调 SetForegroundWindow 不生效，
    # 结果屏幕采样会抓到背后的 VS Code / 视频窗口 —— 必须作用于 GA_ROOT 并置顶。
    $root = [Pair45.Win32]::GetAncestor($hwnd, 2)
    if ($root -eq [IntPtr]::Zero) { $root = $hwnd }
    $tResize = $null
    $topmost = [IntPtr](-1)   # HWND_TOPMOST
    if (-not $NoNormalize) {
        $tResize = $sw.Elapsed.TotalMilliseconds - $tVisible
        [void][Pair45.Win32]::SetWindowPos($root, $topmost, $NormalizeX, $NormalizeY,
                                           $NormalizeW, $NormalizeH, 0x0040)  # SHOWWINDOW
    }
    else {
        [void][Pair45.Win32]::SetWindowPos($root, $topmost, 0, 0, 0, 0, 0x0043)  # NOSIZE|NOMOVE|SHOWWINDOW
    }
    [void][Pair45.Win32]::BringWindowToTop($root)
    [void][Pair45.Win32]::SetForegroundWindow($root)
    [void][Pair45.Win32]::SetForegroundWindow($hwnd)
    [System.Threading.Thread]::Sleep(120)
    $fg = [Pair45.Win32]::GetForegroundWindow()
    $foregroundOk = ($fg -eq $root -or $fg -eq $hwnd)
    if (-not $foregroundOk) {
        [void][Pair45.Win32]::SetForegroundWindow($root)
        [System.Threading.Thread]::Sleep(120)
        $fg = [Pair45.Win32]::GetForegroundWindow()
        $foregroundOk = ($fg -eq $root -or $fg -eq $hwnd)
    }
    $uiaRect = $null
    for ($try = 0; $try -lt 6; $try++) {
        $uiaRect = Get-UiaWinRect
        if ($null -ne $uiaRect) { break }
        [System.Threading.Thread]::Sleep(100)
    }
    if ($null -eq $uiaRect) { $uiaRect = Get-WinRect $hwnd }
    $script:sampleRect = $uiaRect
    $normRect = $uiaRect

    # 阶段 B：窗口可见 -> 首屏内容稳定。
    [Pair45.Win32]::ResetSampler()
    $phaseB = Wait-Stable $hwnd $sw $tVisible $CaptureMs $null $false $ContentMinColors
    $content = $null
    foreach ($f in $phaseB.Frames) { if ($f.Distinct -ge $ContentMinColors) { $content = $f.T; break } }

    $ws1 = $null; $ws1Priv = $null
    try {
        $p = Get-Process -Id $appPid -ErrorAction Stop
        $ws1 = [math]::Round($p.WorkingSet64 / 1MB, 2)
        $ws1Priv = [math]::Round($p.PrivateMemorySize64 / 1MB, 2)
    } catch { }

    # 阶段 C/D：真实鼠标点击 Settings -> 首个画面变化 / 导航后稳定。
    $uiaBefore = Get-SettingsState $hwnd
    $settings = Resolve-ClickPoint $normRect $uiaBefore.Raw
    $clickMs = $null; $interactionMs = $null; $navigationMs = $null
    $phaseD = $null; $ws2 = $null; $ws2Priv = $null; $navBaseline = $null
    [System.Threading.Thread]::Sleep(150)
    if ($Probe) { Save-Shot $hwnd (Join-Path $repo "artifacts\click-before-$($arm.Name).png") }
    [Pair45.Win32]::ResetSampler()
    $navBaseline = (Get-Frame $hwnd 0).Hash
    $tClick = $sw.Elapsed.TotalMilliseconds
    [Pair45.Win32]::Click($settings.X, $settings.Y)
    # 立刻把光标移出窗口，避免光标自身成为采样网格里的变化源。
    [void][Pair45.Win32]::SetCursorPos(2, 2)
    $clickMs = [math]::Round($tClick - $tVisible, 1)
    $phaseD = Wait-Stable $hwnd $sw $tClick $NavCaptureMs $navBaseline $true 0
    if ($null -ne $phaseD.FirstChangeMs) { $interactionMs = $phaseD.FirstChangeMs }
    if ($null -ne $phaseD.StableMs) { $navigationMs = $phaseD.StableMs }
    $uiaAfter = Get-SettingsState $hwnd
    if ($Probe) { Save-Shot $hwnd (Join-Path $repo "artifacts\click-after-$($arm.Name).png") }
    try {
        $p = Get-Process -Id $appPid -ErrorAction Stop
        $ws2 = [math]::Round($p.WorkingSet64 / 1MB, 2)
        $ws2Priv = [math]::Round($p.PrivateMemorySize64 / 1MB, 2)
    } catch { }
    $sw.Stop()

    $row = [pscustomobject]@{
        Arm = $arm.Name; Slot = $slot; SlotPos = $pos; Warmup = $warmup; Status = 'OK'; Hr = $hr
        PackageVersion = $arm.Version
        ExternalMs = [math]::Round($tVisible, 1)                      # v8 主口径：activate -> visible
        ProcCreateMs = $procCreateMs
        CreateToVisibleMs = if ($null -ne $procCreateMs) { [math]::Round($tVisible - $procCreateMs, 1) } else { $null }
        VisibleToStableMs = $phaseB.StableMs
        VisibleToContentMs = $content
        StableTimedOut = $phaseB.TimedOut
        InteractionMs = $interactionMs
        NavigationMs = $navigationMs
        NavTimedOut = $phaseD.TimedOut
        ClickSource = $settings.Source
        ClickX = $settings.X; ClickY = $settings.Y
        SettingsUiaFound = $uiaBefore.Found
        SettingsUiaRect = $uiaBefore.Raw
        SettingsSelectedBefore = $uiaBefore.Selected
        SettingsSelectedAfter = $uiaAfter.Selected
        UiaNameCountBefore = $uiaBefore.NameCount
        UiaNameCountAfter = $uiaAfter.NameCount
        UiaNamesAfter = $uiaAfter.Names.Substring(0, [Math]::Min(400, $uiaAfter.Names.Length))
        ClickAfterVisibleMs = $clickMs
        WorkingSetMb = $ws1; PrivateMb = $ws1Priv
        WorkingSetNavMb = $ws2; PrivateNavMb = $ws2Priv
        ForegroundOk = $foregroundOk
        FgHandle = "$fg"
        RootHandle = "$root"
        RawWindow = "$($rawRect.W)x$($rawRect.H)@($($rawRect.X),$($rawRect.Y))"
        NormWindow = "$($normRect.W)x$($normRect.H)@($($normRect.X),$($normRect.Y))"
        ResizeAfterVisibleMs = if ($null -ne $tResize) { [math]::Round($tResize, 1) } else { $null }
        ClassName = $script:foundClass
        FramesB = $phaseB.FrameCount
        FramesD = $phaseD.FrameCount
    }

    if ($Probe) {
        Write-Host ''
        Write-Host ("--- PROBE {0}: external={1} c2v={2} v2s={3} int={4} nav={5} ws={6}->{7}MB" -f `
            $arm.Name, $row.ExternalMs, $row.CreateToVisibleMs, $row.VisibleToStableMs,
            $row.InteractionMs, $row.NavigationMs, $ws1, $ws2)
        Write-Host ("    raw={0} norm={1} fgOK={2} fg={3} root={4} click={5}({6},{7}) frames={8}/{9} rect={10}" -f `
            $row.RawWindow, $row.NormWindow, $foregroundOk, $row.FgHandle, $row.RootHandle,
            $settings.Source, $settings.X, $settings.Y,
            $row.FramesB, $row.FramesD, $phaseB.Frames[0].SampleRect)
        Write-Host ("    diag B: exit={0} tStart={1} deadline={2} lastElapsed={3} lastDelta={4} runLen={5} tol={6} frames={7}" -f `
            $phaseB.ExitReason, [math]::Round($phaseB.TStart,1), [math]::Round($phaseB.Deadline,1),
            [math]::Round($phaseB.LastElapsed,1), $phaseB.LastDelta, $phaseB.RunLen, $StableTol, $StableFrames)
        Write-Host ("    diag D: exit={0} tStart={1} deadline={2} lastElapsed={3} runLen={4}" -f `
            $phaseD.ExitReason, [math]::Round($phaseD.TStart,1), [math]::Round($phaseD.Deadline,1),
            [math]::Round($phaseD.LastElapsed,1), $phaseD.RunLen)
        Write-Host ("    UIA names {0}->{1} selected {2}->{3}: {4}" -f `
            $uiaBefore.NameCount, $uiaAfter.NameCount, $uiaBefore.Selected, $uiaAfter.Selected, $uiaAfter.Names)
        Write-Host '    B 帧 (t/colors/changed/hash) 前 20:'
        Write-Host ('      ' + (($phaseB.Frames | Select-Object -First 20 | ForEach-Object { "$($_.T)/$($_.Distinct)/$($_.Changed)/$($_.Hash)" }) -join '  '))
        Write-Host '    D 帧 (t/colors/changed/hash) 前 20:'
        Write-Host ('      ' + (($phaseD.Frames | Select-Object -First 20 | ForEach-Object { "$($_.T)/$($_.Distinct)/$($_.Changed)/$($_.Hash)" }) -join '  '))
    }
    else {
        Write-Host ("s{0,-3} p{1} {2,-9} ext={3,6} c2v={4,6} v2s={5,6} int={6,5} nav={7,6} ws={8,6}->{9,6} {10}/{11}" -f `
            $slot, $pos, $arm.Name, $row.ExternalMs, $row.CreateToVisibleMs, $row.VisibleToStableMs,
            $row.InteractionMs, $row.NavigationMs, $ws1, $ws2, $settings.Source, $row.ClickX)
    }
    return $row
}

$rows = New-Object System.Collections.ArrayList
$rng = New-Object System.Random 20261115

if ($Warmup -gt 0) {
    for ($w = 1; $w -le $Warmup; $w++) {
        foreach ($a in $arms) {
            Write-Host "[warmup $w] $($a.Name) ..." -ForegroundColor DarkGray
            [void](Measure-One $a 0 0 $true)
        }
    }
}

$slotCount = if ($Probe) { 1 } else { $Slots }
for ($s = 1; $s -le $slotCount; $s++) {
    $order = if ($rng.Next(2) -eq 0) { @($arms[0], $arms[1]) } else { @($arms[1], $arms[0]) }
    for ($pos = 1; $pos -le 2; $pos++) {
        try { [void]$rows.Add((Measure-One $order[$pos - 1] $s $pos $false)) }
        catch { Write-Host ("s{0} p{1} {2} FAILED: {3}" -f $s, $pos, $order[$pos - 1].Name, $_.Exception.Message) -ForegroundColor Red }
    }
}

foreach ($a in $arms) {
    Get-Process -Name $a.ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
}

$rows | Export-Csv -Path $outPath -NoTypeInformation -Encoding utf8
Write-Host ''
Write-Host "样本 $($rows.Count) 行 -> $outPath"
