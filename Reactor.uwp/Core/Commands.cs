using System;
using System.Threading.Tasks;
using Microsoft.UI.Reactor.Core;

namespace Microsoft.UI.Reactor;

/// <summary>
/// 命令记录（官方 reactor.api.txt:1627）。
/// UWP 侧没有 UseCommand 钩子防抖体系，补声明让调用点能编过。
/// 行为层偏离：IsDebouncing / IsExecuting 永远为 false，DebounceMs 不生效。
/// Icon / Accelerator 字段已对齐官方真实类型（<see cref="IconData"/> /
/// <see cref="KeyboardAcceleratorData"/>），不再用 object? 占位。
/// </summary>
public sealed record Command
{
    public Action? Execute { get; init; }
    public Func<Task>? ExecuteAsync { get; init; }
    public IconData? Icon { get; init; }
    public KeyboardAcceleratorData? Accelerator { get; init; }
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
    public IconData? Icon { get; init; }
    public KeyboardAcceleratorData? Accelerator { get; init; }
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

/// <summary>
/// 标准命令工厂（官方 reactor.api.txt:5408）。
/// UWP 侧没有 UseCommand 钩子防抖体系，补占位工厂让调用点能编过。
/// 行为层偏离：返回的 Command 没有真正的 ICommand 绑定，IsDebouncing / IsExecuting 永远为 false。
/// </summary>
public static class StandardCommand
{
    // 导航类
    public static Command Backward(Action execute, bool canExecute = true) => new() { Execute = execute, CanExecute = canExecute, Label = "Backward" };
    public static Command Backward(Func<Task> executeAsync, bool canExecute = true) => new() { ExecuteAsync = executeAsync, CanExecute = canExecute, Label = "Backward" };
    public static Command Forward(Action execute, bool canExecute = true) => new() { Execute = execute, CanExecute = canExecute, Label = "Forward" };
    public static Command Forward(Func<Task> executeAsync, bool canExecute = true) => new() { ExecuteAsync = executeAsync, CanExecute = canExecute, Label = "Forward" };

    // 编辑类
    public static Command Copy(Action execute, bool canExecute = true) => new() { Execute = execute, CanExecute = canExecute, Label = "Copy" };
    public static Command Copy(Func<Task> executeAsync, bool canExecute = true) => new() { ExecuteAsync = executeAsync, CanExecute = canExecute, Label = "Copy" };
    public static Command Cut(Action execute, bool canExecute = true) => new() { Execute = execute, CanExecute = canExecute, Label = "Cut" };
    public static Command Cut(Func<Task> executeAsync, bool canExecute = true) => new() { ExecuteAsync = executeAsync, CanExecute = canExecute, Label = "Cut" };
    public static Command Paste(Action execute, bool canExecute = true) => new() { Execute = execute, CanExecute = canExecute, Label = "Paste" };
    public static Command Paste(Func<Task> executeAsync, bool canExecute = true) => new() { ExecuteAsync = executeAsync, CanExecute = canExecute, Label = "Paste" };
    public static Command Delete(Action execute, bool canExecute = true) => new() { Execute = execute, CanExecute = canExecute, Label = "Delete" };
    public static Command Delete(Func<Task> executeAsync, bool canExecute = true) => new() { ExecuteAsync = executeAsync, CanExecute = canExecute, Label = "Delete" };
    public static Command SelectAll(Action execute, bool canExecute = true) => new() { Execute = execute, CanExecute = canExecute, Label = "Select all" };
    public static Command SelectAll(Func<Task> executeAsync, bool canExecute = true) => new() { ExecuteAsync = executeAsync, CanExecute = canExecute, Label = "Select all" };
    public static Command Undo(Action execute, bool canExecute = true) => new() { Execute = execute, CanExecute = canExecute, Label = "Undo" };
    public static Command Undo(Func<Task> executeAsync, bool canExecute = true) => new() { ExecuteAsync = executeAsync, CanExecute = canExecute, Label = "Undo" };
    public static Command Redo(Action execute, bool canExecute = true) => new() { Execute = execute, CanExecute = canExecute, Label = "Redo" };
    public static Command Redo(Func<Task> executeAsync, bool canExecute = true) => new() { ExecuteAsync = executeAsync, CanExecute = canExecute, Label = "Redo" };

    // 文件类
    public static Command Save(Action execute, bool canExecute = true) => new() { Execute = execute, CanExecute = canExecute, Label = "Save" };
    public static Command Save(Func<Task> executeAsync, bool canExecute = true) => new() { ExecuteAsync = executeAsync, CanExecute = canExecute, Label = "Save" };
    public static Command Close(Action execute, bool canExecute = true) => new() { Execute = execute, CanExecute = canExecute, Label = "Close" };
    public static Command Close(Func<Task> executeAsync, bool canExecute = true) => new() { ExecuteAsync = executeAsync, CanExecute = canExecute, Label = "Close" };

    // 其他
    public static Command Search(Action execute, bool canExecute = true) => new() { Execute = execute, CanExecute = canExecute, Label = "Search" };
    public static Command Search(Func<Task> executeAsync, bool canExecute = true) => new() { ExecuteAsync = executeAsync, CanExecute = canExecute, Label = "Search" };
}
