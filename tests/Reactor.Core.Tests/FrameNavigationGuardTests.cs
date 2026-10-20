using System;
using System.Collections.Generic;
using Microsoft.UI.Reactor.Hosting;

namespace Reactor.Core.Tests;

// 官方那份测试用一个"应用里声明的 Page 子类"当反例（ProbeManagedPageSubclass，
// 官方 :12）。无头工程里连 Windows.UI.Xaml.Controls 都没有（实测链 FrameNavigation.cs
// 整份文件报 CS0234），造不出那个基类，所以这里换成**同一个特性的打标类 + 它的子类**：
// 闸门读的就是 WinRT.WindowsRuntimeTypeAttribute 这一个类型（FrameNavigation.cs 的
// 第二条判据），换壳不换判据。
// "真投影类型确实带这个特性、真的 Page 子类不带"那半条属于元数据事实，
// 由 UwpApp/FrameNavProbePage.cs 在真机上现读（F2），diag-frame-nav.ps1 里有对应的红线判据。
[global::WinRT.WindowsRuntimeTypeAttribute]
internal class ProbeFrameProjectedLike { }

/// <summary>
/// 正对照组用的特性：<b>刻意声明 <c>Inherited = true</c></b>——除了"证明继承链真的会走"，
/// 它没有别的用途。没有这条对照，"子类 <c>IsDefined(inherit: true)</c> 为 false"既可能是
/// "被 <c>AttributeUsage.Inherited = false</c> 挡了"，也可能是"这个运行时压根不走链"，
/// 两种解释同形，那条断言就钉不住任何东西。
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
internal sealed class ProbeInheritableMarkerAttribute : Attribute { }

[ProbeInheritableMarker]
internal class ProbeInheritableMarkerBase { }

internal sealed class ProbeInheritableMarkerSubclass : ProbeInheritableMarkerBase { }

/// <summary>
/// <b>闸门本体</b>的无头断言：<c>FrameNavigation.CanResolvePageType</c> 与
/// <see cref="FrameNavigation.BuildUnresolvableMessage"/>。
/// </summary>
/// <remarks>
/// 逐条对应官方 <c>tests/Reactor.Tests/Hosting/FrameNavigationGuardTests.cs</c>
/// （现读数：<b>11</b> 个 <c>[Fact]</c>，官方 <c>:39-188</c>）。<b>官方的判据一条不少</b>；
/// 多出来的几条一律是"钉元数据事实"的对照，不是新行为判据，每条都写了为什么加。
/// <para>
/// <b>为什么这一族能进无头面</b>：决策被官方刻意收成一个 <c>Func&lt;Type, object?&gt;</c>
/// 委托缝（<c>FrameNavigation.cs:30-32</c> 写明"形状绕开 IXamlMetadataProvider，
/// 好让造不出 WinRT 对象的无头测试也能跑"）。我们照搬了这个形状，所以这里
/// <b>真跑</b>那个函数，不是拿文本比对冒充断言。
/// </para>
/// <para>
/// <b>为什么这一族必须钉住</b>：判据一旦写歪，代价不是"红"而是<b>进程带着访问违例消失</b>
/// ——2026-10-21 实测（<c>diag-frame-nav.ps1</c>）：把纯代码 <c>Page</c> 交给 UWP 的
/// <c>Frame.Navigate</c>，两次跑分都终结在 <c>coreclr.dll</c> 的同一个偏移（0x3596cf）上，
/// <c>catch</c> 抓不到、<c>NavigationFailed</c> 不响。
/// </para>
/// <para>
/// <b>本轮纠正一条我自己写错的口径</b>。原话是"把 <c>inherit: false</c> 写成 <c>true</c>，
/// 官方那 11 条照样全绿——它放行的正是本该拒绝的那类输入"。前半句对，后半句机制错了：
/// 用 <c>ilspycmd</c> 现读 <c>WinRT.Runtime.dll</c>（10.0.26100.57）里那个特性的声明是
/// <c>[AttributeUsage(Class|Struct|Enum|Interface|Delegate, Inherited = false, AllowMultiple = false)]</c>
/// ⇒ <c>IsDefined(attr, inherit: true)</c> 在纯代码子类上<b>照样是 false</b>（运行时会按
/// <c>AttributeUsage.Inherited</c> 过滤继承来的特性）。所以这个 flag 在我们当前的依赖面上
/// <b>改成 true 也测不出差异</b>；真正拦住纯代码页的是特性自己那句 <c>Inherited = false</c>
/// 加上解析器那条判据。<see cref="ManagedSubclassDoesNotInheritProjection"/> 现在钉的就是
/// 这三件事，并配一条<b>正对照组</b>（我们自己声明一个 <c>Inherited = true</c> 的特性）
/// 证明"继承链是真会走的、只是被那句声明挡住了"——少了这组对照，"子类查不到"和
/// "链根本没走"这两种解释同形，断言就白钉了。
/// 代码里 <c>inherit: false</c> 逐字保留：对齐官方 <c>:51-52</c>，且不依赖第三方特性的
/// 声明习惯（哪天换个 <c>Inherited = true</c> 的投影特性，这里仍然是对的）。
/// </para>
/// <para>
/// 顺带记一笔：官方 <c>:57-59</c> 那句注释（"were it <c>true</c>, every code-only
/// <c>class MyPage : Page</c> would look natively resolvable and sail through to
/// Frame.Navigate"）按上面这条现读是<b>不成立的反事实</b>。它是官方文档里的旧结论，
/// 我们没有照抄进代码注释，只在这里记账；判据与断言面不受影响。
/// </para>
/// <para>
/// 唯一没搬的一条：官方 <c>Lets_The_Two_Fatal_Exceptions_Propagate</c> 只测了 OOM，
/// <see cref="StackOverflowException" /> 一抛就是进程终止，无法在进程内断言——
/// 官方同样只测一半，我们照搬并把缺的那半写在这里，不谎称覆盖。
/// </para>
/// </remarks>
internal static class FrameNavigationGuardTests
{
    private sealed class ProbePage { }
    private sealed class ProbeOtherPage { }
    private sealed class ProbeOpenGenericPage<T> { }

