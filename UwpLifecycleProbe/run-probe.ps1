# 生命周期探针运行器：构建 UwpLifecycleProbe（引用 src/Reactor）-> 注册 -> 激活 -> 轮询证据 -> 归档。
#
# 承载知识来自 UwpSmoke\run-smoke.ps1（本仓已沉淀的 UWP 部署 playbook），这里只换了
# 工程名、证据路径与判定条件；部署机制的注释不再重复，见那边。
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File UwpLifecycleProbe\run-probe.ps1
#       → 默认交互模式：窗口常驻，可点调试按钮（不自动退出）
#   powershell -ExecutionPolicy Bypass -File UwpLifecycleProbe\run-probe.ps1 -AutoExit
#       → 回归模式：时间线跑完自动关窗退出，判定含子树卸载/关窗/进程退出
#   powershell -ExecutionPolicy Bypass -File UwpLifecycleProbe\run-probe.ps1 -SkipBuild
#   powershell -ExecutionPolicy Bypass -File UwpLifecycleProbe\run-probe.ps1 -DebugAuto
#       → 自动调试模式：挂载后自动跑全量桥接 API 调试动作并退出（CI 用）
param(
    [ValidateSet('x64', 'arm64')]
    [string]$Platform = 'x64',
    [switch]$SkipBuild,
    # 对照组开关：写 LocalState\minimal.flag，探针就不走 Reactor 启动链，
    # 只用 Application.Start + 一个最小 Application 子类。必须在注册之后写
    # （Remove-AppxPackage 会连带删掉 LocalState）。
    [switch]$Minimal,
    # 二级对照：对照组再跳过 XamlControlsResources（写 noresources.flag），
    # 用来把"包/平台起不来"和"WinUI 2 资源字典起不来"分开。
    [switch]$NoResources,
    # 激活方式：aumid = IApplicationActivationManager.ActivateApplication（走 OnLaunched）；
    # protocol = 协议激活（走 OnActivated，验证非 Launch 激活路径）。
    [ValidateSet('aumid', 'protocol')]
    [string]$Activate = 'aumid',
    # 多视图：写 multiview.flag，tick 5 时通过 ReactorApp.OpenWindowAsync 开第二个视图。
    [switch]$MultiView,
    # 诊断：写 stayopen.flag，探针不自退，便于真机抓帧（抓完用 -ResetStayOpen 清掉）。
    [switch]$StayOpen,
    [switch]$ResetStayOpen,
    # 自动调试：启动参数 'debugauto'，挂载后把全量桥接动作（Dump HWND / SetTitle /
    # Resize / FullScreen / CompactOverlay / 还原演示者 / 扩展标题栏 / 12 色槽标题栏 /
    # 几何度量 / 度量事件 / 颜色重置 / 启动几何）依次跑一遍并写证据日志，
    # 便于无界面环境验证新桥接的 CoreWindow/ApplicationView API 真的执行了。
    [switch]$DebugAuto,
    # 自动退出（回归模式）：启动参数 'autoexit'，时间线跑完请求关窗；进程寿命由
    # UWP 平台接管（挂起 / 按需终止），app 不主动 Exit。
    # 不传此开关时探针默认常驻（交互调试用），方便点调试按钮看效果。
    # -DebugAuto 隐含自动退出，无需重复传。
    [switch]$AutoExit
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$projDir   = $PSScriptRoot
$repoRoot  = Split-Path -Parent $projDir
$outDir    = Join-Path $repoRoot 'artifacts/p3-lifecycle'
$tfm       = 'net10.0-windows10.0.26100.0'
$layout    = Join-Path $projDir "bin/$Platform/Debug/$tfm/win-$Platform"
$srcManifest = Join-Path $projDir 'Package.appxmanifest'
$exeName   = 'UwpLifecycleProbe'
$tempLog   = Join-Path $env:TEMP 'reactor-uwp-lifecycle\lifecycle.log'

New-Item -ItemType Directory -Force -Path $outDir | Out-Null
if (Test-Path $tempLog) { Remove-Item $tempLog -Force }

# ---- 1. 构建 ----
# 用 dotnet build（带 RID）而不是 VS MSBuild：
#   · 本机 VS MSBuild 的 restore 会把 Graph 里带出来的 win-x86 运行时包一起拉，
#     缓存里那几个是残缺的，网络一抖整批失败（实测 2026-11-03）；
#   · dotnet build 的产物是自包含输出目录（含 Reactor.dll / 原生桥 / .NET 运行时），
#     松散注册足够跑，代价只是没有 AppxManifest.xml / resources.pri —— 下面第 2 步
#     用源清单现生成一份，和 samples/run.ps1 的老路一致。
#   · 编译用 -m:1 串行：默认的并发节点会让 csc 在本机反复 OOM / 崩溃
#     （"Out of memory" / "Releasing the double mapped memory failed"），实测
#     2026-11-05；这不是代码错误，串行即可稳定通过。
if (-not $SkipBuild) {
    Write-Host "==> dotnet build（Platform=$Platform RID=win-$Platform，串行）"
    dotnet build (Join-Path $projDir 'UwpLifecycleProbe.csproj') `
        -m:1 -p:Configuration=Debug "-p:Platform=$Platform" "-p:RuntimeIdentifier=win-$Platform" `
        "-p:RuntimeIdentifiers=win-$Platform" -v:m 2>&1 |
        Tee-Object -FilePath (Join-Path $outDir 'build.log')
    if ($LASTEXITCODE -ne 0) { throw "构建失败（exit=$LASTEXITCODE），见 $outDir\build.log" }
}

# ---- 2. 选布局：VS 的 AppX > 带 RID 的输出目录 > TFM 根 ----
$ridLayout = Join-Path $projDir "bin/$Platform/Debug/$tfm/win-$Platform"
if (Test-Path (Join-Path $ridLayout 'AppX/AppxManifest.xml')) {
    Write-Host "==> 用 MSBuild 生成的 AppX 布局：$ridLayout\AppX"
    $layout = Join-Path $ridLayout 'AppX'
    $manifest = Join-Path $layout 'AppxManifest.xml'
} else {
    $layout = if (Test-Path $ridLayout) { $ridLayout } else { Join-Path $projDir "bin/$Platform/Debug/$tfm" }
    Write-Host "==> 现生成清单的松散注册路径：$layout"
    if (-not (Test-Path $srcManifest)) { throw "找不到源清单 $srcManifest" }
    $manifest = Join-Path $layout 'AppxManifest.xml'
    if (-not (Test-Path (Join-Path $layout "$exeName.exe"))) {
        throw "找不到 $layout\$exeName.exe —— 构建产物缺失，重跑一次"
    }

    [xml]$x = Get-Content $srcManifest
    $ns = $x.Package.NamespaceURI
    $x.Package.Identity.SetAttribute('ProcessorArchitecture', $Platform)
    $x.Package.Applications.Application.SetAttribute('Executable', "$exeName.exe")

    $resources = $x.SelectNodes('//*[local-name()="Resource"]')
    if ($resources.Count -gt 0) {
        $resources[0].SetAttribute('Language', 'ZH-CN')
        for ($i = $resources.Count - 1; $i -gt 0; $i--) {
            [void]$resources[$i].ParentNode.RemoveChild($resources[$i])
        }
    }

    $muxPublisher = 'CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US'
    foreach ($d in @(
        @{ Name = 'Microsoft.UI.Xaml.2.8';          Min = '8.2501.31001.0' },
        @{ Name = 'Microsoft.VCLibs.140.00.Debug';  Min = '14.0.33519.0' }
    )) {
        $el = $x.CreateElement('PackageDependency', $ns)
        $el.SetAttribute('Name', $d.Name)
        $el.SetAttribute('MinVersion', $d.Min)
        $el.SetAttribute('Publisher', $muxPublisher)
        [void]$x.Package.Dependencies.AppendChild($el)
    }
    $x.Save($manifest)
}

# ---- 3. Assets 补齐（松散注册需要无限定符 logo 副本）+ resources.pri ----
$assets = Join-Path $projDir 'Assets'
if (Test-Path $assets) {
    $target = Join-Path $layout 'Assets'
    New-Item -ItemType Directory -Force -Path $target | Out-Null
    Copy-Item (Join-Path $assets '*') -Destination $target -Recurse -Force
    Get-ChildItem $target -Filter '*.scale-*.png' -ErrorAction SilentlyContinue | ForEach-Object {
        $plain = Join-Path $target ($_.Name -replace '\.scale-\d+\.png$', '.png')
        Copy-Item $_.FullName -Destination $plain -Force
    }
}

# resources.pri 是**必需**的：dotnet build 不生成它，而 WinUI 2 的
# XamlControlsResources 在构造时就要按语言/资源限定符解析资源，缺 pri 会在
# Application 构造里抛 E_UNEXPECTED（0x8000FFFF）→ XAML stowed exception
# 0xc000027b。这里用 SDK 的 makepri 现做一份（UwpSmoke 那份是 VS MSBuild 出的）。
$priPath = Join-Path $layout 'resources.pri'
if (-not (Test-Path $priPath)) {
    $makepri = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin\10.0.26100.0\x64\makepri.exe'
    if (-not (Test-Path $makepri)) {
        $makepri = Get-ChildItem (Join-Path $env:USERPROFILE '.nuget\packages\microsoft.windows.sdk.buildtools') `
            -Recurse -Filter 'makepri.exe' -ErrorAction SilentlyContinue |
            Where-Object FullName -Match '\\x64\\' | Select-Object -First 1 -ExpandProperty FullName
    }
    if (-not $makepri) { throw '找不到 makepri.exe（Windows SDK 或 Microsoft.Windows.SDK.BuildTools 包）' }

    [xml]$manifestForName = Get-Content $srcManifest
    $priName = $manifestForName.Package.Identity.Name
    $configPath = Join-Path $layout 'priconfig.xml'
    & $makepri createconfig /cf $configPath /dq zh-CN /o | Out-Null
    & $makepri new /pr $layout /cf $configPath /of $priPath /in $priName /o | Out-Null
    if (-not (Test-Path $priPath)) { throw "makepri 未生成 $priPath" }
    Write-Host "==> resources.pri 已生成（makepri）"
}

# ---- 4. 安装（先卸同 Identity 旧注册）----
[xml]$manifestXml = Get-Content $srcManifest
$identity = $manifestXml.Package.Identity.Name
$old = Get-AppxPackage -Name $identity -ErrorAction SilentlyContinue
if ($old) {
    Write-Host "==> remove old registration: $($old.PackageFullName)"
    $old | Remove-AppxPackage
}
Write-Host "==> register (loose) $identity"
Add-AppxPackage -Register $manifest | Out-Null
$pkg = Get-AppxPackage -Name $identity
if (-not $pkg) { throw '安装后仍查不到包' }
Write-Host "==> installed: $($pkg.PackageFullName) status=$($pkg.Status)"

$probeLocalState = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState"
New-Item -ItemType Directory -Force -Path $probeLocalState | Out-Null
$flagPath = Join-Path $probeLocalState 'minimal.flag'
if ($Minimal) {
    Set-Content -Path $flagPath -Value 'minimal' -Encoding utf8
    Write-Host '==> 对照组模式（minimal.flag 已写）'
} elseif (Test-Path $flagPath) {
    Remove-Item $flagPath -Force
    Write-Host '==> 正式模式（已清掉 minimal.flag）'
}

$noResPath = Join-Path $probeLocalState 'noresources.flag'
if ($NoResources) {
    Set-Content -Path $noResPath -Value 'noresources' -Encoding utf8
    Write-Host '==> 对照组跳过 XamlControlsResources（noresources.flag 已写）'
} elseif (Test-Path $noResPath) {
    Remove-Item $noResPath -Force
}

$multiViewPath = Join-Path $probeLocalState 'multiview.flag'
if ($MultiView) {
    Set-Content -Path $multiViewPath -Value 'multiview' -Encoding utf8
    Write-Host '==> 多视图模式（multiview.flag 已写）'
} elseif (Test-Path $multiViewPath) {
    Remove-Item $multiViewPath -Force
}

$stayOpenPath = Join-Path $probeLocalState 'stayopen.flag'
if ($ResetStayOpen) {
    if (Test-Path $stayOpenPath) { Remove-Item $stayOpenPath -Force }
    Write-Host '==> 已清掉 stayopen.flag'
} elseif ($StayOpen) {
    Set-Content -Path $stayOpenPath -Value 'stayopen' -Encoding utf8
    Write-Host '==> 保持打开模式（stayopen.flag 已写，探针不自退）'
} elseif (Test-Path $stayOpenPath) {
    Remove-Item $stayOpenPath -Force
}

# 自动退出 / 自动调试模式改为"启动参数"传入（不再写 LocalState 持久 flag）：
# 开始菜单点开 = 无参 = 常驻；run-probe.ps1 -AutoExit / -DebugAuto 才经
# IApplicationActivationManager.ActivateApplication 的 arguments 触发。这样残留 flag
# 不会牵连开始菜单启动（历史 flag 由 Program.Main 启动时清掉）。
$activationArgs = $null
if ($AutoExit) { $activationArgs = 'autoexit' }
elseif ($DebugAuto) { $activationArgs = 'debugauto' }
if ($activationArgs) {
    Write-Host "==> 启动参数（交互模式由参数控制）: '$activationArgs'"
}

# ---- 5. 激活（IApplicationActivationManager，AUMID = PackageFamilyName!AppId）----
Write-Host "==> activate $($pkg.PackageFamilyName)!App"
Add-Type -Namespace Win32Probe -Name AppLauncher -MemberDefinition @'
[ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IApplicationActivationManager {
    int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
        [MarshalAs(UnmanagedType.LPWStr)] string arguments, int activateOptions, out uint processId);
    int ActivateForFile([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
        IntPtr itemArray, [MarshalAs(UnmanagedType.LPWStr)] string verb, out uint processId);
    int ActivateForProtocol([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
        IntPtr itemArray, out uint processId);
}
[ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")]
class ApplicationActivationManager {}

public static string Activate(string aumid, string arguments) {
    var mgr = (IApplicationActivationManager)new ApplicationActivationManager();
    uint pid;
    try {
        int hr = mgr.ActivateApplication(aumid, arguments, 0, out pid);
        return string.Format("hr=0x{0:X8} pid={1}", hr, pid);
    } catch (System.Runtime.InteropServices.COMException ex) {
        return string.Format("hr=0x{0:X8} pid=0", ex.ErrorCode);
    }
}
'@
$aumid = "$($pkg.PackageFamilyName)!App"
if ($Activate -eq 'protocol') {
    # 协议激活：让 shell 按 manifest 里的 windows.protocol 扩展拉起应用。
    # 这条路径下平台**不会**调 OnLaunched，只会调 OnActivated —— 正是要验的缺口。
    Write-Host '==> activate via protocol reactorlifecycle:probe'
    Start-Process 'reactorlifecycle:probe'
    $actResult = 'protocol'
} else {
    $actResult = [Win32Probe.AppLauncher]::Activate($aumid, $activationArgs)
    Write-Host "==> ActivateApplication(args='$activationArgs'): $actResult"
}

# ---- 6. 轮询 ----
# 交互模式（默认，未传 -AutoExit/-DebugAuto）：探针常驻，不要求退出。等首帧证据
# 落盘（最多 ~10s）即归档判定，不强制杀进程。
# 回归模式（-AutoExit/-DebugAuto）：以"关窗链收尾证据"为完成信号，而不是"进程消失"。
# UWP 里用户关窗后由平台先挂起、按需终止，进程是否消失不由 app 决定；早期版本等
# PROCESS_EXIT / 进程消失，并把 APP_EXITING（其实是 app 主动 Exit 自杀的信号）当成
# "干净退出"证据，属于放水（见 ADAPTATION-LOG / B-006）。
# 判定与轮询都以包内 LocalState 日志为准（宿主 %TEMP% 那份常因目录不存在拿不到）。
# 必须在交互/回归分支之外定义：第 7 节归档两种模式都要用它。
$localLog = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState\lifecycle.log"
$interactive = -not ($AutoExit -or $DebugAuto)
if ($interactive) {
    Write-Host '==> 交互模式：探针常驻，等待首帧证据（不强制退出）'
    $dl = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $dl) {
        if ((Test-Path $tempLog) -and ((Get-Content $tempLog -Raw -ErrorAction SilentlyContinue) -match 'ROOT_RENDER#1')) { break }
        Start-Sleep -Milliseconds 300
    }
} else {
    $deadline = (Get-Date).AddSeconds(40)
    $chainDone = $false
    while ((Get-Date) -lt $deadline) {
        $src = if (Test-Path $localLog) { $localLog } elseif (Test-Path $tempLog) { $tempLog } else { $null }
        if ($src) {
            $content = Get-Content $src -Raw -ErrorAction SilentlyContinue
            if ($content -match 'EVT_WINDOW_CLOSED' -and $content -match 'ROOT_CLEANUP') {
                $chainDone = $true; break
            }
        }
        Start-Sleep -Milliseconds 300
    }

    # 收尾证据已齐但进程还在 = 平台保留挂起进程（UWP 正常行为），由脚手架清理，
    # 不判 FAIL、也不把它说成 app 崩溃。证据不齐才真是卡死，判 FAIL。
    $running = Get-Process -Name $exeName -ErrorAction SilentlyContinue
    if ($running) {
        if ($chainDone) {
            Write-Host '==> 关窗链已收尾；进程仍挂起（UWP 平台未立即终止，属正常）。脚手架清理，非 app 崩溃'
        } else {
            Write-Host '==> 超时且关窗链未收尾，判定 FAIL；脚手架清理残留进程'
        }
        $running | Stop-Process -Force -ErrorAction SilentlyContinue
    }
}

# ---- 7. 归档 + 判定 ----
# 判定口径：**以包内 LocalState 的日志为准**（$localLog 已在第 6 节定义）。UWP 应用的
# Path.GetTempPath() 落在 %LOCALAPPDATA%\Packages\<pfn>\TempState，不是宿主进程的
# %TEMP%；Evidence 两边都写，但宿主这边常因目录不存在而拿不到，早期版本因此一直在
# 判定空文件（全项 FAIL）。
$runLog = Join-Path $outDir 'lifecycle-run.log'
if (Test-Path $localLog) { Copy-Item $localLog $runLog -Force }
elseif (Test-Path $tempLog) { Copy-Item $tempLog $runLog -Force }
Write-Host "==> 证据日志: $runLog（源: $(if (Test-Path $localLog) { 'LocalState' } else { 'host temp' })）"

$text = if (Test-Path $runLog) { Get-Content $runLog -Raw } else { '' }

function Has([string]$pattern) { $text -match $pattern }

$checks = [ordered]@{
    'Main 起跑'              = Has 'MAIN thread='
    '应用启动链（OnLaunched→挂载）' = Has 'ROOT_RENDER#1'
    'UI 线程 dispatcher'      = Has 'UI_THREAD dispatcher=non-null'
    # DispatcherQueue 回改的验证点：跨线程 TryEnqueue 必须落回 UI 线程。
    # 之前误改成 CoreDispatcher 时这条断言没有对应证据。
    '跨线程调度回 UI 线程'       = Has 'DQ_ENQUEUE landed=True onUiThread=True'
    '状态更新'                = Has 'STATE_SET tick='
    # 以下三项属于"自动退出时间线"的收尾证据：交互常驻模式下时间线不摘子树、不关窗，
    # 不会触发，故交互模式判为 N/A（通过），只有 -AutoExit/-DebugAuto 才纳入判定。
    '子树卸载 cleanup'        = if ($interactive) { $true } else { Has 'CHILD_CLEANUP' }
    '卸载后无强引用'           = if ($interactive) { $true } else { Has 'GC_PROBE childAlive=False' }
    '窗口关闭事件'             = if ($interactive) { $true } else { Has 'EVT_WINDOW_CLOSED' }
    # 关窗链完整收尾：平台挂起信号 + 窗口已注销 + 托管收尾跑完。
    # 不再要求"进程消失"（UWP 平台按需终止挂起应用，进程存活不是错误），也不再把
    # APP_EXITING 当证据 —— 那是 app 主动 Application.Exit() 的自杀信号，不是干净退出。
    # 交互模式（常驻）下此判据不适用，直接视为通过（窗口本就该一直开着）。
    '关窗链完整收尾'           = if ($interactive) { $true } else { (Has 'APP_SUSPENDING') -and (Has 'EVT_WINDOW_CLOSED') -and (Has 'ROOT_CLEANUP') }
    '无未处理异常'             = -not (Has 'APPDOMAIN_UNHANDLED|MAIN_THROW|UNOBSERVED_TASK')
}

if ($Activate -eq 'protocol') {
    # 非 Launch 激活的判据：载荷识别成 Protocol，且界面真的起来了（ROOT_RENDER#1 已在上面判过）。
    $checks['协议激活载荷'] = Has 'ACT_MOUNT kind=Protocol'
    $checks['协议 URI 透传'] = Has 'args=reactorlifecycle:probe'
}

# 框架侧生命周期事件挂钩（挂上即可证明 ReactorApplication 已把 Application 事件转出来；
# 真触发需要系统下手，不在本轮判定范围内）。
$checks['框架生命周期事件已挂载'] = Has 'REACTOR_LIFECYCLE_EVENTS_HOOKED'

if ($DebugAuto) {
    # 自动调试模式的判据：全量桥接动作都被驱动、且新桥接的 CoreWindow/ApplicationView
    # API 真的执行了（证据里出现对应日志），没有任何 DBG_*_THROW。
    $checks['调试: DumpHWND 已跑']        = Has 'DBG_AUTO_STATUS 已 dump HWND'
    $checks['调试: SetTitle 已跑']        = Has 'DBG_AUTO_STATUS SetTitle'
    $checks['调试: Resize 已跑']          = Has 'DBG_AUTO_STATUS SetSize'
    $checks['调试: Presenter 已跑']       = Has 'DBG_AUTO_STATUS Update Presenter='
    $checks['调试: 还原演示者已跑']        = Has 'DBG_RESTORE_PRESENTER kind=Overlapped'
    $checks['调试: 扩展标题栏已跑']        = Has 'DBG_EXTEND_TITLEBAR extend=True'
    # 12 个槽各用互不相同的颜色写入再逐槽读回：不只是"日志里有这一行"，
    # 而是要求 12/12 全对且没有任何一个槽标 MISMATCH（能抓出位置错位）。
    $checks['调试: 12 色槽逐槽比对全对']   = Has 'DBG_TITLEBAR_SLOTS tag=roundtrip matched=12/12'
    $checks['调试: 无配色串槽']            = -not (Has 'DBG_TITLEBAR_SLOT .*MISMATCH')
    $checks['调试: Dark 主题翻译 12/12']   = Has 'DBG_TITLEBAR_SLOTS tag=theme-dark matched=12/12'
    $checks['调试: 扩展态透明分支 12/12']  = Has 'DBG_TITLEBAR_SLOTS tag=theme-dark-extended matched=12/12'
    $checks['调试: 命令式态不被 Update 覆盖'] = Has 'DBG_EXTEND_OWNERSHIP .*held=True'
    $checks['调试: 标题栏颜色按官方 API 重置']  = Has 'DBG_TITLEBAR_COLORS_RESET nulls=12/12 allNull=True'
    $checks['调试: 几何度量已读']          = Has 'DBG_METRICS bounds='
    $checks['调试: 度量事件已订阅']        = Has 'DBG_METRICS_EVENT_SUBSCRIBED'
    $checks['调试: 启动几何往返已跑']      = Has 'DBG_PREFERRED_LAUNCH before='
    # 关闭链：Cancel 必须真的守住窗口；正式关闭只能再触发一次 Closing / 一次 Closed，
    # 理由保持 AppClosed（Consolidated 不得覆写成 UserClosed、也不得二次触发 Closing）；
    # 平台开关被 CloseNativeWindowOnce 按 ShutdownPolicy 重写（哨兵 false → True），
    # 证明走的是主视图 TryConsolidateAsync 分支而非 Window.Close()/强退兜底。
    $checks['调试: 关闭链 Cancel 守住窗口'] = Has 'DBG_CLOSE_CHAIN_CANCEL fired=1 reason=AppClosed keptWindow=True closedCount=0'
    $checks['调试: 关闭链走主视图合并分支'] = Has 'DBG_CLOSE_CHAIN_FINAL .*terminateFlag=True'
    $checks['调试: 关闭链事件不重复']       = Has 'DBG_CLOSE_CHAIN_FINAL closingCount=2 closedCount=1 reason=AppClosed'
    # 剩余窗口 API：ApplicationView 只读状态 / 能力探测 / 往返写入 / 两个平台变更事件。
    # minSizeCalled=True 只证明 SetPreferredMinSize 调用成功 —— UWP 没有读侧 API
    # （B-008），不冒充"读回验证"。两个 EVT 判据是真实到达，不只是订阅成功。
    $checks['调试: 窗口只读状态已读']        = Has 'DBG_WINDOW_APIS_STATE id='
    $checks['调试: 剩余 API 往返还原']        = Has 'DBG_WINDOW_APIS_ROUNDTRIP .*restored=True'
    $checks['调试: 最小尺寸已调用']           = Has 'DBG_WINDOW_APIS_MISC .*minSizeCalled=True'
    $checks['调试: 平台变更事件已订阅']        = Has 'DBG_WINDOW_APIS_EVENTS subscribed=3/3'
    $checks['调试: VisibleBoundsChanged 已触发'] = Has 'DBG_WINDOW_APIS_EVT visibleBounds='
    $checks['调试: VisibilityChanged 已触发'] = Has 'DBG_WINDOW_APIS_EVT visibility='
    $checks['调试: 标题栏显隐事件已触发']    = Has 'DBG_WINDOW_APIS_EVT titleBarVisible='
    # 标题栏配色（重写）：主判据是**直接读平台** ApplicationViewTitleBar 的 12 个原生
    # 属性逐槽比对，不再拿框架自报的计数器当"改对了"的证据。每个动作都必须 12/12
    # 全对；官方还原（无 ResetToDefault）要求 12 槽全 null；计数器只用来交叉验证
    # 「一次逻辑改色 = 一次整组提交 12 槽」以及全局不变量 writes == 12 * commits，
    # 后者能抓出分批写 / 漏写 / 半套还原。
    $checks['调试: 设色整组读回 12/12']         = Has 'DBG_TB_COMMIT_SET matched=12/12 nulls=0/12 writes=12 commits=1'
    $checks['调试: 重复设色零写入且值不变']     = Has 'DBG_TB_COMMIT_REPEAT matched=12/12 nulls=0/12 writes=0 commits=0'
    $checks['调试: 无关 Update 零写入且值不变'] = Has 'DBG_TB_COMMIT_UPDATE matched=12/12 nulls=0/12 writes=0 commits=0'
    $checks['调试: Reset 走官方全 null 还原']   = Has 'DBG_TB_COMMIT_RESET matched=12/12 nulls=12/12 writes=12 commits=1'
    $checks['调试: 完整还原标题栏 12 槽']       = Has 'DBG_TB_COMMIT_FULL_RESET matched=12/12 nulls=12/12 writes=12 commits=1'
    $checks['调试: 完整还原撤销扩展与主题']     = Has 'DBG_TB_COMMIT_FULL_RESET_STATE extend=False specExtend=False specTheme=null'
    $checks['调试: 每次提交恒写齐 12 槽']       = Has 'DBG_TB_INVARIANT .*ratioOk=True'
    # 窗口级材质只接 Mica 与 HostBackdrop 亚克力。应用内亚克力（Backdrop 源）是
    # XAML 元素级画刷，枚举项已删除，窗口根背景上出现即判违规。
    # 下面这条只验「平台主题资源基线」存在且是 HostBackdrop，不代表框架用它：
    # 按 UWP-Blank-Template，框架必须自建画刷，见随后三条判据。
    $checks['调试: 平台窗口亚克力资源基线为 HostBackdrop'] = Has 'DBG_BACKDROP_RESOURCES window=AcrylicBrush/src=HostBackdrop enumHasAcrylicThin=False'
    # 模板配方：App.xaml.cs:118-129 自建 AcrylicBrush，HostBackdrop +
    # 按主题 TintColor(#FF202020/#FFF3F3F3) + TintOpacity 0.8 + 同色 FallbackColor。
    # 平台共享资源是 #FF1C1C1C/0.8/#FF1F1F1F，不可改、不随应用主题重解析。
    $checks['调试: 亚克力用模板自建配方']      = Has 'DBG_BACKDROP_DESKTOP_ACRYLIC .*ownBrush=True .*templateRecipe=True .*tintMatchesTheme=True'
    $checks['调试: 亚克力 tint 为模板主题色']   = Has 'DBG_BACKDROP_DESKTOP_ACRYLIC .*tint=#FF(202020|F3F3F3) tintOpacity=0\.80 fallback=#FF(202020|F3F3F3)'
    $checks['调试: 亚克力稳态仍为模板配方']    = Has 'DBG_BACKDROP_ACRYLIC_SETTLED .*recipeOk=True'
    $checks['调试: 应用内亚克力枚举项已删除']      = -not (Has 'ACRYLIC_THIN|enumHasAcrylicThin=True|BackdropKind\.AcrylicThin')
    $checks['调试: 应用内亚克力未用于窗口']        = -not (Has 'DBG_BACKDROP_VIOLATION_')
    # hostBg 不能断言为 null：实测 BackdropMaterial 置位后 WinUI 2 会自己往宿主写
    # 一个 SolidColorBrush/#00000000（alpha=0）的透明画刷。要求「透明」而不是「null」，
    # 既符合官方 "the background must be transparent"，也不钉死平台实现细节。
    $checks['调试: Mica 附加属性与透明宿主']  = (Has 'DBG_BACKDROP_MICA .*micaAttached=True hostBg=(null|SolidColorBrush/#00[0-9A-F]{6}/op=1)') -and (Has 'DBG_BACKDROP_MICA .*windowStable=True rootRestored=True')
    $checks['调试: 重复设 Mica 不重建宿主']   = Has 'DBG_BACKDROP_MICA_REPEAT hostStable=True'
    $checks['调试: 桌面亚克力为 HostBackdrop'] = Has 'DBG_BACKDROP_DESKTOP_ACRYLIC .*micaAttached=False .*source=HostBackdrop .*inAppAcrylicAtWindow=False'
    $checks['调试: MicaAlt 降级落到 Mica']    = Has 'DBG_BACKDROP_MICA_ALT .*micaAttached=True'
    $checks['调试: 清除材质撤销宿主与画刷']   = Has 'DBG_BACKDROP_NONE .*micaAttached=False .*brush=null'
    $checks['调试: 材质现场已还原']           = Has 'DBG_BACKDROP_RESTORED'
    # 2026-11-05 所有权修正：Mica 附加属性与材质画刷必须同落在宿主 Control
    # （WinUI 2 接管它的 Background），内容槽 Border 恒透明；亚克力画刷对象跨
    # 任意次切换复用，避免重建合成效果产生空帧。
    $checks['调试: 材质画刷落在宿主而非内容槽'] = (Has 'DBG_BACKDROP_DESKTOP_ACRYLIC .*brush=AcrylicBrush') -and (Has 'DBG_BACKDROP_MICA .*slotBg=null') -and (Has 'DBG_BACKDROP_DESKTOP_ACRYLIC .*slotBg=null') -and (Has 'DBG_BACKDROP_NONE .*slotBg=null')
    $checks['调试: 内容槽跨所有材质恒透明']     = -not (Has 'DBG_BACKDROP_[A-Z_]+ .*slotBg=(?!null)')
    $checks['调试: 亚克力画刷跨切换复用']       = Has 'DBG_BACKDROP_BRUSH_REUSE same=True'
    # 遮挡/丢内容回归：稳态下宿主模板已应用、命中链里仍能点到 Button；
    # 反复切换材质后真实内容根必须还是启动时的 root0（宿主不能套宿主）。
    # 命中链跟第一个真实 Button 的中心走，不再固定取窗口中心（resize 后中心是空白区）。
    $checks['调试: Mica 稳态内容可见可命中']  = (Has 'DBG_BACKDROP_STEADY .*tree=count=[1-9]') -and (Has 'DBG_BACKDROP_STEADY .*buttons=[1-9]') -and (Has 'DBG_BACKDROP_STEADY .*hit=count=[1-9].*Button')
    $checks['调试: 反复切材质内容根不丢']    = (Has 'DBG_BACKDROP_STRESS_MICA .*rootRestored=True') -and (Has 'DBG_BACKDROP_STRESS_NONE .*rootRestored=True')
    $checks['调试: 材质切换不抛内容根异常']  = -not (Has 'STACK .*BackdropApplier')
    # 稳定根：Window.Content 只有一个所有者，跨任意帧 / 任意材质切换引用不变；
    # 真实点击（状态更新 → 重渲染）之后可视树里仍必须数得出 Button。
    $checks['调试: 窗口根跨材质切换稳定']   = (Has 'DBG_BACKDROP_MICA .*windowStable=True') -and (Has 'DBG_BACKDROP_STRESS_NONE .*windowStable=True')
    $checks['调试: 点击重渲染后内容仍在']    = (Has 'DBG_BACKDROP_CLICK .*buttons=[1-9]') -and (Has 'DBG_BACKDROP_CLICK .*windowStable=True') -and (Has 'DBG_BACKDROP_CLICK .*hit=count=[1-9].*Button')
    $checks['调试: 标题栏 12 槽读数已落地'] = (Has 'DBG_TITLEBAR_MICA_BASE ') -and (Has 'DBG_TITLEBAR_MICA_MICA ')
    # UWP 进程寿命由平台接管：框架不得在关窗链里主动 Application.Exit()/CoreApplication.Exit()。
    # CoreApplication.Exiting 就是那次自杀的信号，出现即说明又退回 Win32 式"关窗=杀进程"。
    $checks['调试: 应用未主动 Exit 自杀']     = -not (Has 'APP_EXITING CoreApplication.Exiting')
    $checks['调试: 无异常']               = -not (Has 'DBG_[A-Z_]+THROW')
}

if ($MultiView) {
    # 多视图判据：第二窗口真的开了（拓扑里两个窗口）、渲染落在另一条线程、
    # 拿到独立的 ApplicationView.Id、并且能单独关掉。
    $checks['第二窗口已开（拓扑=2）'] = Has 'MV2_OPENED id=\S+ windows=2'
    $checks['第二视图独立线程']       = Has 'MV2_ROOT_RENDER thread=\d+ sameThread=False'
    $checks['第二视图独立 ApplicationView'] = Has 'MV2_ROOT_RENDER .* appViewId=-?\d+'
    $checks['第二视图挂载']           = Has 'MV2_MOUNT'
    $checks['第二窗口可单独关闭']      = Has 'MV2_CLOSED windows=1'
}

Write-Host ''
Write-Host '==> 生命周期检查项：'
$checks.GetEnumerator() | ForEach-Object {
    Write-Host ("    [{0}] {1}" -f $(if ($_.Value) { 'PASS' } else { 'FAIL' }), $_.Key)
}

$verdict = -not ($checks.Values -contains $false)
Write-Host ''
Write-Host "==> VERDICT: $(if ($verdict) { 'PASS' } else { 'FAIL' })"
if (-not $verdict) { exit 1 }
exit 0
