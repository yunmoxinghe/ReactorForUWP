namespace Microsoft.UI.Reactor;

/// <summary>
/// 动画类型枚举（官方 reactor.api.txt:1011）。
/// 用于 Animate() 方法，控制动画的缓动曲线。
/// UWP 侧没有完整的动画引擎，补声明让调用点能编过。
/// 行为层偏离：Spring / EaseIn 等高级缓动可能退化为线性动画。
/// </summary>
public enum AnimationKind
{
    None,
    Default,
    Spring,
    EaseIn,
    EaseOut,
    EaseInOut
}
