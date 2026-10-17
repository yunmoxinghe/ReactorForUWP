namespace Microsoft.UI.Reactor;

/// <summary>
/// 窗口宽高比的基准（官方 reactor.api.txt:1005）。
/// </summary>
public enum AspectRatioBasis
{
    /// <summary>
    /// 以整个窗口（包括标题栏、边框）为基准计算宽高比。
    /// </summary>
    Window,

    /// <summary>
    /// 以客户区（内容区域）为基准计算宽高比。
    /// </summary>
    Client
}
