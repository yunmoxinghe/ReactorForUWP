using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.UI.Xaml;

namespace Microsoft.UI.Reactor.Core;

/// <summary>
/// UWP / WinUI 2 bridge for <c>ItemsRepeater.ItemTemplate</c>.
/// </summary>
/// <remarks>
/// <para><b>Why this exists — WinUI 2 vs WinUI 3 source comparison.</b></para>
/// <para>
/// <c>dev/Repeater/ItemsRepeater.cpp::OnItemTemplateChanged</c> differs materially
/// between the two generations:
/// </para>
/// <list type="bullet">
/// <item><description>
/// WinUI 3 (controls/dev/Repeater/ItemsRepeater.cpp:653-689) accepts three shapes:
/// <c>DataTemplate</c>, <c>DataTemplateSelector</c>, and — critically —
/// <c>newValue.try_as&lt;winrt::IElementFactory&gt;()</c>. Any custom
/// <c>Microsoft.UI.Xaml.IElementFactory</c> implementation is therefore legal,
/// which is exactly what Reactor's <see cref="ElementFactory{T}"/> does.
/// </description></item>
/// <item><description>
/// WinUI 2 (dev/Repeater/ItemsRepeater.cpp:643-673) has <b>no such branch</b>.
/// It first does <c>newValue.try_as&lt;winrt::IElementFactoryShim&gt;()</c> — a
/// MUX-internal interface (<c>[MUX_INTERNAL] [webhosthidden]</c>, see
/// dev/Repeater/ItemsRepeater.idl:183-191, GUID
/// 94CD53E1-53E9-5921-B8EC-DDB9396D418E). Failing that, only
/// <c>DataTemplate</c> and <c>DataTemplateSelector</c> are wrapped; anything
/// else throws <c>hresult_invalid_argument(L"ItemTemplate")</c>. That is the
/// managed <c>ArgumentException: 参数错误。 ItemTemplate</c> seen at reconcile.
/// </description></item>
/// </list>
/// <para>
/// The public <c>Microsoft.UI.Xaml.Controls.ElementFactory</c> base class is
/// declared <c>... : Windows.UI.Xaml.DependencyObject, IElementFactoryShim</c>,
/// but the shim (and IElementFactoryOverrides) is not visible to the C# projection
/// (CS0122). A C#-derived factory passes the property setter but fails the
/// native QueryInterface at realize time with 0x80004002 / fail-fast — already
/// measured in this repo (Reactor.uwp/Internal/NativeElementFactory.cs header).
/// The supported mechanism on WinUI 2 is a <b>native</b> implementation of the
/// shim, which is what <c>Reactor.Uwp.Native.dll</c> provides.
/// </para>
/// <para>
/// This class wraps a Reactor <see cref="IElementFactory"/> in that native
/// factory and forwards the two callbacks back into managed code, rebuilding
/// the <b>system</b> <see cref="ElementFactoryGetArgs"/> /
/// <see cref="ElementFactoryRecycleArgs"/> from the borrowed ABI pointers.
/// WinUI 2 hands the shim its own <c>Microsoft.UI.Xaml.Controls.*Args</c>
/// types, while Reactor consumes the <c>Windows.UI.Xaml.*</c> ones — the
/// reconstruction is also what bridges those two type identities.
/// </para>
/// </remarks>
internal static class WinUI2ElementFactoryBridge
{
    // Keeps the native factory (and, through it, the two reverse-P/Invoke
    // delegates) alive exactly as long as the template object held by the
    // ItemsRepeater's ItemTemplate DP. Also lets the update path recover the
    // original managed factory when it reads ItemTemplate back.
    private static readonly ConditionalWeakTable<object, NativeFactory> s_byTemplate = new();

    /// <summary>
    /// Produce the value to assign to <c>ItemsRepeater.ItemTemplate</c>.
    /// Falls back to the managed factory when the native bridge is unavailable
    /// (that shape is legal on WinUI 3, so the library stays usable there).
    /// </summary>
    internal static object Wrap(IElementFactory factory)
    {
        try
        {
            var native = new NativeFactory(factory);
            if (native.ItemTemplate is not { } template)
                return factory;

            s_byTemplate.Add(template, native);
            return template;
        }
        catch (Exception)
        {
            // DLL not deployed / wrong architecture / load failure. Keep the old
            // behaviour rather than breaking every virtualization site.
            return factory;
        }
    }

