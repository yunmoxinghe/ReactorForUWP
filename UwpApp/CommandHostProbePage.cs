// 命令宿主真机量具（W3.4 那一族的<b>第四档</b>验收）
//
// 【这一页已经跑绿了（2026-10-22，diag-command-host.ps1 的 19 条红线全过、退出码 0）】
// 两条前提都成立：① 快捷键挂在裸 Grid 上、焦点在子树里，UWP 真把 Invoked 交回来；
// ② 焦点不在宿主里就不置 Handled，链上下一位确实拿得到（步 3/7）。
// 顺手量出一条不属于本族的库缺陷：通用 fluent 快捷键路径原先不置 <c>e.Handled</c>，
// 而 UWP 在没人置的时候把同一条组合键往<b>同一只</b>原生 KeyboardAccelerator 派发<b>两遍</b>
// （一发 Ctrl+S ⇒ 回调跑两遍）。归因靠的就是下面 <see cref="AttachAccelProbe"/> 那一发探针，
// 全部读数与修法见 api-gap.md §25.6.2/§25.6.3。
//
// 【这一页当初存在的理由】api-gap.md §25.6 曾经白纸黑字记着：CommandHost 这一族只有三档证据
// （名字对上 / 调用点编得过 / 文本哨兵钉住形状与次序），<b>没有一条"平台真的动了"</b>。
// 三档全绿的代价是§24 那一轮已经付过一次的真金白银：那条 "首帧拿不到窗口" 的错
// 静态面全绿、真机一跑就红（见 §23）。这一族的风险同型且更硬——它整个设计建立在两条
// 只能由平台回答的前提上：
//   ① <b>快捷键挂在一只 Grid 上、焦点在它的子树里，UWP 会把 Invoked 交回来。</b>
//      官方在 WinUI 3 上是这么跑的（CompositeLifecycle.cs:971-986 整段就靠这条），
//      但 UWP 的 KeyboardAcceleratorManager 到底只认 Control 还是认任意 UIElement、
//      到底走不走祖先链，源码与 winmd 都答不了。这条若不成立，本 handler 就是死代码，
//      得改投 ScopeOwner 或焦点控件那条路——<b>是改实现的决定，不是记账的决定</b>。
//   ② <b>"焦点不在宿主里就不置 Handled"这半截语义在 UWP 上有效果。</b>
//      这一条是官方注释专门写下来的（不咽事件、让链上别处处理），我们照抄；
//      但"链"这件事是平台决定的：UWP 会不会把同一条组合键端给多个宿主、
//      Handled 能不能截断它，都只能在真机上读。
//
// 【与 handlers 那三档哨兵的分工】CommandHostContractTests 钉的是"次序与判据没写歪"
// （作用域判定 → Handled → IsEnabled 那道闸门顺序、复用分支只换槽、卸载真解绑）。
// 它钉不住的是"平台按不按这个次序把事件交给我们"。这一页量的是后者。
//
// 【七个阶段各证一件事，顺序固定】见 <see cref="Steps"/>：
//   1 焦点在内层 A（命令启用）   ⇒ 内层执行，外层与兄弟与兜底都不执行（前提①的正面凭证）
//   2 焦点在内层 B（命令禁用）   ⇒ <b>谁都不执行</b>：禁用仍咽掉（官方 :983-984 的次序）
//   3 焦点在外层专属区           ⇒ 只有外层执行；内层判据不成立且<b>不咽</b>
//   4 焦点在所有宿主之外         ⇒ 四个宿主都不执行、<b>根上那条兜底快捷键执行</b>
//      （这条是本量具的<b>控制组</b>：它证明"键真被投进来了、路由到根也没人截"，
//       于是阶段 1-3 里"兜底没执行"才能读成"被咽掉了"而不是"压根没送到"）
//   5 焦点回内层 A，命令换新闭包（快捷键定义不变）⇒ 执行 v2，且<b>原生对象实例号不变</b>
//      ——这条量的是<b>我们自己那一处偏离</b>（官方 clear+re-add，我们换槽），必须真机验
//   6 焦点仍在 A，快捷键换成 Ctrl+T          ⇒ Ctrl+T 执行 v3，且<b>实例号换新</b>（走重建分支）
//   7 焦点仍在 A，投 Ctrl+S                  ⇒ A 已经不声明这一弦了，链上下一位（外层）拿到
//      （这条与阶段 1 对照才能把"Handled 截断链"与"平台只问最近一条"这两种机理解到
//       同一个观测上——见下面【机理不可分】那一段）
//
// 【机理不可分，这条要诚实写着】从应用侧能观测的只有"哪些回调跑了、跑了几次"。
// "焦点在内层 B 时外层没执行"有两种机理：(a) 平台沿祖先链逐条端上、B 置了 Handled 截断；
// (b) 平台只端最近那一条，压根没问外层。两者在<b>所有可达配置下观测同形</b>
// （要让二者分开，需要"最近的那条被端上但自己判焦外拒收"，而"判焦外"与"焦点在它的子树里"
// 互斥——除非在 handler 里加观测点，那是为量具改库，不做）。
// 本族的契约是<b>结果</b>：恰好一条执行 / 禁用不执行但仍咽 / 焦外不抢。
// 机理那半截留给脚本红线把"能分的部分"分干净：控制组（阶段 4）与重建组（阶段 7）
// 一起把"键确实路由到了根"钉住，于是阶段 1-3 的"兜底=0"是<b>咽</b>出来的结论，不是<b>没送到</b>。
//
// 【取证纪律】与前两量具同一条：每件事先落 begin、做完落 result，
// <c>File.AppendAllText</c> 每次开合句柄。本族<b>不许崩</b>（不涉及导航），
// 所以"跑完七步且进程还在"本身就是主判据（红线 R1）。
//
// 【焦点与按键为什么必须两头配合】焦点由应用侧的 <c>FocusToken</c> 推（声明式，
// 值变了就请求一次焦点；库里的边沿表在 <c>Internal/InputApplier.cs:395-421</c>），
// 按键只能从外面投（SendInput）。于是两边握手：页面写 <c>ch-request.json</c>（第几步、
// 要投哪一弦），脚本投完键写 <c>ch-reply.json</c>，页面认到同号回包后再等两拍落账。
// 握手而不是固定 sleep：脚本快慢随机器负载变，写死等待时间会把"键还没投进来"读成
// "咽掉了"——那正是本量具最怕的假阴性。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;
using Windows.System;
using Windows.UI.Xaml;
using WuControls = Windows.UI.Xaml.Controls;
using WuInput = Windows.UI.Xaml.Input;
using WuMedia = Windows.UI.Xaml.Media;

