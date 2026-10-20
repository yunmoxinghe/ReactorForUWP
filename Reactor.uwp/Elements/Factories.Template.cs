using System;
using System.Collections.Generic;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml.Controls;
using MuxControls = Microsoft.UI.Xaml.Controls;

using Microsoft.UI.Reactor.Navigation;

namespace Microsoft.UI.Reactor;

/// <summary>
/// WinUI 模板向元素的工厂方法（<see cref="Factories"/> 的 partial 延续）。
/// 命名对齐官方 Dsl：控件名即方法名。
/// </summary>
public static partial class Factories
{
    // ── 链接与图标 ─────────────────────────────────────────────

    /// <summary>超链接按钮（纯文本）。<paramref name="navigateUri"/> 非空时点击由系统打开浏览器。</summary>
    public static HyperlinkButtonElement HyperlinkButton(
        string label,
        Action? onClick = null,
        string? navigateUri = null) =>
        new(label, null, navigateUri, onClick);

    /// <summary>超链接按钮（任意内容，例如 FontIcon + TextBlock）。</summary>
    public static HyperlinkButtonElement HyperlinkButton(
        Element content,
        Action? onClick = null,
        string? navigateUri = null) =>
        new(null, content, navigateUri, onClick);

    /// <summary>字体图标（Segoe Fluent Icons glyph，如 <c>"\uE80F"</c>）。</summary>
    public static FontIconElement FontIcon(string glyph, string? fontFamily = null, double? fontSize = null) =>
        new(glyph) { FontFamily = fontFamily, FontSize = fontSize };

    /// <summary>位图图标（ms-appx 相对路径、包内绝对 URI，或拿 <c>Package.Current.Logo</c> 的结果）。</summary>
    /// <remarks>
    /// <b>不要给它设 <c>Width</c> / <c>Height</c>。</b>
    /// <c>BitmapIcon</c> 不像 <c>Image</c> 那样把位图<b>缩放</b>适配到给定尺寸 ——
    /// 它按原图 1:1 画，设了尺寸等于把原图<b>裁</b>出一个角。给 106px 的
    /// <c>SmallTile.scale-150.png</c> 设 20×20，看到的就是被裁秃的一小块，
    /// 症状很像"图标缩没了"，于是容易误判成尺寸不够去调大 —— 越调越错。
    /// 缩放是宿主的事（<c>SettingsCard</c> 的 HeaderIcon 展示器等），这里别插手。
    /// <para>
    /// 真出现"图标小到看不见"，先怀疑 <c>UriSource</c> 没加载成功（见
    /// <c>Internal/PackUri.cs</c>）：URI 非法时是<b>静默失败</b>，不抛异常。
    /// </para>
    /// </remarks>
    public static BitmapIconElement BitmapIcon(string uriSource, bool showAsMonochrome = true) =>
        new(uriSource) { ShowAsMonochrome = showAsMonochrome };

    /// <summary>
    /// 位图图标的 <see cref="Uri"/> 写法 —— 官方那一侧的参数类型就是
    /// <c>System.Uri</c>（<c>BitmapIconData(global::System.Uri Source, bool ShowAsMonochrome)</c>，
    /// 见官方 <c>src/Reactor/Core/Element.cs:2849</c>），参数名也叫 <c>source</c>。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>为什么两边都留着。</b>我们的字符串重载不是历史包袱，是 UWP 的现实：
    /// 纯代码里 <c>Package.Current.Logo</c> 交出来的是 <c>file:///…</c>，
    /// 相对路径 <c>"Assets/Logo.png"</c> 更是 XAML 解析器才会补全的东西
    /// ——这些都要过 <c>Internal/PackUri.cs</c> 那道归一化（见上方注释）。
    /// 官方那侧没有这个问题（它给的本来就是 <c>Uri</c>，且 WinUI 3 的
    /// <c>BitmapIcon.UriSource</c> 直接收）。所以这不是"两种写法"，是
    /// <b>两种输入</b>，各对应一侧的坑。
    /// </para>
    /// <para>
    /// <b><c>Uri</c> 重载不绕过归一化。</b>取 <c>OriginalString</c> 交给同一条
    /// <c>Internal/PackUri.cs</c> 通道：<c>new Uri("Assets/x.png")</c> 这种
    /// <c>UriKind.Relative</c> 的输入、以及 <c>file:///</c> 指进安装目录的输入，
    /// 仍旧按 <c>ms-appx:</c> 补全/映射。写"把 <c>Uri</c> 直接塞给控件"看似更短，
    /// 但那样官方搬过来的 <c>BitmapIcon(new Uri("Assets/x.png"))</c> 会变成
    /// 静默不显示 —— 与 <see cref="BitmapIcon(string)"/> 的字符串重载行为不一致，
    /// 而同一个调用点两种写法行为不一致，是比缺口更难查的东西。
    /// </para>
    /// </remarks>
    public static BitmapIconElement BitmapIcon(Uri source, bool showAsMonochrome = true) =>
        new(source?.OriginalString ?? string.Empty) { ShowAsMonochrome = showAsMonochrome };

