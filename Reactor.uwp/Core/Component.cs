using System;
using System.Collections.Generic;

using Microsoft.UI.Reactor.Navigation;

namespace Microsoft.UI.Reactor.Core;

/// <summary>
/// 组件：状态与渲染逻辑共置。每次状态变化触发一次 Render()，
/// 返回新的不可变 <see cref="Element"/> 树，由宿主 reconcile 到真实控件。
/// Hook 必须在每次渲染中以相同顺序调用（与 React hooks 规则一致）。
/// </summary>
public abstract class Component
{
    /// <summary>本组件的 hook 上下文，由宿主在首次渲染前赋值。</summary>
    internal RenderContext Context { get; set; } = new();

    /// <summary>状态变化时的重渲染回调，由 ReactorHost 在首次渲染前赋值。</summary>
    internal Action? RerenderCallback { get; set; }

    /// <summary>返回本组件的 UI 描述树。</summary>
    public abstract Element Render();

    /// <summary>
    /// 声明一个状态槽。返回当前值与 setter；setter 在值变化时请求重渲染。
    /// 元组元素名与官方 Reactor 一致（<c>Value</c> / <c>Set</c>）。
    /// </summary>
    protected (T Value, Action<T> Set) UseState<T>(T initial = default!, bool threadSafe = false)
    {
        return Context.UseState(initial, threadSafe);
    }

    /// <summary>缓存一次计算结果，依赖不变则复用上次的值。</summary>
    protected T UseMemo<T>(Func<T> factory, params object[] dependencies) =>
        Context.UseMemo(factory, dependencies);

    /// <summary>缓存一个回调委托，依赖不变则引用稳定。</summary>
    protected Action UseCallback(Action callback, params object[] dependencies) =>
        Context.UseCallback(callback, dependencies);

    /// <summary>声明一个跨渲染保持的可变引用。</summary>
    protected Ref<T> UseRef<T>(T initialValue = default!) =>
        Context.UseRef(initialValue);

    /// <summary>读取祖先元素 Provide 的 Context 值。</summary>
    protected T UseContext<T>(Context<T> context) =>
        Context.UseContext(context);

    /// <summary>
    /// 订阅一个 INotifyPropertyChanged 源（如 <see cref="Observable{T}"/>），
    /// 属性变化时自动重渲染本组件。返回同一个源对象。
    /// </summary>
    /// <remarks>
    /// 对齐官方 <c>Component.UseObservable</c>（github.com/microsoft/microsoft-ui-reactor
    /// src/Reactor/Core/Component.cs:212）。行为无平台偏离：源对象是纯 BCL 的 INPC。
    /// </remarks>
    protected T UseObservable<T>(T source)
        where T : global::System.ComponentModel.INotifyPropertyChanged
        => Context.UseObservable(source);

    /// <summary>
    /// 创建（或首次渲染时初始化）一个导航栈，返回跨渲染稳定的
    /// <see cref="NavHandle{TRoute}"/>（对齐官方 <c>UseNavigation&lt;TRoute&gt;(initial)</c>）。
    /// </summary>
    /// <remarks>
    /// 栈变更（<c>Navigate</c>/<c>GoBack</c>…）会自动触发本组件重渲染——这是自包含栈
    /// 能"自动切页"的全部机制：状态变了 → 重渲染 → 协调器重新 diff
    /// <see cref="NavHostElement"/>，发现路由快照变了就换内容。
    /// <para>
    /// 这里用<b>版本号 bump</b> 而不是直接 <c>SetState(handle)</c>：栈变的是 handle
    /// <i>内部</i>的状态，而 handle 引用没变，写回同一个值会被当成"没变化"而跳过重渲染。
    /// </para>
    /// <para>
    /// 跨组件共享：元素上加 <c>Provide(NavContext&lt;TRoute&gt;.Slot, nav)</c>，
    /// 后代用<b>无参重载</b>取同一个实例。
    /// </para>
    /// </remarks>
    /// <param name="initial">起始路由。</param>
    protected NavigationHandle<TRoute> UseNavigation<TRoute>(TRoute initial)
        where TRoute : notnull
    {
        var holder = Context.UseRef<NavigationHandle<TRoute>?>(null);

        // 只用来"戳一下"触发重渲染，不承载业务状态。函数式更新保证每次都是新值，
        // 所以哪怕上一轮已经通知过，这一轮仍然会真的重渲染。
        var (_, bump) = Context.UseReducer(0);

        if (holder.Current is null)
        {
            var handle = new NavigationHandle<TRoute>(new NavigationStack<TRoute>(initial));

            // RouteChanged 是官方特意留给"框架触发重渲染"的钩子（internal，所以只在程序集内可见）：
            // 每次成功导航后触发；跨线程调用会自动 marshal 到 UI 线程（对齐 UseState/UseReducer 契约）。
            handle.RouteChanged += () => bump(version => version + 1);

            holder.Current = handle;
        }

        return holder.Current;
    }

