using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Reactor.Core.Tests;

/// <summary>
/// 基础控件「调用形状」哨兵：官方调用点写的那种参数（位置、类型、**参数名**），
/// 我们这一侧必须真的收得下。
/// </summary>
/// <remarks>
/// <para>
/// <b>为什么需要它，而 <c>api_gap.sh</c> 与迁移探针都不够。</b>名字层的尺子只比
/// "有没有这个工厂"（它自己的 §7 边界 3 就写了"不比重载 arity"）；探针比的是
/// "整个官方文件搬过来编不编得过"，一个控件的形状差会被同文件里其它缺口盖掉。
/// 中间这一层——<b>同名的重载能不能原样调用</b>——由 <c>tools/parity/sig_gap.sh</c>
/// 量出来，但尺子是人敲一遍看一遍的，改坏了不会红。这一组把尺子当时判绿的
/// 那几条<b>结论</b>钉成断言：以后谁把 <c>ListBox(string[], …)</c> 的重载删了、
/// 或者把 <c>isClickEnabled</c> 改回只认 <c>onClick</c>，测试当场变红。
/// </para>
/// <para>
/// <b>为什么又只能是源码级。</b>工厂与 handler 都在 <c>Reactor.uwp</c> 里、
/// 载荷是 <c>Windows.UI.Xaml</c> 类型，无头工程引不到也造不出实例
/// （同 <see cref="ElementRefContractTests"/> 开头那段理由）。所以这里断的是
/// 声明的形状；真机手感仍然只能由用户在 VS 里跑 Gallery 取证。
/// </para>
/// <para>
/// <b>判据分三层，缺一层就是自欺。</b>①<c>Overloads</c>：那条签名在不在；
/// ②<c>NamedArgs</c>：官方调用点用的<b>参数名</b>在不在（少一个就是 CS1739，
/// 而"类型对得上、两边都编得过、具名实参一迁移就红"正是名字层尺子全盲的那类病）；
/// ③<c>Wiring</c>：收下参数还要<b>真被用上</b>——只加参数不接线就是名义补齐。
/// 每条都有 <see cref="MutationSelfProof"/> 反向自证：把锚点原文抹掉，
/// 判据必须立刻报警，否则这条断言是死的。
/// </para>
/// </remarks>
internal static class CallShapeTests
{
    /// <summary>一条官方调用形状：在哪个文件、靠什么原文证明它收得下。</summary>
    /// <param name="WiringFile">
    /// "接线"证据可能在<b>另一个</b>文件里——元素记录自己不会用上任何属性，
    /// 用它的是 handler。留空就是同一个文件。
    /// </param>
    private sealed record Shape(
        string Control,
        string File,
        string[] Overloads,
        string[] NamedArgs,
        string[] Wiring,
        string? WiringFile = null);

