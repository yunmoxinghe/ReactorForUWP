using Windows.System;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;

namespace Microsoft.UI.Reactor.Hosting.Devtools;

/// <summary>
/// UWP 的 <see cref="Window"/> 缺两个官方 Devtools 直接用到的 WinUI 3 成员：
/// <c>DispatcherQueue</c> 与 <c>Title</c>。这里集中补上，避免在 13 个调用点各写一遍
/// 平台分叉（官方的调用点写法保持原样，只把接收者换成本类）。
/// </summary>
internal static class UwpWindowCompat
{
    /// <summary>
    /// WinUI 3 的 <c>Window.DispatcherQueue</c> 在 UWP 没有对应属性。本仓的统一入口是
    /// <see cref="ReactorApp.UIDispatcher"/>（<c>ReactorApp</c> 在启动时写入 UI 线程队列）；
    /// 它尚未初始化时退回当前线程队列，再不行才抛——静默吞掉会让 devtools 命令永远等不到回调。
    /// </summary>
    internal static DispatcherQueue DispatcherQueueOf(Window? window)
    {
        if (ReactorApp.UIDispatcher is { } queue) return queue;

        if (Windows.System.DispatcherQueue.GetForCurrentThread() is { } current) return current;

        throw new InvalidOperationException(
            "Devtools needs a UI-thread DispatcherQueue; ReactorApp.UIDispatcher is not initialized yet.");
    }

    /// <summary>
    /// WinUI 3 的 <c>Window.Title</c> 在 UWP 位于 <see cref="ApplicationView.Title"/>（单窗口语义）。
    /// 拿不到时返回空串：注册表用它分配 id，抛异常会打断窗口关闭路径。
    /// </summary>
    internal static string GetTitle(Window? window)
    {
        try
        {
            return ApplicationView.GetForCurrentView()?.Title ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// 对应 WinUI 3 的 <c>Window.Title = value</c>。UWP 无该 setter；标题写在
    /// <see cref="ApplicationView"/> 上。<paramref name="window"/> 保留在签名里，
    /// 以便与 <see cref="GetTitle"/> 成对使用、日后多窗口化时不必改调用点。
    /// </summary>
    internal static void SetTitle(Window? window, string title)
    {
        try
        {
            var view = ApplicationView.GetForCurrentView();
            if (view is not null) view.Title = title;
        }
        catch
        {
            // 窗口正在销毁时 ApplicationView 可能已不可用；devtools 的标题切换不该致命。
        }
    }
}
