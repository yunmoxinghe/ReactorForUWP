namespace Microsoft.UI.Reactor.Animation;

/// <summary>
/// Animation 命名空间占位标记。
/// </summary>
/// <remarks>
/// 官方 Reactor 的 Animation 命名空间包含大量依赖 Compositor 的类型（Curve、SpringCurve、KeyframeBuilder 等），
/// UWP 侧无法完整实现。保留此空类让 using 语句能编过，避免探针报命名空间缺失。
/// 行为层偏离：运行时没有真正的动画基础设施。
/// </remarks>
public static class AnimationPlaceholder { }
