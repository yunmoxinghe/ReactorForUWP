using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Reactor.Controls.Validation;
using Microsoft.UI.Reactor.Data;
using Microsoft.UI.Reactor.Data.Providers;

namespace Reactor.Core.Tests;

/// <summary>
/// <c>Data</c> 分节的回归测试。
/// </summary>
/// <remarks>
/// <para>
/// 这一族是从官方 <c>src/Reactor/Data</c> 原样搬过来的（逐文件比过：去掉注释与 using
/// 之后 13 个文件 0 行实质差异）。所以这里断言的不是"我们想让它怎么工作"，
/// 而是"官方的写法在 .NET 上实际怎么工作"——包括几条反直觉的：
/// </para>
/// <list type="bullet">
/// <item><description>字段名写错不报错，那个筛选条件被<b>静默丢掉</b>（<c>ApplyFilter</c> 里那句 <c>return items</c>）。</description></item>
/// <item><description><c>Between</c> 只给一端时，另一端是 <c>null</c>，而 <c>Compare</c> 对 <c>null</c> 右值返回 0 →
/// 两个条件都成立 → 等于不筛。</description></item>
/// <item><description><c>TotalCount</c> 在排序之前记，所以它是"筛选后的总数"，与排序/分页无关。</description></item>
/// <item><description>失败块照样算"加载完成"（<c>BlockLoaded</c> 会响），而且<b>留在缓存里</b>，
/// 不会每次访问都重试一次源。</description></item>
/// </list>
/// <para>
/// 零改动移植只保证码面一致，不保证两边跑出来的数一致——官方的基线在 WinUI 3 与他们的语料那边，
/// 我们要回答的是"UWP 上搬过来的示例能不能拿到同一页数据"。这几条就是先把官方读出来、再钉住。
/// </para>
/// <para>
/// <c>FieldDescriptor</c> 不在这张表里：它的 <c>Editor</c>/<c>CellRenderer</c> 返回
/// <c>Core.Element</c>，那个类型引用 <c>Windows.UI.Xaml.*</c>，进不了无头工程
/// （见 <c>Reactor.Core.Tests.csproj</c> 里那段注释）。连带 <c>PinPosition</c> 也断不了——
/// 官方就把它声明在 <c>FieldDescriptor.cs</c> 末尾，而 <c>GridAttributes.cs</c> 里的
/// <c>ColumnPinAttribute</c> 又引用它，所以那两个文件一起留在库工程里。
/// 它们这一批只由库工程编译与迁移探针保证"能编"，行为断言等有桩之后补。
/// </para>
/// </remarks>
internal static class DataSectionTests
{
    public static void Run()
    {
        Program.Section("Data 分节 / 键、请求与能力位");

        RowKeyTruthTable();
        RequestDefaults();
        CapabilityBits();

        Program.Section("Data 分节 / 内存源（ListDataSource）");

        FilterOperators();
        UnknownFieldIsNoFilter();
        SearchAcrossStringFields();
        Ordering();
        PagingContract();
        Crud();

        Program.Section("Data 分节 / 可观察源（ObservableListDataSource）");

        ChangeEvents();
        UnsubscriptionPairs();

        Program.Section("Data 分节 / 分页缓存（DataPageCache）");

        CachePullModel();
        CacheEviction();
        CacheFailureAndCancel();
    }

    // ── 测试用的行类型 ────────────────────────────────────────────

    private sealed record Person(string Name, int Age, string? City);

    private static readonly Person[] Rows =
    [
        new("阿毛", 30, "杭州"),
        new("小满", 25, null),
        new("Bob", 35, "Shanghai"),
        new("alice", 25, "Hangzhou"),
    ];

    private static ListDataSource<Person> Source() => new(Rows, p => p.Name);

    private static DataPage<Person> Page(ListDataSource<Person> source, DataRequest? request = null) =>
        source.GetPageAsync(request ?? new DataRequest()).GetAwaiter().GetResult();

    private static int Count(ListDataSource<Person> source, params FilterDescriptor[] filters) =>
        Page(source, new DataRequest { Filters = filters, PageSize = 100 }).Items.Count;

