using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Core.Diagnostics;
using Windows.UI.Xaml;

namespace Microsoft.UI.Reactor.Hosting.Shell;

/// <summary>
/// Per-process WinUI window that hosts the reconciled content of a tray icon's
/// flyout. Borderless, non-resizable, hidden from the taskbar / Alt-Tab; auto-
/// dismisses on deactivation. (spec 036 §11.4)
/// </summary>
/// <remarks>
/// <para>One instance per process — only one tray flyout can be open at a
/// time, so a single host window is reused across every
/// <see cref="ReactorTrayIcon"/>. Lazily created on the first
/// <see cref="ReactorTrayIcon.ShowFlyout"/> call. Disposed on
/// <see cref="ReactorApp.Exit"/> via the static <see cref="ResetForTests"/>
/// path or on process teardown.</para>
/// <para>The host owns a transient <see cref="ReactorHost"/> for each show:
/// the previous host is disposed before the next mount so the flyout content
/// gets a fresh hook state per invocation. Components inside the flyout's
/// element tree still get their own <c>UseState</c> / <c>UseEffect</c>
/// lifetimes scoped to that single show.</para>
/// </remarks>
internal sealed class TrayFlyoutHostWindow : IDisposable
{
    private static TrayFlyoutHostWindow? s_instance;
    private static readonly Lock s_lock = new();

    private readonly Window _window;
    // UWP 移植：AppWindow（WinAppSDK 专属）降级为 Win32 HWND 直操。
    private readonly nint _hwnd;
    private ReactorHost? _host;
    private bool _disposed;
    private bool _isShowing;

    /// <summary>Acquire the per-process host, creating it on first call. UI-thread only.</summary>
    public static TrayFlyoutHostWindow GetOrCreate()
    {
        var existing = Volatile.Read(ref s_instance);
        if (existing is not null) return existing;
        lock (s_lock)
        {
            if (s_instance is not null) return s_instance;
            var instance = new TrayFlyoutHostWindow();
            Volatile.Write(ref s_instance, instance);
            return instance;
        }
    }

    /// <summary>Dismiss the currently visible flyout, if any. UI-thread only. Idempotent.</summary>
    public static void HideIfShown()
    {
        var existing = Volatile.Read(ref s_instance);
        existing?.Hide();
    }

    /// <summary>Test hook — destroy the singleton between fixtures.</summary>
    internal static void ResetForTests()
    {
        lock (s_lock)
        {
            var instance = s_instance;
            s_instance = null;
            instance?.Dispose();
        }
    }

    // Test-only accessors (InternalsVisibleTo Reactor.AppTests.Host).
    internal Window WindowForTests => _window;
    internal ReactorHost? HostForTests => _host;
    internal bool IsShowingForTests => _isShowing;

    private TrayFlyoutHostWindow()
    {
        // UWP 移植：UWP Window 无公开构造与 Title，取当前视图线程的 Window.Current，
        // 标题走 Win32 SetWindowText。取到的是「本线程所属视图」的窗口；托盘浮层与
        // 主窗口同线程时即为同一个 Window（多视图需在新视图 Dispatcher 上建）。
        _window = Window.Current
            ?? throw new InvalidOperationException("TrayFlyoutHostWindow 需要带 Window.Current 的 XAML 视图线程。");
        // UWP 移植：AppWindow（WinAppSDK 专属）降级为 Win32 HWND 直操。
        // HWND 来源是 CoreWindow 的 ICoreWindowInterop（UWP 无 IWindowNative）。
        _hwnd = Hosting.UwpWindowInterop.GetHwnd(_window);
        SetWindowText(_hwnd, "ReactorTrayFlyout");

        try
        {
            // 对应 OverlappedPresenter.SetBorderAndTitleBar(hasBorder:true, hasTitleBar:false)：
            // 去掉 WS_CAPTION/WS_THICKFRAME，换成 WS_POPUP（无边框、不可调尺寸）。
            const int GWL_STYLE = -16;
            int style = GetWindowLong(_hwnd, GWL_STYLE);
            style &= ~(0x00C00000 /*WS_CAPTION*/ | 0x00040000 /*WS_THICKFRAME*/);
            style |= unchecked((int)0x80000000) /*WS_POPUP*/;
            SetWindowLong(_hwnd, GWL_STYLE, style);
        }
        catch (Exception ex) { Debug.WriteLine($"[Reactor] TrayFlyout style setup failed: {ex.Message}"); }

        try
        {
            // IsResizable/IsMinimizable/IsMaximizable=false 与 IsShownInSwitchers=false
            // 在 UWP 无对应 API，降级为 no-op；IsAlwaysOnTop=true 走 Win32 置顶。
            SetWindowPos(_hwnd, -1 /*HWND_TOPMOST*/, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 /*NOMOVE|NOSIZE|NOACTIVATE*/);
        }
        catch (Exception ex) { Debug.WriteLine($"[Reactor] TrayFlyout topmost setup failed: {ex.Message}"); }

        _window.Activated += OnActivated;
    }

