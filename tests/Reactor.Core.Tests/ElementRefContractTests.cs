using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Reactor.Core.Tests;

/// <summary>
/// 命令式 ref（ElementRef / <c>.Ref(...)</c> / Hooks 命名空间）这一族的源码级契约哨兵。
/// </summary>
/// <remarks>
/// <b>为什么这一族只能这么测。</b><c>ElementRef</c> 的载荷是
/// <c>Windows.UI.Xaml.FrameworkElement</c>，而无头测试工程的编译面里没有
/// Windows.UI.Xaml（要引得引 Contracts 包，那会破坏"零 NuGet 依赖"这条性质——
/// 见 Reactor.Core.Tests.csproj 里那段长注释）。更关键的是<b>造不出实例</b>：
/// UWP 的 XAML 类型在非 UWP 进程里根本new不出来，而这一族的全部意义就是
/// "把挂载好的控件写进槽里"。所以断言只能锚在真源码的<b>形状与次序</b>上，
/// 真机行为由 Gallery 的 ElementRefsPage / PointerInputPage / TeachingTipPage
/// 三个页面在 VS 里验证（这三个文件正是本批的靶子，迁移探针现在能零错误编过它们）。
/// <para>
/// <b>这里守的四类病。</b>①"逐行照抄"的文件被悄悄改掉一处——官方那两个钩子与
/// FocusManager 家族是原样搬运的，改一行就等于行为与官方分叉；②接线次序错了
/// （写在早退之后、清槽漏在组件分支之前）——两种都表现为"ref 指向一个已经不在树上的控件"；
/// ③成对的东西只剩一半（BeginCommit 没有 finally、Merge 忘了 Ref）；
/// ④平台适配回潮（代码行里又出现 Microsoft.UI.Xaml）。
/// 每条判据都对应一个能真发生的改法，不是摆设。
/// </para>
/// </remarks>
internal static class ElementRefContractTests
{
    // ── 判据里反复出现的那几个原文（写成常量是为了第九节能拿同一份文本去变异）──

    private const string ApplyModifiersSig = "private void ApplyModifiers(";
    private const string ApplyElementRefSig = "private static void ApplyElementRef(";
    private const string CleanupRefOnUnmountSig = "private static void CleanupRefOnUnmount(";
    private const string UnmountNodeSig = "private void UnmountNode(";

    private const string RefWiringLine = "ApplyElementRef(native, oldModifiers, modifiers);";
    private const string NullGuardLine =
        "if (modifiers is null || native is not FrameworkElement framework)";
    private const string CleanupCall = "CleanupRefOnUnmount(native, element);";
    private const string ComponentBranch =
        "if (native is Border wrapper && _componentNodes.TryGetValue(wrapper, out var node))";
    private const string UnmountCondition =
        "if (producerRef.Current is { } current && ReferenceEquals(current, native))";
    private const string BatchEnd =
        "Microsoft.UI.Reactor.Core.V1Protocol.ReferenceDirtySet.EndCommitAndFlush();";
    private const string SameValueGuard = "if (ReferenceEquals(_current, value)) return;";
    private const string EnqueueCall = "ReferenceDirtySet.TryEnqueue(this)) return;";

    /// <summary>批出口写在 finally 里的原文形状（跨行，靠 <see cref="Read"/> 统一行尾才可靠）。</summary>
    private static readonly string FinallyExit =
        "        finally\n        {\n            " + BatchEnd + "\n        }";

    public static void Run()
    {
        var root = RepoRoot();
        if (root is null)
        {
            Program.Check("找到仓库根目录", false, "没找到同时含 Reactor.uwp 与 tests 的目录");
            return;
        }

        var focus = Read(root, "Reactor.uwp", "Input", "FocusManager.cs");
        var useRef = Read(root, "Reactor.uwp", "Hooks", "UseElementRef.cs");
        var useFocus = Read(root, "Reactor.uwp", "Hooks", "UseElementFocus.cs");
        var dirty = Read(root, "Reactor.uwp", "Core", "V1Protocol", "ReferenceEdge.cs");
        var element = Read(root, "Reactor.uwp", "Core", "Element.cs");
        var extInput = Read(root, "Reactor.uwp", "Elements", "ElementExtensions.Input.cs");
        var rec = Read(root, "Reactor.uwp", "Internal", "Reconciler.cs");

        NamespaceShape(useRef, useFocus, focus);
        RefSlot(element, extInput);
        ReconcilerWiring(rec);
        UnmountSide(rec);
        CommitBatch(rec, dirty);
        OfficialSemantics(focus);
        PlatformAdaptation(focus, useRef, useFocus);
        HookShape(useRef, useFocus, root);
        MutationSelfCheck(rec, element, focus);
    }

