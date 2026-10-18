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
#
# 只搬官方文件里的**一节**时有两种写法，对应两种核对：
#   ① 那一节是"某一个声明"：移植头再写一行「摘录：<声明片段>」，核对缩到那一段——
#      从含该片段的那一行起，到与之同缩进、独占一行的 `}` 止。
#   ② 那一节是"并列的几个声明"（摘录管不了：它们不是一个声明，也走不到同缩进的 `}`）：
#      把「文件：」写成 **`路径:起-止`**，例如
#        //   文件：src/Reactor/Core/Element.cs:2843-2851（图标数据 / 键盘快捷键数据层次）
#      核对缩到官方那一段，我们这边整个文件参与比。括号说明会被正则吃掉，不影响的。
# 没有这两条约定时，"只搬一节"会被报成整文件差异或**定位不到**（退出码 2），
# 尺子的读数就会开始说谎。实测踩过：`e53cb86` 用②那种写法搬了图标数据族，
# 当时脚本只认①，于是那个文件一直在"定位不到"桶里 ⇒ **退出码 2 响了一整批**，
# 而 §A9 的文档还写着"0 个定位不到"。现在两种写法都认，②还带正对照（区间内必须
# 含 ≥2 条声明，否则报"这段核对在比空气"）与变异自证。
# 「文件：」除了这两种形状之外别写别的：路径不带行号、也不要在行首加解释。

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
norm_stdin() {
  grep -v -E '^[[:space:]]*//([^/]|$)' | grep -v -E '^[[:space:]]*using[[:space:]]' | cat -s
}
norm() { norm_stdin < "$1"; }

# 摘录核对用：从"含声明片段的那一行"起，到与它**同缩进**、独占一行的 `}` 止。
# 必须是同缩进的那个 `}` 才算收尾——类里面的方法与分支也各有一个 `}`，
# 只看"这一行是个 }"会在第一个方法处提前截断，把核对变成比空气。
# 缩进一致这一条对两边都成立：官方是块作用域命名空间（类缩进 4），
# 我们是文件作用域（类缩进 0），各自的收尾行正好各自对齐。
#
# 这一条**必须在 norm 之后**跑：移植头里「摘录：」那行写的就是同一个声明片段，
# 先截后滤会让窗口从注释块开头算起，把命名空间声明那几行当成"我们的改动"报出来。
cut_region() {
  awk -v frag="$1" '
    !started {
      if (index($0, frag) > 0) {
        started = 1
        match($0, /^ */)
        ind = substr($0, 1, RLENGTH)
        print
      }
      next
    }
    {
      if ($0 == ind "}") { print; exit }
      print
    }
  '
}

