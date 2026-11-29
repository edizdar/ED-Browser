using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using EDBrowser.Models;

namespace EDBrowser.Services;

public sealed record DetectedBrowserSource(string BrowserName, string ProfileName, string FilePath)
{
    public string DisplayName => $"{BrowserName} ({ProfileName})";
}

public static partial class ImportService
{
    [GeneratedRegex(
        @"<H3\b[^>]*>(?<h3name>.*?)</H3>|(?<dlopen><DL\b[^>]*>)|(?<dlclose></DL\s*>)|<A\b[^>]*\bHREF\s*=\s*(?:""(?<href>[^""]*)""|'(?<href2>[^']*)')[^>]*>(?<atitle>.*?)</A>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex BookmarkTokenRegex();

    [GeneratedRegex(@"<[^>]+>", RegexOptions.Singleline)]
    private static partial Regex InnerTagStripRegex();

    /// <summary>
    /// Scans standard Windows user data directories for Chromium-based browsers
    /// (Chrome, Edge, Brave, Opera, Opera GX, Yandex, Vivaldi) and returns available bookmark files.
    /// </summary>
    public static List<DetectedBrowserSource> DetectInstalledBrowserBookmarkSources()
    {
        var results = new List<DetectedBrowserSource>();
        var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roamingApp = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        var profileCandidates = new[] { "Default", "Profile 1", "Profile 2", "Profile 3" };
        var chromiumRoots = new (string Name, string BaseDir, bool HasProfileSubdirs)[]
        {
            ("Google Chrome", Path.Combine(localApp, @"Google\Chrome\User Data"), true),
            ("Microsoft Edge", Path.Combine(localApp, @"Microsoft\Edge\User Data"), true),
            ("Brave Browser", Path.Combine(localApp, @"BraveSoftware\Brave-Browser\User Data"), true),
            ("Vivaldi", Path.Combine(localApp, @"Vivaldi\User Data"), true),
            ("Yandex Browser", Path.Combine(localApp, @"Yandex\YandexBrowser\User Data"), true),
            ("Opera", Path.Combine(roamingApp, @"Opera Software\Opera Stable"), false),
            ("Opera GX", Path.Combine(roamingApp, @"Opera Software\Opera GX Stable"), false)
        };

        foreach (var (name, baseDir, hasProfiles) in chromiumRoots)
        {
            if (!Directory.Exists(baseDir))
                continue;

            if (!hasProfiles)
            {
                var path = Path.Combine(baseDir, "Bookmarks");
                if (File.Exists(path))
                    results.Add(new DetectedBrowserSource(name, "Varsayılan", path));
                continue;
            }

            foreach (var prof in profileCandidates)
            {
                var path = Path.Combine(baseDir, prof, "Bookmarks");
                if (File.Exists(path))
                {
                    var label = prof == "Default" ? "Varsayılan" : prof.Replace("Profile ", "Profil ");
                    results.Add(new DetectedBrowserSource(name, label, path));
                }
            }
        }

        return results;
    }

    public static int ImportFromDetectedBrowser(DetectedBrowserSource source, List<BookmarkItem> targetBookmarks, bool wrapInFolder = true)
    {
        var label = $"{source.BrowserName} ({DateTime.Now:dd.MM.yyyy})";
        return ImportBookmarksFromFile(source.FilePath, targetBookmarks, wrapInFolder: wrapInFolder, folderLabel: label);
    }

    public static int ImportBookmarksFromFile(
        string filePath,
        List<BookmarkItem> targetBookmarks,
        bool wrapInFolder = true,
        string? folderLabel = null)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var content = File.ReadAllText(filePath, Encoding.UTF8);
        return ImportBookmarksFromContent(content, ext == ".json", targetBookmarks, wrapInFolder, folderLabel);
    }

    public static int ImportBookmarksFromContent(
        string content,
        bool isJson,
        List<BookmarkItem> targetBookmarks,
        bool wrapInFolder = true,
        string? folderLabel = null)
    {
        var parsed = isJson || content.TrimStart().StartsWith('{')
            ? ParseJsonBookmarks(content)
            : ParseNetscapeHtmlBookmarks(content);

        int leafCount = CountBookmarks(parsed);
        if (leafCount == 0)
            return 0;

        if (wrapInFolder)
        {
            targetBookmarks.Add(new BookmarkItem
            {
                Type = "folder",
                Name = string.IsNullOrWhiteSpace(folderLabel)
                    ? $"İçe Aktarılanlar ({DateTime.Now:dd.MM.yyyy})"
                    : folderLabel.Trim(),
                Children = parsed
            });
        }
        else
        {
            targetBookmarks.AddRange(parsed);
        }

        return leafCount;
    }

    public static void ExportBookmarksToHtml(List<BookmarkItem> bookmarks, string filePath)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE NETSCAPE-Bookmark-file-1>");
        sb.AppendLine("<!-- This is an automatically generated file.");
        sb.AppendLine("     It will be read and overwritten.");
        sb.AppendLine("     DO NOT EDIT! -->");
        sb.AppendLine("<META HTTP-EQUIV=\"Content-Type\" CONTENT=\"text/html; charset=UTF-8\">");
        sb.AppendLine("<TITLE>ED Browser Yer İmleri</TITLE>");
        sb.AppendLine("<H1>Yer İmleri</H1>");
        sb.AppendLine("<DL><p>");

        void WriteItems(IEnumerable<BookmarkItem> items, int indent)
        {
            var pad = new string(' ', indent * 4);
            foreach (var item in items)
            {
                if (item.IsFolder)
                {
                    sb.AppendLine($"{pad}<DT><H3>{WebUtility.HtmlEncode(item.Name)}</H3>");
                    sb.AppendLine($"{pad}<DL><p>");
                    WriteItems(item.Children, indent + 1);
                    sb.AppendLine($"{pad}</DL><p>");
                }
                else if (!string.IsNullOrWhiteSpace(item.Url))
                {
                    var name = string.IsNullOrWhiteSpace(item.Name) ? item.Url : item.Name;
                    sb.AppendLine($"{pad}<DT><A HREF=\"{WebUtility.HtmlEncode(item.Url)}\">{WebUtility.HtmlEncode(name)}</A>");
                }
            }
        }

        WriteItems(bookmarks, 1);
        sb.AppendLine("</DL><p>");
        File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static int CountBookmarks(IEnumerable<BookmarkItem> items)
    {
        int count = 0;
        foreach (var item in items)
        {
            if (item.IsFolder)
                count += CountBookmarks(item.Children);
            else
                count++;
        }
        return count;
    }

    public static int CountFolders(IEnumerable<BookmarkItem> items)
    {
        int count = 0;
        foreach (var item in items)
        {
            if (item.IsFolder)
                count += 1 + CountFolders(item.Children);
        }
        return count;
    }

    public static List<BookmarkItem> ParseNetscapeHtmlBookmarks(string html)
    {
        var root = new List<BookmarkItem>();
        var current = root;
        var stack = new Stack<List<BookmarkItem>>();
        BookmarkItem? pendingFolder = null;

        foreach (Match m in BookmarkTokenRegex().Matches(html))
        {
            if (m.Groups["h3name"].Success)
            {
                var rawName = InnerTagStripRegex().Replace(m.Groups["h3name"].Value, "");
                var name = WebUtility.HtmlDecode(rawName).Trim();
                pendingFolder = new BookmarkItem
                {
                    Type = "folder",
                    Name = string.IsNullOrWhiteSpace(name) ? "Klasör" : name
                };
            }
            else if (m.Groups["dlopen"].Success)
            {
                if (pendingFolder is not null)
                {
                    current.Add(pendingFolder);
                    stack.Push(current);
                    current = pendingFolder.Children;
                    pendingFolder = null;
                }
                else
                {
                    stack.Push(current);
                }
            }
            else if (m.Groups["dlclose"].Success)
            {
                pendingFolder = null;
                if (stack.Count > 0)
                    current = stack.Pop();
            }
            else
            {
                pendingFolder = null;
                var rawHref = m.Groups["href"].Success ? m.Groups["href"].Value : m.Groups["href2"].Value;
                var url = WebUtility.HtmlDecode(rawHref).Trim();
                if (!IsSupportedUrl(url))
                    continue;

                var rawTitle = InnerTagStripRegex().Replace(m.Groups["atitle"].Value, "");
                var title = WebUtility.HtmlDecode(rawTitle).Trim();
                current.Add(new BookmarkItem
                {
                    Type = "bookmark",
                    Name = string.IsNullOrWhiteSpace(title) ? url : title,
                    Url = url
                });
            }
        }

        PruneEmptySystemRootFolders(root);
        return root;
    }

    public static List<BookmarkItem> ParseJsonBookmarks(string json)
    {
        var result = new List<BookmarkItem>();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        // 1. Chromium / Edge / Brave / Opera Bookmarks JSON format
        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("roots", out var rootsEl) &&
            rootsEl.ValueKind == JsonValueKind.Object)
        {
            var namedRoots = new (string Key, string Label)[]
            {
                ("bookmark_bar", "Yer İmleri Çubuğu"),
                ("other", "Diğer Yer İmleri"),
                ("synced", "Eşitlenen Yer İmleri")
            };

            foreach (var (key, fallbackName) in namedRoots)
            {
                if (rootsEl.TryGetProperty(key, out var section) && section.ValueKind == JsonValueKind.Object)
                {
                    var children = ParseChromiumChildren(section);
                    if (CountBookmarks(children) > 0)
                    {
                        if (key == "bookmark_bar")
                        {
                            result.AddRange(children);
                        }
                        else
                        {
                            var secName = section.TryGetProperty("name", out var nProp) && !string.IsNullOrWhiteSpace(nProp.GetString())
                                ? nProp.GetString()!
                                : fallbackName;
                            result.Add(new BookmarkItem
                            {
                                Type = "folder",
                                Name = secName,
                                Children = children
                            });
                        }
                    }
                }
            }
            return result;
        }

        // 2. Firefox JSON backup format
        WalkFirefoxJson(root, result);
        return result;
    }

