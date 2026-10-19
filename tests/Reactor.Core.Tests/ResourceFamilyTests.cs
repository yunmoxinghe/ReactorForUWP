using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Reactor.Core.Tests;

/// <summary>
/// <c>.Resources(r => r.Set(...))</c> 一族：构建器 + 记录级槽 + <c>fe.Resources</c> 注入
/// + 结构化相等 —— <b>四件配套齐全才算修好</b>。
/// </summary>
/// <remarks>
/// <para>
/// 这一族是探针 real 桶里当时最大的一块（<c>ButtonElement.Resources</c> 7 点 +
/// <c>StackElement.Resources</c> 1 点），也是<b>最容易做成假闭环</b>的一族：
/// 只把 <c>ResourceBuilder</c> 与那条 fluent 搬过来，编译面立刻转绿（名字都有了），
/// 界面上却一个像素都不会变——因为覆盖没人往控件的资源字典里注。
/// 所以本组判的从来不是“名字在不在”，而是<b>四条链各自闭合</b>：
/// </para>
/// <list type="number">
///   <item><description>官方那一头：五条 <c>Set</c> 的签名、fluent 写到哪条槽、
///   槽声明在记录级还是修饰符级、注入点的撤键臂靠什么驱动（全部<b>现读官方原文</b>）。</description></item>
///   <item><description>我们这一头：同名同签名的构建器、<b>唯一</b>写入点、
///   记录级槽、<c>Internal/</c> 里真往 <c>fe.Resources[key]</c> 写。</description></item>
///   <item><description>接线：挂载与更新<b>两条路都调</b>，且更新那侧的前置条件
///   必须让“整条 <c>.Resources()</c> 被撤掉”那一轮也动手。</description></item>
///   <item><description>相等语义：<c>ResourceOverrides</c> 自己定义结构化相等，
///   且这个相等在库里<b>有真实消费者</b>（两处整元素 <c>Equals</c> 的复用判定）。</description></item>
/// </list>
/// <para>
/// <b>一处刻意的机制替换，钉在这里而不是让它含糊。</b>官方把 <c>ThemeRef</c> 存下来、
/// 在 reconcile 那一刻解成具体画笔快照，于是它必须再配两件事才不会停在旧主题上：
/// 带 <c>ThemeRefs</c> 的子树不许走快路（<c>ChildDiffHints.cs:119</c> /
/// <c>ChildReconciler.cs:199</c>），以及挂载期把祖先的 effective theme 一路带下来
/// （<c>Reconciler.Mount.cs:196</c>，那条 4 参重载存在的唯一理由）。本库这一族解的是
/// <c>ThemeResource</c> 的<b>活引用</c>画笔（一个 key 一个共享实例，切主题时改它的
/// <c>Color</c>），快照这件事不存在 ⇒ 那两件事与那个入参在本库<b>没有对应物</b>。
/// 这组的判据是“<b>换掉的机制必须自己把官方那条契约接住</b>”：解不到键时仍然
/// 不写键、不登记（官方 <c>resolved is not null</c> 那一臂），而
/// <c>ThemeResource.Brush</c> 对不存在的键会退化成透明画笔——照抄就是给
/// <c>ButtonBackground</c> 涂透明，比默认外观更糟。所以这里断言用的必须是
/// <c>TryBrush</c>，并明令禁止 <c>Brush(</c> 出现在注入文件里。
/// </para>
/// <para>
/// <b>官方那条 <c>RemoveManagedResourceKeys</c>（<c>Reconciler.cs:5588</c>）没有搬，
/// 这是判断不是遗漏</b>，理由记在 <c>Internal/ResourceOverridesApplier.cs</c> 文件头：
/// 它挂在官方的控件回池入口上，而本库的回池复用带着 <c>slot.Element</c> 一起停放、
/// 再取出来按“元素记录值相等”决定要不要 Patch——停放那一刻无条件清键会把
/// “滚回来还是同一项”那一档的覆盖清光且没人再注入。官方自己的撤键臂本来就不依赖它
/// （官方注释：<c>independent of `oldOverrides` nullness</c>，为 "a pooled/reused control,
/// or the Mount path" 而写）。这条判断由 <see cref="NoPoolCleanerCheck"/> 盯着：
/// 哪天有人补了一个“回池清键”的入口而没同时补重注入，它会红。
/// </para>
/// </remarks>
internal static class ResourceFamilyTests
{
    public static void Run()
    {
        Program.Section("Resources 一族 / 构建器 + 记录级槽 + fe.Resources 注入 + 结构化相等");

        var root = RepoRoot();
        if (root is null)
        {
            Program.Check("找到仓库根目录（本组哨兵的前提）", false,
                "没找到同时含 Reactor.uwp 与 tests 的目录");
            return;
        }

        var official = OfficialRoot();
        if (official is null)
        {
            Program.Check("官方克隆在位（本组的期望值出处）", false,
                "没找到兄弟目录 microsoft-ui-reactor——没有外部预言就不许给这组打绿");
            return;
        }

        // 外部预言四份：构建器、fluent、槽与相等、注入本体。
        var officialBuilder = StripCode(ReadOrEmpty(official, "src", "Reactor", "Elements", "ResourceBuilder.cs"));
        var officialExt = StripCode(ReadOrEmpty(official, "src", "Reactor", "Elements", "ElementExtensions.cs"));
        var officialElement = StripCode(ReadOrEmpty(official, "src", "Reactor", "Core", "Element.cs"));
        var officialReconciler = StripCode(ReadOrEmpty(official, "src", "Reactor", "Core", "Reconciler.cs"));
        if (officialBuilder.Length == 0 || officialExt.Length == 0 ||
            officialElement.Length == 0 || officialReconciler.Length == 0)
        {
            Program.Check("读到官方四份出处（ResourceBuilder / ElementExtensions / Element / Reconciler）",
                false, "外部预言的出处不在，本组不给绿");
            return;
        }

        var ourBuilder = StripCode(ReadOrEmpty(root, "Reactor.uwp", "Elements", "ResourceBuilder.cs"));
        var ourExt = StripCode(ReadOrEmpty(root, "Reactor.uwp", "Elements", "ElementExtensions.cs"));
        var ourElement = StripCode(ReadOrEmpty(root, "Reactor.uwp", "Core", "Element.cs"));
        var ourApplier = StripCode(ReadOrEmpty(root, "Reactor.uwp", "Internal", "ResourceOverridesApplier.cs"));
        var ourReconciler = StripCode(ReadOrEmpty(root, "Reactor.uwp", "Internal", "Reconciler.cs"));
        if (ourBuilder.Length == 0 || ourExt.Length == 0 || ourElement.Length == 0 ||
            ourApplier.Length == 0 || ourReconciler.Length == 0)
        {
            Program.Check("读到我们那五份出处", false,
                "位置变了，判据要跟着改——不许把找不到当成通过");
            return;
        }

        BuilderAgainstOfficial(officialBuilder, ourBuilder);
        FluentAgainstOfficial(officialExt, ourExt, officialElement, ourElement);
        InjectionAgainstOfficial(officialReconciler, ourApplier);
        Wiring(ourReconciler);
        EqualityContract(root, official, officialElement, ourBuilder);
        NoPoolCleanerCheck(officialReconciler, ourApplier);
        MutationSelfProof(root, ourExt, ourBuilder, ourApplier, ourReconciler);
    }

