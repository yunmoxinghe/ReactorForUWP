// Fork-only element types extracted from the pre-resync Elements/ tree
// during the namespace resync (Microsoft.UI.Xaml -> Windows.UI.Xaml).
// These types are NOT produced by the wrapper generator and have no
// counterpart in Core/Element.cs, so they live in their own file.

using System;
using System.Collections.Generic;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Microsoft.UI.Xaml.Controls;
using WinUI = Windows.UI.Xaml.Controls;
using MuxControls = Microsoft.UI.Xaml.Controls;
using WinPrim = Windows.UI.Xaml.Controls.Primitives;
using WinShapes = Windows.UI.Xaml.Shapes;

namespace Microsoft.UI.Reactor.Core;


/// <summary>CommunityToolkit 的 SettingsCard：一行设置项（头 + 描述 + 图标 + 内容）。</summary>
public sealed record SettingsCardElement(
    string? Header = null,
    Element? Content = null) : Element
{
    public string? Description { get; init; }
    public Element? HeaderIcon { get; init; }
    public SettingsCardContentAlignment ContentAlignment { get; init; }
    public bool IsEnabled { get; init; } = true;
    public Action? OnClick { get; init; }

    static SettingsCardElement()
    {
        _ = global::Microsoft.UI.Reactor.Core.V1Protocol.Reg<
            SettingsCardElement,
            CommunityToolkit.WinUI.Controls.SettingsCard,
            global::Reactor.Uwp.Internal.SettingsCardV1Handler>.Done;
    }

    /// <summary>
    /// 显式指定 Toolkit 那一侧的 <c>IsClickEnabled</c>；<c>null</c>（默认）= 由
    /// <see cref="OnClick"/> 推：<b>给了点击回调就算要点</b>。
    /// </summary>
    /// <remarks>
    /// 官方那侧没有这个三态——它的工厂是控件依赖属性的直包装，
    /// <c>isClickEnabled</c> 的默认就是控件自己的 <c>false</c>，
    /// 于是"只给 onClick 不给 isClickEnabled"在官方那一侧点了没反应。
    /// 我们把它做成可覆盖的推定值，理由与代价都写在
    /// <c>Factories.SettingsCard</c> 的注释与 <c>docs/official-parity.md</c> 的
    /// "有意偏离"一节（不在这儿重复，两处口径必须一起改才有意义）。
    /// </remarks>
    public bool? IsClickEnabled { get; init; }
}


/// <summary>
/// CommunityToolkit 的 SettingsExpander：可展开的设置卡片，
/// <see cref="Items"/> 里的每一项成为展开区里的一张 SettingsCard。
/// </summary>
public sealed record SettingsExpanderElement(
    string? Header = null,
    Element? Content = null,
    IReadOnlyList<Element?>? Items = null) : Element
{
    public string? Description { get; init; }
    public Element? HeaderIcon { get; init; }
    public bool IsExpanded { get; init; }
    public SettingsCardContentAlignment ContentAlignment { get; init; }

    static SettingsExpanderElement()
    {
        _ = global::Microsoft.UI.Reactor.Core.V1Protocol.Reg<
            SettingsExpanderElement,
            CommunityToolkit.WinUI.Controls.SettingsExpander,
            global::Reactor.Uwp.Internal.SettingsExpanderV1Handler>.Done;
    }
}


// ════════════════════════════════════════════════════════════════════
//  CommunityToolkit 设置卡片（WinUI 设置页的事实标准容器）
// ════════════════════════════════════════════════════════════════════

/// <summary>SettingsCard 的内容对齐方式（对应 Toolkit 的 ContentAlignment）。</summary>
public enum SettingsCardContentAlignment
{
    /// <summary>内容靠右（默认，适合 ComboBox / ToggleSwitch 这类窄控件）。</summary>
    Right = 0,

    /// <summary>内容靠左撑开（适合 RadioButtons 这类需要横向空间的控件）。</summary>
    Left = 1,

    /// <summary>内容竖排到卡片下方。</summary>
    Vertical = 2,
}


// ════════════════════════════════════════════════════════════════════
//  页面容器
// ════════════════════════════════════════════════════════════════════

/// <summary>
/// 虚拟化列表：只为可视区域（含上下缓冲）创建真实控件，滚出视野即卸载。
/// </summary>
/// <remarks>
/// <b>为什么不用官方那条路</b>：官方 Reactor 用
/// <c>ItemsRepeater</c> + 自定义 <c>IElementFactory</c>。但 WinUI <b>2</b> 的 C# 投影把
/// <c>IElementFactory</c> 标记为 internal（编译期 CS0122），UWP 侧无法自行实现，
/// 而 ItemsRepeater 的自定义工厂又必须走这个接口。所以在 UWP 上改为自建虚拟化：
/// ScrollViewer + Canvas 占位 + 按滚动位置挂载/卸载视窗内的项。
/// <para>
/// <b>约束</b>：项等高（<see cref="ItemHeight"/>）。这是 Canvas 定位方案能做对的前提，
/// 也是设置页/日志/列表这类长列表的常见形态；不等高的场景仍用
/// <see cref="ListViewElement"/>（非虚拟化）。
/// </para>
/// </remarks>
public sealed record VirtualizingListElement(
    IReadOnlyList<object?> Items,
    Func<object?, int, Element> ItemTemplate,
    double ItemHeight) : Element
{
    // V1 self-registration: bridge the legacy VirtualizingListHandler into the V1
    // ControlRegistry so the reconciler can resolve this element. Mirrors the
    // generated-descriptor pattern (static cctor → Reg<,,>.Done); the gallery's
    // VirtualizingList(...) factory touches this type, which fires the cctor and
    // registers the handler before the element is mounted.
    static VirtualizingListElement()
    {
        _ = global::Microsoft.UI.Reactor.Core.V1Protocol.Reg<
            VirtualizingListElement,
            Windows.UI.Xaml.Controls.ScrollViewer,
            global::Reactor.Uwp.Internal.VirtualizingListV1Handler>.Done;
    }

    /// <summary>容器高度。null = 撑满父容器（不设 Height）。</summary>
    public double? Height { get; init; }

    /// <summary>视窗外额外渲染的项数（上下各 <c>Buffer</c> 项），用于减少快速滚动时的白块。</summary>
    public int Buffer { get; init; } = 4;

    /// <summary>
    /// 项的稳定身份（React identity）。null = 退化为用下标当身份。
    /// </summary>
    /// <remarks>
    /// 下标天生不稳定：在头部插入一项，后面所有项的下标全部 +1，而它们的身份并没变。
    /// 给了选择器之后，插入/删除只挪位置，已挂载的控件继续复用、内容走 Patch。
    /// 选择器返回 null 的项按退化处理；同一批里出现重复 key 时，这几项退化为下标身份。
    /// </remarks>
    public Func<object?, object?>? ItemKey { get; init; }
}


