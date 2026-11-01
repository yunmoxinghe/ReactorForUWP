using System;
using System.Collections.Generic;
using Microsoft.UI.Reactor;
// RichTextBlockElement / RichTextParagraph / RichTextInline 都在
// Microsoft.UI.Reactor.Core（上游 resync 后元素记录的居所）。
using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml.Media;

namespace Reactor.Uwp.Internal;

/// <summary>
/// 富文本一族的<b>结构化相等</b>：判断"这一轮的描述和上一轮是不是同一篇文档"。
/// </summary>
/// <remarks>
/// <b>逐字移植官方 <c>src/Reactor/Core/Element.cs:1063-1194</c></b>
/// （<c>ParagraphsEqual</c> / <c>ParagraphEqual</c> / <c>ParagraphPropertiesEqual</c> /
/// <c>RichTextInlineTextPropertiesEqual</c> / <c>RichTextInlineEqual</c> /
/// <c>BrushesEqual</c> / <c>FontFamiliesEqual</c>），外加官方
/// <c>OwnPropsEqual</c> 里 <c>RichTextBlockElement</c> 那一条分支
/// （<c>Element.cs:699-726</c>）在本库的对应物 <see cref="BlockEquivalent"/>。
/// <para>
/// <b>为什么不能靠 record 自动生成的 <c>Equals</c>。</b>数组属性（<c>Paragraphs</c>、
/// <c>Inlines</c>）在自动等值里是<b>按引用</b>比的，而每一轮重渲染工厂都会
/// <c>new RichTextParagraph[] {...}</c> 造一个新数组——引用必然不同。于是
/// "内容一个字没变"会被判成"变了"，走整篇重建：<c>Blocks.Clear()</c> 会把用户
/// 正在框选的文本范围一起清掉。代码块存在的意义就是让人复制走，选区被重建冲掉
/// 等于这个功能废了一半。官方正是为此把这几条比较写成方法而不是依赖 record 等值。
/// </para>
/// <para>
/// <b>引用类型属性同理。</b><c>BrushesEqual</c> / <c>FontFamiliesEqual</c> 的存在理由
/// 与官方注释一致：<c>BrushHelper.Parse</c> 缓存了颜色但每次都返回<b>新的</b>
/// <c>SolidColorBrush</c>（Brush 有线程亲和性，不能共享），所以
/// <c>.Foreground("#FF0000")</c> 这种链式写法每轮都是新实例，
/// <c>ReferenceEquals</c> 永远失败。这里拆开比内容。
/// </para>
/// </remarks>
internal static class RichTextCompare
{
    /// <summary>
    /// 富文本容器整体是否等价（官方 <c>Element.OwnPropsEqual</c> 的
    /// <c>RichTextBlockElement</c> 分支）。
    /// </summary>
    /// <remarks>
    /// 覆盖 <see cref="RichTextBlockElement"/> 的<b>每一个</b>属性——这一点由
    /// <c>tests/Reactor.Core.Tests/RichTextCompareTests.cs</c> 里的反射哨兵钉住：
    /// 记录上新增一个属性而这里没提，测试当场红。理由见本类头注：漏一个属性
    /// ＝那个属性一变就整篇重建（丢选区），或更糟——变了却<b>不</b>重建（声明被无声吞掉）。
    /// </remarks>
    public static bool BlockEquivalent(RichTextBlockElement a, RichTextBlockElement b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        return a.Text == b.Text
            && a.FontSize == b.FontSize
            && FontFamiliesEqual(a.FontFamily, b.FontFamily)
            && a.FontWeight == b.FontWeight
            && a.FontStyle == b.FontStyle
            && a.FontStretch == b.FontStretch
            && BrushesEqual(a.Foreground, b.Foreground)
            && a.IsTextSelectionEnabled == b.IsTextSelectionEnabled
            && a.TextWrapping == b.TextWrapping
            && a.MaxLines == b.MaxLines
            && a.LineHeight == b.LineHeight
            && ParagraphsEqual(a.Paragraphs, b.Paragraphs)
            && a.TextAlignment == b.TextAlignment
            && a.HorizontalTextAlignment == b.HorizontalTextAlignment
            && a.TextTrimming == b.TextTrimming
            && a.CharacterSpacing == b.CharacterSpacing
            && a.TextDecorations == b.TextDecorations
            && a.LineStackingStrategy == b.LineStackingStrategy
            && a.TextIndent == b.TextIndent
            && a.TextLineBounds == b.TextLineBounds
            && a.TextReadingOrder == b.TextReadingOrder
            && a.IsTextScaleFactorEnabled == b.IsTextScaleFactorEnabled
            && a.IsColorFontEnabled == b.IsColorFontEnabled
            && a.OpticalMarginAlignment == b.OpticalMarginAlignment
            && BrushesEqual(a.SelectionHighlightColor, b.SelectionHighlightColor);
    }

