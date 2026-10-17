using System;
using System.Collections.Generic;
using System.Reflection;

namespace Reactor.Core.Tests;

/// <summary>
/// 把官方那套 Yoga 测试（xUnit 语料，原样从官方克隆链进来）在本仓库的自带运行器里跑起来。
/// </summary>
/// <remarks>
/// 【为什么要这么干】搬 Data 分节和 Core 数据族那两批，断言是我们自己写的——
/// 写的人知道想让它过什么，"绿"的证明力有限。这一族不一样：官方
/// <c>tests/Reactor.Tests/YogaGenerated/</c> 是从 meta-ya/yoga 上游 C++ 测试逐条生成的，
/// 每条断言都是 <c>CalculateLayout</c> 之后 <c>LayoutX/Y/Width/Height</c> 的具体像素值。
/// **期望值不是我们能改的**（文件不在本仓库里，直接从官方克隆 <c>Compile Include</c>），
/// 所以这套结果是外部预言，不是自我记分。
///
/// 【怎么跑】反射发现所有带 <c>[Fact]</c>（<see cref="Xunit.FactAttribute"/>，
/// 见 XunitShim.cs）的方法，逐个 new 出宿主类再 Invoke；一个 [Fact] 记一项。
/// 断言失败由 shim 抛 <see cref="Xunit.AssertionFailureException"/>，
/// 其它异常同样记失败并把类型打出来——**不许吞**。
///
/// 【会静默出错的地方，已按第七坑的纪律自证】如果链进来的官方文件一个 [Fact] 都没发现
/// （改了 glob、命名空间变了、shim 的特性类型不对），反射会安静地跑出"0 项通过"，
/// 看起来像"没加这一组"而不是"加了但空转"。所以 Discovery 计数本身是一条断言：
/// 少于 <see cref="ExpectedAtLeast"/> 直接判红。
/// </remarks>
internal static class YogaOracleTests
{
    /// <summary>
    /// 官方语料的下限（实测 2026-10-17：27 个文件 678 个 [Fact]）。
    /// 写"下限"而不是"精确值"：官方往 YogaGenerated 里加测试时我们希望这里照常绿，
    /// 但如果哪天少了一大截（或压根没链上），这条会响。
    /// </summary>
    private const int ExpectedAtLeast = 600;

    internal static void Run()
    {
        Program.Section("官方 Yoga 测试预言（xUnit 语料原样跑，期望值不经我们手）");

        var facts = CollectFacts();

        if (facts.Count < ExpectedAtLeast)
        {
            Program.Check($"发现官方 [Fact] 不少于 {ExpectedAtLeast} 个", false,
                $"实际发现 {facts.Count} 个——官方语料没链上或被改名了，这一组的绿没有意义");
            return;
        }

        Program.Check($"发现官方 [Fact] {facts.Count} 个（下限 {ExpectedAtLeast}）", true);

        // 官方自己 GTEST_SKIP 的那 46 条：跳过、逐条登记，不计入通过。
        var skipped = facts.FindAll(f => f.Method.GetCustomAttribute<Xunit.FactAttribute>()!.Skip is not null);
        if (skipped.Count > 0)
        {
            Program.Check($"官方标了 Skip 的 {skipped.Count} 条按跳过处理（不算通过也不算失败）", true);
        }

        var hostInstances = new Dictionary<Type, object>();
        var failureBudget = 20;
        var failed = 0;
        var ran = 0;

        foreach (var (hostType, method) in facts)
        {
            if (method.GetCustomAttribute<Xunit.FactAttribute>()!.Skip is not null)
            {
                continue;
            }

            ran++;

            if (!hostInstances.TryGetValue(hostType, out var host))
            {
                try
                {
                    host = Activator.CreateInstance(hostType)!;
                }
                catch (Exception ex)
                {
                    Program.Check($"{hostType.Name}.{method.Name} 宿主可构造", false,
                        $"{ex.GetType().Name}: {ex.Message}");
                    continue;
                }

                hostInstances[hostType] = host;
            }

            try
            {
                method.Invoke(host, Array.Empty<object>());
                Program.Check($"{hostType.Name}.{method.Name}", true);
            }
            catch (TargetInvocationException tie) when (tie.InnerException is not null)
            {
                failed++;
                var inner = tie.InnerException;
                // 断言失败给一行差值；非断言异常（NRE、越界）把类型也打出来，别让它伪装成"数值不对"。
                var detail = inner is Xunit.AssertionFailureException
                    ? inner.Message
                    : $"{inner.GetType().Name}: {inner.Message}";
                Program.Check($"{hostType.Name}.{method.Name}", false, detail);
                if (failed >= failureBudget)
                {
                    // 失败刷屏会把后面几百条挤没，也挡不住继续跑；这里只截断打印，不截断执行。
                    failureBudget = int.MaxValue;
                    Program.Check("（失败项太多，后续只计数不再逐条打印）", true);
                }
            }
            catch (Exception ex)
            {
                failed++;
                Program.Check($"{hostType.Name}.{method.Name}", false,
                    $"反射调用本身失败：{ex.GetType().Name}: {ex.Message}");
            }
        }

        Program.Check($"官方 Yoga 语料跑完：{ran} 条执行、{skipped.Count} 条随官方跳过，宿主类 {hostInstances.Count} 个",
            failed == 0, failed == 0 ? null : $"失败 {failed} 条");
    }

    /// <summary>
    /// 发现顺序固定（按类型全名、方法名排序），否则同一份语料两次跑出来的账对不上。
    /// </summary>
    private static List<(Type Host, MethodInfo Method)> CollectFacts()
    {
        var found = new List<(Type Host, MethodInfo Method)>();

        foreach (var type in Assembly.GetExecutingAssembly().GetTypes())
        {
            // 官方语料的命名空间是 Microsoft.UI.Reactor.Tests.YogaGenerated（还有 …Tests 根下的
            // YogaEdgeCaseTests）。按前缀认，不写死具体类名：官方加文件也不用改这里。
            if (type.Namespace is not { } ns
                || !ns.StartsWith("Microsoft.UI.Reactor.Tests", StringComparison.Ordinal)
                || type.IsAbstract
                || !type.IsClass)
            {
                continue;
            }

            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            {
                if (method.GetCustomAttribute<Xunit.FactAttribute>() is not null
                    && method.GetParameters().Length == 0)
                {
                    found.Add((type, method));
                }
            }
        }

        found.Sort((a, b) =>
        {
            var byType = string.CompareOrdinal(a.Host.FullName, b.Host.FullName);
            return byType != 0 ? byType : string.CompareOrdinal(a.Method.Name, b.Method.Name);
        });

        return found;
    }
}
