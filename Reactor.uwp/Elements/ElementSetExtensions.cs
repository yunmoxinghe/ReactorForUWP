using System;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Shapes;
using MuxControls = Microsoft.UI.Xaml.Controls;
using ToolkitControls = CommunityToolkit.WinUI.Controls;
using WuControls = Windows.UI.Xaml.Controls;

namespace Microsoft.UI.Reactor;

/// <summary>
/// <c>.Set(c =&gt; …)</c>：命令式逃生阀族（对齐官方 <c>ElementExtensions</c> 的 87 个 <c>Set</c> 目标，本文件给 77 条）。
/// </summary>
/// <remarks>
/// <para>
/// <b>官方的形状与意图</b>（<c>src/Reactor/Elements/ElementExtensions.cs:2325</c> 的段注释）：
/// 声明式属性覆盖不到的角落，用一发 <c>Action&lt;控件&gt;</c> 直接写真实控件，
/// "full IntelliSense and compile-time type checking for every property"；
/// 每个元素一条重载，重载的参数类型就是那只控件：
/// <code>public static ButtonElement Set(this ButtonElement el, Action&lt;WinUI.Button&gt; configure) =&gt;
///     el with { Setters = [.. el.Setters, configure] };</code>
/// 官方把 <c>Setters</c> 存在各元素记录上（<c>internal Action&lt;WinUI.Button&gt;[] Setters</c>）。
/// 我们的修饰符统一进 <see cref="ElementModifiers"/> 这一个包，所以 <c>Setters</c> 是包里一个
/// <see cref="ElementModifiers.Setters"/> 槽，控件类型在<b>本文件每个重载里就地擦除</b>
/// （<c>c =&gt; configure((Button)c)</c>）——调用点侧的类型检查与 IntelliSense 不受影响，
/// 因为参数类型仍是具体控件。
/// </para>
/// <para>
/// <b>覆盖判据（机械、可被测试钉死）</b>：凡是 <c>ElementHandlerRegistry</c> 注册过、
/// 且其 handler 挂<b>一只真实控件</b>的元素，这里就给一条 <c>Set</c>；控制件类型逐条取自
/// handler 的基类实参（<c>ElementHandler&lt;XElement, XControl&gt;</c>）原文——
/// 实参写的是限定名（<c>Core.IconElement</c> / <c>WuControls.IconElement</c>）也照原样取，
/// 反查时按最后一段对上号。抽象基类也算（<c>IconElement</c> 挂的就是平台图标基类，
/// 官方那条重载的参数类型同样是基类）。
/// 于是完整性不依赖谁的判断，缺一条就红：<c>SetContractTests</c> 拿注册表反查本文件。
/// </para>
/// <para>
/// <b>执行时机</b>：<c>Reconciler.ApplyModifiers</c> 末尾，挂载与更新两条路都到
/// （官方 "Setters are applied at both mount and update (idempotent property sets)"），
/// 且罩在该控件的静默窗内——详见 <see cref="ElementModifiers.Setters"/> 与
/// <c>Internal/SetterApplier.cs</c>。
/// </para>
/// <para>
/// <b>数字对得上吗（可自行核对）</b>：官方 87 个目标名 ∩ 本文件 77 条 = <b>64</b> 条同名，
/// 本文件另有 <b>13</b> 条官方没有的（<c>RatingElement</c>、<c>VariableSizedWrapGridElement</c>
/// 两个改名项，加上 <c>FontIconElement</c> / <c>BitmapIconElement</c> / <c>ImageIconElement</c>
/// 这类"官方只给基类一条、我们按具体控件各给一条"，以及 <c>EmptyElement</c> / <c>GroupElement</c>
/// / <c>NativeElement</c> / <c>NavigationHostElement</c> / <c>SettingsCardElement</c>
/// / <c>SettingsExpanderElement</c> / <c>TwoPaneViewElement</c> / <c>VirtualizingListElement</c>
/// 这些官方没有的元素）。64 + 23 = 87，77 − 13 = 64。
/// 官方的 87 是这样数出来的，复核时请用这条口径而不是 <c>grep -c "Set&lt;"</c>：
/// <c>grep -oE "\bSet(&lt;[A-Za-z]+&gt;)?\(this [A-Za-z0-9_.]+Element\b" src/Reactor/Elements/ElementExtensions.cs</c>
/// 再剥掉 <c>&lt;T&gt;</c> 与 <c>Core.</c> 限定后 <c>sort -u</c>——泛型接收者（<c>ItemsViewElement&lt;T&gt;</c>
/// 那一族共 6 条）和带命名空间限定的 <c>this Core.IconElement</c> 都不吃这两刀就会漏 8 条，
/// 这个坑实测踩过，判据的输入错了、判据越严越像安全，详见 <c>SetContractTests.OfficialSetTargets</c>。
/// 官方另有 3 条 <c>Set</c> 在 <c>src/Reactor.Advanced/Win2D/Win2DCanvasModifiers.cs</c>，
/// 属 Win2D 互通包，我们整个 <c>Reactor.Advanced</c> 都不搬，故不进这张名单。
/// </para>
/// <para>
/// <b>官方 87 条里我们给不了的 23 条，逐条写明理由</b>（不做"加了方法不生效"的半截占位）：
/// <list type="bullet">
/// <item><description><c>FlexElement</c>：官方参数类型是 <c>Layout.FlexPanel</c>，
/// 而 978 行 <c>FlexPanel.cs</c> 尚未在 UWP 落地（任务 #15）——那只控件还不存在，无物可给。
/// 本文件的 <c>Set</c> 重载以 handler 注册表为判据，<c>FlexPanel</c> 落地并注册后这条会由
/// <c>SetContractTests</c> 的"有 handler 却不给＝漏"当场报出来。</description></item>
/// <item><description><c>ScrollViewElement</c>：UWP 与 WinUI 2 都没有 <c>ScrollView</c> 控件。</description></item>
/// <item><description>这里原来还有一条 <c>TitleBarElement</c>（理由是"UWP 没有
/// <c>Microsoft.UI.Xaml.Controls.TitleBar</c> 那只控件"），<b>本批出列了</b>：控件类型确实没有，
/// 但顶栏不再是一句空壳——<c>TitleBarHandler</c> 照官方模板自搭出了那一行，
/// 挂载身份注册在案，于是"有 handler 却不给 Set"就变成漏而不是选择
/// （<c>SetContractTests</c> 那条反向判据当场把它报红，本轮据此补的）。给出去的那条
/// 参数类型是 <c>Action&lt;Grid&gt;</c>，见下面"给了但控制件不同"那一段。</description></item>
/// <item><description><c>ContentDialogElement</c> / <c>FlyoutElement</c> / <c>MenuFlyoutElement</c> /
/// <c>CommandBarFlyoutElement</c>：这四类在我们这里走 <c>Internal/FlyoutContent.cs</c> 的
/// <b>浮出</b>路径，不是 reconcile 常驻挂载的控件，<c>ApplyModifiers</c> 根本到不了它们；
/// 给一条 <c>Set</c> 等于承诺一个不会被执行的时机。</description></item>
/// <item><description>元素记录本身还没有的 8 条：<c>AnimatedIconElement</c>、
/// <c>AnimatedVisualPlayerElement</c>、<c>AnnotatedScrollBarElement</c>、<c>ItemContainerElement</c>、
/// <c>MapControlElement</c>、<c>MediaPlayerElementElement</c>、<c>PathElement</c>、
/// <c>SelectorBarElement</c>——先补记录（那属 <c>docs/parity/api-gap.md</c> 的名字级队列），
/// 再谈 <c>Set</c>。</description></item>
/// <item><description>这一批原本是 8 条"记录本身还没有"，是<b>补齐官方名单时才现读到的</b>，
/// 签名逐条取自官方原文（<c>ElementExtensions.cs:2581/2597/2605/2608/2611/2653/2659/2422</c>）：
/// 其中 <c>Core.IconElement</c>（<c>:2581</c>）<b>已经给了</b>——补上 <c>Core.IconElement</c>
/// 记录与 handler 之后，这条接收者带命名空间限定、参数类型是抽象基类
/// <c>Action&lt;WinUI.IconElement&gt;</c> 的重载可以照官方口径发；上面那三条
/// （<c>FontIconElement</c> / <c>BitmapIconElement</c> / <c>ImageIconElement</c>）是我们老模型
/// "图标即元素、按具体控件各给一条"，两者并存。<b>余下 7 条仍然给不了</b>：
/// <c>ItemsViewElement&lt;T&gt;</c> /
/// <c>TemplatedListViewElement&lt;T&gt;</c> / <c>TemplatedGridViewElement&lt;T&gt;</c> /
/// <c>TemplatedFlipViewElement&lt;T&gt;</c> / <c>LazyHStackElement&lt;T&gt;</c> /
/// <c>LazyVStackElement&lt;T&gt;</c> 这 6 条的接收者是<b>泛型</b>元素（参数类型分别是
/// <c>ItemsView</c> / <c>ListView</c> / <c>GridView</c> / <c>FlipView</c> /
/// <c>ScrollViewer</c> ×2），我们没有泛型列表元素这一族，六个记录名在本包里一个都不存在；
/// <c>WebView2Element</c> 的官方参数类型是 <c>WinUI.WebView2</c>，UWP 侧确有对应控件
/// （走 <c>Microsoft.Web.WebView2.Core.winmd</c>），但我们既无记录也无 handler，
/// 属 <c>docs/parity/api-gap.md</c> 的名字级队列。</description></item>
/// <item><description>名字不同、概念已覆盖的 2 条：官方 <c>RatingControlElement</c> →
/// 我们 <c>RatingElement</c>；官方 <c>WrapGridElement</c> → 我们
/// <c>VariableSizedWrapGridElement</c>。<b>这两条的 <c>Set</c> 在新名字上是给了的</b>，
/// 列在这里只因为官方名单按旧名字数。</description></item>
/// </list>
/// </para>
/// <para>
/// <b>另有两条给了、但控制件与官方不同的，必须单独说</b>（这两条是"接得住的接、接不住的那一半
/// 让它编译不过"这条口径的下半句：声明出去的是<b>我们真实挂上的那只控件</b>，
/// 不是照抄官方签名造一个空转类型）：
/// <list type="bullet">
/// <item><description><c>TabViewElement</c>：官方参数类型是 <c>TabView</c>，而 UWP 没有原生
/// <c>TabView</c>，我们的 <c>TabViewHandler</c> 挂的是自组 <c>Grid</c>，所以这里的 <c>Set</c>
/// 给的是 <c>Grid</c>。</description></item>
/// <item><description><c>TitleBarElement</c>：官方参数类型是 <c>Microsoft.UI.Xaml.Controls.TitleBar</c>
/// （WinUI 3 独有，UWP 侧连类型都解析不到），我们的 <c>TitleBarHandler</c> 挂的是照官方模板
/// 自搭的那行 <c>Grid</c>，所以这里同样给 <c>Grid</c>。</description></item>
/// </list>
/// 两条都是<b>真实的平台偏离</b>：官方调用点里动到那只控件独有成员的，迁过来会编译不过，
/// 不是静默失真。逐条判据另见 <c>docs/parity/api-gap.md</c> §24。
/// </para>
/// </remarks>
public static class ElementSetExtensions
{
    /// <summary>
    /// 追加一发回调到 <see cref="ElementModifiers.Setters"/>（官方 <c>[.. el.Setters, configure]</c> 的同语义）。
    /// </summary>
    private static T AppendSetter<T>(T el, Action<object> setter) where T : Element
    {
        var mods = el.Modifiers ?? new ElementModifiers();
        var prev = mods.Setters ?? Array.Empty<Action<object>>();
        var next = new Action<object>[prev.Length + 1];
        Array.Copy(prev, next, prev.Length);
        next[prev.Length] = setter;

        return (T)el with { Modifiers = mods with { Setters = next } };
    }

