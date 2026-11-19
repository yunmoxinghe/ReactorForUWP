using System.Globalization;

namespace UwpTemplateReactor;

/// <summary>
/// 原模板全部文案由 x:Uid 指向 UWPTemplate.Package/Strings/{en-US,zh-CN}/Resources.resw，
/// 由 MRT 按系统语言选择（中文系统显示中文）。本工程是纯 Reactor + 松散注册 + AOT，
/// resw 不进 makepri 索引，故把同一套键值内建为双语字典，按当前 UI 语言选择，
/// 行为与官方 ResourceLoader 对齐。键名与原 resw 的 data name 一一对应。
/// </summary>
internal static class Strings
{
    private static bool Zh => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";

    // AppDisplayName
    public static string AppDisplayName => Zh ? "UWP 模板" : "UWP Template";

    // HomeItem.Content
    public static string HomeItem => Zh ? "主页" : "Home";

    // HomePageWelcomeText.Text / HomePageJoinButton.Content
    public static string HomeWelcome => Zh
        ? "欢迎来到主页，这是一个 UWP 模板应用"
        : "Welcome to the homepage, this is a UWP template app";
    public static string HomeJoinButton => Zh ? "查看Github仓库" : "View GitHub repository";

    // Group headers
    public static string AppearanceGroup => Zh ? "外观" : "Appearance";
    public static string SoundGroup => Zh ? "声音" : "Sound";
    public static string AboutGroup => Zh ? "关于" : "About";

    // ThemeExpander
    public static string ThemeHeader => Zh ? "应用主题" : "App Theme";
    public static string ThemeDescription => Zh ? "选择要显示的应用主题" : "Select the app theme to display";
    public static string ThemeSystem => Zh ? "跟随系统" : "System Default";
    public static string ThemeLight => Zh ? "浅色" : "Light";
    public static string ThemeDark => Zh ? "深色" : "Dark";

    // MaterialExpander
    public static string MaterialHeader => Zh ? "背景材质" : "Background Material";
    public static string MaterialDescription => Zh ? "选择要显示的应用材质" : "Select the app material to display";
    public static string MaterialMica => "Mica";
    public static string MaterialAcrylic => "Acrylic";

    // Settings_NavCard
    public static string NavCardHeader => Zh ? "导航栏位置" : "Navigation Pane Position";
    public static string NavCardDescription => Zh ? "选择要显示的导航栏位置" : "Select the navigation bar position to display";
    public static string PanePositionLeft => Zh ? "左侧" : "Left";
    public static string PanePositionTop => Zh ? "顶部" : "Top";

    // Settings_SoundCard
    public static string SoundCardHeader => Zh ? "控件声音" : "Control sound";
    public static string SoundCardDescription => Zh ? "控制应用中的交互提示音" : "Control interaction sounds in the app";

    // About links
    public static string QQGroup => Zh ? "QQ 群" : "QQ Group";
    public static string DiscordGroup => Zh ? "Discord 频道" : "Discord Channel";
    public static string Feedback => Zh ? "发送反馈" : "Send Feedback";

    // Settings_Breadcrumb（原 en-US resw 里就是 "Settngs" 这个拼写，照抄）
    public static string SettingsBreadcrumb => Zh ? "设置" : "Settngs";

    // ExternalOpenDialog
    public static string DialogTitle => Zh
        ? "此应用尝试打开外部应用"
        : "This app is trying to open an external application";
    public static string DialogPrimary => Zh ? "是" : "Yes";     // 确认打开
    public static string DialogSecondary => Zh ? "否" : "No";   // 取消
    public static string DialogMessage => Zh ? "是否允许？" : "Do you allow it?";

    /// <summary>版权行：原模板 SettingsPage.xaml.cs 里硬编码的中文格式。</summary>
    public static string Copyright(int year, string publisher) =>
        Zh ? $"©{year} {publisher}。保留所有权利。"
           : $"©{year} {publisher}. All rights reserved.";
}
