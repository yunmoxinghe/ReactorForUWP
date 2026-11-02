using Windows.System;
using Windows.UI.Core;

namespace Microsoft.UI.Reactor;

/// <summary>
/// UWP 移植替代：WinUI 3 的 <c>Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread</c>。
/// </summary>
/// <remarks>
/// <para>
/// <c>Microsoft.UI.Input</c> 命名空间在 UWP / WinUI 2 中不存在（它是 WinAppSDK 的输入栈），
/// 因此 Advanced 里图表键盘导航与 DataGrid 键位判定原先的三处调用无法直接编译。
/// UWP 的等价能力是 <see cref="CoreWindow.GetKeyState(VirtualKey)"/>：语义与
/// <c>InputKeyboardSource.GetKeyStateForCurrentThread</c> 一致，同样返回
/// <see cref="CoreVirtualKeyStates"/> 位标志（可同时含 <c>Down</c> 与 <c>Locked</c>）。
/// </para>
/// <para>
/// 差异：<c>GetKeyStateForCurrentThread</c> 在无 UI 线程上下文时返回 0；UWP 的
/// <see cref="CoreWindow.GetForCurrentThread"/> 在非 UI 线程或无 CoreWindow（如单元测试宿主）
/// 时返回 <c>null</c>。这里统一折算为 <see cref="CoreVirtualKeyStates.None"/>，
/// 与原先"无按键按下"的结果一致，调用方无需区分。
/// </para>
/// </remarks>
internal static class KeyStateUwp
{
    /// <summary>Modifier/key state for the calling (UI) thread; <c>None</c> when no CoreWindow.</summary>
    internal static CoreVirtualKeyStates GetKeyStateForCurrentThread(VirtualKey key)
        => CoreWindow.GetForCurrentThread()?.GetKeyState(key) ?? CoreVirtualKeyStates.None;

    /// <summary>Whether <paramref name="key"/> is currently held down on the calling (UI) thread.</summary>
    internal static bool IsDown(VirtualKey key)
        => (GetKeyStateForCurrentThread(key) & CoreVirtualKeyStates.Down) != 0;
}