    /// <summary>
    /// 使用命令钩子。返回传入的命令对象，不做额外处理。
    /// </summary>
    /// <remarks>
    /// UWP 侧没有完整的钩子防抖体系（AsyncReentryGuard、DebounceSlot 等），
    /// 补声明让调用点能编过。行为层偏离：永远不防抖、不跟踪执行状态。
    /// </remarks>
    protected Command UseCommand(Command command) => command;

    /// <summary>
    /// 使用泛型命令钩子。返回传入的命令对象，不做额外处理。
    /// </summary>
    protected Command<T> UseCommand<T>(Command<T> command) => command;

    /// <summary>取祖先通过 <c>Provide(NavigationContext&lt;TRoute&gt;.Instance, …)</c> 发布的导航句柄。</summary>
    /// <remarks>
    /// 找不到祖先提供的句柄时<b>抛异常</b>（对齐官方 <c>UseNavigation&lt;TRoute&gt;()</c>：
    /// *"Throws if no ancestor provides one"*）。静默回退到默认值会给出
    /// 一个"存在但没人管"的栈——它不会报错，只会让导航悄悄失灵，那比抛异常难查得多。
    /// </remarks>
    protected NavigationHandle<TRoute> UseNavigation<TRoute>()
        where TRoute : notnull =>
        Context.UseContext(NavigationContext<TRoute>.Instance)
        ?? throw new InvalidOperationException(
            $"UseNavigation<{typeof(TRoute).Name}>() 找不到祖先提供的导航句柄。" +
            "请确认：上层有 root 模式的 UseNavigation(initial)，" +
            $"且子树用 Provide(NavigationContext<{typeof(TRoute).Name}>.Instance, handle) 发布过。");

    /// <summary>
    /// 注册导航生命周期回调（对齐官方 <c>UseNavigationLifecycle</c>）：
    /// <c>onNavigatingTo</c>（目的地守卫，可 Cancel）、<c>onNavigatedTo</c>、
    /// <c>onNavigatingFrom</c>（离开前守卫，可 Cancel）、<c>onNavigatedFrom</c>。
    /// </summary>
    /// <remarks>
    /// 由 <c>NavigationHost</c> 在切页时按官方顺序调用：先旧页 <c>onNavigatingFrom</c>
    /// （栈变更之前），再新页 <c>onNavigatingTo</c>（挂载之后、切换之前），
    /// 过渡完成后旧页 <c>onNavigatedFrom</c> + 新页 <c>onNavigatedTo</c>。
    /// 任何一侧 Cancel 都会中止本次导航并回滚。
    /// </remarks>
    protected void UseNavigationLifecycle(
        Action<NavigatingToContext>? onNavigatingTo = null,
        Action<NavigatedToContext>? onNavigatedTo = null,
        Action<NavigatingFromContext>? onNavigatingFrom = null,
        Action<NavigatedFromContext>? onNavigatedFrom = null) =>
        Context.UseNavigationLifecycle(onNavigatingTo, onNavigatedTo, onNavigatingFrom, onNavigatedFrom);

    /// <summary>声明一个状态槽，setter 支持函数式更新（接收旧值返回新值）。</summary>
    protected (T Value, Action<Func<T, T>> Update) UseReducer<T>(
        T initialValue = default!,
        bool threadSafe = false)
    {
        return Context.UseReducer(initialValue, threadSafe);
    }

    /// <summary>声明一个 reducer 状态槽（Redux 风格）。</summary>
    protected (TState Value, Action<TAction> Dispatch) UseReducer<TState, TAction>(
        Func<TState, TAction, TState> reducer,
        TState initialValue,
        bool threadSafe = false)
    {
        return Context.UseReducer(reducer, initialValue, threadSafe);
    }

    /// <summary>注册一个副作用。</summary>
    protected void UseEffect(Action effect, params object[] dependencies)
    {
        Context.UseEffect(effect, dependencies);
    }

    /// <summary>注册一个带 cleanup 的副作用。</summary>
    protected void UseEffect(Func<Action> effectWithCleanup, params object[] dependencies)
    {
        Context.UseEffect(effectWithCleanup, dependencies);
    }

    // ── 环境钩子一族（对齐官方 Component.cs:228-291 与 114-173、2136、2360-2375）─────
    //
    // 这一族全部是<b>转发</b>：真值读取、事件订阅、重渲染请求都在
    // <see cref="RenderContext"/> 的 Environment 分文件里，本处一行都不实现。
    // 每一条在 UWP 上都有真落点（详见那一段的平台落点注释）；官方那一族里
    // 依赖逐窗口对象（ReactorWindow）的 UseWindow / UseWindowPosition 等
    // <b>故意不在这里</b>——UWP 面上没有那一层，写成空转就是假旋钮。

