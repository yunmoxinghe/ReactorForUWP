# 迁移探针：官方示例原样搬到我们库上的真实卡点

> 生成方式：`bash tools/migration/run_probe.sh`（默认小语料；`--full` 全量）。
> 语料清单在 `tests/Reactor.Migration/probe.manifest.txt`，探针工程是
> `tests/Reactor.Migration/Reactor.Migration.csproj`——**Library、不打包、不运行、只编译**，
> 文件从官方克隆的 `samples/` 直接 `Compile Include`，不拷进本仓库
> （所以它永远跟着官方 HEAD，也不引入第三方源码的许可负担）。本文是脚本产物，别手改。

**为什么用官方示例而不是我们写样例**：自己写只会写「我们已经会的那部分」，
探针永远绿、缺口永远看不见。`api_gap.sh` 那 471 个名义缺口回答的是"名字差集"，
回答不了"搬一段真代码会卡在哪"。这张表回答后者，所以它是排期队列。

## 本次读数

- 口径：**分组编译**（分组 = 每个官方 sample 项目单独一次编译，见边界 6）。本次编译 **34** 次。
- 语料文件：**354** 个（入口文件按 CS8802 规则移出 0 个；分母用的是真编进去的集合）
- 编译零错误的文件：**214** 个（其余 140 个至少有一处搬不过来）
- 只卡**形状码**的文件：**5** 个（错误全是 CS8802/CS8805/CS0227/CS0260 —— 探针工程
  是 Library、没开 unsafe，不是我们缺 API）。**搬得动 + 零错误 = 219 个**（口径见边界 7）
- 去重后的错误：**489** 条，落在 **460** 个独立卡点上
- 吞报审计：声明级错误 **416** 条 ｜ body 级错误 **62** 条 ｜ 
  自身带声明级错误、因此**自己的方法体读不到**的文件 **130** 个（这 130 个文件的 body 层缺口是下界，
  要等它们缺的类型补上以后下一轮才读得出）
- 分桶覆盖 **411** 个「名字 × 位置」对（与 460 不相等是预期的：一个卡点可以缺两个名字，
  而没有名字可抽的诊断（CS0227 / CS0538 / CS8802 那一族）不进桶）
- 判据可用性：UWP 元数据面 已加载（写法层判得动）

## 按错误码分档

| 错误码 | 条数 | 这一档是什么 |
|---|---|---|
| CS0234 | 271 | 命名空间下没有该子命名空间（**公开面的分法不同**：官方把类型分到 .Hooks/.Data/.Layout/.Controls，我们集中在 .Core） |
| CS0246 | 142 | 类型或命名空间整段没有（缺元素类型 / 缺值类型 / 缺包装） |
| CS1503 | 32 | 参数类型对不上（就是那几处破坏性签名差的真身） |
| CS0117 | 11 | 静态类型上没有该成员 |
| CS8805 | 10 | 顶层语句要求工程是可执行程序（探针刻意是 Library：不打包不运行。**不是缺口**） |
| CS0103 | 10 | 这个名字在当前上下文不存在（缺工厂 / 缺静态成员） |
| CS1061 | 5 | 类型有、成员没有（缺属性或缺 fluent 修饰符） |
| CS0411 | 3 | 泛型类型参数推不出来（官方那处靠重载/隐式类型把 T 推出来，我们形状不同形） |
| CS0227 | 3 | 样本文本里有指针语法，需要 unsafe（编译选项问题，**不是缺口**） |
| CS1501 | 1 | 重载个数/形状对不上 |
| CS0308 | 1 | （未归类，看原始 build 日志） |

## 卡点分桶（先问「这条该谁改」，再排队）

判据全部现场从权威来源生成，不维护白名单：**官方 `src/<项目>` 里声明过这个 name 没有**（类型名与命名空间
对任何码型都算；**成员名只在这个名字由 CS0103 / CS1061 / CS0117 / CS1501 报出来时才算**——不设这道闸门就会
把 `Button` 这类"改 using 就有"的名字记成真缺口，详见脚本头部坑 8）、
**`samples/` 里自己声明过没有**、**UWP 的编译面（平台 UnionMetadata + 我们引用的那版
WinUI 2 winmd）里有这个字符串没有**。三问依次判，判到就停。

