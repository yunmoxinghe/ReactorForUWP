using System;
using Windows.ApplicationModel.Activation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Markup;

namespace UwpLifecycleProbe;

/// <summary>
/// 对照组：不经过 Reactor 的启动链，直接 <c>Application.Start</c> + 一个最小
/// <see cref="Application"/> 子类。用来把"平台/布局问题"和"框架启动链问题"分开：
/// 打开 <c>LocalState\minimal.flag</c> 就跑这一条。
/// </summary>
/// <remarks>
/// 判读口径：
/// <list type="bullet">
/// <item>对照组能起来、Reactor 起不来 → 问题在框架启动链（<c>ReactorApp.StartApplication</c>
/// 那一段），与包布局无关。</item>
/// <item>对照组也起不来 → 问题在包布局/清单（松散注册缺 resources.pri 之类），
/// 与框架无关，先修部署再谈生命周期。</item>
/// </list>
/// <para>
/// <b>实测结论（2026-11-03）：这条对照路线本身不成立，不能用它判断环境好坏。</b>
/// 裸 <see cref="Application"/> 子类在 UWP 下无法完成激活——即使补上
/// <c>WinRT.ComWrappersSupport.InitializeComWrappers()</c> 与 <see cref="IXamlMetadataProvider"/>
/// 实现，仍在 <c>PLAIN_APP_CONSTRUCTED</c> 之后以 stowed exception 0xc000027b 结束
/// （WER 签名为 E_NOINTERFACE 0x80004002，模块 Windows.UI.Xaml.dll，托管侧零异常可捕）。
/// 同一台机器上走 `ReactorApplication` 的冒烟应用与探针都能正常起到 OnLaunched，
/// 说明环境没问题，是"纯手搓 Application 子类"这条路走不通。
/// </para>
/// <para>
/// 保留它的用途只剩一个：确认某个改动是否改变了激活期的表现（日志能到哪一行）。
/// 真正的对照组应当是"同一条启动链、关掉某个可疑环节"，而不是另写一个 App。
/// </para>
/// </remarks>
public sealed class PlainApp : Application, IXamlMetadataProvider
{
    /// <summary>
    /// UWP 的 XAML 激活链会对 Application 对象 QI <see cref="IXamlMetadataProvider"/>；
    /// 拿不到就抛 E_NOINTERFACE（0x80004002），在 OnLaunched 之前以 stowed exception
    /// 0xc000027b 结束进程 —— 且**没有任何托管异常可捕获**。带 App.xaml 的工程由
    /// XAML 编译器生成该实现，纯代码工程必须自己写。这里直接转给 WinUI 2 的
    /// 控件元数据 provider（与 ReactorApplication 的回退分支同一做法）。
    /// </summary>
    /// <remarks>
    /// 懒建：<c>XamlControlsXamlMetaDataProvider</c> 的构造时机敏感，放在 Application
    /// 构造函数里可能撞上 E_UNEXPECTED；等到 XAML 真正来问类型时再建是安全的。
    /// </remarks>
    private IXamlMetadataProvider? _metadata;
    private IXamlMetadataProvider Metadata
    {
        get
        {
            if (_metadata is not null) return _metadata;
            Evidence.Log("PLAIN_META_CTOR_BEGIN Microsoft.UI.Xaml.XamlTypeInfo.XamlControlsXamlMetaDataProvider");
            try
            {
                _metadata = new Microsoft.UI.Xaml.XamlTypeInfo.XamlControlsXamlMetaDataProvider();
                Evidence.Log("PLAIN_META_CTOR_OK");
            }
            catch (Exception ex)
            {
                Evidence.Log($"PLAIN_META_CTOR_THROW {Evidence.Flatten(ex)}");
                throw;
            }
            return _metadata;
        }
    }

    // XAML 启动期会成百上千次地问类型，全量落盘会淹掉其它证据；只记前若干条 + 计数。
    private static int _metaCalls;

    public IXamlType? GetXamlType(Type type)
    {
        var result = Metadata.GetXamlType(type);
        LogMeta($"type={type.FullName}", result);
        return result;
    }

    public IXamlType? GetXamlType(string fullName)
    {
        var result = Metadata.GetXamlType(fullName);
        LogMeta($"name={fullName}", result);
        return result;
    }

    public XmlnsDefinition[] GetXmlnsDefinitions() => Metadata.GetXmlnsDefinitions();

    private static void LogMeta(string what, object? result)
    {
        var n = System.Threading.Interlocked.Increment(ref _metaCalls);
        if (n <= 8)
            Evidence.Log($"PLAIN_META#{n} GetXamlType({what}) -> {(result is null ? "null" : "ok")}");
        else if (n == 9)
            Evidence.Log("PLAIN_META ... 后续调用不再逐条记录");
    }

