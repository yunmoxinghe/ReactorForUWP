using Microsoft.UI.Reactor;
using UwpTemplateReactor;

// 与 ReactorGallery 同形：global 命名空间的 App，由 ReactorApp.Run<TRoot, TApp>
// 在 Application.Start 回调里 new App() 实例化。EntryPoint="App" 指向本类型。
// 应用侧不写任何启动逻辑——资源引导（BootstrapWinUi2Resources）由 ReactorApplication
// 基类在其构造函数里排入 UI 队列，先于 OnLaunched 执行。
// 对齐官方 App.xaml.cs：构造函数只做 InitializeComponent() 的等价物，不读磁盘。
// 持久化设置改为在根组件（AppShell）创建时按需加载（TemplateState.EnsureLoaded），
// 时机与官方 OnLaunched 里首次建 Frame 时的 LoadSettings() 一致。
public sealed partial class App : ReactorApplication
{
    public App()
    {
        // 语言覆盖诊断臂（默认关闭，见 LocaleProbe）。必须在任何资源读取之前，
        // 因此放在构造函数最前面；基类的资源引导只是排进 UI 队列，尚未执行。
        LocaleProbe.ApplyIfRequested();
    }
}
