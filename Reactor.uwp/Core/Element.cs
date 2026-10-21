using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Windows.System;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

namespace Microsoft.UI.Reactor.Core;

/// <summary>
/// UI 节点的轻量、不可变描述（虚拟元素）。
/// Element 只持有描述数据，永远不直接接触真实控件；
/// 真实控件的创建与更新由 Reconciler 负责。
/// </summary>
public abstract record Element
{
    /// <summary>跨重渲染保持节点身份的可选键（类似 React 的 key）。</summary>
    public string? Key { get; init; }

    /// <summary>布局/外观修饰（边距、尺寸、对齐等），由链式扩展方法填充。</summary>
    public ElementModifiers? Modifiers { get; init; }

    /// <summary>
    /// 逐控件资源覆盖（WinUI 的 lightweight styling）。非 null 时，协调器把这批键值
    /// 注入该控件自己的 <c>FrameworkElement.Resources</c>，让控件的视觉状态管理器
    /// 直接吃到新值——不替换模板，hover/pressed/disabled 三态一起跟着走。
    /// 由链式扩展 <c>.Resources(r => r.Set("ButtonBackground", "#0078D4"))</c> 写入。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>为什么这一条在 <see cref="Element"/> 上，不在 <see cref="ElementModifiers"/> 上。</b>
    /// 官方也把它放在记录级（<c>Core/Element.cs:316</c>，fluent 写的是
    /// <c>el with { ResourceOverrides = builder.Build() }</c>，<c>Elements/ElementExtensions.cs:1432</c>），
    /// 语义原因很实在：Modifiers 的每一条都是"往控件某个属性上写一个值"，
    /// 而这一族是"往控件的资源字典里注入一批键"——生命周期不同（要撤时得知道哪些键
    /// 是我们写进去的，见 <c>Internal/ResourceOverridesApplier</c>），
    /// 叠放语义也不同（<see cref="ElementModifiers.Merge"/> 是后写覆盖，
    /// 资源覆盖却是同一份字典里逐键覆盖 + 撤键）。放在 Modifiers 里会跟着
    /// <c>Merge</c> 串一条不属于它的规则。
    /// </para>
    /// <para>
    /// <b>官方那一层的形状差。</b>官方这个槽只是入口，实体装在
    /// <c>ElementExtras</c> 这个"行为类附加项"桶里（同桶还有 ThemeBindings / Attached /
    /// ContextValues 等 14 条，为的是两者都空时整桶为 null、快路可以一次判掉）。
    /// 本库没有那个桶——所有附加项都摊在记录上，所以这里就是一个直接的
    /// <c>init</c> 属性。<b>这一处不改变可观察行为</b>：写入口、读出口、相等语义都一致。
    /// </para>
    /// <para>
    /// <b>相等语义（官方 issue #675 的那一笔）。</b>它是记录属性，所以每一条元素记录
    /// 自动生成的值相等都会把它比进去；比的是
    /// <see cref="Microsoft.UI.Reactor.Elements.ResourceOverrides"/> 自己定义的
    /// 结构化相等（Literals 按值、ThemeRefs 按 ResourceKey），不是字典引用。
    /// 于是"改了一条覆盖 / 把整条 <c>.Resources()</c> 撤掉"必然让新旧记录不等，
    /// 元素被赶进 <c>Patch</c>——那条路上有拆键与重注入；反过来内容没变时判等，
    /// 虚拟化容器就跳过这一趟。<c>Handlers.Virtual.cs:348</c> 与
    /// <c>Handlers.Template.cs:921</c> 就是靠这条性质干活的两个调用点。
    /// </para>
    /// </remarks>
    public Microsoft.UI.Reactor.Elements.ResourceOverrides? ResourceOverrides { get; init; }

    /// <summary>
    /// 字符串可直接当元素用（等价于 <c>Factories.TextBlock(text)</c>）。
    /// 对齐官方 Reactor 的语法糖：<c>VStack("标题", Button("确定"))</c>。
    /// </summary>
    public static implicit operator Element(string text) =>
        Microsoft.UI.Reactor.Factories.TextBlock(text);
}

/// <summary>
/// 修饰数据。修饰符扩展方法通过 record 的 <c>with</c> 拷贝写入，
/// 在 mount/update 时才应用到真实控件上。
/// </summary>
/// <remarks>对齐官方 Microsoft.UI.Reactor：非 sealed，并提供 Merge 以便修饰符叠加。</remarks>
public record ElementModifiers
{
    public Thickness? Margin { get; init; }
    public Thickness? Padding { get; init; }
    public double? Width { get; init; }
    public double? Height { get; init; }
    public double? MinWidth { get; init; }
    public double? MinHeight { get; init; }
    public double? MaxWidth { get; init; }
    public double? MaxHeight { get; init; }

    public HorizontalAlignment? HorizontalAlignment { get; init; }
    public VerticalAlignment? VerticalAlignment { get; init; }
    public HorizontalAlignment? HorizontalContentAlignment { get; init; }
    public VerticalAlignment? VerticalContentAlignment { get; init; }
    public double? FontSize { get; init; }
    public Brush? Foreground { get; init; }
    public Color? ForegroundColor { get; init; }
    public Brush? Background { get; init; }
    public Color? BackgroundColor { get; init; }
    public Brush? BorderBrush { get; init; }
    public Thickness? BorderThickness { get; init; }

    /// <summary>
    /// 圆角半径（XAML 的 <c>CornerRadius</c>）。
    /// </summary>
    /// <remarks>
    /// 官方在 ElementExtensions 提供 <c>CornerRadius&lt;T&gt;(this T el, double radius)</c>
    /// 一族重载（src/Reactor/Elements/ElementExtensions.cs:1346）。UWP/WinUI 2 上
    /// 仅 <see cref="Windows.UI.Xaml.Controls.Control"/> 与 <see cref="Windows.UI.Xaml.Controls.Border"/>
    /// 真有这个属性，<see cref="Windows.UI.Xaml.Controls.Panel"/>（Grid / StackPanel / RelativePanel）
    /// 没有——调用点能编过，但 StackPanel 这一档是静默不生效（行为层偏离，已记入 official-parity.md）。
    /// </remarks>
    public CornerRadius? CornerRadius { get; init; }
    public double? Opacity { get; init; }
    public bool? IsVisible { get; init; }
    public bool? IsEnabled { get; init; }
    public string? AutomationName { get; init; }
    public string? AutomationId { get; init; }
    public string? ToolTip { get; init; }

