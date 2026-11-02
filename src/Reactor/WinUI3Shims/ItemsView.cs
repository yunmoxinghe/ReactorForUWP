// Self-contained re-implementation of WinUI 3's
// Microsoft.UI.Xaml.Controls.ItemsView for the UWP / WinUI 2 target.
//
// WinUI 2.8.7 has no ItemsView, but it does ship the two primitives the official
// control is itself built on: ScrollView and ItemsRepeater. This shim therefore
// mirrors the WinUI 3 internal architecture — a ScrollView hosting an
// ItemsRepeater — and layers ItemsView's selection / invoke model on top, so
// Reactor's keyed-items binding path (which reaches the repeater through
// ItemsView.ScrollView.Content) works unchanged.
//
// Documented deviations (see docs/Migration/ADAPTATION-LOG.md):
//   * Item transitions / incremental item loading are not implemented.
//   * Extended selection behaves like Multiple (no Shift-range selection).
using System.Collections.Generic;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Input;
using MuxControls = Microsoft.UI.Xaml.Controls;

namespace Windows.UI.Xaml.Controls;

/// <summary>Specifies the selection behavior of an <see cref="ItemsView"/>.</summary>
public enum ItemsViewSelectionMode
{
    /// <summary>Items cannot be selected.</summary>
    None = 0,

    /// <summary>A single item can be selected.</summary>
    Single = 1,

    /// <summary>Multiple items can be selected.</summary>
    Multiple = 2,

    /// <summary>Multiple items can be selected, including ranges.</summary>
    Extended = 3,
}

/// <summary>Event arguments for <see cref="ItemsView.ItemInvoked"/>.</summary>
public sealed class ItemsViewItemInvokedEventArgs
{
    internal ItemsViewItemInvokedEventArgs(object invokedItem) => InvokedItem = invokedItem;

    /// <summary>Gets the item that was invoked.</summary>
    public object InvokedItem { get; }
}

/// <summary>Event arguments for <see cref="ItemsView.SelectionChanged"/>.</summary>
public sealed class ItemsViewSelectionChangedEventArgs
{
}

/// <summary>
/// Self-contained re-implementation of the WinUI 3 <c>ItemsView</c>: a
/// <see cref="MuxControls.ScrollView"/> hosting an
/// <see cref="MuxControls.ItemsRepeater"/>, plus selection and item-invoke.
/// </summary>
public partial class ItemsView : Grid
{
    private readonly MuxControls.ScrollView _scrollView = new MuxControls.ScrollView();
    private readonly MuxControls.ItemsRepeater _repeater = new MuxControls.ItemsRepeater();
    private readonly List<object> _selected = new();
    private object _itemsSource;
    private IElementFactory _itemTemplate;
    private ItemsViewSelectionMode _selectionMode = ItemsViewSelectionMode.None;
    private bool _isItemInvokedEnabled;

    /// <summary>Initializes a new instance of the <see cref="ItemsView"/> class.</summary>
    public ItemsView()
    {
        _scrollView.Content = _repeater;
        Children.Add(_scrollView);

        _repeater.ElementPrepared += OnElementPrepared;
        _repeater.ElementClearing += OnElementClearing;
    }

    /// <summary>Gets the scroll view that hosts the item repeater.</summary>
    public MuxControls.ScrollView ScrollView => _scrollView;

    /// <summary>Gets or sets the items source.</summary>
    public object ItemsSource
    {
        get => _itemsSource;
        set
        {
            _itemsSource = value;
            _repeater.ItemsSource = value;
            _selected.Clear();
        }
    }

    /// <summary>Gets or sets the element factory used to realize items.</summary>
    public IElementFactory ItemTemplate
    {
        get => _itemTemplate;
        set
        {
            _itemTemplate = value;
            _repeater.ItemTemplate = value;
        }
    }

    /// <summary>Gets or sets the layout used to arrange items.</summary>
    public MuxControls.Layout Layout
    {
        get => _repeater.Layout;
        set => _repeater.Layout = value;
    }

    /// <summary>Gets or sets the selection behavior.</summary>
    public ItemsViewSelectionMode SelectionMode
    {
        get => _selectionMode;
        set
        {
            if (_selectionMode == value)
            {
                return;
            }

            _selectionMode = value;
            if (value is ItemsViewSelectionMode.None or ItemsViewSelectionMode.Single)
            {
                while (_selected.Count > 1)
                {
                    _selected.RemoveAt(_selected.Count - 1);
                }

                if (value == ItemsViewSelectionMode.None && _selected.Count > 0)
                {
                    _selected.Clear();
                }

                SyncContainerSelection();
            }

            RaiseSelectionChanged();
        }
    }

