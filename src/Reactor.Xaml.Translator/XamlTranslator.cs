using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Microsoft.UI.Reactor.Xaml.Translator;

/// <summary>
/// Pure-syntax translator: Reactor fluent DSL element tree -> WinUI 2 XAML text.
/// Never resolves symbols or constructs WinUI/Reactor types, so it runs in any
/// plain Roslyn host (csc / dotnet) and in the VS Framework MSBuild subprocess
/// used to bake XBF. Shared by the Roslyn source generator (emits a const string
/// + XamlReader fallback) and the build-time CLI (emits real .xaml Page files
/// that the UWP XAML compiler turns into XBF, loaded via Application.LoadComponent
/// — the same path the official UWP template uses for its pages).
/// </summary>
public static class XamlTranslator
{
    // Reactor factory name -> (XAML tag, skip?). "controls:" prefix => using:Microsoft.UI.Xaml.Controls.
    // IMPORTANT: only types that actually live in the WinUI 2 assembly (Microsoft.UI.Xaml.Controls)
    // get the "controls:" prefix. Layout primitives (Grid / StackPanel / TextBlock / Button / …)
    // are platform types in Windows.UI.Xaml.Controls — prefixing them makes the XAML compiler and
    // the runtime XamlReader look for Microsoft.UI.Xaml.Controls.Grid, which does not exist.
    private static readonly Dictionary<string, (string Tag, bool Skip)> FactoryMap = new()
    {
        ["Border"] = ("Border", false),
        ["Grid"] = ("Grid", false),
        ["Stack"] = ("StackPanel", false),
        ["VStack"] = ("StackPanel", false),
        ["HStack"] = ("StackPanel", false),
        ["TextBlock"] = ("TextBlock", false),
        ["Button"] = ("Button", false),
        ["NavigationView"] = ("controls:NavigationView", false),
        ["NavItem"] = ("controls:NavigationViewItem", false),
        // FontIcon is a PLATFORM type (Windows.UI.Xaml.Controls), not a WinUI 2 type: prefixing it
        // makes XamlReader fail at runtime with "The type 'FontIcon' was not found".
        ["FontIcon"] = ("FontIcon", false),
        ["BreadcrumbBar"] = ("controls:BreadcrumbBar", false),
        ["Breadcrumb"] = ("controls:Breadcrumb", false),
        // Custom Reactor elements / dynamic nodes: emit nothing (runtime fills them).
        ["TitleBar"] = ("", true),
        ["ContentDialog"] = ("", true),
    };

    // with { X = y } properties that are NOT safe as XAML attributes (object-typed).
    private static readonly HashSet<string> WithDeny = new() { "Header" };

    public static string? TranslateMethod(MethodDeclarationSyntax method)
    {
        var locals = new Dictionary<string, ExpressionSyntax>(StringComparer.Ordinal);

        if (method.Body is not null)
        {
            foreach (var stmt in method.Body.Statements)
            {
                if (stmt is LocalDeclarationStatementSyntax ld)
                    CollectLocals(ld, locals);
            }
            var ret = method.Body.Statements.OfType<ReturnStatementSyntax>().LastOrDefault();
            if (ret?.Expression is null) return null;
            var node = Translate(ret.Expression, locals);
            return node is null || node.Skip ? null : Emit(node, 0, isRoot: true);
        }

        if (method.ExpressionBody is not null)
        {
            var node = Translate(method.ExpressionBody.Expression, locals);
            return node is null || node.Skip ? null : Emit(node, 0, isRoot: true);
        }

        return null;
    }

    private static void CollectLocals(LocalDeclarationStatementSyntax ld, Dictionary<string, ExpressionSyntax> locals)
    {
        foreach (var v in ld.Declaration.Variables)
        {
            if (v.Initializer is not null)
                locals[v.Identifier.Text] = v.Initializer.Value;
        }
    }

    private sealed class XNode
    {
        public string Tag = "";
        public bool Skip;
        public readonly Dictionary<string, string> Attrs = new();
        public readonly List<XNode> Children = new();
        public readonly List<XNode> MenuItems = new();
        public string? IconGlyph;
        public List<string> RowDefs = new();
        public List<string> ColDefs = new();
    }

    private static ExpressionSyntax? ArgExpr(ArgumentSyntax a) => a.Expression;

