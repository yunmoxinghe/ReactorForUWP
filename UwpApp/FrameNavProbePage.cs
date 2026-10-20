// Frame 导航探针：把"UWP 的 Frame.Navigate 到底能导航到什么、失败长什么样"一次问清。
//
// 为什么必须先跑它再写代码：官方那一族的核心不是 Frame 本身，而是
// <c>FrameNavigation.CanResolvePageType</c> 这道闸门（<c>src/Reactor/Hosting/FrameNavigation.cs:47-71</c>）。
// 闸门存在的理由是它 <c>:11-16</c> 那句话——"导航到元数据链解析不了的类型会在原生 WinUI 里
// 以 access violation 终结进程，不是托管异常，谁都 catch 不住"。
// 那句话在 WinUI 3 上是不是事实、在 UWP 上又是不是事实，源码和 winmd 都答不了：
// 只有真导航一次才知道。两种答案对应两种做法，谁也不许先验：
//   · UWP 也"解析不了就炸" ⇒ 闸门照搬，且要先证 UWP 有没有那两条判据（投影特性 / IXamlMetadataProvider）。
//   · UWP 对纯 C# 的 Page 子类压根能导航 ⇒ 照搬闸门就是"把官方为 WinUI3 打的补丁当成普适真理"，
//     会把本来能用的导航拒掉，还得给那条 redirect 消息另写一版。
//
// 取证纪律（与 EnvHooksLabPage 同一条）：每做一件事先落一行 begin、做完再落一行 result，
// <c>File.AppendAllText</c> 每次开合句柄。进程若被导航打死，最后一行 begin 就是凶手名字。
// 页面对"是否已经在跑"用 static 守卫：进出这一页多次也只跑一轮，免得日志混在一起。
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;
using WuControls = Windows.UI.Xaml.Controls;
using WuNav = Windows.UI.Xaml.Navigation;
using MuxControls = Microsoft.UI.Xaml.Controls;

namespace UwpApp;

/// <summary>
/// 探针页：纯原生（不经 Reactor handler），因为要量的是平台 <see cref="WuControls.Frame"/> 自己。
/// </summary>
/// <remarks>
/// 与 <c>RawRadioLabPage</c> 同一类做法：控件自己 new、事件自己挂。这里刻意不用我们库里的
/// <c>Frame(...)</c> 元素——那个元素永远导航到 <c>typeof(Page)</c> 再把元素树塞进
/// <c>Page.Content</c>（<c>Handlers.Template.cs:1430</c>），拿它测"导航到任意页面类型"是测不到的。
/// </remarks>
public sealed class FrameNavProbePage : Component
{
    /// <summary>取证文件：<c>LocalState\frame-nav-probe.ndjson</c>。</summary>
    private static string EvidencePath => Path.Combine(
        Windows.Storage.ApplicationData.Current.LocalFolder.Path, "frame-nav-probe.ndjson");

    private static WuControls.Frame? _frame;
    private static WuControls.TextBlock? _status;

    /// <summary>阶段游标：0 = 静态面，1..N = 各次导航，N+1 = 收尾。</summary>
    private static int _stage;

    private static Windows.UI.Xaml.DispatcherTimer? _timer;
    private static bool _started;
    private static int _eventSeq;

