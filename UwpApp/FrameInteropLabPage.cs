// Frame / 反向嵌入实验室（W3.3 那一族的<b>运行期</b>验收）
//
// 【这一页存在的理由】W3.3 把三条路都接到了库上，但静态面证不了它们真的跑：
//   · FrameElement 的<b>内容驱动</b>那条路（导航到 typeof(Page) 再把元素树塞进那个 Page）
//     在本仓库<b>没有任何调用点</b>——TestShell 走的是 NavigationHost，不是 Frame。
//   · XamlPageElement / XamlHostElement 是本轮新移植的反向嵌入族，一条都没在真机上挂过。
// 于是这两族的"接线"只有两类证据：文本哨兵（FrameWiringContractTests / XamlInteropContractTests）
// 与闸门决策缝的真跑（FrameNavigationGuardTests 在无头工程里<b>执行</b>那份判据）。
// 前者是"字没写错"，后者是"决策没算错"，<b>都不是"控件真的建出来、事件真的回来了"</b>。
// 这一页补的就是最后那一格：全部经 reconciler 挂载，用回调与可视树现读现证。
//
// 【为什么值得专门跑一次】两处结论只能在真机上拿到，且都直接影响代码怎么写：
//   ① 拒绝的两条臂各自落在哪儿（有回调 → 回调；没回调 → 抛 → 被 Reconciler.Build
//      咽成橙红占位块）。这不是推测：库里的宽捕获在 <c>Internal/Reconciler.cs:131-141</c>，
//      它决定"应用能不能 catch 到这条拒绝"，而 <c>XamlPageHandler</c> 的注释以前写错过。
//   ② 内容那条路的 tick 守卫（<c>Handlers.Template.cs</c> 的 TryNavigate）在真机上
//      到底判没判成——"Navigate 返回了"与"新页面真的建出来了"是两件事，
//      拿 tick 当凭证这一步只在真机上量得到。
//
// 【取证纪律】与 EnvHooksLabPage / FrameNavProbePage 同一条：每件事先落 begin、
// 做完落 result，<c>File.AppendAllText</c> 每次开合句柄；进程若被导航打死，
// 最后一行 begin 就是凶手名字。自动驾驶由 <c>LocalState\frame-interop-autopilot.txt</c>
// 这一个文件开关启动，脚本收工前把它删掉（留下就等于下次冷启动又跑一轮）。
//
// 【为什么所有致命目标都只交类型、绝不真导航】纯 C# 页面（没有 .xaml）在 UWP 里
// 导航即进程终结（实测 F1，死在 coreclr.dll 同一偏移）。这一页要证的正是
// "闸门在 Navigate <b>之前</b>把它拦下"，所以那些类型只会作为 <c>SourcePageType</c>
// / <c>XamlPageElement.PageType</c> 交进去，任何时候都不许对它们调 <c>Frame.Navigate</c>。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;
using static Microsoft.UI.Reactor.Factories;
using WuControls = Windows.UI.Xaml.Controls;

namespace UwpApp;

