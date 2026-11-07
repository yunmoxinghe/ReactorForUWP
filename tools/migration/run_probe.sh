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
#   bash tools/migration/run_probe.sh --full --single      # 退回旧口径：354 个文件挤一个编译单元
#   OFFICIAL=/x/samples bash tools/migration/run_probe.sh  # 官方克隆不在兄弟目录时覆盖
#   KEEP=/tmp/probe bash tools/migration/run_probe.sh       # 中间文件留在 /tmp/probe（判据出问题时看）
#   bash tools/migration/run_probe.sh --full               # 分组口径是**默认**（口径修正，见坑 6）
#   PROBE_NOREWRITE=1 bash tools/migration/run_probe.sh     # 旁路改写副本层，读历史口径（批 1 之前）的数
#
# 产出：
#   tests/Reactor.Migration/probe.manifest.txt   语料清单（进 git，可 diff）
#   docs/parity/migration-blockers.md            读数（进 git，脚本产物，别手改）
#   tools/migration/out-of-scope.md              范围决定登记（人工维护；Charting 单列一桶的依据）
#
# 十一条踩过的坑（都写在处理逻辑里，改脚本前先读）：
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
#   6. 【2026-10-17 实测，这条最贵】Roslyn 在**同一次编译**里只要见到一个声明层的
#      未解析名字（基类 / 接口列表上的 CS0246、CS0234），就**跳过整批方法体绑定**：
#      CS0103 / CS1061 / CS0117 / CS7036 / CS0144 一条都不报。最小复现（在探针工程里
#      放两个文件）：`sealed class Base14 : NoSuchBase;` 一句就足以让另一个干净文件里
#      `FlexColumn(NoSuchSymbolAtAll())` 的两个 CS0103 全部消失；删掉那句，两条立刻回来。
#      后果：354 个文件挤一个编译单元时，"缺工厂方法 / 缺 fluent 成员 / 缺重载"这一整族
#      系统性隐身，"零错误文件数"是虚高。所以默认口径改成**分组**（--split 是默认，
#      --single 才退回旧口径）：按官方 sample 的项目目录（`apps/<x>` 算一层）分成 34 组
#      各编一次，组内 sibling 引用仍成立，跨组吞报没了。剩下的**组内**吞报用
#      "携带声明级错误的文件数"如实标成下界
#      ——那些文件要等它缺的类型补上以后，下一轮才读得出它的 body 层。
#      这也是"官方示例里 .Flex( / FlexColumn / FlexRow 调用上百处、旧读数却一个不响"的
#      解释——不是我们的库有这些名字（全仓 grep 零命中），是编译器没报。
#   7. "没编"和"全绿"在错误列表里长得一模一样，所以**每组必须正面出声**：探针工程的
#      LoadProbeManifest 会打 `PROBE-COMPILE-COUNT n`，脚本按组核对它等于该组清单行数，
#      并对任何 `error MSB`（工程级失败）直接判死。实测这一条抓到了什么：csproj 的
#      XML 注释里写了个带连续两减号的开关名 → MSB4025 整个工程加载失败 → 34 组全部
#      "编译成功、零错误"，读数报出"354 个文件全部搬得动"。没有这条自检，假绿灯一路放行。
#   8. 分桶判据也会记错账，而它错得**看起来更像进度**。"官方 src 里声明过这个 name 没有"原本
#      只抽类型名，于是缺工厂那一族（`FlexColumn` / `SubHeading` / `UseWindowSize` 响的是 CS0103）
#      查不到归属，掉进 external"第三方包"——队列于是说"这事不归我们"。把成员名无条件并进同一个
#      集合更坏：`Button` 既是官方工厂方法名也是 CS0246 里那个类型名，无条件并就把
#      Button/Brush/Grid/ListBox/TextBlock/TextBox/TreeNode 全记成"补 API"。
#      现行口径见 METHOD_RE 那段：**两套集合 + 按诊断码型设闸门**。换判据要把新旧读数的等式列出来
#      核对（实测 B→C：external 迁 22 点 + writestyle 迁 14 点 = real +36 点，名字 33→43）。
#   9. **库自己编不过时，探针照样出声，而且听起来像进度。** 分组口径为了快，每组是
#      `-p:BuildProjectReferences=false`——它不重建库，只吃 `bin` 里**现成的那一份 dll**。
#      于是库 Build FAILED 的时候，语料照样编、错误照样数、文档照样更新，读数和真库脱钩。
#      实测：桥接别名表（`Reactor.uwp/MigrationBridge/Usings.cs`）被 SDK 默认 Compile glob
#      编进本库，它的 `global using SelectionChangedEventArgs = …` 和 `Handlers.Pivot.cs` /
#      `Handlers.Tabs.cs` 各自的同名**文件级**别名相撞（CS1537）→ 全库编不过 →
#      那一次报出的"零错误 214 / writestyle 0（桥接清零）/ real 44 点 30 名"是**旧库的账**，
#      并且同一批名字在两次运行里从 writestyle 错落到 external/real，分桶本身不可复现。
#      修法两头：`Reactor.uwp.csproj` 加 `<Compile Remove>`（桥接是给消费方的，本库不引）+
#      下面预编那一步加致命闸门。**读数若与上一次只在小数位不同，先怀疑闸门有没有跳过。**
#   10. **按文件聚合吃的是「名字 × 位置」，而成员级诊断以前没有位置** ⇒ 那张"补一个名字就
#      整文件转绿"的表看不见 CS0117 / CS1061 / CS1501 / CS7036。实测：`WindowSpec` 补上类型后，
#      `apps/window-styles/Program.cs` 的 19 条错里 16 条是成员级，修表前它只报 1 个卡点、
#      被列进"补一个名字就整文件转绿"，修表后是 16 个。详见处理逻辑里那段（为什么不并进
#      posname.txt：同一条缺口会在 names_raw 里出现两遍，分桶"调用点数"直接翻倍）。
#   11. **带路径参数跑一次，`probe.manifest.txt` 和 `migration-blockers.md` 双双被覆写**
#      （两个都是脚本产物、都进 git）。实测本轮为了查坑 10 跑了一次
#      `run_probe.sh apps/window-styles`，清单从 354 行变 1 行——靠 `git checkout --` 才救回来。
#      定点查一条语料前先备份，查完必须 `--full` 重跑一遍再交。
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

# 口径开关：分组（默认，可信）/ 单次编译（快，但坑 6 的吞报会压低读数）。
SPLIT=1; FULL=0
targets=()
for a in "$@"; do
  case "$a" in
    --full) FULL=1 ;;
    --split) SPLIT=1 ;;
    --single) SPLIT=0 ;;
    *) targets+=("$a") ;;
  esac
done

if [[ $FULL -eq 1 ]]; then
  (cd "$OFFICIAL" && find . -name '*.cs' | sed 's|^\./||' | sort) > "$W/want.txt"
