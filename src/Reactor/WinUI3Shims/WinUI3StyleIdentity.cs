// Self-contained WinUI 3 -> UWP type-identity table.
//
// WinUI 3 declares the whole control set as native WinRT runtimeclasses in
// `Microsoft.UI.Xaml.Controls`. On UWP the classic controls only exist as
// `Windows.UI.Xaml.Controls.*`; WinUI 2 never re-declared them under the
// Microsoft.UI namespace. The thin wrappers that remain in WinUI3Shims are
// pure CLR handles with no winmd registration and therefore no native
// CClassInfo*, while native XAML validates `Style.TargetType`
// (framework.cpp ValidateTargetType / Style.cpp IsAssignableFrom) against
// that native class info.
//
// The primary fix is compile time and lives in
// build/Reactor.TypeAliases.targets: global using aliases bind each ported
// WinUI 3 simple name DIRECTLY to the UWP platform type. The library also
// realizes only the real platform controls (no CLR mirror subclasses in the
// visual tree), so typeof(GridViewItem) is already native and the style is
// valid with no rewrite at all.
//
// This class is the runtime backstop only: a host that compiles its own ported
// files without the alias layer, or a style built against a fully qualified
// wrapper type, can still land here and gets normalized to the platform target.
// `style.TargetType` intentionally cannot be used as the detection signal on
// its own: when it names a CLR-only wrapper the WinRT projection throws a
// NullReferenceException while marshalling the TypeName back. A successful read
// proving the target is already the platform type is enough to leave the style
// untouched; a failed read means a wrapper is involved and a rebuild is needed.
using System;
using System.Collections.Generic;
using Windows.UI.Xaml;

namespace Microsoft.UI.Reactor.Compat;

internal static class WinUI3StyleIdentity
{
    /// <summary>Platform counterpart of the WinUI 3 GridViewItem mirror.</summary>
    public static readonly Type GridViewItem =
        typeof(global::Windows.UI.Xaml.Controls.GridViewItem);

    /// <summary>Platform counterpart of the WinUI 3 ListViewItem mirror.</summary>
    public static readonly Type ListViewItem =
        typeof(global::Windows.UI.Xaml.Controls.ListViewItem);

    /// <summary>Platform counterpart of the WinUI 3 ComboBoxItem mirror.</summary>
    public static readonly Type ComboBoxItem =
        typeof(global::Windows.UI.Xaml.Controls.ComboBoxItem);

    /// <summary>Platform counterpart of the WinUI 3 FlipViewItem mirror.</summary>
    public static readonly Type FlipViewItem =
        typeof(global::Windows.UI.Xaml.Controls.FlipViewItem);

    /// <summary>Platform counterpart of the WinUI 3 ListBoxItem mirror.</summary>
    public static readonly Type ListBoxItem =
        typeof(global::Windows.UI.Xaml.Controls.ListBoxItem);

    /// <summary>
    /// The WinUI 3 -> UWP API comparison table for the thin WRAPPER types that
    /// still exist in WinUI3Shims. GridView, GridViewItem, TextBox, TextBlock and
    /// ItemsWrapGrid are absent on purpose: they have real UWP platform types and
    /// are aliased to them at compile time, so no CLR mirror control remains
    /// anywhere in the library.
    /// </summary>
    private static readonly Dictionary<Type, Type> PlatformCounterparts = new()
    {
        // Sealed platform controls (handles in the compat layer). These are not
        // UIElements, but a Style built with a fully qualified wrapper type can
        // still arrive here from a host without the alias layer.
        [typeof(global::Microsoft.UI.Xaml.Controls.Border)] =
            typeof(global::Windows.UI.Xaml.Controls.Border),
        [typeof(global::Microsoft.UI.Xaml.Controls.SymbolIcon)] =
            typeof(global::Windows.UI.Xaml.Controls.SymbolIcon),
        [typeof(global::Microsoft.UI.Xaml.Controls.AutoSuggestBox)] =
            typeof(global::Windows.UI.Xaml.Controls.AutoSuggestBox),
    };

    private const int MaxBasedOnDepth = 8;

    /// <summary>Resolves a compat mirror type to its UWP platform counterpart.</summary>
    public static Type Resolve(Type source) =>
        PlatformCounterparts.TryGetValue(source, out var platform) ? platform : source;

    /// <summary>
    /// Returns the platform container type that <paramref name="control"/>
    /// realizes for its items, or <c>null</c> for a non-ItemsControl.
    /// </summary>
    public static Type? ContainerTypeFor(object control) => control switch
    {
        global::Windows.UI.Xaml.Controls.GridView => GridViewItem,
        global::Windows.UI.Xaml.Controls.ListView => ListViewItem,
        global::Windows.UI.Xaml.Controls.ComboBox => ComboBoxItem,
        global::Windows.UI.Xaml.Controls.FlipView => FlipViewItem,
        global::Windows.UI.Xaml.Controls.ListBox => ListBoxItem,
        _ => null,
    };

