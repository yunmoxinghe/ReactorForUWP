using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Documents;
using Windows.UI.Xaml.Media;

namespace Reactor.Uwp.Internal;

/// <summary>
/// 富文本容器：<c>RichTextBlock</c> + <c>Paragraph</c> + <c>Run</c> / <c>Hyperlink</c> /
/// <c>LineBreak</c> / <c>InlineUIContainer</c>。
/// </summary>
/// <remarks>
/// <b>结构照搬官方</b> <c>src/Reactor/Core/Reconciler.Update.cs:345-1120</c>
/// （<c>MountInline</c> / <c>MountParagraph</c> / <c>RebuildRichTextBlocks</c> /
/// <c>UpdateRichTextBlocks</c> / <c>TryIncrementalUpdateRichTextBlocks</c> /
/// <c>Apply*</c> / <c>Update*InPlace</c> 那一族），只是官方把它们挂在生成的描述符上，
/// 我们挂在手写 handler 上。
/// <para>
/// <b>这三样都不是 <c>UIElement</c></b>——它们是流文档对象（<c>Block</c> /
/// <c>Inline</c>），由 <c>RichTextBlock</c> 自己做排版。所以段落与行内片段<b>不走
/// <see cref="Reconciler"/></b> 那条"输入输出都是 UIElement"的约定，由本 handler 在
/// <c>RichTextBlock</c> 内部按位 patch；<b>唯一</b>例外是 <c>InlineUIContainer</c>
/// 里嵌的真实控件，它必须回到 Reconciler（官方的 Route A，issue #480）。
/// </para>
/// <para>
/// <b>为什么不用一串 <c>TextBlock</c> 横向拼。</b>一行里多段异色文本用
/// <c>TextBlock</c> 拼做不到三件事：文本跨元素连续可选、复制出来带换行、
/// 被 UIA 当成一段 <c>Text</c> 而不是一堆碎片（后一条直接影响屏幕阅读器朗读连贯性）。
/// 原生 <c>RichTextBlock</c> 天生就有。我们做的只是把原生对象树描述成记录，
/// 一个字都没有自己绘制。
/// </para>
/// <para>
/// <b>增量的判据：同一篇文档 = 一个字节都不碰。</b>整篇重建（<c>Blocks.Clear()</c>）
/// 会丢掉用户正在框选的文本范围——代码块存在的意义就是让人复制走，选区被重建冲掉
/// 等于这个功能废了一半。所以先走 <see cref="TryIncrementalUpdate"/>，
/// 只有"形状真的变了"才退回 <see cref="RebuildBlocks"/>。
/// </para>
/// </remarks>
internal sealed class RichTextBlockHandler : ElementHandler<RichTextBlockElement, RichTextBlock>
{
    /// <summary>
    /// <c>string</c> 字体族名 → <see cref="FontFamily"/> 的缓存。
    /// </summary>
    /// <remarks>
    /// 官方同款动机（<c>WinRTCache.GetFontFamily</c>）：重渲染不该每帧新建对象——
    /// <c>FontFamily</c> 是引用类型，写进依赖属性时引用变了就是真变化，
    /// 会引发一次文字重排。缓存后同一个族名永远同一个实例。
    /// </remarks>
    private static readonly ConcurrentDictionary<string, FontFamily> FontFamilies = new(StringComparer.Ordinal);

    private static FontFamily CachedFontFamily(string family) =>
        FontFamilies.GetOrAdd(family, static f => new FontFamily(f));

    /// <summary>
    /// 标记"这个内联控件是 Route A（由 Reconciler 挂载的）"。
    /// </summary>
    /// <remarks>
    /// 官方原注（<c>Reconciler.Update.cs:438-442</c>）：卸载时必须区分两条路——
    /// Route A 要回调 Reconciler 的卸载（钩子、事件跳板、池化后代都得收），
    /// Route B 只是原生工厂产物，丢掉引用让 GC 收。用附着 DP 存布尔而不是再开一张表。
    /// </remarks>
    private static readonly DependencyProperty InlineUiRouteAProperty =
        DependencyProperty.RegisterAttached(
            "ReactorInlineUIRouteA",
            typeof(bool),
            typeof(RichTextBlockHandler),
            new PropertyMetadata(false));

    /// <summary>
    /// Route A 内联控件 → 它的元素描述。
    /// </summary>
    /// <remarks>
    /// 官方不需要这张表（它的 <c>UnmountChild(control)</c> 只认控件），
    /// 本框架的递归卸载<b>必须带元素</b>才能找到对应 handler（见
    /// <c>Reconciler.UnmountChildControl</c>），所以按控件记一份描述。
    /// </remarks>
    private static readonly WeakTable<UIElement, Element> InlineUiChildren = new();

    /// <summary>
    /// 一个原生 <c>Hyperlink</c> 的点击回调槽：当前绑的 <c>Action</c> + 它自己的跳板委托。
    /// </summary>
    /// <remarks>
    /// 对应官方 <c>s_hyperlinkClickActions</c> 那张弱表（issue #479）。官方的形状是
    /// <b>一个静态处理器</b> + 每控件一条映射，原注给了理由：作者通常每轮传一个<b>新闭包</b>，
    /// 事件挂卸本身有成本，改映射没有。这个语义我们照搬——<b>订阅只发生一次</b>，
    /// 之后换的是槽里的委托。
    /// <para>
    /// 但"静态处理器 + 拿 <c>sender</c> 查表"这半截<b>不能</b>照搬：WinRT 不保证每次交出
    /// 同一个托管包装（RCW），按 sender 查引用相等的表就查不到，委托静默返回——表现为
    /// <b>"点了没反应，而且从此每次都这样"</b>。这条病在本仓库真机犯过
    /// （取证与三种禁止形状见 <c>tests/Reactor.Core.Tests/DetachedContractTests.cs</c>
    /// 的 <c>SenderIdentity</c>，它扫整个 <c>Internal/</c> 目录）。
    /// </para>
    /// <para>
    /// 所以映射挂在<b>附加依赖属性</b>上（值存在原生对象里，任何包装都取得到），
    /// 跳板是<b>每控件一个闭包</b>、自己捕获自己的槽，全程不碰 <c>sender</c>。
    /// 换绑走 <see cref="SetClickCallback"/>，切回导航模式走 <see cref="ClearClickCallback"/>。
    /// </para>
    /// </remarks>
    private sealed class ClickSlot
    {
        public Action? Action;

