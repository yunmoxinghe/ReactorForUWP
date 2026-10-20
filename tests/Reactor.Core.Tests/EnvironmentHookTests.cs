using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Reactor.Core.Tests;

/// <summary>
/// 环境钩子一族（色彩方案 / 高对比度 / 减少动效 / 窗口度量）：
/// 判的是「这条钩子真的读到 UWP 的那个设置对象、真的订上那个事件、真的会退订」，
/// 不是「这个名字在不在」。
/// </summary>
/// <remarks>
/// <para>
/// 为什么这一族要单独一组哨兵：钩子最容易写成<b>返回常量的空壳</b>——名字对、签名对、
/// 编译过、探针也不再响 CS1061，界面上却永远是同一个值。而且它比修饰符那一族更隐蔽：
/// 修饰符的空壳会被「槽必须在 <c>Internal/</c> 被真读走」那条反查抓到，
/// 钩子不写槽，那条反查管不到它。所以这组的判据落在<b>方法体（或表达式体那一句）</b>上：
/// 里面必须出现平台落点那一句——<c>Application.Current?.RequestedTheme</c> /
/// <c>UISettings.AnimationsEnabled</c> / <c>window.SizeChanged</c> 这一族。
/// </para>
/// <para>
/// <b>另一条只有钩子才有的不变量</b>：<c>UseColorScheme</c> 在官方那边不消耗 hook 槽位
/// （纯读，没有 UseState / UseEffect）。我们要是顺手给它加一个状态槽，
/// 官方组件搬过来后 hook 顺序整体错位一格——那是 <c>HookOrderException</c>，
/// 或者更糟：静默拿错槽的值。所以这里判「体里不许出现 <c>UseState(</c>」。
/// </para>
/// <para>
/// <b>预言现读官方克隆</b>（同 <see cref="FluentAliasTests"/> / <see cref="TypeRampTests"/> 的约定）：
/// 取不到官方源码直接判红，没有外部预言不许给这组打绿。
/// </para>
/// <para>
/// <b>窗口那一族的两条进度钉在</b> <see cref="MissingHooksPin"/>。2026-10-20 之前两条都缺席：
/// 官方 <c>UseWindow</c> 返回它自己的窗口对象，那上面挂着 Position / TaskbarItem /
/// BeginDragMove 那一层，UWP 面上没有句柄可拿（SDK 元数据现读：<c>ApplicationView</c> 只有
/// Title / VisibleBounds / VisibleBoundsChanged / TryEnterFullScreenMode / TryResizeView 这一族）。
/// 现在 <c>UseWindow</c> 已随窗口宿主层落地（本库那个 <c>ReactorWindow</c> 只声明官方 44 条成员里
/// UWP 真做得到的 17 条，成员面的账由 <c>WindowHostTests</c> 逐条钉，不在本组），
/// 只剩 <c>UseWindowPosition</c> 一条仍亮着红灯——UWP 没有可读的窗口位置，
/// 也没有位置变化事件，拿 <c>VisibleBoundsChanged</c> 冒充会产生错值。
/// </para>
/// </remarks>
internal static class EnvironmentHookTests
{
    /// <summary>一条钩子的全部判据所需材料。</summary>
    private sealed record Case(
        string Name,              // 钩子名（可带「（某重载）」的尾巴，判据取裸名）
        string DeclNeedle,        // 我们这边 RenderContext 上的完整签名头（用来定位方法体）
        string[] BodyNeedles,     // 方法体里必须出现的平台落点（原文，逐个判）
        string ComponentForward,  // Component 上必须有的转发形状（正则）
        string[]? NotInBody = null) // 方法体里不许出现的写法：专治"名字对上、语义没对上"
    {
    }

    /// <summary>订了事件就必须退订的那几个事件名。</summary>
    private static readonly string[] SubscribedEvents =
    {
        "ColorValuesChanged", "AnimationsEnabledChanged", "SizeChanged", "DpiChanged",
    };

