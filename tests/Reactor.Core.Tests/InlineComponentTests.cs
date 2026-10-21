using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

using Policy = global::Reactor.Uwp.Internal.InlineComponentPolicy;

namespace Reactor.Core.Tests;

/// <summary>
/// 内联函数组件一族（<c>FuncElement</c> / <c>MemoElement</c> / <c>RenderEachTime</c> /
/// <c>Memo</c>）的契约哨兵。分四面，每面各挡一种静默失真。
/// </summary>
/// <remarks>
/// <para>
/// <b>A 面：判据真跑。</b><c>Internal/InlineComponentPolicy.cs</c> 是<b>链进本工程真编译的库文件</b>
/// （csproj 里那条 Link 本文件自己也钉），所以这些断言喂的是运行期那一份实现，不是仿真。
/// memo 闸门有四个分支（两侧 null / 一侧 null / 长度不等 / 逐项 <c>Equals</c>），
/// 写歪任何一条源码照样编译、形状照样在——只有喂值才响。
/// 与 <c>FrameNavigationGuardTests</c>、<c>CommandHostContractTests</c> 同一做法。
/// </para>
/// <para>
/// <b>B 面：声明面与官方现读对照。</b>位置参数的名字、顺序、可选性一歪，官方调用点就落到
/// 另一个重载或另一格语义上（不是编译错）。这一面每条都要求官方文本读得到原话，
/// 读不到判红——"官方是 X"必须有外部预言，不能拿我们自己的注释当证据。
/// 引官方<b>散文</b>的那几条读的是未剥注释的原文（否则判据与剥注释互相抵消），
/// 引<b>代码形状</b>的那几条读剥过注释的文本（否则一条注释里的写法就能顶绿）。
/// </para>
/// <para>
/// <b>C 面：接线钉在方法体里。</b><c>Reconciler</c> 整类要 <c>Windows.UI.Xaml</c>，
/// 无头工程链不进（同一条边界实测过，CS0234）。断言锚在<b>大括号配平切出来的方法体</b>上，
/// 不用"声明后 N 行"那种窗口（那种窗口会被自己新加的注释挤出窗外：真源码恒红、合成反例恒绿）。
/// 切完还要判<b>次序</b>：<c>SourceElement</c> 的刷新必须排在 <c>if (depsChanged)</c> <b>之前</b>，
/// <c>MemoDependencies</c> 的写入必须排在<b>里面</b>——位置对了才是官方语义，位置错了形状一模一样。
/// </para>
/// <para>
/// <b>D 面：变异自证。</b>五条文本判据都先自校准（真源码必须成立），再各拿一个
/// "形状还在、语义没了"的合成变体量一遍，变体必须红。判据对变体不响，
/// 说明它在量形状而不是量语义。
/// </para>
/// <para>
/// 这一族<b>运行期那一档不在这里</b>：内联组件真渲染、重渲染的实际次数、hook 槽位跨轮稳定、
/// 卸载跑 cleanup，只有 UWP 运行期出证据。本文件不冒充那一档；
/// 分工与缺口记在 <c>docs/parity/api-gap.md</c> 内联组件那一节。
/// </para>
/// </remarks>
internal static class InlineComponentTests
{
    public static void Run()
    {
        Program.Section("内联函数组件 W4.1：memo 闸门真跑 + 声明面对官方 + 方法体接线 + 变异自证");

        RunGateTruthTable();
        RunDeclarationShape();
        RunWiringSentinels();
        RunMutationProof();
    }

    // ══════════════════════════════════════════════════════════════════
    //  A 面：判据真跑（期望值取自官方 :2029-2031 与 :3097-3105）
    // ══════════════════════════════════════════════════════════════════

