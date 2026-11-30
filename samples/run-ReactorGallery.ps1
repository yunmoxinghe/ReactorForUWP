# 跑 ReactorGallery（官方 WinUI Gallery 的 Reactor+UWP 移植版）。
#
# 为什么不用 samples/run.ps1：那个脚本按 `samples/Reactor.$Project`（Reactor.Gallery / Reactor.Template）
# 命名，而本工程目录是 `samples/ReactorGallery`（无点）、exe 是 `ReactorGallery.exe`，命名对不上。
# 这里的逻辑与 run.ps1 等价（CLI 构建只出 exe/dll，不出 AppxManifest.xml / pri / winmd，
# 所以松散注册前要先补清单、拷资源、生成 resources.pri），但名字全部按 ReactorGallery 写死。
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File samples/run-ReactorGallery.ps1            # x64 / Debug
#   powershell -ExecutionPolicy Bypass -File samples/run-ReactorGallery.ps1 -Platform arm64
#   powershell -ExecutionPolicy Bypass -File samples/run-ReactorGallery.ps1 -Configuration Release
#   powershell -ExecutionPolicy Bypass -File samples/run-ReactorGallery.ps1 -Aot       # x64 / Release / Native AOT publish 布局
param(
    [ValidateSet('x64', 'arm64')]
    [string]$Platform = 'x64',
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [switch]$Aot,
    # 诊断用：跳过 makepri 重生成，沿用布局里已有的 resources.pri。
    [switch]$RebuildLayout,
    [switch]$SkipPri,
    # 诊断用：不把预编译主题 XBF 注入布局（对照编译期生成字典那条路径）。
    [switch]$SkipThemeXbf
)

if ($Aot -and $Configuration -ne 'Release') { $Configuration = 'Release' }

$ErrorActionPreference = 'Stop'
# Add-AppxPackage 的进度刷屏会盖掉真正的报错。
$ProgressPreference = 'SilentlyContinue'

$repoRoot = Split-Path -Parent $PSScriptRoot
$projDir  = Join-Path $repoRoot "samples/ReactorGallery"
[xml]$projectXml = Get-Content (Join-Path $projDir 'ReactorGallery.csproj') -Raw
$targetFramework = @($projectXml.Project.PropertyGroup | ForEach-Object { $_.TargetFramework } | Where-Object { $_ }) | Select-Object -Last 1
if (-not $targetFramework) { throw '无法从 ReactorGallery.csproj 读取 TargetFramework' }
$tfmBaseDir = Join-Path $projDir "bin/$Platform/$Configuration/$targetFramework"
$tfmDir   = Join-Path $tfmBaseDir "win-$Platform"
# Framework MSBuild 与带 RuntimeIdentifier 的 SDK build 可能分别输出到 TFM 根目录或 RID 子目录。
# 两者都存在时按 EXE 时间选择本轮最新输出，避免误部署旧的 win-$Platform 副本。
if (-not $Aot) {
    $latestExe = @($tfmDir, $tfmBaseDir) |
        ForEach-Object { Join-Path $_ 'ReactorGallery.exe' } |
        Where-Object { Test-Path $_ } |
        ForEach-Object { Get-Item $_ } |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1
    if ($latestExe) { $tfmDir = $latestExe.DirectoryName }
}
# Native AOT 的 publish 产物在 publish/ 子目录；普通 build 直接用 TFM 布局。
$layout   = if ($Aot) { Join-Path (Join-Path $tfmBaseDir "win-$Platform") 'publish' } else { $tfmDir }
$manifest = Join-Path $layout "AppxManifest.xml"
$srcManifest = Join-Path $projDir "Package.appxmanifest"
$exe      = Join-Path $layout "ReactorGallery.exe"

if (-not (Test-Path $exe)) {
    $hint = if ($Aot) {
        "dotnet publish samples/ReactorGallery/ReactorGallery.csproj -c Release -p:Platform=$Platform -p:RuntimeIdentifier=win-$Platform -p:ReactorAot=true"
    } else {
        "dotnet build samples/ReactorGallery/ReactorGallery.csproj -c $Configuration -p:Platform=$Platform -p:RuntimeIdentifier=win-$Platform"
    }
    throw "找不到 $exe`n先构建：$hint"
}
$flavor = if ($Aot) { "$Configuration / Native AOT" } else { $Configuration }
Write-Host "==> 布局 $layout（$flavor）"

