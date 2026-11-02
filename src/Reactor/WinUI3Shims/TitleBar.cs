// Self-contained re-implementation of WinUI 3's Microsoft.UI.Xaml.Controls.TitleBar
// for the UWP / WinUI 2 target. WinUI 2.8.7 does not ship this control, so the
// public API surface Reactor consumes is reproduced here and the visual is built
// from ordinary panel primitives (no control template required).
//
// Declared in Windows.UI.Xaml.Controls because the migration rewrote every
// WinUI 3 reference to that namespace (WinUI = Windows.UI.Xaml.Controls).
//
// Documented deviations (see docs/Migration/ADAPTATION-LOG.md):
//   * Drag regions: WinUI 3's InputNonClientPointerSource drag-region API is not
//     available in UWP; the whole bar is draggable via the hosting window's
//     caption, so IsDragRegion is stored but not consumed, and
//     RecomputeDragRegions() is a no-op.
//   * Caption-button padding: WinUI 3 reserves space for the system caption
//     buttons inside the control; in UWP the window itself owns the caption in
//     content-extended mode, so the bar lays out edge to edge.
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;
using MuxControls = Microsoft.UI.Xaml.Controls;

namespace Windows.UI.Xaml.Controls;

/// <summary>
/// Self-contained re-implementation of the WinUI 3 <c>TitleBar</c> control.
/// Provides title / subtitle / icon / left &amp; right header regions plus the
/// back and pane-toggle interaction events.
/// </summary>
public partial class TitleBar : Grid
{
    /// <summary>Identifies the <see cref="Content"/> dependency property.</summary>
    public static readonly DependencyProperty ContentProperty =
        DependencyProperty.Register(
            nameof(Content),
            typeof(UIElement),
            typeof(TitleBar),
            new PropertyMetadata(null, OnVisualChanged));

    /// <summary>Identifies the <see cref="Title"/> dependency property.</summary>
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(
            nameof(Title),
            typeof(string),
            typeof(TitleBar),
            new PropertyMetadata(null, OnVisualChanged));

    /// <summary>Identifies the <see cref="Subtitle"/> dependency property.</summary>
    public static readonly DependencyProperty SubtitleProperty =
        DependencyProperty.Register(
            nameof(Subtitle),
            typeof(string),
            typeof(TitleBar),
            new PropertyMetadata(null, OnVisualChanged));

    /// <summary>Identifies the <see cref="IconSource"/> dependency property.</summary>
    public static readonly DependencyProperty IconSourceProperty =
        DependencyProperty.Register(
            nameof(IconSource),
            typeof(MuxControls.IconSource),
            typeof(TitleBar),
            new PropertyMetadata(null, OnVisualChanged));

    /// <summary>Identifies the <see cref="LeftHeader"/> dependency property.</summary>
    public static readonly DependencyProperty LeftHeaderProperty =
        DependencyProperty.Register(
            nameof(LeftHeader),
            typeof(UIElement),
            typeof(TitleBar),
            new PropertyMetadata(null, OnVisualChanged));

    /// <summary>Identifies the <see cref="RightHeader"/> dependency property.</summary>
    public static readonly DependencyProperty RightHeaderProperty =
        DependencyProperty.Register(
            nameof(RightHeader),
            typeof(UIElement),
            typeof(TitleBar),
            new PropertyMetadata(null, OnVisualChanged));

    /// <summary>Identifies the <see cref="IsBackButtonVisible"/> dependency property.</summary>
    public static readonly DependencyProperty IsBackButtonVisibleProperty =
        DependencyProperty.Register(
            nameof(IsBackButtonVisible),
            typeof(bool),
            typeof(TitleBar),
            new PropertyMetadata(false, OnVisualChanged));

    /// <summary>Identifies the <see cref="IsBackButtonEnabled"/> dependency property.</summary>
    public static readonly DependencyProperty IsBackButtonEnabledProperty =
        DependencyProperty.Register(
            nameof(IsBackButtonEnabled),
            typeof(bool),
            typeof(TitleBar),
            new PropertyMetadata(true, OnVisualChanged));

    /// <summary>Identifies the <see cref="IsPaneToggleButtonVisible"/> dependency property.</summary>
    public static readonly DependencyProperty IsPaneToggleButtonVisibleProperty =
        DependencyProperty.Register(
            nameof(IsPaneToggleButtonVisible),
            typeof(bool),
            typeof(TitleBar),
            new PropertyMetadata(false, OnVisualChanged));