    private static bool Throws<TEx>(Action action) where TEx : Exception
    {
        try
        {
            action();
            return false;
        }
        catch (TEx)
        {
            return true;
        }
        catch
        {
            return false;
        }
    }

    // ── 1. RowKey ─────────────────────────────────────────────────

    private static void RowKeyTruthTable()
    {
        RowKey fromString = "abc";
        RowKey fromInt = 42;
        var guid = Guid.Parse("11111111-2222-3333-4444-555555555555");
        RowKey fromGuid = guid;

        Program.Check("string 隐式转换保留原串", fromString.Value == "abc");
        Program.Check("int 隐式转换取 ToString()", fromInt.Value == "42");
        Program.Check("Guid 隐式转换取 ToString()", fromGuid.Value == guid.ToString());
        Program.Check("ToString() 就是 Value", fromString.ToString() == "abc");
        Program.Check("同值相等（record struct 的成员相等）", new RowKey("abc") == fromString);
        Program.Check("不同值不等", fromInt != fromString);
        Program.Check("GetRowKey 走构造时给的那个函数", Source().GetRowKey(Rows[0]) == new RowKey("阿毛"));
    }

    // ── 2. DataRequest 与枚举位 ───────────────────────────────────

    private static void RequestDefaults()
    {
        var r = new DataRequest();

        Program.Check("默认 PageSize 是 50（官方 DataRequest.cs:9）", r.PageSize == 50);
        Program.Check(
            "其余默认全 null",
            r.ContinuationToken is null && r.Sort is null && r.Filters is null &&
            r.SearchQuery is null && r.Select is null);

        var one = new DataRequest { PageSize = 10 };
        var two = one with { ContinuationToken = "5" };

        Program.Check("with 拷贝不动原件（record 语义，缓存靠这条）", one.ContinuationToken is null && two.PageSize == 10);
        Program.Check("FilterOperator 13 档（官方口径）", Enum.GetValues<FilterOperator>().Length == 13);
        Program.Check("SortDirection 只有升/降两档", Enum.GetValues<SortDirection>().Length == 2);
        Program.Check("BlockStatus 三档（Loading/Loaded/Failed）", Enum.GetValues<BlockStatus>().Length == 3);
        Program.Check("Severity 三档（Info/Warning/Error）", Enum.GetValues<Severity>().Length == 3);
        Program.Check("ValidationMessage 默认 Severity=Error", new ValidationMessage("Name", "不行").Severity == Severity.Error);
    }

    private static void CapabilityBits()
    {
        Program.Check("None = 0", (int)DataSourceCapabilities.None == 0);
        Program.Check("ServerSort = 1", (int)DataSourceCapabilities.ServerSort == 1);
        Program.Check("ServerFilter = 2", (int)DataSourceCapabilities.ServerFilter == 2);
        Program.Check("ServerSearch = 4", (int)DataSourceCapabilities.ServerSearch == 4);
        Program.Check("ServerCount = 8", (int)DataSourceCapabilities.ServerCount == 8);
        Program.Check("ServerSelect = 16", (int)DataSourceCapabilities.ServerSelect == 16);
        Program.Check("Mutate = 32", (int)DataSourceCapabilities.Mutate == 32);
        Program.Check("Refresh = 64", (int)DataSourceCapabilities.Refresh == 64);

        var caps = Source().Capabilities;

        Program.Check(
            "内存源承诺 排序/筛选/搜索/计数/增删改 五项",
            caps.HasFlag(DataSourceCapabilities.ServerSort) &&
            caps.HasFlag(DataSourceCapabilities.ServerFilter) &&
            caps.HasFlag(DataSourceCapabilities.ServerSearch) &&
            caps.HasFlag(DataSourceCapabilities.ServerCount) &&
            caps.HasFlag(DataSourceCapabilities.Mutate));
        Program.Check("内存源不承诺 ServerSelect（投影）", !caps.HasFlag(DataSourceCapabilities.ServerSelect));
        Program.Check("内存源不承诺 Refresh", !caps.HasFlag(DataSourceCapabilities.Refresh));
        // 一次性钉死「声明了哪几位」：Sort(1)|Filter(2)|Search(4)|Count(8)|Mutate(32) = 47。
        // 上面的逐位检查只说「有」，这条把「没有的」也一起钉住——
        // 少写一位或多写一位都只会在这里响，不用回头数。
        Program.Check(
            "内存源的能力位集合恰好是官方那五个（Select/Refresh 不含）",
            (int)caps == (1 | 2 | 4 | 8 | 32),
            $"实际 = {(int)caps}");

        // Server* 前缀是官方的命名，读作「这件事源已经替消费方做过了」，
        // 与真有没有服务器无关——内存源照样给满，因为它自己筛过、排过、数过。
        // 而 Select 这一位不给：官方 ListDataSource 全文没读过 request.Select，
        // 投影这件事内存源根本没实现（下面 PagingContract 里钉住「给了也不投影」）。
        Program.Check(
            "Select 这一位没实现：传了投影字段，回来的还是整个对象",
            Page(Source(), new DataRequest { Select = ["Name"] }).Items[0].Age == 30);
    }