    // ── ① 构建器：五条 Set 的签名必须与官方同一份 ──────────────────

    private static void BuilderAgainstOfficial(string officialBuilder, string ourBuilder)
    {
        var expected = SetSignatures(officialBuilder);
        var actual = SetSignatures(ourBuilder);

        Program.Check($"官方 ResourceBuilder 有五条 Set（现读到 {expected.Count} 条）",
            expected.Count == 5,
            "官方那头的条数变了：本组的期望值出处就是这个数，跟着改法要重读官方原文");

        Program.Check($"我们的五条 Set 与官方逐条同签名（官方 {string.Join("/", expected)}）",
            expected.Count == actual.Count && expected.SequenceEqual(actual),
            $"实际读到 {string.Join("/", actual)}——少一条就是官方语料里那种写法编不过，" +
            "多一条或类型不同则是我们自己在发明重载");

        Program.Check("ResourceOverrides 是公开记录，两个字典属性同名（Literals / ThemeRefs）",
            Regex.IsMatch(ourBuilder,
                @"public sealed record ResourceOverrides\(\s*IReadOnlyDictionary<string, object> Literals,\s*" +
                @"IReadOnlyDictionary<string, ThemeRef> ThemeRefs\)"),
            "属性名或记录形状变了：官方调用点靠的就是这两个名字与这个位置参数顺序");

        Program.Check("AllKeys 与官方同语义（两个键集 Concat 后 Distinct）",
            ourBuilder.Contains(".Concat(ThemeRefs.Keys).Distinct()", StringComparison.Ordinal),
            "少了 Distinct：同名键同时出现在两批里会数重，撤键那一段就会漏撤");

        Program.Check("Build() 交出去的是复制出来的两份字典（官方的冻结语义）",
            ourBuilder.Contains("new Dictionary<string, object>(_literals)", StringComparison.Ordinal) &&
            ourBuilder.Contains("new Dictionary<string, ThemeRef>(_themeRefs)", StringComparison.Ordinal),
            "直接把内部字典交出去 = 记录建完还能被改，不可变语义没了（官方原文同两句）");

        Program.Check("Build() 是 internal（官方同）",
            Regex.IsMatch(ourBuilder, @"internal ResourceOverrides Build\(\)"),
            "公开了它就等于我们自己扩了一面 API，官方那半截不给消费方直接造");

        Program.Check("同一个命名空间：Microsoft.UI.Reactor.Elements（官方同）",
            ourBuilder.Contains("namespace Microsoft.UI.Reactor.Elements;", StringComparison.Ordinal),
            "命名空间不对，官方语料里那句 using 与全限定名都编不过");
    }

