using System;
using System.Collections.Generic;
using System.Diagnostics;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Markup;
using Windows.UI.Xaml.Media;

namespace Microsoft.UI.Reactor.Compat;

/// <summary>
/// 补齐 WinUI 3 有、WinUI 2.8 没有的<b>命名按钮样式</b>。
/// </summary>
/// <remarks>
/// <para><b>先看清 WinUI 3 的样式是怎么分层的</b>（源码对照 2026-11-07）：</para>
/// <list type="number">
/// <item><b>语义层</b>：<c>Common_themeresources_any.xaml</c> 定义
/// <c>SubtleFillColorSecondary</c>、<c>TextFillColorPrimary</c> 等颜色及
/// <c>...Brush</c> 画刷，放在 <c>Default</c> / <c>Light</c> / <c>HighContrast</c>
/// 三套 ThemeDictionaries 里。WinUI 2.8 的同一文件（37-40、145-148、294-297、
/// 402-405、554-557 行）<b>已经有这一整层，且三套字典齐全</b>。</item>
/// <item><b>角色别名层</b>：<c>Button_themeresources.xaml</c> 的 12 个
/// <c>SubtleButton*</c> 全是 <c>StaticResource</c> 别名，指向第 1 层的语义画刷，
/// 别名本身不含颜色；Default 与 Light 字典里重复声明同一批别名，颜色差异完全
/// 由语义层决定。WinUI 2.8 <b>缺的就是这一层</b>（全仓 grep 无 SubtleButton*）。</item>
/// <item><b>样式层</b>：<c>SubtleButtonStyle</c> 的 Setter / VisualState 只引用别名；
/// 模板根是<b>单个 ContentPresenter</b>，由它自己承载 Background / BorderBrush /
/// CornerRadius / Padding，并配 <c>BackgroundSizing="InnerBorderEdge"</c> 与
/// <c>BrushTransition Duration=0:0:0.083</c> 做状态间的背景淡入淡出。</item>
/// </list>
///
/// <para><b>因此「自包含」的正确含义是只补第 2、3 层</b>：12 个别名直接引用平台
/// 已有的语义画刷实例（共享、随主题/高对比度切换），Style 用 WinUI 3 原版的
/// ContentPresenter 模板。之前那版把 12 个别名抄成硬编码 ARGB、用 Border 包
/// ContentPresenter 重画，等于把三层压成一层，主题链、高对比度、画刷共享、
/// 背景过渡全部丢失——那是仿制，不是移植。</para>
///
/// <para><b>关于 contract7。</b>WinUI 2 的 <c>DefaultButtonStyle</c>（138-174 行）
/// 本身就用 <c>contract7Present:BackgroundSizing</c>、
/// <c>contract7Present:BrushTransition</c>、<c>contract7Present:CornerRadius</c>，
/// 模板根同样是 ContentPresenter。本工程目标框架 10.0.26100 远高于 contract7，
/// 这些平台 API 是存在的；源码里的条件前缀只是 WinUI 2 构建期为老系统分叉用的
/// 标记，不等于「UWP 不支持」。这里按宽容度分三级尝试加载，哪一级能过就用哪一级，
/// 并把实际生效的级别写进资源键供启动自检读取。</para>
///
/// <para><b>装配时序。</b><c>BootstrapWinUi2Resources</c> 必须先把
/// <c>XamlControlsResources</c> 挂进资源树，再调用 <see cref="EnsureRegistered"/>：
/// 别名要在这里按主题名去平台 ThemeDictionaries 里取画刷，而 Style 里的
/// <c>{ThemeResource}</c> 在 UWP 上会于 <c>XamlReader.Load</c> 期间求值。</para>
/// </remarks>
internal static class SelfContainedNamedStyles
{
    private const string RegistrationKey = "Reactor.SelfContainedNamedStyles";
    internal const string SubtleButtonStyleKey = "SubtleButtonStyle";
    internal const string TitleBarBackButtonStyleKey = "TitleBarBackButtonStyle";
    internal const string TitleBarPaneButtonStyleKey = "TitleBarPaneToggleButtonStyle";
    internal const string VariantKey = "Reactor.SelfContainedNamedStyles.Variant";
    internal const string AliasesKey = "Reactor.SelfContainedNamedStyles.Aliases";
    internal const string AttemptsKey = "Reactor.SelfContainedNamedStyles.Attempts";
    internal const string TitleBarStylesKey = "Reactor.SelfContainedNamedStyles.TitleBarStyles";
    internal const string BrushReportKey = "Reactor.SelfContainedNamedStyles.BrushReport";
    internal const string AnimatedIconProbeKey = "Reactor.AnimatedIconProbe";

    /// <summary>最近一次 XAML 加载失败的原因（供启动自检打印），成功时为 null。</summary>
    internal static string? LastLoadError { get; private set; }

    /// <summary>每一级模板的加载结果，用于解释为什么最终停在某个 variant。</summary>
    internal static string LoadAttempts { get; private set; } = "none";

    // WinUI 3 Button_themeresources.xaml，Default 与 Light 字典里逐字相同的 12 条别名。
    private static readonly (string Alias, string Semantic)[] SubtleAliases =
    {
        ("SubtleButtonBackground",              "SubtleFillColorTransparentBrush"),
        ("SubtleButtonBackgroundPointerOver",   "SubtleFillColorSecondaryBrush"),
        ("SubtleButtonBackgroundPressed",       "SubtleFillColorTertiaryBrush"),
        ("SubtleButtonBackgroundDisabled",      "SubtleFillColorTransparentBrush"),
        ("SubtleButtonForeground",              "TextFillColorPrimaryBrush"),
        ("SubtleButtonForegroundPointerOver",   "TextFillColorPrimaryBrush"),
        ("SubtleButtonForegroundPressed",       "TextFillColorSecondaryBrush"),
        ("SubtleButtonForegroundDisabled",      "TextFillColorDisabledBrush"),
        ("SubtleButtonBorderBrush",             "SubtleFillColorTransparentBrush"),
        ("SubtleButtonBorderBrushPointerOver",  "SubtleFillColorSecondaryBrush"),
        ("SubtleButtonBorderBrushPressed",      "SubtleFillColorTertiaryBrush"),
        ("SubtleButtonBorderBrushDisabled",     "SubtleFillColorTransparentBrush"),
    };