    private void OnActivated(object sender, global::Windows.UI.Core.WindowActivatedEventArgs args)
    {
        // Light-dismiss on focus loss — clicking outside the flyout, pressing
        // Esc, or invoking another window all deactivate this one.
        // UWP 移植：WindowActivationState 在 Windows.UI.Core 命名空间。
        if (args.WindowActivationState == global::Windows.UI.Core.CoreWindowActivationState.Deactivated && _isShowing)
            Hide();
    }

    /// <summary>
    /// Mount the flyout content via a fresh <see cref="ReactorHost"/>, position
    /// the window at the current cursor, and activate it. UI-thread only.
    /// </summary>
    public void Show(Element flyoutContent)
    {
        if (_disposed) return;
        ArgumentNullException.ThrowIfNull(flyoutContent);

        // Tear down the previous mount before re-mounting so the flyout gets
        // a fresh hook state per invocation.
        DisposeHost();
        _host = new ReactorHost(_window);
        _host.Mount(_ => flyoutContent);

        // Position at the current cursor (a stand-in for the tray-icon anchor
        // — Shell_NotifyIconGetRect would be more accurate but requires the
        // owning icon's hWnd/uID and is a follow-up). Size is denominated in
        // DIPs and scaled to the *destination* monitor's DPI so the flyout is
        // visually consistent on mixed-DPI setups; the rect is then clamped to
        // that monitor's work area so we never open off-screen near taskbar
        // edges. We don't auto-fit content because an UpdateLayout-then-resize
        // pass causes a visible flicker. (spec 036 §11.4)
        const int LogicalWidth = 280;
        const int LogicalHeight = 360;
        try
        {
            if (TrayIconComInterop.GetCursorPos(out var pt))
            {
                // UWP 移植：DisplayArea.GetFromPoint/WorkArea（WinAppSDK 专属）降级为
                // Win32 MonitorFromPoint + GetMonitorInfoW 的 rcWork。
                var mon = MonitorFromPoint(new POINT { x = pt.x, y = pt.y }, MONITOR_DEFAULTTONEAREST);
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                (int X, int Y, int W, int H) work = (mon != 0 && GetMonitorInfo(mon, ref mi))
                    ? (mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right - mi.rcWork.Left, mi.rcWork.Bottom - mi.rcWork.Top)
                    : (0, 0, 1920, 1080);

                uint dpi = GetDpiForMonitorSafe(pt);
                int width  = (int)Math.Round(LogicalWidth  * dpi / 96.0);
                int height = (int)Math.Round(LogicalHeight * dpi / 96.0);

                // Clamp the origin so the flyout's full rect stays within the
                // work area; if the cursor is in the bottom-right corner, the
                // flyout opens above/left of the cursor instead of off-screen.
                int x = Math.Min(pt.x, work.X + work.W - width);
                int y = Math.Min(pt.y, work.Y + work.H - height);
                if (x < work.X) x = work.X;
                if (y < work.Y) y = work.Y;

                // UWP 移植：_appWindow.MoveAndResize 降级为 Win32 SetWindowPos。
                SetWindowPos(_hwnd, 0, x, y, width, height, 0x0004 /*SWP_NOZORDER*/ | 0x0010 /*SWP_NOACTIVATE*/);
            }
        }
        catch (Exception ex) { Debug.WriteLine($"[Reactor] TrayFlyout position failed: {ex.Message}"); }

        _isShowing = true;
        try { _window.Activate(); }
        catch (Exception ex) { Debug.WriteLine($"[Reactor] TrayFlyout Activate failed: {ex.Message}"); }
    }

