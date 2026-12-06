using System.Text.Json;
using System.Text.Json.Nodes;
using EDBrowser.Models;
using Microsoft.Web.WebView2.Core;

namespace EDBrowser.Services;

public sealed class BrowserContext
{
    public StorageService Storage { get; }
    public ProfileManagerService Profiles { get; }
    public FaviconService Favicons { get; }
    public BrowserSettings Settings { get; set; }
    public PasswordVaultService Vault { get; }
    public AdBlockerService AdBlocker { get; }
    public ExtensionService Extensions { get; }
    public LocalVpnRouterService VpnRouter { get; }
    public PageWatcherService PageWatcher { get; }
    public LocalLanCastServer LanCastServer { get; } = new();
    public List<BookmarkItem> Bookmarks { get; set; }
    public List<HistoryEntry> History { get; set; }
    public List<DownloadRecord> Downloads { get; set; }
    public List<QuickShortcut> Shortcuts { get; set; }
    public List<FreeVpnServer> CachedFreeVpnServers { get; set; } = new();
    public DateTime CachedFreeVpnServersUtc { get; set; } = DateTime.MinValue;

    private CoreWebView2Environment? _sharedEnv;
    private readonly SemaphoreSlim _envLock = new(1, 1);

    public BrowserContext(string? profileId = null)
    {
        Storage = new StorageService(profileId);
        Profiles = new ProfileManagerService(Storage);
        Favicons = new FaviconService(Storage);
        Settings = Storage.LoadSettings();
        Vault = new PasswordVaultService(Storage);
        AdBlocker = new AdBlockerService(Storage);
        Extensions = new ExtensionService(Storage);
        VpnRouter = new LocalVpnRouterService();
        if (Settings.VpnEnabled)
        {
            VpnRouter.Start();
            VpnRouter.ApplySettings(Settings);
        }
        PageWatcher = new PageWatcherService(Storage);
        Bookmarks = Storage.LoadBookmarks();
        History = Storage.LoadHistory();
        Downloads = Storage.LoadDownloads();
        Shortcuts = Storage.LoadShortcuts();
        CleanupStaleSessionFolders();
    }

    private void CleanupStaleSessionFolders()
    {
        try
        {
            foreach (var dir in Directory.GetDirectories(Storage.DataDirectory, "WebView2_*"))
            {
                var name = Path.GetFileName(dir);
                var digits = new string(name.SkipWhile(c => !char.IsDigit(c)).ToArray());
                if (int.TryParse(digits, out int pid))
                {
                    if (pid == Environment.ProcessId) continue;
                    bool alive = false;
                    try { using var p = System.Diagnostics.Process.GetProcessById(pid); alive = !p.HasExited; } catch { }
                    if (!alive)
                    {
                        try { Directory.Delete(dir, recursive: true); } catch { }
                    }
                }
            }
        }
        catch { }
    }

    private static readonly SemaphoreSlim _runtimeInstallLock = new(1, 1);
    public const string WebView2BootstrapperUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";

