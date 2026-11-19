using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace Microsoft.UI.Reactor.Compat;

/// <summary>
/// 用一份「自包含、每主题字面值」的资源字典替换 WinUI 2 平台主题画刷。
/// </summary>
/// <remarks>
/// <para><b>故障机理</b>（2026-11-08 取证）：WinUI 2.8 的
/// <c>ThemeDictionaries</c> 里大量使用两种写法：
/// ① <c>&lt;SolidColorBrush Color="{StaticResource Xxx}"/&gt;</c>；
/// ② <c>&lt;StaticResource x:Key="ButtonBackground" ResourceKey="ControlFillColorDefaultBrush"/&gt;</c>。
/// 在当前 UWP 运行时里，这两种 <c>StaticResource</c> 都会在 <b>加载期</b>按当时的
/// 应用主题作用域求值并把结果<b>固化</b>成实例：加载时应用主题是 Light，则
/// 每个控件角色键在 Default 字典里也指向 Light 颜色的画刷实例；反之亦然。
/// 实测（探针 <c>probe-platform.tsv</c>）：启动主题 Light 时，Default 字典有 866 个
/// 画刷键的颜色与同义 Light 值一致；<c>ButtonForeground</c> 的 Default/Light
/// 都是 <c>#E4000000</c>，而 <c>ButtonBackground</c> 在 Default 下是 <c>#B3FFFFFF</c>。</para>
///
/// <para><b>修法（对齐官方模型）</b>：不再读平台字典里的实例再重建覆盖，而是直接
/// 提供一份完整的三主题 <see cref="ResourceDictionary"/>（内嵌
/// <c>ThemeResources/WinUI2ThemeOverrides.xaml</c>，由 winui2 <c>release/2.8</c>
/// 官方 themeresources 生成）：每套主题里颜色与画刷都是<b>字面值</b>，别名链已在
/// 生成期解析完毕，字典内部不含任何 <c>StaticResource</c>；只有系统强调色令牌保留
/// <c>{ThemeResource SystemAccentColor*}</c>。这份字典在
/// <c>XamlControlsResources</c> 之后合并，按键覆盖平台条目，主题切换仍由原生
/// <c>{ThemeResource}</c> + 元素级 <c>RequestedTheme</c> 完成。</para>
///
/// <para>此外把 WinUI 3 有、WinUI 2.8 没有的角色别名（<c>SubtleButton*</c>、
/// <c>ReactorTitleBarButton*</c>）也写入同一字典：按主题从本字典自己的语义画刷
/// 取色并复制成字面画刷，不再从平台字典取实例。</para>
/// </remarks>
internal static class WinUI2ThemeResources
{
    internal const string ReportKey = "Reactor.WinUI2ThemeResources";

    /// <summary>自包含覆盖字典的安装标记。</summary>
    internal const string MarkerKey = "Reactor.ThemeResources.SelfContained";

    private const string ResourceFileName = "WinUI2ThemeOverrides.xaml";

    /// <summary>
    /// 与布局根目录的 <c>ReactorThemeOverrides.xbf</c> 对应。UWP 的
    /// <c>Application.LoadComponent</c> 会把 <c>*.xaml</c> URI 解析到 PRI 里同名的
    /// <c>*.xbf</c>，由原生 XBF 读取器物化（零文本解析、自带结果缓存）。
    /// 见 notes/reference/xaml-runtime-reverse.md §2/§3。
    /// </summary>
    private const string XbfResourceUri = "ms-appx:///ReactorThemeOverrides.xaml";

    private static readonly string[] Themes = { "Default", "Light", "HighContrast" };

    /// <summary>
    /// 加载期一次性解析好的角色画刷，按 (theme, alias) 存成**托管**查表。
    /// 官方模板把这一层烧进 XBF，启动期零计算；这里同样只算一次：
    /// <see cref="AddRoleAliases"/> 写入，<c>SelfContainedNamedStyles.EnsureRegistered</c>
    /// 直接复用同一批 Brush 实例，不再递归遍历整棵资源树重新解析一遍
    /// （那一段实测占启动 270~370ms，且两份别名表逐字相同，是纯冗余）。
    /// 用 ConcurrentDictionary 是因为高对比度延迟补装会从系统颜色事件回调里重写
    /// HighContrast 那一组；同名 key 覆盖即可。
    /// </summary>
    private static readonly global::System.Collections.Concurrent.ConcurrentDictionary<(string Theme, string Alias), Brush>
        s_resolvedRoleBrushes = new();

