using System;
using System.Collections.Generic;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Navigation;
using MuxControls = Microsoft.UI.Xaml.Controls;

namespace Microsoft.UI.Reactor;

/// <summary>
/// 导航栏 fluent（官方 <c>ElementExtensions.cs:1901-2021</c> 那一族 22 条 +
/// <c>:2044-2076</c> 的 <see cref="WithNavigation{TRoute}"/> 与
/// <c>:2078-2090</c> 的私有 <c>NavigateTo</c>）。
/// </summary>
/// <remarks>
/// <para>
/// <b>这一族 22 条全部声明，一条不出</b>——判据是每条都落在一只真实存在的
/// WinUI 2 依赖属性上（现读 2.8.7 winmd：<c>PaneDisplayMode</c>、<c>PaneTitle</c>、
/// <c>IsBackButtonVisible</c>、<c>IsPaneToggleButtonVisible</c>、<c>IsPaneVisible</c>、
/// <c>AlwaysShowHeader</c>、<c>IsTitleBarAutoPaddingEnabled</c>、<c>SelectionFollowsFocus</c>、
/// <c>OverflowLabelMode</c>、<c>ShoulderNavigationEnabled</c>、<c>OpenPaneLength</c>、
/// <c>CompactPaneLength</c>、<c>CompactModeThresholdWidth</c>、<c>ExpandedModeThresholdWidth</c>、
/// <c>IsPaneOpen</c> 都是属性，四个内容槽（<c>PaneHeader</c> / <c>PaneFooter</c> /
/// <c>PaneCustomContent</c> / <c>ContentOverlay</c>）与 <c>AutoSuggestBox</c> 是控件的内容位，
/// <c>FooterMenuItems</c> 是集合）。这一族没有顶栏那种"落点不存在"的出列项。
/// </para>
/// <para>
/// <b>四个枚举参数用的是平台枚举本身</b>（<c>Microsoft.UI.Xaml.Controls.*</c>），
/// 不是本库另造的同名镜像：官方那边是 <c>WinUI.NavigationViewPaneDisplayMode</c>，
/// 我们这边同名的类型在 WinUI 2 的命名空间里就有，形状逐字相同 ⇒ 官方调用点迁过来
/// 只改命名空间别名，不改成员。镜像枚举从前长在 <c>Elements.New.cs</c> 里，已删——
/// 留着它们的效果是"两条通道各有一个类型，探针把缺成员算成形状差异"，
/// 详见 <c>docs/parity/api-gap.md</c> 的 §24。
/// </para>
/// </remarks>
public static partial class ElementExtensions
{
    // ── NavigationView sugar ────────────────────────────────────────

    /// <summary>面板显示方式（官方 <c>:1903</c>）。</summary>
    public static NavigationViewElement PaneDisplayMode(
        this NavigationViewElement el, MuxControls.NavigationViewPaneDisplayMode mode) =>
        el with { PaneDisplayMode = mode };

    /// <summary>面板标题（官方 <c>:1906</c>）。</summary>
    public static NavigationViewElement PaneTitle(this NavigationViewElement el, string title) =>
        el with { PaneTitle = title };

    /// <summary>
    /// 内置返回键的可见性（官方 <c>:1913</c>）。
    /// </summary>
    /// <remarks>
    /// 与下面那条 <c>bool</c> 重载<b>不是一件事的两个写法</b>：枚举有 <c>Auto</c>
    /// 这一档（让平台决定，Xbox 上不占位），<c>bool</c> 表达不了。默认值判据见
    /// <see cref="NavigationViewElement.IsBackButtonVisible"/>。
    /// </remarks>
    public static NavigationViewElement BackButtonVisible(
        this NavigationViewElement el, MuxControls.NavigationViewBackButtonVisible visible) =>
        el with { IsBackButtonVisible = visible };

    /// <summary>
    /// <c>bool</c> 版返回键可见性（官方 <c>:1922</c>）：<c>true</c> →
    /// <c>Visible</c>，<c>false</c> → <c>Collapsed</c>。
    /// </summary>
    /// <remarks>
    /// 注意这一对映射<b>刻意绕开了 <c>Auto</c></b>：写了这条就没有"让平台决定"，
    /// 想要 <c>Auto</c> 用上面那条枚举重载。
    /// </remarks>
    public static NavigationViewElement BackButtonVisible(this NavigationViewElement el, bool visible) =>
        el with
        {
            IsBackButtonVisible = visible
                ? MuxControls.NavigationViewBackButtonVisible.Visible
                : MuxControls.NavigationViewBackButtonVisible.Collapsed,
        };