    private static void RunGateTruthTable()
    {
        var one = new object?[] { 1 };
        var oneAgain = new object?[] { 1 };
        var two = new object?[] { 1, 2 };
        var other = new object?[] { 2 };
        var asDouble = new object?[] { 1.0 };
        var empty = new object?[0];
        var nulls = new object?[] { null };
        var point = new Point(1);
        var samePoint = new Point(1);
        var inner = new object?[] { 1 };
        var innerTwin = new object?[] { 1 };

        Func<int> f = () => 41;
        Func<int> g = () => 41;

        // ── 闸门本体：官方那四个分支 ──────────────────────────────────
        Program.Check(
            "两侧都没依赖 ⇒ 不随父级重渲染（官方注释原文 both null = render once, never re-render from parent）",
            !Policy.MemoShouldRerender(null, null));
        Program.Check(
            "上一轮 null、这一轮有依赖 ⇒ 变了（缺这一支，Memo 首次给出依赖就永远不渲染）",
            Policy.MemoShouldRerender(null, one));
        Program.Check(
            "上一轮有、这一轮 null ⇒ 变了（对称那一支；去掉后'把依赖数组删掉'那一轮不响应）",
            Policy.MemoShouldRerender(one, null));
        Program.Check(
            "逐项相等 ⇒ 没变（值相等就跳过；这条判不准就是每次父渲染都白重算）",
            !Policy.MemoShouldRerender(one, oneAgain));
        Program.Check("逐项不等 ⇒ 变了", Policy.MemoShouldRerender(one, other));
        Program.Check("长度不等 ⇒ 变了（官方 DepsEqual 第一句就是长度）", Policy.MemoShouldRerender(two, one));
        Program.Check(
            "两边依赖都是 null 值 ⇒ 没变（Equals(null, null) 为真，不是'缺值即变了'）",
            !Policy.MemoShouldRerender(nulls, new object?[] { null }));
        Program.Check(
            "1 与 1.0 ⇒ 变了（装箱异构，object.Equals 先比类型；判'没变'等于我们偷偷放宽了依赖类型）",
            Policy.MemoShouldRerender(one, asDouble));
        Program.Check(
            "record 按值相等 ⇒ 没变（官方用 Equals，值语义类型因此能当依赖用）",
            !Policy.MemoShouldRerender(new object?[] { point }, new object?[] { samePoint }));

        // 委托作依赖：官方没有任何特殊处理，于是"同一个委托"与"每轮新造的闭包"是两个分支。
        Program.Check("同一个委托实例作依赖 ⇒ 没变",
            !Policy.MemoShouldRerender(new object?[] { f }, new object?[] { f }));
        Program.Check(
            "两个内容相同的委托 ⇒ 变了（委托按引用判等，官方如此；改成按方法比就是我们自己的语义了）",
            Policy.MemoShouldRerender(new object?[] { f }, new object?[] { g }));
        Program.Check(
            "依赖里嵌数组：内容相同、引用不同 ⇒ 变了（官方只做一层 Equals，不做结构深比较）",
            Policy.MemoShouldRerender(new object?[] { inner }, new object?[] { innerTwin }));

        // ── DepsEqual 本体（官方 :3097-3105）──────────────────────────
        Program.Check("DepsEqual：空 vs 空 ⇒ 相等（长度 0，循环不进）",
            Policy.DepsEqual(empty, new object?[0]));
        Program.Check("DepsEqual：长度 0 vs 1 ⇒ 不等", !Policy.DepsEqual(empty, one));
        Program.Check("DepsEqual：自己比自己相等（同一引用）", Policy.DepsEqual(one, one));

        // ── 工厂侧的归一（官方 Dsl.cs:1177-1178）──────────────────────
        Program.Check("NormalizeDependencies：空数组 ⇒ null", Policy.NormalizeDependencies(empty) is null);
        Program.Check("NormalizeDependencies：非空原样留（归一只管空数组）",
            ReferenceEquals(Policy.NormalizeDependencies(one), one));
        Program.Check("NormalizeDependencies：null 保持 null（直接构造记录那条路也问同一个判据）",
            Policy.NormalizeDependencies(null) is null);

        // 这条是"归一不是糖"的证据：挂载时节点存的是归一后的 null，工厂若不归一，
        // 下一轮元素带 [] 进来就按"一侧 null"判成变了 ⇒ 每轮都重渲染，Memo 退化成 FuncElement。
        Program.Check(
            "归一是承重的：null 对空数组会被判成'变了'，归一之后才是'没变'",
            Policy.MemoShouldRerender(null, empty)
            && !Policy.MemoShouldRerender(null, Policy.NormalizeDependencies(empty)));

        // ── 变异对照：这张表必须能识破四种具体的写歪方式 ───────────────
        var rows = new (object?[]? Prev, object?[]? Cur, bool Expected)[]
        {
            (null, null, false),
            (null, one, true),
            (one, null, true),
            (one, oneAgain, false),
            (one, other, true),
            (two, one, true),
            (new object?[] { inner }, new object?[] { innerTwin }, true),
        };

        foreach (var (name, variant) in new (string, Func<object?[]?, object?[]?, bool>)[]
                 {
                     ("少了『两侧 null』那一支", MissingBothNullArm),
                     ("少了『一侧 null』那一支", MissingOneNullArm),
                     ("只比长度、不比内容", LengthOnly),
                     ("改成结构深比较", DeepCompare),
                 })
        {
            var disagrees = rows.Count(r => variant(r.Prev, r.Cur) != r.Expected);
            Program.Check(
                $"真值表能识破「{name}」（{disagrees} 行结果不同）",
                disagrees > 0);

            // 反向自证：错写法必须【至少】在一行上与真判据一致，
            // 否则那张表只是在区分"我们 vs 全世界"，没在区分这一族的具体错法。
            Program.Check(
                $"「{name}」不是全盘皆错（仍有行与真判据一致 ⇒ 分辨力落在特定那一行）",
                rows.Any(r => variant(r.Prev, r.Cur) == r.Expected));
        }

        Program.Check(
            "我们的实现与真值表逐行一致",
            rows.All(r => Policy.MemoShouldRerender(r.Prev, r.Cur) == r.Expected));

        // 自欺对照：看着像深比较、其实与官方逐字同结果的那一种，【不许】当变异用。
        // （本文件第一版就是拿它当"变异四"的，结果"识破"数为 0 才暴露——记在这儿，
        // 免得下一个人在同一处再摔一次。）
        bool ShallowSequenceEqual(object?[]? p, object?[]? c) =>
            p is null && c is null ? false : p is null || c is null || !p.SequenceEqual(c);
        Program.Check(
            "对照：外层 SequenceEqual 与真判据【逐行同结果】⇒ 它不是变异，用它自证等于没自证",
            rows.All(r => ShallowSequenceEqual(r.Prev, r.Cur)
                == Policy.MemoShouldRerender(r.Prev, r.Cur)));
    }