namespace UwpApp;

/// <summary>
/// 命令宿主探针：两（三）层嵌套的 <see cref="CommandHostElement"/> + 一条根上的兜底快捷键，
/// 焦点在内层里/外层里/宿主外三档来回切，外部投 Ctrl+S 与 Ctrl+T，读"谁执行了几次"。
/// </summary>
/// <remarks>
/// <b>树形与它各自量谁</b>（缩进即嵌套）：
/// <list type="bullet">
/// <item><description>根 StackPanel：兜底 canary（Ctrl+S / Ctrl+T 各一条）。它是<b>所有</b>焦点候选的祖先，
/// 所以"这条弦有没有被咽掉"看它。</description></item>
/// <item><description>外层宿主：Ctrl+S → <c>outer</c>。</description></item>
/// <item><description>内层 A：Ctrl+S（第 6 步起改 Ctrl+T）→ <c>innerA_v1/v2/v3</c>。</description></item>
/// <item><description>内层 B：<c>CanExecute=false</c> 的 Ctrl+S → <c>innerB_disabled</c>（<b>一次都不该响</b>）。</description></item>
/// <item><description>兄弟宿主：与外层<b>并列</b>、不在任何焦点候选的祖先链上（除了根）。Ctrl+S → <c>sibling</c>。
/// 它用来读"平台会不会把不在焦点祖先链上的宿主也端上桌"：若它响了，说明 UWP 的作用域比我们宽，
/// 那我们那句手写 <c>IsFocusInside</c> 就是<b>承重</b>的；它恒为 0 则说明"要么没端上来、要么端上来被正确拒了"
/// ——这两种从应用侧不可分，但对结果没有影响。</description></item>
/// <item><description>宿主外那只按钮：阶段 4 的焦点落点。</description></item>
/// </list>
/// <para>
/// <b>页面上的字与文件里的数是同一份</b>：<c>_status</c> 每步更新，真人坐在这页上能看到
/// 同一条进度；脚本读的是 ndjson。
/// </para>
/// <para>
/// <b>宿主 Grid 的实例号是现读来的，不是猜的</b>：每个宿子里放一只标记 TextBlock，
/// <c>.Set</c> 每帧把它交给 <see cref="Mark"/>，由它沿视觉树往上找第一只 <see cref="WuControls.Grid"/>
/// ——那只就是 handler 里 <c>new Grid()</c> 建的宿主（宿主的直接子级是 StackPanel，中间不会隔进别的 Grid）。
/// 拿到本体之后，"快捷键复用还是重建"这一族最硬的那条判据（第 5 步换槽不换对象、第 6 步换对象）
/// 就有了可比对的实例号，而不是只能靠回调次数反推。
/// <see cref="Mark"/> 里把 Grid 强引用存住：托管壳被回收会让实例号变出假变化，
/// 这条教训来自 <c>FrameInteropLabPage</c> 第二轮的现读（它把同一个毛病写进了自己的注释）。
/// </para>
/// </remarks>
public sealed class CommandHostProbePage : Component
{
    /// <summary>取证文件：<c>LocalState\command-host.ndjson</c>。</summary>
    private static string EvidencePath => Path.Combine(
        Windows.Storage.ApplicationData.Current.LocalFolder.Path, "command-host.ndjson");

    /// <summary>自动驾驶开关：存在就跑完 <see cref="Steps"/>，脚本收工前删掉。</summary>
    private static string SwitchPath => Path.Combine(
        Windows.Storage.ApplicationData.Current.LocalFolder.Path, "command-host-autopilot.txt");

