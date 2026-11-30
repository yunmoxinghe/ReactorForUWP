using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Microsoft.UI.Reactor.Xaml.Translator;

/// <summary>
/// Build-time scanner used by the Reactor.Xaml.Cli tool. Walks consumer .cs files
/// for methods annotated with [ReactorXaml] and emits one WinUI 2 .xaml Page file
/// per method (named &lt;ContainingType&gt;_&lt;Method&gt;.xaml) into the output
/// directory. Those .xaml files are &lt;Page&gt; items that the UWP XAML compiler
/// bakes into XBF; at runtime Reactor's generated Load_X() calls
/// Application.LoadComponent(uri) to materialize them — the same path the official
/// UWP template uses for its pages. Pure syntax only; resolves nothing via Roslyn
/// semantics, so it runs in a plain dotnet process (no WinRT registration).
/// </summary>
public static class ReactorXamlScanner
{
    /// <param name="wrapInPage">
    /// true 时把根控件包进 &lt;Page&gt;。XBF 臂必须这样：官方 InitializeComponent 就是
    /// <c>LoadComponent(this /* 一个 Page */, uri, Nested)</c>，运行时要求 XAML 根元素的类型
    /// 与传进去的 component 实例兼容。裸 Grid 根 + component=Page 会在 LoadComponent 里抛
    /// 异常（被 Load_X 的 catch 吞掉 → 永远回落 XamlReader）。文本回退臂不用包裹
    /// （XamlReader.Load 直接把根当控件返回，包一层 Page 反而多一层 ContentControl）。
    /// </param>
    /// <param name="pruneStale">
    /// true 时删掉输出目录里本次没有重新生成的 *.xaml。取代调用方（MSBuild 目标）原先的
    /// "先删空目录再导出"：删空重建会保证没有陈旧页，但也让每个文件的 mtime 每次构建都变，
    /// 下游的 XAML 编译与 PRI 增量判据全部失效。pruneStale 在导出之后按名册删，语义等价。
    /// </param>
    public static int ScanAndEmit(IEnumerable<string> sourceFiles, string outputDir, Action<string>? log = null, bool wrapInPage = false, bool pruneStale = false)
    {
        Directory.CreateDirectory(outputDir);
        int emitted = 0;
        int changed = 0;
        var produced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in sourceFiles)
        {
            if (!File.Exists(file)) continue;
            string text;
            try { text = File.ReadAllText(file); }
            catch (Exception ex) { log?.Invoke($"skip (read error) {file}: {ex.Message}"); continue; }

            SyntaxTree tree;
            try { tree = CSharpSyntaxTree.ParseText(text); }
            catch (Exception ex) { log?.Invoke($"skip (parse error) {file}: {ex.Message}"); continue; }

            foreach (var method in tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                if (!HasReactorXamlAttribute(method)) continue;

                string? xaml;
                try { xaml = XamlTranslator.TranslateMethod(method); }
                catch (Exception ex) { log?.Invoke($"skip (translate error) {method.Identifier.Text}: {ex.Message}"); continue; }
                if (xaml is null) continue;

                var typeName = ContainingTypeName(method) ?? "ReactorXaml";
                var fileName = Sanitize(typeName) + "_" + Sanitize(method.Identifier.Text) + ".xaml";
                var outPath = Path.Combine(outputDir, fileName);
                try
                {
                    var content = wrapInPage ? WrapInPage(xaml) : xaml;
                    emitted++;
                    produced.Add(fileName);

                    // 内容没变就不落盘 —— 与官方代码生成器的 WriteOnlyWhenDifferent 同口径。
                    // 每次无条件重写的代价不是写盘本身，而是 mtime：<Page> 一直"看起来变过"，
                    // XAML 编译与 PRI 增量判据就永远判脏（实测 dotnet build 无改动一次
                    // 仍要 62s，其中 56s 花在四趟 XAML 桥上）。
                    if (File.Exists(outPath) &&
                        string.Equals(File.ReadAllText(outPath), content, StringComparison.Ordinal))
                    {
                        log?.Invoke($"unchanged {fileName}");
                        continue;
                    }

                    File.WriteAllText(outPath, content, new System.Text.UTF8Encoding(false));
                    changed++;
                    log?.Invoke($"emit {fileName}");
                }
                catch (Exception ex) { log?.Invoke($"skip (write error) {fileName}: {ex.Message}"); }
            }
        }

        if (pruneStale)
        {
            foreach (var existing in Directory.GetFiles(outputDir, "*.xaml"))
            {
                var name = Path.GetFileName(existing);
                if (produced.Contains(name)) continue;
                try
                {
                    File.Delete(existing);
                    log?.Invoke($"remove {name}（本次未生成）");
                }
                catch (Exception ex) { log?.Invoke($"skip (delete error) {name}: {ex.Message}"); }
            }
        }

        log?.Invoke($"emitted {emitted} page(s), {changed} changed");
        return emitted;
    }

    /// <summary>
    /// 把裸控件树包成 &lt;Page&gt;。LoadComponent(component: Page, uri, Nested) 要求 XAML 根
    /// 与 component 兼容；裸 Grid 根会让这条原生路径直接抛异常。缩进两格只是为了人工
    /// 排查时好看，语义上无影响（子元素重复声明同前缀 xmlns 是合法的）。
    /// </summary>
    private static string WrapInPage(string xaml)
    {
        var sb = new System.Text.StringBuilder(xaml.Length + 512);
        sb.Append("<Page\n");
        sb.Append("    xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"\n");
        sb.Append("    xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"\n");
        sb.Append("    xmlns:controls=\"using:Microsoft.UI.Xaml.Controls\">\n");
        foreach (var line in xaml.Replace("\r\n", "\n").Split('\n'))
            sb.Append("  ").Append(line).Append('\n');
        sb.Append("</Page>\n");
        return sb.ToString();
    }

    private static bool HasReactorXamlAttribute(MethodDeclarationSyntax method)    {
        foreach (var list in method.AttributeLists)
        {
            foreach (var attr in list.Attributes)
            {
                var name = AttributeName(attr.Name);
                if (name == "ReactorXaml" || name == "ReactorXamlAttribute")
                    return true;
            }
        }
        return false;
    }

    private static string AttributeName(NameSyntax name)
    {
        return name switch
        {
            IdentifierNameSyntax id => id.Identifier.Text,
            QualifiedNameSyntax q => q.Right.Identifier.Text,
            _ => name.ToString()
        };
    }

    private static string? ContainingTypeName(MethodDeclarationSyntax method)
    {
        var type = method.Ancestors().OfType<TypeDeclarationSyntax>().LastOrDefault();
        return type?.Identifier.Text;
    }

    private static string Sanitize(string name)
    {
        var sb = new System.Text.StringBuilder(name.Length + 1);
        for (int i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (i == 0 && char.IsDigit(c)) sb.Append('_');
            sb.Append(char.IsLetterOrDigit(c) || c == '_' ? c : '_');
        }
        if (sb.Length == 0) sb.Append('_');
        return sb.ToString();
    }
}
