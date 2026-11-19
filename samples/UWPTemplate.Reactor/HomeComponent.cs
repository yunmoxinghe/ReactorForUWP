using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml;
using static Microsoft.UI.Reactor.Factories;

namespace UwpTemplateReactor;

/// <summary>
/// 纯 Reactor 复刻原模板 Pages/HomePage.xaml：
/// Grid &gt; StackPanel(HorizontalAlignment=Center, VerticalAlignment=Center, Spacing=12)
///   TextBlock x:Uid="HomePageWelcomeText" FontSize=24
///   Button   x:Uid="HomePageJoinButton" Style=AccentButtonStyle Width=180
///            Tag=GitHub 地址、Click→MainPage.OpenExternalLink
/// 文案经 Strings 按系统语言取自原 resw；按钮点击经 AppShell.OpenExternal 走确认对话框。
/// </summary>
class HomeComponent : Component<Action<string>>
{
    public override Element Render()
    {
        var openExternal = Props;
        return Grid(
            [GridSize.Star()],
            [GridSize.Star()],
            VStack(12,
                TextBlock(Strings.HomeWelcome)
                    .HorizontalAlignment(HorizontalAlignment.Center)
                    .FontSize(24),
                Button(Strings.HomeJoinButton,
                        () => openExternal("https://github.com/Furry-Xiyi/UWP-Blank-Template"))
                    .ApplyStyle("AccentButtonStyle")
                    // 对齐官方弹窗的 FocusOnly 音效规范：点击不响 Invoke，只留弹窗
                    // 默认按钮聚焦的一声，避免声明式 render 往返把两声拉开成"响两声"。
                    .SoundMode(ElementSoundMode.FocusOnly)
                    .Width(180)
                    .HorizontalAlignment(HorizontalAlignment.Center)
            )
            .HorizontalAlignment(HorizontalAlignment.Center)
            .VerticalAlignment(VerticalAlignment.Center)
        );
    }
}
