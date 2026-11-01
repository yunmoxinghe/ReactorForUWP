using System;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Reactor.Uwp.Hosting;
using ReactorApplication = Reactor.Uwp.Hosting.ReactorApplication;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using MuxControls = Microsoft.UI.Xaml.Controls;
// 本库自 2026-10-19 起 `IconElement` 这个名字有两位主人：官方对齐来的
// `Microsoft.UI.Reactor.Core.IconElement`（载荷是 IconData 的独立图标元素）与
// 平台基类 `Windows.UI.Xaml.Controls.IconElement`。两个命名空间在本文件里同时在作用域内，
// 裸写 `IconElement` 就是 CS0104。官方那侧靠 `WinUI.` 限定（它的平台命名空间是
// Microsoft.UI.Xaml.Controls），我们这边的平台命名空间是 Windows.UI.Xaml.Controls，
// 别名沿用本仓既有写法 `WuControls`（见 Elements/ElementSetExtensions.cs）。
using WuControls = Windows.UI.Xaml.Controls;

namespace Reactor.Uwp.Internal;

/// <summary>
/// 图标元素的物化（<c>IconSource</c> 版）：<c>FontIcon</c> / <c>BitmapIcon</c> /
/// <c>SymbolIcon</c> / <c>ImageIcon</c> → <c>FontIconSource</c> /
/// <c>BitmapIconSource</c> / <c>SymbolIconSource</c> / <c>ImageIconSource</c>。
/// </summary>
/// <remarks>
/// <para>
/// 与 <see cref="IconElements"/> 是<b>同一个图标元素的两种落点</b>，区别只在宿主
/// 槽位的类型：官方 <c>TabViewItem.IconSource</c> 与 <c>SwipeItem.IconSource</c> 收
/// <c>IconSource</c>，<c>AppBarButton.Icon</c> 与 <c>MenuFlyoutItem.Icon</c> 收
/// <c>IconElement</c>。这里只管"数据 → 数据"那一次翻译。
/// </para>
/// <para>
/// <b>这里一律新建实例，不做 <c>IconElements</c> 之外的就地复用。</b>调用方（滑动命令
/// 组）本来就是整组重建的：组里每一项都是本轮新建的，复用一个旧 <c>IconSource</c>
/// 反而会让"这一项是不是变了"变成按引用判断（必然每次都变）。
/// 需要就地复用的是 <c>TabViewItem</c> 那类"长期挂着的槽位"——那里有自己的
/// <c>ApplyIconSource</c>，不走这里。
/// </para>
/// </remarks>
internal static class IconSources
{
    /// <summary>把图标元素翻成真的 <c>IconSource</c>；不认识的返回 <c>null</c> 并留痕。</summary>
    public static MuxControls.IconSource? From(Element element)
    {
        switch (element)
        {
            // 独立图标（官方 Icon(FontIcon(glyph)) 那条路）：载荷在 Data 上，
            // 槽位要的是 IconSource —— 同样按数据翻，不碰上面那四条具体记录。
            case Microsoft.UI.Reactor.Core.IconElement standalone:
                // 这里写全名：本文件住在 Reactor.Uwp.Internal，`Core.` 前缀不像官方
                // （它的 Dsl 就住在 Microsoft.UI.Reactor 里）能靠命名空间嵌套解到。
                return IconResolver.ResolveIconSource(standalone.Data);

            case FontIconElement font:
                return new MuxControls.FontIconSource { Glyph = font.Glyph };

            case BitmapIconElement bitmap:
                // URI 非法时是<b>静默失败</b>（见 PackUri）：这里给 null，
                // 宿主那个槽位就是没有图标，不抛。
                return PackUri.TryCreate(bitmap.UriSource) is { } uri
                    ? new MuxControls.BitmapIconSource
                    {
                        UriSource = uri,
                        ShowAsMonochrome = bitmap.ShowAsMonochrome,
                    }
                    : null;

            case SymbolIconElement symbol:
                return new MuxControls.SymbolIconSource { Symbol = symbol.Symbol };

            case ImageIconElement image:
                // ImageIcon 内部是 Image（原色 + 缩放），槽位这一侧对应
                // ImageIconSource —— 属性名是 ImageSource，不是 Source。
                return PackUri.TryCreate(image.UriSource) is { } imageUri
                    ? new MuxControls.ImageIconSource { ImageSource = new BitmapImage(imageUri) }
                    : null;

            default:
                ReactorApplication.Trace(
                    $"[reactor] 图标只收 IconElement(IconData) / FontIcon / BitmapIcon / " +
                    $"SymbolIcon / ImageIcon，收到 {element.GetType().Name}，已忽略");
                return null;
        }
    }
}

