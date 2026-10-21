using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using MuxControls = Microsoft.UI.Xaml.Controls;

namespace Microsoft.UI.Reactor;

/// <summary>
/// DSL 入口：using static Microsoft.UI.Reactor.Factories;
/// 工厂方法只产出 Element 记录（虚拟树），不创建真实控件。
/// </summary>
/// <remarks>对齐官方 Microsoft.UI.Reactor：partial 静态类，方法名/参数名尽量一致。</remarks>
public static partial class Factories
{
    public static TextBlockElement TextBlock(string content) => new(content);

    /// <summary>
    /// 模板向工厂的 <c>header:</c> 参数落进记录时用的包装：<b>字符串 → 一个文本元素</b>。
    /// </summary>
    /// <remarks>
    /// 存在的唯一理由是这两处默认值不是同一件事：官方记录上的
    /// <c>NavigationViewElement.Header</c> 是 <c>Element?</c>，而本仓的模板向工厂
    /// <c>NavigationView(..., header: "…")</c> 收的是 <c>string</c>（历史调用点全在这一族上，
    /// 见 <c>docs/parity/api-gap.md</c>）。直接在工厂里写 <c>Header = header</c>
    /// 就成了 <c>CS0029</c>，所以在这里过一次<b>唯一的</b>转换点——
    /// 记录本身不给 <c>string</c> 重载，免得"两种类型都能写"变成第二条真相。
    /// </remarks>
    internal static Element? HeaderText(string? header) =>
        header is null ? null : new TextBlockElement(header);

