using System;
using System.Runtime.CompilerServices;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;

namespace Microsoft.UI.Reactor.Compat;

/// <summary>
/// 把当前元素主题写到弹层内容根的 <c>RequestedTheme</c>。
/// </summary>
/// <remarks>
/// UWP 适配（对齐 microsoft-ui-xaml issue #6577 的官方做法）：<c>Flyout</c>、
/// <c>ComboBox</c> 下拉的宿主 <c>Popup</c> 不在目标元素的可视树里，元素级
/// <c>RequestedTheme</c> 不会自动继承过去（实测下拉内容根的 <c>ActualTheme</c>
/// 会跟随放置目标，但 <c>RequestedTheme</c> 仍是 <c>Default</c>）。打开时把当前
/// 主题写到弹层内容根，弹层内部的 <c>ThemeResource</c> 才能稳定跟随元素主题。
/// 切换主题时不改写任何 <c>Color</c>，只写这一次 <c>RequestedTheme</c>。
/// <para>
/// <c>ContentDialog</c> 不走这里：它由官方 V1 协议的
/// <c>ContentDialogThemeBinding</c>（Core/V1Protocol）在 ShowAsync 前写
/// <c>RequestedTheme</c>，语义相同。
/// </para>
/// </remarks>
internal static class PopupTheme
{
    /// <summary>Flyout / MenuFlyout 打开时套用目标元素的有效主题。</summary>
    internal static void ApplyToFlyout(FlyoutBase flyout, FrameworkElement target)
    {
        var theme = target.ActualTheme;
        if (theme == ElementTheme.Default) return;

        try
        {
            switch (flyout)
            {
                case Flyout f when f.Content is FrameworkElement content:
                    Apply(content, theme);
                    break;
                case MenuFlyout m:
                    foreach (var item in m.Items)
                    {
                        if (item is FrameworkElement itemFe) Apply(itemFe, theme);
                    }
                    break;
            }
        }
        catch (Exception)
        {
            // 弹层尚未装配：主题继承失败不影响打开。
        }
    }

    /// <summary>ComboBox 下拉打开时把主题写到下拉 Popup 的内容根。</summary>
    internal static void ApplyToComboBox(ComboBox box)
    {
        var theme = box.ActualTheme;
        if (theme == ElementTheme.Default) return;

        try
        {
            var popup = FindTemplatePopup(box);
            if (popup is null) return;

            // DropDownOpened 时 Child 可能还没装配，所以分两条路补：
            //  · 已有 Child 就直接写；没有则排到下一轮 Dispatcher 再写一次；
            //  · 再挂 Popup.Opened，之后每次打开都用当时的目标主题。
            if (popup.Child is FrameworkElement child)
            {
                Apply(child, theme);
            }
            else
            {
                // UWP 没有 element.DispatcherQueue（那是 WinAppSDK 形态），用 CoreDispatcher。
                // 这是刻意 fire-and-forget：Opened 回调不能等待 Dispatcher，只取一次主题。
                _ = box.Dispatcher.RunAsync(global::Windows.UI.Core.CoreDispatcherPriority.Low, () =>
                {
                    var current = box.ActualTheme;
                    if (current != ElementTheme.Default && popup.Child is FrameworkElement opened)
                        Apply(opened, current);
                });
            }

            if (!s_hookedPopups.TryGetValue(popup, out _))
            {
                s_hookedPopups.Add(popup, new object());
                popup.Opened += (_, _) =>
                {
                    var current = box.ActualTheme;
                    if (current != ElementTheme.Default && popup.Child is FrameworkElement opened)
                        Apply(opened, current);
                };
            }
        }
        catch (Exception)
        {
            // 模板尚未应用（极早期 Dispatcher 回调）：保持平台默认。
        }
    }

    // 每个模板 Popup 只挂一次 Opened；弱引用表避免随控件销毁泄漏。
    private static readonly ConditionalWeakTable<Popup, object> s_hookedPopups = new();

    private static void Apply(FrameworkElement element, ElementTheme theme)
    {
        if (element.RequestedTheme != theme)
            element.RequestedTheme = theme;
    }

    private static Popup? FindTemplatePopup(DependencyObject node)
    {
        if (node is Popup popup) return popup;

        var count = VisualTreeHelper.GetChildrenCount(node);
        for (var i = 0; i < count; i++)
        {
            var found = FindTemplatePopup(VisualTreeHelper.GetChild(node, i));
            if (found is not null) return found;
        }
        return null;
    }
}
