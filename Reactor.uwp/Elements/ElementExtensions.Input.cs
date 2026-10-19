using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Reactor.Core;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

namespace Microsoft.UI.Reactor;

/// <summary>
/// 键盘可达性 / 无障碍 / 投影 相关的链式修饰符。
/// </summary>
/// <remarks>
/// 这一段对应 XAML 里<b>每个元素都能写</b>的那批属性：<c>TabIndex</c>、
/// <c>KeyboardAccelerators</c>、<c>KeyDown</c>、<c>ContextFlyout</c>、
/// <c>AccessKey</c>、<c>AutomationProperties.*</c>、<c>UIElement.Shadow</c>、
/// 附加属性 <c>ElementSoundMode</c>。
/// 之前这套 API 只有 <c>AutomationName</c> / <c>AutomationId</c>，其余全是空的——
/// 于是"控件是真的，但键盘走不通、读屏读不出"。
/// <para>
/// 全部是<b>同名映射</b>：没有一个是自己监听按键再手动派发的替代实现。
/// </para>
/// </remarks>
public static partial class ElementExtensions
{
    // ── Tab 顺序与焦点 ──────────────────────────────────────────

    /// <summary>Tab 顺序（<c>TabIndex</c>）。只在 <c>Control</c> 上生效。</summary>
    public static T TabIndex<T>(this T el, int index) where T : Element =>
        Set(el, m => m with { TabIndex = index });

    /// <summary>是否参与 Tab 导航（<c>IsTabStop</c>）。只在 <c>Control</c> 上生效。</summary>
    public static T IsTabStop<T>(this T el, bool enabled = true) where T : Element =>
        Set(el, m => m with { IsTabStop = enabled });

    /// <summary>指针交互时自动取焦点（<c>AllowFocusOnInteraction</c>）。</summary>
    public static T AllowFocusOnInteraction<T>(this T el, bool enabled = true) where T : Element =>
        Set(el, m => m with { AllowFocusOnInteraction = enabled });

    /// <summary>
    /// 挂载并完成首次 <c>Loaded</c> 后请求一次焦点（<c>Focus(FocusState.Programmatic)</c>）。
    /// </summary>
    public static T FocusOnMount<T>(this T el, bool enabled = true) where T : Element =>
        Set(el, m => m with { FocusOnMount = enabled });

    /// <summary>
    /// 焦点令牌：<b>值变了就请求一次焦点</b>。想"再聚焦一次"就换一个值（通常是 +1）。
    /// </summary>
    /// <remarks>
    /// 对应的是代码后置里那句 <c>control.Focus(FocusState.Programmatic)</c>，
    /// 没有 XAML 属性可搬（<c>Focus</c> 是方法）。典型用法是 Ctrl+F 聚焦搜索框：
    /// 快捷键回调里把 state 里的令牌 +1，下一次渲染就把焦点送过去，
    /// 而后续每一帧因为令牌没变都不会再抢。
    /// </remarks>
    public static T FocusToken<T>(this T el, int token) where T : Element =>
        Set(el, m => m with { FocusToken = token });

    // ── 命令式 ref（spec 027 Tier 5 / spec 033 §3）────────────────
    //
    // 下面两个重载是官方 src/Reactor/Elements/ElementExtensions.cs:3039-3067 的原样搬运，
    // 只有两处平台差异：泛型约束里的 Microsoft.UI.Xaml.FrameworkElement 换成
    // Windows.UI.Xaml.FrameworkElement，以及注释里那条 cref 的命名空间。
    // 放在 Input 这一节是因为它的唯一用途就是把焦点/键送进控件；
    // 真正让 .Ref 生效的是 Internal/Reconciler.cs 里那次 SetCurrent 接线。

