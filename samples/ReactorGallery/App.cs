using Microsoft.UI.Reactor;
using WinUIGalleryReactor.Diagnostics;

// 与官方 WinAppSDK/UWP 模板同名的应用类：清单 EntryPoint="App" 指向这个真实类型，
// 由 ReactorApp.Run<TRoot, TApp> 在 Application.Start 回调里 new App() 实例化。
//
// 放在 global 命名空间，使 EntryPoint="App" 就是它的全限定名；消费方仍然没有
// App.xaml、没有自写 Main（顶级语句合成的入口保持不变）、不调用 Application.Start、
// 不读 Application.Resources。
// partial 是必需的：ReactorApplication 实现 IXamlMetadataProvider 等 WinRT 接口，
// CsWinRT 的 AOT 源生成器要为派生类生成 vtable/激活代码。不标 partial 时
// Native AOT 构建报 CsWinRT1028，运行时 XAML 激活链会失败（0xc000027b）。
public sealed partial class App : ReactorApplication
{
    public App()
    {
        // 证据：这行只可能由被实例化的 App 构造时写下；同时记录实际类型名。
        GalleryEntryDiagnostics.Log("APP_CTOR type=" + GetType().FullName);
    }
}