    /// <summary>握手：页面写这一条问"该投键了"。</summary>
    private static string RequestPath => Path.Combine(
        Windows.Storage.ApplicationData.Current.LocalFolder.Path, "ch-request.json");

    /// <summary>握手：脚本投完键写这一条答"投了"。</summary>
    private static string ReplyPath => Path.Combine(
        Windows.Storage.ApplicationData.Current.LocalFolder.Path, "ch-reply.json");

    /// <summary>
    /// 七个阶段：焦点落点 + 要投的那一弦 + 期望。顺序与脚本红线绑死，改动要同步改脚本。
    /// </summary>
    private static readonly (string Focus, string Key, string Expect)[] Steps =
    {
        ("a_box", "ctrl+s", "innerA_v1=1 且 outer/sibling/canary 全 0"),
        ("b_box", "ctrl+s", "四条全 0（禁用不执行，但这一发被咽掉）"),
        ("outer_box", "ctrl+s", "outer=1 且内层两条 0、canary=0"),
        ("outside_button", "ctrl+s", "canary=1 且四条宿主读数全 0（控制组）"),
        ("a_box", "ctrl+s", "innerA_v2=1、v1 不再增长、宿主 A 的快捷键实例号不变"),
        ("a_box", "ctrl+t", "innerA_v3=1、宿主 A 的实例号换新（走重建分支）"),
        ("a_box", "ctrl+s", "outer=1（A 已不声明这一弦 ⇒ 链上下一位拿到）"),
    };

    // ── 阶段游标与握手状态（全部 static：与另两量具同一类做法，页进出多次也只跑一轮）──

    private static int _step = -1;
    private static int _phase;
    private static int _ticks;
    private static int _eventSeq;
    private static bool _started;
    private static DispatcherTimer? _timer;
    private static Action? Bump;
    private static string _status = "准备中…";

    /// <summary>阶段内计数快照：写请求之前取一次，收尾那行只报<b>增量</b>（免得脚本自己累加）。</summary>
    private static Dictionary<string, int> _baseline = new(StringComparer.Ordinal);

    // 相位：0 = 推焦点，1 = 等焦点落位，2 = 写握手请求，3 = 等回包，4 = 等回调落账，5 = 收尾记数。
    private const int PhaseApplyFocus = 0;
    private const int PhaseWaitFocus = 1;
    private const int PhaseWriteRequest = 2;
    private const int PhaseWaitReply = 3;
    private const int PhaseSettle = 4;
    private const int PhaseRecordResult = 5;

    /// <summary>每一步"投完之后"给回调的等待拍数（一拍 250ms）。</summary>
    private const int SettleTicks = 2;

    /// <summary>焦点等待上限：超过就照样往下投（读的是现实，不是我们的期望）。</summary>
    private const int FocusWaitTicks = 12;

    /// <summary>回包等待上限（约 15 秒）：脚本没答就记 timeout，但<b>不</b>停整轮。</summary>
    private const int ReplyWaitTicks = 60;

    // ── 记账 ────────────────────────────────────────────────────

    /// <summary>每条命令的执行次数（回调只认名字，不认闭包）。</summary>
    private static readonly Dictionary<string, int> Hits = new(StringComparer.Ordinal);

    /// <summary>焦点候选：名字 → 现读到的原生控件（由 <c>.Set</c> 每帧交出来）。</summary>
    private static readonly Dictionary<string, WuControls.Control> FocusTargets = new(StringComparer.Ordinal);

    /// <summary>宿主名字 → 现读到的宿主 Grid 本体（见类注释里那段"实例号是现读来的"）。</summary>
    private static readonly Dictionary<string, WuControls.Grid> HostGrids = new(StringComparer.Ordinal);

    /// <summary>宿主 Grid 本体另存一份强引用：不许托管壳被回收后把实例号读出假变化。</summary>
    private static readonly List<WuControls.Grid> RootedHosts = new();

    private static int Count(string name)
    {
        Hits.TryGetValue(name, out var n);
        return n;
    }

    /// <summary>命令执行时落这一行——它是本量具的主读数。</summary>
    private static void Hit(string name)
    {
        Hits.TryGetValue(name, out var n);
        Hits[name] = n + 1;
        var index = Math.Clamp(_step, 0, Steps.Length - 1);
        Record("invoke",
            $"step={index + 1} name={name} total={n + 1} key={Steps[index].Key} phase={_phase}");
    }

    /// <summary>把标记控件沿视觉树往上第一只 Grid 认成它的宿主，登记下来。</summary>
    private static void Mark(string hostName, DependencyObject inside)
    {
        var node = inside;
        for (var hop = 0; hop < 12 && node is not null; hop++)
        {
            if (node is WuControls.Grid grid)
            {
                // 只在第一次与"换了一只"时落行：每帧都落会把日志淹掉，
                // 而"换没换"本身就是这条判据要看的那件事。
                if (!HostGrids.TryGetValue(hostName, out var known) || !ReferenceEquals(known, grid))
                {
                    HostGrids[hostName] = grid;
                    RootedHosts.Add(grid);
                    _hostNotYetOnTree.Remove(hostName);
                    Record("host_grid", $"{hostName} 现读到宿主 Grid 实例={Id(grid)} 深度={hop}");
                }

                return;
            }

            node = ParentOf(node);
        }

        // 【首发帧"找不到 Grid"是常态，不是异常】`.Set` 回调跑在那一帧的<b>挂载之前</b>，
        // 视觉树里还没有这一坨，往上自然走不到 Grid。实测就是这一形状：四个名字在第 1 步之前
        // 全部现读到了 Grid。所以这里<b>不</b>落异常行，只登记"还欠着"，
        // 由第 1 步开头那次检查决定要不要报——报了才真的是"标记放错了位置"。
        _hostNotYetOnTree.Add(hostName);
    }

