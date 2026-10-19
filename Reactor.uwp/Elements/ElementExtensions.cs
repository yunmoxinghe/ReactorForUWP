using System;
using Microsoft.UI.Reactor.Core;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace Microsoft.UI.Reactor;

/// <summary>
/// 链式修饰符：把值记录到 <see cref="ElementModifiers"/>，
/// 由 Reconciler 在 mount/update 时统一应用。
/// </summary>
/// <remarks>
/// 对齐官方 Microsoft.UI.Reactor.ElementExtensions：
/// <list type="bullet">
/// <item>类名 ElementExtensions（原名 ModifierExtensions），且为 partial 便于拆分。</item>
/// <item>返回泛型 <c>T</c> 而不是 <see cref="Element"/>，链式之后仍保留具体元素类型，
/// 可以继续调用该元素类型专属的扩展方法。</item>
/// </list>
/// </remarks>
public static partial class ElementExtensions
{
    private static T Modify<T>(T el, ElementModifiers mods) where T : Element =>
        (T)(el with { Modifiers = el.Modifiers is null ? mods : el.Modifiers.Merge(mods) });

    private static T Set<T>(T el, Func<ElementModifiers, ElementModifiers> change) where T : Element =>
        (T)(el with { Modifiers = change(el.Modifiers ?? new ElementModifiers()) });

    // ── Margin / Padding ──────────────────────────────────────

    public static T Margin<T>(this T el, double uniform) where T : Element =>
        Set(el, m => m with { Margin = new Thickness(uniform) });

    public static T Margin<T>(this T el, double horizontal, double vertical) where T : Element =>
        Set(el, m => m with { Margin = new Thickness(horizontal, vertical, horizontal, vertical) });

    // 四参数重载全部带默认值：单参/双参调用时更精确的重载优先（官方同规则）。
    public static T Margin<T>(
        this T el, double left = 0, double top = 0, double right = 0, double bottom = 0)
        where T : Element =>
        Set(el, m => m with { Margin = new Thickness(left, top, right, bottom) });

    public static T Margin<T>(this T el, Thickness thickness) where T : Element =>
        Set(el, m => m with { Margin = thickness });

    public static T Padding<T>(this T el, double uniform) where T : Element =>
        Set(el, m => m with { Padding = new Thickness(uniform) });

    public static T Padding<T>(this T el, double horizontal, double vertical) where T : Element =>
        Set(el, m => m with { Padding = new Thickness(horizontal, vertical, horizontal, vertical) });

    public static T Padding<T>(
        this T el, double left = 0, double top = 0, double right = 0, double bottom = 0)
        where T : Element =>
        Set(el, m => m with { Padding = new Thickness(left, top, right, bottom) });

    public static T Padding<T>(this T el, Thickness thickness) where T : Element =>
        Set(el, m => m with { Padding = thickness });

    // ── 尺寸 ──────────────────────────────────────────────────

    public static T Width<T>(this T el, double width) where T : Element =>
        Set(el, m => m with { Width = width });

    public static T Height<T>(this T el, double height) where T : Element =>
        Set(el, m => m with { Height = height });

    public static T Size<T>(this T el, double width, double height) where T : Element =>
        Set(el, m => m with { Width = width, Height = height });

    public static T MinWidth<T>(this T el, double width) where T : Element =>
        Set(el, m => m with { MinWidth = width });

    public static T MinHeight<T>(this T el, double height) where T : Element =>
        Set(el, m => m with { MinHeight = height });

    public static T MaxWidth<T>(this T el, double width) where T : Element =>
        Set(el, m => m with { MaxWidth = width });

    public static T MaxHeight<T>(this T el, double height) where T : Element =>
        Set(el, m => m with { MaxHeight = height });

    // ── 对齐 ──────────────────────────────────────────────────

    public static T HAlign<T>(this T el, HorizontalAlignment alignment) where T : Element =>
        Set(el, m => m with { HorizontalAlignment = alignment });

    public static T VAlign<T>(this T el, VerticalAlignment alignment) where T : Element =>
        Set(el, m => m with { VerticalAlignment = alignment });

