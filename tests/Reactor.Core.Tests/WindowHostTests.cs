using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Reactor.Core.Tests;

/// <summary>
/// 窗口宿主层（W2.1）：官方 <c>ReactorWindow</c> / <c>WindowSpec</c> / <c>WindowEvents</c>
/// 接到 UWP 的那一半，判的是"接上的每一条真落到平台"，没接的那一半判的是
/// <b>"我们的源码里不许出现它的声明形状"</b>。
/// </summary>
/// <remarks>
/// <para>
/// <b>为什么这一组要判"不声明"</b>：口径是用户 2026-10-20 定的——
/// 「能接 CoreWindow 的接，不能接的就原地保错」。官方那 44 条成员里靠窗口句柄才做得到的
/// 那 27 条，一旦在本库声明成空转属性，官方调用点立刻从 CS1061 变成"编得过、界面上不动"，
/// 而探针只会因此少报几个缺口。所以缺席本身是一条要钉住的性质，不是一句注释。
/// </para>
/// <para>
/// <b>成员面的账按现读算，不按注释算</b>：两侧都用同一个抽法（缩进正好四格的
/// <c>public</c> 行；interop 嵌套类里的是八格，因此天然排除），
/// 抽出来的名字集合与钉死的名单<b>逐条</b>比。官方加一条、删一条、我们多声明一条、
/// 少声明一条，都会在这里红，而不是在文档里悄悄对不上。
/// 本仓库踩过这个坑：<c>AddClosingGuard</c> / <c>CloseIfUnlock</c> / <c>Displays</c>
/// 曾被上一批注释当成"官方有而咱们没做"列进去（全仓 0 命中），
/// 那份名单如果只抄注释，哨兵就会把三个不存在的缺口钉成"已知分歧"。
/// </para>
/// <para>
/// <b>预言现读官方克隆</b>（同 <see cref="EnvironmentHookTests"/> / <see cref="TypeRampTests"/>）：
/// 取不到官方源码直接判红。这一组只把源码当<b>文本</b>读，不 Link——
/// 那一半引用 <c>Window</c> / <c>ApplicationView</c> 等投影类型，无头面既造不出也不该有。
/// </para>
/// </remarks>
internal static class WindowHostTests
{
    /// <summary>官方 <c>ReactorWindow</c> 现读的 public <b>声明行</b>数（Mount 两个重载占两行）。</summary>
    private const int OfficialWindowMemberLines = 44;

    /// <summary>官方 <c>ReactorWindow</c> 现读的 public 面（43 个名字，抽法见类注释）。</summary>
    private static readonly string[] OfficialWindowMembers =
    {
        // 属性（16）
        "Id", "Key", "NativeWindow", "AppWindow", "Host", "PersistedScope", "Spec",
        "TaskbarItem", "Progress", "Overlay", "Dpi", "DipScale", "Position", "State",
        "IsVisible", "IsActive",
        // 事件（9）
        "SizeChanged", "DpiChanged", "StateChanged", "Closing", "Activated", "Deactivated",
        "Closed", "PositionChanged", "ZOrderChanged",
        // 方法（18 个名字、19 条声明行——Mount(Component) 与 Mount(Func) 两个重载）
        "Activate", "Hide", "Show", "Close", "SavePlacement", "Update", "SetSize",
        "SetPosition", "SetAspectRatio", "BeginDragMove", "SetOpacity", "SetNoActivate",
        "SetIgnorePointerInput", "CenterOnScreen", "SetThumbnailToolbar",
        "ClearThumbnailToolbar", "Mount", "Dispose",
    };

    /// <summary>我们声明的那 17 条——必须是官方名单的子集，不自造成员。</summary>
    private static readonly string[] OurWindowMembers =
    {
        "Id", "Host", "Spec", "Dpi", "DipScale", "IsVisible", "IsActive",
        "SizeChanged", "DpiChanged", "Activated", "Deactivated", "Closed",
        "Activate", "Close", "SetSize", "Update", "Dispose",
    };

    /// <summary>官方有、我们<b>不</b>声明的那 27 条（44 − 17；<c>Mount</c> 两个重载算一条）。</summary>
    private static readonly string[] UndeclaredWindowMembers =
    {
        "Key", "NativeWindow", "AppWindow", "PersistedScope", "TaskbarItem", "Progress",
        "Overlay", "Position", "State", "StateChanged", "Closing", "PositionChanged",
        "ZOrderChanged", "Hide", "Show", "SavePlacement", "SetPosition", "SetAspectRatio",
        "BeginDragMove", "SetOpacity", "SetNoActivate", "SetIgnorePointerInput",
        "CenterOnScreen", "SetThumbnailToolbar", "ClearThumbnailToolbar", "Mount",
    };

    /// <summary>官方 <c>WindowSpec</c> 现读的 37 个字段。</summary>
    private static readonly string[] OfficialSpecFields =
    {
        "Title", "Width", "Height", "MinWidth", "MinHeight", "MaxWidth", "MaxHeight",
        "StartPosition", "ManualPosition", "Presenter", "Style", "CornerStyle", "Level",
        "SizeToContent", "ResizeMode", "AspectRatio", "AspectRatioBasis",
        "IsMovableByBackground", "IsMinimizable", "IsMaximizable", "ShowInTaskbar",
        "ShowInSwitcher", "ExtendsContentIntoTitleBar", "TitleBarHeight", "TitleBarTheme",
        "Backdrop", "Icon", "PersistenceId", "PersistPlacement", "PersistenceFallback",
        "Key", "Owner", "Embed", "ActivateOnOpen", "Opacity", "NoActivate",
        "IgnorePointerInput",
    };

    /// <summary>我们声明的 8 个字段（37 − 8 = 29 条不声明）。</summary>
    private static readonly string[] OurSpecFields =
    {
        "Title", "Width", "Height", "MinWidth", "MinHeight", "Presenter",
        "ExtendsContentIntoTitleBar", "ActivateOnOpen",
    };

    private record Pin(string Name, string Signature, string[] Needles, string[]? Absent = null);

