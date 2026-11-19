// UWP 入口（顶级语句）——与官方 WinAppSDK 版 samples/ReactorGallery/Program.cs 同形。
//
// 官方版本就是本文件去掉诊断外壳后的三行：using + 两个 UWP 专有前置步骤 + 一次
// ReactorApp.Run。顶级语句在 UWP 下可编译、可激活、可运行（2026-11-08 真实打包 +
// 松散注册实测：ActivateApplication hr=0x00000000，首页渲染与主题切换正常）。
// 编译器把本文件合成为 global 命名空间的 internal partial class Program + «Main»
// （C# 规范 §7.1.3），它仍是 PE 入口点；csproj 无需声明 StartupObject（该属性不能
// 用于顶级语句工程，实测 CS1558）。
//
// 清单 EntryPoint="App" 指向 App.cs 里的真实类型（global 命名空间
// public sealed class App : ReactorApplication）。本地激活不按 EntryPoint 解析托管
// 类型（2026-11-08 用不存在的类型名也 hr=0），但 Store 认证/未来工具链可能校验，
// 所以用真类型；是否真的实例化由 App 构造函数写 `APP_CTOR type=App` 证明。
//
// 应用侧不需要 App.xaml、不需要写 Application.Start/STAThread/StartupObject：
// 应用定义与资源初始化都在库内的 ReactorApplication 完成（见 ReactorApp.Run）。
//
// 留下的 UWP 专属步骤只有两处"官方由 WinAppSDK 代劳"的事：单实例重定向
// （官方 AppInstance）与协议注册（官方 ActivationRegistrationManager）；诊断日志
// 是画廊自检，不属于框架入口。
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Hosting;
using WinUIGalleryReactor;
using WinUIGalleryReactor.Diagnostics;

GalleryEntryDiagnostics.Log("MAIN");

// 崩溃日志器：多数崩溃（WER 里的 combase 0x80004005 / E_FAIL 这一类 COM 异常）
// 会以未处理异常形式冒泡到 UI 线程或 await 任务，能被下面两个托管处理器捕获。
// 把完整托管栈写进 LocalState/crash-log.txt，下一次崩溃即可直接定位到出错的
// Reactor/页面代码行（0xc0000409 这类 fail-fast 是原生快速失败，托管处理器抓不到，
// 那类靠看门狗的 mini-dump 或 WER LocalDumps）。
GalleryEntryDiagnostics.InstallCrashLogger();

try
{
    // Deep linking, step 1: if a `reactor-gallery-uwp://` link launched us while a gallery
    // is already running, hand the activation over and exit instead of opening a second
    // window. Must happen before WinUI bootstraps.
    if (GalleryActivation.TryRedirectToRunningInstance())
    {
        GalleryEntryDiagnostics.Log("REDIRECTED_TO_RUNNING_INSTANCE");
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
    GalleryEntryDiagnostics.Log("RUN_BEGIN");
    ReactorApp.Run<GalleryShell, App>("Reactor WinUI 2 Gallery",
        icon: WindowIcon.FromPath("Assets/GalleryIcon.ico"),
        configure: GalleryEntryDiagnostics.Configure);
    GalleryEntryDiagnostics.Log("RUN_RETURNED");
}
catch (Exception ex)
{
    // 先落盘再干净退出，避免 WER 弹"应用已停止工作"。
    GalleryEntryDiagnostics.Log("RUN_THROW " + ex);
}