    // 下面这几处的枚举成员必须写全名：文件末尾那组"官方同名别名"里
    // 有 <c>HorizontalAlignment&lt;T&gt;</c> / <c>VerticalAlignment&lt;T&gt;</c> 两个方法，
    // 方法名与枚举类型同名，在这个类的声明空间里会把类型名遮掉（CS0119）。
    // Align / Center 都写成对 HAlign、VAlign 的<b>串接</b>而不是自己再写一遍那两个槽：
    // 一个槽两个写入点，改一条漏一条，"两条名字行为分叉"正是 FluentAliasTests 数写入点
    // 要抓的事（它扫的是整个 Elements/ 目录，不是只看别名那一条声明）。
    public static T Align<T>(
        this T el,
        HorizontalAlignment horizontal = Windows.UI.Xaml.HorizontalAlignment.Stretch,
        VerticalAlignment vertical = Windows.UI.Xaml.VerticalAlignment.Stretch) where T : Element =>
        VAlign(HAlign(el, horizontal), vertical);

    public static T Center<T>(this T el) where T : Element =>
        VAlign(
            HAlign(el, Windows.UI.Xaml.HorizontalAlignment.Center),
            Windows.UI.Xaml.VerticalAlignment.Center);

    public static T HAlignContent<T>(this T el, HorizontalAlignment alignment) where T : Element =>
        Set(el, m => m with { HorizontalContentAlignment = alignment });

    public static T VAlignContent<T>(this T el, VerticalAlignment alignment) where T : Element =>
        Set(el, m => m with { VerticalContentAlignment = alignment });

    // ── 外观 ──────────────────────────────────────────────────

    public static T Opacity<T>(this T el, double opacity) where T : Element =>
        Set(el, m => m with { Opacity = opacity });

    public static T IsVisible<T>(this T el, bool isVisible = true) where T : Element =>
        Set(el, m => m with { IsVisible = isVisible });

    public static T Background<T>(this T el, Brush brush) where T : Element =>
        Set(el, m => m with { Background = brush });

    public static T Background<T>(this T el, Color color) where T : Element =>
        Set(el, m => m with { BackgroundColor = color });

    /// <summary>
    /// 官方写法的主题令牌背景：<c>Button("Go").Background(Theme.Accent)</c>。
    /// </summary>
    /// <remarks>
    /// <see cref="ThemeRef"/> 是从官方 <c>Theme.cs</c> 字节移植的记录（令牌表与官方
    /// 逐一同名），这里按本框架机制桥接：取 <see cref="ThemeResource.Brush(string)"/>
    /// 的<b>活引用</b>画笔——同一个 key 复用同一个 <c>SolidColorBrush</c>、切主题只改
    /// <c>Color</c>，所以不依赖重渲染就跟随主题（官方是每次渲染重新解一次）。
    /// 资源键不存在时 <see cref="ThemeResource.Brush"/> 退化为透明，不抛。
    /// </remarks>
    public static T Background<T>(this T el, ThemeRef themeRef) where T : Element =>
        Set(el, m => m with { Background = ThemeResource.Brush(themeRef.ResourceKey) });

    public static T BorderBrush<T>(this T el, Brush brush) where T : Element =>
        Set(el, m => m with { BorderBrush = brush });

    /// <summary>
    /// 官方写法的主题令牌边框画笔：<c>VStack(...).BorderBrush(Theme.CardStroke)</c>。
    /// 桥接机制同 <see cref="Background{T}(T, ThemeRef)"/>：取活引用画笔，切主题即跟随。
    /// </summary>
    public static T BorderBrush<T>(this T el, ThemeRef themeRef) where T : Element =>
        Set(el, m => m with { BorderBrush = ThemeResource.Brush(themeRef.ResourceKey) });

    public static T BorderThickness<T>(this T el, double uniform) where T : Element =>
        Set(el, m => m with { BorderThickness = new Thickness(uniform) });

    public static T BorderThickness<T>(this T el, Thickness thickness) where T : Element =>
        Set(el, m => m with { BorderThickness = thickness });

    public static T WithBorder<T>(this T el, Brush brush, double thickness = 1) where T : Element =>
        Set(el, m => m with { BorderBrush = brush, BorderThickness = new Thickness(thickness) });