    public static void Start()
    {
        Evidence.Log("PLAIN_START_BEGIN");
        try
        {
            // 必需：CsWinRT 的 CCW 工厂。没有它，原生 XAML 对托管 Application 对象做
            // 任何 QI（IApplicationOverrides / IXamlMetadataProvider）都返回
            // E_NOINTERFACE(0x80004002)，随后以 stowed exception 0xc000027b fail-fast，
            // 托管侧一个异常都看不到。ReactorApp.InitProcess 里做的就是这一句。
            WinRT.ComWrappersSupport.InitializeComWrappers();
            Evidence.Log("PLAIN_COMWRAPPERS_OK");

            Application.Start(p =>
            {
                Evidence.Log($"PLAIN_CALLBACK thread={Environment.CurrentManagedThreadId}");
                _ = new PlainApp();
                Evidence.Log("PLAIN_APP_CONSTRUCTED");
            });
            Evidence.Log("PLAIN_START_RETURNED");
        }
        catch (Exception ex)
        {
            Evidence.Log($"PLAIN_START_THROW {Evidence.Flatten(ex)}");
            throw;
        }
    }

    public PlainApp()
    {
        // 构造里**不**碰 Resources：UWP 下 `new XamlControlsResources()` 在 Application
        // 构造函数阶段会抛 E_UNEXPECTED（0x8000FFFF）→ stowed exception 0xc000027b。
        // 资源引导必须挪到 OnLaunched（旧仓 ReactorApplication.BootstrapWinUi2 的老结论）。
        Evidence.Log("PLAIN_CTOR");
    }

    private static bool SkipResources
    {
        get
        {
            try
            {
                var local = Windows.Storage.ApplicationData.Current.LocalFolder.Path;
                return System.IO.File.Exists(System.IO.Path.Combine(local, "noresources.flag"));
            }
            catch
            {
                return false;
            }
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Evidence.Log($"PLAIN_ONLAUNCHED_ENTER windowCurrent={(Window.Current is null ? "null" : "non-null")}");
        base.OnLaunched(args);
        Evidence.Log("PLAIN_ONLAUNCHED_BASE_DONE");

        // 资源引导的正确时机：OnLaunched、且早于任何 WinUI 控件创建。
        // 先 Initialize 元数据 provider，再合并 XamlControlsResources —— 与旧仓
        // ReactorApplication.BootstrapWinUi2 的做法一致。
        if (SkipResources)
        {
            Evidence.Log("PLAIN_XAML_CONTROLS_RESOURCES_SKIPPED");
        }
        else
        {
            try
            {
                Microsoft.UI.Xaml.XamlTypeInfo.XamlControlsXamlMetaDataProvider.Initialize();
                Evidence.Log("PLAIN_MUX_PROVIDER_INITIALIZED");
                Resources.MergedDictionaries.Add(new Microsoft.UI.Xaml.Controls.XamlControlsResources());
                Evidence.Log("PLAIN_XAML_CONTROLS_RESOURCES_OK");
            }
            catch (Exception ex)
            {
                Evidence.Log($"PLAIN_RESOURCES_THROW {Evidence.Flatten(ex)}");
            }
        }

        if (Window.Current is { } window)
        {
            window.Content = new TextBlock { Text = "plain" };
            Evidence.Log("PLAIN_CONTENT_SET");
        }

        // HWND 获取路线验证：UWP 的 Window 不实现 WinUI 3 的 IWindowNative，
        // 唯一可行路线是 CoreWindow 上的 ICoreWindowInterop。
        try
        {
            var coreWindow = Windows.UI.Core.CoreWindow.GetForCurrentThread();
            Evidence.Log($"PLAIN_COREWINDOW={(coreWindow is null ? "null" : "non-null")}");
            var interop = (ICoreWindowInterop)(object)coreWindow!;
            Evidence.Log($"PLAIN_HWND 0x{interop.WindowHandle:X}");
        }
        catch (Exception ex)
        {
            Evidence.Log($"PLAIN_HWND_THROW {Evidence.Flatten(ex)}");
        }
    }

    [System.Runtime.InteropServices.ComImport]
    [System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    [System.Runtime.InteropServices.Guid("45D64A29-A63E-4CB6-B498-5781D298CB4F")]
    private interface ICoreWindowInterop
    {
        // vtable: IUnknown(3) → get_WindowHandle 是第 4 个槽位
        System.IntPtr WindowHandle { get; }
    }
}