    /// <summary>取加载期已经解析好的角色别名画刷（不触 WinRT 边界）。</summary>
    internal static bool TryGetResolvedRoleBrush(string theme, string alias, out Brush? brush)
        => s_resolvedRoleBrushes.TryGetValue((theme, alias), out brush);

    // WinUI 3 Button_themeresources.xaml / TitleBar_themeresources.xaml 的角色别名。
    private static readonly (string Alias, string Semantic)[] RoleAliases =
    {
        ("SubtleButtonBackground", "SubtleFillColorTransparentBrush"),
        ("SubtleButtonBackgroundPointerOver", "SubtleFillColorSecondaryBrush"),
        ("SubtleButtonBackgroundPressed", "SubtleFillColorTertiaryBrush"),
        ("SubtleButtonBackgroundDisabled", "SubtleFillColorTransparentBrush"),
        ("SubtleButtonForeground", "TextFillColorPrimaryBrush"),
        ("SubtleButtonForegroundPointerOver", "TextFillColorPrimaryBrush"),
        ("SubtleButtonForegroundPressed", "TextFillColorSecondaryBrush"),
        ("SubtleButtonForegroundDisabled", "TextFillColorDisabledBrush"),
        ("SubtleButtonBorderBrush", "SubtleFillColorTransparentBrush"),
        ("SubtleButtonBorderBrushPointerOver", "SubtleFillColorSecondaryBrush"),
        ("SubtleButtonBorderBrushPressed", "SubtleFillColorTertiaryBrush"),
        ("SubtleButtonBorderBrushDisabled", "SubtleFillColorTransparentBrush"),
        ("ReactorTitleBarButtonBackground", "SubtleFillColorTransparentBrush"),
        ("ReactorTitleBarButtonBackgroundPointerOver", "SubtleFillColorSecondaryBrush"),
        ("ReactorTitleBarButtonBackgroundPressed", "SubtleFillColorTertiaryBrush"),
        ("ReactorTitleBarButtonBackgroundDisabled", "ControlFillColorDisabledBrush"),
        ("ReactorTitleBarButtonForeground", "TextFillColorPrimaryBrush"),
        ("ReactorTitleBarButtonForegroundPointerOver", "TextFillColorPrimaryBrush"),
        ("ReactorTitleBarButtonForegroundPressed", "TextFillColorSecondaryBrush"),
        ("ReactorTitleBarButtonForegroundDisabled", "TextFillColorDisabledBrush"),
    };

