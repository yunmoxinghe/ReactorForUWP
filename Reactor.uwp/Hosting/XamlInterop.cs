using System;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml;

// ════════════════════════════════════════════════════════════════════════
//  官方出处：microsoft-ui-reactor/src/Reactor/Hosting/XamlInterop.cs（全 164 行，现读）。
//  这一族是"反向嵌入"：官方树里装 XAML 造出来的东西。两条路——
//    · XamlPageElement（官方 :26-63）= 一个 Frame + 导航到一个 .xaml 页面；
//    · XamlHostElement（官方 :65-98）= 直接把一只现成的 FrameworkElement 挂进树。
//  两个类型都在官方命名空间 `Microsoft.UI.Reactor.Hosting` 下，这里照搬——
//  命名空间也是迁移面的一部分（官方调用点是 `new XamlPageElement(typeof(X), "p")`
//  或 `using Microsoft.UI.Reactor.Hosting;`，换了命名空间就得改 using）。
//
//  【结构偏离一处：官方那两个类型是"生成出来的装饰器"】
//  官方给它们打了 `[WrapDecorator]` + `[GenerateReactorDescriptor]`（:24-25、:71-72），
//  由源生成器产出一个 Pattern-A 的 cctor，在第一次 `new` 时自注册 descriptor；
//  `XamlInterop.Register(reconciler)`（:110-163）是那条路之前的手写形态，现在留着当幂等的备胎。
//  我们这套没有源生成器（house 形状是 `ElementHandler<TElement,TControl>` +
//  `ElementHandlerRegistry.Register<TElement,THandler>()` 那张 BuiltIns 表，:279 起），
//  所以这里只出<b>类型</b>，handler 在 Internal/Handlers.XamlInterop.cs，注册进 BuiltIns。
//  语义差别对调用点不可见：官方"第一次 new 时自注册"与我们"BuiltIns 里预注册"
//  都是"用之前就已就位"。
//
//  【官方那个 `XamlInterop.Register(Reconciler)` 入口这里不出，是刻意的】
//  口径是"接不了的不要声明，让官方调用点在编译期就挂"，而不是"声明出来空转把调用点顶绿"。
//  这条出不了有两层理由，两层都是现读的：
//    1. 形参类型拿不到：官方那个 `Register` 收的是<b>public</b> 的 `Reconciler`
//       （:110），而我们的 `Reconciler` 是 `internal sealed class`
//       （Internal/Reconciler.cs:29）——public 方法的签名里放一个 internal 类型是 CS0059，
//       除非把协调器整个开放成公共 API，那是另一个量级的决定，不在这一族里顺手做。
//    2. 调用点本身也迁不过来：官方语料里这四处（ReactorGallery/Program.cs:25、
//       ReactorCharting.Gallery/Program.cs:19、GallerySelfTestRunner.cs:40，
//       加上 monaco-editor/App.cs:41 那条"照 XamlInterop.Register 那个形状自己注册"的注释）
//       全写成 `configure: host => XamlInterop.Register(host.Reconciler)`，
//       而我们的 `ReactorApp.Run<TRoot>` 没有 `configure:` 那个形参
//       （Hosting/ReactorApp.cs:56-59、:76-77 就是全部重载）。
//  所以这一族的迁移面是：<b>元素类型与它们的语义全都接（下面两个记录 + handler），
//  只有"手工把 handler 注册进某个协调器实例"这个动作没有对应物</b>——我们的注册是
//  进程级的 BuiltIns 表，不需要也不允许 per-reconciler 注册。
//  代价说清楚：官方那三行 `Program.cs` 迁过来编译不过（响的偏离），
//  删掉那一行即可，元素照用。
// ════════════════════════════════════════════════════════════════════════

namespace Microsoft.UI.Reactor.Hosting;

/// <summary>
/// 在一个 <c>Frame</c> 里嵌一个 <b>XAML 页面</b>：让 Reactor 组件树能导航到
/// 应用里本来就用 <c>.xaml</c> 写好的页面。
/// </summary>
/// <remarks>
/// <para>
/// 对齐官方 <c>XamlInterop.cs:26-63</c>（<c>PageType</c> + 可选 <c>Parameter</c>，
/// 控件是 <c>Frame</c>，更新时原地换页，卸载时把 <c>Content</c> 清空以触发
/// <c>Page.OnNavigatedFrom</c>）。形状保持"导航是<b>属性变化驱动</b>"这一条：
/// 与 <see cref="FrameElement"/> 的 <c>SourcePageType</c> 那条 mount-only 路<b>不同</b>——
/// 官方在这里是 <c>UpdateFrame</c>（<c>:41-45</c>）：PageType 或 Parameter 一变就重新导航。
/// 两者不矛盾：<c>FrameElement</c> 是"声明式页面容器"，这个元素是"我要一个 XAML 页，
/// 换页由数据决定"，官方给它们的是两套语义，我们照搬两套。
/// </para>
/// <para>
/// <b>这一族必须过同一道闸门</b>（官方 <c>:47-50</c> 的理由原样成立）：
/// 这个元素的存在目的就是"宿主应用自己声明的页面"，而那正是解析不了的那一类。
/// 官方那边它没有导航失败回调，所以拒绝<b>直接抛</b>（<c>:52-57</c>）——
/// 托管异常可 catch、可诊断，访问违例两样都没有。
/// 我们实测过这条风险在 UWP 一模一样：2026-10-21 <c>diag-frame-nav.ps1</c> 那一轮里
/// <c>Navigate(纯代码 Page)</c> 把进程打死在 <c>coreclr.dll</c> 同一偏移上（F1），
/// 而闸门本体（<see cref="FrameNavigation.CanResolvePageType"/>）在真机上现读是
/// <c>Page=true / Border=true / MUX NavigationView=true / 纯代码子类=false</c>
/// （探针行 <c>guard_verdict</c>，脚本红线 R1a/R1b/R1c）。
/// </para>
/// <para>
/// "可 catch"这句在<b>我们这一侧</b>要打折读：挂载期的抛会被 <c>Reconciler.Build</c>
/// 咽成可见的占位块，更新期的抛才真的外传——两臂各自的落点与官方的差异写在
/// <c>Internal/Handlers.XamlInterop.cs</c> 的类注释里（那是一条记录在案的偏离）。
/// </para>
/// </remarks>
public sealed record XamlPageElement(Type PageType, object? Parameter = null) : Element;

