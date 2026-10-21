using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Navigation;
using Microsoft.UI.Reactor;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Media;
using Reactor.Uwp.Hosting;
// 本文件的 IconElement 有两个主人（平台控件基类 / 官方对齐来的独立图标记录），
// 平台那一侧限定成 WuControls.IconElement（别名约定见 Internal/Handlers.Icons.cs 头部）。
using WuControls = Windows.UI.Xaml.Controls;

namespace Reactor.Uwp.Internal;

/// <summary>
/// 把 <see cref="Element"/> 描述树映射到真实 XAML 控件：
/// mount 时按元素类型创建控件；update 时同类型就地改属性、
/// 容器子节点按位置对齐复用，类型不同才替换。
/// 每个 ReactorHost 持有一个实例（保存事件处理器映射）。
/// </summary>
/// <remarks>
/// 元素 → 控件的映射全部走 <see cref="ElementHandlerRegistry"/> 查表，
/// 新增元素只需加一个 handler + 一行注册，不需要改动本文件的任何 switch。
/// </remarks>
internal sealed class Reconciler
{
    private static readonly Action NoopRerender = () => { };

    /// <summary>已经报过"没有 Padding 属性"的原生类型（见 <see cref="ApplyPadding"/>）。</summary>
    private static readonly HashSet<Type> UnsupportedPaddingTypes = new();

    static Reconciler()
    {
        ElementHandlerRegistry.RegisterBuiltIns();
    }

    /// <summary>遍历期生效的 Context 作用域（对齐官方 Reconciler._contextScope）。</summary>
    private readonly ContextScope _contextScope = new();

    private readonly Dictionary<Button, RoutedEventHandler> _buttonClicks = new();
    private readonly Dictionary<Border, ComponentNode> _componentNodes = new();
    private readonly Dictionary<TextBox, TextChangedEventHandler> _textChanged = new();
    private readonly Dictionary<TextBox, RoutedEventHandler> _selectionChanged = new();
    /// <summary>渲染路径正在程序化改选区的那几个框：此时同步抛的 SelectionChanged 不算用户操作。</summary>
    private readonly HashSet<TextBox> _suppressSelectionEvents = new();
    private readonly Dictionary<CheckBox, RoutedEventHandler> _checkBoxChecked = new();
    private readonly Dictionary<CheckBox, RoutedEventHandler> _checkBoxUnchecked = new();
    private readonly Dictionary<Slider, RangeBaseValueChangedEventHandler> _sliderValueChanged = new();

    /// <summary>
    /// 已挂载的 NavigationHost（按宿主 Grid 记）的 per-instance 状态表
    /// （对齐官方 <c>Reconciler._navigationHostNodes</c>）：
    /// 上次渲染的路由、当前子元素/控件、路由订阅、缓存、过渡。
    /// <c>NavigationHostLifecycle</c> 读写它；<see cref="CleanupNavigationHostNode"/> 在卸载时清理。
    /// </summary>
    internal readonly Dictionary<UIElement, NavigationHostNode> _navigationHostNodes = new();

    /// <summary>
    /// 宿主级重渲染入口，由 <see cref="Reactor.Uwp.Hosting.ReactorHost"/> 构造时注入
    /// （对齐官方传给 <c>Reconcile</c> 的 <c>requestRerender</c>：整树重渲染）。
    /// NavigationHost 订阅路由变更后走这里——即使中间组件的 props 没变也不漏切换。
    /// </summary>
    internal Action? HostRerender { get; set; }

    /// <summary>正在渲染的组件节点（供 NavigationHost 捕获"拥有它的组件"的重渲染入口）。</summary>
    private ComponentNode? _renderingNode;

    /// <summary>
    /// 构建失败占位块的标记（打在 <see cref="Border.Tag"/> 上）。
    /// </summary>
    /// <remarks>
    /// <b>为什么用标记而不是"记一个失败控件的集合"。</b>之前这里是
    /// <c>HashSet&lt;UIElement&gt; _failedBuilds</c>，只增不减：占位块被替换、
    /// 从树上摘掉之后，协调器依然强引用着它 —— 一个页面反复出错就会把这些
    /// 废弃的 <c>Border</c>（连带它的 <c>TextBlock</c>、画笔）整个生命周期钉住，
    /// 这是实打实的泄漏。
    /// <para>
    /// 标记打在控件自己身上就没有这个问题：占位块一被移除、不再被树引用，
    /// 它就随着 GC 一起走，"记不记得它失败过"这件事也随之消失——而那正是我们
    /// 需要的语义（还在树上的占位块才需要被跳过）。
    /// </para>
    /// </remarks>
    private const string BuildFailureTag = "reactor:build-failure";

    // ── 元素 → 控件 分发 ────────────────────────────────────────

    internal UIElement Build(Element element)
    {
        // 官方把 ElementRef 的 CurrentChanged 通知打成一批，边界挂在整趟 reconcile 的
        // 首尾（src/Reactor/Core/Reconciler.cs:1720 BeginCommit、:1817 EndCommitAndFlush），
        // 于是"一次提交里同一个 ref 换绑多次"只播最后一次通知。
        // 我们的递归入口是 Build 与 Patch，批就挂在这两个方法的首尾；
        // ReferenceDirtySet 的深度计数是 ThreadStatic 的，嵌套调用只有最外层那次真正 flush。
        // 下面这个包装刻意只做批，方法体一字未动地搬进了 BuildCore。
        Microsoft.UI.Reactor.Core.V1Protocol.ReferenceDirtySet.BeginCommit();
        try
        {
            return BuildCore(element);
        }
        finally
        {
            Microsoft.UI.Reactor.Core.V1Protocol.ReferenceDirtySet.EndCommitAndFlush();
        }
    }

    private UIElement BuildCore(Element element)
    {
        using var scope = PushContext(element);

        // 挂载期：修饰值一律无条件写成本地值（原因见 PropWriter 类顶注释）。
        // 必须包住 handler.Mount——子元素是在它里面递归 Build 的。
        using var mount = PropWriter.BeginMount();

        // 诊断期：崩溃前最后一个 build 的元素就是嫌疑区域
        // （原生异常没有托管堆栈，只能靠这个序列反推）。
        Hosting.ReactorApplication.Trace($"[reactor] build {element.GetType().Name}");

        UIElement native;
        if (element is ComponentElement or FuncElement or MemoElement)
        {
            native = BuildComponent(element);
        }
        else if (ElementHandlerRegistry.TryGet(element.GetType(), out var handler))
        {
            try
            {
                native = handler.Mount(this, element, NoopRerender);
            }
            catch (Exception ex)
            {
                // 一个元素的 WinRT 投影踩雷（典型是集合/对象属性不被接受）不该拖垮整个进程：
                // UWP 里未处理异常 = 进程直接终止，用户只看到"应用崩溃"。
                // 这里降级成可见的占位块 + 日志，页面其余部分照常渲染。
                Hosting.ReactorApplication.Trace(
                    $"[reactor] 元素构建失败 {element.GetType().Name}: {ex.Message}");
                native = BuildFailure(element.GetType().Name, ex.Message);
            }
        }
        else
        {
            throw new NotSupportedException(
                $"不支持的元素类型: {element.GetType().FullName}");
        }

        // 降级成占位块的那一条<b>不再走修饰符与 setter</b>。
        //
        // 【真机现读出来的坑，2026-10-21】那只 Border 不是元素声明里的控件，
        // 而 <c>.Set(c => configure((Frame)c))</c> 这类 setter 的<strong>cast 是按声明控件写的</strong>
        // （ElementSetExtensions.cs:358 就是那句 <c>(Frame)c)</c>）。
        // 拿占位块去跑它，当场 InvalidCastException——而这一次抛点在上面的 try <strong>外面</strong>，
        // 于是异常一路冒到<strong>父容器</strong>的构建里：实测一行
        // "元素构建失败 StackElement: Unable to cast object of type 'Border' to type 'Frame'"，
        // 后果是<strong>整棵容器</strong>一起被换成占位块，页面其余部分跟着没了。
        // 这正好把这段降级想防的事（"一个元素的踩雷不该拖垮整页"）反着做了一遍。
        // 官方没有这一档：它不把元素挂载期异常咽成占位块（见 <c>Handlers.XamlInterop.cs</c>
        // 类注释里那条记录在案的偏离），所以这条保护是<strong>我们这套降级自带的义务</strong>。
        if (!IsBuildFailure(native))
        {
            ApplyModifiers(native, element.Modifiers, oldModifiers: null);

            // 逐控件资源覆盖（lightweight styling）与修饰符是同一批工作：官方在挂载期
            // （Reconciler.Mount.cs:196）与更新期（Reconciler.Update.cs:311）各调一次
            // ApplyResourceOverrides，少任何一次都不是"少一点效果"而是"这条 fluent 是假的"。
            // 只在这一项声明了覆盖时才动手：官方同判据，没声明的控件一次 Resources 写入都不会有。
            if (element.ResourceOverrides is not null && native is FrameworkElement mountedFe)
            {
                ResourceOverridesApplier.ApplyResourceOverrides(mountedFe, null, element.ResourceOverrides);
            }
        }

        return native;
    }

