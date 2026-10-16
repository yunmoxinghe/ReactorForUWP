// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   文件：src/Reactor/Controls/Validation/ValidationMessage.cs
//   许可：MIT — Copyright (c) Microsoft Corporation.
// 逻辑零改动。
// ============================================================

namespace Microsoft.UI.Reactor.Controls.Validation;

/// <summary>
/// Severity level for a validation message.
/// </summary>
public enum Severity
{
    Info,
    Warning,
    Error
}

/// <summary>
/// An immutable validation message associated with a specific field.
/// </summary>
/// <param name="Field">The field name this message applies to.</param>
/// <param name="Text">Human-readable message text.</param>
/// <param name="Severity">Message severity (default: Error).</param>
/// <param name="Code">Optional machine-readable code for i18n/dedup.</param>
public sealed record ValidationMessage(
    string Field,
    string Text,
    Severity Severity = Severity.Error,
    string? Code = null);