    /// <summary>
    /// 官方写法的主题令牌边框：<c>Card(child).WithBorder(Theme.CardStroke)</c>。
    /// 桥接机制同 <see cref="Background{T}(T, ThemeRef)"/>：活引用画笔，切主题即跟随。
    /// </summary>
    public static T WithBorder<T>(this T el, ThemeRef themeRef, double thickness = 1) where T : Element =>
        Set(el, m => m with { BorderBrush = ThemeResource.Brush(themeRef.ResourceKey), BorderThickness = new Thickness(thickness) });

    // ── Lightweight Styling (per-control resource overrides) ────────
    //
    // 对齐官方 src/Reactor/Elements/ElementExtensions.cs:1428（同一段落、同一个位置：
    // WithBorder 之后、Flex 语法糖之前）。官方这一段只有 4 行方法体，本体在
    // Elements/ResourceBuilder.cs（记录 + 五条 Set）与 Internal/ResourceOverridesApplier.cs
    // （注入 fe.Resources）。三处缺一处就是"只贴个名字"，这里三处都在。

    /// <summary>
    /// Configures per-control resource overrides via WinUI's lightweight styling
    /// mechanism. Overrides are injected into <see cref="FrameworkElement.Resources"/>
    /// so the control's <see cref="Windows.UI.Xaml.VisualStateManager"/> picks them
    /// up automatically — hover, pressed, and disabled states all respect the overrides
    /// without requiring a custom template.
    /// <para>
    /// <b>Brand-colored button:</b>
    /// <code>
    /// Button("Submit").Resources(r => r
    ///     .Set("ButtonBackground", "#0078D4")
    ///     .Set("ButtonBackgroundPointerOver", "#106EBE")
    ///     .Set("ButtonBackgroundPressed", "#005A9E"))
    /// </code>
    /// </para>
    /// <para>
    /// <b>Scoped cascading:</b> resources set on a parent panel cascade to child
    /// controls, matching WinUI's resource lookup behavior.
    /// </para>
    /// </summary>
    /// <remarks>
    /// 这一条写的不是 <see cref="ElementModifiers"/>，而是记录级槽
    /// <see cref="Element.ResourceOverrides"/>——官方同形（<c>el with { ResourceOverrides = builder.Build() }</c>），
    /// 理由记在那个槽的注释里。
    /// <para>
    /// <b>语义差一条（诚实记账）。</b>官方文档那句"子控件继承父面板上的资源覆盖"在两边都
    /// 只是 XAML 资源查找的自然结果：<c>fe.Resources</c> 只写在这只控件自己身上，
    /// 父面板那条要生效得靠子控件在同一个键上找不到更近的值。真正的运行期手感
    /// （UWP 默认样式是否消费 <c>ButtonBackground</c> 这批键名、ThemeRef 那一族切主题是否跟着变）
    /// 本仓库无法在无头面断言，只能真机看；已记入 docs/official-parity.md 的 §C5。
    /// </para>
    /// </remarks>
    public static T Resources<T>(this T el, Action<Microsoft.UI.Reactor.Elements.ResourceBuilder> configure)
        where T : Element
    {
        var builder = new Microsoft.UI.Reactor.Elements.ResourceBuilder();
        configure(builder);
        return (T)(el with { ResourceOverrides = builder.Build() });
    }

    // ── CornerRadius（对齐官方 ElementExtensions.cs:1346-1357）────
    //
    // 三个重载：单值、四角、CornerRadius 结构。行为层偏离：UWP/WinUI 2 的
    // Panel 没有 CornerRadius 属性，所以栈/Grid 上是静默 no-op；Control/Border 生效。

    public static T CornerRadius<T>(this T el, double radius) where T : Element =>
        Set(el, m => m with { CornerRadius = new Windows.UI.Xaml.CornerRadius(radius) });

    public static T CornerRadius<T>(this T el, double topLeft, double topRight, double bottomRight, double bottomLeft)
        where T : Element =>
        Set(el, m => m with { CornerRadius = new Windows.UI.Xaml.CornerRadius(topLeft, topRight, bottomRight, bottomLeft) });

