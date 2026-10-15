using System;
using System.Collections.Generic;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using MuxControls = Microsoft.UI.Xaml.Controls;

namespace Microsoft.UI.Reactor;

// ════════════════════════════════════════════════════════════════════
//  Grid 布局（对齐官方 GridDefinition / GridAttached / GridElement）
// ════════════════════════════════════════════════════════════════════

/// <summary>Grid 的行列定义：强类型 <see cref="GridSize"/> 轨道。</summary>
public record GridDefinition(GridSize[] Columns, GridSize[] Rows);

/// <summary>子元素在 Grid 里的附加位置（对齐官方 GridAttached）。</summary>
public record GridAttached(int Row = 0, int Column = 0, int RowSpan = 1, int ColumnSpan = 1);

/// <summary>二维布局容器，对应 <see cref="Grid"/>（对齐官方 GridElement）。</summary>
public sealed record GridElement(
    GridDefinition Definition,
    IReadOnlyList<Element?> Children) : Element
{
    public double RowSpacing { get; init; }
    public double ColumnSpacing { get; init; }
}

/// <summary>带背景/边框的单子元素容器（对齐官方 BorderElement）。</summary>
public sealed record BorderElement(Element? Child) : Element
{
    public double? CornerRadius { get; init; }
    public Brush? Background { get; init; }
    public Brush? BorderBrush { get; init; }
    public Thickness? BorderThickness { get; init; }
    public Thickness? Padding { get; init; }
}

// ════════════════════════════════════════════════════════════════════
//  输入与选择（对齐官方同名元素）
// ════════════════════════════════════════════════════════════════════

/// <summary>下拉框。SelectedIndex 默认 Unset（非受控，-1 用 <c>Optional&lt;int&gt;.Of(-1)</c>）。</summary>
public sealed record ComboBoxElement(
    string[] Items,
    Optional<int> SelectedIndex = default,
    Action<int>? OnSelectedIndexChanged = null) : Element
{
    public string? PlaceholderText { get; init; }
    public string? Header { get; init; }

    /// <summary>
    /// 可编辑（XAML 的 <c>IsEditable</c>）：收起时那个框变成输入框，可以打字。
    /// </summary>
    /// <remarks>
    /// 打开它<b>不会</b>让 <c>SelectedIndex</c> 变成"文本"——官方把可编辑态的
    /// 文本放在另一个属性（<c>Text</c>）上，<c>SelectedIndex</c> 仍然是下标。
    /// 也就是说：打的字与列表里哪一项匹配，是<b>控件自己</b>去做的匹配，
    /// 我们这一侧能观察的仍然是 <c>SelectedIndex</c>。
    /// 本版没有把 <c>Text</c> 暴露成受控属性，理由与 <c>RichEditBox</c> 那处一样：
    /// "写进去的值"与"回读出来的值"怎么算相等没定，不定之前不装。
    /// </remarks>
    public bool IsEditable { get; init; }

    /// <summary>
    /// 敲字时跳到匹配的项（XAML 的 <c>IsTextSearchEnabled</c>，官方默认 <c>true</c>）。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="IsEditable"/> 是两件事：这一项管的是"敲键盘会不会自动
    /// 跳到列表里匹配的那一项"，<b>可编辑模式下也生效</b>。关掉它只是不再自动跳，
    /// 列表与当前下标都不动。
    /// </remarks>
    public bool IsTextSearchEnabled { get; init; } = true;
}

/// <summary>开关。IsOn 默认 Unset（非受控）。</summary>
public sealed record ToggleSwitchElement(
    Optional<bool> IsOn = default,
    Action<bool>? OnIsOnChanged = null,
    string? OnContent = null,
    string? OffContent = null) : Element
{
    public string? Header { get; init; }
}

/// <summary>单选按钮。IsChecked 默认 Unset（非受控）。</summary>
public sealed record RadioButtonElement(
    string Label,
    Optional<bool> IsChecked = default,
    Action<bool>? OnIsCheckedChanged = null,
    string? GroupName = null) : Element;

