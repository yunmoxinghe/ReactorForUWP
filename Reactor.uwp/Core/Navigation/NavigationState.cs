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
namespace Microsoft.UI.Reactor.Navigation;

/// <summary>
/// A snapshot of a <see cref="NavigationHandle{TRoute}"/>'s full state: the back stack,
/// the currently active route, and the forward stack. Obtained from
/// <see cref="NavigationHandle{TRoute}.GetState"/> and restored via
/// <see cref="NavigationHandle{TRoute}.SetState"/>.
/// </summary>
/// <remarks>
/// Reactor intentionally does not pick a serialization format for navigation state.
/// This record is a plain POCO with no serializer-specific attributes — callers can
/// persist it however they like: JSON via <c>System.Text.Json</c> (preferably with a
/// source-generated <c>JsonSerializerContext</c> for AOT-safety), MessagePack, or by
/// hand. Avoid insecure or obsolete serializers.
/// </remarks>
public sealed record NavigationState<TRoute>(
    IReadOnlyList<TRoute> BackStack,
    TRoute Current,
    IReadOnlyList<TRoute> ForwardStack)
    where TRoute : notnull;
