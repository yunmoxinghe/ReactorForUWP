using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.UI.Reactor.Core;

namespace Reactor.Core.Tests;

/// <summary>
/// Core 数据族（<c>AsyncValue</c> / <c>Callbacks</c> / <c>InfiniteResource</c>）的回归测试。
/// </summary>
/// <remarks>
/// <para>
/// 这三个文件是从官方 <c>src/Reactor/Core/{AsyncValue,Callbacks,InfiniteResource}.cs</c>
/// 逐文件原样搬来的（<c>port_diff.sh</c> 报"归一化后逐行相同"），所以这里断言的对象是
/// **官方的写法在 .NET 上实际怎么跑**，不是我们想要它怎么跑。官方那几条反直觉结果照原样
/// 钉住、不"顺手修"：第 8 节钉两条最扎眼的（重复交付累加、在途页挤掉刚交付的页），
/// 第 7 节还钉了一条 <c>ClearAllPages</c> 不清 <c>TotalCount</c> 的。
/// 另外反射量到一条编译器事实：abstract record 除了源码里那个 <c>private protected</c>
/// 无参构造子，还有一个编译器为 <c>with</c> 生成的 <c>protected</c> 拷贝构造子——
/// 层级闭包靠的是前者，别把"构造子不止一个"当成我们开的口子。
/// </para>
/// <para>
/// <b>台架为什么用 <c>string</c> 当 TItem，不用 <c>int</c>。</b>这条不是风格选择，是官方签名的
/// 硬约束：<c>InfiniteResource&lt;TItem&gt;</c> 的占位约定是"取不到就返回 <c>default</c>"，
/// 而 <c>TItem</c> 在官方声明里是**无约束类型参数**——C# 的 <c>TItem?</c> 对无约束 T 只是
/// "可为默认值"的注解，并不会把 <c>int</c> 变成 <c>Nullable&lt;int&gt;</c>。所以 TItem=int 时
/// 在途格子和"第 0 条数据"都取到 <c>0</c>，<c>is null</c> 恒假，整套分页断言会集体空转。
/// 官方自己的语料全是引用类型（记录、页面模型），这条边界本来就是踩不到的。
/// </para>
/// <para>
/// <c>InfiniteResource&lt;TItem&gt;</c> 的构造子与全部驱动口是 <c>internal</c>（官方由
/// <c>UseInfiniteResource</c> 这个 hook 调），hook 还没搬，所以这一族对外现在只有
/// <c>Page</c> / <c>LoadState</c> / <c>InfiniteResourceOptions</c> 的编译面。测试能直接开
/// 这些 internal，是因为无头工程把源码 <c>Compile Include</c> 进来、与测试同程序集；
/// 换句话说：<b>这一族的断言绕过了官方那个 hook，用测试台架替它</b>。
/// </para>
/// </remarks>
internal static class CoreDataFamilyTests
{
    internal static void Run()
    {
        Program.Section("Core 数据族 / AsyncValue<T> 四态与 Match");
        AsyncValueStates();

        Program.Section("Core 数据族 / Callbacks<T>（回调不参与 memo）");
        CallbacksAlwaysEqual();

        Program.Section("Core 数据族 / Page / LoadState / Options 默认值");
        PageAndOptions();

        Program.Section("Core 数据族 / InfiniteResource 拉取模型");
        PullModel();

        Program.Section("Core 数据族 / 游标、末尾与 TotalCount");
        CursorAndEnd();

        Program.Section("Core 数据族 / 错误与重试");
        FailureAndRetry();

        Program.Section("Core 数据族 / LRU 与容量上限");
        LruAndCap();

        Program.Section("Core 数据族 / 照官方钉住的两条反直觉");
        OfficialSurprises();

        Program.Section("Core 数据族 / 码面哨兵");
        SourceShapeGuards();
    }

    // ── 1. AsyncValue<T> ──────────────────────────────────────────

