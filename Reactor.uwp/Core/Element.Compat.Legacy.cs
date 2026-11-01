// ═══════════════════════════════════════════════════════════════════
//  P1 垫片：旧本地 Elements API → 上游新 Element API 的兼容层。
//
//  resync（上游 74791562）把元素定义整体换成上游版：旧 Elements/*.cs 的
//  sealed record 被 Core/Element.cs 的 partial record 取代，一批旧成员
//  （Content/StackDepth/BadgeText/…）在新版上不存在或改名。Internal/Handlers.*
//  是现役层（LegacyV1Bridge 自注册），仍调用旧成员。本文件以 partial 扩展
//  的形式把旧成员逐一补回（声明逐字取自 7f74e90^ 版旧文件），**不修改上游
//  Element 语义**：纯新增成员；少数改名项用别名转调（Content↔ContentElement）。
//  上游 resync 重新落盘 Element.cs 时本文件无需改动（partial 天然兼容）。
// ═══════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Media;
using MuxControls = Microsoft.UI.Xaml.Controls;
using WuOrientation = Windows.UI.Xaml.Controls.Orientation;

namespace Microsoft.UI.Reactor.Core;

public partial record AutoSuggestBoxElement
{
    public bool UpdateTextOnSelect { get; init; } = true;
}

public partial record BreadcrumbBarElement
{
    public double? ItemFontSize { get; init; }
    public string? ItemStyleKey { get; init; }
}

public partial record ButtonElement
{
    public Element? Content { get => ContentElement; init => ContentElement = value; }
}

public partial record CalendarViewElement
{
    public bool IsTodayHighlighted { get; init; } = true;
}

public partial record ColorPickerElement
{
    public MuxControls.ColorSpectrumShape Shape { get; init; } = MuxControls.ColorSpectrumShape.Box;
    public bool IsAlphaSliderVisible { get; init; } = true;
    public MuxControls.ColorSpectrumComponents Components { get; init; } = MuxControls.ColorSpectrumComponents.HueSaturation;
}

public partial record ComboBoxElement
{
    public bool IsTextSearchEnabled { get; init; } = true;
}

public partial record CommandBarElement
{
    public CommandBarOverflowButtonVisibility OverflowButtonVisibility { get; init; }
    public bool IsSticky { get; init; }
    // 旧名转调：上游把这两个收成主位参数 PrimaryCommands/SecondaryCommands（旧
    // Handlers.Shell 调 .Primary/.Secondary）。别名让两代调用点共存。
    public AppBarItemBase[]? Primary { get => PrimaryCommands; init => PrimaryCommands = value; }
    public AppBarItemBase[]? Secondary { get => SecondaryCommands; init => SecondaryCommands = value; }
}

public partial record CommandBarFlyoutElement
{
    public bool AlwaysExpanded { get; init; }
    // 旧名转调（同 CommandBarElement）。
    public AppBarItemBase[]? Primary { get => PrimaryCommands; init => PrimaryCommands = value; }
    public AppBarItemBase[]? Secondary { get => SecondaryCommands; init => SecondaryCommands = value; }
}

public partial record DatePickerElement
{
    public string? CalendarIdentifier { get; init; }
}

public partial record DropDownButtonElement
{
    public Element? Content { get; init; }
}

public partial record EllipseElement
{
    public Stretch? Stretch { get; init; }
}

public partial record ExpanderElement
{
    public Element? HeaderIcon { get; init; }
}

public partial record FlyoutElement
{
    public Element? Content { get; init; }
}

public partial record FrameElement
{
    public Action<FrameNavState>? OnNavigatedState { get; init; }
    public Element? Content { get; init; }
    public int StackDepth { get; init; } = -1;

    /// <summary>页面切换过渡，默认 <see cref="PageTransition.Entrance"/>。</summary>
    public PageTransition Transition { get; init; } = PageTransition.Entrance;
}

