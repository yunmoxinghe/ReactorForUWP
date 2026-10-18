using System;
using System.Collections.Concurrent;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Documents;
using Windows.UI.Xaml.Media;

namespace Microsoft.UI.Reactor;

/// <summary>
/// 富文本一族的链式修饰符：写在<b>记录自己的属性</b>上（<c>with</c> 拷贝），
/// 不走 <see cref="Core.ElementModifiers"/>。
/// </summary>
/// <remarks>
/// 名字、参数与官方 <c>src/Reactor/Elements/ElementExtensions.cs:826-1050</c>
/// 逐条对齐（<c>RichTextBlockElement</c> 22 条、<c>RichTextParagraph</c> 19 条、
/// <c>RichTextRun</c> 与 <c>RichTextHyperlink</c> 各 12 条）。
/// <para>
/// <b>为什么 <c>RichTextBlockElement.FontSize</c> 这类专属重载是"必需"而不是糖。</b>
/// 通用 <c>FontSize&lt;T&gt;(this T el)</c> 把值写进 <see cref="Core.ElementModifiers"/>，
/// 由 Reconciler 的 <c>ApplyModifiers</c> 落到控件；那条路按类型分档
/// （<c>Control</c> / <c>TextBlock</c> / <c>FontIcon</c>），漏一档就是
/// <b>调用点编得过、值被静默丢弃</b>。官方 <c>:852-864</c> 的注释就是为同一件事写的。
/// 这一族改成"值记在记录上、渲染端逐条应用"，路径只有一条。
/// </para>
/// <para>
/// <c>RichTextParagraph</c> / <c>RichTextRun</c> / <c>RichTextHyperlink</c>
/// 本身<b>不是</b> <see cref="Core.Element"/>，所以通用 <c>T where T : Element</c>
/// 那一族根本接不上它们——这批重载是这些类型唯一的链式入口。
/// </para>
/// </remarks>
public static partial class ElementExtensions
{
    /// <summary>
    /// 字体族名到 <see cref="FontFamily"/> 的缓存。
    /// </summary>
    /// <remarks>
    /// <see cref="FontFamily"/> 一旦建好就不可变，可以在控件之间共享，所以按名字缓存
    /// （官方 <c>WinRTCache.GetFontFamily</c> 同一动机：重渲染不该每帧新建对象）。
    /// </remarks>
    private static readonly ConcurrentDictionary<string, FontFamily> FontFamilyCache = new(StringComparer.Ordinal);

    private static FontFamily CachedFontFamily(string family) =>
        FontFamilyCache.GetOrAdd(family, static f => new FontFamily(f));

    // ── RichTextBlock sugar（官方 ElementExtensions.cs:826-912）──────────────

    /// <summary>超过这个行数就按 <see cref="TextTrimming"/> 裁。<c>0</c>＝不限。</summary>
    public static RichTextBlockElement MaxLines(this RichTextBlockElement el, int maxLines) =>
        el with { MaxLines = maxLines };

    /// <summary>行高（像素），覆盖原生按比例算出的默认值。</summary>
    public static RichTextBlockElement LineHeight(this RichTextBlockElement el, double height) =>
        el with { LineHeight = height };

    /// <summary>块内文本的水平对齐。</summary>
    public static RichTextBlockElement TextAlignment(this RichTextBlockElement el, TextAlignment alignment) =>
        el with { TextAlignment = alignment };

    public static RichTextBlockElement HorizontalTextAlignment(this RichTextBlockElement el, TextAlignment alignment) =>
        el with { HorizontalTextAlignment = alignment };

    /// <summary>溢出怎么裁。</summary>
    public static RichTextBlockElement TextTrimming(this RichTextBlockElement el, TextTrimming trimming) =>
        el with { TextTrimming = trimming };

    /// <summary>字距，单位 1/1000 em。</summary>
    public static RichTextBlockElement CharacterSpacing(this RichTextBlockElement el, int spacing) =>
        el with { CharacterSpacing = spacing };

    public static RichTextBlockElement FontFamily(this RichTextBlockElement el, string family) =>
        el with { FontFamily = CachedFontFamily(family) };

    public static RichTextBlockElement FontFamily(this RichTextBlockElement el, FontFamily family) =>
        el with { FontFamily = family };

    public static RichTextBlockElement FontSize(this RichTextBlockElement el, double size) =>
        el with { FontSize = size };

    public static RichTextBlockElement FontWeight(this RichTextBlockElement el, FontWeight weight) =>
        el with { FontWeight = weight };

    public static RichTextBlockElement FontStyle(this RichTextBlockElement el, FontStyle style) =>
        el with { FontStyle = style };

