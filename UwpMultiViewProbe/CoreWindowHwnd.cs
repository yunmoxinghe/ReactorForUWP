using System;
using System.Runtime.InteropServices;
using Windows.UI.Core;

namespace UwpMultiViewProbe;

/// <summary>
/// UWP 取 HWND 的唯一通道：<c>CoreWindow</c> → <c>ICoreWindowInterop</c>。
/// 与框架侧 <c>UwpWindowInterop</c> 同一实现，这里刻意复制一份而不是引用，
/// 保持探针对框架零依赖。
/// </summary>
internal static class CoreWindowHwnd
{
    private static readonly Guid IID_ICoreWindowInterop = new("45D64A29-A63E-4CB6-B498-5781D298CB4F");
    private const int WindowHandleVtableSlot = 3;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetWindowHandleFn(nint thisPtr, out nint windowHandle);

    public static nint TryGetHwnd()
    {
        var coreWindow = CoreWindow.GetForCurrentThread();
        if (coreWindow is null) return 0;

        nint unknown = WinRT.MarshalInspectable<object>.FromManaged(coreWindow);
        if (unknown == 0) return 0;
        try
        {
            Guid iid = IID_ICoreWindowInterop;
            if (Marshal.QueryInterface(unknown, ref iid, out nint interop) < 0 || interop == 0) return 0;
            try
            {
                nint vtbl = Marshal.ReadIntPtr(interop);
                nint slot = Marshal.ReadIntPtr(vtbl, WindowHandleVtableSlot * IntPtr.Size);
                var fn = Marshal.GetDelegateForFunctionPointer<GetWindowHandleFn>(slot);
                return fn(interop, out nint hwnd) < 0 ? 0 : hwnd;
            }
            finally { Marshal.Release(interop); }
        }
        finally { Marshal.Release(unknown); }
    }
}
