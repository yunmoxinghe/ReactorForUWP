using System;
using System.IO;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Elements;
using Microsoft.UI.Reactor.Xaml.Generator;   // [ReactorXaml] (emitted by the source generator)
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Mux = Microsoft.UI.Xaml.Controls;
using static Microsoft.UI.Reactor.Factories;

namespace UwpTemplateReactor;

// ════════════════════════════════════════════════════════════════════════
//  Phase C — 首帧走 XAML 骨架（[ReactorXaml]），reconciler 只接管动态补丁
// ════════════════════════════════════════════════════════════════════════
//
//  官方 UWP 模板首帧为什么快：UI 是编译期 XAML（XBF），运行时 LoadComponent 原生物化，
//  没有"逐元素新建控件 + 套模板 + 挂事件"的托管 reconcile。
//
//  这里把 AppShell 的**静态骨架**（NavigationView + 它的 MenuItem/Icon/模板，以及 Home
//  页的 Grid/StackPanel/TextBlock/Button）用 [ReactorXaml] 声明出来。Reactor.Xaml.Generator
//  在编译期把它翻成 WinUI 2 XAML；Load_X() 先试 LoadComponent（VS 构建产出的 XBF，与官方
//  InitializeComponent 同路径），无 XBF 时回落 XamlReader.Load。
//
//  Reactor 侧只保留：TitleBar（窗口级）、主题/材质、以及**动态补丁**（本地化文案、
//  选中项、返回按钮可用性、导航/返回/点击事件）。这就是"壳走 XAML、内容由代码补"。
//
//  注意类型域：NavigationView / NavigationViewItem 属于 WinUI 2（Microsoft.UI.Xaml.Controls），
//  与平台类型 Windows.UI.Xaml.Controls 同名但**不同**——所以下面统一用 Mux 别名。
//
//  开关：LocalFolder 下存在 xaml-prefab.on 时启用（默认关闭）。
//
//  实测（AOT，24 样本/臂，activate→visible，见 artifacts/ab-xaml-prefab-xbf.log）：
//    · 没有 XBF（只有 XamlReader 文本解析）：骨架 463ms vs 全量 416ms —— 慢 48ms；
//    · 有 XBF（-p:ReactorXamlXbfHost=true，诊断确认 nav/home 均 XBF_HIT）：
//      骨架 340ms vs 全量 332ms —— 仍慢 8ms；官方模板 307ms。
//  也就是说：编译期 XBF 把「解析 XAML 文本」这一项彻底省掉了（-48ms → -8ms），
//  但骨架臂还要多做一次 LoadComponent（Home 页）+ 一遍 FindFirst 动态补丁，
//  这两项把收益吃干。所以默认仍走全量路径；骨架只在「壳特别大、补丁特别少」的
//  场景才可能翻正。

/// <summary>
/// 静态骨架声明。[ReactorXaml] 方法由 Reactor.Xaml.Generator 翻译成 XAML，不参与运行时构建。
/// </summary>
internal static class ShellSkeleton
{
    /// <summary>NavigationView 壳：MenuItem + FontIcon + 模板全部来自 XAML 骨架。</summary>
    [ReactorXaml]
    internal static Element BuildShellNav()
    {
        var nav = (NavigationView(
            [NavItem("", icon: "\uE80F", tag: "home")],
            content: null
        ) with
        {
            IsSettingsVisible = true,
            IsTitleBarAutoPaddingEnabled = false,
            PaneDisplayMode = Mux.NavigationViewPaneDisplayMode.Left,
            // 与官方 MainPage.xaml 同构：内建返回键可见，事件在 CreateShell 里接。
            IsBackButtonVisible = Mux.NavigationViewBackButtonVisible.Visible,
            AlwaysShowHeader = false,
        });
        return nav;
    }

    /// <summary>Home 页：居中 StackPanel + 标题 + 强调按钮。</summary>
    [ReactorXaml]
    internal static Element BuildHome()
    {
        var grid = Grid(
            [GridSize.Star()],
            [GridSize.Star()],
            VStack(12,
                TextBlock("")
                    .HorizontalAlignment(HorizontalAlignment.Center)
                    .FontSize(24),
                Button("", () => { })
                    .ApplyStyle("AccentButtonStyle")
                    .Width(180)
                    .HorizontalAlignment(HorizontalAlignment.Center)
            )
            .HorizontalAlignment(HorizontalAlignment.Center)
            .VerticalAlignment(VerticalAlignment.Center)
        );
        return grid;
    }
}

/// <summary>挂到骨架控件上的最新回调（每次 render 刷新，事件只接一次）。</summary>
internal sealed class ShellHandlers
{
    internal Action<string>? ItemInvoked;
    internal Action? Back;
    internal Action<string>? OpenExternal;
}

/// <summary>骨架物化 + 动态补丁。</summary>
internal static class XamlPrefab
{
    private const string OnMarkerName = "xaml-prefab.on";