    /// <summary>错写法一：把"两侧都 null"当成变了（官方的 render-once 语义没了）。</summary>
    private static bool MissingBothNullArm(object?[]? prev, object?[]? cur) =>
        prev is null || cur is null || !Policy.DepsEqual(prev, cur);

    /// <summary>错写法二：只处理"两侧都 null"，一侧 null 那一支漏了。</summary>
    private static bool MissingOneNullArm(object?[]? prev, object?[]? cur) =>
        prev is null && cur is null
            ? false
            : prev is not null && cur is not null && !Policy.DepsEqual(prev, cur);

    /// <summary>错写法三：只比长度，内容不逐项比。</summary>
    private static bool LengthOnly(object?[]? prev, object?[]? cur) =>
        prev is null && cur is null
            ? false
            : prev is null || cur is null || prev.Length != cur.Length;

    /// <summary>
    /// 错写法四：把一层 <c>Equals</c> 换成结构比较（官方没有，加了就是另一套语义）。
    /// <b>必须写成递归的那一种</b>：外层套一个 <c>SequenceEqual</c> 看着像深比较，
    /// 其实和官方的 <c>DepsEqual</c> 逐字同结果（数组元素仍是按引用比的 <c>object</c>），
    /// 那样的"变异"对判据不可能转红，写在自证里就是自欺。
    /// </summary>
    private static bool DeepCompare(object?[]? prev, object?[]? cur)
    {
        if (prev is null && cur is null) return false;
        if (prev is null || cur is null) return true;
        return !DeepEquals(prev, cur);
    }

    private static bool DeepEquals(object?[] a, object?[] b)
    {
        if (a.Length != b.Length) return false;

        for (var i = 0; i < a.Length; i++)
        {
            if (a[i] is object?[] x && b[i] is object?[] y)
            {
                if (!DeepEquals(x, y)) return false;
            }
            else if (!Equals(a[i], b[i]))
            {
                return false;
            }
        }

        return true;
    }

    private sealed record Point(int X);

    // ══════════════════════════════════════════════════════════════════
    //  B 面：声明面（官方现读 = 外部预言）
    // ══════════════════════════════════════════════════════════════════

