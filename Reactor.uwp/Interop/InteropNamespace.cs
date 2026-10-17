namespace Microsoft.UI.Reactor.Interop;

/// <summary>
/// Interop 命名空间占位标记。
/// </summary>
/// <remarks>
/// 官方 Reactor 的 Interop 命名空间在独立项目 Reactor.Interop.WinForms 里，
/// 用于 WinForms/WPF 互操作。UWP 侧不需要这些类型，保留此空类让 using 语句能编过。
/// 行为层偏离：运行时没有真正的互操作基础设施。
/// </remarks>
public static class InteropPlaceholder { }
