using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Reactor.Core.Tests;

/// <summary>
/// <c>Header(string)</c> 标签 fluent 的三头对齐：<b>官方的接收者集合</b>、
/// <b>我们这一侧重载的形状</b>、<b>属性被 handler 真写进控件</b>。
/// </summary>
/// <remarks>
/// <para>
/// 为什么单独一组，而不是靠迁移探针：探针量的是"整个官方文件搬过来编不编得过"，
/// 一个控件的形状差会被同文件里其它缺口盖掉；名字层的 <c>api_gap.sh</c> 又明写
/// "不比重载 arity"（它自己的 §7 边界 3）。CS1501 这一族只有钉到
/// "六条重载 ↔ 六个记录属性 ↔ 六个 handler 写入点"这一层才算真补完——
/// 坑 13 说过：<b>只贴声明、没有消费方 = 没修</b>。
/// </para>
/// <para>
/// <b>预言来自官方原文，不是我们抄的字面量</b>（同 <see cref="TypeRampTests"/> 的约定）：
/// 现读官方 <c>src/Reactor/Elements/ElementExtensions.cs</c> 里所有
/// <c>Header(this XElement el, string header) =&gt; el with { Header = header };</c>，
/// 把接收者集合当期望值。官方克隆取不到就判红——没有外部预言就不许给这组打绿。
/// 于是"官方又给哪个控件加了 Header fluent"这件事，是它自己来敲我们的门。
/// </para>
/// <para>
/// <b>还要守住一条命名分歧</b>：本库另有一条<b>零参</b> <c>Header&lt;T&gt;()</c>
/// （<c>NamedStyles.cs</c>，挂 <c>HeaderTextBlockStyle</c>；官方没有这条具名样式 fluent，
/// 它的 <c>ElementExtensions.NamedStyles.cs</c> 只有 AccentButton / SubtleButton /
/// TextLink / InputScope / InfoBar 那几族），两者靠元数共存。所以这组同时判两头：
/// 六条带参重载必须在，零参那条也必须<b>还在</b>——把 CS1501"修好"的另一条捷径是
/// 删掉我们自己的零参样式 fluent，那会把既有 <c>.Header()</c> 的语义换成"设标签"，
/// 属于拿缺口换事故。而带参那六条的函数体必须是 <c>el with { Header = header }</c>，
/// <b>不许</b>出现 <c>ApplyStyle</c>：写成样式就是同名两种行为。
/// </para>
/// <para>
/// <b>判据一律在剥掉注释的代码上跑</b>（<see cref="StripCode"/>）：这个仓库踩过
/// "needle 在文档注释里出现过"被当成断言成立（坑 14）。所以末尾有两条对照：
/// 把 <c>Header</c> 整体改名必须判红（判据认的是这个属性名，不是"随便一个属性"），
/// 只把赋值写进注释也必须判红（判据不认注释）。
/// </para>
/// </remarks>
internal static class HeaderFluentTests
{
    /// <summary>官方与我们这一侧同一条形状：<c>Header(this X el, string header) =&gt; el with { Header = header };</c></summary>
    private static readonly Regex Fluent = new(
        @"public static (?<ret>[\w\.]+) Header\(this (?<recv>[\w\.]+) el, string header\)\s*=>\s*el with \{ Header = header \};",
        RegexOptions.Compiled);

    /// <summary>文件里"带参 Header fluent"的声明行数（不管函数体写的是什么）。</summary>
    private static readonly Regex FluentHead = new(
        @"public static [\w\.]+ Header\(this ",
        RegexOptions.Compiled);

    /// <summary>handler 读到了记录上的那个属性（Mount 或 Update 任一侧的元素变量）。</summary>
    private static readonly Regex ReadsElement = new(
        @"\b(?:element|newElement|oldElement)\.Header\b",
        RegexOptions.Compiled);

    /// <summary>handler 把它写进了真控件：直接赋值，或对象初始化器里的 <c>Header = element.Header</c>。</summary>
    /// <remarks>尾部 <c>(?!=)</c>：比较（<c>==</c>）不是写，别把"读来比一下"当成接线。</remarks>
    private static readonly Regex WritesControl = new(
        @"\b\w+\.Header\s*=(?!=)|(?<![.\w])Header\s*=(?!=)\s*element\.Header",
        RegexOptions.Compiled);

    /// <summary>零参具名样式 fluent（本库自有 API，必须与六条带参重载共存）。</summary>
    private const string ZeroArgStyleFluent =
        "public static T Header<T>(this T el) where T : Element => el.ApplyStyle(\"HeaderTextBlockStyle\");";

    private static readonly Regex RecordHead = new(
        @"public (?:sealed )?record (?<name>\w+Element)\b",
        RegexOptions.Compiled);

