using System.Collections;
using System.Collections.Generic;
using Microsoft.Build.Framework;

namespace BridgeEngine
{
    // 编译器内核通过 IBuildEngine 回传日志。独立程序集 + 纯反射加载，避免主 exe
    // 同时引用 Microsoft.Build.Framework/Core 两套身份造成 FileLoadException。
    public sealed class LogEntryData
    {
        public int Type { get; set; }
        public string SubCategory { get; set; }
        public string ErrorCode { get; set; }
        public string HelpKeyword { get; set; }
        public string File { get; set; }
        public int LineNumber { get; set; }
        public int ColumnNumber { get; set; }
        public int EndLineNumber { get; set; }
        public int EndColumnNumber { get; set; }
        public string Message { get; set; }
    }

    public sealed class CaptureEngine : IBuildEngine
    {
        public List<LogEntryData> Logs { get; } = new List<LogEntryData>();

        public bool ContinueOnError { get { return false; } }
        public int LineNumberOfTaskNode { get { return 0; } }
        public int ColumnNumberOfTaskNode { get { return 0; } }
        public string ProjectFileOfTaskNode { get { return ""; } }

        public void LogErrorEvent(BuildErrorEventArgs e)
        {
            Logs.Add(new LogEntryData
            {
                Type = 2,
                SubCategory = e.Subcategory,
                ErrorCode = e.Code,
                HelpKeyword = e.HelpKeyword,
                File = e.File,
                LineNumber = e.LineNumber,
                ColumnNumber = e.ColumnNumber,
                EndLineNumber = e.EndLineNumber,
                EndColumnNumber = e.EndColumnNumber,
                Message = e.Message
            });
        }

        public void LogWarningEvent(BuildWarningEventArgs e)
        {
            Logs.Add(new LogEntryData
            {
                Type = 1,
                SubCategory = e.Subcategory,
                ErrorCode = e.Code,
                HelpKeyword = e.HelpKeyword,
                File = e.File,
                LineNumber = e.LineNumber,
                ColumnNumber = e.ColumnNumber,
                EndLineNumber = e.EndLineNumber,
                EndColumnNumber = e.EndColumnNumber,
                Message = e.Message
            });
        }

        public void LogMessageEvent(BuildMessageEventArgs e)
        {
            // 诊断开关：设 REACTOR_XAML_BRIDGE_DIAG=1 时把内核诊断（含未处理异常堆栈）
            // 写到 exe 目录，定位 WMC9999 这类被包装掉的真实抛点。
            if (System.Environment.GetEnvironmentVariable("REACTOR_XAML_BRIDGE_DIAG") != "1") return;
            try
            {
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(System.AppDomain.CurrentDomain.BaseDirectory, "bridge-diag.txt"),
                    (e.Message ?? "") + System.Environment.NewLine);
            }
            catch { }
        }

        public void LogCustomEvent(CustomBuildEventArgs e) { }

        public bool BuildProjectFile(string projectFileName, string[] targetNames, IDictionary globalProperties, IDictionary targetOutputs)
        {
            return true;
        }
    }
}
