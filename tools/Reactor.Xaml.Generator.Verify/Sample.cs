// Verification fixture for Reactor.Xaml.Generator. This file is NOT compiled into the
// verify host (it is a <None> item); it is read as text and fed to the generator's
// Roslyn parse, so undefined Reactor/WinUI symbols are fine — the generator only reads
// syntax. It mirrors the static skeleton of samples/UWPTemplate.Reactor/AppShell.Render().
using Microsoft.UI.Reactor.Xaml.Generator;
using Microsoft.UI.Reactor.Core;

namespace ReactorVerifyApp;

class AppShell
{
    [ReactorXaml]
    public Element Render()
    {
        var nav = NavigationView(
                new[] { NavItem("主页", icon: "\uE80F", tag: "home") },
                content: null)
            with
            {
                IsSettingsVisible = true,
                IsTitleBarAutoPaddingEnabled = false,
                PaneDisplayMode = Microsoft.UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left,
            };

        var navPlaced = nav.Grid(row: 1);

        var shellGrid = Grid(
            new[] { GridSize.Star() },
            new[] { GridSize.Auto, GridSize.Star() },
            navPlaced);

        var shell = Border(shellGrid);

        return shell;
    }
}

class Home
{
    [ReactorXaml]
    public Element Build()
    {
        var welcome = TextBlock("欢迎使用 UWP 空白模板")
            .FontSize(24)
            .HorizontalAlignment(Microsoft.UI.Xaml.HorizontalAlignment.Center);

        var join = Button("在 GitHub 上查看", () => { })
            .Width(180)
            .ApplyStyle("AccentButtonStyle")
            .HorizontalAlignment(Microsoft.UI.Xaml.HorizontalAlignment.Center);

        var vstack = VStack(12, welcome, join)
            .HorizontalAlignment(Microsoft.UI.Xaml.HorizontalAlignment.Center)
            .VerticalAlignment(Microsoft.UI.Xaml.VerticalAlignment.Center);

        var home = Grid(
            new[] { GridSize.Star() },
            new[] { GridSize.Star() },
            vstack);

        return home;
    }
}