    /// <summary>子类：继承那个打了投影特性的基类——它必须被当成"解析不了"。</summary>
    internal sealed class ProbeFrameManagedSubclass : ProbeFrameProjectedLike { }

    public static void Run()
    {
        Program.Section("Frame 导航闸门（FrameNavigation 决策缝，对齐官方 11 条）");

        ProjectedTypeResolvesWithoutAskingResolver();
        ManagedSubclassDoesNotInheritProjection();
        DecisionFollowsResolver();
        ResolverGetsTheRequestedTypeOnce();
        NullPageTypeRefusedWithoutAsking();
        ThrowingResolverCountsAsUnresolvable();
        FatalExceptionsPropagate();
        NullResolverRejected();
        MessageNamesTheType();
        MessageRedirects();
        MessageFallsBackToName();
    }

    // ── 1. 投影类型自己就能解析 ─────────────────────────────────────

    private static void ProjectedTypeResolvesWithoutAskingResolver()
    {
        var consulted = false;

        // 打标类型住在原生类型系统里，MetadataAPI 不问任何托管提供程序就能找到它。
        // 实测（F3）问 Application.Current 拿到的却是 null——拿那个 null 当拒绝依据，
        // 就会把今天能成的导航判死（官方 :38-41 正是这条理由）。
        var result = FrameNavigation.CanResolvePageType(
            typeof(ProbeFrameProjectedLike),
            _ => { consulted = true; return null; });

        // 前置事实：这个壳真的带闸门读的那个特性，否则"放行"是白给的。
        Program.Check(
            "打标类确实带 WindowsRuntimeTypeAttribute（壳成立才有对照价值）",
            typeof(ProbeFrameProjectedLike)
                .IsDefined(typeof(global::WinRT.WindowsRuntimeTypeAttribute), inherit: false));
        Program.Check("投影类型直接放行（官方 :53 那条特性判据）", result);
        Program.Check("且没有去问解析器（官方 :38-41 的理由）", !consulted);
    }