    private static void RunDeclarationShape()
    {
        var root = RepoRoot();
        if (root is null)
        {
            Program.Check("仓库根在位", false);
            return;
        }

        var ourElement = OurCode(root, "Core", "Element.cs");
        var ourNode = OurCode(root, "Core", "ComponentNode.cs");
        var ourFactories = OurCode(root, "Elements", "Factories.cs");
        var ourPolicy = OurCode(root, "Internal", "InlineComponentPolicy.cs");
        foreach (var (name, text) in new[]
                 {
                     ("Core/Element.cs", ourElement),
                     ("Core/ComponentNode.cs", ourNode),
                     ("Elements/Factories.cs", ourFactories),
                     ("Internal/InlineComponentPolicy.cs", ourPolicy),
                 })
        {
            if (text.Length == 0)
            {
                Program.Check($"源文件在位（缺 {name}）", false);
                return;
            }
        }

        var officialRoot = OfficialRoot();
        if (officialRoot is null)
        {
            Program.Check("官方克隆在位（这一族每条判据都引官方行号，没外部预言不给绿）", false);
            return;
        }

        var officialElementPath = Path.Combine(officialRoot, "src", "Reactor", "Core", "Element.cs");
        var officialDslPath = Path.Combine(officialRoot, "src", "Reactor", "Elements", "Dsl.cs");
        var officialReconcilerPath = Path.Combine(officialRoot, "src", "Reactor", "Core", "Reconciler.cs");
        var officialMountPath = Path.Combine(officialRoot, "src", "Reactor", "Core", "Reconciler.Mount.cs");
        var officialUpdatePath = Path.Combine(officialRoot, "src", "Reactor", "Core", "Reconciler.Update.cs");
        if (new[] { officialElementPath, officialDslPath, officialReconcilerPath, officialMountPath, officialUpdatePath }
                .Any(p => !File.Exists(p)))
        {
            Program.Check("官方 Element.cs / Dsl.cs / Reconciler*.cs 读得到", false);
            return;
        }

        // 代码形状用剥注释的版本，散文原文用未剥的版本（见类注释 B 面那段）。
        var officialElement = Code(officialElementPath);
        var officialDsl = Code(officialDslPath);
        var officialReconciler = Code(officialReconcilerPath);
        var officialMount = Code(officialMountPath);
        var officialUpdate = Code(officialUpdatePath);
        var officialElementProse = Raw(officialElementPath);
        var officialDslProse = Raw(officialDslPath);
        var officialReconcilerProse = Raw(officialReconcilerPath);
        var officialNodeProse = Extract(officialReconcilerProse, "internal class ComponentNode", 1600);

        // ── 官方那一侧：注释里引的每一句都现读 ────────────────────────
        Program.Check(
            "官方 FuncElement 声明原文（Element.cs:1616，public record、不 sealed）",
            Regex.IsMatch(officialElement,
                @"public record FuncElement\(Func<RenderContext, Element> RenderFunc\) : Element;"));
        Program.Check(
            "官方 MemoElement 声明原文（Element.cs:1622，Dependencies 可选、默认 null）",
            Regex.IsMatch(officialElement,
                @"public record MemoElement\(Func<RenderContext, Element> RenderFunc,\s*object\?\[\]\? Dependencies = null\)\s*:\s*Element;"));
        Program.Check(
            "官方 null 依赖的语义原文（'render once on mount + self-triggered state changes only'）",
            officialElementProse.Contains("null Dependencies = render once on mount + self-triggered state changes only."));
        Program.Check(
            "官方 RenderEachTime 是唯一的 FuncElement 工厂（原 Func(...) 已改名，别名不存在）",
            Regex.Matches(officialDsl, @"public static FuncElement").Count == 1
            && officialDsl.Contains("public static FuncElement RenderEachTime("));
        Program.Check(
            "官方改名理由原文（'Made explicit so the reader'）",
            officialDslProse.Contains("Made explicit so the reader"));
        Program.Check(
            "官方 Memo 工厂里那句空数组归一（Dsl.cs:1177-1178）",
            officialDsl.Contains("public static MemoElement Memo(")
            && officialDsl.Contains("dependencies.Length == 0 ? null : dependencies"));
        Program.Check(
            "官方闸门读的是节点上的 MemoDependencies（:2027）",
            officialReconciler.Contains("var oldDeps = node.MemoDependencies;"));
        Program.Check(
            "官方闸门的 null 语义原文（:2029-2031 三个分支一字不差）",
            officialReconciler.Contains("oldDeps is null && newDeps is null")
            && officialReconcilerProse.Contains("both null = render once, never re-render from parent")
            && officialReconciler.Contains("oldDeps is null || newDeps is null || !DepsEqual(oldDeps, newDeps)"));
        Program.Check(
            "官方 DepsEqual 本体（长度 + 逐项 Equals，一层）",
            officialReconciler.Contains("private static bool DepsEqual(object?[] prev, object?[] next)")
            && officialReconciler.Contains("if (prev.Length != next.Length) return false;")
            && officialReconciler.Contains("if (!Equals(prev[i], next[i])) return false;"));
        Program.Check(
            "官方节点上有 MemoDependencies，且注释写明 null = render once",
            officialNodeProse.Contains("public object?[]? MemoDependencies { get; set; }")
            && officialNodeProse.Contains("null = render once"));
        Program.Check(
            "官方节点上的 Component 与 Context 都可空（类组件走 Component，func/memo 走 Context）",
            officialNodeProse.Contains("public Component? Component { get; set; }")
            && officialNodeProse.Contains("public RenderContext? Context { get; set; }"));
        Program.Check(
            "官方跳过重渲染那一轮仍写 node.Element = newEl（:2039，就是我们那条 stale-delegate guard 的依据）",
            officialReconciler.Contains("node.Element = newEl;"));
        Program.Check(
            "官方只在真渲染之后写依赖基线（:2188-2189 那对语句在 else if 里）",
            officialReconciler.Contains("else if (newEl is MemoElement memoEl)")
            && officialReconciler.Contains("node.MemoDependencies = memoEl.Dependencies;"));
        Program.Check(
            "官方挂载 memo 时就把依赖存进节点（Mount.cs:930）",
            officialMount.Contains("MemoDependencies = memoElement.Dependencies,"));
        Program.Check(
            "官方 func/memo 各有一条 Mount，都以 new RenderContext() 起手（:884 / :923）",
            officialMount.Contains("private UIElement MountFuncComponent(FuncElement funcElement,")
            && officialMount.Contains("private UIElement MountMemoComponent(MemoElement memoElement,")
            && Regex.Matches(officialMount, @"var ctx = new RenderContext\(\);").Count >= 2);
        Program.Check(
            "官方渲染分派把 func 与 memo 的委托都喂同一个 node.Context",
            officialReconciler.Contains("func.RenderFunc(node.Context)")
            && officialReconciler.Contains("memo.RenderFunc(node.Context)"));
        Program.Check(
            "官方更新期三类都路由到 UpdateComponent（Update.cs:220-225）",
            officialUpdate.Contains("(FuncElement, FuncElement, _)")
            && officialUpdate.Contains("(MemoElement, MemoElement, _)"));

        // ── 我们这一侧：声明面逐条对上 ────────────────────────────────
        Program.Check(
            "我们的 FuncElement：位置参数名与类型与官方一致（RenderFunc）",
            ourElement.Contains("public record FuncElement(Func<RenderContext, Element> RenderFunc) : Element;"));
        Program.Check(
            "我们的 MemoElement：Dependencies 可选、默认 null，与官方同形",
            Regex.IsMatch(ourElement,
                @"public record MemoElement\(\s*Func<RenderContext, Element> RenderFunc,\s*object\?\[\]\? Dependencies = null\)\s*:\s*Element;"));
        Program.Check(
            "两条记录都不 sealed（官方不 sealed；sealed 掉就是 API 层面的偏离，不是实现细节）",
            !ourElement.Contains("public sealed record FuncElement")
            && !ourElement.Contains("public sealed record MemoElement"));

        Program.Check(
            "我们的 RenderEachTime：签名与官方同形，体里就是 new(render)",
            ourFactories.Contains("public static FuncElement RenderEachTime(")
            && ourFactories.Contains("=> new(render);"));
        Program.Check(
            "我们的 Memo：params 依赖数组 + 工厂侧归一（与协调器共用同一份政策文件）",
            ourFactories.Contains("public static MemoElement Memo(")
            && ourFactories.Contains("params object?[] dependencies")
            && ourFactories.Contains("NormalizeDependencies(dependencies)"));
        Program.Check(
            "反向：不提供官方已淘汰的 Func(...) 别名（请回来就把'漏写依赖数组'那个歧义又立起来）",
            !Regex.IsMatch(ourFactories, @"static\s+FuncElement\s+Func\s*\("));
        Program.Check(
            "反向：KeyedMemoElement / Memo(key, ...) 本批【不声明】（key 缓存要先在 NativeElementFactory 立起来）",
            !ourElement.Contains("KeyedMemoElement")
            && !Regex.IsMatch(ourFactories, @"static\s+\w*MemoElement\s+Memo<"));

        Program.Check(
            "判据本体三个分支都在（两侧 null / 一侧 null / DepsEqual）",
            ourPolicy.Contains("previous is null && current is null")
            && ourPolicy.Contains("previous is null || current is null || !DepsEqual(previous, current)"));
        Program.Check(
            "DepsEqual 只有一层 Equals（没有 SequenceEqual、没有结构递归 ⇒ 与官方同判据）",
            ourPolicy.Contains("if (!Equals(prev[i], next[i]))")
            && !ourPolicy.Contains("SequenceEqual"));

        Program.Check(
            "节点上有 MemoDependencies，形状与官方一致",
            ourNode.Contains("public object?[]? MemoDependencies { get; set; }"));
        Program.Check(
            "节点上的渲染依据叫 SourceElement（官方叫 Element，同一个角色）",
            ourNode.Contains("public Element? SourceElement { get; set; }"));
        Program.Check(
            "Instance / ComponentType 可空（内联组件没有类），Context 由节点必带",
            ourNode.Contains("public Component? Instance { get; init; }")
            && ourNode.Contains("public Type? ComponentType { get; init; }")
            && ourNode.Contains("public required RenderContext Context { get; init; }"));
        Program.Check(
            "已声明的形状偏离【写在账里】：官方 Context 可空、我们 required（等价性由 C 面那条'类组件 context = component.Context'钉住）",
            officialNodeProse.Contains("public RenderContext? Context") && ourNode.Contains("required RenderContext"));
    }