    private static XNode? Translate(ExpressionSyntax? expr, Dictionary<string, ExpressionSyntax> locals)
    {
        if (expr is null) return null;
        if (expr is ParenthesizedExpressionSyntax p) expr = p.Expression;

        try
        {
            switch (expr)
            {
                case WithExpressionSyntax w:
                {
                    var baseNode = Translate(w.Expression, locals);
                    if (baseNode is null) return null;
                    if (w.Initializer is not null)
                    {
                        foreach (var ie in w.Initializer.Expressions)
                        {
                            // with { Name = value } is a NamedFieldExpressionSyntax; avoid a hard
                            // type reference (name varies across Roslyn builds) and read it structurally.
                            var kids = ie.ChildNodes().ToArray();
                            if (kids.Length < 2) continue;
                            if (kids[0] is not IdentifierNameSyntax idName) continue;
                            var fieldName = idName.Identifier.Text;
                            if (WithDeny.Contains(fieldName)) continue;
                            var v = Lit(kids[1] as ExpressionSyntax);
                            if (v is not null) baseNode.Attrs[fieldName] = v;
                        }
                    }
                    return baseNode;
                }

                case InvocationExpressionSyntax inv:
                {
                    var name = MethodName(inv);
                    if (name is null) return null;
                    // Method call on a receiver (extension/modifier) -> decorate the receiver.
                    if (inv.Expression is MemberAccessExpressionSyntax ma)
                    {
                        var recv = Translate(ma.Expression, locals);
                        if (recv is null) return null;
                        ApplyExtension(recv, name, inv.ArgumentList, locals);
                        return recv;
                    }
                    // Generic invocation (Component<...>, etc.) -> dynamic, skip.
                    if (inv.Expression is GenericNameSyntax) return null;
                    return TranslateFactory(name, inv, locals);
                }

                case IdentifierNameSyntax id:
                    return locals.TryGetValue(id.Identifier.Text, out var init)
                        ? Translate(init, locals)
                        : null;

                default:
                    return null;
            }
        }
        catch
        {
            return null;
        }
    }

    private static string? MethodName(InvocationExpressionSyntax inv)
    {
        var e = inv.Expression;
        if (e is IdentifierNameSyntax id) return id.Identifier.Text;
        if (e is MemberAccessExpressionSyntax ma) return ma.Name.Identifier.Text;
        if (e is GenericNameSyntax g) return g.Identifier.Text;
        return null;
    }

