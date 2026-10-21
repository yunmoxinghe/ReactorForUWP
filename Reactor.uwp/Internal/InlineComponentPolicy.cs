using System;
using Microsoft.UI.Reactor.Core;

namespace Reactor.Uwp.Internal;

/// <summary>
/// 内联函数组件（<see cref="FuncElement"/> / <see cref="MemoElement"/>）那一族<b>不需要控件</b>
/// 的判据：<b>memo 闸门</b>与<b>依赖数组的比较</b>。
/// </summary>
/// <remarks>
/// <para>
/// <b>为什么单独拆一个文件出来</b>。判据本体在官方住在 <c>Core/Reconciler.cs</c> 里
/// （<c>:2029-2031</c> 的 null 语义 + <c>:3097-3105</c> 的 <c>DepsEqual</c>），
/// 而 <c>Reconciler</c> 整类引用 <c>Windows.UI.Xaml</c>，无头测试工程连不上
/// （同一条边界实测过：裸 <c>net10.0-windows</c> 不给 XAML 投影，报 CS0234）。
/// 于是这一族的断言只能退化成"比文本"——而比文本抓不住<b>判据写歪但形状还在</b>那一类错：
/// <c>previous is null || current is null</c> 少写一个分支、或把"两侧都 null"当成变了，
/// 源码里那几个字都在、编译也过，只有拿真值喂进去才响。
/// 这与 <c>Hosting/FrameNavigation.cs</c> 是同一个做法，官方自己也是这么切的
/// （它把决策收成 <c>Func&lt;Type, object?&gt;</c> 委托缝，注释明写
/// "为了让造不出 WinRT 对象的无头测试也能跑"）。
/// </para>
/// <para>
/// <b>拆出去的是判据，不是决策</b>：谁该重渲染仍然由 <c>Reconciler.PatchComponent</c> 决定，
/// 这里只回答"依赖算不算变了"。库工程照常编译这一个文件，运行期走的还是同一条代码。
/// </para>
/// </remarks>
internal static class InlineComponentPolicy
{
    /// <summary>
    /// 工厂侧的归一：官方 <c>Memo(render, params object?[] dependencies)</c>
    /// （<c>Elements/Dsl.cs:1177-1178</c>）把<b>空数组写成 null</b>。
    /// 这一句不是糖：<c>null</c> 在闸门里是"挂载时渲染一次、此后不随父级重渲染"，
    /// 空数组若原样留着，<see cref="MemoShouldRerender"/> 会按"两侧长度都是 0"判成没变——
    /// 结论碰巧相同，但 <c>null</c> 与 <c>[]</c> 在官方的三分支里是<b>两个不同的分支</b>
    /// （一侧 null、另一侧空数组 ⇒ 官方判"变了"）。归一掉了这层差别就没了。
    /// </summary>
    /// <param name="dependencies">调用方传进来的依赖数组（<c>params</c> 只会给出非 null，
    /// 允许 null 是为了让直接构造记录的那条路也能问同一个判据）。</param>
    public static object?[]? NormalizeDependencies(object?[]? dependencies) =>
        dependencies is { Length: 0 } ? null : dependencies;

    /// <summary>
    /// memo 组件这一轮<b>该不该</b>随父级重渲染。逐分支照搬官方
    /// <c>Core/Reconciler.cs:2029-2031</c>：那里写的是
    /// <c>oldDeps is null &amp;&amp; newDeps is null ? false : oldDeps is null || newDeps is null || !DepsEqual(...)</c>，
    /// 注释原话 <i>"both null = render once, never re-render from parent"</i>。
    /// </summary>
    /// <param name="previous">节点上记的<b>上一轮渲染用过</b>的那份依赖
    /// （官方只在真渲染了之后才写 <c>MemoDependencies</c>，<c>:2188-2189</c>）。</param>
    /// <param name="current">这一轮元素上声明的依赖（已经过
    /// <see cref="NormalizeDependencies"/> 归一，空数组在这里就是 null）。</param>
    /// <returns><b>true</b> = 该重渲染；<b>false</b> = 跳过这一轮。</returns>
    public static bool MemoShouldRerender(object?[]? previous, object?[]? current) =>
        previous is null && current is null
            ? false // 两侧都没依赖：挂载时渲染一次，之后只响应自己的状态
            : previous is null || current is null || !DepsEqual(previous, current);

    /// <summary>
    /// 依赖数组逐项比较。逐字照搬官方 <c>Core/Reconciler.cs:3097-3105</c> 的
    /// <c>DepsEqual</c>：长度不等即不等；逐项只用 <c>Equals</c>。
    /// </summary>
    /// <remarks>
    /// <b>刻意不做结构深比较、也不特殊处理委托</b>——官方没有，加了就是
    /// "我们的 memo 比官方更聪明"，同一份代码在两边会有不同的重渲染次数，
    /// 那是行为偏离而不是改进。
    /// </remarks>
    public static bool DepsEqual(object?[] prev, object?[] next)
    {
        if (prev.Length != next.Length)
        {
            return false;
        }

        for (var i = 0; i < prev.Length; i++)
        {
            if (!Equals(prev[i], next[i]))
            {
                return false;
            }
        }

        return true;
    }
}