    /// <summary>
    /// Binds this element to an imperative <see cref="Microsoft.UI.Reactor.Input.ElementRef"/>.
    /// Obtain the ref from <c>ctx.UseElementFocus()</c> (or construct one manually) and use
    /// <see cref="Microsoft.UI.Reactor.Input.FocusManager.Focus"/> to imperatively focus the
    /// referenced element after mount.
    /// </summary>
    /// <example>
    /// var (inputRef, requestFocus) = ctx.UseElementFocus();
    /// return TextBox(value, setValue).Ref(inputRef);
    /// </example>
    public static T Ref<T>(this T el, Microsoft.UI.Reactor.Input.ElementRef target) where T : Element =>
        Modify(el, new ElementModifiers { Ref = target });

    /// <summary>
    /// Strongly-typed overload of <see cref="Ref{T}(T, Microsoft.UI.Reactor.Input.ElementRef)"/>.
    /// Accepts a typed <see cref="Microsoft.UI.Reactor.Input.ElementRef{TElement}"/> and forwards
    /// to the untyped form via the implicit conversion.
    /// </summary>
    /// <remarks>
    /// Spec 033 §3. Behaviorally identical to passing the inner untyped ref; the typed
    /// overload exists so callers see the typed surface in IntelliSense and so the
    /// reconciler's DEBUG mismatch-assert can fire on a wrong-type binding.
    /// </remarks>
    public static T Ref<T, TElement>(this T el, Microsoft.UI.Reactor.Input.ElementRef<TElement> target)
        where T : Element
        where TElement : Windows.UI.Xaml.FrameworkElement =>
        Modify(el, new ElementModifiers { Ref = target });

    /// <summary>访问键（<c>AccessKey</c>，Alt+字符）。</summary>
    public static T AccessKey<T>(this T el, string key) where T : Element =>
        Set(el, m => m with { AccessKey = key });

    // ── 键盘快捷键 ──────────────────────────────────────────────

    /// <summary>加一个键盘快捷键（<c>&lt;KeyboardAccelerator/&gt;</c>）。可链式叠加。</summary>
    public static T KeyboardAccelerator<T>(
        this T el,
        VirtualKey key,
        VirtualKeyModifiers modifiers = VirtualKeyModifiers.None,
        Action? onInvoked = null,
        bool isEnabled = true) where T : Element =>
        Set(el, m => m with
        {
            KeyboardAccelerators = (m.KeyboardAccelerators ?? Array.Empty<KeyboardAcceleratorSpec>())
                .Append(new KeyboardAcceleratorSpec(key, modifiers, onInvoked, isEnabled))
                .ToArray(),
        });

    /// <summary>一次性设置整组快捷键（覆盖之前声明的）。</summary>
    public static T KeyboardAccelerators<T>(
        this T el, params KeyboardAcceleratorSpec[] accelerators) where T : Element =>
        Set(el, m => m with { KeyboardAccelerators = accelerators });

    /// <summary>Ctrl+S 这类助记：默认带 Control 修饰键。</summary>
    public static T CtrlShortcut<T>(this T el, VirtualKey key, Action? onInvoked = null)
        where T : Element =>
        el.KeyboardAccelerator(key, VirtualKeyModifiers.Control, onInvoked);

