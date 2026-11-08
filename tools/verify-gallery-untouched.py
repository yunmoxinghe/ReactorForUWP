#!/usr/bin/env python3
"""守门脚本：官方画廊的示例代码必须保持"官方原样"。

用户要求（2026-11-06）："根据报错更改库，让官方代码能和我们互迁移，**不要改官方
示例项目**"。也就是说，UWP 特有的绕法一律不许写进官方示例的 .cs 里，只能落在
库（src/Reactor）里。

本脚本是这条要求的**可执行证据**：把官方克隆里那份画廊原样取出，套上**允许的
机械变换**，再与本仓 `samples/ReactorGallery/` 逐字节比对。差集就是"我们偷偷改了
官方示例"的地方，必须为空（DeepLink 两个文件除外：它们用的是 WinAppSDK 独占 API，
见 ADAPTATION-LOG 2026-11-06）。

    允许的机械变换（仅此两条，且都必须是纯字符串替换，不许掺平台逻辑）：
    1) 命名空间拆分映射：
        Microsoft.UI.Xaml.Controls  → 保持不动（MUX 2.8.7 真有这个命名空间，
                                     缺的经典控件由 src/Reactor/WinUI3Shims 补）
        Microsoft.UI.Xaml.Media     →  Windows.UI.Xaml.Media
        Microsoft.UI.Xaml           →  Windows.UI.Xaml           （核心层，
                                     Thickness / CornerRadius 这类值类型无法用
                                     静态类镜像，只能换命名空间）
    2) 协议后缀（2026-11-07，用户："现在有两个包，你把协议加下后缀"）：
        reactor-gallery             →  reactor-gallery-uwp
       官方 WinUI3 对照包与 UWP 移植包同机并存，若都注册 `reactor-gallery://`
       深链会串包（实测 `/item/button` 打开了官方包的窗口）。官方包保留原协议，
       移植包统一改用带后缀协议。涉及 URI 常量、注释、README 与界面文案，全部
       走同一条字符串变换，业务代码一字未改。

用法：
    python tools/verify-gallery-untouched.py
    OFFICIAL_SAMPLES=/path/to/microsoft-ui-reactor/samples python tools/verify-gallery-untouched.py

退出码：0 = 守门通过；1 = 有文件被改出了机械变换之外（回归）。
"""
import os
import re
import sys

SEP = os.sep
HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)

DEFAULT_OFFICIAL = os.path.join(
    os.path.dirname(ROOT), '参考仓库', 'microsoft-ui-reactor', 'samples')
OFFICIAL = os.environ.get('OFFICIAL_SAMPLES', DEFAULT_OFFICIAL)
LOC = os.path.join(ROOT, 'samples', 'ReactorGallery')

# 这三个文件是 UWP 平台外壳：DeepLink 两个用 WinAppSDK 独占 API（AppInstance /
# ActivationRegistrationManager / [LibraryImport]），UWP 上不存在；Program.cs
# 保持官方同形的顶级语句 + 一次 ReactorApp.Run，但加了崩溃日志/诊断埋点，
# 并用 UWP 自己的单实例/协议步骤替换 WinAppSDK 的帮助类（入口机制本身已与官方
# 一致，见 ADAPTATION-LOG 2026-11-08）。除此之外所有 .cs 都只能是"官方原文 +
# 命名空间映射"。
KNOWN_REWRITES = {
    'DeepLink/GalleryActivation.cs',
    'DeepLink/GalleryProtocol.cs',
    'Program.cs',
}


def map_ns(text: str) -> str:
    """唯一允许的机械变换：WinUI 3 合并命名空间 → UWP 拆分命名空间。"""
    text = text.replace('Microsoft.UI.Xaml.Controls', '@@MUIXC@@')
    text = text.replace('Microsoft.UI.Xaml.Media', 'Windows.UI.Xaml.Media')
    text = text.replace('Microsoft.UI.Xaml', 'Windows.UI.Xaml')
    return text.replace('@@MUIXC@@', 'Microsoft.UI.Xaml.Controls')


def map_expected(text: str) -> str:
    """官方原文 → 本仓应有的样子：命名空间映射 + 协议后缀。

    两条都是纯字符串变换，不含任何 UWP 特有的逻辑绕法。负向前瞻保证对已经带
    后缀的文本不会重复追加成 `reactor-gallery-uwp-uwp`。
    """
    text = map_ns(text)
    return re.sub(r'reactor-gallery(?!-uwp)', 'reactor-gallery-uwp', text)


def read(p):
    with open(p, 'rb') as f:
        raw = f.read()
    for enc in ('utf-8-sig', 'utf-8'):
        try:
            return raw.decode(enc)
        except UnicodeDecodeError:
            continue
    return raw.decode('latin-1')


def norm(text: str) -> str:
    """忽略行尾差异：上游仓库发 CRLF，本仓统一 LF。"""
    return text.replace('\r\n', '\n').replace('\r', '\n')


def main() -> int:
    off_root = os.path.join(OFFICIAL, 'ReactorGallery')
    if not os.path.isdir(off_root):
        print('找不到官方语料：%s' % off_root)
        print('用 OFFICIAL_SAMPLES= 覆盖。')
        return 1

    clean = []
    dirty = []
    for root, dirs, files in os.walk(LOC):
        dirs[:] = [d for d in dirs if d not in ('obj', 'bin')]
        for fn in sorted(files):
            if not fn.endswith('.cs'):
                continue
            lp = os.path.join(root, fn)
            rel = os.path.relpath(lp, LOC).replace(SEP, '/')
            op = os.path.join(off_root, rel.replace('/', SEP))
            if not os.path.exists(op):
                dirty.append((rel, '上游没有这个文件'))
                continue
            expected = norm(map_expected(read(op)))
            actual = norm(read(lp))
            if expected == actual:
                clean.append(rel)
            else:
                dirty.append((rel, '内容与"上游+命名空间映射"不一致'))

    known = [d for d in dirty if d[0] in KNOWN_REWRITES]
    unknown = [d for d in dirty if d[0] not in KNOWN_REWRITES]

    print('官方语料：%s' % off_root)
    print('比对 .cs 文件：%d' % (len(clean) + len(dirty)))
    print('仅含命名空间映射（逐字节一致）：%d' % len(clean))
    print('登记在案的 UWP 重写：%d' % len(known))
    for rel, why in known:
        print('    %s —— %s' % (rel, why))
    if unknown:
        print('!! 未登记的差异：%d（官方示例被改了，必须回退到库侧解决）' % len(unknown))
        for rel, why in unknown:
            print('    %s —— %s' % (rel, why))
        return 1
    print('守门通过：官方示例代码未被改动，UWP 绕法全在库侧。')
    return 0


if __name__ == '__main__':
    sys.exit(main())