/// <summary>
/// 图标元素的物化：<c>FontIcon</c> / <c>BitmapIcon</c> / <c>SymbolIcon</c> /
/// <c>ImageIcon</c> → 真的 <c>IconElement</c>。
/// </summary>
/// <remarks>
/// <b>为什么单独一份。</b>菜单项（<c>MenuFlyoutItem.Icon</c>）与命令条按钮
/// （<c>AppBarButton.Icon</c>）收的都是 <c>IconElement</c>，规矩一模一样；
/// 之前这份逻辑写在 <c>MenuFlyouts</c> 里，命令条要用它就得去依赖"菜单"那个类，
/// 于是"图标怎么造"这件与菜单毫不相干的事被绑在了菜单上。这里把共用部分提出来，
/// 两边各自调它。
/// <para>
/// <b>与 <c>IconSource</c> 的区别别混。</b><c>InfoBadge.Icon</c> 收的是
/// <c>IconSource</c>（<c>FontIconSource</c> 那一族），不是这里的平台 <c>IconElement</c>。
/// 官方两类槽位并存：<c>IconElement</c> 是能站进可视树的控件，
/// <c>IconSource</c> 是"图标的数据描述"，由宿主按需物化。
/// </para>
/// <para>
/// <b>本文件里"IconElement"这两个字有两个主人。</b>裸写 <c>IconElement</c> 现在会
/// CS0104：<c>Windows.UI.Xaml.Controls.IconElement</c>（平台控件基类，本类的返回值）与
/// <c>Microsoft.UI.Reactor.Core.IconElement</c>（官方对齐来的独立图标<b>元素记录</b>，
/// 载荷是 <c>IconData</c>）。平台那一侧一律写 <c>WuControls.IconElement</c>，
/// 记录那一侧写全名——与官方把平台那一侧写成 <c>WinUI.IconElement</c> 是同一招，
/// 只是我们的平台命名空间是 <c>Windows.UI.Xaml.*</c>。
/// </para>
/// </remarks>
internal static class IconElements
{
    /// <summary>把图标元素翻成真的平台 <c>IconElement</c>；不认识的返回 <c>null</c> 并留痕。</summary>
    public static WuControls.IconElement? From(Element element)
    {
        switch (element)
        {
            // 独立图标走数据那一条路：载荷是 IconData，控件由 IconResolver 按族选。
            case Microsoft.UI.Reactor.Core.IconElement standalone:
                return IconResolver.ResolveIcon(standalone.Data);

            case FontIconElement font:
                return FromFont(font);

            case BitmapIconElement bitmap:
                // URI 非法时是<b>静默失败</b>（见 PackUri）：这里给 null，
                // 宿主那个槽位就是没有图标，不抛。
                return PackUri.TryCreate(bitmap.UriSource) is { } uri
                    ? new BitmapIcon { UriSource = uri, ShowAsMonochrome = bitmap.ShowAsMonochrome }
                    : null;

            case SymbolIconElement symbol:
                return new SymbolIcon { Symbol = symbol.Symbol };

            case ImageIconElement image:
                // WinUI 2 的 ImageIcon：内部是 Image，原色 + 按尺寸缩放
                // （与 UWP 原生的 BitmapIcon 是两个控件，别互相顶替）。
                return PackUri.TryCreate(image.UriSource) is { } imageUri
                    ? new MuxControls.ImageIcon { Source = new BitmapImage(imageUri) }
                    : null;

            default:
                ReactorApplication.Trace(
                    $"[reactor] 图标只收 IconElement(IconData) / FontIcon / BitmapIcon / " +
                    $"SymbolIcon / ImageIcon，收到 {element.GetType().Name}，已忽略");
                return null;
        }
    }