    // ── 3. 过滤算子 ───────────────────────────────────────────────

    private static void FilterOperators()
    {
        var s = Source();

        Program.Check("Equals", Count(s, new FilterDescriptor("Age", FilterOperator.Equals, 25)) == 2);
        Program.Check("NotEquals", Count(s, new FilterDescriptor("Age", FilterOperator.NotEquals, 25)) == 2);
        Program.Check("Contains 大小写不敏感", Count(s, new FilterDescriptor("City", FilterOperator.Contains, "hang")) == 2);
        Program.Check("StartsWith", Count(s, new FilterDescriptor("Name", FilterOperator.StartsWith, "b")) == 1);
        Program.Check("EndsWith", Count(s, new FilterDescriptor("Name", FilterOperator.EndsWith, "e")) == 1);
        Program.Check("GreaterThan", Count(s, new FilterDescriptor("Age", FilterOperator.GreaterThan, 25)) == 2);
        Program.Check("GreaterThanOrEqual", Count(s, new FilterDescriptor("Age", FilterOperator.GreaterThanOrEqual, 25)) == 4);
        Program.Check("LessThan", Count(s, new FilterDescriptor("Age", FilterOperator.LessThan, 30)) == 2);
        Program.Check("LessThanOrEqual", Count(s, new FilterDescriptor("Age", FilterOperator.LessThanOrEqual, 30)) == 3);
        Program.Check("Between 含两端", Count(s, new FilterDescriptor("Age", FilterOperator.Between, 25, 30)) == 3);
        Program.Check("In 集合命中", Count(s, new FilterDescriptor("Age", FilterOperator.In, new[] { 30, 35 })) == 2);
        Program.Check("IsNull 只看该字段", Count(s, new FilterDescriptor("City", FilterOperator.IsNull)) == 1);
        Program.Check("IsNotNull", Count(s, new FilterDescriptor("City", FilterOperator.IsNotNull)) == 3);
        Program.Check(
            "多个筛选是 AND（官方 DataRequest 注释写明 AND-ed together）",
            Count(s,
                new FilterDescriptor("Age", FilterOperator.GreaterThanOrEqual, 25),
                new FilterDescriptor("City", FilterOperator.IsNotNull)) == 3);
        Program.Check("非字符串字段走 ToString()，Contains 也命中名字", Count(s, new FilterDescriptor("Name", FilterOperator.Contains, "bo")) == 1);
    }