    /// <summary>Identifies the <see cref="AutoRefreshDragRegions"/> dependency property.</summary>
    public static readonly DependencyProperty AutoRefreshDragRegionsProperty =
        DependencyProperty.Register(
            nameof(AutoRefreshDragRegions),
            typeof(bool),
            typeof(TitleBar),
            new PropertyMetadata(false));

    /// <summary>Identifies the attached <c>IsDragRegion</c> dependency property.</summary>
    public static readonly DependencyProperty IsDragRegionProperty =
        DependencyProperty.RegisterAttached(
            "IsDragRegion",
            typeof(bool),
            typeof(TitleBar),
            new PropertyMetadata(true));

    private readonly StackPanel _root;
    private readonly Button _backButton;
    private readonly Button _paneButton;
    private readonly ContentPresenter _iconHost;
    private readonly ContentPresenter _leftHost;
    private readonly ContentPresenter _contentHost;
    private readonly TextBlock _titleText;
    private readonly TextBlock _subtitleText;
    private readonly StackPanel _texts;
    private readonly StackPanel _iconAndText;
    private readonly ContentPresenter _rightHost;
    private readonly ContentPresenter _userContentHost;
    private bool _syncing;

    /// <summary>Initializes a new instance of the <see cref="TitleBar"/> class.</summary>
    public TitleBar()
    {
        TemplateSettings = new TitleBarTemplateSettings();
        Height = 48;

        _backButton = new Button
        {
            Content = "\uE72B",
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = 12,
            Width = 32,
            Height = 32,
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };
        _backButton.Click += (_, _) => BackRequested?.Invoke(this, null);

        _paneButton = new Button
        {
            Content = "\uE700",
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = 12,
            Width = 32,
            Height = 32,
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };
        _paneButton.Click += (_, _) => PaneToggleRequested?.Invoke(this, null);

        _iconHost = new ContentPresenter { VerticalAlignment = VerticalAlignment.Center };

        _titleText = new TextBlock
        {
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };
        _subtitleText = new TextBlock
        {
            FontSize = 11,
            Opacity = 0.7,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };
        _texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _texts.Children.Add(_titleText);
        _texts.Children.Add(_subtitleText);

        _iconAndText = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _iconAndText.Children.Add(_iconHost);
        _iconAndText.Children.Add(_texts);

        _leftHost = new ContentPresenter { VerticalAlignment = VerticalAlignment.Center };
        _contentHost = new ContentPresenter
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        _contentHost.Content = _iconAndText;

        _rightHost = new ContentPresenter { VerticalAlignment = VerticalAlignment.Center };

        _userContentHost = new ContentPresenter
        {
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };

        _root = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        _root.Children.Add(_backButton);
        _root.Children.Add(_paneButton);
        _root.Children.Add(_leftHost);
        _root.Children.Add(_contentHost);
        _root.Children.Add(_userContentHost);
        _root.Children.Add(_rightHost);

        Children.Add(_root);
        SyncVisuals();
    }

    /// <summary>Gets or sets the custom content shown in place of the title text.</summary>
    public UIElement Content
    {
        get => (UIElement)GetValue(ContentProperty);
        set => SetValue(ContentProperty, value);
    }

