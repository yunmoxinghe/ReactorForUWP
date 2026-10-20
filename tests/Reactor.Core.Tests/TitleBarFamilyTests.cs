using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Reactor.Core.Tests;

/// <summary>
/// 应用顶栏这一族（W3.1）：<c>TitleBarElement</c> 记录、<c>TitleBar(…)</c> 工厂、
/// 十二条 fluent、<c>TitleBarHandler</c> 的落点与注册，以及"接不到的一律不许声明"那一半。
/// </summary>
/// <remarks>
/// <para>
/// <b>这一族的假闭环有三种，本组三种都判。</b>
/// ① 记录留着、handler 不存在——官方示例里 <c>TitleBar("x").Subtitle("y")</c> 编得过，
/// 一渲染就 <c>NotSupportedException</c>（<c>Reconciler.cs:143-147</c>）。本批之前就是这个形状：
/// 全仓 <c>TitleBarElement</c> 在 <c>Internal/</c> 里零命中。所以 D 段判"声明即注册"。
/// ② handler 挂着、成员读都没读就写进控件——编译与探针都不响。所以 F 段逐个成员钉"方法体里那句落点"。
/// ③ 把做不到的也声明出来顶数——探针因此少报几个缺口，名义面看着更像对齐了。
/// 所以 G 段判"我们的源码里不许出现 <c>NoIcon</c> / <c>AutoRefreshDragRegions</c> /
/// <c>SuppressIcon</c> 的声明，也不许出现参数类型是 <c>TitleBar</c> 控件的那条 <c>Set</c>"
/// （<c>Set</c> 本批改了口径：给的是 <c>Action&lt;Grid&gt;</c>，见 <see cref="ForbiddenShapes"/>）。
/// 口径是用户 2026-10-20 定的那句：「能接 CoreWindow 的接，不能接的就原地保错」。
/// </para>
/// <para>
/// <b>预言现读官方克隆</b>（同 <see cref="WindowHostTests"/> / <see cref="HeaderFluentTests"/>）：
/// 记录成员面取自 <c>src/Reactor/Core/Element.cs</c> 的 <c>record TitleBarElement</c> 那一段，
/// fluent 面取自 <c>src/Reactor/Elements/ElementExtensions.cs</c> 里接收者为
/// <c>this TitleBarElement</c> 的那些行。取不到官方文件直接判红，不静默跳过。
/// </para>
/// <para>
/// <b>一处做不到的对照，明说。</b>官方那套模板尺寸（32 / 48 / 40 / 2 / 48 / 16 / 8 / 16）
/// 在 <c>microsoft-ui-xaml</c> 仓库里，而那个克隆是 sparse 签出——
/// <c>controls/dev/TitleBar/</c> 只存在于 git 对象里，工作树没有文件（本组取证时
/// <c>ls</c> 直接报 No such file）。所以 E 段这些数字是<b>抄录下来钉死的字面量</b>
/// （出处连行号一起写在这里：<c>TitleBar_themeresources.xaml:77-94</c>、
/// 字形 <c>:112</c>/<c>:182</c>），<b>不是</b>每次跑都现读的外部预言：
/// 官方哪天改了这些数，本组不会自动红。这是这组的已知边界，已记进 <c>docs/parity/api-gap.md</c> §24。
/// </para>
/// <para>
/// 判据一律跑在<b>剥掉注释</b>的代码文本上（<see cref="StripCode"/>），变异只在内存里做、
/// 源码一个字不动（坑 5"变异不落盘"、坑 14"needle 在注释里出现过"）。
/// </para>
/// </remarks>
internal static class TitleBarFamilyTests
{
    /// <summary>官方记录里 public 的 init 属性名（现读，<c>Title</c> 是位置参数，另算）。</summary>
    /// <remarks>
    /// 类型组这里<b>不能</b>写成"必须以 <c>?</c> 结尾"——那三条 <c>bool</c> 成员（可判据的
    /// 主角）会被整条漏掉，然后"读到 14 条"的下限闸自己先红，红的还是错的地方。
    /// </remarks>
    private static readonly Regex OfficialInitProperty = new(
        @"public (?<type>[\w\.<>\?\[\]]+) (?<name>\w+) \{ get; init; \}",
        RegexOptions.Compiled);

    /// <summary>我们记录的位置参数：<c>类型 名字</c> 或 <c>类型 名字 = 默认值</c>，一行一个。</summary>
    private static readonly Regex OurRecordParameter = new(
        @"^\s*[\w\.<>\?\[\]]+ (?<name>\w+)(?:\s*=\s*(?<def>[^,]*))?,?\s*$",
        RegexOptions.Compiled | RegexOptions.Multiline);

    /// <summary>fluent 声明行：接收者是 TitleBarElement 的那些 <c>public static TitleBarElement X(</c>。</summary>
    private static readonly Regex TitleBarFluent = new(
        @"public static TitleBarElement (?<name>\w+)(?:<(?<gen>\w+)>)?\(",
        RegexOptions.Compiled);

    /// <summary>官方有、我们【刻意不声明】的那三条记录成员。</summary>
    private static readonly string[] UndeclaredRecordMembers =
    {
        "AutoRefreshDragRegions", "SuppressIcon",
    };

