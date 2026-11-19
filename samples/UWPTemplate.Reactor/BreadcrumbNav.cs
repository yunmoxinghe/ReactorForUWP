using Windows.UI.Xaml;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Mux = Microsoft.UI.Xaml.Controls;
using static Microsoft.UI.Reactor.Factories;

namespace UwpTemplateReactor;

/// <summary>
/// 官方 MainPage.xaml 的 BreadcrumbPanel / BreadcrumbNav 复刻。
///
/// 官方 XAML（原样）：
/// <code>
/// &lt;Grid&gt;
///   &lt;Grid.RowDefinitions&gt;&lt;RowDefinition Height="Auto"/&gt;&lt;RowDefinition Height="*"/&gt;&lt;/Grid.RowDefinitions&gt;
///   &lt;StackPanel x:Name="BreadcrumbPanel" Grid.Row="0" Orientation="Horizontal"
///               Spacing="4" Padding="20,16,20,0" VerticalAlignment="Center"
///               Visibility="Collapsed"&gt;
///     &lt;controls:BreadcrumbBar x:Name="BreadcrumbNav"
///                             ItemsSource="{x:Bind BreadcrumbItems, Mode=OneWay}"&gt;
///       &lt;controls:BreadcrumbBar.ItemTemplate&gt;
///         &lt;DataTemplate&gt;
///           &lt;TextBlock Text="{Binding}" FontSize="28" VerticalAlignment="Center"
///                      Style="{StaticResource SubtitleTextBlockStyle}"/&gt;
///         &lt;/DataTemplate&gt;
///       &lt;/controls:BreadcrumbBar.ItemTemplate&gt;
///     &lt;/controls:BreadcrumbBar&gt;
///   &lt;/StackPanel&gt;
///   &lt;Frame x:Name="ContentFrame" Grid.Row="1"/&gt;
/// &lt;/Grid&gt;
/// </code>
/// MainPage.xaml.cs 的 ContentFrame_Navigated → UpdateBreadcrumb(sourcePageType)：
/// 先 BreadcrumbItems.Clear()，Settings 页时 Add(Settings_Breadcrumb) 并置 Visible，
/// 其余页置 Collapsed。本样例按 selectedTag 决定挂载与否，等价（Home 页不建这棵树）。
///
/// <b>写法要点</b>：面包屑是 NavigationView.Content 里两行 Grid 的 Row=0，
/// <b>不是</b> NavigationView.Header。旧写法挂在 Header：设置页 UIA 树里连
/// BreadcrumbBar 节点都没有、内容 ScrollViewer 贴着 NavigationView 顶部，说明
/// Header 槽没占位。放到内容 Grid 后 BreadcrumbBarItem 正常出现。
///
/// <b>字号</b>：官方靠 ItemTemplate 把 TextBlock 设成 28。纯 Reactor 的 Native AOT
/// 没有 IXamlMetadataProvider，实测 XamlReader.Load("&lt;DataTemplate ...&gt;") 抛
/// XamlParseException「The type 'DataTemplate' was not found」。这里改为覆盖
/// BreadcrumbBarItem 默认样式引用的 ThemeResource 键（等效 28 号字），纯 C#、
/// 无运行时 XAML 解析、不碰 §18.4 那条崩溃路径。
/// </summary>
internal static class BreadcrumbNav
{
    /// <summary>设置页顶部那一行：官方 BreadcrumbPanel 的等价物。</summary>
    internal static Element Build()
    {
        var bar = BreadcrumbBar([Breadcrumb(Strings.SettingsBreadcrumb)])
            .Set(ConfigureBar);

        // bottom=20：面包屑行（NavigationView 内容 Grid 的 Row=0）与 Row=1 页面
        // 之间的留白。官方把这段空白放在 SettingsPage 的 ScrollViewer Padding 顶部
        // （Padding="20,20,20,0"），本样例按「导航下」的要求由外壳承担，页面自身
        // 保持零顶部 padding。数值是 DIP：当前 150% 缩放下 20 DIP = 30 物理像素，
        // 两臂同尺寸 UIA 实测面包屑 item 底 y=236、官方首个节标题 y=270，
        // 即内容顶需从 y=240 下移到 y=270。写成 30 DIP 会变成 45 物理像素而超调。
        return Border(HStack(4, bar))
            .Padding(20, 16, 20, 20);
    }

    private static void ConfigureBar(Mux.BreadcrumbBar control)
    {
        // DefaultBreadcrumbBarItemStyle 的 FontSize="{ThemeResource BreadcrumbBarItemThemeFontSize}"。
        // 在控件自己的资源字典里覆盖该键，ThemeResource 会就近命中。
        control.Resources["BreadcrumbBarItemThemeFontSize"] = 28.0;

        // 官方 x:Name="BreadcrumbNav" 在 UIA 上暴露成 AutomationId，对照脚本按此定位。
        Windows.UI.Xaml.Automation.AutomationProperties.SetAutomationId(control, "BreadcrumbNav");
    }
}
