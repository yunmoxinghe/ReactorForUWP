using System;
using System.Collections.Generic;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Windows.Foundation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

namespace Reactor.Uwp.Internal;

/// <summary>
/// <see cref="CommandHostElement"/>：一块 Grid，装一棵子树，并把那几条命令的
/// <b>键盘快捷键圈在自己子树里</b>。
/// </summary>
/// <remarks>
/// <para>
/// <b>为什么它得是 handler 而不是"修饰符"。</b>官方向把它做成一个<b>装饰元素</b>
/// （<c>Handlers/CompositeHandlers.cs:22-35</c> 的 <c>IDecoratorElementHandler</c>）：
/// 它自己产一块宿主（<c>CompositeLifecycle.cs:13-22</c> 就是 <c>new Grid()</c> +
/// 把子元素挂进去），而不是往已有控件上加属性。本框架里"给一棵子树套一层真控件"
/// 只有 handler 做得到，所以照同一个形状接：<b>宿主是 Grid，子树走协调器</b>
/// （<see cref="ChildrenOf"/> + <see cref="PanelOf"/>，于是子级里的钩子、事件、
/// 池化、递归卸载全部按常规跑，与 <c>GroupHandler</c> 同一条路）。
/// </para>
/// <para>
/// <b>回调槽这件事是本框架自己加的，不是抄的。</b>官方每轮更新都
/// <c>host.KeyboardAccelerators.Clear()</c> 再重挂一份新委托
/// （<c>CompositeLifecycle.cs:48-50</c> 与 <c>:971</c>）：语义上没问题（新委托
/// 捕获的就是新闭包），代价是每次都有一次挂/卸。本库 <c>InputApplier</c> 里
/// 那一条快捷键同步走的是"定义没变就复用原生对象、只换回调"，这里跟它一致：
/// <b>快捷键的定义（Key + Modifiers）逐一相同 → 复用原生
/// <c>KeyboardAccelerator</c>，只把槽里的 <see cref="Command"/> 换成新那一份</b>，
/// 委托一次都不重挂。委托读的是<b>槽</b>而不是捕获的局部变量，所以换槽之后
/// 闭包里的最新 state 照样生效——这与 <c>InputApplier.Rebind</c> 是同一个机制。
/// </para>
/// <para>
/// <b>"焦点在不在子树里"这一判为什么要手写。</b>见
/// <see cref="CommandHostElement"/> 的注释：平台的 <c>ScopeOwner</c> 能把
/// 判据交给框架，但那条路上"焦点不在时不咽事件"这半截语义会丢。
/// 这里逐条照官方：<c>:976-982</c> 判不到就 <c>return</c>（不置 Handled）、
/// <c>:983</c> 判到了先置 <c>Handled = true</c>、<c>:984</c> 才看
/// <c>IsEnabled</c> 决定要不要执行。
/// </para>
/// <para>
/// <b>卸载侧收两件事</b>：把每条快捷键上的委托摘掉（<see cref="DetachEntry"/>，
/// 库级契约里那条"订阅点必须能真解绑"），再把这张按宿主建的表摘掉。
/// 子树不用这里管——它由 <see cref="PanelOf"/> 报给协调器的递归卸载收。
/// </para>
/// </remarks>
internal sealed class CommandHostHandler : ElementHandler<CommandHostElement, Grid>
{
    /// <summary>
    /// 一条快捷键的记账：原生对象 + 它的定义（用来判"能不能复用"）+
    /// <b>当前那一发命令</b>（换绑只改这一格）+ 挂在原生对象上的委托（为了能摘）。
    /// </summary>
    private sealed class Entry
    {
        public KeyboardAcceleratorData Definition = null!;

        public Windows.UI.Xaml.Input.KeyboardAccelerator Native = null!;

        /// <summary>
        /// 当前命令。<b>委托读的是这一格，不读挂载时捕获的局部变量</b>——
        /// 不这样就得每轮换一次订阅，而换订阅正是官方那句"clear and re-add"的代价。
        /// </summary>
        public Command? Command;