    /// <summary>
    /// 两个图标元素的<b>形状</b>是不是同一个（同族、同一个 glyph / Uri / 符号）。
    /// </summary>
    /// <remarks>
    /// 图标是<b>内容槽</b>不是值：工厂每帧 <c>new</c> 一个，按引用比必然每次都"变了"。
    /// 逐帧重建 <c>IconElement</c> 会让宿主重新应用一次图标（观感上就是闪），
    /// 所以宿主那一侧要比形状、形状没变就一个字都不写。
    /// <para>
    /// 只比"决定长什么样"的那几个字段，不比 <c>FontSize</c> 之类——后者在
    /// <see cref="FromFont"/> 里是"给了才写"的可选旋钮，形状相同而字号不同时
    /// 走的是另一条路（换实例），这里不掺和。
    /// </para>
    /// </remarks>
    public static bool SameShape(Element? a, Element? b) => (a, b) switch
    {
        // 独立图标：载荷是 IconData 那一族纯值记录（五个 record 里没有委托、
        // 没有集合），record 的结构相等就是"形状相同"，直接照比。
        (Microsoft.UI.Reactor.Core.IconElement x, Microsoft.UI.Reactor.Core.IconElement y) =>
            Equals(x.Data, y.Data),
        (FontIconElement x, FontIconElement y) => x.Glyph == y.Glyph,
        (BitmapIconElement x, BitmapIconElement y) =>
            x.UriSource == y.UriSource && x.ShowAsMonochrome == y.ShowAsMonochrome,
        (SymbolIconElement x, SymbolIconElement y) => x.Symbol == y.Symbol,
        (ImageIconElement x, ImageIconElement y) => x.UriSource == y.UriSource,
        (null, null) => true,
        _ => false,
    };

    private static WuControls.IconElement FromFont(FontIconElement font)
    {
        var glyph = new FontIcon { Glyph = font.Glyph };

        if (font.FontSize is { } size)
        {
            glyph.FontSize = size;
        }

        if (font.FontFamily is { } family)
        {
            glyph.FontFamily = new FontFamily(family);
        }

        return glyph;
    }
}