    private static readonly HashSet<string> _hostNotYetOnTree = new(StringComparer.Ordinal);

    // ── 界面 ────────────────────────────────────────────────────

    public override Element Render()
    {
        // 与 FrameInteropLabPage 同一档 force-update：阶段游标是静态字段，
        // reconciler 不会因为静态变量变了就重渲染，得有人把"数据变了"报给协调器。
        var (_, bump) = UseReducer(0);
        Bump = () => bump(v => v + 1);

        var step = Math.Clamp(_step, 0, Steps.Length - 1);

        // 焦点令牌：只给"本步及以前被点过名"的候选一个递增的值，其余一律不带这个修饰符。
        // 不能给所有候选都写 FocusToken(0)：InputApplier 那边"表里没记录就算边沿"
        // （Internal/InputApplier.cs:395-396），首帧会把四只控件一起抢去聚焦，
        // 焦点归谁就变成 patch 顺序的函数而不是我们的选择。
        var innerA = CommandHost(
            new[] { InnerACommand(step) },
            VStack(6,
                TextBlock("内层宿主 A（Ctrl+S；第 6 步起改 Ctrl+T）")
                    .Set(tb => Mark("hostA", tb)),
                TextBox(placeholderText: "焦点候选 A")
                    .Set(c => FocusTargets["a_box"] = c)
                    .WithToken(TokenFor("a_box", step))));

        var innerB = CommandHost(
            new[] { new Command
            {
                Accelerator = CtrlS,
                CanExecute = false,
                Execute = () => Hit("innerB_disabled"),
            } },
            VStack(6,
                TextBlock("内层宿主 B（Ctrl+S 但命令禁用）")
                    .Set(tb => Mark("hostB", tb)),
                TextBox(placeholderText: "焦点候选 B")
                    .Set(c => FocusTargets["b_box"] = c)
                    .WithToken(TokenFor("b_box", step))));

        var outer = CommandHost(
            new[] { new Command { Accelerator = CtrlS, Execute = () => Hit("outer") } },
            VStack(6,
                TextBlock("外层宿主（Ctrl+S）").Set(tb => Mark("hostOuter", tb)),
                TextBox(placeholderText: "只在外层里的焦点候选")
                    .Set(c => FocusTargets["outer_box"] = c)
                    .WithToken(TokenFor("outer_box", step)),
                innerA,
                innerB));

        // 兄弟宿主：不在上面任何候选的祖先链上，用来读"平台的作用域到底比判据宽还是窄"。
        var sibling = CommandHost(
            new[] { new Command { Accelerator = CtrlS, Execute = () => Hit("sibling") } },
            VStack(6,
                TextBlock("兄弟宿主（与外层并列，Ctrl+S）").Set(tb => Mark("hostSibling", tb)),
                TextBox(placeholderText: "这一只从不聚焦")
                    .Set(c => FocusTargets["sibling_box"] = c)));

        var outside = Button("焦点候选：宿主之外")
            .Set(b => FocusTargets["outside_button"] = b)
            .WithToken(TokenFor("outside_button", step));

        var tree = VStack(8,
                TextBlock($"命令宿主探针（W3.4 第四档）· 步 {step + 1}/{Steps.Length}：{_status}"),
                TextBlock($"当前步要证：{(step < Steps.Length ? Steps[step].Expect : "-")}"),
                outer,
                sibling,
                outside)
            // 根面板本体留着现读：第 4 步那一发 Ctrl+S 让 canary 响了<b>两次</b>，
            // 两种解释在这里分岔——原生集合里真有两份（重渲染重复添加），
            // 或一份但托管回调订阅了两次（订阅没认领）。前者 n=2、后者 n=1 而回调响两次。
            .Set(p => RootPanel = p)
            // 兜底 canary 挂在根上：它是所有候选的祖先，"这条弦被咽没咽"看它响不响。
            .KeyboardAccelerator(VirtualKey.S, VirtualKeyModifiers.Control, () => Hit("canary"))
            .KeyboardAccelerator(VirtualKey.T, VirtualKeyModifiers.Control, () => Hit("canaryT"));

        StartAutopilotIfArmed();

        return tree;
    }

    /// <summary>根面板本体（<c>.Set</c> 每帧交出来），用于现读根上那组快捷键。</summary>
    private static WuControls.Panel? RootPanel;

