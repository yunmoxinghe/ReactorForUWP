# 多视图探针运行器：构建 UwpMultiViewProbe -> 松散注册 -> 激活 -> 回读包内证据 -> 判定。
#
# 部署流程与 UwpLifecycleProbe\run-probe.ps1 完全同源（那份的注释已把 makepri /
# 松散注册 / AUMID 激活的来龙去脉写清），这里只换工程名、证据文件与判定条件。
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File UwpMultiViewProbe\run-multiview.ps1
#   powershell -ExecutionPolicy Bypass -File UwpMultiViewProbe\run-multiview.ps1 -SkipBuild
param(
    [ValidateSet('x64', 'arm64')]
    [string]$Platform = 'x64',
    [switch]$SkipBuild
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$projDir   = $PSScriptRoot
$repoRoot  = Split-Path -Parent $projDir
$outDir    = Join-Path $repoRoot 'artifacts/p3-multiview'
$tfm       = 'net10.0-windows10.0.26100.0'
$srcManifest = Join-Path $projDir 'Package.appxmanifest'
$exeName   = 'UwpMultiViewProbe'

New-Item -ItemType Directory -Force -Path $outDir | Out-Null

# ---- 1. 构建（必须 VS MSBuild）----
# App.xaml 是 ApplicationDefinition，需要 XAML 编译器生成 App.g.cs（含 Main）与
# XamlTypeInfo.g.cs。dotnet CLI 不跑这段：它会报 CS5001（没有 Main）+
# CS0103（InitializeComponent 不存在），obj 里也不会出现任何 .g.cs。
# RuntimeIdentifiers 收紧成单一 RID：工程声明 win-x64;win-arm64，restore 会连
# arm64 和 Graph 里带出的 win-x86 一起拉，本机缓存缺的那几个一走网络整批失败。
if (-not $SkipBuild) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $msbuild = if (Test-Path $vswhere) {
        & $vswhere -latest -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
    } else { $null }
    if (-not $msbuild) { throw '找不到 VS MSBuild' }

    Write-Host "==> MSBuild: $msbuild"
    & $msbuild (Join-Path $projDir 'UwpMultiViewProbe.csproj') `
        /nologo /m /v:m /restore `
        /p:Configuration=Debug "/p:Platform=$Platform" "/p:RuntimeIdentifier=win-$Platform" `
        "/p:RuntimeIdentifiers=win-$Platform" `
        /clp:Verbosity=minimal 2>&1 |
        Tee-Object -FilePath (Join-Path $outDir 'build.log')
    if ($LASTEXITCODE -ne 0) { throw "构建失败（exit=$LASTEXITCODE），见 $outDir\build.log" }
}

# ---- 2. 布局 ----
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

# ---- 3. Assets + resources.pri ----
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