elif [[ ${#targets[@]} -gt 0 ]]; then
  : > "$W/want.txt"
  for a in "${targets[@]}"; do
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

# 归组：官方 samples 的项目边界就是"哪些文件本来编在一起"。`apps/` 下面一层才是
# 一个 app，所以 apps 取两段，其余取第一段；根目录散文件归 (根目录)。
# 一枪 awk 做完（每个文件起一个 awk = 354 次 spawn，白烧十几秒，见坑 5）。
awk '{
  if ($0 ~ /^apps\//)          { split($0, a, "/"); g = a[1] "/" a[2] }
  else if (index($0, "/") > 0) { split($0, b, "/"); g = b[1] }
  else                          g = "(根目录)"
  print g "\t" $0
}' "$W/ok.txt" > "$W/grouped.tsv"

# 入口文件（顶层语句 `ReactorApp.`）一个编译单元只许有一个：多带一个就只响 CS8802，
# 把真正的缺口盖住。所以按编译单元的粒度去重——分组口径下"每组各留第一个"，
# 单次口径下"全局只留第一个"。被移出的文件**不进语料清单**，也要在报告里计数，
# 否则"零错误文件数"会把它算成绿（这是分母问题，比漏报更难被发现）。
# 入口判定只做一遍（每个文件起一个 grep = 354 次 spawn ≈ 十几秒白烧，见坑 5）：
# 一次 grep -l 把带顶层语句入口的文件全列出来，后面按这张表查。
cut -f2 "$W/grouped.tsv" > "$W/paths.txt"
(cd "$OFFICIAL" && xargs -d '\n' -r grep -lE '^ReactorApp\.' < "$W/paths.txt") | sort > "$W/entry.txt"
is_entry() { grep -qxF "$1" "$W/entry.txt"; }

: > "$MANIFEST"; dropped=0
if [[ $SPLIT -eq 1 ]]; then
  declare -A kept_entry=()
  while IFS=$'\t' read -r g f; do
    if is_entry "$f"; then
      if [[ -z "${kept_entry[$g]:-}" ]]; then kept_entry[$g]=1; echo "$f" >> "$MANIFEST"; else dropped=$((dropped+1)); fi
    else
      echo "$f" >> "$MANIFEST"
    fi
  done < "$W/grouped.tsv"
else
  kept_any=0
  while IFS=$'\t' read -r g f; do
    if is_entry "$f"; then
      if [[ $kept_any -eq 0 ]]; then kept_any=1; echo "$f" >> "$MANIFEST"; else dropped=$((dropped+1)); fi
    else
      echo "$f" >> "$MANIFEST"
    fi
  done < "$W/grouped.tsv"
fi
[[ ! -s "$MANIFEST" ]] && { echo "语料为空，检查参数" >&2; exit 1; }

# 本次**真的编进去**的文件（= CLEAN 的分母）。分组口径下就是清单全集；
# 单次口径下清单里非首个的入口文件不会进编译，必须从分母剔掉。
: > "$W/built.txt"
if [[ $SPLIT -eq 1 ]]; then
  cp "$MANIFEST" "$W/built.txt"
else
  first_entry=$(while IFS=$'\t' read -r g f; do is_entry "$f" && { echo "$f"; break; }; done < <(sort "$MANIFEST"))
  while IFS= read -r f; do
    if is_entry "$f" && [[ "$f" != "$first_entry" ]]; then continue; fi
    echo "$f" >> "$W/built.txt"
  done < "$MANIFEST"
fi

FILES=$(wc -l < "$W/built.txt")
MODE=分组
[[ $SPLIT -eq 0 ]] && MODE=单次
echo "── 语料 $(wc -l < "$W/ok.txt") 个文件 ｜ 本次编译 $FILES 个（$MODE 口径，入口文件按 CS8802 规则移出 $dropped 个）──"

# ── 改写副本层（批 1·writestyle，映射表 tools/migration/writestyle-map.tsv）──────────
# 官方克隆一个字节不改：把本次真编进去的文件（built.txt）拷到临时副本根，按映射表
# 逐条机械替换（tools/migration/rewrite-samples.sh），编译的 OfficialRoot 指向副本根；
# 分桶判据（官方 src / samples 名字扫描）仍用原克隆，不受影响。
# 副本根刻意带 `microsoft-ui-reactor/samples` 后缀：下面的错误路径归一化按这个标记切（坑 2）。
# 与"未改写"的历史口径对比时用 PROBE_NOREWRITE=1 跑（改写层整体旁路，RW=原克隆）。
RW="$W/msre/microsoft-ui-reactor/samples"
if [[ "${PROBE_NOREWRITE:-0}" == "1" ]]; then
  tick "PROBE_NOREWRITE=1：旁路改写副本层，直接用官方克隆编（历史口径）"
  RW="$OFFICIAL"
else
  tick "改写副本层：按 writestyle-map.tsv 生成副本（官方克隆只读）"
  bash "$ROOT/tools/migration/rewrite-samples.sh" "$OFFICIAL" "$RW" "$W/built.txt" > "$W/rewrite_summary.txt" 2>&1
  rrc=$?
  if [[ $rrc -ne 0 ]]; then
    echo "致命：改写副本层失败（退出码 $rrc），读数作废" >&2
    tail -5 "$W/rewrite_summary.txt" >&2
    exit 1
  fi
  cat "$W/rewrite_summary.txt"
  # 正面自检（同 PROBE-COMPILE-COUNT 的理由，坑 7）：该拷的必须都拷到，
  # "没拷到"和"改写后零错误"在错误列表里长得一模一样。
  got=$(grep -oP 'COPIED \K[0-9]+' "$W/rewrite_summary.txt" | tail -1)
  if [[ "${got:-}" != "$FILES" ]]; then
    echo "致命：改写副本层只拷了 ${got:-没出声} 个文件，应为 $FILES 个 —— 读数作废" >&2
    exit 1
  fi
fi

export DOTNET_CLI_UI_LANGUAGE=en
# 探针编不过**是预期结果**，不能让 dotnet 的退出码把脚本带崩。
: > "$W/build.txt"
if [[ $SPLIT -eq 1 ]]; then
  tick "预编 src/Reactor + 还原探针工程（一次；后面每组都吃现成的）"
  # 【新坑，本脚本头注的第 9 条 / 总账第 16 条】库必须**自己**编得过，否则每组吃的都是上一份旧 dll，而旧 dll 一样能编语料、
  # 一样出声、读数一样"看着正常"。实测：桥接别名表被 SDK glob 编进本库，
  # 它的 global using 和两个 handler 文件的同名文件级别名相撞（CS1537）→
  # 库 Build FAILED → 探针照跑、文档照更新，"零错误 214 / real 44 点"其实是旧库的读数。
  # 后面每组用 -p:BuildProjectReferences=false（为了快），所以**这里没有第二次机会**。
  dotnet build "$ROOT/src/Reactor/Reactor.csproj" -c Debug -nologo -v:q >> "$W/build.txt" 2>&1
  librc=$?
  if [[ $librc -ne 0 ]] || grep -q 'error CS' "$W/build.txt"; then
    echo "致命：src/Reactor 自身编不过（退出码 $librc），探针每组将吃旧 dll，读数作废" >&2
    grep -oP 'error CS[0-9]+.*' "$W/build.txt" | head -5 >&2
    exit 1
  fi
  dotnet build "$PROJ/Reactor.Migration.csproj" -c Debug -nologo -v:q -t:Restore >> "$W/build.txt" 2>&1
  cut -f1 "$W/grouped.tsv" | sort -u > "$W/groups.txt"
  # 只编清单里有的组（被移出的入口文件所在组仍要有成员才成立）
  sort "$W/built.txt" > "$W/built.sorted.txt"
  gtot=$(wc -l < "$W/groups.txt"); gi=0; ncomp=0
  while IFS= read -r g; do
    gi=$((gi+1))
    awk -F'\t' -v g="$g" '$1==g {print $2}' "$W/grouped.tsv" | sort > "$W/grp.txt"
    comm -12 "$W/grp.txt" "$W/built.sorted.txt" > "$W/mf.txt"
    [[ -s "$W/mf.txt" ]] || { continue; }
    mfw=$(cygpath -w "$W/mf.txt" 2>/dev/null || echo "$W/mf.txt")
    ncomp=$((ncomp+1))
    tick "组 $gi/$gtot：$g（$(wc -l < "$W/mf.txt") 个文件）"
    dotnet build "$PROJ/Reactor.Migration.csproj" -c Debug -nologo -v:m --no-incremental \
      --no-restore -p:BuildProjectReferences=false -p:ProbeManifest="$mfw" \
      -p:OfficialRoot="$RW" > "$W/grp_build.txt" 2>&1
    cat "$W/grp_build.txt" >> "$W/build.txt"
    # 正面自检：这一组**真的**编进去几个文件（探针工程的 target 会报 PROBE-COMPILE-COUNT）。
    # 对不上就停：探针的失败模式是"没编"，而"没编"和"全绿"在错误列表里长得一模一样
    # （实测：csproj 注释里写了个带连续两减号的开关名 → MSB4025 工程加载失败 →
    #  读数报"354 个文件零错误"，一轮假绿灯全数通过）。
    got=$(grep -oP 'PROBE-COMPILE-COUNT \K[0-9]+' "$W/grp_build.txt" | tail -1)
    want=$(wc -l < "$W/mf.txt")
    if [[ "${got:-}" != "$want" ]]; then
      echo "致命：组 $g 报告编了 ${got:-没出声} 个文件，清单里是 $want 个 —— 这一组没编，读数作废" >&2
      grep -oP 'error MSB[0-9]+.*' "$W/grp_build.txt" | head -3 >&2
      exit 1
    fi
  done < "$W/groups.txt"
  tick "分组编译完成（$gtot 组，实际编译 $ncomp 次）"
else
  tick "开始编译（这一步是全部耗时的大头：连着编 src/Reactor）"
  dotnet build "$PROJ/Reactor.Migration.csproj" -c Debug -nologo -v:m \
    -p:OfficialRoot="$RW" > "$W/build.txt" 2>&1
  ncomp=1
  tick "dotnet build 退出码 $?（非 0 = 语料里有搬不过来的代码，这正是要量的东西）"
  got=$(grep -oP 'PROBE-COMPILE-COUNT \K[0-9]+' "$W/build.txt" | tail -1)
  [[ "${got:-}" == "$FILES" ]] || { echo "致命：单次编译报告编了 ${got:-没出声} 个文件，应为 $FILES 个" >&2; exit 1; }
fi

# 工程级的失败（MSB 那一族）不是缺口，是**尺子坏了**：不拦它就会把"没编"读成"全绿"。
if grep -q 'error MSB' "$W/build.txt"; then
  echo "致命：探针/框架工程自身没编起来（下面这几条 MSB 错与语料无关）" >&2
  grep -oP 'error MSB[0-9]+.*' "$W/build.txt" | sort -u | head -5 >&2
  exit 1
fi
NCOMP=$ncomp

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
# 分母是**本次真编进去的文件**（$W/built.txt），不是清单全集：
# 被 CS8802 规则移出的入口文件从没进过编译，算它"零错误"就是假绿灯。
sort "$W/built.txt" > "$W/built.sorted.txt"
CLEAN=$(comm -23 "$W/built.sorted.txt" "$W/dirty.txt" | wc -l)

# 形状码：错误出在**探针工程的形状**上，不是我们的 API 缺失。
#   CS8802 一个编译单元里两个顶层语句入口（语料切片）
#   CS8805 顶层语句要求 OutputType 是可执行（探针刻意是 Library：不打包、不运行）
#   CS0227 样本文本里有指针，要 unsafe（编译选项）
#   CS0260 同一名字既有声明又有部分类（文件归属，语料切片）
# 这一档单列：算进"搬不过来"是冤枉我们，算进"零错误"是撒谎。
SHAPE_CODES='CS8802|CS8805|CS0227|CS0260'
grep -oP '^[^(]+\([0-9]+,[0-9]+\): error ('"$SHAPE_CODES"')' "$W/err.txt" \
  | cut -d'(' -f1 | sort -u > "$W/shapeon.txt"
grep -oP '^[^(]+\([0-9]+,[0-9]+\): error CS[0-9]+' "$W/err.txt" \
  | grep -vP ' error ('"$SHAPE_CODES"')$' | cut -d'(' -f1 | sort -u > "$W/dirty_real.txt"
SHAPE_ONLY=$(comm -23 "$W/shapeon.txt" "$W/dirty_real.txt" | wc -l)
MOVABLE=$((CLEAN + SHAPE_ONLY))

grep -oP 'error \KCS[0-9]+' "$W/err.txt" | sort | uniq -c | sort -rn > "$W/codes.txt"

# ── 吞报审计（坑 6）──────────────────────────────────────────────
# 声明级码：打在类型声明上的未解析名字（坑 6 的触发者）与形状问题。
# body 级码：打在方法体内的名字/成员/重载问题（会被吞掉的那一族）。
DECL_CODES='CS0246|CS0234|CS0538|CS0305|CS0260|CS8802|CS0227'
BODY_CODES='CS0103|CS1061|CS0117|CS1501|CS1503|CS7036|CS0029|CS1729|CS0144|CS0122|CS0120|CS1545|CS0411|CS8130|CS1955'
NDECL=$(grep -cE "error ($DECL_CODES)" "$W/err.txt" || true)
NBODY=$(grep -cE "error ($BODY_CODES)" "$W/err.txt" || true)
NDECL=${NDECL:-0}; NBODY=${NBODY:-0}
# 携带声明级错误的文件：它们**自己**的方法体在同一组里同样读不到，body 层读数对它们是下界。
grep -oP '^[^(]+\([0-9]+,[0-9]+\): error ('"$DECL_CODES"')' "$W/err.txt" \
  | cut -d'(' -f1 | sort -u > "$W/selfswallowed.txt"
NSW=$(wc -l < "$W/selfswallowed.txt")
if [[ $NDECL -gt 0 && $NBODY -eq 0 ]]; then
  echo "警告（坑 6）：本次有 $NDECL 条声明级错误却一条 body 级错误都没有 —— " >&2
  echo "  方法体绑定被 Roslyn 整批跳过，缺工厂/缺成员/缺重载这一族全部隐身。" >&2
  echo "  用 --split（默认）按官方项目目录分组重跑；还不行就缩语料逐组看。" >&2
fi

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

# 【坑 10，2026-10-20 实测】上面那三条成员级诊断（CS1061 / CS0117 / CS1501 / CS7036）
# 以前**只抽名字、不带位置**，于是"按文件反推"那张表（它吃的是 posname.txt）
# 系统性看不见这一族卡点。本批 `ReactorWindow` / `WindowSpec` 立起来之后当场现形：
# `apps/window-styles/Program.cs` 一轮编出 19 条错，18 条是 CS0117/CS1061，
# 表上却只剩 1 个卡点 `UseWindowPosition` ⇒ 被判成"补一个名字就整文件转绿"的靶子。
# 类型缺失时它们报 CS0246（带位置）、看着是多卡点文件；类型补上后同一批缺口换成
# 不带位置的码型 ⇒ **补得越多，靶子越假**。
# 修法只补"位置"这一维，且**单独一个文件**：名字计数仍走 names_other → names_sorted，
# 把它并进 posname.txt 会让同一条缺口在 names_raw 里出现两遍（posname + names_other），
# 分桶那张表的"调用点数"直接翻倍——那是新旧读数不可比，比假靶子更坏。
{ grep -E 'error (CS1061|CS0117)' "$W/err.txt" \
    | sed -E "s|^(.*): error CS[0-9]+: '([^']+)' does not contain a definition for '([^']+)'.*|\2.\3\t\1|"
  grep 'error CS1501' "$W/err.txt" \
    | sed -E "s|^(.*): error CS1501: No overload for method '([^']+)'.*|\2 (重载)\t\1|"
  grep 'error CS7036' "$W/err.txt" \
    | sed -E "s|^(.*): error CS7036: No argument is given for the required parameter '([^']+)'.*|\2 (缺参)\t\1|"
} 2>/dev/null | sort -u > "$W/posname.member.txt"
# 自证：这一族的每一条都必须落到 perfile.txt 的那个文件上（下面聚合完再核对一次）。
NMPOS=$(wc -l < "$W/posname.member.txt")
tick "成员级「名字 × 位置」$NMPOS 条（只喂按文件聚合，不进名字计数）"

# 泛型在诊断里写成 `IDataSource<>` / `Page<,>`，声明处却没有元数；计数前就剥掉，
# 免得同一条缺口裂成两行（一行查到归属、一行查不到，桶就自相矛盾）。
cut -f1 "$W/posname.txt" | sed -E 's/<[^>]*>$//' | sort | uniq -c | sort -rn > "$W/names_raw.txt"
sort "$W/names_other.txt" | uniq -c | sort -rn >> "$W/names_raw.txt"
# 同一个名字可能既来自 CS0246 又来自 CS1061，按名字把次数并起来。
# 名字可能带空格注记（`(重载)` / `(缺参)`），所以按"行首数字之后的全部"取名字，不能用默认分列。
awk '{ name = $0; sub(/^ *[0-9]+ +/, "", name); s[name] += $1 } END { for (k in s) printf "%d\t%s\n", s[k], k }' "$W/names_raw.txt" \
  | sort -t$'\t' -k1,1rn > "$W/names_sorted.txt"

# 成员级诊断报出来的名字集合 = offmember 的**闸门**（为什么要闸门，见 METHOD_RE 那段）。
# 归一化与分桶里 `raw` 一致：先砍空格/括号之后的注记（` (重载)`、` (缺参)`），再砍泛型元数。
{ grep -E 'error CS0103' "$W/err.txt" | sed -E "s|^(.*): error CS0103: [^']*'([^']+)'.*|\2|"
  grep -E 'error (CS1061|CS0117)' "$W/err.txt" | grep -oP "'\K[^']+' does not contain a definition for '[^']+'" | sed -E "s/' does not contain a definition for '/\./; s/'$//"
  grep 'error CS1501' "$W/err.txt" | grep -oP "No overload for method '\K[^']+"
} 2>/dev/null | sed -E 's/[ (].*$//; s/<.*$//' | sort -u > "$W/memnames.txt"

# 断言：抽出来的"名字"列里不许残留诊断文本，也不许是空的。
# 这条是本轮踩出来的：` : error` 少写一个冒号位置，sed 一条没匹配上，
# 660 行"名字"全是文件路径，分桶出来 `真缺口 = 0` 却没有任何地方响。
if grep -q 'error CS' "$W/names_sorted.txt"; then
  echo "致命：名字抽取没生效（抽出来的是整行诊断文本），分桶不可信 —— 检查上面的 sed 与英文文案" >&2
  exit 1
fi
# 形状码（CS8802/CS8805/CS0227/CS0260）本来就没有名字可抽：默认小语料冒烟时
# 全部错误就一条 CS8805，旧判据在"只有形状码"的语料上误杀（批 1 冒烟实测，
# PROBE_NOREWRITE=1 的历史口径同样死在这里——不是改写层引入的）。
# 断言的本意是"非形状错误必须抽出名字"，按这个口径生效。
NNONSHAPE=$(grep -cvE "error ($SHAPE_CODES)" "$W/err.txt" || true)
if [[ ${NNONSHAPE:-0} -gt 0 && ! -s "$W/names_sorted.txt" ]]; then
  echo "致命：有非形状错误（$NNONSHAPE 条）却一个名字都没抽出来，抽取判据已失效" >&2
  exit 1
fi

# ── 分桶：这条卡点到底该谁改 ────────────────────────────────────────
# 五个**客观集合**，全部现场从权威来源生成，不维护白名单：
#   offdecl      官方 `src/<项目>` 里声明过的**类型名 + 命名空间**，带项目名（任何码型都采纳）
#   offmember    官方 `src/<项目>` 里声明过的**成员 / 工厂名**，带项目名
#                （只对"成员级诊断"报出来的名字生效，理由见 METHOD_RE 那段）
#   sampdecl     官方 `samples/` 自己声明的类型（示例内部类型，不是库的账）
#   memnames     本轮由 CS0103 / CS1061 / CS0117 / CS1501 / CS7036 抽出来的名字集合
#                —— 它是 offmember 的**闸门**
#   meta         UWP 的编译面：平台 UnionMetadata + 我们引用的那版 WinUI 2 winmd 里的字符串
#   判定顺序：官方库声明过 → 按项目分"核心包（要补）/ 别的包（范围决定）"；
#             示例自己声明 → 语料切片问题；UWP 面上有 → 写法层（改引用）；都没有 → 外部依赖。
# 为什么要换判据：上一版用"这个名字在我们源码里出现过没有"，而 `rg` 的标识符集合
# 装的是**简单名**，点分名字（`Windows.UI.Xaml.Media.Animation`）一条都匹配不上，
# 于是整族命名空间被误判成"真缺口"——第一版读数 202 个调用点里 19 个是这条假账。
OFFROOT="$(cd "$OFFICIAL/.." && pwd)"
: > "$W/offdecl.txt"; : > "$W/sampdecl.txt"; : > "$W/offmember.txt"; : > "$W/chartdecl.txt"
# 声明抽取：`record struct X` / `record class X` 必须排在光秃秃的 `record` 前面，
# 否则 `-o` 的非重叠匹配会在 "record struct" 处吃掉 "struct"，X 就永远抽不到
# （实测 `RowKey` 是 `public readonly record struct RowKey(string Value)`，
#  第一版把它判成了第三方包 —— 五处调用点的账记错地方）。
DECL_RE='(?:^|[^[:alnum:]._$])(class|struct|interface|enum|delegate)[[:space:]]+\K[A-Za-z_][A-Za-z0-9_]*|(?:^|[^[:alnum:]._$])record[[:space:]]+(?:class|struct)[[:space:]]+\K[A-Za-z_][A-Za-z0-9_]*|(?:^|[^[:alnum:]._$])record[[:space:]]+\K[A-Za-z_][A-Za-z0-9_]*|^[[:space:]]*namespace[[:space:]]+\K[A-Za-z0-9_.]+'
# 成员名也要登记，但**不能无条件采纳**（2026-10-17 两次实测，两头都错过）：
# 不登记的后果：官方 `Factories.FlexColumn` 是 `public static FlexElement FlexColumn(params
# Element?[])`（src/Reactor/Elements/Dsl.cs:688），语料响的是 CS0103，而类型名集合里没有方法名，
# 于是 FlexColumn / FlexRow 一路掉到 external（"示例引的第三方包"）——flex 工厂族正是这批要对齐的东西。
# 无条件登记的后果：`Button` 在官方 src 里既是工厂方法名，语料里响的却是 CS0246
# （类型 / 命名空间找不到），那是**写法层**（改 `using`）的活；把它记成"补 API"，队列就会
# 把"改引用"排到"补类型"前面。实测第一版无条件登记错位的名字：`Button` 2、`ScrollView` 5、
# `Brush` 5、`SubHeading`…，共 20 多个调用点记错归属。
# 所以闸门是**诊断码型**：只有 CS0103 / CS1061 / CS0117 / CS1501 / CS7036 报出来的名字
# （"这上下文里没有这个可调用成员"）才允许用成员名归属；CS0246 / CS0234 只认类型名。
# 抽取口径：以访问修饰符开头的行里，**第一个紧跟 `(` 的标识符**就是成员名
# （非贪婪保证抓到 `FlexColumn` 而不是参数名；`public Foo(...) : this(...)` 抓到 ctor 名）。
# 代价：属性初始值那种行会多抓几个 BCL 名字（`public static readonly X Options = new X(...)`
# → X），但 BCL 名字不会以成员级诊断出现，多出来的集合项不参与判定。
METHOD_RE='^[[:space:]]*(?:public|internal|protected|private)\b.*?\K[A-Za-z_][A-Za-z0-9_]*(?=[[:space:]]*\()'
tick "扫官方 src（722 个 .cs，按项目登记声明过的名字）"
for p in "$OFFROOT"/src/*/; do
  pn=$(basename "$p")
  grep -rhoP --include='*.cs' "$DECL_RE" "$p" | sort -u | sed "s|^|$pn\t|" >> "$W/offdecl.txt"
  grep -rhoP --include='*.cs' "$METHOD_RE" "$p" | sort -u | sed "s|^|$pn\t|" >> "$W/offmember.txt"
  # out-of-scope 判据（批 3，登记见 tools/migration/out-of-scope.md）：`src/<项目>/Charting/`
  # 子树里声明的名字——Charting 子系统是范围决定不在 UWP 支持面，探针单列一桶（≠ 缺陷）。
  # 现场生成、不维护白名单：目录结构变了判据自动跟着变。
  [[ -d "$p/Charting" ]] && grep -rhoP --include='*.cs' "$DECL_RE" "$p/Charting" | sort -u | sed "s|^|$pn\t|" >> "$W/chartdecl.txt"
done
grep -rhoP --include='*.cs' "$DECL_RE" "$OFFICIAL" | sort -u > "$W/sampdecl.txt"
tick "官方 src/samples 名字集合就绪：$(wc -l < "$W/offdecl.txt") / $(wc -l < "$W/sampdecl.txt") 行"

# UWP 编译面。SDK 新版只发一个 Windows.winmd，旧版按 contract 分文件，两种都认；
# Mux 的版本号直接从我们的 csproj 里读，免得尺子跟着包版本过期。
MUXVER=$(sed -nE 's:.*Include="Microsoft\.UI\.Xaml" Version="([^"]+)".*:\1:p' "$ROOT/src/Directory.Packages.props" | head -1)
MUX="$HOME/.nuget/packages/microsoft.ui.xaml/${MUXVER}/lib/uap10.0/Microsoft.UI.Xaml.winmd"
PDIR=$(find "/c/Program Files (x86)/Windows Kits/10/UnionMetadata" -maxdepth 1 -mindepth 1 -type d -name '10.0.*' 2>/dev/null | sort -V | tail -1)
PLATFORM=""
for f in Windows.winmd Windows.Foundation.UniversalApiContract.winmd; do
  [[ -n "$PDIR" && -f "$PDIR/$f" ]] && { PLATFORM="$PDIR/$f"; break; }
done
: > "$W/meta.txt"
META_OK=1
if [[ -n "$PLATFORM" && -f "$MUX" ]]; then
  # 原脚本用 rg（ripgrep）；本机未装时退回 grep -ahoE（等价：-a 二进制当文本、
  # -h 不打印文件名、-o 只输出匹配段、-E 扩展正则）。winmd 是二进制，grep -a 同样能抽 ASCII 标识符。
  grep -ahoE '[A-Za-z_][A-Za-z0-9_.]{2,}' "$PLATFORM" "$MUX" 2>/dev/null | sort -u > "$W/meta.txt"
else
  META_OK=0
  echo "警告：平台元数据（$PDIR）或 Mux winmd（v${MUXVER}）没找到，写法层这一档判不了，会被并进真缺口" >&2
fi

tick "分桶 $(wc -l < "$W/names_sorted.txt") 个名字"
tick "  输入集合：offdecl $(wc -l < "$W/offdecl.txt") 行、offmember $(wc -l < "$W/offmember.txt") 行、chartdecl $(wc -l < "$W/chartdecl.txt") 行、sampdecl $(wc -l < "$W/sampdecl.txt") 行、memnames $(wc -l < "$W/memnames.txt") 行、meta $(wc -l < "$W/meta.txt") 行"
tick "  名字样本：$(head -3 "$W/names_sorted.txt" | tr '\n' ' ')"
# 一枪 awk 做完，不要写成 bash 循环：每个名字起十几个 awk/grep，660 个名字就是上万个
# 进程，而 Windows 上 spawn 一个进程 20-30ms——实测单这一步要 5 分钟以上，看着像卡死。
# 先清空目标：awk 一行都没读到时**不会创建**输出文件（实测：语料全绿的场景，
# 后面每个读 buckets.txt 的步骤都报 "No such file or directory"）。
: > "$W/bucketed.txt"; : > "$W/buckets.txt"
# 判定顺序（判到就停）：
#   1. 官方 src 里**声明过**（按最长命名空间前缀匹配）→ 核心包 `Reactor` = 要补的真缺口，
#      别的项目 = 官方分包的范围决定；名字在类型集合里查不到、且它是**成员级诊断**
#      （CS0103 / CS1061 / CS0117 / CS1501）报出来的，才退一步查官方成员名集合；
#   2. `samples/` 自己声明过 → 语料切片问题，不是库的账；
#   3. UWP 元数据面上有（原名，或把 `Microsoft.UI` 换成 `Windows.UI` 之后的名字）→ 写法层，改引用；
#   4. 都没有 → 示例引的第三方包。
awk -F'\t' -v OFS='\t' -v B="$W/bucketed.txt" -v S="$W/buckets.txt" '
  FILENAME ~ /offdecl\.txt$/ {
    if (!(($2 SUBSEP $1) in seend)) { seend[$2, $1] = 1; proj[$2] = (proj[$2] == "" ? $1 : proj[$2] "," $1) }
    next
  }
  FILENAME ~ /offmember\.txt$/ {
    if (!(($2 SUBSEP $1) in mseend)) { mseend[$2, $1] = 1; mproj[$2] = (mproj[$2] == "" ? $1 : mproj[$2] "," $1) }
    next
  }
  FILENAME ~ /chartdecl\.txt$/ { chart[$1, $2] = 1; next }
  FILENAME ~ /sampdecl\.txt$/ { samp[$1] = 1; next }
  FILENAME ~ /memnames\.txt$/ { memn[$1] = 1; next }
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
    # 这道闸门必须有（两头都实测错过，理由写在 METHOD_RE 那段）：类型集合查不到、
    # 且名字来自成员级诊断，才允许用"官方 src 里的成员名"归属。
    if (hit == "" && (raw in memn)) {
      pref = ""
      for (k = 1; k <= m; k++) {
        pref = (k == 1 ? seg[1] : pref "." seg[k])
        if (pref in mproj) hit = mproj[pref]
      }
    }
    mapped = raw; sub(/^Microsoft\.UI/, "Windows.UI", mapped)
    if (hit ~ /(^|,)Reactor(,|$)/)        b = "real"
    else if (hit != "") {
      b = "otherpkg"
      # 批 3：Charting 子系统单列 out-of-scope（≠ 缺陷，登记见 tools/migration/out-of-scope.md）。
      # 只在**唯一一个项目**声明这个名字、且该声明在它的 Charting/ 子树下时才进这一桶；
      # 多项目共名的（实测 TreeNode：Charting/D3 的 TreeNode<T> 与 Devtools 的 TreeNode）
      # 留在 otherpkg 人工核对——剥掉泛型元数后探针分不出是哪个。
      np = split(hit, hp, ",")
      if (np == 1 && ((hp[1] SUBSEP raw) in chart)) b = "out-of-scope"
    }
    else if ((raw in samp) || (seg[m] in samp)) b = "samples"
    else if ((raw in meta) || (mapped in meta) || (seg[m] in meta)) b = "writestyle"
    else                                  b = "external"
    extra = substr(disp, length(raw) + 1)
    if (extra !~ /^ \(/) extra = ""          # 只保留 (重载)/(缺参) 这类注记，丢掉泛型元数
    print cnt, raw extra, b, (b == "real" || b == "otherpkg" || b == "out-of-scope" ? hit : "-") > B
    calls[b] += cnt; kinds[b]++
  }
  END { for (k in calls) print k, calls[k], kinds[k] > S }
' "$W/offdecl.txt" "$W/offmember.txt" "$W/chartdecl.txt" "$W/sampdecl.txt" "$W/memnames.txt" "$W/meta.txt" "$W/names_sorted.txt"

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
' "$W/bucketed.txt" "$W/posname.txt" "$W/posname.member.txt" | sort -n > "$W/perfile.txt"

# 自证（坑 10 的那条断言）：成员级「名字 × 位置」每一条都得出现在某个文件的卡点里。
# 对不上就是聚合那一步又只吃 posname.txt 了——这个失败模式是**静默**的：
# 文件数照旧、真缺口独占那张表照旧出声，只是靶子列得越来越假。
awk -F'\t' '
  NR==FNR { for (i = 1; i <= split($3, a, "\001"); i++) per[$2 "\001" a[i]] = 1; next }
  { n = $1; sub(/ \(.*$/, "", n); f = $2; sub(/\([0-9]+,[0-9]+\)$/, "", f);
    if (!((f "\001" n) in per)) miss++ }
  END { printf "%d\n", miss + 0 }
' "$W/perfile.txt" "$W/posname.member.txt" > "$W/member_join.txt"
if [[ "$(cat "$W/member_join.txt")" != "0" ]]; then
  echo "致命：$(cat "$W/member_join.txt") 条成员级卡点没并进按文件聚合（坑 10 复发，那张表不可信）" >&2
  exit 1
fi
[[ $NMPOS -gt 0 ]] || tick "注意：本轮没有任何成员级卡点（CS1061/CS0117/CS1501/CS7036 全零），自证空跑"

cat > "$REPORT" <<'MD'
# 迁移探针：官方示例原样搬到我们库上的真实卡点

> 生成方式：`bash tools/migration/run_probe.sh`（默认小语料；`--full` 全量）。
> 语料清单在 `tests/Reactor.Migration/probe.manifest.txt`，探针工程是
> `tests/Reactor.Migration/Reactor.Migration.csproj`——**Library、不打包、不运行、只编译**，
> 文件取自官方克隆的 `samples/`；批 1 之后先经**改写副本层**
> （`tools/migration/rewrite-samples.sh` + `writestyle-map.tsv`，官方克隆只读、副本只在临时目录）
> 再 `Compile Include`，不拷进本仓库（不引入第三方源码的许可负担）。
> `PROBE_NOREWRITE=1` 可旁路改写层读历史口径。本文是脚本产物，别手改。

**为什么用官方示例而不是我们写样例**：自己写只会写「我们已经会的那部分」，
探针永远绿、缺口永远看不见。`api_gap.sh` 那 471 个名义缺口回答的是"名字差集"，
回答不了"搬一段真代码会卡在哪"。这张表回答后者，所以它是排期队列。

MD

{
  echo "## 本次读数"
  echo
  echo "- 口径：**$MODE编译**（分组 = 每个官方 sample 项目单独一次编译，见边界 6）。本次编译 **$NCOMP** 次。"
  echo "- 语料文件：**$FILES** 个（入口文件按 CS8802 规则移出 $dropped 个；分母用的是真编进去的集合）"
  echo "- 编译零错误的文件：**$CLEAN** 个（其余 $((FILES - CLEAN)) 个至少有一处搬不过来）"
  echo "- 只卡**形状码**的文件：**$SHAPE_ONLY** 个（错误全是 CS8802/CS8805/CS0227/CS0260 —— 探针工程"
  echo "  是 Library、没开 unsafe，不是我们缺 API）。**搬得动 + 零错误 = $MOVABLE 个**（口径见边界 7）"
  echo "- 去重后的错误：**$TOTAL** 条，落在 **$POS** 个独立卡点上"
  echo "- 吞报审计：声明级错误 **$NDECL** 条 ｜ body 级错误 **$NBODY** 条 ｜ "
  echo "  自身带声明级错误、因此**自己的方法体读不到**的文件 **$NSW** 个（这 $NSW 个文件的 body 层缺口是下界，"
  echo "  要等它们缺的类型补上以后下一轮才读得出）"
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
      CS0411) d='泛型类型参数推不出来（官方那处靠重载/隐式类型把 T 推出来，我们形状不同形）' ;;
      CS8130) d='解构变量类型推不出来（多为 `Use...` 钩子没返回元组）' ;;
      CS1955) d='不可调用的成员被当方法调用（**属性名与 fluent 修饰符名撞了**：`BorderElement.CornerRadius` 是属性，官方写 `.CornerRadius(4)` 是修饰符）' ;;
      CS0144) d='抽象类型/接口不能 new' ;;
      CS8802) d='语料里带了两个顶层语句入口文件（探针形状问题，**不是缺口**）' ;;
      CS8805) d='顶层语句要求工程是可执行程序（探针刻意是 Library：不打包不运行。**不是缺口**）' ;;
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
  echo '判据全部现场从权威来源生成，不维护白名单：**官方 `src/<项目>` 里声明过这个 name 没有**（类型名与命名空间'
  echo '对任何码型都算；**成员名只在这个名字由 CS0103 / CS1061 / CS0117 / CS1501 报出来时才算**——不设这道闸门就会'
  echo '把 `Button` 这类"改 using 就有"的名字记成真缺口，详见脚本头部坑 8）、'
  echo '**`samples/` 里自己声明过没有**、**UWP 的编译面（平台 UnionMetadata + 我们引用的那版'
  echo 'WinUI 2 winmd）里有这个字符串没有**。三问依次判，判到就停。'
  echo
  echo "| 桶 | 卡住的调用点数 | 名字条数 | 这一档怎么处理 |"
  echo "|---|---|---|---|"
  while IFS=$'\t' read -r key calls kinds; do
    case "$key" in
      real) d='**补 API**：官方核心包 `src/Reactor` 里有、我们编不出来。这就是队列' ;;
      out-of-scope) d='**不在支持范围（out-of-scope）**：官方 Charting 子系统，范围决定不移植到 UWP（登记见 `tools/migration/out-of-scope.md`）。**这不是缺陷**；日后若纳入要做子系统级移植，不是改引用' ;;
      otherpkg) d='**范围决定**：官方把它放在核心包之外的项目里（`Reactor.Advanced` 的 Docking/ToolWindow、`Reactor.Wrappers.Abstractions` 的源码生成特性…），那一包我们没搬' ;;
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
      # 这一档原先带 `Page*`，而它把 XAML 基类那三处 `Page` 也标成了"数据族（分页）"——
      # 官方 `Page<TItem, TCursor>`（Core/InfiniteResource.cs:11）与 `PageA : Page`
      # （XAML 页基类）是**两个东西**，元数在计数前已被剥掉（见边界 2），名字层分不出来。
      # 标签会教人怎么读这张表，所以宁可不标；同名撞车交给下面那个审计段去点名。
      AsyncValue*|LoadState) k='数据族（异步值 / 加载态）' ;;
      Microsoft.UI.Reactor.Hooks*) k='钩子分节' ;;
      Microsoft.UI.Reactor.Data*) k='数据分节' ;;
      Microsoft.UI.Reactor.Layout*) k='布局分节' ;;
      Microsoft.UI.Reactor.Controls*) k='控件分节' ;;
      *) k='' ;;
    esac
    echo "| $n | \`$name\` | ${proj:-?} | $k |"
  done
  echo
  echo "### 审计：real 里与 UWP 面**同名**的名字（可能是平台类型，不是我们的缺口）"
  echo
  echo '判据"官方 src 声明过这个 name"看的是**名字**，而 `Page` 这种短名在官方 Reactor 里'
  echo '是一个泛型记录（分页载荷），在 XAML 里是一个平台页基类——CS0246 报出来的字符串一模一样。'
  echo '下面这些名字**同时**在 UWP 元数据面上出现过，所以每条都要人工核对归属。'
  echo '**这是审计，不是换桶**：换桶得重算新旧读数的等式（见脚本头注坑 8），而这里只增信息不改判定。'
  echo
  echo '| 次数 | 名字 | 响的错误码 | 卡住的文件 | 核对结论 |'
  echo '|---|---|---|---|---|'
  awk -F'\t' '$3=="real"{print $2}' "$W/bucketed.txt" | sort -u | while read -r n; do
    grep -qxF "$n" "$W/meta.txt" || continue
    cnt=$(awk -F'\t' -v k="$n" '$3=="real" && $2==k {s+=$1} END{print s+0}' "$W/bucketed.txt")
    codes=$(grep -F "'$n'" "$W/err.txt" | grep -oP 'error CS[0-9]{4}' | sort -u | sed 's/error //' | tr '\n' ' ')
    files=$(grep -F "'$n'" "$W/err.txt" | cut -d'(' -f1 | sort -u | tr '\n' ' ')
    # 结论这一列是人写的，不是算出来的；新名字出现在这张表上时必须现读官方声明再填，
    # 不许留空让下一轮把它当"待补 API"排进队。
    case "$n" in
      Page) v='**不是缺口**：三处都是 `class X : Page`（XAML 页基类，UWP 面有 `Windows.UI.Xaml.Controls.Page`）；官方那个 `Page<,>` 我们早就有（`Core/InfiniteResource.cs`）。且这三个文件是 `.xaml.cs`，见下一个审计段。' ;;
      MenuFlyoutItemBase) v='**是真缺口**：官方 `Core/Element.cs:2819` 声明 `public abstract record MenuFlyoutItemBase`，与 XAML 同名但是 Reactor 的类型；补的时候注意别与 `Windows.UI.Xaml.Controls.MenuFlyoutItemBase` 在同一个 using 下撞 CS0104。' ;;
      Icon|Animations|MenuItems) v='**是真缺口**：CS0103（上下文里没有这个可调用名）= 缺工厂 / 缺静态成员，不是缺类型；UWP 面上那个同名字符串是 TypeRef 噪声（边界 4）。' ;;
      *) v='**待核对**：还没现读官方声明，别按这张表排期。' ;;
    esac
    echo "| $cnt | \`$n\` | ${codes:-?} | ${files} | $v |"
  done
  echo
  echo "### 审计：XAML code-behind（\`.xaml.cs\`）——探针形状卡住的语料"
  echo
  echo '探针工程是 `Library`、没有 XAML 管线，所以 code-behind 里的 `InitializeComponent()`'
  echo '永远编不过（它由兄弟 `.xaml` 的生成器提供）。这些文件现在多半被基类那一层的声明级'
  echo '错误吞着（坑 6），补完基类也只会把 `InitializeComponent` 顶出来——**它们不该被算进'
  echo '"补一个 API 就整文件转绿"的靶子**。列在这里是为了让那张表可信。'
  echo
  echo '| 文件 | 本轮卡住它的名字 |'
  echo '|---|---|'
  grep -P '\.xaml\.cs$' "$MANIFEST" | while read -r f; do
    # perfile.txt 的第 3、4 列是**打包**的：同一文件的所有名字用 \001 连成一格（生成段就这形状），
    # 直接 printf "%s(%s)" 会把 0x01 写进文档——实测渲染成 `Application^ALaunchActivated...`。
    names=$(awk -F'\t' -v k="$f" \
      '$2==k {n=split($3,a,"\001"); split($4,b,"\001"); s=""; for(i=1;i<=n;i++) s=s (i>1?", ":"") a[i] "(" b[i] ")"; print s}' \
      "$W/perfile.txt")
    echo "| \`$f\` | ${names:-本轮无卡点} |"
  done
  echo
  echo "### 按文件反推：补哪个名字能让**整个文件**转绿"
  echo
  echo '上面那张表数的是调用点，这一张数的是**文件**：把每个文件被哪些不同的名字卡住聚合起来'
  echo '（同一个名字在一个文件里出现多次只算一次）。只有「这个文件的全部卡点就一个名字，'
  echo '且这个名字在 real 桶」的文件，才是补一个 API 就整文件搬过来的文件——'
  echo '其余文件要么缺多个名字，要么同时还卡在写法层/第三方，补 API 也转不了绿。'
  echo
  echo '> **这张表吃两侧的位置数据**：类型级（CS0246 / CS0103 / CS0234）走 `posname.txt`，'
  echo '> 成员级（CS0117 / CS1061 / CS1501 / CS7036）走 `posname.member.txt`。后者以前只有'
  echo '> 名字没有位置，于是"类型补上之后成员还缺"那一族文件会集体假装只剩一个卡点'
  echo '> （坑 10，实测 `apps/window-styles/Program.cs`：19 条错误里 16 条是成员级'
  echo '> （11 CS0117 + 5 CS1061），在旧表上全部隐身，那张表只给它留了 1 个卡点）。'
  echo "> 名字计数与分桶**不含**这份位置数据——并进去会让同一条缺口计两遍。"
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
  echo "### 不在支持范围（out-of-scope）：Charting 子系统——单列，不计入缺陷"
  echo
  echo '判据现场生成：这个名字声明在官方 `src/<项目>/Charting/` 子树下，且**只被这一个项目**声明'
  echo '（多项目共名的留在 otherpkg 人工核对）。范围决定：Charting 子系统不在 UWP 支持范围，'
  echo '**out-of-scope ≠ 缺陷**——不进补 API 队列、不算库的账、不算 sample 的账。'
  echo '影响面与日后纳入条件见 `tools/migration/out-of-scope.md`（子系统级移植，不是改引用）。'
  echo '**原有 sample 代码一行不删**：搬不搬得动是编译读数，支不支持是范围决定，两本账。'
  echo
  echo '| 次数 | 名字 | 官方项目 |'
  echo '|---|---|---|'
  awk -F'\t' '$3=="out-of-scope"' "$W/bucketed.txt" | while IFS=$'\t' read -r n name _ proj; do
    echo "| $n | \`$name\` | ${proj:-?} |"
  done
  echo
  echo "### 官方放在核心包之外（otherpkg）：搬不搬是范围决定，不是能力缺口"
  echo
  echo '| 次数 | 名字 | 官方项目 |'
  echo '|---|---|---|'
  awk -F'\t' '$3=="otherpkg"' "$W/bucketed.txt" | while IFS=$'\t' read -r n name _ proj; do
    echo "| $n | \`$name\` | ${proj:-?} |"
  done
  echo
  echo "### 写法层（writestyle）：映射表 tools/migration/writestyle-map.tsv，经改写副本层生效"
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
  echo '6. **编译器会吞 body 层缺口（本表口径的由来）**。Roslyn 在同一次编译里只要见到一个'
  echo '   打在类型声明上的未解析名字（基类 / 接口列表的 CS0246、CS0234），就把**整批方法体**'
  echo '   的绑定跳过：CS0103 / CS1061 / CS0117 / CS7036 / CS0144 一条都不报。最小复现：往探针'
  echo '   工程里加一句 `sealed class Base14 : NoSuchBase;`，另一个干净文件里'
  echo '   `FlexColumn(NoSuchSymbolAtAll())` 的两条 CS0103 立刻消失；删掉那句又立刻回来。'
  echo '   所以本表按官方 sample 的项目目录**分组编译**（每组一次，Sibling 引用照常成立）。'
  echo '   残留的组内吞报已经量化在上面："自身带声明级错误的文件"那些行，它们的 body 层读数是'
  echo '   **下界**——补上它们缺的类型，下一轮才会把"还缺哪些工厂 / 成员"顶出来。'
  echo '   这也是"官方示例里 .Flex( / FlexColumn / FlexRow 调用上百处、旧读数却一个不响"的解释：'
  echo '   不是我们的库有这些名字（全仓 grep 零命中），是编译器没报。名字层的账看 api-gap.md，'
  echo '   它是集合比对，不吃这个亏。'
  echo '7. **"零错误"与"搬得动"是两个数。** 探针工程刻意是 `Library`（不打包、不运行，见'
  echo '   csproj 头注），所以带顶层语句的官方入口文件必然响 CS8805；样本里的指针语法必然响'
  echo '   CS0227。这些是**探针形状**问题，不是 API 缺失，脚本单列成"只卡形状码的文件"。'
  echo '   读"能搬多少"用 `搬得动 = 零错误 + 只卡形状码` 那一行，读"一处都卡不住"用零错误那一行。'
  echo '   两个数都要报：把形状码并进缺口会夸大缺口，并进绿灯会夸大进度（两边都实测到过）。'
} >> "$REPORT"

echo
echo "── 读数已写 $REPORT ──"
echo "口径 $MODE ｜ 编译 $NCOMP 次 ｜ 文件 $FILES，零错误 $CLEAN（只卡形状码 +$SHAPE_ONLY ⇒ 搬得动 $MOVABLE），去重错误 $TOTAL，独立卡点 $POS"
echo "吞报审计：声明级 $NDECL 条 ｜ body 级 $NBODY 条 ｜ 自身吞掉方法体的文件 $NSW 个"
echo "── 错误码 ──"; head -12 "$W/codes.txt"
echo "── 分桶（桶 / 调用点数 / 名字条数）──"; cat "$W/buckets.txt"
echo "── 补一个名字就整文件转绿的文件数："$(awk -F'\t' '$1==1 && $4=="real"' "$W/perfile.txt" | wc -l)"──"
echo "── 真缺口前 20（次数=卡住的调用点数）──"
awk -F'\t' '$3=="real"' "$W/bucketed.txt" | head -20
