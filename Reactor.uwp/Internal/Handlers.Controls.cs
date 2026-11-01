using System;
using System.Collections.Generic;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Navigation;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using MuxControls = Microsoft.UI.Xaml.Controls;
using MuxAnim = Windows.UI.Xaml.Media.Animation;
using Reactor.Uwp.Hosting;
using ReactorApplication = Reactor.Uwp.Hosting.ReactorApplication;

namespace Reactor.Uwp.Internal;

/// <summary>
/// 受控 <c>SelectedIndex</c> 的目标值。弱表的值必须是引用类型，<c>int</c> 装不进去，
/// 所以套一层盒子。
/// </summary>
/// <remarks>
/// <b><see cref="Tag"/> 只有 <c>NavigationView</c> 会填</b>（另外三个受控控件
/// 只有下标通道）。它存的是<b>声明值</b>而不是解析结果：补发的时候要按此刻的
/// <c>MenuItems</c> 重新解析一次——菜单在 <c>Loaded</c> 之前可能是空的，
/// 事先解析成下标会解析出"越界"这个假结论。
/// </remarks>
internal sealed class SelectedTarget
{
    public SelectedTarget(int index, string? tag = null)
    {
        Index = index;
        Tag = tag;
    }

    public int Index { get; }

    /// <summary>tag 通道的声明值；<c>null</c> = 这次是按 <see cref="Index"/> 寻址。</summary>
    public string? Tag { get; }
}