/// <summary>
/// 图标<b>数据</b>（<c>IconData</c> 那一族）→ 平台控件 / 平台 <c>IconSource</c> 的翻译，
/// 外加"同族就地改、换族交回重建"那一次判定。
/// </summary>
/// <remarks>
/// <para>
/// 对齐官方 <c>src/Reactor/Core/V1Protocol/IconResolver.cs</c>
/// （<c>ResolveIcon</c> 51、<c>ResolveIconString</c> 73、<c>ResolveIconSource(IconData)</c> 107、
/// <c>CreateFontIcon</c> 133、<c>CreatePathIcon</c> 154）与
/// <c>src/Reactor/Core/Element.Icon.cs</c> 的 <c>PatchIcon</c> 29。
/// 官方那两半由 <c>[WrapPolymorphic]</c> 源生成器粘在一起，我们没有那台生成器：
/// 这里手写，物化给 <see cref="IconElements"/> / <see cref="IconSources"/> 与
/// <see cref="IconElementHandler"/> 三方共用（同一个出处，不再各写一份判据）。
/// </para>
/// <para>
/// <b>三处平台差异，逐条写明，不假装一样：</b>
/// （还有过<b>第四处</b>：空符号名官方给 <c>SymbolIcon(Placeholder)</c>、我们给 <c>null</c>
/// 因而抛成"构建失败"块。那半截在 <see cref="ResolveIcon"/> 的 Symbol 臂按官方 <c>:57</c>
/// 补齐了，不再是差异。）
/// ①<b>符号字体兜底</b>——官方兜两支 <c>"Segoe Fluent Icons, Segoe MDL2 Assets"</c>
/// （<c>IconResolver.cs:19</c>，注释说明 Fluent 随 Win11、MDL2 那支兜 Win10），我们只兜
/// <c>Segoe MDL2 Assets</c> 一支。理由要说清：<c>SymbolThemeFontFamily</c> 这个键在
/// WinUI 2（UWP）里的<b>值</b>本机没有可读的权威定义（<c>tools/winui2-ref</c> 只有四处
/// <c>{ThemeResource SymbolThemeFontFamily}</c> 的用法、没有定义处），先前写在这里那句
/// "UWP 上它就是 Segoe MDL2 Assets"<b>没有取证</b>，本批改成明写未知；选单支 MDL2 是因为它
/// 是 UWP 时代一定存在的符号字体，而复合族名在 UWP 的 <c>new FontFamily(string)</c> 里到底
/// 按不按 fallback 列表解析，<b>本机拿不到运行期证据</b> ⇒ 这条差异留给真机（缺字还是画得出，一眼可判）。
/// <c>TryGetValue</c> 而不是索引器：<c>ResourceDictionary</c> 实现了
/// <c>IDictionary</c>，索引器在缺键时是<b>抛</b>不是给 null，那样兜底那行永远跑不到（官方同注）。
/// ②<b>路径图标</b>——官方用 <c>XamlReader.Load("&lt;Geometry …&gt;")</c> 把字符串变成 Geometry；
/// UWP 既没有 <c>Geometry.Parse</c>（编译器 CS0117，静态成员现读 <c>Windows.winmd</c> 已确认），
/// 也不能拿抽象的 <c>Geometry</c> 当 Load 的根元素，所以这里改为<b>装一只 <c>Path</c> 读它的
/// <c>Data</c></b>——机制不同、语义相同，逐条理由见 <see cref="ParsePathGeometry"/>。
/// 两条都不对坏输入做兜底：解析失败就抛，
/// 由协调器那一层按既有政策降级成可见的"构建失败"占位块 + 日志（见 <c>Reconciler.BuildCore</c>）。
/// ③<b>ImageIcon</b>——UWP 侧 <c>Microsoft.UI.Xaml.Controls.ImageIcon.Source</c> 的声明类型是
/// <c>Windows.UI.Xaml.Media.ImageSource</c>，塞 <c>BitmapImage</c> 是向上转，不需要换类型。
/// </para>
/// <para>
/// <b><c>Enum.TryParse</c> 那个坑与官方一致，不在这里私自改判。</b>纯数字串（<c>"57623"</c>）
/// 会被 <c>TryParse</c> 接住并当成枚举值，于是可能落成一个未定义的 <c>Symbol</c>。
/// 官方 <c>ResolveIconString</c>（<c>:73</c>）同样如此。要"顺手加个 <c>IsDefined</c>"就会让
/// 同一个字符串在两边渲染不同——那笔账算我们的，不算官方的，所以这里不动。
/// （官方另有一条 <c>ParseSymbol</c>（<c>:166</c>）返回 <c>Symbol.Placeholder</c>，
/// 但现读 <c>src/</c> 全仓<b>零调用方</b>，它不在这条路上，别把它当行为依据。）
/// </para>
/// <para>
/// <b>两边的 <c>Symbol</c> 表逐名逐值相同</b>——本批取证推翻了先前写在这里那句
/// "官方 <c>Symbol</c> 表比 UWP 大"：<c>ilspycmd -t Windows.UI.Xaml.Controls.Symbol</c>
/// （UnionMetadata 10.0.26100）与 <c>ilspycmd -t Microsoft.UI.Xaml.Controls.Symbol</c>
/// （本机 WinAppSDK 1.8 的 <c>Microsoft.WinUI.dll</c>）各 <b>197</b> 条，
/// <c>name = value</c> 逐行 diff <b>零差异</b> ⇒ 官方写得出的 <c>Symbol.</c> 名在 UWP
/// 全都解析得出来。那条字形兜底按官方自己的注释是给<b>裸字形串</b>用的
/// （<c>"Handles both Symbol enum names ("Home","Edit") and raw Segoe Fluent glyphs"</c>，
/// <c>:69-72</c>），不是给"官方独有符号名"用的。<b>观感差仍然存在，但成因不是名字表</b>：
/// 同一个码位在 WinUI 3 由 Segoe Fluent Icons 画、在 UWP 由 MDL2 画，名与值都对得上、
/// 形状不一定一样——这条同样只能真机判。
/// </para>
/// </remarks>
internal static class IconResolver
{
    /// <summary>
    /// <c>SymbolThemeFontFamily</c> 取不到时的兜底族名。<b>刻意只兜一支</b>（官方兜
    /// <c>"Segoe Fluent Icons, Segoe MDL2 Assets"</c> 两支）：MDL2 是 UWP 时代一定存在的
    /// 符号字体，而复合族名在 UWP 上按不按 fallback 列表解析本机没有运行期证据。
    /// 差异与理由见本类的平台差异段。
    /// </summary>
    internal const string SymbolFontFallback = "Segoe MDL2 Assets";

