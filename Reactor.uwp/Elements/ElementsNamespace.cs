namespace Microsoft.UI.Reactor.Elements;

/// <summary>
/// Elements 命名空间占位标记（<b>历史遗留，已无实际作用</b>）。
/// </summary>
/// <remarks>
/// 这个类当初存在的唯一理由：官方在 <c>Microsoft.UI.Reactor.Elements</c> 下放了
/// <c>ResourceBuilder</c>（<c>src/Reactor/Elements/ResourceBuilder.cs</c>），
/// 示例里 <c>StylingGallery/App.cs</c> 顶部有一行 <c>using Microsoft.UI.Reactor.Elements;</c>，
/// 而我们这个命名空间是空的 ⇒ <c>using</c> 解析不了。当时写下的那句
/// "该类型的构建链依赖 WinUI 3 主机的资源字典管线，UWP 侧未移植"经现读官方源码
/// <b>是错的</b>：<c>ResourceBuilder</c> 与 WinUI 3 主机的资源注册流程无关，
/// 它就是逐控件 lightweight styling 的构建器（写进 <c>fe.Resources</c> 的那批覆盖），
/// UWP 面上 <c>FrameworkElement.Resources</c> 与视觉状态管理器都在。
/// <para>
/// 这一族现在真落地了：<see cref="ResourceBuilder"/> + <see cref="ResourceOverrides"/>
/// 在本目录，写入口是 <c>ElementExtensions.Resources&lt;T&gt;</c>，注入在
/// <c>Internal/ResourceOverridesApplier.cs</c>，挂载与更新两条路都接。
/// 本占位类因此不再有作用，但它是公开类型、删了算一次 API 破坏，
/// 所以留到这里，等下一次成批清理公开面时一并撤。
/// </para>
/// </remarks>
public static class ElementsPlaceholder { }
