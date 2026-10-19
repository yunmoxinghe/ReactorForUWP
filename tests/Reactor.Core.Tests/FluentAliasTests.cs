using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Reactor.Core.Tests;

/// <summary>
/// <b>官方名的 fluent 别名</b>一组（现 10 条）：<c>RequestedTheme</c> / <c>LiveRegion</c> /
/// <c>WithContextFlyout</c> 三条是 2026-10-19 那批，<c>HorizontalAlignment</c> /
/// <c>VerticalAlignment</c> / <c>HorizontalContentAlignment</c> / <c>VerticalContentAlignment</c> /
/// <c>AccessibilityView</c> / <c>SoundMode</c> / <c>WithToolTip</c> 七条是 2026-10-20 那批——
/// 都是官方有这个名字、我们有那条槽，缺的只是名字。
/// </summary>
/// <remarks>
/// <para>
/// 为什么单独一组：探针里这一族响的是 <c>CS1061</c>（“类型有、成员没有”），
/// 它报出来的是 <c>BorderElement.RequestedTheme</c> 这种“类型.成员”串，
/// 而名字层的 <c>api_gap.sh</c> 只比名字集合、不比“这个名字落在哪条槽”。
/// 于是这一族最容易做成<b>假闭环</b>：加一条同名的空转发、或干脆开一个新字段，
/// 两种都能让“名字在不在”打绿，界面上却是两条路各写各的。所以这组判的不是名字，
/// 而是<b>三条链</b>：官方那条写到哪个槽 → 我们这条是不是转发到既有那条 →
/// 那个槽是不是<b>只有一个写入点</b>、且在 <c>Internal/</c> 真被读走。
/// </para>
/// <para>
/// <b>预言现读官方原文</b>（同 <see cref="TypeRampTests"/> / <see cref="HeaderFluentTests"/> 的约定）：
/// 官方克隆取不到直接判红，没有外部预言不许给这组打绿。官方哪天把 <c>LiveRegion</c>
/// 改成独立字段，这组的第二条就响，不用我们自己记着去核对。
/// </para>
/// <para>
/// <b>一处已知分歧钉在这里，不当没看见</b>：官方那个右键浮出层的修饰符字段叫
/// <c>ContextFlyout</c>（<c>Core/Element.cs:2146</c>，类型 <c>Element?</c>），我们叫
/// <c>ContextMenu</c>。这一批只对齐<b>调用面</b>的名字，没动槽名——改槽名连带动到
/// applier、<c>FlyoutContent</c> 与既有哨兵，是另一批的活。这条分歧由
/// <see cref="DeviationPin"/> 盯着：哪天槽名两边对上了而判据没跟着改，它会红。
/// </para>
/// </remarks>
internal static class FluentAliasTests
{
    /// <summary>一条别名的全部判据所需材料。</summary>
    private sealed record Case(
        string Name,            // 官方名（我们也以此为公开名）
        string Target,          // 我们既有那条方法名（别名必须转发到它）
        string Slot,            // 我们那条槽的字段名
        string OfficialSlot,    // 官方那条槽的字段名（现读官方函数体）
        string AliasFile,       // 我们这条<b>别名</b>声明落在哪个文件
        string TargetFile,      // 被转发的<b>既有那条</b>落在哪个文件（常常与上面不同）
        string OfficialNeedle); // 官方函数体里“写到槽”的那一句原文

