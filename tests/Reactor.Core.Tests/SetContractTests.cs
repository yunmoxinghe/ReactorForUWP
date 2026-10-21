using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Reactor.Uwp.Internal;

namespace Reactor.Core.Tests;

/// <summary>
/// <c>.Set(c =&gt; …)</c> 逃生阀族的契约：行为层（<see cref="SetterApplier"/> 与
/// <see cref="EchoGuard.SilenceAll"/>）+ 形状层（75 条重载与 handler 注册表逐条对上）。
/// </summary>
/// <remarks>
/// <para>
/// <b>为什么这组一定要做成"反查"而不是"点名"。</b>官方每个元素一条 <c>Set</c>，参数类型就是
/// 那只控件。我们抄的时候若把 <c>ButtonElement</c> 配成 <c>Action&lt;TextBlock&gt;</c>，
/// <b>编译器一个字都不会说</b>——类型擦除把我们这边的映射错误藏起来了，直到用户在
/// lambda 里点到某个属性才发现，而那时他已经以为这行代码是从官方原样搬来的。
/// 所以 Lock A 不写死名单，而是<b>现读注册表反查</b>：
/// <c>ElementHandler.cs</c> 的 <c>Register&lt;XElement, XHandler&gt;</c> 配上
/// <c>XHandler : Base&lt;XElement, XControl&gt;</c> 的实参，逐条比 <c>Set</c> 重载的
/// <c>Action&lt;…&gt;</c>。注册表加一个元素而这里漏一条 → 红；类型配错 → 也红。
/// </para>
/// <para>
/// Lock B 钉的是"官方 87 条里我们不给的那一批（<c>DeliberatelyUncovered</c>）"必须
/// <b>逐条还是这个理由</b>：
/// 名单一旦与实际覆盖算出来的差集不符就红——将来某个元素补上了 handler，
/// 它就自动从"有意不给"变成"该给却没给"，这条断言会当场指出来，不留到迁移现场。
/// 名单<b>自己</b>对不对，由 <c>OfficialSnapshotCrossCheck</c> 现读官方源码核（快照漏几，
/// 差集是查不出来的）。
/// </para>
/// </remarks>
internal static class SetContractTests
{
    /// <summary>
    /// 官方 <c>ElementExtensions.cs</c> 里全部 <c>Set</c> 重载的接收元素名
    /// （快照自 <c>src/Reactor/Elements/ElementExtensions.cs</c>，共 <b>87</b> 条）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>这个数被错过一次。</b>第一版快照抄成 79 条，与官方<b>现读</b>逐条比对后
    /// 缺了 8 条：<c>IconElement</c>（唯一一条带命名空间限定的
    /// <c>this Core.IconElement</c>）、<c>ItemsViewElement&lt;T&gt;</c> /
    /// <c>TemplatedListViewElement&lt;T&gt;</c> / <c>TemplatedGridViewElement&lt;T&gt;</c> /
    /// <c>TemplatedFlipViewElement&lt;T&gt;</c> / <c>LazyHStackElement&lt;T&gt;</c> /
    /// <c>LazyVStackElement&lt;T&gt;</c>（这 6 条都是泛型元素，接收者名字后面还跟着
    /// <c>&lt;T&gt;</c>）、<c>WebView2Element</c>。
    /// 我不在这里复现当时那条正则为什么漏——<b>可复现的只有现读口径和它给出的 87</b>，
    /// 而"快照漏几"这一类错误的防线是
    /// <see cref="OfficialSnapshotCrossCheck"/>：本机有官方 clone 时，名单必须现读重算一遍。
    /// </para>
    /// <para>
    /// <b>为什么漏几比多几阴。</b>快照少 8 条，差集算出来照样"恰好等于登记表"
    /// （因为那 8 条压根不在被减的那一边）——红不了。这正是本仓库反复踩的那类坑：
    /// <b>判据的输入本身错了，判据越严越像安全。</b>
    /// </para>
    /// <para>
    /// 口径（复核时用这条，别用 <c>grep -c "Set&lt;"</c>）：先吃 <c>&lt;T&gt;</c>，
    /// 再剥 <c>Core.</c> 这类限定，最后 <c>sort -u</c>：
    /// <c>grep -oE "\bSet(&lt;[A-Za-z]+&gt;)?\(this [A-Za-z0-9_.]+Element\b" src/Reactor/Elements/ElementExtensions.cs</c>
    /// </para>
    /// <para>
    /// <b>范围只到 <c>ElementExtensions.cs</c>。</b>官方另有 3 条 <c>Set</c> 在
    /// <c>src/Reactor.Advanced/Win2D/Win2DCanvasModifiers.cs</c>（
    /// <c>Win2DCanvasElement</c> / <c>Win2DAnimatedCanvasElement</c> / <c>Win2DVirtualCanvasElement</c>），
    /// 属 Win2D 互通包，我们整个 <c>Reactor.Advanced</c> 都不搬（官方 354 份样本里只有 1 份碰 Win2D），
    /// 所以不进这张名单——写在这儿是为了"没算进去"这件事本身可核对。
    /// </para>
    /// </remarks>
    private static readonly string[] OfficialSetTargets =
    {
        "AnimatedIconElement", "AnimatedVisualPlayerElement", "AnnotatedScrollBarElement", "AutoSuggestBoxElement",
        "BorderElement", "BreadcrumbBarElement", "ButtonElement", "CalendarDatePickerElement",
        "CalendarViewElement", "CanvasElement", "CheckBoxElement", "ColorPickerElement",
        "ComboBoxElement", "CommandBarElement", "CommandBarFlyoutElement", "ContentDialogElement",
        "DatePickerElement", "DropDownButtonElement", "EllipseElement", "ExpanderElement",
        "FlexElement", "FlipViewElement", "FlyoutElement", "FrameElement",
        "GridElement", "GridViewElement", "HyperlinkButtonElement", "IconElement",
        "ImageElement", "InfoBadgeElement", "InfoBarElement", "ItemContainerElement",
        "ItemsViewElement", "LazyHStackElement", "LazyVStackElement", "LineElement",
        "ListBoxElement", "ListViewElement", "MapControlElement", "MediaPlayerElementElement",
        "MenuBarElement", "MenuFlyoutElement", "NavigationViewElement", "NumberBoxElement",
        "ParallaxViewElement", "PasswordBoxElement", "PathElement", "PersonPictureElement",
        "PipsPagerElement", "PivotElement", "PopupElement", "ProgressElement",
        "ProgressRingElement", "RadioButtonElement", "RadioButtonsElement", "RatingControlElement",
        "RectangleElement", "RefreshContainerElement", "RelativePanelElement", "RepeatButtonElement",
        "RichEditBoxElement", "RichTextBlockElement", "ScrollViewElement", "ScrollViewerElement",
        "SelectorBarElement", "SemanticZoomElement", "SliderElement", "SplitButtonElement",
        "SplitViewElement", "StackElement", "SwipeControlElement", "TabViewElement",
        "TeachingTipElement", "TemplatedFlipViewElement", "TemplatedGridViewElement", "TemplatedListViewElement",
        "TextBlockElement", "TextBoxElement", "TimePickerElement", "TitleBarElement",
        "ToggleButtonElement", "ToggleSplitButtonElement", "ToggleSwitchElement", "TreeViewElement",
        "ViewboxElement", "WebView2Element", "WrapGridElement",
    };

