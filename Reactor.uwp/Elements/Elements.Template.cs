using System;
using System.Collections.Generic;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Navigation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using MuxControls = Microsoft.UI.Xaml.Controls;

namespace Microsoft.UI.Reactor;

// ════════════════════════════════════════════════════════════════════
//  链接与图标（对齐官方 HyperlinkButtonElement / IconData）
// ════════════════════════════════════════════════════════════════════

/// <summary>
/// 超链接按钮。Content 可以是文本，也可以是任意元素
/// （模板里就是 <c>HyperlinkButton &gt; StackPanel(FontIcon + TextBlock)</c>）。
/// </summary>
public sealed record HyperlinkButtonElement(
    string? Label = null,
    Element? Content = null,
    string? NavigateUri = null,
    Action? OnClick = null) : Element;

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
}

/// <summary>位图图标（模板里关于页用它在 SettingsExpander 头显示应用图标）。</summary>
public sealed record BitmapIconElement(string UriSource) : Element
{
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
public sealed record ImageIconElement(string UriSource) : Element;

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

// ════════════════════════════════════════════════════════════════════
//  面包屑导航
// ════════════════════════════════════════════════════════════════════

/// <summary>
/// WinUI 2 的 BreadcrumbBar。
/// </summary>
/// <remarks>
/// 官方 Reactor（Element.cs §15）用的是 <c>BreadcrumbBarItemData[]</c> →
/// <c>ItemsSource = items.Select(i =&gt; i.Label)</c>。这里沿用同一思路：
/// <see cref="Items"/> 是字符串路径，直接当 ItemsSource 交给控件，
/// 由控件自带的 ItemTemplate 渲染（视觉与 XAML 版本一致）。
/// </remarks>
public sealed record BreadcrumbBarElement(IReadOnlyList<string> Items) : Element
{
    public Action<int>? OnItemClicked { get; init; }

    /// <summary>
    /// 条目文字的字号。null = 用 <see cref="ItemStyleKey"/> 里的值。
    /// </summary>
    /// <remarks>
    /// 模板 <c>MainPage.xaml</c> 是在 <c>ItemTemplate</c> 里用
    /// <c>TitleTextBlockStyle</c> 定的 28px，没单独写字号——所以一般不填这个，
    /// 让样式说话。填了就写进 <c>ItemTemplate</c> 里那个
    /// <c>TextBlock</c> 的 <c>FontSize</c> 属性（本地值压过样式里的同名字号）。
    /// </remarks>
    public double? ItemFontSize { get; init; }