    private static void ManagedSubclassDoesNotInheritProjection()
    {
        // 官方 :60-63 这两条原样搬：基类查得到、子类查不到（都按 inherit: false 问）。
        Program.Check(
            "打标基类带那个特性（官方 :60-61）",
            typeof(ProbeFrameProjectedLike)
                .IsDefined(typeof(global::WinRT.WindowsRuntimeTypeAttribute), inherit: false));
        Program.Check(
            "子类自己不带那个特性（官方 :62-63 那条的同形判据）",
            !typeof(ProbeFrameManagedSubclass)
                .IsDefined(typeof(global::WinRT.WindowsRuntimeTypeAttribute), inherit: false));

        // ── 以下三条是官方没有的，钉的是本文件头注释里那条被现读纠正的口径 ──
        // 官方 :57-59 说"flag 写成 true 就放行子类"。按 WinRT.Runtime.dll 里那句
        // [AttributeUsage(..., Inherited = false)]，子类即使按 inherit: true 问也查不到 ⇒
        // 这一条为 true 就是那句反事实不成立的直接证据（也是本轮哨兵跑红时发现的事实）。
        Program.Check(
            "子类按 inherit: true 问同样查不到 ⇒ 闸门不靠这个 flag 承重（特性的 " +
            "AttributeUsage.Inherited = false 才是挡住它的那句话）",
            !typeof(ProbeFrameManagedSubclass)
                .IsDefined(typeof(global::WinRT.WindowsRuntimeTypeAttribute), inherit: true));

        // 上一条的正对照：换成 Inherited = true 的特性，子类按 inherit: true 就必须查得到。
        // 少了这组，"查不到"可能是"链根本没走"，前一条就白钉。
        Program.Check(
            "对照①：Inherited = true 的特性，子类按 inherit: true 查得到（证明链会走）",
            typeof(ProbeInheritableMarkerSubclass)
                .IsDefined(typeof(ProbeInheritableMarkerAttribute), inherit: true));
        Program.Check(
            "对照②：同一对类型按 inherit: false 查不到（证明 flag 真的有用，只是用不上这个特性）",
            !typeof(ProbeInheritableMarkerSubclass)
                .IsDefined(typeof(ProbeInheritableMarkerAttribute), inherit: false));

        var consulted = false;
        var result = FrameNavigation.CanResolvePageType(
            typeof(ProbeFrameManagedSubclass),
            _ => { consulted = true; return null; });

        // 落到解析器，而解析器的"不"算数（官方 :65-71）。
        Program.Check("托管子类会落到解析器（没被继承来的特性提前放行）", consulted);
        Program.Check("解析器说不 → 拒绝", !result);
    }

    // ── 2. 决策缝 ──────────────────────────────────────────────────

    private static void DecisionFollowsResolver()
    {
        var pageType = typeof(ProbePage);

        // 同一输入、两个解析器只差返回值：判据必须跟着解析器走，不是跟着输入写死。
        // 哪天这函数把结论硬编码了，这两条就会失去差异（官方 :78-91 的差分设计）。
        var refused = FrameNavigation.CanResolvePageType(pageType, static _ => null);
        var allowed = FrameNavigation.CanResolvePageType(pageType, static _ => new object());

        Program.Check("解析器给 null → 拒", !refused);
        Program.Check("解析器给对象 → 放行", allowed);
        Program.Check("两者必须不同判（差分对照）", refused != allowed);
    }

    private static void ResolverGetsTheRequestedTypeOnce()
    {
        var seen = new List<Type>();
        FrameNavigation.CanResolvePageType(typeof(ProbePage), t => { seen.Add(t); return new object(); });

        Program.Expect("只问一次", 1, seen.Count);
        Program.Check("问的就是那个类型本身（不是缓存或替换过的）",
            seen.Count == 1 && seen[0] == typeof(ProbePage));
    }

    private static void NullPageTypeRefusedWithoutAsking()
    {
        var consulted = false;
        var result = FrameNavigation.CanResolvePageType(null, _ => { consulted = true; return new object(); });

        Program.Check("pageType 为 null 直接拒", !result);
        Program.Check("且不去问解析器（官方 :50）", !consulted);
    }