    private static void AsyncValueStates()
    {
        var loading = new AsyncValue<int>.Loading();
        var data = new AsyncValue<int>.Data(7);
        var ex = new InvalidOperationException("boom");
        var error = new AsyncValue<int>.Error(ex);
        var reloading = new AsyncValue<int>.Reloading(3);

        Program.Check("Loading 无载荷：新实例与官方那个 Instance 相等（单例靠 record 相等而不是引用）",
            loading == AsyncValue<int>.Loading.Instance && !ReferenceEquals(loading, AsyncValue<int>.Loading.Instance));
        Program.Check("Data 带值，record 成员相等",
            data == new AsyncValue<int>.Data(7) && data != new AsyncValue<int>.Data(8));
        Program.Check("Error 装的是异常本身（比引用，不比消息）",
            ReferenceEquals(error.Exception, ex) && error == new AsyncValue<int>.Error(ex));
        Program.Check("换一条消息相同的异常就不等（所以别拿 Error 当可比较的状态）",
            error != new AsyncValue<int>.Error(new InvalidOperationException("boom")));
        Program.Check("Reloading 的 Previous 非空可渲染（stale-while-revalidate 的契约）",
            reloading == new AsyncValue<int>.Reloading(3) && reloading.Previous == 3);

        Program.Check("Match：Loading 走 loading 臂", loading.Match(() => "L", v => $"D{v}", e => "E") == "L");
        Program.Check("Match：Data 走 loaded 臂并拿到值", data.Match(() => "L", v => $"D{v}", e => "E") == "D7");
        Program.Check("Match：Error 走 error 臂并拿到那条异常本身",
            error.Match(() => "L", v => "D", e => ReferenceEquals(e, ex) ? "E" : "别的") == "E");
        Program.Check("Match：Reloading 不传 reloading 参数时按官方默认走 loading 臂",
            reloading.Match(() => "L", v => $"D{v}", e => "E") == "L");
        Program.Check("Match：显式传 reloading 才看到旧值（官方那句默认就是这么定的）",
            reloading.Match(() => "L", v => $"D{v}", e => "E", p => $"R{p}") == "R3");

        // 层级闭包：private protected 构造子挡住第三方子类，Match 的穷举才有保证。
        var ctors = typeof(AsyncValue<int>).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        var closedCtor = ctorsSingleOrDefault(ctors, 0);
        var copyCtor = ctorsSingleOrDefault(ctors, 1);
        Program.Check("AsyncValue 的无参构造子是 private protected（第三方派生第五态要调它，调不到）",
            closedCtor is not null && closedCtor.IsFamilyAndAssembly);
        Program.Check("另一个带参构造子是编译器为 record 的 with 生成的拷贝构造子（Family，不是我们加的）",
            copyCtor is not null && copyCtor.IsFamily &&
            copyCtor.GetParameters()[0].ParameterType == typeof(AsyncValue<int>),
            "实际 = " + string.Join(" / ", ctors.Select(c => c.Attributes + "(" + c.GetParameters().Length + ")")));
        Program.Check("四个臂都是 sealed（sealed 子类 + 闭包基类 = 状态集不可扩）",
            typeof(AsyncValue<int>.Loading).IsSealed && typeof(AsyncValue<int>.Data).IsSealed &&
            typeof(AsyncValue<int>.Error).IsSealed && typeof(AsyncValue<int>.Reloading).IsSealed);

        // TItem 那条硬约束在台架注释里写了；这里把它钉成一条断言，防止将来有人改回 int。
        Program.Check("官方口径：无约束 TItem? 不是 Nullable<T>，ItemAt 的返回类型就是 int、空位取到 0 不是 null",
            DefaultOfUnconstrainedIntIsNotNull());
    }

    /// <summary>
    /// 用反射问一次 <c>InfiniteResource&lt;int&gt;.ItemAt</c> 的返回类型是什么、在空资源上返回什么——
    /// 返回类型是 <c>int</c>（不是 <c>int?</c>）、值是 0，就把 remarks 里那条类型系统的事实
    /// 变成了可跑的断言。
    /// </summary>
    private static bool DefaultOfUnconstrainedIntIsNotNull()
    {
        var res = new InfiniteResource<int>(new InfiniteResourceOptions(PageSize: 3));
        res.BindCallbacks(_ => { }, () => { });
        var got = res.ItemAt(0);
        var returnType = typeof(InfiniteResource<int>).GetMethod("ItemAt")!.ReturnType;
        return returnType == typeof(int) && got == 0;
    }

    // ── 2. Callbacks<T> ───────────────────────────────────────────

    private sealed record StepCardCallbacks(Action OnRun, Action<int> OnPromptChanged);

    private sealed record StepCardProps(int Step, bool IsGenerating, Callbacks<StepCardCallbacks> Cb);