$priPath = Join-Path $layout 'resources.pri'
if (-not (Test-Path $priPath)) {
    $makepri = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin\10.0.26100.0\x64\makepri.exe'
    if (-not (Test-Path $makepri)) {
        $makepri = Get-ChildItem (Join-Path $env:USERPROFILE '.nuget\packages\microsoft.windows.sdk.buildtools') `
            -Recurse -Filter 'makepri.exe' -ErrorAction SilentlyContinue |
            Where-Object FullName -Match '\\x64\\' | Select-Object -First 1 -ExpandProperty FullName
    }
    if (-not $makepri) { throw '找不到 makepri.exe' }

    [xml]$manifestForName = Get-Content $srcManifest
    $priName = $manifestForName.Package.Identity.Name
    $configPath = Join-Path $layout 'priconfig.xml'
    & $makepri createconfig /cf $configPath /dq zh-CN /o | Out-Null
    & $makepri new /pr $layout /cf $configPath /of $priPath /in $priName /o | Out-Null
    if (-not (Test-Path $priPath)) { throw "makepri 未生成 $priPath" }
    Write-Host "==> resources.pri 已生成（makepri）"
}

# ---- 4. 安装 ----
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
$localLog = Join-Path $probeLocalState 'multiview.log'
if (Test-Path $localLog) { Remove-Item $localLog -Force }

# ---- 5. 激活 ----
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

public static string Activate(string aumid) {
    var mgr = (IApplicationActivationManager)new ApplicationActivationManager();
    uint pid;
    try {
        int hr = mgr.ActivateApplication(aumid, null, 0, out pid);
        return string.Format("hr=0x{0:X8} pid={1}", hr, pid);
    } catch (System.Runtime.InteropServices.COMException ex) {
        return string.Format("hr=0x{0:X8} pid=0", ex.ErrorCode);
    }
}
'@
$aumid = "$($pkg.PackageFamilyName)!App"
$actResult = [Win32Probe.AppLauncher]::Activate($aumid)
Write-Host "==> ActivateApplication: $actResult"

# ---- 6. 轮询 ----
$deadline = (Get-Date).AddSeconds(40)
while ((Get-Date) -lt $deadline) {
    if (Test-Path $localLog) {
        $content = Get-Content $localLog -Raw -ErrorAction SilentlyContinue
        if ($content -match 'PROCESS_EXIT|EXIT_INVOKED') { Start-Sleep -Milliseconds 800; break }
    }
    if (-not (Get-Process -Name $exeName -ErrorAction SilentlyContinue) -and (Test-Path $localLog)) {
        Start-Sleep -Milliseconds 1200
        break
    }
    Start-Sleep -Milliseconds 300
}

$running = Get-Process -Name $exeName -ErrorAction SilentlyContinue
$processGone = $true
if ($running) {
    Write-Host '==> 超时未自退出，终止进程'
    $running | Stop-Process -Force -ErrorAction SilentlyContinue
    $processGone = $false
}

# ---- 7. 归档 + 判定 ----
$runLog = Join-Path $outDir 'multiview-run.log'
if (Test-Path $localLog) { Copy-Item $localLog $runLog -Force }
Write-Host "==> 证据日志: $runLog"

$text = if (Test-Path $runLog) { Get-Content $runLog -Raw } else { '' }

function Has([string]$pattern) { $text -match $pattern }

$checks = [ordered]@{
    # App.xaml 形态下入口是 XAML 编译器生成的 Main，日志里没有 MAIN 行；以
    # APP_CTOR + INITIALIZE_COMPONENT_OK 作为"应用起来了"的证据。
    '应用启动（App.xaml 装配）'   = (Has 'APP_CTOR thread=') -and (Has 'INITIALIZE_COMPONENT_OK')
    '视图 A 内容就绪'            = Has 'VIEW_A_CONTENT_OK'
    'CreateNewView 成功'         = Has 'MV_NEWVIEW_CREATED ok=True'
    '视图 B 非主视图'             = Has 'MV_B_IDENTITY isHosted=.* isMain=False'
    '视图 B 独立 UI 线程'         = Has 'MV_B_THREAD thread=\d+ .* sameThreadAsA=False'
    'Window.Current 为 per-view' = Has 'MV_B_WINDOW_CURRENT null=False sameAsA=False'
    '视图 B 独立 HWND'            = Has 'MV_B_HWND b=0x[1-9A-Fa-f][0-9A-Fa-f]* a=0x[1-9A-Fa-f][0-9A-Fa-f]* sameAsA=False'
    '视图 B 可构造 XAML + 控件'    = Has 'MV_B_CONTENT_OK'
    '视图 B 独立 ApplicationView' = Has 'MV_B_READY appViewId=\d+ sameAsA=False'
    'TryShowAsStandalone 显示'    = Has 'MV_SHOW viewId=\d+ shown=True'
    '进程干净退出'                = ($processGone -and (Has 'EXIT_INVOKED|PROCESS_EXIT'))
    '无未处理异常'                = -not (Has 'FATAL_UNHANDLED|APP_UNHANDLED|MV_B_FAILED|MV_CREATE_FAILED')
}

Write-Host ''
Write-Host '==> 多视图能力检查项：'
$checks.GetEnumerator() | ForEach-Object {
    Write-Host ("    [{0}] {1}" -f $(if ($_.Value) { 'PASS' } else { 'FAIL' }), $_.Key)
}

$verdict = -not ($checks.Values -contains $false)
Write-Host ''
Write-Host "==> VERDICT: $(if ($verdict) { 'PASS' } else { 'FAIL' })"
if (-not $verdict) { exit 1 }
exit 0