public partial record HyperlinkButtonElement
{
    public string? Label { get => Content; init => Content = value ?? string.Empty; }
}

public partial record InfoBadgeElement
{
    public string BadgeStyle { get; init; } = "Informational";
}

public partial record InfoBarElement
{
    public bool IsIconVisible { get; init; } = true;
}

public partial record ListBoxElement
{
    public SelectionMode SelectionMode { get; init; } = SelectionMode.Single;
}

public partial record NavigationViewElement
{
    public Action<int>? OnItemInvokedIndex { get; init; }
    public Action<int>? OnSelectedIndexChanged { get; init; }
    public int SelectedIndex { get; init; }
}

public partial record NumberBoxElement
{
    public double? Max { get; init; }
    public double? Min { get; init; }
    public bool? IsWrapEnabled { get; init; }
    public MuxControls.NumberBoxSpinButtonPlacementMode? SpinButtonPlacementMode { get; init; }
    public int? DecimalPlaces { get; init; }
}

public partial record ParallaxViewElement
{
    public bool IsVerticalShiftClamped { get; init; } = true;
    public bool IsHorizontalShiftClamped { get; init; } = true;
    public Windows.UI.Xaml.Controls.ParallaxSourceOffsetKind VerticalSourceOffsetKind { get; init; }
    public double MaxHorizontalShiftRatio { get; init; } = 1.0;
    public Windows.UI.Xaml.Controls.ParallaxSourceOffsetKind HorizontalSourceOffsetKind { get; init; }
    public int? SourceIndex { get; init; }
    public double MaxVerticalShiftRatio { get; init; } = 1.0;
}

public partial record PasswordBoxElement
{
    public Optional<string> Value { get => Password; init => Password = value; }
    public bool? IsPasswordRevealButtonEnabled { get; init; }
    public Action<string>? OnChanged { get => OnPasswordChanged; init => OnPasswordChanged = value; }
}

public partial record PersonPictureElement
{
    public string? BadgeText { get; init; }
    public string? BadgeImageSource { get; init; }
    public string? BadgeGlyph { get; init; }
    public bool PreferSmallImage { get; init; }
}

public partial record PipsPagerElement
{
    public WuOrientation Orientation { get; init; } = WuOrientation.Horizontal;
}

public partial record PopupElement
{
    public Action<bool>? OnIsOpenChanged { get; init; }
    public Windows.UI.Xaml.Controls.Primitives.PopupPlacementMode? DesiredPlacement { get; init; }
    public int? TargetIndex { get; init; }
    public bool? ShouldConstrainToRootBounds { get; init; }
}

public partial record RectangleElement
{
    public Stretch? Stretch { get; init; }
}

public partial record RefreshContainerElement
{
    public Element? Child { get => Content; init => Content = value!; }
}

public partial record RepeatButtonElement
{
    public Element? Content { get; init; }
}

public partial record RichEditBoxElement
{
    public string? InitialText { get; init; }
}

public partial record ScrollViewerElement
{
    public ZoomMode Zoom { get; init; } = ZoomMode.Disabled;
    public ScrollMode VerticalScroll { get; init; } = ScrollMode.Enabled;
    public ScrollMode HorizontalScroll { get; init; } = ScrollMode.Enabled;
    public HorizontalAlignment HorizontalContent { get; init; } = HorizontalAlignment.Left;
    public ScrollBarVisibility VerticalScrollBar { get; init; } = ScrollBarVisibility.Auto;
    public ScrollBarVisibility HorizontalScrollBar { get; init; } = ScrollBarVisibility.Disabled;
}

public partial record SemanticZoomElement
{
    public bool IsZoomOutButtonEnabled { get; init; } = true;
    public bool CanChangeViews { get; init; } = true;
    public Action<bool>? OnIsZoomedInViewActiveChanged { get; init; }
    public bool? IsZoomedInViewActive { get; init; }
}

