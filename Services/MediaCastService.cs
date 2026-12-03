using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace EDBrowser.Services;

public sealed record CastDevice(
    string Udn,
    string FriendlyName,
    string Manufacturer,
    string ModelName,
    string LocationUrl,
    string AvTransportControlUrl,
    string RenderingControlUrl)
{
    public string DisplayLabel =>
        string.IsNullOrWhiteSpace(ModelName)
            ? FriendlyName
            : $"{FriendlyName} ({ModelName})";
}

/// <summary>
/// Pure C# zero-dependency lossless TV &amp; Android Cast service:
/// 1. SSDP / UPnP DLNA MediaRenderer discovery on the local Wi-Fi network.
/// 2. SOAP AVTransport (SetAVTransportURI, Play, Pause, Stop) &amp; RenderingControl (SetVolume).
/// 3. Zero-reencode Local LAN HTTP Stream Relay + Fullscreen HTML5/HLS Mobile/TV Player.
/// </summary>
public static partial class MediaCastService
{
    [GeneratedRegex(@"^LOCATION:\s*(.+)$", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled)]
    private static partial Regex SsdpLocationRegex();

    public static string? ParseSsdpLocation(string ssdpResponse)
    {
        if (string.IsNullOrWhiteSpace(ssdpResponse)) return null;
        var m = SsdpLocationRegex().Match(ssdpResponse);
        return m.Success ? m.Groups[1].Value.Trim() : null;
    }

    public static async Task<List<CastDevice>> DiscoverDevicesAsync(int timeoutMs = 2600, CancellationToken ct = default)
    {
        var locations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var targets = new[]
        {
            "urn:schemas-upnp-org:device:MediaRenderer:1",
            "urn:schemas-upnp-org:service:AVTransport:1"
        };

        try
        {
            using var udp = new UdpClient(AddressFamily.InterNetwork);
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
            udp.MulticastLoopback = false;

            var mcastEp = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900);
            foreach (var st in targets)
            {
                var req =
                    "M-SEARCH * HTTP/1.1\r\n" +
                    "HOST: 239.255.255.250:1900\r\n" +
                    "MAN: \"ssdp:discover\"\r\n" +
                    "MX: 2\r\n" +
                    $"ST: {st}\r\n\r\n";
                var bytes = Encoding.ASCII.GetBytes(req);
                await udp.SendAsync(bytes, bytes.Length, mcastEp).ConfigureAwait(false);
            }

            using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            readCts.CancelAfter(timeoutMs);
            while (!readCts.IsCancellationRequested)
            {
                try
                {
                    var res = await udp.ReceiveAsync(readCts.Token).ConfigureAwait(false);
                    var text = Encoding.UTF8.GetString(res.Buffer);
                    var loc = ParseSsdpLocation(text);
                    if (!string.IsNullOrWhiteSpace(loc))
                        locations.Add(loc);
                }
                catch
                {
                    break;
                }
            }
        }
        catch { }

        if (locations.Count == 0)
            return new List<CastDevice>();

