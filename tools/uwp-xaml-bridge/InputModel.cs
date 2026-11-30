using System.Collections.Generic;

namespace UwpXamlBridge
{
    // JSON 形状对齐官方 Microsoft.UI.Xaml.Markup.Compiler.MSBuildInterop.CompilerInputs：
    // Core 侧 InputSerializer 序列化，本 net472 跳板反序列化后喂 Kits UWP 编译器内核。
    public class CompilerInputs
    {
        public string ProjectPath { get; set; }
        public string Language { get; set; }
        public string LanguageSourceExtension { get; set; }
        public string OutputPath { get; set; }
        public List<MSBuildItem> ReferenceAssemblies { get; set; }
        public string TargetPlatformMinVersion { get; set; }
        public List<MSBuildItem> ReferenceAssemblyPaths { get; set; }
        public string BuildConfiguration { get; set; }
        public bool ForceSharedStateShutdown { get; set; }
        public bool DisableXbfGeneration { get; set; }
        public bool DisableXbfLineInfo { get; set; }
        public bool EnableXBindDiagnostics { get; set; }
        public List<MSBuildItem> ClIncludeFiles { get; set; }
        public string CIncludeDirectories { get; set; }
        public List<MSBuildItem> XamlApplications { get; set; }
        public List<MSBuildItem> XamlPages { get; set; }
        public List<MSBuildItem> LocalAssembly { get; set; }
        public List<MSBuildItem> SdkXamlPages { get; set; }
        public string ProjectName { get; set; }
        public bool IsPass1 { get; set; }
        public string RootNamespace { get; set; }
        public string OutputType { get; set; }
        public string PriIndexName { get; set; }
        public string CodeGenerationControlFlags { get; set; }
        public bool XAMLFingerprint { get; set; }
        public string[] FingerprintIgnorePaths { get; set; }
        public string VCInstallDir { get; set; }
        public string SavedStateFile { get; set; }
        public string RootsLog { get; set; }
        public string SuppressWarnings { get; set; }
        public string GenXbfPath { get; set; }
        public string XamlResourceMapName { get; set; }
        public string XamlComponentResourceLocation { get; set; }
        public string FeatureControlFlags { get; set; }
        public bool EnableTypeInfoReflection { get; set; }
        public bool EnableDefaultValidationContextGeneration { get; set; }
        public string CompileMode { get; set; }
        public string WindowsSdkPath { get; set; }
        public string PlatformXmlDir { get; set; }
        public string XamlPlatform { get; set; }
        public string TargetFileName { get; set; }
        public bool IgnoreSpecifiedTargetPlatformMinVersion { get; set; }
    }

    public class MSBuildItem
    {
        public string DependentUpon { get; set; }
        public string FullPath { get; set; }
        public string ItemSpec { get; set; }
        public bool IsSystemReference { get; set; }
        public bool IsNuGetReference { get; set; }
        public bool IsStaticLibraryReference { get; set; }
        public string MSBuild_Link { get; set; }
        public string MSBuild_TargetPath { get; set; }
        public string MSBuild_XamlResourceMapName { get; set; }
        public string MSBuild_XamlComponentResourceLocation { get; set; }
        public string ExcludedFromBuild { get; set; }
    }

    public class CompilerOutputs
    {
        public List<string> GeneratedCodeFiles { get; set; } = new List<string>();
        public List<string> GeneratedXamlFiles { get; set; } = new List<string>();
        public List<string> GeneratedXbfFiles { get; set; } = new List<string>();
        public List<string> GeneratedXamlPagesFiles { get; set; } = new List<string>();
        public List<LogEntry> MSBuildLogEntries { get; set; } = new List<LogEntry>();
    }

    public class LogEntry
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
}