/// <summary>
/// 把 W3.3 的三条路（内容驱动 <c>Frame</c>、<c>SourcePageType</c> 互操作、反向嵌入族）
/// 在真机上各挂一次，并用回调 + 可视树现读回报。
/// </summary>
/// <remarks>
/// <para>
/// <b>六个阶段各证一件事，顺序固定</b>（<see cref="Stages"/>）：
/// 1 装配并首挂；2 换内容文案（同记录类型 → 期望就地 patch，控件实例不换）；
/// 3 换 <c>XamlHostElement.TypeKey</c>（期望重建，Factory 再调一次）；
/// 4 换 <c>XamlPageElement.Parameter</c>（期望重新导航一次，官方 <c>XamlInterop.cs:41-45</c>
/// 的判据，与 <c>FrameElement</c> 那条 mount-only 相对）；
/// 5 换内容的记录类型（<c>TextBlock</c> → <c>Border</c>，期望控件换新）；
/// 6 收尾落 <c>probe_done</c>。
/// </para>
/// <para>
/// <b>四条拒绝/放行臂</b>（阶段 1 一次装齐，之后每帧回报现读状态）：
/// <list type="number">
/// <item><description>内容驱动的 Frame：应导航成功，三个事件各回来一次。</description></item>
/// <item><description><c>Frame(typeof(Page))</c>：投影基类，闸门放行（真机读数 <c>Page=true</c>）。</description></item>
/// <item><description><c>Frame(纯代码页)</c> 且<b>给了</b> <c>NavigationFailed</c>：拒绝进回调，进程活着。</description></item>
/// <item><description><c>Frame(纯代码页)</c> 且<b>没给</b>回调 / <c>XamlPageElement(纯代码页)</c>：
/// 抛出去 → 被 <c>Reconciler.Build</c> 咽成占位块。这一条同时是
/// <c>Internal/Handlers.XamlInterop.cs</c> 那段"落点"注释的真机凭证。</description></item>
/// </list>
/// </para>
/// <para>
/// <b>页面上只借一个 hook</b>：<c>UseReducer</c> 取那个 <c>bump</c> 委托（阶段游标是静态字段，
/// reconciler 不会因为它变了就重渲染这一页，必须有一个人把"数据变了"报给协调器）。
/// 订阅与计时器仍然走 static，不用 <c>UseEffect</c>——这一页要和官方组件比 hook 顺序，
/// 少一个是一个。
/// </para>
/// <para>
/// <b>第二轮（2026-10-21）现读出来的三件事，都改了这个量具本身</b>：
/// ① <b>R10 那条红是我们自己的空转</b>：<c>pageParameter</c> 算出来了却没交给
/// <c>XamlPageElement</c>，阶段 4 什么参数都没换，于是"库没重导航"这个结论根本无从谈起。
/// 现在参数真交进去了，这一族才第一次被跑过。
/// ② <b>树里是 5 只 Frame 不是 4 只</b>：多出来那只是宿主的根 <c>ReactorHost.Root</c>
/// （它的 <c>Content</c> 就是壳的 NavigationView）。现在每只都带 <c>name=</c>，
/// 宿主那只在扫树前先用 <c>Window.Current.Content</c> 现读登记，判据从"数一个总数"
/// 变成"四只命名的 + 宿主那只 + 恰好一只未命名（就是 ⑤，它没有 <c>.Set</c>）"。
/// ③ <b><c>Content</c> 的实例号会骗人</b>：阶段 3 里 ①②⑤ 三只 Frame 的 Page 实例号一起变了，
/// 而库的 trace 那一刻只有一条 "build XamlHostElement"，两条导航路一次没调——页面没道理换。
/// 嫌疑是托管壳（<c>Frame.Content</c> 声明是 <c>object</c>，没人钉住就可能被回收，
/// 再取就是另一个壳、另一个号）。所以这里把读到的内容强引用存住，并加
/// <c>sameRef</c> / <c>equals</c> 两列：两个都 false 才算真换了页。<b>"控件复用还是重建"
/// 这一族要证的正是实例，拿一个可回收的号当身份，判据就是假的。</b>
/// ④ 顺带一条正面凭证：④ 那发拒绝（<c>frame-refused-throw</c>）在身份表里<b>一次都没出现</b>——
/// 它的 <c>.Set</c> 没跑，因为构建失败降级成占位块后库里已经跳过 setter
/// （那条修复见 <c>Internal/Reconciler.cs</c> 的 <c>if (!IsBuildFailure(native))</c>）。
/// </para>
/// </remarks>
public sealed class FrameInteropLabPage : Component
{
    /// <summary>取证文件：<c>LocalState\frame-interop.ndjson</c>。</summary>
    private static string EvidencePath => Path.Combine(
        Windows.Storage.ApplicationData.Current.LocalFolder.Path, "frame-interop.ndjson");

    /// <summary>自动驾驶开关：存在就跑完 <see cref="Stages"/>，脚本负责删。</summary>
    private static string AutopilotSwitchPath => Path.Combine(
        Windows.Storage.ApplicationData.Current.LocalFolder.Path, "frame-interop-autopilot.txt");

    /// <summary>阶段游标：1 = 已装配首挂，2..5 = 各次变更，6 = 收尾。</summary>
    private static int _stage;

    private static bool _started;
    private static int _eventSeq;
    private static DispatcherTimer? _timer;

