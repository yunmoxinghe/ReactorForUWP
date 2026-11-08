// UWP 入口外壳（登记在案的 UWP 重写，见 tools/verify-gallery-untouched.py）。
//
// 官方 WinAppSDK 版本这里是顶级语句，内容只有一句 ReactorApp.Run。顶级语句在
// 本仓的 UWP 消费工程里实测可启动（2026-11-08 探针，详见 ADAPTATION-LOG），但
// 入口仍由 Reactor.UwpEntry.targets 生成显式 Program——与官方 UWP 模板
// App.g.i.cs 的生成物同形（public static class Program + Main），清单 EntryPoint
// 可指向真实的 public 类型；而顶级语句合成的 Program 是 global/internal、入口名
// 为实现定义的 «Main»（C# 规范 §7.1.3），且 StartupObject 不能用于顶级语句工程
// （官方文档明示，实测 CS1558）。这样两种入口形态不混用，也不会出现"生成的
// Main 被顶级语句静默覆盖"。
//
// 本仓把那段样板收进框架：应用 csproj 只声明
//   <ReactorUwpEntryType>WinUIGalleryReactor.GalleryEntry</ReactorUwpEntryType>
// src/Reactor/build/Reactor.UwpEntry.targets 就在编译前生成
//   namespace WinUIGalleryReactor { public static class Program { Main() => GalleryEntry.Start() } }
// 清单 EntryPoint 仍指向 WinUIGalleryReactor.Program。
//
// 于是本文件只剩"与官方等价的入口代码"：public static void Start()，主体是官方
// Program.cs 的那次 ReactorApp.Run 调用。Application.Start、STA/同步上下文的
// 安装仍在 ReactorApp.Run 内部完成（配置先于 Application.Start 也由它保证），
// 应用侧不碰。留下的 UWP 专属步骤只有两处"官方由 WinAppSDK 代劳"的事：
// 单实例重定向（官方 AppInstance）与协议注册（官方 ActivationRegistrationManager）。
using System;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Hosting;
using WinUIGalleryReactor.Diagnostics;

namespace WinUIGalleryReactor;

public static class GalleryEntry
{
    public static void Start()
    {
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
            ReactorApp.Run<WinUIGalleryReactor.GalleryShell>("WinUI Gallery (Reactor)",
                icon: WindowIcon.FromPath("Assets/GalleryIcon.ico"),
                configure: GalleryEntryDiagnostics.Configure);
            GalleryEntryDiagnostics.Log("RUN_RETURNED");
        }
        catch (Exception ex)
        {
            // 先落盘再干净退出，避免 WER 弹"应用已停止工作"。
            GalleryEntryDiagnostics.Log("RUN_THROW " + ex);
        }
    }
}
