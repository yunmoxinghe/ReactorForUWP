// ============================================================
// 移植自 Microsoft UI Reactor（WinUI 3 版）
//   仓库：github.com/microsoft/microsoft-ui-reactor
//   许可：MIT — Copyright (c) Microsoft Corporation.
// 本文件以官方源码为基础，仅按 UWP/WinUI 2 平台与本框架原语差异做最小适配，
// 每处改动都在原地写了注释说明为什么必须改。相对官方的全部差异（`port_diff.sh` 逐行核）：
//   1) 淘汰回调从 `Action<UIElement>` 改成 `Action<CachedPage>`（本框架卸载要"控件+元素"配对，
//      见下面 <param> 的原地注释）；
//   2) 锁根从官方的 `object _lock` 换成 `System.Threading.Lock`（.NET 9 专用锁类型，
//      `lock` 语句用法不变）——与 ReactorDiagnostics 同一取向的性能偏离，不是平台强制。
// ============================================================

using System.Threading;
using System.Linq;
using System;
using System.Collections.Generic;
using Microsoft.UI.Reactor.Core;
using Windows.UI.Xaml;

namespace Microsoft.UI.Reactor.Navigation;

/// <summary>
/// A cached page entry: the mounted control, element snapshot, and access time.
/// </summary>
internal struct CachedPage
{
    public UIElement MountedControl;
    public Element? LastElement;
    public DateTime LastAccessed;
    public NavigationCacheMode CacheMode;
}

/// <summary>
/// LRU page cache for NavigationHost. Stores mounted controls keyed by route
/// (using structural equality) so navigating back restores the exact visual state.
/// </summary>
internal sealed class NavigationCache
{
    private readonly Dictionary<object, CachedPage> _cache = new();
    private readonly Action<CachedPage>? _onEvict;
    private readonly Lock _lock = new();

    public int MaxSize { get; set; }

    /// <param name="maxSize">Maximum number of entries before LRU eviction.</param>
    /// <param name="onEvict">
    /// Called when an entry is evicted so the reconciler can unmount it.
    /// 适配说明（唯一改动）：官方签名是 <c>Action&lt;UIElement&gt;</c>，只给控件；
    /// 本框架的递归卸载需要"控件 + 元素"配对（见 Reconciler.UnmountTree），
    /// 故传整个 <see cref="CachedPage"/>（含 LastElement）。内部类，不影响互迁移面。
    /// </param>
    public NavigationCache(int maxSize, Action<CachedPage>? onEvict = null)
    {
        MaxSize = maxSize;
        _onEvict = onEvict;
    }

    /// <summary>
    /// Tries to retrieve a cached page for the given route.
    /// Updates <see cref="CachedPage.LastAccessed"/> on hit.
    /// </summary>
    public bool TryGet(object route, out CachedPage page)
    {
        lock (_lock)
        {
            if (_cache.TryGetValue(route, out page))
            {
                page.LastAccessed = DateTime.UtcNow;
                _cache[route] = page;
                return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Adds a page to the cache. Evicts the LRU entry if the cache is full.
    /// </summary>
    public void Add(object route, CachedPage page)
    {
        lock (_lock)
        {
            page.LastAccessed = DateTime.UtcNow;
            _cache[route] = page;

            while (_cache.Count > MaxSize)
            {
                if (!EvictLocked())
                    break;
            }
        }
    }

    /// <summary>
    /// Removes the least recently accessed entry that is not <see cref="NavigationCacheMode.Required"/>.
    /// Returns false if all entries are Required and nothing was evicted.
    /// </summary>
    public bool Evict()
    {
        lock (_lock) { return EvictLocked(); }
    }

    private bool EvictLocked()
    {
        object? lruKey = null;
        var lruTime = DateTime.MaxValue;

        foreach (var (key, entry) in _cache)
        {
            if (entry.CacheMode == NavigationCacheMode.Required)
                continue;
            if (entry.LastAccessed < lruTime)
            {
                lruTime = entry.LastAccessed;
                lruKey = key;
            }
        }

        if (lruKey is not null)
        {
            var evicted = _cache[lruKey];
            _cache.Remove(lruKey);
            _onEvict?.Invoke(evicted);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Removes a specific route from the cache without invoking the eviction callback.
    /// Used when a cached page is restored to the grid.
    /// </summary>
    public bool Remove(object route)
    {
        lock (_lock) { return _cache.Remove(route); }
    }

    /// <summary>
    /// Evicts all entries, invoking the eviction callback for each.
    /// </summary>
    public void Clear()
    {
        lock (_lock)
        {
            foreach (var entry in _cache.Values)
                _onEvict?.Invoke(entry);
            _cache.Clear();
        }
    }

    public int Count { get { lock (_lock) { return _cache.Count; } } }
}
