using System;

namespace Microsoft.UI.Reactor;

/// <summary>
/// <c>Frame</c> 的三条导航事件 fluent，逐字对齐官方
/// <c>ElementExtensions.Events.cs:261-270</c>（<c>.Navigated</c> / <c>.Navigating</c> /
/// <c>.NavigationFailed</c>）。
/// </summary>
/// <remarks>
/// <para>
/// <b>命名规矩与官方同源</b>：fluent 去掉 <c>On</c> 前缀，记录属性仍叫
/// <c>OnNavigated</c> / <c>OnNavigating</c> / <c>OnNavigationFailed</c>——官方画廊页
/// 的说明文字（<c>samples/.../FrameNavigationPage.cs:49</c>）就是这句原文
/// "Each fluent drops the leading 'On' per Phase 1's convention"。
/// </para>
/// <para>
/// <b><c>.Navigated</c> 这条我们以前没有，而且以前占着这个名字的东西是另一件事</b>：
/// 旧的 <c>FrameElement.OnNavigated</c> 载荷是 <c>Action&lt;FrameNavState&gt;</c>
/// （框架把 <c>Frame</c> 的真实栈状态回报给应用，用来驱动 <c>IsBackEnabled</c>）。
/// 官方那个是 <c>Action&lt;Type&gt;</c>（导航完收到的目标类型）。同一个名字两种载荷，
/// 迁过来的官方代码会<b>编得过、语义却是我们的</b>——那是假对齐，所以回报那条
/// 改名 <c>OnNavigatedState</c> / 工厂参数 <c>onNavigatedState</c>，
/// <c>.Navigated</c> 在这里还给官方契约。
/// </para>
/// <para>
/// <b>没有第四条</b>：<c>.NavigationStarting</c> 听着对称，但 UWP 的 <c>Frame</c>
/// 根本没有这个事件（实测：订阅它报 CS1061；<c>Frame 事件</c> 那一行的完整清单是
/// <c>Navigated, Navigating, NavigationFailed, NavigationStopped, …</c>）。
/// 按口径"接不了的不要声明"，这里不出这条，也<b>不</b>拿 <c>Navigating</c> 冒充它——
/// 那两个在 XAML 里是两个时刻，冒充会把"官方代码搬过来少一个事件"这件事变成静默失真。
/// </para>
/// </remarks>
public static partial class ElementExtensions
{
    /// <summary>接导航完成事件，收到新的 <c>SourcePageType</c>。传 <c>null</c> 即清除（官方 <c>:261</c>）。</summary>
    public static FrameElement Navigated(this FrameElement el, Action<Type>? handler) =>
        el with { OnNavigated = handler };

    /// <summary>接导航开始事件，收到目标的 <c>SourcePageType</c>。传 <c>null</c> 即清除（官方 <c>:265</c>）。</summary>
    /// <remarks>
    /// 与官方同样的限制：<b>这条不支持取消</b>。要取消得用 <c>.Set(...)</c> 直接接
    /// 原生 <c>Navigating</c> 事件改写 <c>e.Cancel</c>（UWP 那个属性是可写的，实测有读数）。
    /// </remarks>
    public static FrameElement Navigating(this FrameElement el, Action<Type>? handler) =>
        el with { OnNavigating = handler };

    /// <summary>接导航失败事件，收到目标类型与异常。传 <c>null</c> 即清除（官方 <c>:269</c>）。</summary>
    /// <remarks>
    /// <b>挂上它就把失败标成已处理</b>：官方 <c>Element.cs:7548-7554</c> 先
    /// <c>args.Handled = true</c> 再调回调（顺序反了的话回调一抛，UWP 仍带着原始异常
    /// 把应用带走）。我们照搬，包括"没挂就不标"这半条——没挂时失败照原样外传，
    /// 让"没人处理的导航失败"仍然响，而不是被框架静默咽掉。
    /// </remarks>
    public static FrameElement NavigationFailed(this FrameElement el, Action<Type, Exception>? handler) =>
        el with { OnNavigationFailed = handler };
}
