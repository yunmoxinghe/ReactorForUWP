#!/usr/bin/env bash
# 跑「官方示例 → 我们的库」的迁移探针，把编译错误按**缺的是哪个符号**归类。
#
# 为什么要它：api_gap.sh 比的是符号名集合，给的是名义缺口；真要把官方代码搬过来，
# 卡点长什么样只有让官方自己写的代码编一次才知道。语料也不自己写——自己写只会写
# 「我们已经会的那部分」，探针永远绿、缺口永远看不见。官方 samples/（354 个 .cs）
# 是他们真实用法的全集，拿它当语料才是反向证据。
#
# 用法：
#   bash tools/migration/run_probe.sh                      # 默认清单（$SEED）
#   bash tools/migration/run_probe.sh apps/chat            # 指定目录或文件（相对 samples/）
#   bash tools/migration/run_probe.sh --full               # 全部 *.cs（量大，错误更多）
#   OFFICIAL=/x/samples bash tools/migration/run_probe.sh  # 官方克隆不在兄弟目录时覆盖
#   KEEP=/tmp/probe bash tools/migration/run_probe.sh       # 中间文件留在 /tmp/probe（判据出问题时看）
#
# 产出：
#   tests/Reactor.Migration/probe.manifest.txt   语料清单（进 git，可 diff）
#   docs/parity/migration-blockers.md            读数（进 git，脚本产物，别手改）
#
# 三条踩过的坑（都写在处理逻辑里，改脚本前先读）：
#   1. 诊断语言：SDK 本机是中文的，错误文案一变，按英文名抽符号的 sed 全瞎。
#      所以 DOTNET_CLI_UI_LANGUAGE=en 强制英文（实测：不设这一步，"缺的名字"整列为空）。
#   2. 路径分隔符：dotnet 吐的是 Windows 反斜杠绝对路径，清单里是 posix 相对路径，
#      不先归一化就没法算"哪些文件零错误"（实测会把 CLEAN 报成语料全数）。
#   3. MSBuild 每条错误打两遍（正文 + 末尾汇总），必须按 文件:行:列:码 去重，
#      否则条数翻倍。
#   4. 诊断的行前缀是 `文件(行,列): error` —— **冒号前没有空格**。按 ` : error` 抽名字
#      会一条都不匹配，sed 原样吐出整行文本，"名字"列全是文件路径，分桶全废却不报错。
#      所以下面有断言（names_sorted 里不许残留 `error CS`）。
#   5. 分桶不要写成 bash 循环：每个名字起十几个进程，660 个名字 = 上万个 spawn，
#      Windows 上单进程 20-30ms，实测那一步 5 分钟以上，看着像卡死。改成一次 awk 多文件。
set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
OFFICIAL="${OFFICIAL:-$ROOT/../microsoft-ui-reactor/samples}"
PROJ="$ROOT/tests/Reactor.Migration"
MANIFEST="$PROJ/probe.manifest.txt"
REPORT="$ROOT/docs/parity/migration-blockers.md"
W=$(mktemp -d)
# KEEP=/某目录 时把全部中间文件留在哪儿（调试判据时用：`KEEP=/tmp/probe bash tools/migration/run_probe.sh --full`）
trap '[ -n "${KEEP:-}" ] && { rm -rf "$KEEP"; cp -r "$W" "$KEEP"; echo "中间文件留在 $KEEP"; } || rm -rf "$W"' EXIT
tick() { echo "[$(date +%T)] $*"; }

[[ -d "$OFFICIAL" ]] || { echo "找不到官方语料：$OFFICIAL（用 OFFICIAL= 覆盖）" >&2; exit 1; }

SEED=("CommandingDemo/App.cs" "Reactor.TestApp/Demos/AsyncValueSamplesDemo.cs")

if [[ "${1:-}" == "--full" ]]; then
  (cd "$OFFICIAL" && find . -name '*.cs' | sed 's|^\./||' | sort) > "$W/want.txt"