    private static void UnknownFieldIsNoFilter()
    {
        var s = Source();

        // 官方 ApplyFilter：属性名找不到就 `return items`——条件被静默丢掉，不抛也不筛空。
        // 搬过来时不能"顺手改成抛异常"，否则同一份示例在两边结果不同。
        Program.Check(
            "字段名写错 → 不过滤，返回全部（官方 ListDataSource 的 return items）",
            Count(s, new FilterDescriptor("不存在", FilterOperator.Equals, 1)) == 4);
        Program.Check(
            "写错的那条不影响其它筛选器",
            Count(s,
                new FilterDescriptor("不存在", FilterOperator.Equals, 1),
                new FilterDescriptor("Age", FilterOperator.Equals, 30)) == 1);
        Program.Check(
            "Between 少给一端 → 右值是 null，Compare 对 null 返回 0，两个条件都成立 = 不筛",
            Count(s, new FilterDescriptor("Age", FilterOperator.Between, 25)) == 4);
        Program.Check("值为 null 的字段比不动（GreaterThan 把它排除）", Count(s,
            new FilterDescriptor("City", FilterOperator.GreaterThan, "A")) == 2);
    }

    // ── 4. 搜索 ───────────────────────────────────────────────────

    private static void SearchAcrossStringFields()
    {
        var s = Source();

        static int Hit(ListDataSource<Person> source, string query) =>
            Page(source, new DataRequest { SearchQuery = query, PageSize = 100 }).Items.Count;

        Program.Check("搜索命中 Name", Hit(s, "阿毛") == 1);
        Program.Check("搜索命中 City", Hit(s, "shang") == 1);
        Program.Check("搜索大小写不敏感", Hit(s, "ALICE") == 1);
        Program.Check("任一字符串字段命中就保留", Hit(s, "ha") == 2);
        Program.Check("空白搜索串等于不搜（IsNullOrWhiteSpace 那道关）", Hit(s, "   ") == 4);
        Program.Check("null 字段不参与 Contains（?.ToString() 短路）", Hit(s, "null") == 0);
    }

    // ── 5. 排序口径 ───────────────────────────────────────────────

    private static void Ordering()
    {
        var s = Source();

        var asc = Page(s, new DataRequest { Sort = [new SortDescriptor("Age")], PageSize = 100 });
        var desc = Page(s, new DataRequest { Sort = [new SortDescriptor("Age", SortDirection.Descending)], PageSize = 100 });

        Program.Check("不写方向就是升序", asc.Items[0].Age == 25 && asc.Items[3].Age == 35);
        Program.Check("降序反过来", desc.Items[0].Age == 35 && desc.Items[3].Age == 25);

        // 多键这一条的坑在键的<b>类型</b>上：ApplySort 用反射取值（prop.GetValue 返回 object），
        // OrderBy/ThenBy 于是拿 Comparer<object>.Default 比，字符串走 String.CompareTo(Object)
        // —— 那是<b>当前区域性</b>的比较，不是 Ordinal。两者对大小写混排的拉丁串次序相反：
        // Ordinal 看码点（大写 B=66 先于小写 a=97），区域性只看忽略大小写的字母表序（a 先于 b）。
        // 这个差别在任何 ICU 区域性下都成立，所以拿它当探针比"中西文混排"稳（后者换区域性会翻）。
        // 实测结论：第二键按区域性走。谁哪天把键改成不装箱、或改成 Ordinal，这两条会红。
        var tie = new ListDataSource<Person>(
            [new Person("alice", 25, null), new Person("Bob", 25, null), new Person("Zoe", 40, null)],
            p => p.Name);

        var second = Page(tie, new DataRequest
        {
            Sort = [new SortDescriptor("Age"), new SortDescriptor("Name", SortDirection.Descending)],
            PageSize = 100,
        });

        Program.Check(
            "这对名字的 Ordinal 序与区域性序相反（否则下一条没有牙齿）",
            (string.Compare("Bob", "alice", StringComparison.Ordinal) > 0) !=
            (string.Compare("Bob", "alice", StringComparison.CurrentCulture) > 0),
            $"Ordinal = {string.Compare("Bob", "alice", StringComparison.Ordinal)}，" +
            $"CurrentCulture = {string.Compare("Bob", "alice", StringComparison.CurrentCulture)}");

        // 第一键 25/25/40 升序 → alice 与 Bob 打平在 25，Zoe 在最后；
        // 第二键降序：区域性下 Bob(>alice) 排前，Ordinal 下 alice 排前。
        Program.Check(
            "同值时用 ThenBy 走第二键，且第二键按当前区域性比（键装箱成 object）",
            second.Items[0].Age == 25 && second.Items[2].Age == 40 && second.Items[0].Name == "Bob",
            "实际顺序：" + string.Join(" / ", second.Items.Select(p => $"{p.Name}({p.Age})")));
        Program.Check("未知字段的排序条件被跳过（不抛），其它键照样生效", Page(s,
            new DataRequest { Sort = [new SortDescriptor("不存在"), new SortDescriptor("Age", SortDirection.Descending)], PageSize = 100 })
            .Items[0].Age == 35);

        var counted = Page(s, new DataRequest
        {
            Filters = [new FilterDescriptor("City", FilterOperator.IsNotNull)],
            Sort = [new SortDescriptor("Age", SortDirection.Descending)],
            PageSize = 1,
        });

        Program.Check("TotalCount 是筛选后的条数，与排序、分页都无关", counted.TotalCount == 3);
        Program.Check("一页只给 PageSize 条，且给的是排好序的", counted.Items.Count == 1 && counted.Items[0].Age == 35);
    }