    // ── 文本与基础呈现 ────────────────────────────────────────────────

    public static TextBlockElement Set(this TextBlockElement el, Action<TextBlock> configure) =>
        AppendSetter(el, c => configure((TextBlock)c));

    public static RichTextBlockElement Set(this RichTextBlockElement el, Action<RichTextBlock> configure) =>
        AppendSetter(el, c => configure((RichTextBlock)c));

    public static ImageElement Set(this ImageElement el, Action<Image> configure) =>
        AppendSetter(el, c => configure((Image)c));

    public static FontIconElement Set(this FontIconElement el, Action<FontIcon> configure) =>
        AppendSetter(el, c => configure((FontIcon)c));

    public static BitmapIconElement Set(this BitmapIconElement el, Action<BitmapIcon> configure) =>
        AppendSetter(el, c => configure((BitmapIcon)c));

    public static ImageIconElement Set(this ImageIconElement el, Action<MuxControls.ImageIcon> configure) =>
        AppendSetter(el, c => configure((MuxControls.ImageIcon)c));

    // 独立图标元素（官方 ElementExtensions.cs:2581 的同一条）。
    // 官方的接收者写成 <c>this Core.IconElement</c>——不是笔误：这个记录在官方
    // Microsoft.UI.Reactor 命名空间下与平台 WinUI.IconElement 同名，只能带限定。
    // 我们同一件事（本文件同时 using Windows.UI.Xaml.Controls 与 …Reactor.Core），
    // 裸写 IconElement 会 CS0104，所以照官方口径写 Core.IconElement。
    // 参数类型是抽象基类：我们的 IconElementHandler 挂的就是平台 IconElement 基类
    // （由 IconResolver 按 IconData 具体族物化成 FontIcon/BitmapIcon/SymbolIcon/PathIcon/ImageIcon），
    // 所以这里发的是官方那条基类版；上面 FontIcon/BitmapIcon/ImageIcon 三条是
    // 我们自己那套"图标即元素"的老模型，两者并存、各管各的元素记录。
    public static Core.IconElement Set(this Core.IconElement el, Action<WuControls.IconElement> configure) =>
        AppendSetter(el, c => configure((WuControls.IconElement)c));