    // 文本斜坡工厂：官方分两条路做，这里也照两条路做（不是"先给裸 TextBlock"）。
    //
    // ① 字面量那条路——官方 src/Reactor/Elements/Dsl.cs:79-120：
    //    Heading = FontSize 28 + Weight 700 + HeadingLevel Level1，
    //    SubHeading = 20 + 600 + Level2，Caption = 12。三条都写死数字，不碰样式键。
    // ② 样式键那条路——官方 src/Reactor/Elements/Factories.NamedStyles.cs:41-70：
    //    Title / Subtitle / Body / BodyStrong / BodyLarge / TitleLarge / Display
    //    各自 .ApplyStyle("XxxTextBlockStyle")。我们这条已经等价：StyleKey 由
    //    StyleSheet.Resolve 先查自定义表、再落到 Application.Current.Resources
    //    （ResourceDictionary 自己遍历 MergedDictionaries，XamlControlsResources 里的
    //    WinUI 样式因此能命中）。
    //
    // 【键存在性，本机取证】把 Microsoft.UI.Xaml 2.8.7 的 NuGet 包里的
    // tools/AppX/x64/Release/Microsoft.UI.Xaml.2.8.appx 解出 resources.pri（10.6 MB）
    // 按 UTF-16 扫这些键：Base/Caption/Body/BodyStrong/Subtitle/Title/TitleLarge/Display
    // 八个**在**；**BodyLargeTextBlockStyle 与 HeaderTextBlockStyle 不在**。
    // 所以 BodyLarge 额外兜一条 .FontSize(18)（官方 XML 文档写的就是"18px regular body text"），
    // 行高一类的其余差别仍然没有——这一条属于"能补的补到、补不全的明说"，
    // 真机仍要验样式确实命中（无头面只能验到键与写法）。
    public static TextBlockElement Body(string content) =>
        TextBlock(content).ApplyStyle("BodyTextBlockStyle");
    public static TextBlockElement BodyLarge(string content) =>
        TextBlock(content).ApplyStyle("BodyLargeTextBlockStyle").FontSize(18);
    public static TextBlockElement BodyStrong(string content) =>
        TextBlock(content).ApplyStyle("BodyStrongTextBlockStyle");
    public static TextBlockElement Caption(string content) =>
        TextBlock(content).FontSize(12);
    public static TextBlockElement Display(string content) =>
        TextBlock(content).ApplyStyle("DisplayTextBlockStyle");
    public static TextBlockElement Heading(string content) =>
        TextBlock(content)
            .FontSize(28)
            .FontWeight(new Windows.UI.Text.FontWeight(700))
            .HeadingLevel(Windows.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
    public static TextBlockElement SubHeading(string content) =>
        TextBlock(content)
            .FontSize(20)
            .FontWeight(new Windows.UI.Text.FontWeight(600))
            .HeadingLevel(Windows.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
    public static TextBlockElement Subtitle(string content) =>
        TextBlock(content).ApplyStyle("SubtitleTextBlockStyle");
    public static TextBlockElement Title(string content) =>
        TextBlock(content).ApplyStyle("TitleTextBlockStyle");
    public static TextBlockElement TitleLarge(string content) =>
        TextBlock(content).ApplyStyle("TitleLargeTextBlockStyle");

    /// <summary>
    /// 官方 <c>Card(child)</c> 命名样式工厂（对齐 Factories.NamedStyles.cs:28）：
    /// 一个带卡片背景、1px 卡片描边、8 圆角、16 内边距的 <see cref="BorderElement"/>。
    /// 背景/描边走 <see cref="ThemeRef"/> 活引用，切 Light/Dark 即跟随；
    /// 任何预设都能链式覆盖：<c>Card(child).Padding(24).CornerRadius(16)</c>。
    /// </summary>
    public static BorderElement Card(Element child) =>
        Border(child)
            .Background(Theme.CardBackground)
            .WithBorder(Theme.CardStroke, thickness: 1)
            .CornerRadius(8)
            .Padding(16);

    public static ButtonElement Button(string label, Action? onClick = null) =>
        new(label, onClick);

    /// <summary>
    /// 任意内容的按钮（XAML 里 <c>&lt;Button&gt;&lt;StackPanel&gt;…&lt;/StackPanel&gt;&lt;/Button&gt;</c>
    /// 那一种）。带图标的按钮走这个重载。
    /// </summary>
    public static ButtonElement Button(Element content, Action? onClick = null) =>
        new(string.Empty, onClick) { Content = content };

    public static StackElement VStack(params Element?[] children) =>
        new(Orientation.Vertical, FilterChildren(children));

    public static StackElement VStack(double spacing, params Element?[] children) =>
        new(Orientation.Vertical, FilterChildren(children)) { Spacing = spacing };

    public static StackElement HStack(params Element?[] children) =>
        new(Orientation.Horizontal, FilterChildren(children));

    public static StackElement HStack(double spacing, params Element?[] children) =>
        new(Orientation.Horizontal, FilterChildren(children)) { Spacing = spacing };

    /// <param name="isIconVisible">左侧等级图标显不显示（默认显示）。</param>
    /// <param name="title">标题（消息上方那行加粗的短句），不给就是不显示。</param>
    /// <param name="isClosable">能不能被用户关掉（右上角 ×），官方默认 <c>false</c>。</param>
    /// <param name="isOpen">
    /// 初始开合。<b>种子值</b>：只在挂载时写一次，之后归控件自己——
    /// 用户关掉之后不会被下一轮重渲染重新打开。
    /// </param>
    public static InfoBarElement InfoBar(
        string message,
        MuxControls.InfoBarSeverity severity = MuxControls.InfoBarSeverity.Informational,
        bool isIconVisible = true,
        string? title = null,
        bool isClosable = false,
        bool isOpen = true) =>
        new(message, severity)
        {
            IsIconVisible = isIconVisible,
            Title = title,
            IsClosable = isClosable,
            IsOpen = isOpen,
        };

    /// <summary>嵌入一个无 props 的子组件。</summary>
    public static ComponentElement Component<T>() where T : Component, new() =>
        new(typeof(T));

    /// <summary>嵌入一个带 props 的子组件。</summary>
    public static ComponentElement<TProps> Component<T, TProps>(TProps props)
        where T : Component<TProps>, new() =>
        new(typeof(T), props);

    /// <summary>
    /// 内联函数组件，<b>父级每渲染一轮就重渲染一轮</b>（不做记忆化），但保留自己的 hook 作用域。
    /// 对齐官方 <c>Elements/Dsl.cs:1240</c>（<c>RenderEachTime(ctx =&gt; …)</c>，spec 033 §4）。
    /// </summary>
    /// <remarks>
    /// 官方这个名字是<b>刻意改的</b>：它原先叫 <c>Func(…)</c>，官方
    /// <c>samples/CommandingDemo/App.cs:143-147</c> 的注释写着"migrated from
    /// <c>Func(...)</c> to <c>RenderEachTime(...)</c>"，理由是"让读者一眼看出这是
    /// 主动选择每轮重算，而不是漏写了依赖数组的 memo"（官方 <c>Dsl.cs:1229-1239</c> 的
    /// remarks 同句）。所以本仓只提供 <c>RenderEachTime</c>，<b>不提供 <c>Func</c> 别名</b>——
    /// 加了等于把官方刚淘汰的那个歧义写法又请回来。
    /// </remarks>
    public static FuncElement RenderEachTime(Func<Core.RenderContext, Element> render) => new(render);

    /// <summary>
    /// 记忆化的内联函数组件：依赖不变则跳过重渲染。
    /// 对齐官方 <c>Elements/Dsl.cs:1177</c>（<c>Memo(ctx =&gt; …, dep1, dep2)</c>）。
    /// </summary>
    /// <remarks>
    /// 空数组归一成 <b>null</b> 是官方工厂那行的语义（<c>dependencies.Length == 0 ? null : dependencies</c>），
    /// 不是随手写的：<c>Memo(f)</c> 与 <c>Memo(f, [])</c> 因此同义，都是"只渲染一次 +
    /// 之后只响应自己的状态"；判定侧见 <c>Reconciler.PatchComponent</c> 的 memo 闸门。
    /// <para>
    /// 官方还有一个 <c>Memo(key, () =&gt; …)</c> 重载（产出 <c>KeyedMemoElement</c>，issue #327），
    /// <b>本批没有</b>：它依赖虚拟化容器里那份按 key 的 LRU，UWP 侧那条路要先在
    /// <c>Internal/NativeElementFactory.cs</c> 那层立起来。理由记在 <c>Core/MemoElement</c> 的 remarks。
    /// </para>
    /// </remarks>
    public static MemoElement Memo(
        Func<Core.RenderContext, Element> render,
        params object?[] dependencies) =>
        new(render, global::Reactor.Uwp.Internal.InlineComponentPolicy.NormalizeDependencies(dependencies));

    public static TextBoxElement TextBox(
        Optional<string> value = default,
        Action<string>? onChanged = null,
        string? placeholderText = null,
        string? header = null,
        bool? acceptsReturn = null,
        bool? isSpellCheckEnabled = null,
        int? maxLength = null,
        bool? isReadOnly = null) =>
        new(value, onChanged, placeholderText)
        {
            Header = header,
            AcceptsReturn = acceptsReturn,
            IsSpellCheckEnabled = isSpellCheckEnabled,
            MaxLength = maxLength,
            IsReadOnly = isReadOnly,
        };

    public static CheckBoxElement CheckBox(
        Optional<bool?> isChecked = default,
        Action<bool>? onIsCheckedChanged = null,
        string? label = null) =>
        new(isChecked, onIsCheckedChanged, label);

    public static SliderElement Slider(
        Optional<double> value = default,
        double min = 0,
        double max = 100,
        Action<double>? onValueChanged = null,
        string? header = null,
        Orientation orientation = Orientation.Horizontal,
        double? stepFrequency = null,
        double? tickFrequency = null,
        TickPlacement? tickPlacement = null,
        SliderSnapsTo? snapsTo = null,
        bool? isThumbToolTipEnabled = null,
        bool isDirectionReversed = false) =>
        new(value, min, max, onValueChanged)
        {
            Header = header,
            Orientation = orientation,
            StepFrequency = stepFrequency,
            TickFrequency = tickFrequency,
            TickPlacement = tickPlacement,
            SnapsTo = snapsTo,
            IsThumbToolTipEnabled = isThumbToolTipEnabled,
            IsDirectionReversed = isDirectionReversed,
        };

    // 默认值必须与 ScrollViewerElement 一致（横向 Disabled）：工厂与元素两处
    // 默认值不一致会让"默认构造"的行为随调用点漂移——曾经这里默认 Auto，
    // 于是页面型滚动容器又退化成用无限宽测量内容，卡片宽度随最宽子项漂移。
    public static ScrollViewerElement ScrollViewer(
        Element? child = null,
        ScrollBarVisibility horizontalScrollBar = ScrollBarVisibility.Disabled,
        ScrollBarVisibility verticalScrollBar = ScrollBarVisibility.Auto,
        ScrollMode horizontalScroll = ScrollMode.Enabled,
        ScrollMode verticalScroll = ScrollMode.Enabled,
        HorizontalAlignment horizontalContent = HorizontalAlignment.Left,
        ZoomMode zoom = ZoomMode.Disabled) =>
        new(child, horizontalScrollBar, verticalScrollBar, horizontalScroll, verticalScroll, horizontalContent, zoom);

    /// <summary>
    /// ScrollView 工厂（官方 reactor.api.txt:170）。
    /// UWP/WinUI 2 没有 ScrollView 控件（那是 WinUI 3 的新控件），这里用 ScrollViewerElement 占位。
    /// 行为层偏离：运行时用的是 ScrollViewer，不是真正的 ScrollView。
    /// </summary>
    public static ScrollViewElement ScrollView(Element? child = null) =>
        new(child);

    // ── 窗口标题栏工厂（官方 reactor.api.txt:197）───────────────

    /// <summary>
    /// 窗口顶栏工厂（官方 <c>Dsl.cs:844-847</c>，形状逐字一致：<c>new(title)</c>，
    /// 其余成员一律留给 fluent / <c>with</c>）。
    /// </summary>
    /// <remarks>
    /// UWP 没有 WinUI 3 那只 <c>TitleBar</c> 控件，这一行是<b>我们按官方模板自己搭的</b>
    /// （<c>Internal/Handlers.TitleBar.cs</c>）；接不到的部分（系统 caption 高度、
    /// 窗口图标继承、<c>AutoRefreshDragRegions</c>）逐项记在
    /// <see cref="TitleBarElement"/> 的注释里，不在这句"能编过"里糊过去。
    /// </remarks>
    public static TitleBarElement TitleBar(string title) =>
        new(title);

    // ── Flex 布局工厂（官方 reactor.api.txt:41-42）───────────────

    /// <summary>
    /// Flex 行布局（主轴水平）。返回 FlexElement 数据记录。
    /// UWP 侧没有 FlexPanel 平台控件，行为层偏离：只是数据记录，没有真正的 Yoga 布局计算。
    /// </summary>
    public static FlexElement FlexRow(params Element[] children) => new(children);

    /// <summary>
    /// Flex 列布局（主轴垂直）。返回 FlexElement 数据记录。
    /// UWP 侧没有 FlexPanel 平台控件，行为层偏离：只是数据记录，没有真正的 Yoga 布局计算。
    /// </summary>
    public static FlexElement FlexColumn(params Element[] children) => new(children);

    /// <summary>
    /// Flex 容器（默认列方向）。对齐官方 <c>Flex(params Element?[])</c>（Dsl.cs:651）。
    /// 行为层偏离：同上，宿主在 #15。
    /// </summary>
    public static FlexElement Flex(params Element[] children) => new(children);

    /// <summary>
    /// 指定主轴方向的 Flex 容器。对齐官方 <c>Flex(FlexDirection, params Element?[])</c>（Dsl.cs:662）。
    /// </summary>
    public static FlexElement Flex(Microsoft.UI.Reactor.Layout.FlexDirection direction, params Element[] children) =>
        new(children) { Direction = direction };

    // ── 组合子（对齐官方 Dsl） ─────────────────────────────────

    /// <summary>不渲染任何内容的哨兵元素。</summary>
    public static EmptyElement Empty() => EmptyElement.Instance;

    /// <summary>
    /// 一组子元素。<b>它有两种落法，取决于它被用在哪个位置</b>——这一点必须读清楚，
    /// 否则会写出"看着对、跑起来全叠在一起"的界面。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>作为一整棵树的根 / 直接返回时</b>：渲染成一层<b>裸 Grid</b>，
    /// 所有子元素落在同一个格子 (0,0) 上<b>互相覆盖</b>。这正是 MainPage 那块
    /// 自绘标题栏压在内容区上面要的效果。
    /// </para>
    /// <para>
    /// <b>作为别人的子项传进另一个容器时</b>：会被 <c>FilterChildren</c>
    /// <b>摊平</b>——它那几个子元素直接变成父容器的子元素，不再多套一层 Grid。
    /// <see cref="ForEach{T}(IEnumerable{T}, Func{T, Element?})"/> 正是靠这条
    /// 把 N 个映射结果变成父容器的 N 个子项（列表的 N 项），而不是"一个装着
    /// N 个互相重叠子元素的 Grid"。
    /// </para>
    /// <para>
    /// 摊平之前 <c>VStack(20, ForEach(cats, Section))</c> 拿到的是 1 个 Grid，
    /// 里面 N 个分区全叠在 (0,0)；<c>GridView(ForEach(items, Card))</c> 更是只有
    /// <b>1 项</b>——选中下标永远是 0。这两种都是寂静的错误：编译得过、
    /// 也不抛异常，只是界面不对。
    /// </para>
    /// </remarks>
    public static GroupElement Group(params Element?[] children) =>
        new(FilterChildren(children));

    /// <summary>条件成立才渲染，否则返回 Empty。</summary>
    public static Element When(bool condition, Func<Element> then) =>
        condition ? then() : EmptyElement.Instance;

    /// <summary>条件渲染，可带 else 分支。</summary>
    public static Element If(bool condition, Func<Element> then, Func<Element>? otherwise = null) =>
        condition ? then() : (otherwise?.Invoke() ?? EmptyElement.Instance);

    /// <summary>
    /// 把集合映射成一组子元素。<b>传进容器后会被摊平成 N 个子项</b>
    /// （见 <see cref="Group"/> 的说明：这一步不做，`VStack` 里会互相覆盖、
    /// 列表里会只剩 1 项）。
    /// </summary>
    public static GroupElement ForEach<T>(IEnumerable<T> items, Func<T, Element?> render) =>
        new(FilterChildren(items.Select(render).ToArray()));

    /// <summary>把集合映射成一组子元素（带索引）。同样会被摊平。</summary>
    public static GroupElement ForEach<T>(IEnumerable<T> items, Func<T, int, Element?> render) =>
        new(FilterChildren(items.Select(render).ToArray()));

    // ── Thickness 助手（对齐官方 Factories.Thick） ─────────────

    public static Thickness Thick(double uniform) => new(uniform);

    public static Thickness Thick(double horizontal, double vertical) =>
        new(horizontal, vertical, horizontal, vertical);

    public static Thickness Thick(double left, double top, double right, double bottom) =>
        new(left, top, right, bottom);

    /// <summary>
    /// 过滤掉 null 子元素，并把<see cref="GroupElement"/>摊平一层
    /// （官方 FilterChildren 只做前半件事）。
    /// </summary>
    /// <remarks>
    /// <b>为什么要摊平。</b><c>Group</c> 渲染成的是一层裸 Grid：它作为一整棵树的
    /// 根时是"覆盖容器"（MainPage 的自绘标题栏就靠它），但作为<b>子项</b>传进来时
    /// 谁要的都不是"再套一层 Grid"——要的是它那几个子元素本身。
    /// 不摊平的后果是寂静的：<c>VStack(8, ForEach(...))</c> 里 N 个元素全叠在
    /// Grid 的 (0,0)，<c>ListView(ForEach(...))</c> 更是只拿到 <b>1 项</b>，
    /// 选中下标永远是 0。编译得过、不抛异常、只是界面不对——这种错误最难发现，
    /// 所以摊平放在这里（唯一的子项入口），而不是指望每个调用点记得展开。
    /// </remarks>
    private static IReadOnlyList<Element?> FilterChildren(Element?[] children)
    {
        var result = new List<Element?>(children.Length);

        foreach (var child in children)
        {
            switch (child)
            {
                case null:
                    break;

                // 摊平是递归的：Group 套 Group（ForEach 里再 ForEach）也要摊到底，
                // 否则套两层又变回那个重叠的 Grid。
                case GroupElement group:
                    result.AddRange(Flatten(group.Children));
                    break;

                default:
                    result.Add(child);
                    break;
            }
        }

        return result;
    }

    private static IEnumerable<Element?> Flatten(IEnumerable<Element?> children)
    {
        foreach (var child in children)
        {
            switch (child)
            {
                case null:
                    break;

                case GroupElement group:
                    foreach (var inner in Flatten(group.Children))
                    {
                        yield return inner;
                    }

                    break;

                default:
                    yield return child;
                    break;
            }
        }
    }
}