        /// <summary>
        /// 跳板委托。<b>类型是 <c>TypedEventHandler</c> 而不是 <c>RoutedEventHandler</c></b>：
        /// UWP 投影上 <c>Hyperlink.Click</c> 就是这个形状（编译器给的口径，别按 WinUI 3 的记忆写）。
        /// </summary>
        public Windows.Foundation.TypedEventHandler<Hyperlink, Windows.UI.Xaml.Documents.HyperlinkClickEventArgs>? Handler;
    }

    private static readonly DependencyProperty ClickSlotProperty =
        DependencyProperty.RegisterAttached(
            "ReactorHyperlinkClick",
            typeof(ClickSlot),
            typeof(RichTextBlockHandler),
            new PropertyMetadata(null));

    protected override RichTextBlock Mount(Reconciler reconciler, RichTextBlockElement element)
    {
        var native = new RichTextBlock();

        // 挂载期（PropWriter.IsMounting）一律无条件写声明值：控件刚 new 出来读到的是
        // 依赖属性默认值，"声明值恰好等于默认值"会被 diff 判成没变而跳过，
        // 随后默认样式生效就把声明吞了（见 PropWriter 类顶注释）。
        ApplyBlockProperties(native, element);
        RebuildBlocks(reconciler, native, element);
        return native;
    }

    protected override void Update(
        Reconciler reconciler,
        RichTextBlockElement oldElement,
        RichTextBlockElement newElement,
        RichTextBlock control)
    {
        UpdateBlockProperties(control, oldElement, newElement);

        if (!TryIncrementalUpdate(reconciler, oldElement, newElement, control))
        {
            RebuildBlocks(reconciler, control, newElement);
        }
    }

    protected override void Unmount(Reconciler reconciler, RichTextBlock control)
    {
        // Route A 内联控件必须在这里卸载：RichTextBlock 被丢弃时 WinUI 只是清引用，
        // 里面的 Reactor 状态（钩子、事件跳板、池化后代）不会自己收（官方同款处理）。
        UnmountInlineUiChildren(reconciler, control);
        InlineUiChildren.Remove(control);
    }

    // ── 容器自身属性（对应官方描述符的 OneWay + ClearValueOnUnset）──────

    /// <summary>挂载期：声明了才写。</summary>
    private static void ApplyBlockProperties(RichTextBlock native, RichTextBlockElement e)
    {
        if (e.FontSize.HasValue) native.FontSize = e.FontSize.Value;
        if (e.FontFamily is not null) native.FontFamily = e.FontFamily;
        if (e.FontWeight.HasValue) native.FontWeight = e.FontWeight.Value;
        if (e.FontStyle.HasValue) native.FontStyle = e.FontStyle.Value;
        if (e.FontStretch.HasValue) native.FontStretch = e.FontStretch.Value;
        if (e.Foreground is not null) native.Foreground = e.Foreground;
        if (e.TextWrapping.HasValue) native.TextWrapping = e.TextWrapping.Value;
        if (e.MaxLines > 0) native.MaxLines = e.MaxLines;
        if (e.LineHeight.HasValue) native.LineHeight = e.LineHeight.Value;
        if (e.TextAlignment.HasValue) native.TextAlignment = e.TextAlignment.Value;
        if (e.HorizontalTextAlignment.HasValue) native.HorizontalTextAlignment = e.HorizontalTextAlignment.Value;
        if (e.TextTrimming.HasValue) native.TextTrimming = e.TextTrimming.Value;
        if (e.CharacterSpacing != 0) native.CharacterSpacing = e.CharacterSpacing;
        if (e.LineStackingStrategy.HasValue) native.LineStackingStrategy = e.LineStackingStrategy.Value;
        if (e.TextIndent.HasValue) native.TextIndent = e.TextIndent.Value;
        if (e.TextLineBounds.HasValue) native.TextLineBounds = e.TextLineBounds.Value;
        if (e.TextReadingOrder.HasValue) native.TextReadingOrder = e.TextReadingOrder.Value;
        if (e.IsTextScaleFactorEnabled.HasValue) native.IsTextScaleFactorEnabled = e.IsTextScaleFactorEnabled.Value;
        if (e.OpticalMarginAlignment.HasValue) native.OpticalMarginAlignment = e.OpticalMarginAlignment.Value;
        if (e.SelectionHighlightColor is not null) native.SelectionHighlightColor = e.SelectionHighlightColor;
        if (e.TextDecorations.HasValue) native.TextDecorations = e.TextDecorations.Value;
        if (e.IsColorFontEnabled.HasValue) native.IsColorFontEnabled = e.IsColorFontEnabled.Value;

        // 这两个是"值本身有意义"的非可空属性，与官方记录同款（默认 false / 0）。
        native.IsTextSelectionEnabled = e.IsTextSelectionEnabled;
    }

