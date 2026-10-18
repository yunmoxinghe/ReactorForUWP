using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Reactor.Core.Tests;

/// <summary>
/// 富文本一族：<b>记录上声明的每一个旋钮，渲染和相等判定两头都必须认它</b>。
/// </summary>
/// <remarks>
/// <para>
/// 这一族与别处不同——它的记录属性<b>不是</b>由生成的描述符自动落到依赖属性上的
/// （官方那边靠 <c>[GenerateReactorDescriptor]</c>，我们这边靠手写 handler）。
/// 于是"记录上加了一个属性、渲染端忘了写"或"相等判定漏了一条"都是<b>无声</b>的：
/// 前者表现为"声明了却不变的旋钮"（假旋钮，§C5 明令禁止的那种半截占位），
/// 后者表现为"内容明明没变却整篇重建"——丢用户选区。
/// </para>
/// <para>
/// 两边都在源码里，所以判据也在源码里：从 <c>Elements.Text.cs</c> 读出每个记录
/// 声明的属性名，再要求它出现在指定的<b>方法体窗口</b>里。窗口按方法名取、
/// 按大括号配平截断（见 <see cref="MethodSlice"/>），不是整文件 <c>Contains</c>——
/// 整文件比会把"只在 Mount 里出现过"当成两头都认（这个仓库踩过：见
/// <c>PropertyDriftTests</c> 的同类判据）。
/// </para>
/// <para>
/// <b>为什么不做成运行期断言</b>：这一族的记录引用 <c>Windows.UI.Xaml.Media.Brush</c>
/// 等投影类型，无头面跑不起来（见 <c>Reactor.Core.Tests.csproj</c> 头注）。
/// 因此这里给的是形状与覆盖面的哨兵，"渲染出来的样子对不对"仍然只能真机看。
/// </para>
/// </remarks>
internal static class RichTextFamilyTests
{
    /// <summary>记录头 + 主构造函数参数。<c>[^)]*</c> 够用：这一族的参数里没有嵌套括号。</summary>
    private static readonly Regex RecordHead =
        new(@"public (?:abstract )?record (\w+)(?:\(([^)]*)\))?", RegexOptions.Compiled);

    /// <summary>属性声明（<c>{ get; init; }</c> 与 <c>{ get; set; }</c> 都算）。</summary>
    private static readonly Regex PropertyDecl =
        new(@"^\s*public [\w<>?,\.\[\] ]+ (\w+) \{ get;", RegexOptions.Multiline | RegexOptions.Compiled);

    public static void Run()
    {
        Program.Section("富文本一族 / 声明的每个旋钮都要被渲染与相等判定两头认");

        var root = RepoRoot();
        if (root is null)
        {
            Program.Check("找到仓库根目录", false, "没找到同时含 Reactor.uwp 与 tests 的目录");
            return;
        }

        var elementsPath = Path.Combine(root, "Reactor.uwp", "Elements", "Elements.Text.cs");
        var handlerPath = Path.Combine(root, "Reactor.uwp", "Internal", "Handlers.Text.cs");
        var comparePath = Path.Combine(root, "Reactor.uwp", "Internal", "RichTextCompare.cs");

        if (!File.Exists(elementsPath) || !File.Exists(handlerPath) || !File.Exists(comparePath))
        {
            Program.Check("找到富文本一族的三份文件", false, $"{elementsPath} / {handlerPath} / {comparePath}");
            return;
        }

        var records = RecordProps(File.ReadAllText(elementsPath));
        Program.Check(
            $"读到富文本记录定义（{records.Count} 个）",
            records.Count == 7,
            $"期望 7（Block / Paragraph / abstract Inline / Run / Hyperlink / LineBreak / InlineUIContainer），实际 {records.Count}");

        var handler = File.ReadAllText(handlerPath);
        var compare = File.ReadAllText(comparePath);

        var render = RenderOrphans(records, handler);
        Program.Check(
            $"渲染两头都读到（漏了 {render.Count} 个）",
            render.Count == 0,
            render.Count == 0 ? null : string.Join(", ", render));

        var orphans = CompareOrphans(records, compare);
        Program.Check(
            $"相等判定都覆盖（漏了 {orphans.Count} 个）",
            orphans.Count == 0,
            orphans.Count == 0 ? null : string.Join(", ", orphans));

        Mutations(records, handlerPath, comparePath, handler, compare);
    }

