using System;
using System.Collections.Generic;
using System.IO;
using Reactor.Uwp.Internal;

namespace Reactor.Core.Tests;

/// <summary>
/// <c>NavigationView</c> 选中身份的回归测试：<b>身份 <-> 下标</b>的双向映射，
/// 以及两条受控通道合成一个落点的那一段优先级。
/// </summary>
/// <remarks>
/// <b>它守的是"身份"这件事本身。</b>控件项的 <c>Tag</c> 以前装的是下标，作者给的
/// <c>Tag</c> 被整条覆盖掉（<c>docs/parity/api-gap.md</c> §8 记的那条真空隙）。
/// 改成"控件 Tag = <c>data.Tag ?? data.Content</c>"之后，全部换算逻辑落进
/// <see cref="NavIdentity"/> 这个不碰 WinRT 的纯函数——所以这一族断言不需要 UWP
/// 运行时、不需要真机点击，能穷举。
/// <para>
/// 每一条健康断言旁边都留了"官方那一行"的出处（<c>Element.NavigationView.cs</c>），
/// 出错时先问官方怎么写的，再改我们的：<c>Resolve</c> 里"作者项优先于哨兵"、
/// "查不到就清空"、"设置项在 tag 通道报 <c>null</c>"这三条都是反直觉的，
/// 直觉上"顺手修好"的代价就是与官方行为分家。
/// </para>
/// </remarks>
internal static class NavIdentityTests
{
    public static void Run()
    {
        Program.Section("NavigationView / 身份与落点（NavIdentity）");

        KeyTruthTable();
        IndexOfTruthTable();
        ResolveTagChannel();
        ResolveIndexChannel();
        ReportKeyContract();
        SentinelMatchesOfficialSource();
    }

    private static readonly string[] Three = ["首页", "列表", "设置页"];

    // ── 1. 身份怎么拼 ───────────────────────────────────────────────

    private static void KeyTruthTable()
    {
        Program.Check(
            "给了 Tag 就用 Tag（官方 :406 的 data.Tag ?? data.Content）",
            NavIdentity.Key("home", "首页") == "home");

        Program.Check(
            "没给 Tag 用 Content 兜底",
            NavIdentity.Key(null, "首页") == "首页");

        Program.Check(
            "空串 Tag 也算给了（?? 只看 null，不做真假判断）",
            NavIdentity.Key(string.Empty, "首页") == string.Empty);

        Program.Check(
            "两条同文字、都没给 Tag → 同一个身份（官方键就是这么拼的，撞了只命中第一个）",
            NavIdentity.Key(null, "重复") == NavIdentity.Key(null, "重复"));
    }

    // ── 2. 身份 → 下标 ──────────────────────────────────────────────

    private static void IndexOfTruthTable()
    {
        Program.Check("命中第一个", NavIdentity.IndexOf(Three, "列表") == 1);
        Program.Check("第一项命中 0", NavIdentity.IndexOf(Three, "首页") == 0);
        Program.Check("最后一项命中末尾下标", NavIdentity.IndexOf(Three, "设置页") == 2);
        Program.Check("查不到是 -1", NavIdentity.IndexOf(Three, "不存在") == -1);
        Program.Check("身份为 null 是 -1（不是 0）", NavIdentity.IndexOf(Three, null) == -1);
        Program.Check("空表查不到", NavIdentity.IndexOf(Array.Empty<string>(), "首页") == -1);

        var duplicated = new[] { "同名", "同名", "别的" };
        Program.Check(
            "重复身份只认第一个（官方 FindItemByTag 同律：深度优先、命中即返回）",
            NavIdentity.IndexOf(duplicated, "同名") == 0);

        // 传进来的序列必须是"整棵 MenuItems（父项在前、子项紧随）接整棵 FooterMenuItems"。
        // 这条形状由 handler 侧那一份遍历保证，并由第二十六道钉住；这里钉的是
        // "按这个顺序给时，落点确实是官方的落点"。
        var spanning = new[] { "首页", "父项", "父项的子项", "底部项" };
        Program.Check(
            "子项紧随父项（前序深度优先，官方 :420-433 先比本节点再递归）",
            NavIdentity.IndexOf(spanning, "父项的子项") == 2);
        Program.Check(
            "底部项排在整棵 MenuItems 之后（官方 :290-292：menu 走完才走 footer）",
            NavIdentity.IndexOf(spanning, "底部项") == 3);
        Program.Check(
            "两族同名 → 上面那族赢，下面那个永远选不中（官方同律，不是我们的取舍）",
            NavIdentity.IndexOf(new[] { "关于", "别的", "关于" }, "关于") == 0);
        Program.Check(
            "分区标题不进序列：序列比集合短，序号 1 指的是第二个可选中项",
            NavIdentity.IndexOf(new[] { "首页", "子项" }, "子项") == 1);
    }

    // ── 3. tag 通道：受控身份 → 落点 ────────────────────────────────

