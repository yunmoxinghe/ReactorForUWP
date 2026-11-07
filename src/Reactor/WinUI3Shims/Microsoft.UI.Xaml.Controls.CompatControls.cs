// WinUI 3 compatibility shims for the controls that WinUI 3 re-homes into the
// `Microsoft.UI.Xaml.Controls` namespace but that WinUI 2 (the MUX layer that
// ships for UWP) does not provide there.
//
// WinUI 3 declares the *whole* control set in `Microsoft.UI.Xaml.Controls`.
// WinUI 2 only declares the controls the UWP platform did not already have;
// everything else — Border, TextBlock, TextBox, GridView, GridViewItem,
// ItemsWrapGrid, ScrollViewer, AutoSuggestBox, SymbolIcon — stays in
// `Windows.UI.Xaml.Controls`.
//
// Ported WinUI 3 code therefore fails with errors that look like typos but are
// not:
//
//     CS0234: The type or namespace name 'Border' does not exist in the
//             namespace 'Microsoft.UI.Xaml.Controls'
//     CS0246: The type or namespace name 'TextBlock' could not be found
//
// What remains here is only the compile-time name bridge that ported code
// genuinely needs and that cannot be expressed with a using alias: fully
// qualified casts and static helper calls.
//
//   * Border, SymbolIcon, AutoSuggestBox: thin sealed handles around the
//     platform control. An explicit conversion operator turns the platform
//     control into the handle, so a cast such as
//     `(Microsoft.UI.Xaml.Controls.Border)element` keeps working and writes
//     through to the real control.
//   * ScrollViewer: a static class forwarding the Set*Scroll* attached-property
//     helpers to the platform implementation.
//
// None of these is a UIElement and none is ever placed in the XAML visual tree.
//
// No CLR MIRROR CONTROL remains. TextBox, GridView, GridViewItem, TextBlock and
// ItemsWrapGrid all have real UWP platform types. WinUI 2 never declared them
// under Microsoft.UI.Xaml.Controls, and a CLR subclass has no winmd
// registration / native CClassInfo, so putting one in the UWP XAML tree breaks
// native style and target-type validation. The library now realizes only the
// real Windows.UI.Xaml.Controls types, and
// build/Reactor.TypeAliases.targets binds every ported simple name
// (`is GridView`, `UseElementRef<TextBox>()`, `is ItemsWrapGrid`,
// `new Style(typeof(GridViewItem))`) directly to those platform types.
//
// See docs/Migration/ADAPTATION-LOG.md for the full rationale and for the
// documented deviations (a wrapped control is not a UIElement, so it cannot
// itself be placed in a visual tree — the wrapper is a handle, not a control).
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace Microsoft.UI.Xaml.Controls;

/// <summary>
/// WinUI 3 mirror of the UWP <c>Windows.UI.Xaml.Controls.Border</c> control.
/// </summary>
/// <remarks>
/// The platform control is sealed, so this mirror is a handle around it: the
/// explicit conversion operator wraps a platform <c>Border</c> and every
/// property write goes through to the real control.
/// </remarks>
public sealed class Border
{
    private readonly global::Windows.UI.Xaml.Controls.Border _inner;

    private Border(global::Windows.UI.Xaml.Controls.Border inner) => _inner = inner;

    /// <summary>Wraps a platform <c>Border</c> so ported code can cast to it.</summary>
    public static explicit operator Border(global::Windows.UI.Xaml.Controls.Border value) => new(value);

    /// <summary>Gets the wrapped platform control.</summary>
    public global::Windows.UI.Xaml.Controls.Border Inner => _inner;

    /// <summary>Gets or sets the brush used to paint the border.</summary>
    public Brush? BorderBrush
    {
        get => _inner.BorderBrush;
        set => _inner.BorderBrush = value;
    }

    /// <summary>Gets or sets the border thickness.</summary>
    public global::Windows.UI.Xaml.Thickness BorderThickness
    {
        get => _inner.BorderThickness;
        set => _inner.BorderThickness = value;
    }

    /// <summary>Gets or sets the corner radius.</summary>
    public global::Windows.UI.Xaml.CornerRadius CornerRadius
    {
        get => _inner.CornerRadius;
        set => _inner.CornerRadius = value;
    }

    /// <summary>Gets or sets the child content.</summary>
    public global::Windows.UI.Xaml.UIElement? Child
    {
        get => _inner.Child;
        set => _inner.Child = value;
    }

    /// <summary>Gets or sets the background brush.</summary>
    public Brush? Background
    {
        get => _inner.Background;
        set => _inner.Background = value;
    }

    /// <summary>Gets or sets the padding.</summary>
    public global::Windows.UI.Xaml.Thickness Padding
    {
        get => _inner.Padding;
        set => _inner.Padding = value;
    }

    /// <summary>Gets or sets the margin.</summary>
    public global::Windows.UI.Xaml.Thickness Margin
    {
        get => _inner.Margin;
        set => _inner.Margin = value;
    }

    /// <summary>Gets or sets the opacity.</summary>
    public double Opacity
    {
        get => _inner.Opacity;
        set => _inner.Opacity = value;
    }

    /// <summary>Gets or sets the visibility.</summary>
    public global::Windows.UI.Xaml.Visibility Visibility
    {
        get => _inner.Visibility;
        set => _inner.Visibility = value;
    }
}

/// <summary>
/// WinUI 3 mirror of the UWP <c>Windows.UI.Xaml.Controls.SymbolIcon</c> control.
/// </summary>
/// <remarks>
/// The platform control is sealed, so this mirror is a handle around it.
/// </remarks>
public sealed class SymbolIcon
{
    private readonly global::Windows.UI.Xaml.Controls.SymbolIcon _inner;

