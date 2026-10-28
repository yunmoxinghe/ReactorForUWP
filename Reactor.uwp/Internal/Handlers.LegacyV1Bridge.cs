// V1-protocol bridges for legacy <see cref="ElementHandler{TElement,TControl}"/> handlers.
//
// These handlers are authored against the old non-generic <c>IElementHandler</c> contract
// (Mount(Reconciler, Element, Action)), but the V1 reconciler resolves handlers only through
// the generic <c>IElementHandler&lt;TElement,TControl&gt;</c> surface
// (Mount(MountContext, TElement), …). Each legacy handler gets a thin adapter that reuses the
// proven logic verbatim and simply translates the V1 context structs onto the legacy
// <c>Reconciler</c> API, so the element becomes mountable via the V1
// <c>ControlRegistry</c> (lazy self-registration via the element's static cctor + Reg&lt;,,&gt;).
//
// All three handlers mount their children imperatively inside Mount/Update
// (reconciler.Build / reconciler.BuildIcon), so the adapter leaves the default
// <c>Children</c> (null / leaf) — the legacy logic owns child reconciliation, exactly like
// the already-shipped <see cref="VirtualizingListV1Handler"/>.
using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml.Controls;

namespace Reactor.Uwp.Internal;

/// <summary>V1-protocol bridge for the legacy <see cref="FontIconHandler"/>.</summary>
internal sealed class FontIconV1Handler
    : Microsoft.UI.Reactor.Core.V1Protocol.IElementHandler<FontIconElement, FontIcon>
{
    private readonly IElementHandler _legacy = new FontIconHandler();

    public FontIcon Mount(
        Microsoft.UI.Reactor.Core.V1Protocol.MountContext ctx, FontIconElement element)
        => (FontIcon)_legacy.Mount(ctx.Reconciler, element, ctx.RequestRerender);

    public void Update(
        Microsoft.UI.Reactor.Core.V1Protocol.UpdateContext ctx,
        FontIconElement oldEl, FontIconElement newEl, FontIcon control)
        => _legacy.TryUpdate(ctx.Reconciler, oldEl, newEl, control, ctx.RequestRerender);

    public void Unmount(
        Microsoft.UI.Reactor.Core.V1Protocol.UnmountContext ctx, FontIcon control)
        => _legacy.Unmount(ctx.Reconciler, control);
}

/// <summary>V1-protocol bridge for the legacy <see cref="SettingsCardHandler"/>.</summary>
internal sealed class SettingsCardV1Handler
    : Microsoft.UI.Reactor.Core.V1Protocol.IElementHandler<SettingsCardElement, SettingsCard>
{
    private readonly IElementHandler _legacy = new SettingsCardHandler();

    public SettingsCard Mount(
        Microsoft.UI.Reactor.Core.V1Protocol.MountContext ctx, SettingsCardElement element)
        => (SettingsCard)_legacy.Mount(ctx.Reconciler, element, ctx.RequestRerender);

    public void Update(
        Microsoft.UI.Reactor.Core.V1Protocol.UpdateContext ctx,
        SettingsCardElement oldEl, SettingsCardElement newEl, SettingsCard control)
        => _legacy.TryUpdate(ctx.Reconciler, oldEl, newEl, control, ctx.RequestRerender);

    public void Unmount(
        Microsoft.UI.Reactor.Core.V1Protocol.UnmountContext ctx, SettingsCard control)
        => _legacy.Unmount(ctx.Reconciler, control);
}

/// <summary>V1-protocol bridge for the legacy <see cref="SettingsExpanderHandler"/>.</summary>
internal sealed class SettingsExpanderV1Handler
    : Microsoft.UI.Reactor.Core.V1Protocol.IElementHandler<SettingsExpanderElement, SettingsExpander>
{
    private readonly IElementHandler _legacy = new SettingsExpanderHandler();

    public SettingsExpander Mount(
        Microsoft.UI.Reactor.Core.V1Protocol.MountContext ctx, SettingsExpanderElement element)
        => (SettingsExpander)_legacy.Mount(ctx.Reconciler, element, ctx.RequestRerender);

    public void Update(
        Microsoft.UI.Reactor.Core.V1Protocol.UpdateContext ctx,
        SettingsExpanderElement oldEl, SettingsExpanderElement newEl, SettingsExpander control)
        => _legacy.TryUpdate(ctx.Reconciler, oldEl, newEl, control, ctx.RequestRerender);

    public void Unmount(
        Microsoft.UI.Reactor.Core.V1Protocol.UnmountContext ctx, SettingsExpander control)
        => _legacy.Unmount(ctx.Reconciler, control);
}