    public static RichTextBlockElement FontStretch(this RichTextBlockElement el, FontStretch stretch) =>
        el with { FontStretch = stretch };

    public static RichTextBlockElement Foreground(this RichTextBlockElement el, string color) =>
        el with { Foreground = BrushHelper.Parse(color) };

    public static RichTextBlockElement Foreground(this RichTextBlockElement el, Brush brush) =>
        el with { Foreground = brush };

    public static RichTextBlockElement TextDecorations(this RichTextBlockElement el, TextDecorations decorations) =>
        el with { TextDecorations = decorations };

    public static RichTextBlockElement LineStackingStrategy(this RichTextBlockElement el, LineStackingStrategy strategy) =>
        el with { LineStackingStrategy = strategy };

    public static RichTextBlockElement TextIndent(this RichTextBlockElement el, double indent) =>
        el with { TextIndent = indent };

    public static RichTextBlockElement TextLineBounds(this RichTextBlockElement el, TextLineBounds bounds) =>
        el with { TextLineBounds = bounds };

    public static RichTextBlockElement TextReadingOrder(this RichTextBlockElement el, TextReadingOrder order) =>
        el with { TextReadingOrder = order };

    public static RichTextBlockElement IsTextScaleFactorEnabled(this RichTextBlockElement el, bool enabled = true) =>
        el with { IsTextScaleFactorEnabled = enabled };

    public static RichTextBlockElement IsColorFontEnabled(this RichTextBlockElement el, bool enabled = true) =>
        el with { IsColorFontEnabled = enabled };

    public static RichTextBlockElement OpticalMarginAlignment(this RichTextBlockElement el, OpticalMarginAlignment alignment) =>
        el with { OpticalMarginAlignment = alignment };

    public static RichTextBlockElement SelectionHighlightColor(this RichTextBlockElement el, SolidColorBrush brush) =>
        el with { SelectionHighlightColor = brush };

    // 官方这一族的修饰符清单里<b>没有</b> TextWrapping / IsTextSelectionEnabled
    // （reactor.api.txt:500-523 逐条数过），所以这里不发明：
    // 要改这两个就用记录初始化器（见 Factories.Text.cs 的 CodeBlock）。

    // ── 段落 sugar（官方 ElementExtensions.cs:915-972）───────────────────────

    public static RichTextParagraph Margin(this RichTextParagraph paragraph, double uniform) =>
        paragraph with { Margin = new Thickness(uniform) };

    public static RichTextParagraph Margin(this RichTextParagraph paragraph, double horizontal, double vertical) =>
        paragraph with { Margin = new Thickness(horizontal, vertical, horizontal, vertical) };

    public static RichTextParagraph Margin(
        this RichTextParagraph paragraph,
        double left = 0.0,
        double top = 0.0,
        double right = 0.0,
        double bottom = 0.0) =>
        paragraph with { Margin = new Thickness(left, top, right, bottom) };

    public static RichTextParagraph TextIndent(this RichTextParagraph paragraph, double indent) =>
        paragraph with { TextIndent = indent };

    public static RichTextParagraph TextAlignment(this RichTextParagraph paragraph, TextAlignment alignment) =>
        paragraph with { TextAlignment = alignment };

    public static RichTextParagraph HorizontalTextAlignment(this RichTextParagraph paragraph, TextAlignment alignment) =>
        paragraph with { HorizontalTextAlignment = alignment };

    public static RichTextParagraph LineHeight(this RichTextParagraph paragraph, double height) =>
        paragraph with { LineHeight = height };

    public static RichTextParagraph LineStackingStrategy(this RichTextParagraph paragraph, LineStackingStrategy strategy) =>
        paragraph with { LineStackingStrategy = strategy };

    public static RichTextParagraph FontSize(this RichTextParagraph paragraph, double size) =>
        paragraph with { FontSize = size };

    public static RichTextParagraph FontFamily(this RichTextParagraph paragraph, string family) =>
        paragraph with { FontFamily = family };

    public static RichTextParagraph FontWeight(this RichTextParagraph paragraph, FontWeight weight) =>
        paragraph with { FontWeight = weight };

    public static RichTextParagraph FontStyle(this RichTextParagraph paragraph, FontStyle style) =>
        paragraph with { FontStyle = style };

    public static RichTextParagraph FontStretch(this RichTextParagraph paragraph, FontStretch stretch) =>
        paragraph with { FontStretch = stretch };

    public static RichTextParagraph Foreground(this RichTextParagraph paragraph, string color) =>
        paragraph with { Foreground = BrushHelper.Parse(color) };

