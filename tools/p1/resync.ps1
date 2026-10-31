# P1 变换管线：把上游主库的跨项目依赖补齐 + 修正 52bfbba 变换误伤 + 构建计数。
#
# 【它解决什么】当前树（52bfbba 全量上游替换 + 命名空间改写）的 1426 条构建错误
# 有四类根因，本管线逐类给机械解法（详见 artifacts/rebuild-diagnosis.md P1）：
#   1) Wrappers 缺失（~438 条 + CS0759 90 条）：上游 Reactor.csproj 依赖
#      Reactor.Wrappers.Abstractions（1 文件）+ Reactor.Wrappers.Generator（Roslyn
#      源生成器，生成 partial Customize 定义声明）。7f74e90 只换了 src/Reactor 主库
#      源码，没带这两个跨项目依赖 → 大量 CS0234/CS0759。本管线原样拷贝 Abstractions
#      进库项目（namespace Microsoft.UI.Reactor.Wrappers 不改名——它是本仓库命名空间
#      的一部分），并生成 Generator 独立项目接为 Analyzer。
#   2) WinUI2 控件被误改（~230 条）：52bfbba 的改名违反了 rewrite_usings.ps1 的红线
#      （"绝不改写 Microsoft.UI.Xaml.Controls 一整支"），把 WinUI2 控件
#      （NumberBox/TabView/TeachingTip/...）也改到了 Windows.UI.Xaml.Controls 下。
#      R1/RD/RA-RC 规则按名单还原（名单取自本轮 build.log 的 CS0234 缺失名 + 绿色版
#      3852202 的权威 using 佐证）。
#   3) Microsoft.UI 残留（~60 条 + 连锁 CS0246）：Dispatching/Composition/Text 三支
#      52bfbba 没改。RE/RF/RG 按平台真身映射（Dispatching→Windows.System、
#      Composition→Windows.UI.Composition、Text→Windows.UI.Text）。
#   4) 窗口层平台缺口（AppWindow/DisplayArea/OverlappedPresenter 等）：UWP 真没有，
#      属 P4 降级定稿范围，本管线**不碰**，残余错误如实计入读数。
#
# 【红线】
#   · 名单制：只改名单内名字，绝不做命名空间整体替换（Microsoft.UI.Reactor 一族
#     是我们自己的命名空间，任何规则都不得触碰）；
#   · 默认演练（不落盘），-Apply 才写；重复跑幂等（覆盖式拷贝 + 正则替换收敛）；
#   · 只动 Reactor.uwp/ 源文件 + tools/p1/ 生成物 + Reactor.uwp.csproj 的标记块，
#     不碰 samples/、tests/、用户未提交改动。
#
# 用法：
#   .\tools\p1\resync.ps1              # 演练：打印各步将命中多少处
#   .\tools\p1\resync.ps1 -Apply       # 落盘 + 构建计数（读数落 artifacts/p1/）
# 退出码：0 变换完成且 CS0101=0；1 CS0101 != 0（撞名回归）；2 前置缺失。
param(
  [string]$Upstream = 'D:\fluentapps\repos\参考仓库\microsoft-ui-reactor',
  [switch]$Apply,
  [switch]$SkipBuild
)
$ErrorActionPreference = 'Continue'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)   # tools\p1 → 仓库根
$lib  = Join-Path $repo 'Reactor.uwp'
$csproj = Join-Path $lib 'Reactor.uwp.csproj'
$genDir = Join-Path $PSScriptRoot 'wrappers-generator'
$artP1 = Join-Path $repo 'artifacts\p1'

if (-not (Test-Path $csproj)) { "=== 找不到 $csproj ===" ; exit 2 }
if (-not (Test-Path (Join-Path $Upstream 'src\Reactor'))) { "=== 找不到上游 src/Reactor：$Upstream ===" ; exit 2 }
if (-not $Apply) { "（演练模式：只打印计划，不落盘。加 -Apply 执行）" }
if (-not (Test-Path $artP1) -and $Apply) { New-Item -ItemType Directory -Force -Path $artP1 | Out-Null }

function Try-Rev([string]$dir) {
  try { $r = (& git -C $dir rev-parse --short HEAD 2>$null | Out-String).Trim() ; if ($r) { return $r } } catch { }
  return 'unknown'
}
$pin = Try-Rev $Upstream
"── pin: 上游 $pin （$Upstream）"

