using System;
using System.IO;
using Windows.Storage;

namespace UwpTemplateReactor;

/// <summary>
/// 语言覆盖诊断臂（默认关闭）。
///
/// 为什么不在 <c>Program.cs</c> 的顶级语句里做：<c>ApplicationData.Current</c> 在
/// <c>Application.Start</c> 之前的 static Main 阶段会抛（AppData 未就绪），整段静默跳过，
/// 表现为「marker 明明放了、界面语言纹丝不动」。所以挪到 <see cref="App"/> 构造函数——
/// 此时应用已激活、包上下文可用，且早于任何 Reactor 组件渲染与资源读取。
///
/// 开关：LocalFolder 下 <c>strings-locale.on</c> 的内容 = 语言标签（如 <c>en-US</c>）；
/// 空内容表示清空覆盖、回到系统语言（PrimaryLanguageOverride 是持久化的，必须能复位）。
/// 命中时把 override / languages / uiCulture 写进 <c>reactor-strings.log</c>，便于取证。
/// </summary>
internal static class LocaleProbe
{
    internal static void ApplyIfRequested()
    {
        string dir;
        try
        {
            dir = ApplicationData.Current.LocalFolder.Path;
        }
        catch
        {
            return; // 无 identity / 取不到 LocalFolder：不覆盖，按系统语言
        }

        var marker = Path.Combine(dir, "strings-locale.on");
        if (!File.Exists(marker)) return;

        var log = Path.Combine(dir, "reactor-strings.log");
        try
        {
            var forced = File.ReadAllText(marker).Trim();
            Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = forced;

            var report =
                $"dir='{dir}'\n" +
                $"forced='{forced}'\n" +
                $"override='{Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride}'\n" +
                $"languages='{string.Join(",", Windows.Globalization.ApplicationLanguages.Languages)}'\n" +
                $"uiCulture='{System.Globalization.CultureInfo.CurrentUICulture.Name}'\n" +
                DumpCandidates() +
                $"Strings.HomeItem='{Strings.HomeItem}'\n";

            File.WriteAllText(log, report);
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(log + ".err", ex.ToString()); } catch { }
        }
    }

    /// <summary>
    /// 把 PRI 里一个键的候选结构摊开：候选数、每个候选的语言限定符与值。
    /// 用来判断「语言没切过来」是候选缺失、限定符缺失，还是选取逻辑没生效。
    /// </summary>
    private static string DumpCandidates()
    {
        var sb = new System.Text.StringBuilder();
        try
        {
            var map = global::Windows.ApplicationModel.Resources.Core.ResourceManager.Current
                .MainResourceMap.GetSubtree("Resources");
            if (map is null)
            {
                sb.AppendLine("pri.map=null");
                return sb.ToString();
            }

            if (!map.TryGetValue("HomeItem/Content", out var named) || named is null)
            {
                sb.AppendLine("pri.named=未命中");
                return sb.ToString();
            }

            sb.AppendLine($"pri.candidates={named.Candidates.Count}");
            foreach (var candidate in named.Candidates)
            {
                var qualifiers = new System.Collections.Generic.List<string>();
                foreach (var q in candidate.Qualifiers)
                {
                    qualifiers.Add($"{q.QualifierName}={q.QualifierValue}");
                }
                sb.AppendLine($"  value='{candidate.ValueAsString}' quals=[{string.Join(",", qualifiers)}]");
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine($"pri.err={ex.GetType().Name} {ex.Message}");
        }
        return sb.ToString();
    }
}