    /// <summary>
    /// Rebuilds <paramref name="source"/> against <paramref name="platformTarget"/>.
    /// Setters are copied because a Setter cannot belong to two
    /// SetterBaseCollections; BasedOn is rebuilt recursively so a chain rooted
    /// at a WinUI 3 mirror type cannot re-introduce the invalid target type.
    /// </summary>
    public static Style Normalize(Style source, Type platformTarget, int depth = 0)
    {
        var normalized = new Style(platformTarget);
        foreach (SetterBase entry in source.Setters)
        {
            if (entry is Setter setter)
                normalized.Setters.Add(new Setter(setter.Property, setter.Value));
        }

        if (source.BasedOn is not null && depth < MaxBasedOnDepth)
            normalized.BasedOn = Normalize(source.BasedOn, platformTarget, depth + 1);

        return normalized;
    }

    /// <summary>
    /// Leaves an already-valid style untouched and only rebuilds one whose
    /// TargetType is a WinUI 3 mirror (or otherwise not the platform target).
    /// Reading TargetType on a CLR-only mirror throws in the projection; that
    /// failure is itself the signal that a rebuild is required.
    /// </summary>
    public static Style NormalizeIfNeeded(Style source, Type platformTarget)
    {
        try
        {
            var target = source.TargetType;
            if (target is not null && Resolve(target) == platformTarget)
                return source;
        }
        catch (Exception)
        {
            // CLR-only mirror: the projection cannot marshal the TypeName back.
            // Fall through to the rebuild.
        }

        return Normalize(source, platformTarget);
    }

    /// <summary>
    /// Normalizes an ItemContainerStyle for the container type that the given
    /// control actually realizes. This is the single entry point every library
    /// write path uses, so no ItemsControl is left out of the comparison table.
    /// </summary>
    public static Style ForControl(object control, Style style)
    {
        var target = ContainerTypeFor(control);
        return target is null ? style : WithPlatformBase(NormalizeIfNeeded(style, target), target);
    }

    /// <summary>
    /// UWP 适配：把 WinUI 2 的隐式容器样式基线挂回 <c>BasedOn</c>。
    /// <para>
    /// Gallery 的卡片网格给 <c>ItemContainerStyle</c> 赋了一个无 BasedOn 的
    /// <c>new Style(typeof(GridViewItem))</c>（只写 Padding/Margin）。WinUI 3 下
    /// 该控件的默认模板本身就是新式的透明 + 4px 圆角，所以覆盖后仍然好看；UWP
    /// 下同一个显式 Style 会把 WinUI 2 提供的隐式样式（<c>GridViewItem_themeresources.xaml</c>
    /// 里的 <c>DefaultGridViewItemStyle</c>：ListViewItemPresenter + SubtleFill
    /// hover + WinUI 3 语义画刷）一并踢掉，回落到 Windows.UI.Xaml.dll 的老式
    /// 磁贴模板（灰边框、直角、选中矩形）——这就是"主页卡片是 WinUI 3 根本没有
    /// 的 UWP 样式"的来源，不是示例代码或资源键接错。
    /// </para>
    /// <para>
    /// 资源不存在或 BasedOn 已被应用显式指定时一律原样返回，避免改变行为。
    /// </para>
    /// </summary>
    private static Style WithPlatformBase(Style style, Type target)
    {
        string? key =
            target == GridViewItem  ? "DefaultGridViewItemStyle" :
            target == ListViewItem  ? "DefaultListViewItemStyle" :
            target == ComboBoxItem  ? "DefaultComboBoxItemStyle" :
            target == FlipViewItem  ? "DefaultFlipViewItemStyle" :
            target == ListBoxItem   ? "DefaultListBoxItemStyle" :
            null;
        if (key is null) return style;

        try
        {
            // 应用显式给了 BasedOn 就尊重它，不擅自改继承链。
            if (style.BasedOn is not null) return style;

            var resources = Application.Current?.Resources;
            if (resources is null
                || !resources.TryGetValue(key, out var found)
                || found is not Style baseStyle)
                return style;

            // Setter 不能同时属于两个 Style，所以重建一份再挂 BasedOn。
            var withBase = Normalize(style, target);
            withBase.BasedOn = baseStyle;
            return withBase;
        }
        catch (Exception)
        {
            // 资源/投影异常不能让容器样式失效；退回未加基线的版本。
            return style;
        }
    }

    /// <summary>Normalizes an ItemsControl container style targeting GridViewItem.</summary>
    public static Style ForGridViewItem(Style source) => NormalizeIfNeeded(source, GridViewItem);

    /// <summary>Normalizes an ItemsControl container style targeting ListViewItem.</summary>
    public static Style ForListViewItem(Style source) => NormalizeIfNeeded(source, ListViewItem);
}