    /// <summary>
    /// 有意不给 <c>Set</c> 的官方目标（<b>23</b> 条），逐条理由见 <c>Elements/ElementSetExtensions.cs</c> 头注释。
    /// </summary>
    /// <remarks>
    /// 这里少一条就是"官方那条已经能给了"：曾经的 <c>IconElement</c> 挂在名单里，
    /// 理由是"我们只有具体图标元素、没有那条基类记录"；补上 <c>Core.IconElement</c>
    /// 之后它已经给了，于是当场从名单里出去——名单与实覆盖必须一起动，
    /// 因为下面那条差集判据比的是这两个集合，不是谁的记忆。
    /// <para>
    /// <b>W3.1 又走了一遍同一条路</b>：<c>TitleBarElement</c> 原来在名单里，理由是
    /// "UWP 没有 <c>Microsoft.UI.Xaml.Controls.TitleBar</c> 那只控件"。顶栏有了 handler
    /// （挂自搭的那行 <c>Grid</c>）之后，下面那条"有 handler 却不给＝漏"的判据立刻把它报红——
    /// 于是补 <c>Set(Action&lt;Grid&gt;)</c> 并当场出列。<b>"官方那只好控件不存在"从来不是
    /// 不给的理由</b>：只要挂载身份在，逃生阀就有一个等价落点（参数类型换成我们真挂上的那只，
    /// 偏离记在文件头）。剩下的给不了都卡在另外三件事上——那只控件还没落地（<c>FlexElement</c>）、
    /// 元素记录本身还没有（那 8 条与 6 条泛型）、或 <c>ApplyModifiers</c> 那个时机到不了
    /// （浮出四类）。
    /// </para>
    /// </remarks>
    private static readonly string[] DeliberatelyUncovered =
    {
        // UWP / WinUI 2 里没有那只控件，或我们的实现根本不挂它。
        "FlexElement", "ScrollViewElement",
        // 浮出路径：ApplyModifiers 到不了，给一条 Set 等于承诺一个不会执行的时机。
        "ContentDialogElement", "FlyoutElement", "MenuFlyoutElement", "CommandBarFlyoutElement",
        // 元素记录本身还没有（先补记录，那属 api-gap 的名字级队列）。
        "AnimatedIconElement", "AnimatedVisualPlayerElement", "AnnotatedScrollBarElement",
        "ItemContainerElement", "MapControlElement", "MediaPlayerElementElement",
        "PathElement", "SelectorBarElement",
        // 补名单时才发现漏登的 8 条里，IconElement 已经在上面那条注释里出列，剩 7 条：
        // Templated*/ItemsView 是泛型元素，我们压根没有泛型列表元素这一族；WebView2 在 UWP 无对应物。
        "ItemsViewElement", "LazyHStackElement", "LazyVStackElement",
        "TemplatedFlipViewElement", "TemplatedGridViewElement", "TemplatedListViewElement",
        "WebView2Element",
        // 我们换了记录名，Set 在新名字上给了。
        "RatingControlElement", "WrapGridElement",
    };

    /// <summary>
    /// <b>注册了、但按官方口径就不该有 <c>Set</c> 的那三个元素</b>
    /// （W3.3 反向嵌入族两个 + 命令宿主一族一个）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 与 <see cref="DeliberatelyUncovered"/> 不是一回事：那张表是<b>官方 87 条里我们不给的</b>，
    /// 会被下面那条差集判据逐条点名；这一张是<b>官方 87 条里根本没有的</b>名字，
    /// 却因为"我们也注册了它们"而撞上"每个注册过的元素都有一条 Set"这条自建契约。
    /// </para>
    /// <para>
    /// <b>为什么官方没有。</b>官方那两个是 <c>[WrapDecorator]</c> 生成的装饰器
    /// （<c>src/Reactor/Hosting/XamlInterop.cs:25</c> 起的 <c>XamlPageElement</c>），
    /// 注册走 <c>XamlInterop.Register(Reconciler)</c> 里的 <c>reconciler.RegisterType</c>
    /// （<c>:111-130</c>），不进 <c>ElementExtensions.cs</c> 那 87 条的生成路——
    /// 现读官方 <c>src/Reactor/Elements/ElementExtensions.cs</c>，
    /// <c>XamlPageElement</c> / <c>XamlHostElement</c> 出现 0 次（本文件
    /// <see cref="OfficialSetTargets"/> 那条"现读逐条相等（87 条）"的判据已经把这件事
    /// 钉住了：名字不在 87 里，我们就不能给它配 <c>Set</c>）。
    /// </para>
    /// <para>
    /// <b>第三个（<c>CommandHostElement</c>）走的是同一条生成路外的口子，只是换个名字。</b>
    /// 官方那里是工厂里手写的一句 <c>V1.RegDecorator&lt;Core.CommandHostElement,
    /// V1.Handlers.CommandHostHandler&gt;.Done</c>（现读 <c>src/Reactor/Elements/Dsl.cs:1251</c>），
    /// 同一个文件里 <c>CommandHostElement</c> 出现 <b>0</b> 次（本轮现读
    /// <c>src/Reactor/Elements/ElementExtensions.cs</c>）。所以"官方没有它的 Set"
    /// 与上面那两个是同一件事实，不是我们又找到一条豁免的理由。
    /// </para>
    /// <para>
    /// <b>为什么我们也不给。</b><c>Set</c> 是"在链式写法里改这只真实控件"的逃生阀，
    /// 而这两个记录的位置参数<b>就是全部状态</b>：官方要的是"换记录 = 换页 / 换宿主"，
    /// 不是"抱着同一只控件往里塞修饰符"。给它配一条 <c>Set</c> 反而会开出
    /// "绕过 <c>FrameNavigation</c> 闸门直接摸 Frame"这条路。
    /// </para>
    /// <para>
    /// <c>CommandHostElement</c> 这里除了"官方没有"还多两条本库才有的硬理由，都是关于
    /// 那块宿主 <c>Grid</c> 的<b>产权</b>：① 它的 <c>Children</c> 归协调器——
    /// <c>ChildrenOf</c> / <c>PanelOf</c> 报的是 <c>new[] { element.Child }</c> 那一棵，
    /// 下一轮 <c>PatchPanelChildren</c> 拿这份差分去改集合，<c>Set</c> 里塞进去的子级会被
    /// 静默摘掉；② 它的 <c>KeyboardAccelerators</c> 归 <c>CommandHostHandler.Entries</c> 那张表，
    /// <c>Set</c> 里加一条快捷键，表与现实就脱钩——卸载时没人摘它的委托，
    /// 复用判定（<c>SameDefinitions</c>）也看不见它。要改背景、尺寸那一类，走常规修饰符就够了：
    /// 它们落在同一只 <c>Grid</c> 上，且不碰上面这两份产权。
    /// </para>
    /// </remarks>
    private static readonly string[] DecoratorSetExempt =
    {
        "XamlPageElement", "XamlHostElement",

        // 命令宿主一族：官方那边是工厂手写 RegDecorator，不在这 87 条的生成路里。
        "CommandHostElement",
    };

