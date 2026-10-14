using System;
using System.Linq;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Windows.UI;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using static Microsoft.UI.Reactor.Factories;

namespace Reactor.Gallery.Pages;

/// <summary>首页 props：去浏览页（可选针对某个分类）的入口。</summary>
/// <remarks>
/// props 类型必须是 <c>public</c>：它在 <c>Component&lt;HomePageProps&gt;</c> 里出现在基类的
/// 类型实参位置，而 <c>Component&lt;TProps&gt;</c> 本身是 public——可访问性不能比它低。
/// </remarks>
public sealed record HomePageProps(Action ToBrowse, Action<string> OpenCategory);

/// <summary>
/// 首页：说清楚这是什么，再给几个"从哪儿开始"的入口。
/// </summary>
/// <remarks>
/// 与 WinUI 3 Gallery 的首页同形：一张 hero 区（这是什么）+ 若干入口卡片。
/// 不放导航条里的那些分类链接——那属于左侧的职责，首页只回答"我该从哪儿下手"。
/// </remarks>
public sealed class HomePage : Component<HomePageProps>
{
    /// <summary>首页 hero 底图：官方 <c>Assets/GalleryHeaderImage.png</c>（1920×1280）。</summary>
    private const string HeroImage = "ms-appx:///Assets/GalleryHeaderImage.png";

    /// <summary>首页几张入口卡的图：官方 <c>Assets/HomeHeaderTiles/</c>。</summary>
    private const string TileRoot = "ms-appx:///Assets/HomeHeaderTiles/";

