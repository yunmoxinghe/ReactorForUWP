using System.CodeDom.Compiler;
using System.Diagnostics;
using Windows.System;
using Windows.UI.Xaml;

namespace Microsoft.UI.Reactor;

/// <summary>
/// UWP XAML 编译器为 <c>App.xaml</c> 生成的 <c>App.g.i.cs</c> 的等价封装。
/// 让 <c>ReactorApplication</c> 的派生类可以按官方模板的形状写
/// <c>App()</c>，而不必在消费方工程引入 App.xaml。
/// </summary>
/// <remarks>
/// <para>
/// 依据：<c>Microsoft.Windows.UI.Xaml.Build.Tasks.dll</c> 里的
/// <c>Microsoft.Xaml.XamlCompiler.CodeGenerators.CSharpAppPass1.TransformText()</c>
/// （ilspycmd 反编译），以及本机真实构建产物
/// <c>%TEMP%\startup-bench\P1\obj\...\App.g.i.cs</c>。完整还原见
/// <c>notes/reference/app-xaml-entry-reverse.md</c> §4.2。
/// </para>
/// <para>
/// 官方生成的 <c>InitializeComponent()</c> 对 Application **不做**
/// <c>Application.LoadComponent</c>：只置 <c>_contentLoaded</c> 守卫、挂两个 DEBUG 钩子。
/// App.xbf 由 XAML 框架在构造函数返回后、首个 DispatcherQueue 回调之前内部物化，
/// 所以构造期读 <c>Application.Resources</c> 仍会抛 <c>COMException 0x8000FFFF</c>。
/// Reactor 的资源引导因此在构造函数里排队到 UI 队列（见 <see cref="ReactorApplication"/> 构造函数），
/// 与官方时序等价。Page 的 InitializeComponent 才走 LoadComponent，两者不能混为一谈。
/// </para>
/// </remarks>
public partial class ReactorApplication
{
    [GeneratedCode("Microsoft.Windows.UI.Xaml.Build.Tasks", "10.0.26100.9457")]
    private bool _contentLoaded;

    /// <summary>
    /// Equivalent of the XAML compiler-generated <c>App.InitializeComponent()</c>.
    /// Idempotent; safe to call from a derived App constructor more than once.
    /// </summary>
    [GeneratedCode("Microsoft.Windows.UI.Xaml.Build.Tasks", "10.0.26100.9457")]
    [DebuggerNonUserCode]
    public void InitializeComponent()
    {
        if (_contentLoaded)
            return;

        _contentLoaded = true;
#if DEBUG && !DISABLE_XAML_GENERATED_BINDING_DEBUG_OUTPUT
        DebugSettings.BindingFailed += (sender, args) =>
        {
            global::System.Diagnostics.Debug.WriteLine(args.Message);
        };
#endif
#if DEBUG && !DISABLE_XAML_GENERATED_BREAK_ON_UNHANDLED_EXCEPTION
        UnhandledException += (sender, e) =>
        {
            if (global::System.Diagnostics.Debugger.IsAttached)
                global::System.Diagnostics.Debugger.Break();
        };
#endif
    }
}
