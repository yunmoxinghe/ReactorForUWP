using System;

// ════════════════════════════════════════════════════════════════════════
//  官方出处：microsoft-ui-reactor/src/Reactor/Hosting/FrameNavigation.cs（全 153 行）。
//  这一族是"照搬"而不是"对齐"：判据、宽捕获的形状、拒绝话术的三条指向都逐条对着
//  官方行号实现，因为我们实测过——UWP 上那两条致命路径一模一样（见下面 F1/F6）。
//
//  【文件切分：与官方唯一的结构偏离】
//  官方把四个成员放在同一个文件里，因为它的无头测试工程本身引得到 Microsoft.UI.Xaml。
//  我们这边不行：tests/Reactor.Core.Tests 是"裸 net10.0-windows + 无 NuGet 依赖"，
//  那里连 Windows.UI.Xaml.Controls 都没有（2026-10-21 实测：链整份文件报
//  CS0234 命名空间"Windows.UI.Xaml"中不存在类型或命名空间名"Controls"/"Application"，
//  而同一个工程里 global::WinRT.WindowsRuntimeTypeAttribute 是能编的——缺的是 XAML 投影，
//  不是 WinRT 运行时）。
//  所以按"要不要 XAML 投影"切成两份：
//    · 本文件 = 决策缝（CanResolvePageType / BuildUnresolvableMessage），只用 System，
//      能被无头工程 Link 进来**真跑**——这正是官方把决策做成委托缝的目的（:30-32）。
//    · FrameNavigationHost.cs = 宿主半（CurrentApplicationResolver / TryNavigate），
//      签名里要 Frame 与 Application，只由库工程编译 + 真机探针保证。
//  行为面零偏离：两个文件、同一个 internal static class（partial），成员名单与官方一致。
// ════════════════════════════════════════════════════════════════════════

namespace Microsoft.UI.Reactor.Hosting;

