using Microsoft.UI.Reactor.Core;
// csproj 全局 Using 引入了 Windows.UI.Xaml.Controls.MenuFlyoutItemBase（平台控件基类），
// 与元素记录同名。上游该签名（src/Reactor/Hosting/Devtools/Contract/IReactorDevtoolsHost.cs）
// 里裸名指元素版，这里按上游语义显式限定。
using CoreMenuFlyoutItemBase = Microsoft.UI.Reactor.Core.MenuFlyoutItemBase;

namespace Microsoft.UI.Reactor.Hosting.Devtools;

public interface IReactorDevtoolsHost
{
    bool TryHandleCommandLine(ReactorDevtoolsBootRequest request);

    Element? BuildDevtoolsMenu(
        Func<IEnumerable<CoreMenuFlyoutItemBase>>? items,
        string glyph,
        string toolTip,
        string? automationId);
}
