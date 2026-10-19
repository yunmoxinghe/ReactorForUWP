// Platform compatibility notes: UWP/WinUI 2 API surface reference.
// This file documents APIs that exist in UWP but were previously mistaken as WinUI 3-only.
//
// Verified APIs (all exist in Windows.UI.Xaml since indicated versions):
// - UIElement.XYFocusKeyboardNavigation (Creators Update, 15063+)
// - UIElement.XYFocusUp/Down/Left/Right (Creators Update, 15063+)
// - UIElement.MarginInlineStart/End (Anniversary Update, 14393+)
// - UIElement.PaddingInlineStart/End (Anniversary Update, 14393+)
// - UIElement.AccessKeyDisplayRequested event (Fall Creators Update, 16299+)
// - XYFocusKeyboardNavigationMode enum (Creators Update, 15063+)
//
// Note: IsDragRegion is NOT a UWP property — it's WinUI 3 TitleBar.IsDragRegion only.
// For UWP, title bar customization uses CoreApplicationView.TitleBar or 
// ApplicationViewTitleBar, which have different APIs.

namespace Microsoft.UI.Reactor.Internal;

/// <summary>
/// Placeholder for future platform shims. Currently all required APIs exist in UWP.
/// </summary>
internal static class PlatformShim
{
    // No shims needed — all target APIs are available in Windows.UI.Xaml.
}