# ---- 1. 布局成型由构建负责，这里只校验 ----
# 原来这里是手工补偿：从 Package.appxmanifest 生成 AppxManifest.xml、把 Images/Assets
# 拷进 win-<platform> 布局、然后 makepri。现在全在构建里：
# src/Reactor/build/Reactor.UwpLayout.targets 在 dotnet build 收尾时调同一份实现
# （Reactor.UwpLayout.ps1），语义照官方打包链 _GenerateAppxManifest /
# _CopyFilesToLayout / _GenerateProjectPriFileCore ——先合成、后展开，不再"扫目录 +
# 合并库 PRI"同一步做（那是 PRI175/277 的来源）。
#
# 脚本只校验布局是否成型；没成型只有一种可能：这次没重新构建。
$manifest = Join-Path $layout 'AppxManifest.xml'
if (-not (Test-Path $manifest)) {
    $priHint = "dotnet build samples/ReactorGallery/ReactorGallery.csproj -c $Configuration -p:Platform=$Platform -p:RuntimeIdentifier=win-$Platform"
    Write-Host '布局里没有 AppxManifest.xml，先构建：'
    Write-Host "  $priHint"
    throw "布局未成型（构建时若加了 -p:ReactorGenerateUwpLayout=false，改用 -RebuildLayout 兜底）"
}

# 预编译主题字典（XBF）由**库侧**注入：Reactor 库自带这份预编译产物，
# build/Reactor.ThemeXbf.targets 把它拷到应用输出根（= 包根），
# makepri 随后把它索引成 Files/ReactorThemeOverrides.xbf，
# Application.LoadComponent 用 ms-appx:///ReactorThemeOverrides.xaml 走 XBF 快路径。
#
# 脚本本身不再注入这个文件——消费方零配置是这一轮改动的目的。
# -SkipThemeXbf 仍然有用：A/B 时它把布局根那份删掉，强制走「编译期生成字典」那条路径。
$layoutXbf = Join-Path $layout "ReactorThemeOverrides.xbf"
if ($SkipThemeXbf) {
    if (Test-Path $layoutXbf) { Remove-Item $layoutXbf -Force }
    Write-Host "==> -SkipThemeXbf：移除布局根的主题 XBF（走编译期生成路径）"
} elseif (Test-Path $layoutXbf) {
    Write-Host "==> 主题 XBF 已就位（库侧注入）：$layoutXbf"
} else {
    Write-Host "==> 注意：布局根没有主题 XBF，将走编译期生成路径"
}

