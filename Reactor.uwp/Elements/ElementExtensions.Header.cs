namespace Microsoft.UI.Reactor;

/// <summary>
/// <b>带参数的</b>标签 fluent：<c>TextBox("bob").Header("用户名")</c>。
/// </summary>
/// <remarks>
/// <para>
/// 对齐官方六个接收者，一条不多一条不少——官方 <c>src/Reactor/Elements/ElementExtensions.cs</c>
/// 里 <c>Header(this</c> 全仓只有 <c>TextBox</c>(1463) / <c>ComboBox</c>(1503) /
/// <c>Slider</c>(1535) / <c>ToggleSwitch</c>(1560) / <c>PasswordBox</c>(1606) /
/// <c>AutoSuggestBox</c>(1620) 这六条，形状全是 <c>el with { Header = header }</c>。
/// 我们这边这六个记录本来就有 <c>public string? Header { get; init; }</c>
/// （<c>Elements.cs</c> 110 / 171、<c>Elements.Input.cs</c> 25 / 65、<c>Elements.New.cs</c> 51 / 84），
/// 渲染端也各自把它写进了真控件（<c>Handlers.Basic.cs</c> 88 / 401、
/// <c>Handlers.Controls.cs</c> 317 / 665、<c>Handlers.Input.cs</c> 27 / 184），
/// 缺的从来不是属性，是<b>链式写法</b>——官方示例一律写 <c>.Header("…")</c>，
/// 于是贴过来报 CS1501「No overload for method 'Header' takes 1 arguments」。
/// </para>
/// <para>
/// <b>为什么不是"补个重载"这么随便</b>：本库另有一条<b>零参</b>的
/// <see cref="Header{T}(T)"/>（<c>NamedStyles.cs</c> 58，挂 <c>HeaderTextBlockStyle</c>，
/// 46px 页眉样式；官方没有这条具名样式 fluent）。两者同名、靠<b>元数</b>区分：
/// <c>.Header()</c> 换样式，<c>.Header("用户名")</c> 起标签。C# 的重载决议按实参个数选，
/// 互不打断；但读代码的人要知道这是<b>两件不同的事</b>共用一个名字，
/// 这是本库自有 API 与官方 API 的<b>命名分歧</b>，已记进 <c>docs/parity/api-gap.md</c>。
/// </para>
/// <para>
/// 参数刻意用非空的 <c>string</c>（与官方逐字一致）。想清掉标签写
/// <c>new TextBoxElement { …, Header = null }</c> 或直接改记录，不要在这里加可选参数——
/// 一加 <c>= null</c> 就多出"零参 <c>Header()</c>"这条歧义路径，上面那条分歧会变成真的编译错误。
/// </para>
/// </remarks>
public static partial class ElementExtensions
{
    /// <summary>标签（<c>TextBox.Header</c>）。官方 <c>ElementExtensions.cs:1463</c>。</summary>
    public static TextBoxElement Header(this TextBoxElement el, string header) =>
        el with { Header = header };

    /// <summary>标签（<c>ComboBox.Header</c>）。官方 <c>ElementExtensions.cs:1503</c>。</summary>
    public static ComboBoxElement Header(this ComboBoxElement el, string header) =>
        el with { Header = header };

    /// <summary>标签（<c>Slider.Header</c>）。官方 <c>ElementExtensions.cs:1535</c>。</summary>
    public static SliderElement Header(this SliderElement el, string header) =>
        el with { Header = header };

    /// <summary>标签（<c>ToggleSwitch.Header</c>）。官方 <c>ElementExtensions.cs:1560</c>。</summary>
    public static ToggleSwitchElement Header(this ToggleSwitchElement el, string header) =>
        el with { Header = header };

    /// <summary>标签（<c>PasswordBox.Header</c>）。官方 <c>ElementExtensions.cs:1606</c>。</summary>
    public static PasswordBoxElement Header(this PasswordBoxElement el, string header) =>
        el with { Header = header };

    /// <summary>标签（<c>AutoSuggestBox.Header</c>）。官方 <c>ElementExtensions.cs:1620</c>。</summary>
    public static AutoSuggestBoxElement Header(this AutoSuggestBoxElement el, string header) =>
        el with { Header = header };
}
