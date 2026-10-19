// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   文件：src/Reactor/Core/UiSettingsCapabilities.cs
//   许可：MIT — Copyright (c) Microsoft Corporation.
// 本文件与官方**逻辑**逐字节一致（零平台依赖：只用 Windows.Foundation.Metadata.ApiInformation，
// UWP 与 WinUI 3 同名同族）。三处非逻辑调整（`port_diff.sh` 会逐行核这几条）：
//   1) 补 MIT 溯源 banner；
//   2) 异常注释末尾官方引用的是 ReactorHost.InitChartingState——那是官方仓库里的
//      成员，本框架没有，改为不指向具体成员的通用表述（纯注释，无行为差异）；
//   3) 注释里那两个 SDK 号按本项目的口径改了：官方写 10.0.22621 / 最低 10.0.17763，
//      我们编译用 10.0.26100 / 最低 10.0.19041（见 README「跑起来」的环境行）。
//      这一段只是把"哪些 API 在当前投影里可见"的原因说清楚，代码本身没跟着动。
// 订阅方：Core/RenderContext.Environment.cs 的 UseReducedMotion()（先落地了这个探针，
// 之后才有第一个真订 AnimationsEnabledChanged 的地方）。
// TransitionEngine 只按需读 UISettings.AnimationsEnabled、不订事件，走的是另一条口径。
// ============================================================

namespace Microsoft.UI.Reactor.Core;

/// <summary>
/// Runtime capability probes for <c>Windows.UI.ViewManagement.UISettings</c>.
/// </summary>
/// <remarks>
/// Reactor compiles against the <c>10.0.26100</c> Windows SDK projection but declares
/// <c>TargetPlatformMinVersion 10.0.19041.0</c>, so the projection exposes members that
/// are not present on every supported OS. Members added after 17763 must be probed
/// before use — the projected call compiles, then fails its <c>QueryInterface</c> at
/// runtime on an older build.
/// </remarks>
internal static class UiSettingsCapabilities
{
    private static readonly bool s_hasAnimationsEnabledChanged = ProbeAnimationsEnabledChanged();

    /// <summary>
    /// True when this OS exposes <c>UISettings.AnimationsEnabledChanged</c>, which was
    /// added in Windows 10 version 2004 (build 19041).
    /// </summary>
    /// <remarks>
    /// The <c>SupportedOSPlatformGuard</c> annotation lets the platform-compatibility
    /// analyzer (CA1416) treat a check of this property as a version guard, so call sites
    /// need no suppression. The promise holds because <c>ApiInformation.IsEventPresent</c>
    /// is strictly narrower than a build-number comparison: it reports what the running OS
    /// actually projects.
    /// </remarks>
    [global::System.Runtime.Versioning.SupportedOSPlatformGuard("windows10.0.19041.0")]
    internal static bool HasAnimationsEnabledChanged => s_hasAnimationsEnabledChanged;

    private static bool ProbeAnimationsEnabledChanged()
    {
        try
        {
            return global::Windows.Foundation.Metadata.ApiInformation.IsEventPresent(
                "Windows.UI.ViewManagement.UISettings",
                "AnimationsEnabledChanged");
        }
        catch (global::System.Exception)
        {
            // A capability probe has one safe answer when it cannot determine the truth:
            // "absent". Callers then take the ColorValuesChanged-only path, which is what
            // they did before this probe existed.
            //
            // Deliberately broad, and explicit rather than a bare catch so that breadth is
            // stated in the code. Measured: this call does not throw in the headless xUnit
            // host — IsEventPresent returns true there — so the conditions that would throw
            // are not ones this repo can enumerate or test, and an incomplete list fails in
            // the worst available direction. The probe runs from a static field initializer,
            // so an escaping exception surfaces as a TypeInitializationException at whatever
            // unrelated site first touches this type. Broad for the same reason a host's
            // one-time initialization would be: the probe has no caller context to report to.
            return false;
        }
    }
}