    public static BorderElement Set(this BorderElement el, Action<Border> configure) =>
        AppendSetter(el, c => configure((Border)c));

    public static ViewboxElement Set(this ViewboxElement el, Action<Viewbox> configure) =>
        AppendSetter(el, c => configure((Viewbox)c));

    // ── 形状 ─────────────────────────────────────────────────────────

    public static EllipseElement Set(this EllipseElement el, Action<Ellipse> configure) =>
        AppendSetter(el, c => configure((Ellipse)c));

    public static RectangleElement Set(this RectangleElement el, Action<Rectangle> configure) =>
        AppendSetter(el, c => configure((Rectangle)c));

    public static LineElement Set(this LineElement el, Action<Line> configure) =>
        AppendSetter(el, c => configure((Line)c));

    // ── 按钮与开关 ───────────────────────────────────────────────────

    public static ButtonElement Set(this ButtonElement el, Action<Button> configure) =>
        AppendSetter(el, c => configure((Button)c));

    public static HyperlinkButtonElement Set(this HyperlinkButtonElement el, Action<HyperlinkButton> configure) =>
        AppendSetter(el, c => configure((HyperlinkButton)c));

    public static RepeatButtonElement Set(this RepeatButtonElement el, Action<RepeatButton> configure) =>
        AppendSetter(el, c => configure((RepeatButton)c));

