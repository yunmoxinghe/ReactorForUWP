// 内联函数组件真机量具（W4.1 那一族的<b>第四档</b>验收）
//
// 【为什么要有这一页】InlineComponentTests 那四面把"判据没写歪、形状对得上官方、
// 接线在方法体里、变异能识破"钉住了，但它<b>量不到一件更要紧的事</b>：
// 协调器在真跑的时候到底有没有按那三条闸门走。文本哨兵能证明源码里写着
// 「FuncElement 那一支不许有闸门」，证明不了运行期每一轮真的重渲染了一次。
// §23 那一轮已经为这个差别付过一次真金白银（静态面全绿、真机一跑就红），
// 本族的形状恰好又是"三条闸门 + 两处次序"，判据写歪在文本上看不出来。
//
// 【这一页量五件事，各有一条红线】
//   ① <b>RenderEachTime 每一轮都重渲染</b>（父级渲染 N 轮 ⇒ 它的委托被叫 N 次）。
//      这条是这一族存在的理由，也是官方那句 "no memoization" 的运行期读数。
//   ② <b>Memo 依赖没变就不随父级重渲染</b>（null 依赖那一块：父级三轮里计数一动不动）。
//      反过来它还得响应<b>自己的</b>状态（步 4）——"永不重渲染"和"只响应自己的状态"
//      是官方注释同一句话的两半，只验一半抓不到把闸门写反的那种错。
//   ③ <b>非空依赖只在变了的那一轮重渲染</b>（步 5：换一个依赖值，计数 +1；其余轮不 +1）。
//   ④ <b>跳过重渲染那一轮仍要换掉声明元素</b>（官方 :2039 的 stale-delegate guard）。
//      这条是本量具最硬的一条：父级已经渲染到 tick=3，此时让 memo 自渲染一次，
//      屏幕上那行写的是 <c>tick=3</c> 还是 <c>tick=0</c>，直接把"存不存在这处刷新"分开。
//      少了这一处刷新，内容会<b>退回上一版的闭包</b>——比不渲染更难查，因为它会渲染。
//   ⑤ <b>卸载真的跑 cleanup、重挂真的新建上下文</b>（步 7/8：cleanup 一行、
//      重挂后 RenderContext 的实例号换新）。这条量的是"内联组件住在同一张
//      组件表里"这个设计：卸载递归是按 Border 查表的，表里没它就不会跑 cleanup。
//
// 【顺带盯两件事，都不是本族的判据但都会在这一族身上炸】
//   · hook 顺序：memo 自渲染那一轮用的是节点上那份 RenderContext，
//     槽位若跨轮错位，<c>EndRender</c> 抛 <c>HookOrderException</c>——
//     这一族崩在渲染期，所以"跑完九步且进程还在"本身就是判据（红线 R1）。
//   · 自激环：任何一块内联组件在自己的渲染里戳自己，就会无限重渲染。
//     脚本末尾静置 4 秒看证据文件行数不涨（R9）。
//
// 【取证纪律】与另两量具同一条：每个阶段先落 begin、做完落 result，
// <c>File.AppendAllText</c> 每次开合句柄，页面上的字与文件里的数是同一份。
// 这一族<b>不需要外部投键</b>（焦点、按键、系统设置都跟它无关），
// 所以自动驾驶自己跑完，脚本只负责起包、等收工、判红线。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;
using Windows.UI.Xaml;

namespace UwpApp;

/// <summary>
/// 内联函数组件探针：一块父级 + 三只内联组件（<see cref="RenderEachTime"/> 一只、
/// <see cref="Memo"/> 依赖为 null 一只、<see cref="Memo"/> 带可变依赖一只），
/// 九步跑完，把"每轮都渲染 / 不渲染 / 自渲染 / 换了委托 / 卸载跑 cleanup"落成 ndjson。
/// </summary>
/// <remarks>
/// <b>计数器为什么用静态字段</b>：这一页只跑一轮，且卸载重挂之后要能看出
/// "计数是从头开始的、上下文是新的"，静态字典 + 每行都带上下文实例号最直接。
/// 静态字典记的是"各块被渲染的次数"，写进证据行的同时 <c>_status</c> 每步更新，
/// 真人坐在这页上能看到同一条进度。
/// <para>
/// <b>第④条那个 <c>tick</c> 是从哪来的</b>：父级每渲染一轮，就新造一批内联元素记录，
/// 每条记录里的委托<b>捕获的是那一线的 tick 值</b>。memo 闸门不看委托身份
/// （官方也不看），所以依赖没变时它不重渲染——但节点上存的那份声明元素必须换成新的，
/// 于是<b>下一次它自己戳自己时用的就是最新那份闭包</b>。本量具就把捕获值直接打在屏幕上，
/// 让"用了哪份闭包"变成一个可读出来的数，而不是靠回调次数反推。
/// </para>
/// </remarks>
public sealed class InlineComponentProbePage : Component
{
    /// <summary>取证文件：<c>LocalState\inline-component.ndjson</c>。</summary>
    private static string EvidencePath => Path.Combine(
        Windows.Storage.ApplicationData.Current.LocalFolder.Path, "inline-component.ndjson");

