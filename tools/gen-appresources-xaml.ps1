# 生成整套 App 资源层的 XAML 源（供 VS XAML 编译器编成 AppResources.xbf）。
#
# 同源保证（改任何一处都必须重新跑本脚本并重编 XBF）：
#   · 三套主题字典条目  <- src/Reactor/WinUI3Shims/ThemeResources/WinUI2ThemeOverrides.xaml
#   · 20 条角色别名表   <- src/Reactor/WinUI3Shims/SelfContainedNamedStyles.cs 的两个数组
#   · 3 个命名样式      <- tools/xbf-host/NamedStyles.xaml
#
# 别名不是硬编码颜色：脚本在**构建期**把「同主题语义画刷」节点深拷贝一份、
# 只换 x:Key，与 WinUI2ThemeResources.AddRoleAliases 在运行时做的事等价：
#   · 本主题有该语义键 -> 用本主题的字面值 / {ThemeResource SystemColor*} 表达式；
#   · 本主题缺键（Light 只存与 Default 不同的键）-> 回落 Default 的字面值；
#   · 因此主题切换、高对比度、系统强调色三条链全部保留，且颜色零漂移。
#
# -VerifyOnly：不改文件，只校验已生成的 AppResources.xaml 是否与哈希记录一致。

param(
    [string]$RepoRoot,
    [switch]$VerifyOnly,
    [string]$StampXbf
)

$ErrorActionPreference = 'Stop'
if (-not $RepoRoot) { $RepoRoot = Split-Path -Parent $PSScriptRoot }

$srcXaml   = Join-Path $RepoRoot 'src\Reactor\WinUI3Shims\ThemeResources\WinUI2ThemeOverrides.xaml'
$aliasCs   = Join-Path $RepoRoot 'src\Reactor\WinUI3Shims\SelfContainedNamedStyles.cs'
$stylesXml = Join-Path $RepoRoot 'tools\xbf-host\NamedStyles.xaml'
$outXaml   = Join-Path $RepoRoot 'tools\xbf-host\AppResources.xaml'
$hashFile  = Join-Path $RepoRoot 'tools\xbf-host\AppResources.xaml.sha256'

foreach ($f in @($srcXaml, $aliasCs, $stylesXml)) {
    if (-not (Test-Path -LiteralPath $f)) { throw "缺少同源输入：$f" }
}
if ($VerifyOnly -and -not (Test-Path -LiteralPath $outXaml)) { throw "缺少生成产物：$outXaml" }
if ($VerifyOnly -and -not (Test-Path -LiteralPath $hashFile)) { throw "缺少同源护栏记录：$hashFile" }

function Get-Sha([string]$path) {
    return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}

# -StampXbf：VS 编译器产出 XBF 后，把它的哈希登记进护栏记录。
# 这样「源 XAML 没变但入库的 XBF 被换掉/过期」也能在构建期被抓到。
if ($StampXbf) {
    $absXbf = if ([IO.Path]::IsPathRooted($StampXbf)) { $StampXbf } else { Join-Path $RepoRoot $StampXbf }
    if (-not (Test-Path -LiteralPath $absXbf)) { throw "找不到待登记的 XBF：$absXbf" }
    $xbfHash = Get-Sha $absXbf
    $lines = @()
    if (Test-Path -LiteralPath $hashFile) {
        $lines = @(Get-Content -LiteralPath $hashFile | Where-Object { $_ -notmatch '^xbf=' })
    }
    $lines += "xbf=$xbfHash"
    Set-Content -LiteralPath $hashFile -Value $lines -Encoding ascii
    Write-Host "登记 XBF 哈希 xbf=$($xbfHash.Substring(0,16))..."
    exit 0
}