    /// <summary>应用全局色彩方案（Light / Dark）。每次渲染重读，不消耗 hook 槽位。</summary>
    /// <remarks>不观察元素级 <c>.RequestedTheme(...)</c> 覆盖；强制颜色模式请用 <see cref="UseHighContrast"/>。</remarks>
    protected ColorScheme UseColorScheme()
        => Context.UseColorScheme();

    /// <summary>应用全局色彩方案是 Dark 时为 <c>true</c>（就是 <c>UseColorScheme() == ColorScheme.Dark</c>）。</summary>
    protected bool UseIsDarkTheme()
        => Context.UseIsDarkTheme();

    /// <summary>系统处于高对比度（强制颜色）时返回 <c>true</c>，切换时自动重渲染。</summary>
    /// <remarks>与 <see cref="UseHighContrastScheme"/> 消耗同一组 hook 槽位，必须二选一。</remarks>
    protected bool UseHighContrast()
        => Context.UseHighContrast();

    /// <summary>高对比度方案名；不在高对比度模式时为 <c>null</c>。与 <see cref="UseHighContrast"/> 二选一。</summary>
    protected string? UseHighContrastScheme()
        => Context.UseHighContrastScheme();

    /// <summary>
    /// 用户偏好减少动效时返回 <c>true</c>（读 <c>UISettings.AnimationsEnabled</c> 取反），
    /// 偏好变化时自动重渲染。用于在结构性过渡上退让（WCAG 2.3.3）。
    /// </summary>
    protected bool UseReducedMotion()
        => Context.UseReducedMotion();

    /// <summary>给定窗口的 (宽, 高)（DIP），窗口改尺寸时重渲染。</summary>
    protected (double Width, double Height) UseWindowSize(Windows.UI.Xaml.Window window)
        => Context.UseWindowSize(window);

    /// <summary>当前窗口的 (宽, 高)（DIP）；取不到窗口时返回 <c>(0, 0)</c>。</summary>
    protected (double Width, double Height) UseWindowSize()
        => Context.UseWindowSize();

    /// <summary>给定窗口宽度 &gt;= <paramref name="minWidth"/> 时为 <c>true</c>；跨过断点时重渲染。</summary>
    protected bool UseBreakpoint(Windows.UI.Xaml.Window window, double minWidth)
        => Context.UseBreakpoint(window, minWidth);

    /// <summary>当前窗口宽度 &gt;= <paramref name="minWidth"/> 时为 <c>true</c>；取不到窗口时返回 <c>false</c>。</summary>
    protected bool UseBreakpoint(double minWidth)
        => Context.UseBreakpoint(minWidth);

    /// <summary>当前 DPI（UWP 下逐窗口与逐显示器是同一件事）；DPI 变化时重渲染。</summary>
    protected uint UseDpi()
        => Context.UseDpi();

    /// <summary>
    /// 承载本组件的窗口（对齐官方 <c>Component.cs:147</c> 的同名转发）；
    /// 还没挂上窗口时返回 <c>null</c>。<b>不占 hook 槽位</b>。
    /// 成员面只是官方 <c>ReactorWindow</c> 的一小截，原因见
    /// <c>RenderContext.Environment.cs</c> 里 <c>UseWindow()</c> 的备注。
    /// </summary>
    protected ReactorWindow? UseWindow()
        => Context.UseWindow();

    /// <summary>渲染前由宿主调用：重置 hook 读取游标，并绑定当前 Context 作用域。</summary>
    internal void BeginRender(ContextScope? contextScope = null) => Context.BeginRender(contextScope);

    /// <summary>渲染后由宿主调用：校验 hook 数量、执行 effect。</summary>
    internal void EndRender() => Context.EndRender();
}

/// <summary>内部接口：允许 Reconciler 在不反射的情况下设置并校验 props。</summary>
public interface IPropsReceiver
{
    void SetProps(object props);

    /// <summary>更新 props 并返回是否应重渲染（内部调用 ShouldUpdate）。</summary>
    bool UpdateProps(object? newProps);
}

/// <summary>
/// 带类型化 props 的组件基类。Props 由父组件通过 ComponentElement 传入。
/// </summary>
public abstract class Component<TProps> : Component, IPropsReceiver
{
    /// <summary>父组件传入的 props。</summary>
    public TProps Props { get; internal set; } = default!;

    /// <summary>判断 props 变化时是否需要重渲染。默认：结构相等比较。</summary>
    protected internal virtual bool ShouldUpdate(TProps? oldProps, TProps? newProps) =>
        !Equals(oldProps, newProps);

    void IPropsReceiver.SetProps(object props)
    {
        Props = (TProps)props;
    }

    bool IPropsReceiver.UpdateProps(object? newProps)
    {
        var oldProps = Props;
        Props = (TProps?)newProps ?? default!;
        return ShouldUpdate(oldProps, Props);
    }
}