    /// <summary>
    /// 提示气泡的<b>内容</b>（对应 <c>ToolTipService.ToolTip</c> 属性元素语法那一档）。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="ToolTip"/>（字符串）是官方 XAML 的两种写法，不是两个旋钮：
    /// 一个走特性语法 <c>ToolTipService.ToolTip="文本"</c>，一个走属性元素语法
    /// <c>&lt;ToolTipService.ToolTip&gt;…子树…&lt;/ToolTipService.ToolTip&gt;</c>。
    /// 两个都给了以<b>这一条</b>为准（它表达力更强）。详见
    /// <see cref="ToolTipElement"/> 的说明。
    /// </remarks>
    public Element? ToolTipContent { get; init; }

    public BackdropKind? Backdrop { get; init; }

    /// <summary>
    /// 本地化标识，对应 XAML 的 <c>x:Uid</c>：挂载时按 <c>Uid.Property</c>
    /// 查资源文件（<c>Strings/&lt;语言&gt;/Resources.resw</c>）并套到控件上。
    /// </summary>
    /// <remarks>
    /// <c>x:Uid</c> 是<b>编译期</b>指令（XAML 编译器生成
    /// <c>ResourceLoader.GetString("Uid/Text")</c> 的赋值代码），运行时没有
    /// <c>Uid</c> 属性可查，所以纯代码建控件必须自己补这一步——见
    /// <c>Internal/Localization.cs</c> 的说明。
    /// </remarks>
    public string? Uid { get; init; }

    /// <summary>
    /// 投影（XAML 的 <c>UIElement.Shadow</c>）。传 <c>ThemeShadow</c> 拿到
    /// WinUI 2 的主题投影；注意投影要<b>有人接收</b>（把内容放进
    /// <c>ThemeShadow.Receivers</c> 或让元素抬到 Z 轴上），否则看不出效果。
    /// </summary>
    public Shadow? Shadow { get; init; }

    /// <summary>
    /// 该控件的控件级声音策略（XAML 的附加属性 <c>ElementSoundMode</c>）。
    /// 全局开关是 <see cref="Windows.UI.Xaml.ElementSoundPlayer.State"/>，
    /// 这里是<b>单个控件</b>的覆盖：例如某个按钮设
    /// <see cref="Windows.UI.Xaml.ElementSoundMode.Off"/> 就只有它不响。
    /// </summary>
    public ElementSoundMode? ElementSoundMode { get; init; }

    // ── 键盘可达性 ──────────────────────────────────────────────
    //
    // 这一段以前是空的：TabIndex / KeyboardAccelerator / KeyDown / ContextFlyout /
    // AccessKey 一个都没暴露，于是"声明式做出来的 UI 键盘走不通、读屏读不出"——
    // 控件是真的（Windows.UI.Xaml.*），但 XAML 里最基础的那批可达性属性在这套
    // API 上没有对应物。补齐原则是<b>照搬 XAML 的同名属性</b>，不做"等价替代"。

    /// <summary>Tab 顺序（XAML 的 <c>TabIndex</c>）。只在 <c>Control</c> 上有。</summary>
    public int? TabIndex { get; init; }

    /// <summary>是否参与 Tab 导航（XAML 的 <c>IsTabStop</c>）。只在 <c>Control</c> 上有。</summary>
    public bool? IsTabStop { get; init; }

    /// <summary>
    /// 指针交互时是否自动取焦点（XAML 的 <c>AllowFocusOnInteraction</c>）。
    /// 文本框一类控件默认 true，按钮一类默认 false。只在 <c>Control</c> 上有。
    /// </summary>
    public bool? AllowFocusOnInteraction { get; init; }

    /// <summary>
    /// 控件挂载并完成首次 <c>Loaded</c> 之后请求一次焦点。
    /// </summary>
    /// <remarks>
    /// <b>为什么不是挂载时立刻 Focus。</b><c>Focus</c> 要求控件已在可视树里并已
    /// 完成布局；在 mount 阶段调必然返回 false（控件还没挂上去）。所以这里挂在
    /// <c>Loaded</c> 上、只触发一次。等价于 XAML 里在 <c>Loaded</c> 处理器里写
    /// <c>control.Focus(FocusState.Programmatic)</c>。
    /// </remarks>
    public bool? FocusOnMount { get; init; }

    /// <summary>
    /// 焦点令牌：<b>它变了就请求一次焦点</b>（同样走
    /// <c>control.Focus(FocusState.Programmatic)</c>）。
    /// </summary>
    /// <remarks>
    /// <b>为什么需要一个"令牌"而不是一个命令。</b>焦点是控件的<b>状态</b>，不是属性：
    /// XAML 里没有 <c>IsFocused</c> 可写（<c>Focus()</c> 是方法，且返回值取决于
    /// 那一刻控件在不在树里、可见不可见）。声明式描述里能给的只有"我希望此刻
    /// 它在焦点上"，而这个希望每帧都在——如果建成"每帧调一次 Focus"，
    /// 用户点走焦点后下一次重渲染又会被抢回来。
    /// <para>
    /// 所以这里把它做成<b>边沿触发</b>：只有当令牌与上一次处理过的不同时才请求一次。
    /// 想要"再聚焦一次"就把令牌 +1。等价的 XAML 写法是代码后置里那个
    /// <c>searchBox.Focus(FocusState.Programmatic)</c>（WinUI 3 Gallery 的 Ctrl+F
    /// 正是这么做的），这里只是把"什么时候调"搬到声明式这边。
    /// </para>
    /// </remarks>
    public int? FocusToken { get; init; }

    /// <summary>
    /// Imperative ref slot (spec 027 Tier 5). The reconciler writes the mounted
    /// <see cref="FrameworkElement"/> into <see cref="Microsoft.UI.Reactor.Input.ElementRef._current"/>
    /// so <c>FocusManager.Focus(ref)</c> (and future ref-based imperative APIs) can target it.
    /// </summary>
    /// <remarks>
    /// 【出处】这一段是官方 <c>src/Reactor/Core/Element.cs:2286-2291</c> 的原样搬运
    /// （那条 cref 里的 <c>Microsoft.UI.Reactor.Input.ElementRef</c> 在我们的库里同命名空间，
    /// 因为 <c>Input/FocusManager.cs</c> 是按官方路径搬的）。
    /// 写在 <see cref="FocusToken"/> 后面是因为两者是同一件事的两面：
    /// <c>FocusToken</c> 是"声明式地要焦点"，<c>Ref</c> 是"拿到控件本体自己决定何时要"。
    /// </remarks>
    public Microsoft.UI.Reactor.Input.ElementRef? Ref { get; init; }

    /// <summary>
    /// 访问键（XAML 的 <c>AccessKey</c>，Alt+字符 触发）。<c>UIElement</c> 上就有。
    /// </summary>
    public string? AccessKey { get; init; }

    /// <summary>
    /// 右键/长按弹出的浮出层（XAML 的 <c>ContextFlyout</c>，通常是 <c>MenuFlyout</c>）。
    /// </summary>
    /// <remarks>
    /// 收的是<b>已经造好的原生实例</b>。要声明式地写一份菜单用
    /// <see cref="ContextMenu"/>——两个槽位互斥，都给了以
    /// <see cref="ContextMenu"/> 为准。
    /// </remarks>
    public FlyoutBase? ContextFlyout { get; init; }