    // ── 判据本体 ────────────────────────────────────────────────────

    /// <summary>
    /// 渲染侧：每个记录的属性必须<b>同时</b>出现在"挂载那一侧"和"更新那一侧"的方法窗口里。
    /// </summary>
    private static List<string> RenderOrphans(Dictionary<string, HashSet<string>> records, string handler)
    {
        var missing = new List<string>();

        foreach (var rule in RenderRules)
        {
            if (!records.TryGetValue(rule.Record, out var props))
            {
                missing.Add($"{rule.Record}（记录没读到）");
                continue;
            }

            var mountWindow = string.Concat(rule.MountSide.Select(name => MethodSlice(handler, name)));
            var updateWindow = string.Concat(rule.UpdateSide.Select(name => MethodSlice(handler, name)));

            if (mountWindow.Length == 0 || updateWindow.Length == 0)
            {
                missing.Add($"{rule.Record}（窗口取不到：方法名拼错或方法被合并）");
                continue;
            }

            foreach (var prop in props.OrderBy(p => p, StringComparer.Ordinal))
            {
                // 内容属性（Text / Paragraphs / Child / Factory 那一类）不归外观写入管，
                // 它们必须出现在内容窗口里，否则同样是假旋钮。
                if (rule.Exempt.Contains(prop))
                {
                    if (rule.ContentSide.Length == 0 ||
                        !rule.ContentSide.Any(name => Mentions(MethodSlice(handler, name), prop)))
                    {
                        missing.Add($"{rule.Record}.{prop}（内容侧没人读）");
                    }

                    continue;
                }

                if (!Mentions(mountWindow, prop))
                {
                    missing.Add($"{rule.Record}.{prop}（挂载侧没人读）");
                }

                if (!Mentions(updateWindow, prop))
                {
                    missing.Add($"{rule.Record}.{prop}（更新侧没人读）");
                }
            }
        }

        return missing;
    }

    /// <summary>相等判定侧：属性必须出现在比较窗口里，漏一个就是"变了也判成没变"。</summary>
    private static List<string> CompareOrphans(Dictionary<string, HashSet<string>> records, string compare)
    {
        var missing = new List<string>();

        foreach (var rule in CompareRules)
        {
            if (!records.TryGetValue(rule.Record, out var props))
            {
                missing.Add($"{rule.Record}（记录没读到）");
                continue;
            }

            var window = string.Concat(rule.Side.Select(name => MethodSlice(compare, name)));
            if (window.Length == 0)
            {
                missing.Add($"{rule.Record}（比较窗口取不到）");
                continue;
            }

            foreach (var prop in props.OrderBy(p => p, StringComparer.Ordinal))
            {
                if (rule.Exempt.Contains(prop))
                {
                    if (!rule.ExemptSide.Any(name => Mentions(MethodSlice(compare, name), prop)))
                    {
                        missing.Add($"{rule.Record}.{prop}（内容侧比较漏了）");
                    }

                    continue;
                }

                if (!Mentions(window, prop))
                {
                    missing.Add($"{rule.Record}.{prop}（比较漏了）");
                }
            }
        }

        return missing;
    }

    private static bool Mentions(string window, string prop) =>
        Regex.IsMatch(window, @"\." + Regex.Escape(prop) + @"\b");

    // ── 规则表（每条都是"这个记录的这些方法算一侧"）──────────────────

    private readonly record struct Rule(
        string Record,
        string[] MountSide,
        string[] UpdateSide,
        string[] Exempt,
        string[] ContentSide);

    private readonly record struct CompareRule(
        string Record,
        string[] Side,
        string[] Exempt,
        string[] ExemptSide);