    /// <summary>
    /// 候选导航目标，顺序即执行顺序。
    /// </summary>
    /// <remarks>
    /// <b>顺序是有讲究的：会把进程打死的那几发必须排在最后。</b>首轮实测（2026-10-21，
    /// 读数在本文件末尾的结论块里）就是这么翻车的：<c>navigate:ManagedOnlyPage</c> 排在第 2 发，
    /// 它当场把进程打死，后面 5 发一个都没跑成。所以现在的排法是
    /// "全部落在投影类型上的安全发在前，两发纯 C# 页面的致命发在后"。
    /// <para>
    /// 两发致命发的相对顺序也定了：无参构造缺失那一发排前面——如果它先炸，说明
    /// 死因是"元数据解析"而不是"构造器激活"（官方 <c>FrameNavigation.cs:20-21</c> 把
    /// 无参构造列为第三条独立约束，这条区分就是给它的答案）。
    /// </para>
    /// </remarks>
    private static readonly (string Label, Func<object?> Run)[] Stages =
    {
        ("navigate:Page(投影基类·我们库天天用的那一发)",
            () => Call(() => _frame!.Navigate(typeof(WuControls.Page)))),
        ("navigate:Page + 参数(2 参重载)",
            () => Call(() => _frame!.Navigate(typeof(WuControls.Page), "参数X"))),
        ("navigate:Page + 显式 null(2 参重载·官方 :105-109 说该走 1 参)",
            () => Call(() => _frame!.Navigate(typeof(WuControls.Page), null!))),
        ("navigate:Border(投影类型但不是 Page)",
            () => Call(() => _frame!.Navigate(typeof(WuControls.Border)))),
        ("dp:Frame.SourcePageType=Page(改 DP 而非调 Navigate)",
            () => Call(() => _frame!.SourcePageType = typeof(WuControls.Page))),
        ("goBack:Frame.GoBack()",
            () => Call(() => _frame!.GoBack())),
        ("navigate:NoParameterlessCtorPage(纯 C# + 无参构造缺失)",
            () => Call(() => _frame!.Navigate(typeof(FrameProbeNoParameterlessCtorPage)))),
        ("navigate:ManagedOnlyPage(纯 C# 的 Page 子类·首轮已证实致命)",
            () => Call(() => _frame!.Navigate(typeof(FrameProbeManagedOnlyPage)))),
    };

    /// <summary>
    /// 前 6 发是安全发（投影类型 / 改 DP / GoBack），跑完它们就落 <c>probe_done</c>；
    /// 后 2 发是<b>预期把进程打死</b>的取证发，永远不会有配对的 <c>result</c>——
    /// 那正是它们的结论（也是移植过来的那道闸门存在的理由）。
    /// </summary>
    /// <remarks>
    /// 这个数与 <see cref="Stages"/> 的排法绑在一起：把致命发插到中间、或给安全发加发而不改这里，
    /// 脚本那边等 <c>probe_done</c> 的语义就错了（要么提前要么永远等不到）。
    /// </remarks>
    private const int SafeStageCount = 6;

    public override Element Render() => Native(BuildTree);

    private static WuControls.StackPanel BuildTree()
    {
        var panel = new WuControls.StackPanel { Spacing = 8 };

        panel.Children.Add(new WuControls.TextBlock
        {
            Text = "Frame 导航探针（W3.3 前置实测）：跑完看 LocalState\\frame-nav-probe.ndjson",
            TextWrapping = Windows.UI.Xaml.TextWrapping.Wrap,
        });

        _status = new WuControls.TextBlock { Text = "准备中…", TextWrapping = Windows.UI.Xaml.TextWrapping.Wrap };
        panel.Children.Add(_status);

        // Frame 必须真的在可视树里：官方是在 AfterChildrenMount 之后才导航的
        // （<c>Element.cs:7572-7576</c> 的注释说明为什么不能更早——prop 写在订阅之前，
        // 首个导航的三个事件一个都收不到）。脱离树导航不是官方走的那条路。
        _frame = new WuControls.Frame { Width = 420, Height = 260 };
        panel.Children.Add(_frame);

        panel.Loaded += (_, _) => StartOnce();
        return panel;
    }

    private static void StartOnce()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        WireFrameEvents(_frame!);

