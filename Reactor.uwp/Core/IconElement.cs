// ─────────────────────────────────────────────────────────────────────────────
// 独立图标元素（standalone icon descriptor）
//
// 对齐官方 src/Reactor/Core/Element.Icon.cs + skills/reactor.api.txt:2933
//   ### record IconElement
//   new(IconData Data) / IconData Data { get; init; } / Deconstruct(ref IconData Data)
// 官方那三条 `Icon(...)` 工厂在 src/Reactor/Elements/Dsl.cs:1956-1962，返回的就是这个类型。
//
// 【为什么这里不是"移植头"而是形状对照】官方那个 record 带
// `[WrapPolymorphic(nameof(ResolveIcon), Reconcile = nameof(PatchIcon))]`，
// 控件类型与注册由源生成器发（`IDecoratorElementHandler<IconElement>` + Pattern-A 静态 cctor）；
// 我们没有那台生成器，所以"数据 → 具体控件"那一次翻译与就地更新，手写在本库的
// Internal/Handlers.Icons.cs（IconResolver + IconElementHandler），
// 注册走 ElementHandlerRegistry 那一行。语义按官方逐条搬，机制换成我们这套手写的。
//
// 【与平台同名这件事】`IconElement` 同时是 `Windows.UI.Xaml.Controls.IconElement`
// （平台图标控件基类。现读 Windows.winmd：`public class IconElement : FrameworkElement,
//   IIconElement`——是 FrameworkElement 的子类而非 Control，本身就是 UIElement，所以能直接站进可视树。）
// 官方也撞这个名字，它的办法是把平台那一侧写成 `WinUI.IconElement`（别名），
// 自己也用 `Core.IconElement` 限定——本库同一条路，别名沿用仓里既有的 `WuControls`
// （见 Elements/ElementSetExtensions.cs），本文件叫 `Microsoft.UI.Reactor.Core.IconElement`。
// 引用平台那一侧的地方（Handlers.Icons / Handlers.Menus / Handlers.Template /
// Reconciler / ElementSetExtensions）一律限定，不做这一步就是 CS0104 二义。
// ─────────────────────────────────────────────────────────────────────────────

namespace Microsoft.UI.Reactor.Core;

/// <summary>
/// 独立图标：一条 <see cref="IconData"/> 描述，运行时才决定落到哪个平台控件
/// （<c>SymbolIcon</c> / <c>FontIcon</c> / <c>BitmapIcon</c> / <c>PathIcon</c> / <c>ImageIcon</c>）。
/// </summary>
/// <remarks>
/// <para>
/// <b>它解决的是"图标要站进内容槽"这件事。</b>本库早先只有四条例外的具体图标记录
/// （<c>FontIconElement</c> / <c>BitmapIconElement</c> / <c>SymbolIconElement</c> /
/// <c>ImageIconElement</c>），它们的用途是塞进菜单项、命令条按钮那类<b>图标槽</b>；
/// 而官方示例里 <c>Icon(Symbol.Home)</c> 是当成<b>普通内容</b>用的
/// （<c>VStack</c> 的子项、<c>Button</c> 的内容），那需要一条能进协调器树的元素记录。
/// </para>
/// <para>
/// <b>载荷换族（kind 变了）不能就地 patch。</b>官方 <c>PatchIcon</c> 同族改属性、
/// 换族返回 <c>false</c> 让协调器重建控件。我们这条走
/// <c>ElementHandler.CanReuse</c>（由 <c>Reconciler.CanPatch</c> 问 handler），
/// 判据是 <c>Data</c> 的运行时类型：同一个 <c>IconElement</c> 记录类型、
/// 但 <c>FontIconData</c> 换成 <c>SymbolIconData</c> 时，留在原地改 glyph 等于
/// "图标没跟着换"，而真换就得换控件——所以那一帧走重建。
/// </para>
/// </remarks>
public record IconElement(IconData Data) : Element;
