using System;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Documents;
using Windows.UI.Xaml.Media;

namespace Microsoft.UI.Reactor;

// ─────────────────────────────────────────────────────────────────────────────
// 富文本一族：形状照搬官方 `src/Reactor/Core/Element.cs:2964-3128`
// （RichTextBlockElement / RichTextParagraph / abstract RichTextInline /
//  RichTextRun / RichTextHyperlink / RichTextLineBreak / RichTextInlineUIContainer），
// 渲染在 `Internal/Handlers.Text.cs`，结构化相等在 `Internal/RichTextCompare.cs`
// （官方 ParagraphsEqual / ParagraphEqual / ParagraphPropertiesEqual /
//  RichTextInlineTextPropertiesEqual / RichTextInlineEqual 那五条的对应物）。
//
// 【为什么把原来那套 Element 子树废掉】旧形状是
// `RichTextBlockElement(IReadOnlyList<Element?> Blocks)` +
// `RichParagraphElement` / `RichRunElement` 两个 Element，段与行内片段本身是虚拟元素、
// 走 Reconciler 的 UIElement 约定——而官方明说这三样<b>不是 UIElement</b>
// （流文档对象 <c>Block</c> / <c>Inline</c>，见官方 `Handlers` 同款注释），所以官方把
// 它们做成<b>裸记录树</b>，由 `Reconciler.RebuildRichTextBlocks` 增量消费。
// 两边模型不同，迁过来的代码 `new RichTextParagraph([...])`、
// `Run("x") with { IsBold = true }` 就装不进去。
// 只在旧类型上挂一个不渲染的基类当别名＝半截占位（`docs/official-parity.md` §C5
// 明令禁止的那种），所以这一族按官方重塑：旧的两个 Element 类型连同 `Blocks` 一起退场。
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// 富文本容器，对应 <c>RichTextBlock</c>：多个段落、段内多个不同样式的行内片段。
/// </summary>
/// <remarks>
/// <b>为什么不用一串 <c>TextBlock</c> 拼。</b>语法高亮这种"一行里多段异色文本"的场景，
/// 用 <c>TextBlock</c> 只能靠多个 <c>TextBlock</c> 横向排列 + 手工折行，文本可选、
/// 可复制、可按 TAB 顺序聚焦这些能力一个都拿不到。而 <c>RichTextBlock</c> 是原生为此
/// 设计的控件：<c>Paragraph.Inlines</c> 里每个 <c>Run</c> 各自带
/// <c>FontFamily</c> / <c>Foreground</c>，文本流出读者读到的就是一段连续可选择文本。
/// <para>
/// 因此这里做的<b>只是把原生对象树描述成记录</b>，一个字都没有自己绘制。
/// </para>
/// <para>
/// 内容有两种给法，两种都真渲染：给 <see cref="Text"/> 是一整块纯文本，
/// 给 <see cref="Paragraphs"/> 是逐段逐片段的富结构。官方两者都支持
/// （<c>Elements/Dsl.cs:1886</c> 的 <c>RichTextBlock(RichTextParagraph[])</c>
/// 与 <c>RichTextBlock(string)</c>）。
/// </para>
/// <para>
/// <b><c>Text</c> 是不可空 <c>string</c>，与官方逐字相同</b>（<c>Core/Element.cs:2966</c>）。
/// 本库第一版这里写的是 <c>string?</c>，看着更宽松，其实是<b>单向</b>的：
/// 传 <c>null</c> 或传一个可空串在这边能编，在官方那边就吃一条 CS8604——
/// 而"两边都能原样搬"正是这一族存在的理由，所以按官方收窄。
/// 渲染端那几处 <c>next.Text ?? string.Empty</c> 照抄不动（官方自己也是这么写的防御性
/// 一笔，<c>Reconciler.Update.cs:591</c>），它只是不让空串意外变成 <c>null</c> 文本。
/// </para>
/// </remarks>
public record RichTextBlockElement(string Text) : Element
{
    public double? FontSize { get; init; }
    public FontFamily? FontFamily { get; init; }
    public FontWeight? FontWeight { get; init; }
    public FontStyle? FontStyle { get; init; }
    public FontStretch? FontStretch { get; init; }
    public Brush? Foreground { get; init; }

