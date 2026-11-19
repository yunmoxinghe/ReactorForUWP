#!/usr/bin/env python3
"""D 组：把 ILC --map / --metadatalog 报告拆成类型级体积归因表。

输入：artifacts/d-group/<variant>/ 下的 *.map.xml / *.metadata.csv / publish/*.exe
输出：artifacts/d-group/report.md + report.json

分类口径（按 ILC 符号名的程序集前缀，名字里的 '.' 被 '_' 替换）：
  WinRT 投影/ABI : Microsoft_Windows_SDK_NET / Microsoft_Windows_UI_Xaml / WinRT_Runtime / ABI_
  XAML/WinUI2    : Microsoft_UI_* （Microsoft.UI.Xaml.Projection、Microsoft.UI.Xaml）
  CommunityToolkit
  BCL/运行时     : S_P_CoreLib / System_* / Microsoft_Extensions_* / Microsoft_Win32_*
  Reactor 框架   : Reactor_*
  样例 App       : UwpTemplateReactor*
  运行时全局段   : __embedded / _stacktrace / __Frozen / __type_to ... 等无程序集归属
"""
import csv
import json
import os
import re
import struct
import sys
import xml.etree.ElementTree as ET
from collections import Counter, defaultdict

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DG = os.path.join(ROOT, 'artifacts', 'd-group')

VARIANTS = {
    'R0-baseline': '基线（P0 版，--scanreflection 开，--stacktracedata 开）',
    'R1-nostack': 'StackTraceSupport=false',
    'R2-foldall': 'IlcFoldIdenticalMethodBodies=true',
    'R3-sizeopt': 'OptimizationPreference=Size（--Os + --dehydrate）',
    'R4-noscan': 'IlcScanReflection=false（下界，功能不全）',
    'R5-size-fold': 'Size + IlcFoldIdenticalMethodBodies=true（兼容性中性组合）',
    'R6-size-nostack': 'Size + StackTraceSupport=false（失去栈回溯）',
    'R7-size-noscan': 'Size + IlcScanReflection=false（纯下界，功能不全）',
}

# 前缀剥除：把 ILC 的修饰符号还原成「程序集_类型」形态，才能按程序集归类。
STRIP = [
    '__GenericDict_', '__GenericInstance_', '__InterfaceDispatchMap_',
    '__SealedVTable_', '__GetNonGCStaticBase_', '__fatpointer_',
    '__readonlydata_', '__ehinfo_', '__writableData', '__pinvoke_',
    'unbox_', '_associatedData_', '__exact_method_instantiations',
    '??_7Boxed_', '??_7', '?__GCSTATICS@', '?__NONGCSTATICS@',
]

CAT_PATTERNS = [
    # 先判 XAML：Microsoft.Windows.UI.Xaml / Windows.UI.Xaml 是 XAML 的 WinRT 投影，
    # 单列出来才能回答「主题/资源字典/按名激活是否真的要求这些类型」。
    ('XAML/WinUI',     re.compile(r'^(Microsoft_Windows_UI_Xaml|Windows_UI_Xaml|Microsoft_UI_|WinUI)')),
    ('WinRT 投影/ABI',  re.compile(r'^(Microsoft_Windows_SDK_NET|WinRT_Runtime|ABI_|Windows_)')),
    ('CommunityToolkit', re.compile(r'^CommunityToolkit_')),
    ('BCL/运行时',      re.compile(r'^(S_P_CoreLib|System_|Microsoft_Extensions_|Microsoft_Win32_|Internal_)')),
    ('Reactor 框架',    re.compile(r'^Reactor_')),
    ('样例 App',        re.compile(r'^UwpTemplateReactor')),
]

GLOBAL_PREFIXES = (
    '__embedded_', '__type_to_', '__method_to_', '__field_to_', '__array_type_map',
    '__ptr_type_map', '__byref_type_map', '__fnptr_type_map', '__nativelayoutinfo',
    '_stacktrace_', '__generic_types_hashtable', '__generic_methods_hashtable',
    '__gvm_table', '__interface_gvm_table', '__GenericMethodsTemplateMap',
    '__GenericTypesTemplateMap', '_StaticsInfoHashtableNode', '__VirtualInvokeMap',
    '__FrozenSegmentStart', '__ThreadStaticRegion', '__typemanager_indirection',
    '__InterfaceDispatchCellSection', '__module_initializers', '__ReadyToRunHeader',
    '__EagerCctor', '__Module', '_rsrc', 'g_compiler', '__THREADSTATIC',
    '__GCStaticEEType_', '__external_', '__exact_method', '__GenericVariance',
    'tls_', '__RuntimeMethodHandle_', '__Region', 'Region ',
)