# ── Step 1: Wrappers.Abstractions 原样拷入库项目 ─────────────────────────────
$absSrc = Join-Path $Upstream 'src\Reactor.Wrappers.Abstractions'
$absDst = Join-Path $lib 'Wrappers.Abstractions'
$absFiles = @(Get-ChildItem $absSrc -Recurse -Filter '*.cs' | Where-Object { $_.FullName -notmatch '\\obj\\|\\bin\\' })
"Step 1  Wrappers.Abstractions：$($absFiles.Count) 个 .cs → Reactor.uwp\Wrappers.Abstractions\"
if ($Apply) {
  if (-not (Test-Path $absDst)) { New-Item -ItemType Directory -Force -Path $absDst | Out-Null }
  foreach ($f in $absFiles) { Copy-Item $f.FullName (Join-Path $absDst $f.Name) -Force }
}

# ── Step 2: Wrappers.Generator 独立项目（netstandard2.0 源生成器快照） ────────
$genSrcUp = Join-Path $Upstream 'src\Reactor.Wrappers.Generator'
$smSrcUp  = Join-Path $Upstream 'src\Reactor.SourceMap.Generator\SourceMapShared.cs'
"Step 2  Wrappers.Generator：源快照 → tools\p1\wrappers-generator\src\"
if ($Apply) {
  $gs = Join-Path $genDir 'src'
  if (-not (Test-Path $gs)) { New-Item -ItemType Directory -Force -Path $gs | Out-Null }
  Get-ChildItem $genSrcUp -Recurse -Filter '*.cs' | Where-Object { $_.FullName -notmatch '\\obj\\|\\bin\\' } |
    ForEach-Object { Copy-Item $_.FullName (Join-Path $gs $_.Name) -Force }
  Copy-Item $smSrcUp (Join-Path $gs 'SourceMapShared.cs') -Force
  # csproj 固定内容，覆盖写保证幂等。Roslyn 包跟随上游中央 pin 5.9.0：
  # 生成器源码用 SemanticModel.GetInterceptableLocation（interceptors API，4.9.0+），
  # 本地缓存的 4.8.0 编不过（实测 CS1061 ×2），必须联网 restore 5.9.0。
  @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.0</TargetFramework>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <IsRoslynComponent>true</IsRoslynComponent>
    <AssemblyName>Reactor.Wrappers.Generator</AssemblyName>
    <RootNamespace>Microsoft.UI.Reactor.Wrappers.Generator</RootNamespace>
    <PlatformTarget>AnyCPU</PlatformTarget>
    <AppendPlatformToOutputPath>false</AppendPlatformToOutputPath>
    <IsPackable>false</IsPackable>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <NoWarn>$(NoWarn);RS0016;RS0037;RS2008</NoWarn>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.CodeAnalysis.CSharp" Version="5.9.0" PrivateAssets="all" />
  </ItemGroup>
  <ItemGroup>
    <Compile Include="src\**\*.cs" />
  </ItemGroup>
</Project>
'@ | Out-File -FilePath (Join-Path $genDir 'Reactor.Wrappers.Generator.csproj') -Encoding utf8
  # 项目级 nuget.config：<clear/> 掉用户级配置里失效的本地源（实测用户级
  # NuGet.Config 的 LocalFluentApps → D:\fluentapps\local-nuget 不存在，
  # NU1301 会把 restore 整个打死）。只留 nuget.org，不改用户级配置。
  @'
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
  </packageSources>
</configuration>
'@ | Out-File -FilePath (Join-Path $genDir 'nuget.config') -Encoding utf8
}

# ── Step 3: Reactor.uwp.csproj 接线（标记块，幂等） ──────────────────────────
$begin = '<!-- P1-RESYNC-BEGIN'
$end   = '<!-- P1-RESYNC-END -->'
$block = @'
<!-- P1-RESYNC-BEGIN（tools/p1/resync.ps1 管理，勿手改：上游 Wrappers 源生成器） -->
  <ItemGroup>
    <ProjectReference Include="..\tools\p1\wrappers-generator\Reactor.Wrappers.Generator.csproj"
                      OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
  </ItemGroup>
  <!-- P1-RESYNC-END -->
