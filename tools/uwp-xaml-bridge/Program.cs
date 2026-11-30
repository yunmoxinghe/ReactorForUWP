using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;

namespace UwpXamlBridge
{
    /// <summary>
    /// 官方 XamlCompiler.exe 的 UWP 对应物：JSON in / JSON out 的薄跳板。
    /// Core MSBuild 侧 InputSerializer 写 input.json，本 exe 在 net472 进程里
    /// 用反射加载 Windows Kits 的 UWP CompileXaml 任务（微软官方编译器内核），
    /// 调 Execute()，再把输出与日志写进 output.json；OutputDeserializer 回放给 MSBuild。
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (Environment.GetEnvironmentVariable("REACTOR_XAML_BRIDGE_DIAG") == "1")
            {
                AppDomain.CurrentDomain.FirstChanceException += (sender, e) =>
                {
                    try
                    {
                        File.AppendAllText(
                            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bridge-diag.txt"),
                            "EX:" + e.Exception.GetType().FullName + ": " + e.Exception.Message +
                            Environment.NewLine + (e.Exception.StackTrace ?? "") + Environment.NewLine);
                    }
                    catch { }
                };
            }
            try
            {
                if (args.Length != 2)
                {
                    Console.Error.WriteLine("Usage: UwpXamlBridge.exe <input.json> <output.json>");
                    return 2;
                }

                var input = JsonConvert.DeserializeObject<CompilerInputs>(File.ReadAllText(args[0]));
                if (input == null) throw new InvalidOperationException("input.json is empty");

                string taskDll = ResolveKitsTaskDll(input);
                if (!File.Exists(taskDll))
                {
                    Console.Error.WriteLine("UWP XAML compiler not found: " + taskDll);
                    return 3;
                }

                var asm = Assembly.LoadFrom(taskDll);
                var taskType = asm.GetType("Microsoft.Windows.UI.Xaml.Build.Tasks.CompileXaml", true);
                object task = Activator.CreateInstance(taskType);

                // IBuildEngine 由独立程序集提供，主 exe 不编译期引用 Framework，
                // 避免与 Kits 任务引用的 Microsoft.Build.Utilities.v4.0 身份冲突。
                var engineAsm = Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BridgeEngine.dll"));
                var engineType = engineAsm.GetType("BridgeEngine.CaptureEngine", true);
                object engine = Activator.CreateInstance(engineType);
                taskType.GetProperty("BuildEngine").SetValue(task, engine, null);

                MapInput(input, taskType, task, taskDll);

                var execute = taskType.GetMethod("Execute", BindingFlags.Public | BindingFlags.Instance);
                bool ok = (bool)execute.Invoke(task, null);

                var output = new CompilerOutputs
                {
                    GeneratedCodeFiles = Str(GetProp(taskType, task, "GeneratedCodeFiles")),
                    GeneratedXamlFiles = Str(GetProp(taskType, task, "GeneratedXamlFiles")),
                    GeneratedXbfFiles = Str(GetProp(taskType, task, "GeneratedXbfFiles")),
                    GeneratedXamlPagesFiles = Str(GetProp(taskType, task, "GeneratedXamlPagesFiles")),
                    MSBuildLogEntries = ReadLogs(engine)
                };

                File.WriteAllText(args[1], JsonConvert.SerializeObject(output));
                return ok ? 0 : 1;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("UwpXamlBridge: " + ex.GetType().FullName + ": " + ex.Message);
                return 4;
            }
        }

        private static string ResolveKitsTaskDll(CompilerInputs input)
        {
            const string relative = "XamlCompiler\\Microsoft.Windows.UI.Xaml.Build.Tasks.dll";
            string sdk = input.WindowsSdkPath;
            if (string.IsNullOrEmpty(sdk)) return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, relative);

            // 优先用 PlatformXmlDir（Core 侧传的 UAP 版本目录），其次扫描已安装的 SDK。
            // 不能用 TargetPlatformMinVersion：它往往比本机安装的 SDK 旧。
            var candidates = new List<string>();
            if (!string.IsNullOrEmpty(input.PlatformXmlDir))
                candidates.Add(Path.GetFileName(input.PlatformXmlDir.TrimEnd(Path.DirectorySeparatorChar)));
            string binRoot = Path.Combine(sdk, "bin");
            if (Directory.Exists(binRoot))
                candidates.AddRange(Directory.GetDirectories(binRoot)
                    .Select(Path.GetFileName)
                    .OrderByDescending(v => v, StringComparer.OrdinalIgnoreCase));

            foreach (string version in candidates.Where(v => !string.IsNullOrEmpty(v)))
            {
                string dll = Path.Combine(sdk, "bin", version, relative);
                if (File.Exists(dll)) return dll;
            }
            return Path.Combine(sdk, "bin", SdkVersion(input), relative);
        }

        private static string SdkVersion(CompilerInputs input)
        {
            if (!string.IsNullOrEmpty(input.PlatformXmlDir))
                return Path.GetFileName(input.PlatformXmlDir.TrimEnd(Path.DirectorySeparatorChar));
            return input.TargetPlatformMinVersion;
        }

        private static object GetProp(Type t, object obj, string name)
        {
            var p = t.GetProperty(name);
            return p == null ? null : p.GetValue(obj, null);
        }

        private static void Set(Type t, object obj, string name, object value)
        {
            if (value == null) return;
            var p = t.GetProperty(name);
            if (p != null && p.CanWrite) p.SetValue(obj, value, null);
        }

        private static object MakeItems(Type taskType, List<MSBuildItem> list, Assembly utilitiesAsm)
        {
            if (list == null) return null;
            var taskItemType = utilitiesAsm.GetType("Microsoft.Build.Utilities.TaskItem")
                               ?? utilitiesAsm.GetType("Microsoft.Build.Framework.TaskItem");
            if (taskItemType == null) return null;

            var arr = Array.CreateInstance(taskItemType, list.Count);
            var setMetadata = taskItemType.GetMethod("SetMetadata");
            for (int i = 0; i < list.Count; i++)
            {
                var src = list[i];
                object item = Activator.CreateInstance(taskItemType, src.ItemSpec);
                if (setMetadata != null)
                {
                    Action<string, string> put = (name, value) =>
                    {
                        if (value != null) setMetadata.Invoke(item, new object[] { name, value });
                    };
                    put("DependentUpon", src.DependentUpon);
                    // FullPath/FileName 等是保留元数据，TaskItem 会按 ItemSpec 自动算。
                    put("IsSystemReference", src.IsSystemReference ? "true" : "false");
                    put("IsNuGetReference", src.IsNuGetReference ? "true" : "false");
                    put("IsStaticLibraryReference", src.IsStaticLibraryReference ? "true" : "false");
                    put("MSBuild_Link", src.MSBuild_Link);
                    put("MSBuild_TargetPath", src.MSBuild_TargetPath);
                    put("MSBuild_XamlResourceMapName", src.MSBuild_XamlResourceMapName);
                    put("MSBuild_XamlComponentResourceLocation", src.MSBuild_XamlComponentResourceLocation);
                    put("ExcludedFromBuild", src.ExcludedFromBuild);
                }
                arr.SetValue(item, i);
            }
            return arr;
        }

        private static List<string> Str(object itemsObj)
        {
            var result = new List<string>();
            if (itemsObj == null) return result;
            foreach (object o in (IEnumerable)itemsObj)
            {
                var p = o.GetType().GetProperty("ItemSpec");
                result.Add(p == null ? o.ToString() : (string)p.GetValue(o, null));
            }
            return result;
        }

        private static List<LogEntry> ReadLogs(object engine)
        {
            var result = new List<LogEntry>();
            var prop = engine.GetType().GetProperty("Logs");
            if (prop == null) return result;
            var logs = prop.GetValue(engine, null) as IEnumerable;
            if (logs == null) return result;
            foreach (object log in logs)
            {
                result.Add(new LogEntry
                {
                    Type = Int(log, "Type"),
                    SubCategory = Str(log, "SubCategory"),
                    ErrorCode = Str(log, "ErrorCode"),
                    HelpKeyword = Str(log, "HelpKeyword"),
                    File = Str(log, "File"),
                    LineNumber = Int(log, "LineNumber"),
                    ColumnNumber = Int(log, "ColumnNumber"),
                    EndLineNumber = Int(log, "EndLineNumber"),
                    EndColumnNumber = Int(log, "EndColumnNumber"),
                    Message = Str(log, "Message")
                });
            }
            return result;
        }

        private static int Int(object obj, string name)
        {
            var p = obj.GetType().GetProperty(name);
            return p == null ? 0 : Convert.ToInt32(p.GetValue(obj, null));
        }

        private static string Str(object obj, string name)
        {
            var p = obj.GetType().GetProperty(name);
            return p == null ? null : p.GetValue(obj, null) as string;
        }

        private static void MapInput(CompilerInputs i, Type t, object task, string taskDll)
        {
            // TaskItem 必须与 Kits 任务基类同源（Microsoft.Build.Utilities.v4.0），
            // 不能用 Core 的 TaskItem。从已加载的 task 程序集反查该引用。
            var utilitiesAsm = Assembly.Load("Microsoft.Build.Utilities.v4.0");
            Func<List<MSBuildItem>, object> items = list => MakeItems(t, list, utilitiesAsm);

            Set(t, task, "ProjectPath", i.ProjectPath);
            Set(t, task, "Language", i.Language ?? "C#");
            Set(t, task, "LanguageSourceExtension", i.LanguageSourceExtension ?? ".cs");
            Set(t, task, "OutputPath", i.OutputPath);
            Set(t, task, "ReferenceAssemblies", items(i.ReferenceAssemblies));
            Set(t, task, "TargetPlatformMinVersion", i.TargetPlatformMinVersion);
            Set(t, task, "ReferenceAssemblyPaths", items(i.ReferenceAssemblyPaths));
            Set(t, task, "BuildConfiguration", i.BuildConfiguration);
            Set(t, task, "ForceSharedStateShutdown", i.ForceSharedStateShutdown);
            Set(t, task, "DisableXbfGeneration", i.DisableXbfGeneration);
            Set(t, task, "DisableXbfLineInfo", i.DisableXbfLineInfo);
            Set(t, task, "EnableXBindDiagnostics", i.EnableXBindDiagnostics);
            Set(t, task, "ClIncludeFiles", items(i.ClIncludeFiles));
            Set(t, task, "CIncludeDirectories", i.CIncludeDirectories);
            Set(t, task, "XamlApplications", items(i.XamlApplications));
            Set(t, task, "XamlPages", items(i.XamlPages));
            Set(t, task, "LocalAssembly", items(i.LocalAssembly));
            Set(t, task, "SdkXamlPages", items(i.SdkXamlPages));
            Set(t, task, "ProjectName", i.ProjectName);
            Set(t, task, "IsPass1", i.IsPass1);
            Set(t, task, "RootNamespace", i.RootNamespace);
            Set(t, task, "OutputType", i.OutputType);
            Set(t, task, "PriIndexName", i.PriIndexName);
            Set(t, task, "CodeGenerationControlFlags", i.CodeGenerationControlFlags);
            Set(t, task, "XAMLFingerprint", i.XAMLFingerprint);
            Set(t, task, "FingerprintIgnorePaths", i.FingerprintIgnorePaths);
            Set(t, task, "VCInstallDir", ResolveVcInstallDir(i));
            Set(t, task, "WindowsSdkPath", i.WindowsSdkPath);
            Set(t, task, "CompileMode", i.CompileMode ?? "RealBuildPass2");
            Set(t, task, "SavedStateFile", i.SavedStateFile);
            Set(t, task, "RootsLog", i.RootsLog);
            Set(t, task, "SuppressWarnings", i.SuppressWarnings);
            Set(t, task, "XamlResourceMapName", i.XamlResourceMapName);
            Set(t, task, "XamlComponentResourceLocation", i.XamlComponentResourceLocation);
            Set(t, task, "XamlPlatform", i.XamlPlatform);
            Set(t, task, "EnableTypeInfoReflection", i.EnableTypeInfoReflection);
            Set(t, task, "EnableDefaultValidationContextGeneration", i.EnableDefaultValidationContextGeneration);
            Set(t, task, "TargetFileName", i.TargetFileName);
            Set(t, task, "IgnoreSpecifiedTargetPlatformMinVersion", i.IgnoreSpecifiedTargetPlatformMinVersion);

            // Kits UWP 内核与官方 WinUI3 内核的关键差异：
            //   · 官方读 GenXbfPath，Targets 传包内 tools 根；
            //   · UWP 只读 WindowsSdkPath + PlatformXmlDir，从 Platform.xml 推 SDK 版本后
            //     同时填 GenXbf32Path/64Path/Arm64Path。
            // 绝不能设 GenXbf32Path：Kits 见它非空就把 64 位路径清空，x64 进程会因
            // path1=null 抛 WMC9999。
            Set(t, task, "PlatformXmlDir", ResolvePlatformXmlDir(i));
        }

        private static string ResolvePlatformXmlDir(CompilerInputs i)
        {
            if (!string.IsNullOrEmpty(i.PlatformXmlDir) && File.Exists(Path.Combine(i.PlatformXmlDir, "Platform.xml")))
                return i.PlatformXmlDir;
            if (string.IsNullOrEmpty(i.WindowsSdkPath)) return null;

            string root = Path.Combine(i.WindowsSdkPath, "Platforms", "UAP");
            if (!Directory.Exists(root)) return null;
            var dirs = Directory.GetDirectories(root)
                .Where(d => File.Exists(Path.Combine(d, "Platform.xml")))
                .OrderByDescending(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase)
                .ToArray();
            return dirs.Length == 0 ? null : dirs[0];
        }

        private static string ResolveVcInstallDir(CompilerInputs i)
        {
            if (!string.IsNullOrEmpty(i.VCInstallDir)) return i.VCInstallDir;
            string env = Environment.GetEnvironmentVariable("VCToolsInstallDir");
            if (!string.IsNullOrEmpty(env)) return env;
            string vs = Environment.GetEnvironmentVariable("VSINSTALLDIR");
            if (!string.IsNullOrEmpty(vs)) return Path.Combine(vs, "VC");

            string baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft Visual Studio");
            if (!Directory.Exists(baseDir)) return null;
            var vc = Directory.GetDirectories(baseDir)
                .SelectMany(e => Directory.GetDirectories(e))
                .Select(d => Path.Combine(d, "VC"))
                .Where(Directory.Exists)
                .OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            return vc;
        }
    }
}