/// <summary>
/// <c>SelectionChangedEventArgs</c> 的判读：<b>这一发是"选中了东西"，还是"只是取消了选中"</b>。
/// </summary>
/// <remarks>
/// <b>这是整个受控选择链里最硬的一条判据，因为它来自事件参数而不是值。</b>
/// <para>
/// 出处（<c>tools/winui2-ref/dev/RadioButtons/</c>）：
/// <list type="bullet">
///   <item><c>RadioButtons.cpp:378</c>　事件就是这么抛的：
///         <c>SelectionChangedEventArgs({ previousSelectedItem }, { newSelectedItem })</c>
///         ——<b>参数里有 AddedItems / RemovedItems</b>。</item>
///   <item><c>RadioButtons.cpp:407-431</c>　用户点一下会同时走<b>两条独立路径</b>：
///         新项 Checked → <c>Select(N)</c>；旧项 Unchecked → <c>Select(-1)</c>。</item>
///   <item><c>RadioButtons.cpp:382-401</c> <c>GetDataAtIndex(-1, …)</c> 显式
///         <c>return nullptr</c> → 取消那发的 <c>AddedItems</c> 是
///         <b><c>{ null }</c>（Count 为 1，元素是 null）</b>。</item>
/// </list>
/// </para>
/// <para>
/// <b>为什么非它不可。</b>两条路径都被 <c>m_currentlySelecting</c> 保护（互斥），但
/// <b>谁先谁后没有保证</b>——实测日志里 <c>-1</c> 有时在真值前 3ms、有时在真值后 4ms。
/// 于是：<c>SelectedIndex</c> 的值、控件的就绪状态、到达顺序<b>全都无法区分</b>这两发，
/// 只有 <c>AddedItems</c> 能。按值过滤（丢 -1）会误伤真实的"清空选择"；
/// 取"最后一发"则有一半概率拿到 -1，把 state 打成非法值——表现就是
/// <b>"点了之后回调不再更新"</b>（state 停在 -1，界面上没有任何一项被选中）。
/// </para>
/// </remarks>
internal static class SelectionArgs
{
    /// <summary>
    /// 这一发是否真的选中了一个东西。<c>false</c> = 只是取消了选中，不应回调给用户。
    /// </summary>
    /// <remarks>
    /// 判据是"<b>有没有非 null 的项</b>"而不是"<c>Count &gt; 0</c>"：
    /// 取消那一发的 <c>AddedItems</c> 是 <c>{ null }</c>，<c>Count</c> 是 1，
    /// 只看数量会把最需要拦掉的那一发放过去。
    /// </remarks>
    public static bool SelectedSomething(SelectionChangedEventArgs args)
    {
        var added = args.AddedItems;

        for (var i = 0; i < added.Count; i++)
        {
            if (added[i] is not null)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// 「取消选中」被闸门吞掉之后，<b>把受控值纠正回控件</b>。
/// </summary>
/// <remarks>
/// <b>它补的是闸门留下的那个洞。</b>闸门判对了（那一发确实不是用户意图，必须吞），
/// 但吞掉只保住了 <c>state</c>——<b>控件自己已经被拨走了</b>。出事的那一步是：
/// 两个触发点，都抄自 <c>tools/winui2-ref/dev/RadioButtons/RadioButtons.cpp</c>：
/// <list type="number">
///   <item><b>点当前已选中项。</b>点已勾选的那一项时 <c>IsChecked</c> 只有
///         <c>true → false</c>，<b>只发 Unchecked、不发 Checked</b>——
///         <c>OnChildChecked</c>（cpp:407）压根不在场。
///         <c>OnChildUnchecked</c>（cpp:421-435）守的是"被取消的正是当前选中项"，
///         此刻成立 → <c>Select(-1)</c>（cpp:431）。而 <c>Select(-1)</c> 里的
///         <c>GetDataAtIndex(-1, true)</c>（cpp:382-405）取不到元素，
///         <b>没有任何一项被勾回来</b>，依赖属性照样被写成 <c>-1</c>（cpp:376-377）。
///         <b>即 WinUI 2 里点已选中项确实会清空选中</b>——这是它的行为，不是我们的 bug。</item>
///   <item><b>选中项被虚拟化回收。</b><c>OnRepeaterElementClearing</c>（cpp:304-315）
///         见被回收的元素是勾选中的，直接 <c>Select(-1)</c>，后面没有任何补救。
///         滚动、折叠、切页都走这条路。</item>
/// </list>
/// 两种情况下事件都以 <c>AddedItems = { null }</c> 抛出，闸门按判据零正确吞掉 →
/// <b>回调不来，state 还是旧值，但控件停在"无选中"</b>。
/// 结果就是用户看到的"点了没反应"：state 有值、界面无选中，两边对不上，
/// 而且<b>再点同一项也不会有变化</b>（内部已是 -1，点它反而会重新选中并放行，
/// 于是表现为"点两下才有一次反应"）。
/// <para>
/// <b>为什么必须延迟而不是当场写。</b>这一发事件是在 WinUI 的
/// <c>m_currentlySelecting</c> 期间派发的（<c>Select</c> 用 <c>gsl::finally</c>
/// 把它撑到返回为止，cpp:361-365）。此刻写 <c>SelectedIndex</c> 会被
/// <c>Select</c> 的第一行守卫挡掉——<b>写了也白写</b>。所以排到派发器上下一轮。
/// </para>
/// <para>
/// <b>为什么只对"取消选中"这一道纠正。</b>其余三道不能碰：
/// <list type="bullet">
///   <item>未就绪 / 重建中：控件此刻的值就是它该有的值，纠正等于把用户操作抹掉；</item>
///   <item>回声：值本来就对，纠正会自激成死循环。</item>
/// </list>
/// </para>
/// <para>
/// <b>不会自激。</b>纠正写回触发的那发事件 <c>AddedItems</c> 里有实项 → 判据零放行 →
/// 判据三（回声）命中 → 被吞，且它的判定是 <see cref="SelectionVerdict.Echo"/>，
/// 不再触发纠正。一轮即止。
/// <para>
/// 唯一例外是<b>受控值越界</b>：越界下标取不到数据，事件照样以"无实项"抛回来 →
/// 判据零命中 → 再纠正 → 再抛。所以 <see cref="Schedule"/> 里先用条目数挡一道——
/// 越界时控件根本无法兑现这个值，纠正没有意义。回归用例 INV8。
/// </para>
/// </remarks>
internal static class SelectionRestore
{
    /// <summary>
    /// 排到派发器上下一轮，把受控目标值写回控件。
    /// </summary>
    /// <param name="control">控件。</param>
    /// <param name="pending">"本控件上有一笔待兑现的纠正"标记表（各 handler 自建）。</param>
    /// <param name="targets">该 handler 的受控目标表。</param>
    /// <param name="itemCount">控件当前的条目数（越界判断要用）。</param>
    /// <param name="readIndex">读控件当前选中下标（兑现前复查要用）。</param>
    /// <param name="apply">写回动作（各 handler 自己的 <c>ApplySelectedIndex</c>）。</param>
    /// <remarks>
    /// <b><paramref name="pending"/> 为什么由调用方建、而不是本类静态持有。</b>
    /// 它是"按控件建的表"，而按控件建的表有一条硬契约：<b>必须在
    /// <c>Unmount</c> 里摘掉</c>（否则控件走了、条目还在）。本类不是 handler，
    /// 没有 <c>Unmount</c> 这个时机；表放在各 handler 里，摘除就自然落在
    /// 它们各自的 <c>Unmount</c> 里，这张表也就进了那条契约的视野。
    /// </remarks>
    public static void Schedule<TControl>(
        TControl control,
        WeakTable<TControl, bool> pending,
        WeakTable<TControl, SelectedTarget> targets,
        Func<TControl, int> itemCount,
        Func<TControl, int> readIndex,
        Action<TControl, int> apply)
        where TControl : DependencyObject
    {
        // 没有受控目标 = 这个控件不受控，用户怎么拨都是他自己的事，不纠正。
        if (!targets.TryGetValue(control, out var target) || target is null || target.Index < 0)
        {
            return;
        }

        var expected = target.Index;

        // 越界值不纠正。<c>GetDataAtIndex</c> 取不到数据（<c>cpp:401</c> 对 -1 显式
        // <c>return nullptr</c>，越界同理），写进去也不会真的选中，事件却照样以
        // "AddedItems 无实项"抛回来 → 判据零命中 → 再纠正 → 再抛。
        // 越界时控件无法兑现这个值，纠正没有意义，且是唯一可能自激的情形。
        if (expected >= itemCount(control))
        {
            return;
        }

        var dispatcher = control.Dispatcher;

        if (dispatcher is null)
        {
            return;
        }

        pending[control] = true;

        _ = dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
        {
            // 记号是一次性的：先看它还开不开，开着就吃掉。
            // 关着 = 这期间来过一次真实选中（同一次手势的第二发），
            // 那一笔已经把用户的选择交给了 state，这次纠正已经过时。
            if (!pending.TryGetValue(control, out var armed) || !armed)
            {
                return;
            }

            pending[control] = false;

            // 回写是异步的：这中间可能已经 Unmount（目标被清掉），
            // 也可能受控值已经被改过。两种情况都不要再动手。
            if (!targets.TryGetValue(control, out var now) || now is null || now.Index != expected)
            {
                return;
            }

            // 兑现前最后一道复查：控件此刻若停在一个"有主人"的值上
            // （非负、且不等于受控目标），那就是用户<b>刚选的</b>值——
            // 覆盖它正是"点了弹回原样"。真机事故里
            // <c>受控下发 ComboBox#5: 1 → 0</c> 就是这一笔：控件当时是 1，
            // 写进去的是 0。第二发若被别道闸吞掉（例如控件尚未 Loaded），
            // <see cref="Cancel"/> 就不会被调用，只剩这道复查能挡住它。
            // 停在 -1 上才是"取消选中"该纠正的形状。
            var current = readIndex(control);

            if (current >= 0 && current != expected)
            {
                ReactorLog.Gate(
                    $"{typeof(TControl).Name} 纠正收手：控件停在 {current}" +
                    $"（受控目标是 {expected}）—— 那是用户刚选的值");
                return;
            }

            apply(control, expected);
        });
    }

    /// <summary>
    /// 作废这个控件上还没兑现的纠正。
    /// </summary>
    /// <remarks>
    /// <b>2026-10 事故的直接修复点。</b>"取消选中"这一发被吞时排下的纠正，
    /// 只有在<b>它确实是一次完整手势</b>时才该兑现——典型是"点当前已选中项"：
    /// 控件被拨到 -1，之后没有第二发，得靠纠正拉回受控值。
    /// <para>
    /// 但 <c>ComboBox</c>（以及一切 <c>Selector</c>）一次手势会抛<b>两发</b>：
    /// 先取消旧的、再选中新的，而且到达顺序没有保证
    /// （见 <c>SelectionGate</c> 类注释）。第一发排下的纠正如果照常兑现，
    /// 就会把用户刚选的值覆盖回受控旧值——真机日志
    /// <c>受控下发 ComboBox#5: 1 → 0</c> 就是这一笔：
    /// 控件当时是用户选的 1，写进去的是旧值 0，而全程<b>没有任何一次用户回调</b>
    /// 落地（回调永远等不到，因为控件已经被改回去了）。
    /// </para>
    /// <para>
    /// 所以每放行一发真实选中，就把该控件上待兑现的纠正作废。
    /// 判据是"之后有没有真实选中"，不是"目标值变没变"——后者在这条链路上
    /// 永远为假（回调没触发 ⇒ state 没变 ⇒ 目标没变 ⇒ 旧的复查放行 ⇒ 盖掉用户选择）。
    /// </para>
    /// </remarks>
    public static void Cancel<TControl>(TControl control, WeakTable<TControl, bool> pending)
        where TControl : DependencyObject
        => pending[control] = false;
}

/// <summary>下拉框。</summary>
/// <remarks>
/// <b>受控时序与 <see cref="RadioButtonsHandler"/> 同源，且两边现在都有源码可引：</b>RadioButtons 那份
/// 有 WinUI 源码行号可引，ComboBox 属于 XAML 核心的 <c>Selector</c>
/// （<c>dxaml/xcp/dxaml/lib/Selector_Partial.cpp</c>，4,694 行；2026-10-18 复核更正：
/// 这里原写"未开源"，是照 WinUI 2 的 <c>dev/X/X.cpp</c> 猜路径没猜着，不是真没有）。能确定的是
/// 它同样具备那三个特征——① items 在下拉首次打开前不 realize；② 重建 items 会重置选中；
/// ③ 受控写回会触发 <c>SelectionChanged</c> 回声。所以这里套同一套闸门，
/// 不是把它的行为假定成 RadioButtons，而是<b>这套闸门对任何 Selector 都成立</b>：
/// 未进树时的事件没人能定义它的语义，重建期间的选中变化有明确因果作者。
/// </remarks>
internal sealed class ComboBoxHandler : ElementHandler<ComboBoxElement, ComboBox>
{
    private static readonly WeakTable<ComboBox, Action<int>?> Callbacks = new();

    /// <summary><c>SelectedIndex</c> 受控：写回会触发 SelectionChanged，需要回声抑制。</summary>
    private static readonly EchoGuard SelectionEcho = new();

    /// <summary>最近一次下发的受控值：Loaded 那一刻要重放。</summary>
    private static readonly WeakTable<ComboBox, SelectedTarget> Targets = new();

    /// <summary>正在整批重建 items：期间的选中事件是 Selector 的副作用，不是用户操作。</summary>
    private static readonly WeakTable<ComboBox, bool> Rebuilding = new();
    private static readonly WeakTable<ComboBox, bool> RestorePending = new();

    /// <summary>
    /// 此刻是不是<b>我们自己在写</b> <c>SelectedIndex</c>（受控下发或异步回写）。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="Rebuilding"/> 同构，只是那道是给 <c>Selector</c> 的
    /// <c>Items.Clear()</c> 用的，这道是给我们自己的写入用的。
    /// <para>
    /// <b>为什么非有它不可。</b>在"未就绪"的窗口里，我们写的和用户拨的会抛出
    /// <b>值完全相同</b>的事件：受控目标正好是 1，我们把它写成 1 抛一发
    /// <c>SelectedIndex=1</c>，用户把控件拨回 1 也抛一发 <c>SelectedIndex=1</c>。
    /// 光看值分不开，可两者含义相反——前者是回声，后者是真实意图。
    /// 少了这道旗标，"用户点回受控值"会被当成我们写的而<b>不记账</b>，
    /// 于是先前记下的那一次<b>过期了却没作废</b>，进树时按过期的旧意图补发，
    /// 把用户最后的选择整个盖掉（随机序列 #2478 复现的就是这一格）。
    /// </para>
    /// </remarks>
    private static readonly WeakTable<ComboBox, bool> Applying = new();

    /// <summary>
    /// 未就绪期间被吞掉、但值不是受控目标的那一发，记下来等进树补发。
    /// 判据见 <see cref="SelectionGate.ShouldDeferNotReady"/>。
    /// </summary>
    private static readonly WeakTable<ComboBox, int> Deferred = new();

    /// <summary>挂在控件上的 <c>SelectionChanged</c> 委托（Unmount 要拿它解绑）。语义与 <c>RadioButtonsHandler.Handlers</c> 一致，详见那边的注释。</summary>
    private static readonly WeakTable<ComboBox, SelectionChangedEventHandler?> Handlers = new();

    protected override ComboBox Mount(Reconciler reconciler, ComboBoxElement element)
    {
        var combo = new ComboBox
        {
            Header = element.Header,
            PlaceholderText = element.PlaceholderText ?? string.Empty,
            IsEditable = element.IsEditable,
            IsTextSearchEnabled = element.IsTextSearchEnabled,
        };

        foreach (var item in element.Items ?? Array.Empty<string>())
        {
            combo.Items.Add(item);
        }

        // 先挂带闸的回调，再写 SelectedIndex——这次受控写回不能冒出去当用户输入。
        Rebind(combo, element.OnSelectedIndexChanged);
        ApplySelectedIndex(combo, element.SelectedIndex);

        ReadyGate.Arm(combo, ctl =>
        {
            // 补发排在重放之前：进树之前的那一次真实点击先交出去，
            // 否则重放会把它盖回受控旧值（理由见 RadioButtonsHandler.Mount 的注释）。
            if (FlushDeferred(ctl))
            {
                return;
            }

            if (Targets.TryGetValue(ctl, out var target))
            {
                ApplySelectedIndex(ctl, target.Index);
            }
        });

        return combo;
    }

    protected override void Update(
        Reconciler reconciler,
        ComboBoxElement oldElement,
        ComboBoxElement newElement,
        ComboBox control)
    {
        PropWriter.Set(oldElement.Header, newElement.Header, value => control.Header = value);
        PropWriter.Set(
            oldElement.PlaceholderText,
            newElement.PlaceholderText,
            value => control.PlaceholderText = value ?? string.Empty);

        // 可编辑 / 敲字跳转都是<b>模式开关</b>，不是往 SelectedIndex 上写值：
        // 打开可编辑不会把下标改成"文本"，关掉敲字跳转也不会动当前选中。
        // 因此这两笔与 Header 那一族同形，登记为惰性即可（见契约第九道的登记表）。
        PropWriter.Set(oldElement.IsEditable, newElement.IsEditable, value => control.IsEditable = value);
        PropWriter.Set(
            oldElement.IsTextSearchEnabled,
            newElement.IsTextSearchEnabled,
            value => control.IsTextSearchEnabled = value);

        if (!PropWriter.SequenceEqual(oldElement.Items, newElement.Items))
        {
            ReplaceItems(control, newElement.Items);
        }

        ApplySelectedIndex(control, newElement.SelectedIndex);

        Rebind(control, newElement.OnSelectedIndexChanged);
    }

    protected override void Unmount(Reconciler reconciler, ComboBox control)
    {
        ReadyGate.Disarm(control);
        SelectionEcho.Forget(control);

        if (Handlers.TryGetValue(control, out var handler) && handler is { } attached)
        {
            control.SelectionChanged -= attached;
            Handlers.Remove(control);
        }

        Callbacks.Remove(control);
        Targets.Remove(control);
        Rebuilding.Remove(control);
        RestorePending.Remove(control);
        Applying.Remove(control);
        Deferred.Remove(control);
    }

    /// <summary>
    /// 整批替换 items。旧实现在这里先记旧值、加完再单独写回一次，两步之间是
    /// Selector 自己重置选中的窗口；改成把整段关进标记位里，写回也落在门内：
    /// 反倒不用关心中间那一发什么时候来。
    /// </summary>
    private static void ReplaceItems(ComboBox control, IReadOnlyList<string>? items)
    {
        var previous = Targets.TryGetValue(control, out var target)
            ? target.Index
            : control.SelectedIndex;

        Rebuilding.Set(control, true);
        try
        {
            control.Items.Clear();
            foreach (var item in items ?? Array.Empty<string>())
            {
                control.Items.Add(item);
            }

            // Clear 会把选中冲掉，加完之后按<b>受控目标值</b>补回去；
            // 用户没给受控值才退回"保持原来的下标"。
            ApplySelectedIndex(control, previous);
        }
        finally
        {
            Rebuilding.Set(control, false);
        }
    }

    /// <summary>受控值落盘：记下目标值（Loaded 兜底要用），值没变就别碰控件。</summary>
    private static void ApplySelectedIndex(ComboBox control, Optional<int> index)
    {
        if (!index.HasValue)
        {
            Targets.Remove(control);
            return;
        }

        ApplySelectedIndex(control, index.Value);
    }

    private static void ApplySelectedIndex(ComboBox control, int index)
    {
        Targets.Set(control, new SelectedTarget(index));

        // 写回策略不看单个控件，看的是它们共同的基类 <c>Selector</c>
        // （见 SelectionPolicy 那段注释）：值已经对了不必写，越界了不许写。
        if (!SelectionPolicy.ShouldApply(control.Items.Count, control.SelectedIndex, index))
        {
            if (SelectionPolicy.IsOutOfRange(control.Items.Count, index))
            {
                ReactorLog.Gate(
                    $"ComboBox{CtlId.Tag(control)} 受控值 {index} 越界" +
                    $"（Items.Count={control.Items.Count}），不下发");
            }

            return;
        }

        // 同 RadioButtons：稳态下不该出现，出现即表示控件在两轮之间漂了。
        ReactorLog.Info(
            ReactorLogChannel.Patch,
            $"受控下发 ComboBox{CtlId.Tag(control)}: {control.SelectedIndex} → {index}");

        // 只在"这一发回声真会走到回声那道闸"时才登记。
        // 否则这条期望会永远挂着，等用户点回同一个值时把真实操作判成回声吞掉。
        // 判据见 SelectionGate.ShouldExpectEcho / INV7。
        if (SelectionGate.ShouldExpectEcho(
                index,
                ReadyGate.IsReady(control),
                Rebuilding.TryGetValue(control, out var busy) && busy))
        {
            SelectionEcho.Expect(control, index);
        }

        // 窗必须关在 finally 上：写入抛异常时若窗永远开着，
        // 该控件<b>之后所有</b>用户点击都会被判成"我们自己写的"→ 从此点了没反应。
        // 与 Rebuilding 同律（契约第十五道：窗开了必须关，且关在 finally / Dispose 上）。
        Applying.Set(control, true);
        try
        {
            control.SelectedIndex = index;
        }
        finally
        {
            Applying.Set(control, false);
        }

        // 写入完了再回头看一眼：这一发的回声到现在还没人来领就撤销登记。
        // 触发的情形比其余 handler 少——ComboBox 通常当场就被 Consume 掉——
        // 但"写了却没抛"是 <c>Selector</c> 允许发生的事（例如内部选中其实已经一样了，
        // <c>EndChange</c> 的 <c>didChange</c> 为假就一发都不抛）。
        // 留着一条没人领的登记，等用户之后选到同一个下标，会被判成框架自己的回声吞掉。
        if (SelectionEcho.CancelIfUnconsumed(control))
        {
            ReactorLog.Gate(
                $"ComboBox{CtlId.Tag(control)} 本次下发无回声 → 撤销登记");
        }
    }

    /// <summary>
    /// 事件 → 用户回调的四道闸门，与 <see cref="RadioButtonsHandler.Dispatch"/> 同构。
    /// </summary>
    /// <remarks>
    /// <b>判据零（事件参数）对 ComboBox 同样成立。</b><c>ComboBox</c> 是 XAML 核心的
    /// <c>Selector</c>（源码在 <c>dxaml/xcp/dxaml/lib/Selector_Partial.cpp</c>：
    /// 属性分派 <c>:147</c>、<c>OnSelectedIndexChanged :547</c>、
    /// <c>RaiseSelectionChanged :1000</c>；换 <c>ItemsSource</c> 时先清选择——
    /// <c>:418</c> 的注释逐字写着 <c>// If we do not have a pending selected index, clear selection</c>），
    /// 但它抛的同样是
    /// <c>SelectionChangedEventArgs</c>：<c>Items.Clear()</c> 那一发的
    /// <c>AddedItems</c> 是空的。判据不依赖"为什么会抛"，只依赖"参数里有没有真东西"，
    /// 所以可以共用。
    /// </remarks>
    private static void Dispatch(ComboBox control, SelectionChangedEventArgs args, Action<int>? callback)
    {
        var value = control.SelectedIndex;
        var tag = CtlId.Tag(control);

        // 前三道交给纯判据（可单测，见 SelectionGate）。回声那道单独判：
        // Consume 有副作用，必须确保前三道都没命中时才调用，否则会白吃登记。
        var verdict = SelectionGate.Decide(
            SelectionArgs.SelectedSomething(args),
            ReadyGate.IsReady(control),
            Rebuilding.TryGetValue(control, out var busy) && busy);

        if (verdict == SelectionVerdict.Pass && SelectionEcho.Consume(control, value))
        {
            verdict = SelectionVerdict.Echo;
        }

        if (SelectionGate.Suppress(verdict))
        {
            ReadyStats.Suppressed++;
            ReactorLog.Gate($"ComboBox{tag} {SelectionGate.Reason(verdict)}，吞 {value}");

            // 受控纠正不属于"有人监听才做的事"——见 ShouldRestoreAfterSuppress
            // 那段注释：这一行放在这里，而不是在门口用 callback 短路掉整道闸。
            if (SelectionGate.ShouldRestoreAfterSuppress(verdict))
            {
                ReactorLog.Gate($"ComboBox{tag} 纠正回受控值（控件停在 {value}）");
                // 登记在 handler 自己这里：这张表按控件建，摘除也要落在
                // 本类的 Unmount 里（契约要求"登记—摘除"成对出现在同一类）。
                RestorePending[control] = true;
                SelectionRestore.Schedule(
                    control, RestorePending, Targets,
                    c => c.Items.Count, c => c.SelectedIndex, ApplySelectedIndex);
            }

            // 同 RadioButtons：未就绪期间那一次真实点击记下来，进树后补发。
            if (verdict == SelectionVerdict.NotReady)
            {
                var target = Targets.TryGetValue(control, out var t) ? t.Index : (int?)null;

                if (SelectionGate.ShouldDeferNotReady(value, target))
                {
                    Deferred.Set(control, value);
                    ReactorLog.Gate(
                        $"ComboBox{tag} 未就绪但值 {value} 不是受控目标 → 记下，进树后补发");
                }
                else if (value >= 0
                    && !(Applying.TryGetValue(control, out var ours) && ours)
                    && Deferred.TryGetValue(control, out var stale))
                {
                    // 值等于受控目标 ⇒ 记不得（分不清是我们写的还是用户拨的），
                    // 但若这一发<b>不是我们自己写出来的</b>，那就是用户亲手把控件
                    // 拨回了受控目标——他改主意了，先前记下的那一次必须作废。
                    // 不作废的后果：进树时按<b>过期的</b>旧意图补发，
                    // 把用户最后的选择整个盖掉（INV15 / 随机序列 #2478）。
                    Deferred.Remove(control);
                    ReactorLog.Gate(
                        $"ComboBox{tag} 用户拨回受控值 {value} → 作废记下的 {stale}");
                }
            }

            ReactorLog.Gate("mutated");

            // 判成"该吞"就必须在这里退出——与 RadioButtonsHandler.Dispatch 同一形状。
            // 少了这一句，下面那段"走到这里的是一次真实选中"会照样跑：
            // 先把刚排下的受控纠正 Cancel 掉，再把被吞的那个值原样发给用户回调。
            return;
        }

        // 走到这里的是一次真实选中：同一手势早先（"取消选中"那一发）排下的纠正
        // 到此作废——它若照常兑现，会把用户刚选的值覆盖回受控旧值。
        // 详见 SelectionRestore.Cancel 的注释（真机事故：ComboBox#5: 1 → 0）。
        SelectionRestore.Cancel(control, RestorePending);

        ReactorLog.Pass($"ComboBox{tag} → 用户回调 SelectedIndex={value}");
        callback?.Invoke(value);
    }

    /// <summary>
    /// 把未就绪期间记下的那一发补发给用户回调（若此刻还成立）。
    /// 与 <c>RadioButtonsHandler.FlushDeferred</c> 同律，详见那边的注释。
    /// </summary>
    private static bool FlushDeferred(ComboBox control)
    {
        if (!Deferred.TryGetValue(control, out var pending))
        {
            return false;
        }

        Deferred.Remove(control);

        Callbacks.TryGetValue(control, out var callback);

        if (callback is null)
        {
            return false;
        }

        var current = control.SelectedIndex;
        var target = Targets.TryGetValue(control, out var t) ? t.Index : (int?)null;

        if (!SelectionGate.ShouldFlushDeferred(pending, current, target))
        {
            ReactorLog.Gate(
                $"ComboBox{CtlId.Tag(control)} 补发收手：控件停在 {current}，记下的是 {pending}");
            return false;
        }

        ReactorLog.Pass($"ComboBox{CtlId.Tag(control)} 就绪后补发 SelectedIndex={pending}");
        callback(pending);
        return true;
    }


    private static void Rebind(ComboBox control, Action<int>? callback)
    {
        if (!Handlers.ContainsKey(control))
        {
            SelectionChangedEventHandler handler = (s, args) =>
            {
                // 用订阅时那个引用（<c>control</c>）查表，不用 <c>sender</c>。
                // 理由见 RadioButtonsHandler.Handlers 字段的注释。
                if (Callbacks.TryGetValue(control, out var current))
                {
                    Dispatch(control, args, current);
                }
            };

            control.SelectionChanged += handler;
            Handlers.Set(control, handler);
        }

        Callbacks[control] = callback;
    }
}

/// <summary>开关（UWP 的 Toggled 事件是唯一的变更通知，没有 IsOnChanged）。</summary>
internal sealed class ToggleSwitchHandler : ElementHandler<ToggleSwitchElement, ToggleSwitch>
{
    private static readonly WeakTable<ToggleSwitch, Action<bool>?> Callbacks = new();

    /// <summary><c>IsOn</c> 受控：写回会触发 Toggled，需要回声抑制。</summary>
    private static readonly EchoGuard ToggleEcho = new();

    /// <summary>
    /// 挂在控件上的 <c>Toggled</c> 委托，Unmount 要拿它解绑。
    /// 语义与 <c>RadioButtonsHandler.Handlers</c> 一致：它同时是"订阅过没有"
    /// 的守卫，生命周期与订阅同起同落，重新挂载时不会再叠加一份委托。
    /// </summary>
    private static readonly WeakTable<ToggleSwitch, Windows.UI.Xaml.RoutedEventHandler> ToggledHandlers = new();

    protected override ToggleSwitch Mount(Reconciler reconciler, ToggleSwitchElement element)
    {
        var toggle = new ToggleSwitch
        {
            Header = element.Header,
            OnContent = element.OnContent,
            OffContent = element.OffContent,
        };

        if (element.IsOn.HasValue)
        {
            toggle.IsOn = element.IsOn.Value;
        }

        // 这里同样要挂 <c>Guard</c>，不能像以前那样直接把 <c>OnIsOnChanged</c>
        // 塞进去：启动时通常只有 Mount、还没有 Update，于是首次 Update 之前
        // 那一发点拨打的是<b>裸回调</b>——它不经过回声抑制（那段窗口里没有受控
        // 写回，所以功能上没事），但也因此<b>不落 Pass 日志</b>，真机回归数出来
        // 的第一发永远是 0 条，看着就像"点了没反应"。挂上 Guard 之后，
        // 四条路径（Mount / Update / 正常 / 补发）的埋点就一致了。
        Rebind(toggle, Guard(toggle, element.OnIsOnChanged));
        return toggle;
    }

    protected override void Update(
        Reconciler reconciler,
        ToggleSwitchElement oldElement,
        ToggleSwitchElement newElement,
        ToggleSwitch control)
    {
        PropWriter.Set(oldElement.Header, newElement.Header, value => control.Header = value);
        PropWriter.Set(oldElement.OnContent, newElement.OnContent, value => control.OnContent = value);
        PropWriter.Set(oldElement.OffContent, newElement.OffContent, value => control.OffContent = value);

        if (newElement.IsOn.HasValue && control.IsOn != newElement.IsOn.Value)
        {
            ReactorLog.Info(
                ReactorLogChannel.Patch,
                $"受控下发 ToggleSwitch{CtlId.Tag(control)}: {control.IsOn} → {newElement.IsOn.Value}");

            ToggleEcho.Expect(control, newElement.IsOn.Value);
            control.IsOn = newElement.IsOn.Value;

            // 写入完了再看一眼：如果这一发回声到现在还没人来领，就把它撤销。
            // 典型成因是 <c>Rebind</c> 排在写入之后、而这一轮
            // <c>OnIsOnChanged</c> 为空——事件处理器里 <c>current?.Invoke(...)</c>
            // 直接空转，<c>Consume</c> 连一次都不会被调用。
            // 留着这条登记，等用户之后拨到同一个值，<c>Consume</c> 会把它认成
            // 框架自己的回声吞掉——表现就是"点了没反应"（INV-T6 有反向对照）。
            if (ToggleEcho.CancelIfUnconsumed(control))
            {
                ReactorLog.Gate(
                    $"ToggleSwitch{CtlId.Tag(control)} 本次下发无回声（回调为空）→ 撤销登记");
            }
        }

        Rebind(control, Guard(control, newElement.OnIsOnChanged));
    }

    protected override void Unmount(Reconciler reconciler, ToggleSwitch control)
    {
        // 先解绑再摘键：顺序反了就是"键没了、订阅还在"，重新挂载会再挂一份。
        if (ToggledHandlers.TryGetValue(control, out var handler))
        {
            control.Toggled -= handler;
            ToggledHandlers.Remove(control);
        }

        ToggleEcho.Forget(control);
        Callbacks.Remove(control);
    }

    /// <summary>
    /// <c>Toggled</c> 是开关唯一的变更通知（没有 <c>IsOnChanged</c>），
    /// 所以回声抑制是它唯一的闸门；同样要把决策记下来——否则"点了之后到底
    /// 有没有进回调"这一段是黑的（ToggleSwitch 是四个受控控件里唯一没埋过的）。
    /// </summary>
    private static Action<bool>? Guard(ToggleSwitch control, Action<bool>? callback) =>
        callback is null
            ? null
            : value =>
            {
                var tag = CtlId.Tag(control);

                if (ToggleEcho.Consume(control, value))
                {
                    ReactorLog.Gate($"ToggleSwitch{tag} 回声，吞 IsOn={value}");
                    return;
                }

                ReactorLog.Pass($"ToggleSwitch{tag} → 用户回调 IsOn={value}");
                callback(value);
            };

    private static void Rebind(ToggleSwitch control, Action<bool>? callback)
    {
        if (!ToggledHandlers.ContainsKey(control))
        {
            Windows.UI.Xaml.RoutedEventHandler handler = (s, _) =>
            {
                // 用订阅时那个引用（<c>control</c>）查表，不用 <c>sender</c>。
                // 理由见 RadioButtonsHandler.Handlers 字段的注释。
                if (Callbacks.TryGetValue(control, out var current))
                {
                    current?.Invoke(control.IsOn);
                }
            };

            control.Toggled += handler;
            ToggledHandlers[control] = handler;
        }

        Callbacks[control] = callback;
    }
}

/// <summary>单选按钮：Checked / Unchecked 两个事件合成为 bool 回调。</summary>
internal sealed class RadioButtonHandler : ElementHandler<RadioButtonElement, RadioButton>
{
    private static readonly WeakTable<RadioButton, Action<bool>?> Callbacks = new();

    /// <summary><c>IsChecked</c> 受控：写回会触发 Checked/Unchecked，需要回声抑制。</summary>
    private static readonly EchoGuard CheckEcho = new();

    /// <summary>
    /// 挂在控件上的两个委托（Checked / Unchecked），Unmount 要拿它们解绑。
    /// 语义与 <c>RadioButtonsHandler.Handlers</c> 一致，详见那边的注释：
    /// <b>它同时是"订阅过没有"的守卫</b>，生命周期与订阅同起同落，
    /// 所以控件被重新挂载时只会摘差值，不会再叠加一份委托。
    /// </summary>
    private static readonly WeakTable<
        RadioButton,
        (Windows.UI.Xaml.RoutedEventHandler? Checked,
         Windows.UI.Xaml.RoutedEventHandler? Unchecked)> Handlers = new();

    protected override RadioButton Mount(Reconciler reconciler, RadioButtonElement element)
    {
        var radio = new RadioButton { Content = element.Label };

        if (element.GroupName is { } group)
        {
            radio.GroupName = group;
        }

        if (element.IsChecked.HasValue)
        {
            radio.IsChecked = element.IsChecked.Value;
        }

        // 同 ToggleSwitch：这里也必须挂 <c>Guard</c>。启动时往往只有 Mount 没有
        // Update，裸回调那一发既不受回声抑制、也不落 Pass 日志，真机回归数出来
        // 就是"0 条回调"，与"点了没反应"无法区分。
        Rebind(radio, Guard(radio, element.OnIsCheckedChanged));
        return radio;
    }

    protected override void Update(
        Reconciler reconciler,
        RadioButtonElement oldElement,
        RadioButtonElement newElement,
        RadioButton control)
    {
        PropWriter.Set(oldElement.Label, newElement.Label, value => control.Content = value);

        if (newElement.GroupName is { } group && oldElement.GroupName != group)
        {
            // 改组名 = 让控件重新去组里做一次互斥，组内已有选中项时自己可能被取消
            // （Checked / Unchecked 就是这么来的）。而本 handler 的订阅是**常驻**的
            // （Rebind:588-598 只换回调、从不退订），所以这一刻一定有人接那一发。
            // 2026-10-18 复核：这里原写"取消几次没有源码可查（RadioButton 不开源）"——不成立，
            // 实现在 dxaml/xcp/dxaml/lib/RadioButton_Partial.cpp：:71-74 把 GroupName 分派给
            // :144 OnGroupNamePropertyChanged，其函数体逐字是 Unregister(旧名) → Register(新名)
            // → UpdateRadioButtonGroup()，一路走到 :473 对"同 parent、非自己、已勾选"的兄弟
            // 调 put_IsChecked。所以"写一次组名会真的改掉兄弟的勾选、而且是程序化写 IsChecked"
            // 是源码确证 —— 窗照开，理由从"代价不对称"换成"确证会抛"。
            // 另一条同源的确定性：DP 层先比 propertyChangedValue = (oldValue != args.m_value)
            // （components/DependencyObject/PropertySystem.cpp:2653，true 才 NotifyPropertyChanged
            // :1621-1623），所以外面那层 `oldElement.GroupName != group` 的短路和内核行为一致。
            using (CheckEcho.Silence(control))
            {
                control.GroupName = group;
            }
        }

        if (newElement.IsChecked.HasValue && control.IsChecked != newElement.IsChecked.Value)
        {
            CheckEcho.Expect(control, newElement.IsChecked.Value);
            control.IsChecked = newElement.IsChecked.Value;

            // 撤销没人领的登记。这个控件的订阅是**常驻**的（Rebind:588-598 只换回调，
            // 不退订），但回调为空时 Invoke 走的是 current?.Invoke 空转 —— Guard 都没包，
            // Consume 一样一次都不会被调用，于是这条路同样会漏出陈旧期望。
            CheckEcho.CancelIfUnconsumed(control);
        }

        Rebind(control, Guard(control, newElement.OnIsCheckedChanged));
    }

    protected override void Unmount(Reconciler reconciler, RadioButton control)
    {
        // 先解绑再摘键：顺序反了就是"键没了、订阅还在"，重新挂载会再挂一份。
        if (Handlers.TryGetValue(control, out var tuple))
        {
            if (tuple.Checked is { } onChecked)
            {
                control.Checked -= onChecked;
            }

            if (tuple.Unchecked is { } onUnchecked)
            {
                control.Unchecked -= onUnchecked;
            }

            Handlers.Remove(control);
        }

        CheckEcho.Forget(control);
        Callbacks.Remove(control);
    }

    /// <summary>
    /// <c>IsChecked</c> 的变更只有 Checked / Unchecked 两个事件，回声抑制是唯一的
    /// 闸门，所以闸门做的每个决策都要记下来——否则"点了之后到底有没有进回调"
    /// 这一段是黑的，真机回归也就没法断言。四个受控控件里最后一个补上埋点的。
    /// </summary>
    private static Action<bool>? Guard(RadioButton control, Action<bool>? callback) =>
        callback is null
            ? null
            : value =>
            {
                var tag = CtlId.Tag(control);

                if (CheckEcho.Consume(control, value))
                {
                    ReactorLog.Gate($"RadioButton{tag} 回声，吞 IsChecked={value}");
                    return;
                }

                ReactorLog.Pass($"RadioButton{tag} → 用户回调 IsChecked={value}");
                callback(value);
            };

    private static void Rebind(RadioButton control, Action<bool>? callback)
    {
        if (!Handlers.ContainsKey(control))
        {
            // 用订阅时那个引用（<c>control</c>），不用回调给的 <c>sender</c>。
            // 理由见 RadioButtonsHandler.Handlers 字段的注释。
            Windows.UI.Xaml.RoutedEventHandler onChecked = (s, _) => Invoke(control, true);
            Windows.UI.Xaml.RoutedEventHandler onUnchecked = (s, _) => Invoke(control, false);

            control.Checked += onChecked;
            control.Unchecked += onUnchecked;
            Handlers[control] = (onChecked, onUnchecked);
        }

        Callbacks[control] = callback;
    }

    private static void Invoke(RadioButton control, bool value)
    {
        if (Callbacks.TryGetValue(control, out var current))
        {
            current?.Invoke(value);
        }
    }
}

/// <summary>WinUI 2 的 RadioButtons 分组控件。</summary>
/// <remarks>
/// <b>受控 <c>SelectedIndex</c> 的时序，官方源码是写死的（WinUI 2 <c>release/2.8</c>，
/// 本地副本见 <c>tools/winui2-ref/dev/RadioButtons/</c>）：</b>
/// <list type="bullet">
///   <item><c>RadioButtons.h:91</c>　<c>bool m_blockSelecting{ true }</c>——
///         内部 repeater 没 Loaded 之前，<c>Select()</c>(cpp:358) 一律直接返回，
///         <b>写给它的 SelectedIndex 会进依赖属性，但内部选中态此刻还没生效</b>。</item>
///   <item><c>RadioButtons.cpp:118-138</c>　repeater Loaded 那一刻解禁，并立刻用
///         <c>UpdateSelectedIndex()</c>(cpp:543) <b>从依赖属性回读</b>自愈。</item>
///   <item><c>RadioButtons.cpp:516-518</c>　<c>UpdateItemsSource()</c> 无条件先
///         <c>Select(-1)</c>——这是 items 重建必然附赠的一发。</item>
/// </list>
/// 由此定下本 handler 的两条硬规则，其余取舍都是它们的推论：
/// <list type="number">
///   <item><b>值照旧往依赖属性写</b>，不走"等 Loaded 了再补"的路——依赖属性就是
///         WinUI 自己认的权威，Loaded 时它会自己补，我们再补是多余且容易写歪。</item>
///   <item><b>未就绪期间的事件一发都不放行</b>（判据见 <see cref="ReadyGate"/>）；
///         items 重建引发的那次 <c>-1</c> 单独按因果拦掉，不靠猜。</item>
/// </list>
/// </remarks>
internal sealed class RadioButtonsHandler : ElementHandler<RadioButtonsElement, MuxControls.RadioButtons>
{
    private static readonly WeakTable<MuxControls.RadioButtons, Action<int>?> Callbacks = new();

    /// <summary><c>SelectedIndex</c> 受控：写回会触发 SelectionChanged，需要回声抑制。</summary>
    private static readonly EchoGuard SelectionEcho = new();

    /// <summary>最近一次下发的受控值：Loaded 那一刻要重放，幂等所以要它做等价比较。</summary>
    private static readonly WeakTable<MuxControls.RadioButtons, SelectedTarget> Targets = new();

    /// <summary>
    /// 正在整批重建 items。期间的选中事件全是 <c>UpdateItemsSource()</c> 的副作用
    /// （cpp:518 那句无条件 <c>Select(-1)</c>），不是用户操作。
    /// </summary>
    private static readonly WeakTable<MuxControls.RadioButtons, bool> Rebuilding = new();
    private static readonly WeakTable<MuxControls.RadioButtons, bool> RestorePending = new();

    /// <summary>
    /// 此刻是不是<b>我们自己在写</b> <c>SelectedIndex</c>。语义与
    /// <c>ComboBoxHandler.Applying</c> 完全一致，详见那边的注释。
    /// </summary>
    private static readonly WeakTable<MuxControls.RadioButtons, bool> Applying = new();

    /// <summary>
    /// 未就绪期间被"未就绪"那道闸吞掉、但<b>值不是受控目标</b>的那一发。
    /// 记下来，等 <see cref="ReadyGate"/> 说它进树了再补发（判据见
    /// <see cref="SelectionGate.ShouldDeferNotReady"/>）。
    /// </summary>
    private static readonly WeakTable<MuxControls.RadioButtons, int> Deferred = new();

    /// <summary>
    /// 挂在控件上的那个 <c>SelectionChanged</c> 委托，<b>按控件留一份</b>。
    /// </summary>
    /// <remarks>
    /// <b>为什么非存它不可。</b><c>Rebind</c> 靠 <c>if (!Callbacks.ContainsKey(control))</c>
    /// 判断"这个控件的事件挂过没有"，而 <c>Unmount</c> 会摘掉 <c>Callbacks</c> 的键
    /// （按控件建的表必须在 Unmount 摘掉，否则泄漏）。于是<b>键没了、订阅还在</b>：
    /// 同一个控件一旦被<b>重新挂载</b>（复用原生控件、条件分支换 element 都走这条路），
    /// 守卫判定"没挂过"，就<b>再挂一次</b>。此后每一发事件都跑两遍 <c>Dispatch</c>——
    /// 日志成对、纠正成对、<b>用户回调也成对</b>（真机 <c>probe-realclick-0302.log</c>
    /// 里 <c>RadioButtons#5</c> 那两条 <c>→ 用户回调 SelectedIndex=1</c> 就是它：
    /// 点一次，回调两次）。
    /// <para>
    /// 修法是让"摘键"与"解绑"成对发生：<c>Unmount</c> 用这份委托真的 <c>-=</c>，
    /// 于是重新挂载时挂上去的永远是<b>唯一</b>那一份。
    /// 委托类型是 <c>SelectionChangedEventHandler</c>——出处见
    /// <c>tools/winui2-ref/dev/RadioButtons/RadioButtons.cpp:378</c>：
    /// <c>m_selectionChangedEventSource(*this, winrt::SelectionChangedEventArgs(…))</c>，
    /// 事件源用的就是 <c>Windows::UI::Xaml::Controls</c> 那一套。
    /// </para>
    /// <para>
    /// <b>第二条命：委托里查表必须用订阅时那个引用，不能用回调给的 <c>sender</c>。</b>
    /// WinRT 不保证同一原生对象每次都交出同一个托管包装（RCW）：事件回调里的
    /// <c>sender</c> 可能是<b>另一个包装</b>，而这张表按<b>引用相等</b>键控
    /// （<c>ConditionalWeakTable</c>），于是 <c>TryGetValue(sender)</c> 查不到——
    /// 委托静默返回，表现为<b>"点了没反应"，而且从此每次都这样</b>。
    /// <br/>
    /// 取证过程（<c>tools/uia/</c>）：DP 探针页显示每次点击后
    /// <c>SelectedIndex</c> 依赖属性<b>确实跟着变了</b>，而
    /// <c>RadioButtons.cpp:376-378</c> 里"设依赖属性"与"抛事件"是同一段代码——
    /// 所以事件一定抛了，只是订阅这一侧按 sender 没查到键。
    /// 同一轮日志里控件编号从 <c>#1</c> 跳到 <c>#2</c>（<c>CtlId</c> 按引用发号，
    /// 号只增不减），就是那个新包装留下的指纹。
    /// <br/>
    /// 因此所有事件委托一律写成 <c>(s, args) => … control …</c>：
    /// 用闭包捕获的 <c>control</c> 查表与派发，<c>sender</c> 一概不碰。
    /// 有源码级契约守着这条（<c>tests/Reactor.Core.Tests</c> 的 sender 那条）。
    /// </para>
    /// </remarks>
    private static readonly WeakTable<MuxControls.RadioButtons, SelectionChangedEventHandler?> Handlers = new();

    protected override MuxControls.RadioButtons Mount(
        Reconciler reconciler,
        RadioButtonsElement element)
    {
        var control = new MuxControls.RadioButtons { Header = element.Header };

        foreach (var item in element.Items ?? Array.Empty<string>())
        {
            control.Items.Add(item);
        }

        // 顺序不能反：回调先挂上（带闸），再写 SelectedIndex。
        // 这次"受控写回"发出的 SelectionChanged：没进树时会被就绪闸吞掉，
        // 已进树时会被 EchoGuard 认成回声——两条路都不会冒到用户那里。
        Rebind(control, element.OnSelectedIndexChanged);
        ApplySelectedIndex(control, element.SelectedIndex);

        // 进树那一刻：WinUI 自己会按依赖属性自愈，这里重放一次是双保险
        // （幂等——选中值已经对了就什么都不做）。
        //
        // 但<b>补发排在重放之前</b>：从挂载到进树这段时间里，用户可能已经看得见
        // 这个控件并且点过了（折叠的 SettingsExpander 一展开就是这种情形），
        // 那一发被"未就绪"吞掉、值记在 Deferred 里。此刻若先重放受控旧值，
        // 会把控件拨回去，补发的复查（current != pending）随即判定不成立，
        // 那次点击就真的丢了。先补发：把用户的值交出去，state 一改，
        // 紧随其后的渲染会把受控值下发成同一个值，两边收敛。
        ReadyGate.Arm(control, ctl =>
        {
            if (FlushDeferred(ctl))
            {
                return;
            }

            if (Targets.TryGetValue(ctl, out var target))
            {
                ApplySelectedIndex(ctl, target.Index);
            }
        });

        return control;
    }

    /// <summary>
    /// 把未就绪期间记下的那一发补发给用户回调（若此刻还成立）。
    /// </summary>
    /// <returns>是否真的补发了。补发了就别再重放受控旧值——那会把它盖回去。</returns>
    /// <remarks>
    /// 回调取 <c>Callbacks</c> 表里的<b>当前</b>那份，不用 Arm 时捕获的那份：
    /// 从挂载到进树之间可能已经 <c>Update</c> 过（<see cref="Rebind"/> 换过回调），
    /// 捕获闭包会拿着过期引用，轻则调到旧闭包、重则拿到 null。
    /// </remarks>
    private static bool FlushDeferred(MuxControls.RadioButtons control)
    {
        if (!Deferred.TryGetValue(control, out var pending))
        {
            return false;
        }

        Deferred.Remove(control);

        Callbacks.TryGetValue(control, out var callback);

        if (callback is null)
        {
            return false;
        }

        var current = control.SelectedIndex;
        var target = Targets.TryGetValue(control, out var t) ? t.Index : (int?)null;

        if (!SelectionGate.ShouldFlushDeferred(pending, current, target))
        {
            ReactorLog.Gate(
                $"RadioButtons{CtlId.Tag(control)} 补发收手：控件停在 {current}，记下的是 {pending}");
            return false;
        }

        ReactorLog.Pass($"RadioButtons{CtlId.Tag(control)} 就绪后补发 SelectedIndex={pending}");
        callback(pending);
        return true;
    }

    protected override void Update(
        Reconciler reconciler,
        RadioButtonsElement oldElement,
        RadioButtonsElement newElement,
        MuxControls.RadioButtons control)
    {
        PropWriter.Set(oldElement.Header, newElement.Header, value => control.Header = value);

        if (!PropWriter.SequenceEqual(oldElement.Items, newElement.Items))
        {
            ReplaceItems(control, newElement.Items);
        }

        ApplySelectedIndex(control, newElement.SelectedIndex);

        Rebind(control, newElement.OnSelectedIndexChanged);
    }

    protected override void Unmount(Reconciler reconciler, MuxControls.RadioButtons control)
    {
        ReadyGate.Disarm(control);
        SelectionEcho.Forget(control);

        // 摘键必须<b>同时</b>解绑：只摘键不解绑，就等于宣布"这个控件的事件还没挂过"，
        // 它一旦被重新挂载，Rebind 会再挂一次，此后每发事件跑两遍 Dispatch。
        // 详见 Handlers 字段的注释。
        if (Handlers.TryGetValue(control, out var handler) && handler is { } attached)
        {
            control.SelectionChanged -= attached;
            Handlers.Remove(control);
            ReactorLog.Trace(
                ReactorLogChannel.Patch,
                $"RadioButtons{CtlId.Tag(control)} 解订阅（Unmount）");
        }
        else
        {
            ReactorLog.Trace(
                ReactorLogChannel.Patch,
                $"RadioButtons{CtlId.Tag(control)} Unmount 时无订阅可解（Handlers 无键）");
        }

        Callbacks.Remove(control);
        Targets.Remove(control);
        Rebuilding.Remove(control);
        RestorePending.Remove(control);
        Applying.Remove(control);
        Deferred.Remove(control);
    }

    /// <summary>
    /// 整批替换 items。源码里这一步会走到 <c>UpdateItemsSource() → Select(-1)</c>，
    /// 那一发必须关在门里，否则用户会收到一次凭空出现的"选中被清空"。
    /// </summary>
    private static void ReplaceItems(
        MuxControls.RadioButtons control, IReadOnlyList<string>? items)
    {
        // WinUI 的 PropertyChanged 回调是同步派发的，所以这个标记位能精确覆盖整个窗口。
        Rebuilding.Set(control, true);
        try
        {
            control.Items.Clear();
            foreach (var item in items ?? Array.Empty<string>())
            {
                control.Items.Add(item);
            }
        }
        finally
        {
            Rebuilding.Set(control, false);
        }
    }

    /// <summary>
    /// 把受控值落到控件上。<b>没有值时要清掉登记</b>——否则控件已经不受控了，
    /// Loaded 兜底还会把旧目标值按回去。
    /// </summary>
    private static void ApplySelectedIndex(
        MuxControls.RadioButtons control, Optional<int> index)
    {
        if (!index.HasValue)
        {
            Targets.Remove(control);
            return;
        }

        ApplySelectedIndex(control, index.Value);
    }

    private static void ApplySelectedIndex(MuxControls.RadioButtons control, int index)
    {
        Targets.Set(control, new SelectedTarget(index));

        // 同 ComboBox：受控值的合法性由 <c>Selector</c> 的写回策略统一回答。
        if (!SelectionPolicy.ShouldApply(control.Items.Count, control.SelectedIndex, index))
        {
            if (SelectionPolicy.IsOutOfRange(control.Items.Count, index))
            {
                ReactorLog.Gate(
                    $"RadioButtons{CtlId.Tag(control)} 受控值 {index} 越界" +
                    $"（Items.Count={control.Items.Count}），不下发");
            }

            return;
        }

        // Info 级但只在"真的要写"时才记：正常稳态下这一行不该出现。
        // 反复出现 = 控件在两轮之间自己漂走了（state 与控件对不上），
        // 这正是"点了没反应"当场最难取证的一环。
        ReactorLog.Info(
            ReactorLogChannel.Patch,
            $"受控下发 RadioButtons{CtlId.Tag(control)}: {control.SelectedIndex} → {index}");

        // 同 ComboBox：只在回声真会走到回声那道闸时才登记，避免泄漏陈旧期望
        // 把之后一次真实用户点击判成回声吞掉（判据见 SelectionGate.ShouldExpectEcho）。
        if (SelectionGate.ShouldExpectEcho(
                index,
                ReadyGate.IsReady(control),
                Rebuilding.TryGetValue(control, out var busy) && busy))
        {
            SelectionEcho.Expect(control, index);
        }

        // 同 ComboBox：窗必须关在 finally 上，否则写入抛异常后该控件
        // 之后所有用户点击都会被判成"我们自己写的"（契约第十五道）。
        Applying.Set(control, true);
        try
        {
            control.SelectedIndex = index;
        }
        finally
        {
            Applying.Set(control, false);
        }

        // 同 ComboBox / ToggleSwitch：写入完了若没等到回声，撤销登记。
        // 少了这一步，"受控 + 没给 OnSelectedIndexChanged" 的控件会把这次写入的
        // 期望一直挂着，等用户点回同一个值时被认成回声吞掉（INV6/INV7 那条线）。
        if (SelectionEcho.CancelIfUnconsumed(control))
        {
            ReactorLog.Gate(
                $"RadioButtons{CtlId.Tag(control)} 本次下发无回声（回调为空）→ 撤销登记");
        }
    }

    /// <summary>
    /// 事件 → 用户回调的四道闸门。<b>顺序即因果链，不能调。</b>
    /// </summary>
    /// <remarks>
    /// <list type="number">
    ///   <item><b>判据零（事件参数）</b>：<c>AddedItems</c> 里没有真东西 → 这是"取消选中"，
    ///         作者是 <c>OnChildUnchecked</c>(cpp:431)，不是用户选中了某一项。
    ///         <b>这一道必须在最前，且必须靠 args 判</b>——取消与选中两发的顺序没有保证，
    ///         值与就绪状态都区分不开它们（详见 <see cref="SelectionArgs"/>）。</item>
    ///   <item><b>判据一（未就绪）</b>：控件还没进过可视树 → 对面 <c>m_blockSelecting</c>
    ///         还是 true（<c>RadioButtons.h:91</c>），此刻的事件全是内部中间态。</item>
    ///   <item><b>判据二（重建中）</b>：items 整批替换引发的那一发，作者是
    ///         <c>UpdateItemsSource</c>(cpp:518)，不是用户。</item>
    ///   <item><b>判据三（回声）</b>：值等于我们刚写进去的那个，作者是本次下发。</item>
    /// </list>
    /// </remarks>
    private static void Dispatch(
        MuxControls.RadioButtons control,
        SelectionChangedEventArgs args,
        Action<int>? callback)
    {
        var value = control.SelectedIndex;
        var tag = CtlId.Tag(control);

        // 同 ComboBoxHandler.Dispatch：前三道走纯判据，回声那道单独判，
        // 保证 Consume 的副作用只在"真走到这一道"时才发生。
        var verdict = SelectionGate.Decide(
            SelectionArgs.SelectedSomething(args),
            ReadyGate.IsReady(control),
            Rebuilding.TryGetValue(control, out var busy) && busy);

        if (verdict == SelectionVerdict.Pass && SelectionEcho.Consume(control, value))
        {
            verdict = SelectionVerdict.Echo;
        }

        if (SelectionGate.Suppress(verdict))
        {
            ReadyStats.Suppressed++;
            ReactorLog.Gate($"RadioButtons{tag} {SelectionGate.Reason(verdict)}，吞 {value}");

            // 同 ComboBox：只补"取消选中"这一道。典型触发是<b>点当前已选中项</b>——
            // 那一发把控件打到 -1，界面上就"什么都没选中"了，而 state 还是旧值。
            // 受控纠正不受"有没有人监听"影响（见 ShouldRestoreAfterSuppress）。
            if (SelectionGate.ShouldRestoreAfterSuppress(verdict))
            {
                ReactorLog.Gate($"RadioButtons{tag} 纠正回受控值（控件停在 {value}）");
                // 登记在 handler 自己这里：这张表按控件建，摘除也要落在
                // 本类的 Unmount 里（契约要求"登记—摘除"成对出现在同一类）。
                RestorePending[control] = true;
                SelectionRestore.Schedule(
                    control, RestorePending, Targets,
                    c => c.Items.Count, c => c.SelectedIndex, ApplySelectedIndex);
            }

            // 未就绪这一道<b>不能只是丢掉</b>：控件此刻常常已经可见、可点
            // （折叠的 SettingsExpander 展开的那一瞬间就是），那一次点击是真实意图。
            // 判据与复查都在 SelectionGate 里（纯函数，有契约测试守着）。
            if (verdict == SelectionVerdict.NotReady)
            {
                var target = Targets.TryGetValue(control, out var t) ? t.Index : (int?)null;

                if (SelectionGate.ShouldDeferNotReady(value, target))
                {
                    Deferred.Set(control, value);
                    ReactorLog.Gate(
                        $"RadioButtons{tag} 未就绪但值 {value} 不是受控目标 → 记下，进树后补发");
                }
                else if (value >= 0
                    && !(Applying.TryGetValue(control, out var ours) && ours)
                    && Deferred.TryGetValue(control, out var stale))
                {
                    // 值等于受控目标 ⇒ 记不得（分不清是我们写的还是用户拨的），
                    // 但若这一发<b>不是我们自己写出来的</b>，那就是用户亲手把控件
                    // 拨回了受控目标——他改主意了，先前记下的那一次必须作废。
                    // 不作废的后果：进树时按<b>过期的</b>旧意图补发，
                    // 把用户最后的选择整个盖掉（INV15 / 随机序列 #2478）。
                    Deferred.Remove(control);
                    ReactorLog.Gate(
                        $"RadioButtons{tag} 用户拨回受控值 {value} → 作废记下的 {stale}");
                }
            }

            return;
        }

        SelectionRestore.Cancel(control, RestorePending);

        ReactorLog.Pass($"RadioButtons{tag} → 用户回调 SelectedIndex={value}");
        callback?.Invoke(value);
    }

    private static void Rebind(MuxControls.RadioButtons control, Action<int>? callback)
    {
        if (!Handlers.ContainsKey(control))
        {
            // 委托留一份，Unmount 时才能真的 -=。
            SelectionChangedEventHandler handler = (s, args) =>
            {
                // 这里是 <b>WinUI 调用我们</b>的入口：跑出去的异常会冒进
                // RadioButtons::Select 的栈里（它是靠 gsl::finally 复位
                // m_currentlySelecting 的），有可能把那个内部标记留在 true 上，
                // 从此这个控件再也不抛 SelectionChanged——表现为"点了没反应"。
                // 异常必须在这里截住并记账，不能让它污染控件自己的状态机。
                try
                {
                    // 查表与派发一律用<b>订阅时那个引用</b>（<c>control</c>），
                    // 不用回调给的 <c>sender</c>：见 <c>Handlers</c> 字段的注释。
                    if (Callbacks.TryGetValue(control, out var current))
                    {
                        Dispatch(control, args, current);
                    }
                    else
                    {
                        ReactorLog.Warn(
                            ReactorLogChannel.Input,
                            $"RadioButtons{CtlId.Tag(control)} 收到事件但表里没它"
                            + $"（sender 是另一个包装：{CtlId.Tag(s)}）");
                    }
                }
                catch (System.Exception ex)
                {
                    ReactorLog.Error(
                        ReactorLogChannel.Input,
                        $"RadioButtons{CtlId.Tag(control)} 事件处理抛异常：{ex.GetType().Name}: {ex.Message}");
                }
            };

            control.SelectionChanged += handler;
            Handlers.Set(control, handler);
            ReactorLog.Trace(
                ReactorLogChannel.Patch,
                $"RadioButtons{CtlId.Tag(control)} 挂订阅（Handlers 无键）");
        }

        Callbacks[control] = callback;
    }
}

/// <summary>
/// 进度条。Value 为 null 表示不确定进度。
/// 与 ProgressRing 一样统一用 WinUI 2 的控件（<c>Microsoft.UI.Xaml.Controls.ProgressBar</c>），
/// 保证两者视觉风格一致、且都支持确定进度；UWP 原生 ProgressBar 的样式在
/// WinUI 2 主题资源下会退化成旧版外观。
/// </summary>
internal sealed class ProgressHandler : ElementHandler<ProgressElement, MuxControls.ProgressBar>
{
    protected override MuxControls.ProgressBar Mount(Reconciler reconciler, ProgressElement element)
    {
        var bar = new MuxControls.ProgressBar
        {
            Minimum = element.Minimum,
            Maximum = element.Maximum,
            IsIndeterminate = element.IsIndeterminate,
            ShowError = element.ShowError,
            ShowPaused = element.ShowPaused,
        };

        if (element.Value is { } value)
        {
            bar.Value = value;
        }

        return bar;
    }

    protected override void Update(
        Reconciler reconciler,
        ProgressElement oldElement,
        ProgressElement newElement,
        MuxControls.ProgressBar control)
    {
        PropWriter.Set(oldElement.Minimum, newElement.Minimum, value => control.Minimum = value);
        PropWriter.Set(oldElement.Maximum, newElement.Maximum, value => control.Maximum = value);
        PropWriter.Set(
            oldElement.IsIndeterminate,
            newElement.IsIndeterminate,
            value => control.IsIndeterminate = value);
        PropWriter.Set(oldElement.ShowError, newElement.ShowError, value => control.ShowError = value);
        PropWriter.Set(oldElement.ShowPaused, newElement.ShowPaused, value => control.ShowPaused = value);

        if (newElement.Value is { } value && control.Value != value)
        {
            control.Value = value;
        }
    }
}

/// <summary>
/// 进度环。UWP 原生 ProgressRing 只有 IsActive、不支持确定进度，
/// 因此这里用 WinUI 2 的 ProgressRing（同官方一样支持 Value/Min/Max）。
/// </summary>
internal sealed class ProgressRingHandler : ElementHandler<ProgressRingElement, MuxControls.ProgressRing>
{
    protected override MuxControls.ProgressRing Mount(Reconciler reconciler, ProgressRingElement element)
    {
        var ring = new MuxControls.ProgressRing
        {
            Minimum = element.Minimum,
            Maximum = element.Maximum,
            IsActive = element.IsActive,
            IsIndeterminate = element.IsIndeterminate,
        };

        if (element.Value is { } value)
        {
            ring.Value = value;
        }

        return ring;
    }

    protected override void Update(
        Reconciler reconciler,
        ProgressRingElement oldElement,
        ProgressRingElement newElement,
        MuxControls.ProgressRing control)
    {
        PropWriter.Set(oldElement.Minimum, newElement.Minimum, value => control.Minimum = value);
        PropWriter.Set(oldElement.Maximum, newElement.Maximum, value => control.Maximum = value);
        PropWriter.Set(oldElement.IsActive, newElement.IsActive, value => control.IsActive = value);
        PropWriter.Set(
            oldElement.IsIndeterminate,
            newElement.IsIndeterminate,
            value => control.IsIndeterminate = value);

        if (newElement.Value is { } value && control.Value != value)
        {
            control.Value = value;
        }
    }
}

/// <summary>图片。Source 是字符串，运行时解析为 Uri；非法 URI 静默忽略。</summary>
internal sealed class ImageHandler : ElementHandler<ImageElement, Image>
{
    protected override Image Mount(Reconciler reconciler, ImageElement element)
    {
        var image = new Image { Source = CreateSource(element.Source) };

        if (element.Width is { } width)
        {
            image.Width = width;
        }

        if (element.Height is { } height)
        {
            image.Height = height;
        }

        if (ParseStretch(element.Stretch) is { } stretch)
        {
            image.Stretch = stretch;
        }

        return image;
    }

    protected override void Update(
        Reconciler reconciler,
        ImageElement oldElement,
        ImageElement newElement,
        Image control)
    {
        if (!string.Equals(oldElement.Source, newElement.Source, StringComparison.Ordinal))
        {
            control.Source = CreateSource(newElement.Source);
        }

        PropWriter.Set(oldElement.Width, newElement.Width, value =>
        {
            if (value is { } width)
            {
                control.Width = width;
            }
        });

        PropWriter.Set(oldElement.Height, newElement.Height, value =>
        {
            if (value is { } height)
            {
                control.Height = height;
            }
        });

        PropWriter.Set(
            ParseStretch(oldElement.Stretch),
            ParseStretch(newElement.Stretch),
            value =>
            {
                if (value is { } stretch)
                {
                    control.Stretch = stretch;
                }
            });
    }

    private static Stretch? ParseStretch(string? value) =>
        value is not null && Enum.TryParse<Stretch>(value, true, out var parsed) ? parsed : null;

    private static ImageSource? CreateSource(string? source)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return null;
        }

        // 走 PackUri：补 ms-appx: 绝对前缀，并把清单里的反斜杠路径规范化。
        // 直接 new Uri("ms-appx:///Assets\StoreLogo.png") 的话反斜杠会带进
        // Windows.Foundation.Uri，资源解析失败且<b>不报错</b>——图就是不出来。
        return PackUri.TryCreate(source) is { } uri ? new BitmapImage(uri) : null;
    }
}

