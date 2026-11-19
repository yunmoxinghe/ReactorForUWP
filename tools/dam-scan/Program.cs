using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

// 扫描 -r: 列表里的托管程序集，统计与裁剪/AOT 相关的自定义特性。
// 用法：damscan <ilc.rsp路径> <输出csv>
class Program
{
    static string TypeName(MetadataReader md, EntityHandle h)
    {
        try
        {
            if (h.Kind == HandleKind.TypeReference)
            {
                var tr = md.GetTypeReference((TypeReferenceHandle)h);
                return md.GetString(tr.Namespace) + "." + md.GetString(tr.Name);
            }
            if (h.Kind == HandleKind.TypeDefinition)
            {
                var td = md.GetTypeDefinition((TypeDefinitionHandle)h);
                return md.GetString(td.Namespace) + "." + md.GetString(td.Name);
            }
        }
        catch { }
        return "?";
    }

    static string AttrName(MetadataReader md, CustomAttribute ca)
    {
        try
        {
            if (ca.Constructor.Kind == HandleKind.MemberReference)
            {
                var mr = md.GetMemberReference((MemberReferenceHandle)ca.Constructor);
                return TypeName(md, mr.Parent);
            }
            if (ca.Constructor.Kind == HandleKind.MethodDefinition)
            {
                var mdf = md.GetMethodDefinition((MethodDefinitionHandle)ca.Constructor);
                return TypeName(md, mdf.GetDeclaringType());
            }
        }
        catch { }
        return "?";
    }

    static int? DamValue(MetadataReader md, CustomAttribute ca)
    {
        try
        {
            var br = md.GetBlobReader(ca.Value);
            if (br.RemainingBytes < 6) return null;
            br.ReadUInt16();              // prolog 0x0001
            return br.ReadInt32();        // DynamicallyAccessedMemberTypes
        }
        catch { return null; }
    }

    static readonly (string Name, int Value)[] Named = Enum
        .GetValues<System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes>()
        .Select(e => (e.ToString(), Convert.ToInt32(e)))
        .Where(x => x.Item2 > 0 && x.Item2 != -1)
        .OrderByDescending(x => x.Item2)
        .ToArray();

    static string DecodeDam(int v)
    {
        if (v == -1) return "All";
        int rest = v; var parts = new List<string>();
        foreach (var (name, value) in Named)
        {
            if (value != 0 && (rest & value) == value)
            {
                parts.Add(name);
                rest &= ~value;
            }
        }
        if (rest != 0) parts.Add($"0x{rest:X}");
        return string.Join("|", parts);
    }

    static void Main(string[] args)
    {
        var refs = File.ReadAllLines(args[0])
            .Where(l => l.StartsWith("-r:", StringComparison.Ordinal))
            .Select(l => l.Substring(3).Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var of = new StreamWriter(args[1], false, System.Text.Encoding.UTF8);
        of.WriteLine("Assembly,Attribute,Count,DecodedDAM");
        var grand = new Dictionary<string, long>();
        foreach (var path in refs)
        {
            if (!File.Exists(path)) continue;
            try
            {
                using var fs = File.OpenRead(path);
                using var pe = new PEReader(fs);
                if (!pe.HasMetadata) continue;
                var md = pe.GetMetadataReader();
                var counts = new Dictionary<string, int>();
                var damValues = new List<int>();
                foreach (var h in md.CustomAttributes)
                {
                    var ca = md.GetCustomAttribute(h);
                    var n = AttrName(md, ca);
                    var shortN = n.Split('.').Last();
                    if (shortN == "DynamicallyAccessedMembersAttribute" ||
                        shortN == "DynamicDependencyAttribute" ||
                        shortN == "RequiresUnreferencedCodeAttribute" ||
                        shortN == "RequiresDynamicCodeAttribute" ||
                        shortN == "UnconditionalSuppressMessageAttribute" ||
                        shortN == "FeatureGuardAttribute" ||
                        shortN == "DynamicallyAccessedMembers" ||
                        shortN == "DynamicDependency")
                    {
                        counts[shortN] = counts.GetValueOrDefault(shortN) + 1;
                        if (shortN.StartsWith("DynamicallyAccessedMembers"))
                        {
                            var v = DamValue(md, ca);
                            if (v.HasValue) damValues.Add(v.Value);
                        }
                    }
                }
                string asm = Path.GetFileName(path);
                foreach (var g in damValues.GroupBy(v => v).OrderByDescending(g => g.Count()))
                    of.WriteLine($"{asm},DAM_VALUE_0x{g.Key:X8},{g.Count()},\"{DecodeDam(g.Key)}\"");
                if (counts.Count == 0) continue;
                foreach (var kv in counts.OrderByDescending(x => x.Value))
                {
                    grand[kv.Key] = grand.GetValueOrDefault(kv.Key) + kv.Value;
                    string extra = kv.Key.StartsWith("DynamicallyAccessedMembers")
                        ? $"\"All={damValues.Count(v => v == -1)}; 见 DAM_VALUE 行\""
                        : "";
                    of.WriteLine($"{asm},{kv.Key},{kv.Value},{extra}");
                }
            }
            catch (Exception e)
            {
                of.WriteLine($"{Path.GetFileName(path)},ERROR,0,{e.GetType().Name}");
            }
        }
        foreach (var kv in grand.OrderByDescending(x => x.Value))
            of.WriteLine($"TOTAL,{kv.Key},{kv.Value},");
        of.Close();
        Console.WriteLine($"扫描 {refs.Count} 个程序集 -> {args[1]}");
    }
}
