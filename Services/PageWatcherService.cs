using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EDBrowser.Services;

public sealed class WatchedPageItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public int IntervalMinutes { get; set; } = 15;
    public bool Enabled { get; set; } = true;
    public string LastHash { get; set; } = string.Empty;
    public string LastSnippet { get; set; } = string.Empty;
    public DateTime LastCheckedUtc { get; set; } = DateTime.MinValue;
    public DateTime LastChangedUtc { get; set; } = DateTime.MinValue;
    public bool HasUnreadChange { get; set; }
}

/// <summary>
/// Lightweight, zero-telemetry page content change watcher (price / announcement / release monitor).
/// Strips scripts/styles/tags, normalizes visible text, and compares SHA-256 hashes.
/// </summary>
public sealed partial class PageWatcherService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private readonly string _storePath;
    private readonly List<WatchedPageItem> _items;
    private readonly object _lock = new();

    [GeneratedRegex(@"<(script|style|noscript|svg)[^>]*>[\s\S]*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex NoiseBlocksRegex();

    [GeneratedRegex(@"<[^>]+>", RegexOptions.Compiled)]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"\s+", RegexOptions.Compiled)]
    private static partial Regex MultiSpaceRegex();

    public PageWatcherService(StorageService storage)
    {
        _storePath = Path.Combine(storage.DataDirectory, "watched_pages.json");
        _items = LoadInternal();
    }

    public List<WatchedPageItem> GetSnapshot()
    {
        lock (_lock)
            return _items.ToList();
    }

    public WatchedPageItem AddOrUpdate(string title, string url, int intervalMinutes = 15)
    {
        lock (_lock)
        {
            var existing = _items.FirstOrDefault(x => x.Url.Equals(url, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                existing.Title = string.IsNullOrWhiteSpace(title) ? existing.Title : title.Trim();
                existing.IntervalMinutes = Math.Clamp(intervalMinutes, 5, 1440);
                existing.Enabled = true;
                SaveInternal();
                return existing;
            }

            var item = new WatchedPageItem
            {
                Title = string.IsNullOrWhiteSpace(title) ? url : title.Trim(),
                Url = url.Trim(),
                IntervalMinutes = Math.Clamp(intervalMinutes, 5, 1440),
                Enabled = true
            };
            _items.Insert(0, item);
            SaveInternal();
            return item;
        }
    }

    public void Remove(string id)
    {
        lock (_lock)
        {
            _items.RemoveAll(x => x.Id == id);
            SaveInternal();
        }
    }

    public void MarkRead(string id)
    {
        lock (_lock)
        {
            var it = _items.FirstOrDefault(x => x.Id == id);
            if (it is not null)
            {
                it.HasUnreadChange = false;
                SaveInternal();
            }
        }
    }

    public static (string Hash, string Snippet) ExtractNormalizedSignature(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return (string.Empty, string.Empty);

        var cleaned = NoiseBlocksRegex().Replace(html, " ");
        cleaned = HtmlTagRegex().Replace(cleaned, " ");
        cleaned = System.Net.WebUtility.HtmlDecode(cleaned);
        cleaned = MultiSpaceRegex().Replace(cleaned, " ").Trim();
        if (cleaned.Length > 20000)
            cleaned = cleaned[..20000];

        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(cleaned));
        var hash = Convert.ToHexString(hashBytes);
        var snippet = cleaned.Length > 140 ? cleaned[..140] + "…" : cleaned;
        return (hash, snippet);
    }

    public async Task<bool> CheckItemAsync(WatchedPageItem item, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(item.Url)) return false;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) EDBrowser/5.1");
            var html = await http.GetStringAsync(item.Url, ct).ConfigureAwait(false);
            var (hash, snippet) = ExtractNormalizedSignature(html);
            if (string.IsNullOrEmpty(hash)) return false;

            bool changed = false;
            lock (_lock)
            {
                var target = _items.FirstOrDefault(x => x.Id == item.Id);
                if (target is null) return false;

                if (!string.IsNullOrEmpty(target.LastHash) &&
                    !target.LastHash.Equals(hash, StringComparison.Ordinal))
                {
                    target.HasUnreadChange = true;
                    target.LastChangedUtc = DateTime.UtcNow;
                    changed = true;
                }
                target.LastHash = hash;
                target.LastSnippet = snippet;
                target.LastCheckedUtc = DateTime.UtcNow;
                SaveInternal();
            }
            return changed;
        }
        catch
        {
            return false;
        }
    }

    public async Task<List<WatchedPageItem>> CheckDueItemsAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        List<WatchedPageItem> due;
        lock (_lock)
        {
            due = _items.Where(x =>
                x.Enabled &&
                (x.LastCheckedUtc == DateTime.MinValue || (now - x.LastCheckedUtc).TotalMinutes >= x.IntervalMinutes))
                .Take(4)
                .ToList();
        }

        var changedList = new List<WatchedPageItem>();
        foreach (var item in due)
        {
            if (ct.IsCancellationRequested) break;
            if (await CheckItemAsync(item, ct).ConfigureAwait(false))
                changedList.Add(item);
        }
        return changedList;
    }

    private List<WatchedPageItem> LoadInternal()
    {
        try
        {
            if (File.Exists(_storePath))
            {
                var json = File.ReadAllText(_storePath);
                return JsonSerializer.Deserialize<List<WatchedPageItem>>(json) ?? new();
            }
        }
        catch { }
        return new();
    }

    private void SaveInternal()
    {
        try
        {
            var tmp = _storePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_items, JsonOpts));
            File.Move(tmp, _storePath, overwrite: true);
        }
        catch { }
    }
}