        public TypedEventHandler<
            Windows.UI.Xaml.Input.KeyboardAccelerator,
            KeyboardAcceleratorInvokedEventArgs>? Handler;
    }

    /// <summary>宿主控件 → 它当前那几条快捷键。弱键：宿主一丢，这些记账就该跟着丢。</summary>
    private static readonly WeakTable<UIElement, List<Entry>> Entries = new();

    protected override Grid Mount(Reconciler reconciler, CommandHostElement element)
    {
        var host = new Grid();

        // 子树交给协调器：官方那里是 reconciler.Mount(ch.Child) + Children.Add
        // （CompositeLifecycle.cs:16-18），本框架这一条是同一件事的常规入口。
        reconciler.BuildChildren(host, element, new[] { element.Child });

        ApplyAccelerators(host, element.Commands);
        return host;
    }

    protected override void Update(
        Reconciler reconciler,
        CommandHostElement oldElement,
        CommandHostElement newElement,
        Grid control)
    {
        reconciler.PatchPanelChildren(
            control,
            newElement,
            new[] { oldElement.Child },
            new[] { newElement.Child });

        ApplyAccelerators(control, newElement.Commands);
    }

    protected override void Unmount(Reconciler reconciler, Grid control)
    {
        // 只解这一族自己的账；槽表（这里没有）与子树都不归它管，见类注释。
        ClearAccelerators(control);
        Entries.Remove(control);
    }

    protected override IReadOnlyList<Element?>? ChildrenOf(CommandHostElement element) =>
        new[] { element.Child };

    protected override Panel? PanelOf(Grid control) => control;

    /// <summary>
    /// 把 <paramref name="commands"/> 里带快捷键的那几条落到 <paramref name="host"/> 上。
    /// </summary>
    /// <remarks>
    /// 与 <c>InputApplier.ApplyKeyboardAccelerators</c> 同一个判据：
    /// <b>条数相同且逐条定义相同</b>就复用、只换槽；否则整批拆了重建。
    /// 拆之前必须逐条 <see cref="DetachEntry"/>——原生对象虽然一起丢掉，
    /// 但"委托挂在上面"这件事是这条链上唯一能验的订阅形状，留在表里就是悬空登记。
    /// </remarks>
    private static void ApplyAccelerators(Grid host, Command[]? commands)
    {
        var wanted = Collect(commands);

        // 官方只在真挂上快捷键时压提示串（:959-960）；清空之后那份 Hidden 留着不清，
        // 那时集合已空，它没有可藏的东西。理由与逐字口径见 CommandHostElement 注释。
        if (wanted.Count > 0)
        {
            host.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        }

        var entries = Entries[host];

        if (entries is { Count: > 0 } && entries.Count == wanted.Count && SameDefinitions(entries, wanted))
        {
            // 定义没变：换槽即可，委托一次都不重挂。
            for (var i = 0; i < wanted.Count; i++)
            {
                entries[i].Command = wanted[i];
            }

            return;
        }

        ClearAccelerators(host);

        if (wanted.Count == 0)
        {
            Entries.Remove(host);
            return;
        }

        var built = new List<Entry>(wanted.Count);
        foreach (var command in wanted)
        {
            built.Add(Attach(host, command));
        }

        Entries.Set(host, built);
    }

    /// <summary>
    /// 挑出"带快捷键的那几条"。官方那里是一句 <c>continue</c>（<c>:964</c>），
    /// 这里收成一张清单——判"要不要复用"时两边比的是<b>同一份</b>清单。
    /// </summary>
    private static List<Command> Collect(Command[]? commands)
    {
        var wanted = new List<Command>();

        if (commands is null)
        {
            return wanted;
        }

        foreach (var command in commands)
        {
            if (command is null)
            {
                // 数组里混进 null：官方那里会当场 NRE，整棵子树跟着没。
                // 这里留痕跳过——少一条快捷键不该把宿主那块内容换成占位块。
                Reactor.Uwp.Hosting.ReactorApplication.Trace(
                    "[reactor] CommandHost 的 commands 里有 null，已忽略这一条");
                continue;
            }

            if (command.Accelerator is not null)
            {
                wanted.Add(command);
            }
        }

        return wanted;
    }

