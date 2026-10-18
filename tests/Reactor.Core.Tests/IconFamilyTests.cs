using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Reactor.Core.Tests;

/// <summary>
/// 独立图标这一族（<c>Core.IconElement</c> + <c>Icon(…)</c> 三条工厂 + resolver/handler）
/// 的形状、接线与同名消歧。
/// </summary>
/// <remarks>
/// <para>
/// <b>为什么单独一组。</b>这一族是"官方有一个类型、我们把它补出来"的那类活，
/// 探针只能告诉你"某个官方文件现在编得过了"——它说不出这几件事：
/// 工厂的<b>返回类型</b>对不对、handler 有没有真挂上、五个数据族是不是每一族都能物化、
/// 以及这次改动新引入的那面墙（<c>IconElement</c> 在我们这侧同时是记录名和平台控件名）。
/// 名字级的 <c>api_gap.sh</c> 更不管这些，它只比名字存在与否。
/// </para>
/// <para>
/// <b>预言一律现读官方克隆</b>（同 <see cref="HeaderFluentTests"/> / <see cref="TypeRampTests"/> 的约定）：
/// 记录形状取自 <c>src/Reactor/Core/Element.cs</c>，三条工厂取自 <c>src/Reactor/Elements/Dsl.cs</c>，
/// 五个 <c>*IconData</c> 族名同样取自官方 Element.cs。取不到官方文件就判红，不静默跳过；
/// 期望集合为空时"两边相等"会退化成"我们也没有"，所以每条外部预言后面都跟一条空气对照。
/// </para>
/// <para>
/// <b>这组真正要防的是 E 那一条。</b>新增公开类型 <c>Microsoft.UI.Reactor.Core.IconElement</c>
/// 之后，凡是同时 using <c>…Reactor.Core</c> 与 <c>Windows.UI.Xaml.Controls</c> 的文件，
/// 裸写 <c>IconElement</c> 就是 CS0104。这条编译器会响，<i>看起来</i>不需要哨兵——
/// 但消歧<b>方向</b>编译器不管：把该写 <c>WuControls.</c>（平台控件）的那处写成
/// <c>Core.</c>（我们的记录），或反过来，两边都能编过，而运行期要么 ClassCastException
/// 要么静默丢图标。所以 E 判的是"这些文件里不允许出现<b>未限定</b>的那个名字"，
/// 并用"限定出现次数"当正对照——判据不能是空转的。
/// </para>
/// <para>
/// 判据一律跑在<b>剥掉注释与字符串字面量</b>的代码上（<see cref="StripCode"/>）：
/// 这仓踩过"needle 在文档注释里出现过"被当成断言成立（坑 14）；这一族还多一种——
/// <c>IconElements</c> 那句 Trace 文案里就写着"图标只收 IconElement(IconData) / …"，
/// 那是给人看的字，不是类型使用。变异只在内存里做，源码一个字不动。
/// </para>
/// </remarks>
internal static class IconFamilyTests
{
    /// <summary>记录形状：位置参数叫 <c>Data</c>，基类是 <c>Element</c>。官方的多一个 <c>partial</c>。</summary>
    private static readonly Regex RecordHead = new(
        @"public (?:partial )?record IconElement\((?<payload>[\w\.]+) Data\) : (?<base>[\w\.]+)",
        RegexOptions.Compiled);

    /// <summary>工厂形状：<c>public static X.IconElement Icon(T p) =&gt; new(arg);</c></summary>
    private static readonly Regex IconFactory = new(
        @"public static (?<ret>[\w\.]*IconElement) Icon\((?<type>[\w\.]+) (?<name>\w+)\)\s*=>\s*new\((?<arg>.*)\);",
        RegexOptions.Compiled);

    /// <summary>官方 Element.cs 里的图标数据族名（五个 <c>*IconData</c>）。</summary>
    private static readonly Regex IconDataFamily = new(
        @"public record (?<name>\w+IconData)\(",
        RegexOptions.Compiled);

