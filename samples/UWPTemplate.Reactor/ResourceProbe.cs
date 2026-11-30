using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Windows.Storage;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Markup;
using WinUI = Microsoft.UI.Xaml.Controls;

namespace UwpTemplateReactor;

/// <summary>
/// 默认关闭的 XAML 资源自检：LocalState 放 <c>resource-probe.on</c> 时，
/// 首帧渲染前把根 XBF、主题字典、样例实际使用的命名样式、元数据 provider
/// 与 XamlReader 解析结果写入 <c>resource-probe.log</c>。
/// 只读，不写 Application.Resources、不改控件树；用于 AOT 下复核资源是否真的可用。
/// </summary>
internal static class ResourceProbe
{
    private static bool _ran;

    private static string LogPath
    {
        get
        {
            try { return Path.Combine(ApplicationData.Current.LocalFolder.Path, "resource-probe.log"); }
            catch { return Path.Combine(Path.GetTempPath(), "resource-probe.log"); }
        }
    }

    private static void Log(string line)
    {
        try { File.AppendAllText(LogPath, $"{DateTimeOffset.Now:O} {line}{Environment.NewLine}"); }
        catch { /* 自检不能改变被测进程行为 */ }
    }

    public static void TryRun()
    {
        if (_ran) return;
        _ran = true;

        try
        {
            var marker = Path.Combine(ApplicationData.Current.LocalFolder.Path, "resource-probe.on");
            if (!File.Exists(marker)) return;
        }
        catch { return; }

        Log("=== RESOURCE_PROBE BEGIN ===");
        try { Probe(); }
        catch (Exception ex) { Log($"PROBE FAIL type={ex.GetType().FullName} hr=0x{ex.HResult:X8} msg={OneLine(ex.Message)}"); }
        Log("=== RESOURCE_PROBE END ===");
    }

    private static string OneLine(string? s)
        => (s ?? "").Replace("\r", " ").Replace("\n", " ");

    private static void Probe()
    {
        var res = Application.Current.Resources;
        Log($"RES type={res.GetType().FullName} isXcr={res is WinUI.XamlControlsResources} merged={res.MergedDictionaries.Count}");
        if (res is WinUI.XamlControlsResources xcr)
            Log($"RES CONTROLS_VERSION={xcr.ControlsResourcesVersion}");

        for (var i = 0; i < res.MergedDictionaries.Count; i++)
        {
            var d = res.MergedDictionaries[i];
            Log($"MERGED[{i}] type={d?.GetType().FullName ?? "null"} isXcr={d is WinUI.XamlControlsResources} count={d?.Count ?? -1}");
        }

        Log($"THEME KEYS={string.Join("|", res.ThemeDictionaries.Keys.Select(k => k?.ToString() ?? "null"))}");
        foreach (var key in new object[] { "Default", "Light", "Dark", "HighContrast" })
        {
            if (res.ThemeDictionaries.TryGetValue(key, out var boxed) && boxed is ResourceDictionary dict)
                Log($"THEME[{key}] count={dict.Count}");
            else
                Log($"THEME[{key}] MISSING");
        }

        foreach (var key in new[]
                 {
                     "BodyTextBlockStyle", "BodyStrongTextBlockStyle", "SubtitleTextBlockStyle",
                     "CaptionTextBlockStyle", "AccentButtonStyle", "DefaultButtonStyle",
                     "SubtleButtonStyle", "TitleBarBackButtonStyle", "TitleBarPaneToggleButtonStyle",
                     "ApplicationPageBackgroundThemeBrush", "ButtonBackground",
                     "TextControlForeground", "ControlCornerRadius",
                 })
        {
            var top = res.TryGetValue(key, out var value);
            var hits = new List<string>();
            foreach (var themeKey in new object[] { "Default", "Light", "Dark", "HighContrast" })
            {
                if (res.ThemeDictionaries.TryGetValue(themeKey, out var boxed)
                    && boxed is ResourceDictionary dict
                    && dict.TryGetValue(key, out var themed))
                {
                    hits.Add($"{themeKey}:{themed?.GetType().Name ?? "null"}");
                }
            }
            Log($"NAMED[{key}] top={top} type={(top ? value?.GetType().FullName ?? "null" : "-")} themes={(hits.Count == 0 ? "-" : string.Join(",", hits))}");
        }

        if (Application.Current is IXamlMetadataProvider provider)
        {
            try
            {
                var xmlns = provider.GetXmlnsDefinitions();
                Log($"META XMLNS raw={(xmlns is null ? "NULL" : "len=" + xmlns.Length)}");
                if (xmlns is not null)
                    Log($"META XMLNS values={string.Join("|", xmlns.Select(d => d.XmlNamespace))}");
            }
            catch (Exception ex) { Log($"META XMLNS FAIL hr=0x{ex.HResult:X8}"); }

            foreach (var name in new[]
                     {
                         "Microsoft.UI.Xaml.Controls.NavigationView",
                         "Microsoft.UI.Xaml.Controls.InfoBar",
                         "Microsoft.UI.Xaml.Controls.XamlControlsResources",
                     })
            {
                try { Log($"META TYPE[{name}] resolved={provider.GetXamlType(name) is not null}"); }
                catch (Exception ex) { Log($"META TYPE[{name}] FAIL hr=0x{ex.HResult:X8}"); }
            }
        }

        ProbeXamlReader(
            "TEXTBLOCK_BODYSTRONG",
            "<TextBlock xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
            "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' " +
            "Style='{StaticResource BodyStrongTextBlockStyle}' Text='probe'/>");
        ProbeXamlReader(
            "MUX_BUTTON_DEFAULT",
            "<mux:Button xmlns:mux='using:Microsoft.UI.Xaml.Controls' " +
            "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
            "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' " +
            "Style='{StaticResource DefaultButtonStyle}' Content='probe'/>");
    }

    private static void ProbeXamlReader(string label, string xaml)
    {
        try
        {
            var obj = XamlReader.Load(xaml);
            Log($"XAMLREADER[{label}] OK type={obj?.GetType().FullName ?? "null"}");
        }
        catch (Exception ex)
        {
            Log($"XAMLREADER[{label}] FAIL hr=0x{ex.HResult:X8} {ex.GetType().Name} msg={OneLine(ex.Message)}");
        }
    }
}
