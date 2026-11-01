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

/// <summary>V1-protocol bridge for the legacy <see cref="BitmapIconHandler"/>.</summary>
internal sealed class BitmapIconV1Handler
    : Microsoft.UI.Reactor.Core.V1Protocol.IElementHandler<BitmapIconElement, Windows.UI.Xaml.Controls.BitmapIcon>
{
    private readonly IElementHandler _legacy = new BitmapIconHandler();
    public Windows.UI.Xaml.Controls.BitmapIcon Mount(
        Microsoft.UI.Reactor.Core.V1Protocol.MountContext ctx, BitmapIconElement element)
        => (Windows.UI.Xaml.Controls.BitmapIcon)_legacy.Mount(ctx.Reconciler, element, ctx.RequestRerender);
    public void Update(
        Microsoft.UI.Reactor.Core.V1Protocol.UpdateContext ctx,
        BitmapIconElement oldEl, BitmapIconElement newEl, Windows.UI.Xaml.Controls.BitmapIcon control)
        => _legacy.TryUpdate(ctx.Reconciler, oldEl, newEl, control, ctx.RequestRerender);
    public void Unmount(
        Microsoft.UI.Reactor.Core.V1Protocol.UnmountContext ctx, Windows.UI.Xaml.Controls.BitmapIcon control)
        => _legacy.Unmount(ctx.Reconciler, control);
}

/// <summary>V1-protocol bridge for the legacy <see cref="ImageIconHandler"/>.</summary>
internal sealed class ImageIconV1Handler
    : Microsoft.UI.Reactor.Core.V1Protocol.IElementHandler<ImageIconElement, Microsoft.UI.Xaml.Controls.ImageIcon>
{
    private readonly IElementHandler _legacy = new ImageIconHandler();
    public Microsoft.UI.Xaml.Controls.ImageIcon Mount(
        Microsoft.UI.Reactor.Core.V1Protocol.MountContext ctx, ImageIconElement element)
        => (Microsoft.UI.Xaml.Controls.ImageIcon)_legacy.Mount(ctx.Reconciler, element, ctx.RequestRerender);
    public void Update(
        Microsoft.UI.Reactor.Core.V1Protocol.UpdateContext ctx,
        ImageIconElement oldEl, ImageIconElement newEl, Microsoft.UI.Xaml.Controls.ImageIcon control)
        => _legacy.TryUpdate(ctx.Reconciler, oldEl, newEl, control, ctx.RequestRerender);
    public void Unmount(
        Microsoft.UI.Reactor.Core.V1Protocol.UnmountContext ctx, Microsoft.UI.Xaml.Controls.ImageIcon control)
        => _legacy.Unmount(ctx.Reconciler, control);
}

/// <summary>V1-protocol bridge for the legacy <see cref="RatingControlHandler"/>.</summary>
internal sealed class RatingV1Handler
    : Microsoft.UI.Reactor.Core.V1Protocol.IElementHandler<RatingElement, Microsoft.UI.Xaml.Controls.RatingControl>
{
    private readonly IElementHandler _legacy = new RatingControlHandler();
    public Microsoft.UI.Xaml.Controls.RatingControl Mount(
        Microsoft.UI.Reactor.Core.V1Protocol.MountContext ctx, RatingElement element)
        => (Microsoft.UI.Xaml.Controls.RatingControl)_legacy.Mount(ctx.Reconciler, element, ctx.RequestRerender);
    public void Update(
        Microsoft.UI.Reactor.Core.V1Protocol.UpdateContext ctx,
        RatingElement oldEl, RatingElement newEl, Microsoft.UI.Xaml.Controls.RatingControl control)
        => _legacy.TryUpdate(ctx.Reconciler, oldEl, newEl, control, ctx.RequestRerender);
    public void Unmount(
        Microsoft.UI.Reactor.Core.V1Protocol.UnmountContext ctx, Microsoft.UI.Xaml.Controls.RatingControl control)
        => _legacy.Unmount(ctx.Reconciler, control);
}