# 首次生成时产物与哈希记录还不存在，跳过校验；之后每次都先校验旧产物，
# 再用当前源重算（护栏的意义是「XBF 与当前源必须同源」，由 targets 里的
# -VerifyOnly 调用在构建期强制检查）。
$hasExisting = (Test-Path -LiteralPath $outXaml) -and (Test-Path -LiteralPath $hashFile)
if ($hasExisting) {
    $expected = @{}
    foreach ($line in (Get-Content -LiteralPath $hashFile)) {
        if ($line -match '^([a-z]+)=([0-9a-f]{64})$') { $expected[$Matches[1]] = $Matches[2] }
    }
    $snapshot = @{
        xaml    = Get-Sha $srcXaml
        aliases = Get-Sha $aliasCs
        styles  = Get-Sha $stylesXml
        output  = Get-Sha $outXaml
    }
    # 只在 VerifyOnly 时把「源变了」当错误；正常生成流程本来就是为了重算。
    if ($VerifyOnly) {
        foreach ($k in @('xaml', 'aliases', 'styles', 'output')) {
            if (-not $expected.ContainsKey($k)) { throw "护栏记录缺 $k= 行" }
            if ($expected[$k] -ne $snapshot[$k]) {
                throw "AppResources.xaml 与源不同源（$k 不匹配）。请重新运行 tools/gen-appresources-xaml.ps1 并用 VS XAML 编译器重编 AppResources.xbf。"
            }
        }
        Write-Host 'AppResources.xaml: 同源护栏通过'
        exit 0
    }
}

$actual = @{
    xaml    = Get-Sha $srcXaml
    aliases = Get-Sha $aliasCs
    styles  = Get-Sha $stylesXml
    output  = ''
}

# ── 角色别名表：从 C# 源里的两个数组直接解析，避免维护第二份表 ──────────────
$cs = Get-Content -LiteralPath $aliasCs -Raw
function Get-AliasPairs([string]$arrayName) {
    $m = [regex]::Match($cs, '(?s)' + [regex]::Escape($arrayName) + '\s*=\s*\{(?<body>.*?)\};')
    if (-not $m.Success) { throw "在 SelfContainedNamedStyles.cs 里找不到数组 $arrayName" }
    $pairs = @()
    foreach ($p in [regex]::Matches($m.Groups['body'].Value, '\(\s*"([A-Za-z0-9]+)"\s*,\s*"([A-Za-z0-9]+)"\s*\)')) {
        $pairs += [pscustomobject]@{ Alias = $p.Groups[1].Value; Semantic = $p.Groups[2].Value }
    }
    return $pairs
}
$aliases = @(Get-AliasPairs 'SubtleAliases') + @(Get-AliasPairs 'TitleBarAliases')
if ($aliases.Count -ne 20) { throw "别名表应有 20 条，实际 $($aliases.Count) 条；C# 源结构可能已变" }

$pNs  = 'http://schemas.microsoft.com/winfx/2006/xaml/presentation'
$xNs  = 'http://schemas.microsoft.com/winfx/2006/xaml'

[xml]$src = Get-Content -LiteralPath $srcXaml -Raw
$srcMgr = New-Object System.Xml.XmlNamespaceManager($src.NameTable)
$srcMgr.AddNamespace('p', $pNs)
$srcMgr.AddNamespace('x', $xNs)
$srcThemes = $src.SelectSingleNode('/p:ResourceDictionary/p:ResourceDictionary.ThemeDictionaries', $srcMgr)
if (-not $srcThemes) { throw '源 XAML 里没有 ResourceDictionary.ThemeDictionaries' }

$themes = @{}
foreach ($d in $srcThemes.ChildNodes) {
    if ($d.NodeType -ne [System.Xml.XmlNodeType]::Element) { continue }
    $themes[$d.GetAttribute('Key', $xNs)] = $d
}
foreach ($t in @('Default', 'Light', 'HighContrast')) {
    if (-not $themes.ContainsKey($t)) { throw "源 XAML 缺主题 $t" }
}

function Find-ByKey($dict, [string]$key) {
    foreach ($c in $dict.ChildNodes) {
        if ($c.NodeType -ne [System.Xml.XmlNodeType]::Element) { continue }
        if ($c.GetAttribute('Key', $xNs) -eq $key) { return $c }
    }
    return $null
}