    /// <summary>官方有、我们【刻意不声明】的那两条 fluent（<c>Set</c> 不在其列，见下）。</summary>
    /// <remarks>
    /// <c>Set</c> 本批出列了：它现在<b>是给了的</b>，只是参数类型换成 <c>Action&lt;Grid&gt;</c>
    /// （handler 挂的是自搭的那行 Grid，与 <c>TabViewElement</c> 同形），声明在
    /// <c>Elements/ElementSetExtensions.cs</c> 而不是顶栏那个 partial 文件里——所以下面
    /// <c>ourFluent</c> 把两个文件并起来读，名字级等式才仍然成立。
    /// "给的这条参数类型对不对"不在这里判，由 <c>SetContractTests</c> 按 handler 基类实参反查。
    /// 这个文件并进来的代价是 <c>TitleBarFluent</c> 只吃接收者为 TitleBarElement 的行，
    /// 别的元素一条也进不来（本库其余 <c>Set</c> 重载的接收者是各自元素类型）。
    /// </remarks>
    private static readonly string[] UndeclaredFluentNames =
    {
        "NoIcon", "AutoRefreshDragRegions",
    };

    /// <summary>
    /// 官方模板的数与字形（抄录，出处见类注释；<b>不是</b>每次现读——这一条是这组的边界）。
    /// </summary>
    private static readonly (string Needle, string Where)[] OfficialMetrics =
    {
        ("private const double CompactHeight = 32;", "TitleBar_themeresources.xaml:77 TitleBarCompactHeight=32"),
        ("private const double ExpandedHeight = 48;", "TitleBar_themeresources.xaml:78 TitleBarExpandedHeight=48"),
        ("private const double LeftPaddingWidth = 2;", "TitleBar_themeresources.xaml:81 TitleBarLeftPaddingWidth=2"),
        ("private const double RightPaddingWidth = 0;", "TitleBar_themeresources.xaml:82 TitleBarRightPaddingWidth=0"),
        ("private const double MinDragRegionWidth = 48;", "TitleBar_themeresources.xaml:85 TitleBarMinDragRegionWidth=48"),
        ("private const double ButtonWidth = 40;", "TitleBar_themeresources.xaml:79/80 两个按钮宽都是 40"),
        ("private const double IconMaxSize = 16;", "TitleBar_themeresources.xaml:88/89 IconMax=16×16"),
        ("private const string BackButtonGlyph = \"\\uE72B\";", "TitleBar_themeresources.xaml:112 Content=&amp;#xE72B;"),
        ("private const string PaneToggleGlyph = \"\\uE700\";", "TitleBar_themeresources.xaml:182 Content=&amp;#xE700;"),
        ("MakeCaptionText(marginRight: 8)", "TitleBar_themeresources.xaml:93 TitleBarTitleMargin=0,0,8,0"),
        ("MakeCaptionText(marginRight: 16)", "TitleBar_themeresources.xaml:94 TitleBarSubtitleMargin=0,0,16,0"),
        ("Margin = new Thickness(0, 0, 16, 0),", "TitleBar_themeresources.xaml:92 TitleBarIconMargin=0,0,16,0"),
        ("Margin = new Thickness(2),", "TitleBar_themeresources.xaml:113/183 两个按钮 Margin=2"),
        ("FontSize = 16,", "TitleBar_themeresources.xaml:106/176 两个按钮 FontSize=16"),
    };

    /// <summary>我们声明的每个成员 → handler 方法体里那句真落点（F 段的钉）。</summary>
    private static readonly (string Member, string[] Needles)[] LandingPoints =
    {
        ("Title", new[]
        {
            "ApplyWindowTitle(element.Title, parts)",
            "parts.TitleText.Text = element.Title",
        }),
        ("Subtitle", new[] { "parts.SubtitleText.Text = element.Subtitle" }),
        ("IsBackButtonVisible", new[]
        {
            "parts.BackButton.Visibility = element.IsBackButtonVisible ? Visibility.Visible : Visibility.Collapsed;",
        }),
        ("IsBackButtonEnabled", new[] { "parts.BackButton.IsEnabled = element.IsBackButtonEnabled;" }),
        ("IsPaneToggleButtonVisible", new[] { "element.IsPaneToggleButtonVisible ? Visibility.Visible : Visibility.Collapsed;" }),
        ("OnBackRequested", new[] { "reconciler.RebindButtonClick(parts.BackButton, element.OnBackRequested);" }),
        ("OnPaneToggleRequested", new[] { "reconciler.RebindButtonClick(parts.PaneToggleButton, element.OnPaneToggleRequested);" }),
        ("Content", new[]
        {
            "slot == SlotKind.Content ? element.Content : element.RightHeader",
            "parts.Layout.Height = element.Content is not null || element.RightHeader is not null",
        }),
        ("RightHeader", new[] { "ApplySlot(reconciler, parts.RightHeaderHost, parts, SlotKind.RightHeader" }),
        ("Icon", new[] { "new Microsoft.UI.Reactor.Core.IconElement(element.Icon)" }),
        ("HeightOption", new[]
        {
            "root.Height = element.HeightOption == WindowTitleBarHeight.Tall ? ExpandedHeight : double.NaN;",
        }),
        ("PreferredTheme", new[]
        {
            "ReactorApplication.TitleBarElementMounted(root, element.PreferredTheme);",
            "ReactorApplication.TitleBarElementUpdated(control, newElement.PreferredTheme);",
        }),
    };

