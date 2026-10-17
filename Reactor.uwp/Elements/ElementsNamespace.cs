namespace Microsoft.UI.Reactor.Elements;

/// <summary>
/// Elements 命名空间占位标记。
/// </summary>
/// <remarks>
/// 官方在 <c>Microsoft.UI.Reactor.Elements</c> 下只放了 <c>ResourceBuilder</c>
/// （<c>src/Reactor/Elements/ResourceBuilder.cs</c>，服务 ReactorApp 的资源注册流程）。
/// 该类型的构建链依赖 WinUI 3 主机的资源字典管线，UWP 侧未移植；而本框架的绝大多数
/// 工厂与元素都在 <c>Microsoft.UI.Reactor</c> / <c>.Core</c> 命名空间。示例里对该命名空间
/// 的唯一引用是 <c>StylingGallery/App.cs</c> 顶部的一行 <c>using</c>，并不消费任何成员，
/// 因此保留此空类让 <c>using</c> 能解析。
/// 行为层偏离：没有真正的 ResourceBuilder 基础设施（做不到就明说没修，不放半截实现）。
/// </remarks>
public static class ElementsPlaceholder { }