    // ── 6. 分页契约 ───────────────────────────────────────────────

    private static void PagingContract()
    {
        var s = Source();

        var first = Page(s, new DataRequest { PageSize = 2 });
        var second = Page(s, new DataRequest { PageSize = 2, ContinuationToken = first.ContinuationToken });
        var beyond = Page(s, new DataRequest { PageSize = 2, ContinuationToken = "99" });

        Program.Check("续页令牌就是偏移量的十进制串", first.ContinuationToken == "2");
        Program.Check("第二页接着第一页", second.Items.Count == 2 && second.Items[0].Name == "Bob");
        Program.Check("最后一页令牌为 null", second.ContinuationToken is null);
        Program.Check("TotalCount 每页都给全量计数", first.TotalCount == 4 && second.TotalCount == 4);
        Program.Check("偏移越界给空页而不是抛", beyond.Items.Count == 0 && beyond.TotalCount == 4);
        Program.Check("令牌不是数字时按 0 处理（int.TryParse 失败不报错）",
            Page(s, new DataRequest { PageSize = 4, ContinuationToken = "abc" }).Items.Count == 4);
        Program.Check("PageSize 为 0 给空页", Page(s, new DataRequest { PageSize = 0 }).Items.Count == 0);
    }

    // ── 7. 增删改 ─────────────────────────────────────────────────

    private static void Crud()
    {
        var s = new ListDataSource<Person>(Rows, p => p.Name);

        var back = s.CreateAsync(new Person("carol", 20, "Beijing")).GetAwaiter().GetResult();
        Program.Check("Create 追加", Page(s).TotalCount == 5);
        Program.Check("Create 回传的就是给的那个对象", back.Name == "carol");

        s.UpdateAsync("carol", new Person("carol", 21, "Beijing")).GetAwaiter().GetResult();
        var updated = Page(s, new DataRequest { Filters = [new FilterDescriptor("Name", FilterOperator.Equals, "carol")] });
        Program.Check("Update 按 RowKey 原地替换，条数不变", updated.Items.Count == 1 && updated.Items[0].Age == 21);

        s.DeleteAsync("阿毛").GetAwaiter().GetResult();
        Program.Check("Delete 移除", Page(s).TotalCount == 4);

        Program.Check("Update 不存在的键抛 KeyNotFoundException", Throws<KeyNotFoundException>(
            () => s.UpdateAsync("没这个人", new Person("x", 1, null)).GetAwaiter().GetResult()));
        Program.Check("Delete 不存在的键抛 KeyNotFoundException", Throws<KeyNotFoundException>(
            () => s.DeleteAsync("没这个人").GetAwaiter().GetResult()));

        var s2 = new ListDataSource<Person>(Rows, p => p.Name);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Program.Check("已取消的令牌 → 取页立刻抛 OperationCanceledException", Throws<OperationCanceledException>(
            () => s2.GetPageAsync(new DataRequest(), cts.Token).GetAwaiter().GetResult()));
    }

