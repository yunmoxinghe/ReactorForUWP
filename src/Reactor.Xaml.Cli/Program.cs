using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.UI.Reactor.Xaml.Translator;

// Reactor.Xaml.Cli — build-time tool.
//
// Scans the consumer's C# source files for methods annotated [ReactorXaml] and writes one
// WinUI 2 .xaml Page file per method into the output directory. Those .xaml files are
// <Page> items that the UWP XAML compiler bakes into XBF; at runtime the source generator's
// Load_X() calls Application.LoadComponent(uri, Nested) to materialize them — the SAME path
// the official UWP template uses for its own pages. When the app is built with `dotnet build`
// (which cannot run the Framework XAML compiler) the .xaml files simply produce no XBF and
// Load_X() falls back to XamlReader.Load of the const string the generator also emitted.
//
// Usage:
//   Reactor.Xaml.Cli <outputDir> <sourceFile1> [sourceFile2 ...]
//   Reactor.Xaml.Cli <outputDir> @<responseFile>
//     responseFile lists one source path per line (used for large Compile sets).
//
// Exit code 0 = success (even if zero files were emitted). Non-zero = tool error.
namespace Microsoft.UI.Reactor.Xaml.Cli;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("usage: Reactor.Xaml.Cli <outputDir> <sourceFile> [@responseFile]");
            return 2;
        }

        // Zero-cache guard: print this binary's build stamp (the DLL's last-write time).
        // If you ever see stale output, compare this timestamp against your last edit —
        // an old stamp means you are running a cached copy, not the current source.
        try
        {
            // AppContext.BaseDirectory is single-file/AOT safe (Assembly.Location is not).
            var self = Path.Combine(AppContext.BaseDirectory, "Reactor.Xaml.Cli.dll");
            var stamp = File.Exists(self)
                ? File.GetLastWriteTime(self).ToString("yyyy-MM-dd HH:mm:ss")
                : "?";
            Console.WriteLine($"[reactor-xaml] cli build: {stamp}  ({self})");
        }
        catch { /* stamp is best-effort, never fatal */ }

        var outputDir = args[0];
        var sourceFiles = new List<string>();

        for (int i = 1; i < args.Length; i++)
        {
            var a = args[i];
            if (a.StartsWith("@", StringComparison.Ordinal))
            {
                var listFile = a.Substring(1);
                if (!File.Exists(listFile))
                {
                    Console.Error.WriteLine($"response file not found: {listFile}");
                    return 3;
                }
                foreach (var line in File.ReadAllLines(listFile))
                {
                    var trimmed = line.Trim();
                    if (trimmed.Length > 0 && !trimmed.StartsWith("#", StringComparison.Ordinal))
                        sourceFiles.Add(trimmed);
                }
            }
            else
            {
                sourceFiles.Add(a);
            }
        }

        try
        {
            var written = ReactorXamlScanner.ScanAndEmit(sourceFiles, outputDir,
                log: m => Console.WriteLine("[reactor-xaml] " + m),
                // XBF 载体：LoadComponent(Page, uri, Nested) 要求 XAML 根与 component 兼容，
                // 所以磁盘上的 .xaml 必须是 <Page> 包住控件树（生成器里的 const 文本仍是裸根，
                // 供 XamlReader.Load 回退）。
                wrapInPage: true,
                // 陈旧页由这里按名册删（导出之后再删）。放在调用方"先删空再导出"会让每个
                // 文件的 mtime 每次都变，下游增量判据全部失效——见 ScanAndEmit 的注释。
                pruneStale: true);
            Console.WriteLine($"[reactor-xaml] {written} .xaml page(s) in {outputDir}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[reactor-xaml] fatal: {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }
}
