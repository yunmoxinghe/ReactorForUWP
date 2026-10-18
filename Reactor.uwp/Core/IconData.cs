// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   文件：src/Reactor/Core/Element.cs:2843-2851（图标数据 / 键盘快捷键数据层次）
//   许可：MIT — Copyright (c) Microsoft Corporation.
// 逻辑零改动：6 个 record 全是字符串/Uri 包装，纯 BCL + Windows.System，
// UWP 侧能原样跑，不需要占位。
// 与官方差异仅在图标 *控件*（FontIcon/BitmapIcon 等）的物化方式——
// 那由 handler 层负责，本文件只声明数据。
//
// 【这条"零改动"现在有机核了，2026-10-18】上面那行「文件：」挂的行区间以前
// `port_diff.sh` 解析不了（它只认纯路径），于是本文件一直落在"定位不到官方文件"
// 那一桶里 ⇒ **脚本从 `e53cb86` 起退出码就是 2**，而文档读数还写着"0 个定位不到"。
// 脚本现已支持 `路径:起-止` 区间核对，并且自带正对照（区间内必须含 ≥2 条声明）
// 与变异自证（往本文件追加假声明必须让 diff 变化）。
// 现读数：本文件按区间核对报"有实质差异"，差异只有三类——我们补的 `///` 文档注释、
// `global::System.Uri` 简写成 `Uri`、`KeyboardAcceleratorData` 换行写成多行。
// 把这三类都归一化掉之后，两边**去空白逐字符相同（485 字符）**，"零改动"这句成立。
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