    // 现读来的证据：控件身份按"名字 → 第一次与最近一次见到的实例"记，
    // 收尾那行把两者一比就知道这一族到底是<b>复用</b>了还是<b>重建</b>了
    // （Set 的执行点在挂载与更新两条路上各一次，这条纪律由 SetContractTests 的
    // "执行覆盖面"那组守着，这里正好拿它当量具）。
    private static readonly Dictionary<string, string> FirstControlId = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> LastControlId = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, int> IdentityCalls = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, int> FactoryCalls = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, int> UpdaterCalls = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, int> EventCounts = new(StringComparer.Ordinal);

    /// <summary>阶段名，下标即 <see cref="_stage"/>；顺序固定，改了脚本红线就对不上。</summary>
    private static readonly string[] Stages =
    {
        "1 装配首挂", "2 换内容文案(同类型→patch)", "3 换 TypeKey(→重建)",
        "4 换 XamlPage 参数(→再导航)", "5 换内容记录类型(→重建)", "6 收尾",
    };

    /// <summary>页面上方那行状态文字（真人看到的与文件里的是同一份数）。</summary>
    private static string _status = "准备中…";

    public override Element Render()
    {
        var renders = UseRef(0);
        renders.Current++;

        // 计时器需要一帧"数据变了"的推送才能把阶段游标带到界面上。这一族没有可借的外部
        // 平台事件（EnvHooksLabPage 那种自动驾驶是靠改窗口尺寸引发 SizeChanged，
        // 那一族本来就在测钩子），所以用官方那一档 force-update：
        // <c>UseReducer</c> 取 <c>bump</c>（本库 <c>Core/Component.cs:86</c> 自己就是这么拿重渲染的），
        // 把这个委托存进静态字段，DispatcherTimer 才敲得着。
        // 它占一个 hook 槽位，但槽位每帧顺序固定，不会与官方组件的顺序相比时错位。
        var (_, bump) = UseReducer(0);
        Bump = () => bump(v => v + 1);

        var stage = Math.Clamp(_stage, 1, Stages.Length);
        // 注成 Element 而不是 var：阶段 5 那臂换的<b>就是记录类型</b>（BorderElement），
        // 与另一臂（TextBlockElement）没有公共子类型可推，var 会撞 CS8506。
        Element content = stage switch
        {
            // 阶段 5 换的是<b>记录类型</b>，不是文案：同类型换文案走 patch，换类型走重建。
            5 => Border(TextBlock($"阶段 {stage}：内容换成了 Border 记录")),
            _ => TextBlock(stage == 1 ? "内容 A（TextBlock 记录）" : "内容 B（同一记录类型，只换文案）"),
        };

        var hostValue = stage >= 3 ? 0.7 : 0.3;
        var hostKey = stage >= 3 ? "host-after-key" : "host-before-key";
        var pageParameter = stage >= 4 ? $"参数@阶段{stage}" : null;

        // 每一帧先落一行 begin：装配/变更做了什么、准备看到什么，全写在这里。
        // 崩在中间时这一行就是凶手名字（与 FrameNavProbePage 同一手法）。
        Record("stage_begin", $"stage={stage} label={Stages[stage - 1]} renders={renders.Current}");

        var tree = VStack(
            8,
            TextBlock($"Frame / 反向嵌入实验室（W3.3）· 阶段 {stage}/{Stages.Length}：{Stages[stage - 1]}"),
            TextBlock(_status),

            // ① 内容驱动那条路
            Frame(content)
                .Navigated(t => Count("content.navigated", "Frame(内容) Navigated → " + Name(t)))
                .Navigating(t => Count("content.navigating", "Frame(内容) Navigating → " + Name(t)))
                .NavigationFailed((t, ex) => Count("content.failed",
                    $"Frame(内容) NavigationFailed → {Name(t)} | {OneLine(ex.Message)}"))
                .WithKey("lab-frame-content")
                .Set(f => Identity("frame-content", f)),

            // ② SourcePageType 那条路：投影基类 Page，闸门应当放行
            Frame(typeof(WuControls.Page))
                .Navigated(t => Count("pagetype.navigated", "Frame(Page) Navigated → " + Name(t)))
                .NavigationFailed((t, ex) => Count("pagetype.failed",
                    $"Frame(Page) NavigationFailed → {Name(t)} | {OneLine(ex.Message)}"))
                .WithKey("lab-frame-pagetype")
                .Set(f => Identity("frame-pagetype", f)),

            // ③ 拒绝 + 有回调：应当<b>不</b>崩、不占位，拒绝原样进这条回调
            Frame(typeof(FrameInteropManagedOnlyPage))
                .NavigationFailed((t, ex) => Count("refused.callback",
                    $"Frame(纯代码页·有回调) 收到拒绝 → {Name(t)} | {ex.GetType().Name} | {OneLine(ex.Message)}"))
                .WithKey("lab-frame-refused-callback")
                .Set(f => Identity("frame-refused-callback", f)),

            // ④ 拒绝 + 无回调：抛出去，落点是 Reconciler.Build 的占位块
            Frame(typeof(FrameInteropManagedOnlyPage))
                .WithKey("lab-frame-refused-throw")
                .Set(f => Identity("frame-refused-throw", f)),

            // ⑤ 反向嵌入：XAML 页（投影基类）应当放行。
            // 【第二轮的教训】这一发以前只写了 <c>new XamlPageElement(typeof(Page))</c>，
            // 上面那个 <c>pageParameter</c> 算出来却<b>没人用</b>——于是阶段 4 的
            // "换 Parameter"根本没换任何东西，红线 R10 报的"Update 没重导航"是<b>量具的空转</b>，
            // 不是库的错。参数必须真交给元素，这一族的"换页由数据决定"才算被跑过。
            new XamlPageElement(typeof(WuControls.Page), pageParameter),

            // ⑥ 反向嵌入：这一发的 PageType 是解析不了的类型 ⇒ 抛 ⇒ 占位块。
            // 它<b>不是</b>意外崩溃的现场：闸门在 Frame.Navigate 之前就拒了（真机读数 guard_verdict）。
            new XamlPageElement(typeof(FrameInteropManagedOnlyPage)),

            // ⑦ 外部控件宿主：Factory 建、Updater 每轮推数据、TypeKey 决定复用还是重建
            new XamlHostElement(
                () =>
                {
                    FactoryCalls.TryGetValue("host-slider", out var n);
                    FactoryCalls["host-slider"] = n + 1;
                    Record("factory", $"host-slider 第 {n + 1} 次 Factory，stage={stage}");
                    return new WuControls.Slider { Minimum = 0, Maximum = 1, Value = hostValue, Width = 260 };
                },
                control =>
                {
                    UpdaterCalls.TryGetValue("host-slider", out var n);
                    UpdaterCalls["host-slider"] = n + 1;
                    if (control is WuControls.Slider slider)
                    {
                        Record("updater", $"host-slider 第 {n + 1} 次 Updater：value={slider.Value:F2}→{hostValue:F2} "
                            + $"实例={Id(slider)} stage={stage}");
                        slider.Value = hostValue;
                    }
                })
            {
                TypeKey = hostKey,
            },

            // 现读的可视树摘要由计时器做（见 Step）：这一行只负责把锚点交出来。
            // 不在这里读树是因为挂载期这棵树还没接到窗口上，VisualTreeHelper 往上走不动，
            // 读到的"frames=0"是时机造成的假读数。
            Border(TextBlock("（这只 Border 只当可视树的锚点用）")).Set(anchor => Anchor = anchor));

        StartAutopilotIfArmed();

        return tree;
    }