    // WinUI 3 TitleBar_themeresources.xaml 的 8 个按钮角色别名（Default / Light
    // 两套逐字相同，HighContrast 换成系统画刷）。WinUI 2.8 同样只有语义层，
    // 没有这些角色键，所以按主题名从平台 ThemeDictionaries 取实例回填。
    private static readonly (string Alias, string Semantic)[] TitleBarAliases =
    {
        ("ReactorTitleBarButtonBackground",              "SubtleFillColorTransparentBrush"),
        ("ReactorTitleBarButtonBackgroundPointerOver",   "SubtleFillColorSecondaryBrush"),
        ("ReactorTitleBarButtonBackgroundPressed",       "SubtleFillColorTertiaryBrush"),
        ("ReactorTitleBarButtonBackgroundDisabled",      "ControlFillColorDisabledBrush"),
        ("ReactorTitleBarButtonForeground",              "TextFillColorPrimaryBrush"),
        ("ReactorTitleBarButtonForegroundPointerOver",   "TextFillColorPrimaryBrush"),
        ("ReactorTitleBarButtonForegroundPressed",       "TextFillColorSecondaryBrush"),
        ("ReactorTitleBarButtonForegroundDisabled",      "TextFillColorDisabledBrush"),
    };

    private static readonly string[] ThemeNames = { "Default", "Light", "HighContrast" };

    /// <summary>
    /// 幂等地把「角色别名层 + 样式层」合并进应用资源。必须在
    /// XamlControlsResources 已挂载、且任何控件挂载之前调用。
    /// <paramref name="indexCache"/> 与 <c>WinUI2ThemeResources.Install</c> 共用，
    /// 复用它已经建好的主题字典自身条目快照。
    /// </summary>
    internal static void EnsureRegistered(
        ResourceDictionary resources,
        Microsoft.UI.Reactor.Core.OwnEntryIndexCache? indexCache = null)
    {
        if (resources is null) return;

        // 已注册过，或平台/应用自己提供了同名样式 —— 都不覆盖。
        if (resources.TryGetValue(RegistrationKey, out _)) return;
        if (resources.TryGetValue(SubtleButtonStyleKey, out var existing)
            && existing is Style) return;

        var started = Stopwatch.StartNew();

        var bundle = new ResourceDictionary();
        bundle[RegistrationKey] = true;

        var summary = new List<string>();
        // 60 次别名查找共用同一批主题字典自身条目快照。原先每次都线性枚举
        // 每份 1283~1718 条的主题子字典（逐条跨 WinRT 边界），是启动期主要开销。
        // 快照按需建立、只覆盖下面的循环（bundle 在循环结束后才并入资源树），
        // 不存在过期问题。
        var indexCacheOrLocal = indexCache ?? new Microsoft.UI.Reactor.Core.OwnEntryIndexCache();
        var aliasWatch = Stopwatch.StartNew();
        // 诊断：把「普通 / Disabled」两组角色画刷的实际颜色发布出来，用来区分
        // 「VSM 没切到 Disabled」和「两个画刷解析成了同一种颜色」这两种故障。
        var brushReport = new List<string>();
        // 启动期热点（实测 270~370ms）：原来 20 个角色别名 × 3 主题，每个都要
        // 完整跑一次 FindThemeBrush —— 递归遍历整棵 MergedDictionaries 资源树、
        // 并为每份主题子字典建一次自身条目快照（1283~1718 条逐条跨 WinRT 边界）。
        //
        // 但 WinUI2ThemeResources.AddRoleAliases 在紧邻的上一步**已经把这同一批
        // 20×3 个别名解析好并合并进资源树**（两份别名表逐字相同）。这就是官方
        // 「编译期一次算好、启动期只装载」的等价物：直接复用那些 Brush 实例，
        // 纯托管查表，零 WinRT 边界调用。只有某主题因高对比度延迟补装暂缺该
        // 别名、或 Install 失败时才回落到原来的资源树查找，并按 (theme, semantic)
        // 记忆化避免重复递归。
        var brushCache = new Dictionary<(string Theme, string Key), Brush?>();
        Brush? Lookup(string theme, string alias, string semantic)
        {
            if (WinUI2ThemeResources.TryGetResolvedRoleBrush(theme, alias, out var resolved))
                return resolved;
            var cacheKey = (theme, semantic);
            if (brushCache.TryGetValue(cacheKey, out var cached)) return cached;
            var found = FindThemeBrush(resources, theme, semantic, indexCacheOrLocal);
            brushCache[cacheKey] = found;
            return found;
        }

        foreach (var theme in ThemeNames)
        {
            var aliases = new ResourceDictionary();
            int fromPlatform = 0, embedded = 0;

            foreach (var (alias, semantic) in SubtleAliases)
            {
                // 主路径：拿平台该主题字典里的语义画刷实例（共享、随主题切换）。
                var brush = Lookup(theme, alias, semantic);
                if (brush is not null) fromPlatform++;
                else
                {
                    // 兜底：平台字典缺键时，按 WinUI 2 源码里的字面值自建，
                    // 保证 ThemeResource 不会解析成 null 而让按钮变透明。
                    brush = EmbeddedBrush(theme, semantic);
                    embedded++;
                }
                aliases[alias] = brush;
            }

            foreach (var (alias, semantic) in TitleBarAliases)
            {
                var brush = Lookup(theme, alias, semantic);
                if (brush is not null) fromPlatform++;
                else
                {
                    brush = EmbeddedBrush(theme, semantic);
                    embedded++;
                }
                aliases[alias] = brush;
            }

            foreach (var alias in new[]
                     {
                         "ReactorTitleBarButtonForeground",
                         "ReactorTitleBarButtonForegroundDisabled",
                         "ReactorTitleBarButtonBackground",
                         "ReactorTitleBarButtonBackgroundDisabled",
                     })
            {
                if (aliases.TryGetValue(alias, out var value) && value is SolidColorBrush scb)
                    brushReport.Add($"{theme}.{alias}={scb.Color}");
                else
                    brushReport.Add($"{theme}.{alias}={value?.GetType().Name ?? "null"}");
            }

            bundle.ThemeDictionaries[theme] = aliases;
            summary.Add($"{theme}:platform={fromPlatform}/embedded={embedded}");
        }
        aliasWatch.Stop();
        bundle["Reactor.SelfContainedNamedStyles.AliasesMs"] = aliasWatch.ElapsedMilliseconds;
        bundle[AliasesKey] = string.Join(" ", summary);
        bundle[BrushReportKey] = string.Join(" ", brushReport);

        // 别名层必须先挂进资源树：UWP 的 {ThemeResource} 在 XamlReader.Load
        // 期间就会求值，不是纯延迟绑定（2026-11-07 实测）。
        resources.MergedDictionaries.Add(bundle);

        var (style, variant) = LoadSubtleButtonStyle();
        bundle[VariantKey] = variant;
        bundle[AttemptsKey] = LoadAttempts;
        bundle[SubtleButtonStyleKey] = style;

        // WinUI 3 TitleBar_themeresources.xaml 的两个按钮样式在模板里内嵌
        // AnimatedIcon + 官方动画源（Back / GlobalNavigationButton），由 CommonStates
        // 写 AnimatedIcon.State 播放过渡。WinUI 2.8 没有这两个 Style，但 AnimatedIcon、
        // SetState 与内置动画源都在；这里按源码结构补齐。运行时 XAML 只允许把该
        // 附加属性写在 AnimatedIcon 元素自身（实测），所以模板里就是这么写的，
        // 状态切换另由 TitleBar 的 C# 状态驱动兜底。
        bundle["Reactor.TitleBar.BackVisualSource"] =
            new global::Microsoft.UI.Xaml.Controls.AnimatedVisuals.AnimatedBackVisualSource();
        bundle["Reactor.TitleBar.PaneVisualSource"] =
            new global::Microsoft.UI.Xaml.Controls.AnimatedVisuals.AnimatedGlobalNavigationButtonVisualSource();

        var (backStyle, backVariant) = LoadTitleBarButtonStyle(
            "&#xE72B;", "AnimatedBackVisualSource", "Reactor.TitleBar.BackVisualSource");
        var (paneStyle, paneVariant) = LoadTitleBarButtonStyle(
            "&#xE700;", "AnimatedGlobalNavigationButtonVisualSource", "Reactor.TitleBar.PaneVisualSource");
        bundle[TitleBarBackButtonStyleKey] = backStyle;
        bundle[TitleBarPaneButtonStyleKey] = paneStyle;
        bundle[TitleBarStylesKey] = $"back={backVariant} pane={paneVariant}";

        if (LastLoadError is not null)
            bundle["Reactor.SelfContainedNamedStyles.Error"] = LastLoadError;

        // 只读探针：7 次 XamlReader.Load + 多个控件实例化，实测占启动 28~37ms，
        // 且结果只被画廊的 Debug 自检读取。Release / Native AOT 启动路径不再为它付税；
        // 现场排查可用 REACTOR_ANIMATED_ICON_PROBE=1 或 DEBUG 构建重新打开。
        if (ProbeEnabled())
        {
            try { bundle[AnimatedIconProbeKey] = ProbeAnimatedIcon(resources); }
            catch (Exception probeEx) { bundle[AnimatedIconProbeKey] = "PROBE_FAILED " + probeEx; }
        }
        else
        {
            bundle[AnimatedIconProbeKey] = "skipped(DEBUG or REACTOR_ANIMATED_ICON_PROBE=1 to enable)";
        }

        started.Stop();
        bundle["Reactor.SelfContainedNamedStyles.EnsureMs"] = started.ElapsedMilliseconds;
    }