    private static readonly Case[] Cases =
    {
        new("UseColorScheme",
            "public ColorScheme UseColorScheme()",
            new[] { "Application.Current?.RequestedTheme", "ColorSchemeContext.FromActualTheme" },
            @"protected ColorScheme UseColorScheme\(\)\s*=>\s*Context\.UseColorScheme\(\);"),

        new("UseIsDarkTheme",
            "public bool UseIsDarkTheme()",
            new[] { "UseColorScheme() == ColorScheme.Dark" },
            @"protected bool UseIsDarkTheme\(\)\s*=>\s*Context\.UseIsDarkTheme\(\);"),

        new("UseHighContrast",
            "public bool UseHighContrast()",
            new[] { "UseHighContrastState()" },
            @"protected bool UseHighContrast\(\)\s*=>\s*Context\.UseHighContrast\(\);"),

        new("UseHighContrastScheme",
            "public string? UseHighContrastScheme()",
            new[] { "UseHighContrastState()" },
            @"protected string\? UseHighContrastScheme\(\)\s*=>\s*Context\.UseHighContrastScheme\(\);"),

        new("UseReducedMotion",
            "public bool UseReducedMotion()",
            new[] { "UseReducedMotionState()" },
            @"protected bool UseReducedMotion\(\)\s*=>\s*Context\.UseReducedMotion\(\);"),

        new("UseWindowSize",
            "public (double Width, double Height) UseWindowSize(Window window)",
            new[] { "window.Bounds.Width", "window.SizeChanged += handler", "window.SizeChanged -= handler",
                    "args.Size.Width" },
            @"protected \(double Width, double Height\) UseWindowSize\(Windows\.UI\.Xaml\.Window window\)" +
            @"\s*=>\s*Context\.UseWindowSize\(window\);"),

        new("UseWindowSize（无参重载）",
            "public (double Width, double Height) UseWindowSize()",
            new[] { "CurrentWindowOrNull()", "UseWindowSize(hostWindow)" },
            @"protected \(double Width, double Height\) UseWindowSize\(\)\s*=>\s*Context\.UseWindowSize\(\);"),

        new("UseBreakpoint",
            "public bool UseBreakpoint(Window window, double minWidth)",
            new[] { "UseWindowSize(window)" },
            @"protected bool UseBreakpoint\(Windows\.UI\.Xaml\.Window window, double minWidth\)" +
            @"\s*=>\s*Context\.UseBreakpoint\(window, minWidth\);"),

        new("UseBreakpoint（推断窗口重载）",
            "public bool UseBreakpoint(double minWidth)",
            new[] { "UseWindowSize()" },
            @"protected bool UseBreakpoint\(double minWidth\)\s*=>\s*Context\.UseBreakpoint\(minWidth\);"),

        new("UseDpi",
            "public uint UseDpi()",
            new[] { "LogicalDpi", "display.DpiChanged += handler", "display.DpiChanged -= handler" },
            @"protected uint UseDpi\(\)\s*=>\s*Context\.UseDpi\(\);",
            // 2026-10-20 真机实测：RawDpiY 是面板物理密度（这台 150% 的机器上 158），
            // LogicalDpi 才是官方 GetDpiForWindow 那个数（144）。原来这条落点写的就是 RawDpiY，
            // 编得过、名字也对，值却一直和官方差一个口径——所以把它钉成判据。
            new[] { "RawDpiY" }),
    };