    /// <summary>
    /// 位图图标（WinUI 2 的 <c>ImageIcon</c>）：一张彩色图当图标，<b>会按尺寸缩放</b>。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="BitmapIcon"/> 之别见 <see cref="ImageIconElement"/>：
    /// 那个是单色化 + 1:1 画，这个是原色 + 缩放。
    /// </remarks>
    public static ImageIconElement ImageIcon(string uriSource) => new(uriSource);

    /// <summary>
    /// <see cref="ImageIcon"/> 的 <see cref="Uri"/> 写法，与
    /// <see cref="BitmapIcon(Uri, bool)"/> 同一个理由（官方参数类型是 <c>System.Uri</c>、
    /// 名字是 <c>source</c>；归一化同样不绕过）。
    /// </summary>
    public static ImageIconElement ImageIcon(Uri source) => new(source?.OriginalString ?? string.Empty);

    /// <summary>
    /// 符号图标：<paramref name="symbol"/> 用官方 <c>Symbol</c> 枚举里那批常用符号
    /// （<c>Symbol.Copy</c> / <c>Symbol.Delete</c> …），不必记 Segoe MDL2 码位。
    /// </summary>
    /// <remarks>与 <see cref="FontIcon"/> 的关系见 <see cref="SymbolIconElement"/>。</remarks>
    public static SymbolIconElement SymbolIcon(Symbol symbol) => new(symbol);

    // ── 独立图标（官方 Icon 族） ──────────────────────────────

    /// <summary>
    /// 独立图标元素：把一份 <see cref="IconData"/> 立起来当内容用
    /// （官方 <c>Elements/Dsl.cs:1956</c>，逐字同形）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>为什么要有这一条</b>：官方除了"图标槽"（菜单项、按钮等的 <c>Icon</c> 字段收
    /// <c>IconData</c>）之外，还把图标当<b>普通内容</b>用——<c>VStack { Icon("Home"), Text("首页") }</c>
    /// 这种写法要的是站在可视树里的一个元素。迁移语料里真出现的是
    /// <c>Icon(icon).AccessibilityHidden()</c>（apps/a11y-showcase/App.cs）。
    /// </para>
    /// <para>
    /// <b>返回类型写成 <c>Core.IconElement</c>，不是笔误</b>：本文件同时
    /// using <c>Windows.UI.Xaml.Controls</c>（要 <see cref="Symbol"/>）与
    /// <c>Microsoft.UI.Reactor.Core</c>，裸写 <c>IconElement</c> 就是 CS0104 歧义名
    /// ——我们这条记录与平台 <c>Windows.UI.Xaml.Controls.IconElement</c> 同名。
    /// 官方遇到同一件事，它的写法也是 <c>Core.IconElement</c>（那边"WinUI"是平台别名）。
    /// </para>
    /// <para>
    /// <b>与上面四条老工厂的分别</b>：<c>FontIcon</c> / <c>BitmapIcon</c> / <c>ImageIcon</c> /
    /// <c>SymbolIcon</c> 在我们这儿返回<b>元素</b>（老的"图标即元素"模型），
    /// 而官方同名工厂返回的是 <see cref="IconData"/>（<c>Dsl.cs:1940-1952</c>）——
    /// 这是两套模型，不是重载关系，搬过来时赋给 <c>Element</c> 槽会 CS1503。
    /// 那笔账记在 <c>docs/parity/api-gap.md</c> 的图标模型分歧里，本轮只<b>增</b>官方这三条、
    /// 不动老的四条（动了就是把示例里所有图标槽一次性打散）。
    /// </para>
    /// </remarks>
    public static Core.IconElement Icon(IconData data) => new(data);

