using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace Reactor.Gallery.Pages;

/// <remarks>类型必须是 public：它出现在 <c>Component&lt;BrowsePageProps&gt;</c> 的基类位置。</remarks>
public sealed record BrowsePageProps(string? CategoryId, Action<string> OpenItem);

/// <summary>
/// 浏览页：按分类铺开的卡片网格（对应 WinUI 3 Gallery 的 All samples 页）。
/// </summary>
/// <remarks>
/// <b>卡片容器用 <c>GridView</c> 而不是自绘容器</b>：横向铺开 + 换行的排布、
/// 键盘方向键在卡片间移动、UIA 上的 item 结构，全由官方那套给出。自己用一堆
/// Button 拼会得到"外表一样、念出来完全不同"的东西。
/// <para>
    /// 每张卡片用 <c>SettingsCard</c>（它自带可点击形态 + 图标 + 描述），
    /// 而不是自制卡片——这也是 WinUI 自身设置页的写法。左侧那张示意图来自官方
    /// <c>Assets/ControlImages</c>，见 <see cref="ItemCard"/>。
/// </para>
/// </remarks>
public sealed class BrowsePage : Component<BrowsePageProps>
{
    public override Element Render()
    {
        var categoryId = Props.CategoryId ?? string.Empty;
        var categories = UseMemo(() => VisibleCategories(categoryId), categoryId);

        return ScrollViewer(
            VStack(20, ForEach(categories, CategorySection))
                // 官方 AllControlsPage / SectionPage 的页面网格是 36，不是 24。
                .Padding(36, 24, 36, 36));
    }

    /// <summary>一个分类：标题 + 它的条目网格。</summary>
    private Element CategorySection(GalleryCategory category)
    {
        var note = category.Description;

        return VStack(8,
            VStack(2,
                HStack(8,
                    FontIcon(category.Icon),
                    TextBlock(category.Title).Title()),
                When(note is not null, () => TextBlock(note!).Caption().Subtle())),

            GridView(ForEach(category.Items, Card)));
    }

    /// <summary>一张条目卡：点了就钻进它的详情页。</summary>
    /// <remarks>
    /// 卡片本身（含官方缩略图、尺寸、读屏名）在 <see cref="ItemCard"/> 里，
    /// 与搜索结果页共用——改一处两边都跟着。
    /// </remarks>
    private Element Card(GalleryItem item) =>
        ItemCard.Build(item, () => Props.OpenItem(item.Id));

    private static IReadOnlyList<GalleryCategory> VisibleCategories(string? categoryId) =>
        string.IsNullOrEmpty(categoryId)
            ? SampleIndex.Categories
            : SampleIndex.Categories.Where(c => c.Id == categoryId).ToArray();
}