    private static XNode? TranslateFactory(string name, InvocationExpressionSyntax inv, Dictionary<string, ExpressionSyntax> locals)
    {
        if (!FactoryMap.TryGetValue(name, out var spec)) return null;
        if (spec.Skip) return new XNode { Skip = true };

        var node = new XNode { Tag = spec.Tag };
        var args = inv.ArgumentList.Arguments;

        switch (name)
        {
            case "Border":
                if (args.Count >= 1)
                {
                    var c = Translate(ArgExpr(args[0]), locals);
                    if (c is not null) node.Children.Add(c);
                }
                break;

            case "Grid":
                if (args.Count >= 1) node.RowDefs = GridSizes(ArgExpr(args[0]), locals);
                if (args.Count >= 2) node.ColDefs = GridSizes(ArgExpr(args[1]), locals);
                for (int i = 2; i < args.Count; i++)
                {
                    var c = Translate(ArgExpr(args[i]), locals);
                    if (c is not null) node.Children.Add(c);
                }
                break;

            case "VStack":
            case "HStack":
            case "Stack":
            {
                string orient = name == "HStack" ? "Horizontal" : "Vertical";
                int idx = 0;
                if (name == "Stack" && args.Count > 0)
                {
                    var firstLit = Lit(ArgExpr(args[0]));
                    if (firstLit is "Vertical" or "Horizontal") { orient = firstLit; idx = 1; }
                }
                if (args.Count > idx)
                {
                    var sp = Lit(ArgExpr(args[idx]));
                    if (sp is not null && IsNumber(sp)) { node.Attrs["Spacing"] = sp; idx++; }
                }
                for (; idx < args.Count; idx++)
                {
                    var c = Translate(ArgExpr(args[idx]), locals);
                    if (c is not null) node.Children.Add(c);
                }
                node.Attrs["Orientation"] = orient;
                break;
            }

            case "TextBlock":
                if (args.Count >= 1) { var t = LitString(ArgExpr(args[0])); if (t is not null) node.Attrs["Text"] = t; }
                break;

            case "Button":
                if (args.Count >= 1) { var c = LitString(ArgExpr(args[0])); if (c is not null) node.Attrs["Content"] = c; }
                // args[1] is the onClick Action -> dynamic, skipped.
                break;

            case "NavigationView":
                foreach (var a in args)
                {
                    if (a.NameColon is not null) continue; // content: / other named -> dynamic, skip
                    var items = ArrayElements(ArgExpr(a), locals);
                    if (items is null) continue;
                    foreach (var it in items)
                    {
                        var n = Translate(it, locals);
                        if (n is not null && !n.Skip) node.MenuItems.Add(n);
                    }
                }
                break;

            case "NavItem":
                foreach (var a in args)
                {
                    if (a.NameColon is not null)
                    {
                        var nm = a.NameColon.Name.Identifier.Text;
                        var lit = Lit(ArgExpr(a));
                        if (nm == "icon" && lit is not null) node.IconGlyph = lit;
                        else if (nm == "tag" && lit is not null) node.Attrs["Tag"] = lit;
                    }
                    else if (!node.Attrs.ContainsKey("Content"))
                    {
                        // Content is a display string: only a literal can be baked. A member
                        // access like Strings.HomeItem is a runtime (localized) value -> leave
                        // it for the reconciler instead of baking the property NAME as text.
                        var s = LitString(ArgExpr(a));
                        if (s is not null) node.Attrs["Content"] = s;
                    }
                }
                break;

            case "FontIcon":
                if (args.Count >= 1) { var g = Lit(ArgExpr(args[0])); if (g is not null) node.Attrs["Glyph"] = g; }
                foreach (var a in args)
                    if (a.NameColon is not null && a.NameColon.Name.Identifier.Text == "glyph")
                    { var g = Lit(ArgExpr(a)); if (g is not null) node.Attrs["Glyph"] = g; }
                break;

            case "BreadcrumbBar":
                foreach (var a in args)
                {
                    var items = ArrayElements(ArgExpr(a), locals);
                    if (items is null) continue;
                    foreach (var it in items)
                    {
                        var n = Translate(it, locals);
                        if (n is not null && !n.Skip) node.Children.Add(n);
                    }
                }
                break;

            case "Breadcrumb":
                if (args.Count >= 1) { var t = LitString(ArgExpr(args[0])); if (t is not null) node.Attrs["Text"] = t; }
                break;
        }

        return node;
    }

    private static void ApplyExtension(XNode node, string name, ArgumentListSyntax args, Dictionary<string, ExpressionSyntax> locals)
    {
        switch (name)
        {
            case "Grid": // attached placement: named row/col/rowspan/colspan or positional
            {
                int idx = 0;
                foreach (var a in args.Arguments)
                {
                    string key = a.NameColon is not null
                        ? a.NameColon.Name.Identifier.Text
                        : idx switch { 0 => "row", 1 => "col", 2 => "rowspan", 3 => "colspan", _ => "" };
                    idx++;
                    if (key is "") continue;
                    var v = Lit(ArgExpr(a));
                    if (v is null) continue;
                    if (key == "row") node.Attrs["Grid.Row"] = v;
                    else if (key is "col" or "column") node.Attrs["Grid.Column"] = v;
                    else if (key is "rowspan" or "rowSpan") node.Attrs["Grid.RowSpan"] = v;
                    else if (key is "colspan" or "colSpan" or "columnSpan") node.Attrs["Grid.ColumnSpan"] = v;
                }
                break;
            }
            case "Margin":
            case "Padding":
            {
                var t = Thickness(args.Arguments);
                if (t is not null) node.Attrs[name] = t;
                break;
            }
            case "Width":
            case "Height":
            case "FontSize":
            case "HorizontalAlignment":
            case "VerticalAlignment":
            case "TextWrapping":
            case "RequestedTheme":
            {
                var v = args.Arguments.Count > 0 ? Lit(ArgExpr(args.Arguments[0])) : null;
                if (v is not null) node.Attrs[name] = v;
                break;
            }
            case "ApplyStyle":
            {
                var v = args.Arguments.Count > 0 ? Lit(ArgExpr(args.Arguments[0])) : null;
                if (v is not null) node.Attrs["Style"] = "{StaticResource " + v + "}";
                break;
            }
            // Backdrop / HeightOption / any other modifier: dynamic or framework-specific -> skip.
            default:
                break;
        }
    }

    // ── literal / value helpers ──

