using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Reactor.Wrappers;

namespace UwpTemplateReactor;

/// <summary>
/// 真正的 CommunityToolkit.WinUI.Controls.SettingsCard / SettingsExpander，
/// 经 Reactor 的 GenerateReactorWrapper 源生成器变成一等 Reactor 元素：
/// 生成器会产出 init 属性、Content 槽、ControlDescriptor，以及
/// RegisterControlAssembly（RegisterAssembly=true，第三方控件必需）注册 XAML 元数据。
/// 模板资源由包的 .pri 提供，注册脚本把它合并进 resources.pri。
/// </summary>
[GenerateReactorWrapper(typeof(SettingsCard),
    Include = new[] { "Header", "Description", "HeaderIcon", "Content", "ContentAlignment", "IsClickEnabled", "IsActionIconVisible" })]
public partial record SettingsCardElement;

[GenerateReactorWrapper(typeof(SettingsExpander),
    Include = new[] { "Header", "Description", "HeaderIcon", "Content", "IsExpanded", "Items" })]
public partial record SettingsExpanderElement;