BUCKETS = {
    '代码（方法体）': {'MethodCode', 'UnboxingStub', 'TentativeMethod', 'TentativeInstanceMethod',
                  'ReadyToRunHelper', 'MethodExceptionHandlingInfo', 'MethodReadOnlyData',
                  'FatFunctionPointer', 'AddressTakenMethod', 'PInvokeMethodFixup',
                  'PInvokeModuleFixup', 'MethodAssociatedData'},
    '类型元数据（EEType/vtable）': {'ConstructedEEType', 'EEType', 'MetadataEEType',
                   'ReflectionVisibleGenericDefinitionEEType', 'ReflectionInvisibleGenericDefinitionEEType',
                   'CanonicalDefinitionEEType', 'GCStaticEEType', 'InterfaceDispatchMap',
                   'SealedVTable', 'GenericVariance'},
    '泛型字典/闭合实例': {'TypeGenericDictionary', 'MethodGenericDictionary', 'GenericComposition',
                 'ReadyToRunGenericLookupFromType', 'ReadyToRunGenericLookupFromDictionary',
                 'GenericTypesHashtable', 'GenericMethodsHashtable',
                 'GenericVirtualMethodTable', 'InterfaceGenericVirtualMethodTable',
                 'GenericMethodsTemplateMap', 'GenericTypesTemplateMap',
                 'ExactMethodInstantiations'},
    '反射元数据段': {'Metadata', 'TypeMetadataMap', 'ClassConstructorContextMap',
               'ReflectionInvokeMap', 'ReflectionFieldMap', 'ArrayMap', 'PointerTypeMap',
               'ByRefTypeMap', 'FunctionPointerMap', 'DelegateMarshallingStubMap',
               'StructMarshallingStubMap', 'NativeLayoutInfo', 'ReflectionVirtualInvokeMap',
               'TypeManagerIndirection', 'ModulesSection', 'TlsRoot', 'RuntimeMethodHandle'},
    '栈回溯映射': {'StackTraceMethodMapping'},
    '静态/冻结数据': {'GCStatics', 'NonGCStatics', 'GCStaticsPreInitData', 'WritableData',
               'ArrayOfFrozenObjects', 'ArrayOfEmbeddedPointers', 'ArrayOfEmbeddedData',
               'FieldRvaData', 'ObjectData', 'Blob', 'RuntimeConfigurationBlob',
               'ExternalReferencesTable', 'InterfaceDispatchCellSection'},
    'GC / 调试辅助': {'GCInfo', 'TypeThreadStaticIndex'},
    '脱水数据（--dehydrate）': {'DehydratedData'},
}
TAG2BUCKET = {t: b for b, ts in BUCKETS.items() for t in ts}


def categorize(name):
    """返回主类目；全局段返回 '运行时全局段'。"""
    if not name:
        return '运行时全局段'
    s = name
    for p in STRIP:
        if s.startswith(p):
            s = s[len(p):]
            break
    if name.startswith(GLOBAL_PREFIXES):
        return '运行时全局段'
    for cat, pat in CAT_PATTERNS:
        if pat.match(s):
            return cat
    if s.startswith('__') or s.startswith('_') or s.startswith('?'):
        return '运行时全局段'
    return '其它'


