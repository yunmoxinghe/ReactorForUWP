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

# fluent 修饰符：`Name(...)` 或 `Name<T>(...`，且实参表里必须有 this
grep -rhoP '[A-Za-z0-9_]+(<[^>]{0,40}>)?\(this ' "$FW"/Elements/ "$FW"/Core/ \
  | sed -E 's/<[^>]*>//; s/\(this //' | sort -u > "$W/our_mod.txt"

# 钩子面：官方把钩子放在 `Microsoft.UI.Reactor.Hooks`，我们过去全放在 `Core/`，
# 所以最早这行只扫 `Core/`。**第三批立起了 `Reactor.uwp/Hooks/` 目录**，
# 只扫 Core 就会把 `UseElementRef` / `UseElementFocus` 继续算成"官方独有"——
# 名义缺口对这一批纹丝不动，而探针那边 5 个文件已经转绿。
# 尺子看不见搬家，就得由搬家的人告诉它（边界 3 说的"只会报少"在这一条上是致命的）。
# 泛型钩子还要额外认一段 `<T>`：官方 dump 里写的是 `UseElementRef`（反射把泛型尾巴折掉了），
# 而源码里声明是 `UseElementRef<T>(...)`，名字后面紧跟的是 `<` 不是 `(`，
# 只按 `(?=\()` 抽就会把它继续算成"官方独有"（实测：第三批因此少认 1 个名字）。
grep -rhoP '\bUse[A-Za-z0-9_]+(<[A-Za-z0-9_,\s]+>)?(?=\()' "$FW"/Core/ "$FW"/Hooks/ \
  | sed -E 's/<.*$//' | sort -u > "$W/our_hook.txt"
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
