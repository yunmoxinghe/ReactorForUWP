#!/usr/bin/env bash
# ════════════════════════════════════════════════════════════════════════
# 分节解剖（read-only，不动库代码）。
# ════════════════════════════════════════════════════════════════════════
#
# 回答 run_probe.sh 回答不了的那一半问题。探针给的是**调用点**与**按文件的杠杆**，
# 但它不知道「`Microsoft.UI.Reactor.Layout` 这一句 using 背后是多大一块东西」。
# 这里把官方核心包按**命名空间分节**摊开：每一节官方声明了多少类型、
# 语料真正用到其中多少、我们已有多少同名件、缺的是哪些（带语料用量）、
# 以及这一节在官方 src 里是多少行——"补一个名字"与"搬一个子系统"是两个量级，
# 不测这一层就会把排期排成改 using。
#
# 用法：
#   bash tools/migration/section_anatomy.sh            # 官方核心包全部 .Reactor.* 分节
#   OFFICIAL=/x/microsoft-ui-reactor bash ...          # 换官方克隆**根目录**
#   MINCOUNT=3 bash ...                                # 只列语料用到 >=3 次的缺失类型
#
# 注意 `OFFICIAL` 这个变量名在两把尺子里指向不同层：这里指**克隆根**（要同时看 src/ 与
# samples/），run_probe.sh 里指 **samples 目录**。同名不同义比另起一名更容易出错，
# 所以这里在头注释与本行同时写死，覆盖时看清要哪种。
#
# 三条口径（跟 run_probe.sh 保持一致，否则两处读数打架）：
#   1. 语料 = `tests/Reactor.Migration/probe.manifest.txt` 那 329 个文件，不是整个 samples/。
#      用整个 samples 会把没进探针的文件算进需求，虚高。
#   2. "我们已有"按**类型简单名**比，不看命名空间——这是上限式的乐观：
#      同名不同义（`Panel`、`Grid`）会被算成已有。所以它只用来回答
#      "这一节我们一点影子都没有吗"，不用来宣布对齐完成（那种账走 api_gap.sh）。
#   3. 声明行锚定在行首（只允许修饰符与特性打头），否则注释里的散文
#      （"the class is used …"）会被当声明，早前一版就是这么把 24 个假类型算进 Hosting 的。
#
# 性能：语料词频表一趟 rg + sort 生成（约 1 秒），之后每个名字只是 grep 一张表；
# 别写成「每个名字 rg 一遍语料」——那是 类型数 × 329 文件的扫描（见 run_probe.sh 坑 5）。
set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
OFFICIAL="${OFFICIAL:-$(cd "$ROOT/../microsoft-ui-reactor" 2>/dev/null && pwd)}"
[[ -n "$OFFICIAL" && -d "$OFFICIAL/src/Reactor" ]] || { echo "找不到官方克隆：$OFFICIAL/src/Reactor（用 OFFICIAL=/path 指定）" >&2; exit 1; }
MANIFEST="$ROOT/tests/Reactor.Migration/probe.manifest.txt"
[[ -f "$MANIFEST" ]] || { echo "缺语料清单 $MANIFEST：先跑 bash tools/migration/run_probe.sh --full 生成" >&2; exit 1; }
MINCOUNT="${MINCOUNT:-1}"

SRC="$OFFICIAL/src/Reactor"
SAMPLES="$OFFICIAL/samples"

# rg 是 Windows 二进制：路径要 Windows 风格（/d/... 会被 MSYS 改写，
# 而 --path-separator / 会被改成 Git 根目录，两个坑都踩过，所以这里统一转成 D:/...）。
W() { cd "$1" && pwd -W 2>/dev/null || echo "$1"; }
SRC_WIN="$(W "$SRC")"
OURS_WIN="$(W "$ROOT/Reactor.uwp")"

MOD='(public|internal|private|protected|static|sealed|abstract|readonly|partial|record|new|unsafe|extern|file)'
TYPE_RE="^[[:space:]]*(${MOD}[[:space:]]*)*(class|struct|interface|enum|delegate)[[:space:]]+([A-Z][A-Za-z0-9_]*)"