/// <summary>
/// 不等大小换行网格（对应 <see cref="VariableSizedWrapGrid"/>）：
/// 按 <c>ItemWidth</c> / <c>ItemHeight</c> 排格子，单个子项可以跨行跨列。
/// </summary>
public sealed record VariableSizedWrapGridElement(IReadOnlyList<Element?> Children) : Element
{
    static VariableSizedWrapGridElement()
    {
        _ = global::Microsoft.UI.Reactor.Core.V1Protocol.Reg<
            global::Microsoft.UI.Reactor.Core.VariableSizedWrapGridElement, Windows.UI.Xaml.Controls.VariableSizedWrapGrid, global::Reactor.Uwp.Internal.VariableSizedWrapGridV1Handler>.Done;
    }

    /// <summary>排布方向（决定先填满行还是先填满列）。</summary>
    public Orientation? Orientation { get; init; }

    public double? ItemWidth { get; init; }

    public double? ItemHeight { get; init; }

    /// <summary>另一条轴上最多排几格。</summary>
    public int? MaximumRowsOrColumns { get; init; }
}


/// <summary>位图图标（模板里关于页用它在 SettingsExpander 头显示应用图标）。</summary>
public sealed record BitmapIconElement(string UriSource) : Element
{
    static BitmapIconElement()
    {
        _ = global::Microsoft.UI.Reactor.Core.V1Protocol.Reg<
            global::Microsoft.UI.Reactor.Core.BitmapIconElement, Windows.UI.Xaml.Controls.BitmapIcon, global::Reactor.Uwp.Internal.BitmapIconV1Handler>.Done;
    }

    public bool ShowAsMonochrome { get; init; } = true;
    public double? Width { get; init; }
    public double? Height { get; init; }
}


/// <summary>
/// 位图图标（<c>ImageIcon</c>，WinUI 2）：一张图当图标，<b>保留原图颜色</b>。
/// </summary>
/// <remarks>
/// <b>与 <see cref="BitmapIconElement"/> 的分工不是"两种写法"，是官方两个不同的类型。</b>
/// <list type="bullet">
///   <item><c>BitmapIcon</c>（UWP 原生）：按原图 1:1 画、<c>ShowAsMonochrome</c>
///         打开时按前景色<b>着色</b>——适合"必须跟着主题变色的单色图标"。</item>
///   <item><c>ImageIcon</c>（WinUI 2）：内部是一个 <c>Image</c>，<b>按尺寸缩放</b>、
///         画原图颜色，不做单色化——适合"本来就是彩色的图"（应用图标、头像）。</item>
/// </list>
/// 落到收 <c>IconSource</c> 的槽位（<c>SwipeItem.Icon</c> /
/// <c>TabViewItem.IconSource</c>）时翻成 <c>ImageIconSource</c>。
/// <para>
/// 这里<b>不暴露 <c>Width</c> / <c>Height</c></b>：尺寸交给宿主的布局与
/// <c>.Width()</c> / <c>.Height()</c> 修饰器，别在图标类型上再开一套旋钮——
/// 两套入口会让"图标多大"有两个答案。
/// </para>
/// </remarks>
public sealed record ImageIconElement(string UriSource) : Element {
    static ImageIconElement()
    {
        _ = global::Microsoft.UI.Reactor.Core.V1Protocol.Reg<
            global::Microsoft.UI.Reactor.Core.ImageIconElement, Microsoft.UI.Xaml.Controls.ImageIcon, global::Reactor.Uwp.Internal.ImageIconV1Handler>.Done;
    }
}



/// <summary>字体图标（Segoe Fluent Icons 的 glyph，如 <c>"\uE80F"</c>）。</summary>
/// <remarks>
/// 官方 Reactor 用 <c>FontIconData</c> 描述图标，再由宿主决定落到哪个属性；
/// 这里直接对应 <see cref="FontIcon"/> 控件，既能当 NavigationViewItem.Icon 用，
/// 也能当作普通内容（IconElement 继承自 FrameworkElement）。
/// </remarks>
public sealed record FontIconElement(string Glyph) : Element
{
    public string? FontFamily { get; init; }
    public double? FontSize { get; init; }

    static FontIconElement()
    {
        _ = global::Microsoft.UI.Reactor.Core.V1Protocol.Reg<
            FontIconElement,
            Windows.UI.Xaml.Controls.FontIcon,
            global::Reactor.Uwp.Internal.FontIconV1Handler>.Done;
    }
}


/// <summary>
/// 评分控件，对应 WinUI 2 的 <c>Microsoft.UI.Xaml.Controls.RatingControl</c>。
/// </summary>
/// <remarks>
/// <b>受控与非受控的分界线和别处一样是那个 <see cref="Optional{T}"/></b>：
/// 给了值 + 给了回调就是受控（值由 state 回写），只给值就是种子值。
/// 官方的 <c>ValueChanged</c> 在拖动过程中会连续抛，与 <c>Slider</c> 同形，
/// 所以回调里别做重活。
/// <para>
/// <c>IsReadOnly</c> 那一档（"只展示不让改"）是官方控件的属性，不是把回调
/// 摘掉能顶替的：摘掉回调之后控件照样能点，只是点了没人理——用户看到的是
/// "点了没反应"，而不是"这是只读的"。
/// </para>
/// </remarks>
public sealed record RatingElement(
    Optional<double> Value = default,
    Action<double>? OnValueChanged = null) : Element
{
    static RatingElement()
    {
        _ = global::Microsoft.UI.Reactor.Core.V1Protocol.Reg<
            global::Microsoft.UI.Reactor.Core.RatingElement, Microsoft.UI.Xaml.Controls.RatingControl, global::Reactor.Uwp.Internal.RatingV1Handler>.Done;
    }

    /// <summary>一共几颗星（XAML 的 <c>MaxRating</c>，官方默认 5）。</summary>
    public int MaxRating { get; init; } = 5;

    /// <summary>只读（XAML 的 <c>IsReadOnly</c>）：可展示、不可改。</summary>
    public bool IsReadOnly { get; init; }

    /// <summary>允许再点一次把值清成 0（XAML 的 <c>IsClearEnabled</c>）。</summary>
    public bool IsClearEnabled { get; init; }

    /// <summary>右侧那行说明文字（<c>Caption</c>，如"3.5 分 / 128 人评价"）。</summary>
    public string? Caption { get; init; }

    /// <summary>
    /// 底衬那一层"浅色星"的位置（XAML 的 <c>PlaceholderValue</c>）。
    /// </summary>
    /// <remarks>
    /// 官方默认 <c>-1</c>，含义是"跟着 <c>Value</c> 走"——所以本元素上用
    /// <b>null 表示不写</b>，而不是把 <c>-1</c> 抄成默认值：写了 <c>-1</c> 与不写
    /// 在官方那里是同一件事，但"不写"不会把控件自己的默认顶掉。
    /// 真正要"底衬比当前值更满"（官方 Gallery 的对比演示）时才给它，例如
    /// <c>Value = 3</c> 配 <c>PlaceholderValue = 5</c>：看到 3 颗实心星压在 5 颗浅色星上。
    /// </remarks>
    public double? PlaceholderValue { get; init; }
}


