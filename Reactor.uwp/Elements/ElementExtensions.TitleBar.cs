using System;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Navigation;

namespace Microsoft.UI.Reactor;

/// <summary>
/// 顶栏 fluent（官方 <c>ElementExtensions.cs:2092-2193</c> 那一族的 12 条）。
/// </summary>
/// <remarks>
/// <para>
/// <b>15 条里声明 12 条，少的两条是刻意少的</b>（<c>Set</c> 那条给了，只是换了参数类型，
/// 见下面第二段）——口径是"接不了的不要声明，让官方调用点在编译期就挂"，
/// 而不是"声明出来空转把调用点顶绿"：
/// <list type="bullet">
/// <item><description><c>AutoRefreshDragRegions(bool)</c>（官方 <c>:2142</c>）——
/// 落点在"控件自己按布局重算拖拽区"这件事上，而 UWP 的 <c>SetTitleBar</c> 没有这件事可做
/// （理由与逐项证据都写在 <see cref="TitleBarElement"/> 的注释里）。
/// 记录成员与这条 fluent 一起不出。</description></item>
/// <item><description><c>NoIcon()</c>（官方 <c>:2133</c>）连带 <c>SuppressIcon</c>——
/// 它压的是"顶栏继承窗口图标"那条默认链（官方 <c>TitleBarIconDefault.cs</c>），
/// UWP 没有窗口图标、本库也没声明 <c>WindowSpec.Icon</c>，默认就是无图标 ⇒
/// 这条改不出可观察结果。同 <c>AutoRefreshDragRegions</c> 一个判据。</description></item>
/// </list>
/// </para>
/// <para>
/// <b>官方 <c>Set(Action&lt;WinUI.TitleBar&gt;)</c>（<c>:2160</c>）给的是
/// <c>Set(Action&lt;Grid&gt;)</c></b>：声明在 <see cref="ElementSetExtensions"/>，
/// 不在本文件（一族一个文件这条与官方不同）。UWP 没有 <c>TitleBar</c> 那只控件、
/// 连形参类型都造不出来，但 <c>TitleBarHandler</c> 挂在一只真实控件上（照官方模板自搭的
/// 那行 <c>Grid</c>），所以逃生阀有等价落点；<b>给不了的原因从来不是"控件类型不存在"，
/// 而是"挂载身份不存在"</b>（这条出列时 <c>SetContractTests</c> 的"有 handler 却不给＝漏"
/// 当场把它报红）。代价：官方调用点里动到 <c>TitleBar</c> 独有成员的，迁过来编译不过——
/// 响的偏离，不是静默失真。同形先例是 <c>TabViewElement</c>（也是自组 <c>Grid</c>）。
/// </para>
/// <para>
/// <b><see cref="Subtitle(TitleBarElement, string)"/> 与本库那条零参
/// <see cref="ElementExtensions.Subtitle{T}(T)"/>（<c>NamedStyles.cs:49</c>，挂
/// <c>SubtitleTextBlockStyle</c>）同名不同事</b>，靠<b>元数</b>区分：
/// <c>.Subtitle()</c> 换样式、<c>.Subtitle("Preview")</c> 写副标题。这与
/// <c>.Header()</c> / <c>.Header("用户名")</c> 是<b>同一处已记的命名分歧</b>
/// （见 <c>ElementExtensions.Header.cs</c> 的头注释），不是本轮新引入的。
/// </para>
/// </remarks>
public static partial class ElementExtensions
{
    /// <summary>副标题（官方 <c>:2094</c>）。与 WinUI 3 控件的 <c>TitleBar.Subtitle</c> 同义。</summary>
    public static TitleBarElement Subtitle(this TitleBarElement el, string subtitle) =>
        el with { Subtitle = subtitle };

    /// <summary>显不显示返回键（官方 <c>:2098</c>）。</summary>
    /// <remarks>
    /// 默认 <c>false</c>，而且<b>显示出来的键不一定可用</b>：可用性是另一条
    /// <see cref="BackButtonEnabled"/>，官方那边没写它就是禁用的（判据见
    /// <see cref="TitleBarElement"/> 的头注释）。这条刻意不"顺手帮作者补上可用"。
    /// </remarks>
    public static TitleBarElement BackButtonVisible(this TitleBarElement el, bool visible) =>
        el with { IsBackButtonVisible = visible };

    /// <summary>返回键可不可用（显示时才算数，官方 <c>:2102</c>）。</summary>
    public static TitleBarElement BackButtonEnabled(this TitleBarElement el, bool enabled) =>
        el with { IsBackButtonEnabled = enabled };

