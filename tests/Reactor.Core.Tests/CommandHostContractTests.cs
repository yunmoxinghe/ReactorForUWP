using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Reactor.Core.Tests;

/// <summary>
/// CommandHost 一族的<b>接线</b>哨兵：作用域判据的<b>次序</b>、提示串那一发条件写入、
/// 换槽不重挂、订阅三件套同名、卸载摘表，外加声明面与官方逐字对照。
/// </summary>
/// <remarks>
/// <para>
/// <b>为什么只能钉文本。</b>判据全在 <c>CommandHostHandler</c> 的方法体里，而那个文件
/// 要 <c>Windows.UI.Xaml.Controls.Grid</c> 与 <c>Windows.UI.Xaml.Input.KeyboardAccelerator</c>
/// ——裸无头工程里这些类型不能实例化（与 <c>FrameWiringContractTests</c> 文件头那条同源）。
/// 所以这一族钉形状，<b>"平台真的动了"那一档由真机面出证据</b>：UwpApp 的
/// <c>CommandHostProbePage</c> + <c>tools/uia</c> 里那台量具量"焦点在里面才触发、
/// 在外面不触发"，那是这台量具存在的全部理由。文本比对不许冒充运行期验证。
/// </para>
/// <para>
/// <b>判据来源都是现读</b>：官方 <c>Core/Element.cs:2882</c>（记录那两个形参）、
/// <c>Elements/Dsl.cs:1248</c>（工厂签名）、<c>CompositeLifecycle.cs:13-22</c>（宿主是 Grid、
/// 子树走协调器）、<c>:48-50</c>（更新时重挂快捷键）、<c>:959-960</c>（<b>条件</b>写
/// <c>Hidden</c>）、<c>:964</c>（没有 Accelerator 的跳过）、<c>:966-969</c>（原生对象只写
/// Key + Modifiers）、<c>:971-986</c>（委托里：判作用域 → 置 <c>Handled</c> → 才看
/// <c>IsEnabled</c>）、<c>:974-975</c>（拿不到 <c>XamlRoot</c> 就不触发——<b>这一句本库刻意不照抄</b>，
/// 见 <c>CommandHostElement</c> 注释里那段理由）、<c>:991-999</c>（沿视觉树上溯）。
/// 官方克隆不在位时本组<b>整组打红</b>。
/// </para>
/// <para>
/// <b>第二条里那台"自校准"是新加的，不是装饰。</b>本组三条判据（次序、条件写
/// <c>Hidden</c>、<c>continue</c>）都拿官方原文跑一遍：判据函数先在官方文本上给出
/// <c>true</c>，才允许拿它来判我们。少了这一步，"我们的写法过判据"只证明判据和我的
/// 代码互相迁就，不证明判据量的是官方。这一处踩过两次（<c>probe-and-assert-traps</c>
/// 第 20 条"按文件聚合表只吃类型级诊断"、第 15 条"两把尺子读数互借"都是同一族错）。
/// </para>
/// <para>
/// <b>钉错方向的代价长什么样</b>：<c>Handled</c> 写到判据之前 = "焦点在红块里按
/// <c>Ctrl+S</c>，黄块那一条也收不到"；<c>Hidden</c> 无条件写 = "宿主空了还压着提示串"；
/// 复用分支里重挂委托 = 每轮一次挂/卸，正是官方 clear-and-re-add 的代价；
/// 委托读捕获的局部变量而不是槽 = "第一次有效、之后按同一个键没反应"
/// （本库 <c>InputApplier</c> 犯过的形状，见 <c>CallbackRebindComparesBeforeAssign</c>）。
/// </para>
/// </remarks>
internal static class CommandHostContractTests
{
    public static void Run()
    {
        Program.Section("CommandHost 一族：作用域次序、条件写 Hidden、换槽不重挂、订阅对称");

        var root = RepoRoot();
        var official = OfficialRoot();

        if (root is null)
        {
            Program.Check("仓库根在位（找得到 Reactor.uwp 与 tests）", false);
            return;
        }

        if (official is null)
        {
            Program.Check("官方克隆在位（判据的外部预言，缺它整组不许给绿）", false);
            return;
        }

        var handlerPath = Path.Combine(root, "Reactor.uwp", "Internal", "Handlers.Commanding.cs");
        var recordPath = Path.Combine(root, "Reactor.uwp", "Elements", "Elements.Menus.cs");
        var factoryPath = Path.Combine(root, "Reactor.uwp", "Elements", "Factories.Menus.cs");
        var registryPath = Path.Combine(root, "Reactor.uwp", "Internal", "ElementHandler.cs");

        if (!File.Exists(handlerPath) || !File.Exists(recordPath) ||
            !File.Exists(factoryPath) || !File.Exists(registryPath))
        {
            Program.Check("四个源文件都在位（记录 / 工厂 / handler / 注册表）", false);
            return;
        }

        var handler = Code(handlerPath);
        var record = Code(recordPath);
        var factory = Code(factoryPath);
        var registry = Code(registryPath);

        var officialElement = Code(
            Path.Combine(official, "src", "Reactor", "Core", "Element.cs"));
        var officialDsl = Code(
            Path.Combine(official, "src", "Reactor", "Elements", "Dsl.cs"));
        var officialLifecycle = Code(
            Path.Combine(official, "src", "Reactor", "Core", "V1Protocol", "CompositeLifecycle.cs"));

        // ── 一、声明面：与官方逐字对照 ────────────────────────────

        var officialRecordParams = ParamsAfter(officialElement, "record CommandHostElement");
        var ourRecordParams = ParamsAfter(record, "record CommandHostElement");

        Program.Check(
            $"记录形参与官方同序同名同类型（官方 [{string.Join(", ", officialRecordParams)}]）",
            officialRecordParams.Length == 2 &&
            officialRecordParams.SequenceEqual(ourRecordParams, StringComparer.Ordinal),
            $"我们是 [{string.Join(", ", ourRecordParams)}]");

        // 官方那条记录<b>体是空的</b>（:2882 一行到分号结束）：没有 init 属性。
        // 用"声明文本到第一个分号为止、中间不许出现花括号"来量，
        // 而不是 Balance——那种取法对"一行就结束"的声明会一路吞进后面别的声明的 {。
        var recordLine = DeclarationUpToSemicolon(record, "public sealed record CommandHostElement");

        Program.Check(
            "记录是一行声明、没有多开属性（官方 :2882 那一行到分号就结束）",
            recordLine.Length > 0 && !recordLine.Contains('{') &&
            recordLine.EndsWith("Element;", StringComparison.Ordinal),
            $"声明文本：{recordLine}");

        var officialFactory = ParamsAfter(officialDsl, "CommandHostElement CommandHost");
        var ourFactory = ParamsAfter(factory, "CommandHostElement CommandHost");

        Program.Check(
            $"工厂签名与官方同序同名（官方 CommandHost({string.Join(", ", officialFactory)})）",
            officialFactory.Length == 2 &&
            officialFactory.SequenceEqual(ourFactory, StringComparer.Ordinal),
            $"我们是 ({string.Join(", ", ourFactory)})");

        Program.Check(
            "工厂没有 params、没有默认值（官方调用点是集合表达式 [save, undo, redo]）",
            !factory.Contains("CommandHost(params", StringComparison.Ordinal) &&
            !Regex.IsMatch(
                factory,
                @"CommandHostElement CommandHost\([^)]*=\s*null"),
            "加了 params 或可选参数就是另开一种调用形状，官方那一支是集合表达式");

        // ── 二、官方侧预言：判据先在官方文本上量一遍 ────────────────

        var officialAdd = Body(officialLifecycle, "private static void AddCommandHostAccelerators(");

        Program.Check("官方那段 AddCommandHostAccelerators 取到了（取不到就是预言瞎了）",
            officialAdd.Length > 0, $"官方体长度：{officialAdd.Length}");

        Program.Check(
            "判据自校准①：官方自己的次序也是【判作用域 → Handled → IsEnabled】",
            OrderedInScope(officialAdd, "IsDescendantOf(focused, host)", "e.Handled = true", "command.IsEnabled"),
            "官方 :976-984 就是这个次序；判据在官方文本上不成立，就说明它量的不是这件事");

        Program.Check(
            "判据自校准②：官方那句 Hidden 写在 if 里（:959-960，无花括号那一支也要认）",
            HiddenIsConditional(officialAdd),
            "官方那里是 if (commands.Length > 0) 直接跟一句赋值，不写在块里");

        Program.Check(
            "判据自校准③：官方对没有 Accelerator 的命令 continue（:964）",
            officialAdd.Contains("cmd.Accelerator is null", StringComparison.Ordinal) &&
            officialAdd.Contains("continue;", StringComparison.Ordinal),
            "这一条是『只有带快捷键的命令才变成真快捷键』的出处");

        Program.Check(
            "官方那条『拿不到 XamlRoot 就 return』在原文里（:975，本库刻意不照抄，见偏离判据）",
            officialAdd.Contains("if (xamlRoot is null) return;", StringComparison.Ordinal),
            "这句现读丢了，下一节的偏离就成了无出处的偏离");

        // ── 三、接线面：方法体里比 ────────────────────────────────

        var hostClass = Balance(handler, "internal sealed class CommandHostHandler");
        var mount = Body(hostClass, "protected override Grid Mount(");
        var update = Body(hostClass, "protected override void Update(");
        var unmount = Body(hostClass, "protected override void Unmount(");
        var childrenOf = Body(hostClass, "protected override IReadOnlyList<Element?>? ChildrenOf(");
        var panelOf = Body(hostClass, "protected override Panel? PanelOf(");
        var apply = Body(hostClass, "private static void ApplyAccelerators(");
        var collect = Body(hostClass, "private static List<Command> Collect(");
        var attach = Body(hostClass, "private static Entry Attach(");
        var invoke = Body(hostClass, "private static void Invoke(");
        var focusInside = Body(hostClass, "private static bool IsFocusInside(");
        var descendant = Body(hostClass, "private static bool IsDescendantOf(");
        var clear = Body(hostClass, "private static void ClearAccelerators(");
        var detach = Body(hostClass, "private static void DetachEntry(");

        Program.Check("十二个方法体都取到了（取不到就是判据瞎了）",
            mount.Length > 0 && update.Length > 0 && unmount.Length > 0 &&
            childrenOf.Length > 0 && panelOf.Length > 0 && apply.Length > 0 &&
            collect.Length > 0 && attach.Length > 0 && invoke.Length > 0 &&
            focusInside.Length > 0 && descendant.Length > 0 && clear.Length > 0 && detach.Length > 0,
            $"mount={mount.Length} update={update.Length} childrenOf={childrenOf.Length} " +
            $"panelOf={panelOf.Length} apply={apply.Length} invoke={invoke.Length} " +
            $"focusInside={focusInside.Length} clear={clear.Length} detach={detach.Length}");

        // ① 宿主是 Grid、子树走协调器（官方 :15-18：new Grid + reconciler.Mount + Children.Add）。
        Program.Check(
            "Mount 造的是 Grid，且子树交给协调器挂（官方 CompositeLifecycle.cs:15-18）",
            mount.Contains("new Grid()", StringComparison.Ordinal) &&
            mount.Contains("BuildChildren(host, element, new[] { element.Child })", StringComparison.Ordinal),
            "自己 new 一个原生控件塞进 Children 就等于绕过钩子、事件与递归卸载");

        Program.Check(
            "Update 就地 patch 子树（重建会把输入框的光标与焦点抹掉）",
            update.Contains("PatchPanelChildren(", StringComparison.Ordinal),
            "换成 Build 就是每次换内容重建一次");

        Program.Check(
            "快捷键由宿主自己管：Mount 与 Update 各调一次同一入口",
            Count(mount, "ApplyAccelerators(host, element.Commands)") == 1 &&
            Count(update, "ApplyAccelerators(") == 1,
            "少 Update 那一次 = 换了命令集合但快捷键还是旧的");

        // ② 条件写 Hidden（官方 :959-960）。
        Program.Check(
            "KeyboardAcceleratorPlacementMode.Hidden 只在真挂上快捷键时写（官方 :959-960）",
            HiddenIsConditional(apply),
            "无条件写 = 命令清空之后宿主还压着提示串；完全不写 = 悬停子级就闪宿主的组合键提示");

        // ③ 只有带 Accelerator 的命令进清单（官方 :964 那句 continue）。
        Program.Check(
            "没有 Accelerator 的命令原样跳过（官方 :964 的 continue 语义）",
            collect.Contains("command.Accelerator is not null", StringComparison.Ordinal) &&
            collect.Contains("wanted.Add(command)", StringComparison.Ordinal),
            "把没快捷键的命令也收进来，后面就会给它们各建一条空 Key 的快捷键");

        Program.Check(
            "数组里的 null 留痕跳过，不跟着官方一起 NRE（本库偏离，得有 Trace）",
            collect.Contains("command is null", StringComparison.Ordinal) &&
            collect.Contains("ReactorApplication.Trace(", StringComparison.Ordinal) &&
            collect.Contains("continue;", StringComparison.Ordinal),
            "官方那里会当场炸掉整棵子树；这里少了 Trace 就是无声少一条快捷键");

        // ④ 委托里三条次序：判作用域 → 置 Handled → 才看 IsEnabled（官方 :976-984）。
        Program.Check(
            "Invoke 里次序是【判作用域 → Handled → IsEnabled】（官方 :983-984 连禁用也咽掉）",
            OrderedInScope(invoke, "IsFocusInside(host)", "e.Handled = true", "IsEnabled"),
            "Handled 写在判据之前 = 焦点在红块里按 Ctrl+S，黄块那条也收不到；" +
            "写在 IsEnabled 之后 = 禁用命令没咽事件，链上别处会补一发");

        Program.Check(
            "焦点不在子树里时直接 return，不碰 Handled（官方 :977-981）",
            FirstGuardReturnsBeforeHandled(invoke, "IsFocusInside(host)", "e.Handled"),
            "out-of-scope 还置 Handled，就是把官方的『让链上别处处理』删了");

        // ⑤ 本库那一处偏离是真的偏离（照抄官方 :974-975 会让快捷键静默全灭）。
        Program.Check(
            "焦点读数两条都在：XamlRoot 有就读根、没有退窗口级（不照抄官方 :974-975）",
            FocusReadoutHasBothArms(focusInside) &&
            focusInside.Contains("host.XamlRoot", StringComparison.Ordinal) &&
            focusInside.Contains("root is null", StringComparison.Ordinal),
            "只留 (root) 那一条 = UWP 根树没有 XamlRoot 时这条 fluent 变假旋钮");

        Program.Check(
            "焦点取不到当『不在』（官方 :977 那一支覆盖 null）",
            focusInside.Contains("focused is null", StringComparison.Ordinal) &&
            focusInside.Contains("return false", StringComparison.Ordinal),
            "null 就当在 = 焦点丢了的时候宿主里每一条快捷键都能打");

        // ⑥ 沿视觉树上溯，含宿主自己（官方 :991-999）。
        Program.Check(
            "上溯用 VisualTreeHelper.GetParent，且先比 ReferenceEquals（宿主自己算在内）",
            descendant.Contains("VisualTreeHelper.GetParent(", StringComparison.Ordinal) &&
            descendant.Contains("ReferenceEquals(current, host)", StringComparison.Ordinal),
            "自己写父链或漏掉『焦点就是宿主』那一支，都会把合法触发判成越界");

        // ⑦ 换槽不重挂 + 委托读槽。
        var reuseBranch = ReuseBranch(apply);

        Program.Check(
            "定义没变那一条分支只换槽，不重挂委托（官方 clear-and-re-add 的代价这里不收）",
            ReuseSwapsSlotOnly(reuseBranch),
            $"分支体：{reuseBranch}");

        // 反捕获奖的判据不能写成"体里不许出现 command.Execute"——读槽之后照样要赋给局部变量再用。
        // 真正会坏的是把命令<b>值</b>传进委托：那才是"闭包停在旧 state"。所以判签名收的是 Entry。
        Program.Check(
            "委托执行时读的是槽里的命令（entry.Command），Invoke 收的是 Entry 不是 Command",
            ReadsSlot(invoke),
            "改成传 Command 进来 = 第一轮有效、之后按同一个键没反应（闭包停在旧 state）");

        // ⑧ 订阅三件套同名 + 卸载真解绑 + 摘表。
        Program.Check(
            "Invoked 的 += 与 -= 落在同一个名字上（entry.Native）",
            attach.Contains("entry.Native.Invoked += handler", StringComparison.Ordinal) &&
            detach.Contains("entry.Native.Invoked -= handler", StringComparison.Ordinal),
            "两边接收者不同名 = 摘的是另一只对象，委托永远解不掉");

        Program.Check(
            "拆之前逐条解绑：ClearAccelerators 里先 DetachEntry 再 Clear 集合",
            IndexOfFirst(clear, "DetachEntry(") >= 0 &&
            IndexOfFirst(clear, "DetachEntry(") < IndexOfFirst(clear, "KeyboardAccelerators.Clear()"),
            "先 Clear 集合再解绑也行，但这一族的顺序与 InputApplier 一致才不分裂");

        Program.Check(
            "Unmount 里既解绑又摘表（每个按控件建表的类都必须在 Unmount 里摘掉）",
            unmount.Contains("ClearAccelerators(control)", StringComparison.Ordinal) &&
            unmount.Contains("Entries.Remove(control)", StringComparison.Ordinal),
            "不摘表 = 换宿主之后旧条目还在被读；不解绑 = 旧委托跟着旧快捷键一起被钉住");

        Program.Check(
            "这张按宿主建的表是弱键的（WeakTable<UIElement, List<Entry>>）",
            handler.Contains("WeakTable<UIElement, List<Entry>>", StringComparison.Ordinal),
            "强引用表 = 宿主丢了记账还在，宿主那一整棵原生树跟着不放");

        Program.Check(
            "委托不吃 sender：lambda 首参是 _，Invoke 签名里没有 sender 形参",
            attach.Contains("(_, e) => Invoke(host, entry, e)", StringComparison.Ordinal) &&
            !invoke.Contains("sender", StringComparison.Ordinal),
            "按 sender 查表在本仓真机犯过：WinRT 交回的托管包装不保证同一个，静默不执行");

        // ⑨ 原生快捷键只写 Key + Modifiers（官方 :966-969）。
        Program.Check(
            "原生 KeyboardAccelerator 只写 Key + Modifiers（官方 :966-969；IsEnabled 不进声明块）",
            attach.Contains("Key = command.Accelerator!.Key", StringComparison.Ordinal) &&
            attach.Contains("Modifiers = command.Accelerator.Modifiers", StringComparison.Ordinal) &&
            !Regex.IsMatch(attach, @"KeyboardAccelerator\s*\{[^}]*IsEnabled", RegexOptions.Singleline),
            "写了 IsEnabled 就把『禁用时咽掉事件』那条官方语义改成了『禁用时不响应事件』");

        // ⑩ 子树报给协调器的递归卸载。
        Program.Check(
            "子树同时报给 ChildrenOf 与 PanelOf（递归卸载顺着这一对走）",
            childrenOf.Contains("new[] { element.Child }", StringComparison.Ordinal) &&
            panelOf.Contains("=> control", StringComparison.Ordinal),
            "不报的话换页时子级里的钩子与事件跳板永远留在表里（『反复切页内存一直涨』）");

        Program.Check(
            "注册表里有这一条：Register<CommandHostElement, CommandHostHandler>()",
            registry.Contains("Register<CommandHostElement, CommandHostHandler>()", StringComparison.Ordinal),
            "没注册的话工厂编得过、一渲染就 NotSupportedException —— 空壳");

        // ── 四、判别力自证（内存里变异，判据必须翻红） ──────────────

        Program.Check(
            "变异：Handled 挪到判作用域之前 → 那条次序判据翻红",
            !OrderedInScope(
                invoke.Replace("e.Handled = true;", string.Empty, StringComparison.Ordinal) + "e.Handled = true;",
                "IsFocusInside(host)", "e.Handled = true", "IsEnabled"),
            "判据不红就是这条钉不住东西");

        Program.Check(
            "变异：去掉包住 Hidden 的那个 if → 那条条件判据翻红",
            !HiddenIsConditional(apply.Replace("if (wanted.Count > 0)", string.Empty, StringComparison.Ordinal)),
            "判据不红就是这条钉不住东西");

        Program.Check(
            "变异：换内容改成重建 → 那条 patch 判据翻红",
            !update.Replace("PatchPanelChildren(", "RebuildChildren(", StringComparison.Ordinal)
                .Contains("PatchPanelChildren(", StringComparison.Ordinal),
            "判据不红就是这条钉不住东西");

        Program.Check(
            "变异：复用分支里重挂委托 → 那条『换槽不重挂』判据翻红",
            !ReuseSwapsSlotOnly(reuseBranch + "\nentry.Native.Invoked += handler;"),
            "判据不红就是这条钉不住东西");

        Program.Check(
            "变异：委托改读传进来的命令值（官方 :970 那个 var command = cmd 的形状）→ 读槽判据翻红",
            !ReadsSlot(invoke.Replace("entry.Command", "command", StringComparison.Ordinal)),
            "判据不红就是这条钉不住东西");

        Program.Check(
            "变异：Invoke 的形参改成收 Command → 同一条判据翻红",
            !ReadsSlot(invoke.Replace("Entry entry,", "Entry entry, Command command,", StringComparison.Ordinal)),
            "判据不红就是这条钉不住东西");

        Program.Check(
            "变异：官方那句拿不到 XamlRoot 就不触发被照抄 → 偏离判据翻红",
            !FocusReadoutHasBothArms(
                focusInside.Replace("FocusManager.GetFocusedElement()", "null", StringComparison.Ordinal)),
            "哪天有人『修成和官方逐字一样』，这条要响——它守的是本库现读出来的平台事实");

        Program.Check(
            "变异：不摘表 → 那条 Unmount 判据翻红",
            !unmount.Replace("Entries.Remove(control);", string.Empty, StringComparison.Ordinal)
                .Contains("Entries.Remove(control)", StringComparison.Ordinal),
            "判据不红就是这条钉不住东西");
    }