    public static void Run()
    {
        var root = RepoRoot();
        if (root is null)
        {
            Program.Check("找到仓库根目录（.Set 契约的前提）", false,
                "没找到同时含 Reactor.uwp 与 tests 的目录");
            return;
        }

        Behavior();
        Wiring(root);
        ShapeLock(root);
        DiffAndReuse(root);
    }

    // ── 行为层：只用 System，跑得起来 ────────────────────────────────

    private static void Behavior()
    {
        Program.Section(".Set / SetterApplier 与 SilenceAll 行为");

        // 1) 空与 null 都是空操作（官方 `if (setters.Length == 0) return;` 同语义）。
        //    计数必须带<b>对照</b>：一条都没跑时它是 0，跑一条时它得是 1——
        //    否则"等于 0"这个断言压根不承重（计数器写错了也是 0）。
        var called = 0;
        SetterApplier.Apply(null, new object());
        SetterApplier.Apply(Array.Empty<Action<object>>(), new object());
        var emptyRunCalls = called;
        SetterApplier.Apply(new Action<object>[] { _ => called++ }, new object());

        Program.Check("null 与零长度都不产生任何一次调用（且照旧早退，不碰数组）",
            emptyRunCalls == 0 && called == 1,
            $"空跑 {emptyRunCalls} 次，一条数组跑完累计 {called} 次（应为 1，证明计数器接对了）");

        // 2) 顺序 = 追加顺序，每条恰好一次，收到的都是同一只控件。
        var log = new List<string>();
        var ctl = new object();
        object? seen = null;
        SetterApplier.Apply(
            new Action<object>[]
            {
                c => { log.Add("a"); seen ??= c; },
                c => { log.Add("b"); seen = ReferenceEquals(seen, c) ? seen : null; },
                c => { log.Add("c"); seen = ReferenceEquals(seen, c) ? seen : null; },
            },
            ctl);
        Program.Check("按追加顺序逐条执行，且三条收到的都是同一只控件",
            log.SequenceEqual(new[] { "a", "b", "c" }) && ReferenceEquals(seen, ctl),
            string.Join(",", log));

        // 3) 异常照官方往外传，且不续跑后面的回调（官方没有 catch）。
        var reached = false;
        var threw = false;
        try
        {
            SetterApplier.Apply(new Action<object>[]
            {
                _ => throw new InvalidOperationException("boom"),
                _ => reached = true,
            }, ctl);
        }
        catch (InvalidOperationException)
        {
            threw = true;
        }

        Program.Check("回调抛出的异常原样外传，后续回调不续跑（对齐官方无 catch）",
            threw && !reached);

        // 4) SilenceAll 的核心卖点：一次罩住<b>所有</b> guard，而不是它自己那一个。
        var g1 = new EchoGuard();
        var g2 = new EchoGuard();
        var target = new object();
        g1.Expect(target, "v");
        g2.Expect(target, "v");

        using (EchoGuard.SilenceAll(target))
        {
            // 窗内一律判回声——两条不等值的登记也被罩住，这是 Expect 做不到的那一类。
            Program.Check("静默窗内：两个不同 guard 的回执都判成回声",
                g1.Consume(target, "something-else") && g2.Consume(target, "whatever"));
        }

        // 5) 关窗之后必须恢复原语义：无登记的读值不是回声（否则 .Set 会 permanently 吞掉真实输入）。
        var other = new object();
        var g3 = new EchoGuard();
        using (EchoGuard.SilenceAll(other))
        {
            // 空窗，只为走完 Dispose 路径。
        }

        Program.Check("关窗后同一控件无登记的回执不再被吞", !g3.Consume(other, "typed"));

        // 6) 可嵌套：里层关完，外层的窗还得继续罩着。
        var nestedCtl = new object();
        var g4 = new EchoGuard();
        using (EchoGuard.SilenceAll(nestedCtl))
        {
            using (EchoGuard.SilenceAll(nestedCtl))
            {
                // 内层窗在此关闭。
            }

            Program.Check("嵌套 SilenceAll：内层关窗后外层仍然有效",
                g4.Consume(nestedCtl, "anything"));
        }

        Program.Check("嵌套结束后窗彻底关闭", !g4.Consume(nestedCtl, "anything"));

        // 7) ApplySilently 是 Reconciler 真正调的那一句：跑回调 + 罩闸门，两半在同一个方法里。
        var composed = new object();
        var g5 = new EchoGuard();
        var silencedInside = false;

        SetterApplier.ApplySilently(composed, new Action<object>[]
        {
            _ => silencedInside = g5.Consume(composed, "没登记过的回读值"),
        });

        Program.Check("ApplySilently：回调里看到的是罩着的状态，返回后窗关掉",
            silencedInside && !g5.Consume(composed, "用户真的动了一下"));

        // 8) 回调抛出时窗<b>照样</b>关——第十五道防的正是这一种：
        //    窗留着不关，这只控件之后的每一次真实输入都被判成回声（点了没反应）。
        var thrownCtl = new object();
        var g6 = new EchoGuard();
        var propagated = false;

        try
        {
            SetterApplier.ApplySilently(
                thrownCtl,
                new Action<object>[] { _ => throw new InvalidOperationException("boom") });
        }
        catch (InvalidOperationException)
        {
            propagated = true;
        }

        Program.Check("回调抛出：异常外传且窗关闭（用 catch 里的真实输入验一次）",
            propagated && !g6.Consume(thrownCtl, "真实输入"));
    }

    // ── 接线层：值真的存了、真的被执行了 ─────────────────────────────

