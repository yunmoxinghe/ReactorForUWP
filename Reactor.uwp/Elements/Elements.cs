using System;
using System.Collections.Generic;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using MuxControls = Microsoft.UI.Xaml.Controls;

namespace Microsoft.UI.Reactor;

/// <summary>文本节点。参数名对齐官方 Reactor（Content，不是 Text）。</summary>
public sealed record TextBlockElement(string Content) : Element;

/// <summary>
/// 按钮节点：点击回调直接以声明方式携带。
/// </summary>
/// <remarks>
/// <b><see cref="Content"/> 与 <see cref="Label"/> 二选一</b>，
/// 对应 XAML 里同一个 <c>Button.Content</c> 的两种写法：
/// <c>&lt;Button Content="文本"/&gt;</c> 与
/// <c>&lt;Button&gt;&lt;StackPanel&gt;…&lt;/StackPanel&gt;&lt;/Button&gt;</c>。
/// 后者是带图标按钮的官方形态（WinUI Gallery 那颗 "Content with icon" 就是这么写的），
/// 因为 <c>Button</c> 本来就是 <c>ContentControl</c>。
/// </remarks>
public sealed record ButtonElement(string Label, Action? OnClick = null) : Element
{
    /// <summary>任意内容（图标 + 文字等）。给了它之后 <see cref="Label"/> 不再生效。</summary>
    public Element? Content { get; init; }
}

/// <summary>
/// 线性布局容器，对应 <see cref="StackPanel"/>。
/// 类型名对齐官方 Reactor（StackElement，不是 StackPanelElement）。
/// </summary>
public sealed record StackElement(
    Orientation Orientation,
    IReadOnlyList<Element?> Children) : Element
{
    /// <summary>子元素间距（UWP 的 StackPanel.Spacing）。null = 不改动。</summary>
    public double? Spacing { get; init; }
}

/// <summary>不产生任何真实控件的占位元素（对齐官方 EmptyElement 哨兵）。</summary>
public sealed record EmptyElement : Element
{
    public static readonly EmptyElement Instance = new();
}

/// <summary>不额外引入布局策略的多子元素容器，对应一个裸 Grid。</summary>
public sealed record GroupElement(IReadOnlyList<Element?> Children) : Element;

/// <summary>WinUI 2 的 InfoBar，用于验证 XamlControlsResources 纯代码加载链路。</summary>
public sealed record InfoBarElement(
    string Message,
    MuxControls.InfoBarSeverity Severity = MuxControls.InfoBarSeverity.Informational) : Element
{
    /// <summary>
    /// 左侧那个等级图标显不显示（XAML 的 <c>IsIconVisible</c>，官方默认 <c>true</c>）。
    /// </summary>
    /// <remarks>
    /// 它<b>只管图标</b>：关掉之后文字照常显示，条子不会变窄——图标那一列是
    /// 模板里的固定槽位，隐藏的是内容不是格子。想让消息顶到左边，官方给的
    /// 手段是 <c>InfoBar</c> 上没有的（要改模板），别指望这一个开关。
    /// </remarks>
    public bool IsIconVisible { get; init; } = true;

    /// <summary>
    /// 标题：消息上方那行加粗的短句（XAML 的 <c>Title</c>）。
    /// </summary>
    /// <remarks>
    /// 官方 InfoBar 示例里几乎<b>条条都有</b>标题，本版之前缺这一项，
    /// 所以画廊对不上官方那一排的形态。给 <c>null</c> 就是"不显示标题"
    /// （官方模板里标题那一块是折叠的，不是留白）。
    /// </remarks>
    public string? Title { get; init; }

    /// <summary>
    /// 开合。<b>它是"种子值"，不是受控值</b>：只在挂载那一刻写一次，之后归控件自己。
    /// </summary>
    /// <remarks>
    /// 用户按了关闭按钮之后，<c>IsOpen</c> 会变成 <c>false</c>；这时候下一轮重渲染
    /// <b>不该</b>把它重新打开——那不是"状态同步"，那是把用户的操作撤回。
    /// 因此这里<b>不进 <c>Update</c></b>（见 <c>InfoBarHandler</c> 的注释）。
    /// 默认 <c>true</c>：不给就是"显示出来"。
    /// <para>
    /// <b>有意偏离官方默认</b>：官方 <c>IsOpen</c> 的默认值是 <c>false</c>——idl 的
    /// <c>MUX_DEFAULT_VALUE</c> 写死 false，而 <c>Generic.xaml</c> 的默认 Style 只覆盖了
    /// <c>IsTabStop</c> / <c>CloseButtonStyle</c> / 背景边框那些，没碰它，所以真值就是 false
    /// （信息条默认收起）。这里让它开箱即展开：<c>InfoBar</c> 存在的意义就是把一条信息摆出来，
    /// 默认收起等于什么都没说。要还原官方行为显式传 <c>IsOpen: false</c>。
    /// </para>
    /// </remarks>
    public bool IsOpen { get; init; } = true;

    /// <summary>
    /// 用户能不能把它关掉（右上角那个 ×，XAML 的 <c>IsClosable</c>，官方默认 <c>false</c>）。
    /// </summary>
    public bool IsClosable { get; init; }
}

