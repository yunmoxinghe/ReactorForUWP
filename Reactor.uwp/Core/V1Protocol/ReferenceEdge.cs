// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   文件：src/Reactor/Core/V1Protocol/ReferenceEdge.cs
//   许可：MIT — Copyright (c) Microsoft Corporation.
//
// 【2026-10-18 起是整文件搬运，不再是摘录】移植头原来那行「摘录：internal static class
// ReferenceDirtySet」**已删**——它现在会让 `port_diff.sh` 只截那 34 行比，把其余四个类型
// 排除在核对之外。删掉后核对升级为全文：归一化（丢 `//` 头注释与 `using`、折空行）两边
// 各 84 行，`diff` 输出 **0 行**。官方这个文件里的四个类型
// ReferenceEdgeBag / ReferenceEdge / ReferenceListEdge / ReferenceSlots 现在都有调用方了：
// spec 057 的"引用边修饰符"一族（LabeledByRef / DescribedBy / FlowsTo / FlowsFrom）
// 已经搬进 Internal/Reconciler.cs 的 ApplyModifierReferenceEdges。
// 原来这段写着"我们的库里还没有那一族，搬过来就是一堆没人调用的死码"——那句是对的，
// 但它当时被当成了"不搬"的理由，而真正的原因只是没人去搬：UWP 面上这四个属性全在
// （Windows.Foundation.UniversalApiContract 19.0.0.0 的 winmd 里逐条读到
// DescribedByProperty / FlowsToProperty / FlowsFromProperty / LabeledByProperty，
// 属性类型又用本项目同配置的编译探针钉过：三个列表属性都是
// IList<Windows.UI.Xaml.DependencyObject>，LabeledBy 是 Windows.UI.Xaml.UIElement，
// 与官方用的形状一模一样）。改动只有三处：① 补 using（官方靠 ImplicitUsings，
// 本项目显式关着）；② namespace 从"一个文件一块"改成官方的"两个块"（Bag 那一族在
// Microsoft.UI.Reactor.Core，批处理在 …Core.V1Protocol，照抄不改）；③ 本文件的出处说明。
//
// 【为什么非要 ReferenceDirtySet 这一节】ElementRef.SetCurrent 里那句
// `if (ReferenceDirtySet.TryEnqueue(this)) return;` 是官方语义的一部分：
// 一次提交内同一个 ref 换绑多次，CurrentChanged 只在提交末尾播一次。
// 不做这一节就只有两条路——要么删掉那句（行为不等价），要么让它恒为 false
// （每次换绑都同步广播，官方只在提交批之外这么干）。两条都比抄 30 行更糟。
// 官方把批的边界挂在 Reconciler.Reconcile 的首尾（Reconciler.cs:1720 / 1817），
// 我们挂在 Internal/Reconciler.cs 的 Build/PatchCore 首尾，见那两处的注释。
// ============================================================

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Reactor.Input;
using Windows.UI.Xaml;

namespace Microsoft.UI.Reactor.Core
{
    internal sealed class ReferenceEdgeBag
    {
        public readonly Dictionary<int, ReferenceEdge> Edges = new();
        public readonly Dictionary<int, ReferenceListEdge> ListEdges = new();
    }

    internal sealed class ReferenceEdge
    {
        public ElementRef? Cell;
        public Action<FrameworkElement?>? Handler;
        /// <summary>
        /// The target-property writer for this edge (e.g. set XYFocusRight / LabeledBy).
        /// Retained so teardown can clear the property — <c>Apply(ctrl, null)</c> — and not
        /// leave a stale relationship on a held or pooled control (spec 057 CR-002).
        /// </summary>
        public Action<FrameworkElement, FrameworkElement?>? Apply;
    }

    internal sealed class ReferenceListEdge
    {
        public readonly List<ElementRef> Cells = new();
        public Action<FrameworkElement?>? Handler;
        public Action<FrameworkElement>? Recompute;
        /// <summary>
        /// Empties the target list on teardown so a held/pooled control doesn't retain
        /// stale relationship entries (spec 057 CR-002).
        /// </summary>
        public Action<FrameworkElement>? Clear;
    }

    internal static class ReferenceSlots
    {
        public const int ModifierRef_LabeledBy = 200_000;
        public const int ModifierRef_DescribedBy = 200_001;
        public const int ModifierRef_FlowsTo = 200_002;
        public const int ModifierRef_FlowsFrom = 200_003;
        public const int ModifierRef_XYFocusUp = 200_010;
        public const int ModifierRef_XYFocusDown = 200_011;
        public const int ModifierRef_XYFocusLeft = 200_012;
        public const int ModifierRef_XYFocusRight = 200_013;
        public const int ModifierRef_ToolTipPlacementTarget = 200_020;
    }
}

namespace Microsoft.UI.Reactor.Core.V1Protocol
{
    internal static class ReferenceDirtySet
    {
        [ThreadStatic]
        private static HashSet<ElementRef>? s_dirty;

        [ThreadStatic]
        private static int s_depth;

        internal static void BeginCommit() => s_depth++;

        internal static bool TryEnqueue(ElementRef cell)
        {
            if (s_depth == 0) return false;
            (s_dirty ??= new()).Add(cell);
            return true;
        }

        internal static void EndCommitAndFlush()
        {
            if (--s_depth > 0) return;

            var set = s_dirty;
            if (set is null || set.Count == 0) return;

            int guard = 0;
            while (set.Count > 0 && guard++ < 64)
            {
                var arr = set.ToArray();
                set.Clear();
                foreach (var cell in arr)
                    cell.FlushDispatch();
            }
        }
    }
}
