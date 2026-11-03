using System.Threading;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml;
using static Microsoft.UI.Reactor.Factories;

namespace UwpSmoke;

/// <summary>
/// ReactorHostControlDemo.CounterDemo 原样搬入：UseState / UseEffect+Timer /
/// VStack+Button+Slider+ToggleSwitch，组件逻辑零改动；只加渲染计数与首帧证据
/// （前 3 次渲染各记一行 PrimaryWindow 状态）。
/// 承载差异：官方由窗口 XAML 里的 ReactorHostControl 托管组件；UWP 改写后
/// 根组件直接挂到窗口内容（ReacturApplication 链路），组件本身感知不到差别。
/// </summary>
public sealed class SmokeRoot : Component
{
    /// <summary>渲染次数：进程内单增，SUMMARY 里带出。</summary>
    public static int RenderCount;

    public override Element Render()
    {
        var n = Interlocked.Increment(ref RenderCount);
        if (n <= 3)
        {
            var pw = ReactorApp.PrimaryWindow;
            Evidence.Log($"RENDER#{n} primaryWindow={(pw is null ? "null" : "non-null")}");
        }

        // threadSafe: true because the timer fires on a thread pool thread
        var (count, setCount) = UseState(0, threadSafe: true);
        var (step, setStep) = UseState(1.0);
        var (auto, setAuto) = UseState(false);

        // Auto-increment effect: starts/stops a timer based on the toggle
        UseEffect(() =>
        {
            if (!auto) return () => { };

            var currentStep = (int)step;
            var timer = new Timer(_ => setCount(count + currentStep), null, 500, 500);
            return () => timer.Dispose();
        }, auto, step);

        return VStack(12,
            TextBlock("Counter（ReactorHostControlDemo · UWP 承载）").Margin(16, 16, 16, 0),

            TextBlock($"{count}")
                .FontSize(48).SemiBold()
                .HAlign(HorizontalAlignment.Center)
                .Margin(horizontal: 0, vertical: 8),

            HStack(8,
                Button("-", () => setCount(count - (int)step)).Width(60),
                Button("Reset", () => setCount(0)),
                Button("+", () => setCount(count + (int)step)).Width(60)
            ).HAlign(HorizontalAlignment.Center),

            Slider(step, min: 1, max: 10, onValueChanged: setStep)
                .Margin(horizontal: 16, vertical: 8),

            TextBlock($"Step size: {(int)step}").HAlign(HorizontalAlignment.Center),

            ToggleSwitch(auto, onIsOnChanged: setAuto,
                onContent: "Auto ON", offContent: "Auto OFF",
                header: "Auto-increment")
                .Margin(16, 8, 16, 16)
        );
    }
}
