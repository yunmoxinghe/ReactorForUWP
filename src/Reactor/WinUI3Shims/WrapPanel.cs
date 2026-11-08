// WinUI 3 controls/dev/WrapPanel 的 UWP / WinUI 2 搬运实现。
//
// 官方来源（只读镜像）：
//   C:\Users\gold\source\repos\参考仓库\microsoft-ui-xaml-winui3\controls\dev\WrapPanel\
//     WrapPanel.cpp   （MeasureOverride / ArrangeOverride / UpdateRows）
//     WrapPanel.h     （UvMeasure / UvRect / Row 辅助结构）
//     WrapPanel.idl   （Padding / ItemSpacing / LineSpacing / Orientation / ItemsStretch）
//   commit 54d01b80dabf2b9818c3e6b85eed818fe827e4ee（MIT）
//
// 搬运方式：逐方法翻译，保留官方算法、数据结构和遍历顺序；不合并、不简化。
// 命名空间放在 Windows.UI.Xaml.Controls：本仓的 WinUI 3 → WinUI 2 命名空间改写
// 会把 Microsoft.UI.Xaml.Controls.WrapPanel 解析到这里（与 WinUI3Shims 其余文件一致）。
//
// 与官方的差异（仅 API 形状，语义不变）：
//   * winrt::Size            → Windows.Foundation.Size
//   * Microsoft.UI.Xaml.Controls.Panel → Windows.UI.Xaml.Controls.Panel（UWP 平台同名基类）
//   * 依赖属性改用 DependencyProperty.Register + PropertyMetadata 回调，
//     等价于官方的 MUX_PROPERTY_CHANGED_CALLBACK(TRUE)/OnPropertyChanged。
//   * 官方是 MUX_PREVIEW；本仓无法标注预览，按稳定公开类型提供。
//   * 未搬运 WrapPanel.properties.cpp（WinRT 属性生成产物），DP 声明即其等价物。
using System;
using System.Collections.Generic;
using Windows.Foundation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Windows.UI.Xaml.Controls;

/// <summary>
/// 官方 <c>WrapPanelItemsStretch</c> 的等价枚举。
/// </summary>
public enum WrapPanelItemsStretch
{
    /// <summary>不拉伸任何项。</summary>
    None = 0,

    /// <summary>把最后一项沿行方向拉伸到行尾。</summary>
    Last = 1,
}

/// <summary>
/// 按行打包子元素的面板。官方实现见
/// <c>microsoft-ui-xaml</c> <c>controls/dev/WrapPanel/WrapPanel.cpp</c>。
/// </summary>
public partial class WrapPanel : Panel
{
    /// <summary>标识 <see cref="Padding"/> 依赖属性。</summary>
    public static readonly DependencyProperty PaddingProperty =
        DependencyProperty.Register(
            nameof(Padding),
            typeof(Thickness),
            typeof(WrapPanel),
            new PropertyMetadata(default(Thickness), OnPropertyChanged));

    /// <summary>标识 <see cref="ItemSpacing"/> 依赖属性。</summary>
    public static readonly DependencyProperty ItemSpacingProperty =
        DependencyProperty.Register(
            nameof(ItemSpacing),
            typeof(double),
            typeof(WrapPanel),
            new PropertyMetadata(0d, OnPropertyChanged));

    /// <summary>标识 <see cref="LineSpacing"/> 依赖属性。</summary>
    public static readonly DependencyProperty LineSpacingProperty =
        DependencyProperty.Register(
            nameof(LineSpacing),
            typeof(double),
            typeof(WrapPanel),
            new PropertyMetadata(0d, OnPropertyChanged));

    /// <summary>标识 <see cref="Orientation"/> 依赖属性。</summary>
    public static readonly DependencyProperty OrientationProperty =
        DependencyProperty.Register(
            nameof(Orientation),
            typeof(Orientation),
            typeof(WrapPanel),
            new PropertyMetadata(Orientation.Horizontal, OnPropertyChanged));

