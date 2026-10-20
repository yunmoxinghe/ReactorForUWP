// ============================================================
// 窗口事件载荷（对标官方 src/Reactor/Hosting/WindowEvents.cs，78 行四个类）。
//
// 这一族在 UWP 侧只搬**有承载者**的那一个类：`ReactorWindow.SizeChanged` 用得到它。
// 官方另外三个都挂在 UWP 结构上做不到的事件上，所以**故意不声明**——
// 探针那边引用到它们会照常报错，那是"原地保错"，不是遗漏：
//   · WindowDipPositionChangedEventArgs → PositionChanged，UWP 没有窗口位置（SDK 现读）
//   · WindowZOrderChangedEventArgs      → ZOrderChanged，UWP 没有 z 序回调
//   · WindowClosingEventArgs            → Closing（可取消），UWP 的 Closed 不可取消
// 取证口径见 docs/parity/api-gap.md §23。
// ============================================================

using System;

namespace Microsoft.UI.Reactor;

/// <summary>
/// <see cref="ReactorWindow.SizeChanged"/> 的事件载荷：新的 DIP 尺寸，
/// 外加原始平台参数作逃生口。
/// </summary>
/// <remarks>
/// 【平台落点】官方那个 <c>Raw</c> 是 WinUI 3 的
/// <c>Microsoft.UI.Xaml.WindowSizeChangedEventArgs</c>；UWP 上同名参数类型在
/// <c>Windows.UI.Core</c> 下（属性叫 <c>Size</c>），与 <c>UIElement.SizeChanged</c>
/// 那条 <c>Windows.UI.Xaml.SizeChangedEventArgs</c>（属性叫 <c>NewSize</c>）不是一回事。
/// <para>
/// <b>这里的 <see cref="Size"/> 不需要换算</b>：官方 <c>AppWindow.Resize</c> 吃物理像素，
/// 所以要按逐窗口 DPI 做 DIP→物理转换；UWP 的 <c>Window.Bounds</c> 与
/// <c>ApplicationView.TryResizeView</c> 两端都吃<b>有效像素</b>（=DIP）。
/// 这条现在是<b>实测过的</b>：2026-10-20 在 150% 的机器上请求 <c>SetSize(800,600)</c>，
/// 事件报回 <c>800.0×599.3</c>、同一次调用里现读 <c>Window.Bounds=950×549.3</c>（那是上一步的尺寸，
/// 平台当帧还没改完）——两个数都在 DIP 量级，<b>没有</b> 1.5 倍的系数进去（取证见 §23）。
/// 请求 600 实到 599.3 那 0.7 DIP 的差是系统取整，不是缩放。
/// </para>
/// </remarks>
public sealed class WindowDipSizeChangedEventArgs : EventArgs
{
    /// <summary>窗口内容区的新尺寸（DIP / 有效像素）。</summary>
    public (double Width, double Height) Size { get; }

    /// <summary>原始平台参数；DIP 形状的 <see cref="Size"/> 不够用时才碰它。</summary>
    public global::Windows.UI.Core.WindowSizeChangedEventArgs? Raw { get; }

    /// <summary>用 DIP 尺寸与原始参数构造。</summary>
    public WindowDipSizeChangedEventArgs(
        (double Width, double Height) size,
        global::Windows.UI.Core.WindowSizeChangedEventArgs? raw)
    {
        Size = size;
        Raw = raw;
    }
}
