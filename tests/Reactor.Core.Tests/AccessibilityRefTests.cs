using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Reactor.Core.Tests;

/// <summary>
/// 引用边一族（LabeledBy / LabeledByRef / DescribedBy / FlowsTo / FlowsFrom /
/// TabFocusNavigation / IsRequiredForForm）的契约哨兵。
/// </summary>
/// <remarks>
/// <para>
/// 这一组同样是为一次<b>改判</b>补的账。<c>docs/official-parity.md</c> §A12 的"没做到、明说"
/// 第④条把这六条写成"官方有、我们没搬"，当时给的隐含理由是平台面不够。
/// 现读两条都推翻了这个前提：
/// </para>
/// <para>
/// ① 官方六条的实现路径<b>全开源、就在核心包里</b>——引用边机械在
/// <c>src/Reactor/Core/V1Protocol/ReferenceEdge.cs</c>（86 行整文件）与
/// <c>Core/Reconciler.cs:1418-1548</c>，字符串式 <c>LabeledBy</c> 的延迟解析在
/// <c>Core/Reconciler.cs:4853-4900</c>（issue #986）。
/// </para>
/// <para>
/// ② UWP 面上这六个属性<b>全都有</b>：本机 SDK 元数据
/// （Windows.Foundation.UniversalApiContract 19.0.0.0 / 10.0.26100）里
/// <c>Windows.UI.Xaml.Automation.AutomationProperties</c> 导出
/// <c>LabeledByProperty</c> / <c>DescribedByProperty</c> / <c>FlowsToProperty</c> /
/// <c>FlowsFromProperty</c> / <c>IsRequiredForFormProperty</c>，
/// <c>UIElement</c> 导出 <c>TabFocusNavigation</c>；三个列表属性的类型与官方用的
/// <c>IList&lt;DependencyObject&gt;</c> 逐字相同（用本项目同 TFM 配置的编译探针
/// 逼编译器把类型打出来核对过，正对照是同一批里已知存在的 <c>HelpText</c> / <c>Level</c>）。
/// </para>
/// <para>
/// <b>断不了的部分说明白</b>：无头面造不出控件，所以这里断的是<b>形状、双臂、引用边与
/// 收口点的存在</b>；"关系真的写进了 UIA 树""卸载后订阅数归零"要设备证据，
/// 官方自己也是拿 AppTest 验的（下面第⑤组把它那五条预言的名字现读出来当清单出处）。
/// </para>
/// </remarks>
internal static class AccessibilityRefTests
{
    public static void Run()
    {
        Program.Section("引用边一族（LabeledBy / DescribedBy / FlowsTo / FlowsFrom / TabNavigation / Required）");

        var root = RepoRoot();
        if (root is null)
        {
            Program.Check("找到仓库根目录（本组哨兵的前提）", false,
                "没找到同时含 Reactor.uwp 与 tests 的目录");
            return;
        }

        var modifiers = Read(root, "Reactor.uwp", "Core", "Element.cs");
        var extInput = Read(root, "Reactor.uwp", "Elements", "ElementExtensions.Input.cs");
        var reconciler = Read(root, "Reactor.uwp", "Internal", "Reconciler.cs");
        var applier = Read(root, "Reactor.uwp", "Internal", "InputApplier.cs");
        var edgeFile = Read(root, "Reactor.uwp", "Core", "V1Protocol", "ReferenceEdge.cs");

        var official = OfficialRoot();
        if (official is null)
        {
            Program.Check("官方克隆在位（本组的期望形状出处）", false,
                "没找到兄弟目录 microsoft-ui-reactor——没有外部预言就不许给这组打绿");
            return;
        }

        var offElement = Read(official, "src", "Reactor", "Core", "Element.cs");
        var offExt = Read(official, "src", "Reactor", "Elements", "ElementExtensions.cs");
        var offRec = Read(official, "src", "Reactor", "Core", "Reconciler.cs");
        var offEdge = Read(official, "src", "Reactor", "Core", "V1Protocol", "ReferenceEdge.cs");
        var offFixture = Read(official, "tests", "Reactor.AppTests.Host", "SelfTest", "Fixtures",
            "ModifierReferenceFixtures.cs");

        // ── ① 外部预言：官方六条槽与 Merge 原文现读 ─────────────────────
        var officialSlots = new[]
        {
            "public bool? IsRequiredForForm { get; init; }",
            "public string? LabeledBy { get; init; }",
            "public Microsoft.UI.Reactor.Input.ElementRef? LabeledByRef { get; init; }",
            "public IReadOnlyList<Microsoft.UI.Reactor.Input.ElementRef>? DescribedByRefs { get; init; }",
            "public IReadOnlyList<Microsoft.UI.Reactor.Input.ElementRef>? FlowsToRefs { get; init; }",
            "public IReadOnlyList<Microsoft.UI.Reactor.Input.ElementRef>? FlowsFromRefs { get; init; }",
            "public Microsoft.UI.Xaml.Input.KeyboardNavigationMode? TabFocusNavigation { get; init; }",
        };
        Program.Check("官方 AccessibilityModifiers 里六条槽的声明原文逐条现读得到",
            officialSlots.All(offElement.Contains),
            Joined(offElement, officialSlots));

        var officialMerges = officialSlots
            .Select(s => System.Text.RegularExpressions.Regex.Match(s, @"(?:public )?\S+? (\w+) \{ get")
                .Groups[1].Value)
            .Select(name => name + " = other." + name + " ?? " + name + ",")
            .ToArray();
        Program.Check("官方 Merge 把七条（六槽 + LabeledByRef）逐条带过",
            officialMerges.All(offElement.Contains),
            Joined(offElement, officialMerges));

        // ── ② 外部预言：官方 fluent 的形状（我们调用点要对上的就是这个）──
        var officialFluents = new[]
        {
            "public static T Required<T>(this T el) where T : Element =>",
            "public static T LabeledBy<T>(this T el, string labelAutomationId) where T : Element =>",
            "public static T TabNavigation<T>(this T el, Microsoft.UI.Xaml.Input.KeyboardNavigationMode mode) where T : Element =>",
            "Microsoft.UI.Reactor.Input.ElementRef target) where T : Element =>",
            "params Microsoft.UI.Reactor.Input.ElementRef[] targets) where T : Element =>",
        };
        Program.Check("官方六条 fluent 的签名原文现读得到（Required / LabeledBy×2 / DescribedBy / FlowsTo / FlowsFrom / TabNavigation）",
            officialFluents.All(offExt.Contains),
            Joined(offExt, officialFluents));

        Program.Check("官方 DescribedBy / FlowsTo / FlowsFrom 三条各自存在且写的是 *Refs 复数槽",
            offExt.Contains("public static T DescribedBy<T>(", StringComparison.Ordinal) &&
            offExt.Contains("public static T FlowsTo<T>(", StringComparison.Ordinal) &&
            offExt.Contains("public static T FlowsFrom<T>(", StringComparison.Ordinal) &&
            offExt.Contains("{ DescribedByRefs = targets }", StringComparison.Ordinal) &&
            offExt.Contains("{ FlowsToRefs = targets }", StringComparison.Ordinal) &&
            offExt.Contains("{ FlowsFromRefs = targets }", StringComparison.Ordinal));

        // ── ③ 外部预言：引用边机械与 CR-002 收口 ────────────────────────
        Program.Check("官方确有引用边机械（WireReferenceEdge / WireReferenceListEdge / TeardownReferenceEdges）",
            offRec.Contains("internal static void WireReferenceEdge(", StringComparison.Ordinal) &&
            offRec.Contains("internal static void WireReferenceListEdge(", StringComparison.Ordinal) &&
            offRec.Contains("internal static void TeardownReferenceEdges(FrameworkElement ctrl)", StringComparison.Ordinal));

        Program.Check("官方 CR-002：卸载时既退订又清目标属性／清目标列表",
            offRec.Contains("edge.Apply?.Invoke(ctrl, null);", StringComparison.Ordinal) &&
            offRec.Contains("edge.Clear?.Invoke(ctrl);", StringComparison.Ordinal));

        Program.Check("官方 LabeledBy 字符串臂：XamlRoot 找不到就等 Loaded，且处理器先核对 PendingLabeledBy 再写",
            offRec.Contains("var root = element.XamlRoot?.Content;", StringComparison.Ordinal) &&
            offRec.Contains("GetOrCreateReactorState(fe).PendingLabeledBy = labelId;", StringComparison.Ordinal) &&
            offRec.Contains("fe.Loaded -= OnLoaded;", StringComparison.Ordinal) &&
            offRec.Contains("pending.PendingLabeledBy != labelId", StringComparison.Ordinal));

        // ── ④ 槽号：官方九个常量逐条对数（补 XYFocus 时不许改号）─────────
        var slotNumbers = SlotNumbers(offEdge);
        Program.Check("官方 ReferenceSlots 九个槽号现读到（200_000–200_020）",
            slotNumbers.Count == 9,
            "现读到 " + slotNumbers.Count + " 个");
        var ourSlots = SlotNumbers(edgeFile);
        var slotMismatch = slotNumbers.Keys
            .Where(k => !ourSlots.TryGetValue(k, out var v) || v != slotNumbers[k])
            .ToList();
        Program.Check("我们的 ReferenceSlots 与官方逐号相同（含还没用的 XYFocus 五条与 ToolTipPlacementTarget）",
            slotMismatch.Count == 0,
            slotMismatch.Count == 0 ? null! : "对不上：" + string.Join("、", slotMismatch));

        // ── ⑤ 官方的真机预言名（我们把它当设备验证清单的出处）───────────
        var officialChecks = new[]
        {
            "Accessibility_DescribedBy_List_CommitOrder",
            "Accessibility_DescribedBy_List_StableRerender",
            "Accessibility_DescribedBy_List_TargetUnmountDropsOne",
            "Accessibility_DescribedBy_List_ReferrerUnmountDropsSubscriptions",
            "Accessibility_DescribedBy_List_SurvivesReferrerRecreation",
        };
        Program.Check("官方自己用 AppTest 验这一族（五条预言名现读得到）——这五条就是我们的真机清单",
            officialChecks.All(offFixture.Contains),
            Joined(offFixture, officialChecks));

        // ── ⑥ 我们侧：七条槽声明 + Merge 全带上 ─────────────────────────
        var ourSlotDecls = new[]
        {
            "public bool? IsRequiredForForm { get; init; }",
            "public string? LabeledBy { get; init; }",
            "public Microsoft.UI.Reactor.Input.ElementRef? LabeledByRef { get; init; }",
            "public IReadOnlyList<Microsoft.UI.Reactor.Input.ElementRef>? DescribedByRefs { get; init; }",
            "public IReadOnlyList<Microsoft.UI.Reactor.Input.ElementRef>? FlowsToRefs { get; init; }",
            "public IReadOnlyList<Microsoft.UI.Reactor.Input.ElementRef>? FlowsFromRefs { get; init; }",
            "public KeyboardNavigationMode? TabFocusNavigation { get; init; }",
        };
        Program.Check("ElementModifiers 平铺了这七条槽（名字保持官方裸名，不加 Automation 前缀）",
            ourSlotDecls.All(modifiers.Contains),
            Joined(modifiers, ourSlotDecls));

        var ourMergeLines = new[]
        {
            "IsRequiredForForm = other.IsRequiredForForm ?? IsRequiredForForm,",
            "LabeledBy = other.LabeledBy ?? LabeledBy,",
            "LabeledByRef = other.LabeledByRef ?? LabeledByRef,",
            "DescribedByRefs = other.DescribedByRefs ?? DescribedByRefs,",
            "FlowsToRefs = other.FlowsToRefs ?? FlowsToRefs,",
            "FlowsFromRefs = other.FlowsFromRefs ?? FlowsFromRefs,",
            "TabFocusNavigation = other.TabFocusNavigation ?? TabFocusNavigation,",
        };
        Program.Check("Merge 把七条都带上（漏一条就等于合并时静默丢值）",
            ourMergeLines.All(modifiers.Contains),
            Joined(modifiers, ourMergeLines));

        // ── ⑦ 我们侧：官方名的 fluent，调用点可原样迁移 ─────────────────
        Program.Check("六条官方名 fluent 齐备：Required / LabeledBy(两种) / DescribedBy / FlowsTo / FlowsFrom / TabNavigation",
            extInput.Contains("public static T Required<T>(this T el, bool required = true) where T : Element =>", StringComparison.Ordinal) &&
            extInput.Contains("public static T LabeledBy<T>(this T el, string labelAutomationId) where T : Element =>", StringComparison.Ordinal) &&
            extInput.Contains("public static T LabeledBy<T>(", StringComparison.Ordinal) &&
            extInput.Contains("public static T DescribedBy<T>(", StringComparison.Ordinal) &&
            extInput.Contains("public static T FlowsTo<T>(", StringComparison.Ordinal) &&
            extInput.Contains("public static T FlowsFrom<T>(", StringComparison.Ordinal) &&
            extInput.Contains("public static T TabNavigation<T>(this T el, KeyboardNavigationMode mode) where T : Element =>", StringComparison.Ordinal));

        Program.Check("Required 给了默认值（官方是无参 .Required()，我们多一个可选 bool 且不破坏那个写法）",
            extInput.Contains("bool required = true", StringComparison.Ordinal));

        Program.Check("三条列表型 fluent 收 params ElementRef[]（与官方同形）",
            extInput.Contains("params Microsoft.UI.Reactor.Input.ElementRef[] targets) where T : Element =>", StringComparison.Ordinal));

        // ── ⑧ 我们侧：双臂与引用边落地 ─────────────────────────────────
        Program.Check("InputApplier 给 IsRequiredForForm / TabFocusNavigation 各开双臂（写 + ClearValue 用的 DP 都在）",
            applier.Contains("AutomationProperties.IsRequiredForFormProperty", StringComparison.Ordinal) &&
            applier.Contains("UIElement.TabFocusNavigationProperty", StringComparison.Ordinal) &&
            applier.Contains("AutomationProperties.SetIsRequiredForForm", StringComparison.Ordinal) &&
            applier.Contains("el.TabFocusNavigation = mode", StringComparison.Ordinal) &&
            applier.Contains("mods.IsRequiredForForm, oldModifiers?.IsRequiredForForm", StringComparison.Ordinal) &&
            applier.Contains("mods.TabFocusNavigation, oldModifiers?.TabFocusNavigation", StringComparison.Ordinal));

        Program.Check("UWP 三个列表属性按官方用法直接读写（GetDescribedBy / GetFlowsTo / GetFlowsFrom 都在消费端出现）",
            reconciler.Contains("AutomationProperties.GetDescribedBy(c)", StringComparison.Ordinal) &&
            reconciler.Contains("AutomationProperties.GetFlowsTo(c)", StringComparison.Ordinal) &&
            reconciler.Contains("AutomationProperties.GetFlowsFrom(c)", StringComparison.Ordinal) &&
            reconciler.Contains("AutomationProperties.SetLabeledBy(c, target)", StringComparison.Ordinal));

        Program.Check("引用边机械搬齐：入口两条 + 底层两条 + 载体 + 卸载收口",
            reconciler.Contains("private static void WireModifierScalarReference(", StringComparison.Ordinal) &&
            reconciler.Contains("private static void WireModifierReferenceList(", StringComparison.Ordinal) &&
            reconciler.Contains("internal static void WireReferenceEdge(", StringComparison.Ordinal) &&
            reconciler.Contains("internal static void WireReferenceListEdge(", StringComparison.Ordinal) &&
            reconciler.Contains("internal static void TeardownReferenceEdges(FrameworkElement ctrl)", StringComparison.Ordinal) &&
            reconciler.Contains("private static ReferenceEdgeBag GetOrCreateEdgeBag(FrameworkElement ctrl)", StringComparison.Ordinal));

        Program.Check("CR-002 在我们侧同样两条都做：退订 + 清目标属性／清目标列表",
            Count(reconciler, "edge.Cell.CurrentChanged -= edge.Handler;") == 3 &&
            Count(reconciler, "existing.CurrentChanged -= edge.Handler;") == 1 &&
            Count(reconciler, "cell.CurrentChanged -= edge.Handler;") == 1 &&
            Count(reconciler, "CurrentChanged += edge.Handler;") == 2 &&
            reconciler.Contains("edge.Apply?.Invoke(ctrl, null);", StringComparison.Ordinal) &&
            reconciler.Contains("edge.Clear?.Invoke(ctrl);", StringComparison.Ordinal) &&
            reconciler.Contains("ReferenceEdgeBags.Remove(ctrl);", StringComparison.Ordinal));

        Program.Check("列表臂按引用去重（同一个 ref 传两次不会让目标列表出现两行）",
            Count(reconciler, "ReferenceEquals(existing, cell)") == 2 &&
            reconciler.Contains("ReferenceEquals(cell, existing)", StringComparison.Ordinal));

        Program.Check("LabeledBy 延迟臂搬齐：先发布请求再挂处理器、处理器自退订并核对 id、撤销臂先取消请求",
            reconciler.Contains("PendingLabels.Set(fe, labelId);", StringComparison.Ordinal) &&
            reconciler.Contains("fe.Loaded += OnLoaded;", StringComparison.Ordinal) &&
            reconciler.Contains("fe.Loaded -= OnLoaded;", StringComparison.Ordinal) &&
            reconciler.Contains("pending != labelId", StringComparison.Ordinal) &&
            reconciler.Contains("fe.ClearValue(AutomationProperties.LabeledByProperty);", StringComparison.Ordinal));

        Program.Check("延迟请求的作废点四条齐全（解析成功 / 处理器核对通过 / 撤销 / 卸载）",
            Count(reconciler, "PendingLabels.Remove(") == 4);

        Program.Check("解析器从 XamlRoot.Content 往下走可视树找 AutomationId（官方同一入口）",
            reconciler.Contains("var root = element.XamlRoot?.Content;", StringComparison.Ordinal) &&
            reconciler.Contains("AutomationProperties.GetAutomationId(uie) == automationId", StringComparison.Ordinal) &&
            reconciler.Contains("VisualTreeHelper.GetChildrenCount(node)", StringComparison.Ordinal));

        // ── ⑨ 次序哨兵：早退之前必须走完这四步 ─────────────────────────
        var guard = "if (modifiers is null || native is not FrameworkElement framework)";
        var ordered = new[]
        {
            "ApplyElementRef(native, oldModifiers, modifiers);",
            "ApplyHeadingAndLandmark(native, oldModifiers, modifiers);",
            "ApplyModifierReferenceEdges(native, oldModifiers, modifiers);",
            "ApplyLabeledBy(native, oldModifiers, modifiers);",
        };
        var guardAt = reconciler.IndexOf(guard, StringComparison.Ordinal);
        var late = ordered.Where(c => reconciler.IndexOf(c, StringComparison.Ordinal) > guardAt).ToList();
        Program.Check("四条「该清了」的臂都排在 modifiers==null 早退之前（官方靠空包规范化，我们靠早退前多走）",
            guardAt >= 0 && late.Count == 0 && ordered.All(reconciler.Contains),
            guardAt < 0 ? "没找到早退那句" : "排在早退之后：" + string.Join("、", late));

        // 组件那条分支会直接 return，所以收边必须排在它前面。
        // 注意取的是 UnmountNode 体内的第一次出现——`native is Border wrapper` 这句
        // 在挂载路径上也有一份（Reconciler.cs:988），全文件 IndexOf 会先撞上它。
        var unmountAt = reconciler.IndexOf(
            "private void UnmountNode(UIElement native, Element element)", StringComparison.Ordinal);
        var teardownAt = unmountAt < 0 ? -1 :
            reconciler.IndexOf("TeardownReferenceEdges(leaving);", unmountAt, StringComparison.Ordinal);
        var componentBranchAt = unmountAt < 0 ? -1 :
            reconciler.IndexOf("node.IsMounted = false;", unmountAt, StringComparison.Ordinal);
        Program.Check("卸载侧同样先收引用边（组件那条路会直接 return）",
            teardownAt >= 0 && componentBranchAt > teardownAt,
            $"UnmountNode 起点 {unmountAt}，收边 {teardownAt}，组件分支 {componentBranchAt}");

        // ── ⑩ 反向对照：七条槽每条都得有消费方，漏一条就是有名无实 ────────
        var orphans = UnwiredSlots(modifiers, reconciler + "\n" + applier);
        Program.Check("七条新槽每条都在消费端接了线（反向对照：声明了没人读＝假闭环）",
            orphans.Count == 0,
            orphans.Count == 0 ? null! : "没接线：" + string.Join("、", orphans));

        // ── ⑪ 载体不许是死码：ReferenceEdge.cs 四个类型都得有人调 ────────
        var edgeTypes = new[] { "ReferenceEdgeBag", "ReferenceEdge", "ReferenceListEdge", "ReferenceSlots" };
        var missingFromCarrier = edgeTypes.Where(t => !edgeFile.Contains(t, StringComparison.Ordinal)).ToList();
        var noCaller = edgeTypes.Where(t => Count(reconciler, t) == 0).ToList();
        Program.Check("搬进来的四个类型在本仓都有调用方（不许再出现「因为没人用所以不搬」）",
            missingFromCarrier.Count == 0 && noCaller.Count == 0,
            noCaller.Count == 0 ? null! : "无调用方：" + string.Join("、", noCaller));
    }