    /// <summary>拿一只在树里的锚点做可视树现读（<c>Set</c> 每帧都跑，所以拿到的是最新那只）。</summary>
    private static WuControls.Border? Anchor;

    /// <summary>由 hook 交出来的"再来一帧"委托（见 <see cref="Render"/> 里那段注释）。</summary>
    private static Action? Bump;

    // ── 自动驾驶 ────────────────────────────────────────────────

    private static void StartAutopilotIfArmed()
    {
        if (_started || !File.Exists(AutopilotSwitchPath))
        {
            return;
        }

        _started = true;
        _stage = 1;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        _timer.Tick += (_, _) => Step();
        _timer.Start();
        Record("autopilot_begin", $"stages={Stages.Length}");
    }

    private static void Step()
    {
        // 先给"要离开的那个阶段"现读一次树：此刻它已经挂在窗口上、布局也过了，
        // 是这一族唯一能读到"控件真的建出来了"的时机。
        if (Anchor is { } anchor)
        {
            Record("tree", SummarizeTree(anchor));
        }

        if (_stage >= Stages.Length)
        {
            _timer?.Stop();
            Record("probe_done", $"stages={Stages.Length}；计数："
                + string.Join(" ", EventCounts
                    .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                    .Select(kv => $"{kv.Key}={kv.Value}"))
                + "；Factory=" + string.Join("/", FactoryCalls.Select(kv => $"{kv.Key}:{kv.Value}"))
                + "；Updater=" + string.Join("/", UpdaterCalls.Select(kv => $"{kv.Key}:{kv.Value}"))
                + "；身份=" + string.Join("/", FirstControlId.Select(kv =>
                    $"{kv.Key}:{(LastControlId[kv.Key] == kv.Value ? "同实例" : "换了实例")}x{IdentityCalls[kv.Key]}")));
            _status = "自动驾驶完成：" + Stages.Length + " 个阶段，详见 frame-interop.ndjson";
            return;
        }

        Record("advance", $"stage {_stage} → {_stage + 1}");
        _stage++;
        _status = $"阶段 {_stage}：{Stages[Math.Min(_stage, Stages.Length) - 1]}";

        // 阶段游标是静态字段，reconciler 不会因为一个普通静态变量变了就重渲染这一页。
        // 所以显式要一帧：Render 每帧重读 _stage，bump 就是"数据变了，再来一帧"。
        try
        {
            Bump?.Invoke();
            Record("rerender", "bump() 已调用");
        }
        catch (Exception ex)
        {
            Record("rerender_failed", ex.GetType().Name + " " + OneLine(ex.Message));
        }
    }

