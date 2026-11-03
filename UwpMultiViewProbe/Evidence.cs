using System;
using System.IO;
using System.Text;

namespace UwpMultiViewProbe;

/// <summary>
/// 逐行证据日志。UWP 的 <see cref="Path.GetTempPath"/> 落在包内 TempState，
/// 宿主的 %TEMP% 看不到；这里统一写 LocalState，由 run 脚本按包族名回读。
/// </summary>
internal static class Evidence
{
    private static readonly object Gate = new();
    private static string? _path;

    public static void Init()
    {
        try
        {
            var dir = Windows.Storage.ApplicationData.Current.LocalFolder.Path;
            Directory.CreateDirectory(dir);
            _path = Path.Combine(dir, "multiview.log");
            File.WriteAllText(_path, string.Empty, Encoding.UTF8);
        }
        catch
        {
            _path = null;
        }
    }

    public static void Log(string line)
    {
        var entry = $"[{DateTime.Now:HH:mm:ss.fff}] {line}";
        lock (Gate)
        {
            try
            {
                if (_path is not null) File.AppendAllText(_path, entry + Environment.NewLine, Encoding.UTF8);
            }
            catch { /* 证据通道不能反过来影响被测代码 */ }
        }
        System.Diagnostics.Debug.WriteLine(entry);
    }

    /// <summary>异常展开：类型 + HRESULT + 消息 + 内部异常 + 栈（截断到 12 帧）。</summary>
    public static string Flatten(Exception? ex)
    {
        if (ex is null) return "(null)";
        var sb = new StringBuilder();
        var depth = 0;
        for (var e = ex; e is not null && depth < 4; e = e.InnerException, depth++)
        {
            var tag = depth == 0 ? string.Empty : " <- ";
            sb.Append(tag).Append(e.GetType().Name).Append($"(0x{e.HResult:X8}) ").Append(e.Message.Replace('\n', ' '));
        }
        var stack = ex.StackTrace;
        if (!string.IsNullOrEmpty(stack))
        {
            var frames = stack!.Split('\n');
            var take = Math.Min(frames.Length, 12);
            for (var i = 0; i < take; i++) sb.Append(" | ").Append(frames[i].Trim());
        }
        return sb.ToString();
    }
}