/// <summary>WinUI 2 的 RadioButtons 分组控件。</summary>
public sealed record RadioButtonsElement(
    string[] Items,
    Optional<int> SelectedIndex = default,
    Action<int>? OnSelectedIndexChanged = null) : Element
{
    public string? Header { get; init; }
}

// ════════════════════════════════════════════════════════════════════
//  进度与媒体
// ════════════════════════════════════════════════════════════════════

/// <summary>进度条（对应 ProgressBar）。<c>Value</c> 为 null 表示不确定进度。</summary>
public sealed record ProgressElement(double? Value = null) : Element
{
    public bool IsIndeterminate => Value is null;
    public double Minimum { get; init; }
    public double Maximum { get; init; } = 100;
    public bool ShowError { get; init; }
    public bool ShowPaused { get; init; }
}

/// <summary>进度环。<c>Value</c> 为 null 表示不确定进度。</summary>
public sealed record ProgressRingElement(double? Value = null) : Element
{
    public bool IsIndeterminate => Value is null;
    public double Minimum { get; init; }
    public double Maximum { get; init; } = 100;
    public bool IsActive { get; init; } = true;
}

/// <summary>
/// 徽章（WinUI 2.8 的 <c>InfoBadge</c>）：贴在别的控件角落上的一个小圆点 / 数字 / 图标。
/// </summary>
/// <remarks>
/// <b><c>Value = -1</c> 就是官方的"圆点"那一档</b>：不显示数字，只留一个点。
/// 这不是本仓库自己约定的哨兵值，是 <c>InfoBadge</c> 自己的语义（<c>Value</c>
/// 小于 0 时数字区折叠）。
/// <para>
/// <c>Icon</c> 与 <c>Value</c> 是<b>互相替换</b>的两种形态（给了图标就不显示数字），
/// 与官方的 <c>IconSource</c> / <c>Value</c> 两个属性对应。
/// </para>
/// </remarks>
public sealed record InfoBadgeElement : Element
{
    /// <summary>数字；<c>-1</c> = 圆点（不显示数字）。</summary>
    public int Value { get; init; } = -1;

    /// <summary>图标（<c>FontIcon</c> / <c>BitmapIcon</c>）。给了它就不再显示数字。</summary>
    public Element? Icon { get; init; }

    /// <summary>
    /// 预设样式：<c>"Informational"</c> / <c>"Success"</c> / <c>"Warning"</c> /
    /// <c>"Critical"</c> / <c>"Attention"</c>。认不出来时按 <c>Informational</c>。
    /// </summary>
    public string BadgeStyle { get; init; } = "Informational";
}

/// <summary>图片。Source 为字符串（ms-appx / http / 相对路径），运行时解析为 Uri。</summary>
public sealed record ImageElement(string Source) : Element
{
    public double? Width { get; init; }
    public double? Height { get; init; }
    public string? Stretch { get; init; }
}

// ════════════════════════════════════════════════════════════════════
//  集合与导航
// ════════════════════════════════════════════════════════════════════

/// <summary>列表视图（对应 ListView）。Items 为元素数组，每一项成为一个 ListViewItem。</summary>
public sealed record ListViewElement(IReadOnlyList<Element?> Items) : Element
{
    /// <summary>选中项下标。默认 Unset；<c>Optional&lt;int&gt;.Of(-1)</c> 表示清空选择。</summary>
    public Optional<int> SelectedIndex { get; init; } = default;

    public Action<int>? OnSelectedIndexChanged { get; init; }
    public Action<int>? OnItemClick { get; init; }
    public ListViewSelectionMode SelectionMode { get; init; } = ListViewSelectionMode.Single;
    public string? Header { get; init; }
}

/// <summary>网格视图（对应 GridView，横向铺开的列表）。</summary>
public sealed record GridViewElement(IReadOnlyList<Element?> Items) : Element
{
    public Optional<int> SelectedIndex { get; init; } = default;
    public Action<int>? OnSelectedIndexChanged { get; init; }
    public Action<int>? OnItemClick { get; init; }
    public ListViewSelectionMode SelectionMode { get; init; } = ListViewSelectionMode.Single;
    public string? Header { get; init; }
}