    /// <summary>标识 <see cref="ItemsStretch"/> 依赖属性。</summary>
    public static readonly DependencyProperty ItemsStretchProperty =
        DependencyProperty.Register(
            nameof(ItemsStretch),
            typeof(WrapPanelItemsStretch),
            typeof(WrapPanel),
            new PropertyMetadata(WrapPanelItemsStretch.None, OnPropertyChanged));

    private readonly List<Row> _rows = new();

    /// <summary>Gets or sets the padding inside the panel.</summary>
    public Thickness Padding
    {
        get => (Thickness)GetValue(PaddingProperty);
        set => SetValue(PaddingProperty, value);
    }

    /// <summary>Gets or sets the spacing between items on a line.</summary>
    public double ItemSpacing
    {
        get => (double)GetValue(ItemSpacingProperty);
        set => SetValue(ItemSpacingProperty, value);
    }

    /// <summary>Gets or sets the spacing between lines.</summary>
    public double LineSpacing
    {
        get => (double)GetValue(LineSpacingProperty);
        set => SetValue(LineSpacingProperty, value);
    }

    /// <summary>Gets or sets the direction items flow in.</summary>
    public Orientation Orientation
    {
        get => (Orientation)GetValue(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    /// <summary>Gets or sets how the last item on a line is stretched.</summary>
    public WrapPanelItemsStretch ItemsStretch
    {
        get => (WrapPanelItemsStretch)GetValue(ItemsStretchProperty);
        set => SetValue(ItemsStretchProperty, value);
    }

    private static void OnPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var panel = (WrapPanel)d;

        // 官方 OnPropertyChanged 只对这五个属性做失效；DP 回调天然只在本类型属性
        // 变化时触发，所以这里直接失效即可。
        panel.InvalidateMeasure();
        panel.InvalidateArrange();
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        var padding = Padding;
        var childAvailableSize = new Size(
            availableSize.Width - padding.Left - padding.Right,
            availableSize.Height - padding.Top - padding.Bottom);

        foreach (var child in Children)
        {
            child.Measure(childAvailableSize);
        }

        return UpdateRows(availableSize);
    }

    /// <inheritdoc/>
    protected override Size ArrangeOverride(Size finalSize)
    {
        var orientation = Orientation;
        if ((orientation == Orientation.Horizontal && finalSize.Width < DesiredSize.Width) ||
            (orientation == Orientation.Vertical && finalSize.Height < DesiredSize.Height))
        {
            // 还没拿到 desired size，需要刷新行。
            UpdateRows(finalSize);
        }

        var children = Children;
        var childIndex = 0;

        foreach (var row in _rows)
        {
            foreach (var uvRect in row.ChildrenRects)
            {
                var child = children[childIndex];
                ++childIndex;

                // 跳过 Collapsed 的子元素（官方同样不把它们放进行）
                while (child.Visibility == Visibility.Collapsed)
                {
                    child = children[childIndex];
                    ++childIndex;
                }

                var arrangeRect = new UvRect
                {
                    Position = uvRect.Position,
                    Size = new UvMeasure(uvRect.Size.U, row.Size.V),
                };

                child.Arrange(arrangeRect.ToRect(orientation));
            }
        }

        return finalSize;
    }

    private Size UpdateRows(Size availableSize)
    {
        _rows.Clear();

        var orientation = Orientation;
        var padding = Padding;
        var paddingStart = new UvMeasure(orientation, padding.Left, padding.Top);
        var paddingEnd = new UvMeasure(orientation, padding.Right, padding.Bottom);

        var children = Children;
        if (children.Count == 0)
        {
            return paddingStart.Add(paddingEnd.U, paddingEnd.V).ToSize(orientation);
        }

        var parentMeasure = new UvMeasure(orientation, availableSize.Width, availableSize.Height);
        var spacingMeasure = new UvMeasure(ItemSpacing, LineSpacing);
        var position = new UvMeasure(orientation, padding.Left, padding.Top);

        var currentRow = new Row();
        var finalMeasure = new UvMeasure(0.0, 0.0);

        void Arrange(UIElement child, bool isLast = false)
        {
            if (child.Visibility == Visibility.Collapsed)
            {
                return; // Collapsed 项不占间距
            }

            var desiredMeasure = new UvMeasure(orientation, child.DesiredSize);
            if ((desiredMeasure.U + position.U + paddingEnd.U) > parentMeasure.U)
            {
                // 换行
                position.U = paddingStart.U;
                position.V += currentRow.Size.V + spacingMeasure.V;
                _rows.Add(currentRow);
                currentRow = new Row();
            }

            // 拉伸最后一项填满剩余空间
            if (isLast)
            {
                desiredMeasure.U = parentMeasure.U - position.U;
            }

            currentRow.Add(position, desiredMeasure);

            position.U += desiredMeasure.U + spacingMeasure.U;
            finalMeasure.U = Math.Max(finalMeasure.U, position.U);
        }

        var lastIndex = children.Count - 1;

        // 先排最后一个之外的所有子元素
        for (var i = 0; i < lastIndex; i++)
        {
            Arrange(children[i]);
        }

        // 再排最后一个（它也可能是唯一的子元素）
        Arrange(children[lastIndex], ItemsStretch == WrapPanelItemsStretch.Last);

        if (currentRow.ChildrenRects.Count > 0)
        {
            _rows.Add(currentRow);
        }

        if (_rows.Count == 0)
        {
            return paddingStart.Add(paddingEnd.U, paddingEnd.V).ToSize(orientation);
        }

        // 先取最后一行的 V，再计算最终矩形
        var lastRowRect = _rows[_rows.Count - 1].Rect();
        finalMeasure.V = lastRowRect.Position.V + lastRowRect.Size.V;
        return finalMeasure.Add(paddingEnd.U, paddingEnd.V).ToSize(orientation);
    }

    private struct UvMeasure
    {
        public double U;
        public double V;

        public UvMeasure(double u, double v)
        {
            U = u;
            V = v;
        }

        public UvMeasure(Orientation orientation, Size size)
        {
            if (orientation == Orientation.Horizontal)
            {
                U = size.Width;
                V = size.Height;
            }
            else
            {
                U = size.Height;
                V = size.Width;
            }
        }

        public UvMeasure(Orientation orientation, double width, double height)
        {
            if (orientation == Orientation.Horizontal)
            {
                U = width;
                V = height;
            }
            else
            {
                U = height;
                V = width;
            }
        }

        public UvMeasure Add(double u, double v) => new(U + u, V + v);

        public Size ToSize(Orientation orientation)
        {
            if (orientation == Orientation.Horizontal)
            {
                return new Size(U, V);
            }

            return new Size(V, U);
        }
    }

    private struct UvRect
    {
        public UvMeasure Position;
        public UvMeasure Size;

        public Rect ToRect(Orientation orientation)
        {
            if (orientation == Orientation.Vertical)
            {
                return new Rect(Position.V, Position.U, Size.V, Size.U);
            }

            if (orientation == Orientation.Horizontal)
            {
                return new Rect(Position.U, Position.V, Size.U, Size.V);
            }

            throw new ArgumentException("The input orientation is not valid.", nameof(orientation));
        }
    }

    private sealed class Row
    {
        public List<UvRect> ChildrenRects { get; } = new();

        public UvMeasure Size;

        public UvRect Rect()
        {
            if (ChildrenRects.Count > 0)
            {
                return new UvRect { Position = ChildrenRects[0].Position, Size = Size };
            }

            return new UvRect { Position = default, Size = Size };
        }

        public void Add(UvMeasure position, UvMeasure size)
        {
            ChildrenRects.Add(new UvRect { Position = position, Size = size });
            var newU = position.U + size.U;
            var newV = Math.Max(Size.V, size.V);
            Size = new UvMeasure(newU, newV);
        }
    }
}