    /// <summary>符号枚举版独立图标（官方 <c>Dsl.cs:1959</c>：枚举名转成 <see cref="SymbolIconData"/>）。</summary>
    /// <remarks>
    /// 官方把枚举<b>名字</b>存进数据（<c>symbol.ToString()</c>），不是码位——所以物化时
    /// 靠符号名查字体表，查不到降级为占位符号；这条口径与
    /// <c>Internal/Handlers.Icons.cs</c> 的 <c>IconResolver.ResolveSymbolFontFamily</c> 是一对。
    /// </remarks>
    public static Core.IconElement Icon(Symbol symbol) => new(new SymbolIconData(symbol.ToString()));

    /// <summary>符号名版独立图标（官方 <c>Dsl.cs:1962</c>，如 <c>Icon("Home")</c>）。</summary>
    /// <remarks>
    /// 参数字符串按<b>符号名</b>解释，不是 glyph；名字认不出来时 <c>ResolveIconString</c>
    /// 退化成把它当字形画（官方同一处理），所以这条永远不会因为拼错而抛异常。
    /// </remarks>
    public static Core.IconElement Icon(string symbol) => new(new SymbolIconData(symbol));

    // ── 面包屑 ────────────────────────────────────────────────

    /// <summary>WinUI 2 的 BreadcrumbBar：字符串路径。</summary>
    public static BreadcrumbBarElement BreadcrumbBar(
        IReadOnlyList<string> items,
        Action<int>? onItemClicked = null,
        double? itemFontSize = null,
        string? itemStyleKey = null) =>
        new(items)
        {
            OnItemClicked = onItemClicked,
            ItemFontSize = itemFontSize,
            ItemStyleKey = itemStyleKey,
        };

    /// <summary><see cref="BreadcrumbBar(IReadOnlyList{string}, Action{int}, double?, string?)"/> 的 params 重载。</summary>
    public static BreadcrumbBarElement BreadcrumbBar(
        Action<int>? onItemClicked,
        double? itemFontSize = null,
        string? itemStyleKey = null,
        params string[] items) =>
        new(items)
        {
            OnItemClicked = onItemClicked,
            ItemFontSize = itemFontSize,
            ItemStyleKey = itemStyleKey,
        };

    // ── 展开器 ────────────────────────────────────────────────

    /// <summary>
    /// WinUI 2 的 Expander。
    /// 注意 WinUI 2 的 Expander 没有 Items 集合（那是 WinUI 3 的能力），
    /// 需要"展开区放多张卡片"时用 <see cref="SettingsExpander"/>。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b><paramref name="onIsExpandedChanged"/> 一给，这张卡片就从"默认值"换成"受控"。</b>
    /// 判据与写回规则都在 <c>ExpanderElement.OnIsExpandedChanged</c> 的注释里，
    /// 这里只说调用点该怎么写：<c>isExpanded</c> 与回调<b>要成对</b>——
    /// 回调把新值写进 state，<c>isExpanded</c> 从同一个 state 读回来。
    /// 只给回调不给 <c>isExpanded</c>（它于是恒为 <c>false</c>）会被判成受控，
    /// 用户一点开、下一轮重渲染就合上：这不是 bug，是受控语义本身，
    /// 但它是这次改动新出现的坑，所以写在这儿。
    /// </para>
    /// <para>
    /// <b>参数位次与官方不同，这一条是刻意的。</b>官方是
    /// <c>Expander(header, content, isExpanded, onIsExpandedChanged)</c>
    /// （<c>src/Reactor/Elements/Dsl.cs:612</c>），第四个位置就是回调；
    /// 我们把官方没有的 <c>headerIcon</c> 占在第四位、回调放第五位。
    /// 换成官方那个次序会<b>破坏</b>现有按位置传 <c>headerIcon</c> 的调用点，
    /// 而官方给的两个位置参数（header、content）和具名写法两边都成立——
    /// 所以具名迁移无损，只有"四个都按位置"这一种写法要改。
    /// </para>
    /// </remarks>
    public static ExpanderElement Expander(
        string? header = null,
        Element? content = null,
        bool isExpanded = false,
        Element? headerIcon = null,
        Action<bool>? onIsExpandedChanged = null) =>
        new(header, content)
        {
            IsExpanded = isExpanded,
            HeaderIcon = headerIcon,
            OnIsExpandedChanged = onIsExpandedChanged,
        };

