using System.Collections.Generic;

namespace Microsoft.UI.Reactor;

/// <summary>
/// 分页数据记录（官方 reactor.api.txt:4320）。
/// 用于 InfiniteResource 的分页加载，配合 LoadState / AsyncValue 使用。
/// </summary>
public sealed record Page<TItem, TCursor>
{
    public IReadOnlyList<TItem> Items { get; init; } = System.Array.Empty<TItem>();
    public TCursor? NextCursor { get; init; }
    public int? TotalCount { get; init; }

    public Page(IReadOnlyList<TItem> items, TCursor nextCursor, int? totalCount = null)
    {
        Items = items ?? System.Array.Empty<TItem>();
        NextCursor = nextCursor;
        TotalCount = totalCount;
    }
}
