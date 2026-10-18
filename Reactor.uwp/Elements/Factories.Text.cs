using System;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace Microsoft.UI.Reactor;

/// <summary>
/// 富文本的工厂方法（<see cref="Factories"/> 的 partial 延续）。
/// </summary>
/// <remarks>
/// 这一族的名字与参数照搬官方 <c>src/Reactor/Elements/Dsl.cs</c> 的<b>八条</b>：
/// <c>RichTextBlock(string)</c>（<c>:130</c>）、<c>RichTextBlock(RichTextParagraph[])</c>
/// （<c>:1886</c>）、<c>Paragraph(params)</c>（<c>:1891</c>）、<c>Run(string)</c>
/// （<c>:1893</c>）、<c>Hyperlink(string, Uri)</c>（<c>:1895</c>）、
/// <c>Hyperlink(string, Action)</c>（<c>:1904</c>）、<c>InlineUI(Element)</c>
/// （<c>:1924</c>）、<c>InlineUI(Func)</c>（<c>:1935</c>）。返回的<b>是官方那些裸记录
/// 而不是 <see cref="Element"/></b>——段与行内片段是流文档对象，不是 <c>UIElement</c>。
/// <para>
/// <b>官方没有 <c>LineBreak()</c> 工厂</b>（这条是本批现读推翻的自我描述：头注原先把它列在
/// "照搬官方"里）。官方作者要换行就写 <c>new RichTextLineBreak()</c>，
/// 它自己的 <c>src/Reactor.Advanced/Markdown/MarkdownBuilder.cs:880</c> 就是这一形状。
/// 所以 <see cref="LineBreak"/> 与下面三条同属本库自有：
/// <see cref="CodeBlock"/>（官方没有"代码块"这个概念）、
/// <see cref="Paragraph(double, RichTextInline[])"/>、
/// <see cref="Run(string, Brush?, bool, bool)"/>。四条都<b>只加不改</b>：
/// 官方那八条的调用点形状一个都没动，所以官方代码搬进来照样能编。
/// </para>
/// </remarks>
public static partial class Factories
{
    /// <summary>
    /// 代码块字体族。<c>Consolas</c> 排在 <c>Cascadia Mono</c> 之后是刻意的：
    /// 老系统上前者一定在，后者未必。渲染端与 <see cref="CodeBlock"/> 共用这一个常量。
    /// </summary>
    internal const string MonoFontFamily = "Cascadia Mono, Consolas, Courier New";

    /// <summary>纯文本富文本块（官方 <c>RichTextBlock(string)</c>）。</summary>
    public static RichTextBlockElement RichTextBlock(string text) => new(text);

    /// <summary>
    /// 由段落数组组成的富文本块（官方 <c>Dsl.cs:1886</c>）。
    /// </summary>
    /// <remarks>
    /// 官方实现就是 <c>new("") { Paragraphs = paragraphs }</c>，这里保持一致：
    /// <c>Text</c> 给空串，内容全在 <c>Paragraphs</c> 上。
    /// </remarks>
    public static RichTextBlockElement RichTextBlock(RichTextParagraph[] paragraphs) =>
        new(string.Empty) { Paragraphs = paragraphs };

    /// <summary>
    /// 代码块样式的富文本：等宽字体 + <b>不自动折行</b> + 可选中。
    /// </summary>
    /// <remarks>
    /// 本库自有（官方无此工厂）。三样各有原因：等宽是给源码用的；
    /// <b>不自动折行</b>是因为高亮着色按逻辑 Token 切，一旦折行，读者的"行"和
    /// 源码的"行"就不再对应，长行交给外层 <c>ScrollViewer</c> 横向滚动；
    /// 可选中是因为"展示源码"这个功能的一半是让人复制走。
    /// </remarks>
    public static RichTextBlockElement CodeBlock(params RichTextParagraph[] paragraphs) =>
        new(string.Empty)
        {
            Paragraphs = paragraphs,
            FontFamily = new FontFamily(MonoFontFamily),
            TextWrapping = TextWrapping.NoWrap,
            IsTextSelectionEnabled = true,
        };

    /// <summary>一个段落（官方 <c>Dsl.cs:1891</c>）。每个参数成为段内一个行内片段。</summary>
    public static RichTextParagraph Paragraph(params RichTextInline[] inlines) => new(inlines);