    // ── 1. 这一批的靶子：命名空间的形状 ──────────────────────────

    /// <remarks>
    /// 官方把钩子放在 <c>Microsoft.UI.Reactor.Hooks</c>，我们过去全放在
    /// <c>.Core</c>。示例语料里 8 个文件写着 <c>using Microsoft.UI.Reactor.Hooks;</c>，
    /// 报错是 CS0234"命名空间下没有 Hooks"——缺的不是功能，是<b>名字的存在</b>。
    /// 这三条把"这个命名空间在我们库里真的有类型"钉住：以后谁把这两个文件
    /// 挪回 .Core，探针会立刻退回 5 个文件搬不过来。
    /// </remarks>
    private static void NamespaceShape(string useRef, string useFocus, string focus)
    {
        Program.Section("命令式 ref：Microsoft.UI.Reactor.Hooks 命名空间确实立起来了");

        Check("UseElementRef.cs 声明在 .Hooks",
            Contains(useRef, "namespace Microsoft.UI.Reactor.Hooks;"));
        Check("UseElementFocus.cs 声明在 .Hooks",
            Contains(useFocus, "namespace Microsoft.UI.Reactor.Hooks;"));
        Check("ElementRef 声明在 .Input（与官方同名）",
            Contains(focus, "namespace Microsoft.UI.Reactor.Input;"));
    }

    // ── 2. .Ref 槽位：声明、合并、两个重载 ──────────────────────

    private static void RefSlot(string element, string extInput)
    {
        Program.Section("命令式 ref：ElementModifiers.Ref 与 .Ref(...) 两个重载");

        Check("ElementModifiers 里有 Ref 槽（官方原文的类型与写法）",
            Contains(element,
                "public Microsoft.UI.Reactor.Input.ElementRef? Ref { get; init; }"));

        // Merge 忘了新字段是最典型的"record 加了属性但叠加路径没跟上"：
        // Button(x).Ref(r).Margin(4) 会走 Merge，漏一条就等于 ref 在链式之后消失。
        Check("Merge 携带 Ref（漏一条链式叠加就把 ref 洗掉）", MergeCarriesRef(element));
        Count(element, "Ref = other.Ref ?? Ref,", 1, "Merge 里 Ref 只该出现一次");

        Check("无类型重载原样（Modify + new ElementModifiers { Ref = target }）",
            Contains(extInput,
                "public static T Ref<T>(this T el, Microsoft.UI.Reactor.Input.ElementRef target) where T : Element =>"));
        Check("有类型重载存在且泛型约束指向 FrameworkElement",
            Contains(extInput,
                "public static T Ref<T, TElement>(this T el, Microsoft.UI.Reactor.Input.ElementRef<TElement> target)"));
        Check("有类型重载的约束是 Windows.UI.Xaml.FrameworkElement",
            Contains(extInput, "where TElement : Windows.UI.Xaml.FrameworkElement =>"));
        // 两个重载必须做同一件事：官方注释明说"行为完全等价，只是为了 IntelliSense
        // 与 DEBUG 断言"。哪天有人给有类型那条加了对分支，这里就红。
        Count(extInput, "Modify(el, new ElementModifiers { Ref = target });", 2,
            "两个 .Ref 重载共用同一条写入");
    }

    // ── 3. 协调器接线：次序与判据 ────────────────────────────────