| 桶 | 卡住的调用点数 | 名字条数 | 这一档怎么处理 |
|---|---|---|---|
| otherpkg | 219 | 19 | **范围决定**：官方把它放在核心包之外的项目里（`Reactor.Advanced` 的 Charting/Docking、`Reactor.Wrappers.Abstractions` 的源码生成特性…），那一包我们没搬 |
| writestyle | 92 | 34 | **改引用**：UWP 面上有这个类型，只是官方从 WinUI 3 合并后的 `Microsoft.UI.Xaml.*` 引用它（写法层，与补 API 分账） |
| external | 68 | 47 | **不是缺口**：官方 src 与 samples 都没有、UWP 面上也没有 —— 示例引的第三方包（`Microsoft.Data.Sqlite`、Copilot SDK 那一族） |
| real | 32 | 27 | **补 API**：官方核心包 `src/Reactor` 里有、我们编不出来。这就是队列 |

### 真缺口（real）——排期就按这张表（按卡住的调用点数降序，全列）

| 次数 | 名字 | 官方 src 里的位置 | 大致是什么 |
|---|---|---|---|
| 3 | `Page` | Reactor |  |
| 2 | `AccessibilityScanner` | Reactor |  |
| 2 | `Reconciler` | Reactor |  |
| 2 | `WindowSpec.AspectRatio` | Reactor |  |
| 1 | `Animations` | Reactor |  |
| 1 | `CommandHost` | Reactor | 命令族 |
| 1 | `MenuFlyoutItemBase` | Reactor |  |
| 1 | `MenuItems` | Reactor |  |
| 1 | `Microsoft.UI.Reactor.Controls.Validation.ValidationRuleDsl` | Reactor | 控件分节 |
| 1 | `Microsoft.UI.Reactor.Controls.Validation.ValidationVisualizerDsl` | Reactor | 控件分节 |
| 1 | `Microsoft.UI.Reactor.Diagnostics` | Reactor |  |
| 1 | `ReactorWindow.BeginDragMove` | Reactor |  |
| 1 | `ReactorWindow.CenterOnScreen` | Reactor |  |
| 1 | `ReactorWindow.SetOpacity` | Reactor |  |
| 1 | `ReactorWindow.State` | Reactor |  |
| 1 | `ReactorWindow.TaskbarItem` | Reactor |  |
| 1 | `RenderEachTime` | Reactor |  |
| 1 | `UseWindowPosition` | Reactor | 缺的钩子 |
| 1 | `WindowSpec.AspectRatioBasis` | Reactor |  |
| 1 | `WindowSpec.CornerStyle` | Reactor |  |
| 1 | `WindowSpec.IsMovableByBackground` | Reactor |  |
| 1 | `WindowSpec.Level` | Reactor |  |
| 1 | `WindowSpec.ResizeMode` | Reactor |  |
| 1 | `WindowSpec.ShowInSwitcher` | Reactor |  |
| 1 | `WindowSpec.ShowInTaskbar` | Reactor |  |
| 1 | `WindowSpec.SizeToContent` | Reactor |  |
| 1 | `WindowSpec.Style` | Reactor |  |

### 审计：real 里与 UWP 面**同名**的名字（可能是平台类型，不是我们的缺口）

判据"官方 src 声明过这个 name"看的是**名字**，而 `Page` 这种短名在官方 Reactor 里
是一个泛型记录（分页载荷），在 XAML 里是一个平台页基类——CS0246 报出来的字符串一模一样。
下面这些名字**同时**在 UWP 元数据面上出现过，所以每条都要人工核对归属。
**这是审计，不是换桶**：换桶得重算新旧读数的等式（见脚本头注坑 8），而这里只增信息不改判定。