/// <summary>
/// 双窗格视图（对应 WinUI 2 的 <see cref="MuxControls.TwoPaneView"/>）：
/// 两块内容按可用宽度（或高度）决定<b>并排</b>还是<b>只留一块</b>。
/// </summary>
/// <remarks>
/// <para>
/// <b>两个槽位，不是一个。</b><c>Pane1</c> / <c>Pane2</c> 是官方控件上的两个独立
/// 属性（与 <see cref="SplitViewElement"/> 的 <c>Pane</c> / <c>Content</c> 同形）。
/// 哪一块留下由 <c>PanePriority</c> 与两个 <c>…ModeConfiguration</c> 决定，
/// <b>不是由我们决定</b>——把不想要的那一块留空等于放弃双窗格。
/// </para>
/// <para>
/// <b><c>Mode</c> 只出不进。</b>官方的 <c>TwoPaneView.Mode</c> 是<b>只读</b>属性
/// （由可用尺寸算出来），唯一的出口是 <c>ModeChanged</c>。所以元素上没有
/// "当前模式"这个可写字段——这与 <c>NavigationView.IsPaneOpen</c> 那条"拿不到
/// 回执就不装成受控"是同一条规矩的另一半：<b>压根不可写的属性更不能装</b>。
/// </para>
/// <para>
/// <c>ToggleActiveView()</c> 之类的命令式方法不暴露，理由与
/// <see cref="RefreshContainerElement"/> 那边一致：声明式树里没有拿控件句柄的地方。
/// </para>
/// </remarks>
public sealed record TwoPaneViewElement(Element? Pane1 = null, Element? Pane2 = null) : Element
{
    static TwoPaneViewElement()
    {
        _ = global::Microsoft.UI.Reactor.Core.V1Protocol.Reg<
            global::Microsoft.UI.Reactor.Core.TwoPaneViewElement, Microsoft.UI.Xaml.Controls.TwoPaneView, global::Reactor.Uwp.Internal.TwoPaneViewV1Handler>.Done;
    }

    /// <summary>空间只够一块时留哪一块（官方 <c>PanePriority</c>）。</summary>
    public MuxControls.TwoPaneViewPriority PanePriority { get; init; } =
        MuxControls.TwoPaneViewPriority.Pane1;

    /// <summary>宽形态下两块怎么摆（官方 <c>WideModeConfiguration</c>）。</summary>
    public MuxControls.TwoPaneViewWideModeConfiguration WideModeConfiguration { get; init; } =
        MuxControls.TwoPaneViewWideModeConfiguration.LeftRight;

    /// <summary>高形态下两块怎么摆（官方 <c>TallModeConfiguration</c>）。</summary>
    public MuxControls.TwoPaneViewTallModeConfiguration TallModeConfiguration { get; init; } =
        MuxControls.TwoPaneViewTallModeConfiguration.TopBottom;

    /// <summary>宽形态下 Pane1 的长度（官方 <c>Pane1Length</c>）。<c>null</c> = 用官方默认值。</summary>
    public GridLength? Pane1Length { get; init; }

    /// <summary>宽形态下 Pane2 的长度（官方 <c>Pane2Length</c>）。<c>null</c> = 用官方默认值。</summary>
    public GridLength? Pane2Length { get; init; }

    /// <summary>至少多宽才算"宽形态"（官方 <c>MinWideModeWidth</c>）。</summary>
    public double MinWideModeWidth { get; init; } = 641;

    /// <summary>至少多高才算"高形态"（官方 <c>MinTallModeHeight</c>）。</summary>
    public double MinTallModeHeight { get; init; } = 641;

    /// <summary>形态变了（官方 <c>ModeChanged</c>）。参数就是新的 <c>TwoPaneViewMode</c>。</summary>
    public Action<MuxControls.TwoPaneViewMode>? OnModeChanged { get; init; }
}


/// <summary>
/// 把一棵<b>真实</b>的原生控件树挂进 Reactor 元素树（逃生舱）。
/// </summary>
/// <remarks>
/// 框架本身是"映射"路线：每个元素都对应一个真实 WinUI 2 / UWP 控件。
/// 但 Reactor 的元素库不可能包住所有控件（比如 <c>ItemsRepeater</c> 就还没包），
/// 压测 / 实验室这类场景又要直接操作原生控件。这个元素就是那道门：
/// 由调用方自己 new 控件，Reactor 只负责把它放进布局、并在卸载时收走。
/// <para>
/// <b>谁来更新它</b>：Reactor 不参与这棵子树的内部更新——控件由
/// <see cref="Factory"/> 造出来之后就归调用方管（事件、数据、滚动都自己来）。
/// Reactor 只认 <see cref="Token"/>：它变了才丢弃旧控件重新造一个。
/// 所以<b>不要</b>在 Render 里每次 new 一个 lambda 当 Factory（那样每轮重渲染
/// 都会重建整棵子树）；把委托缓存起来，需要重建时改 Token。
/// </para>
/// </remarks>
public sealed record NativeElement(Func<UIElement> Factory) : Element
{
    static NativeElement()
    {
        _ = global::Microsoft.UI.Reactor.Core.V1Protocol.Reg<
            global::Microsoft.UI.Reactor.Core.NativeElement, Windows.UI.Xaml.Controls.Border, global::Reactor.Uwp.Internal.NativeV1Handler>.Done;
    }

    /// <summary>
    /// 重建令牌：与上一次不等就丢弃旧控件、重新调 <see cref="Factory"/>。
    /// null 表示"永不重建"（默认）。想强制重建时给个自增的 int / Guid 即可。
    /// </summary>
    public object? Token { get; init; }

    /// <summary>控件被替换或卸载时的清理回调（解事件、停定时器等）。</summary>
    public Action<UIElement>? OnDispose { get; init; }
}


/// <summary>
/// 页面切换过渡。对应 XAML 里"页面入场"那几种观感。
/// </summary>
/// <remarks>
/// 这三个值分别对应 <c>Frame.Navigate</c> 的三种
/// <c>NavigationTransitionInfo</c>——正是模板"切页有动画"的观感来源
/// （MSDN：<c>Frame</c> 自动使用 <c>NavigationThemeTransition</c>，默认即页面刷新）。
/// <para>
/// <b>关键前提</b>：官方导航过渡只由 <c>Frame.Navigate</c> 驱动，直接给
/// <c>Frame.Content</c> 赋值不会播放。<see cref="FrameElement"/> 因此走真正的
/// <c>Navigate</c>，页面元素再注入到这次导航创建的 <c>Page</c> 里。
/// </para>
/// </remarks>
public enum PageTransition
{
    /// <summary>无过渡（内容瞬间替换）。</summary>
    None = 0,