    private static void ThrowingResolverCountsAsUnresolvable()
    {
        var consulted = false;

        // 坏掉的第三方提供程序必须降级成"被报告的导航失败"，绝不能变成
        // "照样调 Navigate"引来的访问违例。"答不了"和"答不"在这里是同一个判，
        // 因为它们担的是同一个风险（官方 :43-45）。
        var result = FrameNavigation.CanResolvePageType(
            typeof(ProbePage),
            _ => { consulted = true; throw new InvalidOperationException("provider is broken"); });

        Program.Check("解析器被问到过（异常前确实调了）", consulted);
        Program.Check("解析器抛异常 = 解析不了（宽捕获那条臂）", !result);
    }

    private static void FatalExceptionsPropagate()
    {
        // OOM 与 StackOverflow 是刻意留出来不接的两条例外（官方 :55-70 的过滤器写法）。
        // 进程内能测的只有 OOM：StackOverflowException 一抛进程就没了，
        // 官方那一条同样只测 OOM——缺的那半边在这里明写，不谎称覆盖。
        Program.Throws<OutOfMemoryException>(
            "OOM 外传（fail-safe 默认值不值得换掉一次无法继续的状态）",
            () => FrameNavigation.CanResolvePageType(typeof(ProbePage), _ => throw new OutOfMemoryException()));
    }

    private static void NullResolverRejected()
        => Program.Throws<ArgumentNullException>(
            "解析器为 null 直接抛（官方 :49 的前置校验）",
            () => FrameNavigation.CanResolvePageType(typeof(ProbePage), null!));

    // ── 3. 拒绝话术 ────────────────────────────────────────────────
    //
    // 这段是"拒绝而不崩"这件事的全部用户价值，所以钉住而不是留给散文。
    // 一句"解析不了"只会让读者去找"怎么让 Frame 能用"，而正确答案是别再用它导航。

    private static void MessageNamesTheType()
    {
        var message = FrameNavigation.BuildUnresolvableMessage(typeof(ProbePage));

        Program.Check("话术里点名被拒的类型",
            message.Contains(typeof(ProbePage).FullName!, StringComparison.Ordinal));

        // 差分：换个类型必须换个话术，否则那个名字是硬编码进去的常量。
        Program.Check("换个类型话术就变（名字真是插值进去的）",
            message != FrameNavigation.BuildUnresolvableMessage(typeof(ProbeOtherPage)));
    }

    private static void MessageRedirects()
    {
        var message = FrameNavigation.BuildUnresolvableMessage(typeof(ProbePage));

        // 引路才是重点：三条指向缺一条，路标就退化成死胡同（官方 :168-172）。
        Program.Check("指向 UseNavigation", message.Contains("UseNavigation", StringComparison.Ordinal));
        Program.Check("指向 NavigationHost", message.Contains("NavigationHost", StringComparison.Ordinal));
        // 还得说清"为什么 Frame 失败"，否则读者判断不了自己那个带 .xaml 的页面会不会成。
        Program.Check("点出 .xaml 这条判据", message.Contains(".xaml", StringComparison.Ordinal));
        // 我们这侧多钉一条：把后果写明白（0xc0000005），因为"崩"才是这条闸门存在的理由。
        Program.Check("写明白硬导航的后果是访问违例",
            message.Contains("0xc0000005", StringComparison.Ordinal));
    }

    private static void MessageFallsBackToName()
    {
        // 泛型参数的 FullName 是 null，而 UWP 的元数据查找就按 FullName 走——
        // 输入本身确实解析不了，但话术还得指认出点东西（官方 :176-187）。
        var openGeneric = typeof(ProbeOpenGenericPage<>).GetGenericArguments()[0];
        Program.Check("前置事实：泛型参数的 FullName 为 null", openGeneric.FullName is null);

        var message = FrameNavigation.BuildUnresolvableMessage(openGeneric);

        Program.Check("退回 Name 指认", message.Contains(openGeneric.Name, StringComparison.Ordinal));
        // 盯住那个裸的 ''：只插 FullName 就会打出一对空引号。
        Program.Check("不出现空引号", !message.Contains("''", StringComparison.Ordinal));
    }
}