/// <summary>
/// 把一只<b>任意</b> <see cref="FrameworkElement"/>（UserControl、第三方控件、自绘控件）
/// 挂进 Reactor 树：<paramref name="factory"/> 造出来，<paramref name="updater"/> 打补丁。
/// </summary>
/// <remarks>
/// <para>
/// 对齐官方 <c>XamlInterop.cs:73-98</c>。与本库既有的 <see cref="NativeElement"/>
/// （<c>Elements/Native.cs:23</c>）是<b>同一件事的两个形状</b>，不是重复实现——
/// 三条差别都写在下面，迁移时按官方那个走：
/// <list type="bullet">
/// <item><description>形参类型：<c>Func&lt;FrameworkElement&gt;</c> vs 我们的
/// <c>Func&lt;UIElement&gt;</c>。官方选前者是有落点的：它的 <c>Updater</c> 要往控件上打补丁，
/// 而补丁要碰的多半是 <c>FrameworkElement</c> 那一层（资源、DataContext、尺寸）。
/// 我们的 <c>Native</c> 只需要把它放进布局，所以 <c>UIElement</c> 够。</description></item>
/// <item><description><b>更新模型相反</b>：官方每次 patch 都调 <c>newEl.Updater?.Invoke(control)</c>
/// （<c>:96-97</c>），控件<b>永不重建</b>；我们的 <c>Native</c> 按 <c>Token</c> 决定
/// 要不要整个重建（<c>Handlers.Native.cs:34-42</c>），中间态一概不动。
/// 前者适合"控件常驻、每帧推数据"（官方 D3 图那条，<c>Charts.Tree.cs:245</c>），
/// 后者适合"整棵子树自己管，重建由调用方点名"。</description></item>
/// <item><description>清理面：官方卸载时<b>不递归</b>子树、只清 Reactor 挂在控件上的状态
/// （<c>:152-161</c> 那段注释写明了为什么不能递归——那些子节点从没被 Reactor 管过，
/// 进池会把它们的父引用与不认识它们的清理逻辑搅在一起）。我们这边不递归是
/// <b>结构性</b>的：我们的递归由元素的 <c>ChildrenOf</c>/<c>SingleChildOf</c>/<c>ExtraSlotsOf</c>
/// 驱动，这个元素一个都不报，所以子树天然不会被进去；"清 Reactor 侧状态"那一半
/// 由协调器的 <c>UnmountNode</c>（<c>Internal/Reconciler.cs:1103-1116</c>，
/// 官方 <c>DetachReactorState</c> 的等价收口点）统一做。</description></item>
/// </list>
/// </para>
/// <para>
/// <b><see cref="TypeKey"/> 不是元数据而是身份</b>（官方 <c>:79-86</c> 声明、
/// <c>Core/Reconciler.cs:2923</c> 消费）：两只 <c>XamlHostElement</c> 记录类型相同，
/// 但控件可能是完全不同的东西——官方在 <c>CanUpdate</c> 里加了一条
/// "TypeKey 必须相等才允许原地更新"。我们这边的对应物是 handler 的
/// <see cref="Reactor.Uwp.Internal.ElementHandler{TElement,TControl}.CanReuse"/>
/// 那条口子（<c>Internal/ElementHandler.cs:104-112</c>），
/// 它的既有承诺是"新增元素不改动协调器里那张 switch"，所以规则写在 handler 里、
/// 不写在 <c>Reconciler.CanPatch</c> 里。这条与 <c>Key</c> 无关：官方
/// <c>ElementFactory.cs:116</c> 与 <c>:1016-1024</c> 特意说明 TypeKey 是
/// <b>回收池的判别子</b>，九个不同 TypeKey 的宿主是九只互不混用的控件。
/// </para>
/// </remarks>
public sealed record XamlHostElement(
    Func<FrameworkElement> Factory,
    Action<FrameworkElement>? Updater = null) : Element
{
    /// <summary>
    /// 可选的判别子：不相等就不许原地更新（换控件、走重建）。
    /// 用途是"同一类型不同载荷"的宿主之间防止被互相 reconcile。
    /// </summary>
    public string? TypeKey { get; init; }
}
