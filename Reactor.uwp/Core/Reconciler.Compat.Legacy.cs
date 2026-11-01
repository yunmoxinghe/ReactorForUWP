// P1 兼容门面：resync 后旧 Reactor.Uwp.Internal 协调器 API 的调用面。
//
// 背景：Internal\Handlers.*.cs（32 文件）是现役 legacy handler 层（ElementHandler<TElement,TControl>），
// 经 Handlers.LegacyV1Bridge 接入 V1 ControlRegistry。resync 把 Core\Reconciler.* 换成上游
// V1 版本后，旧 Internal/Reconciler.cs 的 18 个 internal 方法（Build/Patch/PatchSingleChild/
// Rebind* 等）全部消失，491 条 CS1061。本文件按旧签名重建门面，内部转调 V1 现役路径
// （Reconcile / ReconcilePanelChildrenInto / UpdateChild / UnmountChild）。
//
// 行为差异（P1 阶段已知降级，P2 对齐）：
// · requestRerender 通道取 HostRerender 属性（组件渲染期由调用方设置），未设置时 no-op；
// · BuildChildren 不再应用容器附加属性（Grid 行列）——V1 下附加属性由
//   ReconcilePanelChildrenInto / 元素工厂负责，legacy handler 直调 BuildChildren 的场景
//   附加属性暂缺，记录在 artifacts\semantic-mapping.md 的降级清单；
// · RenderingNode 恒 null（V1 组件渲染期通道不同），NavigationHostLifecycle 捕获的
//   componentRerender 会走它自己的 fallback。
using Reactor.Uwp.Internal;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Microsoft.UI.Reactor.Core;

public sealed partial class Reconciler
{
    private static readonly Action NoopRerender = static () => { };

    private Action Rerender => HostRerender ?? NoopRerender;

    /// <summary>
    /// 已挂载 NavigationHost 的组件重渲染入口（旧版：组件渲染期由 RenderComponentTree 设置）。
    /// V1 下无对应通道，恒 null —— NavigationHostLifecycle 侧自带 fallback。
    /// 本仓真实遗漏修正：必须限定到命名空间级 ComponentNode（带 RequestRerender 的那一个，
    /// ComponentNode.cs:88）；裸写 ComponentNode 在 partial 类内会被解析成嵌套的
    /// Reconciler.ComponentNode（无 RequestRerender），使 NavigationHostLifecycle:413 报 CS1061。
    /// </summary>
    internal global::Microsoft.UI.Reactor.Core.ComponentNode? RenderingNode => null;

    /// <summary>组件重渲染委托挂点（旧版属性同名同形，NavigationHostLifecycle 会 set）。</summary>
    internal Action? HostRerender { get; set; }

    // ── 树构建 / 补丁 ─────────────────────────────────────────────────

    /// <summary>构建一棵子树（旧协调器递归入口，V1 转调 Reconcile 挂载侧）。</summary>
    internal UIElement Build(Element element)
    {
        V1Protocol.ReferenceDirtySet.BeginCommit();
        try
        {
            return Reconcile(null, element, null, Rerender)
                ?? throw new InvalidOperationException(
                    $"Reconciler.Build: V1 Reconcile returned null for {element.GetType().Name}.");
        }
        finally
        {
            V1Protocol.ReferenceDirtySet.EndCommitAndFlush();
        }
    }

    /// <summary>就地补丁一棵已挂载子树。</summary>
    internal void Patch(UIElement native, Element old, Element next)
        => Reconcile(old, next, native, Rerender);

    /// <summary>图标元素 → 平台 IconElement 物化（旧 Internal/Reconciler.cs:204 门面，
    /// Handlers.Template 调用）。物化不出 UWP IconElement 时返回 null（调用侧按"无图标"降级）。</summary>
    internal static global::Windows.UI.Xaml.Controls.IconElement? BuildIcon(
        Reconciler reconciler, Element? element)
        => element is null ? null : reconciler.Build(element) as global::Windows.UI.Xaml.Controls.IconElement;

    /// <summary>类型同形启发式（旧协调器同名成员原样保留；handler reuse 判据仍走旧注册表）。</summary>
    internal static bool CanPatch(Element? old, Element? next) =>
        old is not null
        && next is not null
        && old.GetType() == next.GetType()
        && (old is not ComponentElement oldComp
            || next is not ComponentElement nextComp
            || oldComp.ComponentType == nextComp.ComponentType)
        && (!ElementHandlerRegistry.TryGet(next.GetType(), out var reuseHandler)
            || reuseHandler.CanReuse(old, next));

