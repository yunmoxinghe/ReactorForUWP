// 官方模板同款轻量标题栏：把 AppShell 的标题栏替换为自绘 32 DIP 条
// （应用图标 + DisplayName），逐元素对齐原模板 MainPage.xaml 的 TitleBarArea，
// 不再创建 MUX TitleBar 控件。
//
// 背景：按控件归因，MUX Microsoft.UI.Xaml.Controls.TitleBar 首次物化模板约 22ms，
// 而官方 UWP 模板从不用这个控件——那是样例的「UI 选择」，不是 Reactor 的框架税。
// 因此样例默认对齐官方：直接使用本自绘条。这 22ms 不再计入任何 Reactor 对照。
//
// 系统标题栏按钮（三大金刚键）的配色由 ApplyButtonColors 负责，逐槽对齐官方
// AppThemeManager.CustomizeTitleBar()；此前只做了 ExtendViewIntoTitleBar +
// SetTitleBar，按钮一直停留在系统默认色且不跟随应用主题。
//
// 对照臂保留：AppShell 里旧的 TitleBar(...) 分支仍在，若需复现历史 v8 基线
// （MUX TitleBar 成本），把下面的 Enabled 临时改回 marker 判定即可；
// 测量脚本的 titlebar-light.on marker 亦原样保留，只是现在默认已对齐。
using Microsoft.UI.Reactor.Hosting;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Core;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Grid = Windows.UI.Xaml.Controls.Grid;

namespace UwpTemplateReactor;

internal static class TitleBarLight
{
    // 默认对齐官方模板：始终使用轻量自绘条。
    // 历史 v8 对照臂（MUX TitleBar）可从 git 历史恢复这里的 marker 判定。
    internal static bool Enabled => true;

    // 库级主题事件只订一次：XamlHost 的 Build 理论上每个实例只跑一次，但静态事件
    // 不该随实例数叠加订阅。
    private static bool s_themeHooked;

    /// <summary>
    /// 官方 MainPage.xaml TitleBarArea 的逐元素等价物：
    /// Grid(Height=32, Transparent, Top) > StackPanel(Horizontal, Center, Margin=16,0,16,0)
    /// > Image(16x16, Margin=0,0,12,0, Source=Package.Current.Logo)
    /// + TextBlock(DisplayName, CaptionTextBlockStyle)。
    /// 整条注册为系统拖拽区。不创建任何 WinUI 模板控件。
    /// </summary>
    internal static FrameworkElement Build()
    {
        var bar = new Grid
        {
            Height = 32,
            Background = new SolidColorBrush(Colors.Transparent),
            VerticalAlignment = VerticalAlignment.Top,
        };

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(16, 0, 16, 0),
        };

        var icon = new Image
        {
            Width = 16,
            Height = 16,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
            Source = new BitmapImage(Package.Current.Logo),
        };

        var caption = new TextBlock
        {
            Text = Package.Current.DisplayName,
            VerticalAlignment = VerticalAlignment.Center,
        };
        // 官方 x:Name="TitleBarAppName" 会映射成 UIA AutomationId；外部探针/无障碍
        // 依赖这个 id，这里一并补齐，避免两臂控件树不一致。
        AutomationProperties.SetAutomationId(caption, "TitleBarAppName");
        // 官方 Style="{StaticResource CaptionTextBlockStyle}"：运行时从同一资源链取。
        // 资源尚未装载时退化为 12 DIP，不让样式查找拖垮首帧。
        try
        {
            if (Application.Current?.Resources is { } resources &&
                resources.TryGetValue("CaptionTextBlockStyle", out var value) &&
                value is Style captionStyle)
                caption.Style = captionStyle;
            else
                caption.FontSize = 12;
        }
        catch { caption.FontSize = 12; }

        row.Children.Add(icon);
        row.Children.Add(caption);
        bar.Children.Add(row);

        try
        {
            CoreApplication.GetCurrentView().TitleBar.ExtendViewIntoTitleBar = true;
            Window.Current.SetTitleBar(bar);
            ApplyButtonColors();
        }
        catch { /* 无窗口时跳过（devtools 宿主） */ }