    public static void Run()
    {
        Program.Section("环境钩子一族 / 方法体里必须有真落点 + 订了就退 + 纯读的钩子不许占 hook 槽位");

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

        var officialCtx = Read(official, "src", "Reactor", "Core", "RenderContext.cs");
        var officialComp = Read(official, "src", "Reactor", "Core", "Component.cs");
        if (officialCtx is null || officialComp is null)
        {
            Program.Check("读到官方 RenderContext.cs 与 Component.cs", false,
                "外部预言的出处不在，本组不给绿");
            return;
        }

        var coreDir = Path.Combine(root, "Reactor.uwp", "Core");
        var ourEnvPath = Path.Combine(coreDir, "RenderContext.Environment.cs");
        var ourCtxPath = Path.Combine(coreDir, "RenderContext.cs");
        var ourCompPath = Path.Combine(coreDir, "Component.cs");
        var ourSchemePath = Path.Combine(coreDir, "ColorScheme.cs");
        if (!File.Exists(ourEnvPath) || !File.Exists(ourCtxPath) ||
            !File.Exists(ourCompPath) || !File.Exists(ourSchemePath))
        {
            Program.Check("读到我们这一族的四个声明处文件", false,
                "位置变了，判据要跟着改——不许把找不到当成通过");
            return;
        }

        // 两份 Context 分文件合成一个声明空间再判：partial 拆文件不隔离判据（§21.4 那条同类教训）。
        var ctxCode = StripCode(File.ReadAllText(ourEnvPath)) + "\n" +
                      StripCode(File.ReadAllText(ourCtxPath));
        var compCode = StripCode(File.ReadAllText(ourCompPath));
        var schemeCode = StripCode(File.ReadAllText(ourSchemePath));
        var officialCtxCode = StripCode(officialCtx);
        var officialCompCode = StripCode(officialComp);

        foreach (var c in Cases)
        {
            OfficialSide(c, officialCtxCode, officialCompCode);
            OurSide(c, ctxCode, compCode);
            BodySide(c, ctxCode);
        }

        SharedStateSide(ctxCode);
        SlotConsumption(ctxCode);
        UnsubscribePairing(ctxCode);
        DpiSemanticsPin(ctxCode, Read(official, "src", "Reactor", "Hosting", "ReactorWindow.cs"));
        ColorSchemeMapping(schemeCode);
        MissingHooksPin(officialCtxCode, officialCompCode, ctxCode, coreDir);
        MutationSelfProof(ctxCode, compCode);
    }

    // ── ① 官方那一头 ──────────────────────────────────────────────

    private static void OfficialSide(Case c, string officialCtx, string officialComp)
    {
        var bare = BareName(c.Name);
        Program.Check($"官方 RenderContext 上公开了 {bare}",
            HasDecl(officialCtx, bare),
            "官方改了写法（改名 / 挪文件 / 不再是 public）——本组的判据要跟着改");

        Program.Check($"官方 Component 把 {bare} 转发给 Context",
            Regex.IsMatch(officialComp,
                $@"protected [\w\.\?\(\) ,<>]+ {Regex.Escape(bare)}\([^;]*?=>\s*Context\.{Regex.Escape(bare)}\("),
            "官方那条不再是转发了：它改成自己实现一份，我们的转发形状就得重读");
    }

    // ── ② 我们那一头：Component 只许转发 ──────────────────────────

    private static void OurSide(Case c, string ctxCode, string compCode)
    {
        var bare = BareName(c.Name);
        Program.Check($"我们的 RenderContext 公开了 {c.Name}",
            ctxCode.Contains(c.DeclNeedle, StringComparison.Ordinal),
            $"签名头变了（找的是「{c.DeclNeedle}」）——要么这条钩子改了形状，要么它挪了文件，两种都要重读");

        Program.Check($"Component.{bare} 是转发到 Context，不是第二处实现",
            Regex.IsMatch(compCode, c.ComponentForward),
            "转发没了：Component 上那一份要么被删（官方语料里直接调不到），" +
            "要么它自己实现了一份（两条路各写各的，改一条漏一条）");
    }

    // ── ③ 方法体里必须有真落点 ────────────────────────────────────

    private static void BodySide(Case c, string ctxCode)
    {
        var body = MethodBody(ctxCode, c.DeclNeedle);
        if (body is null)
        {
            Program.Check($"{c.Name} 的方法体取得到", false,
                $"定位不到「{c.DeclNeedle}」的那一块——判无可判，直接判红");
            return;
        }

        foreach (var needle in c.BodyNeedles)
        {
            Program.Check($"{c.Name} 的体里读到真落点：{needle}",
                body.Contains(needle, StringComparison.Ordinal),
                "体里没有这一句 = 这条钩子是空壳：名字在、编得过、界面上永远是同一个值");
        }

        // 反向往判据：体里不许出现某个"看着一样、量不一样"的写法。
        // 只靠 BodyNeedles 判不住这一类——两个落点可以同时在场，值却是从错的那个取的。
        foreach (var forbidden in c.NotInBody ?? Array.Empty<string>())
        {
            Program.Check($"{c.Name} 的体里不许出现另一种落点：{forbidden}",
                !body.Contains(forbidden, StringComparison.Ordinal),
                $"两个源同时在体里：判绿靠的是其中写对的那句，值却可能来自「{forbidden}」");
        }
    }