    private static void CallbacksAlwaysEqual()
    {
        var a = new Callbacks<StepCardCallbacks>(new StepCardCallbacks(() => { }, _ => { }));
        var b = new Callbacks<StepCardCallbacks>(new StepCardCallbacks(() => { }, _ => { }));

        Program.Check("两个包着不同委托负载的 Callbacks 相等（这就是它存在的全部理由）", a.Equals(b) && a == b);
        Program.Check("Equals(null) 是 false——恒真只对内类型成立，这条边界要钉住", !a.Equals(null));
        Program.Check("Equals 传别的类型也不等（record 生成的 object 重载还在把关）", !a.Equals((object)"x"));
        Program.Check("GetHashCode 恒 0（相等就必须同码，否则进字典会错位）",
            a.GetHashCode() == 0 && b.GetHashCode() == 0 && a.GetHashCode() == b.GetHashCode());
        Program.Check("恒等只作用于比较，不作用于取值：Value 拿到的还是各自那个负载",
            !ReferenceEquals(a.Value, b.Value) && a.Value.OnRun is not null);

        Action handler = () => { };
        Callbacks<Action> implicitCb = handler;
        Program.Check("隐式转换：直接把委托赋给 Callbacks 槽，不用写 new", ReferenceEquals(implicitCb.Value, handler));
        Program.Check("隐式转换包的就是那一个委托实例（不是复制、不是包装）",
            ReferenceEquals(implicitCb.Value, handler) && !ReferenceEquals(implicitCb.Value, () => { }));

        // 真实后果：外层 record 的 memo 比较里回调槽永远相等，数据槽照样驱动重渲染。
        var p1 = new StepCardProps(1, false, new Callbacks<StepCardCallbacks>(new StepCardCallbacks(() => { }, _ => { })));
        var p2 = new StepCardProps(1, false, new Callbacks<StepCardCallbacks>(new StepCardCallbacks(() => { }, _ => { })));
        var p3 = p1 with { Step = 2 };

        Program.Check("数据没变、回调换新生：外层 props 相等 → memo 命中，不重渲染", p1 == p2);
        Program.Check("数据变了：回调槽恒等顶不住，外层 props 不等", p1 != p3);
        Program.Check("换的是 Cb 之外的另一个字段也照样不等（恒等只豁免那一个槽）", p1 != p1 with { IsGenerating = true });
        Program.Check("Callbacks<T> 是 sealed record（不能被派生出一个会不等的版本）", typeof(Callbacks<Action>).IsSealed);

        // 与 Component<TProps> 的接线那条（memo 走 !Equals(old,new)）在库里，
        // Component.cs 引用 XAML 进不了无头面，所以那条放在第 9 节做源码级哨兵。
    }

    // ── 3. Page / LoadState / Options ─────────────────────────────