    // ── 现读与记账 ──────────────────────────────────────────────

    private static void Identity(string name, WuControls.Frame frame)
    {
        IdentityCalls.TryGetValue(name, out var n);
        IdentityCalls[name] = n + 1;
        if (!FirstControlId.ContainsKey(name))
        {
            FirstControlId[name] = Id(frame);
        }

        LastControlId[name] = Id(frame);

        // 名字 ↔ 实例的对照表给可视树摘要用（见 SummarizeTree 里那个 name=）：
        // 树是按 VisualTreeHelper 扫的，它不知道"这只 Frame 是声明里的第几发"。
        FrameNameById[Id(frame)] = name;

        Record("identity", $"{name} 第 {n + 1} 次见到，实例={Id(frame)} content={ContentText(frame, name)} "
            + $"canGoBack={frame.CanGoBack} backStack={frame.BackStackDepth} sourcePageType={Name(frame.SourcePageType)}");
    }

    // ── "同一只 Frame 的 Content 到底换没换"这块量具本身的判据 ──────────
    //
    // 【第二轮现读出来的事】① ② ⑤ 三只 Frame 的 <c>Content</c>（那个 Page）实例号在阶段 3
    // 一起变了，而库的 trace 在那一刻只记了一条 "build XamlHostElement"——FrameHandler.Update
    // 走的是"同类型就地 patch、不导航"那条早退，FrameNavigation 一次没调。
    // 也就是说<b>页面没道理换</b>。最大的嫌疑是托管壳：
    // <c>Frame.Content</c> 的声明类型是 <c>object</c>，每次取值都要 CsWinRT 把那个 IUnknown
    // 投影成托管对象；投影壳只要没被托管侧引用钉住，就可能被回收，下一次取值就是<b>另一个壳</b>，
    // 于是 RuntimeHelpers.GetHashCode 读出新的号——"实例换了"其实是"壳换了"。
    // 这一族要证的正是"控件复用还是重建"，拿一个会被回收的号当身份，判据就是假的。
    // 所以这里做两件事：① 把每次读到的 Content <b>强引用存住</b>（RootedContent），让壳不被回收；
    // ② 和上一次读的壳比 <c>ReferenceEquals</c> 与 <c>Equals</c>，两个都是 false 才算真的换了页。
    // 强引用留着不改结论：真正的换页在 sameRef 那一列照样看得见。
    private static readonly List<object> RootedContent = new();
    private static readonly List<WuControls.Frame> RootedFrames = new();
    private static readonly Dictionary<string, object> LastContentByKey = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> FrameNameById = new(StringComparer.Ordinal);