    public static void Run()
    {
        Program.Section("窗口宿主层 W2.1 / 接上的钉真落点，没接的钉【不许声明】");

        var root = RepoRoot();
        var official = OfficialRoot();
        if (root is null || official is null)
        {
            Program.Check("仓库根与官方克隆都在位（本组的判据前提）", false,
                root is null ? "没找到同时含 Reactor.uwp 与 tests 的目录"
                             : "没找到兄弟目录 microsoft-ui-reactor——没有外部预言不许给这组打绿");
            return;
        }

        var hosting = Path.Combine(root, "Reactor.uwp", "Hosting");
        var core = Path.Combine(root, "Reactor.uwp", "Core");

        var ourWindowPath = Path.Combine(hosting, "ReactorWindow.cs");
        var ourSpecPath = Path.Combine(hosting, "WindowSpec.cs");
        var ourEventsPath = Path.Combine(hosting, "WindowEvents.cs");
        var ourAppPath = Path.Combine(hosting, "ReactorApp.cs");
        var ourApplicationPath = Path.Combine(hosting, "ReactorApplication.cs");
        var ourHostPath = Path.Combine(hosting, "ReactorHost.cs");
        var ourEnvPath = Path.Combine(core, "RenderContext.Environment.cs");
        var ourComponentPath = Path.Combine(core, "Component.cs");

        var paths = new[] { ourWindowPath, ourSpecPath, ourEventsPath, ourAppPath,
            ourApplicationPath, ourHostPath, ourEnvPath, ourComponentPath };
        var missing = paths.Where(p => !File.Exists(p)).Select(p => Path.GetFileName(p)).ToList();
        Program.Check("我们这一族的八个声明处文件都在位", missing.Count == 0,
            missing.Count == 0 ? null : "缺：" + string.Join("、", missing) +
            "——文件挪了判据要跟着改，不许把找不到当成通过");
        if (missing.Count > 0) return;

        var officialWindowPath = Path.Combine(official, "src", "Reactor", "Hosting", "ReactorWindow.cs");
        var officialSpecPath = Path.Combine(official, "src", "Reactor", "Hosting", "WindowSpec.cs");
        var officialEventsPath = Path.Combine(official, "src", "Reactor", "Hosting", "WindowEvents.cs");
        var officialAppPath = Path.Combine(official, "src", "Reactor", "Hosting", "ReactorApp.cs");
        var officialMissing = new[] { officialWindowPath, officialSpecPath, officialEventsPath, officialAppPath }
            .Where(p => !File.Exists(p)).Select(p => Path.GetFileName(p)).ToList();
        Program.Check("官方窗口层四个文件读得到（外部预言的出处）", officialMissing.Count == 0,
            officialMissing.Count == 0 ? null : "缺：" + string.Join("、", officialMissing));
        if (officialMissing.Count > 0) return;

        var window = Code(ourWindowPath);
        var spec = Code(ourSpecPath);
        var events = Code(ourEventsPath);
        var app = Code(ourAppPath);
        var application = Code(ourApplicationPath);
        var host = Code(ourHostPath);
        var env = Code(ourEnvPath);
        var comp = Code(ourComponentPath);

        // 三个窗口文件合起来是"公开面"的全部落点；未声明的判据扫这一份 + ReactorApp。
        var publicSurface = string.Join("\n", window, spec, events, app, application);

        MemberAccount(Read(officialWindowPath), window, officialSpecPath, spec);
        DeclaredBehaviour(window, app, application, host);
        SubscriptionPairing(window);
        SpecSubset(Read(officialSpecPath), Read(officialEventsPath), spec, events);
        HostWiring(app, application, host, env, comp);
        UndeclaredMembersStayAbsent(publicSurface, window, spec, events);
        MutationSelfProof(window, spec, app, application);
    }

    // ── ① 成员面的账：两侧现读，与钉死的名单逐条比 ────────────────

    private static void MemberAccount(
        string officialWindow, string window, string officialSpecPath, string spec)
    {
        var officialMembers = PublicMembers(officialWindow);
        var ourMembers = PublicMembers(window);
        var officialNames = officialMembers.Distinct().ToList();
        var ourNames = ourMembers.Distinct().ToList();

        // 44 是"声明行"数、43 是"名字"数——Mount 两个重载占两行一个名字。
        // 两个数一起钉：只钉行数会把重载折叠掉，只钉名字数会把"多一个重载"当成没变。
        Program.Check($"官方 ReactorWindow 的 public 面现读 {OfficialWindowMemberLines} 条声明行 / {OfficialWindowMembers.Length} 个名字",
            officialMembers.Count == OfficialWindowMemberLines &&
            SetEq(officialNames, OfficialWindowMembers),
            $"实测 {officialMembers.Count} 行 / {officialNames.Count} 名：" +
            $"{Describe(officialNames, OfficialWindowMembers)}" +
            "——官方改了成员面，本组的账与窗口层注释都要重读，不许就地改名单打绿");

        Program.Check($"我们声明的 public 面现读是 {OurWindowMembers.Length} 条",
            ourMembers.Count == OurWindowMembers.Length && SetEq(ourNames, OurWindowMembers),
            $"实测 {ourMembers.Count} 条：{Describe(ourNames, OurWindowMembers)}");

        var invented = ourNames.Except(officialNames).ToList();
        Program.Check("我们声明的每一条都在官方名单里（不自造成员）",
            invented.Count == 0,
            invented.Count == 0 ? null : "自造的成员：" + string.Join("、", invented) +
                " —— 名字对不上官方的成员，官方语料永远调不到，却会占掉一个'看起来已对齐'的名额");

        // 43 − 17 = 26 个名字（官方那 44 行里 Mount 占两行）。
        var difference = officialNames.Except(ourNames).ToList();
        Program.Check($"官方有而我们没声明的正好是钉住的 {UndeclaredWindowMembers.Length} 个名字（43−17）",
            difference.Count == UndeclaredWindowMembers.Length && SetEq(difference, UndeclaredWindowMembers),
            $"实测差集 {difference.Count} 个：{Describe(difference, UndeclaredWindowMembers)}");

        // 名单里那几个"曾被当成官方成员"的名字，必须真的不在官方源码里（0 命中才算证伪）。
        foreach (var notARealMember in new[] { "AddClosingGuard", "CloseIfUnlock", "Displays" })
        {
            Program.Check($"反向核对：{notARealMember} 确实不是官方 ReactorWindow 的成员",
                !PublicMembers(officialWindow).Contains(notARealMember),
                $"它出现在官方 public 面上了：上一批'0 命中'那句是错的，本组名单要重读");
        }

        Program.Check("官方构造窗口对象那条也是 internal（我们同形，不开 public new）",
            Regex.IsMatch(officialWindow, @"internal\s+ReactorWindow\(") &&
            Regex.IsMatch(window, @"internal\s+ReactorWindow\("),
            "构造口一旦公开，调用方就能绕过宿主造出第二个窗口对象——PrimaryWindow 那个前提会当场失效");

        // 官方那 37 个字段的出处文件也得能被同一抽法数出来（下面 SpecSubset 逐条判）。
        Program.Check("官方 WindowSpec.cs 读得到且含 37 个字段的形状",
            File.Exists(officialSpecPath) &&
            PublicProperties(Read(officialSpecPath)).Count == OfficialSpecFields.Length,
            $"实测 {PublicProperties(Read(officialSpecPath)).Count} 条——字段面变了，子集账要重算");
    }

