using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

// ============================================================
// 官方 Yoga 测试语料的 xUnit 兼容层（**只为跑官方那 27 个文件而存在**）。
//
// 为什么要有这个文件：官方 tests/Reactor.Tests/YogaGenerated/ 那 26 个文件 + YogaEdgeCaseTests.cs
// 共 33,719 行、678 个 [Fact]，是从 meta-ya/yoga 上游 C++ 测试逐条生成的，
// 每条断言都是 CalculateLayout 之后的 LayoutX/Y/Width/Height 具体数值——
// 这是"我们搬的引擎行为对不对"唯一的外部预言。而本仓库的无头面刻意保持
// **零 NuGet 依赖**（见 Reactor.Core.Tests.csproj 的注释），所以不引 xunit 包，
// 只把这套测试**实际用到**的那点 API 做成同命名空间的桩。
//
// 语义必须逐条对上 xunit.v3，否则"绿"是假的。核对记录在下面每个成员的注释里。
// ============================================================

namespace Xunit
{
    /// <summary>
    /// 只当"这是官方测试方法"的标记用；真正的执行由
    /// <see cref="Reactor.Core.Tests.YogaOracleTests"/> 反射发现。
    /// xunit 的 <c>FactAttribute</c> 里，官方 Yoga 语料实际用到了 <c>Skip</c>：
    /// 实测 27 个文件里有 <b>46 条</b>写成 <c>[Fact(Skip = "Skipped in upstream Yoga (GTEST_SKIP)")]</c>
    /// （集中在 YogaIntrinsicSizeTest 28 条）——那是上游 C++ 测试自己 GTEST_SKIP 的 case，
    /// 官方也没让它们跑。跑器必须认这条并**跳过而不是判过**，
    /// 否则"632 跑 + 46 跳"会被记成 678 全过，把官方自己放弃的口径冒充成我们的成绩。
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class FactAttribute : Attribute
    {
        /// <summary>非空即"官方自己跳过的 case"，与 xunit 同义。</summary>
        public string? Skip { get; set; }
    }