    private static List<BookmarkItem> ParseChromiumChildren(JsonElement folderObj)
    {
        var list = new List<BookmarkItem>();
        if (!folderObj.TryGetProperty("children", out var children) || children.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var child in children.EnumerateArray())
        {
            if (child.ValueKind != JsonValueKind.Object) continue;
            var type = child.TryGetProperty("type", out var tProp) ? tProp.GetString() : null;
            var name = child.TryGetProperty("name", out var nProp) ? (nProp.GetString() ?? "") : "";

            if (string.Equals(type, "folder", StringComparison.OrdinalIgnoreCase))
            {
                var sub = ParseChromiumChildren(child);
                if (CountBookmarks(sub) > 0)
                {
                    list.Add(new BookmarkItem
                    {
                        Type = "folder",
                        Name = string.IsNullOrWhiteSpace(name) ? "Klasör" : name,
                        Children = sub
                    });
                }
            }
            else if (string.Equals(type, "url", StringComparison.OrdinalIgnoreCase) &&
                     child.TryGetProperty("url", out var uProp))
            {
                var url = (uProp.GetString() ?? "").Trim();
                if (IsSupportedUrl(url))
                {
                    list.Add(new BookmarkItem
                    {
                        Type = "bookmark",
                        Name = string.IsNullOrWhiteSpace(name) ? url : name,
                        Url = url
                    });
                }
            }
        }
        return list;
    }

