using System;
using System.Collections.Generic;

namespace Reactor.Core.Tests;

/// <summary>
/// 极简测试运行器：无 NuGet 依赖，`dotnet run --project tests/Reactor.Core.Tests` 即可执行。
/// 退出码 0 = 全部通过，1 = 有失败。
/// </summary>
internal static class Program
{
    private static int _passed;
    private static readonly List<string> Failures = new();

    private static int Main()
    {
        Console.WriteLine("Reactor 核心逻辑回归测试");
        Console.WriteLine(new string('-', 60));

        // 顺序即分组：核心 hook → 上下文 → 受控属性回声 → 虚拟化身份 →
        // 真控件映射（面包屑 ItemTemplate）→ 弱键表 → 本地化键名 →
        // 重渲染批处理 → 面板重排。新增分组往这里加一行即可。
        HookTests.Run();
        ContextTests.Run();
        NavigationStackTests.Run();
        NavigationLifecycleHookTests.Run();
        NavigationHandleTests.Run();
        EchoGuardTests.Run();
        ReadyArmTests.Run();
        EchoLifetimeTests.Run();
        DiagnosticsCountersTests.Run();
        VirtualListTests.Run();
        BreadcrumbTemplateTests.Run();
        WeakTableTests.Run();
        LocalizationKeysTests.Run();
        RenderBatcherTests.Run();
        ReorderTests.Run();
        SelectionGateTests.Run();
        NavIdentityTests.Run();
        DoubleCallbackTests.Run();
        DetachedContractTests.Run();
        ListViewSelectionTests.Run();
        ToggleEchoTests.Run();
        BreadcrumbItemsTests.Run();
        RebindEchoTests.Run();
        MountOrderTests.Run();
        RangeCoerceTests.Run();
        SiblingWriteTests.Run();
        RebuildEchoTests.Run();
        EchoContractTests.Run();
        SingleSlotTests.Run();
        PropertyDriftTests.Run();
        DataSectionTests.Run();
        CoreDataFamilyTests.Run();
        // 官方 Yoga 语料（xUnit 文件从官方克隆直接链进来，678 个 [Fact]）：
        // 这是本仓库唯一一处"期望值不由我们写"的行为断言，跑法见 YogaOracleTests 的注释。
        YogaOracleTests.Run();
        ElementRefContractTests.Run();
        // 第八把尺子（sig_gap.sh）判绿的结论钉成断言：官方调用点的参数名/类型/重载。
        CallShapeTests.Run();
        FlexShapeTests.Run();
        // .Set 逃生阀：行为层真跑（SetterApplier / SilenceAll），形状层反查 handler 注册表。
        SetContractTests.Run();
        // 文本斜坡十条工厂 + 无障碍三条臂：期望值现读官方克隆，反查"声明了槽却没接线"。
        TypeRampTests.Run();
        // 引用边一族：六条无障碍成员的形状 / 双臂 / 卸载收口，期望值现读官方克隆。
        AccessibilityRefTests.Run();
        // 富文本一族：声明的旋钮两头都认（渲染 + 相等判定），哨兵自带两处变异对照。
        RichTextFamilyTests.Run();
        // Header(string) 六条：接收者集合现读官方，反查记录属性与 handler 写入点。
        HeaderFluentTests.Run();
        // 独立图标一族：形状/工厂现读官方，resolver 五族与同名消歧反查本库。
        IconFamilyTests.Run();
        // 官方名 fluent 别名三条：判的不是"名字在不在"，是"转发 + 槽只有一个写入点 + 真被读走"。
        FluentAliasTests.Run();
        // Resources 一族：五条 Set 的签名、fluent 的落点、fe.Resources 注入、挂载与更新两条接线、
        // 结构化相等的真实消费者——四件缺一件都是假闭环，期望值现读官方克隆。
        ResourceFamilyTests.Run();
        // 环境钩子一族：判方法体里那句真落点（读没读设置对象、订没订事件、纯读的有没有偷占 hook 槽位）。
        EnvironmentHookTests.Run();
        // 窗口宿主层 W2.1：接上的 17 条逐条判方法体，没接的 27 条逐条判"我们的源码里不许出现它"。
        // 成员面的账现读官方两侧，名单与实测差一条就红——不靠注释里那份清单。
        WindowHostTests.Run();
        // 应用顶栏一族 W3.1：接上的 12 个成员逐条判方法体落点 + 注册，接不到的 5 条（NoIcon /
        // AutoRefreshDragRegions / SuppressIcon / Set / WinUI TitleBar 类型名）逐条判"源码里不许出现它的声明形状"。
        // 记录面与 fluent 面现读官方两侧；模板的数与字形是抄录（见类注释那条边界）。
        TitleBarFamilyTests.Run();
        // Frame 导航闸门 W3.3：决策缝本体真跑（11 条对齐官方同名测试 + 三条元数据对照，
        // 其中那条"子类按 inherit:true 也查不到"就是本仓纠正过来的旧口径）。
        // 这一族守的不是"红"，是"判据写歪就进程 0xc0000005 消失"。
        FrameNavigationGuardTests.Run();
        // Frame 一族的【接线】哨兵（W3.3）：闸门接上没有、三条事件订解对称、
        // Handled 标在回调之前、导航 mount-only、OnNavigatedState 改名一致。
        // 这一族只能钉文本（FrameHandler 要 XAML 投影），运行期证据在真机面。
        FrameWiringContractTests.Run();
        // 反向嵌入族（XamlPageElement / XamlHostElement）：声明面逐字对官方、
        // 页面宿主过闸门、TypeKey 抢在 patch 之前，外加"官方那个 Register 入口不许出现"。
        XamlInteropContractTests.Run();
        // 命令宿主一族（CommandHost）：判作用域 → 置 Handled → 才看 IsEnabled 这一串次序、
        // 条件写 Hidden、换槽不重挂、订阅订解同名、卸载摘表。同样只能钉文本（handler 要 XAML 投影），
        // 差别是这三条判据先在官方原文上量一遍再量我们——判据在官方上不成立就等于它没在量官方。
        // "平台真的动了"那一档（焦点在里面触发、在外面不触发）只有真机面出证据。
        CommandHostContractTests.Run();
        // 内联函数组件一族（W4.1）：A 面把库那份 memo 闸门真跑一遍真值表（两侧 null / 一侧 null /
        // 长度不等 / 逐项相等 / 委托与嵌套数组），B 面现读官方把注释里引的原话逐条收回来，
        // C 面把三条闸门钉在大括号配平切出的方法体上并判「先刷 SourceElement、后写依赖基线」这两处次序，
        // D 面拿五个形状还在、语义没了的合成变体自证判据有电。
        // 运行期那一档（真重渲染次数 / hook 槽位跨轮稳定 / 卸载跑 cleanup）在真机面，这里不冒充。
        InlineComponentTests.Run();
        GalleryIndexTests.Run();

        Console.WriteLine();
        Console.WriteLine(new string('-', 60));
        Console.WriteLine($"通过 {_passed} 项，失败 {Failures.Count} 项。");

        if (Failures.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine("失败项：");
            foreach (var failure in Failures)
            {
                Console.WriteLine($"  - {failure}");
            }
        }

        return Failures.Count == 0 ? 0 : 1;
    }

    internal static void Section(string name) => Console.WriteLine($"\n[{name}]");

    internal static void Check(string name, bool ok, string? detail = null)
    {
        if (ok)
        {
            _passed++;
            Console.WriteLine($"  ok   {name}");
        }
        else
        {
            var message = detail is null ? name : $"{name} — {detail}";
            Failures.Add(message);
            Console.WriteLine($"  FAIL {message}");
        }
    }

    internal static void Expect<T>(string name, T expected, T actual)
    {
        var ok = EqualityComparer<T>.Default.Equals(expected, actual);
        Check(name, ok, ok ? null : $"期望 {expected}，实际 {actual}");
    }

    internal static void Throws<TException>(string name, Action action)
        where TException : Exception
    {
        try
        {
            action();
            Check(name, false, $"没有抛出 {typeof(TException).Name}");
        }
        catch (TException)
        {
            Check(name, true);
        }
        catch (Exception ex)
        {
            Check(name, false, $"抛出了 {ex.GetType().Name}，期望 {typeof(TException).Name}");
        }
    }
}