    private static bool ProbeEnabled()
    {
#if DEBUG
        return true;
#else
        try { return Environment.GetEnvironmentVariable("REACTOR_ANIMATED_ICON_PROBE") == "1"; }
        catch { return false; }
#endif
    }

    /// <summary>
    /// 对照 WinUI 2 / WinUI 3 源码后用于定路线的一次性运行时探针。
    /// WinUI 2 的 <c>DefaultButtonStyle</c>（Button_themeresources.xaml 136-235 行）
    /// 模板里本来就有 <c>local:AnimatedIcon.State</c> 与三个 VisualState Setter，
    /// 但它是编译进 XBF 的；我们这里走的是 <c>XamlReader.Load</c>，两者元数据路径不同。
    /// </summary>
    private static string ProbeAnimatedIcon(ResourceDictionary resources)
    {
        var sb = new System.Text.StringBuilder();

        Style? platformStyle = null;
        try
        {
            if (resources.TryGetValue(typeof(Button), out var v) && v is Style s1) platformStyle = s1;
            else if (resources.TryGetValue("DefaultButtonStyle", out var v2) && v2 is Style s2) platformStyle = s2;
        }
        catch (Exception ex) { sb.Append($"styleLookup=ERR:{ex.GetType().Name} "); }
        sb.Append($"platformStyle={(platformStyle is null ? "missing" : "found")} ");

        try
        {
            var cp = new ContentPresenter();
            global::Microsoft.UI.Xaml.Controls.AnimatedIcon.SetState(cp, "PointerOver");
            sb.Append($"stateDP={(global::Microsoft.UI.Xaml.Controls.AnimatedIcon.GetState(cp))} ");
        }
        catch (Exception ex) { sb.Append($"stateDP=ERR:{ex.GetType().Name}:{Short(ex.Message)} "); }

        try { _ = new global::Microsoft.UI.Xaml.Controls.AnimatedVisuals.AnimatedBackVisualSource(); sb.Append("backSrc=OK "); }
        catch (Exception ex) { sb.Append($"backSrc=ERR:{ex.GetType().Name} "); }
        try { _ = new global::Microsoft.UI.Xaml.Controls.AnimatedVisuals.AnimatedGlobalNavigationButtonVisualSource(); sb.Append("navSrc=OK "); }
        catch (Exception ex) { sb.Append($"navSrc=ERR:{ex.GetType().Name} "); }
        try { _ = new global::Microsoft.UI.Xaml.Controls.FontIconSource(); sb.Append("fontIconSrc=OK "); }
        catch (Exception ex) { sb.Append($"fontIconSrc=ERR:{ex.GetType().Name} "); }

        const string ns = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' "
            + "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' "
            + "xmlns:controls='using:Microsoft.UI.Xaml.Controls' "
            + "xmlns:local='using:Microsoft.UI.Xaml.Controls' "
            + "xmlns:animatedvisuals='using:Microsoft.UI.Xaml.Controls.AnimatedVisuals'";

        void Probe(string name, string xaml)
        {
            try { _ = XamlReader.Load(xaml); sb.Append($"{name}=OK "); }
            catch (Exception ex) { sb.Append($"{name}=ERR:{ex.GetType().Name}:{Short(ex.Message)} "); }
        }

        Probe("iconType", $"<Grid {ns}><controls:AnimatedIcon/></Grid>");
        Probe("attachedControls", $"<Grid {ns}><controls:AnimatedIcon controls:AnimatedIcon.State='Normal'/></Grid>");
        Probe("attachedLocal", $"<Grid {ns}><controls:AnimatedIcon local:AnimatedIcon.State='Normal'/></Grid>");
        Probe("attachedOnPresenter", $"<Grid {ns}><ContentPresenter controls:AnimatedIcon.State='Normal'/></Grid>");
        Probe("visualStateSetter", $"<Grid {ns}><ContentPresenter x:Name='P'>"
            + "<VisualStateManager.VisualStateGroups><VisualStateGroup x:Name='CommonStates'>"
            + "<VisualState x:Name='PointerOver'><VisualState.Setters>"
            + "<Setter Target='P.(controls:AnimatedIcon.State)' Value='PointerOver'/>"
            + "</VisualState.Setters></VisualState></VisualStateGroup>"
            + "</VisualStateManager.VisualStateGroups></ContentPresenter></Grid>");
        // 动画源必须放在 AnimatedIcon 的 ContentProperty(Source) 里，而不是直接
        // 作为 UIElement 塞进 Grid.Children —— 上一版探针的写法本身是错的。
        Probe("animatedSource", $"<Grid {ns}><controls:AnimatedIcon>"
            + "<animatedvisuals:AnimatedBackVisualSource/></controls:AnimatedIcon></Grid>");
        // 属性元素语法是否走另一条元数据路径（若能过，Subtle 模板就能逐字照抄 WinUI 3）。
        Probe("attachedPropertyElement", $"<Grid {ns}><ContentPresenter>"
            + "<controls:AnimatedIcon.State>Normal</controls:AnimatedIcon.State>"
            + "</ContentPresenter></Grid>");

        // 状态机的真实验证在 Program.cs 的延迟自检里做（必须让控件进可视化树、
        // 并等一帧让 VisualState.Setter 落地）；这里只保留元数据能力探测。
        return sb.ToString();

        static string Short(string s)
        {
            var flat = s.Replace("\r", "").Replace("\n", " ").Replace(" ", "_");
            return flat.Length > 80 ? flat.Substring(0, 80) : flat;
        }
    }