    /// <summary>显不显示面板开合键（汉堡键，官方 <c>:2106</c>）。</summary>
    public static TitleBarElement PaneToggleButtonVisible(this TitleBarElement el, bool visible) =>
        el with { IsPaneToggleButtonVisible = visible };

    /// <summary>中间那格内容（官方 <c>:2110</c>，典型用法是搜索框）。</summary>
    public static TitleBarElement Content(this TitleBarElement el, Element content) =>
        el with { Content = content };

    /// <summary>右端那一格（官方 <c>:2114</c>，典型用法是头像 / 设置）。</summary>
    public static TitleBarElement RightHeader(this TitleBarElement el, Element rightHeader) =>
        el with { RightHeader = rightHeader };

    /// <summary>前导格图标（官方 <c>:2121</c>）。物化成 16×16 的 <c>Viewbox</c> 包 <see cref="Core.IconElement"/>。</summary>
    public static TitleBarElement Icon(this TitleBarElement el, IconData icon) =>
        el with { Icon = icon };

    /// <summary>图片 Uri 版图标（官方 <c>:2125</c>，包成 <see cref="ImageIconData"/>）。</summary>
    public static TitleBarElement Icon(this TitleBarElement el, string imageUri) =>
        el with { Icon = new ImageIconData(new Uri(imageUri)) };

    /// <summary>
    /// 把顶栏的返回键接到导航句柄上（官方 <c>:2150-2158</c>，逐字同形状）。
    /// </summary>
    /// <remarks>
    /// 这是<b>渲染那一刻的一次性快照</b>，官方也是：三条赋值读的都是当帧的
    /// <c>nav.CanGoBack</c>，栈之后再变就得靠组件自己重渲染（<c>UseNavigation</c>
    /// 在栈变化时会通知订阅者重渲染，所以正常用法下看不出来）。
    /// 官方那边写的是 <c>IsBackButtonEnabled = nav.CanGoBack</c>——注意它<b>不是</b>
    /// "有回调就可点"：能返回才可点。这条照抄。
    /// </remarks>
    public static TitleBarElement WithNavigation<TRoute>(
        this TitleBarElement el,
        NavigationHandle<TRoute> nav) where TRoute : notnull
        => el with
        {
            IsBackButtonVisible = nav.CanGoBack,
            IsBackButtonEnabled = nav.CanGoBack,
            OnBackRequested = () => nav.GoBack(),
        };

    /// <summary>
    /// 系统 caption 高度偏好（官方 <c>:2174</c>）。
    /// </summary>
    /// <remarks>
    /// <b>UWP 只接得住控件自身那一半</b>：<c>Tall</c> → 本行 48px，其余 → <c>NaN</c>；
    /// 官方那半"系统 caption 也跟着改"在 UWP 动不了
    /// （<c>CoreApplicationViewTitleBar.Height</c> 只读，写它是 <c>CS0200</c>）。
    /// 逐字判据见 <see cref="TitleBarElement"/>。
    /// </remarks>
    public static TitleBarElement HeightOption(this TitleBarElement el, WindowTitleBarHeight height) =>
        el with { HeightOption = height };

    /// <summary><c>.HeightOption(Tall)</c> 的简写（官方 <c>:2182</c>，含 <c>tall=false</c> 退回 Standard）。</summary>
    public static TitleBarElement Tall(this TitleBarElement el, bool tall = true) =>
        el with { HeightOption = tall ? WindowTitleBarHeight.Tall : WindowTitleBarHeight.Standard };

    /// <summary>
    /// 系统 caption 按钮的明暗偏好（官方 <c>:2192</c>）。
    /// </summary>
    /// <remarks>
    /// 落点是<b>凑出来的</b>：UWP 没有 <c>PreferredTheme</c> 这一个开关，只有
    /// <c>ApplicationViewTitleBar</c> 那一组可写 <c>Color?</c>。上色走
    /// <c>Hosting/ReactorApplication.cs</c> 的 <c>ApplyCaptionColors(bool dark)</c>（:394，
    /// 唯一写入点），<c>CaptionIsDark(declared)</c> 把那四个枚举值折成一个深浅布尔，
    /// 多条顶栏的"最近声明者胜"记在 <c>RecordCaptionTheme</c> 那条表里。
    /// </remarks>
    public static TitleBarElement PreferredTheme(this TitleBarElement el, WindowTitleBarTheme theme) =>
        el with { PreferredTheme = theme };
}
