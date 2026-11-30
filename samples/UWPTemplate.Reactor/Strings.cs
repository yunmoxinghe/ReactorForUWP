using System.Globalization;
using System.IO;
using Microsoft.UI.Reactor.Localization;

namespace UwpTemplateReactor;

/// <summary>
/// 文案门面。真源是 <c>Strings/&lt;locale&gt;/Resources.resw</c>（迁自官方 XAML 版
/// UWPTemplate.Package，键名逐字保留），这里只负责「按当前语言查键 + 缺键回退」。
///
/// 为什么不是 x:Uid：本工程没有 XAML 编译器，<c>x:Uid</c> 的展开（
/// <c>ResourceLoader.GetString("Uid/Property")</c>）没人替我们做。所以键名照抄官方的
/// 属性标识符形态（<c>HomeItem.Content</c>），由代码显式查同一个键 —— 资源文件与官方
/// 一一对应，改翻译不用动 C#。
///
/// 为什么保留属性门面而不是把调用点全改成 <c>Loc.*</c>：<c>Program.cs</c> 在
/// <c>ReactorApp.Run</c> 之前就要用 <c>AppDisplayName</c>，那时还没有任何 Reactor
/// 上下文（LocaleProvider / UseIntl 都不可用），静态门面是唯一能覆盖「启动前 + 组件内」
/// 两种调用时机的形状。
/// </summary>
internal static class Strings
{
    /// <summary>与应用清单、官方 csproj 的 DefaultLanguage 一致。</summary>
    private const string DefaultLocale = "zh-CN";

    /// <summary>缺省语言的最后一级回退。</summary>
    private const string FallbackLocale = "en-US";

    /// <summary>
    /// 直接读部署目录下的 resw（<c>ReswResourceProvider</c> 按 XML 解析，不走 PRI/MRT）。
    /// 只在 PRI 取不到时兜底：unpackaged 场景、或 PRI 里确实缺这个键。
    /// 注意 <c>AppContext.BaseDirectory</c> 在 UWP 容器里未必等于包布局目录，所以这条
    /// 路径不能当作主通道——主通道是上面的 PRI。
    /// </summary>
    private static readonly ReswResourceProvider Provider = new(
        defaultLocale: DefaultLocale,
        stringsBasePath: Path.Combine(AppContext.BaseDirectory, "Strings"));

    // ── 门面：属性名与调用点保持不变，值来自 resw ──────────────────────────

    public static string AppDisplayName => Get(global::Loc.AppDisplayName);

    public static string HomeItem => Get(global::Loc.HomeItem_Content);

    public static string HomeWelcome => Get(global::Loc.HomePageWelcomeText_Text);
    public static string HomeJoinButton => Get(global::Loc.HomePageJoinButton_Content);

    public static string AppearanceGroup => Get(global::Loc.AppearanceGroup_Text);
    public static string SoundGroup => Get(global::Loc.SoundGroup_Text);
    public static string AboutGroup => Get(global::Loc.AboutGroup_Text);

    public static string ThemeHeader => Get(global::Loc.ThemeExpander_Header);
    public static string ThemeDescription => Get(global::Loc.ThemeExpander_Description);
    public static string ThemeSystem => Get(global::Loc.ThemeSystem_Content);
    public static string ThemeLight => Get(global::Loc.ThemeLight_Content);
    public static string ThemeDark => Get(global::Loc.ThemeDark_Content);

    public static string MaterialHeader => Get(global::Loc.MaterialExpander_Header);
    public static string MaterialDescription => Get(global::Loc.MaterialExpander_Description);

    // 材质名是产品标识（WinUI 词汇），官方 resw 里也不翻译，保持字面量。
    public static string MaterialMica => "Mica";
    public static string MaterialAcrylic => "Acrylic";

    public static string NavCardHeader => Get(global::Loc.Settings_NavCard_Header);
    public static string NavCardDescription => Get(global::Loc.Settings_NavCard_Description);
    public static string PanePositionLeft => Get(global::Loc.PanePositionLeft_Content);
    public static string PanePositionTop => Get(global::Loc.PanePositionTop_Content);

    public static string SoundCardHeader => Get(global::Loc.Settings_SoundCard_Header);
    public static string SoundCardDescription => Get(global::Loc.Settings_SoundCard_Description);

    public static string QQGroup => Get(global::Loc.QQGroup_Text);
    public static string DiscordGroup => Get(global::Loc.DiscordGroup_Text);
    public static string Feedback => Get(global::Loc.Feedback_Text);

    // 原 en-US resw 里就是 "Settngs" 这个拼写，照抄。
    public static string SettingsBreadcrumb => Get(global::Loc.Settings_Breadcrumb);

    public static string DialogTitle => Get(global::Loc.ExternalOpenDialog_Title);
    public static string DialogPrimary => Get(global::Loc.ExternalOpenDialog_PrimaryButtonText);
    public static string DialogSecondary => Get(global::Loc.ExternalOpenDialog_SecondaryButtonText);
    public static string DialogMessage => Get(global::Loc.DialogMessage_Text);

    /// <summary>版权行：原模板 SettingsPage.xaml.cs 里是硬编码中文格式串，这里收进 resw。</summary>
    public static string Copyright(int year, string publisher) =>
        string.Format(CultureInfo.CurrentCulture, Get(global::Loc.Copyright), year, publisher);

    // ── 查询与回退 ──────────────────────────────────────────────────────