    // ══════════════════════════════════════════════════════════════════
    //  C 面：接线（方法体窗口 + 次序 + 反向禁令）
    // ══════════════════════════════════════════════════════════════════

    private static void RunWiringSentinels()
    {
        var root = RepoRoot();
        if (root is null)
        {
            Program.Check("仓库根在位", false);
            return;
        }

        var reconciler = OurCode(root, "Internal", "Reconciler.cs");
        if (reconciler.Length == 0)
        {
            Program.Check("源文件在位（缺 Internal/Reconciler.cs）", false);
            return;
        }

        var buildCore = Balance(reconciler, "private UIElement BuildCore(");
        var patchCore = Balance(reconciler, "private void PatchCore(");
        var buildComponent = Balance(reconciler, "private Border BuildComponent(Element element)");
        var renderCore = Balance(reconciler, "private void RenderComponentTreeCore(");
        var patchComponent = Balance(reconciler, "private void PatchComponent(Border wrapper, Element next)");
        Program.Check(
            "五段方法体都切得出来（切不出 = 签名被改，判据窗口失效）",
            buildCore.Length > 200 && patchCore.Length > 200 && buildComponent.Length > 400
            && renderCore.Length > 200 && patchComponent.Length > 400,
            $"BuildCore {buildCore.Length} / PatchCore {patchCore.Length} / BuildComponent {buildComponent.Length} / RenderCore {renderCore.Length} / PatchComponent {patchComponent.Length}");

        // ── ① 分发：两条路都认这三类 ─────────────────────────────────
        Program.Check(
            "挂载分发认三类，且判据在 BuildCore 体里（不是文件里随便哪一行）",
            buildCore.Contains("element is ComponentElement or FuncElement or MemoElement")
            && buildCore.Contains("native = BuildComponent(element);"));
        Program.Check(
            "更新分发认三类，且仍要求 Border 锚点",
            patchCore.Contains("next is ComponentElement or FuncElement or MemoElement")
            && patchCore.Contains("PatchComponent(wrapper, next);"));

        // ── ② 挂载：类组件与内联组件共用一条路径、一张表 ──────────────
        Program.Check(
            "类组件的上下文取自实例（node.Context 与 Instance.Context 是同一个对象 ⇒ C 面那条禁令才成立）",
            buildComponent.Contains("context = component.Context;"));
        Program.Check(
            "内联组件自建 RenderContext（官方 MountFuncComponent 第一行同形）",
            buildComponent.Contains("context = new RenderContext();"));
        Program.Check("节点登记渲染依据 SourceElement = element",
            buildComponent.Contains("SourceElement = element,"));
        Program.Check("挂载即存依赖，且只有 memo 存（func 那条路必须留 null）",
            buildComponent.Contains("MemoDependencies = (element as MemoElement)?.Dependencies,"));
        Program.Check("登记进的是那张唯一的组件表（卸载递归 / 批处理 / 宿主查找自动覆盖内联组件）",
            buildComponent.Contains("_componentNodes[wrapper] = node;"));

        var unmount = Balance(reconciler, "private void UnmountTree(UIElement native, Element? element)");
        Program.Check("卸载走同一张表（没有第二套'内联组件登记表'可以忘记摘）",
            unmount.Contains("_componentNodes.TryGetValue(wrapper, out var node)"));

        // ── ③ 渲染分派：三条分支共用一个 context，依据从节点取 ────────
        Program.Check("类组件那一支仍走 Instance",
            renderCore.Contains("if (node.Instance is { } instance)")
            && renderCore.Contains("nextElement = instance.Render();"));
        Program.Check(
            "内联那一支从节点的 SourceElement 取委托（自触发渲染没有'新元素'传进来）",
            renderCore.Contains("var render = node.SourceElement switch")
            && renderCore.Contains("FuncElement func => func.RenderFunc,")
            && renderCore.Contains("MemoElement memo => memo.RenderFunc,"));
        Program.Check(
            "内联两支都用同一个 node.Context 跑 BeginRender/EndRender（hook 槽位跨轮稳定的前提）",
            renderCore.Contains("node.Context.BeginRender(node.ContextScope);")
            && renderCore.Contains("nextElement = render(node.Context);")
            && renderCore.Contains("node.Context.EndRender();"));
        Program.Check(
            "没有渲染依据时抛异常，不是静默返回（静默返回就是白屏还绿）",
            renderCore.Contains("null => throw new NotSupportedException")
            && renderCore.Contains("var other => throw new NotSupportedException"));

        // ── ④ 更新闸门：三条，加两处次序 ─────────────────────────────
        Program.Check(
            "种类变化才整子树重建：判据是声明元素的具体类型，不再依赖 ComponentType 非空",
            patchComponent.Contains("node.SourceElement?.GetType() != next.GetType()")
            && patchComponent.Contains("next is ComponentElement nextClass && node.ComponentType != nextClass.ComponentType"));
        Program.Check("重建前跑 cleanup，用的也是 node.Context",
            patchComponent.Contains("node.Context.RunCleanups();"));
        Program.Check("遍历期刷新祖先 Provide 的快照（类组件与内联组件同一条路）",
            patchComponent.Contains("node.ContextScope.ReplaceWith(_contextScope);"));

        var classArm = Balance(patchComponent, "if (next is ComponentElement nextComp)");
        Program.Check(
            "类组件那一支仍只看 props / ShouldUpdate，看完就 return（不让内联支再判一次）",
            classArm.Contains("receiver.UpdateProps(nextComp.Props)")
            && classArm.Contains("return;"));

        var funcArm = Balance(patchComponent, "if (next is FuncElement)");
        Program.Check(
            "FuncElement 无条件重渲染：这一支【不许】出现任何依赖判据（官方靠 skipRender 默认 false，我们靠显式一支 + 不写闸门）",
            funcArm.Contains("node.SourceElement = next;")
            && funcArm.Contains("RerenderComponent(node, wrapper);")
            && !funcArm.Contains("MemoShouldRerender")
            && !funcArm.Contains("DepsEqual")
            && !funcArm.Contains("depsChanged"));

        var memoArm = Balance(patchComponent, "if (next is MemoElement memo)");
        Program.Check(
            "MemoElement 那一支【调用】政策文件里的判据，不在协调器里另写一份（另写一份就是无头面量不到、运行期走的那份）",
            memoArm.Contains("InlineComponentPolicy.MemoShouldRerender(")
            && memoArm.Contains("node.MemoDependencies, memo.Dependencies"));
        Program.Check(
            "跳过重渲染那一轮仍换 SourceElement（官方 :2039 + :2051-2055 的 stale-delegate guard）",
            memoArm.Contains("node.SourceElement = next;"));
        Program.Check(
            "次序：SourceElement 的刷新排在 if (depsChanged) 【之前】",
            memoArm.IndexOf("node.SourceElement = next;", StringComparison.Ordinal)
            < memoArm.IndexOf("if (depsChanged)", StringComparison.Ordinal));
        Program.Check(
            "次序：MemoDependencies 只在 depsChanged 里面写（官方 :2188-2189 存的是'上一轮真渲染用过的那份'）",
            memoArm.IndexOf("if (depsChanged)", StringComparison.Ordinal)
            < memoArm.IndexOf("node.MemoDependencies = memo.Dependencies;", StringComparison.Ordinal));

        // ── ⑤ 反向禁令：不许再读 node.Instance.Context ────────────────
        var offenders = new List<string>();
        var hookReads = 0;
        foreach (var path in Directory.GetFiles(Path.Combine(root, "Reactor.uwp"), "*.cs", SearchOption.AllDirectories))
        {
            var text = Code(path);
            if (Regex.IsMatch(text, @"\.Instance!?\s*\.\s*Context"))
            {
                offenders.Add(Path.GetRelativePath(root, path));
            }

            hookReads += Regex.Matches(text, @"node\.Context\.GetNavigationLifecycleHook\(\)").Count;
        }

        Program.Check(
            "全库没有 node.Instance.Context（内联组件 Instance 为 null，读到就是 NullReferenceException）",
            offenders.Count == 0,
            offenders.Count == 0 ? null : "出现在 " + string.Join("、", offenders));
        Program.Check(
            "两处导航钩子都改读 node.Context（类组件那两者同一个对象，内联组件只有它）",
            hookReads == 2, $"实际 {hookReads} 处");

        // ── ⑥ 库与无头面同源 ─────────────────────────────────────────
        Program.Check(
            "政策文件同时被库工程与无头工程编译（csproj 里那条 Link 在位 ⇒ 上面 A 面量的是运行期那一份）",
            File.ReadAllText(Path.Combine(root, "tests", "Reactor.Core.Tests", "Reactor.Core.Tests.csproj"))
                .Contains(@"..\..\Reactor.uwp\Internal\InlineComponentPolicy.cs"));
    }