    /// <summary>
    /// 右键/长按弹出的<b>声明式菜单</b>（XAML 的
    /// <c>&lt;UIElement.ContextFlyout&gt;&lt;MenuFlyout&gt;…&lt;/MenuFlyout&gt;</c>）。
    /// </summary>
    /// <remarks>
    /// <c>MenuFlyout</c> 不是 <c>UIElement</c>，走不了协调器，所以这里存的是
    /// <b>元素描述</b>（<c>MenuFlyoutElement</c>），由
    /// <c>Internal/InputApplier</c> 就地物化——与
    /// <c>RichTextBlock</c> / <c>Paragraph</c> / <c>Run</c> 同一条规矩。
    /// </remarks>
    public Element? ContextMenu { get; init; }

    /// <summary>
    /// 选中文本时弹出的<b>声明式浮出层</b>（XAML 的
    /// <c>&lt;TextBox.SelectionFlyout&gt;&lt;TextCommandBarFlyout/&gt;</c>）。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="ContextMenu"/> 是<b>两个不同的槽位</b>：后者是右键 / 长按，
    /// 这里是"选中文字之后"——官方为文本控件专门留的，所以也只有文本控件
    /// （<c>TextBox</c> / <c>RichEditBox</c> / <c>TextBlock</c> / <c>RichTextBlock</c>）
    /// 有这个属性，给别的控件写会留一条痕并被忽略。
    /// <para>
    /// 一般给 <see cref="Microsoft.UI.Reactor.TextCommandBarFlyoutElement"/>：
    /// 剪贴板那几条命令由官方控件自己按选区状态填。
    /// </para>
    /// </remarks>
    public Element? SelectionFlyout { get; init; }

    /// <summary>
    /// 键盘快捷键（XAML 的 <c>&lt;UIElement.KeyboardAccelerators&gt;
    /// &lt;KeyboardAccelerator Key=… Modifiers=…/&gt;</c>）。
    /// </summary>
    /// <remarks>
    /// 声明式描述，由框架建成真的 <see cref="KeyboardAccelerator"/> 并加进控件的
    /// <c>KeyboardAccelerators</c> 集合（不是"自己监听按键然后手动派发"——那属于
    /// 替代实现）。集合按 <c>Key + Modifiers + IsEnabled</c> 做结构比对：
    /// 声明没变就不动它，回调变了只换委托、不重建集合。
    /// </remarks>
    public IReadOnlyList<KeyboardAcceleratorSpec>? KeyboardAccelerators { get; init; }

    /// <summary>按键按下（XAML 的 <c>KeyDown</c> 事件）。</summary>
    public Action<KeyRoutedEventArgs>? OnKeyDown { get; init; }

    /// <summary>按键抬起（XAML 的 <c>KeyUp</c> 事件）。</summary>
    public Action<KeyRoutedEventArgs>? OnKeyUp { get; init; }

    // ── 无障碍 AutomationProperties ─────────────────────────────

    /// <summary>读屏补充描述（<c>AutomationProperties.HelpText</c>）。</summary>
    public string? AutomationHelpText { get; init; }

    /// <summary>完整描述（<c>AutomationProperties.FullDescription</c>）。</summary>
    public string? AutomationFullDescription { get; init; }

    /// <summary>项状态（<c>AutomationProperties.ItemStatus</c>，如"已下载"）。</summary>
    public string? AutomationItemStatus { get; init; }

    /// <summary>项类型（<c>AutomationProperties.ItemType</c>，如"邮件"）。</summary>
    public string? AutomationItemType { get; init; }

    /// <summary>
    /// 层级（<c>AutomationProperties.Level</c>，1 起）。
    /// 这是 UIA 的<b>通用层级整数</b>（官方文档用它举的是"树节点深度"这类例子），
    /// 它<b>不是</b>读屏"按标题跳转"用的那个级别——那条走 <see cref="HeadingLevel"/>，
    /// UWP 另有 <c>AutomationProperties.LandmarkType</c> 走 <see cref="AutomationLandmarkType"/>。
    /// 官方三条都有（<c>Core/Element.cs:2274</c> 的 HeadingLevel、
    /// <c>AccessibilityModifiers</c> 里的 Level 与 LandmarkType，见 <c>:2507-2508</c>），
    /// 设了其中一条不会让另外两条生效。
    /// </summary>
    public int? AutomationLevel { get; init; }

    /// <summary>
    /// 标题级别（<c>AutomationProperties.HeadingLevel</c>，Level1–Level9）。
    /// 与 <see cref="AutomationLevel"/> 是<b>两个不同的东西</b>：前者是读屏"标题导航"
    /// 用的 landmark 级别（HTML 的 h1–h6），后者是通用层级整数。
    /// </summary>
    /// <remarks>
    /// 名字刻意保持官方的 <c>HeadingLevel</c>（不加 <c>Automation</c> 前缀），
    /// 这样 <c>new ElementModifiers { HeadingLevel = … }</c> 这种写法可以原样迁移。
    /// UWP 侧确有这个 API：本机 SDK 元数据
    /// （Windows.Foundation.UniversalApiContract 19.0.0.0，10.0.26100）里
    /// <c>Windows.UI.Xaml.Automation.AutomationProperties</c> 导出
    /// <c>HeadingLevelProperty</c> / <c>GetHeadingLevel</c> / <c>SetHeadingLevel</c>，
    /// 枚举 <c>Windows.UI.Xaml.Automation.Peers.AutomationHeadingLevel</c> 为 None + Level1–9。
    /// 官方口径：<c>src/Reactor/Core/Element.cs:2274</c> 声明、
    /// <c>Core/Reconciler.cs:4512-4515</c> 应用（含"上一轮有、这一轮没有就 ClearValue"）。
    /// </remarks>
    public AutomationHeadingLevel? HeadingLevel { get; init; }

    /// <summary>
    /// 地标区域（<c>AutomationProperties.LandmarkType</c>：Main / Navigation / Search / Form / Custom）。
    /// 读屏靠它认出"主内容区"，等价 HTML5 的 <c>main</c> / <c>nav</c> / <c>search</c> / <c>form</c>。
    /// </summary>
    /// <remarks>
    /// 官方在 <c>Core/Element.cs:2507-2508</c> 的 <c>AccessibilityModifiers</c> 里给这条，
    /// fluent 是 <c>.Landmark(AutomationLandmarkType.Main)</c>
    /// （<c>Elements/ElementExtensions.cs:3091</c>；官方 <c>skills/reactor.api.txt:630</c> 同签名）。
    /// 我们把这些键平铺在 <see cref="ElementModifiers"/> 上（同 <c>Setters</c> 那次的取舍），
    /// 但 fluent 名与参数名照官方，调用点可以原样迁移。
    /// UWP 侧确有这个 API：本机 SDK 元数据（UniversalApiContract 19.0.0.0 / 10.0.26100）里
    /// <c>Windows.UI.Xaml.Automation.AutomationProperties</c> 导出
    /// <c>LandmarkTypeProperty</c> / <c>GetLandmarkType</c> / <c>SetLandmarkType</c>，
    /// 枚举 <c>AutomationLandmarkType</c> = None / Custom / Form / Main / Navigation / Search。
    /// </remarks>
    public AutomationLandmarkType? AutomationLandmarkType { get; init; }

