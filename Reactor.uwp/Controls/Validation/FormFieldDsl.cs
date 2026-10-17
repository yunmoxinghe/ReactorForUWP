using Microsoft.UI.Reactor.Core;

namespace Microsoft.UI.Reactor.Controls.Validation;

/// <summary>
/// 表单字段 DSL 入口（官方 reactor.api.txt:2693-2695）。
/// 提供 FormField 工厂方法，把输入控件包一层，带标签、必填标记、描述/错误区。
/// </summary>
/// <remarks>
/// UWP 侧没有完整的 Validation V1 Handler 体系，补声明让调用点能编过。
/// 行为层偏离：FormFieldElement 只是数据记录，没有真正的验证消息显示逻辑。
/// </remarks>
public static class FormFieldDsl
{
    /// <summary>
    /// 包装一个表单控件，带标签、必填标记、描述/错误区。
    /// </summary>
    public static FormFieldElement FormField(
        Element content,
        string? label = null,
        bool required = false,
        string? description = null,
        string? fieldName = null,
        ShowWhen showWhen = ShowWhen.WhenTouched) =>
        new(content, label, required, description)
        {
            FieldName = fieldName,
            ShowWhen = showWhen
        };
}