    // ── ② fluent 与槽：写到记录级那一条，不新开槽 ─────────────────

    private static void FluentAgainstOfficial(
        string officialExt, string ourExt, string officialElement, string ourElement)
    {
        Program.Check("官方 Resources<T> 的函数体写的是 el with { ResourceOverrides = builder.Build() }",
            officialExt.Contains("el with { ResourceOverrides = builder.Build() }", StringComparison.Ordinal),
            "官方那头的落点变了，本组记录级槽的判据要重读");

        Program.Check("官方把槽放在记录级（Element 上，不在 ElementModifiers 里）",
            Regex.IsMatch(officialElement,
                @"public Microsoft\.UI\.Reactor\.Elements\.ResourceOverrides\? ResourceOverrides"),
            "官方把它挪进修饰符了？那两边的叠放语义判断要重来一遍");

        Program.Check("我们的 Resources<T> 存在且收的是 Action<ResourceBuilder>",
            Regex.IsMatch(ourExt,
                @"public static T Resources<T>\(\s*this T el,\s*Action<[\w\.]*ResourceBuilder> configure\s*\)\s*" +
                @"where T : Element"),
            "签名不对：官方语料那种 r => r.Set(...) 写法会 CS1503/CS8805");

        Program.Check("我们的 fluent 写到记录级槽，而不是新开一条修饰符槽",
            Regex.IsMatch(ourExt, @"el with \{\s*ResourceOverrides = builder\.Build\(\)\s*\}"),
            "写进 ElementModifiers = 跟 Merge 的后写覆盖串一条不属于它的规则（官方同形为记录级）");

        var writers = CountRecordSlotWriters(ourExt);
        Program.Check($"ResourceOverrides 在 Elements/ 里只有一个写入点（现读到 {writers} 处）",
            writers == 1,
            writers == 0
                ? "写入点没了：那条 fluent 是空转，名字有了界面不动（坑 13）"
                : "多于一个写入点：同一个槽两条路各写一份");

        Program.Check("槽在我们的 Core/Element.cs 上声明为记录级 init 属性",
            Regex.IsMatch(ourElement,
                @"public [\w\.]*ResourceOverrides\? ResourceOverrides \{ get; init; \}"),
            "槽的声明处变了，上面的单写入点判据要跟着改");
    }

    // ── ③ 注入点：写 fe.Resources、按 managed 撤键、解不到就跳过 ──