W_="$(mktemp -d)"; trap 'rm -rf "$W_"' EXIT

# 1) 语料词频表（一次扫描，后面全查表）
( cd "$SAMPLES" && tr -d '\r' < "$MANIFEST" | xargs -d '\n' -r \
    rg -o --no-filename -N '[A-Za-z_][A-Za-z0-9_]*' ) 2>/dev/null \
  | sort | uniq -c | awk '{print $2"\t"$1}' | sort > "$W_/tokens.txt"

# 2) 我们声明的类型简单名
rg -oN --no-filename -g '*.cs' -r '$4' "$TYPE_RE" "$OURS_WIN" 2>/dev/null | sort -u > "$W_/ours.txt"

# 3) 官方核心包里出现过的全部 .Reactor.* 分节（不写死清单：分节会随官方长）
rg -oN --no-filename -g '*.cs' -r '$1' \
  '^[[:space:]]*namespace Microsoft\.UI\.Reactor(\.[A-Za-z0-9_]+)+[;{ ]' "$SRC_WIN" 2>/dev/null \
  | sed 's/^\.//' | sort -u > "$W_/sections.txt"

echo "语料 $(wc -l < "$MANIFEST" | tr -d ' ') 个文件 ｜ 我们的类型简单名 $(wc -l < "$W_/ours.txt" | tr -d ' ') 条 ｜ 官方分节 $(wc -l < "$W_/sections.txt" | tr -d ' ') 个"
echo

printf '%-26s %5s %6s %6s %6s %8s  %s\n' 分节 官方类 语料用 已有 缺且用 官方行数 缺的名字（语料用量）
printf '%s\n' '---------------------------------------------------------------------------------------'
while IFS= read -r sec; do
  ns="Microsoft.UI.Reactor.$sec"
  rg -l -g '*.cs' "^[[:space:]]*namespace ${ns//./\\.}[;{ ]" "$SRC_WIN" 2>/dev/null > "$W_/files.txt"
  [[ -s "$W_/files.txt" ]] || continue
  # 行数：`wc -l 多个文件` 会额外打一行 "N total"，xargs 分批时每批一行。
  # 早先这里按"第一列全加"，等于把 total 也加进去——**单批时正好翻倍**：
  # Layout 分节真值 5,449 行，账上记成 10,898 就是这个。第二列是 total 的一行必须跳过。
  lines=$(xargs -d '\n' -r wc -l < "$W_/files.txt" 2>/dev/null | awk '$2 !~ /total/ {s+=$1} END{print s+0}')
  types=$(xargs -d '\n' -r rg -oN --no-filename -r '$4' "$TYPE_RE" < "$W_/files.txt" 2>/dev/null | sort -u)
  n=0 have=0 used=0 missused=0 miss=""
  for t in $types; do
    n=$((n+1))
    u=$(awk -F'\t' -v k="$t" '$1==k{print $2; exit}' "$W_/tokens.txt")
    u=${u:-0}
    if grep -qxF "$t" "$W_/ours.txt"; then
      have=$((have+1))
    elif [ "$u" -ge "$MINCOUNT" ]; then
      missused=$((missused+1)); miss="$miss $t($u)"
    fi
    [ "$u" -gt 0 ] && used=$((used+1))
  done
  [[ $n -eq 0 ]] && continue
  printf '%-26s %5s %6s %6s %6s %8s  %s\n' "$sec" "$n" "$used" "$have" "$missused" "$lines" "${miss:- （无）}"
done < "$W_/sections.txt"

cat <<'NOTE'

口径提醒：
- 「官方类」按声明行的类型简单名数，含 internal 与嵌套类型，是覆盖面上限。
- 「语料用」是**词频**命中，不是语义命中：`Page`、`Edge`、`Frame` 这类常见词会把不相干的
  同名标识符算进来。要判"真缺"，看 `run_probe.sh` 的卡点表——那是编译器说缺的。
- 「已有」按简单名比，同名不同义算已有（乐观）。这一列只回答"这一节有没有影子"。
- 「官方行数」是该命名空间全部文件的行数合计（含注释与 internal），用来分"点"还是"面"。
NOTE
