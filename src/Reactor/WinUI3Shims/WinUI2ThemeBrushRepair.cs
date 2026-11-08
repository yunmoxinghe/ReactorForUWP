using System;
using System.Text;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace Microsoft.UI.Reactor.Compat;

/// <summary>
/// WinUI 2 主题画刷修复：把被错误物化的语义画刷按「每主题字面 Color」重建并覆盖。
/// </summary>
/// <remarks>
/// <para><b>故障机理</b>（2026-11-08 实测）：WinUI 2.8 的
/// <c>Common_themeresources_any.xaml</c> 在 <c>ThemeDictionaries</c> 内用
/// <c>&lt;SolidColorBrush Color="{StaticResource Xxx}"/&gt;</c> 引用同字典的 Color 标记。
/// 在当前 UWP 运行环境里，这条 <c>StaticResource</c> 会按外层（Default，暗色）作用域
/// 求值并固化，于是 <c>Light</c> 字典里的画刷虽然键在 Light 字典、颜色却是 Default 的：
/// 实测 <c>Light.TextFillColorPrimary=#E4000000</c> 而
/// <c>Light.TextFillColorPrimaryBrush=#FFFFFFFF</c>（与 Default 字典不是同一实例）。
/// 由于画刷已被固化，元素切到 Light 后无论原生 <c>{ThemeResource}</c> 还是
/// <c>ThemeRef</c> 都拿到白色。</para>
///
/// <para><b>修法</b>：同一主题字典里的 Color 标记本身是字面值（未被污染），只是画刷
/// 引用链坏了。启动期按 (主题 × <c>XxxBrush</c> → 同字典 <c>Xxx</c>) 逐条重建
/// <see cref="SolidColorBrush"/>（<b>字面 Color，不用 StaticResource 别名</b>），装进一个
/// 自包含 <see cref="ResourceDictionary"/> 并合并到
/// <see cref="Application.Resources"/>（后合并者优先，与 XAML 原生查找顺序一致）。
/// 这样平台原有画刷不被改写，主题切换仍由 <c>{ThemeResource}</c> / 元素级
/// <c>RequestedTheme</c> 的原生重求值完成，只是取到的实例改成颜色正确的字面画刷。</para>
///
/// <para><b>历史</b>：本类型曾承担「两套字典统一成自建共享实例 + 切换时原地写 Color +
/// 首次切换遍历可视树回绑」的补丁；该补丁随 <c>e2ada18</c> 退场。它之所以能兜住，
/// 是因为改写了平台画刷实例本身的 <c>Color</c>；本次改为在字典层用正确字面值覆盖，
/// 不再依赖任何原地改色或树遍历。</para>
///
/// <para>同时发布只读诊断到 <see cref="ReportKey"/>（两套字典的可配对数 + 覆盖条数 +
/// 示例键解析值），供 Gallery 启动日志核对。</para>
/// </remarks>
internal static class WinUI2ThemeBrushRepair
{
    internal const string ReportKey = "Reactor.WinUI2ThemeBrushRepair";

    /// <summary>字面画刷覆盖字典的幂等标记。</summary>
    internal const string OverrideMarkerKey = "Reactor.ThemeBrushes.LiteralOverrides";

    /// <summary>覆盖结果摘要（每主题多少条）。</summary>
    internal const string OverrideSummaryKey = "Reactor.ThemeBrushes.LiteralOverrides.Summary";

    private const string BrushSuffix = "Brush";

    // 只覆盖 Dark（Default）与 Light。HighContrast 字典里画刷的颜色来自
    // SystemColor* 系统色（跟随高对比度调色板），本环境实测无可配对的 Color 标记，
    // 保持平台实例不动。
    private static readonly string[] ThemeNames = { "Default", "Light" };

    private const string SampleKey = "TextFillColorPrimaryBrush";

    /// <summary>
    /// 在 XamlControlsResources 已合并进应用资源之后调用。先合并字面画刷覆盖字典，
    /// 再写诊断报告。幂等。
    /// </summary>
    internal static void Apply(ResourceDictionary appResources)
    {
        if (appResources is null) return;
        if (appResources.TryGetValue(ReportKey, out _)) return;

        var report = new StringBuilder();
        var brushKeys = 0;
        var pairedColorKeys = 0;
        var controlsResources = FindXamlControlsResources(appResources);

        if (controlsResources is not null)
        {
            foreach (var theme in ThemeNames)
            {
                var themed = FindThemeDictionary(controlsResources, theme);
                if (themed is null) { report.Append($"{theme}:missing "); continue; }

                var keys = 0;
                var paired = 0;
                foreach (var item in themed)
                {
                    if (item.Key is not string key || !key.EndsWith(BrushSuffix, StringComparison.Ordinal))
                        continue;
                    if (item.Value is not SolidColorBrush) continue;
                    keys++;
                    var colorKey = ColorKeyForBrushKey(key);
                    if (colorKey is not null && themed.TryGetValue(colorKey, out var rawColor) && rawColor is Color)
                        paired++;
                }

                brushKeys += keys;
                pairedColorKeys += paired;
                report.Append($"{theme}:brushes={keys},paired={paired} ");
            }

            report.Append(MergeLiteralOverrides(appResources, controlsResources)).Append(' ');
        }

        string? sample = null;
        if (TryResolveSample(appResources, SampleKey, out var sampleBrush))
            sample = sampleBrush.Color.ToString();

        report.Append($"paired={pairedColorKeys}/{brushKeys} {SampleKey}={sample ?? "missing"}");
        var result = report.Length == 0 ? "no-xamlcontrolsresources" : report.ToString().TrimEnd();
        try { appResources[ReportKey] = result; }
        catch (Exception)
        {
            // 只诊断：写入失败不影响任何行为。
        }
    }