    private static string? Lit(ExpressionSyntax? e)
    {
        if (e is null) return null;
        if (e is ParenthesizedExpressionSyntax p) e = p.Expression;
        switch (e)
        {
            case LiteralExpressionSyntax l:
                if (l.Kind() == SyntaxKind.StringLiteralExpression)
                    return l.Token.Value is string s ? s : null;
                if (l.Kind() == SyntaxKind.NumericLiteralExpression)
                {
                    var v = l.Token.Value;
                    return v switch
                    {
                        double d => d.ToString(CultureInfo.InvariantCulture),
                        float f => f.ToString(CultureInfo.InvariantCulture),
                        int i => i.ToString(CultureInfo.InvariantCulture),
                        uint u => u.ToString(CultureInfo.InvariantCulture),
                        _ => l.Token.Text
                    };
                }
                if (l.Kind() == SyntaxKind.TrueLiteralExpression) return "True";
                if (l.Kind() == SyntaxKind.FalseLiteralExpression) return "False";
                return null; // NullLiteral -> signal skip
            case MemberAccessExpressionSyntax ma:
                // enum member, e.g. NavigationViewPaneDisplayMode.Left -> "Left"
                return ma.Name.Identifier.Text;
            default:
                return null; // identifier / invocation / conditional -> dynamic -> skip
        }
    }

    /// <summary>
    /// String-literal-only literal: used for display text (TextBlock.Text, Button/NavItem
    /// Content, Breadcrumb.Text). Unlike <see cref="Lit"/> it does NOT turn a member access
    /// (Strings.HomeItem) into its member name — such values are runtime/localized and must
    /// be left for the reconciler, not baked into the static skeleton.
    /// </summary>
    private static string? LitString(ExpressionSyntax? e)
    {
        if (e is null) return null;
        if (e is ParenthesizedExpressionSyntax p) e = p.Expression;
        if (e is LiteralExpressionSyntax l && l.Kind() == SyntaxKind.StringLiteralExpression)
            return l.Token.Value is string s ? s : null;
        return null;
    }