    public static string? FindInstalledWebView2Folder()
    {
        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "EdgeWebView", "Application"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft", "EdgeWebView", "Application"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "EdgeWebView", "Application"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "EdgeCore"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft", "EdgeCore")
        };
        foreach (var root in candidates)
        {
            try
            {
                if (!Directory.Exists(root)) continue;
                var verDir = Directory.GetDirectories(root)
                    .Where(d => File.Exists(Path.Combine(d, "msedgewebview2.exe")))
                    .OrderByDescending(d => Version.TryParse(Path.GetFileName(d), out var v) ? v : new Version(0, 0))
                    .FirstOrDefault();
                if (!string.IsNullOrEmpty(verDir))
                    return verDir;
            }
            catch { }
        }
        return null;
    }

    public static bool IsWebView2RuntimeAvailable()
    {
        try
        {
            var ver = CoreWebView2Environment.GetAvailableBrowserVersionString();
            if (!string.IsNullOrWhiteSpace(ver))
                return true;
        }
        catch { }
        return !string.IsNullOrEmpty(FindInstalledWebView2Folder());
    }

    public static async Task<(bool Success, string Message)> EnsureWebView2RuntimeInstalledAsync(Action<string>? onProgress = null)
    {
        await _runtimeInstallLock.WaitAsync();
        try
        {
            if (IsWebView2RuntimeAvailable())
                return (true, "WebView2 Runtime hazır.");

            var installerPath = Path.Combine(Path.GetTempPath(), "MicrosoftEdgeWebview2Setup.exe");
            onProgress?.Invoke("Resmi Microsoft Edge WebView2 kurucusu indiriliyor (~1.8 MB)…");

            using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(45) })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("EDBrowser/5.2");
                using var resp = await http.GetAsync(WebView2BootstrapperUrl, HttpCompletionOption.ResponseHeadersRead);
                resp.EnsureSuccessStatusCode();
                await using var netStream = await resp.Content.ReadAsStreamAsync();
                await using var fs = new FileStream(installerPath, FileMode.Create, FileAccess.Write, FileShare.None);
                await netStream.CopyToAsync(fs);
            }

            onProgress?.Invoke("WebView2 Tarayıcı Motoru kuruluyor (internet hızına göre 1–3 dk sürebilir)…");
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = installerPath,
                Arguments = "/install",
                UseShellExecute = true
            };
            using var proc = System.Diagnostics.Process.Start(psi);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var maxWait = TimeSpan.FromMinutes(8);
            DateTime? exitedAt = null;

            while (sw.Elapsed < maxWait)
            {
                if (IsWebView2RuntimeAvailable())
                {
                    onProgress?.Invoke("Kurulum tamamlandı! Tarayıcı motoru başlatılıyor…");
                    try { if (File.Exists(installerPath)) File.Delete(installerPath); } catch { }
                    return (true, "WebView2 Runtime başarıyla kuruldu.");
                }

                if (proc is not null && proc.HasExited)
                {
                    exitedAt ??= DateTime.UtcNow;
                    if (DateTime.UtcNow - exitedAt.Value > TimeSpan.FromSeconds(25))
                        break;
                }

                onProgress?.Invoke($"WebView2 Tarayıcı Motoru indiriliyor ve kuruluyor ({sw.Elapsed:mm\\:ss})…");
                await Task.Delay(2000);
            }

            try { if (File.Exists(installerPath)) File.Delete(installerPath); } catch { }

            if (IsWebView2RuntimeAvailable())
            {
                onProgress?.Invoke("Kurulum tamamlandı! Tarayıcı motoru başlatılıyor…");
                return (true, "WebView2 Runtime başarıyla kuruldu.");
            }
            return (false, "Kurulum zaman aşımına uğradı veya iptal edildi.");
        }
        catch (Exception ex)
        {
            return (false, $"Otomatik kurulum başarısız: {ex.Message}");
        }
        finally
        {
            _runtimeInstallLock.Release();
        }
    }

    public void ResetSharedEnvironment() => _sharedEnv = null;

    private static async Task<CoreWebView2Environment> CreateEnvWithEdgeFallbackAsync(string userData, CoreWebView2EnvironmentOptions? options)
    {
        try
        {
            return options is null
                ? await CoreWebView2Environment.CreateAsync(null, userData)
                : await CoreWebView2Environment.CreateAsync(null, userData, options);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            var wvDir = FindInstalledWebView2Folder();
            if (string.IsNullOrEmpty(wvDir))
                throw;
            return options is null
                ? await CoreWebView2Environment.CreateAsync(wvDir, userData)
                : await CoreWebView2Environment.CreateAsync(wvDir, userData, options);
        }
    }

    public void EnsureVpnRouterStarted()
    {
        if (VpnRouter.ListenPort <= 0)
            VpnRouter.Start();
        VpnRouter.ApplySettings(Settings);
    }

    /// <summary>
    /// Writes Chromium's real DNS-over-HTTPS preferences (dns_over_https.mode,
    /// dns_over_https.templates, async_dns.enabled) directly into WebView2's
    /// EBWebView\Local State JSON file BEFORE CoreWebView2Environment is created.
    /// WebView2 ignores CLI --dns-over-https-* flags and reads these keys from Local State.
    /// </summary>
    public static void ApplyDoHToLocalState(string userDataFolder, BrowserSettings settings)
    {
        try
        {
            var ebDir = Path.Combine(userDataFolder, "EBWebView");
            Directory.CreateDirectory(ebDir);
            var localStatePath = Path.Combine(ebDir, "Local State");

            JsonObject root;
            if (File.Exists(localStatePath))
            {
                var raw = File.ReadAllText(localStatePath);
                root = JsonNode.Parse(raw) as JsonObject ?? new JsonObject();
            }
            else
            {
                root = new JsonObject();
            }

            var template = ProxyService.GetDohTemplate(settings);
            var dohObj = root["dns_over_https"] as JsonObject ?? new JsonObject();
            if (!string.IsNullOrEmpty(template))
            {
                dohObj["mode"] = "secure";
                dohObj["templates"] = template;
                var asyncDns = root["async_dns"] as JsonObject ?? new JsonObject();
                asyncDns["enabled"] = true;
                root["async_dns"] = asyncDns;
            }
            else
            {
                dohObj["mode"] = "off";
                dohObj["templates"] = "";
            }
            root["dns_over_https"] = dohObj;

            var tmpPath = localStatePath + ".tmp";
            File.WriteAllText(tmpPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = false }));
            File.Move(tmpPath, localStatePath, overwrite: true);
        }
        catch { }
    }

    public async Task<CoreWebView2Environment> CreateFallbackSessionEnvironmentAsync(bool minimalOptions = false)
    {
        await _envLock.WaitAsync();
        try
        {
            var suffix = minimalOptions ? $"WebView2_min{Environment.ProcessId}" : $"WebView2_s{Environment.ProcessId}";
            var fallbackDir = Path.Combine(Storage.DataDirectory, suffix);
            Directory.CreateDirectory(fallbackDir);
            ApplyDoHToLocalState(fallbackDir, Settings);

            CoreWebView2Environment env;
            if (minimalOptions)
            {
                env = await CreateEnvWithEdgeFallbackAsync(fallbackDir, null);
            }
            else
            {
                var routerPort = Settings.VpnEnabled ? VpnRouter.ListenPort : 0;
                var args = BuildBrowserArguments(Settings, routerPort);
                var options = new CoreWebView2EnvironmentOptions(args)
                {
                    Language = "tr-TR",
                    AreBrowserExtensionsEnabled = true
                };
                env = await CreateEnvWithEdgeFallbackAsync(fallbackDir, options);
            }
            _sharedEnv = env;
            return env;
        }
        finally
        {
            _envLock.Release();
        }
    }

    public async Task<CoreWebView2Environment> GetSharedEnvironmentAsync(string? userDataOverride = null)
    {
        if (userDataOverride is null && _sharedEnv is not null)
            return _sharedEnv;

        await _envLock.WaitAsync();
        try
        {
            if (userDataOverride is null && _sharedEnv is not null)
                return _sharedEnv;

            var routerPort = Settings.VpnEnabled ? VpnRouter.ListenPort : 0;
            var args = BuildBrowserArguments(Settings, routerPort);
            var options = new CoreWebView2EnvironmentOptions(args)
            {
                Language = "tr-TR",
                AreBrowserExtensionsEnabled = true
            };

            var userData = userDataOverride ?? Storage.WebViewUserDataDirectory;
            ApplyDoHToLocalState(userData, Settings);
            var env = await CreateEnvWithEdgeFallbackAsync(userData, options);
            if (userDataOverride is null)
                _sharedEnv = env;
            return env;
        }
        finally
        {
            _envLock.Release();
        }
    }

    public static string BuildBrowserArguments(BrowserSettings s, int localRouterPort = 0)
    {
        var args = new List<string>
        {
            $"--renderer-process-limit={Math.Clamp(s.RendererProcessLimit, 1, 8)}",
            "--disable-quic",
            "--disable-sync",
            "--disable-component-update",
            "--disable-default-apps",
            "--disable-domain-reliability",
            "--disable-breakpad",
            "--no-first-run",
            "--disable-features=OptimizationHints,MediaRouter,msEdgeShoppingAssist,msEdgeTelemetry,EncryptedClientHello",
            "--js-flags=--max-old-space-size=384"
        };

        if (s.WebRtcLeakProtection)
        {
            args.Add("--force-webrtc-ip-handling-policy=disable_non_proxied_udp");
            args.Add("--enforce-webrtc-ip-permission-check");
        }

        if (!s.HardwareAcceleration)
            args.Add("--disable-gpu");

        if (s.BackgroundTabThrottle)
            args.Add("--enable-features=QuickIntensiveWakeUpThrottlingAfterLoading");

        var proxyArgs = ProxyService.BuildChromiumProxyArgs(s, localRouterPort);
        if (!string.IsNullOrWhiteSpace(proxyArgs))
            args.Add(proxyArgs);

        return string.Join(' ', args);
    }

    public void AddHistory(string title, string url)
    {
        if (string.IsNullOrWhiteSpace(url) ||
            url.StartsWith("about:", StringComparison.OrdinalIgnoreCase) ||
            url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return;

        if (History.Count > 0 && History[0].Url.Equals(url, StringComparison.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrWhiteSpace(title))
                History[0].Title = title;
            History[0].VisitedAtUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }
        else
        {
            History.Insert(0, new HistoryEntry
            {
                Title = string.IsNullOrWhiteSpace(title) ? url : title,
                Url = url
            });
            if (History.Count > 2000)
                History.RemoveRange(2000, History.Count - 2000);
        }

        Storage.SaveHistory(History);
    }

    public void SaveAll()
    {
        Storage.SaveSettings(Settings);
        Storage.SaveBookmarks(Bookmarks);
        Storage.SaveHistory(History);
        Storage.SaveDownloads(Downloads);
        Storage.SaveShortcuts(Shortcuts);
    }

    public string NormalizeUrlOrSearch(string input)
    {
        var u = (input ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(u)) return string.Empty;
        if (u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            u.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            u.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            return u;

        if (u.Contains("://", StringComparison.Ordinal))
            return u;

        if (u.Contains('.') && !u.Contains(' '))
            return "https://" + u;

        var engine = string.IsNullOrWhiteSpace(Settings.SearchEngine)
            ? "https://www.google.com/search?q="
            : Settings.SearchEngine;
        return engine + Uri.EscapeDataString(u);
    }
}
