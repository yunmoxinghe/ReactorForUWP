#!/usr/bin/env bash
# ─────────────────────────────────────────────────────────────────────────────
# writestyle 改写副本层（批 1）：把官方 sample .cs 拷到临时副本根，按
# tools/migration/writestyle-map.tsv 逐条机械替换。官方克隆只读，副本不进 git。
#
# 用法（由 run_probe.sh 调用，也可单独跑）：
#   bash tools/migration/rewrite-samples.sh <SRC_ROOT> <DST_ROOT> <FILE_LIST>
#   SRC_ROOT   官方 samples 根（只读）
#   DST_ROOT   副本根（目录会被创建；run_probe.sh 刻意让它带
#              `microsoft-ui-reactor/samples` 后缀，错误路径归一化按这个标记切）
#   FILE_LIST  相对 SRC_ROOT 的路径清单（一行一个；run_probe.sh 传 built.txt，
#              即本次真编进去的文件——只拷需要的，不多拷）
#
# 设计约束（与批 1 任务书一致）：
#   · **纯机械、可重复**：同一输入两次运行产出逐字节相同的副本。规则全部来自
#     writestyle-map.tsv、按行序应用；本脚本不内嵌任何映射知识。
#   · replacement 为 unmappable 的行不改写，只在运行摘要里计数（不报错）。
#   · 每条规则未命中也只计数（0 处照列），不报错——但机器可读行 `COPIED n`
#     与退出码供调用方断言"该拷的都拷到了"（探针的失败模式是"没编"，
#     而"没编"和"全绿"长得一模一样，见 run_probe.sh 坑 7）。
#
# 实现说明：
#   · 每个文件一次 sed -E（全部规则并成一条命令）+ 一次 cmp 判改动，
#     354 个文件 ≈ 700 次 spawn，Windows 上约 20-40 秒。
#   · 命中数按**原始文本**口径统计（先拷后算不互相干扰；与改写后的实际
#     替换数在有规则叠加的行上可能差一两个，作为摘要够用）。
#   · 分隔符用 @：映射表的 pattern 里有 |（正则分支）与 \.（字面点），
#     @ 在 pattern/replacement 里都不出现。
# ─────────────────────────────────────────────────────────────────────────────
set -uo pipefail

SRC="${1:?用法：rewrite-samples.sh SRC_ROOT DST_ROOT FILE_LIST}"
DST="${2:?}"
LIST="${3:?}"
MAP="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/writestyle-map.tsv"

[[ -d "$SRC"  ]] || { echo "找不到源根：$SRC" >&2; exit 1; }
[[ -f "$MAP"  ]] || { echo "找不到映射表：$MAP" >&2; exit 1; }
[[ -f "$LIST" ]] || { echo "找不到清单：$LIST" >&2; exit 1; }

# 解析映射表：# 注释行与空行跳过；rewrite = unmappable 的行只进计数列表。
REWRITE_PAT=(); REWRITE_REP=(); UNMAP_PAT=()
while IFS=$'\t' read -r pat rep _basis; do
  [[ -n "${pat:-}" && "$pat" != \#* ]] || continue
  if [[ "${rep:-}" == "unmappable" ]]; then
    UNMAP_PAT+=("$pat")
  elif [[ -n "${rep:-}" ]]; then
    REWRITE_PAT+=("$pat"); REWRITE_REP+=("$rep")
  fi
done < "$MAP"

SED_ARGS=()
for i in "${!REWRITE_PAT[@]}"; do
  SED_ARGS+=(-e "s@${REWRITE_PAT[$i]}@${REWRITE_REP[$i]}@g")
done

# ── 拷贝 + 改写 ──────────────────────────────────────────────────────────────
# "改写文件"的判据是**原始文本命中任一改写规则**，不是 cmp：git-bash 的 sed 在文本
# 模式下会把 CRLF 归一成 LF，cmp 会把每个文件都判成"改动"（实测），而 LF 副本对
# CSC 毫无影响、两次运行产出仍逐字节相同（确定性不破）。
ANY_PAT=$(printf '%s|' "${REWRITE_PAT[@]}"); ANY_PAT="${ANY_PAT%|}"
copied=0; missing=0; changed=0
while IFS= read -r rel; do
  [[ -n "$rel" ]] || continue
  src="$SRC/$rel"; dst="$DST/$rel"
  if [[ ! -f "$src" ]]; then
    echo "警告：清单里的文件在源根不存在：$rel（不拷贝）" >&2
    missing=$((missing+1)); continue
  fi
  mkdir -p "$(dirname "$dst")" || exit 1
  if [[ ${#SED_ARGS[@]} -gt 0 ]]; then
    # -E 必须有：映射表 pattern 是 ERE（(...)? 捕获组 + \b 边界），
    # 少了 -E 就是 BRE，(...) 成字面量，\1 直接报 invalid reference（实测踩过）。
    sed -E "${SED_ARGS[@]}" "$src" > "$dst" || { echo "改写失败：$rel" >&2; exit 1; }
  else
    cp "$src" "$dst" || exit 1
  fi
  grep -qE "$ANY_PAT" "$src" 2>/dev/null && changed=$((changed+1))
  copied=$((copied+1))
done < "$LIST"

# ── 摘要（每条规则在原始文本上的命中数；未命中 = 0，照列不报错）──────────────
echo "── 改写副本层摘要（映射表 $(basename "$MAP")，官方克隆只读）──"
echo "COPIED $copied"
echo "改写文件 $changed / 拷贝 $copied（清单缺失 $missing）"
echo
echo "规则命中（原始文本口径，pattern → replacement）："
for i in "${!REWRITE_PAT[@]}"; do
  n=0
  if [[ $copied -gt 0 ]]; then
    n=$( (cd "$SRC" && xargs -d '\n' -r grep -hoE "${REWRITE_PAT[$i]}" < "$LIST") 2>/dev/null | wc -l )
  fi
  printf '  %6d  %s → %s\n' "$n" "${REWRITE_PAT[$i]}" "${REWRITE_REP[$i]}"
done
if [[ ${#UNMAP_PAT[@]} -gt 0 ]]; then
  echo
  echo "unmappable（只计数不改写，原因见映射表依据列）："
  for pat in "${UNMAP_PAT[@]}"; do
    n=0
    if [[ $copied -gt 0 ]]; then
      n=$( (cd "$SRC" && xargs -d '\n' -r grep -hoE "$pat" < "$LIST") 2>/dev/null | wc -l )
    fi
    printf '  %6d  %s\n' "$n" "$pat"
  done
fi
exit 0