    /// <summary>集合内位置（<c>AutomationProperties.PositionInSet</c>，1 起）。</summary>
    public int? AutomationPositionInSet { get; init; }

    /// <summary>集合总数（<c>AutomationProperties.SizeOfSet</c>）。</summary>
    public int? AutomationSizeOfSet { get; init; }

    /// <summary>实时区域策略（<c>AutomationProperties.LiveSetting</c>）。</summary>
    public AutomationLiveSetting? AutomationLiveSetting { get; init; }

    /// <summary>
    /// 是否对读屏隐藏（<c>AutomationProperties.AccessibilityView</c>）。
    /// 纯装饰性元素应设 <see cref="Peers.AccessibilityView.Raw"/>。
    /// </summary>
    public AccessibilityView? AutomationAccessibilityView { get; init; }

    /// <summary>
    /// 等价 XAML 的 <c>AutomationProperties.AcceleratorKey</c>：只用于<b>告知</b>
    /// 读屏这个控件有哪个快捷键，<b>不会</b>真的注册快捷键（注册用
    /// <see cref="KeyboardAccelerators"/>）。
    /// </summary>
    public string? AutomationAcceleratorKey { get; init; }

    /// <summary>
    /// 表单必填（<c>AutomationProperties.IsRequiredForForm</c>），读屏会补一句"必填"。
    /// 官方那条 fluent 叫 <c>.Required()</c>（<c>Elements/ElementExtensions.cs:3114-3115</c>），
    /// 槽名保持官方的 <c>IsRequiredForForm</c>。
    /// </summary>
    public bool? IsRequiredForForm { get; init; }

    /// <summary>
    /// 给这个元素指一个标签元素，按 <c>AutomationProperties.AutomationId</c> 寻址
    /// （<c>AutomationProperties.LabeledBy</c>）。写入侧由协调器在 mount 时解析：
    /// 可视树里找不到目标就先记一笔，等元素 <c>Loaded</c> 再解析一次
    /// （官方 <c>Core/Reconciler.cs:4853-4892</c>，那条"过期请求必须作废"的闸门是 issue #986）。
    /// </summary>
    public string? LabeledBy { get; init; }

    /// <summary>
    /// <see cref="LabeledBy"/> 的另一条写法：直接给一个 <c>ElementRef</c>，
    /// 目标挂载/卸载时关系自动跟随（官方 <c>ElementExtensions.cs:3157-3160</c>，
    /// 走引用边机械，见 <c>Core/V1Protocol/ReferenceEdge.cs</c>）。
    /// </summary>
    public Microsoft.UI.Reactor.Input.ElementRef? LabeledByRef { get; init; }

    /// <summary>
    /// 描述者集合（<c>AutomationProperties.DescribedBy</c>）。UWP 侧这个附加属性是
    /// <c>IList&lt;DependencyObject&gt;</c>，与官方用的形状相同（本机 SDK 元数据 + 编译探针，
    /// 见 <c>Core/V1Protocol/ReferenceEdge.cs</c> 头部）。
    /// </summary>
    public IReadOnlyList<Microsoft.UI.Reactor.Input.ElementRef>? DescribedByRefs { get; init; }

    /// <summary>阅读流向的下一个元素集合（<c>AutomationProperties.FlowsTo</c>）。</summary>
    public IReadOnlyList<Microsoft.UI.Reactor.Input.ElementRef>? FlowsToRefs { get; init; }

    /// <summary>阅读方向的上一个元素集合（<c>AutomationProperties.FlowsFrom</c>）。</summary>
    public IReadOnlyList<Microsoft.UI.Reactor.Input.ElementRef>? FlowsFromRefs { get; init; }

    /// <summary>
    /// Tab 在一个容器里怎么走（<c>UIElement.TabFocusNavigation</c>：
    /// Local / Once / Cycle）。官方那条 fluent 叫 <c>.TabNavigation(mode)</c>
    /// （<c>ElementExtensions.cs:3182-3183</c>），槽名保持官方的 <c>TabFocusNavigation</c>。
    /// </summary>
    public KeyboardNavigationMode? TabFocusNavigation { get; init; }

    /// <summary>
    /// 命名样式键。解析顺序：自定义样式表（<see cref="Microsoft.UI.Reactor.StyleSheet"/>）
    /// → 应用资源字典（<c>Application.Current.Resources</c>，含 WinUI 内置样式）。
    /// 由 <c>.ApplyStyle("CaptionTextBlockStyle")</c> 写入。
    /// </summary>
    public string? StyleKey { get; init; }

    /// <summary>文本换行（作用于 TextBlock / TextBox 等）。</summary>
    public TextWrapping? TextWrapping { get; init; }

    /// <summary>字重（作用于 TextBlock / Control）。</summary>
    public Windows.UI.Text.FontWeight? FontWeight { get; init; }

    /// <summary>文本对齐（作用于 TextBlock / TextBox）。</summary>
    public TextAlignment? TextAlignment { get; init; }

    /// <summary>
    /// 把该元素注册为窗口的自定义标题栏拖拽区（等价 XAML 里的
    /// <c>Window.Current.SetTitleBar(element)</c>）。
    /// 需要宿主事先调用 <c>ApplicationView.TitleBar.ExtendViewIntoTitleBar = true</c>。
    /// </summary>
    public bool? IsTitleBar { get; init; }

    /// <summary>该元素（及其子树）的请求主题。对应 XAML 的 <c>RequestedTheme</c>。</summary>
    public ElementTheme? RequestedTheme { get; init; }

    /// <summary>
    /// 根元素声明"我自己管理标题栏区域布局"：宿主不再自动加顶部 Padding。
    /// </summary>
    /// <remarks>
    /// 宿主默认把根容器下压一个标题栏高度（让背景材质铺满整窗）。
    /// 但像 WinUI 设置类模板那样的页面，标题栏区是页面自己的第一行
    /// （<c>Grid Height=32</c> + <c>SetTitleBar</c>），再叠加宿主的下压就变成 64px。
    /// 声明这个标记即可完全接管。
    /// </remarks>
    public bool? OwnsTitleBar { get; init; }