    /// <summary>
    /// 条目文字的命名样式键（自定义样式表 → 应用资源字典）。
    /// 模板用的是 <c>TitleTextBlockStyle</c>（28px Semibold）。
    /// </summary>
    /// <remarks>
    /// 落到 <c>ItemTemplate</c> 里那个 <c>TextBlock</c> 的
    /// <c>Style="{StaticResource ...}"</c>——和模板 XAML 一模一样的位置。
    /// <para>
    /// <b>别想着"设到 BreadcrumbBar 上让它继承"</b>：<c>BreadcrumbBarItem</c>
    /// 的默认样式硬设了 <c>FontSize</c> / <c>FontFamily</c> / <c>FontWeight</c>，
    /// 继承链到条目就断了，设多大都不生效。
    /// </para>
    /// <para>
    /// <b>更别想着"把 TextBlock 当 item 喂进去"</b>：<c>UIElement</c> 放进集合时
    /// 就已经拿了父，<c>ItemsRepeater</c> 再挂一次就是第二个父 →
    /// 首次布局 0x800F1000 "Element is already the child of another element."
    /// </para>
    /// </remarks>
    public string? ItemStyleKey { get; init; }
}

// ════════════════════════════════════════════════════════════════════
//  WinUI 2 展开器
// ════════════════════════════════════════════════════════════════════

/// <summary>
/// WinUI 2 的 Expander：可折叠的分组容器。
/// </summary>
/// <remarks>
/// WinUI 2 的 Expander 只有 Header + Content（没有 WinUI 3 的 Items / HeaderIcon），
/// 因此 <see cref="HeaderIcon"/> 与 <see cref="Header"/> 会被组合成一个横向
/// StackPanel 作为 Header 内容——视觉上等价于 WinUI 3 的 HeaderIcon。
/// </remarks>
public sealed record ExpanderElement(
    string? Header = null,
    Element? Content = null) : Element
{
    public bool IsExpanded { get; init; }
    public Element? HeaderIcon { get; init; }

    /// <summary>
    /// 展开/折叠的变更回调（对应官方 <c>ExpanderElement.OnIsExpandedChanged</c>，
    /// 官方签名 <c>Optional&lt;bool&gt; isExpanded, Action&lt;bool&gt;? onIsExpandedChanged</c>）。
    /// </summary>
    /// <remarks>
    /// <b>给了它，这个卡片就换成受控语义。</b>没给的时候
    /// <c>IsExpanded</c> 是 <c>defaultValue</c>（只在"声明值真的变了"时才下发），
    /// 给了之后按<b>控件当前值 vs 声明值</b>下发——这是官方的判据
    /// （<c>src/Reactor/Core/V1Protocol/Handlers/ExpanderHandler.cs</c>：
    /// <c>if (newEl.IsExpanded.HasValue &amp;&amp; exp.IsExpanded != newEl.IsExpanded.Value)</c>）。
    /// 为什么不能不分情况一律改成官方那条：官方的 <c>isExpanded</c> 是
    /// <c>Optional&lt;bool&gt;</c>，不写就是 <c>Unset</c>、根本不写；我们的是 <c>bool</c>，
    /// 不写就是 <c>false</c>。把"官方靠 Unset 才安全"的那条写回规则直接搬过来，
    /// 仓库里所有不给 <c>isExpanded</c> 的老调用点会变成"用户一点开、下一轮重渲染合上"。
    /// 所以这里用"有没有回调"当那个开关——它与 <c>Optional.Unset</c> 表达的是同一件事：
    /// 这个调用点是不是在管展开态。把 <c>bool</c> 换成 <c>Optional&lt;bool&gt;</c>
    /// 是破坏性改动，另账处理（见 <c>docs/parity/api-gap.md</c> 的调用形状一节）。
    /// </remarks>
    public Action<bool>? OnIsExpandedChanged { get; init; }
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
/// 页面缓存模式（对齐官方 <c>NavigationCacheMode</c>）。
/// </summary>
/// <summary>
/// 导航宿主：按 <see cref="NavigationHandle{TRoute}"/> 的当前路由渲染对应页面
/// （逐字对齐官方 <c>NavigationHostElement</c>，含三个可调属性）。
/// </summary>
/// <remarks>
/// 它是"栈（数据）"与"界面（元素）"之间唯一的桥：整个导航状态只存在于
/// <see cref="NavigationHandle{TRoute}"/> 里，不碰 XAML <c>Frame</c>，所以不存在第二套栈。
/// <para>
/// <b>第一个位置参数是句柄本体，不是路由快照</b>（与官方一致）。协调器侧由
/// <c>NavigationHostLifecycle</c> 按 <see cref="Reconciler"/> 的 per-instance 表
/// （<c>_navigationHostNodes</c>）记住"上次渲染的路由"，diff 时现读
/// <c>handle.CurrentRoute</c> 与它比较，不同才换页——所以元素本身不需要固化路由。
/// </para>
/// </remarks>
/// <param name="NavigationHandle">导航句柄（由 <c>UseNavigation</c> 创建，经工厂 Provide 给后代）。</param>
/// <param name="RouteMap">路由 → 页面元素。</param>
public sealed record NavigationHostElement(
    object NavigationHandle,
    Func<object, Element> RouteMap) : Element
{
    /// <summary>切页过渡，默认 <see cref="NavigationTransition.Default"/>（对齐官方）。</summary>
    public NavigationTransition Transition { get; init; } = NavigationTransition.Default;

    /// <summary>页面缓存模式，默认 <see cref="NavigationCacheMode.Disabled"/>（对齐官方）。</summary>
    public NavigationCacheMode CacheMode { get; init; } = NavigationCacheMode.Disabled;

    /// <summary>LRU 缓存上限（仅 <see cref="NavigationCacheMode.Enabled"/> 时有效，对齐官方）。</summary>
    public int CacheSize { get; init; } = 10;
}

/// <summary>
/// 内容页容器，对应 XAML 的 <see cref="Frame"/>。
/// </summary>
/// <remarks>
/// <para>
/// <b>两种用法，一条闸门</b>（本记录是官方 <c>FrameElement</c> 的<b>超集</b>，
/// 官方那份在 <c>src/Reactor/Core/Element.cs:7502-7594</c>，只有五个成员、没有 <c>Content</c>）：
/// </para>
/// <list type="number">
/// <item><description>
/// <b>官方那条：导航到一个已有 <c>.xaml</c> 的页面</b>——传 <see cref="SourcePageType"/>
/// （配 <see cref="NavigationParameter"/> 与三条导航回调）。挂载时导航一次（<b>mount-only</b>，
/// 官方 <c>:7487-7493</c> 的口径），要重新导航就换 <c>.WithKey</c>。目标解析不了时
/// <b>不会</b>交给 <c>Frame.Navigate</c>：那道闸门（<c>Hosting/FrameNavigation.cs</c>）
/// 会拒绝并走 <see cref="OnNavigationFailed"/>，因为实测证明硬导航会让进程
/// 以 0xc0000005 消失（<c>catch</c> 抓不到）。
/// </description></item>
/// <item><description>
/// <b>我们多那条：内容驱动</b>——传 <see cref="Content"/>（一个 Reactor 元素树）。
/// 页面切换由组件状态驱动（<c>UseState</c> 存当前页），协调器把新的页面元素树
/// patch 进这次导航创建的 <c>Page.Content</c>，所以它不需要 <c>.xaml</c>、
/// 不需要 <c>Page</c> 子类、也不需要无参构造——那正是官方拒绝纯代码页之后
/// 留给应用的空档。配 <see cref="StackDepth"/> 与 <see cref="OnNavigatedState"/>
/// 时，返回走真 <c>Frame.GoBack()</c>。
/// </description></item>
/// </list>
/// <para>
/// <b>新代码请走 <see cref="NavigationHostElement"/></b>：那才是与官方
/// <c>NavigationHost</c> 逐字对齐的自包含路径（句柄持栈、过渡按导航模式选方向）。
/// 本元素的第二条路保留是为兼容已有用法——仓库内所有示例（TestShell / SampleShell /
/// BlankTemplateApp / Template MainPage）已全部迁到 NavigationHost。
/// </para>
/// <para>
/// <b>过渡动画</b>（只属于第二条路）：页面切换走官方
/// <c>Frame.Navigate(typeof(Page), null, infoOverride)</c>，与模板
/// <c>ContentFrame.Navigate(typeof(HomePage))</c> 完全同一条路径——过渡由 Frame 自带的
/// <c>NavigationThemeTransition</c> 驱动，<see cref="PageTransition"/> 只负责挑
/// <c>NavigationTransitionInfo</c>。建出来的页面元素树注入这次导航创建的 <c>Page.Content</c>。
/// 只有当新旧页面<b>换了新的原生控件</b>（元素类型不同）时才会重建根元素；
/// 同类型元素会被就地 patch，此时不播是对的（内容没换，本就不该播）。
/// <b>官方那条路不传过渡</b>：官方 <c>FrameNavigation.cs:105-109</c> 只用 1 参 / 2 参重载，
/// 过渡交给 <c>Frame.ContentTransitions</c> 自己挑，我们照搬（实测 F4：UWP 上第三个重载也在，
/// 传与不传是我们的选择而不是平台的限制）。
/// </para>
/// </remarks>
public sealed record FrameElement(Element? Content = null) : Element
{
    /// <summary>页面切换过渡，默认 <see cref="PageTransition.Entrance"/>。</summary>
    public PageTransition Transition { get; init; } = PageTransition.Entrance;

    // ── 官方那五个成员（Element.cs:7512-7527，名字与类型逐字对齐）────

    /// <summary>
    /// 挂载时要导航过去的 <c>Page</c> 派生类型。
    /// </summary>
    /// <remarks>
    /// 必须是 XAML 元数据链<b>解析得了</b>的类型——实践上就是"有 <c>.xaml</c> 文件"的页面，
    /// 因为只有 XAML 编译器会把它生成进宿主元数据。只在 C# 里声明的 Page 会被拒绝，
    /// 并通过 <see cref="OnNavigationFailed"/> 报出来（不传那条回调就直接抛）。
    /// <para>
    /// <b>mount-only</b>：只有首次挂载会导航（官方 <c>:7487-7493</c> 的口径与理由——
    /// 它在 <c>AfterChildrenMount</c> 里跑，因为属性的写发生在事件订阅之前，
    /// 挂在写属性那一档就等于"导航时三个回调一个都还没订上"）。
    /// 官方画廊自己就是这么重新导航的：把 <c>navTick</c> 拼进 <c>.WithKey($"frame-{navTick}")</c>
    /// （<c>samples/.../FrameNavigationPage.cs:61-68</c>），元素换个键就是重新挂载。
    /// </para>
    /// </remarks>
    public Type? SourcePageType { get; init; }

    /// <summary>随这次导航传给页面的参数（官方 <c>:7514</c>）。</summary>
    public object? NavigationParameter { get; init; }

    /// <summary>导航成功后触发，收到新的 <c>SourcePageType</c>（官方 <c>:7517</c>）。</summary>
    public Action<Type>? OnNavigated { get; init; }

    /// <summary>
    /// 导航开始前触发，收到目标的 <c>SourcePageType</c>（官方 <c>:7520</c>）。
    /// <b>不支持取消</b>——官方那句原文是"要取消请用 <c>.Set(...)</c> 直接接
    /// <c>Navigating</c> 事件"；我们这边同样：UWP 的
    /// <see cref="Windows.UI.Xaml.Navigation.NavigatingCancelEventArgs.Cancel"/> 是可写的
    /// （实测 F5），但 <c>Action&lt;Type&gt;</c> 这个契约里没有人能改它。
    /// </summary>
    public Action<Type>? OnNavigating { get; init; }

    /// <summary>
    /// 导航失败时触发，收到目标类型与异常（官方 <c>:7527</c>）。
    /// </summary>
    /// <remarks>
    /// <b>挂上它就等于把失败标成已处理</b>（官方 <c>:7548-7554</c>：先
    /// <c>args.Handled = true</c> 再调回调，顺序反了的话回调一抛，
    /// UWP 还是会带着原始异常把应用带走）。没挂的话失败照原样外传——
    /// 包括"目标解析不了被闸门拒绝"那一发（那时 UWP 根本没机会响
    /// <c>NavigationFailed</c>，硬导航就是崩溃，所以只能由我们报或抛）。
    /// </remarks>
    public Action<Type, Exception>? OnNavigationFailed { get; init; }

    // ── 我们多出来的两条（官方没有；名字刻意不撞官方那五个）──────

    /// <summary>
    /// 每次导航完成后，框架把 <see cref="Frame"/> 的<b>真实</b>栈状态回报给你
    /// （含首次挂载时那一次）。内容驱动那条路用得到它。
    /// </summary>
    /// <remarks>
    /// 拿它驱动 <c>NavigationView.IsBackEnabled</c> 之类的界面状态，按钮的可用性
    /// 就等于 Frame 的真实能力，而不是"组件自己以为栈有多深"。
    /// <para>
    /// 为什么需要这条回调：方向裁决看组件栈（声明式框架拿不到操作类型，只能从两次
    /// 渲染的差异推断），而按钮该不该亮是<b>能力问题</b>，只能问 Frame 自己。两者是
    /// 不同的问题，就该有不同的答案来源——这也是官方 Reactor 只有一套栈所以不必纠结
    /// 的原因，这里用"回报"把两边的信息补齐。
    /// </para>
    /// <para>
    /// <b>它以前叫 <c>OnNavigated</c></b>：本批把 <c>OnNavigated</c> 这个名字还给官方那个
    /// <c>Action&lt;Type&gt;</c> 契约（探针只按名字与形状判，同名两种载荷就是"官方代码搬过来
    /// 编得过、语义却是我们的"那种假对齐），回报这条因此改名 <c>OnNavigatedState</c>。
    /// 工厂的具名参数同步改成 <c>onNavigatedState</c>。
    /// </para>
    /// </remarks>
    public Action<FrameNavState>? OnNavigatedState { get; init; }

    /// <summary>
    /// 当前页面栈的深度（<c>1</c> = 只有起始页）。
    /// </summary>
    /// <remarks>
    /// 传了它（<c>&gt;= 0</c>）就启用<b>官方导航栈</b>：深度比上一次小就是返回，
    /// 走官方 <c>Frame.GoBack()</c>；否则走 <c>Frame.Navigate(...)</c>——
    /// 与 XAML 模板的 <c>ContentFrame.GoBack()</c> / <c>Navigate()</c> 完全同构，
    /// 反向过渡、BackStack 出栈全由 XAML 自己驱动。
    /// <para>
    /// <b>为什么不一律走 Navigate 来"模拟"返回</b>：<c>GoBack()</c> 与
    /// <c>Navigate()</c> 在 XAML 里是两条不同路径，返回有独立的过渡方向
    /// （<c>NavigationThemeTransition</c> 据导航类型选方向）和真正的 Back 语义
    /// （BackStack 出栈，而不是往前再压一页）。用 Navigate 模拟的话，这些差异一个都拿不到。
    /// <para>
    /// <b>声音：返回本身是静音的</b>，除了按钮那声自动的 <c>Invoke</c>。
    /// <c>Frame.GoBack()</c> 自己不播 <c>GoBack</c> 音——查 WinUI 2 源码可证：
    /// <c>NavigationView.cpp</c> 里 <c>ElementSound</c> 零命中，<c>OnBackButtonClicked</c>
    /// 只抛 <c>BackRequested</c>，官方模板 handler 也只调 <c>ContentFrame.GoBack()</c>。
    /// <b>微软官方的 Reactor 同样零声音</b>（<c>src/Reactor/Core/Element.NavigationView.cs</c>
    /// 的 <c>__BackRequestedTrampoline</c> 只有一行转发，不碰 <c>ElementSound</c>），
    /// 所以框架层面不该替应用代播。
    /// <para>
    /// 应用若要跟进官方声音指南（返回时出一声 <c>GoBack</c>），自己显式播一次即可，
    /// 但有两个坑：<c>ElementSoundPlayer</c> 在 <c>Windows.UI.Xaml</c> 命名空间，
    /// <b>不在</b> <c>Windows.UI.Xaml.Controls</c>（写成后者报 CS0234，报错容易被误读成
    /// "这个投影程序集里没有该类型"）；另外不用自己判开关，<c>Play</c> 内部会看
    /// <c>ElementSoundPlayer.State</c>，不是 <c>On</c> 时它自己不发声。
    /// </para>
    /// </para>
    /// </para>
    /// <para>
    /// 负数（默认 <c>-1</c>）表示"不参与导航栈"：一律走 Navigate，且每次都会清掉
    /// BackStack（因为没人 GoBack，留着就是泄漏）。给不需要返回语义的页面容器用。
    /// </para>
    /// </remarks>
    public int StackDepth { get; init; } = -1;
}