    /// <summary>
    /// 渲染侧的窗口划分口径：<b>与官方一一对应</b>。
    /// </summary>
    /// <remarks>
    /// 段落的外观分两档（排版档 <c>ApplyParagraphProperties</c> + 文字档
    /// <c>ApplyParagraphTextProperties</c>），是因为 <c>Paragraph</c> 同时是
    /// <c>Block</c> 和 <c>TextElement</c>，官方也是这么切的
    /// （<c>Reconciler.Update.cs:850/877</c>）。<c>Run</c> 那一档特殊：
    /// 粗体/斜体/删除线由 <c>Effective*</c> 三条决定（显式值优先于速记），
    /// 所以窗口把这三条一起算进来。
    /// </remarks>
    private static readonly Rule[] RenderRules =
    [
        new(
            "RichTextBlockElement",
            ["ApplyBlockProperties"],
            ["UpdateBlockProperties"],
            ["Text", "Paragraphs"],
            ["RebuildBlocks", "TryIncrementalUpdate"]),
        new(
            "RichTextParagraph",
            ["ApplyParagraphProperties", "ApplyParagraphTextProperties"],
            ["UpdateParagraphProperties", "UpdateParagraphTextProperties"],
            ["Inlines"],
            ["BuildParagraph", "TryIncrementalUpdate"]),
        new(
            "RichTextInline",
            ["ApplyInlineTextProperties"],
            ["UpdateInlineTextProperties"],
            [],
            []),
        new(
            "RichTextRun",
            ["BuildInline", "ApplyRunProperties", "EffectiveFontWeight", "EffectiveFontStyle", "EffectiveTextDecorations"],
            ["UpdateRunInPlace", "EffectiveFontWeight", "EffectiveFontStyle", "EffectiveTextDecorations"],
            [],
            []),
        new(
            "RichTextHyperlink",
            ["BuildInline", "ApplyHyperlinkProperties"],
            ["UpdateHyperlinkInPlace", "UpdateHyperlinkProperties"],
            [],
            []),
        new(
            "RichTextInlineUIContainer",
            ["MountInlineUiContainer"],
            ["UpdateInlineUiContainerInPlace", "CanUpdateInlineUiContainerInPlace"],
            [],
            []),
    ];

    private static readonly CompareRule[] CompareRules =
    [
        new("RichTextBlockElement", ["BlockEquivalent"], [], []),
        new("RichTextParagraph", ["ParagraphPropertiesEqual"], ["Inlines"], ["ParagraphEqual"]),
        new("RichTextInline", ["InlineTextPropertiesEqual"], [], []),
        new("RichTextRun", ["InlineEqual"], [], []),
        new("RichTextHyperlink", ["InlineEqual"], [], []),
        new("RichTextInlineUIContainer", ["InlineEqual"], [], []),
    ];

    // ── 变异反向对照：把判据真的打红一次，否则它只是一盏没接电的灯 ──────

    private static void Mutations(
        Dictionary<string, HashSet<string>> records,
        string handlerPath,
        string comparePath,
        string handlerOriginal,
        string compareOriginal)
    {
        // 变异 1：从 UpdateBlockProperties 里删掉 TextIndent 那一笔。
        // 这正是"记录上声明了、挂载时写了、更新时不认"的事故现场。
        var handlerLines = Lines(handlerOriginal, out var handlerEol);
        var target = Array.FindIndex(
            handlerLines,
            line => line.Contains("UpdateNullable(native, RichTextBlock.TextIndentProperty"));

        if (target < 0)
        {
            Program.Check("找得到 UpdateBlockProperties 里的 TextIndent 那一笔（用于变异）", false);
        }
        else
        {
            var backup = handlerLines[target];
            try
            {
                handlerLines[target] = "        // mutated-by-test";
                File.WriteAllText(handlerPath, string.Join(handlerEol, handlerLines));
                var found = RenderOrphans(records, File.ReadAllText(handlerPath))
                    .Any(item => item.Contains("RichTextBlockElement.TextIndent"));
                Program.Check("把某个旋钮从更新侧拿掉，哨兵必须报警", found);
            }
            finally
            {
                handlerLines[target] = backup;
                File.WriteAllText(handlerPath, string.Join(handlerEol, handlerLines));
            }
        }

        // 变异 2：从 ParagraphPropertiesEqual 里删掉 CharacterSpacing 的比较。
        // 漏了它 → "字距变了却判成没变" → 该重排的没重排（与漏写反着错，同样要拦）。
        var compareLines = Lines(compareOriginal, out var compareEol);

        // CharacterSpacing 在两份比较里都出现（段落 + 行内），所以按窗口定位而不是按行找：
        // 只改 ParagraphPropertiesEqual 那一段里的第一处。
        var compareTarget = IndexOfInMethod(compareOriginal, compareLines, "ParagraphPropertiesEqual", "a.CharacterSpacing == b.CharacterSpacing");

        if (compareTarget < 0)
        {
            Program.Check("找得到 ParagraphPropertiesEqual 里的 CharacterSpacing 那一笔（用于变异）", false);
        }
        else
        {
            var backup = compareLines[compareTarget];
            try
            {
                compareLines[compareTarget] = backup.Replace("a.CharacterSpacing == b.CharacterSpacing", "true /* mutated-by-test */");
                File.WriteAllText(comparePath, string.Join(compareEol, compareLines));
                var found = CompareOrphans(records, File.ReadAllText(comparePath))
                    .Any(item => item.Contains("RichTextParagraph.CharacterSpacing"));
                Program.Check("比较里抹掉一条判据，哨兵必须报警", found);
            }
            finally
            {
                compareLines[compareTarget] = backup;
                File.WriteAllText(comparePath, string.Join(compareEol, compareLines));
            }
        }

        Program.Check(
            "变异结束后两份源码已还原",
            File.ReadAllText(handlerPath) == handlerOriginal &&
            File.ReadAllText(comparePath) == compareOriginal);
    }