    /// <summary>最大行数（作用于 TextBlock）。</summary>
    public int? MaxLines { get; init; }

    /// <summary>
    /// 超出容器时怎么截断（作用于 TextBlock）。只给 <c>MaxLines</c> 不给它，
    /// 超出的行是<b>被裁掉</b>而不是"…"。
    /// </summary>
    public TextTrimming? TextTrimming { get; init; }

    /// <summary>
    /// 彩色字形（emoji 那类）按彩色画还是按单色画（作用于 TextBlock）。
    /// 默认 <c>true</c>；关掉之后 emoji 会退化成单色轮廓。
    /// </summary>
    public bool? IsColorFontEnabled { get; init; }

    /// <summary>字距，单位 1/1000 em（作用于 TextBlock / Control）。</summary>
    public int? CharacterSpacing { get; init; }

    /// <summary>
    /// Grid 附加位置（行/列/跨行/跨列），由 <c>.Grid(row: …)</c> 写入，
    /// 只有直接挂在 <c>Grid</c> 下的子元素会被应用。
    /// </summary>
    public Microsoft.UI.Reactor.GridAttached? Grid { get; init; }

    /// <summary>
    /// 在 <c>Canvas</c> 里的绝对坐标（<c>Canvas.Left</c> / <c>Top</c> / <c>ZIndex</c>），
    /// 由 <c>.Canvas(left: …)</c> 写入，只有直接挂在 <c>Canvas</c> 下的子元素会被应用。
    /// </summary>
    public Microsoft.UI.Reactor.CanvasAttached? Canvas { get; init; }

    /// <summary>
    /// 在 <c>VariableSizedWrapGrid</c> 里占几格，由 <c>.WrapSpan(rowSpan: …)</c> 写入。
    /// 该面板只认跨格、不认行列号，所以这里没有 Row / Column。
    /// </summary>
    public Microsoft.UI.Reactor.WrapSpanAttached? WrapSpan { get; init; }

    /// <summary>
    /// 在 <c>RelativePanel</c> 里的相对关系，由 <c>.Relative(below: …)</c> 写入。
    /// 兄弟类字段存的是同层子元素的<b>下标</b>（见 <see cref="Microsoft.UI.Reactor.RelativeAttached"/>）。
    /// </summary>
    public Microsoft.UI.Reactor.RelativeAttached? Relative { get; init; }

    /// <summary>
    /// 挂在 <c>FlexElement</c> 下时的 flex 附加属性，由 <c>.Flex(grow: …)</c> 写入
    /// （对齐官方 <c>ElementModifiers</c> 的 <c>FlexAttached</c> 通路）。
    /// </summary>
    public Microsoft.UI.Reactor.FlexAttached? Flex { get; init; }

    /// <summary>
    /// <c>.Set(c =&gt; …)</c> 追加的<b>原始控件类型</b>回调（对齐官方每个元素记录上的
    /// <c>internal Action&lt;WinUI.Xxx&gt;[] Setters</c>，官方 <c>ElementExtensions.cs</c> 现读
    /// <b>87</b> 个 <c>Set</c> 目标；我们给 75 条，其中 62 条与官方同名。口径见
    /// <c>Elements/ElementSetExtensions.cs</c> 头注释与 <c>SetContractTests.OfficialSetTargets</c>）。
    /// </summary>
    /// <remarks>
    /// <b>为什么这里存的是 <c>Action&lt;object&gt;</c> 而不是官方那种每元素一个具体控件类型。</b>
    /// 官方把 <c>Setters</c> 放在各元素记录上，所以数组的元素类型就是那只控件
    /// （<c>Action&lt;WinUI.Button&gt;</c>），<c>Reconciler.ApplySetters&lt;T&gt;</c> 按 T 泛型调用。
    /// 我们的修饰符统一进 <see cref="ElementModifiers"/> 这一个包，包里放不下 60 种控件类型，
    /// 于是<b>在扩展方法那一层</b>把 <c>Action&lt;Button&gt;</c> 擦成 <c>Action&lt;object&gt;</c>
    /// （擦除点就是一个强转）。调用点看到的形状不变——
    /// <c>Button("确定").Set(c =&gt; c.Content = …)</c> 里的 <c>c</c> 仍是 <c>Button</c>，
    /// 有完整 IntelliSense 与编译期类型检查，这正是官方注释里写的设计意图
    /// （<c>ElementExtensions.cs:2325</c>："full IntelliSense and compile-time type checking"）。
    /// <para>
    /// <b>语义：追加，不是覆盖。</b>官方 <c>.Set</c> 每次写 <c>el with { Setters = [.. el.Setters, configure] }</c>，
    /// 一条 <c>.Set</c> 追加一发；<see cref="Merge"/> 因此也<b>串接</b>两组而不是取后者
    /// ——包里其他槽位（<c>Margin</c> 那族）是"后写覆盖前写"，这里若跟着覆盖，
    /// 样式叠加时会静默丢掉一半回调。串接是本槽位唯一的例外，理由记在这条注释里。
    /// </para>
    /// <para>
    /// <b>执行时机</b>：<c>Reconciler.ApplyModifiers</c> 末尾（挂载与更新两条路都到得了，
    /// 对齐官方 "Setters are applied at both mount and update (idempotent property sets)"），
    /// 且罩在 <c>EchoGuard.SilenceAll</c> 的静默窗内——用户写 <c>.Set(c =&gt; c.IsOn = true)</c>
    /// 触发的那发事件不是用户操作，不该回调 <c>OnIsOnChanged</c>（官方同处理，
    /// 见 <c>Reconciler.cs:3114</c> 的 <c>EchoSuppressScopeDepth</c>）。
    /// </para>
    /// <para>
    /// <b>它同时是"这个元素每次都要走更新路径"的理由。</b>官方
    /// <c>Reconciler.Update.cs:103</c> 有一条结构相同就整个跳过的快路，而那条臂里不调
    /// <c>ApplySetters</c>——所以官方必须把 <c>Setters</c> 算进 <c>ShallowEquals</c>
    /// （<c>Element.cs:1218</c> 的 <c>SettersEqual</c>：非空的两个数组一律判不等），
    /// 否则每帧新建的 lambda 永远写不进控件。我们没有那条臂，
    /// 但这一层相等性照样要保住：本槽位挂在 <see cref="ElementModifiers"/> 上，
    /// 而 <c>Modifiers</c> 是 <see cref="Element"/> 这个基类记录的属性，
    /// <b>只要没有任何元素记录手写 <c>Equals</c>，生成的相等比较就把 <c>Setters</c> 比进去</b>。
    /// 反面是"重跑不等于重建"：复用判定 <c>CanPatch</c> 只看记录类型，
    /// 若那里混进一个 <c>Equals</c>，带 <c>.Set</c> 的元素会被判成不可复用，
    /// 每次重渲染都换掉真实控件——那才是丢焦点、丢动画、丢滚动位置的闪。
    /// 两头都由 <c>SetContractTests.DiffAndReuse</c> 钉着（含 4 处真源码变异）。
    /// </para>
    /// </remarks>
    public System.Action<object>[]? Setters { get; init; }