        _timer = new Windows.UI.Xaml.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _timer.Tick += (_, _) => Step();
        _timer.Start();
    }

    private static void Step()
    {
        if (_stage == 0)
        {
            RecordStaticSurface();
            _stage++;
            SetStatus("静态面已记，开始导航序列");
            return;
        }

        var index = _stage - 1;

        // probe_done 落在**最后一发安全发之后**，不等全部跑完：
        // 剩下的都是预期把进程打死的取证发，等它们配对等于永远等不到
        // （本轮实测：两次跑都因此白等满超时，脚本的 $done 恒 false）。
        // 致命发的结论由"begin 有没有配对 result"给出，脚本红线 R6 钉的就是这个。
        if (index == SafeStageCount)
        {
            RecordDone();
        }

        if (index >= Stages.Length)
        {
            _timer?.Stop();
            RecordDone();
            SetStatus("探针完成：" + Stages.Length + " 个阶段，详见 frame-nav-probe.ndjson");
            return;
        }

        var (label, run) = Stages[index];
        Record("begin", label);
        var outcome = run();
        Record("result", label + " ⇒ " + outcome);
        Record("frame_state", "content=" + Describe(_frame?.Content)
            + " canGoBack=" + Low(_frame?.CanGoBack ?? false)
            + " backStack=" + _frame?.BackStackDepth);

        _stage++;
        SetStatus($"{index + 1}/{Stages.Length} {label}\n{outcome}");
    }

    private static bool _doneRecorded;

    /// <summary>只落一次的完成标记（幂等：致命发全崩在预期里时这里也可能被走到两回）。</summary>
    private static void RecordDone()
    {
        if (_doneRecorded)
        {
            return;
        }

        _doneRecorded = true;
        Record("probe_done",
            $"safeStages={SafeStageCount}/{Stages.Length}；其后 {Stages.Length - SafeStageCount} 发是预期致命发，"
            + "崩掉进程就是它们的结论，不要求配对 result");
    }

    /// <summary>调一发导航：托管异常照样收得住就收住，收不住（进程被打死）由 begin 行留名。</summary>
    private static string Call(Action action)
    {
        try
        {
            action();
            return "调用返回正常";
        }
        catch (Exception ex)
        {
            return "抛出 " + ex.GetType().Name + " 0x" + ex.HResult.ToString("X8", null)
                + " | " + OneLine(ex.Message);
        }
    }

    /// <summary>
    /// 三个导航事件全订阅上，每条都记一行——事件的"有没有、顺序、参数"是这一族能不能同形的判据。
    /// </summary>
    private static void WireFrameEvents(WuControls.Frame frame)
    {
        // UWP 的 Frame <b>没有 NavigationStarting</b>（这一发是编译期给的证据：CS1061），
        // 只有 Navigating / Navigated / NavigationFailed / NavigationStopped 四个——
        // 官方订的那三条（<c>Element.cs:7575-7593</c>）正好全在。完整名单记进 api_shape 那一行。
        frame.Navigating += (_, e) =>
            Record("evt", $"Navigating source={Name(e.SourcePageType)} param={Describe(e.Parameter)} "
                + $"mode={e.NavigationMode} cancel={Low(e.Cancel)}");
        frame.Navigated += (_, e) =>
            Record("evt", $"Navigated source={Name(e.SourcePageType)} param={Describe(e.Parameter)} "
                + $"mode={e.NavigationMode} content={Describe(e.Content)}");
        frame.NavigationFailed += (_, e) =>
            // "有没有 Handled 可写"这件事看 api_shape 那一行的属性清单（那里是静态列的，
            // 不靠反射拿实例），这里只报失败的类型与消息。
            Record("evt", $"NavigationFailed source={Name(e.SourcePageType)} "
                + $"ex={e.Exception?.GetType().Name} msg={OneLine(e.Exception?.Message ?? "-")}");
        frame.NavigationStopped += (_, _) => Record("evt", "NavigationStopped");
    }

    /// <summary>
    /// 静态面：闸门那两条判据在 UWP 上到底成不成立，加上三个 API 形状。
    /// </summary>
    /// <remarks>
    /// <b>两条判据各测两个落点，因为它们不等价</b>（这一条本轮自己踩过）：
    /// 官方闸门用的是 <c>IsDefined(typeof(WinRT.WindowsRuntimeTypeAttribute), inherit: false)</c>
    /// （<c>FrameNavigation.cs:51-53</c>），而 <c>IsDefined</c> 会尊重特性自己的
    /// <c>AttributeUsage.Inherited</c>；<c>GetCustomAttributesData()</c> 逐层扫链则<b>不</c>尊重，
    /// 它只回答"链上有没有这个全名"。早先这里只记了手动扫链的数，
    /// 于是"子类 winrtAttrInherited=true"被读成了"inherit:false 在挡东西"——
    /// 那个推论是错的，两列都得看，而闸门真正用的是 IsDefined 那一列。
    /// <para>
    /// 特性类型现在是<b>确定能引</b>的（库工程与无头测试工程都编得过它，它随
    /// <c>microsoft.windows.sdk.net.ref</c> 的 WinRT.Runtime.dll 一起来，
    /// 不需要 <c>UseUwp</c>），所以这里不再绕开它。
    /// </para>
    /// </remarks>
    private static void RecordStaticSurface()
    {
        var app = Windows.UI.Xaml.Application.Current;
        var appIsProvider = app is Windows.UI.Xaml.Markup.IXamlMetadataProvider;
        Record("app_metadata_provider",
            $"app={app?.GetType().Name ?? "null"} isIXamlMetadataProvider={Low(appIsProvider)} "
            + $"providerType={(appIsProvider ? app!.GetType().FullName : "-")}");

        // 这个特性声明成 Inherited=false ⇒ 托管子类无论 inherit 传什么都不该被判成"投影类型"。
        // 记下来是为了把"我们的 inherit:false 与官方同形"和"这条在本平台上是不是承重"
        // 分成两件事说——同形是事实，承重要另证。
        var usage = typeof(WinRT.WindowsRuntimeTypeAttribute)
            .GetCustomAttributes(typeof(AttributeUsageAttribute), false)
            .Cast<AttributeUsageAttribute>()
            .FirstOrDefault();
        Record("winrt_attr_usage",
            "type=" + typeof(WinRT.WindowsRuntimeTypeAttribute).Assembly.GetName().Name
            + " Inherited=" + (usage is null ? "无 AttributeUsage" : Low(usage.Inherited))
            // 属性名是 ValidOn（AttributeUsageAttribute 没有 AttributeTargets 这个属性，
            // 实测 CS1061）；构造函数里那个位置参数也叫 ValidOn。
            + " targets=" + (usage?.ValidOn.ToString() ?? "-"));

        // 直接把**移植过来的闸门本体**问一遍。上面那些读数都是"判据成不成立"的证据，
        // 但这一行才是"我们的库能不能用这条路径"的答案：CanResolvePageType 走的就是
        // FrameNavigation.cs 里那条 IsDefined + 解析器的组合，不导航、不会崩，纯问一句。
        // 如果它对 Page 报 false，那 SourcePageType 那条路在 UWP 上就是"接了也白接"，
        // 必须按"做不到就明说没修"处理，而不是等用户撞。
        Record("guard_verdict",
            "CanResolvePageType(Page)=" + Low(GuardVerdict(typeof(WuControls.Page)))
            + " | (Border)=" + Low(GuardVerdict(typeof(WuControls.Border)))
            + " | (MUX NavigationView)=" + Low(GuardVerdict(typeof(MuxControls.NavigationView)))
            + " | (纯代码 Page 子类)=" + Low(GuardVerdict(typeof(FrameProbeManagedOnlyPage))));

        // 五个候选类型逐个点名调用，不走数组：走数组时 trimmer 的数据流追不到
        // "这些是编译期已知的类型"（IL2072），而这一页恰恰要测的就是"类型可不可知"，
        // 所以宁可由调用点自己保证。
        RecordTypeMeta(typeof(WuControls.Page));
        RecordTypeMeta(typeof(FrameProbeManagedOnlyPage));
        RecordTypeMeta(typeof(FrameProbeDerivedFromManagedPage));
        RecordTypeMeta(typeof(WuControls.Border));
        RecordTypeMeta(typeof(MuxControls.NavigationView));

        Record("api_shape",
            "frame.Navigate 重载=" + string.Join(",",
                typeof(WuControls.Frame).GetMethods()
                    .Where(m => m.Name == "Navigate")
                    .Select(m => "(" + string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name)) + ")"))
            + " | SourcePageType DP=" + Low(WuControls.Frame.SourcePageTypeProperty is not null)
            + " | NavigationFailedEventArgs 属性=" + PropsOf(typeof(WuNav.NavigationFailedEventArgs))
            + " | NavigatingCancelEventArgs 属性=" + PropsOf(typeof(WuNav.NavigatingCancelEventArgs))
            + " | NavigationEventArgs 属性=" + PropsOf(typeof(WuNav.NavigationEventArgs))
            + " | Frame 事件=" + string.Join(",", typeof(WuControls.Frame)
                .GetEvents(BindingFlags.Public | BindingFlags.Instance).Select(e => e.Name)));
    }

    /// <summary>
    /// 一个候选类型的静态读数：投影特性（自身 / 继承链）、元数据提供方能不能解析、
    /// 是不是 <c>Page</c> 的后代、有没有无参构造、落在哪个程序集。
    /// </summary>
    /// <remarks>
    /// <b>这些读数只代表 Debug（非 AOT 发布）产物</b>：<c>PublishAot</c> 那条链上 trimmer
    /// 会影响特性与构造器的可见性，本探针没跑那一档，不许拿这里的数去替它说话。
    /// 参数上的注解按项目纪律补（模板注释原话："真需要反射时加 rd.xml 或
    /// [DynamicallyAccessedMembers]，别直接关掉它"）。
    /// </remarks>
    private static void RecordTypeMeta(
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicConstructors
            | DynamicallyAccessedMemberTypes.NonPublicConstructors)] Type type)
    {
        var app = Windows.UI.Xaml.Application.Current;
        var self = HasAttribute(type, "WinRT.WindowsRuntimeTypeAttribute", inherit: false);
        var inherited = HasAttribute(type, "WinRT.WindowsRuntimeTypeAttribute", inherit: true);

        // 闸门真正用的那两条：IsDefined 尊重 AttributeUsage.Inherited，手动扫链不尊重。
        // 只报扫链那一列就会把"链上查得到"误读成"inherit:false 在挡东西"。
        var isDefinedSelf = type.IsDefined(typeof(WinRT.WindowsRuntimeTypeAttribute), inherit: false);
        var isDefinedInherited = type.IsDefined(typeof(WinRT.WindowsRuntimeTypeAttribute), inherit: true);

        var resolvedByProvider = "无 provider";
        if (app is Windows.UI.Xaml.Markup.IXamlMetadataProvider provider)
        {
            try
            {
                // 官方 :36-39 特别警告"投影类型问托管 provider 会得到 null，但导航照样能用"，
                // 所以这一列不许单独当判据，必须与 winrtAttr 那两列并排看。
                resolvedByProvider = Low(provider.GetXamlType(type) is not null);
            }
            catch (Exception ex)
            {
                // 官方 :43-45 明写"resolver 抛异常也算解析不了"，所以这里要记抛不抛。
                resolvedByProvider = "threw:" + ex.GetType().Name;
            }
        }

        Record("type_meta",
            $"type={type.FullName} pageDerived={typeof(WuControls.Page).IsAssignableFrom(type)} "
            + $"winrtAttrSelf={Low(self)} winrtAttrInherited={Low(inherited)} "
            + $"isDefinedSelf={Low(isDefinedSelf)} isDefinedInherit={Low(isDefinedInherited)} "
            + $"GetXamlType={resolvedByProvider} paramlessCtor={Low(HasParameterlessCtor(type))} "
            + $"assembly={type.Assembly.GetName().Name}");
    }

    /// <summary>
    /// 问<b>移植过来的闸门本体</b>"这个类型能不能导航"，只问、不导航。
    /// </summary>
    /// <remarks>
    /// <c>FrameNavigation</c> 是 internal，靠 <c>Reactor.uwp.csproj</c> 里那条
    /// <c>InternalsVisibleTo=UwpApp</c> 才看得见——这条探针页因此同时是"库内部实现
    /// 被真机读过一次"的记录。
    /// </remarks>
    private static bool GuardVerdict(Type pageType) =>
        Microsoft.UI.Reactor.Hosting.FrameNavigation.CanResolvePageType(
            pageType,
            Microsoft.UI.Reactor.Hosting.FrameNavigation.CurrentApplicationResolver());

    /// <summary>公开属性清单（带可读可写标记）。只收 <c>typeof(...)</c> 字面量：
    /// 参数上的注解就是项目里"AOT 开着时反射要显式标注"那条纪律的落点。
    /// </summary>
    private static string PropsOf(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type type)
    {
        try
        {
            return string.Join(",", type
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(p => p.Name + (p.CanWrite ? "/w" : "/r")));
        }
        catch (Exception ex)
        {
            return "读不到:" + ex.GetType().Name;
        }
    }

    /// <summary>按<b>全名</b>找特性；不引用特性类型本身，免得编译期就撞平台缺失。</summary>
    private static bool HasAttribute(Type type, string attributeFullName, bool inherit)
    {
        try
        {
            var chain = new List<Type>();
            for (Type? current = type; current is not null && current != typeof(object); current = current.BaseType)
            {
                chain.Add(current);
                if (!inherit)
                {
                    break;
                }
            }

            foreach (var level in chain)
            {
                var found = level.GetCustomAttributesData()
                    .Any(a => a.AttributeType.FullName == attributeFullName);
                if (found)
                {
                    return true;
                }
            }

            return false;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool HasParameterlessCtor(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] Type type) =>
        type.GetConstructor(Type.EmptyTypes) is not null;

    private static string Name(Type? type) => type is null ? "null" : type.Name;

    private static string Describe(object? value) =>
        value is null
            ? "null"
            : value.GetType().Name + (value is string s ? "(\"" + OneLine(s) + "\")" : string.Empty);

    private static string OneLine(string text) =>
        new string(text.Select(c => c is '\r' or '\n' or '\t' ? ' ' : c).ToArray()).Trim();

    private static string Low(bool value) => value ? "true" : "false";

    private static void SetStatus(string text)
    {
        if (_status is not null)
        {
            _status.Text = text;
        }
    }

    private static void Record(string kind, string detail)
    {
        try
        {
            var line = "{\"t\":\"" + DateTime.Now.ToString("HH:mm:ss.fff") + "\""
                       + ",\"seq\":" + (++_eventSeq)
                       + ",\"evt\":\"" + kind + "\""
                       + ",\"detail\":\"" + OneLine(detail).Replace("\"", "'") + "\""
                       + "}";
            File.AppendAllText(EvidencePath, line + Environment.NewLine);
        }
        catch
        {
            // 取证写不进去就不要影响探针本身。
        }
    }
}

