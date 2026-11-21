# 跑纯 Reactor 版 UWPTemplate（samples/UWPTemplate.Reactor）。
#
# 与 samples/run-ReactorGallery.ps1 同形：CLI 构建只出 exe/dll，不出 AppxManifest.xml /
# resources.pri，所以松散注册前先补清单、拷资源、makepri 生成 PRI，再 Add-AppxPackage -Register。
# 测速不在这里做——用 tools/measure-app-startup.ps1 单独跑（同口径对照原模板/画廊）。
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File samples/run-UWPTemplate.Reactor.ps1
#   powershell -ExecutionPolicy Bypass -File samples/run-UWPTemplate.Reactor.ps1 -Platform arm64 -Configuration Release
#   powershell -ExecutionPolicy Bypass -File samples/run-UWPTemplate.Reactor.ps1 -Aot
param(
    [ValidateSet('x64', 'arm64')]
    [string]$Platform = 'x64',
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [switch]$Aot,
    [switch]$SkipPri,
    [switch]$SkipThemeXbf,
    [switch]$SkipAppResourcesXbf,
    [switch]$PriOnly
)

if ($Aot -and $Configuration -ne 'Release') { $Configuration = 'Release' }

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$repoRoot = Split-Path -Parent $PSScriptRoot
$projDir  = Join-Path $repoRoot "samples/UWPTemplate.Reactor"
[xml]$projectXml = Get-Content (Join-Path $projDir 'UWPTemplate.Reactor.csproj') -Raw
$targetFramework = @($projectXml.Project.PropertyGroup | ForEach-Object { $_.TargetFramework } | Where-Object { $_ }) | Select-Object -Last 1
if (-not $targetFramework) { throw '无法从 UWPTemplate.Reactor.csproj 读取 TargetFramework' }
$tfmBaseDir = Join-Path $projDir "bin/$Platform/$Configuration/$targetFramework"
$tfmDir   = Join-Path $tfmBaseDir "win-$Platform"
# Framework MSBuild 与带 RuntimeIdentifier 的 SDK build 可能分别输出到 TFM 根目录或 RID 子目录。
# 两者都存在时按 EXE 时间选择本轮最新输出，避免误部署旧的 win-$Platform 副本。
if (-not $Aot) {
    $latestExe = @($tfmDir, $tfmBaseDir) |
        ForEach-Object { Join-Path $_ 'UwpTemplateReactor.exe' } |
        Where-Object { Test-Path $_ } |
        ForEach-Object { Get-Item $_ } |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1
    if ($latestExe) { $tfmDir = $latestExe.DirectoryName }
}
# 对齐官方 csproj 后启用了 PublishProfile（win-$Platform.pubxml），其 PublishDir 为
# bin\$(Configuration)\$(TargetFramework)\$(RuntimeIdentifier)\publish\ —— **不含
# $(Platform) 层级**，与 build 输出不同。AOT publish 产物落在这里（实测 2026-11-15）。
$publishDir = Join-Path $tfmBaseDir "win-$Platform/publish"
# 兼容对齐前已部署的旧布局（带 $(Platform) 层级）：新目录没有 exe 时回退，
# 让历史包在不重新 publish 的情况下仍能做 A/B 切换。
if ($Aot -and -not (Test-Path (Join-Path $publishDir 'UwpTemplateReactor.exe'))) {
    $legacy = Join-Path $tfmDir 'publish'
    if (Test-Path (Join-Path $legacy 'UwpTemplateReactor.exe')) { $publishDir = $legacy }
}
$layout   = if ($Aot) { $publishDir } else { $tfmDir }
$manifest = Join-Path $layout "AppxManifest.xml"
$srcManifest = Join-Path $projDir "Package.appxmanifest"
$exe      = Join-Path $layout "UwpTemplateReactor.exe"

if (-not (Test-Path $exe)) {
    $hint = if ($Aot) {
        # PublishAot 现为官方同款恒 True，不再需要 -p:ReactorAot=true。
        "dotnet publish samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj -c Release -p:Platform=$Platform -p:RuntimeIdentifier=win-$Platform"
    } else {
        "dotnet build samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj -c $Configuration -p:Platform=$Platform -p:RuntimeIdentifier=win-$Platform"
    }
    throw "找不到 $exe`n先构建：$hint"
}
$flavor = if ($Aot) { "$Configuration / Native AOT" } else { $Configuration }
Write-Host "==> 布局 $layout（$flavor）"

# ---- 1. 清单：CLI 构建只出 exe/dll，没有 AppxManifest.xml，从源清单补一份可注册的 ----
if (-not (Test-Path $srcManifest)) { throw "找不到源清单 $srcManifest" }
Write-Host "==> 生成清单 $manifest"
[xml]$x = Get-Content $srcManifest
$ns = $x.Package.NamespaceURI