    /// <summary>更新期：变了才写；从有到无要 <c>ClearValue</c> 回到原生默认。</summary>
    private static void UpdateBlockProperties(
        RichTextBlock native,
        RichTextBlockElement prev,
        RichTextBlockElement next)
    {
        var dirty = false;
        dirty |= UpdateNullable(native, Control.FontSizeProperty, prev.FontSize, next.FontSize, v => native.FontSize = v);
        dirty |= UpdateFontFamilyObject(native, prev.FontFamily, next.FontFamily);
        dirty |= UpdateNullable(native, Control.FontWeightProperty, prev.FontWeight, next.FontWeight, v => native.FontWeight = v);
        dirty |= UpdateNullable(native, Control.FontStyleProperty, prev.FontStyle, next.FontStyle, v => native.FontStyle = v);
        dirty |= UpdateNullable(native, Control.FontStretchProperty, prev.FontStretch, next.FontStretch, v => native.FontStretch = v);
        dirty |= UpdateBrush(native, Control.ForegroundProperty, prev.Foreground, next.Foreground);
        dirty |= UpdateNullable(native, RichTextBlock.TextWrappingProperty, prev.TextWrapping, next.TextWrapping, v => native.TextWrapping = v);
        dirty |= UpdateNullable(native, RichTextBlock.MaxLinesProperty, prev.MaxLines > 0 ? prev.MaxLines : (int?)null, next.MaxLines > 0 ? next.MaxLines : (int?)null, v => native.MaxLines = v);
        dirty |= UpdateNullable(native, RichTextBlock.LineHeightProperty, prev.LineHeight, next.LineHeight, v => native.LineHeight = v);
        dirty |= UpdateNullable(native, RichTextBlock.TextAlignmentProperty, prev.TextAlignment, next.TextAlignment, v => native.TextAlignment = v);
        dirty |= UpdateNullable(native, RichTextBlock.HorizontalTextAlignmentProperty, prev.HorizontalTextAlignment, next.HorizontalTextAlignment, v => native.HorizontalTextAlignment = v);
        dirty |= UpdateNullable(native, RichTextBlock.TextTrimmingProperty, prev.TextTrimming, next.TextTrimming, v => native.TextTrimming = v);
        dirty |= UpdateNullable(native, RichTextBlock.CharacterSpacingProperty, prev.CharacterSpacing != 0 ? prev.CharacterSpacing : (int?)null, next.CharacterSpacing != 0 ? next.CharacterSpacing : (int?)null, v => native.CharacterSpacing = v);
        dirty |= UpdateNullable(native, RichTextBlock.LineStackingStrategyProperty, prev.LineStackingStrategy, next.LineStackingStrategy, v => native.LineStackingStrategy = v);
        dirty |= UpdateNullable(native, RichTextBlock.TextIndentProperty, prev.TextIndent, next.TextIndent, v => native.TextIndent = v);
        dirty |= UpdateNullable(native, RichTextBlock.TextLineBoundsProperty, prev.TextLineBounds, next.TextLineBounds, v => native.TextLineBounds = v);
        dirty |= UpdateNullable(native, RichTextBlock.TextReadingOrderProperty, prev.TextReadingOrder, next.TextReadingOrder, v => native.TextReadingOrder = v);
        dirty |= UpdateNullable(native, RichTextBlock.IsTextScaleFactorEnabledProperty, prev.IsTextScaleFactorEnabled, next.IsTextScaleFactorEnabled, v => native.IsTextScaleFactorEnabled = v);
        dirty |= UpdateNullable(native, RichTextBlock.OpticalMarginAlignmentProperty, prev.OpticalMarginAlignment, next.OpticalMarginAlignment, v => native.OpticalMarginAlignment = v);
        dirty |= UpdateBrush(native, RichTextBlock.SelectionHighlightColorProperty, prev.SelectionHighlightColor, next.SelectionHighlightColor);
        dirty |= UpdateNullable(native, RichTextBlock.TextDecorationsProperty, prev.TextDecorations, next.TextDecorations, v => native.TextDecorations = v);
        dirty |= UpdateNullable(native, RichTextBlock.IsColorFontEnabledProperty, prev.IsColorFontEnabled, next.IsColorFontEnabled, v => native.IsColorFontEnabled = v);

        // 非可空 bool：官方记录里它就是 false / true（没有"不写"这一态），所以按值比、
        // 按值写，不走 ClearValue。
        if (prev.IsTextSelectionEnabled != next.IsTextSelectionEnabled)
        {
            native.IsTextSelectionEnabled = next.IsTextSelectionEnabled;
            dirty = true;
        }

        // 只有文档真的被改过才留痕：属性-only 的更新不会触发 WinUI 的重新测量，
        // 这是官方 #487 / #717 那两条判据的前提（见类尾"没移植的两件事"）。
        if (dirty)
        {
            MarkModified(native);
        }
    }

    // ── 整篇重建（官方 RebuildRichTextBlocks）────────────────────────

    /// <summary>
    /// 清空并重建 <c>Blocks</c>。<b>先卸载 Route A 内联控件</b>再清，否则里面的
    /// Reactor 状态随 WinUI 静默丢引用而泄漏（官方同一条注释）。
    /// </summary>
    private static void RebuildBlocks(Reconciler reconciler, RichTextBlock native, RichTextBlockElement element)
    {
        UnmountInlineUiChildren(reconciler, native);
        native.Blocks.Clear();

        if (element.Paragraphs is { } paragraphs)
        {
            foreach (var paragraph in paragraphs)
            {
                native.Blocks.Add(BuildParagraph(reconciler, paragraph));
            }

            return;
        }

        // 纯文本模式。UWP 的 RichTextBlock 没有 Text 属性（官方 WinUI 有，
        // 它的 RebuildRichTextBlocks 也是在这里合成一个 Paragraph+Run 的），
        // 所以 `RichTextBlock("x")` 必须自己合成，不能当"没内容"丢掉。
        var single = new Paragraph();
        single.Inlines.Add(new Run { Text = element.Text ?? string.Empty });
        native.Blocks.Add(single);
        MarkModified(native);
    }

    private static Paragraph BuildParagraph(Reconciler reconciler, RichTextParagraph paragraph)
    {
        var native = new Paragraph();
        ApplyParagraphProperties(native, paragraph);

        foreach (var inline in paragraph.Inlines)
        {
            native.Inlines.Add(BuildInline(reconciler, inline));
        }

        return native;
    }

    /// <summary>行内片段 → 原生文档对象（官方 <c>MountInline</c>）。</summary>
    private static Inline BuildInline(Reconciler reconciler, RichTextInline inline)
    {
        switch (inline)
        {
            case RichTextRun run:
            {
                var native = new Run { Text = run.Text };
                ApplyRunProperties(native, run);
                return native;
            }

            case RichTextHyperlink link:
            {
                var native = new Hyperlink();

                if (link.OnClick is not null)
                {
                    // 官方 issue #479 的点击模式：回调照发，但 NavigateUri 一律不写，
                    // 于是平台不会再自己跳一次——一片可点文本不必为它单开一棵 UIElement。
                    SetClickCallback(native, link.OnClick);
                }
                else
                {
                    var uri = link.NavigateUri ?? new Uri("about:blank");
                    if (uri.ToString().Length < 1)
                    {
                        uri = new Uri("about:blank");
                    }

                    try
                    {
                        native.NavigateUri = uri;
                    }
                    catch
                    {
                        native.NavigateUri = new Uri("about:blank");
                    }
                }

                ApplyInlineTextProperties(native, link);
                ApplyHyperlinkProperties(native, link);

                // 链接文字挂在 Hyperlink 内的 Run 上（官方同款）：文字外观要同时写给
                // Hyperlink 本身（继承给内层）和内层 Run（Run 自己的 DP 优先级更高，
                // 不写它就沿用 TextElement 默认值）。
                var innerRun = new Run { Text = link.Text ?? string.Empty };
                ApplyInlineTextProperties(innerRun, link);
                native.Inlines.Add(innerRun);
                return native;
            }

            case RichTextLineBreak:
            {
                var native = new LineBreak();
                ApplyInlineTextProperties(native, inline);
                return native;
            }

            case RichTextInlineUIContainer container:
            {
                var native = MountInlineUiContainer(reconciler, container);
                ApplyInlineTextProperties(native, container);
                return native;
            }

            default:
                return new Run { Text = string.Empty };
        }
    }

