using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Windows.Storage;
using Windows.UI.Xaml;
using Microsoft.UI.Reactor.Core;

namespace UwpTemplateReactor;

/// <summary>
/// 端口自原模板 App.xaml.cs 的 AppThemeManager + SettingsManager。
/// 原版把主题/材质挂在 Window.Current.Content (Frame) 上；Reactor 没有单一 Frame 根，
/// 改为静态状态，由 AppShell 在渲染时把 Theme/Material/PanePosition 映射到
/// TitleBar.PreferredTheme / 根元素 RequestedTheme / Backdrop / NavigationView.PaneDisplayMode，
/// 并由 SettingsComponent 经 SaveXxx 写回 + 广播。
/// 声音开关按原版 LoadSettings/ApplySettings 同步 ElementSoundPlayer.State。
/// </summary>
internal static class TemplateState
{
    public static ElementTheme Theme { get; private set; } = ElementTheme.Default;
    public static BackdropKind Material { get; private set; } = BackdropKind.Mica;
    public static string PanePosition { get; private set; } = "Left";
    public static bool EnableSound { get; private set; } = true;

    public static event Action? Changed;
    public static void NotifyChanged() => Changed?.Invoke();

    private static bool s_loaded;

    /// <summary>
    /// 幂等的按需加载：对齐官方 App.xaml.cs 的时机——设置只在第一次真正要用
    /// 主题/材质/声音（即首帧渲染前）时读盘，而不是在 Application.Start 回调里
    /// 构造 App 时同步读盘。
    /// </summary>
    public static void EnsureLoaded()
    {
        if (s_loaded) return;
        s_loaded = true;
        Load();
    }

    /// <summary>从磁盘加载一次设置，并同步声音状态。</summary>
    public static void Load()
    {
        var s = SettingsManager.Instance;
        Theme = s.AppTheme switch
        {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
        Material = s.AppMaterial == "Acrylic" ? BackdropKind.DesktopAcrylic : BackdropKind.Mica;
        PanePosition = s.PanePosition;
        EnableSound = s.EnableSound;
        ApplySound();
    }

    /// <summary>当前实际是否为深色（供 TitleBar.PreferredTheme 决定系统按钮明暗）。</summary>
    public static bool IsDark =>
        Theme == ElementTheme.Dark ||
        (Theme == ElementTheme.Default && Application.Current?.RequestedTheme == ApplicationTheme.Dark);

    public static void SaveTheme(string value)
    {
        SettingsManager.Instance.AppTheme = value;
        Theme = value switch
        {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
        NotifyChanged();
    }

    public static void SaveMaterial(string value)
    {
        SettingsManager.Instance.AppMaterial = value;
        Material = value == "Acrylic" ? BackdropKind.DesktopAcrylic : BackdropKind.Mica;
        NotifyChanged();
    }

    public static void SavePanePosition(string value)
    {
        SettingsManager.Instance.PanePosition = value;
        PanePosition = value;
        NotifyChanged();
    }

    public static void SaveSound(bool on)
    {
        SettingsManager.Instance.EnableSound = on;
        EnableSound = on;
        ApplySound();
        NotifyChanged();
    }

    private static void ApplySound()
    {
        try
        {
            ElementSoundPlayer.State = EnableSound
                ? ElementSoundPlayerState.On
                : ElementSoundPlayerState.Off;
        }
        catch { /* 无音频设备时忽略 */ }
    }
}

/// <summary>线程安全的 JSON 文件设置管理器（端口自原 App.xaml.cs 的 SettingsManager）。</summary>
public sealed class SettingsManager
{
    private static SettingsManager? _instance;
    public static SettingsManager Instance => _instance ??= new SettingsManager();

    private readonly string _path;
    private readonly AppSettings _settings;

    private SettingsManager()
    {
        _path = Path.Combine(ApplicationData.Current.LocalFolder.Path, "app_settings.json");
        _settings = LoadFromFile();
    }

    public string AppTheme { get => _settings.AppTheme; set { _settings.AppTheme = value; Save(); } }
    public string AppMaterial { get => _settings.AppMaterial; set { _settings.AppMaterial = value; Save(); } }
    public string PanePosition { get => _settings.PanePosition; set { _settings.PanePosition = value; Save(); } }
    public bool EnableSound { get => _settings.EnableSound; set { _settings.EnableSound = value; Save(); } }

    private void Save()
    {
        try
        {
            string json = JsonSerializer.Serialize(_settings, AppSettingsJsonContext.Default.AppSettings);
            File.WriteAllText(_path, json);
        }
        catch { /* best-effort persistence */ }
    }

    private AppSettings LoadFromFile()
    {
        try
        {
            if (File.Exists(_path))
            {
                string json = File.ReadAllText(_path);
                var settings = JsonSerializer.Deserialize(json, AppSettingsJsonContext.Default.AppSettings);
                if (settings is not null) return settings;
            }
        }
        catch { /* fall through to defaults */ }
        return new AppSettings();
    }
}

/// <summary>强类型设置数据（AOT 安全：配合源生成上下文序列化）。</summary>
public sealed class AppSettings
{
    public string AppTheme { get; set; } = "System";
    public string AppMaterial { get; set; } = "Mica";
    public string PanePosition { get; set; } = "Left";
    public bool EnableSound { get; set; } = true;
}

[JsonSerializable(typeof(AppSettings))]
internal sealed partial class AppSettingsJsonContext : JsonSerializerContext { }