    public static void Run()
    {
        Program.Section("应用顶栏族 W3.1 / 接上的钉落点与注册，接不到的钉【不许声明】");

        var root = RepoRoot();
        var official = OfficialRoot();
        if (root is null || official is null)
        {
            Program.Check("仓库根与官方克隆都在位（本组判据的前提）", false,
                root is null ? "没找到同时含 Reactor.uwp 与 tests 的目录"
                             : "没找到兄弟目录 microsoft-ui-reactor——没有外部预言不许给这组打绿");
            return;
        }

        var elements = Path.Combine(root, "Reactor.uwp", "Elements");
        var ourRecordPath = Path.Combine(elements, "Elements.cs");
        var ourFluentPath = Path.Combine(elements, "ElementExtensions.TitleBar.cs");
        var ourSetPath = Path.Combine(elements, "ElementSetExtensions.cs");
        var ourFactoryPath = Path.Combine(elements, "Factories.cs");
        var ourHandlerPath = Path.Combine(root, "Reactor.uwp", "Internal", "Handlers.TitleBar.cs");
        var ourRegistryPath = Path.Combine(root, "Reactor.uwp", "Internal", "ElementHandler.cs");
        var ourApplicationPath = Path.Combine(root, "Reactor.uwp", "Hosting", "ReactorApplication.cs");
        var ourHostPath = Path.Combine(root, "Reactor.uwp", "Hosting", "ReactorHost.cs");

        var ourRecord = Code(ourRecordPath);
        // 顶栏 fluent 现在分布在两个文件里：声明式那 12 条在 ElementExtensions.TitleBar.cs，
        // 命令式逃生阀 Set 在 ElementSetExtensions.cs（一族一个文件，与官方
        // ElementExtensions.cs 把 Set 混在 fluent 里不一样）。名字级等式要吃得下 Set，
        // 所以这里并起来读——判据按语义走，不是按文件边界走。
        var ourFluent = Code(ourFluentPath) + "\n\n" + Code(ourSetPath);
        var handler = Code(ourHandlerPath);
        var registry = Code(ourRegistryPath);
        var application = Code(ourApplicationPath);
        var host = Code(ourHostPath);

        var officialElement = Path.Combine(official, "src", "Reactor", "Core", "Element.cs");
        var officialExtensions = Path.Combine(official, "src", "Reactor", "Elements", "ElementExtensions.cs");
        if (!File.Exists(officialElement) || !File.Exists(officialExtensions))
        {
            Program.Check("官方 Element.cs / ElementExtensions.cs 读得到", false,
                $"缺 {officialElement} 或 {officialExtensions}");
            return;
        }

        var officialElementCode = Code(officialElement);
        var officialExtensionsCode = Code(officialExtensions);

        // ── ① 记录成员面：现读官方 ↔ 我们，逐条比 ──────────────────
        var officialRecordBody = SliceBalance(officialElementCode,
            "public partial record TitleBarElement(", "}");
        var oursRecordBody = SliceBalance(ourRecord, "public sealed record TitleBarElement(", ") : Element");

        Program.Check("两侧的记录体都抽得出来（抽法失灵时下面每条都会假绿）",
            officialRecordBody.Length > 200 && oursRecordBody.Length > 100,
            $"官方 {officialRecordBody.Length} 字 / 我们 {oursRecordBody.Length} 字");

        var officialMembers = OfficialInitProperty.Matches(officialRecordBody)
            .Select(m => m.Groups["name"].Value).ToHashSet(StringComparer.Ordinal);
        officialMembers.Add("Title");   // 位置参数，官方在 record 头上：TitleBarElement(string Title)

        var oursMembers = OurRecordParameter.Matches(oursRecordBody)
            .Select(m => m.Groups["name"].Value)
            .Where(n => n.Length > 0)
            .ToHashSet(StringComparer.Ordinal);

        Program.Check($"官方记录成员现读到 {officialMembers.Count} 条（下限闸：少于 14 条就是抽法坏了）",
            officialMembers.Count >= 14,
            $"实际 {officialMembers.Count}：{string.Join(",", SortedNames(officialMembers))}");

        Program.Check($"我们声明了 {oursMembers.Count} 条成员",
            oursMembers.Count == 12,
            $"期望 12（官方 14 减去刻意不声明的 2），实际 {oursMembers.Count}：{string.Join(",", SortedNames(oursMembers))}");

        var invented = oursMembers.Where(n => !officialMembers.Contains(n)).ToArray();
        Program.Check("我们不自造成员（每条都在官方名单里）",
            invented.Length == 0,
            $"自造了：{string.Join(",", invented)}");

        var expectedDeclared = officialMembers
            .Where(n => !UndeclaredRecordMembers.Contains(n))
            .ToHashSet(StringComparer.Ordinal);
        Program.Check("该接的一条不少：我们的成员集 = 官方 − 刻意不声明的那两条",
            expectedDeclared.SetEquals(oursMembers),
            $"差集：缺 {string.Join(",", SortedNames(expectedDeclared.Except(oursMembers)))}；" +
            $"多 {string.Join(",", SortedNames(oursMembers.Except(expectedDeclared)))}");

        // 空气对照：官方的两条缺席名单必须真在官方文本里（否则"减掉两条"是减了个不存在的名字）。
        Program.Check("被减掉的那两条官方确实有（否则上面那条等式是空转）",
            UndeclaredRecordMembers.All(n => officialRecordBody.Contains(n, StringComparison.Ordinal)) &&
            !UndeclaredRecordMembers.Any(n => oursRecordBody.Contains(n, StringComparison.Ordinal)),
            string.Join("；", UndeclaredRecordMembers
                .Where(n => !officialRecordBody.Contains(n, StringComparison.Ordinal))
                .Select(n => $"官方文本里找不到 {n}")));

        // ── ② 默认值：官方三条 bool 全无初始化 ⇒ 全是 false，我们也必须 false ──
        var officialBoolsWithDefault = Regex.Matches(officialRecordBody,
                @"public bool (?<name>\w+) \{ get; init; \}\s*= ")
            .Cast<Match>().Select(m => m.Groups["name"].Value).ToArray();
        Program.Check("官方那几条 bool 没有初始化子句（默认值就是 C# 的 false）",
            officialBoolsWithDefault.Length == 0,
            $"带初始化的：{string.Join(",", officialBoolsWithDefault)}");

        var ourDefaults = OurRecordParameter.Matches(oursRecordBody)
            .Cast<Match>()
            .Where(m => m.Groups["def"].Success)
            .ToDictionary(m => m.Groups["name"].Value, m => m.Groups["def"].Value.Trim(), StringComparer.Ordinal);

        foreach (var (name, want) in new[]
                 {
                     ("IsBackButtonEnabled", "false"),
                     ("IsBackButtonVisible", "false"),
                     ("IsPaneToggleButtonVisible", "false"),
                 })
        {
            ourDefaults.TryGetValue(name, out var got);
            Program.Check($"裸顶栏不冒按钮：{name} 的默认值是 {want}",
                string.Equals(got, want, StringComparison.Ordinal),
                $"实际 {got ?? "（没写默认值）"}——写成 true 就会出现" +
                "\"官方 TitleBar(\\\"x\\\") 两个按钮都不见、我们的少一个\"这种一眼看得出的差");
        }

        Program.Check("Title 是必填位置参数（官方也是：TitleBarElement(string Title)）",
            !ourDefaults.ContainsKey("Title") &&
            oursRecordBody.Contains("string Title,", StringComparison.Ordinal),
            "Title 一旦有默认值，官方那句 TitleBar(\"x\") 与 new TitleBarElement() 就都合法，参数不再必填");

        // ── ③ fluent 面：现读官方接收者为 TitleBarElement 的那些行 ──
        var officialFluent = TitleBarFluent.Matches(officialExtensionsCode)
            .Cast<Match>()
            .Select(m => m.Groups["name"].Value)
            .ToArray();
        var ourFluentNames = TitleBarFluent.Matches(ourFluent)
            .Cast<Match>()
            .Select(m => m.Groups["name"].Value)
            .ToArray();

        Program.Check($"官方 fluent 现读到 {officialFluent.Length} 条声明行（闸：少于 15 条就是抽法坏了）",
            officialFluent.Length >= 15,
            $"实际 {officialFluent.Length}：{string.Join(",", SortedNames(officialFluent))}");

        var expectedFluent = officialFluent.Where(n => !UndeclaredFluentNames.Contains(n)).ToArray();
        Program.Check("fluent 一条不多一条不少：我们的声明行 = 官方 − 刻意不声明的两条",
            expectedFluent.OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(
                ourFluentNames.OrderBy(n => n, StringComparer.Ordinal)),
            $"期望 {expectedFluent.Length} 条（{string.Join(",", SortedNames(expectedFluent))}），" +
            $"实际 {ourFluentNames.Length} 条（{string.Join(",", SortedNames(ourFluentNames))}）");

        // 名字对上不等于那条就是同一条：官方那条 Set 吃的是 WinUI 的 TitleBar 控件，
        // 我们这边没有那个类型（编译期解析不到），所以给的是 handler 实际挂的那只自组 Grid。
        // 这里钉的是"给的这条参数类型是 Grid 而不是别的"——逐元素反查归 SetContractTests，
        // 但那条只看注册表，说不出"顶栏这条是刻意偏离"这件事。
        var setTitle = Regex.Match(
            ourFluent, @"static TitleBarElement Set\(this TitleBarElement el,\s*Action<([^>]+)>");
        Program.Check("给的是 Set(Action<Grid>)：与 TitleBarHandler 挂的那只自组 Grid 同源",
            setTitle.Success && setTitle.Groups[1].Value.EndsWith("Grid", StringComparison.Ordinal),
            "参数类型不是 Grid = 要么承诺了 UWP 不存在的 TitleBar 控件类型，要么和 handler 挂的控件对不上号");

        Program.Check("WithNavigation 那条是泛型接收者 + 三条赋值（照官方 :2150-2158 的形状）",
            ourFluent.Contains("public static TitleBarElement WithNavigation<TRoute>(") &&
            ourFluent.Contains("IsBackButtonVisible = nav.CanGoBack,") &&
            ourFluent.Contains("IsBackButtonEnabled = nav.CanGoBack,") &&
            ourFluent.Contains("OnBackRequested = () => nav.GoBack(),"),
            "官方不是\"有回调就可点\"，而是\"能返回才可点\"——写成 IsBackButtonEnabled = OnBackRequested != null 是改判据");

        // ── ④ 工厂 ────────────────────────────────────────────────
        var factory = Code(ourFactoryPath);
        Program.Check("工厂 TitleBar(title) 直接造记录（官方 Dsl 同形：不是壳、不是 with）",
            Regex.IsMatch(factory, @"public static TitleBarElement TitleBar\(\s*string title\s*\)\s*=>\s*new\(title\);"),
            "工厂一旦改成 new(...) { 某个默认值 = ... }，裸顶栏的按钮可见性就不再等于官方");

        // ── ⑤ 官方模板的数与字形（抄录钉死，见类注释那条边界） ────
        var missingMetrics = OfficialMetrics
            .Where(m => !handler.Contains(m.Needle, StringComparison.Ordinal))
            .Select(m => $"{m.Needle}（{m.Where}）")
            .ToArray();
        Program.Check($"顶栏的 {OfficialMetrics.Length} 个数与字形逐条对得上抄录表",
            missingMetrics.Length == 0,
            string.Join("；", missingMetrics));

        Program.Check("列数：我们建 10 列，前提是官方记录体里确实没有 LeftHeader（那条前提一旦变了这条要跟着改）",
            handler.Contains("public const int Count = 10;", StringComparison.Ordinal) &&
            !officialRecordBody.Contains("LeftHeader", StringComparison.Ordinal),
            "Column.Count 是 ColumnSpan 与循环建列的唯一依据，改它等于改模板；" +
            "官方模板另有 LeftHeader 两列，只在元素记录没有对应成员时才可以整个不建（现读：Element.cs:5117-5345 无 LeftHeader）");

        // ── ⑥ 声明即接线：每个成员都要在方法体里被读走 ────────────
        var unwired = new List<string>();
        foreach (var (member, needles) in LandingPoints)
        {
            var absent = needles.Where(n => !handler.Contains(n, StringComparison.Ordinal)).ToArray();
            if (absent.Length > 0)
                unwired.Add($"{member} ← 缺 {string.Join(" / ", absent)}");
        }

        Program.Check($"我们声明的 {LandingPoints.Length} 条成员全部有真落点（记录声明 ≠ 控件写到位）",
            unwired.Count == 0,
            string.Join("；", unwired));

        // UpdateHeight 那条最容易漏：官方是"三个内容槽全空 → 32，任一有内容 → 48"，
        // 与 HeightOption 无关（TitleBar.cpp:437）。少写它就出现"裸顶栏 48 高"。
        Program.Check("内层高度按\"槽有没有内容\"判，不是按 HeightOption 判",
            handler.Contains("parts.Layout.Height = element.Content is not null || element.RightHeader is not null",
                StringComparison.Ordinal),
            "官方 TitleBar.cpp:437 的判据是 Content/LeftHeader/RightHeader 三者全空才 32");

        Program.Check("图标按 record 值相等比较（比引用就会每帧重建、图标闪）",
            handler.Contains("if (oldElement.Icon != newElement.Icon)", StringComparison.Ordinal));

        // ── ⑦ 不许声明：接不到的那一半不许在源码里出现声明形状 ────
        var scannedLib = Directory
            .EnumerateFiles(Path.Combine(root, "Reactor.uwp"), "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") &&
                        !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                        !p.Contains("MigrationBridge", StringComparison.Ordinal))
            .ToDictionary(Code);