| 次数 | 名字 | 响的错误码 | 卡住的文件 | 核对结论 |
|---|---|---|---|---|
| 1 | `Animations` | CS0103  | apps/animated-list-demo/App.cs  | **是真缺口**：CS0103（上下文里没有这个可调用名）= 缺工厂 / 缺静态成员，不是缺类型；UWP 面上那个同名字符串是 TypeRef 噪声（边界 4）。 |
| 1 | `MenuFlyoutItemBase` | CS0246  | apps/regedit/App.cs  | **是真缺口**：官方 `Core/Element.cs:2819` 声明 `public abstract record MenuFlyoutItemBase`，与 XAML 同名但是 Reactor 的类型；补的时候注意别与 `Windows.UI.Xaml.Controls.MenuFlyoutItemBase` 在同一个 using 下撞 CS0104。 |
| 1 | `MenuItems` | CS0103  | CommandingDemo/App.cs  | **是真缺口**：CS0103（上下文里没有这个可调用名）= 缺工厂 / 缺静态成员，不是缺类型；UWP 面上那个同名字符串是 TypeRef 噪声（边界 4）。 |
| 3 | `Page` | CS0246  | ReactorGallery/ControlPages/Navigation/FrameSamplePages.cs TransitionComparison.Xaml/PageA.xaml.cs TransitionComparison.Xaml/PageB.xaml.cs  | **不是缺口**：三处都是 `class X : Page`（XAML 页基类，UWP 面有 `Windows.UI.Xaml.Controls.Page`）；官方那个 `Page<,>` 我们早就有（`Core/InfiniteResource.cs`）。且这三个文件是 `.xaml.cs`，见下一个审计段。 |

### 审计：XAML code-behind（`.xaml.cs`）——探针形状卡住的语料

探针工程是 `Library`、没有 XAML 管线，所以 code-behind 里的 `InitializeComponent()`
永远编不过（它由兄弟 `.xaml` 的生成器提供）。这些文件现在多半被基类那一层的声明级
错误吞着（坑 6），补完基类也只会把 `InitializeComponent` 顶出来——**它们不该被算进
"补一个 API 就整文件转绿"的靶子**。列在这里是为了让那张表可信。

| 文件 | 本轮卡住它的名字 |
|---|---|
| `InteropFirst/App.xaml.cs` | Application(writestyle), LaunchActivatedEventArgs(writestyle), Window(writestyle) |
| `InteropFirst/MainWindow.xaml.cs` | Window(writestyle), WindowEventArgs(external) |
| `ReactorHostControlDemo/App.xaml.cs` | Application(writestyle), LaunchActivatedEventArgs(writestyle), Window(writestyle) |
| `ReactorHostControlDemo/MainWindow.xaml.cs` | Window(writestyle) |
| `TransitionComparison.Xaml/App.xaml.cs` | Application(writestyle), LaunchActivatedEventArgs(writestyle), Window(writestyle) |
| `TransitionComparison.Xaml/MainWindow.xaml.cs` | Microsoft.UI.Xaml.Media.Animation(writestyle), Window(writestyle) |
| `TransitionComparison.Xaml/PageA.xaml.cs` | Page(real) |
| `TransitionComparison.Xaml/PageB.xaml.cs` | Page(real) |

### 按文件反推：补哪个名字能让**整个文件**转绿

上面那张表数的是调用点，这一张数的是**文件**：把每个文件被哪些不同的名字卡住聚合起来
（同一个名字在一个文件里出现多次只算一次）。只有「这个文件的全部卡点就一个名字，
且这个名字在 real 桶」的文件，才是补一个 API 就整文件搬过来的文件——
其余文件要么缺多个名字，要么同时还卡在写法层/第三方，补 API 也转不了绿。

> **这张表吃两侧的位置数据**：类型级（CS0246 / CS0103 / CS0234）走 `posname.txt`，
> 成员级（CS0117 / CS1061 / CS1501 / CS7036）走 `posname.member.txt`。后者以前只有
> 名字没有位置，于是"类型补上之后成员还缺"那一族文件会集体假装只剩一个卡点
> （坑 10，实测 `apps/window-styles/Program.cs`：19 条错误里 16 条是成员级
> （11 CS0117 + 5 CS1061），在旧表上全部隐身，那张表只给它留了 1 个卡点）。
> 名字计数与分桶**不含**这份位置数据——并进去会让同一条缺口计两遍。