    private static void InjectionAgainstOfficial(string officialReconciler, string ourApplier)
    {
        var officialBody = OfficialApplyBody(officialReconciler);
        Program.Check("读到官方 ApplyResourceOverrides 的方法体",
            officialBody is not null, "官方那个方法找不到了——下面几条判据的出处都在这");

        if (officialBody is not null)
        {
            Program.Check("官方确实往 fe.Resources[key] 写值（不是只存进记录）",
                officialBody.Contains("fe.Resources[key] = value", StringComparison.Ordinal),
                "官方那一头换了机制，我们这边的等价物定义要重读");

            Program.Check("官方的撤键臂不看 oldOverrides 是不是 null（除签名外零使用）",
                UsesOfOldOverrides(officialBody) == 0,
                $"实际使用 {UsesOfOldOverrides(officialBody)} 次：官方 issue #675 那条判据变了，" +
                "我们这边照抄的 managed vs newKeys 也要重读");

            Program.Check("官方对解不到的 ThemeRef 既不写键也不登记（resolved is not null 那一臂）",
                Regex.IsMatch(officialBody, @"if \(resolved is not null\)"),
                "官方那条兜没了：它开始给解不到的键写值，我们这边的 TryBrush 判断就站不住了");
        }

        var body = MethodBody(ourApplier, "internal static void ApplyResourceOverrides");
        Program.Check("读到我们的 ApplyResourceOverrides 方法体",
            body is not null, "方法名或签名变了；声明了没人接线正是这一族最该被抓住的形态");

        if (body is null) return;

        Program.Check("我们往控件自己的资源字典写（framework.Resources[key]）",
            Regex.IsMatch(body, @"framework\.Resources\[key\] = "),
            "名字有了、字典没写 = 假闭环（编译面转绿、界面不动）");

        Program.Check("两批都登记 managed 键（Literals 与 ThemeRefs 各一处）",
            Regex.Matches(body, @"managed\.Add\(key\)").Count == 2,
            $"实际读到 {Regex.Matches(body, @"managed\.Add\(key\)").Count} 处：漏一批" +
            "就意味着那一族的键永远不会被撤");

        Program.Check("撤键按 managed vs 这一轮的键集算，且不看 oldOverrides（同官方）",
            body.Contains("framework.Resources?.Remove(key)", StringComparison.Ordinal) &&
            UsesOfOldOverrides(body) == 0,
            "把撤键挂回 oldOverrides 上：复用过的控件与挂载路径带进来的旧键就永久留在字典里");

        Program.Check("整条撤掉覆盖时仍然动手（newOverrides 为 null 先撤键再收工）",
            Regex.IsMatch(body, @"if \(newOverrides is null\)\s*\{\s*return;"),
            "早退被挪到撤键之前 = .Resources(...) 撤掉了，旧画笔还留在控件上");

        Program.Check("ThemeRef 那一批用 TryBrush（解不到就 continue），不是会涂透明的 Brush",
            Regex.IsMatch(body,
                @"if \(!ThemeResource\.TryBrush\(themeRef\.ResourceKey, out var brush\)\)\s*\{\s*continue;")
            && !body.Contains("ThemeResource.Brush(", StringComparison.Ordinal),
            "用 Brush(key) 的话，资源键还没合并进来那一轮会把目标键涂成透明——比默认外观更糟");

        Program.Check("键集合只在这一项要写东西时才建（不给每个控件挂一份空 HashSet）",
            body.Contains("ManagedKeys.TryGetValue(framework, out var managed)", StringComparison.Ordinal) &&
            body.Contains("ManagedKeys.Set(framework, managed)", StringComparison.Ordinal),
            "无条件 Set：每条控件一次分配，而绝大多数根本不声明覆盖（官方同判据，:5641）");
    }

    // ── ④ 接线：挂载与更新两条路都调 ─────────────────────────────

