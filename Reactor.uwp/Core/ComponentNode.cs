using System;

namespace Microsoft.UI.Reactor.Core;

/// <summary>
/// 组件节点：维护组件实例、hook 上下文、当前 Element 树与原生控件根。
/// 层级关系固定为 ComponentElement → ComponentNode → Instance → Element tree → Native tree。
/// </summary>
/// <remarks>
/// <b>内联函数组件也住这个节点</b>（<see cref="FuncElement"/> / <see cref="MemoElement"/>，
/// 对齐官方 <c>Reconciler.cs:5898-5903</c> 那个 <c>ComponentNode</c> 的同一个形态：
/// 官方那张 <c>_componentNodes</c> 表里，类组件与 func/memo 组件共用一套字段，
/// 靠 <c>Component is not null</c> / <c>Context is not null</c> 分流）。
/// 于是 <see cref="ComponentType"/> 与 <see cref="Instance"/> 都成了可空——
/// <b>不是放松约束，是多了一种"没有类"的组件</b>：<see cref="SourceElement"/> 才是
/// 这一轮的渲染依据，<see cref="Context"/> 由本节点自己持有。
/// 卸载、重渲染排队、Context 作用域固化这些路径因此<b>一条都不用另写</b>
/// （<c>UnmountTree</c> 按 Border 查这张表，内联组件天然被覆盖）。
/// </remarks>
internal sealed class ComponentNode
{
    /// <summary>
    /// 组件类型（用于 key 匹配）。内联函数组件没有类型，为 <b>null</b>
    /// （此时 <see cref="SourceElement"/> 是 <see cref="FuncElement"/> 或 <see cref="MemoElement"/>）。
    /// </summary>
    public Type? ComponentType { get; init; }

    /// <summary>
    /// 本组件自己的重渲染批处理（见 <see cref="RenderBatcher"/>）。
    /// </summary>
    /// <remarks>
    /// 与宿主那一个是两把独立的锁：子组件只重渲染自己的 <c>Border.Child</c>，
    /// 粒度比宿主整树更细，所以不该共用宿主的排队状态
    /// （否则宿主要渲染时会把子组件这一轮并掉，子组件的更新就丢了）。
    /// </remarks>
    public RenderBatcher Rerender { get; } = new();

    /// <summary>组件 props（用于 ShouldUpdate 判断）。</summary>
    public object? Props { get; set; }

    /// <summary>
    /// 组件实例（持有状态与渲染逻辑）。内联函数组件为 <b>null</b>——
    /// 渲染逻辑在 <see cref="SourceElement"/> 携带的委托里。
    /// </summary>
    public Component? Instance { get; init; }

    /// <summary>
    /// 组件的 hook 上下文。类组件用实例自带的那个（<c>Instance.Context</c>），
    /// 内联组件用本节点新建的这个——两者在渲染期是同一个角色：
    /// <c>BeginRender</c>/<c>EndRender</c> 之间跑一次渲染，hook 槽位按调用顺序复位与校验。
    /// </summary>
    public required RenderContext Context { get; init; }

    /// <summary>
    /// 声明本节点的那个元素（<c>ComponentElement</c> / <see cref="FuncElement"/> /
    /// <see cref="MemoElement"/>）。自触发重渲染时只能从这里取渲染依据——
    /// 那条路径上没有"新的元素"传进来。
    /// </summary>
    public Element? SourceElement { get; set; }

    /// <summary>
    /// memo 组件上一轮渲染用的依赖数组（对齐官方 <c>Reconciler.cs:5903</c> 的
    /// <c>MemoDependencies</c>，写入点 <c>:2188-2189</c>，读取点 <c>:2027</c>）。
    /// <b>null 与"空数组"是两种语义</b>：工厂把空数组归一成 null（官方
    /// <c>Elements/Dsl.cs:1177-1178</c>），null = 挂载时渲染一次、之后不随父级重渲染。
    /// </summary>
    public object?[]? MemoDependencies { get; set; }

    /// <summary>当前渲染产出的 Element 树（用于 diff）。</summary>
    public Element? CurrentElement { get; set; }

    /// <summary>
    /// 本组件渲染时生效的 Context 作用域（祖先 Provide 的固化快照）。
    /// 遍历期与协调器的作用域同步一次，之后即使异步重渲染也能读到祖先提供的值。
    /// </summary>
    public ContextScope ContextScope { get; } = new();

    /// <summary>原生控件根（Border 锚点）。类型为 object 以保持 Core 层平台无关。</summary>
    public object? NativeRoot { get; set; }

    /// <summary>是否仍挂载（卸载后 setter 不再触发重渲染）。</summary>
    public bool IsMounted { get; set; } = true;

    /// <summary>
    /// 本组件的重渲染入口（由协调器在 <c>BuildComponent</c> 时注入）。
    /// NavigationHost 订阅路由变更时用它——见 <c>NavigationHostLifecycle</c> 的适配说明。
    /// </summary>
    public Action? RequestRerender { get; set; }
}