    // ── 设置卡片（CommunityToolkit）───────────────────────────

    /// <summary>设置页的一行设置项。</summary>
    /// <remarks>
    /// <para>
    /// <b><paramref name="isClickEnabled"/> 不给时的默认，与官方相反，而且是有意的。</b>
    /// 官方那份是 Toolkit <c>SettingsCard</c> 的直包装（工厂由
    /// <c>Reactor.Wrappers.Generator</c> 从控件的依赖属性生成），所以
    /// <c>IsClickEnabled</c> 保持控件自己的默认 <c>false</c>：只给 <c>onClick</c>
    /// 不给 <c>isClickEnabled: true</c>，点击<b>收不到</b>——官方自己的示例
    /// （<c>samples/apps/wct-controls/Program.cs</c>）就是两个一起写的。
    /// 我们这一侧默认<b>给了 <c>onClick</c> 就算要点</b>，理由写在
    /// <c>docs/official-parity.md</c> 的"有意偏离"那一节，不是疏忽：
    /// Toolkit 的 <c>IsClickEnabled=false</c> 会让这张卡片在 UIA 里退化成
    /// 不可交互的分组（见 <c>UwpApp/LabPages.cs</c> 里那段取证注释），
    /// "能点、但辅助技术看不见它是个按钮"比"多写一个参数"严重。
    /// </para>
    /// <para>
    /// <b>迁移方向要留神。</b>从我们这里搬<b>到</b>官方：只写 <c>onClick</c> 的调用点
    /// 两边都编得过，到官方那一侧会静默失灵——那是这一处偏离唯一的代价，
    /// 也是它必须留在文档里的原因。反向（官方→我们）没有这个问题。
    /// 显式给 <c>isClickEnabled: false</c> 可以逐点取消这层默认。
    /// </para>
    /// </remarks>
    public static SettingsCardElement SettingsCard(
        string? header = null,
        Element? content = null,
        string? description = null,
        Element? headerIcon = null,
        SettingsCardContentAlignment contentAlignment = SettingsCardContentAlignment.Right,
        Action? onClick = null,
        bool? isClickEnabled = null) =>
        new(header, content)
        {
            Description = description,
            HeaderIcon = headerIcon,
            ContentAlignment = contentAlignment,
            OnClick = onClick,
            IsClickEnabled = isClickEnabled,
        };

    /// <summary>可展开的设置卡片；<paramref name="items"/> 里的每一项成为展开区里的一张卡片。</summary>
    public static SettingsExpanderElement SettingsExpander(
        string? header = null,
        Element? content = null,
        string? description = null,
        Element? headerIcon = null,
        bool isExpanded = false,
        SettingsCardContentAlignment contentAlignment = SettingsCardContentAlignment.Right,
        params Element?[] items) =>
        new(header, content, FilterChildren(items))
        {
            Description = description,
            HeaderIcon = headerIcon,
            IsExpanded = isExpanded,
            ContentAlignment = contentAlignment,
        };

    // ── 虚拟化列表 ────────────────────────────────────────────