    private static void PageAndOptions()
    {
        var page = new Page<int, string>([1, 2, 3], "cur");
        var pageNoTotal = new Page<int, string>([1, 2, 3], null);

        Program.Check("Page 的三个位置参数：Items / NextCursor / TotalCount（默认 null）",
            page.Items.Count == 3 && page.NextCursor == "cur" && page.TotalCount is null && pageNoTotal.NextCursor is null);

        var sameList = page.Items;
        Program.Check("反直觉：Page 的比较不比内容——record 对 IReadOnlyList 走引用比较",
            page != new Page<int, string>([1, 2, 3], "cur") && page == new Page<int, string>(sameList, "cur"));
        Program.Check("with 只换游标、内容引用不动（合并分页结果时别指望深比较）",
            (page with { NextCursor = "next" }).Items == sameList);

        Program.Check("LoadState 四态：Loading / Idle / EndOfList 各有单例，Error 带异常",
            LoadState.Loading.Instance == new LoadState.Loading() &&
            LoadState.Idle.Instance == new LoadState.Idle() &&
            LoadState.EndOfList.Instance == new LoadState.EndOfList() &&
            new LoadState.Error(new InvalidOperationException()).Exception is not null);
        Program.Check("三个无载荷态互不相等（模式匹配不会串臂）",
            !Equals((LoadState)LoadState.Loading.Instance, LoadState.Idle.Instance) &&
            !Equals(LoadState.Idle.Instance, LoadState.EndOfList.Instance));

        var cctors = typeof(LoadState).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        var loadStateClosed = ctorsSingleOrDefault(cctors, 0);
        var loadStateCopy = ctorsSingleOrDefault(cctors, 1);
        Program.Check("LoadState 的无参构造子同样 private protected：与 AsyncValue 一个口径",
            loadStateClosed is not null && loadStateClosed.IsFamilyAndAssembly);
        Program.Check("同样带一个编译器生成的拷贝构造子（Family），不是我们加的",
            loadStateCopy is not null && loadStateCopy.IsFamily,
            "实际 = " + string.Join(" / ", cctors.Select(c => c.Attributes + "(" + c.GetParameters().Length + ")")));

        var d = InfiniteResourceOptions.Default;
        Program.Check("默认：一页 50 条、不设 LRU 上限（每页都留着）", d.PageSize == 50 && d.MaxLoadedPages is null);
        Program.Check("默认：StaleTime 当 0、CacheTime 当 5 分钟（Effective* 是兜底不是覆盖）",
            d.EffectiveStaleTime == TimeSpan.Zero && d.EffectiveCacheTime == TimeSpan.FromMinutes(5));
        var given = new InfiniteResourceOptions(StaleTime: TimeSpan.FromSeconds(5), CacheTime: TimeSpan.FromSeconds(9));
        Program.Check("作者写了就用作者那份", given.EffectiveStaleTime == TimeSpan.FromSeconds(5) && given.EffectiveCacheTime == TimeSpan.FromSeconds(9));
        Program.Check("CacheKeyPrefix 默认 null（这一族自己不管持久化键，hook 才用它）", d.CacheKeyPrefix is null);
        Program.Check("Default 是同一个静态实例", ReferenceEquals(InfiniteResourceOptions.Default, InfiniteResourceOptions.Default));
    }

    // ── 测试台架 ──────────────────────────────────────────────────

    /// <summary>
    /// 代替还没搬过来的 <c>UseInfiniteResource</c>：绑上回调、记录请求、交付页结果。
    /// TItem 用 <c>string</c>（引用类型），理由见类型 remarks：占位要真的是 null。
    /// </summary>
    private sealed class Harness
    {
        public readonly InfiniteResource<string> Res;
        public readonly List<int> Requested = [];
        public int Refreshes;

        public Harness(int pageSize = 3, int? maxPages = null)
        {
            Res = new InfiniteResource<string>(new InfiniteResourceOptions(PageSize: pageSize, MaxLoadedPages: maxPages));
            Res.BindCallbacks(p => Requested.Add(p), () => Refreshes++);
        }

        /// <summary>交付一页：内容是 "页:偏移" 形状的稳定串；cursorForNext 为 null 表示到头。</summary>
        public void Deliver(int pageIndex, int count = 3, string? cursorForNext = "cur", int? total = null)
            => Res.ApplyPageResult(pageIndex, new Page<string, string>(Range(pageIndex, count), cursorForNext, total));

        private static IReadOnlyList<string> Range(int pageIndex, int count)
        {
            var items = new string[count];
            for (int i = 0; i < count; i++) items[i] = Slot(pageIndex, i);
            return items;
        }

        private static string Slot(int pageIndex, int offset) => $"{pageIndex}:{offset}";

        public string RequestedText() => string.Join(",", Requested);
    }

    // ── 4. 拉取模型 ───────────────────────────────────────────────