/// <summary>
/// 框架做的每一次 <c>Frame.Navigate</c> 的唯一入口
/// （<see cref="FrameElement"/> 与 <c>XamlPageElement</c> 都走这里）。
/// </summary>
/// <remarks>
/// <para>
/// <b>为什么要这道闸门（官方 <c>:11-16</c> 的断言，UWP 侧本轮现读实测为真）</b>：
/// 把一个 XAML 元数据链解析不了的类型交给 <c>Frame.Navigate</c>，WinRT 会在原生层
/// 解引用它拿到的那个 null，于是<b>进程直接以 0xc0000005 结束</b>——不是托管异常，
/// <c>catch (Exception)</c> 抓不到，<c>NavigationFailed</c> 也不会响。
/// 2026-10-21 用 <c>UwpApp/FrameNavProbePage.cs</c> 在本机测到（跑法 <c>diag-frame-nav.ps1</c>）：
/// </para>
/// <list type="table">
/// <item>
/// <term>F1</term>
/// <description><c>Frame.Navigate(typeof(纯代码 Page))</c> 崩溃；故障模块 <c>coreclr.dll</c>、
/// 偏移两次跑分完全一致（0x3596cf），调用栈 <c>ABI.Windows.UI.Xaml.Controls.INavigateMethods.Navigate</c>
/// → <c>Frame.Navigate(Type)</c>；崩在 <c>Navigating</c> 已经响过之后（那时 <c>SourcePageType</c>
/// 还是 null），所以事件订阅救不了它。</description>
/// </item>
/// <item>
/// <term>F2</term>
/// <description>投影类型自己带 <c>WinRT.WindowsRuntimeTypeAttribute</c>（<c>Page</c> /
/// <c>Border</c> / MUX <c>NavigationView</c> 都 <c>winrtAttrSelf=true</c>），应用里声明的
/// <c>Page</c> 子类<b>不带</b> ⇒ 第一条判据把它们分得开。
/// <b>但这里有一处本轮现读推翻的说法要纠正</b>：本轮头一版写的是"沿继承链能查到
/// ⇒ 官方 <c>:51-53</c> 那句 <c>inherit: false</c> 是承重的"，错了两次——
/// 探针那个 <c>winrtAttrInherited=true</c> 列是<b>手写 <c>GetCustomAttributesData()</c> 沿链扫</b>
/// 出来的，而这种扫法不看 <c>AttributeUsage</c>；拿 <c>ilspycmd</c> 读
/// <c>WinRT.Runtime.dll</c>（10.0.26100.57）现读到的声明是
/// <c>[AttributeUsage(Class|Struct|Enum|Interface|Delegate, Inherited = false, AllowMultiple = false)]</c>，
/// 于是 <c>IsDefined(attr, inherit: true)</c> 在纯代码子类上<b>照样是 false</b>
/// （无头哨兵 <c>FrameNavigationGuardTests</c> 就是把它钉成断言才发现的）。
/// 结论：<c>inherit: false</c> 照官方逐字保留、方向也<b>对</b>，但它是<b>防御性正确</b>而不是
/// "写成 true 就把闸门拆了"——真正拦住纯代码页的是特性自己那句 <c>Inherited = false</c>，
/// 加上第二条判据（问解析器，见 F3）。两处"查特性"的落点不是同一回事，这条与
/// 项目记忆里那族坑同类。</description>
/// </item>
/// <item>
/// <term>F3</term>
/// <description>我们的 <c>UwpApp.App</c>（纯 C#、工程里一个 <c>.xaml</c> 都没有）确实实现了
/// <c>IXamlMetadataProvider</c>，而 <c>GetXamlType(typeof(Page))</c> 返回 <b>null</b>——
/// 正是官方 <c>:36-39</c> 警告的那个形状："问 <c>Application.Current</c> 拿不到，
/// 可导航本来是能成的"。所以第一条判据必须排在问解析器<b>前面</b>。
/// 同一发里 <c>GetXamlType(MUX NavigationView)=true</c> ⇒ 解析器那一条分支在 UWP 也是活代码。</description>
/// </item>
/// <item>
/// <term>F6</term>
/// <description>能解析但不是 <c>Page</c> 的目标（<c>Border</c>）：<c>Navigating</c> 先响，
/// 接着一发 <c>NullReferenceException 0x80004003</c> <b>直接从 <c>Navigate</c> 里抛出来</b>，
/// <c>NavigationFailed</c> 不响，回退栈没变 ⇒ 官方 <c>:112-129</c> 那条宽捕获在 UWP
/// 不只是"合理"，是唯一能把这次失败变成可诊断信息的路。</description>
/// </item>
/// <item>
/// <term>F8</term>
/// <description>UWP 的 <c>Frame</c> <b>没有 <c>NavigationStarting</c> 事件</b>：真机读到的事件名单是
/// <c>Navigated, Navigating, NavigationFailed, NavigationStopped, …</c>（<c>frame-nav-probe.ndjson</c>
/// 的 <c>api_shape</c> 行），编译期那条 CS1061 是同一件事的第二份证据。
/// 官方订的三条（<c>Element.cs:7575-7593</c> 的三个 <c>HandCodedEvent</c>）正好全在 ⇒ 这一族能同形。
/// 想在"导航开始前"拦一手只能用 <c>Navigating</c> 加它那个可写的 <c>Cancel</c>（F5）。</description>
/// </item>
/// <item>
/// <term>F9</term>
/// <description><b>只写 <c>Frame.SourcePageType</c> 依赖属性不产生导航</b>：写之前
/// <c>backStack=2 canGoBack=true</c>，赋值返回正常，写完仍 <c>backStack=2</c>，
/// <b>事件一行都没多</b>（同一次运行里 seq 28 → 30 → 31）。
/// 所以官方把 <c>SourcePageType</c> 做成 mount-only（<c>Element.cs:7487-7493</c>：导航写在
/// <c>AfterChildrenMount</c>，因为 descriptor 的 prop 写发生在事件订阅之前），
/// 我们照搬；官方画廊重新导航靠 <c>.WithKey($"frame-{navTick}")</c> 换键重挂
/// （<c>FrameNavigationPage.cs:61-68</c>），不是靠再写一次 DP。</description>
/// </item>
/// </list>
/// <para>
/// 编号 F4（三个 <c>Navigate</c> 重载）、F5（<c>Navigating</c> 的 <c>Cancel</c> 可写）、
/// F7（<c>Navigate(typeof(Page), null)</c> 之后 <c>Navigated</c> 读到的 <c>Parameter</c> 仍是 null）
/// 记在 <c>FrameNavigationHost.cs</c> 的对应实现处，证据同样出自 <c>api_shape</c> 那一行。
/// 九条的总表（含每条落在哪个文件哪一行）见 <c>docs/parity/api-gap.md</c> §24.7。
/// </para>
/// <para>
/// <b>我们同样不打算让纯代码页变得可解析</b>（官方 <c>:18-25</c> 的口径，理由在 UWP 一条不减）：
/// 替应用伪造 XAML 元数据会破坏"零 XAML 依赖"这个目标，而且补了元数据也只成功一半——
/// <c>PageStackEntry::PrepareContent</c> 里那记 <c>IPage</c> 硬转、无参构造激活、
/// 以及没有可扩展点这三条约束都还在。框架内的导航请用 <c>UseNavigation&lt;TRoute&gt;</c> +
/// <c>NavigationHost</c>；<c>Frame</c> 是留给"本来就有 .xaml 页面"的应用互操作用的。
/// </para>
/// </remarks>
internal static partial class FrameNavigation
{
    /// <summary>
    /// 纯决策缝：<c>pageType</c> 能不能被 XAML 元数据链当成导航目标？
    /// 形参写成委托而不是 <c>IXamlMetadataProvider</c>，为的是让无头测试也能跑这条判据
    /// （无头环境造不出 WinRT 对象）。对齐官方 <c>:47-71</c>。
    /// </summary>
    /// <remarks>
    /// 可解析有两条路，第一条最容易被漏（官方 <c>:34-41</c>）：<b>WinRT 投影类型</b>
    /// （带 <c>WindowsRuntimeTypeAttribute</c> 的那些，<c>Windows.UI.Xaml.Controls.Page</c> 就是）
    /// 住在原生类型系统里，<c>MetadataAPI</c> 不查任何托管提供程序就能找到它；
    /// 反过来问 <c>Application.Current</c> 拿到的却是 null（F3 实测就是这个）。
    /// 要是拿那个 null 当拒绝依据，就会把今天能成的导航判死。
    /// 其余都是托管类型，除非生成的 <c>XamlTypeInfo</c> 把它发布出去，原生侧看不见——
    /// 那正是问解析器的意思。
    /// <para>
    /// 解析器<b>抛异常也算解析不了</b>：坏掉的第三方提供程序必须降级成"被报告的导航失败"，
    /// 绝不能变成"照样调 <c>Navigate</c>"引来的访问违例。
    /// </para>
    /// </remarks>
    internal static bool CanResolvePageType(Type? pageType, Func<Type, object?> resolveXamlType)
    {
        ArgumentNullException.ThrowIfNull(resolveXamlType);
        if (pageType is null) return false;

        // 逐字照官方 :51-52 保留 inherit: false。方向对：应用里 `class MyPage : Page` 绝不能
        // 从投影基类继承到这个特性，否则每个纯代码页都"看着能解析"，于是又回到本类存在的理由——
        // 那记访问违例。但<b>别把它读成"改成 true 就漏"</b>（本轮 F2 现读纠正，详见上面那段）：
        // 特性自身声明了 Inherited = false，所以两个值在当前依赖面上<b>算出来是同一个结果</b>；
        // 拦住了纯代码页的是那条声明 + 下面那条解析器判据，不是这里的 flag。
        // 保留 false 是因为它不依赖第三方特性的声明习惯——哪天换个带 Inherited = true 的特性，
        // 这里已经是对的。
        if (pageType.IsDefined(typeof(global::WinRT.WindowsRuntimeTypeAttribute), inherit: false)) return true;

        try { return resolveXamlType(pageType) is not null; }
        // 这里是<b>故意的宽捕获</b>，不是没收窄：异常过滤器仍然编译成 CatchType 为空的
        // IL filter 区域，所以除了两条致命例外，什么都接。官方 :55-70 论证过为什么不该换成
        // 类型清单——"照原样继续走"才是需要外传异常的场景，而这里两条臂的结果都是拒绝导航，
        // 外传换不来正确性，只多赔一次崩溃。期望会抛的是 WinRT 边界上的 COMException、
        // 手写提供程序抛的 InvalidOperationException / ArgumentException、
        // 程序集加载不了抛的 TypeLoadException / FileNotFoundException；
        // 但让它们等价的是"结果相同"，不是"名单列全了"。
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException) { return false; }
    }

    /// <summary>
    /// 拒绝话术。它的职责是<b>引路</b>，不只是报告（官方 <c>:132-152</c>）：
    /// 绝大多数情况是"在 Reactor 应用里写了个纯代码 Page"，答案不是"让 Frame 更努力"，
    /// 而是"你用错了导航系统"。
    /// </summary>
    /// <remarks>
    /// internal 而不是 private：无头测试要钉住这三条指向（<c>UseNavigation</c> /
    /// <c>NavigationHost</c> / <c>.xaml</c>），把引路标删了只会悄悄退化成一条死胡同。
    /// </remarks>
    internal static string BuildUnresolvableMessage(Type pageType)
    {
        // 泛型参数与某些构造类型的 FullName 是 null，而 UWP 的解析就按 FullName 查
        // ——所以这里要打印一个"认得出来"的名字，不是空串（官方 :139-141）。
        var name = pageType.FullName ?? pageType.Name;
        return $"已拒绝导航到 '{name}'：UWP 的 XAML 元数据链解析不了这个类型，" +
               "而硬把解析不了的类型交给 Frame.Navigate 不会抛托管异常，进程会以" +
               "访问违例（0xc0000005）直接结束。" +
               "Frame 是给'本来就有 .xaml 文件'的页面做互操作用的——XAML 编译器会把那些页面" +
               "生成进宿主的元数据里，所以能解析；只在 C# 里声明的 Page 不在那份元数据中，" +
               "导航不到。Reactor 应用内部的导航请用 UseNavigation<TRoute> 配 NavigationHost，" +
               "它不需要 XAML、不需要 Page 子类、也不需要无参构造。" +
               "若要坚持用 Frame，请给这个页面在本工程里补一个 .xaml 文件。";
    }
}
