using System;
using System.Collections.Generic;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Reactor.Uwp.Hosting;
using ReactorApplication = Reactor.Uwp.Hosting.ReactorApplication;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace Reactor.Uwp.Internal;

/// <summary>
/// <see cref="TitleBarElement"/> 的 handler——UWP 版应用顶栏。
/// </summary>
/// <remarks>
/// <para>
/// <b>官方那边是"一只控件"，我们这边是"照着控件模板自己搭的一行 Grid"。</b>
/// 官方 <c>TitleBarElement</c> 挂在 WinUI 3 的 <c>Microsoft.UI.Xaml.Controls.TitleBar</c> 上，
/// 那只控件在 UWP 不存在（编译探针：类型解析不到）。所以这里逐项复刻它的模板与状态机——
/// 出处是 <c>microsoft-ui-xaml/controls/dev/TitleBar/</c>（离线读 git 对象）：
/// <list type="table">
/// <item><term>列序 / 列宽</term><description><c>TitleBar.xaml</c> 的
/// <c>Grid.ColumnDefinitions</c>：左内缩 2 → 返回键 → 面板键 → 图标 → 标题 → 副标题 →
/// 内容(*) → 右端 → 最小拖拽区 48 → 右内缩 0。官方另有 <c>LeftHeader</c> 两列，
/// 但<b>元素的记录体里没有 <c>LeftHeader</c></b>（现读 <c>Element.cs:5117-5345</c> 整段记录体，
/// 含 <c>internal</c> 那两条，都没有这个成员名）。
/// 那一格官方自己也喂不进去 ⇒ 我们整个不建。</description></item>
/// <item><term>尺寸 / 字形 / 边距</term><description><c>TitleBar_themeresources.xaml:77-99</c>：
/// 32 / 48 两档高度、按钮宽 40 + <c>Margin 2</c> + <c>FontSize 16</c>、
/// 图标 <c>16×16</c> + <c>Margin 0,0,16,0</c>、标题 <c>Margin 0,0,8,0</c>、
/// 副标题 <c>Margin 0,0,16,0</c>、两者都是 <c>CaptionTextBlockStyle</c> + 截断省略号。</description></item>
/// <item><term>显隐规则</term><description><c>TitleBar.cpp</c>：
/// <c>UpdateTitle</c>(:483) / <c>UpdateSubtitle</c>(:542) 按<b>非空字符串</b>显隐；
/// <c>UpdateBackButton</c>(:389) / <c>UpdatePaneToggleButton</c>(:411) 按那两个 bool；
/// <c>UpdateHeight</c>(:437)——<b>三个内容槽全空就是 32，任一有内容就是 48</b>，
/// 这件事与 <c>HeightOption</c> 无关，是本族最容易被漏掉的一条。</description></item>
/// </list>
/// </para>
/// <para>
/// <b>拖拽区为什么是一行里"最底层的兄弟 Border"而不是整行。</b>官方把<b>控件本体</b>交给
/// <c>Window.SetTitleBar</c>，靠的是 WinUI 3 那套 <c>InputNonClientPointerSource</c>：
/// 控件自己算出"哪些子件可交互、把它们从拖拽区里挖掉"（<c>TitleBar.cpp</c> 的
/// <c>UpdateInteractableElementsList</c> / <c>UpdateDragRegion</c>，也就是
/// <c>AutoRefreshDragRegions</c> 与 <c>IsDragRegion</c> 那两条 API 背后的机器）。
/// UWP 的 <c>Window.Current.SetTitleBar(元素)</c> 没有这台机器：它只是把<b>那个元素的矩形</b>
/// 交给窗口当标题栏。于是做法换成"层"：拖拽条压在<b>最底层</b>（<c>Canvas.SetZIndex(strip, -1)</c>、
/// <c>Background=Transparent</c> 才有命中面），可交互槽位是盖在它上面的兄弟；
/// 纯展示的图标与标题/副标题写 <c>IsHitTestVisible=false</c>，命中落回拖拽条，
/// 所以"在标题文字上按住能拖动窗口"这件事与官方一致。
/// 【未证】"拖得动 + 按钮点得动"两头都要真机手感验一次才算数（静态复刻不等于运行期成立），
/// 已挂进 <c>docs/parity/api-gap.md</c> §24 的真机账。
/// </para>
/// <para>
/// <b>接不到的一律不接</b>（口径：宁可让官方调用点在编译期挂，不许空转顶数）：
/// 系统 caption 高度（<c>CoreApplicationViewTitleBar.Height</c> 只读，写它是 <c>CS0200</c>）、
/// 窗口图标继承链（UWP 无窗口图标、本库 <c>WindowSpec.Icon</c> 也未声明）。逐条判据在
/// <see cref="TitleBarElement"/> 的头注释里。
/// <b>同一段里原来还列着 <c>Set(Action&lt;WinUI.TitleBar&gt;)</c>，本批出列了</b>：
/// 那只控件类型确实不存在，但挂载身份存在（就是本 handler 挂的这只 <c>Grid</c>），
/// 所以给的是 <c>Set(Action&lt;Grid&gt;)</c>，见 <c>Elements/ElementSetExtensions.cs</c>。
/// "控件类型没有"不等于"逃生阀给不了"——这一条是 <c>SetContractTests</c> 的
/// "有 handler 却不给＝漏"判据现读的，不是我改口径改出来的。
/// </para>
/// </remarks>
internal sealed class TitleBarHandler : ElementHandler<TitleBarElement, Grid>
{
    // 数值逐条对着 TitleBar_themeresources.xaml:77-99 抄，改一个数就是改官方外观。
    private const double CompactHeight = 32;
    private const double ExpandedHeight = 48;
    private const double LeftPaddingWidth = 2;
    private const double RightPaddingWidth = 0;
    private const double MinDragRegionWidth = 48;
    private const double ButtonWidth = 40;
    private const double IconMaxSize = 16;
    private const string BackButtonGlyph = "\uE72B";
    private const string PaneToggleGlyph = "\uE700";

