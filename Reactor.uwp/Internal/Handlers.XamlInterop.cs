using System;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Reactor.Uwp.Internal;

/// <summary>
/// <see cref="XamlPageElement"/> 的宿主：一只 <c>Frame</c> + 一次过闸门的导航。
/// 对齐官方 <c>Hosting/XamlInterop.cs:32-63</c>（生成的 <c>CreateFrame</c> /
/// <c>UpdateFrame</c> / <c>TeardownFrame</c> 三个钩子，以及 <c>:117-145</c> 那份手写形态，
/// 两者语义一致，现读对过）。
/// </summary>
/// <remarks>
/// <para>
/// <b>这里的导航是"属性变化驱动"的，与 <see cref="FrameHandler"/> 那条 mount-only 相对</b>：
/// 官方 <c>UpdateFrame</c>（<c>:41-45</c>）在 <c>PageType</c> 或 <c>Parameter</c> 变了的时候
/// 重新导航，而 <c>FrameElement.SourcePageType</c> 变了只 Warn（因为那个元素同时承载
/// 声明式内容切换，官方把它的导航定在 mount 一次）。两个元素、两套时机，照搬不合并——
/// 合并就等于把官方的一条语义改成另一条。
/// </para>
/// <para>
/// <b>拒绝走"抛"而不是走回调</b>（官方 <c>:52-57</c>）：这个元素没有导航失败回调可报，
/// 而"照样导航"的代价是进程消失（实测 F1）。所以闸门返回的拒绝原因直接抛出去，
/// 日志里留得下整条话术（<see cref="FrameNavigation.BuildUnresolvableMessage"/>）。
/// </para>
/// <para>
/// <b>抛出去之后落在哪儿——两条臂不一样，别按"应用一定能 catch"想当然。</b>
/// 挂载期（<see cref="Mount"/>）：本库的 <c>Reconciler.Build</c>
/// （<c>Internal/Reconciler.cs:127-141</c>）把 handler 抛出的异常<b>咽下</b>，
/// 降级成一只橙红色的"构建失败"占位块并 <c>Trace</c> 一条原因，所以首次挂载被拒时
/// <b>不会</b>外传到应用——用户看到的就是那块红字，字里就是这句话术。
/// 更新期（<see cref="Update"/>）：<c>Reconciler.Patch</c>（同文件 <c>:204-216</c>）
/// <b>记日志后原样重抛</b>，这一臂才真的外传到调用方的边界。
/// </para>
/// <para>
/// 官方那三处咽异常的地方（<c>Reconciler.Mount.cs:869 / 908 / 948</c>，
/// 全是 <c>catch (Exception ex) when (_errorBoundaryDepth == 0 && …)</c>，
/// 兜底是 <c>ErrorFallback.BuildElement(ex)</c>）包的都是<b>组件 <c>Render()</c> 抛</b>，
/// 元素挂载期的异常它<b>不咽</b>：要么由 <c>ErrorBoundaryElement</c>
/// （<c>Element.cs:1553</c>，实现在 <c>Reconciler.Mount.cs:795-820</c> 的
/// <c>_errorBoundaryDepth++/--</c> 那对进出）接住，要么把进程带走。
/// <b>我们这一处与官方不同</b>：<c>Build</c> 的宽捕获覆盖面比官方那三处更宽，
/// 保的是"UWP 里未处理异常 = 进程直接终止"这条平台事实，而官方那三处保的是
/// "一个组件重渲染失败不该带走整棵树"。要把两者收敛成一套，前提是先有
/// <c>ErrorBoundaryElement</c>——本轮没做，记在 <c>docs/parity/api-gap.md</c> §24 的未修清单里。
/// </para>
/// <para>
/// 卸载只把 <c>Content</c> 清掉、<b>不解栈也不销毁 Frame</b>（官方 <c>:62-63</c>）：
/// 清空是为了触发 <c>Page.OnNavigatedFrom</c>，让页面自己收摊。
/// 这里保持与官方同样的克制——Frame 之外的清理不归框架管。
/// </para>
/// </remarks>
internal sealed class XamlPageHandler : ElementHandler<XamlPageElement, Frame>
{
    protected override Frame Mount(Reconciler reconciler, XamlPageElement element)
    {
        var frame = new Frame();
        Navigate(frame, element);
        return frame;
    }

    /// <summary>
    /// 换页或换参数就重新导航，两者都没变就一动不动。
    /// </summary>
    /// <remarks>
    /// <b>真机读到了（2026-10-21，<c>UwpApp/FrameInteropLabPage.cs</c> 第三轮，跑法
    /// <c>diag-frame-interop.ps1</c>）</b>：这一族的六个阶段里，阶段 2 只换内容文案、
    /// 阶段 3 只换 <c>XamlHostElement.TypeKey</c>，这两轮 ⑤ 那只 Frame 的
    /// <c>Content</c> 与回退栈<b>纹丝不动</b>（<c>sameRef=True back=0</c>）；
    /// 阶段 4/5/6 每换一次 <c>Parameter</c> 就多一次真导航
    /// （<c>sameRef=False</c>，回退栈 0→1→2→3）。判据的方向与官方 <c>:41-45</c> 一致。
    /// <para>
    /// <b>代价也一起读到了</b>：回退栈会跟着参数变化的次数一直涨，而这一族的元素
    /// 没有"清栈"的口子（官方同样没有：<c>XamlPageElement</c> 只暴露 <c>PageType</c>/
    /// <c>Parameter</c>，Frame 实例又不交给应用）。这不是我们的偏离，照搬不改；
    /// 但它决定了这个元素适合"参数偶尔换"的互操作场景，不适合每帧都换参数——
    /// 后者等于每帧往一个没人能清的栈里塞一条记录。记 <c>docs/parity/api-gap.md</c> §24。
    /// </para>
    /// </remarks>
    protected override void Update(
        Reconciler reconciler,
        XamlPageElement oldElement,
        XamlPageElement newElement,
        Frame control)
    {
        // 官方 :43-44 的判据：换页或换参数都要重新导航；两者都没变就一动不动
        // （重新导航一次就多一个回退条目，白送用户一条"后退"）。
        if (oldElement.PageType != newElement.PageType ||
            !Equals(oldElement.Parameter, newElement.Parameter))
        {
            Navigate(control, newElement);
        }
    }