    /// <remarks>
    /// <b>次序类判据一律先取方法体，再在方法体里比下标。</b>直接在整份源码上比是错的：
    /// 同一个名字既出现在方法上方的 <c>&lt;param&gt;</c>/<c>&lt;see cref&gt;</c> 文档里，
    /// 也可能在别处以形近写法出现，第一次命中的往往不是那段真实代码；
    /// 于是"先后关系"变成注释排版决定的东西——把代码挪坏了，下标却没动，哨兵没有牙。
    /// 这条不是推测：本批第一版就这么写，变异自证时把 <see cref="RefWiringLine"/>
    /// 移到早退之后，全套 1081 项照样绿，直到把它收进方法体才抓到。
    /// </remarks>
    private static void ReconcilerWiring(string rec)
    {
        Program.Section("命令式 ref：协调器把控件写进槽（次序即判据）");

        Check("mount 路径显式传 null 旧值",
            Contains(rec, "ApplyModifiers(native, element.Modifiers, oldModifiers: null);"));
        Check("update 路径把 old.Modifiers 传下去",
            Contains(rec, "ApplyModifiers(native, next.Modifiers, old.Modifiers);"));

        // 核心的一条：ref 的处理必须在 ApplyModifiers 的 null 早退之前。
        // 写在早退之后，"这一轮修饰符全没了"那种 element 就会让旧 ref 永远指着
        // 一个已经不代表它的控件——FocusManager 于是把焦点打到别人身上。
        Check("ref 接线走在 null 早退之前", RefWiringBeforeNullGuard(rec),
            Detail(RefWiringLine, NullGuardLine, MethodBody(rec, ApplyModifiersSig)));

        Check("换绑先清旧槽，且带 ReferenceEquals 判据（官方 CR-001）",
            Contains(rec, "if (oldRef is not null && !ReferenceEquals(oldRef, newRef))") &&
            Contains(rec, "oldRef.SetCurrent(null);"));
        Check("清旧槽走在写新槽之前", ClearOldBeforeWriteNew(rec),
            Detail("oldRef.SetCurrent(null);", "newRef.SetCurrent(fe);",
                MethodBody(rec, ApplyElementRefSig)));
        Check("写新槽之后紧跟类型断言", AssertAfterWriteNew(rec),
            Detail("newRef.SetCurrent(fe);", "AssertTypedRefMatch(newRef, fe);",
                MethodBody(rec, ApplyElementRefSig)));

        // mount 与 update 都要写：官方注释的理由是"控件从池里回收再用时 ref 要保持新鲜"。
        // 写槽的调用点总共三处（清旧、写新、卸载清），多一处就说明有人在别处偷写。
        var recCode = CodeOnly(rec);
        Count(recCode, "SetCurrent(", 3, "写 ref 槽的调用点");
    }

    // ── 4. 卸载侧 ────────────────────────────────────────────────

    private static void UnmountSide(string rec)
    {
        Program.Section("命令式 ref：卸载时清槽（先于组件分支、且只在还指着它时）");

        Check("卸载清槽走在组件分支之前", CleanupBeforeComponentBranch(rec),
            Detail(CleanupCall, "if (native is Border wrapper && _componentNodes",
                MethodBody(rec, UnmountNodeSig)));

        // 反向的那条判据同样不能少：update 换控件时新槽已经接好，
        // 之后调用方才卸载旧控件——无条件清会把刚接好的 ref 一起清成 null。
        Check("只在槽当前还指着这个控件时才清", UnmountClearIsConditional(rec));
        Count(rec, "if (element?.Modifiers?.Ref is not { } producerRef) return;", 1,
            "卸载侧的取槽只写一处");
    }

    // ── 5. 提交批 ────────────────────────────────────────────────

    /// <remarks>
    /// 官方把 <c>CurrentChanged</c> 的通知打在"一趟提交"里：一次提交内同一个 ref
    /// 换绑多次只播最后一次。批的边界挂在一进一出上，<b>出口必须在 finally 里</b>——
    /// 否则一次 patch 抛异常就把深度计数漏在那里，从此 SetCurrent 永远入队、
    /// 永远不播（最难查的那种坏法：焦点"偶尔"失灵，且日志里什么都没有）。
    /// </remarks>
    private static void CommitBatch(string rec, string dirty)
    {
        Program.Section("命令式 ref：ReferenceDirtySet 提交批（成对 + finally + depth==0 不入队）");

        const string begin = "Microsoft.UI.Reactor.Core.V1Protocol.ReferenceDirtySet.BeginCommit();";
        Count(rec, begin, 2, "Build 与 Patch 各开一次批");
        Count(rec, BatchEnd, 2, "Build 与 Patch 各收尾一次批");

        // 成对不是全部：出口还必须在 finally 里。写在 try 末尾的话，
        // 一次 patch 抛异常就把深度漏在那儿，从此 SetCurrent 只入队不播——
        // 表现为"焦点偶尔失灵，日志里什么都没有"。
        Check("两个批的出口都写在 finally 里", BothBatchExitsInFinally(rec),
            $"finally 里的出口 {Occurrences(rec, FinallyExit)} 处，应为 2");

        Check("Build 只做批，原方法体整块搬进 BuildCore",
            Contains(rec, "return BuildCore(element);") &&
            Contains(rec, "private UIElement BuildCore(Element element)"));

        Check("ReferenceDirtySet 在 depth==0 时不入队（脱离提交的 SetCurrent 必须立刻播）",
            Contains(dirty, "if (s_depth == 0) return false;"));
        Count(dirty, "[ThreadStatic]", 2,
            "深度计数与脏集各自都是 ThreadStatic 的（线程之间不串味）");
        Check("只有最外层那次提交真正 flush",
            Contains(dirty, "if (--s_depth > 0) return;"));
        Check("flush 循环有 64 次上限（订阅者再往里入队也不会死循环）",
            Contains(dirty, "while (set.Count > 0 && guard++ < 64)"));
        Check("flush 走的是官方的 FlushDispatch 而不是直接 RaiseCurrentChanged",
            Contains(dirty, "cell.FlushDispatch();"));
    }

