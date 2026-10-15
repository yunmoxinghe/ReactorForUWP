#!/usr/bin/env bash
# 属性级"空隙"扫描：找出**声明了但框架里从没读过**的元素属性。
#
# 它回答的是 api_gap.sh 答不了的那一半问题。api_gap.sh 比的是"公开面的形状"
# （官方有的修饰符我们有没有），口径是名字；本脚本比的是"声明了的东西有没有接线"，
# 口径是读取点。两者的差集才是"作者以为设了有用、实际上设了没反应"的那一类空隙——
# 首例见 docs/parity/api-gap.md 的 NavigationViewItemData.Tag：
# 记录声明了 Tag，全框架零读取，ApplyMenuItems 反而把 **int 下标**写进控件的 Tag。
#
# 为什么不用反射/编译器：本机没有可用 Python，也没有 MetadataLoadContext 依赖；
# 而这个程序集引用 Windows.UI.Xaml，脱离 UWP 运行时反射加载即失败
# （同一段说明见 api_gap.sh 开头）。所以这是**源码级下界**。
#
# 归属范围（scope）是本脚本唯一要紧的口径：
#   * 元素记录（有 handler 的）：它自己的 handler 类区域，**加上整条继承链**
#     —— ListViewHandler 的公共属性是在抽象基类 ItemsViewHandler 里读的，
#       只扫自己那十几行就会误报成"没接线"。
#       类区域按**缩进**切（见 handler-spans.awk 文件头，那一段记了两次改错口径的原因）。
#   * 数据记录（NavigationViewItemData 这种没有 handler 的）：凡提到它的 handler 区域。
#   * 两者都落空的记录：单列"无归属"，不进报警口径（报了也没法判）。
#   范围内 `\.属性名` 且后面不是 `=` 的算一次读取；后面是 `(` 的算一次**调用**
#   —— 委托属性（Func/Action）只被调用，不单独统计这一路就会把
#   `element.Factory()` 判成"没接线"（Handlers.Native.cs:24 就是它）。
#   附着属性（Canvas.SetTop 那族）走 Set/Get 名字索引免罪。
#   同名成员（控件侧 nav.Tag、CtlId.Tag(、别的记录的 .Header）会被算成读取 ——
#   所以这个口径**只会低估空隙，不会高估**；低估出来的数才敢写进台账。
#   报警项仍要人工复核"全局"那一列：全局也是 0 = 确证未接线。
#
# 全部索引一次成型（每类只扫一遍源码），五百多个属性逐项 grep 的写法会跑到天黑。
# 报警项**人工判过之后登记进 tools/parity/inert-props-reviewed.tsv**（成因要能在源码里
# 指到行）：这一层口径天然有盲区（接线写在 Internal/ 之外、`var` 接收者认不出），
# 不登记的话每一轮都要重判同一批假空隙——上一轮就是这么把"20 项存疑"判成"1 项真空隙"的。
#
# 用法：  bash tools/parity/inert_props.sh            # 只打报警清单（约 2 分半）
#         bash tools/parity/inert_props.sh --all      # 连"已接线/已判成因"的属性一起打（审计用）
#         bash tools/parity/inert_props.sh --raw      # 保留临时目录并打印路径
set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
FW="$ROOT/Reactor.uwp"
INT="$FW/Internal"
ELE="$FW/Elements"
# 临时目录里的文件一律用 grep 而不是 rg 读：本机的 rg 是 Windows 程序，
# 看不见 MSYS 的 /tmp 路径，路径解析不出来时会退回"等 stdin"，脚本就挂在那里
# 一声不响（踩过一次）。全仓库那一遍索引走的也是仓库内路径，grep 够快。
#
# reads() —— 把"成员读取点"抽成标识符流，后面拿它做直方图。
# 两条踩过的坑，别改回"一条正则搞定"的写法：
#   1. **不能用 \K**：GNU grep 的 -o 配 \K 会把命中标识符的尾巴截掉
#      （`.Consumed` 报成 `Consum`、`.CoerceValue` 报成 `Coerc`）；
#   2. **也不能靠尾部的 (?![ \t]*[=(]) 前瞻**：同样截尾（`.Value` 报成 `.Valu`），
#      于是直方图里的名字一个都对不上属性名，全部属性都成"零读取"。
#      那种"全部报警"的得数本身就是工具坏了的证据（台账：全中/全不中都先怀疑工具）。
# 所以改成"多吞两个字符、判归属交给 awk"：尾串以 `=`（非 `==`）开头的是写，
# 以 `(` 开头的是方法调用，两者都不算读取。
#   3. **还有一条**：`--include='*.cs'` 只能用在"扫整棵树"那一遍，别贴在明确点名
#      的临时文件上——范围文件是 `.txt`，带上这个过滤器就一个字节都不读，
#      于是每个属性都成"归属内 0"（同样是"全中/全不中"那种坏法）。
_READ_PAT='\.[ \t]*[A-Za-z_][A-Za-z0-9_]*[^\n]{0,2}'
_read_filter='
    {
        s = $0
        sub(/^[ \t]*\.[ \t]*/, "", s)
        match(s, /^[A-Za-z_][A-Za-z0-9_]*/)
        nm = substr(s, 1, RLENGTH); tail = substr(s, RLENGTH + 1)
        sub(/^[ \t]+/, "", tail)
        if (tail ~ /^=[^=]/ || tail ~ /^=$/ || tail ~ /^\(/) next
        print nm
    }'
reads_file() { grep -ohP "$_READ_PAT" "$@" 2>/dev/null | awk "$_read_filter"; }
reads_tree() { grep -rhoP "$_READ_PAT" --include='*.cs' --exclude-dir=bin --exclude-dir=obj "$@" 2>/dev/null | awk "$_read_filter"; }
histogram() {                   # $1 = 输入文件, $2 = 输出文件：count<TAB>name
    reads_file "$1" | sort | uniq -c | awk '{print $1"\t"$2}' > "$2"
}
# calls_* —— 委托属性（`Func<…>` / `Action<…>`）的**消费方式是调用**：
#   Handlers.Native.cs:24 `element.Factory()`、`newElement.Factory()`。
# 上面那条"尾巴是 `(` 就不算读取"的规则把它们全剔了，于是每个委托属性都成假空隙
# （首例 NativeElement.Factory：框架明明在调它，报表却说没接线）。
# 所以另建一条"只统计 `名字(`"的通道，与读取通道取并集。
_call_filter='
    {
        s = $0
        sub(/^[ \t]*\.[ \t]*/, "", s)
        match(s, /^[A-Za-z_][A-Za-z0-9_]*/)
        nm = substr(s, 1, RLENGTH); tail = substr(s, RLENGTH + 1)
        sub(/^[ \t]+/, "", tail)
        if (tail ~ /^\(/) print nm
    }'
calls_file() { grep -ohP "$_READ_PAT" "$@" 2>/dev/null | awk "$_call_filter"; }
calls_tree() { grep -rhoP "$_READ_PAT" --include='*.cs' --exclude-dir=bin --exclude-dir=obj "$@" 2>/dev/null | awk "$_call_filter"; }
calls_histogram() { calls_file "$1" | sort | uniq -c | awk '{print $1"\t"$2}' > "$2"; }
WANT_ALL=0
KEEP=0
for a in "$@"; do
    [[ "$a" == "--all" ]] && WANT_ALL=1
    [[ "$a" == "--raw" ]] && KEEP=1
done

W="$(mktemp -d)"
[[ "$KEEP" == 1 ]] || trap 'rm -rf "$W"' EXIT
[[ "$KEEP" == 1 ]] && echo "临时目录：$W"
mkdir -p "$W/span" "$W/scope" "$W/sn" "$W/cn" "$W/raw" "$W/rd" "$W/recv" "$W/typed"

# ── 1. 每个 record 的属性清单 ────────────────────────────────────
awk -f "$ROOT/tools/parity/record-props.awk" "$ELE"/*.cs | sort -u > "$W/props.tsv"
cut -f1 "$W/props.tsv" | sort -u > "$W/records.txt"

# ── 1b. record 之间的继承边（供弱归属档算"继承族"） ───────────────
# 抽象基记录（ShapeElement）自己不在注册表里，走的是弱归属口径；
# 而它的属性是在泛型 handler 里读的：
#     internal sealed class ShapeHandler<TElement, TShape> : ...
#     protected override void Update(..., TElement newElement, ...)
#         PropWriter.Set(oldElement?.StrokeThickness, newElement.StrokeThickness, ...)
# 参数类型写成 `TElement` 而不是 `ShapeElement`，"类型化接收者"那条判据就永远认不出，
# RectangleElement.Stroke 这一族会整批报成假空隙（实测 10 条）。
# 所以这里再抽一层"谁继承谁"，派生记录的变量名一并算进类型化接收者。
grep -hoP '^[ \t]*(public|internal)[^;\n]*\brecord[ \t]+[A-Za-z_][A-Za-z0-9_]*[^;{]*:[ \t]*[A-Za-z_][A-Za-z0-9_]*' \
    "$ELE"/*.cs 2>/dev/null \
    | awk '{ rec = $0; sub(/^.*record[ \t]+/, "", rec); sub(/[^A-Za-z0-9_].*$/, "", rec);
             base = $NF; print rec "\t" base }' | sort -u > "$W/recbases.tsv"

family() {                      # $1 = 记录名 → 打印它自己 + 所有（递归）派生记录名
    awk -F'\t' -v root="$1" '
        BEGIN { n = 0; q[n++] = root; seen[root] = 1 }
        { edge[$1] = edge[$1] " " $2; child[$2] = child[$2] " " $1 }
        END {
            for (i = 0; i < n; i++) {
                cur = q[i]
                split(child[cur] " " cur, cand, / /)
                for (k in cand)
                    if (cand[k] != "" && !(cand[k] in seen)) { seen[cand[k]] = 1; q[n++] = cand[k] }
            }
            for (t in seen) print t
        }' "$W/recbases.tsv"
}

# ── 2. 每个 handler 类的源码区域 + 继承边 ────────────────────────
# 区域按**缩进**划（见 handler-spans.awk 文件头，那里记了两次换口径的原因）。
# 切歪的征候是"归属内 0 次、全局有读数"的成批假空隙，所以词法器一报警就要停下来看。
: > "$W/bases.tsv"
: > "$W/depth_warn.txt"
awk -v span="$W/span" -v bases="$W/bases.tsv" -v depth_warn="$W/depth_warn.txt" \
    -f "$ROOT/tools/parity/handler-spans.awk" "$INT"/*.cs
if [[ -s "$W/depth_warn.txt" ]]; then
    echo "!! 区域切分不可信（handler-spans.awk 的报警）：" >&2
    sort -u "$W/depth_warn.txt" | head -20 >&2
fi

# ── 3. handler 归属：以注册表为唯一权威，不去猜类名 ──────────────
# 排掉 `Register<TElement, THandler>()` 那行泛型**定义**（ElementHandler.cs:230）：
# 它长得和 76 条调用一模一样，混进来会多出一条指向不存在的类的边。
grep -hoP "Register<\s*\w+\s*,\s*\w+\s*>" "$INT"/*.cs 2>/dev/null \
    | grep -v 'TElement' \
    | tr -d ' \t' | sed -E 's/Register<([^,]+),([^>]+)>/\1\t\2/' | sort -u > "$W/pairs.tsv"

# 注册表读进内存：第 4 步要拿它判"这条记录有没有 handler 归属"，报表那一档也要用；
# 每个记录 fork 一次 grep 判归属，也是几百次进程创建。
declare -A STRONG
while IFS=$'\t' read -r rec _h; do STRONG[$rec]=1; done < "$W/pairs.tsv"

chain() {                       # $1 = handler 类名 → 打印它和整条继承链的区域
    local c="$1" guard=0 f
    while [[ -n "$c" && $guard -lt 12 ]]; do
        f="$W/span/$c.txt"
        [[ -f "$f" ]] && cat "$f"
        c="$(awk -F'\t' -v k="$c" '$1==k {print $2; exit}' "$W/bases.tsv")"
        guard=$((guard + 1))
    done
}

while IFS=$'\t' read -r rec handler; do
    chain "$handler" > "$W/scope/$rec.txt"
    histogram "$W/scope/$rec.txt" "$W/sn/$rec.tsv"
    calls_histogram "$W/scope/$rec.txt" "$W/cn/$rec.tsv"
    printf '%s\t%s\n' "$rec" "$handler" >> "$W/scope.tsv"
done < "$W/pairs.tsv"

# ── 4. 数据记录（注册表里没有 handler 的）：范围 = 全仓库提到它的文件 ──
#     这类记录（ContentDialogElement 走 ReactorDialog.ShowAsync、
#     NavigationViewItemData 被 NavigationView 携带、CanvasAttached 那族是附着属性）
#     不在 Internal 的 handler 类里接线，所以"服务它的 handler 区域"根本不存在。
#     退一档：凡提到这个类型名的源码文件都算它的读取范围。
#     这一档**同名成员挡不住**（`item.Tag` 也算 .Tag 的读数），
#     所以它的报警一律标 [弱归属]，并把"读数出现在哪些接收者上"打出来，人工判。
#
#     "谁提到了哪个记录"用**一遍**全仓库扫描建索引，不是每个记录名扫一遍树：
#     13 个弱归属记录 × 全量 grep 在这台机器上就是 1m50s，一遍只要几秒。
#     匹配一律 `-w`（整词）：少了它，`FlyoutElement` 会命中 `MenuFlyoutElement`，
#     把不相干的文件也算成这个记录的读取范围。
#     （试过用模式文件写 `\b名\b`：awk 的字符串常量里 `\b` 是**退格符**，
#       发出去的模式带着 0x08，grep 直接 rc=2 报错——所以改用 -w。）
grep -rnowF -f "$W/records.txt" --include='*.cs' --exclude-dir=bin --exclude-dir=obj "$FW" 2>/dev/null \
    | awk -F: '{ name = $NF; line = $0; sub(":" name "$", "", line); sub(/:[0-9]+$/, "", line); print name "\t" line }' \
    | sort -u > "$W/mention.tsv"
while read -r rec; do
    [[ -n "${STRONG[$rec]:-}" ]] && continue      # 有 handler 归属的走第 3 步的强口径，别覆盖它的直方图
    awk -F'\t' -v k="$rec" '$1 == k { print $2 }' "$W/mention.tsv" > "$W/rd/$rec.txt"
    (( $(wc -l < "$W/rd/$rec.txt") == 0 )) && continue
    # 一次 grep 出原始尾串流，读取通道和调用通道都从它派生（同一份文件清单
    # 扫两遍是白花的 fork）。
    xargs -a "$W/rd/$rec.txt" -d '\n' grep -ohP "$_READ_PAT" 2>/dev/null > "$W/raw/$rec.txt"
    awk "$_read_filter" "$W/raw/$rec.txt" | sort | uniq -c | awk '{print $1"\t"$2}' > "$W/sn/$rec.tsv"
    awk "$_call_filter" "$W/raw/$rec.txt" | sort | uniq -c | awk '{print $1"\t"$2}' > "$W/cn/$rec.tsv"
    # 另两样东西也一次抽干，别在报表循环里按属性重新 grep 整份文件清单：
    #   recv/$rec.tsv   接收者<TAB>属性 对 —— 判"这读数到底挂在谁身上"
    #   typed/$rec.txt  明确写成这个类型的变量名（`NavigationViewItemData data` → data）
    # 接收者要认 `data.Prop` 和 `data?.Prop` 两种：条件访问少算一个字符，
    # ToolTips.cs 的 `spec?.OnClosed` 就会整行抽不出接收者（报警项的接收者一列全空）。
    xargs -a "$W/rd/$rec.txt" -d '\n' grep -ohP "[A-Za-z_][A-Za-z0-9_]*\??[ \t]*\.[ \t]*[A-Za-z_][A-Za-z0-9_]*" 2>/dev/null \
        | awk '{ i = index($0, "."); r = substr($0, 1, i - 1); sub(/\?[ \t]*$/, "", r); print r "\t" substr($0, i + 1) }' \
        | sort -u > "$W/recv/$rec.tsv"
    # 类型化接收者要认全这四种写法：
    #   1) `Rec x` / `Rec? x` / `Rec[] xs` / `Rec<T> xs`
    #      —— 少了 `?`/`[]`/泛型实参，SwipeItemsData 那种
    #         `private static void ApplyItems(..., SwipeItemsData? group)` 判不出类型，
    #         group.Items 明明在读，报表却说"无类型化接收者"（假空隙）。
    #   2) 派生记录名：属性声明在抽象基记录（ShapeElement）上，
    #      而签名里写的是具体记录（RectangleElement）。
    #   3) **泛型类型参数**：`internal abstract class ShapeHandler<TElement, TShape>`
    #      带 `where TElement : ShapeElement`，参数一律写成 `TElement oldElement`。
    #      不认这一条，ShapeElement 那一族十条属性全成假空隙
    #      （归属内读数明明有 3~4 次，接收者 newElement/oldElement 却"没类型"）。
    #      约束到派生记录的（`where T : RectangleElement`）同样算。
    #   4) `var` 声明（MenuBarItemData 那族 `foreach (var data in ...)`）**认不出**，
    #      这是这一档的固有上限 —— 所以弱归属的报警只是"待人工判"，不是结论；
    #      报警项会把读数原行打出来，判起来是一眼的事。
    fam="$(family "$rec" | paste -sd'|' -)"
    [[ -z "$fam" ]] && fam="$rec"
    {
        xargs -a "$W/rd/$rec.txt" -d '\n' \
            grep -ohP "($fam)(<[^>]*>)?[\?\[\]]*[ \t]+[A-Za-z_][A-Za-z0-9_]*" 2>/dev/null \
            | awk '{ print $NF }'
        # 先拿到被约束到这个记录族上的类型参数名，再拿"以它为类型的变量名"
        tps="$(xargs -a "$W/rd/$rec.txt" -d '\n' \
                grep -ohP "where[ \t]+[A-Za-z_][A-Za-z0-9_]*[ \t]*:[ \t]*($fam)(?![A-Za-z0-9_])" 2>/dev/null \
                | awk -F'[ \t:]+|:' '{ print $2 }' | sort -u)"
        for tp in $tps; do
            xargs -a "$W/rd/$rec.txt" -d '\n' \
                grep -ohP "[ \t]$tp[\?\[\]]+[ \t]+[A-Za-z_][A-Za-z0-9_]*|[ \t]$tp[ \t]+[A-Za-z_][A-Za-z0-9_]*" 2>/dev/null \
                | awk '{ print $NF }'
        done
    } | sort -u > "$W/typed/$rec.txt"
    printf '%s\t%s\n' "$rec" "弱归属:$(wc -l < "$W/rd/$rec.txt")个文件" >> "$W/scope.tsv"
done < "$W/records.txt"

# ── 5. 全局读取索引（一遍扫完全框架） ────────────────────────────
# 全框架那一遍要排掉 bin/obj：UWP 工程会在 obj/ 下生成 .cs（GeneratedXaml 之类），
# 不排的话全局那一列里混进生成代码的读数，"全局 0"这个确证条件就不成立了。
# 原始尾串流**只落一份**，读取直方图和调用直方图都从它派生：
# 全框架那一遍 grep 是本脚本最贵的一步（十几秒），扫两遍纯浪费。
grep -rhoP "$_READ_PAT" --include='*.cs' --exclude-dir=bin --exclude-dir=obj "$FW" 2>/dev/null \
    > "$W/raw-global.txt"
awk "$_read_filter" "$W/raw-global.txt" | sort | uniq -c \
    | awk '{print $1"\t"$2}' > "$W/global.tsv"
awk "$_call_filter" "$W/raw-global.txt" | sort | uniq -c \
    | awk '{print $1"\t"$2}' > "$W/globalcall.tsv"

# 附着属性那一族（Canvas.SetTop / VariableSizedWrapGrid.SetRowSpan / Grid.SetColumn）
# 天生没有"点号读取"——它们是 `Set<Name>(el, v)` 这种静态方法调用，
# 按上面的口径全部会成"零读取"，整批假报警。所以另建一份"被 Set/Get 过的名字"索引，
# 命中就免罪（与第 C 族台账里"同一个值有两条通道"是同一类形状）。
grep -rhoP '\b(?:Set|Get)[A-Z][A-Za-z0-9_]*\(' --include='*.cs' \
     --exclude-dir=bin --exclude-dir=obj "$FW" 2>/dev/null \
    | sed -E 's/^(Set|Get)//; s/\($//' | sort -u > "$W/attached.txt"
# 查表全部走 bash 关联数组，不在属性循环里 fork awk/grep：
# 296 个属性 × 每个 4 次查表 = 一千多次进程创建，在这台机器上就是 100 秒起步
# （踩过：前一版就是这么慢的）。索引本身各只需一遍读文件，都是内置 read 循环。
declare -A GC SC ATT GCALL SCALL
while IFS=$'\t' read -r c n; do GC[$n]=$(( ${GC[$n]:-0} + c )); done < "$W/global.tsv"
while IFS=$'\t' read -r c n; do GCALL[$n]=$(( ${GCALL[$n]:-0} + c )); done < "$W/globalcall.tsv"
while read -r n; do ATT[$n]=1; done < "$W/attached.txt"
while IFS=$'\t' read -r rec _h; do STRONG[$rec]=1; done < "$W/pairs.tsv"
for f in "$W"/sn/*.tsv; do
    r="$(basename "$f" .tsv)"
    while IFS=$'\t' read -r c n; do SC["$r|$n"]=$c; done < "$f"
done
for f in "$W"/cn/*.tsv; do
    r="$(basename "$f" .tsv)"
    while IFS=$'\t' read -r c n; do SCALL["$r|$n"]=$c; done < "$f"
done

# 人工复核台账（inert-props-reviewed.tsv）：判过成因的报警项不再重复印出来，
# 只让**新出现**的报警浮出来。台账里 `gap:` 是"确认的空隙"，不算免罪，仍要报。
declare -A VERD
REVIEWED="$ROOT/tools/parity/inert-props-reviewed.tsv"
if [[ -f "$REVIEWED" ]]; then
    while IFS=$'\t' read -r rec prop verdict; do
        case "$rec" in ''|'#'*) continue ;; esac
        [[ -z "$prop" || -z "$verdict" ]] && continue
        VERD["$rec|$prop"]="$verdict"
    done < "$REVIEWED"
fi

# ── 6. 出报表（三档：确证 / 强归属存疑 / 弱归属存疑） ────────────
n_rec=$(wc -l < "$W/records.txt")
n_prop=$(wc -l < "$W/props.tsv")
n_owned=$(wc -l < "$W/pairs.tsv")

printf '记录数 %s（属性 %s 项）；注册表里有 handler 归属的记录 %s 个（其余走弱归属口径）\n\n' \
    "$n_rec" "$n_prop" "$n_owned"

hard=0
soft=0
weak=0
wired=0
judged=0
gap=0
while IFS=$'\t' read -r rec prop; do
    g="${GC[$prop]:-0}"
    gc="${GCALL[$prop]:-0}"
    if [[ -n "${ATT[$prop]:-}" ]]; then
        wired=$((wired + 1))
        (( WANT_ALL == 1 )) && printf '%-32s %-26s 全局 %s   [附着属性通道 Set/Get%s]\n' "$rec" "$prop" "$g" "$prop"
        continue
    fi
    strong=1
    [[ -z "${STRONG[$rec]:-}" ]] && strong=0
    s="${SC[$rec|$prop]:-0}"
    sc="${SCALL[$rec|$prop]:-0}"
    # 归属内的"消费" = 读取 + 调用（委托属性只被调用）
    consume=$((s + sc))
    tag_extra=""
    (( sc > 0 )) && tag_extra="·含调用 $sc"

    if (( consume == 0 && g == 0 && gc == 0 )); then
        v="${VERD[$rec|$prop]:-}"
        if [[ "$v" == wired:* ]]; then
            judged=$((judged + 1))
            (( WANT_ALL == 1 )) && printf '%-32s %-26s [已判·%s]\n' "$rec" "$prop" "${v#wired:}"
            continue
        fi
        [[ "$v" == gap:* ]] && { gap=$((gap + 1)); printf '【已知空隙】%-28s %-24s %s\n' "$rec" "$prop" "${v#gap:}"; continue; }
        hard=$((hard + 1))
        printf '【确证未接线】%-28s %-24s 全局 0\n' "$rec" "$prop"
        continue
    fi
    if (( strong == 1 )); then
        if (( consume == 0 )); then
            v="${VERD[$rec|$prop]:-}"
            if [[ "$v" == wired:* ]]; then
                judged=$((judged + 1))
                (( WANT_ALL == 1 )) && printf '%-32s %-26s [已判·%s]\n' "$rec" "$prop" "${v#wired:}"
                continue
            fi
            [[ "$v" == gap:* ]] && { gap=$((gap + 1)); printf '【已知空隙】%-28s %-24s %s\n' "$rec" "$prop" "${v#gap:}"; continue; }
            soft=$((soft + 1))
            printf '【疑·全局有同名读数】%-20s %-24s 归属内 0 全局 %s（读 %s / 调 %s）\n' \
                "$rec" "$prop" "$((g + gc))" "$g" "$gc"
        else
            wired=$((wired + 1))
            (( WANT_ALL == 1 )) && printf '%-32s %-26s 归属内 %s  全局 %s   [已接线%s]\n' \
                "$rec" "$prop" "$consume" "$((g + gc))" "$tag_extra"
        fi
        continue
    fi

    # 弱归属：读数存在，但要确认这些读数的接收者真是这个记录类型
    # （recv / typed 两份索引在第 4 步一次抽好，这里只做 join）。
    # 不用 `NR==FNR` 那个双文件惯用法：typed 文件为空时它会把第二个文件
    # 也当成第一个文件处理（FNR 与 NR 同时从 1 起），判据就悄悄反了。
    hit=0
    while read -r v; do
        [[ -z "$v" ]] && continue
        awk -F'\t' -v p="$prop" -v t="$v" '$2 == p && $1 == t { ok = 1; exit } END { exit !ok }' \
            "$W/recv/$rec.tsv" && { hit=1; break; }
    done < "$W/typed/$rec.txt"
    if (( hit == 1 )); then
        wired=$((wired + 1))
        (( WANT_ALL == 1 )) && printf '%-32s %-26s 归属内 %s  全局 %s   [已接线·弱归属]\n' "$rec" "$prop" "$consume" "$g"
    else
        v="${VERD[$rec|$prop]:-}"
        if [[ "$v" == wired:* ]]; then
            judged=$((judged + 1))
            (( WANT_ALL == 1 )) && printf '%-32s %-26s [已判·%s]\n' "$rec" "$prop" "${v#wired:}"
            continue
        fi
        if [[ "$v" == gap:* ]]; then
            gap=$((gap + 1))
            printf '【已知空隙】%-28s %-24s %s\n' "$rec" "$prop" "${v#gap:}"
            continue
        fi
        weak=$((weak + 1))
        printf '【疑·弱归属无类型化接收者】%-13s %-24s 归属内 %s 全局 %s 接收者: %s\n' \
            "$rec" "$prop" "$consume" "$((g + gc))" \
            "$(awk -F'\t' -v p="$prop" '$2 == p { printf "%s ", $1 }' "$W/recv/$rec.tsv" 2>/dev/null)"
        # 报警项把读数原行打出来：这一档的判据（`var` 声明的接收者、同名成员）
        # 认不出真类型，让人一眼看到"这几处到底是挂在谁身上"，
        # 比再多写一层启发式可靠。只对报警项做，代价按报警条数计（个位数）。
        if [[ -f "$W/rd/$rec.txt" ]]; then
            xargs -a "$W/rd/$rec.txt" -d '\n' grep -nP "[^A-Za-z0-9_]\.$prop\b" 2>/dev/null | head -6 \
                | sed 's/^/        /'
        fi
    fi
done < "$W/props.tsv"

echo
printf '新报警 %s 项（确证未接线 %s ｜ 强归属存疑 %s ｜ 弱归属存疑 %s）｜ 已知空隙 %s ｜ 已判成因 %s ｜ 已接线 %s ｜ 全部 %s\n' \
    "$((hard + soft + weak))" "$hard" "$soft" "$weak" "$gap" "$judged" "$wired" "$n_prop"

# 台账过期检查：登记过 (记录, 属性) 但属性清单里已经没有它了
# （属性被删了 / 记录改名了 / 抽取器口径变了），要提醒，否则台账会越积越假。
if (( ${#VERD[@]} > 0 )); then
    stale=0
    for key in "${!VERD[@]}"; do
        awk -F'\t' -v k="$key" '$1 "|" $2 == k { found = 1; exit } END { exit !found }' \
            "$W/props.tsv" || { (( stale++ )); printf '  台账过期项（属性清单里已无此项）: %s\n' "$key"; }
    done
    (( stale > 0 )) && printf '  —— 共 %s 条台账需要清理或更正\n' "$stale"
fi
echo "口径：【确证未接线】= 归属内既无读取也无调用、全框架也两者皆零，且没有 Set/Get 通道 —— 这一档可以直接当下结论；"
echo "      【强归属存疑】= 服务它的 handler 继承链里零消费，但框架别处有同名成员读数/调用，得人工判"
echo "                      （已知两类成因：接线写在 Internal/ 之外，如 Core/Navigation 那族；同名成员撞名。）"
echo "      【弱归属存疑】= 记录不在注册表里（靠别的元素携带，如 NavigationViewItemData），"
echo "      读数虽有但接收者没写成这个类型 —— 正是 data.Tag 那种'声明了没人接'的形状，人工判。"
echo "      委托属性（Func/Action）的消费方式是调用，走独立通道统计，不再被当成'零读取'。"
echo "      【已知空隙】= 台账里登记为 gap: 的项（确认承重不了，仍算报警）；"
echo "      【已判成因】= 台账里登记为 wired: 的项，判据要能在源码里指到行，见 tools/parity/inert-props-reviewed.tsv。"
[[ "$KEEP" == 1 ]] && echo "属性清单 $W/props.tsv ｜ 范围 $W/scope/ ｜ 读取直方图 $W/sn/ ｜ 调用直方图 $W/cn/"
exit 0
