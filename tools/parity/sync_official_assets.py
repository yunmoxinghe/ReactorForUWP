#!/usr/bin/env python3
"""
把 WinUI Gallery 的图片资源搬进画廊，并生成条目 → 缩略图的映射表。

为什么要有脚本而不是手工复制：

  · 资源是从 references/WinUI-Gallery 那个 **partial clone** 里来的（blob:none，
    只在你真正 checkout 某个路径时才去远端取 blob）。换机器、换 commit 之后
    目录内容会变，手工拷一份就再也说不清"这一版对的是官方哪一版"。
  · 条目 id → ControlImages 文件名的推导是**规则**，不是一次性的表。示例增删时
    重跑一次就知道哪些条目缺图，而不是等有人点开页面才发现占位空白。
  · 映射表是**生成物**：改 SampleIndex 后忘了同步它，重跑脚本就会重新对齐，
    不会出现"新增了示例但图没跟上"这种腐化。

用法：

    python tools/parity/sync_official_assets.py            # 复制 + 生成映射 + 报告
    python tools/parity/sync_official_assets.py --report   # 只出报告，不动文件

产物：

    samples/Reactor.Gallery/Assets/ControlImages/*.png     条目缩略图
    samples/Reactor.Gallery/Assets/GalleryHeaderImage.png  首页 hero
    samples/Reactor.Gallery/Assets/HomeHeaderTiles/*.png   首页三张入口图
    samples/Reactor.Gallery/Assets/NoResults.*.png         搜索无结果
    samples/Reactor.Gallery/Assets/SampleMedia/*           示例媒体
    samples/Reactor.Gallery/Gallery/ControlImages.cs       生成物：id → 路径
"""

from __future__ import annotations

import argparse
import re
import shutil
import sys
from pathlib import Path

# ── 路径 ────────────────────────────────────────────────────────────────
REPO = Path(__file__).resolve().parents[2]
OFFICIAL = Path("D:/fluentapps/repos/references/WinUI-Gallery/WinUIGallery/Assets")
GALLERY = REPO / "samples" / "Reactor.Gallery"
ASSETS = GALLERY / "Assets"
INDEX = GALLERY / "Gallery" / "SampleIndex.cs"
MAP_OUT = GALLERY / "Gallery" / "ControlImages.cs"

# 搬哪些。键是官方 Assets 下的相对路径（文件或目录），值是画廊里的同名相对路径。
# 没在表里的（Design/、SceneNode/*.bmp、AnimatedVisuals/）是官方 Design 指南页与
# 3D 场景示例用的，画廊没有对应页面，搬过来只是占体积。
CARRY = [
    "ControlImages",
    "GalleryHeaderImage.png",
    "HomeHeaderTiles",
    "NoResults.dark.png",
    "NoResults.light.png",
    "SampleMedia",
]

# 只搬**本框架画得出来的**图片。三类官方有而我们不搬的，各自的理由：
#   · .wmv（两个，MediaPlayerElement 示例用）与 Contacts.txt：画廊没有 MediaPlayerElement
#     那一页，搬进来只是往包里塞 2.5 MB。哪天加了那一页，把 .wmv 加回这个集合重跑即可。
#   · .gif（animated.gif / ninegrid.gif）：框架的 Image 走
#     `Handlers.Controls.cs:1531` 的 `new BitmapImage(uri)`，UWP 的 BitmapImage 只解
#     **第一帧**、不动画。搬进来就是一张"看着是动图其实永远不会动"的死重。
#   · .svg（MirrorPCConsent.svg）：全仓库没有 `SvgImageSource`（grep 为空），
#     框架根本没有 svg 加载路径；而且 Gallery 的 Content 里也不登 `*.svg`，
#     搬进来连包都进不去 —— 只在仓库里占一个"官方有"的错觉。
# 需要素材时先来官方仓库看一眼有没有，确认官方确实没有才自己生成（见 make_sample_media.py）。
MEDIA_SUFFIX = {".png", ".jpg", ".jpeg", ".bmp"}