    public static void Run()
    {
        Program.Section("Header(string) 六条重载 / 官方集合 + 形状 + handler 真写入");

        var root = RepoRoot();
        if (root is null)
        {
            Program.Check("找到仓库根目录（本组哨兵的前提）", false,
                "没找到同时含 Reactor.uwp 与 tests 的目录");
            return;
        }

        // ── ① 外部预言：官方现读 ──────────────────────────────────────
        var official = OfficialRoot();
        if (official is null)
        {
            Program.Check("官方克隆在位（本组的期望值出处）", false,
                "没找到兄弟目录 microsoft-ui-reactor——没有外部预言就不许给这组打绿");
            return;
        }

        var officialPath = Path.Combine(official, "src", "Reactor", "Elements", "ElementExtensions.cs");
        if (!File.Exists(officialPath))
        {
            Program.Check($"读到官方 {officialPath}", false, "文件不在");
            return;
        }

        var expected = Receivers(File.ReadAllText(officialPath));

        // 空气对照：期望集合为空时，"两边相等"会退化成"我们也没有" = 假绿。
        Program.Check($"官方那族读得动（现读到 {expected.Count} 个接收者）",
            expected.Count > 0,
            "官方 ElementExtensions.cs 里一条 Header(this …) 都没匹配到——官方改了写法，判据要跟着改");

        // ── ② 我们这一侧：接收者集合与形状 ────────────────────────────
        var oursPath = Path.Combine(root, "Reactor.uwp", "Elements", "ElementExtensions.Header.cs");
        if (!File.Exists(oursPath))
        {
            Program.Check($"读到 {oursPath}", false, "文件不在");
            return;
        }

        var oursText = File.ReadAllText(oursPath);
        var ours = Receivers(oursText);
        var heads = FluentHead.Matches(oursText).Count;

        Program.Check($"六个接收者与官方逐一对上（我方 {ours.Count} 条）",
            ours.SetEquals(expected),
            Diff(expected, ours));

        // 声明行也要一样多：只看匹配到的形状，会漏掉"另加一条别的写法的 Header(this …)"。
        Program.Check($"带参 Header 的声明行数与官方条数相等（{heads} 行 / {expected.Count} 条）",
            heads == expected.Count,
            heads > expected.Count
                ? "多出来的重载没有官方出处（或形状不是 el with { Header = header }）"
                : "声明行比形状少：有一条的函数体不是 el with { Header = header }");

        Program.Check("带参重载的函数体只写属性，不碰样式（不许出现 ApplyStyle）",
            !oursText.Contains("ApplyStyle", StringComparison.Ordinal),
            "Body 里出现 ApplyStyle：与零参那条样式 fluent 混成同名两种行为");

        // ── ③ 记录那头：每个接收者都真声明了 string? Header ───────────
        var elementsDir = Path.Combine(root, "Reactor.uwp", "Elements");
        foreach (var element in expected.OrderBy(x => x, StringComparer.Ordinal))
        {
            var body = RecordBody(elementsDir, element);
            Program.Check($"{element} 声明了 string? Header {{ get; init; }}",
                body is not null
                && Regex.IsMatch(body!, @"public string\? Header \{ get; init; \}"),
                body is null ? "这个记录在 Elements/ 里找不到" : "记录里没有那条属性");
        }

        // ── ④ handler 那头：读了记录、也写给了控件 ────────────────────
        var internalDir = Path.Combine(root, "Reactor.uwp", "Internal");
        var slices = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var element in expected.OrderBy(x => x, StringComparer.Ordinal))
        {
            var handler = element.Substring(0, element.Length - "Element".Length) + "Handler";
            var body = HandlerBody(internalDir, handler);
            if (body is null)
            {
                Program.Check($"找到 {handler}", false, $"{handler} 不在 Internal/Handlers.*.cs 里");
                continue;
            }

            var code = StripCode(body);
            slices[handler] = code;

            Program.Check($"{handler} 读到 {element}.Header",
                ReadsElement.IsMatch(code));

            Program.Check($"{handler} 把 Header 写进真控件",
                WritesControl.IsMatch(code),
                "只读不写 = 假旋钮（fluent 起了标签，界面上不会出现）");
        }

        // ── ⑤ 零参那条样式 fluent 还在（两条路各是各的语义） ──────────
        var named = File.ReadAllText(
            Path.Combine(root, "Reactor.uwp", "Elements", "NamedStyles.cs"));
        Program.Check("零参 Header<T>() 具名样式 fluent 仍在（按元数与六条带参重载共存）",
            named.Contains(ZeroArgStyleFluent, StringComparison.Ordinal),
            "被删了或被改成带参写法：既有 .Header() 的语义会跟着变");

