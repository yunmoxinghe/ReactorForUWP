// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   文件：src/Reactor/Elements/ResourceBuilder.cs
//   （全文 88 行，本文件按整篇核对——注记写在下一行，写进"文件："那一栏会让
//    port_diff.sh 把括注当路径的一部分，实测 exit 2。）
//   许可：MIT — Copyright (c) Microsoft Corporation.
// 本文件以官方源码为基础，仅按 UWP/WinUI 2 平台差异做最小适配：
//   using Microsoft.UI.Xaml        -> using Windows.UI.Xaml
//   using Microsoft.UI.Xaml.Media  -> using Windows.UI.Xaml.Media
//   （CornerRadius 在 UWP 面上就是 Windows.UI.Xaml.CornerRadius；Brush 同理换命名空间。）
// 五条 Set 重载的签名、Build 的"复制一份再冻结"、AllKeys 的 Distinct 语义一字未改。
//
// 【本文件比官方多出来的那一段，以及为什么必须多】
// 官方把 ResourceOverrides 的结构化相等写在 <c>Core/Element.cs:1492</c>
// （<c>ResourceOverridesEqual</c> + <c>:1524</c> 的 <c>ResourceLiteralEqual</c>），
// 因为它的快路 <c>ShallowEquals</c> 是逐字段比的，那里调不到 record 的 Equals。
// 我们没有 ShallowEquals 这条快路（<c>Reconciler.CanPatch</c> 只比记录类型），
// 但"逐整条元素记录比值"这条路是真实存在的，而且是热路：
//   · <c>Handlers.Virtual.cs:348</c> — 虚拟化容器复用时的 <c>if (!Equals(slot.Element, next)) Patch(...)</c>；
//   · <c>Handlers.Template.cs:921</c> — 图标槽的 <c>if (mounted && Equals(slot.Element, newIcon)) return;</c>。
// 这两处都是"值相等就跳过 Patch"。而 <c>Resources(...)</c> 每次重渲染都 <c>Build()</c>
// 出一个新的 <c>ResourceOverrides</c>，里面两个字典又是新的实例——
// 按 record 默认等值（字典只能按引用比），"一个字没改"也会判成不等：
// 那是白跑一趟 Patch，不丢正确性；反过来的那一刀才要命：
// 若哪天有人为了省这趟 Patch 把比较退回引用语义，**改了/撤了一条覆盖就会被判成相等并跳过**，
// 旧画笔留在 <c>fe.Resources[key]</c> 上——这正是官方 issue #675 的形状。
// 所以这里把官方那两个函数原样搬过来，但把调用点放在 record 自己的 <c>Equals</c> 上：
// 官方需要在 ShallowEquals 里手工记得调，我们放在类型上就**没法被忘掉**。
// 官方函数名与语义保留（<see cref="ResourceOverridesEqual"/> / <see cref="ResourceLiteralEqual"/>），
// 只有"谁调它"这一处按我们的架构换了。
// ============================================================

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace Microsoft.UI.Reactor.Elements;