    /// <summary>富结构内容；为 <c>null</c> 时按 <see cref="Text"/> 渲染成一节纯文本。</summary>
    public RichTextParagraph[]? Paragraphs { get; init; }

    /// <summary>
    /// 是否允许选中文本（XAML 的 <c>IsTextSelectionEnabled</c>）。
    /// </summary>
    /// <remarks>
    /// 官方默认 <c>false</c>，本库的工厂与渲染同样默认关——但<b>代码块</b>必须能选：
    /// 那是"展示源码"这个功能的一半，另一半是复制。见 <c>Factories.Text.cs</c> 的
    /// <c>CodeBlock</c>。
    /// </remarks>
    public bool IsTextSelectionEnabled { get; init; }

    public TextWrapping? TextWrapping { get; init; }

    /// <summary>超过这个行数就按 <see cref="TextTrimming"/> 裁。0（默认）＝不限。</summary>
    public int MaxLines { get; init; }

    public double? LineHeight { get; init; }
    public TextAlignment? TextAlignment { get; init; }
    public TextAlignment? HorizontalTextAlignment { get; init; }
    public TextTrimming? TextTrimming { get; init; }

    /// <summary>字距，单位是 1/1000 em。默认 0。</summary>
    public int CharacterSpacing { get; init; }

    public TextDecorations? TextDecorations { get; init; }
    public LineStackingStrategy? LineStackingStrategy { get; init; }
    public double? TextIndent { get; init; }
    public TextLineBounds? TextLineBounds { get; init; }
    public TextReadingOrder? TextReadingOrder { get; init; }
    public bool? IsTextScaleFactorEnabled { get; init; }
    public bool? IsColorFontEnabled { get; init; }
    public OpticalMarginAlignment? OpticalMarginAlignment { get; init; }
    public SolidColorBrush? SelectionHighlightColor { get; init; }
}

/// <summary>
/// 富文本的一个段落，对应文档对象 <c>Paragraph</c>。
/// </summary>
/// <remarks>
/// <b>它不是 <see cref="Element"/></b>——段与行内片段是流文档对象（<c>Block</c> /
/// <c>Inline</c>），不是 <c>UIElement</c>，所以不走 <c>Reconciler</c> 那条输入输出约定，
/// 由 <c>RichTextBlockHandler</c> 在 <c>RichTextBlock</c> 内部按位 patch。
/// 官方同款（<c>Core/Element.cs:3015</c>）：这一层带自己的排版与文字外观，
/// 子级通过 <paramref name="Inlines"/> 传入。
/// </remarks>
public record RichTextParagraph(RichTextInline[] Inlines)
{
    public Thickness? Margin { get; init; }

    /// <summary>首行缩进（XAML 的 <c>Paragraph.TextIndent</c>）。</summary>
    public double? TextIndent { get; init; }

    public TextAlignment? TextAlignment { get; init; }
    public TextAlignment? HorizontalTextAlignment { get; init; }
    public double? LineHeight { get; init; }
    public LineStackingStrategy? LineStackingStrategy { get; init; }
    public double? FontSize { get; init; }

    /// <summary>字体族名（官方这一层就是 <c>string?</c>，不是 <c>FontFamily</c> 对象）。</summary>
    public string? FontFamily { get; init; }

    public FontWeight? FontWeight { get; init; }
    public FontStyle? FontStyle { get; init; }
    public FontStretch? FontStretch { get; init; }
    public Brush? Foreground { get; init; }
    public int? CharacterSpacing { get; init; }
    public TextDecorations? TextDecorations { get; init; }
    public bool? IsTextScaleFactorEnabled { get; init; }
    public string? Language { get; init; }
}

/// <summary>
/// 富文本行内片段的基类，对应文档对象 <c>Inline</c>。
/// </summary>
/// <remarks>
/// 官方 <c>Core/Element.cs:3035</c> 的 <c>abstract record RichTextInline</c>：
/// 文字外观挂在这里（<c>Run</c> 与 <c>Hyperlink</c> 共用），片段自己的内容挂在派生类型上。
/// 本库按同一个分法——渲染时这十条逐条写进原生文档对象。
/// </remarks>
public abstract record RichTextInline
{
    public double? FontSize { get; init; }
    public string? FontFamily { get; init; }
    public FontWeight? FontWeight { get; init; }
    public FontStyle? FontStyle { get; init; }
    public FontStretch? FontStretch { get; init; }
    public Brush? Foreground { get; init; }
    public int? CharacterSpacing { get; init; }
    public TextDecorations? TextDecorations { get; init; }
    public bool? IsTextScaleFactorEnabled { get; init; }
    public string? Language { get; init; }
}

