using System;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Layout;

namespace Microsoft.UI.Reactor;

/// <summary>
/// flex 附加属性的链式写法（对齐官方 <c>FlexExtensions</c>，
/// src/Reactor/Elements/FlexExtensions.cs）：
/// <c>TextBlock("x").Flex(grow: 1, shrink: 1, basis: 0)</c>。
/// 只有直接挂在 <see cref="FlexElement"/>（<c>FlexRow</c> / <c>FlexColumn</c> / <c>Flex</c>）
/// 下的子元素才有意义。
/// </summary>
/// <remarks>
/// 参数校验逐条照搬官方：<c>grow</c> / <c>shrink</c> 必须非负且有限；
/// <c>minWidth</c> / <c>minHeight</c> 给了值就必须非负且有限（<c>null</c> 表示 CSS
/// <c>min-width/height: auto</c>）。落点走我们的 <see cref="ElementModifiers.Flex"/> 通路
/// （同 <c>.Grid(...)</c> 的 <c>GridAttached</c> 写法），而非官方那套通用
/// <c>Element.SetAttached</c>——我们的手写链没有后者。
/// 行为层偏离：真正消费这些值的是官方 978 行 <c>FlexPanel.cs</c>，其在 UWP 的适配与
/// 真机验证是独立任务 #15（见 official-parity.md §C5）；本方法先落<b>调用点语法层</b>。
/// </remarks>
public static class FlexExtensions
{
    public static T Flex<T>(
        this T el,
        double grow = 0,
        double shrink = 1,
        double? basis = null,
        double? minWidth = null,
        double? minHeight = null,
        FlexAlign? alignSelf = null,
        FlexPositionType position = FlexPositionType.Relative,
        double? left = null,
        double? top = null,
        double? right = null,
        double? bottom = null)
        where T : Element
    {
        if (el is null) throw new ArgumentNullException(nameof(el));

        if (grow < 0 || double.IsNaN(grow) || double.IsInfinity(grow))
            throw new ArgumentOutOfRangeException(nameof(grow), "Grow must be a non-negative, finite value.");

        if (shrink < 0 || double.IsNaN(shrink) || double.IsInfinity(shrink))
            throw new ArgumentOutOfRangeException(nameof(shrink), "Shrink must be a non-negative, finite value.");

        if (minWidth is { } mw && (mw < 0 || double.IsNaN(mw) || double.IsInfinity(mw)))
            throw new ArgumentOutOfRangeException(nameof(minWidth), "MinWidth must be a non-negative, finite value (or null for CSS `min-width: auto`).");

        if (minHeight is { } mh && (mh < 0 || double.IsNaN(mh) || double.IsInfinity(mh)))
            throw new ArgumentOutOfRangeException(nameof(minHeight), "MinHeight must be a non-negative, finite value (or null for CSS `min-height: auto`).");

        return (T)el with
        {
            Modifiers = (el.Modifiers ?? new ElementModifiers()) with
            {
                Flex = new FlexAttached(
                    grow, shrink, basis, minWidth, minHeight, alignSelf, position,
                    left, top, right, bottom),
            },
        };
    }
}