    // ── B类补遗：UWP 有对应 API，缺字段 + fluent（全量）───────

    /// <summary>字体族（<c>Control.FontFamily</c>）。</summary>
    public Windows.UI.Xaml.Media.FontFamily? FontFamily { get; init; }

    /// <summary>命中测试可见性（<c>UIElement.IsHitTestVisible</c>）。</summary>
    public bool? IsHitTestVisible { get; init; }

    /// <summary>提示气泡方位（<c>ToolTipService.Placement</c> 附加属性）。</summary>
    public Windows.UI.Xaml.Controls.Primitives.PlacementMode? ToolTipPlacement { get; init; }

    /// <summary>提示气泡的定位目标引用（<c>ToolTipService.PlacementTarget</c>）。</summary>
    public Microsoft.UI.Reactor.Input.ElementRef? ToolTipPlacementTargetRef { get; init; }

    // BiDi-aware layout properties (UWP Anniversary Update 14393+)
    public double? MarginInlineStart { get; init; }
    public double? MarginInlineEnd { get; init; }
    public double? PaddingInlineStart { get; init; }
    public double? PaddingInlineEnd { get; init; }
    public Thickness? BorderInlineStart { get; init; }

    // Accessibility advanced properties
    public string? HelpText { get; init; }
    public string? FullDescription { get; init; }
    public string? ItemStatus { get; init; }
    public int? PositionInSet { get; init; }
    public int? HierarchyLevel { get; init; }

    // XYFocus directional navigation (UWP Creators Update 15063+)
    public Windows.UI.Xaml.Input.XYFocusKeyboardNavigationMode? XYFocusKeyboardNavigation { get; init; }
    public Microsoft.UI.Reactor.Input.ElementRef? XYFocusUpRef { get; init; }
    public Microsoft.UI.Reactor.Input.ElementRef? XYFocusDownRef { get; init; }
    public Microsoft.UI.Reactor.Input.ElementRef? XYFocusLeftRef { get; init; }
    public Microsoft.UI.Reactor.Input.ElementRef? XYFocusRightRef { get; init; }

    // AccessKey display event (UWP Fall Creators Update 16299+)
    public Action<Windows.UI.Xaml.UIElement, Windows.UI.Xaml.Input.AccessKeyDisplayRequestedEventArgs>? OnAccessKeyDisplayRequested { get; init; }

    // Event handlers (all exist on UWP UIElement)
    public Action<object, Windows.UI.Xaml.SizeChangedEventArgs>? OnSizeChanged { get; init; }
    public Action<object, Windows.UI.Xaml.Input.PointerRoutedEventArgs>? OnPointerPressed { get; init; }
    public Action<object, Windows.UI.Xaml.Input.PointerRoutedEventArgs>? OnPointerMoved { get; init; }
    public Action<object, Windows.UI.Xaml.Input.PointerRoutedEventArgs>? OnPointerReleased { get; init; }
    public Action<object, Windows.UI.Xaml.Input.PointerRoutedEventArgs>? OnPointerEntered { get; init; }
    public Action<object, Windows.UI.Xaml.Input.PointerRoutedEventArgs>? OnPointerExited { get; init; }
    public Action<object, Windows.UI.Xaml.Input.PointerRoutedEventArgs>? OnPointerCanceled { get; init; }
    public Action<object, Windows.UI.Xaml.Input.PointerRoutedEventArgs>? OnPointerCaptureLost { get; init; }
    public Action<object, Windows.UI.Xaml.Input.PointerRoutedEventArgs>? OnPointerWheelChanged { get; init; }
    public Action<object, Windows.UI.Xaml.Input.TappedRoutedEventArgs>? OnTapped { get; init; }
    public Action<object, Windows.UI.Xaml.Input.DoubleTappedRoutedEventArgs>? OnDoubleTapped { get; init; }
    public Action<object, Windows.UI.Xaml.Input.RightTappedRoutedEventArgs>? OnRightTapped { get; init; }
    public Action<object, Windows.UI.Xaml.Input.HoldingRoutedEventArgs>? OnHolding { get; init; }
    public Action<object, Windows.UI.Xaml.RoutedEventArgs>? OnGotFocus { get; init; }
    public Action<object, Windows.UI.Xaml.RoutedEventArgs>? OnLostFocus { get; init; }
    public Action<Windows.UI.Xaml.UIElement, Windows.UI.Xaml.Input.CharacterReceivedRoutedEventArgs>? OnCharacterReceived { get; init; }

    /// <summary>预览按键按下（<c>UIElement.PreviewKeyDown</c>，隧道阶段）。</summary>
    public Action<object, Windows.UI.Xaml.Input.KeyRoutedEventArgs>? OnPreviewKeyDown { get; init; }

    /// <summary>预览按键抬起（<c>UIElement.PreviewKeyUp</c>，隧道阶段）。</summary>
    public Action<object, Windows.UI.Xaml.Input.KeyRoutedEventArgs>? OnPreviewKeyUp { get; init; }

    /// <summary>本元素向其子树提供的 Context 值（见 <see cref="Context{T}"/>）。</summary>
    public IReadOnlyDictionary<ContextBase, object?>? ContextValues { get; init; }