    private static bool IsNumber(string s)
        => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out _);

    private static string? Thickness(IReadOnlyList<ArgumentSyntax> args)
    {
        if (args.Count == 1)
        {
            var t = ArgExpr(args[0]);
            if (t is ObjectCreationExpressionSyntax { ArgumentList: { } al })
            {
                var vals = al.Arguments
                    .Select(a => Lit(ArgExpr(a)))
                    .Where(v => v is not null && IsNumber(v)).ToArray();
                if (vals.Length == 1) return vals[0];
                if (vals.Length == 4) return string.Join(",", vals);
                return null;
            }
        }
        var nums = args.Select(a => Lit(ArgExpr(a)))
            .Where(v => v is not null && IsNumber(v)).ToArray();
        if (nums.Length == 1) return nums[0];
        if (nums.Length == 4) return string.Join(",", nums);
        return null;
    }

    private static List<string> GridSizes(ExpressionSyntax? e, Dictionary<string, ExpressionSyntax> locals)
    {
        var list = new List<string>();
        var arr = ArrayElements(e, locals);
        if (arr is null) return list;
        foreach (var el in arr)
        {
            var ge = el is ParenthesizedExpressionSyntax p ? p.Expression : el;
            if (ge is InvocationExpressionSyntax inv)
            {
                var nm = MethodName(inv);
                if (nm == "Star")
                {
                    var a0 = inv.ArgumentList.Arguments.Count > 0 ? Lit(ArgExpr(inv.ArgumentList.Arguments[0])) : null;
                    list.Add(a0 is null ? "*" : a0 + "*");
                }
                else if (nm == "Px")
                {
                    var a0 = inv.ArgumentList.Arguments.Count > 0 ? Lit(ArgExpr(inv.ArgumentList.Arguments[0])) : null;
                    list.Add(a0 ?? "Auto");
                }
                else list.Add("Auto");
            }
            else if (ge is MemberAccessExpressionSyntax ma && ma.Name.Identifier.Text == "Auto")
            {
                list.Add("Auto");
            }
            else
            {
                var lit = Lit(ge);
                list.Add(lit ?? "Auto");
            }
        }
        return list;
    }

    private static IEnumerable<ExpressionSyntax>? ArrayElements(ExpressionSyntax? e, Dictionary<string, ExpressionSyntax> locals)
    {
        if (e is null) return null;
        if (e is ParenthesizedExpressionSyntax p) e = p.Expression;
        if (e is IdentifierNameSyntax id && locals.TryGetValue(id.Identifier.Text, out var init))
            return ArrayElements(init, locals);
        if (e is ArrayCreationExpressionSyntax ac) return ac.Initializer?.Expressions;
        if (e is ImplicitArrayCreationExpressionSyntax ia) return ia.Initializer?.Expressions;
        // C# 12 collection expression: Grid([...], [...], ...) — the form real Reactor
        // DSL code uses everywhere. Without this, row/column defs and NavItem children
        // silently vanish (only new[] {...} was handled before).
        if (e is CollectionExpressionSyntax ce)
        {
            var list = new List<ExpressionSyntax>(ce.Elements.Count);
            foreach (var el in ce.Elements)
                if (el is ExpressionElementSyntax ee) list.Add(ee.Expression);
            return list;
        }
        return null;
    }

    // ── XAML emission ──

    private static string Emit(XNode node, int depth, bool isRoot)
    {
        if (node.Skip) return "";
        var indent = new string(' ', depth * 2);
        var sb = new StringBuilder();
        sb.Append(indent).Append('<').Append(node.Tag);

        if (isRoot)
        {
            sb.Append(" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"");
            sb.Append(" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"");
            sb.Append(" xmlns:controls=\"using:Microsoft.UI.Xaml.Controls\"");
        }

        foreach (var kv in node.Attrs)
            sb.Append(' ').Append(kv.Key).Append("=\"").Append(EscapeAttr(kv.Value)).Append('\"');

        bool hasContent = node.RowDefs.Count > 0 || node.ColDefs.Count > 0
            || node.MenuItems.Count > 0 || node.Children.Count > 0 || node.IconGlyph is not null;

        if (!hasContent) { sb.Append(" />"); return sb.ToString(); }

        sb.Append('>');

        if (node.RowDefs.Count > 0)
        {
            sb.Append('\n').Append(indent).Append("  <Grid.RowDefinitions>\n");
            foreach (var r in node.RowDefs)
                sb.Append(indent).Append("    <RowDefinition Height=\"").Append(r).Append("\" />\n");
            sb.Append(indent).Append("  </Grid.RowDefinitions>");
        }
        if (node.ColDefs.Count > 0)
        {
            sb.Append('\n').Append(indent).Append("  <Grid.ColumnDefinitions>\n");
            foreach (var c in node.ColDefs)
                sb.Append(indent).Append("    <ColumnDefinition Width=\"").Append(c).Append("\" />\n");
            sb.Append(indent).Append("  </Grid.ColumnDefinitions>");
        }
        if (node.MenuItems.Count > 0)
        {
            sb.Append('\n').Append(indent).Append("  <controls:NavigationView.MenuItems>\n");
            foreach (var mi in node.MenuItems)
            {
                sb.Append(indent).Append("    <controls:NavigationViewItem");
                if (mi.Attrs.TryGetValue("Content", out var c)) sb.Append(" Content=\"").Append(EscapeAttr(c)).Append('\"');
                if (mi.Attrs.TryGetValue("Tag", out var t)) sb.Append(" Tag=\"").Append(EscapeAttr(t)).Append('\"');
                if (mi.IconGlyph is not null)
                {
                    sb.Append(">\n").Append(indent).Append("      <controls:NavigationViewItem.Icon>\n")
                      .Append(indent).Append("        <FontIcon Glyph=\"").Append(EscapeAttr(mi.IconGlyph)).Append("\" />\n")
                      .Append(indent).Append("      </controls:NavigationViewItem.Icon>\n")
                      .Append(indent).Append("    </controls:NavigationViewItem>\n");
                }
                else
                {
                    sb.Append(" />\n");
                }
            }
            sb.Append(indent).Append("  </controls:NavigationView.MenuItems>");
        }
        foreach (var ch in node.Children)
        {
            var s = Emit(ch, depth + 1, false);
            if (s.Length > 0) sb.Append('\n').Append(s);
        }
        sb.Append('\n').Append(indent).Append("</").Append(node.Tag).Append('>');
        return sb.ToString();
    }

    internal static string EscapeAttr(string s)
    {
        var sb = new StringBuilder(s.Length + 8);
        foreach (var ch in s)
        {
            switch (ch)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '"': sb.Append("&quot;"); break;
                default:
                    if (ch > 127) sb.Append("&#x").Append(((int)ch).ToString("X4")).Append(';');
                    else sb.Append(ch);
                    break;
            }
        }
        return sb.ToString();
    }
}