    /// <summary>汉堡键（面板开合按钮）的可见性（官方 <c>:1933</c>）。</summary>
    public static NavigationViewElement PaneToggleButtonVisible(this NavigationViewElement el, bool visible) =>
        el with { IsPaneToggleButtonVisible = visible };

    /// <summary>整块面板的可见性；关掉后只剩内容区（官方 <c>:1939</c>，默认 <c>true</c>）。</summary>
    public static NavigationViewElement PaneVisible(this NavigationViewElement el, bool visible = true) =>
        el with { IsPaneVisible = visible };

    /// <summary>Minimal/Compact 形态下页头是否仍显示（官方 <c>:1942</c>，默认 <c>true</c>）。</summary>
    public static NavigationViewElement AlwaysShowHeader(this NavigationViewElement el, bool alwaysShow = true) =>
        el with { AlwaysShowHeader = alwaysShow };

    /// <summary>是否为窗口顶栏预留上方留白（官方 <c>:1945</c>，默认 <c>true</c>）。</summary>
    /// <remarks>
    /// 落点真实：<c>IsTitleBarAutoPaddingEnabled</c> 是真依赖属性，WinUI 2 源码里
    /// <c>NavigationView.cpp:4272</c> 的 <c>UpdateTitleBarPadding</c> 读它。UWP 没有
    /// 顶栏那半（<c>CoreApplicationViewTitleBar.Height</c> 只读），但<b>控件自己预留的
    /// 这块留白是它自己的布局量</b>，与顶栏无关，所以这条接得上——与
    /// <c>TitleBarElement.HeightOption</c> 只接一半不是同一件事。
    /// </remarks>
    public static NavigationViewElement TitleBarAutoPadding(this NavigationViewElement el, bool enabled = true) =>
        el with { IsTitleBarAutoPaddingEnabled = enabled };

    /// <summary>键盘焦点移动是否带动选中（官方 <c>:1948</c>）：<c>true</c> → <c>Enabled</c>。</summary>
    public static NavigationViewElement SelectionFollowsFocus(this NavigationViewElement el, bool follows = true) =>
        el with
        {
            SelectionFollowsFocus = follows
                ? MuxControls.NavigationViewSelectionFollowsFocus.Enabled
                : MuxControls.NavigationViewSelectionFollowsFocus.Disabled,
        };

    /// <summary>Top 形态溢出按钮显示"More"文字还是只留箭头（官方 <c>:1957</c>）。</summary>
    public static NavigationViewElement OverflowLabelMode(
        this NavigationViewElement el, MuxControls.NavigationViewOverflowLabelMode mode) =>
        el with { OverflowLabelMode = mode };

    /// <summary>手柄肩键是否循环选中（官方 <c>:1960</c>）。</summary>
    /// <remarks>
    /// 接得上（<c>ShoulderNavigationEnabled</c> 是真依赖属性），但<b>本机验不了效果</b>：
    /// 没有手柄。这条与 <see cref="OverflowLabelMode"/> 一样只在"声明面"对齐。
    /// </remarks>
    public static NavigationViewElement ShoulderNavigation(
        this NavigationViewElement el, MuxControls.NavigationViewShoulderNavigationEnabled mode) =>
        el with { ShoulderNavigationEnabled = mode };

    /// <summary>面板顶部、菜单项之上的元素（官方 <c>:1963</c>）。</summary>
    public static NavigationViewElement PaneHeader(this NavigationViewElement el, Element header) =>
        el with { PaneHeader = header };

    /// <summary>覆盖在内容区之上的元素（官方 <c>:1966</c>）。</summary>
    public static NavigationViewElement ContentOverlay(this NavigationViewElement el, Element overlay) =>
        el with { ContentOverlay = overlay };

    /// <summary>
    /// 钉在面板底部的菜单项（官方 <c>:1972</c>）。它们与主菜单<b>共用同一条
    /// <c>SelectedTag</c> 命名空间</c>，同名时主菜单那族赢。
    /// </summary>
    public static NavigationViewElement FooterMenuItems(
        this NavigationViewElement el, params NavigationViewItemData[] items) =>
        el with { FooterMenuItems = items };

    /// <summary>面板顶部的搜索框（官方 <c>:1978</c>）。</summary>
    public static NavigationViewElement AutoSuggestBox(this NavigationViewElement el, AutoSuggestBoxElement box) =>
        el with { AutoSuggestBox = box };