    /// <summary>
    /// 挂一个 <see cref="RichTextInlineUIContainer"/>（官方 issue #480 的两条路）。
    /// </summary>
    /// <remarks>
    /// Route A：<see cref="RichTextInlineUIContainer.Child"/> 经 Reconciler 挂载，
    /// 于是子级的钩子、事件、池化都按常规跑。Route B：<see cref="RichTextInlineUIContainer.Factory"/>
    /// 直接产原生控件，用于本库没有对应元素的控件——委托对 Reconciler 不透明，
    /// 所以只有委托身份变了才重算。两条路都异常吞掉退化为空容器（官方同款：
    /// 工厂抛异常不该把整篇文档炸掉）。
    /// </remarks>
    private static InlineUIContainer MountInlineUiContainer(
        Reconciler reconciler,
        RichTextInlineUIContainer container)
    {
        var native = new InlineUIContainer();
        UIElement? mounted = null;

        if (container.Child is not null)
        {
            mounted = reconciler.MountChild(container.Child);
        }
        else if (container.Factory is not null)
        {
            try
            {
                mounted = container.Factory();
            }
            catch
            {
                mounted = null;
            }
        }

        if (mounted is not null)
        {
            native.Child = mounted;

            if (container.Child is not null)
            {
                mounted.SetValue(InlineUiRouteAProperty, true);
                InlineUiChildren[mounted] = container.Child;
            }
        }

        return native;
    }

    /// <summary>递归卸载一个 <c>RichTextBlock</c> 里全部 Route A 内联控件。</summary>
    private static void UnmountInlineUiChildren(Reconciler reconciler, RichTextBlock native)
    {
        foreach (var block in native.Blocks)
        {
            if (block is Paragraph paragraph)
            {
                UnmountInlines(reconciler, paragraph.Inlines);
            }
        }
    }