    // ══════════════════════════════════════════════════════════════════
    //  D 面：变异自证（判据先在真源码上成立，再对合成坏形状转红）
    // ══════════════════════════════════════════════════════════════════

    private static void RunMutationProof()
    {
        var root = RepoRoot();
        if (root is null)
        {
            Program.Check("仓库根在位", false);
            return;
        }

        var original = OurCode(root, "Internal", "Reconciler.cs");
        if (original.Length == 0)
        {
            Program.Check("源文件在位（缺 Internal/Reconciler.cs）", false);
            return;
        }

        // 先自校准：判据在真源码上不成立，就等于它没在量我们，下面的变异全不算数。
        Program.Check("判据自校准：五条在真源码上都成立",
            DispatchesThree(original) && FuncArmStaysUngated(original)
            && MemoArmRefreshesSourceElement(original) && MemoBaselineWrittenOnlyAfterRender(original)
            && NavHooksReadNodeContext(original));

        // 变异一：分发只认 ComponentElement ⇒ 内联组件掉回 handler 查找（未注册 → 构建失败占位）。
        var lostDispatch = original.Replace(
            "element is ComponentElement or FuncElement or MemoElement",
            "element is ComponentElement");
        Program.Check("变异①『分发不认内联两类』被抓住",
            lostDispatch != original && !DispatchesThree(lostDispatch));

        // 变异二：给 FuncElement 补一道依赖闸门 ⇒ 形状还在，"每轮都重算"没了。
        var gatedFuncArm = original.Replace(
            "            node.SourceElement = next;\n            RerenderComponent(node, wrapper);\n            return;",
            "            node.SourceElement = next;\n            if (MemoShouldRerender(node.MemoDependencies, null)) RerenderComponent(node, wrapper);\n            return;");
        Program.Check("变异②『给 FuncElement 加闸门』被抓住",
            gatedFuncArm != original && !FuncArmStaysUngated(gatedFuncArm));

        // 变异三：memo 跳过那一轮不刷 SourceElement ⇒ 下一次自渲染拿旧委托，内容退回上一版。
        var staleDelegate = original.Replace(
            "            node.SourceElement = next;\n            if (depsChanged)",
            "            if (depsChanged)");
        Program.Check("变异③『跳过那一轮不刷 SourceElement』被抓住",
            staleDelegate != original && !MemoArmRefreshesSourceElement(staleDelegate));

        // 变异四：把依赖基线挪到闸门之前 ⇒ 没渲染也记账，那一轮的依赖永远追不回来。
        var earlyBaseline = original.Replace(
            "            if (depsChanged)\n            {\n                node.MemoDependencies = memo.Dependencies;\n                RerenderComponent(node, wrapper);",
            "            node.MemoDependencies = memo.Dependencies;\n            if (depsChanged)\n            {\n                RerenderComponent(node, wrapper);");
        Program.Check("变异④『没渲染也写依赖基线』被抓住",
            earlyBaseline != original && !MemoBaselineWrittenOnlyAfterRender(earlyBaseline));

        // 变异五：导航钩子回到 Instance.Context ⇒ 类组件照旧，内联组件一戳就崩。
        var instanceHook = original.Replace(
            "node.Context.GetNavigationLifecycleHook()",
            "node.Instance.Context.GetNavigationLifecycleHook()");
        Program.Check("变异⑤『导航钩子读 Instance.Context』被抓住",
            instanceHook != original && !NavHooksReadNodeContext(instanceHook));
    }

