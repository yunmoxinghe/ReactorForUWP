using System;
using System.Threading.Tasks;

namespace Microsoft.UI.Reactor;

/// <summary>
/// 命令记录（官方 reactor.api.txt:1627）。
/// UWP 侧没有 UseCommand 钩子防抖体系，补声明让调用点能编过。
/// 行为层偏离：IsDebouncing / IsExecuting 永远为 false，DebounceMs 不生效。
/// </summary>
public sealed record Command
{
    public Action? Execute { get; init; }
    public Func<Task>? ExecuteAsync { get; init; }
    public object? Icon { get; init; } // IconData 占位
    public object? Accelerator { get; init; } // KeyboardAcceleratorData 占位
    public bool CanExecute { get; init; } = true;
    public bool IsDebouncing => false; // 无钩子体系，永不防抖
    public bool IsEnabled => CanExecute && !IsDebouncing;
    public bool IsExecuting { get; init; }
    public int DebounceMs { get; init; }
    public string? AccessKey { get; init; }
    public string? Description { get; init; }
    public string? Label { get; init; }
}

/// <summary>
/// 泛型命令记录（官方 reactor.api.txt:1645）。
/// </summary>
public sealed record Command<T>
{
    public Action<T>? Execute { get; init; }
    public Func<T, Task>? ExecuteAsync { get; init; }
    public object? Icon { get; init; } // IconData 占位
    public object? Accelerator { get; init; } // KeyboardAcceleratorData 占位
    public bool CanExecute { get; init; } = true;
    public bool IsDebouncing => false;
    public bool IsEnabled => CanExecute && !IsDebouncing;
    public bool IsExecuting { get; init; }
    public int DebounceMs { get; init; }
    public string? AccessKey { get; init; }
    public string? Description { get; init; }
    public string? Label { get; init; }
}

/// <summary>
/// Reactor 键接口（官方 reactor.api.txt:2914）。
/// 用于 DSL auto-key 机制，UWP 侧没有 Dsl.AutoKey 生成器，补声明让调用点能编过。
/// </summary>
public interface IReactorKeyed
{
    string? Key { get; }
}