    /// <summary>
    /// xunit.v3 <c>Assert</c> 的最小子集：只实现官方 Yoga 语料真正调用到的成员。
    /// 用量（2026-10-17 实测，27 个文件）：Equal 17,858 · True 41 · False 25 ·
    /// Throws 4 · Null 4 · Same 3 · NotEqual 2 · Single 1 · Empty 1。
    /// </summary>
    public static class Assert
    {
        /// <summary>
        /// 与 xunit 的 <c>Assert.Equal&lt;T&gt;(T expected, T actual)</c> 同一条：
        /// 走 <c>EqualityComparer&lt;T&gt;.Default</c>，**对 float/double 是精确相等，没有容差**
        /// （xunit 从 v2 起就明确反对"浮点比较自带 epsilon"，要容差必须显式用三参重载）。
        /// 这条是本兼容层最要命的语义：官方那 1.7 万条断言里绝大多数是
        /// <c>Assert.Equal(33f, node.LayoutWidth)</c> 这种 float 比较，
        /// 一旦我们这里偷偷加容差，rounding 族测试就会假绿。
        /// </summary>
        public static void Equal<T>(T expected, T actual)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new EqualException(expected, actual);
            }
        }

        /// <summary>
        /// xunit 的 <c>Equal(double, double, int precision)</c>：precision 是**小数位数**，
        /// 判据是 <c>Math.Round(expected, precision) == Math.Round(actual, precision)</c>。
        /// 实测官方 Yoga 语料里一条三参 Equal 都没有（全部是精确比较），
        /// 这里留着只为"以后搬别的官方测试时不会因为缺签名而误判成行为差异"。
        /// </summary>
        public static void Equal(double expected, double actual, int precision)
        {
            if (Math.Round(expected, precision) != Math.Round(actual, precision))
            {
                throw new EqualException(expected, actual);
            }
        }

        /// <summary>同上，float 版本（xunit 里也有这条重载）。</summary>
        public static void Equal(float expected, float actual, int precision) =>
            Equal((double)expected, (double)actual, precision);

        /// <summary>xunit 的 <c>Assert.NotEqual&lt;T&gt;</c>：同样是 <c>EqualityComparer</c> 取反。</summary>
        public static void NotEqual<T>(T expected, T actual)
        {
            if (EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new NotEqualException(expected, actual);
            }
        }

        /// <summary>xunit 的 <c>Assert.True(bool)</c>：false 时抛（不校验原因字符串，语料里没用带条件的形态）。</summary>
        public static void True(bool condition)
        {
            if (!condition)
            {
                throw new AssertionFailureException("Assert.True() Failure");
            }
        }

        /// <summary>xunit 的 <c>Assert.False(bool)</c>。</summary>
        public static void False(bool condition)
        {
            if (condition)
            {
                throw new AssertionFailureException("Assert.False() Failure");
            }
        }

        /// <summary>xunit 的 <c>Assert.Null(object?)</c>：非 null 即失败。</summary>
        public static void Null(object? value)
        {
            if (value is not null)
            {
                throw new AssertionFailureException($"Expected null, actual: {value}");
            }
        }

        /// <summary>xunit 的 <c>Assert.NotNull(object?)</c>（语料目前没用到，同 True 一起给齐）。</summary>
        public static void NotNull(object? value)
        {
            if (value is null)
            {
                throw new AssertionFailureException("Expected non-null, actual: null");
            }
        }

        /// <summary>
        /// xunit 的 <c>Assert.Same(expected, actual)</c>：<b>引用相等</b>
        /// （<c>ReferenceEquals</c>），不是 <c>Equals</c>——这条差别在身份类断言上会翻脸。
        /// </summary>
        public static void Same(object? expected, object? actual)
        {
            if (!ReferenceEquals(expected, actual))
            {
                throw new AssertionFailureException($"Expected same reference {expected}, actual: {actual}");
            }
        }

        /// <summary>
        /// xunit 的 <c>Assert.Throws&lt;T&gt;(Action)</c>：**必须正好是这个异常类型**，
        /// 派生类不算（xunit 用 <c>typeof(T) == thrown.GetType()</c> 判），这里照抄。
        /// </summary>
        public static T Throws<T>(Action action) where T : Exception
        {
            try
            {
                action();
            }
            catch (T ex) when (ex.GetType() == typeof(T))
            {
                return ex;
            }
            catch (Exception ex)
            {
                throw new AssertionFailureException(
                    $"Throws&lt;{typeof(T).Name}&gt;() 期望该类型，实际抛出了 {ex.GetType().Name}");
            }

            throw new AssertionFailureException($"Throws&lt;{typeof(T).Name}&gt;() 期望抛异常，实际没有抛");
        }

        /// <summary>xunit 的 <c>Assert.Single(IEnumerable)</c>：恰好一个元素。</summary>
        public static void Single(IEnumerable collection)
        {
            var count = 0;
            foreach (var _ in collection)
            {
                count++;
            }

            if (count != 1)
            {
                throw new AssertionFailureException($"Assert.Single() 期望 1 个元素，实际 {count} 个");
            }
        }

        /// <summary>xunit 的 <c>Assert.Empty(IEnumerable)</c>：0 个元素。</summary>
        public static void Empty(IEnumerable collection)
        {
            foreach (var _ in collection)
            {
                throw new AssertionFailureException("Assert.Empty() 期望空集合，实际非空");
            }
        }
    }

    /// <summary>断言失败的载体。跑官方语料的反射器把它折进我们的失败清单。</summary>
    public class AssertionFailureException : Exception
    {
        public AssertionFailureException(string message) : base(message)
        {
        }
    }

    /// <summary>Equal 失败（带两边实际值，方便直接看出差了几像素）。</summary>
    public sealed class EqualException : AssertionFailureException
    {
        public EqualException(object? expected, object? actual)
            : base($"Assert.Equal() 期望 {Format(expected)}，实际 {Format(actual)}")
        {
        }

        private static string Format(object? value) =>
            value is null ? "null"
            : value is IFormattable f ? f.ToString(null, System.Globalization.CultureInfo.InvariantCulture)
            : value.ToString() ?? "null";
    }

    /// <summary>NotEqual 失败。</summary>
    public sealed class NotEqualException : AssertionFailureException
    {
        public NotEqualException(object? expected, object? actual)
            : base($"Assert.NotEqual() 两边都是 {expected}")
        {
        }
    }
}
