using System.Collections.Generic;

namespace Reactor.Uwp.Internal;

/// <summary>
/// <c>NavigationView</c> 的选中身份：身份是作者的 <c>Tag</c>（缺省用 <c>Content</c>），
/// 下标只是这个身份在<b>可选中序列</b>里的序号。
/// </summary>
/// <remarks>
/// 逐字对照官方（<c>microsoft-ui-reactor</c> 的
/// <c>src/Reactor/Core/Element.NavigationView.cs</c>）：
/// <list type="bullet">
///   <item><c>:406</c> <c>CreateNavItem</c> 往控件项的 <c>Tag</c> 里写的就是
///         <c>data.Tag ?? data.Content</c>，即身份本身，不是下标。
///         <see cref="Key"/> 是这一行。</item>
///   <item><c>:290-293</c> <c>ApplyMenuAndSelection</c> 反查受控值的顺序是
///         <c>FindItemByTag(MenuItems) ?? FindItemByTag(FooterMenuItems)
///          ?? (SelectedTag == SettingsTag ? SettingsItem : null)</c>。
///         <b>作者的项排在哨兵之前</b>：一个正好叫 <see cref="SettingsTag"/>
///         的作者项会赢过哨兵，哨兵遮不住真内容。<see cref="Resolve"/> 保住这一序。</item>
///   <item><c>:420-433</c> <c>FindItemByTag</c> 深度优先、<b>命中第一个</b>；
///         查不到就落到 <c>null</c>——即"清空选中"，不是"保持控件原样"。
///         <see cref="NavTargetKind.Clear"/> 是这一档。</item>
///   <item><c>:220</c> <c>DispatchSelectionChanged</c>：选中设置项时 tag 通道报的是
///         <b><c>null</c></b>，"选中了设置项"这层意思另走 <c>OnSettingsSelected</c>。
///         那边注释原话是 <c>"OnSelectedTagChanged has always reported null for
///         settings"</c>——反直觉，但它是官方的既有契约，照抄。</item>
/// </list>
/// <para>
/// <b>本类比官方的全部寻址语义，键的"序列"由调用方供给。</b>这里只认一条
/// <c>IReadOnlyList&lt;string&gt;</c>，所以<b>序列的形状就是判据的形状</b>：
/// 调用方必须按官方的访问顺序给出——先整棵 <c>MenuItems</c>（父项、然后它的子项，
/// 前序深度优先），再整棵 <c>FooterMenuItems</c>，<b>跳过 <c>IsHeader</c> 那种分区标题</b>
/// （官方的 <c>FindItemByTag</c> 只匹配 <c>NavigationViewItem</c>，标题压根没身份）。
/// 顺序写错不会编译失败，只会让"同名身份谁赢"这条判据换主人——所以遍历只准长在
/// 一处（<c>Handlers.Controls.cs</c> 的 <c>Selectables</c> / <c>CollectSelectables</c>），
/// 并由第二十六道钉住。
/// </para>
/// <para>
/// <b>纯函数、不碰 WinRT</b>，因此能按 Link 编进无头测试工程被穷举断言，
/// 理由与 <see cref="SelectionGate"/> 相同。
/// </para>
/// </remarks>
internal static class NavIdentity
{
    /// <summary>
    /// 内置设置项的保留哨兵，字符串与官方 <c>NavigationViewElement.SettingsTag</c> 逐字一致。
    /// </summary>
    /// <remarks>
    /// 官方把它列为保留值：设置项是 <c>NavigationView</c> 自己造的唯一一条菜单项，
    /// 没有 <c>NavigationViewItemData</c>，所以没法用作者给的 tag 寻址它。
    /// 作者的项仍然优先（见 <see cref="Resolve"/>），但官方那条
    /// <c>WithNavigation</c> 会把路由映射跳过这个值——也就是说这样一个项能选中却不导航。
    /// 我们这条也长在同一处：<c>Elements/ElementExtensions.NavigationView.cs</c> 的
    /// <c>WithNavigation</c> 里 <c>tag != NavigationViewElement.SettingsTag</c> 那句，
    /// 设置项改由 <c>settingsRoute</c> 参数单独决定是否导航。
    /// </remarks>
    public const string SettingsTag = "__reactor.navigationview.settings__";

    /// <summary>
    /// 一条菜单项的选中身份（官方 <c>:406</c> 的 <c>data.Tag ?? data.Content</c>）。
    /// </summary>
    /// <remarks>
    /// <c>Content</c> 兜底是有代价的：两条同文字、又都没给 <c>Tag</c> 的项会撞成同一个身份，
    /// <see cref="Resolve"/> 只会命中第一个。官方同样如此，所以这不是我们的选择，
    /// 是官方的语义——要区分就得作者自己给 <c>Tag</c>。
    /// </remarks>
    public static string Key(string? authorTag, string content) => authorTag ?? content;

    /// <summary>这个身份串是不是内置设置项的哨兵。</summary>
    public static bool IsSettings(string? key) => key == SettingsTag;

