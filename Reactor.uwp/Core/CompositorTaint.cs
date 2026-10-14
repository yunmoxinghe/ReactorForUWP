using System.Runtime.CompilerServices;
using Windows.UI.Xaml;

namespace Microsoft.UI.Reactor.Core;

/// <summary>
/// 标记"被 <c>GetElementVisual()</c> 碰过"的 <see cref="UIElement"/>。
/// </summary>
/// <remarks>
/// 抄自官方 Reactor 的 <c>src/Reactor/Core/ElementPool.cs</c>（MIT，
/// Copyright (c) Microsoft Corporation）里那半个 <c>_compositorTainted</c> 表，
/// 原注释是这么解释它的：
/// <para>
/// <i>"Tracks UIElements that have had GetElementVisual() called on them.
/// These elements permanently lose the ability to use XAML implicit transition APIs
/// (OpacityTransition, ScaleTransition, etc.), so they must not be pooled —
/// a future user of the element might need those APIs."</i>
/// </para>
/// <para>
/// <b>为什么不把整个 ElementPool 搬过来</b>：官方的存在意义是"池化 UIElement，
/// 但把碰过合成器的那些排除在外"。本框架<b>不池化</b>——<c>UnmountNative</c> 直接释放，
/// 没有元素池，所以那条排除规则当下没有作用对象。
/// </para>
/// <para>
/// 保留这张表不是为了今天，是为了语义不丢：一旦以后引入任何形式的控件复用，
/// 这条"碰过 GetElementVisual 就不能再给 XAML 隐式过渡用"的约束必须同时生效，
/// 否则会出现"控件复用后 <c>OpacityTransition</c> 静默不播"这类极难查的问题。
/// </para>
/// </remarks>
internal static class CompositorTaint
{
    private static readonly ConditionalWeakTable<UIElement, object> _tainted = new();

    /// <summary>记下这个元素：它已被 <c>GetElementVisual()</c> 触碰过。</summary>
    internal static void Mark(UIElement element) => _tainted.GetValue(element, static _ => Sentinel);

    /// <summary>这个元素是否碰过 <c>GetElementVisual()</c>（即是否已失去隐式过渡能力）。</summary>
    internal static bool IsTainted(UIElement element) => _tainted.TryGetValue(element, out _);

    private static readonly object Sentinel = new();
}
