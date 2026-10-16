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
    /// <c>AutomationProperties.AccessibilityView</c>：纯装饰元素应设
    /// <see cref="AccessibilityView.Raw"/>，从读屏视图里去掉。
    /// </summary>
    public static T AutomationAccessibilityView<T>(this T el, AccessibilityView view)
        where T : Element =>
        Set(el, m => m with { AutomationAccessibilityView = view });

    /// <summary>
    /// <c>AutomationProperties.AcceleratorKey</c>：<b>只告知</b>读屏快捷键文本，
    /// 不注册快捷键（注册用 <see cref="KeyboardAccelerator{T}"/>）。
    /// </summary>
    public static T AutomationAcceleratorKey<T>(this T el, string key) where T : Element =>
        Set(el, m => m with { AutomationAcceleratorKey = key });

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
