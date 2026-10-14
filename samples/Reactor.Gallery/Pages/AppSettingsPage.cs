using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml;
using static Microsoft.UI.Reactor.Factories;

namespace Reactor.Gallery.Pages;

/// <summary>
/// 应用设置页（左侧导航底部那一项进入）。
/// </summary>
/// <remarks>
/// 与 XAML 模板一一对应，差别只来自"这些是用 C# 表达的"：用到的还是同样的
/// <c>SettingsCard</c> / <c>SettingsExpander</c> 那些 Toolkit 控件。
/// <para>
/// <b>状态不在这里。</b>主题要挂在<b>根元素</b>上才对整个窗口生效
/// （<c>RequestedTheme</c> 只作用于该元素及其子树），所以由外壳持有并通过 Context
/// 下发——这里只负责读写。这样"换个页面设置就丢"和"只有本页变主题"两个毛病一起消失。
/// </para>
/// </remarks>
public sealed class AppSettingsPage : Component
{
    private static readonly string[] ThemeNames = { "跟随系统", "浅色", "深色" };

    public override Element Render()
    {
        var settings = UseContext(SettingsStore.Settings);
        var (lastResult, setLastResult) = UseState("还没操作过");

        // 对齐官方 SettingsPage：页头是 TitleTextBlockStyle + MaxWidth 1064，
        // 内容 StackPanel 同样 MaxWidth 1064（宽屏上不让它拉满），
        // 并按「Appearance & behavior」/「About」分节。
        return ScrollViewer(
            VStack(14,
                TextBlock("设置").Title().MaxWidth(1064),

                // 官方的分节标题用 SettingsSectionHeaderTextBlockStyle（Toolkit 提供），
                // 本框架没暴露对应修饰器，用 BodyStrong（14 加粗）近似：它要起的作用是
                // "这一组的起点"，不是又一个级别的标题。
                TextBlock("外观与行为").BodyStrong(),

                SettingsCard(
                    header: "主题",
                    description: "立即生效，并写入本地设置（下次启动保持）。整棵树会按 XAML 的主题继承一起换色。",
                    headerIcon: FontIcon("\uE790"),
                    contentAlignment: SettingsCardContentAlignment.Vertical,
                    content: RadioButtons(
                        ThemeNames,
                        Optional<int>.Of(settings.Theme),
                        settings.SetTheme)),

                // 背景材质照模板 MainPage 那张卡（`FontIcon("\uE2B1")`，Mica / Acrylic 二选），
                // 值本身由外壳挂在根元素上——这一页只负责挑，挂载在 SampleShell 里。
                SettingsExpander(
                    header: "背景材质",
                    description: "云母（Mica）或桌面亚克力。需要 Windows 11 且系统开着「透明效果」；"
                        + "否则 XAML 静默回退纯色（可用「受控控件诊断」页的自检行确认当前环境）。",
                    headerIcon: FontIcon("\uE2B1", fontSize: 20),
                    items: new Element?[]
                    {
                        SettingsCard(
                            content: RadioButtons(
                                new[] { "云母", "桌面亚克力" },
                                Optional<int>.Of(settings.Material),
                                settings.SetMaterial)
                                .Padding(0, 0, 0, 12),
                            contentAlignment: SettingsCardContentAlignment.Left),
                    })
                    .MinHeight(70),

                SettingsCard(
                    header: "控件音效",
                    description: "控件自带的系统音效。设为开之后，所有控件都会播对应的操作音。",
                    headerIcon: FontIcon("\uE7F3"),
                    content: HStack(8,
                        ToggleSwitch(Optional<bool>.Of(settings.Sound), settings.SetSound),
                        Button("试听", () =>
                            {
                                var (_, message) = SoundService.TryPreview();
                                setLastResult(message);
                            })
                            .Disabled(!settings.Sound))),

                // 快捷键是"只有按了才知道有"的那类功能，写没写出来区别很大：
                // 不写出来等于没有。两条都是挂在外壳根元素上的官方 KeyboardAccelerator，
                // 不是页面自己监听按键。
                SettingsCard(
                    header: "键盘快捷键",
                    description: "Ctrl + F —— 把焦点送到顶部搜索框；Alt + ← —— 返回上一层。",
                    headerIcon: FontIcon("\uE92E")),

                SettingsExpander(
                    header: "高级",
                    description: "点一下展开",
                    headerIcon: FontIcon("\uE713"),
                    items: new Element?[]
                    {
                        SettingsCard(
                            header: "自动更新",
                            content: ToggleSwitch(Optional<bool>.Of(settings.AutoUpdate), settings.SetAutoUpdate),
                            contentAlignment: SettingsCardContentAlignment.Left),
                        SettingsCard(
                            header: "清理缓存",
                            description: "只清应用临时文件夹，不动个人数据。",
                            content: Button("清理", () =>
                            {
                                // 异步但不等：async void 在事件回调里是允许的，
                                // 结果回来再 setState。
                                _ = ClearAsync(setLastResult);
                            })),
                    }),

                TextBlock("关于").BodyStrong(),

                SettingsExpander(
                    header: "关于",
                    description: "这个示例本身就是框架的一份测试计划。",
                    headerIcon: FontIcon("\uE946"),
                    items: new Element?[]
                    {
                        SettingsCard(
                            header: "框架引用方式",
                            description: "ProjectReference（仓库里的源码），不是 NuGet 包——这样改完框架能立刻看到效果。"),
                        SettingsCard(
                            header: "示例数量",
                            description: $"分类 {SampleIndex.Categories.Count} 个，控件条目 {SampleIndex.AllItems.Count()} 项。"),
                    }),

                TextBlock($"上一次操作结果：{lastResult}").Caption().Subtle())
                // 对齐官方 SettingsPage：header Margin 36,24,36,0 + 内容 Padding 36,0,36,0。
                // 内容限宽 1064（官方 StackPanel 的 MaxWidth），宽屏上不把卡片拉满。
                .MaxWidth(1064)
                .HAlign(HorizontalAlignment.Left)
                .Padding(36, 24, 36, 36));
    }

    private static async Task ClearAsync(Action<string> report)
    {
        var removed = await SettingsStore.ClearTempAsync();
        report($"已清理 {removed} 个临时文件");
    }
}
