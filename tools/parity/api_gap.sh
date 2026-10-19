#!/usr/bin/env bash
# 生成 Reactor.Uwp 与官方 Microsoft.UI.Reactor 的**公开 API 形状差集**。
#
# 数据源（两个都必须在本地）：
#   官方：D:/fluentapps/repos/test/microsoft-ui-reactor/skills/reactor.api.txt
#         —— 官方自己生成的签名索引，来源是 Reactor.dll 的公开面，
#            分节：Factories / Modifiers / Reference builders / Hooks / Theme / Enums / Public types。
#   我们：本仓库源码，用 ripgrep 按声明形状抽（**不是**反射，见下面的"这招的边界"）。
#
# 为什么不用反射：反射要加载程序集，而它引用 Windows.UI.Xaml，
# 脱离 UWP 运行时加载即失败；MetadataLoadContext 又要多一个 NuGet 依赖。
# 抽声明虽然糙，但官方那份 dump 本身也是"按签名一行一个符号"的文本，
# 两边都在同一个抽象层上比，比出来的差集才有可比性。
#
# 用法：  bash tools/parity/api_gap.sh            # 只打汇总
#         bash tools/parity/api_gap.sh --lists    # 同时把逐条清单写到 docs/parity/gap/
set -uo pipefail

OFFICIAL_API="${OFFICIAL_API:-/d/fluentapps/repos/test/microsoft-ui-reactor/skills/reactor.api.txt}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
FW="$ROOT/Reactor.uwp"
OUT="$ROOT/docs/parity/gap"
WANT_LISTS=0
[[ "${1:-}" == "--lists" ]] && WANT_LISTS=1

[[ -f "$OFFICIAL_API" ]] || { echo "找不到官方 API dump：$OFFICIAL_API（可用 OFFICIAL_API= 覆盖）" >&2; exit 1; }

# 官方 dump 的分节行号（改动官方文件后若对不上，这里会先响）
sec_line() { grep -n "^## $1" "$OFFICIAL_API" | head -1 | cut -d: -f1; }
F_FROM=$(( $(sec_line "Factories") + 1 ))
F_TO=$(( $(sec_line "Modifiers") - 1 ))
M_FROM=$(( $(sec_line "Modifiers") + 1 ))
M_TO=$(( $(sec_line "Reference builders") - 1 ))
H_FROM=$(( $(sec_line "Hooks") + 1 ))
H_TO=$(( $(sec_line "Theme tokens") - 1 ))
T_FROM=$(( $(sec_line "Theme tokens") + 1 ))
T_TO=$(( $(sec_line "Enums") - 1 ))

W=$(mktemp -d); trap 'rm -rf "$W"' EXIT

# ── 官方侧：一律归一化成"裸符号名"，去掉泛型实参与接收者 ──────────────
sed -n "${F_FROM},${F_TO}p" "$OFFICIAL_API" \
  | grep -oP '^[A-Za-z_][A-Za-z0-9_]*(?=\()' | sort -u > "$W/off_fac.txt"

sed -n "$M_FROM,${M_TO}p" "$OFFICIAL_API" | grep -P '^\S+(<[^>]*>)?\(.*\) → ' \
  | sed 's/(.*//' | sed -E 's/<[^>]*>//g' | awk -F. '{print $NF}' | sort -u > "$W/off_mod.txt"

sed -n "${H_FROM},${H_TO}p" "$OFFICIAL_API" | grep -oP 'RenderContext\.\K[A-Za-z0-9_]+(?=<|\()' \
  | sort -u > "$W/off_hook.txt"

sed -n "${T_FROM},${T_TO}p" "$OFFICIAL_API" | grep -oP 'Theme\.\K[A-Za-z0-9_]+(?= )' \
  | sort -u > "$W/off_theme.txt"

# 官方工厂的**返回类型**当"元素类型面"用
sed -n "${F_FROM},${F_TO}p" "$OFFICIAL_API" | grep -oP '→ \K[A-Za-z0-9_]+Element' \
  | sort -u > "$W/off_elem.txt"