        var declaredAnyway = scannedLib
            .Where(kv => DeclaresForbidden(kv.Value))
            .Select(kv => $"{Path.GetFileName(kv.Key)}：{string.Join(",", SortedNames(FoundForbidden(kv.Value)))}")
            .ToArray();
        Program.Check($"本库源码里不许出现 {ForbiddenShapes.Length} 类「接不到」的声明形状",
            declaredAnyway.Length == 0,
            string.Join("；", declaredAnyway));

        Program.Check("正向对照：这些形状在官方源码里确实能按同一抽法读到（抽法不是恒真、也不是空表）",
            FoundForbidden(officialElementCode + officialExtensionsCode).Count >= 4,
            $"官方侧只读到 {FoundForbidden(officialElementCode + officialExtensionsCode).Count} 类");

        // 平台的非客户区机器也不许出现"我们有落点"的假象。
        Program.Check("UWP 侧不许出现 InputNonClientPointerSource / Window.SetTitleBar(整行) 那种 WinUI3 落点",
            !handler.Contains("InputNonClientPointerSource", StringComparison.Ordinal) &&
            !handler.Contains("AppWindow", StringComparison.Ordinal) &&
            !application.Contains("InputNonClientPointerSource", StringComparison.Ordinal));

        // ── ⑧ 注册：handler 必须挂进登记表（否则声明齐了也是运行时抛） ──
        var builtins = BodyOf(registry, "public static void RegisterBuiltIns()");
        Program.Check("TitleBarHandler 已注册进 RegisterBuiltIns 的方法体（不是只写在注释里）",
            builtins.Contains("Register<TitleBarElement, TitleBarHandler>();", StringComparison.Ordinal),
            "没注册时官方示例编得过、一渲染就 NotSupportedException(Reconciler.cs:143-147)");

