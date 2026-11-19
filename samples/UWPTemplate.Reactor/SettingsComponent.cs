using System;
using Windows.ApplicationModel;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace UwpTemplateReactor;

/// <summary>
/// 原模板 Pages/SettingsPage.xaml 的等价 Reactor 复刻，用的是**真正的**
/// CommunityToolkit.WinUI.Controls.SettingsExpander / SettingsCard 控件
/// （经 GenerateReactorWrapper 变成 Reactor 元素），不再是手搓 Border 卡片。
///
/// 结构逐项对齐原 XAML：
///   ScrollView > Grid > StackPanel(MaxWidth=1000, Spacing=4, Margin=20,0,20,36)
///   - 节标题 BodyStrongTextBlockStyle + Margin(0,32,0,8)
///   面包屑与首个节标题之间的留白属于外壳布局（AppShell 的面包屑行，即「导航下」），
///   页面自身不加顶部 padding。
///   - SettingsExpander(Theme)  : HeaderIcon=FontIcon(E706), Description, Items=[SettingsCard>RadioButtons]
///   - SettingsExpander(Material): HeaderIcon=FontIcon(E2B1), Description, Items=[SettingsCard>RadioButtons]
///   - SettingsCard(Nav)        : HeaderIcon=FontIcon(F594), Description, Content=ComboBox
///   - SettingsCard(Sound)      : HeaderIcon=FontIcon(E767), Description, Content=ToggleSwitch
///   - SettingsExpander(About)  : HeaderIcon=BitmapIcon(包 Logo), Description=版权,
///                                Content=版本号(次要文字), Items=[SettingsCard>QQ/Discord 链接]
///   - HyperlinkButton(Feedback): FontIcon(ED15) + 文案
/// 文案经 Strings 按系统语言取自原 resw。HeaderIcon 是 IconElement，生成器不映射，
/// 用 .Set(c => c.HeaderIcon = ...) 这个官方 escape hatch 写入。
/// </summary>
class SettingsComponent : Component<Action<string>>
{
    const string ThemeGlyph = "\uE706";
    const string MaterialGlyph = "\uE2B1";
    const string NavGlyph = "\uF594";
    const string SoundGlyph = "\uE767";
    const string FeedbackGlyph = "\uED15";

    public override Element Render()
    {
        var openExternal = Props;

        int themeIndex = TemplateState.Theme switch
        {
            ElementTheme.Light => 1,
            ElementTheme.Dark => 2,
            _ => 0
        };
        int materialIndex = TemplateState.Material == BackdropKind.DesktopAcrylic ? 1 : 0;
        int paneIndex = TemplateState.PanePosition == "Top" ? 1 : 0;

        var v = Package.Current.Id.Version;
        var versionText = $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}";
        var copyright = Strings.Copyright(DateTime.Now.Year, Package.Current.PublisherDisplayName);

        // ── 主题 SettingsExpander（原 ThemeExpander，IsExpanded=False）──
        Element ThemeExpander() =>
            SettingsExpanderElement.SettingsExpander(
                header: Strings.ThemeHeader,
                description: Strings.ThemeDescription,
                isExpanded: false,
                items:
                [
                    SettingsCardElement.SettingsCard(
                        contentAlignment: ContentAlignment.Left,
                        content: RadioButtons(
                            [Strings.ThemeSystem, Strings.ThemeLight, Strings.ThemeDark],
                            themeIndex,
                            idx => TemplateState.SaveTheme(idx switch { 1 => "Light", 2 => "Dark", _ => "System" })))
                ])
            .Set(c => c.HeaderIcon = new FontIcon { Glyph = ThemeGlyph });

        // ── 材质 SettingsExpander（原 MaterialExpander）──
        Element MaterialExpander() =>
            SettingsExpanderElement.SettingsExpander(
                header: Strings.MaterialHeader,
                description: Strings.MaterialDescription,
                isExpanded: false,
                items:
                [
                    SettingsCardElement.SettingsCard(
                        contentAlignment: ContentAlignment.Left,
                        content: RadioButtons(
                            [Strings.MaterialMica, Strings.MaterialAcrylic],
                            materialIndex,
                            idx => TemplateState.SaveMaterial(idx == 1 ? "Acrylic" : "Mica")))
                ])
            .Set(c => c.HeaderIcon = new FontIcon { Glyph = MaterialGlyph });

