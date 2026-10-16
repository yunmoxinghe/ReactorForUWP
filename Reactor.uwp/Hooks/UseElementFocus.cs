// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   文件：src/Reactor/Hooks/UseElementFocus.cs
//   许可：MIT — Copyright (c) Microsoft Corporation.
// 逐行照抄。改动只有 using：Microsoft.UI.Xaml → Windows.UI.Xaml，
// 并补上 Action / Func 所需的 using System（官方工程开着 ImplicitUsings）。
// Microsoft.UI.Dispatching.DispatcherQueue → Windows.System.DispatcherQueue：
// 实测我们的可引用面里没有 Microsoft.UI.Dispatching（CS0234），而 UWP 的原生
// 调度器同名同形（GetForCurrentThread / TryEnqueue 两个成员都对得上），
// ReactorApp.UIDispatcher 用的就是它。这是本文件唯一的实质改动，2 行。
//
// 它依赖的 ElementRef / FocusManager 来自 Input/FocusManager.cs（同批搬运），
// 而 RequestFocus 真正能把焦点落到控件上，靠的是 Internal/Reconciler.cs 里
// 新接的那条 .Ref 线（ElementModifiers.Ref → ElementRef.SetCurrent）。
// ============================================================

using System;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Input;
using Windows.UI.Xaml;

namespace Microsoft.UI.Reactor.Hooks;

/// <summary>
/// Hook for imperative element focus (spec 027 Tier 5). Returns a stable
/// <see cref="ElementRef"/> (survives re-renders) plus a <c>RequestFocus</c> action
/// that schedules <see cref="Microsoft.UI.Reactor.Input.FocusManager.Focus"/> on the UI dispatcher. Scheduling
/// defers focus past the current reconcile pass so callers can safely request focus
/// from effects or event handlers without racing against layout.
/// </summary>
public static class UseElementFocusExtensions
{
    /// <summary>
    /// Creates (or retrieves) a component-scoped <see cref="ElementRef"/> and pairs it
    /// with a <c>RequestFocus</c> action. Bind the ref to an element via <c>.Ref(ref)</c>.
    /// Calling <c>RequestFocus</c> schedules <see cref="Microsoft.UI.Reactor.Input.FocusManager.Focus"/> on the UI
    /// dispatcher; if the ref's target has not mounted yet the call is a no-op.
    /// </summary>
    /// <example>
    /// var (inputRef, requestFocus) = ctx.UseElementFocus();
    /// ctx.UseEffect(() => requestFocus(), Array.Empty&lt;object&gt;()); // focus on first render
    /// return TextBox(value, setValue).Ref(inputRef);
    /// </example>
    public static (ElementRef Ref, Action RequestFocus) UseElementFocus(this RenderContext ctx,
        FocusState state = FocusState.Programmatic)
    {
        var (elRef, _) = ctx.UseState(new ElementRef());
        // Capture the UI dispatcher at render time — RequestFocus may be called from a
        // background thread (e.g. from UseEffect cleanup, task continuations), where
        // GetForCurrentThread() would return the wrong queue or null.
        // Guard the call itself: in unit-test / headless contexts the WinUI activation
        // factory isn't registered and GetForCurrentThread throws a COMException.
        // 【平台适配】官方写的是 Microsoft.UI.Dispatching.DispatcherQueue（WinUI 3 自带）。
        // 我们这个工程的可引用面上没有 Microsoft.UI.Dispatching 这个命名空间
        // （编译实测：CS0234），UWP 侧同形的调度器是 Windows.System.DispatcherQueue
        // ——ReactorApp.UIDispatcher 与 ReactorHost 用的就是它，成员一模一样
        // （GetForCurrentThread / TryEnqueue）。除这两行的类型名外逻辑零改动。
        Windows.System.DispatcherQueue? uiQueue;
        try { uiQueue = Windows.System.DispatcherQueue.GetForCurrentThread(); }
        catch { uiQueue = null; }
        Action requestFocus = () =>
        {
            if (uiQueue is null)
            {
                // No dispatcher available (headless/tests) — invoke synchronously.
                Microsoft.UI.Reactor.Input.FocusManager.Focus(elRef, state);
                return;
            }
            uiQueue.TryEnqueue(() => Microsoft.UI.Reactor.Input.FocusManager.Focus(elRef, state));
        };
        return (elRef, requestFocus);
    }

    /// <summary>
    /// Component-extension overload of <see cref="UseElementFocus(RenderContext, FocusState)"/>.
    /// Equivalent to calling the <see cref="RenderContext"/>-extension form against
    /// <c>component.Context</c>; see that overload for the full contract.
    /// </summary>
    /// <param name="component">The component whose render context owns the hook slot.</param>
    /// <param name="state">The focus state used by the imperative request.</param>
    public static (ElementRef Ref, Action RequestFocus) UseElementFocus(this Component component,
        FocusState state = FocusState.Programmatic)
        => component.Context.UseElementFocus(state);
}