# id → 官方文件名。只有当"kebab → PascalCase"这条规则推不出时才写在这里，
# 每条都带上为什么推不出——否则下一个人只会看到一张凭空出现的表。
#
# 没写进来的几类（重跑脚本会一直把它们列在"无图"里，这是有意的）：
#   · guide-* / diagnostics / component-props / native-interop：
#     官方那一组是 Fundamentals，ControlImages 里本来就没有对应图。
#   · list-box：WinUI 3 没有 ListBox 这一页（UWP 原生控件），官方没图。
#     拿 ListView.png 顶上会让"这两个是同一个控件"变成假话。
#   · two-pane-view / text-command-bar-flyout：官方 ControlImages 里也没有。
ALIASES = {
    # 官方文件名是 Checkbox（小写 b），而 id 是 check-box → CheckBox。
    # 差一个字母，规则推不出来；图本身是对的（就是那个打勾的框）。
    "check-box": "Checkbox.png",
    # 官方把这一页叫 Acrylic（"亚克力材质"），我们的条目叫 acrylic-brush。
    "acrylic-brush": "Acrylic.png",
}


def copy_assets(dry: bool) -> list[str]:
    """复制资源。返回"这个文件是新来的还是变了"的清单。"""
    if not OFFICIAL.is_dir():
        sys.exit(f"官方资源目录不存在：{OFFICIAL}\n先跑："
                 f"cd {OFFICIAL.parents[1]} && git sparse-checkout add WinUIGallery/Assets")

    changed: list[str] = []
    for rel in CARRY:
        src = OFFICIAL / rel
        if not src.exists():
            print(f"  ! 缺 {rel}（官方这一版没有）", file=sys.stderr)
            continue

        if src.is_dir():
            for f in sorted(src.rglob("*")):
                if not f.is_file() or f.suffix.lower() not in MEDIA_SUFFIX:
                    continue
                dst = ASSETS / f.relative_to(OFFICIAL)
                if _needs(f, dst):
                    changed.append(str(dst.relative_to(REPO)))
                    if not dry:
                        dst.parent.mkdir(parents=True, exist_ok=True)
                        shutil.copy2(f, dst)
        else:
            dst = ASSETS / rel
            if _needs(src, dst):
                changed.append(str(dst.relative_to(REPO)))
                if not dry:
                    dst.parent.mkdir(parents=True, exist_ok=True)
                    shutil.copy2(src, dst)
    return changed


def _needs(src: Path, dst: Path) -> bool:
    """大小或时间不同才复制——避免每次重跑都把整个目录的 mtime 刷一遍。"""
    if not dst.exists():
        return True
    return src.stat().st_size != dst.stat().st_size


# ── 映射 ────────────────────────────────────────────────────────────────

def read_item_ids() -> list[tuple[str, str]]:
    """从 SampleIndex.cs 抽出 (id, 标题)。

    只认 `new GalleryItem(` 后面紧跟的那个字符串字面量——那是 id；
    同一行的下一个字面量是标题，用它兜底匹配（有些条目的 id 与控件名不同形）。
    """
    text = INDEX.read_text(encoding="utf-8")
    out: list[tuple[str, str]] = []
    for m in re.finditer(r"new\s+GalleryItem\(\s*", text):
        tail = text[m.end(): m.end() + 400]
        ids = re.findall(r'"([^"]+)"', tail)
        if len(ids) >= 2:
            out.append((ids[0], ids[1]))
    return out


def pascal(kebab: str) -> str:
    """app-bar-button → AppBarButton。"""
    return "".join(p[:1].upper() + p[1:] for p in kebab.split("-") if p)


