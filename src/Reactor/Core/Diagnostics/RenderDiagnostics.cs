using System;
using System.IO;
using System.Text;

namespace Microsoft.UI.Reactor.Core.Diagnostics;

/// <summary>
/// 渲染/协调诊断辅助：当 COM 异常（如 0x80004005）在原生层抛出、自带托管栈为空时，
/// 在 catch 点记录当时的托管栈，便于定位"协调到哪一行 WinRT 调用失败"。
/// 写入应用 LocalState/crash-log.txt（与样例端的崩溃日志器同一文件）。
/// </summary>
public static class RenderDiagnostics
{
    public static void CaptureReconcileFailure(Exception ex, string? phase)
    {
        try
        {
            string? dir = null;
            try { dir = Windows.Storage.ApplicationData.Current?.LocalFolder?.Path; } catch { }
            if (string.IsNullOrEmpty(dir)) dir = System.IO.Path.GetTempPath();
            var path = System.IO.Path.Combine(dir, "crash-log.txt");
            var sb = new StringBuilder();
            sb.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] EXCEPTION @Reconcile");
            sb.AppendLine($"Phase: {phase ?? "(none)"}");
            sb.AppendLine($"Type: {ex?.GetType().FullName}");
            sb.AppendLine($"HResult: 0x{(ex is System.Runtime.InteropServices.COMException ce ? (uint)ce.HResult : 0):X8}");
            sb.AppendLine($"Message: {ex?.Message}");
            sb.AppendLine("Managed stack at catch (reconcile):");
            sb.AppendLine(Environment.StackTrace);
            sb.AppendLine(new string('=', 70));
            System.IO.File.AppendAllText(path, sb.ToString());
        }
        catch { }
    }
}