/// <summary>
/// Immutable snapshot of per-control resource overrides built by <see cref="ResourceBuilder"/>.
/// Contains both literal values (colors, doubles, corner radii) and theme-reactive
/// <see cref="ThemeRef"/> entries that are re-resolved on theme change.
/// </summary>
/// <remarks>
/// <b>相等语义是本类型自己定义的，不是 record 生成的那一份。</b>理由见文件头：
/// 两个字典属性按引用比会让"每轮新建一份"这件事污染所有整元素值比较。
/// 逐字对照官方 <c>Core/Element.cs:1492</c> 与 <c>:1524</c>。
/// </remarks>
public sealed record ResourceOverrides(
    IReadOnlyDictionary<string, object> Literals,
    IReadOnlyDictionary<string, ThemeRef> ThemeRefs)
{
    internal IEnumerable<string> AllKeys => Literals.Keys.Concat(ThemeRefs.Keys).Distinct();

    /// <summary>
    /// 结构化相等：Literals 按<b>值</b>比，ThemeRefs 按 <c>ResourceKey</c> 比。
    /// </summary>
    /// <remarks>
    /// 官方 <c>ResourceOverridesEqual</c>（<c>Core/Element.cs:1492</c>）逐条搬过来，
    /// 含它那条关键注释：Literals 里的画笔是每次渲染重新解析出来的<b>新实例</b>
    /// （<c>.Set("X", "#0078D4")</c> 走 <see cref="Reactor.BrushHelper.Parse"/>，
    /// 官方 <c>BrushHelper</c> 同语义），按引用比会把"内容根本没变"这一档
    /// 误判成变了，所以走 <c>BrushesEqual</c>；<c>double</c> / <c>CornerRadius</c>
    /// 这类值类型的 <c>Equals</c> 本来就是按值，直接用。
    /// </remarks>
    internal static bool ResourceOverridesEqual(ResourceOverrides? a, ResourceOverrides? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return false;

        var la = a.Literals;
        var lb = b.Literals;
        if (la.Count != lb.Count) return false;
        foreach (var (key, valA) in la)
        {
            if (!lb.TryGetValue(key, out var valB)) return false;
            if (!ResourceLiteralEqual(valA, valB)) return false;
        }

        var ta = a.ThemeRefs;
        var tb = b.ThemeRefs;
        if (ta.Count != tb.Count) return false;
        foreach (var (key, valA) in ta)
        {
            if (!tb.TryGetValue(key, out var valB)) return false;
            if (valA.ResourceKey != valB.ResourceKey) return false;
        }

        return true;
    }

    /// <summary>单条资源值的相等（官方 <c>ResourceLiteralEqual</c>，<c>Core/Element.cs:1524</c>）。</summary>
    private static bool ResourceLiteralEqual(object? a, object? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return false;
        if (a is Brush ba && b is Brush bb)
        {
            // 画笔按内容比这一条，本库只有唯一一份实现（官方 Element.cs:1174 那条的移植），
            // 在 Internal/RichTextCompare.BrushesEqual。这里复用它，不再写第三份。
            // global:: 是必须的：在本命名空间里裸写 Reactor.Uwp.Internal 会先撞上
            // Microsoft.UI.Reactor（CS0234，实测）。
            return global::Reactor.Uwp.Internal.RichTextCompare.BrushesEqual(ba, bb);
        }

        return a.Equals(b);
    }

    /// <inheritdoc />
    /// <remarks>
    /// record 生成的 <c>Equals</c> 在这里被覆盖：两个字典属性按引用比会污染
    /// 所有"整条元素记录比值"的地方（文件头有两条真实热路）。
    /// </remarks>
    public bool Equals(ResourceOverrides? other) => ResourceOverridesEqual(this, other);

    /// <inheritdoc />
    /// <remarks>
    /// 必须与上面的 <see cref="Equals(ResourceOverrides?)"/> 同口径：<b>顺序无关</b>，
    /// 且两条相等的路径给出同一个哈希。画笔这一档只有 <c>SolidColorBrush</c> 是按内容比的，
    /// 所以它的哈希也只按内容（Color + Opacity）算；其余画笔按引用比，哈希就按引用算——
    /// 两边不一致就会破坏"相等 ⇒ 同哈希"这条契约（record 默认生成的哈希按字典引用，
    /// 与本 Equals 恰好是相反的那种错：内容相同却被散列到不同桶）。
    /// </remarks>
    public override int GetHashCode()
    {
        // xor：与枚举顺序无关，所以"同一批键值对、两种插入次序"哈希相同。
        var hash = Literals.Count * 397 ^ ThemeRefs.Count;
        foreach (var (key, value) in Literals)
        {
            hash ^= Combine(key.GetHashCode(), LiteralHashCode(value));
        }

        foreach (var (key, themeRef) in ThemeRefs)
        {
            hash ^= Combine(key.GetHashCode(), themeRef.ResourceKey.GetHashCode());
        }

        return hash;
    }

    private static int Combine(int a, int b) => unchecked(a * 31 + b);

    private static int LiteralHashCode(object? value) => value switch
    {
        null => 0,
        SolidColorBrush solid => Combine(solid.Color.GetHashCode(), solid.Opacity.GetHashCode()),
        _ => RuntimeHelpers.GetHashCode(value),
    };
}

