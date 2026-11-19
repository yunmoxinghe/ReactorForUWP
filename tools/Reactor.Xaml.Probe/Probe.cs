using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis;
using Microsoft.UI.Reactor.Xaml.Translator;

static class Probe
{
    static int Main(string[] args)
    {
        var file = args[0];
        var text = File.ReadAllText(file);
        var tree = CSharpSyntaxTree.ParseText(text);
        var root = tree.GetRoot();
        foreach (var m in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
        {
            var attrNames = string.Join(",", m.AttributeLists
                .SelectMany(l => l.Attributes)
                .Select(a => a.Name is IdentifierNameSyntax id ? id.Identifier.Text : a.Name.ToString()));
            Console.WriteLine($"[PROBE] method={m.Identifier.Text} attrs=[{attrNames}]");
            var xaml = XamlTranslator.TranslateMethod(m);
            Console.WriteLine($"[PROBE]   xaml={(xaml is null ? "<null>" : xaml.Replace("\n","\\n"))}");
        }
        return 0;
    }
}
