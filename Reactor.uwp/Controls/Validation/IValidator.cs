// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   文件：src/Reactor/Controls/Validation/Validators/IValidator.cs
//   许可：MIT — Copyright (c) Microsoft Corporation.
// 逻辑零改动。放在 Validation 目录下但**不**跟着搬整个 Validation 分节：
// Data 分节的 FieldDescriptor 只依赖这两个接口，接口先到位才算 Data 能编；
// 校验器实现与 FormField/ValidationContext 那 3500 行是另一批（见 docs/parity/api-gap.md §11）。
// ============================================================

using System.Threading;
using System.Threading.Tasks;

namespace Microsoft.UI.Reactor.Controls.Validation;

/// <summary>
/// A synchronous validator that checks a value and returns a validation message on failure.
/// </summary>
public interface IValidator
{
    /// <summary>
    /// Validates the given value. Returns a ValidationMessage on failure, or null on success.
    /// The returned message's Field property may be empty — the caller sets the correct field name.
    /// </summary>
    ValidationMessage? Validate(object? value, string field);
}

/// <summary>
/// An asynchronous validator for operations that require I/O (e.g., server-side uniqueness checks).
/// </summary>
public interface IAsyncValidator
{
    /// <summary>
    /// Validates the given value asynchronously.
    /// Returns a ValidationMessage on failure, or null on success.
    /// </summary>
    Task<ValidationMessage?> ValidateAsync(object? value, string field, CancellationToken cancellationToken = default);
}