    /// <summary>根上那组快捷键的现读：份数 + 每份的实例号与定义（调用方贴成 <c>rootAcc={…}</c>）。</summary>
    private static string RootAccSummary()
    {
        var panel = RootPanel;
        if (panel is null)
        {
            return "(还没现读到面板)";
        }

        var accs = panel.KeyboardAccelerators;
        var list = string.Join(",", accs.Select(a => Id(a) + ":" + a.Key + "+" + a.Modifiers));
        return $"grid={Id(panel)} n={accs.Count} acc=[{list}] placement={panel.KeyboardAcceleratorPlacementMode}";
    }

    /// <summary>Ctrl+S 这一弦（整轮只用两个定义，免得"换定义"那一发说不清换了什么）。</summary>
    private static readonly KeyboardAcceleratorData CtrlS =
        new(VirtualKey.S, VirtualKeyModifiers.Control);

    /// <summary>Ctrl+T 这一弦（第 6 步起给内层 A 用）。</summary>
    private static readonly KeyboardAcceleratorData CtrlT =
        new(VirtualKey.T, VirtualKeyModifiers.Control);

    /// <summary>
    /// 内层 A 那发命令随步数换三次，<b>换的东西各不相同</b>，这正是三条分支的靶子：
    /// 第 0-3 步与第 4 步之间只换 <c>Execute</c> 闭包（快捷键定义不变 ⇒ 走复用换槽那条分支），
    /// 第 4 步与第 5 步之间换 <c>Accelerator</c>（定义变 ⇒ 走拆了重建那条分支）。
    /// </summary>
    private static Command InnerACommand(int step) => step switch
    {
        <= 3 => new Command { Accelerator = CtrlS, Execute = () => Hit("innerA_v1") },
        4 => new Command { Accelerator = CtrlS, Execute = () => Hit("innerA_v2") },
        _ => new Command { Accelerator = CtrlT, Execute = () => Hit("innerA_v3") },
    };

    /// <summary>
    /// 某个焦点候选到这一步为止被点过几次名——就是它的 <c>FocusToken</c>。
    /// </summary>
    /// <remarks>
    /// 单调递增是刻意的：令牌值变＝"再要一次焦点"，值不变＝"这帧别抢"。
    /// 用"被点名次数"而不是"步号"当值，才不会让没被点名的候选跟着变号。
    /// 返回 0 表示"从没点名"，调用侧据此<b>不挂</b>这个修饰符（见 <see cref="Render"/> 里那段注释）。
    /// </remarks>
    private static int TokenFor(string target, int step)
    {
        var n = 0;
        for (var i = 0; i <= step && i < Steps.Length; i++)
        {
            if (string.Equals(Steps[i].Focus, target, StringComparison.Ordinal))
            {
                n++;
            }
        }

        return n;
    }

    // ── 自动驾驶：握手式步进 ─────────────────────────────────────

    private static void StartAutopilotIfArmed()
    {
        if (_started || !File.Exists(SwitchPath))
        {
            return;
        }

        _started = true;
        _step = 0;
        _phase = PhaseApplyFocus;

        // 上轮残留的握手文件一律先清掉：留着就会互相认错包。
        TryDelete(RequestPath);
        TryDelete(ReplyPath);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => Step();
        _timer.Start();
        Record("autopilot_begin",
            $"steps={Steps.Length}；握手=request/reply 两个 json；焦点走 FocusToken，按键由脚本 SendInput 投");
    }

    /// <summary>
    /// 应用激活<b>自己</b>那只窗口：<c>CoreWindow.GetForCurrentThread().Activate()</c>。
    /// </summary>
    /// <remarks>
    /// 本量具的按键由脚本从外面 <c>SendInput</c> 投进来，而按键只落进<b>前台</b>窗口，
    /// 所以每一步之前必须先把窗口弄到前台。脚本那边用
    /// <c>ShowWindow + SetForegroundWindow + AttachThreadInput</c> 抢，实测会被系统的前台锁
    /// 挡回去（本机另一个 UWP 在前台时，连抢 4 秒都没抢到，那五发的回执就是
    /// <c>foreground=false、sendInput=0</c>）。应用激活自己的窗口不受那条限制，
    /// 也不碰任何别人的窗口——所以这一发放在每一步开头，与脚本的重试互为第二道。
    /// <b>它不是判据</b>，只是将具的接线补全：投没投进来仍以脚本回包那两列为准。
    /// </remarks>
    private static bool ActivateOwnWindow()
    {
        try
        {
            var window = Windows.UI.Core.CoreWindow.GetForCurrentThread();
            if (window is null)
            {
                return false;
            }

            window.Activate();
            return true;
        }
        catch
        {
            // 激活失败不许把整轮带崩：回包里那一列会自己说"没投进来"。
            return false;
        }
    }

    /// <summary>已经挂上探针的那只原生快捷键对象（只挂一次，免得探针自己变成重复订阅的来源）。</summary>
    private static WuInput.KeyboardAccelerator? _probedAccel;

