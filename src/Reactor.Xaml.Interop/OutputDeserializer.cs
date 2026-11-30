using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Microsoft.UI.Reactor.Xaml.Interop
{
    /// <summary>
    /// 官方 OutputDeserializer 的 UWP 对应物：读 output.json，还原产物项并在
    /// 当前 Core MSBuild 进程里回放 message/warning/error。
    /// </summary>
    public sealed class OutputDeserializer : Task
    {
        [Required] public string JsonFilePath { get; set; } = "";

        [Output] public ITaskItem[] GeneratedCodeFiles { get; private set; } = Array.Empty<ITaskItem>();
        [Output] public ITaskItem[] GeneratedXamlFiles { get; private set; } = Array.Empty<ITaskItem>();
        [Output] public ITaskItem[] GeneratedXbfFiles { get; private set; } = Array.Empty<ITaskItem>();
        [Output] public ITaskItem[] GeneratedXamlPagesFiles { get; private set; } = Array.Empty<ITaskItem>();

        public override bool Execute()
        {
            if (!File.Exists(JsonFilePath))
            {
                Log.LogError("UWP XAML 编译器未写出 output.json，可能已崩溃: {0}", JsonFilePath);
                return false;
            }

            try
            {
                var output = JsonSerializer.Deserialize(File.ReadAllText(JsonFilePath), XamlJsonContext.Default.CompilerOutputs);
                if (output == null) throw new InvalidOperationException("output.json is empty");

                GeneratedCodeFiles = ToItems(output.GeneratedCodeFiles);
                GeneratedXamlFiles = ToItems(output.GeneratedXamlFiles);
                GeneratedXbfFiles = ToItems(output.GeneratedXbfFiles);
                GeneratedXamlPagesFiles = ToItems(output.GeneratedXamlPagesFiles);

                bool ok = true;
                foreach (var entry in output.MSBuildLogEntries ?? new List<LogEntry>())
                {
                    string message = entry.Message ?? "";
                    switch (entry.Type)
                    {
                        case 1:
                            Log.LogWarning(entry.SubCategory, entry.ErrorCode, entry.HelpKeyword,
                                entry.File, entry.LineNumber, entry.ColumnNumber,
                                entry.EndLineNumber, entry.EndColumnNumber, "{0}", message);
                            break;
                        case 2:
                            Log.LogError(entry.SubCategory, entry.ErrorCode, entry.HelpKeyword,
                                entry.File, entry.LineNumber, entry.ColumnNumber,
                                entry.EndLineNumber, entry.EndColumnNumber, "{0}", message);
                            ok = false;
                            break;
                        default:
                            Log.LogMessage(MessageImportance.Low, "{0}", message);
                            break;
                    }
                }
                return ok;
            }
            catch (Exception ex)
            {
                Log.LogError("UWP XAML OutputDeserializer 失败: {0}", ex.Message);
                return false;
            }
        }

        private static ITaskItem[] ToItems(List<string>? paths)
        {
            return (paths ?? new List<string>())
                .Where(p => !string.IsNullOrEmpty(p))
                .Select(p => (ITaskItem)new TaskItem(p))
                .ToArray();
        }
    }
}
