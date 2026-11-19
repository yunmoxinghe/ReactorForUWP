using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Microsoft.UI.Reactor.ThemeOverrides.Generator;

/// <summary>
/// Compile-time source generator that turns <c>WinUI2ThemeOverrides.xaml</c>
/// into a C# builder, eliminating the per-startup 467&nbsp;KB XAML text
/// re-parse (<c>XamlReader.Load</c>).
///
/// <list type="bullet">
///   <item>Literal entries (<c>SolidColorBrush</c> / <c>Color</c> /
///   <c>LinearGradientBrush</c> whose colors are hex literals) are emitted as
///   direct C# object construction — zero runtime parse.</item>
///   <item>Entries that depend on a markup extension (e.g.
///   <c>{ThemeResource SystemAccentColorLight2}</c>) or a named color
///   (<c>Transparent</c>) are kept verbatim in a compact XAML fragment parsed
///   once at runtime, so their <b>live</b> theme / high-contrast / accent
///   binding is preserved.</item>
/// </list>
///
/// If the source XAML is unavailable, the generator emits a stub
/// <c>Build() =&gt; null</c> so the runtime falls back to the original embedded
/// resource text parse — the build never breaks and behavior is unchanged.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class ThemeOverridesGenerator : IIncrementalGenerator
{
    private const string Namespace = "Microsoft.UI.Reactor.Compat";
    private const string ClassName = "GeneratedWinUI2ThemeOverrides";
    private const string XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private const string XNs = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly XNamespace Ns = XNamespace.Get(XamlNs);
    private static readonly XNamespace Xns = XNamespace.Get(XNs);
    private static readonly string[] Themes = { "Default", "Light", "HighContrast" };

    /// <summary>
    /// 编译期解析出的画刷：主题名 -> (键, ARGB, 不透明度, 是否字面值)。
    /// 动态画刷（<c>{ThemeResource SystemColor*}</c>）也要登记：运行时据此判断
    /// 「这个键确实属于本主题字典」，从而可以安全地做 O(1) 的 <c>TryGetValue</c>。
    /// </summary>
    private sealed class LiteralBrushTable
    {
        internal readonly List<(string Key, uint Argb, double Opacity, bool IsLiteral)> Default = new();
        internal readonly List<(string Key, uint Argb, double Opacity, bool IsLiteral)> Light = new();
        internal readonly List<(string Key, uint Argb, double Opacity, bool IsLiteral)> HighContrast = new();

        internal List<(string Key, uint Argb, double Opacity, bool IsLiteral)> For(string theme) => theme switch
        {
            "Light" => Light,
            "HighContrast" => HighContrast,
            _ => Default,
        };
    }

    /// <summary>每套主题里 <c>&lt;Color&gt;</c> 条目的键（画刷↔颜色配对用）。</summary>
    private sealed class ColorKeyTable
    {
        internal readonly List<string> Default = new();
        internal readonly List<string> Light = new();
        internal readonly List<string> HighContrast = new();

        internal List<string> For(string theme) => theme switch
        {
            "Light" => Light,
            "HighContrast" => HighContrast,
            _ => Default,
        };
    }


    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // The .xaml (or its .txt copy) is supplied via @(AdditionalFiles) on
        // Reactor.csproj and read here through the public AdditionalText API
        // (no file IO — generators must not touch the disk). UWP's XAML build
        // strips .xaml out of @(AdditionalFiles), so the project feeds a .txt
        // copy that lives in the SOURCE TREE (the analyzer host only loads
        // source-tree additional files, not ones under obj/). If the text is
        // unavailable the generator emits a null stub and the runtime falls back
        // to the embedded-resource parse, so the build and visuals are never
        // broken — only the perf win is skipped.
        var text = context.AdditionalTextsProvider
            .Where(static f =>
            {
                var name = Path.GetFileName(f.Path);
                return string.Equals(name, "WinUI2ThemeOverrides.themegen", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, "WinUI2ThemeOverrides.xaml.txt", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, "WinUI2ThemeOverrides.xaml", StringComparison.OrdinalIgnoreCase);
            })
            .Collect()
            .Select(static (arr, ct) => arr.FirstOrDefault()?.GetText(ct)?.ToString());

        context.RegisterSourceOutput(text, static (spc, xamlText) =>
        {
            var source = Generate(xamlText, spc.CancellationToken);
            spc.AddSource(ClassName + ".g.cs", SourceText.From(source, Encoding.UTF8));
        });
    }

    private static string Generate(string? xamlText, CancellationToken ct)
    {
        var sb = new StringBuilder();
        AppendHeader(sb);

        if (string.IsNullOrWhiteSpace(xamlText))
            return EmitNullBody(sb);

        var literal = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["Default"] = new(),
            ["Light"] = new(),
            ["HighContrast"] = new(),
        };
        var dynamicEls = new Dictionary<string, List<XElement>>(StringComparer.OrdinalIgnoreCase)
        {
            ["Default"] = new(),
            ["Light"] = new(),
            ["HighContrast"] = new(),
        };
        var literalBrushes = new LiteralBrushTable();
        var colorKeys = new ColorKeyTable();
        var entryCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["Default"] = 0,
            ["Light"] = 0,
            ["HighContrast"] = 0,
        };

        try
        {
            var doc = XDocument.Parse(xamlText);
            var root = doc.Root;
            if (root is null || root.Name.LocalName != "ResourceDictionary")
                return EmitNullBody(sb);

            var themeDictionariesEl = root.Elements()
                .FirstOrDefault(e => e.Name.LocalName == "ResourceDictionary.ThemeDictionaries");
            if (themeDictionariesEl is null)
                return EmitNullBody(sb);

            foreach (var themeRd in themeDictionariesEl.Elements())
            {
                if (themeRd.Name.LocalName != "ResourceDictionary")
                    continue;
                var themeKey = themeRd.Attribute(Xns + "Key")?.Value ?? "Default";
                if (!literal.ContainsKey(themeKey))
                    themeKey = "Default";

                var lit = literal[themeKey];
                var dyn = dynamicEls[themeKey];
                var dictVar = ThemeVar(themeKey);

                foreach (var entry in themeRd.Elements())
                {
                    ct.ThrowIfCancellationRequested();
                    // 带 x:Key 的条目才算字典条目（XBF 里的条目数就是这些）。
                    if (entry.Attribute(Xns + "Key") is not null)
                        entryCounts[themeKey] = entryCounts[themeKey] + 1;
                    switch (entry.Name.LocalName)
                    {
                        case "SolidColorBrush":
                            ClassifySolidColorBrush(entry, lit, dyn, dictVar, literalBrushes.For(themeKey));
                            break;
                        case "Color":
                            ClassifyColor(entry, lit, dyn, dictVar, colorKeys.For(themeKey));
                            break;
                        case "LinearGradientBrush":
                            ClassifyLinearGradientBrush(entry, lit, dyn, dictVar);
                            break;
                    }
                }
            }
        }
        catch
        {
            // Any parsing failure -> stub, runtime falls back to text parse.
            return EmitNullBody(sb);
        }

        EmitBuild(sb, literal);
        EmitFragmentAndMerge(sb, dynamicEls);
        EmitLookupTables(sb, literalBrushes, colorKeys, entryCounts);
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static void AppendHeader(StringBuilder sb)
    {
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("// Generated by Reactor.ThemeOverrides.Generator from WinUI2ThemeOverrides.xaml.");
        sb.AppendLine("// Replaces the per-startup 467KB XAML text re-parse with compile-time C#.");
        sb.AppendLine("#nullable enable");
        sb.AppendLine($"namespace {Namespace};");
        sb.AppendLine();
        sb.AppendLine($"internal static class {ClassName}");
        sb.AppendLine("{");
        sb.AppendLine("    // Lightweight startup breakdown, surfaced through WinUI2ThemeResources.ReportKey.");
        sb.AppendLine("    internal static string Diagnostics = \"\";");
    }

    private static string EmitNullBody(StringBuilder sb)
    {
        sb.AppendLine("    internal static global::Windows.UI.Xaml.ResourceDictionary? Build() => null;");
        sb.AppendLine("    internal static void EnsureHighContrast(global::Windows.UI.Xaml.ResourceDictionary root) { }");
        sb.AppendLine("    internal static int ThemeEntryCount(string theme) => -1;");
        sb.AppendLine("    internal static bool TryGetLiteralBrush(string theme, string key, out uint argb, out double opacity) { argb = 0; opacity = 0; return false; }");
        sb.AppendLine("    internal static bool OwnsBrushKey(string theme, string key) => false;");
        sb.AppendLine("    internal static string? FindPairedColorKey(string brushKey) => null;");
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static void EmitBuild(StringBuilder sb, Dictionary<string, List<string>> literal)
    {
        sb.AppendLine("    internal static global::Windows.UI.Xaml.ResourceDictionary? Build()");
        sb.AppendLine("    {");
        sb.AppendLine("        var __sw = global::System.Diagnostics.Stopwatch.StartNew();");
        sb.AppendLine("        var root = new global::Windows.UI.Xaml.ResourceDictionary();");

        foreach (var theme in Themes)
        {
            var v = ThemeVar(theme);
            sb.AppendLine($"        var {v} = new global::Windows.UI.Xaml.ResourceDictionary();");
            // HighContrast 只在系统真的启用高对比时才有意义：启动期不构造它的
            // 字面值，字典先留空占位，由 EnsureHighContrast 按需补装。
            if (!string.Equals(theme, "HighContrast", StringComparison.Ordinal))
                foreach (var line in literal[theme])
                    sb.AppendLine("        " + line);
            sb.AppendLine($"        root.ThemeDictionaries[\"{theme}\"] = {v};");
        }

        sb.AppendLine("        var __tLit = __sw.ElapsedMilliseconds;");
        sb.AppendLine("        MergeThemeResourceFragment(root, __sw, __tLit);");
        sb.AppendLine("        return root;");
        sb.AppendLine("    }");
        sb.AppendLine();

        // 高对比字典的按需补装。启动时它不是「缺键」而是「延迟」：占位字典仍在
        // ThemeDictionaries 里，系统切到高对比时由 WinUI2ThemeResources 调用本方法
        // 填满，再补一次角色别名并失效 ThemeRef 解析缓存。
        sb.AppendLine("    private static bool __hcDone;");
        sb.AppendLine("    internal static void EnsureHighContrast(global::Windows.UI.Xaml.ResourceDictionary root)");
        sb.AppendLine("    {");
        sb.AppendLine("        if (__hcDone) return;");
        sb.AppendLine("        __hcDone = true;");
        sb.AppendLine("        var __sw = global::System.Diagnostics.Stopwatch.StartNew();");
        sb.AppendLine("        if (!(root.ThemeDictionaries[\"HighContrast\"] is global::Windows.UI.Xaml.ResourceDictionary hcDict)) return;");
        foreach (var line in literal["HighContrast"])
            sb.AppendLine("        " + line);
        sb.AppendLine("        var __tLit = __sw.ElapsedMilliseconds;");
        sb.AppendLine("        if (!(global::Windows.UI.Xaml.Markup.XamlReader.Load(HighContrastFragment) is global::Windows.UI.Xaml.ResourceDictionary fragment)) return;");
        sb.AppendLine("        var __tLoad = __sw.ElapsedMilliseconds - __tLit;");
        sb.AppendLine("        if (fragment.ThemeDictionaries[\"HighContrast\"] is global::Windows.UI.Xaml.ResourceDictionary src)");
        sb.AppendLine("            foreach (var entry in src) hcDict[entry.Key] = entry.Value;");
        sb.AppendLine("        Diagnostics += \" hcLit=\" + __tLit + \" hcLoad=\" + __tLoad + \" hcMerge=\" + (__sw.ElapsedMilliseconds - __tLit - __tLoad) + \" hcTotal=\" + __sw.ElapsedMilliseconds;");
        sb.AppendLine("    }");
        sb.AppendLine();
    }

    // ───────────────────────── literal emitters ─────────────────────────

    private static void ClassifySolidColorBrush(
        XElement el, List<string> lit, List<XElement> dyn, string dictVar,
        List<(string Key, uint Argb, double Opacity, bool IsLiteral)> table)
    {
        var key = el.Attribute(Xns + "Key")?.Value;
        if (key is null)
            return;

        var color = el.Attribute("Color")?.Value;
        if (color is null)
        {
            // No Color attribute (element syntax) — keep verbatim to be safe.
            dyn.Add(el);
            table.Add((key, 0, 1.0, false));
            return;
        }
        if (IsMarkup(color) || !color.StartsWith("#", StringComparison.Ordinal))
        {
            // ThemeResource / StaticResource / named color -> live binding.
            dyn.Add(el);
            table.Add((key, 0, 1.0, false));
            return;
        }

        var opacity = el.Attribute("Opacity")?.Value;
        var (a, r, g, b) = ParseHexColor(color);
        var op0 = 1.0;
        var line = new StringBuilder();
        line.Append($"{dictVar}[\"{Escape(key)}\"] = new global::Windows.UI.Xaml.Media.SolidColorBrush {{ Color = global::Windows.UI.ColorHelper.FromArgb(0x{a:X2}, 0x{r:X2}, 0x{g:X2}, 0x{b:X2})");
        if (opacity is not null && double.TryParse(opacity, NumberStyles.Float, CultureInfo.InvariantCulture, out var op))
        {
            op0 = op;
            line.Append($", Opacity = {op.ToString(CultureInfo.InvariantCulture)}");
        }
        line.Append(" };");
        lit.Add(line.ToString());
        // 编译期索引：运行时就查这张表，不再枚举主题字典（见 EmitLookupTables）。
        table.Add((key, ((uint)a << 24) | ((uint)r << 16) | ((uint)g << 8) | b,
            op0, true));
    }

    private static void ClassifyColor(
        XElement el, List<string> lit, List<XElement> dyn, string dictVar,
        List<string> colorKeyTable)
    {
        var key = el.Attribute(Xns + "Key")?.Value;
        if (key is null)
            return;

        var value = el.Value.Trim();
        if (IsMarkup(value) || !value.StartsWith("#", StringComparison.Ordinal))
        {
            // ThemeResource / named color (e.g. "Transparent") -> keep live.
            dyn.Add(el);
            colorKeyTable.Add(key);
            return;
        }

        var (a, r, g, b) = ParseHexColor(value);
        lit.Add($"{dictVar}[\"{Escape(key)}\"] = global::Windows.UI.ColorHelper.FromArgb(0x{a:X2}, 0x{r:X2}, 0x{g:X2}, 0x{b:X2});");
        colorKeyTable.Add(key);
    }

    private static void ClassifyLinearGradientBrush(
        XElement el, List<string> lit, List<XElement> dyn, string dictVar)
    {
        var key = el.Attribute(Xns + "Key")?.Value;
        if (key is null)
            return;

        // A gradient stop bound to a markup extension cannot be a literal; keep
        // the whole brush verbatim so its live binding is preserved.
        var stopsEl = el.Elements().FirstOrDefault(x => x.Name.LocalName == "LinearGradientBrush.GradientStops");
        if (stopsEl is not null)
        {
            foreach (var gs in stopsEl.Elements().Where(x => x.Name.LocalName == "GradientStop"))
            {
                var c = gs.Attribute("Color")?.Value ?? "";
                if (IsMarkup(c) || !c.StartsWith("#", StringComparison.Ordinal))
                {
                    dyn.Add(el);
                    return;
                }
            }
        }

        EmitLinearGradientBrushLiteral(el, lit, dictVar);
    }

    private static void EmitLinearGradientBrushLiteral(XElement el, List<string> lit, string dictVar)
    {
        var mappingEnum = el.Attribute("MappingMode")?.Value == "RelativeToBoundingBox"
            ? "global::Windows.UI.Xaml.Media.BrushMappingMode.RelativeToBoundingBox"
            : "global::Windows.UI.Xaml.Media.BrushMappingMode.Absolute";
        var (sx, sy) = ParsePoint(el.Attribute("StartPoint")?.Value);
        var (ex, ey) = ParsePoint(el.Attribute("EndPoint")?.Value);

        double scaleX = 1, scaleY = 1, centerX = 0, centerY = 0;
        var relEl = el.Elements().FirstOrDefault(x => x.Name.LocalName == "LinearGradientBrush.RelativeTransform");
        var scale = relEl?.Elements().FirstOrDefault(x => x.Name.LocalName == "ScaleTransform");
        if (scale is not null)
        {
            if (scale.Attribute("ScaleX") is { } a) double.TryParse(a.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out scaleX);
            if (scale.Attribute("ScaleY") is { } b) double.TryParse(b.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out scaleY);
            if (scale.Attribute("CenterX") is { } c) double.TryParse(c.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out centerX);
            if (scale.Attribute("CenterY") is { } d) double.TryParse(d.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out centerY);
        }

        var sb = new StringBuilder();
        sb.AppendLine($"{dictVar}[\"{Escape(keyOf(el))}\"] = new global::Windows.UI.Xaml.Media.LinearGradientBrush");
        sb.AppendLine("        {");
        sb.AppendLine($"            MappingMode = {mappingEnum},");
        sb.AppendLine($"            StartPoint = new global::Windows.Foundation.Point({F(sx)}, {F(sy)}),");
        sb.AppendLine($"            EndPoint = new global::Windows.Foundation.Point({F(ex)}, {F(ey)}),");
        sb.AppendLine($"            RelativeTransform = new global::Windows.UI.Xaml.Media.ScaleTransform {{ ScaleX = {F(scaleX)}, ScaleY = {F(scaleY)}, CenterX = {F(centerX)}, CenterY = {F(centerY)} }},");
        sb.AppendLine("            GradientStops =");
        sb.AppendLine("            {");
        var stopsEl = el.Elements().FirstOrDefault(x => x.Name.LocalName == "LinearGradientBrush.GradientStops");
        if (stopsEl is not null)
        {
            foreach (var gs in stopsEl.Elements().Where(x => x.Name.LocalName == "GradientStop"))
            {
                var off = gs.Attribute("Offset")?.Value ?? "0";
                var c = gs.Attribute("Color")?.Value ?? "#00000000";
                var (ga, gr, gg, gb) = ParseHexColor(c);
                double.TryParse(off, NumberStyles.Float, CultureInfo.InvariantCulture, out var offset);
                var stopLine = new StringBuilder();
                stopLine.Append($"                new global::Windows.UI.Xaml.Media.GradientStop {{ Offset = {F(offset)}, Color = global::Windows.UI.ColorHelper.FromArgb(0x{ga:X2}, 0x{gr:X2}, 0x{gg:X2}, 0x{gb:X2})");
                if (gs.Attribute("Opacity") is { } opAttr && double.TryParse(opAttr.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var stopOp))
                    stopLine.Append($", Opacity = {F(stopOp)}");
                stopLine.Append(" },");
                sb.AppendLine(stopLine.ToString());
            }
        }
        sb.AppendLine("            }");
        sb.AppendLine("        };");
        lit.Add(sb.ToString());
    }

    // ───────────────────────── dynamic fragment ─────────────────────────

    private static void EmitFragmentAndMerge(
        StringBuilder sb, Dictionary<string, List<XElement>> dynamicEls)
    {
        static string MakeFragment(string[] themes, Dictionary<string, List<XElement>> els)
        {
            return new XElement(Ns + "ResourceDictionary",
                new XAttribute(XNamespace.Xmlns + "x", XNs),
                new XElement(Ns + "ResourceDictionary.ThemeDictionaries",
                    themes.Select(theme => (object)new XElement(Ns + "ResourceDictionary",
                        new XAttribute(Xns + "Key", theme),
                        els[theme])))).ToString(SaveOptions.DisableFormatting);
        }

        void EmitConst(string name, string text)
        {
            sb.AppendLine($"    private const string {name} = @\"");
            // Inside a verbatim string literal every double-quote must be doubled.
            sb.Append(text.Replace("\"", "\"\""));
            sb.AppendLine("\";");
            sb.AppendLine();
        }

        // 启动片段只含 Default / Light 的动态条目（约 230 条）。
        EmitConst("ThemeResourceFragment", MakeFragment(new[] { "Default", "Light" }, dynamicEls));

        // HighContrast 的 1097 个 {ThemeResource SystemColor*} 条目只在系统启用
        // 高对比时才会被查到，启动期解析并逐条合并不产生任何可见收益。拆成独立
        // 片段，由 EnsureHighContrast 在系统确实处于高对比（或运行中切过去）时
        // 一次性补装。
        sb.AppendLine("    // HighContrast: deferred until the OS actually runs in high contrast.");
        EmitConst("HighContrastFragment", MakeFragment(new[] { "HighContrast" }, dynamicEls));

        sb.AppendLine("    private static void MergeThemeResourceFragment(global::Windows.UI.Xaml.ResourceDictionary root, global::System.Diagnostics.Stopwatch sw, long tLit)");
        sb.AppendLine("    {");
        sb.AppendLine("        var __t0 = sw.ElapsedMilliseconds;");
        sb.AppendLine("        if (!(global::Windows.UI.Xaml.Markup.XamlReader.Load(ThemeResourceFragment) is global::Windows.UI.Xaml.ResourceDictionary fragment))");
        sb.AppendLine("        {");
        sb.AppendLine("            Diagnostics = \"fragLoad=FAILED lit=\" + tLit;");
        sb.AppendLine("            return;");
        sb.AppendLine("        }");
        sb.AppendLine("        var __tLoad = sw.ElapsedMilliseconds - __t0;");
        sb.AppendLine("        foreach (var theme in new[] { \"Default\", \"Light\" })");
        sb.AppendLine("        {");
        sb.AppendLine("            if (!(fragment.ThemeDictionaries[theme] is global::Windows.UI.Xaml.ResourceDictionary src)) continue;");
        sb.AppendLine("            if (!(root.ThemeDictionaries[theme] is global::Windows.UI.Xaml.ResourceDictionary dst)) continue;");
        sb.AppendLine("            foreach (var entry in src)");
        sb.AppendLine("            {");
        sb.AppendLine("                dst[entry.Key] = entry.Value;");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
        sb.AppendLine("        var __tMerge = sw.ElapsedMilliseconds - __t0 - __tLoad;");
        sb.AppendLine("        Diagnostics = \"lit=\" + tLit + \" fragLoad=\" + __tLoad + \" fragMerge=\" + __tMerge + \" buildTotal=\" + sw.ElapsedMilliseconds;");
        sb.AppendLine("    }");
    }

    // ───────────────────────── compile-time lookup tables ─────────────────────────

    /// <summary>
    /// 把「主题名 -> 字面画刷的 ARGB/不透明度」和「颜色键集合」在编译期固化下来。
    /// </summary>
    /// <remarks>
    /// <para>动机：启动期要在三份主题子字典（Default 1718 / Light 1283 /
    /// HighContrast 1372 条）里查 20 个角色别名的语义画刷。每个条目都要跨一次
    /// WinRT 边界，全表枚举一次就是 4000+ 次跨界调用；实测这一段在 XBF 路径上
    /// 占 187 ms、在生成路径上占 93 ms。</para>
    /// <para>但这些语义画刷的颜色在 WinUI 2.8 上游主题文件里就是<b>字面量</b>
    /// （Default / Light 两套），编译期已经解析过一次，完全没必要再在运行时
    /// 枚举。HighContrast 的语义画刷是 <c>{ThemeResource SystemColor*}</c>，
    /// 不是字面值，那一套仍然走运行时查找——但只有系统真的启用高对比时才会用到。</para>
    /// <para>颜色↔画刷配对（<c>XxxBrush</c> ↔ <c>Xxx</c>）同理：哪些键是
    /// <c>&lt;Color&gt;</c> 条目，编译期就知道，不必每次配对都全表枚举。</para>
    /// </remarks>
    private static void EmitLookupTables(
        StringBuilder sb,
        LiteralBrushTable brushes,
        ColorKeyTable colorKeys,
        Dictionary<string, int> entryCounts)
    {
        sb.AppendLine("    // ── compile-time theme lookup tables (see ThemeOverridesGenerator) ──");
        sb.AppendLine();

        foreach (var theme in Themes)
        {
            var varName = theme switch
            {
                "Light" => "__litLight",
                "HighContrast" => "__litHighContrast",
                _ => "__litDefault",
            };
            var rows = brushes.For(theme)
                .OrderBy(e => e.Key, StringComparer.Ordinal)
                .ToList();
            sb.AppendLine($"    private static readonly (string Key, uint Argb, double Opacity, bool IsLiteral)[] {varName} =");
            sb.AppendLine("        new (string Key, uint Argb, double Opacity, bool IsLiteral)[]");
            sb.AppendLine("        {");
            foreach (var row in rows)
            {
                sb.AppendLine($"            (\"{Escape(row.Key)}\", 0x{row.Argb:X8}u, {FD(row.Opacity)}, {(row.IsLiteral ? "true" : "false")}),");
            }
            sb.AppendLine("        };");
            sb.AppendLine();
        }

        // 颜色键：三套主题的并集（配对只看「这个颜色键存不存在」）。
        var allColorKeys = colorKeys.Default
            .Concat(colorKeys.Light)
            .Concat(colorKeys.HighContrast)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();
        sb.AppendLine("    private static readonly string[] __colorKeys = new string[]");
        sb.AppendLine("    {");
        foreach (var key in allColorKeys)
            sb.AppendLine($"        \"{Escape(key)}\",");
        sb.AppendLine("    };");
        sb.AppendLine();

        sb.AppendLine("    // 每套主题的条目总数（带 x:Key 的元素）。运行时用它判断");
        sb.AppendLine("    // 「这份主题字典是不是完整的」：完整时 TryGetValue 不会回退到");
        sb.AppendLine("    // 应用作用域，可以安全地做 O(1) 查找。");
        sb.AppendLine($"    private static readonly int[] __themeEntryCounts = new int[] {{ {entryCounts["Default"]}, {entryCounts["Light"]}, {entryCounts["HighContrast"]} }};");
        sb.AppendLine();

        sb.AppendLine("    internal static int ThemeEntryCount(string theme) => theme switch");
        sb.AppendLine("    {");
        sb.AppendLine("        \"Light\" => __themeEntryCounts[1],");
        sb.AppendLine("        \"HighContrast\" => __themeEntryCounts[2],");
        sb.AppendLine("        _ => __themeEntryCounts[0],");
        sb.AppendLine("    };");
        sb.AppendLine();

        sb.AppendLine("    /// <summary>编译期已知的字面画刷颜色；查不到说明该键是动态的（ThemeResource）。</summary>");
        sb.AppendLine("    internal static bool TryGetLiteralBrush(string theme, string key, out uint argb, out double opacity)");
        sb.AppendLine("    {");
        sb.AppendLine("        var table = theme switch");
        sb.AppendLine("        {");
        sb.AppendLine("            \"Light\" => __litLight,");
        sb.AppendLine("            \"HighContrast\" => __litHighContrast,");
        sb.AppendLine("            _ => __litDefault,");
        sb.AppendLine("        };");
        sb.AppendLine("        int lo = 0, hi = table.Length - 1;");
        sb.AppendLine("        while (lo <= hi)");
        sb.AppendLine("        {");
        sb.AppendLine("            int mid = lo + ((hi - lo) >> 1);");
        sb.AppendLine("            int cmp = string.CompareOrdinal(table[mid].Key, key);");
        sb.AppendLine("            if (cmp == 0)");
        sb.AppendLine("            {");
        sb.AppendLine("                if (!table[mid].IsLiteral) { argb = 0; opacity = 0; return false; }");
        sb.AppendLine("                argb = table[mid].Argb;");
        sb.AppendLine("                opacity = table[mid].Opacity;");
        sb.AppendLine("                return true;");
        sb.AppendLine("            }");
        sb.AppendLine("            if (cmp < 0) lo = mid + 1; else hi = mid - 1;");
        sb.AppendLine("        }");
        sb.AppendLine("        argb = 0;");
        sb.AppendLine("        opacity = 0;");
        sb.AppendLine("        return false;");
        sb.AppendLine("    }");
        sb.AppendLine();

        sb.AppendLine("    /// <summary>该主题字典里是否定义了这个画刷键（字面或动态都算）。</summary>");
        sb.AppendLine("    internal static bool OwnsBrushKey(string theme, string key)");
        sb.AppendLine("    {");
        sb.AppendLine("        var table = theme switch");
        sb.AppendLine("        {");
        sb.AppendLine("            \"Light\" => __litLight,");
        sb.AppendLine("            \"HighContrast\" => __litHighContrast,");
        sb.AppendLine("            _ => __litDefault,");
        sb.AppendLine("        };");
        sb.AppendLine("        int lo = 0, hi = table.Length - 1;");
        sb.AppendLine("        while (lo <= hi)");
        sb.AppendLine("        {");
        sb.AppendLine("            int mid = lo + ((hi - lo) >> 1);");
        sb.AppendLine("            int cmp = string.CompareOrdinal(table[mid].Key, key);");
        sb.AppendLine("            if (cmp == 0) return true;");
        sb.AppendLine("            if (cmp < 0) lo = mid + 1; else hi = mid - 1;");
        sb.AppendLine("        }");
        sb.AppendLine("        return false;");
        sb.AppendLine("    }");
        sb.AppendLine();

        sb.AppendLine("    /// <summary>画刷键到同名颜色键的配对（XxxBrush -> Xxx）；没有配对返回 null。</summary>");
        sb.AppendLine("    internal static string? FindPairedColorKey(string brushKey)");
        sb.AppendLine("    {");
        sb.AppendLine("        const string suffix = \"Brush\";");
        sb.AppendLine("        if (!brushKey.EndsWith(suffix, System.StringComparison.Ordinal)) return null;");
        sb.AppendLine("        var colorKey = brushKey.Substring(0, brushKey.Length - suffix.Length);");
        sb.AppendLine("        int lo = 0, hi = __colorKeys.Length - 1;");
        sb.AppendLine("        while (lo <= hi)");
        sb.AppendLine("        {");
        sb.AppendLine("            int mid = lo + ((hi - lo) >> 1);");
        sb.AppendLine("            int cmp = string.CompareOrdinal(__colorKeys[mid], colorKey);");
        sb.AppendLine("            if (cmp == 0) return colorKey;");
        sb.AppendLine("            if (cmp < 0) lo = mid + 1; else hi = mid - 1;");
        sb.AppendLine("        }");
        sb.AppendLine("        return null;");
        sb.AppendLine("    }");
        sb.AppendLine();
    }

    // ───────────────────────── helpers ─────────────────────────

    private static bool IsMarkup(string s) => s.Length > 0 && (s[0] == '{' || s[0] == '}');

    private static string keyOf(XElement el) => el.Attribute(Xns + "Key")?.Value ?? "";

    private static string ThemeVar(string theme) => theme switch
    {
        "Light" => "lightDict",
        "HighContrast" => "hcDict",
        _ => "defaultDict",
    };

    private static (byte A, byte R, byte G, byte B) ParseHexColor(string hex)
    {
        hex = hex.TrimStart('#');
        switch (hex.Length)
        {
            case 3:
                // #RGB -> #RRGGBB (each digit doubled by HalfHex).
                return (255,
                    HalfHex(hex[0]),
                    HalfHex(hex[1]),
                    HalfHex(hex[2]));
            case 4:
                // #ARGB -> #AARRGGBB.
                return (
                    HalfHex(hex[0]),
                    HalfHex(hex[1]),
                    HalfHex(hex[2]),
                    HalfHex(hex[3]));
            case 6:
                return (255,
                    byte.Parse(hex.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                    byte.Parse(hex.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                    byte.Parse(hex.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
            case >= 8:
                return (
                    byte.Parse(hex.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                    byte.Parse(hex.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                    byte.Parse(hex.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                    byte.Parse(hex.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
            default:
                return (255, 0, 0, 0);
        }
    }

    private static byte HalfHex(char c) =>
        byte.Parse(c.ToString() + c, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    private static (double X, double Y) ParsePoint(string? s)
    {
        if (s is null)
            return (0, 0);
        var parts = s.Split(',');
        double x = 0, y = 0;
        if (parts.Length >= 1) double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x);
        if (parts.Length >= 2) double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y);
        return (x, y);
    }

    private static string F(double d) => d.ToString(CultureInfo.InvariantCulture);

    /// <summary>double 字面量（带 d 后缀，避免和 int 混淆）。</summary>
    private static string FD(double d) => d.ToString("R", CultureInfo.InvariantCulture) + "d";

    private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
}