    /// <summary>
    /// "焦点判据在 <c>Handled</c> 之前、<c>IsEnabled</c> 在 <c>Handled</c> 之后"。
    /// 官方 <c>:983-984</c> 两行的次序就是这一条，所以三个记号名做成参数——
    /// 同一个函数既量我们（<c>IsFocusInside</c>）也量官方（<c>IsDescendantOf</c>）。
    /// </summary>
    private static bool OrderedInScope(string body, string scope, string handled, string enabled)
    {
        var atScope = IndexOfFirst(body, scope);
        var atHandled = IndexOfFirst(body, handled);
        var atEnabled = IndexOfFirst(body, enabled);

        return atScope >= 0 && atHandled > atScope && atEnabled > atHandled;
    }

    /// <summary>焦点不在时那一句 return 必须排在写 Handled 之前。</summary>
    private static bool FirstGuardReturnsBeforeHandled(string body, string guard, string handled)
    {
        var at = IndexOfFirst(body, guard);
        var returned = IndexOfFirst(body, "return;");
        var wrote = IndexOfFirst(body, handled);

        return at >= 0 && returned > at && (wrote < 0 || wrote > returned);
    }

    /// <summary>
    /// 那一行 <c>KeyboardAcceleratorPlacementMode.Hidden</c> 是否写在条件里。
    /// 官方 <c>:959-960</c> 是<b>不带花括号</b>的 <c>if (…) 一句赋值</c>，我们的是
    /// <c>if (…) { 一句赋值 }</c>，两种都得认——所以先看语句起点到这一行之间有没有
    /// <c>if (</c>（无花括号那一支），再看包住它的块挂在什么控制语句上（有花括号那一支）。
    /// </summary>
    private static bool HiddenIsConditional(string body)
    {
        var wrote = IndexOfFirst(body, "KeyboardAcceleratorPlacementMode.Hidden");
        if (wrote < 0)
        {
            return false;
        }

        var start = StatementStartBefore(body, wrote);
        if (start < 0)
        {
            return false;
        }

        // 无花括号：if 的头就在同一句里。
        if (body[(start + 1)..wrote].Contains("if (", StringComparison.Ordinal))
        {
            return true;
        }

        // 有花括号：起点必须是块首，且那个块挂在 if 上。
        return body[start] == '{' && HeaderIsIf(body, start);
    }

