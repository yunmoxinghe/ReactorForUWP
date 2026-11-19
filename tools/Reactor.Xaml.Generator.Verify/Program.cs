using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

// Dev harness: runs Reactor.Xaml.Generator against Sample.cs and prints the generated
// XAML so we can eyeball parity with tools/reactor-xaml-emitter/MainPageShell.xaml.
class Program
{
    static int Main()
    {
        var samplePath = Path.Combine(AppContext.BaseDirectory, "Sample.cs");
        if (!File.Exists(samplePath))
        {
            Console.Error.WriteLine("Sample.cs not found next to the assembly.");
            return 1;
        }
        var sample = File.ReadAllText(samplePath);

        var tree = CSharpSyntaxTree.ParseText(sample);

        var tpa = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator);
        var wanted = new[]
        {
            "System.Runtime", "System.Private.CoreLib", "netstandard",
            "System.Collections", "System.Linq",
            "Microsoft.CodeAnalysis", "Microsoft.CodeAnalysis.CSharp",
        };
        var refs = tpa
            .Where(p => wanted.Any(w => string.Equals(Path.GetFileNameWithoutExtension(p), w, StringComparison.OrdinalIgnoreCase)))
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToArray();

        var compilation = CSharpCompilation.Create(
            "ReactorXamlVerify",
            new[] { tree },
            refs,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var generator = new Microsoft.UI.Reactor.Xaml.Generator.ReactorXamlGenerator();
        var driver = CSharpGeneratorDriver.Create(generator);
        driver = (CSharpGeneratorDriver)driver.RunGenerators(compilation);

        var runResult = driver.GetRunResult();
        foreach (var gen in runResult.Results)
        {
            Console.WriteLine("=== generator: " + gen.Generator.GetType().Name + " ===");
            foreach (var src in gen.GeneratedSources)
            {
                Console.WriteLine("--- hint: " + src.HintName + " ---");
                Console.WriteLine(src.SourceText.ToString());
                Console.WriteLine();
            }
        }

        return 0;
    }
}