    /// <summary>
    /// 按 应用级覆盖 → 系统首选语言 → .NET 当前 UI 文化 的顺序取第一个有值的语言。
    /// 前两级走 WinRT，AOT/受限环境下失败就静默落到第三级（不能因为取语言失败崩启动）。
    /// </summary>
    private static string? ResolveLocale()
    {
        var overrideLocale = TryGetPrimaryLanguageOverride();
        if (!string.IsNullOrWhiteSpace(overrideLocale)) return overrideLocale;

        var appLanguage = TryGetFirstAppLanguage();
        if (!string.IsNullOrWhiteSpace(appLanguage)) return appLanguage;

        var uiCulture = CultureInfo.CurrentUICulture.Name;
        return string.IsNullOrWhiteSpace(uiCulture) ? null : uiCulture;
    }

    private static string Get(MessageKey key)
    {
        var locale = ResolveLocale();
        var value = Find(locale, key) ?? Find(DefaultLocale, key) ?? Find(FallbackLocale, key);
        // 查不到就退化成键名而不是空串：界面上出现键名能立刻暴露缺资源，
        // 空串只会表现为「控件不见了」。与 XAML 编译器「只为存在的键赋值」的
        // 语义不同，这是纯代码场景下的取舍（没有编译器替我们筛键）。
        return value ?? key.Key;
    }

    /// <summary>
    /// 资源读取两级：
    /// <list type="number">
    /// <item>PRI / MRT（<c>ResourceManager.MainResourceMap</c>）——打包与松散注册的正式通道，
    /// 也是官方 XAML 版走的那条。<c>makepri</c> 把 <c>Strings/&lt;locale&gt;/Resources.resw</c>
    /// 编成 <c>ms-resource://&lt;identity&gt;/Resources/Uid/Property</c>，运行时不依赖物理文件。</item>
    /// <item>物理 resw（<c>ReswResourceProvider</c>）——unpackaged / PRI 缺失时的回退。</item>
    /// </list>
    /// 实测教训：松散注册（<c>Add-AppxPackage -Register</c>）之后布局里的 <c>Strings</c>
    /// 目录会消失，只留 PRI。所以顺序不能反过来——只读物理文件会在重新注册后变成一片键名。
    /// </summary>
    private static string? Find(string? locale, MessageKey key)
    {
        var mrt = FindInPri(locale, key);
        if (mrt is not null) return mrt;

        if (string.IsNullOrWhiteSpace(locale)) return null;
        return Provider.GetString(locale, key.Namespace, key.Key);
    }

    /// <summary>
    /// 按 MRT 的资源名规则查 PRI：resw 的 <c>Uid.Property</c> 在 PRI 里是
    /// <c>Uid/Property</c>（点转分层），简单标识符保持不变。
    ///
    /// 不用 <c>ResourceContext.QualifierValues["Language"]</c> + <c>GetValue(name, ctx)</c>：
    /// 实测（2026-11-29）该写法在 PrimaryLanguageOverride=en-US 时仍返回默认语言（zh-CN）的
    /// 候选，语言限定符没有落到选取上。这里直接遍历 <c>NamedResource.Candidates</c>
    /// 的候选，按候选自身的 Language 限定符匹配，选取过程完全可见、可控。
    /// </summary>
    private static string? FindInPri(string? locale, MessageKey key)
    {
        try
        {
            var subtree = global::Windows.ApplicationModel.Resources.Core.ResourceManager.Current
                .MainResourceMap.GetSubtree("Resources");
            if (subtree is null) return null;

            var resourceName = key.Key.Replace('.', '/');
            if (!subtree.TryGetValue(resourceName, out var named) || named is null) return null;

            if (!string.IsNullOrWhiteSpace(locale))
            {
                foreach (var candidate in named.Candidates)
                {
                    var language = GetCandidateLanguage(candidate);
                    if (language is null || !LanguageMatches(language, locale)) continue;

                    var value = candidate.ValueAsString;
                    if (!string.IsNullOrEmpty(value)) return value;
                }
            }

            // 指定语言没有 → 用第一个非空候选（PRI 里默认语言排在最前）。
            foreach (var candidate in named.Candidates)
            {
                var value = candidate.ValueAsString;
                if (!string.IsNullOrEmpty(value)) return value;
            }

            return null;
        }
        catch
        {
            // 无 package identity / PRI 未就绪 / 键不存在 / AOT 裁剪：交给下一级。
            return null;
        }
    }

    private static string? GetCandidateLanguage(
        global::Windows.ApplicationModel.Resources.Core.ResourceCandidate candidate)
    {
        foreach (var qualifier in candidate.Qualifiers)
        {
            if (string.Equals(qualifier.QualifierName, "Language", StringComparison.OrdinalIgnoreCase))
            {
                return qualifier.QualifierValue;
            }
        }
        return null;
    }

    /// <summary>
    /// 语言标签匹配：完全相等，或主语言子标签相同（zh-CN ↔ zh-Hans-CN、en-US ↔ en-GB）。
    /// </summary>
    private static bool LanguageMatches(string candidate, string wanted)
    {
        if (candidate.Equals(wanted, StringComparison.OrdinalIgnoreCase)) return true;

        var candidatePrimary = candidate.Split('-')[0];
        var wantedPrimary = wanted.Split('-')[0];
        return candidatePrimary.Equals(wantedPrimary, StringComparison.OrdinalIgnoreCase);
    }

    private static string? TryGetPrimaryLanguageOverride()
    {
        try
        {
            return global::Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride;
        }
        catch
        {
            return null;
        }
    }

    private static string? TryGetFirstAppLanguage()
    {
        try
        {
            var languages = global::Windows.Globalization.ApplicationLanguages.Languages;
            return languages is { Count: > 0 } ? languages[0] : null;
        }
        catch
        {
            return null;
        }
    }
}
