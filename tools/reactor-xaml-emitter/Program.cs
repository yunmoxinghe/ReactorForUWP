using System;
using System.IO;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;
using Windows.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ReactorXamlEmitter
{
    /// <summary>
    /// Drives <see cref="ReactorXamlEmitter"/> against the *static* skeleton of the
    /// UWPTemplate home screen: builds the Reactor DSL tree with the real factories,
    /// then emits WinUI 2 XAML. TitleBar (custom Reactor element) and the
    /// NavigationView content (Home/Settings swap) are intentionally excluded —
    /// those are filled by the Reactor runtime after LoadComponent.
    /// </summary>
    public static class Program
    {
        public static void Main()
        {
            var outDir = Path.GetDirectoryName(
                System.Reflection.Assembly.GetExecutingAssembly().Location) ?? ".";
            var repo = @"C:\Users\gold\source\repos\ReactorForUWP";

            // ── Shell: Border > Grid[*, Auto,*] > NavigationView(menu) ──
            var nav = NavigationView(
                    new[] { NavItem("主页", icon: "\uE80F", tag: "home") },
                    content: null)
                with
                {
                    IsSettingsVisible = true,
                    IsTitleBarAutoPaddingEnabled = false,
                    PaneDisplayMode = NavigationViewPaneDisplayMode.Left,
                };
            var navPlaced = nav.Grid(row: 1);
            var shellGrid = Grid(
                new[] { GridSize.Star() },
                new[] { GridSize.Auto, GridSize.Star() },
                navPlaced);
            var shell = Border(shellGrid);

            var shellXaml = ReactorXamlEmitter.Emit(shell);
            File.WriteAllText(Path.Combine(repo, "tools", "reactor-xaml-emitter", "MainPageShell.xaml"), shellXaml);

            // ── Home content: Grid[*,*] > VStack(12) > TextBlock(24) + Button(accent) ──
            var welcome = TextBlock("欢迎使用 UWP 空白模板")
                .FontSize(24)
                .HorizontalAlignment(HorizontalAlignment.Center);
            var join = Button("在 GitHub 上查看", () => { })
                .Width(180)
                .HorizontalAlignment(HorizontalAlignment.Center);
            ReactorXamlEmitter.StyleHints[join] = "AccentButtonStyle";
            var vstack = VStack(12, welcome, join)
                .HorizontalAlignment(HorizontalAlignment.Center)
                .VerticalAlignment(VerticalAlignment.Center);
            var home = Grid(
                new[] { GridSize.Star() },
                new[] { GridSize.Star() },
                vstack);

            var homeXaml = ReactorXamlEmitter.Emit(home);
            File.WriteAllText(Path.Combine(repo, "tools", "reactor-xaml-emitter", "HomePage.xaml"), homeXaml);

            Console.WriteLine(shellXaml);
            Console.WriteLine();
            Console.WriteLine(homeXaml);
        }
    }
}