    /// <summary>块首 <paramref name="brace"/> 往上配对的圆括号，它的头是不是 <c>if</c>。</summary>
    private static bool HeaderIsIf(string body, int brace)
    {
        var i = PreviousNonWhitespace(body, brace);
        if (i < 0 || body[i] != ')')
        {
            return false;
        }

        var open = MatchingParenBackward(body, i);
        if (open < 0)
        {
            return false;
        }

        var wordEnd = PreviousNonWhitespace(body, open);
        if (wordEnd < 1 || body[wordEnd] != 'f' || body[wordEnd - 1] != 'i')
        {
            return false;
        }

        var before = wordEnd - 2;

        // 前面不能再粘字母或下划线，否则 elseif / verifyif 这类也算过。
        return before < 0 || (!char.IsLetterOrDigit(body[before]) && body[before] != '_');
    }

    private static bool FocusReadoutHasBothArms(string body) =>
        body.Contains("FocusManager.GetFocusedElement()", StringComparison.Ordinal) &&
        body.Contains("FocusManager.GetFocusedElement(root)", StringComparison.Ordinal);

    /// <summary>
    /// 委托体读的是<b>槽</b>（<c>entry.Command</c>），且 <c>Invoke</c> 的形参表里
    /// 没有把命令<b>值</b>递进来（<c>Command command</c>）。
    /// 第二条不是冗余：值一旦进形参，体里就算还提一句 <c>entry.Command</c> 也已经是旧闭包的形状。
    /// </summary>
    private static bool ReadsSlot(string body) =>
        body.Length > 0 &&
        body.Contains("entry.Command", StringComparison.Ordinal) &&
        !body.Contains("Command command", StringComparison.Ordinal);