public partial record SliderElement
{
    public bool IsDirectionReversed { get; init; }
}

public partial record SplitButtonElement
{
    public Element? Content { get; init; }
}

public partial record SplitViewElement
{
    public SplitViewPanePlacement PanePlacement { get; init; } = SplitViewPanePlacement.Left;
}

public partial record SwipeControlElement
{
    public SwipeItemsData? Left { get; init; }
    public SwipeItemsData? Right { get; init; }
    public SwipeItemsData? Bottom { get; init; }
    public SwipeItemsData? Top { get; init; }
}

public partial record TabViewElement
{
    public Element? Content { get; init; }
    public Action? OnAddTabClick { get; init; }
}

public partial record TeachingTipElement
{
    public Action<bool>? OnIsOpenChanged { get; init; }
    public string? ActionButtonText { get; init; }
    public Action? OnCloseButtonClick { get; init; }
    public int? TargetIndex { get; init; }
    public string? CloseButtonText { get; init; }
    public Element? Child { get; init; }
    public bool IsLightDismissEnabled { get; init; } = true;
}

public partial record ToggleButtonElement
{
    public Element? Content { get; init; }
}

public partial record ToggleSplitButtonElement
{
    public Action? OnClick { get; init; }
    public Element? Content { get; init; }
}

public partial record TreeViewElement
{
    public Action<string?>? OnNodeCollapsed { get; init; }
    public Action<string?>? OnNodeExpanding { get; init; }
}

public partial record ElementModifiers
{
    public bool? AllowFocusOnInteraction { get; init; }
    public string? AutomationAcceleratorKey { get; init; }
    public AccessibilityView? AutomationAccessibilityView { get; init; }
    public string? AutomationFullDescription { get; init; }
    public string? AutomationHelpText { get; init; }
    public string? AutomationItemStatus { get; init; }
    public string? AutomationItemType { get; init; }
    public int? AutomationLevel { get; init; }
    public AutomationLiveSetting? AutomationLiveSetting { get; init; }
    public int? AutomationPositionInSet { get; init; }
    public int? AutomationSizeOfSet { get; init; }
    public Microsoft.UI.Reactor.Core.CanvasAttached? Canvas { get; init; }
    public Element? ContextMenu { get; init; }
    public Microsoft.UI.Reactor.Core.FlexAttached? Flex { get; init; }
    public bool? FocusOnMount { get; init; }
    public int? FocusToken { get; init; }
    public Microsoft.UI.Reactor.Core.GridAttached? Grid { get; init; }
    public bool? IsRequiredForForm { get; init; }
    public IReadOnlyList<KeyboardAcceleratorSpec>? KeyboardAccelerators { get; init; }
    public Microsoft.UI.Reactor.Core.RelativeAttached? Relative { get; init; }
    public Element? SelectionFlyout { get; init; }
    public Shadow? Shadow { get; init; }
    public string? StyleKey { get; init; }
    public KeyboardNavigationMode? TabFocusNavigation { get; init; }
    public Element? ToolTipContent { get; init; }
    public string? Uid { get; init; }
    public Microsoft.UI.Reactor.Core.WrapSpanAttached? WrapSpan { get; init; }
}

/// <summary>旧本地 WrapSpan 附着数据（resync 丢失，从 7f74e90^ 搬回）。</summary>
public record WrapSpanAttached(int RowSpan = 1, int ColumnSpan = 1);

public partial record TitleBarElement
{
    // 上游 TitleBarElement 带 internal Setters 数组（ShallowEquals :936 比较用）。
    // UWP 移植摘除 V1 描述符路径时丢了这个成员——以空数组补回（纯新增，不改语义；
    // UWP 承载走 Handlers.TitleBar 的 TitleBarHandler，Setters 恒为空数组）。
    internal Action<global::Windows.UI.Xaml.UIElement>[] Setters { get; init; } = [];
}