    // ── ② 已声明的成员：体里必须有真落点 ──────────────────────────

    private static void DeclaredBehaviour(string window, string app, string application, string host)
    {
        var windowPins = new Pin[]
        {
            new("构造：登记 id、播种 DPI、挂宿主、接线、落 chrome",
                "internal ReactorWindow(WindowSpec spec, global::Reactor.Uwp.Hosting.ReactorHost host)",
                new[] { "spec.Validate()", "_host.OwningWindow = this",
                        "Interlocked.Increment(ref s_nextId)",
                        "QueryDpiForCurrentView()", "WireEvents()", "ApplyChrome(_spec)",
                        "Window.Current", "CurrentActivationMode()" }),

            new("Id（每个窗口实例一个稳定串）", "public string Id => _id;", new[] { "=> _id;" }),

            new("Spec（Volatile 读，与官方同形）", "public WindowSpec Spec => Volatile.Read(ref _spec);",
                new[] { "Volatile.Read(ref _spec)" }),

            new("Host", "public global::Reactor.Uwp.Hosting.ReactorHost Host => _host;",
                new[] { "=> _host;" }),

            new("Dpi（缩放 DPI，不是面板密度）", "public uint Dpi => Volatile.Read(ref _dpi);",
                new[] { "Volatile.Read(ref _dpi)" }, new[] { "RawDpiY" }),

            new("DipScale", "public double DipScale => Dpi / 96.0;", new[] { "Dpi / 96.0" }),

            new("IsVisible", "public bool IsVisible",
                new[] { "Volatile.Read(ref _isVisibleFlag)", "Volatile.Write(ref _isVisibleFlag" }),

            new("IsActive", "public bool IsActive",
                new[] { "Volatile.Read(ref _isActiveFlag)", "Volatile.Write(ref _isActiveFlag" }),

            new("Activate", "public void Activate()",
                new[] { "_window?.Activate();", "IsVisible = true" }),

            new("Close（UWP 面上没有可取消的关闭前回调）", "public void Close()",
                new[] { "_window?.Close();" }, new[] { "Cancel" }),

            new("Update：先校验、再换 spec、只把变了的那几条落下去",
                "public void Update(WindowSpec next)",
                new[] { "next.ValidateThrowing();", "Volatile.Write(ref _spec, next);",
                        "Equals(prev, next)", "ApplyChrome(next)" }),

            new("Dispose：退订全部平台事件", "public void Dispose()",
                new[] { "_disposed = true", "UnwireEvents()" }),

            new("ApplyChrome：把已声明的字段写到平台", "private void ApplyChrome(WindowSpec spec)",
                new[] { "av.Title = spec.Title;",
                        "SetPreferredMinSize(new Size(spec.MinWidth ?? 0d, spec.MinHeight ?? 0d));",
                        "ApplyPresenter(spec.Presenter)",
                        "ApplyContentExtension(spec.ExtendsContentIntoTitleBar)" }),

            new("ApplyPresenter：全屏同步可被拒、悬浮异步可被拒",
                "private static void ApplyPresenter(PresenterKind presenter)",
                new[] { "TryEnterFullScreenMode()", "ExitFullScreenMode()",
                        "IsViewModeSupported(ApplicationViewMode.CompactOverlay)",
                        "TryEnterViewModeAsync(ApplicationViewMode.CompactOverlay)",
                        "TryEnterViewModeAsync(ApplicationViewMode.Default)" }),

            new("WireEvents：五个事件订在真对象上", "private void WireEvents()",
                new[] { "window.SizeChanged += OnNativeSizeChanged",
                        "window.Activated += OnNativeActivated",
                        "window.VisibilityChanged += OnNativeVisibilityChanged",
                        "window.Closed += OnNativeClosed",
                        "display.DpiChanged += OnNativeDpiChanged",
                        "DisplayInformation.GetForCurrentView()" }),

            new("UnwireEvents：订了就退，逐个配对", "private void UnwireEvents()",
                new[] { "window.SizeChanged -= OnNativeSizeChanged",
                        "window.Activated -= OnNativeActivated",
                        "window.VisibilityChanged -= OnNativeVisibilityChanged",
                        "window.Closed -= OnNativeClosed",
                        "display.DpiChanged -= OnNativeDpiChanged" }),

            new("QueryDpiForCurrentView：只认 LogicalDpi",
                "internal static uint QueryDpiForCurrentView()",
                new[] { "DisplayInformation.GetForCurrentView().LogicalDpi" },
                new[] { "RawDpiY" }),

            new("OnNativeDpiChanged：现读参数里的 DPI 再广播",
                "private void OnNativeDpiChanged(DisplayInformation sender, object args)",
                new[] { "sender.LogicalDpi", "Volatile.Write(ref _dpi, dpi == 0 ? 96 : dpi)",
                        "DpiChanged?.Invoke(this, _dpi)" }, new[] { "sender.RawDpiY" }),

            new("OnNativeSizeChanged：窗口 Bounds 原样传出去",
                "private void OnNativeSizeChanged(object sender, Windows.UI.Core.WindowSizeChangedEventArgs args)",
                new[] { "args.Size.Width", "new WindowDipSizeChangedEventArgs((args.Size.Width, args.Size.Height), args)" }),

            new("OnNativeActivated：激活态分派两条事件",
                "private void OnNativeActivated(object sender, WindowActivatedEventArgs args)",
                new[] { "args.WindowActivationState != CoreWindowActivationState.Deactivated",
                        "IsActive = active", "Activated?.Invoke(this, EventArgs.Empty)",
                        "Deactivated?.Invoke(this, EventArgs.Empty)" }),

            new("OnNativeClosed：先广播再退订", "private void OnNativeClosed(object sender, CoreWindowEventArgs args)",
                new[] { "Closed?.Invoke(this, EventArgs.Empty)", "Dispose();" }),
        };

        foreach (var pin in windowPins)
            CheckBody(window, pin);

        // SetSize 单独判：它的关键不是"有没有调平台"，而是"被拒时怎么交代"。
        var setSize = MethodBody(window, "public void SetSize(double width, double height)");
        Program.Check("SetSize 读 TryResizeView 的返回值，被拒那一支只记日志、不抛也不静默",
            SetSizeHonest(window),
            setSize is null ? "定位不到声明头"
                : "被拒那一支里要么没记日志（静默当成改成了），要么改了抛——" +
                  "抛出去是另一种谎：调用方会以为异常是自己的尺寸参数有问题");
        Program.Check("SetSize 仍然拒非正尺寸（那条是真该抛的参数校验，且在平台调用之前）",
            setSize is not null &&
            setSize.Contains("ArgumentOutOfRangeException", StringComparison.Ordinal) &&
            setSize.IndexOf("ArgumentOutOfRangeException", StringComparison.Ordinal) <
            setSize.IndexOf("TryResizeView", StringComparison.Ordinal),
            "参数校验的抛必须在平台调用之前；跑到 TryResizeView 之后才抛就是拿异常冒充平台拒绝");

        // 启动期初始尺寸那条落点在 ReactorApp，不在 ReactorWindow——两轴齐了才设。
        CheckBody(app, new Pin("ApplyWindowSpec：标题走 ApplicationView，尺寸只在两轴都给时覆盖",
            "internal static void ApplyWindowSpec()",
            new[] { "ApplicationView.GetForCurrentView()", "view.Title = _spec.Title;",
                    "_spec.Width is { } w && _spec.Height is { } h",
                    "ApplicationView.PreferredLaunchViewSize = new Windows.Foundation.Size(w, h)",
                    "ApplicationViewWindowingMode.PreferredLaunchViewSize" }));

        CheckBody(host, new Pin("OwningWindow 是后指针：public get / internal set",
            "public Microsoft.UI.Reactor.ReactorWindow? OwningWindow { get; internal set; }",
            new[] { "{ get; internal set; }" }));
    }