    // ── 6. 原样搬进来的那几个类型：官方语义没被顺手改 ────────────

    private static void OfficialSemantics(string focus)
    {
        Program.Section("ElementRef 自身：官方那套重入护栏与转发器成对");

        Check("同值不换就不播（ReferenceEquals 早退）",
            Contains(focus, "if (ReferenceEquals(_current, value)) return;"));
        Check("入队判据走在同值早退之后（顺序反了会把重复通知堆进批里）",
            EnqueueAfterSameValueGuard(focus),
            Detail(SameValueGuard, EnqueueCall, focus));
        Check("重入深度上限 32",
            Contains(focus, "private const int MaxCurrentChangedDispatchDepth = 32;"));
        Check("重入与超深度一起挡",
            Contains(focus, "if (_dispatching || s_dispatchDepth >= MaxCurrentChangedDispatchDepth)"));
        Check("分发标记与深度在 finally 里双双复位",
            Contains(focus, "s_dispatchDepth--;") && Contains(focus, "_dispatching = false;") &&
            Index(focus, "finally") > 0 &&
            Index(focus, "s_dispatchDepth--;", Index(focus, "finally")) > 0);
        Check("订阅者计数留给拓扑测试（GetInvocationList 而不是数字段）",
            Contains(focus,
                "internal int CurrentChangedSubscriberCount => CurrentChanged?.GetInvocationList().Length ?? 0;"));
        // typed 包装的转发器：加第一个订阅才挂、清空最后一个订阅才摘。
        Check("typed 转发器挂上摘掉成对",
            Contains(focus, "_inner.CurrentChanged += OnInnerCurrentChanged;") &&
            Contains(focus, "_inner.CurrentChanged -= OnInnerCurrentChanged;"));
        Check("摘转发器的判据是\"typed 订阅空了且确实挂过\"",
            Contains(focus, "if (_typedCurrentChanged is null && _typedCurrentChangedForwarderAttached)"));
        Check("typed 读出去按 T 安全转（Release 下类型不符静默为 null）",
            Contains(focus, "public T? Current => _inner.Current as T;"));
        Check("隐式转换让 typed ref 直接喂给无类型的 .Ref / FocusManager",
            Contains(focus, "public static implicit operator ElementRef(ElementRef<T> typed) =>"));
        Check("期望类型记在内层，供协调器的 DEBUG 断言用",
            Contains(focus, "_inner.ExpectedType = typeof(T);"));
    }

    // ── 7. 平台适配不许回潮、也不许"顺手补全" ────────────────────

