using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Reactor.Core.Tests;

/// <summary>
/// Frame 一族 W3.3 的<b>接线</b>哨兵：闸门装上了没有、三条事件订解对称没有、
/// <c>Handled</c> 的先后对不对、mount-only 有没有被写成"换了就重导航"。
/// </summary>
/// <remarks>
/// <para>
/// <b>为什么是文本钉而不是真跑</b>：这些判据都在 <c>FrameHandler</c> 的方法体里，
/// 而那个文件要 <c>Windows.UI.Xaml.Controls.Frame</c>——裸 net10.0-windows 的无头工程
/// 连 <c>Windows.UI.Xaml.Controls</c> 命名空间都没有（实测 CS0234，与
/// <c>FrameNavigationGuardTests</c> 文件头那条同源的坑）。
/// 所以<b>决策缝</b>那一族（<c>CanResolvePageType</c> / <c>BuildUnresolvableMessage</c>）
/// 在那边真跑，<b>接线</b>这一族只能钉形状 + 由 <c>UwpApp/FrameNavProbePage.cs</c>
/// 在真机上出证据。两面的分工写在这里，就是为了不让"文本比对"冒充"运行期验证"。
/// </para>
/// <para>
/// <b>判据的来源都是现读</b>：官方 <c>Element.cs:7502-7530</c>（记录成员名单）、
/// <c>:7545-7555</c>（<c>Handled</c> 那条 trampoline）、<c>:7557-7569</c>（失败走回调否则抛）、
/// <c>:7485-7493</c>（先订再导航的顺序）、<c>ElementExtensions.Events.cs:260-270</c>（三条 fluent）、
/// <c>Dsl.cs:1835-1849</c>（<c>Frame(Type)</c> 那个工厂）。
/// 官方克隆不在位时本组<b>整组打红</b>——没有外部预言就不许给绿（这一族里"官方是 X"的那些条）。
/// </para>
/// <para>
/// <b>钉错方向的代价长什么样</b>：这里每条都对应一次可观察的坏行为，不是风格问题——
/// 少一条 <c>-=</c> 就是"旧元素的回调被下一次导航再叫一次"（本库 alpha.9 修过的形状），
/// <c>Handled</c> 写反就是"回调自己抛了、UWP 再把原始异常抛第二遍"，
/// mount-only 写成"换了就导航"就是"每次重渲染多压一条回退栈"。
/// </para>
/// </remarks>
internal static class FrameWiringContractTests
{
    /// <summary>官方记录成员（现读 <c>Element.cs:7502-7530</c>，五个 init 属性）。</summary>
    private static readonly string[] OfficialFrameMembers =
    {
        "SourcePageType", "NavigationParameter", "OnNavigated", "OnNavigating", "OnNavigationFailed",
    };

    /// <summary>官方 fluent 三条（现读 <c>ElementExtensions.Events.cs:260-270</c>）：名字 + 形参类型。</summary>
    private static readonly (string Name, string Signature)[] OfficialFrameFluents =
    {
        ("Navigated", "FrameElement Navigated(this FrameElement el, Action<Type>? handler)"),
        ("Navigating", "FrameElement Navigating(this FrameElement el, Action<Type>? handler)"),
        ("NavigationFailed", "FrameElement NavigationFailed(this FrameElement el, Action<Type, Exception>? handler)"),
    };