    /// <summary>读一只 Frame 的当前内容，并回报"与上一次读到的是不是同一个托管对象"。</summary>
    private static string ContentText(WuControls.Frame frame, string key)
    {
        var current = frame.Content;
        if (current is not null)
        {
            RootedContent.Add(current);
        }

        var text = Describe(current);
        if (LastContentByKey.TryGetValue(key, out var previous))
        {
            text += $" sameRef={ReferenceEquals(previous, current)} equals={Equals(previous, current)}";
        }

        if (current is not null)
        {
            LastContentByKey[key] = current;
        }

        return text;
    }

    private static void Count(string key, string detail)
    {
        EventCounts.TryGetValue(key, out var n);
        EventCounts[key] = n + 1;
        Record("evt", $"{key}#{n + 1} {detail}");
    }

    /// <summary>
    /// 从锚点往上找到页面根，再往下扫整棵树：数 Frame、数占位块、报每只 Frame 的内容。
    /// </summary>
    /// <remarks>
    /// 占位块的判据（<c>Border { Tag == "reactor:build-failure" }</c>）与库里
    /// <c>Reconciler.IsBuildFailure</c> 逐字同形——那边是 <c>private</c>，量具不能靠它，
    /// 只能把判据复制一份；正因如此这一行读到的"占位块数"是对库内那条标记的现读，
    /// 不是页面上的字。阶段 1 起应当恒为 <b>2</b>（④ 与 ⑥ 各一块），
    /// 而③ 那发拒绝<b>不该</b>产生第三块——它走的是回调。
    /// <para>
    /// <b>每只 Frame 都带上名字</b>，因为第二轮在这里读错过：树里是 <c>frames=5</c>，
    /// 而判据钉的是"我们声明的四只"，多出来那只没名字就没法解释。
    /// 现读的答案是 <c>ReactorHost.Root</c>——宿主自己的根 Frame
    /// （<c>Hosting/ReactorHost.cs:98-102</c> 造的，注释里写了为什么根必须是 Frame：
    /// 既要当 Control 让 Mica 能用，模板又要真渲染 Background 让亚克力可见；
    /// 应用侧 <c>Window.Current.Content = host.Root</c>）。它的 <c>Content</c> 就是壳的 NavigationView。
    /// 现在这里把 <c>Window.Current.Content</c> 的实例号也读一遍并登记成 <c>host-root-frame</c>，
    /// "多出来那只是谁的"就变成一条可比对的现读，而不是注释里的推断。
    /// </para>
    /// <para>
    /// <c>chain=</c> 那一列是从锚点往上到根的祖先链：第二轮这里读出 <c>root=ScrollViewer…</c>
    /// 却说不清它是谁家的（往上走到 <c>VisualTreeHelper.GetParent</c> 返回 null 就停了），
    /// 而"根是谁"直接决定"树里该有几只 Frame"。祖先链原样落盘，人眼一看就知道扫到了哪一层。
    /// </para>
    /// </remarks>
    private static string SummarizeTree(DependencyObject anchor)
    {
        // 宿主根 Frame：先登记再扫树，好让下面那只多出来的 Frame 认得出自己的名字。
        if (Windows.UI.Xaml.Window.Current?.Content is WuControls.Frame hostFrame)
        {
            FrameNameById[Id(hostFrame)] = "host-root-frame";
        }

        var root = anchor;
        while (root is not null and not WuControls.Page && ParentOf(root) is { } parent)
        {
            root = parent;
        }

        var frames = new List<WuControls.Frame>();
        var placeholders = 0;
        var nodes = 0;
        Walk(root ?? anchor, frames, ref placeholders, ref nodes);

        // 名字先算成局部变量再拼：把三元表达式直接写进插值里会撞 CS8361
        // （内插已用 ':' 结尾，条件表达式里的 ':' 被当成格式说明符的分隔）。
        var frameText = string.Join(" | ", frames.Select(f =>
        {
            var id = Id(f);
            var name = FrameNameById.TryGetValue(id, out var nm) ? nm : "未命名";
            return $"Frame{id} name={name} content={ContentText(f, id)} "
                + $"canGoBack={f.CanGoBack} back={f.BackStackDepth}";
        }));

        return $"root={Describe(root)} chain={ChainOf(anchor)} nodes={nodes} frames={frames.Count} "
            + $"placeholders={placeholders} :: {frameText}";
    }