    /// <summary>
    /// 在 <c>XamlControlsResources</c> 合并进应用资源之后调用。幂等。
    /// <paramref name="indexCache"/> 可由调用方与紧随其后的
    /// <c>SelfContainedNamedStyles.EnsureRegistered</c> 共享，避免两处各自
    /// 把同一批主题子字典重新枚举一遍。
    /// </summary>
    internal static void Install(
        ResourceDictionary appResources,
        Microsoft.UI.Reactor.Core.OwnEntryIndexCache? indexCache = null)
    {
        if (appResources is null) return;
        if (appResources.TryGetValue(ReportKey, out _)) return;

        var started = Stopwatch.StartNew();
        ResourceDictionary? overrides;
        string loadState;
        bool isGenerated = false;
        long tLoad;
        try
        {
            overrides = LoadOverrides(out loadState, out isGenerated);
            tLoad = started.ElapsedMilliseconds;
        }
        catch (Exception ex)
        {
            overrides = null;
            loadState = "load-failed:" + ex.GetType().Name;
            tLoad = started.ElapsedMilliseconds;
        }

        if (overrides is null)
        {
            Report(appResources, loadState + " (平台字典保持原样)");
            return;
        }

        // HighContrast 的 1372 键（1097 个 {ThemeResource SystemColor*}）只在系统
        // 真的启用高对比时才会被查到。生成路径把它拆成独立片段：当前已是高对比
        // 就立即补装；否则挂系统事件延迟补装，订阅失败则立即补齐，绝不留下空字典。
        var hcState = "n/a";
        if (isGenerated)
        {
            bool hcNow;
            try
            {
                // 只用于启动这一刻的探测；延迟触发不用它的事件（AOT 下订阅会失败）。
                hcNow = new global::Windows.UI.ViewManagement.AccessibilitySettings().HighContrast;
            }
            catch { hcNow = false; }

            if (hcNow)
            {
                GeneratedWinUI2ThemeOverrides.EnsureHighContrast(overrides);
                hcState = "eager";
            }
            else if (AttachHighContrastDeferred(overrides))
            {
                hcState = "deferred";
            }
            else
            {
                GeneratedWinUI2ThemeOverrides.EnsureHighContrast(overrides);
                hcState = "eager-subscribe-failed";
            }
        }

        var aliasState = AddRoleAliases(overrides, indexCache ?? new Microsoft.UI.Reactor.Core.OwnEntryIndexCache());
        overrides[MarkerKey] = true;
        var tAlias = started.ElapsedMilliseconds;

        try
        {
            appResources.MergedDictionaries.Add(overrides);
        }
        catch (Exception ex)
        {
            Report(appResources, "merge-failed:" + ex.GetType().Name);
            return;
        }
        var tAdd = started.ElapsedMilliseconds;

        // 资源树换了内容：丢掉 ThemeRef 的 (键,主题) 解析缓存，否则启动期若已有
        // 解析在安装前发生过，Dark/Light 都会继续返回平台冻结实例。
        Microsoft.UI.Reactor.Core.ThemeRef.InvalidateResolutionCache();
        var tInv = started.ElapsedMilliseconds;

        started.Stop();
        Report(appResources,
            $"loaded={loadState} themes={string.Join('/', Themes)} hc={hcState} aliases={aliasState} mergeMs={started.ElapsedMilliseconds} "
            + $"expect={GeneratedWinUI2ThemeOverrides.ThemeEntryCount("Default")}/"
            + $"{GeneratedWinUI2ThemeOverrides.ThemeEntryCount("Light")}/"
            + $"{GeneratedWinUI2ThemeOverrides.ThemeEntryCount("HighContrast")} "
            + $"seg=load:{tLoad} alias:{tAlias - tLoad} add:{tAdd - tAlias} inv:{tInv - tAdd} "
            + $"[{GeneratedWinUI2ThemeOverrides.Diagnostics}]");
    }

    private static global::Windows.UI.ViewManagement.UISettings? s_uiSettings;

    /// <summary>
    /// 系统颜色变化（含高对比开关）时补齐 HighContrast 字典。
    /// <para>不使用 <c>AccessibilitySettings.HighContrastChanged</c>：实测 Native AOT
    /// 下它的 WinRT 事件源订阅抛 COMException 0x80070490（ERROR_NOT_FOUND，
    /// <c>EventSource.Subscribe</c>），而 <c>UISettings.ColorValuesChanged</c> 在本
    /// 应用的主题监听里一直工作正常。这里不判断 HighContrast 属性，任何系统颜色
    /// 变化都无条件补装——<c>EnsureHighContrast</c> 自身幂等，宁可在深浅色切换时
    /// 提前补一次，也不能在高对比切换时留下空字典。</para>
    /// <para>事件在线程池线程回调，补装必须回到 UI 线程；补完后重写该主题的 20 个
    /// 角色别名（原本从 Default 回落，此时应改为高对比语义色），并丢掉 ThemeRef
    /// 解析缓存。用静态字段持有 UISettings，避免事件源被 GC 回收。</para>
    /// </summary>
    private static bool AttachHighContrastDeferred(ResourceDictionary overrides)
    {
        try
        {
            var settings = new global::Windows.UI.ViewManagement.UISettings();
            settings.ColorValuesChanged += (_, _) =>
            {
                void Fill()
                {
                    try
                    {
                        GeneratedWinUI2ThemeOverrides.EnsureHighContrast(overrides);
                        AddRoleAliases(overrides,
                            new Microsoft.UI.Reactor.Core.OwnEntryIndexCache(), "HighContrast");
                        Microsoft.UI.Reactor.Core.ThemeRef.InvalidateResolutionCache();
                    }
                    catch { /* 补装失败也不影响进程 */ }
                }

                var dispatcher = global::Microsoft.UI.Reactor.ReactorApp.UIDispatcher;
                if (dispatcher is not null) dispatcher.TryEnqueue(Fill);
                else Fill();
            };
            s_uiSettings = settings;
            return true;
        }
        catch { return false; }
    }

