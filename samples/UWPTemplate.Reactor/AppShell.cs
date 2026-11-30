using System;
using Windows.ApplicationModel;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using static Microsoft.UI.Reactor.Factories;

namespace UwpTemplateReactor;

/// <summary>
/// 纯 Reactor 复刻的 UWP 模板主壳，逐元素对齐原模板 MainPage.xaml(.cs)：
///   - 32 DIP 自定义标题栏（原 TitleBarArea：应用图标 + DisplayName，ExtendViewIntoTitleBar）
///     默认走 TitleBarLight：逐元素复刻官方 TitleBarArea（16×16 图标 +
///     CaptionTextBlockStyle 文字），并按官方 AppThemeManager.CustomizeTitleBar()
///     同步三大金刚键的配色。历史对照臂仍可用 Reactor 原生 TitleBar(...) 元素
///     （框架内部完成 ExtendsContentIntoTitleBar / SetTitleBar / 拖拽区 / 按钮主题）。
///   - NavigationView（Left/Top、内置 Settings、返回按钮、Home 项）
///   - 内容区顶部 BreadcrumbBar（仅 Settings 显示，对应原 BreadcrumbPanel）
///   - Home / Settings 内容切换（对应原 ContentFrame.Navigate）
///   - 外部链接确认 ContentDialog（对应原 ExternalOpenDialog）
/// 主题/材质/导航位置经 TemplateState 映射到 RequestedTheme / Backdrop / PaneDisplayMode
/// 及 TitleBar.PreferredTheme，与原 AppThemeManager 行为一致。
/// </summary>
class AppShell : Component
{
    const string HomeTag = "home";
    internal const string GitHubUrl = "https://github.com/Furry-Xiyi/UWP-Blank-Template";
    const string QQUrl = "https://qm.qq.com/q/UPnTGW164m";
    const string DiscordUrl = "https://discord.gg/4NScc8sEzw";
    const string FeedbackUrl = "https://forms.office.com/r/jzsFaQKCpr";

    /// <summary>
    /// 对齐官方 App.xaml.cs 的时机：官方在 OnLaunched 里首次建 Frame 时调
    /// AppThemeManager.LoadSettings()。本框架的根组件由 OnLaunched → StartPrimaryUi
    /// → OpenWindowCore → RootFactory 创建，所以把设置读盘放在这里，既不落在
    /// Application.Start 回调（构造期），也不占用首帧 Render 的 tree 阶段。
    /// </summary>
    public AppShell() => TemplateState.EnsureLoaded();

    // ── Phase C：骨架模式的回调盒子（每次 render 刷新，事件只接一次）──
    private ShellHandlers? _shellHandlers;