    // 后七条是 2026-10-20 那一批：全是"官方有这个名字、我们有那条槽、缺的只是名字"。
    // 其中 AccessibilityView / SoundMode 的既有那条在 ElementExtensions.Input.cs，
    // 别名本体在 ElementExtensions.cs——所以这一组把"声明处"拆成了两个字段，
    // 而不是假装别名与本体总在一个文件里。
    private static readonly Case[] Cases =
    {
        new("RequestedTheme", "Theme", "RequestedTheme", "RequestedTheme",
            "NamedStyles.cs", "NamedStyles.cs", "new LayoutModifiers { RequestedTheme = theme }"),
        new("LiveRegion", "AutomationLiveSetting", "AutomationLiveSetting", "LiveSetting",
            "ElementExtensions.Input.cs", "ElementExtensions.Input.cs",
            "new AccessibilityModifiers { LiveSetting = mode }"),
        new("WithContextFlyout", "ContextMenu", "ContextMenu", "ContextFlyout",
            "ElementExtensions.Input.cs", "ElementExtensions.Input.cs",
            "new ElementModifiers { ContextFlyout = contextFlyout }"),
        new("HorizontalAlignment", "HAlign", "HorizontalAlignment", "HorizontalAlignment",
            "ElementExtensions.cs", "ElementExtensions.cs",
            "new LayoutModifiers { HorizontalAlignment = alignment }"),
        new("VerticalAlignment", "VAlign", "VerticalAlignment", "VerticalAlignment",
            "ElementExtensions.cs", "ElementExtensions.cs",
            "new LayoutModifiers { VerticalAlignment = alignment }"),
        new("HorizontalContentAlignment", "HAlignContent", "HorizontalContentAlignment",
            "HorizontalContentAlignment",
            "ElementExtensions.cs", "ElementExtensions.cs",
            "new LayoutModifiers { HorizontalContentAlignment = alignment }"),
        new("VerticalContentAlignment", "VAlignContent", "VerticalContentAlignment",
            "VerticalContentAlignment",
            "ElementExtensions.cs", "ElementExtensions.cs",
            "new LayoutModifiers { VerticalContentAlignment = alignment }"),
        new("AccessibilityView", "AutomationAccessibilityView", "AutomationAccessibilityView",
            "AccessibilityView",
            "ElementExtensions.cs", "ElementExtensions.Input.cs",
            "new AccessibilityModifiers { AccessibilityView = view }"),
        new("SoundMode", "ElementSoundMode", "ElementSoundMode", "ElementSoundMode",
            "ElementExtensions.cs", "ElementExtensions.Input.cs",
            "new ElementModifiers { ElementSoundMode = mode }"),
        new("WithToolTip", "ToolTip", "ToolTipContent", "RichToolTip",
            "ElementExtensions.cs", "ElementExtensions.cs",
            "new ElementModifiers { RichToolTip = tooltip }"),
    };

    public static void Run()
    {
        Program.Section("官方名 fluent 别名十条 / 转发到既有实现 + 槽只有一个写入点");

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

        var officialExt = Read(official, "src", "Reactor", "Elements", "ElementExtensions.cs");
        var officialElem = Read(official, "src", "Reactor", "Core", "Element.cs");
        if (officialExt is null || officialElem is null)
        {
            Program.Check("读到官方 ElementExtensions.cs 与 Element.cs", false,
                "外部预言的出处不在，本组不给绿");
            return;
        }

        var oursElem = Read(root, "Reactor.uwp", "Core", "Element.cs");
        if (oursElem is null)
        {
            Program.Check("读到我们的 Core/Element.cs（槽的声明处）", false,
                "位置变了，判据要跟着改——不许把找不到当成通过");
            return;
        }

        var elementsDir = Path.Combine(root, "Reactor.uwp", "Elements");
        var internalDir = Path.Combine(root, "Reactor.uwp", "Internal");
        var internalCode = JoinStripped(internalDir, "*.cs");

        var slices = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var c in Cases)
        {
            var aliasPath = Path.Combine(elementsDir, c.AliasFile);
            var targetPath = Path.Combine(elementsDir, c.TargetFile);
            if (!File.Exists(aliasPath) || !File.Exists(targetPath))
            {
                Program.Check($"读到 {c.AliasFile} / {c.TargetFile}（{c.Name} 的别名处与转发目标处）", false,
                    $"{aliasPath} 或 {targetPath} 不在");
                continue;
            }

            var raw = File.ReadAllText(aliasPath);
            var aliasCode = StripCode(raw);
            var targetCode = StripCode(File.ReadAllText(targetPath));

            // 变异那一步要在"别名 + 目标"这块合并文本上做：把转发拆成第二处写入时，
            // 别名与目标可能在两个文件里，只给一个文件就数不出第二个写入点。
            slices[c.Name] = string.Equals(aliasPath, targetPath, StringComparison.Ordinal)
                ? aliasCode
                : aliasCode + "\n" + targetCode;

            OfficialSide(c, StripCode(officialExt), StripCode(officialElem));
            OursSide(c, aliasCode, targetCode, raw);
            SlotSide(c, elementsDir, internalCode, StripCode(oursElem));
        }