    /// <summary>Hide the flyout without disposing the cached host window. Idempotent.</summary>
    public void Hide()
    {
        if (!_isShowing) return;
        _isShowing = false;
        // UWP 移植：_appWindow.Hide()（WinAppSDK 专属）—— CoreWindow 既无 Hide()/Show()
        // （winmd 实证：Visible 只读，无 put_Visible），降级为 user32 ShowWindow(SW_HIDE)
        // 直接隐藏宿主 HWND（先例：ReactorWindow.NativeShell 的 SW_HIDE 同形）。
        try { ShowWindow(_hwnd, SW_HIDE); }
        catch (Exception ex) { Debug.WriteLine($"[Reactor] TrayFlyout Hide failed: {ex.Message}"); }

        // Dispose the per-show host so its hook-state cleanups run promptly;
        // the next Show creates a new host on the same window.
        DisposeHost();
    }

    /// <summary>
    /// Detaches and disposes the per-show host. The field is cleared first so a declined
    /// <c>RenderError.Propagate()</c> escaping <see cref="ReactorHost.Dispose"/> (issue #1291)
    /// can never leave a disposed host behind for a later Show/Hide/Dispose.
    /// </summary>
    private void DisposeHost()
    {
        var host = _host;
        _host = null;
        try { host?.Dispose(); } catch (Exception ex) when (!RenderErrorDispatch.IsPropagating(ex)) { /* best effort; a declined RenderError.Propagate() keeps going out (issue #1291) */ }
    }

    private static uint GetDpiForMonitorSafe(TrayIconComInterop.POINT pt)
    {
        // W-9: any silent fallback to 96 DPI is a flyout-sizing bug on
        // hi-DPI displays — Debug.WriteLine the exact branch we took so a
        // developer chasing a too-small flyout has somewhere to look.
        try
        {
            var mon = MonitorFromPoint(new POINT { x = pt.x, y = pt.y }, MONITOR_DEFAULTTONEAREST);
            if (mon == 0)
            {
                Debug.WriteLine($"[Reactor] TrayFlyout: MonitorFromPoint returned 0 at ({pt.x},{pt.y}); falling back to 96 DPI.");
                return 96;
            }

            int hr = GetDpiForMonitor(mon, MDT_EFFECTIVE_DPI, out uint dx, out _);
            if (hr != 0)
            {
                DiagnosticLog.HResultFailed(LogCategory.Shell, "TrayFlyout.GetDpiForMonitor", hr);
                return 96;
            }
            if (dx == 0)
            {
                Debug.WriteLine("[Reactor] TrayFlyout: GetDpiForMonitor returned dpiX=0; falling back to 96 DPI.");
                return 96;
            }
            return dx;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Reactor] TrayFlyout: GetDpiForMonitor threw {ex.GetType().Name}: {ex.Message}; falling back to 96 DPI.");
            return 96;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int x; public int y; }

    // UWP 移植：Win32 窗口/显示器基元，替代 AppWindow 的 presenter/MoveAndResize/Hide。
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public int dwFlags;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(nint hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(nint hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(nint hMonitor, ref MONITORINFO lpmi);

    // UWP 移植：Window.Title 的 Win32 替代。
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowText(nint hWnd, string lpString);

    // UWP 移植：_appWindow.Hide() 的 Win32 替代（CoreWindow 无 Hide）。
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(nint hWnd, int nCmdShow);

    private const int SW_HIDE = 0;

    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const uint MDT_EFFECTIVE_DPI = 0;

    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("Shcore.dll")]
    private static extern int GetDpiForMonitor(nint hMonitor, uint dpiType, out uint dpiX, out uint dpiY);

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _window.Activated -= OnActivated; } catch { /* best effort */ }
        try { DisposeHost(); }
        finally
        {
            // Close even when a declined propagation escapes the host teardown.
            try { _window.Close(); }
            catch (Exception ex) when (ex is COMException or InvalidOperationException or ObjectDisposedException)
            {
                Debug.WriteLine($"[Reactor] TrayFlyout Close failed: {ex.Message}");
            }
        }
    }
}