    private static void Wiring(string root)
    {
        Program.Section(".Set / 接线（存储槽、执行点、静默窗）");

        var modifiers = Read(root, "Reactor.uwp/Core/Element.cs");
        var applier = Read(root, "Reactor.uwp/Internal/SetterApplier.cs");
        var reconciler = Read(root, "Reactor.uwp/Internal/Reconciler.cs");
        var echo = Read(root, "Reactor.uwp/Internal/EchoGuard.cs");
        var ext = Read(root, "Reactor.uwp/Elements/ElementSetExtensions.cs");

        Program.Check("ElementModifiers 有 Setters 槽（Action<object>[]?）",
            modifiers.Contains("System.Action<object>[]? Setters { get; init; }", StringComparison.Ordinal));

        // Merge 里 Setters 是<b>串接</b>而非覆盖——这条要是退回 `other.Setters ?? Setters`，
        // 样式叠加时会静默丢掉一半回调，而调用点看不出任何异常。
        Program.Check("Merge 对 Setters 走串接（别的槽位是覆盖，这条例外）",
            modifiers.Contains(".. a, .. b", StringComparison.Ordinal) &&
            !modifiers.Contains("Setters = other.Setters ?? Setters", StringComparison.Ordinal));

        // 这条查的是 <b>using 指令</b>，不是"文件里有没有 XAML 这个词"——
        // 上一版拿后者判，结果被 SetterApplier 自己的注释（"它不引用 Windows.UI.Xaml"）
        // 判成违约：注释里的词是<b>说明</b>，不是<b>依赖</b>。
        // 真依赖长什么样只有一种：一条 using。加进 XAML 面就 link 不动，
        // 无头面直接编不过——这条把那句编译错误提前说成人话。
        var applierUsings = Regex.Matches(applier, @"^\s*using\s+([\w\.]+)\s*;", RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value)
            .ToList();

        Program.Check("SetterApplier 的依赖只有 System（同命名空间的 EchoGuard 不需要 using）",
            applierUsings.Count > 0 &&
            applierUsings.All(u => u.StartsWith("System", StringComparison.Ordinal)),
            $"实际 using：{string.Join("、", applierUsings)}");

        // "开闸 → 跑回调 → 关闸"整套收在 SetterApplier 里，Reconciler 只说一句
        // "把这些 setter 挂到这只控件上"。这不只是分层：EchoContractTests 第十一道
        // 认"类体里出现过 EchoGuard 这个词"＝这个类持有回声表，于是它是受控选中类，
        // 必须逐件答复判据簇六件套。Reconciler 不是那种 handler（它订阅的是 TextBox
        // 文本选区），把一个静态工具的调用算成"持有闸门"是这条启发式的过头处——
        // 不去放宽启发式，也不给一个不该进 census 的类登记六条豁免，而是让这个 token
        // 待在该待的地方。变异：把 Reconciler 里这句换回直接调用，本条立刻红。
        Program.Check("Reconciler 在修饰符段末尾执行 Setters（用户的写入有最后决定权）",
            reconciler.Contains("SetterApplier.ApplySilently(native, modifiers.Setters)", StringComparison.Ordinal));

        Program.Check("静默窗与执行点同处一个方法（罩着跑，不罩就等于没罩）",
            applier.Contains("using (EchoGuard.SilenceAll(control))", StringComparison.Ordinal) &&
            applier.Contains("Apply(setters, control);", StringComparison.Ordinal));

        Program.Check("Setters 早退在开窗之前：没有回调就不挪闸门（对齐官方 length 0 早退）",
            applier.Contains("if (setters is null || setters.Length == 0)", StringComparison.Ordinal));

        Program.Check("EchoGuard 有实例登记表并按弱引用持有",
            echo.Contains("List<WeakReference<EchoGuard>> Instances", StringComparison.Ordinal) &&
            echo.Contains("public static IDisposable SilenceAll(object control)", StringComparison.Ordinal));

        Program.Check("SilenceAll 的关窗是幂等的（Dispose 两次不重复减深度）",
            echo.Contains("_windows = null;", StringComparison.Ordinal));

        // 追加语义：新数组 = 旧数组 + 1，不是覆盖。
        Program.Check(".Set 是追加（新数组长度 = 旧的 + 1）",
            ext.Contains("new Action<object>[prev.Length + 1]", StringComparison.Ordinal) &&
            ext.Contains("next[prev.Length] = setter;", StringComparison.Ordinal));

        Program.Check("擦除点就在每个重载里（c => configure((T)c) 的强转形状）",
            ext.Contains("c => configure((Button)c)", StringComparison.Ordinal));
    }

    // ── Lock A + Lock B：形状与覆盖面 ───────────────────────────────