    /// <summary>合并另一组修饰符：以 other 的非 null 值为准（官方同语义）。</summary>
    public ElementModifiers Merge(ElementModifiers other) => new()
    {
        Margin = other.Margin ?? Margin,
        Padding = other.Padding ?? Padding,
        Width = other.Width ?? Width,
        Height = other.Height ?? Height,
        MinWidth = other.MinWidth ?? MinWidth,
        MinHeight = other.MinHeight ?? MinHeight,
        MaxWidth = other.MaxWidth ?? MaxWidth,
        MaxHeight = other.MaxHeight ?? MaxHeight,
        HorizontalAlignment = other.HorizontalAlignment ?? HorizontalAlignment,
        VerticalAlignment = other.VerticalAlignment ?? VerticalAlignment,
        HorizontalContentAlignment = other.HorizontalContentAlignment ?? HorizontalContentAlignment,
        VerticalContentAlignment = other.VerticalContentAlignment ?? VerticalContentAlignment,
        FontSize = other.FontSize ?? FontSize,
        Foreground = other.Foreground ?? Foreground,
        ForegroundColor = other.ForegroundColor ?? ForegroundColor,
        Background = other.Background ?? Background,
        BackgroundColor = other.BackgroundColor ?? BackgroundColor,
        BorderBrush = other.BorderBrush ?? BorderBrush,
        BorderThickness = other.BorderThickness ?? BorderThickness,
        CornerRadius = other.CornerRadius ?? CornerRadius,
        Opacity = other.Opacity ?? Opacity,
        IsVisible = other.IsVisible ?? IsVisible,
        IsEnabled = other.IsEnabled ?? IsEnabled,
        AutomationName = other.AutomationName ?? AutomationName,
        AutomationId = other.AutomationId ?? AutomationId,
        ToolTip = other.ToolTip ?? ToolTip,
        ToolTipContent = other.ToolTipContent ?? ToolTipContent,
        Backdrop = other.Backdrop ?? Backdrop,
        Uid = other.Uid ?? Uid,
        Shadow = other.Shadow ?? Shadow,
        ElementSoundMode = other.ElementSoundMode ?? ElementSoundMode,
        TabIndex = other.TabIndex ?? TabIndex,
        IsTabStop = other.IsTabStop ?? IsTabStop,
        AllowFocusOnInteraction = other.AllowFocusOnInteraction ?? AllowFocusOnInteraction,
        FocusOnMount = other.FocusOnMount ?? FocusOnMount,
        FocusToken = other.FocusToken ?? FocusToken,
        Ref = other.Ref ?? Ref,
        AccessKey = other.AccessKey ?? AccessKey,
        ContextFlyout = other.ContextFlyout ?? ContextFlyout,
        ContextMenu = other.ContextMenu ?? ContextMenu,
        SelectionFlyout = other.SelectionFlyout ?? SelectionFlyout,
        KeyboardAccelerators = other.KeyboardAccelerators ?? KeyboardAccelerators,
        OnKeyDown = other.OnKeyDown ?? OnKeyDown,
        OnKeyUp = other.OnKeyUp ?? OnKeyUp,
        AutomationHelpText = other.AutomationHelpText ?? AutomationHelpText,
        AutomationFullDescription = other.AutomationFullDescription ?? AutomationFullDescription,
        AutomationItemStatus = other.AutomationItemStatus ?? AutomationItemStatus,
        AutomationItemType = other.AutomationItemType ?? AutomationItemType,
        AutomationLevel = other.AutomationLevel ?? AutomationLevel,
        HeadingLevel = other.HeadingLevel ?? HeadingLevel,
        AutomationLandmarkType = other.AutomationLandmarkType ?? AutomationLandmarkType,
        AutomationPositionInSet = other.AutomationPositionInSet ?? AutomationPositionInSet,
        AutomationSizeOfSet = other.AutomationSizeOfSet ?? AutomationSizeOfSet,
        AutomationLiveSetting = other.AutomationLiveSetting ?? AutomationLiveSetting,
        AutomationAccessibilityView = other.AutomationAccessibilityView ?? AutomationAccessibilityView,
        AutomationAcceleratorKey = other.AutomationAcceleratorKey ?? AutomationAcceleratorKey,
        IsRequiredForForm = other.IsRequiredForForm ?? IsRequiredForForm,
        LabeledBy = other.LabeledBy ?? LabeledBy,
        LabeledByRef = other.LabeledByRef ?? LabeledByRef,
        DescribedByRefs = other.DescribedByRefs ?? DescribedByRefs,
        FlowsToRefs = other.FlowsToRefs ?? FlowsToRefs,
        FlowsFromRefs = other.FlowsFromRefs ?? FlowsFromRefs,
        TabFocusNavigation = other.TabFocusNavigation ?? TabFocusNavigation,
        StyleKey = other.StyleKey ?? StyleKey,
        TextWrapping = other.TextWrapping ?? TextWrapping,
        FontWeight = other.FontWeight ?? FontWeight,
        TextAlignment = other.TextAlignment ?? TextAlignment,
        MaxLines = other.MaxLines ?? MaxLines,
        TextTrimming = other.TextTrimming ?? TextTrimming,
        IsColorFontEnabled = other.IsColorFontEnabled ?? IsColorFontEnabled,
        CharacterSpacing = other.CharacterSpacing ?? CharacterSpacing,
        IsTitleBar = other.IsTitleBar ?? IsTitleBar,
        RequestedTheme = other.RequestedTheme ?? RequestedTheme,
        OwnsTitleBar = other.OwnsTitleBar ?? OwnsTitleBar,
        Grid = other.Grid ?? Grid,
        Canvas = other.Canvas ?? Canvas,
        WrapSpan = other.WrapSpan ?? WrapSpan,
        Relative = other.Relative ?? Relative,
        Flex = other.Flex ?? Flex,
        // Setters 是 Merge 里唯一<b>串接</b>而非覆盖的槽位，理由见该属性的注释：
        // 官方 .Set 的语义是"每调一次追加一发"，跟着别的槽位走覆盖会静默丢回调。
        Setters = (other.Setters, Setters) switch
        {
            (null, var a) => a,
            (var b, null) => b,
            (var b, var a) => [.. a, .. b],
        },
        // B类补遗字段合并（全量）
        FontFamily = other.FontFamily ?? FontFamily,
        IsHitTestVisible = other.IsHitTestVisible ?? IsHitTestVisible,
        ToolTipPlacement = other.ToolTipPlacement ?? ToolTipPlacement,
        ToolTipPlacementTargetRef = other.ToolTipPlacementTargetRef ?? ToolTipPlacementTargetRef,
        MarginInlineStart = other.MarginInlineStart ?? MarginInlineStart,
        MarginInlineEnd = other.MarginInlineEnd ?? MarginInlineEnd,
        PaddingInlineStart = other.PaddingInlineStart ?? PaddingInlineStart,
        PaddingInlineEnd = other.PaddingInlineEnd ?? PaddingInlineEnd,
        BorderInlineStart = other.BorderInlineStart ?? BorderInlineStart,
        HelpText = other.HelpText ?? HelpText,
        FullDescription = other.FullDescription ?? FullDescription,
        ItemStatus = other.ItemStatus ?? ItemStatus,
        PositionInSet = other.PositionInSet ?? PositionInSet,
        HierarchyLevel = other.HierarchyLevel ?? HierarchyLevel,
        XYFocusKeyboardNavigation = other.XYFocusKeyboardNavigation ?? XYFocusKeyboardNavigation,
        XYFocusUpRef = other.XYFocusUpRef ?? XYFocusUpRef,
        XYFocusDownRef = other.XYFocusDownRef ?? XYFocusDownRef,
        XYFocusLeftRef = other.XYFocusLeftRef ?? XYFocusLeftRef,
        XYFocusRightRef = other.XYFocusRightRef ?? XYFocusRightRef,
        OnAccessKeyDisplayRequested = other.OnAccessKeyDisplayRequested ?? OnAccessKeyDisplayRequested,
        OnSizeChanged = other.OnSizeChanged ?? OnSizeChanged,
        OnPointerPressed = other.OnPointerPressed ?? OnPointerPressed,
        OnPointerMoved = other.OnPointerMoved ?? OnPointerMoved,
        OnPointerReleased = other.OnPointerReleased ?? OnPointerReleased,
        OnPointerEntered = other.OnPointerEntered ?? OnPointerEntered,
        OnPointerExited = other.OnPointerExited ?? OnPointerExited,
        OnPointerCanceled = other.OnPointerCanceled ?? OnPointerCanceled,
        OnPointerCaptureLost = other.OnPointerCaptureLost ?? OnPointerCaptureLost,
        OnPointerWheelChanged = other.OnPointerWheelChanged ?? OnPointerWheelChanged,
        OnTapped = other.OnTapped ?? OnTapped,
        OnDoubleTapped = other.OnDoubleTapped ?? OnDoubleTapped,
        OnRightTapped = other.OnRightTapped ?? OnRightTapped,
        OnHolding = other.OnHolding ?? OnHolding,
        OnGotFocus = other.OnGotFocus ?? OnGotFocus,
        OnLostFocus = other.OnLostFocus ?? OnLostFocus,
        OnCharacterReceived = other.OnCharacterReceived ?? OnCharacterReceived,
        OnPreviewKeyDown = other.OnPreviewKeyDown ?? OnPreviewKeyDown,
        OnPreviewKeyUp = other.OnPreviewKeyUp ?? OnPreviewKeyUp,
        ContextValues = other.ContextValues ?? ContextValues,
    };
}