    private static readonly Shape[] Shapes =
    {
        // ── 图标：官方的参数类型是 System.Uri、名字是 source ──────────────
        // 官方 src/Reactor/Core/Element.cs:2849-2851 那两个 record 的第一项
        // 都是 global::System.Uri，工厂形参名 source。我们的字符串重载不是
        // 历史包袱（UWP 纯代码里相对路径与 Package.Current.Logo 的 file:///
        // 都得过 PackUri 归一化），但"只有 string"就是编不过官方调用点。
        new Shape(
            "BitmapIcon(Uri)",
            "Reactor.uwp/Elements/Factories.Template.cs",
            new[] { "public static BitmapIconElement BitmapIcon(Uri source, bool showAsMonochrome = true)" },
            new[] { "source", "showAsMonochrome" },
            new[] { "new(source?.OriginalString ?? string.Empty) { ShowAsMonochrome = showAsMonochrome };" }),

        new Shape(
            "ImageIcon(Uri)",
            "Reactor.uwp/Elements/Factories.Template.cs",
            new[] { "public static ImageIconElement ImageIcon(Uri source)" },
            new[] { "source" },
            new[] { "new(source?.OriginalString ?? string.Empty);" }),

        // ── ListBox：官方第一项是 string[]，后两项都带默认值 ───────────────
        // 官方 Element.cs:7041 `ListBoxElement(string[] Items)`，工厂签名
        // `ListBox(string[] items, Optional<int> selectedIndex = …,
        // Action<int>? onSelectedIndexChanged = …)`。
        new Shape(
            "ListBox(string[])",
            "Reactor.uwp/Elements/Factories.Selectors.cs",
            new[]
            {
                "public static ListBoxElement ListBox(",
                "string[] items,",
                "Optional<int> selectedIndex = default,",
                "Action<int>? onSelectedIndexChanged = null)",
            },
            new[] { "items", "selectedIndex", "onSelectedIndexChanged" },
            new[] { "new(FilterChildren(AsElements(items)))" }),

        // ── SettingsCard：官方示例同时写 isClickEnabled 与 onClick ─────────
        // 官方没有库层的 SettingsCard 工厂（它是 Reactor.Wrappers.Generator 从
        // Toolkit 控件生成的包装），调用证据在 samples/apps/wct-controls/Program.cs。
        // 这一族的第三层"接线"最值钱：参数收下却不写回控件，就是名义补齐。
        new Shape(
            "SettingsCard(isClickEnabled)",
            "Reactor.uwp/Elements/Factories.Template.cs",
            new[] { "bool? isClickEnabled = null)" },
            new[] { "isClickEnabled" },
            new[] { "IsClickEnabled = isClickEnabled," }),

        new Shape(
            "SettingsCard 元素记录带 IsClickEnabled",
            "Reactor.uwp/Elements/Elements.Template.cs",
            new[] { "public bool? IsClickEnabled { get; init; }" },
            Array.Empty<string>(),
            // 这条属性是不是承重的，看 handler 读不读它——所以接线证据在别的文件。
            new[] { "element.IsClickEnabled ?? element.OnClick is not null;" },
            "Reactor.uwp/Internal/Handlers.Template.cs"),

        new Shape(
            "卡片可点的判据两条路同源",
            "Reactor.uwp/Internal/Handlers.Template.cs",
            new[] { "private static bool ResolveClickEnabled(SettingsCardElement element)" },
            new[] { "element" },
            new[]
            {
                "card.IsClickEnabled = ResolveClickEnabled(element);",
                "var clickEnabled = ResolveClickEnabled(newElement);",
            }),

        // ── Expander：官方回调在第四位，我们在第五位（headerIcon 占第四）──────────
        // 官方 Element.cs:4718 `Action<bool>? OnIsExpandedChanged`，工厂签名
        // `Expander(..., Element? headerIcon, Action<bool>? onIsExpandedChanged)`。
        // 受控写回的回声三件套与 DP 监视是这条形状的承重部分。
        new Shape(
            "Expander(onIsExpandedChanged)",
            "Reactor.uwp/Elements/Factories.Template.cs",
            new[] { "Action<bool>? onIsExpandedChanged = null)" },
            new[] { "onIsExpandedChanged" },
            new[] { "OnIsExpandedChanged = onIsExpandedChanged," }),

        new Shape(
            "Expander 元素记录带 OnIsExpandedChanged",
            "Reactor.uwp/Elements/Elements.Template.cs",
            new[] { "public Action<bool>? OnIsExpandedChanged { get; init; }" },
            Array.Empty<string>(),
            new[] { "newElement.OnIsExpandedChanged is not null" },
            "Reactor.uwp/Internal/Handlers.Template.cs"),

        new Shape(
            "ExpanderHandler 回声三件套齐全",
            "Reactor.uwp/Internal/Handlers.Template.cs",
            new[] { "private static readonly EchoGuard ExpandEcho = new();" },
            Array.Empty<string>(),
            new[]
            {
                "ExpandEcho.Expect(control, newElement.IsExpanded);",
                "if (ExpandEcho.Consume(control, value))",
                "ExpandEcho.Forget(control);",
            }),

        new Shape(
            "ExpanderHandler 用 RegisterPropertyChangedCallback 当回执通道",
            "Reactor.uwp/Internal/Handlers.Template.cs",
            new[] { "control.RegisterPropertyChangedCallback(" },
            new[] { "IsExpandedProperty" },
            new[] { "control.UnregisterPropertyChangedCallback(MuxControls.Expander.IsExpandedProperty, token);" }),
    };

    public static void Run()
    {
        var root = RepoRoot();

        if (root is null)
        {
            Program.Check("找到仓库根目录（调用形状哨兵的前提）", false,
                "没找到同时含 Reactor.uwp 与 tests 的目录");
            return;
        }

        foreach (var shape in Shapes)
        {
            var text = Read(root, shape.File);

            Program.Check($"{shape.Control}：重载签名在位（{shape.File}）",
                shape.Overloads.All(text.Contains),
                Missing(text, shape.Overloads));

            Program.Check($"{shape.Control}：官方具名实参那几个参数名都在",
                shape.NamedArgs.All(n => HasNamedParam(text, n)),
                string.Join("；", shape.NamedArgs
                    .Where(n => !HasNamedParam(text, n))
                    .Select(n => $"没有名为 `{n}` 的形参")));

            Program.Check($"{shape.Control}：声明之外真被接线用上（不是名义补齐）",
                shape.Wiring.All(WiringText(root, shape).Contains),
                Missing(WiringText(root, shape), shape.Wiring));
        }

        // 反向对照：IsClickEnabled 的推导只能有一个出处。
        // 挂载那条路如果回到 `= element.OnClick is not null` 这种裸写，
        // 显式 isClickEnabled: false 就只在一侧生效——"同一份声明两种答案"
        // 比缺口难查，所以这里按"裸写一次都不许有"来判。
        var handler = Read(root, "Reactor.uwp/Internal/Handlers.Template.cs");
        var rawDerivation = CountOccurrences(handler, "IsClickEnabled = element.OnClick is not null")
            + CountOccurrences(handler, "IsClickEnabled = newElement.OnClick is not null");

        Program.Check("卡片可点的判据只剩 ResolveClickEnabled 一个出处（不许残留裸写）",
            rawDerivation == 0,
            $"裸写 {rawDerivation} 处：挂载或更新里有人绕开了那个函数");

        MutationSelfProof(root);
    }

