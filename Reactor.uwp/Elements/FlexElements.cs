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