    private static void PlatformAdaptation(string focus, string useRef, string useFocus)
    {
        Program.Section("平台适配：代码行里不许再出现 Microsoft.UI.Xaml / Microsoft.UI.Dispatching");

        // 只看代码行：移植头与 XML 文档里留着的官方路径名不算回潮。
        var focusCode = CodeOnly(focus);
        var useRefCode = CodeOnly(useRef);
        var useFocusCode = CodeOnly(useFocus);

        Check("Input/FocusManager.cs 代码行零 Microsoft.UI.Xaml",
            !focusCode.Contains("Microsoft.UI.Xaml", StringComparison.Ordinal),
            FirstHit(focusCode, "Microsoft.UI.Xaml"));
        Check("Hooks/UseElementRef.cs 代码行零 Microsoft.UI.Xaml",
            !useRefCode.Contains("Microsoft.UI.Xaml", StringComparison.Ordinal),
            FirstHit(useRefCode, "Microsoft.UI.Xaml"));
        Check("Hooks/UseElementFocus.cs 代码行零 Microsoft.UI.Xaml",
            !useFocusCode.Contains("Microsoft.UI.Xaml", StringComparison.Ordinal),
            FirstHit(useFocusCode, "Microsoft.UI.Xaml"));
        Check("Hooks/UseElementFocus.cs 代码行零 Microsoft.UI.Dispatching",
            !useFocusCode.Contains("Microsoft.UI.Dispatching", StringComparison.Ordinal),
            FirstHit(useFocusCode, "Microsoft.UI.Dispatching"));

        // 这两条守的是"降级必须是显式的"：UWP 上非 Control 拿不到焦点。
        // 留着 fe.Focus( 等于假装那条重载存在；官方在 WinUI 3 上是有它的。
        Check("非 Control 走的是显式 false（不是偷偷留一个编不过的调用）",
            Contains(focusCode, "if (fe is Control ctrl) return ctrl.Focus(state);") &&
            Contains(focusCode, "return false;"));
        Check("代码行里不许出现 fe.Focus(",
            !focusCode.Contains("fe.Focus(", StringComparison.Ordinal),
            FirstHit(focusCode, "fe.Focus("));
        // FocusAsync 实测不需要适配：UWP 的 TryFocusAsync 返回
        // IAsyncOperation<FocusMovementResult>，和 WinUI 3 一样带 .Succeeded。
        Check("FocusAsync 保持官方的 await + result.Succeeded",
            Contains(focusCode, "Windows.UI.Xaml.Input.FocusManager.TryFocusAsync(fe, state);") &&
            Contains(focusCode, "return result.Succeeded;"));
    }

    // ── 8. 两个钩子的形状（官方注释里的理由也要有牙）────────────

    private static void HookShape(string useRef, string useFocus, string root)
    {
        Program.Section("Hooks 面：UseElementRef / UseElementFocus 的稳定性契约");

        // 官方在 UseElementRef 里专门写了一段：这里不许用 UseState。
        // 理由是 UseState 每帧都会求值一次初始值再把结果扔掉——身份就不稳了。
        Check("UseElementRef 用 UseMemo + 空依赖（官方注释：用 UseState 等于每帧重造）",
            Contains(useRef,
                "return ctx.UseMemo(static () => new ElementRef<T>(new ElementRef()), Array.Empty<object>());"));
        Check("UseElementRef 里没有退回 UseState",
            !useRef.Contains("ctx.UseState", StringComparison.Ordinal),
            FirstHit(useRef, "ctx.UseState"));

        Check("UseElementFocus 在渲染期抓 UI 调度器（回调可能来自后台线程）",
            Contains(useFocus, "Windows.System.DispatcherQueue.GetForCurrentThread();"));
        Check("调度器取不到时同步执行（无头/测试环境不能吞掉请求）",
            Contains(useFocus, "Microsoft.UI.Reactor.Input.FocusManager.Focus(elRef, state);"));
        Check("取到调度器时排队到下一拍（避开与布局抢跑）",
            Contains(useFocus,
                "uiQueue.TryEnqueue(() => Microsoft.UI.Reactor.Input.FocusManager.Focus(elRef, state));"));
        Check("GetForCurrentThread 的调用被 try 包住（无头环境会抛 COMException）",
            Contains(useFocus, "try { uiQueue = Windows.System.DispatcherQueue.GetForCurrentThread(); }") &&
            Contains(useFocus, "catch { uiQueue = null; }"));

        // 探针语料的三个独木桥文件用的都是 this.UseElementRef<T>() / this.UseElementFocus()
        // 这种组件扩展写法，两个文件都得给 Component 重载，否则 CS1061 接着卡。
        Check("两个钩子都有 Component 扩展重载（语料写的是 this.UseElementRef…）",
            Contains(useRef, "public static ElementRef<T> UseElementRef<T>(this Component component)") &&
            Contains(useFocus, "public static (ElementRef Ref, Action RequestFocus) UseElementFocus(this Component component,"));

        // 我们的 RenderContext.UseMemo 是 params object[]，官方调法传 Array.Empty<object>()
        // 也成立；这条把"两个工程的钩子签名对得上"钉住，防止哪天改成 IEnumerable 依赖。
        var ctx = Read(root, "Reactor.uwp", "Core", "RenderContext.cs");
        Check("RenderContext.UseMemo 的依赖参数仍是 params object[]",
            Contains(ctx, "public T UseMemo<T>(Func<T> factory, params object[] dependencies)"));
    }