/// <summary>
/// ListView / GridView 的公共行为（Items 为元素数组）。
/// </summary>
/// <remarks>
/// <b>这里套的是与 <see cref="ComboBoxHandler"/> 同一套受控选中设施。</b>两者共用的
/// 是 XAML 内核里的同一个基类 <c>Selector</c>：
/// <c>SelectedIndex</c> 的依赖属性变更会同步转到 <c>OnSelectedIndexChanged</c>
/// （<c>Selector_Partial.cpp:144-148</c>），而选中一旦真的变了，
/// <c>EndChange</c> 会<b>同步</b>调 <c>InvokeSelectionChanged</c> 把事件抛出来。
/// 也就是说"受控写回会触发 <c>SelectionChanged</c>"这件事对 <c>ListView</c> /
/// <c>GridView</c> 同样成立——写回策略见 <see cref="SelectionPolicy"/>。
/// <para>
/// <b>与 RadioButtons 唯一的不同：这里不用 <see cref="ReadyGate"/>。</b>
/// <c>RadioButtons</c> 有一道 <c>m_blockSelecting</c>（模板没套上时押住 <c>Select</c>），
/// 所以要先问控件进没进树；而 <c>Selector::OnSelectedIndexChanged</c> 开头的
/// 提前返回只有两个条件——<c>IsSelectionReentrancyAllowed()</c>（重入锁）与
/// <c>IsInit()</c>（正在解析 XAML），<b>与模板是否套上无关</b>。
/// 于是这里直接传"已就绪"，不是偷懒，是没有那个答案要问。
/// </para>
/// </remarks>
internal abstract class ItemsViewHandler<TElement, TControl> : ElementHandler<TElement, TControl>
    where TElement : Element
    where TControl : ListViewBase
{
    private static readonly WeakTable<TControl, (Action<int>? Selection, Action<int>? Click)> Callbacks = new();

    /// <summary>最近一次下发的受控值：万一控件自己飘了，纠正时要用。</summary>
    private static readonly WeakTable<TControl, SelectedTarget> Targets = new();

    /// <summary><c>SelectedIndex</c> 受控：写回会同步触发 SelectionChanged，需要回声抑制。</summary>
    private static readonly EchoGuard SelectionEcho = new();

    /// <summary>
    /// 正在改动 items（增删替）：期间的选中变动作者是 <c>Selector</c> 自己，不是用户。
    /// </summary>
    /// <remarks>
    /// 依据同为本文件的 <c>Selector</c> 源码：<c>NotifyOfSourceChanged</c> /
    /// <c>OnItemsChanged</c> 在集合增删时会 <c>BeginChange → Unselect/Select →
    /// EndChange</c>，走的就是会抛 <c>SelectionChanged</c> 的那条路。
    /// 例如移除当前选中项，控件会自己把选中变成 -1 并抛事件——
    /// 这一发不关用户的事，放着不管就等于"换一次数据源，回调白跑一次"。
    /// </remarks>
    private static readonly WeakTable<TControl, bool> Rebuilding = new();
    private static readonly WeakTable<TControl, bool> RestorePending = new();

    /// <summary>挂上去的两个委托（<c>SelectionChanged</c> 与 <c>ItemClick</c>），Unmount 要拿它们解绑。语义与 <c>RadioButtonsHandler.Handlers</c> 一致，详见那边的注释。</summary>
    private static readonly WeakTable<TControl, (SelectionChangedEventHandler? Selection, ItemClickEventHandler? Click)> Handlers = new();

    protected abstract IReadOnlyList<Element?> ItemsOf(TElement element);
    protected abstract Optional<int> SelectedIndexOf(TElement element);
    protected abstract Action<int>? SelectionCallbackOf(TElement element);
    protected abstract Action<int>? ItemClickCallbackOf(TElement element);
    protected abstract ListViewSelectionMode ModeOf(TElement element);
    protected abstract string? HeaderOf(TElement element);

    protected override void Update(
        Reconciler reconciler,
        TElement oldElement,
        TElement newElement,
        TControl control)
    {
        var oldHeader = HeaderOf(oldElement);
        var newHeader = HeaderOf(newElement);
        if (!Equals(oldHeader, newHeader))
        {
            control.Header = newHeader;
        }

        var oldMode = ModeOf(oldElement);
        var newMode = ModeOf(newElement);
        if (oldMode != newMode)
        {
            // 改 SelectionMode 会把选中态一起牵动，那一发 SelectionChanged 抛在
            // **旧订阅还挂着**的时候（Rebind 在 Update 最后才换回调），
            // 于是"没人点过列表"却回调了一次 —— 与第 14 处同一个形状，只是换了个属性。
            //
            // 源码依据（`dxaml/xcp/dxaml/lib/ListViewBase_Partial.cpp`，SelectionMode
            // 不在基类 Selector 上，它在 ListViewBase）：
            //   case KnownPropertyIndex::ListViewBase_SelectionMode:
            //       // Call OnSelectionModeChanged when the selection mode changes.
            //       IFC(OnSelectionModeChanged(old, new));
            //       // OnSelectionModeChanged will update all Selection related properties
            //       IFC(UpdateVisibleAndCachedItemsSelectionAndVisualState(false));
            // 注释是源码里逐字写着的：它会更新**所有**与选中相关的属性。
            // 2026-10-18 复核：函数体拿到了（原写"那一段没取到、文件被截断"是因为当时没有本地
            // clone）——dxaml/xcp/dxaml/lib/ListViewBase_Partial_Selection.cpp:51 起，
            // 切 None 那支 :68 IFC(ClearSelection()) 全清，切 Single 那支 :78
            // IFC(MakeSingleSelection(selectedIndex, FALSE, NULL)) 留一个，
            // 两支出来 :86 统一 UpdateCVSynchronizationState()，整函数由 :58/:89 那对
            // m_isInOnSelectionModeChanged 守卫罩重入。
            // 所以"写 SelectionMode 必然批量改选择态"是源码确证：窗照开（官方自己不做抑制，
            // 抑制是我们的责任），但"不能猜值"这条限制已经解除——要补受控纠偏时按上面的语义写。
            using (SelectionEcho.Silence(control))
            {
                control.SelectionMode = newMode;
            }
        }

        var clickEnabled = ItemClickCallbackOf(newElement) is not null;
        if (control.IsItemClickEnabled != clickEnabled)
        {
            control.IsItemClickEnabled = clickEnabled;
        }

        // 改 items 的这段时间，控件自己会因为集合变动重算选中并发事件
        // （见 Rebuilding 那段的注释）。这一段的作者不是用户，先关起来。
        Rebuilding.Set(control, true);
        try
        {
            reconciler.PatchItems(control, ItemsOf(oldElement), ItemsOf(newElement));
        }
        finally
        {
            Rebuilding.Set(control, false);
        }

        ApplySelectedIndex(control, SelectedIndexOf(newElement));

        Rebind(control, SelectionCallbackOf(newElement), ItemClickCallbackOf(newElement));
    }

    protected void Initialize(Reconciler reconciler, TControl control, TElement element)
    {
        control.Header = HeaderOf(element);
        control.SelectionMode = ModeOf(element);
        control.IsItemClickEnabled = ItemClickCallbackOf(element) is not null;

        foreach (var item in ItemsOf(element))
        {
            if (item is null)
            {
                continue;
            }

            control.Items.Add(reconciler.Build(item));
        }

        // 项容器（ListViewItem / GridViewItem）的名字。
        //
        // 为什么需要这一步：UWP 的 ListViewItemAutomationPeer 会**从内容里的文本**
        // 推导容器名，但它不往「本身已经是控件」的内容里递归。实测对照——
        //   项是一个 TextBlock      → 容器名 = 那段文本（自动就有）
        //   项是一个 SettingsCard   → 容器名 = 空（读屏在列表里念出来是一片空白）
        // 后者正是"卡片列表"的常见形状，所以容器名要显式传一次：容器继承项元素自己的
        // AutomationProperties.Name（也就是 .AutomationName(...) 写下的那个值）。
        //
        // 用 ContainerContentChanging 而不是"建完项挨个设"：容器是**虚拟化懒生成**的，
        // 屏外项在滚到之前根本没有容器对象，只有这个事件能覆盖到每一个。
        // 复用（InRecycleQueue）走同一句写入：拿到新项时重新取名字，
        // 新项没名字就设成 null —— 否则回收复用会把上一项的名字串到下一项头上。
        //
        // 订在 Initialize（每控件一次），所以进 SubscribeOnce 登记表而不是幂等窗。
        control.ContainerContentChanging += static (_, args) =>
        {
            if (args.ItemContainer is null)
            {
                return;
            }

            var name = args.Item is UIElement item ? AutomationProperties.GetName(item) : null;
            AutomationProperties.SetName(args.ItemContainer, string.IsNullOrEmpty(name) ? null : name);
        };

        // 顺序不能反：先把带闸的事件处理器挂上，再写 SelectedIndex——
        // 这一次受控写回发出的 SelectionChanged 必须被认成回声，
        // 而不是"页面一出现就回调了一次 selected-item-changed"。
        Rebind(control, SelectionCallbackOf(element), ItemClickCallbackOf(element));
        ApplySelectedIndex(control, SelectedIndexOf(element));
    }

    protected override void Unmount(Reconciler reconciler, TControl control)
    {
        SelectionEcho.Forget(control);

        if (Handlers.TryGetValue(control, out var attached))
        {
            if (attached.Selection is { } selection)
            {
                control.SelectionChanged -= selection;
            }

            if (attached.Click is { } click)
            {
                control.ItemClick -= click;
            }

            Handlers.Remove(control);
        }

        Callbacks.Remove(control);
        Targets.Remove(control);
        Rebuilding.Remove(control);
        RestorePending.Remove(control);
    }

    /// <summary>把受控值落到控件上。<b>没有值时要清掉登记</b>——否则控件已经不受控了。</summary>
    private static void ApplySelectedIndex(TControl control, Optional<int> index)
    {
        if (!index.HasValue)
        {
            Targets.Remove(control);
            return;
        }

        ApplySelectedIndex(control, index.Value);
    }

    private static void ApplySelectedIndex(TControl control, int index)
    {
        Targets.Set(control, new SelectedTarget(index));

        if (!SelectionPolicy.ShouldApply(control.Items.Count, control.SelectedIndex, index))
        {
            if (SelectionPolicy.IsOutOfRange(control.Items.Count, index))
            {
                // 不是"写了没效果"，是"写了会被拒"：Selector 会把这次变更整条 undo，
                // 并在 items 已存在时让属性变更回调以 E_INVALIDARG 收尾。
                // 受控值没跟上 items 变少——这是调用方的时序，不是控件能兑现的值。
                ReactorLog.Gate(
                    $"{Name(control)} 受控值 {index} 越界（Items.Count={control.Items.Count}），不下发");
            }

            return;
        }

        // Info 级但只在"真的要写"时才记：稳态下这一行不该出现，
        // 反复出现 = 控件在两轮之间自己漂走了。
        ReactorLog.Info(
            ReactorLogChannel.Patch,
            $"受控下发 {Name(control)}: {control.SelectedIndex} → {index}");

        if (SelectionGate.ShouldExpectEcho(
                index,
                isReady: true,
                Rebuilding.TryGetValue(control, out var busy) && busy))
        {
            SelectionEcho.Expect(control, index);
        }

        control.SelectedIndex = index;

        // 写入完了再回头看一眼：这一发的回声到现在还没人来领就撤销登记。
        // 留着它，等用户之后点到同一个下标，会被判成框架自己的回声吞掉
        // （成因与其余站点相同，见 EchoGuard.CancelIfUnconsumed 那段注释）。
        if (SelectionEcho.CancelIfUnconsumed(control))
        {
            ReactorLog.Gate($"{Name(control)} 本次下发无回声 → 撤销登记");
        }
    }

    /// <summary>
    /// 事件 → 用户回调的四道闸门，与 <see cref="ComboBoxHandler.Dispatch"/> 同构。
    /// </summary>
    /// <remarks>
    /// <b><c>callback is null</c> 不许在这一层短路。</b>纠正兑现的是"这个属性由 state
    /// 说了算"的承诺，与有没有人监听无关——<c>SelectionRestore.Schedule</c> 那一行
    /// 因此站在 <see cref="SelectionGate.ShouldRestoreAfterSuppress"/> 之后，
    /// 而不是在门口。第三道源码契约守着这件事。
    /// </remarks>
    private static void Dispatch(
        TControl control, SelectionChangedEventArgs args, Action<int>? callback)
    {
        var value = control.SelectedIndex;
        var tag = Name(control);

        // 就绪那一道直接给 true：<c>Selector</c> 没有 <c>RadioButtons</c> 那种模板闸门
        // （见类注释里的源码依据），"未就绪"在这里不是一个可问的问题。
        var verdict = SelectionGate.Decide(
            SelectionArgs.SelectedSomething(args),
            isReady: true,
            Rebuilding.TryGetValue(control, out var busy) && busy);

        if (verdict == SelectionVerdict.Pass && SelectionEcho.Consume(control, value))
        {
            verdict = SelectionVerdict.Echo;
        }

        if (SelectionGate.Suppress(verdict))
        {
            ReadyStats.Suppressed++;
            ReactorLog.Gate($"{tag} {SelectionGate.Reason(verdict)}，吞 {value}");

            if (SelectionGate.ShouldRestoreAfterSuppress(verdict))
            {
                ReactorLog.Gate($"{tag} 纠正回受控值（控件停在 {value}）");
                // 登记在 handler 自己这里：这张表按控件建，摘除也要落在
                // 本类的 Unmount 里（契约要求"登记—摘除"成对出现在同一类）。
                RestorePending[control] = true;
                SelectionRestore.Schedule(
                    control, RestorePending, Targets,
                    c => c.Items.Count, c => c.SelectedIndex, ApplySelectedIndex);
            }

            return;
        }

        SelectionRestore.Cancel(control, RestorePending);

        ReactorLog.Pass($"{tag} → 用户回调 SelectedIndex={value}");
        callback?.Invoke(value);
    }

    /// <summary>日志里的控件身份。<c>typeof</c> 的名字是稳定的，实例编号走 <see cref="CtlId"/>。</summary>
    private static string Name(TControl control) => $"{typeof(TControl).Name}{CtlId.Tag(control)}";

    private static void Rebind(TControl control, Action<int>? selection, Action<int>? click)
    {
        if (!Handlers.ContainsKey(control))
        {
            Callbacks[control] = (null, null);

            SelectionChangedEventHandler selectionHandler = (s, args) =>
            {
                // 用订阅时那个引用（<c>control</c>）查表，不用 <c>sender</c>。
                // 理由见 RadioButtonsHandler.Handlers 字段的注释。
                if (Callbacks.TryGetValue(control, out var current))
                {
                    // 不管这一轮有没有人监听，四道判据与纠正都要跑：
                    // 它们兑现的是"受控"，不是"送达"。
                    Dispatch(control, args, current.Selection);
                }
            };

            ItemClickEventHandler clickHandler = (s, e) =>
            {
                if (Callbacks.TryGetValue(control, out var current) && e.ClickedItem is UIElement clicked)
                {
                    current.Click?.Invoke(control.Items.IndexOf(clicked));
                }
            };

            control.SelectionChanged += selectionHandler;
            control.ItemClick += clickHandler;
            Handlers.Set(control, (selectionHandler, clickHandler));
        }

        Callbacks[control] = (selection, click);
    }
}

