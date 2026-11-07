// 诊断工具：在 UI 线程疑似卡死（消息泵停滞）时，把最后已知相位 + UI 线程栈 + 模块清单
// 落盘，并尝试写一个全量 minidump，供事后定位"执行任何操作都卡死"的堵点。
//
// 工作原理（与 UWP 输入链路对应）：UWP 的所有指针/键盘输入都依赖 UI 线程的消息泵；
// 一旦 UI 线程被某段同步代码堵住，命中测试（依赖 UI 线程）无法返回，全部输入失效 ——
// 表现就是"任何操作都卡死"。本看门狗不依赖外部调试器，纯托管侧即可给出卡死瞬间的
// 相位与栈线索。
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Windows.Storage;
using Windows.System;

namespace WinUIGalleryReactor.Diagnostics;

public static class HangWatchdog
{
    // 卡死判定阈值：UI 线程连续 1.5 秒没有泵过消息（即没有心跳）即视为卡死。
    // 阈值调低，确保 minidump 在卡死窗口内（而非卡死自行恢复之后）落盘。
    private static readonly long StallThresholdTicks = (long)(1.5 * Stopwatch.Frequency);

    // 抓完整托管栈（Environment.StackTrace）在 UI 线程上很贵：原来每次 MarkPhase
    // 和每 250ms 心跳都抓一次，是持续性的 UI 线程开销。默认只写时间戳；确需排查
    // 卡死时设环境变量 REACTOR_HANG_STACK=1 再打开栈采样，minidump 始终保留。
    private static readonly bool s_captureStacks =
        Environment.GetEnvironmentVariable("REACTOR_HANG_STACK") == "1";

    private static DispatcherQueue? _uiDq;
    private static string? _folder;
    private static long _lastBeat = 0;
    private static int _reported = 0;
    private static readonly Stopwatch _sw = Stopwatch.StartNew();

    // 相位标记：由 UI 线程在关键操作入口写入（导航、页面渲染、共用源码视图等）。
    private static volatile string? _lastPhase;
    private static long _phaseTime = 0;
    // 最近一次进入相位时的托管调用栈（卡死往往发生在该相位内部，此栈给出进入路径）。
    private static volatile string? _phaseStack;
    // 最近一次 UI 线程心跳时记录的托管栈（仅作辅助线索）。
    private static volatile string? _lastUiStack;

    /// <summary>
    /// 在关键操作入口调用，记录当前相位（应在 UI 线程调用）。
    /// </summary>
    public static void MarkPhase(string phase)
    {
        _lastPhase = phase;
        _phaseTime = Stopwatch.GetTimestamp();
        if (s_captureStacks)
        {
            try { _phaseStack = Environment.StackTrace; } catch { }
        }
    }

    /// <summary>
    /// 供崩溃日志器读取：最近一次进入的相位（最后执行到的关键操作）。
    /// </summary>
    public static string? LastPhase => _lastPhase;

