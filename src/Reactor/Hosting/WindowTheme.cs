using System;
using Windows.UI.Xaml;

namespace Microsoft.UI.Reactor.Hosting;

/// <summary>
/// 库级「窗口有效主题」的唯一读取入口。判据与 UWP-Blank-Template 的
/// <c>AppThemeManager.GetIsDarkTheme()</c>（本地
/// <c>UWP-Blank-Template/UWPTemplate/App.xaml.cs:172-183</c>）一致：优先
/// <c>Window.Current.Content.ActualTheme</c>，为 Default 时回落
/// <c>Application.Current.RequestedTheme</c>。
/// <para>
/// 为什么需要这一层：WinUI 2 的 <c>XamlWindowHandler</c> 只订阅
/// <c>Window.Content</c> 的 <c>ActualThemeChanged</c>，并读它的 <c>ActualTheme</c>
/// 调 <c>MicaController::UpdateTheme</c>（本地
/// <c>参考仓库/microsoft-ui-xaml-winui2/dev/Materials/Backdrop/SystemBackdropWindowHandler.cpp:198-207, 224-233</c>）；
/// <c>BackdropMaterialState</c> 的 fallback 画刷也挂在同一个 target 的
/// <c>ActualThemeChanged</c>（<c>BackdropMaterial.cpp:92-100</c>）。应用内切主题若只写在
/// Reactor 的内容根（<c>ContentTarget.Child</c>），窗口根收不到任何主题事件，
/// Mica tint 就停在启动值 —— 这就是「云母不响应应用级主题」。
/// </para>
/// <para>
/// 写的一侧由 <c>BackdropApplier.SyncRootTheme</c> 承担：每帧把根树声明的
/// <c>RequestedTheme</c> 同步到窗口根 Frame。本类只负责读与广播，不重建任何材质，
/// 也不反复写 <c>BackdropMaterial</c> 附加属性（那会走
/// <c>MicaController.cpp:196-209</c> 的 <c>!oldBrush</c> 分支、跳过 250ms 渐隐）。
/// </para>
/// </summary>
public static class WindowTheme
{
    /// <summary>
    /// 窗口根 <c>ActualThemeChanged</c> 时广播新的有效主题。供三大金刚键、
    /// 语义画刷等不直接挂在可视树上的消费方重刷；对齐官方
    /// <c>OnActualThemeChanged → CustomizeTitleBar()</c>（<c>App.xaml.cs:147-151</c>）。
    /// </summary>
    public static event Action<ElementTheme>? Changed;

    /// <summary>当前窗口的有效主题，恒为 Light / Dark（不返回 Default）。</summary>
    public static ElementTheme Effective
    {
        get
        {
            try
            {
                if (Window.Current?.Content is FrameworkElement root
                    && root.ActualTheme != ElementTheme.Default)
                    return root.ActualTheme;
            }
            catch (Exception)
            {
                // 非 UI 线程 / 窗口已销毁：落回应用级主题。
            }
            return Application.Current?.RequestedTheme == ApplicationTheme.Dark
                ? ElementTheme.Dark
                : ElementTheme.Light;
        }
    }

    /// <summary>当前是否为深色，等价于 <c>Effective == ElementTheme.Dark</c>。</summary>
    public static bool IsDark => Effective == ElementTheme.Dark;

    internal static void NotifyChanged(ElementTheme theme) => Changed?.Invoke(theme);
}