internal sealed class ListViewHandler : ItemsViewHandler<ListViewElement, ListView>
{
    protected override ListView Mount(Reconciler reconciler, ListViewElement element)
    {
        var view = new ListView();
        Initialize(reconciler, view, element);
        return view;
    }

    protected override IReadOnlyList<Element?> ItemsOf(ListViewElement element) => element.Items;
    protected override Optional<int> SelectedIndexOf(ListViewElement element) => element.SelectedIndex;
    protected override Action<int>? SelectionCallbackOf(ListViewElement element) => element.OnSelectedIndexChanged;
    protected override Action<int>? ItemClickCallbackOf(ListViewElement element) => element.OnItemClick;
    protected override ListViewSelectionMode ModeOf(ListViewElement element) => element.SelectionMode;
    protected override string? HeaderOf(ListViewElement element) => element.Header;
}

internal sealed class GridViewHandler : ItemsViewHandler<GridViewElement, GridView>
{
    protected override GridView Mount(Reconciler reconciler, GridViewElement element)
    {
        var view = new GridView();
        Initialize(reconciler, view, element);
        return view;
    }

    protected override IReadOnlyList<Element?> ItemsOf(GridViewElement element) => element.Items;
    protected override Optional<int> SelectedIndexOf(GridViewElement element) => element.SelectedIndex;
    protected override Action<int>? SelectionCallbackOf(GridViewElement element) => element.OnSelectedIndexChanged;
    protected override Action<int>? ItemClickCallbackOf(GridViewElement element) => element.OnItemClick;
    protected override ListViewSelectionMode ModeOf(GridViewElement element) => element.SelectionMode;
    protected override string? HeaderOf(GridViewElement element) => element.Header;
}

