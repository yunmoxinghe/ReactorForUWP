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
    /// 官方 InputSerializer 的 UWP 对应物：把 MSBuild 项/属性序列化成 input.json。
    /// 形状与 Microsoft.UI.Xaml.Markup.Compiler.MSBuildInterop.CompilerInputs 对齐。
    /// </summary>
    public sealed class InputSerializer : Task
    {
        [Required] public string JsonFilePath { get; set; } = "";

        public string? ProjectPath { get; set; }
        public string? OutputPath { get; set; }
        public string Language { get; set; } = "C#";
        public string LanguageSourceExtension { get; set; } = ".cs";
        public string? RootNamespace { get; set; }
        public string? ProjectName { get; set; }
        public string? OutputType { get; set; }
        public string? PriIndexName { get; set; }
        public string? TargetPlatformMinVersion { get; set; }
        public string? WindowsSdkPath { get; set; }
        public string? PlatformXmlDir { get; set; }
        public string? VCInstallDir { get; set; }
        public string? SavedStateFile { get; set; }
        public string? CompileMode { get; set; }
        public string? CodeGenerationControlFlags { get; set; }
        public string? SuppressWarnings { get; set; }
        public bool IsPass1 { get; set; }
        public bool DisableXbfGeneration { get; set; }
        public bool DisableXbfLineInfo { get; set; }
        public bool EnableXBindDiagnostics { get; set; }
        public bool XAMLFingerprint { get; set; }
        public bool ForceSharedStateShutdown { get; set; }

        public ITaskItem[]? ReferenceAssemblies { get; set; }
        public ITaskItem[]? ReferenceAssemblyPaths { get; set; }
        public ITaskItem[]? XamlPages { get; set; }
        public ITaskItem[]? XamlApplications { get; set; }
        public ITaskItem[]? LocalAssembly { get; set; }
        public ITaskItem[]? ClIncludeFiles { get; set; }
        public ITaskItem[]? SdkXamlPages { get; set; }

        public override bool Execute()
        {
            try
            {
                var inputs = new CompilerInputs
                {
                    ProjectPath = ProjectPath,
                    OutputPath = OutputPath,
                    Language = Language,
                    LanguageSourceExtension = LanguageSourceExtension,
                    RootNamespace = RootNamespace,
                    ProjectName = ProjectName,
                    OutputType = OutputType,
                    PriIndexName = PriIndexName,
                    TargetPlatformMinVersion = TargetPlatformMinVersion,
                    WindowsSdkPath = WindowsSdkPath,
                    PlatformXmlDir = PlatformXmlDir,
                    VCInstallDir = VCInstallDir,
                    SavedStateFile = SavedStateFile,
                    CompileMode = CompileMode,
                    CodeGenerationControlFlags = CodeGenerationControlFlags,
                    SuppressWarnings = SuppressWarnings,
                    IsPass1 = IsPass1,
                    DisableXbfGeneration = DisableXbfGeneration,
                    DisableXbfLineInfo = DisableXbfLineInfo,
                    EnableXBindDiagnostics = EnableXBindDiagnostics,
                    XAMLFingerprint = XAMLFingerprint,
                    ForceSharedStateShutdown = ForceSharedStateShutdown,
                    XamlPages = Items(XamlPages),
                    XamlApplications = Items(XamlApplications),
                    LocalAssembly = Items(LocalAssembly),
                    ClIncludeFiles = Items(ClIncludeFiles),
                    SdkXamlPages = Items(SdkXamlPages),
                    ReferenceAssemblyPaths = Items(ReferenceAssemblyPaths),
                    ReferenceAssemblies = FilterReferences(ReferenceAssemblies)
                };

                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(JsonFilePath))!);
                File.WriteAllText(JsonFilePath, JsonSerializer.Serialize(inputs, XamlJsonContext.Default.CompilerInputs));
                return true;
            }
            catch (Exception ex)
            {
                Log.LogError("UWP XAML InputSerializer 失败: {0}", ex.Message);
                return false;
            }
        }

        private static List<MSBuildItem>? Items(ITaskItem[]? source)
        {
            if (source == null) return null;
            return source.Select(item => new MSBuildItem
            {
                ItemSpec = item.ItemSpec,
                FullPath = item.GetMetadata("FullPath"),
                DependentUpon = EmptyToNull(item.GetMetadata("DependentUpon")),
                IsSystemReference = EqTrue(item.GetMetadata("IsSystemReference")),
                IsNuGetReference = EqTrue(item.GetMetadata("IsNuGetReference")),
                IsStaticLibraryReference = EqTrue(item.GetMetadata("IsStaticLibraryReference")),
                MSBuild_Link = EmptyToNull(item.GetMetadata("MSBuild_Link")),
                MSBuild_TargetPath = EmptyToNull(item.GetMetadata("MSBuild_TargetPath")),
                MSBuild_XamlResourceMapName = EmptyToNull(item.GetMetadata("MSBuild_XamlResourceMapName")),
                MSBuild_XamlComponentResourceLocation = EmptyToNull(item.GetMetadata("MSBuild_XamlComponentResourceLocation")),
                ExcludedFromBuild = EmptyToNull(item.GetMetadata("ExcludedFromBuild"))
            }).ToList();
        }

        private static bool EqTrue(string? value) => string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
        private static string? EmptyToNull(string? value) => string.IsNullOrEmpty(value) ? null : value;

        private List<MSBuildItem> FilterReferences(ITaskItem[]? source)
        {
            var result = Items(source) ?? new List<MSBuildItem>();
            // UWP XAML 编译器只认 Windows.winmd 里的 Windows.UI.Xaml.*；
            // WinUI3/WinUI2 投影程序集定义了同名类型，会报 WMC0901 duplicate type。
            result = result.Where(item =>
            {
                string name = Path.GetFileName(item.ItemSpec ?? "");
                // WinUI3 投影与 Windows.winmd 同名类型；WinUI2 投影与本仓补的
                // Microsoft.UI.Xaml.winmd 同名类型。二者都排除，只留 winmd 给 UWP 编译器。
                return !name.Equals("Microsoft.Windows.UI.Xaml.dll", StringComparison.OrdinalIgnoreCase)
                    && !name.Equals("Microsoft.UI.Xaml.Projection.dll", StringComparison.OrdinalIgnoreCase);
            }).ToList();

            string sdk = WindowsSdkPath ?? "";
            string version = !string.IsNullOrEmpty(PlatformXmlDir)
                ? Path.GetFileName(PlatformXmlDir!.TrimEnd(Path.DirectorySeparatorChar))
                : TargetPlatformMinVersion ?? "";
            string winmd = Path.Combine(sdk, "UnionMetadata", version, "Windows.winmd");
            // WinUI2 的 Microsoft.UI.Xaml.winmd 自带同名 Windows.UI.Xaml.* 类型，
            // 与 Windows.winmd 同时存在会报 WMC0901 duplicate type。
            bool hasWinUi2Winmd = result.Any(i =>
                string.Equals(Path.GetFileName(i.ItemSpec ?? ""), "Microsoft.UI.Xaml.winmd", StringComparison.OrdinalIgnoreCase));
            if (hasWinUi2Winmd)
            {
                result = result.Where(i => !string.Equals(Path.GetFileName(i.ItemSpec ?? ""),
                    "Windows.winmd", StringComparison.OrdinalIgnoreCase)).ToList();
            }
            if (!hasWinUi2Winmd && File.Exists(winmd) && !result.Any(i => string.Equals(i.ItemSpec, winmd, StringComparison.OrdinalIgnoreCase)))
            {
                result.Insert(0, new MSBuildItem
                {
                    ItemSpec = winmd,
                    FullPath = winmd,
                    IsSystemReference = true
                });
            }
            return result;
        }
    }
}