    /// <summary>兜底族名只造一次：<c>FontFamily</c> 每调用一次就跨一次托管→WinRT 边界。</summary>
    private static readonly FontFamily FallbackSymbolFont = new(SymbolFontFallback);

    /// <summary>符号字体族：先取主题资源 <c>SymbolThemeFontFamily</c>，取不到用兜底。</summary>
    internal static FontFamily ResolveSymbolFontFamily()
    {
        var resources = Application.Current?.Resources;
        if (resources is not null
            && resources.TryGetValue("SymbolThemeFontFamily", out var value)
            && value is FontFamily themeFont)
        {
            return themeFont;
        }

        return FallbackSymbolFont;
    }

    /// <summary>图标数据 → 平台图标控件（能站进可视树、也能塞进 <c>Icon</c> 槽）。</summary>
    internal static WuControls.IconElement? ResolveIcon(Microsoft.UI.Reactor.Core.IconData? data) => data switch
    {
        null => null,
        // 官方在 Symbol 这一臂末尾挂着 `?? new WinUI.SymbolIcon(Symbol.Placeholder)`
        // （IconResolver.cs:57），走的是 `ResolveIconString("") == null` 那条空路：
        // 空符号名渲染成占位符号，而不是"什么都没有"。这一臂以前少了那半截，
        // 于是 Icon(new SymbolIconData("")) 在我们这边抛、被协调器降级成构建失败块，
        // 官方那边给一只菱形占位图标——同一段代码两种观感。本批按官方补齐。
        // 下面的 ResolveIconSource <b>不带</b>这条兜底：官方 :110 那一臂也没有，两边同样一致。
        SymbolIconData sym =>
            ResolveIconString(sym.Symbol) ?? new SymbolIcon { Symbol = WuControls.Symbol.Placeholder },
        FontIconData fi => CreateFontIcon(fi),
        BitmapIconData bi => new BitmapIcon { UriSource = bi.Source, ShowAsMonochrome = bi.ShowAsMonochrome },
        PathIconData pi => CreatePathIcon(pi),
        ImageIconData ii => new MuxControls.ImageIcon { Source = new BitmapImage(ii.Source) },
        _ => null,
    };

    /// <summary>
    /// 符号名（<c>"Home"</c> / <c>"Edit"</c>）或裸字形串（一个符号字体的码点）→ 平台图标控件。
    /// 认得出枚举名就给 <c>SymbolIcon</c>，认不出就当字形给 <c>FontIcon</c>。
    /// </summary>
    internal static WuControls.IconElement? ResolveIconString(string? iconSymbol)
    {
        if (string.IsNullOrEmpty(iconSymbol))
        {
            return null;
        }

        if (Enum.TryParse<WuControls.Symbol>(iconSymbol, ignoreCase: true, out var symbol))
        {
            return new SymbolIcon { Symbol = symbol };
        }

        return new FontIcon
        {
            Glyph = iconSymbol,
            FontFamily = ResolveSymbolFontFamily(),
        };
    }

