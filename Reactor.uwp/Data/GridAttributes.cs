// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   文件：src/Reactor/Data/GridAttributes.cs
//   许可：MIT — Copyright (c) Microsoft Corporation.
// 逻辑零改动。
// ============================================================

using System;

namespace Microsoft.UI.Reactor.Data;

/// <summary>
/// Specifies the preferred column width for a property when displayed in a DataGrid.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public class ColumnWidthAttribute(double width) : Attribute
{
    public double Width { get; } = width;
    public double MinWidth { get; set; }
    public double MaxWidth { get; set; }
}

/// <summary>
/// Pins a column to the left or right edge of a DataGrid.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public class ColumnPinAttribute(PinPosition position) : Attribute
{
    public PinPosition Position { get; } = position;
}

/// <summary>
/// Marks a column as not sortable in a DataGrid.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public class NotSortableAttribute : Attribute { }

/// <summary>
/// Marks a column as not filterable in a DataGrid.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public class NotFilterableAttribute : Attribute { }