/// <summary>组件元素：描述一个子组件的类型与 props，实例由 Reconciler 创建并维护。</summary>
/// <remarks>
/// 构造参数与属性都要标 <see cref="DynamicallyAccessedMembersAttribute"/>：
/// <c>Reconciler</c> 读 <see cref="ComponentType"/> 后用 <c>Activator.CreateInstance</c>
/// 造组件实例，AOT/裁剪下只标一处不够——值是从参数流进字段的，ILC 会在赋值那步报
/// IL2069；而读取走的是属性，属性没标注则实参不满足形参要求（IL2072）。
/// 类型一旦被裁掉无参构造函数，运行时才炸，构建期看不出来。
///
/// 这里刻意不用 record 的位置参数写法：<c>record ComponentElement(Type X, ...)</c>
/// 的位置参数上 <c>[property: ...]</c> 是非法位置（编译器直接忽略整块，
/// 报 "'property' is not a valid attribute location"），只剩 <c>[param:]</c>，
/// 属性那条链路就断在编译器的静默忽略里。写成显式属性才能两处都标上。
/// </remarks>
public record ComponentElement : Element
{
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    public Type ComponentType { get; init; }

    public object? Props { get; init; }

    public ComponentElement(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
        Type componentType,
        object? props = null)
    {
        ComponentType = componentType;
        Props = props;
    }
}

/// <summary>强类型组件元素：允许通过 record with 语法修改 props。</summary>
public sealed record ComponentElement<TProps> : ComponentElement
{
    public new TProps Props
    {
        get => (TProps)base.Props!;
        init => base.Props = value;
    }

    public ComponentElement(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
        Type componentType,
        TProps props)
        : base(componentType, props)
    {
    }
}

/// <summary>
/// 内联函数组件：像 React 的函数组件那样，把渲染逻辑写成委托而不是一个类。
/// 对齐官方 <c>Core/Element.cs:1616</c>；工厂是 <c>RenderEachTime(ctx =&gt; …)</c>
/// （官方 <c>Elements/Dsl.cs:1240</c>），语义为<b>父级每渲染一次就重渲染一次、不做记忆化</b>，
/// 但保留自己的 hook 作用域。
/// </summary>
/// <remarks>
/// <b>照官方留成可继承（不写 <c>sealed</c>）</b>：本仓多数元素记录是 sealed 的，
/// 这两条不是——官方那两条也不是（<c>public record FuncElement</c> /
/// <c>public record MemoElement</c>）。消费方可以 <c>with</c> 出派生形状，
/// 一旦我们 sealed 掉，同一份官方代码在我们这儿就编不过，那是 API 层面的偏离，
/// 不是实现细节。
/// <para>
/// <b>委托身份不参与"要不要重渲染"的判定</b>。父级每轮渲染都会新造一个记录实例，
/// 所以按引用比永远是"变了"，按委托身份比又毫无意义（闭包每次都是新的）。
/// 判定只看元素种类与 <see cref="MemoElement.Dependencies"/>
/// （官方 <c>Reconciler.cs:2024-2034</c> 同判据，落点在本仓是
/// <c>Reconciler.PatchComponent</c> 的 memo 闸门）。
/// </para>
/// </remarks>
public record FuncElement(Func<RenderContext, Element> RenderFunc) : Element;

/// <summary>
/// 记忆化的内联函数组件：依赖不变则跳过重渲染。对齐官方 <c>Core/Element.cs:1622</c>；
/// 工厂 <c>Memo(ctx =&gt; …, dep1, dep2)</c>（官方 <c>Elements/Dsl.cs:1177</c>）。
/// </summary>
/// <remarks>
/// <c>Dependencies</c> 为 <b>null</b>（工厂侧等价于"传空数组"）时，语义是
/// "只在挂载时渲染一次 + 之后只响应自己的状态变化"——这条来自官方
/// <c>Reconciler.cs:2029-2031</c> 的注释原文 <i>"both null = render once, never re-render from parent"</i>。
/// <para>
/// <b>本仓的偏离，明说：官方在依赖之外还看"本节点消费过的 Context 是否变了"</b>
/// （<c>Reconciler.cs:2024-2033</c> 的 <c>HasConsumedContextChanged(node)</c>），
/// 也就是祖先 <c>Provide</c> 的值变了会让 memo 重渲染。我们没有那条机制——
/// 整个组件层都没有 context 版本追踪（<c>ComponentElement</c> 那条路也一样只看 props），
/// 所以 <c>node.ContextScope</c> 只在父级渲染时刷新快照，<b>不会</b>因为
/// Provide 值变化而单独戳一轮 memo 渲染。这条与 <c>§22.4</c> 的跨屏 DPI 同账：
/// 记在偏离清单里，不是"对齐了"。
/// </para>
/// <para>
/// 官方另一条 <c>KeyedMemoElement</c>（<c>Memo(key, () =&gt; …)</c>，issue #327）
/// <b>不在本批</b>：它的价值全在虚拟化容器里那份按 key 的 LRU
/// （<c>Core/ElementFactory&lt;T&gt;</c>），UWP 侧的虚拟化走的是
/// <c>Internal/NativeElementFactory.cs</c> 那条原生投影，key 缓存得先在那一层立起来。
/// </para>
/// </remarks>
public record MemoElement(
    Func<RenderContext, Element> RenderFunc,
    object?[]? Dependencies = null) : Element;