    public static ToggleButtonElement Set(this ToggleButtonElement el, Action<ToggleButton> configure) =>
        AppendSetter(el, c => configure((ToggleButton)c));

    public static DropDownButtonElement Set(this DropDownButtonElement el, Action<MuxControls.DropDownButton> configure) =>
        AppendSetter(el, c => configure((MuxControls.DropDownButton)c));

    public static SplitButtonElement Set(this SplitButtonElement el, Action<MuxControls.SplitButton> configure) =>
        AppendSetter(el, c => configure((MuxControls.SplitButton)c));

    public static ToggleSplitButtonElement Set(this ToggleSplitButtonElement el, Action<MuxControls.ToggleSplitButton> configure) =>
        AppendSetter(el, c => configure((MuxControls.ToggleSplitButton)c));

    public static CheckBoxElement Set(this CheckBoxElement el, Action<CheckBox> configure) =>
        AppendSetter(el, c => configure((CheckBox)c));

    public static RadioButtonElement Set(this RadioButtonElement el, Action<RadioButton> configure) =>
        AppendSetter(el, c => configure((RadioButton)c));

    public static RadioButtonsElement Set(this RadioButtonsElement el, Action<MuxControls.RadioButtons> configure) =>
        AppendSetter(el, c => configure((MuxControls.RadioButtons)c));