    private static void ShapeLock(string root)
    {
        Program.Section(".Set / 覆盖面（反查 handler 注册表 + 官方名单）");

        var registry = Read(root, "Reactor.uwp/Internal/ElementHandler.cs");
        // 逐文件读，文件之间用空行隔开：拼接成一个大串再正则，跨界造不出真的
        // "class X : Base<…>"，但隔开得更保险。
        var handlers = string.Join(
            "\n\n",
            Directory.GetFiles(Path.Combine(root, "Reactor.uwp/Internal"), "*.cs")
                .Select(f => ReadFile(f)));
        var ext = Read(root, "Reactor.uwp/Elements/ElementSetExtensions.cs");

        // Register<XElement, XHandler>（注册表原文）。
        // 元素名允许带命名空间限定（<c>Register&lt;Microsoft.UI.Reactor.Core.IconElement, …&gt;</c>：
        // 这个记录与平台控件同名，注册那行只能写全名）。反查按<b>最后一段</b>对上号，
        // 但先钉住"不同全名塌成同一个短名"这种冲突——不钉的话，两条不同的元素会在
        // 字典里互相覆盖，判据看起来还是绿的，只是少了一半。
        // 限定是<b>多段</b>的，所以量词写 <c>*</c> 而不是 <c>?</c>：写成一段时这条 Register
        // 压根匹配不上，"缺一条就红"反而变成"多一条就红"，下面那条正对照就是钉这件事的。
        var registeredFull = Regex.Matches(registry, @"Register<((?:[A-Za-z0-9_]+\.)*[A-Za-z0-9_]+Element),\s*([A-Za-z0-9_]+Handler)>")
            .Select(m => (Element: m.Groups[1].Value, Handler: m.Groups[2].Value))
            .Where(p => p.Element != "TElement")
            .ToList();

        var collapsed = registeredFull
            .GroupBy(p => ShortName(p.Element))
            .Where(g => g.Select(p => p.Element).Distinct(StringComparer.Ordinal).Count() > 1)
            .Select(g => g.Key + "：" + string.Join("/", g.Select(p => p.Element).Distinct()))
            .ToList();

        Program.Check($"限定名反查没有互相遮蔽（{registeredFull.Count} 条 Register 的短名两两不撞）",
            collapsed.Count == 0,
            "这几个短名来自不同全名，按短名建字典会丢条目：" + string.Join("；", collapsed));

        var registered = registeredFull
            .GroupBy(p => ShortName(p.Element))
            .ToDictionary(g => g.Key, g => g.First().Handler);

        // XHandler : 基类<XElement, XControl>——多行声明先把手法归一（"class X\n    : Base<…>"）。
        var normalized = Regex.Replace(handlers, @"\r?\n\s*:\s*", " : ");
        var controlOf = new Dictionary<string, string>();
        foreach (Match m in Regex.Matches(
            normalized,
            @"class ([A-Za-z0-9_]+Handler)\s*:\s*[A-Za-z]+<((?:[A-Za-z0-9_]+\.)*[A-Za-z0-9_]+Element),\s*([A-Za-z0-9_.]+)>"))
        {
            controlOf[m.Groups[1].Value] = m.Groups[3].Value;
        }

        var expected = new Dictionary<string, string>();
        foreach (var (element, handler) in registered)
        {
            if (controlOf.TryGetValue(handler, out var control) && control != "TControl" && control != "TShape")
            {
                expected[element] = control;
            }
        }

        // 反向嵌入那两个装饰器 + 命令宿主，三个都<b>故意</b>不在 Set 家族里——官方那边同样没有。
        // 理由与"官方那条注册走哪条路"逐条写在 <see cref="DecoratorSetExempt"/> 上。
        // 官方的 <c>XamlPageElement</c> / <c>XamlHostElement</c> 是 <c>[WrapDecorator]</c>
        // 生成的（<c>src/Reactor/Hosting/XamlInterop.cs:25</c> 起），注册走
        // <c>XamlInterop.Register(Reconciler)</c> 里的 <c>reconciler.RegisterType</c>
        // （<c>:111-130</c>），压根不走 <c>ElementExtensions</c> 那 87 条 <c>Set</c> 的生成路；
        // 现读官方 <c>src/Reactor/Elements/ElementExtensions.cs</c>：
        // 里面 <c>XamlPageElement</c> / <c>XamlHostElement</c> 各 0 次出现（下面那条判据钉它）。
        // 迁移面据此也不给：<c>.Set</c> 是"链式改这个记录"的糖，而这两个记录的
        // 位置参数本身就是全部状态，官方要的是"换记录 = 换页/换宿主"，不是往里塞修饰符。
        foreach (var exempt in DecoratorSetExempt)
        {
            expected.Remove(exempt);
        }

        Program.Check($"注册表里能定出真实控件的元素有 {expected.Count} 个（判据：Register + handler 基类实参都读得到）",
            expected.Count >= 70,
            "注册表或 handler 基类的写法变了，反查手法要跟着改");

        // 重载解析：static XEl Set(this XEl el, Action<C> configure)
        // 接收者同样允许限定名（<c>this Core.IconElement</c>——官方就是这么写的，
        // 我们也照抄，因为裸名会和平台 IconElement 撞成 CS0104）。
        var overloads = new Dictionary<string, string>();
        var recvMismatch = new List<string>();
        foreach (Match m in Regex.Matches(
            ext,
            @"static ((?:[A-Za-z0-9_]+\.)*[A-Za-z0-9_]+Element) Set\(this ((?:[A-Za-z0-9_]+\.)*[A-Za-z0-9_]+Element) el,\s*Action<([^>]+)>"))
        {
            if (m.Groups[1].Value != m.Groups[2].Value)
            {
                recvMismatch.Add($"{m.Groups[1].Value} 返回但接收 {m.Groups[2].Value}");
            }

            overloads[ShortName(m.Groups[2].Value)] = m.Groups[3].Value;
        }

        Program.Check("每条重载的返回类型与接收类型一致（否则链式写法的类型会跑偏）",
            recvMismatch.Count == 0, string.Join("；", recvMismatch));

        // 正对照：全名注册的那个元素必须<b>真的</b>进到两边集合里。
        // 没这条，上面"多/缺"两条判据对限定名是瞎的——正则吃不进
        // Microsoft.UI.Reactor.Core.IconElement 时，注册表里多一条 Register
        // 既不算 missing 也不算 extra，绿灯照发（本轮实测踩过：量词先写成 ? 只吃一段限定）。
        Program.Check("带命名空间限定的 IconElement 确实进了反查（注册表侧与重载侧都认得它）",
            expected.ContainsKey("IconElement") && overloads.ContainsKey("IconElement"),
            "限定名没被反查认下：注册那行、handler 基类实参、Set 重载三者之一写法变了，" +
            "而判据只是看不见，不会报警");

        // Lock A：逐条比控制件类型。注册表加了元素而这里没跟上 → missing；配错类型 → wrong。
        var missing = expected.Keys.Where(e => !overloads.ContainsKey(e)).OrderBy(x => x).ToList();
        var extra = overloads.Keys.Where(e => !expected.ContainsKey(e)).OrderBy(x => x).ToList();
        var wrong = expected
            .Where(kv => overloads.TryGetValue(kv.Key, out var c) && c != kv.Value)
            .Select(kv => $"{kv.Key}: 重载写 {overloads[kv.Key]}，注册表挂 {kv.Value}")
            .ToList();

        Program.Check("每个注册过的元素都有一条 Set（缺一条就红）",
            missing.Count == 0, "缺：" + string.Join("、", missing));
        Program.Check("Set 重载不多于注册表（没有无 handler 的孤儿重载）",
            extra.Count == 0, "多：" + string.Join("、", extra));

        // 这一条是本组的存在理由：类型配错编译器不响，只有反查能抓。
        Program.Check("每条 Set 的参数类型 == 该元素 handler 实际挂的那只控件",
            wrong.Count == 0, string.Join("；", wrong));

        // 豁免表自己不许烂掉：三条反向判据，各挡一种"名单变成长期免检"的方式。
        var staleExempts = DecoratorSetExempt.Where(n => !registered.ContainsKey(n)).ToList();
        var inOfficial = DecoratorSetExempt.Where(n => OfficialSetTargets.Contains(n, StringComparer.Ordinal)).ToList();
        var hasSet = DecoratorSetExempt.Where(n => overloads.ContainsKey(n)).ToList();

        Program.Check($"豁免出列的 {DecoratorSetExempt.Length} 个名字仍然成立（注册了、官方没有、我们也确实没给）",
            staleExempts.Count == 0 && inOfficial.Count == 0 && hasSet.Count == 0,
            (staleExempts.Count == 0 ? string.Empty : $" 已不在注册表、该从豁免表删掉：{string.Join("、", staleExempts)}；") +
            (inOfficial.Count == 0 ? string.Empty : $" 竟在官方 87 条名单里、那是漏跟不是豁免：{string.Join("、", inOfficial)}；") +
            (hasSet.Count == 0 ? string.Empty : $" 已经配了 Set、豁免就是假的：{string.Join("、", hasSet)}"));

        // Lock B：官方名单与实际覆盖的差集，必须还是那份有意为之的名单。
        var official = OfficialSetTargets.ToHashSet(StringComparer.Ordinal);

        // 名单自身先钉死：漏几不会让差集变红（见 OfficialSetTargets 的注释），只能靠数与去重。
        Program.Check($"官方名单快照 {OfficialSetTargets.Length} 条、无重复（差集的<b>被减数</b>先要是对的）",
            OfficialSetTargets.Length == 87 &&
            official.Count == OfficialSetTargets.Length);

        var uncovered = official
            .Where(o => !overloads.ContainsKey(o))
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();
        var declared = DeliberatelyUncovered.OrderBy(x => x, StringComparer.Ordinal).ToList();

        Program.Check($"官方 87 条 Set 目标里，我们没覆盖的那批 == 逐条写明理由的 {declared.Count} 条名单",
            uncovered.SequenceEqual(declared, StringComparer.Ordinal),
            $"实际未覆盖 {uncovered.Count} 条：{string.Join("、", uncovered)}；" +
            $"登记 {declared.Count} 条：{string.Join("、", declared)}");

        // 登记为"不给"的，必须确实给不了：注册表里没有它挂载身份（有 handler 却不给＝漏，不是选择）。
        var ungrounded = DeliberatelyUncovered
            .Where(expected.ContainsKey)
            .ToList();
        Program.Check($"登记为「有意不给」的 {DeliberatelyUncovered.Length} 条，确实都还没有挂载身份（有 handler 却不给＝漏，不是选择）",
            ungrounded.Count == 0,
            "这几条已经能给了，该补 Set 并把它从名单里删掉：" + string.Join("、", ungrounded));

        OfficialSnapshotCrossCheck();
    }

