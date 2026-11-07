// ─────────────────────────────────────────────────────────────────────────────
// Reactor（UWP 移植版）迁移桥接别名表（migration bridge）
//
// 为什么存在：官方 Microsoft.UI.Reactor 跑在 WinUI 3 上，平台类型全在
// `Microsoft.UI.Xaml.*` 命名空间；本库跑在 UWP + WinUI 2 双层，同一批平台类型
// 在 `Windows.UI.Xaml.*` 里。官方示例直接贴进消费方工程时，这些类型名会解析不到。
// 本文件随 NuGet 包以 contentFiles 形式自动编译进消费方，把常用平台类型名
// 桥接到 UWP 坐标，省去逐文件改 using。
//
// 设计红线（踩过的坑，改之前先读）：
//   1. 绝不做【命名空间级别名】（如 `Microsoft.UI.Xaml.Controls = Windows.UI.Xaml.Controls`）。
//      官方 `Microsoft.UI.Xaml.Controls` 是平台类型 + WinUI 2 控件（NumberBox /
//      NavigationView）的并集；UWP 拆成两半。命名空间整体桥接会把 WinUI 2 的
//      真实类型打断——消费方一旦也引 WinUI 2，直接编译失败。
//   2. 绝不给【控件做类型级别名】。`Button` / `Grid` / `Brush` 在本库里是 Reactor
//      工厂方法（`Button("x")` / `static Brush Brush(...)`）。别名成 XAML 控件类型
//      会把工厂调用打成「类型当方法调」。已逐项 grep 确认下列名字不是本库工厂。
//   3. 因此只桥接【平台值 / 事件 / 枚举 / 基类型】，它们是 XAML 类型、不是工厂：
//      SolidColorBrush / RoutedEventArgs / DependencyObject / DependencyProperty /
//      HorizontalAlignment / VerticalAlignment / FrameworkElement / UserControl /
//      Panel / ElementTheme / NavigationTransitionInfo / SelectionChangedEventArgs /
//      Symbol。
//   4. `Microsoft.UI.Text`（以及所有 `Microsoft.UI.Xaml.*` 全限定名写法）**不能**用
//      编译期别名桥接：C# 的 using 别名名必须是单个标识符，`Microsoft.UI.Text` 带点
//      非法（CS1002/CS1525）。这类命名空间前缀引用只能走
//      tools/migration/rewrite_usings.ps1 改文件。本桥接文件只救「简单名写法」
//      （如 `using Microsoft.UI.Xaml.Media;` 之后写 `SolidColorBrush`）。
//
// 本文件只给消费方（迁移探针 / 示例工程）编译，不编进 Reactor.dll 本身
// （见 Reactor.csproj 的 `<Compile Remove="MigrationBridge/**" />`——桥接是给消费方的，
//  本库不引，否则会与 handler 文件级别名相撞，CS1537）。
// ─────────────────────────────────────────────────────────────────────────────

global using SolidColorBrush = Windows.UI.Xaml.Media.SolidColorBrush;
global using RoutedEventArgs = Windows.UI.Xaml.RoutedEventArgs;
global using DependencyObject = Windows.UI.Xaml.DependencyObject;
global using DependencyProperty = Windows.UI.Xaml.DependencyProperty;
global using DependencyPropertyChangedEventArgs = Windows.UI.Xaml.DependencyPropertyChangedEventArgs;
global using HorizontalAlignment = Windows.UI.Xaml.HorizontalAlignment;
global using VerticalAlignment = Windows.UI.Xaml.VerticalAlignment;
global using FrameworkElement = Windows.UI.Xaml.FrameworkElement;
global using UserControl = Windows.UI.Xaml.Controls.UserControl;
global using Panel = Windows.UI.Xaml.Controls.Panel;
global using ElementTheme = Windows.UI.Xaml.ElementTheme;
global using NavigationTransitionInfo = Windows.UI.Xaml.Media.Animation.NavigationTransitionInfo;
global using SelectionChangedEventArgs = Windows.UI.Xaml.Controls.SelectionChangedEventArgs;
global using Symbol = Windows.UI.Xaml.Controls.Symbol;
