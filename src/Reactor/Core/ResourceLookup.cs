using System.Diagnostics.CodeAnalysis;
using Windows.UI.Xaml;

namespace Microsoft.UI.Reactor.Core;

/// <summary>
/// Shared typed lookup over a <see cref="ResourceDictionary"/>.
///
/// <para>
/// <see cref="ResourceDictionary.TryGetValue"/> performs the XAML resource walk
/// itself — it traverses <see cref="ResourceDictionary.MergedDictionaries"/>
/// (which is how <c>XamlControlsResources</c> and app-merged dictionaries
/// resolve) and honours their last-merged-wins precedence. So this helper does
/// not re-implement that walk; it exists to add the typed check that both
/// theme-brush resolution and named-style resolution need, in one place rather
/// than re-derived per call site.
/// </para>
///
/// <para>
/// That traversal is an assumption about WinUI rather than something this code
/// controls, so it is pinned by the <c>NamedStyle_ResourceLookupHonoursPrecedence</c>
/// selftest (a key reachable only through <c>MergedDictionaries</c>) and, for
/// the brush path, by <c>Theme_BrushCacheNullMissNotCached</c>. If a future
/// WinUI stops traversing, those fail and a manual own-entry-first,
/// reverse-order walk has to come back here.
/// </para>
/// </summary>
internal static class ResourceLookup
{
    /// <summary>
    /// Resolves <paramref name="key"/> to a <typeparamref name="T"/> in
    /// <paramref name="resources"/>.
    ///
    /// <para>
    /// <see cref="ResourceDictionary.TryGetValue"/> already performs the full
    /// XAML resource walk: it traverses <see cref="ResourceDictionary.MergedDictionaries"/>
    /// and honours their reverse, last-merged-wins precedence, and a dictionary's
    /// own entries outrank what it merges. So this helper does not re-implement
    /// that walk — re-implementing it forward would actively *break* precedence,
    /// and re-implementing it in reverse would be unreachable code. All this adds
    /// is the typed check.
    /// </para>
    ///
    /// <para>
    /// That traversal is an assumption, not a guarantee we control, so the
    /// <c>NamedStyle_ResourceLookupHonoursPrecedence</c> selftest pins it: if a
    /// future WinUI stops traversing merged dictionaries, that fixture fails and
    /// tells you to reinstate a manual reverse walk here.
    /// </para>
    ///
    /// <para>
    /// Returning <see langword="false"/> for a key that resolves to the wrong
    /// type (rather than continuing to search) is what lets <c>ApplyStyle</c>
    /// honour its "found but not a Style → warn" contract.
    /// </para>
    /// </summary>
    internal static bool TryFind<T>(ResourceDictionary? resources, string key, [NotNullWhen(true)] out T? value)
        where T : class
    {
        value = null;
        if (resources is null)
            return false;

        if (!resources.TryGetValue(key, out var found))
            return false;

        value = found as T;
        return value is not null;
    }

    /// <summary>
    /// Looks for <paramref name="key"/> **only among the dictionary's own entries**,
    /// without the XAML resource walk.
    ///
    /// <para>
    /// UWP 实测：对 <see cref="ResourceDictionary.ThemeDictionaries"/> 里的
    /// 主题子字典调用 <see cref="ResourceDictionary.TryGetValue"/>，当该子字典
    /// 本地没有这个键时，它会**回退到父/应用作用域**，并按当前应用主题求值后
    /// 返回一个值 —— 也就是「不属于该主题字典」的键也会被报告为命中。这会让
    /// 主题解析（<c>ThemeRef.TryResolveFromThemeDictionaries</c>）在后合并的、
    /// 只含少量别名的字典上短路，拿到错误主题的颜色。
    /// </para>
    ///
    /// <para>
    /// 因此判断「该主题字典是否定义了某键」只能遍历其自身条目比对，不能依赖
    /// <c>TryGetValue</c>。键类型不保证是 string（XAML key 可能是 ElementTheme），
    /// 统一按 <c>ToString()</c> 精确比较。
    /// </para>
    /// </summary>
    internal static bool TryFindOwnEntry(ResourceDictionary dictionary, string key, out object? value)
    {
        foreach (var pair in dictionary)
        {
            if (string.Equals(pair.Key?.ToString(), key, StringComparison.Ordinal))
            {
                value = pair.Value;
                return true;
            }
        }

        value = null;
        return false;
    }
}