    /// <summary>
    /// "定义没变就复用"那一条分支只换槽、不动订阅。判据做成函数是为了能拿变异文本再跑一遍。
    /// </summary>
    private static bool ReuseSwapsSlotOnly(string branch) =>
        branch.Length > 0 &&
        branch.Contains("entries[i].Command = wanted[i]", StringComparison.Ordinal) &&
        !branch.Contains("Invoked +=", StringComparison.Ordinal) &&
        !branch.Contains("Invoked -=", StringComparison.Ordinal);

    /// <summary>取"定义没变就复用"那一条分支的体（从 SameDefinitions 之后的第一个块花括号起）。</summary>
    private static string ReuseBranch(string applyBody)
    {
        var at = applyBody.IndexOf("SameDefinitions(", StringComparison.Ordinal);
        if (at < 0)
        {
            return string.Empty;
        }

        var brace = applyBody.IndexOf('{', at);
        if (brace < 0)
        {
            return string.Empty;
        }

        var depth = 0;
        for (var i = brace; i < applyBody.Length; i++)
        {
            if (applyBody[i] == '{') depth++;
            else if (applyBody[i] == '}' && --depth == 0) return applyBody.Substring(brace + 1, i - brace - 1).Trim();
        }

        return string.Empty;
    }

    /// <summary>形参表里的每一项，规范化成 <c>"类型 名字"</c>（去掉命名空间前缀与默认值）。</summary>
    private static string[] ParamsAfter(string code, string marker)
    {
        var at = code.IndexOf(marker, StringComparison.Ordinal);
        if (at < 0)
        {
            return Array.Empty<string>();
        }

        var open = code.IndexOf('(', at);
        if (open < 0)
        {
            return Array.Empty<string>();
        }

        var close = MatchingParen(code, open);
        if (close < 0)
        {
            return Array.Empty<string>();
        }

        return SplitTopLevel(code[(open + 1)..close])
            .Select(NormalizeParam)
            .Where(static s => s.Length > 0)
            .ToArray();
    }