        DeviationPin(StripCode(officialElem), StripCode(oursElem));
        MutationSelfProof(slices);
    }

    // ── ① 官方那一头：名字 + 落到哪条槽 ───────────────────────────

    private static void OfficialSide(Case c, string officialExt, string officialElem)
    {
        Program.Check($"官方确实公开了 {c.Name}<T>(this T el, …)",
            HasDecl(officialExt, c.Name),
            "官方改了写法（改名 / 挪到别的分文件 / 不再是泛型扩展）——判据要跟着改");

        Program.Check($"官方 {c.Name} 的函数体写到 {c.OfficialSlot} 那个槽",
            officialExt.Contains(c.OfficialNeedle, StringComparison.Ordinal),
            $"官方那头的落点变了（needle：{c.OfficialNeedle}）——它要是改成独立字段，" +
            "我们这边“转发到既有槽”这条就不成立了，得重读官方那一段");

        Program.Check($"官方 {c.OfficialSlot} 是修饰符记录上的一条 init 属性",
            HasSlot(officialElem, c.OfficialSlot),
            "官方那条槽的声明写法变了，本组“同一条槽”的判据得重读");
    }

    // ── ② 我们那一头：必须是转发 ──────────────────────────────────

    private static void OursSide(Case c, string aliasCode, string targetCode, string rawText)
    {
        Program.Check($"我们的 {c.Name} 是转发到既有的 {c.Target}，不是第二处实现",
            Forward(c.Name, c.Target).IsMatch(aliasCode),
            $"要么没给（官方语料里 .{c.Name}(…) 会 CS1061），" +
            "要么它自己写了一份（两条路各写各的，改一条漏一条）");

        Program.Check($"被转发的 {c.Target} 仍在原地（{c.TargetFile}）",
            HasDecl(targetCode, c.Target),
            "把既有那条删了、只留官方名：我们自己的语料跟着断，等于拿事故换对齐");

        // LiveRegion 这条别名的价值有一半在默认值上：官方允许 .LiveRegion() 不传参。
        if (c.Name == "LiveRegion")
        {
            Program.Check("LiveRegion 的默认参数给了 Polite（官方可以不传参调用）",
                rawText.Contains("AutomationLiveSetting.Polite", StringComparison.Ordinal),
                "缺默认值：官方那句 .LiveRegion() 会 CS7036（没有与所有参数对应的自变量）");
        }
    }

    // ── ③ 槽那一头：单写入点 + 真消费点 ───────────────────────────

    private static void SlotSide(Case c, string elementsDir, string internalCode, string oursElem)
    {
        var writers = new List<string>();
        var total = 0;
        foreach (var path in Directory.GetFiles(elementsDir, "*.cs").OrderBy(p => p, StringComparer.Ordinal))
        {
            var n = CountWriters(StripCode(File.ReadAllText(path)), c.Slot);
            if (n <= 0) continue;
            total += n;
            writers.Add($"{Path.GetFileName(path)}×{n}");
        }

        Program.Check($"{c.Slot} 在 Elements/ 里只有一个写入点（现读到 {total} 处：{string.Join("、", writers)}）",
            total == 1,
            total == 0
                ? "写入点没了：别名与既有那条都没落到这条槽上，fluent 是空转"
                : "多于一个写入点：转发做丢了，两条路各写一份");

        Program.Check($"{c.Slot} 在 Internal/ 里被真读走（不是只声明不接线）",
            HasReader(internalCode, c.Slot),
            "槽没人读 = 假旋钮：界面不会有变化（坑 13：只贴声明抹掉点）");

        Program.Check($"{c.Slot} 在我们的 Core/Element.cs 里声明为 init 属性",
            HasSlot(oursElem, c.Slot),
            "槽的声明处变了，上面的单写入点判据要跟着改");
    }

    // ── ④ 槽名分歧：钉住，不假装一样 ──────────────────────────────

    private static void DeviationPin(string officialElem, string oursElem)
    {
        Program.Check("已知分歧仍在：官方右键浮出层的槽叫 ContextFlyout，我们叫 ContextMenu",
            Regex.IsMatch(officialElem, @"public Element\? ContextFlyout \{ get; init; \}")
            && Regex.IsMatch(oursElem, @"public Element\? ContextMenu \{ get; init; \}"),
            "这条红了只有两种可能：槽名已两边对上（那要连 applier / FlyoutContent / " +
            "本组判据一起改，并把这条判据删掉），或类型与写法变了（那是真偏离，重读官方 Element.cs:2146）");

        // 内容型提示气泡：官方把"字符串那一条"和"元素那一条"分成 ToolTip / RichToolTip 两个槽，
        // 我们分成 ToolTip / ToolTipContent。名字对不上是事实，不是笔误——
        // 官方那边 ToolTip(string) 与 WithToolTip(Element) 可以<b>同时</b>给、各写各的槽；
        // 我们这两条也各写各的，所以这一处等价。哪天官方改了 RichToolTip，这条红。
        Program.Check("已知分歧仍在：官方内容型气泡的槽叫 RichToolTip，我们叫 ToolTipContent",
            Regex.IsMatch(officialElem, @"public Element\? RichToolTip \{ get; init; \}")
            && Regex.IsMatch(oursElem, @"public Element\? ToolTipContent \{ get; init; \}"),
            "官方那个槽改名了（或我们的改名了）：WithToolTip 那条 Case 的 OfficialSlot / Slot 要跟着改");
    }

    // ── ⑤ 变异自证（只在内存里改，源码一个字不动） ────────────────

    private static void MutationSelfProof(Dictionary<string, string> slices)
    {
        var missed = new List<string>();
        var mutations = 0;

        foreach (var c in Cases)
        {
            if (!slices.TryGetValue(c.Name, out var code) || !Forward(c.Name, c.Target).IsMatch(code))
            {
                continue; // 上面已经是红的了，变异没有意义
            }

            // 变异 1：把别名改名——转发判据认的必须是这个名字。
            mutations++;
            if (Forward(c.Name, c.Target).IsMatch(code.Replace($"T {c.Name}<T>", "T ZzAlias<T>")))
            {
                missed.Add($"{c.Name}：把别名改名之后，转发判据仍判绿");
            }

            // 变异 2：把转发换成“自己再写一份”——单写入点判据必须抓到第二处。
            mutations++;
            var asSecondWriter = "Set(el, m => m with { " + c.Slot + " = x });";
            var doubled = Forward(c.Name, c.Target).Replace(
                code, m => m.Value.Replace(c.Target + "(el", asSecondWriter));
            if (CountWriters(doubled, c.Slot) <= CountWriters(code, c.Slot))
            {
                missed.Add($"{c.Slot}：复制出第二个写入点后，单写入点判据没抓到（数到 " +
                           $"{CountWriters(doubled, c.Slot)} 处）");
            }
        }

        Program.Check($"逐条别名做两种变异，每处都要判红（{mutations} 处）",
            mutations >= Cases.Length * 2 && missed.Count == 0,
            missed.Count == 0 ? $"变异只有 {mutations} 处，判据没跑起来" : string.Join("；", missed));

        var commentOnly = StripCode(
            "    // 官方那条写法是 .RequestedTheme(ElementTheme.Dark)，转发到 Theme(el, theme);\n");
        Program.Check("注释里的别名不算数（空气对照）",
            !Forward("RequestedTheme", "Theme").IsMatch(commentOnly)
            && CountWriters(commentOnly, "RequestedTheme") == 0,
            "注释没被剥掉：这组断言可以靠文档注释打绿");
    }

    // ── 判据用的正则 ──────────────────────────────────────────────

    /// <summary>公开静态泛型扩展的<b>声明头</b>（只认头，不认体）。</summary>
    private static bool HasDecl(string code, string name) =>
        Regex.IsMatch(code, $@"public static [\w\.]+ {Regex.Escape(name)}<T>\s*\(\s*this T el\b");

    /// <summary>“这条别名转发到既有那条”：<c>[^;]</c> 越不出本方法。</summary>
    private static Regex Forward(string name, string target) => new(
        $@"public static T {Regex.Escape(name)}<T>\([^;]*?=>\s*{Regex.Escape(target)}\(\s*el[^;]*?\);",
        RegexOptions.Compiled | RegexOptions.Singleline);

    /// <summary>槽的写入点：修饰符 <c>with { … Slot = … }</c>（注释已被 StripCode 剥掉）。</summary>
    private static int CountWriters(string code, string slot) =>
        Regex.Matches(code, $@"with \{{[^}}]*\b{Regex.Escape(slot)}\s*=(?!=)").Count;

    /// <summary>槽的消费点：applier / handler 里读修饰符那一下。</summary>
    private static bool HasReader(string code, string slot) =>
        Regex.IsMatch(code,
            $@"\b(?:modifiers|mods|oldModifiers|newModifiers|m)\.{Regex.Escape(slot)}\b");

    /// <summary>槽的声明处：<c>public X? Slot { get; init; }</c>。</summary>
    private static bool HasSlot(string code, string slot) =>
        Regex.IsMatch(code, $@"public [\w\.\?]+ {Regex.Escape(slot)} \{{ get; init; \}}");

    // ── 读文件与工具 ──────────────────────────────────────────────

    private static string JoinStripped(string dir, string pattern) =>
        string.Join("\n", Directory.GetFiles(dir, pattern).OrderBy(p => p, StringComparer.Ordinal)
            .Select(p => StripCode(File.ReadAllText(p))));

    private static string? Read(string root, params string[] parts)
    {
        var path = Path.Combine(root, Path.Combine(parts));
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    /// <summary>剥成“只剩代码”：<c>//</c> 整行丢掉，<c>/* */</c> 段就地挖空。</summary>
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