elif [[ $# -gt 0 ]]; then
  : > "$W/want.txt"
  for a in "$@"; do
    if [[ -d "$OFFICIAL/$a" ]]; then
      (cd "$OFFICIAL" && find "$a" -name '*.cs' | sed 's|^\./||' | sort) >> "$W/want.txt"
    else
      echo "${a#./}" >> "$W/want.txt"
    fi
  done
else
  printf '%s\n' "${SEED[@]}" > "$W/want.txt"
fi

# 只留真实存在的文件；清单进 git，写错一行要能看见。
: > "$W/ok.txt"
while IFS= read -r f; do
  if [[ -f "$OFFICIAL/$f" ]]; then echo "$f" >> "$W/ok.txt"; else echo "清单里有不存在的文件：$f" >&2; fi
done < "$W/want.txt"

# 入口文件（顶层语句）一个编译单元只许有一个：多带一个就只响 CS8802，
# 把真正的缺口盖住。所以按 `^ReactorApp.` 认出口文件，只留第一个，
# 其余**移出语料并计数**——这是语料切片的形状问题，不是我们的缺口。
: > "$MANIFEST"; dropped=0; kept_entry=0
while IFS= read -r f; do
  if grep -qE '^ReactorApp\.' "$OFFICIAL/$f"; then
    if [[ $kept_entry -eq 0 ]]; then kept_entry=1; echo "$f" >> "$MANIFEST"; else dropped=$((dropped+1)); fi
  else
    echo "$f" >> "$MANIFEST"
  fi
done < "$W/ok.txt"
[[ ! -s "$MANIFEST" ]] && { echo "语料为空，检查参数" >&2; exit 1; }

FILES=$(wc -l < "$MANIFEST")
echo "── 语料 $FILES 个文件（入口文件按 CS8802 规则移出 $dropped 个），探针编译 ──"

export DOTNET_CLI_UI_LANGUAGE=en
# 探针编不过**是预期结果**，不能让 dotnet 的退出码把脚本带崩。
tick "开始编译（这一步是全部耗时的大头：连着编 Reactor.uwp）"
dotnet build "$PROJ/Reactor.Migration.csproj" -c Debug -nologo -v:q > "$W/build.txt" 2>&1
tick "dotnet build 退出码 $?（非 0 = 语料里有搬不过来的代码，这正是要量的东西）"

# 归一化：反斜杠→斜杠、砍掉 `microsoft-ui-reactor/samples/` 以前的全部内容
# （注意不能按"第一个冒号"切——Windows 路径自己就带 `D:`，那样一条都匹配不上，
#  实测会让"零错误文件数"虚报成语料全数）、去掉 MSBuild 的项目后缀、按位置去重。
grep -P ': error CS' "$W/build.txt" \
  | tr '\\' '/' | sed -E 's|.*microsoft-ui-reactor/samples/||; s| \[.*||' \
  | sort -u > "$W/err.txt"
TOTAL=$(wc -l < "$W/err.txt")
# 独立卡点 = 去重后的"文件(行,列)"。一个卡点可以同时缺两个名字，所以它比错误条数小；
# 而"补一个类型能消掉多少条错"看的是名字那一列，两者一起才读得准。
POS=$(grep -oP '^[^(]+\([0-9]+,[0-9]+\)' "$W/err.txt" | sort -u | wc -l)
cut -d'(' -f1 "$W/err.txt" | sort -u > "$W/dirty.txt"
CLEAN=$(comm -23 <(sort "$MANIFEST") "$W/dirty.txt" | wc -l)

grep -oP 'error \KCS[0-9]+' "$W/err.txt" | sort | uniq -c | sort -rn > "$W/codes.txt"

# 错误码 → 缺的名字（英文文案，见上面坑 1）。CS0246/CS0103/CS0234 都**带位置**抽，
# 因为 C# 的特性简写 `[X]` 会让同一个卡点响两条（`X` 与 `XAttribute`），
# 不按位置归并的话这一族的"次数"直接翻倍（实测 `GenerateReactorWrapper` 50 条 = 25 个卡点）。
: > "$W/posname.raw.txt"
# 注意 `: error` 前面**没有空格**（MSBuild 的格式是 `文件(行,列): error CSxxxx:`）。
# 早先按 ` : error` 写，一条都没匹配上，sed 原样吐出整行错误文本，
# 于是"名字"列全是文件路径，分桶全废 —— 所以下面加了断言，不许再静默发生。
grep -E 'error CS(0246|0103)' "$W/err.txt" \
  | sed -E "s|^(.*): error CS[0-9]+: [^']*'([^']+)'.*|\2\t\1|" >> "$W/posname.raw.txt" || true
grep 'error CS0234' "$W/err.txt" \
  | sed -E "s|^(.*): error CS0234: [^']*'([^']+)' does not exist in the namespace '([^']+)'.*|\3.\2\t\1|" >> "$W/posname.raw.txt" || true
sort -u "$W/posname.raw.txt" > "$W/posname.uniq.txt"

# 同位置既然同时报了 `X` 和 `XAttribute`，那就是一个卡点（编译器两种拼法都试了一遍），
# 留**长名**：`XAttribute` 才是官方 src 里真实声明的类型名，留短名会让它查不到归属、
# 把作者向特性一路误判成"第三方包"。
awk -F'\t' '
  { seen[$1 FS $2]=1; order[++n]=$1 FS $2 }
  END {
    for (i = 1; i <= n; i++) {
      split(order[i], a, FS)
      if (a[1] !~ /Attribute$/ && ((a[1] "Attribute" FS a[2]) in seen)) continue
      print order[i]
    }
  }' "$W/posname.uniq.txt" | sort > "$W/posname.txt"

# 其余码型（成员/重载/参数）没有"属性简写"这种双报问题，直接抽名字。
grep -E 'error (CS1061|CS0117)' "$W/err.txt" | grep -oP "'\K[^']+' does not contain a definition for '[^']+'" \
  | sed -E "s/' does not contain a definition for '/\./; s/'$//" > "$W/names_other.txt" || true
grep 'error CS1501' "$W/err.txt" | grep -oP "No overload for method '\K[^']+" | sed 's/$/ (重载)/' >> "$W/names_other.txt" || true
grep 'error CS7036' "$W/err.txt" | grep -oP "No argument is given for the required parameter '\K[^']+" | sed 's/$/ (缺参)/' >> "$W/names_other.txt" || true

# 泛型在诊断里写成 `IDataSource<>` / `Page<,>`，声明处却没有元数；计数前就剥掉，
# 免得同一条缺口裂成两行（一行查到归属、一行查不到，桶就自相矛盾）。
cut -f1 "$W/posname.txt" | sed -E 's/<[^>]*>$//' | sort | uniq -c | sort -rn > "$W/names_raw.txt"
sort "$W/names_other.txt" | uniq -c | sort -rn >> "$W/names_raw.txt"
# 同一个名字可能既来自 CS0246 又来自 CS1061，按名字把次数并起来。
# 名字可能带空格注记（`(重载)` / `(缺参)`），所以按"行首数字之后的全部"取名字，不能用默认分列。
awk '{ name = $0; sub(/^ *[0-9]+ +/, "", name); s[name] += $1 } END { for (k in s) printf "%d\t%s\n", s[k], k }' "$W/names_raw.txt" \
  | sort -t$'\t' -k1,1rn > "$W/names_sorted.txt"

# 断言：抽出来的"名字"列里不许残留诊断文本，也不许是空的。
# 这条是本轮踩出来的：` : error` 少写一个冒号位置，sed 一条没匹配上，
# 660 行"名字"全是文件路径，分桶出来 `真缺口 = 0` 却没有任何地方响。
if grep -q 'error CS' "$W/names_sorted.txt"; then
  echo "致命：名字抽取没生效（抽出来的是整行诊断文本），分桶不可信 —— 检查上面的 sed 与英文文案" >&2
  exit 1
fi
if [[ -s "$W/err.txt" && ! -s "$W/names_sorted.txt" ]]; then
  echo "致命：有错误却一个名字都没抽出来，抽取判据已失效" >&2
  exit 1
fi

# ── 分桶：这条卡点到底该谁改 ────────────────────────────────────────
# 四个**客观集合**，全部现场从权威来源生成，不维护白名单：
#   offdecl   官方 `src/<项目>` 里声明过的名字（类型名 + 命名空间），带项目名
#   sampdecl  官方 `samples/` 自己声明的名字（示例内部类型，不是库的账）
#   meta      UWP 的编译面：平台 UnionMetadata + 我们引用的那版 WinUI 2 winmd 里的字符串
#   判定顺序：官方库声明过 → 按项目分"核心包（要补）/ 别的包（范围决定）"；
#             示例自己声明 → 语料切片问题；UWP 面上有 → 写法层（改引用）；都没有 → 外部依赖。
# 为什么要换判据：上一版用"这个名字在我们源码里出现过没有"，而 `rg` 的标识符集合
# 装的是**简单名**，点分名字（`Windows.UI.Xaml.Media.Animation`）一条都匹配不上，
# 于是整族命名空间被误判成"真缺口"——第一版读数 202 个调用点里 19 个是这条假账。
OFFROOT="$(cd "$OFFICIAL/.." && pwd)"
: > "$W/offdecl.txt"; : > "$W/sampdecl.txt"
# 声明抽取：`record struct X` / `record class X` 必须排在光秃秃的 `record` 前面，
# 否则 `-o` 的非重叠匹配会在 "record struct" 处吃掉 "struct"，X 就永远抽不到
# （实测 `RowKey` 是 `public readonly record struct RowKey(string Value)`，
#  第一版把它判成了第三方包 —— 五处调用点的账记错地方）。
DECL_RE='(?:^|[^[:alnum:]._$])(class|struct|interface|enum|delegate)[[:space:]]+\K[A-Za-z_][A-Za-z0-9_]*|(?:^|[^[:alnum:]._$])record[[:space:]]+(?:class|struct)[[:space:]]+\K[A-Za-z_][A-Za-z0-9_]*|(?:^|[^[:alnum:]._$])record[[:space:]]+\K[A-Za-z_][A-Za-z0-9_]*|^[[:space:]]*namespace[[:space:]]+\K[A-Za-z0-9_.]+'
tick "扫官方 src（722 个 .cs，按项目登记声明过的名字）"
for p in "$OFFROOT"/src/*/; do
  pn=$(basename "$p")
  grep -rhoP --include='*.cs' "$DECL_RE" "$p" | sort -u | sed "s|^|$pn\t|" >> "$W/offdecl.txt"
done
grep -rhoP --include='*.cs' "$DECL_RE" "$OFFICIAL" | sort -u > "$W/sampdecl.txt"
tick "官方 src/samples 名字集合就绪：$(wc -l < "$W/offdecl.txt") / $(wc -l < "$W/sampdecl.txt") 行"

# UWP 编译面。SDK 新版只发一个 Windows.winmd，旧版按 contract 分文件，两种都认；
# Mux 的版本号直接从我们的 csproj 里读，免得尺子跟着包版本过期。
MUXVER=$(sed -nE 's:.*Include="Microsoft\.UI\.Xaml" Version="([^"]+)".*:\1:p' "$ROOT/Reactor.uwp/Reactor.uwp.csproj" | head -1)
MUX="$HOME/.nuget/packages/microsoft.ui.xaml/${MUXVER}/lib/uap10.0/Microsoft.UI.Xaml.winmd"
PDIR=$(find "/c/Program Files (x86)/Windows Kits/10/UnionMetadata" -maxdepth 1 -mindepth 1 -type d -name '10.0.*' 2>/dev/null | sort -V | tail -1)
PLATFORM=""
for f in Windows.winmd Windows.Foundation.UniversalApiContract.winmd; do
  [[ -n "$PDIR" && -f "$PDIR/$f" ]] && { PLATFORM="$PDIR/$f"; break; }
done
: > "$W/meta.txt"
META_OK=1
if [[ -n "$PLATFORM" && -f "$MUX" ]]; then
  rg -a -oN --no-filename -e '[A-Za-z_][A-Za-z0-9_.]{2,}' "$PLATFORM" "$MUX" | sort -u > "$W/meta.txt"
else
  META_OK=0
  echo "警告：平台元数据（$PDIR）或 Mux winmd（v${MUXVER}）没找到，写法层这一档判不了，会被并进真缺口" >&2
fi

tick "分桶 $(wc -l < "$W/names_sorted.txt") 个名字"
tick "  输入集合：offdecl $(wc -l < "$W/offdecl.txt") 行、sampdecl $(wc -l < "$W/sampdecl.txt") 行、meta $(wc -l < "$W/meta.txt") 行"
tick "  名字样本：$(head -3 "$W/names_sorted.txt" | tr '\n' ' ')"
# 一枪 awk 做完，不要写成 bash 循环：每个名字起十几个 awk/grep，660 个名字就是上万个
# 进程，而 Windows 上 spawn 一个进程 20-30ms——实测单这一步要 5 分钟以上，看着像卡死。
# 判定顺序（判到就停）：
#   1. 官方 src 里**声明过**（按最长命名空间前缀匹配）→ 核心包 `Reactor` = 要补的真缺口，
#      别的项目 = 官方分包的范围决定；
#   2. `samples/` 自己声明过 → 语料切片问题，不是库的账；
#   3. UWP 元数据面上有（原名，或把 `Microsoft.UI` 换成 `Windows.UI` 之后的名字）→ 写法层，改引用；
#   4. 都没有 → 示例引的第三方包。
awk -F'\t' -v OFS='\t' -v B="$W/bucketed.txt" -v S="$W/buckets.txt" '
  FILENAME ~ /offdecl\.txt$/ {
    if (!(($2 SUBSEP $1) in seend)) { seend[$2, $1] = 1; proj[$2] = (proj[$2] == "" ? $1 : proj[$2] "," $1) }
    next
  }
  FILENAME ~ /sampdecl\.txt$/ { samp[$1] = 1; next }
  FILENAME ~ /meta\.txt$/     { meta[$1] = 1; next }
  {
    cnt = $1; disp = $2; raw = disp; sub(/[ (].*$/, "", raw)
    # 泛型在诊断里写成 `IDataSource<>` / `Page<,>`，声明处却是 `IDataSource`；
    # 不剥掉元数（arity）同一条缺口会裂成两行，一行查到归属、一行查不到。
    sub(/<.*$/, "", raw)
    m = split(raw, seg, ".")
    hit = ""; pref = ""
    for (k = 1; k <= m; k++) {
      pref = (k == 1 ? seg[1] : pref "." seg[k])
      if (pref in proj) hit = proj[pref]
    }
    mapped = raw; sub(/^Microsoft\.UI/, "Windows.UI", mapped)
    if (hit ~ /(^|,)Reactor(,|$)/)        b = "real"
    else if (hit != "")                   b = "otherpkg"
    else if ((raw in samp) || (seg[m] in samp)) b = "samples"
    else if ((raw in meta) || (mapped in meta) || (seg[m] in meta)) b = "writestyle"
    else                                  b = "external"
    extra = substr(disp, length(raw) + 1)
    if (extra !~ /^ \(/) extra = ""          # 只保留 (重载)/(缺参) 这类注记，丢掉泛型元数
    print cnt, raw extra, b, (b == "real" || b == "otherpkg" ? hit : "-") > B
    calls[b] += cnt; kinds[b]++
  }
  END { for (k in calls) print k, calls[k], kinds[k] > S }
' "$W/offdecl.txt" "$W/sampdecl.txt" "$W/meta.txt" "$W/names_sorted.txt"

# 每桶的调用点合计与条目数，按合计降序。
sort -t$'\t' -k2,2rn "$W/buckets.txt" -o "$W/buckets.txt"

# 按**文件**聚合：posname.txt 是「名字 × 位置」，这里把位置削成文件，再连到桶。
# 连接键两侧都要归一化：bucketed.txt 里的名字进桶前削过泛型元数与 (重载)/(缺参) 注记，
# posname.txt 里还留着，不归一化就会把泛型缺口漏成"这个文件没有真缺口"（假绿灯，比漏报更坏）。
# 一趟 awk，不写 bash 循环（见 坑 5）。
awk -F'\t' '
  function norm(s) { sub(/<.*$/, "", s); sub(/ \(.*$/, "", s); return s }
  FNR==NR { bk[norm($2)] = $3; next }
  {
    n = norm($1); f = $2; sub(/\([0-9]+,[0-9]+\)$/, "", f);
    key = n "\001" f; if (key in seen) next; seen[key] = 1;
    cnt[f]++; nm[f] = nm[f] "\001" n; bu[f] = bu[f] "\001" (bk[n] == "" ? "?" : bk[n]);
  }
  END { for (f in cnt) print cnt[f] "\t" f "\t" substr(nm[f], 2) "\t" substr(bu[f], 2) }
' "$W/bucketed.txt" "$W/posname.txt" | sort -n > "$W/perfile.txt"

cat > "$REPORT" <<'MD'
# 迁移探针：官方示例原样搬到我们库上的真实卡点

> 生成方式：`bash tools/migration/run_probe.sh`（默认小语料；`--full` 全量）。
> 语料清单在 `tests/Reactor.Migration/probe.manifest.txt`，探针工程是
> `tests/Reactor.Migration/Reactor.Migration.csproj`——**Library、不打包、不运行、只编译**，
> 文件从官方克隆的 `samples/` 直接 `Compile Include`，不拷进本仓库
> （所以它永远跟着官方 HEAD，也不引入第三方源码的许可负担）。本文是脚本产物，别手改。

**为什么用官方示例而不是我们写样例**：自己写只会写「我们已经会的那部分」，
探针永远绿、缺口永远看不见。`api_gap.sh` 那 471 个名义缺口回答的是"名字差集"，
回答不了"搬一段真代码会卡在哪"。这张表回答后者，所以它是排期队列。

MD

{
  echo "## 本次读数"
  echo
  echo "- 语料文件：**$FILES** 个（入口文件按 CS8802 规则只留第一个，移出 $dropped 个）"
  echo "- 编译零错误的文件：**$CLEAN** 个（其余 $((FILES - CLEAN)) 个至少有一处搬不过来）"
  echo "- 去重后的错误：**$TOTAL** 条，落在 **$POS** 个独立卡点上"
  bsum=$(awk -F'\t' '{s+=$2} END{print s+0}' "$W/buckets.txt")
  echo "- 分桶覆盖 **$bsum** 个「名字 × 位置」对（与 $POS 不相等是预期的：一个卡点可以缺两个名字，"
  echo "  而没有名字可抽的诊断（CS0227 / CS0538 / CS8802 那一族）不进桶）"
  if [[ $META_OK -eq 1 ]]; then metanote='已加载（写法层判得动）'; else metanote='**没加载到，写法层全被并进真缺口**'; fi
  echo "- 判据可用性：UWP 元数据面 $metanote"
  echo
  echo "## 按错误码分档"
  echo
  echo "| 错误码 | 条数 | 这一档是什么 |"
  echo "|---|---|---|"
  while read -r n code; do
    case "$code" in
      CS0246) d='类型或命名空间整段没有（缺元素类型 / 缺值类型 / 缺包装）' ;;
      CS0234) d='命名空间下没有该子命名空间（**公开面的分法不同**：官方把类型分到 .Hooks/.Data/.Layout/.Controls，我们集中在 .Core）' ;;
      CS0103) d='这个名字在当前上下文不存在（缺工厂 / 缺静态成员）' ;;
      CS1061) d='类型有、成员没有（缺属性或缺 fluent 修饰符）' ;;
      CS0117) d='静态类型上没有该成员' ;;
      CS1501) d='重载个数/形状对不上' ;;
      CS1503) d='参数类型对不上（就是那几处破坏性签名差的真身）' ;;
      CS7036) d='缺必填参数（默认值没给到官方那个形状）' ;;
      CS0029) d='类型之间不能隐式转换' ;;
      CS1729) d='构造子形状对不上' ;;
      CS8802) d='语料里带了两个顶层语句入口文件（语料切片问题，**不是缺口**）' ;;
      CS0535) d='没有实现接口成员' ;;
      CS0227) d='样本文本里有指针语法，需要 unsafe（编译选项问题，**不是缺口**）' ;;
      CS0260) d='同一名字既有声明又有类型（部分类 / 文件归属，语料切片问题）' ;;
      CS0538) d='接口列表里的名字不是接口（多为缺失类型的连带反应）' ;;
      *) d='（未归类，看原始 build 日志）' ;;
    esac
    echo "| $code | $n | $d |"
  done < "$W/codes.txt"
  echo
  echo "## 卡点分桶（先问「这条该谁改」，再排队）"
  echo
  echo '判据全部现场从权威来源生成，不维护白名单：**官方 `src/<项目>` 里声明过这个 name 没有**、'
  echo '**`samples/` 里自己声明过没有**、**UWP 的编译面（平台 UnionMetadata + 我们引用的那版'
  echo 'WinUI 2 winmd）里有这个字符串没有**。三问依次判，判到就停。'
  echo
  echo "| 桶 | 卡住的调用点数 | 名字条数 | 这一档怎么处理 |"
  echo "|---|---|---|---|"
  while IFS=$'\t' read -r key calls kinds; do
    case "$key" in
      real) d='**补 API**：官方核心包 `src/Reactor` 里有、我们编不出来。这就是队列' ;;
      otherpkg) d='**范围决定**：官方把它放在核心包之外的项目里（`Reactor.Advanced` 的 Charting/Docking、`Reactor.Wrappers.Abstractions` 的源码生成特性…），那一包我们没搬' ;;
      writestyle) d='**改引用**：UWP 面上有这个类型，只是官方从 WinUI 3 合并后的 `Microsoft.UI.Xaml.*` 引用它（写法层，与补 API 分账）' ;;
      samples) d='**不是缺口**：这个名字由示例自己声明，是语料切片/项目引用没带全（见边界 3）' ;;
      external) d='**不是缺口**：官方 src 与 samples 都没有、UWP 面上也没有 —— 示例引的第三方包（`Microsoft.Data.Sqlite`、Copilot SDK 那一族）' ;;
      *) d='（未归类）' ;;
    esac
    echo "| $key | $calls | $kinds | $d |"
  done < "$W/buckets.txt"
  echo
  echo "### 真缺口（real）——排期就按这张表（按卡住的调用点数降序，全列）"
  echo
  echo '| 次数 | 名字 | 官方 src 里的位置 | 大致是什么 |'
  echo '|---|---|---|---|'
  awk -F'\t' '$3=="real"' "$W/bucketed.txt" | while IFS=$'\t' read -r n name _ proj; do
    case "$name" in
      *Element) k='缺的元素类型' ;;
      Use*) k='缺的钩子' ;;
      Command*|*Command*) k='命令族' ;;
      AsyncValue*|LoadState|Page*) k='数据族（异步值 / 分页 / 加载态）' ;;
      Microsoft.UI.Reactor.Hooks*) k='钩子分节' ;;
      Microsoft.UI.Reactor.Data*) k='数据分节' ;;
      Microsoft.UI.Reactor.Layout*) k='布局分节' ;;
      Microsoft.UI.Reactor.Controls*) k='控件分节' ;;
      *) k='' ;;
    esac
    echo "| $n | \`$name\` | ${proj:-?} | $k |"
  done
  echo
  echo "### 按文件反推：补哪个名字能让**整个文件**转绿"
  echo
  echo '上面那张表数的是调用点，这一张数的是**文件**：把每个文件被哪些不同的名字卡住聚合起来'
  echo '（同一个名字在一个文件里出现多次只算一次）。只有「这个文件的全部卡点就一个名字，'
  echo '且这个名字在 real 桶」的文件，才是补一个 API 就整文件搬过来的文件——'
  echo '其余文件要么缺多个名字，要么同时还卡在写法层/第三方，补 API 也转不了绿。'
  echo
  nf1=$(awk -F'\t' '$1==1 && $4=="real"' "$W/perfile.txt" | wc -l)
  nf1any=$(awk -F'\t' '$1==1 {c[$4]++} END{for(k in c) printf "%s %s ", k, c[k]}' "$W/perfile.txt")
  echo "| 一个文件被几个名字卡住 | 文件数 |"
  echo "|---|---|"
  awk -F'\t' '{h[$1]++} END{for(k in h) print k"\t"h[k]}' "$W/perfile.txt" | sort -n |
    while IFS=$'\t' read -r k v; do echo "| $k | $v |"; done
  echo
  echo "只有 1 个卡点的文件按桶分：$nf1any。其中**真缺口独占**的有 **$nf1** 个文件，按名字分组："
  echo
  echo '| 补这个名字能整文件转绿 | 文件 |'
  echo '|---|---|'
  awk -F'\t' '$1==1 && $4=="real" {n[$3]++} END{for(k in n) print n[k]"\t"k}' "$W/perfile.txt" | sort -rn |
    while IFS=$'\t' read -r v name; do echo "| $v | \`$name\` |"; done
  echo
  echo "### 官方放在核心包之外（otherpkg）：搬不搬是范围决定，不是能力缺口"
  echo
  echo '| 次数 | 名字 | 官方项目 |'
  echo '|---|---|---|'
  awk -F'\t' '$3=="otherpkg"' "$W/bucketed.txt" | while IFS=$'\t' read -r n name _ proj; do
    echo "| $n | \`$name\` | ${proj:-?} |"
  done
  echo
  echo "### 写法层（writestyle）：改 using 就行，逐类型映射表另开"
  echo
  echo '| 次数 | 名字 |'
  echo '|---|---|'
  awk -F'\t' '$3=="writestyle"' "$W/bucketed.txt" | while IFS=$'\t' read -r n name _; do
    echo "| $n | \`$name\` |"
  done
  echo
  echo "### 不是我们的账（samples + external）：列出来是为了让上面两张表可信"
  echo
  echo '| 次数 | 名字 | 桶 |'
  echo '|---|---|---|'
  awk -F'\t' '$3=="samples" || $3=="external"' "$W/bucketed.txt" | while IFS=$'\t' read -r n name b proj; do
    echo "| $n | \`$name\` | $b |"
  done
  echo
  echo "## 边界（读之前先看）"
  echo
  echo '1. **`Microsoft.UI.Xaml` 那一族不是我们的 API 缺口。** 官方跑 WinUI 3，平台控件与 Mux 控件'
  echo '   同在 `Microsoft.UI.Xaml.Controls`；UWP 侧拆成 `Windows.UI.Xaml.Controls` 与'
  echo '   `Microsoft.UI.Xaml.Controls` 两半。这类要的是**逐类型改引用**（`Button` 归平台、'
  echo '   `NumberBox` 归 Mux），是"写法层"的活，与本文"补了就能搬"这张账分开算。'
  echo '   实测官方 354 个示例 `.cs` 里 263 个（74%）碰这一族。'
  echo '2. **"次数"是卡住的调用点数，不是缺口个数。** 一个缺失类型会让每个使用点各响一条 CS0246'
  echo '   （这正是它比名义缺口有用的地方：它衡量搬不动的代码量）；缺口个数看 `api-gap.md` §1。'
  echo '   特性的 `Attribute` 简写双报已按"同一位置只留长名"归并（`[X]` 会同时报 `X` 与 `XAttribute`，'
  echo '   实测不归并时 `GenerateReactorWrapper` 一族虚高到 50；留短名则查不到官方声明，会把作者向'
  echo '   特性误判成第三方包）。泛型的元数（`IDataSource<>`、`Page<,>`）也在计数前剥掉。'
  echo '3. 按目录整体取语料时文件之间互相引用，**漏一个文件会让它的引用方一起报错**，那一档落在'
  echo '   `samples` 桶里。逐 app 取目录、或取单文件，别取半个目录。'
  echo '4. 元数据面的判据是"字符串在 winmd 里出现过"，winmd 的字符串堆同时装**定义**与**引用**'
  echo '   （TypeRef），所以它回答的是"这个坐标在 UWP 上存在吗"，正好是写法层要问的；'
  echo '   代价是极短的名字（`Page`、`Item`）可能因为无关的同号字符串被判进写法层。读桶 3 时留意。'
  echo '5. "补一个名字就整文件转绿"只统计**编译面**，不保证语义：官方示例里有些文件把类型名'
  echo '   写对了但依赖的是那个包的运行时行为（例如 Charting 的示例即使能编也不会有图）。'
  echo '   它衡量的是"搬这段代码要动几处"，不是"搬完能不能跑"——后者只有真机验证说得清。'
} >> "$REPORT"

echo
echo "── 读数已写 $REPORT ──"
echo "文件 $FILES，零错误 $CLEAN，去重错误 $TOTAL，独立卡点 $POS"
echo "── 错误码 ──"; head -12 "$W/codes.txt"
echo "── 分桶（桶 / 调用点数 / 名字条数）──"; cat "$W/buckets.txt"
echo "── 补一个名字就整文件转绿的文件数："$(awk -F'\t' '$1==1 && $4=="real"' "$W/perfile.txt" | wc -l)"──"
echo "── 真缺口前 20（次数=卡住的调用点数）──"
awk -F'\t' '$3=="real"' "$W/bucketed.txt" | head -20
