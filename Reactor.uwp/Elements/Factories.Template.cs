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
    /// 位图图标（WinUI 2 的 <c>ImageIcon</c>）：一张彩色图当图标，<b>会按尺寸缩放</b>。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="BitmapIcon"/> 之别见 <see cref="ImageIconElement"/>：
    /// 那个是单色化 + 1:1 画，这个是原色 + 缩放。
    /// </remarks>
    public static ImageIconElement ImageIcon(string uriSource) => new(uriSource);

    /// <summary>
    /// 符号图标：<paramref name="symbol"/> 用官方 <c>Symbol</c> 枚举里那批常用符号
    /// （<c>Symbol.Copy</c> / <c>Symbol.Delete</c> …），不必记 Segoe MDL2 码位。
    /// </summary>
    /// <remarks>与 <see cref="FontIcon"/> 的关系见 <see cref="SymbolIconElement"/>。</remarks>
    public static SymbolIconElement SymbolIcon(Symbol symbol) => new(symbol);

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
    public static ExpanderElement Expander(
        string? header = null,
        Element? content = null,
        bool isExpanded = false,
        Element? headerIcon = null) =>
        new(header, content)
        {
            IsExpanded = isExpanded,
            HeaderIcon = headerIcon,
        };

    // ── 设置卡片（CommunityToolkit）───────────────────────────

    /// <summary>设置页的一行设置项。</summary>
    public static SettingsCardElement SettingsCard(
        string? header = null,
        Element? content = null,
        string? description = null,
        Element? headerIcon = null,
        SettingsCardContentAlignment contentAlignment = SettingsCardContentAlignment.Right,
        Action? onClick = null) =>
        new(header, content)
        {
            Description = description,
            HeaderIcon = headerIcon,
            ContentAlignment = contentAlignment,
            OnClick = onClick,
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
    /// <param name="onNavigated">
    /// 每次导航完成后回报 <see cref="Frame"/> 的<b>真实</b>栈状态（含首次挂载那一次）。
    /// 拿它驱动 <c>NavigationView.IsBackEnabled</c>，按钮的可用性就等于真实能力，
    /// 而不是"组件以为栈有多深"——对齐官方 <c>NavigationHandle</c> 的
    /// <c>CanGoBack</c> 只读属性 + <c>Navigated</c> 事件。
    /// </param>
    public static FrameElement Frame(
        Element? content,
        PageTransition transition = PageTransition.Entrance,
        int stackDepth = -1,
        Action<FrameNavState>? onNavigated = null) =>
        new(content)
        {
            Transition = transition,
            StackDepth = stackDepth,
            OnNavigated = onNavigated,
        };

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
    /// 默认 <see cref="NavPaneDisplayMode.Left"/>（WinUI 设置类 App 的标准形态）。
    /// </summary>
    public static NavigationViewElement NavigationView(
        Element? content,
        IReadOnlyList<NavigationViewItemData> menuItems,
        NavPaneDisplayMode paneDisplayMode = NavPaneDisplayMode.Left,
        int selectedIndex = 0,
        Action<int>? onSelectedIndexChanged = null,
        Action<int>? onItemInvoked = null,
        Action? onBackRequested = null,
        NavBackButtonVisible isBackButtonVisible = NavBackButtonVisible.Auto,
        bool isBackEnabled = false,
        bool isSettingsVisible = true,
        string? header = null,
        Element? searchBox = null,
        bool isPaneToggleButtonVisible = true,
        string? paneTitle = null,
        double? compactModeThresholdWidth = null,
        double? expandedModeThresholdWidth = null) =>
        new(content, menuItems)
        {
            PaneDisplayMode = paneDisplayMode,
            SelectedIndex = selectedIndex,
            OnSelectedIndexChanged = onSelectedIndexChanged,
            OnItemInvoked = onItemInvoked,
            OnBackRequested = onBackRequested,
            IsBackButtonVisible = isBackButtonVisible,
            IsBackEnabled = isBackEnabled,
            IsSettingsVisible = isSettingsVisible,
            Header = header,
            SearchBox = searchBox,
            IsPaneToggleButtonVisible = isPaneToggleButtonVisible,
            PaneTitle = paneTitle,
            CompactModeThresholdWidth = compactModeThresholdWidth,
            ExpandedModeThresholdWidth = expandedModeThresholdWidth,
        };
}