    /// <summary>
    /// 记录异常详情（含 catch 时刻的托管栈），用于在 COM 异常原生抛出、自带栈为空时，
    /// 仍能把"协调/渲染到哪一行 WinRT 调用失败"写出来。追加到 LocalState/crash-log.txt。
    /// </summary>
    public static void LogExceptionDetail(Exception ex, string where)
    {
        try
        {
            string dir = _folder ?? Windows.Storage.ApplicationData.Current?.LocalFolder?.Path
                         ?? Path.GetTempPath();
            var path = Path.Combine(dir, "crash-log.txt");
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] EXCEPTION @{where}");
            sb.AppendLine($"Phase: {_lastPhase ?? "(none)"}");
            sb.AppendLine($"Type: {ex?.GetType().FullName}");
            sb.AppendLine($"HResult: 0x{(ex is System.Runtime.InteropServices.COMException ce ? (uint)ce.HResult : 0):X8}");
            sb.AppendLine($"Message: {ex?.Message}");
            sb.AppendLine("Managed stack at catch (reconcile/render):");
            sb.AppendLine(Environment.StackTrace);
            sb.AppendLine(new string('=', 70));
            File.AppendAllText(path, sb.ToString());
        }
        catch { }
    }

    /// <summary>
    /// 启动看门狗。应在 UI dispatcher 可用后调用（例如 ReactorApp.Run 的 configure 回调里）。
    /// </summary>
    public static void Start(DispatcherQueue uiDq)
    {
        _uiDq = uiDq;
        try { _folder = ApplicationData.Current?.LocalFolder?.Path; } catch { _folder = null; }
        _lastBeat = Stopwatch.GetTimestamp();

        // 用专用后台线程（Thread.Sleep，而非 Task.Delay/线程池定时器）轮询，
        // 避免 UI 线程卡死拖垮线程池定时器导致报告严重延迟。
        var t = new Thread(WatchLoop) { IsBackground = true, Name = "HangWatchdog" };
        t.Start();
    }

    private static void WatchLoop()
    {
        // 给启动留 3 秒宽限，避免首屏重渲染被误报。
        Thread.Sleep(3000);
        while (true)
        {
            try
            {
                // 让 UI 线程每 250ms 刷新一次心跳。默认只写一个 long，不做栈采样。
                _uiDq?.TryEnqueue(DispatcherQueuePriority.Normal, () =>
                {
                    if (s_captureStacks) _lastUiStack = Environment.StackTrace;
                    _lastBeat = Stopwatch.GetTimestamp();
                });
            }
            catch { /* 不干扰主流程 */ }

            Thread.Sleep(250);

            long elapsed = Stopwatch.GetTimestamp() - _lastBeat;
            if (elapsed > StallThresholdTicks && Interlocked.Exchange(ref _reported, 1) == 0)
            {
                try { Report(elapsed); } catch { /* 报告本身失败不影响进程 */ }
            }
        }
    }

    private static void Report(long elapsedTicks)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"[{DateTime.Now:HH:mm:ss.fff}] HANG DETECTED");
        sb.AppendLine($"UI thread idle for ~{elapsedTicks / (double)Stopwatch.Frequency:F1}s");
        sb.AppendLine($"Last phase mark : {_lastPhase ?? "(none)"}");
        if (_phaseTime != 0)
            sb.AppendLine($"Phase set ~{(Stopwatch.GetTimestamp() - _phaseTime) / (double)Stopwatch.Frequency:F1}s ago");
        sb.AppendLine($"Call stack at phase mark (entry into the last operation):");
        sb.AppendLine(_phaseStack ?? "(none)");
        sb.AppendLine();
        sb.AppendLine($"Last UI heartbeat stack (captured before stall):");
        sb.AppendLine(_lastUiStack ?? "(none)");
        sb.AppendLine();
        sb.AppendLine("Loaded modules (for dump address resolution):");
        try
        {
            foreach (ProcessModule m in Process.GetCurrentProcess().Modules)
                sb.AppendLine($"  {m.ModuleName}  {m.BaseAddress.ToInt64():X}");
        }
        catch { }

        var reportPath = Path.Combine(_folder ?? Path.GetTempPath(), "hang-report.txt");
        try { File.WriteAllText(reportPath, sb.ToString()); } catch { }

        // 卡死（UI 线程长时间无心跳）时，默认写一个"快速 mini-dump"（仅线程调用栈，
        // 几百 KB，瞬间完成，不会像全量 dump 那样挂起进程几十秒）。它足以用 dotnet-dump
        // 读出 UI 线程的托管+原生栈，定位到底卡在哪一行。设 REACTOR_HANG_DUMP=0 可关闭。
        var dumpEnv = Environment.GetEnvironmentVariable("REACTOR_HANG_DUMP");
        if (dumpEnv != "0")
        {
            try
            {
                var dumpPath = Path.Combine(_folder ?? Path.GetTempPath(), "hang.dmp");
                MiniDumpWrite(Process.GetCurrentProcess(), dumpPath, MiniDumpNormal);
            }
            catch { }
        }
    }

    // ── MiniDumpWriteDump P/Invoke ──────────────────────────────────────
    [DllImport("DbgHelp.dll", SetLastError = true, CallingConvention = CallingConvention.Winapi)]
    private static extern bool MiniDumpWriteDump(
        IntPtr hProcess, uint processId, SafeHandle hFile, int dumpType,
        IntPtr exceptionParam, IntPtr userStreamParam, IntPtr callbackParam);

    // MiniDumpNormal：仅捕获每个线程的调用栈（不含进程内存），文件小、写盘快，
    // 不会让应用卡死。足够用 dotnet-dump 读出卡死时的 UI 线程栈。
    private const int MiniDumpNormal = 0x00000000;

    private static void MiniDumpWrite(Process process, string path, int dumpType)
    {
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        MiniDumpWriteDump(
            process.Handle, (uint)process.Id, fs.SafeFileHandle, dumpType,
            IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
    }
}