| 一个文件被几个名字卡住 | 文件数 |
|---|---|
| 1 | 99 |
| 2 | 14 |
| 3 | 10 |
| 4 | 3 |
| 5 | 3 |
| 7 | 2 |
| 16 | 1 |
| 29 | 1 |

只有 1 个卡点的文件按桶分：external 1 real 7 otherpkg 58 writestyle 33 。其中**真缺口独占**的有 **7** 个文件，按名字分组：

| 补这个名字能整文件转绿 | 文件 |
|---|---|
| 3 | `Page` |
| 1 | `Reconciler` |
| 1 | `Microsoft.UI.Reactor.Diagnostics` |
| 1 | `MenuFlyoutItemBase` |
| 1 | `Animations` |

### 官方放在核心包之外（otherpkg）：搬不搬是范围决定，不是能力缺口

| 次数 | 名字 | 官方项目 |
|---|---|---|
| 157 | `Microsoft.UI.Reactor.Charting` | Reactor.Advanced |
| 25 | `GenerateReactorWrapperAttribute` | Reactor.Wrappers.Abstractions |
| 11 | `Microsoft.UI.Reactor.Advanced` | Reactor.Advanced |
| 6 | `ToolWindow` | Reactor.Advanced |
| 5 | `Microsoft.UI.Reactor.Docking` | Reactor.Advanced |
| 2 | `Microsoft.UI.Reactor.Interop.WinForms` | Reactor.Interop.WinForms |
| 1 | `D3Color` | Reactor.Advanced |
| 1 | `Document` | Reactor.Advanced |
| 1 | `ForceGraphHandle` | Reactor.Advanced |
| 1 | `LinearScale` | Reactor.Advanced |
| 1 | `Microsoft.UI.Reactor.Devtools` | Reactor.Devtools |
| 1 | `Microsoft.UI.Reactor.Markdown` | Reactor.Advanced |
| 1 | `Microsoft.UI.Reactor.Wrappers` | Reactor.Wrappers.Abstractions |
| 1 | `TreeNode` | Reactor.Advanced,Reactor.Devtools |
| 1 | `WrapControlledAttribute` | Reactor.Wrappers.Abstractions |
| 1 | `WrapElementSlotAttribute` | Reactor.Wrappers.Abstractions |
| 1 | `WrapEventAttribute` | Reactor.Wrappers.Abstractions |
| 1 | `WrapLifecycleAttribute` | Reactor.Wrappers.Abstractions |
| 1 | `XamlIslandControl` | Reactor.Interop.WinForms |

### 写法层（writestyle）：改 using 就行，逐类型映射表另开

| 次数 | 名字 |
|---|---|
| 20 | `Microsoft.UI.Xaml.Media.Animation` |
| 7 | `Microsoft.UI.Text` |
| 7 | `Window` |
| 6 | `Microsoft.UI.Xaml.Media.Brush` |
| 5 | `Brush` |
| 5 | `Microsoft.UI.Xaml.Media.SolidColorBrush` |
| 4 | `Label` |
| 4 | `Microsoft.Windows` |
| 3 | `Application` |
| 3 | `LaunchActivatedEventArgs` |
| 3 | `Microsoft.UI.Xaml.HorizontalAlignment` |
| 2 | `Button` |
| 2 | `PermissionRequest` |
| 1 | `AppInstance` |
| 1 | `AutomationHeadingLevel` |
| 1 | `AutomationLandmarkType` |
| 1 | `AutomationLiveSetting` |
| 1 | `BorderThickness (重载)` |
| 1 | `CommunityToolkit.WinUI.Controls.ColorPicker` |
| 1 | `DispatcherQueue` |
| 1 | `Form` |
| 1 | `Grid` |
| 1 | `ListBox` |
| 1 | `Microsoft.Data` |
| 1 | `Microsoft.UI.Colors` |
| 1 | `Microsoft.UI.Input` |
| 1 | `Microsoft.UI.Xaml.Controls.AppBarButton` |
| 1 | `Microsoft.UI.Xaml.Controls.Slider` |
| 1 | `Microsoft.UI.Xaml.Controls.Symbol` |
| 1 | `Microsoft.UI.Xaml.Input` |
| 1 | `Microsoft.UI.Xaml.Media.Imaging` |
| 1 | `Microsoft.UI.Xaml.VerticalAlignment` |
| 1 | `TextBlock` |
| 1 | `TextBox` |

