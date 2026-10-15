# 把 Internal/*.cs 里每个顶层类型的**源码区域**切成独立文件，并记下它的基类。
#
# 为什么要有这一层：属性到底有没有被消费，只能在"服务它的那个 handler"里判。
# 全仓库找 `.Tag` 是找不到答案的——控件侧、别的记录侧、CtlId.Tag(control) 这种
# 同名方法全都会命中，口径一粗就得到"候选数 0"这种自相矛盾的数（台账里
# "得数为 0/全中就先怀疑工具"那条规矩）。
#
# 区域口径换了两次，都记在这儿，别改回去：
#   v1「下一个 public/internal 声明行收尾」：handler 内部本来就有 public 成员和
#      嵌套类型（VirtualizingListHandler 里的 `State.Element`），区域在类体中间被
#      截断，Mount/Update 的真实读数全落到别的桶，产出一批"作用域 0 次、全局有读数"
#      的假空隙。
#   v2「数花括号深度」：要先剥字符串和注释（日志插值串里有大量 `{}`，
#      Handlers.Controls.cs 有 48 处）。但剥不干净——
#      Handlers.Template.cs:1190-1193 那种
#      `$"路径={(isBack ? "GoBack" : "前进Navigate")}"` 在插值洞里再开字符串，
#      普通串状态机看见洞里的引号就误判成串结束，深度数歪，整份文件错位。
#      给 C# 插值串写完整语法机不是这一层的活。
#   v3（本版）**按缩进**划：类型声明行的缩进为 ind，区域到"第一个缩进 <= ind 的
#      单独 `}` 行"为止。格式化良好的 C# 里，类体内的块闭合永远比类型声明更靠右，
#      所以这条规则不需要理解字符串和注释——这正是它的优点（注释、插值串、
#      `#if` 全都不影响）。前提已机械核过：Internal/*.cs 每个文件的顶格 `}` 行数
#      与顶层类型数一致（唯一多出来的那处是 Handlers.DateTime.cs:442
#      `    internal sealed class CalendarViewHandler` 声明缩进了 4 格、闭括号在 0 列，
#      本规则按 min(ind, ...) 照样收得住）。
#   自检：每个区域最后一行必须是那个 `}`；不满足就写进 depth_warn 让驱动报出来。
#      区域的最后一个 `}` 收错时，读数会**多算**（把后面类的读数和进来），
#      方向上是"低估空隙"，与整体口径一致；但自检仍要打出来。
#   又踩了一次 gawk 的坑并记死：正则常量里的 `\b` 是**退格符**，不是词边界
#      （gawk 的词边界是 `\y`）。用它当词边界时 is_typedecl 恒为假，
#      整个脚本安静地输出 0 个区域——"全不中"那种坏法。这里改用 `[^A-Za-z0-9_]` 前缀。
#
# 输出：
#   $W/span/<类名>.txt      每个顶层类型的源码区域（同名多处累加）
#   $W/bases.tsv            类名<TAB>基类名（无泛型实参，供继承链上溯）
#   $W/depth_warn.txt       区域形状不符合预期的地方
BEGIN {
    cls = ""; out = ""; buf = ""
    ind = -1
    last_file = ""
}

# 行首空白宽度（tab 记 1 格，只比大小不比观感）
function indent(line) { match(line, /^[ \t]*/); return RLENGTH }

# 类型声明行：可见性/修饰符开头，带 class|struct|record，且不在大括号里
# （本仓库 Internal 的顶层类型一律顶格或近顶格；方法体内的局部函数不会有 class 关键字）
function is_typedecl(line) {
    return line ~ /^[ \t]*(public|internal|private|protected|static|abstract|sealed|partial|file)[ \t]/ \
        && line ~ /[^A-Za-z0-9_](class|struct|record)[ \t]+[A-Za-z_]/ \
        && line !~ /^[ \t]*\/\//
}

{
    if (FILENAME != last_file) {                       # 换文件：收尾复位
        if (out != "") printf "%s", buf > out
        cls = ""; out = ""; buf = ""; ind = -1; base_pending = 0
        last_file = FILENAME
    }

    line = $0

    if (cls == "" && is_typedecl(line)) {
        # 只在"当前不在区域内"时开区域 → 嵌套类型归外层（它读的也是外层那个 element）
        match(line, /[^A-Za-z0-9_](class|struct|record)[ \t]+([A-Za-z_][A-Za-z0-9_]*)/, m)
        cls = m[2]
        out = span "/" cls ".txt"
        buf = ""
        ind = indent(line)
        decl_nr = FNR
        base_pending = 1
        # 基类：同行 `: Base`（泛型实参在 `<` 处截断）
        if (match(line, /[^A-Za-z0-9_](class|struct|record)[ \t]+[A-Za-z0-9_]+[ \t]*:[ \t]*([A-Za-z_][A-Za-z0-9_]*)/, b)) {
            print cls "\t" b[2] > bases
            base_pending = 0
        }
    } else if (cls != "" && base_pending && FNR - decl_nr <= 3 \
        && match(line, /^[ \t]*:[ \t]*([A-Za-z_][A-Za-z0-9_]*)/, b)) {
        # 类名换行写、基类在下一行的形状（Handlers.DateTime.cs:293 就是这种）。
        # 必须限窗口：base_pending 不限行数的话，类体里任意一个以 `:` 开头的
        # 续行（三目/LINQ 换行）都会被当成基类，凭空造出 `X<TAB>string` 这种边，
        # 而链一旦拐进不存在的 span 文件就停 —— 抽象基类里的读数全丢。
        if (b[1] !~ /^(string|int|long|bool|var|object|new|void|true|false|null)$/) {
            print cls "\t" b[1] > bases
        }
        base_pending = 0
    }
    if (cls != "" && FNR - decl_nr > 3) base_pending = 0

    if (out != "") {
        buf = buf line "\n"
        # 区域收：单独一行的 `}`，缩进不超过声明行
        if (line ~ /^[ \t]*}[ \t]*$/ && indent(line) <= ind) {
            printf "%s", buf > out
            cls = ""; out = ""; buf = ""
        }
    }
}
END {
    if (out != "") {
        print "区域未闭合（缺缩进 <=声明 的 `}`）: " last_file " -> " cls > depth_warn
        printf "%s", buf > out
    }
}
