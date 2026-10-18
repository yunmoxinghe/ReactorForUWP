using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace Reactor.Gallery.Samples;

/// <summary>
/// 富文本：<c>RichTextBlock</c> + <c>Paragraph</c> + <c>Run</c> / <c>Hyperlink</c> /
/// <c>InlineUI</c>。写法与官方 Gallery 的 <c>RichTextBlockPage.cs</c> 同构。
/// </summary>
/// <remarks>
/// 一行里多段异色文本，就是 <c>Run</c> 的用武之地——语法高亮本质上是同一件事
/// （画廊的源码框用的也是这一族，只是由扫描器自动切出来的）。
/// <para>
/// 用一串 <c>TextBlock</c> 横着拼做不到三件事：文本跨元素连续可选、复制出来带换行、
/// UIA 看到的是一段完整文本而不是一堆碎片。最后一条直接影响屏幕阅读器的朗读连贯性。
/// </para>
/// <para>
/// <b>这一段刻意全部用官方语法。</b>粗体斜体走 <c>with { IsBold = true }</c>
/// 而不是本库的 <c>Run(text, bold:)</c> 便利参数、缩进走 <c>.TextIndent(24.0)</c>
/// 而不是 <c>Paragraph(24.0, …)</c> 便利重载——迁过来的代码长什么样，
/// 这里就演示什么样。
/// </para>
/// </remarks>
public sealed class RichTextBasic : Component
{
    public override Element Render()
    {
        var (clicks, setClicks) = UseState(0);

        return VStack(12,
            // 一档：纯文本。UWP 的 RichTextBlock 没有 Text 属性，
            // 所以渲染端把它合成成一个 Paragraph + 一个 Run（官方同一处理）。
            RichTextBlock("这是一段只读的纯文本富文本。"),

            // 二档：速记位（IsBold / IsItalic）与逐片段外观。
            RichTextBlock(new[]
            {
                Paragraph(
                    Run("加粗的开场。") with { IsBold = true },
                    Run("后面接普通文本。")),
                Paragraph(
                    Run("斜体") with { IsItalic = true },
                    Run("与"),
                    Run("加粗") with { IsBold = true },
                    Run("混排在同一行。")),
            }),

            // 三档：可点击链接（只回调、不跳转）+ 内嵌真实控件（随文字流走）。
            RichTextBlock(new[]
            {
                Paragraph(
                    Run("富文本里可以放可点击的"),
                    Hyperlink("链接", () => setClicks(clicks + 1)),
                    Run($"——已经点了 {clicks} 次。")),
                Paragraph(
                    Run("还能内嵌真实控件："),
                    InlineUI(Button("按我", () => setClicks(clicks + 1))),
                    Run("，它跟着文字排版。")),
            }),

            // 四档：段落级排版。缩进靠 Paragraph.TextIndent，不是在一串 Run 前面塞空格。
            RichTextBlock(new[]
            {
                Paragraph(Run("第一段顶格。")),
                Paragraph(Run("第二段由 TextIndent 缩进。")).TextIndent(24.0),
            }));
    }
}