    // ── 9. 变异自证：每条判据都得真的抓住一次对应的改坏 ────────

    /// <remarks>
    /// <b>这一段是本批唯一"测哨兵"的部分，而且是被迫加上的。</b>上面判据里有一半守的是
    /// <b>次序</b>，而次序哨兵最容易写成没有牙的：第一版直接在整份 <c>Reconciler.cs</c>
    /// 上比较两个下标，然后真把 <c>ApplyElementRef(...)</c> 挪到 null 早退之后重跑，
    /// 1081 项全部照绿。原因是那两个 needle 都先命中了方法上方的 <c>&lt;param&gt;</c>
    /// 文档与别处的形近写法，下标的先后由注释排版决定，跟代码怎么走无关。
    /// <para>
    /// 所以现在每条次序/存在性判据都写成纯函数（输入源码字符串，输出是否合规），
    /// 这里把"它守的那个改法"喂进同一个函数：原源码必须判绿、改坏必须判红，
    /// 缺一就算这条哨兵不合格。变异只做在内存里（改字符串，不动磁盘）——
    /// 上一批在磁盘上改完忘了还原，污染留在工作区，直到下一次跑套件冒出两条
    /// 跟本批毫不相干的失败（SelectionEcho）才发现，那种代价不该再付第二次。
    /// </para>
    /// </remarks>
    private static void MutationSelfCheck(string rec, string element, string focus)
    {
        Program.Section("变异自证：每条次序哨兵都要抓住一次对应的改坏");

        Mutate("ApplyModifiers 把 ref 接线挪到方法体末尾（即 null 早退之后）",
            RefWiringBeforeNullGuard, rec,
            MoveLineToBodyEnd(rec, ApplyModifiersSig, RefWiringLine));

        Mutate("ApplyElementRef 把清旧槽挪到写新槽之后",
            ClearOldBeforeWriteNew, rec,
            MoveLineToBodyEnd(rec, ApplyElementRefSig, "oldRef.SetCurrent(null);"));

        Mutate("ApplyElementRef 把类型断言挪到写新槽之前",
            AssertAfterWriteNew, rec,
            MoveLineBefore(rec, "AssertTypedRefMatch(newRef, fe);", "newRef.SetCurrent(fe);"));

        Mutate("CleanupRefOnUnmount 丢掉 ReferenceEquals（改成无条件清）",
            UnmountClearIsConditional, rec, RemoveLine(rec, UnmountCondition));

        Mutate("UnmountNode 把卸载清槽挪到方法体末尾（组件分支之后）",
            CleanupBeforeComponentBranch, rec,
            MoveLineToBodyEnd(rec, UnmountNodeSig, CleanupCall));

        Mutate("Build 的批出口从 finally 挪到 return 之前（finally 只剩空壳）",
            BothBatchExitsInFinally, rec,
            MoveLineBefore(rec, BatchEnd, "return BuildCore(element);"));

        Mutate("Element.Merge 丢掉 Ref 那一条叠加",
            MergeCarriesRef, element, RemoveLine(element, "Ref = other.Ref ?? Ref,"));

        Mutate("SetCurrent 把入队判据挪到同值早退之前",
            EnqueueAfterSameValueGuard, focus,
            MoveLineBefore(focus, EnqueueCall, SameValueGuard));
    }

    // ── 判据本体（纯函数，第九节要对同一份函数喂变异）──────────

    /// <summary>ref 接线必须走在 <c>ApplyModifiers</c> 的 null 早退之前。</summary>
    private static bool RefWiringBeforeNullGuard(string rec)
    {
        var body = MethodBody(rec, ApplyModifiersSig);
        return First(body, RefWiringLine) >= 0 &&
               First(body, NullGuardLine) > First(body, RefWiringLine);
    }

    /// <summary>换绑次序：清旧槽 → 写新槽。</summary>
    private static bool ClearOldBeforeWriteNew(string rec)
    {
        var body = MethodBody(rec, ApplyElementRefSig);
        return First(body, "oldRef.SetCurrent(null);") >= 0 &&
               First(body, "newRef.SetCurrent(fe);") > First(body, "oldRef.SetCurrent(null);");
    }