    /// <summary>
    /// 身份 → 可选中序列里的序号；找不到返回 <c>-1</c>。
    /// </summary>
    /// <remarks>命中第一个（官方 <c>FindItemByTag</c> 同律），所以重复身份的项寻不到第二个。
    /// 序列的形状与访问顺序见类注释——它必须是"整棵 MenuItems 前序、再整棵 FooterMenuItems"。</remarks>
    public static int IndexOf(IReadOnlyList<string> keys, string? key)
    {
        if (key is null)
        {
            return -1;
        }

        for (var i = 0; i < keys.Count; i++)
        {
            if (keys[i] == key)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// 把两条受控通道合成一个落点：先看 <paramref name="selectedTag"/>，没有才看
    /// <paramref name="selectedIndex"/>。
    /// </summary>
    /// <param name="selectedTag">tag 通道的声明值；<c>null</c> 表示这次没走 tag 通道。</param>
    /// <param name="selectedIndex">下标通道的声明值（既有行为：默认 0、越界不下发）。</param>
    /// <param name="keys">可选中序列每条的身份，顺序即序号（含子项与底部项，不含分区标题）。
    /// 越界判断用的 <c>keys.Count</c> 也是这一条序列的长度，不是 <c>MenuItems.Count</c>。</param>
    /// <remarks>
    /// <b>优先级是刻意定的。</b>官方只有一条通道，没有这一问；我们为了不让
    /// <c>SelectedIndex</c> 的使用方改代码，两条并存。定成"tag 赢"而不是"下标赢"，
    /// 因为 tag 是显式声明的身份，而下标的默认值是 <c>0</c>——
    /// 反过来定会让"只写了 <c>SelectedTag</c>"的作者被一个自己没打算用的默认值盖掉。
    /// <para>
    /// <b>代价：</b>只用 tag 通道的作者没法表达"什么都不选"——
    /// <c>SelectedTag = null</c> 落回下标通道。要清空得同时把 <c>SelectedIndex</c>
    /// 写成负数。改成 <c>int?</c> 能消掉这一条，但那是把既有默认行为换掉，
    /// 不在这一批做。
    /// </para>
    /// </remarks>
    public static NavResolution Resolve(string? selectedTag, int selectedIndex, IReadOnlyList<string> keys)
    {
        if (selectedTag is not null)
        {
            // 作者的项排在哨兵之前：正好叫 SettingsTag 的项赢过哨兵（官方 :288-293 的理由）。
            var index = IndexOf(keys, selectedTag);
            if (index >= 0)
            {
                return new NavResolution(NavTargetKind.Menu, index);
            }

            return IsSettings(selectedTag)
                ? new NavResolution(NavTargetKind.Settings, -1)
                : new NavResolution(NavTargetKind.Clear, -1);
        }

        // 下标通道原样保留既有契约：只有 -1 是"清空"，小于 -1 与 >= 条目数都是越界
        // （SelectionPolicy 那段写的就是这一段——控件兑现不了，写进去会被整条 undo）。
        if (selectedIndex == -1)
        {
            return new NavResolution(NavTargetKind.Clear, -1);
        }

        if (selectedIndex < -1)
        {
            return new NavResolution(NavTargetKind.OutOfRange, selectedIndex);
        }

        return selectedIndex < keys.Count
            ? new NavResolution(NavTargetKind.Menu, selectedIndex)
            : new NavResolution(NavTargetKind.OutOfRange, selectedIndex);
    }

    /// <summary>
    /// 事件侧：选中设置项这一发，tag 通道报什么。
    /// </summary>
    /// <remarks>
    /// 官方的 <c>DispatchSelectionChanged</c>（<c>:216-226</c>）报 <c>null</c>，
    /// 与"什么都没选中"共用一个值——所以这一通道分不开这两种情形，
    /// 区分是 <c>OnSettingsSelected</c> 的职责。照抄，不要"顺手修好"。
    /// </remarks>
    public static string? ReportKey(bool isSettings, string? containerKey) =>
        isSettings ? null : containerKey;
}

/// <summary><see cref="NavIdentity.Resolve"/> 的落点种类。</summary>
internal enum NavTargetKind
{
    /// <summary>可选中序列里的一项，<see cref="NavResolution.Index"/> 是它的序号。
    /// 这一项可能在 <c>MenuItems</c>、可能在 <c>FooterMenuItems</c>、也可能是某个父项展开出来的子项。</summary>
    Menu = 0,

    /// <summary>什么都不选（写 <c>SelectedItem = null</c>）。</summary>
    Clear = 1,

    /// <summary>内置设置项。它不在 <c>MenuItems</c> 里，所以下标通道表达不了它。</summary>
    Settings = 2,

    /// <summary>下标越界：不下发、留痕（<see cref="SelectionPolicy.IsOutOfRange"/> 那一条）。</summary>
    OutOfRange = 3,
}

/// <summary>受控值的落点：种类 + 下标（<see cref="NavTargetKind.Menu"/> 之外下标无意义）。</summary>
internal readonly struct NavResolution
{
    public NavResolution(NavTargetKind kind, int index)
    {
        Kind = kind;
        Index = index;
    }

    public NavTargetKind Kind { get; }

    public int Index { get; }
}