    /// <summary>
    /// 虚拟化列表：只为可视区域（含上下缓冲）创建真实控件，滚出视野即卸载。
    /// </summary>
    /// <param name="items">数据源（任意对象）。</param>
    /// <param name="itemTemplate">项 → 元素树的构建委托（第二参数是下标）。</param>
    /// <param name="itemHeight">项高度（等高是该实现的前提）。</param>
    /// <param name="height">容器高度；null 表示撑满父容器。</param>
    /// <param name="buffer">视窗外额外渲染的项数（上下各 buffer 项）。</param>
    /// <param name="itemKey">
    /// 项的稳定身份选择器。数据源会发生插入/删除/移动时<b>必须</b>给，
    /// 否则下标位移会让已挂载的项拿错内容；只追加或整体替换的场景可以不给。
    /// </param>
    public static VirtualizingListElement VirtualizingList(
        IReadOnlyList<object?> items,
        Func<object?, int, Element> itemTemplate,
        double itemHeight,
        double? height = null,
        int buffer = 4,
        Func<object?, object?>? itemKey = null) =>
        new(items, itemTemplate, itemHeight) { Height = height, Buffer = buffer, ItemKey = itemKey };

    // ── 弹窗 ──────────────────────────────────────────────────

    /// <summary>
    /// 模态弹窗（<see cref="ContentDialogElement"/>）。
    /// 声明完交给 <see cref="ReactorDialog.ShowAsync"/> 弹出：
    /// <c>await ReactorDialog.ShowAsync(ContentDialog("标题", "是否允许？", primaryButtonText: "是"))</c>。
    /// </summary>
    public static ContentDialogElement ContentDialog(
        string? title = null,
        string? message = null,
        Element? content = null,
        string? primaryButtonText = null,
        string? secondaryButtonText = null,
        string? closeButtonText = null,
        ContentDialogButton defaultButton = ContentDialogButton.Primary,
        bool fullSizeDesired = false,
        bool isPrimaryButtonEnabled = true,
        bool isSecondaryButtonEnabled = true,
        double? messageFontSize = null,
        Action<ContentDialogResult>? onResult = null) =>
        new(title, content, message)
        {
            PrimaryButtonText = primaryButtonText,
            SecondaryButtonText = secondaryButtonText,
            CloseButtonText = closeButtonText,
            DefaultButton = defaultButton,
            FullSizeDesired = fullSizeDesired,
            IsPrimaryButtonEnabled = isPrimaryButtonEnabled,
            IsSecondaryButtonEnabled = isSecondaryButtonEnabled,
            MessageFontSize = messageFontSize,
            OnResult = onResult,
        };

    // ── 页面容器 ──────────────────────────────────────────────

    /// <summary>
    /// 内容页容器（对应 XAML 的 Frame）。
    /// </summary>
    /// <param name="transition">页面切换过渡（默认淡入上移）。</param>
    /// <param name="stackDepth">
    /// 当前页面栈深度（<c>1</c> = 只有起始页）。它只用来判断**方向**：深度比上一次小
    /// 就是返回，走官方 <c>Frame.GoBack()</c>（反向过渡 + 真正的 Back 栈语义）；
    /// 否则走 <c>Frame.Navigate(...)</c>。不传（默认 <c>-1</c>）则一律按前进处理。
    /// </param>
    /// <param name="onNavigatedState">
    /// 每次导航完成后回报 <see cref="Frame"/> 的<b>真实</b>栈状态（含首次挂载那一次）。
    /// 拿它驱动 <c>NavigationView.IsBackEnabled</c>，按钮的可用性就等于真实能力，
    /// 而不是"组件以为栈有多深"——对齐官方 <c>NavigationHandle</c> 的
    /// <c>CanGoBack</c> 只读属性 + <c>Navigated</c> 事件。
    /// <para>
    /// <b>它以前叫 <c>onNavigated</c></b>：官方把 <c>OnNavigated</c> 这个名字给了
    /// <c>Action&lt;Type&gt;</c>（导航完成后收到目标类型，<c>Element.cs:7517</c>），
    /// 两个载荷共用一个名字就是"官方代码搬过来编得过、语义却是我们的"那种假对齐，
    /// 所以这条改名让位。<b>破坏性变更</b>：按位置传的调用点不受影响，
    /// 用 <c>onNavigated:</c> 具名传的要跟着改。
    /// </para>
    /// </param>
    public static FrameElement Frame(
        Element? content,
        PageTransition transition = PageTransition.Entrance,
        int stackDepth = -1,
        Action<FrameNavState>? onNavigatedState = null) =>
        new(content)
        {
            Transition = transition,
            StackDepth = stackDepth,
            OnNavigatedState = onNavigatedState,
        };