    /// <summary>淡入 + 轻微上移（默认，页面入场的通用观感）。</summary>
    Entrance = 1,

    /// <summary>淡入 + 从下方较大距离上移（"钻入"层级感）。</summary>
    DrillIn = 2,

    /// <summary>淡入 + 从右侧滑入（适合"前进"）。</summary>
    SlideFromRight = 3,

    /// <summary>
    /// 淡入 + 从左侧滑入（"返回"的方向）。<c>Frame.GoBack()</c> 用的就是反向过渡，
    /// 返回时用它才和 XAML 版本同一个观感。
    /// </summary>
    SlideFromLeft = 4,
}


// ════════════════════════════════════════════════════════════════════
//  枢轴（对应 UWP 原生的 Pivot / PivotItem）
// ════════════════════════════════════════════════════════════════════

/// <summary>
/// 枢轴页，对应 UWP 原生的 <c>PivotItem</c>：一个表头 + 一份内容。
/// </summary>
/// <remarks>
/// 与 <see cref="TabElement"/> 的关键差别是<b>这里带内容</b>。官方 <c>Pivot</c> 的
/// 卖点就是"内容跟着手势一起横向滑"，而这个效果的前提是每一页的内容<b>各自挂在
/// 自己的 <c>PivotItem.Content</c> 上</b>——若像 TabView 那样只在容器上留一份内容，
/// 滑动期间内容不会跟着动，做出来的就不是 Pivot 了。
/// <para>
/// <c>PivotItem</c> 继承 <c>ContentControl</c>，<c>Content</c> 是<b>内容槽</b>
/// 而不是集合，所以不存在"一个元素两个父"那件事（<see cref="TabViewElement"/>
/// 的注释里记着那道坑的形状）。代价是内容树有 N 份——Pivot 官方自己也只
/// realize 当前页与左右邻页，其余处于未加载状态，这与"每页一份描述"是对齐的。
/// </para>
/// </remarks>
public sealed record PivotItemElement(string? Header = null) : Element
{
    /// <summary>这一页的内容。</summary>
    public Element? Content { get; init; }
}


// ════════════════════════════════════════════════════════════════════
//  页签容器（对应 WinUI 2 的 TabView / TabViewItem）
// ════════════════════════════════════════════════════════════════════

/// <summary>
/// 页签项，对应 WinUI 2 的 <c>TabViewItem</c>。
/// </summary>
/// <remarks>
/// <b>它就是原生那个控件，不是自绘替代品</b>：键盘 <c>Ctrl+Tab</c> 顺序切换、
/// 页签拖拽重排、关闭按钮、<c>Tab</c> 角色的自动化对等全部由官方模板提供。
/// 这里只描述"表头 + 图标 + 能否关闭"三件事。
/// </remarks>
public sealed record TabElement(string? Header = null) : Element
{
    /// <summary>页签上的图标（<c>FontIcon</c> / <c>BitmapIcon</c> 之类）。</summary>
    public Element? HeaderIcon { get; init; }

    /// <summary>是否显示关闭按钮（XAML 的 <c>IsClosable</c>，默认 false）。</summary>
    public bool IsClosable { get; init; }
}


// ════════════════════════════════════════════════════════════════════
//  树：TreeView（WinUI 2 真控件）
//
//  这一族与别处最大的不同：**它的数据结构不是元素树**。
//  TreeView 拿的是 TreeViewNode 的树（每个节点一个 Content 对象 + Children），
//  不是 ItemsControl 那种"N 个子元素"。所以节点的描述类型 TreeNodeElement
//  不继承 Element —— 它不是 UI 节点描述，是**数据**。
// ════════════════════════════════════════════════════════════════════

/// <summary>
/// 树上的一个节点。<b>它不是 <see cref="Element"/></b>：它是喂给
/// <c>TreeView</c> 的一条数据，不是 UI 节点描述。
/// </summary>
/// <remarks>
/// <para>
/// 节点内容这里只收 <see cref="Text"/>（一段字符串）。<c>TreeViewNode.Content</c>
/// 收的是 <c>object</c>，塞 <c>UIElement</c> 也能显示，但节点树是<b>就地物化</b>的
/// （见 <c>TreeViewHandler</c>）：真塞一棵元素子树进去，那棵子树就住在协调器视野
/// 之外，卸载时没人替它跑 cleanup。所以这里不提供那条路——要富内容就走
/// <c>ItemsSource</c> + <c>ItemTemplate</c>，那是官方给的路，本版没包。
/// </para>
/// </remarks>
public sealed record TreeNodeElement(string Text)
{
    /// <summary>初始是否展开。<b>只在建树时生效</b>——之后用户怎么点是用户的事。</summary>
    public bool Expanded { get; init; }

    public IReadOnlyList<TreeNodeElement> Children { get; init; } = Array.Empty<TreeNodeElement>();
}


/// <summary>
/// 可勾选的菜单项，对应 UWP 原生的 <c>ToggleMenuFlyoutItem</c>。
/// </summary>
/// <remarks>
/// <b>它只有一个回执通道：<c>Click</c>。</b>官方 <c>ToggleMenuFlyoutItem</c>
/// 上没有 <c>Checked</c> / <c>Unchecked</c>，也没有 <c>IsCheckedChanged</c>——
/// 点一下就把 <c>IsChecked</c> 翻过来、然后抛 <c>Click</c>（它继承
/// <c>MenuFlyoutItem</c>）。所以回执只能从 <c>Click</c> 里<b>回读</b>
/// <c>IsChecked</c>，而不是从事件参数里拿。
/// <para>
/// 也正因为在 <c>Click</c> 里回读，"用户点了"与"我们写的"两种来源在事件里长得一模一样，
/// 必须靠 <c>EchoGuard</c> 区分——与命令条上那个
/// <c>AppBarToggleButton</c> 是同一个问题的两种形态（那边有
/// <c>Checked</c> / <c>Unchecked</c> 两个事件、共一份登记；这里只有一个事件）。
/// </para>
/// </remarks>
public sealed record ToggleMenuFlyoutItemElement(string? Text = null) : Element
{
    /// <summary>菜单项图标（<c>FontIcon</c> / <c>BitmapIcon</c>），对应官方 <c>Icon</c>。</summary>
    public Element? Icon { get; init; }

    /// <summary>
    /// 勾选状态。<b>受控</b>：给了值才受控，<c>null</c> 就是"不管它"。
    /// 官方这个属性<b>可空</b>（三态），所以这里也是 <c>bool?</c>。
    /// </summary>
    public bool? IsChecked { get; init; }