### 不是我们的账（samples + external）：列出来是为了让上面两张表可信

| 次数 | 名字 | 桶 |
|---|---|---|
| 5 | `SqliteParameter` | external |
| 4 | `CopilotClient` | external |
| 4 | `GitHub` | external |
| 3 | `AppActivationArguments` | external |
| 3 | `CommunityToolkit.WinUI.Controls.CameraPreview` | external |
| 3 | `Microsoft.WindowsAppSDK` | external |
| 2 | `CanvasDevice` | external |
| 2 | `CommunityToolkit.WinUI.Controls.TabbedCommandBar` | external |
| 2 | `CopilotSession` | external |
| 2 | `InputSystemCursorShape` | external |
| 2 | `Microsoft.UI.Dispatching` | external |
| 1 | `AppNotificationActivatedEventArgs` | external |
| 1 | `AppNotificationManager` | external |
| 1 | `CanvasDrawingSession` | external |
| 1 | `CanvasRenderTarget` | external |
| 1 | `CommunityToolkit.WinUI.Controls.ConstrainedBox` | external |
| 1 | `CommunityToolkit.WinUI.Controls.ContentSizer` | external |
| 1 | `CommunityToolkit.WinUI.Controls.DockPanel` | external |
| 1 | `CommunityToolkit.WinUI.Controls.GridSplitter` | external |
| 1 | `CommunityToolkit.WinUI.Controls.HeaderedContentControl` | external |
| 1 | `CommunityToolkit.WinUI.Controls.HeaderedItemsControl` | external |
| 1 | `CommunityToolkit.WinUI.Controls.HeaderedTreeView` | external |
| 1 | `CommunityToolkit.WinUI.Controls.ImageCropper` | external |
| 1 | `CommunityToolkit.WinUI.Controls.LayoutTransformControl` | external |
| 1 | `CommunityToolkit.WinUI.Controls.MetadataControl` | external |
| 1 | `CommunityToolkit.WinUI.Controls.MetadataItem` | external |
| 1 | `CommunityToolkit.WinUI.Controls.PropertySizer` | external |
| 1 | `CommunityToolkit.WinUI.Controls.RadialGauge` | external |
| 1 | `CommunityToolkit.WinUI.Controls.RangeSelector` | external |
| 1 | `CommunityToolkit.WinUI.Controls.RichSuggestBox` | external |
| 1 | `CommunityToolkit.WinUI.Controls.Segmented` | external |
| 1 | `CommunityToolkit.WinUI.Controls.StaggeredPanel` | external |
| 1 | `CommunityToolkit.WinUI.Controls.SuggestionRequestedEventArgs` | external |
| 1 | `CommunityToolkit.WinUI.Controls.SwitchPresenter` | external |
| 1 | `CommunityToolkit.WinUI.Controls.TokenItemAddingEventArgs` | external |
| 1 | `CommunityToolkit.WinUI.Controls.TokenizingTextBox` | external |
| 1 | `CommunityToolkit.WinUI.Controls.UniformGrid` | external |
| 1 | `CommunityToolkit.WinUI.Controls.WrapPanel` | external |
| 1 | `Microsoft.Graphics` | external |
| 1 | `PermissionDecision` | external |
| 1 | `PermissionInvocation` | external |
| 1 | `ResumeSessionConfig` | external |
| 1 | `SessionConfig` | external |
| 1 | `Splitter` | external |
| 1 | `SqliteConnection` | external |
| 1 | `System.Windows.Forms` | external |
| 1 | `WindowEventArgs` | external |