    /// <summary>面板底部、菜单项之下的元素（官方 <c>:1981</c>）。</summary>
    public static NavigationViewElement PaneFooter(this NavigationViewElement el, Element footer) =>
        el with { PaneFooter = footer };

    /// <summary>搜索框与菜单项之间的自定义内容（官方 <c>:1984</c>）。</summary>
    public static NavigationViewElement PaneCustomContent(this NavigationViewElement el, Element content) =>
        el with { PaneCustomContent = content };

    /// <summary>展开态面板宽度（官方 <c>:1987</c>）。</summary>
    public static NavigationViewElement OpenPaneLength(this NavigationViewElement el, double length) =>
        el with { OpenPaneLength = length };

    /// <summary>
    /// 受控的面板开合：一条调用同时写 <c>IsPaneOpen</c> 与它的变化回执
    /// （官方 <c>:1993-2005</c>）。
    /// </summary>
    /// <remarks>
    /// <b>回调是必需参数，不是可选糖</b>——官方给的理由（issue #916）：控件会因轻扫关闭、
    /// 因窗口宽度自适应换形态而自己开合面板，用 state 驱动 <c>IsPaneOpen</c> 却不把这些变化
    /// 喂回去，state 就停在旧值，下一次开关写的是控件已经持有的值，现象是"点了没反应"。
    /// 只想声明一个从不变化的面板，就直接用 <see cref="NavigationViewElement.IsPaneOpen"/>
    /// 的初始化器，别用这条。
    /// <para>
    /// 回执的实际落点是<b>依赖属性监视</b>（<c>RegisterPropertyChangedCallback</c> 盯
    /// <c>IsPaneOpenProperty</c>），不是 <c>PaneOpened</c> / <c>PaneClosed</c> 事件；
    /// 机制选择的理由与逐行出处都在 <c>Internal/Handlers.Controls.cs</c> 的 <c>PaneWatch</c> 注释里。
    /// </para>
    /// </remarks>
    public static NavigationViewElement IsPaneOpen(
        this NavigationViewElement el,
        bool isPaneOpen,
        Action<bool> onPaneOpenChanged) =>
        el with { IsPaneOpen = isPaneOpen, OnPaneOpenChanged = onPaneOpenChanged };

    /// <summary>收起态面板宽度（官方 <c>:2007</c>）。</summary>
    public static NavigationViewElement CompactPaneLength(this NavigationViewElement el, double length) =>
        el with { CompactPaneLength = length };

    /// <summary>低于这个窗口宽度就收进 compact 形态（官方 <c>:2010</c>）。</summary>
    public static NavigationViewElement CompactModeThresholdWidth(this NavigationViewElement el, double width) =>
        el with { CompactModeThresholdWidth = width };

    /// <summary>达到这个窗口宽度就自动展开（官方 <c>:2013</c>）。</summary>
    public static NavigationViewElement ExpandedModeThresholdWidth(this NavigationViewElement el, double width) =>
        el with { ExpandedModeThresholdWidth = width };

    // ── NavigationView + NavigationHandle ───────────────────────────