    private static void ResolveTagChannel()
    {
        var resolved = NavIdentity.Resolve("列表", 0, Three);
        Program.Check(
            "tag 命中作者项 → Menu(该项下标)",
            resolved.Kind == NavTargetKind.Menu && resolved.Index == 1);

        Program.Check(
            "tag 通道赢过下标通道（下标声明的是 0，落点是 tag 指的 1）",
            resolved.Index != 0);

        var settings = NavIdentity.Resolve(NavIdentity.SettingsTag, 0, Three);
        Program.Check(
            "哨兵且没有作者项叫它 → Settings（官方 ApplyMenuAndSelection 的最后一档）",
            settings.Kind == NavTargetKind.Settings);

        Program.Check(
            "Settings 这一档没有下标（它不在 MenuItems 里，下标通道表达不了）",
            settings.Index == -1);

        // 官方 :288-293 的排序理由：哨兵遮不住真内容。
        var shadow = new[] { "首页", NavIdentity.SettingsTag };
        var authorWins = NavIdentity.Resolve(NavIdentity.SettingsTag, 0, shadow);
        Program.Check(
            "作者项正好叫哨兵 → 作者赢（落到 Menu(1)，不是 Settings）",
            authorWins.Kind == NavTargetKind.Menu && authorWins.Index == 1);

        var unknown = NavIdentity.Resolve("不存在", 1, Three);
        Program.Check(
            "tag 查不到 → 清空选中（官方 FindItemByTag 查不到就落到 null，不是“保持原样”）",
            unknown.Kind == NavTargetKind.Clear && unknown.Index == -1);
    }

    // ── 4. 下标通道：既有行为一格不许变 ────────────────────────────

    private static void ResolveIndexChannel()
    {
        var ok = NavIdentity.Resolve(null, 2, Three);
        Program.Check(
            "没写 tag → 按下标寻址",
            ok.Kind == NavTargetKind.Menu && ok.Index == 2);

        Program.Check(
            "默认值 0 落在第一项（这一条保证既有示例不用改代码）",
            NavIdentity.Resolve(null, 0, Three).Index == 0);

        Program.Check(
            "-1 是“清空”，合法值",
            NavIdentity.Resolve(null, -1, Three).Kind == NavTargetKind.Clear);

        Program.Check(
            "越界（== 条目数）不下发",
            NavIdentity.Resolve(null, Three.Length, Three).Kind == NavTargetKind.OutOfRange);

        Program.Check(
            "小于 -1 也是越界，不是清空（SelectionPolicy：控件会把这写入整条 undo）",
            NavIdentity.Resolve(null, -2, Three).Kind == NavTargetKind.OutOfRange);

        Program.Check(
            "空菜单里下标 0 是越界（不是 Menu(0)）",
            NavIdentity.Resolve(null, 0, Array.Empty<string>()).Kind == NavTargetKind.OutOfRange);
    }

    // ── 5. 事件侧：设置项这一发报什么 ──────────────────────────────

    private static void ReportKeyContract()
    {
        Program.Check(
            "选中设置项 → tag 通道报 null（官方“has always reported null for settings”的既有契约）",
            NavIdentity.ReportKey(isSettings: true, containerKey: null) is null);

        Program.Check(
            "容器上就算挂着 Tag 也不报（哨兵不外泄，区分交给 OnSettingsSelected）",
            NavIdentity.ReportKey(isSettings: true, containerKey: NavIdentity.SettingsTag) is null);

        Program.Check(
            "普通项原样报身份",
            NavIdentity.ReportKey(isSettings: false, containerKey: "列表") == "列表");

        Program.Check(
            "取消选中（容器为 null）报 null",
            NavIdentity.ReportKey(isSettings: false, containerKey: null) is null);
    }

    // ── 6. 哨兵串与官方逐字一致（能取到官方源码就当场比） ──────────

    /// <remarks>
    /// <b>为什么要拿真源码比一次。</b>这个串是两条通道之间的暗号：官方
    /// <c>WithNavigation</c> 按它把"选中设置项"翻成"走 settingsRoute"，
    /// 我们将来接同样的映射时靠同一个串才对得上。抄错一个字符的代价不会出现在
    /// 我们的测试里，只会出现在"同一段代码迁到官方就跑不通"的那一刻。
    /// <para>
    /// 官方 clone 不在本仓库里（<c>reference-official-upstream</c>），路径按
    /// 同级目录推，取不到就明确报"跳过"——<b>不许把跳过算成通过</b>。
    /// </para>
    /// </remarks>
    private static void SentinelMatchesOfficialSource()
    {
        var candidates = new List<string>();
        var fromEnv = Environment.GetEnvironmentVariable("OFFICIAL_REACTOR");
        if (!string.IsNullOrEmpty(fromEnv))
        {
            candidates.Add(Path.Combine(fromEnv!, "src", "Reactor", "Core", "Element.cs"));
        }

        for (var up = new DirectoryInfo(Directory.GetCurrentDirectory());
             up is not null && up.Parent is not null;
             up = up.Parent)
        {
            candidates.Add(Path.Combine(
                up.Parent.FullName, "microsoft-ui-reactor", "src", "Reactor", "Core", "Element.cs"));
        }

        foreach (var path in candidates)
        {
            if (!File.Exists(path))
            {
                continue;
            }

            var text = File.ReadAllText(path);
            Program.Check(
                $"哨兵串与官方源码逐字一致（{path}）",
                text.Contains($"\"{NavIdentity.SettingsTag}\"", StringComparison.Ordinal),
                "官方那侧的串变了（或我们的串本来就不等于它）——两条通道的暗号就此分家");
            return;
        }

        Program.Check(
            "哨兵串与官方源码逐字一致（跳过：本机取不到 microsoft-ui-reactor）",
            false,
            "跳过不等于通过。设置 OFFICIAL_REACTOR 指向官方 clone 即可兑现这一条。");
    }
}
