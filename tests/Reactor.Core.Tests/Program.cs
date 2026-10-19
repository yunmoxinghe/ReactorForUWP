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