    public override Element Render()
    {
        // 默认关闭的 AOT 资源自检（LocalState/resource-probe.on 控制），只读。
        ResourceProbe.TryRun();

        // 官方导航模型：路由栈就是状态，页面是 render 的输出
        // （docs/guide/navigation.md「Basic Navigation」）。不用 Frame/Page，
        // 也不用 previousTag 手搓单层返回栈——返回栈、CanGoBack 都由 handle 维护。
        var nav = UseNavigation(ShellRoute.Home);
        var (theme, setTheme) = UseState(TemplateState.Theme);
        var (material, setMaterial) = UseState(TemplateState.Material);
        var (panePos, setPanePos) = UseState(TemplateState.PanePosition);
        var (pendingUri, setPendingUri) = UseState<string?>(null);
        // 首帧不挂载对话框（上游 QUICK-REFERENCE 的 x:Load="False" 建议，以及
        // 官方 ExternalOpenDialog 按需 new 的行为）；第一次打开时才建，之后常驻
        // 并由 IsOpen 的上升/下降沿驱动，避免卸载与 ShowAsync 收尾竞态。
        var (dialogMounted, setDialogMounted) = UseState(false);

        // 设置变化广播 → 重新渲染以套用新的 RequestedTheme / Backdrop / 导航位置
        UseEffect(() =>
        {
            void OnChanged()
            {
                setTheme(TemplateState.Theme);
                setMaterial(TemplateState.Material);
                setPanePos(TemplateState.PanePosition);
            }
            TemplateState.Changed += OnChanged;
            return () => TemplateState.Changed -= OnChanged;
        });


        void Navigate(string tag)
        {
            var route = tag == NavigationViewElement.SettingsTag
                ? ShellRoute.Settings
                : ShellRoute.Home;
            if (nav.CurrentRoute == route) return;
            nav.Navigate(route);
        }

        void GoBack()
        {
            // 官方 Reactor 全仓没有一处 ElementSoundPlayer.Play：返回声是 XAML
            // Frame::GoBackImpl 的产物，NavigationHandle 不复制它。这里只做栈操作，
            // 与官方 GalleryShell 的返回接线一致。
            if (nav.CanGoBack) nav.GoBack();
        }

        void OpenExternal(string url)
        {
            setDialogMounted(true);
            setPendingUri(url);
        }

        // ── 返回入口：NavigationView 内建返回键 ──
        // 与官方 MainPage.xaml 完全一致：IsBackButtonVisible="Visible" +
        // BackRequested → GoBack。位置、图标、ToolTip、可用性都由 NavigationView
        // 自己的模板与视觉状态管理，应用侧不碰模板内部元素。

        // ── 自定义标题栏（对齐官方模板 MainPage.TitleBarArea, Height=32）──
        // 默认走 TitleBarLight.Build：官方同款 32 DIP 自绘条（16×16 图标 +
        // CaptionTextBlockStyle 文字），且由 TitleBarLight 按官方配方写齐三大金刚键
        // 的 8 个颜色槽（透明背景 + 前景/hover/pressed/失焦随主题刷新）。
        // 不创建 MUX TitleBar 控件：它首次物化模板约 22ms，官方模板从不用它——
        // 那是样例的「UI 选择」而非 Reactor 框架税，故样例默认对齐官方实现。
        //
        // 历史 v8 对照臂的 TitleBar(...) 分支保留在 else 里：TitleBar 一挂载，
        // ReactorWindow 即推断 ExtendsContentIntoTitleBar=true、调 Window.SetTitleBar
        // 登记拖拽区并按 PreferredTheme 同步系统按钮明暗。需要复现历史基线时，
        // 把 TitleBarLight.Enabled 改回 marker 判定即可。
        Element titleBar = TitleBarLight.Enabled
            ? XamlHost(TitleBarLight.Build)
            : (TitleBar(Package.Current.DisplayName) with
            {
                // 原模板 ImgAppIcon.Source = new BitmapImage(Package.Current.Logo)
                Icon = BitmapIcon(Package.Current.Logo, showAsMonochrome: false),
                PreferredTheme = TemplateState.IsDark
                    ? WindowTitleBarTheme.Dark
                    : WindowTitleBarTheme.Light,
                IsBackButtonVisible = false,
                IsPaneToggleButtonVisible = false,
            })
            .HeightOption(WindowTitleBarHeight.Standard);

        // ── Phase C 快路径：首帧静态骨架来自 XAML（[ReactorXaml] → Load_X）──
        // 官方模板的快来自"编译期 XAML，运行时原生物化"；这里首帧不再逐元素 reconcile，
        // 而是让 XamlHost 直接接住 XAML 骨架（XBF 优先，文本回落），reconciler 只做
        // 动态补丁：本地化文案 / 选中项 / 返回可用性 / 导航·返回·点击事件。
        // 只在默认 Home 页且没有对话框时启用；Settings 与对话框仍走下面的全量路径。
        if (XamlPrefab.Enabled && nav.CurrentRoute == ShellRoute.Home && !dialogMounted)
        {
            var handlers = _shellHandlers ??= new ShellHandlers();
            handlers.ItemInvoked = Navigate;
            handlers.Back = GoBack;
            handlers.OpenExternal = OpenExternal;

            return Border(
                Grid(
                    [GridSize.Star()],
                    [GridSize.Auto, GridSize.Star()],
                    titleBar.Grid(row: 0),
                    XamlHost(
                        () => XamlPrefab.CreateShell(handlers),
                        c => XamlPrefab.UpdateShell(c, nav.CanGoBack)
                    ).Grid(row: 1)
                )
            )
            .RequestedTheme(theme)
            .Backdrop(material);
        }

        // ── 内容区：NavigationHost 把当前路由投影成页面（对应原 ContentFrame）──
        // 官方 docs/guide/navigation.md「NavigationView」：NavigationView 的 content
        // 直接接 NavigationHost，路由→元素写成 switch。返回栈由 NavigationHandle
        // 维护，不再手工记 prevTag；面包屑随 Settings 路由出现，等价于官方
        // ContentFrame_Navigated → UpdateBreadcrumb。
        Element body = NavigationHost(nav, route => route switch
        {
            ShellRoute.Settings => Grid(
                [GridSize.Star()],
                [GridSize.Auto, GridSize.Star()],
                BreadcrumbNav.Build().Grid(row: 0),
                Component<SettingsComponent, Action<string>>(OpenExternal).Grid(row: 1)),
            _ => Component<HomeComponent, Action<string>>(OpenExternal),
        });

        var navView = (NavigationView(
            [NavItem(Strings.HomeItem, icon: "\uE80F", tag: HomeTag)],
            content: body
        ) with
        {
            SelectedTag = nav.CurrentRoute == ShellRoute.Settings
                ? NavigationViewElement.SettingsTag
                : HomeTag,
            IsSettingsVisible = true,
            IsTitleBarAutoPaddingEnabled = false,
            PaneDisplayMode = panePos == "Top"
                ? Microsoft.UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top
                : Microsoft.UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left,
            // 官方模板："Visible" + BackRequested → 返回。可用性与返回动作都改由
            // NavigationHandle 驱动（CanGoBack / GoBack），与官方 Reactor 的
            // NavigationView 集成一致，不再依赖自记的 previousTag。
            IsBackButtonVisible = Microsoft.UI.Xaml.Controls.NavigationViewBackButtonVisible.Visible,
            IsBackEnabled = nav.CanGoBack,
            OnBackRequested = nav.CanGoBack ? GoBack : null,
            // 不再使用 Header 槽：面包屑已在 content 的 Grid.Row=0（见上）。
            AlwaysShowHeader = false,
            OnItemInvoked = tag => { if (tag is not null) Navigate(tag); },
        });

        // ── 外部链接确认对话框（对应原 ExternalOpenDialog）──
        // 原 resw：Primary="是"(确认打开) / Secondary="否" / DefaultButton=Secondary，
        // 原 MainPage.OpenExternalLink 判 result==Primary 才 LaunchUriAsync。
        // 首帧不创建对话框（官方 ExternalOpenDialog 是点击时才 new 的独立页面）；
        // 第一次打开后保持挂载，靠 IsOpen 上升/下降沿复用同一个 ContentDialog。
        Element? dialog = dialogMounted
            ? ((ContentDialog(
                Strings.DialogTitle,
                TextBlock(Strings.DialogMessage)
                    .ApplyStyle("BodyTextBlockStyle")
                    .TextWrapping(TextWrapping.Wrap)
                    .Margin(0, 16, 0, 0),
                Strings.DialogPrimary
            ) with
            {
                SecondaryButtonText = Strings.DialogSecondary,
                DefaultButton = ContentDialogButton.Secondary,
                IsOpen = pendingUri is not null,
                OnClosed = result =>
                {
                    // Primary = 是 → 打开链接；原模板同判据
                    if (result == ContentDialogResult.Primary && pendingUri is not null)
                        _ = Launcher.LaunchUriAsync(new Uri(pendingUri));
                    setPendingUri(null);
                },
            }).Grid(row: 1))
            : null;

        return Border(
            Grid(
                [GridSize.Star()],
                [GridSize.Auto, GridSize.Star()],
                titleBar.Grid(row: 0),
                navView.Grid(row: 1),
                dialog
            )
        )
        .RequestedTheme(theme)
        .Backdrop(material);
    }
}

/// <summary>
/// 应用路由。对应官方模板的 Home / Settings 两页，但按官方 Reactor 的导航模型
/// 用类型化路由表达（docs/guide/navigation.md「Defining Routes」），
/// 取代原先 setState(selectedTag) 的手工切换。
/// </summary>
enum ShellRoute
{
    Home,
    Settings,
}
