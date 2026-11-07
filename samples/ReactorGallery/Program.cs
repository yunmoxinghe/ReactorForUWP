// UWP 入口外壳（登记在案的 UWP 重写，见 tools/verify-gallery-untouched.py）。
//
// 官方 WinAppSDK 版本这里是顶级语句。UWP 打包应用不能沿用：平台上没有
// "可激活的 WinRT Application 类"这个对应物——纯 CLR 的 Application 子类
// 没有 winmd / 组件注册，combase 按清单 EntryPoint 去激活会得到
// 0x800F1000（MoAppCrash，托管代码尚未执行就 fail-fast）。
//
// 因此把入口自包含成一个带命名空间的 public static class Program + 显式
// Main：由 .NET 启动 stub 直接调用，不依赖任何 WinRT 激活，形态与同仓已
// 跑通的 UwpLifecycleProbe/Program.cs 一致。进程里唯一的 Application
// 实例仍是 ReactorApp.Run 内部 Application.Start(_ => new ReactorApplication())
// 创建的那个，本类不继承 Application、也不参与 XAML 激活链。
using System;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using WinUIGalleryReactor;
using WinUIGalleryReactor.Diagnostics;
using Windows.System;
using static Microsoft.UI.Reactor.Factories;

namespace WinUIGalleryReactor;

public static class Program
{
    // DIAG: 读取 WinRT stowed exception 的原始错误文本。
    [DllImport("combase.dll", PreserveSig = true)]
    private static extern int RoGetMatchingRestrictedErrorInfo(int hr, out IntPtr ppRestrictedErrorInfo);