    /// <summary>
    /// 【R16 那条红线的决定性实验】根上那条兜底 Ctrl+S 响了两回，候选只剩两种，
    /// 而这两种在别处的读数<b>一模一样</b>，只能靠这一发分开：
    ///   ① 库里托管订阅挂重了（<c>InputApplier</c> 那条路径把同一段代码 <c>+=</c> 了两遍）；
    ///   ② 平台把同一条组合键派发两遍（UWP 的派发器在<b>没人置 <c>e.Handled = true</c></b>
    ///      时不截断，于是根上那只对象的 <c>Invoked</c> 被叫两次）。
    /// 做法：在<b>同一只</b>原生对象上，绕开库那条路径，只加<b>一条</b>由本页直接写的回调。
    /// 判据：<c>accel_probe</c> 响 2 次 ⇒ 平台双派发（②成立，通用快捷键路径该补
    /// <c>e.Handled = true</c>，与官方 <c>CompositeLifecycle.cs:983</c> 同形）；
    /// 它响 1 次而 <c>canary</c> 响 2 次 ⇒ 库内重复订阅（①成立，修 <c>InputApplier</c>）。
    /// 顺带读 <c>e.Handled</c>：兜底那条走的是通用路径，官方在 CommandHost 里置 Handled、
    /// 通用路径不置——这一列就是那条差别的现场读数。
    /// </summary>
    private static void AttachAccelProbe()
    {
        var panel = RootPanel;

        // 只挂一次：挂第二遍的话，探针自己就成了重复订阅的来源，这条实验白做。
        if (panel is null || _probedAccel is not null)
        {
            return;
        }

        foreach (var accelerator in panel.KeyboardAccelerators)
        {
            if (accelerator.Key != VirtualKey.S || accelerator.Modifiers != VirtualKeyModifiers.Control)
            {
                continue;
            }

            accelerator.Invoked += (_, e) =>
                Record("accel_probe", $"acc={Id(accelerator)} handled={e.Handled}");
            _probedAccel = accelerator;
            Record("accel_probe_attached",
                $"acc={Id(accelerator)} 在这只原生对象上加了第二条托管回调（不经库那条路径）");
            return;
        }

        Record("accel_probe_missing", "根面板的 KeyboardAccelerators 里没有 Ctrl+S 那只 ⇒ 实验没接上");
    }

    private static void Step()
    {
        if (_step >= Steps.Length)
        {
            _timer?.Stop();

            // 【"还欠着"的账在收尾这一发才结】`Mark` 跑在挂载之前，所以"这一帧找不到 Grid"
            // 是常态（实测四只宿主在第 1 步的 step_begin 之后才全部现读到）。放在第 1 步开头
            // 会自己造一条假异常，放在这里才是真判据：整轮跑完还欠着的，才是标记放错了位置。
            foreach (var pending in _hostNotYetOnTree)
            {
                Record("host_grid_missing", $"{pending} 整轮跑完仍没现读到宿主 Grid ⇒ 标记放错了位置，量具自己有问题");
            }

            Record("probe_done",
                $"steps={Steps.Length}；hits={Snapshot(Hits)}；hosts={HostSummary()}；"
                + $"rootAcc={RootAccSummary()}；"
                + "focusArms=" + FocusArms());
            return;
        }

        var (focus, key, expect) = Steps[_step];

        switch (_phase)
        {
            case PhaseApplyFocus:
                // 每步开头自己激活自己那只窗口：脚本从外面 SetForegroundWindow 会被系统的
                // 前台锁挡回去（实测：别的 UWP 在前台时连抢 4 秒都抢不到，五发键因此没投进来），
                // 而 <c>CoreWindow.Activate()</c> 是应用激活<b>自己</b>窗口的正当 API，
                // 不受那条限制、也不碰别人的窗口。脚本那边的重试留着当第二道，两道理应都成立。
                var activated = ActivateOwnWindow();
                AttachAccelProbe();
                Record("step_begin",
                    $"step={_step + 1} focus={focus} key={key} expect={expect} "
                    + $"自激活={(activated ? "true" : "false")} hits_before={Snapshot(Hits)}");
                _baseline = new Dictionary<string, int>(Hits, StringComparer.Ordinal);
                _ticks = 0;
                _status = $"第 {_step + 1} 步：把焦点送到 {focus}";
                Bump?.Invoke();
                _phase = PhaseWaitFocus;
                break;

            case PhaseWaitFocus:
                var actual = ReadFocusName();
                if (actual == focus || ++_ticks >= FocusWaitTicks)
                {
                    Record("focus",
                        $"step={_step + 1} target={focus} actual={actual ?? "(null)"} "
                        + $"ticks={_ticks} match={(actual == focus ? "true" : "false")} "
                        + $"arms=[{FocusArms()}] chain={ChainOfCurrentFocus()} hosts={HostSummary()}");
                    if (actual != focus)
                    {
                        Record("focus_miss",
                            $"step={_step + 1} 焦点没落到 {focus}：这一步的所有结论前提不成立，红线 R12 会红");
                    }

                    _phase = PhaseWriteRequest;
                }

                break;

            case PhaseWriteRequest:
                WriteRequest(_step + 1, focus, key);
                _ticks = 0;
                _phase = PhaseWaitReply;
                break;

            case PhaseWaitReply:
                var reply = ReadReplyStep();
                if (reply == _step + 1)
                {
                    Record("reply", $"step={_step + 1} 回包已到 ticks={_ticks} reply={_lastReply}");
                    _ticks = 0;
                    _phase = PhaseSettle;
                }
                else if (++_ticks >= ReplyWaitTicks)
                {
                    Record("reply_timeout",
                        $"step={_step + 1} 等回包超时 ticks={_ticks}：这一键压根没投进来，本步结论作废（红线 R1 会红）");
                    _ticks = 0;
                    _phase = PhaseRecordResult;
                }

                break;

            case PhaseSettle:
                // 回包只代表"SendInput 返回了"，回调要等 UI 线程把那条键消息处理完才落账。
                // 这里让出两拍，落账行与 invoke 行的 seq 先后就能在文件里自己排好。
                if (++_ticks >= SettleTicks)
                {
                    _ticks = 0;
                    _phase = PhaseRecordResult;
                }

                break;

            default:
                Record("step_result",
                    $"step={_step + 1} key={key} focus_actual={ReadFocusName() ?? "(null)"} "
                    + $"delta={Delta(_baseline, Hits)} hits={Snapshot(Hits)} "
                    + $"reply={_lastReply} hosts={HostSummary()} rootAcc={RootAccSummary()}");
                _status = $"第 {_step + 1} 步已记";
                _step++;
                _phase = PhaseApplyFocus;
                break;
        }
    }

