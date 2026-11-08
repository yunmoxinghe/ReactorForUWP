// 主题单一入口：应用内切换 + 跟随系统主题，统一驱动「内容树」与「窗口云母宿主」。
//
// 之前模板的写法有两个断链：
//   1. GalleryShell 只在自己那层 Border 上写 RequestedTheme(Dark/Light)，而 Mica 材质挂在
//      BackdropApplier 的窗口根 Frame 上（Window.Current.Content）。根 Frame 的 RequestedTheme
//      仍是 Default，永远跟随 Application 启动时的主题 —— 于是「内容变暗、云母仍是亮的」。
//   2. UseState(false) 写死浅色，既没有读系统主题，也没有订阅系统主题变化，系统切成深色
//      后应用毫无反应。
//
// 现在把两者合到一处：本类解析出唯一的 ElementTheme，同时写到
//   (a) Application.Current.RequestedTheme（应用级，标题栏/系统资源按它走）；
//   (b) Window.Current.Content.RequestedTheme（Mica 附着的窗口根 Frame）。
// (b) 的 ActualThemeChanged 会被 WinUI 2 的 BackdropMaterialState 接住并重写 Mica tint，
// 于是云母、卡片画刷、代码高亮、系统标题栏按钮配色全部同步。
using System;
using Microsoft.UI.Reactor;
using WinUIGalleryReactor.Diagnostics;
using Windows.UI;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;

namespace WinUIGalleryReactor;

/// <summary>应用主题来源。默认是跟随系统，用户显式选过之后才锁定。</summary>
public enum AppThemeMode
{
    System = 0,
    Light = 1,
    Dark = 2,
}

/// <summary>进程级主题状态。所有写入都在 UI 线程上执行。</summary>
internal static class GalleryTheme
{
    private static readonly UISettings s_uiSettings = new();
    private static readonly object s_gate = new();
    private static bool s_started;
    private static AppThemeMode s_mode = AppThemeMode.System;
    private static ElementTheme s_effective = ElementTheme.Light;
    // 只在「有效主题」或「模式」真的变了时通知 shell。UISettings.ColorValuesChanged
    // 在系统主题切换时会连发多次，重复通知会白白触发多轮组件重渲染。
    private static AppThemeMode s_notifiedMode = (AppThemeMode)(-1);

    /// <summary>主题变化（含系统主题变更）后触发，供 shell 刷新图标/提示。</summary>
    public static event Action? Changed;

    public static AppThemeMode Mode => s_mode;
    public static ElementTheme Effective => s_effective;
    public static bool IsDark => s_effective == ElementTheme.Dark;
    public static bool FollowsSystem => s_mode == AppThemeMode.System;

    /// <summary>
    /// 在 UI 线程调用一次（ReactorApp.Run 的 configure 回调）。解析当前系统主题、
    /// 应用一次，并挂上系统主题变化监听。重复调用是幂等的。
    /// </summary>
    public static void Start()
    {
        lock (s_gate)
        {
            if (s_started) return;
            s_started = true;
        }

        s_uiSettings.ColorValuesChanged += OnColorValuesChanged;
        Apply("Start");
    }

    /// <summary>Settings 里的三选一。选回 System 会立刻重新跟随系统。</summary>
    public static void SetMode(AppThemeMode mode)
    {
        s_mode = mode;
        Apply("SetMode:" + mode);
    }

    /// <summary>顶栏按钮：在浅/深之间切换（一旦点过就不再跟随系统）。</summary>
    public static void Toggle()
    {
        SetMode(IsDark ? AppThemeMode.Light : AppThemeMode.Dark);
    }

    // UISettings.ColorValuesChanged 在线程池线程上回调，必须切回 UI 线程才能碰
    // Application / Window.Current.Content / DependencyObject。
    private static void OnColorValuesChanged(UISettings sender, object args)
    {
        if (s_mode != AppThemeMode.System) return;

        var dispatcher = ReactorApp.UIDispatcher;
        if (dispatcher is not null)
        {
            dispatcher.TryEnqueue(() => Apply("SystemThemeChanged"));
            return;
        }

        // 启动极早期还没有 DispatcherQueue：退化为直接应用（此时通常仍在 UI 线程）。
        try { Apply("SystemThemeChanged(no-dispatcher)"); }
        catch (Exception ex) { GalleryEntryDiagnostics.Log("THEME_APPLY_FAILED " + ex); }
    }

    private static void Apply(string reason)
    {
        var theme = ResolveTheme();
        var changed = theme != s_effective;
        s_effective = theme;

        // 运行时唯一官方路径：元素级 FrameworkElement.RequestedTheme，作用域为子树、
        // 可被更深层覆盖。Application.Current.RequestedTheme 在 UWP 运行时不可写
        // （NotSupportedException），因此不再尝试写应用级主题。
        //
        // 窗口根：BackdropApplier 挂 Mica 附加属性的那层 Frame。写它的
        // RequestedTheme 会触发 ActualThemeChanged，WinUI 2 的 BackdropMaterialState
        // 随即重写 Mica tint —— 这就是「云母接上应用主题」的那一步。
        try
        {
            if (Window.Current?.Content is FrameworkElement root && root.RequestedTheme != theme)
                root.RequestedTheme = theme;
        }
        catch (Exception ex) { GalleryEntryDiagnostics.Log("THEME_ROOT_REQUEST_FAILED " + ex.Message); }

        GalleryEntryDiagnostics.Log($"THEME_APPLY reason={reason} mode={s_mode} theme={theme} changed={changed}");

        // 不调用 Theme.NotifyResourcesChanged()。库文档（Core/Theme.cs:293）明确写着
        // 「Not needed for a Light/Dark/high-contrast switch (RequestedTheme)」：它做的是
        // 绕过 memoization 与所有 structural skip 的【全树 force full render】，只用于
        // 运行时编辑 Application.Resources。主题切换由框架按有效主题子树驱动：
        //   - {ThemeResource} Style setter（ThemeBindings）由 WinUI 2 原生重求值；
        //   - ThemeRef-backed ResourceOverrides 由 Reconciler 在有效主题变化的子树上
        //     重新应用（ChildDiffHints.IsThemeSensitive 只在必要时拒绝跳过）。
        if (changed || s_notifiedMode != s_mode)
        {
            s_notifiedMode = s_mode;
            Changed?.Invoke();
        }
    }

    private static ElementTheme ResolveTheme()
    {
        var appTheme = s_mode switch
        {
            AppThemeMode.Light => ElementTheme.Light,
            AppThemeMode.Dark => ElementTheme.Dark,
            _ => SystemTheme(),
        };
        return appTheme;
    }

    /// <summary>
    /// UWP 没有直接的 "系统深浅色" API；官方示例通用的做法是用
    /// UISettings.GetColorValue(UIColorType.Background) 的亮度判断：
    /// 深色模式返回接近黑，浅色模式返回接近白。
    /// </summary>
    private static ElementTheme SystemTheme()
    {
        try
        {
            var c = s_uiSettings.GetColorValue(UIColorType.Background);
            // 亮度加权；阈值 128 把黑白两档稳稳分开。
            var luminance = (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
            return luminance < 128 ? ElementTheme.Dark : ElementTheme.Light;
        }
        catch (Exception ex)
        {
            GalleryEntryDiagnostics.Log("THEME_SYSTEM_PROBE_FAILED " + ex.Message);
            return Application.Current?.RequestedTheme == ApplicationTheme.Dark
                ? ElementTheme.Dark
                : ElementTheme.Light;
        }
    }
}