    protected override void Unmount(Reconciler reconciler, Frame control)
    {
        // 官方 :141-144 那条只清 Page：内容是应用塞进来的别的东西时不该跟着动。
        if (control.Content is Page)
        {
            control.Content = null;
        }
    }

    /// <summary>
    /// 唯一的那次导航：先过闸门，再把拒绝原因抛出去。
    /// 对齐官方 <c>XamlPageElement.Navigate</c>（<c>:52-57</c>）。
    /// </summary>
    private static void Navigate(Frame frame, XamlPageElement element)
    {
        var failure = FrameNavigation.TryNavigate(frame, element.PageType, element.Parameter);
        if (failure is not null)
        {
            throw failure;
        }
    }
}

/// <summary>
/// <see cref="XamlHostElement"/> 的宿主：调用方造的控件直接进树，Reactor 不递归进去。
/// 对齐官方 <c>Hosting/XamlInterop.cs:88-97</c>（生成的 <c>CreateHost</c> / <c>UpdateHost</c>）
/// 与 <c>:147-161</c>（手写形态，卸载时 <c>DetachReactorState</c>）。
/// </summary>
/// <remarks>
/// <para>
/// <b>控件类型不固定怎么办</b>：<c>TControl</c> 写成 <see cref="FrameworkElement"/> 本身。
/// 这与 <see cref="NativeHandler"/> 不同——那边给 <c>NativeElement</c> 套了一层 <c>Border</c>
/// 当稳定的壳（因为它的重建模型要"换 Child 不换壳"）。这一族的更新模型是
/// <b>控件永不重建、每轮调 Updater</b>（官方 <c>:96-97</c>），
/// 壳就没有存在的理由；多套一层反而会把调用方拿到的控件类型改掉（布局测量、
/// 第三方控件自己找根都会受影响）。
/// </para>
/// <para>
/// <b>不递归子树</b>是官方的明确决定（<c>:152-161</c> 的注释：那棵子树从没被 Reactor 管过，
/// 进池会把它们的父引用与不认识它们的清理逻辑搅在一起）。我们这边不需要显式"拒绝递归"：
/// 协调器的递归由元素的 <c>ChildrenOf</c> / <c>SingleChildOf</c> / <c>ExtraSlotsOf</c> 驱动，
/// 这个元素一个都不报，所以子树天然不会被进去。<b>但这条是被结构保住的，不是被代码保住的</b>，
/// 所以 <c>XamlInteropContractTests</c> 把它钉成了断言——将来谁给这个元素加了子槽，
/// 那条断言会红，而不是等真机上冒"第三方控件被框架清坏"。
/// </para>
/// </remarks>
internal sealed class XamlHostHandler : ElementHandler<XamlHostElement, FrameworkElement>
{
    protected override FrameworkElement Mount(Reconciler reconciler, XamlHostElement element)
    {
        // 官方 :89-92：先造、再打第一次补丁。Updater 在 mount 这一轮就跑，
        // 不是"只有更新才跑"——否则首帧会是一个没填过数据的控件。
        var control = element.Factory();
        element.Updater?.Invoke(control);
        return control;
    }

    protected override void Update(
        Reconciler reconciler,
        XamlHostElement oldElement,
        XamlHostElement newElement,
        FrameworkElement control)
    {
        // 官方 :96-97：只调新元素的 Updater，用同一只控件。注意这里<b>不看</b>
        // newElement.Updater 与 oldElement.Updater 是否相等——委托引用每轮都可能是新的，
        // 拿相等判定去抑制调用就会把"每帧推数据"这个用法整体废掉（官方 D3 图那条，
        // Charts.Tree.cs:245 就是每轮给同一个控件换 Updater）。
        newElement.Updater?.Invoke(control);
    }

    /// <summary>
    /// <b>换 TypeKey 就不许复用</b>（官方把它写在 <c>CanUpdate</c>，
    /// <c>Core/Reconciler.cs:2923</c>；我们的对应口子是 <c>CanReuse</c>，
    /// 见 <see cref="ElementHandler{TElement,TControl}.CanReuse"/>）。
    /// </summary>
    /// <remarks>
    /// 这条必须问在 patch <b>之前</b>：两只 <c>XamlHostElement</c> 记录类型相同、
    /// 控件却可能是完全不同的东西，原地调 Updater 等于"把新数据打进旧控件"，
    /// 表现出来是"界面没换"。null 与 null 相等 ⇒ 都没给 TypeKey 时照旧复用，
    /// 与官方那条 <c>oldHost.TypeKey == newHost.TypeKey</c> 一字不差。
    /// </remarks>
    protected override bool CanReuse(XamlHostElement oldElement, XamlHostElement newElement) =>
        oldElement.TypeKey == newElement.TypeKey;
}