    private static void WalkFirefoxJson(JsonElement el, List<BookmarkItem> list)
    {
        if (el.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in el.EnumerateArray())
                WalkFirefoxJson(item, list);
            return;
        }
        if (el.ValueKind != JsonValueKind.Object)
            return;

        var type = el.TryGetProperty("type", out var tProp) ? tProp.GetString() : null;
        if (type == "text/x-moz-place-container" &&
            el.TryGetProperty("children", out var fChildren) &&
            fChildren.ValueKind == JsonValueKind.Array)
        {
            var title = el.TryGetProperty("title", out var fTitle) ? (fTitle.GetString() ?? "") : "";
            var sub = new List<BookmarkItem>();
            foreach (var c in fChildren.EnumerateArray())
                WalkFirefoxJson(c, sub);

            if (CountBookmarks(sub) > 0)
            {
                if (string.IsNullOrWhiteSpace(title))
                {
                    list.AddRange(sub);
                }
                else
                {
                    list.Add(new BookmarkItem
                    {
                        Type = "folder",
                        Name = title,
                        Children = sub
                    });
                }
            }
            return;
        }

        if (type == "bookmark" || (el.TryGetProperty("uri", out _) && type != "text/x-moz-place-container"))
        {
            if (el.TryGetProperty("uri", out var uriProp))
            {
                var uri = (uriProp.GetString() ?? "").Trim();
                if (IsSupportedUrl(uri))
                {
                    var title = el.TryGetProperty("title", out var titleProp) ? (titleProp.GetString() ?? uri) : uri;
                    list.Add(new BookmarkItem
                    {
                        Type = "bookmark",
                        Name = string.IsNullOrWhiteSpace(title) ? uri : title,
                        Url = uri
                    });
                }
            }
            return;
        }

        if (el.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in children.EnumerateArray())
                WalkFirefoxJson(child, list);
        }
    }

    private static void PruneEmptySystemRootFolders(List<BookmarkItem> items)
    {
        items.RemoveAll(it => it.IsFolder && it.Children.Count == 0);
        foreach (var it in items)
        {
            if (it.IsFolder)
                PruneEmptySystemRootFolders(it.Children);
        }
    }

    private static bool IsSupportedUrl(string url) =>
        url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    public static int ImportPasswordsFromCsv(string filePath, PasswordVaultService vault)
    {
        var lines = File.ReadAllLines(filePath);
        int count = 0;

        for (int i = 1; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
                continue;

            var fields = ParseCsvLine(lines[i]);
            if (fields.Count < 4)
                continue;

            // Chrome/Edge CSV columns: name, url, username, password [, note]
            var name = fields[0].Trim();
            var url = fields[1].Trim();
            var user = fields[2].Trim();
            var pass = fields[3];

            var domain = PasswordVaultService.NormalizeDomain(!string.IsNullOrWhiteSpace(url) ? url : name);
            if (string.IsNullOrWhiteSpace(domain) || string.IsNullOrWhiteSpace(user) || string.IsNullOrEmpty(pass))
                continue;

            vault.SaveOrUpdate(null, domain, user, pass, "İçe Aktarılan");
            count++;
        }

        return count;
    }

    private static List<string> ParseCsvLine(string line)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (c == ',' && !inQuotes)
            {
                result.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }
        result.Add(current.ToString());
        return result;
    }
}
