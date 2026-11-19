// 诊断用最小根组件：只有一棵 3 节点的树，用来把「资源引导 + Reactor 宿主」
// 与「AppShell 的首次 reconcile」分开量。
//
// 为什么需要这条臂：legacy 的 create→T7 里同时包含 BOOTSTRAP(95ms) 和
// render(70ms)。只有把根换成几乎不花钱的树，才能确认 70ms 确实来自
// AppShell 的 NavigationView/TitleBar 装配，而不是宿主本身的固定开销。
//
// 开关：LocalFolder 下存在 root-textonly.on 时启用（默认关闭）。
// 与 xaml-prefab.on 互斥使用：两者同时存在时以 textonly 为准。
using System;
using System.IO;
using Windows.Storage;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace UwpTemplateReactor;

internal static class RootProbe
{
    private static bool? s_textOnly;
    private static bool? s_handbuilt;
    private static bool? s_startupBg;

    /// <summary>
    /// LocalFolder 下 startup-bg.on 存在 → 在 Reactor 挂载之前先把窗口内容换成一个
    /// 带主题背景色的 Border，并把它交给 host 当作渲染目标。
    ///
    /// 要回答的问题：外部观察到的「窗口可见」早于「首帧 Rendered」那段间隔，
    /// 到底是「窗口表面没准备好」，还是「表面好了但里面没有内容」。如果先放一块
    /// 背景色之后，录制里看不到白/黑闪，说明瓶颈是内容首帧，而不是表面；
    /// 反之说明表面本身要等。这个实验不改 Activate 时机，纯观测。
    /// </summary>
    internal static bool StartupBackground
    {
        get
        {
            if (s_startupBg is null)
            {
                bool on = false;
                try
                {
                    var dir = ApplicationData.Current.LocalFolder.Path;
                    on = File.Exists(Path.Combine(dir, "startup-bg.on"));
                }
                catch { /* 取不到就按默认（不预置背景）跑 */ }
                s_startupBg = on;
            }
            return s_startupBg.Value;
        }
    }

    /// <summary>
    /// 在 root 挂载前调用（ReactorApp 的 configure 回调，UI 线程）。
    /// 把 Window.Content 换成一个只有背景色的 Border，随后 host 会把根塞进它的 Child。
    /// </summary>
    internal static void ApplyStartupBackground(Microsoft.UI.Reactor.Hosting.ReactorHost host)
    {
        if (!StartupBackground) return;
        try
        {
            var window = global::Windows.UI.Xaml.Window.Current;
            if (window is null) return;
            var brush = global::Windows.UI.Xaml.Application.Current.Resources
                .TryGetValue("ApplicationPageBackgroundThemeBrush", out var b)
                && b is global::Windows.UI.Xaml.Media.Brush themeBrush
                    ? themeBrush
                    : new global::Windows.UI.Xaml.Media.SolidColorBrush(
                        global::Windows.UI.Colors.Transparent);
            var backdrop = new global::Windows.UI.Xaml.Controls.Border { Background = brush };
            window.Content = backdrop;
            // host 之后渲染进这个 Border，而不是替换掉 Window.Content。
            host.ContentTarget = backdrop;
        }
        catch { /* 诊断路径，失败不阻塞启动 */ }
    }

    /// <summary>
    /// LocalFolder 下 root-handbuilt.on 存在 → 用「手写原生树」替换 AppShell。
    /// 与 TextOnly 共存时以 Handbuilt 为准（两者都是诊断臂，同时开没有意义）。
    /// </summary>
    internal static bool Handbuilt
    {
        get
        {
            if (s_handbuilt is null)
            {
                bool on = false;
                try
                {
                    var dir = ApplicationData.Current.LocalFolder.Path;
                    on = File.Exists(Path.Combine(dir, "root-handbuilt.on"));
                }
                catch { /* 取不到就按默认（完整 AppShell）跑 */ }
                s_handbuilt = on;
            }
            return s_handbuilt.Value;
        }
    }

    /// <summary>LocalFolder 下 root-textonly.on 存在 → 用最小根替换 AppShell。</summary>
    internal static bool TextOnly
    {
        get
        {
            if (s_textOnly is null)
            {
                bool on = false;
                try
                {
                    var dir = ApplicationData.Current.LocalFolder.Path;
                    on = File.Exists(Path.Combine(dir, "root-textonly.on"));
                }
                catch { /* 取不到就按默认（完整 AppShell）跑 */ }
                s_textOnly = on;
            }
            return s_textOnly.Value;
        }
    }
}

/// <summary>
/// 最小根：Border + TextBlock。选 Border 是因为它是 ContentControl 之外最便宜的
/// 面板类元素，且能让 Reactor 走「创建原生控件 → 设属性 → 挂载」的完整路径，
/// 不会命中任何"空树短路"优化而把成本量成 0。
/// </summary>
internal sealed class TextOnlyRoot : Component
{
    public override Element Render() =>
        Border(TextBlock("reactor-textonly-probe")).Padding(8);
}