    /// <summary>按键按下（<c>KeyDown</c>）。</summary>
    public static T OnKeyDown<T>(this T el, Action<KeyRoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnKeyDown = handler });

    /// <summary>按键抬起（<c>KeyUp</c>）。</summary>
    public static T OnKeyUp<T>(this T el, Action<KeyRoutedEventArgs> handler) where T : Element =>
        Set(el, m => m with { OnKeyUp = handler });

    // ── 右键浮出层 ──────────────────────────────────────────────

    /// <summary>
    /// 右键 / 长按弹出的浮出层（<c>ContextFlyout</c>），一般传 <c>MenuFlyout</c>。
    /// </summary>
    /// <remarks>
    /// 传进来的 <see cref="FlyoutBase"/> 实例要<b>稳定</b>（用字段或 state 存），
    /// 每轮重渲染都 new 一个的话，引用比对判"变了"就会反复重挂。
    /// </remarks>
    public static T ContextFlyout<T>(this T el, FlyoutBase flyout) where T : Element =>
        Set(el, m => m with { ContextFlyout = flyout });

    /// <summary>
    /// 右键 / 长按弹出的浮出层，<b>声明式</b>写法（对应 XAML 里
    /// <c>&lt;UIElement.ContextFlyout&gt;&lt;MenuFlyout&gt;…&lt;/MenuFlyout&gt;</c>）。
    /// </summary>
    /// <param name="el">宿主元素。</param>
    /// <param name="flyout">
    /// 浮出层描述：<see cref="MenuFlyoutElement"/>（菜单）或
    /// <see cref="CommandBarFlyoutElement"/>（命令条浮层）。
    /// </param>
    /// <remarks>
    /// 与 <see cref="ContextFlyout"/> 的区别是"浮出层从哪儿来"：后者收一个已经造好的
    /// 原生实例，这里收一份元素描述、由框架物化——于是内容也能跟着 state 走，
    /// 不必自己管实例的生命周期。收哪几种由 <c>FlyoutSlot</c> 决定，
    /// 给了不认识的会留痕并保持原值（不会静默变成"没有右键菜单"）。
    /// </remarks>
    public static T ContextMenu<T>(this T el, Element flyout) where T : Element =>
        Set(el, m => m with { ContextMenu = flyout });

    /// <summary>
    /// 官方名 <c>.WithContextFlyout(...)</c>（<c>ElementExtensions.cs:588</c>）：
    /// 声明式右键浮出层，收一份<b>元素描述</b>（<c>MenuFlyout(...)</c> /
    /// <c>CommandBarFlyout(...)</c>），由框架物化成原生 <c>FlyoutBase</c>。
    /// </summary>
    /// <remarks>
    /// <b>与 <see cref="ContextMenu"/> 是同一条槽的别名</b>，不是第二条通路：
    /// 两边都写 <c>ElementModifiers.ContextMenu</c>，物化仍走 <c>FlyoutSlot</c> 那一个入口
    /// （收哪几种、给了不认识的怎么留痕，全在那一条里）。
    /// <para>
    /// <b>槽名本身是一处已知偏离</b>：官方那个修饰符字段叫 <c>ContextFlyout</c>
    /// （<c>Core/Element.cs:2146</c>，类型同样是 <c>Element?</c>），我们叫 <c>ContextMenu</c>。
    /// 这一批只对齐<b>调用面</b>的名字，没动槽名——改槽名会连带动到 applier、
    /// <c>FlyoutContent</c> 与既有哨兵，且会打断我们自己已发布的写法，
    /// 所以留作单独一批，记在 <c>docs/official-parity.md</c> 的残差里。
    /// </para>
    /// </remarks>
    public static T WithContextFlyout<T>(this T el, Element contextFlyout) where T : Element =>
        ContextMenu(el, contextFlyout);

    /// <summary>
    /// 选中文本时弹出的浮出层，<b>声明式</b>写法（对应 XAML 里
    /// <c>&lt;TextBox.SelectionFlyout&gt;&lt;TextCommandBarFlyout/&gt;</c>）。
    /// </summary>
    /// <param name="el">宿主元素。</param>
    /// <param name="flyout">
    /// 浮出层描述，一般给 <see cref="TextCommandBarFlyoutElement"/>
    /// （其余几种也能挂，收哪几种由 <c>FlyoutSlot</c> 决定）。
    /// </param>
    /// <remarks>
    /// <b>只有文本控件认这个槽位</b>：<c>SelectionFlyout</c> 是官方给"能选文本的
    /// 控件"单独留的属性，不在 <c>UIElement</c> 上——给别的控件写会留一条痕并忽略
    /// （与 <c>TabIndex</c> 在非 <c>Control</c> 上的处理同一条规矩）。
    /// </remarks>
    public static T SelectionFlyout<T>(this T el, Element flyout) where T : Element =>
        Set(el, m => m with { SelectionFlyout = flyout });

    // ── AutomationProperties ────────────────────────────────────

    /// <summary><c>AutomationProperties.HelpText</c>：读屏补充描述。</summary>
    public static T AutomationHelpText<T>(this T el, string text) where T : Element =>
        Set(el, m => m with { AutomationHelpText = text });

    /// <summary><c>AutomationProperties.FullDescription</c>：完整描述。</summary>
    public static T AutomationFullDescription<T>(this T el, string text) where T : Element =>
        Set(el, m => m with { AutomationFullDescription = text });

    /// <summary><c>AutomationProperties.ItemStatus</c>：如"已下载"。</summary>
    public static T AutomationItemStatus<T>(this T el, string status) where T : Element =>
        Set(el, m => m with { AutomationItemStatus = status });

    /// <summary><c>AutomationProperties.ItemType</c>：如"邮件"。</summary>
    public static T AutomationItemType<T>(this T el, string type) where T : Element =>
        Set(el, m => m with { AutomationItemType = type });

    /// <summary><c>AutomationProperties.Level</c>：层级，1 起。</summary>
    public static T AutomationLevel<T>(this T el, int level) where T : Element =>
        Set(el, m => m with { AutomationLevel = level });

    /// <summary>
    /// <c>AutomationProperties.HeadingLevel</c>（Level1–Level9）：读屏按标题导航，
    /// 等价 HTML 的 h1–h6。官方示例 <c>TextBlock("Settings").HeadingLevel(AutomationHeadingLevel.Level1)</c>
    /// （ElementExtensions.cs:2937）写法一致。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="AutomationLevel"/> 不是一回事：那条写的是通用层级整数 <c>Level</c>，
    /// 这条才是 landmark 级别；官方两条都有，两条也都只有一处消费点。
    /// </remarks>
    public static T HeadingLevel<T>(this T el, AutomationHeadingLevel level) where T : Element =>
        Set(el, m => m with { HeadingLevel = level });

    /// <summary>
    /// <c>AutomationProperties.LandmarkType</c>：地标区域（Main / Navigation / Search / Form / Custom）。
    /// 官方示例 <c>.Landmark(AutomationLandmarkType.Main)</c>（ElementExtensions.cs:3091），
    /// 名字与参数名照抄，调用点可以原样迁移。
    /// </summary>
    /// <remarks>
    /// 一条<b>整页只要一个</b> <c>Main</c>：官方 <c>Core/AccessibilityScanner.cs:467</c>
    /// 把"页面上没有任何 <c>.Landmark(AutomationLandmarkType.Main)</c>"本身当一条
    /// 无障碍告警报（"screen readers cannot identify the main content region"）。
    /// </remarks>
    public static T Landmark<T>(this T el, AutomationLandmarkType type) where T : Element =>
        Set(el, m => m with { AutomationLandmarkType = type });

    /// <summary>
    /// <c>AutomationProperties.PositionInSet</c> / <c>SizeOfSet</c>：集合内位置与总数，1 起。
    /// </summary>
    public static T AutomationSetPosition<T>(this T el, int positionInSet, int sizeOfSet)
        where T : Element =>
        Set(el, m => m with
        {
            AutomationPositionInSet = positionInSet,
            AutomationSizeOfSet = sizeOfSet,
        });

    /// <summary><c>AutomationProperties.LiveSetting</c>：实时区域策略。</summary>
    public static T AutomationLiveSetting<T>(this T el, AutomationLiveSetting setting)
        where T : Element =>
        Set(el, m => m with { AutomationLiveSetting = setting });

    /// <summary>
    /// 官方名 <c>.LiveRegion(...)</c>（<c>ElementExtensions.cs:3122</c>）：
    /// <c>AutomationProperties.LiveSetting</c> 的链式写法，默认 <see cref="AutomationLiveSetting.Polite"/>。
    /// 例：<c>TextBlock(statusMessage).LiveRegion()</c>。
    /// </summary>
    /// <remarks>
    /// <b>与 <see cref="AutomationLiveSetting{T}"/> 是同一条槽的别名</b>，不是第二个字段：
    /// 这里只做<b>改名 + 补官方那个默认值</b>（我们那条必须显式给值，官那条可以不给），
    /// 于是"两条写法同行为"是结构性的。官方没有 <c>AutomationLiveSetting(...)</c> 这个名字，
    /// 它是我们的既有写法，留着不改（改名会打断已在用的语料）。
    /// <para>
    /// <b>下面那个默认值必须写全限定名</b>——这是本文件现撞的一次 CS0119：
    /// 在这个类的作用域里 <c>AutomationLiveSetting</c> 先绑到<b>同名的那条扩展方法</b>，
    /// 于是 <c>AutomationLiveSetting.Polite</c> 报"是一个方法，这在给定的上下文中无效"。
    /// 官方那条签名（<c>… .Peers.AutomationLiveSetting.Polite</c>）同样把类型名写全，
    /// 大概也是被同一件事绊的。
    /// </para>
    /// </remarks>
    public static T LiveRegion<T>(this T el,
        Windows.UI.Xaml.Automation.Peers.AutomationLiveSetting mode =
            Windows.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite)
        where T : Element =>
        AutomationLiveSetting(el, mode);

    /// <summary>
    /// <c>AutomationProperties.AccessibilityView</c>：纯装饰元素应设
    /// <see cref="AccessibilityView.Raw"/>，从读屏视图里去掉。
    /// </summary>
    public static T AutomationAccessibilityView<T>(this T el, AccessibilityView view)
        where T : Element =>
        Set(el, m => m with { AutomationAccessibilityView = view });

    /// <summary>
    /// 把这个元素从读屏视图里整个藏掉（装饰性图标常用）。
    /// 官方 <c>.AccessibilityHidden()</c>（<c>ElementExtensions.cs:3102-3107</c>）明写
    /// 它是 <c>.AccessibilityView(AccessibilityView.Raw)</c> 的<b>简写</b>，
    /// 例子里给的正是本次补的独立图标：<c>Icon(decorativeGlyph).AccessibilityHidden()</c>。
    /// </summary>
    /// <remarks>
    /// <b>这里也只做简写，不加新的修饰符字段</b>：直接落回
    /// <see cref="AutomationAccessibilityView{T}"/> 那个已存在的槽，
    /// 于是"两条写法必须同行为"这句是<b>结构性</b>的，不靠两处实现各自记得改。
    /// 反过来，若哪天给它单开一个 bool 字段，就要面对"同时给了
    /// <c>.AccessibilityView(Control)</c> 和 <c>.AccessibilityHidden()</c>"这种冲突——
    /// 官方没有那个字段，所以也没有那个冲突。
    /// </remarks>
    public static T AccessibilityHidden<T>(this T el)
        where T : Element =>
        AutomationAccessibilityView(el, Windows.UI.Xaml.Automation.Peers.AccessibilityView.Raw);

    /// <summary>
    /// <c>AutomationProperties.AcceleratorKey</c>：<b>只告知</b>读屏快捷键文本，
    /// 不注册快捷键（注册用 <see cref="KeyboardAccelerator{T}"/>）。
    /// </summary>
    public static T AutomationAcceleratorKey<T>(this T el, string key) where T : Element =>
        Set(el, m => m with { AutomationAcceleratorKey = key });

    /// <summary>
    /// <c>AutomationProperties.IsRequiredForForm</c>：读屏补一句"必填"。
    /// 官方那条 fluent 就叫 <c>.Required()</c>（ElementExtensions.cs:3114-3115），
    /// 名字与默认值照抄，调用点可以原样迁移。
    /// </summary>
    public static T Required<T>(this T el, bool required = true) where T : Element =>
        Set(el, m => m with { IsRequiredForForm = required });

    /// <summary>
    /// <c>AutomationProperties.LabeledBy</c>：按 <c>AutomationId</c> 给这个元素指一个标签元素
    /// （官方 ElementExtensions.cs:3151）。目标此刻还不在可视树里就先记一笔，
    /// 等它 <c>Loaded</c> 再解析（写入侧见 <c>Internal/Reconciler.cs</c> 的
    /// <c>ApplyLabeledBy</c>，那条"过期请求作废"的闸门是官方 issue #986）。
    /// </summary>
    public static T LabeledBy<T>(this T el, string labelAutomationId) where T : Element =>
        Set(el, m => m with { LabeledBy = labelAutomationId });

    /// <summary>
    /// <c>AutomationProperties.LabeledBy</c> 的引用式写法：直接给一个
    /// <c>ElementRef</c>，目标挂载与卸载都会自动带着这条关系走
    /// （官方 ElementExtensions.cs:3157-3160，走引用边机械）。
    /// </summary>
    public static T LabeledBy<T>(
        this T el,
        Microsoft.UI.Reactor.Input.ElementRef target) where T : Element =>
        Set(el, m => m with { LabeledByRef = target });

    /// <summary>
    /// <c>AutomationProperties.DescribedBy</c>：描述者集合
    /// （官方 ElementExtensions.cs:3162-3165，<c>params ElementRef[]</c>）。
    /// </summary>
    public static T DescribedBy<T>(
        this T el,
        params Microsoft.UI.Reactor.Input.ElementRef[] targets) where T : Element =>
        Set(el, m => m with { DescribedByRefs = targets });

    /// <summary><c>AutomationProperties.FlowsTo</c>：阅读流向的下一个元素集合（官方 :3167-3170）。</summary>
    public static T FlowsTo<T>(
        this T el,
        params Microsoft.UI.Reactor.Input.ElementRef[] targets) where T : Element =>
        Set(el, m => m with { FlowsToRefs = targets });

    /// <summary><c>AutomationProperties.FlowsFrom</c>：阅读方向的上一个元素集合（官方 :3172-3175）。</summary>
    public static T FlowsFrom<T>(
        this T el,
        params Microsoft.UI.Reactor.Input.ElementRef[] targets) where T : Element =>
        Set(el, m => m with { FlowsFromRefs = targets });

    /// <summary>
    /// <c>UIElement.TabFocusNavigation</c>：Tab 在这个容器里怎么走
    /// （Local 只在容器内循环 / Once 进来一次就离开 / Cycle 永远循环）。
    /// 官方那条 fluent 叫 <c>.TabNavigation(mode)</c>（ElementExtensions.cs:3182-3183）。
    /// </summary>
    public static T TabNavigation<T>(this T el, KeyboardNavigationMode mode) where T : Element =>
        Set(el, m => m with { TabFocusNavigation = mode });

    // ── 本地化 ──────────────────────────────────────────────────

    /// <summary>
    /// 本地化标识（XAML 的 <c>x:Uid</c>）。挂载时按 <c>Uid.Property</c> 从
    /// <c>Resources.resw</c> 取值并套到控件上。
    /// </summary>
    /// <remarks>
    /// resw 里写 <c>&lt;data name="Greeting.Text"&gt;</c>，这里声明
    /// <c>TextBlock("").Uid("Greeting")</c> 即可——不存在的键不会有任何动作。
    /// 注意：<c>x:Uid</c> 会<b>覆盖</b>你在代码里写的同属性值（与 XAML 行为一致，
    /// 编译器生成的赋值在初始化末尾）。
    /// </remarks>
    public static T Uid<T>(this T el, string uid) where T : Element =>
        Set(el, m => m with { Uid = uid });

    // ── 投影与控件级声音 ────────────────────────────────────────

    /// <summary>
    /// <c>UIElement.Shadow</c>：投影。传 <c>new ThemeShadow()</c> 拿 WinUI 2 的主题投影。
    /// </summary>
    /// <remarks>
    /// 投影要<b>有人接收</b>才看得见：要么把背景元素加进
    /// <c>ThemeShadow.Receivers</c>，要么让元素抬到 Z 轴（<c>Translation</c>）
    /// 或留出间距。实例请保持稳定（字段 / state），每轮 new 会反复重挂。
    /// </remarks>
    public static T Shadow<T>(this T el, Shadow shadow) where T : Element =>
        Set(el, m => m with { Shadow = shadow });

    /// <summary>
    /// 控件级声音策略（附加属性 <c>ElementSoundMode</c>），覆盖全局
    /// <c>ElementSoundPlayer.State</c>。
    /// </summary>
    public static T ElementSoundMode<T>(this T el, ElementSoundMode mode) where T : Element =>
        Set(el, m => m with { ElementSoundMode = mode });
}