/// <summary>V1-protocol bridge for the legacy <see cref="TwoPaneViewHandler"/>.</summary>
internal sealed class TwoPaneViewV1Handler
    : Microsoft.UI.Reactor.Core.V1Protocol.IElementHandler<TwoPaneViewElement, Microsoft.UI.Xaml.Controls.TwoPaneView>
{
    private readonly IElementHandler _legacy = new TwoPaneViewHandler();
    public Microsoft.UI.Xaml.Controls.TwoPaneView Mount(
        Microsoft.UI.Reactor.Core.V1Protocol.MountContext ctx, TwoPaneViewElement element)
        => (Microsoft.UI.Xaml.Controls.TwoPaneView)_legacy.Mount(ctx.Reconciler, element, ctx.RequestRerender);
    public void Update(
        Microsoft.UI.Reactor.Core.V1Protocol.UpdateContext ctx,
        TwoPaneViewElement oldEl, TwoPaneViewElement newEl, Microsoft.UI.Xaml.Controls.TwoPaneView control)
        => _legacy.TryUpdate(ctx.Reconciler, oldEl, newEl, control, ctx.RequestRerender);
    public void Unmount(
        Microsoft.UI.Reactor.Core.V1Protocol.UnmountContext ctx, Microsoft.UI.Xaml.Controls.TwoPaneView control)
        => _legacy.Unmount(ctx.Reconciler, control);
}

/// <summary>V1-protocol bridge for the legacy <see cref="VariableSizedWrapGridHandler"/>.</summary>
internal sealed class VariableSizedWrapGridV1Handler
    : Microsoft.UI.Reactor.Core.V1Protocol.IElementHandler<VariableSizedWrapGridElement, Windows.UI.Xaml.Controls.VariableSizedWrapGrid>
{
    private readonly IElementHandler _legacy = new VariableSizedWrapGridHandler();
    public Windows.UI.Xaml.Controls.VariableSizedWrapGrid Mount(
        Microsoft.UI.Reactor.Core.V1Protocol.MountContext ctx, VariableSizedWrapGridElement element)
        => (Windows.UI.Xaml.Controls.VariableSizedWrapGrid)_legacy.Mount(ctx.Reconciler, element, ctx.RequestRerender);
    public void Update(
        Microsoft.UI.Reactor.Core.V1Protocol.UpdateContext ctx,
        VariableSizedWrapGridElement oldEl, VariableSizedWrapGridElement newEl, Windows.UI.Xaml.Controls.VariableSizedWrapGrid control)
        => _legacy.TryUpdate(ctx.Reconciler, oldEl, newEl, control, ctx.RequestRerender);
    public void Unmount(
        Microsoft.UI.Reactor.Core.V1Protocol.UnmountContext ctx, Windows.UI.Xaml.Controls.VariableSizedWrapGrid control)
        => _legacy.Unmount(ctx.Reconciler, control);
}

/// <summary>V1-protocol bridge for the legacy <see cref="NativeHandler"/>.</summary>
internal sealed class NativeV1Handler
    : Microsoft.UI.Reactor.Core.V1Protocol.IElementHandler<NativeElement, Windows.UI.Xaml.Controls.Border>
{
    private readonly IElementHandler _legacy = new NativeHandler();
    public Windows.UI.Xaml.Controls.Border Mount(
        Microsoft.UI.Reactor.Core.V1Protocol.MountContext ctx, NativeElement element)
        => (Windows.UI.Xaml.Controls.Border)_legacy.Mount(ctx.Reconciler, element, ctx.RequestRerender);
    public void Update(
        Microsoft.UI.Reactor.Core.V1Protocol.UpdateContext ctx,
        NativeElement oldEl, NativeElement newEl, Windows.UI.Xaml.Controls.Border control)
        => _legacy.TryUpdate(ctx.Reconciler, oldEl, newEl, control, ctx.RequestRerender);
    public void Unmount(
        Microsoft.UI.Reactor.Core.V1Protocol.UnmountContext ctx, Windows.UI.Xaml.Controls.Border control)
        => _legacy.Unmount(ctx.Reconciler, control);
}