    /// <summary>定位某个方法体内的第一处包含 <paramref name="needle"/> 的行。</summary>
    private static int IndexOfInMethod(string text, string[] lines, string methodName, string needle)
    {
        var body = MethodSliceWithStart(text, methodName, out var startCharacter);
        if (body.Length == 0)
        {
            return -1;
        }

        var startLine = text.Substring(0, startCharacter).Split('\n').Length - 1;
        var endLine = startLine + body.Split('\n').Length;

        for (var i = startLine; i < Math.Min(endLine, lines.Length); i++)
        {
            if (lines[i].Contains(needle))
            {
                return i;
            }
        }

        return -1;
    }

    // ── 工具 ───────────────────────────────────────────────────────

    /// <summary>
    /// 方法头：<b>可见性 / 修饰符全收</b>，因为比较那一半是 <c>public static</c>、
    /// 渲染那一半是 <c>private static</c>——只列 <c>private|internal</c> 会让六张
    /// 比较窗口全部取空，判据于是"谁都没漏，也谁都没看"。
    /// </summary>
    /// <remarks>
    /// 形状要求"返回类型 + 名字 + <c>(</c>"，所以 <c>return Foo(x);</c> 这种调用点
    /// 也可能撞上（<c>return</c> 落在返回类型那一段里）。靠正文挡掉：
    /// 参数表之后既不是 <c>{</c> 也不是 <c>=&gt;</c> 的就不是方法，继续找下一个命中。
    /// <para>
    /// 名字前面那道 <c>(?&lt;![\w])</c> 是<b>承重</b>的：本仓有两个名字互为后缀
    /// （<c>CanUpdateInlineUiContainerInPlace</c> 包着 <c>UpdateInlineUiContainerInPlace</c>），
    /// 少了它，后者的窗口会取成前者的正文——于是 <c>Factory</c> 这一笔在"更新侧"凭空消失，
    /// 报出来的是假旋钮。第一版就是这么错的。
    /// </para>
    /// </remarks>
    private static string MethodHeadPattern(string methodName) =>
        @"^\s+(?:private|internal|public|protected|static|sealed|override|abstract|async|readonly|partial|\s)*"
        + @"[\w.<>\[\],\? ]+(?<![\w])" + Regex.Escape(methodName) + @"\s*\(";

    /// <summary>读出一份记录声明的属性和主构造函数参数。</summary>
    private static Dictionary<string, HashSet<string>> RecordProps(string text)
    {
        var result = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        foreach (Match head in RecordHead.Matches(text))
        {
            // 记录正文：到下一个记录头为止（最后一个到文件末尾）。
            var after = RecordHead.Match(text, head.Index + head.Length);
            var end = after.Success ? after.Index : text.Length;
            var body = text.Substring(head.Index, end - head.Index);

            var set = new HashSet<string>(StringComparer.Ordinal);

            // 主构造函数参数（Text / Inlines / NavigateUri 这些内容位）
            var parameters = head.Groups[2].Value;
            foreach (var parameter in parameters.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var pieces = parameter.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (pieces.Length >= 2)
                {
                    set.Add(pieces[^1]);
                }
            }

            foreach (Match property in PropertyDecl.Matches(body))
            {
                set.Add(property.Groups[1].Value);
            }

            result[head.Groups[1].Value] = set;
        }

        return result;
    }