    /// <summary>
    /// 压在 hero 图上的那层暗底。
    /// </summary>
    /// <remarks>
    /// 官方用的是 <c>OpacityMaskView</c> + <c>OverlayRadialGradient</c>（边缘渐隐的
    /// 径向遮罩），那是 WASDK 的自绘控件，UWP 这一侧没有对应类型。
    /// 目的只是"让压在图上的白字读得清"，用一层半透明黑底顶上。
    /// </remarks>
    private static readonly Brush HeroScrim = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0));

    private static readonly Brush HeroText = new SolidColorBrush(Colors.White);

    public override Element Render()
    {
        var settings = UseContext(SettingsStore.Settings);

        return ScrollViewer(
            VStack(20,
                // 官方 HomePageHeader：一张 400 高的底图（Grid.RowSpan=3），
                // 标题压在它上面垂直居中，左边距 36、副标题在上（FontSize 18）。
                Hero(),

                TextBlock("从这里开始").BodyStrong(),

                // 官方这一组是横向滚动的 Tile（Header-*.png + 标题 + 描述）。
                // 链接目标不同：官方那六张指向外部文档 / GitHub / 商店，
                // 这里换成画廊自己的三个入口——没有外链场景，硬搬链接只会
                // 把人送出应用。
                Tiles(),

                TextBlock("顶部导航条里的搜索框支持按标题与描述查找示例；按 Ctrl+F 可把焦点直接送到那里。")
                    .Caption()
                    .Subtle()
                    .Wrap(),

                // 分类墙：与 WinUI 3 Gallery 首页同一形——hero 讲清这是什么之后，
                // 直接把各个分区摆出来，让人一眼看到"东西都分在哪儿"，
                // 而不必先去导航条里猜分类名。
                TextBlock("按分类浏览").BodyStrong(),
                GridView(ForEach(SampleIndex.MenuCategories, category =>
                    SettingsCard(
                            header: category.Title,
                            description: category.Description,
                            headerIcon: FontIcon(category.Icon),
                            contentAlignment: SettingsCardContentAlignment.Left,
                            onClick: () => Props.OpenCategory(category.Id))
                        .MinWidth(240)
                        .MaxWidth(300)
                        .AutomationName(category.Title))),

                TextBlock("当前设置").BodyStrong(),
                TextBlock($"主题：{settings.Theme switch { 1 => "浅色", 2 => "深色", _ => "跟随系统" }} · " +
                          $"控件音效：{(settings.Sound ? "开" : "关")}")
                    .Caption()
                    .Subtle(),
                TextBlock("改主题试试：切换的成本只有一次重渲染，整棵树按 XAML 的主题继承一起换色。")
                    .Caption()
                    .Subtle())
                // 官方页面网格是 36（HomePageHeader Margin 36,48,0,0；内容区 36,0,36,36）。
                .Padding(36, 24, 36, 36));
    }

    /// <summary>
    /// hero 区：400 高的官方底图 + 压在上面的两行标题。
    /// </summary>
    /// <remarks>
    /// 垂直居中用 Grid 的三行（<c>* / Auto / *</c>），不用 <c>VAlign(Center)</c>：
    /// 后者是元素基类的槽位，这一层不读它，写了不生效。
    /// 图上那层暗底与白字见 <see cref="HeroScrim"/>。
    /// </remarks>
    private static Element Hero() =>
        Grid(
            new[] { "*" },
            new[] { "400" },
            Image(HeroImage, stretch: "UniformToFill").Grid(row: 0),
            Border(null).Background(HeroScrim).Grid(row: 0),
            Grid(
                    new[] { "*" },
                    new[] { "*", "Auto", "*" },
                    // 官方 HomePageHeader 的顺序是"副标题在上（FontSize 18，元信息）
                    // + 主标题在下（TitleLarge）"：名字是标题，规模这类元信息是它的引子。
                    VStack(6,
                        TextBlock($"UWP + WinUI 2 · {SampleIndex.Categories.Count} 个分类 · {SampleIndex.AllItems.Count()} 个条目")
                            .FontSize(18)
                            .Foreground(HeroText),
                        TextBlock("Reactor.Uwp 示例画廊").TitleLarge().Foreground(HeroText))
                        .Grid(row: 1))
                .Margin(36, 0, 0, 0)
                .Grid(row: 0));

    /// <summary>
    /// 横向滚动的入口卡：官方 <c>HorizontalScrollContainer</c> 里那排 <c>Tile</c>。
    /// </summary>
    /// <remarks>
    /// 官方 Tile 的目标都是外链（文档 / GitHub / 商店 / 合作伙伴中心）。
    /// 画廊没有外链场景，这里换成三个<b>应用内</b>入口，图仍用官方那三张。
    /// </remarks>
    private Element Tiles() =>
        ScrollViewer(
            HStack(12,
                Tile(
                    TileRoot + "Header-WinUI.png",
                    "浏览全部示例",
                    "按分类看：命令、集合、输入、文本、状态、对话框、布局、导航……",
                    Props.ToBrowse),
                Tile(
                    TileRoot + "Header-WindowsDesign.png",
                    "写法指南",
                    "状态、受控诊断、props、原生逃生舱——几个需要多讲两句的专题。",
                    () => Props.OpenCategory(SampleIndex.Guide.Id)),
                Tile(
                    TileRoot + "Header-Toolkit.png",
                    "设置页写法",
                    "SettingsCard / SettingsExpander / Expander / ContentDialog。",
                    () => Props.OpenCategory(SampleIndex.Guide.Id))),
            horizontalScrollBar: ScrollBarVisibility.Auto,
            verticalScrollBar: ScrollBarVisibility.Disabled,
            verticalScroll: ScrollMode.Disabled);

    /// <summary>
    /// 一张入口卡：官方 <c>Tile</c> 是"图 + 标题 + 描述"竖排，整张可点。
    /// </summary>
    /// <remarks>
    /// 卡片外壳直接用 <c>Button</c> 的默认样式（自带背景、边框、圆角、内边距），
    /// 不另包 <c>Border</c>：<c>Button</c> 这一版的 handler 只认 <c>Content</c> 与
    /// <c>OnClick</c>（见 <c>ButtonHandler</c>），写上去的 <c>Background</c> /
    /// <c>Padding</c> 不会落到控件上，自制外壳等于画一张没人读的皮。
    /// 卡片宽度由 Grid 那一列定死（240）——<c>VStack</c> 上的宽度修饰器同属这一类。
    /// </remarks>
    private static Element Tile(string imageUri, string title, string description, Action open) =>
        Button(
            Grid(
                new[] { "240" },
                new[] { "Auto" },
                VStack(8,
                    Image(imageUri, height: 72, stretch: "Uniform"),
                    TextBlock(title).BodyStrong(),
                    TextBlock(description).Caption().Subtle().Wrap())),
            open);
}