    /// <summary>自动驾驶开关：存在就跑完 <see cref="PhaseNames"/>，脚本收工前删掉。</summary>
    private static string SwitchPath => Path.Combine(
        Windows.Storage.ApplicationData.Current.LocalFolder.Path, "inline-component-autopilot.txt");

    /// <summary>九步的名字，只为把步号写成可读的（顺序与脚本红线绑死，改一步要同步改脚本）。</summary>
    private static readonly string[] PhaseNames =
    {
        "挂载", "父级第 1 轮", "父级第 2 轮", "父级第 3 轮",
        "memo 自渲染（不带动父级）", "换依赖 + 父级第 4 轮", "memo 第二次自渲染（读 tick）",
        "卸载内联那一块", "重新挂载",
    };

    // ── 阶段游标 ────────────────────────────────────────────────

    private static int _phase = -1;
    private static int _ticks;
    private static int _eventSeq;
    private static bool _started;
    private static DispatcherTimer? _timer;
    private static string _status = "准备中…";

    /// <summary>每阶段留出的等待拍数（一拍 250ms）：渲染是同步的，这里只等 DispatcherTimer 那一条排队。</summary>
    private const int SettleTicks = 2;

    // ── 记账 ────────────────────────────────────────────────────

    /// <summary>各块内联组件被渲染的次数。</summary>
    private static readonly Dictionary<string, int> Renders = new(StringComparer.Ordinal);

    /// <summary>阶段开始时的快照，收尾只报<b>增量</b>（脚本不必自己累加）。</summary>
    private static Dictionary<string, int> _baseline = new(StringComparer.Ordinal);

    /// <summary>父级那一块的渲染次数（类组件，用来对照"父级动了几只内联组件跟着动"）。</summary>
    private static int _parentRounds;

    /// <summary>可变依赖：只在第 6 步改一次，改前改后各读一次它的值。</summary>
    private static string _varDep = "A";

    /// <summary>父级 state 的推动口（Render 里每帧存一次；静态是因为定时器拿不到 this）。</summary>
    private static Action? ParentBump;

    /// <summary>"还挂不挂内联那一块"的开关（第 8/9 步用它整块换掉子树）。</summary>
    private static Action<bool>? ShowSetter;

    /// <summary>memo 那块自己的 state 推动口（由它自己的委托在渲染时交出来——第 5/7 步戳它）。</summary>
    private static Action? MemoSelfBump;

    private static int Count(string name)
    {
        Renders.TryGetValue(name, out var n);
        return n;
    }

    /// <summary>内联委托被调用时落这一行——它是本量具的主读数。</summary>
    private static void Note(string name, RenderContext ctx, string extra)
    {
        var n = Count(name) + 1;
        Renders[name] = n;
        Record("inline_render",
            $"name={name} total={n} ctx={Id(ctx)} phase={Math.Clamp(_phase, 0, PhaseNames.Length - 1) + 1} {extra}");
    }

    // ── 界面 ────────────────────────────────────────────────────