    // ── 第七、八把锁：执行覆盖面与控件复用 ────────────────────────────

    /// <summary>
    /// setter 的<b>执行覆盖面</b>（挂载与更新两条路都得走到）与<b>控件复用判据</b>
    /// （绝不能因为带 <c>.Set</c> 就走重建）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>为什么这一组值得单独存在，而不是并进 Wiring 那两条。</b>官方
    /// <c>Reconciler.Update.cs:103</c> 有一条"结构相同就整个跳过、连 property 都不碰"的快路
    /// （注释原话 <i>the critical optimization for large grids</i>），
    /// 而<b>那条跳过臂里没有 <c>ApplySetters</c></b>。于是官方把 <c>SettersEqual</c>
    /// 塞进 <c>Element.ShallowEquals</c>（<c>src/Reactor/Core/Element.cs:1218</c>，
    /// 53 个记录的 <c>Equals</c> 里都调它）不是"整洁"，是这条快路成立的<b>前提</b>：
    /// 非空的两个 setter 数组按官方规则一律判不等，带 <c>.Set</c> 的元素因此进不了跳过臂——
    /// 否则每帧新建的 lambda 再也写不进控件，用户看到的就是
    /// "<c>.Set</c> 里那个属性永远卡在第一次的值上"。
    /// </para>
    /// <para>
    /// 我们没有那条跳过臂（<c>PatchCore</c> 无条件走到 <c>ApplyModifiers</c>），
    /// 这个坑按构造不存在。但<b>两头都得钉住</b>：一头是"每次都真的重跑"
    /// （下面前两条判据 + 两处变异），另一头是"重跑不等于重建"——
    /// 官方跳过臂返回的是 <c>return null; // null = keep existing control as-is</c>，
    /// 我们的复用判据 <c>CanPatch</c> 只看记录类型。<b>把 patch 变成重建才会闪</b>
    /// （焦点、动画、滚动位置一起丢，这正是这条判据要防的那件事）：
    /// 只要 <c>CanPatch</c> 里混进一个 <c>Equals</c>，<c>.Set</c> 就恰好是那个每帧都不等的字段。
    /// </para>
    /// <para>
    /// 第三条钉的是"将来若真补跳过臂，<c>Setters</c> 已经在相等比较里"：<c>Modifiers</c> 是基类
    /// <c>Element</c> 记录上的属性，只要没有任何元素记录手写 <c>Equals</c>，编译器生成的那套
    /// 就会把它（连 <c>Setters</c> 数组）比进去。手写一条 <c>Equals</c> 就等于把这层保护拆掉，
    /// 而编译器一个字都不会说。
    /// </para>
    /// </remarks>
    private static void DiffAndReuse(string root)
    {
        Program.Section(".Set / 执行覆盖面与控件复用");

        var reconciler = Read(root, "Reactor.uwp/Internal/Reconciler.cs");
        var lines = reconciler.Split('\n');

        // 只数调用行：定义那行以 `private void ApplyModifiers(` 开头，裸名不在行首。
        var sites = new List<(int Line, string Method)>();

        for (var i = 0; i < lines.Length; i++)
        {
            if (ApplyModifiersCall.IsMatch(lines[i]))
            {
                sites.Add((i + 1, EnclosingMethod(lines, i)));
            }
        }

        Program.Check("setter 的执行点在挂载与更新两条路上各到一次（BuildCore 与 PatchCore）",
            sites.Count == 2 && sites.All(s => s.Method is "BuildCore" or "PatchCore"),
            $"命中 {sites.Count} 处：{string.Join("、", sites.Select(s => s.Method + ":" + s.Line))}" +
            "（少一处＝其中一条路压根不跑用户回调；多一处先看清是不是把定义行算进来了）");

        Program.Check(
            "更新决策里没有拿整个元素的相等性当闸门（官方用 SettersEqual 把 .Set 挡在跳过臂外，我们是压根没有那条臂）",
            ElementEqualsGate.Matches(reconciler).Count == 0,
            "这里出现了整元素 Equals。官方那条跳过臂正是因为要把 Setters 算进相等比较才不吞 .Set；" +
            "我们要么把 Setters 一并纳入这条比较，要么就别跳过——得选一条，不能就这么写着好看");

        // 反向对照：细粒度的等值比较照常存在，这条判据不是"见 Equals 就杀"。
        var perProperty = Regex.Matches(reconciler, @"Equals\(read\(\), typed\)").Count;
        Program.Check("同一文件里逐属性的挡写照常存在（本条不是「见 Equals 就杀」）",
            perProperty == 2,
            $"逐属性挡写 {perProperty} 处（应为 2：值没变就不碰 DP——这才是我们没有整元素跳过臂却不说" +
            "「每帧全写一遍」的原因）");

        var canPatch = MethodBody(lines, "bool CanPatch(");
        Program.Check("控件复用判据只看记录类型（把 patch 变成重建才会闪：焦点、动画、滚动位置一起丢）",
            canPatch is not null &&
            canPatch.Contains("old.GetType() == next.GetType()", StringComparison.Ordinal) &&
            !canPatch.Contains("Equals(", StringComparison.Ordinal),
            canPatch is null
                ? "定位不到 CanPatch 的成员体（写法变了，判据要跟着改）"
                : "CanPatch 里出现了 Equals——带 .Set 的元素每帧都是新数组，会被判成「不能复用」，" +
                  "于是每次重渲染都重建控件");

        var (offenders, scanned) = HandWrittenEquals(root);
        Program.Check(
            $"声明元素记录的文件里没有手写 Equals（扫 {scanned} 份）⇒ Setters 随 Modifiers 一起进相等比较",
            offenders.Count == 0 && scanned >= 20,
            "这几份文件手写了自己的 Equals，记录生成的那套就不再覆盖它们声明的槽位，" +
            "将来补跳过臂时 .Set 会正好被漏掉：" + string.Join("、", offenders));

        var ext = Read(root, "Reactor.uwp/Elements/ElementSetExtensions.cs");
        Program.Check("永远不会产生零长度 Setters（唯一与官方 SettersEqual 分叉的那格不可达）",
            ZeroLengthAllocations(ext) == 0 &&
            ext.Contains("Setters = next", StringComparison.Ordinal),
            "官方把「null 与空数组」判等、我们按引用比：只要没有代码路径造出空数组，" +
            "两边在每个可达输入上同结论");

        MutationsForCoverage(root);
    }