    /// <summary>图标数据 → 平台 <c>IconSource</c>（<c>TabViewItem.IconSource</c> 那一族槽位）。</summary>
    internal static MuxControls.IconSource? ResolveIconSource(Microsoft.UI.Reactor.Core.IconData? data) => data switch
    {
        null => null,
        SymbolIconData sym => ResolveIconSourceString(sym.Symbol),
        FontIconData fi => CreateFontIconSource(fi),
        BitmapIconData bi => new MuxControls.BitmapIconSource
        {
            UriSource = bi.Source,
            ShowAsMonochrome = bi.ShowAsMonochrome,
        },
        PathIconData pi => CreatePathIconSource(pi),
        // ImageIconSource 的属性名是 ImageSource，不是 Source（与控件那一侧不同名）。
        ImageIconData ii => new MuxControls.ImageIconSource { ImageSource = new BitmapImage(ii.Source) },
        _ => null,
    };

    /// <summary><see cref="ResolveIconString"/> 的 IconSource 对应版，同一套退化规矩。</summary>
    internal static MuxControls.IconSource? ResolveIconSourceString(string? iconSymbol)
    {
        if (string.IsNullOrEmpty(iconSymbol))
        {
            return null;
        }

        if (Enum.TryParse<WuControls.Symbol>(iconSymbol, ignoreCase: true, out var symbol))
        {
            return new MuxControls.SymbolIconSource { Symbol = symbol };
        }

        return new MuxControls.FontIconSource
        {
            Glyph = iconSymbol,
            FontFamily = ResolveSymbolFontFamily(),
        };
    }

    private static FontIcon CreateFontIcon(FontIconData fi)
    {
        var icon = new FontIcon { Glyph = fi.Glyph };
        if (fi.FontFamily is not null)
        {
            icon.FontFamily = new FontFamily(fi.FontFamily);
        }

        if (fi.FontSize.HasValue)
        {
            icon.FontSize = fi.FontSize.Value;
        }

        return icon;
    }

    private static MuxControls.FontIconSource CreateFontIconSource(FontIconData fi)
    {
        var source = new MuxControls.FontIconSource { Glyph = fi.Glyph };
        if (fi.FontFamily is not null)
        {
            source.FontFamily = new FontFamily(fi.FontFamily);
        }

        if (fi.FontSize.HasValue)
        {
            source.FontSize = fi.FontSize.Value;
        }

        return source;
    }

    private static PathIcon CreatePathIcon(PathIconData pi) =>
        new() { Data = ParsePathGeometry(pi.Data) };

    private static MuxControls.PathIconSource CreatePathIconSource(PathIconData pi) =>
        new() { Data = ParsePathGeometry(pi.Data) };

