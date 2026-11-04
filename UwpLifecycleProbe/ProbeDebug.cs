using System;
using Microsoft.UI.Reactor;

namespace UwpLifecycleProbe;

/// <summary>
/// 调试面板按钮的逻辑载体：把"手动触发诊断 / 驱动新桥接的 CoreWindow API"从
/// <see cref="ProbeRoot"/> 的 Render 里抽出来，避免渲染树里塞满 lambda。
/// </summary>
/// <remarks>
/// 每个方法都包了 try/catch：按钮点击在 UI 线程跑（Reactor 的 XAML 按钮），但
/// <see cref="ReactorWindow.Update"/> 等 API 有 <c>ThreadAffinity</c> 断言，一旦不在
/// UI 线程就抛；这里把异常吞进证据日志 + 状态回调，避免点一下把整棵树炸了。
/// 同时每次动作都往 Evidence 写一行，真机抓帧后直接 grep 即可。
/// </remarks>
internal static class ProbeDebug
{
    /// <summary>核心取证：dump 当前 CoreWindow 子 HWND 拓扑 + 全部顶层窗口样式位。</summary>
    internal static void DumpHwnd(Action<string>? status)
    {
        try
        {
            HwndChain.Log("BTN_DUMP");
            status?.Invoke("已 dump HWND 链 → 见 HWND_CHAIN[BTN_DUMP]");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_DUMP_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("dump 失败：" + ex.Message);
        }
    }

    /// <summary>验证标题桥接：走 <c>ApplicationView.Title</c>（不再 SetWindowText 子 HWND）。</summary>
    internal static void SetTitle(Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }
            var title = "改标题@" + DateTime.Now.ToString("HH:mm:ss");
            w.SetTitle(title);
            Evidence.Log($"DBG_TITLE set='{title}'");
            status?.Invoke("SetTitle → " + title);
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_TITLE_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("SetTitle 失败：" + ex.Message);
        }
    }

    /// <summary>验证尺寸桥接：走 <c>ApplicationView.TryResizeView</c>（DIP）。</summary>
    internal static void Resize(Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }
            w.SetSize(640, 480);
            Evidence.Log("DBG_RESIZE 640x480");
            status?.Invoke("SetSize 640×480（TryResizeView）");
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_RESIZE_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("Resize 失败：" + ex.Message);
        }
    }

    /// <summary>
    /// 验证 presenter 桥接：FullScreen → <c>TryEnterFullScreenMode</c>；
    /// CompactOverlay → <c>TryEnterViewModeAsync(CompactOverlay)</c>。
    /// 通过 <see cref="ReactorWindow.Update(WindowSpec)"/> 套一份只改 Presenter 的 spec 触发。
    /// </summary>
    internal static void SetPresenter(PresenterKind kind, Action<string>? status)
    {
        try
        {
            var w = ReactorApp.PrimaryWindow;
            if (w is null) { status?.Invoke("PrimaryWindow=null"); return; }
            var next = w.Spec with { Presenter = kind };
            w.Update(next);
            Evidence.Log($"DBG_PRESENTER kind={kind}");
            status?.Invoke("Update Presenter=" + kind);
        }
        catch (Exception ex)
        {
            Evidence.Log($"DBG_PRESENTER_THROW {Evidence.Flatten(ex)}");
            status?.Invoke("Presenter 失败：" + ex.Message);
        }
    }
}
