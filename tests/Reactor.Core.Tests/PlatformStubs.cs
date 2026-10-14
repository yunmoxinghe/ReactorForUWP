// ============================================================
// 测试专用平台桩 —— 只给无头测试项目用，不进任何发布包。
//
// 为什么需要它：UIThreadMarshal.cs（官方逐字节移植）里唯一一处宿主依赖是
// <c>Microsoft.UI.Reactor.ReactorApp.UIDispatcher</c>。真身 ReactorApp 住在
// Reactor.uwp 的 UWP 应用模型上（CoreApplication / Window.Current 一族），
// 进不了"没有 UWP 运行时"的这个项目；而句柄层的跨线程闸门又必须能被断言，
// 所以在这里给一个同形静态属性。
//
// 关键性质：<c>UIDispatcher</c> 恒为 <c>null</c>。这不是偷懒——
// ① 测试全在单线程里跑，闸门走的永远是"同线程快路径"，根本读不到这个属性；
// ② 恰恰因为它是 null，异线程调用会按官方契约抛 InvalidOperationException
//    （见 UIThreadMarshal 的 EnqueueOrThrow），NavigationHandleTests 里
//    "异线程无调度器必抛"那条断言靠的正是这个 null。
// 哪天测试需要"真的把活计排到 UI 线程"，把这个属性换成一个真调度器即可，
// 签名不用动。
// ============================================================

namespace Microsoft.UI.Reactor;

/// <summary>
/// <see cref="Core.UIThreadMarshal"/> 的宿主锚点（测试桩）。真身见
/// Reactor.uwp 的 <c>ReactorApp</c>——那里还带着 Run&lt;TRoot&gt; 启动族，
/// 本桩只提供 UIThreadMarshal 引用的那一个成员。
/// </summary>
internal static class ReactorApp
{
    /// <summary>恒为 null：无头环境没有 UI 调度器（见文件头说明）。</summary>
    internal static Windows.System.DispatcherQueue? UIDispatcher => null;
}