    /// <summary>
    /// 路径字符串（路径迷你语法）→ UWP 的 <see cref="Geometry"/>。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 官方是 <c>XamlReader.Load("&lt;Geometry …&gt;")</c>（<c>IconResolver.cs:154</c> 与
    /// <c>:121</c> 两处同一个手法）。UWP 面上这件事要换机制，两条都是现读出来的：
    /// ① <c>Windows.UI.Xaml.Media.Geometry</c> <b>没有</b> <c>Parse</c>——
    /// <c>ilspycmd -t Windows.UI.Xaml.Media.Geometry …/UnionMetadata/10.0.26100.0/Windows.winmd</c>
    /// 里它的静态成员只有 <c>Empty</c> / <c>StandardFlatteningTolerance</c> / <c>TransformProperty</c>，
    /// 编译器报 CS0117。<b>本仓此前写「<c>Geometry.Parse</c> 本机探针实测可编」是错的</b>，
    /// 那次探针读的不是这个类型；本轮编译器把它当场打回，注释与代码一起改了。
    /// ② UWP 的 <c>Geometry</c> 带 <c>[WebHostHidden]</c>、没有内容属性，
    /// 拿它当 <c>XamlReader.Load</c> 的<b>根元素</b>不是受支持写法；受支持的是把它写在
    /// <c>Path.Data</c> 这个属性上——<c>&lt;Path Data="M0,0L10,10"/&gt;</c> 是标准 UWP markup，
    /// 迷你语法由 XAML 解析器就地认。
    /// </para>
    /// <para>
    /// 于是这里<b>装一只 <c>Path</c>、读它的 <c>Data</c></b>：语义与官方一致（字符串进、Geometry 出），
    /// 机制不同，差异就写在这段注释里，不留成"看起来一样"。
    /// 成本与官方同级（每次一只 XAML 元素），<b>不做缓存</b>：UWP 的 <c>Geometry</c> 没有
    /// <c>Freeze</c>，缓存下来两只图标会共用同一个可变实例，一只改 <c>Transform</c> 就串到另一只。
    /// 与官方同样<b>不兜坏输入</b>：解析不过就抛，由 <c>Reconciler.BuildCore</c> 按既有政策
    /// 降级成可见的"构建失败"占位块 + 日志。
    /// </para>
    /// </remarks>
    private static Geometry ParsePathGeometry(string data)
    {
        const string presentationXmlNs = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

        var escaped = data
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&apos;");

        var xaml = $"<Path xmlns='{presentationXmlNs}' Data='{escaped}'/>";
        return ((Windows.UI.Xaml.Shapes.Path)Windows.UI.Xaml.Markup.XamlReader.Load(xaml)).Data;
    }

    /// <summary>
    /// 同族就地改：<b>控件的运行时分得开就改它，改不开交回 false 让上层重建</b>。
    /// </summary>
    /// <remarks>
    /// 与官方 <c>Element.Icon.cs:29</c> 的 <c>PatchIcon</c> 逐族对齐。
    /// 换族（<c>FontIconData</c> → <c>SymbolIconData</c>）不在这里硬改：那要换控件，
    /// 而换控件不由 <c>Update</c> 负责，由 <c>Reconciler.CanPatch</c> 问
    /// <see cref="IconElementHandler"/> 的 <c>CanReuse</c>（它比的是 <c>Data</c> 的运行类型）。
    /// </remarks>
    internal static bool PatchIcon(
        Microsoft.UI.Reactor.Core.IconData next,
        WuControls.IconElement icon)
    {
        switch (next)
        {
            case SymbolIconData sym when icon is SymbolIcon symbolIcon:
                if (Enum.TryParse<WuControls.Symbol>(sym.Symbol, ignoreCase: true, out var parsed))
                {
                    symbolIcon.Symbol = parsed;
                }

                return true;

            case FontIconData fi when icon is FontIcon fontIcon:
                fontIcon.Glyph = fi.Glyph;
                if (fi.FontFamily is not null)
                {
                    fontIcon.FontFamily = new FontFamily(fi.FontFamily);
                }

                if (fi.FontSize is { } size)
                {
                    fontIcon.FontSize = size;
                }

                return true;

            case BitmapIconData bi when icon is BitmapIcon bitmapIcon:
                bitmapIcon.UriSource = bi.Source;
                bitmapIcon.ShowAsMonochrome = bi.ShowAsMonochrome;
                return true;

            case PathIconData pi when icon is PathIcon pathIcon:
                pathIcon.Data = ParsePathGeometry(pi.Data);
                return true;

            case ImageIconData ii when icon is MuxControls.ImageIcon ImageIcon:
                ImageIcon.Source = new BitmapImage(ii.Source);
                return true;

            default:
                return false;
        }
    }
}

