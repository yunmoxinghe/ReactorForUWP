using System;
using System.Runtime.InteropServices;
using Windows.UI.Core;

namespace UwpLifecycleProbe;

/// <summary>
/// HWND 拓扑取证：把「CoreWindow 子 HWND → 顶层祖先」整条链的类名/矩形写进证据日志。
/// </summary>
/// <remarks>
/// <para>
/// 背景假说（待本类实证）：打包 UWP 应用的顶层窗口是 <c>ApplicationFrameWindow</c>，
/// <c>ICoreWindowInterop</c> 给出的 HWND 是它 client 区里的子窗口（类
/// <c>Windows.UI.Core.CoreWindow</c>）。框架垫片若把这个子 HWND 当顶层窗口做
/// 尺寸/位置/样式操作，就会出现"框架窗口里有个可独立改大小的无边框黑块"。
/// </para>
/// <para>
/// 取 HWND 的通道与 <c>UwpMultiViewProbe/CoreWindowHwnd.cs</c> 同一实现（刻意复制，
/// 保持探针对框架零依赖）。只写日志，不改任何窗口状态。
/// </para>
/// </remarks>
internal static class HwndChain
{
    private static readonly Guid IID_ICoreWindowInterop = new("45D64A29-A63E-4CB6-B498-5781D298CB4F");
    private const int WindowHandleVtableSlot = 3;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetWindowHandleFn(nint thisPtr, out nint windowHandle);

    public static void Log(string tag)
    {
        try
        {
            var coreWindow = CoreWindow.GetForCurrentThread();
            if (coreWindow is null) { Evidence.Log($"HWND_CHAIN[{tag}] coreWindow=null"); return; }

            nint core = TryGetHwnd(coreWindow);
            if (core == 0) { Evidence.Log($"HWND_CHAIN[{tag}] coreHwnd=0"); return; }
            Evidence.Log($"HWND_CHAIN[STEP] core=0x{core:X} ok");

            nint root = GetAncestor(core, GA_ROOT);
            nint rootOwner = GetAncestor(core, GA_ROOTOWNER);
            nint parent = GetParent(core);

            Evidence.Log(
                $"HWND_CHAIN[{tag}] core=0x{core:X} class='{GetClassName(core)}' rect={FormatRect(core)}");
            Evidence.Log(
                $"HWND_CHAIN[{tag}] root(GA_ROOT)=0x{root:X} class='{GetClassName(root)}' rect={FormatRect(root)}");
            Evidence.Log(
                $"HWND_CHAIN[{tag}] rootOwner(GA_ROOTOWNER)=0x{rootOwner:X} class='{GetClassName(rootOwner)}' " +
                $"parent=0x{parent:X} class='{GetClassName(parent)}'");

            EnumTopWindows(tag);
            LogStyles(tag, core);
        }
        catch (Exception ex)
        {
            Evidence.Log($"HWND_CHAIN[{tag}] THROW {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>枚举本进程全部顶层窗口（含 owned），逐个记类名/矩形/样式位。</summary>
    /// <remarks>
    /// 不用 EnumWindows：其回调参数在运行时编组禁用下抛 MarshalDirectiveException，
    /// 改走 GetTopWindow + GetWindow(GW_HWNDNEXT) 的 Z 序链表遍历。
    /// 本工程禁用运行时编组，<c>GetWindowThreadProcessId</c> 的 <c>out uint</c> 也会
    /// 触发 MarshalDirectiveException（"Cannot marshal managed types when the runtime
    /// marshalling system is disabled"），故改传非托管缓冲、手动读回 PID。
    /// </remarks>
    private static void EnumTopWindows(string tag)
    {
        uint pid = (uint)Environment.ProcessId;
        int visited = 0;
        for (nint hwnd = GetTopWindow(0); hwnd != 0; hwnd = GetWindow(hwnd, GW_HWNDNEXT))
        {
            visited++;
            nint pidBuf = Marshal.AllocHGlobal(4);
            try
            {
                _ = GetWindowThreadProcessId(hwnd, pidBuf);
                uint owner = (uint)Marshal.ReadInt32(pidBuf);
                if (owner == pid)
                {
                    Evidence.Log(
                        $"HWND_ENUM[{tag}] hwnd=0x{hwnd:X} class='{GetClassName(hwnd)}' " +
                        $"rect={FormatRect(hwnd)} style=0x{(long)GetWindowLongPtr(hwnd, GWL_STYLE):X} " +
                        $"exStyle=0x{(long)GetWindowLongPtr(hwnd, GWL_EXSTYLE):X} visible={IsWindowVisible(hwnd)}");
                }
            }
            finally { Marshal.FreeHGlobal(pidBuf); }
        }
        Evidence.Log($"HWND_ENUM[{tag}] scanned={visited}");
    }

    private static void LogStyles(string tag, nint hwnd)
    {
        // CoreWindow 的不可见性/裁剪位由平台自管，这里只取证据不做修改。
        Evidence.Log(
            $"HWND_STYLE[{tag}] core style=0x{(long)GetWindowLongPtr(hwnd, GWL_STYLE):X} " +
            $"exStyle=0x{(long)GetWindowLongPtr(hwnd, GWL_EXSTYLE):X} visible={IsWindowVisible(hwnd)}");
    }

    [DllImport("user32.dll")]
    private static extern nint GetTopWindow(nint hwnd);

    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint hwnd, uint cmd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hwnd, nint processId);

    private const uint GW_HWNDNEXT = 2;

    [DllImport("user32.dll")]
    private static extern nint GetWindowLongPtr(nint hwnd, int index);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hwnd);

    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;

    private static nint TryGetHwnd(CoreWindow coreWindow)
    {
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

    private static string GetClassName(nint hwnd)
    {
        if (hwnd == 0) return "<null>";
        // 本工程禁用运行时编组（StringBuilder 进 DllImport 会抛 MarshalDirectiveException），
        // 类名经非托管缓冲手动读出。
        nint buffer = Marshal.AllocHGlobal(512);
        try
        {
            int n = GetClassName(hwnd, buffer, 256);
            Evidence.Log($"HWND_CHAIN[STEP] GetClassName n={n}");
            return n > 0 ? Marshal.PtrToStringUni(buffer, n) : "<error>";
        }
        catch (Exception ex)
        {
            Evidence.Log($"HWND_CHAIN[STEP] GetClassName THROW {ex.GetType().Name}: {ex.Message}");
            throw;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static string FormatRect(nint hwnd)
    {
        if (hwnd == 0) return "<error>";
        // out 结构体参数在本工程会被运行时编组拦截，改非托管缓冲手动读。
        nint buffer = Marshal.AllocHGlobal(16);
        try
        {
            if (!GetWindowRect(hwnd, buffer)) return "<error>";
            int left = Marshal.ReadInt32(buffer, 0);
            int top = Marshal.ReadInt32(buffer, 4);
            int right = Marshal.ReadInt32(buffer, 8);
            int bottom = Marshal.ReadInt32(buffer, 12);
            return $"({left},{top})-({right},{bottom}) {right - left}x{bottom - top}";
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern nint GetParent(nint hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hWnd, nint lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hwnd, nint rect);

    private const uint GA_ROOT = 2;
    private const uint GA_ROOTOWNER = 3;
}