    private static void PullModel()
    {
        var h = new Harness();
        Program.Check("初始态就是 Loading（官方字段初值），HasMore 真、Items 空、TotalCount 未知",
            h.Res.LoadState == LoadState.Loading.Instance && h.Res.HasMore &&
            h.Res.Items.Count == 0 && h.Res.TotalCount is null);
        Program.Check("没有 TotalCount 时 EstimatedRemaining 猜一个 PageSize",
            h.Res.EstimatedRemaining == 3, $"实际 = {h.Res.EstimatedRemaining}");

        var got0 = h.Res.ItemAt(0);
        Program.Check("问一个没加载的格子：给 null 占位，同时把那一页挂到后台补（Pull 模型）",
            got0 is null && h.RequestedText() == "0");
        var got1 = h.Res.ItemAt(1);
        var got2 = h.Res.ItemAt(2);
        Program.Check("同一页在途时再问别的格子不重复请求（占位即 dedup）",
            got1 is null && got2 is null && h.RequestedText() == "0");
        Program.Check("在途格子取不出值，但 HasInFlightFetch 知道有人在路上", h.Res.HasInFlightFetch);

        h.Deliver(0);
        Program.Check("交付后 Items 铺到 PageSize 那么长（格子按位置对齐）",
            h.Res.Items.Count == 3 && h.Res.Items[0] == "0:0" && h.Res.Items[2] == "0:2");
        Program.Check("交付后回到 Idle、HasMore 仍真（游标非 null）、在途清掉",
            h.Res.LoadState == LoadState.Idle.Instance && h.Res.HasMore && !h.Res.HasInFlightFetch);

        var h2 = new Harness();
        h2.Res.EnsureRange(0, 8);
        var firstPass = h2.RequestedText();
        h2.Res.EnsureRange(0, 8);
        Program.Check("EnsureRange 一次覆盖几页就请求几页，重复调不再补请求",
            firstPass == "0,1,2" && h2.RequestedText() == "0,1,2", $"实际 = {h2.RequestedText()}");

        var h3 = new Harness();
        h3.Res.EnsureRange(5, 4);
        Program.Check("EnsureRange 的 last 小于 first 直接 return，一条都不请求", h3.Requested.Count == 0);

        var h4 = new Harness();
        h4.Res.EnsureRange(-10, 2);
        Program.Check("EnsureRange 的负下标被夹到 0（不抛）", h4.RequestedText() == "0", $"实际 = {h4.RequestedText()}");

        var h5 = new Harness();
        var neg = h5.Res.ItemAt(-1);
        Program.Check("ItemAt(-1) 给占位且不请求（负数不算「要那一页」）", neg is null && h5.Requested.Count == 0);

        var h6 = new Harness();
        h6.Deliver(0);
        h6.Res.MarkPageInFlight(0);
        Program.Check("MarkPageInFlight 对已加载页是幂等的（官方注释：shouldn't happen unless deps changed）",
            h6.Res.LoadState == LoadState.Idle.Instance && h6.Res.Items[0] == "0:0");

        var h7 = new Harness();
        h7.Res.MarkPageInFlight(1);
        h7.Res.ClearInflightSlot(1);
        h7.Res.EnsureRange(3, 5);
        Program.Check("ClearInflightSlot 撤掉「占了坑但没真开跑」的页，之后 EnsureRange 会重新请求它（官方注释：防深滚卡死）",
            h7.RequestedText() == "1", $"实际 = {h7.RequestedText()}");

        var h8 = new Harness();
        h8.Deliver(0);
        h8.Res.ClearInflightSlot(0);
        Program.Check("ClearInflightSlot 不动已加载的页（Loaded pages are left alone）",
            h8.Res.Items.Count == 3 && h8.Res.Items[0] == "0:0");
    }

    // ── 5. 游标、末尾与 TotalCount ────────────────────────────────

