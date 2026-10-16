// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   文件：src/Reactor/Data/FilterDescriptor.cs
//   许可：MIT — Copyright (c) Microsoft Corporation.
// 逻辑零改动。
// ============================================================

namespace Microsoft.UI.Reactor.Data;

/// <summary>
/// Describes a filter operation on a field.
/// </summary>
public record FilterDescriptor(
    string Field,
    FilterOperator Operator,
    object? Value = null,
    object? ValueTo = null);

/// <summary>
/// Filter operators for data queries.
/// </summary>
public enum FilterOperator
{
    Equals,
    NotEquals,
    Contains,
    StartsWith,
    EndsWith,
    GreaterThan,
    GreaterThanOrEqual,
    LessThan,
    LessThanOrEqual,
    Between,
    In,
    IsNull,
    IsNotNull,
}