        var devices = new List<CastDevice>();
        var seenUdn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };

        var fetchTasks = locations.Select(async loc =>
        {
            try
            {
                var xml = await http.GetStringAsync(loc, ct).ConfigureAwait(false);
                return ParseDeviceDescriptionXml(loc, xml);
            }
            catch
            {
                return null;
            }
        });

        var parsed = await Task.WhenAll(fetchTasks).ConfigureAwait(false);
        foreach (var d in parsed)
        {
            if (d is not null && seenUdn.Add(string.IsNullOrEmpty(d.Udn) ? d.LocationUrl : d.Udn))
                devices.Add(d);
        }

        return devices.OrderBy(d => d.FriendlyName, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static CastDevice? ParseDeviceDescriptionXml(string locationUrl, string xml)
    {
        if (string.IsNullOrWhiteSpace(xml) || !Uri.TryCreate(locationUrl, UriKind.Absolute, out var baseUri))
            return null;

        try
        {
            var doc = XDocument.Parse(xml);
            var devEl = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "device");
            if (devEl is null) return null;

            string GetChild(string name) =>
                devEl.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim() ?? string.Empty;

            string friendly = GetChild("friendlyName");
            if (string.IsNullOrWhiteSpace(friendly)) friendly = baseUri.Host;
            string manufacturer = GetChild("manufacturer");
            string model = GetChild("modelName");
            string udn = GetChild("UDN");

            string avCtrl = "";
            string rcCtrl = "";
            foreach (var svc in doc.Descendants().Where(e => e.Name.LocalName == "service"))
            {
                var sType = svc.Elements().FirstOrDefault(e => e.Name.LocalName == "serviceType")?.Value ?? "";
                var cUrl = svc.Elements().FirstOrDefault(e => e.Name.LocalName == "controlURL")?.Value?.Trim() ?? "";
                if (string.IsNullOrEmpty(cUrl)) continue;
                var fullUrl = new Uri(baseUri, cUrl).AbsoluteUri;
                if (sType.Contains("AVTransport", StringComparison.OrdinalIgnoreCase))
                    avCtrl = fullUrl;
                else if (sType.Contains("RenderingControl", StringComparison.OrdinalIgnoreCase))
                    rcCtrl = fullUrl;
            }

            if (string.IsNullOrEmpty(avCtrl))
                return null;

            return new CastDevice(udn, friendly, manufacturer, model, locationUrl, avCtrl, rcCtrl);
        }
        catch
        {
            return null;
        }
    }

    public static string InferMimeType(string mediaUrl)
    {
        var lower = (mediaUrl ?? "").ToLowerInvariant();
        if (lower.Contains(".m3u8")) return "application/vnd.apple.mpegurl";
        if (lower.Contains(".webm")) return "video/webm";
        if (lower.Contains(".mkv")) return "video/x-matroska";
        if (lower.Contains(".mp3")) return "audio/mpeg";
        return "video/mp4";
    }

    public static string BuildDidlLiteMetadata(string mediaUrl, string title, string mimeType)
    {
        var safeTitle = SecurityElement.Escape(string.IsNullOrWhiteSpace(title) ? "ED Browser Yayını" : title) ?? "ED Browser";
        var safeUrl = SecurityElement.Escape(mediaUrl) ?? "";
        var safeMime = SecurityElement.Escape(mimeType) ?? "video/mp4";
        return
            "<DIDL-Lite xmlns=\"urn:schemas-upnp-org:metadata-1-0/DIDL-Lite/\" " +
            "xmlns:dc=\"http://purl.org/dc/elements/1.1/\" " +
            "xmlns:upnp=\"urn:schemas-upnp-org:metadata-1-0/upnp/\">" +
            "<item id=\"0\" parentID=\"-1\" restricted=\"1\">" +
            $"<dc:title>{safeTitle}</dc:title>" +
            "<upnp:class>object.item.videoItem</upnp:class>" +
            $"<res protocolInfo=\"http-get:*:{safeMime}:*\">{safeUrl}</res>" +
            "</item></DIDL-Lite>";
    }

    public static string BuildSoapEnvelope(string serviceUrn, string action, string innerXml) =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
        "<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\">" +
        "<s:Body>" +
        $"<u:{action} xmlns:u=\"{serviceUrn}\">{innerXml}</u:{action}>" +
        "</s:Body></s:Envelope>";

    public static async Task<(bool Ok, string Message)> CastUrlToDeviceAsync(
        CastDevice device,
        string mediaUrl,
        string title,
        CancellationToken ct = default)
    {
        const string avUrn = "urn:schemas-upnp-org:service:AVTransport:1";
        var mime = InferMimeType(mediaUrl);
        var didl = BuildDidlLiteMetadata(mediaUrl, title, mime);

        var setUriBody =
            "<InstanceID>0</InstanceID>" +
            $"<CurrentURI>{SecurityElement.Escape(mediaUrl)}</CurrentURI>" +
            $"<CurrentURIMetaData>{SecurityElement.Escape(didl)}</CurrentURIMetaData>";

        var r1 = await SendSoapAsync(device.AvTransportControlUrl, avUrn, "SetAVTransportURI", setUriBody, ct).ConfigureAwait(false);
        if (!r1.Ok)
            return (false, "TV akışı kabul etmedi: " + r1.Error);

        var r2 = await SendSoapAsync(device.AvTransportControlUrl, avUrn, "Play", "<InstanceID>0</InstanceID><Speed>1</Speed>", ct).ConfigureAwait(false);
        return r2.Ok
            ? (true, $"Yayın başlatıldı → {device.FriendlyName}")
            : (false, "TV oynatma komutu hatası: " + r2.Error);
    }

    public static async Task<bool> SendTransportCommandAsync(CastDevice device, string action, CancellationToken ct = default)
    {
        const string avUrn = "urn:schemas-upnp-org:service:AVTransport:1";
        string body = action == "Play"
            ? "<InstanceID>0</InstanceID><Speed>1</Speed>"
            : "<InstanceID>0</InstanceID>";
        var res = await SendSoapAsync(device.AvTransportControlUrl, avUrn, action, body, ct).ConfigureAwait(false);
        return res.Ok;
    }

    public static async Task<bool> SetVolumeAsync(CastDevice device, int volumePercent, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(device.RenderingControlUrl)) return false;
        const string rcUrn = "urn:schemas-upnp-org:service:RenderingControl:1";
        int vol = Math.Clamp(volumePercent, 0, 100);
        var body = $"<InstanceID>0</InstanceID><Channel>Master</Channel><DesiredVolume>{vol}</DesiredVolume>";
        var res = await SendSoapAsync(device.RenderingControlUrl, rcUrn, "SetVolume", body, ct).ConfigureAwait(false);
        return res.Ok;
    }

    private static async Task<(bool Ok, string Error)> SendSoapAsync(
        string controlUrl,
        string serviceUrn,
        string action,
        string innerXml,
        CancellationToken ct)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            var xml = BuildSoapEnvelope(serviceUrn, action, innerXml);
            using var req = new HttpRequestMessage(HttpMethod.Post, controlUrl);
            req.Headers.Add("SOAPACTION", $"\"{serviceUrn}#{action}\"");
            req.Content = new StringContent(xml, Encoding.UTF8, "text/xml");
            using var resp = await http.SendAsync(req, ct).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode)
                return (true, string.Empty);
            return (false, $"HTTP {(int)resp.StatusCode}");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public static string GetPreferredLanIpAddress()
    {
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var props = ni.GetIPProperties();
                if (props.GatewayAddresses.Count == 0) continue;
                foreach (var ua in props.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address))
                        return ua.Address.ToString();
                }
            }
        }
        catch { }
        return "127.0.0.1";
    }
}