# ── 我们侧 ────────────────────────────────────────────────────────────
grep -rhoP 'public static .*?\K[A-Za-z0-9_]+(?=\()' "$FW"/Elements/Factories*.cs \
  | sort -u > "$W/our_fac.txt"

# fluent 修饰符：`Name(...)` 或 `Name<T>(...`，且实参表里必须有 this。
# 【坑 9：多行声明会被整条吞掉】`(` 换行后才写 `this T el` 的声明，单行正则看不见。
# 2026-10-18 实测撞上的：`.DescribedBy` / `.FlowsTo` / `.FlowsFrom` 三条已经落地，
# 重跑之后它们**还留在 mod_gap 里**（同一次里单行写的 LabeledBy / Required / TabNavigation
# 就正常认出来了）——不对称的来源是精度：官方那份是反射 dump（`reactor.api.txt`，
# 换行不存在），我们这份是源码 grep。所以先把"`(` + 换行 + 缩进"折成一行再抽名字。
# 读数口径因此变了：这条改完，我们的修饰符面**只会变多**（缺口只会变小），
# 历史读数与这行改之前的不能直接减。
# 【坑 9 的第二副面孔：清单是快照，不重跑就是旧的】同一批归因时实测出三种来源要分开记：
# 拿两套扫描器扫同一份 HEAD 源码、再和 HEAD 签进去的清单三方比，19 个差异名 =
# 9 个盲区（多行）+ 2 个清单过期（`CornerRadius` / `Set`：旧扫描器在 HEAD 源码上就扫得到，
# 但那批**改了源码没重跑 `--lists` 就提交**）+ 8 个本批新写的代码。
# 所以：**补了公开面，`--lists` 要与源码同批提交**；否则下一批会把"没重跑"读成"没进展"。
# 复现：git archive HEAD Reactor.uwp/Elements Reactor.uwp/Core | tar -x -C /tmp/head_fw，
# 再分别用「单行 grep」与上面的 scan_our_modifiers 扫 /tmp/head_fw，与
# git show HEAD:docs/parity/gap/our_mod.txt 三方 comm。实测三档读数：90（签进的清单）/ 92（旧扫描器）/ 101（新扫描器）。
scan_our_modifiers() {
  sed -E ':a;N;s/\([[:space:]]*\n[[:space:]]*/(/;ta;$!ba' \
    | grep -oP '[A-Za-z0-9_]+(<[^>]{0,40}>)?\(this ' \
    | sed -E 's/<[^>]*>//; s/\(this //' | sort -u
}
find "$FW"/Elements "$FW"/Core -name '*.cs' -exec cat {} + | scan_our_modifiers > "$W/our_mod.txt"

