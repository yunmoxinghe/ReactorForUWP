using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Layout;
using Windows.UI.Xaml;

namespace Microsoft.UI.Reactor;

/// <summary>
/// Flex 布局元素（官方 reactor.api.txt:1703）。
/// UWP 侧没有 FlexPanel 平台控件，补声明让调用点能编过。
/// 行为层偏离：FlexElement 只是数据记录，没有真正的 Yoga 布局计算。
/// </summary>
public sealed record FlexElement : Element
{
    public Element[] Children { get; init; } = System.Array.Empty<Element>();
    public FlexAlign AlignContent { get; init; }
    public FlexAlign AlignItems { get; init; }
    public FlexDirection Direction { get; init; }
    public FlexJustify JustifyContent { get; init; }
    public FlexWrap Wrap { get; init; }
    public Thickness FlexPadding { get; init; }
    public double ColumnGap { get; init; }
    public double RowGap { get; init; }

    public FlexElement(Element[] children)
    {
        Children = children ?? System.Array.Empty<Element>();
    }
}

/// <summary>
/// 子元素挂在 <see cref="FlexElement"/> 下时的 flex 附加属性（逐成员对齐官方
/// <c>FlexAttached</c>，reactor.api.txt:2527-2528）。由 <c>.Flex(grow: …)</c> 写入
/// <see cref="ElementModifiers.Flex"/>，形状与语义都按官方来。
/// </summary>
/// <remarks>
/// 消费方是官方 978 行的 <c>FlexPanel.cs</c>（一个用移植过来的 Yoga 引擎做
/// MeasureOverride/ArrangeOverride 的自定义 <c>Panel</c>）。该宿主在 UWP 上的适配
/// 与真机验证是独立任务（#15，见 official-parity.md §C5）；本条只落<b>调用点语法层</b>：
/// 让 <c>TextBlock(...).Flex(grow: 1)</c> 这类写法无缝编过并存好数据，不谎报"布局已生效"。
/// </remarks>
public record FlexAttached(
    double Grow = 0,
    double Shrink = 1,
    double? Basis = null,
    double? MinWidth = null,
    double? MinHeight = null,
    FlexAlign? AlignSelf = null,
    FlexPositionType Position = FlexPositionType.Relative,
    double? Left = null,
    double? Top = null,
    double? Right = null,
    double? Bottom = null);