    /// <summary>两条靠共享 state 落地的钩子：播种与订阅在私有方法里，那儿才是真落点。</summary>
    private static void SharedStateSide(string ctxCode)
    {
        foreach (var (sig, name, needles) in new (string, string, string[])[]
                 {
                     ("private HighContrastState UseHighContrastState()", "高对比度 state",
                      new[] { "AccessibilitySettings", "HighContrastScheme",
                              "ColorValuesChanged += OnColorValuesChanged",
                              "ColorValuesChanged -= OnColorValuesChanged", "if (!state.Seeded)" }),
                     ("private ReducedMotionState UseReducedMotionState()", "减少动效 state",
                      new[] { "UISettings", "AnimationsEnabled", "HasAnimationsEnabledChanged",
                              "AnimationsEnabledChanged += OnChanged", "AnimationsEnabledChanged -= OnChanged",
                              "ColorValuesChanged += OnChanged", "if (!state.Seeded)" }),
                 })
        {
            var body = MethodBody(ctxCode, sig);
            if (body is null)
            {
                Program.Check($"{name} 的方法体取得到", false, $"定位不到「{sig}」");
                continue;
            }

            foreach (var needle in needles)
            {
                Program.Check($"{name} 里读到真落点：{needle}",
                    body.Contains(needle, StringComparison.Ordinal),
                    "播种或订阅没了：这条钩子只会返回默认值——" +
                    "无障碍钩子返回默认值，等于第一帧正好动给明确要求别动的人看");
            }
        }

        // 播种必须在渲染期间、不能在 effect 里——这一条判的是位置，不是存在。
        var motion = MethodBody(ctxCode, "private ReducedMotionState UseReducedMotionState()");
        if (motion is not null)
        {
            var seedAt = motion.IndexOf("if (!state.Seeded)", StringComparison.Ordinal);
            var effectAt = motion.IndexOf("UseEffect(", StringComparison.Ordinal);
            Program.Check("减少动效的播种排在 UseEffect 之前（首帧就要拿到值）",
                seedAt >= 0 && effectAt >= 0 && seedAt < effectAt,
                "播种挪进 effect 里了：effect 要等首次渲染提交后才跑，第一帧永远是默认值");
        }
    }

    // ── ④ 纯读的那几条不许消耗 hook 槽位 ──────────────────────────

    private static void SlotConsumption(string ctxCode)
    {
        foreach (var (sig, bare) in new[]
                 {
                     ("public ColorScheme UseColorScheme()", "UseColorScheme"),
                     ("public bool UseIsDarkTheme()", "UseIsDarkTheme"),
                 })
        {
            var body = MethodBody(ctxCode, sig);
            Program.Check($"{bare} 自己不占 hook 槽位（官方那几条也不占）",
                body is not null && !Regex.IsMatch(body, @"\bUse(?:State|Effect|Ref|Memo|Callback|Reducer)<*[>\(]"),
                body is null
                    ? $"定位不到「{sig}」"
                    : "纯读的钩子里出现了 UseState / UseEffect：官方组件搬过来 hook 顺序会整体错位一格");
        }

        // 断点那两条只许借 UseWindowSize 的槽，自己不许再加。
        foreach (var sig in new[]
                 {
                     "public bool UseBreakpoint(Window window, double minWidth)",
                     "public bool UseBreakpoint(double minWidth)",
                 })
        {
            var body = MethodBody(ctxCode, sig);
            Program.Check("UseBreakpoint 自己不加槽，槽全部来自 UseWindowSize",
                body is not null && !Regex.IsMatch(body, @"\bUse(?:State|Effect|Ref|Memo)<*[>\(]"),
                body is null ? $"定位不到「{sig}」的方法体" : "它自己开了槽：与官方那份的形状不再等价");
        }
    }

    // ── ⑤ 订了就退（钩子的生命周期漏在这一条最贵） ────────────────

