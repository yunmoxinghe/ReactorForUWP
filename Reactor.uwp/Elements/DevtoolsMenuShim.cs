using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting.Devtools;
// csproj 全局 Using 引入了 Windows.UI.Xaml.Controls.MenuFlyoutItemBase（平台控件基类），
// 与元素记录同名。上游该签名里裸名指元素版，这里按上游语义显式限定。
using CoreMenuFlyoutItemBase = Microsoft.UI.Reactor.Core.MenuFlyoutItemBase;

namespace Microsoft.UI.Reactor;

public static partial class Factories
{
    /// <summary>
    /// Renders the optional in-app devtools menu when Microsoft.UI.Reactor.Devtools is referenced and active; otherwise returns <see cref="Empty" />.
    /// </summary>
    public static Element DevtoolsMenu(
        Func<IEnumerable<CoreMenuFlyoutItemBase>>? items = null,
        string glyph = "⚡",
        string toolTip = "Devtools",
        string? automationId = null) =>
        ReactorDevtoolsBootstrap.Current?.BuildDevtoolsMenu(items, glyph, toolTip, automationId) ?? Empty();
}