    private static void CursorAndEnd()
    {
        var h = new Harness();
        h.Deliver(0, cursorForNext: null);
        Program.Check("游标为 null 就是列表到头：EndOfList，HasMore 转假",
            h.Res.LoadState == LoadState.EndOfList.Instance && !h.Res.HasMore);
        Program.Check("EndOfList 且没有 TotalCount 时，Items 收到已加载的最远端为止",
            h.Res.Items.Count == 3 && h.Res.EstimatedRemaining == 0, $"Items = {h.Res.Items.Count}");

        var h2 = new Harness();
        h2.Deliver(0, cursorForNext: "cur", total: 10);
        Program.Check("TotalCount 一交上来就透传：Items 立刻按总数铺开（虚拟化的稳定高度靠这句）",
            h2.Res.TotalCount == 10 && h2.Res.Items.Count == 10);
        Program.Check("EstimatedRemaining = TotalCount − 已加载条数",
            h2.Res.EstimatedRemaining == 7, $"实际 = {h2.Res.EstimatedRemaining}");
        var beyond = h2.Res.ItemAt(10);
        Program.Check("问超出已知总数的格子：给占位且不请求（不越界拉页）", beyond is null && h2.Requested.Count == 0);

        h2.Requested.Clear();
        h2.Res.EnsureRange(0, 99);
        Program.Check("EnsureRange 把 lastIndex 夹到 TotalCount−1 再算页界（要 99 也只会请求到页 3）",
            h2.RequestedText() == "1,2,3", $"实际 = {h2.RequestedText()}");

        var h3 = new Harness();
        h3.Res.FetchNext();
        Program.Check("初始态是 Loading，所以 FetchNext 第一次调它什么都不会发（Idle 才动）", h3.Requested.Count == 0);
        h3.Deliver(0, cursorForNext: "c7");
        h3.Res.FetchNext();
        Program.Check("交付进入 Idle 之后，FetchNext 按 NextPageIndex 请求下一页", h3.RequestedText() == "1", $"实际 = {h3.RequestedText()}");
        Program.Check("GetCursor 给的是最近一次交付的游标", h3.Res.GetCursor<string>() == "c7",
            $"实际 = {h3.Res.GetCursor<string>() ?? "null"}");
        Program.Check("GetCursor 类型不对时给 default 而不是抛（游标是装箱存的）", h3.Res.GetCursor<int>() == 0);
        h3.Deliver(1, cursorForNext: null);
        h3.Requested.Clear();
        h3.Res.FetchNext();
        Program.Check("到头之后 FetchNext 变 no-op（HasMore 已经把门关了）", h3.Requested.Count == 0);
        Program.Check("到头之后缓存的游标就是 null（官方注释：FetchNext 用的就是这一份）",
            h3.Res.GetCursor<string>() is null);

        var h4 = new Harness();
        h4.Deliver(0, count: 3, cursorForNext: "cur");
        h4.Deliver(1, count: 2, cursorForNext: null);
        Program.Check("最后一页不满也照样到 EndOfList，Items 按实际条数收边",
            h4.Res.LoadState == LoadState.EndOfList.Instance && h4.Res.Items.Count == 5 && h4.Res.Items[4] == "1:1",
            $"Items = {h4.Res.Items.Count}");
    }

    // ── 6. 错误与重试 ─────────────────────────────────────────────

    private static void FailureAndRetry()
    {
        var boom = new InvalidOperationException("fetch failed");

        var h = new Harness();
        h.Deliver(0);
        h.Res.ApplyPageError(1, boom);
        Program.Check("失败态是 LoadState.Error 并带上那条异常本身",
            h.Res.LoadState is LoadState.Error e && ReferenceEquals(e.Exception, boom));
        Program.Check("ApplyPageError 删的是那一页的槽，不留 in-flight 占位", !h.Res.HasInFlightFetch);

        h.Requested.Clear();
        h.Res.Retry();
        Program.Check("Retry 在 Error 态重新请求那一次失败的页", h.RequestedText() == "1", $"实际 = {h.RequestedText()}");
        h.Requested.Clear();
        h.Res.Retry();
        Program.Check("Retry 不改状态，所以连着按就连续请求同一页（幂等由 hook 负责）", h.RequestedText() == "1");

        h.Deliver(1, cursorForNext: null);
        h.Requested.Clear();
        h.Res.Retry();
        Program.Check("失败页重新交付成功 → 状态归位、erroredPage 复位，Retry 之后变 no-op",
            h.Res.LoadState == LoadState.EndOfList.Instance && h.Requested.Count == 0);

        var h2 = new Harness();
        h2.Deliver(0);
        h2.Res.ApplyPageError(0, boom);
        Program.Check("失败把已加载的那页也撤了：Items 长度还在（在途边界没回退），但内容全取不出",
            h2.Res.Items.Count == 3 && h2.Res.Items.All(x => x is null), $"Items = {h2.Res.Items.Count}");

        var h3 = new Harness();
        h3.Deliver(0);
        h3.Requested.Clear();
        h3.Res.Retry();
        Program.Check("非 Error 态时 Retry 是 no-op（Idle 下不重试、不乱拉页）", h3.Requested.Count == 0);

        var h4 = new Harness();
        h4.Res.Retry();
        Program.Check("一开始就 Retry（还在 Loading）也是 no-op", h4.Requested.Count == 0);
    }

    // ── 7. LRU 与容量 ─────────────────────────────────────────────