    /// <summary>
    /// 挂载时导航到 <paramref name="sourcePageType"/> 一次的 WinUI/UWP <c>Frame</c>
    /// （逐字对齐官方 <c>Dsl.cs:1843-1848</c> 的 <c>Frame(Type?, object?)</c>）。
    /// </summary>
    /// <remarks>
    /// <c>Frame</c> 是给"本来就有 <c>.xaml</c> 文件"的页面做互操作用的。只在 C# 里声明的
    /// <c>Page</c> 不在 XAML 编译器生成的那份元数据里，UWP 解析不了它；官方因此拒绝这种导航、
    /// 把它报进 <c>.NavigationFailed(...)</c>，而不是放任进程崩溃。我们照搬，并且实测确认
    /// 这条拒绝在 UWP 上是<b>必需的</b>：硬导航会让进程终结在 <c>coreclr.dll</c> 里
    /// （2026-10-21 本机两次复现同一偏移，见 <c>Hosting/FrameNavigation.cs</c> 的 F1）。
    /// <para>
    /// 应用内部的导航请用 <c>UseNavigation&lt;TRoute&gt;</c> 配 <c>NavigationHost</c>，
    /// 它不需要 XAML、不需要 <c>Page</c> 子类、也不需要无参构造。
    /// </para>
    /// <para>
    /// <b>两个重载怎么分流</b>：第一个参数是 <c>Element?</c>（上面那条）还是 <c>Type?</c>
    /// （这条），编译器按实参类型选，<c>Frame(myElement)</c> 与 <c>Frame(typeof(SomePage))</c>
    /// 各走各的。<c>Frame()</c> 只落在这一条（那条首参无默认值）。唯一会撞 CS0121 二义性的是
    /// <c>Frame(null)</c>——真要写空容器请用 <c>Frame()</c>。
    /// </para>
    /// </remarks>
    public static FrameElement Frame(
        Type? sourcePageType = null,
        object? navigationParameter = null) =>
        new() { SourcePageType = sourcePageType, NavigationParameter = navigationParameter };


    // ── 导航宿主（自包含栈路线）──────────────────────────────

    /// <summary>
    /// 导航宿主：按 <paramref name="nav"/> 的<b>当前路由</b>渲染 <paramref name="routeMap"/>
    /// 对应的页面（逐字对齐官方 <c>NavigationHost&lt;TRoute&gt;(nav, routeMap)</c>）。
    /// </summary>
    /// <remarks>
    /// 路由状态全部在 <paramref name="nav"/> 里，宿主只负责"把当前路由变成界面"，
    /// 不碰 XAML <c>Frame</c>——所以框架里只有<b>一套</b>栈。
    /// <para>
    /// 典型用法：<c>NavigationHost(nav, r => r switch { "home" =&gt; HomePage(), ... })</c>，
    /// 外层再把 <c>nav.CanGoBack</c> 喂给 <c>NavigationView</c> 的 <c>IsBackEnabled</c>、
    /// <c>nav.GoBack()</c> 挂到 <c>OnBackRequested</c>。
    /// </para>
    /// <para>
    /// <b>过渡与缓存</b>：与官方一致，工厂只收两个参数，<c>Transition</c> /
    /// <c>CacheMode</c> / <c>CacheSize</c> 用 <c>with { }</c> 设置，例如
    /// <c>NavigationHost(nav, map) with { CacheMode = NavigationCacheMode.Enabled, CacheSize = 5 }</c>。
    /// </para>
    /// </remarks>
    /// <param name="nav">导航句柄（由 <c>UseNavigation</c> 创建）。</param>
    /// <param name="routeMap">路由 → 页面元素。</param>
    public static NavigationHostElement NavigationHost<TRoute>(
        NavigationHandle<TRoute> nav,
        Func<TRoute, Element> routeMap)
        where TRoute : notnull =>
        new NavigationHostElement(nav, route => routeMap((TRoute)route))
        // 与官方工厂末尾的 .Provide(...) 同一件事：把句柄发布到 Context，
        // 否则子组件里无参的 UseNavigation<TRoute>() 找不到祖先句柄会直接抛异常，
        // 而"子组件取祖先句柄"正是官方文档给的主用法。缺这一行，
        // 从官方搬过来的组件树会在第一次跨组件导航时崩。
        .Provide(NavigationContext<TRoute>.Instance, nav);

