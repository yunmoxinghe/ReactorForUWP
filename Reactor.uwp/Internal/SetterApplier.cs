using System;

namespace Reactor.Uwp.Internal;

/// <summary>
/// 执行 <c>.Set(c =&gt; …)</c> 追加进来的原具控件回调。
/// </summary>
/// <remarks>
/// <para>
/// <b>官方对应物</b>：<c>Reconciler.ApplySetters&lt;T&gt;(Action&lt;T&gt;[] setters, T control)</c>
/// （<c>src/Reactor/Core/Reconciler.cs:3114</c>）。官方把 <c>Setters</c> 存在每个元素记录上、
/// 泛型参数就是那只控件；我们把类型擦到 <see cref="ElementModifiers.Setters"/> 这一个槽里
/// （擦除点在 <c>Elements/ElementSetExtensions.cs</c> 的每个重载里），所以这里收
/// <c>Action&lt;object&gt;</c>。
/// </para>
/// <para>
/// <b>为什么单独一个类、而且不碰 XAML。</b>这个循环是可脱离 XAML 验证的部分
/// （顺序、空数组早退、异常传播），所以它只 <c>using System</c>，外加同命名空间里
/// 同样不碰 XAML 的 <see cref="EchoGuard"/>——<c>tests/Reactor.Core.Tests</c>
/// 于是能把这两个文件一起 <c>Compile Include</c> 过去当行为断言跑。
/// "作用到真实控件上"这件事由调用方完成（<c>Reconciler.ApplyModifiers</c> 末尾），
/// 这个类眼里只有 <c>object</c>。
/// </para>
/// <para>
/// <b>异常语义照官方</b>：回调里抛出就往外传（官方 <c>foreach</c> 外面只包了
/// <c>try</c>/<c>finally</c> 做计数回退，没有 catch）。这里不吞、不续跑后续回调——
/// 一条 <c>.Set</c> 里的 bug 应该炸在它自己的调用点上，而不是被记成一条统计数字。
/// <see cref="ApplySilently"/> 的 <c>using</c> 保证静默窗照样关掉。
/// </para>
/// </remarks>
internal static class SetterApplier
{
    /// <summary>
    /// 罩着静默窗执行 <see cref="Apply"/>——挂载与更新两条路都走这里。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>为什么必须罩。</b>回调里写一条受控属性（<c>.Set(c =&gt; c.IsOn = true)</c>）
    /// 会同步发出控件事件，而那一发不是用户操作：放回去就是
    /// 事件 → setState → 重渲染 → 又写一遍。官方在 <c>ApplySetters</c> 里给整段
    /// 加 <c>EchoSuppressScopeDepth</c>（<c>Reconciler.cs:3114</c>）。
    /// </para>
    /// <para>
    /// <b>为什么是"全部闸门"。</b>我们一张闸门表对应一条受控属性（29 个
    /// <c>static readonly EchoGuard</c>），而回调会动哪条<b>事前无从知道</b>——
    /// 所以用 <see cref="EchoGuard.SilenceAll"/> 一次罩住这只控件的所有闸门。
    /// </para>
    /// <para>
    /// <b>空数组不开窗。</b>早退条件与官方一致：没有回调就一个事件都不会产生，
    /// 犯不着为此挪闸门。
    /// </para>
    /// </remarks>
    /// <param name="control">真实控件。</param>
    /// <param name="setters">来自 <see cref="ElementModifiers.Setters"/>。</param>
    public static void ApplySilently(object control, Action<object>[]? setters)
    {
        if (setters is null || setters.Length == 0)
        {
            return;
        }

        using (EchoGuard.SilenceAll(control))
        {
            Apply(setters, control);
        }
    }

    /// <summary>
    /// 按追加顺序把每条回调作用到同一只控件上。
    /// </summary>
    /// <param name="setters">来自 <see cref="ElementModifiers.Setters"/>；null 或空都是空操作。</param>
    /// <param name="control">真实控件。<c>Action&lt;object&gt;</c> 内部会强转回声明时的控件类型。</param>
    public static void Apply(Action<object>[]? setters, object control)
    {
        // 早退条件与官方逐字相同：null 与零长度都不产生任何一次调用。
        if (setters is null || setters.Length == 0)
        {
            return;
        }

        foreach (var setter in setters)
        {
            // 官方这里直接 setter(control)。null 条目只在调用点写了 .Set(null) 时出现，
            // 那是调用方的 bug：照官方一样让它在自己的位置上炸，不做静默跳过。
            setter(control);
        }
    }
}
