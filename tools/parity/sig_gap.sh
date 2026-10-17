#!/usr/bin/env bash
# 签名级对照尺子：同一个工厂名，官方怎么声明、我们怎么声明，逐条并排比。
#
# 为什么需要第八把尺子：`api_gap.sh` 只比**名字**（它自己的 §7 边界 3 写了"不比重载 arity"），
# 而"代码无缝互迁移"真正咬人的是**具名实参**——官方 `Button("x", onClick: …)`，
# 我们若把参数叫 `onPressed`，两边都能编过、迁移过去直接 CS1739。名字差集对这一类全盲。
#
# 判据来源：两侧都从**声明原文**抽，不吃反射，也不吃 `reactor.api.txt` 那份文本 dump。
#   官方：microsoft-ui-reactor/src/Reactor/Elements/Dsl.cs（工厂集中在这一个文件）
#   我们：Reactor.uwp/Elements/Factories*.cs
# 抽法：`public static <返回类型> <Name>(<参数表>)`，参数表跨行时按**圆括号配对**收完
# （尖括号不算深度：`Action? onClick = null` 里没有圆括号，`default(int)` 里有）。
# 每个参数切成「类型 / 名字 / 有无默认值」，顶层逗号才当分隔符。
#
# 用法：bash tools/parity/sig_gap.sh [控件名 …]      # 不带参数 = 全量摘要
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
OFF="${OFFICIAL_DSL:-/d/fluentapps/repos/test/microsoft-ui-reactor/src/Reactor/Elements/Dsl.cs}"
OUR_DIR="$ROOT/Reactor.uwp/Elements"
W=${SIG_GAP_DIR:-$(mktemp -d)}; mkdir -p "$W"; trap '[[ -n ${SIG_GAP_DIR:-} ]] || rm -rf "$W"' EXIT
[[ -f "$OFF" ]] || { echo "找不到官方工厂源文件：$OFF（可用 OFFICIAL_DSL= 覆盖）" >&2; exit 1; }

# ── 抽一侧签名：每行 = name ⇥ 参数个数 ⇥ 返回类型 ⇥ 类型表 ⇥ 参数名表 ⇥ 默认值表 ──
EXTRACT_AWK='
  function balanced(s,   o, c) { o = s; gsub(/[(]/, "", o); c = s; gsub(/[)]/, "", c); return length(s) - length(o) == length(s) - length(c) }
  function emit(   lp, head, n, pieces, fname, ret, params, depth, buf, j, c, np, P, i, s, q, m2, pname, ptype, hasdef, ty, nm, dd, tc) {
    if (sig == "") return
    lp = index(sig, "(")
    if (lp == 0) { sig = ""; return }
    head = substr(sig, 1, lp - 1)
    n = split(head, pieces, /[ \t]+/)
    fname = pieces[n]
    # 泛型方法名会把类型参数一起带进来（`ListView<T> ListView<T>(…)` → 末段是 `ListView<T>`），
    # 不归一化就会把"官方有泛型重载"报成"官方有个叫 ListView<T> 的工厂"。
    gsub(/<.*$/, "", fname)
    ret = head
    sub(/^public[ \t]+static[ \t]+/, "", ret)
    sub(/[ \t]+[A-Za-z_][A-Za-z0-9_]*$/, "", ret)
    gsub(/[ \t]+/, "", ret)
    params = substr(sig, lp + 1)
    sub(/\)[ \t]*.*$/, "", params)
    gsub(/[\n\r\t]+/, " ", params)
    depth = 0; buf = ""; np = 0
    for (j = 1; j <= length(params); j++) {
      c = substr(params, j, 1)
      if (c == "(" || c == "[" || c == "<") depth++
      else if (c == ")" || c == "]" || c == ">") depth--
      if (c == "," && depth == 0) { P[np++] = buf; buf = ""; continue }
      buf = buf c
    }
    if (buf != "") P[np++] = buf
    ty = ""; nm = ""; dd = ""; tc = 0
    for (i = 0; i < np; i++) {
      s = P[i]; gsub(/^[ \t]+|[ \t]+$/, "", s)
      if (s == "") continue
      hasdef = 0
      if (match(s, /=[^=]/)) { hasdef = 1; s = substr(s, 1, RSTART - 1) }
      gsub(/[ \t]+/, " ", s); gsub(/ +$/, "", s)
      m2 = split(s, q, " ")
      pname = q[m2]; ptype = ""
      for (j = 1; j < m2; j++) {
        # params / ref / out / in 是**修饰符**不是类型的一部分：官方
        # `params MenuFlyoutItemBase[] items` 早先会被拼成 `paramsMenuFlyoutItemBase[]`，
        # 与我们的 `MenuFlyoutItemBase[]` 一比就报假 type 差异。
        if (q[j] == "params" || q[j] == "ref" || q[j] == "out" || q[j] == "in") continue
        ptype = ptype q[j]
      }
      ty = ty ptype ";"; nm = nm pname ";"; dd = dd (hasdef ? "d" : "-"); tc++
    }
    # `global::` 是官方源码里防歧义的前缀，与类型本身无关（`global::Windows.UI.Color`
    # 和 `Windows.UI.Color` 是同一个类型），不归一化就会报一片假 type 差异。
    gsub(/global::/, "", ty)
    printf "%s\t%d\t%s\t%s\t%s\t%s\n", fname, tc, ret, ty, nm, dd
    sig = ""
  }
  {
    line = $0
    gsub(/\r/, "", line)
    if (line ~ /^[ \t]*public[ \t]+static[ \t]+/ && line ~ /\(/ && line !~ /^[ \t]*public[ \t]+static[ \t]+class/) {
      emit()
      if (line ~ /\)/) { sig = line; emit() } else sig = line
      next
    }
    if (sig != "") { sig = sig " " line; if (balanced(sig)) emit() }
  }
  END { emit() }