/// <summary>
/// Fluent builder for per-control resource overrides (WinUI lightweight styling).
/// Each <c>Set()</c> call registers a resource key override that will be injected
/// into the control's <see cref="FrameworkElement.Resources"/> dictionary at mount time.
/// <para>
/// Lightweight styling lets you override built-in control resources (e.g.,
/// <c>ButtonBackground</c>, <c>ButtonBackgroundPointerOver</c>) without
/// replacing the entire control template. The control's <see cref="Windows.UI.Xaml.VisualStateManager"/>
/// continues to function normally, so hover/pressed/disabled states respect
/// the overrides automatically.
/// </para>
/// <para>
/// <b>Example — brand-colored button:</b>
/// <code>
/// Button("Submit").Resources(r => r
///     .Set("ButtonBackground", "#0078D4")
///     .Set("ButtonBackgroundPointerOver", "#106EBE")
///     .Set("ButtonBackgroundPressed", "#005A9E")
///     .Set("ButtonForeground", "#FFFFFF"))
/// </code>
/// </para>
/// </summary>
/// <remarks>
/// <b>UWP 侧的一处机制替换（<see cref="Set(string, ThemeRef)"/> 那一条）。</b>官方把
/// <c>ThemeRef</c> 存下来、在 reconcile 那一刻解成<b>具体画笔快照</b>
/// （<c>Reconciler.cs:5685</c> 的 <c>ThemeRef.Resolve</c>），因此它必须再做两件事才不会
/// 停在旧主题上：主题变更时把带 <c>ThemeRefs</c> 的元素赶下快路重解
/// （<c>ChildDiffHints.cs:119</c> / <c>ChildReconciler.cs:199</c>），以及挂载期把
/// 祖先的 effective theme 一路带下来（<c>Reconciler.Mount.cs:196</c> 的
/// <c>_ambientRequestedTheme</c>，为的是"控件还没进树、自己爬不到祖先"那个 bug）。
/// 本库这一族走的是 <see cref="ThemeResource.Brush(string)"/> 的<b>活引用</b>画笔：
/// 同一个 key 复用同一个 <c>SolidColorBrush</c>，切主题时由宿主统一改它的 <c>Color</c>，
/// 所有拿着它的控件一起变——不依赖重渲染，也不依赖那条闸。
/// 这两件事因此在本库<b>没有对应物</b>（不是漏搬，是机制换掉后问题本身不存在了），
/// <c>effectiveTheme</c> 那个入参也没跟过来：它在这里没有可影响的计算。
/// 代价与偏离记在 <c>docs/official-parity.md</c> 的 §C5：活引用画笔按<b>应用级</b>主题取色，
/// 官方那条能按<b>子树自己的</b> <c>RequestedTheme</c> 取色。
/// </remarks>
public sealed class ResourceBuilder
{
    private readonly Dictionary<string, object> _literals = new();
    private readonly Dictionary<string, ThemeRef> _themeRefs = new();

    /// <summary>Sets a color resource override from a hex string or named color.</summary>
    public ResourceBuilder Set(string key, string color)
    {
        _literals[key] = BrushHelper.Parse(color);
        return this;
    }

    /// <summary>Sets a brush resource override.</summary>
    public ResourceBuilder Set(string key, Brush brush)
    {
        _literals[key] = brush;
        return this;
    }

    /// <summary>Sets a theme-reactive resource override that re-resolves on theme change.</summary>
    public ResourceBuilder Set(string key, ThemeRef themeRef)
    {
        _themeRefs[key] = themeRef;
        return this;
    }

    /// <summary>Sets a numeric resource override (e.g., <c>ButtonBorderThemeThickness</c>).</summary>
    public ResourceBuilder Set(string key, double value)
    {
        _literals[key] = value;
        return this;
    }

    /// <summary>Sets a corner radius resource override (e.g., <c>ControlCornerRadius</c>).</summary>
    public ResourceBuilder Set(string key, CornerRadius value)
    {
        _literals[key] = value;
        return this;
    }

    /// <summary>Builds an immutable <see cref="ResourceOverrides"/> snapshot.</summary>
    internal ResourceOverrides Build()
    {
        return new ResourceOverrides(
            new Dictionary<string, object>(_literals),
            new Dictionary<string, ThemeRef>(_themeRefs));
    }
}
