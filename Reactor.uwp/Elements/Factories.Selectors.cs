using System;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml.Controls;

namespace Microsoft.UI.Reactor;

public static partial class Factories
{
    // ── ListBox ───────────────────────────────────────────────

    /// <summary>列表框：只给内容。</summary>
    public static ListBoxElement ListBox(params Element?[] items) =>
        new(FilterChildren(items));

    /// <summary>
    /// 列表框：给一串文本。官方的 <c>ListBoxElement</c> 第一项就是
    /// <c>string[] Items</c>（<c>src/Reactor/Core/Element.cs:7041</c>），
    /// 参数名 <c>items</c>、后两个都带默认值——这一条重载补的是**调用形状**。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>它走的仍是既有那条挂载路径。</b>文本经 <c>Element</c> 的
    /// <c>implicit operator Element(string)</c> 变成项内容，与今天
    /// <c>ListBox("a", "b")</c>（<see cref="ListBox(Element?[])"/> 的展开形式）
    /// 逐字节同一条路——所以这条重载<b>不新增任何行为</b>，它只是让官方那份
    /// <c>ListBox(items: new[] { … }, selectedIndex: …)</c> 在我们这里编得过。
    /// </para>
    /// <para>
    /// <b>两处已知的形状差，如实记在这儿。</b>① 官方的元素记录存的是
    /// <c>string[]</c>，我们存的是 <c>IReadOnlyList&lt;Element?&gt;</c>：
    /// 落到控件上，官方把字符串直接放进 <c>ListBox.Items</c>（由
    /// <c>ContentPresenter</c> 呈现），我们放进的是构建出来的项内容。选中态
    /// 那个高亮前景的翻转在两种呈现下不是一回事——这一条属于**类型引用层**
    /// 的差，本重载没有掩盖它，也没有修它（修要把 <c>ListBoxElement</c>
    /// 的存储换成字符串，牵动 <c>SelectorHandlerBase</c> 整族）。
    /// ② 官方还有 <c>onSelectionChanged</c>（多选快照，<c>Action&lt;IReadOnlyList&lt;int&gt;&gt;</c>），
    /// 我们没有——那是选中身份那一族的活，见 <c>docs/parity/api-gap.md</c>。
    /// </para>
    /// </remarks>
    public static ListBoxElement ListBox(
        string[] items,
        Optional<int> selectedIndex = default,
        Action<int>? onSelectedIndexChanged = null) =>
        new(FilterChildren(AsElements(items)))
        {
            SelectedIndex = selectedIndex,
            OnSelectedIndexChanged = onSelectedIndexChanged,
        };

    /// <summary>把字符串数组按 <c>Element</c> 的隐式转换摊成元素数组。</summary>
    /// <remarks>
    /// 单独抽出来是因为 <c>ListBox</c> / <c>ListView</c> / <c>GridView</c> /
    /// <c>FlipView</c> 这一族的官方第一项都是集合，逐个写循环会把"null 项一律丢掉"
    /// 那条规矩（<c>FilterChildren</c>）复制四遍。
    /// </remarks>
    private static Element?[] AsElements(string[]? items)
    {
        if (items is null)
        {
            return Array.Empty<Element?>();
        }

        var result = new Element?[items.Length];

        for (var i = 0; i < items.Length; i++)
        {
            // 空字符串留着：`ListBox(["a", ""])` 里那个空项是看得见的空行，
            // 与 null（"这一项不存在"）不是一件事，不能在这里顺手丢掉。
            result[i] = items[i];
        }

        return result;
    }

    /// <summary>列表框：受控选中下标。</summary>
    public static ListBoxElement ListBox(
        Optional<int> selectedIndex,
        Action<int>? onSelectedIndexChanged,
        params Element?[] items) =>
        new(FilterChildren(items))
        {
            SelectedIndex = selectedIndex,
            OnSelectedIndexChanged = onSelectedIndexChanged,
        };

    /// <summary>
    /// 列表框：带 <see cref="SelectionMode"/> 的重载。改模式会把选中态一起牵动，
    /// 这个参数让示例能直接取证那一发（与 <c>ListView</c> 那条同形）。
    /// </summary>
    public static ListBoxElement ListBox(
        Optional<int> selectedIndex,
        Action<int>? onSelectedIndexChanged,
        SelectionMode selectionMode,
        params Element?[] items) =>
        new(FilterChildren(items))
        {
            SelectedIndex = selectedIndex,
            OnSelectedIndexChanged = onSelectedIndexChanged,
            SelectionMode = selectionMode,
        };

    // ── FlipView ──────────────────────────────────────────────

    /// <summary>翻页视图：只给页面。</summary>
    public static FlipViewElement FlipView(params Element?[] items) =>
        new(FilterChildren(items));

    /// <summary>翻页视图：受控当前页。</summary>
    public static FlipViewElement FlipView(
        Optional<int> selectedIndex,
        Action<int>? onSelectedIndexChanged,
        params Element?[] items) =>
        new(FilterChildren(items))
        {
            SelectedIndex = selectedIndex,
            OnSelectedIndexChanged = onSelectedIndexChanged,
        };
}
