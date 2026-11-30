using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace EDBrowser.Services;

/// <summary>
/// Lightweight, zero-telemetry on-demand page &amp; selection translation service.
/// Supports batching DOM text nodes cleanly with automatic single-item fallback
/// and multi-endpoint resilience (Google Translate gtx + MyMemory).
/// </summary>
public static class TranslationService
{
    public const string BatchSeparator = "\n[[EDTR_9F42]]\n";

    public static readonly (string Code, string Name)[] SupportedLanguages =
    {
        ("tr", "Türkçe"),
        ("en", "İngilizce"),
        ("de", "Almanca"),
        ("fr", "Fransızca"),
        ("es", "İspanyolca"),
        ("ru", "Rusça"),
        ("ar", "Arapça"),
        ("it", "İtalyanca"),
        ("ja", "Japonca")
    };

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/134.0.0.0 Safari/537.36");
        c.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return c;
    }

    public static string GetLanguageDisplayName(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return "Türkçe";
        var found = SupportedLanguages.FirstOrDefault(x => x.Code.Equals(code.Trim(), StringComparison.OrdinalIgnoreCase));
        return string.IsNullOrEmpty(found.Name) ? code.ToUpperInvariant() : found.Name;
    }

    public static async Task<(bool Ok, string Translated, string DetectedSourceLang, string Error)> TranslateTextAsync(
        string text,
        string targetLang = "tr",
        string sourceLang = "auto",
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text))
            return (true, text ?? string.Empty, sourceLang, string.Empty);

        try
        {
            var url = $"https://translate.googleapis.com/translate_a/single?client=gtx&sl={Uri.EscapeDataString(sourceLang)}&tl={Uri.EscapeDataString(targetLang)}&dt=t&q={Uri.EscapeDataString(text)}";
            using var resp = await Http.GetAsync(url, ct);
            if (resp.IsSuccessStatusCode)
            {
                var body = await resp.Content.ReadAsStringAsync(ct);
                var parsed = ParseGoogleTranslateResponse(body);
                if (parsed.Ok)
                    return (true, parsed.Translated, parsed.DetectedSourceLang, string.Empty);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            // Fall through to MyMemory fallback
        }
        catch
        {
            // Fall through to MyMemory fallback
        }

        // Secondary fallback: MyMemory free public API (requires explicit source guess if auto)
        try
        {
            var sl = sourceLang.Equals("auto", StringComparison.OrdinalIgnoreCase)
                ? (targetLang.Equals("en", StringComparison.OrdinalIgnoreCase) ? "tr" : "en")
                : sourceLang;
            if (!sl.Equals(targetLang, StringComparison.OrdinalIgnoreCase))
            {
                var mmUrl = $"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(text)}&langpair={Uri.EscapeDataString(sl)}|{Uri.EscapeDataString(targetLang)}";
                using var mmResp = await Http.GetAsync(mmUrl, ct);
                if (mmResp.IsSuccessStatusCode)
                {
                    var mmJson = await mmResp.Content.ReadAsStringAsync(ct);
                    using var doc = JsonDocument.Parse(mmJson);
                    if (doc.RootElement.TryGetProperty("responseData", out var rd) &&
                        rd.TryGetProperty("translatedText", out var tt))
                    {
                        var tr = tt.GetString() ?? string.Empty;
                        if (!string.IsNullOrWhiteSpace(tr))
                            return (true, tr, sl, string.Empty);
                    }
                }
            }
        }
        catch { }

        return (false, text, sourceLang, "Çeviri servisine ulaşılamadı. İnternet veya VPN bağlantınızı kontrol edin.");
    }

    public static async Task<Dictionary<string, string>> TranslateBatchAsync(
        IReadOnlyList<string> uniqueTexts,
        string targetLang = "tr",
        CancellationToken ct = default)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (uniqueTexts.Count == 0)
            return map;

        // Pack clean chunks <= 1350 chars so GET URLs remain compact and reliable
        var batches = new List<List<string>>();
        var cur = new List<string>();
        int curLen = 0;

        foreach (var raw in uniqueTexts)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var item = raw.Trim();
            int addLen = item.Length + BatchSeparator.Length;
            if (cur.Count > 0 && (curLen + addLen > 1350 || cur.Count >= 22))
            {
                batches.Add(cur);
                cur = new List<string>();
                curLen = 0;
            }
            cur.Add(item);
            curLen += addLen;
        }
        if (cur.Count > 0)
            batches.Add(cur);

        using var sem = new SemaphoreSlim(4, 4);
        var tasks = batches.Select(async batch =>
        {
            await sem.WaitAsync(ct);
            try
            {
                if (batch.Count == 1)
                {
                    var single = await TranslateTextAsync(batch[0], targetLang, "auto", ct);
                    if (single.Ok)
                        lock (map) map[batch[0]] = single.Translated;
                    return;
                }

                var joined = string.Join(BatchSeparator, batch);
                var res = await TranslateTextAsync(joined, targetLang, "auto", ct);
                if (res.Ok)
                {
                    var parts = SplitTranslatedBatch(res.Translated, batch.Count);
                    if (parts is not null)
                    {
                        lock (map)
                        {
                            for (int i = 0; i < batch.Count; i++)
                                map[batch[i]] = parts[i];
                        }
                        return;
                    }
                }

                // Fallback: translate items individually if separator got mangled by translator
                foreach (var it in batch)
                {
                    if (ct.IsCancellationRequested) break;
                    var single = await TranslateTextAsync(it, targetLang, "auto", ct);
                    if (single.Ok)
                        lock (map) map[it] = single.Translated;
                }
            }
            finally
            {
                sem.Release();
            }
        });

        await Task.WhenAll(tasks);
        return map;
    }

    public static (bool Ok, string Translated, string DetectedSourceLang) ParseGoogleTranslateResponse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return (false, string.Empty, "auto");

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0)
                return (false, string.Empty, "auto");

            var segments = root[0];
            if (segments.ValueKind != JsonValueKind.Array)
                return (false, string.Empty, "auto");

            var sb = new StringBuilder();
            foreach (var seg in segments.EnumerateArray())
            {
                if (seg.ValueKind == JsonValueKind.Array && seg.GetArrayLength() > 0 && seg[0].ValueKind == JsonValueKind.String)
                    sb.Append(seg[0].GetString());
            }

            var detected = root.GetArrayLength() > 2 && root[2].ValueKind == JsonValueKind.String
                ? (root[2].GetString() ?? "auto")
                : "auto";

            var translated = sb.ToString();
            return (!string.IsNullOrEmpty(translated), translated, detected);
        }
        catch
        {
            return (false, string.Empty, "auto");
        }
    }

    public static string[]? SplitTranslatedBatch(string joined, int expectedCount)
    {
        if (string.IsNullOrEmpty(joined) || expectedCount <= 0)
            return null;

        var parts = System.Text.RegularExpressions.Regex.Split(
            joined,
            @"\s*\[\[\s*EDTR_9F42\s*\]\]\s*",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        return parts.Length == expectedCount
            ? parts.Select(p => p.Trim()).ToArray()
            : null;
    }
}
