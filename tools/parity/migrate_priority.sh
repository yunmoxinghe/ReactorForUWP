#!/usr/bin/env bash
# "还差多少才能互迁移"这把尺子：把 api_gap.sh 的名义缺口，按**官方自己的示例代码
# 真用过几次**重新排序。
#
# 为什么要这一层：`api_gap.sh` 只比符号名，它给出的是"名义缺口 471 个"。
# 名义缺口不能直接当排期用——两个原因：
#   1. 有的名字是**归属差**：同一个概念官方挂在工厂、我们挂在修饰符
#      （`Title` / `Caption` / `Body` 那一族文本糖，见 api-gap §7 边界 2）。
#      这种不是"缺功能"，是"缺一个名字"。
#   2. 有的名字**官方自己的代码也不怎么用**：补它换来的迁移收益接近零。
# 所以拿官方的 `samples/` + `tests/` 当语料数每个缺口名字出现的次数。
# **刻意不数 `docs/`**：那是 API 参考，480 个 cs/md 把每个名字都列了一遍，
# 数进去会让 471 个名字全部"被用过"，等于没有信息（实测确实如此：带上 docs
# 之后 346 个修饰符缺口 344 个都命中）。
#
# 用法：  bash tools/parity/migrate_priority.sh            # 四个面各打前 15
#         bash tools/parity/migrate_priority.sh --all      # 连未命中清单一起打
set -uo pipefail

OFFICIAL="${OFFICIAL:-/d/fluentapps/repos/test/microsoft-ui-reactor}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
G="$ROOT/docs/parity/gap"
W=$(mktemp -d); trap 'rm -rf "$W"' EXIT

[[ -d "$OFFICIAL/samples" ]] || { echo "找不到官方语料：$OFFICIAL/samples（可用 OFFICIAL= 覆盖）" >&2; exit 1; }
[[ -f "$G/off_fac.txt" ]] || { echo "先跑 bash tools/parity/api_gap.sh --lists 生成 $G" >&2; exit 1; }

srt() { sort -u "$@"; }

# 官方有、我们没有（按名字）。修饰符那份 api_gap.sh 已经直接给了差集。
comm -23 <(srt "$G/off_fac.txt")  <(srt "$G/our_fac.txt")  > "$W/fac.txt"
comm -23 <(srt "$G/off_hook.txt") <(srt "$G/our_hook.txt") > "$W/hook.txt"
comm -23 <(srt "$G/off_elem.txt") <(srt "$G/our_elem.txt") > "$W/elem.txt"
cp "$G/mod_gap.txt" "$W/mod.txt"

# 语料：官方自己的示例与测试里的 cs/md。
corpus() {
  rg -oN --no-filename -w -f "$1" -g '*.cs' -g '*.md' \
     "$OFFICIAL/samples" "$OFFICIAL/tests" 2>/dev/null | sort | uniq -c | sort -rn
}

printf '%-22s %6s %8s %8s  %s\n' 面 名义缺口 语料命中 出现次数 说明
for k in fac mod hook elem; do
  corpus "$W/$k.txt" > "$W/hits_$k.txt"
  n=$(wc -l < "$W/$k.txt"); m=$(wc -l < "$W/hits_$k.txt")
  t=$(awk '{s+=$1} END {print s+0}' "$W/hits_$k.txt")
  case "$k" in
    fac)  note="缺的是 DSL 概念件与文本糖；文本糖多半只是归属差" ;;
    mod)  note="三分之二的量在 §3 拆档，其中 90 项只差一层 fluent 皮" ;;
    hook) note="每个名字都对应一条运行期能力，不能只加个壳" ;;
    elem) note="类型名各走各的（§5），有的等的是整控件没有" ;;
  esac
  printf '%-22s %6s %8s %8s  %s\n' "$k" "$n" "$m" "$t" "$note"
done

for k in fac mod hook elem; do
  echo
  echo "── $k：官方 samples+tests 里用得最多的缺口（前 15）──"
  head -15 "$W/hits_$k.txt" | awk '{printf "  %6d  %s\n", $1, $2}'
  if [[ "${1:-}" == "--all" ]]; then
    echo "  （语料一次没用过的 $(comm -23 <(sort "$W/$k.txt") <(awk '{print $2}' "$W/hits_$k.txt" | sort -u) | wc -l) 个："
    comm -23 <(sort "$W/$k.txt") <(awk '{print $2}' "$W/hits_$k.txt" | sort -u) | sed 's/^/    /'
  fi
done

echo
echo "口径边界（读数字之前先看）："
echo "1. 数的是**名字出现次数**，不是调用点数；一次 import、一句散文都算一次。"
echo "   所以它只能排序，不能当「缺口有几个」的分母——分母用 api_gap.sh 的名义缺口。"
echo "2. -w 全词匹配挡不住同名不同义：Title 既是文本糖也是 Xaml 属性名。"
echo "   要精确得按语法位置抽（rg 做不到，得引解析器），本仓库刻意不加那个依赖。"
echo "3. 语料只有官方 samples + tests；官方 docs 里的 API 参考会把每个名字都点一遍，"
echo "   数进去等于把排序信息洗掉（见文件头）。"