    /// <summary>
    /// 取一个方法的正文：<b>块体按大括号配平，表达式体（<c>=&gt;</c>）按语句结束符截断</b>。
    /// </summary>
    /// <remarks>
    /// 为什么要管表达式体：<c>EffectiveFontWeight</c> 那三条就是
    /// <c>=&gt; run.FontWeight ?? (run.IsBold ? … : null)</c> 的写法。旧版直接
    /// <c>IndexOf('{')</c> 会把<b>下一个</b>方法的括号当正文起点——于是这三条在
    /// 两头窗口里都算"没读到"，粗体/斜体/删除线被误报成假旋钮，而
    /// <c>ParagraphPropertiesEqual</c> 的变异点也找不着（哨兵自己瞎了，不是源码退步）。
    /// <para>
    /// 配平不识别字符串与注释里的括号——这一族的源码里没有这种括号
    /// （<c>UpdateHyperlinkInPlace</c> 里的 URI 是 <c>new Uri("about:blank")</c>，
    /// 圆括号成对、不影响），但改判据时要记得（用了 <c>$"{{…}}"</c> 就会截早）。
    /// </para>
    /// </remarks>
    private static string MethodSlice(string text, string methodName) =>
        MethodSliceWithStart(text, methodName, out _);

    private static string MethodSliceWithStart(string text, string methodName, out int bodyStart)
    {
        bodyStart = 0;

        foreach (Match head in Regex.Matches(text, MethodHeadPattern(methodName), RegexOptions.Multiline))
        {
            var after = AfterParameters(text, head.Index + head.Length - 1);
            if (after < 0)
            {
                continue;   // 不是方法声明（调用点、或参数表没配平）
            }

            if (text[after] == '{')
            {
                var end = MatchBrace(text, after);
                bodyStart = after;
                return text.Substring(after, end - after + 1);
            }

            if (after + 1 < text.Length && text[after] == '=' && text[after + 1] == '>')
            {
                var from = after + 2;
                var to = EndOfStatement(text, from);
                bodyStart = from;
                return text.Substring(from, to - from);
            }
        }

        return string.Empty;
    }

    /// <summary>参数表之后的第一个有效字符（跳过空白与整行注释）；配平失败返回 -1。</summary>
    private static int AfterParameters(string text, int openParen)
    {
        var depth = 0;

        for (var i = openParen; i < text.Length; i++)
        {
            if (text[i] == '(')
            {
                depth++;
            }
            else if (text[i] == ')')
            {
                depth--;
                if (depth == 0)
                {
                    return SkipTrivia(text, i + 1);
                }
            }
        }

        return -1;
    }

    private static int SkipTrivia(string text, int from)
    {
        var i = from;

        while (i < text.Length)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                i++;
            }
            else if (i + 1 < text.Length && text[i] == '/' && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n')
                {
                    i++;
                }
            }
            else
            {
                return i;
            }
        }

        return i;
    }

    private static int MatchBrace(string text, int open)
    {
        var depth = 0;

        for (var i = open; i < text.Length; i++)
        {
            if (text[i] == '{')
            {
                depth++;
            }
            else if (text[i] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return i;
                }
            }
        }

        return text.Length - 1;
    }

    /// <summary>表达式体的结束点：括号都回到 0 之后遇到的第一个分号（找不到就退到文本末尾）。</summary>
    /// <remarks>
    /// <b>不能把换行当结束</b>：<c>=&gt;</c> 之后常常紧跟换行
    /// （<c>EffectiveFontWeight(run) =&gt;\n    run.FontWeight ?? …;</c>），
    /// 按换行截就成空串了——表达式体跨行是常态。
    /// </remarks>
    private static int EndOfStatement(string text, int from)
    {
        var brace = 0;
        var paren = 0;

        for (var i = from; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '{':
                    brace++;
                    break;
                case '}':
                    brace--;
                    break;
                case '(':
                    paren++;
                    break;
                case ')':
                    paren--;
                    break;
                case ';':
                    if (brace == 0 && paren == 0)
                    {
                        return i;
                    }

                    break;
            }
        }

        return text.Length;
    }

    private static string[] Lines(string text, out string eol)
    {
        eol = text.Contains("\r\n") ? "\r\n" : "\n";
        return text.Replace("\r\n", "\n").Split('\n');
    }

    private static string? RepoRoot()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());

        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Reactor.uwp")) &&
                Directory.Exists(Path.Combine(dir.FullName, "tests")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        return null;
    }
}