/// <summary>
/// 纯 C# 声明的页面（<b>没有</b> .xaml）：官方那句"absent from that metadata and cannot be
/// navigated to"（<c>FrameNavigation.cs:145-147</c>）说的就是这一类，也是这道闸门在本仓库唯一
/// 可能不需要存在的理由——本仓库三个可运行工程<b>一个 .xaml 都没有</b>（全部代码建树）。
/// <para>
/// 刻意不写 <c>sealed</c>：<see cref="FrameProbeDerivedFromManagedPage"/> 要从它往下挂一层，
/// "投影特性会不会沿继承链漏下来"这件事需要一个纯托管的中间基类才量得到。
/// </para>
/// </summary>
public partial class FrameProbeManagedOnlyPage : WuControls.Page
{
    public FrameProbeManagedOnlyPage()
    {
        Content = new WuControls.TextBlock { Text = "managed-only page 被导航到了" };
    }
}

/// <summary>
/// 挂在上面那个纯 C# 页面下面的子类：量的是"投影特性会不会沿继承链漏下来"——
/// 官方 <c>inherit: false</c> 那句"load-bearing"注释（<c>FrameNavigation.cs:51-52</c>）
/// 在 UWP 上有没有对应的东西可挡，就看这一条与它父类的读数差不差。
/// </summary>
public sealed partial class FrameProbeDerivedFromManagedPage : FrameProbeManagedOnlyPage;

/// <summary>只有带参构造的页面：官方列的第三条 Frame 约束就是"无参构造激活"（<c>:20-21</c>）。</summary>
public sealed partial class FrameProbeNoParameterlessCtorPage : WuControls.Page
{
    public FrameProbeNoParameterlessCtorPage(string tag) =>
        Content = new WuControls.TextBlock { Text = tag };
}