/// <summary>
/// Zero-reencode Local LAN HTTP Stream Relay &amp; Fullscreen Mobile/TV Web Player.
/// Streams the original media bytes directly (preserving Range requests &amp; Referer headers)
/// so TVs and Android devices on the same Wi-Fi play at 100% original quality.
/// </summary>
public sealed class LocalLanCastServer : IDisposable
{
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private string _upstreamUrl = string.Empty;
    private string _referer = string.Empty;
    private string _title = "ED Browser Yayını";

    public int Port { get; private set; }
    public string LanIp { get; private set; } = "127.0.0.1";
    public bool IsRunning => Port > 0 && _cts is { IsCancellationRequested: false };
    public string LanPlayerUrl => $"http://{LanIp}:{Port}/";
    public string LanStreamUrl => $"http://{LanIp}:{Port}/stream";

    public void StartOrUpdate(string upstreamMediaUrl, string refererUrl, string title)
    {
        _upstreamUrl = upstreamMediaUrl.Trim();
        _referer = refererUrl ?? string.Empty;
        _title = string.IsNullOrWhiteSpace(title) ? "ED Browser Yayını" : title.Trim();

        if (_listener is not null) return;

        LanIp = MediaCastService.GetPreferredLanIpAddress();
        _cts = new CancellationTokenSource();
        _listener = new TcpListener(IPAddress.Any, 0);
        _listener.Start(32);
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(() => AcceptLoopAsync(_listener, _cts.Token));
    }

    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false); }
            catch { break; }
            _ = Task.Run(() => HandleClientAsync(client, ct), ct);
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            try
            {
                client.NoDelay = true;
                using var ns = client.GetStream();
                var reqBuf = new byte[8192];
                int n = await ns.ReadAsync(reqBuf, ct).ConfigureAwait(false);
                if (n <= 0) return;

                var reqText = Encoding.ASCII.GetString(reqBuf, 0, n);
                var lines = reqText.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length == 0) return;

                var first = lines[0].Split(' ');
                if (first.Length < 2) return;
                var method = first[0].ToUpperInvariant();
                var path = first[1];

                string? rangeHeader = null;
                foreach (var ln in lines.Skip(1))
                {
                    if (ln.StartsWith("Range:", StringComparison.OrdinalIgnoreCase))
                    {
                        rangeHeader = ln[6..].Trim();
                        break;
                    }
                }

                if (path.StartsWith("/stream", StringComparison.OrdinalIgnoreCase))
                {
                    await ServeStreamRelayAsync(ns, method == "HEAD", rangeHeader, ct).ConfigureAwait(false);
                }
                else
                {
                    await ServeMiniPlayerHtmlAsync(ns, ct).ConfigureAwait(false);
                }
            }
            catch { }
        }
    }

    private async Task ServeMiniPlayerHtmlAsync(NetworkStream ns, CancellationToken ct)
    {
        var safeTitle = WebUtility.HtmlEncode(_title);
        var isHls = _upstreamUrl.Contains(".m3u8", StringComparison.OrdinalIgnoreCase);
        var html = $$"""
            <!DOCTYPE html>
            <html lang="tr">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width,initial-scale=1" />
              <title>{{safeTitle}} — ED Browser Yayın</title>
              <style>
                html,body{margin:0;padding:0;width:100%;height:100%;background:#090b10;color:#e2e8f0;font-family:system-ui,Segoe UI,sans-serif;display:flex;flex-direction:column;}
                header{padding:10px 16px;background:#111622;border-bottom:1px solid #1e293b;display:flex;justify-content:space-between;align-items:center;font-size:14px;}
                .badge{color:#38bdf8;font-weight:700;}
                main{flex:1;display:flex;align-items:center;justify-content:center;background:#000;}
                video{width:100%;height:100%;max-height:calc(100vh - 46px);background:#000;}
              </style>
            </head>
            <body>
              <header><span>{{safeTitle}}</span><span class="badge">ED Browser • Orijinal Kalite</span></header>
              <main>
                <video id="v" controls autoplay playsinline src="/stream"></video>
              </main>
              <script>
                const isHls = {{(isHls ? "true" : "false")}};
                if (isHls) {
                  const v = document.getElementById('v');
                  if (!v.canPlayType('application/vnd.apple.mpegurl')) {
                    const s = document.createElement('script');
                    s.src = 'https://cdn.jsdelivr.net/npm/hls.js@1/dist/hls.min.js';
                    s.onload = () => {
                      if (window.Hls && Hls.isSupported()) {
                        const h = new Hls(); h.loadSource('/stream'); h.attachMedia(v);
                      }
                    };
                    document.head.appendChild(s);
                  }
                }
              </script>
            </body>
            </html>
            """;

        var body = Encoding.UTF8.GetBytes(html);
        var hdr = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
        await ns.WriteAsync(hdr, ct).ConfigureAwait(false);
        await ns.WriteAsync(body, ct).ConfigureAwait(false);
        await ns.FlushAsync(ct).ConfigureAwait(false);
    }

    private async Task ServeStreamRelayAsync(NetworkStream ns, bool headOnly, string? rangeHeader, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_upstreamUrl))
        {
            var err = Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
            await ns.WriteAsync(err, ct).ConfigureAwait(false);
            return;
        }

        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        using var req = new HttpRequestMessage(headOnly ? HttpMethod.Head : HttpMethod.Get, _upstreamUrl);
        req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0.0.0 Safari/537.36");
        if (!string.IsNullOrWhiteSpace(_referer) && Uri.TryCreate(_referer, UriKind.Absolute, out var refUri))
            req.Headers.Referrer = refUri;
        if (!string.IsNullOrWhiteSpace(rangeHeader))
            req.Headers.TryAddWithoutValidation("Range", rangeHeader);

        using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        var sb = new StringBuilder();
        sb.Append($"HTTP/1.1 {(int)resp.StatusCode} {resp.ReasonPhrase ?? "OK"}\r\n");
        var contentType = resp.Content.Headers.ContentType?.ToString() ?? MediaCastService.InferMimeType(_upstreamUrl);
        sb.Append($"Content-Type: {contentType}\r\n");
        sb.Append("Accept-Ranges: bytes\r\n");
        sb.Append("Access-Control-Allow-Origin: *\r\n");
        if (resp.Content.Headers.ContentLength is long cl)
            sb.Append($"Content-Length: {cl}\r\n");
        if (resp.Content.Headers.ContentRange is not null)
            sb.Append($"Content-Range: {resp.Content.Headers.ContentRange}\r\n");
        sb.Append("Connection: close\r\n\r\n");

        await ns.WriteAsync(Encoding.ASCII.GetBytes(sb.ToString()), ct).ConfigureAwait(false);
        if (!headOnly)
        {
            await using var upStream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await upStream.CopyToAsync(ns, 65536, ct).ConfigureAwait(false);
        }
        await ns.FlushAsync(ct).ConfigureAwait(false);
    }

    public void Dispose()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        _cts?.Dispose();
        _listener = null;
        _cts = null;
        Port = 0;
    }
}