def load_map(path):
    """返回 (总长, {bucket: [bytes,count]}, {cat: {bucket: [bytes,count]}}, 细节统计)。"""
    root = ET.parse(path).getroot()
    total = 0
    by_bucket = defaultdict(lambda: [0, 0])
    by_cat_bucket = defaultdict(lambda: [0, 0])
    by_tag = defaultdict(lambda: [0, 0])
    eetype = []
    methodcode = []
    for n in root:
        tag = n.tag
        ln = int(n.get('Length', '0') or 0)
        name = n.get('Name', '') or ''
        total += ln
        bucket = TAG2BUCKET.get(tag, '其它')
        cat = categorize(name)
        by_bucket[bucket][0] += ln; by_bucket[bucket][1] += 1
        by_cat_bucket[(cat, bucket)][0] += ln; by_cat_bucket[(cat, bucket)][1] += 1
        by_tag[tag][0] += ln; by_tag[tag][1] += 1
        if tag == 'ConstructedEEType':
            eetype.append((name, ln))
        elif tag == 'MethodCode':
            methodcode.append((name, ln))
    detail = analyze_eetype(eetype, methodcode)
    return {
        'total': total,
        'bucket': dict(by_bucket),
        'cat_bucket': {f'{c}|{b}': v for (c, b), v in by_cat_bucket.items()},
        'tag': dict(by_tag),
        'detail': detail,
    }


def analyze_eetype(eetype, methodcode):
    """区分：闭合泛型实例 / 非泛型；并按类目统计。"""
    closed = [(n, l) for n, l in eetype if '<' in n]
    closed_by_cat = Counter()
    closed_bytes = Counter()
    for n, l in closed:
        c = categorize(n); closed_by_cat[c] += 1; closed_bytes[c] += l
    all_by_cat = Counter(); all_bytes = Counter()
    for n, l in eetype:
        c = categorize(n); all_by_cat[c] += 1; all_bytes[c] += l

    # 顶级泛型定义族（去掉实参后的名字），看是谁在制造闭合实例。
    fam = Counter(); fam_bytes = Counter()
    for n, l in closed:
        base = re.sub(r'<.*$', '', n)
        base = base.replace('??_7Boxed_', '').replace('??_7', '')
        fam[base] += 1; fam_bytes[base] += l

    # 有自身方法实现的类型 vs 只有元数据的类型（按 MethodCode 的类型前缀精确匹配）
    mc_types = set()
    for n, _ in methodcode:
        mc_types.add(n.split('____', 1)[0])
        mc_types.add(re.sub(r'<.*$', '', n.split('____', 1)[0]))
    has_code = 0; no_code = 0; has_code_bytes = 0
    for n, l in eetype:
        t = n.replace('??_7Boxed_', '').replace('??_7', '').replace('@@6B@', '')
        t = re.sub(r'<.*$', '', t)
        if t in mc_types:
            has_code += 1; has_code_bytes += l
        else:
            no_code += 1
    return {
        'eetype_count': len(eetype), 'closed_generic': len(closed),
        'closed_generic_bytes': sum(l for _, l in closed),
        'nongeneric': len(eetype) - len(closed),
        'abi_vtable': sum('ABI' in n for n, _ in eetype),
        'boxed': sum('Boxed' in n for n, _ in eetype),
        'all_by_cat': dict(all_by_cat), 'all_bytes': dict(all_bytes),
        'closed_by_cat': dict(closed_by_cat), 'closed_bytes': dict(closed_bytes),
        'top_generic_families': [[k, v, fam_bytes[k]] for k, v in fam.most_common(15)],
        'eetype_with_own_methodcode': has_code,
        'eetype_with_own_methodcode_bytes': has_code_bytes,
        'eetype_metadata_only': no_code,
        'methodcode_count': len(methodcode),
    }


def categorize_metadata(name):
    """metadata.csv 里的名字是 .NET 全名（带点），与 map.xml 的下划线符号名不同。"""
    if name.startswith('!!') or name.startswith('<') or not name:
        return '其它（泛型签名/空名）'
    if name.startswith('Microsoft.UI.Reactor') or 'Reactor.' in name or name.startswith('Reactor'):
        return 'Reactor 框架'
    if name.startswith(('CommunityToolkit', 'Microsoft.Toolkit')):
        return 'CommunityToolkit'
    if 'Xaml' in name[:80] or name.startswith('Microsoft.UI.'):
        return 'XAML/WinUI'
    if name.startswith(('Microsoft.Windows.SDK.NET', 'Microsoft.Windows.UI.Xaml',
                        'Windows.', 'ABI.', 'WinRT.', 'Microsoft.Windows.')) or 'WinRT' in name[:40]:
        return 'WinRT 投影/ABI'
    if name.startswith(('System.', 'Microsoft.Extensions.', 'Microsoft.Win32.',
                        'Internal.', 'Microsoft.Extensions.')):
        return 'BCL/运行时'
    return '其它（泛型签名/空名）'