    public static T CornerRadius<T>(this T el, Windows.UI.Xaml.CornerRadius radius) where T : Element =>
        Set(el, m => m with { CornerRadius = radius });

    // ── 字体 ──────────────────────────────────────────────────

    public static T FontSize<T>(this T el, double size) where T : Element =>
        Set(el, m => m with { FontSize = size });

    public static T Foreground<T>(this T el, Brush brush) where T : Element =>
        Set(el, m => m with { Foreground = brush });

    public static T Foreground<T>(this T el, Color color) where T : Element =>
        Set(el, m => m with { ForegroundColor = color });

    /// <summary>
    /// 官方写法的主题令牌前景：<c>TextBlock("hi").Foreground(Theme.PrimaryText)</c>。
    /// 桥接机制同 <see cref="Background{T}(T, ThemeRef)"/>：活引用画笔，切主题即跟随。
    /// </summary>
    public static T Foreground<T>(this T el, ThemeRef themeRef) where T : Element =>
        Set(el, m => m with { Foreground = ThemeResource.Brush(themeRef.ResourceKey) });

    public static T IsEnabled<T>(this T el, bool enabled = true) where T : Element =>
        Set(el, m => m with { IsEnabled = enabled });

    public static T Disabled<T>(this T el, bool disabled = true) where T : Element =>
        Set(el, m => m with { IsEnabled = !disabled });

    // ── Key / 无障碍 / 提示 ───────────────────────────────────

    public static T WithKey<T>(this T el, string key) where T : Element =>
        (T)(el with { Key = key });

    public static T AutomationName<T>(this T el, string name) where T : Element =>
        Set(el, m => m with { AutomationName = name });

    public static T AutomationId<T>(this T el, string id) where T : Element =>
        Set(el, m => m with { AutomationId = id });

    /// <summary>
    /// 纯文本提示气泡（官方 <c>ToolTipService.ToolTip="…"</c>）。
    /// </summary>
    public static T ToolTip<T>(this T el, string tip) where T : Element =>
        Set(el, m => m with { ToolTip = tip });

    /// <summary>
    /// 内容型提示气泡（官方 <c>&lt;ToolTipService.ToolTip&gt;…&lt;/ToolTipService.ToolTip&gt;</c>）。
    /// </summary>
    /// <param name="content">
    /// 任意元素。给 <see cref="Tip(string, Element, PlacementMode, double?, double?, Action?, Action?)"/>
    /// 造出来的气泡可以顺带定方位与回执；直接给一段内容（比如
    /// <c>HStack(Image(...), TextBlock("…"))</c>）也认——那一条就是官方画廊里
    /// "图文混排的提示"那一段的写法。
    /// </param>
    public static T ToolTip<T>(this T el, Element content) where T : Element =>
        Set(el, m => m with { ToolTipContent = content });

    // ── B类补遗：UWP 有对应 API，加字段 + fluent（20 个）───────

    /// <summary>字体族（<c>Control.FontFamily</c>）。</summary>
    public static T FontFamily<T>(this T el, Windows.UI.Xaml.Media.FontFamily family) where T : Element =>
        Set(el, m => m with { FontFamily = family });

    /// <summary>命中测试可见性（<c>UIElement.IsHitTestVisible</c>）。</summary>
    public static T IsHitTestVisible<T>(this T el, bool isHitTestVisible = true) where T : Element =>
        Set(el, m => m with { IsHitTestVisible = isHitTestVisible });

    /// <summary>提示气泡方位（<c>ToolTipService.Placement</c>）。</summary>
    public static T ToolTipPlacement<T>(this T el, Windows.UI.Xaml.Controls.Primitives.PlacementMode placement) where T : Element =>
        Set(el, m => m with { ToolTipPlacement = placement });

    /// <summary>提示气泡的定位目标引用。</summary>
    public static T ToolTipPlacementTarget<T>(this T el, Microsoft.UI.Reactor.Input.ElementRef target) where T : Element =>
        Set(el, m => m with { ToolTipPlacementTargetRef = target });