        // ── 导航栏位置 SettingsCard（原 Settings_NavCard）──
        Element NavCard() =>
            SettingsCardElement.SettingsCard(
                header: Strings.NavCardHeader,
                description: Strings.NavCardDescription,
                content: ComboBox(
                    [Strings.PanePositionLeft, Strings.PanePositionTop],
                    paneIndex,
                    idx => TemplateState.SavePanePosition(idx == 1 ? "Top" : "Left"))
                    .Width(160))
            .Set(c => c.HeaderIcon = new FontIcon { Glyph = NavGlyph });

        // ── 声音 SettingsCard（原 Settings_SoundCard）──
        Element SoundCard() =>
            SettingsCardElement.SettingsCard(
                header: Strings.SoundCardHeader,
                description: Strings.SoundCardDescription,
                content: ToggleSwitch(TemplateState.EnableSound,
                    onIsOnChanged: on => TemplateState.SaveSound(on)))
            .Set(c => c.HeaderIcon = new FontIcon { Glyph = SoundGlyph });

        // ── 关于 SettingsExpander（原 TxtAppName）──
        // 原版右侧版本号用 TextFillColorSecondaryBrush；这里从 Application.Resources
        // 按同名键取（主题 XBF 已注入该笔刷），与官方 Foreground 一致。
        Element AboutExpander() =>
            SettingsExpanderElement.SettingsExpander(
                header: Package.Current.DisplayName,
                description: copyright,
                isExpanded: false,
                items:
                [
                    SettingsCardElement.SettingsCard(
                        contentAlignment: ContentAlignment.Left,
                        content: VStack(8,
                            HyperlinkButton(Strings.QQGroup,
                                onClick: () => openExternal("https://qm.qq.com/q/UPnTGW164m"))
                                .SoundMode(ElementSoundMode.FocusOnly),
                            HyperlinkButton(Strings.DiscordGroup,
                                onClick: () => openExternal("https://discord.gg/4NScc8sEzw"))
                                .SoundMode(ElementSoundMode.FocusOnly)
                        ))
                ])
            .Set(c =>
            {
                // 原 BitmapIcon ShowAsMonochrome=False, UriSource=Package.Current.Logo
                c.HeaderIcon = new BitmapIcon
                {
                    UriSource = Package.Current.Logo,
                    ShowAsMonochrome = false
                };
                // 原 TxtVersion 是 Expander 右侧 Content（Foreground=TextFillColorSecondaryBrush）。
                // wrapper 的 Content 槽是 object（非 Reactor Element），故用 Set 写原生 TextBlock。
                c.Content = new TextBlock
                {
                    Text = versionText,
                    Foreground = (Windows.UI.Xaml.Media.Brush)
                        Application.Current.Resources["TextFillColorSecondaryBrush"]
                };
            });

        // 反馈链接：FontIcon(ED15) + 文案
        Element FeedbackLink() => Border(
            HStack(8,
                Icon(FontIcon(FeedbackGlyph, fontSize: 16))
                    .VerticalAlignment(VerticalAlignment.Center),
                HyperlinkButton(Strings.Feedback,
                    onClick: () => openExternal("https://forms.office.com/r/jzsFaQKCpr"))
                    .SoundMode(ElementSoundMode.FocusOnly)
            )
        ).Margin(0, 8, 0, 0);

        return ScrollView(
            VStack(4,
                SectionHeader(Strings.AppearanceGroup).Margin(0, 0, 0, 8),  // 原版首节覆盖为 0,0,0,8
                ThemeExpander(),
                MaterialExpander(),
                NavCard(),

                SectionHeader(Strings.SoundGroup),
                SoundCard(),

                SectionHeader(Strings.AboutGroup),
                AboutExpander(),
                FeedbackLink()
            )
            .Margin(20, 0, 20, 36)
        );
    }

    /// <summary>节标题：SettingsSectionHeaderTextBlockStyle = BodyStrongTextBlockStyle + Margin(0,32,0,8)。</summary>
    static Element SectionHeader(string text) =>
        TextBlock(text).ApplyStyle("BodyStrongTextBlockStyle").Margin(0, 32, 0, 8);
}