## 边界（读之前先看）

1. **`Microsoft.UI.Xaml` 那一族不是我们的 API 缺口。** 官方跑 WinUI 3，平台控件与 Mux 控件
   同在 `Microsoft.UI.Xaml.Controls`；UWP 侧拆成 `Windows.UI.Xaml.Controls` 与
   `Microsoft.UI.Xaml.Controls` 两半。这类要的是**逐类型改引用**（`Button` 归平台、
   `NumberBox` 归 Mux），是"写法层"的活，与本文"补了就能搬"这张账分开算。
   实测官方 354 个示例 `.cs` 里 263 个（74%）碰这一族。
2. **"次数"是卡住的调用点数，不是缺口个数。** 一个缺失类型会让每个使用点各响一条 CS0246
   （这正是它比名义缺口有用的地方：它衡量搬不动的代码量）；缺口个数看 `api-gap.md` §1。
   特性的 `Attribute` 简写双报已按"同一位置只留长名"归并（`[X]` 会同时报 `X` 与 `XAttribute`，
   实测不归并时 `GenerateReactorWrapper` 一族虚高到 50；留短名则查不到官方声明，会把作者向
   特性误判成第三方包）。泛型的元数（`IDataSource<>`、`Page<,>`）也在计数前剥掉。
3. 按目录整体取语料时文件之间互相引用，**漏一个文件会让它的引用方一起报错**，那一档落在
   `samples` 桶里。逐 app 取目录、或取单文件，别取半个目录。
4. 元数据面的判据是"字符串在 winmd 里出现过"，winmd 的字符串堆同时装**定义**与**引用**
   （TypeRef），所以它回答的是"这个坐标在 UWP 上存在吗"，正好是写法层要问的；
   代价是极短的名字（`Page`、`Item`）可能因为无关的同号字符串被判进写法层。读桶 3 时留意。
5. "补一个名字就整文件转绿"只统计**编译面**，不保证语义：官方示例里有些文件把类型名
   写对了但依赖的是那个包的运行时行为（例如 Charting 的示例即使能编也不会有图）。
   它衡量的是"搬这段代码要动几处"，不是"搬完能不能跑"——后者只有真机验证说得清。
6. **编译器会吞 body 层缺口（本表口径的由来）**。Roslyn 在同一次编译里只要见到一个
   打在类型声明上的未解析名字（基类 / 接口列表的 CS0246、CS0234），就把**整批方法体**
   的绑定跳过：CS0103 / CS1061 / CS0117 / CS7036 / CS0144 一条都不报。最小复现：往探针
   工程里加一句 `sealed class Base14 : NoSuchBase;`，另一个干净文件里
   `FlexColumn(NoSuchSymbolAtAll())` 的两条 CS0103 立刻消失；删掉那句又立刻回来。
   所以本表按官方 sample 的项目目录**分组编译**（每组一次，Sibling 引用照常成立）。
   残留的组内吞报已经量化在上面："自身带声明级错误的文件"那些行，它们的 body 层读数是
   **下界**——补上它们缺的类型，下一轮才会把"还缺哪些工厂 / 成员"顶出来。
   这也是"官方示例里 .Flex( / FlexColumn / FlexRow 调用上百处、旧读数却一个不响"的解释：
   不是我们的库有这些名字（全仓 grep 零命中），是编译器没报。名字层的账看 api-gap.md，
   它是集合比对，不吃这个亏。
7. **"零错误"与"搬得动"是两个数。** 探针工程刻意是 `Library`（不打包、不运行，见
   csproj 头注），所以带顶层语句的官方入口文件必然响 CS8805；样本里的指针语法必然响
   CS0227。这些是**探针形状**问题，不是 API 缺失，脚本单列成"只卡形状码的文件"。
   读"能搬多少"用 `搬得动 = 零错误 + 只卡形状码` 那一行，读"一处都卡不住"用零错误那一行。
   两个数都要报：把形状码并进缺口会夸大缺口，并进绿灯会夸大进度（两边都实测到过）。
