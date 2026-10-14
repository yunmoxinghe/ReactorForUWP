using System;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace Reactor.Gallery.Pages;

/// <summary>搜索结果页 props。</summary>
public sealed record SearchPageProps(string Query, Action<string> OpenItem, Action Back);

/// <summary>
/// 搜索结果：命中的控件条目列表。
/// </summary>
/// <remarks>
/// 结果按"命中标题 / 命中描述 / 命中样例标题"三档排（见 <see cref="SampleIndex.RankOf"/>），
/// 所以排在最前的通常就是你要找的那个控件。
/// <para>
/// 空结果时给出提示而不是空白页：空白页让人分不清"没搜到"和"搜索坏了"。
/// </para>
/// </remarks>
public sealed class SearchPage : Component<SearchPageProps>
{
    public override Element Render()
    {
        var hits = UseMemo(() => SampleIndex.Search(Props.Query), Props.Query);
        var settings = UseContext(SettingsStore.Settings);

        return hits.Count == 0
            ? NoResults(settings)
            : ScrollViewer(
                VStack(14,
                    HStack(8,
                        Button("返回", Props.Back),
                        TextBlock($"“{Props.Query}” 的搜索结果").Title()),

                    TextBlock($"共 {hits.Count} 项").Caption().Subtle(),

                    // 官方 SearchResultsPage 用的是与"全部示例"同一张卡片网格
                    // （ControlItemTemplate，300×96），不是竖排长列表。这里同形，
                    // 于是"搜出来的一屏"和"翻出来的一屏"长得一样。
                    // 左侧那张示意图与浏览页同源（ItemCard.ThumbOf）。
                    GridView(ForEach(hits, item =>
                        SettingsCard(
                            header: item.Title,
                            description: item.Description,
                            headerIcon: ItemCard.ThumbOf(item),

                            // 右侧那一小行写"为什么这一条在这儿"。相关度排序本身是
                            // 隐式的，不写出来就没法判断排序对不对。
                            content: TextBlock(SampleIndex.HitReasonOf(item, Props.Query) ?? string.Empty)
                                .Caption().Subtle(),
                            contentAlignment: SettingsCardContentAlignment.Right,
                            onClick: () => Props.OpenItem(item.Id))
                            .Size(300, 96)
                            .AutomationName(item.Title))))
                    // 对齐官方 SearchResultsPage：Padding="36,24,36,36"。
                    .Padding(36, 24, 36, 36));
    }

    /// <summary>
    /// 没搜到时那一屏，照官方 <c>noResultsPanel</c>：一张图 + 一句"没有找到结果"
    /// + 一行怎么办 + 几条搜索提示 + 一颗"去看全部示例"的按钮。
    /// </summary>
    /// <remarks>
    /// 官方还有一层 <c>NavigationView</c>（All / Code / Docs 几档筛选），
    /// 这里没有——搜索只在示例范围内，没有第二种结果类型可切。
    /// <para>
    /// 官方那三条提示装在 <c>InfoBar</c> 的 <c>Content</c> 里（里面是个
    /// <c>RichTextBlock</c>）；本框架的 <c>InfoBar</c> 不收内容元素
    /// （见 <c>InfoBarElement</c>：只有 message / title / severity），
    /// 所以提示退化成三条普通文本，视觉层级由 <c>Caption</c> + <c>Subtle</c> 给出。
    /// </para>
    /// </remarks>
    private Element NoResults(AppSettings settings) =>
        // 垂直居中靠 Grid 的三行（* / Auto / *），不用 VerticalAlignment 修饰器：
        // 后者是元素基类的槽位，ScrollViewer 这一层不读它，写了不生效。
        Grid(
            new[] { "*" },
            new[] { "*", "Auto", "*" },
            VStack(12,
                Image(NoResultsImage(settings.Theme), height: 160),

                TextBlock("没有找到结果").Title(),

                TextBlock($"没有匹配“{Props.Query}”的示例。换个说法试试，或者直接翻全部示例。")
                    .Body()
                    .Wrap()
                    .MaxWidth(500),

                TextBlock("可以这样搜：").Caption().Subtle(),
                TextBlock("· 控件名，比如 TextBox、TabView").Caption().Subtle(),
                TextBlock("· 概念，比如 受控、虚拟化").Caption().Subtle(),
                TextBlock("· 关键词，比如 动画、命令条").Caption().Subtle(),

                Button("返回上一页", Props.Back))
                .Grid(row: 1));

    /// <summary>
    /// 官方两张无结果图按主题分（<c>NoResults.dark.png</c> / <c>light.png</c>）。
    /// </summary>
    /// <remarks>
    /// 官方在 <c>ThemeDictionaries</c> 里把 Default 指向 dark、Light 指向 light。
    /// 这里只有"设置值"可查：<b>0 = 跟随系统</b>时拿不到当前实际主题（画廊的主题
    /// 是元素级 <c>.Theme()</c>，改的是可视树不是 <c>Application.RequestedTheme</c>），
    /// 于是这一档按官方 Default 那一档取 dark。
    /// </remarks>
    private static string NoResultsImage(int theme) =>
        theme == 1
            ? "ms-appx:///Assets/NoResults.light.png"
            : "ms-appx:///Assets/NoResults.dark.png";
}