    /// <summary>带首行缩进的段落（缩进走 XAML 的 <c>Paragraph.TextIndent</c>）。</summary>
    public static RichTextParagraph Paragraph(double textIndent, params RichTextInline[] inlines) =>
        new(inlines) { TextIndent = textIndent };

    /// <summary>
    /// 一段同样式的文本（官方 <c>Dsl.cs:1893</c> 的 <c>Run(string)</c>，
    /// 这里多带三个便利参数）。
    /// </summary>
    /// <remarks>
    /// <paramref name="foreground"/> 传 <see cref="ThemeResource.Brush(string)"/>
    /// 得到的是主题资源的<b>活引用</b>——切深浅色时颜色跟着走；
    /// 传 <c>new SolidColorBrush(color)</c> 则是写死的颜色。
    /// <paramref name="bold"/> / <paramref name="italic"/> 走官方的速记位
    /// <c>IsBold</c> / <c>IsItalic</c>：显式给了 <c>FontWeight</c> / <c>FontStyle</c>
    /// 时以显式值为准（与官方 <c>EffectiveFontWeight</c> 同一口径）。
    /// </remarks>
    public static RichTextRun Run(
        string text,
        Brush? foreground = null,
        bool bold = false,
        bool italic = false) =>
        new(text)
        {
            Foreground = foreground,
            IsBold = bold,
            IsItalic = italic,
        };

    /// <summary>可导航的行内链接（官方 <c>Dsl.cs:1895</c>）：点击交给系统打开 <paramref name="navigateUri"/>。</summary>
    public static RichTextHyperlink Hyperlink(string text, Uri navigateUri) => new(text, navigateUri);

    /// <summary>
    /// 可点击的行内链接（官方 issue #479，<c>Dsl.cs:1904</c>）。
    /// </summary>
    /// <remarks>
    /// 点击模式：只回调 <paramref name="onClick"/>，<b>不</b>写 <c>NavigateUri</c>，
    /// 所以平台不跳转。官方用一个哨兵 URI（<c>about:blank</c>）占住必填的
    /// <c>NavigateUri</c>，挂载时因 <c>OnClick</c> 非空而跳过赋值——这里照搬同一个形状。
    /// </remarks>
    public static RichTextHyperlink Hyperlink(string text, Action onClick)
    {
        ArgumentNullException.ThrowIfNull(onClick);
        return new RichTextHyperlink(text, new Uri("about:blank")) { OnClick = onClick };
    }

    /// <summary>
    /// 段内换行（对应原生 <c>LineBreak</c>）。
    /// </summary>
    /// <remarks>
    /// <b>本库便利，官方没有这条工厂</b>：官方写法是 <c>new RichTextLineBreak()</c>
    /// （它自己的 <c>MarkdownBuilder.cs:880</c> 就是这样）。反过来，我们这边这一条
    /// 在官方库里<b>编不过</b>——所以这一段是"从我们搬去官方"要手工改的一处，
    /// 已登记在 <c>docs/parity/api-gap.md</c> 的本库自有清单里。
    /// </remarks>
    public static RichTextLineBreak LineBreak() => new();

    /// <summary>
    /// 把一段虚拟元素以内联方式嵌进富文本（官方 <c>Dsl.cs:1930</c> 的 Route A）。
    /// </summary>
    /// <remarks>
    /// 子级按常规走 Reconciler：钩子、事件、池化都照常。重渲染时结构相容就原地更新，
    /// 内嵌控件保住自己的原生身份（拖动中的 Slider、焦点、动画状态不丢）。
    /// </remarks>
    public static RichTextInlineUIContainer InlineUI(Element child) =>
        new() { Child = child };

    /// <summary>
    /// 用委托产一个原生控件内联进富文本（官方 <c>Dsl.cs:1935</c> 的 Route B，逃生通道）。
    /// </summary>
    /// <remarks>
    /// 委托对 Reconciler 不透明：只有委托<b>身份</b>变了才重算。想让内嵌控件跨渲染活下来，
    /// 就传同一个委托引用。
    /// </remarks>
    public static RichTextInlineUIContainer InlineUI(Func<FrameworkElement> factory) =>
        new() { Factory = factory };
}