        MutationSelfProof(slices);
    }

    /// <summary>
    /// 变异自证（只在<b>内存里</b>改，源码一个字不动，同 <see cref="CallShapeTests"/> 的规矩）。
    /// </summary>
    /// <remarks>
    /// 两条对照各治一种假绿：①<b>整体改名</b>必须判红——判据认的是 <c>Header</c>
    /// 这个属性名，不是"handler 里随便有个属性"；②<b>只写进注释</b>必须判红——
    /// 判据不认注释，否则文档里写一句 <c>// control.Header = value</c> 就能打绿。
    /// </remarks>
    private static void MutationSelfProof(Dictionary<string, string> slices)
    {
        var mutations = 0;
        var missed = new List<string>();

        foreach (var (handler, code) in slices)
        {
            if (!ReadsElement.IsMatch(code) || !WritesControl.IsMatch(code))
            {
                continue; // 上面已经是红的了，变异没有意义
            }

            var renamed = Regex.Replace(code, @"\bHeader\b", "Place");
            mutations++;
            if (ReadsElement.IsMatch(renamed) || WritesControl.IsMatch(renamed))
            {
                missed.Add($"{handler}：把 Header 改名成 Place 之后仍判绿");
            }
        }

        Program.Check($"逐 handler 改名变异，每处都要指名报警（{mutations} 处）",
            mutations >= 6 && missed.Count == 0,
            missed.Count == 0 ? null : $"{missed.Count} 处溜过去了：{string.Join("；", missed)}");

        var commentOnly = StripCode(
            "    // PropWriter.Set(oldElement.Header, newElement.Header,\n" +
            "    //     value => control.Header = value);\n");
        Program.Check("注释里的 Header 不算数（空气对照）",
            !ReadsElement.IsMatch(commentOnly) && !WritesControl.IsMatch(commentOnly),
            "注释没被剥掉：这组断言可以靠文档注释打绿");
    }

    /// <summary>一条 fluent 文本里所有 <c>Header(this X …)</c> 的接收者短名。</summary>
    private static HashSet<string> Receivers(string text) =>
        Fluent.Matches(text).Cast<Match>()
            .Select(m => Short(m.Groups["recv"].Value))
            .ToHashSet(StringComparer.Ordinal);

    private static string Short(string dotted) =>
        dotted.Contains('.') ? dotted[(dotted.LastIndexOf('.') + 1)..] : dotted;

    private static string? Diff(HashSet<string> expected, HashSet<string> ours)
    {
        var missing = expected.Where(x => !ours.Contains(x)).OrderBy(x => x, StringComparer.Ordinal);
        var extra = ours.Where(x => !expected.Contains(x)).OrderBy(x => x, StringComparer.Ordinal);
        var parts = new List<string>();
        if (missing.Any()) parts.Add("官方有我们没有：" + string.Join(", ", missing));
        if (extra.Any()) parts.Add("我们有但官方没有：" + string.Join(", ", extra));
        return parts.Count == 0 ? null : string.Join("；", parts);
    }

    /// <summary>record 正文：从它的声明行到下一个顶层声明为止（同 PropertyDriftTests 的切法）。</summary>
    private static string? RecordBody(string dir, string name)
    {
        foreach (var path in Directory.GetFiles(dir, "*.cs").OrderBy(p => p, StringComparer.Ordinal))
        {
            var text = File.ReadAllText(path);
            var head = RecordHead.Matches(text).Cast<Match>()
                .FirstOrDefault(m => m.Groups["name"].Value == name);
            if (head is null) continue;

            var next = new Regex(@"\n(?:public |internal )").Match(text, head.Index + head.Length);
            var end = next.Success ? next.Index : text.Length;
            return text.Substring(head.Index, end - head.Index);
        }

        return null;
    }

    /// <summary>handler 类正文：从它的类声明行到下一个 <c>*Handler</c> 类声明为止。</summary>
    private static string? HandlerBody(string dir, string name)
    {
        foreach (var path in Directory.GetFiles(dir, "Handlers.*.cs").OrderBy(p => p, StringComparer.Ordinal))
        {
            var lines = File.ReadAllText(path).Replace("\r\n", "\n").Split('\n');
            var start = Array.FindIndex(lines, l => l.Contains($"class {name} ") || l.Contains($"class {name} :"));
            if (start < 0) continue;

            var stop = Array.FindIndex(
                lines,
                start + 1,
                l => Regex.IsMatch(l, @"^\s*(?:internal |public )(?:sealed |abstract )*class \w+Handler"));
            if (stop < 0) stop = lines.Length;

            return string.Join("\n", lines.Skip(start).Take(stop - start));
        }

        return null;
    }

    /// <summary>剥成"只剩代码"：<c>//</c> 与 <c>///</c> 整行丢掉，<c>/* */</c> 段就地挖空。</summary>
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