    private static void Wiring(string ourReconciler)
    {
        var mount = MethodBody(ourReconciler, "private UIElement BuildCore");
        var update = MethodBody(ourReconciler, "private void PatchCore");

        Program.Check("挂载路径调注入（官方 Reconciler.Mount.cs:196 的对应物）",
            mount is not null && mount.Contains("ApplyResourceOverrides(", StringComparison.Ordinal),
            "少了这一处：第一次渲染没有覆盖，只有被 patch 过的那一项才有效果");

        Program.Check("更新路径调注入（官方 Reconciler.Update.cs:311 的对应物）",
            update is not null && update.Contains("ApplyResourceOverrides(", StringComparison.Ordinal),
            "少了这一处：改颜色、加一条、整条撤掉都不生效");

        Program.Check("挂载那侧的前置条件是“这一项声明了覆盖”",
            mount is not null &&
            Regex.IsMatch(mount, @"element\.ResourceOverrides is not null && native is FrameworkElement"),
            "判据变了就去核对：无条件调用会给每个控件建集合，反过来漏判会让覆盖不生效");

        Program.Check("更新那侧“新旧任一侧有”都要动手（只有旧的有正是该拆键那一轮）",
            update is not null &&
            Regex.IsMatch(update, @"next\.ResourceOverrides is not null \|\| old\.ResourceOverrides is not null"),
            "只判 next：整条 .Resources(...) 撤掉时旧键留在字典里（官方同判据）");
    }

    // ── ⑤ 相等语义：结构化、且真有消费者 ─────────────────────────

    private static void EqualityContract(
        string root, string official, string officialElement, string ourBuilder)
    {
        Program.Check("官方的结构化相等在（ResourceOverridesEqual + ResourceLiteralEqual）",
            Regex.IsMatch(officialElement, @"internal static bool ResourceOverridesEqual\(") &&
            officialElement.Contains(
                "private static bool ResourceLiteralEqual(object? a, object? b)", StringComparison.Ordinal),
            "官方那两条函数改名或挪走了：下面几条对照官方语义的判据要重读");

        Program.Check("我们把同一份相等实现成 ResourceOverrides 自己的 Equals（调官方那个名字的函数）",
            Regex.IsMatch(ourBuilder,
                @"public bool Equals\(ResourceOverrides\? other\) => ResourceOverridesEqual\(this, other\);") &&
            Regex.IsMatch(ourBuilder,
                @"internal static bool ResourceOverridesEqual\(ResourceOverrides\? a, ResourceOverrides\? b\)"),
            "两条路之一没了：要么相等退回按引用比字典，要么官方的函数名在我们这里查无此人");

        Program.Check("Literals 按值比：先比条数、再逐键、画笔走本库唯一那份 BrushesEqual",
            ourBuilder.Contains("if (la.Count != lb.Count) return false;", StringComparison.Ordinal) &&
            ourBuilder.Contains("ResourceLiteralEqual(valA, valB)", StringComparison.Ordinal) &&
            ourBuilder.Contains("RichTextCompare.BrushesEqual(ba, bb)", StringComparison.Ordinal),
            "画笔若按引用比，每轮新建的实例会把内容没变判成变了；若在别处再写一份 BrushesEqual，" +
            "两处会各自漂移（本库已有唯一一份，官方 Element.cs:1174 那条的移植）");

        Program.Check("ThemeRefs 按 ResourceKey 比（同官方，也同 ThemeBindingsEqual 的口径）",
            ourBuilder.Contains("if (valA.ResourceKey != valB.ResourceKey) return false;", StringComparison.Ordinal),
            "ThemeRef 是 record struct，比整值也行，但官方按 ResourceKey——口径要跟官方，不各自发明");

        Program.Check("GetHashCode 与 Equals 同口径：顺序无关，且画笔按内容散列",
            Regex.IsMatch(ourBuilder, @"public override int GetHashCode\(\)") &&
            ourBuilder.Contains("hash ^=", StringComparison.Ordinal) &&
            ourBuilder.Contains("solid.Color.GetHashCode()", StringComparison.Ordinal) &&
            ourBuilder.Contains("RuntimeHelpers.GetHashCode(value)", StringComparison.Ordinal),
            "哈希若沿用 record 生成的那份（按字典引用），与手写的 Equals 就不是同一口径——" +
            "内容相同的两份覆盖会散列到不同桶；非纯色画笔按内容比是 false，按引用散列才自洽");

        // 这层结构化相等不是摆设：库里有两处真的拿整条元素记录比值来决定要不要干活。
        var virtualSite = StripCode(ReadOrEmpty(root, "Reactor.uwp", "Internal", "Handlers.Virtual.cs"));
        var templateSite = StripCode(ReadOrEmpty(root, "Reactor.uwp", "Internal", "Handlers.Template.cs"));
        Program.Check("相等语义有真实消费者：虚拟化复用与图标槽两处整元素 Equals 判定仍在",
            virtualSite.Contains("!Equals(slot.Element, next)", StringComparison.Ordinal) &&
            templateSite.Contains("Equals(slot.Element, newIcon)", StringComparison.Ordinal),
            "这两处没了 = 这层相等没人在用（那要重新判断它是否还该存在），" +
            "而不是把这层相等删掉：它同时是官方 issue #675 在我们架构里的落点");

        Program.Check("官方的相等函数由官方的 ShallowEquals 调用（我们这边没有那条快路）",
            Regex.IsMatch(officialElement, @"if \(!ResourceOverridesEqual\(a\.ResourceOverrides, b\.ResourceOverrides\)\) return false;"),
            "官方那一条臂变了 ⇒ 我们这边“相等语义落在 record 的 Equals 上”这个替代方案的" +
            "对照物就没了，需要重读官方 Element.cs:522 与 1479 两段");
    }