    /// <summary>构建 Panel 全部子节点（附加属性暂缺，见文件头注）。</summary>
    internal void BuildChildren(Panel panel, Element parentElement, IReadOnlyList<Element?> children)
    {
        foreach (var child in NonNullList(children))
        {
            panel.Children.Add(Build(child));
        }
    }

    /// <summary>就地补丁 Panel 子节点序列（转调 V1 keyed diff）。</summary>
    internal void PatchPanelChildren(
        Panel panel,
        Element parentElement,
        IReadOnlyList<Element?> oldChildren,
        IReadOnlyList<Element?> nextChildren)
        => ReconcilePanelChildrenInto(
            NonNullList(oldChildren).ToArray(),
            NonNullList(nextChildren).ToArray(),
            panel.Children,
            Rerender,
            panel);

    /// <summary>单子元素容器（ContentControl / Border 等，经 SingleChildAccessor 三级表）。</summary>
    internal void PatchSingleChild(UIElement container, Element? oldChild, Element? newChild)
    {
        if (!SingleChildAccessor.TryGetSlot(container, out var getter, out var setter))
        {
            global::Reactor.Uwp.Hosting.ReactorLog.Warn(
                global::Reactor.Uwp.Hosting.ReactorLogChannel.Host,
                $"单子元素容器不支持就地更新: {container.GetType().FullName}");
            return;
        }

        var current = getter();

        if (newChild is null)
        {
            if (current is not null)
            {
                UnmountNative(current, oldChild ?? EmptyElement.Instance);
                setter(null);
            }

            return;
        }

        if (current is null)
        {
            setter(Build(newChild));
            return;
        }

        if (oldChild is not null && CanPatch(oldChild, newChild))
        {
            Patch(current, oldChild, newChild);
            return;
        }

        if (oldChild is not null)
        {
            UnmountNative(current, oldChild);
        }

        setter(Build(newChild));
    }

    /// <summary>ItemsControl（ListView / GridView 等）条目补丁（旧协调器原样逻辑）。</summary>
    internal void PatchItems(
        ItemsControl control,
        IReadOnlyList<Element?> oldItems,
        IReadOnlyList<Element?> newItems)
    {
        var oldKids = NonNullList(oldItems);
        var newKids = NonNullList(newItems);

        var canPatchInPlace = oldKids.Count == newKids.Count && control.Items.Count == oldKids.Count;
        if (canPatchInPlace)
        {
            for (var i = 0; i < oldKids.Count; i++)
            {
                if (!CanPatch(oldKids[i], newKids[i]))
                {
                    canPatchInPlace = false;
                    break;
                }
            }
        }

        if (canPatchInPlace)
        {
            for (var i = 0; i < oldKids.Count; i++)
            {
                if (control.Items[i] is UIElement native)
                {
                    Patch(native, oldKids[i]!, newKids[i]!);
                }
            }

            return;
        }

        for (var i = control.Items.Count - 1; i >= 0; i--)
        {
            if (control.Items[i] is UIElement native)
            {
                UnmountNative(native, i < oldKids.Count ? oldKids[i] : EmptyElement.Instance);
            }
        }

        control.Items.Clear();
        foreach (var kid in newKids)
        {
            control.Items.Add(Build(kid!));
        }
    }

    // ── 子控件挂卸（NavigationHostLifecycle 用） ──────────────────────

    internal UIElement MountChild(Element element) => Build(element);

    internal void UnmountChildControl(UIElement control, Element? element) => UnmountChild(control);

    internal void UnmountNative(UIElement native, Element element) => UnmountChild(native);

    internal UIElement? UpdateChildControl(Element? oldElement, Element? newElement, UIElement control)
    {
        if (oldElement is not null && newElement is not null && CanPatch(oldElement, newElement))
        {
            Patch(control, oldElement, newElement);
            return null;
        }

        if (oldElement is not null)
        {
            UnmountNative(control, oldElement);
        }

        return newElement is null ? null : Build(newElement);
    }

    // ── 事件重绑 / 受控写回（旧协调器 1263-1470 行原样移植） ───────────

    private readonly Dictionary<TextBox, TextChangedEventHandler> _textChanged = new();
    private readonly Dictionary<TextBox, RoutedEventHandler> _selectionChanged = new();
    private readonly HashSet<TextBox> _suppressSelectionEvents = new();
    private readonly Dictionary<CheckBox, RoutedEventHandler> _checkBoxChecked = new();
    private readonly Dictionary<CheckBox, RoutedEventHandler> _checkBoxUnchecked = new();
    private readonly Dictionary<Slider, RangeBaseValueChangedEventHandler> _sliderValueChanged = new();
    private readonly Dictionary<Button, RoutedEventHandler> _buttonClicks = new();

