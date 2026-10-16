// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   文件：src/Reactor/Data/RowKey.cs
//   许可：MIT — Copyright (c) Microsoft Corporation.
// 逻辑零改动；只有 using 是本仓库需要的（我们的工程不开 ImplicitUsings，
// 官方示例语料开，所以两边的"缺 using"不会互相污染读数）。
// ============================================================

using System;

namespace Microsoft.UI.Reactor.Data;

/// <summary>
/// A strongly-typed key for identifying rows in a data source.
/// </summary>
public readonly record struct RowKey(string Value)
{
    public static implicit operator RowKey(string value) => new(value);
    public static implicit operator RowKey(int value) => new(value.ToString());
    public static implicit operator RowKey(Guid value) => new(value.ToString());

    public override string ToString() => Value;
}