    private static void Report(ResourceDictionary appResources, string text)
    {
        try { appResources[ReportKey] = text; }
        catch (Exception)
        {
            // 只诊断：写入失败不影响行为。
        }
    }

    /// <summary>
    /// 优先吃应用包里预编译的 XBF。消费方只要在布局根目录放一份
    /// <c>ReactorThemeOverrides.xbf</c>（库通过 buildTransitive targets 注入），
    /// 就能让 <c>Application.LoadComponent</c> 走原生 XBF 快路径；没有该资源时
    /// 静默回落到编译期生成的 C# 字典，再回落到内嵌文本 <c>XamlReader.Load</c>。
    /// </summary>
    /// <remarks>
    /// 实测（2026-11-12，纯 C# / 无 App.xaml / Native AOT 探针）：257 KB XBF
    /// 用 <c>LoadComponent</c> 物化耗时 <b>20–28 ms</b>，三套主题字典完整
    /// （Default 1718 / Light 1283 / HighContrast 1372）；默认 makepri 生成的
    /// <c>Candidate type="Path"</c> 即可，不需要 <c>EMBEDFILES</c>。
    /// 返回的字典已含完整 HighContrast，故 <c>LoadOverrides</c> 走 XBF 分支时
    /// <c>isGenerated</c> 保持 false，<see cref="Install"/> 会跳过生成路径的高对比延迟补装。
    /// </remarks>
    private static ResourceDictionary? TryLoadXbfOverrides(out string state)
    {
        try
        {
            var dictionary = new ResourceDictionary();
            Application.LoadComponent(dictionary,
                new Uri(XbfResourceUri),
                global::Windows.UI.Xaml.Controls.Primitives.ComponentResourceLocation.Application);

            if (dictionary.ThemeDictionaries.Count == 0)
            {
                state = "xbf-empty";
                return null;
            }

            var counts = new List<string>();
            foreach (var theme in Themes)
            {
                var themed = FindThemeDictionary(dictionary, theme);
                counts.Add($"{theme}:{themed?.Count ?? -1}");
            }
            state = "xbf:" + string.Join(',', counts);
            return dictionary;
        }
        catch (Exception)
        {
            // 消费方包里没有注入 XBF 是正常情况（默认值），回落即可。
            state = "xbf-unavailable";
            return null;
        }
    }

    /// <summary>
    /// 优先用应用包里的 XBF，其次用编译期生成的 C# 构造字典（零文本解析）；
    /// 任何异常回落到原来的内嵌文本 <c>XamlReader.Load</c> 解析，保证不会回退成视觉缺陷。
    /// </summary>
    private static ResourceDictionary? LoadOverrides(out string state, out bool isGenerated)
    {
        isGenerated = false;

        var xbf = TryLoadXbfOverrides(out var xbfState);
        if (xbf is not null)
        {
            state = xbfState;
            return xbf;
        }

        try
        {
            var dictionary = GeneratedWinUI2ThemeOverrides.Build();
            if (dictionary is null)
                return LoadOverridesFallback(out state);

            isGenerated = true;
            var counts = new List<string>();
            foreach (var theme in Themes)
            {
                var themed = FindThemeDictionary(dictionary, theme);
                // 生成路径的 HighContrast 是延迟占位，0 不是缺键；显式标出来，
                // 避免诊断看上去像键级 parity 回退。
                counts.Add(string.Equals(theme, "HighContrast", StringComparison.Ordinal)
                    ? $"{theme}:deferred({themed?.Count ?? -1})"
                    : $"{theme}:{themed?.Count ?? -1}");
            }
            state = "generated:" + string.Join(',', counts);
            return dictionary;
        }
        catch (Exception ex)
        {
            isGenerated = false;
            return LoadOverridesFallback(out state, ex);
        }
    }

