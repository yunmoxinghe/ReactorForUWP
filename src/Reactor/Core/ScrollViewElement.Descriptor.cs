using System;
using Windows.UI.Xaml;
using WinUI = Windows.UI.Xaml.Controls;
using MuxControls = Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Reactor.Core.V1Protocol;
using Microsoft.UI.Reactor.Core.V1Protocol.Descriptor;

namespace Microsoft.UI.Reactor.Core;

/// <summary>
/// UWP 兼容描述符：<see cref="ScrollViewElement"/> 落在平台自带的
/// <see cref="WinUI.ScrollViewer"/> 上，而不是 WinUI 2.8 的
/// <see cref="MuxControls.ScrollView"/>。
/// </summary>
/// <remarks>
/// <para><b>背景（实测）：</b>凡是 realize 了 <c>Microsoft.UI.Xaml.Controls.ScrollView</c>
/// 的页面，都会在首次布局时由 <c>Windows.UI.Xaml.dll</c> 抛 stowed exception
/// <c>0xc000027b</c>，经 WinRT 边界冒成 <c>combase.dll 0x80004005</c>；托管侧
/// 既没有 FirstChanceException，也没有 Reconcile 异常栈。WER 里所有崩溃桶完全一致。
/// 把同一批页面换成系统 <c>ScrollViewer</c> 后崩溃全部消失（A/B 矩阵已验证）。</para>
/// <para>2026-11-17 追加验证：正式 MSIX 安装（IsDevelopmentMode=False，非松散注册）
/// 下换回原生 ScrollView 仍以完全相同的签名崩溃（phase=collections，
/// COMException 0x80004005 / stowed 0xC000027B）。故崩溃与部署形态无关，
/// 降级到经典 ScrollViewer 是 WinUI 2.8 + 本机 XAML 内核下的必要选择。</para>
/// <para>因此这里保留 <c>ScrollView(...)</c> 的 DSL 与全部调用点，只把宿主换掉，
/// 并把 <c>Scrolling*</c> 属性映射到经典 ScrollViewer 的对应枚举。AnchorRatio 在
/// 经典控件上没有对应语义，明确忽略。</para>
/// </remarks>
partial record ScrollViewElement
{
    // 整组滚动参数合成一个值做 OneWay：这样方向（ContentOrientation）与各轴
    // Mode/Visibility 的写入顺序固定，不会出现后写的默认 Enabled 覆盖方向限制。
    private readonly record struct ScrollSettings(
        MuxControls.ScrollingContentOrientation Orientation,
        MuxControls.ScrollingScrollMode HorizontalMode,
        MuxControls.ScrollingScrollMode VerticalMode,
        MuxControls.ScrollingScrollBarVisibility HorizontalBar,
        MuxControls.ScrollingScrollBarVisibility VerticalBar,
        MuxControls.ScrollingZoomMode Zoom,
        double MinZoom,
        double MaxZoom);

    private sealed class __EventPayload
    {
        public EventHandler<WinUI.ScrollViewerViewChangedEventArgs>? ViewChangedSlot;
    }

    private static readonly EventHandler<WinUI.ScrollViewerViewChangedEventArgs> __ViewChangedTrampoline =
        static (s, _) =>
        {
            if (Reconciler.GetElementTag((FrameworkElement)(object)s!) is ScrollViewElement live)
                live.OnViewChanged?.Invoke();
        };

    /// <summary>The descriptor the engine interprets for every <see cref="ScrollViewElement"/>.</summary>
    public static readonly ControlDescriptor<ScrollViewElement, WinUI.ScrollViewer> Descriptor =
        new ControlDescriptor<ScrollViewElement, WinUI.ScrollViewer>
        {
            Children = new SingleContent<ScrollViewElement, WinUI.ScrollViewer>(
                GetChild: static e => e.Child,
                SetChild: static (c, ui) => c.Content = ui)
            {
                GetCurrentChild = static c => c.Content as UIElement,
            },
            GetSetters = static e => e.Setters,
        }
        .OneWay<ScrollSettings>(static e => ReadSettings(e), static (c, v) => ApplySettings(c, v))
        .HandCodedEvent<__EventPayload, EventHandler<WinUI.ScrollViewerViewChangedEventArgs>>(
            subscribe: static (c, h) => c.ViewChanged += h,
            callbackPresent: static el => el.OnViewChanged,
            trampoline: __ViewChangedTrampoline,
            slotIsNull: static p => p.ViewChangedSlot is null,
            setSlot: static (p, h) => p.ViewChangedSlot = h);

    static ScrollViewElement()
    {
        ControlRegistry.Register<ScrollViewElement, WinUI.ScrollViewer>(
            static () => new DescriptorHandler<ScrollViewElement, WinUI.ScrollViewer>(Descriptor));
    }

    private static ScrollSettings ReadSettings(ScrollViewElement e) => new(
        e.ContentOrientation,
        e.HorizontalScrollMode,
        e.VerticalScrollMode,
        e.HorizontalScrollBarVisibility,
        e.VerticalScrollBarVisibility,
        e.ZoomMode,
        e.MinZoomFactor,
        e.MaxZoomFactor);

    private static void ApplySettings(WinUI.ScrollViewer c, ScrollSettings v)
    {
        // 用枚举名而不是成员常量做映射：WinUI 2.8 的 Scrolling* 枚举成员名与
        // 经典枚举并不完全一致，按名字判断既稳又不需要额外程序集引用。
        var orientation = v.Orientation.ToString();
        bool horizontal = orientation is "Horizontal" or "Both";
        bool vertical = orientation is "Vertical" or "Both";

        c.HorizontalScrollMode = horizontal ? ToMode(v.HorizontalMode) : WinUI.ScrollMode.Disabled;
        c.VerticalScrollMode = vertical ? ToMode(v.VerticalMode) : WinUI.ScrollMode.Disabled;
        c.HorizontalScrollBarVisibility = horizontal ? ToVisibility(v.HorizontalBar) : WinUI.ScrollBarVisibility.Hidden;
        c.VerticalScrollBarVisibility = vertical ? ToVisibility(v.VerticalBar) : WinUI.ScrollBarVisibility.Hidden;

        c.ZoomMode = v.Zoom.ToString() == "Enabled"
            ? WinUI.ZoomMode.Enabled
            : WinUI.ZoomMode.Disabled;

        // 经典 ScrollViewer 的 ZoomFactor 是 float，且 Min 必须 <= Max。
        var min = Math.Max(0.1, Math.Min(v.MinZoom, 10.0));
        var max = Math.Max(min, Math.Min(v.MaxZoom, 10.0));
        c.MinZoomFactor = (float)min;
        c.MaxZoomFactor = (float)max;
    }

    private static WinUI.ScrollMode ToMode(MuxControls.ScrollingScrollMode mode) =>
        mode.ToString() switch
        {
            "Disabled" => WinUI.ScrollMode.Disabled,
            "Auto" => WinUI.ScrollMode.Auto,
            _ => WinUI.ScrollMode.Enabled,
        };

    private static WinUI.ScrollBarVisibility ToVisibility(MuxControls.ScrollingScrollBarVisibility visibility) =>
        visibility.ToString() switch
        {
            "Visible" => WinUI.ScrollBarVisibility.Visible,
            "Hidden" => WinUI.ScrollBarVisibility.Hidden,
            "Disabled" => WinUI.ScrollBarVisibility.Disabled,
            _ => WinUI.ScrollBarVisibility.Auto,
        };
}