        Program.Check("注册行只有一条（两条 = 后一条静默失效，登记表是先命中者胜）",
            Regex.Matches(builtins, @"Register<TitleBarElement,").Count == 1,
            "ElementHandlerRegistry 的登记口径是先命中者胜，重复登记不会响，只会让第二条白写");

        // ── ⑨ 槽位配对：Unmount 里不许抹掉 ExtraSlotsOf 要用的那三对 ──
        var unmountBody = BodyOf(handler, "protected override void Unmount(");
        Program.Check("Unmount 的方法体里不许 Registry.Remove / 不许把槽位配对写成 null",
            PairingKept(unmountBody),
            "调用顺序是 UnmountTree(:1045) → handler.Unmount(:1135) → ExtraSlotsOf(:1081)：" +
            "在这里抹配对，紧接着那次递归就只能报空，三个槽里的子树全不回收");

        // 三个槽都必须在问答里报出来——少报一个就是那一路子树永不回收（字段名带 Slot 是
        // 本批改的：`IconElement` 那类名字会和平台控件同名，读起来分不清谁是谁）。
        var extraSlotsBody = BodyOf(
            handler, "protected override IReadOnlyList<(UIElement Native, Element? Element)> ExtraSlotsOf(");
        Program.Check("Mount 里登记配对、ExtraSlotsOf 里报出三条槽（声明即接线的那一半）",
            handler.Contains("Registry.Set(root, parts);", StringComparison.Ordinal) &&
            extraSlotsBody.Contains("parts.IconSlotElement", StringComparison.Ordinal) &&
            extraSlotsBody.Contains("parts.ContentSlotElement", StringComparison.Ordinal) &&
            extraSlotsBody.Contains("parts.RightHeaderSlotElement", StringComparison.Ordinal),
            "问答只报得出宿主、报不出槽位配对时，卸载就拿 EmptyElement 去解那三个槽");