    private static void UnmountInlines(Reconciler reconciler, InlineCollection inlines)
    {
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case InlineUIContainer container when container.Child is { } child:
                    if (child is DependencyObject childDo && (bool)childDo.GetValue(InlineUiRouteAProperty))
                    {
                        InlineUiChildren.TryGetValue(child, out var childElement);
                        reconciler.UnmountChildControl(child, childElement);
                    }

                    InlineUiChildren.Remove(child);
                    container.Child = null;
                    break;

                // Hyperlink 是 Span 的子类：先把点击跳板摘掉（槽里存着用户闭包，
                // 整篇重建后这些原生文档对象就没人再引用了），再按 Span 递归——
                // 它的 Inlines 里同样可能有内联控件。
                case Hyperlink link:
                    ClearClickCallback(link);
                    UnmountInlines(reconciler, link.Inlines);
                    break;

                case Span span:
                    UnmountInlines(reconciler, span.Inlines);
                    break;
            }
        }
    }

    // ── 增量更新（官方 TryIncrementalUpdateRichTextBlocks）──────────────

    /// <returns><c>false</c> = 形状变了，调用方必须整篇重建。</returns>
    private bool TryIncrementalUpdate(
        Reconciler reconciler,
        RichTextBlockElement prev,
        RichTextBlockElement next,
        RichTextBlock native)
    {
        // 情形 A：两边都是纯文本 → 只改那个 Run 的 Text。
        if (prev.Paragraphs is null && next.Paragraphs is null)
        {
            if (native.Blocks.Count != 1) return false;
            if (native.Blocks[0] is not Paragraph paragraph) return false;
            if (paragraph.Inlines.Count != 1) return false;
            if (paragraph.Inlines[0] is not Run run) return false;

            if (string.Equals(prev.Text, next.Text, StringComparison.Ordinal))
            {
                return true;
            }

            run.Text = next.Text ?? string.Empty;
            MarkModified(native);
            return true;
        }

        // 模式切换（纯文本 ↔ 段落）→ 重建，语义上没有第三条路。
        if (prev.Paragraphs is null || next.Paragraphs is null) return false;

        var prevParagraphs = prev.Paragraphs;
        var nextParagraphs = next.Paragraphs;
        if (prevParagraphs.Length != nextParagraphs.Length) return false;
        if (native.Blocks.Count != prevParagraphs.Length) return false;

        // 预检：先确认整棵树都能就地更新，再动手改。官方的理由（原注）是避免
        // "已经把子级更新了一半才发现要整体重建"——那会跑完一遍组件更新、排完一遍
        // 副作用，然后又全拆掉。
        for (var pi = 0; pi < nextParagraphs.Length; pi++)
        {
            if (native.Blocks[pi] is not Paragraph winParagraph) return false;

            var prevInlines = prevParagraphs[pi].Inlines;
            var nextInlines = nextParagraphs[pi].Inlines;
            if (prevInlines.Length != nextInlines.Length) return false;
            if (winParagraph.Inlines.Count != prevInlines.Length) return false;

            for (var ii = 0; ii < nextInlines.Length; ii++)
            {
                if (!CanUpdateInlineInPlace(prevInlines[ii], nextInlines[ii], winParagraph.Inlines[ii]))
                {
                    return false;
                }
            }
        }

        // 改动期。
        var anyMutation = false;
        for (var pi = 0; pi < nextParagraphs.Length; pi++)
        {
            var prevParagraph = prevParagraphs[pi];
            var nextParagraph = nextParagraphs[pi];
            var winParagraph = (Paragraph)native.Blocks[pi];

            if (ReferenceEquals(prevParagraph, nextParagraph))
            {
                // 段落对象在结构层没换，但里面的 Route A 内联控件可能自持一个
                // 组件、而组件状态已经变了。只走这些——其余行内片段
                // （Run / Hyperlink / LineBreak）是纯值，没有带外更新路径。
                for (var ii = 0; ii < nextParagraph.Inlines.Length; ii++)
                {
                    if (nextParagraph.Inlines[ii] is RichTextInlineUIContainer inlineUi
                        && inlineUi.Child is not null
                        && winParagraph.Inlines[ii] is InlineUIContainer winContainer
                        && UpdateInlineUiContainerInPlace(reconciler, inlineUi, inlineUi, winContainer))
                    {
                        anyMutation = true;
                    }
                }

                continue;
            }

            if (UpdateParagraphProperties(prevParagraph, nextParagraph, winParagraph))
            {
                anyMutation = true;
            }

            for (var ii = 0; ii < nextParagraph.Inlines.Length; ii++)
            {
                var prevInline = prevParagraph.Inlines[ii];
                var nextInline = nextParagraph.Inlines[ii];

                // Route A 一律递归：内嵌的 Reactor 子级有自己的状态要渲染，
                // 父级记录结构相等不代表它不用重画（官方同一条注释）。
                if (prevInline is not RichTextInlineUIContainer && prevInline.Equals(nextInline))
                {
                    continue;
                }

                if (UpdateInlineInPlace(reconciler, prevInline, nextInline, winParagraph.Inlines[ii]))
                {
                    anyMutation = true;
                }
            }
        }

        if (anyMutation)
        {
            MarkModified(native);
        }

        return true;
    }

    private static bool CanUpdateInlineInPlace(
        RichTextInline prev,
        RichTextInline next,
        Inline existing)
    {
        return (prev, next, existing) switch
        {
            (RichTextRun, RichTextRun, Run) => true,
            (RichTextHyperlink, RichTextHyperlink, Hyperlink hyperlink) =>
                hyperlink.Inlines.Count == 1 && hyperlink.Inlines[0] is Run,
            (RichTextLineBreak, RichTextLineBreak, LineBreak) => true,
            (RichTextInlineUIContainer p, RichTextInlineUIContainer n, InlineUIContainer) =>
                CanUpdateInlineUiContainerInPlace(p, n),
            _ => false,
        };
    }

    private static bool CanUpdateInlineUiContainerInPlace(
        RichTextInlineUIContainer prev,
        RichTextInlineUIContainer next)
    {
        var prevRouteA = prev.Child is not null;
        var nextRouteA = next.Child is not null;

        // 换路（A↔B）或换成 null → 整体重建，语义最清楚（官方同一条判断）。
        if (prevRouteA != nextRouteA)
        {
            return false;
        }

        // 都是 Route B：工厂换了身份或变成空，都在改动期处理；两边都空是无操作。
        return true;
    }

    private bool UpdateInlineInPlace(
        Reconciler reconciler,
        RichTextInline prev,
        RichTextInline next,
        Inline existing)
    {
        switch (prev, next, existing)
        {
            case (RichTextRun p, RichTextRun n, Run winRun):
                return UpdateRunInPlace(p, n, winRun);

            case (RichTextHyperlink p, RichTextHyperlink n, Hyperlink winLink):
                return UpdateHyperlinkInPlace(p, n, winLink);

            case (RichTextLineBreak p, RichTextLineBreak n, LineBreak winBreak):
                return UpdateInlineTextProperties(p, n, winBreak);

            case (RichTextInlineUIContainer p, RichTextInlineUIContainer n, InlineUIContainer winContainer):
            {
                var any = UpdateInlineUiContainerInPlace(reconciler, p, n, winContainer);
                if (UpdateInlineTextProperties(p, n, winContainer))
                {
                    any = true;
                }

                return any;
            }

            default:
                // 预检已经保证走不到这里。
                return false;
        }
    }

    private static bool UpdateRunInPlace(RichTextRun prev, RichTextRun next, Run target)
    {
        var any = false;

        if (!string.Equals(prev.Text, next.Text, StringComparison.Ordinal))
        {
            target.Text = next.Text ?? string.Empty;
            any = true;
        }

        // 粗体/斜体/删除线走 Effective* 那三条：显式值赢，速记只在显式值缺席时生效。
        if (UpdateInlineTextProperties(prev, next, target, includeFontShape: false))
        {
            any = true;
        }

        var oldWeight = EffectiveFontWeight(prev);
        var newWeight = EffectiveFontWeight(next);
        if (oldWeight != newWeight)
        {
            if (newWeight.HasValue) target.FontWeight = newWeight.Value;
            else target.ClearValue(TextElement.FontWeightProperty);
            any = true;
        }

        var oldStyle = EffectiveFontStyle(prev);
        var newStyle = EffectiveFontStyle(next);
        if (oldStyle != newStyle)
        {
            if (newStyle.HasValue) target.FontStyle = newStyle.Value;
            else target.ClearValue(TextElement.FontStyleProperty);
            any = true;
        }

        var oldDecorations = EffectiveTextDecorations(prev);
        var newDecorations = EffectiveTextDecorations(next);
        if (oldDecorations != newDecorations)
        {
            if (newDecorations.HasValue) target.TextDecorations = newDecorations.Value;
            else target.ClearValue(TextElement.TextDecorationsProperty);
            any = true;
        }

        if (prev.FlowDirection != next.FlowDirection)
        {
            if (next.FlowDirection.HasValue) target.FlowDirection = next.FlowDirection.Value;
            else target.ClearValue(Run.FlowDirectionProperty);
            any = true;
        }

        return any;
    }

    /// <summary>
    /// 把一个点击回调绑到原生 <c>Hyperlink</c> 上（官方 issue #479 的点击模式）。
    /// </summary>
    /// <remarks>
    /// 幂等：跳板<b>只在这个控件第一次进点击模式时订一次</b>，之后每轮换绑只改
    /// <see cref="ClickSlot.Action"/>。这正是官方"改映射不改订阅"的那条语义。
    /// </remarks>
    private static void SetClickCallback(Hyperlink target, Action action)
    {
        if (target.GetValue(ClickSlotProperty) is not ClickSlot slot)
        {
            slot = new ClickSlot();

            // 跳板捕获自己的槽，事件里不碰 sender（RCW 身份不可靠，见 ClickSlot 的注释）。
            slot.Handler = (_, _) => slot.Action?.Invoke();
            target.SetValue(ClickSlotProperty, slot);
            target.Click += slot.Handler;
        }

        slot.Action = action;
    }

    /// <summary>摘掉点击回调，退回导航模式（换绑与卸载都走这里，不留悬着的跳板）。</summary>
    private static void ClearClickCallback(Hyperlink target)
    {
        if (target.GetValue(ClickSlotProperty) is not ClickSlot slot)
        {
            return;
        }

        if (slot.Handler is { } handler)
        {
            target.Click -= handler;
        }

        slot.Action = null;
        slot.Handler = null;
        target.ClearValue(ClickSlotProperty);
    }

    private static bool UpdateHyperlinkInPlace(
        RichTextHyperlink prev,
        RichTextHyperlink next,
        Hyperlink target)
    {
        var any = false;

        // 官方 issue #479：点击模式 ↔ 导航模式之间要能来回切。
        var prevControlled = prev.OnClick is not null;
        var nextControlled = next.OnClick is not null;

        if (nextControlled)
        {
            // 覆盖式写入即可：跳板一直挂着，换的是槽里的委托而不是事件订阅本身
            // （官方同一条理由——每轮都是新闭包，挂卸有成本）。
            SetClickCallback(target, next.OnClick!);

            if (!prevControlled)
            {
                // 清掉导航模式留下的 URI，否则同一次点击既回调又跳转。
                target.ClearValue(Hyperlink.NavigateUriProperty);
                any = true;
            }
        }
        else
        {
            if (prevControlled)
            {
                ClearClickCallback(target);
                any = true;
            }

            if (prevControlled || prev.NavigateUri != next.NavigateUri)
            {
                // 与 BuildInline 同一套归一化：null / 空 / 解析不了都退到 about:blank。
                // 兜底那一条不裹 try——about:blank 一定解析得了，真抛了就是要暴露的 bug。
                var uri = next.NavigateUri ?? new Uri("about:blank");
                if (uri.ToString().Length < 1)
                {
                    uri = new Uri("about:blank");
                }

                try
                {
                    target.NavigateUri = uri;
                }
                catch
                {
                    target.NavigateUri = new Uri("about:blank");
                }

                any = true;
            }
        }

        var innerRun = target.Inlines.Count > 0 ? target.Inlines[0] as Run : null;

        if (!string.Equals(prev.Text, next.Text, StringComparison.Ordinal))
        {
            if (innerRun is not null)
            {
                innerRun.Text = next.Text ?? string.Empty;
                any = true;
            }
        }

        if (UpdateInlineTextProperties(prev, next, target))
        {
            any = true;
        }

        if (innerRun is not null && UpdateInlineTextProperties(prev, next, innerRun))
        {
            any = true;
        }

        if (UpdateHyperlinkProperties(prev, next, target))
        {
            any = true;
        }

        return any;
    }

    private bool UpdateInlineUiContainerInPlace(
        Reconciler reconciler,
        RichTextInlineUIContainer prev,
        RichTextInlineUIContainer next,
        InlineUIContainer container)
    {
        // 两边都是 Route A。
        if (prev.Child is not null && next.Child is not null)
        {
            var existing = container.Child;
            var replacement = reconciler.UpdateChildControl(prev.Child, next.Child, existing!);

            if (replacement is not null && !ReferenceEquals(replacement, existing))
            {
                InlineUiChildren.Remove(existing);
                container.Child = replacement;
                InlineUiChildren[replacement] = next.Child;
                replacement.SetValue(InlineUiRouteAProperty, true);
                return true;
            }

            // 子级就地 patch 成功（返回 null）→ 容器层什么都没变。
            return false;
        }

        // 预检把 {工厂, 空} 的任意组合都算"同形状"，所以这里必须每种都处理：
        // 工厂→空 不处理就会把旧控件留在容器上，空→工厂 不处理就永远挂不上新控件。
        if (prev.Factory is null && next.Factory is null)
        {
            return false;
        }

        if (prev.Factory is not null && next.Factory is null)
        {
            ClearContainerChild(container);
            return true;
        }

        if (prev.Factory is null && next.Factory is not null)
        {
            container.Child = Invoke(next.Factory);
            return true;
        }

        // 两边都有工厂：只在委托身份变了才重算（工厂对 Reconciler 不透明，
        // 引用相等是作者手上最接近"内联 UI 的来源真的变了"的信号）。
        if (ReferenceEquals(prev.Factory, next.Factory))
        {
            return false;
        }

        ClearContainerChild(container);
        container.Child = Invoke(next.Factory);
        return true;
    }

    private static void ClearContainerChild(InlineUIContainer container)
    {
        if (container.Child is { } old)
        {
            InlineUiChildren.Remove(old);
        }

        container.Child = null;
    }

    /// <summary>调用 Route B 工厂；为 null 或抛异常都退化成"没有内联控件"（官方同款）。</summary>
    private static UIElement? Invoke(Func<FrameworkElement>? factory)
    {
        if (factory is null)
        {
            return null;
        }

        try
        {
            return factory();
        }
        catch
        {
            return null;
        }
    }

    // ── 段落 / 行内的属性套用（官方 Apply* 一族）─────────────────────

    private static void ApplyParagraphProperties(Paragraph target, RichTextParagraph paragraph)
    {
        if (paragraph.Margin.HasValue) target.Margin = paragraph.Margin.Value;
        if (paragraph.TextIndent.HasValue) target.TextIndent = paragraph.TextIndent.Value;
        if (paragraph.TextAlignment.HasValue) target.TextAlignment = paragraph.TextAlignment.Value;
        if (paragraph.HorizontalTextAlignment.HasValue) target.HorizontalTextAlignment = paragraph.HorizontalTextAlignment.Value;
        if (paragraph.LineHeight.HasValue) target.LineHeight = paragraph.LineHeight.Value;
        if (paragraph.LineStackingStrategy.HasValue) target.LineStackingStrategy = paragraph.LineStackingStrategy.Value;
        ApplyParagraphTextProperties(target, paragraph);
    }

    private static void ApplyParagraphTextProperties(TextElement target, RichTextParagraph paragraph)
    {
        if (paragraph.FontSize.HasValue) target.FontSize = paragraph.FontSize.Value;
        if (paragraph.FontFamily is not null) target.FontFamily = CachedFontFamily(paragraph.FontFamily);
        if (paragraph.FontWeight.HasValue) target.FontWeight = paragraph.FontWeight.Value;
        if (paragraph.FontStyle.HasValue) target.FontStyle = paragraph.FontStyle.Value;
        if (paragraph.FontStretch.HasValue) target.FontStretch = paragraph.FontStretch.Value;
        if (paragraph.Foreground is not null) target.Foreground = paragraph.Foreground;
        if (paragraph.CharacterSpacing.HasValue) target.CharacterSpacing = paragraph.CharacterSpacing.Value;
        if (paragraph.TextDecorations.HasValue) target.TextDecorations = paragraph.TextDecorations.Value;
        if (paragraph.IsTextScaleFactorEnabled.HasValue) target.IsTextScaleFactorEnabled = paragraph.IsTextScaleFactorEnabled.Value;
        if (paragraph.Language is not null) target.Language = paragraph.Language;
    }

    private static bool UpdateParagraphProperties(
        RichTextParagraph prev,
        RichTextParagraph next,
        Paragraph target)
    {
        var any = false;
        any |= UpdateNullable(target, Block.MarginProperty, prev.Margin, next.Margin, v => target.Margin = v);
        any |= UpdateNullable(target, Paragraph.TextIndentProperty, prev.TextIndent, next.TextIndent, v => target.TextIndent = v);
        any |= UpdateNullable(target, Block.TextAlignmentProperty, prev.TextAlignment, next.TextAlignment, v => target.TextAlignment = v);
        any |= UpdateNullable(target, Block.HorizontalTextAlignmentProperty, prev.HorizontalTextAlignment, next.HorizontalTextAlignment, v => target.HorizontalTextAlignment = v);
        any |= UpdateNullable(target, Block.LineHeightProperty, prev.LineHeight, next.LineHeight, v => target.LineHeight = v);
        any |= UpdateNullable(target, Block.LineStackingStrategyProperty, prev.LineStackingStrategy, next.LineStackingStrategy, v => target.LineStackingStrategy = v);
        any |= UpdateParagraphTextProperties(prev, next, target);
        return any;
    }

    private static bool UpdateParagraphTextProperties(
        RichTextParagraph prev,
        RichTextParagraph next,
        TextElement target)
    {
        var any = false;
        any |= UpdateNullable(target, TextElement.FontSizeProperty, prev.FontSize, next.FontSize, v => target.FontSize = v);
        any |= UpdateFontFamilyName(prev.FontFamily, next.FontFamily, target);
        any |= UpdateNullable(target, TextElement.FontWeightProperty, prev.FontWeight, next.FontWeight, v => target.FontWeight = v);
        any |= UpdateNullable(target, TextElement.FontStyleProperty, prev.FontStyle, next.FontStyle, v => target.FontStyle = v);
        any |= UpdateNullable(target, TextElement.FontStretchProperty, prev.FontStretch, next.FontStretch, v => target.FontStretch = v);
        any |= UpdateBrush(target, TextElement.ForegroundProperty, prev.Foreground, next.Foreground);
        any |= UpdateNullable(target, TextElement.CharacterSpacingProperty, prev.CharacterSpacing, next.CharacterSpacing, v => target.CharacterSpacing = v);
        any |= UpdateNullable(target, TextElement.TextDecorationsProperty, prev.TextDecorations, next.TextDecorations, v => target.TextDecorations = v);
        any |= UpdateNullable(target, TextElement.IsTextScaleFactorEnabledProperty, prev.IsTextScaleFactorEnabled, next.IsTextScaleFactorEnabled, v => target.IsTextScaleFactorEnabled = v);
        any |= UpdateString(target, TextElement.LanguageProperty, prev.Language, next.Language, v => target.Language = v);
        return any;
    }

    private static void ApplyRunProperties(Run target, RichTextRun run)
    {
        ApplyInlineTextProperties(target, run, includeFontShape: false);

        var weight = EffectiveFontWeight(run);
        if (weight.HasValue) target.FontWeight = weight.Value;

        var style = EffectiveFontStyle(run);
        if (style.HasValue) target.FontStyle = style.Value;

        var decorations = EffectiveTextDecorations(run);
        if (decorations.HasValue) target.TextDecorations = decorations.Value;

        if (run.FlowDirection.HasValue) target.FlowDirection = run.FlowDirection.Value;
    }

    /// <param name="includeFontShape">
    /// 官方原注：<c>Run</c> 上粗体/斜体/删除线只能由 <see cref="EffectiveFontWeight"/>
    /// 那三条决定（显式值优先于速记），所以 <c>Run</c> 这一档要关掉这条通用写入，
    /// 否则会先按显式值写一遍、再被速记覆盖，判据就乱了。其余行内片段没有速记，保持默认开。
    /// </param>
    private static void ApplyInlineTextProperties(
        TextElement target,
        RichTextInline inline,
        bool includeFontShape = true)
    {
        if (inline.FontSize.HasValue) target.FontSize = inline.FontSize.Value;
        if (inline.FontFamily is not null) target.FontFamily = CachedFontFamily(inline.FontFamily);
        if (includeFontShape && inline.FontWeight.HasValue) target.FontWeight = inline.FontWeight.Value;
        if (includeFontShape && inline.FontStyle.HasValue) target.FontStyle = inline.FontStyle.Value;
        if (inline.FontStretch.HasValue) target.FontStretch = inline.FontStretch.Value;
        if (inline.Foreground is not null) target.Foreground = inline.Foreground;
        if (inline.CharacterSpacing.HasValue) target.CharacterSpacing = inline.CharacterSpacing.Value;
        if (includeFontShape && inline.TextDecorations.HasValue) target.TextDecorations = inline.TextDecorations.Value;
        if (inline.IsTextScaleFactorEnabled.HasValue) target.IsTextScaleFactorEnabled = inline.IsTextScaleFactorEnabled.Value;
        if (inline.Language is not null) target.Language = inline.Language;
    }

    private static bool UpdateInlineTextProperties(
        RichTextInline prev,
        RichTextInline next,
        TextElement target,
        bool includeFontShape = true)
    {
        var any = false;
        any |= UpdateNullable(target, TextElement.FontSizeProperty, prev.FontSize, next.FontSize, v => target.FontSize = v);
        any |= UpdateFontFamilyName(prev.FontFamily, next.FontFamily, target);
        if (includeFontShape)
        {
            any |= UpdateNullable(target, TextElement.FontWeightProperty, prev.FontWeight, next.FontWeight, v => target.FontWeight = v);
            any |= UpdateNullable(target, TextElement.FontStyleProperty, prev.FontStyle, next.FontStyle, v => target.FontStyle = v);
        }

        any |= UpdateNullable(target, TextElement.FontStretchProperty, prev.FontStretch, next.FontStretch, v => target.FontStretch = v);
        any |= UpdateBrush(target, TextElement.ForegroundProperty, prev.Foreground, next.Foreground);
        any |= UpdateNullable(target, TextElement.CharacterSpacingProperty, prev.CharacterSpacing, next.CharacterSpacing, v => target.CharacterSpacing = v);
        if (includeFontShape)
        {
            any |= UpdateNullable(target, TextElement.TextDecorationsProperty, prev.TextDecorations, next.TextDecorations, v => target.TextDecorations = v);
        }

        any |= UpdateNullable(target, TextElement.IsTextScaleFactorEnabledProperty, prev.IsTextScaleFactorEnabled, next.IsTextScaleFactorEnabled, v => target.IsTextScaleFactorEnabled = v);
        any |= UpdateString(target, TextElement.LanguageProperty, prev.Language, next.Language, v => target.Language = v);
        return any;
    }

    private static void ApplyHyperlinkProperties(Hyperlink target, RichTextHyperlink link)
    {
        if (link.UnderlineStyle.HasValue) target.UnderlineStyle = link.UnderlineStyle.Value;
        if (link.IsTabStop.HasValue) target.IsTabStop = link.IsTabStop.Value;
        if (link.TabIndex.HasValue) target.TabIndex = link.TabIndex.Value;
    }

    private static bool UpdateHyperlinkProperties(
        RichTextHyperlink prev,
        RichTextHyperlink next,
        Hyperlink target)
    {
        var any = false;
        any |= UpdateNullable(target, Hyperlink.UnderlineStyleProperty, prev.UnderlineStyle, next.UnderlineStyle, v => target.UnderlineStyle = v);
        any |= UpdateNullable(target, Hyperlink.IsTabStopProperty, prev.IsTabStop, next.IsTabStop, v => target.IsTabStop = v);
        any |= UpdateNullable(target, Hyperlink.TabIndexProperty, prev.TabIndex, next.TabIndex, v => target.TabIndex = v);
        return any;
    }

    // ── 官方 Effective* 三条：显式值赢，否则速记映射（Element 语义的一部分，不是我们的发明）──

    private static FontWeight? EffectiveFontWeight(RichTextRun run) =>
        run.FontWeight ?? (run.IsBold ? FontWeights.Bold : null);

    private static FontStyle? EffectiveFontStyle(RichTextRun run) =>
        run.FontStyle ?? (run.IsItalic ? FontStyle.Italic : null);

    private static TextDecorations? EffectiveTextDecorations(RichTextRun run) =>
        run.TextDecorations ?? (run.IsStrikethrough ? Windows.UI.Text.TextDecorations.Strikethrough : null);

    // ── 写入原语（官方 UpdateNullableStruct / UpdateReference / UpdateString / UpdateFontFamily）──

    /// <summary>
    /// 可空值类型：从有到无一律 <c>ClearValue</c>（官方描述符的
    /// <c>ClearValueOnUnset = true</c>）——不写的属性不能是上一轮的残留值，
    /// 必须回到"好像从来没写过"，否则条件切换会留脏值。
    /// </summary>
    private static bool UpdateNullable<T>(
        DependencyObject target,
        DependencyProperty property,
        T? prev,
        T? next,
        Action<T> set)
        where T : struct
    {
        if (EqualityComparer<T?>.Default.Equals(prev, next))
        {
            return false;
        }

        if (next.HasValue) set(next.Value);
        else target.ClearValue(property);
        return true;
    }

    // 官方还有一条 UpdateReference<T>(... where T : class)，本库不需要：
    // UWP 把 TextDecorations 投影成值类型（官方 WinUI 侧它是引用类型，所以那边比引用），
    // 画笔那一档走下面的内容比较，其余引用属性只有 FontFamily / Brush。
    private static bool UpdateString(
        DependencyObject target,
        DependencyProperty property,
        string? prev,
        string? next,
        Action<string> set)
    {
        if (string.Equals(prev, next, StringComparison.Ordinal))
        {
            return false;
        }

        if (next is not null) set(next);
        else target.ClearValue(property);
        return true;
    }

    /// <summary>
    /// 画笔：比内容而不是比引用。
    /// </summary>
    /// <remarks>
    /// 官方在这一档用的是 <c>UpdateReference</c>（引用比较），我们这里改成内容比较，
    /// 依据是本库既有的 <c>PropWriter.SetBrush</c> 口径：<c>BrushHelper.Parse</c> /
    /// <c>ThemeResource.Brush</c> 每轮给的可能是同色的新实例，按引用比就是每轮真写一次
    /// → 一次重绘。判据（<see cref="RichTextCompare.BrushesEqual"/>）与整体等价
    /// 用的是同一条，两把尺子不会互相矛盾。
    /// </summary>
    private static bool UpdateBrush(
        DependencyObject target,
        DependencyProperty property,
        Brush? prev,
        Brush? next)
    {
        if (RichTextCompare.BrushesEqual(prev, next))
        {
            return false;
        }

        if (next is not null) target.SetValue(property, next);
        else target.ClearValue(property);
        return true;
    }

    private static bool UpdateFontFamilyObject(RichTextBlock target, FontFamily? prev, FontFamily? next)
    {
        if (RichTextCompare.FontFamiliesEqual(prev, next))
        {
            return false;
        }

        if (next is not null) target.FontFamily = next;
        else target.ClearValue(Control.FontFamilyProperty);
        return true;
    }

    private static bool UpdateFontFamilyName(string? prev, string? next, TextElement target)
    {
        if (string.Equals(prev, next, StringComparison.Ordinal))
        {
            return false;
        }

        if (next is not null) target.FontFamily = CachedFontFamily(next);
        else target.ClearValue(TextElement.FontFamilyProperty);
        return true;
    }

    /// <summary>
    /// 留痕：本框架没有官方的"重渲染高亮"调试开关（<c>ReactorFeatureFlags.HighlightReconcileChanges</c>），
    /// 这一条因此是空实现。留着它是为了让上面每一条"改过了"的判断都有唯一的出口，
    /// 将来接调试可视化时只改这里（见 <c>docs/official-parity.md</c> §C5 的未移植清单）。
    /// </summary>
    private static void MarkModified(RichTextBlock native)
    {
    }
}