    /// <summary>
    /// 把这个 <c>NavigationView</c> 自动接到一只 <see cref="NavigationHandle{TRoute}"/>：
    /// 按当前路由写 <c>SelectedTag</c>，选中变化时导航，把 <c>OnBackRequested</c> 接到
    /// <c>GoBack</c>，把 <c>IsBackEnabled</c> 接到 <c>CanGoBack</c>。控件推荐的转场一并
    /// 递给导航宿主，于是面板导航走 WinUI 的入场动效、顶部导航按被选项的位置横向滑动
    /// （官方 <c>:2024-2076</c> 的口径）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>选中走的是那条 internal 的带转场通道，公开通道被显式写成 <c>null</c></b>——
    /// 这是官方的设计（<c>ElementExtensions.cs:2030-2036</c> 与 <c>:2060-2071</c>）：
    /// 作者事后自己补一条公开回调就会盖掉自动导航，于是"观察选中"不会跟"接管导航"打架，
    /// 而盖的 direction 是作者赢。落点在
    /// <c>Internal/Handlers.Controls.cs</c> 的派发段（<c>SelectionTag</c> 非空就不走
    /// <c>SelectionTagWithTransition</c>）。<see cref="NavigationViewElement.OnSettingsSelected"/>
    /// 同理。
    /// </para>
    /// <para>
    /// <b>本库比官方多写的一句是 <c>SelectedIndex = -1</c></b>，因为官方只有一条
    /// <c>SelectedTag</c> 通道，而我们有两条并存、tag 为 <c>null</c> 时落回下标
    /// （判据见 <see cref="NavigationViewElement.SelectedIndex"/>）。<c>routeToTag</c>
    /// 对某些路由返回 <c>null</c> 就是"这一路由不该有选中项"，官方那边直接清空；
    /// 不写 <c>-1</c> 的话它会被 <c>SelectedIndex</c> 的默认值 <c>0</c> 顶成
    /// "选中第一项"——那是官网上没有的行为。这一句是把官方的语义翻译到我们的双通道模型上，
    /// 不是新增行为。
    /// </para>
    /// <para>
    /// 内置设置项是<b>选择性接入</b>的：传 <paramref name="settingsRoute"/> 才会因选中而导航。
    /// 它单列一个参数，而不是让 <paramref name="tagToRoute"/> 去认
    /// <see cref="NavigationViewElement.SettingsTag"/>，因为那个委托对拿到手的每个字符串
    /// 都得返回一条路由（调用方通常在不认识时抛），没有"婉拒"这一档。留 <c>null</c> 时
    /// 选中设置项不导航。要让设置项在自己的路由成立时显示为选中，就从
    /// <paramref name="routeToTag"/> 返回 <see cref="NavigationViewElement.SettingsTag"/>。
    /// </para>
    /// </remarks>
    /// <param name="el">要配置的 <see cref="NavigationViewElement"/>。</param>
    /// <param name="nav">从 <c>UseNavigation</c> 拿到的句柄。</param>
    /// <param name="routeToTag">路由 → 菜单项身份。没有对应菜单项的路由返回 <c>null</c>；内置设置项返回 <see cref="NavigationViewElement.SettingsTag"/>。</param>
    /// <param name="tagToRoute">身份 → 路由，供选中变化时使用。<b>永远不会</b>收到 <see cref="NavigationViewElement.SettingsTag"/>：那个值是保留的，走 <paramref name="settingsRoute"/>。所以普通项别拿它当 tag，否则会出现"选中却不导航"。</param>
    /// <param name="settingsRoute">选中内置设置项时要导航到的路由。默认 <c>null</c>＝设置项不参与导航。</param>
    public static NavigationViewElement WithNavigation<TRoute>(
        this NavigationViewElement el,
        NavigationHandle<TRoute> nav,
        Func<TRoute, string?> routeToTag,
        Func<string, TRoute> tagToRoute,
        Func<TRoute>? settingsRoute = null) where TRoute : notnull
    => el with
    {
        SelectedTag = routeToTag(nav.CurrentRoute),
        SelectedIndex = -1,
        IsBackEnabled = nav.CanGoBack,
        OnSelectedTagChanged = null,
        OnSettingsSelected = null,
        OnSelectedTagChangedWithTransition = (tag, transition) =>
        {
            if (tag is not null && tag != NavigationViewElement.SettingsTag)
            {
                NavigateTo(nav, tagToRoute(tag), transition);
            }
        },
        OnSettingsSelectedWithTransition = settingsRoute is null
            ? null
            : transition => NavigateTo(nav, settingsRoute(), transition),
        OnBackRequested = () => nav.GoBack(),
    };

    /// <summary>
    /// 同路由不导航，再把转场包成逐次覆盖（官方 <c>:2078-2090</c> 的私有 helper）。
    /// </summary>
    /// <remarks>
    /// 用 <see cref="EqualityComparer{T}.Default"/> 而不是 <c>Equals</c>：值类型路由
    /// 不该被装箱比较，而引用为 null 的相等判定也要跟着 <c>TRoute</c> 自己的语义走。
    /// <para>
    /// <b><paramref name="transition"/> 为 <c>null</c> 时传的是 <c>null</c> options，
    /// 不是"带一个默认转场的 options"</b>——这条不对称是有后果的：宿主自己的
    /// <c>Transition</c> 排在逐次覆盖之后，塞一个默认值进去就等于顶掉宿主的决定。
    /// 判据同 <c>Core/Element.NavigationView.cs:253-260</c>。
    /// </para>
    /// </remarks>
    private static void NavigateTo<TRoute>(
        NavigationHandle<TRoute> nav,
        TRoute route,
        NavigationTransition? transition = null) where TRoute : notnull
    {
        if (!EqualityComparer<TRoute>.Default.Equals(route, nav.CurrentRoute))
        {
            var options = transition is null
                ? null
                : new NavigateOptions { Transition = transition };
            nav.Navigate(route, options);
        }
    }
}