/// <summary>WinUI 2 的 NavigationView：左侧菜单 + 内容区 + 返回按钮。</summary>
internal sealed class NavigationViewHandler : ElementHandler<NavigationViewElement, MuxControls.NavigationView>
{
    /// <summary>
    /// 回调槽。前三个是<b>同一次放行判断的三个出口</b>（下标通道 / 身份通道 / 设置项）。
    /// </summary>
    /// <remarks>
    /// <b>这里存的是原始委托，不带回声包装。</b>回声登记只有一份，
    /// 而 <c>EchoGuard.Consume</c> 匹配成功即删除登记（非破坏性语义见那个方法），
    /// 两个通道各包一层就会各问一次：第一问消费掉登记，第二问变成"没登记 →
    /// 按用户输入处理" → 同一次写入回调出去半套、吞掉半套。所以判定必须在
    /// trampoline 里做一次，做完把三个出口一起放行。
    /// 原先那个 <c>Guard(control, callback)</c> 因此被拆掉了——它包不动三个出口。
    /// <para>
    /// 后六个是<b>不参与选中回声</b>的那一族（点击 / 返回键 / 面板开合 / 形态 /
    /// 展开收起），它们的存在就是为了把这一族的字段摊平：<c>Rebind</c> 从前收五个
    /// 位置参数，接上官方那几条以后要收十个，参数列表一长就会有人把顺序记错。
    /// </para>
    /// </remarks>
    private sealed class NavHooks
    {
        public Action<int>? Selection;
        public Action<string?>? SelectionTag;

        /// <summary>官方那条 internal 通道（作者没给公开那条时才用）。</summary>
        public Action<string?, NavigationTransition?>? SelectionTagWithTransition;

        public Action? Settings;

        /// <summary>同上，设置项那一支。</summary>
        public Action<NavigationTransition?>? SettingsWithTransition;

        public Action<string?>? Invoked;
        public Action<int>? InvokedIndex;
        public Action? Back;
        public Action<bool>? PaneOpen;
        public Action<MuxControls.NavigationViewDisplayMode>? DisplayMode;
        public Action<string?>? Expanding;
        public Action<string?>? Collapsed;
    }

    private static readonly WeakTable<MuxControls.NavigationView, NavHooks> Callbacks = new();

    /// <summary>
    /// 六个内容槽的"控件里现在装的是哪个元素"配对（页头 / 搜索框 / 面板头 / 面板脚 /
    /// 自定义内容 / 内容覆盖）。
    /// </summary>
    /// <remarks>
    /// <b>这张表被 <see cref="ExtraSlotsOf"/> 读，所以 <c>Unmount</c> 里不许摘</b>——
    /// 现读的顺序是 <c>UnmountNode</c> 在 <c>Reconciler.cs:1135</c> 调 <c>handler.Unmount</c>，
    /// 而 <c>ExtraSlotsOf</c> 是同一个 <c>UnmountTree</c> 的<b>下一步</b>（<c>:1081</c>）：
    /// 在 Unmount 里抹掉配对，紧接着那一次只能报空，六棵子树因此不回收。
    /// 同一条规矩在本库的另外两处见 <c>Handlers.TitleBar.cs:203-213</c> 与
    /// <c>Handlers.Shell.cs:108</c>，判据在 <c>EchoContractTests</c> 的第六道。
    /// 键是控件自己、表是弱键的，所以不摘也不泄漏。
    /// </remarks>
    private sealed class NavSlots
    {
        /// <summary>
        /// 槽位 → <c>(原生控件, 元素)</c> 配对。
        /// </summary>
        /// <remarks>
        /// <b>为什么是字典而不是六个具名字段：</b>六个字段的写法要把同一件事写三遍
        /// （取、存、<see cref="ExtraSlotsOf"/> 报出），第七个槽位进来时漏改任何一遍
        /// 的现象都是"那一格没人回收"——这一族以前正是这么漏掉搜索框的（它单独占了
        /// 一张 <c>SearchBoxes</c> 表，所以从来没进回收路径）。收成一份按 <see cref="SlotKind"/>
        /// 索引的表，三处读的都是同一格，加槽只改枚举与 <see cref="Assign"/>。
        /// </remarks>
        public readonly Dictionary<SlotKind, (UIElement? Native, Element? Element)> Pairs = new();
    }

    private static readonly WeakTable<MuxControls.NavigationView, NavSlots> Slots = new();

    /// <summary>内容槽的身份，只用来在同一份代码里区分"写控件的哪一个属性"。</summary>
    private enum SlotKind
    {
        Header,
        SearchBox,
        PaneHeader,
        PaneFooter,
        CustomContent,
        Overlay,
    }

    /// <summary>
    /// 报槽位时的固定顺序（与 <see cref="SlotKind"/> 的声明序一致）。
    /// </summary>
    /// <remarks>
    /// 写死而不 <c>Enum.GetValues</c>：卸载递归只看这一份清单，顺序变了不会出错，
    /// 但枚举里加一格时这份清单必须跟着加——漏加是"那一格不进回收路径"的<b>显式</b>
    /// 现场（编译期少一句、审查时看得见），比依赖反射式的隐式全量更合这一族的规矩。
    /// </remarks>
    private static readonly SlotKind[] SlotOrder =
    {
        SlotKind.Header,
        SlotKind.SearchBox,
        SlotKind.PaneHeader,
        SlotKind.PaneFooter,
        SlotKind.CustomContent,
        SlotKind.Overlay,
    };

    /// <summary>SelectedItem 受控：写回会触发 SelectionChanged，需要回声抑制。</summary>
    private static readonly EchoGuard SelectionEcho = new();

    /// <summary>受控目标值：<c>Loaded</c> 之后菜单项才到位时，靠它补发一次。</summary>
    private static readonly WeakTable<MuxControls.NavigationView, SelectedTarget> Targets = new();

