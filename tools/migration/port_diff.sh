#!/usr/bin/env bash
# 证明"逐文件原样搬官方"这句话：把我们带移植头的文件与官方对应文件归一化后逐行比。
#
# 为什么要有它：`Reactor.uwp/` 里每个搬过来的文件顶部都写着"逻辑零改动"，
# 这句话一旦不成立就是**静默的**——将来对齐官方新版本时，谁也不知道哪一行被谁动过，
# 于是"我们的行为与官方不一致"会变成一个查不出来源的锅。这条脚本把它变成一条命令的事实。
#
# 用法：
#   bash tools/migration/port_diff.sh                 # 全仓库扫，只报计数与差异文件
#   bash tools/migration/port_diff.sh Data/RowKey.cs  # 只看某几个（相对 Reactor.uwp/）
#   bash tools/migration/port_diff.sh --show          # 有差异时把 diff 也打出来
#   OFFICIAL=/x/microsoft-ui-reactor bash tools/migration/port_diff.sh
#
# 归一化掉了什么（这三类是**允许的差异**，不是改动）：
#   1. 我们的移植头：文件顶部那一段 `// ====` 注释块（仓库 / 文件 / 许可 / 适配说明）。
#      口径：丢掉所有以 `//` 开头但**不**以 `///` 开头的行 —— 移植头与行注释都掉，
#      XML 文档注释（`///`）留下比，因为它就是契约的一部分。
#   2. `using` 行：官方工程开了 ImplicitUsings（System / System.Linq / System.Threading.Tasks
#      是全局的），我们的工程没开，所以搬过来必须手写这几个 using。
#      不丢掉它，每个文件都会报"差异"，而差异是编译口径不是逻辑。
#   3. 空行与行尾空白（`diff -w -B`）。
#
# 除这三类之外，任何一行不同都算**实质差异**——那是要人看的东西。

set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
OFFICIAL="${OFFICIAL:-$ROOT/../microsoft-ui-reactor}"
FW="$ROOT/Reactor.uwp"
SHOW=0
ARGS=()

for a in "$@"; do
  [[ "$a" == "--show" ]] && SHOW=1 || ARGS+=("$a")
done

[[ -d "$OFFICIAL" ]] || { echo "找不到官方克隆：$OFFICIAL（用 OFFICIAL= 覆盖）" >&2; exit 1; }

# 丢掉移植头/行注释、using 行、空行；剩下的就是"逻辑"。
# 注释那一条要留 `///`（XML 文档是契约的一部分），掉 `//` 与光秃秃的 `//`。
norm() {
  grep -v -E '^[[:space:]]*//([^/]|$)' "$1" | grep -v -E '^[[:space:]]*using[[:space:]]' | cat -s
}

total=0; same=0; diffn=0; missing=0
declare -a DIFFS=()

# 待比文件：命令行给了就用给的（相对 Reactor.uwp/），否则扫全仓库带移植头的。
declare -a ours=()
if ((${#ARGS[@]} > 0)); then
  ours=("${ARGS[@]}")
else
  mapfile -t ours < <(cd "$FW" && grep -rl "移植自 Microsoft UI Reactor" --include='*.cs' . \
                        | sed 's|^\./||' | sort)
fi

# 官方 src 里按**文件名**建一张索引：早期那批移植头只写了"移植自"没写"文件："，
# 靠文件名也能定位（重名的不猜，直接报出来让人补头）。
declare -A BYNAME=()
while IFS=$'\t' read -r base path; do
  if [[ -n "${BYNAME[$base]:-}" && "${BYNAME[$base]}" != "$path" ]]; then
    BYNAME[$base]="歧义"
  else
    BYNAME[$base]="$path"
  fi
done < <(cd "$OFFICIAL" && find src -name '*.cs' -printf '%f\tsrc/%P\n' 2>/dev/null | sort)

for rel in "${ours[@]}"; do
  our="$FW/$rel"
  [[ -f "$our" ]] || { echo "找不到 $rel" >&2; missing=$((missing + 1)); continue; }

  # 移植头里"文件："那行给的就是官方仓库内的相对路径。
  offrel=$(grep -m1 -E '^[[:space:]]*//[[:space:]]*文件：' "$our" | sed -E 's|.*文件：||; s|[[:space:]]*$||')
  how="移植头"

  if [[ -z "$offrel" ]]; then
    # 没写"文件："：按文件名在官方 src 里找唯一同名文件。
    base=$(basename "$rel")
    offrel="${BYNAME[$base]:-}"
    how="文件名匹配"
    if [[ -z "$offrel" || "$offrel" == "歧义" ]]; then
      echo "  ? $rel 的移植头没写「文件：」，$( [[ -z "$offrel" ]] && echo "官方 src 里也没有同名文件" || echo "官方 src 里有多个同名文件" )，无法核对"
      missing=$((missing + 1)); continue
    fi
  fi

  off="$OFFICIAL/$offrel"
  if [[ ! -f "$off" ]]; then
    echo "  ? 官方找不到 $offrel（我们这边：$rel，来源：$how）"
    missing=$((missing + 1)); continue
  fi

  total=$((total + 1))
  d=$(diff -w -B <(norm "$our") <(norm "$off") || true)

  if [[ -z "$d" ]]; then
    same=$((same + 1))
  else
    diffn=$((diffn + 1))
    DIFFS+=("$rel  ⇄  $offrel")
    ((SHOW)) && { echo "── $rel vs $offrel ──"; echo "$d"; }
  fi
done

echo "── 逐文件原样搬运的核对 ──"
echo "比了 $total 个文件：归一化后逐行相同 $same，有实质差异 $diffn，定位不到官方文件的 $missing"
((diffn > 0)) && printf '  差异文件：%s\n' "${DIFFS[@]}"

# 变异自证：这条核对本身也得有牙齿。往一个真实移植文件末尾追加一段"假逻辑"，
# 必须立刻报成差异；否则"逐行相同"这个读数可能是归一化把真改动也一起掉了。
# 追加而不是插入类成员：这条只验文本比对有没有牙齿，不验能不能编译（比的就是文本）。
probe_rel="${ours[0]:-}"
probe="${FW}/${probe_rel#./}"
if [[ -n "$probe_rel" && -f "$probe" ]]; then
  tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
  cp "$probe" "$tmp/orig.cs"
  { cat "$tmp/orig.cs"; printf '\ninternal static class PortDiffProbe { static int Value => 1; }\n'; } > "$tmp/mut.cs"
  if diff -q <(norm "$tmp/orig.cs") <(norm "$tmp/mut.cs") >/dev/null; then
    echo "  ✗ 变异没被抓到：往 $(basename "$probe") 追加了一个假类型，归一化后仍算相同 —— 这条核对是摆设"
    exit 1
  fi
  echo "  ✓ 变异自证：追加进去的假类型被抓到（$(basename "$probe")）"
fi

# 实质差异不是失败：搬的时候确实可能要改（例如类型换名）。它是要人看一眼的东西。
# 但"定位不到官方文件"是失败——那意味着移植头写漏了，将来没人能核对这一族。
((missing > 0)) && exit 2
exit 0