    private static void LruAndCap()
    {
        var h = new Harness(maxPages: 1);
        h.Deliver(0);
        h.Deliver(1);
        h.Requested.Clear();
        var got = h.Res.ItemAt(0);
        Program.Check("超过 MaxLoadedPages 就淘汰最久没碰的那页：页 0 出局，问它会重新请求",
            got is null && h.RequestedText() == "0", $"实际 = {h.RequestedText()}");

        var h2 = new Harness(maxPages: 2);
        h2.Deliver(0);
        h2.Deliver(1);
        var kept = h2.Res.ItemAt(0);      // 碰一下页 0 → 页 1 变成最久未用
        h2.Deliver(2);                    // 3 页 > 上限 2 → 淘汰页 1
        h2.Requested.Clear();
        var stillThere = h2.Res.ItemAt(0);
        var gone = h2.Res.ItemAt(3);
        Program.Check("LRU 认最近碰过：命中过的页 0 留下、页 1 出局",
            kept == "0:0" && stillThere == "0:0" && gone is null && h2.RequestedText() == "1",
            $"实际 = {h2.RequestedText()}");

        var h3 = new Harness();
        h3.Deliver(0, cursorForNext: "cur", total: 9);
        h3.Res.ClearAllPages();
        Program.Check("ClearAllPages 复位页表与状态：Items 取不出任何值、状态回 Loading、游标清空",
            h3.Res.Items.All(x => x is null) && h3.Res.LoadState == LoadState.Loading.Instance &&
            h3.Res.GetCursor<string>() is null && !h3.Res.HasInFlightFetch);
        Program.Check("官方口径：ClearAllPages 不清 TotalCount，所以 Items 仍按旧总数铺空位",
            h3.Res.TotalCount == 9 && h3.Res.Items.Count == 9,
            $"TotalCount = {h3.Res.TotalCount?.ToString() ?? "null"}，Items = {h3.Res.Items.Count}");

        var h4 = new Harness();
        h4.Deliver(0, cursorForNext: "cur", total: 9);
        h4.Res.Refresh();
        Program.Check("Refresh 只转拨 hook 给的回调，不动任何状态（真正的清场由 hook 在回调里做）",
            h4.Refreshes == 1 && h4.Res.Items.Count == 9 && h4.Res.LoadState == LoadState.Idle.Instance);
        h4.Res.Refresh();
        Program.Check("Refresh 可以反复调，每次都只转拨一次（自己不缓存、不判重）", h4.Refreshes == 2);
    }

    // ── 8. 照官方钉住的两条反直觉 ─────────────────────────────────

    private static void OfficialSurprises()
    {
        // ① 同一页交付两次：ApplyPageResult 里没有"这页算过了"的判断，_loadedItemCount 再加一遍。
        var h = new Harness();
        h.Deliver(0, count: 3, cursorForNext: "cur", total: 10);
        var firstRemaining = h.Res.EstimatedRemaining;
        h.Deliver(0, count: 3, cursorForNext: "cur", total: 10);
        var secondRemaining = h.Res.EstimatedRemaining;

        Program.Check("官方口径：同一页交付两次，已加载条数重复累加 → EstimatedRemaining 越算越小",
            firstRemaining == 7 && secondRemaining == 4,
            $"第一次剩 {firstRemaining}，第二次剩 {secondRemaining}（真实已加载只有 3 条）");
        Program.Check("这一条我们没改：改了就是把官方语义换成我们的，同一份示例两边结果会不同",
            h.Res.Items.Count == 10 && h.Res.Items[0] == "0:0");

        // ② 容量上限把在途页也数进 _pages.Count，而淘汰循环"只清 LRU 节点、不动未加载的槽"。
        var h2 = new Harness(maxPages: 1);
        h2.Res.MarkPageInFlight(0);
        h2.Res.MarkPageInFlight(1);
        h2.Deliver(0);

        Program.Check("官方口径：MaxLoadedPages=1 时在途页也占名额，于是淘汰掉的反而是刚交付的页 0",
            h2.Res.Items.Count == 6 && h2.Res.Items[0] is null && h2.Res.HasInFlightFetch,
            $"Items = {h2.Res.Items.Count}，第 0 格 = {h2.Res.Items[0] ?? "null"}");
        Program.Check("后果：Items 仍按在途页的最远端铺长（虚拟列表先给空位，而不是缩短总高）",
            h2.Res.Items.Count == 6 && h2.Res.Items[3] is null);
        h2.Requested.Clear();
        var refetch = h2.Res.ItemAt(0);
        Program.Check("把页 0 重新要回来要付一次回源：占位不是缓存命中", refetch is null && h2.RequestedText() == "0");
        Program.Check("淘汰循环没有死循环，靠的是「LRU 链表空了就退出」这条退出条件",
            h2.Res.Items.Count == 6 && h2.RequestedText() == "0");
    }