/// <summary>导航视图的菜单项数据（对齐官方 NavigationViewItemData）。</summary>
/// <remarks>
/// <para>
/// <b><see cref="Tag"/> 是这一项的选中身份，不是装饰。</b>控件侧的
/// <c>NavigationViewItem.Tag</c> 写的就是 <c>Tag ?? Content</c>（官方
/// <c>Element.NavigationView.cs:406</c> 同一条），所以
/// <see cref="Reactor.Uwp.Internal.NavIdentity"/> 能按它反查选中项。
/// 不给 <c>Tag</c> 时用 <paramref name="Content"/> 兜底——于是<b>两条同文字、
/// 又都没给 Tag 的项会撞成同一个身份</b>，反查只命中第一个。官方的键就是这么拼的，
/// 要区分就自己给一个稳定的 <c>Tag</c>。
/// </para>
/// <para>
/// 别把 <see cref="NavigationViewElement.SettingsTag"/> 用作这里的 <c>Tag</c>：
/// 它能选中（作者项优先于哨兵），但那是保留值，语义会变成"内置设置项"。
/// </para>
/// <para>
/// <b>分区标题与子项是另外两件事，不是 <c>Content</c> 的排版技巧。</b>
/// <see cref="IsHeader"/> 为真时这一项渲染成 <c>NavigationViewItemHeader</c>——
/// <b>不可选中、没有身份</b>（官方 <c>FindItemByTag</c> 只匹配
/// <c>NavigationViewItem</c>，标题直接被跳过；<c>SeedMenuItems :301-303</c> 同一条）。
/// <see cref="Children"/> 是展开后的子项，参与同一条寻址（见
/// <see cref="Reactor.Uwp.Internal.NavIdentity"/> 的"前序深度优先"）。
/// </para>
/// </remarks>
public sealed record NavigationViewItemData(string Content, string? Icon = null, string? Tag = null)
{
    /// <summary>
    /// 子项（官方 <c>Element.cs:2736</c>）。非空时这一项渲染成可展开的父项，
    /// 子项与父项<b>共用同一条寻址命名空间</b>。
    /// </summary>
    /// <remarks>
    /// 官方那个属性的类型是 <c>NavigationViewItemData[]</c>，这里是
    /// <c>IReadOnlyList&lt;…&gt;</c>——<b>赋值方向上兼容</b>（数组就是
    /// <c>IReadOnlyList&lt;T&gt;</c>，官方写法 <c>{ Children = new[] { … } }</c>
    /// 搬过来照样编译），反过来"把 <c>List&lt;T&gt;</c> 直接交给官方那个
    /// <c>[]</c>"在官方那边本来也编译不过。形状差登记在
    /// <c>docs/parity/api-gap.md</c>，不算断点。
    /// <para>
    /// 官方对子项<b>不写 <c>IsExpanded</c></b>（<c>UpdateNavItemInPlace :377-402</c>
    /// 全程没碰它），所以这里也不给——展开状态归控件，不归作者。
    /// </para>
    /// </remarks>
    public IReadOnlyList<NavigationViewItemData>? Children { get; init; }

    /// <summary>
    /// 这一项其实是分区标题（官方 <c>Element.cs:2737</c> 的 <c>IsHeader</c>）。
    /// </summary>
    /// <remarks>
    /// 为真时 <see cref="Icon"/> 与 <see cref="Tag"/> 都不再看（官方 <c>SeedMenuItems</c>
    /// 只取 <c>Content</c>），它也不进寻址序列——标题点不出选中，也不该被 <c>SelectedTag</c> 命中。
    /// </remarks>
    public bool IsHeader { get; init; }
}

/// <summary>菜单显示方式（对齐 WinUI 的 <c>NavigationViewPaneDisplayMode</c>）。</summary>
public enum NavPaneDisplayMode
{
    /// <summary>左侧窄条（图标），展开后覆盖内容 — 默认。</summary>
    LeftCompact = 0,

