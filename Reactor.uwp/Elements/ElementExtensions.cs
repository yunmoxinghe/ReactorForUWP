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

    public static T Align<T>(
        this T el,
        HorizontalAlignment horizontal = HorizontalAlignment.Stretch,
        VerticalAlignment vertical = VerticalAlignment.Stretch) where T : Element =>
        Set(el, m => m with { HorizontalAlignment = horizontal, VerticalAlignment = vertical });

    public static T Center<T>(this T el) where T : Element =>
        Set(el, m => m with
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        });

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
}