        // 官方把 OnActualThemeChanged 挂在 Window.Current.Content 根元素上，
        // 主题切换时重跑 CustomizeTitleBar。这里挂在标题栏自身：RequestedTheme
        // 从根继承，ActualThemeChanged 同样会传播到子树；Loaded 时再刷一次，
        // 因为 Build() 阶段 ActualTheme 可能尚未解析出继承后的实际主题。
        bar.Loaded += (_, _) => ApplyButtonColors();
        bar.ActualThemeChanged += (_, _) => ApplyButtonColors();
        // 库级主题源：BackdropApplier.SyncRootTheme 把根树声明的 RequestedTheme
        // 同步到 Window.Content（窗口根 Frame）后，WinUI 2 重写 Mica tint 的同时
        // 由 WindowTheme.Changed 广播；这里不再依赖样例自己的设置广播来刷按钮。
        // 对齐官方 OnActualThemeChanged → CustomizeTitleBar()（App.xaml.cs:147-151）。
        if (!s_themeHooked)
        {
            s_themeHooked = true;
            WindowTheme.Changed += _ => ApplyButtonColors();
        }

        // 官方 MainPage_CoreWindowActivated：窗口失焦时标题文字降为 50% 不透明度。
        try
        {
            var coreWindow = Window.Current?.CoreWindow;
            if (coreWindow is not null)
            {
                coreWindow.Activated += (_, e) =>
                    caption.Opacity = e.WindowActivationState == CoreWindowActivationState.Deactivated ? 0.5 : 1.0;
            }
        }
        catch { /* 无 CoreWindow 时跳过 */ }

        return bar;
    }

    /// <summary>
    /// 官方 AppThemeManager.CustomizeTitleBar() 的等价物：三大金刚键
    /// （最小化 / 最大化 / 关闭）背景透明，前景 / hover / pressed / 失焦
    /// 共 8 个颜色槽按当前实际主题一次写齐。
    /// 颜色值与官方逐字一致（White/Black、#FF808080/#FFA0A0A0、
    /// #14FFFFFF/#14000000、pressed alpha=30）。
    /// </summary>
    internal static void ApplyButtonColors()
    {
        try
        {
            // bar.Loaded 可能早于 AppShell 首次 Render 的 TemplateState.EnsureLoaded()。
            // 这里补一次幂等加载，保证启动时读到的就是用户保存的主题，而不是
            // ElementTheme.Default 回落到系统深色（会把三大金刚键写成白色）。
            TemplateState.EnsureLoaded();

            var tb = ApplicationView.GetForCurrentView().TitleBar;
            tb.ButtonBackgroundColor = Colors.Transparent;
            tb.ButtonInactiveBackgroundColor = Colors.Transparent;

            // 官方 AppThemeManager.GetIsDarkTheme()：窗口根 ActualTheme 优先，
            // Default 时回落 Application.Current.RequestedTheme。库级 WindowTheme.IsDark
            // 就是这个判据；BackdropApplier 每帧同步窗口根后，应用内切主题也能读到。
            // 不再用 TemplateState.IsDark：那是样例自己的状态副本，与窗口根可能不同步。
            var isDark = WindowTheme.IsDark;
            var fg = isDark ? Colors.White : Colors.Black;
            var inactiveFg = isDark
                ? Color.FromArgb(255, 128, 128, 128)
                : Color.FromArgb(255, 160, 160, 160);
            var hoverBg = isDark
                ? Color.FromArgb(20, 255, 255, 255)
                : Color.FromArgb(20, 0, 0, 0);

            tb.ButtonForegroundColor = fg;
            tb.ButtonInactiveForegroundColor = inactiveFg;
            tb.ButtonHoverBackgroundColor = hoverBg;
            tb.ButtonHoverForegroundColor = fg;
            tb.ButtonPressedBackgroundColor = Color.FromArgb(30, hoverBg.R, hoverBg.G, hoverBg.B);
            tb.ButtonPressedForegroundColor = fg;
        }
        catch { /* 无窗口 / 平台不支持时忽略，不拖垮首帧与主题切换 */ }
    }

}