    /// <summary>左侧常驻展开菜单（WinUI 设置类 App 的标准形态）。</summary>
    Left = 1,

    /// <summary>左侧极窄（只有图标，无文字标签）。</summary>
    LeftMinimal = 2,

    /// <summary>顶部横向菜单。</summary>
    Top = 3,

    /// <summary>自动（宽窗口 Left，窄窗口 LeftCompact）。</summary>
    Auto = 4,
}

/// <summary>
/// 返回按钮的显示方式（对齐 WinUI 的 <c>NavigationViewBackButtonVisible</c>）。
/// </summary>
/// <remarks>
/// 数值与官方 idl 逐字一致：<c>Collapsed = 0, Visible = 1, Auto = 2</c>；
/// 属性默认值也是官方那个 <c>Auto</c>（idl 里
/// <c>[MUX_DEFAULT_VALUE("winrt::NavigationViewBackButtonVisible::Auto")]</c>）。
/// 之前这里是 <c>bool</c>，只能表达"显示/不显示"，<c>Auto</c> 这一档被抹掉了。
/// </remarks>
public enum NavBackButtonVisible
{
    /// <summary>始终不显示返回按钮（注意：官方默认值是 <see cref="Auto"/>，不是这个）。</summary>
    Collapsed = 0,

    /// <summary>始终显示返回按钮，不看平台。</summary>
    Visible = 1,

    /// <summary>
    /// 平台自决（<b>官方默认</b>）：Xbox 上隐藏、其余设备显示。
    /// </summary>
    /// <remarks>
    /// 依据 <c>NavigationView.cpp</c> 的 <c>ShouldShowBackOrCloseButton</c>：
    /// <c>Visible || (Auto &amp;&amp; !IsOnXbox())</c>——Xbox 用手柄 B 键返回，
    /// 所以控件在 Xbox 上不占那块位置。
    /// </remarks>
    Auto = 2,
}

