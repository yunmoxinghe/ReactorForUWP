// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   文件：src/Reactor/Hooks/UseElementRef.cs
//   许可：MIT — Copyright (c) Microsoft Corporation.
// 逐行照抄。唯一的平台差异是 using 那三行（Microsoft.UI.Xaml → Windows.UI.Xaml，
// 本项目没开 ImplicitUsings 所以 System 得手写），而 using 不参与 port_diff 的比对。
//
// 【这一族的由来】官方把钩子放在 Microsoft.UI.Reactor.Hooks 命名空间，
// 我们过去把钩子全放在 Microsoft.UI.Reactor.Core。示例语料里 8 个文件写着
// `using Microsoft.UI.Reactor.Hooks;`，其中 3 个除了这一行没有别的卡点——
// 也就是说这 3 个文件缺的**不是功能，是命名空间的形状**。这个文件与
// UseElementFocus.cs 一起把 Microsoft.UI.Reactor.Hooks 这个名字在我们库里立起来。
// ============================================================

using System;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Input;
using Windows.UI.Xaml;

namespace Microsoft.UI.Reactor.Hooks;

/// <summary>
/// Hook that returns a strongly-typed <see cref="ElementRef{T}"/> for binding to a
/// concrete WinUI control via the <c>.Ref(...)</c> modifier. The typed ref removes
/// the <c>(Button)ref.Current</c> cast at consumers (Composition, Ink, focus, …).
/// </summary>
/// <remarks>
/// Spec 033 §3. The same <see cref="ElementRef{T}"/> instance is returned across
/// re-renders (identity stable), so storing the ref in a deps array or comparing
/// with <see cref="object.ReferenceEquals"/> is safe.
/// </remarks>
/// <example>
/// <code>
/// var btn = ctx.UseElementRef&lt;Button&gt;();
/// ctx.UseEffect(() => btn.Current?.Focus(FocusState.Programmatic), Array.Empty&lt;object&gt;());
/// return Button("Press me", onPress).Ref(btn);
/// </code>
/// </example>
public static class UseElementRefExtensions
{
    /// <summary>
    /// Returns a stable <see cref="ElementRef{T}"/> for the current component scope.
    /// </summary>
    /// <typeparam name="T">The concrete control type the ref will attach to.</typeparam>
    // <snippet:use-elementref>
    public static ElementRef<T> UseElementRef<T>(this RenderContext ctx)
        where T : FrameworkElement
    {
        if (ctx is null) throw new ArgumentNullException(nameof(ctx));

        // UseMemo with empty deps allocates the typed+inner ref on the first
        // render only; subsequent renders return the cached instance. Using
        // UseState here would eagerly evaluate `new ElementRef<T>(new ElementRef())`
        // on every render and throw the result away (UseState only consults
        // the initial value on first call), which would defeat the point of a
        // cheap stable ref hook.
        return ctx.UseMemo(static () => new ElementRef<T>(new ElementRef()), Array.Empty<object>());
    }
    // </snippet:use-elementref>

    /// <summary>
    /// Component-extension overload of <see cref="UseElementRef{T}(RenderContext)"/>.
    /// Equivalent to calling the <see cref="RenderContext"/>-extension form against
    /// <c>component.Context</c>.
    /// </summary>
    /// <typeparam name="T">The concrete control type the ref will attach to.</typeparam>
    /// <param name="component">The component whose render context owns the hook slot.</param>
    public static ElementRef<T> UseElementRef<T>(this Component component)
        where T : FrameworkElement
        => component.Context.UseElementRef<T>();
}