    /// <summary>
    /// 原始实现：从内嵌资源读取 <c>WinUI2ThemeOverrides.xaml</c> 文本并
    /// <c>XamlReader.Load</c>。仅作为生成器失败时的安全回退保留。
    /// </summary>
    private static ResourceDictionary? LoadOverridesFallback(out string state, Exception? cause = null)
    {
        var assembly = typeof(WinUI2ThemeResources).Assembly;
        string? resourceName = null;
        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (name.EndsWith(ResourceFileName, StringComparison.Ordinal))
            {
                resourceName = name;
                break;
            }
        }
        if (resourceName is null)
        {
            state = "resource-missing";
            return null;
        }

        using var stream = assembly.GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            state = "resource-open-failed";
            return null;
        }
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var xaml = reader.ReadToEnd();
        var dictionary = global::Windows.UI.Xaml.Markup.XamlReader.Load(xaml) as ResourceDictionary;
        if (dictionary is null)
        {
            state = "not-a-resourceledictionary";
            return null;
        }

        var counts = new List<string>();
        foreach (var theme in Themes)
        {
            var themed = FindThemeDictionary(dictionary, theme);
            counts.Add($"{theme}:{themed?.Count ?? -1}");
        }
        state = (cause is null ? "fallback:" : "fallback-ex:" + cause.GetType().Name + ":") + string.Join(',', counts);
        return dictionary;
    }

    /// <summary>
    /// 把 WinUI 3 的角色别名写进同一份字典：直接复制本字典同主题语义画刷的
    /// 字面 Color/Opacity，保证别名与语义层在同一主题下取值一致。
    /// </summary>
    /// <remarks>
    /// 取值有三条路径，按代价从低到高：
    /// <list type="number">
    /// <item><b>编译期字面值</b>（<c>TryGetLiteralBrush</c>）：Default / Light
    /// 两套主题里语义画刷的颜色在 WinUI 2.8 上游就是字面量，编译期已解析过，
    /// 直接取值，零 WinRT 跨界调用。</item>
    /// <item><b>完整字典里的 O(1) 查找</b>：HighContrast 的语义画刷是
    /// <c>{ThemeResource SystemColor*}</c>，不是字面值；但当这份主题字典的
    /// 条目数与编译期记录一致时，说明它就是完整的那一份，可以安全地用
    /// <c>TryGetValue</c>（此时它不会回退到应用作用域）。</item>
    /// <item><b>全表枚举快照</b>（<c>OwnEntryIndexCache</c>）：前两条都不成立
    /// 时的兜底，例如生成路径下 HighContrast 还是空占位。</item>
    /// </list>
    /// 第一条把这一段从「枚举 4000+ 条」降到「查 60 次哈希/二分」。
    /// </remarks>
    private static string AddRoleAliases(
        ResourceDictionary overrides,
        Microsoft.UI.Reactor.Core.OwnEntryIndexCache indexCache,
        string? onlyTheme = null)
    {
        var added = 0;
        var missing = 0;
        var fromLiteral = 0;
        var fromFastLookup = 0;
        var fromSnapshot = 0;
        var fromInherited = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);

        // 60 次查找共用调用方给的批次快照。原先每次查找都线性枚举主题子字典
        // （每份 1283~1718 条，逐条跨 WinRT 边界），Debug 实测这一段占 5.8 秒。
        var themedByTheme = FindAllThemeDictionaries(overrides);

        foreach (var theme in Themes)
        {
            // 延迟补装高对比时只重写该主题，Default/Light 的别名保持不变。
            if (onlyTheme is not null
                && !string.Equals(theme, onlyTheme, StringComparison.OrdinalIgnoreCase)) continue;
            if (!themedByTheme.TryGetValue(theme, out var themed)) continue;

            // 「这份主题字典是不是完整的那一份」只能在写别名**之前**判定：
            // 别名本身也是往这份字典里写的条目，写第一个别名后条目数就变了
            // （HighContrast 1372 -> 1373 -> ...），写在循环里判定会全部落空，
            // 并且会把 HighContrast 的别名整批丢掉。
            var themedComplete = themed.Count == GeneratedWinUI2ThemeOverrides.ThemeEntryCount(theme);

            foreach (var (alias, semantic) in RoleAliases)
            {
                var brush = ResolveSemanticBrush(theme, semantic, themed, themedByTheme, indexCache, themedComplete, out var path);
                if (path == 1) fromLiteral++;
                else if (path == 2) fromFastLookup++;
                else if (path == 3) fromSnapshot++;
                else if (path == 4) fromInherited++;

                if (brush is not null)
                {
                    themed[alias] = brush;
                    // 同一批画刷发布给下游复用：SelfContainedNamedStyles 启动期
                    // 不必再遍历资源树把这本已算好的别名重新解析一遍。
                    s_resolvedRoleBrushes[(theme, alias)] = brush;
                    added++;
                    seen.Add(alias);
                }
                else
                {
                    missing++;
                }
            }
        }
        // src= 分布是这一段唯一值得留在启动日志里的东西：snap 的个数必须恒为 0
        // （任何一次"枚举主题字典取画刷"都是启动期的大头开销，出现即回归）。
        // lit=编译期字面值，fast=完整字典里的 O(1) 取值，inh=本主题缺键时回落
        // Default 的编译期字面值。
        return $"added={added} missing={missing} unique={seen.Count}"
            + $" src=lit:{fromLiteral}/fast:{fromFastLookup}/inh:{fromInherited}/snap:{fromSnapshot}";
    }

    /// <summary>
    /// 取某个主题下语义画刷的一份副本（别名层要的是字面值，不是共享实例）。
    /// </summary>
    private static SolidColorBrush? ResolveSemanticBrush(
        string theme,
        string semantic,
        ResourceDictionary themed,
        Dictionary<string, ResourceDictionary> themedByTheme,
        Microsoft.UI.Reactor.Core.OwnEntryIndexCache indexCache,
        bool themedComplete,
        out int path)
    {
        // 1) 编译期字面值：Default / Light 恒走这条。
        if (GeneratedWinUI2ThemeOverrides.TryGetLiteralBrush(theme, semantic, out var argb, out var opacity))
        {
            path = 1;
            return MakeBrush(argb, opacity);
        }

        // 2) 动态语义画刷（HighContrast 的 {ThemeResource SystemColor*}）：
        //    只有这份主题字典是完整的那一份时，TryGetValue 才不会回退到
        //    应用作用域而拿到别的主题的值。
        //    OwnsBrushKey 是编译期表上的二分查找，结果先取出来复用：原先
        //    命中与未命中两条分支各查一次，白白多做一遍二分。
        var owns = GeneratedWinUI2ThemeOverrides.OwnsBrushKey(theme, semantic);
        if (owns && themedComplete)
        {
            if (themed.TryGetValue(semantic, out var dynamic)
                && dynamic is SolidColorBrush dynamicBrush)
            {
                path = 2;
                return MakeBrush(dynamicBrush);
            }
        }

        // 2b) 本主题没有这个键时回落到 Default 的编译期字面值。Light 只保存与
        //     Default 不同的键（1283 vs 1718），所以有一批语义画刷（例如
        //     SubtleFillColorTransparentBrush）在 Light 里根本没有；旧实现靠
        //     「枚举本主题 -> 枚举 Default」拿到它，现在一次查表即可。
        if (!string.Equals(theme, "Default", StringComparison.Ordinal)
            && GeneratedWinUI2ThemeOverrides.TryGetLiteralBrush("Default", semantic, out var defArgb, out var defOpacity))
        {
            path = 4;
            return MakeBrush(defArgb, defOpacity);
        }

        // 3) 兜底：按自身条目查找（Light 只存与 Default 不同的键时回落到 Default）。
        if (TryFindOwnThemeValue(indexCache, themedByTheme, theme, semantic, out var raw)
            && raw is SolidColorBrush source)
        {
            path = 3;
            return MakeBrush(source);
        }

        path = 0;
        return null;
    }

    private static SolidColorBrush MakeBrush(uint argb, double opacity)
    {
        var brush = new SolidColorBrush(global::Windows.UI.Color.FromArgb(
            (byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        if (opacity < 1.0) brush.Opacity = opacity;
        return brush;
    }

    private static SolidColorBrush MakeBrush(SolidColorBrush source)
    {
        var clone = new SolidColorBrush(source.Color);
        if (source.Opacity < 1.0) clone.Opacity = source.Opacity;
        return clone;
    }

    /// <summary>一次性取出三套主题子字典，避免批次里反复枚举 ThemeDictionaries。</summary>
    private static Dictionary<string, ResourceDictionary> FindAllThemeDictionaries(ResourceDictionary overrides)
    {
        var result = new Dictionary<string, ResourceDictionary>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in overrides.ThemeDictionaries)
        {
            var name = entry.Key?.ToString();
            if (name is not null && entry.Value is ResourceDictionary themed)
                result[name] = themed;
        }
        return result;
    }

    /// <summary>
    /// 在本字典指定的主题子字典里按**自身条目**查找；缺键时（Light/HighContrast
    /// 只存差异）回落到 Default 子字典。不使用 <c>TryGetValue</c>，避免它回退到
    /// 应用作用域。
    /// </summary>
    private static bool TryFindOwnThemeValue(
        Microsoft.UI.Reactor.Core.OwnEntryIndexCache indexCache,
        Dictionary<string, ResourceDictionary> themedByTheme,
        string theme, string key, out object? value)
    {
        if (themedByTheme.TryGetValue(theme, out var themed)
            && indexCache.TryFindOwnEntry(themed, key, out value))
        {
            return true;
        }

        if (!string.Equals(theme, "Default", StringComparison.OrdinalIgnoreCase)
            && themedByTheme.TryGetValue("Default", out var fallback)
            && indexCache.TryFindOwnEntry(fallback, key, out value))
        {
            return true;
        }

        value = null;
        return false;
    }

    /// <summary>
    /// 判断某个画刷键是否有同名字面颜色键（用于 <c>ResourceOverrides.ThemeRef</c>
    /// 生成 <c>{ThemeResource 颜色键}</c> 绑定）。只查本字典，不再回读平台字典。
    /// </summary>
    internal static string? FindPairedColorKey(string brushKey)
    {
        const string suffix = "Brush";
        if (!brushKey.EndsWith(suffix, StringComparison.Ordinal)) return null;
        var colorKey = brushKey.Substring(0, brushKey.Length - suffix.Length);

        // 编译期就知道哪些键是 <Color> 条目：配对不必再全表枚举。
        // 这是启动期最热的路径之一——每个 ThemeRef 资源都会调一次；每次都建
        // 一份主题字典快照的话是 O(资源数 × 4000) 次跨 WinRT 边界调用。
        var compiled = GeneratedWinUI2ThemeOverrides.FindPairedColorKey(brushKey);
        if (compiled is not null) return compiled;

        var overrides = FindInstalledOverrides();
        if (overrides is null) return null;

        // 同一批最多 3 次主题查找：共用一份快照，避免逐主题全表枚举。
        var indexCache = new Microsoft.UI.Reactor.Core.OwnEntryIndexCache();
        var themedByTheme = FindAllThemeDictionaries(overrides);

        foreach (var theme in Themes)
        {
            if (TryFindOwnThemeValue(indexCache, themedByTheme, theme, colorKey, out var value) && value is Color)
                return colorKey;
        }
        return null;
    }

    private static ResourceDictionary? FindInstalledOverrides()
    {
        var resources = Application.Current?.Resources;
        if (resources is null) return null;
        return FindInstalledOverrides(resources, 0);
    }

    private static ResourceDictionary? FindInstalledOverrides(ResourceDictionary resources, int depth)
    {
        if (depth > 4) return null;
        // 必须只认自身条目：TryGetValue 会沿 MergedDictionaries 递归，
        // 在应用根字典上也会命中覆盖层自己的标记并返回根字典（错误的字典）。
        if (Microsoft.UI.Reactor.Core.ResourceLookup.TryFindOwnEntry(resources, MarkerKey, out _))
            return resources;

        var merged = resources.MergedDictionaries;
        for (var i = merged.Count - 1; i >= 0; i--)
        {
            var found = FindInstalledOverrides(merged[i], depth + 1);
            if (found is not null) return found;
        }
        return null;
    }

    private static ResourceDictionary? FindThemeDictionary(ResourceDictionary resources, string theme)
    {
        foreach (var entry in resources.ThemeDictionaries)
        {
            if (string.Equals(entry.Key?.ToString(), theme, StringComparison.OrdinalIgnoreCase))
                return entry.Value as ResourceDictionary;
        }
        return null;
    }
}