total=0; same=0; diffn=0; missing=0
excount=0
regcount=0
excerpt_probe=""
region_probe=""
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

  # 「文件：」后面可以挂一个**行区间**：`src/Reactor/Core/Element.cs:2843-2851（图标数据族）`。
  # 这条约定补的是「摘录」的另一半：摘录只认"某一个声明"（从声明行截到同缩进的那个 `}`），
  # 而"大文件里并列的七个 record"这种段既不是一个声明、也走不到同缩进的 `}`，
  # 用摘录截出来要么截到空、要么把没搬的部分算进来。
  # 没有这条约定时的下场是实测过的：`e53cb86` 搬图标数据族时头里写了区间，
  # 解析不出路径 ⇒ 落进"定位不到" ⇒ **exit 2 从那一笔起一直响到今天**，
  # 而 §A9 的文档读数还写着"0 个定位不到"。判据响成常鸣，就等于没人再看它。
  # 区间会随官方 HEAD 漂移失准，但它失准时报的是"实质差异"（两边几乎不可能继续相等），
  # 不是"相同"——这条路径**坏在响、不坏在静**，可以接受；行号也会印在差异清单里，好核。
  region=""
  if [[ "$offrel" =~ ^(.+\.cs):([0-9]+)-([0-9]+) ]]; then
    offrel="${BASH_REMATCH[1]}"
    region="${BASH_REMATCH[2]}-${BASH_REMATCH[3]}"
  fi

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

  # 摘录（只搬官方文件里的某一个类型）：移植头再写一行「摘录：<声明片段>」，
  # 核对就缩到那一段，而不是把"没搬的其余部分"报成实质差异。
  # 不这么办的话，每搬一节就多一条假警报，这个读数很快就会没人看。
  excerpt=$(grep -m1 -E '^[[:space:]]*//[[:space:]]*摘录：' "$our" |
             sed -E 's|.*摘录：||; s|[[:space:]]*$||')

  if [[ -n "$excerpt" ]]; then
    excount=$((excount + 1))
    off_region=$(norm_stdin < "$off" | cut_region "$excerpt")
    if [[ -z "$off_region" ]]; then
      echo "  ? 官方 $offrel 里找不到摘录声明「$excerpt」（我们这边：$rel）"
      missing=$((missing + 1)); continue
    fi
    d=$(diff -w -B <(norm_stdin < "$our" | cut_region "$excerpt") \
                  <(printf '%s\n' "$off_region") || true)
    if [[ -z "$excerpt_probe" ]]; then
      excerpt_probe="$rel"$'\t'"$excerpt"
    fi
  elif [[ -n "$region" ]]; then
    # 按移植头里那个 `路径:起-止` 比官方的一段。核对的是"我们整个文件 ⇄ 官方那一段"，
    # 所以往我们文件里追加一条假声明一定会报差异——摘录那套变异自证的道理在这条同样成立，
    # 文本比对的牙由上面第一条探针证。这条模式独有风险是"区间截到空气"，
    # 由下面两道**正对照**管：截出来必须有像样的行数，且必须含声明关键字。
    regcount=$((regcount + 1))
    off_slice=$(sed -n "${region/-/,}p" "$off" | norm_stdin)
    if [[ -z "$off_slice" ]]; then
      # 区间截出来是空的（官方那段被删了、或行号漂到空白区）。这必须响，
      # 不能拿"两边都空"报成逐行相同——那正是本仓库记录过的"比空气"形状。
      echo "  ? 官方 $offrel 的第 $region 段归一化后是空的（我们这边：$rel）——区间失准，别当相同"
      missing=$((missing + 1)); continue
    fi
    if [[ -z "$region_probe" ]]; then
      region_probe="$rel"$'\t'"$off"$'\t'"$region"
    fi
    d=$(diff -w -B <(norm "$our") <(printf '%s\n' "$off_slice") || true)
  else
    d=$(diff -w -B <(norm "$our") <(norm "$off") || true)
  fi

  total=$((total + 1))
  if [[ -z "$d" ]]; then
    same=$((same + 1))
  else
    diffn=$((diffn + 1))
    DIFFS+=("$rel  ⇄  $offrel$( [[ -n "$excerpt" ]] && echo "   [摘录：$excerpt]" )$( [[ -n "$region" ]] && echo "   [区间 $region]" )")
    ((SHOW)) && { echo "── $rel vs $offrel$( [[ -n "$excerpt" ]] && echo "（摘录 $excerpt）" )$( [[ -n "$region" ]] && echo "（区间 $region）" )──"; echo "$d"; }
  fi
done

echo "── 逐文件原样搬运的核对 ──"
echo "比了 $total 个文件（其中 $excount 个按摘录核对、$regcount 个按行区间核对）：归一化后逐行相同 $same，有实质差异 $diffn，定位不到官方文件的 $missing"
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