    /// <summary>官方模板里那 12 列的列号（去掉喂不进内容的 LeftHeader 两列后重排）。</summary>
    private static class Column
    {
        public const int LeftPadding = 0;
        public const int Back = 1;
        public const int PaneToggle = 2;
        public const int Icon = 3;
        public const int Title = 4;
        public const int Subtitle = 5;
        public const int Content = 6;
        public const int RightHeader = 7;
        public const int MinDrag = 8;
        public const int RightPadding = 9;
        public const int Count = 10;
    }

    /// <summary>一行顶栏搭出来的那些零件，连同"上一帧喂进槽位的元素"（卸载与 patch 都要用）。</summary>
    private sealed class Parts
    {
        public required Grid Layout { get; init; }
        public required Border DragStrip { get; init; }
        public required Viewbox IconHost { get; init; }
        public required TextBlock TitleText { get; init; }
        public required TextBlock SubtitleText { get; init; }
        public required Button BackButton { get; init; }
        public required Button PaneToggleButton { get; init; }
        public required Grid ContentHost { get; init; }
        public required Grid RightHeaderHost { get; init; }

        /// <summary>槽位配对：只有 handler 知道"哪个 native 对应哪个 Element"（见 <c>ExtraSlotsOf</c>）。</summary>
        public Element? IconSlotElement;
        public UIElement? IconNative;
        public Element? ContentSlotElement;
        public UIElement? ContentNative;
        public Element? RightHeaderSlotElement;
        public UIElement? RightHeaderNative;

        /// <summary>上一次写进窗口标题的那句（撤掉声明时要按它判断"现在的标题还是不是我写的"）。</summary>
        public string? AppliedWindowTitle;

        // 窄窗退紧凑那一档的状态机，字段名与语义都跟着官方 TitleBar.cpp:163-193 走。
        public bool IsCompact;
        public double CompactThresholdWidth;
    }

    private static readonly WeakTable<Grid, Parts> Registry = new();

    /// <summary>当前被注册成拖拽区的那个条（多条顶栏时"最后挂载者赢"，卸载只撤自己那条）。</summary>
    private static WeakReference<Border>? _designatedStrip;

    /// <summary>窗口标题被本族接走之前那句原话（官方 <c>m_defaultAppWindowTitle</c>，捕获一次）。</summary>
    private static string? _defaultWindowTitle;

    /// <summary>最后一次由顶栏元素写进窗口的标题（官方 <c>ResetTitle</c> 的比对基准）。</summary>
    private static string? _lastWindowTitleFromBar;

    protected override Grid Mount(Reconciler reconciler, TitleBarElement element)
    {
        var root = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };
        var parts = BuildVisualTree(root);
        Registry.Set(root, parts);

        ApplyGeometry(root, parts, element);
        ApplyChrome(parts, old: null, element);
        ApplyCallbacks(reconciler, parts, element);
        ApplyTexts(parts, old: null, element);
        ApplyIconSlot(reconciler, parts, element);
        ApplySlot(reconciler, parts.ContentHost, parts, SlotKind.Content, element);
        ApplySlot(reconciler, parts.RightHeaderHost, parts, SlotKind.RightHeader, element);

        DesignateDragRegion(parts.DragStrip);
        ApplyWindowTitle(element.Title, parts);

