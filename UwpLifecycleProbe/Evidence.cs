using System;
using System.Diagnostics;
using System.IO;

namespace UwpLifecycleProbe;

/// <summary>
/// 生命周期证据日志：每行带单调递增时间戳，同步双写
/// <list type="bullet">
/// <item><c>%TEMP%\reactor-uwp-lifecycle\lifecycle.log</c> —— 轮询主通道，路径不依赖包身份；</item>
/// <item>包 <c>LocalState\lifecycle.log</c> —— 包身份活着的旁证。</item>
/// </list>
/// 全部同步 AppendAllText：进程被平台 terminate（UWP 挂起后被回收）也不丢行。
/// </summary>
internal static class Evidence
{
    public static readonly string TempLogPath =
        Path.Combine(Path.GetTempPath(), "reactor-uwp-lifecycle", "lifecycle.log");

    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static string? _localLog;

    /// <summary>清场并落第一行；必须在启动任何 Reactor 类型之前调用。</summary>
    public static void Start()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(TempLogPath)!);
            File.WriteAllText(TempLogPath, string.Empty);
        }
        catch
        {
            // 临时目录写不了就只靠 LocalState，不拦启动。
        }

        try
        {
            var local = Windows.Storage.ApplicationData.Current;
            _localLog = Path.Combine(local.LocalFolder.Path, "lifecycle.log");
            File.WriteAllText(_localLog, string.Empty);
            Log($"EVIDENCE_START pid={Environment.ProcessId} " +
                $"packageFamilyName={Windows.ApplicationModel.Package.Current.Id.FamilyName}");
        }
        catch (Exception ex)
        {
            _localLog = null;
            Log($"EVIDENCE_START pid={Environment.ProcessId} 包身份/LocalState 不可用: {ex.Message}");
        }
    }

    public static void Log(string message)
    {
        var line = $"[life +{Clock.Elapsed.TotalSeconds:0.000}s t{Environment.CurrentManagedThreadId}] {message}";
        try { File.AppendAllText(TempLogPath, line + Environment.NewLine); } catch { }
        if (_localLog is not null)
        {
            try { File.AppendAllText(_localLog, line + Environment.NewLine); } catch { }
        }
    }

    /// <summary>
    /// 把多行栈压成一行（日志是按行 grep 的，多行栈会打乱时间线），并只保留前
    /// <paramref name="max"/> 帧。
    /// </summary>
    public static string Compact(string? stack, int max)
    {
        if (string.IsNullOrWhiteSpace(stack)) return "<empty>";
        var lines = stack!.Split('\n');
        var parts = new System.Collections.Generic.List<string>(max);
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            // 去掉 "at " 前缀和方法签名里的参数噪音，只留类型.方法
            if (line.StartsWith("at ", StringComparison.Ordinal)) line = line.Substring(3).Trim();
            var paren = line.IndexOf('(');
            if (paren > 0) line = line.Substring(0, paren);
            parts.Add(line);
            if (parts.Count >= max) break;
        }
        return string.Join(" <- ", parts);
    }

    /// <summary>异常展开：类型 + 消息 + （递归）内部异常，一行写完便于 run 脚本 grep。</summary>
    public static string Flatten(Exception? ex)
    {
        if (ex is null) return "<null>";
        var text = $"{ex.GetType().Name}(0x{ex.HResult:X8}): {ex.Message}";
        for (var inner = ex.InnerException; inner is not null; inner = inner.InnerException)
            text += $" <- {inner.GetType().Name}(0x{inner.HResult:X8}): {inner.Message}";
        return text;
    }
}
