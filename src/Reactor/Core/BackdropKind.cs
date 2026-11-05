using Windows.UI.Xaml.Media;

namespace Microsoft.UI.Reactor.Core;

/// <summary>
/// Declarative selector for the backdrop material applied to a Reactor-hosted
/// <see cref="Windows.UI.Xaml.Window"/>. Set via the
/// <see cref="Microsoft.UI.Reactor.BackdropExtensions.Backdrop{T}(T, BackdropKind)"/>
/// modifier on a Reactor root tree, or through <c>WindowSpec.Backdrop</c>.
/// </summary>
/// <remarks>
/// Spec 033 §6. UWP 移植：Mica 由 WinUI 2 的
/// <c>Microsoft.UI.Xaml.Controls.BackdropMaterial</c> 提供，要求 Windows 11
/// (build 22000+)；在 Windows 10 上该控件自身回退为纯色。
/// <para>
/// <b>本枚举是窗口级材质选择器</b>。UWP 的窗口级 Acrylic 只有
/// <c>AcrylicBackgroundSource.HostBackdrop</c>（采样窗口背后的桌面/其他窗口）一支，
/// 即 <see cref="BackdropKind.DesktopAcrylic"/>。另一支
/// <c>AcrylicBackgroundSource.Backdrop</c> 采样的是<b>应用内 XAML 内容</b>，官方
/// 归为「in-app acrylic」，用于 Flyout / NavigationView / 内容面板等 XAML 元素的
/// <c>Background</c>，不是窗口背景材质；把它挂在窗口根上等于让窗口采样自己的内容，
/// 语义错误。因此本枚举不再提供该选项，应用内亚克力请直接给 XAML 元素设
/// <c>AcrylicBrush { BackgroundSource = Backdrop }</c> 或
/// <c>SystemControlAcrylicElementBrush</c> 主题资源。
/// </para>
/// 主题切换、高对比度、透明效果关闭与省电模式的降级都由平台处理，框架不重写回退阶梯。
/// </remarks>
public enum BackdropKind
{
    /// <summary>No backdrop. Clears any previously-set backdrop on the host window.</summary>
    None,

    /// <summary>Mica (window-tint material). Best for primary application surfaces on Win11.</summary>
    Mica,

    /// <summary>Mica (alt). The same material with a slightly different luminance/tint balance.</summary>
    MicaAlt,

    /// <summary>
    /// Desktop Acrylic (window backdrop). BackdropMaterial 之外的窗口级亚克力：
    /// <c>AcrylicBackgroundSource.HostBackdrop</c>，采样窗口背后的桌面与其他窗口。
    /// 适合瞬态表面，也适合窗口整体背景。
    /// </summary>
    DesktopAcrylic,

    /// <summary>
    /// Transparent backdrop. UWP 无对应物；降级为无背景并记诊断日志。
    /// </summary>
    Transparent,
}

/// <summary>
/// Tagged value stored in <see cref="ElementModifiers.Backdrop"/>. Holds either a
/// <see cref="BackdropKind"/> selector (the common case, materialized by the host
/// into a built-in UWP backdrop) or a custom factory delegate (escape hatch for
/// a themed <see cref="Brush"/> or composition-backed brush) — never
/// both, never neither. The "exactly one set" invariant is enforced by the
/// private constructor; construct via <see cref="Of(BackdropKind)"/> or
/// <c>Of(Func&lt;Brush&gt;)</c>.
/// </summary>
/// <remarks>
/// Equality is value-based on <see cref="Kind"/> and reference-based on
/// <see cref="Factory"/> — matching the change-detection in
/// <c>BackdropApplier</c>, which uses <c>ReferenceEquals</c> on the factory.
/// Two factory choices compare equal only if they hold the same delegate
/// instance; callers who want stable identity across re-renders should hold
/// the factory in a captured local or a hook state cell.
/// </remarks>
public sealed record BackdropChoice
{
    /// <summary>The kind selector, or null when this choice carries a factory.</summary>
    public BackdropKind? Kind { get; }

    /// <summary>Custom factory; null when this choice carries a kind selector.</summary>
    // UWP 移植：工厂返回类型从 SystemBackdrop（WinUI3 专属）降级为 Brush。
    public global::System.Func<Brush?>? Factory { get; }

    private BackdropChoice(BackdropKind? kind, global::System.Func<Brush?>? factory)
    {
        Kind = kind;
        Factory = factory;
    }

    /// <summary>Construct from a kind selector.</summary>
    public static BackdropChoice Of(BackdropKind kind) => new(kind, factory: null);

    /// <summary>Construct from a factory delegate.</summary>
    public static BackdropChoice Of(global::System.Func<Brush?> factory) =>
        new(kind: null, factory ?? throw new global::System.ArgumentNullException(nameof(factory)));

    /// <summary>
    /// Reference equality on <see cref="Factory"/> (rather than the record-default
    /// structural delegate equality) so two distinct closures wrapping the same
    /// method group compare unequal — matches <c>BackdropApplier</c>'s
    /// <c>ReferenceEquals</c> change-detection.
    /// </summary>
    public bool Equals(BackdropChoice? other) =>
        other is not null
        && Kind == other.Kind
        && ReferenceEquals(Factory, other.Factory);

    public override int GetHashCode() =>
        global::System.HashCode.Combine(
            Kind,
            Factory is null
                ? 0
                : global::System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Factory));
}
