using System;

namespace WinUIGalleryReactor;

/// <summary>
/// Owns the <c>reactor-gallery-uwp://</c> scheme registration.
/// </summary>
/// <remarks>
/// <para><b>UWP 移植说明。</b>官方版本有两套 flavor：packaged（MSIX）在
/// <c>Package.appxmanifest</c> 里声明 <c>windows.protocol</c> 扩展，由 Windows
/// 在安装时注册、卸载时注销；unpackaged 没有清单，只能靠
/// <c>ActivationRegistrationManager</c> 在 HKCU 下自己注册。</para>
///
/// <para>UWP 只有打包一种形态——没有清单就没有包身份、也就没有协议激活这套
/// 机制。所以本移植等价于官方版本的 <b>packaged flavor</b>：协议由
/// <c>Package.appxmanifest</c> 声明，平台负责激活，应用运行时既不注册也不
/// 注销。</para>
///
/// <para>因此这里所有 API 都退化为"恒定状态"，语义与官方 packaged 分支
/// <b>逐一对应</b>（官方代码里 <c>IsPackaged</c> 为真时走的就是这几条分支）：
/// <list type="bullet">
/// <item><see cref="IsPackaged"/> / <see cref="IsManagedByPackage"/> 恒为
/// <c>true</c>；</item>
/// <item><see cref="IsRegistered"/> 恒为 <c>true</c>（协议由包清单托管）；</item>
/// <item><see cref="EnsureRegistered"/> / <see cref="Register"/> 恒为
/// <c>true</c>（无需注册，注册了也无济于事）；</item>
/// <item><see cref="Unregister"/> 恒为 <c>false</c>——应用无法撤销清单声明的
/// 协议，报成功是撒谎。</item>
/// </list></para>
///
/// <para>调用方（<c>Pages/SettingsPage.cs</c> 的 <c>DeepLinkSettingsCard</c>）
/// 正是按 <see cref="IsManagedByPackage"/> 决定要不要显示注册开关的：UWP 下
/// 恒为 <c>true</c>，所以那张卡片不显示任何注册 UI——与官方 packaged 版本
/// 的表现一致。</para>
///
/// <para>官方版本里 Win32 的 <c>GetCurrentPackageFullName</c> 探测
/// （<c>[LibraryImport]</c> + <c>GalleryPackageIdentity</c>）在 UWP 下不再
/// 需要：UWP 进程必然带包身份，那个探测的唯一用途是区分官方的两种 flavor。
/// <c>DeepLink/GalleryPackageIdentity.cs</c> 作为纯逻辑文件保留未改
/// （不再被引用）。</para>
/// </remarks>
public static class GalleryProtocol
{
    /// <summary>协议在系统里显示的名字。</summary>
    public const string DisplayName = "Reactor WinUI 2 Gallery";

    /// <summary>True when this process runs under an MSIX package identity.</summary>
    /// <remarks>
    /// UWP 进程恒为打包形态，所以恒为 <c>true</c>。
    /// </remarks>
    public static bool IsPackaged => true;

    /// <summary>
    /// True when the scheme is managed by the OS on the app's behalf (MSIX), meaning
    /// the app must neither register nor unregister it itself.
    /// </summary>
    public static bool IsManagedByPackage => IsPackaged;

    /// <summary>
    /// True when <c>reactor-gallery-uwp://</c> is currently handled by this app.
    /// </summary>
    /// <remarks>
    /// 恒为 <c>true</c>：协议在 <c>Package.appxmanifest</c> 里声明，由 Windows
    /// 在安装时接管。
    /// </remarks>
    public static bool IsRegistered => IsPackaged;

    /// <summary>
    /// Called once at startup. Registers the scheme for the current user unless the
    /// package already owns it.
    /// </summary>
    /// <remarks>
    /// UWP 下无需任何运行时注册动作，恒返回 <c>true</c>。
    /// </remarks>
    public static bool EnsureRegistered() => IsPackaged || Register();

    /// <summary>
    /// Write the current-user registration. No-op when packaged.
    /// </summary>
    /// <returns>
    /// Whether the scheme is registered to this app afterwards. See
    /// <see cref="Unregister"/> for the shared contract.
    /// </returns>
    public static bool Register()
    {
        // UWP：协议由包清单声明，运行时无可注册之物——恒为"已注册"。
        return true;
    }

    /// <summary>Remove the current-user registration. No-op when packaged.</summary>
    /// <returns>
    /// Whether the registration state the caller asked for holds afterwards — <b>not</b>
    /// "did a registry write happen". So both methods return <c>true</c> only when the
    /// scheme ends up in the requested state: <see cref="Register"/> returns <c>true</c>
    /// when packaged (the package already registered it), and this returns <c>false</c>
    /// when packaged, because an app cannot revoke a manifest-declared protocol and the
    /// scheme is still handled. Reporting success there would be a lie. Callers that only
    /// need the current state should read <see cref="IsRegistered"/> instead, which is
    /// what the Settings toggle does.
    /// </returns>
    public static bool Unregister()
    {
        // UWP：撤销不了清单声明的协议——协议仍在处理中，报成功是撒谎。
        return false;
    }
}