    /// <summary>
    /// 变异自证：把每条锚点原文从<b>内存里</b>的那份文本删掉，判据必须立刻报警。
    /// </summary>
    /// <remarks>
    /// 落盘的源码一个字都不改（这仓库的规矩：变异不许落盘）。
    /// 一条锚点删掉没人报警，就说明那条断言是写上去好看的。
    /// </remarks>
    private static void MutationSelfProof(string root)
    {
        var mutations = 0;
        var missed = new List<string>();

        foreach (var shape in Shapes)
        {
            var decl = Read(root, shape.File);
            var wiring = WiringText(root, shape);

            foreach (var (needle, haystack) in
                     shape.Overloads.Select(n => (n, decl)).Concat(
                         shape.Wiring.Select(n => (n, wiring))))
            {
                if (!haystack.Contains(needle, StringComparison.Ordinal))
                {
                    // 原文本来就不在——上面那三条断言已经是红的了，变异没有意义。
                    continue;
                }

                var mutated = haystack.Replace(needle, string.Empty, StringComparison.Ordinal);
                mutations++;

                // 判据用的是 Contains，所以"抹掉了但碎片还在别处"也算没报警。
                // 逐行看碎片：多行锚点只要有一行整段消失，就算被抓住。
                var caught = needle
                    .Split('\n')
                    .Select(l => l.Trim())
                    .Where(l => l.Length > 0)
                    .Any(l => !mutated.Contains(l, StringComparison.Ordinal));

                if (!caught)
                {
                    missed.Add($"{shape.Control} 抹掉 `{Shorten(needle)}` 之后仍判绿");
                }
            }
        }

        Program.Check($"抹掉调用形状的任一锚点，判据必须报警（{mutations} 处变异）",
            mutations >= 10 && missed.Count == 0,
            missed.Count == 0 ? null : $"{missed.Count} 处溜过去了：{string.Join("；", missed)}");
    }

    /// <summary>
    /// "这个名字是不是某个形参的名字"——按 <c>类型 名字</c> 的形状找，而不是找子串。
    /// </summary>
    /// <remarks>
    /// 直接 <c>Contains("source")</c> 会被 <c>UriSource</c>、<c>OriginalString</c>
    /// 这些词顶过去，于是"参数还叫 uriSource"也能判绿——那恰好是本组要防的 CS1739。
    /// </remarks>
    private static bool HasNamedParam(string text, string name) =>
        System.Text.RegularExpressions.Regex.IsMatch(
            text,
            @"[(,]\s*(?:readonly\s+|ref\s+|out\s+|in\s+|params\s+)?[\w.?<>[\],\s=@]+?\b" +
            System.Text.RegularExpressions.Regex.Escape(name) + @"\s*[,)=]",
            System.Text.RegularExpressions.RegexOptions.Multiline);

    /// <summary>接线证据所在文件的原文（默认就是声明那个文件）。</summary>
    private static string WiringText(string root, Shape shape) =>
        Read(root, shape.WiringFile ?? shape.File);

    private static string Missing(string text, IEnumerable<string> needles)
    {
        var absent = needles.Where(n => !text.Contains(n, StringComparison.Ordinal)).ToList();

        return absent.Count == 0
            ? null!
            : string.Join("；", absent.Select(n => $"缺原文 `{Shorten(n)}`"));
    }

    private static int CountOccurrences(string text, string needle)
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

    private static string Shorten(string s)
    {
        var one = s.Replace("\n", " ⏎ ", StringComparison.Ordinal).Trim();

        return one.Length <= 72 ? one : one[..72] + "…";
    }

    private static string Read(string root, string relative) =>
        File.ReadAllText(Path.Combine(root, relative)).Replace("\r\n", "\n", StringComparison.Ordinal);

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
}