    /// <summary>写握手请求：只留"第几步、投哪一弦"，脚本照这一条投键并同号回包。</summary>
    private static void WriteRequest(int step, string focus, string key)
    {
        var json = "{\"step\":" + step + ",\"focus\":\"" + focus + "\",\"key\":\"" + key + "\"}";
        try
        {
            File.WriteAllText(RequestPath, json);
            Record("request", $"step={step} key={key} 已写 ch-request.json");
        }
        catch (Exception ex)
        {
            Record("request_failed", ex.GetType().Name + " " + OneLine(ex.Message));
        }
    }

    /// <summary>读回包里的步号；读不到/解析不了/写一半都算"还没有回包"。</summary>
    private static int ReadReplyStep()
    {
        try
        {
            if (!File.Exists(ReplyPath))
            {
                return -1;
            }

            var text = File.ReadAllText(ReplyPath);
            var marker = "\"step\":";
            var at = text.IndexOf(marker, StringComparison.Ordinal);
            if (at < 0)
            {
                return -1;
            }

            var start = at + marker.Length;
            var digits = 0;
            while (start + digits < text.Length && char.IsDigit(text[start + digits]))
            {
                digits++;
            }

            if (digits <= 0)
            {
                return -1;
            }

            // 回包原文留着：脚本在里面报了"投键前窗口是不是前台、SendInput 返回了几条"，
            // 那一列是本量具唯一能区分"键没投进来"与"投了但没人咽"的地方，必须进证据文件。
            _lastReply = OneLine(text);
            return int.Parse(text.Substring(start, digits));
        }
        catch
        {
            // 脚本那边是"写临时文件再 Move"，正常读不到半包；这里兜的是进程抢占那一档。
            return -1;
        }
    }

    /// <summary>最近一次读到的回包原文（含脚本侧的前台与投键回执）。</summary>
    private static string _lastReply = "-";

    // ── 现读 ────────────────────────────────────────────────────

    /// <summary>当前焦点落在哪个候选上（按<b>实例</b>比，不按类型比——同类型的框有三只）。</summary>
    private static string? ReadFocusName()
    {
        var focused = CurrentFocus();
        if (focused is null)
        {
            return null;
        }

        foreach (var pair in FocusTargets)
        {
            if (ReferenceEquals(pair.Value, focused))
            {
                return pair.Key;
            }
        }

        return "other:" + Describe(focused);
    }

    /// <summary>
    /// 焦点读数：<b>两条臂都读</b>。库里那条判据（<c>Handlers.Commanding.cs</c> 的
    /// <c>IsFocusInside</c>）是"有根读根、没根退到无参那条"，本量具若只读一条，
    /// 库读错了焦点就会跟着一起瞎。
    /// </summary>
    /// <remarks>
    /// <see cref="CurrentFocus"/> 取<b>无参</b>那条当主读数（它没有版本门槛，两条臂在
    /// 单窗口应用里应当恒等）；<see cref="FocusArms"/> 把两条一起报出来并给 <c>same=</c> 列。
    /// 不等是有效结论而不是噪声：那说明"退到窗口级"这一支真会读到别的根。
    /// </remarks>
    private static DependencyObject? CurrentFocus()
    {
        try
        {
            return WuInput.FocusManager.GetFocusedElement() as DependencyObject;
        }
        catch (Exception ex)
        {
            Record("focus_read_failed", ex.GetType().Name + " " + OneLine(ex.Message));
            return null;
        }
    }