    // Event handlers
    public static T OnSizeChanged<T>(this T el, Action<object, Windows.UI.Xaml.SizeChangedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnSizeChanged = handler });

    public static T OnPointerPressed<T>(this T el, Action<object, Windows.UI.Xaml.Input.PointerRoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnPointerPressed = handler });

    public static T OnPointerMoved<T>(this T el, Action<object, Windows.UI.Xaml.Input.PointerRoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnPointerMoved = handler });

    public static T OnPointerReleased<T>(this T el, Action<object, Windows.UI.Xaml.Input.PointerRoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnPointerReleased = handler });

    public static T OnPointerEntered<T>(this T el, Action<object, Windows.UI.Xaml.Input.PointerRoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnPointerEntered = handler });

    public static T OnPointerExited<T>(this T el, Action<object, Windows.UI.Xaml.Input.PointerRoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnPointerExited = handler });

    public static T OnPointerCanceled<T>(this T el, Action<object, Windows.UI.Xaml.Input.PointerRoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnPointerCanceled = handler });

    public static T OnPointerCaptureLost<T>(this T el, Action<object, Windows.UI.Xaml.Input.PointerRoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnPointerCaptureLost = handler });

    public static T OnPointerWheelChanged<T>(this T el, Action<object, Windows.UI.Xaml.Input.PointerRoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnPointerWheelChanged = handler });

    public static T OnTapped<T>(this T el, Action<object, Windows.UI.Xaml.Input.TappedRoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnTapped = handler });

    public static T OnDoubleTapped<T>(this T el, Action<object, Windows.UI.Xaml.Input.DoubleTappedRoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnDoubleTapped = handler });

    public static T OnRightTapped<T>(this T el, Action<object, Windows.UI.Xaml.Input.RightTappedRoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnRightTapped = handler });

    public static T OnHolding<T>(this T el, Action<object, Windows.UI.Xaml.Input.HoldingRoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnHolding = handler });

    public static T OnGotFocus<T>(this T el, Action<object, Windows.UI.Xaml.RoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnGotFocus = handler });

    public static T OnLostFocus<T>(this T el, Action<object, Windows.UI.Xaml.RoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnLostFocus = handler });

    public static T OnCharacterReceived<T>(this T el, Action<Windows.UI.Xaml.UIElement, Windows.UI.Xaml.Input.CharacterReceivedRoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnCharacterReceived = handler });

    /// <summary>预览按键按下（隧道阶段，先于 OnKeyDown）。</summary>
    public static T OnPreviewKeyDown<T>(this T el, Action<object, Windows.UI.Xaml.Input.KeyRoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnPreviewKeyDown = handler });

    /// <summary>预览按键抬起（隧道阶段，先于 OnKeyUp）。</summary>
    public static T OnPreviewKeyUp<T>(this T el, Action<object, Windows.UI.Xaml.Input.KeyRoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnPreviewKeyUp = handler });

    // ── B类补遗续：BiDi 布局 / XYFocus / AccessKey ────────────

    /// <summary>逻辑起始边距（BiDi-aware，LTR=左，RTL=右）。</summary>
    public static T MarginInlineStart<T>(this T el, double value) where T : Element =>
        Set(el, m => m with { MarginInlineStart = value });

    /// <summary>逻辑结束边距（BiDi-aware，LTR=右，RTL=左）。</summary>
    public static T MarginInlineEnd<T>(this T el, double value) where T : Element =>
        Set(el, m => m with { MarginInlineEnd = value });

    /// <summary>逻辑起始内边距（BiDi-aware）。</summary>
    public static T PaddingInlineStart<T>(this T el, double value) where T : Element =>
        Set(el, m => m with { PaddingInlineStart = value });

    /// <summary>逻辑结束内边距（BiDi-aware）。</summary>
    public static T PaddingInlineEnd<T>(this T el, double value) where T : Element =>
        Set(el, m => m with { PaddingInlineEnd = value });

    /// <summary>方向键键盘导航模式（UWP Creators Update 15063+）。</summary>
    public static T XYFocusKeyboardNavigation<T>(this T el, Windows.UI.Xaml.Input.XYFocusKeyboardNavigationMode mode) where T : Element =>
        Set(el, m => m with { XYFocusKeyboardNavigation = mode });

    /// <summary>方向键上导航目标引用。</summary>
    public static T XYFocusUp<T>(this T el, Microsoft.UI.Reactor.Input.ElementRef target) where T : Element =>
        Set(el, m => m with { XYFocusUpRef = target });

    /// <summary>方向键下导航目标引用。</summary>
    public static T XYFocusDown<T>(this T el, Microsoft.UI.Reactor.Input.ElementRef target) where T : Element =>
        Set(el, m => m with { XYFocusDownRef = target });

    /// <summary>方向键左导航目标引用。</summary>
    public static T XYFocusLeft<T>(this T el, Microsoft.UI.Reactor.Input.ElementRef target) where T : Element =>
        Set(el, m => m with { XYFocusLeftRef = target });

    /// <summary>方向键右导航目标引用。</summary>
    public static T XYFocusRight<T>(this T el, Microsoft.UI.Reactor.Input.ElementRef target) where T : Element =>
        Set(el, m => m with { XYFocusRightRef = target });

    /// <summary>访问键显示请求事件（UWP Fall Creators Update 16299+）。</summary>
    public static T OnAccessKeyDisplayRequested<T>(this T el, Action<Windows.UI.Xaml.UIElement, Windows.UI.Xaml.Input.AccessKeyDisplayRequestedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnAccessKeyDisplayRequested = handler });

    // ── C1补遗：只需加字段的无障碍/布局属性 ─────────────────────

    /// <summary>逻辑起始边框厚度（BiDi-aware）。</summary>
    public static T BorderInlineStart<T>(this T el, Windows.UI.Xaml.Thickness thickness) where T : Element =>
        Set(el, m => m with { BorderInlineStart = thickness });

    /// <summary>无障碍帮助文本（AutomationProperties.HelpText）。</summary>
    public static T HelpText<T>(this T el, string text) where T : Element =>
        Set(el, m => m with { HelpText = text });

    /// <summary>无障碍完整描述（AutomationProperties.FullDescription）。</summary>
    public static T FullDescription<T>(this T el, string desc) where T : Element =>
        Set(el, m => m with { FullDescription = desc });

    /// <summary>无障碍项状态（AutomationProperties.ItemStatus）。</summary>
    public static T ItemStatus<T>(this T el, string status) where T : Element =>
        Set(el, m => m with { ItemStatus = status });

    /// <summary>无障碍集合中的位置（AutomationProperties.PositionInSet）。</summary>
    public static T PositionInSet<T>(this T el, int position) where T : Element =>
        Set(el, m => m with { PositionInSet = position });

    /// <summary>无障碍层级深度（AutomationProperties.HierarchyLevel）。</summary>
    public static T HierarchyLevel<T>(this T el, int level) where T : Element =>
        Set(el, m => m with { HierarchyLevel = level });

    /// <summary>表单必填（<c>AutomationProperties.IsRequiredForForm</c>），读屏会补一句"必填"。</summary>
    public static T Required<T>(this T el) where T : Element =>
        Set(el, m => m with { IsRequiredForForm = true });

    // ── 官方同名的别名一组（迁移用）─────────────────────────────
    //
    // 这一族不是新功能，是把已有的槽位再挂一个<b>官方那个名字</b>：官方的 fluent 名
    // 与我们的不同（例如我们叫 <c>HAlign</c>，官方两个名字都有——<c>HAlign</c> 与
    // <c>HorizontalAlignment</c>），名字对不上，官方那份源码搬过来就编不过。
    //
    // <b>每一条都必须是转发，不是第二处实现。</b>转发的理由不是好看：
    // 一个槽两个写入点，将来改一处漏一处，两条名字就分叉成两种行为——
    // 这正是 <c>tests/Reactor.Core.Tests/FluentAliasTests.cs</c> 那组哨兵钉的事，
    // 它数的是"这个槽在 Elements/ 里出现几次 <c>with { Slot = … }</c>"，多于一次当场红。
    // 签名照 <c>skills/reactor.api.txt</c> 的泛型修饰符段（563-749 行）。
    //
    // <b>枚举参数一律写全名。</b>这个方法名会遮掉同名枚举类型（同一个类的声明空间，
    // 连 <c>partial</c> 拆到别的文件也照样遮），于是 <c>Align</c> 的默认参数值
    // 与 <c>Center</c> 的方法体都要跟着改成全名——那是编译期 CS0119 逼出来的，
    // 不是风格选择。

    /// <summary>官方全名版水平对齐（转发到 <c>HAlign</c>，同一个槽位）。</summary>
    public static T HorizontalAlignment<T>(
        this T el, Windows.UI.Xaml.HorizontalAlignment alignment) where T : Element =>
        HAlign(el, alignment);

    /// <summary>官方全名版垂直对齐（转发到 <c>VAlign</c>，同一个槽位）。</summary>
    public static T VerticalAlignment<T>(
        this T el, Windows.UI.Xaml.VerticalAlignment alignment) where T : Element =>
        VAlign(el, alignment);

    /// <summary>官方全名版内容水平对齐（转发到 <c>HAlignContent</c>，同一个槽位）。</summary>
    public static T HorizontalContentAlignment<T>(
        this T el, Windows.UI.Xaml.HorizontalAlignment alignment) where T : Element =>
        HAlignContent(el, alignment);

    /// <summary>官方全名版内容垂直对齐（转发到 <c>VAlignContent</c>，同一个槽位）。</summary>
    public static T VerticalContentAlignment<T>(
        this T el, Windows.UI.Xaml.VerticalAlignment alignment) where T : Element =>
        VAlignContent(el, alignment);

    /// <summary>
    /// 官方 fluent 名 <c>AccessibilityView</c>：转发到既有的
    /// <c>AutomationAccessibilityView</c>，与 <c>AccessibilityHidden()</c> 同一条落点
    /// （见 ElementExtensions.Input.cs 那一段的说明）。
    /// </summary>
    public static T AccessibilityView<T>(
        this T el, Windows.UI.Xaml.Automation.Peers.AccessibilityView view) where T : Element =>
        AutomationAccessibilityView(el, view);

    /// <summary>官方 fluent 名 <c>SoundMode</c>：转发到既有的 <c>ElementSoundMode</c>。</summary>
    public static T SoundMode<T>(
        this T el, Windows.UI.Xaml.ElementSoundMode mode) where T : Element =>
        ElementSoundMode(el, mode);

    /// <summary>内容型提示气泡的官方另一条名字（转发到 <c>ToolTip(Element)</c>）。</summary>
    public static T WithToolTip<T>(this T el, Element tooltip) where T : Element =>
        ToolTip(el, tooltip);

    // 下面两条不在上面那组"同名转发"里，因为官方那边<b>没有</c>对应的既有名字可转：
    // 官方把 WrapGrid 的跨格拆成行/列两条，我们是一条 WrapSpan(rowSpan, columnSpan)。
    // 所以这里走"读回另一半、再调既有的 WrapSpan"——写入点仍然只有 WrapSpan 那一处，
    // 而另一半的值不会被这一条顺手抹回默认值。

    /// <summary>在 <c>VariableSizedWrapGrid</c> 里横向占几格（官方拆成行/列两条）。</summary>
    public static T WrapGridColumnSpan<T>(this T el, int columnSpan) where T : Element =>
        el.WrapSpan(rowSpan: el.Modifiers?.WrapSpan?.RowSpan ?? 1, columnSpan: columnSpan);

    /// <summary>在 <c>VariableSizedWrapGrid</c> 里纵向占几格（官方拆成行/列两条）。</summary>
    public static T WrapGridRowSpan<T>(this T el, int rowSpan) where T : Element =>
        el.WrapSpan(rowSpan: rowSpan, columnSpan: el.Modifiers?.WrapSpan?.ColumnSpan ?? 1);

    /// <summary>
    /// 内容型提示气泡 + 方位（官方那条两参重载）。两步都走既有转发：
    /// 先 <c>ToolTip(Element)</c> 写内容，再 <c>ToolTipPlacement</c> 写方位。
    /// </summary>
    public static T WithToolTip<T>(
        this T el, Element tooltip, Windows.UI.Xaml.Controls.Primitives.PlacementMode placement)
        where T : Element =>
        ToolTipPlacement(ToolTip(el, tooltip), placement);
}