    /// <summary>骨架模式开关（进程级，启动时读一次；默认关闭，见文件头实测结论）。</summary>
    internal static readonly bool Enabled = File.Exists(PathOf(OnMarkerName));

    internal static UIElement? CreateShellNav() => ShellSkeleton_BuildShellNav_ReactorXaml.Load_BuildShellNav();

    internal static UIElement? CreateHome() => ShellSkeleton_BuildHome_ReactorXaml.Load_BuildHome();

    private static string PathOf(string fileName)
    {
        try
        {
            return Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, fileName);
        }
        catch
        {
            return "";
        }
    }

    /// <summary>
    /// 物化 NavigationView 骨架并接上动态部分。每次 mount 都新建一棵（切换页面后会重新挂载，
    /// 已挂载过的 UIElement 不能再次 parent）。
    /// </summary>
    internal static FrameworkElement CreateShell(ShellHandlers h)
    {
        var nav = (Mux.NavigationView)CreateShellNav()!;

        // ── 动态补丁 1：本地化菜单文案（XAML 骨架里是空串，文案运行时从 resw 取）──
        var homeItem = (Mux.NavigationViewItem)nav.MenuItems[0];
        homeItem.Content = Strings.HomeItem;

        // ── 动态补丁 2：Home 内容（同样是 XAML 骨架）+ 文案 + 点击 ──
        var home = CreateHome()!;
        var stack = FindFirst<StackPanel>(home);
        if (stack is not null)
        {
            if (FindFirst<TextBlock>(stack) is { } tb) tb.Text = Strings.HomeWelcome;
            if (FindFirst<Button>(stack) is { } btn)
            {
                btn.Content = Strings.HomeJoinButton;
                // 与全量路径一致：FocusOnly 消去点击 Invoke 音，只留弹窗聚焦的一声。
                btn.ElementSoundMode = Windows.UI.Xaml.ElementSoundMode.FocusOnly;
                btn.Click += (_, __) => h.OpenExternal?.Invoke(AppShell.GitHubUrl);
            }
        }
        nav.Content = home;

        // ── 动态补丁 3：选中项 + 事件（只接一次，回调经 ShellHandlers 取最新值）──
        nav.SelectedItem = homeItem;
        nav.ItemInvoked += (_, e) =>
        {
            if (e.IsSettingsInvoked)
            {
                h.ItemInvoked?.Invoke(NavigationViewElement.SettingsTag);
                return;
            }
            if ((e.InvokedItemContainer as Mux.NavigationViewItem)?.Tag is string tag)
                h.ItemInvoked?.Invoke(tag);
        };
        nav.BackRequested += (_, __) => h.Back?.Invoke();

        WriteDiag();   // 诊断：XBF 命中 / 回落原因（仅 xaml-diag.on 存在时写文件）
        return nav;
    }

    /// <summary>每次 render 后的增量补丁（当前只有返回按钮可用性随状态变）。</summary>
    internal static void UpdateShell(FrameworkElement control, bool canGoBack)
    {
        // 返回键就是内建那个（IsBackButtonVisible=Visible），可用性写回 NavigationView。
        if (control is Mux.NavigationView nav && nav.IsBackEnabled != canGoBack)
            nav.IsBackEnabled = canGoBack;
    }

    /// <summary>
    /// 诊断：把「这次到底是 XBF 命中还是文本回落」写到 LocalFolder\xaml-diag.txt。
    /// 只在 LocalFolder 下存在 xaml-diag.on 时写（默认不产生任何文件）。
    /// 目的：骨架臂的耗时差异必须能用「走哪条路径」解释，而不是靠猜。
    /// </summary>
    private static void WriteDiag()
    {
        try
        {
            if (!File.Exists(PathOf("xaml-diag.on"))) return;
            var navReason = ShellSkeleton_BuildShellNav_ReactorXaml.XbfFallbackReason;
            var homeReason = ShellSkeleton_BuildHome_ReactorXaml.XbfFallbackReason;
            File.WriteAllText(PathOf("xaml-diag.txt"),
                "nav=" + (navReason ?? "XBF_HIT") + "\n" +
                "home=" + (homeReason ?? "XBF_HIT") + "\n");
        }
        catch { /* 诊断永远不致命 */ }
    }

    private static T? FindFirst<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T hit) return hit;
        // Panel / Border 的子项在离开可视化树时也可靠；VisualTreeHelper 只作为兜底。
        if (root is Panel panel)
        {
            for (int i = 0; i < panel.Children.Count; i++)
                if (FindFirst<T>(panel.Children[i]) is { } inPanel) return inPanel;
            return null;
        }
        if (root is Border border && border.Child is { } child)
            return FindFirst<T>(child);
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            if (FindFirst<T>(VisualTreeHelper.GetChild(root, i)) is { } found) return found;
        }
        return null;
    }
}