    public static void Run()
    {
        Program.Section("Frame 一族 W3.3 / 接线：闸门、订阅对称、Handled 先后、mount-only");

        var root = RepoRoot();
        var official = OfficialRoot();
        if (root is null)
        {
            Program.Check("仓库根在位（找得到 Reactor.uwp 与 tests）", false);
            return;
        }

        var handlerPath = Path.Combine(root, "Reactor.uwp", "Internal", "Handlers.Template.cs");
        var recordPath = Path.Combine(root, "Reactor.uwp", "Elements", "Elements.Template.cs");
        var factoryPath = Path.Combine(root, "Reactor.uwp", "Elements", "Factories.Template.cs");
        var fluentPath = Path.Combine(root, "Reactor.uwp", "Elements", "ElementExtensions.Frame.cs");
        var guardPath = Path.Combine(root, "Reactor.uwp", "Hosting", "FrameNavigation.cs");
        var hostPath = Path.Combine(root, "Reactor.uwp", "Hosting", "FrameNavigationHost.cs");

        foreach (var p in new[] { handlerPath, recordPath, factoryPath, fluentPath, guardPath, hostPath })
        {
            if (!File.Exists(p))
            {
                Program.Check($"六个源文件都在位（缺 {Path.GetFileName(p)}）", false);
                return;
            }
        }

        var handler = Code(handlerPath);
        var record = Code(recordPath);
        var factory = Code(factoryPath);
        var fluent = Code(fluentPath);

        var frameHandler = Balance(handler, "internal sealed class FrameHandler");
        var mount = Balance(frameHandler, "protected override Frame Mount(");
        var update = Balance(frameHandler, "protected override void Update(");
        var unmount = Balance(frameHandler, "protected override void Unmount(Reconciler reconciler, Frame control)");
        var subscribe = Balance(frameHandler, "private static void Subscribe(Frame frame)");
        var navigateToPageType = Balance(frameHandler, "private static void NavigateToPageType(");
        var contentSetup = Balance(frameHandler, "private static void ApplyContentFrameSetup(Frame frame)");
        var tryNavigateContent = Balance(frameHandler, "private static bool TryNavigate(Frame frame, NavigationTransitionInfo info)");

        Program.Check(
            "FrameHandler 的七个方法体都切得出来（切法失灵时下面每一条都会假绿）",
            frameHandler.Length > 2000 &&
            mount.Length > 200 && update.Length > 200 && unmount.Length > 200 &&
            subscribe.Length > 400 && navigateToPageType.Length > 100 &&
            contentSetup.Length > 40 && tryNavigateContent.Length > 200,
            $"handler={frameHandler.Length} mount={mount.Length} update={update.Length} "
            + $"unmount={unmount.Length} subscribe={subscribe.Length} "
            + $"pageType={navigateToPageType.Length} setup={contentSetup.Length} navigate={tryNavigateContent.Length}");

        // ── ① 订阅与解绑对称 ────────────────────────────────────────
        //
        // 三条都得订、三条都得解。这一族的坑不在"订没订"，在"订了没解"：
        // Frame 是被复用/回收的控件，事件挂在控件上，旧元素的回调会被下一次导航再叫一次。
        foreach (var evt in new[] { "Navigated", "Navigating", "NavigationFailed" })
        {
            Program.Check(
                $"Subscribe 里订了 {evt}（+ {evt} 的守卫表也在）",
                subscribe.Contains($"frame.{evt} += handler;") &&
                subscribe.Contains($"{Cap(evt)}Handlers"));

            // -= 必须在对应的表 .Remove 之前：先解绑再摘键是 HyperlinkButtonHandler 那条纪律，
            // 反过来写就等于"表里已经没这个委托了，解绑找不到它"，事件永久留在控件上。
            var idxUnbind = unmount.IndexOf($"control.{evt} -= ", StringComparison.Ordinal);
            var idxRemove = unmount.IndexOf($"{Cap(evt)}Handlers.Remove(control);", StringComparison.Ordinal);
            Program.Check(
                $"Unmount 里解了 {evt}，且【解绑在摘键之前】（idx {idxUnbind} < {idxRemove}）",
                idxUnbind >= 0 && idxRemove >= 0 && idxUnbind < idxRemove);
        }

        Program.Check(
            "Unmount 最后把 Live 与 NavigatedTicks 两张表也摘了（记账表该跟着摘，与槽表相反）",
            unmount.Contains("NavigatedTicks.Remove(control);") && unmount.Contains("Live.Remove(control);"));

        // ── ② Handled 的先后与"没回调就不标" ────────────────────────
        //
        // 官方 :7545-7555 的实质：先判 callbackPresent，没有就原样让 UWP 外传（咽掉没人处理的
        // 失败是另一类 bug）；有则【先标 Handled 再调回调】——回调自己抛的时候，
        // 失败仍须算已处理，否则 UWP 把原始导航异常再抛第二遍。
        var idxGuard = subscribe.IndexOf(
            "live.OnNavigationFailed is not { } callback", StringComparison.Ordinal);
        var idxHandled = subscribe.IndexOf("e.Handled = true;", StringComparison.Ordinal);
        var idxInvoke = subscribe.IndexOf(
            "callback(e.SourcePageType, e.Exception);", StringComparison.Ordinal);
        Program.Check(
            "NavigationFailed：判回调存在 → 标 Handled → 才调回调（三个下标严格递增）",
            idxGuard >= 0 && idxHandled > idxGuard && idxInvoke > idxHandled,
            $"guard={idxGuard} handled={idxHandled} invoke={idxInvoke}");

        // 反向判据：这条臂不许在判据之前就标 Handled（那等于把没人处理的失败静默咽掉）。
        Program.Check(
            "反向：没有回调时那条 return 在标 Handled 之前（不许无条件咽失败）",
            idxGuard >= 0 && subscribe.IndexOf("return;", idxGuard, StringComparison.Ordinal) is var r
                && r >= 0 && r < idxHandled);

        // ── ③ 顺序：先能反查、先订上，再导航 ────────────────────────
        var idxLive = mount.IndexOf("Live.Set(frame, element);", StringComparison.Ordinal);
        var idxSubscribe = mount.IndexOf("Subscribe(frame);", StringComparison.Ordinal);
        var idxFirstNav = Math.Min(
            mount.IndexOf("NavigateToPageType(frame, element, pageType);", StringComparison.Ordinal),
            mount.IndexOf("Navigate(frame, element.Transition,", StringComparison.Ordinal));
        Program.Check(
            "Mount：Live.Set → Subscribe → 才导航（首次导航的三个事件一个都不能漏）",
            idxLive >= 0 && idxSubscribe > idxLive && idxFirstNav > idxSubscribe,
            $"live={idxLive} subscribe={idxSubscribe} firstNav={idxFirstNav}");

        // Update 的体（剥掉签名——Balance 返回的是"签名 + 大括号"整段，
        // 早先这里拿整段去比 StartsWith("var oldContent")，永远为假：本条红过一轮）。
        var updateBody = update.Substring(update.IndexOf('{', StringComparison.Ordinal) + 1);
        var idxUpdateLive = updateBody.IndexOf("Live.Set(control, newElement);", StringComparison.Ordinal);
        var idxFirstAction = MinIndex(
            updateBody,
            "reconciler.Build(", "reconciler.Patch(", "reconciler.UnmountNative(", "Navigate(");

        Program.Check(
            "Update：先把当前元素换过来，才做任何能触发事件的动作（trampoline 读这张表，晚一步就报给上一份元素）",
            idxUpdateLive >= 0 && idxFirstAction > idxUpdateLive,
            $"Live.Set 在下标 {idxUpdateLive}，第一个会触发事件的动作在下标 {idxFirstAction}；"
            + "签名为负表示这句根本不在这段体里");

        // ── ④ mount-only：换了 SourcePageType 不许重新导航 ───────────
        Program.Check(
            "Update 里【没有】NavigateToPageType 调用（导航是 mount-only，官方 :7487-7493）",
            !update.Contains("NavigateToPageType("));
        Program.Check(
            "但换页要响一声：mount-only 那条 Warn 在位（静默不导航正是『点了没反应』的形状）",
            update.Contains("导航是 mount-only"));

        // SourcePageType 那条分支里不许出现 CacheSize 覆写（官方不碰它，互操作用的真页面
        // 可以自己声明 NavigationCacheMode，我们的 0 会把应用写明的缓存意图抹掉）。
        var idxPageBranch = mount.IndexOf(
            "if (element.SourcePageType is { } pageType)", StringComparison.Ordinal);
        var idxContentBranch = mount.IndexOf(
            "else if (element.Content is { } content)", StringComparison.Ordinal);
        Program.Check(
            "Mount 两条分支都在位，且 SourcePageType 那条在前",
            idxPageBranch >= 0 && idxContentBranch > idxPageBranch);
        Program.Check(
            "CacheSize=0 只在内容那条路上（ApplyContentFrameSetup 的调用点都带着 SourcePageType is null 的判据）",
            contentSetup.Contains("frame.CacheSize = 0;")
            && Count(mount, "ApplyContentFrameSetup(frame);") == 1
            && mount.IndexOf("ApplyContentFrameSetup(frame);", StringComparison.Ordinal) > idxContentBranch
            && update.Contains("if (newElement.SourcePageType is null && newContent is not null)"));

        // ── ⑤ 闸门接在两条导航路上 ─────────────────────────────────
        Program.Check(
            "SourcePageType 那条走 FrameNavigation.TryNavigate（不是裸调 frame.Navigate）",
            navigateToPageType.Contains("FrameNavigation.TryNavigate(frame, pageType, element.NavigationParameter)"));
        Program.Check(
            "失败两条臂都在：有回调走回调，没回调抛出去（官方 :7557-7569）",
            navigateToPageType.Contains("if (element.OnNavigationFailed is { } callback)")
            && navigateToPageType.Contains("else throw failure;"));
        Program.Check(
            "内容那条数了 Navigated 次数（tick 守卫：失败或被合并就不继续改页面内容）",
            tryNavigateContent.Contains("NavigatedTicks.TryGetValue(frame, out var tickBefore);")
            && tryNavigateContent.Contains("tickAfter == tickBefore"));
        Program.Check(
            "tick 自增挂在 Navigated 委托里（不是挂在调用点猜的）",
            subscribe.Contains("NavigatedTicks.Set(frame, tick + 1);"));

        // ── ⑥ 迁移面：官方五个成员与三条 fluent 全在、签名一致 ──────
        //
        // 抽成员的正则<b>必须吃得下带逗号的泛型</b>：官方那五条里
        // <c>Action&lt;Type, Exception&gt;? OnNavigationFailed</c> 形参表里有一个逗号加空格，
        // 用 <c>[\w\.&lt;&gt;\?\[\]]+</c> 这种"字符类"写法会<b>整条吞掉它</b>
        // （本轮实测：官方侧读出 4 条、我们侧那条成员判据同时报红，两条红都是尺子的假红）。
        // 换成 <c>[^;{]+?</c>：既吃逗号，又不会跨过语句结尾。
        foreach (var member in OfficialFrameMembers)
        {
            Program.Check(
                $"FrameElement 声明了官方成员 {member}",
                Regex.IsMatch(record, $@"public [^;{{]+? {member} \{{ get; init; \}}"));
        }

        Program.Check(
            "官方那三条 fluent 逐字在位（名字 + 形参类型；缺形参类型这条就会让改名混过去）",
            OfficialFrameFluents.All(f =>
                fluent.Contains(f.Signature, StringComparison.Ordinal)),
            string.Join(" | ", OfficialFrameFluents
                .Where(f => !fluent.Contains(f.Signature, StringComparison.Ordinal))
                .Select(f => f.Name)));

        Program.Check(
            "没有第四条 .NavigationStarting（UWP 的 Frame 没这个事件，实测 CS1061）",
            !fluent.Contains("NavigationStarting"));

        // ── ⑦ 超集那半：OnNavigatedState 的改名要一致 ───────────────
        //
        // 官方的 OnNavigated 是 Action<Type>?（只给页类型），我们要的是整份栈状态，
        // 所以改名成 OnNavigatedState 让出 OnNavigated 那个名字给官方语义。
        // 名字混用的代价是"应用以为订的是官方那条、实际收到的是另一份数据形状"。
        Program.Check(
            "FrameElement 同时声明 OnNavigated（官方语义）与 OnNavigatedState（我们的超集）",
            record.Contains("public Action<Type>? OnNavigated { get; init; }")
            && Regex.IsMatch(record, @"public Action<FrameNavState>\? OnNavigatedState \{ get; init; \}"));
        Program.Check(
            "内容工厂的回调绑到 OnNavigatedState，没去抢官方的 OnNavigated",
            factory.Contains("OnNavigatedState = onNavigatedState")
            && !factory.Contains("OnNavigated = onNavigated"));
        Program.Check(
            "回报状态的两处都用 OnNavigatedState（ReportState 拿的是官方那条名字的会变体）",
            Count(frameHandler, "ReportState(control, newElement.OnNavigatedState);") == 2
            && frameHandler.Contains("ReportState(frame, element.OnNavigatedState);")
            && !frameHandler.Contains("ReportState(control, newElement.OnNavigated);"));

        // ── ⑧ 与官方对照：成员名单不许多出"官方没有的第三条导航回调" ─
        if (official is null)
        {
            Program.Check("官方克隆在位（下面两条要有外部预言）", false,
                "没找到兄弟目录 microsoft-ui-reactor——这两条不给绿");
            return;
        }

        var officialElement = Path.Combine(official, "src", "Reactor", "Core", "Element.cs");
        var officialFluent = Path.Combine(official, "src", "Reactor", "Elements", "ElementExtensions.Events.cs");
        if (!File.Exists(officialElement) || !File.Exists(officialFluent))
        {
            Program.Check("官方 Element.cs / ElementExtensions.Events.cs 读得到", false);
            return;
        }

        var officialRecord = Balance(Code(officialElement), "public partial record FrameElement(");
        var officialMembers = Regex.Matches(officialRecord, @"public [^;{]+? (?<n>\w+) \{ get; init; \}")
            .Select(m => m.Groups["n"].Value).ToArray();

        Program.Expect("官方 FrameElement 的成员数（现读，改动时这里先红）", 5, officialMembers.Length);
        Program.Check(
            "官方有的成员我们【全】有（名单以官方为准，不是反过来）",
            officialMembers.All(m => OfficialFrameMembers.Contains(m)) &&
            OfficialFrameMembers.All(officialMembers.Contains),
            $"官方 [{string.Join(",", officialMembers)}] vs 我们比对表 [{string.Join(",", OfficialFrameMembers)}]");

        // 名字比对按<b>集合</b>算，不按字符串算：官方源码里的书写顺序是
        // Navigated / NavigationFailed / Navigating，两侧各 Sort 之后join（本轮实测：
        // 早先拿"官方源码顺序"当期望值，跟排序后的实际值比，纯顺序差报了一条假红）。
        var officialFluentNames = Regex.Matches(
                Code(officialFluent),
                @"public static FrameElement (?<n>\w+)\(this FrameElement")
            .Select(m => m.Groups["n"].Value).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Program.Expect(
            "官方挂在 FrameElement 上的 fluent 就是那三条（多一条就是我们漏跟）",
            string.Join(",", new[] { "NavigationFailed", "Navigated", "Navigating" }.OrderBy(x => x, StringComparer.Ordinal)),
            string.Join(",", officialFluentNames));
    }

    // ── 小工具（与 TitleBarFamilyTests 同一族，各文件自带一份，避免跨文件耦合）──

    private static string Cap(string name)
        => name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name.Substring(1);

    /// <summary>若干 needle 里"最先出现的那个"的下标；一个都没有时返回 <c>-1</c>。</summary>
    private static int MinIndex(string haystack, params string[] needles)
    {
        var best = -1;
        foreach (var needle in needles)
        {
            var i = haystack.IndexOf(needle, StringComparison.Ordinal);
            if (i >= 0 && (best < 0 || i < best))
            {
                best = i;
            }
        }

        return best;
    }

    private static int Count(string haystack, string needle)
    {
        var n = 0;
        for (var i = haystack.IndexOf(needle, StringComparison.Ordinal);
             i >= 0;
             i = haystack.IndexOf(needle, i + needle.Length, StringComparison.Ordinal))
        {
            n++;
        }

        return n;
    }

    /// <summary>从 <paramref name="marker"/> 处取到配对右花括号（含）；花括号数对不上就返回空。</summary>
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