    /// <summary>
    /// 菜单正在整批替换（<c>MenuItems</c> 重建 / 左右与顶部布局互切）。
    /// </summary>
    /// <remarks>
    /// <b>它是"持续标记"而不是"时间窗"，这一点是刻意的。</b>
    /// 这两处改动的后果由 <c>repeater</c> 承载，而 repeater 是<b>布局期</b>才把元素
    /// realize 出来的——源码注释原文（<c>release/2.8</c>
    /// <c>dev/NavigationView/NavigationView.cpp</c>，<c>OnSelectionModelSelectionChanged</c>）：
    /// <c>"Template has not been applied yet. SelectionModel's selectedIndex state will
    /// get properly updated after the repeater finishes loading."</c>
    /// 即：选中状态的重算会落在"repeater 加载完"那个时刻，而不是我们改集合的那一行。
    /// 用 <c>using (Silence(...))</c> 那种时间窗罩不住它——窗在我们返回时就关了，
    /// 而那一发事件还没到（与第 18 节记的那条边界是同一种形状）。
    /// 所以这里用显式开门 / 关门的标记，并且<b>开到受控值补发完</b>才关。
    /// </remarks>
    private static readonly WeakTable<MuxControls.NavigationView, bool> Rebuilding = new();

    /// <summary>
    /// 挂上去的六个委托，Unmount 要拿它们真的 <c>-=</c>（否则重新挂载会挂第二遍）。
    /// </summary>
    /// <remarks>
    /// 语义与 <c>RadioButtonsHandler.Handlers</c> 一致，详见那边的注释。
    /// 从三条涨到六条是因为这一族补齐了官方那几条回执（点击两出口 + 返回 + 形态 +
    /// 层级项展开/收起）。<b>面板开合不在这里</b>：它不是事件订阅，而是
    /// <see cref="PaneWatch"/> 那条依赖属性监视——与官方同一条机制，理由见那边。
    /// </remarks>
    private static readonly WeakTable<
        MuxControls.NavigationView,
        (Windows.Foundation.TypedEventHandler<MuxControls.NavigationView, MuxControls.NavigationViewSelectionChangedEventArgs>? Selection,
         Windows.Foundation.TypedEventHandler<MuxControls.NavigationView, MuxControls.NavigationViewItemInvokedEventArgs>? Invoked,
         Windows.Foundation.TypedEventHandler<MuxControls.NavigationView, MuxControls.NavigationViewBackRequestedEventArgs>? Back,
         Windows.Foundation.TypedEventHandler<MuxControls.NavigationView, MuxControls.NavigationViewDisplayModeChangedEventArgs>? DisplayMode,
         Windows.Foundation.TypedEventHandler<MuxControls.NavigationView, MuxControls.NavigationViewItemExpandingEventArgs>? Expanding,
         Windows.Foundation.TypedEventHandler<MuxControls.NavigationView, MuxControls.NavigationViewItemCollapsedEventArgs>? Collapsed)> Handlers = new();

    /// <summary>
    /// <c>IsPaneOpen</c> 依赖属性监视的 <b>token</b>（Unmount 要拿它反注册）。
    /// </summary>
    /// <remarks>
    /// <b>为什么监属性而不是订阅 <c>PaneOpened</c> / <c>PaneClosed</c>——这一段是照官方
    /// 抄的机制选择</b>（<c>Element.NavigationView.cs:39-50</c>，issue #916 那段原文）：
    /// <list type="bullet">
    /// <item><description>DP 正是协调器 diff 的那个量，报出去的 bool 不可能与控件不一致。
    /// 被取消的那次 <c>PaneClosing</c> 之后 DP 仍停在请求值，走事件就会把 app 一个
    /// "下一轮 diff 视为空写"的值递回去。</description></item>
    /// <item><description><c>PaneOpened</c> / <c>PaneClosed</c> 要等面板动画走完才到，
    /// DP 监视在有效值落定那一刻就到。</description></item>
    /// </list>
    /// 语义与 <c>ExpanderHandler.WatchTokens</c> 一致：<b>它同时是"订阅过没有"的守卫</b>，
    /// 生命周期与订阅同起同落，重新挂载不会叠第二份。
    /// </remarks>
    private static readonly WeakTable<MuxControls.NavigationView, long> PaneWatch = new();

    protected override MuxControls.NavigationView Mount(
        Reconciler reconciler,
        NavigationViewElement element)
    {
        var nav = new MuxControls.NavigationView
        {
            IsPaneOpen = element.IsPaneOpen,
            IsSettingsVisible = element.IsSettingsVisible,
            IsBackButtonVisible = element.IsBackButtonVisible,
            IsBackEnabled = element.IsBackEnabled,
            AlwaysShowHeader = element.AlwaysShowHeader,
            IsPaneToggleButtonVisible = element.IsPaneToggleButtonVisible,
            PaneDisplayMode = element.PaneDisplayMode,
            IsPaneVisible = element.IsPaneVisible,
            IsTitleBarAutoPaddingEnabled = element.IsTitleBarAutoPaddingEnabled,
            SelectionFollowsFocus = element.SelectionFollowsFocus,
            OverflowLabelMode = element.OverflowLabelMode,
            ShoulderNavigationEnabled = element.ShoulderNavigationEnabled,
        };

        if (element.PaneTitle is { } paneTitle)
        {
            nav.PaneTitle = paneTitle;
        }

        // 四条"NaN = 不写"的宽度：写进去就是把控件自己那份默认（现读 2.8.7 winmd：
        // 320 / 48 / 641 / 1008）顶掉，所以只在作者显式给值时下发。官方同一条，
        // 而且官方那句"改回 NaN 也不会恢复默认"的粘性在这里是<b>有意的</b>——
        // 我们没有"控件默认值"这一份可还原的真相，硬还原成抄来的数字更糟。
        ApplyLength(element.OpenPaneLength, v => nav.OpenPaneLength = v);
        ApplyLength(element.CompactPaneLength, v => nav.CompactPaneLength = v);
        ApplyLength(element.CompactModeThresholdWidth, v => nav.CompactModeThresholdWidth = v);
        ApplyLength(element.ExpandedModeThresholdWidth, v => nav.ExpandedModeThresholdWidth = v);

        FillMenuGroup(nav.MenuItems, element.MenuItems);
        FillMenuGroup(nav.FooterMenuItems, element.FooterMenuItems);

        var slots = new NavSlots();
        Slots[nav] = slots;
        ApplySlot(reconciler, nav, slots, SlotKind.Header, null, element.Header);
        ApplySlot(reconciler, nav, slots, SlotKind.SearchBox, null, element.AutoSuggestBox);
        ApplySlot(reconciler, nav, slots, SlotKind.PaneHeader, null, element.PaneHeader);
        ApplySlot(reconciler, nav, slots, SlotKind.PaneFooter, null, element.PaneFooter);
        ApplySlot(reconciler, nav, slots, SlotKind.CustomContent, null, element.PaneCustomContent);
        ApplySlot(reconciler, nav, slots, SlotKind.Overlay, null, element.ContentOverlay);

        // 顺序不能反：先把带闸的事件处理器挂上，再写受控值——
        // 与 ItemsViewHandler.Initialize 那条同一个道理。
        Rebind(nav, element);
        ApplySelection(nav, element.SelectedTag, element.SelectedIndex);

        nav.Content = element.Content is null ? null : reconciler.Build(element.Content);

        // 菜单项要等 repeater 加载完才真正到位（源码依据见 Rebuilding 那段注释），
        // 所以 Loaded 之后按目标值再补发一次，否则"进页面就没有选中项"。
        ReadyGate.Arm(nav, ctl =>
        {
            if (Targets.TryGetValue(ctl, out var target))
            {
                ApplySelection(ctl, target.Tag, target.Index);
            }
        });

        return nav;
    }

    /// <summary>
    /// "作者给的值是 <c>NaN</c> 就不下发"这一条判据的唯一落点。
    /// </summary>
    /// <remarks>
    /// 单拎出来是因为 Mount 与 Update 两边各要用它四次，判据写八遍就会有人只改一半。
    /// 官方那侧的语义同一条（<c>Element.cs</c> 那四句 "NaN means Reactor never writes
    /// this property"），而且"改回 <c>NaN</c> 也不会恢复默认"的粘性在这里是<b>有意的</b>——
    /// 我们手里没有"控件默认值"这份可还原的真相，硬还原成抄来的数字更糟。
    /// </remarks>
    private static void ApplyLength(double next, Action<double> write)
    {
        if (!double.IsNaN(next))
        {
            write(next);
        }
    }

    protected override void Update(
        Reconciler reconciler,
        NavigationViewElement oldElement,
        NavigationViewElement newElement,
        MuxControls.NavigationView control)
    {
        // 只写真正变化的属性：NavigationView 会按用户操作自己开合 pane，
        // 每帧无条件写回 IsPaneOpen 会把用户的开合状态强行拽回来 → 导航条反复开合闪烁。
        //
        // 这一发写下去<b>当场就会</b>走到 PaneWatch 那个监视里，而此刻 <see cref="Callbacks"/>
        // 还是<b>上一轮渲染</b>那份——<c>Rebind</c> 在函数的最后（:2374）。官方也是这个次序，
        // 并且把这件事写成了契约（<c>Element.NavigationView.cs:48-50</c>：一次 Update 里的
        // 写入，回声走的是上一轮那个回调）。它不坏，因为这一族要求的是"把值喂回同一个
        // state"，而 state 与回调换不换份无关；知道这件事是为了以后有人把 Rebind 提到前面时
        // 明白自己改的是语义，不是整理代码。
        if (oldElement.IsPaneOpen != newElement.IsPaneOpen)
        {
            control.IsPaneOpen = newElement.IsPaneOpen;
        }

        if (oldElement.IsSettingsVisible != newElement.IsSettingsVisible)
        {
            control.IsSettingsVisible = newElement.IsSettingsVisible;
        }

        if (oldElement.IsBackButtonVisible != newElement.IsBackButtonVisible)
        {
            control.IsBackButtonVisible = newElement.IsBackButtonVisible;
        }

        if (oldElement.IsBackEnabled != newElement.IsBackEnabled)
        {
            control.IsBackEnabled = newElement.IsBackEnabled;
        }

        if (oldElement.AlwaysShowHeader != newElement.AlwaysShowHeader)
        {
            control.AlwaysShowHeader = newElement.AlwaysShowHeader;
        }

        if (oldElement.IsPaneToggleButtonVisible != newElement.IsPaneToggleButtonVisible)
        {
            control.IsPaneToggleButtonVisible = newElement.IsPaneToggleButtonVisible;
        }

        if (oldElement.IsPaneVisible != newElement.IsPaneVisible)
        {
            control.IsPaneVisible = newElement.IsPaneVisible;
        }

        if (oldElement.IsTitleBarAutoPaddingEnabled != newElement.IsTitleBarAutoPaddingEnabled)
        {
            control.IsTitleBarAutoPaddingEnabled = newElement.IsTitleBarAutoPaddingEnabled;
        }

        if (oldElement.SelectionFollowsFocus != newElement.SelectionFollowsFocus)
        {
            control.SelectionFollowsFocus = newElement.SelectionFollowsFocus;
        }

        if (oldElement.OverflowLabelMode != newElement.OverflowLabelMode)
        {
            control.OverflowLabelMode = newElement.OverflowLabelMode;
        }

        if (oldElement.ShoulderNavigationEnabled != newElement.ShoulderNavigationEnabled)
        {
            control.ShoulderNavigationEnabled = newElement.ShoulderNavigationEnabled;
        }

        if (!Equals(oldElement.PaneTitle, newElement.PaneTitle))
        {
            control.PaneTitle = newElement.PaneTitle ?? string.Empty;
        }

        // 四条"NaN = 不写"的：值没变就什么都不做；变成 NaN 也<b>不</b>去还原默认
        // （粘性的理由见 <see cref="ApplyLength"/>）。所以这里判的是"给了值且与上帧不同"。
        if (!Equals(oldElement.OpenPaneLength, newElement.OpenPaneLength))
        {
            ApplyLength(newElement.OpenPaneLength, v => control.OpenPaneLength = v);
        }

        if (!Equals(oldElement.CompactPaneLength, newElement.CompactPaneLength))
        {
            ApplyLength(newElement.CompactPaneLength, v => control.CompactPaneLength = v);
        }

        if (!Equals(oldElement.CompactModeThresholdWidth, newElement.CompactModeThresholdWidth))
        {
            ApplyLength(
                newElement.CompactModeThresholdWidth,
                v => control.CompactModeThresholdWidth = v);
        }

        if (!Equals(oldElement.ExpandedModeThresholdWidth, newElement.ExpandedModeThresholdWidth))
        {
            ApplyLength(
                newElement.ExpandedModeThresholdWidth,
                v => control.ExpandedModeThresholdWidth = v);
        }

        // 下面这两处改动的作者都是我们，引发的选中重算却由 repeater 承载，
        // 到场时间在我们返回之后（源码依据见 <see cref="Rebuilding"/> 那段注释）。
        // 所以抑制用<b>持续标记</b>，并且开到受控值补发完才关——
        // 用 using 那种时间窗会在返回那一刻就关掉，而那一发事件还没到。
        var modeChanged = oldElement.PaneDisplayMode != newElement.PaneDisplayMode;
        var menuChanged = !SameMenuItems(oldElement.MenuItems, newElement.MenuItems);
        var footerChanged = !SameMenuItems(oldElement.FooterMenuItems, newElement.FooterMenuItems);
        var rebuild = modeChanged || menuChanged || footerChanged;

        if (rebuild)
        {
            Rebuilding.Set(control, true);
        }

        try
        {
            if (modeChanged)
            {
                // 与 MenuItems 同一族：UpdateRepeaterItemsSource 在 Top / Left 之间切换时
                // 会把另一侧的 repeater 源置空、这一侧重建（源码同一个函数），
                // 选中项同样可能跟着塌一次。
                control.PaneDisplayMode = newElement.PaneDisplayMode;
            }

            // MenuItems 是 Clear() 之后重新 Add 的。清空把选中容器一起带走了：
            // SelectionModel 的 SelectedItem() 变 nullptr，而 NavigationView 自己的
            // SelectedItem 依赖属性此刻还是旧值 —— 于是
            // OnSelectionModelSelectionChanged 那条早退（selectedItem == SelectedItem()）
            // 不成立，它会继续走 SetSelectedItemAndExpectItemInvoke… → ChangeSelection
            // → RaiseSelectionChangedEvent。这一发的作者是我们，不是用户。
            // （release/2.8 dev/NavigationView/NavigationView.cpp，函数体逐字核对过；
            // 早退条件是 m_shouldIgnoreNextSelectionChange || selectedItem == SelectedItem()
            // || !m_appliedTemplate。）
            // 两族各自重建：只有底部那族变了就别动上面那族（官方的
            // ApplyMenuAndSelection :275-278 也是逐族判引用、逐族 reconcile）。
            if (menuChanged)
            {
                FillMenuGroup(control.MenuItems, newElement.MenuItems);
            }

            if (footerChanged)
            {
                FillMenuGroup(control.FooterMenuItems, newElement.FooterMenuItems);
            }

            // 重建过就必须重新落一次受控值：控件里的 SelectedItem 可能已经被清空，
            // 而 element 侧的下标往往压根没变——那就是"丢状态"，不是假回调。
            ApplySelection(control, newElement.SelectedTag, newElement.SelectedIndex);
        }
        finally
        {
            if (rebuild)
            {
                Rebuilding.Set(control, false);
            }
        }

        reconciler.PatchSingleChild(control, oldElement.Content, newElement.Content);

        // 六个内容槽：这一族的规矩是"能就地 patch 就 patch"，每轮换一个新实例会把
        // 用户正在输入/正在点的那点状态整个带走（搜索框那件事最早就是这么发现的）。
        var slots = Slots.TryGetValue(control, out var known) ? known : NewSlots(control);
        ApplySlot(reconciler, control, slots, SlotKind.Header, oldElement.Header, newElement.Header);
        ApplySlot(
            reconciler,
            control,
            slots,
            SlotKind.SearchBox,
            oldElement.AutoSuggestBox,
            newElement.AutoSuggestBox);
        ApplySlot(
            reconciler,
            control,
            slots,
            SlotKind.PaneHeader,
            oldElement.PaneHeader,
            newElement.PaneHeader);
        ApplySlot(
            reconciler,
            control,
            slots,
            SlotKind.PaneFooter,
            oldElement.PaneFooter,
            newElement.PaneFooter);
        ApplySlot(
            reconciler,
            control,
            slots,
            SlotKind.CustomContent,
            oldElement.PaneCustomContent,
            newElement.PaneCustomContent);
        ApplySlot(
            reconciler,
            control,
            slots,
            SlotKind.Overlay,
            oldElement.ContentOverlay,
            newElement.ContentOverlay);

        Rebind(control, newElement);
    }

    /// <summary>补一份槽位配对（正常路径轮不到它：Mount 就建好了；这里是给"控件不是我们建的"那种兜底留的）。</summary>
    private static NavSlots NewSlots(MuxControls.NavigationView control)
    {
        var slots = new NavSlots();
        Slots[control] = slots;
        return slots;
    }