    public static ToggleSwitchElement Set(this ToggleSwitchElement el, Action<ToggleSwitch> configure) =>
        AppendSetter(el, c => configure((ToggleSwitch)c));

    public static SliderElement Set(this SliderElement el, Action<Slider> configure) =>
        AppendSetter(el, c => configure((Slider)c));

    public static RatingElement Set(this RatingElement el, Action<MuxControls.RatingControl> configure) =>
        AppendSetter(el, c => configure((MuxControls.RatingControl)c));

    // ── 文本输入 ─────────────────────────────────────────────────────

    public static TextBoxElement Set(this TextBoxElement el, Action<TextBox> configure) =>
        AppendSetter(el, c => configure((TextBox)c));

    public static PasswordBoxElement Set(this PasswordBoxElement el, Action<PasswordBox> configure) =>
        AppendSetter(el, c => configure((PasswordBox)c));

    public static RichEditBoxElement Set(this RichEditBoxElement el, Action<RichEditBox> configure) =>
        AppendSetter(el, c => configure((RichEditBox)c));

    public static AutoSuggestBoxElement Set(this AutoSuggestBoxElement el, Action<AutoSuggestBox> configure) =>
        AppendSetter(el, c => configure((AutoSuggestBox)c));

    public static NumberBoxElement Set(this NumberBoxElement el, Action<MuxControls.NumberBox> configure) =>
        AppendSetter(el, c => configure((MuxControls.NumberBox)c));

    public static ColorPickerElement Set(this ColorPickerElement el, Action<MuxControls.ColorPicker> configure) =>
        AppendSetter(el, c => configure((MuxControls.ColorPicker)c));

    // ── 日期与时间 ───────────────────────────────────────────────────

    public static DatePickerElement Set(this DatePickerElement el, Action<DatePicker> configure) =>
        AppendSetter(el, c => configure((DatePicker)c));

    public static TimePickerElement Set(this TimePickerElement el, Action<TimePicker> configure) =>
        AppendSetter(el, c => configure((TimePicker)c));

    public static CalendarDatePickerElement Set(this CalendarDatePickerElement el, Action<CalendarDatePicker> configure) =>
        AppendSetter(el, c => configure((CalendarDatePicker)c));

    public static CalendarViewElement Set(this CalendarViewElement el, Action<CalendarView> configure) =>
        AppendSetter(el, c => configure((CalendarView)c));

    // ── 选择器与列表 ─────────────────────────────────────────────────

    public static ComboBoxElement Set(this ComboBoxElement el, Action<ComboBox> configure) =>
        AppendSetter(el, c => configure((ComboBox)c));

    public static ListBoxElement Set(this ListBoxElement el, Action<ListBox> configure) =>
        AppendSetter(el, c => configure((ListBox)c));

    public static ListViewElement Set(this ListViewElement el, Action<ListView> configure) =>
        AppendSetter(el, c => configure((ListView)c));

