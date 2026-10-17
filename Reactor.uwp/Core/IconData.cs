// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   文件：src/Reactor/Core/Element.cs:2843-2851（图标数据 / 键盘快捷键数据层次）
//   许可：MIT — Copyright (c) Microsoft Corporation.
// 逻辑零改动：6 个 record 全是字符串/Uri 包装，纯 BCL + Windows.System，
// UWP 侧能原样跑，不需要占位。
// 与官方差异仅在图标 *控件*（FontIcon/BitmapIcon 等）的物化方式——
// 那由 handler 层负责，本文件只声明数据。
// ============================================================

using System;

namespace Microsoft.UI.Reactor.Core;

/// <summary>
/// 键盘快捷键数据（官方 reactor.api.txt / src/Reactor/Core/Element.cs:2843）。
/// 用于把快捷键塞进 <see cref="Command"/> 的 <c>Accelerator</c> 字段。
/// </summary>
public record KeyboardAcceleratorData(
    global::Windows.System.VirtualKey Key,
    global::Windows.System.VirtualKeyModifiers Modifiers = global::Windows.System.VirtualKeyModifiers.None);

/// <summary>
/// 图标数据层次的根（官方 reactor.api.txt / src/Reactor/Core/Element.cs:2846）。
/// 用于把图标塞进菜单项、应用栏按钮等元素的 <c>Icon</c> 字段。
/// </summary>
public abstract record IconData;

/// <summary>用 <see cref="Windows.UI.Xaml.Controls.Symbol"/> 枚举名（如 "Delete"）作图标（官方 2847）。</summary>
public record SymbolIconData(string Symbol) : IconData;

/// <summary>用字体字形（Segoe MDL2 / Fluent）作图标（官方 2848）。</summary>
public record FontIconData(string Glyph, string? FontFamily = null, double? FontSize = null) : IconData;

/// <summary>用位图作图标，可选保留单色（官方 2849）。</summary>
public record BitmapIconData(Uri Source, bool ShowAsMonochrome = true) : IconData;

/// <summary>用几何路径字符串作图标（官方 2850）。</summary>
public record PathIconData(string Data) : IconData;

/// <summary>用图片资源作图标（官方 2851）。</summary>
public record ImageIconData(Uri Source) : IconData;