/// <summary>
/// 文本输入框。Value 默认 <see cref="Optional{T}.Unset"/>（非受控，控件自主持有文本）；
/// 传入任意 string（隐式装箱）即成受控，用户输入经 OnChanged 回调驱动组件状态回写。
/// </summary>
public sealed record TextBoxElement(
    Optional<string> Value = default,
    Action<string>? OnChanged = null,
    string? PlaceholderText = null) : Element
{
    public string? Header { get; init; }

    /// <summary>
    /// 回车是"换行"还是"确认"（官方 <c>AcceptsReturn</c>）。
    /// </summary>
    /// <remarks>
    /// <b>它是"多行输入框"这个形态的开关</b>，但只管回车键的语义：想让长文本真的
    /// 折行还得再给 <c>.Wrap()</c>（<c>TextWrapping</c> 修饰器，落点是官方的
    /// <c>TextBox.TextWrapping</c>）。两个一起给才是官方画廊里那个"多行输入框"。
    /// </remarks>
    public bool? AcceptsReturn { get; init; }

    /// <summary>要不要拼写检查（官方 <c>IsSpellCheckEnabled</c>）。默认由控件决定（开）。</summary>
    public bool? IsSpellCheckEnabled { get; init; }

    /// <summary>最多几个字符（官方 <c>MaxLength</c>）。0 = 不限，这也是官方默认值。</summary>
    public int? MaxLength { get; init; }

    /// <summary>
    /// 只读（官方 <c>IsReadOnly</c>）。
    /// </summary>
    /// <remarks>
    /// 只读与"不给 <c>OnChanged</c>"是两件事：前者<b>仍可选中、复制</b>，只是改不动；
    /// 后者是完全不管文本。想"展示一段可复制的文本"用这个，别用禁用
    /// （<c>.IsEnabled(false)</c> 会连选中复制一起禁掉）。
    /// </remarks>
    public bool? IsReadOnly { get; init; }

    /// <summary>
    /// 受控选区起点（官方 <c>SelectionStart</c>）。不给（<c>null</c>）就不动光标；
    /// 给了且与控件当前值不同才 <c>Select()</c>，避免每帧抢回光标。
    /// </summary>
    public int? SelectionStart { get; init; }

    /// <summary>选区长度（官方 <c>SelectionLength</c>），与 <see cref="SelectionStart"/> 配对。默认 0。</summary>
    public int? SelectionLength { get; init; }

    /// <summary>
    /// 选区变化回调（官方 <c>OnSelectionChanged</c>）。参数为 (选中文本, 起点, 长度)。
    /// 挂载期/未进树/渲染路径程序化 Select 那一发都不回调。
    /// </summary>
    public Action<string, int, int>? OnSelectionChanged { get; init; }
}

