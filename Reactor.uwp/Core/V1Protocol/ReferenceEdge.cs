// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   文件：src/Reactor/Core/V1Protocol/ReferenceEdge.cs
//   摘录：internal static class ReferenceDirtySet
//   许可：MIT — Copyright (c) Microsoft Corporation.
//
// 【摘录，不是整文件搬运】官方这个文件里还有 ReferenceEdgeBag / ReferenceEdge /
// ReferenceListEdge / ReferenceSlots 四个类型，它们属于 spec 057 的"引用边修饰符"
// 一族（LabeledBy / DescribedBy / FlowsTo / XYFocusUp…）——我们的库里还没有那一族，
// 搬过来就是一堆没人调用的死码。所以这里只取提交批那一段，逐行照抄，
// 改动只有三处：① 块作用域命名空间改成文件作用域；② 补 using（官方靠
// ImplicitUsings，本项目显式关着）；③ 类声明前留一行本文件的出处说明。
//
// 【为什么非要这一节】ElementRef.SetCurrent 里那句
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

namespace Microsoft.UI.Reactor.Core.V1Protocol;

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