/// <summary>WinUI 2 的 NavigationView：左侧菜单 + 内容区。</summary>
public sealed record NavigationViewElement(
    Element? Content,
    IReadOnlyList<NavigationViewItemData> MenuItems) : Element
{
    public string? Header { get; init; }
    public bool IsPaneOpen { get; init; } = true;
    /// <summary>返回按钮的显示方式。默认 <see cref="NavBackButtonVisible.Auto"/>（对齐 WinUI 默认）。</summary>
    public NavBackButtonVisible IsBackButtonVisible { get; init; } = NavBackButtonVisible.Auto;
    public bool IsSettingsVisible { get; init; } = true;

    /// <summary>
    /// 钉在面板底部的菜单项（官方 <c>Element.cs:5065</c> 的 <c>FooterMenuItems</c>）。
    /// </summary>
    /// <remarks>
    /// <b>它与 <see cref="MenuItems"/> 共用同一条身份命名空间</b>——官方那行属性自己的注释
    /// 就是 "Share the <c>SelectedTag</c> namespace with <c>MenuItems</c>"，
    /// 落点在 <c>ApplyMenuAndSelection :290-292</c>：先整棵 <c>MenuItems</c> 深度优先找，
    /// 再整棵 <c>FooterMenuItems</c>，最后才轮到 <see cref="SettingsTag"/> 哨兵。
    /// 于是<b>同名身份时上面那族赢</b>，两边同名不是"都能选中"，是"下面那个永远选不中"。
    /// <para>
    /// 默认空表，不是 null：官方也是 <c>= []</c>，作者不写就等于没有底部项。
    /// </para>
    /// </remarks>
    public IReadOnlyList<NavigationViewItemData> FooterMenuItems { get; init; } =
        Array.Empty<NavigationViewItemData>();

    /// <summary>
    /// 内置设置项的保留身份串，与官方 <c>NavigationViewElement.SettingsTag</c> 逐字一致。
    /// </summary>
    /// <remarks>
    /// 设置项是 <c>NavigationView</c> 自己造的唯一一条菜单项：它没有
    /// <see cref="NavigationViewItemData"/>，所以没法用作者给的 <c>Tag</c> 寻址，
    /// 只能靠这个哨兵。<b>别拿它当普通项的 tag 用</b>——它排在作者项之后被查
    /// （<c>Internal/NavIdentity.cs</c> 的 <c>Resolve</c>，官方同序），
    /// 所以这样一个项照样能选中，只是官方那条 <c>WithNavigation</c> 会跳过它、
    /// 让它"选中而不导航"。
    /// </remarks>
    public const string SettingsTag = "__reactor.navigationview.settings__";

    /// <summary>受控选中项，按<b>身份</b>寻址（官方 <c>SelectedTag</c>）。</summary>
    /// <remarks>
    /// 身份就是 <c>data.Tag ?? data.Content</c>；<c>SettingsTag</c> 选中内置设置项。
    /// <para>
    /// 与 <see cref="SelectedIndex"/> <b>两条通道并存时本属性优先</b>——因为下标的默认值
    /// 是 <c>0</c>，反过来定会让"只写了 tag"的作者被一个自己没打算用的默认值盖掉。
    /// 代价：只用本属性表达不了"什么都不选"（<c>null</c> 会落回下标通道），
    /// 要清空得把 <see cref="SelectedIndex"/> 一起写成负数。
    /// </para>
    /// <para>查不到的身份落到<b>清空选中</b>（官方 <c>FindItemByTag</c> 查不到就是
    /// <c>null</c>），这与下标通道越界"不下发、留痕"相反——两条通道各自的旧行为都保留。</para>
    /// </remarks>
    public string? SelectedTag { get; init; }

    /// <summary>受控选中项，按 <c>MenuItems</c> 下标寻址（<b>既有通道</b>）。</summary>
    public int SelectedIndex { get; init; }

    /// <summary>选中项变化，下标通道（<b>既有通道</b>）。</summary>
    public Action<int>? OnSelectedIndexChanged { get; init; }

    /// <summary>
    /// 选中项变化，身份通道（官方 <c>OnSelectedTagChanged</c>）。
    /// </summary>
    /// <remarks>
    /// <b>选中内置设置项时这一通道报 <c>null</c></b>，与"什么都没选中"同一个值——
    /// 这不是笔误，是官方一直如此的契约（<c>DispatchSelectionChanged</c> 的注释原话
    /// <c>"OnSelectedTagChanged has always reported null for settings"</c>）。
    /// 要区分这两者用 <see cref="OnSettingsSelected"/>。
    /// </remarks>
    public Action<string?>? OnSelectedTagChanged { get; init; }

    /// <summary>
    /// 内置设置项被选中（由用户点，或把 <see cref="SelectedTag"/> 写成
    /// <see cref="SettingsTag"/>）。
    /// </summary>
    /// <remarks>
    /// 它存在的唯一理由就是 <see cref="OnSelectedTagChanged"/> 分不开"选中设置项"与
    /// "什么都没选中"（两种都报 <c>null</c>），而 <see cref="OnSelectedIndexChanged"/>
    /// 更表达不了设置项——它压根不在 <c>MenuItems</c> 里，下标反查恒为 <c>-1</c>。
    /// </remarks>
    public Action? OnSettingsSelected { get; init; }

    /// <summary>菜单显示方式。默认 <see cref="NavPaneDisplayMode.Left"/>（对齐 WinUI 模板）。</summary>
    public NavPaneDisplayMode PaneDisplayMode { get; init; } = NavPaneDisplayMode.Left;

    /// <summary>返回按钮是否可用（配合 <see cref="OnBackRequested"/> 实现返回栈）。</summary>
    public bool IsBackEnabled { get; init; }

    /// <summary>点击返回按钮。模板里对应 <c>NavView_BackRequested</c> → <c>Frame.GoBack()</c>。</summary>
    public Action? OnBackRequested { get; init; }

    /// <summary>
    /// 菜单项被点击（含 Settings 项以 -1 回调）。
    /// 与 <see cref="OnSelectedIndexChanged"/> 的区别：即使点击的是当前已选中项也会触发，
    /// 对应模板的 <c>NavView_ItemInvoked</c>。
    /// </summary>
    public Action<int>? OnItemInvoked { get; init; }

    /// <summary>是否始终显示页头（Header）。默认 <c>true</c>（对齐 WinUI 默认）。</summary>
    /// <remarks>
    /// 官方 idl 的 <c>MUX_DEFAULT_VALUE</c> 就是 <c>true</c>，而 <c>Generic.xaml</c>
    /// 的默认 Style 只覆盖了 <c>PaneToggleButtonStyle</c> / <c>IsTabStop</c> /
    /// <c>CompactPaneLength</c> 三项，<b>没有</b>覆盖它——所以真值就是 true。
    /// 之前默认 false，等于把"设了 Header 却看不见"写进了框架的默认行为。
    /// </remarks>
    public bool AlwaysShowHeader { get; init; } = true;

    /// <summary>
    /// 汉堡键在不在（官方 <c>IsPaneToggleButtonVisible</c>）。
    /// </summary>
    /// <remarks>
    /// 它与 <see cref="PaneDisplayMode"/> 是两件事：<b>这个键不在这条 pane 也不会
    /// 自动锁死</b>——用户仍能用轻扫或从<b>顶部模式下的"更多"入口</b>把它拉出来。
    /// 想真的不让开合，得自己把开合状态接住（本元素不代做）。
    /// </remarks>
    public bool IsPaneToggleButtonVisible { get; init; } = true;

    /// <summary>
    /// 面板标题（官方 <c>PaneTitle</c>）。显示在汉堡键旁边，<b>只在 pane 展开时可见</b>——
    /// 折叠成图标条后那一列被收掉，所以别把关键导航信息只放这里。
    /// </summary>
    public string? PaneTitle { get; init; }

    /// <summary>
    /// 窗口窄于这个宽度就切到紧凑（图标条）形态（官方 <c>CompactModeThresholdWidth</c>）。
    /// </summary>
    /// <remarks>
    /// <b>null = 不写，用控件自己的默认。</b>故意不在这里抄一个具体数字：这两个阈值是
    /// 官方<b>响应式断点</b>的一部分，会随模板与版本调整；抄进来就是把一个可能过期的
    /// 数字当成契约。真要定制断点时再显式给值。
    /// </remarks>
    public double? CompactModeThresholdWidth { get; init; }

    /// <summary>
    /// 窗口宽于这个宽度就切到展开（图标 + 文字并排）形态（官方
    /// <c>ExpandedModeThresholdWidth</c>）。null 的含义同
    /// <see cref="CompactModeThresholdWidth"/>。
    /// </summary>
    public double? ExpandedModeThresholdWidth { get; init; }

    /// <summary>
    /// 挂在导航条上的搜索框（对应 XAML 的
    /// <c>&lt;NavigationView.AutoSuggestBox&gt;&lt;AutoSuggestBox/&gt;&lt;/NavigationView.AutoSuggestBox&gt;</c>）。
    /// </summary>
    /// <remarks>
    /// <b>它是官方那个槽位，不是自己拼的一个 header。</b>WinUI 的 <c>NavigationView</c>
    /// 对这个属性有专门处理：把它塞进 <c>NavigationViewPaneSteam</c> 顶端那个专属容器，
    /// 并且<b>在 pane 折叠成图标条时自动隐藏</b>——这两件事写在 XAML 里由官方管，
    /// 想用"把 AutoSuggestBox 当 <see cref="Header"/> 元素塞进来"自己复刻，
    /// 就得自己盯着 <c>DisplayMode</c> 变化去显隐，且位置/易碎性和官方的不一样。
    /// <para>
    /// 因此这里只做了最小一件事：把元素构建出的控件交给这个属性。元素不是
    /// <c>AutoSuggestBox</c>（比如塞了别的控件）时官方属性无从接收，退化为忽略并留痕，
    /// 不抛异常——搜索框不是关键路径。
    /// </para>
    /// </remarks>
    public Element? SearchBox { get; init; }
}