    /// <summary>
    /// 六个内容槽（页头 / 搜索框 / 面板头 / 面板脚 / 自定义内容 / 内容覆盖）的共用落点。
    /// </summary>
    /// <remarks>
    /// <b>它们是内容槽，不是值。</b>与 <c>SettingsCardHandlerBase</c> 的图标、
    /// <c>TitleBarHandler</c> 的中间/右端同一条规矩：每轮渲染都换一个新实例，用户正在
    /// 输入的那点东西（搜索框里的文本、候选列表的展开状态、键盘焦点）会被整套带走，
    /// 现象是"打一个字搜索框就抖一下"。所以这里能就地 patch 就 patch，
    /// 只在元素形状换了才重建。
    /// <para>
    /// 六条共用一个函数、槽位用 <see cref="SlotKind"/> 区分，是因为配对必须存在
    /// <b>同一张表</b>里：<see cref="ExtraSlotsOf"/> 一次报六条，卸载递归只看那一份
    /// 真相；分成六个各写一遍的函数，就会有人只改其中三个（这一族以前正是这样，
    /// 搜索框单独占了一张 <c>SearchBoxes</c> 表，所以它从来没被报进回收路径）。
    /// </para>
    /// </remarks>
    private static void ApplySlot(
        Reconciler reconciler,
        MuxControls.NavigationView control,
        NavSlots slots,
        SlotKind kind,
        Element? oldElement,
        Element? newElement)
    {
        var (current, previous) = PairOf(slots, kind);

        if (newElement is null)
        {
            if (current is not null)
            {
                Assign(control, kind, null);
                slots.Pairs[kind] = (null, null);
                reconciler.UnmountNative(current, previous ?? EmptyElement.Instance);
            }

            return;
        }

        if (current is null)
        {
            var native = reconciler.Build(newElement);
            if (!SlotAccepts(kind, native))
            {
                return;
            }

            Assign(control, kind, native);
            slots.Pairs[kind] = (native, newElement);
            return;
        }

        if (previous is not null && Reconciler.CanPatch(previous, newElement))
        {
            reconciler.Patch(current, previous, newElement);
            slots.Pairs[kind] = (current, newElement);
            return;
        }

        if (previous is not null)
        {
            reconciler.UnmountNative(current, previous);
        }

        var rebuilt = reconciler.Build(newElement);
        if (!SlotAccepts(kind, rebuilt))
        {
            // 换不上新的也不能把旧的那棵留在控件里：它已经不配对，
            // 留着就是一个再没人回收、也再没人更新的孤儿。
            Assign(control, kind, null);
            slots.Pairs[kind] = (null, null);
            return;
        }

        Assign(control, kind, rebuilt);
        slots.Pairs[kind] = (rebuilt, newElement);
    }

    /// <summary>
    /// 控件这一侧收不收这个元素。
    /// </summary>
    /// <remarks>
    /// 只有搜索框那一格有得挑：winmd 里签的是
    /// <c>public extern AutoSuggestBox AutoSuggestBox</c>，别的控件类型递交不进去。
    /// 元素侧现在已经是 <c>AutoSuggestBoxElement?</c>（编译期就挡了一道），
    /// 这一问留的是"元素是它、Build 出来的却不是 AutoSuggestBox"那种实现跑偏的情形——
    /// 忽略并留痕，不抛：搜索框从来不是关键路径，为一个可选装饰框把整棵界面树带崩不值得。
    /// </remarks>
    private static bool SlotAccepts(SlotKind kind, UIElement native)
    {
        if (kind == SlotKind.SearchBox && native is not AutoSuggestBox)
        {
            ReactorApplication.Trace(
                "[reactor] NavigationView.AutoSuggestBox 只收 AutoSuggestBox，" +
                $"收到 {native.GetType().Name}，忽略");
            return false;
        }

        return true;
    }

    /// <summary>取这一格现有的配对；没挂过就是 <c>(null, null)</c>。</summary>
    private static (UIElement? Native, Element? Element) PairOf(NavSlots slots, SlotKind kind) =>
        slots.Pairs.TryGetValue(kind, out var pair) ? pair : default;

    /// <summary>把元素构建出来的控件交到官方那六个属性之一上。<c>null</c> 就是清空这一格。</summary>
    private static void Assign(MuxControls.NavigationView control, SlotKind kind, UIElement? native)
    {
        switch (kind)
        {
            case SlotKind.Header: control.Header = native; break;
            case SlotKind.SearchBox: control.AutoSuggestBox = (AutoSuggestBox?)native; break;
            case SlotKind.PaneHeader: control.PaneHeader = native; break;
            case SlotKind.PaneFooter: control.PaneFooter = native; break;
            case SlotKind.CustomContent: control.PaneCustomContent = native; break;
            default: control.ContentOverlay = native; break;
        }
    }

    /// <summary>
    /// 卸载递归用的槽位配对：六个内容槽都在控件的属性上，但不是 <c>Content</c>
    /// 那一条通用路径认得出的形状，所以必须由这里报。
    /// </summary>
    /// <remarks>
    /// <b>读的是 <see cref="Slots"/>，而那张表在 <c>Unmount</c> 里不许摘</b>，
    /// 理由见 <see cref="Slots"/> 的注释（顺序：<c>Unmount</c> 先跑、这里后跑）。
    /// <para>
    /// 报的是 <see cref="SlotOrder"/> 里每一格的配对，不是"六个具名字段各写一遍"——
    /// 一份清单只可能整个漏掉一格，六行手抄则可能漏掉其中三行，而后者正是这一族
    /// 从前漏掉搜索框的那次事故形状。
    /// </para>
    /// </remarks>
    protected override IReadOnlyList<(UIElement Native, Element? Element)> ExtraSlotsOf(
        MuxControls.NavigationView control)
    {
        if (!Slots.TryGetValue(control, out var slots))
        {
            return Array.Empty<(UIElement, Element?)>();
        }

        var into = new List<(UIElement, Element?)>(SlotOrder.Length);

        foreach (var kind in SlotOrder)
        {
            var (native, element) = PairOf(slots, kind);
            if (native is not null)
            {
                into.Add((native, element));
            }
        }

        return into;
    }

    protected override Element? SingleChildOf(NavigationViewElement element) => element.Content;

    /// <summary>
    /// 控件当前的<b>可选中序列</b>：整棵 <c>MenuItems</c>（父项在前、子项紧随）
    /// 接上整棵 <c>FooterMenuItems</c>，只收写了身份串的 <c>NavigationViewItem</c>。
    /// </summary>
    /// <remarks>
    /// <b>这一条遍历就是"下标"与"身份"这对坐标的唯一出处</b>，因为官方也是这么走的：
    /// <c>FindItemByTag</c>（<c>Element.NavigationView.cs:420-433</c>）先比本节点的
    /// <c>Tag</c>、再递归进 <c>nvi.MenuItems</c>，命中即返回；
    /// <c>ApplyMenuAndSelection</c>（<c>:290-292</c>）则是 <c>MenuItems</c> 整棵走完再走
    /// <c>FooterMenuItems</c>，两棵都失败才轮到哨兵。于是<b>前序 + menu 先于 footer</b>
    /// 就是官方的"同名谁赢"：先被走到者赢。
    /// <para>
    /// <c>IsHeader</c> 那类分区标题是 <c>NavigationViewItemHeader</c>，不是
    /// <c>NavigationViewItem</c>，压根不进这条序列（官方同律：<c>if (item is
    /// NavigationViewItem nvi)</c> 这一句就把标题与分隔线一起挡在外面）。所以
    /// <b>"这一项的序号"不等于"它在控件集合里的位置"</b>——标题占着集合里的格子，
    /// 却占不住身份序列里的序号。作者拿到的 <c>OnSelectedIndexChanged</c> 是后者。
    /// </para>
    /// <para>
    /// 没有身份串的父项仍然往里走（官方的递归也一样：它只在自己身上比 <c>Tag</c>，
    /// 不匹配照样进子节点）。真出现"父项无身份、子项有身份"只会是用户手塞进
    /// <c>MenuItems</c> 的自定义容器——那时子项仍寻得到，这是官方的行为。
    /// </para>
    /// </remarks>
    private static List<object> Selectables(MuxControls.NavigationView control)
    {
        var into = new List<object>();
        CollectSelectables(control.MenuItems, into);
        CollectSelectables(control.FooterMenuItems, into);
        return into;
    }

    private static void CollectSelectables(
        IList<object>? items,
        List<object> into)
    {
        if (items is null)
        {
            return;
        }

        foreach (var raw in items)
        {
            if (raw is not MuxControls.NavigationViewItem item)
            {
                continue;
            }

            if (item.Tag is string)
            {
                into.Add(raw);
            }

            CollectSelectables(item.MenuItems, into);
        }
    }

    /// <summary>
    /// 身份表：<c>keys[i]</c> 就是 <see cref="Selectables"/> 里第 <c>i</c> 项的身份。
    /// </summary>
    /// <remarks>
    /// 身份从<b>控件</b>读，不从元素读：这样 <c>Loaded</c> 之后的补发与 <c>Update</c>
    /// 用的是同一份真相，不必把元素存进弱表（存了就是一份会过期的副本）。
    /// 序列的形状与访问顺序见 <see cref="Selectables"/>；这里只做一次取值。
    /// </remarks>
    private static List<string> KeysOf(List<object> selectables)
    {
        var keys = new List<string>(selectables.Count);

        foreach (var raw in selectables)
        {
            keys.Add((string)((MuxControls.NavigationViewItem)raw).Tag);
        }

        return keys;
    }

    /// <summary>
    /// 把受控选中项落到控件上。两条通道（<c>SelectedTag</c> / <c>SelectedIndex</c>）
    /// 先合成一个落点，再下发。
    /// </summary>
    /// <remarks>
    /// <b><c>NavigationView</c> 没有 <c>SelectedIndex</c> 属性</b>，当前值只能从
    /// <see cref="Selectables"/> 反查（<c>-1</c> = 没有选中，
    /// <b>也 = 选中了内置设置项</b>——它在 settings 那条 repeater 里，不在这条序列里）。
    /// 这是它与 <c>ComboBox</c> 那三个 <c>Selector</c> 唯一的结构差别，
    /// 判据本身照旧共用 <see cref="SelectionPolicy"/>；"一个整数压不下两种状态"
    /// 的代价在下面那个清空分支里单独立了一条处理。
    /// <para>
    /// <b>落点是容器，不是 <c>MenuItems[index]</c></b>：序号现在跨子项与底部项，
    /// 顶层集合根本装不下它（官方同一条：<c>:289-292</c> 一路 <c>??</c> 到最后
    /// 赋给 <c>SelectedItem</c> 的都是<b>找到的那个容器</b>）。
    /// </para>
    /// </remarks>
    private static void ApplySelection(
        MuxControls.NavigationView control,
        string? selectedTag,
        int selectedIndex)
    {
        Targets.Set(control, new SelectedTarget(selectedIndex, selectedTag));

        var selectables = Selectables(control);
        var resolution = NavIdentity.Resolve(selectedTag, selectedIndex, KeysOf(selectables));
        var currentIsSettings = ReferenceEquals(control.SelectedItem, control.SettingsItem);

        if (resolution.Kind == NavTargetKind.OutOfRange)
        {
            ReactorLog.Gate(
                $"NavigationView{CtlId.Tag(control)} 受控值 {selectedIndex} 越界" +
                $"（可选中项 {selectables.Count} 条，MenuItems={control.MenuItems.Count}），不下发");
            return;
        }

        if (resolution.Kind == NavTargetKind.Settings)
        {
            // 官方 ApplyMenuAndSelection（:290-293）的最后一档：SelectedTag == SettingsTag
            // → SelectedItem = SettingsItem。不登记回声：ShouldExpectEcho 要求下标 >= 0，
            // 而设置项不在这条集合里；况且经由 API 写入 SelectedItem 本来就不抛事件
            // （早退条件逐字核对过，见下面 Clear / Menu 两档的注释）。
            if (!currentIsSettings)
            {
                control.SelectedItem = control.SettingsItem;
            }

            return;
        }

        var index = resolution.Index;

        // 清空这一档必须绕一次 ShouldApply：设置项的下标反查也是 -1，
        // 拿 -1 与目标 -1 一比就成"值已经对了"，于是选中设置项之后再也清不掉。
        if (index < 0 && currentIsSettings)
        {
            control.SelectedItem = null;
            return;
        }

        if (!SelectionPolicy.ShouldApply(
                selectables.Count,
                selectables.IndexOf(control.SelectedItem),
                index))
        {
            return;
        }

        if (SelectionGate.ShouldExpectEcho(
                index,
                ReadyGate.IsReady(control),
                Rebuilding.TryGetValue(control, out var busy) && busy))
        {
            SelectionEcho.Expect(control, index);
        }

        control.SelectedItem = index < 0 ? null : selectables[index];

        // 这一发大概率**根本不会有回声**：API 写入 SelectedItem 会同步走到
        // OnSelectionModelSelectionChanged，而那里在 <c>selectedItem == SelectedItem()</c>
        // 时直接 return —— 即"经由 API 选中"不抛事件（源码同上，函数体逐字核对过）。
        // 既然等不到就撤销，别把它留成一条陈旧期望。
        SelectionEcho.CancelIfUnconsumed(control);
    }

    protected override void Unmount(Reconciler reconciler, MuxControls.NavigationView control)
    {
        ReadyGate.Disarm(control);
        SelectionEcho.Forget(control);

        // 先反注册再摘键：顺序反了就是"键没了、监视还在"，重新挂载会再叠一份。
        // 与 ExpanderHandler.Unmount 同一条（Handlers.Template.cs:720-725）。
        if (PaneWatch.TryGetValue(control, out var paneToken))
        {
            control.UnregisterPropertyChangedCallback(
                MuxControls.NavigationView.IsPaneOpenProperty, paneToken);
            PaneWatch.Remove(control);
        }

        if (Handlers.TryGetValue(control, out var attached))
        {
            if (attached.Selection is { } selection)
            {
                control.SelectionChanged -= selection;
            }

            if (attached.Invoked is { } invoked)
            {
                control.ItemInvoked -= invoked;
            }

            if (attached.Back is { } back)
            {
                control.BackRequested -= back;
            }

            if (attached.DisplayMode is { } displayMode)
            {
                control.DisplayModeChanged -= displayMode;
            }

            if (attached.Expanding is { } expanding)
            {
                control.Expanding -= expanding;
            }

            if (attached.Collapsed is { } collapsed)
            {
                control.Collapsed -= collapsed;
            }

            Handlers.Remove(control);
        }

        Callbacks.Remove(control);
        Targets.Remove(control);
        Rebuilding.Remove(control);

        // 这里**不能** Slots.Remove(control)：这张表就是 ExtraSlotsOf 的数据源，
        // 而 Unmount 跑在它之前（顺序见 <see cref="Slots"/> 的注释与 Reconciler.cs
        // :1135 / :1081）。摘了它，紧接着那一次报空，六个内容槽的子树因此不回收——
        // 那正是本仓 SplitView / TwoPaneView 两处真漏的形状（判据在 EchoContractTests
        // 第六道，注释在 Handlers.TitleBar.cs:203-213）。
        // 不摘也不泄漏内存：键是控件自己，表是弱键的（见 WeakTable 的类注释）。
    }

    /// <summary>
    /// 事件侧：把容器换算成<b>可选中序列的序号</b>（与 <see cref="ApplySelection"/>
    /// 下发时用的序号同一条序列，所以回声登记能对上）。
    /// </summary>
    /// <remarks>
    /// 反查不到就是 <c>-1</c>：设置项、以及任何不是我们造出来的容器都落到这一档。
    /// 注意这里<b>不能</b>用 <c>MenuItems.IndexOf</c>——子项与底部项不在那条集合里，
    /// 用它会把它自己的项报成 -1，回声判定随即失真。
    /// </remarks>
    private static int OrdinalOf(MuxControls.NavigationView control, object? container) =>
        container is null ? -1 : Selectables(control).IndexOf(container);