    [ComImport, Guid("82BA7092-4C88-427D-A7BC-16DD93FEB67E")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IRestrictedErrorInfo
    {
        void GetErrorDetails(
            [MarshalAs(UnmanagedType.BStr)] out string description,
            out int errorCode,
            [MarshalAs(UnmanagedType.BStr)] out string restrictedDescription,
            [MarshalAs(UnmanagedType.BStr)] out string capabilitySid);
        [return: MarshalAs(UnmanagedType.BStr)]
        string GetReference();
    }

    private static bool _logStarted;

    public static void Main()
    {
        Log("MAIN");

        // 崩溃日志器：多数崩溃（WER 里的 combase 0x80004005 / E_FAIL 这一类 COM 异常）
        // 会以未处理异常形式冒泡到 UI 线程或 await 任务，能被下面两个托管处理器捕获。
        // 把完整托管栈写进 LocalState/crash-log.txt，下一次崩溃即可直接定位到出错的
        // Reactor/页面代码行（0xc0000409 这类 fail-fast 是原生快速失败，托管处理器抓不到，
        // 那类靠看门狗的 mini-dump 或 WER LocalDumps）。
        InstallCrashLogger();

        try
        {
            // Deep linking, step 1: if a `reactor-gallery-uwp://` link launched us while a gallery
            // is already running, hand the activation over and exit instead of opening a second
            // window. Must happen before WinUI bootstraps.
            if (GalleryActivation.TryRedirectToRunningInstance())
            {
                Log("REDIRECTED_TO_RUNNING_INSTANCE");
                return;
            }

            // Deep linking, step 2: make `reactor-gallery-uwp://` clickable. Unpackaged builds have
            // to register themselves under HKCU; the MSIX flavour declares the scheme in
            // Package.appxmanifest instead, so this call no-ops there.
            GalleryProtocol.EnsureRegistered();

            // No explicit width/height: the gallery is content-heavy and benefits from a
            // window proportional to the display, which is what the OS default gives
            // (~3/4 of the work area). This is also the sample that dogfoods the spec 036
            // §4.1 "unset size defers to the OS" path.
            //
            // The icon is declared once, here: it drives the caption/Alt-Tab icon, and the
            // shell's TitleBar inherits it rather than restating the path.
            Log("RUN_BEGIN");
            ReactorApp.Run<WinUIGalleryReactor.GalleryShell>("WinUI Gallery (Reactor)",
                icon: WindowIcon.FromPath("Assets/GalleryIcon.ico"),
                configure: host =>
                {
                    XamlInterop.Register(host.Reconciler);
                    // DockManager is constructed directly (no factory), so its handler must be
                    // registered up front for the Docking gallery page to mount.
                    Microsoft.UI.Reactor.Docking.Native.DockingNativeInterop.Register(host.Reconciler);
                    // 诊断：UI 线程卡死看门狗（定位"执行任何操作都卡死"）。
                    HangWatchdog.Start(ReactorApp.UIDispatcher!);

                    // 主题：解析系统深浅色并挂上系统主题变化监听；同时把结果写到
                    // 窗口根 Frame（Mica 附着层），这样云母材质与应用主题不再脱节。
                    GalleryTheme.Start();

                    // 运行时自检（写到包私有 LocalState/startup.log）：切主题后可直接核对
                    // 语义画刷是否按 Light/Dark 区分、caption 按钮是否保持透明。
                    ReactorApp.UIDispatcher?.TryEnqueue(() =>
                    {
                        try
                        {
                            foreach (var key in new[]
                            {
                                "TextFillColorPrimaryBrush", "ControlFillColorDefaultBrush",
                                "CardBackgroundFillColorDefaultBrush", "CardStrokeColorDefaultBrush",
                            })
                            {
                                var lightB = Microsoft.UI.Reactor.Core.ThemeRef.Resolve(key, false) as Windows.UI.Xaml.Media.SolidColorBrush;
                                var darkB = Microsoft.UI.Reactor.Core.ThemeRef.Resolve(key, true) as Windows.UI.Xaml.Media.SolidColorBrush;
                                Log($"THEME {key} light={lightB?.Color.ToString() ?? "null"} dark={darkB?.Color.ToString() ?? "null"}");
                            }
                            var appRes = Windows.UI.Xaml.Application.Current?.Resources;
                            if (appRes is not null
                                && appRes.TryGetValue("SubtleButtonStyle", out var subtle)
                                && subtle is Windows.UI.Xaml.Style subtleStyle)
                            {
                                var hasTemplate = false;
                                foreach (Windows.UI.Xaml.SetterBase sb in subtleStyle.Setters)
                                {
                                    if (sb is not Windows.UI.Xaml.Setter s
                                        || s.Property != Windows.UI.Xaml.Controls.Button.TemplateProperty)
                                        continue;
                                    hasTemplate = true;
                                    // UWP 的 ControlTemplate 没有公开的 LoadContent，
                                    // 所以模板根类型由实际生效的 variant 证明；这里
                                    // 直接读一次平台 ContentPresenter 的 contract7
                                    // 属性，确认运行时确实有这套 API（能编译即存在）。
                                    try
                                    {
                                        var cpProbe = new Windows.UI.Xaml.Controls.ContentPresenter();
                                        Log($"SUBTLE_CONTRACT7 sizing={cpProbe.BackgroundSizing} radius={cpProbe.CornerRadius} transition={(cpProbe.BackgroundTransition is null ? "null" : "set")}");
                                    }
                                    catch (Exception tplEx) { Log("SUBTLE_CONTRACT7_FAILED " + tplEx.GetType().Name); }
                                }
                                Log($"SUBTLE_STYLE present=True setters={subtleStyle.Setters.Count} template={hasTemplate}");
                            }
                            else Log("SUBTLE_STYLE MISSING");
                            Log("SUBTLE_VARIANT " + (appRes is not null
                                && appRes.TryGetValue("Reactor.SelfContainedNamedStyles.Variant", out var variant)
                                    ? variant : "none"));
                            Log("SUBTLE_ALIASES " + (appRes is not null
                                && appRes.TryGetValue("Reactor.SelfContainedNamedStyles.Aliases", out var aliasInfo)
                                    ? aliasInfo : "none"));
                            Log("SUBTLE_ATTEMPTS " + (appRes is not null
                                && appRes.TryGetValue("Reactor.SelfContainedNamedStyles.Attempts", out var attempts)
                                    ? attempts : "none"));
                            Log("SUBTLE_STYLE_ERROR " + (appRes is not null
                                && appRes.TryGetValue("Reactor.SelfContainedNamedStyles.Error", out var loadErr)
                                    ? loadErr : "none"));

                            var tb = Windows.UI.ViewManagement.ApplicationView.GetForCurrentView().TitleBar;
                            var core = Windows.ApplicationModel.Core.CoreApplication.GetCurrentView().TitleBar;
                            Log($"CAPTION extend={core.ExtendViewIntoTitleBar} btnBg={tb.ButtonBackgroundColor} bg={tb.BackgroundColor} hover={tb.ButtonHoverBackgroundColor} pressed={tb.ButtonPressedBackgroundColor}");
                            Log("TITLEBAR_STYLES " + (appRes is not null
                                && appRes.TryGetValue("Reactor.SelfContainedNamedStyles.TitleBarStyles", out var tbStyles)
                                    ? tbStyles : "none"));
                            Log("ANIMATED_ICON " + (appRes is not null
                                && appRes.TryGetValue("Reactor.AnimatedIconProbe", out var aiProbe)
                                    ? aiProbe : "none"));

                            // 顶栏在首帧之后才挂载；延迟读一次 shim 发布的 12 列布局实况。
                            var layoutTimer = new Windows.UI.Xaml.DispatcherTimer
                            {
                                Interval = new System.TimeSpan(0, 0, 1),
                            };
                            layoutTimer.Tick += (_, _) =>
                            {
                                layoutTimer.Stop();
                                try
                                {
                                    var res = Windows.UI.Xaml.Application.Current?.Resources;
                                    Log("TITLEBAR_LAYOUT " + (res is not null
                                        && res.TryGetValue("Reactor.TitleBar.Layout", out var layout)
                                            ? layout : "missing"));

                                    Log("TITLEBAR_BRUSHES " + (res is not null
                                        && res.TryGetValue("Reactor.SelfContainedNamedStyles.BrushReport", out var brushReport)
                                            ? brushReport : "none"));

                                    // 真实可视树里的动画按钮：确认 AnimatedIcon 与
                                    // 动画源已挂载，并让 VisualState 切一次验证状态写入。
                                    // 主页的返回按钮是 disabled 的，绝不能拿它做
                                    // GoToState("PointerOver") → "Normal" 探测：那会把
                                    // CommonStates 从 Disabled 踢回 Normal，图标前景回落到
                                    // 继承的 primary，看起来就和可选中状态完全一样。
                                    var iconCount = 0;
                                    var stateProbed = false;
                                    void Walk(Windows.UI.Xaml.DependencyObject node)
                                    {
                                        var count = Windows.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node);
                                        for (var i = 0; i < count; i++)
                                        {
                                            var child = Windows.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i);
                                            if (child is Microsoft.UI.Xaml.Controls.AnimatedIcon ai)
                                            {
                                                iconCount++;
                                                var sourceName = ai.Source?.GetType().Name ?? "null";
                                                Log($"ANIMATED_BUTTON source={sourceName} state={Microsoft.UI.Xaml.Controls.AnimatedIcon.GetState(ai)} fallback={(ai.FallbackIconSource is null ? "null" : "set")}");

                                                var owner = Windows.UI.Xaml.Media.VisualTreeHelper.GetParent(ai);
                                                while (owner is not null && owner is not Windows.UI.Xaml.Controls.Button)
                                                    owner = Windows.UI.Xaml.Media.VisualTreeHelper.GetParent(owner);
                                                if (owner is Windows.UI.Xaml.Controls.Button btn
                                                    && (sourceName.Contains("Back") || sourceName.Contains("GlobalNavigation")))
                                                {
                                                    Log($"TITLEBAR_BUTTON_VISUAL source={sourceName} {DescribeButtonVisual(btn, ai)}");
                                                    // 只对 enabled 的按钮做状态机探测；disabled 必须停在 Disabled。
                                                    if (!stateProbed && btn.IsEnabled)
                                                    {
                                                        stateProbed = true;
                                                        var before = Microsoft.UI.Xaml.Controls.AnimatedIcon.GetState(ai);
                                                        var gotoOk = Windows.UI.Xaml.VisualStateManager.GoToState(btn, "PointerOver", false);
                                                        Log($"ANIMATED_STATE_IMMEDIATE {before}->{Microsoft.UI.Xaml.Controls.AnimatedIcon.GetState(ai)} goto={gotoOk}");
                                                        // VisualState.Setter 可能下一帧才落地，延迟一拍再读并还原。
                                                        var settle = new Windows.UI.Xaml.DispatcherTimer
                                                        {
                                                            Interval = new System.TimeSpan(0, 0, 0, 0, 250),
                                                        };
                                                        settle.Tick += (_, _) =>
                                                        {
                                                            settle.Stop();
                                                            var after = Microsoft.UI.Xaml.Controls.AnimatedIcon.GetState(ai);
                                                            Windows.UI.Xaml.VisualStateManager.GoToState(
                                                                btn, btn.IsEnabled ? "Normal" : "Disabled", false);
                                                            Log($"ANIMATED_STATE_SETTLED {before}->{after}");
                                                            Log("ANIMATED_DRIVER_SETTLED " + (res is not null
                                                                && res.TryGetValue("Reactor.TitleBar.AnimatedIconDriver", out var d2)
                                                                    ? d2 : "none"));
                                                        };
                                                        settle.Start();
                                                    }
                                                }
                                            }
                                            Walk(child);
                                        }
                                    }
                                    var rootVisual = Windows.UI.Xaml.Window.Current?.Content;
                                    if (rootVisual is not null) Walk(rootVisual);
                                    if (iconCount == 0) Log("ANIMATED_BUTTON none");
                                    Log("ANIMATED_DRIVER " + (res is not null
                                        && res.TryGetValue("Reactor.TitleBar.AnimatedIconDriver", out var driverInfo)
                                            ? driverInfo : "none"));
                                }
                                catch (Exception layoutEx) { Log("TITLEBAR_LAYOUT_FAILED " + layoutEx.GetType().Name + " " + layoutEx.Message); }
                            };
                            layoutTimer.Start();

                            // 常量开销的一次性自检：只读修复报告与两套语义画刷解析值。
                            // 不再自动切换主题、不再遍历整棵资源树 / 可视树 —— 那些是
                            // 定位问题的临时诊断，留在启动路径上会造成明显卡顿。
                            Log("THEME_BRUSH_REPAIR " + (appRes is not null
                                && appRes.TryGetValue("Reactor.WinUI2ThemeBrushRepair", out var repair)
                                    ? repair : "none"));
                            var primaryLight = Microsoft.UI.Reactor.Core.ThemeRef.Resolve(
                                "TextFillColorPrimaryBrush", false) as Windows.UI.Xaml.Media.SolidColorBrush;
                            var primaryDark = Microsoft.UI.Reactor.Core.ThemeRef.Resolve(
                                "TextFillColorPrimaryBrush", true) as Windows.UI.Xaml.Media.SolidColorBrush;
                            Log($"THEME_RESOLVE light={primaryLight?.Color.ToString() ?? "null"} "
                                + $"dark={primaryDark?.Color.ToString() ?? "null"}");

                        }
                        catch (Exception diagEx) { Log("CAPTION_DIAG_FAILED " + diagEx); }
                    });

                    // UI 线程未处理异常的主捕获点（0x80004005 这类 COM 异常多数从这里冒泡）。
                    var xamlApp = Windows.UI.Xaml.Application.Current;
                    if (xamlApp is not null)
                        xamlApp.UnhandledException += (_, xe) =>
                            WriteCrash("Xaml.Application.UnhandledException", xe.Exception, false);
                });
            Log("RUN_RETURNED");
        }
        catch (Exception ex)
        {
            // 先落盘再干净退出，避免 WER 弹"应用已停止工作"。
            Log("RUN_THROW " + ex);
        }
    }

    // 极简启动日志：只写在入口外壳里，不往任何官方示例文件塞埋点。
    // UWP 打包应用可写包私有 LocalState；最外层 try 保证日志本身永远不会
    // 把进程带崩（早期写仓库根目录的 reactor-crash.log 就是被 catch 吞掉，
    // 才让"日志不存在"误导了排查）。
    internal static void Log(string line)
    {
        try
        {
            var path = Path.Combine(
                Windows.Storage.ApplicationData.Current.LocalFolder.Path, "startup.log");
            var text = $"[{DateTime.Now:HH:mm:ss.fff}] {line}{Environment.NewLine}";
            if (_logStarted) File.AppendAllText(path, text);
            else
            {
                File.WriteAllText(path, text);
                _logStarted = true;
            }
        }
        catch { /* 日志不可用不影响启动 */ }
    }

    // 顶栏按钮的 Disabled 视觉状态自检：把「VSM 当前状态 / 模板根背景 / 图标前景 /
    // 按钮前景」一起读出来，用来区分「状态没切」和「画刷解析成同一个颜色」。
    private static string DescribeButtonVisual(
        Windows.UI.Xaml.Controls.Button btn,
        Microsoft.UI.Xaml.Controls.AnimatedIcon icon)
    {
        var state = "no-template-root";
        var rootBg = "n/a";
        try
        {
            if (Windows.UI.Xaml.Media.VisualTreeHelper.GetChild(btn, 0)
                is Windows.UI.Xaml.FrameworkElement root)
            {
                foreach (Windows.UI.Xaml.VisualStateGroup group
                         in Windows.UI.Xaml.VisualStateManager.GetVisualStateGroups(root))
                {
                    if (group.Name != "CommonStates") continue;
                    state = group.CurrentState?.Name ?? "null";
                    break;
                }
                rootBg = BrushText(root switch
                {
                    Windows.UI.Xaml.Controls.Border b => b.Background,
                    Windows.UI.Xaml.Controls.Panel p => p.Background,
                    Windows.UI.Xaml.Controls.ContentPresenter cp => cp.Background,
                    _ => null,
                });
            }
        }
        catch (Exception ex) { state = "ERR:" + ex.GetType().Name; }

        return $"enabled={btn.IsEnabled} state={state} rootBg={rootBg} "
             + $"iconFg={BrushText(icon.Foreground)} btnFg={BrushText(btn.Foreground)}";
    }

    private static string BrushText(Windows.UI.Xaml.Media.Brush? brush) =>
        brush is Windows.UI.Xaml.Media.SolidColorBrush solid
            ? solid.Color.ToString()
            : brush?.GetType().Name ?? "null";

    // ── 崩溃日志器 ──────────────────────────────────────────────────────
    private static void InstallCrashLogger()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            var ex = e.ExceptionObject as Exception;
            WriteCrash("AppDomain.UnhandledException", ex, e.IsTerminating);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            WriteCrash("TaskScheduler.UnobservedTaskException", e.Exception, false);
            e.SetObserved();
        };

        // FirstChance：在异常"抛出瞬间、栈尚未展开"时触发——对 COM 异常而言，这是
        // 唯一能拿到"调用了哪个失败 WinRT API"的托管栈的时机（COM 边界异常被
        // Application.UnhandledException 接到时，Exception.StackTrace 已经为空）。
        //
        // 关键修正：之前把配额（30）花在"任意类型"的首机会异常上，而 WinUI/.NET 在
        // 启动与导航过程中会大量抛出并被内部吞掉的良性首机会异常，配额在致命的
        // 0x80004005 之前就被耗尽，导致抛点栈永远没被记录。这里改为：只针对 COMException
        // 留栈（配额放宽到 20），其它类型只保留最近若干条用于上下文。
        int fcComCount = 0;
        const int FcComLimit = 20;
        AppDomain.CurrentDomain.FirstChanceException += (_, e) =>
        {
            // 只针对 COMException 留栈：这是我们要定位的 0x80004005 抛点。
            // 不再为"任意类型"首机会异常计数——那些良性异常会在致命异常前耗尽配额。
            if (e.Exception is not System.Runtime.InteropServices.COMException comEx)
                return;
            if (fcComCount >= FcComLimit) return;
            try
            {
                var dir = Windows.Storage.ApplicationData.Current?.LocalFolder?.Path;
                if (string.IsNullOrEmpty(dir)) return;
                var path = System.IO.Path.Combine(dir, "crash-firstchance.txt");
                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] FIRSTCHANCE COM #{++fcComCount} hresult=0x{(uint)comEx.HResult:X8}");
                sb.AppendLine(comEx.ToString());
                sb.AppendLine("-- throw-site (Environment.StackTrace at throw) --");
                sb.AppendLine(Environment.StackTrace);
                sb.AppendLine(new string('-', 60));
                System.IO.File.AppendAllText(path, sb.ToString());
            }
            catch { }
        };
    }

    private static void WriteCrash(string source, Exception? ex, bool isTerminating)
    {
        try
        {
            var dir = Windows.Storage.ApplicationData.Current?.LocalFolder?.Path;
            if (string.IsNullOrEmpty(dir)) return;
            var path = Path.Combine(dir, "crash-log.txt");
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {source}  (terminating={isTerminating})");
            sb.AppendLine($"Last watchdog phase: {HangWatchdog.LastPhase ?? "(none)"}");
            sb.AppendLine($"Exception: {ex?.GetType().FullName ?? "null"}");
            sb.AppendLine($"Message: {ex?.Message}");
            sb.AppendLine("StackTrace (exception object):");
            sb.AppendLine(ex?.ToString() ?? "(no exception object)");
            // 顶层未处理异常处，当前线程栈通常只到调度器异常包装层；但若是托管抛出的
            // COM 异常，上面 FIRSTCHANCE 文件已留了真正的抛点栈。这里补一份现场线程栈。
            sb.AppendLine("-- current thread stack at UnhandledException --");
            try { sb.AppendLine(new System.Diagnostics.StackTrace(true).ToString()); }
            catch { }
            // DIAG: 0x80004005 是原生 stowed exception 的外壳；真正的错误文本在
            // IRestrictedErrorInfo 里（通常是"找不到 Style/ThemeResource"）。
            sb.AppendLine("-- restricted error info (native stowed exception) --");
            try
            {
                var hr = RoGetMatchingRestrictedErrorInfo(unchecked((int)(ex?.HResult ?? 0)), out var pInfo);
                sb.AppendLine($"RoGetMatchingRestrictedErrorInfo hr=0x{hr:X8} pInfo=0x{pInfo.ToInt64():X}");
                if (hr == 0 && pInfo != IntPtr.Zero)
                {
                    var info = (IRestrictedErrorInfo)Marshal.GetObjectForIUnknown(pInfo);
                    info.GetErrorDetails(out var desc, out var errHr, out var restricted, out var sid);
                    sb.AppendLine($"desc={desc}");
                    sb.AppendLine($"errorHr=0x{errHr:X8}");
                    sb.AppendLine($"restricted={restricted}");
                    sb.AppendLine($"capabilitySid={sid}");
                    sb.AppendLine($"reference={info.GetReference()}");
                }
            }
            catch (Exception diagEx) { sb.AppendLine("diag failed: " + diagEx); }
            sb.AppendLine(new string('=', 70));
            File.AppendAllText(path, sb.ToString());
        }
        catch { /* 日志不可用不二次崩溃 */ }
    }
}
