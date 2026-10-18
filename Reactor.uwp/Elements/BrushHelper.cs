using System;
using System.Collections.Concurrent;
using Windows.UI.Xaml.Media;

namespace Microsoft.UI.Reactor;

/// <summary>
/// 颜色串与画笔的解析工具：支持颜色名（<c>red</c> / <c>lightgray</c> …）、
/// 十六进制（<c>#RRGGBB</c>、<c>#AARRGGBB</c>）以及直接给 <see cref="Windows.UI.Color"/>。
/// </summary>
/// <remarks>
/// 逐字对齐官方 <c>src/Reactor/Elements/BrushHelper.cs:14-76</c>（含两处刻意的取舍）：
/// <list type="bullet">
/// <item>解析出的 <see cref="Windows.UI.Color"/> 按串缓存（不可变值类型，共享安全），
/// 但 <see cref="Parse"/> 每次返回<b>新的</b> <see cref="SolidColorBrush"/>——画笔是
/// <see cref="DependencyObject"/>，有线程亲和且 <c>Color</c>/<c>Opacity</c> 可变，
/// 一个实例不能在多个控件之间共享。</item>
/// <item>缓存键用 <see cref="StringComparer.OrdinalIgnoreCase"/>：<c>"Red"</c> 与
/// <c>"red"</c>、<c>"#FF0000"</c> 与 <c>"#ff0000"</c> 命中同一条，不再重复建条目。
/// 之所以能这么折：大小写折叠前的匹配本身是大小写不敏感的（颜色名先转小写、
/// 十六进制解析不分大小写），所以折叠键与旧的不折叠键结果一致。</item>
/// </list>
/// 认不出来的串一律退成灰色（与颜色名退路一致），<b>不抛</b>——官方如此，
/// 为的是示例里一处写错颜色串不该把整棵树打断。
/// </remarks>
public static class BrushHelper
{
    private static readonly ConcurrentDictionary<string, Windows.UI.Color> ColorCache =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>把颜色串解析成一次调用独占的新 <see cref="SolidColorBrush"/>。</summary>
    public static SolidColorBrush Parse(string color) => new(ParseColor(color));

    /// <summary>把颜色串解析成 <see cref="Windows.UI.Color"/>；同一串复用缓存，不重复分配。</summary>
    internal static Windows.UI.Color ParseColor(string color) =>
        ColorCache.GetOrAdd(color, static c => c.ToLowerInvariant() switch
        {
            "red" => Windows.UI.Color.FromArgb(255, 255, 0, 0),
            "green" => Windows.UI.Color.FromArgb(255, 0, 128, 0),
            "blue" => Windows.UI.Color.FromArgb(255, 0, 0, 255),
            "white" => Windows.UI.Color.FromArgb(255, 255, 255, 255),
            "black" => Windows.UI.Color.FromArgb(255, 0, 0, 0),
            "gray" or "grey" => Windows.UI.Color.FromArgb(255, 128, 128, 128),
            "lightgray" or "lightgrey" => Windows.UI.Color.FromArgb(255, 211, 211, 211),
            "transparent" => Windows.UI.Color.FromArgb(0, 0, 0, 0),
            _ when c.StartsWith('#') => ParseHex(c),
            _ => Windows.UI.Color.FromArgb(255, 128, 128, 128),
        });

    /// <summary>解析 <c>#RGB</c> 之外的两种十六进制：<c>#RRGGBB</c> 与 <c>#AARRGGBB</c>。</summary>
    internal static Windows.UI.Color ParseHex(string hex)
    {
        hex = hex.TrimStart('#');

        if (hex.Length == 6
            && byte.TryParse(hex[0..2], System.Globalization.NumberStyles.HexNumber, null, out var r6)
            && byte.TryParse(hex[2..4], System.Globalization.NumberStyles.HexNumber, null, out var g6)
            && byte.TryParse(hex[4..6], System.Globalization.NumberStyles.HexNumber, null, out var b6))
        {
            return Windows.UI.Color.FromArgb(255, r6, g6, b6);
        }

        if (hex.Length == 8
            && byte.TryParse(hex[0..2], System.Globalization.NumberStyles.HexNumber, null, out var a8)
            && byte.TryParse(hex[2..4], System.Globalization.NumberStyles.HexNumber, null, out var r8)
            && byte.TryParse(hex[4..6], System.Globalization.NumberStyles.HexNumber, null, out var g8)
            && byte.TryParse(hex[6..8], System.Globalization.NumberStyles.HexNumber, null, out var b8))
        {
            return Windows.UI.Color.FromArgb(a8, r8, g8, b8);
        }

        // 畸形十六进制退成灰色，与"认不出的颜色名退成灰色"保持一致的退路。
        return Windows.UI.Color.FromArgb(255, 128, 128, 128);
    }
}