# ---- 2. resources.pri：缺它必闪退（0xc000027b），这是本脚本以前漏掉的关键一步 ----
# dotnet build 产出的布局里，WinUI 2 的 XamlControlsResources 懒加载字典要靠它：
# 构造阶段能过，直到首帧 mount 第一次解析 ms-appx:///...（Style / ThemeResource /
# 控件默认样式）才去读 resources.pri；找不到就抛 stowed exception →
# Windows.UI.Xaml.dll 0xc000027b fail-fast，托管侧连异常都捕获不到（证据日志停在
# HomePage 首帧、无 FIRST_CHANCE）。实测 WER minidump 留 `0,80070002,<layout>\resources.pri`。
#
# 现在它由构建产出（同一份实现，见 src/Reactor/build/Reactor.UwpLayout.ps1）。
# 脚本只在布局被自己改过（-SkipThemeXbf 删了主题 XBF）或显式要求时重扫。
$priPath = Join-Path $layout 'resources.pri'
$layoutTouched = $SkipThemeXbf
if ($SkipPri) {
    if (-not (Test-Path $priPath)) { throw "-SkipPri 指定了但布局里没有 $priPath" }
    Write-Host "==> 沿用已有 resources.pri（-SkipPri）"
} elseif ($layoutTouched -or $PriOnly -or $RebuildLayout -or -not (Test-Path $priPath)) {
    . (Join-Path $repoRoot 'tools/Build-AppPri.ps1')
    $priInfo = Update-UwpAppLayout -ProjectDir $projDir -Layout $layout -Platform $Platform `
        -AssemblyName 'ReactorGallery' -DefaultLanguage 'en-US'
    Write-Host "==> resources.pri 已重建（layout $($priInfo.Pri.Layout) / resw $($priInfo.Pri.Resw) / 类库 pri $($priInfo.Pri.LibPri)）"
} else {
    Write-Host "==> 沿用构建产出的 resources.pri（$((Get-Item $priPath).LastWriteTime.ToString('HH:mm:ss'))）"
}

# ---- 3. 先卸掉同 Identity 的旧注册（换目录或重构建后避免冲突） ----
[xml]$manifestXml = Get-Content $manifest
$identity = $manifestXml.Package.Identity.Name
$old = Get-AppxPackage -Name $identity -ErrorAction SilentlyContinue
if ($old) {
    Write-Host "==> remove old registration: $($old.PackageFullName)"
    $old | Remove-AppxPackage
}

Write-Host "==> register (loose) $identity"
Add-AppxPackage -Register $manifest | Out-Null

$pkg = Get-AppxPackage -Name $identity
if (-not $pkg) { throw "注册后仍查不到包，看上面的部署报错" }

# ---- 4. 激活：用 IApplicationActivationManager（与 UwpLifecycleProbe 跑通的那条路一致） ----
# 旧写法 `Start-Process explorer.exe shell:AppsFolder\...` 不可靠：explorer 是个
# 已有的进程，Start-Process 返回不代表 shell 真去激活了包；实测那次既没有进程、
# 也没有崩溃事件、也没有 AppModel 激活记录——应用压根没起来。
# ActivateApplication 会同步返回 hr（激活失败的 HRESULT 直接可见）与 pid。
# 清掉上一轮启动日志，保证读到的都是本次激活写下的；记录基线时间用于核对崩溃事件。
$startupLog = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState\startup.log"
if (Test-Path $startupLog) { Remove-Item $startupLog -Force }
$launchTime = Get-Date

Write-Host "==> activate $($pkg.PackageFamilyName)!App"
Add-Type -Namespace Win32Gallery -Name AppLauncher -MemberDefinition @'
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
        return string.Format("hr=0x{0:X8} pid=0 (COMException: {1})", ex.ErrorCode, ex.Message);
    }
}

// 端到端墙钟：UWP 窗口由 ApplicationView 托管，Get-Process.MainWindowHandle
// 恒为 0，只能枚举顶层窗口按 pid + IsWindowVisible 判定「用户看见窗口」的时刻。
public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
[DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
[DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
'@
$aumid = "$($pkg.PackageFamilyName)!App"
$tActivate = Get-Date
$actResult = [Win32Gallery.AppLauncher]::Activate($aumid, $null)
Write-Host "==> ActivateApplication: $actResult"

# ---- 5. 验收：启动日志 + 进程 + 事件日志增量 ----
# 入口外壳（UWP 重写，登记在案）只在包私有 LocalState 写 MAIN / RUN_BEGIN /
# RUN_RETURNED，异常时写 RUN_THROW。官方示例里一个埋点都没有。
# 早期把日志写仓库根目录 + catch{} 吞异常，导致"日志不存在"什么都证明不了。

# 5a. 端到端墙钟：从 ActivateApplication 到「属于本进程的可见顶层窗口」。
# 库内部日志只覆盖 MAIN -> THEME_RESOLVE，既没算激活/进程加载，也没算首帧；
# 用户感知的是整段，所以这里补上外部视角的终点。轮询与原本的 5 秒等待合并，
# 不额外增加部署耗时。
$appPid = 0
if ($actResult -match 'pid=(\d+)') { $appPid = [uint32]$Matches[1] }
$tWindow = $null
$pollMs = 0
if ($appPid -gt 0) {
    $global:measurePid = $appPid
    $global:measureFound = $false
    $enumCb = [Win32Gallery.AppLauncher+EnumWindowsProc]{
        param([IntPtr]$hWnd, [IntPtr]$lParam)
        [uint32]$winPid = 0
        [void][Win32Gallery.AppLauncher]::GetWindowThreadProcessId($hWnd, [ref]$winPid)
        if ($winPid -eq $global:measurePid -and
            [Win32Gallery.AppLauncher]::IsWindowVisible($hWnd)) {
            $global:measureFound = $true
            return $false
        }
        return $true
    }
    $poll = [Diagnostics.Stopwatch]::StartNew()
    while (-not $global:measureFound -and $poll.ElapsedMilliseconds -lt 15000) {
        [void][Win32Gallery.AppLauncher]::EnumWindows($enumCb, [IntPtr]::Zero)
        if (-not $global:measureFound) { Start-Sleep -Milliseconds 10 }
    }
    $pollMs = $poll.ElapsedMilliseconds
    if ($global:measureFound) { $tWindow = Get-Date }
}
# 仍等够 5 秒，让延迟诊断（1s 定时器 + 250ms 状态机）写完日志。
$remaining = 5 - [int][math]::Floor($pollMs / 1000)
if ($remaining -gt 0) { Start-Sleep -Seconds $remaining }
Write-Host ""
if (Test-Path $startupLog) {
    Write-Host "==> startup log: $startupLog"
    Get-Content $startupLog | ForEach-Object { Write-Host "    $_" }
} else {
    Write-Host "==> startup log MISSING: $startupLog（进程可能在托管代码之前就没起来）"
}

$procs = @(Get-Process ReactorGallery -ErrorAction SilentlyContinue |
           Where-Object StartTime -ge $launchTime.AddSeconds(-2))
if ($procs.Count -gt 0) {
    $procs | Select-Object Id, Responding, MainWindowTitle | Format-Table -AutoSize | Out-String -Width 160 |
        ForEach-Object { Write-Host $_ }
} else {
    Write-Host "==> 没有找到本次启动的进程"
}

$crashes = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $launchTime; Id = 1000, 1001 } `
             -ErrorAction SilentlyContinue | Where-Object Message -Match 'ReactorGallery|b3e5d2a4')