    /// <summary>
    /// 段落数组的结构化比较（官方 <c>ParagraphsEqual</c>，<c>Element.cs:1066</c>）。
    /// </summary>
    public static bool ParagraphsEqual(RichTextParagraph[]? a, RichTextParagraph[]? b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        if (a is null || b is null || a.Length != b.Length)
        {
            return false;
        }

        for (var i = 0; i < a.Length; i++)
        {
            if (!ParagraphEqual(a[i], b[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>单个段落相等：先比段落自身排版属性，再逐行内片段比（官方 <c>ParagraphEqual</c>）。</summary>
    public static bool ParagraphEqual(RichTextParagraph a, RichTextParagraph b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        if (!ParagraphPropertiesEqual(a, b))
        {
            return false;
        }

        var ai = a.Inlines;
        var bi = b.Inlines;
        if (ai.Length != bi.Length)
        {
            return false;
        }

        for (var j = 0; j < ai.Length; j++)
        {
            if (!InlineEqual(ai[j], bi[j]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>段落自身属性（官方 <c>ParagraphPropertiesEqual</c>，<c>Element.cs:1095</c>）。</summary>
    public static bool ParagraphPropertiesEqual(RichTextParagraph a, RichTextParagraph b)
    {
        return a.Margin == b.Margin
            && a.TextIndent == b.TextIndent
            && a.TextAlignment == b.TextAlignment
            && a.HorizontalTextAlignment == b.HorizontalTextAlignment
            && a.LineHeight == b.LineHeight
            && a.LineStackingStrategy == b.LineStackingStrategy
            && a.FontSize == b.FontSize
            && string.Equals(a.FontFamily, b.FontFamily, StringComparison.Ordinal)
            && a.FontWeight == b.FontWeight
            && a.FontStyle == b.FontStyle
            && a.FontStretch == b.FontStretch
            && BrushesEqual(a.Foreground, b.Foreground)
            && a.CharacterSpacing == b.CharacterSpacing
            && a.TextDecorations == b.TextDecorations
            && a.IsTextScaleFactorEnabled == b.IsTextScaleFactorEnabled
            && string.Equals(a.Language, b.Language, StringComparison.Ordinal);
    }

    /// <summary>行内片段共有的十条文字外观（官方 <c>RichTextInlineTextPropertiesEqual</c>）。</summary>
    public static bool InlineTextPropertiesEqual(RichTextInline a, RichTextInline b)
    {
        return a.FontSize == b.FontSize
            && string.Equals(a.FontFamily, b.FontFamily, StringComparison.Ordinal)
            && a.FontWeight == b.FontWeight
            && a.FontStyle == b.FontStyle
            && a.FontStretch == b.FontStretch
            && BrushesEqual(a.Foreground, b.Foreground)
            && a.CharacterSpacing == b.CharacterSpacing
            && a.TextDecorations == b.TextDecorations
            && a.IsTextScaleFactorEnabled == b.IsTextScaleFactorEnabled
            && string.Equals(a.Language, b.Language, StringComparison.Ordinal);
    }

    /// <summary>
    /// 行内片段相等：类型必须相同，再按各自的语义比（官方 <c>RichTextInlineEqual</c>，
    /// <c>Element.cs:1125</c>）。
    /// </summary>
    /// <remarks>
    /// <see cref="RichTextHyperlink.OnClick"/> 与 <see cref="RichTextInlineUIContainer.Factory"/>
    /// 按<b>委托引用</b>比：这与官方一致，也是官方注释里提醒的那条口径——
    /// 作者每轮传一个新闭包就会被判成"变了"，所以 Route B 想要控件活过重渲染，
    /// 得传同一个委托引用。
    /// </remarks>
    public static bool InlineEqual(RichTextInline a, RichTextInline b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        if (a.GetType() != b.GetType() || !InlineTextPropertiesEqual(a, b))
        {
            return false;
        }

        return (a, b) switch
        {
            (RichTextRun ra, RichTextRun rb) =>
                ra.Text == rb.Text
                && ra.IsBold == rb.IsBold
                && ra.IsItalic == rb.IsItalic
                && ra.IsStrikethrough == rb.IsStrikethrough
                && ra.FlowDirection == rb.FlowDirection,

            (RichTextHyperlink ha, RichTextHyperlink hb) =>
                ha.Text == hb.Text
                && ha.NavigateUri == hb.NavigateUri
                && ReferenceEquals(ha.OnClick, hb.OnClick)
                && ha.UnderlineStyle == hb.UnderlineStyle
                && ha.IsTabStop == hb.IsTabStop
                && ha.TabIndex == hb.TabIndex,

            (RichTextLineBreak, RichTextLineBreak) => true,

            (RichTextInlineUIContainer ia, RichTextInlineUIContainer ib) =>
                ReferenceEquals(ia.Child, ib.Child)
                && ReferenceEquals(ia.Factory, ib.Factory),

            _ => a.Equals(b),
        };
    }

    /// <summary>画笔按内容比（官方 <c>BrushesEqual</c>，<c>Element.cs:1174</c>）。</summary>
    public static bool BrushesEqual(Brush? a, Brush? b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        if (a is null || b is null)
        {
            return false;
        }

        if (a is SolidColorBrush sa && b is SolidColorBrush sb)
        {
            return sa.Color == sb.Color && sa.Opacity == sb.Opacity;
        }

        return false;
    }

    /// <summary>字体族按 <c>Source</c> 比（官方 <c>FontFamiliesEqual</c>，<c>Element.cs:1189</c>）。</summary>
    public static bool FontFamiliesEqual(FontFamily? a, FontFamily? b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        if (a is null || b is null)
        {
            return false;
        }

        return string.Equals(a.Source, b.Source, StringComparison.Ordinal);
    }
}