    /// <summary>
    /// 按「每主题字面 Color」重建语义画刷并合并进应用资源。返回摘要字符串。
    /// </summary>
    private static string MergeLiteralOverrides(
        ResourceDictionary appResources,
        global::Microsoft.UI.Xaml.Controls.XamlControlsResources controlsResources)
    {
        var bundle = new ResourceDictionary();
        bundle[OverrideMarkerKey] = true;

        var summary = new StringBuilder();
        foreach (var theme in ThemeNames)
        {
            var themed = FindThemeDictionary(controlsResources, theme);
            if (themed is null) { summary.Append($"{theme}:missing "); continue; }

            var overrides = new ResourceDictionary();
            foreach (var item in themed)
            {
                if (item.Key is not string key || !key.EndsWith(BrushSuffix, StringComparison.Ordinal))
                    continue;

                // 同主题字典里的 Color 标记是字面值，是这里唯一可信的颜色来源。
                var colorKey = ColorKeyForBrushKey(key);
                if (colorKey is null) continue;
                if (!themed.TryGetValue(colorKey, out var rawColor) || rawColor is not Color color)
                    continue;

                overrides[key] = new SolidColorBrush(color);
            }

            if (overrides.Count > 0)
                bundle.ThemeDictionaries[theme] = overrides;
            summary.Append($"{theme}:literal={overrides.Count} ");
        }

        var text = summary.ToString().TrimEnd();
        try
        {
            bundle[OverrideSummaryKey] = text;
            appResources.MergedDictionaries.Add(bundle);
        }
        catch (Exception)
        {
            // 合并失败：不做任何替换，保持平台原样（诊断报告里仍会写 no-override）。
            return "override=failed";
        }
        return "override=" + text.Replace(' ', ',');
    }

    /// <summary>
    /// <c>XxxBrush</c> → <c>Xxx</c>；非 <c>*Brush</c> 键返回 null。
    /// </summary>
    private static string? ColorKeyForBrushKey(string brushKey)
        => brushKey.EndsWith(BrushSuffix, StringComparison.Ordinal)
            ? brushKey.Substring(0, brushKey.Length - BrushSuffix.Length)
            : null;

    /// <summary>
    /// 资源树里是否存在该主题的 Color 标记：供 ResourceOverrides 的绑定化判断
    /// 「这个画刷键能否写成 <c>{ThemeResource 颜色键}</c>」。
    /// </summary>
    internal static string? FindPairedColorKey(string brushKey)
    {
        var colorKey = ColorKeyForBrushKey(brushKey);
        if (colorKey is null) return null;

        var resources = Application.Current?.Resources;
        if (resources is null) return null;

        return HasThemeColorToken(resources, colorKey, "Default") || HasThemeColorToken(resources, colorKey, "Light")
            ? colorKey
            : null;
    }

    private static bool HasThemeColorToken(ResourceDictionary resources, string key, string theme, int depth = 0)
    {
        if (depth > 4) return false;

        foreach (var entry in resources.ThemeDictionaries)
        {
            if (!string.Equals(entry.Key?.ToString(), theme, StringComparison.OrdinalIgnoreCase))
                continue;
            if (entry.Value is ResourceDictionary themed
                && themed.TryGetValue(key, out var value)
                && value is Color)
                return true;
        }

        // 与 XAML 原生一致：后合并的字典优先。
        var merged = resources.MergedDictionaries;
        for (var i = merged.Count - 1; i >= 0; i--)
        {
            if (HasThemeColorToken(merged[i], key, theme, depth + 1)) return true;
        }
        return false;
    }

    private static global::Microsoft.UI.Xaml.Controls.XamlControlsResources? FindXamlControlsResources(
        ResourceDictionary resources)
    {
        foreach (var merged in resources.MergedDictionaries)
        {
            if (merged is global::Microsoft.UI.Xaml.Controls.XamlControlsResources found) return found;
        }
        return null;
    }

    private static ResourceDictionary? FindThemeDictionary(
        global::Microsoft.UI.Xaml.Controls.XamlControlsResources controlsResources, string theme)
    {
        foreach (var entry in controlsResources.ThemeDictionaries)
        {
            if (string.Equals(entry.Key?.ToString(), theme, StringComparison.OrdinalIgnoreCase))
                return entry.Value as ResourceDictionary;
        }
        return null;
    }

    private static bool TryResolveSample(ResourceDictionary resources, string key, out SolidColorBrush brush)
    {
        if (resources.TryGetValue(key, out var value) && value is SolidColorBrush resolved)
        {
            brush = resolved;
            return true;
        }

        // 与 XAML 原生一致：后合并的字典优先，所以倒序找。
        var merged = resources.MergedDictionaries;
        for (var i = merged.Count - 1; i >= 0; i--)
        {
            if (TryResolveSample(merged[i], key, out brush)) return true;
        }

        brush = null!;
        return false;
    }
}