    private static bool DispatchesThree(string code) =>
        Balance(code, "private UIElement BuildCore(")
            .Contains("element is ComponentElement or FuncElement or MemoElement");

    private static bool FuncArmStaysUngated(string code)
    {
        var arm = Balance(code, "if (next is FuncElement)");
        return arm.Length > 0
            && arm.Contains("RerenderComponent(node, wrapper);")
            && !arm.Contains("MemoShouldRerender");
    }

    private static bool MemoArmRefreshesSourceElement(string code)
    {
        var arm = Balance(code, "if (next is MemoElement memo)");
        return arm.Length > 0 && arm.Contains("node.SourceElement = next;");
    }

    private static bool MemoBaselineWrittenOnlyAfterRender(string code)
    {
        var arm = Balance(code, "if (next is MemoElement memo)");
        var gate = arm.IndexOf("if (depsChanged)", StringComparison.Ordinal);
        var write = arm.IndexOf("node.MemoDependencies = memo.Dependencies;", StringComparison.Ordinal);
        return arm.Length > 0 && gate >= 0 && write > gate;
    }

    private static bool NavHooksReadNodeContext(string code) =>
        !Regex.IsMatch(code, @"\.Instance!?\s*\.\s*Context")
        && Regex.Matches(code, @"node\.Context\.GetNavigationLifecycleHook\(\)").Count == 2;