    /// <summary>勾选状态变了。参数是回读出来的 <c>IsChecked</c>（非 null 的那一半）。</summary>
    public Action<bool>? OnIsCheckedChanged { get; init; }

    /// <summary>键盘提示串（XAML 的 <c>KeyboardAcceleratorTextOverride</c>），如 "Ctrl+B"。</summary>
    public string? AcceleratorText { get; init; }

    /// <summary>禁用（XAML 的 <c>IsEnabled</c>）。</summary>
    public bool? IsEnabled { get; init; }
}


/// <summary>
/// 文本命令条，对应 WinUI 2 的 <c>Microsoft.UI.Xaml.Controls.TextCommandBarFlyout</c>。
/// </summary>
/// <remarks>
/// <para>
/// <b>它是 <see cref="CommandBarFlyoutElement"/> 的亲兄弟，不是另一种东西。</b>
/// 官方 <c>TextCommandBarFlyout</c> 继承 <c>CommandBarFlyout</c>：
/// 两组命令、<c>AlwaysExpanded</c> 与它完全同形；多出来的是"它认得文本控件"——
/// 挂在文本控件上之后，<b>剪贴板那几条命令（剪切 / 复制 / 粘贴 / 全选 / 撤销）
/// 由它自己按目标的状态填</b>，而且会随选区变化调整可用状态。
/// 这份"自己填"是它唯一的额外能力，也是不该自己手写一份的理由
/// （手写的那份不会跟着"有没有选中文本"变灰）。
/// </para>
/// <para>
/// <b>挂法与别处不同：走 <c>SelectionFlyout</c> 槽位。</b>官方给文本控件留了
/// <c>SelectionFlyout</c> 属性（选中文本时弹出）与 <c>ContextFlyout</c>
/// （右键弹出）两个槽位，这个控件就是为前者设计的——
/// 于是元素上多了一个 <c>.SelectionFlyout(...)</c> 修饰器，与
/// <c>ContextMenu</c> 并列（见 <c>ElementExtensions.Input</c>）。
/// 给别的控件用没有意义：那些控件没有 <c>SelectionFlyout</c> 属性。
/// </para>
/// <para>
/// <see cref="Primary"/> / <see cref="Secondary"/> 里加的是<b>自定义</b>命令
/// （例如"加粗"），官方那几条剪贴板命令由控件自己补，不会挤掉你给的
/// ——顺序是「你给的在前、它补的在后」。
/// </para>
/// </remarks>
public sealed record TextCommandBarFlyoutElement(
    IReadOnlyList<Element?>? Primary = null,
    IReadOnlyList<Element?>? Secondary = null) : Element
{
    /// <summary>命令槽别名（对齐 <c>CommandBarFlyoutElement.PrimaryCommands</c> 命名）。</summary>
    public IReadOnlyList<Element?>? PrimaryCommands { get => Primary; init => Primary = value; }
    /// <summary>见 <see cref="PrimaryCommands"/>。</summary>
    public IReadOnlyList<Element?>? SecondaryCommands { get => Secondary; init => Secondary = value; }
    /// <summary>
    /// 次要命令平铺展开、不收进溢出菜单（XAML 的 <c>AlwaysExpanded</c>）。
    /// 默认是 <c>false</c>。
    /// </summary>
    public bool AlwaysExpanded { get; init; }
}


/// <summary>
/// 滑动命令的<b>一组</b>（对应官方 <c>SwipeItems</c>）：几个项 + 一个模式。
/// </summary>
/// <param name="Items">这一组里的命令项。</param>
/// <param name="Mode">
/// 滑到头的含义：直接执行（<c>Execute</c>）还是只露出来等一下（<c>Reveal</c>，官方默认）。
/// </param>
public sealed record SwipeItemsData(
    IReadOnlyList<SwipeItemData> Items,
    MuxControls.SwipeMode Mode = MuxControls.SwipeMode.Reveal);


// ════════════════════════════════════════════════════════════════════
//  形状（UWP 原生 Windows.UI.Xaml.Shapes，不是自绘也不是位图）
// ════════════════════════════════════════════════════════════════════

/// <summary>
/// 三种形状的<b>描边</b>公共部分（对齐官方 Microsoft.UI.Reactor 的
/// <c>EllipseElement</c> / <c>RectangleElement</c> / <c>LineElement</c> 那一族）。
/// </summary>
/// <remarks>
/// <para>
/// 为什么把描边收在基类里：<c>Shape</c> 的描边九个属性是<b>官方自己就放在基类上</b>的
/// （<c>Windows.UI.Xaml.Shapes.Shape</c>），三个派生类一个都没改它们的语义。
/// 抄三遍就会在"改一处漏两处"上反复付账。
/// </para>
/// <para>
/// <b>填充（<c>Fill</c>）不在这里。</b>官方 <c>Shape.Fill</c> 确实也在基类上，但
/// <c>Line</c> 只有两个端点、没有"内部"可填——给它一个 <c>Fill</c> 旋钮等于给一个
/// 写了永远不动的开关。所以 <c>Fill</c> 只长在真的有面积的那两个（椭圆 / 矩形）身上。
/// </para>
/// <para>
/// <c>Stretch</c> 同理：它说的是"几何怎么撑满可用尺寸"，<c>Line</c> 的几何由端点
/// 坐标定死，撑不撑都是那一条，所以也不在基类上。
/// </para>
/// </remarks>
public abstract record ShapeElement : Element
{
    /// <summary>描边颜色（<c>Shape.Stroke</c>）。不给就没有描边，不是"黑的"。</summary>
    public Brush? Stroke { get; init; }

    /// <summary>描边粗细（<c>Shape.StrokeThickness</c>），单位像素。</summary>
    public double? StrokeThickness { get; init; }

    /// <summary>
    /// 虚线段长（<c>Shape.StrokeDashArray</c>）。交替给"实 / 虚"的长度：
    /// <c>[4, 2]</c> = 画 4 空 2 循环。
    /// </summary>
    /// <remarks>
    /// 元素这边收 <c>double[]</c>（官方那头要的是 <c>DoubleCollection</c>，由 handler 转）。
    /// 比较按<b>内容</b>而不是引用——每轮重渲染都 <c>new</c> 一个数组的话，
    /// 按引用比会让描边每帧重建一次。
    /// </remarks>
    public double[]? StrokeDashArray { get; init; }

    /// <summary>虚线从几何起点偏移多少开始画（<c>Shape.StrokeDashOffset</c>）。</summary>
    public double? StrokeDashOffset { get; init; }

    /// <summary>每一段虚线<b>两端</b>的端帽形状（<c>Shape.StrokeDashCap</c>）。</summary>
    public PenLineCap? StrokeDashCap { get; init; }

    /// <summary>整条线<b>起点</b>的端帽（<c>Shape.StrokeStartLineCap</c>）。</summary>
    public PenLineCap? StrokeStartLineCap { get; init; }