    // ── 8. 可观察源 ───────────────────────────────────────────────

    private sealed class Counter : INotifyPropertyChanged
    {
        private int _age;

        public event PropertyChangedEventHandler? PropertyChanged;

        public int Age
        {
            get => _age;
            set { _age = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Age))); }
        }
    }

    private static void ChangeEvents()
    {
        var col = new ObservableCollection<Person>(Rows);
        var source = new ObservableListDataSource<Person>(col, p => p.Name);
        var hits = 0;

        source.DataChanged += (_, _) => hits++;

        col.Add(new Person("deng", 28, "Chengdu"));
        Program.Check("集合新增 → DataChanged 响一次", hits == 1);

        col.RemoveAt(0);
        Program.Check("集合移除 → 再响一次", hits == 2);

        col.Clear();
        Program.Check("Clear（Reset）也算一次变更", hits == 3);

        // 数据源内部那份 List 跟着集合走（这是它敢把集合当权威的前提）。
        col.Add(new Person("z1", 1, "A"));
        col.Add(new Person("z2", 2, "B"));
        var pages = Page(new ListDataSource<Person>(col, p => p.Name)).Items.Select(p => p.Name).ToArray();
        Program.Check("源里看到的是集合的当前状态", pages.SequenceEqual(["z1", "z2"]));

        var counter = new Counter();
        var mcol = new ObservableCollection<Counter> { counter };
        var msource = new ObservableListDataSource<Counter>(mcol, _ => "k");
        var mhits = 0;
        msource.DataChanged += (_, _) => mhits++;
        counter.Age = 1;
        Program.Check("项内 INPC 变更 → DataChanged 也响（源不看值，只知道「有人说过」）", mhits == 1);
        msource.Dispose();
    }

    private static void UnsubscriptionPairs()
    {
        var gone = new Counter();
        var keep = new Counter();
        var col = new ObservableCollection<Counter> { gone, keep };
        var source = new ObservableListDataSource<Counter>(col, _ => "k");
        var hits = 0;

        source.DataChanged += (_, _) => hits++;

        col.Remove(gone);
        hits = 0;
        gone.Age = 7;
        Program.Check("被移除的项之后自己变更不再惊动源（-= 真的发生了）", hits == 0);

        keep.Age = 7;
        Program.Check("留在集合里的项照旧响", hits == 1);

        source.Dispose();
        source.Dispose();
        hits = 0;
        col.Add(new Counter());
        keep.Age = 9;
        Program.Check("Dispose 幂等，且之后集合与项的变更都不再响（CollectionChanged 也解了）", hits == 0);
    }

    // ── 9. 分页缓存 ───────────────────────────────────────────────

    /// <summary>能数清"被取了几次、每次的令牌是什么"的假源，可选让它直接失败。</summary>
    private sealed class CountingSource : IDataSource<Person>
    {
        private readonly List<DataRequest> _requests = new();
        private readonly bool _fails;

        public CountingSource(int total = 10, bool fails = false)
        {
            Total = total;
            _fails = fails;
        }

        public int Total { get; }

        public int Fetches { get; private set; }

        public IReadOnlyList<DataRequest> Requests => _requests;

        public DataSourceCapabilities Capabilities => DataSourceCapabilities.ServerCount;

        public RowKey GetRowKey(Person item) => item.Name;

        public Task<DataPage<Person>> GetPageAsync(DataRequest request, CancellationToken cancellationToken = default)
        {
            Fetches++;
            _requests.Add(request);

            if (_fails)
                return Task.FromException<DataPage<Person>>(new InvalidOperationException("源炸了"));

            var offset = int.TryParse(request.ContinuationToken, out var o) ? o : 0;
            var count = Math.Min(request.PageSize, Math.Max(0, Total - offset));
            var items = Enumerable.Range(offset, count)
                .Select(i => new Person($"p{i}", i, "C"))
                .ToList();
            var next = offset + items.Count;

            return Task.FromResult(new DataPage<Person>(
                items,
                next < Total ? next.ToString() : null,
                Total));
        }
    }

    private static bool WaitUntil(Func<bool> condition, int milliseconds = 2000)
    {
        var deadline = Environment.TickCount64 + milliseconds;

        while (Environment.TickCount64 < deadline)
        {
            if (condition())
            {
                return true;
            }

            Thread.Sleep(5);
        }

        return condition();
    }

    private static void CachePullModel()
    {
        var src = new CountingSource();
        var cache = new DataPageCache<Person>(src, blockSize: 2, maxBlocks: 10);

        Program.Check("BlockSize / MaxBlocks 把构造参数透出来", cache.BlockSize == 2 && cache.MaxBlocks == 10);
        Program.Check("没取过就没有任何块", cache.CachedBlockCount == 0 && cache.TotalCount is null);

        var b0 = cache.GetBlockAsync(0).GetAwaiter().GetResult();
        Program.Check("取块 → Loaded 且给满 blockSize", b0.Status == BlockStatus.Loaded && b0.Items.Count == 2);
        Program.Check("第一块的令牌是 0，PageSize 被换成 blockSize",
            src.Requests[0].ContinuationToken == "0" && src.Requests[0].PageSize == 2);

        var b2 = cache.GetBlockAsync(2).GetAwaiter().GetResult();
        Program.Check("块 2 的令牌按 blockIndex*blockSize 生成（官方 FetchBlockAsync）",
            src.Requests[1].ContinuationToken == "4" && b2.Status == BlockStatus.Loaded);

        cache.GetBlockAsync(0).GetAwaiter().GetResult();
        Program.Check("已缓存的块不再回源", src.Fetches == 2);
        Program.Check("TotalCount 从源的响应里带上来", cache.TotalCount == 10);
        Program.Check("CurrentState 是那份没被改写过的请求（PageSize 还是 50）", cache.CurrentState.PageSize == 50);

        Program.Check("IsLoaded 按行号问，跨块算 blockIndex", cache.IsLoaded(0) && cache.IsLoaded(4) && !cache.IsLoaded(9));
        Program.Check("PeekItem 命中已加载块", cache.PeekItem(1)?.Name == "p1");
        Program.Check("GetBlockStatus 对已加载块报 Loaded", cache.GetBlockStatus(0) == BlockStatus.Loaded);

        var fetchesBefore = src.Fetches;
        Program.Check("PeekItem 未加载 → default 且不回源（渲染期敢调它就是因为这句）",
            cache.PeekItem(9) is null && src.Fetches == fetchesBefore);

        Program.Check("GetItem 未加载先给 default", cache.GetItem(9) is null);
        Program.Check("GetItem 把缺的块挂到后台补上（Pull 模型）", WaitUntil(() => cache.PeekItem(9) is not null));

        var placeholder = cache.GetBlock(6);
        Program.Check("GetBlock 未命中给 Loading 占位块，不等你",
            placeholder.Status == BlockStatus.Loading && placeholder.Items.Count == 0 && placeholder.BlockIndex == 6);

        var loaded = new List<int>();
        cache.BlockLoaded += index => loaded.Add(index);
        cache.RequestBlock(40);
        Program.Check("RequestBlock 完成后响 BlockLoaded 并带上块号", WaitUntil(() => loaded.Contains(40)));

        var fetchesNow = src.Fetches;
        cache.RequestBlock(40);
        Program.Check("同一块已在缓存里 → RequestBlock 不再回源", src.Fetches == fetchesNow);

        cache.SetState(new DataRequest { PageSize = 3, SearchQuery = "x" });
        Program.Check("SetState 清空缓存与计数（换筛选=换世界）", cache.CachedBlockCount == 0 && cache.TotalCount is null);
        Program.Check("SetState 之后 CurrentState 就是新那份", cache.CurrentState.SearchQuery == "x" && cache.CurrentState.PageSize == 3);

        cache.GetBlockAsync(0).GetAwaiter().GetResult();
        cache.Invalidate();
        Program.Check("Invalidate 同样清空", cache.CachedBlockCount == 0 && cache.TotalCount is null);

        var beforeInvalidate = src.Fetches;
        Program.Check("清空之后同块再取一定回源",
            cache.GetBlockAsync(0).GetAwaiter().GetResult().Status == BlockStatus.Loaded && src.Fetches == beforeInvalidate + 1);
    }

    private static void CacheEviction()
    {
        var src = new CountingSource(total: 100);
        var cache = new DataPageCache<Person>(src, blockSize: 2, maxBlocks: 2);

        cache.GetBlockAsync(0).GetAwaiter().GetResult();
        cache.GetBlockAsync(1).GetAwaiter().GetResult();
        Program.Check("没到上限就都留着", cache.CachedBlockCount == 2);

        cache.GetBlockAsync(2).GetAwaiter().GetResult();
        Program.Check("到上限先淘汰再存，缓存条数不超过 maxBlocks", cache.CachedBlockCount == 2);
        Program.Check("淘汰的是最久没碰的那块（块 0 出局）",
            cache.GetBlockStatus(0) == BlockStatus.Loading && cache.IsLoaded(4));

        cache.GetBlockAsync(1).GetAwaiter().GetResult();
        cache.GetBlockAsync(3).GetAwaiter().GetResult();
        Program.Check("命中过的块回到 LRU 尾部：块 1 留下、块 2 出局",
            cache.GetBlockStatus(1) == BlockStatus.Loaded && cache.GetBlockStatus(2) == BlockStatus.Loading);
        var again = cache.GetBlockAsync(2).GetAwaiter().GetResult();
        Program.Check("被淘汰的块再取会重新回源",
            src.Fetches == 5 && again.Items.Count == 2,
            $"Fetches = {src.Fetches}，块内条数 = {again.Items.Count}");
    }

    private static void CacheFailureAndCancel()
    {
        var boom = new CountingSource(fails: true);
        var cache = new DataPageCache<Person>(boom, blockSize: 2, maxBlocks: 4);
        var fired = new List<int>();

        cache.BlockLoaded += index => fired.Add(index);

        var block = cache.GetBlockAsync(0).GetAwaiter().GetResult();
        Program.Check("源抛异常 → 块记为 Failed，不把异常扔给调用方", block.Status == BlockStatus.Failed);
        Program.Check("Failed 块带上异常消息", block.Error == "源炸了");
        Program.Check("失败也算一次加载完成（BlockLoaded 照样响）", fired.Count == 1 && fired[0] == 0);

        var fetches = boom.Fetches;
        Program.Check(
            "Failed 块留在缓存里：再取不重试（官方只在 OperationCanceledException 上不落块）",
            cache.GetBlockAsync(0).GetAwaiter().GetResult().Status == BlockStatus.Failed && boom.Fetches == fetches);
        Program.Check("Failed 块里的行取不出来（Items 是空的）", cache.PeekItem(0) is null && !cache.IsLoaded(0));

        var slow = new CancellingSource();
        var cache2 = new DataPageCache<Person>(slow);
        using var cts = new CancellationTokenSource();

        var pending = cache2.GetBlockAsync(0, cts.Token);
        cts.Cancel();

        Program.Check("取消是往上抛的（不吞成 Failed 块）", Throws<OperationCanceledException>(
            () => pending.GetAwaiter().GetResult()));
        Program.Check("取消之后 in-flight 记号清掉了：同一块还能重取",
            cache2.GetBlockAsync(0).GetAwaiter().GetResult().Status == BlockStatus.Loaded);
    }

    /// <summary>第一枪挂到取消为止，第二枪正常返回——专门验"取消后能不能重来"。</summary>
    private sealed class CancellingSource : IDataSource<Person>
    {
        private int _calls;

        public DataSourceCapabilities Capabilities => DataSourceCapabilities.None;

        public RowKey GetRowKey(Person item) => item.Name;

        public async Task<DataPage<Person>> GetPageAsync(DataRequest request, CancellationToken cancellationToken = default)
        {
            _calls++;

            if (_calls == 1)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                throw new InvalidOperationException("不该走到这儿");
            }

            return new DataPage<Person>(Rows.Take(request.PageSize).ToList(), null, Rows.Length);
        }
    }
}