    // ── ⑥ 那条没搬的清键入口：盯住“补了清键却没补重注入” ─────────

    private static void NoPoolCleanerCheck(string officialReconciler, string ourApplier)
    {
        Program.Check("官方那条回池清键入口仍在（RemoveManagedResourceKeys，由 CleanElement 调）",
            officialReconciler.Contains("internal static void RemoveManagedResourceKeys(", StringComparison.Ordinal),
            "官方那一头撤了这条，我们这边不搬它的理由就要重写");

        Program.Check("我们没有清键入口，撤键只有注入函数里那一处（判断已记档，别偷偷加第三条）",
            !ourApplier.Contains("RemoveManagedResourceKeys", StringComparison.Ordinal) &&
            Regex.Matches(ourApplier, @"framework\.Resources\?\.Remove\(key\)").Count == 1,
            "若有人补了无条件清键的入口，必须同时补一条重注入——否则“滚回来还是同一项”" +
            "那一档（Patch 被值相等跳过）会把覆盖清光。理由见 applier 文件头");
    }

    // ── ⑦ 变异自证（只在内存里改，源码一个字不动） ────────────────

    private static void MutationSelfProof(
        string root, string ourExt, string ourBuilder, string ourApplier, string ourReconciler)
    {
        var missed = new List<string>();
        var mutations = 0;

        const string FluentNeedle = "el with { ResourceOverrides = builder.Build() }";
        const string ApplySig = "internal static void ApplyResourceOverrides";

        // 变异 1：fluent 改往别的槽写（名字还在，注入路径没了）。
        mutations++;
        var renamedFluent = ourExt.Replace(FluentNeedle, "el with { ZzBag = builder.Build() }");
        if (renamedFluent == ourExt ||
            Regex.IsMatch(renamedFluent, @"el with \{\s*ResourceOverrides = builder\.Build\(\)\s*\}") ||
            CountRecordSlotWriters(renamedFluent) != 0)
        {
            missed.Add("fluent 的写入目标改名后，判据仍判绿（或变异没落到源码上）");
        }

        // 变异 2：把撤键臂挂回 oldOverrides（官方 issue #675 之前的形态）。
        mutations++;
        var gatedStrip = ourApplier.Replace(
            "if (managed.Count > 0)", "if (oldOverrides is not null && managed.Count > 0)");
        var gatedBody = MethodBody(gatedStrip, ApplySig);
        var cleanBody = MethodBody(ourApplier, ApplySig);
        if (cleanBody is null || UsesOfOldOverrides(cleanBody) != 0)
        {
            missed.Add("变异 2 的前提不成立：原文里 oldOverrides 已被读过");
        }
        else if (gatedBody is null || UsesOfOldOverrides(gatedBody) == 0)
        {
            missed.Add("撤键臂挂上 oldOverrides 后，oldOverrides 使用数判据没抓到");
        }

        // 变异 3：删掉挂载那一处的调用（只留更新侧）。
        mutations++;
        var originalMount = MethodBody(ourReconciler, "private UIElement BuildCore");
        var mountOnlyRemoved = RemoveCallFrom(ourReconciler, "private UIElement BuildCore");
        var mutatedMount = MethodBody(mountOnlyRemoved, "private UIElement BuildCore");
        if (originalMount is null || !originalMount.Contains("ApplyResourceOverrides(", StringComparison.Ordinal))
        {
            missed.Add("变异 3 的前提不成立：原文里挂载侧本来就没有这一调用");
        }
        else if (mutatedMount is null ||
                 mutatedMount.Contains("ApplyResourceOverrides(", StringComparison.Ordinal))
        {
            missed.Add("删掉挂载侧调用后，接线判据仍判绿");
        }

        // 变异 4：删掉手写的 Equals（退回 record 默认那份，按引用比字典）。
        mutations++;
        var withoutEquals = ourBuilder.Replace(
            "public bool Equals(ResourceOverrides? other) => ResourceOverridesEqual(this, other);", "");
        if (withoutEquals == ourBuilder ||
            withoutEquals.Contains("public bool Equals(ResourceOverrides? other)", StringComparison.Ordinal))
        {
            missed.Add("Equals 覆写删掉后，相等语义判据仍判绿（或变异没落到源码上）");
        }

        // 变异 5：ThemeRef 那一批的 TryBrush 被换掉（换成会涂透明的 Brush 那一类）。
        mutations++;
        var brushSwap = ourApplier.Replace(
            "if (!ThemeResource.TryBrush(themeRef.ResourceKey, out var brush))",
            "if (!ThemeResource.Brush(themeRef.ResourceKey) is not null)");
        var brushBody = MethodBody(brushSwap, ApplySig);
        if (brushSwap == ourApplier || brushBody is null ||
            Regex.IsMatch(brushBody, @"if \(!ThemeResource\.TryBrush\(") ||
            !brushBody.Contains("ThemeResource.Brush(", StringComparison.Ordinal))
        {
            missed.Add("TryBrush 被换成 Brush 后，那条判据仍判绿（或变异没落到源码上）");
        }

        Program.Check($"五条变异每处都要判红（{mutations} 处）",
            mutations == 5 && missed.Count == 0,
            missed.Count == 0 ? $"变异只有 {mutations} 处，判据没跑起来" : string.Join("；", missed));

        // 空气对照：只在注释里写那几句，判据一条都不许认。
        var commentsOnly = StripCode(
            "// 官方在这里往 fe.Resources[key] = value 写值，并 managed.Add(key);\n" +
            "// ApplyResourceOverrides(mountedFe, null, element.ResourceOverrides);\n" +
            "/* if (!ThemeResource.TryBrush(themeRef.ResourceKey, out var brush)) { continue; } */\n" +
            "// el with { ResourceOverrides = builder.Build() };\n");
        Program.Check("注释里的接线与注入不算数（空气对照）",
            !commentsOnly.Contains("framework.Resources[key] = ", StringComparison.Ordinal) &&
            !commentsOnly.Contains("ApplyResourceOverrides(", StringComparison.Ordinal) &&
            Regex.Matches(commentsOnly, @"managed\.Add\(key\)").Count == 0 &&
            !Regex.IsMatch(commentsOnly, @"el with \{\s*ResourceOverrides = builder\.Build\(\)\s*\}"),
            "注释没被剥掉：这组断言可以靠文档注释打绿");
    }