'
awk "$EXTRACT_AWK" "$OFF" | sort -u > "$W/off.txt"
cat "$OUR_DIR"/Factories*.cs 2>/dev/null | awk "$EXTRACT_AWK" | sort -u > "$W/our.txt"

TOTAL=$( (cut -f1 "$W/off.txt"; cut -f1 "$W/our.txt") | sort -u | wc -l )
echo "官方工厂签名 $(wc -l < "$W/off.txt") 条 / 我们 $(wc -l < "$W/our.txt") 条 ｜ 工厂名合计 $TOTAL 个（同一名字的多条重载各算一行）"

ONLY_OFF=$(comm -23 <(cut -f1 "$W/off.txt" | sort -u) <(cut -f1 "$W/our.txt" | sort -u))
ONLY_OUR=$(comm -13 <(cut -f1 "$W/off.txt" | sort -u) <(cut -f1 "$W/our.txt" | sort -u))
echo "── 只有官方有这个工厂名（$(printf '%s' "$ONLY_OFF" | grep -c .) 个）──"
printf '%s\n' "$ONLY_OFF" | tr '\n' ' '; echo
echo "── 只有我们有（$(printf '%s' "$ONLY_OUR" | grep -c .) 个）──"
printf '%s\n' "$ONLY_OUR" | tr '\n' ' '; echo

