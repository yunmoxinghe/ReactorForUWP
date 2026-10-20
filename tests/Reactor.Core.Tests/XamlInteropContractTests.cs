using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Reactor.Core.Tests;

/// <summary>
/// 反向嵌入那一族（<c>XamlPageElement</c> / <c>XamlHostElement</c>）的契约哨兵。
/// </summary>
/// <remarks>
/// <para>
/// 钉四件事，每件都对应一种"静默失真"的形状：
/// <list type="number">
/// <item><description><b>声明面与官方逐字</b>：记录的位置参数与命名空间。
/// 参数名/顺序/可选性一歪，官方调用点就落到另一个重载上（不是编译错，是走错分支）。</description></item>
/// <item><description><b>导航必须过闸门</b>：这个元素的存在目的就是宿主"应用自己声明的页面"，
/// 而那正是解析不了的那一类。绕过闸门＝把用户递给一记 <c>0xc0000005</c>（实测 F1）。</description></item>
/// <item><description><b><c>TypeKey</c> 的判据必须在 patch 之前</b>：两只宿主记录类型相同、
/// 控件却可能完全不同，原地调 Updater 等于"把新数据打进旧控件"，
/// 表现是"界面没换"。官方把这条写在 <c>CanUpdate</c>（<c>Core/Reconciler.cs:2923</c>），
/// 我们的对应口子是 handler 的 <c>CanReuse</c>。</description></item>
/// <item><description><b>不许声明一个空转的注册入口</b>：官方的
/// <c>XamlInterop.Register(Reconciler)</c> 我们接不了（<c>Reconciler</c> 是 internal），
/// 按口径就该让那个调用点在编译期挂，而不是声明出来吞掉参数把调用点顶绿。
/// 这条钉的是"没接的东西不许存在"，与 <c>SetContractTests</c>、<c>TitleBarFamilyTests</c> 同一族。</description></item>
/// </list>
/// </para>
/// <para>
/// 同样是<b>文本钉</b>：这一族要 <c>Windows.UI.Xaml</c>，无头工程链不进（CS0234，
/// 见 <c>FrameNavigationGuardTests</c> 文件头那条实测）。运行期证据由真机面出，
/// 这里不冒充。
/// </para>
/// </remarks>
internal static class XamlInteropContractTests
{
    public static void Run()
    {
        Program.Section("反向嵌入族 W3.3 / XamlPage + XamlHost：闸门、TypeKey、注册入口的【不出】");

        var root = RepoRoot();
        if (root is null)
        {
            Program.Check("仓库根在位", false);
            return;
        }

        var ourTypes = Path.Combine(root, "Reactor.uwp", "Hosting", "XamlInterop.cs");
        var ourHandlers = Path.Combine(root, "Reactor.uwp", "Internal", "Handlers.XamlInterop.cs");
        var registry = Path.Combine(root, "Reactor.uwp", "Internal", "ElementHandler.cs");
        foreach (var p in new[] { ourTypes, ourHandlers, registry })
        {
            if (!File.Exists(p))
            {
                Program.Check($"源文件在位（缺 {Path.GetFileName(p)}）", false);
                return;
            }
        }

        var types = Code(ourTypes);
        var handlers = Code(ourHandlers);
        var registryCode = Code(registry);

        // ── ① 声明面：位置参数与命名空间逐字对齐官方 ────────────────
        Program.Check(
            "两个元素都声明在 Microsoft.UI.Reactor.Hosting（官方命名空间，迁移面的一部分）",
            types.Contains("namespace Microsoft.UI.Reactor.Hosting;"));

        Program.Check(
            "XamlPageElement 的位置参数与官方同形（Type PageType, object? Parameter = null）",
            types.Contains(
                "public sealed record XamlPageElement(Type PageType, object? Parameter = null) : Element"));
        Program.Check(
            "XamlHostElement 的位置参数与官方同形（Factory + 可选 Updater）",
            types.Contains("public sealed record XamlHostElement(")
            && types.Contains("Func<FrameworkElement> Factory,")
            && types.Contains("Action<FrameworkElement>? Updater = null) : Element"));
        Program.Check(
            "TypeKey 是 init 属性而不是位置参数（官方 :86 就是属性，写成参数会改变调用点形状）",
            types.Contains("public string? TypeKey { get; init; }"));

        // ── ② 注册：BuiltIns 里两条都在（官方那边由生成的 cctor 自注册）──
        Program.Check(
            "XamlPageElement 已注册进 BuiltIns",
            registryCode.Contains(
                "Register<Microsoft.UI.Reactor.Hosting.XamlPageElement, XamlPageHandler>();"));
        Program.Check(
            "XamlHostElement 已注册进 BuiltIns",
            registryCode.Contains(
                "Register<Microsoft.UI.Reactor.Hosting.XamlHostElement, XamlHostHandler>();"));

        // ── ③ 页面宿主：过闸门、失败抛、卸载克制、更新按属性变化 ────
        var page = Balance(handlers, "internal sealed class XamlPageHandler");
        Program.Check("XamlPageHandler 切得出来", page.Length > 400, $"长度 {page.Length}");
        Program.Check(
            "导航走 FrameNavigation.TryNavigate（不是裸调 frame.Navigate——绕闸门就是那记访问违例）",
            page.Contains("FrameNavigation.TryNavigate(frame, element.PageType, element.Parameter)")
            && !page.Contains("frame.Navigate("));
        Program.Check(
            "拒绝抛出去（这个元素没有失败回调可报，官方 :52-57 同一选择；静默吞就等于白屏）",
            page.Contains("if (failure is not null)") && page.Contains("throw failure;"));
        Program.Check(
            "换页判据是 PageType 或 Parameter 变了才导航（官方 :43-45；无条件导航会白压回退栈）",
            page.Contains("oldElement.PageType != newElement.PageType")
            && page.Contains("!Equals(oldElement.Parameter, newElement.Parameter)"));
        Program.Check(
            "卸载只在内容确实是 Page 时清 Content（触发 OnNavigatedFrom；官方 :141-144 的克制）",
            page.Contains("if (control.Content is Page)") && page.Contains("control.Content = null;"));

        // ── ④ 控件宿主：Updater 两条路都跑、TypeKey 抢在 patch 之前 ──
        var host = Balance(handlers, "internal sealed class XamlHostHandler");
        Program.Check("XamlHostHandler 切得出来", host.Length > 400, $"长度 {host.Length}");

        var mountBody = Balance(host, "protected override FrameworkElement Mount(");
        var updateBody = Balance(host, "protected override void Update(");
        Program.Check(
            "Mount 里 Updater 也跑一次（官方 :89-92；不跑就是首帧一个没填数据的控件）",
            mountBody.Contains("element.Factory()") && mountBody.Contains("element.Updater?.Invoke(control)"));
        Program.Check(
            "Update 每轮调新元素的 Updater（官方 :96-97；这里加值相等抑制会把『每帧推数据』整体废掉）",
            updateBody.Contains("newElement.Updater?.Invoke(control);")
            && !updateBody.Contains("oldElement.Updater"));

        Program.Check(
            "CanReuse 比 TypeKey（官方那条 CanUpdate:2923 的同判据，落在我们这张口子上）",
            host.Contains("protected override bool CanReuse(XamlHostElement oldElement, XamlHostElement newElement) =>")
            && host.Contains("oldElement.TypeKey == newElement.TypeKey"));

        // 不递归子树：官方靠注释约束自己，我们靠结构——这三个入口一个都不 override。
        // 这条是被结构保住的，所以钉住：将来谁加了子槽，这里要红。
        Program.Check(
            "两个宿主都【不报子槽】（ChildrenOf / SingleChildOf / ExtraSlotsOf 一个都不 override ⇒ 协调器递归不进那棵外部树）",
            !host.Contains("ChildrenOf") && !host.Contains("SingleChildOf") && !host.Contains("ExtraSlotsOf")
            && !page.Contains("ChildrenOf") && !page.Contains("SingleChildOf") && !page.Contains("ExtraSlotsOf"));
        Program.Check(
            "宿主不套壳：XamlHostHandler 的 TControl 就是 FrameworkElement 本身（与 NativeHandler 套 Border 那条相对）",
            host.Contains("internal sealed class XamlHostHandler : ElementHandler<XamlHostElement, FrameworkElement>"));

        // ── ⑤ 反向判据：官方的注册入口这里【不许存在】 ──────────────
        //
        // 我们的 Reconciler 是 internal，public 方法收它是 CS0059；把它开放出去是另一个量级的决定。
        // 按口径就该让官方那三处 `configure: host => XamlInterop.Register(host.Reconciler)`
        // 在编译期挂，而不是声明一个空转的 Register 把调用点顶绿。
        Program.Check(
            "反向：没有 XamlInterop 这个静态注册类（空转入口不算接）",
            !types.Contains("class XamlInterop"));
        Program.Check(
            "反向：没有 Register(Reconciler) 那条签名（我们只有类型级 BuiltIns 注册）",
            !Regex.IsMatch(types, @"public static void Register\(")
            && !Regex.IsMatch(types, @"internal static void Register\("));

        // ── ⑥ 与官方对照：外部预言 ──────────────────────────────────
        var official = OfficialRoot();
        if (official is null)
        {
            Program.Check("官方克隆在位（这一族每一条都引官方行号，没外部预言不给绿）", false);
            return;
        }

        var officialTypesPath = Path.Combine(official, "src", "Reactor", "Hosting", "XamlInterop.cs");
        var officialReconcilerPath = Path.Combine(official, "src", "Reactor", "Core", "Reconciler.cs");
        if (!File.Exists(officialTypesPath) || !File.Exists(officialReconcilerPath))
        {
            Program.Check("官方 XamlInterop.cs / Core/Reconciler.cs 读得到", false);
            return;
        }

        var officialTypes = Code(officialTypesPath);
        Program.Check(
            "官方那两个元素也住在 Hosting 命名空间（我们跟着它）",
            officialTypes.Contains("namespace Microsoft.UI.Reactor.Hosting;"));
        Program.Check(
            "官方 XamlPageElement 的位置参数形状与我们一致（现读比对，不是抄我们的记忆）",
            officialTypes.Contains("XamlPageElement(\n    Type PageType,\n    object? Parameter = null)".Replace("\n", Environment.NewLine))
            || Regex.IsMatch(officialTypes, @"XamlPageElement\(\s*Type PageType,\s*object\? Parameter = null\)\s*:\s*Element"));
        Program.Check(
            "官方 XamlHostElement 的位置参数形状与我们一致",
            Regex.IsMatch(officialTypes,
                @"XamlHostElement\(\s*Func<FrameworkElement> Factory,\s*Action<FrameworkElement>\? Updater = null\s*\)\s*:\s*Element"));
        Program.Check(
            "官方 TypeKey 同样是 init 属性（不是位置参数）",
            Regex.IsMatch(officialTypes, @"public string\? TypeKey \{ get; init; \}"));

        // 官方那条 TypeKey 判据必须在 CanUpdate 里现读得到——它是我们 CanReuse 那条的依据。
        var officialReconciler = Code(officialReconcilerPath);
        Program.Check(
            "官方 CanUpdate 里确有 XamlHostElement.TypeKey 那条判据（依据现读，不是推断）",
            officialReconciler.Contains("oldHost.TypeKey == newHost.TypeKey")
            && officialReconciler.Contains("XamlHostElement oldHost && newEl is XamlHostElement newHost"));

        Program.Check(
            "官方确有 XamlInterop.Register(Reconciler)（⇒ 我们不出它就是【偏离】，得记账）",
            Regex.IsMatch(officialTypes, @"public static void Register\(Reconciler reconciler\)"));
    }