    public static RichTextParagraph Foreground(this RichTextParagraph paragraph, Brush brush) =>
        paragraph with { Foreground = brush };

    public static RichTextParagraph CharacterSpacing(this RichTextParagraph paragraph, int spacing) =>
        paragraph with { CharacterSpacing = spacing };

    public static RichTextParagraph TextDecorations(this RichTextParagraph paragraph, TextDecorations decorations) =>
        paragraph with { TextDecorations = decorations };

    public static RichTextParagraph IsTextScaleFactorEnabled(this RichTextParagraph paragraph, bool enabled = true) =>
        paragraph with { IsTextScaleFactorEnabled = enabled };

    public static RichTextParagraph Language(this RichTextParagraph paragraph, string language) =>
        paragraph with { Language = language };

    // ── 行内片段 sugar（官方 ElementExtensions.cs:972-1049）──────────────────
    //
    // Run 与 Hyperlink 两份逐条并列：官方就是这么分开写的，因为通用那族
    // `T where T : Element` 接不到这两个类型，重载决议只能按具体类型各来一条。

    public static RichTextRun FontSize(this RichTextRun run, double size) =>
        run with { FontSize = size };

    public static RichTextHyperlink FontSize(this RichTextHyperlink link, double size) =>
        link with { FontSize = size };

    public static RichTextRun FontFamily(this RichTextRun run, string family) =>
        run with { FontFamily = family };

    public static RichTextHyperlink FontFamily(this RichTextHyperlink link, string family) =>
        link with { FontFamily = family };

    public static RichTextRun FontWeight(this RichTextRun run, FontWeight weight) =>
        run with { FontWeight = weight };

    public static RichTextHyperlink FontWeight(this RichTextHyperlink link, FontWeight weight) =>
        link with { FontWeight = weight };

    public static RichTextRun FontStyle(this RichTextRun run, FontStyle style) =>
        run with { FontStyle = style };

    public static RichTextHyperlink FontStyle(this RichTextHyperlink link, FontStyle style) =>
        link with { FontStyle = style };

    public static RichTextRun FontStretch(this RichTextRun run, FontStretch stretch) =>
        run with { FontStretch = stretch };

    public static RichTextHyperlink FontStretch(this RichTextHyperlink link, FontStretch stretch) =>
        link with { FontStretch = stretch };

    public static RichTextRun Foreground(this RichTextRun run, string color) =>
        run with { Foreground = BrushHelper.Parse(color) };

    public static RichTextRun Foreground(this RichTextRun run, Brush brush) =>
        run with { Foreground = brush };

    public static RichTextHyperlink Foreground(this RichTextHyperlink link, string color) =>
        link with { Foreground = BrushHelper.Parse(color) };

    public static RichTextHyperlink Foreground(this RichTextHyperlink link, Brush brush) =>
        link with { Foreground = brush };

    public static RichTextRun CharacterSpacing(this RichTextRun run, int spacing) =>
        run with { CharacterSpacing = spacing };

    public static RichTextHyperlink CharacterSpacing(this RichTextHyperlink link, int spacing) =>
        link with { CharacterSpacing = spacing };

    public static RichTextRun TextDecorations(this RichTextRun run, TextDecorations decorations) =>
        run with { TextDecorations = decorations };

    public static RichTextHyperlink TextDecorations(this RichTextHyperlink link, TextDecorations decorations) =>
        link with { TextDecorations = decorations };

    public static RichTextRun IsTextScaleFactorEnabled(this RichTextRun run, bool enabled = true) =>
        run with { IsTextScaleFactorEnabled = enabled };

    public static RichTextHyperlink IsTextScaleFactorEnabled(this RichTextHyperlink link, bool enabled = true) =>
        link with { IsTextScaleFactorEnabled = enabled };

    public static RichTextRun Language(this RichTextRun run, string language) =>
        run with { Language = language };

    public static RichTextHyperlink Language(this RichTextHyperlink link, string language) =>
        link with { Language = language };

    public static RichTextRun FlowDirection(this RichTextRun run, FlowDirection direction) =>
        run with { FlowDirection = direction };

    public static RichTextHyperlink UnderlineStyle(this RichTextHyperlink link, UnderlineStyle style) =>
        link with { UnderlineStyle = style };

    public static RichTextHyperlink IsTabStop(this RichTextHyperlink link, bool isTabStop = true) =>
        link with { IsTabStop = isTabStop };

    public static RichTextHyperlink TabIndex(this RichTextHyperlink link, int tabIndex) =>
        link with { TabIndex = tabIndex };
}