        // 窗口侧那一半账（延伸 / 下压 / caption 明暗）——对应官方 RegisterWindowTitleBar
        // 里 mount 那条 Imperative（Element.cs:5224-5233）。
        ReactorApplication.TitleBarElementMounted(root, element.PreferredTheme);
        return root;
    }

    protected override void Update(
        Reconciler reconciler,
        TitleBarElement oldElement,
        TitleBarElement newElement,
        Grid control)
    {
        if (!Registry.TryGetValue(control, out var parts))
        {
            return;
        }

        ApplyGeometry(control, parts, newElement);
        ApplyChrome(parts, oldElement, newElement);
        ApplyCallbacks(reconciler, parts, newElement);
        ApplyTexts(parts, oldElement, newElement);

        // 图标载荷是 record（值相等 = 形状相等），所以这里能直接用 == 比"形状换没换"：
        // 每帧 new 一个 FontIconData("E713") 不会让图标重建（比引用就必然每帧重建 → 闪）。
        if (oldElement.Icon != newElement.Icon)
        {
            ApplyIconSlot(reconciler, parts, newElement);
        }

        ApplySlot(reconciler, parts.ContentHost, parts, SlotKind.Content, newElement);
        ApplySlot(reconciler, parts.RightHeaderHost, parts, SlotKind.RightHeader, newElement);

        if (oldElement.Title != newElement.Title)
        {
            ApplyWindowTitle(newElement.Title, parts);
        }

        // 官方 update 侧只重做 theme + height（Element.cs:5229-5233），不重设拖拽区：
        // 条还是那条、区域跟着布局走，没有"重注册"这件事可做。
        ReactorApplication.TitleBarElementUpdated(control, newElement.PreferredTheme);
    }

    protected override void Unmount(Reconciler reconciler, Grid control)
    {
        if (Registry.TryGetValue(control, out var parts))
        {
            // 事件先解；槽位不在这里递归，交给 UnmountTree 顺着 ExtraSlotsOf 往下走
            // （本库这条规矩见 Handlers.Shell.cs:108 那段注释）。
            reconciler.RebindButtonClick(parts.BackButton, null);
            reconciler.RebindButtonClick(parts.PaneToggleButton, null);

            // 这里**不能** Registry.Remove(control)，也**不能**把配对字段清成 null。
            // 现读的调用顺序（Internal/Reconciler.cs）：UnmountTree(:1045) 先跑 UnmountNode，
            // UnmountNode 在 :1135 才调 handler.Unmount；而 ExtraSlotsOf 是同一个
            // UnmountTree 里的**下一步**(:1081)。也就是说 Unmount 跑在 ExtraSlotsOf 之前——
            // 在本方法里抹掉配对，紧接着那一次 ExtraSlotsOf 只能报空（或报出 native + null），
            // 三个槽里的子树要么不回收、要么拿 EmptyElement 去解，两种都是泄漏。
            // 【本批据此修掉的两处同形状缺陷】SplitViewHandler 与 TwoPaneViewHandler 原先正是
            // 在 Unmount 里 Remove 了那张也被 ExtraSlotsOf 读的表，Pane / Pane1 / Pane2 的子树
            // 因此从不递归回收——见 EchoContractTests 那一条反向判据与 Handlers.Shell.cs /
            // Handlers.Overlays.cs 的注释。
            // 少写这一次 Remove 也不泄漏内存：键是控件自己，表是弱键的（见 WeakTable 的类注释）。
        }

        // 拖拽区：只有"这个条正是当前被注册的那一个"才撤回 null，否则会把另一条还活着的
        // 顶栏的拖拽区一起撤掉（多条同时挂载是官方明确支持的形状）。
        if (_designatedStrip?.TryGetTarget(out var strip) == true &&
            DragStripBelongsTo(control, strip))
        {
            _designatedStrip = null;
            try
            {
                // UWP 的 SetTitleBar 参数在投影里是非空 UIElement，但平台确实接受 null
                // （传 null 就是"取消自定义标题栏"）——所以这里按 null! 递交。
                Window.Current?.SetTitleBar(null!);
            }
            catch (Exception ex)
            {
                ReactorApplication.Trace("TitleBar drag region withdraw failed: " + ex.Message);
            }
        }

        WithdrawWindowTitle(control);
        ReactorApplication.TitleBarElementUnmounted(control);
    }

    /// <summary>
    /// 卸载递归用的槽位配对：三个内容槽（图标 / 中间 / 右端）都在自建 Grid 的 <c>Children</c> 里，
    /// 不是任何"内容属性"，所以通用路径认不出来，必须由这里报。
    /// </summary>
    protected override IReadOnlyList<(UIElement Native, Element? Element)> ExtraSlotsOf(Grid control)
    {
        if (!Registry.TryGetValue(control, out var parts))
        {
            return Array.Empty<(UIElement, Element?)>();
        }

        var slots = new List<(UIElement, Element?)>(3);
        if (parts.IconNative is { } icon)
        {
            slots.Add((icon, parts.IconSlotElement));
        }

        if (parts.ContentNative is { } content)
        {
            slots.Add((content, parts.ContentSlotElement));
        }

        if (parts.RightHeaderNative is { } right)
        {
            slots.Add((right, parts.RightHeaderSlotElement));
        }

        return slots;
    }

    // ── 搭树 ──────────────────────────────────────────────────────

    /// <summary>按官方模板的列序搭出这一行，并登记窄窗退紧凑的监听。</summary>
    private static Parts BuildVisualTree(Grid root)
    {
        var layout = new Grid { VerticalAlignment = VerticalAlignment.Top };
        for (var i = 0; i < Column.Count; i++)
        {
            layout.ColumnDefinitions.Add(i switch
            {
                Column.LeftPadding => new ColumnDefinition { Width = new GridLength(LeftPaddingWidth) },
                Column.Content => new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                Column.MinDrag => new ColumnDefinition { Width = new GridLength(MinDragRegionWidth) },
                Column.RightPadding => new ColumnDefinition { Width = new GridLength(RightPaddingWidth) },
                _ => new ColumnDefinition { Width = GridLength.Auto },
            });
        }

        // 拖拽条：最底层的兄弟，横跨全部列。Background 必须是实例（哪怕是 Transparent），
        // 否则整条不参与命中测试，拖不动。
        var strip = new Border
        {
            Background = new SolidColorBrush(Windows.UI.Colors.Transparent),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        Grid.SetColumnSpan(strip, Column.Count);
        // UWP 的层序钩子是 Canvas.ZIndex（Panel.ZIndex 是 WPF 那条，这里没有；
        // 本库 Handlers.Panels.cs:48 用的同一个）。写成 -1 是让"后加进来的可交互兄弟"
        // 一定压在拖拽条上方，不依赖 Children 的添加顺序。
        Canvas.SetZIndex(strip, -1);
        layout.Children.Add(strip);

        var backButton = MakeChromeButton(BackButtonGlyph, "Back", "Back");
        Grid.SetColumn(backButton, Column.Back);
        layout.Children.Add(backButton);

        // 面板键的名字与提示官方是同一条串（TitleBar.cpp:901 取 SR_NavigationButtonToggleName，
        // :906 直接把那条 AutomationProperties.Name 当 ToolTip 内容），
        // 英文值 "Toggle Navigation" 在 controls/dev/TitleBar/Strings/en-us/Resources.resw；
        // 返回键的 Name 与 ToolTip 是两条资源、英文值都叫 "Back"
        // （controls/dev/NavigationView/Strings/en-us/Resources.resw 的 NavigationBackButtonName /
        // NavigationBackButtonToolTip，TitleBar.cpp:876 / :882 分别取）。
        var paneToggleButton = MakeChromeButton(PaneToggleGlyph, "Toggle Navigation", "Toggle Navigation");
        Grid.SetColumn(paneToggleButton, Column.PaneToggle);
        layout.Children.Add(paneToggleButton);

        var iconHost = new Viewbox
        {
            MaxWidth = IconMaxSize,
            MaxHeight = IconMaxSize,
            Margin = new Thickness(0, 0, 16, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
            // 展示件不参与命中：命中落回拖拽条，才做得到"在图标上按住能拖窗"。
            IsHitTestVisible = false,
        };
        Grid.SetColumn(iconHost, Column.Icon);
        layout.Children.Add(iconHost);

        var titleText = MakeCaptionText(marginRight: 8);
        Grid.SetColumn(titleText, Column.Title);
        layout.Children.Add(titleText);

        // 副标题那格官方用的前景是 TextFillColorSecondaryBrush（60% 档）。
        var subtitleText = MakeCaptionText(marginRight: 16);
        SetSecondaryForeground(subtitleText);
        Grid.SetColumn(subtitleText, Column.Subtitle);
        layout.Children.Add(subtitleText);

        var contentHost = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        Grid.SetColumn(contentHost, Column.Content);
        layout.Children.Add(contentHost);

        var rightHeaderHost = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(rightHeaderHost, Column.RightHeader);
        layout.Children.Add(rightHeaderHost);

        root.Children.Add(layout);

        var parts = new Parts
        {
            Layout = layout,
            DragStrip = strip,
            IconHost = iconHost,
            TitleText = titleText,
            SubtitleText = subtitleText,
            BackButton = backButton,
            PaneToggleButton = paneToggleButton,
            ContentHost = contentHost,
            RightHeaderHost = rightHeaderHost,
        };

        // 窄窗退紧凑：官方那条判据挂在控件自己的 OnSizeChanged 上（TitleBar.cpp:163-193），
        // 且整段只在 Content 非空时才跑。这里同样只盯这一行的宽度。
        layout.SizeChanged += (_, args) => OnBarSizeChanged(parts, args.NewSize.Width);
        return parts;
    }

    /// <summary>
    /// 两个 chrome 按钮（返回 / 面板开合）。
    /// </summary>
    /// <remarks>
    /// 官方那两条样式（<c>TitleBarBackButtonStyle</c> / <c>TitleBarPaneToggleButtonStyle</c>）
    /// 是<b>自带 ControlTemplate 的 subtle 底</b>：透明常态、悬停 <c>SubtleFillColorSecondary</c>、
    /// 按下 <c>Tertiary</c>。UWP 纯代码造不出 <c>ControlTemplate</c>（没有
    /// <c>FrameworkElementFactory</c>，<c>XamlReader.Load</c> 一份又要把主题键赌上去、
    /// 键不在就整段抛），所以这里走"默认模板 + 透明底 + 零边框"：常态观感一致，
    /// 悬停/按下交给系统默认那套高亮。<b>这是一处刻意保留的近似</b>，
    /// 不是"官方这么做"，记在 §24。
    /// <para>
    /// 文案：官方从控件内部资源表取本地化串（<c>TitleBar.cpp:876</c> 的
    /// <c>SR_NavigationBackButtonName</c>、<c>:882</c> 的 <c>SR_NavigationBackButtonToolTip</c>、
    /// <c>:901</c> 的 <c>SR_NavigationButtonToggleName</c>），那份 resw UWP 侧按不到键，
    /// 所以这里直接写英文值（值现读：<c>Back</c> / <c>Back</c> / <c>Toggle Navigation</c>），
    /// 并把"该本地化"记成欠账。<b>副标题那格与图标都没有 ToolTip</b>——官方也没有。
    /// </para>
    /// </remarks>
    private static Button MakeChromeButton(string glyph, string automationName, string tooltip)
    {
        var button = new Button
        {
            Content = glyph,
            Width = ButtonWidth,
            Margin = new Thickness(2),
            FontSize = 16,
            Visibility = Visibility.Collapsed,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Windows.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            UseSystemFocusVisuals = true,
        };

        if (Application.Current?.Resources.TryGetValue("SymbolThemeFontFamily", out var font) == true &&
            font is FontFamily fontFamily)
        {
            button.FontFamily = fontFamily;
        }
        else
        {
            button.FontFamily = new FontFamily("Segoe MDL2 Assets");
        }

        AutomationProperties.SetName(button, automationName);
        ToolTipService.SetToolTip(button, tooltip);
        return button;
    }

    /// <summary>标题 / 副标题那一格：<c>CaptionTextBlockStyle</c>（12px）+ 截断省略号。</summary>
    private static TextBlock MakeCaptionText(double marginRight)
    {
        var text = new TextBlock
        {
            Margin = new Thickness(0, 0, marginRight, 0),
            Style = CaptionStyle(),
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = 0,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
        };
        return text;
    }

    /// <summary>
    /// <c>CaptionTextBlockStyle</c> 是 XAML 资源，纯代码只能按 key 取；取不到就退回
    /// 手写 12px（官方那个样式在 UWP 的 generic.xaml 里确有，退路只为"宿主没加载到位"兜底）。
    /// </summary>
    private static Style? CaptionStyle() =>
        Application.Current?.Resources.TryGetValue("CaptionTextBlockStyle", out var found) == true &&
        found is Style style
            ? style
            : null;

    /// <summary>副标题的次要前景：WinUI 3 是 <c>TextFillColorSecondary</c>，UWP 不一定有那个 token 键。</summary>
    private static void SetSecondaryForeground(TextBlock text)
    {
        // 顺序是"越靠前越像官方"：新 token → UWP 系统笔刷 → 干脆不写（用默认前景）。
        // 绝不能在这里发一把 Transparent 了事——那是把副标题画没了。
        Brush? brush = null;
        if (ThemeResource.TryBrush("TextFillColorSecondaryBrush", out var newToken))
        {
            brush = newToken;
        }
        else if (ThemeResource.TryBrush("SystemControlForegroundBaseMediumHighBrush", out var system))
        {
            brush = system;
        }

        if (brush is not null)
        {
            text.Foreground = brush;
        }
    }

    // ── 逐帧下发 ──────────────────────────────────────────────────

    /// <summary>
    /// 两半高度。官方也是两半，而且<b>两半的判据不同</b>：
    /// 控件本体只由 <c>HeightOption</c> 决定（<c>Element.cs:5318-5321</c>：Tall → 48，否则 NaN），
    /// 模板内层那个 <c>PART_LayoutRoot</c> 却由<b>三个内容槽有没有内容</b>决定
    /// （<c>TitleBar.cpp:437</c>：<c>Content/LeftHeader/RightHeader</c> 全空 → 32，否则 48）。
    /// 少写后者就会出现"裸顶栏 48 高、官方裸顶栏 32 高"这种一眼看得出的差。
    /// </summary>
    private static void ApplyGeometry(Grid root, Parts parts, TitleBarElement element)
    {
        root.Height = element.HeightOption == WindowTitleBarHeight.Tall ? ExpandedHeight : double.NaN;
        parts.Layout.Height = element.Content is not null || element.RightHeader is not null
            ? ExpandedHeight
            : CompactHeight;
    }

    /// <summary>两个按钮的显隐与可用性——严格按官方那两个独立判据，不做"可见即可用"的合并。</summary>
    private static void ApplyChrome(Parts parts, TitleBarElement? old, TitleBarElement element)
    {
        if (old is null || old.IsBackButtonVisible != element.IsBackButtonVisible)
        {
            parts.BackButton.Visibility = element.IsBackButtonVisible ? Visibility.Visible : Visibility.Collapsed;
        }

        if (old is null || old.IsBackButtonEnabled != element.IsBackButtonEnabled)
        {
            parts.BackButton.IsEnabled = element.IsBackButtonEnabled;
        }

        if (old is null || old.IsPaneToggleButtonVisible != element.IsPaneToggleButtonVisible)
        {
            parts.PaneToggleButton.Visibility =
                element.IsPaneToggleButtonVisible ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>
    /// 两个按钮的回调接线（官方那两条 <c>HandCodedEvent</c>：控件事件 <c>BackRequested</c>
    /// (<c>Element.cs:5236</c>) 与 <c>PaneToggleRequested</c> (<c>Element.cs:5243</c>)）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 官方用<b>静态 trampoline</b> + <c>GetElementTag(控件)</c> 反查元素，为的是每帧不重复订阅
    /// （委托对象必须是同一个实例，否则 <c>+=</c>/<c>-=</c> 配不上对）。这里不需要那套机器：
    /// <c>RebindButtonClick</c> 本来就是"先按控件查旧委托、解绑、再绑新的"（<c>Reconciler.cs:1290</c>），
    /// 等价于官方那个 <c>slotIsNull</c>/<c>setSlot</c> 的记账。
    /// </para>
    /// <para>
    /// 每帧无条件重绑，不按"回调变没变"设闸门——回调是 <c>Action</c>，lambda 每帧都是新对象，
    /// 比引用必然判成"变了"、比内容又等于把委托反解（做不到）。本库对 <c>ButtonElement.OnClick</c>
    /// 是同一个处理，保持一致。
    /// </para>
    /// <para>
    /// 【口径】<c>IsBackButtonEnabled = false</c> 时按钮照旧存在、只是点不动（官方 <c>UpdateBackButton</c>
    /// 的 <c>IsEnabled</c> 判据），<b>不</b>在这里顺手改成"没回调就隐藏"——那是把两条独立判据合成一条，
    /// 会出现"绑了回调却看不见返回键"这种官方没有的形状。
    /// </para>
    /// </remarks>
    private static void ApplyCallbacks(Reconciler reconciler, Parts parts, TitleBarElement element)
    {
        reconciler.RebindButtonClick(parts.BackButton, element.OnBackRequested);
        reconciler.RebindButtonClick(parts.PaneToggleButton, element.OnPaneToggleRequested);
    }

    /// <summary>标题与副标题：非空才显示（官方 <c>UpdateTitle</c>/<c>UpdateSubtitle</c> 的判据）。</summary>
    private static void ApplyTexts(Parts parts, TitleBarElement? old, TitleBarElement element)
    {
        if (old is null || old.Title != element.Title)
        {
            parts.TitleText.Text = element.Title ?? string.Empty;
            if (!parts.IsCompact)
            {
                parts.TitleText.Visibility =
                    string.IsNullOrEmpty(element.Title) ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        if (old is null || old.Subtitle != element.Subtitle)
        {
            parts.SubtitleText.Text = element.Subtitle ?? string.Empty;
            if (!parts.IsCompact)
            {
                parts.SubtitleText.Visibility =
                    string.IsNullOrEmpty(element.Subtitle) ? Visibility.Collapsed : Visibility.Visible;
            }
        }
    }

    /// <summary>图标槽：官方是 <c>Viewbox</c> 包 <c>TemplateSettings.IconElement</c>，这里包 <see cref="Microsoft.UI.Reactor.Core.IconElement"/>。</summary>
    private static void ApplyIconSlot(Reconciler reconciler, Parts parts, TitleBarElement element)
    {
        if (element.Icon is null)
        {
            if (parts.IconNative is not null)
            {
                var stale = parts.IconNative;
                var staleElement = parts.IconSlotElement;
                parts.IconNative = null;
                parts.IconSlotElement = null;
                parts.IconHost.Child = null;
                parts.IconHost.Visibility = Visibility.Collapsed;
                reconciler.UnmountNative(stale, staleElement ?? EmptyElement.Instance);
            }

            return;
        }

        var iconElement = new Microsoft.UI.Reactor.Core.IconElement(element.Icon);

        if (parts.IconNative is null)
        {
            parts.IconNative = reconciler.Build(iconElement);
            parts.IconSlotElement = iconElement;
            parts.IconHost.Child = parts.IconNative;
            parts.IconHost.Visibility = Visibility.Visible;
            return;
        }

        // Patch 要的是"上一帧的元素 + 这一帧的元素"这一对，所以先把旧的那句取出来再覆盖字段：
        // 先赋 parts.IconSlotElement = iconElement 再把同一个对象当 oldElement 传进去，
        // 等于告诉 reconciler"什么都没变"，图标换形只会静默不生效（写完第一版就是这个形状）。
        if (Reconciler.CanPatch(parts.IconSlotElement, iconElement) &&
            parts.IconSlotElement is { } patchableOld)
        {
            parts.IconSlotElement = iconElement;
            reconciler.Patch(parts.IconNative!, patchableOld, iconElement);
            return;
        }

        var previous = parts.IconNative;
        var previousElement = parts.IconSlotElement;
        parts.IconNative = reconciler.Build(iconElement);
        parts.IconSlotElement = iconElement;
        parts.IconHost.Child = parts.IconNative;
        parts.IconHost.Visibility = Visibility.Visible;

        if (previousElement is not null)
        {
            reconciler.UnmountNative(previous, previousElement);
        }
    }

    private enum SlotKind
    {
        Content,
        RightHeader,
    }

    /// <summary>
    /// 内容槽：能就地 patch 就 patch，换了元素类型才重建（与 <c>SplitViewHandler.ApplyPane</c> 同形）。
    /// </summary>
    /// <remarks>
    /// 上一帧喂进这个槽的是<b>哪个子元素</b>，只有 <see cref="Parts"/> 知道（槽是自建 Grid 的
    /// <c>Children[0]</c>，不是内容属性，reconciler 的通用路径认不出来）。所以这里从 parts 取
    /// <c>previous</c>，绝不要把外层的"上一帧顶栏元素"当 oldChild 传进来——那是父，不是槽里的子，
    /// 一旦传错，patch 比的是类型不同的两个对象（永远不可 patch → 每帧重建闪一下），
    /// 卸载时还会拿父元素去 <c>UnmountNative</c> 子控件（配不上对，子树的 handler 状态泄漏）。
    /// </remarks>
    private static void ApplySlot(
        Reconciler reconciler,
        Grid host,
        Parts parts,
        SlotKind slot,
        TitleBarElement element)
    {
        var next = slot == SlotKind.Content ? element.Content : element.RightHeader;
        var previous = slot == SlotKind.Content ? parts.ContentSlotElement : parts.RightHeaderSlotElement;
        var current = host.Children.Count > 0 ? host.Children[0] : null;

        if (next is null)
        {
            if (current is not null)
            {
                host.Children.Clear();
                reconciler.UnmountNative(current, previous ?? EmptyElement.Instance);
            }

            SetSlotNative(parts, slot, native: null, element: null);

            // 空了也要走一次尺寸判据：官方是从"有内容"退"无内容"时重算高度与紧凑档的。
            OnBarSizeChanged(parts, parts.Layout.ActualWidth);
            return;
        }

        if (current is null)
        {
            var native = reconciler.Build(next);
            host.Children.Add(native);
            SetSlotNative(parts, slot, native, next);
            return;
        }

        if (previous is not null && Reconciler.CanPatch(previous, next))
        {
            reconciler.Patch(current, previous, next);
            SetSlotNative(parts, slot, current, next);
            return;
        }

        if (previous is not null)
        {
            reconciler.UnmountNative(current, previous);
        }

        var rebuilt = reconciler.Build(next);
        host.Children.Clear();
        host.Children.Add(rebuilt);
        SetSlotNative(parts, slot, rebuilt, next);
    }

    private static void SetSlotNative(Parts parts, SlotKind slot, UIElement? native, Element? element)
    {
        if (slot == SlotKind.Content)
        {
            parts.ContentNative = native;
            parts.ContentSlotElement = element;
        }
        else
        {
            parts.RightHeaderNative = native;
            parts.RightHeaderSlotElement = element;
        }
    }

    // ── 窄窗退紧凑（官方 TitleBar.cpp:163-193 的那台小状态机）──────

    /// <remarks>
    /// 官方判据原文：<c>Content() != nullptr</c> 时，若还没进紧凑且
    /// <c>contentArea.DesiredSize().Width &gt;= contentAreaGrid.ActualWidth()</c>，
    /// 就<b>把当时的窗宽记成阈值</b>并退紧凑；此后
    /// <c>args.NewSize().Width &gt;= 阈值</c> 才回展开、并重发标题与副标题的显隐。
    /// 我们的对应物：DesiredSize 取内容槽里那个 native 的、ActualWidth 取内容格本身的、
    /// 宽度取这一行自己的。语义一致（"内容放不下就宁可先把标题让掉"）。
    /// </remarks>
    private static void OnBarSizeChanged(Parts parts, double width)
    {
        var content = parts.ContentNative;
        if (content is null)
        {
            // 没有中间格就没有"放不下"这件事：官方整段判据也包在 Content() != nullptr 里。
            if (parts.IsCompact)
            {
                parts.IsCompact = false;
                parts.CompactThresholdWidth = 0;
                ApplyCompact(parts, compact: false);
            }

            return;
        }

        if (!parts.IsCompact &&
            parts.CompactThresholdWidth == 0 &&
            content.DesiredSize.Width >= parts.ContentHost.ActualWidth &&
            parts.ContentHost.ActualWidth > 0)
        {
            parts.CompactThresholdWidth = width;
            parts.IsCompact = true;
            ApplyCompact(parts, compact: true);
            return;
        }

        if (parts.IsCompact && width >= parts.CompactThresholdWidth && parts.CompactThresholdWidth > 0)
        {
            parts.CompactThresholdWidth = 0;
            parts.IsCompact = false;
            ApplyCompact(parts, compact: false);
        }
    }

    /// <summary>紧凑档的效果：收掉标题与副标题，内容改左对齐 + 右 16 边距（官方 <c>Compact</c> 那组 setter）。</summary>
    private static void ApplyCompact(Parts parts, bool compact)
    {
        // 对齐与边距是 FrameworkElement 的属性，槽里的 native 只声明为 UIElement；
        // 官方那两条 setter 也是打在内容根元素上的，所以这里做一次模式匹配而不是强转。
        var content = parts.ContentNative as FrameworkElement;

        if (compact)
        {
            parts.TitleText.Visibility = Visibility.Collapsed;
            parts.SubtitleText.Visibility = Visibility.Collapsed;
            if (content is not null)
            {
                content.HorizontalAlignment = HorizontalAlignment.Left;
                content.Margin = new Thickness(0, 0, 16, 0);
            }

            return;
        }

        parts.ContentHost.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (content is not null)
        {
            content.ClearValue(FrameworkElement.HorizontalAlignmentProperty);
            content.ClearValue(FrameworkElement.MarginProperty);
        }

        // 重发一次非紧凑档的显隐（官方 :185-186 就是 UpdateTitle/UpdateSubtitle）
        parts.TitleText.Visibility = string.IsNullOrEmpty(parts.TitleText.Text)
            ? Visibility.Collapsed
            : Visibility.Visible;
        parts.SubtitleText.Visibility = string.IsNullOrEmpty(parts.SubtitleText.Text)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    // ── 拖拽区注册 ────────────────────────────────────────────────

    /// <remarks>
    /// 官方判据逐条搬（<c>Element.cs:5268-5272</c>）：<c>ExtendsContentIntoTitleBar</c> 被显式
    /// 写成 <c>false</c> 就<b>整个跳过</b>——内容没延伸进 caption，那一行根本不在 caption 里，
    /// 注册它反而把系统标题栏的命中抢走。
    /// </remarks>
    private static void DesignateDragRegion(Border strip)
    {
        if (!ReactorApplication.ShouldDesignateTitleBarDragRegion)
        {
            return;
        }

        try
        {
            Window.Current?.SetTitleBar(strip);
            _designatedStrip = new WeakReference<Border>(strip);
        }
        catch (Exception ex)
        {
            ReactorApplication.Trace("TitleBar drag region failed: " + ex.Message);
        }
    }

    /// <summary>"这个控件卸载时，被注册的拖拽条是不是它自己那一条"。</summary>
    private static bool DragStripBelongsTo(Grid control, Border strip) =>
        Registry.TryGetValue(control, out var parts) && ReferenceEquals(parts.DragStrip, strip);

    // ── 窗口标题那一半（官方 TitleBar.cpp:483-540，元素 Title 会顺带改窗口标题）──

    /// <remarks>
    /// <para>
    /// 官方不是"只画那行字"：<c>UpdateTitle()</c> 会把非空的 <c>Title</c> 写进
    /// <c>AppWindow.Title</c>（不同才写），并且<b>第一次写之前先把当时的窗口标题抓下来当
    /// baseline</b>；标题从非空变空时走 <c>ResetTitle</c>——只有"现在的标题还是我写的那句"
    /// 才交还 baseline，免得把别的组件后来设的标题覆盖掉。这两条判据都在这里复刻，
    /// UWP 的落点是 <c>ApplicationView.GetForCurrentView().Title</c>（可写，已实测）。
    /// </para>
    /// <para>
    /// 【边界】baseline 是<b>进程级一份</b>，官方是<b>每只控件一份</b>
    /// （<c>m_defaultAppWindowTitle</c> 是控件实例字段）。多条顶栏同时挂载时官方按"最后写入者"
    /// 复位，我们的 <c>_lastWindowTitleFromBar</c> 也是全局一个槽——差别只在"两条顶栏写了
    /// 不同的标题"这种形状里才会显形，本库没有窗口级 <c>AppWindow</c> 可比。
    /// </para>
    /// </remarks>
    /// <summary>
    /// 取当前视图。<b>UWP 只有 <c>GetForCurrentView()</c></b>（<c>TryGetForCurrentView</c> 是
    /// WinUI 3 那套 `Microsoft.UI.Windowing.ApplicationView` 上的，写完第一版就是照着它敲的）；
    /// 没有视图时它抛，所以在这里包一层，让"没有窗口"退成"这一半什么都不做"。
    /// </summary>
    private static Windows.UI.ViewManagement.ApplicationView? CurrentView()
    {
        try
        {
            return Windows.UI.ViewManagement.ApplicationView.GetForCurrentView();
        }
        catch (Exception ex)
        {
            ReactorApplication.Trace("TitleBar: 取不到 ApplicationView — " + ex.Message);
            return null;
        }
    }

    private static void ApplyWindowTitle(string title, Parts parts)
    {
        var view = CurrentView();
        if (view is null)
        {
            return;
        }

        if (string.IsNullOrEmpty(title))
        {
            // 官方 HandleTitleChange 的非空 → 空那一支：交给 ResetTitle，不写空串。
            ResetWindowTitle(parts);
            return;
        }

        if (_defaultWindowTitle is null)
        {
            _defaultWindowTitle = view.Title ?? string.Empty;
        }

        if (!string.Equals(view.Title, title, StringComparison.Ordinal))
        {
            view.Title = title;
        }

        _lastWindowTitleFromBar = title;
        parts.AppliedWindowTitle = title;
    }

    private static void ResetWindowTitle(Parts parts)
    {
        var view = CurrentView();
        if (view is null || parts.AppliedWindowTitle is null)
        {
            return;
        }

        // 只在"当前标题正是我写的那一句"时交还，否则说明别人接过了窗口标题。
        if (string.Equals(view.Title, parts.AppliedWindowTitle, StringComparison.Ordinal) &&
            _defaultWindowTitle is { } baseline &&
            !string.Equals(parts.AppliedWindowTitle, baseline, StringComparison.Ordinal))
        {
            view.Title = baseline;
            _defaultWindowTitle = null;
            _lastWindowTitleFromBar = null;
        }

        parts.AppliedWindowTitle = null;
    }

    /// <summary>卸载侧的标题复位：这条顶栏写的标题还挂着就交还 baseline（同 <c>ResetTitle</c>）。</summary>
    private static void WithdrawWindowTitle(Grid control)
    {
        if (Registry.TryGetValue(control, out var parts))
        {
            ResetWindowTitle(parts);
        }
    }
}