/// <summary>
/// 一段同样式的文本，对应文档对象 <c>Run</c>。
/// </summary>
/// <remarks>
/// 语法高亮的最小单位就是它：一个 <c>Run</c> 一种前景色。
/// <see cref="RichTextInline.Foreground"/> 走
/// <see cref="ThemeResource.Brush(string)"/> 那种<b>活引用</b>画笔，切主题时颜色跟着变。
/// 官方同款 <c>Core/Element.cs:3049</c>：<see cref="IsBold"/> / <see cref="IsItalic"/> /
/// <see cref="IsStrikethrough"/> 是速记，与显式的 <c>FontWeight</c> / <c>FontStyle</c> /
/// <c>TextDecorations</c> 同时给了时按官方口径（<c>EffectiveFontWeight</c> 那三条：
/// 显式值赢，否则速记映射成 Bold / Italic / Strikethrough）。
/// </remarks>
public record RichTextRun(string Text) : RichTextInline
{
    public bool IsBold { get; init; }
    public bool IsItalic { get; init; }
    public bool IsStrikethrough { get; init; }
    public FlowDirection? FlowDirection { get; init; }
}

/// <summary>
/// 可点击 / 可导航的行内链接，对应文档对象 <c>Hyperlink</c>。
/// </summary>
/// <remarks>
/// <b>两种模式</b>（官方 issue #479 的形状，<c>Core/Element.cs:3072</c>）：
/// <list type="bullet">
///   <item><b>导航模式</b>：<see cref="OnClick"/> 为 <c>null</c> 时把
///   <see cref="NavigateUri"/> 写给原生 <c>Hyperlink</c>，点击交给系统打开。</item>
///   <item><b>点击模式</b>：<see cref="OnClick"/> 非空时只回调、<b>不</b>写
///   <see cref="NavigateUri"/>，于是平台不跳转。给"点开菜单 / 进入编辑态"这种
///   行内交互用，省得为一片文本单开一个 <c>UIElement</c>。</item>
/// </list>
/// </remarks>
public record RichTextHyperlink(string Text, Uri NavigateUri) : RichTextInline
{
    /// <summary>非空＝点击模式：只回调，不导航。</summary>
    public Action? OnClick { get; init; }

    public UnderlineStyle? UnderlineStyle { get; init; }
    public bool? IsTabStop { get; init; }
    public int? TabIndex { get; init; }
}

/// <summary>段内换行，对应文档对象 <c>LineBreak</c>。</summary>
public record RichTextLineBreak() : RichTextInline;

/// <summary>
/// 嵌在流文档里的真实控件，对应文档对象 <c>InlineUIContainer</c>。
/// </summary>
/// <remarks>
/// 官方 <c>Core/Element.cs:3121</c>（issue #480）的<b>两条路</b>：
/// <list type="bullet">
///   <item><b>Route A —— <see cref="Child"/>：</b>内嵌 UI 用 <see cref="Element"/>
///   声明式描述，交给 Reconciler 挂载，子级的钩子、事件、池化都按常规走。</item>
///   <item><b>Route B —— <see cref="Factory"/>：</b>由调用方给一个产原生
///   <see cref="FrameworkElement"/> 的委托，用于没有本库元素对应物的控件。
///   委托对 Reconciler 不透明，所以只有<b>委托本身换了身份</b>才重算；想保住
///   控件实例就传同一个委托引用。</item>
/// </list>
/// <see cref="Child"/> 与 <see cref="Factory"/> 只该给一个；都不给就是一个
/// 零尺寸空容器；两个都给时 <see cref="Child"/> 赢（与官方一致）。
/// </remarks>
public record RichTextInlineUIContainer : RichTextInline
{
    /// <summary>Route A：以内联方式挂载的虚拟元素。</summary>
    public Element? Child { get; init; }

    /// <summary>Route B：产原生控件的委托（逃生通道）。</summary>
    public Func<FrameworkElement>? Factory { get; init; }
}
