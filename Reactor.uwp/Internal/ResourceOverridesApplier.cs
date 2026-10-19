// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   文件：src/Reactor/Core/Reconciler.cs:5596-5697（ApplyResourceOverrides 本体）
//   许可：MIT — Copyright (c) Microsoft Corporation.
// 逐条对号（官方 → 本文件）：
//   · Reconciler.cs:5627 四参本体            → ApplyResourceOverrides（三参，见下面"少掉的那个入参"）
//   · Reconciler.cs:5641 GetOrCreate/TryGetReactorState
//                         .ManagedResourceKeys → WeakTable<FrameworkElement, HashSet<string>>
//   · Reconciler.cs:5651-5666 撤键那条臂      → 同一段，逐字保留"与 oldOverrides 是否为 null 无关"
//   · Reconciler.cs:5669 newOverrides is null → return（撤键完了就收工）
//   · Reconciler.cs:5671 fe.Resources ??= new → 同
//   · Reconciler.cs:5674-5679 Literals 注入   → 同
//   · Reconciler.cs:5685-5695 ThemeRefs 注入  → 机制换成 ThemeResource 的活引用画笔（理由在下面）
//   · Reconciler.cs:5588 RemoveManagedResourceKeys → <b>没有搬</b>，理由写在"官方那个清键入口为什么在我们这里不能照搬"
//
// 【少掉的那个入参】官方把这条方法做成 3 参 + 4 参两份：4 参那份多一个
// <c>ElementTheme effectiveTheme</c>，由协调器在挂载期把"祖先要求的主题"一路带下来
// （<c>Reconciler.Mount.cs:56/196</c> 的 <c>_ambientRequestedTheme</c>）。它存在的唯一理由是
// 官方要把 ThemeRef 在挂载那一刻解成<b>具体画笔快照</b>，而那时控件还没进树、
// 靠自己爬不到祖先的 RequestedTheme（官方注释叫 "the mount-theme bug"）。
// 本库的 ThemeRef 这一族解出来的是<b>活引用画笔</b>（<see cref="ThemeResource.Brush(string)"/>：
// 一个 key 一个共享 SolidColorBrush，切主题时宿主统一改它的 Color），
// 快照这件事不存在，入参也就没有可影响的计算——所以这里只有一个三参版本，
// <b>不是漏搬那一半</b>。代价与偏离记在 docs/official-parity.md 的 §C5：
// 活引用按应用级主题取色，官方能按子树自己的 RequestedTheme 取色。
//
// 【官方那个清键入口为什么在我们这里不能照搬】官方另有一条
// <c>RemoveManagedResourceKeys(fe)</c>（<c>:5588</c>），由 <c>ElementPool.CleanElement</c>
// 在控件回池那一刻调用。本库的回池复用（<c>Internal/RecyclingElementFactory</c> +
// <c>Handlers.Virtual.Bind</c>）不经过卸载：控件带着 <c>state.Slots</c> 里的元素记录一起停放，
// 再取出来时按"元素记录值相等"决定要不要 Patch。于是停放那一刻无条件清键是<b>有害的</b>：
// 滚回来还是同一项时 Patch 被跳过，覆盖被清光却没人再注入回去。
// 官方自己那条"撤键"臂本来就不依赖清键入口——<c>:5651</c> 的注释明写它是为
// "a pooled/reused control, or the Mount path"设计的（驱动量是 managed 集合 vs newOverrides，
// 与 oldOverrides 是否为 null 无关）。本库照这一条就够，弱键表随控件一起消失，不留残留。
// ============================================================

using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Elements;
using Windows.UI.Xaml;

namespace Reactor.Uwp.Internal;