/// <summary>
/// 复选框。IsChecked 为 <see cref="Optional{T}.Unset"/> 时非受控；
/// 传入 bool?（含 null = 三态中间态）则受控。OnIsCheckedChanged 只在选中/取消时回调。
/// </summary>
public sealed record CheckBoxElement(
    Optional<bool?> IsChecked = default,
    Action<bool>? OnIsCheckedChanged = null,
    string? Label = null) : Element;

/// <summary>滑块。Value 为 <see cref="Optional{T}.Unset"/> 时非受控，传入 double 则受控。</summary>
public sealed record SliderElement(
    Optional<double> Value = default,
    double Min = 0,
    double Max = 100,
    Action<double>? OnValueChanged = null) : Element
{
    /// <summary>标题（官方 <c>Header</c>）。给了才显示——不给时控件不占那一行。</summary>
    public string? Header { get; init; }

    /// <summary>
    /// 横向还是竖向（官方 <c>Orientation</c>，默认横向）。
    /// </summary>
    /// <remarks>
    /// 竖滑时<b>必须给一个高度</b>（<c>.Height(...)</c>）：官方控件在竖向形态下按
    /// 可用高度拉伸，放进 <c>VStack</c> 这种"按内容收缩"的容器里会被压成几条像素，
    /// 症状很像"滑块消失了"。
    /// </remarks>
    public Orientation Orientation { get; init; } = Orientation.Horizontal;

    /// <summary>
    /// 键盘（方向键）与"点轨道"的步长（官方 <c>StepFrequency</c>，来自 <c>RangeBase</c>）。
    /// 拖动<b>不</b>受它限制——那是 <see cref="SnapsTo"/> 的事。
    /// </summary>
    public double? StepFrequency { get; init; }

    /// <summary>每隔多少画一个刻度（官方 <c>TickFrequency</c>）。0 = 不画。</summary>
    public double? TickFrequency { get; init; }

    /// <summary>刻度画在轨道内侧还是外侧（官方 <c>TickPlacement</c>）。</summary>
    public TickPlacement? TickPlacement { get; init; }

    /// <summary>
    /// 拖动时吸附到什么（官方 <c>SnapsTo</c>）。
    /// </summary>
    /// <remarks>
    /// <c>StepValues</c> 按 <see cref="StepFrequency"/> 跳（默认 1），
    /// <c>Ticks</c> 按 <see cref="TickFrequency"/> 画出来的那些刻度跳。
    /// 官方默认是 <c>StepValues</c>，所以"给了刻度但拖动仍然连续"是默认行为，
    /// 要"拖一下跳一格"得把这一项显式设成 <c>Ticks</c>。
    /// </remarks>
    public SliderSnapsTo? SnapsTo { get; init; }

    /// <summary>
    /// 值增大往哪边走（官方 <c>IsDirectionReversed</c>）。
    /// </summary>
    /// <remarks>
    /// 换的是<b>值增大的方向</b>，不是"当前值"：横向滑块默认左小右大，打开它变成
    /// 右小左大（竖向则是下小上大）。<c>Min</c> / <c>Max</c> 与 <c>Value</c>
    /// 本身一个都不动。
    /// </remarks>
    public bool IsDirectionReversed { get; init; }

    /// <summary>拖动时拇指上那个数值气泡要不要出现（官方 <c>IsThumbToolTipEnabled</c>）。</summary>
    public bool? IsThumbToolTipEnabled { get; init; }
}