        // ── ⑩ 窗口侧三条：延伸显式关掉就不注册拖拽区；主题刷新不许重开延伸 ──
        Program.Check("ShouldDesignateTitleBarDragRegion 的判据是\"没被显式关掉\"（官方 Element.cs:5269 那条早退）",
            application.Contains("internal static bool ShouldDesignateTitleBarDragRegion => !_extensionExplicitlyOff;",
                StringComparison.Ordinal),
            "官方是 explicitValue == false 就 return；写成\"只要挂载就注册\"会把系统标题栏的命中抢走");

        Program.Check("拖拽区注册落点是 Window.Current.SetTitleBar(条)",
            BodyOf(handler, "private static void DesignateDragRegion(Border strip)")
                .Contains("Window.Current?.SetTitleBar(strip);", StringComparison.Ordinal));

        Program.Check("顶栏元素的存在也要撤掉框架内边距（否则内容被系统标题栏压两次）",
            application.Contains("var noPadding = _ownsTitleBar || _titleBarElementCount > 0;",
                StringComparison.Ordinal),
            "ReactorHost.cs:276 每帧都会重设 _ownsTitleBar，只看那个布尔会在\"作者显式关掉延伸\"时误下压");

        Program.Check("主题变化那条路径改走 RefreshTitleBarCaption，不许再调 CustomizeTitleBar",
            host.Contains("ReactorApplication.RefreshTitleBarCaption();", StringComparison.Ordinal) &&
            !host.Contains("CustomizeTitleBar(", StringComparison.Ordinal),
            "CustomizeTitleBar 会把 ExtendViewIntoTitleBar 重新设成 true，" +
            "于是作者写的 WindowSpec.ExtendsContentIntoTitleBar=false 在一次换肤之后就丢了（本批实测修掉的宿主 bug）");

        Program.Check("caption 颜色只有一个写入点（两处写 = 换肤与主题声明互相覆盖）",
            Regex.Matches(application, @"private static void ApplyCaptionColors\(").Count == 1 &&
            application.Contains("RefreshTitleBarCaption", StringComparison.Ordinal));

        // ── ⑪ 变异自证：判据有电 ──────────────────────────────────
        var missed = new List<string>();
        var mutations = 0;

        // 变异 1：给一条刻意不做的成员补个空转声明——缺席判据必须抓到。
        mutations++;
        if (!DeclaresForbidden(ourRecord + "\n    public bool SuppressIcon { get; init; }\n"))
            missed.Add("注入 SuppressIcon 之后，'不许声明'那条认不出来");

        // 变异 2：补一条 NoIcon fluent——fluent 名单比对必须抓到（注入了还相等 = 名单抽法漏了这种单行写法）。
        mutations++;
        var withNoIcon = ourFluent +
            "\n    public static TitleBarElement NoIcon(this TitleBarElement el) => el with { SuppressIcon = true };\n";
        if (withNoIcon == ourFluent)
            missed.Add("NoIcon 变异注入失败（needle 拼接本身坏了）");
        var mutatedFluent = TitleBarFluent.Matches(withNoIcon).Cast<Match>()
            .Select(m => m.Groups["name"].Value).ToArray();
        if (expectedFluent.OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(
                mutatedFluent.OrderBy(n => n, StringComparer.Ordinal)))
            missed.Add("注入 NoIcon 之后 fluent 那条等式没变红（名单抽法漏了单行写法）");

        // 变异 3：把默认值翻成 true——默认值判据必须抓到。
        mutations++;
        var flippedRecord = oursRecordBody.Replace("bool IsBackButtonVisible = false", "bool IsBackButtonVisible = true");
        if (flippedRecord == oursRecordBody)
            missed.Add("IsBackButtonVisible 的默认值锚点没对上源码，这条自证根本没跑");
        var flippedDefaults = OurRecordParameter.Matches(flippedRecord).Cast<Match>()
            .First(m => m.Groups["name"].Value == "IsBackButtonVisible").Groups["def"].Value.Trim();
        if (flippedDefaults != "true")
            missed.Add("默认值翻成 true 之后抽法仍报 false（抽法看不见翻转这件事）");

        // 变异 4：把一条落点换成常量——接线判据必须抓到。
        mutations++;
        var stubbedHandler = handler.Replace(
            "parts.BackButton.IsEnabled = element.IsBackButtonEnabled;",
            "parts.BackButton.IsEnabled = true;");
        if (stubbedHandler == handler)
            missed.Add("IsEnabled 那条落点锚点没对上，自证没跑");
        if (stubbedHandler.Contains("parts.BackButton.IsEnabled = element.IsBackButtonEnabled;", StringComparison.Ordinal))
            missed.Add("落点被换成常量之后判据仍能读到原句");

        // 变异 5：改一个模板数——抄录表判据必须抓到。
        mutations++;
        var wrongHeight = handler.Replace("private const double ExpandedHeight = 48;",
            "private const double ExpandedHeight = 40;");
        if (wrongHeight == handler ||
            !OfficialMetrics.Any(m => !wrongHeight.Contains(m.Needle, StringComparison.Ordinal)))
            missed.Add("把 48 改成 40 之后逐条对表仍然全绿");

        // 变异 6：删掉注册行——注册判据必须抓到（这一条最像"编得过、跑起来才炸"）。
        mutations++;
        var unregistered = builtins.Replace("Register<TitleBarElement, TitleBarHandler>();", "");
        if (unregistered.Contains("Register<TitleBarElement,", StringComparison.Ordinal))
            missed.Add("注册行删不掉（needle 与实际写法不一致）");