    // ── 小工具（与同族另几个哨兵同一写法，各自带一份）────────────────

    /// <summary>从 <paramref name="marker"/> 起按大括号配平切整段（不用固定行窗，见类注释）。</summary>
    private static string Balance(string code, string marker)
    {
        var at = code.IndexOf(marker, StringComparison.Ordinal);
        if (at < 0) return string.Empty;

        var firstBrace = code.IndexOf('{', at);
        if (firstBrace < 0) return string.Empty;

        var depth = 0;
        for (var i = firstBrace; i < code.Length; i++)
        {
            if (code[i] == '{') depth++;
            else if (code[i] == '}' && --depth == 0) return code.Substring(at, i - at + 1);
        }

        return string.Empty;
    }

    /// <summary>取某段起始后的定长片段（用于官方那个 <c>ComponentNode</c> 嵌在 Reconciler.cs 里的情况）。</summary>
    private static string Extract(string text, string marker, int length)
    {
        var at = text.IndexOf(marker, StringComparison.Ordinal);
        return at < 0 ? string.Empty : text.Substring(at, Math.Min(length, text.Length - at));
    }

    private static string OurCode(string root, params string[] parts) =>
        Code(Path.Combine(new[] { root, "Reactor.uwp" }.Concat(parts).ToArray()));

    /// <summary>读库/官方源码并剥掉注释行（注释里会出现被判据禁掉的写法，不剥就是假绿）。</summary>
    private static string Code(string path) =>
        File.Exists(path) ? StripComments(File.ReadAllText(path)) : string.Empty;

    /// <summary>未剥注释的原文，只用于"官方散文原话"那几条对照。</summary>
    private static string Raw(string path) =>
        File.Exists(path) ? File.ReadAllText(path).Replace("\r\n", "\n") : string.Empty;

    /// <summary>
    /// 读源码并剥掉注释<b>与空行</b>。注释必须剥（<b>按 TrimStart 判</b>，缩进里的 <c>//</c> 也是注释）：
    /// 被判据禁掉的写法常出现在解释性注释里，不剥就是假绿——本文件第一版就被这条绊过一次，
    /// 那句"读 node.Context 而不是 node.Instance.Context"的注释让反向禁令恒红。
    /// 空行也剥：D 面那些跨行 needle 要在"两条相邻语句"之间匹配，
    /// 留空行等于把判据绑在排版上——谁加一行空行，哨兵就红一次（红得没道理，也就没人信它）。
    /// </summary>
    private static string StripComments(string text)
    {
        var kept = text.Replace("\r\n", "\n").Split('\n')
            .Select(l => l.TrimEnd())
            .Where(l => l.Length > 0 && !l.TrimStart().StartsWith("//", StringComparison.Ordinal));

        return Regex.Replace(string.Join("\n", kept), @"/\*.*?\*/", " ", RegexOptions.Singleline);
    }

    private static string? RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Reactor.uwp")) &&
                Directory.Exists(Path.Combine(dir.FullName, "tests")))
            {
                return dir.FullName;
            }
        }

        return null;
    }

    private static string? OfficialRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "microsoft-ui-reactor");
            if (Directory.Exists(Path.Combine(candidate, "src", "Reactor")))
            {
                return candidate;
            }
        }

        return null;
    }
}
