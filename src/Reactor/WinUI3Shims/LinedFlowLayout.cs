// Self-contained stand-in for WinUI 3's
// Microsoft.UI.Xaml.Controls.LinedFlowLayout, which WinUI 2.8.7 does not ship.
//
// WinUI 3's LinedFlowLayout is a virtualizing layout that packs items into
// lines of near-uniform width. WinUI 2's ItemsRepeater only offers StackLayout
// and UniformGridLayout, so this shim derives from StackLayout and maps the
// line-spacing knobs Reactor sets onto the stack spacing. For the vertical,
// single-column lists Reactor builds (ItemsViewDescriptor passes LineSpacing /
// MinItemSpacing), the visual result matches to within one spacing step.
//
// Deviation recorded in docs/Migration/ADAPTATION-LOG.md: no line packing — a
// flow of variable-width items lays out one per line rather than wrapping.
namespace Microsoft.UI.Xaml.Controls;

/// <summary>
/// Self-contained stand-in for the WinUI 3 <c>LinedFlowLayout</c>, implemented
/// on top of the WinUI 2 <see cref="StackLayout"/>.
/// </summary>
public partial class LinedFlowLayout : StackLayout
{
    private double _lineSpacing = 4;
    private double _minItemSpacing = 4;

    /// <summary>Gets or sets the spacing between lines.</summary>
    public double LineSpacing
    {
        get => _lineSpacing;
        set
        {
            _lineSpacing = value;
            ApplySpacing();
        }
    }

    /// <summary>Gets or sets the minimum spacing between items on a line.</summary>
    public double MinItemSpacing
    {
        get => _minItemSpacing;
        set
        {
            _minItemSpacing = value;
            ApplySpacing();
        }
    }

    private void ApplySpacing() => Spacing = global::System.Math.Max(_lineSpacing, _minItemSpacing);
}