    /// <summary>未限定的 <c>IconElement</c>——同名两个主人时，代码里不该出现裸名。</summary>
    /// <remarks>
    /// <c>(?&lt;![.\w])</c> 把 <c>Core.IconElement</c> / <c>WuControls.IconElement</c> 排除掉，
    /// <c>\b</c> 又不会把 <c>IconElementHandler</c> 算进来（后面还接着单词字符）。
    /// </remarks>
    private static readonly Regex BareIconElement = new(
        @"(?<![.\w])IconElement\b",
        RegexOptions.Compiled);

    private static readonly Regex QualifiedIconElement = new(
        @"(?:Core|WuControls|Reactor\.Core)\.IconElement\b",
        RegexOptions.Compiled);

    /// <summary>字符串字面量（连插值一起）——文案里提这个名字不算类型使用。</summary>
    private static readonly Regex StringLiteral = new(
        @"""(?:[^""\\]|\\.)*"""
        + @"|'(?:[^'\\]|\\.)*'",
        RegexOptions.Compiled);

    public static void Run()
    {
        Program.Section("独立图标 / 记录形状 + Icon 三条工厂 + resolver 五族 + 同名消歧");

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

        var officialElement = Read(official, "src", "Reactor", "Core", "Element.cs");
        var officialDsl = Read(official, "src", "Reactor", "Elements", "Dsl.cs");
        var officialResolver = Read(official, "src", "Reactor", "Core", "V1Protocol", "IconResolver.cs");
        if (officialElement is null || officialDsl is null || officialResolver is null)
        {
            Program.Check("读到官方 Element.cs / Dsl.cs / IconResolver.cs", false,
                "外部预言的出处不在，本组不给绿");
            return;
        }

        var oursRecord = Read(root, "Reactor.uwp", "Core", "IconElement.cs");
        var oursFactories = Read(root, "Reactor.uwp", "Elements", "Factories.Template.cs");
        var icons = Read(root, "Reactor.uwp", "Internal", "Handlers.Icons.cs");
        var registry = Read(root, "Reactor.uwp", "Internal", "ElementHandler.cs");
        var reconciler = Read(root, "Reactor.uwp", "Internal", "Reconciler.cs");
        if (oursRecord is null || oursFactories is null || icons is null
            || registry is null || reconciler is null)
        {
            Program.Check("读到本库这五个出处（IconElement / 工厂 / Handlers.Icons / 注册表 / 协调器）", false,
                "文件位置变了，判据要跟着改——不许把找不到当成通过");
            return;
        }

        RecordShape(officialElement, oursRecord);
        Factories(officialDsl, oursFactories);
        ResolverFamilies(officialElement, officialResolver, icons);
        Wiring(icons, registry, reconciler);
        NameDisambiguation(root);
    }

    // ── A：记录形状 ────────────────────────────────────────────────

    private static void RecordShape(string officialElement, string oursRecord)
    {
        var off = RecordHead.Match(StripCode(officialElement));
        Program.Check("官方那条记录读得动（现读到 IconElement(… Data) : …）",
            off.Success,
            "官方 Element.cs 里没匹配到这条声明：写法变了，判据要跟着改");

        var ours = RecordHead.Match(StripCode(oursRecord));
        Program.Check("我们的记录形状与官方同形（载荷类型与基类逐字对上）",
            off.Success && ours.Success
            && off.Groups["payload"].Value == ours.Groups["payload"].Value
            && off.Groups["base"].Value == ours.Groups["base"].Value,
            $"官方 {off.Groups["payload"].Value} Data : {off.Groups["base"].Value}" +
            $"／我们 {(ours.Success ? ours.Groups["payload"].Value + " Data : " + ours.Groups["base"].Value : "没匹配到")}" +
            "（载荷换了就不是同一个元素：resolver 按它分派）");
    }

    // ── B：三条 Icon 工厂 ──────────────────────────────────────────

