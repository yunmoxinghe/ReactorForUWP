// Phase C 验证样本：AppShell 的「纯静态壳」骨架。
// 只放生成器能安全抽出的静态子集；动态部分（TitleBar 图标/主题、SelectedTag、
// PaneDisplayMode 运行时切换、OnItemInvoked、RequestedTheme、NavigationView.Content、
// 对话框）全部故意不写在这里——它们由运行时 Reactor reconciler 接管。
//
// 写法注意：生成器当前对「局部变量 + with {...}」形态支持最完整（对照 Sample.cs）。
// 内联方法链（如 NavigationView(...).IsSettingsVisible(true).Grid(...)）暂不完整，
// 所以这里用 var nav = (NavigationView(...) with {...}).Grid(...) 的变量写法。
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;
using Microsoft.UI.Xaml.Controls;

namespace ReactorXamlVerify;

static class ShellSkeleton
{
    // 与官方模板 MainPage + 本仓 AppShell 同构的静态壳。
    // 行定义 [Auto, Star]：标题栏行(动态注入)/导航行；列定义 [Auto, Star] 跨满。
    // TitleBar 不放这里（生成器排除自定义 TitleBar，运行时由 Reactor 注入 row0）。
    [ReactorXaml]
    public static Element Render()
    {
        var nav = (NavigationView(
            [NavItem("主页", icon: "\uE80F", tag: "home")],
            content: null
        ) with
        {
            IsSettingsVisible = true,
            IsTitleBarAutoPaddingEnabled = false,
            PaneDisplayMode = Microsoft.UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left,
        })
        .Grid(row: 1, column: 0, columnSpan: 2);

        return Border(
            Grid(
                [GridSize.Auto, GridSize.Star()],
                [GridSize.Auto, GridSize.Star()],
                nav
            )
        );
    }
}