    private static void UnsubscribePairing(string ctxCode)
    {
        foreach (var ev in SubscribedEvents)
        {
            var plus = Regex.Matches(ctxCode, $@"\b{ev} \+=").Count;
            var minus = Regex.Matches(ctxCode, $@"\b{ev} -=").Count;
            Program.Check($"{ev} 在本族里订几次就退几次（+= {plus} / -= {minus}）",
                plus > 0 && plus == minus,
                plus == 0
                    ? "一条都没订：上面那些真落点是空的"
                    : $"订了 {plus} 次只退 {minus} 次：组件卸载后设置对象上还挂着回调");
        }

        // UseDpi 的退订写在 cleanup 委托里——写在 += 紧后面等于当场失效。
        var dpi = MethodBody(ctxCode, "public uint UseDpi()");
        Program.Check("UseDpi 的退订在 cleanup 委托里（不是紧跟在 += 后面）",
            dpi is not null && Regex.IsMatch(dpi, @"return \(\) => display\.DpiChanged -=", RegexOptions.Singleline),
            "退订没走 cleanup：DPI 一变就订一次，永远退不掉");
    }

    // ── ⑥ DPI 的语义（真机实测把它从"落点写哪个"升级成了"落点写错"） ──

    /// <summary>
    /// 钉住 <c>UseDpi</c> 取的是<b>缩放</b> dpi，与官方的 <c>GetDpiForWindow</c> 同号。
    /// </summary>
    /// <remarks>
    /// 这一组的其它判据只问"体里有没有一句真落点"，答不了"这句落点取的是不是同一个量"。
    /// <c>RawDpiY</c> 与 <c>LogicalDpi</c> 都是 <c>DisplayInformation</c> 上的 dpi、
    /// 都是 <c>float</c>、都编得过，静态面完全同形；分清它们靠的是 2026-10-20 那一轮真机读数
    /// （<c>rawY=158.0 / logicalDpi=144.0 / scale=Scale150Percent</c>，注册表 <c>LogPixels=144</c>）。
    /// 所以这里既判我们的体，也判官方那份的出处还在不在——官方哪天把 Dpi 换成物理密度，
    /// 这条会先红，而不是让迁移过来的组件悄悄走错分支。
    /// </remarks>
    private static void DpiSemanticsPin(string ctxCode, string? officialWindowCode)
    {
        Program.Check("官方 ReactorWindow.cs 在位（DPI 语义的外部预言）",
            officialWindowCode is not null,
            "官方克隆不在，这一组没有外部预言可依——宁可不判，也不凭记忆给绿");
        if (officialWindowCode is not null)
        {
            Program.Check("官方的窗口 Dpi 现读是 GetDpiForWindow（缩放 dpi，失败兜 96）",
                officialWindowCode.Contains("NativeDpi.GetDpiForWindow(hwnd)", StringComparison.Ordinal)
                && officialWindowCode.Contains("dpi == 0 ? 96 : dpi", StringComparison.Ordinal),
                "官方那条的口径变了：它的 Dpi 不再是缩放档或兜底不再是 96，我们的落点要跟着重判");
        }

        var useDpi = MethodBody(ctxCode, "public uint UseDpi()");
        var seed = MethodBody(ctxCode, "private static uint CurrentDpiSafe()");
        var both = useDpi is not null && seed is not null;
        Program.Check("UseDpi 与播种处 CurrentDpiSafe 的方法体都取得到", both,
            both ? string.Empty : "定位不到方法体，这一组判据作废");
        if (!both)
        {
            return;
        }

        Program.Check("播种处读的是 LogicalDpi（与官方同号的那个 dpi）",
            seed!.Contains("LogicalDpi", StringComparison.Ordinal),
            "播种读不到缩放 dpi：第一帧就把物理密度当 DPI 交出去");

        // 变异自证：两处源各换回 RawDpiY，对应的两条判据都要转红。
        // 上面第一处判的是播种体本身，第二处判的是 UseDpi 体上的反向判据（NotInBody）。
        var mutatedSeed = MethodBody(
            ctxCode.Replace(seed, seed!.Replace("LogicalDpi", "RawDpiY")),
            "private static uint CurrentDpiSafe()");
        Program.Check("变异自证：播种换回 RawDpiY，播种判据转红",
            mutatedSeed is not null && !mutatedSeed.Contains("LogicalDpi", StringComparison.Ordinal),
            "换错了源还能过——播种那条判据是空的，钉不住语义");

        var mutatedUse = MethodBody(
            ctxCode.Replace(useDpi, useDpi!.Replace("sender.LogicalDpi", "sender.RawDpiY")),
            "public uint UseDpi()");
        Program.Check("变异自证：UseDpi 体内换成 RawDpiY，反向判据抓得到",
            mutatedUse is not null && mutatedUse.Contains("RawDpiY", StringComparison.Ordinal),
            "反向判据认不出这个写法——体里换成物理密度还会判绿");
    }

