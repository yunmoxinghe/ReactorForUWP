// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   文件：src/Reactor/Data/SortDescriptor.cs
//   许可：MIT — Copyright (c) Microsoft Corporation.
// 逻辑零改动。
// ============================================================

namespace Microsoft.UI.Reactor.Data;

/// <summary>
/// Describes a sort operation on a field.
/// </summary>
public record SortDescriptor(string Field, SortDirection Direction = SortDirection.Ascending);

/// <summary>
/// Sort direction for data queries.
/// </summary>
public enum SortDirection
{
    Ascending,
    Descending,
}
