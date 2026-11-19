// Self-contained re-implementation of WinUI 3's Microsoft.UI.Xaml.Controls.TitleBar
// for the UWP / WinUI 2 target. WinUI 2.8.7 does not ship this control.
//
// Declared in Windows.UI.Xaml.Controls because the migration rewrote every
// WinUI 3 reference to that namespace (WinUI = Windows.UI.Xaml.Controls).
//
// 结构对齐 WinUI 3 controls/dev/TitleBar/TitleBar.xaml + TitleBar.cpp +
// TitleBar_themeresources.xaml（2026-11-07 逐条核对）：
//   * 模板根是 12 列 Grid，列 0 / 11 是 LeftPaddingColumn / RightPaddingColumn；
//     cpp UpdatePadding() 用 AppWindow.TitleBar 的 LeftInset/RightInset 动态写入，
//     RTL 时交换。UWP 没有 AppWindow，等价来源是 CoreApplicationViewTitleBar 的
//     SystemOverlayLeftInset / SystemOverlayRightInset + LayoutMetricsChanged。
//   * 列 4 LeftHeaderPaddingColumn 由 UpdateLeftHeaderSpacing() 在 back/pane
//     可见性不同时切到 2（NegativeInset），否则 14。
//   * 列 8 是 Content（*），列 10 是 48 DIP MinDragRegion。
//   * UpdateHeight()：Content/LeftHeader/RightHeader 任一非空 → ExpandedHeight 48，
//     否则 CompactHeight 32。注意 Content 与 Title/Icon 是并存的独立列，
//     不是「Content 顶掉标题」。
//   * 角色画刷别名层 + 两个按钮 Style 由 SelfContainedNamedStyles 注册；语义画刷
//     复用 WinUI 2.8 平台 ThemeDictionaries（Default / Light / HighContrast）。
//
// UWP 专属降级（均在源码里有对应实现，不是猜的）：
//   * WinUI 3 用 InputNonClientPointerSource.SetRegionRects(Passthrough) 给可交互
//     控件打洞；UWP 没有该 API，改为把一条透明 DragStrip 注册为 Window.SetTitleBar
//     的目标，交互行是它的兄弟。传整个 TitleBar 会让全部子控件收不到指针输入。
//   * 按钮模板照 WinUI 3 内嵌 AnimatedIcon + 官方动画源；运行时 XAML 只允许把
//     AnimatedIcon.State 写在 AnimatedIcon 元素自身，因此另外订阅同一个
//     CommonStates 组，把状态名用 AnimatedIcon.SetState 写一次（状态机仍是 VSM）。
//   * 失活态：WinUI 3 用 InputActivationListener.InputActivationChanged，UWP 等价
//     为 CoreWindow.Activated；按 Deactivated 组把展示件置 0.5 并用 tertiary 前景。
using System;
using System.Collections.Generic;
using Windows.ApplicationModel.Core;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Markup;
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

    // TitleBar_themeresources.xaml 的尺寸常量。
    private const double CompactHeight = 32;
    private const double ExpandedHeight = 48;
    private const double LeftHeaderPadding = 14;
    private const double NegativeInsetPadding = 2;
    private const double MinDragRegionWidth = 48;
    private const double DeactivatedOpacity = 0.5;

    private readonly Border _dragStrip;
    private readonly Grid _root;
    private readonly ColumnDefinition _leftPaddingColumn;
    private readonly ColumnDefinition _leftHeaderPaddingColumn;
    private readonly ColumnDefinition _rightPaddingColumn;
    private readonly Button _backButton;
    private readonly Button _paneButton;
    private readonly Viewbox _iconHost;
    private readonly ContentPresenter _leftHost;
    private readonly Grid _contentGrid;
    private readonly ContentPresenter _userContentHost;
    private readonly TextBlock _titleText;
    private readonly TextBlock _subtitleText;
    private readonly ContentPresenter _rightHost;
    private bool _syncing;
    private bool _metricsSubscribed;
    private bool _activationSubscribed;
    private bool _deactivated;
    private CoreApplicationViewTitleBar? _captionTitleBar;
    private CoreWindow? _coreWindow;

    /// <summary>Initializes a new instance of the <see cref="TitleBar"/> class.</summary>
    public TitleBar()
    {
        TemplateSettings = new TitleBarTemplateSettings();
        // UpdateHeight() 的初值；首次 SyncVisuals 会按 Content/LeftHeader/RightHeader
        // 重新解析成 Compact(32) 或 Expanded(48)。
        Height = CompactHeight;

        // ── 12 列布局：与 TitleBar.xaml 的 Grid.ColumnDefinitions 逐列对应 ──
        _root = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        _leftPaddingColumn = new ColumnDefinition { Width = new GridLength(2) };
        _leftHeaderPaddingColumn = new ColumnDefinition { Width = new GridLength(LeftHeaderPadding) };
        _rightPaddingColumn = new ColumnDefinition { Width = new GridLength(0) };
        _root.ColumnDefinitions.Add(_leftPaddingColumn);                                    // 0 LeftPadding
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });     // 1 BackButton
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });     // 2 PaneToggleButton
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });     // 3 LeftHeader
        _root.ColumnDefinitions.Add(_leftHeaderPaddingColumn);                             // 4 LeftHeaderPadding
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });     // 5 Icon
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });     // 6 Title
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });     // 7 Subtitle
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // 8 Content
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });     // 9 RightHeader
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(MinDragRegionWidth) });   // 10 MinDragRegion
        _root.ColumnDefinitions.Add(_rightPaddingColumn);                                  // 11 RightPadding

        var backStyle = ResolveNamedStyle(
            global::Microsoft.UI.Reactor.Compat.SelfContainedNamedStyles.TitleBarBackButtonStyleKey);
        var paneStyle = ResolveNamedStyle(
            global::Microsoft.UI.Reactor.Compat.SelfContainedNamedStyles.TitleBarPaneButtonStyleKey);

        _backButton = new Button
        {
            Content = "\uE72B",
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = 16,
            Width = 40,
            Margin = new Thickness(2),
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Stretch,
            Visibility = Visibility.Collapsed,
            Style = backStyle,
        };
        ToolTipService.SetToolTip(_backButton, "Back");
        // 官方 TitleBar 这两个事件的载荷就是 null（WinRT 允许 object 为空）；
        // 订阅方只关心“发生了”，不读 args。
        _backButton.Click += (_, _) => BackRequested?.Invoke(this, null!);
        Grid.SetColumn(_backButton, 1);

        _paneButton = new Button
        {
            Content = "\uE700",
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = 16,
            Width = 40,
            Margin = new Thickness(2),
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Stretch,
            Visibility = Visibility.Collapsed,
            Style = paneStyle,
        };
        ToolTipService.SetToolTip(_paneButton, "Navigation");
        _paneButton.Click += (_, _) => PaneToggleRequested?.Invoke(this, null!);
        Grid.SetColumn(_paneButton, 2);

        // WinUI 3 用模板里的 VisualState.Setter 写 AnimatedIcon.State。UWP 的
        // XamlReader.Load 对 MUX 附加属性的属性路径解析不可靠，这里订阅同一个
        // CommonStates 组做等价写入，保证 hover / pressed 动画真的会播放。
        AttachAnimatedIconStateDriver(_backButton);
        AttachAnimatedIconStateDriver(_paneButton);

        // 被动展示件不参与命中：命中必须落回 DragStrip，否则在标题/图标上按住
        // 拖不动窗口。Content / LeftHeader / RightHeader 是可交互区域，不设 false。
        _leftHost = new ContentPresenter
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };
        Grid.SetColumn(_leftHost, 3);

        // PART_Icon：Viewbox，MaxWidth/Height 16，Margin 0,0,16,0。
        _iconHost = new Viewbox
        {
            MaxWidth = 16,
            MaxHeight = 16,
            Margin = new Thickness(0, 0, 16, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
        };
        Grid.SetColumn(_iconHost, 5);

        _titleText = new TextBlock
        {
            Margin = new Thickness(0, 0, 8, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
        };
        Grid.SetColumn(_titleText, 6);

        _subtitleText = new TextBlock
        {
            Margin = new Thickness(0, 0, 16, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
        };
        Grid.SetColumn(_subtitleText, 7);

        // PART_ContentPresenterGrid / PART_ContentPresenter：列 8，内容居中。
        _userContentHost = new ContentPresenter
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _contentGrid = new Grid { Visibility = Visibility.Collapsed };
        _contentGrid.Children.Add(_userContentHost);
        Grid.SetColumn(_contentGrid, 8);

        _rightHost = new ContentPresenter
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };
        Grid.SetColumn(_rightHost, 9);

        _root.Children.Add(_backButton);
        _root.Children.Add(_paneButton);
        _root.Children.Add(_leftHost);
        _root.Children.Add(_iconHost);
        _root.Children.Add(_titleText);
        _root.Children.Add(_subtitleText);
        _root.Children.Add(_contentGrid);
        _root.Children.Add(_rightHost);

        // DragStrip 是最底层的透明兄弟：全尺寸、有实际 Background 才参与命中测试。
        // 先加入，_root 后加入 —— Grid 的 Z 顺序即 Children 顺序（Canvas.ZIndex
        // 对 Grid 无效）。Window.SetTitleBar 只认这一条。
        _dragStrip = new Border
        {
            Background = new SolidColorBrush(global::Windows.UI.Colors.Transparent),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        Children.Add(_dragStrip);
        Children.Add(_root);

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        ActualThemeChanged += OnActualThemeChanged;

        ApplyThemeBrushes();
        UpdatePadding();
        SyncVisuals();
    }

    /// <summary>Gets or sets the custom content shown in place of the title text.</summary>
    public UIElement? Content
    {
        get => (UIElement?)GetValue(ContentProperty);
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
    public MuxControls.IconSource? IconSource
    {
        get => (MuxControls.IconSource?)GetValue(IconSourceProperty);
        set => SetValue(IconSourceProperty, value);
    }

    /// <summary>Gets or sets the content shown before the title.</summary>
    public UIElement? LeftHeader
    {
        get => (UIElement?)GetValue(LeftHeaderProperty);
        set => SetValue(LeftHeaderProperty, value);
    }

    /// <summary>Gets or sets the content shown at the trailing edge.</summary>
    public UIElement? RightHeader
    {
        get => (UIElement?)GetValue(RightHeaderProperty);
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

    /// <summary>
    /// The element to hand to <c>Window.SetTitleBar</c>. It is a transparent,
    /// non-interactive sibling behind <c>_root</c>, so buttons in the bar stay
    /// hit-testable while empty space still drags the window.
    /// </summary>
    public UIElement DragStrip => _dragStrip;

    /// <summary>Raised when the back button is invoked.</summary>
    public event global::Windows.Foundation.TypedEventHandler<TitleBar, object>? BackRequested;

    /// <summary>Raised when the pane-toggle button is invoked.</summary>
    public event global::Windows.Foundation.TypedEventHandler<TitleBar, object>? PaneToggleRequested;

    /// <summary>Gets the <c>IsDragRegion</c> attached value for an element.</summary>
    public static bool GetIsDragRegion(UIElement element) =>
        element is null ? true : (bool)element.GetValue(IsDragRegionProperty);

    /// <summary>Sets the <c>IsDragRegion</c> attached value for an element.</summary>
    public static void SetIsDragRegion(UIElement element, bool value) =>
        element?.SetValue(IsDragRegionProperty, value);

    /// <summary>
    /// Recomputes the non-client drag regions. UWP has no equivalent of WinUI 3's
    /// <c>InputNonClientPointerSource</c>, so it only refreshes the caption insets.
    /// </summary>
    public void RecomputeDragRegions() => UpdatePadding();

    private static void OnVisualChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        (d as TitleBar)?.SyncVisuals();

    /// <summary>
    /// 把 WinUI 3 模板里 <c>VisualState.Setter → AnimatedIcon.State</c> 这一步在
    /// C# 侧补上。UWP 运行时 XAML 只允许把该 MUX 附加属性写在 AnimatedIcon 元素
    /// 自身，Setter 的属性路径解析不可靠；这里不改状态机，只订阅同一个
    /// CommonStates 组，用平台公开的 <c>AnimatedIcon.SetState</c> 写同名状态
    /// （Normal / PointerOver / Pressed）。写同一值是幂等的，平台不会重播片段。
    /// </summary>
    private static void AttachAnimatedIconStateDriver(Button button)
    {
        var label = ToolTipService.GetToolTip(button)?.ToString() ?? "button";

        // 把驱动链路写进资源键，启动自检可以读到「图标是否找到 / VSM 组是否挂上 /
        // 状态回调是否触发」，而不是只靠肉眼看动画。
        static void Note(string label, string text)
        {
            try
            {
                var res = Application.Current?.Resources;
                if (res is null) return;
                const string key = "Reactor.TitleBar.AnimatedIconDriver";
                var prev = res.TryGetValue(key, out var v) ? v?.ToString() ?? "" : "";
                res[key] = prev + label + ":" + text + " ";
            }
            catch (Exception)
            {
                // 仅诊断。
            }
        }

        button.Loaded += (_, _) =>
        {
            try
            {
                var icon = FindAnimatedIcon(button);
                if (icon is null) { Note(label, "no-icon"); return; }

                global::Microsoft.UI.Xaml.Controls.AnimatedIcon.SetState(icon, "Normal");
                Note(label, "icon-ok");

                void Write(string state, string origin)
                {
                    try
                    {
                        global::Microsoft.UI.Xaml.Controls.AnimatedIcon.SetState(icon, state);
                        Note(label, origin + ":" + state);
                    }
                    catch (Exception)
                    {
                        // 动画不可用时不影响按钮本身。
                    }
                }

                var attached = false;
                if (VisualTreeHelper.GetChild(button, 0) is FrameworkElement templateRoot)
                {
                    foreach (var group in VisualStateManager.GetVisualStateGroups(templateRoot))
                    {
                        if (group.Name != "CommonStates") continue;
                        attached = true;
                        group.CurrentStateChanged += (_, e) =>
                        {
                            // 平台 Button 在 IsEnabled=false 时只允许停在 Disabled；
                            // 运行时 XAML 模板不自带这层约束，任何一次外部
                            // GoToState("Normal") 都会把 disabled 的图标前景还原成
                            // primary。按 WinUI 3 的平台行为在这里显式纠偏。
                            if (!button.IsEnabled && e.NewState?.Name != "Disabled")
                            {
                                VisualStateManager.GoToState(button, "Disabled", false);
                                Note(label, "disabled-guard");
                                return;
                            }
                            Write(e.NewState?.Name switch
                            {
                                "PointerOver" => "PointerOver",
                                "Pressed" => "Pressed",
                                _ => "Normal",
                            }, "vsm");
                        };
                        break;
                    }
                }
                Note(label, attached ? "vsm-attached" : "no-vsm-group");

                // 真实指针兜底：XamlReader.Load 出来的 VisualState.Setter 属性路径在
                // UWP 上不可靠，指针事件保证 hover / press 一定写同名状态。写同一值
                // 是幂等的，与 VSM 回调并存不会重播片段。
                button.PointerEntered += (_, _) => Write("PointerOver", "ptr");
                button.PointerPressed += (_, _) => Write("Pressed", "ptr");
                button.PointerReleased += (_, _) => Write("Normal", "ptr");
                button.PointerExited += (_, _) => Write("Normal", "ptr");
            }
            catch (Exception ex)
            {
                Note(label, "ERR:" + ex.GetType().Name);
            }
        };
    }

    private static global::Microsoft.UI.Xaml.Controls.AnimatedIcon? FindAnimatedIcon(DependencyObject node)
    {
        var count = VisualTreeHelper.GetChildrenCount(node);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is global::Microsoft.UI.Xaml.Controls.AnimatedIcon icon) return icon;
            var deeper = FindAnimatedIcon(child);
            if (deeper is not null) return deeper;
        }
        return null;
    }

    private static Style? ResolveNamedStyle(string key)
    {
        try
        {
            var resources = Application.Current?.Resources;
            if (resources is not null
                && resources.TryGetValue(key, out var value)
                && value is Style style)
                return style;
        }
        catch (Exception)
        {
            // 资源树尚未装配（设计器 / 极早期构造）：按钮走 C# 里设置的尺寸保底。
        }
        return null;
    }

    private static Brush? ThemeBrush(string key)
    {
        try
        {
            var resources = Application.Current?.Resources;
            if (resources is not null
                && resources.TryGetValue(key, out var value)
                && value is Brush brush)
                return brush;
        }
        catch (Exception)
        {
        }
        return null;
    }

    private static Brush FallbackForeground()
    {
        // 库级有效主题（窗口根 ActualTheme 优先）：应用内切主题时 Application.Current
        // .RequestedTheme 仍是启动值，照它取会把浅色标题文字永远取成白色。
        var isDark = Microsoft.UI.Reactor.Hosting.WindowTheme.IsDark;
        return new SolidColorBrush(isDark
            ? global::Windows.UI.Colors.White
            : global::Windows.UI.Colors.Black);
    }

    /// <summary>
    /// 按本控件的有效主题解析语义画刷。UWP 下 <c>Application.Resources.TryGetValue</c>
    /// 只按「应用主题」取一套（Gallery 是元素级 <c>RequestedTheme</c>，应用主题仍是 Dark），
    /// 直接用它会把标题文字永远取成 Dark 的白色。这里改走
    /// <see cref="Microsoft.UI.Reactor.Core.ThemeRef.Resolve(string, bool)"/>，用
    /// <see cref="FrameworkElement.ActualTheme"/> 作为主题；<see cref="ApplyThemeBrushes"/>
    /// 由 <c>ActualThemeChanged</c> 触发重跑，等价于 <c>{ThemeResource}</c> 的原生重求值。
    /// </summary>
    private Brush? ResolveThemeBrush(string key)
        => Microsoft.UI.Reactor.Core.ThemeRef.Resolve(key, ActualTheme == ElementTheme.Dark)
           ?? ThemeBrush(key);

    // (基准样式键, 前景画刷键, 目标类型) -> 内联 Style；null 表示该组合不可用。
    private static readonly Dictionary<(string, string, bool), Style?> s_foregroundStyles = new();

    /// <summary>
    /// 构造 <c>Foreground = {ThemeResource brushKey}</c> 的内联样式，叠在官方基准样式之上。
    /// UWP 适配：这是元素侧唯一的前景设置方式，替代「解析画刷实例再赋值」。
    /// </summary>
    private static Style? ForegroundStyle(string baseStyleKey, string brushKey, bool isTextBlock)
    {
        var cacheKey = (baseStyleKey, brushKey, isTextBlock);
        if (s_foregroundStyles.TryGetValue(cacheKey, out var cached)) return cached;

        var targetType = isTextBlock ? "TextBlock" : "Button";
        var hasBase = false;
        try
        {
            var resources = Application.Current?.Resources;
            hasBase = resources is not null
                && resources.TryGetValue(baseStyleKey, out var raw)
                && raw is Style;
        }
        catch (Exception)
        {
            hasBase = false;
        }

        // 按钮必须叠在官方样式上（模板与状态机都在基准样式里）；取不到基准样式时不构造，
        // 由调用方走保底路径。TextBlock 没有基准样式也能单独设前景。
        if (!isTextBlock && !hasBase)
        {
            s_foregroundStyles[cacheKey] = null;
            return null;
        }

        try
        {
            var basedOn = hasBase ? $" BasedOn='{{StaticResource {baseStyleKey}}}'" : string.Empty;
            var xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'"
                + $" TargetType='{targetType}'{basedOn}>"
                + $"<Setter Property='Foreground' Value='{{ThemeResource {brushKey}}}'/>"
                + "</Style>";
            var style = (Style)XamlReader.Load(xaml);
            s_foregroundStyles[cacheKey] = style;
            return style;
        }
        catch (Exception)
        {
            s_foregroundStyles[cacheKey] = null;
            return null;
        }
    }

    /// <summary>Apply the semantic brushes named by TitleBar_themeresources.xaml.</summary>
    /// <remarks>
    /// UWP 适配：前景不再写画刷实例（实例不会随元素主题自愈），改为
    /// <c>Foreground = {ThemeResource Xxx}</c> 的内联 <see cref="Style"/>，并用
    /// <c>BasedOn</c> 叠加原有的 <c>CaptionTextBlockStyle</c>。样式按
    /// (基准样式键, 画刷键) 缓存，<see cref="FrameworkElement.ActualThemeChanged"/>
    /// 只需重新赋值同一份 Style，颜色由原生 ThemeResource 重求值。
    /// </remarks>
    private void ApplyThemeBrushes()
    {
        _titleText.Style = ForegroundStyle("CaptionTextBlockStyle", "TextFillColorPrimaryBrush", isTextBlock: true)
            ?? _titleText.Style;
        _subtitleText.Style = ForegroundStyle("CaptionTextBlockStyle", "TextFillColorSecondaryBrush", isTextBlock: true)
            ?? _subtitleText.Style;

        if (_titleText.Style is null)
            _titleText.Foreground = ResolveThemeBrush("TextFillColorPrimaryBrush") ?? FallbackForeground();
        if (_subtitleText.Style is null)
            _subtitleText.Foreground = ResolveThemeBrush("TextFillColorSecondaryBrush") ?? FallbackForeground();

        ApplyActivationVisuals();
    }

    /// <summary>
    /// WinUI 3 <c>UpdatePadding()</c>：AppWindow.TitleBar.LeftInset / RightInset
    /// 写入列 0 / 11，RTL 交换。UWP 等价源是 CoreApplicationViewTitleBar 的
    /// SystemOverlay*Inset；LayoutMetricsChanged 比 WinUI 3 当前的 TODO 更及时。
    /// </summary>
    private void UpdatePadding()
    {
        double left = 2, right = 0;
        try
        {
            var caption = CoreApplication.GetCurrentView()?.TitleBar;
            if (caption is not null)
            {
                left = caption.SystemOverlayLeftInset;
                right = caption.SystemOverlayRightInset;
            }
        }
        catch (Exception)
        {
            // 非 UI 线程 / 视图尚未就绪：保留模板默认值。
        }

        if (FlowDirection == global::Windows.UI.Xaml.FlowDirection.RightToLeft)
            (left, right) = (right, left);

        _leftPaddingColumn.Width = new GridLength(left);
        _rightPaddingColumn.Width = new GridLength(right);
        PublishLayoutReport();
    }

    /// <summary>
    /// 把最终生效的 12 列布局参数发布到应用资源，供启动自检读取（不写文件、
    /// 不侵入样例代码）。列数、高度、左右 caption 预留宽度都能据此判断有没有
    /// 真的对齐 WinUI 3，而不是只看「样式加载成功」。
    /// </summary>
    private void PublishLayoutReport()
    {
        try
        {
            if (Application.Current?.Resources is { } resources)
                resources["Reactor.TitleBar.Layout"] =
                    $"cols={_root.ColumnDefinitions.Count} height={Height} " +
                    $"leftPad={_leftPaddingColumn.Width.Value} rightPad={_rightPaddingColumn.Width.Value} " +
                    $"leftHeaderPad={_leftHeaderPaddingColumn.Width.Value} " +
                    $"content={_contentGrid.Visibility == Visibility.Visible} " +
                    $"title={_titleText.Visibility == Visibility.Visible} " +
                    $"backStyle={_backButton.Style is not null} paneStyle={_paneButton.Style is not null}";
        }
        catch (Exception)
        {
        }
    }

    /// <summary>
    /// WinUI 3 <c>UpdateHeight()</c>：有 Content/LeftHeader/RightHeader 就走
    /// ExpandedHeight，否则 CompactHeight。
    /// </summary>
    private void UpdateHeight() =>
        Height = Content is not null || LeftHeader is not null || RightHeader is not null
            ? ExpandedHeight
            : CompactHeight;

    /// <summary>WinUI 3 <c>UpdateLeftHeaderSpacing()</c>。</summary>
    private void UpdateLeftHeaderSpacing() =>
        _leftHeaderPaddingColumn.Width = new GridLength(
            IsBackButtonVisible == IsPaneToggleButtonVisible
                ? LeftHeaderPadding
                : NegativeInsetPadding);

    /// <summary>
    /// WinUI 3 的 Deactivated VisualState 组：展示件降到
    /// TitleBarDeactivatedOpacity=0.5，按钮前景换成 tertiary。UWP 没有
    /// InputActivationListener，用 CoreWindow.Activated 驱动同一组状态。
    /// </summary>
    private void ApplyActivationVisuals()
    {
        var opacity = _deactivated ? DeactivatedOpacity : 1.0;
        _titleText.Opacity = opacity;
        _subtitleText.Opacity = opacity;
        _iconHost.Opacity = opacity;
        _leftHost.Opacity = opacity;
        _userContentHost.Opacity = opacity;
        _rightHost.Opacity = opacity;

        // WinUI 3 TitleBar.cpp:208 的 OnInputActivationChanged 只在
        // IsBackButtonVisible && IsBackButtonEnabled 时才切 BackButtonDeactivated
        // 状态。disabled 的返回按钮前景由它自己的 CommonStates/Disabled 负责，
        // 不能被失活态的 tertiary 覆盖（否则灰色 disabled 又会被抬亮）。
        var backBrush = _deactivated && IsBackButtonVisible && _backButton.IsEnabled
            ? "TextFillColorTertiaryBrush" : "TextFillColorPrimaryBrush";
        var paneBrush = _deactivated && IsPaneToggleButtonVisible
            ? "TextFillColorTertiaryBrush" : "TextFillColorPrimaryBrush";

        // 元素侧走 {ThemeResource} 绑定（内联 Style），不再赋值画刷实例；
        // 主题切换时 ThemeResource 自行重求值。
        var backStyle = ForegroundStyle(
            Microsoft.UI.Reactor.Compat.SelfContainedNamedStyles.TitleBarBackButtonStyleKey,
            backBrush, isTextBlock: false);
        var paneStyle = ForegroundStyle(
            Microsoft.UI.Reactor.Compat.SelfContainedNamedStyles.TitleBarPaneButtonStyleKey,
            paneBrush, isTextBlock: false);

        if (backStyle is not null) _backButton.Style = backStyle;
        else _backButton.Foreground = ResolveThemeBrush(backBrush) ?? FallbackForeground();

        if (paneStyle is not null) _paneButton.Style = paneStyle;
        else _paneButton.Foreground = ResolveThemeBrush(paneBrush) ?? FallbackForeground();
    }

    private void SyncVisuals()
    {
        if (_syncing || _root is null) return;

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

            // WinUI 3：Content 在独立的列 8，不顶掉 Icon / Title / Subtitle。
            _userContentHost.Content = Content;
            _contentGrid.Visibility = Content is null ? Visibility.Collapsed : Visibility.Visible;

            _titleText.Text = Title ?? string.Empty;
            _titleText.Visibility = string.IsNullOrEmpty(Title) ? Visibility.Collapsed : Visibility.Visible;
            _subtitleText.Text = Subtitle ?? string.Empty;
            _subtitleText.Visibility = string.IsNullOrEmpty(Subtitle) ? Visibility.Collapsed : Visibility.Visible;

            var icon = IconSource is null ? null : IconSource.CreateIconElement();
            _iconHost.Child = icon;
            _iconHost.Visibility = icon is null ? Visibility.Collapsed : Visibility.Visible;
            TemplateSettings.IconElement = icon;

            UpdateHeight();
            UpdateLeftHeaderSpacing();
            ApplyActivationVisuals();
            PublishLayoutReport();
        }
        finally
        {
            _syncing = false;
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        SubscribeCaptionMetrics();
        SubscribeActivation();
        UpdatePadding();
        ApplyThemeBrushes();
        SyncVisuals();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_metricsSubscribed && _captionTitleBar is not null)
        {
            try { _captionTitleBar.LayoutMetricsChanged -= OnCaptionMetricsChanged; }
            catch (Exception) { }
            _metricsSubscribed = false;
        }

        if (_activationSubscribed && _coreWindow is not null)
        {
            try { _coreWindow.Activated -= OnWindowActivated; }
            catch (Exception) { }
            _activationSubscribed = false;
        }
    }

    private void SubscribeCaptionMetrics()
    {
        if (_metricsSubscribed) return;
        try
        {
            var caption = CoreApplication.GetCurrentView()?.TitleBar;
            if (caption is null) return;
            caption.LayoutMetricsChanged += OnCaptionMetricsChanged;
            _captionTitleBar = caption;
            _metricsSubscribed = true;
        }
        catch (Exception)
        {
        }
    }

    private void SubscribeActivation()
    {
        if (_activationSubscribed) return;
        try
        {
            var core = Window.Current?.CoreWindow;
            if (core is null) return;
            core.Activated += OnWindowActivated;
            _coreWindow = core;
            _activationSubscribed = true;
        }
        catch (Exception)
        {
        }
    }

    private void OnCaptionMetricsChanged(CoreApplicationViewTitleBar sender, object args) =>
        UpdatePadding();

    private void OnWindowActivated(CoreWindow sender, WindowActivatedEventArgs args)
    {
        bool deactivated = args.WindowActivationState == CoreWindowActivationState.Deactivated;
        if (deactivated == _deactivated) return;
        _deactivated = deactivated;
        ApplyActivationVisuals();
    }

    private void OnActualThemeChanged(FrameworkElement sender, object args) => ApplyThemeBrushes();
}

/// <summary>
/// Self-contained re-implementation of the WinUI 3 <c>TitleBarTemplateSettings</c>.
/// </summary>
public sealed class TitleBarTemplateSettings : DependencyObject
{
    private IconElement? _iconElement;

    /// <summary>Gets the icon element currently rendered by the title bar.</summary>
    public IconElement? IconElement
    {
        get => _iconElement;
        internal set => _iconElement = value;
    }
}