    // ── 判据用的取样工具 ──────────────────────────────────────────

    /// <summary>
    /// 从一个构建器源码里取 <c>Set(string key, X value)</c> 的第二个参数<b>类型</b>。
    /// 取类型而不是条数：条数一样、类型不同（比如把 double 收成 float）也要被抓出来。
    /// </summary>
    private static List<string> SetSignatures(string builderCode)
    {
        var types = new List<string>();
        foreach (Match m in Regex.Matches(
                     builderCode,
                     @"public ResourceBuilder Set\(string key,\s*([\w\.]+)\s+\w+\)"))
        {
            types.Add(m.Groups[1].Value);
        }

        types.Sort(StringComparer.Ordinal);
        return types;
    }

    /// <summary>记录级槽的写入点：<c>el with { ResourceOverrides = … }</c>（注释已剥）。</summary>
    private static int CountRecordSlotWriters(string code) =>
        Regex.Matches(code, @"with \{\s*ResourceOverrides\s*=(?!=)").Count;

    /// <summary><c>oldOverrides</c> 在方法体里被读了几次（签名不算，参数名只在签名里）。</summary>
    private static int UsesOfOldOverrides(string methodBody) =>
        Regex.Matches(methodBody, @"\boldOverrides\b").Count;

    /// <summary>
    /// 取一个方法的整块方法体（大括号配平）。
    /// <b>不能用 <c>[^}]*</c> 那种窗口正则</b>：方法体里只要有一层内嵌块就会整条截断，
    /// 于是“体里有没有某一句”的判据在真实源码上永远数不到——这一坑在本仓库踩过
    /// （两把尺子读不懂多行声明，见 commit <c>a6c3426</c> 那笔修复的记录）。
    /// </summary>
    private static string? MethodBody(string code, string signatureNeedle)
    {
        var at = code.IndexOf(signatureNeedle, StringComparison.Ordinal);
        if (at < 0) return null;

        // 表达式体的成员（=> …;）没有方法体，别把下一个方法的块当成它的。
        var firstBrace = code.IndexOf('{', at);
        var firstSemicolon = code.IndexOf(';', at);
        if (firstBrace < 0 || (firstSemicolon >= 0 && firstSemicolon < firstBrace)) return null;

        var depth = 0;
        for (var i = firstBrace; i < code.Length; i++)
        {
            if (code[i] == '{') depth++;
            else if (code[i] == '}' && --depth == 0) return code.Substring(firstBrace, i - firstBrace + 1);
        }

        return null;
    }