    private static bool SameDefinitions(List<Entry> entries, List<Command> wanted)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            if (!Equals(entries[i].Definition, wanted[i].Accelerator))
            {
                return false;
            }
        }

        return true;
    }

    private static Entry Attach(Grid host, Command command)
    {
        var entry = new Entry
        {
            Definition = command.Accelerator!,
            Command = command,
            Native = new Windows.UI.Xaml.Input.KeyboardAccelerator
            {
                Key = command.Accelerator!.Key,
                Modifiers = command.Accelerator.Modifiers,
            },
        };

        // 委托捕获的是 host 与 entry 本身（订阅时捕获），不碰 sender：
        // WinRT 交回的是哪个托管包装不算数，按 sender 查表会静默不执行
        // ——这条形状的取证见 tests/Reactor.Core.Tests/DetachedContractTests.cs。
        TypedEventHandler<
            Windows.UI.Xaml.Input.KeyboardAccelerator,
            KeyboardAcceleratorInvokedEventArgs> handler = (_, e) => Invoke(host, entry, e);

        entry.Handler = handler;
        entry.Native.Invoked += handler;
        host.KeyboardAccelerators.Add(entry.Native);

        return entry;
    }

    /// <summary>
    /// 那一发快捷键：先判作用域，判过了才咽事件，最后才看命令让不让执行。
    /// </summary>
    /// <remarks>
    /// 次序是官方的（<c>CompositeLifecycle.cs:976-984</c>），逐条对应；
    /// 唯一不等的是"焦点从哪儿读"那一层，理由写在 <see cref="CommandHostElement"/> 上。
    /// </remarks>
    private static void Invoke(
        Grid host,
        Entry entry,
        KeyboardAcceleratorInvokedEventArgs e)
    {
        if (!IsFocusInside(host))
        {
            // 焦点不在这块子里：不置 Handled，让链上别的那一条去处理（官方 :977-981）。
            return;
        }

        e.Handled = true;

        var command = entry.Command;
        if (command is { IsEnabled: true })
        {
            command.Execute?.Invoke();
        }
    }

    /// <summary>
    /// 当前焦点是不是宿主的后代（<b>含宿主自己</b>）。
    /// </summary>
    /// <remarks>
    /// 官方用 <c>host.XamlRoot</c> 去问 <c>FocusManager</c>，根拿不到就当"不在"
    /// （<c>:974-975</c>）。这里先问根、<b>根为空退到窗口级读数</b>：
    /// UWP 的根视觉树不一定有 <c>XamlRoot</c>（那条属性是 <c>18362</c> 才有的），
    /// 照抄那一支会让快捷键在真机上静默全灭。两条读数都现读过投影
    /// （无参那条无版本门槛，<c>(XamlRoot)</c> 那条要 <c>18362</c>）。
    /// </remarks>
    private static bool IsFocusInside(Grid host)
    {
        var root = host.XamlRoot;

        var focused = (root is null
            ? FocusManager.GetFocusedElement()
            : FocusManager.GetFocusedElement(root)) as DependencyObject;

        // 焦点取不到 = "不在"（官方 :977 那一句的判据同样覆盖 null）。
        if (focused is null)
        {
            return false;
        }

        return IsDescendantOf(focused, host);
    }

    /// <summary>顺着视觉树往上走，看 <paramref name="element"/> 是否在宿主里（官方 <c>:991-999</c>）。</summary>
    private static bool IsDescendantOf(DependencyObject element, DependencyObject host)
    {
        for (DependencyObject? current = element; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, host))
            {
                return true;
            }
        }

        return false;
    }

    private static void ClearAccelerators(Grid host)
    {
        var entries = Entries[host];

        if (entries is { Count: > 0 })
        {
            foreach (var entry in entries)
            {
                DetachEntry(entry);
            }
        }

        host.KeyboardAccelerators.Clear();
    }

    private static void DetachEntry(Entry entry)
    {
        if (entry.Handler is { } handler)
        {
            entry.Native.Invoked -= handler;
            entry.Handler = null;
        }
    }
}
