using System.Runtime.InteropServices;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Microsoft.UI.Reactor;

/// <summary>
/// UWP 移植兼容层：WinUI 3 把若干能力下放到 <c>UIElement</c>，UWP 仍只在 <c>Control</c> 上
/// 或完全没有对应物。这里集中提供 Advanced 子系统需要的替代实现。
/// </summary>
/// <remarks>
/// 本类型对应 <c>docs/Migration/ADAPTATION-LOG.md</c> 中「②a/②d 一类的成员下放差异」，不是
/// 新功能：每个成员都在注释里写明它替代的 WinUI 3 API 与语义差异。
/// </remarks>
internal static class UwpControlCompat
{
    private static ControlTemplate? _bareButtonTemplate;
    private static bool _bareButtonTemplateResolved;

    /// <summary>
    /// A <see cref="Button"/> template with <b>no chrome</b> — a single stretched
    /// <c>ContentPresenter</c>.
    /// </summary>
    /// <remarks>
    /// 用途：docking 的 9 个 drop-target 按钮在 WinUI 3 里是<b>不可聚焦的 Border</b> +
    /// 手绘 hover 状态；UWP 的 <c>Border</c> 不能接收键盘焦点（<c>IsTabStop</c>/<c>Focus</c>
    /// 只在 <c>Control</c> 上），因此改用 <c>Button</c> 承载焦点与 UIA。默认 Button 模板会
    /// 叠加自己的悬停底色与边框，和手绘状态冲突，所以这里换一只只有 ContentPresenter 的
    /// 裸模板——相当于 WinUI 3 里「Control 却没有任何 chrome」的形态。
    /// </remarks>
    /// <returns>The bare template, or <c>null</c> when the host has no XAML runtime
    /// (headless test host) — callers then fall back to the default Button chrome.</returns>
    internal static ControlTemplate? BareButtonTemplate
    {
        get
        {
            if (_bareButtonTemplateResolved) return _bareButtonTemplate;
            _bareButtonTemplateResolved = true;
            const string xaml =
                "<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
                "TargetType=\"Button\">" +
                "<ContentPresenter HorizontalAlignment=\"Stretch\" VerticalAlignment=\"Stretch\" " +
                "HorizontalContentAlignment=\"Center\" VerticalContentAlignment=\"Center\"/>" +
                "</ControlTemplate>";
            try
            {
                _bareButtonTemplate =
                    (ControlTemplate)global::Windows.UI.Xaml.Markup.XamlReader.Load(xaml);
            }
            catch (COMException)
            {
                // 无 XAML 运行时（headless 测试宿主）：退回默认按钮模板，功能不受影响。
                _bareButtonTemplate = null;
            }
            return _bareButtonTemplate;
        }
    }

    /// <summary>
    /// Shows <paramref name="type"/> while the pointer is over <paramref name="element"/>,
    /// restoring the arrow on exit.
    /// </summary>
    /// <remarks>
    /// 替代 WinUI 3 的 <c>UIElement.ProtectedCursor</c>（UWP 的 UIElement/Control 都没有该属性）。
    /// <b>语义差异</b>：UWP 没有按元素设置光标的能力，只能改
    /// <c>CoreWindow.PointerCursor</c>（全局、进程级）。因此本实现用 PointerEntered /
    /// PointerExited 成对切换，等价覆盖 "悬停在 handle 上显示 size-west-east" 的可见行为；
    /// 若指针在离开元素前离开窗口，光标可能停顿在 resize 形态直到下次进入任一元素。
    /// </remarks>
    internal static void AttachPointerCursor(FrameworkElement element, CoreCursorType type)
        => AttachPointerCursor(element, () => type);

    /// <summary>
    /// Variant whose cursor shape is resolved on every pointer entry — used where the shape
    /// follows the control's orientation and can change after construction.
    /// </summary>
    internal static void AttachPointerCursor(FrameworkElement element, Func<CoreCursorType> type)
    {
        var arrow = new CoreCursor(CoreCursorType.Arrow, 0);
        element.PointerEntered += (_, _) => ApplyCursor(new CoreCursor(type(), 0));
        element.PointerExited += (_, _) => ApplyCursor(arrow);
    }

    private static void ApplyCursor(CoreCursor cursor)
    {
        // 指针事件必然在 UI 线程；无 CoreWindow 的宿主（headless）静默跳过。
        if (global::Windows.UI.Xaml.Window.Current?.CoreWindow is { } coreWindow)
            coreWindow.PointerCursor = cursor;
    }
}