    /// <summary>
    /// WinUI 3 <c>TitleBarBackButtonStyle</c> / <c>TitleBarPaneToggleButtonStyle</c>
    /// 的 UWP 等价样式。源码里两者只有 glyph 与动画源不同：back 用
    /// <c>AnimatedBackVisualSource</c> + <c>&#xE72B;</c>，pane 用
    /// <c>AnimatedGlobalNavigationButtonVisualSource</c> + <c>&#xE700;</c>。
    /// 模板内嵌 AnimatedIcon，CommonStates 直接写 AnimatedIcon.State（WinUI 3 原版路径）。
    /// </summary>
    /// <remarks>
    /// 按宽容度分级：内联动画源（WinUI 3 原版写法）→ 资源引用 → 静态 glyph
    /// → 纯 C# 保底。实际生效级别写进启动日志，避免「看起来加载成功其实没动画」。
    /// </remarks>
    private static (Style Style, string Variant) LoadTitleBarButtonStyle(
        string glyph, string sourceType, string sourceKey)
    {
        var failures = new List<string>();
        foreach (var (name, xaml) in new[]
                 {
                     ("inline-source", BuildAnimatedTitleBarButtonXaml(glyph, sourceType, sourceKey, inlineSource: true)),
                     ("resource-source", BuildAnimatedTitleBarButtonXaml(glyph, sourceType, sourceKey, inlineSource: false)),
                     ("static-glyph", BuildTitleBarStaticXaml()),
                 })
        {
            try
            {
                if (XamlReader.Load(xaml) is Style loaded)
                    return (loaded, failures.Count == 0
                        ? name
                        : name + "[" + string.Join(",", failures) + "]");
                failures.Add(name + ":non-Style");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
            {
                failures.Add(name + ":" + ex.GetType().Name);
                global::Microsoft.UI.Reactor.Core.Diagnostics.DiagnosticLog.SwallowedError(
                    global::Microsoft.UI.Reactor.Core.Diagnostics.LogCategory.Theme,
                    "SelfContainedNamedStyles.TitleBarButtonStyle",
                    ex);
            }
        }
        return (BuildTitleBarFallbackStyle(), "csharp-fallback[" + string.Join(",", failures) + "]");
    }

    private static string BuildAnimatedTitleBarButtonXaml(
        string glyph, string sourceType, string sourceKey, bool inlineSource)
        => AnimatedTitleBarButtonXamlTemplate
            .Replace("@@GLYPH@@", glyph)
            .Replace("@@SOURCE_CONTENT@@", inlineSource ? $"<animatedvisuals:{sourceType} />" : "")
            .Replace("@@SOURCE_ATTR@@", inlineSource
                ? ""
                : $" Source='{{StaticResource {sourceKey}}}'");

    /// <summary>
    /// WinUI 3 TitleBar_themeresources.xaml 160-165 / 230-235 行的模板结构：
    /// 单个 AnimatedIcon 作为 Content，带动画源与 FontIconSource 回退，
    /// CommonStates 的 PointerOver / Pressed 写 State 让图标播放 marker 段。
    /// 唯一适配是 State 写在 AnimatedIcon 元素本身（运行时 XAML 元数据只允许这一种
    /// 宿主），以及由 TitleBar 在 C# 侧订阅 CommonStates 变化再写一次 State 作为兜底。
    /// </summary>
    private const string AnimatedTitleBarButtonXamlTemplate = """
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       xmlns:controls='using:Microsoft.UI.Xaml.Controls'
       xmlns:animatedvisuals='using:Microsoft.UI.Xaml.Controls.AnimatedVisuals'
       TargetType='Button'>
  <Setter Property='Background' Value='{ThemeResource ReactorTitleBarButtonBackground}' />
  <Setter Property='Foreground' Value='{ThemeResource ReactorTitleBarButtonForeground}' />
  <Setter Property='FontFamily' Value='Segoe MDL2 Assets' />
  <Setter Property='FontSize' Value='16' />
  <Setter Property='Width' Value='40' />
  <Setter Property='VerticalAlignment' Value='Stretch' />
  <Setter Property='HorizontalContentAlignment' Value='Center' />
  <Setter Property='VerticalContentAlignment' Value='Center' />
  <Setter Property='UseSystemFocusVisuals' Value='{StaticResource UseSystemFocusVisuals}' />
  <Setter Property='Margin' Value='2' />
  <Setter Property='CornerRadius' Value='{ThemeResource ControlCornerRadius}' />
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='Button'>
        <Border x:Name='RootGrid' Background='{TemplateBinding Background}'
                CornerRadius='{TemplateBinding CornerRadius}'>
          <VisualStateManager.VisualStateGroups>
            <VisualStateGroup x:Name='CommonStates'>
              <VisualState x:Name='Normal' />
              <VisualState x:Name='PointerOver'>
                <Storyboard>
                  <ObjectAnimationUsingKeyFrames Storyboard.TargetName='RootGrid' Storyboard.TargetProperty='Background'>
                    <DiscreteObjectKeyFrame KeyTime='0' Value='{ThemeResource ReactorTitleBarButtonBackgroundPointerOver}' />
                  </ObjectAnimationUsingKeyFrames>
                  <ObjectAnimationUsingKeyFrames Storyboard.TargetName='Content' Storyboard.TargetProperty='Foreground'>
                    <DiscreteObjectKeyFrame KeyTime='0' Value='{ThemeResource ReactorTitleBarButtonForegroundPointerOver}' />
                  </ObjectAnimationUsingKeyFrames>
                </Storyboard>
                <VisualState.Setters>
                  <Setter Target='Content.(controls:AnimatedIcon.State)' Value='PointerOver' />
                </VisualState.Setters>
              </VisualState>
              <VisualState x:Name='Pressed'>
                <Storyboard>
                  <ObjectAnimationUsingKeyFrames Storyboard.TargetName='RootGrid' Storyboard.TargetProperty='Background'>
                    <DiscreteObjectKeyFrame KeyTime='0' Value='{ThemeResource ReactorTitleBarButtonBackgroundPressed}' />
                  </ObjectAnimationUsingKeyFrames>
                  <ObjectAnimationUsingKeyFrames Storyboard.TargetName='Content' Storyboard.TargetProperty='Foreground'>
                    <DiscreteObjectKeyFrame KeyTime='0' Value='{ThemeResource ReactorTitleBarButtonForegroundPressed}' />
                  </ObjectAnimationUsingKeyFrames>
                </Storyboard>
                <VisualState.Setters>
                  <Setter Target='Content.(controls:AnimatedIcon.State)' Value='Pressed' />
                </VisualState.Setters>
              </VisualState>
              <VisualState x:Name='Disabled'>
                <Storyboard>
                  <ObjectAnimationUsingKeyFrames Storyboard.TargetName='RootGrid' Storyboard.TargetProperty='Background'>
                    <DiscreteObjectKeyFrame KeyTime='0' Value='{ThemeResource ReactorTitleBarButtonBackgroundDisabled}' />
                  </ObjectAnimationUsingKeyFrames>
                  <ObjectAnimationUsingKeyFrames Storyboard.TargetName='Content' Storyboard.TargetProperty='Foreground'>
                    <DiscreteObjectKeyFrame KeyTime='0' Value='{ThemeResource ReactorTitleBarButtonForegroundDisabled}' />
                  </ObjectAnimationUsingKeyFrames>
                </Storyboard>
              </VisualState>
            </VisualStateGroup>
          </VisualStateManager.VisualStateGroups>
          <controls:AnimatedIcon x:Name='Content' Height='16' Width='16'
              controls:AnimatedIcon.State='Normal'@@SOURCE_ATTR@@
              HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'
              VerticalAlignment='{TemplateBinding VerticalContentAlignment}'
              AutomationProperties.AccessibilityView='Raw'>
            @@SOURCE_CONTENT@@
            <controls:AnimatedIcon.FallbackIconSource>
              <controls:FontIconSource Glyph='@@GLYPH@@' FontFamily='Segoe MDL2 Assets' FontSize='16' MirroredWhenRightToLeft='True' />
            </controls:AnimatedIcon.FallbackIconSource>
          </controls:AnimatedIcon>
        </Border>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
""";

    /// <summary>动画链路完全不可用时的静态 glyph 模板（保留 WinUI 3 的 40×Stretch 尺寸）。</summary>
    private static string BuildTitleBarStaticXaml() => """
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       TargetType='Button'>
  <Setter Property='Background' Value='{ThemeResource ReactorTitleBarButtonBackground}' />
  <Setter Property='Foreground' Value='{ThemeResource ReactorTitleBarButtonForeground}' />
  <Setter Property='FontFamily' Value='Segoe MDL2 Assets' />
  <Setter Property='FontSize' Value='16' />
  <Setter Property='Width' Value='40' />
  <Setter Property='VerticalAlignment' Value='Stretch' />
  <Setter Property='HorizontalContentAlignment' Value='Center' />
  <Setter Property='VerticalContentAlignment' Value='Center' />
  <Setter Property='UseSystemFocusVisuals' Value='{StaticResource UseSystemFocusVisuals}' />
  <Setter Property='Margin' Value='2' />
  <Setter Property='CornerRadius' Value='{ThemeResource ControlCornerRadius}' />
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='Button'>
        <Border x:Name='RootGrid' Background='{TemplateBinding Background}'
                CornerRadius='{TemplateBinding CornerRadius}'>
          <VisualStateManager.VisualStateGroups>
            <VisualStateGroup x:Name='CommonStates'>
              <VisualState x:Name='Normal' />
              <VisualState x:Name='PointerOver'>
                <Storyboard>
                  <ObjectAnimationUsingKeyFrames Storyboard.TargetName='RootGrid' Storyboard.TargetProperty='Background'>
                    <DiscreteObjectKeyFrame KeyTime='0' Value='{ThemeResource ReactorTitleBarButtonBackgroundPointerOver}' />
                  </ObjectAnimationUsingKeyFrames>
                  <ObjectAnimationUsingKeyFrames Storyboard.TargetName='Content' Storyboard.TargetProperty='Foreground'>
                    <DiscreteObjectKeyFrame KeyTime='0' Value='{ThemeResource ReactorTitleBarButtonForegroundPointerOver}' />
                  </ObjectAnimationUsingKeyFrames>
                </Storyboard>
              </VisualState>
              <VisualState x:Name='Pressed'>
                <Storyboard>
                  <ObjectAnimationUsingKeyFrames Storyboard.TargetName='RootGrid' Storyboard.TargetProperty='Background'>
                    <DiscreteObjectKeyFrame KeyTime='0' Value='{ThemeResource ReactorTitleBarButtonBackgroundPressed}' />
                  </ObjectAnimationUsingKeyFrames>
                  <ObjectAnimationUsingKeyFrames Storyboard.TargetName='Content' Storyboard.TargetProperty='Foreground'>
                    <DiscreteObjectKeyFrame KeyTime='0' Value='{ThemeResource ReactorTitleBarButtonForegroundPressed}' />
                  </ObjectAnimationUsingKeyFrames>
                </Storyboard>
              </VisualState>
              <VisualState x:Name='Disabled'>
                <Storyboard>
                  <ObjectAnimationUsingKeyFrames Storyboard.TargetName='RootGrid' Storyboard.TargetProperty='Background'>
                    <DiscreteObjectKeyFrame KeyTime='0' Value='{ThemeResource ReactorTitleBarButtonBackgroundDisabled}' />
                  </ObjectAnimationUsingKeyFrames>
                  <ObjectAnimationUsingKeyFrames Storyboard.TargetName='Content' Storyboard.TargetProperty='Foreground'>
                    <DiscreteObjectKeyFrame KeyTime='0' Value='{ThemeResource ReactorTitleBarButtonForegroundDisabled}' />
                  </ObjectAnimationUsingKeyFrames>
                </Storyboard>
              </VisualState>
            </VisualStateGroup>
          </VisualStateManager.VisualStateGroups>
          <ContentPresenter x:Name='Content'
              Content='{TemplateBinding Content}'
              ContentTemplate='{TemplateBinding ContentTemplate}'
              Foreground='{TemplateBinding Foreground}'
              FontFamily='{TemplateBinding FontFamily}'
              FontSize='{TemplateBinding FontSize}'
              HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'
              VerticalAlignment='{TemplateBinding VerticalContentAlignment}'
              AutomationProperties.AccessibilityView='Raw' />
        </Border>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
""";

    /// <summary>XAML 运行时不可用时的保底：至少保持 WinUI 3 的 40×Stretch 透明按钮尺寸。</summary>
    private static Style BuildTitleBarFallbackStyle()
    {
        // 与 TitleBar.FallbackForeground 同源：走库级窗口根有效主题，
        // 不再只读应用启动时的 Application.Current.RequestedTheme。
        var isDark = Microsoft.UI.Reactor.Hosting.WindowTheme.IsDark;
        var fg = new SolidColorBrush(isDark
            ? global::Windows.UI.Colors.White
            : global::Windows.UI.Colors.Black);
        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(Button.BackgroundProperty,
            new SolidColorBrush(global::Windows.UI.Colors.Transparent)));
        style.Setters.Add(new Setter(Button.ForegroundProperty, fg));
        style.Setters.Add(new Setter(Button.FontSizeProperty, 16.0));
        style.Setters.Add(new Setter(Button.WidthProperty, 40.0));
        style.Setters.Add(new Setter(Button.MarginProperty, new Thickness(2)));
        style.Setters.Add(new Setter(Button.VerticalAlignmentProperty, VerticalAlignment.Stretch));
        return style;
    }