/// <summary>
/// 滚动容器，对应 <see cref="ScrollViewer"/>。参数名对齐官方（Child）。
/// </summary>
/// <remarks>
/// <b>横向滚动会改变子元素的测量宽度，所以这里默认关掉。</b>
/// 只要横向可滚动（<c>HorizontalScrollBarVisibility</c> 不是 <c>Disabled</c>），
/// ScrollViewer 就用<b>无限宽</b>去测量内容 → 子元素的 <c>Stretch</c> 退化为
/// "按内容收缩"，宽度取决于最宽的子项。
/// 典型症状：设置页里折叠时卡片只有 ~220px，展开 SettingsExpander 后里面的
/// ItemsRepeater 也按无限宽测量，卡片栈瞬间跳到 <c>MaxWidth</c>（1000px）。
/// <para>
/// 默认值对齐原生/XAML：裸写 <c>&lt;ScrollViewer&gt;</c> 拿到的是
/// <c>VerticalScrollBarVisibility=Auto</c> + <c>HorizontalScrollBarVisibility=Disabled</c>。
/// 参考实现 microsoft-ui-reactor 在纵向虚拟列表（<c>LazyStackLifecycle</c>）里也是
/// 按方向显式禁用另一轴：
/// <c>HorizontalScrollBarVisibility = orientation == Horizontal ? Auto : Disabled</c>。
/// 所以"页面型滚动容器"直接 <c>ScrollViewer(...)</c> 即可，需要横向滚动时再显式传
/// <c>horizontalScrollBar: Auto</c>。
/// </para>
/// </remarks>
public sealed record ScrollViewerElement(
    Element? Child = null,
    ScrollBarVisibility HorizontalScrollBar = ScrollBarVisibility.Disabled,
    ScrollBarVisibility VerticalScrollBar = ScrollBarVisibility.Auto,
    ScrollMode HorizontalScroll = ScrollMode.Enabled,
    ScrollMode VerticalScroll = ScrollMode.Enabled,
    /// <summary>
    /// 内容的横向对齐，对应 XAML 的 <c>ScrollViewer.HorizontalContentAlignment</c>
    /// （原生默认 <see cref="HorizontalAlignment.Left"/>）。
    /// 模板的设置页显式写 <c>Stretch</c>：内容块自己用 <c>MaxWidth</c> 限宽，
    /// 由它自己的 <c>HorizontalAlignment=Center</c> 居中，容器侧要放开拉伸。
    /// </summary>
    HorizontalAlignment HorizontalContent = HorizontalAlignment.Left,
    /// <summary>
    /// 能不能用捏合 / Ctrl+滚轮缩放（XAML 的 <c>ZoomMode</c>，官方默认 <c>Disabled</c>）。
    /// </summary>
    /// <remarks>
    /// <b>开 <c>Enabled</c> 之前先想清楚内容是什么</b>：缩放只作用在
    /// <c>Content</c> 这一个子元素上，而缩放后的尺寸由它自己的测量决定——
    /// 内容是"按可用宽度铺开"的面板时，放大只会让它溢出、缩小才会真的变小。
    /// 官方 Gallery 里那一档演示的是缩放<b>图片</b>，不是缩放面板。
    /// </remarks>
    ZoomMode Zoom = ZoomMode.Disabled) : Element;

/// <summary>
/// WinUI 3 ScrollView 容器（官方 reactor.api.txt:170）。
/// UWP/WinUI 2 没有 ScrollView 控件，这里用占位 record，让调用点能编过。
/// 行为层偏离：Handler 层会用 ScrollViewer 替代，部分属性（ContentOrientation / AnchorRatio）不生效。
/// </summary>
public sealed record ScrollViewElement(Element? Child = null, Action? OnViewChanged = null) : Element;