    /// <summary>抽 <c>public const int ModifierRef_X = 200_00N;</c> 成名字→号。</summary>
    private static Dictionary<string, string> SlotNumbers(string text)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(text, @"const int (\w+) = (\w+);"))
        {
            map[m.Groups[1].Value] = m.Groups[2].Value;
        }

        return map;
    }

    /// <summary>
    /// 现读这七条新槽，逐个查它在消费端（引用边与双臂）有没有落点。
    /// 名字按词边界匹配，免得 <c>LabeledBy</c> 被 <c>LabeledByRef</c> 顺带判成已接线。
    /// </summary>
    private static List<string> UnwiredSlots(string modifiers, string consumers)
    {
        var names = new[]
        {
            "IsRequiredForForm", "LabeledBy", "LabeledByRef",
            "DescribedByRefs", "FlowsToRefs", "FlowsFromRefs", "TabFocusNavigation",
        };
        return names.Where(n => !System.Text.RegularExpressions.Regex.IsMatch(
            consumers, @"(?:m|mods|modifiers|oldM|oldModifiers)\??\." + n + @"\b")).ToList();
    }

    private static int Count(string text, string needle)
    {
        var count = 0;
        var at = 0;
        while ((at = text.IndexOf(needle, at, StringComparison.Ordinal)) >= 0)
        {
            count++;
            at += needle.Length;
        }

        return count;
    }

    private static string Joined(string text, IEnumerable<string> needles)
    {
        var absent = needles.Where(n => !text.Contains(n, StringComparison.Ordinal)).ToList();
        return absent.Count == 0
            ? null!
            : string.Join("；", absent.Select(n => $"缺原文 `{n.Trim()}`"));
    }

    private static string Read(string root, params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { root }.Concat(parts).ToArray()))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string? _root;

    private static string? RepoRoot()
    {
        if (_root is not null)
        {
            return _root;
        }

        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Reactor.uwp")) &&
                Directory.Exists(Path.Combine(dir.FullName, "tests")))
            {
                _root = dir.FullName;
                return _root;
            }

            dir = dir.Parent;
        }

        return null;
    }

    /// <summary>官方克隆：本仓库的兄弟目录，与 tools/parity/*.sh 和探针工程同一约定。</summary>
    private static string? OfficialRoot()
    {
        for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
        {
            var up = dir.Parent;
            if (up is not null &&
                Directory.Exists(Path.Combine(up.FullName, "microsoft-ui-reactor", "src", "Reactor")))
            {
                return Path.Combine(up.FullName, "microsoft-ui-reactor");
            }
        }

        return null;
    }
}
