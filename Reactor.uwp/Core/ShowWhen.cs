namespace Microsoft.UI.Reactor;

/// <summary>
/// 表单字段验证消息的显示时机（官方 reactor.api.txt:1009）。
/// </summary>
public enum ShowWhen
{
    Always,
    WhenTouched,
    WhenDirty,
    AfterFirstSubmit,
    Never
}
