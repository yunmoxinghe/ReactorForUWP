# 抽 Elements/*.cs 里每个 record 的属性名。
#
# 为什么用"区域法"而不是括号配对：本仓库的顶层类型一律顶格，
# 于是一个 record 的区域 = 从它的声明行，到下一个顶格声明行之前。
# 区域内再分两类：
#   位置参数 —— record 头部括号里、按 depth-0 逗号切开的每一项，取"空格分隔的最后一个词"；
#   体内属性 —— 带 `{ get` 的行，取 `{` 前最后一个词。
# 注释行（`///`）跳过，避免把示例代码里的名字当成属性。
# static 成员一律不收：静态字段/常量不是"作者能设的每实例配置"，
#   它有没有人用是**另一个问题**（形状上属于"公共 API 里没人用的便利常量"，
#   不属于"作者设了没反应"的空隙）。
#
# 头部收口的口径换过一版，原因记死：
#   旧版靠"这一行出现 `)` 且紧跟 `;`/`:`/`{`"判头部结束。于是
#     public sealed record FrameNavState(bool CanGoBack, bool CanGoForward, int Depth)
#     {
#         public static readonly FrameNavState Initial = new(false, false, 1);
#   这种"头在本行就闭合、`{` 独占一行"的形状里头部一直没关，
#   那行 `= new(false, false, 1);` 被当成头部续行，按"最后一个词"取名，
#   凭空多出 `FrameNavState.Initial` 这个"属性"，还报成"确证未接线"的假空隙。
#   新版按**括号深度**收尾：声明行剥到第一个 `(` 后深度记 1，
#   累计到回落 0 即头部结束——与 `)` 后面跟什么无关。
#   多行拼接用**空格**而不是逗号：逗号会在 depth-0 处切出假参数。
#
# 输出： RecordName<TAB>PropName
function paramname(p,   toks, k) {
    sub(/=.*/, "", p)                       # 去掉默认值，否则 "= null" 会被当成名字
    gsub(/^[ \t]+|[ \t]+$/, "", p)
    if (p !~ /[ \t]/) return ""              # 只有一个词 = 不是 "Type Name" 形状
    k = split(p, toks, /[ \t]+/)
    if (toks[k] !~ /^[A-Za-z_][A-Za-z0-9_]*$/) return ""
    return toks[k]
}
function emitparams(block,   i, c, d, cur, nm) {
    d = 0; cur = ""
    for (i = 1; i <= length(block); i++) {
        c = substr(block, i, 1)
        if (c == "<" || c == "(" || c == "[" || c == "{") d++
        else if (c == ">" || c == ")" || c == "]" || c == "}") d--
        if (c == "," && d == 0) { nm = paramname(cur); if (nm != "") print rec "\t" nm; cur = "" }
        else cur = cur c
    }
    nm = paramname(cur); if (nm != "") print rec "\t" nm
}
# 本行在头部括号里的深度增量
function parendelta(s,   w, o, c) {
    w = s; o = gsub(/[(\[]/, "(", w)
    w = s; c = gsub(/[)\]]/, ")", w)
    return o - c
}
# 截到深度 0 的那个右括号之前（头部收尾处的括号不算内容）
function cutclose(s,   i, c, d, out) {
    d = 1; out = ""
    for (i = 1; i <= length(s); i++) {
        c = substr(s, i, 1)
        if (c == "(" || c == "<" || c == "[" || c == "{") d++
        else if (c == ")" || c == ">" || c == "]" || c == "}") {
            d--
            if (d == 0) return out
        }
        out = out c
    }
    return out
}
BEGIN { rec = ""; hdr = ""; inhdr = 0; hdr_depth = 0 }
function closeregion() {
    if (inhdr) { emitparams(cutclose(hdr)); inhdr = 0; hdr = ""; hdr_depth = 0 }
    rec = ""
}
{
    line = $0
    if (line ~ /^(public|internal)[ \t]/) {
        # 下一个顶层声明 = 上一个 record 的区域到此为止。
        # 注意：**头部闭合不等于区域结束**。旧版在这里对已经收完头部就 rec=""，
        # 于是
        #     public sealed record SwipeItemData          （没有位置参数）
        #     public sealed record X(A a)                 （头在本行就闭合）
        #     {  public string? Text { get; init; } }
        # 这两类 record 的体内属性一个都没进清单，属性总数被少报了一截
        # （实测漏掉 17 个 record：SwipeItemData、InfoBadgeElement、PopupElement 等）。
        closeregion()
        if (line ~ /^(public )?(sealed |abstract |partial |static )*record [A-Za-z_]*/) {
            rec = line; sub(/^.*record /, "", rec); sub(/[^A-Za-z0-9_].*$/, "", rec)
            if (line ~ /\(/) {
                t = line; sub(/^[^(]*\(/, "", t)
                hdr_depth = 1 + parendelta(t)                 # 剥掉的 `(` 计为 1
                if (hdr_depth <= 0) emitparams(cutclose(t))   # 头就闭合，区域继续（体内还有属性）
                else { inhdr = 1; hdr = t }
            }
        }
        next
    }
    if (rec == "") next
    if (line ~ /^[ \t]*\/\//) next
    if (inhdr) {
        hdr = hdr " " line
        hdr_depth += parendelta(line)
        if (hdr_depth <= 0) { emitparams(cutclose(hdr)); inhdr = 0; hdr = ""; hdr_depth = 0 }
        next
    }
    if (line ~ /[ \t]static[ \t]/) next                      # 静态成员不进属性清单
    if (line ~ /\{[ \t]*get/) {
        s = line; sub(/\{.*$/, "", s)
        nm = paramname(s); if (nm != "") print rec "\t" nm
    }
}
END { closeregion() }