    private static void Factories(string officialDsl, string oursFactories)
    {
        var expected = FactoryTriples(officialDsl);
        var ours = FactoryTriples(oursFactories);

        Program.Check($"官方那三条 Icon(…) 读得动（现读到 {expected.Count} 条）",
            expected.Count > 0,
            "官方 Dsl.cs 里一条 Icon(...) 工厂都没匹配到：写法变了，判据要跟着改");

        var missing = expected.Where(t => !ours.Contains(t)).ToList();
        var extra = ours.Where(t => !expected.Contains(t)).ToList();

        Program.Check($"我们的 Icon 工厂与官方逐条同形（{ours.Count} 条 / 官方 {expected.Count} 条）",
            missing.Count == 0 && extra.Count == 0,
            "对不上：" + string.Join("；", missing.Select(m => "缺 " + m)) +
            (extra.Count > 0 ? "；多 " + string.Join("、", extra) : string.Empty) +
            "（返回类型必须也是限定的 Core.IconElement：裸名撞平台同名，写成别的类型迁移时赋值就 CS1503）");

        // 正对照：三条里必须真有一条走 Symbol 枚举、一条走字符串、一条走数据。
        // 少了任意一条，上面那个集合相等也可能因为"两边都只剩两条"而假绿。
        Program.Check("三条的参数面覆盖 IconData / Symbol / string 这三类入口",
            expected.Count(t => t.StartsWith("IconData ", StringComparison.Ordinal)) == 1 &&
            expected.Count(t => t.StartsWith("Symbol ", StringComparison.Ordinal)) == 1 &&
            expected.Count(t => t.StartsWith("string ", StringComparison.Ordinal)) == 1,
            "官方这三条入口少了一类：Dsl.cs 那段读法要重看");
    }

    /// <summary>把 <c>Icon(T p) =&gt; new(arg);</c> 收成 "T p =&gt; arg"（空白归一）。</summary>
    private static HashSet<string> FactoryTriples(string text) =>
        IconFactory.Matches(StripCode(text)).Cast<Match>()
            .Select(m => $"{m.Groups["type"].Value} => " +
                         Regex.Replace(m.Groups["arg"].Value, @"\s+", " ").Trim() +
                         " : " + m.Groups["ret"].Value)
            .ToHashSet(StringComparer.Ordinal);

    // ── C：resolver 五族 ───────────────────────────────────────────

    /// <remarks>
    /// 官方那份 <c>IconData</c> 层次是判别联合，<c>ResolveIcon</c> /
    /// <c>ResolveIconSource</c> / <c>PatchIcon</c> 三处各自逐族分派。
    /// 我们没有源生成器，三处都是手写——<b>手写的代价就是漏一族没人提醒</b>：
    /// 少一族的 <c>switch</c> 走到 <c>default</c>，图标静默变成 null，
    /// 用户看到的是"那个图标永远不出现"，编译器一个字都不会说。
    /// </remarks>
    private static void ResolverFamilies(string officialElement, string officialResolver, string icons)
    {
        var kinds = IconDataFamily.Matches(StripCode(officialElement)).Cast<Match>()
            .Select(m => m.Groups["name"].Value)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

        Program.Check($"官方那批图标数据族读得动（现读到 {kinds.Count} 族：{string.Join("、", kinds)}）",
            kinds.Count >= 5,
            "官方 Element.cs 里的 *IconData 记录少于五族：这段读法要重看，别拿我们的记忆当预言");

        var bodies = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ResolveIcon"] = MethodBody(icons, "internal static WuControls.IconElement? ResolveIcon("),
            ["ResolveIconSource"] = MethodBody(icons, "internal static MuxControls.IconSource? ResolveIconSource("),
            ["PatchIcon"] = MethodBody(icons, "internal static bool PatchIcon("),
        };

        var slices = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var (name, body) in bodies)
        {
            if (body is null)
            {
                Program.Check($"定位到 {name} 的成员体", false, "写法变了，判据要跟着改");
                continue;
            }

            var code = StripCode(body);
            slices[name] = code;

            var uncovered = kinds.Where(k => !Regex.IsMatch(code, $@"\b{k}\s+(?:\w+|x)\s*(?:=>|when)")).ToList();
            Program.Check($"{name} 逐族分派到位（{kinds.Count} 族都在）",
                uncovered.Count == 0,
                "漏族：" + string.Join("、", uncovered) +
                "（走到 default 就是静默无图标，编译器不响）");
        }