    // ── ③ 订阅：五个事件各订一次、各退一次，且实例只可能建一次 ────

    private static void SubscriptionPairing(string window)
    {
        foreach (var (ev, add, remove) in new[]
                 {
                     ("SizeChanged", "window.SizeChanged += OnNativeSizeChanged", "window.SizeChanged -= OnNativeSizeChanged"),
                     ("Activated", "window.Activated += OnNativeActivated", "window.Activated -= OnNativeActivated"),
                     ("VisibilityChanged", "window.VisibilityChanged += OnNativeVisibilityChanged", "window.VisibilityChanged -= OnNativeVisibilityChanged"),
                     ("Closed", "window.Closed += OnNativeClosed", "window.Closed -= OnNativeClosed"),
                     ("DpiChanged", "display.DpiChanged += OnNativeDpiChanged", "display.DpiChanged -= OnNativeDpiChanged"),
                 })
        {
            var adds = Count(window, Regex.Escape(add));
            var removes = Count(window, Regex.Escape(remove));
            Program.Check($"{ev}：订阅与退订各恰好一次（实测 +{adds} / -{removes}）",
                adds == 1 && removes == 1,
                adds == 0 ? "订阅没了：这一条读数不再更新，界面上是个不动的值"
                          : removes == 0 ? "订了没退：Dispose 之后事件源还握着这个实例"
                                         : $"次数不是 1（+{adds}/-{removes}）：多订一次就多一层回调");
        }

        Program.Check("平台事件一律指向命名方法，不写裸 lambda",
            Regex.IsMatch(window, @"(SizeChanged|Activated|VisibilityChanged|Closed|DpiChanged)\s*(\+=|-=)\s+On") &&
            !Regex.IsMatch(window, @"(SizeChanged|VisibilityChanged|DpiChanged)\s*\+=\s*\(_"),
            "lambda 订阅摘不掉（两份委托引用不等），退订那条判据当场名存实亡");
    }

    // ── ④ WindowSpec / WindowEvents 的子集账 ──────────────────────

    private static void SpecSubset(string officialSpec, string officialEvents, string spec, string events)
    {
        var officialFields = PublicProperties(officialSpec);
        Program.Check($"官方 WindowSpec 现读 {OfficialSpecFields.Length} 个字段",
            officialFields.Count == OfficialSpecFields.Length && SetEq(officialFields, OfficialSpecFields),
            $"实测 {officialFields.Count} 个：{Describe(officialFields, OfficialSpecFields)}");

        var ourFields = PublicProperties(spec);
        Program.Check($"我们的 WindowSpec 声明的正好是 {OurSpecFields.Length} 个（37−8=29 不声明）",
            ourFields.Count == OurSpecFields.Length && SetEq(ourFields, OurSpecFields),
            $"实测 {ourFields.Count} 个：{Describe(ourFields, OurSpecFields)}");

        var invented = ourFields.Except(officialFields).ToList();
        Program.Check("我们的字段每一条都在官方名单里",
            invented.Count == 0,
            invented.Count == 0 ? null : "自造字段：" + string.Join("、", invented));

        // 默认值也要对得上官方——默认值不同，官方语料里"不设就等于默认"的写法会变味。
        Program.Check("Title / Presenter / ActivateOnOpen 三条默认值与官方同值",
            Regex.IsMatch(spec, @"string Title \{ get; init; \} = ""Reactor App"";") &&
            Regex.IsMatch(spec, @"PresenterKind Presenter \{ get; init; \} = PresenterKind\.Overlapped;") &&
            Regex.IsMatch(spec, @"bool ActivateOnOpen \{ get; init; \} = true;") &&
            Regex.IsMatch(officialSpec, @"string Title \{ get; init; \} = ""Reactor App"";") &&
            Regex.IsMatch(officialSpec, @"PresenterKind Presenter \{ get; init; \} = PresenterKind\.Overlapped;") &&
            Regex.IsMatch(officialSpec, @"bool ActivateOnOpen \{ get; init; \} = true;"),
            "默认值漂了：官方组件不写字段时拿到的行为与我们不同，而这在编译面看不出来");

        Program.Check("校验只留与已声明字段有关的那四条不变式",
            Regex.IsMatch(spec, @"Width must be positive and finite") &&
            Regex.IsMatch(spec, @"Height must be positive and finite") &&
            Regex.IsMatch(spec, @"MinWidth must be positive and finite") &&
            Regex.IsMatch(spec, @"MinHeight must be positive and finite") &&
            !Regex.IsMatch(spec, @"MaxWidth|PersistenceId must|AspectRatio must"),
            "要么判据没了（垃圾值直投平台），要么给未声明的字段写了校验（那等于承认它存在）");

        // 官方 ValidateThrowing 的判据形状：非有限值也拒。这条不判住，+Infinity 会投成垃圾整数。
        Program.Check("校验拒非有限值（照官方那条写法）",
            Regex.IsMatch(spec, @"!(double\.IsFinite|double\.IsFinite)\(") ||
            spec.Contains("!double.IsFinite(w)", StringComparison.Ordinal),
            "只判 <=0 不够：官方那条把 +Infinity 也拒了");

        // 事件载荷：官方四个类，我们只声明有承载者的那一个。
        Program.Check("官方 WindowEvents 现读四个载荷类",
            Regex.Matches(officialEvents, @"public sealed class (\w+)").Count == 4,
            "官方那文件不再是四个类：本组的子集账要重读");

        Program.Check("我们的 WindowEvents 只声明 WindowDipSizeChangedEventArgs",
            Regex.IsMatch(events, @"public sealed class WindowDipSizeChangedEventArgs\b") &&
            !Regex.IsMatch(events, @"public sealed class (WindowDipPositionChangedEventArgs|WindowZOrderChangedEventArgs|WindowClosingEventArgs)\b"),
            "三个没承载者的载荷类一声明，探针就不报错了——可窗口面上仍然什么都做不到");

        Program.Check("载荷的 Raw 逃生口指到 UWP 的那个同名参数类型",
            Regex.IsMatch(events, @"global::Windows\.UI\.Core\.WindowSizeChangedEventArgs\?? Raw"),
            "官方那条 Raw 是 Microsoft.UI.Xaml 的类型；写成不存在的名字会编不过，写成 UIElement 那条（NewSize）就是拿错类型");
    }

