using System;
using System.Runtime.InteropServices;
using Windows.UI.Core;
using Windows.UI.Xaml;

namespace Microsoft.UI.Reactor.Hosting;

/// <summary>
/// UWP 下取窗口 HWND 的唯一可行路线。
/// </summary>
/// <remarks>
/// <para>
/// P3(UWP) —— WinUI 3 / WinAppSDK 的 <c>WinRT.Interop.WindowNative.GetWindowHandle(window)</c>
/// 依赖 <c>Microsoft.UI.Xaml.Window</c> 实现 <c>IWindowNative</c>；UWP 的
/// <c>Windows.UI.Xaml.Window</c> 是 WinRT 对象，**不实现该接口**，调用会抛
/// <c>InvalidCastException</c>（CsWinRT 底层 HRESULT 就是 E_NOINTERFACE 0x80004002）。
/// </para>
/// <para>
/// 实测证据（UwpSmoke，2026-11-03）：
/// </para>
/// <code>
/// FATAL OnLaunched: System.InvalidCastException: Specified cast is not valid.
///    at WinRT.Interop.IWindowNativeMethods.get_WindowHandle(Object)
///    at WinRT.Interop.WindowNative.GetWindowHandle(Object)
///    at Microsoft.UI.Reactor.ReactorWindow..ctor(WindowSpec)
/// </code>
/// <para>
/// UWP 的等价物是 <c>CoreWindow</c> 上的 <c>ICoreWindowInterop</c>
/// （GUID 45D64A29-A63E-4CB6-B498-5781D298CB4F，vtable 第 4 槽 <c>get_WindowHandle</c>）。
/// 这里用 <c>Marshal.QueryInterface</c> + vtable 直读走原生调用，**不经过 C# 的
/// <c>[ComImport]</c> 强制转换**：CsWinRT 投影出来的对象不是经典 RCW，
/// <c>(ICoreWindowInterop)(object)coreWindow</c> 这种写法在 ComWrappers 下不可靠。
/// </para>
/// </remarks>
internal static class UwpWindowInterop
{
    private static readonly Guid IID_ICoreWindowInterop = new("45D64A29-A63E-4CB6-B498-5781D298CB4F");

    /// <summary>
    /// vtable 布局：IUnknown 占 0/1/2（QueryInterface/AddRef/Release），
    /// <c>get_WindowHandle</c> 是紧随其后的第一个自定义槽位。
    /// </summary>
    private const int WindowHandleVtableSlot = 3;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetWindowHandleFn(nint thisPtr, out nint windowHandle);

    /// <summary>
    /// 取当前 XAML 视图线程的 HWND。窗口尚未建立视图（<c>CoreWindow</c> 为空）时抛
    /// <see cref="InvalidOperationException"/>，交给调用方的"需要 UI 线程"分支处理。
    /// </summary>
    public static nint GetHwnd(Window? window)
    {
        var coreWindow = window?.CoreWindow ?? CoreWindow.GetForCurrentThread();
        if (coreWindow is null)
        {
            throw new InvalidOperationException(
                "取不到 CoreWindow：UWP 的 HWND 只能从当前 XAML 视图线程的 CoreWindow 派生" +
                "（后台线程或无视图窗口不可用）。");
        }

        // +1 引用，必须配对 Release。
        nint unknown = WinRT.MarshalInspectable<object>.FromManaged(coreWindow);
        if (unknown == 0)
            throw new InvalidOperationException("CoreWindow 的 IUnknown 为空。");

        try
        {
            Guid iid = IID_ICoreWindowInterop;
            int hr = Marshal.QueryInterface(unknown, ref iid, out nint interop);
            if (hr < 0 || interop == 0)
            {
                Marshal.ThrowExceptionForHR(hr < 0 ? hr : unchecked((int)0x80004002));
            }

            try
            {
                nint vtbl = Marshal.ReadIntPtr(interop);
                nint slot = Marshal.ReadIntPtr(vtbl, WindowHandleVtableSlot * IntPtr.Size);
                var getWindowHandle = Marshal.GetDelegateForFunctionPointer<GetWindowHandleFn>(slot);
                int hrCall = getWindowHandle(interop, out nint hwnd);
                Marshal.ThrowExceptionForHR(hrCall);
                if (hwnd == 0)
                    throw new InvalidOperationException("ICoreWindowInterop.get_WindowHandle 返回了 0。");
                return hwnd;
            }
            finally
            {
                Marshal.Release(interop);
            }
        }
        finally
        {
            Marshal.Release(unknown);
        }
    }
}