/// <summary>
/// 应用顶栏（官方记录体 <c>Element.cs:5117-5345</c>，公开成员面 <c>:5121-5191</c>，
/// 挂在 WinUI 3 的 <c>Microsoft.UI.Xaml.Controls.TitleBar</c> 上）。
/// </summary>
/// <remarks>
/// <para>
/// <b>这一族现在是有真实现的</b>，实现文件 <c>Internal/Handlers.TitleBar.cs</c>：
/// UWP 没有 <c>TitleBar</c> 那只控件，所以顶栏是<b>我们按官方模板自己搭的一行 Grid</b>——
/// 列序、列宽、字形、字号、边距逐项抄自
/// <c>microsoft-ui-xaml/controls/dev/TitleBar/TitleBar.xaml</c> 与
/// <c>TitleBar_themeresources.xaml</c>（<c>TitleBarCompactHeight=32</c>、
/// <c>TitleBarExpandedHeight=48</c>、图标 <c>16×16</c> + <c>Margin 0,0,16,0</c>、
/// 返回键 <c>\uE72B</c>、汉堡键 <c>\uE700</c>、键宽 <c>40</c> + <c>Margin 2</c> +
/// <c>FontSize 16</c>、左内缩 <c>2</c>、最小拖拽区 <c>48</c>）。
/// </para>
/// <para>
/// <b>默认值跟的是官方"元素侧"，不是控件侧</b>（2026-10-21 现读源生成器
/// <c>src/Reactor.Wrappers.Generator/WrapperGenerator.cs:478-495</c>：记录里的<b>非 nullable
/// 值类型</b>属性被提升成 <c>Unconditional</c>，走 <c>.OneWay</c> 每次挂载/更新<b>无条件写</b>进控件）。
/// 所以官方一个裸的 <c>TitleBar("x")</c> 写下去的是
/// <c>IsBackButtonVisible=false</c>、<c>IsBackButtonEnabled=false</c>、
/// <c>IsPaneToggleButtonVisible=false</c>——<b>两个按钮都不出现</b>：
/// 那三条在记录里就是三个无初始化的 <c>bool</c>（<c>:5122/:5123/:5125</c>，C# 默认 <c>false</c>），
/// 而它们一旦落到控件上，控件自己那份 DP 默认值就被这次无条件写入盖掉了
/// （DP 默认值本身在 <c>TitleBar.idl</c> 与生成属性表里，本次现读没取到，
/// 也不影响结论——结论只由"元素侧写了 false"决定）。这里三个默认值因此全写成 <c>false</c>：
/// 想要返回键必须 <c>.BackButtonVisible(true).BackButtonEnabled(true)</c> 两条都给，
/// 只给前一条在官方那边得到的是<b>一个禁用的返回键</b>，我们照抄这个结果、不"顺手修好"。
/// 本库这一族<b>原先</b>写的是 <c>true/true/true</c>，那是"看着像、画出来不一样"的错位。
/// </para>
/// <para>
/// <b>成员面比官方少两条，且是刻意的</b>（口径：接不了的一律不声明，让调用点在编译期就挂，
/// 不许用空转的旋钮顶数）：
/// <list type="bullet">
/// <item><description><c>AutoRefreshDragRegions</c>——官方那条的语义是"每次布局重算拖拽区"
/// （WinApp SDK ≥ 2.1.3，控件自己算、把可交互子件从拖拽区里排除）。UWP 的
/// <c>Window.Current.SetTitleBar(元素)</c> 指定的就是<b>那一个元素</b>的区域，
/// 没有"重算"这件事可做：我们把拖拽区做成一行 Grid 里<b>最底层的兄弟 Border</b>
/// （可交互槽位盖在它上面、纯展示的图标与标题 <c>IsHitTestVisible=false</c> 落回它上面），
/// 区域天然跟着布局走 ⇒ 这个开关在 UWP <b>没有落点</b>，不声明。</description></item>
/// <item><description><c>SuppressIcon</c> 与 <c>.NoIcon()</c>——官方需要它，是因为顶栏默认会
/// <b>继承窗口图标</b>（<c>TitleBarIconDefault.cs</c> 那 826 行的链条：
/// <c>WindowSpec.Icon</c> → <c>Assets\AppIcon.ico</c> 约定）。UWP 没有窗口图标这个概念，
/// 而本库的 <c>WindowSpec.Icon</c> 同样因"要 <c>WM_SETICON</c>/<c>AppWindow.SetIcon</c>"
/// 没声明（<c>Hosting/WindowSpec.cs:29</c>）⇒ 我们这边默认就没有图标，
/// "显式声明不要图标"改不出任何可观察结果 = 假旋钮，不声明。</description></item>
/// </list>
/// </para>
/// <para>
/// <b><see cref="HeightOption"/> 只接得住一半</b>：官方那一族改的是<b>两处</b>——系统 caption
/// 高度（<c>AppWindow.TitleBar.PreferredHeightOption</c>）与控件自身高度，因为
/// "WinUI 的 TitleBar 控件不跟着 caption 走，只设一边就会看到两边不一致"
/// （<c>Element.cs:5141-5148</c>）。UWP 这边 <c>CoreApplicationViewTitleBar.Height</c>
/// 是<b>只读</b>的（写它就是 <c>CS0200</c>，2026-10-21 编译探针实测），caption 高度动不了；
/// 所以只有<b>自身高度</b>那半接得上：<c>Tall</c> → 48，其余 → <c>double.NaN</c>
/// （与官方 <c>Element.cs:5318-5321</c> 那个"没有 owning window 时只按元素声明走"的分支同形）。
/// <c>Collapsed</c> 因此与 <c>Standard</c> 在 UWP 不可区分——那半件事本来就落在接不到的 caption 上。
/// 作者显式 <c>.Height(...)</c> 仍然盖过这里（协调器的 <c>ApplyModifiers</c> 在 handler 之后跑，
/// <c>Reconciler.cs:243 → :253</c>，与官方"modifiers 赢"同序）。
/// </para>
/// <para>
/// <b><see cref="PreferredTheme"/> 是近似落点</b>：官方写的是
/// <c>AppWindow.TitleBar.PreferredTheme</c> 这一个开关；UWP 只有
/// <c>ApplicationViewTitleBar</c> 那一组可写 <c>Color?</c>（<c>WindowSpec.cs:38-40</c> 记过这条），
/// 所以这里按明暗<b>凑出</b>同一组按钮配色：唯一写入点是
/// <c>Hosting/ReactorApplication.cs</c> 的 <c>ApplyCaptionColors(bool dark)</c>（:394），
/// 枚举值折成深浅布尔的是同文件的 <c>CaptionIsDark</c>。
/// 多条顶栏同时挂载时"最后声明者赢、它走了下一个接手"这套簿记照官方
/// <c>ReactorWindow.cs:2030-2062</c>（<c>CurrentElementTitleBarTheme</c> 从表尾往前扫 =
/// 最近那条活的声明赢；<c>SetElementTitleBarTheme</c> 的两条早退 :2053-2055）搬。
/// </para>
/// </remarks>
public sealed record TitleBarElement(
    string Title,
    Action? OnBackRequested = null,
    Action? OnPaneToggleRequested = null,
    Element? Content = null,
    Element? RightHeader = null,
    /// <summary>
    /// 前导槽的图标。官方把这一项声明成 <c>IconData?</c>（<c>Element.cs:5181</c>），
    /// 我们原先写成 <c>object?</c> 那个"占位"注释是假的——本库早有这一族数据
    /// （<c>Core/IconData.cs</c>），写成 <c>object</c> 只是放弃了类型检查。
    /// 物化走 <c>Core.IconElement</c> + 一个 16×16 的 <c>Viewbox</c>，
    /// 与官方 <c>PART_Icon</c> 同一个形状。
    /// </summary>
    Microsoft.UI.Reactor.Core.IconData? Icon = null,
    WindowTitleBarHeight? HeightOption = null,
    WindowTitleBarTheme? PreferredTheme = null,
    bool IsBackButtonEnabled = false,
    bool IsBackButtonVisible = false,
    bool IsPaneToggleButtonVisible = false,
    string? Subtitle = null) : Element;

/// <summary>
/// 表单字段包装器（官方 reactor.api.txt:2697-2708）。
/// 把输入控件包一层，带标签、必填标记、描述/错误区。
/// </summary>
public sealed record FormFieldElement(
    Element Content,
    string? Label = null,
    bool Required = false,
    string? Description = null,
    string? FieldName = null,
    ShowWhen ShowWhen = ShowWhen.WhenTouched) : Element;