    /// <summary>Recover the managed factory from a value read back from ItemTemplate.</summary>
    internal static IElementFactory? Unwrap(object? template)
    {
        if (template is null) return null;
        if (s_byTemplate.TryGetValue(template, out var native))
            return native.Inner;
        // WinUI 3 path (or the fallback above): the template IS the factory.
        return template as IElementFactory;
    }

    private sealed partial class NativeFactory
    {
        private readonly IntPtr _factory;
        // Reverse-P/Invoke delegates must stay rooted for the lifetime of the COM object.
        private readonly GetElementFn _get;
        private readonly RecycleElementFn _recycle;

        internal IElementFactory Inner { get; }

        /// <summary>The object to assign to ItemTemplate (a CCW view of the native factory).</summary>
        internal object? ItemTemplate { get; }

        internal NativeFactory(IElementFactory inner)
        {
            Inner = inner;
            _get = OnGetElement;
            _recycle = OnRecycleElement;

            var hr = NativeMethods.Create(
                IntPtr.Zero,
                Marshal.GetFunctionPointerForDelegate(_get),
                Marshal.GetFunctionPointerForDelegate(_recycle),
                null,
                out _factory);
            if (hr < 0 || _factory == IntPtr.Zero)
                Marshal.ThrowExceptionForHR(hr);

            ItemTemplate = WinRT.MarshalInspectable<object>.FromAbi(_factory);
        }

        ~NativeFactory()
        {
            // RNAF_Create handed out one owning reference; XAML holds its own
            // while the template is alive. Release ours once the key is collected.
            if (_factory == IntPtr.Zero) return;
            try { NativeMethods.Release(_factory); } catch { /* module unloaded */ }
        }

        private IntPtr OnGetElement(IntPtr ctx, IntPtr data, IntPtr parent)
        {
            IntPtr result = IntPtr.Zero;
            try
            {
                var args = new ElementFactoryGetArgs
                {
                    Data = Borrow(data),
                    Parent = Borrow(parent) as UIElement,
                };
                var element = Inner.GetElement(args);
                if (element is null) return IntPtr.Zero;

                // The callback must return an OWNING reference. ThisPtr is the
                // managed wrapper's default interface, so the native side QIs it
                // for IUIElement before handing it to XAML (see factory.cpp).
                result = ((WinRT.IWinRTObject)element).NativeObject.ThisPtr;
                Marshal.AddRef(result);
                return result;
            }
            catch
            {
                // An exception escaping a reverse P/Invoke on the XAML realize
                // path FailFasts the process with no managed stack. Swallow it.
                if (result != IntPtr.Zero)
                {
                    try { Marshal.Release(result); } catch { /* already lost */ }
                }
                return IntPtr.Zero;
            }
        }

        private void OnRecycleElement(IntPtr ctx, IntPtr element, IntPtr parent)
        {
            try
            {
                var args = new ElementFactoryRecycleArgs
                {
                    Element = Borrow(element) as UIElement,
                    Parent = Borrow(parent) as UIElement,
                };
                Inner.RecycleElement(args);
            }
            catch
            {
                // Same rule as OnGetElement: never let an exception cross the ABI.
            }
        }

        /// <summary>
        /// Borrow an ABI pointer without stealing a reference. FromAbi takes
        /// ownership of one, so AddRef first to pair it.
        /// </summary>
        private static object? Borrow(IntPtr abi)
        {
            if (abi == IntPtr.Zero) return null;
            try
            {
                Marshal.AddRef(abi);
                return WinRT.MarshalInspectable<object>.FromAbi(abi);
            }
            catch { return null; }
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate IntPtr GetElementFn(IntPtr ctx, IntPtr data, IntPtr parent);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void RecycleElementFn(IntPtr ctx, IntPtr element, IntPtr parent);

        private static class NativeMethods
        {
            private const string Dll = "Reactor.Uwp.Native.dll";

            [DllImport(Dll, EntryPoint = "RNAF_Create", CallingConvention = CallingConvention.StdCall)]
            internal static extern int Create(
                IntPtr ctx,
                IntPtr getFn,
                IntPtr recycleFn,
                [MarshalAs(UnmanagedType.LPWStr)] string? logPath,
                out IntPtr factory);

            [DllImport(Dll, EntryPoint = "RNAF_Release", CallingConvention = CallingConvention.StdCall)]
            internal static extern void Release(IntPtr factory);
        }
    }
}
