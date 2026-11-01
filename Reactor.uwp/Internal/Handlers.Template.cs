using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Navigation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;
using Windows.UI.Xaml.Navigation;
using Windows.UI.Xaml.Media.Imaging;
using MuxControls = Microsoft.UI.Xaml.Controls;
using Reactor.Uwp.Hosting;
using ToolkitControls = CommunityToolkit.WinUI.Controls;
// 我们新增了一个公开的 Microsoft.UI.Reactor.Core.IconElement（官方图标模型的载体）。
// 本文件同时 using Windows.UI.Xaml.Controls 与 Microsoft.UI.Reactor.Core，裸写
// IconElement 会变成 CS0104 歧义名——这里那些位置要的是<b>平台</b>图标控件
// （SettingsCard / SettingsExpander 的 HeaderIcon 槽），所以一律限定 WuControls。
using WuControls = Windows.UI.Xaml.Controls;

namespace Reactor.Uwp.Internal;

/// <summary>
/// 超链接按钮。Content 为元素时递归构建（模板里是 FontIcon + TextBlock 的组合）。
/// </summary>
internal sealed class HyperlinkButtonHandler : ElementHandler<HyperlinkButtonElement, HyperlinkButton>
{
    private static readonly WeakTable<HyperlinkButton, Action?> Callbacks = new();

    /// <summary>
    /// 挂在控件上的 <c>Click</c> 委托（Unmount 要拿它解绑）。语义与
    /// <c>RadioButtonsHandler.Handlers</c> 一致，详见那边的注释。
    /// </summary>
    /// <remarks>
    /// 顺便把"订阅过没有"的守卫从 <c>Callbacks.ContainsKey</c> 挪到这里：
    /// <c>Unmount</c> 会 <c>Callbacks.Remove</c>，拿它当守卫的话，同一个
    /// <c>HyperlinkButton</c> 被<b>重新挂载</b>时会被判成"没挂过"，<c>Click</c>
    /// 再挂一份——此后每一次点击都是双份回调。
    /// </remarks>
    private static readonly WeakTable<HyperlinkButton, RoutedEventHandler?> ClickHandlers = new();

    protected override HyperlinkButton Mount(Reconciler reconciler, HyperlinkButtonElement element)
    {
        var button = new HyperlinkButton();
        ApplyContent(reconciler, button, null, element);
        Rebind(button, element.OnClick);
        return button;
    }

    protected override void Update(
        Reconciler reconciler,
        HyperlinkButtonElement oldElement,
        HyperlinkButtonElement newElement,
        HyperlinkButton control)
    {
        ApplyContent(reconciler, control, oldElement, newElement);
        Rebind(control, newElement.OnClick);
    }

    protected override void Unmount(Reconciler reconciler, HyperlinkButton control)
    {
        // 先解绑再摘键：顺序反了就是"键没了、订阅还在"的形状，
        // 重新挂载时会再挂一份。
        if (ClickHandlers.TryGetValue(control, out var attached) && attached is { } handler)
        {
            control.Click -= handler;
            ClickHandlers.Remove(control);
        }

        Callbacks.Remove(control);
    }

    private static void ApplyContent(
        Reconciler reconciler,
        HyperlinkButton control,
        HyperlinkButtonElement? oldElement,
        HyperlinkButtonElement newElement)
    {
        // NavigateUri 已是 Uri 类型：非空且与控件当前值不同才写（Uri 的 == 是语义比较）。
        if (newElement.NavigateUri is { } uri && control.NavigateUri != uri)
        {
            control.NavigateUri = uri;
        }

        // Content 为元素时递归 diff；否则把 Label 当纯文本（模板两种用法都有）。
        if (newElement.Content is { } content)
        {
            reconciler.PatchSingleChild(control, oldElement?.Content, content);
            return;
        }

        var label = newElement.Label;
        if (!Equals(oldElement?.Label, label))
        {
            control.Content = label;
        }
    }

    private static void Rebind(HyperlinkButton control, Action? callback)
    {
        if (!ClickHandlers.ContainsKey(control))
        {
            RoutedEventHandler handler = (s, _) =>
            {
                // 用订阅时那个引用（<c>control</c>）查表，不用回调给的 <c>sender</c>。
                // 理由见 RadioButtonsHandler.Handlers 字段的注释。
                if (Callbacks.TryGetValue(control, out var current))
                {
                    current?.Invoke();
                }
            };

            control.Click += handler;
            ClickHandlers.Set(control, handler);
        }

        Callbacks[control] = callback;
    }
}

/// <summary>字体图标。既是普通内容，也可作为卡片/菜单的 HeaderIcon。</summary>
internal sealed class FontIconHandler : ElementHandler<FontIconElement, FontIcon>
{
    protected override FontIcon Mount(Reconciler reconciler, FontIconElement element)
    {
        var icon = new FontIcon { Glyph = element.Glyph };

        if (element.FontFamily is { } family)
        {
            icon.FontFamily = new FontFamily(family);
        }

        if (element.FontSize is { } size)
        {
            icon.FontSize = size;
        }

        return icon;
    }

    protected override void Update(
        Reconciler reconciler,
        FontIconElement oldElement,
        FontIconElement newElement,
        FontIcon control)
    {
        PropWriter.Set(oldElement.Glyph, newElement.Glyph, value => control.Glyph = value);

        if (newElement.FontFamily is { } family && oldElement.FontFamily != family)
        {
            control.FontFamily = new FontFamily(family);
        }

        PropWriter.Set(oldElement.FontSize, newElement.FontSize, value =>
        {
            if (value is { } size)
            {
                control.FontSize = size;
            }
        });
    }
}

/// <summary>位图图标（关于页的应用图标）。</summary>
internal sealed class BitmapIconHandler : ElementHandler<BitmapIconElement, BitmapIcon>
{
    protected override BitmapIcon Mount(Reconciler reconciler, BitmapIconElement element)
    {
        var icon = new BitmapIcon { ShowAsMonochrome = element.ShowAsMonochrome };
        ApplySource(icon, element);
        ApplySize(element, element, icon);
        return icon;
    }

    protected override void Update(
        Reconciler reconciler,
        BitmapIconElement oldElement,
        BitmapIconElement newElement,
        BitmapIcon control)
    {
        PropWriter.Set(
            oldElement.ShowAsMonochrome,
            newElement.ShowAsMonochrome,
            value => control.ShowAsMonochrome = value);

        if (!string.Equals(oldElement.UriSource, newElement.UriSource, StringComparison.Ordinal))
        {
            ApplySource(control, newElement);
        }

        ApplySize(oldElement, newElement, control);
    }

    private static void ApplySize(BitmapIconElement oldElement, BitmapIconElement newElement, BitmapIcon icon)
    {
        PropWriter.Set(oldElement.Width, newElement.Width, value =>
        {
            if (value is { } width)
            {
                icon.Width = width;
            }
        });

        PropWriter.Set(oldElement.Height, newElement.Height, value =>
        {
            if (value is { } height)
            {
                icon.Height = height;
            }
        });
    }

    private static void ApplySource(BitmapIcon icon, BitmapIconElement element)
    {
        if (string.IsNullOrWhiteSpace(element.UriSource))
        {
            return;
        }

        // 与 Image 同一条路：ms-appx: 绝对前缀 + 反斜杠规范化。
        // 参考实现写的是 ImgAppIcon.UriSource = Package.Current.Logo（直接给 Uri 对象），
        // 而 Package.Logo 来自清单的 <Logo>Assets\StoreLogo.png</Logo>，是 Windows 路径；
        // 纯代码建控件必须自己把它变成合法 URI，否则图标静默加载失败、尺寸塌成 0。
        if (PackUri.TryCreate(element.UriSource) is { } uri)
        {
            icon.UriSource = uri;
        }
    }
}

/// <summary>
/// 位图图标（WinUI 2 的 <c>ImageIcon</c>）：内部是一个 <c>Image</c>，
/// <b>按宿主给的尺寸缩放、画原图颜色</b>——与 <c>BitmapIcon</c> 那个"1:1 画 +
/// 单色化"是官方两个不同的控件，别互相顶替。
/// </summary>
internal sealed class ImageIconHandler : ElementHandler<ImageIconElement, MuxControls.ImageIcon>
{
    protected override MuxControls.ImageIcon Mount(Reconciler reconciler, ImageIconElement element)
    {
        var icon = new MuxControls.ImageIcon();
        ApplySource(icon, element);
        return icon;
    }

    protected override void Update(
        Reconciler reconciler,
        ImageIconElement oldElement,
        ImageIconElement newElement,
        MuxControls.ImageIcon control)
    {
        // 地址没变就不动：换一次 Source 会让内部那个 Image 重新解码，
        // 每轮重渲染都换一遍等于每轮解一次图。
        if (!string.Equals(oldElement.UriSource, newElement.UriSource, StringComparison.Ordinal))
        {
            ApplySource(control, newElement);
        }
    }

    private static void ApplySource(MuxControls.ImageIcon icon, ImageIconElement element)
    {
        // 与 Image / BitmapIcon 同一条路：ms-appx: 绝对前缀 + 反斜杠规范化。
        // 非法 URI 是<b>静默失败</b>（见 PackUri），这里保持 Source 为 null——
        // 图标就是空的，不抛。
        if (PackUri.TryCreate(element.UriSource) is { } uri)
        {
            icon.Source = new BitmapImage(uri);
        }
    }
}