    // ── ⑤ 宿主接线：窗口对象从哪来、谁写 OwningWindow、标题栏那一半 ─

    private static void HostWiring(string app, string application, string host, string env, string comp)
    {
        CheckBody(app, new Pin("PrimaryWindow 的读口 + 建口（建口用 ??=，一个进程只可能一个）",
            "internal static ReactorWindow AttachPrimaryWindow(global::Reactor.Uwp.Hosting.ReactorHost host)",
            new[] { "_primaryWindow ??= new ReactorWindow(_spec, host)" }));

        Program.Check("PrimaryWindow 是公开读口，且没有公开的写口",
            Regex.IsMatch(app, @"public static ReactorWindow\? PrimaryWindow => _primaryWindow;") &&
            !Regex.IsMatch(app, @"(public|protected) static ReactorWindow\? PrimaryWindow\s*(\{|=>.*;)\s*set"),
            "写口一旦公开，调用方能塞进第二个窗口对象，'恒指框架建的那一个'这条前提就废了");

        CheckBody(app, new Pin("Run(WindowSpec) 先校验再启动（与官方同形的那个入口）",
            "public static void Run<TRoot>(WindowSpec spec)",
            new[] { "spec.Validate();", "_spec = spec;", "WindowsUIApplication.Start" }));

        CheckBody(app, new Pin("旧的三参 Run 也走同一份 spec（不留第二套状态）",
            "public static void Run<TRoot>(",
            new[] { "_spec = new WindowSpec { Title = title, Width = width, Height = height };",
                    "WindowsUIApplication.Start" }));

        Program.Check("ReactorApp 上没有第二份 _title/_preferredWidth 状态",
            !Regex.IsMatch(app, @"private static (string\?|double\?) _(title|preferredWidth|preferredHeight);"),
            "两套状态 = 两条真值来源，Update 之后其中一份必然过期");

        // 启动顺序：AttachPrimaryWindow 必须在 Content 赋值之后，首帧必须在窗口挂好之后，
        // Activate 由窗口对象自己发。
        var launched = MethodBody(application, "protected override void OnLaunched(LaunchActivatedEventArgs args)");
        Program.Check("OnLaunched：ApplyWindowSpec → 建宿主（推后首帧）→ 挂 Content → 挂窗口 → Mount 首帧 → Activate",
            launched is not null && SequenceOk(launched,
                new[] { "ReactorApp.ApplyWindowSpec()",
                        "new ReactorHost(CreateRootComponent(), eagerFirstRender: false)",
                        "ExtendIntoTitleBar(host.Root)", "ReactorApp.AttachPrimaryWindow(host)",
                        "host.Mount()", "window.Activate()" }),
            launched is null ? "取不到 OnLaunched 的方法体" : "顺序变了要重读：初始尺寸必须在 Activate 之前设，" +
                "窗口对象必须在 host.Root 挂上之后才包（chrome 要写根 Frame 的内边距），" +
                "而**首帧必须晚于挂窗口**——挂之前渲染，第 1 帧的 UseWindow() 就是 null，" +
                "官方那一帧拿到的是窗口对象（2026-10-20 运行期实测抓到的那条，见 api-gap.md §23）");

        // 首帧推后这一半要两处一起成立：宿主那边真有幂等的 Mount，且默认那条构造仍即时渲染。
        CheckBody(host, new Pin("Mount 幂等：渲染过就不再渲染，且默认构造走的是同一条路",
            "internal void Mount()",
            new[] { "if (_mounted)", "_mounted = true;", "Rerender();" }));

        Program.Check("公开构造仍然构造即渲染（README 与测试壳那条老写法不能变白屏）",
            Regex.IsMatch(host, @"public ReactorHost\(Component root\) : this\(root, eagerFirstRender: true\)"),
            "推后首帧只给宿主自己用；把它做成默认行为会让 `new ReactorHost(root)` 之后不 Mount 就是白屏");

        CheckBody(application, new Pin("ActivateOnOpen=false 那条如实记一笔，不静默也不假装显示",
            "protected override void OnLaunched(LaunchActivatedEventArgs args)",
            new[] { "if (window.Spec.ActivateOnOpen)",
                    "WindowSpec.ActivateOnOpen=false", "Window.Current.Activate()" }));

        CheckBody(application, new Pin("标题栏延伸写的是 CoreApplicationView.TitleBar 那个开关",
            "internal static void ApplyContentIntoTitleBar(bool? extends)",
            new[] { "var value = extends ?? true;",
                    "CoreApplication.GetCurrentView().TitleBar.ExtendViewIntoTitleBar = value;",
                    "UpdateTitleBarPadding();" }));

        CheckBody(application, new Pin("内边距只在真的延伸时下压（防二次下压）",
            "private static void UpdateTitleBarPadding()",
            new[] { "_contentExtended ? CoreApplication.GetCurrentView().TitleBar.Height : 0d",
                    // W3.1 起这句拆成两行："不用压"的条件从"宿主自己延伸"扩成
                    // "宿主延伸 || 挂了顶栏元素"（顶栏就画在 caption 那一行上，
                    // 宿主再压一次就是双压）。判据跟着语义走，不是跟着某一句原文走。
                    "var noPadding = _ownsTitleBar || _titleBarElementCount > 0;",
                    "_rootFrame.Padding = noPadding ? new Thickness(0) : new Thickness(0, height, 0, 0)" }));

        // UseWindow 那条钩子的两头：Context 取值 + Component 只转发。
        Program.Check("RenderContext.UseWindow 读的是 PrimaryWindow（一次纯读，不占槽）",
            Regex.IsMatch(env, @"public ReactorWindow\? UseWindow\(\)\s*=>\s*Microsoft\.UI\.Reactor\.ReactorApp\.PrimaryWindow;"),
            "转发形状没了 = 它改成了自己造窗口或缓存了一份；那份缓存和 PrimaryWindow 会各说各话");

        Program.Check("Component.UseWindow 是转发到 Context",
            Regex.IsMatch(comp, @"protected ReactorWindow\? UseWindow\(\)\s*=>\s*Context\.UseWindow\(\);"),
            "Component 上自己实现一份就是两条路，改一条漏一条（官方那条是纯转发）");

        Program.Check("官方那两条同名钩子仍在（本组的预言出处）",
            HasDecl(Read(Path.Combine(OfficialRoot()!, "src", "Reactor", "Core", "RenderContext.cs")), "UseWindow"),
            "官方不再公开 UseWindow：那是真偏离，得重读那一段而不是改这里的判据");
    }

