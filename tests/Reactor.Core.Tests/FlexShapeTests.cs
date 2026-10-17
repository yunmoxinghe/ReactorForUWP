using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Reactor.Core.Tests;

/// <summary>
/// Flex 调用形状哨兵（任务 #16，落的是<b>调用点语法层</b>）。
/// </summary>
/// <remarks>
/// <para>
/// <c>.Flex(grow: …)</c> 的 11 个具名参数、4 条非负/有限校验、<c>FlexAttached</c> 记录、
/// <see cref="object"/> 里的 <c>Modifiers.Flex</c> 槽与合并、以及 <c>Flex(...)</c> 工厂，
/// 都要"官方怎么写、我们收得下"。这些是无头工程能钉住的部分——工厂与记录都在
/// <c>Reactor.uwp</c>（载荷是 <c>Windows.UI.Xaml</c> 类型，造不出实例），
/// 所以同 <see cref="CallShapeTests"/> 一样按<b>源码原文</b>判。
/// </para>
/// <para>
/// <b>这里刻意不主张"布局已生效"。</b>消费 <c>Modifiers.Flex</c> 的是官方 978 行
/// <c>FlexPanel.cs</c>，它在 UWP 的适配与真机验证是独立任务 #15（official-parity.md §C5）。
/// 因此本组只断<b>声明与校验</b>，不断接线；等 #15 落地再补"子元素 flex 值真被用上"那条。
/// </para>
/// </remarks>
internal static class FlexShapeTests
{
    public static void Run()
    {
        var root = RepoRoot();
        if (root is null)
        {
            Program.Check("找到仓库根目录（Flex 形状哨兵的前提）", false,
                "没找到同时含 Reactor.uwp 与 tests 的目录");
            return;
        }

        Program.Section("Flex 调用形状（.Flex 修饰符，#16；宿主在 #15）");

        var ext = Read(root, "Reactor.uwp/Elements/FlexExtensions.cs");
        var attached = Read(root, "Reactor.uwp/Elements/FlexElements.cs");
        var modifiers = Read(root, "Reactor.uwp/Core/Element.cs");
        var factories = Read(root, "Reactor.uwp/Elements/Factories.cs");

        // ① .Flex<T> 签名 + 官方 11 个具名实参的形参名/默认值一字不差。
        Program.Check(".Flex<T> 签名在位",
            ext.Contains("public static T Flex<T>(", StringComparison.Ordinal));

        var flexParams = new[]
        {
            "double grow = 0,",
            "double shrink = 1,",
            "double? basis = null,",
            "double? minWidth = null,",
            "double? minHeight = null,",
            "FlexAlign? alignSelf = null,",
            "FlexPositionType position = FlexPositionType.Relative,",
            "double? left = null,",
            "double? top = null,",
            "double? right = null,",
            "double? bottom = null)",
        };
        Program.Check("官方具名实参 grow/shrink/basis/minWidth/minHeight/alignSelf/position/left/top/right/bottom 都收得下",
            flexParams.All(ext.Contains),
            Joined(ext, flexParams));

        // ② 4 条校验原文：grow/shrink 非负有限，minWidth/minHeight 给了值就非负有限。
        var guards = new[]
        {
            "Grow must be a non-negative, finite value.",
            "Shrink must be a non-negative, finite value.",
            "MinWidth must be a non-negative, finite value",
            "MinHeight must be a non-negative, finite value",
        };
        Program.Check("grow/shrink/minWidth/minHeight 的校验分支逐条在（对齐官方 FlexExtensions）",
            guards.All(ext.Contains),
            Joined(ext, guards));

        Program.Check(".Flex 把值存进 Modifiers.Flex 槽（不是丢弃）",
            ext.Contains("Flex = new FlexAttached(", StringComparison.Ordinal));

        // ③ FlexAttached 记录：形状与默认值按官方 reactor.api.txt:2527。
        Program.Check("FlexAttached 记录在位（Shrink 默认 1、Position 默认 Relative）",
            attached.Contains("public record FlexAttached(", StringComparison.Ordinal) &&
            attached.Contains("double Shrink = 1,", StringComparison.Ordinal) &&
            attached.Contains("FlexPositionType Position = FlexPositionType.Relative,", StringComparison.Ordinal));

        // ④ ElementModifiers.Flex 槽 + 合并语义（同 Grid/Relative 那批 attached 槽）。
        Program.Check("ElementModifiers 里有 Flex 槽（Microsoft.UI.Reactor.FlexAttached?）",
            modifiers.Contains("Microsoft.UI.Reactor.FlexAttached? Flex { get; init; }", StringComparison.Ordinal));
        Program.Check("Merge 里 Flex 走 other.Flex ?? Flex（后写覆盖前写的官方语义）",
            modifiers.Contains("Flex = other.Flex ?? Flex,", StringComparison.Ordinal));

        // ⑤ Flex 工厂：无方向 + 带方向两个重载（官方 Dsl.cs:651/662）。
        Program.Check("Factories.Flex(params) 与 Flex(FlexDirection, params) 两个重载在位",
            factories.Contains("public static FlexElement Flex(params Element[] children)", StringComparison.Ordinal) &&
            factories.Contains("public static FlexElement Flex(Microsoft.UI.Reactor.Layout.FlexDirection direction, params Element[] children)", StringComparison.Ordinal));
    }

    private static string Joined(string text, IEnumerable<string> needles)
    {
        var absent = needles.Where(n => !text.Contains(n, StringComparison.Ordinal)).ToList();
        return absent.Count == 0
            ? null!
            : string.Join("；", absent.Select(n => $"缺原文 `{n.Trim()}`"));
    }

    private static string Read(string root, string relative) =>
        File.ReadAllText(Path.Combine(root, relative)).Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string? _root;

    private static string? RepoRoot()
    {
        if (_root is not null)
        {
            return _root;
        }

        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Reactor.uwp")) &&
                Directory.Exists(Path.Combine(dir.FullName, "tests")))
            {
                _root = dir.FullName;
                return _root;
            }

            dir = dir.Parent;
        }

        return null;
    }
}