    /// <summary>整条线<b>终点</b>的端帽（<c>Shape.StrokeEndLineCap</c>）。</summary>
    public PenLineCap? StrokeEndLineCap { get; init; }

    /// <summary>拐角怎么接（<c>Shape.StrokeLineJoin</c>）。只在有拐角的形状上看得出来。</summary>
    public PenLineJoin? StrokeLineJoin { get; init; }

    /// <summary>
    /// 尖角允许伸多长（<c>Shape.StrokeMiterLimit</c>），超过就退化成斜接。
    /// 只有 <see cref="StrokeLineJoin"/> 为 <c>Miter</c> 时才起作用。
    /// </summary>
    public double? StrokeMiterLimit { get; init; }
}


/// <summary>
/// 子元素在 <see cref="RelativePanelElement"/> 里的相对位置。
/// </summary>
/// <remarks>
/// <para>
/// 分两类：贴面板（<c>AlignXxxWithPanel</c>）与贴兄弟（<c>Below</c> /
/// <c>RightOf</c> / <c>AlignLeftWith</c> …）。前者是 <see cref="bool"/>，
/// 后者在本框架里是<b>同层子元素的下标</b>，不是 XAML 里的 <c>x:Name</c>——
/// 声明式树里的元素没有名字可给，下标是这里唯一能稳定指向"另一个子元素"的东西。
/// handler 落下去的时候把它换成真正的兄弟控件，与 XAML 标记编译器把名字解析成
/// 对象引用是同一个结果。
/// </para>
/// <para>
/// 每一轮重渲染都会按当前这一份全量重落（不设的项落回默认值），所以"去掉一条
/// 关系"是生效的，不会留下上一轮的旧值。
/// </para>
/// </remarks>
public sealed record RelativeAttached
{
    public bool AlignLeftWithPanel { get; init; }

    public bool AlignTopWithPanel { get; init; }

    public bool AlignRightWithPanel { get; init; }

    public bool AlignBottomWithPanel { get; init; }

    public bool AlignHorizontalCenterWithPanel { get; init; }

    public bool AlignVerticalCenterWithPanel { get; init; }

    /// <summary>放在第 N 个兄弟的上方。</summary>
    public int? Above { get; init; }

    /// <summary>放在第 N 个兄弟的下方。</summary>
    public int? Below { get; init; }

    /// <summary>放在第 N 个兄弟的左边。</summary>
    public int? LeftOf { get; init; }

    /// <summary>放在第 N 个兄弟的右边。</summary>
    public int? RightOf { get; init; }

    /// <summary>左边缘与第 N 个兄弟对齐。</summary>
    public int? AlignLeftWith { get; init; }

    /// <summary>上边缘与第 N 个兄弟对齐。</summary>
    public int? AlignTopWith { get; init; }

    /// <summary>右边缘与第 N 个兄弟对齐。</summary>
    public int? AlignRightWith { get; init; }

    /// <summary>下边缘与第 N 个兄弟对齐。</summary>
    public int? AlignBottomWith { get; init; }

    /// <summary>水平中心与第 N 个兄弟对齐。</summary>
    public int? AlignHorizontalCenterWith { get; init; }

    /// <summary>垂直中心与第 N 个兄弟对齐。</summary>
    public int? AlignVerticalCenterWith { get; init; }
}


// ════════════════════════════════════════════════════════════════════
//  状态与信息补完（下拉刷新容器，WinUI 2 真控件）
// ════════════════════════════════════════════════════════════════════

/// <summary>
/// 一次刷新请求的"回执单"。
/// </summary>
/// <remarks>
/// <para>
/// 官方的 <c>RefreshRequested</c> 是<b>可延迟</b>的：事件参数上取一个
/// <c>Deferral</c>，取了之后那个转圈的可视化器就一直转，直到调用
/// <c>Complete()</c>。这才是"下拉刷新"该有的形状——刷新几乎总是异步的，
/// 不延迟的话手一松它就收回去了。
/// </para>
/// <para>
/// 这里把它包成一个只能兑现一次的小对象，理由与 <c>RefreshContainer</c>
/// 那边"回调是声明式"一致：把 <c>Deferral</c> 直接递给用户代码，等于把
/// WinRT 对象泄漏进组件层，而且 ABA（回调里 Complete 两次）没有任何防线。
/// <b>没取 deferral 就 Complete 是安全的空操作</b>——官方允许"取了立刻完成"，
/// 也允许根本不取。
/// </para>
/// </remarks>
public sealed class RefreshTicket
{
    private Windows.Foundation.Deferral? _deferral;

    internal RefreshTicket(Windows.Foundation.Deferral? deferral) => _deferral = deferral;

    /// <summary>
    /// 刷新做完了。重复调用是安全的（第二次起什么都不做）——
    /// 事件可能被重入，而 <c>Deferral.Complete()</c> 只能兑现一次。
    /// </summary>
    public void Complete()
    {
        var deferral = _deferral;
        _deferral = null;

        deferral?.Complete();
    }
}


/// <summary>
/// <see cref="Frame"/> 每次导航完成后回报的<b>真实</b>栈状态。
/// </summary>
/// <remarks>
/// 抄的是微软官方 Reactor 的 <c>NavigationHandle&lt;TRoute&gt;</c> 契约：那边
/// <c>CanGoBack</c> / <c>CanGoForward</c> / <c>Depth</c> 是<b>只读属性</b>，
/// 导航完由 <c>Navigated</c> 事件把新值推给应用——所以它只有一套栈，
/// 应用读到的永远是真实能力。
/// <para>
/// 我们没有命令式句柄（声明式元素树是纯函数快照，拿不到"这次是第几次操作"），
/// 于是把同一个契约落成"框架读 <c>Frame</c> 的真实状态 → 回调给应用"。应用拿它
/// 驱动 <c>NavigationView.IsBackEnabled</c>，按钮的可用性就<b>永远等于 Frame 的真实
/// 能力</b>，不会再出现"按钮亮着、点了没反应"。
/// </para>
/// </remarks>
public sealed record FrameNavState(bool CanGoBack, bool CanGoForward, int Depth)
{
    /// <summary>还没导航过时的初始状态（对齐"只有起始页"）。</summary>
    public static readonly FrameNavState Initial = new(false, false, 1);
}