# ── 宿主骨架 ────────────────────────────────────────────────────────────────
$skeleton = @'
<?xml version="1.0" encoding="utf-8"?>
<!-- Generated by tools/gen-appresources-xaml.ps1. Do not edit by hand. -->
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                    xmlns:controls="using:Microsoft.UI.Xaml.Controls"
                    xmlns:animatedvisuals="using:Microsoft.UI.Xaml.Controls.AnimatedVisuals">
  <!--
    XamlControlsResources 故意不编进 XBF：实测由 XAML 编译器的
    Activate_0_XamlControlsResources() new 出来的实例，其 ThemeDictionaries
    不像 C# `new XamlControlsResources()` + ControlsResourcesVersion=Version2
    那样完整装载，元素级 RequestedTheme 求值 ControlCornerRadius 会抛
    0x800F1000。控件资源仍由 ReactorApp 的 C# 引导构造，XBF 只承载
    主题字典 / 角色别名 / 命名样式。
  -->
  <ResourceDictionary.ThemeDictionaries />
</ResourceDictionary>
'@
[xml]$out = $skeleton
$outMgr = New-Object System.Xml.XmlNamespaceManager($out.NameTable)
$outMgr.AddNamespace('p', $pNs)
$outMgr.AddNamespace('x', $xNs)
$outThemes = $out.SelectSingleNode('/p:ResourceDictionary/p:ResourceDictionary.ThemeDictionaries', $outMgr)

$report = @()
foreach ($t in @('Default', 'Light', 'HighContrast')) {
    $copy = $out.ImportNode($themes[$t], $true)
    $fromDefault = 0
    foreach ($a in $aliases) {
        $semantic = Find-ByKey $themes[$t] $a.Semantic
        if (-not $semantic) {
            $semantic = Find-ByKey $themes['Default'] $a.Semantic
            $fromDefault++
        }
        if (-not $semantic) { throw "主题 $t / Default 都找不到语义画刷 $($a.Semantic)" }
        $aliasNode = $out.ImportNode($semantic, $true)
        $keyAttr = $aliasNode.GetAttributeNode('Key', $xNs)
        if ($keyAttr) { $keyAttr.Value = $a.Alias }
        else { $aliasNode.SetAttribute('Key', $xNs, $a.Alias) | Out-Null }
        $copy.AppendChild($aliasNode) | Out-Null
    }
    $outThemes.AppendChild($copy) | Out-Null
    $report += "${t}: entries=$($themes[$t].ChildNodes.Count) aliases=$($aliases.Count) fromDefault=$fromDefault"
}

# ── 命名样式 ────────────────────────────────────────────────────────────────
[xml]$styles = Get-Content -LiteralPath $stylesXml -Raw
$styleCount = 0
foreach ($c in $styles.DocumentElement.ChildNodes) {
    if ($c.NodeType -ne [System.Xml.XmlNodeType]::Element) { continue }
    $out.DocumentElement.AppendChild($out.ImportNode($c, $true)) | Out-Null
    $styleCount++
}
if ($styleCount -ne 3) { throw "NamedStyles.xaml 应有 3 个条目，实际 $styleCount" }

$settings = New-Object System.Xml.XmlWriterSettings
$settings.Indent = $true
$settings.IndentChars = '  '
$settings.Encoding = New-Object System.Text.UTF8Encoding($false)
$settings.OmitXmlDeclaration = $false
$writer = [System.Xml.XmlWriter]::Create($outXaml, $settings)
try { $out.Save($writer) } finally { $writer.Dispose() }

$actual['output'] = Get-Sha $outXaml
$lines = @(
    "xaml=$($actual.xaml)",
    "aliases=$($actual.aliases)",
    "styles=$($actual.styles)",
    "output=$($actual.output)"
)
Set-Content -LiteralPath $hashFile -Value $lines -Encoding ascii
Write-Host "生成 $outXaml"
$report | ForEach-Object { Write-Host "  $_" }
Write-Host "  styles=$styleCount  sha256=$($actual.output.Substring(0,16))..."