        // 变异 7：在 Unmount 里抹配对——顺序判据必须抓到。
        mutations++;
        var leakyUnmount = unmountBody.Replace(
            "reconciler.RebindButtonClick(parts.BackButton, null);",
            "reconciler.RebindButtonClick(parts.BackButton, null); Registry.Remove(control);");
        if (!leakyUnmount.Contains("Registry.Remove(", StringComparison.Ordinal))
            missed.Add("Unmount 里的 Registry.Remove 注入没落地，这条判据是空的");
        // 注入落地了还不算自证——得拿同一把判据（PairingKept）现判一次，确认它真的翻红。
        // 变异只证明"字符串改动了"而不跑判据，是这一族判据最常见的空转形状。
        if (!PairingKept(unmountBody))
            missed.Add("现成的 Unmount 方法体就没过 PairingKept——⑨ 那条本来就是红的，变异自证无从谈起");
        if (PairingKept(leakyUnmount))
            missed.Add("在 Unmount 里注入 Registry.Remove 之后，PairingKept 仍然判绿（⑨ 那条是空的）");

        // 变异 8：把主题刷新换回 CustomizeTitleBar——那一处宿主 bug 必须能被哨兵抓回。
        mutations++;
        var stompingHost = host.Replace("ReactorApplication.RefreshTitleBarCaption();",
            "ReactorApplication.CustomizeTitleBar();");
        if (stompingHost == host ||
            !stompingHost.Contains("CustomizeTitleBar(", StringComparison.Ordinal))
            missed.Add("ReactorHost 那处替换没落地，自证没跑");

        // 变异 9：把拖拽区早退判据摘掉（显式关掉延伸也去注册）——那一处判据必须认得出。
        mutations++;
        var alwaysDesignate = application.Replace(
            "internal static bool ShouldDesignateTitleBarDragRegion => !_extensionExplicitlyOff;",
            "internal static bool ShouldDesignateTitleBarDragRegion => true;");
        if (alwaysDesignate == application)
            missed.Add("早退判据的锚点没对上源码，这条自证根本没跑");
        if (alwaysDesignate.Contains("=> !_extensionExplicitlyOff;", StringComparison.Ordinal))
            missed.Add("把早退改成恒 true 之后判据仍能读到原句");

        // 变异 10：把给出去的那条 Set 的参数类型换成官方那只控件——
        // 收窄后的禁止形状判据必须抓到它，③ 那条"给的是 Action<Grid>"必须同时翻红。
        // （这条自证就是为了钉"收窄没有收空"：正则写窄过头就永远不命中，
        //   写宽过头又会把库里合法的那条判成违规——两头都得有电。）
        mutations++;
        var fakeTitleBarSet = ourFluent.Replace(
            "static TitleBarElement Set(this TitleBarElement el, Action<Grid>",
            "static TitleBarElement Set(this TitleBarElement el, Action<WinUI.TitleBar>");
        if (fakeTitleBarSet == ourFluent)
            missed.Add("Set 参数类型的锚点没对上源码，这条自证根本没跑");
        if (!DeclaresForbidden(fakeTitleBarSet))
            missed.Add("把 Set 的参数类型换成 TitleBar 控件之后，'不许声明'那条认不出来");
        if (DeclaresForbidden(ourFluent))
            missed.Add("库里给出去的那条 Set(Action<Grid>) 被禁止形状判据误伤——正则收得比语义宽");
        var mutatedSetTitle = Regex.Match(
            fakeTitleBarSet, @"static TitleBarElement Set\(this TitleBarElement el,\s*Action<([^>]+)>");
        if (mutatedSetTitle.Success &&
            mutatedSetTitle.Groups[1].Value.EndsWith("Grid", StringComparison.Ordinal))
            missed.Add("参数类型已换成 TitleBar 控件，③ 那条仍然判绿");

        Program.Check($"顶栏族逐处变异，每处都要判红（{mutations} 处）",
            mutations >= 10 && missed.Count == 0,
            missed.Count == 0 ? $"变异只有 {mutations} 处，判据没跑起来" : string.Join("；", missed));