    /// <summary>两条焦点读数并排报一次（无参那条 + 拿窗口根的 <c>XamlRoot</c> 问那条）。</summary>
    private static string FocusArms()
    {
        try
        {
            var noArg = WuInput.FocusManager.GetFocusedElement() as DependencyObject;
            var root = (Window.Current?.Content as UIElement)?.XamlRoot;
            var viaRoot = root is null ? null : WuInput.FocusManager.GetFocusedElement(root) as DependencyObject;

            return $"noArg={Describe(noArg)} xamlRoot={(root is null ? "null" : Id(root))} "
                   + $"viaRoot={Describe(viaRoot)} same={ReferenceEquals(noArg, viaRoot)}";
        }
        catch (Exception ex)
        {
            return "读不到:" + ex.GetType().Name;
        }
    }

    /// <summary>焦点元素的祖先链（类型 + 实例号，最多 20 层）。</summary>
    private static string ChainOfCurrentFocus()
    {
        var node = CurrentFocus();
        if (node is null)
        {
            return "(无焦点)";
        }

        var parts = new List<string>();
        for (var hop = 0; hop < 20 && node is not null; hop++)
        {
            parts.Add(node.GetType().Name + "@" + Id(node));
            node = ParentOf(node);
        }

        return string.Join(">", parts);
    }

    /// <summary>
    /// 逐只宿主的现读：宿主 Grid 的实例号 + 它身上那组快捷键的实例号与定义 + 提示串模式。
    /// </summary>
    /// <remarks>
    /// <b>这一行是本量具最硬的一条证据</b>：快捷键实例号跨步不变＝走了复用换槽那条分支，
    /// 换定义那一步变号＝走了拆了重建那条分支；<c>placement</c> 那一列是官方
    /// <c>CompositeLifecycle.cs:959-960</c> 那两句"真挂了才压提示串"在 UWP 对象上的落点。
    /// </remarks>
    private static string HostSummary()
    {
        if (HostGrids.Count == 0)
        {
            return "(还没现读到宿主)";
        }

        return string.Join(" ", HostGrids.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p =>
        {
            var grid = p.Value;
            var accs = grid.KeyboardAccelerators;
            var list = string.Join(",", accs.Select(a =>
                Id(a) + ":" + a.Key + "+" + a.Modifiers));
            return $"{p.Key}{{grid={Id(grid)} n={accs.Count} acc=[{list}] placement={grid.KeyboardAcceleratorPlacementMode}}}";
        }));
    }

    private static DependencyObject? ParentOf(DependencyObject node)
    {
        try
        {
            return WuMedia.VisualTreeHelper.GetParent(node);
        }
        catch
        {
            return null;
        }
    }

    // ── 计数与文本 helper ────────────────────────────────────────

    private static string Snapshot(Dictionary<string, int> hits) =>
        hits.Count == 0
            ? "-"
            : string.Join(",", hits.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={p.Value}"));

    private static string Delta(Dictionary<string, int> baseline, Dictionary<string, int> hits)
    {
        var names = new HashSet<string>(baseline.Keys, StringComparer.Ordinal);
        foreach (var key in hits.Keys)
        {
            names.Add(key);
        }

        var parts = names
            .OrderBy(n => n, StringComparer.Ordinal)
            .Select(n =>
            {
                baseline.TryGetValue(n, out var before);
                hits.TryGetValue(n, out var after);
                return (Name: n, Delta: after - before);
            })
            .Where(t => t.Delta != 0)
            .Select(t => $"{t.Name}+{t.Delta}")
            .ToList();

        // 空增量写成 "-" 而不是空串：脚本那边用 -like 匹配 'delta= ' 太脆，
        // 而"这一步谁都没执行"正是阶段 2 要证的那件事，得有个看得见形状的值。
        return parts.Count == 0 ? "-" : string.Join(",", parts);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // 删不掉就靠步号互认，不影响结论。
        }
    }

    private static string Id(object? value) =>
        value is null
            ? "null"
            : "0x" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value).ToString("X8", null);

    private static string Describe(object? value) =>
        value is null ? "(null)" : value.GetType().Name + Id(value);

    private static string OneLine(string text) =>
        new string(text.Select(c => c is '\r' or '\n' or '\t' ? ' ' : c).ToArray()).Trim();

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
            // 取证写不进去就不要影响探针本身。
        }
    }
}

/// <summary>
/// 只在量具里用的一条小 fluent：<c>token == 0 就当这个修饰符没写过</c>。
/// </summary>
/// <remarks>
/// 为什么不直接调库里的 <c>FocusToken(el, 0)</c>：那边"表里没记过这个控件"与"记过 0"
/// 都算边沿（<c>Internal/InputApplier.cs:395-396</c> 是 <c>!TryGetValue || last != token</c>），
/// 首帧会把所有挂了令牌的控件一起抢去聚焦，焦点归谁就变成 patch 顺序的函数。
/// 写成扩展方法而不是 if 分支是为了让 <see cref="CommandHostProbePage.Render"/> 里那棵树
/// 读起来还是一行一个控件；它就在本文件里，不进库。
/// </remarks>
file static class ProbeFocusExtensions
{
    public static TextBoxElement WithToken(this TextBoxElement el, int token) =>
        token > 0 ? el.FocusToken(token) : el;

    public static ButtonElement WithToken(this ButtonElement el, int token) =>
        token > 0 ? el.FocusToken(token) : el;
}