/// <summary>
/// 独立图标元素（<c>Core.IconElement</c>）的挂载与就地更新。
/// </summary>
/// <remarks>
/// <para>
/// 官方那一侧是 <c>[WrapPolymorphic(nameof(ResolveIcon), Reconcile = nameof(PatchIcon))]</c>
/// 发出来的 <c>IDecoratorElementHandler&lt;IconElement&gt;</c>；我们这侧是这条手写 handler，
/// 注册在 <c>ElementHandlerRegistry.RegisterBuiltIns</c> 的图标那两行旁边。
/// </para>
/// <para>
/// <b><c>TControl</c> 用平台基类是有前提的</b>：现读 <c>Windows.winmd</c>（<c>ilspycmd -t</c>）
/// 得到 <c>public class IconElement : FrameworkElement, IIconElement</c>——它是
/// <c>FrameworkElement</c> 的子类（<b>不是</b> <c>Control</c>，先前注释这么写是错的，同批改判），
/// 因此是 <c>UIElement</c>，满足 <see cref="ElementHandler{TElement,TControl}"/> 的约束，
/// 所以 <c>Mount</c> 交出一个 <c>FontIcon</c> / <c>SymbolIcon</c> 是合法的 <c>TControl</c>。
/// 这也让 <c>Reconciler.BuildIcon</c> 那句 <c>Build(element) as IconElement</c> 继续有效：
/// 独立图标可以直接塞进 <c>SettingsCard.HeaderIcon</c> 那类只收平台图标的槽。
/// </para>
/// <para>
/// <b>物化不出控件时抛，而不是静默给 null。</b>这里没有"跳过这个节点"的余地
/// （<c>Mount</c> 必须交出一个 UIElement），而 <c>Reconciler.BuildCore</c> 的既有政策是
/// 接住异常 → 可见的"构建失败"占位块 + 一条日志。静默返回 null 只会让用户看到"什么都没有"。
/// </para>
/// </remarks>
internal sealed class IconElementHandler : ElementHandler<Microsoft.UI.Reactor.Core.IconElement, WuControls.IconElement>
{
    protected override WuControls.IconElement Mount(
        Reconciler reconciler,
        Microsoft.UI.Reactor.Core.IconElement element)
    {
        if (IconResolver.ResolveIcon(element?.Data) is not { } native)
        {
            throw new NotSupportedException(
                $"图标数据 {element?.Data?.GetType().Name ?? "null"} 物化不出平台图标控件");
        }

        return native;
    }

    protected override void Update(
        Reconciler reconciler,
        Microsoft.UI.Reactor.Core.IconElement oldElement,
        Microsoft.UI.Reactor.Core.IconElement newElement,
        WuControls.IconElement control)
    {
        if (!IconResolver.PatchIcon(newElement.Data, control))
        {
            // CanReuse 已经把"换族"拦成重建，走到这里只剩同一族但控件对不上：
            // 例如宿主那侧被换过。留痕，不硬改（把 SymbolIcon 当 FontIcon 写就是写坏控件）。
            ReactorApplication.Trace(
                $"[reactor] 图标就地更新没匹配上控件类型（{control.GetType().Name} 装了 " +
                $"{newElement.Data.GetType().Name}），保留上一个");
        }
    }

    /// <summary>
    /// 载荷换了族就不复用同一个控件：<c>FontIconData</c> → <c>SymbolIconData</c>
    /// 要换的是控件本身，留在原地改 glyph 等于"图标没跟着换"。
    /// </summary>
    /// <remarks>
    /// 判据是 <c>Data</c> 的<b>运行类型</b>，不是整元素 <c>Equals</c>：后者会把
    /// <c>.Set</c> 那些每帧新建的委托数组也算成"变了"，于是每帧重建、焦点与动画全丢
    /// （<c>SetContractTests</c> 盯的就是这一条）。同族每帧照常复用控件、只改属性。
    /// </remarks>
    protected override bool CanReuse(
        Microsoft.UI.Reactor.Core.IconElement oldElement,
        Microsoft.UI.Reactor.Core.IconElement newElement) =>
        oldElement.Data?.GetType() == newElement.Data?.GetType();
}
