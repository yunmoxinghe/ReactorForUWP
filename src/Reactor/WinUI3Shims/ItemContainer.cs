// Self-contained re-implementation of WinUI 3's
// Microsoft.UI.Xaml.Controls.ItemContainer for the UWP / WinUI 2 target.
//
// ItemsView requires every realized item root to be an ItemContainer (its
// selection / focus / recycling infrastructure assumes that shape, and the inner
// ItemsRepeater loops forever on non-container roots). The container hosts a
// single Child element and tracks selection state; it is a plain panel so no
// control template is needed.
using Windows.UI.Xaml;

namespace Windows.UI.Xaml.Controls;

/// <summary>
/// Self-contained re-implementation of the WinUI 3 <c>ItemContainer</c>.
/// Wraps the realized item element and carries its selection state.
/// </summary>
public partial class ItemContainer : Grid
{
    /// <summary>Identifies the <see cref="Child"/> dependency property.</summary>
    public static readonly DependencyProperty ChildProperty =
        DependencyProperty.Register(
            nameof(Child),
            typeof(UIElement),
            typeof(ItemContainer),
            new PropertyMetadata(null, OnChildChanged));

    /// <summary>Identifies the <see cref="IsSelected"/> dependency property.</summary>
    public static readonly DependencyProperty IsSelectedProperty =
        DependencyProperty.Register(
            nameof(IsSelected),
            typeof(bool),
            typeof(ItemContainer),
            new PropertyMetadata(false, OnIsSelectedChanged));

    /// <summary>
    /// Initializes a new instance of the <see cref="ItemContainer"/> class.
    /// </summary>
    public ItemContainer()
    {
        VerticalAlignment = VerticalAlignment.Stretch;
        HorizontalAlignment = HorizontalAlignment.Stretch;
    }

    /// <summary>Gets or sets the item element hosted by this container.</summary>
    public UIElement Child
    {
        get => (UIElement)GetValue(ChildProperty);
        set => SetValue(ChildProperty, value);
    }

    /// <summary>Gets or sets a value indicating whether the item is selected.</summary>
    public bool IsSelected
    {
        get => (bool)GetValue(IsSelectedProperty);
        set => SetValue(IsSelectedProperty, value);
    }

    /// <summary>Raised when <see cref="IsSelected"/> changes.</summary>
    public event global::Windows.Foundation.TypedEventHandler<ItemContainer, object> SelectionChanged;

    private static void OnChildChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ItemContainer container)
        {
            return;
        }

        container.Children.Clear();
        if (e.NewValue is UIElement child)
        {
            container.Children.Add(child);
        }
    }

    private static void OnIsSelectedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ItemContainer container)
        {
            container.SelectionChanged?.Invoke(container, null);
        }
    }
}