    public override Element Render()
    {
        // 三个 hook 的<b>顺序与个数在整轮里一个字都不许变</b>：变了就是本页自己的错，
        // 而这条页恰好要靠 hook 槽位稳定才量得出别的东西。
        var (round, bumpRound) = UseReducer(0);
        var (show, setShow) = UseState(true);
        ParentBump = () => bumpRound(v => v + 1);
        ShowSetter = setShow;

        _parentRounds = round;
        var tick = round;
        var dep = _varDep;

        // ① RenderEachTime：每轮都重渲染。委托里只做一件事——记一次数、把捕获的 tick 写出来。
        var everyTime = RenderEachTime(ctx =>
        {
            Note("func", ctx, $"tick={tick}");
            return TextBlock($"每轮都渲染 · 第 {Count("func")} 次 · 捕获 tick={tick}");
        });

        // ② Memo 无依赖：挂载渲染一次，之后只响应自己的状态。同时注册一条带 cleanup 的 effect。
        var memoNullDeps = Memo(ctx =>
        {
            Note("memo_stable", ctx, $"tick={tick}");
            var (self, setSelf) = ctx.UseState(0);
            MemoSelfBump = () => setSelf(self + 1);
            ctx.UseEffect(() =>
            {
                Record("effect_mount", $"memo_stable ctx={Id(ctx)} tick_now={tick} self={self}");
                return () => Record("cleanup", $"memo_stable ctx={Id(ctx)} 卸载时该跑这一次");
            });
            return TextBlock($"只渲染一次 + 自渲染 · 第 {Count("memo_stable")} 次 · 自增={self} · 这份闭包捕获 tick={tick}");
        });

        // ③ Memo 带可变依赖：只有那一个值变了才随父级重渲染。
        var memoVarDeps = Memo(ctx =>
        {
            Note("memo_var", ctx, $"tick={tick} dep={dep}");
            return TextBlock($"看依赖才渲染 · 第 {Count("memo_var")} 次 · dep={dep} · 捕获 tick={tick}");
        }, dep);

        // ④ 类组件对照组：与内联组件同一条挂载路径，用来看"父级动了、子组件是否只动该动的"。
        var classChild = Component<ClassChild, ClassChildProps>(new ClassChildProps(tick));

        var tree = VStack(6,
            TextBlock($"内联函数组件探针（W4.1 第四档）· 步 {Math.Clamp(_phase, 0, PhaseNames.Length - 1) + 1}/{PhaseNames.Length}：{_status}"),
            TextBlock($"计数 func={Count("func")} memo_stable={Count("memo_stable")} memo_var={Count("memo_var")} class_child={Count("class_child")} 父级 round={round}"),
            TextBlock($"当前步要证：{(PhaseNames.Length > Math.Clamp(_phase, 0, PhaseNames.Length - 1) ? PhaseNames[Math.Clamp(_phase, 0, PhaseNames.Length - 1)] : "-")}"),
            show
                ? VStack(6, everyTime, memoNullDeps, memoVarDeps)
                : TextBlock("内联那一块已卸载（这一步之后该看到 cleanup 落一行）"),
            classChild);

        StartAutopilotIfArmed();

        return tree;
    }

    // ── 自动驾驶：一条定时器把九步走完 ──────────────────────────

    private static void StartAutopilotIfArmed()
    {
        if (_started || !File.Exists(SwitchPath))
        {
            return;
        }

        _started = true;
        _phase = 0;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => Step();
        _timer.Start();
        Record("autopilot_begin",
            $"phases={PhaseNames.Length}；不需要外部投键；判据=各块渲染次数与每次渲染写出的 tick/ctx 实例号");
    }

