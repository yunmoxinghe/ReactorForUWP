using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml.Media;

namespace Microsoft.UI.Reactor;

/// <summary>
/// Declarative backdrop-material modifier (spec 033 §6). Applied to a
/// Reactor root element, the modifier instructs the hosting Reactor host to
/// apply the corresponding material on its owning window: WinUI 2
/// <c>BackdropMaterial</c> (Mica) or a window-level <see cref="AcrylicBrush"/>
/// with <c>AcrylicBackgroundSource.HostBackdrop</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>窗口级专用</b>：应用内亚克力（<c>AcrylicBackgroundSource.Backdrop</c>）采样的是
/// XAML 内容，属于元素级画刷，请直接给具体 XAML 元素的 <c>Background</c> 赋值，
/// 不要走这个 modifier，也不要塞进 <c>Backdrop</c> 的工厂重载里当窗口材质用。
/// </para>
/// <para>
/// When applied inside a <c>ReactorHostControl</c> that does not own its window
/// (e.g. embedded in an existing XAML page), the modifier is a no-op and emits a
/// debug-log notice. Backdrops are a window-level concept; we do not silently
/// climb the visual tree to the parent <c>Window</c>.
/// </para>
/// </remarks>
public static class BackdropExtensions
{
    /// <summary>
    /// Applies a built-in <see cref="BackdropKind"/> material to the hosting window.
    /// </summary>
    public static T Backdrop<T>(this T el, BackdropKind kind) where T : Element
    {
        if (el is null) throw new global::System.ArgumentNullException(nameof(el));
        return ElementExtensionsBackdropHelper.Modify(el, BackdropChoice.Of(kind));
    }

    /// <summary>
    /// Applies a custom <see cref="Brush"/> produced by <paramref name="factory"/>
    /// to the hosting window's content root. UWP 移植：工厂类型由 WinUI 3 的
    /// <c>SystemBackdrop</c> 降级为 <see cref="Brush"/>。
    /// </summary>
    public static T Backdrop<T>(this T el, global::System.Func<Brush?> factory) where T : Element
    {
        if (el is null) throw new global::System.ArgumentNullException(nameof(el));
        if (factory is null) throw new global::System.ArgumentNullException(nameof(factory));
        return ElementExtensionsBackdropHelper.Modify(el, BackdropChoice.Of(factory));
    }
}

internal static class ElementExtensionsBackdropHelper
{
    internal static T Modify<T>(T el, BackdropChoice choice) where T : Element
    {
        var existing = el.Modifiers ?? new ElementModifiers();
        var merged = existing with { Backdrop = choice };
        return (T)(el with { Modifiers = merged });
    }
}