    private static UIElement BuildFailure(string elementName, string message) =>
        new Border
        {
            // 打标记而不是记进集合：占位块卸载后不该被协调器继续持有（见字段注释）。
            Tag = BuildFailureTag,
            Padding = new Thickness(6, 4, 6, 4),
            Background = new SolidColorBrush(Windows.UI.Colors.OrangeRed) { Opacity = 0.15 },
            Child = new TextBlock
            {
                Text = $"[构建失败] {elementName}: {message}",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Windows.UI.Colors.OrangeRed),
            },
        };

    /// <summary>
    /// 构建图标（SettingsCard / Expander 的 <c>HeaderIcon</c> 只接受
    /// <see cref="Windows.UI.Xaml.Controls.IconElement"/>，不能塞任意 UIElement）。
    /// 非图标元素返回 null，宿主静默降级为无图标。
    /// <para>
    /// 独立图标（<c>Core.IconElement</c>）走这条路是通的：它的 handler 交出的就是平台图标控件，
    /// 而 UWP 面上那个基类是 <c>FrameworkElement</c> 的子类
    /// （现读 <c>Windows.winmd</c>：<c>public class IconElement : FrameworkElement, IIconElement</c>），
    /// 本身就是 <c>UIElement</c>，站得进可视树、也塞得进只收平台图标的槽。
    /// </para>
    /// </summary>
    internal static WuControls.IconElement? BuildIcon(Reconciler reconciler, Element? element) =>
        element is null ? null : reconciler.Build(element) as WuControls.IconElement;

    /// <summary>
    /// 将旧描述对应的真实控件就地更新为新描述。
    /// 调用方需保证 old/next 是同一 Element 记录类型。
    /// </summary>
    internal void Patch(UIElement native, Element old, Element next)
    {
        using var scope = PushContext(next);

        // 提交批的另一半，与 Build 上面那段注释同一条口径：换绑 ref 走的是 update 路径，
        // 所以批也必须包住 Patch，否则一次更新里 old/new 两个 ref 的清零与写入
        // 会各自同步播一次通知。
        Microsoft.UI.Reactor.Core.V1Protocol.ReferenceDirtySet.BeginCommit();
        try
        {
            PatchCore(native, old, next);
        }
        catch (Exception ex)
        {
            // patch 期异常同样会终止进程，而堆栈里只有 handler 内部帧，
            // 看不出是哪一类元素；这里补一条定位日志再原样抛出。
            Hosting.ReactorApplication.Trace(
                $"[reactor] patch 失败: {old.GetType().Name} -> {next.GetType().Name} " +
                $"(native={native.GetType().Name}) - {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
            throw;
        }
        finally
        {
            Microsoft.UI.Reactor.Core.V1Protocol.ReferenceDirtySet.EndCommitAndFlush();
        }
    }

    private void PatchCore(UIElement native, Element old, Element next)
    {
        if (IsBuildFailure(native))
        {
            // 上一次构建就失败过，占位块不是真实控件，没法就地 patch。
            // 保持占位（已记日志），避免二次抛异常把进程带崩。
            return;
        }

        if (next is ComponentElement or FuncElement or MemoElement)
        {
            if (native is not Border wrapper)
            {
                throw new NotSupportedException(
                    $"组件元素必须挂在 Border 上，实际是 {native.GetType().FullName}");
            }

            PatchComponent(wrapper, next);
        }
        else if (ElementHandlerRegistry.TryGet(next.GetType(), out var handler) &&
                 handler.TryUpdate(this, old, next, native, NoopRerender))
        {
            // handler 已就地完成更新
        }
        else
        {
            throw new NotSupportedException(
                $"无法更新控件 {native.GetType().FullName} -> {next.GetType().FullName}");
        }

        ApplyModifiers(native, next.Modifiers, old.Modifiers);

        // 资源覆盖的更新侧，与挂载侧成对（官方 Reconciler.Update.cs:311 同判据：
        // <b>新旧任一侧有</b>就要动手——只有旧的有、新的整条撤掉，正是"该拆键"的那一轮）。
        // 拆与写都由 ApplyResourceOverrides 按控件上登记的 managed 键来算，
        // 不依赖 old 是否为 null（官方 issue #675 那一笔，方法注释里有）。
        if ((next.ResourceOverrides is not null || old.ResourceOverrides is not null) &&
            native is FrameworkElement patchedFe)
        {
            ResourceOverridesApplier.ApplyResourceOverrides(
                patchedFe, old.ResourceOverrides, next.ResourceOverrides);
        }
    }

    /// <summary>
    /// 两个描述是否可以复用同一个真实控件：先按记录类型，再看组件类型，
    /// 最后<b>问 handler 一句</b>（载荷多态的那一族只有它能分辨）。
    /// </summary>
    /// <remarks>
    /// 光看记录类型对组件元素是不够的：两个无 props 的 <see cref="ComponentElement"/>
    /// 记录类型完全相同，但 <c>ComponentType</c> 可以完全不同（切页就是这种场景）。
    /// 这里必须判成"不能复用"，让 Frame 走导航重建；否则会拿 A 页面的节点去
    /// patch 成 B 页面（曾因此在 TransferNode 里抛 E_INVALIDARG 导致后半截菜单全打不开）。
    /// <para>
    /// 第三条 <c>CanReuse</c> 是同一条病的第二个形态：<c>Core.IconElement</c> 把五种平台控件
    /// 收在同一个记录类型后面，<c>FontIconData</c> 换成 <c>SymbolIconData</c> 时记录类型没变、
    /// 复用却必须停（原地改 glyph 等于"图标没跟着换"）。这一问写成 handler 回调而不是在
    /// 这里 <c>is IconElement</c>：本文件的既有承诺是"新增元素不改动这里的 switch"，
    /// 而且下一个载荷多态的元素（官方那条 <c>RichTextInlineUIContainer</c> 之类）会直接用同一条口子。
    /// <b>这一问只许比载荷的运行类型</b>，比整元素值相等会把带 <c>.Set</c> 的元素
    /// 打成"每帧都变"，patch 退成逐帧重建（<c>SetContractTests</c> 钉的就是这条）。
    /// </para>
    /// </remarks>
    internal static bool CanPatch(Element? old, Element? next) =>
        old is not null
        && next is not null
        && old.GetType() == next.GetType()
        && (old is not ComponentElement oldComp
            || next is not ComponentElement nextComp
            || oldComp.ComponentType == nextComp.ComponentType)
        && (!ElementHandlerRegistry.TryGet(next.GetType(), out var reuseHandler)
            || reuseHandler.CanReuse(old, next));

    // ── 供 handler 递归使用的内部入口 ────────────────────────────

    /// <summary>构建 Panel 的全部子节点，并应用容器附加属性（Grid 行列等）。</summary>
    internal void BuildChildren(Panel panel, Element parentElement, IReadOnlyList<Element?> children)
    {
        foreach (var child in NonNull(children))
        {
            var childNative = Build(child);
            panel.Children.Add(childNative);
            AttachChild(parentElement, panel, childNative, child);
        }
    }

    /// <summary>就地 patch Panel 的子节点序列。</summary>
    internal void PatchPanelChildren(
        Panel panel,
        Element parentElement,
        IReadOnlyList<Element?> oldChildren,
        IReadOnlyList<Element?> nextChildren)
    {
        PatchChildrenCore(panel, oldChildren, nextChildren);

        // 附加属性（Grid 行列）每次都要重刷：子节点可能被重排/复用。
        var kids = NonNull(nextChildren);
        var count = Math.Min(panel.Children.Count, kids.Count);
        for (var i = 0; i < count; i++)
        {
            AttachChild(parentElement, panel, panel.Children[i], kids[i]);
        }
    }

    /// <summary>
    /// 单子元素容器（ContentControl / Border）的子节点 patch：
    /// 同类型就地 patch，不同类型或结构变化则卸载重建。
    /// </summary>
    internal void PatchSingleChild(UIElement container, Element? oldChild, Element? newChild)
    {
        Func<UIElement?> getter;
        Action<UIElement?> setter;

        // 「这个容器的子内容放在哪」只有一个答案，见 SingleChildAccessor 的类注释：
        // patch 与卸载曾经各写一份、卸载那份少了一级，代价是登记进来的容器在
        // 整棵子树被丢弃时槽里的组件一个都不回收。这里不再重复那张三级表。
        if (!SingleChildAccessor.TryGetSlot(container, out getter, out setter))
        {
            // 未知容器类型：静默 return 会让"整棵子树永远不更新"这类问题极难发现，
            // 这里显式留痕。
            Hosting.ReactorApplication.Trace(
                $"[reactor] 单子元素容器不支持就地更新: {container.GetType().FullName}");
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

    /// <summary>ItemsControl（ListView / GridView）的条目 patch。</summary>
    internal void PatchItems(
        ItemsControl control,
        IReadOnlyList<Element?> oldItems,
        IReadOnlyList<Element?> newItems)
    {
        var oldKids = NonNull(oldItems);
        var newKids = NonNull(newItems);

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
                    Patch(native, oldKids[i], newKids[i]);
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
            control.Items.Add(Build(kid));
        }
    }

    private void AttachChild(Element parentElement, UIElement parent, UIElement child, Element childElement)
    {
        if (childElement.Modifiers?.Grid is null)
        {
            return;
        }

        if (ElementHandlerRegistry.TryGet(parentElement.GetType(), out var handler))
        {
            handler.AttachChild(parent, child, childElement);
        }
    }

    // ── Context 作用域 ──────────────────────────────────────────

    /// <summary>进入带 <c>Provide</c> 值的元素时压栈，离开时弹栈。</summary>
    private IDisposable PushContext(Element element)
    {
        var values = element.Modifiers?.ContextValues;
        if (values is null || values.Count == 0)
        {
            return NullScope.Instance;
        }

        return new ContextPop(_contextScope, _contextScope.Push(values));
    }

    private sealed class NullScope : IDisposable
    {
        public static readonly NullScope Instance = new();

        public void Dispose()
        {
        }
    }

    private sealed class ContextPop : IDisposable
    {
        private readonly ContextScope _scope;
        private readonly int _count;
        private bool _disposed;

        public ContextPop(ContextScope scope, int count)
        {
            _scope = scope;
            _count = count;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _scope.Pop(_count);
        }
    }

    // ── 组件 ────────────────────────────────────────────────────

    /// <summary>
    /// 挂载一个子组件：创建 Border 锚点、ComponentNode，并独立渲染子树。
    /// 类组件（<see cref="ComponentElement"/>）与内联函数组件
    /// （<see cref="FuncElement"/> / <see cref="MemoElement"/>）共用这一条路径。
    /// </summary>
    /// <remarks>
    /// 对齐官方 <c>Reconciler.Mount.cs:106</c>（分发）、<c>:884 MountFuncComponent</c> 与
    /// <c>:923 MountMemoComponent</c>：官方那三个方法除了"渲染依据从哪来"之外一字不差，
    /// 都是"新建 <c>RenderContext</c> + Border 锚点 + 把节点登记进 <c>_componentNodes</c> +
    /// 注入重渲染入口 + 固化 Context 作用域 + 渲染"。我们因此<b>不另开一套表</b>：
    /// 卸载递归（<c>UnmountTree</c> 按 Border 查 <c>_componentNodes</c>）、
    /// 重渲染排队（<c>RenderBatcher</c>）、NavigationHost 找宿主组件这几条
    /// 全部自动覆盖到内联组件上——少写一套表就是少一套"卸载时忘了摘"的机会。
    /// </remarks>
    private Border BuildComponent(Element element)
    {
        Component? component = null;
        Type? componentType = null;
        object? props = null;
        RenderContext context;

        if (element is ComponentElement compElement)
        {
            componentType = compElement.ComponentType;
            props = compElement.Props;
            component = (Component)Activator.CreateInstance(compElement.ComponentType)!;

            if (compElement.Props is not null && component is IPropsReceiver receiver)
            {
                receiver.SetProps(compElement.Props);
            }

            context = component.Context;
        }
        else
        {
            // 内联组件没有实例可挂 hook，上下文由节点持有（官方同形：
            // MountFuncComponent 第一行就是 var ctx = new RenderContext()）。
            context = new RenderContext();
        }

        var wrapper = new Border();
        var node = new ComponentNode
        {
            ComponentType = componentType,
            Props = props,
            Instance = component,
            Context = context,
            SourceElement = element,
            MemoDependencies = (element as MemoElement)?.Dependencies,
            NativeRoot = wrapper,
        };

        _componentNodes[wrapper] = node;

        // 子组件独立重渲染：只 patch 自己的 Border.Child
        // 必须在 UI 线程执行；跨线程调用通过 Dispatcher marshal
        void RequestComponentRerender()
        {
            if (!node.IsMounted)
            {
                return;
            }

            // 与宿主同一条规则：一轮消息泵内的多次 setState 合并成一次。
            // 之前这里没有合并，UI 线程上连发 N 次就是 N 次"整棵子树 Render + Patch"。
            // 统一走 RunAsync 之后，"patch 途中被控件事件同步触发"这个重入场景
            // 也一并解决了：回调排在当前这一轮之后，内外两层 patch 不会交错
            // （否则原生子控件数量会与 element 子节点数量错位，随后索引越界崩溃）。
            if (!node.Rerender.TrySchedule())
            {
                return;
            }

            _ = wrapper.Dispatcher.RunAsync(
                Windows.UI.Core.CoreDispatcherPriority.Normal, DoRerender);

            // 子组件自己的一轮重渲染。整段包在 RunPass 里，
            // 这样 patch 途中由控件事件同步触发的状态更新会被识别为"重入"并推迟。
            void DoRerender()
            {
                // 先复位再渲染：渲染期间（同步的控件事件回调里）到来的 setState
                // 必须能排上下一轮，而不是被本轮那个已消费的标志位挡掉。
                // 这里走 BeginRender 而不是 Reset：只有进入渲染态才能识别
                // "渲染期间触发的请求"，从而挡住 Render()/effect 里同步 setState
                // 造成的无限自我重渲染（见 RenderBatcher.SelfTriggerCount）。
                node.Rerender.BeginRender();
                try
                {
                    if (!node.IsMounted)
                    {
                        return;
                    }

                    RunPass(() =>
                    {
                        if (!node.IsMounted)
                        {
                            return;
                        }

                        RenderComponentTree(node, wrapper);
                    });
                }
                finally
                {
                    // 同宿主那条路径：抛异常也要退出渲染态，否则会误报死循环。
                    node.Rerender.EndRender();
                }
            }
        }

        context.RequestRerender = RequestComponentRerender;
        context.IsMountedCheck = () => node.IsMounted;

        // NavigationHost 捕获用：让挂在子树里的导航宿主能戳本组件重渲染
        // （对齐官方 nav host 自订阅 RouteChanged 的语义，见 NavigationHostLifecycle 适配说明）。
        node.RequestRerender = RequestComponentRerender;

        // 首次渲染子组件：先把祖先提供的 Context 固化到节点上，
        // 之后（可能异步）重渲染时仍然能读到。
        node.ContextScope.ReplaceWith(_contextScope);
        RenderComponentTree(node, wrapper);

        return wrapper;
    }

    /// <summary>渲染（或重渲染）一个组件的子树，并把结果落到 wrapper.Child。</summary>
    private void RenderComponentTree(ComponentNode node, Border wrapper)
    {
        // 记录"正在渲染的组件"：挂载期创建的 NavigationHost 据此拿到本组件的
        // 重渲染入口（官方等价物是 Mount 时传下来的 requestRerender）。
        var previousRenderingNode = _renderingNode;
        _renderingNode = node;
        try
        {
            RenderComponentTreeCore(node, wrapper);
        }
        finally
        {
            _renderingNode = previousRenderingNode;
        }
    }

    private void RenderComponentTreeCore(ComponentNode node, Border wrapper)
    {
        Element nextElement;

        if (node.Instance is { } instance)
        {
            instance.BeginRender(node.ContextScope);
            nextElement = instance.Render();
            instance.EndRender();
        }
        else
        {
            // 内联函数组件：渲染依据是节点上那份元素携带的委托
            // （官方 Reconciler.cs:2107-2124 的三条分支——类组件走 Instance.Render()，
            //  FuncElement 走 func.RenderFunc(node.Context)，MemoElement 走 memo.RenderFunc(node.Context)。
            // 三者用的是同一个 node.Context，hook 槽位因此跨渲染稳定。）
            var render = node.SourceElement switch
            {
                FuncElement func => func.RenderFunc,
                MemoElement memo => memo.RenderFunc,
                null => throw new NotSupportedException("组件节点没有声明元素，无法渲染"),
                var other => throw new NotSupportedException(
                    $"内联组件节点上挂的是 {other.GetType().Name}，没有对应的渲染入口"),
            };

            node.Context.BeginRender(node.ContextScope);
            nextElement = render(node.Context);
            node.Context.EndRender();
        }

        if (node.CurrentElement is null ||
            wrapper.Child is not UIElement childNative ||
            !CanPatch(node.CurrentElement, nextElement))
        {
            // 整子树替换前，先清理旧子树（事件解绑 + 嵌套组件 cleanup）
            if (wrapper.Child is UIElement oldChild && node.CurrentElement is not null)
            {
                UnmountNative(oldChild, node.CurrentElement);
            }

            wrapper.Child = Build(nextElement);
        }
        else
        {
            Patch(childNative, node.CurrentElement, nextElement);
        }

        node.CurrentElement = nextElement;
    }

    /// <summary>
    /// 就地更新子组件：类组件按 props / <c>ShouldUpdate</c> 决定是否重渲染，
    /// <see cref="FuncElement"/> <b>每轮都重渲染</b>，<see cref="MemoElement"/> 按依赖决定是否重渲染；
    /// 声明种类变化则整子树卸载重挂。父组件重渲染时调用。
    /// </summary>
    /// <remarks>
    /// 三条闸门对齐官方 <c>Reconciler.cs:1989-2058</c>（<c>ReconcileComponent</c> 的
    /// <c>skipRender</c> 判定）与 <c>Reconciler.Update.cs:220-225</c>（三类组件都路由到
    /// <c>UpdateComponent</c>）：<br/>
    /// ① <b>FuncElement 没有闸门</b>——官方那条注释写得很直白："re-renders on every parent
    /// render (no memoization)"（<c>Elements/Dsl.cs:1229-1240</c>）。它存在的意义就是
    /// "我要每轮都重算，但我不想像类组件那样声明 props"。<br/>
    /// ② <b>MemoElement 只看依赖</b>：两侧都为 null = 永不随父重渲染；一侧为 null 或长度不等
    /// 或逐项 <c>Equals</c> 不等 = 变了（官方 <c>Reconciler.cs:2029-2031</c> +
    /// <c>:3097-3105 DepsEqual</c>，逐字照搬）。<br/>
    /// ③ <b>跳过重渲染那一轮仍然要换掉 <c>SourceElement</c></b>：官方在 skip 分支里做同件事
    /// （<c>:2039</c> 写 <c>node.Element = newEl</c>，<c>:2051-2055</c> 那条
    /// "stale-delegate guard"）。不做这件事的后果是"这一轮没重渲染"变成
    /// "下一次自触发渲染拿旧委托渲染"——内容会退回上一版的闭包，比不渲染更难查。
    /// <para>
    /// <b>官方第四条我们没有：消费过的 Context 变了要强制重渲染</b>
    /// （<c>:2021</c> 与 <c>:2032</c> 的 <c>HasConsumedContextChanged(node)</c>）。
    /// 本仓组件层没有 context 版本追踪，类组件同账——见 <see cref="MemoElement"/> 的偏离说明。
    /// </para>
    /// </remarks>
    private void PatchComponent(Border wrapper, Element next)
    {
        if (!_componentNodes.TryGetValue(wrapper, out var node))
        {
            // 防御：组件节点丢失（不应发生），重建
            var newWrapper = BuildComponent(next);
            TransferNode(newWrapper, wrapper);
            return;
        }

        if (node.SourceElement?.GetType() != next.GetType()
            || (next is ComponentElement nextClass && node.ComponentType != nextClass.ComponentType))
        {
            // 组件类型变化：整子树卸载重挂
            node.IsMounted = false;
            node.Context.RunCleanups();
            _componentNodes.Remove(wrapper);

            var newWrapper = BuildComponent(next);
            TransferNode(newWrapper, wrapper);
            return;
        }

        // 父树可能新增/修改了 Provide，先把最新的 Context 固化下来
        node.ContextScope.ReplaceWith(_contextScope);

        if (next is ComponentElement nextComp)
        {
            // 同类型：更新 props，按 ShouldUpdate 决定是否重渲染子树
            var oldProps = node.Props;
            node.Props = nextComp.Props;

            if (node.Instance is IPropsReceiver receiver)
            {
                // Component<TProps>：UpdateProps 内部更新 Props 并调 ShouldUpdate
                if (receiver.UpdateProps(nextComp.Props))
                {
                    RerenderComponent(node, wrapper);
                }
            }
            else if (!Equals(oldProps, nextComp.Props))
            {
                // 无 props 组件：props 变化即重渲染（简化策略）
                RerenderComponent(node, wrapper);
            }
            // props 相等：跳过重渲染（子组件只响应自己的 state）
            return;
        }

        if (next is FuncElement)
        {
            node.SourceElement = next;
            RerenderComponent(node, wrapper);
            return;
        }

        if (next is MemoElement memo)
        {
            // 判据本体在 InlineComponentPolicy（无头面能真跑那一族真值表；
            // 语义逐分支来自官方 Reconciler.cs:2029-2031 与 :3097-3105）。
            var depsChanged = InlineComponentPolicy.MemoShouldRerender(
                node.MemoDependencies, memo.Dependencies);

            // 无论渲不渲染，声明元素都要换成这一轮那一份（理由见方法注释 ③）。
            node.SourceElement = next;

            if (depsChanged)
            {
                node.MemoDependencies = memo.Dependencies;
                RerenderComponent(node, wrapper);
            }
        }
    }

    /// <summary>把重建出来的组件节点挂回原 wrapper（保持视觉树位置不变）。</summary>
    /// <remarks>
    /// <b>必须先摘后挂</b>：XAML 不允许一个控件同时挂在两个父节点下，
    /// 直接写 <c>wrapper.Child = newWrapper.Child</c> 会抛 0x80070057
    /// （E_INVALIDARG，"Value does not fall within the expected range"）。
    /// </remarks>
    private void TransferNode(Border newWrapper, Border wrapper)
    {
        var child = newWrapper.Child;
        newWrapper.Child = null;
        wrapper.Child = child;

        if (_componentNodes.TryGetValue(newWrapper, out var newNode))
        {
            _componentNodes.Remove(newWrapper);
            newNode.NativeRoot = wrapper;
            _componentNodes[wrapper] = newNode;
        }
    }

    /// <summary>
    /// 执行一轮渲染 / patch。
    /// </summary>
    /// <remarks>
    /// <b>重入保护不在这一层了。</b>以前这里置一个 <c>_inRenderPass</c> 标志位，
    /// 让渲染过程中（同步的控件事件回调里）到来的 setState 走"推迟"分支——
    /// 否则内外两层 patch 会交错改同一棵原生树，同一个 Panel 多出一个原生子控件，
    /// 下一次 patch 按 element 数量索引就 <c>ArgumentOutOfRangeException</c>。
    /// <para>
    /// 现在两条重渲染路径都统一走 <c>Dispatcher.RunAsync</c>
    /// （见 <see cref="Reactor.Uwp.Hosting.ReactorHost.RequestRerender"/> 与
    /// <c>BuildComponent</c> 里的 <c>RequestComponentRerender</c>）：
    /// 回调天然排在当前这一轮之后，重入从结构上就不可能发生，
    /// 标志位失去读者，遂删。批处理顺带把连发的 setState 合并成一次。
    /// </para>
    /// </remarks>
    internal void RunPass(Action pass) => pass();

    /// <summary>重渲染组件子树（在 UI 线程上调用）。</summary>
    private void RerenderComponent(ComponentNode node, Border wrapper)
    {
        if (!node.IsMounted)
        {
            return;
        }

        RunPass(() => RenderComponentTree(node, wrapper));
    }

    // ── 子节点 diff ─────────────────────────────────────────────

    private void PatchChildrenCore(
        Panel panel,
        IReadOnlyList<Element?> oldChildren,
        IReadOnlyList<Element?> nextChildren)
    {
        var oldKids = NonNull(oldChildren);
        var newKids = NonNull(nextChildren);

        // 前置一致性检查：原生子控件必须与上一次渲染的 element 子节点一一对应。
        // 一旦数量对不上说明原生树已经和 element 树错位，继续按位置索引必然越界，
        // 这里直接退化为整段重建（宁可丢焦点，也不能崩）。
        if (panel.Children.Count != oldKids.Count)
        {
            Hosting.ReactorApplication.Trace(
                $"[reactor] 子节点错位，重建: natives={panel.Children.Count} " +
                $"old={oldKids.Count} new={newKids.Count} panel={panel.GetType().Name}");
            RebuildChildren(panel, oldKids, newKids);
            return;
        }

        // 快速路径：子节点序列结构完全一致（数量、每位置类型、每位置 Key）。
        // 此时仅就地 Patch，绝不动 Children 集合 —— 否则 Clear/Re-Add 会把
        // 正在交互的控件（TextBox 焦点、Slider 拖动）detach，导致状态丢失。
        if (oldKids.Count == newKids.Count && panel.Children.Count == oldKids.Count)
        {
            var structurallySame = true;
            for (var i = 0; i < oldKids.Count; i++)
            {
                if (!CanPatch(oldKids[i], newKids[i]) ||
                    !Equals(oldKids[i].Key, newKids[i].Key))
                {
                    structurallySame = false;
                    break;
                }
            }

            if (structurallySame)
            {
                for (var i = 0; i < oldKids.Count; i++)
                {
                    Patch(panel.Children[i], oldKids[i], newKids[i]);
                }

                return;
            }
        }

        // 慢路径（结构/顺序变化）：最小 keyed diff。
        // 有 Key 的子节点按 Key 匹配，无 Key 的按位置对齐。
        // 不做 LIS / 最小编辑距离，仅支持同类型重排（A,B → B,A）。
        var oldKeyed = new Dictionary<string, (Element Element, UIElement Native)>();
        var oldUnkeyed = new List<(Element Element, UIElement Native)>();

        // 原生控件 → 它对应的 element：卸载时用，避免用"面板下标"去索引
        // element 列表（两者数量一旦对不上就是越界崩溃）。
        var elementByNative = new Dictionary<UIElement, Element>();

        for (var i = 0; i < oldKids.Count; i++)
        {
            var el = oldKids[i];
            var native = panel.Children[i];
            elementByNative[native] = el;

            if (el.Key is { } key)
            {
                oldKeyed[key] = (el, native);
            }
            else
            {
                oldUnkeyed.Add((el, native));
            }
        }

        var newKeyed = new List<(string Key, Element Element, int NewIndex)>();
        var newUnkeyed = new List<(Element Element, int NewIndex)>();

        for (var i = 0; i < newKids.Count; i++)
        {
            var el = newKids[i];
            if (el.Key is { } key)
            {
                newKeyed.Add((key, el, i));
            }
            else
            {
                newUnkeyed.Add((el, i));
            }
        }

        var newNatives = new UIElement?[newKids.Count];

        // 处理 key 匹配的子节点
        foreach (var (key, newEl, newIdx) in newKeyed)
        {
            if (oldKeyed.TryGetValue(key, out var oldPair))
            {
                oldKeyed.Remove(key); // 一个 old key 只匹配一次，重复 key 走新增分支，避免同一原生控件复用两次导致越界

                if (CanPatch(oldPair.Element, newEl))
                {
                    Patch(oldPair.Native, oldPair.Element, newEl);
                    newNatives[newIdx] = oldPair.Native;
                }
                else
                {
                    // 类型变化：卸载旧控件，创建新控件
                    UnmountNative(oldPair.Native, oldPair.Element);
                    newNatives[newIdx] = Build(newEl);
                }
            }
            else
            {
                // 新增 key：创建新控件
                newNatives[newIdx] = Build(newEl);
            }
        }

        // 处理无 key 的子节点（按位置对齐）
        for (var i = 0; i < newUnkeyed.Count; i++)
        {
            var (newEl, newIdx) = newUnkeyed[i];

            if (i < oldUnkeyed.Count)
            {
                var oldPair = oldUnkeyed[i];

                if (CanPatch(oldPair.Element, newEl))
                {
                    Patch(oldPair.Native, oldPair.Element, newEl);
                    newNatives[newIdx] = oldPair.Native;
                }
                else
                {
                    UnmountNative(oldPair.Native, oldPair.Element);
                    newNatives[newIdx] = Build(newEl);
                }
            }
            else
            {
                newNatives[newIdx] = Build(newEl);
            }
        }

        // 目标顺序（与 newKids 一一对应）。理论上不会有 null，这里兜底补建；
        // 同一个原生控件绝不能落在两个位置上 —— XAML 会抛"已有逻辑父级"。
        var finalOrder = new List<UIElement>(newNatives.Length);
        var used = new HashSet<UIElement>();
        for (var i = 0; i < newNatives.Length; i++)
        {
            var target = newNatives[i];
            if (target is null || !used.Add(target))
            {
                target = Build(newKids[i]);
                newNatives[i] = target;
                used.Add(target);
            }

            finalOrder.Add(target);
        }

        // 移除不再需要的控件：按"目标需求的份数"保留，
        // 富余的重复副本（原生树已错位的残留）也会被一并清掉。
        var needed = new Dictionary<UIElement, int>();
        foreach (var target in finalOrder)
        {
            needed[target] = needed.TryGetValue(target, out var n) ? n + 1 : 1;
        }

        for (var i = panel.Children.Count - 1; i >= 0; i--)
        {
            var child = panel.Children[i];
            if (needed.TryGetValue(child, out var remaining) && remaining > 0)
            {
                needed[child] = remaining - 1;
                continue;
            }

            UnmountNative(
                child,
                elementByNative.TryGetValue(child, out var staleElement)
                    ? staleElement
                    : EmptyElement.Instance);
            panel.Children.RemoveAt(i);
        }

        // 就地重排：处理完位置 i 后 panel.Children[0..i] 恒等于 finalOrder[0..i]，
        // 后续步骤只在下标 >= i+1 处增删，不会破坏已固定的前缀 → 必然收敛。
        // 复用控件仅在顺序真的变化时才被 Remove/Insert（否则原地不动，保住焦点）。
        //
        // 先用 O(n) 判一次"是否已经同序"：绝大多数 patch 顺序没变，
        // 直接整段跳过。以前是每个下标都 IndexOfNative 线性扫一遍（内层 O(n)），
        // 即使顺序一模一样也要扫 n 次 —— n 个节点就是 n² 次引用比较。
        // 顺序真变了也从第一个不匹配处才开工（见 Reorder.FirstMismatch）。
        var firstMismatch = Reorder.FirstMismatch(panel.Children, finalOrder);
        if (firstMismatch >= 0)
        {
            for (var i = firstMismatch; i < finalOrder.Count; i++)
            {
                var target = finalOrder[i];

                // 从 i 开始找：前缀 [0..i) 已固定为 finalOrder[0..i)，
                // 而 finalOrder 已去重，target 不可能藏在前缀里。
                var current = IndexOfNative(panel, target, i);
                if (current == i)
                {
                    continue;
                }

                if (current >= 0)
                {
                    panel.Children.RemoveAt(current);
                }

                panel.Children.Insert(Math.Min(i, panel.Children.Count), target);
            }
        }

        // 收尾一致性校验：面板最终必须恰好是 finalOrder。
        // 走到这里若数量不符，说明上面哪一步漏了，宁可整体重建也不要带着错位继续。
        if (panel.Children.Count != finalOrder.Count)
        {
            Hosting.ReactorApplication.Trace(
                $"[reactor] 重排后数量不符，重建: natives={panel.Children.Count} " +
                $"expected={finalOrder.Count} panel={panel.GetType().Name} " +
                $"old=[{Describe(oldKids)}] new=[{Describe(newKids)}]");
            RebuildChildren(panel, oldKids, newKids);
        }
    }

    /// <summary>
    /// 找 <paramref name="target"/> 在面板里的位置。
    /// </summary>
    /// <param name="startIndex">
    /// 从哪个下标开始找。<b>不是可选的微优化</b>：重排循环依赖
    /// "前缀已固定且 finalOrder 已去重"这个不变量，从 0 开始扫既慢又容易让
    /// 后面的删除/插入逻辑误判。
    /// </param>
    private static int IndexOfNative(Panel panel, UIElement target, int startIndex = 0)
    {
        for (var i = startIndex; i < panel.Children.Count; i++)
        {
            if (ReferenceEquals(panel.Children[i], target))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>这个原生控件是不是"上次构建失败"留下的占位块（见 <see cref="BuildFailureTag"/>）。</summary>
    private static bool IsBuildFailure(UIElement native) =>
        native is Border { Tag: string tag } && tag == BuildFailureTag;

    /// <summary>把 element 序列描述成便于比对的字符串（类型 + Key），仅用于诊断。</summary>
    private static string Describe(IReadOnlyList<Element> elements)
    {
        var parts = new string[elements.Count];
        for (var i = 0; i < elements.Count; i++)
        {
            var element = elements[i];
            parts[i] = element.Key is { } key
                ? element.GetType().Name + "#" + key
                : element.GetType().Name;
        }

        return string.Join(", ", parts);
    }

    /// <summary>
    /// 兜底路径：整段卸载 + 重建子节点。仅在原生树与 element 树已错位时调用。
    /// </summary>
    private void RebuildChildren(
        Panel panel,
        IReadOnlyList<Element> oldKids,
        IReadOnlyList<Element> newKids)
    {
        for (var i = panel.Children.Count - 1; i >= 0; i--)
        {
            var child = panel.Children[i];
            UnmountNative(child, i < oldKids.Count ? oldKids[i] : EmptyElement.Instance);
            panel.Children.RemoveAt(i);
        }

        foreach (var kid in newKids)
        {
            panel.Children.Add(Build(kid));
        }
    }

    /// <summary>
    /// 卸载整棵子树：解绑控件事件，并让子树里每个子组件都进入 unmounted。
    /// </summary>
    /// <remarks>
    /// 只解绑顶层控件是不够的：容器里的 <c>ComponentElement</c> 对应的
    /// <see cref="ComponentNode"/> 会一直留在注册表里、IsMounted 仍为 true，
    /// 于是这些已经被移出视觉树的组件还会响应状态更新、继续 patch 一棵游离的树。
    /// </remarks>
    private static readonly IReadOnlyList<(UIElement Native, Element? Element)> EmptySlots =
        Array.Empty<(UIElement, Element?)>();

    private void UnmountTree(UIElement native, Element? element)
    {
        if (native is Border wrapper && _componentNodes.TryGetValue(wrapper, out var node))
        {
            // UnmountNode 会把 node 从注册表摘掉，先留住它当前渲染的 element。
            var child = node.CurrentElement;
            UnmountNode(native, element ?? EmptyElement.Instance);
            if (wrapper.Child is UIElement componentChild)
            {
                UnmountTree(componentChild, child);
            }

            return;
        }

        UnmountNode(native, element ?? EmptyElement.Instance);

        if (element is null)
        {
            return;
        }

        var handler = FindHandler(element);

        if (native is Panel panel && handler?.ChildrenOf(element) is { } kids)
        {
            var list = NonNull(kids);
            var count = Math.Min(panel.Children.Count, list.Count);
            for (var i = 0; i < count; i++)
            {
                UnmountTree(panel.Children[i], list[i]);
            }

            return;
        }

        // 「这个容器的子内容放在哪」只有一个答案：见 SingleChildAccessor 的类注释。
        // 早先这里写的是只有 ContentControl / Border 两级的 switch，漏了登记表那一
        // 级——于是从登记表接入的容器（Viewbox / ParallaxView / SettingsExpander /
        // Popup / SplitView）在丢弃整棵子树时，槽里的子树一个都不回收。
        var singleChild = handler?.SingleChildOf(element);
        if (singleChild is not null
            && SingleChildAccessor.TryGetSlot(native, out var slotGetter, out _)
            && slotGetter() is { } slotContent)
        {
            UnmountTree(slotContent, singleChild);
        }

        // 多出来的槽（SplitView 的 Pane 等）：不在主槽上、也不走 patch 那条通用路径，
        // 但同属这棵子树 —— 丢弃时必须一起递归，否则里面的组件照样留在注册表里。
        // handler 一并给出了 native↔element 的配对，所以这里能继续往下走。
        foreach (var (extraNative, extraElement) in handler?.ExtraSlotsOf(native) ?? EmptySlots)
        {
            UnmountTree(extraNative, extraElement ?? EmptyElement.Instance);
        }
    }

    private static IElementHandler? FindHandler(Element element) =>
        ElementHandlerRegistry.TryGet(element.GetType(), out var handler) ? handler : null;

    /// <summary>
    /// 卸载一棵原生子树（<b>递归</b>）：解绑事件、跑组件 cleanup、摘掉组件节点。
    /// 这是"丢弃一棵树"的<b>唯一入口</b>。
    /// </summary>
    /// <remarks>
    /// 早期版本这里只处理根节点（现在的 <see cref="UnmountNode"/>），
    /// 而递归版 <see cref="UnmountTree"/> 虽然早就写好却<b>没有任何调用方</b>，
    /// 于是每次替换子树，子树里的控件全部留在协调器的事件表里、
    /// 嵌套组件的 <c>ComponentNode</c> 也永不回收——
    /// 表现就是"反复切页内存一直涨"（Frame 换页、列表换项、组件换分支都会命中）。
    /// 现在对外只暴露这一层，调用方不用再区分卸载深度。
    /// </remarks>
    internal void UnmountNative(UIElement native, Element element) => UnmountTree(native, element);

    /// <summary>只卸载<b>这一个</b>节点（不递归）：由 <see cref="UnmountTree"/> 逐层调用。</summary>
    private void UnmountNode(UIElement native, Element element)
    {
        // 命令式 ref 的卸载侧：见那个方法上的说明。放在最前面、两个分支之前，
        // 是因为组件那条路会直接 return，ref 槽不能因为它就被漏掉。
        CleanupRefOnUnmount(native, element);

        // 引用边与延迟的 LabeledBy 同一条规矩：必须在两个分支之前收，组件那条路
        // 也会 return。官方把这两件事挂在 DetachReactorState / 控件回池上
        // （Core/Reconciler.cs:916 与 :1277），我们没有那两个入口，这里是等价收口点。
        if (native is FrameworkElement leaving)
        {
            TeardownReferenceEdges(leaving);
            PendingLabels.Remove(leaving);
        }

        if (native is Border wrapper && _componentNodes.TryGetValue(wrapper, out var node))
        {
            node.IsMounted = false;
            node.Context.RunCleanups();
            _componentNodes.Remove(wrapper);
            return;
        }

        // 挂在它身上的浮出层：内容是一棵子树，但<b>不在</b>可视树里
        // （不在 Content / Children 上），下面的递归走不进去 —— 必须在这里收。
        ContentFlyouts.Retire(this, native.ContextFlyout);

        // 提示气泡同形：挂在 ToolTipService.ToolTip 附加属性上，也不在可视树里。
        ToolTips.Retire(this, native);

        FindHandler(element)?.Unmount(this, native);
    }

    // ── 事件重绑（由 handler 调用） ──────────────────────────────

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

        // 闭包里先问一句"这一发的作者是谁"。
        //
        // 挂载期写进去的值同样会抛 TextChanged，而那一发的作者是我们、不是用户：
        // `Localization.ApplyUid` 排在 handler 订阅之后（`Build` 的次序见第 15 节），
        // 它给 `x:Uid` 套进去的 resw 值会把 `OnChanged` 凭空叫一次。
        // 两条判据**互补**，不是冗余：
        //   · `PropWriter.IsMounting` —— 事件同步抛时，`Build` 还在栈上；
        //   · `!IsLoaded` —— 延后到控件进树**之前**才抛的那一发，靠这条兜住。
        //
        // 已知边界（不假装能拦）：两者都假——即延后到 `Loaded` **之后**才抛——时
        // 拦不住，那一发与真实键入无从区分。按一贯原则：宁可多回调一次，
        // 也不为了追它去吞真实输入。
        TextChangedEventHandler handler = (s, _) =>
        {
            if (PropWriter.IsMounting || !textBox.IsLoaded)
            {
                ReactorLog.Gate(
                    $"TextBox{CtlId.Tag(textBox)} 挂载期回执" +
                    $"（IsMounting={PropWriter.IsMounting}，IsLoaded={textBox.IsLoaded}），不算用户输入");
                return;
            }

            onChanged(textBox.Text);
        };

        textBox.TextChanged += handler;
        _textChanged[textBox] = handler;
    }

    /// <summary>
    /// 绑定 TextBox 选区回调（对齐官方 <c>TextBoxElement.OnSelectionChanged</c>，签名
    /// <c>Action&lt;string,int,int&gt;</c> = 选中文本 / 起点 / 长度）。
    /// 闸门与 <see cref="RebindTextChanged"/> 同：挂载期与未进树那一发不算用户操作；
    /// 外加渲染路径程序化 <see cref="ApplySelection"/> 时同步抛的那一发也吞掉。
    /// </summary>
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

    /// <summary>
    /// 受控写回选区（对齐官方 <c>SelectionStart</c> / <c>SelectionLength</c>）。
    /// 只在给了值、且与控件当前值<b>不同</b>时才 <c>Select()</c>——同值就跳过，
    /// 避免每帧把光标抢回去（官方 CommandingDemo 注释里那个 caret-reset 坑）。
    /// 程序化 Select 同步抛的 SelectionChanged 由 <see cref="_suppressSelectionEvents"/> 吞掉。
    /// </summary>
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

    // ════════════════════════════════════════════════════════
    //  NavigationHost 基础设施（移植自官方 Reconciler 同名成员）
    // ════════════════════════════════════════════════════════

    /// <summary>正在渲染的组件节点（挂载期可读）。供 <c>NavigationHostLifecycle</c> 捕获重渲染入口。</summary>
    internal ComponentNode? RenderingNode => _renderingNode;

    /// <summary>
    /// 一个已挂载 NavigationHost 的 per-instance 状态（对齐官方
    /// <c>Reconciler.NavigationHostNode</c>，字段同名同义）。
    /// </summary>
    internal sealed class NavigationHostNode
    {
        /// <summary>擦掉泛型的导航句柄（内部实现 <see cref="INavigationHandle"/>）。</summary>
        public INavigationHandle Handle { get; set; } = null!;

        /// <summary>上次渲染进界面的路由。</summary>
        public object LastRenderedRoute { get; set; } = null!;

        /// <summary>当前路由经 routeMap 得到的元素。</summary>
        public Element? CurrentChildElement { get; set; }

        /// <summary>当前路由挂载出来的原生控件。</summary>
        public UIElement? CurrentChildControl { get; set; }

        /// <summary>路由 → 页面元素（已擦掉泛型）。</summary>
        public Func<object, Element> RouteMap { get; set; } = null!;

        /// <summary>路由变更时戳重渲染用的委托（拥有本宿主的组件的入口，见 Mount 的适配说明）。</summary>
        public Action? RequestRerender { get; set; }

        /// <summary>挂在 <see cref="INavigationHandle.RouteChanged"/> 上的委托，卸载时要摘。</summary>
        public Action? RouteChangedHandler { get; set; }

        /// <summary>生命周期守卫在栈变更前记下的导航模式。</summary>
        public NavigationMode? PendingNavigationMode { get; set; }

        /// <summary>生命周期守卫在栈变更前记下的来源路由。</summary>
        public object? PendingPreviousRoute { get; set; }

        /// <summary>宿主级默认过渡。</summary>
        public NavigationTransition HostTransition { get; set; } = NavigationTransition.Default;

        /// <summary>是否正在播过渡动画。</summary>
        public bool TransitionInProgress { get; set; }

        /// <summary>宿主级缓存模式。</summary>
        public NavigationCacheMode CacheMode { get; set; } = NavigationCacheMode.Disabled;

        /// <summary>页面缓存（CacheMode 为 Disabled 时为 null）。</summary>
        public NavigationCache? Cache { get; set; }
    }

    /// <summary>
    /// 拆掉一个 NavigationHost 的 per-instance 状态（对齐官方
    /// <c>Reconciler.CleanupNavigationHostNode</c>）：摘路由订阅、detach 句柄、
    /// 清缓存、卸载当前子控件。未登记的控件是 no-op。
    /// </summary>
    internal void CleanupNavigationHostNode(UIElement control)
    {
        if (!_navigationHostNodes.TryGetValue(control, out var navNode))
        {
            return;
        }

        if (navNode.RouteChangedHandler is not null)
        {
            navNode.Handle.RouteChanged -= navNode.RouteChangedHandler;
        }

        navNode.Handle.Detach();
        navNode.Cache?.Clear();
        if (navNode.CurrentChildControl is not null)
        {
            UnmountNative(navNode.CurrentChildControl, navNode.CurrentChildElement ?? EmptyElement.Instance);
        }

        _navigationHostNodes.Remove(control);
    }

    // ── 供 NavigationHostLifecycle 使用的子控件原语 ─────────
    // 官方这里是 Mount(element, requestRerender) / UnmountChild(control) /
    // UpdateChild(oldEl, newEl, control, requestRerender)；本框架的 Build/Patch
    // 自己管组件重渲染接线，且卸载必须带元素才能递归（见 UnmountTree），
    // 故签名按本框架原语适配，语义与官方一一对应。

    /// <summary>挂载一个页面元素（对应官方 <c>Mount(element, requestRerender)</c>）。</summary>
    internal UIElement MountChild(Element element) => Build(element);

    /// <summary>卸载一个页面控件（对应官方 <c>UnmountChild(control)</c>；本框架需带元素才能递归卸载）。</summary>
    internal void UnmountChildControl(UIElement control, Element? element) =>
        UnmountNative(control, element ?? EmptyElement.Instance);

    /// <summary>
    /// 就地更新一个页面控件（对应官方 <c>UpdateChild</c>）。同类型就地 patch 返回 null；
    /// 类型变了则卸载旧的、构建新的，把新控件交还调用方换进容器。
    /// </summary>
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

    // ── 导航生命周期 hook 遍历（移植自官方 Reconciler 同名成员） ──

    /// <summary>收集 <paramref name="root"/> 组件子树里全部导航生命周期 hook。</summary>
    internal List<NavigationLifecycleHookState> CollectLifecycleHooks(UIElement? root)
    {
        var hooks = new List<NavigationLifecycleHookState>();
        CollectLifecycleHooksRecursive(root, hooks);
        return hooks;
    }

    private void CollectLifecycleHooksRecursive(UIElement? control, List<NavigationLifecycleHookState> hooks)
    {
        if (control is null)
        {
            return;
        }

        // 组件节点只挂在 Border 锚点上（见 BuildComponent），所以先认 Border 再查表。
        if (control is Border wrapper && _componentNodes.TryGetValue(wrapper, out var node))
        {
            // 读 node.Context 而不是 node.Instance.Context：类组件那两者是同一个对象
            // （BuildComponent 把 component.Context 存进节点），但内联函数组件没有实例——
            // 用 Instance 会在 RenderEachTime / Memo 这类节点上 NullReferenceException。
            var hook = node.Context.GetNavigationLifecycleHook();
            if (hook is not null)
            {
                hooks.Add(hook);
            }
        }

        ForEachReactorChildControl(control, child =>
        {
            CollectLifecycleHooksRecursive(child, hooks);
            return true;
        });
    }

    /// <summary>
    /// 导航完成后的回调：先新页 <c>onNavigatedTo</c>，再旧页 <c>onNavigatedFrom</c>
    /// （旧页 hook 在切换前已收集好）。
    /// </summary>
    internal void InvokePostNavigationLifecycle(
        UIElement? newChildControl,
        List<NavigationLifecycleHookState>? oldHooks,
        object currentRoute, object? previousRoute, NavigationMode mode)
    {
        var newHooks = CollectLifecycleHooks(newChildControl);
        var navigatedToCtx = new NavigatedToContext(currentRoute, previousRoute, mode);
        foreach (var hook in newHooks)
        {
            hook.OnNavigatedTo?.Invoke(navigatedToCtx);
        }

        if (oldHooks is not null)
        {
            var navigatedFromCtx = new NavigatedFromContext(previousRoute!, currentRoute, mode);
            foreach (var hook in oldHooks)
            {
                hook.OnNavigatedFrom?.Invoke(navigatedFromCtx);
            }
        }
    }

    /// <summary>
    /// 在新页子树里调用 <c>onNavigatingTo</c>（目的地侧守卫）。任一回调 Cancel 即返回 false。
    /// </summary>
    internal bool InvokeNavigatingTo(
        UIElement? newChildControl,
        object currentRoute, object? previousRoute, NavigationMode mode)
    {
        var hooks = CollectLifecycleHooks(newChildControl);
        var ctx = new NavigatingToContext(currentRoute, previousRoute, mode);
        foreach (var hook in hooks)
        {
            hook.OnNavigatingTo?.Invoke(ctx);
            if (ctx.IsCancelled)
            {
                NavigationDiagnostics.OnNavigationCancelled(
                    previousRoute ?? currentRoute, currentRoute, mode, "destination guard");
                return false;
            }
        }

        return true;
    }

    /// <summary>在子树里调用 <c>onNavigatingFrom</c>；任一回调 Cancel 即停止向下。</summary>
    internal void InvokeNavigatingFrom(UIElement? root, NavigatingFromContext ctx)
    {
        if (root is null)
        {
            return;
        }

        if (root is Border wrapper && _componentNodes.TryGetValue(wrapper, out var node))
        {
            var hook = node.Context.GetNavigationLifecycleHook();
            hook?.OnNavigatingFrom?.Invoke(ctx);
            if (ctx.IsCancelled)
            {
                return;
            }
        }

        ForEachReactorChildControl(root, child =>
        {
            InvokeNavigatingFrom(child, ctx);
            return !ctx.IsCancelled;
        });
    }

    /// <summary>
    /// 遍历一个原生控件的 Reactor 子控件（对齐官方 <c>ForEachReactorChildControl</c>，
    /// 按本框架的容器形状收敛）：Panel 的 Children、Border / ContentControl /
    /// ScrollViewer 的唯一子内容，以及登记进 <see cref="SingleChildAccessor"/> 的第三方容器。
    /// </summary>
    private static void ForEachReactorChildControl(UIElement control, Func<UIElement, bool> visit)
    {
        if (control is Panel panel)
        {
            foreach (var child in panel.Children)
            {
                if (!visit(child))
                {
                    return;
                }
            }
        }
        else if (control is Border border && border.Child is UIElement borderChild)
        {
            visit(borderChild);
        }
        else if (control is ContentControl content && content.Content is UIElement contentChild)
        {
            visit(contentChild);
        }
        else if (control is ScrollViewer scroller && scroller.Content is UIElement scrollerChild)
        {
            visit(scrollerChild);
        }
        else if (SingleChildAccessor.TryGetSlot(control, out var getter, out _) && getter() is UIElement slot)
        {
            visit(slot);
        }
    }

    // ── 修饰符 ──────────────────────────────────────────────────

    /// <summary>把挂载好的控件写进 <see cref="ElementModifiers.Ref"/> 指向的 ref 槽。</summary>
    /// <remarks>
    /// 【出处】照官方 <c>src/Reactor/Core/Reconciler.cs:4615-4629</c>。三条判据都是它的：
    /// <list type="bullet">
    /// <item><description>mount <b>和</b> update 都写。一个字段写而已，代价可以忽略，
    /// 换来的是控件从元素池里被回收再用时 ref 不会留在旧值上。</description></item>
    /// <item><description>换绑或摘掉时先把旧槽清成 null（官方叫 CR-001）——
    /// 不然它继续指着这个已经不代表它的控件，<c>FocusManager.Focus</c>
    /// 就会把焦点打到别人身上。</description></item>
    /// <item><description>写了之后 assert 一次类型：泛型 <c>ElementRef&lt;T&gt;</c>
    /// 把期望类型记在内层的 <c>ExpectedType</c> 上，绑错就在 DEBUG 里响。</description></item>
    /// </list>
    /// 通知的批处理不在这里，在 <c>Build</c> / <c>Patch</c> 的首尾
    /// （<c>V1Protocol.ReferenceDirtySet</c>，摘自官方 Core/V1Protocol/ReferenceEdge.cs）。
    /// </remarks>
    private static void ApplyElementRef(UIElement native, ElementModifiers? oldM, ElementModifiers? m)
    {
        if (native is not FrameworkElement fe)
        {
            return;
        }

        var oldRef = oldM?.Ref;
        var newRef = m?.Ref;
        if (oldRef is not null && !ReferenceEquals(oldRef, newRef))
            oldRef.SetCurrent(null);
        if (newRef is not null)
        {
            newRef.SetCurrent(fe);
            AssertTypedRefMatch(newRef, fe);
        }
    }

    /// <summary>
    /// 卸载节点时把它占用的 ref 槽清空——<b>但只在槽当前确实指着这个控件时</b>。
    /// </summary>
    /// <remarks>
    /// 【出处】官方 <c>src/Reactor/Core/Reconciler.cs:2496-2505</c>
    /// （<c>CleanupReferenceStateForUnmount</c>）。那条"只在还指着它时才清"的判据不是保险，
    /// 是必需的：update 换掉控件时，<see cref="ApplyElementRef"/> 已经把 ref 指到新控件，
    /// 之后调用方才把旧控件卸载掉——无条件清就会把刚接好的新 ref 一起清成 null，
    /// <c>FocusManager.Focus</c> 随之失灵。
    /// <para>
    /// 【与官方的一处差异】官方比的是 <c>IsSameNativeElement(current, control)</c>，
    /// 那个辅助函数要处理"两个托管包装指向同一个原生元素"（WinUI 3 的
    /// <c>ReactorAttached.StateProperty</c> 那条路）。UWP 的投影对同一个原生对象
    /// 返回同一个托管包装，所以 <c>ReferenceEquals</c> 就够了；
    /// 真机验证（在 VS 里跑 Gallery 的 ElementRefsPage）如果打出 DEBUG 断言，
    /// 说明这条假设不成立，得把官方的辅助函数也搬过来。
    /// </para>
    /// </remarks>
    private static void CleanupRefOnUnmount(UIElement native, Element? element)
    {
        if (element?.Modifiers?.Ref is not { } producerRef) return;
        if (producerRef.Current is { } current && ReferenceEquals(current, native))
            producerRef.SetCurrent(null);
    }

    /// <summary>typed ref 的 DEBUG 断言（官方 Core/Reconciler.cs:4753-4768 原样，平台命名空间除外）。</summary>
    private static void AssertTypedRefMatch(Microsoft.UI.Reactor.Input.ElementRef r, FrameworkElement fe)
    {
        // Spec 033 §3 — typed refs (ElementRef<T>) record their expected concrete
        // type on the inner untyped ref. When a typed ref is bound to an element
        // that is not assignable to T, fail loudly under DEBUG so the bug is caught
        // during dev-loop. RELEASE builds keep the silent-null behavior of the
        // typed wrapper's `Current` property — no perf cost on the hot path.
        var expected = r.ExpectedType;
        if (expected is null) return;
        if (!expected.IsInstanceOfType(fe))
        {
            global::System.Diagnostics.Debug.Fail(
                $"ElementRef<{expected.Name}> attached to a {fe.GetType().Name}. " +
                "Use ElementRef<" + fe.GetType().Name + "> or untyped ElementRef.");
        }
    }

    // ── 引用边一族（spec 057：LabeledByRef / DescribedBy / FlowsTo / FlowsFrom）──

    /// <summary>
    /// 引用边修饰符一族的载体。官方把它挂在 <c>ReactorState.ReferenceEdges</c> 上
    /// （<c>Core/Reconciler.cs:555</c>），我们没有那份 per-element 状态，改用
    /// <see cref="WeakTable"/>，键是控件本身。
    /// </summary>
    /// <remarks>
    /// 【为什么这不算 pin 住控件】<see cref="WeakTable"/> 包的是
    /// <c>ConditionalWeakTable</c>。值里那些 <c>target =&gt; apply(ctrl, target)</c>
    /// 的闭包反向指着键——这是官方设计里就有的形状（它存的就是同一个持有控件闭包的包），
    /// CWT 不因此把控件钉住：控件不可达时整条条目一起消失。
    /// </remarks>
    private static readonly WeakTable<FrameworkElement, ReferenceEdgeBag> ReferenceEdgeBags = new();

    /// <summary>还没解析成功的 <c>LabeledBy</c>（AutomationId 那一族的<b>延迟请求</b>）。</summary>
    /// <remarks>
    /// 【出处】官方 <c>ReactorState.PendingLabeledBy</c>（<c>Core/Reconciler.cs:506-517</c>，
    /// issue #986 那段注释是原文依据）：mount 时元素还不在可视树里（<c>XamlRoot</c> 为 null），
    /// 解析只能等 <c>Loaded</c>；而那个一次性处理器活得比创建它这一轮渲染长，等到时这条修饰符
    /// 可能已经被撤掉或改指别的 id，盲写就会顶掉"撤销臂"、把过期标签永远钉在控件上。
    /// 所以处理器进来先跟这个槽比一次，不一致就空转。
    /// 官方在五处清这个槽：解析成功、撤销、控件回池（<c>:1277</c>）、
    /// <c>ClearCurrentEventHandlers</c>（<c>:888</c>）、<c>DetachReactorState</c>（<c>:916</c>）。
    /// 我们没有控件池，也没有后两个入口——对应的收口点是 <see cref="UnmountNode"/>，见那里。
    /// </remarks>
    private static readonly WeakTable<FrameworkElement, string> PendingLabels = new();

    /// <summary>
    /// 四个 <c>*Ref</c> 槽 → 控件上的关系属性。
    /// </summary>
    /// <remarks>
    /// 【出处】官方 <c>ApplyModifierReferenceEdges</c>（<c>Core/Reconciler.cs:4633-4661</c>）。
    /// 官方那一段还带 XYFocus 四条与 ToolTipPlacementTarget 一条；那五个槽
    /// （<c>ElementModifiers.XYFocusUpRef</c> 等）我们还没有，属同一族的下一批。
    /// <c>ReferenceSlots</c> 里的槽号按官方原样留着（<c>200_010</c>–<c>200_020</c>），
    /// 补的时候不用改号。
    /// </remarks>
    private static void ApplyModifierReferenceEdges(
        UIElement native,
        ElementModifiers? oldM,
        ElementModifiers? m)
    {
        if (native is not FrameworkElement fe)
        {
            return;
        }

        WireModifierScalarReference(
            fe,
            ReferenceSlots.ModifierRef_LabeledBy,
            m?.LabeledByRef,
            oldM?.LabeledByRef,
            static (c, target) => AutomationProperties.SetLabeledBy(c, target));

        WireModifierReferenceList(
            fe,
            ReferenceSlots.ModifierRef_DescribedBy,
            m?.DescribedByRefs,
            oldM?.DescribedByRefs,
            static c => AutomationProperties.GetDescribedBy(c));

        WireModifierReferenceList(
            fe,
            ReferenceSlots.ModifierRef_FlowsTo,
            m?.FlowsToRefs,
            oldM?.FlowsToRefs,
            static c => AutomationProperties.GetFlowsTo(c));

        WireModifierReferenceList(
            fe,
            ReferenceSlots.ModifierRef_FlowsFrom,
            m?.FlowsFromRefs,
            oldM?.FlowsFromRefs,
            static c => AutomationProperties.GetFlowsFrom(c));
    }

    /// <summary>
    /// <c>LabeledBy</c> 的字符串臂：按 <c>AutomationId</c> 在可视树里找目标，
    /// 找不到就延迟到 <c>Loaded</c>。官方 <c>Core/Reconciler.cs:4853-4900</c> 逐段照搬。
    /// </summary>
    private static void ApplyLabeledBy(UIElement native, ElementModifiers? oldM, ElementModifiers? m)
    {
        if (native is not FrameworkElement fe)
        {
            return;
        }

        var label = m?.LabeledBy;
        var oldLabel = oldM?.LabeledBy;

        if (label is not null && label != oldLabel)
        {
            var target = FindByAutomationId(fe, label);
            if (target is not null)
            {
                // 同步就解析成了——把上一轮停在这里的延迟请求作废，
                // 否则那个还挂着的 Loaded 处理器会回头覆盖这一笔。
                // 官方这里用 TryGet 而不是 GetOrCreate（:4860-4864）：没有状态就等于
                // 没停过处理器，而这是常见路径，不该为它给每个元素分配一个槽。
                if (PendingLabels.TryGetValue(fe, out _))
                {
                    PendingLabels.Remove(fe);
                }

                AutomationProperties.SetLabeledBy(fe, target);
            }
            else
            {
                // 还没进可视树：先发布请求，再挂处理器，处理器自己核对。顺序不能反。
                var labelId = label;
                PendingLabels.Set(fe, labelId);
                void OnLoaded(object sender, RoutedEventArgs _)
                {
                    fe.Loaded -= OnLoaded;
                    if (!PendingLabels.TryGetValue(fe, out var pending) || pending != labelId)
                    {
                        return;
                    }

                    PendingLabels.Remove(fe);
                    var deferred = FindByAutomationId(fe, labelId);
                    if (deferred is not null)
                    {
                        AutomationProperties.SetLabeledBy(fe, deferred);
                    }
                }

                fe.Loaded += OnLoaded;
            }
        }
        else if (label is null && oldLabel is not null)
        {
            // 撤销之前先把还停着的延迟请求取消，不然它会在控件加载那一刻
            // 把刚撤掉的标签又写回来（官方 :4893-4899 同一条）。
            PendingLabels.Remove(fe);
            fe.ClearValue(AutomationProperties.LabeledByProperty);
        }
    }

    /// <summary>从控件所在 <c>XamlRoot</c> 往下找第一个 AutomationId 匹配的元素。</summary>
    private static UIElement? FindByAutomationId(FrameworkElement element, string automationId)
    {
        var root = element.XamlRoot?.Content;
        if (root is null)
        {
            return null;
        }

        return WalkForAutomationId(root, automationId);
    }

    private static UIElement? WalkForAutomationId(DependencyObject node, string automationId)
    {
        if (node is UIElement uie && AutomationProperties.GetAutomationId(uie) == automationId)
        {
            return uie;
        }

        int count = VisualTreeHelper.GetChildrenCount(node);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            var found = WalkForAutomationId(child, automationId);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>单值引用边的入口（官方 <c>Core/Reconciler.cs:4704-4713</c>）：两边都空才不管。</summary>
    private static void WireModifierScalarReference(
        FrameworkElement fe,
        int slot,
        Microsoft.UI.Reactor.Input.ElementRef? current,
        Microsoft.UI.Reactor.Input.ElementRef? old,
        Action<FrameworkElement, FrameworkElement?> apply)
    {
        if (current is not null || old is not null)
        {
            WireReferenceEdge(fe, slot, current, apply);
        }
    }

    /// <summary>
    /// 列表引用边的入口（官方 <c>Core/Reconciler.cs:4715-4749</c>）。
    /// 目标是"往属性里那个列表重算一遍"，因为 UWP 这三个附加属性存的是
    /// <c>IList&lt;DependencyObject&gt;</c>（本机 SDK 元数据 + 编译探针，
    /// 见 <c>Core/V1Protocol/ReferenceEdge.cs</c> 头部），改内容不发属性变化通知。
    /// </summary>
    private static void WireModifierReferenceList(
        FrameworkElement fe,
        int slot,
        IReadOnlyList<Microsoft.UI.Reactor.Input.ElementRef>? current,
        IReadOnlyList<Microsoft.UI.Reactor.Input.ElementRef>? old,
        Func<FrameworkElement, IList<DependencyObject>> getDestination)
    {
        if (current is null && old is null)
        {
            return;
        }

        List<Microsoft.UI.Reactor.Input.ElementRef>? cells = null;
        if (current is not null)
        {
            cells = new(current.Count);
            foreach (var r in current)
            {
                if (r is not null)
                {
                    cells.Add(r);
                }
            }
        }

        WireReferenceListEdge(
            fe,
            slot,
            cells,
            ctrl =>
            {
                var dst = getDestination(ctrl);
                dst.Clear();
                if (cells is null)
                {
                    return;
                }

                foreach (var cell in cells)
                {
                    if (cell.Current is FrameworkElement target)
                    {
                        dst.Add(target);
                    }
                }
            },
            clearTarget: ctrl => getDestination(ctrl).Clear());
    }

    private static ReferenceEdge GetOrCreateReferenceEdge(FrameworkElement ctrl, int slot)
    {
        var bag = GetOrCreateEdgeBag(ctrl);
        if (!bag.Edges.TryGetValue(slot, out var edge))
        {
            edge = new ReferenceEdge();
            bag.Edges[slot] = edge;
        }

        return edge;
    }

    private static ReferenceListEdge GetOrCreateReferenceListEdge(FrameworkElement ctrl, int slot)
    {
        var bag = GetOrCreateEdgeBag(ctrl);
        if (!bag.ListEdges.TryGetValue(slot, out var edge))
        {
            edge = new ReferenceListEdge();
            bag.ListEdges[slot] = edge;
        }

        return edge;
    }

    /// <summary>官方 <c>state.ReferenceEdges ??= new()</c> 的那一步，换成 WeakTable 载体。</summary>
    private static ReferenceEdgeBag GetOrCreateEdgeBag(FrameworkElement ctrl)
    {
        if (ReferenceEdgeBags.TryGetValue(ctrl, out var bag))
        {
            return bag;
        }

        bag = new ReferenceEdgeBag();
        ReferenceEdgeBags.Set(ctrl, bag);
        return bag;
    }

    /// <summary>
    /// 订阅一个 ref 槽，把它的 <c>CurrentChanged</c> 直接写成目标属性
    /// （官方 <c>Core/Reconciler.cs:1443-1470</c>，四条判据一条没动）。
    /// </summary>
    internal static void WireReferenceEdge(
        FrameworkElement ctrl,
        int slot,
        Microsoft.UI.Reactor.Input.ElementRef? cell,
        Action<FrameworkElement, FrameworkElement?> apply)
    {
        var edge = GetOrCreateReferenceEdge(ctrl, slot);
        edge.Apply = apply; // 留着，卸载时要把目标属性清掉（CR-002）
        if (cell is null)
        {
            if (edge.Cell is not null)
            {
                edge.Cell.CurrentChanged -= edge.Handler;
                edge.Cell = null;
                edge.Handler = null;
            }

            apply(ctrl, null);
            return;
        }

        if (ReferenceEquals(edge.Cell, cell))
        {
            return;
        }

        if (edge.Cell is not null)
        {
            edge.Cell.CurrentChanged -= edge.Handler;
        }

        edge.Cell = cell;
        edge.Handler = target => apply(ctrl, target);
        cell.CurrentChanged += edge.Handler;
        apply(ctrl, cell.Current);
    }

    /// <summary>
    /// 订阅一组 ref 槽（官方 <c>Core/Reconciler.cs:1474-1512</c>）。
    /// 处理器只建一次（<c>edge.Handler ??=</c>），换的是订阅集合本身；
    /// 去重按引用相等，重复的 ref 不会让目标列表里出现两行。
    /// </summary>
    internal static void WireReferenceListEdge(
        FrameworkElement ctrl,
        int slot,
        IReadOnlyList<Microsoft.UI.Reactor.Input.ElementRef>? cells,
        Action<FrameworkElement> recompute,
        Action<FrameworkElement>? clearTarget = null)
    {
        var edge = GetOrCreateReferenceListEdge(ctrl, slot);
        edge.Recompute = recompute;
        edge.Clear = clearTarget; // 留着，卸载时要把目标列表清空（CR-002）
        edge.Handler ??= _ => edge.Recompute?.Invoke(ctrl);

        var next = new List<Microsoft.UI.Reactor.Input.ElementRef>();
        if (cells is not null)
        {
            foreach (var cell in cells)
            {
                if (cell is null)
                {
                    continue;
                }

                if (!next.Any(existing => ReferenceEquals(existing, cell)))
                {
                    next.Add(cell);
                }
            }
        }

        for (int i = edge.Cells.Count - 1; i >= 0; i--)
        {
            var existing = edge.Cells[i];
            if (next.Any(cell => ReferenceEquals(cell, existing)))
            {
                continue;
            }

            existing.CurrentChanged -= edge.Handler;
            edge.Cells.RemoveAt(i);
        }

        foreach (var cell in next)
        {
            if (edge.Cells.Any(existing => ReferenceEquals(existing, cell)))
            {
                continue;
            }

            edge.Cells.Add(cell);
            cell.CurrentChanged += edge.Handler;
        }

        recompute(ctrl);
    }

    /// <summary>
    /// 卸载／换主时切断所有引用边，并把它们写过的目标属性清掉
    /// （官方 <c>Core/Reconciler.cs:1514-1548</c>，spec 057 CR-002）。
    /// </summary>
    /// <remarks>
    /// 【为什么必须清】控件被宿主一直拿着时，只要那条边还订阅着，
    /// <c>DescribedBy</c> / <c>FlowsTo</c> 里就留着它上一世的关系项，
    /// 读屏会念出一个已经不代表任何东西的标签。退订与清属性必须一起做。
    /// </remarks>
    internal static void TeardownReferenceEdges(FrameworkElement ctrl)
    {
        if (!ReferenceEdgeBags.TryGetValue(ctrl, out var bag))
        {
            return;
        }

        foreach (var edge in bag.Edges.Values)
        {
            if (edge.Cell is not null)
            {
                edge.Cell.CurrentChanged -= edge.Handler;
            }

            edge.Apply?.Invoke(ctrl, null);
            edge.Cell = null;
            edge.Handler = null;
            edge.Apply = null;
        }

        foreach (var edge in bag.ListEdges.Values)
        {
            foreach (var cell in edge.Cells)
            {
                cell.CurrentChanged -= edge.Handler;
            }

            edge.Clear?.Invoke(ctrl);
            edge.Cells.Clear();
            edge.Handler = null;
            edge.Recompute = null;
            edge.Clear = null;
        }

        bag.Edges.Clear();
        bag.ListEdges.Clear();
        ReferenceEdgeBags.Remove(ctrl);
    }

    /// <param name="oldModifiers">
    /// 上一轮的修饰符（update 路径给 <c>old.Modifiers</c>，mount 路径给 null）。
    /// 只有 <see cref="ElementModifiers.Ref"/> 需要它——命令式 ref 的换绑必须先清旧槽
    /// （官方 Core/Reconciler.cs:4615-4629 同判据，它的参数顺序是 (fe, oldM, m)，
    /// 这里为了不动其余调用点把 native 留在第一位）。其余属性都不需要旧值：
    /// 见下面那段"没有上一轮可比对"的说明。
    /// </param>
    private void ApplyModifiers(UIElement native, ElementModifiers? modifiers, ElementModifiers? oldModifiers)
    {
        // 命令式 ref 槽位必须走在 null 早退之前：这一轮"没有任何修饰符了"
        // 恰恰是上一轮的 ref 该被清掉的时候，早退会让它继续指着这个已经不代表它的控件。
        ApplyElementRef(native, oldModifiers, modifiers);

        // 标题级别也必须走在 null 早退之前：官方在更新路径上是
        // ApplyModifiers(fe, oldModifiers, modifiers ?? new ElementModifiers(), ...)
        // （Core/Reconciler.Update.cs:267），"这一轮没有修饰符"被规范化成空包，
        // 好让每一条"该清了"的臂都能开火。我们早退的话，Level1 会留在控件上不掉。
        ApplyHeadingAndLandmark(native, oldModifiers, modifiers);

        // 引用边与 LabeledBy 的字符串臂同样必须走在 null 早退之前：这一轮把
        // .LabeledBy(...) / .DescribedBy(...) 整条撤掉，正是"退订 + 清属性"该开火的
        // 那一轮（官方靠 Reconciler.Update.cs:267 把 null 规范化成空包，我们靠早退之前多走两步）。
        ApplyModifierReferenceEdges(native, oldModifiers, modifiers);
        ApplyLabeledBy(native, oldModifiers, modifiers);

        if (modifiers is null || native is not FrameworkElement framework)
        {
            return;
        }

        // 官方 OneWay 的 diff-and-write。这里没有"上一轮 modifiers"可比对，
        // 所以走 SetLive 语义（与控件当前值比）——效果与拿旧元素 diff 完全相同：
        // 写同值不产生任何变化通知，也就不会触发重绘/重排。
        WriteIfChanged(() => framework.Margin, modifiers.Margin, value => framework.Margin = value);
        WriteIfChanged(() => framework.Width, modifiers.Width, value => framework.Width = value);
        WriteIfChanged(() => framework.Height, modifiers.Height, value => framework.Height = value);
        WriteIfChanged(
            () => framework.HorizontalAlignment,
            modifiers.HorizontalAlignment,
            value => framework.HorizontalAlignment = value);
        WriteIfChanged(
            () => framework.VerticalAlignment,
            modifiers.VerticalAlignment,
            value => framework.VerticalAlignment = value);
        WriteIfChanged(() => framework.MinWidth, modifiers.MinWidth, value => framework.MinWidth = value);
        WriteIfChanged(() => framework.MinHeight, modifiers.MinHeight, value => framework.MinHeight = value);
        WriteIfChanged(() => framework.MaxWidth, modifiers.MaxWidth, value => framework.MaxWidth = value);
        WriteIfChanged(() => framework.MaxHeight, modifiers.MaxHeight, value => framework.MaxHeight = value);
        WriteIfChanged(() => framework.Opacity, modifiers.Opacity, value => framework.Opacity = value);

        if (modifiers.IsVisible is { } isVisible)
        {
            var visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
            WriteIfChanged(() => framework.Visibility, visibility, value => framework.Visibility = value);
        }

        // 提示气泡有两条路：字符串直接写附加属性；内容型要建一棵<b>不在可视树里</b>
        // 的子树，交给 ToolTips 走协调器管（Build / Patch / 卸载，见那里的类注释）。
        ToolTips.Apply(this, native, modifiers);
        WriteRefIfChanged(
            () => AutomationProperties.GetAutomationId(native),
            modifiers.AutomationId,
            value => AutomationProperties.SetAutomationId(native, value));
        WriteRefIfChanged(
            () => AutomationProperties.GetName(native),
            modifiers.AutomationName,
            value => AutomationProperties.SetName(native, value));

        ApplyBackground(native, modifiers);
        ApplyBorder(native, modifiers);
        ApplyStyle(framework, modifiers);
        ApplyTextAppearance(native, modifiers);
        ApplyTitleBar(framework, modifiers);

        if (modifiers.RequestedTheme is { } theme)
        {
            WriteIfChanged(() => framework.RequestedTheme, theme, value => framework.RequestedTheme = value);
        }

        if (modifiers.FontSize is { } fontSize)
        {
            switch (native)
            {
                case Control control:
                    WriteIfChanged(() => control.FontSize, fontSize, value => control.FontSize = value);
                    break;
                case TextBlock text:
                    WriteIfChanged(() => text.FontSize, fontSize, value => text.FontSize = value);
                    break;
                case FontIcon icon:
                    // FontIcon 是 IconElement（既不是 Control 也不是 TextBlock），
                    // 但它有 FontSize：漏掉这一档时 .FontSize() 会被静默丢弃。
                    WriteIfChanged(() => icon.FontSize, fontSize, value => icon.FontSize = value);
                    break;
            }
        }

        if (modifiers.Foreground is { } foreground)
        {
            ApplyForeground(native, foreground);
        }
        else if (modifiers.ForegroundColor is { } foregroundColor)
        {
            // 颜色 → Brush：颜色不变就复用控件上已有的 Brush，绝不每帧 new。
            // 新实例赋进依赖属性 = 一次真实变化 = 一次重绘（大面积前景色尤其明显）。
            switch (native)
            {
                case Control control:
                    PropWriter.SetColorBrush(control, Control.ForegroundProperty, foregroundColor);
                    break;
                case TextBlock text:
                    PropWriter.SetColorBrush(text, TextBlock.ForegroundProperty, foregroundColor);
                    break;
            }
        }

        if (modifiers.IsEnabled is { } isEnabled && native is Control enabledControl)
        {
            WriteIfChanged(() => enabledControl.IsEnabled, isEnabled, value => enabledControl.IsEnabled = value);
        }

        if (modifiers.Padding is { } padding)
        {
            ApplyPadding(native, padding);
        }

        // 键盘可达性 / 无障碍 / 投影 / 控件级声音（TabIndex、KeyboardAccelerators、
        // KeyDown、ContextFlyout、AccessKey、AutomationProperties.*、Shadow、
        // 附加属性 ElementSoundMode）。单独一个类：它有需要 diff 的事件与集合状态。
        // AutomationProperties 那一族要把上一轮带进去——官方判"该不该 ClearValue"用的就是它
        // （Core/Reconciler.cs:4820-4850），只比现值的写法会把样式里的值抹掉。
        InputApplier.Apply(this, native, modifiers, oldModifiers);

        // 本地化放最后：XAML 编译器生成的 x:Uid 赋值也在初始化末尾，
        // 所以 resw 里的值会覆盖代码里写的同属性值——顺序得跟它一致。
        // 只在挂载时跑一次（资源不会在两次渲染之间变）。
        if (modifiers.Uid is { Length: > 0 } uid && PropWriter.IsMounting)
        {
            Localization.ApplyUid(native, uid);
        }

        // .Set(c => …)：用户的命令式逃生阀，放在<b>整个修饰符段的最后</b>——
        // 它是"框架写完剩下的都归我"的那个位置，反过来放前面就会被上面那些
        // WriteIfChanged 覆盖掉，逃生阀也就名不副实了。挂载与更新两条路都走到这里
        // （对齐官方 "Setters are applied at both mount and update (idempotent property sets)"）。
        //
        // 罩静默窗是这条的<b>语义本体</b>而不是优化：回调里写一条受控属性会同步发出控件
        // 事件，那发事件不是用户操作，放回去就会 setState → 重渲染 → 又写一遍（官方
        // Reconciler.cs:3114 同处理）。用户回调可能动任意一条受控属性，事前无从知道，
        // 所以要把这只控件在所有 guard 上的闸门一起罩上——开闸、跑回调、关闸这一整套
        // 收在 SetterApplier.ApplySilently 里，本文件只管"该在这儿把它们挂上去"。
        SetterApplier.ApplySilently(native, modifiers.Setters);
    }

    /// <summary>
    /// Padding 落在哪些原生类型上：<b>不是所有元素都有这个属性</b>。
    /// </summary>
    /// <remarks>
    /// UWP 里 <c>Padding</c> 不是 <see cref="FrameworkElement"/> 的属性，而是各自声明：
    /// <see cref="Control"/> / <see cref="TextBlock"/> / <see cref="Border"/> /
    /// <see cref="ContentPresenter"/> 有，面板里只有 <see cref="Grid"/>、
    /// <see cref="StackPanel"/>、<see cref="RelativePanel"/> 有（<see cref="Panel"/>
    /// 基类<b>没有</b>，<c>Canvas</c> / <c>Viewbox</c> 也没有）。
    /// 之前这里只写了 Control / TextBlock，于是 <c>HStack(...).Padding(20,16,20,0)</c>
    /// 这类"面板内边距"被静默丢弃——模板里面包屑栏的上/左内边距就是这么没的。
    /// 剩下的类型（Canvas 等）不是"写错了"而是"根本没有该属性"，按类型只报一次日志，
    /// 避免每帧刷屏也不至于无声无息。
    /// </remarks>
    private static void ApplyPadding(UIElement native, Thickness padding)
    {
        switch (native)
        {
            case Control control:
                WriteIfChanged(() => control.Padding, padding, value => control.Padding = value);
                break;
            case TextBlock text:
                WriteIfChanged(() => text.Padding, padding, value => text.Padding = value);
                break;
            case Border border:
                WriteIfChanged(() => border.Padding, padding, value => border.Padding = value);
                break;
            case ContentPresenter presenter:
                WriteIfChanged(() => presenter.Padding, padding, value => presenter.Padding = value);
                break;
            case StackPanel stack:
                WriteIfChanged(() => stack.Padding, padding, value => stack.Padding = value);
                break;
            case Grid grid:
                WriteIfChanged(() => grid.Padding, padding, value => grid.Padding = value);
                break;
            case RelativePanel relative:
                WriteIfChanged(() => relative.Padding, padding, value => relative.Padding = value);
                break;
            default:
                if (UnsupportedPaddingTypes.Add(native.GetType()))
                {
                    Hosting.ReactorApplication.Trace(
                        $"[reactor] 该类型没有 Padding 属性，.Padding() 被忽略: {native.GetType().FullName}");
                }

                break;
        }
    }

    /// <summary>值类型属性的 diff-and-write：与控件当前值相同就不写。</summary>
    private static void WriteIfChanged<T>(Func<T> read, T? value, Action<T> write)
        where T : struct
    {
        if (value is not { } typed)
        {
            return;
        }

        // 挂载期无条件写：控件刚 new 出来时读到的是依赖属性默认值（默认样式还没
        // 应用），"声明值 == 默认值"会被 diff 判成没变而跳过，随后样式值接管。
        if (!PropWriter.IsMounting && Equals(read(), typed))
        {
            return;
        }

        write(typed);
    }

    /// <summary>引用类型属性的 diff-and-write（按值比较：字符串等内容相等即视为未变）。</summary>
    private static void WriteRefIfChanged<T>(Func<T?> read, T? value, Action<T> write)
        where T : class
    {
        if (value is not { } typed)
        {
            return;
        }

        if (!PropWriter.IsMounting && Equals(read(), typed))
        {
            return;
        }

        write(typed);
    }

    // 标题级别与地标：照搬官方那两条臂（HeadingLevel 在 Core/Reconciler.cs:4512-4515，
    // LandmarkType 在同一段 accessibility 里，判据形状与 LiveSetting/PositionInSet 那批一致）。
    // 为什么不能用本文件常用的"与控件当前值比"：这条要判的是<b>该不该清</b>，
    // 只有拿上一轮 modifiers 才判得出来——照现值清会把样式或 XAML 里本来写好的级别抹掉
    // （官方把这种错叫 "clear a property it never had"，同 IsEnabled 那条 issue #986）。
    // 同值不重复写由内核兜着：PropertySystem.cpp:2653 先算
    // propertyChangedValue = (oldValue != args.m_value)，只有 true 才 NotifyPropertyChanged。
    private static void ApplyHeadingAndLandmark(
        UIElement native,
        ElementModifiers? oldModifiers,
        ElementModifiers? modifiers)
    {
        var level = modifiers?.HeadingLevel;
        if (level is { } headingLevel && headingLevel != oldModifiers?.HeadingLevel)
        {
            AutomationProperties.SetHeadingLevel(native, headingLevel);
        }
        else if (level is null && oldModifiers?.HeadingLevel is not null)
        {
            native.ClearValue(AutomationProperties.HeadingLevelProperty);
        }

        var landmark = modifiers?.AutomationLandmarkType;
        if (landmark is { } landmarkType && landmarkType != oldModifiers?.AutomationLandmarkType)
        {
            AutomationProperties.SetLandmarkType(native, landmarkType);
        }
        else if (landmark is null && oldModifiers?.AutomationLandmarkType is not null)
        {
            native.ClearValue(AutomationProperties.LandmarkTypeProperty);
        }
    }

    // 命名样式：XAML 的 Style="{StaticResource …}" 等价物。
    // 每次（含 update）都执行，所以条件切换样式在就地更新路径上也生效——
    // 官方 Reactor 走 OnMount，只在首次挂载时应用。
    private static void ApplyStyle(FrameworkElement framework, ElementModifiers modifiers)
    {
        if (modifiers.StyleKey is not { } key)
        {
            return;
        }

        if (StyleSheet.Resolve(key) is not { } style)
        {
            return;
        }

        // 引用比较即可：同一 Style 实例重复赋值会触发一次多余的样式重应用，
        // 在列表里表现为滚动时的闪烁。
        if (!ReferenceEquals(framework.Style, style))
        {
            framework.Style = style;
        }
    }

    // 自定义标题栏拖拽区：XAML 里由 Window.Current.SetTitleBar(...) 完成。
    // 重复设置是幂等的，所以不做引用比较。
    private static void ApplyTitleBar(FrameworkElement framework, ElementModifiers modifiers)
    {
        if (modifiers.IsTitleBar == true)
        {
            Window.Current?.SetTitleBar(framework);
        }
    }

    private static void ApplyTextAppearance(UIElement native, ElementModifiers modifiers)
    {
        if (modifiers.TextWrapping is { } wrapping)
        {
            switch (native)
            {
                case TextBlock textBlock:
                    WriteIfChanged(
                        () => textBlock.TextWrapping, wrapping, value => textBlock.TextWrapping = value);
                    break;
                case TextBox textBox:
                    WriteIfChanged(
                        () => textBox.TextWrapping, wrapping, value => textBox.TextWrapping = value);
                    break;
                case RichTextBlock richText:
                    WriteIfChanged(
                        () => richText.TextWrapping, wrapping, value => richText.TextWrapping = value);
                    break;
            }
        }

        if (modifiers.FontWeight is { } weight)
        {
            switch (native)
            {
                case TextBlock textBlock:
                    WriteIfChanged(
                        () => textBlock.FontWeight, weight, value => textBlock.FontWeight = value);
                    break;
                case Control control:
                    WriteIfChanged(
                        () => control.FontWeight, weight, value => control.FontWeight = value);
                    break;
            }
        }

        if (modifiers.TextAlignment is { } alignment)
        {
            switch (native)
            {
                case TextBlock textBlock:
                    WriteIfChanged(
                        () => textBlock.TextAlignment, alignment, value => textBlock.TextAlignment = value);
                    break;
                case TextBox textBox:
                    WriteIfChanged(
                        () => textBox.TextAlignment, alignment, value => textBox.TextAlignment = value);
                    break;
            }
        }

        if (modifiers.MaxLines is { } maxLines && native is TextBlock limited)
        {
            WriteIfChanged(() => limited.MaxLines, maxLines, value => limited.MaxLines = value);
        }

        // 截断只写在 TextBlock 上：这三个属性都长在 TextBlock / Control 而不是
        // UIElement，给别的控件写会静默无效——这里一律按类型分派，不写就什么都不做。
        if (modifiers.TextTrimming is { } trimming && native is TextBlock trimmed)
        {
            WriteIfChanged(
                () => trimmed.TextTrimming, trimming, value => trimmed.TextTrimming = value);
        }

        if (modifiers.IsColorFontEnabled is { } colorFont && native is TextBlock colored)
        {
            WriteIfChanged(
                () => colored.IsColorFontEnabled,
                colorFont,
                value => colored.IsColorFontEnabled = value);
        }

        if (modifiers.CharacterSpacing is { } spacing)
        {
            switch (native)
            {
                case TextBlock textBlock:
                    WriteIfChanged(
                        () => textBlock.CharacterSpacing,
                        spacing,
                        value => textBlock.CharacterSpacing = value);
                    break;
                case Control control:
                    WriteIfChanged(
                        () => control.CharacterSpacing,
                        spacing,
                        value => control.CharacterSpacing = value);
                    break;
            }
        }
    }

    /// <summary>Background 只有部分控件类型有该属性（Control / Panel / Border）。</summary>
    /// <remarks>
    /// Brush 是引用类型：内容一样但每次 <c>new</c> 都是新实例，无条件赋值 = 一次真实的
    /// 依赖属性变化 = 一次重绘。所以这里一律"内容不同才写"。
    /// </remarks>
    private static void ApplyBackground(UIElement native, ElementModifiers modifiers)
    {
        Brush? brush = modifiers.Background;
        if (brush is null && modifiers.BackgroundColor is { } color)
        {
            brush = new SolidColorBrush(color);
        }

        if (brush is null)
        {
            return;
        }

        switch (native)
        {
            case Control control:
                PropWriter.SetBrush(control, Control.BackgroundProperty, brush);
                break;
            case Panel panel:
                PropWriter.SetBrush(panel, Panel.BackgroundProperty, brush);
                break;
            case Border border:
                PropWriter.SetBrush(border, Border.BackgroundProperty, brush);
                break;
        }
    }

    private static void ApplyBorder(UIElement native, ElementModifiers modifiers)
    {
        if (modifiers.BorderBrush is { } borderBrush)
        {
            switch (native)
            {
                case Control control:
                    PropWriter.SetBrush(control, Control.BorderBrushProperty, borderBrush);
                    break;
                case Border border:
                    PropWriter.SetBrush(border, Border.BorderBrushProperty, borderBrush);
                    break;
            }
        }

        if (modifiers.BorderThickness is { } borderThickness)
        {
            switch (native)
            {
                case Control control:
                    WriteIfChanged(
                        () => control.BorderThickness,
                        borderThickness,
                        value => control.BorderThickness = value);
                    break;
                case Border border:
                    WriteIfChanged(
                        () => border.BorderThickness,
                        borderThickness,
                        value => border.BorderThickness = value);
                    break;
            }
        }

        // CornerRadius：官方源里同时点 Control / Border / Grid / StackPanel / RelativePanel 五类，
        // UWP/WinUI 2 只有 Control 与 Border 真有这个属性（Panel 系列没有），剩下三类是
        // 静默 no-op（调用点编得过，渲染看不出，行为层偏离已记入 official-parity.md）。
        if (modifiers.CornerRadius is { } cornerRadius)
        {
            switch (native)
            {
                case Control control:
                    WriteIfChanged(
                        () => control.CornerRadius,
                        cornerRadius,
                        value => control.CornerRadius = value);
                    break;
                case Border border:
                    WriteIfChanged(
                        () => border.CornerRadius,
                        cornerRadius,
                        value => border.CornerRadius = value);
                    break;
            }
        }
    }

    private static void ApplyForeground(UIElement native, Brush brush)
    {
        switch (native)
        {
            case Control control:
                PropWriter.SetBrush(control, Control.ForegroundProperty, brush);
                break;
            case TextBlock text:
                PropWriter.SetBrush(text, TextBlock.ForegroundProperty, brush);
                break;
        }
    }

    private static IReadOnlyList<Element> NonNull(IReadOnlyList<Element?> children)
    {
        var result = new List<Element>(children.Count);
        foreach (var child in children)
        {
            if (child is not null)
            {
                result.Add(child);
            }
        }

        return result;
    }
}
