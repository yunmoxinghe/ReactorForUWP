using System;
using Windows.UI.Xaml.Controls;
using WindowsUIApplication = Windows.UI.Xaml.Application;

// 官方出处：microsoft-ui-reactor/src/Reactor/Hosting/FrameNavigation.cs:79-130
// （CurrentApplicationResolver 与 TryNavigate 这两个成员）。
//
// 【为什么单独一个文件】判据本体（CanResolvePageType / BuildUnresolvableMessage）
// 住在同目录的 FrameNavigation.cs，那边只用 System，能被无头测试工程 Link 进来真跑。
// 这两个成员的签名里有 Frame / Application，而裸 net10.0-windows 的无头工程
// 连 Windows.UI.Xaml.Controls 都没有（实测 CS0234），链进去会把整族断言拖垮。
// 结构偏离只有这一处，成员名单与语义都与官方一致（文件头那条注释写了全过程）。
//
// 实测编号 F1–F9 的证据与含义都在 FrameNavigation.cs 的类注释里（F4 / F5 / F7 记在本文件
// 对应的实现处，那三行的出处同样是真机 api_shape 那一行）。总表见 docs/parity/api-gap.md §24.7。

namespace Microsoft.UI.Reactor.Hosting;

internal static partial class FrameNavigation
{
    /// <summary>
    /// 给当前应用造出解析器。没有 <c>Application.Current</c>、或它没实现
    /// <c>IXamlMetadataProvider</c> 时，返回一个恒 null 的解析器——这两种情况下
    /// UWP 没有办法解析自定义页类型，导航过去就是崩溃。对齐官方 <c>:79-82</c>。
    /// </summary>
    /// <remarks>
    /// UWP 侧的类型是 <c>Windows.UI.Xaml.Application</c> +
    /// <c>Windows.UI.Xaml.Markup.IXamlMetadataProvider</c>（官方那两个在
    /// <c>Microsoft.UI.Xaml</c> 下）。我们的 <c>ReactorApplication</c> 自己实现了这个接口，
    /// 内部按登记顺序串起各控件库的提供程序（<c>ReactorApplication.cs:64-77</c>），
    /// 所以"问 Application"这一步在 UWP 拿到的就是那条链的答案，与官方同构。
    /// <para>
    /// 实测注意（F3）：这个解析器对<b>投影类型</b>返回 null（<c>GetXamlType(typeof(Page))=null</c>），
    /// 对第三方控件库的投影类型返回对象。所以它只能在
    /// <see cref="CanResolvePageType"/> 的特性判据<b>之后</b>再问，绝不能拿它的答案
    /// 单独当"能不能导航"的结论。
    /// </para>
    /// </remarks>
    internal static Func<Type, object?> CurrentApplicationResolver()
        => WindowsUIApplication.Current is Windows.UI.Xaml.Markup.IXamlMetadataProvider provider
            ? provider.GetXamlType
            : static _ => null;

    /// <summary>
    /// 校验目标可解析，然后把 <paramref name="pageType"/> 交给 <paramref name="frame"/> 导航。
    /// 对齐官方 <c>:92-130</c>。
    /// </summary>
    /// <returns>
    /// 导航已经交给 UWP 时为 <c>null</c>；否则返回拒绝原因（或从 <c>Navigate</c> 里接住的异常），
    /// 由调用方走元素的导航失败回调上报。
    /// </returns>
    internal static Exception? TryNavigate(
        Frame frame,
        Type pageType,
        object? parameter)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(pageType);

        if (!CanResolvePageType(pageType, CurrentApplicationResolver()))
            return new InvalidOperationException(BuildUnresolvableMessage(pageType));

        try
        {
            // Frame 有 1 参、2 参、3 参三个重载（实测 F4：(Type) / (Type,Object) /
            // (Type,Object,NavigationTransitionInfo)）。官方 :105-109 挑 1 参重载，
            // 理由是 2 参重载会把 null 参数装进导航条目。UWP 这边现读实测过：
            // Navigate(typeof(Page), null) 从 Navigated 里读到的 param 仍是 null（F7），
            // 两条路在本平台<b>没有可观测差异</b>——但还是照官方挑 1 参，
            // 免得将来官方改了判据而我们因为"这条平台不敏感"漏跟。
            if (parameter is null) frame.Navigate(pageType);
            else frame.Navigate(pageType, parameter);
            return null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            // 同样是<b>故意的宽捕获</b>（官方 :112-129）。这里要外传的是"页面构造函数"
            // 那种任意应用代码抛的东西，把它引到元素声明的导航失败通道上，
            // 换成类型清单就等于允许一个没预料到的构造函数异常逃出挂载流程——
            // 而这条臂存在的目的正是防止那件事。
            //
            // 失败有两条互斥的表现：要么 UWP 响 NavigationFailed（元素那侧的 trampoline
            // 会标 Handled，于是 Navigate 正常返回、我们走不到这里），要么直接从
            // Navigate 里抛出来（F6 实测的 Border 那发就是这个）。这条臂管第二种。
            return ex;
        }
    }
}