# 摘录核对更要有牙：它比的是"截出来的一段"，截错了（截到方法收尾、截到空）
# 会让两边都变成空串而报"逐行相同"。往摘录区域内插一行，必须报差异。
if [[ -n "$excerpt_probe" ]]; then
  ex_rel=${excerpt_probe%%$'\t'*}
  ex_frag=${excerpt_probe#*$'\t'}
  ex_our="$FW/${ex_rel#./}"
  tmp2=$(mktemp -d); trap 'rm -rf "$tmp2"' EXIT
  norm_stdin < "$ex_our" | cut_region "$ex_frag" > "$tmp2/region.cs"
  region_lines=$(wc -l < "$tmp2/region.cs")
  # 窗口太短 = 截到了某个方法的收尾，核对变成比空气。
  if ((region_lines < 10)); then
    echo "  ✗ 摘录核对的窗口只有 $region_lines 行（$ex_rel / $ex_frag）——截断了，这条核对不可信"
    exit 1
  fi
  # 往窗口内（声明行之后）插一行假成员：摘录两边本应逐行相同，插进去必须让 diff 非空。
  # 插在**归一化之后**的流上——原始文件里「摘录：」那行注释也含同一个片段，
  # 照着原始行号插会把探针插到注释块里，窗口压根没收它，自证就变成假的。
  norm_stdin < "$ex_our" | awk -v frag="$ex_frag" '
    { print } index($0, frag) > 0 && !injected { print "    private static int PortDiffProbe = 1;"; injected = 1 }
  ' > "$tmp2/mut.cs"
  if diff -q <(cut_region "$ex_frag" < "$tmp2/mut.cs") \
             <(norm_stdin < "$ex_our" | cut_region "$ex_frag") >/dev/null; then
    echo "  ✗ 摘录变异没被抓到（$ex_rel / $ex_frag）——这段核对是摆设"
    exit 1
  fi
  echo "  ✓ 变异自证：摘录窗口内插入的一行被抓到（$(basename "$ex_our") / $ex_frag，窗口 $region_lines 行）"
fi

# 行区间核对的正对照（坑 10 的另一半）。它比的不是"同一个文件"而是"官方大文件里的一段"，
# 所以有两个只属于这条模式的失败形状：
#   ① 区间漂到空白/注释区 ⇒ 截出来没声明 ⇒ 两边都比空气，报"逐行相同"；
#   ② 官方那段被搬空 ⇒ 同上。
# 光判空不够（截到一段注释也是非空），所以判据是"**必须含声明关键字**"。
# 这条只给一个文件做正对照（第一个用区间约定的），跟摘录自证一个量级，够抓回归。
if [[ -n "$region_probe" ]]; then
  IFS=$'\t' read -r rg_rel rg_off rg_range <<<"$region_probe"
  rg_start=${rg_range%-*}; rg_end=${rg_range#*-}
  rg_offrel=${rg_off#"$OFFICIAL/"}
  rg_our="$FW/${rg_rel#./}"
  rg_slice=$(sed -n "${rg_start},${rg_end}p" "$rg_off" | norm_stdin)
  rg_decls=$(printf '%s\n' "$rg_slice" | grep -cE '^[[:space:]]*(public|internal|private)[^;{=]*\b(record|class|struct|interface|enum)\b')
  if [[ "$rg_decls" -lt 2 ]]; then
    echo "  ✗ 区间核对的正对照没过：官方 $rg_offrel 的第 $rg_range 段只含 $rg_decls 条声明"
    echo "    （我们这边：$rg_rel）——行号漂了，这段核对现在比的是空气，别信它的读数"
    exit 1
  fi
  # 变异：往我们文件的归一化流里追加一条假声明，必须让 diff 变非空。
  rg_mut=$(diff -w -B <(norm "$rg_our"; printf 'public record PortDiffProbe(string A) : IconData;\n') \
                   <(printf '%s\n' "$rg_slice") || true)
  rg_base=$(diff -w -B <(norm "$rg_our") <(printf '%s\n' "$rg_slice") || true)
  if [[ "$rg_mut" == "$rg_base" ]]; then
    echo "  ✗ 区间核对没被抓到：往 $(basename "$rg_our") 追加假声明后 diff 一字没变——这条是摆设"
    exit 1
  fi
  echo "  ✓ 变异自证：区间核对（$rg_offrel:$rg_range，$rg_decls 条声明）对追加的假声明有反应"
fi

# 实质差异不是失败：搬的时候确实可能要改（例如类型换名）。它是要人看一眼的东西。
# 但"定位不到官方文件"是失败——那意味着移植头写漏了，将来没人能核对这一族。
((missing > 0)) && exit 2
exit 0