    /// <summary>Initializes a new instance holding a platform symbol icon.</summary>
    public SymbolIcon(global::Windows.UI.Xaml.Controls.Symbol symbol) =>
        _inner = new global::Windows.UI.Xaml.Controls.SymbolIcon(symbol);

    internal SymbolIcon(global::Windows.UI.Xaml.Controls.SymbolIcon inner) => _inner = inner;

    /// <summary>Wraps a platform <c>SymbolIcon</c> so ported code can cast to it.</summary>
    public static explicit operator SymbolIcon(global::Windows.UI.Xaml.Controls.SymbolIcon value) => new(value);

    /// <summary>Gets the wrapped platform control.</summary>
    public global::Windows.UI.Xaml.Controls.SymbolIcon Inner => _inner;

    /// <summary>Gets or sets the symbol shown by the icon.</summary>
    public global::Windows.UI.Xaml.Controls.Symbol Symbol
    {
        get => _inner.Symbol;
        set => _inner.Symbol = value;
    }

    /// <summary>Gets or sets the brush used to paint the icon.</summary>
    public Brush? Foreground
    {
        get => _inner.Foreground;
        set => _inner.Foreground = value;
    }
}

/// <summary>
/// WinUI 3 mirror of the UWP <c>Windows.UI.Xaml.Controls.AutoSuggestBox</c>
/// control.
/// </summary>
/// <remarks>
/// The platform control is sealed, so this mirror is a handle around it. The
/// explicit conversion operator wraps a platform <c>AutoSuggestBox</c> so that
/// ported code that casts an element to it keeps working.
/// </remarks>
public sealed class AutoSuggestBox
{
    private readonly global::Windows.UI.Xaml.Controls.AutoSuggestBox _inner;

    private AutoSuggestBox(global::Windows.UI.Xaml.Controls.AutoSuggestBox inner) => _inner = inner;

    /// <summary>Wraps a platform <c>AutoSuggestBox</c> so ported code can cast to it.</summary>
    public static explicit operator AutoSuggestBox(global::Windows.UI.Xaml.Controls.AutoSuggestBox value) => new(value);

    /// <summary>Gets the wrapped platform control.</summary>
    public global::Windows.UI.Xaml.Controls.AutoSuggestBox Inner => _inner;

    /// <summary>Gets or sets the placeholder text shown when the box is empty.</summary>
    public string PlaceholderText
    {
        get => _inner.PlaceholderText;
        set => _inner.PlaceholderText = value;
    }

    /// <summary>Gets or sets the text in the query box.</summary>
    public string Text
    {
        get => _inner.Text;
        set => _inner.Text = value;
    }

    /// <summary>Gets or sets the icon shown next to the query box.</summary>
    public SymbolIcon? QueryIcon
    {
        get => _inner.QueryIcon is global::Windows.UI.Xaml.Controls.SymbolIcon icon
            ? new SymbolIcon(icon)
            : null;
        set => _inner.QueryIcon = value?.Inner;
    }

    /// <summary>Gets or sets the header shown above the query box.</summary>
    public object? Header
    {
        get => _inner.Header;
        set => _inner.Header = value;
    }

    /// <summary>Gets or sets a value indicating whether the suggestion list is open.</summary>
    public bool IsSuggestionListOpen
    {
        get => _inner.IsSuggestionListOpen;
        set => _inner.IsSuggestionListOpen = value;
    }

}

/// <summary>
/// WinUI 3 mirror of the UWP <c>Windows.UI.Xaml.Controls.ScrollViewer</c>
/// control.
/// </summary>
/// <remarks>
/// The platform control is sealed, so it cannot be subclassed. Ported code
/// only reaches for <c>ScrollViewer</c> through its static scroll-mode
/// helpers, so this mirror exposes exactly those and forwards them to the
/// platform implementation.
/// </remarks>
public static class ScrollViewer
{
    /// <summary>Sets the vertical scroll mode of a dependency object.</summary>
    public static void SetVerticalScrollMode(
        global::Windows.UI.Xaml.DependencyObject element,
        global::Windows.UI.Xaml.Controls.ScrollMode mode) =>
        global::Windows.UI.Xaml.Controls.ScrollViewer.SetVerticalScrollMode(element, mode);

    /// <summary>Sets the vertical scroll bar visibility of a dependency object.</summary>
    public static void SetVerticalScrollBarVisibility(
        global::Windows.UI.Xaml.DependencyObject element,
        global::Windows.UI.Xaml.Controls.ScrollBarVisibility visibility) =>
        global::Windows.UI.Xaml.Controls.ScrollViewer.SetVerticalScrollBarVisibility(element, visibility);

    /// <summary>Sets the horizontal scroll mode of a dependency object.</summary>
    public static void SetHorizontalScrollMode(
        global::Windows.UI.Xaml.DependencyObject element,
        global::Windows.UI.Xaml.Controls.ScrollMode mode) =>
        global::Windows.UI.Xaml.Controls.ScrollViewer.SetHorizontalScrollMode(element, mode);

    /// <summary>Sets the horizontal scroll bar visibility of a dependency object.</summary>
    public static void SetHorizontalScrollBarVisibility(
        global::Windows.UI.Xaml.DependencyObject element,
        global::Windows.UI.Xaml.Controls.ScrollBarVisibility visibility) =>
        global::Windows.UI.Xaml.Controls.ScrollViewer.SetHorizontalScrollBarVisibility(element, visibility);
}