Write-Host "==> 本次激活之后的崩溃事件：$($crashes.Count)"
foreach ($c in $crashes) {
    $m = ($c.Message -replace "`r`n", ' ') -replace '\s+', ' '
    Write-Host "    $($c.TimeCreated.ToString('HH:mm:ss')) $($m.Substring(0, [Math]::Min(220, $m.Length)))"
}

# ---- 6. 端到端分解 ----
# 把外部墙钟与 startup.log 的内部时间戳对齐，避免只报「库内一小段变快了」
# 却与用户看到的整段启动体验脱节。
if ($tWindow -and (Test-Path $startupLog)) {
    $logLines = @(Get-Content $startupLog)
    function Get-LogTime([string]$pattern) {
        $hit = $logLines | Where-Object { $_ -match $pattern } | Select-Object -First 1
        if ($hit -and $hit -match '^\[(\d{2}:\d{2}:\d{2}\.\d{3})\]') {
            return [datetime]::ParseExact($Matches[1], 'HH:mm:ss.fff', $null)
        }
        return $null
    }
    $tMain = Get-LogTime '] MAIN'
    $tResolve = Get-LogTime '] THEME_RESOLVE'
    $total = [int]($tWindow - $tActivate).TotalMilliseconds
    $preMain = if ($tMain) { [int]($tMain - $tActivate).TotalMilliseconds } else { -1 }
    # 窗口创建由 Window.Activate() 决定，诊断回调是排进 UI 队列的，可能晚于
    # 窗口出现；所以主分解用 MAIN->window，不用会给出负值的 RESOLVE->window。
    $appToWindow = if ($tMain) { [int]($tWindow - $tMain).TotalMilliseconds } else { -1 }
    $inApp = if ($tMain -and $tResolve) { [int]($tResolve - $tMain).TotalMilliseconds } else { -1 }
    Write-Host "==> END_TO_END activate->window=${total}ms  (process-activation=${preMain}ms, MAIN->window=${appToWindow}ms; MAIN->THEME_RESOLVE=${inApp}ms)"
} elseif (-not $tWindow) {
    Write-Host "==> END_TO_END 未捕获到可见窗口（15s 超时，pid=$appPid）"
}

Write-Host ""
Write-Host "==> done. 包状态：$($pkg.Status)"
