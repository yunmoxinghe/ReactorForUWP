using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Reactor.Core.Tests;

/// <summary>
/// 文本斜坡工厂 + 无障碍三条臂（HeadingLevel / Landmark / Level）的契约哨兵。
/// </summary>
/// <remarks>
/// <para>
/// 这一组是为一次<b>改判</b>补的账。旧文档把 <c>Heading</c> / <c>SubHeading</c> / <c>Caption</c>
/// 写成"UWP 侧没有 WinUI 3 的 Typography 资源键，先给裸 TextBlock"——即"做不到"。
/// 现读官方源码后这句是假的：官方 <c>Elements/Dsl.cs:79-120</c> 那三条<b>根本不碰样式键</b>，
/// 写的是字面量 <c>FontSize = 28 / Weight = 700 / HeadingLevel = Level1</c>；
/// 另外七条（<c>Elements/Factories.NamedStyles.cs:41-70</c>）走 <c>.ApplyStyle("XxxTextBlockStyle")</c>，
/// 而我们早就有等价的 StyleKey 通路。所以这里把十条工厂的实际取值、
/// 两条新槽（<c>ElementModifiers.HeadingLevel</c> 与 <c>AutomationLandmarkType</c>）、
/// 以及 reconcile 末端的"写 / 移除即清"双臂全部钉住。
/// </para>
/// <para>
/// <b>预言来自官方，不是我们自己抄的字面量</b>：官方克隆在位时先现读它的原文核对，
/// 取不到就判红（跳过＝不通过，同 <c>SetContractTests</c> 的约定）。
/// </para>
/// <para>
/// <b>断不了的部分说明白</b>：<c>AutomationHeadingLevel</c> / <c>AutomationLandmarkType</c>
/// 是 WinRT 枚举，无头面造不出承载它们的控件，所以这里断的是<b>形状与双臂的存在</b>；
/// "读屏真的按标题导航""样式键在真机上确实命中"要设备证据。样式键的存在性已用本机
/// WinUI 2.8.7 包里的 <c>resources.pri</c> 取证（八个在、<c>BodyLargeTextBlockStyle</c> 与
/// <c>HeaderTextBlockStyle</c> 不在），但 PRI 命中不等于运行期 <c>Application.Current.Resources</c>
/// 命中，那一条仍归真机。
/// </para>
/// </remarks>
internal static class TypeRampTests
{
    public static void Run()
    {
        Program.Section("文本斜坡工厂 + 无障碍三条臂（HeadingLevel / Landmark / Level）");

        var root = RepoRoot();
        if (root is null)
        {
            Program.Check("找到仓库根目录（本组哨兵的前提）", false,
                "没找到同时含 Reactor.uwp 与 tests 的目录");
            return;
        }

        var factories = Read(root, "Reactor.uwp", "Elements", "Factories.cs");
        var modifiers = Read(root, "Reactor.uwp", "Core", "Element.cs");
        var extInput = Read(root, "Reactor.uwp", "Elements", "ElementExtensions.Input.cs");
        var reconciler = Read(root, "Reactor.uwp", "Internal", "Reconciler.cs");
        var applier = Read(root, "Reactor.uwp", "Internal", "InputApplier.cs");

        // ── ① 外部预言：官方原文现读（取不到＝判红，不静默跳过）──────────
        var official = OfficialRoot();
        if (official is null)
        {
            Program.Check("官方克隆在位（本组的期望值出处）", false,
                "没找到兄弟目录 microsoft-ui-reactor——没有外部预言就不许给这组打绿");
            return;
        }

        var dsl = Read(official, "src", "Reactor", "Elements", "Dsl.cs");
        var named = Read(official, "src", "Reactor", "Elements", "Factories.NamedStyles.cs");
        var offExt = Read(official, "src", "Reactor", "Elements", "ElementExtensions.cs");
        var offRec = Read(official, "src", "Reactor", "Core", "Reconciler.cs");
        var offUpdate = Read(official, "src", "Reactor", "Core", "Reconciler.Update.cs");
        var offElem = Read(official, "src", "Reactor", "Core", "Element.cs");

        Program.Check("官方 Dsl.cs 的 Heading/SubHeading/Caption 确是字面量（28/700/Level1、20/600/Level2、12）",
            dsl.Contains("FontSize = 28", StringComparison.Ordinal) &&
            dsl.Contains("FontWeight(700)", StringComparison.Ordinal) &&
            dsl.Contains("AutomationHeadingLevel.Level1", StringComparison.Ordinal) &&
            dsl.Contains("FontSize = 20", StringComparison.Ordinal) &&
            dsl.Contains("FontWeight(600)", StringComparison.Ordinal) &&
            dsl.Contains("AutomationHeadingLevel.Level2", StringComparison.Ordinal) &&
            dsl.Contains("FontSize = 12", StringComparison.Ordinal));

        var officialKeys = new[]
        {
            "ApplyStyle(\"TitleTextBlockStyle\")",
            "ApplyStyle(\"SubtitleTextBlockStyle\")",
            "ApplyStyle(\"BodyTextBlockStyle\")",
            "ApplyStyle(\"BodyStrongTextBlockStyle\")",
            "ApplyStyle(\"BodyLargeTextBlockStyle\")",
            "ApplyStyle(\"TitleLargeTextBlockStyle\")",
            "ApplyStyle(\"DisplayTextBlockStyle\")",
        };
        Program.Check("官方七个斜坡工厂的样式键逐条现读得到",
            officialKeys.All(named.Contains),
            Joined(named, officialKeys));

        Program.Check("官方 .HeadingLevel / .Landmark 两条 fluent 的签名现读得到（参数名 level / type）",
            offExt.Contains(
                "HeadingLevel<T>(this T el, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel level)",
                StringComparison.Ordinal) &&
            offExt.Contains(
                "Landmark<T>(this T el, Microsoft.UI.Xaml.Automation.Peers.AutomationLandmarkType type)",
                StringComparison.Ordinal));

        Program.Check("官方 reconcile 端确有「有值且与上一轮不同才写，上一轮有这一轮没有就 ClearValue」两条臂",
            offRec.Contains("AutomationProperties.SetHeadingLevel(fe, m.HeadingLevel.Value)", StringComparison.Ordinal) &&
            offRec.Contains("fe.ClearValue(Microsoft.UI.Xaml.Automation.AutomationProperties.HeadingLevelProperty)",
                StringComparison.Ordinal) &&
            offRec.Contains("fe.ClearValue(Microsoft.UI.Xaml.Automation.AutomationProperties.LevelProperty)",
                StringComparison.Ordinal));

        Program.Check("官方更新路径把「没有修饰符」规范化成空包（Reconciler.Update.cs:267），所以清臂开得火",
            offUpdate.Contains("modifiers ?? new ElementModifiers()", StringComparison.Ordinal));

        // 官方 .AccessibilityHidden() 的身份要钉住：它是那条视图臂的<b>简写</b>，
        // 不是第四个槽——官方 AccessibilityModifiers 里压根没有这个字段
        // （Core/Element.cs 全文没有 AccessibilityHidden 这三个字）。
        // 这条判据决定我们该抄哪一种：开新槽就得处理"和 .AccessibilityView(Control) 同时给"的冲突，
        // 官方没那个冲突，因为它没那个槽。
        Program.Check("官方 AccessibilityHidden 只是 AccessibilityView(Raw) 的简写、不是新槽",
            offExt.Contains(
                "public static T AccessibilityHidden<T>(this T el) where T : Element =>",
                StringComparison.Ordinal) &&
            offExt.Contains(
                "new AccessibilityModifiers { AccessibilityView = Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw }",
                StringComparison.Ordinal) &&
            !offElem.Contains("AccessibilityHidden", StringComparison.Ordinal),
            "官方那边改了：要么它也成了独立字段（那我们要跟着开槽并处理冲突），要么这条简写出入过 Dsl");

        // ── ② 十条工厂逐条对上官方的值 / 键 ────────────────────────────
        var keys = new[]
        {
            "public static TextBlockElement Heading(string content) =>",
            "public static TextBlockElement SubHeading(string content) =>",
            "public static TextBlockElement Caption(string content) =>",
            "ApplyStyle(\"TitleTextBlockStyle\")",
            "ApplyStyle(\"SubtitleTextBlockStyle\")",
            "ApplyStyle(\"BodyTextBlockStyle\")",
            "ApplyStyle(\"BodyStrongTextBlockStyle\")",
            "ApplyStyle(\"BodyLargeTextBlockStyle\")",
            "ApplyStyle(\"TitleLargeTextBlockStyle\")",
            "ApplyStyle(\"DisplayTextBlockStyle\")",
        };
        Program.Check("十条斜坡工厂逐条在位（名字 + 官方键）",
            keys.All(factories.Contains),
            Joined(factories, keys));

        Program.Check("Heading = 28 + 700 + Level1（与官方 Dsl.cs 同值）",
            factories.Contains(".FontSize(28)", StringComparison.Ordinal) &&
            factories.Contains("new Windows.UI.Text.FontWeight(700)", StringComparison.Ordinal) &&
            factories.Contains("AutomationHeadingLevel.Level1", StringComparison.Ordinal));

        Program.Check("SubHeading = 20 + 600 + Level2（与官方 Dsl.cs 同值）",
            factories.Contains(".FontSize(20)", StringComparison.Ordinal) &&
            factories.Contains("new Windows.UI.Text.FontWeight(600)", StringComparison.Ordinal) &&
            factories.Contains("AutomationHeadingLevel.Level2", StringComparison.Ordinal));

        Program.Check("Caption = 12（官方那条不碰样式键，写的是字面量）",
            factories.Contains(
                "public static TextBlockElement Caption(string content) =>\n" +
                "        TextBlock(content).FontSize(12);", StringComparison.Ordinal));

        // 反向哨兵：这一族最容易退回"先给裸记录让调用点编过"，那就又是名字-only。
        var bare = RampFactoriesThatAreBare(factories);
        Program.Check("十条工厂里没有一条还是裸 new(content)（名字-only 到此为止不许复发）",
            bare.Count == 0,
            bare.Count == 0 ? null : "还是裸的：" + string.Join("、", bare));

        // ── ③ 两条新槽 + 合并语义 ──────────────────────────────────────
        Program.Check("ElementModifiers 有 HeadingLevel 槽（AutomationHeadingLevel?，名字照官方不加前缀）",
            modifiers.Contains("public AutomationHeadingLevel? HeadingLevel { get; init; }", StringComparison.Ordinal));
        Program.Check("ElementModifiers 有 AutomationLandmarkType 槽",
            modifiers.Contains("public AutomationLandmarkType? AutomationLandmarkType { get; init; }",
                StringComparison.Ordinal));
        Program.Check("两条槽都进 Merge（other.X ?? X：后写覆盖前写的官方语义）",
            modifiers.Contains("HeadingLevel = other.HeadingLevel ?? HeadingLevel,", StringComparison.Ordinal) &&
            modifiers.Contains(
                "AutomationLandmarkType = other.AutomationLandmarkType ?? AutomationLandmarkType,",
                StringComparison.Ordinal));

        // ── ④ 两条 fluent：名字与参数名照官方 ──────────────────────────
        Program.Check(".HeadingLevel<T>(… AutomationHeadingLevel level) 在位且写进槽",
            extInput.Contains(
                "public static T HeadingLevel<T>(this T el, AutomationHeadingLevel level) where T : Element =>",
                StringComparison.Ordinal) &&
            extInput.Contains("m with { HeadingLevel = level }", StringComparison.Ordinal));
        Program.Check(".Landmark<T>(… AutomationLandmarkType type) 在位且写进槽",
            extInput.Contains(
                "public static T Landmark<T>(this T el, AutomationLandmarkType type) where T : Element =>",
                StringComparison.Ordinal) &&
            extInput.Contains("m with { AutomationLandmarkType = type }", StringComparison.Ordinal));

        // ── ⑤ reconcile 末端的双臂，以及"走在 null 早退之前"这个次序 ────
        Program.Check("标题/地标两条臂都写也都清",
            reconciler.Contains("AutomationProperties.SetHeadingLevel(native, headingLevel)", StringComparison.Ordinal) &&
            reconciler.Contains("native.ClearValue(AutomationProperties.HeadingLevelProperty)", StringComparison.Ordinal) &&
            reconciler.Contains("AutomationProperties.SetLandmarkType(native, landmarkType)", StringComparison.Ordinal) &&
            reconciler.Contains("native.ClearValue(AutomationProperties.LandmarkTypeProperty)", StringComparison.Ordinal));

        var callAt = reconciler.IndexOf(
            "ApplyHeadingAndLandmark(native, oldModifiers, modifiers);", StringComparison.Ordinal);
        var guardAt = reconciler.IndexOf(
            "if (modifiers is null || native is not FrameworkElement framework)", StringComparison.Ordinal);
        Program.Check("次序哨兵：地标/标题那条调用走在「modifiers is null 就早退」之前（官方把空包规范化成 new()，见 Update.cs:267）",
            callAt >= 0 && guardAt >= 0 && callAt < guardAt,
            $"调用点 {callAt}，早退点 {guardAt}");

        // ── ⑥ AutomationProperties 那一族整体改成官方双臂（写 + 移除即清）──
        Program.Check("ApplyAutomation 收上一轮 modifiers（判「该不该清」必须要它）",
            applier.Contains(
                "private static void ApplyAutomation(\n" +
                "        UIElement native,\n" +
                "        ElementModifiers mods,\n" +
                "        ElementModifiers? oldModifiers)", StringComparison.Ordinal));
        // 五条字符串臂 + 七条值类型臂。7 这个数是 2026-10-18 引用边那一族带进来的：
        // IsRequiredForForm 与 TabFocusNavigation 也走同一对臂（见 AccessibilityRefTests），
        // 别再把它当"五条"的老基线。
        Program.Check("五条字符串臂 + 七条值类型臂（HelpText/FullDescription/ItemStatus/ItemType/AcceleratorKey + Level/PositionInSet/SizeOfSet/LiveSetting/AccessibilityView/IsRequiredForForm/TabFocusNavigation）",
            Count(applier, "TextArm(native,") == 5 && Count(applier, "StructArm(native,") == 7,
            $"TextArm {Count(applier, "TextArm(native,")}，StructArm {Count(applier, "StructArm(native,")}");
        Program.Check("两条辅助臂各自都带 ClearValue（没有清路＝只做了一半）",
            Count(applier, "native.ClearValue(property);") == 2,
            $"ClearValue {Count(applier, "native.ClearValue(property);")} 处");

        // 我们这一侧的 .AccessibilityHidden()：必须只是那条视图臂的简写。
        // 判"落回 Raw"而不是判"名字存在"——名字存在而另开一个 bool 字段，
        // 上面那条反查哨兵（⑦）会因为它不是 modifiers 里的槽而照样绿，
        // 界面上却是两条路各写各的。
        //
        // 那个可选的全名前缀是被 2026-10-20 那批"官方同名别名"逼出来的：
        // ElementExtensions 里新增了 <c>AccessibilityView&lt;T&gt;(this T, AccessibilityView)</c>
        // 之后，方法名把同名枚举遮掉（同声明空间，CS0119），这一处只能写全名。
        // 全名与简名是同一个类型，不是"另开一条臂"——所以这里放的只是拼法，
        // 判据（必须走 AutomationAccessibilityView 那个委托）一个字没松。
        Program.Check("我们的 AccessibilityHidden 落回 AccessibilityView(Raw) 那一条臂",
            Regex.IsMatch(
                extInput,
                @"public static T AccessibilityHidden<T>\(this T el\)\s*where T : Element =>\s*" +
                @"AutomationAccessibilityView\(el, (?:Windows\.UI\.Xaml\.Automation\.Peers\.)?AccessibilityView\.Raw\);"),
            "要么没给（迁移语料里 Icon(…).AccessibilityHidden() 会 CS1061），" +
            "要么写法改了却不再走那条臂（两条路各写各的）");

        Program.Check("这个简写没有另开槽、也没有第二处写入点",
            !modifiers.Contains("AccessibilityHidden", StringComparison.Ordinal) &&
            !applier.Contains("AccessibilityHidden", StringComparison.Ordinal) &&
            !reconciler.Contains("AccessibilityHidden", StringComparison.Ordinal),
            "出现了独立的 AccessibilityHidden 槽或写入点：与官方形状不符，" +
            "且要处理它与 .AccessibilityView(...) 同时给出时的优先级");

        // ── ⑦ 反查哨兵：声明了的槽必须有消费点 ─────────────────────────
        // 这条是本组存在的理由：旧账里"工厂是裸的""槽没接线"都没人拦，
        // 判据只数"我们有没有这个名字"，于是名字-only 的假闭环能一路绿。
        var orphans = UnwiredAutomationSlots(modifiers, applier + "\n" + reconciler);
        Program.Check("每一条无障碍槽都在 reconcile/applier 里有写或清的落点（声明了没接线＝当场红）",
            orphans.Count == 0,
            orphans.Count == 0 ? null : "没接线的槽：" + string.Join("、", orphans));
    }

    /// <summary>十条斜坡工厂里仍是 =&gt; new(content); 的名字。</summary>
    private static List<string> RampFactoriesThatAreBare(string factories)
    {
        var names = new[]
        {
            "Body", "BodyLarge", "BodyStrong", "Caption", "Display",
            "Heading", "SubHeading", "Subtitle", "Title", "TitleLarge",
        };
        var bare = new List<string>();
        foreach (var name in names)
        {
            if (Regex.IsMatch(
                    factories,
                    @"public static TextBlockElement " + name + @"\(string content\) => new\(content\);"))
            {
                bare.Add(name);
            }
        }

        return bare;
    }

    /// <summary>
    /// 从 <c>ElementModifiers</c> 的无障碍段现读槽名，逐个查它在消费端有没有落点。
    /// 只认这一段的槽（其余族有各自的哨兵），免得把整张表拖进来变成噪声。
    /// </summary>
    private static List<string> UnwiredAutomationSlots(string modifiers, string consumers)
    {
        var slot = new Regex(
            @"public (?:int\?|string\?|AutomationLiveSetting\?|AccessibilityView\?|" +
            @"AutomationHeadingLevel\?|AutomationLandmarkType\?) (Automation\w+|HeadingLevel) \{ get; init; \}",
            RegexOptions.Compiled);
        var orphans = new List<string>();
        foreach (Match m in slot.Matches(modifiers))
        {
            var name = m.Groups[1].Value;
            if (!IsWired(name, consumers))
            {
                orphans.Add(name);
            }
        }

        return orphans;
    }

    /// <summary>
    /// 槽名与臂的对应：消费端写的是 <c>AutomationProperties.SetXxx</c> / <c>XxxProperty</c>，
    /// 名字未必带 <c>Automation</c> 前缀（<c>AutomationLevel</c> → <c>SetLevel</c>），
    /// 所以判"接没接线"看这一族的臂在不在，而不是死磕整串。
    /// </summary>
    private static bool IsWired(string slotName, string consumers)
    {
        if (Regex.IsMatch(consumers, @"\b(?:mods|modifiers)\." + slotName + @"\b"))
        {
            return true;
        }

        var tail = slotName.StartsWith("Automation", StringComparison.Ordinal)
            ? slotName.Substring("Automation".Length)
            : slotName;
        return Regex.IsMatch(consumers, @"Set" + tail + @"\(") ||
               Regex.IsMatch(consumers, tail + "Property");
    }

    private static int Count(string text, string needle)
    {
        var count = 0;
        var at = 0;
        while ((at = text.IndexOf(needle, at, StringComparison.Ordinal)) >= 0)
        {
            count++;
            at += needle.Length;
        }

        return count;
    }

    private static string Joined(string text, IEnumerable<string> needles)
    {
        var absent = needles.Where(n => !text.Contains(n, StringComparison.Ordinal)).ToList();
        return absent.Count == 0
            ? null!
            : string.Join("；", absent.Select(n => $"缺原文 `{n.Trim()}`"));
    }

    private static string Read(string root, params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { root }.Concat(parts).ToArray()))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string? _root;

    private static string? RepoRoot()
    {
        if (_root is not null)
        {
            return _root;
        }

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

    /// <summary>官方克隆：本仓库的兄弟目录，与 tools/parity/*.sh 和探针工程同一约定。</summary>
    private static string? OfficialRoot()
    {
        for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
        {
            var up = dir.Parent;
            if (up is not null &&
                Directory.Exists(Path.Combine(up.FullName, "microsoft-ui-reactor", "src", "Reactor")))
            {
                return Path.Combine(up.FullName, "microsoft-ui-reactor");
            }
        }

        return null;
    }
}
