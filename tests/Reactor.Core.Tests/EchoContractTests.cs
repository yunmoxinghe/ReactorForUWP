using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Reactor.Core.Tests;

/// <summary>
/// 受控属性的<b>调用契约</b>自检：每一条回声登记都必须有人负责把它领走（或压根不登记）。
/// </summary>
/// <remarks>
/// 为什么是源码扫描而不是仿真：仿真只能守住"已经想到的那几个控件"。
/// 这条 bug 是<b>接线的性质</b>（<c>Expect → 写属性 → Rebind</c>，而 <c>Rebind(null)</c>
/// 会退订 → 没人 <c>Consume</c>），不是某个控件的性质。因此真正的防线是一条<b>契约</b>：
/// <para>
/// 判据（刻意做成一条简单的规则，复杂规则会被绕过）：
/// 出现 <c>&lt;守卫&gt;.Expect(</c> 之后的 <see cref="Window"/> 行内，
/// 必须出现<b>同一个守卫</b>的 <c>CancelIfUnconsumed(</c>，
/// 或者这条 <c>Expect</c> 处在<b>条件登记</b>的 <c>if</c> 里（如 <c>ShouldExpectEcho</c>）。
/// </para>
/// <para>
/// 还有对称的一半：<b>卸载</b>。<see cref="LifetimeScannerCaughtViolation"/> 那一半查的是
/// 每个 handler 用过的守卫在它自己的 <c>Unmount</c> 里有没有被 <c>Forget</c> 掉、
/// 以及有没有人真的去 <c>Consume</c>。前者漏了就是静态表钉住控件（详见
/// <c>EchoLifetimeTests</c>），后者漏了等于这套登记永远匹配不上——
/// 抑制形同虚设，还白白多一次字典写入。
/// </para>
/// </remarks>
internal static class EchoContractTests
{
    /// <summary>登记之后允许出现撤销的最大间隔（行）。够容纳注释，又不至于放行到别的方法里去。</summary>
    private const int Window = 25;

    private static readonly Regex Expect = new(@"(\w+)\.Expect\(", RegexOptions.Compiled);

    /// <summary>
    /// 第十三道用：登记点连<b>接收者</b>一起取——要与下发语句的接收者比对，
    /// 否则区间里一条写给<b>别的</b>控件的赋值也会把次序判成合格。
    /// </summary>
    private static readonly Regex ExpectSite =
        new(@"(\w+)\.Expect\(\s*([A-Za-z_]\w*)", RegexOptions.Compiled);

    private static readonly Regex Guard = new(@"ShouldExpectEcho\(", RegexOptions.Compiled);

    /// <summary>
    /// 第七道用：<c>X.Prop =</c>（排除 <c>==</c>、<c>+=</c> 之类，排除 <c>a.b.Prop</c>）。
    /// 接收者名<b>不限</b>——只认 <c>control.</c> 那几个名字的写法会漏掉
    /// <c>case TextBox box:</c> 里的 <c>box.</c>。
    /// </summary>
    private static readonly Regex WriteProp =
        new(@"(?<![\w.])([A-Za-z_]\w*)\.([A-Z]\w*)\s*(?<![-+*/!=<>])=(?!=)", RegexOptions.Compiled);

    /// <summary>第十二道用：事件订阅 <c>X.Event +=</c>（<c>+=</c> 本身不算）。</summary>
    private static readonly Regex Subscribe = new(@"\.(\w+)\s*\+=(?!=)", RegexOptions.Compiled);

    /// <summary>第十二道用：事件退订 <c>X.Event -=</c>。</summary>
    private static readonly Regex Unsubscribe = new(@"\.(\w+)\s*-=(?!=)", RegexOptions.Compiled);

    /// <summary>
    /// 数值声明（字段 / 属性 / 局部变量的 <c>float X</c>、<c>public int X { get; }</c> 这一族）。
    /// <para>
    /// 第十二道为什么需要它：把官方 Yoga 引擎原样搬进来之后，
    /// <c>flexLine.Layout.MainDim += ...</c>、<c>totalMainDim += ...</c> 这类
    /// <b>算术累加</b>撞上了 <c>\.(\w+) +=</c> 这个形状（订阅点判据本来就只看形状），
    /// 第十二道当场报"Yoga/YogaAlgorithm.cs 的 MainDim 没人认领"。
    /// 这不是 Yoga 有问题，是判据太宽。
    /// </para>
    /// <para>
    /// 摘出去的条件不是"这个文件在 Yoga/ 目录下"（那等于给整条路径开后门，
    /// 以后官方在移植文件里真订一个事件就永远看不见），而是
    /// <b>这个名字在框架里被声明成数值类型</b>——事件不可能有数值声明，
    /// 所以误伤只可能发生在一个真事件恰好与某个数值字段同名时，这条风险写在文档的口径里。
    /// 被摘出去的数量要打出来（见 <c>SubscriptionsAreIdempotent</c> 的读数），
    /// 不许它悄悄涨。
    /// </para>
    /// </summary>
    private static readonly Regex NumericDeclaration =
        new(@"\b(?:float|double|decimal|sbyte|byte|short|ushort|int|uint|long|ulong|nint|nuint)\s+([A-Za-z_]\w*)",
            RegexOptions.Compiled);

    private static readonly Lazy<HashSet<string>> NumericNames = new(() =>
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in FrameworkFiles())
        {
            foreach (var line in StripComments(File.ReadAllLines(path)))
            {
                foreach (Match m in NumericDeclaration.Matches(line))
                {
                    names.Add(m.Groups[1].Value);
                }
            }
        }

        return names;
    });

    /// <summary>
    /// 第十二道用：方法签名行。取<b>最后一个</b>标识符作为参数名前的名字。
    /// </summary>
    private static readonly Regex MethodSignature = new(
        @"^\s+(?:private|internal|public|protected|static|sealed|override|abstract|async|readonly|partial"
        + @"|\s)*[\w.<>\[\],\? ]+\s(\w+)\s*\(", RegexOptions.Compiled);

    public static void Run()
    {
        Program.Section("受控属性 / 调用契约（源码扫描）");

        ScannerCaughtViolation();
        EveryRegistrationIsAnswered();
        LifetimeScannerCaughtViolation();
        EveryGuardIsReleasedOnUnmount();
        RestoreIsNotGatedOnListener();
        GuardedSiteScannerCaughtViolation();
        EveryControlledWriteIsGuarded();
        EchoProneCoversEveryWrite();
        EveryPerControlTableIsReleased();
        OutsideHandlerWritesAreNeutralized();
        RangeWritesAreSilenced();
        UncontrolledWritesAreSilenced();
        EveryInertRegistrationIsLoadBearing();
        CollectionWritesAreGuarded();
        VerdictKitIsAnswered();
        SubscriptionsAreIdempotent();
        EchoTripleIsOrdered();
        EchoVerdictIsLoadBearing();
        SuppressionWindowsAreClosed();
        EchoPartiesShareOneControl();
        ExpectationMatchesTheWrite();
        SuppressionCoversItsOwnControl();
        SilenceWindowsUseTheirOwnTable();
        GateVerdictIsEnforced();
        GateJudgedFromOneSource();
        NavIdentityIsTheOnlyTag();
        CallbackRebindComparesBeforeAssign();
        AcceleratorHandlerSwallowsTheChord();
    }

    /// <summary>
    /// 第二十四道：加速器回调的"要不要重挂"判据，必须在 <c>entry.Spec = spec</c>
    /// <b>之前</b>求值。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>这一道守的是"第一次有效、之后无效"型的静默失效。</b>
    /// <c>InputApplier.Rebind</c> 的任务是让 <c>KeyboardAccelerator</c> 的回调
    /// 跟上每一帧新写的闭包（元素记录每帧重建，闭包捕获的是当帧的值）。
    /// 它得先问"回调是不是同一个"、再决定要不要重挂；而<b>比较必须发生在落盘之前</b>——
    /// 先 <c>entry.Spec = spec;</c> 再比较，两边就是同一个对象，
    /// <c>ReferenceEquals</c> 恒真，于是只要 handler 挂上过一次就永远提前返回，
    /// 回调再也不会更新。
    /// </para>
    /// <para>
    /// 症状：Ctrl+F 第一次能把焦点送到搜索框，<b>第二次按同一个键毫无反应</b>
    /// （闭包里的自增基数停在挂载那一帧的 0，每按一次都算出同一个值）。
    /// 界面没有异常、UIA 树也没有异常——遍历看得见的是"控件在不在"，
    /// 看不见"回调是不是旧的"；而控制台测试碰不到 <c>Windows.UI.Xaml</c>。
    /// 在这个仓库里它是实测过的：修复前连按三次是 F1 / F1 / F1，修复后是 F1 / F2 / F3
    /// （<c>samples/probe-ctrl-f.sh</c> 就是把这条链路真跑一遍的探针）。
    /// </para>
    /// <para>
    /// 所以判据只能落在源码顺序上，并且先用合成样本证明这条判据抓得住反例——
    /// 一条永远不会红的防线等于没有防线。
    /// </para>
    /// </remarks>
    private static void CallbackRebindComparesBeforeAssign()
    {
        // 反例：先落盘、后比较（修复前就是这里）。
        string[] bad =
        {
            "    private static void Rebind(AccelEntry entry, KeyboardAcceleratorSpec spec)",
            "    {",
            "        entry.Spec = spec;",
            "",
            "        if (entry.Handler is not null && ReferenceEquals(spec.OnInvoked, entry.Spec.OnInvoked))",
            "        {",
            "            return;",
            "        }",
            "    }",
        };

        // 正例：先比较、后落盘。
        string[] good =
        {
            "    private static void Rebind(AccelEntry entry, KeyboardAcceleratorSpec spec)",
            "    {",
            "        if (entry.Handler is not null && ReferenceEquals(spec.OnInvoked, entry.Spec.OnInvoked))",
            "        {",
            "            return;",
            "        }",
            "",
            "        entry.Spec = spec;",
            "    }",
        };

        Program.Check("合成样本：先落盘后比较 → 必须报警", !RebindComparesBeforeAssign(bad));
        Program.Check("合成样本：先比较后落盘 → 不报警", RebindComparesBeforeAssign(good));

        var root = RepoRoot();
        if (root is null)
        {
            Program.Check("找不到仓库根", false);
            return;
        }

        var path = Path.Combine(root, "Reactor.uwp", "Internal", "InputApplier.cs");
        if (!File.Exists(path))
        {
            Program.Check($"找不到 {Relative(path)}", false);
            return;
        }

        Program.Check(
            "真源码：加速器回调的更新判据在落盘之前",
            RebindComparesBeforeAssign(StripComments(File.ReadAllLines(path)).ToArray()));
    }

    /// <summary>
    /// <c>Rebind</c> 里「先比较回调、后落盘 spec」是否成立。
    /// </summary>
    /// <remarks>
    /// 只看方法声明之后的一小段窗口：这个方法是"比较 → 解绑 → 重挂"十来行，
    /// 窗口开太大就会吃进文件里别处（比如 <c>Interaction.Behaviors</c> 那类）的同名写法。
    /// </remarks>
    private static bool RebindComparesBeforeAssign(IReadOnlyList<string> lines)
    {
        var start = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Contains("private static void Rebind(AccelEntry entry"))
            {
                start = i;
                break;
            }
        }

        if (start < 0)
        {
            return false;
        }

        var compare = -1;
        var assign = -1;
        var end = Math.Min(lines.Count, start + 40);

        for (var i = start; i < end; i++)
        {
            if (compare < 0 && lines[i].Contains("ReferenceEquals(spec.OnInvoked, entry.Spec.OnInvoked)"))
            {
                compare = i;
            }

            if (assign < 0 && lines[i].Contains("entry.Spec = spec;"))
            {
                assign = i;
            }
        }

        return compare >= 0 && assign >= 0 && compare < assign;
    }

    /// <summary>
    /// 第二十七道：元素级快捷键（<c>KeyboardAccelerator(...)</c> 那条 fluent）的回调
    /// 必须<b>先把这一弦咽下、再执行</b>——<c>e.Handled = true</c> 要排在 <c>invoke()</c> 之前。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>这一条不是风格问题，是真机量出来的。</b> UWP 在没人置 <c>Handled</c> 的时候，
    /// 会把同一条组合键往<b>同一只</b>原生 <c>KeyboardAccelerator</c> 上派发<b>两遍</b>：
    /// <c>diag-command-host.ps1</c> 那台量具里的 <c>accel_probe</c> 就是为分开两种解释而加的——
    /// 绕开本库、由探针页直接挂在那只对象上的第二条回调，一发按键响了<b>两回</b>，
    /// 两行读数都是 <c>handled=False</c>。若是本库重复订阅，探针只会响一回。
    /// 同一轮里四只 CommandHost 各自置了 <c>Handled</c>、全程每发只响一次，是反向对照。
    /// </para>
    /// <para>
    /// 症状：库外面用 <c>.KeyboardAccelerator(VirtualKey.S, Control, () =&gt; 保存())</c>，
    /// 按一次 Ctrl+S 跑<b>两遍</b>——第一次把文档存了，第二次又存一遍。
    /// 静态面全绿、无头哨兵全绿，只有真机能读出来（第四档，<c>docs/parity/api-gap.md</c> §25.6）。
    /// </para>
    /// <para>
    /// 官方两处同形，都先置再调：<c>CompositeLifecycle.cs:971-986</c>（CommandHost：
    /// :983 置 <c>Handled</c> → :984 看 <c>IsEnabled</c> → :985 执行）与
    /// <c>DockingNativeInterop.cs:206-218</c>（裸挂在 Border 上的快捷键，形状最接近这一条路径；
    /// 它 <c>:214</c> 那句 <c>return</c> 在前——没执行回调就不算咽下这一弦）。
    /// </para>
    /// </remarks>
    private static void AcceleratorHandlerSwallowsTheChord()
    {
        // 反例：只调回调、不咽这一弦（修复前就是这一行）。
        string[] bad =
        {
            "    private static void Rebind(AccelEntry entry, KeyboardAcceleratorSpec spec)",
            "    {",
            "        TypedEventHandler<KeyboardAccelerator, KeyboardAcceleratorInvokedEventArgs> handler = (_, _) => invoke();",
            "        entry.Native.Invoked += handler;",
            "    }",
        };

        // 正例：先咽、后调。
        string[] good =
        {
            "    private static void Rebind(AccelEntry entry, KeyboardAcceleratorSpec spec)",
            "    {",
            "        TypedEventHandler<KeyboardAccelerator, KeyboardAcceleratorInvokedEventArgs> handler = (_, e) =>",
            "        {",
            "            e.Handled = true;",
            "            invoke();",
            "        };",
            "        entry.Native.Invoked += handler;",
            "    }",
        };

        Program.Check("合成样本：不置 Handled → 必须报警", !HandlerSwallowsBeforeInvoking(bad));
        Program.Check("合成样本：先置 Handled 再调回调 → 不报警", HandlerSwallowsBeforeInvoking(good));

        var root = RepoRoot();
        if (root is null)
        {
            Program.Check("找不到仓库根", false);
            return;
        }

        var path = Path.Combine(root, "Reactor.uwp", "Internal", "InputApplier.cs");
        if (!File.Exists(path))
        {
            Program.Check($"找不到 {Relative(path)}", false);
            return;
        }

        Program.Check(
            "真源码：元素级快捷键的回调先咽下这一弦、再执行（否则一发按键响两遍）",
            HandlerSwallowsBeforeInvoking(StripComments(File.ReadAllLines(path)).ToArray()),
            "UWP 实测：没人置 Handled 时同一只原生对象的 Invoked 会被派发两遍（accel_probe 响两回）");
    }

    /// <summary>
    /// <c>Rebind</c> 挂的那个委托里，「置 <c>e.Handled</c>」是否排在「调回调」之前。
    /// </summary>
    /// <remarks>
    /// 窗口<b>开到下一个方法声明为止</b>，而不是写死行数——这一条刚犯过一次：
    /// 判据挂在注释变长的位置，窗口把 <c>invoke()</c> 切在窗外，于是读成"没有先置 Handled"。
    /// 那种切歪的窗口与"判据根本没生效"同形（都是永远红或永远绿），所以这里按声明边界收。
    /// 也不能开到全文件：<c>CommandHost</c> 那一族在别的文件里置 Handled
    /// （<c>Handlers.Commanding.cs:258</c>），别处的合规不该替这里作证。
    /// </remarks>
    private static bool HandlerSwallowsBeforeInvoking(IReadOnlyList<string> lines)
    {
        var start = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Contains("private static void Rebind(AccelEntry entry"))
            {
                start = i;
                break;
            }
        }

        if (start < 0)
        {
            return false;
        }

        var end = lines.Count;
        for (var i = start + 1; i < lines.Count; i++)
        {
            if (lines[i].TrimStart().StartsWith("private static", StringComparison.Ordinal))
            {
                end = i;
                break;
            }
        }

        var swallow = -1;
        var invoke = -1;

        for (var i = start; i < end; i++)
        {
            if (swallow < 0 && lines[i].Contains("e.Handled = true"))
            {
                swallow = i;
            }

            if (invoke < 0 && lines[i].Contains("invoke()"))
            {
                invoke = i;
            }
        }

        return swallow >= 0 && invoke >= 0 && swallow < invoke;
    }

    /// <summary>
    /// 反向对照：<b>扫描器本身</b>必须能抓到违约样本。
    /// </summary>
    /// <remarks>
    /// 一条永远不会红的防线等于没有防线——包括"扫描器自己写错了"这一种寂静失效
    /// （正则漏配、窗口开太大吃进别的方法）。所以这里喂一段明知有病的源码进去。
    /// </remarks>
    private static void ScannerCaughtViolation()
    {
        string[] bad =
        {
            "        ValueEcho.Expect(control, next);",
            "        control.Value = next;",
            "",
            "        Rebind(control, callback);",
        };

        string[] good =
        {
            "        ValueEcho.Expect(control, next);",
            "        control.Value = next;",
            "        ValueEcho.CancelIfUnconsumed(control);",
        };

        Program.Check(
            "违约样本必须被扫描器抓出来",
            !LineIsAnswered(bad, 0),
            "明知有病的样本却被判为合格 → 扫描器没在看");

        Program.Check(
            "合格样本不应被误判",
            LineIsAnswered(good, 0),
            "正常样本被判违约 → 扫描器在误报");
    }

    private static void EveryRegistrationIsAnswered()
    {
        var files = SourceFiles();

        if (files.Count == 0)
        {
            Program.Check("定位到 handler 源码", false, "找不到 Reactor.uwp/Internal/Handlers.*.cs");
            return;
        }

        var violations = new List<string>();

        foreach (var path in files)
        {
            var lines = File.ReadAllLines(path);

            for (var i = 0; i < lines.Length; i++)
            {
                if (!Expect.IsMatch(lines[i]))
                {
                    continue;
                }

                if (LineIsAnswered(lines, i))
                {
                    continue;
                }

                violations.Add($"{Path.GetFileName(path)}:{i + 1}  {lines[i].Trim()}");
            }
        }

        Program.Check(
            $"每一条 Echo 登记都有人负责撤销（扫描 {files.Count} 个文件）",
            violations.Count == 0,
            violations.Count == 0
                ? null
                : $"{violations.Count} 处登记没人领，写下去的回声会变成陈旧期望吞掉下一次真实输入：" +
                  Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    /// <summary>第 <paramref name="index"/> 行的登记是否满足契约。</summary>
    private static bool LineIsAnswered(IReadOnlyList<string> lines, int index)
    {
        var match = Expect.Match(lines[index]);
        var guard = match.Groups[1].Value;

        // 条件登记：这一发登记本身就写在"回声到不到得了闸门"的判据里。
        // 只认这一个具体判据（`SelectionGate.ShouldExpectEcho`），不认笼统的 `if (`：
        // 绝大多数登记本来就在 `if (值变了)` 里，放开后者等于什么都没查。
        for (var up = Math.Max(0, index - 8); up < index; up++)
        {
            if (Guard.IsMatch(lines[up]))
            {
                return true;
            }
        }

        for (var i = index + 1; i < Math.Min(lines.Count, index + 1 + Window); i++)
        {
            if (lines[i].Contains($"{guard}.CancelIfUnconsumed("))
            {
                return true;
            }
        }

        return false;
    }

    // ── 生命周期那一半：卸载时要放开、读物要有人领 ──────────────────────

    /// <summary>
    /// 只认顶层类：<c>Handler</c> 里的嵌套类型（如 <c>StrongBox</c>）不算新类。
    /// </summary>
    /// <remarks>
    /// <b><c>abstract</c> / 泛型基类必须认。</b>旧写法是
    /// <c>^(?:\w+\s+)?(?:sealed\s+)?class\s+(\w+)</c>，它认不出
    /// <c>internal abstract class ItemsViewHandler&lt;TElement, TControl&gt;</c>——
    /// 于是 <c>ListView</c> / <c>GridView</c> 那整个类<b>从来没进过任何一条契约的视野</b>
    /// （它的代码行被算进了前一个类的区间里）。这是"扫描器对某个形状是瞎的"的样板：
    /// 合成样本全绿、真源码却漏，只有拿真源码开刀才看得出来。
    /// </remarks>
    private static readonly Regex TopClass =
        new(@"^(?:\w+\s+)*(?:sealed\s+|abstract\s+|static\s+|partial\s+)*class\s+(\w+)",
            RegexOptions.Compiled);

    private static readonly Regex Forget = new(@"(\w+)\.Forget\(", RegexOptions.Compiled);

    private static readonly Regex Consume = new(@"(\w+)\.Consume\(", RegexOptions.Compiled);

    /// <summary>
    /// 反向对照：生命周期这一半的扫描器也必须能抓到违约样本。
    /// </summary>
    private static void LifetimeScannerCaughtViolation()
    {
        // 守两个方向：「Unmount 里漏 Forget」和「压根没写 Unmount」。
        // 后者是这条线最容易犯的错——新人照抄一个受控属性时，常常连 Unmount 一起跳过。
        var missingForget = Demo(DemoFlaw.MissingForget);
        var noUnmount = Demo(DemoFlaw.NoUnmount);
        var healthy = Demo(DemoFlaw.None);

        Program.Check(
            "Unmount 漏 Forget 的类必须被抓出来",
            LifetimeViolations(missingForget).Count > 0,
            "明知有病的样本却被判合格 → 第二条契约没在看");

        Program.Check(
            "没有 Unmount 的类必须被抓出来",
            LifetimeViolations(noUnmount).Count > 0,
            "整个忘了写 Unmount 却判合格 → 这条防线对最常见的漏法失效");

        var healthyViolations = LifetimeViolations(healthy);
        Program.Check(
            "合格的类不应被误判",
            healthyViolations.Count == 0,
            healthyViolations.Count == 0
                ? null
                : string.Join("；", healthyViolations));

        MutationsOfRealSources();
    }

    /// <summary>
    /// <b>拿真实源码开刀。</b>逐个把 handler 里真实的 <c>Forget</c> / <c>Consume</c> 行
    /// 删掉一行，喂回扫描器，它必须<b>指名道姓</b>地报警。
    /// </summary>
    /// <remarks>
    /// 合成样本只能证明"扫描器会看这种形状"，证明不了它对<b>现在这份源码</b>有效——
    /// 万一某段代码因为缩进、嵌套、写法的缘故压根没进它的视野，照样假绿。
    /// 所以这里直接改坏仓库里的真行（只在内存里，不落盘），一处一行，
    /// 并且要求报警里带出守卫名和原因，避免"因为别的什么凑巧变红"。
    /// </remarks>
    private static void MutationsOfRealSources()
    {
        var files = SourceFiles();
        var missed = new List<string>();
        var mutations = 0;

        foreach (var path in files)
        {
            var lines = new List<string>(File.ReadAllLines(path));

            foreach (var victim in IndicesOf(lines, Forget))
            {
                // 只对"卸载时清理"的那一行开刀：别的 Forget（若有）不在本契约管辖内。
                if (!OwnerIsUnmount(lines, victim))
                {
                    continue;
                }

                var guard = Forget.Match(lines[victim]).Groups[1].Value;
                var broken = new List<string>(lines);
                broken.RemoveAt(victim);
                mutations++;

                if (!LifetimeViolations(broken).Exists(
                        v => v.Contains(guard, StringComparison.Ordinal) &&
                             v.Contains("Forget", StringComparison.Ordinal)))
                {
                    missed.Add($"{Path.GetFileName(path)}:{victim + 1} 删掉 {guard}.Forget 没报警");
                }
            }

            foreach (var victim in IndicesOf(lines, Consume))
            {
                var guard = Consume.Match(lines[victim]).Groups[1].Value;
                var broken = new List<string>(lines);
                broken[victim] = Indent(lines[victim]) + "// 变异：这一行的 Consume 被抹掉";
                mutations++;

                if (!LifetimeViolations(broken).Exists(
                        v => v.Contains(guard, StringComparison.Ordinal) &&
                             v.Contains("Consume", StringComparison.Ordinal)))
                {
                    missed.Add($"{Path.GetFileName(path)}:{victim + 1} 抹掉 {guard}.Consume 没报警");
                }
            }
        }

        Program.Check(
            $"真实源码逐行变异，每处都要指名报警（{mutations} 处）",
            mutations >= 10 && missed.Count == 0,
            missed.Count == 0
                ? null
                : $"{missed.Count} 处变异溜过去了（防线对这些形状是瞎的）：" +
                  Environment.NewLine + string.Join(Environment.NewLine, missed));
    }

    /// <summary>所有匹配 <paramref name="pattern"/> 的行号。</summary>
    private static List<int> IndicesOf(IReadOnlyList<string> lines, Regex pattern)
    {
        var result = new List<int>();

        for (var i = 0; i < lines.Count; i++)
        {
            if (pattern.IsMatch(lines[i]))
            {
                result.Add(i);
            }
        }

        return result;
    }

    /// <summary>这一行是否落在某个 <c>Unmount</c> 方法体内。</summary>
    private static bool OwnerIsUnmount(IReadOnlyList<string> lines, int index)
    {
        for (var i = index; i >= 0; i--)
        {
            if (!TopClass.IsMatch(lines[i]))
            {
                continue;
            }

            var (unmount, end) = UnmountRange(lines, i, lines.Count - 1);
            return unmount >= 0 && index >= unmount && index <= end;
        }

        return false;
    }

    private static string Indent(string line) =>
        new(' ', line.Length - line.TrimStart().Length);

    /// <summary>一个<b>合格</b>的虚构受控 handler（两个受控属性、两个守卫都登记都消费都 Forget），
    /// 按 <paramref name="flaw"/> 弄坏一处。</summary>
    private static List<string> Demo(DemoFlaw flaw)
    {
        var lines = new List<string>
        {
            "internal sealed class DemoHandler : ElementHandler<DemoElement, Demo>",
            "{",
            "    private static readonly EchoGuard ValueEcho = new();",
            "    private static readonly EchoGuard TextEcho = new();",
            "",
            "    protected override void Update(Reconciler r, DemoElement o, DemoElement n, Demo control)",
            "    {",
            "        ValueEcho.Expect(control, n.Value);",
            "        control.Value = n.Value;",
            "        ValueEcho.CancelIfUnconsumed(control);",
            "",
            "        TextEcho.Expect(control, n.Text);",
            "        control.Text = n.Text;",
            "        TextEcho.CancelIfUnconsumed(control);",
            "    }",
            "",
            "    private static void Rebind(Demo control, Action<string>? callback)",
            "    {",
            "        control.Changed += (_, _) =>",
            "        {",
            "            if (ValueEcho.Consume(control, control.Value)) return;",
            "            if (TextEcho.Consume(control, control.Text)) return;",
            "            callback?.Invoke(control.Value);",
            "        };",
            "    }",
            "",
            "    protected override void Unmount(Reconciler reconciler, Demo control)",
            "    {",
            "        ValueEcho.Forget(control);",
            "        TextEcho.Forget(control);",
            "    }",
            "}",
        };

        switch (flaw)
        {
            case DemoFlaw.MissingForget:
                lines.RemoveAll(l => l.Contains("TextEcho.Forget(control);"));
                return lines;

            case DemoFlaw.NoUnmount:
                var at = lines.FindIndex(l => l.Contains("protected override void Unmount("));
                var head = lines.GetRange(0, at);
                head.Add("}");
                return head;

            default:
                return lines;
        }
    }

    /// <summary>把 <see cref="Demo"/> 弄坏的方式。</summary>
    private enum DemoFlaw
    {
        None,
        MissingForget,
        NoUnmount,
    }

    private static void EveryGuardIsReleasedOnUnmount()
    {
        var files = SourceFiles();

        if (files.Count == 0)
        {
            Program.Check("定位到 handler 源码", false, "找不到 Reactor.uwp/Internal/Handlers.*.cs");
            return;
        }

        var violations = new List<string>();

        foreach (var path in files)
        {
            foreach (var violation in LifetimeViolations(File.ReadAllLines(path)))
            {
                violations.Add($"{Path.GetFileName(path)}  {violation}");
            }
        }

        Program.Check(
            $"每个用过的守卫都在 Unmount 里被 Forget、且都有人 Consume（扫描 {files.Count} 个文件）",
            violations.Count == 0,
            violations.Count == 0
                ? null
                : $"{violations.Count} 处违约：" + Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    /// <summary>扫一份源码，返回违反"卸载"契约的条目（类 + 原因）。</summary>
    private static List<string> LifetimeViolations(IReadOnlyList<string> lines)
    {
        var violations = new List<string>();

        var starts = new List<(int Index, string Name)>();
        for (var i = 0; i < lines.Count; i++)
        {
            var m = TopClass.Match(lines[i]);
            if (m.Success)
            {
                starts.Add((i, m.Groups[1].Value));
            }
        }

        for (var k = 0; k < starts.Count; k++)
        {
            var (start, name) = starts[k];
            var end = k + 1 < starts.Count ? starts[k + 1].Index - 1 : lines.Count - 1;

            var expected = Names(lines, start, end, Expect);
            if (expected.Count == 0)
            {
                // 这个类不登记回声（多数 handler 只是布局/容器），不归这条契约管。
                continue;
            }

            var consumed = Names(lines, start, end, Consume);
            var unmount = UnmountRange(lines, start, end);
            var forgotten = unmount.Start < 0
                ? new HashSet<string>(StringComparer.Ordinal)
                : Names(lines, unmount.Start, unmount.End, Forget);

            foreach (var guard in expected)
            {
                if (unmount.Start < 0)
                {
                    violations.Add($"{name}：用了 {guard} 登记，却没有 Unmount");
                    continue;
                }

                if (!forgotten.Contains(guard))
                {
                    violations.Add($"{name}：{guard} 在 Unmount 里没有 Forget（控件会被静态表钉住）");
                }

                if (!consumed.Contains(guard))
                {
                    violations.Add($"{name}：{guard} 登记了却没有任何 Consume（抑制形同虚设）");
                }
            }
        }

        return violations;
    }

    /// <summary>区间内某个守卫名.method 调用涉及的守卫名集合。</summary>
    private static HashSet<string> Names(
        IReadOnlyList<string> lines, int start, int end, Regex pattern)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);

        for (var i = Math.Max(0, start); i <= end && i < lines.Count; i++)
        {
            foreach (Match m in pattern.Matches(lines[i]))
            {
                set.Add(m.Groups[1].Value);
            }
        }

        return set;
    }

    /// <summary>类块内 <c>Unmount</c> 方法体的行范围。</summary>
    private static (int Start, int End) UnmountRange(
        IReadOnlyList<string> lines, int start, int end) =>
        MethodRange(lines, start, end, l => l.Contains("void Unmount("));

    /// <summary>
    /// 类块内第一个满足 <paramref name="pred"/> 的方法的行范围（含签名行）。
    /// </summary>
    /// <remarks>
    /// 三种方法体形状都得认：块体（大括号配平）、单行表达式体（<c>=&gt; ...;</c>）、
    /// 以及<b>跨行</b>表达式体（签名一行、<c>=&gt; ...;</c> 在下一行）。
    /// 最后那种最容易漏：只取签名行会把方法体判成空，
    /// 于是"这里什么都没释放"被误报成"压根没写过这个方法"。
    /// <c>ButtonHandler.Unmount</c> 正是跨行写法，第二道契约此前靠
    /// "Button 没有回声登记"绕开了这个洞，属于潜伏的失聪。
    /// <para>
    /// <b>第四种形状是 W3.1 现读出来的，而且它把反向判据整条弄瞎了。</b>签名自己跨行
    /// （返回类型太长，参数表另起一行）时，上面那套按大括号配平的走法会在<b>第二行</b>
    /// 就满足 <c>depth == 0 &amp;&amp; j &gt; i</c>，把方法体判成"签名 + 一行、共两行"。
    /// 症状是"那个方法存在、但体里一个字都没有"——于是
    /// <c>SlotTablesReadByExtraSlots</c> 在 SplitView / TwoPaneView 两处都读不到表，
    /// <c>Handlers.Shell.cs</c> 与 <c>Handlers.Overlays.cs</c> 的槽表没被豁免，
    /// 第六道反过来报"Unmount 里没摘掉 Slots"（而那不摘正是对的行为）。
    /// 现在先把签名吃掉（走到第一个 <c>{</c> / <c>=&gt;</c> / <c>;</c>），再按三种形状判。
    /// </para>
    /// </remarks>
    private static (int Start, int End) MethodRange(
        IReadOnlyList<string> lines, int start, int end, Func<string, bool> pred)
    {
        for (var i = start; i <= end; i++)
        {
            if (!pred(lines[i]))
            {
                continue;
            }

            // 先吃掉签名本身：多行签名不带大括号，从命中那一行直接开始配平，
            // 会在第二行就把方法体判成空（见上面 remarks 里那条 W3.1 现读）。
            var head = i;
            while (head < end &&
                   !lines[head].TrimEnd().EndsWith(";") &&
                   !lines[head].Contains("=>") &&
                   !lines[head].Contains("{"))
            {
                head++;
            }

            // 单行表达式体（`=> Callbacks.Remove(control);`）：方法体就这一行。
            if (lines[head].TrimEnd().EndsWith(";"))
            {
                return (i, head);
            }

            // 跨行表达式体：一直吃到分号那一行。
            if (lines[head].Contains("=>"))
            {
                var tail = head;

                while (tail <= end && !lines[tail].TrimEnd().EndsWith(";"))
                {
                    tail++;
                }

                return (i, tail);
            }

            // 块体：按大括号配平算。`    {` 独占一行是这里的写法，
            // 按"缩进 4 就是下一个成员"判会立刻终止，把方法体判成空。
            var depth = 0;
            var stop = end;
            for (var j = head; j <= end; j++)
            {
                depth += Balance(lines[j]);

                if (depth <= 0 && j > head)
                {
                    stop = j;
                    break;
                }
            }

            return (i, stop);
        }

        return (-1, -1);
    }

    /// <summary>一行里花色括号的净值（注释行不参与，免得注释里的括号把配平带偏）。</summary>
    private static int Balance(string line)
    {
        if (line.TrimStart().StartsWith("//"))
        {
            return 0;
        }

        var depth = 0;
        foreach (var ch in line)
        {
            if (ch == '{')
            {
                depth++;
            }
            else if (ch == '}')
            {
                depth--;
            }
        }

        return depth;
    }

    /// <summary>
    /// 每个装着四道闸的 <c>Dispatch</c>，里面的受控纠正必须站在
    /// <c>callback</c> 的早退<b>之前</b>。
    /// </summary>
    /// <remarks>
    /// <b>为什么必须对着源码扫，不能只靠仿真。</b>仿真 Link 进来的是
    /// <c>SelectionGate</c>（纯判据），<b>不是</b> <c>Handlers.Controls.cs</c>——
    /// 后者依赖 UWP 类型，连编译都不可能。于是"handler 里那句
    /// <c>if (callback is null) return;</c> 又挪回门口"这种退化，
    /// 254 项测试<b>一项都不会红</b>——做变异验证时亲眼撞上的：
    /// 前两个变异变红，第三个（就是这一条）只能原地跳过。
    /// 仿真绿着，真代码却在漏，靠再多仿真也补不上，只能看源码。
    /// <para>
    /// 这条锁的是一件很容易被"顺手"弄丢的事：受控纠正兑现的是"这个属性由 state
    /// 说了算"的承诺，<b>与有没有人监听无关</b>。把它写成"有人监听才纠正"，
    /// 同一种吞法就会在两种页面上给出两个不同的结论。
    /// </para>
    /// </remarks>
    private static void RestoreIsNotGatedOnListener()
    {
        var violations = new List<string>();
        var sawSite = false;

        foreach (var path in SourceFiles())
        {
            var lines = File.ReadAllLines(path);

            for (var i = 0; i < lines.Length; i++)
            {
                if (!lines[i].Contains("SelectionRestore.Schedule("))
                {
                    continue;
                }

                sawSite = true;

                // 往上找最近的那个方法头，确认这是个 dispatch 而不是别的东西。
                var head = i;
                while (head > 0 && !lines[head].Contains("private static void Dispatch"))
                {
                    head--;
                }

                if (head == 0 && !lines[0].Contains("Dispatch"))
                {
                    violations.Add($"{Path.GetFileName(path)}:{i + 1} 找不到所属的 Dispatch");
                    continue;
                }

                // 纠正必须走纯判据，不能就地写一个 `verdict == CancelTransient`：
                // 就地写一份等于把"该纠正哪一道"这件关系到全部 Selector 的事
                // 复制成了 N 份，改一处漏一处。
                var usedPolicy = false;
                for (var j = head; j <= i; j++)
                {
                    if (lines[j].Contains("ShouldRestoreAfterSuppress("))
                    {
                        usedPolicy = true;
                    }
                }

                if (!usedPolicy)
                {
                    violations.Add(
                        $"{Path.GetFileName(path)}:{i + 1} 纠正没走 SelectionGate 的纯判据");
                }

                // 这一段之间不许再有 callback 早退。
                for (var j = head; j <= i; j++)
                {
                    if (lines[j].Contains("if (callback is null)"))
                    {
                        violations.Add(
                            $"{Path.GetFileName(path)}:{j + 1} 纠正之前有 callback 早退" +
                            "（受控承诺被绑到有没有人监听上了）");
                    }
                }
            }
        }

        Program.Check(
            "纠正站点存在（含句型误配时的报警）",
            sawSite,
            "一处都没扫到 —— 改判刑名或换写法会让这条契约悄悄失聪");

        Program.Check(
            "受控纠正不受「有没有人监听」影响（" +
            string.Join("、", SourceFiles().Select(f => Path.GetFileName(f))) + "）",
            violations.Count == 0,
            violations.Count == 0 ? null : string.Join("；", violations));
    }

    // ── 第四道：写了受控属性的类，不许没有回声登记 ──────────────────────

    /// <summary>
    /// 受控属性写回 ↔ 回执通道。
    /// 左侧是"会被写下去的属性"，右侧是这个类里<b>"写下去会有事件回调出去"</b>的文本证据。
    /// </summary>
    /// <remarks>
    /// <b>为什么两侧都要有才管。</b>只查"写了属性"会误报一大片：
    /// <c>TextBlockHandler</c> 写 <c>Text</c>、<c>ExpanderHandler</c> 写
    /// <c>IsExpanded</c>，但这两个属性<b>没有回执通道</b>（元素上根本没有对应的
    /// 变更回调），写下去不会冒成用户输入，自然不需要回声抑制。
    /// 只查"有事件订阅"也不行：那会把所有只订阅不写回的 handler 都拉进来。
    /// </remarks>
    private static readonly (string Property, string Channel)[] EchoProne =
    {
        // 右侧一律要"订阅的证据"，不是"出现过这个词"。
        // `Visibility.Collapsed` 里也有 Collapsed，事件名里也有 SelectionChanged
        // 出现在别的上下文里——只认 `\s*+=`（真订阅）或 Rebind*（订阅被收进的那个助手）。
        ("SelectedIndex", @"SelectionChanged\s*\+="),
        ("SelectedItem", @"SelectionChanged\s*\+="),
        // ToggleSplitButton 是 WinUI 2 的控件，不继承 UWP 的 ToggleButton：
        // 它没有 Checked / Unchecked，回执只有一个 IsCheckedChanged。
        // 菜单里那两种可勾选项更极端：ToggleMenuFlyoutItem / RadioMenuFlyoutItem
        // 连 IsCheckedChanged 都没有（官方只给 Click），值只能从 Click 里回读——
        // 所以 Click 也得算 IsChecked 的回执通道，否则这一族会整族掉出第四道视野。
        ("IsChecked", @"\bChecked\s*\+=|\bUnchecked\s*\+=|RebindCheckBox|IsCheckedChanged\s*\+=|\bClick\s*\+="),
        ("IsOn", @"Toggled\s*\+="),
        ("Text", @"TextChanged\s*\+=|RebindTextChanged"),
        ("Password", @"PasswordChanged\s*\+="),
        ("Value", @"ValueChanged\s*\+=|RebindSlider"),
        // Expander 的回执通道是**依赖属性监视**，不是 Expanding/Collapsed 事件：
        // WinUI 2 的 Expander 源码不在本地参考树里，那两个事件在"框架写入"和
        // "用户点击"两条路径上分别抛不抛，本地无从确认（Toolkit 的 SettingsExpander
        // 就有前科：Expanded/Collapsed 声明了却没人抛）。RegisterPropertyChangedCallback
        // 的判据来自 DependencyObject 自己的语义，不需要猜。加这条通道时
        // 必须连它一起认，否则新的受控站点会整体掉出第四道视野（ItemsView 那次同形）。
        ("IsExpanded", @"\bExpanding\s*\+=|\bExpanded\s*\+=|\bCollapsed\s*\+=|RegisterPropertyChangedCallback\s*\("),
        // 日期与时间：DatePicker / CalendarDatePicker 都写 Date 并订阅 DateChanged，
        // TimePicker 写 Time 并订阅 TimeChanged。写回同样会同步抛事件，是同一个回声问题。
        ("Date", @"DateChanged\s*\+="),
        ("Time", @"TimeChanged\s*\+="),
        // 浮层与取值补完：TeachingTip 写 IsOpen 会同步抛 Closed（参数固定是 false），
        // ColorPicker 写 Color 会同步抛 ColorChanged。两个都是同一个回声问题。
        ("IsOpen", @"Closed\s*\+="),
        ("Color", @"ColorChanged\s*\+="),
        // 视图切换补完：SemanticZoom 写 IsZoomedInViewActive 会抛 ViewChangeCompleted
        // （异步到的那一发按 EchoGuard 的既定取舍处理）；PipsPager 写
        // SelectedPageIndex 会抛 SelectedIndexChanged —— 属性名与事件名不对称是官方的。
        ("IsZoomedInViewActive", @"ViewChangeCompleted\s*\+="),
        ("SelectedPageIndex", @"SelectedIndexChanged\s*\+="),
        // NavigationView 的面板开合。这一条是本轮才成立的：以前元素上没有回调，
        // 只能登记成非受控（见 UncontrolledByDesign 的原位注释）；现在
        // <c>NavigationViewElement.OnPaneOpenChanged</c> 有了，handler 也真接住了回执。
        // <b>通道只认 <c>RegisterPropertyChangedCallback</c>，不认 PaneOpened / PaneClosed
        // 那两个事件订阅</b>——这不是随手挑的写法，是官方的机制选择
        // （<c>Element.NavigationView.cs:39-50</c>，issue #916：被取消的 PaneClosing 之后
        // DP 仍停在请求值，而那两个事件要等动画走完才到；本仓的论证在
        // Handlers.Controls.cs 的 <c>PaneWatch</c> 注释里）。把事件留在通道里就等于
        // 允许以后有人退回事件订阅还照样转绿，所以这里<b>故意只留一条</b>：
        // 换成事件 → 第四道立刻看不见这个站点 → 反向判据"这条登记还承重吗"跟着报死。
        // 注意 SplitView 的 IsPaneOpen <b>仍然不是受控的</b>（元素没回调、handler 既没订阅
        // 也没监属性），这道按"同一个类块里既有写入又有通道"取站点，两个类因此自然分开。
        // 抑制与否是另一件事：这一族的开合回声刻意<b>不</b>罩窗，理由写在
        // Handlers.Controls.cs 的 Rebind 里（issue #916 那条收敛论证）。
        ("IsPaneOpen", @"RegisterPropertyChangedCallback\s*\("),
    };

    /// <summary>
    /// 控件<b>自己会改</b>的属性全集：用户一交互它就变了，所以写回有可能冒成用户输入。
    /// </summary>
    /// <remarks>
    /// 这份清单是<b>手写的</b>，因此它自己也需要一道闸——
    /// 否则以后新增一个 `IsPaneOpen` 那样的属性，第四道契约照样一声不吭
    /// （这正是 ListView / GridView 静默两个版本的成因）。
    /// 闸就是 <see cref="EchoProneCoversEveryWrite"/>。
    /// 只列"用户能改"的：<c>IsEnabled</c> 之类用户改不动的进不来，
    /// 进来就会把每个写它的 handler 都拖进契约视野。
    /// </remarks>
    private static readonly string[] UserEditable =
    {
        "SelectedIndex", "SelectedItem", "IsChecked", "IsOn", "IsExpanded",
        "IsPaneOpen", "IsSelected", "Text", "Password", "Value", "Date", "Time",
        // 浮层与取值补完：用户轻 dismiss / 点关闭按钮会改 IsOpen；拖光谱会改 Color。
        "IsOpen", "Color",
        // 视图切换补完：捏合 / 点缩小键会改 IsZoomedInViewActive；点小点或翻页按钮
        // 会改 SelectedPageIndex。
        "IsZoomedInViewActive", "SelectedPageIndex",
    };

    /// <summary>
    /// 刻意<b>不受控</b>的属性（<c>defaultValue</c> 语义）：元素上没有对应的变更回调，
    /// 框架无从得知用户动过它，因此不需要回声登记。
    /// </summary>
    /// <remarks>
    /// 与"漏登记"的区别就在这份登记里：写进来的是决定，没写进来的是遗漏。
    /// 想把它变成真受控，得先在 Element / 工厂上加回调参数，那时它就该进
    /// <see cref="EchoProne"/>，并<b>同时</b>从这儿删掉。
    /// <para>
    /// <b>这份名单目前没有承重条目，这一点要说明白。</b>唯一还留在里面的
    /// <c>RouteChanged</c> 只在"源码里出现 <c>.RouteChanged =</c> 且这个名字在
    /// <see cref="UserEditable"/> 里"时才会被查到，两个条件今天都不成立
    /// （仓库里只有 <c>handle.RouteChanged += ...</c> 这种订阅写法）。所以它现在
    /// 是<b>决定记录</b>，不是闸；<see cref="UncontrolledByDesign"/> 这一族真正的
    /// 承重检查在 <see cref="EchoProne"/> 那一侧（逐条撤登记，四种判据必须跟着变）。
    /// 以前这里有一条只查 IsPaneOpen 的聚合反向对照，它把"名单里恰好只有一个
    /// 被写到的名字"当成了"整份名单都在干活"——那条已经跟着 IsPaneOpen 升成
    /// 真受控一起换掉了。
    /// </para>
    /// </remarks>
    private static readonly (string Property, string Reason)[] UncontrolledByDesign =
    {
        // IsPaneOpen 从前登记在这里（"NavigationView 工厂没有开合回调参数"）。
        // 那句话现在只对上 SplitView，对 NavigationView 已经不成立：元素加了
        // OnPaneOpenChanged，handler 订阅了 PaneOpened / PaneClosed。按这份登记
        // 自己的规矩（"想把它变成真受控……那时它就该进 EchoProne，并同时从这儿删掉"），
        // 它已经搬进 EchoProne。SplitView 那一侧不需要在这里留名：它没有通道，
        // 第四道按类块取站点，压根进不了视野。
        // IsExpanded 已改为真受控（ExpanderHandler 用 RegisterPropertyChangedCallback 盯
        // IsExpanded 依赖属性；SettingsExpander 仍不受控——它的 Expanded/Collapsed 是死事件，
        // tools/ctk-ref/SettingsExpander.Events.cs:12、17 声明了却没人抛），所以这份登记里不再保留它。
        // NavigationHandle.RouteChanged 是 UseNavigation 订阅的"框架内部重渲染信号"，
        // 不是往控件上写用户可改属性：官方把它定义成 internal 事件，专供宿主挂重渲染
        // （见官方 src/Reactor/Core/Navigation/NavigationHandle.cs 与 UIThreadMarshal
        // 的 issue #212/#234 契约）。它既不抛"用户改了控件"的事件，也不存在回执通道，
        // 所以"被当成用户输入"这条风险在这条路径上不成立。
        ("RouteChanged", "官方 internal 事件，专供框架挂重渲染用；不写控件、不抛用户事件，无回执通道"),
    };

    /// <summary>
    /// 第七道用：<c>X.Y =</c> 里的 <c>X</c> 只有被声明成这些类型，才算"往控件上写"。
    /// </summary>
    /// <remarks>
    /// 少了这一层，<c>hook.Value = x</c>（<c>Core/RenderContext.cs</c>）和
    /// <c>box.Value = x</c>（<c>Internal/WeakTable.cs</c> 的弱引用盒子）都会被算成
    /// 受控属性写回，真违约淹在一堆误报里。
    /// </remarks>
    private static readonly string[] ControlTypes =
    {
        "UIElement", "FrameworkElement", "Control", "ContentControl", "Panel",
        "TextBlock", "TextBox", "PasswordBox", "RichEditBox", "AutoSuggestBox",
        "ComboBox", "ListBox", "ListView", "GridView", "FlipView", "Pivot",
        "CheckBox", "RadioButton", "RadioButtons", "ToggleSwitch", "Slider",
        "Button", "HyperlinkButton", "RepeatButton", "ToggleButton",
        "BreadcrumbBar", "NavigationView", "Expander", "SettingsExpander",
        "NumberBox", "RatingControl", "ColorPicker", "SplitView", "TabView",
        "ScrollViewer", "DatePicker", "TimePicker", "CalendarDatePicker", "InfoBar",
        // 浮层与双窗格补完：两个都是 WinUI 2 控件，落点与上面那批同形。
        "TeachingTip", "TwoPaneView",
    };

    /// <summary>
    /// 第七道的登记表：<b>handler 之外</b>写用户可改属性的地方，一处一条。
    /// </summary>
    /// <remarks>
    /// <c>AnchorMethod</c> + <c>AnchorPattern</c> 是"靠什么中和这件事"的落点：
    /// 契约会去那个方法体里找这段正则，找不到就报警。这样"登记了但没修"藏不住，
    /// 而后来人改动那段代码时也会被顶回来。
    /// </remarks>
    private static readonly (string File, string Property, string Receiver,
        string? AnchorMethod, string? AnchorPattern, string Reason)[] OutsideWriteLedger =
    {
        // TextBlock 改 Text 不抛任何事件，没有回执通道，也就不存在"被当成用户输入"
        // 这条路。锚点写的是"唯一的文本订阅入口只认 TextBox"——若哪天给 TextBlock
        // 也接上回执，这条理由就不成立了，登记得跟着变。
        ("Internal/Localization.cs", "Text", "TextBlock", "RebindTextChanged",
            @"RebindTextChanged\(TextBox",
            "TextBlock 没有文本回执通道（改 Text 不抛事件），写它是纯展示，不构成回声问题"),

        // 真洞口：ApplyUid 排在 Build 最后（订阅之后），它写 Text 会抛一次没有回声
        // 登记的 TextChanged。靠 RebindTextChanged 闭包里那道"挂载期不承认"中和。
        ("Internal/Localization.cs", "Text", "TextBox", "RebindTextChanged",
            @"PropWriter\.IsMounting\s*\|\|\s*!textBox\.IsLoaded",
            "挂载期写入发生在订阅之后，由 RebindTextChanged 的「挂载期/未 Loaded 不承认」拦住"),
    };

    /// <summary>
    /// 反向对照：这一半的扫描器必须能抓到"写了受控属性却完全没有回声登记"的类。
    /// </summary>
    /// <remarks>
    /// 前三道契约守的都是"<b>已经登记</b>的回声要有人领"——
    /// <c>LifetimeViolations</c> 开头那句 <c>if (expected.Count == 0) continue;</c>
    /// 就是明证：<b>压根没登记的类直接被跳过</b>。
    /// 于是"照抄了一份受控属性却压根没接回声抑制"这种漏法，前三道<b>一道都看不见</b>——
    /// ListView / GridView 就是这样静静地躺在仓库里两个大版本的。
    /// 这一半补的就是这个洞。
    /// </remarks>
    private static void GuardedSiteScannerCaughtViolation()
    {
        var noGuard = DemoSite(DemoSiteFlaw.NoGuard);
        var noChannel = DemoSite(DemoSiteFlaw.NoChannel);
        var healthy = DemoSite(DemoSiteFlaw.None);

        Program.Check(
            "写了受控属性却没有回声登记的类必须被抓出来",
            ControlledWriteViolations(noGuard).Count > 0,
            "明知有病的样本却被判合格 → 第四道契约没在看");

        Program.Check(
            "写了属性但没有回执通道的类不应被误报（如 TextBlock 写 Text）",
            ControlledWriteViolations(noChannel).Count == 0,
            string.Join("；", ControlledWriteViolations(noChannel)));

        Program.Check(
            "合格的类不应被误判",
            ControlledWriteViolations(healthy).Count == 0,
            string.Join("；", ControlledWriteViolations(healthy)));

        MutationsOfRealGuardedSites();
    }

    /// <summary>
    /// <b>拿真实源码开刀。</b>逐个把受控站点里的 <c>Expect</c> / <c>Consume</c> /
    /// <c>Forget</c> 抹掉一行，要求扫描器<b>指名道姓</b>地报警。
    /// </summary>
    /// <remarks>
    /// 与前一节那 22 处变异的差别：那一节证明"扫描器认得这些形状"，
    /// 这一节证明"<b>现在这份源码里每一个受控站点都在它的视野内</b>"。
    /// 后者尤其要紧——<c>ItemsViewHandler</c> 曾经因为 <c>abstract</c> 不被识别
    /// 而整体失踪（见 <see cref="TopClass"/> 的注释），合成样本对此一声不吭。
    /// </remarks>
    private static void MutationsOfRealGuardedSites()
    {
        var files = SourceFiles();
        var missed = new List<string>();
        var mutations = 0;

        foreach (var path in files)
        {
            var raw = new List<string>(File.ReadAllLines(path));
            var sites = Sites(raw);

            foreach (var site in sites)
            {
                foreach (var token in new[] { "Expect", "Consume", "Forget" })
                {
                    // 抹掉这个类里该 token 的<b>全部</b>出现：只抹一处的话，
                    // 同一属性在 Mount / Update 各登记一次的类（如 NavigationView）
                    // 还剩一处，判据本来就该判它合格——那是规则对，不是扫描器瞎。
                    var victims = new List<int>();
                    for (var i = site.Start; i <= site.End; i++)
                    {
                        if (Regex.IsMatch(raw[i], token + @"\("))
                        {
                            victims.Add(i);
                        }
                    }

                    if (victims.Count == 0)
                    {
                        missed.Add($"{Path.GetFileName(path)} {site.Name}：找不到 {token} 可变异");
                        continue;
                    }

                    var broken = new List<string>(raw);
                    foreach (var victim in victims)
                    {
                        broken[victim] = Indent(raw[victim]) + "// 变异：这一行的 " + token + " 被抹掉";
                    }

                    mutations++;

                    if (!ControlledWriteViolations(broken).Exists(
                            v => v.Contains(site.Name, StringComparison.Ordinal) &&
                                 v.Contains(token, StringComparison.Ordinal)))
                    {
                        missed.Add(
                            $"{Path.GetFileName(path)}:{victims[0] + 1}（共 {victims.Count} 行）" +
                            $" 抹掉 {site.Name} 的 {token} 没报警");
                    }
                }
            }
        }

        Program.Check(
            $"受控站点逐行变异，每处都要指名报警（{mutations} 处）",
            mutations >= 12 && missed.Count == 0,
            missed.Count == 0
                ? null
                : $"{missed.Count} 处变异溜过去了：" + Environment.NewLine + string.Join(Environment.NewLine, missed));
    }

    private static void EveryControlledWriteIsGuarded()
    {
        var files = SourceFiles();
        var violations = new List<string>();
        var sites = 0;

        foreach (var path in files)
        {
            sites += Sites(File.ReadAllLines(path)).Count;

            foreach (var violation in ControlledWriteViolations(File.ReadAllLines(path)))
            {
                violations.Add($"{Path.GetFileName(path)}  {violation}");
            }
        }

        Program.Check(
            $"定位到受控站点（扫描 {files.Count} 个文件，命中 {sites} 个）",
            sites >= 12,
            "命中的站点数骤降 = 改了正则或换了写法，这条契约正在悄悄失聪");

        Program.Check(
            "每个写了受控属性又有回执通道的类，回声三件套齐全",
            violations.Count == 0,
            violations.Count == 0
                ? null
                : $"{violations.Count} 处：" + Environment.NewLine + string.Join(Environment.NewLine, violations));

        ReadmeSiteCountMatches(sites);
    }

    /// <summary>
    /// README 里那个"受控站点数"必须和源码扫描出来的对上。
    /// </summary>
    /// <remarks>
    /// README 是<b>打进 NuGet 包</b>的（`PackageReadmeFile`），也就是会发到 nuget.org 上。
    /// 而这类"共有几处"的数字，写下来的那一刻就开始变旧 ——
    /// 它曾经写着 7 处，实际已经是 12 处了，中间差了好几个版本的修复。
    /// 所以这里的要求不是"记得顺手改 README"，而是<b>让测试去对</b>：
    /// README 里留一个机器可校验的标记，数字和扫描结果不一致就红。
    /// </remarks>
    private static void ReadmeSiteCountMatches(int sites)
    {
        var root = RepoRoot();

        if (root is null)
        {
            return;
        }

        var path = Path.Combine(root, "Reactor.uwp", "README.md");

        if (!File.Exists(path))
        {
            Program.Check("README 里的受控站点数与扫描结果一致", false, "找不到 Reactor.uwp/README.md");
            return;
        }

        var text = File.ReadAllText(path);
        var claimed = SiteCountIn(text);

        Program.Check(
            "README 里留了机器可校验的受控站点数标记",
            claimed >= 0,
            "README 里没有 <!-- CONTROLLED-SITES: N --> —— 这个数会随包发到 nuget.org，不能靠人记着改");

        if (claimed < 0)
        {
            return;
        }

        Program.Check(
            $"README 里的受控站点数与源码扫描一致（README {claimed} / 扫出 {sites}）",
            claimed == sites,
            $"README 写 {claimed}，源码扫出 {sites} —— 新增或删掉受控站点时同步改 README 里那个标记");

        // 反向对照：把 README 里的数改掉，上面那条必须红。
        // 没有这一半，"标记存在 + 数字恰好对上"有可能只是运气。
        var mutated = Regex.Replace(
            text, @"(CONTROLLED-SITES:\s*)\d+", "${1}" + (sites + 1).ToString("D", null));

        Program.Check(
            "把 README 里的数改掉，这条校验必须红",
            SiteCountIn(mutated) != sites,
            "改了 README 里的数字也照样绿 —— 那这条校验是摆设");
    }

    /// <summary>从 README 文本里读出标记中的站点数；没有标记返回 -1。</summary>
    private static int SiteCountIn(string text)
    {
        var m = Regex.Match(text, @"CONTROLLED-SITES:\s*(\d+)");

        return m.Success ? int.Parse(m.Groups[1].Value) : -1;
    }

    /// <summary>
    /// 第五道：<see cref="EchoProne"/> 与 <see cref="UncontrolledByDesign"/> 合起来
    /// 必须<b>盖住源码里每一个"用户可改属性"的写回点</b>。
    /// </summary>
    /// <remarks>
    /// 前四道守的都是"清单里的东西对不对"，这一道守的是<b>清单本身</b>。
    /// 手写清单的失效方式和手写正则一样是寂静的：漏一个属性，
    /// 那个属性上的所有 bug 从此隐身，而且没有任何一条测试会红。
    /// 所以这里把"清单完整性"也做成一条会红的断言，并拿真实源码变异自证。
    /// </remarks>
    private static void EchoProneCoversEveryWrite()
    {
        var files = SourceFiles();
        var unknown = new List<string>();
        var mutations = 0;
        var missed = new List<string>();

        foreach (var path in files)
        {
            unknown.AddRange(UnknownControlledWrites(File.ReadAllLines(path), path));

            // 真实源码变异：往每个文件的第一个类块里塞一个<b>没登记</b>的写回点，
            // 扫描器必须在那一行上报警。塞的是 IsSelected —— 用户可改，
            // 但当前没有任何 handler 写它，正好当探针。
            var raw = new List<string>(File.ReadAllLines(path));
            var blocks = ClassBlocks(StripComments(raw));

            if (blocks.Count == 0)
            {
                continue;
            }

            var open = BodyOpen(raw, blocks[0].Start);

            if (open < 0)
            {
                continue;
            }

            var mutated = new List<string>(raw);
            mutated.Insert(open + 1, "        control.IsSelected = next.IsSelected;");
            mutations++;

            if (UnknownControlledWrites(mutated, path).Count == 0)
            {
                missed.Add($"{Path.GetFileName(path)}:{open + 2} 塞进去的 IsSelected 没人管");
            }
        }

        Program.Check(
            "用户可改的属性要么进了 EchoProne、要么显式登记为不受控",
            unknown.Count == 0,
            unknown.Count == 0
                ? null
                : $"{unknown.Count} 处没人认领：" + Environment.NewLine + string.Join(Environment.NewLine, unknown));

        Program.Check(
            $"真实源码里冒出一个没登记的用户可改属性，必须报警（{mutations} 处）",
            mutations >= 7 && missed.Count == 0,
            missed.Count == 0
                ? null
                : $"{missed.Count} 处溜过去了：" + Environment.NewLine + string.Join(Environment.NewLine, missed));

        // 反向对照的另一半：登记条目都得承重。
        // <b>这一处从前只查 IsPaneOpen 一条</b>——那时它是
        // <see cref="UncontrolledByDesign"/> 里唯一真被源码写到的名字，"整份拿掉它
        // 必须冒红"就等于逐条查。本轮 IsPaneOpen 升成真受控（元素加了
        // <c>OnPaneOpenChanged</c>、handler 订阅了 PaneOpened / PaneClosed），
        // 那句话本身就成了只能量旧形状的尺子：拿掉登记也不再冒红，因为认领它的
        // 换成了 <see cref="EchoProne"/>。于是这里换成<b>逐条</b>查 EchoProne，
        // 并把"登记条目是死的"这一类问题一律判红。
        var dead = new List<string>();

        foreach (var (property, channel) in EchoProne)
        {
            if (EchoProneEntryChangesAnything(property, files))
            {
                continue;
            }

            dead.Add($"{property}（通道 {channel}）：从 EchoProne 拿掉之后四种判据一条都没变 —— 这条登记是写上去好看的");
        }

        Program.Check(
            $"EchoProne 逐条承重：拿掉任何一条通道登记，四种判据里至少一种跟着变（{EchoProne.Length} 条）",
            dead.Count == 0,
            dead.Count == 0 ? null : string.Join(Environment.NewLine, dead));
    }

    /// <summary>
    /// 四种判据的读数：第四道的站点数与违约数、第五道的"没人认领"数、
    /// 第九道的"裸写非受控属性"数。
    /// </summary>
    private static (int Sites, int SiteViolations, int Unclaimed, int BareWrites) Judgments(
        IEnumerable<string> files)
    {
        var sites = 0;
        var siteViolations = 0;
        var unclaimed = 0;
        var bareWrites = 0;

        foreach (var path in files)
        {
            var raw = File.ReadAllLines(path);
            sites += Sites(raw).Count;
            siteViolations += ControlledWriteViolations(raw).Count;
            unclaimed += UnknownControlledWrites(raw, path).Count;
            bareWrites += UncontrolledWriteViolations(StripComments(raw)).Count;
        }

        return (sites, siteViolations, unclaimed, bareWrites);
    }

    /// <summary>
    /// 把 <paramref name="property"/> 那条通道登记临时换成一条<b>永不成立</b>的登记，
    /// 看四种判据里有没有任何一种跟着变。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 为什么要"换"不能"删"：<see cref="EchoProne"/> 是 <c>static readonly</c> 数组，
    /// 字段本身不能重新赋值，只有内容能原地改（这里没有反射那一条路）。替身用的是
    /// 名字 <c>"__unused__"</c>（<see cref="UserEditable"/> 里没这个名字，所以第五道
    /// 那条 <c>Array.Exists</c> 认不出它）+ 正则 <c>(?!x)x</c>（永不匹配），
    /// 二者合起来与"这一条不存在"等价。基线读数在同一个方法里现取，finally 原样放回。
    /// </para>
    /// <para>
    /// <b>第九道那条判据也要看。</b>一条通道登记的作用不只是"让第四道认这个站点"，
    /// 它还把这个属性从第九道的视野里摘出去（受控值归第四道管）。少了这一档，
    /// 一条只在第九道起作用的登记就会被误判成死的。
    /// </para>
    /// </remarks>
    private static bool EchoProneEntryChangesAnything(string property, List<string> files)
    {
        var index = Array.FindIndex(EchoProne, e => e.Property == property);

        if (index < 0)
        {
            return false;
        }

        var baseline = Judgments(files);
        var saved = EchoProne[index];
        var wasControlled = ControlledValues.Remove(property);

        EchoProne[index] = ("__unused__", "(?!x)x");

        try
        {
            return Judgments(files) != baseline;
        }
        finally
        {
            EchoProne[index] = saved;

            if (wasControlled)
            {
                ControlledValues.Add(property);
            }
        }
    }

    /// <summary>扫一份源码，列出"写了用户可改属性，但两处清单都没登记它"的地方。</summary>
    private static List<string> UnknownControlledWrites(
        IReadOnlyList<string> raw, string path)
    {
        var lines = StripComments(raw);
        var result = new List<string>();

        foreach (var (start, end, name) in ClassBlocks(lines))
        {
            var body = string.Join(Environment.NewLine, Block(lines, start, end));

            foreach (var property in UserEditable)
            {
                if (!Regex.IsMatch(body, @"\.\s*" + property + @"\s*=(?!=)"))
                {
                    continue;
                }

                if (Array.Exists(EchoProne, e => e.Property == property) ||
                    Array.Exists(UncontrolledByDesign, u => u.Property == property))
                {
                    continue;
                }

                result.Add(
                    $"{Path.GetFileName(path)}:{start + 1} {name} 写了 {property}，" +
                    "但 EchoProne 与 UncontrolledByDesign 里都没有它 —— " +
                    "要么它是真受控（该补登记与回声三件套），要么登记它为不受控并写明理由");
            }
        }

        return result;
    }

    /// <summary>类声明之后那个 `{` 的行号；找不着返回 -1。</summary>
    private static int BodyOpen(IReadOnlyList<string> raw, int classLine)
    {
        for (var i = classLine; i < raw.Count && i <= classLine + 3; i++)
        {
            if (raw[i].TrimEnd().EndsWith("{", StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>受控站点：类块里既有属性写回、又有回执通道的那些类。</summary>
    private static List<(int Start, int End, string Name)> Sites(IReadOnlyList<string> raw)
    {
        var lines = StripComments(raw);
        var result = new List<(int, int, string)>();

        for (var k = 0; k < ClassBlocks(lines).Count; k++)
        {
            var (start, end, name) = ClassBlocks(lines)[k];
            var body = string.Join(Environment.NewLine, Block(lines, start, end));

            foreach (var (property, channel) in EchoProne)
            {
                if (Regex.IsMatch(body, @"\.\s*" + property + @"\s*=(?!=)") &&
                    Regex.IsMatch(body, channel))
                {
                    result.Add((start, end, name));
                    break;
                }
            }
        }

        return result;
    }

    /// <summary>扫一份源码，返回违反"受控写回必须有回声登记"的条目。</summary>
    private static List<string> ControlledWriteViolations(IReadOnlyList<string> raw)
    {
        var lines = StripComments(raw);
        var violations = new List<string>();

        foreach (var (start, end, name) in ClassBlocks(lines))
        {
            var body = string.Join(Environment.NewLine, Block(lines, start, end));

            foreach (var (property, channel) in EchoProne)
            {
                if (!Regex.IsMatch(body, @"\.\s*" + property + @"\s*=(?!=)") ||
                    !Regex.IsMatch(body, channel))
                {
                    continue;
                }

                foreach (var token in new[] { "Expect", "Consume", "Forget" })
                {
                    if (Regex.IsMatch(body, @"\w+\." + token + @"\("))
                    {
                        continue;
                    }

                    violations.Add(
                        $"{name}：写了 {property} 且有回执通道，却没有 {token} —— " +
                        (token == "Expect"
                            ? "受控写回会冒出去当用户输入"
                            : token == "Consume"
                                ? "登记永远匹配不上，抑制形同虚设"
                                : "控件会被静态表钉住"));
                }
            }
        }

        return violations;
    }

    /// <summary>顶层类的行区间（<c>开始, 结束, 类名</c>）。</summary>
    private static List<(int Start, int End, string Name)> ClassBlocks(IReadOnlyList<string> lines)
    {
        var result = new List<(int, int, string)>();
        var starts = new List<(int Index, string Name)>();

        for (var i = 0; i < lines.Count; i++)
        {
            var m = TopClass.Match(lines[i]);
            if (m.Success)
            {
                starts.Add((i, m.Groups[1].Value));
            }
        }

        for (var k = 0; k < starts.Count; k++)
        {
            var end = k + 1 < starts.Count ? starts[k + 1].Index - 1 : lines.Count - 1;
            result.Add((starts[k].Index, end, starts[k].Name));
        }

        return result;
    }

    private static List<string> Block(IReadOnlyList<string> lines, int start, int end)
    {
        var block = new List<string>();

        for (var i = Math.Max(0, start); i <= end && i < lines.Count; i++)
        {
            block.Add(lines[i]);
        }

        return block;
    }

    /// <summary>
    /// 把注释行挖空（保留行号）。扫描器读的是"代码里有什么"，
    /// 注释里提到的 <c>Expanding/Collapsed</c> 之类不该被当成真的有订阅。
    /// </summary>
    // ── 第八道：写「会把受控值夹走」的相邻属性，必须在静默窗里写 ──────────

    /// <summary>会夹取受控值的相邻属性写入：<c>Minimum</c> / <c>Maximum</c>。</summary>
    private static readonly Regex RangeWrite =
        new(@"\.(Minimum|Maximum)\s*(?<![-+*/!=<>])=(?!=)", RegexOptions.Compiled);

    /// <summary>开窗那一行：<c>using (&lt;守卫&gt;.Silence(...))</c>。</summary>
    private static readonly Regex SilenceOpen = new(@"\.Silence\(", RegexOptions.Compiled);

    /// <summary>方法头（用于"往上回溯到哪儿为止"）。</summary>
    private static readonly Regex MethodHead =
        new(@"^\s{4,}(?:(?:private|internal|public|protected|static|sealed|override|virtual|async)\s+)+" +
            @"[\w<>\[\],\.\?]+\s+(\w+)\s*\(", RegexOptions.Compiled);

    /// <summary>这些"名字 + 括号"不是方法头，别把回溯提前掐断。</summary>
    private static readonly HashSet<string> NotAMethod =
        new(StringComparer.Ordinal) { "new", "if", "using", "return", "switch", "while", "foreach", "catch", "lock", "nameof", "throw" };

    private enum DemoRangeFlaw
    {
        None,
        NoWindow,
        HelperSilenced,
        HelperUnsilenced,
        HelperMountOnly,
        NoEchoGuard,
    }

    /// <summary>
    /// 第八道契约：写了<b>会把受控值夹走</b>的相邻属性（<c>Minimum</c> / <c>Maximum</c>），
    /// 那一笔必须在<b>静默窗</b>里。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 它守的是本版第 14 处：改区间会把受控值夹到新区间，那一发事件抛在
    /// <b>旧订阅还挂着</b>的时候（<c>Rebind</c> 在 <c>Update</c> 最后才退订），
    /// 而夹出来的值事先不知道 —— 只能靠"这段时间的事件都不是用户输入"来挡
    /// （<c>EchoGuard.Silence</c>），没法靠登记期望值。
    /// </para>
    /// <para>
    /// 判据刻意做简单：<b>从写入行往上回溯，先遇到窗就算合规，先遇到方法头就算违约</b>；
    /// 违约的那一方若是个辅助方法（如 <c>NumberBox</c> 的 <c>ApplyRange</c>），
    /// 改为检查它的<b>调用点</b>是否都在窗里。两种免检：
    /// <list type="bullet">
    ///   <item>类里没有 <c>EchoGuard</c>（<c>ProgressBar</c> / <c>ProgressRing</c> 也写
    ///         <c>Minimum</c>，但它们没有受控值回调）—— 没人接的那一发不归这条管；</item>
    ///   <item>调用点在 <c>Mount</c> 里 —— 那一刻订阅还没挂上，写了也没人听见
    ///         （与第 13 处"挂载期回执不承认"同一个理由）。</item>
    /// </list>
    /// </para>
    /// </remarks>
    private static void RangeWritesAreSilenced()
    {
        var files = SourceFiles();

        if (files.Count == 0)
        {
            Program.Check("定位到 handler 源码", false, "找不到 Reactor.uwp/Internal/Handlers.*.cs");
            return;
        }

        var violations = new List<string>();
        var sites = 0;

        foreach (var path in files)
        {
            var lines = StripComments(File.ReadAllLines(path));
            sites += RangeWritesInScope(lines);

            foreach (var violation in RangeWindowViolations(lines))
            {
                violations.Add($"{Path.GetFileName(path)}  {violation}");
            }
        }

        Program.Check(
            $"定位到会夹取受控值的写入点（扫描 {files.Count} 个文件，命中 {sites} 处）",
            sites >= 4,
            "命中的写入数骤降 = 改了正则或换了写法，这条契约正在悄悄失聪");

        Program.Check(
            "每一处会夹取受控值的写入都在静默窗里（或属于两种免检）",
            violations.Count == 0,
            violations.Count == 0
                ? null
                : $"{violations.Count} 处：{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");

        Program.Check(
            "合成样本：窗内写 → 不报警",
            RangeWindowViolations(DemoRange(DemoRangeFlaw.None)).Count == 0,
            "健康的样本也被判违约 —— 判据太宽");

        Program.Check(
            "合成样本：不开窗直接写 → 必须报警",
            RangeWindowViolations(DemoRange(DemoRangeFlaw.NoWindow)).Count == 1,
            "不开窗也照样绿 —— 这条契约是摆设");

        Program.Check(
            "合成样本：辅助方法被窗罩住的调用点 → 不报警",
            RangeWindowViolations(DemoRange(DemoRangeFlaw.HelperSilenced)).Count == 0,
            "NumberBox 那种『写在辅助方法里』的形状被误判");

        Program.Check(
            "合成样本：辅助方法的调用点没罩窗 → 必须报警",
            RangeWindowViolations(DemoRange(DemoRangeFlaw.HelperUnsilenced)).Count == 1,
            "只在辅助方法内部找窗 → 会漏掉真正的调用点");

        Program.Check(
            "合成样本：只在 Mount 里调用 → 不报警（那一刻还没有订阅者）",
            RangeWindowViolations(DemoRange(DemoRangeFlaw.HelperMountOnly)).Count == 0,
            "挂载期根本没有监听者在场，不该要求开窗");

        Program.Check(
            "合成样本：没有受控值的类（ProgressBar 形状）不该归这条管",
            RangeWindowViolations(DemoRange(DemoRangeFlaw.NoEchoGuard)).Count == 0,
            "把没有回执通道的控件也算进来 —— 会淹没真正的违约");

        MutationsOfRealSilenceWindows();
    }

    /// <summary>落在契约视野内的写入行数：有受控值（<c>EchoGuard</c>）且写了 Min / Max。</summary>
    private static int RangeWritesInScope(IReadOnlyList<string> lines)
    {
        var count = 0;

        foreach (var span in ClassSpans(lines))
        {
            if (!HasEchoGuard(lines, span))
            {
                continue;
            }

            count += IndicesOf(lines, RangeWrite).Count(i => i >= span.Start && i <= span.End);
        }

        return count;
    }

    private static List<string> RangeWindowViolations(IReadOnlyList<string> lines)
    {
        var violations = new List<string>();

        foreach (var span in ClassSpans(lines))
        {
            var writes = IndicesOf(lines, RangeWrite).Where(i => i >= span.Start && i <= span.End).ToList();

            if (writes.Count == 0 || !HasEchoGuard(lines, span))
            {
                continue;
            }

            // 同一个方法里的多处写入只报一次：要点是"这个方法没罩窗"，
            // 报两遍只是把同一个错误说两遍。
            var reported = new HashSet<string>(StringComparer.Ordinal);

            foreach (var i in writes)
            {
                if (SilencedBefore(lines, span.Start, i))
                {
                    continue;
                }

                var owner = EnclosingMethod(lines, i);

                // 挂载期还没有订阅者在场（与第 13 处同一个理由），写了也没人听见。
                if (owner == "Mount")
                {
                    continue;
                }

                // 辅助方法（如 NumberBox 的 ApplyRange）：改查它的调用点。
                // Update 本身不算辅助方法——它没有"调用点"可查，放行它等于放行一切。
                if (owner is not null && owner != "Update" &&
                    AllCallSitesSilenced(lines, span, owner))
                {
                    continue;
                }

                var key = $"{span.Name}/{owner}";

                if (!reported.Add(key))
                {
                    continue;
                }

                violations.Add(
                    $"{span.Name}  {owner ?? "（认不出所属方法）"}  第 {i + 1} 行：" +
                    $"{lines[i].Trim()} —— 没有静默窗");
            }
        }

        return violations;
    }

    /// <summary>
    /// 从这一行往上回溯：落进某个窗的<b>块里</b> → true；先遇到方法头 → false。
    /// </summary>
    /// <remarks>
    /// <b>"看见窗"不等于"被这个窗罩住"。</b>早先的判据是"往上先遇到窗就算合规"，
    /// 于是一个方法里有两道窗时，前面那道会把后面那道罩的写入<b>一并认领</b>：
    /// <c>NavigationView.Update</c> 里 <c>PaneDisplayMode</c> 的窗在前、
    /// <c>MenuItems</c> 的窗在后，删掉后者，扫描器照样判"罩住了"——
    /// 变异测试因此假绿（第九道把它逼出来了）。
    /// 现在改成算窗的<b>块范围</b>：写入行要真的落在 <c>using { … }</c> 之间。
    /// </remarks>
    private static bool SilencedBefore(IReadOnlyList<string> lines, int top, int index)
    {
        for (var i = Math.Min(index, lines.Count - 1); i >= top; i--)
        {
            int close;

            if (SilenceOpen.IsMatch(lines[i]))
            {
                // WindowClose 给的是块尾 } 的下一行，所以块内是 [i + 1, close - 1]。
                close = WindowClose(lines, i);
            }
            else if (RebuildOpen.IsMatch(lines[i]))
            {
                // 持续标记（Rebuilding.Set(…, true) … Set(…, false)）：与第十道的
                // InGuardBlock 同一个口径。第九道原本只认 Silence 窗，于是把
                // NavigationView 改用持续标记之后，它立刻报了两处假违约——
                // 那是这一道自己失聪，不是源码退步。
                close = lines.Count;

                for (var k = i + 1; k < lines.Count; k++)
                {
                    if (RebuildClose.IsMatch(lines[k]))
                    {
                        close = k;
                        break;
                    }
                }
            }
            else
            {
                if (IsMethodHead(lines[i]))
                {
                    return false;
                }

                continue;
            }

            if (index > i && index < close)
            {
                return true;
            }

            // 没罩住这一行就继续往前找更早的窗，别在这里就下结论。
        }

        return false;
    }

    /// <summary>
    /// 辅助方法（如 <c>ApplyRange</c>）的每个调用点：要么在窗里，要么在 <c>Mount</c> 里。
    /// </summary>
    private static bool AllCallSitesSilenced(
        IReadOnlyList<string> lines,
        (int Start, int End, string Name) span,
        string method,
        bool allowInitialize = false)
    {
        // 只排除"前面是单词字符"（免得 DemoFoo 被 Foo 命中）。
        // <b>不许</b>排除点前缀：<c>reconciler.PatchItems(…)</c> 这种带接收者的调用
        // 前面恰好是个点，排除掉就等于一条调用点都找不到 —— 那"调用点没罩窗"这一档
        // 直接失聪（第十道里真踩到了，参见 <see cref="AllCallSitesGuarded"/>）。
        var call = new Regex(@"(?<![\w])" + Regex.Escape(method) + @"\s*\(", RegexOptions.Compiled);
        var sites = 0;

        for (var i = span.Start; i <= span.End; i++)
        {
            if (!call.IsMatch(lines[i]))
            {
                continue;
            }

            if (IsMethodHead(lines[i]))
            {
                continue;   // 声明行本身
            }

            sites++;

            var owner = EnclosingMethod(lines, i);

            // <b>自递归不算一个新的调用点。</b>递归那一行发生在同一次调用的内部，
            // "这一层有没有罩窗"早在外层那次调用就判过了；把它当成一处裸调用点，
            // 等于要求所有递归辅助方法都在自己身上再开一道窗——而窗外的窗是空的。
            // 官方那两条填菜单的路径也是递归形状（<c>CreateNavItem :413-416</c>、
            // <c>ReconcileMenuItems :398-399</c>），所以这不是我们的发明。
            // 牙齿由样本自证：递归 + 外层有窗 → 不报警；递归 + 外层裸调 → 必须报警。
            if (owner == method)
            {
                continue;
            }

            // Initialize 也在挂载路径上：那一刻订阅还没挂上（第九道把这一档也放行）。
            var mounting = owner == "Mount" || (allowInitialize && owner == "Initialize");

            if (!mounting && !SilencedBefore(lines, span.Start, i))
            {
                return false;
            }
        }

        // 一个调用点都没有 = 这段辅助方法不写任何控件，谈不上漏窗。
        return true;
    }

    private static string? EnclosingMethod(IReadOnlyList<string> lines, int index)
    {
        for (var i = Math.Min(index, lines.Count - 1); i >= 0; i--)
        {
            var m = MethodHead.Match(lines[i]);

            if (m.Success && !NotAMethod.Contains(m.Groups[1].Value))
            {
                return m.Groups[1].Value;
            }
        }

        return null;
    }

    private static bool IsMethodHead(string line)
    {
        var m = MethodHead.Match(line);
        return m.Success && !NotAMethod.Contains(m.Groups[1].Value);
    }

    private static bool HasEchoGuard(IReadOnlyList<string> lines, (int Start, int End, string Name) span)
    {
        for (var i = span.Start; i <= span.End && i < lines.Count; i++)
        {
            if (lines[i].Contains("EchoGuard", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 反向对照，<b>两个方向</b>：删掉真源码里的窗要报警；只把窗<b>挪到写入之后</b>
    /// 也要报警——后者证明这条契约盯的是<b>位置</b>，不是"类里有没有 <c>Silence</c>"。
    /// </summary>
    private static void MutationsOfRealSilenceWindows()
    {
        var files = SourceFiles();
        var mutations = 0;
        var missed = new List<string>();

        foreach (var path in files)
        {
            var lines = StripComments(File.ReadAllLines(path));

            for (var i = 0; i < lines.Count; i++)
            {
                if (!SilenceOpen.IsMatch(lines[i]))
                {
                    continue;
                }

                // 两道判据各管一段视野，变异也要分派清楚：
                // 罩的是 Minimum / Maximum → 第八道必须报警；
                // 其余（第九道把视野泛化到"任何非受控属性"）→ 第九道必须报警。
                // 不分派的话，新增的那些窗会让第八道"没报警"—— 但它本来就不该管它们。
                var close = WindowClose(lines, i);
                var isRange = IsRangeWindow(lines, i, close);
                var before9 = UncontrolledWriteViolations(lines).Count;

                var deleted = new List<string>(lines);
                deleted.RemoveAt(i);
                mutations++;

                if (isRange && RangeWindowViolations(deleted).Count == 0)
                {
                    missed.Add($"{Path.GetFileName(path)}  第 {i + 1} 行 删掉窗后第八道没报警：{lines[i].Trim()}");
                }

                if (UncontrolledWriteViolations(deleted).Count <= before9)
                {
                    missed.Add($"{Path.GetFileName(path)}  第 {i + 1} 行 删掉窗后第九道没多报：{lines[i].Trim()}");
                }

                // 挪到窗<b>关掉之后</b>（块尾那个大括号的后面）——必须落在写入之后，
                // 否则"挪了"和"没挪"没区别，这一向的对照就是假的。
                var moved = new List<string>(lines);
                moved.RemoveAt(i);
                moved.Insert(Math.Min(close, moved.Count), lines[i]);
                mutations++;

                if (isRange && RangeWindowViolations(moved).Count == 0)
                {
                    missed.Add($"{Path.GetFileName(path)}  第 {i + 1} 行 窗挪到写入之后第八道没报警：{lines[i].Trim()}");
                }

                if (UncontrolledWriteViolations(moved).Count <= before9)
                {
                    missed.Add($"{Path.GetFileName(path)}  第 {i + 1} 行 窗挪到写入之后第九道没多报：{lines[i].Trim()}");
                }
            }
        }

        Program.Check(
            $"删掉 / 挪动真源码里的静默窗都必须报警（{mutations} 处）",
            mutations >= 4 && missed.Count == 0,
            missed.Count == 0
                ? null
                : $"{missed.Count} 处溜过去了：{Environment.NewLine}{string.Join(Environment.NewLine, missed)}");
    }

    // ── 第九道：有受控值的 handler 里，写「非受控属性」要么在窗里、要么登记为惰性 ──

    /// <summary>
    /// 已知<b>不会牵动受控值</b>的属性写入：换了它们，控件不会因此把受控值改掉，
    /// 也就不会有「不是用户动的」那一发事件冒出来。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>这份清单是第八道的泛化。</b>第八道只认 <c>Minimum</c> / <c>Maximum</c>
    /// 两个名字，于是 <c>SelectionMode</c>、<c>MaxLength</c>、<c>GroupName</c> 这些
    /// 同样会牵动受控值的写入<b>一条都进不了视野</b>—— 按名字认，漏掉的是名单之外的
    /// 全部。第九道把判据反过来：<b>默认全管，豁免要登记</b>。
    /// 以后新增一处属性写入，这条契约会先红，逼出一句"它会不会牵动受控值"的答复。
    /// </para>
    /// <para>
    /// 登记一条的门槛：<b>说得出它为什么改不动受控值</b>。说不出就不登记，开窗——
    /// 窗在"永远没等到事件"时的代价是零，漏罩则是一发假回调，代价不对称。
    /// </para>
    /// <para>
    /// <b>按（类名, 属性名）记，不按属性名记。</b>第十道一开始就是这么记的，
    /// 第九道却只记属性名——于是 `Header` 一旦登记，<b>十二个</b> handler 里写
    /// `Header` 的地方全被免掉，包括那些"这里的 Header 其实牵动受控值"的。
    /// 同一个属性在 A 控件上是标签、在 B 控件上是整棵子树（`Content` 就是：
    /// CheckBox 上是文字、NavigationView 上是当前页面），按名字记等于把两种语义
    /// 混成一条豁免。现在按对记，并且
    /// <see cref="EveryInertRegistrationIsLoadBearing"/> 逐条验证它<b>真的承重</b>——
    /// 登记了一条没人用的豁免，那条检查会红。
    /// </para>
    /// </remarks>
    private static readonly (string Class, string Property, string Reason)[] InertByDesign =
    {
        ("TextBoxHandler", "Header", "只换标题文本；控件不会因为换了标题而改 Text"),
        ("TextBoxHandler", "PlaceholderText", "只换占位文本；同上"),
        ("CheckBoxHandler", "Content", "这里是标签文字；换标签不动 IsChecked（ToggleButton 的选中态与 Content 无耦合）"),
        ("ComboBoxHandler", "Header", "只换标题文本；不改 SelectedIndex"),
        ("ComboBoxHandler", "PlaceholderText", "只换占位文本；同上"),
        ("ComboBoxHandler", "IsEditable",
            "可编辑是<b>模式开关</b>（收起态的框变成输入框）；官方把打的字放在另一个属性（Text）上，"
            + "SelectedIndex 仍是下标——至于「下标后来变了」，那一次的作者是用户敲的字，不是这里这一笔"),
        ("ComboBoxHandler", "IsTextSearchEnabled",
            "只决定敲字时跳不跳到匹配项；关掉它<b>不改</b>当前 SelectedIndex，列表也不动"),
        ("ToggleSwitchHandler", "Header", "只换标题文本；不改 IsOn"),
        ("ToggleSwitchHandler", "OnContent", "开态文字；换文字不动 IsOn"),
        ("ToggleSwitchHandler", "OffContent", "关态文字；同上"),
        ("RadioButtonHandler", "Content", "这里是标签文字；换标签不动 IsChecked"),
        ("RadioButtonsHandler", "Header", "只换标题文本；不改 SelectedIndex"),
        ("ItemsViewHandler", "Header", "只换标题文本；不改选中"),
        ("ItemsViewHandler", "IsItemClickEnabled",
            "只决定点击时抛不抛 ItemClick；ItemClick 与 SelectionChanged 是两条独立的事件，它不改选中"),
        ("NavigationViewHandler", "Header", "只换标题文本；不改选中项"),
        // IsPaneOpen 从前登记在这里。它现在归第四道管（EchoProne 里有通道），
        // 这一道按自己的口径跳过受控值，登记留着就成了"没人用的豁免"——
        // 那条承重检查会红。
        ("NavigationViewHandler", "IsSettingsVisible", "设置项的可见性；不动选中"),
        ("NavigationViewHandler", "IsBackButtonVisible", "返回键的可见性；不动选中"),
        ("NavigationViewHandler", "IsBackEnabled", "返回键能不能点；不动选中"),
        ("NavigationViewHandler", "AlwaysShowHeader", "标题区的显示策略；不动选中"),
        ("PasswordBoxHandler", "Header", "只换标题文本；不改 Password"),
        ("PasswordBoxHandler", "PlaceholderText", "只换占位文本；同上"),
        ("PasswordBoxHandler", "IsPasswordRevealButtonEnabled",
            "只决定「显示密码」那个按钮在不在，不动 Password 的内容"),
        ("PasswordBoxHandler", "PasswordChar",
            "掩码只在<b>显示层</b>：Password 里存的始终是明文，换面具不改内容"),
        ("AutoSuggestBoxHandler", "Header", "只换标题文本；不改 Text"),
        ("AutoSuggestBoxHandler", "PlaceholderText", "只换占位文本；同上"),
        ("AutoSuggestBoxHandler", "QueryIcon",
            "搜索图标是<b>内容槽</b>：官方收的是 IconElement，换它不动 Text（与改 Text 那条路没有耦合）"),
        ("NumberBoxHandler", "Header", "只换标题文本；不改 Value"),

        // Slider：受控值是 Value，它由 Minimum / Maximum / StepFrequency / SnapsTo
        // 那条夹取-吸附链决定。下面四样都<b>不在</b>那条链上，换它们不会把 Value 挪一下；
        // 真正会挪的三样（StepFrequency / TickFrequency / SnapsTo）走
        // SliderHandler.ApplySnapping，落在静默窗里——不登记。
        ("SliderHandler", "Header", "只换标题文本；不在 RangeBase 的取值链上，不改 Value"),
        // Expander 的 Header：拼进 StackPanel 或设成字符串，都是"标题长什么样"，
        // 与 IsExpanded 那条受控链无关。SettingsExpander 没有 EchoGuard，不归这道管。
        ("ExpanderHandler", "Header", "只换标题文本（或拼图标）；不改 IsExpanded"),
        ("SliderHandler", "Orientation", "只换轨道方向（横 / 竖）；方向不在取值链上，不改 Value"),
        ("SliderHandler", "TickPlacement", "只决定刻度画在轨道内侧还是外侧；画在哪儿不改 Value"),
        ("SliderHandler", "IsThumbToolTipEnabled", "只决定拖动时那个数值气泡出不出；气泡不改 Value"),
        ("SliderHandler", "IsDirectionReversed",
            "只改「值往哪边增大」（右小左大 / 下小上大）；Min / Max / Value 一个都不动，"
            + "不在 RangeBase 的取值链上"),

        // NavigationView 的搜索框槽位：挂/摘只是把一棵子树塞进模板上的
        // AutoSuggestBox 属性（清成 null 就是摘掉）。选中项由 MenuItems /
        // SelectedItem 决定，与这个槽位无关——摘掉搜索框不会让导航选中项动一下。
        ("NavigationViewHandler", "AutoSuggestBox", "挂/摘搜索框只动模板上的那个槽位子树；选中项由 MenuItems / SelectedItem 决定，与此无关"),

        // 汉堡键、面板标题、两个响应式断点：全是"外壳长什么样"，没有一条落在
        // "当前选中第几项"那条链上。断点要<b>等窗口真的被拖过那个宽度</b>才生效，
        // 写这一笔本身不触发形态切换（与改 PaneDisplayMode 不同，后者才走 Rebuilding）。
        ("NavigationViewHandler", "IsPaneToggleButtonVisible",
            "汉堡键在不在；<b>不等于</b>面板能不能开合（轻扫与顶部入口仍在），也不动选中"),
        ("NavigationViewHandler", "PaneTitle", "面板标题文本（只在展开时可见）；换标题不动选中"),
        ("NavigationViewHandler", "CompactModeThresholdWidth",
            "响应式断点：只登记「窗口窄到多少才切紧凑」，写这一笔本身不触发形态切换，也不动选中"),
        ("NavigationViewHandler", "ExpandedModeThresholdWidth",
            "同上，另一侧断点（宽到多少切展开）；写这一笔不触发切换，也不动选中"),

        // 面板可见性与框架内边距：两个"外壳"开关，都不在选中那条路上。
        // 现读 release/2.8 dev/NavigationView/NavigationView.cpp:4272——
        // IsTitleBarAutoPaddingEnabled 变了只调 UpdateTitleBarPadding()（改根上的
        // top padding，:4870-4877 那句注释明写"关掉时不设顶部内边距"）；
        // IsPaneVisible 改的是那一列的 Visibility，与 PaneOpened / PaneClosed 是两条属性。
        ("NavigationViewHandler", "IsPaneVisible",
            "整块面板的可见性；改 Visibility 不改选中项，也不抛 PaneOpened / PaneClosed（可见与开合是两条 DP）"),
        ("NavigationViewHandler", "IsTitleBarAutoPaddingEnabled",
            "框架内边距开关：源码只调 UpdateTitleBarPadding()（NavigationView.cpp:4272），挪的是内容区上边缘，碰不到选中"),

        // 三个"输入怎么走"的开关：它们决定的是「下一次用户操作会不会改选中」，
        // 而写这一笔的当下没有任何操作发生——与 ComboBox.IsTextSearchEnabled 同一条理由。
        ("NavigationViewHandler", "SelectionFollowsFocus",
            "只决定焦点跳到某项时选不跟着走；写这一笔当下没有焦点跳转，SelectedIndex 不动"),
        ("NavigationViewHandler", "ShoulderNavigationEnabled",
            "游戏柄肩键导航开关（winmd：NavigationViewShoulderNavigationEnabled，默认 Never）；"
            + "UWP 桌面上没有这种输入，改它不动选中——登记只为说明它不牵动受控值，不代表本机验过效果"),
        ("NavigationViewHandler", "OverflowLabelMode",
            "溢出项前那个「更多」标签显不显示（MoreLabel / NoLabel）；标签形态与选中无关"),

        // 两个长度：纯栅格数值。宽度变了不会让控件自己发起一次开合，也就不可能有
        // "不是用户动的"那一发事件。
        ("NavigationViewHandler", "OpenPaneLength", "面板展开时的宽度；纯布局数值，不动选中也不抛 PaneOpened"),
        ("NavigationViewHandler", "CompactPaneLength", "图标条形态的宽度；同上"),

        // 剩下四个内容槽位与上面的 Header / AutoSuggestBox 是同一条理由：换的是模板上
        // 那一格的子树，选中项由 MenuItems / SelectedItem 决定。六个槽的控件写入都集中在
        // Assign 这一处 switch（同一格只可能整个漏、不会漏三行）。
        ("NavigationViewHandler", "PaneHeader", "面板顶部那一格的子树；换它不改选中项"),
        ("NavigationViewHandler", "PaneFooter", "面板底部那一格的子树；同上"),
        ("NavigationViewHandler", "PaneCustomContent", "内容区左侧的自定义格子（官方 PaneCustomContent）；换子树不改选中"),
        ("NavigationViewHandler", "ContentOverlay", "盖在内容区上的那一层；它是覆盖物，不参与选中，也不发起开合"),

        // TabView：受控值是 TabView.SelectedIndex，下面这些写在两处——
        // 页签条自己（按钮可见性）与每个 TabViewItem（标签 / 关闭按钮 / 图标数据）。
        // 没有一条会牵动"当前选中第几个页签"，理由逐条贴在下面。
        // ColorPicker / AutoSuggestBox：受控值是 Color 与 Text。下面这两处都是
        // "模式开关"，不是"值本身"——它们决定的是"将来那一次用户操作怎么写值"，
        // 而写这一笔当下不改值（也没有哪一发事件是它抛的）。
        ("ColorPickerHandler", "IsMoreButtonVisible",
            "只决定「更多」那个展开按钮在不在（关掉反而常驻摊开）；不夹取、不改 Color"),
        ("AutoSuggestBoxHandler", "UpdateTextOnSelect",
            "只决定点候选时填不填框；那一笔是用户点候选写的（走 SuggestionChosen），"
            + "不是这里这一笔——写它当下不改 Text"),

        ("TabViewHandler", "IsAddTabButtonVisible", "只决定「新建页签」那个按钮在不在；不动 SelectedIndex"),
        ("TabViewHandler", "Header", "写在 TabViewItem 上是页签标签文字；换标签不动选中"),
        ("TabViewHandler", "IsClosable", "页签关闭按钮的可见性；不动选中"),
        ("TabViewHandler", "TabWidthMode",
            "页签宽度怎么算（等宽 / 按文字 / 收窄）；页签还是那几个，SelectedIndex 不变"),
        ("TabViewHandler", "CloseButtonOverlayMode",
            "关闭按钮什么时候<b>可见</b>；能不能关是 IsClosable 的事，可见性不动选中"),

        // 页签图标走 IconSource——它是<b>数据对象</b>不是 UIElement（不进可视树），
        // 于是改字形 / 换图 / 换着色都是纯数据变更，页签条不会因此重算选中。
        ("TabViewHandler", "Glyph", "IconSource 是数据对象，改字形不进可视树也不动选中"),
        ("TabViewHandler", "IconSource", "整只换掉图标数据对象；页签条不因图标变化重算选中"),
        ("TabViewHandler", "UriSource", "位图图标的地址；同上"),
        ("TabViewHandler", "ShowAsMonochrome", "位图图标的着色开关；同上"),

        ("PivotHandler", "Title", "左上角标题文本；换标题不动选中"),
        ("PivotHandler", "Header", "写在 PivotItem 上是页标签文字；换标签不动选中"),

        // SemanticZoom：两个槽位是"把一棵子树塞进属性"，不是"改当前停在哪个视图"。
        // 换掉槽位不会让控件自己发起一次视图切换——ViewChangeCompleted 只在切换时抛，
        // 与 IsZoomedInViewActive 是两条独立的路。万一将来某版会抛，代价也只是
        // 一次"值相同、不重渲染"的空转回调（EchoGuard 那条既定取舍）。
        ("SemanticZoomHandler", "ZoomedInView", "换槽位只动那一侧的子树；不发起视图切换，不动 IsZoomedInViewActive"),
        ("SemanticZoomHandler", "ZoomedOutView", "同上"),

        // 命令条上的项（AppBarButton / AppBarToggleButton）：整组重建的子部件，
        // 写点都发生在"刚 new 出来的那个实例"上。图标是子部件本身（换图标不动
        // IsChecked），IsEnabled 用户改不动 —— 两条都不牵动受控值。
        ("AppBarCommands", "Icon", "命令项的图标是子部件；换图标不动 IsChecked"),
        ("AppBarCommands", "IsEnabled", "只是能不能点，用户改不动它；也不动 IsChecked"),
    };

    /// <summary>不受控属性的写入：<c>X.Prop =</c>，排除 <c>==</c> / <c>&gt;=</c> / <c>=&gt;</c> / 插值 <c>={</c>。</summary>
    private static readonly Regex AnyWrite =
        new(@"\.([A-Za-z]\w*)\s*(?<![=!<>+\-*/])=(?![=>{])", RegexOptions.Compiled);

    /// <summary>受控值属性（<see cref="EchoProne"/> 那几个）：归第四道管，这里不重复管。</summary>
    private static readonly HashSet<string> ControlledValues =
        new(EchoProne.Select(e => e.Property), StringComparer.Ordinal);

    /// <summary>第九道的豁免键：<b>（类名, 属性名）</b>，与第十道同一个口径。</summary>
    private static readonly HashSet<(string Class, string Property)> InertKeys =
        new(InertByDesign.Select(e => (e.Class, e.Property)));

    /// <summary>
    /// 第九道契约：有受控值（<c>EchoGuard</c>）的 handler 里，<b>每一处</b>非受控属性的
    /// 写入，要么在静默窗里、要么在 <see cref="InertByDesign"/> 里登记过。
    /// </summary>
    private static void UncontrolledWritesAreSilenced()
    {
        var files = SourceFiles();

        if (files.Count == 0)
        {
            Program.Check("定位到 handler 源码（第九道）", false, "找不到 Reactor.uwp/Internal/Handlers.*.cs");
            return;
        }

        var violations = new List<string>();
        var sites = 0;
        var registered = 0;

        foreach (var path in files)
        {
            var lines = StripComments(File.ReadAllLines(path));
            sites += UncontrolledWritesInScope(lines);
            registered += UncontrolledWritesInScope(lines, inertOnly: true);

            foreach (var violation in UncontrolledWriteViolations(lines))
            {
                violations.Add($"{Path.GetFileName(path)}  {violation}");
            }
        }

        Program.Check(
            // 两个数是不相交的两堆：sites = 没登记、因此<b>必须</b>靠抑制块罩住的；
            // registered = 走了惰性登记的。写成"命中 X 处，其中 Y 处走了登记"是错的
            // ——Y 根本不是 X 的子集，两个数加起来才是写入点总数。
            $"定位到非受控属性的写入点（扫描 {files.Count} 个文件：" +
            $"{sites} 处靠抑制块罩住、{registered} 处走了惰性登记）",
            sites >= 12 && registered >= 5,
            "命中数骤降 = 改了正则或换了写法，这条契约正在悄悄失聪");

        Program.Check(
            "每一处非受控属性的写入都在静默窗里，或已登记为惰性",
            violations.Count == 0,
            violations.Count == 0
                ? null
                : $"{violations.Count} 处：{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");

        Program.Check(
            "合成样本：窗里写未登记的属性 → 不报警",
            UncontrolledWriteViolations(DemoAnyWrite(DemoAnyFlaw.None)).Count == 0,
            "健康的样本也被判违约 —— 判据太宽");

        Program.Check(
            "合成样本：不开窗写未登记的属性 → 必须报警",
            UncontrolledWriteViolations(DemoAnyWrite(DemoAnyFlaw.NoWindow)).Count == 1,
            "不开窗也照样绿 —— 这条契约是摆设");

        // 样本自己带豁免表（"DemoAnyHandler" 是本样本的类名），不给真登记表塞假条目。
        var demoWaiver = new[] { ("DemoAnyHandler", "Header") };

        Program.Check(
            "合成样本：写了已登记的属性（Header）→ 不报警",
            UncontrolledWriteViolations(DemoAnyWrite(DemoAnyFlaw.Registered), demoWaiver).Count == 0,
            "登记那份名单没生效");

        // 这一条是「按（类名, 属性名）记」这把牙本身：旧口径按属性名记，
        // `Header` 一登记就把下面这个没登记的类也免了 —— 那就分不清
        // "这个类的 Header 真的惰性" 和 "蹭了别人的豁免"。
        Program.Check(
            "合成样本：同名属性在没登记的另一个类里写 → 必须报警（豁免按（类名, 属性名）生效）",
            UncontrolledWriteViolations(DemoAnyWrite(DemoAnyFlaw.OtherClass), demoWaiver).Count == 1,
            "换了个类照样不报 —— 那还是按属性名在记，颗粒度没真改");

        Program.Check(
            "合成样本：没有受控值的类 → 不归这条管",
            UncontrolledWriteViolations(DemoAnyWrite(DemoAnyFlaw.NoEchoGuard)).Count == 0,
            "把没有回执通道的控件也算进来 —— 会淹没真正的违约");

        Program.Check(
            "合成样本：挂载期（Mount / Initialize）写 → 不报警",
            UncontrolledWriteViolations(DemoAnyWrite(DemoAnyFlaw.MountOnly)).Count == 0,
            "挂载期根本没有监听者在场，不该要求开窗");

        // 递归那一档是给"填一族菜单"这种形状开的：辅助方法自己调自己建子项。
        // 判据不认自递归是调用点（外层那一次已经判过），但外层裸调必须照报——
        // 两条一起跑才算这条豁免有牙。
        Program.Check(
            "合成样本：辅助方法递归、外层调用点在窗里 → 不报警",
            UncontrolledWriteViolations(DemoAnyWrite(DemoAnyFlaw.Recursion)).Count == 0,
            "把自递归也算成一个裸调用点 → 任何递归辅助方法都必须在自己身上再开一道空窗，"
            + "逼人为了绿灯把递归改成显式栈");

        Program.Check(
            "合成样本：辅助方法递归、外层调用点裸着 → 必须报警",
            UncontrolledWriteViolations(DemoAnyWrite(DemoAnyFlaw.RecursionUnguarded)).Count == 1,
            "认了自递归就顺手放过外层裸调 —— 那这条豁免就成了放行一切");

        // 反向对照的另一半：把 InertByDesign 那份登记当作不存在，
        // 真源码里必须至少有一处跟着变红 —— 否则那份登记是摆设。
        Program.Check(
            "反向对照：把惰性登记当不存在，真源码里必须冒出违约（证明登记是承重的）",
            WithoutInertRegistration(files) > 0,
            "登记全撤掉也不红 —— 说明登记的这些属性本来就没被写到");
    }

    /// <summary>把 <see cref="InertKeys"/> 临时清空，数一遍真源码的违约数。</summary>
    private static int WithoutInertRegistration(List<string> files)
    {
        var saved = new HashSet<(string Class, string Property)>(InertKeys);
        InertKeys.Clear();

        try
        {
            var count = 0;

            foreach (var path in files)
            {
                count += UncontrolledWriteViolations(StripComments(File.ReadAllLines(path))).Count;
            }

            return count;
        }
        finally
        {
            foreach (var name in saved)
            {
                InertKeys.Add(name);
            }
        }
    }

    /// <summary>
    /// <b>逐条</b>撤登记：每一条（类名, 属性名）豁免都必须是<b>承重</b>的——
    /// 单独撤掉它，真源码里必须立刻冒出至少一处违约。
    /// </summary>
    /// <remarks>
    /// <see cref="WithoutInertRegistration"/> 只证明了"整份登记有东西在托着"：
    /// 二十几条里只要有<em>一条</em>真被写到，它就绿。这挡不住反向的腐烂——
    /// 往表里塞没人用的条目（比如把某个其实落在窗里、根本不需要豁免的写入也登记上），
    /// 整份对照照样绿，而那条假豁免会在将来真有人写它的时候免掉一次该报的警。
    /// 按名字记的旧口径恰好是这种腐烂的温床：一条 `Header` 免掉十二个类，
    /// 其中大半压根没写 `Header`。
    /// </remarks>
    private static void EveryInertRegistrationIsLoadBearing()
    {
        var files = SourceFiles();

        var parsed = files
            .Select(p => StripComments(File.ReadAllLines(p)).ToArray())
            .ToList();

        var idle = new List<string>();

        foreach (var entry in InertByDesign)
        {
            InertKeys.Remove((entry.Class, entry.Property));

            try
            {
                var count = parsed.Sum(l => UncontrolledWriteViolations(l).Count);

                if (count == 0)
                {
                    idle.Add($"{entry.Class}/{entry.Property} —— {entry.Reason}");
                }
            }
            finally
            {
                InertKeys.Add((entry.Class, entry.Property));
            }
        }

        Program.Check(
            $"逐条撤登记：{InertByDesign.Length} 条豁免每条都必须承重",
            idle.Count == 0,
            idle.Count == 0
                ? null
                : $"{idle.Count} 条撤掉之后真源码一声不吭 —— 它们要么没人写，要么本来就落在窗里：" +
                  Environment.NewLine + string.Join(Environment.NewLine, idle));
    }

    /// <summary>
    /// 落在第九道视野内的写入处数：有受控值、且属性既不是受控值、也没被登记为惰性。
    /// <paramref name="inertOnly"/> 为 true 时只数"走了登记"的那些。
    /// </summary>
    private static int UncontrolledWritesInScope(IReadOnlyList<string> lines, bool inertOnly = false)
    {
        var count = 0;

        foreach (var span in ClassSpans(lines))
        {
            if (!HasEchoGuard(lines, span))
            {
                continue;
            }

            for (var i = span.Start; i <= span.End && i < lines.Count; i++)
            {
                foreach (Match m in AnyWrite.Matches(lines[i]))
                {
                    var property = m.Groups[1].Value;
                    var isControlled = ControlledValues.Contains(property);
                    var isInert = InertKeys.Contains((span.Name, property));

                    if (isControlled || isInert != inertOnly)
                    {
                        continue;
                    }

                    count++;
                }
            }
        }

        return count;
    }

    /// <param name="inert">
    /// 豁免表，默认 <see cref="InertKeys"/>。合成样本传自己的那份，
    /// 免得为了让样本通过而往真登记表里塞假条目。
    /// </param>
    private static List<string> UncontrolledWriteViolations(
        IReadOnlyList<string> lines,
        ICollection<(string Class, string Property)>? inert = null)
    {
        var waived = inert ?? InertKeys;
        var violations = new List<string>();

        foreach (var span in ClassSpans(lines))
        {
            if (!HasEchoGuard(lines, span))
            {
                continue;
            }

            // 同一个方法写同一个属性多次只报一次：要点是"这一笔没罩窗"，
            // 报两遍只是把同一个错误说两遍。
            var reported = new HashSet<string>(StringComparer.Ordinal);

            for (var i = span.Start; i <= span.End && i < lines.Count; i++)
            {
                foreach (Match m in AnyWrite.Matches(lines[i]))
                {
                    var property = m.Groups[1].Value;

                    if (ControlledValues.Contains(property) || waived.Contains((span.Name, property)))
                    {
                        continue;
                    }

                    if (SilencedBefore(lines, span.Start, i))
                    {
                        continue;
                    }

                    var owner = EnclosingMethod(lines, i);

                    // 挂载期还没有订阅者在场（与第 13 处同一个理由），写了也没人听见。
                    if (owner is "Mount" or "Initialize")
                    {
                        continue;
                    }

                    // 辅助方法：改查它的调用点。Update 本身不算辅助方法——
                    // 它没有"调用点"可查，放行它等于放行一切。
                    if (owner is not null && owner != "Update" &&
                        AllCallSitesSilenced(lines, span, owner, allowInitialize: true))
                    {
                        continue;
                    }

                    if (!reported.Add($"{span.Name}/{owner}/{property}"))
                    {
                        continue;
                    }

                    violations.Add(
                        $"{span.Name}  {owner ?? "（认不出所属方法）"}  第 {i + 1} 行：" +
                        $"{lines[i].Trim()} —— {property} 没罩窗，也没登记为惰性");
                }
            }
        }

        return violations;
    }

    // ── 第十道契约：集合写入必须在抑制块里 ─────────────────────────────────

    /// <summary>
    /// 第十道：<b>集合写入</b>（<c>Items.Clear()</c> / <c>MenuItems.Add(…)</c> /
    /// <c>ItemsSource =</c>）必须落在抑制块里，或按（类名, 属性名）登记为惰性。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>这一道补的是第九道的形状盲区。</b>第八、九道的判据都是 <c>X.Prop = v</c>
    /// 这种<b>赋值</b>形式，而"改集合"是<b>方法调用</b>形式
    /// （<c>Items.Clear()</c>、<c>Children.Add(…)</c>）——它们一条都进不了那两道的视野。
    /// 于是 <c>ComboBox.ReplaceItems</c> 之所以"通过"，不是因为契约看见了它并判它合格，
    /// 而是因为契约<b>根本没看见它</b>。那份绿灯是假的：今天给某个新控件加一句
    /// <c>control.Items.Clear()</c>，两道契约一声都不会吭。
    /// </para>
    /// <para>
    /// <b>换集合恰好是牵动受控选中值最典型的动作。</b>第 17 节那个行为模型
    /// （<c>SiblingWriteSim</c>）建模的就是它：<c>Clear</c> 把选中冲成 -1，
    /// 那一发抛在旧订阅还挂着的时候。所以这一道盯的是真东西，不是形状洁癖。
    /// </para>
    /// <para>
    /// 抑制块两种，都认：<c>EchoGuard.Silence</c> 的窗（同步块）与
    /// <c>Rebuilding</c> 标记位（<c>true</c> → <c>false</c> 之间）。后者是
    /// ComboBox / RadioButtons / ItemsView 一直在用的老机制，与窗等价
    /// （同样是"这段的作者是渲染路径，不是用户"），一并认下。
    /// </para>
    /// </remarks>
    private static void CollectionWritesAreGuarded()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            Program.Check("定位到框架源码（第十道）", false, "找不到 Reactor.uwp");
            return;
        }

        var parsed = files
            .Select(p => (Path: p, Lines: StripComments(File.ReadAllLines(p)).ToArray()))
            .ToList();

        var sites = parsed.Sum(f => CollectionSites(f.Lines));

        var violations = new List<string>();

        foreach (var f in parsed)
        {
            foreach (var violation in CollectionWriteViolations(f.Lines, parsed))
            {
                violations.Add($"{Path.GetFileName(f.Path)}  {violation}");
            }
        }

        Program.Check(
            $"定位到集合写入点（扫描 {files.Count} 个文件，命中 {sites} 处）",
            sites >= 15,
            "命中数骤降 = 改了正则或换了写法，这条契约正在悄悄失聪");

        Program.Check(
            "每一处集合写入都在抑制块里（静默窗 / Rebuilding 标记），或已登记为惰性",
            violations.Count == 0,
            violations.Count == 0
                ? null
                : $"{violations.Count} 处：{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");

        Program.Check(
            "合成样本：Rebuilding 标记里改集合 → 不报警",
            CollectionWriteViolations(DemoCollection(DemoCollectionFlaw.None), WithSample(DemoCollection(DemoCollectionFlaw.None), parsed)).Count == 0,
            "健康的样本也被判违约 —— 判据太宽");

        Program.Check(
            "合成样本：静默窗里改集合 → 不报警",
            CollectionWriteViolations(DemoCollection(DemoCollectionFlaw.Silenced), WithSample(DemoCollection(DemoCollectionFlaw.Silenced), parsed)).Count == 0,
            "窗和 Rebuilding 标记是等价的两种写法，只认一种会逼人改写法而不是改语义");

        Program.Check(
            "合成样本：裸改集合 → 必须报警",
            CollectionWriteViolations(DemoCollection(DemoCollectionFlaw.NoGuard), WithSample(DemoCollection(DemoCollectionFlaw.NoGuard), parsed)).Count == 1,
            "裸写也照样绿 —— 这条契约是摆设");

        Program.Check(
            "合成样本：挂载期改集合 → 不报警",
            CollectionWriteViolations(DemoCollection(DemoCollectionFlaw.MountOnly), WithSample(DemoCollection(DemoCollectionFlaw.MountOnly), parsed)).Count == 0,
            "挂载期根本没有监听者在场，不该要求罩块");

        Program.Check(
            "合成样本：登记为惰性的（Reconciler.Children）→ 不报警",
            CollectionWriteViolations(DemoCollection(DemoCollectionFlaw.Registered), WithSample(DemoCollection(DemoCollectionFlaw.Registered), parsed)).Count == 0,
            "按（类名, 属性名）登记那份名单没生效");

        Program.Check(
            "合成样本：辅助方法在调用点被罩住 → 不报警",
            CollectionWriteViolations(DemoCollection(DemoCollectionFlaw.HelperGuarded), WithSample(DemoCollection(DemoCollectionFlaw.HelperGuarded), parsed)).Count == 0,
            "认不出调用点那层，真源码里的 ApplyMenuItems 会被误报");

        Program.Check(
            "合成样本：辅助方法的调用点裸着 → 必须报警",
            CollectionWriteViolations(DemoCollection(DemoCollectionFlaw.HelperUnguarded), WithSample(DemoCollection(DemoCollectionFlaw.HelperUnguarded), parsed)).Count == 1,
            "只看辅助方法自己有没有罩块，等于放行一切");

        // 变异：真源码里删掉每一道抑制块的开门行，违约数必须变多。
        //
        // 两处讲究：
        // （a）计数要用<b>全局</b>总数，不能只看这一个文件。删掉 ItemsViewHandler 的
        //     Rebuilding.Set(true) 之后，真正冒出来的是<b>另一个文件</b>里
        //     Reconciler.PatchItems 那两行——只在同文件里数，这一处会假绿。
        // （b）按"这个块罩住了什么"分派：块里若只有 Minimum/Maximum 之类的属性写入，
        //     它是第八、九道的猎物，第十道本来就不该管它，要求它红就是假红。
        var mutations = 0;
        var missed = new List<string>();
        var before = parsed.Sum(f => CollectionWriteViolations(f.Lines, parsed).Count);

        foreach (var f in parsed)
        {
            for (var i = 0; i < f.Lines.Length; i++)
            {
                if (!SilenceOpen.IsMatch(f.Lines[i]) && !RebuildOpen.IsMatch(f.Lines[i]))
                {
                    continue;
                }

                var close = SilenceOpen.IsMatch(f.Lines[i])
                    ? WindowClose(f.Lines, i)
                    : RebuildCloseLine(f.Lines, i);

                if (!BlockCoversCollection(f.Lines, i, close, parsed))
                {
                    continue;
                }

                var deleted = new List<string>(f.Lines);
                deleted.RemoveAt(i);
                mutations++;

                var mutated = parsed
                    .Select(g => ReferenceEquals(g.Lines, f.Lines)
                        ? (g.Path, Lines: deleted.ToArray())
                        : g)
                    .ToList();

                if (mutated.Sum(g => CollectionWriteViolations(g.Lines, mutated).Count) <= before)
                {
                    missed.Add($"{Path.GetFileName(f.Path)}  第 {i + 1} 行 删掉抑制块后没多报：" +
                               $"{f.Lines[i].Trim()}");
                }
            }
        }

        Program.Check(
            $"变异：删掉真源码里罩着集合写入的抑制块（{mutations} 处）都必须多报违约",
            mutations >= 3 && missed.Count == 0,
            missed.Count == 0 ? null : string.Join(Environment.NewLine, missed));

        // 反向对照：把惰性登记当不存在，真源码里必须冒出违约 ——
        // 否则那份登记是摆设（登记一个从没人写过的名字也不会被发现）。
        Program.Check(
            "反向对照：把惰性登记当不存在，真源码里必须冒出违约（证明登记是承重的）",
            WithoutInertCollection(files) > 0,
            "登记全撤掉也不红 —— 说明登记的这些集合本来就没被写到");
    }

    /// <summary>
    /// 第十一道契约：<b>受控选中类 handler 必须逐件答复判据簇六件套</b>。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 前十道守的全是"<b>写入</b>那一侧"：写了受控值得有人领回声、写了别的东西得在
    /// 抑制块里。它们共同的前提是——<b>这个 handler 已经接了判据</b>。
    /// 于是存在这样一种漏法：每一条写入都规规矩矩地开了窗（第八、九、十道全绿），
    /// 但判据本身一件都没接，"该吞的按自己的一套吞、该纠正的没人纠正"。
    /// <c>NavigationViewHandler</c> 就是这样躺在仓库里的。
    /// </para>
    /// <para>
    /// 六件套是四个受控选中控件<b>共用</b>的判据（理由写在 <c>SelectionPolicy</c> 与
    /// <c>SelectionGate</c> 的类注释里：抄成 N 份就会改一处漏一处）。
    /// 这一道把"抽出来了"变成"必须接上"。
    /// </para>
    /// </remarks>
    private static void VerdictKitIsAnswered()
    {
        // 与第十道同一个口径：<b>全树</b>。第十道当初把口径从 Handlers.*.cs 扩到全树
        // 才看见 Reconciler.Children 那一处；判据簇同样是"谁都可能漏接"的东西，
        // 没有理由相信它只可能漏在 handler 里。
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            Program.Check("定位到框架源码（第十一道）", false, "找不到 Reactor.uwp");
            return;
        }

        var parsed = files
            .Select(p => (Path: p, Lines: StripComments(File.ReadAllLines(p)).ToArray()))
            .ToList();

        var classes = parsed.Sum(f => ControlledSelectionClasses(f.Lines).Count);
        var violations = new List<string>();

        foreach (var f in parsed)
        {
            foreach (var violation in VerdictViolations(f.Lines))
            {
                violations.Add($"{Path.GetFileName(f.Path)}  {violation}");
            }
        }

        Program.Check(
            $"定位到受控选中类（扫描 {files.Count} 个文件，命中 {classes} 个）",
            classes >= 3,
            "命中数骤降 = 改了正则或换了写法，这条契约正在悄悄失聪");

        Program.Check(
            "每个受控选中类都逐件答复了判据簇六件套（接上，或登记豁免并写明理由）",
            violations.Count == 0,
            violations.Count == 0
                ? null
                : $"{violations.Count} 处：{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");

        Program.Check(
            "合成样本：六件齐全 → 不报警",
            VerdictViolations(DemoVerdict(DemoVerdictFlaw.None)).Count == 0,
            "健康的样本也被判违约 —— 判据太宽");

        Program.Check(
            "合成样本：缺一件 → 必须报警",
            VerdictViolations(DemoVerdict(DemoVerdictFlaw.MissingOne)).Count == 1,
            "缺一件也照样绿 —— 这条契约是摆设");

        Program.Check(
            "合成样本：不是选中类（没有 SelectionChanged 通道）→ 不归这条管",
            VerdictViolations(DemoVerdict(DemoVerdictFlaw.NotSelection)).Count == 0,
            "把没有选中通道的控件也算进来 —— 会淹没真正的违约");

        // 变异：真源码里删掉每一件判据的落点，违约数必须变多。
        //
        // 只认"该类里唯一一处"的落点：Rebuilding 的开门与关门都匹配同一件，
        // 删掉关门行判据还在，要求它报警就是假红。
        var before = parsed.Sum(f => VerdictViolations(f.Lines).Count);
        var mutations = 0;
        var missed = new List<string>();

        foreach (var f in parsed)
        {
            for (var i = 0; i < f.Lines.Length; i++)
            {
                var kit = Array.FindIndex(VerdictKit, k => Regex.IsMatch(f.Lines[i], k.Pattern));

                if (kit < 0 || !SoleAnchorInClass(f.Lines, i, VerdictKit[kit].Pattern))
                {
                    continue;
                }

                var deleted = new List<string>(f.Lines);
                deleted.RemoveAt(i);
                mutations++;

                var mutated = parsed
                    .Select(g => ReferenceEquals(g.Lines, f.Lines) ? (g.Path, Lines: deleted.ToArray()) : g)
                    .ToList();

                if (mutated.Sum(g => VerdictViolations(g.Lines).Count) <= before)
                {
                    missed.Add($"{Path.GetFileName(f.Path)}  第 {i + 1} 行 删掉 " +
                               $"{VerdictKit[kit].Item} 的落点后没多报：{f.Lines[i].Trim()}");
                }
            }
        }

        Program.Check(
            $"变异：删掉真源码里判据簇的落点（{mutations} 处）都必须多报违约",
            mutations >= 10 && missed.Count == 0,
            missed.Count == 0 ? null : string.Join(Environment.NewLine, missed));

        // 变异（类级）：有些件在一个类里有<b>好几处</b>落点（NavigationView 的
        // ReadyGate.IsReady 在 ApplySelectedItem 与两个事件入口各有一处），逐行删不动它
        // ——删掉其中一处，剩下的还在，要求报警就是假红。整类删掉该件的全部落点才行。
        var classLevel = 0;
        var classMissed = new List<string>();

        foreach (var f in parsed)
        {
            foreach (var span in ClassBlocks(f.Lines))
            {
                var body = string.Join(Environment.NewLine, Block(f.Lines, span.Start, span.End));

                if (!SelectionChannel.IsMatch(body) || !HasEchoGuard(f.Lines, span))
                {
                    continue;
                }

                foreach (var (item, pattern) in VerdictKit)
                {
                    if (Array.Exists(VerdictWaived, w => w.Class == span.Name && w.Item == item))
                    {
                        continue;
                    }

                    var hits = new List<int>();

                    for (var i = span.Start; i <= span.End && i < f.Lines.Length; i++)
                    {
                        if (Regex.IsMatch(f.Lines[i], pattern))
                        {
                            hits.Add(i);
                        }
                    }

                    if (hits.Count == 0)
                    {
                        continue;
                    }

                    var stripped = new List<string>(f.Lines);

                    for (var k = hits.Count - 1; k >= 0; k--)
                    {
                        stripped.RemoveAt(hits[k]);
                    }

                    classLevel++;

                    var mutated = parsed
                        .Select(g => ReferenceEquals(g.Lines, f.Lines)
                            ? (g.Path, Lines: stripped.ToArray())
                            : g)
                        .ToList();

                    if (mutated.Sum(g => VerdictViolations(g.Lines).Count) <= before)
                    {
                        classMissed.Add(
                            $"{Path.GetFileName(f.Path)} {span.Name} 整类删掉 {item} 的 " +
                            $"{hits.Count} 处落点后没多报");
                    }
                }
            }
        }

        Program.Check(
            $"变异（类级）：整类删掉某一件的全部落点（{classLevel} 组）都必须多报违约",
            classLevel >= 5 && classMissed.Count == 0,
            classMissed.Count == 0 ? null : string.Join(Environment.NewLine, classMissed));

        // 反向对照：把豁免登记当作不存在，真源码里必须冒出违约 ——
        // 否则那份登记是摆设（给一个本来就已接上的件登记豁免，撤掉也不会红）。
        Program.Check(
            "反向对照：把豁免登记当不存在，真源码里必须冒出违约（证明豁免是承重的）",
            parsed.Sum(f => VerdictViolations(f.Lines, ignoreWaivers: true).Count) > 0,
            "豁免全撤掉也不红 —— 说明这些件本来就已接上，那份登记是多余的");
    }

    /// <summary>
    /// 第十一道用：判据簇六件套，以及"接上了"的落点长什么样。
    /// </summary>
    /// <remarks>
    /// <b>最后一件刻意只认"持续判据"、不认时间窗。</b><c>Rebuilding.Set(…, true)</c>
    /// 与 <c>ReadyGate.Arm</c> 都是"显式开门、直到有人关门"；而 <c>Silence</c> 是
    /// 靠 <c>using</c> 块的时间窗——第 18 节已经论证过：时间窗罩不住延后到窗关之后的
    /// 异步后果。把 <c>Silence</c> 也算成这一件，等于给"用窗罩异步"发免死金牌。
    /// </remarks>
    private static readonly (string Item, string Pattern)[] VerdictKit =
    {
        ("ShouldApply", @"SelectionPolicy\.ShouldApply"),
        ("ShouldExpectEcho", @"SelectionGate\.ShouldExpectEcho"),
        ("Decide", @"SelectionGate\.Decide"),
        ("Restore", @"SelectionGate\.ShouldRestoreAfterSuppress"),
        ("Rebuild", @"Rebuilding\.Set\([^)]*,\s*true\s*\)|ReadyGate\.Arm"),

        // 判据一（未就绪）单独成件：它最容易缺，而且缺了之后症状最不像 bug ——
        // 那一发事件会在控件 Loaded 之前悄悄跑进用户回调一次（表现为"初始页被改掉"），
        // 而不是"点了没反应"。上一轮 NavigationView 就缺这一件，
        // 靠行为模型 RebuildEchoSim.MountDefersRestore 才逼出来。
        ("NotReady", @"ReadyGate\.IsReady"),
    };

    /// <summary>
    /// 第十一道用：豁免登记（类名, 件名, 理由）。
    /// </summary>
    /// <remarks>
    /// 登记一条的门槛与第九、十道一样：<b>说得出它为什么不需要</b>，而且理由要能
    /// 追溯到控件源码。说不出就接上——接判据的代价是几行代码，
    /// 漏判据的代价是一发假回调。
    /// </remarks>
    private static readonly (string Class, string Item, string Reason)[] VerdictWaived =
    {
        // NavigationView 的事件参数是 NavigationViewSelectionChangedEventArgs，
        // 没有 AddedItems，共用的 SelectionArgs.SelectedSomething 接不上去。
        // 但三道判据各自都有天然兑现，逐条核对过源码（release/2.8
        // dev/NavigationView/NavigationView.cpp）：
        //   判据零（取消选中）—— RaiseSelectionChangedEvent 在 nextItem 为 nullptr 时
        //     **不设** SelectedItemContainer，handler 里那句
        //     `args.SelectedItemContainer is NavigationViewItem` 守卫天然等价于
        //     "AddedItems 里没有实项"；
        //   判据一（未就绪）—— 由 Rebind 事件入口的 `!ReadyGate.IsReady(control)` 接上。
        //     **原先写的是"由 !m_appliedTemplate 早退天然兑现"，那条理由不成立**：
        //     早退只覆盖"模板没套好"那一段，而源码注释接着说 selectedIndex 会在
        //     "repeater finishes loading" 之后被正确更新——即那一发是<b>延后</b>回来的，
        //     且回来时选中的是实项（判据零拦不住）。repeater 是模板子树的一部分，
        //     子先于父，所以它回来时控件尚未 Loaded，`ReadyGate.IsReady` 问得到它。
        //     行为模型见 RebuildEchoSim.MountDefersRestore / GateOnReady。
        //   判据二（重建中）—— 由 Rebuilding 标记承担，Rebind 里显式检查。
        // 三条都不是"不需要"，是"控件自己已经做了"或"由等价的闸门接上"，
        // 所以登记而不是接。
        ("NavigationViewHandler", "Decide",
            "事件参数不是 SelectionChangedEventArgs（没有 AddedItems）；三道判据分别由 SelectedItemContainer 守卫 / !m_appliedTemplate 早退 / Rebuilding 标记天然兑现"),

        // ShouldRestoreAfterSuppress 只对 CancelTransient 生效，而那一条是 RadioButtons
        // 特有的"点当前已选中项 → OnChildUnchecked → Select(-1)"（cpp:431）语义。
        // NavigationView 点已选中项走的是 ItemInvoked，SelectionChanged 根本不抛；
        // 重建导致的清空则由 ApplySelectedItem 在标记关门前同步补发。
        ("NavigationViewHandler", "Restore",
            "没有 CancelTransient 那条路径（点已选中项走 ItemInvoked，不抛 SelectionChanged）；重建清空由 ApplySelectedItem 同步补发"),

        // Selector（ListView / GridView 的基类）没有 RadioButtons 那道 m_blockSelecting
        // 闸门：OnSelectedIndexChanged 的提前返回只有 IsSelectionReentrancyAllowed()
        // 与 IsInit() 两条，<b>都与模板是否套上无关</b>。于是"控件就绪了没"在
        // Selector 上不是一个可问的问题——不是一个可以省略的答案，是<b>没有答案</b>。
        // 源码依据见 ItemsViewHandler 类注释（Selector_Partial.cpp）。
        ("ItemsViewHandler", "NotReady",
            "Selector 没有模板闸门（OnSelectedIndexChanged 早退只问重入锁与 IsInit），「未就绪」在这里没有答案可问，判据一直接传 true"),

        // 同一个理由，同一条基类契约：ListBox / FlipView 走的也是 Selector，
        // 只是不在 ListViewBase 那条路上（所以另有一个 handler 基类）。
        ("SelectorHandler", "NotReady",
            "Selector 没有模板闸门（OnSelectedIndexChanged 早退只问重入锁与 IsInit），「未就绪」在这里没有答案可问，判据一直接传 true"),
    };

    /// <summary>选中类回执通道：<c>SelectionChanged +=</c>，真订阅，不是"出现过这个词"。</summary>
    private static readonly Regex SelectionChannel =
        new(@"SelectionChanged\s*\+=", RegexOptions.Compiled);

    /// <summary>落在第十一道视野内的类：既有选中回执通道、又持有 <c>EchoGuard</c>。</summary>
    private static List<string> ControlledSelectionClasses(IReadOnlyList<string> lines)
    {
        var result = new List<string>();

        foreach (var span in ClassBlocks(lines))
        {
            var body = string.Join(Environment.NewLine, Block(lines, span.Start, span.End));

            if (SelectionChannel.IsMatch(body) && HasEchoGuard(lines, span))
            {
                result.Add(span.Name);
            }
        }

        return result;
    }

    /// <summary>
    /// 第十一道的违约清单：每个受控选中类缺了六件套里的哪几件。
    /// </summary>
    /// <param name="ignoreWaivers">
    /// 当作 <see cref="VerdictWaived"/> 不存在——用来证明那份豁免是承重的。
    /// </param>
    private static List<string> VerdictViolations(IReadOnlyList<string> lines, bool ignoreWaivers = false)
    {
        var result = new List<string>();

        foreach (var span in ClassBlocks(lines))
        {
            var body = string.Join(Environment.NewLine, Block(lines, span.Start, span.End));

            if (!SelectionChannel.IsMatch(body) || !HasEchoGuard(lines, span))
            {
                continue;
            }

            foreach (var (item, pattern) in VerdictKit)
            {
                if (Regex.IsMatch(body, pattern))
                {
                    continue;
                }

                if (!ignoreWaivers &&
                    Array.Exists(VerdictWaived, w => w.Class == span.Name && w.Item == item))
                {
                    continue;
                }

                result.Add(
                    $"{span.Name} 没接 {item} —— 要么接上，要么在 VerdictWaived 里登记并写明理由");
            }
        }

        return result;
    }

    /// <summary>
    /// 这一行是不是它所在类里<b>唯一</b>一处匹配该判据。
    /// </summary>
    /// <remarks>
    /// 只删唯一一处才算真变异：<c>Rebuilding</c> 的开门与关门都命中同一件，
    /// 删掉关门行判据照样在，要求它报警就是假红。
    /// </remarks>
    private static bool SoleAnchorInClass(IReadOnlyList<string> lines, int index, string pattern)
    {
        foreach (var span in ClassBlocks(lines))
        {
            if (index < span.Start || index > span.End)
            {
                continue;
            }

            var count = 0;

            for (var i = span.Start; i <= span.End && i < lines.Count; i++)
            {
                if (Regex.IsMatch(lines[i], pattern))
                {
                    count++;
                }
            }

            return count == 1;
        }

        return false;
    }

    private enum DemoVerdictFlaw
    {
        None,
        MissingOne,
        NotSelection,
    }

    /// <summary>
    /// 第十一道的合成样本。
    /// </summary>
    /// <remarks>
    /// 类名刻意叫 <c>DemoVerdictHandler</c>：判据是按<b>类名</b>登记的，
    /// 撞真源码里的名字会串到那份登记上去。
    /// </remarks>
    private static string[] DemoVerdict(DemoVerdictFlaw flaw)
    {
        var lines = new List<string>
        {
            "internal sealed class DemoVerdictHandler : ElementHandler<DemoElement, DemoCombo>",
            "{",
            "    private static readonly EchoGuard SelectionEcho = new();",
            "    private static readonly WeakTable<DemoCombo, bool> Rebuilding = new();",
            string.Empty,
            "    protected override void Update(",
            "        Reconciler reconciler, DemoElement o, DemoElement n, DemoCombo control)",
            "    {",
        };

        if (flaw != DemoVerdictFlaw.NotSelection)
        {
            lines.Add("        control.SelectionChanged += (_, args) => { };");
        }

        if (flaw == DemoVerdictFlaw.MissingOne)
        {
            // 只抽掉 Decide 这一件，其余照留 —— 缺一件就该只报一条，
            // 报两条就分不清"判据太宽"和"确实缺了两件"。
            // 判据一的落点要单独留一行：它原本写在 Decide 的实参里，
            // 跟着 Decide 一起删就会一次缺两件。
            lines.Add("        var verdict = SelectionVerdict.Pass;");
            lines.Add("        if (!ReadyGate.IsReady(control)) { return; }");
        }
        else
        {
            lines.Add("        var verdict = SelectionGate.Decide(");
            lines.Add("            SelectionArgs.SelectedSomething(args),");
            lines.Add("            ReadyGate.IsReady(control),");
            lines.Add("            Rebuilding.TryGetValue(control, out var busy) && busy);");
        }

        lines.Add("        if (SelectionPolicy.ShouldApply(control.Items.Count, control.SelectedIndex, 1))");
        lines.Add("        {");
        lines.Add("            if (SelectionGate.ShouldExpectEcho(1, true, false))");
        lines.Add("            {");
        lines.Add("                SelectionEcho.Expect(control, 1);");
        lines.Add("            }");
        lines.Add("        }");

        lines.Add(string.Empty);
        lines.Add("        if (SelectionGate.ShouldRestoreAfterSuppress(verdict))");
        lines.Add("        {");
        lines.Add("        }");

        lines.Add(string.Empty);
        lines.Add("        Rebuilding.Set(control, true);");
        lines.Add("        Rebuilding.Set(control, false);");
        lines.Add("    }");
        lines.Add("}");
        return lines.ToArray();
    }

    /// <summary>把 <see cref="InertCollectionKeys"/> 临时清空，数一遍真源码的违约数。</summary>
    private static int WithoutInertCollection(List<string> files)
    {
        var saved = new HashSet<string>(InertCollectionKeys, StringComparer.Ordinal);
        InertCollectionKeys.Clear();

        try
        {
            var parsed = files
                .Select(p => (Path: p, Lines: StripComments(File.ReadAllLines(p)).ToArray()))
                .ToList();

            return parsed.Sum(f => CollectionWriteViolations(f.Lines, parsed).Count);
        }
        finally
        {
            foreach (var key in saved)
            {
                InertCollectionKeys.Add(key);
            }
        }
    }

    /// <summary>
    /// 惰性登记：<b>（类名, 属性名）</b>。按类名分开记是因为同一个属性名
    /// （<c>Items</c>）在 ComboBox 上是要管的，在 SettingsExpander 上不是——
    /// 只按属性名登记会把前者一起豁免掉。
    /// </summary>
    private static readonly (string Class, string Property, string Reason)[] InertCollectionByDesign =
    {
        ("Reconciler", "Children", "布局面板的子元素：Panel 没有选中类回执通道，改 Children 不抛 SelectionChanged"),
        ("TitleBarHandler", "Children",
            "顶栏那三个内容槽的宿主（自建 Grid / Viewbox）：这三个容器是本 handler 自己 new 的，"
            + "不在任何控件的可视属性上，也没有 Selector 类回执通道，改它们的 Children 抛不出任何事件；"
            + "槽里子树的回收走的是显式 UnmountNative / ExtraSlotsOf，不靠集合变更事件驱动"),
        ("NavigationHostLifecycle", "Children",
            "导航宿主的 Grid：与 Reconciler.Children 同形的纯布局面板，没有选中类回执通道；"
            + "Children 的增删就是页面切换本身（旧页卸、新页挂、过渡期两页重叠），"
            + "由 per-instance 状态机驱动，不存在\"改集合被当成用户操作\"的回路"),
        ("ExpanderHandler", "Children", "表头里的图标 + 文本：同上"),
        ("VirtualizingListHandler", "Children", "虚拟化画布：Canvas 没有选中通道"),
        ("SettingsExpanderHandler", "Items", "展开区卡片容器：SettingsExpander 不是 Selector，Items 变动不抛选中类事件"),
        ("BreadcrumbBarHandler", "Items", "临时载体 ItemsControl——它不进可视树、没有订阅；真控件那笔走的是 ItemsSource"),
        ("BreadcrumbBarHandler", "ItemsSource", "BreadcrumbBar 的回执是 ItemClicked（只在点击时抛），换 ItemsSource 不抛"),
        ("AutoSuggestBoxHandler", "ItemsSource", "候选列表：回执是 SuggestionChosen / TextChanged，换候选项不抛这两者"),
        ("MenuFlyouts", "Items",
            "菜单浮出层：MenuFlyout 不是 Selector，也没有选中类回执通道；而且每次都是"
            + "新建一个空 flyout 再往里加项（整体重建），不存在\"改一个已在用的集合\""),
        ("MenuBarHandler", "Items",
            "菜单栏：MenuBar 与 MenuBarItem 都不是 Selector，也没有选中类回执通道"
            + "（MenuBarItem 展开的是它自己的浮出层，走的是 MenuFlyoutItem.Click，不是 SelectionChanged）；"
            + "组内容整体重建，与 MenuFlyouts 同形"),
        ("TreeViewHandler", "Children",
            "树节点：TreeViewNode 不是 Selector，也没有选中类回执通道（TreeView 压根没有"
            + " SelectionChanged 事件，选中只有 ItemInvoked 这一个出口，且它只在点击时抛）；"
            + "节点树在挂载期整体物化，不存在\"改一个已在用的集合\""),
    };

    /// <summary>
    /// 集合变更：<c>X.Items.Clear()</c> / <c>X.MenuItems.Add(…)</c> / <c>X.ItemsSource =</c>。
    /// </summary>
    private static readonly Regex CollectionMutate = new(
        @"\.(\w+)\s*(?:\.\s*(?:Clear|Add|Insert|Remove|RemoveAt|Move|ReplaceAll)\s*\(|=\s)",
        RegexOptions.Compiled);

    /// <summary>会被这一道认作"集合"的属性名。窄一点，别把 <c>Text =</c> 这类扫进来。</summary>
    private static readonly HashSet<string> CollectionNames =
        // "RootNodes" 是 TreeView 的节点集合（与 TreeViewNode.Children 同一族），
        // 一并收进来：将来若有人在更新期动它，这一道要看得见。
        new(new[]
            {
                "Items", "MenuItems", "Children", "ItemsSource", "SelectedItems", "Columns", "Rows", "TabItems",
                "RootNodes",
            },
            StringComparer.Ordinal);

    private static readonly HashSet<string> InertCollectionKeys =
        new(InertCollectionByDesign.Select(e => e.Class + "." + e.Property), StringComparer.Ordinal);

    /// <summary>Rebuilding 标记位的开门 / 关门行。</summary>
    private static readonly Regex RebuildOpen =
        new(@"Rebuilding\.Set\([^)]*,\s*true\s*\)", RegexOptions.Compiled);

    private static readonly Regex RebuildClose =
        new(@"Rebuilding\.Set\([^)]*,\s*false\s*\)", RegexOptions.Compiled);

    /// <summary>落在第十道视野内的集合写入处数（不管合不合规）。</summary>
    private static int CollectionSites(IReadOnlyList<string> lines)
    {
        var count = 0;

        foreach (var span in ClassSpans(lines))
        {
            for (var i = span.Start; i <= span.End && i < lines.Count; i++)
            {
                foreach (Match m in CollectionMutate.Matches(lines[i]))
                {
                    if (CollectionNames.Contains(m.Groups[1].Value))
                    {
                        count++;
                    }
                }
            }
        }

        return count;
    }

    private static List<string> CollectionWriteViolations(
        string[] lines, List<(string Path, string[] Lines)> all)
    {
        var violations = new List<string>();

        // 同一个方法写同一个集合多次只报一次：要点是"这一笔没罩块"，
        // 报两遍只是把同一个错误说两遍。
        var reported = new HashSet<string>(StringComparer.Ordinal);

        foreach (var span in ClassSpans(lines))
        {
            for (var i = span.Start; i <= span.End && i < lines.Length; i++)
            {
                foreach (Match m in CollectionMutate.Matches(lines[i]))
                {
                    var property = m.Groups[1].Value;

                    if (!CollectionNames.Contains(property))
                    {
                        continue;
                    }

                    if (InertCollectionKeys.Contains(span.Name + "." + property))
                    {
                        continue;
                    }

                    if (InGuardBlock(lines, span, i))
                    {
                        continue;
                    }

                    var owner = EnclosingMethod(lines, i);

                    // 挂载期还没有订阅者在场（与第 13 处同一个理由），写了也没人听见。
                    if (owner is "Mount" or "Initialize")
                    {
                        continue;
                    }

                    // 辅助方法：改查它的调用点（可能落在<b>另一个文件</b>里——
                    // Reconciler.PatchItems 就是被 ItemsViewHandler 的 Rebuilding 罩住的）。
                    // Update 本身不算辅助方法：它没有调用点可查，放行它等于放行一切。
                    if (owner is not null && owner != "Update" && AllCallSitesGuarded(all, owner))
                    {
                        continue;
                    }

                    if (!reported.Add($"{span.Name}/{owner}/{property}"))
                    {
                        continue;
                    }

                    violations.Add(
                        $"{span.Name}  {owner ?? "（认不出所属方法）"}  第 {i + 1} 行：" +
                        $"{lines[i].Trim()} —— 改 {property} 没罩抑制块，也没登记为惰性");
                }
            }
        }

        return violations;
    }

    /// <summary>
    /// 这一行是否落在某个抑制块里：静默窗（<c>using { … }</c>）或
    /// <c>Rebuilding</c> 标记的开 / 关之间。
    /// </summary>
    private static bool InGuardBlock(
        IReadOnlyList<string> lines, (int Start, int End, string Name) span, int index)
    {
        for (var g = span.Start; g < index; g++)
        {
            int close;

            if (SilenceOpen.IsMatch(lines[g]))
            {
                close = WindowClose(lines, g);
            }
            else if (RebuildOpen.IsMatch(lines[g]))
            {
                close = lines.Count;

                for (var k = g + 1; k <= span.End && k < lines.Count; k++)
                {
                    if (RebuildClose.IsMatch(lines[k]))
                    {
                        close = k;
                        break;
                    }
                }
            }
            else
            {
                continue;
            }

            // 块内是 (g, close)：开门行自己不算，关门行也不算。
            if (index > g && index < close)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 辅助方法的<b>每一个</b>调用点（跨文件）都要在抑制块里，或落在挂载期。
    /// 一个调用点都没有 = 这段辅助方法没有调用方，谈不上漏。
    /// </summary>
    private static bool AllCallSitesGuarded(
        List<(string Path, string[] Lines)> all, string method)
    {
        // 只排除"前面是单词字符"（DemoReplaceItems 不该被 ReplaceItems 命中），
        // <b>不许</b>排除点前缀：真源码里的调用点长这样 ——
        // <c>reconciler.PatchItems(control, …)</c>，前面恰好是个点。
        // 上一版写成 (?<![\w.]) 于是这一处调用点<b>一条都匹配不到</b>，
        // 变异测试跟着假绿。（合成样本里是 ApplyRange(control) 那种不带点的写法，
        // 所以第九道一直没暴露这个洞。）
        var call = new Regex(@"(?<![\w])" + Regex.Escape(method) + @"\s*\(", RegexOptions.Compiled);

        foreach (var f in all)
        {
            foreach (var span in ClassSpans(f.Lines))
            {
                for (var i = span.Start; i <= span.End && i < f.Lines.Length; i++)
                {
                    if (!call.IsMatch(f.Lines[i]) || IsMethodHead(f.Lines[i]))
                    {
                        continue;
                    }

                    if (InGuardBlock(f.Lines, span, i))
                    {
                        continue;
                    }

                    if (EnclosingMethod(f.Lines, i) is "Mount" or "Initialize")
                    {
                        continue;
                    }

                    // 与第九道同一条：自递归不是新的调用点，罩窗的问题外层那次已经判过
                    // （见 <see cref="AllCallSitesSilenced"/> 里那段理由）。
                    if (EnclosingMethod(f.Lines, i) == method)
                    {
                        continue;
                    }

                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// 把合成样本自己也塞进"所有文件"：辅助方法的调用点<b>就在样本自己里</b>，
    /// 不塞进去的话一个调用点都找不到，于是"调用点裸着"那一档永远不报警。
    /// </summary>
    private static List<(string Path, string[] Lines)> WithSample(
        string[] sample, List<(string Path, string[] Lines)> parsed) =>
        parsed.Append(("（合成样本）", sample)).ToList();

    /// <summary><c>Rebuilding.Set(x, true)</c> 那一行的配对关门行号。</summary>
    private static int RebuildCloseLine(IReadOnlyList<string> lines, int open)
    {
        for (var k = open + 1; k < lines.Count; k++)
        {
            if (RebuildClose.IsMatch(lines[k]))
            {
                return k;
            }
        }

        return lines.Count;
    }

    /// <summary>被调方法的名字：<c>reconciler.PatchItems(…)</c> → <c>PatchItems</c>。</summary>
    private static readonly Regex Callee = new(@"\.\s*(\w+)\s*\(", RegexOptions.Compiled);

    /// <summary>
    /// 这一道抑制块（<paramref name="open"/> … <paramref name="close"/>）罩住的，
    /// 到底有没有集合写入——直接的，或经由一个辅助方法的。
    /// </summary>
    private static bool BlockCoversCollection(
        IReadOnlyList<string> lines, int open, int close, List<(string Path, string[] Lines)> all)
    {
        for (var i = open + 1; i < close && i < lines.Count; i++)
        {
            foreach (Match m in CollectionMutate.Matches(lines[i]))
            {
                if (CollectionNames.Contains(m.Groups[1].Value))
                {
                    return true;
                }
            }

            foreach (Match c in Callee.Matches(lines[i]))
            {
                if (MethodWritesCollection(all, c.Groups[1].Value))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>按名字找这个方法的定义体，看它里面有没有集合写入。</summary>
    private static bool MethodWritesCollection(
        List<(string Path, string[] Lines)> all, string method)
    {
        var head = new Regex(
            @"^\s{4,}(?:(?:private|internal|public|protected|static|sealed|override|virtual|async)\s+)+" +
            @"[\w<>\[\],\.\?]+\s+" + Regex.Escape(method) + @"\s*\(", RegexOptions.Compiled);

        foreach (var f in all)
        {
            foreach (var span in ClassSpans(f.Lines))
            {
                for (var i = span.Start; i <= span.End && i < f.Lines.Length; i++)
                {
                    if (!head.IsMatch(f.Lines[i]))
                    {
                        continue;
                    }

                    for (var k = i; k <= span.End && k < f.Lines.Length; k++)
                    {
                        foreach (Match m in CollectionMutate.Matches(f.Lines[k]))
                        {
                            if (CollectionNames.Contains(m.Groups[1].Value))
                            {
                                return true;
                            }
                        }
                    }
                }
            }
        }

        return false;
    }

    private enum DemoCollectionFlaw
    {
        None,
        Silenced,
        NoGuard,
        MountOnly,
        Registered,
        HelperGuarded,
        HelperUnguarded,
    }

    /// <summary>第十道的合成样本。</summary>
    private static string[] DemoCollection(DemoCollectionFlaw flaw)
    {
        var lines = new List<string>
        {
            "internal sealed class DemoCollectionHandler : ElementHandler<DemoElement, DemoCombo>",
            "{",
            "    private static readonly EchoGuard SelectionEcho = new();",
            "    private static readonly WeakTable<DemoCombo, bool> Rebuilding = new();",
            string.Empty,
            "    protected override DemoCombo Mount(Reconciler reconciler, DemoElement element)",
            "    {",
            "        var control = new DemoCombo();",
            "        control.Items.Add(\"a\");",
            "        return control;",
            "    }",
        };

        if (flaw == DemoCollectionFlaw.MountOnly)
        {
            lines.Add("}");
            return lines.ToArray();
        }

        if (flaw == DemoCollectionFlaw.Registered)
        {
            // 类名换成 Reconciler，属性名换成 Children —— 走（类名, 属性名）那条登记。
            lines[0] = "internal sealed class Reconciler";
            lines.Add("    private static void PatchChildren(DemoCombo control)");
            lines.Add("    {");
            lines.Add("        control.Children.Add(1);");
            lines.Add("    }");
            lines.Add("}");
            return lines.ToArray();
        }

        var helper = flaw is DemoCollectionFlaw.HelperGuarded or DemoCollectionFlaw.HelperUnguarded;

        if (helper)
        {
            // 名字刻意不叫 ReplaceItems：调用点那层是<b>按名字</b>查的，
            // 用真源码里已有的名字会串到 ComboBoxHandler 那份上去。
            lines.Add("    private static void DemoReplaceItems(DemoCombo control)");
            lines.Add("    {");
            lines.Add("        control.Items.Clear();");
            lines.Add("    }");
        }

        lines.Add(string.Empty);
        lines.Add("    protected override void Update(");
        lines.Add("        Reconciler reconciler, DemoElement o, DemoElement n, DemoCombo control)");
        lines.Add("    {");

        if (helper)
        {
            lines.Add(flaw == DemoCollectionFlaw.HelperGuarded
                ? "        Rebuilding.Set(control, true);"
                : "        var nothing = 0;");
            lines.Add("        DemoReplaceItems(control);");
            lines.Add(flaw == DemoCollectionFlaw.HelperGuarded
                ? "        Rebuilding.Set(control, false);"
                : string.Empty);
        }
        else
        {
            switch (flaw)
            {
                case DemoCollectionFlaw.None:
                    lines.Add("        Rebuilding.Set(control, true);");
                    lines.Add("        control.Items.Clear();");
                    lines.Add("        Rebuilding.Set(control, false);");
                    break;

                case DemoCollectionFlaw.Silenced:
                    lines.Add("        using (SelectionEcho.Silence(control))");
                    lines.Add("        {");
                    lines.Add("            control.Items.Clear();");
                    lines.Add("        }");
                    break;

                default:
                    lines.Add("        control.Items.Clear();");
                    break;
            }
        }

        lines.Add("    }");
        lines.Add("}");
        return lines.ToArray();
    }

    private enum DemoAnyFlaw
    {
        None,
        NoWindow,
        Registered,
        NoEchoGuard,
        MountOnly,

        /// <summary>写在<b>另一个</b>类里（类没登记），用来验豁免的颗粒度。</summary>
        OtherClass,

        /// <summary>辅助方法<b>递归调用自己</b>，调用点在静默窗里。</summary>
        Recursion,

        /// <summary>同上，但那一次<b>外层调用点裸着</b>（递归不该成为放行裸调用的理由）。</summary>
        RecursionUnguarded,
    }

    /// <summary>第九道的合成样本。</summary>
    private static List<string> DemoAnyWrite(DemoAnyFlaw flaw)
    {
        var guard = flaw == DemoAnyFlaw.NoEchoGuard
            ? "    private static readonly WeakTable<DemoSlider, int> States = new();"
            : "    private static readonly EchoGuard ValueEcho = new();";

        // OtherClass 那一档换一个类名：属性照旧写 Header，但类名没登记过。
        var owner = flaw == DemoAnyFlaw.OtherClass ? "DemoOtherHandler" : "DemoAnyHandler";

        var lines = new List<string>
        {
            $"internal sealed class {owner} : ElementHandler<DemoElement, DemoSlider>",
            "{",
            guard,
            string.Empty,
            "    protected override void Update(",
            "        Reconciler reconciler, DemoElement o, DemoElement n, DemoSlider control)",
            "    {",
        };

        if (flaw == DemoAnyFlaw.None)
        {
            lines.Add("        using (ValueEcho.Silence(control))");
            lines.Add("        {");
            lines.Add("            control.StepFrequency = n.Step;");
            lines.Add("        }");
        }
        else if (flaw == DemoAnyFlaw.Registered || flaw == DemoAnyFlaw.OtherClass)
        {
            lines.Add("        PropWriter.Set(o.Header, n.Header, value => control.Header = value);");
        }
        else if (flaw == DemoAnyFlaw.NoWindow)
        {
            lines.Add("        control.StepFrequency = n.Step;");
        }
        else if (flaw == DemoAnyFlaw.Recursion)
        {
            lines.Add("        using (ValueEcho.Silence(control))");
            lines.Add("        {");
            lines.Add("            ApplyAny(control, n);");
            lines.Add("        }");
        }
        else if (flaw == DemoAnyFlaw.RecursionUnguarded)
        {
            lines.Add("        ApplyAny(control, n);");
        }

        lines.Add("    }");

        // 递归辅助方法本体：写在刚 new 出来 / 正在填的实例上，未登记。
        if (flaw is DemoAnyFlaw.Recursion or DemoAnyFlaw.RecursionUnguarded)
        {
            lines.Add(string.Empty);
            lines.Add("    private static void ApplyAny(DemoSlider control, DemoElement n)");
            lines.Add("    {");
            lines.Add("        control.StepFrequency = n.Step;");
            lines.Add("        ApplyAny(control, n);");
            lines.Add("    }");
        }

        if (flaw == DemoAnyFlaw.MountOnly)
        {
            lines.Add(string.Empty);
            lines.Add("    protected override DemoSlider Mount(Reconciler reconciler, DemoElement element)");
            lines.Add("    {");
            lines.Add("        var native = new DemoSlider();");
            lines.Add("        native.StepFrequency = element.Step;");
            lines.Add("        return native;");
            lines.Add("    }");
        }

        lines.Add("}");
        return lines;
    }

    /// <summary>这个窗罩的是不是 <c>Minimum</c> / <c>Maximum</c>（决定该由第八道还是第九道认领）。</summary>
    private static bool IsRangeWindow(IReadOnlyList<string> lines, int usingLine, int close)
    {
        for (var i = usingLine; i < close && i < lines.Count; i++)
        {
            if (RangeWrite.IsMatch(lines[i]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>静默窗那块（<c>using { … }</c>）结束之后的行号，供"把窗挪到写入之后"用。</summary>
    private static int WindowClose(IReadOnlyList<string> lines, int usingLine)
    {
        var indent = lines[usingLine].Length - lines[usingLine].TrimStart().Length;

        for (var i = usingLine + 1; i < lines.Count; i++)
        {
            var line = lines[i];

            if (line.Trim() == "}" &&
                line.Length - line.TrimStart().Length == indent)
            {
                return i + 1;
            }
        }

        return usingLine + 1;
    }

    /// <summary>第八道的合成样本。</summary>
    private static List<string> DemoRange(DemoRangeFlaw flaw)
    {
        var guard = flaw == DemoRangeFlaw.NoEchoGuard
            ? "    private static readonly WeakTable<DemoSlider, int> States = new();"
            : "    private static readonly EchoGuard ValueEcho = new();";

        var lines = new List<string>
        {
            "internal sealed class DemoRangeHandler : ElementHandler<DemoElement, DemoSlider>",
            "{",
            guard,
            string.Empty,
            "    protected override void Update(",
            "        Reconciler reconciler, DemoElement o, DemoElement n, DemoSlider control)",
            "    {",
        };

        var helper = flaw is DemoRangeFlaw.HelperSilenced or DemoRangeFlaw.HelperUnsilenced
            or DemoRangeFlaw.HelperMountOnly;

        var windowed = flaw is DemoRangeFlaw.None or DemoRangeFlaw.HelperSilenced;

        if (windowed)
        {
            lines.Add("        using (ValueEcho.Silence(control))");
            lines.Add("        {");
        }

        // Mount-only 那一档的 Update 不碰区间（否则它自己就是一个没罩窗的调用点）
        lines.Add(flaw == DemoRangeFlaw.HelperMountOnly
            ? "        PropWriter.Set(o.Header, n.Header, value => control.Header = value);"
            : helper
                ? "        ApplyRange(control, n);"
                : "        control.Minimum = n.Min;");

        if (windowed)
        {
            lines.Add("        }");
        }

        lines.Add("    }");

        if (helper)
        {
            lines.Add(string.Empty);
            lines.Add("    private static void ApplyRange(DemoSlider control, DemoElement e)");
            lines.Add("    {");
            lines.Add("        control.Minimum = e.Min;");
            lines.Add("        control.Maximum = e.Max;");
            lines.Add("    }");
        }

        if (flaw is DemoRangeFlaw.HelperSilenced or DemoRangeFlaw.HelperMountOnly)
        {
            lines.Add(string.Empty);
            lines.Add("    protected override DemoSlider Mount(Reconciler reconciler, DemoElement element)");
            lines.Add("    {");
            lines.Add("        var native = new DemoSlider();");
            lines.Add("        ApplyRange(native, element);");
            lines.Add("        return native;");
            lines.Add("    }");
        }

        lines.Add("}");
        return lines;
    }

    private static List<string> StripComments(IReadOnlyList<string> lines)
    {
        var result = new List<string>(lines.Count);

        foreach (var line in lines)
        {
            var t = line.TrimStart();
            result.Add(t.StartsWith("//") || t.StartsWith("///") || t.StartsWith("*") ? string.Empty : line);
        }

        return result;
    }

    /// <summary>一个虚构的受控 handler，按 <paramref name="flaw"/> 弄坏一处。</summary>
    private static List<string> DemoSite(DemoSiteFlaw flaw)
    {
        var lines = new List<string>
        {
            "internal sealed class DemoPickerHandler : ElementHandler<DemoPickerElement, DemoPicker>",
            "{",
            "    protected override void Update(Reconciler r, DemoPickerElement o, DemoPickerElement n, DemoPicker control)",
            "    {",
            "        control.SelectedIndex = n.SelectedIndex;",
            "    }",
            "",
            "    private static void Rebind(DemoPicker control, Action<int>? callback)",
            "    {",
            "        control.SelectionChanged += (s, args) => callback?.Invoke(control.SelectedIndex);",
            "    }",
            "}",
        };

        switch (flaw)
        {
            case DemoSiteFlaw.NoChannel:
                lines.RemoveAll(l => l.Contains("SelectionChanged"));
                return lines;

            case DemoSiteFlaw.None:
                lines.InsertRange(4, new[]
                {
                    "        SelectionEcho.Expect(control, n.SelectedIndex);",
                });
                lines.InsertRange(6, new[]
                {
                    "        if (SelectionEcho.Consume(control, control.SelectedIndex)) return;",
                });
                lines.AddRange(new[]
                {
                    "",
                    "    protected override void Unmount(Reconciler r, DemoPicker control)",
                    "    {",
                    "        SelectionEcho.Forget(control);",
                    "    }",
                });
                return lines;

            default:
                return lines;
        }
    }

    /// <summary>把 <see cref="DemoSite"/> 弄坏的方式。</summary>
    private enum DemoSiteFlaw
    {
        None,
        NoGuard,
        NoChannel,
    }

    /// <summary>
    /// 第七道：<b>handler 之外</b>写用户可改属性的地方，必须逐一登记，并且登记里
    /// 写的"靠什么中和"必须在真实源码里真的还在。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 前六道的扫描口径都是 <c>Handlers.*.cs</c>——从来没人问过"为什么只扫这些文件"。
    /// 把口径扩到 <c>Reactor.uwp</c> 全树量一遍，多出来的就一处真洞口：
    /// <c>Localization.ApplyUid</c> 给 <c>x:Uid</c> 套 resw 里的 <c>Uid/Text</c>
    /// （<c>Localization.cs:83</c>）。它跑在 <c>Build</c> 的<b>最后</b>
    /// （<c>Reconciler.cs:102</c>），也就是 <c>handler.Mount</c> 已经订阅之后——
    /// 于是那一笔写抛出来的 <c>TextChanged</c> 没有任何回声登记（<c>ApplyUid</c>
    /// 拿不到 <c>TextBoxHandler</c> 的 <c>TextEcho</c>），会被当成用户输入回调出去：
    /// 界面上是"输入框的初始值被 resw 里的串顶掉，还多一次 <c>OnChanged</c>"。
    /// </para>
    /// <para>
    /// 这一道与第五道的分工：第五道管"<b>属性名</b>认不认得"（<c>EchoProne</c> 清单），
    /// 这一道管"<b>写回点在谁手里</b>"。同一个属性名在 handler 里写是受三件套保护的，
    /// 在 handler 外写则完全不在其余六道的视野内——<c>Text</c> 早在 <c>EchoProne</c>
    /// 里，第五道照样一声不吭。
    /// </para>
    /// <para>
    /// 判据刻意做成"实测写回点集合 <b>必须恰好等于</b>登记表"：多了报警（新洞口没人认领），
    /// 少了也报警（登记已经失效）。光登记一句话是不够的——所以每条登记还带一个
    /// <c>Anchor</c>（方法名 + 必须在方法体里匹配到的正则），删掉那段中和代码就会红。
    /// 这样"登记了但没修"也藏不住。
    /// </para>
    /// </remarks>
    /// <summary>
    /// 第十二道契约：<b>事件订阅必须幂等</b>，或者登记为"一次性"并写明理由。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 前十道全从"<b>写</b>"那一侧出发（往控件上写什么、写在什么窗里）。
    /// 这一道看的是另一半——<b>接</b>的那一侧：`X.Event += h`。
    /// </para>
    /// <para>
    /// 危险只在一种形状上：订阅点<b>每次 Patch 都会走到</b>，却没有幂等保护。
    /// `Rebind` 正是这种——它每次 Patch 都被调用，用来把回调换成捕获了新 state 的闭包。
    /// 里面一个裸 `+=` 就是每渲染一次叠一层，用户点一下回调跑 N 遍。
    /// 表现为"点了之后状态跳来跳去"，与受控值被写歪是同一类症状、不同入口。
    /// </para>
    /// <para>
    /// 幂等有两种写法，两种都认（只认一种会逼人改写法而不是改语义）：
    /// <b>(a) 表驱动</b>——`+=` 罩在 `if (!Table.ContainsKey(control))` 里，
    /// 只订一次、之后换表里的委托；<b>(b) 配对退订</b>——同一个方法体里有
    /// `<c>.同一个事件 -=</c>`（先摘旧的再挂新的，或挂一个自摘的一次性 handler）。
    /// </para>
    /// <para>
    /// 两种都不是的必须登记。注意 <b>(b) 的口径是"同一个方法内"</b>：
    /// `+=` 在 `Mount` 而 `-=` 在 `Unmount` <b>不算</b>——那条路径安全靠的是
    /// "Mount 每实例只跑一次"，不是靠配对，所以它走登记（<c>BreadcrumbBar</c> 正是这档）。
    /// 口径再放宽到"同一个类里"就废了：`+=` 在 `Update`、`-=` 只在 `Unmount`
    /// 这种真漏也会蒙混过关，而它正是这一道要拦的形状。
    /// </para>
    /// </remarks>
    private static void SubscriptionsAreIdempotent()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            Program.Check("定位到框架源码（第十二道）", false, "找不到 Reactor.uwp");
            return;
        }

        var parsed = files
            .Select(p => (Path: p, Lines: StripComments(File.ReadAllLines(p)).ToArray()))
            .ToList();

        var sites = parsed.Sum(f => SubscriptionSites(f.Lines).Count);
        var rawAdds = parsed.Sum(f => RawCompoundAdds(f.Lines));

        var found = new List<(string File, string Event)>();

        foreach (var f in parsed)
        {
            foreach (var site in SubscriptionSites(f.Lines))
            {
                if (IsIdempotentSubscription(f.Lines, site))
                {
                    continue;
                }

                found.Add((Relative(f.Path), site.Event));
            }
        }

        var distinct = found.Distinct().OrderBy(t => t.File + "|" + t.Event, StringComparer.Ordinal).ToList();
        var ledger = SubscribeOnce.Select(e => (e.File, e.Event))
            .OrderBy(t => t.File + "|" + t.Event, StringComparer.Ordinal)
            .ToList();

        var unknown = distinct.Except(ledger).ToList();
        var stale = ledger.Except(distinct).ToList();

        Program.Check(
            $"定位到事件订阅点（扫描 {files.Count} 个文件，命中 {sites} 处；另有 {rawAdds - sites} 处 `+=` 按数值累加豁免）",
            sites >= 30,
            "命中数骤降 = 改了正则或换了写法，这条契约正在悄悄失聪");

        // 豁免条数也得有上限口径：官方移植面变大时它只会涨在"数值名字"这一条判据上，
        // 一旦豁免数超过订阅点数，说明判据在吞真事件而不是吞算术。
        Program.Check(
            $"数值累加的豁免数（{rawAdds - sites}）没超过真订阅点数（{sites}）",
            rawAdds - sites <= sites,
            "豁免比真订阅还多 = 这条判据反过来把事件订阅也吞了，得逐条重看 NumericNames");

        Program.Check(
            $"没有幂等保护的订阅点全部有人认领（实测 {distinct.Count} 处 / {found.Count} 个订阅点）",
            unknown.Count == 0 && stale.Count == 0 && distinct.Count > 0,
            (unknown.Count == 0 ? null :
                $"{unknown.Count} 处没人认领：" + string.Join("、", unknown.Select(t => $"{t.File} 的 {t.Event}")) + Environment.NewLine) +
            (stale.Count == 0 ? null :
                $"{stale.Count} 条登记已失效（源码里那个订阅点已经有保护了，或没了）：" +
                string.Join("、", stale.Select(t => $"{t.File} 的 {t.Event}"))));

        Program.Check(
            "合成样本：表驱动（ContainsKey 守卫）→ 不报警",
            UnwaivedSubscriptions(DemoSubscription(DemoSubFlaw.None)).Count == 0,
            "守卫块没被认出来 —— 真源码里 12 处订阅会被误报");

        Program.Check(
            "合成样本：先 -= 再 +=（换委托）→ 不报警",
            UnwaivedSubscriptions(DemoSubscription(DemoSubFlaw.Paired)).Count == 0,
            "配对退订没被认出来 —— 真源码里 15 处订阅会被误报");

        Program.Check(
            "合成样本：裸 +=（每次 Patch 叠一层）→ 必须报警",
            UnwaivedSubscriptions(DemoSubscription(DemoSubFlaw.Bare)).Count == 1,
            "裸订阅也照样绿 —— 这条契约是摆设");

        Program.Check(
            "合成样本：`+=` 在 Update、`-=` 只在 Unmount → 必须报警",
            UnwaivedSubscriptions(DemoSubscription(DemoSubFlaw.UnsubscribedElsewhere)).Count == 1,
            "配对退订的口径放到\"同一个类\"就废了：这正是要拦的形状（Patch 每次叠一层）");

        // 钩子形状：订阅点紧跟在同一个方法里的一个局部函数之后（`void handler(…)` 写完再
        // `settings.Changed += handler`，退订写在 cleanup 里）。这一族的窗口曾经是那个
        // 局部函数的块——配对退订被切到窗外，真订阅被误报成没人认领。
        Program.Check(
            "合成样本：钩子形状，+= 在局部函数之后、-=(cleanup) 在同法 → 不报警",
            UnwaivedSubscriptions(DemoHookSubscription(false)).Count == 0,
            "窗口还是切在兄弟块上：环境钩子那一族会被误报");

        Program.Check(
            "合成样本：钩子形状，+= 在局部函数【里面】、退订在块外 → 必须报警",
            UnwaivedSubscriptions(DemoHookSubscription(true)).Count == 1,
            "窗口放宽到整个方法了：块里没有配对的订阅会蒙混过关，这一道正是要拦它");

        MutationsOfRealSubscriptions();
    }

    /// <summary>一段合成源码里，既没幂等保护、也没登记过的一次性订阅。</summary>
    private static List<string> UnwaivedSubscriptions(IReadOnlyList<string> lines)
    {
        var result = new List<string>();

        foreach (var site in SubscriptionSites(lines))
        {
            if (IsIdempotentSubscription(lines, site))
            {
                continue;
            }

            result.Add($"第 {site.Index + 1} 行  {site.Method}.{site.Event}");
        }

        return result;
    }

    /// <summary>
    /// 承重自查：<b>把真源码里每个订阅点的幂等保护拆掉，违约数必须增加</b>。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 关键在"瞄准谁"。一开始我按"所有含 <c>ContainsKey</c> 的行"和"所有 <c>-=</c> 行"
    /// 两批去拆，立刻踩到两个坑：
    /// 一是<b>已豁免订阅的 <c>-=</c></b>（<c>BreadcrumbBar.Unmount</c> 那条）——
    /// 那个订阅点本来就是靠"Mount 只跑一次"过关的，拆它的 <c>-=</c> 当然不该有事；
    /// 二是<b><c>+=</c> 与 <c>-=</c> 在同一行</b>（<c>InputApplier.ApplyKeyEvents</c>
    /// 把两个委托当参数传进 <c>RebindKeyEvent</c>）——整行注释掉连订阅点一起没了，
    /// 违约数反而<b>下降</b>，照样判"没报"。
    /// </para>
    /// <para>
    /// 所以改成从订阅点反查"是谁在保护它"：守卫就改守卫那一行，
    /// 配对就把方法体内该事件的<b>全部</b> <c>-=</c> 一起改掉（改一处留一处仍然成对，
    /// 会假绿）。拆法是改字符串、不删行——删行会让括号配平塌掉，
    /// 扫描器会把它读成"结构坏了"而不是"保护没了"。
    /// </para>
    /// <para>
    /// 计数跨文件求和：只在被改的那个文件里数，违约冒到别处就看不见了。
    /// </para>
    /// </remarks>
    private static void MutationsOfRealSubscriptions()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            return;
        }

        var waived = SubscribeOnce.Select(e => (e.File, e.Event)).ToList();
        var guardJobs = new List<(string Path, int Line, string Label)>();
        var pairJobs = new List<(string Path, List<int> Lines, string Label)>();
        var guardSeen = new HashSet<string>(StringComparer.Ordinal);
        var pairSeen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var path in files)
        {
            var lines = StripComments(File.ReadAllLines(path)).ToArray();
            var depths = Depths(lines);
            var rel = Relative(path);

            foreach (var site in SubscriptionSites(lines))
            {
                if (waived.Contains((rel, site.Event)))
                {
                    continue;
                }

                var guard = GuardLine(lines, depths, site.Index, site.Start);

                if (guard >= 0)
                {
                    if (guardSeen.Add($"{rel}:{guard}"))
                    {
                        guardJobs.Add((path, guard, $"{rel}:{guard + 1} 守卫 {site.Event}"));
                    }

                    continue;
                }

                var pairs = UnsubscribeLines(lines, site);

                if (pairs.Count == 0)
                {
                    continue;
                }

                var key = $"{rel}:{string.Join(",", pairs)}";

                if (pairSeen.Add(key))
                {
                    pairJobs.Add((path, pairs, $"{rel} 的 {site.Event} 配对退订（{pairs.Count} 行）"));
                }
            }
        }

        var before = SubscriptionViolationCount(files);
        var guardMissed = new List<string>();
        var pairMissed = new List<string>();

        foreach (var job in guardJobs)
        {
            var after = Mutate(
                job.Path,
                (i, l) => i == job.Line ? l.Replace("ContainsKey", "AlwaysTrue") : null);

            if (after <= before)
            {
                guardMissed.Add($"{job.Label}：拆掉守卫后违约数 {before} → {after}");
            }
        }

        foreach (var job in pairJobs)
        {
            var after = Mutate(
                job.Path,
                (i, l) => job.Lines.Contains(i) ? l.Replace("-=", "/*drop*/") : null);

            if (after <= before)
            {
                pairMissed.Add($"{job.Label}：拆掉退订后违约数 {before} → {after}");
            }
        }

        Program.Check(
            $"变异：拆掉真源码里的 ContainsKey 守卫（{guardJobs.Count} 处）都必须多报违约",
            guardJobs.Count >= 6 && guardMissed.Count == 0,
            guardMissed.Count == 0 ? null : string.Join(Environment.NewLine, guardMissed));

        Program.Check(
            $"变异：拆掉真源码里的配对退订（{pairJobs.Count} 处）都必须多报违约",
            pairJobs.Count >= 6 && pairMissed.Count == 0,
            pairMissed.Count == 0 ? null : string.Join(Environment.NewLine, pairMissed));

        // 变异完必须**真的还原**，这不是洁癖：本仓库出现过一次"跑到一半被打断，
        // 拆掉的 `-=` 留在真源码里"——`Internal/ToolTips.cs` 被写成
        // `tip.Closed /*drop*/ closed;`，于是整个框架编不过（`-=` 是这一行的全部语法作用，
        // 注释掉它等于连语句一起废掉）。第十二道后来靠"订阅点没人认领"把它报了，
        // 但那是**下一次跑测试**才知道的事；而它报的是"违约"，不是"这里曾被变异过"。
        // 所以还原这一头必须自己证明自己干净。
        Program.Check(
            $"变异结束后真源码逐字节还原（本轮改写 {MutatedPaths} 次）",
            RestoreFailures.Count == 0,
            RestoreFailures.Count == 0 ? null : string.Join(Environment.NewLine, RestoreFailures));
    }

    /// <summary>
    /// 按 <paramref name="rewrite"/> 改写若干行（返回 null 表示原样保留），
    /// 数一遍<b>全树</b>的订阅违约数，然后还原文件。
    /// </summary>
    /// <remarks>
    /// 改写一律用"替换行内字符串"，不整行注释掉：<c>+=</c> 与 <c>-=</c> 同在一行时，
    /// 整行干掉会连订阅点一起抹掉，违约数不升反降。
    /// </remarks>
    private static int Mutate(string path, Func<int, string, string?> rewrite) =>
        MutateCounted(path, rewrite, () => SubscriptionViolationCount(FrameworkFiles()))[0];

    /// <summary>
    /// 按 <paramref name="rewrite"/> 改写若干行（返回 null 表示原样保留），
    /// 跑一遍<b>全部</b>计数器，然后逐字节还原。
    /// </summary>
    /// <remarks>
    /// 计数器<b>可以有多个</b>：一条新契约要证明自己不是重复防线，
    /// 就得拿老契约去量同一批变异（见第十四道）。
    /// </remarks>
    /// <summary>本进程里变异 helpers 改写过真源码的次数（只为把话说清：还原检查覆盖了多少次）。</summary>
    private static int MutatedPaths;

    /// <summary>改写之后没能逐字节还原的文件。应为空；非空就是真源码被留在了变异态。</summary>
    private static readonly List<string> RestoreFailures = new();

    private static int[] MutateCounted(
        string path, Func<int, string, string?> rewrite, params Func<int>[] counters)
    {
        // 还原必须<b>逐字节</b>：`File.WriteAllLines` 一律按 `Environment.NewLine` 重拼，
        // 而这个仓库是混合换行的（`Core/`、`Elements/` 里有一批裸 LF 的文件）。
        // 哪天有人往这种文件里加一个订阅，跑一次测试就会把整个文件悄悄改成 CRLF，
        // 于是 `git status` 把整个文件显示为已改 —— 与"变异没还原"看起来一模一样。
        var original = File.ReadAllBytes(path);
        var eol = original.AsSpan().IndexOf((byte)'\r') >= 0 ? "\r\n" : "\n";
        var lines = File.ReadAllLines(path);

        MutatedPaths++;

        try
        {
            var mutated = new List<string>(lines.Length);

            for (var i = 0; i < lines.Length; i++)
            {
                mutated.Add(rewrite(i, lines[i]) ?? lines[i]);
            }

            File.WriteAllText(path, string.Join(eol, mutated));
            return counters.Select(c => c()).ToArray();
        }
        finally
        {
            File.WriteAllBytes(path, original);

            // 自己复核还原：跑中断（Ctrl+C / 进程被杀）时这段不会执行，那一路由第十二道
            // （"没有幂等保护的订阅点必须有人认领"）在下一轮兜住——它真兜过一次
            // （`Internal/ToolTips.cs` 被留在 `tip.Closed /*drop*/ closed;`，框架编不过）。
            // 这里守的是另一类：还原写的不是同一份字节。
            if (!File.ReadAllBytes(path).SequenceEqual(original))
            {
                RestoreFailures.Add($"{Relative(path)}：变异后没能逐字节还原");
            }
        }
    }

    /// <summary>全树里"既没幂等保护也没登记"的订阅点数。</summary>
    private static int SubscriptionViolationCount(IReadOnlyList<string> files)
    {
        var waived = SubscribeOnce.Select(e => (e.File, e.Event)).ToList();
        var total = 0;

        foreach (var path in files)
        {
            var lines = StripComments(File.ReadAllLines(path)).ToArray();

            foreach (var site in SubscriptionSites(lines))
            {
                if (IsIdempotentSubscription(lines, site))
                {
                    continue;
                }

                if (waived.Contains((Relative(path), site.Event)))
                {
                    continue;
                }

                total++;
            }
        }

        return total;
    }

    /// <summary>
    /// 第十二道的豁免登记：<b>一次性</b>的订阅点（所在方法每个控件实例至多跑一次）。
    /// </summary>
    /// <remarks>
    /// 登记门槛与第九道一样：<b>说得出"为什么它不会被叠第二次"</b>。
    /// 这套表是"实测集合必须恰好等于登记表"，所以既漏不掉新的、也塞不进没用的。
    /// </remarks>
    private static readonly (string File, string Event, string Reason)[] SubscribeOnce =
    {
        ("Core/Navigation/TransitionEngine.cs", "Completed",
            "官方 TransitionEngine 的 CompositionScopedBatch.Completed —— 一次性对象"
            + "（每个 batch 只触发一次），每次过渡建一个 batch 订一次。"
            + "且官方在订阅前已判定「batch 是否已完成」，因为无动画时 batch 会立即完成，"
            + "事后再挂的处理器永不执行，那会让旧页永不卸载、生命周期钩子永不触发（导航卡死）"),
        ("Core/Component.cs", "RouteChanged",
            "UseNavigation 的 root 模式：订阅写在 `if (holder.Current is null)` 分支里，"
            + "handle 一旦建好就不再进那个分支，所以每个组件实例最多订一次；"
            + "而且它是官方 internal 事件（专供宿主挂重渲染），不是控件事件"),
        ("Core/Navigation/NavigationHostLifecycle.cs", "RouteChanged",
            "导航宿主（官方 NavigationHostLifecycle 的移植）：+= 在 MountIntoGrid，"
            + "每个宿主 Grid 实例只挂一次、随 Grid 一生；换句柄时先 -= 旧的再挂新的"
            + "（Update 的 handle 变更分支），卸载经 Reconciler.CleanupNavigationHostNode 摘掉。"
            + "与 BreadcrumbBar 同形（Mount 订 / Unmount 摘，安全靠 Mount 每实例只跑一次）；"
            + "且订阅的是框架自己的路由事件，不是控件事件"),
        ("Data/Providers/ObservableListDataSource.cs", "CollectionChanged",
            "数据源（官方 src/Reactor/Data/Providers 的移植）：`+=` 在构造函数里，"
            + "`-=` 在 Dispose。它与控件 handler 不同形——数据源不是每次 Patch 重建的对象，"
            + "由使用者持有一份，构造至多跑一次，没有 Patch 路径可叠第二层"),
        ("Data/Providers/ObservableListDataSource.cs", "PropertyChanged",
            "同文件的 SubscribeItem：`+=` 罩在 `if (… && _subscribedItems.Add(item))` 里——"
            + "HashSet.Add 对已存在的元素返回 false，所以同一个项至多订一次，"
            + "移除与 Reset 都走 UnsubscribeItem/UnsubscribeAll 摘掉。"
            + "登记而不是算幂等的原因：那道守卫是无花括号的单语句 if，"
            + "而 GuardLine 只认「带 { } 的 ContainsKey 守卫」那一形状（见其块起止判定）"),
        ("Hosting/ReactorApplication.cs", "Closed",
            "应用级：OnLaunched 里订一次，生命周期与进程同长，没有 Patch 路径"),
        ("Hosting/ReactorApplication.cs", "LayoutMetricsChanged",
            "应用级：ExtendIntoTitleBar 里订一次；标题栏只铺一次"),
        ("Hosting/ReactorHost.cs", "ActualThemeChanged",
            "宿主构造里订一次，宿主进程内只有一个"),
        ("Hosting/ReactorHost.cs", "MapChanged",
            "宿主构造里订一次；同上"),
        // 窗口宿主层（W2.1）：五个订阅点全在 WireEvents 里，与 ObservableListDataSource 同形
        // （构造订 / Dispose 摘），安全靠的是"这个方法每实例至多跑一次"，不是靠配对。
        // 而"每实例一次"这一半由 ReactorApp.AttachPrimaryWindow 的 ??= 保证——
        // 那一处若改成每次都 new，这五条登记立刻变成真漏（WindowHostTests 钉着 ??=）。
        ("Hosting/ReactorWindow.cs", "SizeChanged",
            "窗口宿主：`+=` 在 WireEvents（构造函数里唯一一次调用点），`-=` 在 UnwireEvents（Dispose）。"
            + "实例由 ReactorApp.AttachPrimaryWindow 用 `??=` 建，一个进程只可能有一个，"
            + "没有 Patch 路径可叠第二层"),
        ("Hosting/ReactorWindow.cs", "Activated",
            "同上（同一个 WireEvents / UnwireEvents 配对，同一个实例）"),
        ("Hosting/ReactorWindow.cs", "VisibilityChanged",
            "同上"),
        ("Hosting/ReactorWindow.cs", "Closed",
            "同上；这一条还要多一句：Dispose 是 Window.Closed 的回调里跑的，"
            + "摘的就是当下正在派发的这一个事件，UWP 面上允许（先摘后返回不影响本轮派发）"),
        ("Hosting/ReactorWindow.cs", "DpiChanged",
            "同上，但源不同：订的是 DisplayInformation.GetForCurrentView() 那个对象，"
            + "它按视图缓存，一个视图一个实例 ⇒ 同样叠不上第二层"),
        ("Internal/Handlers.Controls.cs", "ContainerContentChanging",
            "ListView / GridView：订在 Initialize（每控件一次），没有 Patch 路径；"
            + "用途是把项元素的 AutomationProperties.Name 传给虚拟化生成的项容器"
            + "（项本身是控件时 UWP 不会自己推导容器名）"),
        ("Internal/Handlers.Template.cs", "ItemClicked",
            "BreadcrumbBar：`+=` 在 Mount（每实例一次），`-=` 在 Unmount。"
            + "它安全靠的是 Mount 只跑一次，不是靠配对——所以登记而不是算幂等"),
        ("Internal/Handlers.Virtual.cs", "Loaded",
            "自绘（Canvas）路径：Mount 里订一次，用于首次布局拿到 Viewport"),
        ("Internal/Handlers.Virtual.cs", "SizeChanged",
            "自绘路径：Mount 里订一次；同上"),
        ("Internal/Handlers.Virtual.cs", "ViewChanged",
            "自绘路径：Mount 里订一次；同上"),
        ("Internal/Handlers.Menus.cs", "Click",
            "MenuFlyoutItem：菜单每次整体重建（见 MenuFlyouts 的注释），+= 挂在刚 new 出来的"
            + "那个实例上，旧项连同它的订阅一起回收——没有 Patch 路径，也就叠不上第二层"),
        ("Internal/Handlers.Shell.cs", "Click",
            "AppBarButton：命令组与菜单同形（见 CommandBarHandler.ApplyCommands 的注释），"
            + "整组重建、+= 挂在刚 new 出来的那个实例上，没有 Patch 路径可叠"),
        ("Internal/Handlers.Shell.cs", "Checked",
            "AppBarToggleButton：与 AppBarButton 同一个形状，+= 挂在刚 new 出来的那个"
            + "实例上；旧实例走 AppBarCommands.Unmount 摘掉回声登记"),
        ("Internal/Handlers.Shell.cs", "Unchecked",
            "AppBarToggleButton：同上（Checked / Unchecked 是一对，各记一条）"),
        ("Internal/Handlers.Views.cs", "Loaded",
            "ParallaxView：参照的那个兄弟要等进了可视树才数得出来（Mount 那一刻还问不到"
            + " Parent），所以 `+=` 在 Mount（每实例一次），`-=` 在 Unmount"),
        ("Internal/Handlers.Overlays.cs", "Loaded",
            "TeachingTip：目标要等进了可视树才认得出（Mount 那一刻还问不到 Parent），"
            + "所以 `+=` 在 Mount（每实例一次），`-=` 在 Unmount —— 安全靠的是 Mount 只跑一次"),
        // 顶栏（W3.1）：订的是 handler 自己 new 出来的内层那一行，不是宿主控件，
        // 所以这条没有 Unmount 侧的 `-= `也带不走别人的订阅。
        ("Internal/Handlers.TitleBar.cs", "SizeChanged",
            "顶栏窄窗退紧凑那台小状态机（官方 TitleBar.cpp:163-193 的 OnSizeChanged 移植）："
            + "`+=` 写在 BuildVisualTree 里，而它在整个 handler 里只有一个调用点——Mount；"
            + "本类型没重写 CanReuse，基类默认 `=> true`（ElementHandler.cs:106-108），"
            + "于是换帧走的是同一只控件上的 Update，不会二次 Mount，换新控件就是新实例。"
            + "订的对象是 BuildVisualTree 里自己 new 的那个内层 layout Grid：它只挂在本次 Mount "
            + "新建的宿主 Grid 下面，与控件同生同死，闭包只捕获同一棵子树的 parts，"
            + "没有跨实例状态可叠第二层。与 BreadcrumbBar / NavigationHostLifecycle 同一形状。"),
        ("Internal/Handlers.Views.cs", "Invoked",
            "SwipeItem：与命令条 / 菜单同一个形状（见 SwipeControlHandler.ApplyItems 的注释），"
            + "整组重建、`+=` 挂在刚 new 出来的那个实例上，没有 Patch 路径可叠"),
        ("Internal/Handlers.Commanding.cs", "Invoked",
            "CommandHost 的快捷键（官方 CompositeLifecycle.cs:971 那一条）：`Invoked +=` 只出现在 "
            + "Attach 里，而 Attach 的唯一调用点在 ApplyAccelerators 拆旧建新那一段——进 Attach 之前"
            + "一定先跑过 ClearAccelerators，它对旧表逐条 DetachEntry（`-= 同一份`委托、并把槽清空）。"
            + "所以每张原生 KeyboardAccelerator 至多订一次：订的是刚 new 出来的那一只，旧的一只在订新"
            + "的那一轮就已经摘干净并从集合里清掉。定义逐条没变那一支根本不进 Attach，只换槽里的命令。"
            + "登记而不是算幂等的原因：配对跨了方法（`+=` 在 Attach，`-=` 在 DetachEntry），"
            + "而两种口径都按\"同一个方法体内\"找——同一条形状在 Handlers.Text.cs 的 ClickSlot 那笔登记里"
            + "已经写明是有意不并进来的。"),
        ("Internal/Handlers.Text.cs", "Click",
            "富文本行内链接（官方 issue #479 的点击模式）：`+=` 在 SetClickCallback，"
            + "罩在 `if (target.GetValue(ClickSlotProperty) is not ClickSlot)` 之下——"
            + "同一个原生 Hyperlink 的跳板至多订一次，之后每轮换绑只改槽里的 Action"
            + "（官方那条\"改映射不改订阅\"的语义，映射从弱表换成了附加属性，"
            + "因为按 sender 查表在 RCW 换包装时会静默失灵，见 DetachedContractTests.SenderIdentity）；"
            + "退回导航模式与整篇重建都走 ClearClickCallback 真的 `-= 同一份委托`。"
            + "登记而不是算幂等的原因：守卫查的是附加属性而不是表的 ContainsKey，"
            + "而配对退订在另一个方法里，两种形状都不落进那两道口径"),
        ("Input/FocusManager.cs", "CurrentChanged",
            "ElementRef<T> 的 typed 转发器（官方 Input/FocusManager.cs 原样搬运）："
            + "`+=` 写在 add 访问器里、罩在 `if (!_typedCurrentChangedForwarderAttached)` 之下，"
            + "`-=` 写在 remove 访问器里、罩在 `if (_typedCurrentChanged is null && "
            + "_typedCurrentChangedForwarderAttached)` 之下——内层事件在每个 typed ref 上"
            + "至多挂一份，最后一个订阅者走了就摘掉，形状上是配对的，只是配对跨了访问器块。"
            + "不并进那两种幂等口径的原因：两者都按\"同一个方法体内\"找配对，"
            + "而 add / remove 是两个访问器；订的也不是控件事件，是框架自己的 ref 槽事件"),
    };

    /// <summary>`X.Event +=` 的订阅点（含所在方法的行范围，便于查配对退订）。</summary>
    private static List<(int Index, string Event, string Method, int Start, int End)> SubscriptionSites(
        IReadOnlyList<string> lines)
    {
        var result = new List<(int, string, string, int, int)>();
        var depths = Depths(lines);

        for (var i = 0; i < lines.Count; i++)
        {
            var m = Subscribe.Match(lines[i]);

            if (!m.Success)
            {
                continue;
            }

            // 撞 shapes 的算术累加（`x.Layout.MainDim += …`）不是订阅点。
            if (NumericNames.Value.Contains(m.Groups[1].Value))
            {
                continue;
            }

            var (start, end, name) = EnclosingMethod(lines, depths, i);
            result.Add((i, m.Groups[1].Value, name, start, end));
        }

        return result;
    }

    /// <summary>
    /// 只看形状、不做数值筛除的 <c>+=</c> 命中数。与 <see cref="SubscriptionSites"/>
    /// 的差就是"被判为算术累加"的条数——第十二道把它打进读数，别让这条豁免悄悄长大。
    /// </summary>
    private static int RawCompoundAdds(IReadOnlyList<string> lines)
    {
        var count = 0;
        foreach (var line in lines)
        {
            if (Subscribe.IsMatch(line))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>订阅点是否幂等：表驱动守卫，或同一方法内有配对退订。</summary>
    private static bool IsIdempotentSubscription(
        IReadOnlyList<string> lines, (int Index, string Event, string Method, int Start, int End) site)
    {
        if (GuardLine(lines, Depths(lines), site.Index, site.Start) >= 0)
        {
            return true;
        }

        return UnsubscribeLines(lines, site).Count > 0;
    }

    /// <summary>方法体内给这个事件退订的行。</summary>
    private static List<int> UnsubscribeLines(
        IReadOnlyList<string> lines, (int Index, string Event, string Method, int Start, int End) site)
    {
        var unsub = new Regex(@"\." + Regex.Escape(site.Event) + @"\s*-=", RegexOptions.Compiled);
        var result = new List<int>();

        for (var i = site.Start; i <= site.End && i < lines.Count; i++)
        {
            if (unsub.IsMatch(lines[i]))
            {
                result.Add(i);
            }
        }

        return result;
    }

    /// <summary>
    /// 罩住 <paramref name="index"/> 的那个 <c>if (!某表.ContainsKey(...))</c> 所在行；没有则 -1。
    /// </summary>
    private static int GuardLine(
        IReadOnlyList<string> lines, int[] depths, int index, int floor)
    {
        for (var j = index - 1; j >= Math.Max(0, floor); j--)
        {
            if (!lines[j].Contains("ContainsKey") || !lines[j].Contains("!"))
            {
                continue;
            }

            // 这个 if 的块从哪一行的 `{` 开始。
            var open = -1;

            for (var k = j; k < Math.Min(j + 3, lines.Count); k++)
            {
                if (lines[k].Contains('{'))
                {
                    open = k;
                    break;
                }
            }

            if (open < 0 || depths[index] <= depths[j])
            {
                continue;
            }

            // 块得一路罩到这一行：中途回到 if 所在深度就说明已经出块了。
            var covered = true;

            for (var k = open + 1; k <= index; k++)
            {
                if (depths[k] <= depths[j])
                {
                    covered = false;
                    break;
                }
            }

            if (covered)
            {
                return j;
            }
        }

        return -1;
    }

    /// <summary>每行<b>起始</b>处的花括号深度。</summary>
    private static int[] Depths(IReadOnlyList<string> lines)
    {
        var result = new int[lines.Count];
        var depth = 0;

        for (var i = 0; i < lines.Count; i++)
        {
            result[i] = depth;
            depth += Balance(lines[i]);
        }

        return result;
    }

    /// <summary>
    /// 包住第 <paramref name="index"/> 行的那个方法：签名行、方法体末行、方法名。
    /// </summary>
    /// <remarks>
    /// 认的是"往上第一个处在更外一层深度、且长得像方法签名"的行；
    /// 方法体末行是深度回到签名层、且净值为负的那一行（即方法自己的闭括号）。
    /// 嵌套块的闭括号深度更深，不会被误当成方法结尾。
    /// </remarks>
    private static (int Start, int End, string Name) EnclosingMethod(
        IReadOnlyList<string> lines, int[] depths, int index)
    {
        var skipped = false;

        for (var j = index; j >= 0; j--)
        {
            if (depths[j] > depths[index] || !IsMethodSignature(lines[j]))
            {
                continue;
            }

            var name = MethodSignature.Match(lines[j]).Groups[1].Value;

            var end = -1;

            for (var k = j + 1; k < lines.Count; k++)
            {
                if (depths[k] == depths[j] + 1 && Balance(lines[k]) < 0)
                {
                    end = k;
                    break;
                }
            }

            // 候选块没罩住这一行 ⇒ 这个签名不是这一行的<b>外层</b>方法，而是写在它前面的
            // 一个兄弟块（局部函数、一段 lambda）。拿兄弟块当窗口会把同一方法里的配对退订
            // 切到窗外，于是"有 cleanup 的真订阅"被报成没人认领——环境钩子那一族
            // （UseEffect 的委托里先写 `void handler(…)` 再 `x.Event += handler`）
            // 就是撞在这个形状上第一次报红的。
            if (end >= 0 && end < index)
            {
                skipped = true;
                continue;
            }

            return (j, end < 0 ? lines.Count - 1 : end, name);
        }

        // 往上只找到过"兄弟块"，说明这一行落在一个不是方法签名的块里
        // （事件的 add/remove 访问器、裸 lambda 体）。这时退回<b>最近的那一层花括号块</b>，
        // 不能退回整文件：整文件会把 add 与 remove 两个访问器并成一个窗口，
        // 于是"配对跨了访问器"的订阅被算成同块配对——那正是登记表里
        // `Input/FocusManager.cs 的 CurrentChanged` 那条写明<b>不并进</b>口径的理由。
        // Start 取 0 是有意的：守卫那一行（`if (!x.ContainsKey(…))`）就在块口的上一层，
        // 从块口往下找会把它切在外面；GuardLine 自己会验"这个 if 的块罩不罩得住这一行"，
        // 放宽下界不会把远处的守卫算成它的守卫。
        if (skipped)
        {
            return (0, EnclosingBlockEnd(lines, depths, index), "?");
        }

        return (0, lines.Count - 1, "?");
    }

    /// <summary>罩住这一行的那一层花括号，它的收尾行在哪（找不到就退回文件尾）。</summary>
    private static int EnclosingBlockEnd(IReadOnlyList<string> lines, int[] depths, int index)
    {
        var opener = -1;

        for (var j = index - 1; j >= 0; j--)
        {
            if (depths[j] == depths[index] - 1 && Balance(lines[j]) > 0)
            {
                opener = j;
                break;
            }
        }

        if (opener < 0) return lines.Count - 1;

        for (var k = index; k < lines.Count; k++)
        {
            if (depths[k] == depths[index] && Balance(lines[k]) < 0) return k;
        }

        return lines.Count - 1;
    }

    private static bool IsMethodSignature(string line)
    {
        var t = line.TrimStart();

        if (t.Length == 0 || !MethodSignature.IsMatch(line))
        {
            return false;
        }

        // `if (...)` / `for (...)` / `catch (...)` 这些不是方法；`=> ` 是表达式体成员的调用行。
        foreach (var keyword in StatementKeywords)
        {
            if (t.StartsWith(keyword, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return !line.Contains("=>") && !line.Contains("new ") && !line.TrimEnd().EndsWith(";");
    }

    private static readonly string[] StatementKeywords =
    {
        "if ", "if(", "for ", "for(", "foreach ", "while ", "switch ", "catch ", "else", "do ", "try",
        "lock ", "using ", "fixed ", "return", "throw",
    };

    /// <summary>合成样本：一个 handler 的订阅点，按 <paramref name="flaw"/> 弄坏一处。</summary>
    private static List<string> DemoSubscription(DemoSubFlaw flaw)
    {
        var lines = new List<string>
        {
            "internal sealed class DemoSubHandler : ElementHandler<DemoSubElement, DemoSub>",
            "{",
            "    private static readonly WeakTable<DemoSub, Action<int>?> Callbacks = new();",
            "",
            "    protected override void Update(Reconciler r, DemoSubElement o, DemoSubElement n, DemoSub control)",
            "    {",
            flaw == DemoSubFlaw.UnsubscribedElsewhere
                ? "        control.Changed += OnChanged;"
                : "        Rebind(control, n.OnChanged);",
            "    }",
            "",
            "    protected override void Unmount(Reconciler r, DemoSub control)",
            "    {",
            "        control.Changed -= OnChanged;",
            "        Callbacks.Remove(control);",
            "    }",
            "",
            "    private static void Rebind(DemoSub control, Action<int>? callback)",
            "    {",
        };

        // 四种形状：守卫 / 换委托 / 裸订阅 / 订阅在 Update 而退订在 Unmount。
        if (flaw == DemoSubFlaw.None)
        {
            lines.Add("        if (!Callbacks.ContainsKey(control))");
            lines.Add("        {");
            lines.Add("            Callbacks[control] = null;");
            lines.Add("            control.Changed += OnChanged;");
            lines.Add("        }");
        }
        else if (flaw == DemoSubFlaw.Paired)
        {
            lines.Add("        control.Changed -= OnChanged;");
            lines.Add("        control.Changed += OnChanged;");
        }
        else if (flaw == DemoSubFlaw.Bare)
        {
            lines.Add("        Callbacks[control] = callback;");
            lines.Add("        control.Changed += OnChanged;");
        }
        else
        {
            // 订阅已经挪进 Update（每次 Patch 都走）了，这里只换回调。
            lines.Add("        Callbacks[control] = callback;");
        }

        lines.Add("    }");
        lines.Add("");
        lines.Add("    private static void OnChanged(object sender, DemoArgs args)");
        lines.Add("    {");
        lines.Add("    }");
        lines.Add("}");

        return lines;
    }

    /// <summary>
    /// 钩子形状的合成源码：一个 <c>UseEffect</c> 的委托里先写局部函数、再订阅，
    /// 退订写在同一个方法返回的 cleanup 里。
    /// </summary>
    /// <param name="subscribeInsideLocalFunction">
    /// true 把订阅挪进那个局部函数的块里——那时同法里的退订<b>不算</b>配对，
    /// 口径是"罩住它的那一块"，不是"同一个方法"。
    /// </param>
    private static List<string> DemoHookSubscription(bool subscribeInsideLocalFunction)
    {
        var lines = new List<string>
        {
            "internal sealed class DemoHookContext",
            "{",
            "    private MotionState UseMotionState()",
            "    {",
            "        var (state, _) = UseState(new MotionState());",
            "        UseEffect(() =>",
            "        {",
            "            void OnChanged(object sender, object args)",
            "            {",
        };

        lines.Add(subscribeInsideLocalFunction
            ? "                settings.Changed += OnChanged;"
            : "                state.Flag = true;");

        lines.Add("            }");

        if (!subscribeInsideLocalFunction)
        {
            lines.Add("            settings.Changed += OnChanged;");
        }

        lines.Add("            return () => settings.Changed -= OnChanged;");
        lines.Add("        });");
        lines.Add("        return state;");
        lines.Add("    }");
        lines.Add("}");

        return lines;
    }

    private enum DemoSubFlaw
    {
        None,
        Paired,
        Bare,
        /// <summary>`+=` 在每次 Patch 都走的 Update 里，`-=` 只在 Unmount（不算配对）。</summary>
        UnsubscribedElsewhere,
    }

    // ── 第十三道：三件套的「相对次序」 ────────────────────────────────

    /// <summary>
    /// 第十三道契约：受控写入三件套必须按「<b>登记 → 下发 → 撤销</b>」排。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>前十二道漏掉的是什么。</b>第一道只问「<c>Expect</c> 之后有没有
    /// <c>CancelIfUnconsumed</c>」，第四道只问「三件套齐不齐」，
    /// 两道都<b>不看它排在下发之前还是之后</b>。而次序错了就是同一个 bug 的两副面孔：
    /// <list type="bullet">
    ///   <item><b>撤销排在下发之前</b>——那一发回声此刻还没到，撤销看见的是「没人领」，
    ///         于是把刚登记的期望<b>立刻抹掉</b>；等控件同步抛事件时表里已经没东西了
    ///         → <c>NotExpected</c> → 框架自己的写入被当成用户输入回调出去。</item>
    ///   <item><b>登记排在下发之后</b>——写入那一刻表里没有期望，同样
    ///         <c>NotExpected</c>，结局一模一样。</item>
    /// </list>
    /// 两副面孔的终点都是「state 被自己写的值顶一次」，表现就是抖动 / 覆盖输入框里
    /// 刚敲进去的字。而第一道在这两种源码下<b>照样全绿</b>——
    /// <c>LineIsAnswered</c> 只做「窗口里有没有这个串」的判断，位置一概不问。
    /// </para>
    /// <para>
    /// <b>判据</b>：对每个登记点，取它之后第一条同一个 guard 的撤销，
    /// 要求两者之间<b>存在一条以同一控件为接收者的下发</b>（<c>control.Prop = …</c>）。
    /// 没有撤销的不算次序违约——那是第一道的职责，两条分工，
    /// 免得同一处漏子被两个扫描器各数一遍、把变异计数搅浑。
    /// </para>
    /// <para>
    /// <b>认不出的边界（不假装能拦）</b>：这条契约认的是<b>相对位置</b>，
    /// 认不出「区间里那条下发到底是不是受控下发」。那一层由第四道
    /// （三件套齐全）与第五道（受控属性必须在 <c>EchoProne</c> 名单里）兜着。
    /// </para>
    /// </remarks>
    private static void EchoTripleIsOrdered()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            Program.Check("定位到框架源码（第十三道）", false, "找不到 Reactor.uwp");
            return;
        }

        var parsed = files
            .Select(p => (Path: p, Lines: StripComments(File.ReadAllLines(p)).ToArray()))
            .ToList();

        var sites = parsed.Sum(f => f.Lines.Count(l => ExpectSite.IsMatch(l)));

        var violations = new List<string>();

        foreach (var f in parsed)
        {
            foreach (var v in OrderingViolations(f.Lines))
            {
                violations.Add($"{Relative(f.Path)}:{v}");
            }
        }

        Program.Check(
            $"定位到受控登记点（扫描 {files.Count} 个文件，命中 {sites} 处）",
            sites >= 12,
            "命中数骤降 = 改了正则或换了写法，这条契约正在悄悄失聪");

        Program.Check(
            $"三件套的次序都是「登记 → 下发 → 撤销」（实测 {violations.Count} 处越位）",
            violations.Count == 0,
            violations.Count == 0
                ? null
                : "次序错了就是等不到回声 —— 框架自己的写入会被当成用户输入回调出去："
                  + Environment.NewLine + string.Join(Environment.NewLine, violations));

        Program.Check(
            "合成样本：登记 → 下发 → 撤销 → 不报警",
            OrderingViolations(DemoOrder(DemoOrderFlaw.None)).Count == 0,
            "正确次序被判违约 → 真源码里 12 处会被误报");

        Program.Check(
            "合成样本：撤销排在下发之前 → 必须报警",
            OrderingViolations(DemoOrder(DemoOrderFlaw.CancelBeforeWrite)).Count == 1,
            "撤销挪到下发之前却照样绿 —— 这条契约是摆设（第一道对此恰恰是瞎的）");

        Program.Check(
            "合成样本：登记排在下发之后 → 必须报警",
            OrderingViolations(DemoOrder(DemoOrderFlaw.ExpectAfterWrite)).Count == 1,
            "登记挪到下发之后却照样绿 —— 这条契约是摆设");

        Program.Check(
            "合成样本：区间里的下发不是同一个控件 → 必须报警",
            OrderingViolations(DemoOrder(DemoOrderFlaw.ForeignReceiver)).Count == 1,
            "不看接收者的话，写给别的控件的赋值会让越位蒙混过关");

        MutationsOfRealOrdering();
    }

    /// <summary>一段源码里次序越位的受控登记点。</summary>
    private static List<string> OrderingViolations(IReadOnlyList<string> lines)
    {
        var result = new List<string>();

        for (var i = 0; i < lines.Count; i++)
        {
            var site = ExpectSite.Match(lines[i]);

            if (!site.Success)
            {
                continue;
            }

            var guard = site.Groups[1].Value;
            var receiver = site.Groups[2].Value;
            var cancel = CancelLine(lines, i, guard);

            // 没有撤销 → 第一道契约的职责（它报得比这里清楚），这里只管次序。
            if (cancel < 0)
            {
                continue;
            }

            if (!WriteBetween(lines, i, cancel, receiver))
            {
                result.Add(
                    $"第 {i + 1} 行 {guard}.Expect 与第 {cancel + 1} 行的撤销之间没有 {receiver} 的下发");
            }
        }

        return result;
    }

    /// <summary>第 <paramref name="index"/> 行那条登记，它的撤销在第几行（-1 = 没有）。</summary>
    private static int CancelLine(IReadOnlyList<string> lines, int index, string guard)
    {
        for (var j = index + 1; j < Math.Min(lines.Count, index + 1 + Window); j++)
        {
            if (lines[j].Contains($"{guard}.CancelIfUnconsumed("))
            {
                return j;
            }
        }

        return -1;
    }

    /// <summary>
    /// <c>(from, to)</c> 之间有没有一条<b>以 <paramref name="receiver"/> 为接收者</b>的下发。
    /// </summary>
    /// <remarks>
    /// 接收者必须比对：区间里一条写给<b>别的</b>控件的赋值（<c>other.Value = …</c>）
    /// 同样长得像下发，不比对就会把「受控下发其实在撤销之后」放过去。
    /// </remarks>
    private static bool WriteBetween(IReadOnlyList<string> lines, int from, int to, string receiver)
    {
        for (var j = from + 1; j < to; j++)
        {
            var write = WriteProp.Match(lines[j]);

            if (write.Success && write.Groups[1].Value == receiver)
            {
                return true;
            }
        }

        return false;
    }

    private static int OrderViolationCount(IReadOnlyList<string> files) =>
        files.Sum(p => OrderingViolations(StripComments(File.ReadAllLines(p)).ToArray()).Count);

    /// <summary>第一道的违约数（登记了没人领）。第十三道拿它做反向对照。</summary>
    private static int RegistrationViolationCount(IReadOnlyList<string> files)
    {
        var count = 0;

        foreach (var path in files)
        {
            var lines = File.ReadAllLines(path);

            for (var i = 0; i < lines.Length; i++)
            {
                if (!Expect.IsMatch(lines[i]) || LineIsAnswered(lines, i))
                {
                    continue;
                }

                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// 承重自查：<b>把真源码里的「登记 / 撤销」与「下发」对调，次序违约数必须增加</b>。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 变异手法是<b>对调两行</b>而不是删行：删行会让第一道（登记有没有人领）
    /// 一起红，就分不清「这条变异有没有牙」和「第十三道是不是重复防线」了。
    /// 对调之后三件套<b>一件不少</b>，只是位置变了——正是这条契约唯一盯的形状。
    /// </para>
    /// <para>
    /// 所以这里同时做<b>反向对照</b>：同一批变异，第一道必须<b>一条都看不见</b>。
    /// 它要是也报了，说明第十三道是重复的，不该单列。
    /// </para>
    /// </remarks>
    private static void MutationsOfRealOrdering()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            return;
        }

        var jobs = new List<(string Path, int Line, int Write, string Label)>();

        foreach (var path in files)
        {
            var lines = StripComments(File.ReadAllLines(path)).ToArray();
            var rel = Relative(path);

            for (var i = 0; i < lines.Length; i++)
            {
                var site = ExpectSite.Match(lines[i]);

                if (!site.Success)
                {
                    continue;
                }

                var guard = site.Groups[1].Value;
                var receiver = site.Groups[2].Value;
                var cancel = CancelLine(lines, i, guard);

                if (cancel < 0)
                {
                    continue;
                }

                var write = -1;

                for (var j = i + 1; j < cancel; j++)
                {
                    var w = WriteProp.Match(lines[j]);

                    if (w.Success && w.Groups[1].Value == receiver)
                    {
                        write = j;
                        break;
                    }
                }

                if (write < 0)
                {
                    continue;
                }

                jobs.Add((path, i, write, $"{rel}:{i + 1} 登记↔下发"));
                jobs.Add((path, cancel, write, $"{rel}:{cancel + 1} 撤销↔下发"));
            }
        }

        var before = OrderViolationCount(files);
        var missed = new List<string>();
        var alsoSeenByFirst = new List<string>();

        foreach (var job in jobs)
        {
            var after = MutateSwap(
                job.Path,
                job.Line,
                job.Write,
                () => OrderViolationCount(FrameworkFiles()),
                () => RegistrationViolationCount(SourceFiles()));

            if (after[0] <= before)
            {
                missed.Add($"{job.Label}：对调后次序违约数 {before} → {after[0]}");
            }

            if (after[1] != 0)
            {
                alsoSeenByFirst.Add($"{job.Label}：第一道也报了 {after[1]} 处");
            }
        }

        Program.Check(
            $"变异：把真源码里的登记 / 撤销与下发对调（{jobs.Count} 处）都必须多报次序违约",
            jobs.Count >= 20 && missed.Count == 0,
            missed.Count == 0 ? null : string.Join(Environment.NewLine, missed));

        Program.Check(
            "反向对照：同一批变异，第一道（登记有没有人领）必须一条都看不见",
            jobs.Count > 0 && alsoSeenByFirst.Count == 0,
            alsoSeenByFirst.Count == 0
                ? null
                : "第一道也能抓到 → 第十三道是重复防线，不该单列："
                  + Environment.NewLine + string.Join(Environment.NewLine, alsoSeenByFirst));
    }

    /// <summary>
    /// 对调第 <paramref name="a"/>、<paramref name="b"/> 两行，跑一遍所有计数器，然后还原。
    /// </summary>
    private static int[] MutateSwap(string path, int a, int b, params Func<int>[] counters)
    {
        // 还原必须逐字节：见 Mutate 那段注释（混合换行仓库，WriteAllLines 会改坏整个文件）。
        var original = File.ReadAllBytes(path);
        var eol = original.AsSpan().IndexOf((byte)'\r') >= 0 ? "\r\n" : "\n";
        var lines = File.ReadAllLines(path);

        try
        {
            var mutated = new List<string>(lines);
            (mutated[a], mutated[b]) = (mutated[b], mutated[a]);
            File.WriteAllText(path, string.Join(eol, mutated));

            return counters.Select(c => c()).ToArray();
        }
        finally
        {
            File.WriteAllBytes(path, original);
        }
    }

    /// <summary>合成样本：一个 handler 的三件套，按 <paramref name="flaw"/> 排错一处。</summary>
    private static List<string> DemoOrder(DemoOrderFlaw flaw)
    {
        var lines = new List<string>
        {
            "internal sealed class DemoOrderHandler : ElementHandler<DemoOrderElement, DemoOrder>",
            "{",
            "    private static readonly EchoGuard DemoEcho = new();",
            "",
            "    protected override void Update(Reconciler r, DemoOrderElement o, DemoOrderElement n, DemoOrder control)",
            "    {",
        };

        switch (flaw)
        {
            case DemoOrderFlaw.None:
                lines.Add("        DemoEcho.Expect(control, n.Value);");
                lines.Add("        control.Value = n.Value;");
                lines.Add("        DemoEcho.CancelIfUnconsumed(control);");
                break;

            case DemoOrderFlaw.CancelBeforeWrite:
                lines.Add("        DemoEcho.Expect(control, n.Value);");
                lines.Add("        DemoEcho.CancelIfUnconsumed(control);");
                lines.Add("        control.Value = n.Value;");
                break;

            case DemoOrderFlaw.ExpectAfterWrite:
                lines.Add("        control.Value = n.Value;");
                lines.Add("        DemoEcho.Expect(control, n.Value);");
                lines.Add("        DemoEcho.CancelIfUnconsumed(control);");
                break;

            default:
                lines.Add("        DemoEcho.Expect(control, n.Value);");
                lines.Add("        other.Value = n.Value;");
                lines.Add("        DemoEcho.CancelIfUnconsumed(control);");
                break;
        }

        lines.Add("    }");
        lines.Add("");
        lines.Add("    protected override void Unmount(Reconciler r, DemoOrder control)");
        lines.Add("    {");
        lines.Add("        DemoEcho.Forget(control);");
        lines.Add("    }");
        lines.Add("}");

        return lines;
    }

    private enum DemoOrderFlaw
    {
        None,

        /// <summary>撤销排在下发之前：撤销那一刻回声还没到，等于把登记立刻抹掉。</summary>
        CancelBeforeWrite,

        /// <summary>登记排在下发之后：写入那一刻表里没有期望。</summary>
        ExpectAfterWrite,

        /// <summary>区间里的那条下发不是同一个控件。</summary>
        ForeignReceiver,
    }

    // ── 第十四道：读侧（回声判据的结果必须真的用于拦截） ──────────────

    /// <summary>第十四道用：整条 <c>X.Consume(…)</c> 调用，变异时要整段搬走。</summary>
    private static readonly Regex ConsumeCall =
        new(@"\w+\.Consume\([^)]*\)", RegexOptions.Compiled);

    /// <summary>
    /// 第十四道用：一个标识符被赋值（<c>verdict = Echo</c> 这类改判），带捕获组。
    /// </summary>
    private static readonly Regex Assignment = new(@"^\s*(\w+)\s*=(?!=)", RegexOptions.Compiled);

    /// <summary>
    /// 第十四道契约：回声判据的<b>结果</b>必须真的用于拦截——
    /// 既不能当独立语句丢掉，也不能判成回声之后照样往下走。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>第十三道管写侧，这一道管读侧。</b>三件套的「登记 → 下发 → 撤销」排对了，
    /// 事件回来那一侧照样可以全废：<c>Consume</c> 返回 <c>true</c> 表示
    /// 「这是我们自己写的回声，别回调用户」，而这个返回值
    /// <b>没有任何类型或编译器机制强迫你用它</b>。两种写法让它形同虚设：
    /// <list type="bullet">
    ///   <item><b>当独立语句调用</b>——<c>Echo.Consume(control, value);</c>
    ///         返回值直接扔掉，等于没判；</item>
    ///   <item><b>在 <c>if</c> 里判了却不拦</b>——<c>if (Echo.Consume(…)) { Log(); }</c>
    ///         然后照样 <c>callback(value);</c>。</item>
    /// </list>
    /// 两者的结果一模一样：<b>框架自己的写入每次都被当成用户输入回调出去</b>
    /// → <c>setState</c> → 重渲染 → 抖动 / 覆盖。
    /// </para>
    /// <para>
    /// <b>为什么第四道看不见。</b>第四道问的是「三件套齐不齐」，而这两种写法里
    /// <c>Consume</c> <b>就写在源码里</b>——字符串还在，第四道照样判绿。
    /// 它盯的是<b>存在性</b>，这一道盯的是<b>用法</b>。变异里做了两条反向对照把它钉死。
    /// </para>
    /// <para>
    /// <b>判据</b>：① 调用必须出现在 <c>if (</c> 的条件里；
    /// ② 那个 <c>if</c> 的体内必须有<b>停下来</b>的动作——<c>return</c>，
    /// 或改写判据（<c>verdict = SelectionVerdict.Echo</c> 那 4 处）。
    /// </para>
    /// </remarks>
    private static void EchoVerdictIsLoadBearing()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            Program.Check("定位到框架源码（第十四道）", false, "找不到 Reactor.uwp");
            return;
        }

        var parsed = files
            .Select(p => (Path: p, Lines: StripComments(File.ReadAllLines(p)).ToArray()))
            .ToList();

        var sites = parsed.Sum(f => f.Lines.Count(l => Consume.IsMatch(l)));

        var violations = new List<string>();

        foreach (var f in parsed)
        {
            foreach (var v in ConsumeViolations(f.Lines))
            {
                violations.Add($"{Relative(f.Path)}:{v}");
            }
        }

        Program.Check(
            $"定位到回声判据点（扫描 {files.Count} 个文件，命中 {sites} 处）",
            sites >= 12,
            "命中数骤降 = 改了正则或换了写法，这条契约正在悄悄失聪");

        Program.Check(
            $"每一处回声判据都真的用于拦截（实测 {violations.Count} 处形同虚设）",
            violations.Count == 0,
            violations.Count == 0
                ? null
                : "判了却不拦 = 框架自己的写入被当成用户输入回调出去："
                  + Environment.NewLine + string.Join(Environment.NewLine, violations));

        Program.Check(
            "合成样本：判成回声就 return → 不报警",
            ConsumeViolations(DemoConsume(DemoConsumeFlaw.None)).Count == 0,
            "最常见的写法被判违约 → 真源码里 8 处会被误报");

        Program.Check(
            "合成样本：判成回声后改判 verdict → 不报警",
            ConsumeViolations(DemoConsume(DemoConsumeFlaw.VerdictForm)).Count == 0,
            "改判那 4 处（ComboBox / ListView / RadioButtons 等）会被误报");

        Program.Check(
            "合成样本：当独立语句调用（返回值被丢弃）→ 必须报警",
            ConsumeViolations(DemoConsume(DemoConsumeFlaw.Discarded)).Count == 1,
            "返回值扔掉却照样绿 —— 这条契约是摆设");

        Program.Check(
            "合成样本：判了却不拦（体内只记日志）→ 必须报警",
            ConsumeViolations(DemoConsume(DemoConsumeFlaw.NoEarlyExit)).Count == 1,
            "if 里判了却照样往下走会漏过去 —— 返回值形式上有用、实际上没用");

        MutationsOfRealConsume();
    }

    /// <summary>一段源码里<b>没有真的用于拦截</b>的回声判据。</summary>
    private static List<string> ConsumeViolations(IReadOnlyList<string> lines)
    {
        var result = new List<string>();

        for (var i = 0; i < lines.Count; i++)
        {
            if (!Consume.IsMatch(lines[i]))
            {
                continue;
            }

            // 判据一：结果必须参与控制流，不能当独立语句丢掉。
            if (!lines[i].TrimStart().StartsWith("if (", StringComparison.Ordinal))
            {
                result.Add($"第 {i + 1} 行  {lines[i].Trim()} —— 回声判据的结果被丢弃");
                continue;
            }

            var (start, end) = IfBlock(lines, i);

            if (start < 0)
            {
                continue;
            }

            if (!StopsAfterEcho(lines, i, start, end))
            {
                result.Add($"第 {i + 1} 行  判成回声后没有停下来 —— {lines[i].Trim()}");
            }
        }

        return result;
    }

    /// <summary>
    /// 那个 <c>if</c> 的块体里有没有<b>真的停下来</b>：<c>return</c>，
    /// 或把<b>条件里出现过</b>的标识符改判掉（<c>verdict = Echo</c>）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>只看"体内第一行"会假红。</b><c>ToggleSwitchHandler.Guard</c> 的写法是
    /// 先记一行 <c>ReactorLog.Gate(...)</c> 再 <c>return</c>——第一行不是
    /// <c>return</c>，判"没停下来"就误报了。所以要看<b>整个块体</b>。
    /// </para>
    /// <para>
    /// <b>只认"块内有赋值"又会假绿。</b>块里随便一句 <c>var tag = …</c>
    /// 也是赋值，把它算成"停下来"等于没查。所以改判必须改的是
    /// <b>条件表达式里出现过的那个标识符</b>——<c>verdict</c> 正是这种。
    /// </para>
    /// </remarks>
    private static bool StopsAfterEcho(IReadOnlyList<string> lines, int index, int start, int end)
    {
        var condition = lines[index];

        for (var j = start + 1; j < end; j++)
        {
            if (lines[j].Contains("return"))
            {
                return true;
            }

            var assigned = Assignment.Match(lines[j]);

            if (assigned.Success && condition.Contains(assigned.Groups[1].Value))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>第 <paramref name="index"/> 行那个 <c>if</c> 的块体范围（<c>{</c> 到配对的 <c>}</c>）。</summary>
    private static (int Start, int End) IfBlock(IReadOnlyList<string> lines, int index)
    {
        var brace = -1;

        for (var j = index; j < Math.Min(lines.Count, index + 4); j++)
        {
            if (lines[j].TrimEnd().EndsWith("{"))
            {
                brace = j;
                break;
            }
        }

        if (brace < 0)
        {
            return (-1, -1);
        }

        var depth = 0;

        for (var j = brace; j < lines.Count; j++)
        {
            depth += Balance(lines[j]);

            if (depth <= 0 && j > brace)
            {
                return (brace, j);
            }
        }

        return (brace, lines.Count - 1);
    }

    private static int ConsumeViolationCount(IReadOnlyList<string> files) =>
        files.Sum(p => ConsumeViolations(StripComments(File.ReadAllLines(p)).ToArray()).Count);

    /// <summary>第四道的违约数（三件套齐不齐）。第十四道拿它做反向对照。</summary>
    private static int FourthViolationCount(IReadOnlyList<string> files) =>
        files.Sum(p => ControlledWriteViolations(File.ReadAllLines(p)).Count);

    /// <summary>
    /// 承重自查：<b>把真源码里的回声判据弄成"判了不算数"，违约数必须增加</b>。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 两个方向各 12 处：① 整段搬进 <c>if</c> 体内当独立语句（返回值丢弃）；
    /// ② 把体内的 <c>return</c> / 改判换成一句日志（判了却不拦）。
    /// 两个方向都<b>不删 <c>Consume</c> 这个串</b>——它还在源码里。
    /// </para>
    /// <para>
    /// 于是可以同时做两条反向对照：
    /// <b>(a)</b> 同一批变异，第四道（三件套齐不齐）必须<b>一条都看不见</b>；
    /// <b>(b)</b> 反过来把 <c>Consume</c> <b>换名</b>（站点消失），第四道必须<b>立刻红</b>。
    /// 两条合起来说明：第四道盯存在性、这一道盯用法，互补而不重复。
    /// </para>
    /// </remarks>
    private static void MutationsOfRealConsume()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            return;
        }

        var jobs = new List<(string Path, int Line, int Brace, int End, string Call, string Label)>();

        foreach (var path in files)
        {
            var lines = StripComments(File.ReadAllLines(path)).ToArray();
            var rel = Relative(path);

            for (var i = 0; i < lines.Length; i++)
            {
                // 只挑当前合规的站点：已经在报警的不需要再变异。
                if (!Consume.IsMatch(lines[i]) ||
                    !lines[i].TrimStart().StartsWith("if (", StringComparison.Ordinal))
                {
                    continue;
                }

                var call = ConsumeCall.Match(lines[i]).Value;
                var (brace, end) = IfBlock(lines, i);

                if (call.Length == 0 || brace < 0)
                {
                    continue;
                }

                jobs.Add((path, i, brace, end, call, $"{rel}:{i + 1}"));
            }
        }

        var before = ConsumeViolationCount(files);
        var missed = new List<string>();
        var seenByFourth = new List<string>();

        foreach (var job in jobs)
        {
            // 方向一：整段搬进 if 体内当独立语句（if 的条件换成 true）。
            var a = MutateCounted(
                job.Path,
                (i, l) => i == job.Line
                    ? Indent(l) + "if (true)"
                    : i == job.Brace
                        ? l + " " + job.Call + ";"
                        : null,
                () => ConsumeViolationCount(FrameworkFiles()),
                () => FourthViolationCount(SourceFiles()));

            if (a[0] <= before)
            {
                missed.Add($"{job.Label}：返回值被丢弃后违约数 {before} → {a[0]}");
            }

            if (a[1] != 0)
            {
                seenByFourth.Add($"{job.Label}：第四道也报了 {a[1]} 处");
            }

            // 方向二：把块体**整段**换成一句日志 —— 判了却不拦。
            // 只改第一行没用：ToggleSwitch 那处是「先记日志再 return」，
            // 改掉第一行后面的 return 还在，照样判合规。
            var b = MutateCounted(
                job.Path,
                (i, l) => i > job.Brace && i < job.End && l.Trim().Length > 0
                    ? Indent(l) + "ReactorLog.Gate(\"mutated\");"
                    : null,
                () => ConsumeViolationCount(FrameworkFiles()),
                () => FourthViolationCount(SourceFiles()));

            if (b[0] <= before)
            {
                missed.Add($"{job.Label}：判了却不拦，违约数 {before} → {b[0]}");
            }

            if (b[1] != 0)
            {
                seenByFourth.Add($"{job.Label}：第四道也报了 {b[1]} 处");
            }
        }

        Program.Check(
            $"变异：把真源码里的回声判据弄成「判了不算数」（{jobs.Count * 2} 处）都必须多报违约",
            jobs.Count >= 12 && missed.Count == 0,
            missed.Count == 0 ? null : string.Join(Environment.NewLine, missed));

        Program.Check(
            "反向对照：同一批变异，第四道（三件套齐不齐）必须一条都看不见",
            jobs.Count > 0 && seenByFourth.Count == 0,
            seenByFourth.Count == 0
                ? null
                : "第四道也能抓到 → 第十四道是重复防线，不该单列："
                  + Environment.NewLine + string.Join(Environment.NewLine, seenByFourth));

        // 对照 (b)：把 Consume 换名（站点消失），第四道必须立刻红 ——
        // 证明第四道盯的是"在不在"，不是"有没有被用"。
        var fourthBlind = new List<string>();

        foreach (var job in jobs)
        {
            var c = MutateCounted(
                job.Path,
                (i, l) => i == job.Line ? l.Replace(".Consume(", ".Peek(") : null,
                () => FourthViolationCount(SourceFiles()));

            if (c[0] == 0)
            {
                fourthBlind.Add($"{job.Label}：换名后第四道仍然 0 报警");
            }
        }

        Program.Check(
            $"反向对照：把 Consume 换名（{jobs.Count} 处），第四道必须逐一报警（它盯的是存在性）",
            fourthBlind.Count == 0,
            fourthBlind.Count == 0
                ? null
                : "第四道连「站点没了」都看不见 —— 那它根本没在管三件套："
                  + Environment.NewLine + string.Join(Environment.NewLine, fourthBlind));
    }

    /// <summary>合成样本：一个事件回调，按 <paramref name="flaw"/> 把回声判据写废。</summary>
    private static List<string> DemoConsume(DemoConsumeFlaw flaw)
    {
        var lines = new List<string>
        {
            "internal sealed class DemoConsumeHandler : ElementHandler<DemoConsumeElement, DemoConsume>",
            "{",
            "    private static readonly EchoGuard DemoEcho = new();",
            "",
            "    private static void Rebind(DemoConsume control, Action<double>? callback)",
            "    {",
            "        control.Changed += (s, e) =>",
            "        {",
        };

        switch (flaw)
        {
            case DemoConsumeFlaw.None:
                lines.Add("            if (DemoEcho.Consume(control, e.Value))");
                lines.Add("            {");
                lines.Add("                return;");
                lines.Add("            }");
                break;

            case DemoConsumeFlaw.VerdictForm:
                lines.Add("            var verdict = SelectionVerdict.Pass;");
                lines.Add("            if (verdict == SelectionVerdict.Pass && DemoEcho.Consume(control, e.Value))");
                lines.Add("            {");
                lines.Add("                verdict = SelectionVerdict.Echo;");
                lines.Add("            }");
                break;

            case DemoConsumeFlaw.Discarded:
                lines.Add("            DemoEcho.Consume(control, e.Value);");
                break;

            default:
                lines.Add("            if (DemoEcho.Consume(control, e.Value))");
                lines.Add("            {");
                lines.Add("                ReactorLog.Gate(\"echo\");");
                lines.Add("            }");
                break;
        }

        lines.Add("");
        lines.Add("            callback?.Invoke(e.Value);");
        lines.Add("        };");
        lines.Add("    }");
        lines.Add("}");

        return lines;
    }

    private enum DemoConsumeFlaw
    {
        None,

        /// <summary>判成回声后改判 <c>verdict</c>（ComboBox / ListView 那 4 处的写法）。</summary>
        VerdictForm,

        /// <summary>当独立语句调用：返回值直接扔掉。</summary>
        Discarded,

        /// <summary>在 <c>if</c> 里判了，体内却只记一行日志，照样往下走。</summary>
        NoEarlyExit,
    }

    // ── 第十五道：开了的窗必须关，且关闭路径要扛异常 ──────────────────

    /// <summary>第十五道用：一个 bool 持续标记被<b>打开</b>（<c>X.Set(ctl, true)</c>）。</summary>
    private static readonly Regex FlagOpen =
        new(@"(\w+)\.Set\(\s*[A-Za-z_]\w*\s*,\s*true\s*\)", RegexOptions.Compiled);

    /// <summary>
    /// 第十五道用：<b>窗式</b>标记——开了必须关在 <c>finally</c> 上。
    /// </summary>
    /// <remarks>
    /// <b>2026-10：这里原本只写着 <c>Rebuilding</c> 一个名字。</b>
    /// 加了 <c>Applying</c>（"我们自己在写 SelectedIndex"）之后，契约把它当成
    /// "开了不关的单向标记"报了出来 —— 可它<b>是窗不是单向位</b>，
    /// 按单向登记等于撒谎，按它本来的性质就得受"必须关在 finally"这条管。
    /// <para>
    /// 也就是说，这次不是源码错了，是<b>契约失聪了</b>：它把"窗"这个概念
    /// 钉在了某一个变量名上。这正是这条契约自己写的那句
    /// 「命中数骤降 = 这条契约正在悄悄失聪」的另一面——
    /// <b>新窗以新名字出现时，它同样听不见。</b>
    /// </para>
    /// </remarks>
    private static readonly HashSet<string> WindowFlags = new(StringComparer.Ordinal)
    {
        "Rebuilding",   // items 整批替换：期间的事件是 UpdateItemsSource 的副作用
        "Applying",     // 我们自己在写 SelectedIndex：期间的事件是回声，不是用户拨的
    };

    /// <summary>第十五道用：同一个标记被<b>关掉</b>（<c>X.Set(ctl, false)</c>）。</summary>
    private static readonly Regex FlagClose =
        new(@"(\w+)\.Set\(\s*[A-Za-z_]\w*\s*,\s*false\s*\)", RegexOptions.Compiled);

    /// <summary>第十五道用：<c>using (X.Silence(ctl))</c> 整行，变异时要拆掉 <c>using</c>。</summary>
    private static readonly Regex UsingWindow = new(@"^(\s*)using \((.+)\)\s*$", RegexOptions.Compiled);

    /// <summary>第十五道用：Dispose 里那一句真正的关窗（<c>window.Dispose();</c>）。</summary>
    private static readonly Regex DisposeCall =
        new(@"^\s*[A-Za-z_]\w*\.Dispose\(\);\s*$", RegexOptions.Compiled);

    /// <summary>第十五 / 十八道用：<c>Dispose()</c> 的方法头。</summary>
    private static readonly Regex DisposeHead = new(
        @"^\s*(?:public|internal|private|protected)?\s*(?:static\s+)?void\s+Dispose\s*\(",
        RegexOptions.Compiled);

    /// <summary>
    /// 第十五 / 十八道共用：<b>存起来的窗</b>——<c>windows[i] = g.Silence(ctl);</c>。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>为什么要认这一种形状。</b>有一种窗 <c>using</c> 罩不住：
    /// <c>EchoGuard.SilenceAll(control)</c> 要一次开 N 只窗（一条受控属性一张闸门表，
    /// 全仓 29 张），而且必须<b>跨过方法返回</b>继续开着，只能"存进数组 →
    /// 交给一个 <c>IDisposable</c> 把手统一关"。这两道原先只认
    /// <c>using (X.Silence(ctl))</c>，于是把这个合法形状一头判成"开了不关"、
    /// 一头判成"罩错了人"。
    /// </para>
    /// <para>
    /// <b>例外不是免检，是换一组判据</b>：① 同一个类里必须有一个 <c>Dispose()</c>
    /// 把这批窗逐个关掉（<see cref="StoredWindowsDisposedInClass"/>）；
    /// ② 窗的控件参数必须是<b>本方法的形参</b>
    /// （<see cref="StoredWindowSilencesMethodParameter"/>）。它下面那几行不是它的块
    /// ——真正的写入在调用方的 <c>using (EchoGuard.SilenceAll(ctl))</c> 里，
    /// 那半边由 <see cref="BroadcastOpen"/> 接住。
    /// </para>
    /// </remarks>
    private static readonly Regex StoredWindow = new(
        @"^\s*(?<target>\w+)\[[^\]]*\]\s*=[^=]*\.Silence\(\s*(?<ctl>[A-Za-z_]\w*)\s*\)\s*;",
        RegexOptions.Compiled);

    /// <summary>第十五 / 十八道共用：<b>广播窗</b>的调用点（<c>using (EchoGuard.SilenceAll(ctl))</c>）。</summary>
    private static readonly Regex BroadcastOpen =
        new(@"\.SilenceAll\(\s*([A-Za-z_]\w*)\s*\)", RegexOptions.Compiled);

    /// <summary>这一行是不是"存起来的窗"；是则给出目标变量名与控件参数名。</summary>
    private static bool IsStoredWindow(string line, out string target, out string ctl)
    {
        var m = StoredWindow.Match(line);

        target = m.Groups["target"].Value;
        ctl = m.Groups["ctl"].Value;

        return m.Success;
    }

    /// <summary>
    /// 第十五道用：存进 <c>target[i]</c> 的那批窗，同一个类里有没有 <c>Dispose()</c> 收尾。
    /// </summary>
    /// <remarks>
    /// 查的是"这个类里有一个 <c>Dispose()</c>，它的方法体里<b>既点到这批窗、又有真正的
    /// <c>.Dispose()</c> 调用</b>"。两个条件缺一个都不算：只提窗名不关是摆设，
    /// 只有关窗调用却关的是别的东西，这批窗照样永久开着。
    /// </remarks>
    private static bool StoredWindowsDisposedInClass(
        IReadOnlyList<string> lines, int storedLine, string target)
    {
        foreach (var span in ClassBlocks(lines))
        {
            if (storedLine < span.Start || storedLine > span.End)
            {
                continue;
            }

            for (var i = span.Start; i <= span.End && i < lines.Count; i++)
            {
                if (!DisposeHead.IsMatch(lines[i]))
                {
                    continue;
                }

                var body = MethodBodyFrom(lines, i, span.End);

                // 标识符比对容忍 C# 的 `_字段` / `x = _x` 备份写法（真源码正是这一种）。
                // 但**只容忍下划线前缀**：关错对象（`foreach (var h in _others) h.Dispose();`）
                // 照样判违约——合成样本 DisposesSomethingElse 实测。
                if (body.Length > 0 &&
                    Regex.IsMatch(body, @"(?<!\w)_?" + Regex.Escape(target) + @"(?!\w)") &&
                    body.Contains(".Dispose()", StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>从签名行 <paramref name="start"/> 到它的闭括号（含）；配不上花括号则返回空。</summary>
    private static string MethodBodyFrom(IReadOnlyList<string> lines, int start, int limit)
    {
        var depth = 0;
        var opened = false;

        for (var i = start; i <= Math.Min(limit, lines.Count - 1); i++)
        {
            depth += Balance(lines[i]);

            if (depth > 0)
            {
                opened = true;
            }

            if (opened && depth == 0)
            {
                return string.Join(Environment.NewLine, Block(lines, start, i));
            }
        }

        return string.Empty;
    }

    /// <summary>
    /// 第十八道用：存起来的窗，其控件参数必须是<b>本方法的形参</b>——
    /// 否则"把所有闸门一起罩上"罩的是别的控件，与罩错人是一回事。
    /// </summary>
    /// <remarks>
    /// 只认<b>单行签名</b>（<c>SilenceAll(object control)</c> 这种）。签名换行时这条会
    /// 判不过——判不过是红，不是静默放过。
    /// </remarks>
    private static bool StoredWindowSilencesMethodParameter(
        IReadOnlyList<string> lines, int storedLine, string ctl)
    {
        var (start, _, _) = EnclosingMethod(lines, Depths(lines), storedLine);

        var signature = lines[start];
        var paren = signature.IndexOf('(', StringComparison.Ordinal);

        return paren >= 0 &&
            Regex.IsMatch(signature.Substring(paren), @"\b" + Regex.Escape(ctl) + @"\b");
    }

    /// <summary>
    /// 第十五道用：<b>语义上单向</b>的标记——开了本来就不该关，不归这条契约管。
    /// </summary>
    /// <remarks>
    /// 与第十道的惰性登记同构：<b>默认全管，例外要登记并写明理由</b>，
    /// 且实测集合必须<b>恰好等于</b>这张表（同时挡"漏登记"和"塞失效条目"）。
    /// </remarks>
    private static readonly (string File, string Flag, string Reason)[] OneWayFlags =
    {
        ("Internal/InputApplier.cs", "FocusRequested",
            "一次性幂等标记：请求过焦点就永远为真，关掉反而会在下次挂载时重复请求"),
        ("Internal/ReadyGate.cs", "Ready",
            "就绪位：Arm 之后单向置真，取消走的是 Disarm 整条摘除，不是置回 false"),
    };

    /// <summary>
    /// 第十五道契约：抑制用的窗<b>开了必须关</b>，而且关闭要扛得住异常。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>这一道盯的是"关没关"，不是"罩没罩住"。</b>第八、九、十道问的都是
    /// 「这次写入有没有落在窗里」，它们<b>默认窗是会关的</b>。
    /// 而窗一旦开了不关，代价是<b>永久</b>的：
    /// <list type="bullet">
    ///   <item><c>Silence</c> 是个深度计数器，开一次不 <c>Dispose</c>，
    ///         该控件<b>之后所有用户输入</b>一律被判成"我们自己写的"→ 点了没反应；</item>
    ///   <item><c>Rebuilding</c> 是持续标记，开了不关，
    ///         该控件<b>之后所有选中事件</b>一律被吞。</item>
    /// </list>
    /// 两者都是"某个控件从此哑掉"，而且只在<b>前面抛过一次异常</b>时才现形——
    /// 所以关闭必须走 <c>finally</c>（或 <c>using</c> 的 <c>Dispose</c>），
    /// 不能走正常路径。
    /// </para>
    /// <para>
    /// <b>判据（四种形状）</b>：
    /// ① <c>X.Silence(ctl)</c> 必须包在 <c>using (</c> 里——<c>Dispose</c> 就是关窗；
    /// ② <c>Rebuilding.Set(ctl, true)</c> 的配对 <c>Set(ctl, false)</c>
    /// 必须落在 <c>finally</c> 块里；
    /// ③ 广播窗 <c>X.SilenceAll(ctl)</c>（一次开 N 只闸门）同样必须包在 <c>using (</c> 里；
    /// ④ <c>w[i] = X.Silence(ctl);</c> 这种<b>存起来的窗</b>可以不带 <c>using</c>
    ///    （<c>EchoGuard.SilenceAll</c> 要跨过方法返回，<c>using</c> 罩不住），
    ///    但同一个类里必须有一个 <c>Dispose()</c> 把这批窗<b>逐个</b>关掉
    ///    （<see cref="StoredWindowsDisposedInClass"/>）。
    /// </para>
    /// <para>
    /// <b>④ 是这一道唯一承认的例外，而且是换了判据、不是免检。</b>
    /// 把 <c>Dispose()</c> 里那句关窗拆掉，这一处立刻回到违约队列
    /// （变异 <c>storedJobs</c> 实测）；只登记"类里有个 Dispose"不够，
    /// 关错东西照样报（合成样本 <c>DisposesSomethingElse</c>）。
    /// </para>
    /// <para>
    /// <b>单向标记要登记。</b>不是每个 <c>Set(ctl, true)</c> 都是窗：
    /// <c>FocusRequested</c> 是一次性幂等标记、<c>Ready</c> 是就绪位，
    /// 它们开了本来就不该关。所以<b>默认全管，例外登记</b>。
    /// </para>
    /// <para>
    /// <b>为什么第八、九道看不见。</b><c>SilenceOpen</c> 这个正则认的是
    /// <c>.Silence(</c> 这个串，<b>不认 <c>using</c></b>。把 <c>using</c> 拆掉之后，
    /// 写入在它们眼里<b>仍然被罩着</b>——所以"窗没关"这件事它们一条都报不出来
    /// （反向对照实测确认）。
    /// </para>
    /// </remarks>
    private static void SuppressionWindowsAreClosed()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            Program.Check("定位到框架源码（第十五道）", false, "找不到 Reactor.uwp");
            return;
        }

        var parsed = files
            .Select(p => (Path: p, Lines: StripComments(File.ReadAllLines(p)).ToArray()))
            .ToList();

        var windows = parsed.Sum(f => f.Lines.Count(l => SilenceOpen.IsMatch(l)));
        var broadcasts = parsed.Sum(f => f.Lines.Count(l => BroadcastOpen.IsMatch(l)));
        var stored = parsed.Sum(f => f.Lines.Count(l => StoredWindow.IsMatch(l)));
        var flags = parsed.Sum(f => f.Lines.Count(l => FlagOpen.IsMatch(l)));

        var violations = new List<string>();
        var oneWay = new List<(string File, string Flag)>();

        foreach (var f in parsed)
        {
            foreach (var v in WindowViolations(f.Lines))
            {
                violations.Add($"{Relative(f.Path)}:{v}");
            }

            for (var i = 0; i < f.Lines.Length; i++)
            {
                var flag = FlagOpen.Match(f.Lines[i]);

                // 窗式标记走上面的判据；其余的必须登记为单向。
                if (flag.Success && !WindowFlags.Contains(flag.Groups[1].Value))
                {
                    oneWay.Add((Relative(f.Path), flag.Groups[1].Value));
                }
            }
        }

        Program.Check(
            $"定位到抑制窗口（扫描 {files.Count} 个文件：{windows} 处静默窗 + " +
            $"{broadcasts} 处广播窗（其中 {stored} 处存起来的窗）+ {flags} 处标记开启）",
            windows >= 5 && broadcasts >= 1 && stored >= 1 && flags >= 6,
            "命中数骤降 = 改了正则或换了写法，这条契约正在悄悄失聪");

        Program.Check(
            $"每一处抑制都关得掉，且关在 finally / Dispose 上（实测 {violations.Count} 处会漏）",
            violations.Count == 0,
            violations.Count == 0
                ? null
                : "窗开了不关 = 该控件从此永久处于被抑制状态（点了没反应）："
                  + Environment.NewLine + string.Join(Environment.NewLine, violations));

        var distinct = oneWay.Distinct().OrderBy(t => t.File + "|" + t.Flag, StringComparer.Ordinal).ToList();
        var ledger = OneWayFlags.Select(e => (e.File, e.Flag))
            .OrderBy(t => t.File + "|" + t.Flag, StringComparer.Ordinal)
            .ToList();

        var unknown = distinct.Except(ledger).ToList();
        var stale = ledger.Except(distinct).ToList();

        Program.Check(
            $"开了不关的标记全部有人认领（实测 {distinct.Count} 个单向标记）",
            unknown.Count == 0 && stale.Count == 0 && distinct.Count > 0,
            (unknown.Count == 0 ? null :
                $"{unknown.Count} 个标记开了却不关、也没登记：" +
                string.Join("、", unknown.Select(t => $"{t.File} 的 {t.Flag}")) + Environment.NewLine) +
            (stale.Count == 0 ? null :
                $"{stale.Count} 条登记已失效（源码里那个标记已经不是单向的了，或没了）：" +
                string.Join("、", stale.Select(t => $"{t.File} 的 {t.Flag}"))));

        Program.Check(
            "合成样本：using 窗 + finally 关标记 → 不报警",
            WindowViolations(DemoWindow(DemoWindowFlaw.None)).Count == 0,
            "最常见的写法被判违约 → 真源码里 5 处窗、4 处标记会被误报");

        Program.Check(
            "合成样本：静默窗没包 using → 必须报警",
            WindowViolations(DemoWindow(DemoWindowFlaw.SilenceNotDisposed)).Count == 1,
            "窗开着不 Dispose 却照样绿 —— 这条契约是摆设");

        Program.Check(
            "合成样本：标记在正常路径上关（不在 finally）→ 必须报警",
            WindowViolations(DemoWindow(DemoWindowFlaw.FlagClosedOutsideFinally)).Count == 1,
            "写在正常路径上，中间一抛异常就永久留着 —— 正是这条要拦的形状");

        Program.Check(
            "合成样本：标记关在 catch 而不是 finally → 必须报警",
            WindowViolations(DemoWindow(DemoWindowFlaw.FlagClosedInCatch)).Count == 1,
            "catch 只覆盖抛异常那条路，正常返回时窗照样不关");

        // 反向对照：窗没关时，第八/九道的判据<b>仍然认这个窗</b> ——
        // 它们盯的是"写入有没有被罩住"，不是"窗有没有关"。
        var leaked = DemoWindow(DemoWindowFlaw.SilenceNotDisposed);
        var sound = DemoWindow(DemoWindowFlaw.None);
        var leakWrite = leaked.FindIndex(l => l.Contains("control.Minimum ="));
        var soundWrite = sound.FindIndex(l => l.Contains("control.Minimum ="));

        Program.Check(
            "反向对照：窗没关时，第八 / 九道的判据仍然认这个窗（它们盯的不是「关没关」）",
            leakWrite >= 0 && soundWrite >= 0 &&
            SilencedBefore(leaked, 0, leakWrite) && SilencedBefore(sound, 0, soundWrite),
            "第八 / 九道也看得见 → 第十五道是重复防线，不该单列");

        // 存起来的窗与广播窗（SilenceAll 那一类）：合法形状不报，两种坏法各报一次。
        Program.Check(
            "合成样本：存起来的窗有 Dispose 收尾 → 不报警",
            WindowViolations(DemoStoredWindow(DemoStoredFlaw.None)).Count == 0,
            "把合法形状判成违约 → 真源码里的 EchoGuard.SilenceAll 会一直红");

        Program.Check(
            "合成样本：存起来的窗压根没有 Dispose → 必须报警",
            WindowViolations(DemoStoredWindow(DemoStoredFlaw.NeverDisposed)).Count == 1,
            "窗存起来没人关也照样绿 → 这条例外是免检，不是换判据");

        Program.Check(
            "合成样本：Dispose 在、关的却是别的东西 → 必须报警",
            WindowViolations(DemoStoredWindow(DemoStoredFlaw.DisposesSomethingElse)).Count == 1,
            "只认「类里有个 Dispose」不认「它关的是这批窗」→ 换个名字就糊过去了");

        Program.Check(
            "合成样本：广播窗包着 using 且写的是同一个控件 → 不报警",
            WindowViolations(DemoBroadcastSite(DemoBroadcastFlaw.None)).Count == 0,
            "合法的 SilenceAll 调用点被判违约");

        Program.Check(
            "合成样本：广播窗调用点没包 using → 必须报警",
            WindowViolations(DemoBroadcastSite(DemoBroadcastFlaw.NotDisposed)).Count == 1,
            "一次开 N 只闸却不关，代价是这只控件在所有闸门上永久哑掉——这条必须报");

        // 分工自查：关没关归十五道，罩在谁身上归十八道，各报各的。
        Program.Check(
            "分工：存起来的窗「没关」只惊动十五道，「罩错人」只惊动十八道",
            WindowViolations(DemoStoredWindow(DemoStoredFlaw.OtherControl)).Count == 0 &&
            WindowScopeViolations(DemoStoredWindow(DemoStoredFlaw.OtherControl)).Count == 1 &&
            WindowViolations(DemoStoredWindow(DemoStoredFlaw.NeverDisposed)).Count == 1 &&
            WindowScopeViolations(DemoStoredWindow(DemoStoredFlaw.NeverDisposed)).Count == 0 &&
            WindowViolations(DemoBroadcastSite(DemoBroadcastFlaw.NotDisposed)).Count == 1 &&
            WindowScopeViolations(DemoBroadcastSite(DemoBroadcastFlaw.NotDisposed)).Count == 0,
            "两条契约判同一件事 → 其中一条是重复防线");

        MutationsOfRealWindows();
    }

    /// <summary>一段源码里<b>关不掉</b>（或关得不够稳）的抑制。</summary>
    private static List<string> WindowViolations(IReadOnlyList<string> lines)
    {
        var result = new List<string>();

        for (var i = 0; i < lines.Count; i++)
        {
            if (SilenceOpen.IsMatch(lines[i]) &&
                !lines[i].TrimStart().StartsWith("using (", StringComparison.Ordinal) &&
                !(IsStoredWindow(lines[i], out var storedTarget, out _) &&
                    StoredWindowsDisposedInClass(lines, i, storedTarget)))
            {
                result.Add($"第 {i + 1} 行  {lines[i].Trim()} —— 静默窗没有 using，开了不关");
            }

            // 广播窗一次开 N 只，忘关的代价是这只控件在<b>所有</b>闸门上永久哑掉，
            // 所以同一条要求：必须包在 using 里。
            if (BroadcastOpen.IsMatch(lines[i]) &&
                !lines[i].TrimStart().StartsWith("using (", StringComparison.Ordinal))
            {
                result.Add($"第 {i + 1} 行  {lines[i].Trim()} —— 广播窗没有 using，开了不关");
            }

            var open = FlagOpen.Match(lines[i]);

            if (!open.Success || !WindowFlags.Contains(open.Groups[1].Value))
            {
                continue;
            }

            var close = -1;

            for (var k = i + 1; k < lines.Count; k++)
            {
                var shut = FlagClose.Match(lines[k]);

                if (shut.Success && shut.Groups[1].Value == open.Groups[1].Value)
                {
                    close = k;
                    break;
                }
            }

            if (close < 0)
            {
                result.Add($"第 {i + 1} 行  {lines[i].Trim()} —— 标记开了没关");
                continue;
            }

            if (!HasFinallyBetween(lines, i, close))
            {
                result.Add(
                    $"第 {i + 1} 行  标记的关闭在第 {close + 1} 行，但不在 finally 里 —— " +
                    "中间一抛异常就永久留着");
            }
        }

        return result;
    }

    /// <summary><c>(open, close)</c> 之间有没有 <c>finally</c>（关窗要走这条路才扛得住异常）。</summary>
    private static bool HasFinallyBetween(IReadOnlyList<string> lines, int open, int close)
    {
        for (var i = open + 1; i < close; i++)
        {
            if (lines[i].TrimStart().StartsWith("finally", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static int WindowViolationCount(IReadOnlyList<string> files) =>
        files.Sum(p => WindowViolations(StripComments(File.ReadAllLines(p)).ToArray()).Count);

    /// <summary>
    /// 承重自查：<b>把真源码里的关窗路径拆掉，违约数必须增加</b>。
    /// </summary>
    /// <remarks>
    /// 两个方向：<c>using</c> 拆掉（5 处窗不再 <c>Dispose</c>）、
    /// <c>finally</c> 换成 <c>catch</c>（4 处标记只在抛异常时关）。
    /// 都不删掉 <c>.Silence(</c> / <c>Rebuilding.Set(</c> 这两个<b>串</b>本身——
    /// 第八、九道正是靠它们认窗的，串还在，它们就照样判绿。
    /// </remarks>
    private static void MutationsOfRealWindows()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            return;
        }

        var silenceJobs = new List<(string Path, int Line, string Label)>();
        var finallyJobs = new List<(string Path, int Line, string Label)>();
        var broadcastJobs = new List<(string Path, int Line, string Label)>();
        var storedJobs = new List<(string Path, int Line, string Label)>();

        foreach (var path in files)
        {
            var lines = StripComments(File.ReadAllLines(path)).ToArray();
            var rel = Relative(path);

            for (var i = 0; i < lines.Length; i++)
            {
                if (SilenceOpen.IsMatch(lines[i]) &&
                    lines[i].TrimStart().StartsWith("using (", StringComparison.Ordinal))
                {
                    silenceJobs.Add((path, i, $"{rel}:{i + 1} 拆掉 using"));
                }

                if (BroadcastOpen.IsMatch(lines[i]) &&
                    lines[i].TrimStart().StartsWith("using (", StringComparison.Ordinal))
                {
                    broadcastJobs.Add((path, i, $"{rel}:{i + 1} 拆掉广播窗的 using"));
                }

                // 存起来的窗：拆掉把手里那一句真正的关窗，第十五道必须报"开了不关"。
                if (!StoredWindow.IsMatch(lines[i]))
                {
                    continue;
                }

                for (var k = i + 1; k < lines.Length; k++)
                {
                    if (DisposeCall.IsMatch(lines[k]))
                    {
                        storedJobs.Add((path, k, $"{rel}:{k + 1} 拆掉存窗的 Dispose"));
                        break;
                    }
                }
            }

            for (var i = 0; i < lines.Length; i++)
            {
                if (!RebuildOpen.IsMatch(lines[i]))
                {
                    continue;
                }

                var close = -1;

                for (var k = i + 1; k < lines.Length; k++)
                {
                    if (RebuildClose.IsMatch(lines[k]))
                    {
                        close = k;
                        break;
                    }
                }

                if (close < 0)
                {
                    continue;
                }

                for (var k = i + 1; k < close; k++)
                {
                    if (lines[k].TrimStart().StartsWith("finally", StringComparison.Ordinal))
                    {
                        finallyJobs.Add((path, k, $"{rel}:{k + 1} finally→catch"));
                    }
                }
            }
        }

        var before = WindowViolationCount(files);
        var missed = new List<string>();

        foreach (var job in silenceJobs)
        {
            var after = MutateCounted(
                job.Path,
                (i, l) => i == job.Line ? UsingWindow.Replace(l, "$1$2;") : null,
                () => WindowViolationCount(FrameworkFiles()));

            if (after[0] <= before)
            {
                missed.Add($"{job.Label}：拆掉 using 后违约数 {before} → {after[0]}");
            }
        }

        foreach (var job in finallyJobs)
        {
            var after = MutateCounted(
                job.Path,
                (i, l) => i == job.Line ? l.Replace("finally", "catch") : null,
                () => WindowViolationCount(FrameworkFiles()));

            if (after[0] <= before)
            {
                missed.Add($"{job.Label}：finally 换成 catch 后违约数 {before} → {after[0]}");
            }
        }

        foreach (var job in broadcastJobs)
        {
            var after = MutateCounted(
                job.Path,
                (i, l) => i == job.Line ? UsingWindow.Replace(l, "$1$2;") : null,
                () => WindowViolationCount(FrameworkFiles()));

            if (after[0] <= before)
            {
                missed.Add($"{job.Label}：拆掉 using 后违约数 {before} → {after[0]}");
            }
        }

        foreach (var job in storedJobs)
        {
            // 整行抹空：窗还存着，关它的那一句没了。
            var after = MutateCounted(
                job.Path,
                (i, _) => i == job.Line ? string.Empty : null,
                () => WindowViolationCount(FrameworkFiles()));

            if (after[0] <= before)
            {
                missed.Add($"{job.Label}：拆掉关窗语句后违约数 {before} → {after[0]}" +
                    "（存起来的窗这一条例外是免检的）");
            }
        }

        Program.Check(
            $"变异：拆掉真源码里的关窗路径（{silenceJobs.Count} 处 using + " +
            $"{finallyJobs.Count} 处 finally + {broadcastJobs.Count} 处广播窗 using + " +
            $"{storedJobs.Count} 处存窗收尾）都必须多报违约",
            silenceJobs.Count >= 5 && finallyJobs.Count >= 4 &&
            broadcastJobs.Count >= 1 && storedJobs.Count >= 1 && missed.Count == 0,
            missed.Count == 0 ? null : string.Join(Environment.NewLine, missed));
    }

    // ── 第十六道：三件套必须作用在<b>同一个控件</b>上 ──────────────────

    /// <summary>
    /// 第十六道用：<c>X.Expect(ctl, …)</c> / <c>X.Consume(ctl, …)</c> / <c>X.Forget(ctl)</c>
    /// 这三处——取表名、角色、以及<b>第一个参数</b>（控件）。
    /// </summary>
    private static readonly Regex EchoParty =
        new(@"(\w+)\.(Expect|Consume|Forget)\(\s*([A-Za-z_]\w*)", RegexOptions.Compiled);

    /// <summary>
    /// 第十六道契约：同一张回声表的 <c>Expect</c> / <c>Consume</c> / <c>Forget</c>
    /// 三处，传进去的必须是<b>同一个控件</b>。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>这一道盯的是"三件套作用在谁身上"，不是"三件套齐不齐"。</b>
    /// 第二、四道数的是<b>表名</b>（<c>TextEcho</c> 有没有人 <c>Consume</c>、有没有
    /// 在 <c>Unmount</c> 里 <c>Forget</c>）；第十三道比对的是<b>下发语句的接收者</b>
    /// （<c>control.Value = …</c> 里那个 <c>control</c>）。
    /// <b>没有任何一道看过 <c>Consume</c> 括号里的第一个参数。</b>
    /// </para>
    /// <para>
    /// 而写错这个参数是<b>静默失效</b>：<c>Consume</c> 靠「登记值 == 回读值」判回声，
    /// <b>键是控件</b>。键不同 → 表里查不到 → 一律 <c>NotExpected</c> →
    /// 框架自己写的每一次都被当成用户输入回调出去。症状与"压根没写 <c>Consume</c>"
    /// 一模一样，但代码上三件套一件不少——正是第二、四道全绿却仍在抖动的那一类。
    /// </para>
    /// <para>
    /// <b>判据</b>：按类、按表收集三件套各自的控件参数，要求它们的<b>并集只有一个元素</b>，
    /// 即三者都作用在同一个控件上。典型的错法是嵌套 handler 里
    /// <c>control</c> 与 <c>parent</c> / <c>sender</c> 混用，或复制粘贴改了一半。
    /// </para>
    /// <para>
    /// <b>认不出的边界（不假装能拦）</b>：按<b>类</b>切分，所以"登记在 A 类、
    /// 消费在 B 类"这种跨类的写法看不见（当前源码没有这种写法）。
    /// 另外它只比参数<b>名字</b>，不追别名——<c>var c = control;</c> 之后用
    /// <c>c</c> 登记，这条认不出来。
    /// </para>
    /// </remarks>
    private static void EchoPartiesShareOneControl()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            Program.Check("定位到框架源码（第十六道）", false, "找不到 Reactor.uwp");
            return;
        }

        var parsed = files
            .Select(p => (Path: p, Lines: StripComments(File.ReadAllLines(p)).ToArray()))
            .ToList();

        var sites = parsed.Sum(f => f.Lines.Count(l => EchoParty.IsMatch(l)));

        var violations = new List<string>();

        foreach (var f in parsed)
        {
            foreach (var v in PartyViolations(f.Lines))
            {
                violations.Add($"{Relative(f.Path)}:{v}");
            }
        }

        Program.Check(
            $"定位到回声三件套（扫描 {files.Count} 个文件：{sites} 处）",
            sites >= 36,
            "命中数骤降 = 改了正则或换了写法，这条契约正在悄悄失聪");

        Program.Check(
            $"三件套都作用在「同一个」控件上（实测 {violations.Count} 处不是）",
            violations.Count == 0,
            violations.Count == 0
                ? null
                : "键不同 → 表里永远查不到 → 框架自己的写入全被当成用户输入回调出去："
                  + Environment.NewLine + string.Join(Environment.NewLine, violations));

        Program.Check(
            "合成样本：三个角色都用同一个控件 → 不报警",
            PartyViolations(DemoParty(DemoPartyFlaw.None)).Count == 0,
            "最常见的写法被判违约 → 真源码里 12 组三件套会被误报");

        Program.Check(
            "合成样本：Consume 传的是另一个控件 → 必须报警",
            PartyViolations(DemoParty(DemoPartyFlaw.ConsumeOtherControl)).Count == 1,
            "键不同却照样绿 —— 这条契约是摆设");

        Program.Check(
            "合成样本：Expect 登记在另一个控件上 → 必须报警",
            PartyViolations(DemoParty(DemoPartyFlaw.ExpectOtherControl)).Count == 1,
            "登记错了控件，三件套照样齐全，第二、四道看不见");

        Program.Check(
            "合成样本：Forget 清的是另一个控件 → 必须报警",
            PartyViolations(DemoParty(DemoPartyFlaw.ForgetOtherControl)).Count == 1,
            "清的不是登记的那个 → 真正的那条登记永远留着");

        MutationsOfRealParties();
    }

    /// <summary>第十六道用：三件套<b>不是同一个控件</b>的地方（按类、按表）。</summary>
    private static List<string> PartyViolations(IReadOnlyList<string> lines)
    {
        var result = new List<string>();
        var heads = IndicesOf(lines, TopClass);

        for (var h = 0; h < heads.Count; h++)
        {
            var start = heads[h];
            var end = h + 1 < heads.Count ? heads[h + 1] - 1 : lines.Count - 1;

            // 表 → 角色 → 控件参数集合。
            var byTable = new SortedDictionary<string,
                SortedDictionary<string, SortedSet<string>>>(StringComparer.Ordinal);

            for (var i = start; i <= Math.Min(end, lines.Count - 1); i++)
            {
                foreach (Match m in EchoParty.Matches(lines[i]))
                {
                    var table = m.Groups[1].Value;
                    var role = m.Groups[2].Value;

                    if (!byTable.TryGetValue(table, out var roles))
                    {
                        roles = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
                        byTable[table] = roles;
                    }

                    if (!roles.TryGetValue(role, out var ctls))
                    {
                        ctls = new SortedSet<string>(StringComparer.Ordinal);
                        roles[role] = ctls;
                    }

                    ctls.Add(m.Groups[3].Value);
                }
            }

            foreach (var (table, roles) in byTable)
            {
                var all = new SortedSet<string>(StringComparer.Ordinal);

                foreach (var ctls in roles.Values)
                {
                    all.UnionWith(ctls);
                }

                if (all.Count <= 1)
                {
                    continue;
                }

                var name = TopClass.Match(lines[start]).Groups[1].Value;
                var detail = string.Join("、",
                    roles.Select(r => $"{r.Key} 作用在 {JoinNames(r.Value)}"));

                result.Add($"第 {start + 1} 行  {name} 的 {table} —— 三件套不是同一个控件（{detail}）");
            }
        }

        return result;
    }

    private static string JoinNames(IEnumerable<string> names) => string.Join("、", names);

    private static int PartyViolationCount(IReadOnlyList<string> files) =>
        files.Sum(p => PartyViolations(StripComments(File.ReadAllLines(p)).ToArray()).Count);

    /// <summary>第二道的违约数（第十六道拿它做反向对照）。</summary>
    private static int LifetimeViolationCount(IReadOnlyList<string> files) =>
        files.Sum(p => LifetimeViolations(File.ReadAllLines(p)).Count);

    private static void MutationsOfRealParties()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            return;
        }

        var jobs = new List<(string Path, int Line, string Table, string Role, string Label)>();

        foreach (var path in files)
        {
            var lines = StripComments(File.ReadAllLines(path)).ToArray();
            var rel = Relative(path);

            for (var i = 0; i < lines.Length; i++)
            {
                var m = EchoParty.Match(lines[i]);

                // 只改当前合规的站点（参数就是 control 的那些）。
                if (m.Success && m.Groups[3].Value == "control")
                {
                    jobs.Add((path, i, m.Groups[1].Value, m.Groups[2].Value,
                        $"{rel}:{i + 1} {m.Groups[1].Value}.{m.Groups[2].Value}(control→sender)"));
                }
            }
        }

        var before = PartyViolationCount(files);
        var lifetimeBefore = LifetimeViolationCount(SourceFiles());
        var fourthBefore = FourthViolationCount(SourceFiles());
        var missed = new List<string>();

        foreach (var job in jobs)
        {
            var head = job.Table + "." + job.Role + "(control";

            // 换掉第一个参数：表名、角色、三件套一件不少，只有控件口径变了。
            var after = MutateCounted(
                job.Path,
                (i, l) => i == job.Line ? l.Replace(head, job.Table + "." + job.Role + "(sender") : null,
                () => PartyViolationCount(FrameworkFiles()),
                () => LifetimeViolationCount(SourceFiles()),
                () => FourthViolationCount(SourceFiles()));

            if (after[0] <= before)
            {
                missed.Add($"{job.Label}：换掉控件后违约数 {before} → {after[0]}");
            }

            // 反向对照：表名与三件套都没动，第二、四道对这次变异不该有任何反应。
            if (after[1] != lifetimeBefore)
            {
                missed.Add($"{job.Label}：第二道对它报了 {lifetimeBefore} → {after[1]}（不该有反应）");
            }

            if (after[2] != fourthBefore)
            {
                missed.Add($"{job.Label}：第四道对它报了 {fourthBefore} → {after[2]}（不该有反应）");
            }
        }

        Program.Check(
            $"变异：把真源码里三件套的控件换掉（{jobs.Count} 处）都必须多报违约，" +
            "且第二、四道始终没反应",
            jobs.Count >= 36 && missed.Count == 0,
            missed.Count == 0 ? null : string.Join(Environment.NewLine, missed));
    }

    /// <summary>合成样本：一组回声三件套，按 <paramref name="flaw"/> 让其中一个作用在别的控件上。</summary>
    private static List<string> DemoParty(DemoPartyFlaw flaw)
    {
        var expect = flaw == DemoPartyFlaw.ExpectOtherControl ? "sender" : "control";
        var consume = flaw == DemoPartyFlaw.ConsumeOtherControl ? "sender" : "control";
        var forget = flaw == DemoPartyFlaw.ForgetOtherControl ? "sender" : "control";

        return new List<string>
        {
            "internal sealed class DemoPartyHandler : ElementHandler<DemoElement, DemoSlider>",
            "{",
            "    private static readonly EchoGuard ValueEcho = new();",
            "",
            "    protected override void Update(DemoElement newElement, DemoElement? oldElement, DemoSlider control)",
            "    {",
            $"        ValueEcho.Expect({expect}, newElement.Value);",
            "        control.Value = newElement.Value;",
            "    }",
            "",
            "    private static void OnValueChanged(DemoSlider sender, DemoSlider control)",
            "    {",
            $"        if (ValueEcho.Consume({consume}, control.Value))",
            "        {",
            "            return;",
            "        }",
            "    }",
            "",
            "    protected override void Unmount(Reconciler reconciler, DemoSlider control)",
            "    {",
            $"        ValueEcho.Forget({forget});",
            "    }",
            "}",
        };
    }

    private enum DemoPartyFlaw
    {
        None,

        /// <summary>消费的控件不是登记的那个。</summary>
        ConsumeOtherControl,

        /// <summary>登记在别的控件上。</summary>
        ExpectOtherControl,

        /// <summary>清理的控件不是登记的那个。</summary>
        ForgetOtherControl,
    }


    // ── 第十七道：登记的值必须就是下发下去的那个值 ────────────────

    /// <summary>第十七道用：<c>X.Expect(ctl, V)</c> —— 取表名、控件、<b>登记值</b>。</summary>
    private static readonly Regex ExpectValue =
        new(@"(\w+)\.Expect\(\s*([A-Za-z_]\w*)\s*,\s*([^,()]+?)\s*\)", RegexOptions.Compiled);

    /// <summary>第十七道用：整行赋值 <c>ctl.Prop = W;</c> —— 取接收者、属性、<b>右值</b>。</summary>
    private static readonly Regex Assign =
        new(@"^\s*([A-Za-z_]\w*)\.([A-Za-z_]\w*)\s*=(?!=)\s*(.+?);\s*$", RegexOptions.Compiled);

    /// <summary>
    /// 第十七道用：<b>间接但同口径</b>的写法——下发的值与登记的值不是同一个表达式，
    /// 两端却是同一个口径，不归这条契约管。
    /// </summary>
    /// <remarks>
    /// 与第十、十二、十五道同构：<b>默认全管，例外登记</b>，且实测集合必须
    /// <b>恰好等于</b>这张表（同时挡"漏登记"和"塞失效条目"）。
    /// </remarks>
    private static readonly (string File, string Property, string Reason)[] ValueBridges =
    {
        ("Internal/Handlers.Controls.cs", "SelectedItem",
            "NavigationView 只有 SelectedItem（对象）这一个写入口，登记的是下标；"
            + "回读侧 Guard 已把对象转回下标，两端仍是同一口径（且这一发本就没有回声）"),
    };

    /// <summary>
    /// 第十七道契约：<c>Expect</c> 登记下去的值，必须就是<b>实际下发</b>的那个值。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>这一道盯的是"值的口径"，第十三道盯的是"写的次序"。</b>
    /// 第十三道只要求「登记与撤销之间存在一条<b>以同一控件为接收者</b>的下发」，
    /// <b>完全不看下发的是什么值</b>。于是
    /// <c>Expect(control, a); control.Value = b;</c> 在它眼里完全合格。
    /// </para>
    /// <para>
    /// 而这是<b>静默失效</b>：<c>Consume</c> 靠「登记值 == 回读值」判回声，
    /// 回读的是下发之后控件<b>实际变成</b>的值（<c>b</c>），
    /// 登记的却是 <c>a</c> → 永远对不上 → 一律 <c>NotExpected</c> →
    /// 框架自己的每一次写入都被当成用户输入回调出去。三件套一件不少、次序也对的
    /// 情况下照样抖动——前十六道全绿。
    /// </para>
    /// <para>
    /// <b>判据</b>：对每处登记，取它与撤销之间<b>第一条</b>以该控件为接收者的下发，
    /// 要求右值与登记值<b>字符串相等</b>。间接口径（如 NavigationView 的
    /// <c>SelectedItem</c>）必须登记豁免。
    /// </para>
    /// <para>
    /// <b>为什么第十三道看不见。</b>它的 <c>WriteBetween</c> 只比对
    /// <c>WriteProp</c> 的<b>接收者</b>分组，右值根本没进正则。
    /// 把右值换掉之后，那条下发在它眼里<b>仍然在窗口里</b>（反向对照实测确认）。
    /// </para>
    /// </remarks>
    private static void ExpectationMatchesTheWrite()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            Program.Check("定位到框架源码（第十七道）", false, "找不到 Reactor.uwp");
            return;
        }

        var parsed = files
            .Select(p => (Path: p, Lines: StripComments(File.ReadAllLines(p)).ToArray()))
            .ToList();

        var expects = parsed.Sum(f => f.Lines.Count(l => ExpectValue.IsMatch(l)));

        var violations = new List<string>();
        var bridged = new List<(string File, string Property)>();

        foreach (var f in parsed)
        {
            var rel = Relative(f.Path);

            foreach (var v in ValueViolations(f.Lines, rel, bridged))
            {
                violations.Add($"{rel}:{v}");
            }
        }

        Program.Check(
            $"定位到受控登记（扫描 {files.Count} 个文件：{expects} 处）",
            expects >= 12,
            "命中数骤降 = 改了正则或换了写法，这条契约正在悄悄失聪");

        Program.Check(
            $"登记的值就是下发下去的那个值（实测 {violations.Count} 处对不上）",
            violations.Count == 0,
            violations.Count == 0
                ? null
                : "对不上 → 回声回来永远匹配不上 → 框架自己的写入全被当成用户输入回调出去："
                  + Environment.NewLine + string.Join(Environment.NewLine, violations));

        var distinct = bridged.Distinct()
            .OrderBy(t => t.File + "|" + t.Property, StringComparer.Ordinal).ToList();
        var ledger = ValueBridges.Select(e => (e.File, e.Property))
            .OrderBy(t => t.File + "|" + t.Property, StringComparer.Ordinal).ToList();

        var unknown = distinct.Except(ledger).ToList();
        var stale = ledger.Except(distinct).ToList();

        Program.Check(
            $"间接口径的写法全部有人认领（实测 {distinct.Count} 处）",
            unknown.Count == 0 && stale.Count == 0 && distinct.Count > 0,
            (unknown.Count == 0 ? null :
                $"{unknown.Count} 处登记值与下发值不同、也没登记：" +
                string.Join("、", unknown.Select(t => $"{t.File} 的 {t.Property}")) + Environment.NewLine) +
            (stale.Count == 0 ? null :
                $"{stale.Count} 条登记已失效（源码里那处已经改成同口径写法了）：" +
                string.Join("、", stale.Select(t => $"{t.File} 的 {t.Property}"))));

        Program.Check(
            "合成样本：登记值与下发值一致 → 不报警",
            ValueViolations(DemoValue(DemoValueFlaw.None), null, null).Count == 0,
            "最常见的写法被判违约 → 真源码里 11 处会被误报");

        Program.Check(
            "合成样本：下发的值不是登记的那个 → 必须报警",
            ValueViolations(DemoValue(DemoValueFlaw.DifferentValue), null, null).Count == 1,
            "值对不上却照样绿 —— 这条契约是摆设");

        Program.Check(
            "合成样本：登记值是成员表达式（源码里的真实形状）→ 不报警",
            ValueViolations(DemoValue(DemoValueFlaw.MemberExpression), null, null).Count == 0,
            "真实写法被判违约 → 真源码里 newElement.IsChecked.Value 那两处会被误报");

        MutationsOfRealValues();
    }

    /// <summary>
    /// 第十七道用：登记值与下发值<b>对不上</b>的地方。
    /// </summary>
    /// <param name="file">相对路径（合成样本传 <c>null</c>，此时不查豁免表）。</param>
    /// <param name="bridged">间接口径的实测收集器（可为 <c>null</c>）。</param>
    private static List<string> ValueViolations(
        IReadOnlyList<string> lines, string? file,
        List<(string File, string Property)>? bridged)
    {
        var result = new List<string>();

        for (var i = 0; i < lines.Count; i++)
        {
            var m = ExpectValue.Match(lines[i]);

            if (!m.Success)
            {
                continue;
            }

            var guard = m.Groups[1].Value;
            var ctl = m.Groups[2].Value;
            var value = m.Groups[3].Value.Trim();
            var cancel = CancelLine(lines, i, guard);
            var limit = cancel < 0 ? Math.Min(lines.Count, i + 9) : cancel;

            for (var j = i + 1; j < limit; j++)
            {
                var w = Assign.Match(lines[j]);

                if (!w.Success || w.Groups[1].Value != ctl)
                {
                    continue;
                }

                var written = w.Groups[3].Value.Trim();

                if (written != value)
                {
                    if (file is not null &&
                        ValueBridges.Any(b => b.File == file && b.Property == w.Groups[2].Value))
                    {
                        bridged?.Add((file, w.Groups[2].Value));
                    }
                    else
                    {
                        result.Add(
                            $"第 {i + 1} 行  登记的是 {value}，下发到 {ctl}.{w.Groups[2].Value} 的却是 "
                            + $"{written}（回声回来时对不上 → 一律 NotExpected）");
                    }
                }

                break;
            }
        }

        return result;
    }

    private static int ValueViolationCount(IReadOnlyList<string> files) =>
        files.Sum(p => ValueViolations(
            StripComments(File.ReadAllLines(p)).ToArray(), Relative(p), null).Count);

    private static void MutationsOfRealValues()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            return;
        }

        var jobs = new List<(string Path, int Line, string Old, string New, string Label)>();

        foreach (var path in files)
        {
            var lines = StripComments(File.ReadAllLines(path)).ToArray();
            var rel = Relative(path);

            for (var i = 0; i < lines.Length; i++)
            {
                var m = ExpectValue.Match(lines[i]);

                if (!m.Success)
                {
                    continue;
                }

                var guard = m.Groups[1].Value;
                var ctl = m.Groups[2].Value;
                var value = m.Groups[3].Value.Trim();
                var cancel = CancelLine(lines, i, guard);
                var limit = cancel < 0 ? Math.Min(lines.Length, i + 9) : cancel;

                for (var j = i + 1; j < limit; j++)
                {
                    var w = Assign.Match(lines[j]);

                    if (!w.Success || w.Groups[1].Value != ctl)
                    {
                        continue;
                    }

                    var written = w.Groups[3].Value.Trim();

                    // 豁免对象自己的配套代码不拆（第十二道那条教训）：它本来就是
                    // 间接口径，换掉右值<b>仍然是"不同"</b>，改了不承重 —— 假红。
                    var isBridge = written != value &&
                        ValueBridges.Any(b => b.File == rel && b.Property == w.Groups[2].Value);

                    if (!isBridge)
                    {
                        jobs.Add((path, j, written, written + "Mutated",
                            $"{rel}:{j + 1} {w.Groups[1].Value}.{w.Groups[2].Value} = {written}"));
                    }

                    break;
                }
            }
        }

        var before = ValueViolationCount(files);
        var orderBefore = OrderViolationCount(files);
        var missed = new List<string>();

        foreach (var job in jobs)
        {
            // 只换右值：接收者、属性、三件套、次序<b>一件都没动</b>。
            var after = MutateCounted(
                job.Path,
                (i, l) => i == job.Line ? l.Replace(job.Old + ";", job.New + ";") : null,
                () => ValueViolationCount(FrameworkFiles()),
                () => OrderViolationCount(FrameworkFiles()));

            if (after[0] <= before)
            {
                missed.Add($"{job.Label}：换掉下发的值后违约数 {before} → {after[0]}");
            }

            // 反向对照：第十三道只看接收者，右值换没换它看不见。
            if (after[1] != orderBefore)
            {
                missed.Add($"{job.Label}：第十三道对它报了 {orderBefore} → {after[1]}（不该有反应）");
            }
        }

        Program.Check(
            $"变异：把真源码里下发的值换掉（{jobs.Count} 处）都必须多报违约，" +
            "且第十三道始终没反应",
            jobs.Count >= 11 && missed.Count == 0,
            missed.Count == 0 ? null : string.Join(Environment.NewLine, missed));
    }

    /// <summary>合成样本：一处受控登记，按 <paramref name="flaw"/> 让下发的值对不上。</summary>
    private static List<string> DemoValue(DemoValueFlaw flaw)
    {
        var (expect, write) = flaw switch
        {
            DemoValueFlaw.DifferentValue => ("target", "other"),
            DemoValueFlaw.MemberExpression =>
                ("newElement.IsChecked.Value", "newElement.IsChecked.Value"),
            _ => ("target", "target"),
        };

        return new List<string>
        {
            "internal sealed class DemoValueHandler : ElementHandler<DemoElement, DemoSlider>",
            "{",
            "    private static readonly EchoGuard ValueEcho = new();",
            "",
            "    protected override void Update(DemoElement newElement, DemoElement? oldElement, DemoSlider control)",
            "    {",
            "        var target = newElement.Value;",
            "        var other = oldElement?.Value ?? 0;",
            $"        ValueEcho.Expect(control, {expect});",
            $"        control.Value = {write};",
            "        ValueEcho.CancelIfUnconsumed(control);",
            "    }",
            "",
            "    protected override void Unmount(Reconciler reconciler, DemoSlider control)",
            "    {",
            "        ValueEcho.Forget(control);",
            "    }",
            "}",
        };
    }

    private enum DemoValueFlaw
    {
        None,

        /// <summary>下发的值不是登记的那个。</summary>
        DifferentValue,

        /// <summary>登记值是成员表达式——源码里的真实形状，不该被判违约。</summary>
        MemberExpression,
    }

    // ── 第十八道：抑制窗必须罩在<b>它自己那个控件</b>上 ──────────────

    /// <summary>第十八道用：静默窗开在哪个控件上（<c>X.Silence(ctl)</c>）。</summary>
    private static readonly Regex SilenceCtl =
        new(@"\.Silence\(\s*([A-Za-z_]\w*)\s*\)", RegexOptions.Compiled);

    /// <summary>第十八道用：持续标记开在哪个控件上（<c>Rebuilding.Set(ctl, true)</c>）。</summary>
    private static readonly Regex FlagCtl =
        new(@"Rebuilding\.Set\(\s*([A-Za-z_]\w*)\s*,\s*true\s*\)", RegexOptions.Compiled);

    /// <summary>
    /// 第十八道用：集合动作 <c>X.Items.Clear()</c> / <c>X.MenuItems.Add(…)</c>。
    /// </summary>
    /// <remarks>
    /// 第十道的 <c>CollectionMutate</c> 只取了<b>属性名</b>一个分组，没有接收者——
    /// 而这一道要比对的正是接收者，所以另开一个。
    /// 持续标记罩住的多半是集合动作（重建列表）而不是赋值，少了这一半，
    /// 4 处标记里只有 1 处能被认出来。
    /// </remarks>
    private static readonly Regex CollectionAct = new(
        @"(?<![\w.])([A-Za-z_]\w*)\.(\w+)\s*(?:\.\s*(?:Clear|Add|Insert|Remove|RemoveAt|Move|ReplaceAll)\s*\(|=\s)",
        RegexOptions.Compiled);

    /// <summary>
    /// 第十八道用：把控件当<b>实参</b>交给 helper 去改（<c>PatchItems(control, …)</c> /
    /// <c>ApplyMenuItems(control, …)</c>）。
    /// </summary>
    /// <remarks>
    /// 抑制罩住的不一定是一条赋值——<c>Handlers.Controls.cs:1156</c> 那处罩的是
    /// <c>reconciler.PatchItems(control, …)</c>，改控件的活儿在 helper 里面。
    /// 少了这一半，4 处持续标记里有 1 处压根进不了视野。
    /// </remarks>
    private static readonly Regex CallWithArgs =
        new(@"(?<![\w])([A-Za-z_]\w*)\s*\((.*)\)", RegexOptions.Compiled);

    /// <summary>
    /// 第十八道用：<c>Xxx(y)</c> 里的 <c>Xxx</c> 是<b>关键字</b>而不是调用。
    /// </summary>
    /// <remarks>
    /// <c>if (modeChanged)</c> 长得跟调用一模一样，一次就把三处条件判断
    /// 误报成"在改别的控件"。按名字排掉——这些关键字本来就成不了 helper。
    /// </remarks>
    private static readonly HashSet<string> NotACall =
        new(new[] { "if", "while", "switch", "for", "foreach", "return", "catch", "lock", "using", "fixed", "do" },
            StringComparer.Ordinal);

    /// <summary>
    /// 第十八道契约：抑制（静默窗 / 持续标记）<b>罩住的写入，必须就是它自己那个控件</b>。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>这一道盯的是"窗罩在谁身上"，第八、九道盯的是"写入有没有落在窗里"。</b>
    /// 第八、九道用的 <c>SilencedBefore</c> 只认 <c>.Silence(</c> 这个<b>串</b>，
    /// <b>不看它开在哪个控件上</b>。于是 <c>using (X.Silence(other)) { control.Minimum = 0; }</c>
    /// 在它们眼里"这一发被罩住了"，而实际上那一发<b>根本没人管</b>——
    /// 控件照常抛事件，回声不被抑制 → 抖动。
    /// </para>
    /// <para>
    /// 这与第十六道（三件套的控件口径）是同一个形状换了个位置：
    /// 抑制是<b>按键查表</b>的，键错了就静默失效，而且失效得很安静——
    /// 代码上窗开着、写入在窗内，第八、九道全绿。
    /// </para>
    /// <para>
    /// <b>判据（四种形状）</b>：
    /// ① <c>using (X.Silence(A))</c> 的块内，所有写入的接收者必须是 <c>A</c>；
    /// ② <c>Rebuilding.Set(A, true)</c> 到配对 <c>Set(A, false)</c> 之间，同上；
    /// ③ <c>using (X.SilenceAll(A))</c> 这个<b>广播窗</b>的块内，同上——
    ///    它一次罩住这只控件的所有闸门，键写错等于一发都没罩住；
    /// ④ <c>w[i] = X.Silence(A);</c> 这种<b>存起来的窗</b>（跨过方法返回，块不在下面几行），
    ///    改判 <c>A</c> 必须是<b>本方法的形参</b>。
    /// </para>
    /// <para>
    /// <b>为什么第八、九道看不见。</b>正因为 <c>SilenceOpen</c> 认的是串，
    /// 把控件换成别的之后，那条写入在它们眼里<b>仍然被罩着</b>——
    /// 拿 <c>SilencedBefore</c> 直接量，实测照旧返回 <c>true</c>（反向对照确认）。
    /// </para>
    /// </remarks>
    private static void SuppressionCoversItsOwnControl()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            Program.Check("定位到框架源码（第十八道）", false, "找不到 Reactor.uwp");
            return;
        }

        var parsed = files
            .Select(p => (Path: p, Lines: StripComments(File.ReadAllLines(p)).ToArray()))
            .ToList();

        var windows = parsed.Sum(f => f.Lines.Count(l => SilenceCtl.IsMatch(l)));
        var broadcasts = parsed.Sum(f => f.Lines.Count(l => BroadcastOpen.IsMatch(l)));
        var flags = parsed.Sum(f => f.Lines.Count(l => FlagCtl.IsMatch(l)));

        var violations = new List<string>();

        foreach (var f in parsed)
        {
            foreach (var v in WindowScopeViolations(f.Lines))
            {
                violations.Add($"{Relative(f.Path)}:{v}");
            }
        }

        Program.Check(
            $"定位到抑制的作用对象（扫描 {files.Count} 个文件：" +
            $"{windows} 处静默窗 + {broadcasts} 处广播窗 + {flags} 处持续标记）",
            windows >= 5 && broadcasts >= 1 && flags >= 4,
            "命中数骤降 = 改了正则或换了写法，这条契约正在悄悄失聪");

        Program.Check(
            $"窗罩住的写入就是它自己那个控件（实测 {violations.Count} 处罩错了人）",
            violations.Count == 0,
            violations.Count == 0
                ? null
                : "罩错了控件 = 那一发根本没被抑制，回声照常回调出去："
                  + Environment.NewLine + string.Join(Environment.NewLine, violations));

        Program.Check(
            "合成样本：窗与写入是同一个控件 → 不报警",
            WindowScopeViolations(DemoScope(DemoScopeFlaw.None)).Count == 0,
            "最常见的写法被判违约 → 真源码里 5 处窗、4 处标记会被误报");

        Program.Check(
            "合成样本：窗开在别的控件上 → 必须报警（两条写入各报一次）",
            WindowScopeViolations(DemoScope(DemoScopeFlaw.SilenceOtherControl)).Count == 2,
            "罩错了人却照样绿 —— 这条契约是摆设");

        Program.Check(
            "合成样本：持续标记开在别的控件上 → 必须报警",
            WindowScopeViolations(DemoScope(DemoScopeFlaw.FlagOtherControl)).Count == 1,
            "两种抑制形状都得认，不能只认 using");

        // 广播窗与存起来的窗：各有一种"罩错人"的坏法，两条都得报得出来。
        Program.Check(
            "合成样本：广播窗包着 using 且写的是同一个控件 → 不报警",
            WindowScopeViolations(DemoBroadcastSite(DemoBroadcastFlaw.None)).Count == 0,
            "合法的 SilenceAll 调用点被判罩错人 → 真源码里那条会一直红");

        Program.Check(
            "合成样本：广播窗罩在别的控件上 → 必须报警",
            WindowScopeViolations(DemoBroadcastSite(DemoBroadcastFlaw.CoversOtherControl)).Count == 1,
            "广播窗进了视野却没进判据 → 这条对 .Set 的抑制是摆设");

        Program.Check(
            "合成样本：存起来的窗罩的是本方法形参 → 不报警；罩别的变量 → 必须报警",
            WindowScopeViolations(DemoStoredWindow(DemoStoredFlaw.None)).Count == 0 &&
            WindowScopeViolations(DemoStoredWindow(DemoStoredFlaw.OtherControl)).Count == 1,
            "存窗形状要么全放行、要么全判违约 —— 这条判据没牙齿");

        MutationsOfRealScopes();
    }

    /// <summary>第十八道用：抑制罩住的写入<b>不是它自己那个控件</b>的地方。</summary>
    private static List<string> WindowScopeViolations(IReadOnlyList<string> lines)
    {
        var result = new List<string>();

        for (var i = 0; i < lines.Count; i++)
        {
            var s = SilenceCtl.Match(lines[i]);

            if (s.Success)
            {
                // 存起来的窗：它下面那几行不是它的块（写入发生在调用方的广播窗里），
                // 改判"窗罩的是不是本方法的控件参数"——罩错人照样报。
                if (IsStoredWindow(lines[i], out _, out _))
                {
                    if (!StoredWindowSilencesMethodParameter(lines, i, s.Groups[1].Value))
                    {
                        result.Add($"第 {i + 1} 行  窗存起来了，开的却是 {s.Groups[1].Value} —— " +
                            "不是本方法的控件参数，这一发不会被罩住");
                    }

                    continue;
                }

                // 窗没关是第十五道的事，这里不重复计数。
                var close = WindowClose(lines, i);

                if (close > i)
                {
                    ScopeBlock(lines, i + 1, close - 1, s.Groups[1].Value, "静默窗", result);
                }

                continue;
            }

            // 广播窗（SilenceAll）与静默窗同一条判据：块内的写入必须作用在同一个控件上。
            var b = BroadcastOpen.Match(lines[i]);

            if (b.Success)
            {
                var broadcastClose = WindowClose(lines, i);

                if (broadcastClose > i)
                {
                    ScopeBlock(lines, i + 1, broadcastClose - 1, b.Groups[1].Value, "广播窗", result);
                }

                continue;
            }

            var f = FlagCtl.Match(lines[i]);

            if (f.Success)
            {
                var close = RebuildCloseLine(lines, i);

                if (close > i)
                {
                    ScopeBlock(lines, i + 1, close - 1, f.Groups[1].Value, "持续标记", result);
                }
            }
        }

        return result;
    }

    /// <summary>第 <paramref name="from"/> ~ <paramref name="to"/> 行里的写入是否都作用在 <paramref name="ctl"/> 上。</summary>
    private static void ScopeBlock(
        IReadOnlyList<string> lines, int from, int to, string ctl, string kind,
        List<string> result)
    {
        for (var j = Math.Max(from, 0); j <= Math.Min(to, lines.Count - 1); j++)
        {
            // 三种"被罩住的动作"形状，按<b>有没有明确接收者</b>排序：
            // 有接收者的（赋值 / 集合动作）判完就走，别再让实参形状去复判同一行——
            // 否则 `control.Items.Add(item)`（实参是 item）会被误报成"在改别的控件"。
            var w = WriteProp.Match(lines[j]);

            if (w.Success)
            {
                if (w.Groups[1].Value != ctl)
                {
                    result.Add($"第 {j + 1} 行  {kind}开在 {ctl} 上，里面却在写 "
                        + $"{w.Groups[1].Value}.{w.Groups[2].Value} —— 这一发不会被罩住");
                }

                continue;
            }

            // 持续标记罩的多半是集合动作（重建列表），不是赋值。
            var c = CollectionAct.Match(lines[j]);

            if (c.Success && CollectionNames.Contains(c.Groups[2].Value))
            {
                if (c.Groups[1].Value != ctl)
                {
                    result.Add($"第 {j + 1} 行  {kind}开在 {ctl} 上，里面却在动 "
                        + $"{c.Groups[1].Value}.{c.Groups[2].Value} —— 这一发不会被罩住");
                }

                continue;
            }

            // 最后才看"把控件交给 helper 去改"（改控件的活儿在 helper 里面）。
            var a = CallWithArgs.Match(lines[j]);

            if (a.Success && !NotACall.Contains(a.Groups[1].Value) &&
                ArgTargets(a.Groups[2].Value, out var passed) &&
                !passed.Contains(ctl) && !Touches(lines[j], ctl))
            {
                result.Add($"第 {j + 1} 行  {kind}开在 {ctl} 上，里面却在改 "
                    + $"{string.Join("、", passed)}（{a.Groups[1].Value}）—— 这一发不会被罩住");
            }
        }
    }

    /// <summary>第十八道用：这一行<b>任何地方</b>提到了 <paramref name="ctl"/>。</summary>
    private static bool Touches(string line, string ctl) =>
        Regex.IsMatch(line, @"\b" + Regex.Escape(ctl) + @"\b");

    /// <summary>
    /// 第十八道用：实参列表里提到了哪些标识符（<c>false</c> = 一个都没有，不算动作）。
    /// </summary>
    /// <remarks>
    /// 字符串字面量要先抠掉：<c>ReactorLog.Gate("hello")</c> 里的 <c>hello</c>
    /// 会被当成"在改别的控件"，一次就能多报一片假违约。
    /// </remarks>
    private static bool ArgTargets(string args, out SortedSet<string> names)
    {
        var stripped = Regex.Replace(args, @"""[^""]*""", string.Empty);
        names = new SortedSet<string>(StringComparer.Ordinal);

        foreach (Match m in Regex.Matches(stripped, @"[A-Za-z_]\w*"))
        {
            names.Add(m.Value);
        }

        return names.Count > 0;
    }

    private static int WindowScopeViolationCount(IReadOnlyList<string> files) =>
        files.Sum(p => WindowScopeViolations(StripComments(File.ReadAllLines(p)).ToArray()).Count);

    private static void MutationsOfRealScopes()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            return;
        }

        var jobs = new List<(string Path, int Line, int Write, string Head, string Replaced, string Label)>();

        foreach (var path in files)
        {
            var lines = StripComments(File.ReadAllLines(path)).ToArray();
            var rel = Relative(path);

            for (var i = 0; i < lines.Length; i++)
            {
                var s = SilenceCtl.Match(lines[i]);
                var head = string.Empty;
                var swapped = string.Empty;
                var close = -1;
                var ctl = string.Empty;
                var kind = string.Empty;

                if (s.Success)
                {
                    head = $".Silence({s.Groups[1].Value})";
                    swapped = ".Silence(other)";
                    close = WindowClose(lines, i);
                    ctl = s.Groups[1].Value;
                    kind = "静默窗";
                }
                else
                {
                    var f = FlagCtl.Match(lines[i]);

                    if (f.Success)
                    {
                        head = $"Rebuilding.Set({f.Groups[1].Value}, true)";

                        // 第二个参数必须留着：写成 Set(other) 的话站点就消失了，
                        // 违约数不升反降 —— 假红。
                        swapped = "Rebuilding.Set(other, true)";
                        close = RebuildCloseLine(lines, i);
                        ctl = f.Groups[1].Value;
                        kind = "持续标记";
                    }
                }

                if (close <= i)
                {
                    continue;
                }

                // 拿块内第一条被罩住的动作当探针：第八、九道要对它做反向对照。
                // 赋值与集合动作都算（持续标记那几处罩的是重建列表）。
                var write = -1;

                for (var j = i + 1; j < close; j++)
                {
                    var w = WriteProp.Match(lines[j]);
                    var c = CollectionAct.Match(lines[j]);
                    var a = CallWithArgs.Match(lines[j]);

                    if ((w.Success && w.Groups[1].Value == ctl) ||
                        (c.Success && c.Groups[1].Value == ctl &&
                         CollectionNames.Contains(c.Groups[2].Value)) ||
                        (a.Success && !NotACall.Contains(a.Groups[1].Value) &&
                         ArgTargets(a.Groups[2].Value, out var passed) && passed.Contains(ctl)))
                    {
                        write = j;
                        break;
                    }
                }

                if (write < 0)
                {
                    continue;
                }

                jobs.Add((path, i, write, head, swapped, $"{rel}:{i + 1} {kind} {head}"));
            }
        }

        var before = WindowScopeViolationCount(files);
        var missed = new List<string>();

        foreach (var job in jobs)
        {
            // 只换窗的控件：写入、三件套、using / finally 一件都没动。
            var after = MutateCounted(
                job.Path,
                (i, l) => i == job.Line ? l.Replace(job.Head, job.Replaced) : null,
                () => WindowScopeViolationCount(FrameworkFiles()),
                () => SilencedBefore(
                    StripComments(File.ReadAllLines(job.Path)).ToArray(), 0, job.Write) ? 0 : 1);

            if (after[0] <= before)
            {
                missed.Add($"{job.Label}：换掉窗的控件后违约数 {before} → {after[0]}");
            }

            // 反向对照：第八、九道只认 .Silence( 这个串，换控件后仍然判"被罩着"。
            if (after[1] != 0)
            {
                missed.Add($"{job.Label}：第八 / 九道这次不认这个窗了（它们盯的不是「罩在谁身上」）");
            }
        }

        Program.Check(
            $"变异：把真源码里抑制的作用对象换掉（{jobs.Count} 处）都必须多报违约，" +
            "且第八 / 九道始终仍然认这个窗",
            jobs.Count >= 9 && missed.Count == 0,
            (missed.Count == 0 ? null : string.Join(Environment.NewLine, missed) + Environment.NewLine) +
            "进视野的：" + string.Join("、", jobs.Select(j => j.Label)));
    }

    // ── 第十九道：静默窗必须开在<b>自家</b>那张表上 ──────────────────

    /// <summary>第十九道用：开窗那一行开在<b>哪张表</b>上。</summary>
    private static readonly Regex SilenceTable =
        new(@"(\w+)\.Silence\(\s*([A-Za-z_]\w*)", RegexOptions.Compiled);

    /// <summary>
    /// 第十九道契约：静默窗必须开在这个类<b>自己消费的那张回声表</b>上。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>EchoGuard</c> 里 <c>_pending</c> 与 <c>_silenced</c> 都是<b>实例字段</b>——
    /// 静态字段 <c>ValueEcho</c> / <c>TextEcho</c> / <c>SelectionEcho</c> … 各是一张
    /// 独立的表。而 <c>Consume</c> 判回声时第一件事是看
    /// <c>_silenced[control] &gt; 0</c>，也就是<b>只认自己那张表的窗</b>。
    /// </para>
    /// <para>
    /// 于是窗开错表是<b>静默失效</b>：
    /// <c>using (TextEcho.Silence(control)) { control.Maximum = 9; }</c>——
    /// 写 <c>Maximum</c> 会把受控的 <c>Value</c> 夹进新区间（<c>CoerceValue</c>），
    /// 那一发回声走的是 <c>ValueChanged</c> → <c>ValueEcho.Consume</c>；
    /// 而 <c>ValueEcho</c> 的窗<b>没开</b>，<c>TextEcho</c> 的窗开了却永远不会有回声
    /// 落到它身上。结局是 <c>NotExpected</c> → 回调出去 → 抖动。
    /// </para>
    /// <para>
    /// <b>判据</b>：取窗所在的那个类，收集它 <c>Consume</c> 用的表——<c>Consume</c>
    /// 是"接"的那一侧，回声回来走的就是它；类里没有 <c>Consume</c> 时退回
    /// <c>Expect</c> 的集合。窗开的表必须落在这个集合里。
    /// </para>
    /// <para>
    /// <b>与第十八道的分工</b>：第十八道比对窗的<b>控件参数</b>（罩在谁身上），
    /// 这一道比对窗的<b>表名</b>（开在谁家）。两个维度独立——只换表名不影响前者。
    /// </para>
    /// <para>
    /// <b>认不出的边界（不假装能拦）</b>：按<b>类</b>切分，所以一个类里有多张表时，
    /// 只要窗开在其中任何一张被 <c>Consume</c> 的表上就放行（当前源码每个类只有一张）。
    /// 另外它不判断"窗里那一写到底会扰动哪个受控属性"——那一层靠类级归属兜。
    /// </para>
    /// </remarks>
    private static void SilenceWindowsUseTheirOwnTable()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            Program.Check("定位到框架源码（第十九道）", false, "找不到 Reactor.uwp");
            return;
        }

        var parsed = files
            .Select(p => (Path: p, Lines: StripComments(File.ReadAllLines(p)).ToArray()))
            .ToList();

        var sites = parsed.Sum(f => f.Lines.Count(l => SilenceTable.IsMatch(l)));
        var violations = new List<string>();

        foreach (var f in parsed)
        {
            foreach (var v in SilenceTableViolations(f.Lines))
            {
                violations.Add($"{Relative(f.Path)}:{v}");
            }
        }

        Program.Check(
            $"定位到静默窗（扫描 {files.Count} 个文件：{sites} 处）",
            sites >= 5,
            "命中数骤降 = 改了正则或换了写法，这条契约正在悄悄失聪");

        Program.Check(
            $"静默窗都开在自家那张表上（实测 {violations.Count} 处不是）",
            violations.Count == 0,
            violations.Count == 0
                ? null
                : "_silenced 是每表一份 —— 开错表 = 那一发回声根本没被罩住，照常回调出去："
                  + Environment.NewLine + string.Join(Environment.NewLine, violations));

        Program.Check(
            "合成样本：窗开在本类 Consume 的那张表上 → 不报警",
            SilenceTableViolations(DemoSilence(DemoSilenceFlaw.None)).Count == 0,
            "最常见的写法被判违约 → 真源码里 5 处窗会被误报");

        Program.Check(
            "合成样本：窗开在别家 handler 的表上 → 必须报警",
            SilenceTableViolations(DemoSilence(DemoSilenceFlaw.ForeignTable)).Count == 1,
            "开错表却照样绿 —— 这条契约是摆设");

        Program.Check(
            "合成样本：窗开在本类只 Expect 不 Consume 的表上 → 必须报警",
            SilenceTableViolations(DemoSilence(DemoSilenceFlaw.ExpectOnlyTable)).Count == 1,
            "回声回来走的是 Consume 那张表，光登记不算数");

        Program.Check(
            "合成样本：窗所在的类根本不碰任何回声表 → 必须报警",
            SilenceTableViolations(DemoSilence(DemoSilenceFlaw.NoOwner)).Count == 1,
            "无主的窗永远罩不到任何回声，是死代码");

        MutationsOfRealSilenceTables();
    }

    /// <summary>第十九道用：静默窗开在<b>不是自家</b>的表上的地方。</summary>
    private static List<string> SilenceTableViolations(IReadOnlyList<string> lines)
    {
        var result = new List<string>();

        foreach (var span in ClassSpans(lines))
        {
            var (own, any) = OwnTables(lines, span.Start, span.End);

            for (var i = span.Start; i <= Math.Min(span.End, lines.Count - 1); i++)
            {
                var s = SilenceTable.Match(lines[i]);

                if (!s.Success || own.Contains(s.Groups[1].Value))
                {
                    continue;
                }

                result.Add(any
                    ? $"第 {i + 1} 行  窗开在 {s.Groups[1].Value} 上，而这个类的回声走的是 "
                      + $"{string.Join("、", own)} —— 后者没开窗，罩不住"
                    : $"第 {i + 1} 行  {s.Groups[1].Value}.Silence({s.Groups[2].Value})"
                      + " 所在的类既不登记也不消费任何回声表 —— 这一发永远不会有回声落进来");
            }
        }

        return result;
    }

    /// <summary>
    /// 第十九道用：第 <paramref name="start"/> ~ <paramref name="end"/> 行那个类
    /// 自己消费（没有 <c>Consume</c> 时退回登记）的回声表。
    /// </summary>
    private static (SortedSet<string> Own, bool Any) OwnTables(
        IReadOnlyList<string> lines, int start, int end)
    {
        var consume = new SortedSet<string>(StringComparer.Ordinal);
        var expect = new SortedSet<string>(StringComparer.Ordinal);

        for (var i = start; i <= Math.Min(end, lines.Count - 1); i++)
        {
            foreach (Match m in EchoParty.Matches(lines[i]))
            {
                (string.Equals(m.Groups[2].Value, "Consume", StringComparison.Ordinal)
                    ? consume
                    : expect).Add(m.Groups[1].Value);
            }
        }

        return (consume.Count > 0 ? consume : expect, consume.Count > 0 || expect.Count > 0);
    }

    /// <summary>第 <paramref name="from"/> ~ <paramref name="to"/> 行里第一条作用在 <paramref name="ctl"/> 上的动作（-1 = 没有）。</summary>
    private static int FirstActionOn(IReadOnlyList<string> lines, int from, int to, string ctl)
    {
        for (var j = Math.Max(from, 0); j <= Math.Min(to, lines.Count - 1); j++)
        {
            var w = WriteProp.Match(lines[j]);

            if (w.Success && w.Groups[1].Value == ctl)
            {
                return j;
            }

            var c = CollectionAct.Match(lines[j]);

            if (c.Success && c.Groups[1].Value == ctl &&
                CollectionNames.Contains(c.Groups[2].Value))
            {
                return j;
            }

            var a = CallWithArgs.Match(lines[j]);

            if (a.Success && !NotACall.Contains(a.Groups[1].Value) &&
                ArgTargets(a.Groups[2].Value, out var passed) && passed.Contains(ctl))
            {
                return j;
            }
        }

        return -1;
    }

    private static int SilenceTableViolationCount(IReadOnlyList<string> files) =>
        files.Sum(p => SilenceTableViolations(StripComments(File.ReadAllLines(p)).ToArray()).Count);

    /// <summary>
    /// 变异：把真源码里静默窗的<b>表名</b>换掉，第十九道必须报，
    /// 而第八 / 九道（只认 <c>.Silence(</c> 这个串）与第十八道（只比控件）必须<b>无反应</b>。
    /// </summary>
    private static void MutationsOfRealSilenceTables()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            return;
        }

        var parsed = files
            .Select(p => (Path: p, Lines: StripComments(File.ReadAllLines(p)).ToArray()))
            .ToList();

        // 全树出现过的回声表：拿来当"别家的表"。
        var all = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var f in parsed)
        {
            foreach (var line in f.Lines)
            {
                foreach (Match m in EchoParty.Matches(line))
                {
                    all.Add(m.Groups[1].Value);
                }
            }
        }

        var jobs = new List<(string Path, int Line, int Write, string Head, string Swapped,
            string Label)>();

        foreach (var f in parsed)
        {
            var rel = Relative(f.Path);

            foreach (var span in ClassSpans(f.Lines))
            {
                var (own, _) = OwnTables(f.Lines, span.Start, span.End);
                var foreign = string.Empty;

                foreach (var t in all)
                {
                    if (!own.Contains(t))
                    {
                        foreign = t;
                        break;
                    }
                }

                if (foreign.Length == 0)
                {
                    continue;
                }

                for (var i = span.Start; i <= Math.Min(span.End, f.Lines.Length - 1); i++)
                {
                    var s = SilenceTable.Match(f.Lines[i]);

                    if (!s.Success)
                    {
                        continue;
                    }

                    var ctl = s.Groups[2].Value;
                    var close = WindowClose(f.Lines, i);
                    var write = close > i ? FirstActionOn(f.Lines, i + 1, close - 1, ctl) : -1;

                    if (write < 0)
                    {
                        continue;
                    }

                    var head = s.Groups[1].Value + ".Silence(";
                    var label = $"{rel}:{i + 1} {s.Groups[1].Value}.Silence({ctl})";

                    // 方向一：换成一个真实存在、但本类不消费的表（复制粘贴改一半的典型）。
                    jobs.Add((f.Path, i, write, head, foreign + ".Silence(",
                        $"{label} → {foreign}"));

                    // 方向二：换成一个压根不存在的表（改名漏了一处）。
                    jobs.Add((f.Path, i, write, head, "NopeEcho.Silence(",
                        $"{label} → NopeEcho"));
                }
            }
        }

        var before = SilenceTableViolationCount(files);
        var missed = new List<string>();

        foreach (var job in jobs)
        {
            // 只换窗的表名：控件参数、写入、using / finally 一件都没动。
            var after = MutateCounted(
                job.Path,
                (i, l) => i == job.Line ? l.Replace(job.Head, job.Swapped) : null,
                () => SilenceTableViolationCount(FrameworkFiles()),
                () => WindowScopeViolationCount(FrameworkFiles()),
                () => SilencedBefore(
                    StripComments(File.ReadAllLines(job.Path)).ToArray(), 0, job.Write) ? 0 : 1);

            if (after[0] <= before)
            {
                missed.Add($"{job.Label}：换掉窗的表后违约数 {before} → {after[0]}");
            }

            // 反向对照一：第十八道只比控件参数，换表名不影响它。
            if (after[1] != 0)
            {
                missed.Add($"{job.Label}：第十八道这次报了（它盯的不是「开在哪张表上」）");
            }

            // 反向对照二：第八、九道只认 .Silence( 这个串，换表名后仍然判"被罩着"。
            if (after[2] != 0)
            {
                missed.Add($"{job.Label}：第八 / 九道这次不认这个窗了");
            }
        }

        Program.Check(
            $"变异：把真源码里静默窗的表名换掉（{jobs.Count} 处）都必须多报违约，" +
            "且第八 / 九 / 十八道始终无反应",
            jobs.Count >= 10 && missed.Count == 0,
            (missed.Count == 0 ? null : string.Join(Environment.NewLine, missed) + Environment.NewLine) +
            "进视野的：" + string.Join("、", jobs.Select(j => j.Label)));
    }

    /// <summary>第十九道用：合成样本的几种坏法。</summary>
    private enum DemoSilenceFlaw
    {
        /// <summary>窗开在本类 <c>Consume</c> 的那张表上（正确写法）。</summary>
        None,

        /// <summary>窗开在别家 handler 的表上。</summary>
        ForeignTable,

        /// <summary>窗开在本类只 <c>Expect</c> 不 <c>Consume</c> 的那张表上。</summary>
        ExpectOnlyTable,

        /// <summary>窗所在的类既不登记也不消费任何回声表。</summary>
        NoOwner,
    }

    // ── 第二十道：闸门判完之后必须真的<b>拦下来</b> ──────────────────

    /// <summary>第二十道用：判完闸门的那一行。</summary>
    private static readonly Regex SuppressCall =
        new(@"SelectionGate\.Suppress\(", RegexOptions.Compiled);

    /// <summary>
    /// 第二十道契约：<c>SelectionGate.Suppress(verdict)</c> 判成"该吞"之后，
    /// 这个块必须<b>直接退出</b>——不能只记一行日志就往下走。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>这一道盯的是闸门那一半，第十四道盯的是回声那一半。</b>
    /// 第十四道的判据要求"以 <c>if (</c> 开头 <b>且</b> 行里有 <c>.Consume(</c>"——
    /// <c>if (SelectionGate.Suppress(verdict))</c> 这一行<b>没有 <c>Consume</c></b>，
    /// 所以它从来没进过第十四道的视野（契约里 <c>Suppress</c> 这个 token 出现 <b>0 次</b>）。
    /// </para>
    /// <para>
    /// 而把这一半做废的代价是<b>中间态泄漏</b>：闸门吞的是
    /// <c>NotReady</c>（模板没就位）、<c>Rebuilding</c>（整批换 items）、
    /// <c>CancelTransient</c>（取消选中那一发）、<c>Echo</c> 四类。
    /// 判了却不拦，这四类就<b>原样回调给用户</b> → setState → 重渲染 →
    /// 把用户刚选中的值拽回去。表现就是抖动、以及"点了没反应"里最难查的那一类。
    /// </para>
    /// <para>
    /// <b>判据</b>：以 <c>if (</c> 开头且含 <c>SelectionGate.Suppress(</c> 的行，
    /// 它的块体内必须有一句<b>直接属于这个块</b>的 <c>return</c>——
    /// 嵌在更里层的 <c>if</c> 里<b>不算</b>：那个 <c>if</c> 不满足时照样往下走。
    /// </para>
    /// </remarks>
    private static void GateVerdictIsEnforced()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            Program.Check("定位到框架源码（第二十道）", false, "找不到 Reactor.uwp");
            return;
        }

        var parsed = files
            .Select(p => (Path: p, Lines: StripComments(File.ReadAllLines(p)).ToArray()))
            .ToList();

        var sites = parsed.Sum(f => f.Lines.Count(l => SuppressCall.IsMatch(l)));
        var violations = new List<string>();

        foreach (var f in parsed)
        {
            foreach (var v in VerdictBlockViolations(f.Lines))
            {
                violations.Add($"{Relative(f.Path)}:{v}");
            }
        }

        Program.Check(
            $"定位到闸门判完的那一句（扫描 {files.Count} 个文件：{sites} 处）",
            sites >= 3,
            "命中数骤降 = 改了正则或换了写法，这条契约正在悄悄失聪");

        Program.Check(
            $"判成“该吞”之后都真的退出了（实测 {violations.Count} 处没有）",
            violations.Count == 0,
            violations.Count == 0
                ? null
                : "中间态（未就绪 / 重建中 / 取消选中 / 回声）会原样回调给用户："
                  + Environment.NewLine + string.Join(Environment.NewLine, violations));

        Program.Check(
            "合成样本：块里直接 return → 不报警",
            VerdictBlockViolations(DemoGate(DemoGateFlaw.None)).Count == 0,
            "最常见的写法被判违约 → 真源码里 3 处闸门会被误报");

        Program.Check(
            "合成样本：只记日志、不退出 → 必须报警",
            VerdictBlockViolations(DemoGate(DemoGateFlaw.NoReturn)).Count == 1,
            "判了却不拦却照样绿 —— 这条契约是摆设");

        Program.Check(
            "合成样本：return 只嵌在里层的 if 里 → 必须报警",
            VerdictBlockViolations(DemoGate(DemoGateFlaw.NestedOnlyReturn)).Count == 1,
            "里层 if 不满足时照样往下走 —— 这是最容易骗过“块里有没有 return”的形状");

        Program.Check(
            "合成样本：两个闸门块、只坏一个 → 只报一次（按站点算，不是按方法算）",
            VerdictBlockViolations(DemoGate(DemoGateFlaw.TwoBlocksOneBroken)).Count == 1,
            "按方法做包含判断会把好的那块也算进去 —— 违约数对不上就说明判据糊了");

        MutationsOfRealVerdictBlocks();
    }

    /// <summary>第二十道用：判成"该吞"却没有<b>直接退出</b>的地方。</summary>
    private static List<string> VerdictBlockViolations(IReadOnlyList<string> lines)
    {
        var result = new List<string>();

        for (var i = 0; i < lines.Count; i++)
        {
            if (!SuppressCall.IsMatch(lines[i]) ||
                !lines[i].TrimStart().StartsWith("if (", StringComparison.Ordinal))
            {
                continue;
            }

            if (BlockExitLine(lines, i) < 0)
            {
                result.Add($"第 {i + 1} 行  判完闸门（{lines[i].Trim()}）之后没有直接退出"
                    + " —— 未就绪 / 重建中 / 取消选中这些中间态会照样回调出去");
            }
        }

        return result;
    }

    /// <summary>
    /// 第 <paramref name="index"/> 行那个 <c>if</c> 的块体内，
    /// <b>直接属于这个块</b>的那句 <c>return</c> 的行号（-1 = 没有）。
    /// </summary>
    private static int BlockExitLine(IReadOnlyList<string> lines, int index)
    {
        var depth = 0;
        var started = false;

        for (var j = index; j < Math.Min(lines.Count, index + 120); j++)
        {
            var delta = lines[j].Count(c => c == '{') - lines[j].Count(c => c == '}');
            var before = depth;
            depth += delta;

            if (!started)
            {
                if (delta > 0)
                {
                    started = true;
                }

                continue;
            }

            if (depth <= 0)
            {
                break;
            }

            // 只认<b>深度 1</b>、且这一行<b>以 return 起头</b>的：
            // 再深一层的那个 if 不满足时照样往下走；`if (x) return;` 也是条件退出，
            // 不算"判了就拦"。收紧到"以 return 起头"之后，`if (false) return;`
            // 这种单行形式才骗不过去（见 MutationsOfRealVerdictBlocks 方向二）。
            if (before == 1 && lines[j].TrimStart().StartsWith("return", StringComparison.Ordinal))
            {
                return j;
            }
        }

        return -1;
    }

    private static int VerdictBlockViolationCount(IReadOnlyList<string> files) =>
        files.Sum(p => VerdictBlockViolations(StripComments(File.ReadAllLines(p)).ToArray()).Count);

    /// <summary>
    /// 变异：把真源码里闸门那一半做废，第二十道必须报，
    /// 而第十四道（只认 <c>.Consume(</c> 那一行）必须<b>无反应</b>。
    /// </summary>
    private static void MutationsOfRealVerdictBlocks()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            return;
        }

        var jobs = new List<(string Path, int Line, int Exit, string Label)>();

        foreach (var path in files)
        {
            var lines = StripComments(File.ReadAllLines(path)).ToArray();
            var rel = Relative(path);

            for (var i = 0; i < lines.Length; i++)
            {
                if (!SuppressCall.IsMatch(lines[i]) ||
                    !lines[i].TrimStart().StartsWith("if (", StringComparison.Ordinal))
                {
                    continue;
                }

                // 已经在报警的不需要再变异。
                var exit = BlockExitLine(lines, i);

                if (exit < 0)
                {
                    continue;
                }

                jobs.Add((path, i, exit, $"{rel}:{i + 1}"));
            }
        }

        var before = VerdictBlockViolationCount(files);
        var missed = new List<string>();

        foreach (var job in jobs)
        {
            // 方向一：把那句 return 换成一行日志 —— 判了却不拦。
            var after = MutateCounted(
                job.Path,
                (i, l) => i == job.Exit ? Indent(l) + "ReactorLog.Gate(\"mutated\");" : null,
                () => VerdictBlockViolationCount(FrameworkFiles()),
                () => ConsumeViolationCount(FrameworkFiles()));

            if (after[0] <= before)
            {
                missed.Add($"{job.Label}：抽掉 return 后违约数 {before} → {after[0]}");
            }

            // 反向对照：第十四道只认 .Consume( 那一行，这块它没有看。
            if (after[1] != 0)
            {
                missed.Add($"{job.Label}：第十四道这次报了（它盯的不是「闸门判完有没有拦」）");
            }

            // 方向二：把那句 return 降级成条件退出 —— `if (false) return;`
            // 看着"块里明明有 return"，其实拦不住。
            // （不能用"把条件换成恒假"当方向二：那样 `SelectionGate.Suppress(`
            //   这个串没了，站点自己消失，违约数不升反平 —— 第十八道记过的同一个陷阱。）
            var swapped = MutateCounted(
                job.Path,
                (i, l) => i == job.Exit ? Indent(l) + "if (false) return;" : null,
                () => VerdictBlockViolationCount(FrameworkFiles()),
                () => ConsumeViolationCount(FrameworkFiles()));

            if (swapped[0] <= before)
            {
                missed.Add($"{job.Label}：return 降级成条件退出后违约数 {before} → {swapped[0]}");
            }

            if (swapped[1] != 0)
            {
                missed.Add($"{job.Label}：第十四道这次报了（它盯的不是「闸门判完有没有拦」）");
            }
        }

        Program.Check(
            $"变异：把真源码里闸门那一半做废（{jobs.Count} 处 × 2 个方向）都必须多报违约，" +
            "且第十四道始终无反应",
            jobs.Count >= 3 && missed.Count == 0,
            (missed.Count == 0 ? null : string.Join(Environment.NewLine, missed) + Environment.NewLine) +
            "进视野的：" + string.Join("、", jobs.Select(j => j.Label)));
    }

    /// <summary>第二十道用：合成样本的几种坏法。</summary>
    private enum DemoGateFlaw
    {
        /// <summary>块里直接 <c>return</c>（正确写法）。</summary>
        None,

        /// <summary>只记日志，不退出。</summary>
        NoReturn,

        /// <summary><c>return</c> 只嵌在里层的 <c>if</c> 里。</summary>
        NestedOnlyReturn,

        /// <summary>两个闸门块，只坏掉一个。</summary>
        TwoBlocksOneBroken,
    }

    /// <summary>合成样本：一段闸门，按 <paramref name="flaw"/> 让它判了不拦。</summary>
    private static List<string> DemoGate(DemoGateFlaw flaw)
    {
        var lines = new List<string>
        {
            "internal sealed class DemoGateHandler",
            "{",
            "    private static void Dispatch(DemoCombo control, Action<int>? callback)",
            "    {",
            // 出处写全：这样这份样本同时是第二十五道的健康样本（判据见那条）。
            "        var verdict = SelectionGate.Decide(",
            "            SelectionArgs.SelectedSomething(args),",
            "            ReadyGate.IsReady(control),",
            "            Rebuilding.TryGetValue(control, out var busy) && busy);",
            string.Empty,
        };

        lines.AddRange(GateBlock(
            noReturn: flaw == DemoGateFlaw.NoReturn,
            nestedOnly: flaw == DemoGateFlaw.NestedOnlyReturn));

        if (flaw == DemoGateFlaw.TwoBlocksOneBroken)
        {
            // 好的那块不能因为旁边有个坏的就被算进去。
            lines.AddRange(GateBlock(noReturn: false, nestedOnly: false));
            lines.AddRange(GateBlock(noReturn: true, nestedOnly: false));
        }

        lines.AddRange(new[] { "        callback?.Invoke(control.SelectedIndex);", "    }", "}" });

        return lines;
    }

    /// <summary>第二十道用：合成出一段 <c>if (SelectionGate.Suppress(verdict)) { … }</c>。</summary>
    private static List<string> GateBlock(bool noReturn, bool nestedOnly)
    {
        var block = new List<string>
        {
            "        if (SelectionGate.Suppress(verdict))",
            "        {",
            "            ReadyStats.Suppressed++;",
        };

        if (nestedOnly)
        {
            block.AddRange(new[]
            {
                "            if (SelectionGate.ShouldRestoreAfterSuppress(verdict))",
                "            {",
                "                ReactorLog.Gate(\"纠正\");",
                "                return;",
                "            }",
            });
        }
        else if (!noReturn)
        {
            block.AddRange(new[] { "            ReactorLog.Gate(\"吞\");", "            return;" });
        }
        else
        {
            block.Add("            ReactorLog.Gate(\"吞\");");
        }

        block.AddRange(new[] { "        }", string.Empty });

        return block;
    }

    // ── 第二十五道：这一发该不该放行，只能问那一份判据 ──────────────

    /// <summary>第二十五道用：不许直接拿就绪 / 重建状态做分支的<b>分支行</b>形状。</summary>
    private static readonly Regex BranchOnReadiness =
        new(@"^\s*(?:\}\s*)?(?:else\s+)?(?:if|while|for)\s*\(", RegexOptions.Compiled);

    /// <summary>第二十五道用：共用判据的调用点。</summary>
    private static readonly Regex DecideCall =
        new(@"SelectionGate\.Decide\(", RegexOptions.Compiled);

    /// <summary>第二十五道用：<c>SelectionGate.Suppress(&lt;变量&gt;)</c>，取出那个变量名。</summary>
    private static readonly Regex SuppressOnVerdict =
        new(@"SelectionGate\.Suppress\(\s*([A-Za-z_]\w*)\s*\)", RegexOptions.Compiled);

    private const string ReadyQuery = "ReadyGate.IsReady(";
    private const string RebuildQuery = "Rebuilding.TryGetValue(";

    /// <summary>
    /// 第二十五道契约：事件侧"该不该放行"这一问，<b>只许出自 <c>SelectionGate.Decide</c></b>。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>这一道盯的不是"拦没拦"，是"依据谁判的"。</b>第二十道要求闸门块必须退出，
    /// 它对"闸门凭什么说该吞"完全无感——手写三行 <c>if</c> 链、只要最后一行是
    /// <c>return</c>，第二十道就一路绿灯。而漂移恰恰长在这种地方：
    /// 同一套判据在两处手写，一处补了 <c>CancelTransient</c>、另一处没补，
    /// 表现就是"ComboBox 上点了没反应已经修好了，NavigationView 上周复现"。
    /// 本仓库真有过这一份（<c>official-parity.md</c> §C3）：
    /// <c>NavigationView</c> 的两个 trampoline 各手写一条链，比共用路径少了
    /// <c>Reason</c> 归因、少了 <c>ReadyStats.Suppressed</c> 计数，
    /// 也少接了 <c>ShouldRestoreAfterSuppress</c> 那一套。
    /// </para>
    /// <para>
    /// <b>三条判据，都是形状判据，都能被变异自证：</b>
    /// </para>
    /// <list type="number">
    ///   <item><b>不许手写分支。</b>分支行（<c>if (</c> / <c>while (</c> …）里出现
    ///           <c>ReadyGate.IsReady(</c> 或 <c>Rebuilding.TryGetValue(</c> 就是违约。
    ///           这两问只有作为 <c>Decide</c> 的<b>实参</b>出现才合法。</item>
    ///   <item><b>实参不许是常量。</b>每个 <c>Decide</c> 调用必须看得见那两问
    ///           （<c>ReadyGate.IsReady(</c> 或具名豁免 <c>isReady:</c>；重建同理），
    ///           且位置实参里不许把"就绪 / 重建"那两格写成裸 <c>true</c> / <c>false</c>。
    ///           <b>豁免必须写明是豁免</b>——<c>isReady: true</c> 这种具名写法放行
    ///           （<c>Handlers.Selectors.cs</c> 就靠它：泛型 <c>Selector</c> 没有
    ///           模板闸门，"未就绪"在那儿不是一个可问的问题），
    ///           而把位置实参悄悄换成 <c>true</c> 是"摘掉这一问"，不是豁免。</item>
    ///   <item><b>判定结果只能出自 <c>Decide</c>。</b>每个
    ///           <c>if (SelectionGate.Suppress(v))</c> 上方必须有
    ///           <c>v = SelectionGate.Decide(</c>；每个 <c>Suppress</c> 站点配一个
    ///           <c>Decide</c> 站点（按文件对）。绕过它直接
    ///           <c>verdict = SelectionVerdict.Xxx</c> 拼结果，等于把判据 fork 出去。</item>
    /// </list>
    /// <para>
    /// 口径只取 <c>Internal/Handlers.*.cs</c>：这三条说的是<b>事件侧</b>的放行判断。
    /// 判据本体（<c>SelectionGate.cs</c>）与 <c>ReadyGate</c> 内部当然要看状态，
    /// 把它们卷进来只会让这条契约第一天就红着。
    /// </para>
    /// </remarks>
    private static void GateJudgedFromOneSource()
    {
        var files = SourceFiles();

        if (files.Count == 0)
        {
            Program.Check("定位到 handler 源码（第二十五道）", false, "找不到 Reactor.uwp/Internal/Handlers.*.cs");
            return;
        }

        var parsed = files
            .Select(p => (Path: p, Lines: StripComments(File.ReadAllLines(p))))
            .ToList();

        var decided = parsed.Sum(f => f.Lines.Count(l => DecideCall.IsMatch(l)));
        var gated = parsed.Sum(f => GateBlockStarts(f.Lines).Count);

        var violations = new List<string>();

        foreach (var f in parsed)
        {
            foreach (var v in VerdictSourceViolations(f.Lines))
            {
                violations.Add($"{Relative(f.Path)}  {v}");
            }

            // 按文件配对：只看全树相等会被两处反向误差抵掉。
            var d = f.Lines.Count(l => DecideCall.IsMatch(l));
            var s = GateBlockStarts(f.Lines).Count;

            if (d != s)
            {
                violations.Add($"{Relative(f.Path)}  共用判据调用 {d} 次、闸门块 {s} 处对不上"
                    + " —— 有一处的判定结果不是出自 SelectionGate.Decide");
            }
        }

        Program.Check(
            $"定位到事件侧放行判断（扫描 {files.Count} 个文件：判据 {decided} 处 / 闸门 {gated} 处）",
            decided >= 6 && decided == gated,
            "命中数骤降或两半对不上 = 有人绕开了共用判据，或这条契约正在悄悄失聪");

        Program.Check(
            $"“该不该放行”全部出自同一份判据（实测 {violations.Count} 处违约）",
            violations.Count == 0,
            violations.Count == 0
                ? null
                : string.Join(Environment.NewLine, violations));

        Program.Check(
            "合成样本：判据走共用路径 → 不报警",
            VerdictSourceViolations(GateSource(GateSourceFlaw.None)).Count == 0,
            "健康写法也被判违约 → 这条契约会在下一次改 handler 时挡住所有人");

        Program.Check(
            "合成样本：手写 if 链判就绪 → 必须报警",
            VerdictSourceViolations(GateSource(GateSourceFlaw.InlineBranch)).Count == 1,
            "手写链也照样绿 —— 判据分叉从此无人知晓");

        Program.Check(
            "合成样本：具名豁免 isReady: true → 不报警",
            VerdictSourceViolations(GateSource(GateSourceFlaw.NamedExemption)).Count == 0,
            "把写明了的豁免也判成违约 → Handlers.Selectors.cs 立刻红，"
            + "而它的豁免是有理由的（泛型 Selector 没有模板闸门）");

        Program.Check(
            "合成样本：就绪那一格换成裸 true → 必须报警",
            VerdictSourceViolations(GateSource(GateSourceFlaw.ConstantReady)).Count == 1,
            "悄悄摘掉一问（位置实参写成常量）与写明豁免长得一样，但后果相反："
            + "未就绪期间的事件会原样回调出去");

        Program.Check(
            "合成样本：判定结果自己拼枚举 → 必须报警",
            VerdictSourceViolations(GateSource(GateSourceFlaw.VerdictHandRolled)).Count == 1,
            "Suppress 吃的值没有出处 —— 这就是把判据 fork 到 handler 里");

        Program.Check(
            "合成样本：两处闸门、只坏一处 → 只报一次（按站点算）",
            VerdictSourceViolations(GateSource(GateSourceFlaw.TwoBlocksOneBroken)).Count == 1,
            "按方法算会把好的那处一起数进去 —— 违约数对不上就说明判据糊了");

        MutationsOfRealVerdictSources();
    }

    /// <summary>第二十五道用：闸门块起始行（<c>if (</c> 起头且调用 <c>SelectionGate.Suppress</c>）。</summary>
    private static List<int> GateBlockStarts(IReadOnlyList<string> lines)
    {
        var result = new List<int>();

        for (var i = 0; i < lines.Count; i++)
        {
            if (SuppressCall.IsMatch(lines[i]) &&
                lines[i].TrimStart().StartsWith("if (", StringComparison.Ordinal))
            {
                result.Add(i);
            }
        }

        return result;
    }

    /// <summary>
    /// 第二十五道用：列出"放行判断不再出自那一份判据"的地方。
    /// </summary>
    private static List<string> VerdictSourceViolations(IReadOnlyList<string> lines)
    {
        var result = new List<string>();

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];

            // 判据一：状态查询只许当实参，不许当分支条件。
            if (BranchOnReadiness.IsMatch(line) &&
                (line.Contains(ReadyQuery, StringComparison.Ordinal) ||
                 line.Contains(RebuildQuery, StringComparison.Ordinal)))
            {
                result.Add($"第 {i + 1} 行  手写状态分支（{line.Trim()}）"
                    + " —— 该不该放行只能问 SelectionGate.Decide；Reason 归因、Suppressed 计数、"
                    + "ShouldRestoreAfterSuppress 都只长在共用路径上");
                continue;
            }

            if (!DecideCall.IsMatch(line))
            {
                continue;
            }

            var end = CallEndLine(lines, i);

            if (end < 0)
            {
                result.Add($"第 {i + 1} 行  SelectionGate.Decide( 的括号在本文件里没闭合（第 25 道读不动它）");
                continue;
            }

            var span = string.Concat(lines.Skip(i).Take(end - i + 1));
            var args = TopLevelArguments(lines, i, end);

            foreach (var (query, label, exemption, slot) in new[]
            {
                (ReadyQuery, "未就绪", "isReady:", 1),
                (RebuildQuery, "items 重建中", "isRebuilding:", 2),
            })
            {
                // 这一问必须<b>看得见</b>：真查询，或者写明了的具名豁免。
                if (!span.Contains(query, StringComparison.Ordinal) &&
                    !span.Contains(exemption, StringComparison.Ordinal))
                {
                    result.Add($"第 {i + 1} 行  Decide 里没有“{label}”这一问"
                        + $"（既没有 {query}，也没有具名豁免 {exemption}）"
                        + " —— 这一类的中间态会原样回调给用户");
                    continue;
                }

                // `isReady: true` 这种具名豁免是有意的写法，放行；
                // 而位置实参里凭空出现一个裸 true / false，就是把那一问摘掉了。
                // 只看<b>自己那一格</b>：把两格都扫一遍会让"摘掉就绪"这一处
                // 同时被"重建中"那一栏报第二次（合成样本 ConstantReady 真红过一次）。
                if (span.Contains(exemption, StringComparison.Ordinal) ||
                    slot >= args.Count ||
                    args[slot] is not ("true" or "false"))
                {
                    continue;
                }

                result.Add($"第 {i + 1} 行  Decide 的位置实参里“{label}”那一格写成了裸 {args[slot]}"
                    + $" —— 要豁免就写成具名 {exemption} {args[slot]}，别把这一问悄悄摘掉");
            }
        }

        // 判据三：Suppress 吃的那个值必须有出处。
        foreach (var start in GateBlockStarts(lines))
        {
            var name = SuppressOnVerdict.Match(lines[start]).Groups[1].Value;

            if (name.Length == 0)
            {
                // 不是 `Suppress(变量)` 的形状（例如整段内联），交给判据一/二去看。
                continue;
            }

            var source = new Regex($@"(?:var|SelectionVerdict)\s+{Regex.Escape(name)}\s*=");
            var assigned = -1;

            // 窗口 25 行：实测 8 处站点里最远的一跳是 10 行，而 NavigationView 两个
            // trampoline 相隔 34 行。窗口给到 40 就会摸到<b>上一个</b>站点那条 Decide，
            // "把这一处的出处摘掉"这种变异会被上一处的赋值顶掉，报不出来。
            for (var j = start - 1; j >= Math.Max(0, start - 25); j--)
            {
                if (source.IsMatch(lines[j]))
                {
                    assigned = j;
                    break;
                }
            }

            if (assigned < 0 || !DecideCall.IsMatch(lines[assigned]))
            {
                result.Add($"第 {start + 1} 行  闸门吃的 {name} 上方没有 {name} = SelectionGate.Decide("
                    + " —— 判定结果自己拼，等于把判据 fork 进 handler");
            }
        }

        return result;
    }

    /// <summary>
    /// 第 <paramref name="index"/> 行那个调用的收尾行号（括号回到 0 的那一行；-1 = 120 行内没闭合）。
    /// </summary>
    private static int CallEndLine(IReadOnlyList<string> lines, int index)
    {
        var depth = 0;

        for (var j = index; j < Math.Min(lines.Count, index + 120); j++)
        {
            depth += lines[j].Count(c => c == '(') - lines[j].Count(c => c == ')');

            if (depth <= 0)
            {
                // 单行调用（括号就地闭合）也算找到了。
                return j;
            }
        }

        return -1;
    }

    /// <summary>把一个多行调用的实参按<b>顶层逗号</b>切开（嵌套括号里的逗号不算分隔）。</summary>
    private static List<string> TopLevelArguments(IReadOnlyList<string> lines, int head, int end)
    {
        var args = new List<string>();
        var current = new System.Text.StringBuilder();
        var depth = 0;
        var seenOpen = false;

        for (var j = head; j <= end; j++)
        {
            foreach (var c in lines[j])
            {
                if (!seenOpen)
                {
                    if (c == '(')
                    {
                        seenOpen = true;
                    }

                    continue;
                }

                if (c == '(')
                {
                    depth++;

                    if (depth > 1)
                    {
                        current.Append(c);
                    }

                    continue;
                }

                if (c == ')')
                {
                    depth--;

                    if (depth < 0)
                    {
                        args.Add(current.ToString().Trim());
                        return args;
                    }

                    current.Append(c);
                    continue;
                }

                if (c == ',' && depth == 0)
                {
                    args.Add(current.ToString().Trim());
                    current.Clear();
                    continue;
                }

                current.Append(c);
            }
        }

        var tail = current.ToString().Trim();

        if (tail.Length > 0)
        {
            args.Add(tail);
        }

        return args;
    }

    /// <summary>第二十五道用：合成样本的几种坏法。</summary>
    private enum GateSourceFlaw
    {
        /// <summary>判据全部走共用路径（正确写法）。</summary>
        None,

        /// <summary>另外手写一条就绪 <c>if</c> 链。</summary>
        InlineBranch,

        /// <summary>就绪那一格写成具名豁免 <c>isReady: true</c>（合法的豁免写法）。</summary>
        NamedExemption,

        /// <summary>就绪那一格悄悄换成裸 <c>true</c>（摘掉这一问）。</summary>
        ConstantReady,

        /// <summary>判定结果自己拼枚举，不问 <c>Decide</c>。</summary>
        VerdictHandRolled,

        /// <summary>方法里两处闸门，只有第二处坏。</summary>
        TwoBlocksOneBroken,
    }

    /// <summary>第二十五道用：一段共用判据 + 闸门，按 <paramref name="flaw"/> 让它分叉。</summary>
    private static List<string> GateSource(GateSourceFlaw flaw)
    {
        List<string> Gate(string name) =>
        [
            $"        if (SelectionGate.Suppress({name}))",
            "        {",
            "            ReadyStats.Suppressed++;",
            "            ReactorLog.Gate(\"吞\");",
            "            return;",
            "        }",
            string.Empty,
        ];

        var lines = new List<string>
        {
            "internal sealed class DemoVerdictHandler",
            "{",
            "    private static void Dispatch(DemoCombo control, DemoArgs args, Action<int>? callback)",
            "    {",
        };

        lines.AddRange(flaw == GateSourceFlaw.VerdictHandRolled
            ? new[]
            {
                "        var verdict = args.AddedItems.Count == 0",
                "            ? SelectionVerdict.CancelTransient",
                "            : SelectionVerdict.Pass;",
            }
            : new[] { "        var verdict = SelectionGate.Decide(" });

        if (flaw != GateSourceFlaw.VerdictHandRolled)
        {
            lines.Add("            SelectionArgs.SelectedSomething(args),");

            lines.Add(flaw switch
            {
                GateSourceFlaw.NamedExemption => "            isReady: true,",
                GateSourceFlaw.ConstantReady => "            true,",
                _ => "            ReadyGate.IsReady(control),",
            });

            lines.Add("            Rebuilding.TryGetValue(control, out var busy) && busy);");
        }

        lines.Add(string.Empty);
        lines.AddRange(Gate("verdict"));

        if (flaw == GateSourceFlaw.InlineBranch)
        {
            // 手写链：最后一行是 return，所以第二十道看不见它——这一道必须看见。
            lines.AddRange(new[]
            {
                "        if (!ReadyGate.IsReady(control))",
                "        {",
                "            return;",
                "        }",
                string.Empty,
            });
        }

        if (flaw == GateSourceFlaw.TwoBlocksOneBroken)
        {
            // 第二处坏：判定结果直接抄上一次的枚举，不再问 Decide。
            lines.AddRange(new[]
            {
                "        var again = SelectionVerdict.NotReady;",
                string.Empty,
            });
            lines.AddRange(Gate("again"));
        }

        lines.AddRange(new[]
        {
            "        callback?.Invoke(control.SelectedIndex);",
            "    }",
            "}",
        });

        return lines;
    }

    /// <summary>
    /// 变异：把真源码里共用判据的某一格摘掉 / 换成手写分支，第二十五道必须报，
    /// 而第二十道（只看闸门块退没退）必须<b>无反应</b>。
    /// </summary>
    private static void MutationsOfRealVerdictSources()
    {
        var files = SourceFiles();
        var jobs = new List<(string Path, int Head, int Ready, int Rebuild, int Suppress, string Label)>();

        foreach (var path in files)
        {
            var lines = StripComments(File.ReadAllLines(path));

            for (var i = 0; i < lines.Count; i++)
            {
                if (!DecideCall.IsMatch(lines[i]))
                {
                    continue;
                }

                var end = CallEndLine(lines, i);

                if (end < 0)
                {
                    continue;
                }

                var ready = -1;
                var rebuild = -1;

                for (var j = i; j <= end; j++)
                {
                    if (ready < 0 && (lines[j].Contains(ReadyQuery, StringComparison.Ordinal) ||
                                      lines[j].Contains("isReady:", StringComparison.Ordinal)))
                    {
                        ready = j;
                    }

                    if (rebuild < 0 && (lines[j].Contains(RebuildQuery, StringComparison.Ordinal) ||
                                        lines[j].Contains("isRebuilding:", StringComparison.Ordinal)))
                    {
                        rebuild = j;
                    }
                }

                var suppress = -1;

                foreach (var s in GateBlockStarts(lines))
                {
                    if (s > i)
                    {
                        suppress = s;
                        break;
                    }
                }

                jobs.Add((
                    path, i, ready, rebuild, suppress,
                    $"{Relative(path)}:{i + 1}"));
            }
        }

        var missed = new List<string>();
        var baseline = GateSourceViolationCount(SourceFiles());
        var verdictBaseline = VerdictBlockViolationCount(SourceFiles());

        foreach (var job in jobs)
        {
            // 方向一：就绪那一格换成裸 true —— 括号还在、闸门还会退，只有判据少了一问。
            var dropped = MutateCounted(
                job.Path,
                (i, l) => i == job.Ready ? Indent(l) + "true," : null,
                () => GateSourceViolationCount(SourceFiles()),
                () => VerdictBlockViolationCount(SourceFiles()));

            if (dropped[0] <= baseline)
            {
                missed.Add($"{job.Label}：摘掉“未就绪”后违约数 {baseline} → {dropped[0]}");
            }

            if (dropped[1] != verdictBaseline)
            {
                missed.Add($"{job.Label}：第二十道这次有反应（它盯的是拦没拦，不是依据谁判）");
            }

            // 方向二：重建那一格换成裸 false（那一格以 `);` 收尾，替换也要带上收尾）。
            var blind = MutateCounted(
                job.Path,
                (i, l) => i == job.Rebuild ? Indent(l) + "false);" : null,
                () => GateSourceViolationCount(SourceFiles()),
                () => VerdictBlockViolationCount(SourceFiles()));

            if (blind[0] <= baseline)
            {
                missed.Add($"{job.Label}：摘掉“重建中”后违约数 {baseline} → {blind[0]}");
            }

            if (blind[1] != verdictBaseline)
            {
                missed.Add($"{job.Label}：第二十道这次有反应（同上）");
            }

            // 方向三：闸门那一行改成手写分支 —— 判据分叉，而第二十道的站点自己消失了。
            if (job.Suppress >= 0)
            {
                var forked = MutateCounted(
                    job.Path,
                    (i, l) => i == job.Suppress
                        ? Indent(l) + "if (!ReadyGate.IsReady(control))"
                        : null,
                    () => GateSourceViolationCount(SourceFiles()),
                    () => VerdictBlockViolationCount(SourceFiles()));

                if (forked[0] <= baseline)
                {
                    missed.Add($"{job.Label}：闸门换成手写分支后违约数 {baseline} → {forked[0]}");
                }
            }

            // 方向四：判定结果不再出自 Decide —— 出处（判据三）必须断。
            var handRolled = MutateCounted(
                job.Path,
                (i, l) => i == job.Head ? Indent(l) + "var verdict = SelectionVerdict.Pass;" : null,
                () => GateSourceViolationCount(SourceFiles()),
                () => VerdictBlockViolationCount(SourceFiles()));

            if (handRolled[0] <= baseline)
            {
                missed.Add($"{job.Label}：Decide 换成手拼枚举后违约数 {baseline} → {handRolled[0]}");
            }

            if (handRolled[1] != verdictBaseline)
            {
                missed.Add($"{job.Label}：第二十道这次有反应（它不看出处）");
            }
        }

        Program.Check(
            $"变异：把真源码里的共用判据一处一处做废（{jobs.Count} 处 × 4 个方向）都必须多报违约，" +
            "且第二十道无反应",
            jobs.Count >= 6 && missed.Count == 0,
            (missed.Count == 0 ? null : string.Join(Environment.NewLine, missed) + Environment.NewLine) +
            "进视野的：" + string.Join("、", jobs.Select(j => j.Label)));

        Program.Check(
            $"变异结束后第二十五道重新变绿（基线 {baseline} 处违约）",
            baseline == 0 && GateSourceViolationCount(SourceFiles()) == 0,
            "基线本身就不为 0 —— 这条契约现在没有鉴别力");
    }

    /// <summary>第二十五道用：<b>全树</b>（口径同 <see cref="SourceFiles"/>）的违约数。</summary>
    private static int GateSourceViolationCount(IReadOnlyList<string> files) =>
        files.Sum(p => VerdictSourceViolations(StripComments(File.ReadAllLines(p))).Count);

    /// <summary>合成样本：一段静默窗，按 <paramref name="flaw"/> 让它开在别人的表上。</summary>
    private static List<string> DemoSilence(DemoSilenceFlaw flaw)
    {
        var lines = new List<string>
        {
            "internal sealed class DemoSilenceHandler",
            "{",
            "    private static readonly EchoGuard ValueEcho = new();",
            "    private static readonly EchoGuard TextEcho = new();",
            string.Empty,
            "    private static void Patch(DemoSlider control)",
            "    {",
        };

        lines.Add(flaw == DemoSilenceFlaw.ForeignTable
            ? "        using (TextEcho.Silence(control))"
            : "        using (ValueEcho.Silence(control))");

        lines.AddRange(new[]
        {
            "        {",
            "            control.Maximum = 9;",
            "        }",
            string.Empty,
            "        ValueEcho.Expect(control, 3);",
            "        control.Value = 3;",
            "        ValueEcho.CancelIfUnconsumed(control);",
            "    }",
            string.Empty,
            "    private static void OnValueChanged(DemoSlider control)",
            "    {",
        });

        // 只 Expect 不 Consume 那一档：把 Consume 挪到另一张表上。
        lines.Add(flaw == DemoSilenceFlaw.ExpectOnlyTable
            ? "        if (TextEcho.Consume(control, control.Value)) return;"
            : "        if (ValueEcho.Consume(control, control.Value)) return;");

        lines.AddRange(new[] { "    }", "}" });

        if (flaw == DemoSilenceFlaw.NoOwner)
        {
            // 无主那一档：把两张表都摘掉，只剩一个孤零零的窗。
            return lines
                .Where(l => !l.Contains("Echo.Expect(", StringComparison.Ordinal) &&
                            !l.Contains("Echo.Consume(", StringComparison.Ordinal) &&
                            !l.Contains("Echo.CancelIfUnconsumed(", StringComparison.Ordinal))
                .ToList();
        }

        return lines;
    }

    /// <summary>合成样本：一段抑制，按 <paramref name="flaw"/> 让它罩在别的控件上。</summary>
    private static List<string> DemoScope(DemoScopeFlaw flaw)
    {
        var silence = flaw == DemoScopeFlaw.SilenceOtherControl ? "other" : "control";
        var flag = flaw == DemoScopeFlaw.FlagOtherControl ? "other" : "control";

        return new List<string>
        {
            "internal sealed class DemoScopeHandler : ElementHandler<DemoElement, DemoSlider>",
            "{",
            "    private static readonly EchoGuard ValueEcho = new();",
            "    private static readonly WeakTable<DemoSlider, bool> Rebuilding = new();",
            "",
            "    private static void ApplyRange(DemoSlider control, DemoSlider other)",
            "    {",
            $"        using (ValueEcho.Silence({silence}))",
            "        {",
            "            control.Minimum = 0;",
            "            control.Maximum = 100;",
            "        }",
            "",
            $"        Rebuilding.Set({flag}, true);",
            "        try",
            "        {",
            "            control.Items.Clear();",
            "        }",
            "        finally",
            "        {",
            "            Rebuilding.Set(control, false);",
            "        }",
            "    }",
            "}",
        };
    }

    private enum DemoScopeFlaw
    {
        None,

        /// <summary>静默窗开在别的控件上。</summary>
        SilenceOtherControl,

        /// <summary>持续标记开在别的控件上。</summary>
        FlagOtherControl,
    }

    /// <summary>合成样本：一段抑制窗口，按 <paramref name="flaw"/> 把"关"弄坏。</summary>
    private static List<string> DemoWindow(DemoWindowFlaw flaw)
    {
        var lines = new List<string>
        {
            "internal sealed class DemoWindowHandler : ElementHandler<DemoElement, DemoSlider>",
            "{",
            "    private static readonly EchoGuard ValueEcho = new();",
            "    private static readonly WeakTable<DemoSlider, bool> Rebuilding = new();",
            "",
            "    private static void ApplyRange(DemoSlider control)",
            "    {",
        };

        // 静默窗那一半：写入必须在窗内（第八 / 九道的判据要靠它）。
        if (flaw == DemoWindowFlaw.SilenceNotDisposed)
        {
            lines.Add("        ValueEcho.Silence(control);");
            lines.Add("        {");
        }
        else
        {
            lines.Add("        using (ValueEcho.Silence(control))");
            lines.Add("        {");
        }

        lines.Add("            control.Minimum = 0;");
        lines.Add("            control.Maximum = 100;");
        lines.Add("        }");

        // 持续标记那一半。
        switch (flaw)
        {
            case DemoWindowFlaw.None:
                lines.Add("        Rebuilding.Set(control, true);");
                lines.Add("        try");
                lines.Add("        {");
                lines.Add("            control.Items.Clear();");
                lines.Add("        }");
                lines.Add("        finally");
                lines.Add("        {");
                lines.Add("            Rebuilding.Set(control, false);");
                lines.Add("        }");
                break;

            case DemoWindowFlaw.FlagClosedOutsideFinally:
                lines.Add("        Rebuilding.Set(control, true);");
                lines.Add("        try");
                lines.Add("        {");
                lines.Add("            control.Items.Clear();");
                lines.Add("            Rebuilding.Set(control, false);");
                lines.Add("        }");
                lines.Add("        finally");
                lines.Add("        {");
                lines.Add("        }");
                break;

            case DemoWindowFlaw.FlagClosedInCatch:
                lines.Add("        Rebuilding.Set(control, true);");
                lines.Add("        try");
                lines.Add("        {");
                lines.Add("            control.Items.Clear();");
                lines.Add("        }");
                lines.Add("        catch");
                lines.Add("        {");
                lines.Add("            Rebuilding.Set(control, false);");
                lines.Add("        }");
                break;

            default:
                lines.Add("        Rebuilding.Set(control, true);");
                lines.Add("        try");
                lines.Add("        {");
                lines.Add("            control.Items.Clear();");
                lines.Add("        }");
                lines.Add("        finally");
                lines.Add("        {");
                lines.Add("            Rebuilding.Set(control, false);");
                lines.Add("        }");
                break;
        }

        lines.Add("    }");
        lines.Add("}");

        return lines;
    }

    private enum DemoWindowFlaw
    {
        None,

        /// <summary>静默窗没包 <c>using</c>：<c>Dispose</c> 不会被调用，窗永久开着。</summary>
        SilenceNotDisposed,

        /// <summary>标记在正常路径上关：中间一抛异常就永久留着。</summary>
        FlagClosedOutsideFinally,

        /// <summary>标记关在 <c>catch</c>：正常返回时根本不关。</summary>
        FlagClosedInCatch,
    }

    /// <summary>
    /// 第十五 / 十八道用：合成<b>存起来的窗</b>（<c>EchoGuard.SilenceAll</c> 那一类）。
    /// </summary>
    /// <remarks>
    /// 三段各管一段：<b>关没关</b>归第十五道，<b>罩在谁身上</b>归第十八道。
    /// 所以 <see cref="DemoStoredFlaw.NeverDisposed"/> 只有十五道该报、
    /// <see cref="DemoStoredFlaw.OtherControl"/> 只有十八道该报——两条都报才是重复防线。
    /// </remarks>
    private static List<string> DemoStoredWindow(DemoStoredFlaw flaw)
    {
        var ctl = flaw == DemoStoredFlaw.OtherControl ? "target" : "control";

        var lines = new List<string>
        {
            "internal sealed class DemoBroadcastGuard",
            "{",
            "    public static IDisposable SilenceAll(object control)",
            "    {",
            "        var target = new object();",
            "        var windows = new SilentWindow[2];",
            "        for (var i = 0; i < 2; i++)",
            "        {",
            $"            windows[i] = live[i].Silence({ctl});",
            "        }",
            "",
            "        return new DemoHandle(windows);",
            "    }",
            "",
            "    private sealed class DemoHandle",
            "    {",
            "        private SilentWindow[] _windows;",
            "",
            "        public DemoHandle(SilentWindow[] windows) => _windows = windows;",
            "",
        };

        switch (flaw)
        {
            // 关窗那一句压根没有：这批窗永久开着。
            case DemoStoredFlaw.NeverDisposed:
                break;

            // Dispose 在，关的却是别的东西——这批窗照样永久开着。
            case DemoStoredFlaw.DisposesSomethingElse:
                lines.Add("        public void Dispose()");
                lines.Add("        {");
                lines.Add("            foreach (var handle in _others)");
                lines.Add("            {");
                lines.Add("                handle.Dispose();");
                lines.Add("            }");
                lines.Add("        }");
                break;

            // 合法形状：把手类里逐只关掉。
            default:
                lines.Add("        public void Dispose()");
                lines.Add("        {");
                lines.Add("            foreach (var window in _windows)");
                lines.Add("            {");
                lines.Add("                window.Dispose();");
                lines.Add("            }");
                lines.Add("        }");
                break;
        }

        lines.Add("    }");
        lines.Add("}");

        return lines;
    }

    private enum DemoStoredFlaw
    {
        /// <summary>窗存进数组，把手类的 <c>Dispose()</c> 逐只关掉（合法形状）。</summary>
        None,

        /// <summary>把手类根本没有 <c>Dispose()</c>：窗开了不关。</summary>
        NeverDisposed,

        /// <summary>有 <c>Dispose()</c>，关的却不是这批窗。</summary>
        DisposesSomethingElse,

        /// <summary>窗关得掉，罩的却是<b>另一个控件</b>（不是本方法的形参）。</summary>
        OtherControl,
    }

    /// <summary>第十五 / 十八道用：合成<b>广播窗的调用点</b>（<c>using (EchoGuard.SilenceAll(ctl))</c>）。</summary>
    private static List<string> DemoBroadcastSite(DemoBroadcastFlaw flaw)
    {
        var ctl = flaw == DemoBroadcastFlaw.CoversOtherControl ? "other" : "control";

        var lines = new List<string>
        {
            "internal static class DemoSetterApplier",
            "{",
            "    public static void ApplySilently(object control, Action<object>[] setters, object other)",
            "    {",
        };

        if (flaw == DemoBroadcastFlaw.NotDisposed)
        {
            lines.Add("        EchoGuard.SilenceAll(control);");
            lines.Add("        {");
        }
        else
        {
            lines.Add($"        using (EchoGuard.SilenceAll({ctl}))");
            lines.Add("        {");
        }

        lines.Add("            control.IsOn = true;");
        lines.Add("        }");
        lines.Add("    }");
        lines.Add("}");

        return lines;
    }

    private enum DemoBroadcastFlaw
    {
        /// <summary>包在 <c>using</c> 里，块内写的就是同一个控件（合法形状）。</summary>
        None,

        /// <summary>调用点没包 <c>using</c>：闸门开了没人关。</summary>
        NotDisposed,

        /// <summary>包了 <c>using</c>，窗却罩在别的控件上：那一发不会被抑制。</summary>
        CoversOtherControl,
    }

    private static void OutsideHandlerWritesAreNeutralized()
    {
        var files = FrameworkFiles();

        if (files.Count == 0)
        {
            Program.Check("定位到框架源码", false, "找不到 Reactor.uwp/**/*.cs");
            return;
        }

        var found = OutsideHandlerWrites(files)
            .Select(w => (w.File, w.Property, w.Receiver))
            .Distinct()
            .OrderBy(t => t.File + "|" + t.Property + "|" + t.Receiver, StringComparer.Ordinal)
            .ToList();

        var ledger = OutsideWriteLedger
            .Select(e => (e.File, e.Property, e.Receiver))
            .OrderBy(t => t.File + "|" + t.Property + "|" + t.Receiver, StringComparer.Ordinal)
            .ToList();

        var unknown = found.Except(ledger).ToList();
        var stale = ledger.Except(found).ToList();

        Program.Check(
            $"handler 之外写用户可改属性的地方全部有人认领（实测 {found.Count} 处）",
            unknown.Count == 0 && stale.Count == 0 && found.Count > 0,
            (unknown.Count == 0 ? null :
                $"{unknown.Count} 处没人认领：" + string.Join("、", unknown.Select(t => $"{t.File} 的 {t.Receiver}.{t.Property}")) + "\n") +
            (stale.Count == 0 ? null :
                $"{stale.Count} 条登记已失效（源码里找不到了）：" + string.Join("、", stale.Select(t => $"{t.File} 的 {t.Receiver}.{t.Property}"))));

        // 登记里写的"靠什么中和"必须真的还在源码里。
        var orphan = new List<string>();

        foreach (var entry in OutsideWriteLedger)
        {
            if (entry.AnchorMethod is null || entry.AnchorPattern is null)
            {
                continue;
            }

            if (AnchorHolds(files, entry.AnchorMethod, entry.AnchorPattern))
            {
                continue;
            }

            orphan.Add($"{entry.Receiver}.{entry.Property} 登记的中和手段不见了：" +
                $"{entry.AnchorMethod} 里找不到 {entry.AnchorPattern}");
        }

        Program.Check(
            "每条登记指向的中和手段都还在源码里",
            orphan.Count == 0,
            orphan.Count == 0 ? null : string.Join(Environment.NewLine, orphan));

        // 反向对照一：塞一处 handler 之外、没人认领的受控写回进去，必须报警。
        string[] intruder =
        {
            "internal static class Sneaky",
            "{",
            "    public static void Poke(TextBox box, string value)",
            "    {",
            "        box.Text = value;",
            "    }",
            "}",
        };

        var caught = OutsideHandlerWrites(intruder, "Fake/Sneaky.cs")
            .Select(w => (w.File, w.Property, w.Receiver))
            .Except(ledger)
            .Any();

        Program.Check(
            "handler 之外冒出一处没登记的受控写回，必须报警",
            caught,
            "新增的洞口没人认领却判合格 —— 这一道没在看");

        // 反向对照二：`hook.Value = x` 这种内部字段不该被当成控件属性写回。
        string[] internalField =
        {
            "internal sealed class StateHook<T>",
            "{",
            "    public T Value;",
            "",
            "    public void Set(T next)",
            "    {",
            "        var hook = this;",
            "        hook.Value = next;",
            "    }",
            "}",
        };

        var falseAlarm = OutsideHandlerWrites(internalField, "Fake/Hook.cs").Count;

        Program.Check(
            "内部字段的 Value 不该被当成控件属性写回",
            falseAlarm == 0,
            $"把 {falseAlarm} 处内部字段赋值算成了受控写回 —— 会淹没真正的违约");

        MutationOfNeutralization();
    }

    /// <summary>
    /// 承重自查：<b>把中和那段代码删掉，登记必须失去锚点</b>；而删掉旁边那行日志
    /// 不该有事（证明锚点盯的是机制，不是日志）。
    /// </summary>
    private static void MutationOfNeutralization()
    {
        var root = RepoRoot();

        if (root is null)
        {
            Program.Check("定位到 Reconciler 源码", false, "找不到仓库根");
            return;
        }

        var path = Path.Combine(root, "Reactor.uwp", "Internal", "Reconciler.cs");
        var original = File.ReadAllLines(path).ToList();
        var (start, end) = MethodRange(original, 0, original.Count - 1,
            l => l.Contains("void RebindTextChanged("));

        if (start < 0)
        {
            Program.Check("定位到 RebindTextChanged", false, "方法没了，锚点无从验证");
            return;
        }

        var entry = OutsideWriteLedger.First(e => e.Receiver == "TextBox");

        // 机制行：含 `PropWriter.IsMounting || !textBox.IsLoaded` 的那一行。
        var mechanism = Enumerable.Range(start, end - start + 1)
            .FirstOrDefault(i => original[i].Contains("PropWriter.IsMounting") &&
                                 original[i].Contains("IsLoaded"));

        // 日志行：只提到 IsMounting 的那一行（`ReactorLog.Gate`）。
        var logLine = Enumerable.Range(start, end - start + 1)
            .FirstOrDefault(i => i != mechanism &&
                                 original[i].Contains("PropWriter.IsMounting"));

        Program.Check(
            "定位到中和那一行与它旁边那行日志",
            mechanism > 0 && logLine > 0,
            $"机制行={mechanism}，日志行={logLine} —— 行没定位到，下面的对照就是空的");

        var killed = Break(path, original, mechanism, entry);
        var spared = Break(path, original, logLine, entry);

        Program.Check(
            "删掉中和那一行（机制），登记必须失去锚点",
            killed,
            "删掉 `PropWriter.IsMounting || !textBox.IsLoaded` 之后这一道还判合格 —— 登记是写上去好看的");

        Program.Check(
            "只删掉那行日志，不该有事（锚点盯的是机制不是日志）",
            !spared,
            "删日志也报警 —— 锚点配到了无关的行上，真删机制时反而可能漏");
    }

    /// <summary>把 <paramref name="line"/> 那一行从 <paramref name="path"/> 里去掉，
    /// 重新判定 <paramref name="entry"/> 的锚点是否还成立，然后还原文件。</summary>
    private static bool Break(
        string path, IReadOnlyList<string> lines, int line,
        (string File, string Property, string Receiver, string? AnchorMethod,
            string? AnchorPattern, string Reason) entry)
    {
        if (line <= 0)
        {
            return false;
        }

        var mutated = lines.Where((_, i) => i != line).ToList();

        // 与 <see cref="Mutate"/> 同理：还原走字节，不用 `WriteAllLines` 重拼换行。
        var original = File.ReadAllBytes(path);

        try
        {
            File.WriteAllLines(path, mutated);
            return !AnchorHolds(FrameworkFiles(), entry.AnchorMethod!, entry.AnchorPattern!);
        }
        finally
        {
            File.WriteAllBytes(path, original);
        }
    }

    /// <summary>在框架源码里找 <paramref name="method"/> 的方法体，看 <paramref name="pattern"/> 是否还在。</summary>
    private static bool AnchorHolds(
        IReadOnlyList<string> files, string method, string pattern)
    {
        var regex = new Regex(pattern, RegexOptions.Compiled);

        foreach (var path in files)
        {
            var lines = File.ReadAllLines(path);
            var (start, end) = MethodRange(lines, 0, lines.Length - 1,
                l => l.Contains("void " + method + "("));

            if (start < 0)
            {
                continue;
            }

            for (var i = start; i <= end; i++)
            {
                if (regex.IsMatch(lines[i]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>扫一批源码，列出 handler 之外"往控件上写用户可改属性"的地方。</summary>
    private static List<(string File, int Line, string Property, string Receiver)> OutsideHandlerWrites(
        IReadOnlyList<string> files)
    {
        var result = new List<(string, int, string, string)>();

        foreach (var path in files)
        {
            var rel = Relative(path);

            if (rel.Contains("/Handlers."))
            {
                continue;
            }

            foreach (var hit in OutsideHandlerWrites(File.ReadAllLines(path).ToList(), rel))
            {
                result.Add(hit);
            }
        }

        return result;
    }

    private static List<(string File, int Line, string Property, string Receiver)> OutsideHandlerWrites(
        IReadOnlyList<string> raw, string rel)
    {
        var result = new List<(string, int, string, string)>();
        var body = StripComments(raw);
        var joined = string.Join("\n", body);

        for (var i = 0; i < body.Count; i++)
        {
            foreach (Match m in WriteProp.Matches(body[i]))
            {
                var property = m.Groups[2].Value;

                if (!Array.Exists(UserEditable, p => p == property))
                {
                    continue;
                }

                // 接收者必须被声明成控件类型。`hook.Value = x` 这种内部字段不是
                // 控件属性写回，不挡掉它，真正的违约会淹在一堆误报里。
                foreach (var type in ControlTypes)
                {
                    if (!Regex.IsMatch(joined,
                            @"\b" + Regex.Escape(type) + @"\s+" + Regex.Escape(m.Groups[1].Value) + @"\b"))
                    {
                        continue;
                    }

                    result.Add((rel, i + 1, property, type));
                }
            }
        }

        return result;
    }

    /// <summary>
    /// 第六道：<b>以控件为键的表</b>，或者借 <c>reconciler.Rebind*</c> 存进去的东西，
    /// 登记了就必须在 <c>Unmount</c> 里摘掉。
    /// </summary>
    /// <remarks>
    /// 第二道只管 <c>EchoGuard</c> 的 <c>Expect → Forget</c>。但 handler 里按控件建的表
    /// 远不止回声登记：<c>Callbacks</c>（用户回调）、<c>Targets</c>（受控目标）、
    /// <c>Rebuilding</c>（正在换 items）、<c>Carriers</c>（承载控件）、
    /// <c>States</c>（虚拟化状态），以及 <c>reconciler.RebindTextChanged</c> 那一族
    /// （表在 <c>Reconciler</c> 里，handler 这边看不见，但登记/摘除是同一对动作）。
    /// <para>
    /// 这些表现在<b>都是弱键的</b>，所以漏摘不再是"永久钉住整棵子树"，
    /// 而是退化成"条目要等控件被回收才消失"（<c>Forget</c> 的注释里记过这个降级）。
    /// 真正会被这条契约挡住的是另一半：<c>Reconciler</c> 那几张表是
    /// <c>Dictionary&lt;控件, 委托&gt;</c>——<b>强键</b>，漏摘就是真泄漏。
    /// </para>
    /// <para>
    /// <b>但"槽位表"是这条规则的反例，而且是 W3.1 现读出来的一个真坑。</b>现读的卸载顺序是
    /// <c>UnmountTree(Reconciler.cs:1045)</c> → <c>UnmountNode</c> → <c>handler.Unmount(:1135)</c>，
    /// 而 <c>handler.ExtraSlotsOf</c> 是<b>同一个 UnmountTree 的下一步</b>(<c>:1081</c>)——
    /// 也就是 <c>Unmount</c> 跑在 <c>ExtraSlotsOf</c> <b>之前</b>。所以那张既用来登记、
    /// 又被 <c>ExtraSlotsOf</c> 读来"这棵子树里还有哪些槽要一起收"的表，
    /// 在 <c>Unmount</c> 里 <c>Remove</c> 掉就等于让紧接着那一次问答报空：
    /// 槽里的子树永不递归回收，里面的组件节点与事件绑定全留在协调器表里。
    /// <c>SplitViewHandler</c> 与 <c>TwoPaneViewHandler</c> 原先正是这个形状（本轮已改）。
    /// 于是这一道现在两头判：普通表"登记了必须摘"，槽表"被 ExtraSlotsOf 读了就不许摘"，
    /// 并且对真源码逐个注入摘除行做变异自证——反向判据不能只是注释里的一句话。
    /// </para>
    /// <para>
    /// 判据（和前五道一样刻意做简单）：类里出现 <c>&lt;表&gt;.Set(</c> /
    /// <c>&lt;表&gt;[x] =</c> / <c>reconciler.RebindXxx(x, 非 null)</c>，
    /// 该类的 <c>Unmount</c> 里就必须出现<b>同一张表</b>的 <c>Remove</c>，
    /// 或同一个 <c>RebindXxx(x, null)</c>。
    /// </para>
    /// </remarks>
    private static void EveryPerControlTableIsReleased()
    {
        var files = SourceFiles();

        if (files.Count == 0)
        {
            Program.Check("定位到 handler 源码", false, "找不到 Reactor.uwp/Internal/Handlers.*.cs");
            return;
        }

        var violations = new List<string>();
        var managed = 0;
        var slotTables = 0;

        foreach (var path in files)
        {
            var lines = StripComments(File.ReadAllLines(path));
            managed += ClassSpans(lines).Count(span => Registrations(lines, span).Count > 0);
            slotTables += ClassSpans(lines).Count(span => SlotTablesReadByExtraSlots(lines, span).Count > 0);

            foreach (var violation in TableLifetimeViolations(lines))
            {
                violations.Add($"{Path.GetFileName(path)}  {violation}");
            }
        }

        Program.Check(
            $"定位到按控件建表的类（扫描 {files.Count} 个文件，命中 {managed} 个）",
            managed >= 18,
            "命中的类数骤降 = 改了正则或换了写法，这条契约正在悄悄失聪");

        // 反向那一半也要有"我还看得见东西"的下限闸：ExtraSlotsOf 改了签名形状
        // （比如换成 Expression-bodied 或挪到基类）就会一张都读不到，判据静默失效。
        Program.Check(
            $"定位到被 ExtraSlotsOf 读的槽表（命中 {slotTables} 个类）",
            slotTables >= 3,
            "一张槽表都读不到 = 卸载问答那条反向判据已经瞎了（SplitView / TwoPaneView / TitleBar 至少三处）");

        Program.Check(
            "每张按控件建表（或借 reconciler 重绑）都在 Unmount 里摘掉了——被 ExtraSlotsOf 读的那张除外，它反过来不许摘",
            violations.Count == 0,
            violations.Count == 0
                ? null
                : $"{violations.Count} 处：{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");

        // 合成样本：健康的不能报警、缺摘除的必须报警、字符串为键的缓存不许误报。
        Program.Check(
            "合成样本：登记了也摘了 → 不报警",
            TableLifetimeViolations(DemoTable(DemoTableFlaw.None)).Count == 0,
            "健康的样本也被判违约 —— 判据太宽");

        Program.Check(
            "合成样本：忘了 Remove → 必须报警",
            TableLifetimeViolations(DemoTable(DemoTableFlaw.MissingRemove)).Count == 1,
            "漏摘也照样绿 —— 这条契约是摆设");

        Program.Check(
            "合成样本：整个 Unmount 都不写 → 必须报警",
            TableLifetimeViolations(DemoTable(DemoTableFlaw.NoUnmount)).Count == 1,
            "没有 Unmount 也照样绿 —— 新建 handler 忘了写 Unmount 就漏过去了");

        Program.Check(
            "合成样本：字符串为键的缓存不该归这条管",
            TableLifetimeViolations(DemoTable(DemoTableFlaw.StringKeyed)).Count == 0,
            "把 string→DataTemplate 这种缓存也算成\"按控件建的表\" —— 会淹没真正的违约");

        Program.Check(
            "合成样本：Arm 了却在 Unmount 里没 Disarm → 必须报警",
            TableLifetimeViolations(DemoTable(DemoTableFlaw.MissingDisarm)).Count == 1,
            "就绪闸的订阅留在控件身上没人解 —— 这类\"服务类登记\"此前没有任何契约在守");

        // 反向那一半的三块样本：健康的槽表不报警、摘掉配对必须报警、
        // 而且"摘了别的表"不能被误算成违约（Popup / TeachingTip 就是这种：有 Remove、没有 ExtraSlotsOf）。
        Program.Check(
            "合成样本：槽表留在弱表里不摘 → 不报警",
            TableLifetimeViolations(DemoTable(DemoTableFlaw.SlotKept)).Count == 0,
            "把\"卸载问答要读的表\"也判成必须摘，就是在逼源码把泄漏改回来");

        Program.Check(
            "合成样本：在 Unmount 里摘掉被 ExtraSlotsOf 读的槽表 → 必须报警",
            TableLifetimeViolations(DemoTable(DemoTableFlaw.SlotRemoved)).Count == 1,
            "SplitView / TwoPaneView 当年的写法就是这么一行，反向判据认不出来等于没这条");

        Program.Check(
            "合成样本：没有 ExtraSlotsOf 的类照常要求摘（反向判据不外溢）",
            TableLifetimeViolations(DemoTable(DemoTableFlaw.MissingRemove)).Count == 1 &&
            TableLifetimeViolations(DemoTable(DemoTableFlaw.None)).Count == 0,
            "豁免一旦外溢，所有漏摘的强键表都会跟着一起变绿");

        MutationsOfRealTableReleases();
        MutationsOfSlotTableRemovals();
    }

    /// <summary>
    /// 反向对照：逐个删掉真源码里那些"摘除"行，扫描器必须<b>每一次</b>都报警。
    /// </summary>
    /// <remarks>
    /// 合成样本只证明"它认得这种形状"，证明不了"现在这份源码在它视野内"。
    /// 这里对每个类的每一条摘除语句分别开刀——注意是<b>逐条</b>而不是每个类一次，
    /// 否则"删掉一行还剩另一行"会被误判成扫描器瞎。
    /// </remarks>
    private static void MutationsOfRealTableReleases()
    {
        var files = SourceFiles();
        var mutations = 0;
        var missed = new List<string>();

        foreach (var path in files)
        {
            var lines = StripComments(File.ReadAllLines(path));

            foreach (var span in ClassSpans(lines))
            {
                var (unmount, end) = MethodRange(
                    lines, span.Start, span.End, l => l.Contains("override void Unmount("));

                if (unmount < 0)
                {
                    continue;
                }

                for (var i = end; i >= unmount; i--)
                {
                    if (!RemoveCall.IsMatch(lines[i]) &&
                        !RebindRelease.IsMatch(lines[i]) &&
                        !ServiceDisarm.IsMatch(lines[i]))
                    {
                        continue;
                    }

                    mutations++;

                    var mutated = new List<string>(lines);
                    mutated.RemoveAt(i);

                    if (TableLifetimeViolations(mutated).Count == 0)
                    {
                        missed.Add($"{Path.GetFileName(path)}  {span.Name}  第 {i + 1} 行：{lines[i].Trim()}");
                    }
                }
            }
        }

        Program.Check(
            $"删掉真源码里任意一条摘除语句都必须报警（{mutations} 处）",
            mutations >= 20 && missed.Count == 0,
            missed.Count == 0
                ? null
                : $"{missed.Count} 处溜过去了：{Environment.NewLine}{string.Join(Environment.NewLine, missed)}");
    }

    /// <summary>
    /// 反向判据的自证：对<b>真源码</b>里每个"有 Unmount、又有被 ExtraSlotsOf 读的表"的类，
    /// 往 Unmount 里注入一句摘除，反向判据每一次都必须报警。
    /// </summary>
    /// <remarks>
    /// 合成样本只证明"它认得这种形状"；这里证明的是"今天这仓里那几个类正在它的视野里"。
    /// 反过来也顺手钉住一件事：<c>Handlers.Shell.cs</c> 那条 <c>Slots.Remove</c> 本轮删掉了，
    /// 删对了没有，由这条判据说了算——注入回去必须红，说明"不摘"才是那个不违约的形状。
    /// </remarks>
    private static void MutationsOfSlotTableRemovals()
    {
        var proofs = 0;
        var missed = new List<string>();

        foreach (var path in SourceFiles())
        {
            var lines = StripComments(File.ReadAllLines(path));

            foreach (var span in ClassSpans(lines))
            {
                var tables = SlotTablesReadByExtraSlots(lines, span);

                if (tables.Count == 0)
                {
                    continue;
                }

                var (unmount, _) = MethodRange(
                    lines, span.Start, span.End, l => l.Contains("override void Unmount("));

                if (unmount < 0)
                {
                    // 没有 Unmount 的类（Handlers.Shell.cs 本轮就是改成这样）不需要注入自证：
                    // 它靠"根本没有那一句"就不违约，反向判据的视野由别的类提供。
                    continue;
                }

                var arg = UnmountParameter.Match(lines[unmount]) is { Success: true } hit
                    ? hit.Groups[1].Value
                    : "control";

                foreach (var key in tables)
                {
                    proofs++;

                    var mutated = new List<string>(lines);
                    mutated.Insert(unmount + 1, $"        {key[2..]}.Remove({arg});");

                    if (TableLifetimeViolations(mutated).Count(v => v.Contains("ExtraSlotsOf")) == 0)
                    {
                        missed.Add($"{Path.GetFileName(path)}  {span.Name}  注入 {key[2..]}.Remove 之后反向判据没响");
                    }
                }
            }
        }

        Program.Check(
            $"变异：往真源码的 Unmount 里注入槽表摘除，每次都必须报警（{proofs} 处）",
            proofs >= 2 && missed.Count == 0,
            missed.Count == 0
                ? $"只有 {proofs} 处样本，反向判据没跑起来（期望至少 2 处：TwoPaneView 与 TitleBar）"
                : string.Join(Environment.NewLine, missed));
    }

    /// <summary>取 <c>Unmount</c> 的参数名（注入的摘除行要用它，写死 <c>control</c> 会认不出别的命名）。</summary>
    private static readonly Regex UnmountParameter = new(
        @"override void Unmount\(.*?,\s*[\w\.<>?\[\]]+\s+(\w+)\s*\)",
        RegexOptions.Compiled);

    /// <summary>扫一份源码，列出"登记了却没在 Unmount 里摘掉"的类，以及"在 Unmount 里摘掉了槽表"的类。</summary>
    private static List<string> TableLifetimeViolations(IReadOnlyList<string> lines)
    {
        var violations = new List<string>();

        foreach (var span in ClassSpans(lines))
        {
            var slotRead = SlotTablesReadByExtraSlots(lines, span);
            var released = Releases(lines, span);

            // 反向那一半：这张表被本类的 ExtraSlotsOf 读过，就不许在 Unmount 里摘。
            // 顺序现读：handler.Unmount 在 Reconciler.cs:1135，ExtraSlotsOf 在 :1081，
            // 后者是同一个 UnmountTree 的下一步 ⇒ 先摘就必然让那一次问答报空。
            foreach (var table in slotRead.Where(released.Contains).OrderBy(n => n, StringComparer.Ordinal))
            {
                violations.Add(
                    $"{span.Name}  Unmount 里摘了 ExtraSlotsOf 要读的表（{table}）：" +
                    "卸载问答跑在 handler.Unmount 之后，摘掉它等于让槽里的子树永不回收");
            }

            var registered = Registrations(lines, span);

            // 槽表不进"必须配对"那一堆——它按设计就不该在 Unmount 里动（弱键，控件回收即消失）。
            registered.ExceptWith(slotRead);

            if (registered.Count == 0)
            {
                // 这个类不按控件建表（多数 handler 只是布局/容器），不归这条契约管。
                continue;
            }

            registered.ExceptWith(released);

            if (registered.Count == 0)
            {
                continue;
            }

            var names = registered
                .Select(DescribeRegistration)
                .OrderBy(n => n, StringComparer.Ordinal);

            violations.Add($"{span.Name}  Unmount 里没摘掉：{string.Join("、", names)}");
        }

        return violations;
    }

    /// <summary>
    /// 本类的 <c>ExtraSlotsOf</c> 方法体里读到的那几张表（按字段名给出，形如 <c>Registry</c>）。
    /// </summary>
    /// <remarks>
    /// 认的是<b>读</b>这个动作（<c>TryGetValue</c> / <c>Get</c> / <c>ContainsKey</c> / 索引器），
    /// 不是"类里有一张同名表"——那样会把 Popup / TeachingTip 那种
    /// "有 Slots 但没有卸载问答"的类一起豁免掉，反向判据就变成一张空网。
    /// </remarks>
    private static HashSet<string> SlotTablesReadByExtraSlots(
        IReadOnlyList<string> lines, (int Start, int End, string Name) span)
    {
        var read = new HashSet<string>(StringComparer.Ordinal);

        var (start, end) = MethodRange(
            lines, span.Start, span.End, l => l.Contains("ExtraSlotsOf("));

        if (start < 0)
        {
            return read;
        }

        var body = string.Join('\n', lines.Skip(start).Take(end - start + 1));

        // 只认这个类自己声明过的表字段，免得把 control.Children 之类扫进来。
        foreach (var field in TableFields(lines, span.Start, span.End))
        {
            if (Regex.IsMatch(body, $@"(?<![.\w]){Regex.Escape(field)}\s*(?:\.\s*(?:TryGetValue|GetValueOrDefault|ContainsKey|Get|Set)\s*\(|\[)"))
            {
                read.Add("T:" + field);
            }
        }

        return read;
    }

    /// <summary>把一条登记说成人话：前缀 <c>T:</c> 是表、<c>R:</c> 是 reconciler 重绑、<c>S:</c> 是服务类。</summary>
    private static string DescribeRegistration(string registered)
    {
        var body = registered[2..];

        return registered[0] switch
        {
            'R' => "reconciler.Rebind" + body,
            'S' => body + ".Arm / .Disarm",
            _ => body,
        };
    }

    /// <summary>顶层类的行范围（<c>abstract</c> / 泛型基类也算，别再让整个类掉出视野）。</summary>
    private static List<(int Start, int End, string Name)> ClassSpans(IReadOnlyList<string> lines)
    {
        var starts = new List<(int Index, string Name)>();

        for (var i = 0; i < lines.Count; i++)
        {
            var m = TopClass.Match(lines[i]);

            if (m.Success)
            {
                starts.Add((i, m.Groups[1].Value));
            }
        }

        var spans = new List<(int, int, string)>(starts.Count);

        for (var k = 0; k < starts.Count; k++)
        {
            var end = k + 1 < starts.Count ? starts[k + 1].Index - 1 : lines.Count - 1;
            spans.Add((starts[k].Index, end, starts[k].Name));
        }

        return spans;
    }

    /// <summary>
    /// 类里<b>按控件建的表</b>的字段名：声明是 <c>WeakTable/Dictionary/ConditionalWeakTable</c>
    /// 且键类型不是 <c>string</c> / <c>Type</c> 这类标量。
    /// </summary>
    /// <remarks>
    /// 排除标量键是必要的：<c>Dictionary&lt;string, DataTemplate&gt;</c> 这种模板缓存
    /// 不是"按控件建的表"，把它算进来只会淹没真正的违约。
    /// </remarks>
    private static HashSet<string> TableFields(IReadOnlyList<string> lines, int start, int end)
    {
        var joined = string.Join('\n', lines.Skip(start).Take(end - start + 1));
        var fields = new HashSet<string>(StringComparer.Ordinal);

        foreach (Match m in TableDeclaration.Matches(joined))
        {
            var key = m.Groups[1].Value.Split(',')[0].Trim();
            var bare = key.Contains('<') ? key[(key.LastIndexOf('<') + 1)..].Trim() : key;

            if (ScalarKeyTypes.Contains(bare))
            {
                continue;
            }

            fields.Add(m.Groups[2].Value);
        }

        return fields;
    }

    /// <summary>类里的<b>登记</b>动作：以控件为键写表，或借 reconciler 重绑。</summary>
    private static HashSet<string> Registrations(
        IReadOnlyList<string> lines, (int Start, int End, string Name) span)
    {
        var fields = TableFields(lines, span.Start, span.End);
        var joined = string.Join('\n', lines.Skip(span.Start).Take(span.End - span.Start + 1));
        var registered = new HashSet<string>(StringComparer.Ordinal);

        foreach (Match m in TableSet.Matches(joined))
        {
            if (fields.Contains(m.Groups[1].Value))
            {
                registered.Add("T:" + m.Groups[1].Value);
            }
        }

        foreach (Match m in TableIndexer.Matches(joined))
        {
            if (fields.Contains(m.Groups[1].Value))
            {
                registered.Add("T:" + m.Groups[1].Value);
            }
        }

        foreach (Match m in RebindRegister.Matches(joined))
        {
            registered.Add("R:" + m.Groups[1].Value);
        }

        // 服务类登记：`ReadyGate.Arm(control, …)` 那一路。表在<b>服务类自己那里</b>，
        // handler 这边看不见，看得见的只有"登记了"这个动作——所以按动作配对来判。
        foreach (Match m in ServiceArm.Matches(joined))
        {
            registered.Add("S:" + m.Groups[1].Value);
        }

        return registered;
    }

    /// <summary>类里 <c>Unmount</c> 中的<b>摘除</b>动作。</summary>
    private static HashSet<string> Releases(
        IReadOnlyList<string> lines, (int Start, int End, string Name) span)
    {
        var released = new HashSet<string>(StringComparer.Ordinal);
        var (start, end) = MethodRange(
            lines, span.Start, span.End, l => l.Contains("override void Unmount("));

        if (start < 0)
        {
            return released;
        }

        var unmount = string.Join('\n', lines.Skip(start).Take(end - start + 1));

        foreach (Match m in RemoveCall.Matches(unmount))
        {
            released.Add("T:" + m.Groups[1].Value);
        }

        foreach (Match m in RebindRelease.Matches(unmount))
        {
            released.Add("R:" + m.Groups[1].Value);
        }

        foreach (Match m in ServiceDisarm.Matches(unmount))
        {
            released.Add("S:" + m.Groups[1].Value);
        }

        // 有些 handler 的摘除藏在自己的 `Rebind(control, null)` 助手里
        // （PasswordBox / AutoSuggestBox / NumberBox 都是这个写法），
        // 把它的方法体也算进来，否则它们会被误判成"没摘"。
        if (!LocalRebindRelease.IsMatch(unmount))
        {
            return released;
        }

        var (helper, helperEnd) = MethodRange(lines, span.Start, span.End, l => RebindHelper.IsMatch(l));

        if (helper < 0)
        {
            return released;
        }

        var body = string.Join('\n', lines.Skip(helper).Take(helperEnd - helper + 1));

        foreach (Match m in RemoveCall.Matches(body))
        {
            released.Add("T:" + m.Groups[1].Value);
        }

        return released;
    }

    /// <summary>一个虚构的"按控件建表"的 handler，按 <paramref name="flaw"/> 弄坏一处。</summary>
    private static List<string> DemoTable(DemoTableFlaw flaw)
    {
        var lines = new List<string>
        {
            "internal sealed class DemoTableHandler : ElementHandler<DemoTableElement, DemoTable>",
            "{",
            "    private static readonly WeakTable<DemoTable, int> Slots = new();",
            "",
            "    protected override void Update(Reconciler r, DemoTableElement o, DemoTableElement n, DemoTable control)",
            "    {",
            "        Slots.Set(control, n.Slot);",
            "    }",
            "",
            "    protected override void Unmount(Reconciler reconciler, DemoTable control)",
            "    {",
            "        Slots.Remove(control);",
            "    }",
            "}",
        };

        switch (flaw)
        {
            case DemoTableFlaw.MissingRemove:
                lines.RemoveAll(l => l.Contains("Slots.Remove(control);"));
                return lines;

            case DemoTableFlaw.NoUnmount:
                var at = lines.FindIndex(l => l.Contains("protected override void Unmount("));
                var head = lines.GetRange(0, at);
                head.Add("}");
                return head;

            case DemoTableFlaw.MissingDisarm:
                // 服务类登记：表在 ReadyGate 自己那里，handler 这边只写这一对动作。
                var mount = lines.FindIndex(l => l.Contains("private static readonly WeakTable"));
                lines[mount] = "    private static readonly WeakTable<DemoTable, int> Slots = new();";
                lines.InsertRange(6, new[] { "        ReadyGate.Arm(control, c => Slots.Set(c, 0));" });
                return lines;

            case DemoTableFlaw.StringKeyed:
                // 字符串为键的模板缓存：生命周期跟控件无关，不该归这条契约管。
                lines.RemoveAll(l => l.Contains("WeakTable<DemoTable, int>"));
                lines.RemoveAll(l => l.Contains("Slots."));
                lines.Insert(2, "    private static readonly Dictionary<string, DataTemplate> Templates = new();");
                lines.InsertRange(6, new[]
                {
                    "        Templates[control.Name] = null;",
                });
                return lines;

            case DemoTableFlaw.SlotRemoved or DemoTableFlaw.SlotKept:
                // 卸载问答读同一张表 ⇒ 这张表按设计就不许在 Unmount 里摘。
                var cut = lines.FindIndex(l => l.Contains("protected override void Unmount("));
                lines.InsertRange(cut, new[]
                {
                    "    protected override IReadOnlyList<(UIElement Native, Element? Element)> ExtraSlotsOf(DemoTable control)",
                    "    {",
                    "        if (!Slots.TryGetValue(control, out var slot))",
                    "        {",
                    "            return Array.Empty<(UIElement, Element?)>();",
                    "        }",
                    "",
                    "        return new[] { (control.Child, slot) };",
                    "    }",
                    "",
                });

                if (flaw == DemoTableFlaw.SlotKept)
                {
                    lines.RemoveAll(l => l.Contains("Slots.Remove(control);"));
                }

                return lines;

            default:
                return lines;
        }
    }

    /// <summary>把 <see cref="DemoTable"/> 弄坏的方式。</summary>
    private enum DemoTableFlaw
    {
        None,
        MissingRemove,
        NoUnmount,
        MissingDisarm,
        StringKeyed,

        /// <summary>这张表又被 <c>ExtraSlotsOf</c> 读、又在 <c>Unmount</c> 里摘（SplitView 当年的写法）。</summary>
        SlotRemoved,

        /// <summary>同上，但 <c>Unmount</c> 里不摘——槽表留在弱表里，这才是对的。</summary>
        SlotKept,
    }

    private static readonly Regex TableDeclaration = new(
        @"(?:static\s+)?(?:readonly\s+)?(?:WeakTable|Dictionary|ConditionalWeakTable)\s*<([^;]*?)>\s*([A-Z]\w*)\s*(?:=|;)",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex TableSet =
        new(@"(?<![.\w])([A-Z]\w*)\.Set\(\s*[A-Za-z_]\w*\s*[,)]", RegexOptions.Compiled);

    private static readonly Regex TableIndexer =
        new(@"(?<![.\w])([A-Z]\w*)\[\s*[A-Za-z_]\w*\s*\]\s*=", RegexOptions.Compiled);

    private static readonly Regex RebindRegister =
        new(@"reconciler\.Rebind(\w+)\(\s*[A-Za-z_]\w*\s*,\s*(?!null\b)", RegexOptions.Compiled);

    private static readonly Regex RebindRelease =
        new(@"reconciler\.Rebind(\w+)\(\s*[A-Za-z_]\w*\s*,\s*null\s*\)", RegexOptions.Compiled);

    private static readonly Regex RemoveCall =
        new(@"(?<![.\w])([A-Z]\w*)\.Remove\(", RegexOptions.Compiled);

    private static readonly Regex LocalRebindRelease =
        new(@"(?<!\.)Rebind\(\s*[A-Za-z_]\w*\s*,\s*null\s*\)", RegexOptions.Compiled);

    private static readonly Regex RebindHelper =
        new(@"^\s*(private|protected|internal|public).*\bRebind\s*\(", RegexOptions.Compiled);

    /// <summary>服务类的<b>登记</b>动作：表在服务类自己那里，handler 这边只看得见这个动作。</summary>
    private static readonly Regex ServiceArm =
        new(@"(?<![.\w])([A-Z]\w*)\.Arm\(\s*[A-Za-z_]\w*", RegexOptions.Compiled);

    /// <summary>服务类的<b>摘除</b>动作，与 <see cref="ServiceArm"/> 成对。</summary>
    private static readonly Regex ServiceDisarm =
        new(@"(?<![.\w])([A-Z]\w*)\.Disarm\(", RegexOptions.Compiled);

    /// <summary>这些键类型说明这张表<b>不是</b>按控件建的（模板缓存、样式表之类）。</summary>
    private static readonly HashSet<string> ScalarKeyTypes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "string", "int", "long", "short", "byte", "uint", "ulong", "sbyte", "bool",
            "char", "double", "float", "decimal", "Type", "Guid", "DateTime", "ResourceKey",
            "object", "Enum",
        };

    // ── 第二十六道：NavigationView 的身份只出自那一份 NavIdentity ────

    /// <summary>第二十六道用：往控件项 <c>Tag</c> 写的初始化器行（顶格缩进也算）。</summary>
    private static readonly Regex NavTagWrite =
        new(@"^\s*Tag\s*=", RegexOptions.Compiled);

    /// <summary>第二十六道用：旧形状——把下标当成身份（写进 <c>Tag</c> 或从 <c>Tag</c> 读）。</summary>
    private static readonly Regex NavIndexAsIdentity =
        new(@"\bTag is int\b|\bis int tagged\b", RegexOptions.Compiled);

    /// <summary>
    /// 第二十六道用：<b>顶层</b>集合充当序号来源的形状（反查 <c>IndexOf</c> 或按下标取项）。
    /// </summary>
    /// <remarks>
    /// 序号现在是<b>跨两族、含子项</b>的那条序列的序号（官方
    /// <c>FindItemByTag :420-433</c> 前序深度优先、<c>:290-292</c> menu 走完才走 footer）。
    /// 用 <c>MenuItems</c> 顶层集合当坐标，子项与底部项一律反查成 <c>-1</c>：
    /// 回声登记对不上（下发用序号、回读用 -1），<c>OnSelectedIndexChanged</c>
    /// 也会把真选中报成"取消选中"。
    /// </remarks>
    private static readonly Regex NavTopLevelOrdinal =
        new(@"\bMenuItems\.IndexOf\b|\bMenuItems\[", RegexOptions.Compiled);

    /// <summary>
    /// 第二十六道用：同一次放行的<b>六个</b>出口记号。
    /// </summary>
    /// <remarks>
    /// 从前是三个（下标 / 身份 / 设置项）。涨到六个是因为
    /// <c>WithNavigation</c> 那条 fluent 走的是官方的<b>带转场通道</b>
    /// （<c>OnSelectedTagChangedWithTransition</c> / <c>OnSettingsSelectedWithTransition</c>），
    /// 而它把公开那两条<b>显式写成 null</b>：少接一条转场出口的现象不是编译失败，
    /// 是"点了菜单不导航"——静默，所以必须进这张表。
    /// <para>
    /// <b>公开那两条各占两个记号</b>：<c>current.SelectionTag?.Invoke(</c> 是设置项那一发的
    /// <c>null</c> 上报（官方既有契约，出处见 <c>NavIdentity.ReportKey</c>），而
    /// <c>current.SelectionTag is { }</c> 与 <c>current.Settings is { }</c> 盯的是<b>优先序</b>
    /// （公开那条非空时轮不到带转场的那条，官方 <c>Element.NavigationView.cs:228-232</c>）。
    /// 记号选成 <c>is { }</c> 而不是 <c>?.Invoke(</c>，顺带把"两条都调"也判违约：那条写法一出现，
    /// 作者补的公开回调与自动导航同时生效——正是官方把公开那条留 <c>null</c> 要避开的事。
    /// 合成样本里 <see cref="NavRegionFlaw.BothTagOutlets"/> 钉的就是这一种。
    /// </para>
    /// </remarks>
    private static readonly string[] NavOutlets =
    {
        "current.Selection?.Invoke(",
        "current.SelectionTag?.Invoke(",
        "current.SelectionTag is { }",
        "current.SelectionTagWithTransition?.Invoke(",
        "current.Settings is { }",
        "current.SettingsWithTransition?.Invoke(",
    };

    /// <summary>第二十六道用：类的收尾括号在文件级作用域里必然顶格。</summary>
    private static bool IsClassClose(string line) =>
        line.Length > 0 && line[0] != ' ' && line.TrimEnd() == "}";

    /// <summary>
    /// 第二十六道契约：<c>NavigationView</c> 的选中<b>身份</b>只有一个出处。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>它守的是"两套身份并存"。</b>这条链上有两处会把身份写错、且都不报错：
    /// 一是往 <c>NavigationViewItem.Tag</c> 里写下标（<c>Tag = i,</c>）——作者给的
    /// <c>Tag</c> 被整条覆盖，<c>SelectedTag</c> 从此只能按位置猜；
    /// 二是事件侧从 <c>Tag</c> 里读下标（<c>item.Tag is int</c>）——读不到就把这一发
    /// 判成"取消选中"吞掉，表现是"点了设置项没反应"。两处都在同一个 handler 区域内，
    /// 所以这一道按<b>区域</b>扫：<c>NavigationViewHandler</c> 的类体。
    /// </para>
    /// <para>
    /// 官方口径（<c>Element.NavigationView.cs</c>）：写身份在 <c>:406</c>
    /// （<c>Tag = data.Tag ?? data.Content</c>），合成落点在 <c>:288-293</c>，
    /// 事件侧回读在 <c>:25-27</c>。三处各自只有一个出处，翻成我们这边的形状就是
    /// <c>NavIdentity.Key</c> / <c>NavIdentity.Resolve</c> / <c>NavIdentity.ReportKey</c>。
    /// </para>
    /// <para>
    /// <b>还有一条不是身份、是记账：回声登记只有一份。</b>放行之后有六个出口记号
    /// （下标通道、设置项那一发的 <c>null</c> 上报、身份的两条通道各一个调用记号加一个
    /// 优先序记号、设置项的两条通道同理），而 <c>EchoGuard.Consume</c> 匹配成功即删登记
    /// ——出口各问一次，第二问就已经查不到登记，会被当成用户输入。
    /// 所以这一道要求区域内 <c>SelectionEcho.Consume(</c> 恰好一处，
    /// 六个记号一处都不能少（少了就是"某条通道静悄悄地不再回执"，
    /// 或者"两条通道一起回执、优先序没了"）。
    /// </para>
    /// <para>
    /// <b>第三批：序号必须来自跨两族的那条序列。</b>子项（<c>Children</c>）与底部项
    /// （<c>FooterMenuItems</c>）都不在顶层 <c>MenuItems</c> 里，所以区域内一旦出现
    /// <c>MenuItems.IndexOf</c> 或 <c>MenuItems[</c> 这种"拿顶层集合当坐标"的形状，
    /// 子项就恒被反查成 <c>-1</c>——下发用序号、回读用 -1，回声判定与下标通道一起失真。
    /// 反过来也防失聪：区域内<b>没有</b> <c>FooterMenuItems</c> 时同样报警，
    /// 因为退回单族会让上面那条禁令自动全绿（"通过"和"没人看"是两件事）。
    /// </para>
    /// <para>
    /// 与第二十五道的分工：那道管"该不该放行只能问 <c>SelectionGate.Decide</c>"，
    /// 这道管"放行之后交给谁、用什么身份交"。两道都是形状判据、都能变异自证。
    /// </para>
    /// </remarks>
    private static void NavIdentityIsTheOnlyTag()
    {
        var (path, region) = NavHandlerRegion();

        Program.Check(
            $"定位到 NavigationViewHandler 的类体（第二十六道，实测 {region.Count} 行）",
            region.Count > 100,
            "区域行数骤降 = 类名变了或那个 handler 被拆开，这条契约从此什么都看不见");

        if (region.Count > 100)
        {
            var violations = NavIdentityViolations(region);

            Program.Check(
                $"控件 Tag 只写身份、落点只由一份 Resolve 合成（{Relative(path)} 实测 {violations.Count} 处违约）",
                violations.Count == 0,
                violations.Count == 0 ? null : string.Join(Environment.NewLine, violations));
        }

        Program.Check(
            "合成样本：身份写法 → 不报警",
            NavIdentityViolations(NavRegionSample(NavRegionFlaw.None)).Count == 0,
            "健康写法也被判违约 → 下一次改这个 handler 时它会挡住所有人");

        foreach (var flaw in new[]
                 {
                     NavRegionFlaw.IndexAsTag,
                     NavRegionFlaw.IndexReadBack,
                     NavRegionFlaw.DoubleEchoConsume,
                     NavRegionFlaw.MissingSettingsOutlet,
                     NavRegionFlaw.MissingTransitionOutlet,
                     NavRegionFlaw.BothTagOutlets,
                     NavRegionFlaw.HandRolledResolve,
                     NavRegionFlaw.TopLevelOrdinal,
                 })
        {
            var found = NavIdentityViolations(NavRegionSample(flaw));

            Program.Check(
                $"合成样本：{flaw} → 必须报警",
                found.Count == 1,
                $"实际报 {found.Count} 处（{string.Join(" / ", found)}）——按站点算，一处坏只该报一次");
        }
    }

    /// <summary>第二十六道用：取 <c>NavigationViewHandler</c> 的类体（注释行已置空）。</summary>
    private static (string Path, List<string> Lines) NavHandlerRegion()
    {
        var path = Path.Combine(RepoRoot() ?? string.Empty, "Reactor.uwp", "Internal", "Handlers.Controls.cs");
        if (!File.Exists(path))
        {
            return (path, new List<string>());
        }

        var lines = StripComments(File.ReadAllLines(path));
        var start = lines.FindIndex(l => l.Contains("internal sealed class NavigationViewHandler"));
        if (start < 0)
        {
            return (path, new List<string>());
        }

        var end = start + 1;
        while (end < lines.Count && !IsClassClose(lines[end]))
        {
            end++;
        }

        return (path, lines.GetRange(start, end - start));
    }

    /// <summary>第二十六道用：列出区域内"身份不再只出自 NavIdentity"的地方。</summary>
    private static List<string> NavIdentityViolations(IReadOnlyList<string> lines)
    {
        var result = new List<string>();

        var tagWrites = 0;
        var resolves = 0;
        var consumes = 0;

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];

            if (NavTagWrite.IsMatch(line))
            {
                tagWrites++;

                if (!line.Contains("NavIdentity.Key(", StringComparison.Ordinal))
                {
                    result.Add($"第 {i + 1} 行  往控件 Tag 写的不是身份（{line.Trim()}）"
                        + " —— 写下标就把作者给的 Tag 覆盖掉了");
                }
            }

            if (NavIndexAsIdentity.IsMatch(line))
            {
                result.Add($"第 {i + 1} 行  把下标当身份读回来（{line.Trim()}）"
                    + " —— 读不到就判成\"取消选中\"吞掉，设置项那一发永远没有回执");
            }

            if (NavTopLevelOrdinal.IsMatch(line))
            {
                result.Add($"第 {i + 1} 行  序号取自顶层 MenuItems（{line.Trim()}）"
                    + " —— 子项与底部项不在那条集合里，反查恒为 -1，回声与下标通道一起失真");
            }

            if (line.Contains("NavIdentity.Resolve(", StringComparison.Ordinal))
            {
                resolves++;
            }

            if (line.Contains("SelectionEcho.Consume(", StringComparison.Ordinal))
            {
                consumes++;
            }
        }

        // 空转防护：一条都不写身份，等于这条契约什么都没盯。
        if (tagWrites == 0)
        {
            result.Add("区域内一处控件 Tag 写入都没有 —— 身份写法不再由这里管，契约失聪");
        }

        // 空转防护：序列不再跨两族，上面那条"不许用顶层下标"就自动全绿了。
        if (!lines.Any(l => l.Contains("FooterMenuItems", StringComparison.Ordinal)))
        {
            result.Add("区域内没有 FooterMenuItems —— 寻址序列退回单族，"
                + "底部项选不中而契约看不见，这是失聪不是通过");
        }

        if (resolves != 1)
        {
            result.Add($"两条受控通道的合成点应有且只有一处，实测 {resolves} 处"
                + " —— 各写各的，\"作者项优先于哨兵\"这一序就会分叉");
        }

        if (consumes != 1)
        {
            result.Add($"回声登记只有一份，判定必须只做一次，实测 Consume {consumes} 处"
                + " —— 出口各问一次时，第二问查不到登记，会被当成用户输入");
        }

        foreach (var outlet in NavOutlets)
        {
            if (!lines.Any(l => l.Contains(outlet, StringComparison.Ordinal)))
            {
                result.Add($"出口少了：{outlet}");
            }
        }

        return result;
    }

    /// <summary>第二十六道用：合成样本的几种坏法。</summary>
    private enum NavRegionFlaw
    {
        None,

        /// <summary>把下标写进控件 <c>Tag</c>（旧形状，覆盖作者的 <c>Tag</c>）。</summary>
        IndexAsTag,

        /// <summary>事件侧从 <c>Tag</c> 里读下标（旧形状，设置项那发会被吞）。</summary>
        IndexReadBack,

        /// <summary>三个出口各问一次回声。</summary>
        DoubleEchoConsume,

        /// <summary>身份通道有了，设置项那个出口没了。</summary>
        MissingSettingsOutlet,

        /// <summary>
        /// 带转场的那条 internal 通道没接：<b>编译得过、公开通道也照常回执</b>，
        /// 现象只是"WithNavigation 点了不导航"——这一族最静默的一种坏法。
        /// </summary>
        MissingTransitionOutlet,

        /// <summary>
        /// 公开那条与带转场那条<b>都调</b>（优先序没了）：作者补一条公开回调想观察选中，
        /// 自动导航照旧生效，两边互相顶。
        /// </summary>
        BothTagOutlets,

        /// <summary>落点在 handler 里手写一份查找。</summary>
        HandRolledResolve,

        /// <summary>序号退回顶层集合（子项与底部项从此反查成 -1）。</summary>
        TopLevelOrdinal,
    }

    /// <summary>第二十六道用：一个虚构的 <c>NavigationViewHandler</c>，按 <paramref name="flaw"/> 弄坏一处。</summary>
    private static List<string> NavRegionSample(NavRegionFlaw flaw)
    {
        var lines = new List<string>
        {
            "internal sealed class FakeNavHandler",
            "{",
            "    private static void FillMenuGroup(IList<object> target, IReadOnlyList<ItemData> items)",
            "    {",
            "        target.Add(new Item",
            "        {",
            "            Content = data.Content,",
            "            Tag = NavIdentity.Key(data.Tag, data.Content),",
            "        });",
            "    }",
            "",
            "    private static List<object> Selectables(Nav control)",
            "    {",
            "        var into = new List<object>();",
            "        CollectSelectables(control.MenuItems, into);",
            "        CollectSelectables(control.FooterMenuItems, into);",
            "        return into;",
            "    }",
            "",
            "    private static void ApplySelection(Nav control, string? tag, int index)",
            "    {",
            "        var r = NavIdentity.Resolve(tag, index, KeysOf(control));",
            "        control.SelectedItem = r.Index < 0 ? null : selectables[r.Index];",
            "    }",
            "",
            "    private static void Rebind(Nav control)",
            "    {",
            "        control.SelectionChanged += (s, args) =>",
            "        {",
            "            if (SelectionEcho.Consume(control, index)) { return; }",
            "            current.Selection?.Invoke(index);",
            "            current.SelectionTag?.Invoke(key);",
            "            if (current.Settings is { } settingsSelected) settingsSelected();",
            "            else current.SettingsWithTransition?.Invoke(transition);",
            "            if (current.SelectionTag is { } onTag) onTag(key);",
            "            else current.SelectionTagWithTransition?.Invoke(key, transition);",
            "        };",
            "    }",
            "}",
        };

        switch (flaw)
        {
            case NavRegionFlaw.IndexAsTag:
                lines[7] = "            Tag = i,";
                break;
            case NavRegionFlaw.IndexReadBack:
                lines.Insert(30, "            var index = item.Tag is int tagged ? tagged : -1;");
                break;
            case NavRegionFlaw.DoubleEchoConsume:
                lines.Insert(30, "            if (SelectionEcho.Consume(control, -1)) { return; }");
                break;
            case NavRegionFlaw.MissingSettingsOutlet:
                lines.RemoveAt(32);
                break;
            case NavRegionFlaw.MissingTransitionOutlet:
                lines.RemoveAt(35);
                break;
            case NavRegionFlaw.BothTagOutlets:
                lines[34] = "            current.SelectionTag?.Invoke(key);";
                lines[35] = "            current.SelectionTagWithTransition?.Invoke(key, transition);";
                break;
            case NavRegionFlaw.HandRolledResolve:
                lines[21] = "        var r = IndexOfTag(KeysOf(control), tag);";
                break;
            case NavRegionFlaw.TopLevelOrdinal:
                lines[22] = "        control.SelectedItem = r.Index < 0 ? null : control.MenuItems[r.Index];";
                break;
        }

        return lines;
    }

    private static List<string> SourceFiles()
    {
        var root = RepoRoot();
        var result = new List<string>();

        if (root is null)
        {
            return result;
        }

        var inner = Path.Combine(root, "Reactor.uwp", "Internal");
        result.AddRange(Directory.GetFiles(inner, "Handlers.*.cs"));
        result.Sort(StringComparer.Ordinal);
        return result;
    }

    /// <summary>
    /// 第七道用：<c>Reactor.uwp</c> <b>全树</b>的源码（<c>obj</c> / <c>bin</c> 除外）。
    /// </summary>
    /// <remarks>
    /// 前六道都只扫 <c>Handlers.*.cs</c>。第七道存在的理由就是"那个口径没人验过"，
    /// 所以它不能沿用同一个口径——否则等于没问。
    /// </remarks>
    private static List<string> FrameworkFiles()
    {
        var root = RepoRoot();
        var result = new List<string>();

        if (root is null)
        {
            return result;
        }

        var dir = Path.Combine(root, "Reactor.uwp");

        result.AddRange(Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains("\\obj\\") && !p.Contains("\\bin\\")));
        result.Sort(StringComparer.Ordinal);
        return result;
    }

    /// <summary>路径相对 <c>Reactor.uwp</c> 目录的写法（正斜杠），便于写进登记表。</summary>
    private static string Relative(string path)
    {
        var marker = Path.Combine("Reactor.uwp") + Path.DirectorySeparatorChar;
        var i = path.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        return i < 0 ? Path.GetFileName(path) : path[(i + marker.Length)..].Replace('\\', '/');
    }

    private static string? RepoRoot()
    {
        // 从当前目录往上一级级找，认定的标志是：目录里同时有 Reactor.uwp 和 tests。
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());

        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Reactor.uwp")) &&
                Directory.Exists(Path.Combine(dir.FullName, "tests")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        return null;
    }
}