    /// <summary>Gets or sets a value indicating whether item invoke is enabled.</summary>
    public bool IsItemInvokedEnabled
    {
        get => _isItemInvokedEnabled;
        set => _isItemInvokedEnabled = value;
    }

    /// <summary>Gets the currently selected items in selection order.</summary>
    public IList<object> SelectedItems => _selected;

    /// <summary>Raised when an item is invoked (clicked).</summary>
    public event global::Windows.Foundation.TypedEventHandler<ItemsView, ItemsViewItemInvokedEventArgs> ItemInvoked;

    /// <summary>Raised when the selection changes.</summary>
    public event global::Windows.Foundation.TypedEventHandler<ItemsView, ItemsViewSelectionChangedEventArgs> SelectionChanged;

    /// <summary>Clears the current selection.</summary>
    public void DeselectAll()
    {
        if (_selected.Count == 0)
        {
            return;
        }

        _selected.Clear();
        SyncContainerSelection();
        RaiseSelectionChanged();
    }

    private void OnElementPrepared(MuxControls.ItemsRepeater sender, MuxControls.ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is ItemContainer container)
        {
            container.Tapped -= OnContainerTapped;
            container.Tapped += OnContainerTapped;
            container.IsSelected = IsSelectedIndex(args.Index);
        }
    }

    private void OnElementClearing(MuxControls.ItemsRepeater sender, MuxControls.ItemsRepeaterElementClearingEventArgs args)
    {
        if (args.Element is ItemContainer container)
        {
            container.Tapped -= OnContainerTapped;
        }
    }

    private void OnContainerTapped(object sender, TappedRoutedEventArgs e)
    {
        if (sender is not ItemContainer container)
        {
            return;
        }

        var index = _repeater.GetElementIndex(container);
        if (index < 0)
        {
            return;
        }

        var item = GetItemAt(index);
        if (item is null)
        {
            return;
        }

        if (IsItemInvokedEnabled)
        {
            ItemInvoked?.Invoke(this, new ItemsViewItemInvokedEventArgs(item));
        }

        if (_selectionMode == ItemsViewSelectionMode.None)
        {
            return;
        }

        // WinUI 3 raises SelectionChanged even when the tapped item was already
        // selected in single mode only if selection actually moved; match that.
        if (_selectionMode is ItemsViewSelectionMode.Single or ItemsViewSelectionMode.Extended)
        {
            if (_selected.Count == 1 && ReferenceEquals(_selected[0], item))
            {
                return;
            }

            _selected.Clear();
            _selected.Add(item);
        }
        else
        {
            var existing = IndexOfSelected(item);
            if (existing >= 0)
            {
                _selected.RemoveAt(existing);
            }
            else
            {
                _selected.Add(item);
            }
        }

        SyncContainerSelection();
        RaiseSelectionChanged();
    }

    private object GetItemAt(int index)
    {
        if (_repeater.ItemsSourceView is { } view && index < view.Count)
        {
            return view.GetAt(index);
        }

        return _itemsSource is global::System.Collections.IList list && index < list.Count ? list[index] : null;
    }

    private int IndexOfSelected(object item)
    {
        for (var i = 0; i < _selected.Count; i++)
        {
            if (ReferenceEquals(_selected[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    private bool IsSelectedIndex(int index)
    {
        if (_selected.Count == 0)
        {
            return false;
        }

        var item = GetItemAt(index);
        return item is not null && IndexOfSelected(item) >= 0;
    }

    private void SyncContainerSelection()
    {
        for (var i = 0; ; i++)
        {
            var container = _repeater.TryGetElement(i);
            if (container is null)
            {
                if (i >= (_repeater.ItemsSourceView?.Count ?? 0))
                {
                    break;
                }

                continue;
            }

            if (container is ItemContainer ic)
            {
                ic.IsSelected = IsSelectedIndex(i);
            }
        }
    }

    private void RaiseSelectionChanged() =>
        SelectionChanged?.Invoke(this, new ItemsViewSelectionChangedEventArgs());
}