    public static GridViewElement Set(this GridViewElement el, Action<GridView> configure) =>
        AppendSetter(el, c => configure((GridView)c));

    public static FlipViewElement Set(this FlipViewElement el, Action<FlipView> configure) =>
        AppendSetter(el, c => configure((FlipView)c));

    public static SemanticZoomElement Set(this SemanticZoomElement el, Action<WuControls.SemanticZoom> configure) =>
        AppendSetter(el, c => configure((WuControls.SemanticZoom)c));

    public static VirtualizingListElement Set(this VirtualizingListElement el, Action<ScrollViewer> configure) =>
        AppendSetter(el, c => configure((ScrollViewer)c));

    public static TreeViewElement Set(this TreeViewElement el, Action<MuxControls.TreeView> configure) =>
        AppendSetter(el, c => configure((MuxControls.TreeView)c));

    // ── 面板与布局 ───────────────────────────────────────────────────

    public static StackElement Set(this StackElement el, Action<StackPanel> configure) =>
        AppendSetter(el, c => configure((StackPanel)c));

    public static GridElement Set(this GridElement el, Action<Grid> configure) =>
        AppendSetter(el, c => configure((Grid)c));

    public static CanvasElement Set(this CanvasElement el, Action<Canvas> configure) =>
        AppendSetter(el, c => configure((Canvas)c));

    public static RelativePanelElement Set(this RelativePanelElement el, Action<RelativePanel> configure) =>
        AppendSetter(el, c => configure((RelativePanel)c));

    public static VariableSizedWrapGridElement Set(this VariableSizedWrapGridElement el, Action<VariableSizedWrapGrid> configure) =>
        AppendSetter(el, c => configure((VariableSizedWrapGrid)c));

    public static ParallaxViewElement Set(this ParallaxViewElement el, Action<MuxControls.ParallaxView> configure) =>
        AppendSetter(el, c => configure((MuxControls.ParallaxView)c));

    public static SwipeControlElement Set(this SwipeControlElement el, Action<MuxControls.SwipeControl> configure) =>
        AppendSetter(el, c => configure((MuxControls.SwipeControl)c));

    public static SplitViewElement Set(this SplitViewElement el, Action<WuControls.SplitView> configure) =>
        AppendSetter(el, c => configure((WuControls.SplitView)c));

    public static TwoPaneViewElement Set(this TwoPaneViewElement el, Action<MuxControls.TwoPaneView> configure) =>
        AppendSetter(el, c => configure((MuxControls.TwoPaneView)c));

    public static EmptyElement Set(this EmptyElement el, Action<Grid> configure) =>
        AppendSetter(el, c => configure((Grid)c));

    public static GroupElement Set(this GroupElement el, Action<Grid> configure) =>
        AppendSetter(el, c => configure((Grid)c));

    public static NativeElement Set(this NativeElement el, Action<Border> configure) =>
        AppendSetter(el, c => configure((Border)c));

    public static NavigationHostElement Set(this NavigationHostElement el, Action<Grid> configure) =>
        AppendSetter(el, c => configure((Grid)c));

    // ── 导航与外壳 ───────────────────────────────────────────────────

    public static NavigationViewElement Set(this NavigationViewElement el, Action<MuxControls.NavigationView> configure) =>
        AppendSetter(el, c => configure((MuxControls.NavigationView)c));

    public static MenuBarElement Set(this MenuBarElement el, Action<MuxControls.MenuBar> configure) =>
        AppendSetter(el, c => configure((MuxControls.MenuBar)c));

    public static CommandBarElement Set(this CommandBarElement el, Action<WuControls.CommandBar> configure) =>
        AppendSetter(el, c => configure((WuControls.CommandBar)c));

    // UWP 没有原生 TabView：我们的 TabViewHandler 挂的是自组 Grid（官方那边参数类型是 TabView）。
    // 这条是真实的平台偏离，迁移中动到 TabView 独有成员会编译不过——不是静默失真。
    public static TabViewElement Set(this TabViewElement el, Action<WuControls.Grid> configure) =>
        AppendSetter(el, c => configure((WuControls.Grid)c));