    private static void Step()
    {
        if (_phase >= PhaseNames.Length)
        {
            _timer?.Stop();
            Record("probe_done",
                $"phases={PhaseNames.Length}；renders={Snapshot(Renders)}；parent_rounds={_parentRounds}；"
                + $"final_dep={_varDep}");
            return;
        }

        // 等待当前步产生的渲染落账：渲染是同步的，但父级 setState 走的是批处理那条排队路径，
        // 所以这里统一让出 SettleTicks 拍再收尾。
        if (_ticks++ < SettleTicks)
        {
            return;
        }

        _ticks = 0;
        var name = PhaseNames[_phase];
        Record("step_result",
            $"phase={_phase + 1} name={name} delta={Delta(_baseline, Renders)} "
            + $"renders={Snapshot(Renders)} parent_rounds={_parentRounds} dep={_varDep}");

        _phase++;
        _baseline = new Dictionary<string, int>(Renders, StringComparer.Ordinal);

        try
        {
            switch (_phase)
            {
                case 1:
                case 2:
                case 3:
                    _status = $"第 {_phase + 1} 步：让父级渲染一轮（class_child 与 func 都该 +1，memo_stable 不该动）";
                    ParentBump?.Invoke();
                    break;

                case 4:
                    _status = "第 5 步：只戳 memo 自己的状态（func / memo_var 都不该动）";
                    MemoSelfBump?.Invoke();
                    break;

                case 5:
                    _varDep = "B";
                    _status = "第 6 步：换依赖值 + 父级渲染（memo_var 该 +1，memo_stable 不该动）";
                    ParentBump?.Invoke();
                    break;

                case 6:
                    _status = "第 7 步：再戳一次 memo 自己（读它这次用的是哪一份闭包：tick 该是 3 或更大，不该是 0）";
                    MemoSelfBump?.Invoke();
                    break;

                case 7:
                    _status = "第 8 步：整块卸载（该落一行 cleanup，且此后谁都不再涨）";
                    ShowSetter?.Invoke(false);
                    break;

                case 8:
                    _status = "第 9 步：重新挂载（三块都从 1 开始、RenderContext 实例号换新）";
                    ShowSetter?.Invoke(true);
                    break;

                default:
                    _status = "跑完";
                    break;
            }
        }
        catch (Exception ex)
        {
            // 推动口是静态字段，理论上取到的是最近一帧的那个；取不到就是本页自己的问题，
            // 记下来让脚本红，而不是把整条定时器带崩。
            Record("driver_failed", $"phase={_phase} {ex.GetType().Name} {OneLine(ex.Message)}");
        }
    }

    // ── helper ─────────────────────────────────────────────────

    private static string Snapshot(Dictionary<string, int> renders) =>
        renders.Count == 0
            ? "-"
            : string.Join(",", renders.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={p.Value}"));

    private static string Delta(Dictionary<string, int> baseline, Dictionary<string, int> renders)
    {
        var names = new HashSet<string>(baseline.Keys, StringComparer.Ordinal);
        foreach (var key in renders.Keys)
        {
            names.Add(key);
        }

        var parts = names
            .OrderBy(n => n, StringComparer.Ordinal)
            .Select(n =>
            {
                baseline.TryGetValue(n, out var before);
                renders.TryGetValue(n, out var after);
                return (Name: n, Delta: after - before);
            })
            .Where(t => t.Delta != 0)
            .Select(t => $"{t.Name}+{t.Delta}")
            .ToList();

        // "谁都没动"是本量具要证的那件事之一（第 5 步里 func 不动、第 3 步里 memo_stable 不动），
        // 所以空增量得有形状：写成 "-"，脚本用一条 -match 就能判。
        return parts.Count == 0 ? "-" : string.Join(",", parts);
    }

    private static string Id(object? value) =>
        value is null
            ? "null"
            : "0x" + RuntimeHelpers.GetHashCode(value).ToString("X8", null);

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

    /// <summary>
    /// 类组件对照组：与内联组件<b>共用同一张节点表、同一条挂载路径</b>，
    /// 用来读"父级渲染时，只有 props 变了的那一类才被推去重渲染"这条既有语义
    /// 在内联组件接上之后有没有被改坏（本批把 <c>ComponentNode.Instance</c> 改成了可空）。
    /// </summary>
    /// <remarks>
    /// 它自己的渲染也记进 <c>Renders["class_child"]</c>：父级每轮都新建
    /// <c>ComponentElement&lt;TProps&gt;</c> 且 props 里的 tick 每轮都变，所以它应与
    /// <c>func</c> 同步增长；戳 memo 自己那一轮它<b>不该</b>动——那才是"子组件只渲染自己那一截"。
    /// </remarks>
    public sealed class ClassChild : Component<ClassChildProps>
    {
        public override Element Render()
        {
            var n = Count("class_child") + 1;
            Renders["class_child"] = n;
            // 这里记的是<b>组件实例</b>的号而不是 RenderContext 的号：
            // Component.Context 是 internal，UwpApp 这侧读不到（正是这条边界，
            // 不是我们故意挑实例）。重挂一次就该换一个号，与内联那两块的 ctx 号同判据。
            Record("inline_render",
                $"name=class_child total={n} instance={Id(this)} phase={Math.Clamp(_phase, 0, PhaseNames.Length - 1) + 1} tick={Props.Tick}");
            return TextBlock($"类组件对照 · 第 {n} 次 · props.tick={Props.Tick}");
        }
    }

    /// <summary>类组件对照的 props：只有父级那一轮的 tick。</summary>
    public sealed record ClassChildProps(int Tick);
}
