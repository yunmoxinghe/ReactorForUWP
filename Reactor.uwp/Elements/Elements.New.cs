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

/// <summary>
/// WinUI 2 的 NavigationView：左侧菜单 + 内容区。
/// </summary>
/// <remarks>
/// <para>
/// <b>这一族的枚举类型一律用控件那两个（<c>Microsoft.UI.Xaml.Controls.NavigationViewPaneDisplayMode</c>
/// / <c>NavigationViewBackButtonVisible</c>），不再自己造一份镜像枚举。</b>
/// 官方就是这么写的——它的 <c>PaneDisplayMode</c> / <c>IsBackButtonVisible</c> 属性类型
/// 就是同名平台的枚举，语料里 <c>PaneDisplayMode = Microsoft.UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftCompact</c>
/// 逐字搬过来就是一条 <c>CS0029</c>（实测：<c>samples/NavigationDemo/App.cs:205-206</c>，
/// 一条 CS0029 + 三条连带 CS0117）。镜像枚举是我们这边多出来的一层，
/// 数值再一致也换不来"编得过"。
/// </para>
/// <para>
/// 默认值也是现读的，不是抄的：<c>~/.nuget/packages/microsoft.ui.xaml/2.8.7/lib/uap10.0/Microsoft.UI.Xaml.winmd</c>
/// 里 <c>NavigationView</c> 的 <c>[MUXPropertyDefaultValue]</c> 给出
/// <c>PaneDisplayMode = Auto</c>、<c>IsBackButtonVisible = Auto</c>、<c>IsPaneOpen = true</c>、
/// <c>OpenPaneLength = 320.0</c>、<c>CompactPaneLength = 48.0</c>、
/// <c>CompactModeThresholdWidth = 641.0</c>、<c>ExpandedModeThresholdWidth = 1008.0</c>。
/// 之前这里默认 <c>Left</c>，等于把"设置类 App 的标准形态"当成控件的默认形态。
/// </para>
/// </remarks>
public sealed record NavigationViewElement(
    IReadOnlyList<NavigationViewItemData> MenuItems,
    Element? Content = null) : Element
{
    /// <summary>
    /// 页头（官方 <c>Element.cs</c> 的 <c>Element? Header</c>）。
    /// </summary>
    /// <remarks>
    /// <b>类型是 <see cref="Element"/>，不是 <c>string</c>。</b>控件那侧
    /// <c>NavigationView.Header</c> 是 <c>object</c>，所以旧那版"写一个字符串进去"
    /// 编得过；但官方这侧给的是元素子树，语料里 <c>Header = VStack(...)</c> 搬到
    /// 字符串属性上就是一条 CS1503。字符串版走模板工厂的 <c>header:</c> 参数，
    /// 它内部包成文本元素（见 <c>Factories.Template.cs</c>），落点仍是这一条。
    /// <para>它是<b>内容槽</b>：每轮渲染换新实例会把用户正在交互的那棵子树带走，
    /// 所以 handler 里能就地 patch 就 patch，只在元素类型换了才重建（与搜索框同一条规矩）。</para>
    /// </remarks>
    public Element? Header { get; init; }

    public bool IsPaneOpen { get; init; } = true;

    /// <summary>
    /// 面板开合的变化回执（官方 <c>OnPaneOpenChanged</c>，issue #916）。
    /// </summary>
    /// <remarks>
    /// <b><see cref="IsPaneOpen"/> 是边沿触发的"声明一次转换"，不是镜像。</b>控件会因
    /// 轻扫关闭、因窗口宽度自适应换形态而自己开合面板，这些都不碰作者声明的那个值；
    /// 于是"用 state 驱动 IsPaneOpen"却不接这条回执时，下一次渲染写回的是控件
    /// 已经持有的值——看起来"点了没反应"。接法就是把本回调直接接到驱动
    /// <see cref="IsPaneOpen"/> 的那个 setter 上（语料 <c>GalleryShell.cs:237</c>
    /// 就是 <c>OnPaneOpenChanged = setIsPaneOpen</c>）。
    /// <para><b>落点是监听 <c>NavigationView.IsPaneOpen</c> 这个依赖属性</b>
    /// （<c>RegisterPropertyChangedCallback</c>），<b>不是</b> <c>PaneOpened</c> /
    /// <c>PaneClosed</c> 那两个事件——这一条是照官方的选择做的，官方的理由逐字读过来
    /// （<c>Element.NavigationView.cs:39-50</c>，issue #916 那段）：DP 正是协调器 diff 的
    /// 那个量，报出去的 bool 不可能与控件不一致；被取消的那次 <c>PaneClosing</c> 之后
    /// DP 仍停在请求值，走事件就会把 app 一个"下一轮 diff 视为空写"的值递回去；
    /// 而 <c>PaneOpened</c> / <c>PaneClosed</c> 要<b>等面板动画走完</b>才到。
    /// <para>
    /// 框架自己那一笔写也会把 app 刚给的值原样回声回去（一次空写 <c>setState</c>），
    /// 官方刻意<b>不</b>抑制它，本库也不抑制——理由与上面那段是同一条：抑制要拿"登记值"
    /// 与"控件值"比，而这一族的登记值就是作者声明的那个 bool，比出来的"是回声"与
    /// "用户恰好拨回同一个值"分不开。
    /// </para>
    /// </para>
    /// </remarks>
    public Action<bool>? OnPaneOpenChanged { get; init; }

    /// <summary>
    /// 返回按钮的显示方式。默认 <c>Auto</c>（现读 2.8.7 winmd 的
    /// <c>[MUXPropertyDefaultValue]</c>，也是官方那侧的默认）。
    /// </summary>
    /// <remarks>
    /// <c>Auto</c> 的语义由控件自己决定（<c>NavigationView.cpp</c> 的
    /// <c>ShouldShowBackOrCloseButton</c>：<c>Visible || (Auto &amp;&amp; !IsOnXbox())</c>
    /// ——Xbox 用手柄 B 键返回，所以控件在 Xbox 上不占那块位置）。
    /// 这条不能压成 <c>bool</c>：那样就表达不了"让平台决定"这一档。
    /// </remarks>
    public MuxControls.NavigationViewBackButtonVisible IsBackButtonVisible { get; init; } =
        MuxControls.NavigationViewBackButtonVisible.Auto;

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
    /// 带过渡信息的选中回执——<b>官方那条 internal 通道</b>
    /// （<c>Element.cs:4988</c>），只由 <c>WithNavigation</c> 写入，作者侧不开放。
    /// </summary>
    /// <remarks>
    /// <b>为什么官方要另开一条而不是给公开那条加参数：</b>
    /// <c>WithNavigation</c> 需要把控件推荐的过渡一起递给导航句柄（面板导航用 WinUI 的
    /// 入场动效、顶部导航按选中项位置横向滑），而它<b>刻意把
    /// <see cref="OnSelectedTagChanged"/> 留成 <c>null</c></b>——这样作者事后自己写上那条
    /// 公开通道就能盖住自动导航（官方的原话与判据：<c>ElementExtensions.cs:2030-2036</c>）。
    /// 分发的优先序在官方 <c>DispatchSelectionChanged</c>（<c>Element.NavigationView.cs:216-233</c>）：
    /// 公开那条<b>在</b>就只走公开那条，<b>不在</b>才走这条带过渡的。
    /// </remarks>
    internal Action<string?, Navigation.NavigationTransition?>? OnSelectedTagChangedWithTransition { get; init; }

    /// <summary>
    /// 带过渡信息的设置项回执——官方的第二条 internal 通道（<c>Element.cs:4989</c>），
    /// 同样只由 <c>WithNavigation</c> 写入，且只在 <c>settingsRoute</c> 非空时才有值。
    /// 优先序与 <see cref="OnSelectedTagChangedWithTransition"/> 一样：
    /// 公开的 <see cref="OnSettingsSelected"/> 在就先走公开的。
    /// </summary>
    internal Action<Navigation.NavigationTransition?>? OnSettingsSelectedWithTransition { get; init; }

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

    /// <summary>
    /// 菜单显示方式。默认 <c>Auto</c>（现读 2.8.7 winmd 的
    /// <c>[MUXPropertyDefaultValue("winrt::NavigationViewPaneDisplayMode::Auto")]</c>）。
    /// </summary>
    /// <remarks>
    /// <b>默认值从前是 <c>Left</c>，那是一处语义错</b>：它把"设置类 App 的标准形态"
    /// 当成了控件的默认形态，于是搬过来的官方代码少写这一条时拿到的东西不一样。
    /// <c>Auto</c> 的真实行为按窗口宽度在 <c>Left</c> / <c>LeftCompact</c> 之间自适应
    /// （阈值就是 <see cref="CompactModeThresholdWidth"/> 与
    /// <see cref="ExpandedModeThresholdWidth"/>），形态变化会从
    /// <see cref="OnDisplayModeChanged"/> 报出来。
    /// </remarks>
    public MuxControls.NavigationViewPaneDisplayMode PaneDisplayMode { get; init; } =
        MuxControls.NavigationViewPaneDisplayMode.Auto;

    /// <summary>返回按钮是否可用（配合 <see cref="OnBackRequested"/> 实现返回栈）。</summary>
    public bool IsBackEnabled { get; init; }

    /// <summary>点击返回按钮。模板里对应 <c>NavView_BackRequested</c> → <c>Frame.GoBack()</c>。</summary>
    public Action? OnBackRequested { get; init; }

    /// <summary>
    /// 菜单项被点击，按<b>身份</b>回调（官方 <c>Action&lt;string?&gt;? OnItemInvoked</c>）。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="OnSelectedTagChanged"/> 的区别：点<b>当前已选中</b>的那一项时
    /// <c>SelectionChanged</c> 根本不抛，只有这一条会来（模板时代的 <c>NavView_ItemInvoked</c>
    /// 就是用它做"重复点主页 → 回主页"）。
    /// <para>
    /// <b>内置设置项报的是 <see cref="SettingsTag"/> 本身</b>，不是 <c>null</c>——
    /// 这与 <see cref="OnSelectedTagChanged"/> 恰好相反（那条对设置项报 null，
    /// 是它一直如此的契约）。所以这一条不需要额外的"设置项被点"通道，
    /// 语料 <c>GalleryShell.cs:219-229</c> 就是拿 <c>tag == SettingsTag</c> 自己翻译的。
    /// </para>
    /// <para>
    /// <b>类型从前是 <c>Action&lt;int&gt;</c>（下标），那是签名差、不是实现差</b>：
    /// 官方代码 <c>OnItemInvoked = tag => ...</c> 接到 <c>Action&lt;int&gt;</c> 上编不过。
    /// 下标那版没删，改名叫 <see cref="OnItemInvokedIndex"/>，两条通道各走各的。
    /// </para>
    /// </remarks>
    public Action<string?>? OnItemInvoked { get; init; }

    /// <summary>
    /// 菜单项被点击，按<b>可选中序列的序号</b>回调（<b>本库既有通道</b>，官方没有这条）。
    /// </summary>
    /// <remarks>
    /// 序号与 <see cref="SelectedIndex"/> 是同一条序列（见 handler 的 <c>Selectables</c>：
    /// 整棵 <c>MenuItems</c> 前序接整棵 <c>FooterMenuItems</c>）。
    /// <b>反查不到就是 <c>-1</c>：设置项、以及任何不是我们造出来的容器都落到这一档</b>，
    /// 于是"点了设置项"与"点了个野项"在这一条通道上分不开——要区分用
    /// <see cref="OnItemInvoked"/>（它给设置项报 <see cref="SettingsTag"/>）。
    /// </remarks>
    public Action<int>? OnItemInvokedIndex { get; init; }

    /// <summary>
    /// 面板显示形态变化（官方 <c>Action&lt;NavigationViewDisplayMode&gt;? OnDisplayModeChanged</c>）。
    /// </summary>
    /// <remarks>
    /// 报的是<b>控件实际落到的形态</b>（<c>Minimal</c> / <c>Compact</c> / <c>Expanded</c>），
    /// 不是作者声明的 <see cref="PaneDisplayMode"/>——两者是不同的枚举，别混。
    /// 它由宽度自适应触发，所以 <see cref="PaneDisplayMode"/> 为
    /// <c>MuxControls.NavigationViewPaneDisplayMode#Auto|LeftCompact|LeftMinimal</c> 时
    /// 也会自己来；接住它才能知道"现在面板到底是收着还是展开"。
    /// </remarks>
    public Action<MuxControls.NavigationViewDisplayMode>? OnDisplayModeChanged { get; init; }

    /// <summary>
    /// 层级父项被展开（官方 <c>Action&lt;string?&gt;? OnItemExpanding</c>，报<b>身份</b>）。
    /// </summary>
    /// <remarks>
    /// 只有带 <see cref="NavigationViewItemData.Children"/> 的父项会抛；父项没写
    /// <c>Tag</c> 时身份就是它的 <c>Content</c>（<c>NavIdentity.Key</c> 那一条），
    /// 所以"两条同文字、又都没给 Tag"在这里同样撞成一个身份。
    /// </remarks>
    public Action<string?>? OnItemExpanding { get; init; }

    /// <summary>层级父项被收起（官方 <c>Action&lt;string?&gt;? OnItemCollapsed</c>，报身份，含义同 <see cref="OnItemExpanding"/>）。</summary>
    public Action<string?>? OnItemCollapsed { get; init; }

    /// <summary>是否始终显示页头（Header）。默认 <c>true</c>（对齐 WinUI 默认）。</summary>
    /// <remarks>
    /// 默认值现读自 2.8.7 的 winmd：<c>[MUXPropertyDefaultValue(value = "true")]</c>。
    /// 之前这里默认 false，等于把"设了 Header 却看不见"写进了框架的默认行为。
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
    /// 这一条 pane 到底显不显示（官方 <c>IsPaneVisible</c>，winmd 里默认 <c>true</c>）。
    /// </summary>
    /// <remarks>
    /// <b>它与 <see cref="IsPaneToggleButtonVisible"/>、<see cref="PaneDisplayMode"/>
    /// 是三件事：</b>那条键管"汉堡键画不画"，这条管"<b>整条面板</b>占不占位置"，
    /// 关掉以后只剩内容区。要"只要内容、连汉堡键都别留"得两条一起写。
    /// </remarks>
    public bool IsPaneVisible { get; init; } = true;

    /// <summary>
    /// 面板顶部要不要为窗口的标题条留白（官方 <c>IsTitleBarAutoPaddingEnabled</c>，
    /// winmd 里默认 <c>true</c>）。
    /// </summary>
    /// <remarks>
    /// <b>留白是控件自己算的，不是我们加的</b>：这一条只写 DP，画出来由控件的模板决定，
    /// 所以它和 <c>Reactor.uwp</c> 窗口宿主那侧的 <c>_rootFrame.Padding</c> 是<b>两套
    /// 互不相干的机制</b>——宿主那条的判据是"树里有没有 <c>TitleBarElement</c>"
    /// （见 <c>Hosting/</c> 里的 <c>noPadding</c>），有就不加，把顶部那一行让给顶栏。
    /// <para>
    /// <b>UWP 面这条的实际观感没在本机验过</b>（要真机看顶部那几像素），
    /// 账记在 <c>docs/parity/api-gap.md</c> 的运行期欠账里，别把"DP 写得进去"读成"效果验过了"。
    /// </para>
    /// </remarks>
    public bool IsTitleBarAutoPaddingEnabled { get; init; } = true;

    /// <summary>
    /// 键盘焦点在菜单项之间移动时，选中要不要跟着走（官方 <c>SelectionFollowsFocus</c>，
    /// winmd 里默认 <c>Disabled</c>）。
    /// </summary>
    /// <remarks>
    /// <c>Disabled</c> 是官方默认：<b>Tab 过去不等于选中</b>，得按空格/回车才算。
    /// 设成 <c>Enabled</c> 后每一发"焦点移动"都会走一次选中通道（<see cref="OnSelectedTagChanged"/>
    /// 与回声判定一起跟上），所以驱动 state 的 app 会看到 state 随光标跑——这不是 bug，
    /// 是这一档的语义。
    /// </remarks>
    public MuxControls.NavigationViewSelectionFollowsFocus SelectionFollowsFocus { get; init; } =
        MuxControls.NavigationViewSelectionFollowsFocus.Disabled;

    /// <summary>
    /// 顶部模式的溢出按钮显示"More"文字还是只有箭头（官方 <c>OverflowLabelMode</c>，
    /// winmd 里默认 <c>MoreLabel</c>）。
    /// </summary>
    /// <remarks>只在 <see cref="PaneDisplayMode"/> 为 <c>Top</c> 时有可见效果；
    /// 左侧那几档压根不画这个按钮，写了也不报错。</remarks>
    public MuxControls.NavigationViewOverflowLabelMode OverflowLabelMode { get; init; } =
        MuxControls.NavigationViewOverflowLabelMode.MoreLabel;

    /// <summary>
    /// 手柄左右肩键能不能切换选中项（官方 <c>ShoulderNavigationEnabled</c>，
    /// winmd 里默认 <c>Never</c>）。
    /// </summary>
    /// <remarks>
    /// <b>UWP 面上这条是"写得进去、本机看不出效果"那一族</b>：DP 在（2.8.7 winmd
    /// <c>public extern NavigationViewShoulderNavigationEnabled ShoulderNavigationEnabled</c>），
    /// 但没有手柄就没有可观测行为。声明它换的是"官方代码搬过来编得过"，
    /// 不是"我们实现了游戏pad导航"——那件事的落点是控件的，不是我们的。
    /// </remarks>
    public MuxControls.NavigationViewShoulderNavigationEnabled ShoulderNavigationEnabled { get; init; } =
        MuxControls.NavigationViewShoulderNavigationEnabled.Never;

    /// <summary>
    /// 展开态面板宽度（官方 <c>OpenPaneLength</c>）。
    /// </summary>
    /// <remarks>
    /// <b><c>NaN</c>（默认）= 不写，用控件默认（2.8.7 winmd 现读：<c>320.0</c>）。</b>
    /// 这条"不写"是<b>粘的</b>（官方同一条）：把显式值改回 <c>NaN</c> 时跳过写入，
    /// 不会把控件恢复成 320——控件那边留着的还是上一次显式给的那个值。
    /// </remarks>
    public double OpenPaneLength { get; init; } = double.NaN;

    /// <summary>
    /// 紧凑态（图标条）面板宽度（官方 <c>CompactPaneLength</c>，控件默认现读 <c>48.0</c>）。
    /// <c>NaN</c> 的含义与粘性与 <see cref="OpenPaneLength"/> 相同。
    /// </summary>
    public double CompactPaneLength { get; init; } = double.NaN;

    /// <summary>
    /// 窗口窄于这个宽度就切到紧凑（图标条）形态（官方 <c>CompactModeThresholdWidth</c>）。
    /// </summary>
    /// <remarks>
    /// <b><c>NaN</c>（默认）= 不写，用控件默认。</b>2.8.7 winmd 现读出来是
    /// <c>641.0</c>——注意官方 <c>Element.cs</c> 的属性注释里写的是"the WinUI default of 640"，
    /// 那句注释与控件元数据差 1，我们按元数据记（这条以后要引用就引 winmd，别引那句注释）。
    /// 之所以不把 641 抄成我们的默认值：这两个阈值是<b>响应式断点</b>，会随模板与版本调整，
    /// 抄进来就是把一个可能过期的数字当成契约。<c>NaN</c> 的粘性同
    /// <see cref="OpenPaneLength"/>。
    /// </remarks>
    public double CompactModeThresholdWidth { get; init; } = double.NaN;

    /// <summary>
    /// 窗口宽于这个宽度就切到展开（图标 + 文字并排）形态（官方
    /// <c>ExpandedModeThresholdWidth</c>，控件默认现读 <c>1008.0</c>）。
    /// <c>NaN</c> 的含义与粘性同 <see cref="CompactModeThresholdWidth"/>。
    /// </summary>
    public double ExpandedModeThresholdWidth { get; init; } = double.NaN;

    /// <summary>
    /// 挂在面板顶上的搜索框（官方 <c>AutoSuggestBoxElement? AutoSuggestBox</c>）。
    /// </summary>
    /// <remarks>
    /// <b>它是官方那个槽位，不是自己拼的一个 header。</b>WinUI 的 <c>NavigationView</c>
    /// 对这个属性有专门处理：把它塞进 <c>NavigationViewPaneSteam</c> 顶端那个专属容器，
    /// 并且<b>在 pane 折叠成图标条时自动隐藏</b>——这两件事写在 XAML 里由官方管，
    /// 想用"把搜索框当 <see cref="Header"/> 元素塞进来"自己复刻，
    /// 就得自己盯着 <c>DisplayMode</c> 变化去显隐，且位置/易碎性和官方的不一样。
    /// <para>
    /// <b>属性名从前叫 <c>SearchBox</c>、类型是 <c>Element</c>，两条都不是官方的。</c></b>
    /// 控件那个 DP 在 winmd 里签的是 <c>public extern AutoSuggestBox AutoSuggestBox</c>
    /// ——只收 AutoSuggestBox，所以官方把它做成 <c>AutoSuggestBoxElement?</c> 是对的，
    /// 我们跟着改成同名同类型；"塞别的元素进去"这一档因此从"运行时忽略并留痕"
    /// 提前成了编译期拒绝（留痕那一段仍然留着，因为元素到控件之间还要经过 Build）。
    /// </para>
    /// </remarks>
    public AutoSuggestBoxElement? AutoSuggestBox { get; init; }

    /// <summary>
    /// 面板顶部、菜单项之上（在标题与搜索框之后）的元素（官方 <c>PaneHeader</c>，控件类型 <c>UIElement</c>）。
    /// </summary>
    /// <remarks>内容槽：能就地 patch 就 patch，理由同 <see cref="AutoSuggestBox"/>。</remarks>
    public Element? PaneHeader { get; init; }

    /// <summary>面板底部、所有菜单项之下的元素（官方 <c>PaneFooter</c>，控件类型 <c>UIElement</c>）。内容槽。</summary>
    public Element? PaneFooter { get; init; }

    /// <summary>
    /// 夹在搜索框与菜单项之间的自定义元素（官方 <c>PaneCustomContent</c>，控件类型 <c>UIElement</c>）。内容槽。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="PaneHeader"/> 的差别只有"插在哪一格"：官方 idl 那条注释
    /// 就是 "rendered between the AutoSuggestBox and the menu items"。
    /// 两者都写就是两个槽各有东西，不是"后写的盖掉先写的"。
    /// </remarks>
    public Element? PaneCustomContent { get; init; }

    /// <summary>
    /// 叠在 <see cref="Content"/> 之上的元素（官方 <c>ContentOverlay</c>，例如常驻播放器、状态条）。
    /// </summary>
    /// <remarks>
    /// <b>它盖在内容区上面，不接管内容区</b>：与 <see cref="Content"/> 各占一层，
    /// 所以放一个全屏不透明的元素进去，就是把作者的内容整个盖住——控件不会替你觉得不对。
    /// 内容槽，规矩同 <see cref="PaneHeader"/>。
    /// </remarks>
    public Element? ContentOverlay { get; init; }
}