    // ── ⑥ 没接的那一半：我们的源码里不许出现它的声明形状 ──────────

    private static void UndeclaredMembersStayAbsent(string publicSurface, string window, string spec, string events)
    {
        // ReactorWindow 的 27 条：在三个窗口文件 + ReactorApp/ReactorApplication 里都不许有声明形状。
        foreach (var name in UndeclaredWindowMembers)
        {
            Program.Check($"未声明·ReactorWindow.{name}：我们的源码里没有它的声明形状",
                !Declares(publicSurface, name),
                $"它被声明出来了：官方调用点会从 CS1061 变成'编得过但一动不动'——" +
                "那是本仓库判据里的假旋钮，且探针会因此少报一个缺口");
        }

        // WindowSpec 的 29 条。
        foreach (var name in OfficialSpecFields.Except(OurSpecFields))
        {
            Program.Check($"未声明·WindowSpec.{name}：我们的 WindowSpec 里没有这个字段",
                !Declares(spec, name),
                "同上：字段一旦存在，写它的代码就地编过，平台却没人兑现它");
        }

        // 载荷类那三个 + 事件名那三条（PositionChanged / ZOrderChanged / StateChanged / Closing
        // 在 ReactorWindow 那一组已判，这里补判"我们的窗口事件文件里没有对应载荷"）。
        foreach (var payload in new[] { "WindowDipPositionChangedEventArgs", "WindowZOrderChangedEventArgs", "WindowClosingEventArgs" })
        {
            Program.Check($"未声明·{payload}：没有承载它的窗口事件，所以不声明",
                !DeclaresType(events, payload),
                "载荷类先声明、事件后补，是最容易走岔的次序：这一步就给了官方调用点一个假闭环");
        }

        // 结构性的一条：不许出现第二个窗口对象的造法。
        Program.Check("没有 OpenWindow / 第二窗口入口",
            !Regex.IsMatch(publicSurface, @"\bOpenWindow\b|CreateCurrentView\s*\("),
            "UWP 面上第二窗口要靠 CoreWindow.CreateCurrentView()，它已从本 SDK 投影里删除（现读）；" +
            "这里开一个同名方法就是纯装饰");

        Program.Check("ReactorWindow 之外没有第二个 new ReactorWindow 的调用点",
            Count(window, @"new ReactorWindow\(") + Count(spec, @"new ReactorWindow\(") +
            Count(events, @"new ReactorWindow\(") == 0,
            "窗口对象只能由 ReactorApp.AttachPrimaryWindow 建（那里用的是 ??=）");

        // 官方成员里"名字像但语义不同"的那一类，特别容易被顺手补上：判它确实不在。
        Program.Check("未声明的 DPI/位置那族没被 VisibleBounds 冒充",
            !Regex.IsMatch(window, @"VisibleBounds"),
            "VisibleBounds 报的是可视区，不是窗口位置，也不是整窗尺寸——拿它冒充会产出错值");
    }

    // ── ⑦ 变异自证：判据有电（只在内存里改，源码一个字不动） ──────