    /// <summary>本组变异改写过的真源码文件里，没能逐字节还原的那些。应为空。</summary>
    private static readonly List<string> RestoreFailures = new();

    private static void MutationsForCoverage(string root)
    {
        var reconcilerRel = "Reactor.uwp/Internal/Reconciler.cs";
        var reconcilerPath = Path.Combine(root, "Reactor.uwp", "Internal", "Reconciler.cs");
        var elementsPath = Path.Combine(root, "Reactor.uwp", "Elements", "Elements.cs");
        var extPath = Path.Combine(root, "Reactor.uwp", "Elements", "ElementSetExtensions.cs");

        var reconcileSites = new Func<string>(() =>
        {
            var l = Read(root, reconcilerRel).Split('\n');
            var gates = ElementEqualsGate.Matches(Read(root, reconcilerRel)).Count;
            var calls = l.Count(x => ApplyModifiersCall.IsMatch(x));
            return $"{gates}|{calls}";
        });

        // 变异 1：把官方那条跳过臂的闸门搬进来（整元素相等就不干活）。
        var m1 = Mutate(
            reconcilerPath,
            "ApplyModifiers(native, next.Modifiers, old.Modifiers);",
            "if (Equals(old, next)) return;\n        ApplyModifiers(native, next.Modifiers, old.Modifiers);",
            reconcileSites);
        Program.Check("变异 1：插入「整元素相等就跳过」后闸门那条必须报、执行点数不受影响（读数为 1|2）",
            m1.Failure is null && m1.After == "1|2",
            $"现读 {m1.After}（{m1.Failure}）");

        // 变异 2：注释掉挂载路径上的执行点——setter 只在更新时跑，第一次不生效。
        var m2 = Mutate(
            reconcilerPath,
            "ApplyModifiers(native, element.Modifiers, oldModifiers: null);",
            "// mutated: ApplyModifiers(native, element.Modifiers, oldModifiers: null);",
            reconcileSites);
        Program.Check("变异 2：抹掉挂载路径的执行点后计数必须掉到 1，且不被变异 1 那条误报（读数为 0|1）",
            m2.Failure is null && m2.After == "0|1",
            $"现读 {m2.After}（{m2.Failure}）");

        // 变异 3：给真元素记录手写一条 Equals——编译器不响，只有这扫描看得见。
        var m3 = Mutate(
            elementsPath,
            "public sealed record TextBlockElement(string Content) : Element;",
            "public sealed record TextBlockElement(string Content) : Element\n" +
            "{\n    public bool Equals(TextBlockElement? other) => other is not null;\n}",
            () => HandWrittenEquals(root).Offenders.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Program.Check("变异 3：给元素记录手写 Equals 后必须立刻进违约名单",
            m3.Failure is null && m3.After == "1",
            $"现读 {m3.After}（{m3.Failure}）");

        // 变异 4：把追加分配改成同长度——最后一槽永不填，且造出可达的空数组。
        var m4 = Mutate(
            extPath,
            "new Action<object>[prev.Length + 1];",
            "new Action<object>[prev.Length];",
            () => ZeroLengthAllocations(
                Read(root, "Reactor.uwp/Elements/ElementSetExtensions.cs")).ToString(
                System.Globalization.CultureInfo.InvariantCulture));
        Program.Check("变异 4：把 +1 去掉后「零长度 Setters」判据必须报",
            m4.Failure is null && m4.After == "1",
            $"现读 {m4.After}（{m4.Failure}）");

        Program.Check(
            "本组 4 处变异改写过的真源码全部逐字节还原（还原失败 " + RestoreFailures.Count + " 个）",
            RestoreFailures.Count == 0,
            string.Join("；", RestoreFailures));
    }

    private static readonly Regex ApplyModifiersCall =
        new(@"^\s*ApplyModifiers\(", RegexOptions.Compiled);

    /// <summary>
    /// "整元素相等就不干活"这一族的形状。只认<b>接收者是元素本身</b>的比较：
    /// <c>Equals(oldProps, …)</c>（组件 props）与 <c>Equals(read(), typed)</c>（逐属性挡写）
    /// 都是细粒度的、该存在的写法，不在这个网里——把它们算成违约就等于禁掉挡写。
    /// </summary>
    private static readonly Regex ElementEqualsGate = new(
        @"Equals\(\s*(?:old|prev)(?:Element|El)?\s*,\s*(?:new|next)(?:Element|El)?\s*\)" +
        @"|(?:old|prev)Element\.Equals\(|(?:new|next)Element\.Equals\(",
        RegexOptions.Compiled);

    private static readonly Regex MethodHead =
        new(@"^    (?:public|private|internal|protected)[^\n]*\(", RegexOptions.Compiled);

    private static readonly Regex MethodName = new(@"(\w+)\s*\(", RegexOptions.Compiled);

    /// <summary>
    /// 取类型名的最后一段（<c>Microsoft.UI.Reactor.Core.IconElement</c> → <c>IconElement</c>）。
    /// 注册表与本文件的反查都在这一层对上号；同名冲突由 ShapeLock 里的 collapse 判据把关。
    /// </summary>
    private static string ShortName(string fullTypeName)
    {
        var dot = fullTypeName.LastIndexOf('.');
        return dot < 0 ? fullTypeName : fullTypeName[(dot + 1)..];
    }

    /// <summary>往上找最近一个 4 空格缩进的方法头，取它的名字。</summary>
    private static string EnclosingMethod(string[] lines, int index)
    {
        for (var i = index; i >= 0; i--)
        {
            if (!MethodHead.IsMatch(lines[i]))
            {
                continue;
            }

            var name = MethodName.Match(lines[i]);

            return name.Success ? name.Groups[1].Value : "?";
        }

        return "?";
    }

    /// <summary>取成员体：表达式体取到分号，块体按花括号配对。</summary>
    private static string? MethodBody(string[] lines, string head)
    {
        var start = Array.FindIndex(lines, l => l.Contains(head, StringComparison.Ordinal));

        if (start < 0)
        {
            return null;
        }

        var body = new System.Text.StringBuilder();
        var depth = 0;
        var sawBrace = false;

        for (var i = start; i < lines.Length; i++)
        {
            body.Append(lines[i]).Append('\n');

            foreach (var ch in lines[i])
            {
                if (ch == '{')
                {
                    depth++;
                    sawBrace = true;
                }
                else if (ch == '}')
                {
                    depth--;
                }
            }

            if (sawBrace ? depth == 0 : lines[i].TrimEnd().EndsWith(";", StringComparison.Ordinal))
            {
                break;
            }
        }

        return body.ToString();
    }

    /// <summary>声明过 <c>*Element</c> 记录、却又手写了 <c>Equals</c> 的文件。</summary>
    private static (List<string> Offenders, int Scanned) HandWrittenEquals(string root)
    {
        var offenders = new List<string>();
        var scanned = 0;

        foreach (var raw in Directory.GetFiles(Path.Combine(root, "Reactor.uwp"), "*.cs", SearchOption.AllDirectories))
        {
            var path = raw.Replace('\\', '/');

            if (path.Contains("/obj/") || path.Contains("/bin/"))
            {
                continue;
            }

            var text = ReadFile(raw);

            if (!Regex.IsMatch(text, @"record\s+[A-Za-z0-9_]+Element\b"))
            {
                continue;
            }

            scanned++;

            if (text.Contains("bool Equals(", StringComparison.Ordinal))
            {
                offenders.Add(Path.GetFileName(raw));
            }
        }

        return (offenders, scanned);
    }

    /// <summary>能造出零长度 setter 数组的分配点（<c>new Action&lt;object&gt;[…]</c> 里没有 <c>+ 1</c>）。</summary>
    private static int ZeroLengthAllocations(string ext) =>
        Regex.Matches(ext, @"new Action<object>\[([^\]]*)\]")
            .Cast<Match>()
            .Count(m => !m.Groups[1].Value.Contains('+', StringComparison.Ordinal));

    /// <summary>就地替换一处文本、跑一次读数、然后<b>逐字节</b>还原。</summary>
    /// <remarks>
    /// 还原一律用原始字节，不用 <c>WriteAllLines</c> 重拼：本仓库有混合换行的文件，
    /// 重拼会把整个文件悄悄改成 CRLF，看起来与"变异没还原"一模一样。
    /// </remarks>
    private static (string After, string? Failure) Mutate(
        string path, string find, string replace, Func<string> measure)
    {
        var original = File.ReadAllBytes(path);
        var text = System.Text.Encoding.UTF8.GetString(original);
        var at = text.IndexOf(find, StringComparison.Ordinal);

        if (at < 0)
        {
            return (string.Empty, $"定位不到变异点：{find}");
        }

        File.WriteAllText(path, text[..at] + replace + text[(at + find.Length)..]);

        try
        {
            return (measure(), null);
        }
        finally
        {
            File.WriteAllBytes(path, original);

            if (!File.ReadAllBytes(path).SequenceEqual(original))
            {
                RestoreFailures.Add(Path.GetFileName(path));
            }
        }
    }

    /// <summary>
    /// 现读交叉核对：本机有官方 clone 时，名单必须能从 <c>ElementExtensions.cs</c> 重算出来。
    /// </summary>
    /// <remarks>
    /// 与 <c>NavIdentityTests</c> 同一条规矩：<b>取不到官方源码时报"跳过＝不通过"，不报绿。</b>
    /// 这条存在的全部理由是"快照漏 8 条而差集照样自洽"——自证的判据要能查判据的输入。
    /// </remarks>
    private static void OfficialSnapshotCrossCheck()
    {
        var path = OfficialElementExtensions();

        if (path is null)
        {
            Program.Check(
                "官方 Set 名单现读核对（跳过：本机取不到 microsoft-ui-reactor）",
                false,
                "跳过不等于通过。设置 OFFICIAL_REACTOR 指向官方 clone，或把它放在本仓库的同级目录，即可兑现这一条。");
            return;
        }

        var text = File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);

        var present = Regex.Matches(
                text,
                @"\bSet(?:<[A-Za-z]+>)?\(this\s+(?:[A-Za-z0-9_]+\.)?([A-Za-z0-9_]+Element)\b")
            .Select(m => m.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToHashSet(StringComparer.Ordinal);

        var snapshot = OfficialSetTargets.ToHashSet(StringComparer.Ordinal);
        var absentInSnapshot = present.Where(n => !snapshot.Contains(n)).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var absentInOfficial = snapshot.Where(n => !present.Contains(n)).OrderBy(x => x, StringComparer.Ordinal).ToList();

        Program.Check(
            $"官方名单与 {Path.GetFileName(path)} 现读逐条相等（现读 {present.Count} 条）",
            absentInSnapshot.Count == 0 && absentInOfficial.Count == 0 && present.Count == 87,
            $"{present.Count} 条 / 快照 {snapshot.Count} 条；" +
            (absentInSnapshot.Count == 0 ? string.Empty : $" 官方有而快照漏：{string.Join("、", absentInSnapshot)}") +
            (absentInOfficial.Count == 0 ? string.Empty : $" 快照有而官方没有：{string.Join("、", absentInOfficial)}"));
    }

    /// <summary>官方 <c>ElementExtensions.cs</c> 在本机的位置（env <c>OFFICIAL_REACTOR</c> 优先，其次同级目录）。</summary>
    private static string? OfficialElementExtensions()
    {
        var candidates = new List<string>();
        var fromEnv = Environment.GetEnvironmentVariable("OFFICIAL_REACTOR");

        if (!string.IsNullOrEmpty(fromEnv))
        {
            candidates.Add(Path.Combine(fromEnv!, "src", "Reactor", "Elements", "ElementExtensions.cs"));
        }

        for (var up = new DirectoryInfo(Directory.GetCurrentDirectory());
             up is not null && up.Parent is not null;
             up = up.Parent)
        {
            candidates.Add(Path.Combine(
                up.Parent.FullName, "microsoft-ui-reactor", "src", "Reactor", "Elements", "ElementExtensions.cs"));
        }

        return candidates.FirstOrDefault(File.Exists);
    }

    private static string Read(string root, string relative) =>
        ReadFile(Path.Combine(root, relative));

    private static string ReadFile(string absolute) =>
        File.ReadAllText(absolute).Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string? _root;

    private static string? RepoRoot()
    {
        if (_root is not null)
        {
            return _root;
        }

        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Reactor.uwp")) &&
                Directory.Exists(Path.Combine(dir.FullName, "tests")))
            {
                _root = dir.FullName;
                return _root;
            }

            dir = dir.Parent;
        }

        return null;
    }
}