    /// <summary>
    /// 填一族菜单（<c>MenuItems</c> 或 <c>FooterMenuItems</c>）：清空后按数据重建，
    /// 子项递归走这同一个函数，所以<b>身份写入仍然只有这一处</b>（第二十六道锁的就是这一点）。
    /// </summary>
    /// <remarks>
    /// <b>这里刻意不做"一次填两族"的包装方法</b>：第九道契约对辅助方法是去查
    /// <b>它的调用点</b>有没有被罩住（<c>AllCallSitesSilenced</c>），只认一层；
    /// 中间再套一个"只在 Mount 里调"的 helper 就落在那一层的视野外，
    /// 它会判集合里那句 <c>item.Icon =</c> 没罩窗——而罩窗只存在于真正的调用点上
    /// （Mount 与 Update 的抑制块）。两个调用点各写各的，契约看得见，读代码的人也看得见。
    /// <para>
    /// <b>这一族与官方还差一档：官方复用菜单容器。</b><c>StructureMatches</c> 成立时
    /// 原地改（<c>:312-329</c>），不成立时按 tag 复用容器再重建集合（<c>:331-355</c>）。
    /// 我们只有"整族重建"这一档，那是 <c>docs/official-parity.md</c> 的欠账、不在这一批：
    /// 复用省掉的是视觉态与动画的丢失，代价是两套结构必须逐字段对齐，风险在另一条线上。
    /// </para>
    /// </remarks>
    private static void FillMenuGroup(
        IList<object> target,
        IReadOnlyList<NavigationViewItemData>? items)
    {
        target.Clear();

        var list = items ?? Array.Empty<NavigationViewItemData>();
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] is not { } data)
            {
                continue;
            }

            if (data.IsHeader)
            {
                // 分区标题：只取 Content（官方 SeedMenuItems :301-303 同一条）。
                // 它不可选中、没有身份，于是也不进 Selectables——作者的 SelectedTag
                // 命不中它，这是官方的行为，不是漏做。
                target.Add(new MuxControls.NavigationViewItemHeader { Content = data.Content });
                continue;
            }

            var item = new MuxControls.NavigationViewItem
            {
                Content = data.Content,

                // 这里写的是<b>身份</b>，不是下标（官方 CreateNavItem :406 同一条：
                // <c>Tag = data.Tag ?? data.Content</c>）。原先写 <c>i</c>，把作者给的
                // <c>Tag</c> 整个覆盖掉，后果是选中只能按下标寻址——菜单一变
                // （增删、换数据源、分类折叠）下标就换了主人，身份不会。
                // 下标现在是反查出来的：见 Selectables / OrdinalOf。
                Tag = NavIdentity.Key(data.Tag, data.Content),
            };

            if (data.Icon is { } glyph)
            {
                item.Icon = new FontIcon { Glyph = glyph };
            }

            if (data.Children is { Length: > 0 } children)
            {
                // 递归在 Add 之前：父项先进集合、再挂子项，跟官方 CreateNavItem
                // （:413-416 先建子项再 return）落成的树形状一致。
                FillMenuGroup(item.MenuItems, children);
            }

            target.Add(item);
        }
    }

    /// <summary>
    /// 两族菜单是否逐字段等值（决定要不要重建）。
    /// </summary>
    /// <remarks>
    /// <b>为什么不直接比 <c>element.MenuItems</c> 的引用</b>：每轮渲染都会
    /// <c>params</c> 组一个新数组，引用比较等于"永远重建"。这里是<b>按值递归</b>比较，
    /// 于是"文字没变的重复渲染"不再拆掉菜单——用户正在展开的二级菜单、正在按住的
    /// 那一下 ripple 才不会被每一帧带走。<see cref="Children"/> 也走同一条递归，
    /// 否则子项一写就退化成"永远重建"。
    /// </remarks>
    private static bool SameMenuItems(
        IReadOnlyList<NavigationViewItemData>? a,
        IReadOnlyList<NavigationViewItemData>? b)
    {
        a ??= Array.Empty<NavigationViewItemData>();
        b ??= Array.Empty<NavigationViewItemData>();
        if (a.Count != b.Count)
        {
            return false;
        }

        for (var i = 0; i < a.Count; i++)
        {
            if (!SameItemData(a[i], b[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool SameItemData(
        NavigationViewItemData? a,
        NavigationViewItemData? b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        if (a is null || b is null
            || a.Content != b.Content
            || a.Icon != b.Icon
            || a.Tag != b.Tag
            || a.IsHeader != b.IsHeader)
        {
            return false;
        }

        if (a.Children is null || b.Children is null)
        {
            return a.Children is null && b.Children is null;
        }

        return SameMenuItems(a.Children, b.Children);
    }

    /// <summary>
    /// 把控件推荐的 <c>NavigationTransitionInfo</c> 折成
    /// <see cref="NavigationTransition"/>（官方
    /// <c>Core/Element.NavigationView.cs:237-250</c> 那张表的逐字搬运）。
    /// </summary>
    /// <remarks>
    /// <b>认不出来的一档报 <c>null</c>，不报 <c>Default</c></b>——这条不是省事的缺省，
    /// 是官方注释里写明的判据（<c>:253-260</c>）：调用方把非 <c>null</c> 的返回值包成一次
    /// <c>NavigateOptions.Transition</c> 显式覆盖，而<b>逐次导航的覆盖排在宿主自己的
    /// <c>Transition</c> 之前</b>（官方 <c>NavigationHostLifecycle</c> 的
    /// <c>transitionOverride ?? node.HostTransition</c>）。所以拿"框架默认值"回答
    /// "我没有推荐"，等于悄悄顶掉了一个明确要求过 DrillIn 的宿主。
    /// <para>
    /// 这一族在 UWP 是<b>整表能搬的</b>：现读 2.8.7 winmd 确认
    /// <c>NavigationViewSelectionChangedEventArgs</c> 上有
    /// <c>RecommendedNavigationTransitionInfo</c>，四个 <c>*NavigationTransitionInfo</c>
    /// 与 <c>SlideNavigationTransitionEffect</c> 也都是 UWP 自己的类型
    /// （本库 <c>Handlers.Template.cs:1575-1581</c> 就在写 <c>Effect</c>，编译面自证）。
    /// </para>
    /// </remarks>
    private static NavigationTransition? RecommendedTransition(
        MuxAnim.NavigationTransitionInfo? transitionInfo) =>
        transitionInfo switch
        {
            MuxAnim.SlideNavigationTransitionInfo slide => RecommendedSlideTransition(slide.Effect),
            MuxAnim.EntranceNavigationTransitionInfo => NavigationTransition.Entrance(),
            MuxAnim.DrillInNavigationTransitionInfo => NavigationTransition.DrillIn(),
            MuxAnim.SuppressNavigationTransitionInfo => NavigationTransition.None,
            _ => null,
        };

    /// <summary>
    /// 滑动方向那一档单独拆出来（官方 <c>:261-266</c> 同形）：
    /// <b><c>FromLeft</c> / <c>FromRight</c> 之外的效果一律折成从下往上</b>，
    /// 因为 <c>Effect</c> 还有第三种值 <c>FromBottom</c>，那就是它的落点，
    /// 不是"未知值兜底"。
    /// </summary>
    private static NavigationTransition RecommendedSlideTransition(
        MuxAnim.SlideNavigationTransitionEffect effect) =>
        effect switch
        {
            MuxAnim.SlideNavigationTransitionEffect.FromLeft =>
                NavigationTransition.Slide(SlideDirection.FromLeft),
            MuxAnim.SlideNavigationTransitionEffect.FromRight =>
                NavigationTransition.Slide(SlideDirection.FromRight),
            _ => NavigationTransition.Slide(SlideDirection.FromBottom),
        };

    /// <summary>
    /// 登记回调并按需补挂事件（一个控件只挂一次，靠 <see cref="Handlers"/> 有没有键判断）。
    /// </summary>
    /// <remarks>
    /// 参数从前是五个位置参数，现在收整个元素：<b>这一族的回调涨到十条</b>
    /// （选中三出口 + 点击两出口 + 返回 + 面板开合 + 形态 + 展开/收起），
    /// 位置参数列表长到那个地步，"调用点顺序写反"就从假设风险变成必然事故。
    /// </remarks>
    private static void Rebind(MuxControls.NavigationView control, NavigationViewElement element)
    {
        if (!Handlers.ContainsKey(control))
        {
            Callbacks[control] = new NavHooks();

            // 三个委托都留一份：Unmount 要拿它们真的 -=（否则重新挂载会挂第二遍）。
            var selectionHandler =
                new Windows.Foundation.TypedEventHandler<
                    MuxControls.NavigationView,
                    MuxControls.NavigationViewSelectionChangedEventArgs>((_, args) =>
            {
                // 四道判据改走 SelectionGate 这个纯函数——与 ComboBox / RadioButtons
                // **同一份**代码。原来这里手写两遍 if 链（本文件另有 ItemInvoked 一份），
                // 后果不是判错，是判据演进时三份会各自漂移：Reason 归因、
                // ReadyStats.Suppressed 计数、ShouldRestoreAfterSuppress 那套
                // 都只长在共用路径上。漂移的现场版见 official-parity.md §C3。
                //
                // 判据零在这里由 container 守卫兑现：源码 RaiseSelectionChangedEvent
                // 在 nextItem 为 nullptr 时**不设** SelectedItemContainer，于是
                // "取消选中"那一发的容器是 null——等价于 SelectedSomething 为假。
                //
                // **但设置项要算"真选中"。**它的容器在，只是容器上的 Tag 不是我们写的
                // （那条项是 NavigationView 自己造的）。旧判据 item.Tag is int 把它
                // 归进"取消选中"吞掉，于是选中设置项在这条通道上永远没有回执：
                // 官方另走 OnSettingsSelected（DispatchSelectionChanged，
                // Element.NavigationView.cs:216-226），我们以前两边都没有。
                //
                // **顺序换了，结果没换**：旧写法是先问"重建中"再问"未就绪"，
                // Decide 的因果序是判据零在最前。此刻两问的落点还是同一个 return，
                // 差别只在归因（Reason 报"取消选中"而不是"重建中"）。但**这里一旦接上
                // ShouldRestoreAfterSuppress 那一层，这一序就变成语义差**——
                // 重建中会先被判据零认领并排一次纠正。届时要重新判，别照抄 ComboBox。
                var item = args.SelectedItemContainer as MuxControls.NavigationViewItem;
                var verdict = SelectionGate.Decide(
                    item is not null && (args.IsSettingsSelected || item.Tag is string),
                    ReadyGate.IsReady(control),
                    Rebuilding.TryGetValue(control, out var busy) && busy);

                if (SelectionGate.Suppress(verdict))
                {
                    ReadyStats.Suppressed++;
                    ReactorLog.Gate(
                        $"NavigationView{CtlId.Tag(control)} {SelectionGate.Reason(verdict)}，吞一发");
                    return;
                }

                if (!Callbacks.TryGetValue(control, out var current))
                {
                    return;
                }

                // 身份从容器上的 Tag 读（那就是作者给的 Tag ?? Content）；序号反过来查：
                // 序列里没有这个容器时是 -1，设置项正是这一档。
                var isSettings = args.IsSettingsSelected;
                var key = NavIdentity.ReportKey(isSettings, item?.Tag as string);
                var index = isSettings
                    ? -1
                    : OrdinalOf(control, item);

                // 控件推荐的转场，跟身份/下标一起报出去（官方 DispatchSelectionChanged
                // 的第 4 个参数，Element.NavigationView.cs:216-233）。
                var transition = RecommendedTransition(args.RecommendedNavigationTransitionInfo);

                if (isSettings)
                {
                    // 不消费回声：登记值恒 >= 0（ShouldExpectEcho 要求下标 >= 0），
                    // 拿 -1 去问不可能匹配，只会白记一次 mismatch 计数。
                    // 下标通道也不报：-1 在这条通道早就被"取消选中"占用了，
                    // 报出去等于让既有 app 收到一个它区分不了的新值——
                    // "选中设置项"与"什么都没选"分不开，正是官方开 OnSettingsSelected
                    // 的理由，我们照官方分两条通道，而不是把 -1 一值两用。
                    //
                    // 公开那条报的是 null，不是 SettingsTag——官方注释原话
                    // "OnSelectedTagChanged has always reported null for settings.
                    // Preserve that contract"（:220-222）；NavIdentity.ReportKey 就是
                    // 兑现这一句的地方。
                    current.SelectionTag?.Invoke(key);
                    if (current.Settings is { } settingsSelected)
                    {
                        settingsSelected();
                    }
                    else
                    {
                        current.SettingsWithTransition?.Invoke(transition);
                    }
                    return;
                }

                // 判据三（回声）：一次判定，两个出口一起放行。
                // 原来这一问包在 Guard 里、只喂下标那一个出口；三个出口各自问一次
                // 会把同一份登记消费两遍（第二遍已经没了 → 当成用户输入）。
                if (SelectionEcho.Consume(control, index))
                {
                    return;
                }

                current.Selection?.Invoke(index);

                // 身份的两条通道<b>二选一</b>，公开那条优先（官方 :230-232）。
                // 这不是风格问题，是 WithNavigation 的工作方式：那条 fluent 把自己的
                // internal 通道接上、同时把公开的 OnSelectedTagChanged <b>显式写成 null</b>
                // （官方 ElementExtensions.cs:2060-2071 明写这一手），于是作者事后自己
                // 补一条公开回调就会盖掉自动导航——"观察选中"与"接管导航"打得起架时，
                // 赢的必须是作者。若这里改成两条都调，作者一观察就把自动导航弄丢了。
                if (current.SelectionTag is { } selectedTagChanged)
                {
                    selectedTagChanged(key);
                }
                else
                {
                    current.SelectionTagWithTransition?.Invoke(key, transition);
                }
            });

            // ItemInvoked 与 SelectionChanged 的区别：点已选中项也会触发，
            // 模板用它做"重复点击主页 → 回到主页"，SelectionChanged 不会回调。
            var invokedHandler =
                new Windows.Foundation.TypedEventHandler<
                    MuxControls.NavigationView,
                    MuxControls.NavigationViewItemInvokedEventArgs>((_, args) =>
            {
                // 同一套判据，同一个纯函数，但<b>判据零在这里必须让路</b>：
                // ItemInvoked 回答的是"被点了一下"，不是"选中值变了"。容器为 null 的
                // 两种情形都仍有意义——back 按钮压根没有 item container，Settings 项有容器
                // 但没有我们写入的 Tag。若按"参数里没真东西=取消选中"去判，
                // 这两类点击会被当成取消吞掉（旧代码是把 -1 发给回调的）。
                // 所以这里固定 hasRealItem=true，只用判据一（未就绪）与判据二（重建中）。
                var item = args.InvokedItemContainer as MuxControls.NavigationViewItem;
                var verdict = SelectionGate.Decide(
                    true,
                    ReadyGate.IsReady(control),
                    Rebuilding.TryGetValue(control, out var busy) && busy);

                if (SelectionGate.Suppress(verdict))
                {
                    ReadyStats.Suppressed++;
                    ReactorLog.Gate(
                        $"NavigationView{CtlId.Tag(control)} Invoked {SelectionGate.Reason(verdict)}，吞一发");
                    return;
                }

                if (!Callbacks.TryGetValue(control, out var current))
                {
                    return;
                }

                // 下标由容器反查——控件 Tag 里装的是身份（data.Tag ?? data.Content），
                // 不再是下标。反查不到就是 -1：设置项，以及任何不是我们造的那条项，
                // 都落到这一档，与旧行为同值。
                var isSettings = args.IsSettingsInvoked;
                var identity = (args.InvokedItem as MuxControls.NavigationViewItem)?.Tag as string
                    ?? item?.Tag as string;

                // 身份通道报的是<b>身份</b>，而设置项报的是 <see cref="NavigationViewElement.SettingsTag"/>
                // 本身（官方 <c>Action&lt;string?&gt;? OnItemInvoked</c> 的契约原话：
                // "Carries the item's tag, or SettingsTag for the settings item"）。
                // 这一点与选中通道<b>恰好相反</b>——那条对设置项报 null，是它一直如此的契约。
                current.Invoked?.Invoke(isSettings ? NavigationViewElement.SettingsTag : identity);
                current.InvokedIndex?.Invoke(isSettings || item is null ? -1 : OrdinalOf(control, item));
            });

            var backHandler =
                new Windows.Foundation.TypedEventHandler<
                    MuxControls.NavigationView,
                    MuxControls.NavigationViewBackRequestedEventArgs>((_, _) =>
            {
                if (Callbacks.TryGetValue(control, out var current))
                {
                    current.Back?.Invoke();
                }
            });

            // 面板开合：监 IsPaneOpen 这条依赖属性，不订阅 PaneOpened / PaneClosed。
            // 机制选择的理由在 <see cref="PaneWatch"/> 的注释里（照官方
            // Element.NavigationView.cs:39-50 抄的），这里只记两条本族的：
            // **不做回声抑制**——官方要的就是这一发回声原样回到 state（它的属性注释原话
            // "Feed the value back into the state that drives IsPaneOpen"），吞掉回声才真坏：
            // state 停在旧值，下一轮 diff 写的是控件已经持有的值，现象就是"点了没反应"
            //（issue #916）。框架自己那次写入也照发（官方同样不抑制），落点见
            // <see cref="NavigationViewElement.OnPaneOpenChanged"/> 的备注。
            // 报的是 control.IsPaneOpen 这个<b>有效值</b>，不是"开/关"两个布尔常量——
            // 监的正是这个 DP，值与控件不可能不一致。
            // 生命周期由外层那条 <c>!Handlers.ContainsKey</c> 守卫管（与本族六个事件同起同落）；
            // 内层这一问是第二道门，与 ExpanderHandler.WatchTokens 同形——重新挂载时
            // 只要有一张表没摘干净，这里就不会叠第二份监视。
            if (!PaneWatch.ContainsKey(control))
            {
                PaneWatch[control] = control.RegisterPropertyChangedCallback(
                    MuxControls.NavigationView.IsPaneOpenProperty,
                    (_, _) =>
                    {
                        if (Callbacks.TryGetValue(control, out var current))
                        {
                            current.PaneOpen?.Invoke(control.IsPaneOpen);
                        }
                    });
            }

            // 报的是 args 里那个<b>新形态</b>，不回头读 control.DisplayMode：
            // 事件抛出时属性已经落定，但读 args 与官方同一条，且少一次"读到一个更新的
            // 中间值"的可能（这条是事件参数驱动的，见 winmd：
            // NavigationViewDisplayModeChangedEventArgs.DisplayMode）。
            var displayModeHandler =
                new Windows.Foundation.TypedEventHandler<
                    MuxControls.NavigationView,
                    MuxControls.NavigationViewDisplayModeChangedEventArgs>((_, args) =>
            {
                if (Callbacks.TryGetValue(control, out var current))
                {
                    current.DisplayMode?.Invoke(args.DisplayMode);
                }
            });

            // 层级项展开/收起：报身份。容器与数据项都试一遍，因为 WinUI 2 这两条
            // 参数各有一份（winmd：ExpandingItem / ExpandingItemContainer，
            // CollapsedItem / CollapsedItemContainer），而我们的项是直接 Add 进去的
            // 控件对象，两个名字指的是同一个东西。
            var expandingHandler =
                new Windows.Foundation.TypedEventHandler<
                    MuxControls.NavigationView,
                    MuxControls.NavigationViewItemExpandingEventArgs>((_, args) =>
            {
                if (Callbacks.TryGetValue(control, out var current))
                {
                    current.Expanding?.Invoke(ItemIdentity(args.ExpandingItem, args.ExpandingItemContainer));
                }
            });

            var collapsedHandler =
                new Windows.Foundation.TypedEventHandler<
                    MuxControls.NavigationView,
                    MuxControls.NavigationViewItemCollapsedEventArgs>((_, args) =>
            {
                if (Callbacks.TryGetValue(control, out var current))
                {
                    current.Collapsed?.Invoke(ItemIdentity(args.CollapsedItem, args.CollapsedItemContainer));
                }
            });

            control.SelectionChanged += selectionHandler;
            control.ItemInvoked += invokedHandler;
            control.BackRequested += backHandler;
            control.DisplayModeChanged += displayModeHandler;
            control.Expanding += expandingHandler;
            control.Collapsed += collapsedHandler;
            Handlers.Set(
                control,
                (selectionHandler,
                 invokedHandler,
                 backHandler,
                 displayModeHandler,
                 expandingHandler,
                 collapsedHandler));
        }

        Callbacks[control] = new NavHooks
        {
            Selection = element.OnSelectedIndexChanged,
            SelectionTag = element.OnSelectedTagChanged,
            SelectionTagWithTransition = element.OnSelectedTagChangedWithTransition,
            Settings = element.OnSettingsSelected,
            SettingsWithTransition = element.OnSettingsSelectedWithTransition,
            Invoked = element.OnItemInvoked,
            InvokedIndex = element.OnItemInvokedIndex,
            Back = element.OnBackRequested,
            PaneOpen = element.OnPaneOpenChanged,
            DisplayMode = element.OnDisplayModeChanged,
            Expanding = element.OnItemExpanding,
            Collapsed = element.OnItemCollapsed,
        };
    }

    /// <summary>
    /// 从一条层级项的事件参数里取<b>身份</b>（<c>data.Tag ?? data.Content</c> 那一条）。
    /// </summary>
    /// <remarks>
    /// 取不到就是 <c>null</c>：分区标题（<c>NavigationViewItemHeader</c>）压根没有
    /// <c>Tag</c>，野项（不是我们造的那条）也一样。这一族没有"设置项"那一档——
    /// 设置项不是层级项，展不开。
    /// </remarks>
    private static string? ItemIdentity(object? item, MuxControls.NavigationViewItemBase? container)
    {
        var tag = (item as MuxControls.NavigationViewItem)?.Tag as string;
        return tag ?? (container as MuxControls.NavigationViewItem)?.Tag as string;
    }
}