/// <summary>
/// 符号图标，对应 <c>Windows.UI.Xaml.Controls.SymbolIcon</c>。
/// </summary>
/// <remarks>
/// <b>它和 <see cref="FontIconElement"/> 是同一件事的两种写法</b>：官方的
/// <c>Symbol</c> 枚举本质上就是"Segoe MDL2 Assets 里那批常用码位"的具名清单，
/// <c>SymbolIcon</c> 内部也是把它翻成码位再交给字体。区别只在写法——
/// 用常见符号时 <c>SymbolIcon(Symbol.Copy)</c> 比
/// <c>FontIcon("\uE8C8")</c> 好读，也省得记码位。
/// <para>
/// 落到收 <c>IconSource</c> 的槽位（<c>SwipeItem.Icon</c> /
/// <c>TabViewItem.IconSource</c>）时会被翻成 WinUI 2 的
/// <c>SymbolIconSource</c>——与 <c>FontIconElement</c> → <c>FontIconSource</c>
/// 同一条路。
/// </para>
/// </remarks>
public sealed record SymbolIconElement(Symbol Symbol) : Element;


/// <summary>
/// 菜单项，对应 <c>MenuFlyoutItem</c>。
/// </summary>
/// <remarks>
/// 同样<b>不是 <c>UIElement</c></b>（<c>MenuFlyoutItem</c> → <c>MenuFlyoutItemBase</c> →
/// <c>DependencyObject</c>）。它的内容只有文本与图标两种形态，官方控件本身就规定了，
/// 因此这里不设"内容槽"——想塞任意子树请用
/// <see cref="MenuFlyoutElement"/> 之外的承载方式（比如直接给宿主元素树）。
/// </remarks>
public sealed record MenuFlyoutItemElement(string? Text = null) : Element
{
    /// <summary>菜单项图标（<c>FontIcon</c> / <c>BitmapIcon</c>），对应官方 <c>Icon</c>。</summary>
    public Element? Icon { get; init; }

    /// <summary>点击回调，对应官方 <c>Click</c> 事件。</summary>
    public Action? OnClick { get; init; }

    /// <summary>键盘提示串（XAML 的 <c>KeyboardAcceleratorTextOverride</c>），如 "Ctrl+S"。</summary>
    public string? AcceleratorText { get; init; }

    /// <summary>禁用（XAML 的 <c>IsEnabled</c>）。</summary>
    public bool? IsEnabled { get; init; }
}


/// <summary>菜单分隔线，对应 <c>MenuFlyoutSeparator</c>。</summary>
public sealed record MenuFlyoutSeparatorElement() : Element;


/// <summary>
/// 子菜单，对应 UWP 原生的 <c>MenuFlyoutSubItem</c>：一项，展开又是一份菜单。
/// </summary>
/// <remarks>
/// <para>
/// <b>官方 <c>MenuFlyoutSubItem</c> 继承的是 <c>MenuFlyoutItemBase</c>，
/// 不是 <c>MenuFlyoutItem</c></b>（实测：两者互相赋值编译不过）。所以它有
/// <c>Text</c> / <c>Icon</c> / <c>IsEnabled</c>，却<b>没有</b>
/// <c>KeyboardAcceleratorTextOverride</c>——于是这里也就没有那个槽位，
/// 而不是给了之后偷偷不生效。
/// </para>
/// <para>
/// <b><see cref="Items"/> 里能再放一个 <see cref="MenuFlyoutSubItemElement"/></b>——
/// 官方的 <c>MenuFlyoutSubItem.Items</c> 收的同样是
/// <c>MenuFlyoutItemBase</c>，所以嵌套是官方本来就允许的（<c>文件 → 最近使用 → …</c>
/// 那种两层菜单）。这里不设深度上限，也不"为了防止写错而拒绝第二层"：
/// 那道限制得靠人看着，机器看不出来。
/// </para>
/// <para>
/// <b>它没有 <c>Click</c> 的语义</b>：点它是"展开"，不是"执行"，
/// 所以这里不提供 <c>OnClick</c>——与 <see cref="DropDownButtonElement"/>
/// 那个"没有点击回调"是同一个理由。
/// </para>
/// </remarks>
public sealed record MenuFlyoutSubItemElement(
    string? Text = null,
    IReadOnlyList<Element?>? Items = null) : Element
{
    /// <summary>子菜单项图标（<c>FontIcon</c> / <c>BitmapIcon</c> / <c>ImageIcon</c>）。</summary>
    public Element? Icon { get; init; }

    /// <summary>禁用（XAML 的 <c>IsEnabled</c>）。</summary>
    public bool? IsEnabled { get; init; }
}


/// <summary>
/// 单选菜单项，对应 WinUI 2 的 <c>RadioMenuFlyoutItem</c>。
/// </summary>
/// <remarks>
/// <b>它与 <see cref="ToggleMenuFlyoutItemElement"/> 不是一个命名空间里的东西</b>
/// （这个是 <c>Microsoft.UI.Xaml.Controls</c>、那个是
/// <c>Windows.UI.Xaml.Controls</c>）——官方把它们分在两处，这里照抄这个划分，
/// 不"顺手统一"。
/// <para>
/// 多选一靠 <see cref="GroupName"/>：<b>同名的项互斥</b>，且官方<b>只管互斥、
/// 不管选中</b>——它不会替你把同组的其他项取消掉之后再来回调，
/// 所以"选中了第 2 个"这件事会<b>逐项</b>回调过来（第 2 个 true、
/// 其余被控件自己改成 false 也会各来一发）。用 state 收的时候要认这个次序，
/// 别假设只有一发。
/// </para>
/// </remarks>
public sealed record RadioMenuFlyoutItemElement(string? Text = null) : Element
{
    /// <summary>菜单项图标（<c>FontIcon</c> / <c>BitmapIcon</c>）。</summary>
    public Element? Icon { get; init; }

    /// <summary>勾选状态。<b>受控</b>：给了值才受控，<c>null</c> 就是"不管它"。</summary>
    public bool? IsChecked { get; init; }

    /// <summary>勾选状态变了。参数是回读出来的 <c>IsChecked</c>。</summary>
    public Action<bool>? OnIsCheckedChanged { get; init; }

    /// <summary>组名（官方 <c>GroupName</c>）。同名互斥；不给就是"单飞"。</summary>
    public string? GroupName { get; init; }

    /// <summary>键盘提示串（XAML 的 <c>KeyboardAcceleratorTextOverride</c>）。</summary>
    public string? AcceleratorText { get; init; }

    /// <summary>禁用（XAML 的 <c>IsEnabled</c>）。</summary>
    public bool? IsEnabled { get; init; }
}




/// <summary>
/// 命令条上的一个按钮，对应 <c>Windows.UI.Xaml.Controls.AppBarButton</c>。
/// </summary>
/// <remarks>
/// 它是真的 <c>AppBarButton</c>（继承 <c>ButtonBase</c>），因此图标槽收的是
/// <c>IconElement</c>（<c>FontIcon</c> / <c>BitmapIcon</c>）——与菜单项那边同一个类型，
/// 与 <c>InfoBadge</c> 收 <c>IconSource</c> 不同，别混。
/// </remarks>
public sealed record AppBarButtonElement(string? Label = null) : Element
{
    /// <summary>图标（<c>FontIcon</c> / <c>BitmapIcon</c>），对应官方 <c>Icon</c>。</summary>
    public Element? Icon { get; init; }