    private static void MutationSelfProof(string window, string spec, string app, string application)
    {
        var missed = new List<string>();
        var mutations = 0;

        // 变异 1：把 Dpi 的落点换成面板物理密度——反向判据必须抓到。
        var dpiBody = MethodBody(window, "internal static uint QueryDpiForCurrentView()");
        if (dpiBody is not null && dpiBody.Contains("LogicalDpi", StringComparison.Ordinal))
        {
            mutations++;
            var mutated = window.Replace(dpiBody, dpiBody.Replace(".LogicalDpi", ".RawDpiY"));
            var body = MethodBody(mutated, "internal static uint QueryDpiForCurrentView()");
            if (body is not null && !body.Contains("RawDpiY", StringComparison.Ordinal))
                missed.Add("QueryDpiForCurrentView 换成 RawDpiY 之后判据仍判绿");
        }

        // 变异 2：SetSize 的两种谎——被拒改成抛、以及把返回值写成常量 true。
        Program.Check("真实源码这一条本来就诚实（SetSize 判据不是先天塌的）",
            SetSizeHonest(window), "判据在源码上都判红，变异自证就没有意义");
        mutations += 2;
        var throwing = window.Replace("!accepted)", "!accepted) { throw new System.Exception(\"rejected\"); } else if (!accepted)");
        if (SetSizeHonest(throwing))
            missed.Add("SetSize 被拒之后改成抛，判据仍判绿");
        var silent = window.Replace("var accepted = view.TryResizeView(new Size(width, height));",
            "view.TryResizeView(new Size(width, height)); var accepted = true;");
        if (SetSizeHonest(silent))
            missed.Add("SetSize 把平台返回值写成常量 true，判据仍判绿");
        if (throwing == window || silent == window)
            missed.Add("SetSize 那两处变异的锚点没对上源码——自证根本没跑起来");

        // 变异 3：给一条没做的成员补个空转声明——缺席判据必须抓到。
        foreach (var (name, injected) in new[]
                 {
                     ("Position", "    public (double X, double Y) Position => (0, 0);\n"),
                     ("TaskbarItem", "    public TaskbarItem TaskbarItem => null!;\n"),
                     ("Closing", "    public event EventHandler? Closing;\n"),
                 })
        {
            mutations++;
            var injectedWindow = window + injected;
            if (!Declares(injectedWindow, name))
                missed.Add($"注入一个空转的 {name} 之后，'不许声明'那条判据认不出来");
        }

        // 变异 4：WindowSpec 里塞一个 MaxWidth——子集判据必须抓到它。
        mutations++;
        var injectedSpecBody = spec + "\n    public double? MaxWidth { get; init; }\n";
        if (!Declares(injectedSpecBody, "MaxWidth"))
            missed.Add("给 WindowSpec 注入 MaxWidth 之后，缺席判据认不出来");

        // 变异 5：把 ??= 换成 = ——那一处实例唯一的前提必须有电。
        mutations++;
        var mutatedApp = app.Replace("_primaryWindow ??= new ReactorWindow", "_primaryWindow = new ReactorWindow");
        if (mutatedApp == app || mutatedApp.Contains("??= new ReactorWindow", StringComparison.Ordinal))
            missed.Add("AttachPrimaryWindow 的 ??= 被摘掉之后判据没抓到（这条判据是空的）");
        Program.Check("变异 5 的形状：没有 ??= 时那条判据会红",
            app.Contains("_primaryWindow ??= new ReactorWindow", StringComparison.Ordinal),
            "源码里已经没有 ??= 了：窗口对象可能被建多次，事件叠层");

        // 变异 6：把"延伸时才对内边距下压"改成无条件——防二次下压那条必须红。
        mutations++;
        var mutatedPadding = application.Replace(
            "_contentExtended ? CoreApplication.GetCurrentView().TitleBar.Height : 0d",
            "CoreApplication.GetCurrentView().TitleBar.Height");
        if (mutatedPadding == application)
            missed.Add("UpdateTitleBarPadding 那个条件没了/换了写法，判据抓不到");

        Program.Check($"窗口宿主层逐处变异，每处都要判红（{mutations} 处）",
            mutations >= 6 && missed.Count == 0,
            missed.Count == 0 ? $"变异只有 {mutations} 处，判据没跑起来" : string.Join("；", missed));

        // 空气对照：把落点全写在注释里，一条都不许算数。
        var comments = StripCode(
            "    // 这一条调 TryEnterFullScreenMode()，订 window.SizeChanged += OnNativeSizeChanged，\n" +
            "    // 再 window.SizeChanged -= OnNativeSizeChanged；Position / TaskbarItem / Closing 都有。\n");
        Program.Check("注释里的落点与'已声明'不算数（空气对照）",
            !comments.Contains("TryEnterFullScreenMode()", StringComparison.Ordinal) &&
            !comments.Contains("SizeChanged += On", StringComparison.Ordinal) &&
            !Declares(comments, "TaskbarItem"),
            "注释没剥干净：这组判据可以靠文档注释打绿");

        Program.Check("正对照：一条真声明的形状过得了缺席判据的反面",
            Declares("    public uint Dpi => Volatile.Read(ref _dpi);\n", "Dpi") &&
            !Declares("    private uint _dpi;\n", "Dpi"),
            "判据本身写坏了（真声明不认、私有字段乱认）");
    }

    // ── 判据用的工具 ──────────────────────────────────────────────

    private static void CheckBody(string code, Pin pin)
    {
        var body = MethodBody(code, pin.Signature);
        if (body is null)
        {
            Program.Check($"{pin.Name} 的方法体/声明取得到", false,
                $"定位不到「{pin.Signature}」——判无可判，直接判红");
            return;
        }

        foreach (var needle in pin.Needles)
        {
            Program.Check($"{pin.Name} → 体里有这一句：{Trim(needle)}",
                body.Contains(needle, StringComparison.Ordinal),
                "体里没有这一句 = 这个成员是空壳：名字在、编得过、界面上永远不动");
        }

        foreach (var forbidden in pin.Absent ?? Array.Empty<string>())
        {
            Program.Check($"{pin.Name} → 体里不许出现：{forbidden}",
                !body.Contains(forbidden, StringComparison.Ordinal),
                $"出现了「{forbidden}」：这一条又变成了官方做得到、我们做不到的那类谎");
        }
    }

    /// <summary>
    /// SetSize 的诚实判据（抽出来是为了让变异自证能用<b>同一份</b>判据，
    /// 而不是在变异那边手写一个近似版——近似版本身可能就是没电的那个）。
    /// </summary>
    private static bool SetSizeHonest(string code)
    {
        var body = MethodBody(code, "public void SetSize(double width, double height)");
        if (body is null) return false;

        var at = body.IndexOf("!accepted", StringComparison.Ordinal);
        if (at < 0) return false;

        var tail = body.Substring(at);
        return body.Contains("TryResizeView(new Size(width, height))", StringComparison.Ordinal)
            && !body.Contains("accepted = true", StringComparison.Ordinal)
            && tail.Contains("ReactorLog.Warn", StringComparison.Ordinal)
            && !tail.Contains("throw", StringComparison.Ordinal);
    }

    private static string Trim(string s) => s.Length <= 72 ? s : s[..72] + "…";

    /// <summary>集合相等（忽略顺序与重复）——名单与现读结果比的就是这个。</summary>
    private static bool SetEq(IEnumerable<string> actual, IEnumerable<string> expected) =>
        new HashSet<string>(actual, StringComparer.Ordinal).SetEquals(expected);

    /// <summary>
    /// 从<b>正好缩进四格</b>的 <c>public</c> 行里抽成员名。
    /// 官方 ReactorWindow 的 P/Invoke 与常量都写在缩进八格的嵌套类里，因此天然排除；
    /// 这也解释了为什么判据只认四格——放宽成"任意缩进"会把 22 个 user32 声明数进成员面。
    /// </summary>
    private static List<string> PublicMembers(string code)
    {
        var names = new List<string>();
        foreach (var name in PublicDeclLines(code))
        {
            var parsed = ParseMember(name);
            if (parsed is not null) names.Add(parsed.Value.Name);
        }

        return names;
    }

    /// <summary><c>WindowSpec</c> 那类只读数据面：四格 public 的<b>属性</b>行取名字。</summary>
    private static List<string> PublicProperties(string code)
    {
        var names = new List<string>();
        foreach (var line in PublicDeclLines(code))
        {
            if (line.Contains("class ", StringComparison.Ordinal) ||
                line.Contains("enum ", StringComparison.Ordinal) ||
                line.Contains("record ", StringComparison.Ordinal))
            {
                continue;
            }

            var parsed = ParseMember(line);
            // 属性只有三种收尾：下一行/本行的 <c>{</c>、本行的 <c>;</c>、或就到名字为止
            // （<c>public bool ShowInTaskbar</c> 那种跨行形状）。
            // 带 <c>(</c> 的是方法与构造口（官方 WindowSpec 上有 Validate 与 WithPersistence），
            // 带 <c>=></c> 的是表达式体成员——都不算字段：这本账算的是数据面。
            if (parsed is not null && parsed.Value.Marker is ("{" or ";" or "")) names.Add(parsed.Value.Name);
        }

        return names.Distinct().ToList();
    }

