# 跑纯 Reactor 版 UWPTemplate（samples/UWPTemplate.Reactor）。
#
# 与 samples/run-ReactorGallery.ps1 同形：清单 / 资源 / resources.pri 由构建产出
# （src/Reactor/build/Reactor.UwpLayout.targets），脚本只负责松散注册与验收。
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
    [switch]$RebuildLayout,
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
#
# 历史坑（2026-11-29 实测）：这里原先只算带 $(Platform) 的 $tfmBaseDir，而 dotnet publish
# 实际写到不带 Platform 的目录。当旧布局里恰有上一次的 exe 时，Test-Path 判断成立，
# 脚本便一直注册**旧 exe**——publish 明明成功、界面却毫无变化，极难发现。
# 现在两个候选都看，按 exe 时间取较新的那个。
$pubCandidates = @(
    (Join-Path $projDir "bin/$Configuration/$targetFramework/win-$Platform/publish"),
    (Join-Path $tfmDir 'publish')
) | ForEach-Object {
    $candidateExe = Join-Path $_ 'UwpTemplateReactor.exe'
    if (Test-Path $candidateExe) { Get-Item $candidateExe }
} | Sort-Object LastWriteTime -Descending

if ($Aot) {
    if ($pubCandidates) {
        $publishDir = $pubCandidates[0].DirectoryName
    } else {
        # 没有现成布局就落到规范路径，由下面的 exe 检查给出可执行提示。
        $publishDir = Join-Path $projDir "bin/$Configuration/$targetFramework/win-$Platform/publish"
    }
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

# ---- 1. 布局成型由构建负责，这里只校验 ----
# 这一段原来是四步手工补偿：生成 AppxManifest.xml、把 Assets/Strings 拷进 win-<platform>
# 布局、补第三方控件库的 .pri/.xr.xml、最后 makepri。现在全部搬进构建：
# src/Reactor/build/Reactor.UwpLayout.targets 在 dotnet build 收尾时调同一份实现
# （Reactor.UwpLayout.ps1），语义照官方打包链 _GenerateAppxManifest /
# _CopyFilesToLayout / _GenerateProjectPriFileCore 的形状。
#
# 脚本不再自己补，避免两个样例各维护一套形状，也避免「补完才 makepri」的顺序耦合
# ——那正是 PRI175/PRI277 的来源。布局没成型就只有一种可能：这次没重新构建。
$manifest = Join-Path $layout 'AppxManifest.xml'
if (-not (Test-Path $manifest)) {
    $priHint = "dotnet build samples/UWPTemplate.Reactor/UWPTemplate.Reactor.csproj -c $Configuration -p:Platform=$Platform -p:RuntimeIdentifier=win-$Platform"
    Write-Host '布局里没有 AppxManifest.xml，先构建：'
    Write-Host "  $priHint"
    throw "布局未成型（构建时若加了 -p:ReactorGenerateUwpLayout=false，改用 -RebuildLayout 兜底）"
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

# ---- 2. resources.pri：缺它必 0xc000027b（同 run-ReactorGallery.ps1） ----
# 构建已经产出（同一份实现，见 src/Reactor/build/Reactor.UwpLayout.ps1：三份显式清单
# 各开一个 index，不做 folder 目录遍历）。脚本只在「布局被自己改过」或显式要求时重扫：
#   · -SkipThemeXbf / -SkipAppResourcesXbf 删掉了布局根的 XBF，PRI 里会留下悬空条目；
#   · -PriOnly 本来就是「只重扫 PRI」的测速口径；
#   · -RebuildLayout 手工兜底（布局是旧构建留下的）。
$priPath = Join-Path $layout 'resources.pri'
$layoutTouched = $SkipThemeXbf -or $SkipAppResourcesXbf
if ($SkipPri) {
    if (-not (Test-Path $priPath)) { throw "-SkipPri 指定了但布局里没有 $priPath" }
    Write-Host "==> 沿用已有 resources.pri（-SkipPri）"
} elseif ($layoutTouched -or $PriOnly -or $RebuildLayout -or -not (Test-Path $priPath)) {
    . (Join-Path $repoRoot 'tools/Build-AppPri.ps1')
    $priInfo = Update-UwpAppLayout -ProjectDir $projDir -Layout $layout -Platform $Platform `
        -AssemblyName 'UwpTemplateReactor' -DefaultLanguage 'zh-CN'
    Write-Host "==> resources.pri 已重建（layout $($priInfo.Pri.Layout) / resw $($priInfo.Pri.Resw) / 类库 pri $($priInfo.Pri.LibPri)）"
} else {
    Write-Host "==> 沿用构建产出的 resources.pri（$((Get-Item $priPath).LastWriteTime.ToString('HH:mm:ss'))）"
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