    // ── 导航视图（模板向重载）─────────────────────────────────

    /// <summary>
    /// NavigationView：显式指定菜单显示方式、返回按钮与回调。
    /// 默认 <c>NavigationViewPaneDisplayMode.Left</c>（WinUI 设置类 App 的标准形态）。
    /// </summary>
    /// <remarks>
    /// <b>这是本库自己的模板向工厂，官方没有这条</b>（官方只有
    /// <c>NavigationView(menuItems, content)</c> 那条工厂 + 一族 fluent）。
    /// 留它是因为仓库里已有的模板向调用点都用它，而它有两处<b>故意</b>与记录不同：
    /// <list type="bullet">
    /// <item><description><c>paneDisplayMode</c> 默认给 <c>Left</c>，而记录的默认是
    /// 控件的 <c>Auto</c>——模板向工厂要的是"设置类 App 的样子"，
    /// 但<b>这条不改官方语义</b>：直接 <c>new NavigationViewElement(...)</c> 或用官方
    /// 工厂的作者拿到的是 <c>Auto</c>，与官方一致。</description></item>
    /// <item><description><c>header:</c> 收 <c>string</c>，记录上的 <c>Header</c>
    /// 是 <c>Element?</c>。这里把字符串包成文本元素（走 <c>Factories.cs</c> 的
    /// <c>HeaderText(header)</c> 这唯一一处转换），
    /// 为的是让已有的 <c>header: "选一天"</c> 那一族调用点不用改；
    /// 官方那侧要给富内容就直接写 <c>Header = VStack(...)</c>。</description></item>
    /// </list>
    /// </remarks>
    /// <param name="paneDisplayMode">面板显示方式；这里默认 <c>Left</c>（记录的默认是 <c>Auto</c>，理由见上）。</param>
    /// <param name="onItemInvoked">
    /// 点击回调，收的是<b>可选中序列的序号</b>（落 <see cref="NavigationViewElement.OnItemInvokedIndex"/>，
    /// 不是官方那条按身份的 <see cref="NavigationViewElement.OnItemInvoked"/>）。
    /// </param>
    public static NavigationViewElement NavigationView(
        Element? content,
        IReadOnlyList<NavigationViewItemData> menuItems,
        MuxControls.NavigationViewPaneDisplayMode paneDisplayMode = MuxControls.NavigationViewPaneDisplayMode.Left,
        int selectedIndex = 0,
        Action<int>? onSelectedIndexChanged = null,
        Action<int>? onItemInvoked = null,
        Action? onBackRequested = null,
        MuxControls.NavigationViewBackButtonVisible isBackButtonVisible = MuxControls.NavigationViewBackButtonVisible.Auto,
        bool isBackEnabled = false,
        bool isSettingsVisible = true,
        string? header = null,
        AutoSuggestBoxElement? searchBox = null,
        bool isPaneToggleButtonVisible = true,
        string? paneTitle = null,
        double? compactModeThresholdWidth = null,
        double? expandedModeThresholdWidth = null) =>
        new(menuItems, content)
        {
            PaneDisplayMode = paneDisplayMode,
            SelectedIndex = selectedIndex,
            OnSelectedIndexChanged = onSelectedIndexChanged,
            OnItemInvokedIndex = onItemInvoked,
            OnBackRequested = onBackRequested,
            IsBackButtonVisible = isBackButtonVisible,
            IsBackEnabled = isBackEnabled,
            IsSettingsVisible = isSettingsVisible,
            Header = HeaderText(header),
            AutoSuggestBox = searchBox,
            IsPaneToggleButtonVisible = isPaneToggleButtonVisible,
            PaneTitle = paneTitle,
            CompactModeThresholdWidth = compactModeThresholdWidth ?? double.NaN,
            ExpandedModeThresholdWidth = expandedModeThresholdWidth ?? double.NaN,
        };
}