    // ── 小工具（与本族另两个哨兵文件同一写法，各自带一份）──────────

    private static string Balance(string code, string marker)
    {
        var at = code.IndexOf(marker, StringComparison.Ordinal);
        if (at < 0) return string.Empty;

        var firstBrace = code.IndexOf('{', at);
        if (firstBrace < 0) return string.Empty;

        var depth = 0;
        for (var i = firstBrace; i < code.Length; i++)
        {
            if (code[i] == '{') depth++;
            else if (code[i] == '}' && --depth == 0) return code.Substring(at, i - at + 1);
        }

        return string.Empty;
    }

    private static string Code(string path) => StripCode(File.ReadAllText(path));

    private static string StripCode(string text)
    {
        var kept = text.Replace("\r\n", "\n").Split('\n')
            .Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal));

        return Regex.Replace(string.Join("\n", kept), @"/\*.*?\*/", " ", RegexOptions.Singleline);
    }

    private static string? RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Reactor.uwp")) &&
                Directory.Exists(Path.Combine(dir.FullName, "tests")))
            {
                return dir.FullName;
            }
        }

        return null;
    }

    private static string? OfficialRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "microsoft-ui-reactor");
            if (Directory.Exists(Path.Combine(candidate, "src", "Reactor")))
            {
                return candidate;
            }
        }

        return null;
    }
}