/// <summary>
/// 面包屑：映射 WinUI 2 原生 <c>BreadcrumbBar</c>——与参考模板 <c>MainPage.xaml</c>
/// 里的 <c>&lt;controls:BreadcrumbBar&gt;</c> 是同一个控件。
/// </summary>
/// <remarks>
/// 分隔符（chevron）、条目按钮、点击反馈、键盘导航、自动化对等全部由官方模板提供，
/// 这里只负责喂 <c>ItemsSource</c>、定条目外观、接 <c>ItemClicked</c>。
/// <para>
/// <b>喂集合走"借真原生向量"</b>：直接给 <c>ItemsSource</c> 赋托管集合，在 AOT 下
/// 过不了布局期的 <c>ItemsSourceView</c>（CsWinRT 建的 CCW 被拒 → 不带托管堆栈的
/// COMException → fast-fail 0xC000027B，<c>Application.UnhandledException</c>
/// 都拦不住）；<c>List&lt;string&gt;</c> 更是直接被拒（"not a supported vector"——
/// 它被投影成 <c>IVector&lt;HSTRING&gt;</c>）。而 <c>ItemsControl.Items</c> 是
/// WinRT 自己的 <c>IObservableVector&lt;IInspectable&gt;</c>，<b>实测可用</b>：
/// 依据 <c>UwpApp/__BreadcrumbProbe.cs</c> 的 mode=3——赋值 OK、布局 OK、
/// 生成 4 个 <c>BreadcrumbBarItem</c>。载体 <c>ItemsControl</c> 不进可视树，
/// 只当向量使。
/// </para>
/// <para>
/// <b>喂进向量的必须是"数据"，不能是 <c>UIElement</c>（实测必崩，别再试）。</b>
/// 之前为了让每条带上 <c>TitleTextBlockStyle</c>，把每项换成了 <c>TextBlock</c>：
/// 第一次布局就 <c>COMException 0x800F1000 —— "Element is already the child of
/// another element."</c>（probe mode=5）。原因是 <c>ItemsControl.Items.Add</c>
/// 已经给那个 TextBlock 置了父，<c>ItemsRepeater</c> 再把它挂进自己的 panel 就是
/// 第二个父——UWP 里 <c>UIElement</c> 天生要占树上一个位置，它当不了数据。
/// </para>
/// <para>
/// <b>条目外观一律走官方的 <c>ItemTemplate</c></b>：<c>BreadcrumbBar</c> 没有
/// <c>ItemStyle</c>（winmd 里查过，只有 <c>ItemTemplate</c> /
/// <c>ItemTemplateSelector</c>），而 <c>BreadcrumbBarItem</c> 的默认样式硬设了
/// <c>FontSize = {ThemeResource BreadcrumbBarItemThemeFontSize}</c>，
/// 继承链到条目就断——在 bar 上设多大字号都不生效。
/// 纯代码没有 <c>FrameworkElementFactory</c>，唯一的正路是
/// <c>XamlReader.Load</c> 一段 DataTemplate（<b>AOT 下实测可用</b>，见 probe
/// mode=7：条目 TextBlock 的 <c>FontSize</c>=28、<c>Style</c>=有）。
/// Load 出来的独立树没有父链，但 <c>{StaticResource}</c> 仍能落到 Application 级资源，
/// 所以 <c>Style="{StaticResource TitleTextBlockStyle}"</c> 照 XAML 原样写即可。
/// </para>
/// </remarks>
internal sealed class BreadcrumbBarHandler
    : ElementHandler<BreadcrumbBarElement, MuxControls.BreadcrumbBar>
{
    private static readonly WeakTable<MuxControls.BreadcrumbBar, BreadcrumbBarElement?> Callbacks = new();

    /// <summary>
    /// 每个面包屑<b>当前正在用的数据源载体</b>。
    /// </summary>
    /// <remarks>
    /// 这不是缓存，是<b>续命</b>。见 <see cref="ApplyItems"/> 里那段说明：
    /// 载体 <c>ItemsControl</c> 不进任何可视树，交给 GC 之后它的析构会把那个
    /// <c>ItemCollection</c> 清空，而面包屑还抓着同一份引用。
    /// 表是<b>弱键</b>的，控件回收时条目自动消失，不额外泄漏。
    /// </remarks>
    private static readonly WeakTable<MuxControls.BreadcrumbBar, ItemsControl> Carriers = new();

    /// <summary>
    /// 查不到资源的样式键。存下来是为了别每帧重复 Load 同一个必然失败的字符串
    /// （那会刷满日志）——找不到一次就够了。
    /// </summary>
    private static readonly HashSet<string> UnresolvedStyles = new();

    /// <summary>
    /// <c>DataTemplate</c> 缓存：键是"样式名 + 字号"。
    /// <c>XamlReader.Load</c> 是运行时整段解析 XAML，每次渲染都跑一遍太贵；
    /// 同一个模板实例喂给多个 <c>ItemsRepeater</c> 是允许的，按内容缓存即可。
    /// </summary>
    private static readonly Dictionary<string, Windows.UI.Xaml.DataTemplate> Templates = new();

    protected override MuxControls.BreadcrumbBar Mount(
        Reconciler reconciler, BreadcrumbBarElement element)
    {
        var bar = new MuxControls.BreadcrumbBar();

        ApplyItems(bar, element.Items);

        if (ResolveItemTemplate(element) is { } template)
        {
            bar.ItemTemplate = template;
        }

        Callbacks[bar] = element;

        // 用<b>订阅时那个引用</b>（<c>bar</c>）查表，不用回调给的 <c>sender</c>：
        // WinRT 不保证同一原生对象每次都给同一个托管包装，拿 sender 查表会查不到，
        // 表现就是"点了没反应"。依据见 RadioButtonsHandler.Handlers 字段的注释。
        Windows.Foundation.TypedEventHandler<
            MuxControls.BreadcrumbBar,
            MuxControls.BreadcrumbBarItemClickedEventArgs> handler =
            (s, args) =>
            {
                if (Callbacks.TryGetValue(bar, out var live) && live is { } el &&
                    args.Index >= 0 && args.Index < el.Items.Length)
                {
                    el.OnItemClicked?.Invoke(el.Items[args.Index]);
                }
            };

        bar.ItemClicked += handler;
        ClickHandlers.Set(bar, handler);

        return bar;
    }

    protected override void Update(
        Reconciler reconciler,
        BreadcrumbBarElement oldElement,
        BreadcrumbBarElement newElement,
        MuxControls.BreadcrumbBar control)
    {
        Callbacks[control] = newElement;

        // 条目内容真变了才动数据源：换引用会让内部 ItemsRepeater 把条目全拆重建，
        // 每轮渲染都换 = 永远在重建。
        // 这个比较走 Seq.SequenceEqual —— 它被 <c>tests/Reactor.Core.Tests</c>
        // Link 进去直接断言，改这里的判据会同时改到测试（事实来源只有一处）。
        if (!PropWriter.SequenceEqual(oldElement.Items, newElement.Items))
        {
            ApplyItems(control, newElement.Items);
        }

        // 模板是引用比较（变了才重写）：写一次 ItemTemplate 同样会拆重建整套条目。
        var template = ResolveItemTemplate(newElement);
        if (!ReferenceEquals(control.ItemTemplate, template))
        {
            control.ItemTemplate = template!;
        }
    }

    protected override void Unmount(Reconciler reconciler, MuxControls.BreadcrumbBar control)
    {
        if (ClickHandlers.TryGetValue(control, out var bound) && bound is { } attached)
        {
            control.ItemClicked -= attached;
            ClickHandlers.Remove(control);
        }

        Callbacks.Remove(control);

        // 只是提前释放：表本身是弱键的，控件不可达时条目也会自己消失。
        Carriers.Remove(control);
    }

    /// <summary>每条面包屑上当前挂着的点击委托（闭包，必须存下来才能 <c>-=</c>）。</summary>
    private static readonly WeakTable<
        MuxControls.BreadcrumbBar,
        Windows.Foundation.TypedEventHandler<
            MuxControls.BreadcrumbBar,
            MuxControls.BreadcrumbBarItemClickedEventArgs>?> ClickHandlers = new();

    /// <summary>
    /// 把条目下发给控件。<b>每次都换一个新的数据源引用</b>——这是 WinUI 源码硬要求的，
    /// 不是保守起见。
    /// </summary>
    /// <remarks>
    /// <b>依据（<c>tools/winui2-ref/dev/Breadcrumb/BreadcrumbBar.cpp:163-175</c>）：</b>
    /// <code>
    /// // A new BreadcrumbIterable must be created as ItemsRepeater compares if the
    /// // previous itemsSource is equals to the new one
    /// m_itemsIterable = winrt::make_self&lt;BreadcrumbIterable&gt;(ItemsSource());
    /// itemsRepeater.ItemsSource(*m_itemsIterable);
    /// </code>
    /// 官方每次都要 <c>new</c> 一个 <c>BreadcrumbIterable</c>——而那个类
    /// （<c>BreadcrumbIterable.h</c>）身上只有 <c>IIterable&lt;IInspectable&gt;</c>，
    /// 一个哑迭代器，存在的<b>唯一目的就是让引用变掉</b>。因为内部 <c>ItemsRepeater</c>
    /// 按<b>引用相等</b>判断数据源换没换。
    /// <para>
    /// 于是旧写法错得很具体：给一个长期持有的 <c>ItemCollection</c>、之后原地
    /// <c>Clear()/Add()</c>——引用从头到尾没变，repeater 认为"数据源没换"，
    /// 条目数自然纹丝不动。唯一能救场的是集合变更通知，而这条路在 BreadcrumbBar 里是残的：
    /// <list type="bullet">
    ///   <item><c>BreadcrumbBar.h:74</c> 的 <c>m_itemsSourceAsObservableVectorChanged</c>
    ///         全仓库只有 revoke 没有赋值，是从没接上的死代码；</item>
    ///   <item><c>UpdateItemsRepeaterItemsSource()</c>(cpp:142) 里真正接的那条
    ///         <c>ItemsSourceView.CollectionChanged</c>，其处理体(cpp:163)开头就要求
    ///         <c>m_itemsRepeater</c> 已存在——控件还没 ApplyTemplate 时，这一整批更新
    ///         被<b>静默丢弃</b>，之后若 repeater 一直不 Loaded（典型：面包屑常驻在
    ///         <c>Collapsed</c> 容器里），就再没有别的机会补回来了。</item>
    /// </list>
    /// 这正好对应"面包屑整条不见"。
    /// </para>
    /// <para>
    /// 换引用之后不用再管时机：<b>依赖属性始终是最新值</b>，repeater 何时出现，
    /// <c>OnApplyTemplate</c>(cpp:73) 末行和 <c>OnBreadcrumbBarItemsRepeaterLoaded</c>(cpp:96)
    /// 都会按当前 <c>ItemsSource()</c> 重建。所以这里<b>不需要</b> Loaded 兜底。
    /// </para>
    /// </remarks>
    private static void ApplyItems(
        MuxControls.BreadcrumbBar bar, IReadOnlyList<BreadcrumbBarItemData>? items)
    {
        var list = items ?? Array.Empty<BreadcrumbBarItemData>();

        // 用 ItemsControl.Items 是刻意的：string[] 之类的 CLR 集合在这条
        // AOT + DisableRuntimeMarshalling 栈上封送不到 WinRT 侧，而 ItemCollection
        // 是货真价实的 WinRT 向量。每发一次就 new 一个载体，顺带满足"引用必须变化"。
        var carrier = new ItemsControl();
        foreach (var data in list)
        {
            carrier.Items.Add(data.Label);
        }

        // ── 把载体钉住 ──────────────────────────────────────────────────
        // 载体不进任何可视树，除了这个表没别的地方引用它。交给 GC 之后的后果有出处：
        //   dxaml/xcp/core/core/elements/ItemsControl.cpp:9-18（析构）
        //     if (m_pItemCollection) { m_pItemCollection->Clear();
        //                             m_pItemCollection->SetOwner(nullptr); }
        //     ReleaseInterface(m_pItemCollection);
        // 也就是<b>主人一死就把集合清空</b>。而此刻 <c>ItemsSource</c> 依赖属性还抓着
        // 同一份引用 —— 表现会是"条目凭空变空"，且时机随 GC，难复现。
        //
        // ⚠ 2026-10-18 复核：这一段原写"防御性推断，不是已证实的 bug（CItemCollection 的
        //   所有权语义在闭源内核里，证不了也伪不了）"——**错了，而且错得最贵**：实现就在
        //   dxaml/xcp/components/Collection/ 里（blob 在本地对象库，`git cat-file blob HEAD:` 可直读）：
        //     Inc/collectionbase.h:118  xref::weakref_ptr<CDependencyObject> m_pOwner;  // 弱引用
        //     ItemCollection.cpp:52     CItemCollection::SetOwner → :56 CDOCollection::SetOwner
        //     ItemCollection.cpp:69     owner 变 null 时 ClearLogicalParentForItems()
        //     ItemCollection.cpp:172-178 Clear() 同样先 ClearLogicalParentForItems() 再清集合
        //   ⇒ "载体被回收就把集合清空"是源码写着的，不是可能性；这条从推断升成**确证**。
        //   而且 `dxaml/xcp/core/core/elements/ItemsControl.cpp` 与我们
        //   `tools/winui2-ref/dxaml/ItemsControl/ItemsControl.cpp` 去 CR 后 diff 为 0 行，
        //   所以这条证据直接适用于我们跑的那套 UWP/WinUI 2，不是"WinUI 3 那一支的参考"。
        //   代价（每控件多挂一个空 ItemsControl）≈ 0，钉住是唯一正确处置。
        Carriers[bar] = carrier;

        // 取证放在赋值<b>之前</b>：这样"数据源对不对"和"repeater 认不认"能分开看——
        // 日志里有这一行但界面上没条目，问题就一定在 repeater 侧（模板/布局），
        // 不在数据源；连这一行都没有，则是 Update 的 diff 判成了"没变"。
        //
        // 编号走 <see cref="CtlId"/> 而不是 <c>GetHashCode</c>：这里要证的正是
        // "每次都是新实例"，而 GetHashCode 在 AOT / 压缩 GC 下不稳，同一个对象
        // 可能前后显示两个号——那就分不清到底换没换（这个跟头在这个仓库栽过一次，
        // 别再栽）。CtlId 是引用相等的稳定编号，同一实例永远同号、号只增不减，
        // 于是日志里"#12 → #37"就是真的换了，可以直接拿来当证据。
        var previous = bar.ItemsSource;
        var willRebuild = ItemsSourcePolicy.WillTriggerRebuild(previous, carrier.Items);

        ReactorLog.Info(
            ReactorLogChannel.Items,
            $"面包屑: 下发 {list.Count} 项 [{(list.Count == 0 ? "(空)" : string.Join('/', list))}]，" +
            $"数据源 {CtlId.Tag(carrier.Items)}（{ItemsSourcePolicy.Reason(willRebuild)}）");

        if (!willRebuild)
        {
            // 正常路径永不出现：ApplyItems 每次 new 一个载体，引用必变。
            // 出现 = 有人"优化"成复用长期持有的集合 —— 那就是当年"面包屑不见了"的原bug。
            ReactorLog.Warn(
                ReactorLogChannel.Items,
                $"面包屑{CtlId.Tag(bar)}: ItemsSource 引用与上次相同，ItemsRepeater 不会重建" +
                $"（BreadcrumbBar.cpp:80-83）→ 条目会停在旧值");
        }

        bar.ItemsSource = carrier.Items;
    }

    /// <summary>
    /// 解析条目模板——等价于模板 <c>MainPage.xaml</c> 里的
    /// <c>&lt;BreadcrumbBar.ItemTemplate&gt;&lt;TextBlock Text="{x:Bind}"
    /// VerticalAlignment="Center" Style="{StaticResource TitleTextBlockStyle}"/&gt;</c>。
    /// </summary>
    /// <returns>
    /// 没有定样式也没定字号时返回 null（用控件自己的默认外观，官方 <c>ItemTemplate</c>
    /// 也是 null），其余情况返回 "</c>DataTemplate</c>"。
    /// </returns>
    private static Windows.UI.Xaml.DataTemplate? ResolveItemTemplate(BreadcrumbBarElement element)
    {
        var styleKey = element.ItemStyleKey is { Length: > 0 } key ? key : null;

        // 样式、字号一个都没给 → 用控件自带的外观（官方 ItemTemplate 此时也是 null）。
        if (styleKey is null && element.ItemFontSize is not { })
        {
            return null;
        }

        // 先看这一档有没有解出来过（同一个 key + 字号只 Load 一次）。
        var cacheKey = styleKey ?? string.Empty;
        if (element.ItemFontSize is { } size)
        {
            cacheKey += "|" + size.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        if (Templates.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        // 保险：样式真的查得到才写进 XAML。Load 出来的独立树没有父链，
        // key 写错的话 layout 期会因为解析不到资源而崩（且不带托管堆栈）。
        if (styleKey is not null &&
            (UnresolvedStyles.Contains(styleKey) ||
             (StyleSheet.Resolve(styleKey) is null && ThemeResource.Get<Style>(styleKey) is null)))
        {
            if (UnresolvedStyles.Add(styleKey))
            {
                ReactorLog.Warn(ReactorLogChannel.Resource, $"面包屑: 资源里没有样式 {styleKey}，跳过（用默认外观）");
            }

            // 连样式都没有又没给字号的话，就彻底用控件自带的外观。
            if (element.ItemFontSize is not { })
            {
                return null;
            }

            styleKey = null;
        }

        try
        {
            var template = (Windows.UI.Xaml.DataTemplate)Windows.UI.Xaml.Markup.XamlReader.Load(
                BuildItemTemplateXaml(styleKey, element.ItemFontSize));

            Templates[cacheKey] = template;
            return template;
        }
        catch (Exception ex)
        {
            // 模板挂不上不能把整棵界面树拖死：退化为默认外观（字号是官方默认的 14px）。
            ReactorLog.Error(ReactorLogChannel.Resource, $"面包屑 ItemTemplate 构造失败: [{ex.GetType().Name}] {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 拼 <c>DataTemplate</c> 的 XAML。UWP 没有 <c>FrameworkElementFactory</c>，
    /// 这是纯代码里唯一的等价写法（AOT 下实测可用，见类注释）。
    /// </summary>
    /// <remarks>
    /// 文本构造本身在 <see cref="BreadcrumbTemplate"/> 里（纯字符串、不碰 WinRT），
    /// 这样控制台测试能直接断言这段 XAML，不用开 App。
    /// </remarks>
    private static string BuildItemTemplateXaml(string? styleKey, double? fontSize) =>
        BreadcrumbTemplate.BuildXaml(styleKey, fontSize);
}

/// <summary>
/// WinUI 2 的 Expander：可折叠分组容器。
/// WinUI 2 版本没有 Items / HeaderIcon，图标与标题拼进 Header 内容里。
/// </summary>
/// <remarks>
/// <para>
/// <b><c>IsExpanded</c> 有两种语义，开关是"给没给展开回调"。</b>
/// 给了回调 → 受控：按<b>控件当前值 vs 声明值</b>下发（官方判据，
/// <c>src/Reactor/Core/V1Protocol/Handlers/ExpanderHandler.cs:50</c>：
/// <c>if (newEl.IsExpanded.HasValue &amp;&amp; exp.IsExpanded != newEl.IsExpanded.Value)</c>），
/// 于是"用代码合上一张用户手动展开的卡片"这种指令真的生效。
/// 没给回调 → <c>defaultValue</c>：只在声明值<b>自己变了</b>时才写，
/// 与这条改动之前一模一样，老调用点一份行为都不变。
/// 为什么不用官方的 <c>Optional&lt;bool&gt;</c> 当开关：我们的
/// <c>ExpanderElement.IsExpanded</c> 是 <c>bool</c>，没有 <c>Unset</c> 可表达；
/// 换成 <c>Optional&lt;bool&gt;</c> 是破坏性改动（读它的代码要跟着改），另账待批。
/// </para>
/// <para>
/// <b>回执通道用的是依赖属性监视，不是官方的 <c>Expanding</c> + <c>Collapsed</c> 事件。</b>
/// 这不是"我们比官方聪明"，是本地证据不够：官方跑在 WinUI 3 上，那两个事件在
/// WinUI 3 里确实会抛；我们跑在 WinUI 2 上，而 <c>tools/winui2-ref/dev</c> 里
/// <b>没有 Expander 源码</b>（只有 Breadcrumb / ItemsRepeater / NavigationView /
/// RadioButtons），无法确认它在"框架写入"与"用户点击"两条路径上分别抛不抛。
/// 相邻的 Toolkit <c>SettingsExpander</c> 就有过这种前科——它的
/// <c>Expanded</c> / <c>Collapsed</c> 声明了却<b>没有任何一处 .Invoke</b>
/// （<c>tools/ctk-ref/SettingsExpander.Events.cs:12、17</c>），订阅了永远收不到，
/// 于是"点了没反应"（见 <c>docs/winui2-source-notes.md</c> §13.1）。
/// <c>RegisterPropertyChangedCallback</c> 不依赖这种猜测：<b>依赖属性的有效值一变
/// 就通知</b>，这是 UWP <c>DependencyObject</c> 自己的语义，不需要读控件源码。
/// </para>
/// </remarks>
internal sealed class ExpanderHandler : ElementHandler<ExpanderElement, MuxControls.Expander>
{
    /// <summary>当前挂在控件上的展开回调；<c>null</c> 表示这一轮没给回调。</summary>
    private static readonly WeakTable<MuxControls.Expander, Action<bool>?> Callbacks = new();

    /// <summary>受控下发会同步有效值、进而触发属性监视，需要回声抑制。</summary>
    private static readonly EchoGuard ExpandEcho = new();

    /// <summary>
    /// 属性监视的 <b>token</b>（Unmount 要拿它反注册）。
    /// 语义与 <c>RadioButtonsHandler.Handlers</c> 一致：<b>它同时是"订阅过没有"
    /// 的守卫</b>，生命周期与订阅同起同落，重新挂载不会再叠一份。
    /// </summary>
    private static readonly WeakTable<MuxControls.Expander, long> WatchTokens = new();

    protected override MuxControls.Expander Mount(Reconciler reconciler, ExpanderElement element)
    {
        var expander = new MuxControls.Expander
        {
            IsExpanded = element.IsExpanded.GetValueOrDefault(),
        };

        ApplyHeader(reconciler, expander, element);

        if (element.Content is { } content)
        {
            expander.Content = reconciler.Build(content);
        }

        // 与 ToggleSwitchHandler 同理：Mount 也要走 Guard，不能把裸回调塞进表里。
        // 否则"首次 Update 之前点表头"那一发不落 Pass 日志，真机回归数出来
        // 第一发永远 0 条，看着就像没反应。
        Rebind(expander, Guard(expander, element.OnIsExpandedChanged));
        return expander;
    }

    protected override void Update(
        Reconciler reconciler,
        ExpanderElement oldElement,
        ExpanderElement newElement,
        MuxControls.Expander control)
    {
        // IsExpanded 现在是 Optional<bool>：先取出声明值（未声明落 false，与挂载期一致）。
        var declared = newElement.IsExpanded.GetValueOrDefault();

        if (newElement.OnIsExpandedChanged is not null)
        {
            // 受控那一路：判据是「控件当前值 ≠ 声明值」，不是「声明值变了」。
            // 差别就是"代码强制合上"这条指令生不生效。
            if (control.IsExpanded != declared)
            {
                ReactorLog.Info(
                    ReactorLogChannel.Patch,
                    $"受控下发 Expander{CtlId.Tag(control)}: {control.IsExpanded} → {declared}");

                ExpandEcho.Expect(control, declared);
                control.IsExpanded = declared;

                // 这一发写入若没换来任何通知（比如回调刚才是空的，监视里的
                // current?.Invoke 直接空转），登记就留在桌上——之后用户拨到
                // 同一个值会被当成回声吞掉。写完当场撤销。
                if (ExpandEcho.CancelIfUnconsumed(control))
                {
                    ReactorLog.Gate(
                        $"Expander{CtlId.Tag(control)} 本次下发无回声（回调为空）→ 撤销登记");
                }
            }
        }
        else if (oldElement.IsExpanded.GetValueOrDefault() != declared)
        {
            // defaultValue 那一路：只在声明值真的变了时才写。无条件写会把用户
            // 手动展开的卡片在任何一次重渲染里拽回 state 值，界面上就是闪一下合上。
            control.IsExpanded = declared;
        }

        if (!Equals(oldElement.Header, newElement.Header) ||
            !Equals(oldElement.HeaderIcon, newElement.HeaderIcon))
        {
            ApplyHeader(reconciler, control, newElement);
        }

        reconciler.PatchSingleChild(control, oldElement.Content, newElement.Content);

        Rebind(control, Guard(control, newElement.OnIsExpandedChanged));
    }

    protected override void Unmount(Reconciler reconciler, MuxControls.Expander control)
    {
        // 先反注册再摘键：顺序反了就是"键没了、监视还在"，重新挂载会再叠一份。
        if (WatchTokens.TryGetValue(control, out var token))
        {
            control.UnregisterPropertyChangedCallback(MuxControls.Expander.IsExpandedProperty, token);
            WatchTokens.Remove(control);
        }

        ExpandEcho.Forget(control);
        Callbacks.Remove(control);
    }

    protected override Element? SingleChildOf(ExpanderElement element) => element.Content;

    /// <summary>
    /// 监视到的是<b>有效值变化</b>，分不清用户点的还是框架写的，所以回声抑制是这里
    /// 唯一的闸门；决策要落日志——否则"点了到底有没有进回调"这一段是黑的。
    /// </summary>
    private static Action<bool>? Guard(MuxControls.Expander control, Action<bool>? callback) =>
        callback is null
            ? null
            : value =>
            {
                var tag = CtlId.Tag(control);

                if (ExpandEcho.Consume(control, value))
                {
                    ReactorLog.Gate($"Expander{tag} 回声，吞 IsExpanded={value}");
                    return;
                }

                ReactorLog.Pass($"Expander{tag} → 用户回调 IsExpanded={value}");
                callback(value);
            };

    /// <summary>
    /// 装监视（一个控件一次）、换回调。
    /// </summary>
    /// <remarks>
    /// 监视<b>无条件装</b>，与这一轮有没有回调无关：守卫只看"Watches 里有没有这个键"，
    /// 于是回调从 <c>null</c> 变成有、再变回 <c>null</c>、再变回有，都只会有一份监视
    /// （官方那份是 <c>if (oldEl.OnIsExpandedChanged is null &amp;&amp; newEl... is not null)</c>
    /// 才订阅，即"空 → 有 → 空 → 有"会<b>订阅两次</b>，此后一次点击两个回调；
    /// 它也没有任何反注册。这一点我们不跟，理由就写在这儿）。
    /// </remarks>
    private static void Rebind(MuxControls.Expander control, Action<bool>? callback)
    {
        if (!WatchTokens.ContainsKey(control))
        {
            var token = control.RegisterPropertyChangedCallback(
                MuxControls.Expander.IsExpandedProperty,
                (s, _) =>
                {
                    // 用订阅时那个引用（control）查表，不用 sender：理由见
                    // RadioButtonsHandler.Handlers 字段那边的注释。
                    if (Callbacks.TryGetValue(control, out var current))
                    {
                        current?.Invoke(control.IsExpanded);
                    }
                });

            WatchTokens[control] = token;
        }

        Callbacks[control] = callback;
    }

    private static void ApplyHeader(
        Reconciler reconciler,
        MuxControls.Expander control,
        ExpanderElement element)
    {
        if (element.HeaderIcon is null)
        {
            control.Header = element.Header;
            return;
        }

        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
        };

        if (Reconciler.BuildIcon(reconciler, element.HeaderIcon) is { } icon)
        {
            panel.Children.Add(icon);
        }

        if (element.Header is { } header)
        {
            panel.Children.Add(new TextBlock { Text = header, VerticalAlignment = VerticalAlignment.Center });
        }

        control.Header = panel;
    }
}

/// <summary>
/// CommunityToolkit 的 SettingsCard / SettingsExpander 公共部分：
/// 头 / 描述 / 头图标 / 内容 / 内容对齐。
/// </summary>
/// <remarks>
/// <b>图标（<c>HeaderIcon</c>）是内容槽，不是值。</b>
/// 官方 <c>WrapperGenerator.IsSupportedReference</c> 沿基类链找 <c>UIElement</c>，
/// 命中就 return false——即 <c>IconElement</c> 这类 UIElement 派生的属性<b>不会</b>被
/// 映射成"每次重建新实例再赋值"的值属性，而是走内容槽：能复用就 patch。
/// 之前我们把它当值处理（每轮 <c>BuildIcon</c> 造一个新的 FontIcon 换上去），
/// 于是每次重渲染卡片上的图标都被销毁重建 → 实测点一次开关重建 5 个图标 → 闪。
/// </remarks>
internal abstract class SettingsCardHandlerBase<TElement, TControl> : ElementHandler<TElement, TControl>
    where TElement : Element
    where TControl : FrameworkElement
{
    /// <summary>
    /// 每个卡片上当前挂着的图标（内容槽的"已挂载实例"）。
    /// 静态字段按封闭泛型类型各一份，因此 SettingsCard / SettingsExpander 互不干扰。
    /// </summary>
    private static readonly WeakTable<TControl, (Element Element, WuControls.IconElement Native)> IconSlots = new();

    protected abstract string? HeaderOf(TElement element);
    protected abstract string? DescriptionOf(TElement element);
    protected abstract Element? HeaderIconOf(TElement element);
    protected abstract Element? ContentOf(TElement element);
    protected abstract SettingsCardContentAlignment AlignmentOf(TElement element);

    protected void ApplyCommon(Reconciler reconciler, TControl control, TElement element)
    {
        // 模板里每张 Expander / SettingsCard 都显式写了 HorizontalAlignment="Stretch"。
        // 少了这一句，卡片只会按内容宽度收缩（几百 px），在 1200 的限宽容器里靠左堆着——
        // 观感上就是"最大宽度限制没生效"。所以这是卡片类元素的默认行为。
        control.HorizontalAlignment = HorizontalAlignment.Stretch;

        SetHeader(control, HeaderOf(element));
        SetDescription(control, DescriptionOf(element));

        if (HeaderIconOf(element) is { } icon)
        {
            ApplyIconSlot(reconciler, control, null, icon);
        }

        SetContentAlignment(control, AlignmentOf(element));
    }

    /// <summary>就地更新用的版本：<b>只写真的变了的字段</b>。</summary>
    /// <remarks>
    /// Header/Description 写同一个字符串不会触发依赖属性变化，但图标一旦被当成
    /// "值"每轮重建，就会真的一次属性变化 → 重绘。所以图标走内容槽（见类注释）。
    /// </remarks>
    protected void ApplyCommon(
        Reconciler reconciler,
        TControl control,
        TElement oldElement,
        TElement newElement)
    {
        var oldHeader = HeaderOf(oldElement);
        var newHeader = HeaderOf(newElement);
        if (!string.Equals(oldHeader, newHeader, StringComparison.Ordinal))
        {
            SetHeader(control, newHeader);
        }

        var oldDescription = DescriptionOf(oldElement);
        var newDescription = DescriptionOf(newElement);
        if (!string.Equals(oldDescription, newDescription, StringComparison.Ordinal))
        {
            SetDescription(control, newDescription);
        }

        ApplyIconSlot(reconciler, control, HeaderIconOf(oldElement), HeaderIconOf(newElement));

        var oldAlignment = AlignmentOf(oldElement);
        var newAlignment = AlignmentOf(newElement);
        if (oldAlignment != newAlignment)
        {
            SetContentAlignment(control, newAlignment);
        }
    }

    /// <summary>
    /// 图标内容槽：能 patch 就 patch，实在对不上才重建控件。
    /// </summary>
    private void ApplyIconSlot(
        Reconciler reconciler,
        TControl control,
        Element? oldIcon,
        Element? newIcon)
    {
        var mounted = IconSlots.TryGetValue(control, out var slot);

        if (newIcon is null)
        {
            if (mounted)
            {
                SetHeaderIcon(control, null);
                IconSlots.Remove(control);
            }

            return;
        }

        // 完全没变（同一个描述实例）→ 一个字节都不碰。
        if (mounted && Equals(slot.Element, newIcon))
        {
            return;
        }

        // 同类型描述 → 就地 patch：复用已挂载的 FontIcon/BitmapIcon，只改属性。
        // 这是"内容槽"与"值属性"的本质差别：值属性换实例，内容槽复用实例。
        if (mounted && Reconciler.CanPatch(slot.Element, newIcon))
        {
            reconciler.Patch(slot.Native, slot.Element, newIcon);
            IconSlots[control] = (newIcon, slot.Native);
            return;
        }

        if (Reconciler.BuildIcon(reconciler, newIcon) is not { } native)
        {
            // 元素物化不出平台图标控件（宿主降级为无图标）。
            if (mounted)
            {
                SetHeaderIcon(control, null);
                IconSlots.Remove(control);
            }

            return;
        }

        SetHeaderIcon(control, native);
        IconSlots[control] = (newIcon, native);
    }

    protected abstract void SetHeader(TControl control, string? header);
    protected abstract void SetDescription(TControl control, string? description);
    protected abstract void SetHeaderIcon(TControl control, WuControls.IconElement? icon);
    protected abstract void SetContentAlignment(TControl control, SettingsCardContentAlignment alignment);

    protected override void Unmount(Reconciler reconciler, TControl control) => IconSlots.Remove(control);

    protected static ToolkitControls.ContentAlignment ToToolkitAlignment(SettingsCardContentAlignment alignment) =>
        alignment switch
        {
            SettingsCardContentAlignment.Left => ToolkitControls.ContentAlignment.Left,
            SettingsCardContentAlignment.Vertical => ToolkitControls.ContentAlignment.Vertical,
            _ => ToolkitControls.ContentAlignment.Right,
        };
}

/// <summary>设置页的一行设置项（Toolkit SettingsCard）。</summary>
internal sealed class SettingsCardHandler : SettingsCardHandlerBase<SettingsCardElement, ToolkitControls.SettingsCard>
{
    private static readonly WeakTable<ToolkitControls.SettingsCard, Action?> Callbacks = new();

    /// <summary>
    /// 挂在卡片上的 <c>Click</c> 委托（Unmount 要拿它解绑）。语义与
    /// <c>RadioButtonsHandler.Handlers</c> 一致，详见那边的注释。
    /// </summary>
    /// <remarks>
    /// "订阅过没有"的守卫也在这里：<c>Unmount</c> 会 <c>Callbacks.Remove</c>，
    /// 拿那张表当守卫的话，同一个卡片被<b>重新挂载</b>时会被判成"没挂过"，
    /// <c>Click</c> 再挂一份——此后每一次点击都是双份回调。
    /// </remarks>
    private static readonly WeakTable<ToolkitControls.SettingsCard, RoutedEventHandler?> ClickHandlers = new();

    protected override ToolkitControls.SettingsCard Mount(Reconciler reconciler, SettingsCardElement element)
    {
        var card = new ToolkitControls.SettingsCard { IsEnabled = element.IsEnabled };
        ApplyCommon(reconciler, card, element);

        if (ContentOf(element) is { } content)
        {
            card.Content = reconciler.Build(content);
        }

        card.IsClickEnabled = ResolveClickEnabled(element);
        Rebind(card, element.OnClick);
        return card;
    }

    protected override void Update(
        Reconciler reconciler,
        SettingsCardElement oldElement,
        SettingsCardElement newElement,
        ToolkitControls.SettingsCard control)
    {
        // 只有"声明值真的变了"时才写，避免把控件自己的状态（含用户操作结果）拽回去。
        PropWriter.Set(oldElement.IsEnabled, newElement.IsEnabled, value => control.IsEnabled = value);
        ApplyCommon(reconciler, control, oldElement, newElement);

        reconciler.PatchSingleChild(control, oldElement.Content, newElement.Content);

        var clickEnabled = ResolveClickEnabled(newElement);
        if (control.IsClickEnabled != clickEnabled)
        {
            control.IsClickEnabled = clickEnabled;
        }

        Rebind(control, newElement.OnClick);
    }

    /// <summary>
    /// 这张卡片到底<b>点不点得动</b>：显式声明优先，没声明就按"有没有给点击回调"推。
    /// </summary>
    /// <remarks>
    /// 挂载与更新两条路都必须走这一个函数，否则会出现"第一帧按推导、
    /// 重渲染后按另一套"的形状——而 <c>IsClickEnabled</c> 是 Toolkit 卡片
    /// 在 UIA 里到底算不算按钮的开关，抖动一次就少一次可交互节点。
    /// 与官方口径的偏离（官方默认 <c>false</c>，不推导）见
    /// <c>Elements/Elements.Template.cs</c> 的 <c>SettingsCardElement.IsClickEnabled</c>。
    /// </remarks>
    private static bool ResolveClickEnabled(SettingsCardElement element) =>
        element.IsClickEnabled ?? element.OnClick is not null;

    protected override Element? SingleChildOf(SettingsCardElement element) => ContentOf(element);

    protected override string? HeaderOf(SettingsCardElement element) => element.Header;
    protected override string? DescriptionOf(SettingsCardElement element) => element.Description;
    protected override Element? HeaderIconOf(SettingsCardElement element) => element.HeaderIcon;
    protected override Element? ContentOf(SettingsCardElement element) => element.Content;
    protected override SettingsCardContentAlignment AlignmentOf(SettingsCardElement element) =>
        element.ContentAlignment;

    protected override void SetHeader(ToolkitControls.SettingsCard control, string? header) =>
        control.Header = header ?? string.Empty;

    protected override void SetDescription(ToolkitControls.SettingsCard control, string? description) =>
        control.Description = description ?? string.Empty;

    protected override void SetHeaderIcon(ToolkitControls.SettingsCard control, WuControls.IconElement? icon) =>
        control.HeaderIcon = icon!;

    protected override void SetContentAlignment(
        ToolkitControls.SettingsCard control,
        SettingsCardContentAlignment alignment) =>
        control.ContentAlignment = ToToolkitAlignment(alignment);

    protected override void Unmount(Reconciler reconciler, ToolkitControls.SettingsCard control)
    {
        base.Unmount(reconciler, control);

        // 先解绑再摘键：顺序反了就是"键没了、订阅还在"的形状，
        // 重新挂载时 Click 会再挂一份，每次点击都是双份回调。
        if (ClickHandlers.TryGetValue(control, out var attached) && attached is { } handler)
        {
            control.Click -= handler;
            ClickHandlers.Remove(control);
        }

        Callbacks.Remove(control);
    }

    private static void Rebind(ToolkitControls.SettingsCard control, Action? callback)
    {
        if (!ClickHandlers.ContainsKey(control))
        {
            RoutedEventHandler handler = (s, _) =>
            {
                // 用订阅时那个引用（<c>control</c>）查表，不用回调给的 <c>sender</c>。
                // 理由见 RadioButtonsHandler.Handlers 字段的注释。
                if (Callbacks.TryGetValue(control, out var current))
                {
                    current?.Invoke();
                }
            };

            control.Click += handler;
            ClickHandlers.Set(control, handler);
        }

        Callbacks[control] = callback;
    }
}

/// <summary>可展开的设置卡片（Toolkit SettingsExpander）。</summary>
internal sealed class SettingsExpanderHandler
    : SettingsCardHandlerBase<SettingsExpanderElement, ToolkitControls.SettingsExpander>
{
    protected override ToolkitControls.SettingsExpander Mount(
        Reconciler reconciler,
        SettingsExpanderElement element)
    {
        var expander = new ToolkitControls.SettingsExpander { IsExpanded = element.IsExpanded };
        ApplyCommon(reconciler, expander, element);

        if (ContentOf(element) is { } content)
        {
            expander.Content = reconciler.Build(content);
        }

        ApplyItems(reconciler, expander, element.Items);
        return expander;
    }

    protected override void Update(
        Reconciler reconciler,
        SettingsExpanderElement oldElement,
        SettingsExpanderElement newElement,
        ToolkitControls.SettingsExpander control)
    {
        // 与上面的 ExpanderHandler 同一个决定：IsExpanded 是 defaultValue（非受控）语义。
        // 只在"声明值真的变了"时才写。无条件写会把用户手动展开/折叠的状态拽回 state 值：
        // 点上面任意开关触发重渲染 → 下面展开着的卡片被强行合上（用户看到的就是"闪一下"）。
        //
        // 为什么<b>不订阅</b> Expanded / Collapsed（它们确实存在，见
        // tools/ctk-ref/SettingsExpander.Events.cs:12、17）：翻遍参考源码，
        // 这两个事件<b>没有任何一处 .Invoke</b> —— 是死事件。用户点表头走的是
        // SettingsExpander.xaml:263 那条 TwoWay 绑定（ToggleButton.IsChecked ↔ IsExpanded），
        // 落到 SettingsExpander.cs:69 的 OnIsExpandedChanged 里，而它只抛
        // automation peer 事件（:72），不抛 CLR 事件。所以订阅了也收不到回执。
        // 真要受控，得用 RegisterPropertyChangedCallback 盯 IsExpanded 这个依赖属性。
        if (oldElement.IsExpanded != newElement.IsExpanded)
        {
            control.IsExpanded = newElement.IsExpanded;
        }

        ApplyCommon(reconciler, control, oldElement, newElement);

        reconciler.PatchSingleChild(control, oldElement.Content, newElement.Content);

        ApplyItems(reconciler, control, oldElement.Items, newElement.Items);
    }

    protected override void Unmount(Reconciler reconciler, ToolkitControls.SettingsExpander control) =>
        base.Unmount(reconciler, control);

    protected override Element? SingleChildOf(SettingsExpanderElement element) => ContentOf(element);

    protected override string? HeaderOf(SettingsExpanderElement element) => element.Header;
    protected override string? DescriptionOf(SettingsExpanderElement element) => element.Description;
    protected override Element? HeaderIconOf(SettingsExpanderElement element) => element.HeaderIcon;
    protected override Element? ContentOf(SettingsExpanderElement element) => element.Content;
    protected override SettingsCardContentAlignment AlignmentOf(SettingsExpanderElement element) =>
        element.ContentAlignment;

    protected override void SetHeader(ToolkitControls.SettingsExpander control, string? header) =>
        control.Header = header ?? string.Empty;

    protected override void SetDescription(ToolkitControls.SettingsExpander control, string? description) =>
        control.Description = description ?? string.Empty;

    protected override void SetHeaderIcon(ToolkitControls.SettingsExpander control, WuControls.IconElement? icon) =>
        control.HeaderIcon = icon!;

    // SettingsExpander 没有 ContentAlignment（只有 SettingsCard 有），
    // 展开区里的卡片各自用自己的对齐方式控制。
    protected override void SetContentAlignment(
        ToolkitControls.SettingsExpander control,
        SettingsCardContentAlignment alignment)
    {
    }

    /// <summary>挂载时构建展开区卡片（无旧控件可复用）。</summary>
    private static void ApplyItems(
        Reconciler reconciler,
        ToolkitControls.SettingsExpander control,
        IReadOnlyList<Element?>? items)
    {
        control.Items.Clear();

        foreach (var item in NonNull(items))
        {
            control.Items.Add(reconciler.Build(item));
        }
    }

    /// <summary>
    /// 就地更新展开区卡片：<b>能 patch 就 patch，绝不整体重建</b>。
    /// </summary>
    /// <remarks>
    /// 之前用"新旧序列整体相等吗"来判断，但元素记录里含 <c>IReadOnlyList</c> /
    /// 委托字段，引用比较恒成立 → 每次重渲染都判定"变了" → <c>Clear</c> + 全量 Build，
    /// 展开区里的卡片连同内容一起销毁重建 → 闪烁 + 展开状态丢失。
    /// 实测（点一次开关）：3 张展开区卡片 + 里面的 RadioButtons / HyperlinkButton 全被重建。
    /// </remarks>
    private static void ApplyItems(
        Reconciler reconciler,
        ToolkitControls.SettingsExpander control,
        IReadOnlyList<Element?>? oldItems,
        IReadOnlyList<Element?>? newItems)
    {
        var oldList = NonNull(oldItems);
        var newList = NonNull(newItems);

        var canPatchInPlace = oldList.Count == newList.Count && control.Items.Count == oldList.Count;
        if (canPatchInPlace)
        {
            for (var i = 0; i < oldList.Count; i++)
            {
                if (!Reconciler.CanPatch(oldList[i], newList[i]) || control.Items[i] is not UIElement)
                {
                    canPatchInPlace = false;
                    break;
                }
            }
        }

        if (canPatchInPlace)
        {
            for (var i = 0; i < oldList.Count; i++)
            {
                reconciler.Patch((UIElement)control.Items[i], oldList[i], newList[i]);
            }

            return;
        }

        control.Items.Clear();

        foreach (var item in newList)
        {
            control.Items.Add(reconciler.Build(item));
        }
    }

    private static List<Element> NonNull(IReadOnlyList<Element?>? items)
    {
        var result = new List<Element>();

        foreach (var item in items ?? Array.Empty<Element?>())
        {
            if (item is not null)
            {
                result.Add(item);
            }
        }

        return result;
    }
}

/// <summary>
/// 内容页容器（XAML 的 <c>Frame</c>）。两条路共用一只控件、一套订阅：
/// <see cref="FrameElement.SourcePageType"/> 走官方的 XAML 页互操作（mount-only + 闸门），
/// <see cref="FrameElement.Content"/> 走本库的内容驱动（元素树注入导航出来的 <c>Page</c>）。
/// </summary>
/// <remarks>
/// <para>
/// <b>订阅的形状为什么是"静态委托 + 弱表反查元素"</b>：官方那三条
/// <c>HandCodedEvent</c>（<c>Element.cs:7576-7593</c>）用的就是这一招——
/// 委托必须是同一个实例，<c>+=</c>/<c>-=</c> 才配得上对，所以不能每帧 new 一个闭包；
/// 而回调要读的是<b>当前</b>那一份元素（官方 <c>:7534</c> 的
/// <c>GetElementTag(控件) is FrameElement live</c>），不是订阅时那份。
/// 本库的对应物就是 <see cref="Live"/>：每帧换掉表里的元素，委托本身永不变。
/// 表里查到的永远是"这次渲染的那份"，所以 <c>.Navigated(t =&gt; ...)</c> 里换回调
/// 不需要重订阅——官方 <c>callbackPresent</c> 那套"按回调在不在决定订不订"的记账，
/// 在这里换成"订一次、按当前元素分发"，两者对外的可见行为相同：
/// 没挂回调时 <c>NavigationFailed</c> 一律<b>不标 Handled</b>、失败照原样外传（<see cref="Subscribe"/>）。
/// </para>
/// </remarks>
internal sealed class FrameHandler : ElementHandler<FrameElement, Frame>
{
    /// <summary>控件 → <b>当前</b>那份元素（官方用 <c>Reconciler.SetElementTag</c> 干这件事）。</summary>
    private static readonly WeakTable<Frame, FrameElement> Live = new();

    /// <summary>
    /// 三条导航事件挂在控件上的委托，兼当"订阅过没有"的守卫。
    /// 为什么守卫不能拿别的表判断，见 <c>HyperlinkButtonHandler.ClickHandlers</c> 的注释
    /// （那笔病是：卸载会摘键，重新挂载时被误判成"没挂过"，于是同一事件挂两份、每发都双份回调）。
    /// </summary>
    private static readonly WeakTable<Frame, NavigatedEventHandler?> NavigatedHandlers = new();

    private static readonly WeakTable<Frame, NavigatingCancelEventHandler?> NavigatingHandlers = new();
    private static readonly WeakTable<Frame, NavigationFailedEventHandler?> NavigationFailedHandlers = new();

    /// <summary>
    /// <c>Navigated</c> 每响一次自增。<b>内容驱动那条路用它判断"这次导航到底成没成"</b>，
    /// 理由见 <see cref="TryNavigate"/>。
    /// </summary>
    private static readonly WeakTable<Frame, int> NavigatedTicks = new();

    protected override Frame Mount(Reconciler reconciler, FrameElement element)
    {
        var frame = new Frame();

        // 顺序是官方的顺序（:7485-7493 那段论证）：先能反查、先订上，再导航。
        // 反过来写的代价看不见——首次导航在没有任何订阅的时候完成，
        // 于是 .Navigating/.Navigated/.NavigationFailed 三条对"第一页"永远不响，
        // 官方为此专门把导航从写属性那一档挪到 AfterChildrenMount。
        Live.Set(frame, element);
        Subscribe(frame);

        // XAML 里 <c>&lt;Frame.ContentTransitions&gt;</c> 就是这一层；模板没写，
        // 但显式给一份可以确保 NavigationThemeTransition 的存在（Frame 默认也用它）。
        frame.ContentTransitions = CreateTransitions(element.Transition);

        if (element.SourcePageType is { } pageType)
        {
            NavigateToPageType(frame, element, pageType);

            if (element.Content is not null)
            {
                ReactorLog.Warn(
                    ReactorLogChannel.Patch,
                    "Frame: SourcePageType 与 Content 同时给了——按官方那条走 SourcePageType，Content 被忽略");
            }
        }
        else if (element.Content is { } content)
        {
            ApplyContentFrameSetup(frame);
            Navigate(frame, element.Transition, reconciler.Build(content), element.StackDepth >= 0);
        }

        // 首次挂载也回报一次：应用拿它初始化"返回按钮该不该亮"，不必自己猜起始栈有多深。
        ReportState(frame, element.OnNavigatedState);

        return frame;
    }

    protected override void Update(
        Reconciler reconciler,
        FrameElement oldElement,
        FrameElement newElement,
        Frame control)
    {
        var oldContent = oldElement.Content;
        var newContent = newElement.Content;

        // 先把"当前元素"换过来，再做任何可能触发事件的动作：
        // 三条 trampoline 读的都是这张表，晚一步就会把这次导航报给上一份元素。
        Live.Set(control, newElement);

        // mount-only 那条路：换了 SourcePageType 不重新导航（官方 Element.cs:7487-7493 的口径）。
        // 官方画廊自己也是靠换键来重新导航的（FrameNavigationPage.cs:61-68 的
        // .WithKey($"frame-{navTick}")），所以这里跟着官方"什么都不做"，
        // 但要响一声：静默不导航正是"点了没反应"的形状。
        if (newElement.SourcePageType is { } newPageType &&
            !Equals(oldElement.SourcePageType, newPageType))
        {
            ReactorLog.Warn(
                ReactorLogChannel.Patch,
                $"Frame: SourcePageType 从 {oldElement.SourcePageType?.Name ?? "-"} 换成 {newPageType.Name}"
                + "，但按官方口径导航是 mount-only——要重新导航请换 .WithKey(...)");
        }

        // 过渡集合只在类型变化时重建：每轮重渲染都 new 一个会被当成"变了"，
        // 导致过渡被反复初始化。
        if (oldElement.Transition != newElement.Transition)
        {
            control.ContentTransitions = CreateTransitions(newElement.Transition);
        }

        // 内容驱动那条路必须把缓存关掉（判据与理由见 ApplyContentFrameSetup）。
        if (newElement.SourcePageType is null && newContent is not null)
        {
            ApplyContentFrameSetup(control);
        }

        // 页面元素树是注入到"这次导航创建的 Page"里的，不是 Frame.Content 本身。
        var host = control.Content as Page;
        var current = host?.Content as UIElement;

        if (newContent is null)
        {
            if (current is not null)
            {
                reconciler.UnmountNative(current, oldContent ?? EmptyElement.Instance);
                host!.Content = null;
            }

            return;
        }

        // 同一元素类型：就地 patch，不重建、不导航（内容没换，本就不该播过渡）。
        if (current is not null &&
            oldContent is not null &&
            Reconciler.CanPatch(oldContent, newContent))
        {
            reconciler.Patch(current, oldContent, newContent);
            return;
        }

        if (current is not null)
        {
            reconciler.UnmountNative(current, oldContent ?? EmptyElement.Instance);

            // 旧页面马上要被推进 Frame 的 BackStack：<b>必须</b>先摘掉它的 Content。
            // 卸载（UnmountNative）是递归的，但它只解绑记账、不动父子关系——
            // 不清 Content 的话整棵原生控件树会被那张弃用的 Page 一直吊着，永不回收。
            host!.Content = null;
        }

        var isBack = IsBackNavigation(oldElement, newElement);

        // 诊断：这次走哪条路。注意"是不是返回"<b>只看组件栈深度</b>（单一真相源），
        // <c>CanGoBack</c> 只回答"能不能退"，不参与方向裁决。
        ReactorLog.Info(
            ReactorLogChannel.Patch,
            $"Frame.Update: 组件栈 {oldElement.StackDepth}->{newElement.StackDepth}, " +
            $"isBack={isBack}, CanGoBack={control.CanGoBack}, BackStack={control.BackStackDepth}, " +
            $"路径={(isBack
                ? (control.CanGoBack ? "GoBack" : "栈空·不动(同官方Pop)")
                : "前进Navigate")}");

        if (isBack)
        {
            // 返回走官方 Frame.GoBack()：和模板 ContentFrame.GoBack() 同一条路径，
            // 反向过渡、BackStack 出栈全由 XAML 自己驱动，不用我们模拟。
            //
            // 守卫<b>只有"能不能退"一条</b>，对齐官方 <c>NavigationStack.Pop</c>：
            // <code>public bool Pop() { if (_backStack.Count == 0) return false; ... }</code>
            // 栈空就什么都不做（同 return false），<b>不再退化成 Navigate 去模拟返回</b>——
            // 那条兜底是"方向靠猜 + 多压一条 BackStack"的错路，官方结构里根本不存在。
            //
            // 声音：<c>Frame.GoBack()</c> 自己不响，返回只有按钮那声 Invoke
            // （NavigationView.cpp 里零 ElementSound 代码，OnBackButtonClicked 只抛事件）。
            if (control.CanGoBack)
            {
                GoBack(control, reconciler.Build(newContent));
            }
            else
            {
                ReactorLog.Warn(
                    ReactorLogChannel.Patch,
                    "Frame: 组件说在返回但 Frame 无栈可退——按官方 Pop 语义不动，不模拟返回");
            }

            // 无论退没退成都回报：栈空时状态没变，回报同一个值不会触发多余渲染，
            // 但保证"应用看到的永远是 Frame 的真实能力"。
            ReportState(control, newElement.OnNavigatedState);
            return;
        }

        // 前进：走官方 Frame.Navigate，导航过渡只由 Navigate 驱动，直接改 Content 不播。
        Navigate(
            control,
            newElement.Transition,
            reconciler.Build(newContent),
            preserveBackStack: newElement.StackDepth >= 0);

        ReportState(control, newElement.OnNavigatedState);
    }

    /// <summary>
    /// 卸载：三条订阅都要解绑、两张表都要摘（顺序见 <c>HyperlinkButtonHandler.Unmount</c>
    /// 那条"先解绑再摘键"的纪律）。
    /// </summary>
    /// <remarks>
    /// <b>为什么必须解绑</b>：<c>Frame</c> 是可能被复用/回收的控件，而事件是加在控件上的；
    /// 不解绑的话旧元素的回调会被下一次导航再叫一次（本库 alpha.9 那一笔修的正是这个形状，
    /// 见 <c>release-notes/alpha.9.md</c> 与 <c>DetachedContractTests</c>）。
    /// <para>
    /// <c>NavigatedTicks</c> 是纯记账、不参与父子关系，跟着摘掉；
    /// 它不是 <c>ExtraSlotsOf</c> 那种"卸载顺序有讲究"的槽表（那条坑见 §22.9 之外的
    /// <c>#18</c> 提交），所以这里摘它是对的。
    /// </para>
    /// </remarks>
    protected override void Unmount(Reconciler reconciler, Frame control)
    {
        if (NavigatedHandlers.TryGetValue(control, out var navigated) && navigated is { } h1)
        {
            control.Navigated -= h1;
            NavigatedHandlers.Remove(control);
        }

        if (NavigatingHandlers.TryGetValue(control, out var navigating) && navigating is { } h2)
        {
            control.Navigating -= h2;
            NavigatingHandlers.Remove(control);
        }

        if (NavigationFailedHandlers.TryGetValue(control, out var failed) && failed is { } h3)
        {
            control.NavigationFailed -= h3;
            NavigationFailedHandlers.Remove(control);
        }

        NavigatedTicks.Remove(control);
        Live.Remove(control);
    }

    /// <summary>
    /// 三条导航事件订一次、按<b>当前</b>元素分发。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>委托里为什么用捕获的 <c>frame</c> 查表、不用回调给的 <c>sender</c></b>：
    /// 本库 alpha.9 的统一形状（真机对照下 WinRT 交回的多数是同一个 RCW，
    /// 但"同一个"不是契约，所以不赌）。
    /// </para>
    /// <para>
    /// <b><c>NavigationFailed</c> 这一条是官方 <c>Element.cs:7545-7555</c> 的逐字移植</b>：
    /// 先判"当前元素挂没挂回调"，没挂就<b>什么都不做</b>（不标 <c>Handled</c>，失败照原样
    /// 由 UWP 外传——把没人处理的失败静默咽掉是另一类 bug）；挂了就先
    /// <c>args.Handled = true</c> <b>再</b>调回调。顺序是官方的理由：回调自己抛的话，
    /// 失败仍然得算已处理，否则 UWP 把原始导航异常再抛一次，应用照样倒。
    /// </para>
    /// <para>
    /// 这里也顺手纠一处我们自己写错的旧口径：<c>TryNavigate</c> 的注释以前说
    /// "UWP 的 <c>NavigationFailedEventArgs</c> 是空壳、一个成员都没有，所以标 Handled
    /// 等于丢详情"。实测（<c>diag-frame-nav.ps1</c> 的 <c>api_shape</c> 那一行）：
    /// <c>Exception/r、Handled/w、SourcePageType/r</c> 三条都在。
    /// 那句话是从 SDK 头文件 <c>generated/winrt/impl/Windows.UI.Xaml.Navigation.0.h</c>
    /// 读出来的<b>错位结论</b>——那个 <c>INavigationFailedEventArgs</c> COM 接口是
    /// WinUI 3 那条投影链上的形状，UWP 给托管侧的是投影类型本身。
    /// 所以"用 try/catch 代替标 Handled"这条偏离<b>不成立</b>，本批改回官方的做法
    /// （两条一起：标 Handled 走事件，宽捕获留在 <c>FrameNavigation.TryNavigate</c> 里管
    /// 那条"直接从 Navigate 抛出来"的路——实测 F6 证明这条路径在 UWP 真实存在）。
    /// </para>
    /// </remarks>
    private static void Subscribe(Frame frame)
    {
        if (!NavigatedHandlers.ContainsKey(frame))
        {
            NavigatedEventHandler handler = (s, e) =>
            {
                NavigatedTicks.TryGetValue(frame, out var tick);
                NavigatedTicks.Set(frame, tick + 1);

                if (Live.TryGetValue(frame, out var live))
                {
                    live.OnNavigated?.Invoke(e.SourcePageType);
                }
            };

            frame.Navigated += handler;
            NavigatedHandlers.Set(frame, handler);
        }

        if (!NavigatingHandlers.ContainsKey(frame))
        {
            NavigatingCancelEventHandler handler = (s, e) =>
            {
                if (Live.TryGetValue(frame, out var live))
                {
                    live.OnNavigating?.Invoke(e.SourcePageType);
                }
            };

            frame.Navigating += handler;
            NavigatingHandlers.Set(frame, handler);
        }

        if (!NavigationFailedHandlers.ContainsKey(frame))
        {
            NavigationFailedEventHandler handler = (s, e) =>
            {
                if (!Live.TryGetValue(frame, out var live) || live.OnNavigationFailed is not { } callback)
                {
                    // 没挂回调就不标 Handled（官方 :7549 那句 callbackPresent 判据的实质）。
                    return;
                }

                e.Handled = true;
                callback(e.SourcePageType, e.Exception);
            };

            frame.NavigationFailed += handler;
            NavigationFailedHandlers.Set(frame, handler);
        }
    }

    /// <summary>
    /// 官方那条路：导航到一个声明好的页类型，失败要么报进回调、要么抛出去。
    /// 对齐官方 <c>Element.cs:7557-7569</c>（<c>NavigateOnMount</c>）。
    /// </summary>
    /// <remarks>
    /// 拒绝时 UWP 根本没机会响 <c>NavigationFailed</c>（真给它就是个访问违例），
    /// 所以这里用<b>同一个通道</b>把拒绝报出去；没挂回调就抛——
    /// 托管异常是可捕获、可诊断的，访问违例两者都不是（官方 <c>XamlInterop.cs:45-46</c> 原话）。
    /// </remarks>
    private static void NavigateToPageType(Frame frame, FrameElement element, Type pageType)
    {
        var failure = FrameNavigation.TryNavigate(frame, pageType, element.NavigationParameter);
        if (failure is null) return;

        if (element.OnNavigationFailed is { } callback) callback(pageType, failure);
        else throw failure;
    }

    /// <summary>
    /// 内容驱动那条路的 Frame 设置：<b>只在这条路上</b>把 <c>CacheSize</c> 写死为 0。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>为什么要写死 0</b>：GoBack 走的是"重建页面"路径，不是"恢复缓存的那个实例"。
    /// 不写死的话，一旦有人把 CacheSize 调大、而 <c>Page.NavigationCacheMode</c> 又不是
    /// Disabled，GoBack 会把上一轮的 Page 原样端回来——那棵树我们已经卸载过了，
    /// 端回来就是个空壳。
    /// </para>
    /// <para>
    /// <b>注意 0 不是 XAML 的默认值</b>（旧注释写错过）：官方默认是 <b>10</b>
    /// （微软性能文档原文 "By default, the cache size is 10 pages"）。内容这条路之所以
    /// 和官方行为一致，靠的不是这个 0，而是 <b>Page.NavigationCacheMode 默认就是
    /// Disabled</b>——缓存压根不生效，CacheSize 填多少都一样。
    /// </para>
    /// <para>
    /// <b>为什么现在只在内容那条路上写</b>：官方的 <c>FrameElement</c> 根本不碰
    /// <c>CacheSize</c>（<c>Element.cs:7502-7594</c> 里没有这一笔），而互操作那条路导航的是
    /// "带 <c>.xaml</c> 的真页面"——那种页面自己可以声明
    /// <c>NavigationCacheMode=Required/Enabled</c>，UWP 只在 <c>CacheSize &gt;= 1</c> 时
    /// 才真的缓存。我们那个 0 一旦盖上去，就把应用写明的缓存意图抹掉了，
    /// 那是比"分叉"更糟的<b>越权</b>。两条路的判据不同，所以各归各的。
    /// </para>
    /// </remarks>
    private static void ApplyContentFrameSetup(Frame frame)
    {
        if (frame.CacheSize != 0)
        {
            frame.CacheSize = 0;
        }
    }

    /// <summary>
    /// 把 <c>Frame</c> 的真实栈状态回报给应用（对齐官方 <c>NavigationHandle</c> 的
    /// <c>CanGoBack</c> 只读属性 + <c>Navigated</c> 事件）。
    /// </summary>
    /// <remarks>
    /// 只读不猜：<c>CanGoBack</c>、<c>ForwardStack.Count</c>、<c>BackStackDepth</c>
    /// 全是 Frame 自己维护的，框架不去推算。应用据此驱动
    /// <c>NavigationView.IsBackEnabled</c>，按钮的可用性就等于真实能力。
    /// </remarks>
    private static void ReportState(Frame frame, Action<FrameNavState>? onNavigated)
    {
        onNavigated?.Invoke(
            new FrameNavState(
                frame.CanGoBack,
                frame.ForwardStack.Count > 0,
                frame.BackStackDepth + 1));
    }

    /// <summary>
    /// 内容驱动那条路的导航：绝不让异常冒泡出 reconcile 循环，且<b>必须真判成没成</b>。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 官方在 <c>src/Reactor/Hosting/FrameNavigation.cs</c> 里对 <c>Frame.Navigate</c> 做了
    /// fail-safe-to-default 的宽捕获，元素侧再订阅 <c>NavigationFailed</c> 标记
    /// <c>Handled</c>，目的只有一个：一次导航失败不该把整轮 reconcile 带走。
    /// 我们两条都做（宽捕获在 <c>FrameNavigation.TryNavigate</c>，标 <c>Handled</c> 在
    /// <see cref="Subscribe"/>），所以这里不再需要"用 try/catch 代替标 Handled"。
    /// </para>
    /// <para>
    /// <b>纠一条自己写错的旧口径</b>：这段注释以前断言"UWP 的
    /// <c>NavigationFailedEventArgs</c> 是个空壳、一个成员都没有"，据此把标 <c>Handled</c>
    /// 那条路判成"标了就等于丢详情"。本轮实测（<c>diag-frame-nav.ps1</c> 的
    /// <c>api_shape</c> 行）：它有 <c>Exception/r、Handled/w、SourcePageType/r</c> 三条成员，
    /// 与 WinUI 3 那个投影同名同形。那句"空壳"来自 SDK 头文件里
    /// <c>generated/winrt/impl/Windows.UI.Xaml.Navigation.0.h</c> 的
    /// <c>INavigationFailedEventArgs</c>——那是 COM 接口那一层，托管侧拿的是投影类型，
    /// 把两层混成一层就得出"UWP 做不到"的假天花板。<b>旧结论作废</b>。
    /// </para>
    /// <para>
    /// <b>为什么这里要数 <c>Navigated</c> 的次数</b>：内容这条路是
    /// <c>frame.Navigate(typeof(Page), null, info)</c>，而标 <c>Handled</c> 这件事
    /// 是<b>元素挂了 <c>OnNavigationFailed</c> 才发生</b>的。挂了回调时失败的形状会变成
    /// "UWP 正常返回、详情走回调"，于是 try/catch 那一条臂<b>看不见失败</b>——
    /// 后面的每一步（清 BackStack、把新元素树塞进 <c>frame.Content</c> 那个 Page）
    /// 都建立在"新页面已经建出来"这个前提上，失败时继续走就会去操作<b>上一页</b>。
    /// 拿一次真实事件当凭证比再猜一层要可靠：<c>Frame.Navigate</c> 是同步的
    /// （实测 <c>Navigating</c> 与 <c>Navigated</c> 都在这一次调用里响完），
    /// 所以调用前后一比就知道成没成。
    /// </para>
    /// </remarks>
    private static bool TryNavigate(Frame frame, NavigationTransitionInfo info)
    {
        NavigatedTicks.TryGetValue(frame, out var tickBefore);

        try
        {
            frame.Navigate(typeof(Page), null, info);
        }
        catch (Exception ex)
        {
            // 这条臂管"失败直接从 Navigate 里抛出来"那种形状——实测 F6：
            // 目标能解析但不是 Page 时（Navigate(typeof(Border))），UWP 抛
            // NullReferenceException 0x80004003，且**不响** NavigationFailed。
            // 我们这条内容路固定导航 typeof(Page)，正常情况下撞不到它，
            // 但它防的是"平台哪天在别的地方抛"——那时降级 + 日志，不带崩 reconcile。
            ReactorLog.Warn(
                ReactorLogChannel.Patch,
                $"Frame.Navigate 失败（已降级，未冒泡出 reconcile）: [{ex.GetType().Name}] {ex.Message}");

            return false;
        }

        if (NavigatedTicks.TryGetValue(frame, out var tickAfter) && tickAfter == tickBefore)
        {
            // 没异常、也没响 Navigated：要么失败被我们的 trampoline 标了 Handled 交给
            // 应用的 OnNavigationFailed，要么这次导航被 UWP 合并掉了。
            // 两种都不该继续往下改页面内容。
            ReactorLog.Warn(
                ReactorLogChannel.Patch,
                "Frame.Navigate 没产生 Navigated（失败已走 OnNavigationFailed，或被 UWP 合并）——不继续改页面内容");

            return false;
        }

        return true;
    }

    /// <summary>
    /// 返回：走官方 <c>Frame.GoBack()</c>。
    /// </summary>
    /// <remarks>
    /// 这才是与 XAML 模板一致的做法——<c>ContentFrame.GoBack()</c> 与
    /// <c>ContentFrame.Navigate(...)</c> 是两条不同的官方路径：返回有独立的过渡方向
    /// （<c>NavigationThemeTransition</c> 据导航类型选）和真正的 Back 栈语义。
    /// 之前一律用 <c>Navigate</c> 模拟，等于把"返回"做成"进入下一页"。
    /// <para>
    /// <b>为什么可以用真 GoBack</b>：我们挂载时把 <c>Frame.CacheSize</c> 写死为 0，
    /// 而 <c>Page.NavigationCacheMode</c> 默认就是 <c>Disabled</c>（官方默认），缓存
    /// 压根不生效——所以 <c>GoBack()</c> 走的是<b>重建</b>页面，不是恢复缓存实例。
    /// 不需要把上一页的原生控件树留着：重建出来的 Page 直接注入当前元素树即可。
    /// </para>
    /// </remarks>
    private static void GoBack(Frame frame, UIElement? content)
    {
        frame.GoBack();

        ReactorLog.Info(ReactorLogChannel.Patch, $"Frame.GoBack: 剩余回退栈 {frame.BackStackDepth} 条");

        if (frame.Content is Page page)
        {
            ApplyPageHost(page, content);
        }
    }

    /// <summary>
    /// 这次切页是不是"返回"：页面栈深度比上一次小就是返回。
    /// </summary>
    /// <remarks>
    /// 两边深度都传了（<c>&gt;= 0</c>）才判断；任一侧是默认值 <c>-1</c> 说明上层
    /// 没参与方向标记，一律按前进处理（行为与改动前一致）。
    /// <para>
    /// <b>这是方向裁决的唯一真相源</b>——只看组件栈深度，<b>不看</b>
    /// <c>Frame.CanGoBack</c>。拿后者当闸门会出现"说是返回却没栈可退"的中间态，
    /// 只能靠兜底路径硬撑，而兜底把返回做成"前进式 Navigate"（方向靠猜、
    /// BackStack 还多压一条）。现在方向在这里判死，"能不能退"退化成守卫问题，
    /// 兜底分支因此可以整个删掉——对照官方 <c>NavigationStack.Pop</c>：
    /// 唯一的条件就是"栈空就 return false"，没有第二条路。
    /// </para>
    /// </remarks>
    private static bool IsBackNavigation(FrameElement oldElement, FrameElement newElement) =>
        oldElement.StackDepth >= 0 &&
        newElement.StackDepth >= 0 &&
        newElement.StackDepth < oldElement.StackDepth;

    protected override Element? SingleChildOf(FrameElement element) => element.Content;

    /// <summary>
    /// 页面切换走官方 <c>Frame.Navigate</c>——与模板 <c>ContentFrame.Navigate(typeof(Page))</c>
    /// 同一条路径。
    /// </summary>
    /// <remarks>
    /// 过渡只由 <c>Navigate</c> 驱动：直接给 <c>Frame.Content</c> 赋值时
    /// <c>NavigationThemeTransition</c> 不会播放（它没有导航上下文），这也是
    /// "切页没动画"的根因。导航基类型用 <c>Page</c> 本身——它是 WinRT 投影类型，
    /// 不依赖应用自己的 XAML 元数据，纯代码应用也能解析（自建的 Page 子类则不行）。
    /// 建好的页面元素树注入这次导航创建的 <c>Page.Content</c>。
    /// <para>
    /// 这里<b>不播任何声音</b>：官方整条返回链路（按钮 Invoke 之外）都是静音的——
    /// <c>NavigationView.cpp</c> 里零 <c>ElementSound</c> 代码，<c>OnBackButtonClicked</c>
    /// 只抛 <c>BackRequested</c>，官方模板的 handler 也只调 <c>ContentFrame.GoBack()</c>。
    /// 以前在这条兜底上补过一次 <c>GoBack</c> 音，和按钮自动的 <c>Invoke</c> 叠成"两个声音"。
    /// </para>
    /// </remarks>
    private static void Navigate(
        Frame frame,
        PageTransition transition,
        UIElement? content,
        bool preserveBackStack)
    {
        // 导航失败就地降级（理由见 TryNavigate 的注释）：后面每一步都建立在
        // "新页面已经建出来"这个前提上，失败时继续往下走只会去操作上一页，
        // 反而把状态搅得更乱，所以直接收手。
        if (!TryNavigate(frame, CreateTransitionInfo(transition)))
        {
            return;
        }

        // preserveBackStack=false（上层没传 StackDepth）：返回不由 Frame 管，
        // 每次 Navigate 都会往 BackStack 压一条而我们从不 GoBack——切页 N 次就攒
        // N 张 Page，每张都吊着一棵原生控件树，纯泄漏。这时清掉。
        // preserveBackStack=true：BackStack <b>就是</b>页面栈，返回靠 GoBack，
        // 清了就退不回去了。
        if (!preserveBackStack && frame.BackStackDepth > 0)
        {
            ReactorLog.Info(ReactorLogChannel.Patch, $"Frame.Navigate: 清理 {frame.BackStackDepth} 条回退栈");
            frame.BackStack.Clear();
        }

        frame.ForwardStack.Clear();

        if (frame.Content is Page page)
        {
            ApplyPageHost(page, content);
        }
    }

    /// <summary>把页面元素树挂进这次导航/回退产出的 <c>Page</c>。</summary>
    private static void ApplyPageHost(Page page, UIElement? content)
    {
        page.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        page.VerticalContentAlignment = VerticalAlignment.Stretch;
        page.Content = content;
    }

    /// <summary>构造官方过渡集合（<c>Frame.ContentTransitions</c>）。</summary>
    /// <remarks>
    /// 用 <see cref="NavigationThemeTransition"/>：它就是 <c>Frame.Navigate</c>
    /// 默认使用的那套导航过渡，<see cref="PageTransition"/> 的三个值分别对应它的
    /// 三种 <c>NavigationTransitionInfo</c>，与模板"切页有动画"的观感一致。
    /// </remarks>
    private static TransitionCollection? CreateTransitions(PageTransition transition) =>
        transition switch
        {
            PageTransition.None => null,
            _ => new TransitionCollection
            {
                new NavigationThemeTransition
                {
                    DefaultNavigationTransitionInfo = CreateTransitionInfo(transition),
                },
            },
        };

    private static NavigationTransitionInfo CreateTransitionInfo(PageTransition transition) =>
        transition switch
        {
            // 官方的"不要动画"也是一类 NavigationTransitionInfo，而不是不传。
            PageTransition.None => new SuppressNavigationTransitionInfo(),
            PageTransition.DrillIn => new DrillInNavigationTransitionInfo(),
            PageTransition.SlideFromRight => new SlideNavigationTransitionInfo
            {
                Effect = SlideNavigationTransitionEffect.FromRight,
            },
            PageTransition.SlideFromLeft => new SlideNavigationTransitionInfo
            {
                Effect = SlideNavigationTransitionEffect.FromLeft,
            },
            _ => new EntranceNavigationTransitionInfo(),
        };
}

/// <summary>
/// 导航宿主的 handler：Mount / Update 全部委托给 <see cref="NavigationHostLifecycle"/>
/// （对齐官方 <c>NavigationHostHandler</c> 的 Path B 委派结构），Unmount 摘 per-instance 状态。
/// </summary>
/// <remarks>
/// 路由状态全部住在 <see cref="NavigationHandle{TRoute}"/> 里，本 handler 只做"路由 → 界面"的投影，
/// <b>完全不碰 XAML <c>Frame</c></b>——所以框架里只有一套栈，不存在"两套栈对不上"。
/// <para>
/// <b>切页为什么能自动发生</b>：<c>UseNavigation</c> 与 lifecycle 各自订阅路由变更
/// （前者戳拥有句柄的组件，后者戳拥有宿主的组件 + 宿主整树，见
/// <see cref="NavigationHostLifecycle"/> 文件头适配清单第 6 条）；协调器走到
/// <see cref="Update"/> 时现读 <c>handle.CurrentRoute</c> 与节点里记的
/// <c>LastRenderedRoute</c> 一比，不同才换页，相同则退化成就地 patch。
/// </para>
/// <para>
/// 官方用 Grid 而不是 ContentPresenter，是为了给过渡预留<b>重叠子元素</b>的空间
/// （新页淡入、旧页淡出需要同时在场）——这里沿用同样的容器形状。
/// </para>
/// <para>
/// <b>不向引擎暴露子元素</b>（<see cref="ElementHandler{TElement, TControl}.ChildrenOf"/> /
/// <see cref="ElementHandler{TElement, TControl}.SingleChildOf"/> 全返回 null，对齐官方
/// <c>Children =&gt; null</c>）：页面内容由 lifecycle 自己在 Grid 里挂载/换页，引擎不递归进来；
/// 相应地卸载也必须由本 handler 自己收——<see cref="Unmount"/> 调
/// <see cref="Reconciler.CleanupNavigationHostNode"/>（摘路由订阅、detach 句柄、
/// 清缓存、卸载当前页）。
/// </para>
/// </remarks>
internal sealed class NavigationHostHandler : ElementHandler<NavigationHostElement, Grid>
{
    protected override Grid Mount(Reconciler reconciler, NavigationHostElement element) =>
        NavigationHostLifecycle.Mount(reconciler, element);

    protected override void Update(
        Reconciler reconciler,
        NavigationHostElement oldElement,
        NavigationHostElement newElement,
        Grid control) =>
        NavigationHostLifecycle.Update(reconciler, oldElement, newElement, control);

    protected override void Unmount(Reconciler reconciler, Grid control) =>
        reconciler.CleanupNavigationHostNode(control);

    // 页面子元素由 lifecycle 自管，引擎既不 patch 也不递归卸载（对齐官方 Children = null）。
    protected override IReadOnlyList<Element?>? ChildrenOf(NavigationHostElement element) => null;

    protected override Element? SingleChildOf(NavigationHostElement element) => null;
}