$x.Package.Identity.SetAttribute('ProcessorArchitecture', $Platform)
$x.Package.Applications.Application.SetAttribute('Executable', 'UwpTemplateReactor.exe')

$muxPublisher = 'CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US'
$vclibs = if ($env:REACTOR_VCLIBS_DEBUG -eq '0') {
    @{ Name = 'Microsoft.VCLibs.140.00';       Min = '14.0.33519.0' }
} else {
    @{ Name = 'Microsoft.VCLibs.140.00.Debug'; Min = '14.0.33519.0' }
}
foreach ($d in @(
    @{ Name = 'Microsoft.UI.Xaml.2.8'; Min = '8.2501.31001.0' },
    $vclibs
)) {
    $el = $x.CreateElement('PackageDependency', $ns)
    $el.SetAttribute('Name', $d.Name)
    $el.SetAttribute('MinVersion', $d.Min)
    $el.SetAttribute('Publisher', $muxPublisher)
    [void]$x.Package.Dependencies.AppendChild($el)
}
$x.Save($manifest)

# ---- 2. 资源：CLI 构建不把 Content 拷进 win-x64 布局，清单 Logo 必须在布局里 ----
foreach ($seg in @('Assets')) {
    $s = Join-Path $projDir $seg
    if (Test-Path $s) {
        $t = Join-Path $layout $seg
        New-Item -ItemType Directory -Force -Path $t | Out-Null
        Copy-Item (Join-Path $s '*') -Destination $t -Recurse -Force
        Write-Host "==> 拷 $seg -> $t"
    }
}

# MSBuild 可能只把按比例限定的资源放进 AppX 布局，而松散注册会按清单中的
# 未限定路径逐字查找。用同一应用生成的 scale-100 版本补出清单引用的基础文件名。
$assetRoot = Join-Path $layout 'Assets'
foreach ($image in @('SplashScreen', 'Square150x150Logo', 'Square44x44Logo')) {
    $baseImage = Join-Path $assetRoot "$image.png"
    if (-not (Test-Path $baseImage)) {
        $scale100 = Join-Path $assetRoot "$image.scale-100.png"
        if (Test-Path $scale100) {
            Copy-Item $scale100 $baseImage -Force
            Write-Host "==> 松散注册清单资源回退：$image.scale-100.png -> $image.png"
        } else {
            throw "清单所需图像不存在，且没有 scale-100 回退：$baseImage"
        }
    }
}

# ---- 2a. 第三方控件库（CommunityToolkit SettingsCard / SettingsExpander）的资源 ----
# NuGet 包的 .pri 里含 SettingsCard.xbf / SettingsExpander.xbf / Themes/Generic.xbf 模板，
# 以及 .xr.xml（XAML 类型注册）。CLI 构建只把 DLL 拷进布局，不拷这两个资源文件；
# 而 makepri new 会**自动合并布局根下的类库 .pri**（已实测：主 resources.pri 里出现
# Files/CommunityToolkit.WinUI.Controls.SettingsControls/... 条目，与原模板 MSIX 一致）。
# 缺了它，控件能实例化但无默认模板 → 空白/0xc000027b。
$ctPkgRoot = Join-Path $env:USERPROFILE '.nuget\packages\communitytoolkit.uwp.controls.settingscontrols'
$ctVer = '8.2.251219'
$ctLib = Join-Path $ctPkgRoot "$ctVer\lib\uap10.0.17763"
$ctAsm = 'CommunityToolkit.WinUI.Controls.SettingsControls'
if (Test-Path $ctLib) {
    $ctPriSrc = Join-Path $ctLib "$ctAsm.pri"
    $ctXrSrc  = Join-Path (Join-Path $ctLib $ctAsm) "$ctAsm.xr.xml"
    if (Test-Path $ctPriSrc) {
        Copy-Item $ctPriSrc -Destination (Join-Path $layout "$ctAsm.pri") -Force
        Write-Host "==> 类库 pri -> 布局根（makepri 将合并控件模板）"
    }
    if (Test-Path $ctXrSrc) {
        $xrDir = Join-Path $layout $ctAsm
        New-Item -ItemType Directory -Force -Path $xrDir | Out-Null
        Copy-Item $ctXrSrc -Destination (Join-Path $xrDir "$ctAsm.xr.xml") -Force
        Write-Host "==> 类库 xr.xml -> $xrDir"
    }
} else {
    Write-Host "==> 警告：未找到 $ctLib，SettingsCard/SettingsExpander 模板可能缺失"
}