        // 空气对照：同样的句子只出现在注释里，一条都不许算数（证明判据吃的是剥完注释的代码，
        // 而不是"文件里有这行字"——那是坑 14 那一族）。
        var commentOnly = string.Join("\n",
            LandingPoints.SelectMany(p => p.Needles).Select(n => "    // " + n));
        var strippedCommentOnly = StripCode(commentOnly);
        var stillWired = LandingPoints.Count(p =>
            p.Needles.All(n => strippedCommentOnly.Contains(n, StringComparison.Ordinal)));
        Program.Check("空气对照：落点句子全写成注释后，剥完注释不剩字、接线判据一条都不认",
            commentOnly.Length > 200 && strippedCommentOnly.Trim().Length == 0 && stillWired == 0,
            $"注入 {LandingPoints.Length} 条落点做纯注释样本，剥完剩 {strippedCommentOnly.Trim().Length} 字、" +
            $"仍被认定接好的有 {stillWired} 条");
    }

    /// <summary>"接不到"的那几种声明形状——命中任一即视为有人把它们声明出来了。</summary>
    /// <remarks>
    /// <para>
    /// 第 2 条本批收窄过。<b>原来禁的是整个 <c>TitleBarElement Set</c> 方法名</b>——那时我们
    /// 一条 <c>Set</c> 都不给（<c>TitleBarElement</c> 挂在 <c>DeliberatelyUncovered</c> 名单里）。
    /// 现在给的是 <c>Set(Action&lt;Grid&gt;)</c>：handler 挂的就是照官方模板自搭的那行 Grid，
    /// 与 <c>TabViewElement</c> 同形，属"给了但控制件不同"的真实偏离（见
    /// <c>ElementSetExtensions.cs</c> 的头注释）。所以禁的必须换成<b>那条参数类型是
    /// TitleBar 控件本身的重载</b>——UWP 连那个类型都解析不到，写出来就是假旋钮。
    /// 判据要跟着语义走，不能停在旧语义上：留着旧形状，库里合法的 <c>Set(Action&lt;Grid&gt;)</c>
    /// 会当场被判红；把它整条删掉，则"声明一条 <c>Action&lt;WinUI.TitleBar&gt;</c>"这种
    /// 真违规再也没人拦（空气对照吃的是剥完注释的代码，注释里怎么写都不算数）。
    /// </para>
    /// </remarks>
    private static readonly (string Key, string Needle, bool IsRegex)[] ForbiddenShapes =
    {
        ("NoIcon", @"static\s+TitleBarElement\s+NoIcon\s*\(", true),
        ("Set(Action<TitleBar 控件>)", @"static\s+TitleBarElement\s+Set\s*\([^)]*Action<[\w.]*TitleBar>", true),
        ("AutoRefreshDragRegions", @"\bAutoRefreshDragRegions\b\s*(\{|=>|=|\()", true),
        ("SuppressIcon", @"\bSuppressIcon\b\s*(\{|=>|=)", true),
        ("Microsoft.UI.Xaml.Controls.TitleBar 类型名", "Microsoft.UI.Xaml.Controls.TitleBar", false),
        ("TitleBar 控件类型的 using 别名", @"using\s+[\w\.]*TitleBar\s*=\s*Microsoft\.UI", true),
    };

    private static bool DeclaresForbidden(string code) => FoundForbidden(code).Count > 0;

    /// <summary>
    /// ⑨ 那条的顺序判据（抽成方法，好让变异 7 拿<b>同一把</b>尺子判注入后的样本）。
    /// </summary>
    /// <remarks>
    /// 判的是"卸载问答跑在 <c>handler.Unmount</c> 之后"这一件事：那张被 <c>ExtraSlotsOf</c>
    /// 读的表（这里叫 <c>Registry</c>）在 <c>Unmount</c> 里不许摘，槽位的配对字段也不许清成
    /// null——摘了或清了，紧接着那次 <c>ExtraSlotsOf</c> 只能报空，三个槽里的子树永不回收。
    /// 全库同一条规矩由 <c>EchoContractTests</c> 的反向判据守着（那条按文件扫，不认这里的方法体），
    /// 这里只钉顶栏自己这一处。
    /// </remarks>
    private static bool PairingKept(string unmountBody) =>
        !unmountBody.Contains("Registry.Remove(", StringComparison.Ordinal) &&
        !Regex.IsMatch(unmountBody, @"parts\.(Icon|Content|RightHeader)Element\s*=\s*null");

    private static HashSet<string> FoundForbidden(string code)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (key, needle, isRegex) in ForbiddenShapes)
        {
            var hit = isRegex
                ? Regex.IsMatch(code, needle)
                : code.Contains(needle, StringComparison.Ordinal);
            if (hit) found.Add(key);
        }

        return found;
    }

    // ── 取样与工具 ────────────────────────────────────────────────

    /// <summary>把名单按序排一下再拼进判据文本——差集报出来才可读（不参与判定，只影响诊断）。</summary>
    private static IEnumerable<string> SortedNames(IEnumerable<string> names) =>
        names.OrderBy(n => n, StringComparer.Ordinal);

    /// <summary>从 <paramref name="start"/> 起取到第一个配平结束的片段（<paramref name="close"/> 为 "}" 时按大括号配平）。</summary>
    private static string SliceBalance(string code, string start, string close)
    {
        var at = code.IndexOf(start, StringComparison.Ordinal);
        if (at < 0) return string.Empty;

        if (close == "}")
        {
            var from = code.IndexOf('{', at);
            if (from < 0) return string.Empty;
            var depth = 0;
            for (var i = from; i < code.Length; i++)
            {
                if (code[i] == '{') depth++;
                else if (code[i] == '}' && --depth == 0) return code.Substring(at, i - at + 1);
            }

            return string.Empty;
        }

        var end = code.IndexOf(close, at + start.Length, StringComparison.Ordinal);
        return end < 0 ? string.Empty : code.Substring(at, end - at);
    }

    /// <summary>取方法体（大括号配平）。签名只给前缀，参数表写法变了也照样取到。</summary>
    private static string BodyOf(string code, string signatureNeedle)
    {
        var at = code.IndexOf(signatureNeedle, StringComparison.Ordinal);
        if (at < 0) return string.Empty;

        var from = at + signatureNeedle.Length;
        var firstBrace = code.IndexOf('{', from);
        var firstSemicolon = code.IndexOf(';', from);
        if (firstSemicolon >= 0 && (firstBrace < 0 || firstSemicolon < firstBrace))
            return code.Substring(at, firstSemicolon - at + 1);
        if (firstBrace < 0) return string.Empty;

        var depth = 0;
        for (var i = firstBrace; i < code.Length; i++)
        {
            if (code[i] == '{') depth++;
            else if (code[i] == '}' && --depth == 0) return code.Substring(at, i - at + 1);
        }

        return string.Empty;
    }

    private static string Code(string path) => StripCode(File.ReadAllText(path));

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