    /// <summary>官方有 3 参与 4 参两份重载，取真正干活的那一份（有方法体的那一份）。</summary>
    private static string? OfficialApplyBody(string officialReconciler)
    {
        const string head = "public static void ApplyResourceOverrides(";
        string? best = null;
        for (var at = officialReconciler.IndexOf(head, StringComparison.Ordinal);
             at >= 0;
             at = officialReconciler.IndexOf(head, at + 1, StringComparison.Ordinal))
        {
            var body = MethodBody(officialReconciler.Substring(at), head);
            if (body is null) continue;
            if (best is null || body.Length > best.Length) best = body;
        }

        return best;
    }

    /// <summary>把某个方法体里那一整块注入调用删掉（变异用，只在内存里改）。</summary>
    private static string RemoveCallFrom(string code, string signatureNeedle)
    {
        var at = code.IndexOf(signatureNeedle, StringComparison.Ordinal);
        if (at < 0) return code;

        var open = code.IndexOf('{', at);
        if (open < 0) return code;

        var call = code.IndexOf("ResourceOverridesApplier.ApplyResourceOverrides", open, StringComparison.Ordinal);
        if (call < 0) return code;

        var guard = code.LastIndexOf("if (", call, StringComparison.Ordinal);
        if (guard < open) return code;

        var blockOpen = code.IndexOf('{', guard);
        if (blockOpen < 0) return code;

        var depth = 0;
        var end = blockOpen;
        for (var i = blockOpen; i < code.Length; i++)
        {
            if (code[i] == '{') depth++;
            else if (code[i] == '}' && --depth == 0) { end = i; break; }
        }

        return code.Substring(0, guard) + code.Substring(end + 1);
    }

    private static string ReadOrEmpty(string root, params string[] parts)
    {
        var path = Path.Combine(root, Path.Combine(parts));
        return File.Exists(path) ? File.ReadAllText(path) : "";
    }

    /// <summary>剥成“只剩代码”：<c>//</c> 整行丢掉（含 <c>///</c> 文档注释），<c>/* */</c> 段就地挖空。</summary>
    private static string StripCode(string text)
    {
        var kept = text.Replace("\r\n", "\n").Split('\n')
            .Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal));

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