        // Symbol 那一臂的"空符号名"兜底：官方 `ResolveIcon(IconElement)` 挂
        // `?? new WinUI.SymbolIcon(Symbol.Placeholder)`（IconResolver.cs:57），而
        // `ResolveIconSource(IconData)` 那一臂<b>没有</b>（:110）。这是行为不是注释：
        // `Icon(new SymbolIconData(""))` 空串时官方画一只占位菱形，少这半截就是
        // resolver 给 null → handler 抛 → 可见的"构建失败"块。
        // 判据两侧分别对齐，所以"两处都加"和"两处都不加"都会红。
        SymbolArmTails(officialResolver, slices);

        // 变异自证：把 ResolveIcon 里 SymbolIconData 那一行抹掉，判据必须转红。
        if (slices.TryGetValue("ResolveIcon", out var resolve))
        {
            var mangled = Regex.Replace(resolve, @"^\s*SymbolIconData.*(?:\r?\n|$)", string.Empty,
                RegexOptions.Multiline);
            var survived = !Regex.IsMatch(mangled, @"\bSymbolIconData\s+\w+\s*=>");
            Program.Check("删掉一族分派行必须让本组转红（变异自证）",
                survived,
                "判据不认行内容：SymbolIconData 那一支没了也照样绿——那这组只是在看热闹");
        }
    }

    // ── C′：Symbol 臂的空串兜底（官方 :57 有、:110 没有） ────────────

    /// <remarks>
    /// 外部预言现读，不写死官方原文：<b>官方改了这条判据要跟着变红</b>，
    /// 所以先证明"官方那一侧读得动、而且两条臂不对称"，再来比我们的。
    /// </remarks>
    private static void SymbolArmTails(string officialResolver, Dictionary<string, string> slices)
    {
        var off = StripCode(officialResolver);
        var offIcon = SymbolArmTail(off, "ResolveIconString");
        var offSource = SymbolArmTail(off, "ResolveIconSource");

        Program.Check("官方两条臂的兜底不对称（IconElement 有 Placeholder、IconSource 没有）",
            offIcon is not null && offIcon.Contains("Placeholder", StringComparison.Ordinal)
            && offSource is not null && offSource.Length == 0,
            $"官方现读：IconElement 臂尾 = \"{offIcon}\"／IconSource 臂尾 = \"{offSource}\"——" +
            "读不成这样说明官方改了写法，本组判据要跟着重看，不许照旧打绿");

        var ourIcon = SymbolArmTail(slices.GetValueOrDefault("ResolveIcon", string.Empty), "ResolveIconString");
        var ourSource = SymbolArmTail(slices.GetValueOrDefault("ResolveIconSource", string.Empty),
            "ResolveIconSourceString");

        Program.Check("我们的 ResolveIcon Symbol 臂带同一条兜底（空符号名给 Placeholder 不是 null）",
            ourIcon is not null && ourIcon.Contains("Placeholder", StringComparison.Ordinal),
            "少了这半截，Icon(new SymbolIconData(\"\")) 在我们这边抛成\"构建失败\"块，" +
            "官方那边画占位符号——同一段代码两种观感，探针看不出来（它只编不跑）");

        Program.Check("我们的 ResolveIconSource Symbol 臂<b>不</b>带兜底（与官方 :110 一致）",
            ourSource is not null && ourSource.Length == 0,
            "官方这条臂是 null 到底（给 TabView 那类槽位用，null 就是没图标）。" +
            "私自加 Placeholder 会让两边同一个 IconData 落到不同结果");

        // 变异自证：把我们的兜底抹掉，上面那条必须转红。
        var mangled = Regex.Replace(slices.GetValueOrDefault("ResolveIcon", string.Empty),
            @"\?\?\s*new\s+SymbolIcon\s*\{[^}]*\}", string.Empty);
        var mangledTail = SymbolArmTail(mangled, "ResolveIconString");
        Program.Check("抹掉这条兜底必须让本组转红（变异自证）",
            mangledTail is null || !mangledTail.Contains("Placeholder", StringComparison.Ordinal),
            "判据不认这条臂：删了 Placeholder 也照样绿，那它没在看这件事");
    }

    /// <summary>
    /// 取 <c>SymbolIconData x =&gt; call(...)</c> 那一臂在右括号之后、行尾逗号之前的尾巴。
    /// 臂折成两行也认：<c>=&gt;</c> 与调用名之间用 <c>\s*</c>，换行算在 <c>\s</c> 里。
    /// </summary>
    private static string? SymbolArmTail(string code, string call)
    {
        var m = Regex.Match(code,
            $@"SymbolIconData\s+\w+\s*=>\s*{call}\([^)]*\)\s*(?<tail>[^,\r\n]*)");

        return m.Success ? m.Groups["tail"].Value.Trim() : null;
    }

    // ── D：接线（注册表 + handler + 协调器 + 图标槽两侧） ──────────

    private static void Wiring(string icons, string registry, string reconciler)
    {
        Program.Check("注册表把这条记录挂上了 handler",
            registry.Contains("Register<Microsoft.UI.Reactor.Core.IconElement, IconElementHandler>();",
                StringComparison.Ordinal),
            "注册那行没了或改成短名：短名在注册表那个文件里是 CS0104，长名才是我们要的记录");

        Program.Check("handler 的 TControl 是平台图标基类（WuControls.IconElement）",
            icons.Contains(
                "class IconElementHandler : ElementHandler<Microsoft.UI.Reactor.Core.IconElement, WuControls.IconElement>",
                StringComparison.Ordinal),
            "TControl 改成具体控件（FontIcon 之类）就接不住五种族了——这条记录是载荷多态的");

        var handler = MethodRegion(icons, "class IconElementHandler");
        Program.Check("找到 IconElementHandler 的类体", handler is not null, "定位不到，后面几条不给绿");

        if (handler is not null)
        {
            var code = StripCode(handler);
            Program.Check("Mount 走 IconResolver.ResolveIcon（数据 → 控件真的发生了）",
                code.Contains("IconResolver.ResolveIcon(", StringComparison.Ordinal));
            Program.Check("Update 走 IconResolver.PatchIcon（同族就地改）",
                code.Contains("IconResolver.PatchIcon(", StringComparison.Ordinal));
            Program.Check("换族交给 CanReuse：它只比 Data 的运行类型，不比整个元素",
                code.Contains("Data?.GetType()", StringComparison.Ordinal) &&
                !code.Contains("Equals(", StringComparison.Ordinal),
                "CanReuse 里出现 Equals：IconData 是记录、结构相等会吞掉\"同族不同内容\"，" +
                "但那不是换族——换族要重建、同族要就地改，两件事别混成一个判据");
        }

        // 图标槽那一侧：两条老路（元素 → IconSource / → IconElement）都得认识新记录。
        Program.Check("图标槽两侧都认识这条新记录（IconElements.From 与 IconSources.From）",
            Regex.Matches(icons, @"case Microsoft\.UI\.Reactor\.Core\.IconElement standalone:").Count == 2,
            "少一侧就是\"塞进菜单项有图标、塞进 InfoBadge 那类 IconSource 槽没图标\"");

        var canPatch = MethodBody(reconciler, "internal static bool CanPatch(");
        Program.Check("协调器的复用判据问了 handler（CanPatch 里有 CanReuse 这一臂）",
            canPatch is not null && canPatch.Contains("CanReuse(", StringComparison.Ordinal) &&
            canPatch.Contains("old.GetType() == next.GetType()", StringComparison.Ordinal),
            canPatch is null
                ? "定位不到 CanPatch 的成员体"
                : "CanPatch 不再问 handler：载荷换族会就地 patch 出一只旧控件");
    }

    // ── E：同名消歧（这次改动新引入的那面墙） ──────────────────────

    private static void NameDisambiguation(string root)
    {
        var dual = new List<string>();
        var offenders = new List<string>();
        var qualified = 0;

        foreach (var path in Directory
                     .GetFiles(Path.Combine(root, "Reactor.uwp"), "*.cs", SearchOption.AllDirectories)
                     .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                                 && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                     .OrderBy(p => p, StringComparer.Ordinal))
        {
            var text = File.ReadAllText(path);
            if (!Regex.IsMatch(text, @"^using Microsoft\.UI\.Reactor\.Core;", RegexOptions.Multiline)
                || !Regex.IsMatch(text, @"^using Windows\.UI\.Xaml\.Controls;", RegexOptions.Multiline))
            {
                continue;
            }

            dual.Add(Path.GetRelativePath(root, path));

            var code = StripCode(text);
            qualified += QualifiedIconElement.Matches(code).Count;

            foreach (Match m in BareIconElement.Matches(code))
            {
                offenders.Add($"{Path.GetRelativePath(root, path)}：裸写 IconElement（{Context(code, m.Index)}）");
            }
        }

        Program.Check($"同时 import 两个命名空间的文件确实扫到了（{dual.Count} 份）",
            dual.Count >= 4,
            "双 import 的文件少于四份：这个消歧判据的输入面变了（新文件的 using 写法？），得重定口径");

        Program.Check($"这些文件里没有未限定的 IconElement（限定出现 {qualified} 次，不是空转）",
            offenders.Count == 0 && qualified >= 10,
            offenders.Count == 0
                ? "限定出现次数太少：判据看着绿，其实是没东西可判（qualified = " + qualified + "）"
                : string.Join("；", offenders) +
                  "——裸名要么 CS0104，要么把平台控件与我们的记录写反，编译期都看不出来");

        // 变异自证：把一处限定名退回裸名，判据必须转红。
        var sample = dual
            .Select(f => Path.Combine(root, f))
            .FirstOrDefault(f => QualifiedIconElement.IsMatch(StripCode(File.ReadAllText(f))));

        if (sample is not null)
        {
            var mangled = QualifiedIconElement.Replace(
                StripCode(File.ReadAllText(sample)), "IconElement", count: 1);
            Program.Check("把一处限定名退回裸名必须转红（变异自证）",
                BareIconElement.IsMatch(mangled),
                "判据认不出裸名：那 E 这一组永远是绿的");
        }
    }

    private static string Context(string text, int index)
    {
        var start = Math.Max(0, index - 24);
        var len = Math.Min(text.Length - start, index - start + 24);
        return Regex.Replace(text.Substring(start, len), @"\s+", " ").Trim();
    }

    // ── 共用手法 ──────────────────────────────────────────────────

    /// <summary>
    /// 从签名起始找成员体：块体按大括号配对，<b>表达式体</b>（<c>=&gt; …;</c>，
    /// <c>CanPatch</c> 与 <c>ResolveIcon</c> 都是这种写法）取到分号为止。
    /// 找不到返回 null，由调用方判红。
    /// </summary>
    private static string? MethodBody(string text, string signature)
    {
        var at = text.IndexOf(signature, StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }

        var open = text.IndexOf('{', at);
        var semi = text.IndexOf(';', at);

        // 表达式体：分号在第一个左括号之前 ⇒ 这条声明自己就没有块体。
        if (semi >= 0 && (open < 0 || semi < open))
        {
            return text.Substring(at, semi - at + 1);
        }

        if (open < 0)
        {
            return null;
        }

        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}')
            {
                depth--;
                if (depth == 0) return text.Substring(at, i - at + 1);
            }
        }

        return null;
    }

    /// <summary>从类声明起到下一个同缩进类声明为止（handler 那一侧的切法）。</summary>
    private static string? MethodRegion(string text, string declaration)
    {
        var at = text.IndexOf(declaration, StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }

        var next = Regex.Match(text.Substring(at + declaration.Length), @"\r?\n(?:internal|public|private) (?:sealed |abstract )*class ");
        return next.Success
            ? text.Substring(at, at + declaration.Length + next.Index + 1)
            : text.Substring(at);
    }

    /// <summary>
    /// 剥成"只剩代码"：整行注释丢掉、块注释挖空、<b>字符串与字符字面量也一并抹掉</b>。
    /// 最后这一步是本组特有的：图标那儿的 Trace 文案里就写着 <c>IconElement</c>，
    /// 那是给人看的字，不能被当成类型使用（坑 14 的同一类，多一种载体）。
    /// </summary>
    private static string StripCode(string text)
    {
        var kept = text.Replace("\r\n", "\n").Split('\n')
            .Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal));

        var noBlock = Regex.Replace(string.Join("\n", kept), @"/\*.*?\*/", " ", RegexOptions.Singleline);
        return StringLiteral.Replace(noBlock, "\"\"");
    }

    private static string? Read(string root, params string[] parts)
    {
        var path = Path.Combine(new[] { root }.Concat(parts).ToArray());
        return File.Exists(path) ? File.ReadAllText(path) : null;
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