    private static string NormalizeParam(string raw)
    {
        var text = raw.Trim();

        // 官方工厂那条写成 Core.Command[] / Core.CommandHostElement，比对时去掉前缀。
        text = text.Replace("Core.", string.Empty, StringComparison.Ordinal);

        var parts = text.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);

        return parts.Length == 2 ? $"{parts[0].Trim()} {parts[1].Trim().Split('=')[0].Trim()}" : string.Empty;
    }

    private static int MatchingParen(string code, int open)
    {
        var depth = 0;
        for (var i = open; i < code.Length; i++)
        {
            if (code[i] == '(') depth++;
            else if (code[i] == ')' && --depth == 0) return i;
        }

        return -1;
    }

    private static int MatchingParenBackward(string code, int close)
    {
        var depth = 0;
        for (var i = close; i >= 0; i--)
        {
            if (code[i] == ')') depth++;
            else if (code[i] == '(' && --depth == 0) return i;
        }

        return -1;
    }

    private static IEnumerable<string> SplitTopLevel(string text)
    {
        var depth = 0;
        var start = 0;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            if (c is '(' or '<' or '[' or '{') depth++;
            else if (c is ')' or '>' or ']' or '}') depth--;
            else if (c == ',' && depth == 0)
            {
                yield return text[start..i];
                start = i + 1;
            }
        }

        if (start < text.Length)
        {
            yield return text[start..];
        }
    }

    private static int IndexOfFirst(string haystack, string needle) =>
        haystack.IndexOf(needle, StringComparison.Ordinal);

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

    private static int PreviousNonWhitespace(string code, int before)
    {
        for (var i = before - 1; i >= 0; i--)
        {
            if (!char.IsWhiteSpace(code[i])) return i;
        }

        return -1;
    }

    /// <summary>语句起点：往回找最近的一个 <c>;</c> 或花括号（找不到返回 -1）。</summary>
    private static int StatementStartBefore(string code, int at)
    {
        for (var i = at - 1; i >= 0; i--)
        {
            if (code[i] is ';' or '{' or '}') return i;
        }

        return -1;
    }

    /// <summary>取到分号为止的一行声明（用于"体是空的"那种记录）；取不到返回空。</summary>
    private static string DeclarationUpToSemicolon(string code, string marker)
    {
        var at = code.IndexOf(marker, StringComparison.Ordinal);
        if (at < 0) return string.Empty;

        var semi = code.IndexOf(';', at);
        return semi < 0 ? string.Empty : code.Substring(at, semi - at + 1).Trim();
    }

    /// <summary>
    /// 取方法体。块体取配对花括号，<b>表达式体（=&gt; … ;）取到分号</b>——
    /// <c>ChildrenOf</c> 与 <c>PanelOf</c> 就是表达式体，只按花括号取会取到隔壁方法的 {。
    /// </summary>
    private static string Body(string code, string marker)
    {
        var at = code.IndexOf(marker, StringComparison.Ordinal);
        if (at < 0) return string.Empty;

        var open = marker.EndsWith("(", StringComparison.Ordinal)
            ? at + marker.Length - 1
            : code.IndexOf('(', at);
        if (open < 0) return string.Empty;

        var close = MatchingParen(code, open);
        if (close < 0) return string.Empty;

        var after = close + 1;
        while (after < code.Length && char.IsWhiteSpace(code[after])) after++;
        if (after >= code.Length) return string.Empty;

        if (code[after] == '=' && after + 1 < code.Length && code[after + 1] == '>')
        {
            var semi = code.IndexOf(';', after);
            return semi < 0 ? string.Empty : code.Substring(at, semi - at + 1);
        }

        if (code[after] != '{') return string.Empty;

        var depth = 0;
        for (var i = after; i < code.Length; i++)
        {
            if (code[i] == '{') depth++;
            else if (code[i] == '}' && --depth == 0) return code.Substring(at, i - at + 1);
        }

        return string.Empty;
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