def metadata_set(path):
    names = set()
    with open(path, encoding='utf-8-sig', newline='') as f:
        rd = csv.reader(f)
        next(rd, None)
        for row in rd:
            if len(row) >= 3:
                # ILC 把 Name 又包了一层字面引号： "System.Void  (...)"
                names.add(row[2].strip().strip('"').strip())
    return names


def metadata_names(names):
    by = Counter()
    for n in names:
        by[categorize_metadata(n)] += 1
    return {'unique': len(names), 'by_cat': dict(by)}


def pe_sections(path):
    with open(path, 'rb') as f:
        data = f.read()
    pe = struct.unpack_from('<I', data, 0x3c)[0]
    if data[pe:pe+4] != b'PE\0\0':
        return {}
    nsec = struct.unpack_from('<H', data, pe + 6)[0]
    optsz = struct.unpack_from('<H', data, pe + 20)[0]
    off = pe + 24 + optsz
    out = {}
    for i in range(nsec):
        o = off + 40 * i
        nm = data[o:o+8].rstrip(b'\0').decode('ascii', 'replace')
        vsz = struct.unpack_from('<I', data, o + 8)[0]
        rsz = struct.unpack_from('<I', data, o + 16)[0]
        out[nm] = {'virtual': vsz, 'raw': rsz}
    return {'size': len(data), 'sections': out}


def fmt(n):
    return f'{n:,}'