    // 顶栏同形：UWP 没有 Microsoft.UI.Xaml.Controls.TitleBar 那只控件（连类型都解析不到），
    // TitleBarHandler 挂的是照官方模板自搭的那行 Grid。所以这条给 Action<Grid>——
    // 官方调用点里动到 TitleBar 独有成员（Icon / LeftHeader / IsPaneToggleButtonVisible 之类）
    // 的会编译不过，同样是"响的偏离"而不是静默失真。判据与近似逐条见 TitleBarElement 的头注释。
    public static TitleBarElement Set(this TitleBarElement el, Action<Grid> configure) =>
        AppendSetter(el, c => configure((Grid)c));

    public static BreadcrumbBarElement Set(this BreadcrumbBarElement el, Action<MuxControls.BreadcrumbBar> configure) =>
        AppendSetter(el, c => configure((MuxControls.BreadcrumbBar)c));

    public static PivotElement Set(this PivotElement el, Action<WuControls.Pivot> configure) =>
        AppendSetter(el, c => configure((WuControls.Pivot)c));

    public static FrameElement Set(this FrameElement el, Action<Frame> configure) =>
        AppendSetter(el, c => configure((Frame)c));

    // ── 容器、浮出与状态 ─────────────────────────────────────────────

    public static ExpanderElement Set(this ExpanderElement el, Action<MuxControls.Expander> configure) =>
        AppendSetter(el, c => configure((MuxControls.Expander)c));

    public static PopupElement Set(this PopupElement el, Action<Popup> configure) =>
        AppendSetter(el, c => configure((Popup)c));

    public static ScrollViewerElement Set(this ScrollViewerElement el, Action<ScrollViewer> configure) =>
        AppendSetter(el, c => configure((ScrollViewer)c));

    public static TeachingTipElement Set(this TeachingTipElement el, Action<MuxControls.TeachingTip> configure) =>
        AppendSetter(el, c => configure((MuxControls.TeachingTip)c));

    public static InfoBarElement Set(this InfoBarElement el, Action<MuxControls.InfoBar> configure) =>
        AppendSetter(el, c => configure((MuxControls.InfoBar)c));

    public static InfoBadgeElement Set(this InfoBadgeElement el, Action<MuxControls.InfoBadge> configure) =>
        AppendSetter(el, c => configure((MuxControls.InfoBadge)c));

    public static ProgressElement Set(this ProgressElement el, Action<MuxControls.ProgressBar> configure) =>
        AppendSetter(el, c => configure((MuxControls.ProgressBar)c));

    public static ProgressRingElement Set(this ProgressRingElement el, Action<MuxControls.ProgressRing> configure) =>
        AppendSetter(el, c => configure((MuxControls.ProgressRing)c));

    public static RefreshContainerElement Set(this RefreshContainerElement el, Action<MuxControls.RefreshContainer> configure) =>
        AppendSetter(el, c => configure((MuxControls.RefreshContainer)c));

    public static PipsPagerElement Set(this PipsPagerElement el, Action<MuxControls.PipsPager> configure) =>
        AppendSetter(el, c => configure((MuxControls.PipsPager)c));

    public static PersonPictureElement Set(this PersonPictureElement el, Action<MuxControls.PersonPicture> configure) =>
        AppendSetter(el, c => configure((MuxControls.PersonPicture)c));

    // ── 设置族（Toolkit）─────────────────────────────────────────────

    public static SettingsCardElement Set(this SettingsCardElement el, Action<ToolkitControls.SettingsCard> configure) =>
        AppendSetter(el, c => configure((ToolkitControls.SettingsCard)c));

    public static SettingsExpanderElement Set(this SettingsExpanderElement el, Action<ToolkitControls.SettingsExpander> configure) =>
        AppendSetter(el, c => configure((ToolkitControls.SettingsExpander)c));
}
