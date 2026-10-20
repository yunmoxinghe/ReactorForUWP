using System;
using Windows.UI.ViewManagement;
using WindowsUIApplication = Windows.UI.Xaml.Application;

namespace Microsoft.UI.Reactor;

/// <summary>
/// 顶层入口，对齐官方 Microsoft.UI.Reactor 的 <c>ReactorApp.Run&lt;TRoot&gt;()</c> 写法：
/// <code>
/// public static void Main(string[] args) => ReactorApp.Run&lt;MyRoot&gt;("标题", 800, 600);
/// </code>
/// UWP 要求先构造 Application 再由系统调用 OnLaunched，因此这里仍走
/// <c>Application.Start</c>，只是把官方的窗口参数透传给宿主。
/// </summary>
public static class ReactorApp
{
    private static WindowSpec _spec = new();
    private static ReactorWindow? _primaryWindow;

    /// <summary>
    /// 本进程的<b>那一个</b>窗口。官方同名成员在 <c>ReactorApp</c> 上由
    /// <c>ElectPrimaryWindow</c> 从多窗口注册表里选出来；UWP 面上第二窗口要靠
    /// <c>CoreWindow.CreateCurrentView()</c>，而它已从本 SDK 投影里删除（现读，见 §23）
    /// ⇒ 这里不是"注册表里的第一个"，而是"结构上只可能有这一个"。
    /// 挂上之前为 <c>null</c>（无头环境、或在 <c>OnLaunched</c> 之前读）。
    /// </summary>
    public static ReactorWindow? PrimaryWindow => _primaryWindow;

    /// <summary>启动期生效的窗口规格（由 <see cref="Run{TRoot}(string,double?,double?)"/> 或
    /// <see cref="Run{TRoot}(WindowSpec)"/> 写入，默认是空规格）。</summary>
    internal static WindowSpec CurrentSpec => _spec;

    /// <summary>窗口标题（由 <see cref="Run{TRoot}(string, double?, double?)"/> 设置）。</summary>
    internal static string? Title => _spec.Title;

    internal static double? PreferredWidth => _spec.Width;

    internal static double? PreferredHeight => _spec.Height;

    /// <summary>
    /// UI 线程的 dispatcher，供跨线程导航 marshal 使用（对齐官方同名成员）。
    /// </summary>
    /// <remarks>
    /// 由 <c>ReactorHost</c> 在 UI 线程构造时捕获（<c>GetForCurrentThread</c> 在非 UI
    /// 线程返回 <see langword="null"/>）。导航句柄的改栈 API（<c>Navigate</c> /
    /// <c>GoBack</c> / …）在检测到调用方不在 UI 线程时，靠它把整次变更 marshal 回去，
    /// 避免"栈编辑 + 事件触发 + 重渲染"三方同时各跑各的。
    /// <para>
    /// 为 <see langword="null"/> 时（尚未启动，或无头测试环境）跨线程调用会
    /// <b>抛异常</b>而非静默降级 —— 这是官方的刻意选择，别改成静默失败。
    /// </para>
    /// </remarks>
    public static Windows.System.DispatcherQueue? UIDispatcher { get; internal set; }

    /// <summary>启动一个以 <typeparamref name="TRoot"/> 为根组件的 Reactor 应用。</summary>
    public static void Run<TRoot>(
        string title = "Reactor App",
        double? width = null,
        double? height = null)
        where TRoot : Microsoft.UI.Reactor.Core.Component, new()
    {
        _spec = new WindowSpec { Title = title, Width = width, Height = height };

        WindowsUIApplication.Start(_ => new ReactorAppApplication<TRoot>());
    }

    /// <summary>
    /// 用一份 <see cref="WindowSpec"/> 启动应用（对标官方 <c>ReactorApp.Run(WindowSpec, …)</c>）。
    /// </summary>
    /// <remarks>
    /// 【形状差】官方那个重载的根是委托（<c>Func&lt;Component&gt;</c>），因为 WinUI 3 由
    /// <c>ReactorApp</c> 自己造窗口；UWP 必须先有一个 <c>Application</c> 实体类型让系统去激活，
    /// 所以这里保留泛型参数。<b>规格里未声明的那 29 个字段在这里同样不存在</b>——
    /// 写它们的代码在本库编译不过，这是刻意的（见 WindowSpec 文件头）。
    /// </remarks>
    public static void Run<TRoot>(WindowSpec spec)
        where TRoot : Microsoft.UI.Reactor.Core.Component, new()
    {
        ArgumentNullException.ThrowIfNull(spec);
        spec.Validate();
        _spec = spec;

        WindowsUIApplication.Start(_ => new ReactorAppApplication<TRoot>());
    }

    /// <summary>
    /// 由宿主在 <c>OnLaunched</c> 里调用：把框架建好的那一个窗口包成
    /// <see cref="ReactorWindow"/> 并登记为 <see cref="PrimaryWindow"/>。幂等。
    /// </summary>
    internal static ReactorWindow AttachPrimaryWindow(global::Reactor.Uwp.Hosting.ReactorHost host)
        => _primaryWindow ??= new ReactorWindow(_spec, host);

    /// <summary>把窗口标题/首选尺寸应用到当前视图（由宿主在 OnLaunched 中调用）。</summary>
    internal static void ApplyWindowSpec()
    {
        var view = ApplicationView.GetForCurrentView();

        view.Title = _spec.Title;

        // 两条轴都给齐了才覆盖初始尺寸；任一为 null 就一次都不设，
        // 让系统按它给新窗口的默认尺寸来（官方同语义：null = 不覆盖）。
        if (_spec.Width is { } w && _spec.Height is { } h)
        {
            ApplicationView.PreferredLaunchWindowingMode =
                ApplicationViewWindowingMode.PreferredLaunchViewSize;
            ApplicationView.PreferredLaunchViewSize = new Windows.Foundation.Size(w, h);
        }
    }
}

/// <summary>ReactorApp.Run 用的具体 Application（UWP 需要实体类型才能激活）。</summary>
/// <remarks>
/// CsWinRT1028：实现 WinRT 接口的类型（含父类型）必须声明为 partial，
/// 否则 trimming / AOT 下跨 ABI 传递会出问题。
/// </remarks>
internal sealed partial class ReactorAppApplication<TRoot> : global::Reactor.Uwp.Hosting.ReactorApplication<TRoot>
    where TRoot : Microsoft.UI.Reactor.Core.Component, new()
{
}