'@
$cp = Get-Content $csproj -Raw
$hasBlock = $cp.Contains($begin)
$stalePath = $cp.Contains('..\..\tools\p1\wrappers-generator')   # 第一轮插错的深度（Reactor.uwp\..\.. 出了仓库根）
"Step 3  csproj 接线：$(if ($stalePath) { '修正旧块的错误相对路径' } elseif ($hasBlock) { '标记块已在' } else { '将插入 Generator Analyzer 引用' })"
if ($Apply) {
  if ($stalePath) {
    $cp = [regex]::Replace($cp, '(?s)\s*<!-- P1-RESYNC-BEGIN.*?<!-- P1-RESYNC-END -->', "`r`n" + $block)
    Set-Content -Path $csproj -Value $cp -Encoding utf8 -NoNewline
  } elseif (-not $hasBlock) {
    $cp = $cp -replace '</Project>\s*$', ($block + "`r`n</Project>`r`n")
    Set-Content -Path $csproj -Value $cp -Encoding utf8 -NoNewline
  }
}

# ── Step 4: 文本变换（名单制规则，对 Reactor.uwp 全部 .cs） ──────────────────
# 规则表。顺序：Toolkit 限定名先于 Mux 限定名（两名单无交集，顺序仅为可读性）；
# 前缀改写（Dispatching/Composition/Text）与控件名单互不重叠。
$muxNames = @(
  'AnimatedIcon','AnimatedVisualPlayer','AnnotatedScrollBar',
  'BreadcrumbBar','BreadcrumbBarItemClickedEventArgs','CoreWebView2InitializedEventArgs',
  'InfoBadge','InfoBar','InfoBarClosedEventArgs','InfoBarSeverity',
  'ItemContainer','ItemsRepeater','ItemsView','ItemsViewItemInvokedEventArgs',
  'ItemsViewSelectionChangedEventArgs','ItemsViewSelectionMode',
  'NumberBox','NumberBoxSpinButtonPlacementMode','NumberBoxValidationMode','NumberBoxValueChangedEventArgs',
  'PipsPager','PipsPagerButtonVisibility','PipsPagerSelectedIndexChangedEventArgs','PipsPagerWrapMode',
  'RadioButtons','ScrollView','ScrollingAnchorRequestedEventArgs','ScrollingContentOrientation',
  'ScrollingScrollBarVisibility','ScrollingScrollMode','ScrollingZoomMode',
  'SelectorBar','SelectorBarSelectionChangedEventArgs',
  'TabView','TabViewCloseButtonOverlayMode','TabViewItem','TabViewTabCloseRequestedEventArgs',
  'TabViewTabDragCompletedEventArgs','TabViewTabDragStartingEventArgs','TabViewWidthMode',
  'TeachingTip','TeachingTipClosedEventArgs','TeachingTipPlacementMode',
  'WebView2'
  # TitleBar 从名单移除（第二轮实测）：WinUI2 2.8 没有 Microsoft.UI.Xaml.Controls.TitleBar
  # （那是 WinUI3/WASDK 的控件），绿色版 3852202 的 Element.cs 也不引用它——它是
  # 上游换源带来的**真平台缺口**，留给报错计数（P4 降级清单）。
)
$toolkitNames = @('Expander','ExpanderCollapsedEventArgs','ExpanderExpandingEventArgs','ExpandDirection')
$muxAlt   = ($muxNames   | Sort-Object { -$_.Length }) -join '|'   # 长名优先，防前缀吞后缀
$tkAlt    = ($toolkitNames | Sort-Object { -$_.Length }) -join '|'
# 第二轮修正（第一轮 RA 的连锁误伤，实测教训记这里免得改回去）：
#   上游的 WinUI 别名是**通指所有控件**的（WinUI3 一个命名空间全有）。第一轮把别名
#   整体指到 Microsoft 版，结果平台控件（ListView/Grid/StackPanel/...）的 WinUI.引用
#   全部爆 CS0234——UWP 下平台与 WinUI2 控件必须拆成两个命名空间，别名救不了。
#   终态：别名一律指平台（Windows 版），WinUI2/工具包成员在**引用处**全限定化。
$rules = @(
  @{ Name = 'RU alias-to-platform';    Find = 'using WinUI = Microsoft\.UI\.Xaml\.Controls;';      Replace = 'using WinUI = Windows.UI.Xaml.Controls;' },
  @{ Name = 'RU2 alias-to-platform';   Find = 'using WinPrim = Microsoft\.UI\.Xaml\.Controls\.Primitives;'; Replace = 'using WinPrim = Windows.UI.Xaml.Controls.Primitives;' },
  @{ Name = 'R2t WinUI-toolkit-member'; Find = "WinUI\.($tkAlt)\b";                                Replace = 'CommunityToolkit.WinUI.Controls.$1' },
  @{ Name = 'R2m WinUI-mux-member';    Find = "WinUI\.($muxAlt)\b";                                Replace = 'Microsoft.UI.Xaml.Controls.$1' },
  @{ Name = 'RC using-MuxControls';    Find = 'using MuxControls = Windows\.UI\.Xaml\.Controls;';  Replace = 'using MuxControls = Microsoft.UI.Xaml.Controls;' },
  @{ Name = 'RD toolkit-qualified';    Find = "Windows\.UI\.Xaml\.Controls\.($tkAlt)\b";           Replace = 'CommunityToolkit.WinUI.Controls.$1' },
  @{ Name = 'R1 mux-qualified';        Find = "Windows\.UI\.Xaml\.Controls\.($muxAlt)\b";          Replace = 'Microsoft.UI.Xaml.Controls.$1' },
  @{ Name = 'RE Dispatching';          Find = 'Microsoft\.UI\.Dispatching';                        Replace = 'Windows.System' },
  @{ Name = 'RF Composition';          Find = 'Microsoft\.UI\.Composition';                        Replace = 'Windows.UI.Composition' },
  @{ Name = 'RG Text';                 Find = 'Microsoft\.UI\.Text';                               Replace = 'Windows.UI.Text' }
)
$srcFiles = @(Get-ChildItem $lib -Recurse -Filter '*.cs' | Where-Object { $_.FullName -notmatch '\\obj\\|\\bin\\|\\MigrationBridge\\' })
"Step 4  文本变换：扫 $($srcFiles.Count) 个 .cs"
$hitTable = @{}
foreach ($r in $rules) { $hitTable[$r.Name] = 0 }
foreach ($f in $srcFiles) {
  $text = [System.IO.File]::ReadAllText($f.FullName)
  $orig = $text
  foreach ($r in $rules) {
    $c = ([regex]::Matches($text, $r.Find)).Count
    if ($c -gt 0) { $text = [regex]::Replace($text, $r.Find, $r.Replace); $hitTable[$r.Name] += $c }
  }
  if ($text -ne $orig -and $Apply) { [System.IO.File]::WriteAllText($f.FullName, $text) }
}
foreach ($r in $rules) { "        {0,-24} {1,5} 处" -f $r.Name, $hitTable[$r.Name] }