/// <summary>V1-protocol bridge for the legacy <see cref="EmptyHandler"/>.</summary>
internal sealed class EmptyV1Handler
    : Microsoft.UI.Reactor.Core.V1Protocol.IElementHandler<EmptyElement, Windows.UI.Xaml.Controls.Grid>
{
    private readonly IElementHandler _legacy = new EmptyHandler();
    public Windows.UI.Xaml.Controls.Grid Mount(
        Microsoft.UI.Reactor.Core.V1Protocol.MountContext ctx, EmptyElement element)
        => (Windows.UI.Xaml.Controls.Grid)_legacy.Mount(ctx.Reconciler, element, ctx.RequestRerender);
    public void Update(
        Microsoft.UI.Reactor.Core.V1Protocol.UpdateContext ctx,
        EmptyElement oldEl, EmptyElement newEl, Windows.UI.Xaml.Controls.Grid control)
        => _legacy.TryUpdate(ctx.Reconciler, oldEl, newEl, control, ctx.RequestRerender);
    public void Unmount(
        Microsoft.UI.Reactor.Core.V1Protocol.UnmountContext ctx, Windows.UI.Xaml.Controls.Grid control)
        => _legacy.Unmount(ctx.Reconciler, control);
}

/// <summary>V1-protocol bridge for the legacy <see cref="GroupHandler"/>.</summary>
internal sealed class GroupV1Handler
    : Microsoft.UI.Reactor.Core.V1Protocol.IElementHandler<GroupElement, Windows.UI.Xaml.Controls.Grid>
{
    private readonly IElementHandler _legacy = new GroupHandler();
    public Windows.UI.Xaml.Controls.Grid Mount(
        Microsoft.UI.Reactor.Core.V1Protocol.MountContext ctx, GroupElement element)
        => (Windows.UI.Xaml.Controls.Grid)_legacy.Mount(ctx.Reconciler, element, ctx.RequestRerender);
    public void Update(
        Microsoft.UI.Reactor.Core.V1Protocol.UpdateContext ctx,
        GroupElement oldEl, GroupElement newEl, Windows.UI.Xaml.Controls.Grid control)
        => _legacy.TryUpdate(ctx.Reconciler, oldEl, newEl, control, ctx.RequestRerender);
    public void Unmount(
        Microsoft.UI.Reactor.Core.V1Protocol.UnmountContext ctx, Windows.UI.Xaml.Controls.Grid control)
        => _legacy.Unmount(ctx.Reconciler, control);
}

/// <summary>V1-protocol bridge for the legacy <see cref="VirtualizingListHandler"/>.</summary>
internal sealed class VirtualizingListV1Handler
    : Microsoft.UI.Reactor.Core.V1Protocol.IElementHandler<VirtualizingListElement, ScrollViewer>
{
    private readonly IElementHandler _legacy = new VirtualizingListHandler();

    public ScrollViewer Mount(
        Microsoft.UI.Reactor.Core.V1Protocol.MountContext ctx, VirtualizingListElement element)
        => (ScrollViewer)_legacy.Mount(ctx.Reconciler, element, ctx.RequestRerender);

    public void Update(
        Microsoft.UI.Reactor.Core.V1Protocol.UpdateContext ctx,
        VirtualizingListElement oldEl, VirtualizingListElement newEl, ScrollViewer control)
        => _legacy.TryUpdate(ctx.Reconciler, oldEl, newEl, control, ctx.RequestRerender);

    public void Unmount(
        Microsoft.UI.Reactor.Core.V1Protocol.UnmountContext ctx, ScrollViewer control)
        => _legacy.Unmount(ctx.Reconciler, control);
}