    // ── ⑦ ColorScheme 那条映射臂 ──────────────────────────────────

    private static void ColorSchemeMapping(string schemeCode)
    {
        Program.Check("ColorScheme 枚举三值齐（Light / Dark / HighContrast）",
            HasEnumMember(schemeCode, "Light") && HasEnumMember(schemeCode, "Dark")
            && HasEnumMember(schemeCode, "HighContrast"),
            "少一值：官方语料里对 ColorScheme 的比较与 switch 会 CS0117");

        Program.Check("FromActualTheme 把 Default 那条臂落到高对比度探测上",
            Regex.IsMatch(schemeCode,
                @"internal static ColorScheme FromActualTheme\(ElementTheme actualTheme\)[\s\S]*?" +
                @"_ => DetectHighContrast\(\) \? ColorScheme\.HighContrast : ColorScheme\.Light",
                RegexOptions.Singleline),
            "那条臂没了：官方那句「运行中的 App 里 UseColorScheme 不返回 HighContrast」的前提就断了");
    }

    // ── ⑧ 明说没做的那一条 + 已落的那一条各钉一头 ──────────────────

    private static void MissingHooksPin(
        string officialCtx, string officialComp, string ctxCode, string coreDir)
    {
        // UseWindow 于 2026-10-20 随窗口宿主层落地（W2.1），所以这一组只剩一条真缺席。
        foreach (var name in new[] { "UseWindowPosition" })
        {
            Program.Check($"已知分歧仍在：官方有 {name}，我们这一族没有",
                HasDecl(officialCtx, name)
                && Regex.IsMatch(officialComp, $@"protected [\w\.\?\(\) ,<>]+ {Regex.Escape(name)}\(")
                && !Regex.IsMatch(ctxCode, $@"public [\w\.\?\(\) ,<>]+ {Regex.Escape(name)}\("),
                $"这条红了只有两种可能：{name} 已经补上了（那要连窗口层与本组注释一起改，" +
                "并把这条判据删掉），或官方把它删了（那是真偏离，重读官方那一段）");
        }

        // 落地的那一条反过来钉"它读的是宿主挂上去的那一个窗口"，
        // 不是自己 new 一个、也不是返回一个每轮都变的新对象——
        // 官方那边它是 `ActiveHostInternal?.OwningWindow` 一次纯读，不占槽。
        var body = MethodBody(ctxCode, "public ReactorWindow? UseWindow()");
        Program.Check("UseWindow 的方法体取的是 PrimaryWindow，不是自己造窗口",
            body is not null
            && body.Contains("ReactorApp.PrimaryWindow", StringComparison.Ordinal)
            && !body.Contains("new ReactorWindow", StringComparison.Ordinal)
            && !Regex.IsMatch(body, @"\bUse(?:State|Effect|Ref|Memo|Callback|Reducer)<*[>\(]"),
            "体里没有那次纯读：要么它成了自造窗口的假钩子，要么它偷占了 hook 槽位" +
            "（后者会让官方组件搬过来后 hook 顺序整体错位一格）");

        // 空壳这一族最难防的形状是"类开了、成员全写装饰"。成员面的账不在本组判
        // （本组只管钩子），交给 WindowHostTests 逐条钉；这里只钉那组判据的出处还在。
        var hostingDir = Path.Combine(Path.GetDirectoryName(coreDir)!, "Hosting");
        Program.Check("窗口宿主层三个文件在位（成员面的账在 WindowHostTests）",
            File.Exists(Path.Combine(hostingDir, "ReactorWindow.cs")) &&
            File.Exists(Path.Combine(hostingDir, "WindowSpec.cs")) &&
            File.Exists(Path.Combine(hostingDir, "WindowEvents.cs")),
            "文件挪了或没了：那一组的判据要跟着改，不许把找不到当成通过");
    }

