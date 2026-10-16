// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   文件：src/Reactor/Core/ResourceLookup.cs
//   许可：MIT — Copyright (c) Microsoft Corporation.
// 本文件以官方源码为基础，仅按 UWP/WinUI 2 平台差异做最小适配：
//   Microsoft.UI.Xaml.ResourceDictionary -> Windows.UI.Xaml.ResourceDictionary
//   （UWP 的基础 XAML 类型在 Windows.UI.Xaml，WinUI 2 只有控件在 Microsoft.UI.Xaml）。
// 逻辑零改动。
// 另有一处非逻辑差：官方那两段 XML 文档里讲"这个遍历假设靠两个自检 fixture 钉住"
// （NamedStyle_ResourceLookupHonoursPrecedence / Theme_BrushCacheNullMissNotCached），
// 本框架没有那两个 fixture，注释改成中文并把"假设不变、UWP 与 WinUI 3 同源"写清楚。
// 代码一行没动；`bash tools/migration/port_diff.sh` 会把这段注释差报出来。
// ============================================================

using System.Diagnostics.CodeAnalysis;
using Windows.UI.Xaml;

namespace Microsoft.UI.Reactor.Core;

/// <summary>
/// Shared typed lookup over a <see cref="ResourceDictionary"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ResourceDictionary.TryGetValue"/> performs the XAML resource walk
/// itself — it traverses <see cref="ResourceDictionary.MergedDictionaries"/>
/// (which is how <c>XamlControlsResources</c> and app-merged dictionaries
/// resolve) and honours their last-merged-wins precedence. So this helper does
/// not re-implement that walk; it exists to add the typed check that both
/// theme-brush resolution and named-style resolution need, in one place rather
/// than re-derived per call site.
/// </para>
/// <para>
/// 官方原文还提到两个自检用例（<c>NamedStyle_ResourceLookupHonoursPrecedence</c> /
/// <c>Theme_BrushCacheNullMissNotCached</c>）钉住"TryGetValue 会遍历合并字典"这个假设；
/// 本框架没有这两个 fixture，假设本身不变——UWP 的 <c>ResourceDictionary.TryGetValue</c>
/// 与 WinUI 3 同源（同一份 XAML 资源系统实现）。
/// </para>
/// </remarks>
internal static class ResourceLookup
{
    /// <summary>
    /// Resolves <paramref name="key"/> to a <typeparamref name="T"/> in
    /// <paramref name="resources"/>.
    /// </summary>
    /// <remarks>
    /// Returning <see langword="false"/> for a key that resolves to the wrong
    /// type (rather than continuing to search) is what lets <c>ApplyStyle</c>
    /// honour its "found but not a Style → warn" contract.
    /// </remarks>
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
}
