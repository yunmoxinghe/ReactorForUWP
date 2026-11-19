// handbuilt 臂：用直接 WinRT 调用手写「与 AppShell 首帧同构」的控件树，
// 再经 XamlHost 挂到同一个 Reactor 宿主里。
//
// 为什么需要这条臂：legacy 的 render 是 60ms（tree 21 + reconcile 39 左右的量级），
// textonly 只有 8ms。这两个数只说明「钱花在 AppShell 这棵树上」，不能说明
// 「其中多少是声明式模型自己收的税」。把同一棵树改用 new Grid()/new NavigationView()
// 手写，宿主、资源、挂载点全部不变，差值就是声明式税：
//
//     T_declarative = legacy.render − handbuilt.reconcile
//
// 一致性约定（与 AppShell 首帧 Home 页、无对话框那条路径逐项对齐）：
//   Border(RequestedTheme=theme) > Grid[Auto,Star]
//     row0 32 DIP 标题栏：BitmapIcon(Package.Logo) + TextBlock(DisplayName)
//     row1 MUX.NavigationView(Left, Settings 可见, 返回按钮可见, TitleBarAutoPadding=false)
//           菜单项 Home（FontIcon E80F, Tag=home, 选中）+ 内容 Grid > StackPanel > TextBlock/Button
//
// 已知差异（记在这里，读数据时必须一起读）：
//   1. legacy 的 TitleBar(...) 是 Reactor 元素，内部还会做系统 caption 按钮主题同步；
//      这里只做 ExtendViewIntoTitleBar + SetTitleBar 这两件影响布局与拖拽区的事。
//   2. legacy 的 .Backdrop(material) 走 SystemBackdrop；这里跳过（材质不影响装配成本，
//      但会让两条臂的背景视觉不同）。
//   3. 事件注册保留（ItemInvoked / Click），处理体是空实现——legacy 的处理体只改状态，
//      不产生可观成本。
//
// 开关：LocalFolder 下存在 root-handbuilt.on 时启用（默认关闭）。
using System;
using Windows.ApplicationModel;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Mux = Microsoft.UI.Xaml.Controls;
using Grid = Windows.UI.Xaml.Controls.Grid;
using static Microsoft.UI.Reactor.Factories;

namespace UwpTemplateReactor;

/// <summary>
/// 手写根：把 <see cref="HandbuiltRoot.Build"/> 造好的原生树交给 XamlHost。
/// 组件本身不建任何 element 子树，因此 RENDER_phase 的 tree 段 ≈ 0，
/// reconcile 段就是「纯 WinRT 装配」的耗时。
/// </summary>
internal sealed class HandbuiltRoot : Component
{
    public override Element Render() => XamlHost(Build);

    /// <summary>
    /// 逐项对齐 AppShell 首帧（Home、无对话框、无返回历史）的手写版本。
    /// 只允许用公开 WinRT API，不允许调 Reactor 的工厂——否则测的就不是原生装配了。
    /// </summary>
    private static FrameworkElement Build()
    {
        var theme = TemplateState.Theme;

        // ── row 1：NavigationView + Home 内容 ─────────────────────────────
        var welcome = new TextBlock
        {
            Text = Strings.HomeWelcome,
            FontSize = 24,
            HorizontalAlignment = HorizontalAlignment.Center,
        };

        var join = new Button
        {
            Content = Strings.HomeJoinButton,
            Width = 180,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        try
        {
            if (Application.Current.Resources.TryGetValue("AccentButtonStyle", out var styleObj)
                && styleObj is Style accent)
                join.Style = accent;
        }
        catch { /* 资源缺失时退回默认样式，不改变装配成本量级 */ }
        join.Click += (_, __) => { /* 等价于 legacy 的 openExternal 占位 */ };

        var stack = new StackPanel
        {
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        stack.Children.Add(welcome);
        stack.Children.Add(join);

        var homeGrid = new Grid();
        homeGrid.Children.Add(stack);

        var homeItem = new Mux.NavigationViewItem
        {
            Content = Strings.HomeItem,
            Tag = "home",
            Icon = new FontIcon { Glyph = "\uE80F" },
        };

        var nav = new Mux.NavigationView
        {
            PaneDisplayMode = Mux.NavigationViewPaneDisplayMode.Left,
            IsSettingsVisible = true,
            IsTitleBarAutoPaddingEnabled = false,
            IsBackButtonVisible = Mux.NavigationViewBackButtonVisible.Visible,
            IsBackEnabled = false,
            Content = homeGrid,
        };
        nav.MenuItems.Add(homeItem);
        nav.SelectedItem = homeItem;
        nav.ItemInvoked += (_, __) => { /* 等价于 legacy 的 Navigate 占位 */ };

        // ── row 0：32 DIP 标题栏（应用图标 + 显示名）──────────────────────
        var dragBar = new Grid { Height = 32 };
        dragBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        dragBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var icon = new BitmapIcon
        {
            UriSource = Package.Current.Logo,
            ShowAsMonochrome = false,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 8, 0),
        };
        var caption = new TextBlock
        {
            Text = Package.Current.DisplayName,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 12,
        };
        Grid.SetColumn(icon, 0);
        Grid.SetColumn(caption, 1);
        dragBar.Children.Add(icon);
        dragBar.Children.Add(caption);

        // ── 外壳：Border > Grid[Auto,Star] ────────────────────────────────
        var rootGrid = new Grid();
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(dragBar, 0);
        Grid.SetRow(nav, 1);
        rootGrid.Children.Add(dragBar);
        rootGrid.Children.Add(nav);

        var root = new Border
        {
            RequestedTheme = theme,
            Child = rootGrid,
        };

        // 沉浸式标题栏：与 legacy 的 TitleBar(...) 效果对齐（只保留影响布局/拖拽的部分）。
        try
        {
            // UWP 用 CoreApplicationViewTitleBar；ApplicationView.TitleBar 上没有这个属性。
            Windows.ApplicationModel.Core.CoreApplication.GetCurrentView().TitleBar
                .ExtendViewIntoTitleBar = true;
            Window.Current.SetTitleBar(dragBar);
        }
        catch { /* 无窗口/无视图时（devtools 宿主）跳过 */ }

        return root;
    }
}