    /// <summary>
    /// 在一份主题子字典里按<b>自身条目</b>找键。完整字典（条目数与编译期记录
    /// 一致）且编译期确认拥有该键时走 O(1) 的 <c>TryGetValue</c>；否则用批次
    /// 快照线性比对。
    /// </summary>
    private static bool TryFindOwnEntryFast(
        ResourceDictionary themed,
        string theme,
        string key,
        Microsoft.UI.Reactor.Core.OwnEntryIndexCache indexCache,
        out object? value)
    {
        if (GeneratedWinUI2ThemeOverrides.OwnsBrushKey(theme, key)
            && themed.Count == GeneratedWinUI2ThemeOverrides.ThemeEntryCount(theme)
            && themed.TryGetValue(key, out value))
        {
            return true;
        }

        return indexCache.TryFindOwnEntry(themed, key, out value);
    }

    /// <summary>
    /// 在应用资源树里按主题名找语义画刷。遍历方式与框架的
    /// <c>ThemeRef.TryResolveFromThemeDictionaries</c> 一致：先本字典的
    /// ThemeDictionaries，再倒序递归 MergedDictionaries。键类型不保证是 string，
    /// 所以统一 ToString 比较，并带 Dark→Default 之外的显式主题名。
    /// </summary>
    private static Brush? FindThemeBrush(
        ResourceDictionary appResources, string theme, string key,
        Microsoft.UI.Reactor.Core.OwnEntryIndexCache indexCache)
    {
        // 编译期字面值：Default / Light 两套主题的语义画刷颜色在 WinUI 2.8 上游
        // 就是字面量，编译期已解析过。这里直接取值，既不用遍历资源树，也不用
        // 建主题字典快照（那一段是启动期最大的单项开销）。
        if (GeneratedWinUI2ThemeOverrides.TryGetLiteralBrush(theme, key, out var argb, out var opacity))
        {
            var literal = new SolidColorBrush(global::Windows.UI.Color.FromArgb(
                (byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
            if (opacity < 1.0) literal.Opacity = opacity;
            return literal;
        }

        Brush? Walk(ResourceDictionary rd, string theme, string key, int depth)
        {
            if (depth > 4) return null;

            foreach (var kv in rd.ThemeDictionaries)
            {
                if (!string.Equals(kv.Key?.ToString(), theme, StringComparison.OrdinalIgnoreCase))
                    continue;
                // 与套用一致：主题子字典必须本地枚举比对——TryGetValue 在子字典
                // 没有此键时会回退到父/应用作用域并按当前应用主题返回实例。
                // 这里用批次快照把「每次查找枚举一次」降为「每份字典枚举一次」。
                // 例外：这份主题字典是完整的那一份（条目数与编译期记录一致）且
                // 编译期确认它拥有这个键时，TryGetValue 不会回退，可以 O(1) 取。
                if (kv.Value is ResourceDictionary themed
                    && TryFindOwnEntryFast(themed, theme, key, indexCache, out var value)
                    && value is Brush brush)
                    return brush;
            }

            // 与 XAML 原生一致：后合并的字典优先。必须先看到字面值覆盖层
            // （WinUI2ThemeResources 合并的自包含三主题字典），否则会取到
            // 先合并的 XamlControlsResources 里被错误物化成 Default 颜色的实例。
            var mergedDictionaries = rd.MergedDictionaries;
            for (var i = mergedDictionaries.Count - 1; i >= 0; i--)
            {
                var found = Walk(mergedDictionaries[i], theme, key, depth + 1);
                if (found is not null) return found;
            }
            return null;
        }

        return Walk(appResources, theme, key, 0);
    }

    // 兜底用：WinUI 2 dev/CommonStyles/Common_themeresources_any.xaml 的
    // Default / Light 字面值。按 (theme, semantic) 缓存，保证同一主题内多处
    // 别名指向同一个画刷实例，和平台的共享画刷语义一致。
    private static readonly Dictionary<string, SolidColorBrush> _embeddedBrushes = new();

    private static Brush EmbeddedBrush(string theme, string semantic)
    {
        var cacheKey = theme + "/" + semantic;
        if (_embeddedBrushes.TryGetValue(cacheKey, out var cached)) return cached;

        var dark = !string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase);
        uint argb = semantic switch
        {
            "SubtleFillColorTransparentBrush" => 0x00FFFFFFu,
            "SubtleFillColorSecondaryBrush"   => dark ? 0x0FFFFFFFu : 0x09000000u,
            "SubtleFillColorTertiaryBrush"    => dark ? 0x0AFFFFFFu : 0x06000000u,
            "SubtleFillColorDisabledBrush"    => 0x00FFFFFFu,
            "ControlFillColorDisabledBrush"   => dark ? 0x0AFFFFFFu : 0x06000000u,
            "TextFillColorPrimaryBrush"       => dark ? 0xFFFFFFFFu : 0xE4000000u,
            "TextFillColorSecondaryBrush"     => dark ? 0xC5FFFFFFu : 0x9E000000u,
            "TextFillColorDisabledBrush"      => dark ? 0x5DFFFFFFu : 0x5C000000u,
            _                                 => 0x00FFFFFFu,
        };

        static global::Windows.UI.Color C(uint argb) =>
            global::Windows.UI.Color.FromArgb(
                (byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

        var brush = new SolidColorBrush(C(argb));
        _embeddedBrushes[cacheKey] = brush;
        return brush;
    }

    /// <summary>
    /// 按宽容度分级加载 WinUI 3 原版模板：桥接状态版（完整状态机）→ 去掉状态机
    /// → 去掉 contract7 属性（但模板根仍是 ContentPresenter）→ 纯 C# 保底。
    /// 每一级失败都记下原因，实际生效的级别写进 <see cref="VariantKey"/>。
    /// </summary>
    private static (Style Style, string Variant) LoadSubtleButtonStyle()
    {
        string? lastError = null;
        var attempts = new List<string>();

        foreach (var (variant, mux, contract7, platformRefs) in new[]
                 {
                     ("winui3-setter", true,  true,  true),
                     ("no-mux",        false, true,  true),
                     ("no-contract7",  false, false, true),
                     ("no-platform-refs", false, false, false),
                 })
        {
            try
            {
                var loaded = XamlReader.Load(BuildXaml(mux, contract7, platformRefs)) as Style;
                if (loaded is not null)
                {
                    attempts.Add(variant + ":OK");
                    LoadAttempts = string.Join(" | ", attempts);
                    LastLoadError = null;
                    return (loaded, variant);
                }
                lastError = "XamlReader.Load returned a non-Style object";
                attempts.Add(variant + ":non-Style");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
            {
                lastError = $"{variant}: {ex.GetType().Name}: {ex.Message}";
                attempts.Add(lastError);
                global::Microsoft.UI.Reactor.Core.Diagnostics.DiagnosticLog.SwallowedError(
                    global::Microsoft.UI.Reactor.Core.Diagnostics.LogCategory.Theme,
                    "SelfContainedNamedStyles.SubtleButtonStyle",
                    ex);
            }
        }

        LoadAttempts = string.Join(" | ", attempts);
        LastLoadError = lastError;
        return (BuildFallbackStyle(), "csharp-fallback");
    }

    /// <summary>
    /// WinUI 3 <c>SubtleButtonStyle</c>（Button_themeresources.xaml 297-372 行）在
    /// UWP 运行时上的等价 XAML。三个开关只做「源码里条件 XAML 那一层」的取舍，
    /// 不改状态机结构、不改模板根类型、不引入新配色。
    /// </summary>
    private static string BuildXaml(bool mux, bool contract7, bool platformRefs)
    {
        // WinUI 3 把 AnimatedIcon.State 写在模板根 ContentPresenter 上，子图标靠
        // 平台的祖先传播接管。UWP 运行时 XAML 不允许把这个 MUX 附加属性写在
        // ContentPresenter 上（实测 XamlParseException），也不接受应用内自定义
        // 附加属性（运行时元数据未注册），所以这里不写初始值；VisualState 的
        // Setter 仍按 WinUI 3 原版声明（该语法在运行时可以加载），状态由
        // TitleBar 的 C# 驱动补齐。
        var muxNs = mux ? " xmlns:controls='using:Microsoft.UI.Xaml.Controls'" : "";
        var muxState = "";
        var sizingSetter = contract7
            ? "<Setter Property='BackgroundSizing' Value='InnerBorderEdge' />" : "";
        var sizingBinding = contract7
            ? " BackgroundSizing='{TemplateBinding BackgroundSizing}'" : "";
        var cornerBinding = contract7
            ? " CornerRadius='{TemplateBinding CornerRadius}'" : "";
        var transition = contract7
            ? "<ContentPresenter.BackgroundTransition><BrushTransition Duration='0:0:0.083' /></ContentPresenter.BackgroundTransition>"
            : "";

        var padding = platformRefs ? "{StaticResource ButtonPadding}" : "11,5,11,6";
        var borderThickness = platformRefs ? "{ThemeResource ButtonBorderThemeThickness}" : "1";
        var fontFamily = platformRefs ? "{ThemeResource ContentControlThemeFontFamily}" : "Segoe UI";
        var fontSize = platformRefs ? "{ThemeResource ControlContentThemeFontSize}" : "14";
        var focusVisuals = platformRefs ? "{StaticResource UseSystemFocusVisuals}" : "True";
        var cornerRadius = platformRefs && contract7
            ? "{ThemeResource ControlCornerRadius}" : "4";

        var states =
            VisualState("PointerOver", "SubtleButtonBackgroundPointerOver",
                "SubtleButtonBorderBrushPointerOver", "SubtleButtonForegroundPointerOver",
                mux ? "PointerOver" : null)
          + VisualState("Pressed", "SubtleButtonBackgroundPressed",
                "SubtleButtonBorderBrushPressed", "SubtleButtonForegroundPressed",
                mux ? "Pressed" : null)
          + VisualState("Disabled", "SubtleButtonBackgroundDisabled",
                "SubtleButtonBorderBrushDisabled", "SubtleButtonForegroundDisabled",
                mux ? "Normal" : null);

        return $$"""
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'{{muxNs}}
       TargetType='Button'>
  <Setter Property='Background' Value='{ThemeResource SubtleButtonBackground}' />
  {{sizingSetter}}
  <Setter Property='Foreground' Value='{ThemeResource SubtleButtonForeground}' />
  <Setter Property='BorderBrush' Value='{ThemeResource SubtleButtonBorderBrush}' />
  <Setter Property='BorderThickness' Value='{{borderThickness}}' />
  <Setter Property='Padding' Value='{{padding}}' />
  <Setter Property='HorizontalAlignment' Value='Left' />
  <Setter Property='VerticalAlignment' Value='Center' />
  <Setter Property='FontFamily' Value='{{fontFamily}}' />
  <Setter Property='FontWeight' Value='Normal' />
  <Setter Property='FontSize' Value='{{fontSize}}' />
  <Setter Property='UseSystemFocusVisuals' Value='{{focusVisuals}}' />
  <Setter Property='FocusVisualMargin' Value='-3' />
  <Setter Property='CornerRadius' Value='{{cornerRadius}}' />
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='Button'>
        <ContentPresenter x:Name='ContentPresenter'
              Background='{TemplateBinding Background}'{{sizingBinding}}
              Foreground='{TemplateBinding Foreground}'
              BorderBrush='{TemplateBinding BorderBrush}'
              BorderThickness='{TemplateBinding BorderThickness}'
              Content='{TemplateBinding Content}'
              ContentTemplate='{TemplateBinding ContentTemplate}'
              ContentTransitions='{TemplateBinding ContentTransitions}'{{cornerBinding}}
              Padding='{TemplateBinding Padding}'
              HorizontalContentAlignment='{TemplateBinding HorizontalContentAlignment}'
              VerticalContentAlignment='{TemplateBinding VerticalContentAlignment}'
              AutomationProperties.AccessibilityView='Raw'{{muxState}}>
          {{transition}}
          <VisualStateManager.VisualStateGroups>
            <VisualStateGroup x:Name='CommonStates'>
              <VisualState x:Name='Normal' />
              {{states}}
            </VisualStateGroup>
          </VisualStateManager.VisualStateGroups>
        </ContentPresenter>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
""";
    }

    /// <summary>WinUI 3 的 CommonStates：背景/边框/前景三个状态槽 + 可选的图标状态。</summary>
    private static string VisualState(
        string name, string background, string border, string foreground, string? iconState)
    {
        var setters = iconState is null ? "" : $@"
                  <VisualState.Setters>
                    <Setter Target='ContentPresenter.(controls:AnimatedIcon.State)' Value='{iconState}' />
                  </VisualState.Setters>";

        return $@"<VisualState x:Name='{name}'>
                  <Storyboard>
                    <ObjectAnimationUsingKeyFrames Storyboard.TargetName='ContentPresenter' Storyboard.TargetProperty='Background'>
                      <DiscreteObjectKeyFrame KeyTime='0' Value='{{ThemeResource {background}}}' />
                    </ObjectAnimationUsingKeyFrames>
                    <ObjectAnimationUsingKeyFrames Storyboard.TargetName='ContentPresenter' Storyboard.TargetProperty='BorderBrush'>
                      <DiscreteObjectKeyFrame KeyTime='0' Value='{{ThemeResource {border}}}' />
                    </ObjectAnimationUsingKeyFrames>
                    <ObjectAnimationUsingKeyFrames Storyboard.TargetName='ContentPresenter' Storyboard.TargetProperty='Foreground'>
                      <DiscreteObjectKeyFrame KeyTime='0' Value='{{ThemeResource {foreground}}}' />
                    </ObjectAnimationUsingKeyFrames>
                  </Storyboard>{setters}
                </VisualState>";
    }

    /// <summary>XAML 运行时完全不可用时的最低保底：至少不能退化成带边框的 UWP 按钮。</summary>
    /// <remarks>
    /// 不设置 Foreground：这里曾按「应用主题」硬编码黑白，而 Gallery 用元素级
    /// <c>RequestedTheme</c>、应用主题固定为 Dark，导致 Light 下标题栏前景仍是
    /// <c>#FFFFFFFF</c>。保底样式交给平台 Button 的默认前景（由主题资源求值）。
    /// </remarks>
    private static Style BuildFallbackStyle()
    {
        var clear = new SolidColorBrush(global::Windows.UI.Colors.Transparent);

        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(Button.BackgroundProperty, clear));
        style.Setters.Add(new Setter(Button.BorderBrushProperty, clear));
        style.Setters.Add(new Setter(Button.BorderThicknessProperty, new Thickness(1)));
        style.Setters.Add(new Setter(Button.PaddingProperty, new Thickness(11, 5, 11, 6)));
        return style;
    }
}