# 共有名字：判据是**可调用性**，不是"签名文本相等"。
# 官方一条重载 O（元数 ko、必填 ro、类型序列 To、参数名序列 No）能不能原样搬到我们身上，
# 取决于我们是否存在一条 U（元数 km、必填 rm、Tm、Nm）满足：rm ≤ ko ≤ km（我们多出来的尾巴
# 必须都带默认值）、前 ko 个类型逐个相等。名字也相等 ⇒ 位置实参和具名实参都能迁；
# 类型对得上但名字对不上 ⇒ 位置实参能迁、`name:` 一迁就 CS1739。
# ⚠ 早先这版按"元数相等"配对，把官方 `Button(string, Action?)` 配到我们的
# `Button(Element, Action?)` 上，报出 71 条假 arity——`ProgressBar(value: 40)` 这类
# "我们多几个带默认值的参数"的形态被当成缺口，尺子一响就白修一轮。
awk -F'\t' '
  function req(dd,   i, n) { n = length(dd); for (i = 1; i <= n; i++) if (substr(dd, i, 1) == "d") return i - 1; return n }
  function nth(s, k,   P, n) { n = split(s, P, ";"); return (k <= n ? P[k] : "") }
  function seq_eq(a, b, k,   i) { for (i = 1; i <= k; i++) if (nth(a, i) != nth(b, i)) return 0; return 1 }
  function seq_name(a, b, k,   i) { for (i = 1; i <= k; i++) if (nth(a, i) != nth(b, i)) return 0; return 1 }
  NR==FNR { o[$1, ++oc[$1]] = $2 "\t" $4 "\t" $5 "\t" $6; onames[$1] = 1; next }
  { u[$1, ++uc[$1]] = $2 "\t" $4 "\t" $5 "\t" $6; unames[$1] = 1 }
  END {
    for (name in onames) {
      if (!(name in unames)) continue
      for (i = 1; i <= oc[name]; i++) {
        split(o[name, i], A, "\t")
        ko = A[1] + 0; ro = req(A[4])
        best = ""; named = 0; typed = 0
        for (j = 1; j <= uc[name]; j++) {
          split(u[name, j], B, "\t")
          km = B[1] + 0; rm = req(B[4])
          if (rm <= ko && ko <= km && seq_eq(A[2], B[2], ko)) {
            named = seq_name(A[3], B[3], ko)
            if (named) { best = "same"; break }
            if (!typed) { best = "argname"; typed = 1; ournames = B[3] }
          }
        }
        if (best == "same") { printf "same\t%s\t%s\n", name, A[2] > "/dev/stderr"; continue }
        # ⚠ 这里曾经打的是**官方自己的**类型表（A[2]），看起来像"我们的类型"，于是
        # `PasswordBox 官方 password;onPasswordChanged 我们 Optional<string>;…` 被读成
        # "我们参数名不同、类型也不同"。差异类别是 argname 时，两侧都要打**参数名**。
        if (best == "argname") { printf "argname\t%s\t官方 %s\t我们 %s\n", name, A[3], ournames; continue }
        # 没有可接受的重载：再分"类型对不上"与"根本没有这个形状"。
        # 对不上的时候先看**归一化后**是否相等——可空注解（`Element[]` vs `Element?[]`）
        # 与限定名（`Windows.UI.Color` vs `Color`）都不影响绑定，位置实参照旧能迁，
        # 把它们算进缺口会让尺子虚报 30+ 条（实测：80 条 type 里一大半是这两类）。
        near = ""; nearnorm = ""
        for (j = 1; j <= uc[name]; j++) {
          split(u[name, j], B, "\t")
          km = B[1] + 0; rm = req(B[4])
          if (rm <= ko && ko <= km) { near = B[2]; nearnorm = B[2]; break }
        }
        if (near != "") {
          x = A[2]; y = nearnorm
          gsub(/\?/, "", x); gsub(/[A-Za-z0-9_]+\./, "", x)
          gsub(/\?/, "", y); gsub(/[A-Za-z0-9_]+\./, "", y)
          if (x == y) { printf "annotation\t%s\t官方 %s\t我们 %s\n", name, A[2], near; continue }
          printf "type\t%s\t官方 %s\t我们同位置是 %s\n", name, A[2], near
        } else printf "missing\t%s\t官方 %d 参（必填 %d）%s\t我们接不住这个调用形状\n", name, ko, ro, A[2]
      }
    }
  }
' "$W/off.txt" "$W/our.txt" 2>"$W/same.txt" | sort > "$W/diffs.txt"

echo "── 共有工厂名的逐条差异（missing=接不住这个调用形状 / type=同位置类型真不同 / annotation=只差可空注解或限定名 / argname=类型同但参数名差）──"
printf '  missing     %s 条\n  type        %s 条\n  annotation  %s 条\n  argname     %s 条\n' \
  "$(grep -c '^missing' "$W/diffs.txt")" "$(grep -c '^type' "$W/diffs.txt")" \
  "$(grep -c '^annotation' "$W/diffs.txt")" "$(grep -c '^argname' "$W/diffs.txt")"
echo "  可原样调用 $(wc -l < "$W/same.txt") 条"
echo
if [[ $# -gt 0 ]]; then
  echo "── 指定名字的明细 ──"
  for n in "$@"; do
    echo "▍$n"
    grep -P "^(missing|type|argname)\t\Q$n\E\t" "$W/diffs.txt" | sed 's/\t/  |  /g; s/^/    /' || true
    grep -cP "^same\t\Q$n\E\t" "$W/same.txt" | sed 's/^/    可原样调用 /;s/$/ 条/' || true
    echo "      官方签名（元数 / 返回 / 类型 / 参数名 / 默认值）："; grep -P "^$n\t" "$W/off.txt" | sed 's/^/        /' | cut -f2- || true
    echo "      我们签名："; grep -P "^$n\t" "$W/our.txt" | sed 's/^/        /' | cut -f2- || true
  done
else
  # 全列而不截断：差异一共 80 余条，"前 40"恰好把按字母排在后面的控件全藏掉，
  # 会让人把"没打印"读成"没差异"。
  echo "── 差异全列 ──"
  sed 's/\t/  |  /g; s/^/  /' "$W/diffs.txt"
fi
