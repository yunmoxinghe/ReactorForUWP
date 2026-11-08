// Self-contained re-implementation of WinUI 3's
// Microsoft.UI.Xaml.Controls.SelectorBar / SelectorBarItem for the UWP /
// WinUI 2 target. WinUI 2.8.7 ships neither, so both are rebuilt from ordinary
// panels: a horizontal strip of item hosts, each carrying an optional icon and
// a text label, with single-selection semantics.
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace Windows.UI.Xaml.Controls;

/// <summary>Event arguments for <see cref="SelectorBar.SelectionChanged"/>.</summary>
public sealed class SelectorBarSelectionChangedEventArgs
{
}

/// <summary>
/// Self-contained re-implementation of the WinUI 3 <c>SelectorBarItem</c>.
/// </summary>
public partial class SelectorBarItem : Grid
{
    /// <summary>Identifies the <see cref="Text"/> dependency property.</summary>
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(
            nameof(Text),
            typeof(string),
            typeof(SelectorBarItem),
            new PropertyMetadata(null, (d, _) => ((SelectorBarItem)d).SyncVisuals()));

    /// <summary>Identifies the <see cref="Icon"/> dependency property.</summary>
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(
            nameof(Icon),
            typeof(IconElement),
            typeof(SelectorBarItem),
            new PropertyMetadata(null, (d, _) => ((SelectorBarItem)d).SyncVisuals()));

    /// <summary>Identifies the <see cref="IsSelected"/> dependency property.</summary>
    public static readonly DependencyProperty IsSelectedProperty =
        DependencyProperty.Register(
            nameof(IsSelected),
            typeof(bool),
            typeof(SelectorBarItem),
            new PropertyMetadata(false, (d, _) => ((SelectorBarItem)d).SyncVisuals()));

    private readonly StackPanel _root;
    private readonly ContentPresenter _iconHost;
    private readonly TextBlock _text;

    /// <summary>
    /// Initializes a new instance of the <see cref="SelectorBarItem"/> class.
    /// </summary>
    public SelectorBarItem()
    {
        Padding = new Thickness(12, 6, 12, 6);
        VerticalAlignment = VerticalAlignment.Center;

        // WinUI 2 hit-testing: a Panel with Background == null is transparent to
        // pointer input as well as to rendering. WinUI 3's SelectorBarItem is a
        // templated ContentControl (its template supplies a hit-testable root),
        // so a bare Grid here would only accept taps on the actual glyphs of the
        // TextBlock / IconElement — the padding and empty space around them would
        // swallow the click and the item would feel "unclickable". A transparent
        // brush is the platform's documented way to opt a Panel into hit testing.
        Background = new SolidColorBrush(global::Windows.UI.Colors.Transparent);
        IsHitTestVisible = true;

        _iconHost = new ContentPresenter { VerticalAlignment = VerticalAlignment.Center };
        _text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 13 };

        _root = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _root.Children.Add(_iconHost);
        _root.Children.Add(_text);

        Children.Add(_root);
        SyncVisuals();
    }

    /// <summary>Gets or sets the item label.</summary>
    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>Gets or sets the item icon.</summary>
    public IconElement? Icon
    {
        get => (IconElement?)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <summary>Gets or sets a value indicating whether this item is selected.</summary>
    public bool IsSelected
    {
        get => (bool)GetValue(IsSelectedProperty);
        set => SetValue(IsSelectedProperty, value);
    }

    private void SyncVisuals()
    {
        if (_root is null)
        {
            return;
        }

        _text.Text = Text ?? string.Empty;
        _text.Visibility = string.IsNullOrEmpty(Text) ? Visibility.Collapsed : Visibility.Visible;
        _iconHost.Content = Icon;
        _iconHost.Visibility = Icon is null ? Visibility.Collapsed : Visibility.Visible;
        Opacity = IsSelected ? 1.0 : 0.7;
    }
}

/// <summary>
/// Self-contained re-implementation of the WinUI 3 <c>SelectorBar</c>: a single
/// selection strip of <see cref="SelectorBarItem"/> elements.
/// </summary>
public partial class SelectorBar : Grid
{
    private readonly StackPanel _root;
    private SelectorBarItem? _selectedItem;
    private bool _suppressSelectionChanged;
    private readonly global::Windows.UI.Xaml.Input.TappedEventHandler _itemTappedHandler;

    /// <summary>Initializes a new instance of the <see cref="SelectorBar"/> class.</summary>
    public SelectorBar()
    {
        Items = new ObservableCollection<SelectorBarItem>();
        Items.CollectionChanged += OnItemsChanged;
        _itemTappedHandler = OnItemTapped;

        _root = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Children.Add(_root);
    }

    /// <summary>Gets the items shown by the bar.</summary>
    public ObservableCollection<SelectorBarItem> Items { get; }

    /// <summary>Gets or sets the selected item.</summary>
    public SelectorBarItem? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (ReferenceEquals(_selectedItem, value))
            {
                return;
            }

            _selectedItem = value;
            foreach (var item in Items)
            {
                item.IsSelected = ReferenceEquals(item, value);
            }

            if (!_suppressSelectionChanged)
            {
                SelectionChanged?.Invoke(this, new SelectorBarSelectionChangedEventArgs());
            }
        }
    }

    /// <summary>Raised when the selected item changes.</summary>
    public event global::Windows.Foundation.TypedEventHandler<SelectorBar, SelectorBarSelectionChangedEventArgs>? SelectionChanged;

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        _root.Children.Clear();
        foreach (var item in Items)
        {
            // WinUI 2 routed-event API: subscribe through AddHandler with
            // handledEventsToo so an inner element (or a hosting ScrollViewer)
            // marking the tap handled cannot make the item unclickable.
            item.RemoveHandler(global::Windows.UI.Xaml.UIElement.TappedEvent, _itemTappedHandler);
            item.AddHandler(global::Windows.UI.Xaml.UIElement.TappedEvent,
                            _itemTappedHandler, handledEventsToo: true);
            item.IsSelected = ReferenceEquals(item, _selectedItem);
            _root.Children.Add(item);
        }

        if (_selectedItem is not null && Items.IndexOf(_selectedItem) < 0)
        {
            _suppressSelectionChanged = true;
            try
            {
                SelectedItem = null;
            }
            finally
            {
                _suppressSelectionChanged = false;
            }
        }
    }

    private void OnItemTapped(object sender, Windows.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        if (sender is SelectorBarItem item)
        {
            SelectedItem = item;
        }
    }
}