/// <summary>
/// 把逐控件资源覆盖（lightweight styling）注进控件自己的
/// <see cref="FrameworkElement.Resources"/>。
/// </summary>
/// <remarks>
/// <para>
/// <b>为什么必须记住"哪些键是我们写的"。</b><c>Resources</c> 是控件自己的字典，
/// 里面还可能有 XAML 或别的代码写的同名键。撤覆盖时只能撤我们自己写进去的那批，
/// 否则就是在拆别人的东西；反过来，只按"上一轮的 oldOverrides"撤也不够——
/// 上一轮的记录可能已经是另一个控件复用过来的。官方 issue #675 就是这条，
/// 判据一律用"这份控件上的 managed 集合 vs 这一轮要写的键"。
/// </para>
/// <para>
/// <b>为什么键集合挂在控件上，不挂在元素记录上。</b>官方给的理由
/// （<c>Reconciler.cs:5636-5640</c>）是"托管包装可能被回收后重新投影"，
/// 而元素记录本来就是每轮新建的不可变值；<see cref="WeakTable{TKey,TValue}"/>
/// 同样是"随控件一起消失"，所以我们不需要那个 <c>ReactorState</c> 容器，
/// 也不需要谁在卸载时来 <c>Remove</c>（这张表的类注释写着：忘写也不泄漏）。
/// </para>
/// <para>
/// <b>调用点只有两处，缺一不可</b>：<c>Reconciler.BuildCore</c>（挂载，old 一律为 null）
/// 与 <c>Reconciler.PatchCore</c>（更新，old/new 都带上）。少挂载那一处，第一次渲染就没有覆盖；
/// 少更新那一处，改了颜色或整条撤掉 <c>.Resources()</c> 都不生效——两边同异由
/// <c>PropertyDriftTests</c> 与本族的哨兵盯着。
/// </para>
/// </remarks>
internal static class ResourceOverridesApplier
{
    /// <summary>
    /// 控件 → 本库在这个控件的 <c>Resources</c> 里写过的键。
    /// 弱键：<see cref="FrameworkElement"/> 不可达时条目自动消失。
    /// </summary>
    private static readonly WeakTable<FrameworkElement, HashSet<string>> ManagedKeys = new();

    /// <summary>
    /// 应用逐控件资源覆盖：字面值直接写，<see cref="Core.ThemeRef"/> 那批解成活引用画笔。
    /// </summary>
    /// <param name="framework">要接收覆盖的控件。</param>
    /// <param name="oldOverrides">上一轮的覆盖（挂载期为 null）。本方法的撤键不依赖它。</param>
    /// <param name="newOverrides">这一轮的覆盖；null 表示把该控件上我们写过的键全部撤掉。</param>
    internal static void ApplyResourceOverrides(
        FrameworkElement framework,
        ResourceOverrides? oldOverrides,
        ResourceOverrides? newOverrides)
    {
        // 拿这个控件的 managed 集合。没有覆盖要写、又从没写过键 → 这个控件身上没有我们的东西，
        // 直接收工，不为一次纯撤键的调用创建条目（官方同处理，:5641）。
        if (!ManagedKeys.TryGetValue(framework, out var managed))
        {
            if (newOverrides is null)
            {
                return;
            }

            managed = new HashSet<string>();
            ManagedKeys.Set(framework, managed);
        }

        // 撤掉这一轮不再声明的 managed 键。
        // 官方 issue #675：驱动量是 managed vs newOverrides，<b>不看 oldOverrides 是不是 null</b>。
        // 一个控件身上的 managed 键可能根本不是这一条 oldOverrides 带来的（复用过的控件、
        // 或挂载路径——挂载路径永远传 null）。要是把撤键挂在"oldOverrides 非 null"上，
        // 那些旧键就永久留在 fe.Resources 里。纯撤键时 managed 为空，这段是 no-op。
        if (managed.Count > 0)
        {
            var newKeys = newOverrides?.AllKeys.ToHashSet() ?? new HashSet<string>();
            foreach (var key in managed.ToArray())
            {
                if (!newKeys.Contains(key))
                {
                    framework.Resources?.Remove(key);
                    managed.Remove(key);
                }
            }
        }

        if (newOverrides is null)
        {
            return;
        }

        framework.Resources ??= new ResourceDictionary();

        // 字面值：颜色串 / 画笔 / double / CornerRadius，一律直接写。
        foreach (var (key, value) in newOverrides.Literals)
        {
            framework.Resources[key] = value;
            managed.Add(key);
        }

        // ThemeRef 那一批：解成画笔再写。官方这里是 ThemeRef.Resolve(...) 出快照、
        // 解不到（键不存在）就<b>不写也不登记</b>，好让控件保持默认外观；
        // 本库的 ThemeResource.Brush 对不存在的键会退化成透明画笔，
        // 照抄下去就是"资源键还没合并进来时把 ButtonBackground 涂成透明"——
        // 比默认外观更糟。所以先用 TryBrush 判一次能不能解，解不到就走官方那一条"跳过"。
        foreach (var (key, themeRef) in newOverrides.ThemeRefs)
        {
            if (!ThemeResource.TryBrush(themeRef.ResourceKey, out var brush))
            {
                continue;
            }

            framework.Resources[key] = brush;
            managed.Add(key);
        }
    }
}