# 钩子面：官方把钩子放在 `Microsoft.UI.Reactor.Hooks`，我们过去全放在 `Core/`，
# 所以最早这行只扫 `Core/`。**第三批立起了 `Reactor.uwp/Hooks/` 目录**，
# 只扫 Core 就会把 `UseElementRef` / `UseElementFocus` 继续算成"官方独有"——
# 名义缺口对这一批纹丝不动，而探针那边 5 个文件已经转绿。
# 尺子看不见搬家，就得由搬家的人告诉它（边界 3 说的"只会报少"在这一条上是致命的）。
# 泛型钩子还要额外认一段 `<T>`：官方 dump 里写的是 `UseElementRef`（反射把泛型尾巴折掉了），
# 而源码里声明是 `UseElementRef<T>(...)`，名字后面紧跟的是 `<` 不是 `(`，
# 只按 `(?=\()` 抽就会把它继续算成"官方独有"（实测：第三批因此少认 1 个名字）。
#
# 【坑：注释会造名字】这条正则吃的是"任意一行里的 `UseXxx(`"，跟那一行是不是代码无关。
# 环境钩子那一批第一次撞上：`Core/RenderContext.Environment.cs` 末尾
# 写着"没做的两条"，正文是 `① UseWindow() → ReactorWindow?` 与 `② UseWindowPosition()`，
# 于是**两条明说没做的钩子被读成"我们有了"**，钩子缺口从 33 假降到 31。
# 同一批的哨兵（EnvironmentHookTests 的 MissingHooksPin）判的是方法体，读的是源码里的
# 声明，照旧报绿——两边读数就会打架，而打架时错的是尺子。
# 口径：注释行不算声明。丢掉行首是 `//` `///` `/*` `*` 的整行，再剥掉代码行之后的行尾注释。
# 顺序很重要：**必须先剥注释再抽名字**——`grep -o` 只打印匹配到的那一段，
# 名字前面那个 `//` 早在抽取时就被丢了，之后再怎么过滤都看不见"这行本来是注释"。
# 残余（明知不修）：字符串字面量里的 `UseX(` 仍然会被认成一个钩子；要连它一起排除就得写
# 词法分析器，而这一面的其余三条正则（工厂/修饰符/主题）靠"必须出现声明关键字"天然免疫，
# 只有钩子这条是裸名字。所以**钩子面的读数比另外三面弱一档**，引用它之前先看这一条。
find_hook_scan() {
  find "$1"/Core "$1"/Hooks -name '*.cs' -exec cat {} + \
    | grep -vE '^[[:space:]]*(///|//|/\*|\*)' \
    | sed -E 's,[[:space:]]//.*$,,' \
    | grep -oP '\bUse[A-Za-z0-9_]+(<[A-Za-z0-9_,\s]+>)?(?=\()' \
    | sed -E 's/<.*$//' | sort -u
}
find_hook_scan "$FW" > "$W/our_hook.txt"
grep -oP 'public static ThemeRef \K[A-Za-z0-9_]+' "$FW"/Core/Theme.cs | sort -u > "$W/our_theme.txt"
# 元素类型面：Core 里也定义了记录（`ComponentElement` 就在 Core/Element.cs），
# 只扫 Elements/ 会把它算成"官方独有"——本轮实测就栽过一次。
grep -rhoP '(?<!\w)record \K[A-Za-z0-9_]+Element' "$FW"/Elements/*.cs "$FW"/Core/*.cs \
  | sort -u > "$W/our_elem.txt"

# 用于把"缺 fluent"和"真缺"分开的两张备查表
grep -rhoP '[A-Za-z0-9_]+(?= \{ get;)' "$FW"/Elements/*.cs "$FW"/Core/*.cs "$FW"/Internal/*.cs \
  | sort -u > "$W/our_prop.txt"
grep -rhoP '\bon[A-Z][A-Za-z0-9_]*(?=[ ?:,)=])' "$FW"/Elements/Factories*.cs "$FW"/Core/*.cs \
  | sort -u > "$W/our_on.txt"

# ── 差集 ──────────────────────────────────────────────────────────────
pair() { printf "%-18s 官方=%-5s 我们=%-5s 同名=%-5s 官方独有=%-5s 我们独有=%s\n" \
  "$1" "$(wc -l < "$W/off_$2.txt")" "$(wc -l < "$W/our_$2.txt")" \
  "$(comm -12 "$W/off_$2.txt" "$W/our_$2.txt" | wc -l)" \
  "$(comm -23 "$W/off_$2.txt" "$W/our_$2.txt" | wc -l)" \
  "$(comm -13 "$W/off_$2.txt" "$W/our_$2.txt" | wc -l)"; }

comm -23 "$W/off_mod.txt" "$W/our_mod.txt" > "$W/mod_gap.txt"
awk 'NR==FNR{p[$0]=1;next} ($0 in p)' "$W/our_prop.txt" "$W/mod_gap.txt" | sort -u > "$W/b_prop.txt"
awk 'NR==FNR{o[$0]=1;next}{n="on" toupper(substr($0,1,1)) substr($0,2);
     if ((n in o)||("on"$0) in o) print}' "$W/our_on.txt" "$W/mod_gap.txt" | sort -u > "$W/b_event.txt"
sort -u "$W/b_prop.txt" "$W/b_event.txt" > "$W/b_cov.txt"
comm -23 "$W/mod_gap.txt" "$W/b_cov.txt" > "$W/b_true.txt"

echo "── 六个公开面的对齐度（按**符号名**比，不比重载 arity）──"
pair "工厂 Factories" fac
pair "修饰符 Modifiers" mod
pair "钩子 Hooks" hook
pair "主题 Theme" theme
pair "元素类型 Element" elem

echo
echo "── 钩子面自证：'注释不算声明'这条规则得有牙齿 ──"
# 同一条 `find_hook_scan` 跑一份合成源码（**不是**复制一份规则再各测各的——那正是
# "拿两套扫描器扫同一份源码得到三个读数" 那一坑的成因）。三个判据：
#   ① 真声明必须在（规则不能把钩子扫没了，否则缺口会假降）；
#   ② 只在注释里出现的名字必须不在（本坑的正身：`// ① UseWindow() →` 造出过一条假转绿）；
#   ③ 代码行尾注释里的名字必须不在（行首过滤挡不住这一形状）。
S="$W/hook_selfcheck"; mkdir -p "$S/Core" "$S/Hooks"
cat > "$S/Core/Sample.cs" <<'CS'
// 官方有 UseOnlyInComment()，我们只是在移植头里提了它一次 —— 这不是声明。
public sealed partial class RenderContext
{
    public ColorScheme UseRealHook() => ColorScheme.Light;   // UseTrailingComment() 也不算
}
CS
SH="$(find_hook_scan "$S")"
grep -qx UseRealHook <<<"$SH" && echo "  ✓ 正对照：真声明扫得到" || { echo "  ✗ 规则改坏了：真声明扫不到了" >&2; exit 1; }
grep -qx UseOnlyInComment <<<"$SH" && { echo "  ✗ 注释里的名字又被当成声明了" >&2; exit 1; } || echo "  ✓ 注释里的名字不算声明（本坑的回归判据）"
grep -qx UseTrailingComment <<<"$SH" && { echo "  ✗ 行尾注释里的名字又被当成声明了" >&2; exit 1; } || echo "  ✓ 行尾注释里的名字不算声明"

echo
echo "── 修饰符缺口拆三档（346 这一档最容易高估，必须拆）──"
printf "  官方有、我们没有：      %s\n" "$(wc -l < "$W/mod_gap.txt")"
printf "   ├─ 已有同名属性，只缺 fluent：   %s\n" "$(wc -l < "$W/b_prop.txt")"
printf "   ├─ 已有 onX 工厂回调，只缺 fluent： %s\n" "$(wc -l < "$W/b_event.txt")"
printf "   └─ 名字在任何一侧都没出现（真缺）： %s\n" "$(wc -l < "$W/b_true.txt")"

if [[ "$WANT_LISTS" == 1 ]]; then
  mkdir -p "$OUT"
  for f in off_fac our_fac off_mod our_mod off_hook our_hook off_theme our_theme off_elem our_elem \
           mod_gap b_prop b_event b_true; do cp "$W/$f.txt" "$OUT/$f.txt"; done
  echo
  echo "逐条清单已写入 ${OUT#$ROOT/}/（每个文件一行一个符号名，可直接 grep/comm）"
fi

cat <<'NOTE'

── 这招的边界（读数字之前先看）─────────────────────────────────
1. 只比名字，不比参数类型与 arity。`Button(string,Action)` 与 `Button(Command)`
   都折叠成一个 `Button`，所以"同名"里混着"名字对了、签名不同"的情况。
2. 我们把一批 type-specific sugar 做成了修饰符（`Body`/`Caption`/`Subtitle`/`Title`），
   官方把它们做成**工厂**（返回 TextBlockElement）。同一个概念落在不同分节，
   于是"官方独有工厂"里会混进这类纯归属差异——它是真缺口，但补法只是加个工厂。
3. 我们的清单抽自源码声明，不是从程序集反射：私有/内部重载、以及藏在基类上的成员看不见。
   官方那份 dump 反而是反射产物（"Source of truth: Reactor.dll public surface"），
   两边精度不对称，**缺口只会报少不会报多**。
4. 每一面都写死了"从哪个目录抽"（factories→Elements/Factories*，hooks→Core/+Hooks/，
   元素→Elements/+Core/）。**把类型搬到新目录却不改这一行，读数会假装什么都没发生**——
   第三批立起 `Hooks/` 目录时就踩过：名义缺口一动不动，探针却已经转绿 5 个文件。
   读"某个面没变化"之前，先确认那个目录在这条 glob 里。
NOTE