    internal void RebindTextChanged(TextBox textBox, Action<string>? onChanged)
    {
        if (_textChanged.TryGetValue(textBox, out var existing))
        {
            textBox.TextChanged -= existing;
            _textChanged.Remove(textBox);
        }

        if (onChanged is null)
        {
            return;
        }

        // 挂载期回执闸门（原样保留）：挂载期/未进树时程序化写值抛的那一发不算用户输入。
        TextChangedEventHandler handler = (s, _) =>
        {
            if (PropWriter.IsMounting || !textBox.IsLoaded)
            {
                global::Reactor.Uwp.Hosting.ReactorLog.Gate(
                    $"TextBox{CtlId.Tag(textBox)} 挂载期回执" +
                    $"（IsMounting={PropWriter.IsMounting}，IsLoaded={textBox.IsLoaded}），不算用户输入");
                return;
            }

            onChanged(textBox.Text);
        };

        textBox.TextChanged += handler;
        _textChanged[textBox] = handler;
    }

    internal void RebindSelectionChanged(TextBox textBox, Action<string, int, int>? onSelectionChanged)
    {
        if (_selectionChanged.TryGetValue(textBox, out var existing))
        {
            textBox.SelectionChanged -= existing;
            _selectionChanged.Remove(textBox);
        }

        if (onSelectionChanged is null)
        {
            return;
        }

        RoutedEventHandler handler = (s, _) =>
        {
            if (PropWriter.IsMounting || !textBox.IsLoaded || _suppressSelectionEvents.Contains(textBox))
            {
                return;
            }

            onSelectionChanged(textBox.SelectedText, textBox.SelectionStart, textBox.SelectionLength);
        };

        textBox.SelectionChanged += handler;
        _selectionChanged[textBox] = handler;
    }

    internal void ApplySelection(TextBox control, int? start, int? length)
    {
        if (start is not { } s)
        {
            return;
        }

        int len = length ?? 0;
        if (control.SelectionStart == s && control.SelectionLength == len)
        {
            return;
        }

        _suppressSelectionEvents.Add(control);
        try
        {
            control.Select(s, len);
        }
        finally
        {
            _suppressSelectionEvents.Remove(control);
        }
    }

    internal void RebindCheckBox(CheckBox checkBox, Action<bool>? onIsCheckedChanged)
    {
        if (_checkBoxChecked.TryGetValue(checkBox, out var existingChecked))
        {
            checkBox.Checked -= existingChecked;
            _checkBoxChecked.Remove(checkBox);
        }

        if (_checkBoxUnchecked.TryGetValue(checkBox, out var existingUnchecked))
        {
            checkBox.Unchecked -= existingUnchecked;
            _checkBoxUnchecked.Remove(checkBox);
        }

        if (onIsCheckedChanged is null)
        {
            return;
        }

        RoutedEventHandler checkedHandler = (_, _) => onIsCheckedChanged(true);
        RoutedEventHandler uncheckedHandler = (_, _) => onIsCheckedChanged(false);
        checkBox.Checked += checkedHandler;
        checkBox.Unchecked += uncheckedHandler;
        _checkBoxChecked[checkBox] = checkedHandler;
        _checkBoxUnchecked[checkBox] = uncheckedHandler;
    }

    internal void RebindSlider(Slider slider, Action<double>? onValueChanged)
    {
        if (_sliderValueChanged.TryGetValue(slider, out var existing))
        {
            slider.ValueChanged -= existing;
            _sliderValueChanged.Remove(slider);
        }

        if (onValueChanged is null)
        {
            return;
        }

        RangeBaseValueChangedEventHandler handler = (_, e) => onValueChanged(e.NewValue);
        slider.ValueChanged += handler;
        _sliderValueChanged[slider] = handler;
    }

    internal void RebindButtonClick(Button button, Action? onClick)
    {
        if (_buttonClicks.TryGetValue(button, out var existing))
        {
            button.Click -= existing;
            _buttonClicks.Remove(button);
        }

        if (onClick is null)
        {
            return;
        }

        RoutedEventHandler handler = (_, _) => onClick();
        button.Click += handler;
        _buttonClicks[button] = handler;
    }

    private static List<Element> NonNullList(IReadOnlyList<Element?> source)
    {
        var list = new List<Element>(source.Count);
        foreach (var item in source)
        {
            if (item is not null)
            {
                list.Add(item);
            }
        }

        return list;
    }
}
