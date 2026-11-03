using System;
using System.Diagnostics;
using System.IO;

namespace UwpSmoke;

/// <summary>
/// 冒烟证据日志：每行带单调递增时间戳，同步追加双写到
/// <list type="bullet">
/// <item><c>%TEMP%\reactor-uwp-smoke\smoke.log</c> —— 轮询主通道，
/// 路径不依赖包身份，runner 无需先算 PackageFamilyName；</item>
/// <item>包 <c>LocalState\smoke.log</c> —— 包身份活着的旁证
/// （ApplicationData.Current 能解析即证明激活带身份）。</item>
/// </list>
/// 全部 AppendAllText 同步写：进程正常退出 / 崩溃都不丢行。
/// </summary>
internal static class Evidence
{
    public static readonly string TempLogPath =
        Path.Combine(Path.GetTempPath(), "reactor-uwp-smoke", "smoke.log");

    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static string? _localLog;

    /// <summary>清场并落第一行。必须在 OnLaunched 里、挂载之前调用。</summary>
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
            var lf = Windows.Storage.ApplicationData.Current;
            _localLog = Path.Combine(lf.LocalFolder.Path, "smoke.log");
            File.WriteAllText(_localLog, string.Empty);
            // PackageFamilyName 不在 ApplicationData 上，取自包身份：
            // Package.Current 能解析本身就是"激活带包身份"的证据。
            var pfn = Windows.ApplicationModel.Package.Current.Id.FamilyName;
            Log($"START pid={Environment.ProcessId} packageFamilyName={pfn}");
        }
        catch (Exception ex)
        {
            _localLog = null;
            Log($"START pid={Environment.ProcessId} 包身份/LocalState不可用: {ex.Message}");
        }
    }

    public static void Log(string message)
    {
        var line = $"[smoke +{Clock.Elapsed.TotalSeconds:0.000}s] {message}";
        try { File.AppendAllText(TempLogPath, line + Environment.NewLine); } catch { }
        if (_localLog is not null)
        {
            try { File.AppendAllText(_localLog, line + Environment.NewLine); } catch { }
        }
    }
}