    /// <summary>锚点往上的祖先链（最多 24 跳，够到窗口根；类型名 + 实例号原样落盘）。</summary>
    private static string ChainOf(DependencyObject anchor)
    {
        var chain = new List<string>();
        var node = anchor;
        for (var hop = 0; node is not null && hop < 24; hop++)
        {
            chain.Add(Describe(node));
            node = ParentOf(node);
        }

        return string.Join(">", chain);
    }

    private static DependencyObject? ParentOf(DependencyObject node)
    {
        try
        {
            return VisualTreeHelper.GetParent(node);
        }
        catch
        {
            return null;
        }
    }

    private static void Walk(DependencyObject? node, List<WuControls.Frame> frames, ref int placeholders, ref int nodes)
    {
        if (node is null || nodes > 4000)
        {
            return;
        }

        nodes++;

        if (node is WuControls.Frame frame)
        {
            // 强引用钉住扫到的每只 Frame：上面那段"C 列可能被回收"的毛病对帧实例同样成立，
            // 而这里钉住之后，同一棵活树里读到的号才不会被回收节奏改出假变化。
            RootedFrames.Add(frame);
            frames.Add(frame);
        }
        else if (node is WuControls.Border border && border.Tag is string tag
                 && tag == "reactor:build-failure")
        {
            placeholders++;
        }

        var count = VisualTreeHelper.GetChildrenCount(node);
        for (var i = 0; i < count; i++)
        {
            Walk(VisualTreeHelper.GetChild(node, i), frames, ref placeholders, ref nodes);
        }
    }

    private static string Id(object? value) =>
        value is null ? "null" : "0x" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value).ToString("X8");

    private static string Name(Type? type) => type?.Name ?? "(null)";

    private static string Describe(object? content) =>
        content is null ? "(null)" : content.GetType().Name + Id(content);

    private static string OneLine(string text) =>
        text.Replace('\r', ' ').Replace('\n', ' ');

    private static void Record(string kind, string detail)
    {
        try
        {
            var line = "{\"t\":\"" + DateTime.Now.ToString("HH:mm:ss.fff") + "\""
                       + ",\"seq\":" + (++_eventSeq)
                       + ",\"evt\":\"" + kind + "\""
                       + ",\"detail\":\"" + OneLine(detail).Replace("\"", "'") + "\""
                       + "}";
            File.AppendAllText(EvidencePath, line + Environment.NewLine);
        }
        catch
        {
            // 取证写不进去就不要影响页面本身。
        }
    }
}

/// <summary>
/// 纯 C# 声明、<b>没有</b> .xaml 的页面：闸门应当拒掉一切指向它的导航。
/// </summary>
/// <remarks>
/// 与 <c>FrameNavProbePage</c> 里那个同类的用途不同——那边是<b>真导航</b>它、用进程的死亡
/// 取证（实测 F1）；这一页只交类型、绝不调 <c>Frame.Navigate</c>，要证的是
/// "闸门拦在前面所以根本走不到那一发"。所以这一页跑完，进程必须还活着。
/// <para>
/// <c>partial</c> 只为压掉 <c>CsWinRT1028</c>（"实现了 WinRT 接口但没标 partial，
/// 过 ABI 时 trimming/AOT 会出问题"）。这里它<b>只作为类型令牌被交进闸门</b>，
/// 既不会实例化也不会导航，过不过 ABI 与本证无关；但警告留着会把"这一族构建干净"
/// 这条判据弄脏，而 <c>partial</c> 本身不改任何运行期形状（工程里一个 <c>.xaml</c> 都没有，
/// 没有另一半可生成）。
/// </para>
/// </remarks>
internal sealed partial class FrameInteropManagedOnlyPage : WuControls.Page
{
}