# ── Step 5: 构建计数 ────────────────────────────────────────────────────────
if ($SkipBuild) { "Step 5  跳过构建（-SkipBuild）" ; exit 0 }
# Generator 是新项目，必须先单独 restore（主库构建走 --no-restore，不吃传递恢复）。
if ($Apply) {
  "Step 5  restore Generator（Microsoft.CodeAnalysis.CSharp 4.8.0，本地缓存）"
  & dotnet restore (Join-Path $genDir 'Reactor.Wrappers.Generator.csproj') 2>&1 | Select-Object -Last 2
  if ($LASTEXITCODE -ne 0) { "!! Generator restore 失败——构建读数会体现为 CS0759 未消" }
}
"Step 5  构建计数（tools\p0\baseline-build.ps1，唯一口径）"
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'tools\p0\baseline-build.ps1')
$buildExit = $LASTEXITCODE
$summaryPath = Join-Path (Join-Path $repo 'artifacts\p0') 'summary.json'
$summary = Get-Content $summaryPath -Raw | ConvertFrom-Json
# resync 侧的读数快照（与 p0 基线分开落盘，便于 diff 两轮之间）。
if ($Apply) {
  [pscustomobject]@{
    timestamp   = (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')
    upstreamPin = $pin
    apply       = [bool]$Apply
    ruleHits    = $hitTable
    totalErrors = $summary.totalErrors
    cs0101      = $summary.cs0101
  } | ConvertTo-Json -Depth 4 | Out-File -FilePath (Join-Path $artP1 'resync-summary.json') -Encoding utf8
}
""
"══ 结果：totalErrors=$($summary.totalErrors)  CS0101=$($summary.cs0101) ══"
if ($summary.cs0101 -ne 0) { "GATE FAIL: CS0101 = $($summary.cs0101)（要求 0）——撞名回归，检查规则是否碰到平行副本" ; exit 1 }
exit 0