    /// <summary>写新槽之后紧跟 DEBUG 类型断言（先 assert 后写等于拿没接上的控件去断言）。</summary>
    private static bool AssertAfterWriteNew(string rec)
    {
        var body = MethodBody(rec, ApplyElementRefSig);
        return First(body, "newRef.SetCurrent(fe);") >= 0 &&
               First(body, "AssertTypedRefMatch(newRef, fe);") > First(body, "newRef.SetCurrent(fe);");
    }

    /// <summary>卸载清槽必须走在组件那条会直接 return 的分支之前。</summary>
    private static bool CleanupBeforeComponentBranch(string rec)
    {
        var body = MethodBody(rec, UnmountNodeSig);
        return First(body, CleanupCall) >= 0 &&
               First(body, ComponentBranch) > First(body, CleanupCall);
    }

    private static bool UnmountClearIsConditional(string rec) =>
        MethodBody(rec, CleanupRefOnUnmountSig).Contains(UnmountCondition, StringComparison.Ordinal);

    /// <summary>两个批的出口都得在 finally 里，一个都不许留在 try 末尾。</summary>
    private static bool BothBatchExitsInFinally(string rec) => Occurrences(rec, FinallyExit) == 2;

    private static bool MergeCarriesRef(string element) =>
        Contains(element, "Ref = other.Ref ?? Ref,");

    /// <summary>同值早退必须先于入队：反了就把"根本没变化"也堆进批里。</summary>
    private static bool EnqueueAfterSameValueGuard(string focus)
    {
        var guard = First(focus, SameValueGuard);
        return guard >= 0 && First(focus, EnqueueCall) > guard;
    }

    // ── 变异算子（只改内存里的字符串，不落盘）───────────────────

    private static void Mutate(string what, Func<string, bool> judge, string original, string mutated)
    {
        if (mutated == original)
        {
            Check("变异：" + what, false, "变异没生效（needle 写错了），这种自证是假的");
            return;
        }

        Check("变异：" + what, judge(original) && !judge(mutated),
            !judge(original) ? "原源码本身就不合规，无从自证" : "改坏之后判据仍为真——这条哨兵没有牙");
    }

    /// <summary>把含 <paramref name="lineNeedle"/> 的整行挪到含 <paramref name="anchorNeedle"/> 的整行之前。</summary>
    private static string MoveLineBefore(string source, string lineNeedle, string anchorNeedle)
    {
        var lines = source.Split('\n').ToList();
        var from = IndexOfLine(lines, lineNeedle, 0);
        if (from < 0) return source;

        var line = lines[from];
        lines.RemoveAt(from);

        var to = IndexOfLine(lines, anchorNeedle, 0);
        if (to < 0) return source;

        lines.Insert(to, line);
        return string.Join("\n", lines);
    }

    /// <summary>把方法体内的某一行挪到<b>方法体末尾</b>（= 一定在该方法所有早退之后）。</summary>
    private static string MoveLineToBodyEnd(string source, string signatureNeedle, string lineNeedle)
    {
        var lines = source.Split('\n').ToList();
        var sig = IndexOfLine(lines, signatureNeedle, 0);
        if (sig < 0) return source;

        var end = IndexOfMethodClose(lines, sig);
        if (end < 0) return source;

        var from = IndexOfLine(lines, lineNeedle, sig + 1);
        if (from < 0 || from >= end) return source;

        var line = lines[from];
        lines.RemoveAt(from);
        lines.Insert(end - 1, line);
        return string.Join("\n", lines);
    }

    private static string RemoveLine(string source, string lineNeedle)
    {
        var lines = source.Split('\n').ToList();
        var at = IndexOfLine(lines, lineNeedle, 0);
        if (at < 0) return source;

        lines.RemoveAt(at);
        return string.Join("\n", lines);
    }

    // ── 工具 ─────────────────────────────────────────────────────

    private static string? _root;

    private static void Check(string name, bool ok, string? detail = null) =>
        Program.Check(name, ok, detail);

    private static bool Contains(string haystack, string needle) =>
        haystack.Contains(needle, StringComparison.Ordinal);

    private static int Index(string haystack, string needle) =>
        haystack.IndexOf(needle, StringComparison.Ordinal);

    private static int Index(string haystack, string needle, int from) =>
        haystack.IndexOf(needle, from, StringComparison.Ordinal);

    /// <summary>第一次命中的下标；没命中返回 -1（比较式判据里 -1 一律判红，宁可误报不放过）。</summary>
    private static int First(string haystack, string needle) => Index(haystack, needle);