    /// <summary>点击回调，对应官方 <c>Click</c>。</summary>
    public Action? OnClick { get; init; }

    /// <summary>禁用态（XAML 的 <c>IsEnabled</c>）。</summary>
    public bool? IsEnabled { get; init; }
}


/// <summary>
/// 命令条上"按下去就保持"的按钮，对应 UWP 原生的
/// <c>Windows.UI.Xaml.Controls.AppBarToggleButton</c>。
/// </summary>
/// <remarks>
/// <para>
/// 它<b>继承 UWP 的 <c>ToggleButton</c></b>（不像 <c>ToggleSplitButton</c> 那样是
/// WinUI 2 另起的炉灶），所以回执通道就是 <c>Checked</c> / <c>Unchecked</c>，
/// 受控写法与 <see cref="ToggleButtonElement"/> 完全一致。
/// </para>
/// <para>
/// <b>它是命令条上的子部件，随命令组整体重建。</b>与
/// <see cref="AppBarButtonElement"/> 同一个理由（见
/// <c>AppBarCommands</c>）：一个 <c>UIElement</c> 不能既在
/// <c>PrimaryCommands</c> 里又在某个 <c>Panel</c> 下。所以这里没有
/// <c>Update</c> 那条路——每轮重渲染拿到的是<b>新建</b>的原生按钮，
/// 受控下发也就退化成"造的时候就写对 + 挂好回执"，
/// <c>EchoGuard</c> 登记在刚造出来的那个实例上。
/// </para>
/// </remarks>
public sealed record AppBarToggleButtonElement(string? Label = null) : Element
{
    /// <summary>图标（<c>FontIcon</c> / <c>BitmapIcon</c> / <c>SymbolIcon</c>），对应官方 <c>Icon</c>。</summary>
    public Element? Icon { get; init; }

    /// <summary>
    /// 选中态。<see cref="Optional{T}.Unset"/> 为非受控；传 <c>bool?</c> 则受控，
    /// 其中 <c>null</c> 是三态的"中间态"（<c>IsThreeState</c> 打开时才有意义）。
    /// </summary>
    public Optional<bool?> IsChecked { get; init; }

    /// <summary>状态变化回调。与 <c>ToggleButton</c> 一致：中间态（<c>null</c>）不回调。</summary>
    public Action<bool>? OnIsCheckedChanged { get; init; }

    /// <summary>禁用态（XAML 的 <c>IsEnabled</c>）。</summary>
    public bool? IsEnabled { get; init; }
}


/// <summary>命令条上的分隔线，对应 <c>Windows.UI.Xaml.Controls.AppBarSeparator</c>。</summary>
public sealed record AppBarSeparatorElement() : Element;


// ════════════════════════════════════════════════════════════════════
//  提示气泡
//  （fork 元素，从绿色版 3852202:Reactor.uwp/Elements/Elements.Overlays.cs
//   迁入——上游官方没有 ToolTipElement，ToolTips.cs 依赖它。）
// ════════════════════════════════════════════════════════════════════

/// <summary>
/// 提示气泡，对应 UWP 原生 <c>Windows.UI.Xaml.Controls.ToolTip</c>。
/// </summary>
/// <remarks>
/// <para>
/// <b>它不是控件树上的一个节点，是挂在别人身上的一个槽位。</b>用法是
/// <c>Button("保存").ToolTip(Tip("把改动写进磁盘"))</c>——被修饰的那个元素才是
/// 宿主，落点走官方的附加属性 <c>ToolTipService.ToolTip</c>（与
/// <see cref="ContextMenu"/> 那一路同形：都不进可视树）。
/// </para>
/// <para>
/// <b>两条内容入口不是"同一个旋钮的两个名字"，是官方 XAML 的两种写法。</b>
/// <c>ToolTipService.ToolTip="文本"</c>（特性语法，只能给字符串）与
/// <c>&lt;ToolTipService.ToolTip&gt;…子树…&lt;/ToolTipService.ToolTip&gt;</c>
/// （属性元素语法，能给任意内容）。这里照抄这个分界：
/// <c>.ToolTip(...)</c> 那两个重载一一对应，
/// <see cref="Text"/> 收字符串、<see cref="Content"/> 收子树。
/// </para>
/// <para>
/// <b><c>Placement</c> 只在这里给，不在宿主元素上再开一份。</b>官方同时有
/// <c>ToolTip.Placement</c> 与附加属性 <c>ToolTipService.Placement</c>，二者等价；
/// 这里选气泡自己那份——气泡的位置属于气泡，开两个入口会让"它该弹在哪儿"
/// 有两个答案。
/// </para>
/// <para>
/// <b>没有 <c>IsOpen</c>。</b>官方有这个属性，但气泡的开合<b>由指针与焦点驱动</b>：
/// 声明式写一个 <c>true</c> 之后它会自己收起，下一轮渲染又把 <c>true</c> 写回去，
/// 于是每帧都在"拉开—收起"。这与 <c>TeachingTip</c> 不同——那个是"程序控制为主"
/// 才做成受控。需要手动开合时走 <c>Native()</c>。
/// </para>
/// </remarks>
public sealed record ToolTipElement(Element? Content = null) : Element
{
    /// <summary>
    /// 纯文本气泡（对应 <c>ToolTipService.ToolTip="…"</c>）。
    /// 与 <see cref="Content"/> 二选一：都给了以 <see cref="Content"/> 为准。
    /// </summary>
    public string? Text { get; init; }

    /// <summary>
    /// 弹出方位（官方 <c>Placement</c>，默认值就是官方默认值 <c>Mouse</c>）。
    /// </summary>
    /// <remarks>
    /// <c>Mouse</c> = 跟着指针、在指针上方居中；其余四个钉在宿主的<b>那一侧</b>
    /// （<c>Top</c> / <c>Bottom</c> / <c>Left</c> / <c>Right</c>）。
    /// 与 <see cref="FlyoutElement.Placement"/> 是<b>两个不同的枚举</b>——
    /// 一个是 <c>PlacementMode</c>、一个是 <c>FlyoutPlacementMode</c>，别串。
    /// </remarks>
    public PlacementMode Placement { get; init; } = PlacementMode.Mouse;

    /// <summary>与指针（或宿主）的水平距离（官方 <c>HorizontalOffset</c>）。</summary>
    public double? HorizontalOffset { get; init; }

    /// <summary>与指针（或宿主）的垂直距离（官方 <c>VerticalOffset</c>）。</summary>
    public double? VerticalOffset { get; init; }

    /// <summary>弹出来了（官方 <c>Opened</c>）。</summary>
    public Action? OnOpened { get; init; }

    /// <summary>收起了（官方 <c>Closed</c>）。</summary>
    public Action? OnClosed { get; init; }
}