    /// <summary>Gets or sets the title text.</summary>
    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>Gets or sets the subtitle text.</summary>
    public string Subtitle
    {
        get => (string)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    /// <summary>Gets or sets the icon shown before the title.</summary>
    public MuxControls.IconSource IconSource
    {
        get => (MuxControls.IconSource)GetValue(IconSourceProperty);
        set => SetValue(IconSourceProperty, value);
    }

    /// <summary>Gets or sets the content shown before the title.</summary>
    public UIElement LeftHeader
    {
        get => (UIElement)GetValue(LeftHeaderProperty);
        set => SetValue(LeftHeaderProperty, value);
    }

    /// <summary>Gets or sets the content shown at the trailing edge.</summary>
    public UIElement RightHeader
    {
        get => (UIElement)GetValue(RightHeaderProperty);
        set => SetValue(RightHeaderProperty, value);
    }

    /// <summary>Gets or sets a value indicating whether the back button is shown.</summary>
    public bool IsBackButtonVisible
    {
        get => (bool)GetValue(IsBackButtonVisibleProperty);
        set => SetValue(IsBackButtonVisibleProperty, value);
    }

    /// <summary>Gets or sets a value indicating whether the back button is enabled.</summary>
    public bool IsBackButtonEnabled
    {
        get => (bool)GetValue(IsBackButtonEnabledProperty);
        set => SetValue(IsBackButtonEnabledProperty, value);
    }

    /// <summary>Gets or sets a value indicating whether the pane-toggle button is shown.</summary>
    public bool IsPaneToggleButtonVisible
    {
        get => (bool)GetValue(IsPaneToggleButtonVisibleProperty);
        set => SetValue(IsPaneToggleButtonVisibleProperty, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether drag regions are recomputed on
    /// every layout pass. Stored for API parity; UWP has no drag-region API.
    /// </summary>
    public bool AutoRefreshDragRegions
    {
        get => (bool)GetValue(AutoRefreshDragRegionsProperty);
        set => SetValue(AutoRefreshDragRegionsProperty, value);
    }

    /// <summary>Gets the template settings object.</summary>
    public TitleBarTemplateSettings TemplateSettings { get; }

    /// <summary>Raised when the back button is invoked.</summary>
    public event global::Windows.Foundation.TypedEventHandler<TitleBar, object> BackRequested;

    /// <summary>Raised when the pane-toggle button is invoked.</summary>
    public event global::Windows.Foundation.TypedEventHandler<TitleBar, object> PaneToggleRequested;

    /// <summary>Gets the <c>IsDragRegion</c> attached value for an element.</summary>
    /// <param name="element">The element to query.</param>
    /// <returns>The attached value.</returns>
    public static bool GetIsDragRegion(UIElement element) =>
        element is null ? true : (bool)element.GetValue(IsDragRegionProperty);

    /// <summary>Sets the <c>IsDragRegion</c> attached value for an element.</summary>
    /// <param name="element">The element to update.</param>
    /// <param name="value">The attached value.</param>
    public static void SetIsDragRegion(UIElement element, bool value) =>
        element?.SetValue(IsDragRegionProperty, value);

    /// <summary>
    /// Recomputes the non-client drag regions. No-op in UWP: the platform has no
    /// equivalent of WinUI 3's InputNonClientPointerSource drag-region API.
    /// </summary>
    public void RecomputeDragRegions()
    {
    }

    private static void OnVisualChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        (d as TitleBar)?.SyncVisuals();

    private void SyncVisuals()
    {
        if (_syncing || _root is null)
        {
            return;
        }

        _syncing = true;
        try
        {
            _backButton.Visibility = IsBackButtonVisible ? Visibility.Visible : Visibility.Collapsed;
            _backButton.IsEnabled = IsBackButtonEnabled;
            _paneButton.Visibility = IsPaneToggleButtonVisible ? Visibility.Visible : Visibility.Collapsed;

            _leftHost.Content = LeftHeader;
            _leftHost.Visibility = LeftHeader is null ? Visibility.Collapsed : Visibility.Visible;
            _rightHost.Content = RightHeader;
            _rightHost.Visibility = RightHeader is null ? Visibility.Collapsed : Visibility.Visible;

            var custom = Content;
            _userContentHost.Content = custom;
            _userContentHost.Visibility = custom is null ? Visibility.Collapsed : Visibility.Visible;
            _contentHost.Visibility = custom is null ? Visibility.Visible : Visibility.Collapsed;

            _titleText.Text = Title ?? string.Empty;
            _titleText.Visibility = string.IsNullOrEmpty(Title) ? Visibility.Collapsed : Visibility.Visible;
            _subtitleText.Text = Subtitle ?? string.Empty;
            _subtitleText.Visibility = string.IsNullOrEmpty(Subtitle) ? Visibility.Collapsed : Visibility.Visible;

            var icon = IconSource is null ? null : IconSource.CreateIconElement();
            _iconHost.Content = icon;
            _iconHost.Visibility = icon is null ? Visibility.Collapsed : Visibility.Visible;
            TemplateSettings.IconElement = icon;
        }
        finally
        {
            _syncing = false;
        }
    }
}

/// <summary>
/// Self-contained re-implementation of the WinUI 3 <c>TitleBarTemplateSettings</c>.
/// </summary>
public sealed class TitleBarTemplateSettings : DependencyObject
{
    private IconElement _iconElement;

    /// <summary>Gets the icon element currently rendered by the title bar.</summary>
    public IconElement IconElement
    {
        get => _iconElement;
        internal set => _iconElement = value;
    }
}