def main():
    reports = {}
    meta_sets = {}
    for v in VARIANTS:
        d = os.path.join(DG, v)
        maps = [os.path.join(d, f) for f in os.listdir(d) if f.endswith('.map.xml')] if os.path.isdir(d) else []
        if not maps:
            print(f'跳过 {v}：无 map.xml', file=sys.stderr)
            continue
        r = load_map(maps[0])
        metas = [os.path.join(d, f) for f in os.listdir(d) if f.endswith('.metadata.csv')]
        if metas:
            meta_sets[v] = metadata_set(metas[0])
            r['metadata'] = metadata_names(meta_sets[v])
        exes = [os.path.join(d, 'publish', f) for f in os.listdir(os.path.join(d, 'publish'))
                if f.endswith('.exe') and not f.startswith(('createdump', 'Reactor.Xaml.Cli'))]
        if exes:
            r['pe'] = pe_sections(exes[0])
        reports[v] = r
        print(f'{v}: map总长 {fmt(r["total"])}  EEType {fmt(r["detail"]["eetype_count"])}'
              f'  MethodCode {fmt(r["detail"]["methodcode_count"])}')

    official = r'C:\Program Files\WindowsApps\28AE62C8.FurryXiyi.UWPTemplate_4.0.1.0_x64__x6xj4k7rkz5f4\UWPTemplate\UWPTemplate.exe'
    if os.path.exists(official):
        reports['O0-official-installed'] = {'pe': pe_sections(official),
                                            'note': '已注册官方包，仅能做 PE 节级比较；本机无法重编官方 XAML 模板（缺 VS XAML 编译器）'}

    # 中间产物被清理后不要覆盖已有的完整报告：先跑 d-group-aot.ps1 重建 map/metadata。
    if len(reports) < 3:
        print('map.xml 不足，未覆盖已有 report.md/report.json；请先运行 tools/d-group-aot.ps1',
              file=sys.stderr)
        return

    with open(os.path.join(DG, 'report.json'), 'w', encoding='utf-8') as f:
        json.dump(reports, f, ensure_ascii=False, indent=2)

    lines = ['# D 组：Native AOT 体积归因（ILC map / metadata）', '']
    lines += ['## 1. 各变体对象总长与 exe', '',
              '| 变体 | exe (B) | map 对象总长 (B) | EEType | 闭合泛型 EEType | MethodCode |',
              '|---|---:|---:|---:|---:|---:|']
    for v, desc in VARIANTS.items():
        if v not in reports: continue
        r = reports[v]; d = r['detail']
        exe = r.get('pe', {}).get('size', 0)
        lines.append(f'| {v} | {fmt(exe)} | {fmt(r["total"])} | {fmt(d["eetype_count"])} | '
                     f'{fmt(d["closed_generic"])} ({d["closed_generic"]*100//max(d["eetype_count"],1)}%) | '
                     f'{fmt(d["methodcode_count"])} |')
    lines += ['', '> map 的 Length 是链接器对象大小之和，与 exe 文件大小不是同一口径（后者含 PE 头/对齐/资源）。', '']

    if 'R0-baseline' in reports:
        r = reports['R0-baseline']
        lines += ['## 2. 基线按「对象性质」分桶', '',
                  '| 桶 | 对象数 | 字节 | 占 map 总长 |', '|---|---:|---:|---:|']
        for b, (ln, cnt) in sorted(r['bucket'].items(), key=lambda x: -x[1][0]):
            lines.append(f'| {b} | {fmt(cnt)} | {fmt(ln)} | {ln*100/r["total"]:.1f}% |')
        lines += ['', '## 3. 基线按「类型来源 × 对象性质」归因（字节）', '']
        cats = [c for c, _ in CAT_PATTERNS] + ['运行时全局段', '其它']
        bks = sorted(r['bucket'], key=lambda b: -r['bucket'][b][0])
        lines.append('| 类型来源 | ' + ' | '.join(bks) + ' | 合计 |')
        lines.append('|---' * (len(bks) + 2) + '|')
        for c in cats:
            row = []
            for b in bks:
                row.append(r['cat_bucket'].get(f'{c}|{b}', [0, 0])[0])
            lines.append(f'| {c} | ' + ' | '.join(fmt(x) for x in row) + f' | {fmt(sum(row))} |')
        lines += ['']

        d = r['detail']
        lines += ['## 4. 34,430 个 ConstructedEEType 的三分法', '',
                  '| 判据 | 数量 | 字节 | 说明 |', '|---|---:|---:|---|',
                  f'| 含 `<` 的闭合泛型实例 | {fmt(d["closed_generic"])} | {fmt(d["closed_generic_bytes"])} | 泛型实例化间接带入，主体不是框架自有类型 |',
                  f'| 非泛型 EEType | {fmt(d["nongeneric"])} | — | 具体类型 / vtable |',
                  f'| 其中含 `ABI` | {fmt(d["abi_vtable"])} | — | WinRT ABI vtable |',
                  f'| 其中 `Boxed_` | {fmt(d["boxed"])} | — | 值类型装箱 EEType |',
                  f'| 有同名 MethodCode 前缀 | {fmt(d["eetype_with_own_methodcode"])} | {fmt(d["eetype_with_own_methodcode_bytes"])} | 需要生成方法实现 |',
                  f'| 仅有元数据 | {fmt(d["eetype_metadata_only"])} | — | 反射/ABI/接口调度所需，不含自有方法体 |', '']
        lines += ['### 4.1 闭合泛型按类型来源', '', '| 来源 | 数量 | 字节 |', '|---|---:|---:|']
        for c, n in sorted(d['closed_by_cat'].items(), key=lambda x: -x[1]):
            lines.append(f'| {c} | {fmt(n)} | {fmt(d["closed_bytes"].get(c,0))} |')
        lines += ['', '### 4.2 制造闭合实例最多的泛型定义族（前 15）', '',
                  '| 定义 | 实例数 | 字节 |', '|---|---:|---:|']
        for k, cnt, by in d['top_generic_families']:
            lines.append(f'| `{k[:110]}` | {fmt(cnt)} | {fmt(by)} |')
        lines += ['']

    # 差分表
    if 'R0-baseline' in reports:
        base = reports['R0-baseline']
        lines += ['## 5. 单变量差分（相对基线，按桶）', '',
                  '| 变体 | 桶 | Δ字节 | Δ对象数 |', '|---|---|---:|---:|']
        for v in [x for x in VARIANTS if x != 'R0-baseline']:
            if v not in reports: continue
            r = reports[v]
            for b in sorted(base['bucket'], key=lambda b: -abs(r['bucket'].get(b,[0,0])[0] - base['bucket'][b][0]))[:6]:
                db = r['bucket'].get(b, [0, 0])[0] - base['bucket'][b][0]
                dc = r['bucket'].get(b, [0, 0])[1] - base['bucket'][b][1]
                lines.append(f'| {v} | {b} | {db:+,} | {dc:+,} |')
        lines += ['', '## 6. 反射扫描关闭（R4）后按类型来源的减少量（上界）', '']
        if 'R4-noscan' in reports:
            r4 = reports['R4-noscan']
            lines.append('| 来源 | 基线字节 | R4 字节 | Δ字节 |')
            lines.append('|---|---:|---:|---:|')
            for c in [x for x, _ in CAT_PATTERNS] + ['运行时全局段', '其它']:
                b0 = sum(v[0] for (cc, b), v in
                         [(k.split('|'), vv) for k, vv in base['cat_bucket'].items()] if cc == c)
                b1 = sum(v[0] for (cc, b), v in
                         [(k.split('|'), vv) for k, vv in r4['cat_bucket'].items()] if cc == c)
                lines.append(f'| {c} | {fmt(b0)} | {fmt(b1)} | {b1-b0:+,} |')
        lines += ['', '## 7. metadata.csv 唯一名称（反射可见类型面）', '']
        for v in VARIANTS:
            if v in reports and 'metadata' in reports[v]:
                m = reports[v]['metadata']
                lines.append(f'- {v}: {fmt(m["unique"])} 个唯一名称；分布 {m["by_cat"]}')
        if 'R0-baseline' in meta_sets and 'R4-noscan' in meta_sets:
            lost = meta_sets['R0-baseline'] - meta_sets['R4-noscan']
            lc = Counter(categorize_metadata(n) for n in lost)
            lines += ['', '### 7.1 关闭 --scanreflection 后消失的唯一名称（上界，含功能必需项）', '',
                      f'共 {fmt(len(lost))} 个：', '', '| 类别 | 数量 |', '|---|---:|']
            for c, n in lc.most_common():
                lines.append(f'| {c} | {fmt(n)} |')
        if 'R0-baseline' in meta_sets and 'R3-sizeopt' in meta_sets:
            a, b = meta_sets['R0-baseline'], meta_sets['R3-sizeopt']
            lines += ['', '### 7.2 兼容性旁证：--Os / --dehydrate 是否改变反射可见类型面', '',
                      f'- 基线 {fmt(len(a))} 个 / Size 变体 {fmt(len(b))} 个；'
                      f'交集 {fmt(len(a & b))}；'
                      f'仅基线有 {fmt(len(a-b))}；仅 Size 有 {fmt(len(b-a))}。',
                      '- 若交集接近全集，说明「体积优化」没有削掉 XAML 按名激活 / WinRT 反射所需的类型名。']
        lines += ['', '## 8. PE 节对比（官方包为已安装二进制，本机无法重编其 XAML）', '',
                  '| 变体 | exe | .text | .rdata | .data | .pdata | .reloc |',
                  '|---|---:|---:|---:|---:|---:|---:|']
        for v, r in reports.items():
            if 'pe' not in r: continue
            pe = r['pe']; s = pe['sections']
            g = lambda k: s.get(k, {}).get('raw', 0)
            lines.append(f'| {v} | {fmt(pe["size"])} | {fmt(g(".text"))} | {fmt(g(".rdata"))} | '
                         f'{fmt(g(".data"))} | {fmt(g(".pdata"))} | {fmt(g(".reloc"))} |')
        if 'O0-official-installed' in reports and 'R0-baseline' in reports:
            o = reports['O0-official-installed']['pe']['sections']
            b = reports['R0-baseline']['pe']['sections']
            lines += ['', '官方 vs 基线节差（基线 − 官方）：' + ', '.join(
                f'{k} {b.get(k,{}).get("raw",0) - o.get(k,{}).get("raw",0):+,}'
                for k in ['.text', '.rdata', '.data', '.pdata', '.reloc']) + '。']
        lines += ['']

    with open(os.path.join(DG, 'report.md'), 'w', encoding='utf-8') as f:
        f.write('\n'.join(lines))
    print('写出', os.path.join(DG, 'report.md'))


if __name__ == '__main__':
    main()
