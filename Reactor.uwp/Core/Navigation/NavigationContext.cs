// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   许可：MIT — Copyright (c) Microsoft Corporation.
// 本文件以官方源码为基础，仅按 UWP/WinUI 2 平台差异做最小适配，
// 每处改动都在原地写了注释说明为什么必须改。
// ============================================================

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Reactor.Core;

namespace Microsoft.UI.Reactor.Navigation;

/// <summary>
/// Provides a static <see cref="Context{T}"/> instance per TRoute type
/// for sharing a <see cref="NavigationHandle{TRoute}"/> through the element tree.
/// Uses the static-generic-class pattern so each TRoute gets its own singleton context
/// without per-render allocation.
/// </summary>
internal static class NavigationContext<TRoute> where TRoute : notnull
{
    internal static readonly Context<NavigationHandle<TRoute>?> Instance =
        new(defaultValue: null, name: $"NavigationContext<{typeof(TRoute).Name}>");
}