    private static int Occurrences(string haystack, string needle)
    {
        var count = 0;
        for (var at = 0; (at = haystack.IndexOf(needle, at, StringComparison.Ordinal)) >= 0;
             at += needle.Length)
            count++;

        return count;
    }

    /// <summary>次序判据的失败详情：把两个下标和搜索窗口的长度一起报出来，便于看出是不是窗口取错了。</summary>
    private static string Detail(string earlier, string later, string domain) =>
        $"窗口内 {earlier} 位于 {First(domain, earlier)}，{later} 位于 {First(domain, later)}，窗口长 {domain.Length}";

    /// <summary>
    /// 取某个方法的<b>方法体</b>：签名那一行之后，到与之同缩进、独占一行的 <c>}</c> 之前。
    /// 找不回来返回空串——所有基于它的判据因此一律判红。
    /// </summary>
    /// <remarks>
    /// <b>次序类判据必须先做这一步</b>（原因见第三节 remarks 与第九节开头）。
    /// 按缩进找收尾大括号、而不是做括号配对：本仓库方法体一律 4 空格缩进、收尾那个
    /// <c>}</c> 独占一行，而字符串内插的 <c>{</c> 会把括号计数带偏——
    /// 一条把搜索域搞错的哨兵比没有哨兵更糟，它会让人以为有人在改坏代码。
    /// </remarks>
    private static string MethodBody(string source, string signatureNeedle)
    {
        var lines = source.Split('\n');
        var sig = IndexOfLine(lines, signatureNeedle, 0);
        if (sig < 0) return "";

        var end = IndexOfMethodClose(lines, sig);
        if (end < 0) return "";

        return string.Join("\n", lines.Skip(sig + 1).Take(end - sig - 1));
    }

    /// <summary>方法收尾那一行的下标：与签名同缩进、内容恰为 <c>}</c>。</summary>
    private static int IndexOfMethodClose(IList<string> lines, int signatureLine)
    {
        var closing = new string(' ', IndentOf(lines[signatureLine])) + "}";
        for (var i = signatureLine + 1; i < lines.Count; i++)
        {
            if (lines[i].TrimEnd('\r') == closing) return i;
        }

        return -1;
    }

    private static int IndexOfLine(IList<string> lines, string needle, int from)
    {
        for (var i = from; i < lines.Count; i++)
        {
            if (lines[i].Contains(needle, StringComparison.Ordinal)) return i;
        }

        return -1;
    }

    private static int IndentOf(string line) => line.Length - line.TrimStart().Length;

    /// <summary>出现次数断言：少了是漏，多了通常是把同一件事写进了两条路。</summary>
    private static void Count(string haystack, string needle, int expected, string what)
    {
        var actual = 0;
        for (var at = 0; (at = haystack.IndexOf(needle, at, StringComparison.Ordinal)) >= 0; at += needle.Length)
            actual++;

        Program.Check($"{what}：出现 {expected} 次", actual == expected,
            actual == expected ? null : $"期望 {expected}，实际 {actual}（{needle}）");
    }

    /// <summary>丢掉注释行（<c>//</c> 与 <c>///</c>），只看代码。移植头里的官方路径名不算回潮。</summary>
    private static string CodeOnly(string source) =>
        string.Join("\n", source.Split('\n')
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));

    private static string FirstHit(string haystack, string needle)
    {
        var at = Index(haystack, needle);
        if (at < 0) return "";
        var line = 1 + haystack.Take(at).Count(c => c == '\n');
        return $"第 {line} 行附近：{haystack.Substring(at, Math.Min(60, haystack.Length - at))}";
    }

    /// <summary>
    /// 读源码并把行尾统一成 \n。
    /// </summary>
    /// <remarks>
    /// <b>为什么要这一步。</b>仓库开着 <c>core.autocrlf=true</c> 又没有
    /// <c>.gitattributes</c>，于是工作区里既有 LF 的文件也有 CRLF 的文件
    /// （实测：<c>Internal/Reconciler.cs</c> 是 CRLF，<c>Core/Element.cs</c> 是 LF）。
    /// 跨行 needle 在混排上会静默匹配不到——那会让"计数型"判据读数变成 0，
    /// 看着像"这条契约没被违反"，其实是探针瞎了。单行 needle 不受影响，
    /// 但这条口径统一了更省心。
    /// </remarks>
    private static string Read(string root, params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { root }.Concat(parts).ToArray()))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string? RepoRoot()
    {
        if (_root is not null) return _root;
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
}