# 预编译主题字典（XBF）由库侧注入（build/Reactor.ThemeXbf.targets 拷到输出根）。
$layoutXbf = Join-Path $layout "ReactorThemeOverrides.xbf"
if ($SkipThemeXbf) {
    if (Test-Path $layoutXbf) { Remove-Item $layoutXbf -Force }
    Write-Host "==> -SkipThemeXbf：移除布局根的主题 XBF（走编译期生成路径）"
} elseif (Test-Path $layoutXbf) {
    Write-Host "==> 主题 XBF 已就位（库侧注入）：$layoutXbf"
} else {
    Write-Host "==> 注意：布局根没有主题 XBF，将走编译期生成路径"
}

# 整套 App 资源层的编译产物（src/Reactor/theme/ReactorAppResources.xbf，由
# build/Reactor.XamlPipeline.targets 注入）。有它 -> Application.LoadComponent
# 一次物化；没有 -> 纯 .NET 兼容路径的 C# 引导。A/B 测速只用这个开关切换。
$layoutAppXbf = Join-Path $layout "ReactorAppResources.xbf"
if ($SkipAppResourcesXbf) {
    if (Test-Path $layoutAppXbf) { Remove-Item $layoutAppXbf -Force }
    Write-Host "==> -SkipAppResourcesXbf：移除 App 资源 XBF（走纯 .NET 兼容路径）"
} elseif (Test-Path $layoutAppXbf) {
    Write-Host "==> App 资源 XBF 已就位（LoadComponent 快路径）：$layoutAppXbf"
} else {
    # -SkipAppResourcesXbf 会把布局里的文件删掉；切回 XBF 模式时从库侧源拷回，
    # 否则交错 A/B 的后半程会一直停在兼容路径。
    $srcAppXbf = Join-Path $repoRoot 'src\Reactor\theme\ReactorAppResources.xbf'
    if (Test-Path $srcAppXbf) {
        Copy-Item $srcAppXbf $layoutAppXbf -Force
        Write-Host "==> 从库侧源恢复 App 资源 XBF（LoadComponent 快路径）"
    } else {
        Write-Host "==> 注意：布局根与库侧都没有 App 资源 XBF，将走纯 .NET 兼容路径"
    }
}

# ---- 2b. resources.pri：缺它必 0xc000027b（同 run-ReactorGallery.ps1） ----
$priPath = Join-Path $layout 'resources.pri'
if ($SkipPri) {
    if (-not (Test-Path $priPath)) { throw "-SkipPri 指定了但布局里没有 $priPath" }
    Write-Host "==> 沿用已有 resources.pri（-SkipPri）"
} else {
    $makepri = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin\10.0.26100.0\x64\makepri.exe'
    if (-not (Test-Path $makepri)) {
        $makepri = Get-ChildItem (Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin') `
            -Recurse -Filter 'makepri.exe' -ErrorAction SilentlyContinue |
            Where-Object FullName -Match '\\x64\\' | Select-Object -First 1 -ExpandProperty FullName
    }
    if (-not $makepri) {
        $makepri = Get-ChildItem (Join-Path $env:USERPROFILE '.nuget\packages\microsoft.windows.sdk.buildtools') `
            -Recurse -Filter 'makepri.exe' -ErrorAction SilentlyContinue |
            Where-Object FullName -Match '\\x64\\' | Select-Object -First 1 -ExpandProperty FullName
    }
    if (-not $makepri) { throw '找不到 makepri.exe（Windows SDK 或 Microsoft.Windows.SDK.BuildTools 包）' }

    $priName = $x.Package.Identity.Name
    $configPath = Join-Path $layout 'priconfig.xml'
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        # /dq 与 csproj 的 DefaultLanguage 对齐（官方为 zh-CN）。样例无 .resw 语言资源，
        # 字符串全在 C# 里，故只影响 PRI 默认限定符标记，不改变实际资源解析。
        & $makepri createconfig /cf $configPath /dq zh-CN /o 2>&1 | Out-Null
        & $makepri new /pr $layout /cf $configPath /of $priPath /in $priName /o 2>&1 | Out-Null
    } finally {
        $ErrorActionPreference = $prevEap
    }
    if (-not (Test-Path $priPath)) {
        throw "makepri 未生成 $priPath（WinUI 2 资源解析会失败并 0xc000027b 闪退）"
    }
    Write-Host "==> resources.pri 已生成（makepri, in=$priName）"
}

# A/B 测速用：布局已经松散注册过，切模式只需要重扫一次 PRI，不必每轮
# Remove/Add-AppxPackage（那会把冷启动口径也换掉）。
if ($PriOnly) {
    Write-Host "==> -PriOnly：resources.pri 已更新，跳过卸载/重新注册"
    return
}

# ---- 3. 先卸掉同 Identity 的旧注册 ----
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
Write-Host "==> done. 包状态：$($pkg.Status)  AUMID=$($pkg.PackageFamilyName)!App"