    // ── 9. 码面哨兵 ───────────────────────────────────────────────

    private static void SourceShapeGuards()
    {
        var root = RepoRoot();
        if (root is null)
        {
            Program.Check("找得到仓库根（下面几条源码级哨兵的前提）", false,
                "从当前目录往上没找到同时含 Reactor.uwp 与 tests 的目录");
            return;
        }

        string Read(params string[] parts) =>
            File.ReadAllText(Path.Combine(root, Path.Combine(parts)));

        var asyncValue = Read("Reactor.uwp", "Core", "AsyncValue.cs");
        var infinite = Read("Reactor.uwp", "Core", "InfiniteResource.cs");
        var callbacks = Read("Reactor.uwp", "Core", "Callbacks.cs");
        var component = Read("Reactor.uwp", "Core", "Component.cs");

        Program.Check("Match 的兜底臂还在（_ => throw new UnreachableException()）——闭包层级靠它兜底",
            asyncValue.Contains("UnreachableException"));
        Program.Check("AsyncValue 四个臂一个不少",
            asyncValue.Contains("record Loading : AsyncValue<T>") && asyncValue.Contains("record Data(T Value)") &&
            asyncValue.Contains("record Error(Exception Exception)") && asyncValue.Contains("record Reloading(T Previous)"));
        Program.Check("InfiniteResource 的 internal 驱动口一个没少（hook 搬来时全靠这几个）",
            infinite.Contains("internal void BindCallbacks") && infinite.Contains("internal void MarkPageInFlight") &&
            infinite.Contains("internal bool ApplyPageResult") && infinite.Contains("internal void ApplyPageError") &&
            infinite.Contains("internal void ClearAllPages") && infinite.Contains("internal void ClearInflightSlot"));
        Program.Check("ItemsView 仍是薄壳：Items 换的是整块引用（原子换），不是原地改数组",
            infinite.Contains("internal sealed class ItemsView<T> : IReadOnlyList<T?>"));
        Program.Check("第 8 节②那两条的来源还在那儿：淘汰只数 _pages.Count，且未加载的槽不从 _pages 删",
            infinite.Contains("while (_pages.Count > cap && _lruOrder.First is { } oldest)") &&
            infinite.Contains("if (_pages.TryGetValue(pageIdx, out var slot) && slot.Items is { } items)"));
        Program.Check("Callbacks 的恒等三件套还在（Equals 恒真 / GetHashCode 恒 0 / 隐式转换）",
            callbacks.Contains("other is not null") && callbacks.Contains("=> 0") &&
            callbacks.Contains("implicit operator Callbacks<T>(T value)"));
        Program.Check("Callbacks 生效的前提还在库里：Component<TProps>.ShouldUpdate 默认就是 !Equals(old,new)",
            component.Contains("protected internal virtual bool ShouldUpdate(TProps? oldProps, TProps? newProps)") &&
            component.Contains("!Equals(oldProps, newProps)"));
        Program.Check("三个文件都带着写明官方路径的移植头——将来逐行核对的前提",
            asyncValue.Contains("文件：src/Reactor/Core/AsyncValue.cs") &&
            infinite.Contains("文件：src/Reactor/Core/InfiniteResource.cs") &&
            callbacks.Contains("文件：src/Reactor/Core/Callbacks.cs"));
    }

    /// <summary>
    /// 按"参数个数"取那个构造子。abstract record 一定有两个：源码里写的那个无参的
    /// （private protected，闭包层级用的就是它），和编译器为 <c>with</c> 生成的拷贝构造子
    /// （protected，签名是同一个 record 类型）。按个数取而不是按下标取，是为了让这个断言
    /// 不把"到底有几个构造子"当成前提——将来编译器多生成一个也只会让那条 Check 失败，
    /// 而不是静默换个对象去检查。
    /// </summary>
    private static ConstructorInfo? ctorsSingleOrDefault(ConstructorInfo[] ctors, int paramCount)
    {
        var matches = ctors.Where(c => c.GetParameters().Length == paramCount).ToList();
        return matches.Count == 1 ? matches[0] : null;
    }

    private static string? RepoRoot()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Reactor.uwp")) &&
                Directory.Exists(Path.Combine(dir.FullName, "tests")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        return null;
    }
}
