// Self-contained re-implementation of WinUI 3's
// Microsoft.UI.Xaml.Controls.AnnotatedScrollBar for the UWP / WinUI 2 target.
//
// WinUI 3's AnnotatedScrollBar is not a standalone control: it renders its rail
// from an IScrollController supplied by the new ScrollView, which UWP does not
// have. This shim keeps the public API Reactor exposes (labels, small change,
// scrolling / detail-request events) and draws the rail with ordinary
// primitives, so descriptors and user code compile and a labelled rail is
// visible. Live two-way scroll synchronisation with a UWP ScrollViewer is NOT
// provided — see docs/Migration/ADAPTATION-LOG.md.
using System.Collections.Generic;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace Windows.UI.Xaml.Controls;

/// <summary>Event arguments for <see cref="AnnotatedScrollBar.Scrolling"/>.</summary>
public sealed class AnnotatedScrollBarScrollingEventArgs
{
}

/// <summary>
/// Event arguments for <see cref="AnnotatedScrollBar.DetailLabelRequested"/>.
/// </summary>
public sealed class AnnotatedScrollBarDetailLabelRequestedEventArgs
{
}

/// <summary>
/// Self-contained re-implementation of the WinUI 3
/// <c>AnnotatedScrollBarLabel</c>.
/// </summary>
public sealed class AnnotatedScrollBarLabel
{
    /// <summary>Initializes a new instance of the <see cref="AnnotatedScrollBarLabel"/> class.</summary>
    /// <param name="content">Label content.</param>
    /// <param name="scrollOffset">Offset the label points at.</param>
    public AnnotatedScrollBarLabel(object content, double scrollOffset)
    {
        Content = content;
        ScrollOffset = scrollOffset;
    }

    /// <summary>Gets the label content.</summary>
    public object Content { get; }

    /// <summary>Gets the scroll offset this label marks.</summary>
    public double ScrollOffset { get; }
}

/// <summary>
/// Self-contained re-implementation of the WinUI 3 <c>AnnotatedScrollBar</c>.
/// </summary>
public partial class AnnotatedScrollBar : Grid
{
    private readonly StackPanel _rail;
    private double _smallChange = 16;

    /// <summary>Initializes a new instance of the <see cref="AnnotatedScrollBar"/> class.</summary>
    public AnnotatedScrollBar()
    {
        Labels = new List<AnnotatedScrollBarLabel>();
        Width = 16;

        _rail = new StackPanel
        {
            Orientation = Orientation.Vertical,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        Children.Add(_rail);
    }

    /// <summary>Gets the labels shown on the bar.</summary>
    public IList<AnnotatedScrollBarLabel> Labels { get; }

    /// <summary>Gets or sets the small change step.</summary>
    public double SmallChange
    {
        get => _smallChange;
        set => _smallChange = value;
    }

    /// <summary>Raised while the bar is being scrolled.</summary>
    public event global::Windows.Foundation.TypedEventHandler<AnnotatedScrollBar, AnnotatedScrollBarScrollingEventArgs>? Scrolling;

    /// <summary>Raised when the detailed label for a position is requested.</summary>
    public event global::Windows.Foundation.TypedEventHandler<AnnotatedScrollBar, AnnotatedScrollBarDetailLabelRequestedEventArgs>? DetailLabelRequested;

    /// <summary>Rebuilds the label rail from the current label collection.</summary>
    public void RefreshLabels()
    {
        _rail.Children.Clear();
        foreach (var label in Labels)
        {
            var tick = new Border
            {
                Width = 8,
                Height = 1,
                Margin = new Thickness(0, 2, 0, 2),
                Background = new SolidColorBrush(global::Windows.UI.Colors.Gray),
            };
            ToolTipService.SetToolTip(tick, label.Content);
            _rail.Children.Add(tick);
        }
    }

    internal void RaiseScrolling() => Scrolling?.Invoke(this, new AnnotatedScrollBarScrollingEventArgs());

    internal void RaiseDetailLabelRequested() =>
        DetailLabelRequested?.Invoke(this, new AnnotatedScrollBarDetailLabelRequestedEventArgs());
}
