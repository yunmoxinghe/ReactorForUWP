using System;
using System.Text;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace Microsoft.UI.Reactor.Compat;

/// <summary>
/// WinUI 2 主题画刷诊断（只读）。
/// </summary>
/// <remarks>
/// <para>历史：本类型曾承担「把 Default / Light 两套字典的画刷统一成自建共享实例、
/// 主题切换时原地写 <c>Color</c>，并在首次切换时遍历可视树回绑旧实例」的补丁。
/// 该路径已按「与 WinUI 2 原生机制对齐」的决策退场：WinUI 2 的主题资源是每个
/// 主题各自一套 Brush 实例，主题切换应由 <c>{ThemeResource}</c> 的原生重求值完成，
/// 框架不再改写共享画刷、也不再遍历可视树。</para>
///
/// <para>现在只保留启动期一次性诊断：统计两套主题字典里可配对的
/// <c>XxxBrush</c> / <c>Xxx</c> 数量，以及示例键的当前解析值，写入
/// <see cref="ReportKey"/> 供 Gallery 启动日志读取。不建实例、不改字典、不注册任何状态。</para>
/// </remarks>
internal static class WinUI2ThemeBrushRepair
{
    internal const string ReportKey = "Reactor.WinUI2ThemeBrushRepair";

    // HighContrast 不参与：它的画刷是 SystemColor* 系统画刷（跟随高对比度调色板）。
    private static readonly string[] ThemeNames = { "Default", "Light" };

    private const string SampleKey = "TextFillColorPrimaryBrush";

    /// <summary>
    /// 在 XamlControlsResources 已合并进应用资源之后调用。只写诊断报告，幂等。
    /// </summary>
    internal static void Apply(ResourceDictionary appResources)
    {
        if (appResources is null) return;
        if (appResources.TryGetValue(ReportKey, out _)) return;

        var report = new StringBuilder();
        var brushKeys = 0;
        var pairedColorKeys = 0;

        foreach (var merged in appResources.MergedDictionaries)
        {
            if (merged is not global::Microsoft.UI.Xaml.Controls.XamlControlsResources controlsResources)
                continue;

            foreach (var theme in ThemeNames)
            {
                var themed = FindThemeDictionary(controlsResources, theme);
                if (themed is null) { report.Append($"{theme}:missing "); continue; }

                var keys = 0;
                var paired = 0;
                foreach (var item in themed)
                {
                    if (item.Key is not string key || !key.EndsWith("Brush", StringComparison.Ordinal))
                        continue;
                    if (item.Value is not SolidColorBrush) continue;
                    keys++;
                    var colorKey = key.Substring(0, key.Length - "Brush".Length);
                    if (themed.TryGetValue(colorKey, out var rawColor) && rawColor is Color)
                        paired++;
                }

                brushKeys += keys;
                pairedColorKeys += paired;
                report.Append($"{theme}:brushes={keys},paired={paired} ");
            }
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

        foreach (var merged in resources.MergedDictionaries)
        {
            if (TryResolveSample(merged, key, out brush)) return true;
        }

        brush = null!;
        return false;
    }
}
