using System;
using System.Text.RegularExpressions;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace Reactor.Gallery;

/// <summary>
/// 条目卡：一张卡片 = 一个示例，点了钻进它的详情页。
/// </summary>
/// <remarks>
/// 浏览页与搜索结果页<b>共用这一张</b>：官方 <c>SearchResultsPage</c> 与
/// <c>AllControlsPage</c> 用的也是同一个 <c>ControlItemTemplate</c>——
/// 两处卡片长得不一样，认起来就多一次"这是不是同一个东西"的判断。
/// <para>
/// <b>缩略图来自官方 <c>Assets/ControlImages</c></b>（72×72 的控件示意图），
/// 由 <see cref="ControlImages"/> 按条目 id 查。<c>ControlImages.UriOf</c> 返回
/// <c>null</c> 的条目（写法指南那几个整页示例、UWP 独有而官方没图的
/// ListBox / TwoPaneView / TextCommandBarFlyout）<b>不放占位图</b>，
/// 放一个中性图标把左列尺寸顶住——让卡片高度排齐，而不是假装它有示意图。
/// </para>
/// <para>
/// 图标走 <c>BitmapIcon</c> 且 <c>ShowAsMonochrome = false</c>：
/// 这一族的图本来就是彩色的，默认那个单色化会把它们染成前景色的一片剪影。
/// </para>
/// </remarks>
internal static class ItemCard
{
    /// <summary>卡片左右两列之间的间距，照官方 <c>ControlItemTemplate</c> 的 32px 图宽。</summary>
    private const double ThumbSize = 32;

    /// <summary>没有官方示意图时顶住位置用的中性图标（Segoe MDL2 的 "Code"）。</summary>
    private const string PlaceholderGlyph = "\uE943";

    public static Element Build(GalleryItem item, Action open)
    {
        return SettingsCard(
                header: item.Title,
                description: OneLine(item.Description),
                headerIcon: ThumbOf(item),
                contentAlignment: SettingsCardContentAlignment.Left,
                onClick: open)
            .Size(300, 96)
            // AutomationName 是给<b>项容器</b>用的：卡片本身是 SettingsCard
            // （一个自成 peer 的控件），UWP 不会把它内部那段标题文本推到外层
            // GridViewItem 上，于是读屏在列表里念出来是空白。
            // 框架侧把项元素的这个名字转给容器（见 ItemsViewHandler.Initialize），
            // 这里负责把名字写下来。
            .AutomationName(item.Title);
    }

    /// <summary>条目左侧那张图：官方有示意图就用它，没有就用中性图标顶住位置。</summary>
    /// <remarks>
    /// 单独开一个入口是给搜索结果页用的：那一页的卡片要额外挂一行"命中原因"，
    /// 因此自绘卡片，但左侧这张图与浏览页必须是同一张。
    /// </remarks>
    public static Element ThumbOf(GalleryItem item) =>
        ControlImages.UriOf(item.Id) is { } uri ? Thumb(uri) : Placeholder();

    /// <summary>官方缩略图：原色、按 32×32 画。</summary>
    /// <remarks>
    /// <c>Width</c> / <c>Height</c> 写在 <c>BitmapIconElement</c> 自己那两个槽位上，
    /// 不是基类那套——<c>BitmapIconHandler.ApplySize</c> 认的是它们；
    /// 基类的 <c>Width</c> 图标类 handler 不读（见 <c>ImageIconElement</c> 注释里
    /// "两套入口会让图标多大有两个答案"那条）。
    /// </remarks>
    private static Element Thumb(string uri) =>
        BitmapIcon(uri, showAsMonochrome: false) with { Width = ThumbSize, Height = ThumbSize };

    private static Element Placeholder() => FontIcon(PlaceholderGlyph);

    /// <summary>
    /// 卡片描述只用第一句：卡片大小固定，写长了会被截断成一个"…"，
    /// 而完整说明在点进去的那一页上——信息不丢，只是分层。
    /// </summary>
    /// <remarks>
    /// 顺手剥掉 <c>&lt;b&gt;</c> / <c>&lt;c&gt;</c> 这类标签：<c>Description</c>
    /// 是给条目页读的（那里按富文本渲染），卡片上不解析，留着就是一串字面尖括号。
    /// </remarks>
    private static string? OneLine(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var plain = Regex.Replace(text!, "<[^>]+>", string.Empty);
        var dot = plain.IndexOf('。');
        return dot > 0 ? plain.Substring(0, dot + 1) : plain;
    }
}