def build_map(items: list[tuple[str, str]]) -> tuple[dict[str, str], list[str]]:
    """返回 (id → 文件名, 没找到图的 id)。"""
    have = {p.stem: p.name for p in sorted((ASSETS / "ControlImages").glob("*.png"))} if (ASSETS / "ControlImages").is_dir() else {}
    mapping: dict[str, str] = {}
    missing: list[str] = []

    for item_id, title in items:
        # 候选顺序：显式别名 → id 的 PascalCase → 标题（标题本身常就是控件名，
        # 且可能带"（整页）"这类后缀，取括号前的部分）→ 标题去空格。
        base_title = re.split(r"[（(]", title)[0].strip()
        cands = (ALIASES.get(item_id), pascal(item_id), base_title, base_title.replace(" ", ""))
        for cand in cands:
            if not cand:
                continue
            # have 的键是去扩展名的 stem，别名表里写的是完整文件名，两边都收。
            stem = cand[:-4] if cand.lower().endswith(".png") else cand
            if stem in have:
                mapping[item_id] = have[stem]
                break
        else:
            missing.append(item_id)

    return mapping, missing


def write_map(mapping: dict[str, str], missing: list[str]) -> None:
    lines = [
        "// <auto-generated>",
        "// 由 tools/parity/sync_official_assets.py 生成，不要手改。",
        "//",
        "// 来源是 WinUI Gallery 官方那份 Assets/ControlImages：条目缩略图。",
        "// 键是 SampleIndex 里的条目 id；值是 Assets/ControlImages 下的文件名。",
        "// 没匹配上的条目返回 null，调用方按无图处理（不是占位图——",
        "// 一张对不上的图比没有图更误导）。",
        "// </auto-generated>",
        "",
        "#nullable enable",  # 生成文件不吃 csproj 的 <Nullable>，自己在文件里开
        "",
        "using System.Collections.Generic;",
        "",
        "namespace Reactor.Gallery;",
        "",
        "/// <summary>条目 id → 官方缩略图文件名。</summary>",
        "internal static class ControlImages",
        "{",
        "    private static readonly Dictionary<string, string> Map = new()",
        "    {",
    ]
    for key in sorted(mapping):
        lines.append(f'        ["{key}"] = "{mapping[key]}",')
    lines += [
        "    };",
        "",
        "    /// <summary>取缩略图的包内 URI；没有对应图时返回 <c>null</c>。</summary>",
        "    public static string? UriOf(string itemId) =>",
        '        Map.TryGetValue(itemId, out var file) ? $"ms-appx:///Assets/ControlImages/{file}" : null;',
        "",
        "    /// <summary>有图的条目数（自检用：与 SampleIndex 条目总数一起看覆盖率）。</summary>",
        "    public static int Count => Map.Count;",
        "}",
        "",
    ]
    MAP_OUT.write_text("\n".join(lines), encoding="utf-8")


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--report", action="store_true", help="只出报告，不写文件")
    args = ap.parse_args()

    print("── 复制官方资源 ─────────────────────────────")
    changed = copy_assets(dry=args.report)
    if args.report:
        print(f"  （--report：未实际写入，{len(changed)} 个文件待同步）")
    else:
        print(f"  同步 {len(changed)} 个文件")
        for c in changed[:12]:
            print(f"    · {c}")
        if len(changed) > 12:
            print(f"    · … 另 {len(changed) - 12} 个")

    items = read_item_ids()
    mapping, missing = build_map(items)

    print()
    print("── 条目缩略图覆盖率 ─────────────────────────")
    print(f"  条目 {len(items)} · 有图 {len(mapping)} · 无图 {len(missing)}")
    if missing:
        print("  无图条目：")
        for m in missing:
            print(f"    · {m}")

    if not args.report:
        write_map(mapping, missing)
        print()
        print(f"  已生成 {MAP_OUT.relative_to(REPO)}")
        print("  提醒：新目录要在 Reactor.Gallery.csproj 里显式登记为 Content，")
        print("        否则 MSIX 打包不会带它（默认 Content glob 不收图片）。")

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