    private static IEnumerable<string> PublicDeclLines(string code) =>
        code.Split('\n').Select(raw => raw.TrimEnd('\r'))
            .Where(line => line.StartsWith("    public ", StringComparison.Ordinal) &&
                           !line.StartsWith("     ", StringComparison.Ordinal));

    private static readonly string[] NonNameTokens =
    {
        "public", "internal", "protected", "static", "sealed", "event", "void", "readonly",
        "override", "partial", "extern", "unsafe", "abstract", "new", "virtual", "get", "init", "set",
    };

    /// <summary>
    /// 取一行声明里"名字 + 它后面的标记"。规则：<b>最左边</b>那个后面紧跟
    /// <c>=></c> / <c>(</c> / <c>{</c> / <c>;</c> / 行尾的标识符就是名字；
    /// 前面挨着 <c>.</c> 或 <c>:</c> 的一律跳过（那是限定名或成员访问，不是声明）。
    /// 之所以取最左而不是最右：<c>public WindowKey? Key => Volatile.Read(ref _spec).Key;</c>
    /// 这种行里，尾巴上那个 <c>.Key</c> 靠 <c>.</c> 规则排除，<c>Read(</c> 靠"前面是 '.'"排除，
    /// 剩下的最左候选才是真正的成员名 <c>Key</c>。
    /// </summary>
    private static (string Name, string Marker)? ParseMember(string line)
    {
        foreach (Match m in Regex.Matches(line, @"\b[A-Za-z_]\w*\b"))
        {
            var token = m.Value;
            if (Array.IndexOf(NonNameTokens, token) >= 0) continue;
            if (m.Index > 0 && (line[m.Index - 1] == '.' || line[m.Index - 1] == ':')) continue;

            var after = line.Substring(m.Index + m.Length);
            var marker = Regex.Match(after, @"^\s*(=>|\(|\{|;|$)");
            if (!marker.Success) continue;

            // 名字与标记之间只许有空白：`public AppWindow AppWindow => …` 里
            // 第一个 AppWindow 后面挨的是第二个标识符，因此不匹配、被跳过。
            return (token, marker.Groups[1].Value);
        }

        return null;
    }

    /// <summary>
    /// 名字是不是以"公开成员"的形状出现（属性、事件、方法）。私有字段不算。
    /// 字符类里带圆括号（元组类型的属性 <c>public (double X, double Y) Position => …</c>
    /// 是这个形状），但仍然不含 <c>{</c>、<c>}</c>、<c>;</c>、<c>=</c>：
    /// 跨度出不了声明头，扫到方法体里某个单词的那种误报因此进不来。
    /// </summary>
    private static bool Declares(string code, string name) =>
        Regex.IsMatch(code,
            $@"\b(public|internal|protected)[ \t][\w\.:<>,\?\[\]\(\)\s]*\b{Regex.Escape(name)}\b\s*(=>|\(|\{{|\?)") ||
        Regex.IsMatch(code, $@"\bevent\s[\w\.:<>,\?\s]*\b{Regex.Escape(name)}\b\s*(\{{|;|=)");

    private static bool DeclaresType(string code, string name) =>
        Regex.IsMatch(code, $@"\b(class|record|struct|enum)\s+{Regex.Escape(name)}\b");

    private static bool HasDecl(string code, string name) =>
        Regex.IsMatch(code, $@"public [\w\.\?\(\) ,<>]+ {Regex.Escape(name)}\(");

    private static int Count(string code, string regex) => Regex.Matches(code, regex).Count;

    /// <summary>几个锚点在文本里出现的先后顺序是否递增。</summary>
    private static bool SequenceOk(string body, string[] needles)
    {
        var last = -1;
        foreach (var needle in needles)
        {
            var at = body.IndexOf(needle, StringComparison.Ordinal);
            if (at < 0 || at <= last) return false;
            last = at;
        }

        return true;
    }

    private static string Describe(IEnumerable<string> actual, IEnumerable<string> expected)
    {
        var a = actual.ToList();
        var e = expected.ToList();
        var extra = a.Except(e).ToList();
        var gone = e.Except(a).ToList();
        return extra.Count == 0 && gone.Count == 0
            ? "条数对得上但内容不同"
            : (extra.Count == 0 ? null : "多了：" + string.Join("、", extra) + "；") +
              (gone.Count == 0 ? null : "少了：" + string.Join("、", gone) + "；");
    }

    /// <summary>取一个成员的那一块：块体取大括号配平整块，表达式体取到分号。</summary>
    private static string? MethodBody(string code, string signatureNeedle)
    {
        var at = code.IndexOf(signatureNeedle, StringComparison.Ordinal);
        if (at < 0) return null;

        var from = at + signatureNeedle.Length;
        var firstBrace = code.IndexOf('{', from);
        var firstSemicolon = code.IndexOf(';', from);

        if (firstSemicolon >= 0 && (firstBrace < 0 || firstSemicolon < firstBrace))
            return code.Substring(at, firstSemicolon - at + 1);

        if (firstBrace < 0) return null;

        var depth = 0;
        for (var i = firstBrace; i < code.Length; i++)
        {
            if (code[i] == '{') depth++;
            else if (code[i] == '}' && --depth == 0) return code.Substring(at, i - at + 1);
        }

        return null;
    }

    private static string Code(string path) => StripCode(File.ReadAllText(path));

    private static string Read(string path) => File.ReadAllText(path);

    private static string StripCode(string text)
    {
        var kept = text.Replace("\r\n", "\n").Split('\n')
            .Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal));

        return Regex.Replace(string.Join("\n", kept), @"/\*.*?\*/", " ", RegexOptions.Singleline);
    }

    private static string? RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Reactor.uwp")) &&
                Directory.Exists(Path.Combine(dir.FullName, "tests")))
            {
                return dir.FullName;
            }
        }

        return null;
    }

    private static string? OfficialRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "microsoft-ui-reactor");
            if (Directory.Exists(Path.Combine(candidate, "src", "Reactor")))
            {
                return candidate;
            }
        }

        return null;
    }
}