    // ── ⑨ 变异自证（只在内存里改，源码一个字不动） ────────────────

    private static void MutationSelfProof(string ctxCode, string compCode)
    {
        var missed = new List<string>();
        var mutations = 0;

        foreach (var c in Cases)
        {
            var body = MethodBody(ctxCode, c.DeclNeedle);
            var bare = BareName(c.Name);

            // 变异 1：把真落点换成抛异常——BodySide 那条必须红。
            if (body is not null && c.BodyNeedles.Length > 0 &&
                body.Contains(c.BodyNeedles[0], StringComparison.Ordinal))
            {
                mutations++;
                var stubbed = ctxCode.Replace(body,
                    body.Replace(c.BodyNeedles[0], "throw new NotSupportedException();"));
                var stubBody = MethodBody(stubbed, c.DeclNeedle);
                if (stubBody is not null && stubBody.Contains(c.BodyNeedles[0], StringComparison.Ordinal))
                {
                    missed.Add($"{bare}：把「{c.BodyNeedles[0]}」换成抛异常之后，真落点判据仍判绿");
                }
            }

            // 变异 2：把 Component 的转发改名——转发判据认的必须是这个名字。
            if (Regex.IsMatch(compCode, c.ComponentForward))
            {
                mutations++;
                if (Regex.IsMatch(compCode.Replace(bare, "ZzHook"), c.ComponentForward))
                {
                    missed.Add($"{bare}：整条改名之后，Component 的转发判据仍判绿");
                }
            }
        }

        // 变异 3：少退一次订——配对判据必须抓到。
        foreach (var ev in SubscribedEvents)
        {
            var minus = ctxCode.IndexOf($@"{ev} -=", StringComparison.Ordinal);
            if (minus < 0) continue;
            var end = ctxCode.IndexOf(';', minus);
            if (end < 0) continue;
            mutations++;
            var leaked = ctxCode.Remove(minus, end - minus + 1);
            var p = Regex.Matches(leaked, $@"\b{ev} \+=").Count;
            var m = Regex.Matches(leaked, $@"\b{ev} -=").Count;
            if (p == m && p > 0) missed.Add($"{ev}：删掉一处 -= 之后配对判据没抓到（+= {p} / -= {m}）");
        }

        // 变异 4：往纯读的钩子里塞一个槽——错位判据必须抓到。
        const string PureRead = "public ColorScheme UseColorScheme()";
        var pureBody = MethodBody(ctxCode, PureRead);
        if (pureBody is not null)
        {
            mutations++;
            var poisoned = ctxCode.Replace(pureBody, pureBody.Insert(1, " _ = UseState(0);"));
            var poisonedBody = MethodBody(poisoned, PureRead);
            if (poisonedBody is not null &&
                !Regex.IsMatch(poisonedBody, @"\bUse(?:State|Effect|Ref|Memo|Callback|Reducer)<*[>\(]"))
            {
                missed.Add("UseColorScheme：往体里塞了 UseState，槽位判据没抓到");
            }
        }

        // 变异 5：在播种之前插一次 UseEffect——顺序判据必须因此转红。
        var motionSig = "private ReducedMotionState UseReducedMotionState()";
        var motion = MethodBody(ctxCode, motionSig);
        if (motion is not null && motion.Contains("if (!state.Seeded)", StringComparison.Ordinal))
        {
            mutations++;
            var moved = ctxCode.Replace(motion,
                motion.Replace("if (!state.Seeded)", "UseEffect(() => { }); if (!state.Seeded)"));
            var movedBody = MethodBody(moved, motionSig);
            var seedAt2 = movedBody?.IndexOf("if (!state.Seeded)", StringComparison.Ordinal) ?? -1;
            var effectAt2 = movedBody?.IndexOf("UseEffect(", StringComparison.Ordinal) ?? -1;
            if (seedAt2 >= 0 && effectAt2 >= 0 && seedAt2 < effectAt2)
            {
                missed.Add("播种前面凭空多了一个 UseEffect，顺序判据还是判绿");
            }
        }

        Program.Check($"逐条钩子做五类变异，每处都要判红（{mutations} 处）",
            mutations >= Cases.Length * 2 && missed.Count == 0,
            missed.Count == 0 ? $"变异只有 {mutations} 处，判据没跑起来" : string.Join("；", missed));

        // 空气对照：注释里把这些句子写全，一条都不许算数。
        var commentOnly = StripCode(
            "    // 官方那条读 Application.Current?.RequestedTheme，订 window.SizeChanged += handler，\n" +
            "    // 再 window.SizeChanged -= handler；播种写在 if (!state.Seeded) 里，再 UseEffect(。\n");
        Program.Check("注释里的落点不算数（空气对照）",
            !commentOnly.Contains("Application.Current?.RequestedTheme", StringComparison.Ordinal)
            && !commentOnly.Contains("ColorValuesChanged", StringComparison.Ordinal)
            && !commentOnly.Contains("UseEffect(", StringComparison.Ordinal),
            "注释没被剥掉：这组断言可以靠文档注释打绿");

        Program.Check("正对照：一条真转发的写法过得了转发判据",
            Regex.IsMatch("protected uint UseDpi()\n        => Context.UseDpi();",
                @"protected uint UseDpi\(\)\s*=>\s*Context\.UseDpi\(\);"),
            "判据本身写坏了（连最直白的转发都不认）");
    }

