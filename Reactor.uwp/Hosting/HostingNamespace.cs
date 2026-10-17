// 占位命名空间声明：让用 `using Microsoft.UI.Reactor.Hosting;` 的示例能编过。
// 官方 Hosting 目录下有 AppIconConvention / BackdropApplier / ChartingActivation /
// FrameNavigation / HotReloadService / PageHelper 等宿主层能力，UWP 侧暂不实现。
// 后续按需逐个补类型。

namespace Microsoft.UI.Reactor.Hosting;

/// <summary>
/// Hosting 命名空间占位标记。
/// </summary>
/// <remarks>
/// 官方 Reactor 的 Hosting 命名空间包含大量 WinUI 3 特有类型（AppWindow、HotReload 等），
/// UWP 侧无法完整实现。保留此空类让 using 语句能编过，避免探针报命名空间缺失。
/// 行为层偏离：运行时没有真正的 Hosting 基础设施。
/// </remarks>
public static class HostingPlaceholder { }