    // ── 判据用的工具 ──────────────────────────────────────────────

    /// <summary>Case 名可以带「（某重载）」的尾巴，判据要的是裸方法名。</summary>
    private static string BareName(string caseName)
    {
        var paren = caseName.IndexOf('（');
        return paren < 0 ? caseName : caseName[..paren];
    }

    /// <summary>公开实例方法的<b>声明头</b>（只认头，不认体）。</summary>
    private static bool HasDecl(string code, string name) =>
        Regex.IsMatch(code, $@"public [\w\.\?\(\) ,<>]+ {Regex.Escape(name)}\(");

    private static bool HasEnumMember(string code, string name) =>
        Regex.IsMatch(code, $@"^\s*{Regex.Escape(name)},?\s*$", RegexOptions.Multiline);

    /// <summary>
    /// 取一个成员的那一块：块体取大括号配平的整块，<b>表达式体取到分号</b>。
    /// 后一半是这一族必须的——官方那几条钩子（<c>UseIsDarkTheme</c> /
    /// <c>UseReducedMotion</c>）本来就是 <c>=></c> 一行，只认大括号会让它们判无可判。
    /// 也不能用 <c>[^}]*</c> 那种窗口正则：体里只要有一层内嵌块就整条截断，
    /// 「体里有没有某一句」在真实源码上永远数不到（本仓库踩过，见
    /// <see cref="ResourceFamilyTests"/> 里同一段注释）。
    /// </summary>
    private static string? MethodBody(string code, string signatureNeedle)
    {
        var at = code.IndexOf(signatureNeedle, StringComparison.Ordinal);
        if (at < 0) return null;

        var from = at + signatureNeedle.Length;
        var firstBrace = code.IndexOf('{', from);
        var firstSemicolon = code.IndexOf(';', from);

        // 表达式体：先撞上分号，说明这一条是 `=> 那一句;`，整句就是它的体。
        if (firstSemicolon >= 0 && (firstBrace < 0 || firstSemicolon < firstBrace))
            return code.Substring(at, firstSemicolon - at + 1);

        if (firstBrace < 0) return null;

        var depth = 0;
        for (var i = firstBrace; i < code.Length; i++)
        {
            if (code[i] == '{') depth++;
            else if (code[i] == '}' && --depth == 0) return code.Substring(at, i - at + 1);
        }

        return null;
    }

    private static string? Read(string root, params string[] parts)
    {
        var path = Path.Combine(root, Path.Combine(parts));
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    /// <summary>剥成「只剩代码」：<c>//</c> 整行丢掉，<c>/* */</c> 段就地挖空。</summary>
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
