using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security;
using System.Security.Authentication;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace EDBrowser.Services;

public enum CastProtocol
{
    DlnaUpnp = 0,
    Chromecast = 1
}

public sealed record CastDevice(
    string Udn,
    string FriendlyName,
    string Manufacturer,
    string ModelName,
    string LocationUrl,
    string AvTransportControlUrl,
    string RenderingControlUrl,
    CastProtocol Protocol = CastProtocol.DlnaUpnp,
    string HostIp = "",
    int Port = 8009)
{
    public string DisplayLabel
    {
        get
        {
            var tag = Protocol == CastProtocol.Chromecast ? "[Chromecast]" : "[DLNA]";
            return string.IsNullOrWhiteSpace(ModelName)
                ? $"{tag} {FriendlyName}"
                : $"{tag} {FriendlyName} ({ModelName})";
        }
    }
}

/// <summary>
/// Pure C# zero-dependency lossless TV &amp; Android Cast engine:
/// 1. Multi-NIC mDNS (_googlecast._tcp.local) Chromecast / Android TV discovery + native CastV2 (TLS :8009) playback &amp; remote control.
/// 2. Multi-NIC SSDP / UPnP DLNA MediaRenderer discovery + SOAP AVTransport &amp; RenderingControl.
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

    public static List<IPAddress> GetActiveLanIPv4Addresses()
    {
        var preferred = new List<IPAddress>();
        var secondary = new List<IPAddress>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var nameLower = (ni.Name + " " + ni.Description).ToLowerInvariant();
                bool isVirtual = nameLower.Contains("vethernet") || nameLower.Contains("vmware") ||
                                 nameLower.Contains("virtualbox") || nameLower.Contains("hyper-v") ||
                                 nameLower.Contains("wsl") || nameLower.Contains("loopback");
                var props = ni.GetIPProperties();
                bool hasGw = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork);

                foreach (var ua in props.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ua.Address))
                        continue;
                    if (!isVirtual && hasGw) preferred.Add(ua.Address);
                    else if (!isVirtual) secondary.Add(ua.Address);
                    else secondary.Add(ua.Address);
                }
            }
        }
        catch { }

        var all = new List<IPAddress>();
        foreach (var ip in preferred.Concat(secondary))
            if (!all.Contains(ip)) all.Add(ip);
        return all;
    }

    public static string GetPreferredLanIpAddress()
    {
        var ips = GetActiveLanIPv4Addresses();
        return ips.Count > 0 ? ips[0].ToString() : "127.0.0.1";
    }

    public static async Task<List<CastDevice>> DiscoverDevicesAsync(int timeoutMs = 2400, CancellationToken ct = default)
    {
        var tCast = DiscoverChromecastDevicesAsync(timeoutMs, ct);
        var tDlna = DiscoverDlnaDevicesAsync(timeoutMs, ct);
        await Task.WhenAll(tCast, tDlna).ConfigureAwait(false);

        var merged = new List<CastDevice>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var d in tCast.Result.Concat(tDlna.Result))
        {
            var key = $"{d.Protocol}:{(string.IsNullOrEmpty(d.Udn) ? d.HostIp + ":" + d.LocationUrl : d.Udn)}";
            if (seen.Add(key))
                merged.Add(d);
        }

        return merged
            .OrderByDescending(d => d.Protocol == CastProtocol.Chromecast)
            .ThenBy(d => d.FriendlyName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    // ── 1. CHROMECAST / ANDROID TV mDNS DISCOVERY (_googlecast._tcp.local) ──────
    private static async Task<List<CastDevice>> DiscoverChromecastDevicesAsync(int timeoutMs, CancellationToken ct)
    {
        var found = new System.Collections.Concurrent.ConcurrentDictionary<string, CastDevice>(StringComparer.OrdinalIgnoreCase);
        var query = BuildMdnsPtrQuery("_googlecast._tcp.local");
        var mcastEp = new IPEndPoint(IPAddress.Parse("224.0.0.251"), 5353);
        var localIps = GetActiveLanIPv4Addresses();
        if (localIps.Count == 0) localIps.Add(IPAddress.Any);

        var tasks = localIps.Select(async localIp =>
        {
            try
            {
                using var udp = new UdpClient(AddressFamily.InterNetwork);
                udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                udp.Client.Bind(new IPEndPoint(localIp, 0));
                udp.MulticastLoopback = false;

                await udp.SendAsync(query, query.Length, mcastEp).ConfigureAwait(false);

                using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                readCts.CancelAfter(timeoutMs);
                while (!readCts.IsCancellationRequested)
                {
                    try
                    {
                        var res = await udp.ReceiveAsync(readCts.Token).ConfigureAwait(false);
                        var dev = ParseChromecastMdnsResponse(res.RemoteEndPoint.Address.ToString(), res.Buffer);
                        if (dev is not null)
                            found.TryAdd(dev.Udn, dev);
                    }
                    catch
                    {
                        break;
                    }
                }
            }
            catch { }
        });

        await Task.WhenAll(tasks).ConfigureAwait(false);
        return found.Values.ToList();
    }

    private static byte[] BuildMdnsPtrQuery(string serviceName)
    {
        var q = new List<byte> { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var lbl in serviceName.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            var b = Encoding.ASCII.GetBytes(lbl);
            q.Add((byte)b.Length);
            q.AddRange(b);
        }
        q.Add(0);
        q.Add(0); q.Add(12); // QTYPE = PTR
        q.Add(0); q.Add(1);  // QCLASS = IN
        return q.ToArray();
    }

    public static CastDevice? ParseChromecastMdnsResponse(string senderIp, byte[] packet)
    {
        if (packet is null || packet.Length < 12) return null;
        var text = Encoding.UTF8.GetString(packet);
        if (!text.Contains("_googlecast", StringComparison.OrdinalIgnoreCase) &&
            !text.Contains("fn=", StringComparison.Ordinal))
            return null;

        // Parse TXT key=value pairs (length-prefixed strings inside DNS TXT RDATA)
        var kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 12; i < packet.Length - 2; i++)
        {
            int len = packet[i];
            if (len < 3 || len > 120 || i + 1 + len > packet.Length) continue;
            var s = Encoding.UTF8.GetString(packet, i + 1, len);
            int eq = s.IndexOf('=');
            if (eq is > 0 and <= 6)
            {
                var k = s[..eq];
                if (k is "fn" or "md" or "id" or "ca" or "ve")
                {
                    kv[k] = s[(eq + 1)..].Trim();
                }
            }
        }

        if (!kv.TryGetValue("fn", out var friendly) || string.IsNullOrWhiteSpace(friendly))
        {
            if (!kv.TryGetValue("md", out friendly) || string.IsNullOrWhiteSpace(friendly))
                friendly = $"Android TV ({senderIp})";
        }

        kv.TryGetValue("md", out var model);
        kv.TryGetValue("id", out var id);
        if (string.IsNullOrWhiteSpace(id)) id = senderIp;

        // Extract SRV port if present (default 8009)
        int port = 8009;
        return new CastDevice(
            Udn: $"cast:{id}",
            FriendlyName: friendly,
            Manufacturer: "Google Cast",
            ModelName: model ?? "Android TV",
            LocationUrl: $"cast://{senderIp}:{port}",
            AvTransportControlUrl: "",
            RenderingControlUrl: "",
            Protocol: CastProtocol.Chromecast,
            HostIp: senderIp,
            Port: port);
    }

    // ── 2. DLNA / UPnP MULTI-NIC SSDP DISCOVERY ─────────────────────────────────
    private static async Task<List<CastDevice>> DiscoverDlnaDevicesAsync(int timeoutMs, CancellationToken ct)
    {
        var locations = new System.Collections.Concurrent.ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        var targets = new[]
        {
            "urn:schemas-upnp-org:device:MediaRenderer:1",
            "urn:schemas-upnp-org:service:AVTransport:1"
        };
        var mcastEp = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900);
        var localIps = GetActiveLanIPv4Addresses();
        if (localIps.Count == 0) localIps.Add(IPAddress.Any);

        var probeTasks = localIps.Select(async localIp =>
        {
            try
            {
                using var udp = new UdpClient(AddressFamily.InterNetwork);
                udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                udp.Client.Bind(new IPEndPoint(localIp, 0));
                udp.MulticastLoopback = false;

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
                            locations.TryAdd(loc, 0);
                    }
                    catch
                    {
                        break;
                    }
                }
            }
            catch { }
        });

        await Task.WhenAll(probeTasks).ConfigureAwait(false);
        if (locations.IsEmpty)
            return new List<CastDevice>();

        var devices = new List<CastDevice>();
        var seenUdn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };

        var fetchTasks = locations.Keys.Select(async loc =>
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
        return devices;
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

            return new CastDevice(udn, friendly, manufacturer, model, locationUrl, avCtrl, rcCtrl, CastProtocol.DlnaUpnp, baseUri.Host, baseUri.Port);
        }
        catch
        {
            return null;
        }
    }

    public static string InferMimeType(string mediaUrl)
    {
        var lower = (mediaUrl ?? "").ToLowerInvariant();
        if (lower.Contains(".m3u8")) return "application/x-mpegurl";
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

    // ── 3. UNIFIED CAST & REMOTE CONTROL (CHROMECAST CastV2 + DLNA SOAP) ────────
    private static readonly ChromecastV2Client _castV2 = new();

    public static async Task<(bool Ok, string Message)> CastUrlToDeviceAsync(
        CastDevice device,
        string mediaUrl,
        string title,
        CancellationToken ct = default)
    {
        bool isImage = mediaUrl.Contains("/tab.jpg", StringComparison.OrdinalIgnoreCase) ||
                       mediaUrl.Contains("/mjpeg", StringComparison.OrdinalIgnoreCase) ||
                       mediaUrl.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                       mediaUrl.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
        var mime = isImage ? "image/jpeg" : InferMimeType(mediaUrl);

        if (device.Protocol == CastProtocol.Chromecast)
            return await _castV2.LoadMediaAsync(device, mediaUrl, title, mime, isImage, ct).ConfigureAwait(false);

        const string avUrn = "urn:schemas-upnp-org:service:AVTransport:1";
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
        if (device.Protocol == CastProtocol.Chromecast)
            return await _castV2.SendMediaCommandAsync(device, action.ToUpperInvariant(), ct).ConfigureAwait(false);

        const string avUrn = "urn:schemas-upnp-org:service:AVTransport:1";
        string body = action == "Play"
            ? "<InstanceID>0</InstanceID><Speed>1</Speed>"
            : "<InstanceID>0</InstanceID>";
        var res = await SendSoapAsync(device.AvTransportControlUrl, avUrn, action, body, ct).ConfigureAwait(false);
        return res.Ok;
    }

    public static async Task<bool> SetVolumeAsync(CastDevice device, int volumePercent, CancellationToken ct = default)
    {
        if (device.Protocol == CastProtocol.Chromecast)
            return await _castV2.SetVolumeAsync(device, Math.Clamp(volumePercent, 0, 100) / 100.0, ct).ConfigureAwait(false);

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
}

/// <summary>
/// Pure C# zero-dependency CastV2 TLS (port 8009) protobuf client for Android TV / Google TV / Chromecast.
/// Launches Google's Default Media Receiver (CC1AD845) and loads direct original-quality media streams.
/// </summary>
public sealed class ChromecastV2Client
{
    private const string DefaultMediaAppId = "CC1AD845";
    private const string NsConnection = "urn:x-cast:com.google.cast.tp.connection";
    private const string NsHeartbeat = "urn:x-cast:com.google.cast.tp.heartbeat";
    private const string NsReceiver = "urn:x-cast:com.google.cast.receiver";
    private const string NsMedia = "urn:x-cast:com.google.cast.media";

    private int _reqId = 1;
    private string _lastTransportId = "";
    private long _lastMediaSessionId;

    public static byte[] EncodeCastMessage(string sourceId, string destId, string ns, string jsonPayload)
    {
        using var ms = new MemoryStream(256);
        // field 1: protocol_version = 0 (varint)
        WriteVarintField(ms, 1, 0);
        // field 2: source_id
        WriteStringField(ms, 2, sourceId);
        // field 3: destination_id
        WriteStringField(ms, 3, destId);
        // field 4: namespace
        WriteStringField(ms, 4, ns);
        // field 5: payload_type = 0 (STRING)
        WriteVarintField(ms, 5, 0);
        // field 6: payload_utf8
        WriteStringField(ms, 6, jsonPayload);

        var body = ms.ToArray();
        var framed = new byte[4 + body.Length];
        framed[0] = (byte)(body.Length >> 24);
        framed[1] = (byte)(body.Length >> 16);
        framed[2] = (byte)(body.Length >> 8);
        framed[3] = (byte)(body.Length & 0xFF);
        Buffer.BlockCopy(body, 0, framed, 4, body.Length);
        return framed;
    }

    public static (string Namespace, string PayloadUtf8) DecodeCastMessage(byte[] data)
    {
        string ns = "";
        string payload = "";
        int i = 0;
        while (i < data.Length)
        {
            ulong tag = ReadVarint(data, ref i);
            int fieldNum = (int)(tag >> 3);
            int wireType = (int)(tag & 7);
            if (wireType == 0)
            {
                _ = ReadVarint(data, ref i);
            }
            else if (wireType == 2)
            {
                int len = (int)ReadVarint(data, ref i);
                if (len < 0 || i + len > data.Length) break;
                if (fieldNum == 4) ns = Encoding.UTF8.GetString(data, i, len);
                else if (fieldNum == 6) payload = Encoding.UTF8.GetString(data, i, len);
                i += len;
            }
            else
            {
                break;
            }
        }
        return (ns, payload);
    }

    public async Task<(bool Ok, string Message)> LoadMediaAsync(CastDevice dev, string mediaUrl, string title, string mimeType, bool isImage = false, CancellationToken ct = default)
    {
        try
        {
            using var tcp = new TcpClient();
            using var connCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            connCts.CancelAfter(5000);
            await tcp.ConnectAsync(dev.HostIp, dev.Port, connCts.Token).ConfigureAwait(false);

            await using var ssl = new SslStream(tcp.GetStream(), false, (_, _, _, _) => true);
            await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = dev.HostIp,
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
            }, connCts.Token).ConfigureAwait(false);

            // 1. Connect to receiver-0
            await SendAsync(ssl, "sender-0", "receiver-0", NsConnection, "{\"type\":\"CONNECT\"}", ct).ConfigureAwait(false);

            // 2. Launch Default Media Receiver
            int launchReq = Interlocked.Increment(ref _reqId);
            await SendAsync(ssl, "sender-0", "receiver-0", NsReceiver,
                JsonSerializer.Serialize(new { type = "LAUNCH", appId = DefaultMediaAppId, requestId = launchReq }), ct).ConfigureAwait(false);

            // Wait for RECEIVER_STATUS with transportId
            string transportId = "";
            using var waitCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            waitCts.CancelAfter(6000);
            while (!waitCts.IsCancellationRequested && string.IsNullOrEmpty(transportId))
            {
                var msg = await ReadNextAsync(ssl, waitCts.Token).ConfigureAwait(false);
                if (msg is null) break;
                if (msg.Value.Namespace == NsHeartbeat && msg.Value.PayloadUtf8.Contains("PING"))
                {
                    await SendAsync(ssl, "sender-0", "receiver-0", NsHeartbeat, "{\"type\":\"PONG\"}", ct).ConfigureAwait(false);
                    continue;
                }
                if (msg.Value.Namespace == NsReceiver && msg.Value.PayloadUtf8.Contains("RECEIVER_STATUS"))
                {
                    transportId = ExtractTransportId(msg.Value.PayloadUtf8, DefaultMediaAppId);
                }
            }

            if (string.IsNullOrEmpty(transportId))
                return (false, $"{dev.FriendlyName} medya alıcısı başlatılamadı.");

            _lastTransportId = transportId;

            // 3. Connect to app transport & LOAD original-quality stream or live tab image
            await SendAsync(ssl, "sender-0", transportId, NsConnection, "{\"type\":\"CONNECT\"}", ct).ConfigureAwait(false);
            int loadReq = Interlocked.Increment(ref _reqId);
            var loadPayload = JsonSerializer.Serialize(new
            {
                type = "LOAD",
                requestId = loadReq,
                autoplay = true,
                currentTime = 0,
                media = new
                {
                    contentId = mediaUrl,
                    streamType = isImage ? "NONE" : "BUFFERED",
                    contentType = mimeType,
                    metadata = new
                    {
                        metadataType = isImage ? 4 : 0,
                        title = string.IsNullOrWhiteSpace(title) ? "ED Browser Yayını" : title
                    }
                }
            });
            await SendAsync(ssl, "sender-0", transportId, NsMedia, loadPayload, ct).ConfigureAwait(false);

            // Wait briefly for MEDIA_STATUS to capture mediaSessionId
            using var statusCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            statusCts.CancelAfter(2500);
            while (!statusCts.IsCancellationRequested)
            {
                try
                {
                    var msg = await ReadNextAsync(ssl, statusCts.Token).ConfigureAwait(false);
                    if (msg is null) break;
                    if (msg.Value.Namespace == NsMedia && msg.Value.PayloadUtf8.Contains("MEDIA_STATUS"))
                    {
                        var sid = ExtractMediaSessionId(msg.Value.PayloadUtf8);
                        if (sid > 0) { _lastMediaSessionId = sid; break; }
                    }
                }
                catch { break; }
            }

            return (true, $"Chromecast yayını başlatıldı → {dev.FriendlyName}");
        }
        catch (Exception ex)
        {
            return (false, $"Chromecast bağlantı hatası ({dev.FriendlyName}): {ex.Message}");
        }
    }

    public async Task<bool> SendMediaCommandAsync(CastDevice dev, string cmdType, CancellationToken ct)
    {
        try
        {
            using var tcp = new TcpClient();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(4000);
            await tcp.ConnectAsync(dev.HostIp, dev.Port, cts.Token).ConfigureAwait(false);
            await using var ssl = new SslStream(tcp.GetStream(), false, (_, _, _, _) => true);
            await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = dev.HostIp,
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
            }, cts.Token).ConfigureAwait(false);

            await SendAsync(ssl, "sender-0", "receiver-0", NsConnection, "{\"type\":\"CONNECT\"}", ct).ConfigureAwait(false);

            if (cmdType == "STOP")
            {
                int r = Interlocked.Increment(ref _reqId);
                await SendAsync(ssl, "sender-0", "receiver-0", NsReceiver,
                    JsonSerializer.Serialize(new { type = "STOP", requestId = r }), ct).ConfigureAwait(false);
                return true;
            }

            if (string.IsNullOrEmpty(_lastTransportId))
            {
                int g = Interlocked.Increment(ref _reqId);
                await SendAsync(ssl, "sender-0", "receiver-0", NsReceiver,
                    JsonSerializer.Serialize(new { type = "GET_STATUS", requestId = g }), ct).ConfigureAwait(false);
                var msg = await ReadNextAsync(ssl, cts.Token).ConfigureAwait(false);
                if (msg is not null)
                    _lastTransportId = ExtractTransportId(msg.Value.PayloadUtf8, DefaultMediaAppId);
            }

            if (string.IsNullOrEmpty(_lastTransportId)) return false;

            await SendAsync(ssl, "sender-0", _lastTransportId, NsConnection, "{\"type\":\"CONNECT\"}", ct).ConfigureAwait(false);
            int req = Interlocked.Increment(ref _reqId);
            await SendAsync(ssl, "sender-0", _lastTransportId, NsMedia,
                JsonSerializer.Serialize(new { type = cmdType, mediaSessionId = Math.Max(1, _lastMediaSessionId), requestId = req }), ct).ConfigureAwait(false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task<bool> SetVolumeAsync(CastDevice dev, double level, CancellationToken ct)
    {
        try
        {
            using var tcp = new TcpClient();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(4000);
            await tcp.ConnectAsync(dev.HostIp, dev.Port, cts.Token).ConfigureAwait(false);
            await using var ssl = new SslStream(tcp.GetStream(), false, (_, _, _, _) => true);
            await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = dev.HostIp,
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
            }, cts.Token).ConfigureAwait(false);

            await SendAsync(ssl, "sender-0", "receiver-0", NsConnection, "{\"type\":\"CONNECT\"}", ct).ConfigureAwait(false);
            int req = Interlocked.Increment(ref _reqId);
            await SendAsync(ssl, "sender-0", "receiver-0", NsReceiver,
                JsonSerializer.Serialize(new { type = "SET_VOLUME", volume = new { level = Math.Clamp(level, 0.0, 1.0) }, requestId = req }), ct).ConfigureAwait(false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static async Task SendAsync(SslStream ssl, string src, string dst, string ns, string json, CancellationToken ct)
    {
        var bytes = EncodeCastMessage(src, dst, ns, json);
        await ssl.WriteAsync(bytes, ct).ConfigureAwait(false);
        await ssl.FlushAsync(ct).ConfigureAwait(false);
    }

    private static async Task<(string Namespace, string PayloadUtf8)?> ReadNextAsync(SslStream ssl, CancellationToken ct)
    {
        var lenBuf = new byte[4];
        if (!await ReadExactAsync(ssl, lenBuf, ct).ConfigureAwait(false)) return null;
        int len = (lenBuf[0] << 24) | (lenBuf[1] << 16) | (lenBuf[2] << 8) | lenBuf[3];
        if (len is <= 0 or > 262144) return null;
        var body = new byte[len];
        if (!await ReadExactAsync(ssl, body, ct).ConfigureAwait(false)) return null;
        return DecodeCastMessage(body);
    }

    private static async Task<bool> ReadExactAsync(Stream s, byte[] buf, CancellationToken ct)
    {
        int off = 0;
        while (off < buf.Length)
        {
            int n = await s.ReadAsync(buf.AsMemory(off, buf.Length - off), ct).ConfigureAwait(false);
            if (n <= 0) return false;
            off += n;
        }
        return true;
    }

    private static string ExtractTransportId(string json, string appId)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("status", out var st) &&
                st.TryGetProperty("applications", out var apps) &&
                apps.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in apps.EnumerateArray())
                {
                    if (a.TryGetProperty("transportId", out var tid))
                    {
                        var id = tid.GetString() ?? "";
                        if (!string.IsNullOrEmpty(id))
                        {
                            if (!a.TryGetProperty("appId", out var aid) || aid.GetString() == appId)
                                return id;
                        }
                    }
                }
            }
        }
        catch { }
        return "";
    }

    private static long ExtractMediaSessionId(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("status", out var st) && st.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in st.EnumerateArray())
                {
                    if (item.TryGetProperty("mediaSessionId", out var msid) && msid.TryGetInt64(out long v))
                        return v;
                }
            }
        }
        catch { }
        return 0;
    }

    private static void WriteVarintField(MemoryStream ms, int fieldNum, ulong val)
    {
        WriteVarint(ms, (ulong)((fieldNum << 3) | 0));
        WriteVarint(ms, val);
    }

    private static void WriteStringField(MemoryStream ms, int fieldNum, string val)
    {
        var bytes = Encoding.UTF8.GetBytes(val ?? string.Empty);
        WriteVarint(ms, (ulong)((fieldNum << 3) | 2));
        WriteVarint(ms, (ulong)bytes.Length);
        ms.Write(bytes, 0, bytes.Length);
    }

    private static void WriteVarint(MemoryStream ms, ulong v)
    {
        while (v >= 0x80)
        {
            ms.WriteByte((byte)((v & 0x7F) | 0x80));
            v >>= 7;
        }
        ms.WriteByte((byte)v);
    }

    private static ulong ReadVarint(byte[] data, ref int idx)
    {
        ulong result = 0;
        int shift = 0;
        while (idx < data.Length && shift < 64)
        {
            byte b = data[idx++];
            result |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) break;
            shift += 7;
        }
        return result;
    }
}

/// <summary>
/// Zero-reencode Local LAN HTTP Stream Relay &amp; Fullscreen Mobile/TV Web Player.
/// </summary>
public sealed class LocalLanCastServer : IDisposable
{
    private sealed record StreamConfig(
        string UpstreamUrl,
        string Referer,
        string CookieHeader,
        string Title,
        IReadOnlyList<string> CandidateStreams);

    private readonly object _serverLock = new();
    private readonly bool _loopbackOnly;
    private readonly string _token = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private StreamConfig _config = new(string.Empty, string.Empty, string.Empty, "ED Browser Yayını", Array.Empty<string>());
    private volatile byte[]? _tabFrameJpeg;
    private long _frameSeq;

    public LocalLanCastServer(bool loopbackOnly = false)
    {
        _loopbackOnly = loopbackOnly;
    }

    public void SetCookieHeader(string? cookieHeader)
    {
        lock (_serverLock)
            _config = _config with { CookieHeader = cookieHeader ?? string.Empty };
    }

    public void SetCandidateStreams(IEnumerable<string> streams)
    {
        var list = streams
            .Where(u => !string.IsNullOrWhiteSpace(u) && u.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(16)
            .ToList();
        lock (_serverLock)
            _config = _config with { CandidateStreams = list };
    }

    public int Port { get; private set; }
    public string LanIp { get; private set; } = "127.0.0.1";
    public bool IsRunning => Port > 0 && _cts is { IsCancellationRequested: false };
    public string LanPlayerUrl => $"http://{LanIp}:{Port}/?k={_token}";
    public string LanStreamUrl => $"http://{LanIp}:{Port}/stream?k={_token}";
    public string LanTabImageUrl => $"http://{LanIp}:{Port}/tab.jpg?k={_token}&t={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
    public string LanMjpegUrl => $"http://{LanIp}:{Port}/mjpeg?k={_token}&t={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";

    public void UpdateTabFrame(byte[] jpegBytes, string title)
    {
        _tabFrameJpeg = jpegBytes;
        Interlocked.Increment(ref _frameSeq);
        var nextTitle = string.IsNullOrWhiteSpace(title) ? "ED Browser Sekme Yayını" : title.Trim();
        lock (_serverLock)
            _config = _config with { Title = nextTitle };
        EnsureStarted();
    }

    public void StartOrUpdate(string upstreamMediaUrl, string refererUrl, string title)
    {
        var up = (upstreamMediaUrl ?? string.Empty).Trim();
        var refUrl = refererUrl ?? string.Empty;
        var nextTitle = string.IsNullOrWhiteSpace(title) ? "ED Browser Yayını" : title.Trim();
        lock (_serverLock)
            _config = _config with { UpstreamUrl = up, Referer = refUrl, Title = nextTitle };
        EnsureStarted();
    }

    private void EnsureStarted()
    {
        lock (_serverLock)
        {
            if (_listener is not null) return;
            LanIp = _loopbackOnly ? "127.0.0.1" : MediaCastService.GetPreferredLanIpAddress();
            _cts = new CancellationTokenSource();
            _listener = new TcpListener(_loopbackOnly ? IPAddress.Loopback : IPAddress.Any, 0);
            _listener.Start(32);
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = Task.Run(() => AcceptLoopAsync(_listener, _cts.Token));
        }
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

                if (method == "OPTIONS")
                {
                    var preflight = Encoding.ASCII.GetBytes(
                        "HTTP/1.1 204 No Content\r\n" +
                        "Access-Control-Allow-Origin: *\r\n" +
                        "Access-Control-Allow-Methods: GET, HEAD, OPTIONS\r\n" +
                        "Access-Control-Allow-Headers: *\r\n" +
                        "Access-Control-Max-Age: 86400\r\n" +
                        "Content-Length: 0\r\nConnection: close\r\n\r\n");
                    await ns.WriteAsync(preflight, ct).ConfigureAwait(false);
                    await ns.FlushAsync(ct).ConfigureAwait(false);
                    return;
                }

                var reqToken = ExtractQueryParam(path, "k");
                if (!string.Equals(reqToken, _token, StringComparison.Ordinal))
                {
                    var unauth = Encoding.ASCII.GetBytes("HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                    await ns.WriteAsync(unauth, ct).ConfigureAwait(false);
                    await ns.FlushAsync(ct).ConfigureAwait(false);
                    return;
                }

                if (path.StartsWith("/mjpeg", StringComparison.OrdinalIgnoreCase))
                    await ServeMjpegStreamAsync(ns, ct).ConfigureAwait(false);
                else if (path.StartsWith("/tab.jpg", StringComparison.OrdinalIgnoreCase))
                    await ServeTabFrameAsync(ns, ct).ConfigureAwait(false);
                else if (path.StartsWith("/proxy", StringComparison.OrdinalIgnoreCase))
                {
                    var target = ExtractQueryParam(path, "u") ?? string.Empty;
                    await ServeStreamRelayAsync(ns, method == "HEAD", rangeHeader, ct, target).ConfigureAwait(false);
                }
                else if (path.StartsWith("/stream", StringComparison.OrdinalIgnoreCase))
                    await ServeStreamRelayAsync(ns, method == "HEAD", rangeHeader, ct, null).ConfigureAwait(false);
                else if (path.StartsWith("/switch", StringComparison.OrdinalIgnoreCase))
                {
                    var target = ExtractQueryParam(path, "u") ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(target) && Uri.TryCreate(target, UriKind.Absolute, out var switchUri) && !IsBlockedRelayTarget(switchUri))
                    {
                        lock (_serverLock)
                            _config = _config with { UpstreamUrl = switchUri.AbsoluteUri };
                    }
                    var redir = Encoding.ASCII.GetBytes($"HTTP/1.1 302 Found\r\nLocation: /direct?k={_token}&t={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                    await ns.WriteAsync(redir, ct).ConfigureAwait(false);
                    await ns.FlushAsync(ct).ConfigureAwait(false);
                }
                else if (path.StartsWith("/direct", StringComparison.OrdinalIgnoreCase))
                    await ServeDirectPlayerHtmlAsync(ns, ct).ConfigureAwait(false);
                else
                    await ServeMiniPlayerHtmlAsync(ns, ct).ConfigureAwait(false);
            }
            catch { }
        }
    }

    private async Task ServeMjpegStreamAsync(NetworkStream ns, CancellationToken ct)
    {
        var hdr = Encoding.ASCII.GetBytes(
            "HTTP/1.1 200 OK\r\n" +
            "Content-Type: multipart/x-mixed-replace; boundary=edframe\r\n" +
            "Cache-Control: no-store, no-cache, must-revalidate\r\n" +
            "Pragma: no-cache\r\n" +
            "Access-Control-Allow-Origin: *\r\n" +
            "Connection: close\r\n\r\n");
        await ns.WriteAsync(hdr, ct).ConfigureAwait(false);
        await ns.FlushAsync(ct).ConfigureAwait(false);

        long lastSentSeq = -1;
        while (!ct.IsCancellationRequested)
        {
            var curSeq = Interlocked.Read(ref _frameSeq);
            var frame = _tabFrameJpeg;
            if (frame is { Length: > 0 } && curSeq != lastSentSeq)
            {
                lastSentSeq = curSeq;
                var partHdr = Encoding.ASCII.GetBytes(
                    $"--edframe\r\nContent-Type: image/jpeg\r\nContent-Length: {frame.Length}\r\n\r\n");
                await ns.WriteAsync(partHdr, ct).ConfigureAwait(false);
                await ns.WriteAsync(frame, ct).ConfigureAwait(false);
                await ns.WriteAsync("\r\n"u8.ToArray(), ct).ConfigureAwait(false);
                await ns.FlushAsync(ct).ConfigureAwait(false);
            }
            else
            {
                await Task.Delay(50, ct).ConfigureAwait(false);
            }
        }
    }

    private async Task ServeTabFrameAsync(NetworkStream ns, CancellationToken ct)
    {
        var frame = _tabFrameJpeg;
        if (frame is null || frame.Length == 0)
        {
            var err = Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
            await ns.WriteAsync(err, ct).ConfigureAwait(false);
            return;
        }
        var hdr = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 200 OK\r\nContent-Type: image/jpeg\r\nContent-Length: {frame.Length}\r\nCache-Control: no-store\r\nAccess-Control-Allow-Origin: *\r\nConnection: close\r\n\r\n");
        await ns.WriteAsync(hdr, ct).ConfigureAwait(false);
        await ns.WriteAsync(frame, ct).ConfigureAwait(false);
        await ns.FlushAsync(ct).ConfigureAwait(false);
    }

    private async Task ServeMiniPlayerHtmlAsync(NetworkStream ns, CancellationToken ct)
    {
        StreamConfig cfg;
        lock (_serverLock) cfg = _config;
        var safeTitle = WebUtility.HtmlEncode(cfg.Title);
        bool hasVideo = !string.IsNullOrWhiteSpace(cfg.UpstreamUrl);
        var isHls = cfg.UpstreamUrl.Contains(".m3u8", StringComparison.OrdinalIgnoreCase);
        var streamEndpoint = $"/stream?k={_token}";
        var mjpegEndpoint = $"/mjpeg?k={_token}";
        var mainTag = hasVideo
            ? $"<video id=\"v\" controls autoplay playsinline src=\"{streamEndpoint}\"></video>"
            : $"<img id=\"tabImg\" src=\"{mjpegEndpoint}\" style=\"max-width:100%;max-height:calc(100vh - 46px);object-fit:contain;\" />";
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
                {{mainTag}}
              </main>
              <script>
                const hasVideo = {{(hasVideo ? "true" : "false")}};
                const isHls = {{(isHls ? "true" : "false")}};
                if (hasVideo && isHls) {
                  const v = document.getElementById('v');
                  if (!v.canPlayType('application/vnd.apple.mpegurl')) {
                    const s = document.createElement('script');
                    s.src = 'https://cdn.jsdelivr.net/npm/hls.js@1/dist/hls.min.js';
                    s.onload = () => {
                      if (window.Hls && Hls.isSupported()) {
                        const h = new Hls(); h.loadSource('/stream?k={{_token}}'); h.attachMedia(v);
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

    public string LocalDirectPlayerUrl => Port > 0 ? $"http://127.0.0.1:{Port}/direct?k={_token}" : string.Empty;
    public string LocalStreamUrl => Port > 0 ? $"http://127.0.0.1:{Port}/stream?k={_token}" : string.Empty;

    public static string BuildDirectPlayerHtml(
        string streamUrl,
        string title,
        IReadOnlyList<string> candidateStreams,
        string? fallbackRelayUrl = null,
        bool forceHls = false,
        bool preferRelayFirst = false)
    {
        var safeTitle = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(title) ? "ED Browser Doğrudan Video Oynatıcı" : title);
        var currentUrl = streamUrl ?? string.Empty;
        var safeCurUrl = WebUtility.HtmlEncode(currentUrl);
        var hasVideo = !string.IsNullOrWhiteSpace(currentUrl);
        var urlJs = System.Text.Json.JsonSerializer.Serialize(currentUrl);
        var fbJs = System.Text.Json.JsonSerializer.Serialize(fallbackRelayUrl ?? string.Empty);
        var forceHlsJs = forceHls ? "true" : "false";
        var preferRelayJs = (preferRelayFirst && !string.IsNullOrWhiteSpace(fallbackRelayUrl)) ? "true" : "false";

        var optsSb = new StringBuilder();
        var list = candidateStreams.Count > 0 ? candidateStreams : (hasVideo ? new List<string> { currentUrl } : new List<string>());
        foreach (var sUrl in list)
        {
            var kind = StreamSnifferHelper.ClassifyStreamUrl(sUrl) ?? "Video";
            var label = sUrl.Length > 68 ? sUrl[..68] + "…" : sUrl;
            var sel = sUrl.Equals(currentUrl, StringComparison.OrdinalIgnoreCase) ? " selected" : "";
            optsSb.Append($"<option value=\"{WebUtility.HtmlEncode(sUrl)}\"{sel}>[{WebUtility.HtmlEncode(kind)}] {WebUtility.HtmlEncode(label)}</option>");
        }
        var optsHtml = optsSb.ToString();

        return $$"""
            <!DOCTYPE html>
            <html lang="tr">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width,initial-scale=1" />
              <title>▶ {{safeTitle}} — ED Browser Oynatıcı</title>
              <style>
                html,body{margin:0;padding:0;width:100%;height:100%;background:#05070c;color:#e2e8f0;overflow:hidden;font-family:system-ui,Segoe UI,sans-serif;display:flex;flex-direction:column;}
                #topbar{background:#0f1422;border-bottom:1px solid #1e293b;padding:8px 12px;display:flex;gap:8px;align-items:center;flex-wrap:wrap;z-index:20;}
                #urlBox{flex:1;min-width:200px;background:#171e30;color:#f1f5f9;border:1px solid #334155;border-radius:7px;padding:6px 10px;font-size:12.5px;outline:none;}
                #urlBox:focus{border-color:#38bdf8;}
                select.ctl{background:#171e30;color:#e2e8f0;border:1px solid #334155;border-radius:7px;padding:6px 8px;font-size:12px;max-width:280px;}
                .btn{background:#1e293b;color:#e2e8f0;border:1px solid #334155;border-radius:7px;padding:6px 11px;font-size:12px;font-weight:600;cursor:pointer;white-space:nowrap;}
                .btn:hover{background:#334155;border-color:#38bdf8;}
                .btn.pri{background:#38bdf8;color:#0b1120;border-color:#38bdf8;}
                .btn.pri:hover{background:#7dd3fc;}
                #stage{flex:1;position:relative;background:#000;display:flex;align-items:center;justify-content:center;overflow:hidden;}
                video{width:100%;height:100%;background:#000;outline:none;}
                #msg{position:absolute;bottom:22px;left:50%;transform:translateX(-50%);background:rgba(15,23,42,.92);color:#bae6fd;border:1px solid #38bdf8;padding:8px 16px;border-radius:8px;font-size:13px;display:none;z-index:30;}
              </style>
            </head>
            <body>
              <div id="topbar">
                <button id="backBtn" class="btn" title="Önceki siteye geri dön">← Siteye Dön</button>
                <select id="streamSel" class="ctl" title="Yakalanan Video Akışları">{{optsHtml}}</select>
                <input id="urlBox" type="text" value="{{safeCurUrl}}" placeholder="Doğrudan .m3u8 / .m3u / .mp4 / .webm video adresi yapıştır..." />
                <button id="playBtn" class="btn pri">▶ Oynat</button>
                <button id="copyBtn" class="btn" title="Akış adresini kopyala (VLC / PotPlayer)">📋 Kopyala</button>
                <select id="qual" class="ctl" style="display:none" title="Video Kalitesi"><option value="-1">Kalite: Otomatik</option></select>
                <select id="spd" class="ctl" title="Oynatma Hızı">
                  <option value="0.5">0.5x</option>
                  <option value="0.75">0.75x</option>
                  <option value="1" selected>1.0x</option>
                  <option value="1.25">1.25x</option>
                  <option value="1.5">1.5x</option>
                  <option value="2">2.0x</option>
                </select>
                <button id="pip" class="btn" title="Pencere İçinde Pencere">PiP</button>
                <button id="fs" class="btn" title="Tam Ekran (F)">⛶ Tam Ekran</button>
              </div>
              <div id="stage">
                <video id="v" controls autoplay playsinline></video>
                <div id="msg"></div>
              </div>
              <script>
                const v = document.getElementById('v');
                const msg = document.getElementById('msg');
                const sel = document.getElementById('streamSel');
                const box = document.getElementById('urlBox');
                const qual = document.getElementById('qual');
                const initialUrl = {{urlJs}};
                const fallbackUrl = {{fbJs}};
                const forceHlsInitial = {{forceHlsJs}};
                const preferRelay = {{preferRelayJs}};
                let activeHls = null;
                function showMsg(t, ms){ msg.textContent = t; msg.style.display = 'block'; if (ms) setTimeout(() => { msg.style.display = 'none'; }, ms); }
                function loadStream(u, altUrl, isHlsOverride) {
                  try { if (activeHls) { activeHls.destroy(); activeHls = null; } } catch(_) {}
                  qual.style.display = 'none';
                  if (!u || !/^https?:\/\//i.test(u)) { showMsg('Yukarıya bir .m3u8 / .m3u / .mp4 adresi yapıştırıp ▶ Oynat tıkla.', 0); return; }
                  const isHls = !!isHlsOverride || /\.m3u8(\?|$|#)/i.test(u) || /\.m3u(\?|$|#)/i.test(u);
                  if (!isHls) {
                    v.onerror = () => {
                      if (altUrl) {
                        showMsg('Alternatif akış yolu deneniyor…', 2000);
                        loadStream(altUrl, '', isHlsOverride);
                      } else {
                        const code = v.error ? v.error.code : 0;
                        showMsg('Video oynatılamadı (kod ' + code + '). Farklı akış veya 📋 Kopyala ile harici oynatıcı deneyin.', 0);
                      }
                    };
                    v.src = u;
                    v.play().catch(()=>{});
                    return;
                  }
                  if (v.canPlayType('application/vnd.apple.mpegurl')) { v.src = u; v.play().catch(()=>{}); return; }
                  const startHls = () => {
                    if (!window.Hls || !Hls.isSupported()) { v.src = u; return; }
                    const h = new Hls({ enableWorker: true, lowLatencyMode: false });
                    activeHls = h;
                    h.loadSource(u);
                    h.attachMedia(v);
                    h.on(Hls.Events.MANIFEST_PARSED, () => {
                      if (h.levels && h.levels.length > 1 && qual) {
                        qual.innerHTML = '<option value="-1">Kalite: Otomatik</option>';
                        h.levels.forEach((lv, idx) => {
                          const o = document.createElement('option');
                          o.value = String(idx);
                          o.textContent = 'Kalite: ' + (lv.height ? (lv.height + 'p') : (Math.round((lv.bitrate || 0) / 1000) + ' kbps'));
                          qual.appendChild(o);
                        });
                        qual.style.display = 'inline-block';
                        qual.onchange = () => { h.currentLevel = parseInt(qual.value, 10); };
                      }
                      v.play().catch(()=>{});
                    });
                    h.on(Hls.Events.ERROR, (_, d) => {
                      if (d && d.fatal) {
                        if (altUrl) {
                          showMsg('Alternatif HLS akışı deneniyor…', 2000);
                          loadStream(altUrl, '', true);
                        } else {
                          showMsg('HLS akış hatası: ' + (d.details || 'hata'), 0);
                        }
                      }
                    });
                  };
                  if (window.Hls) startHls();
                  else {
                    const s = document.createElement('script');
                    s.src = 'https://cdn.jsdelivr.net/npm/hls.js@1/dist/hls.min.js';
                    s.onload = startHls;
                    s.onerror = () => { if (altUrl) loadStream(altUrl, '', true); else v.src = u; };
                    document.head.appendChild(s);
                  }
                }
                document.getElementById('backBtn').onclick = () => {
                  try {
                    if (window.chrome && window.chrome.webview) {
                      window.chrome.webview.postMessage(JSON.stringify({ type: 'ed-direct-back' }));
                      return;
                    }
                  } catch(_) {}
                  history.back();
                };
                if (sel && sel.options.length === 0) sel.style.display = 'none';
                sel.onchange = () => { box.value = sel.value; loadStream(sel.value, '', false); };
                document.getElementById('playBtn').onclick = () => loadStream((box.value || '').trim(), '', false);
                box.addEventListener('keydown', e => { if (e.key === 'Enter') loadStream((box.value || '').trim(), '', false); });
                document.getElementById('copyBtn').onclick = () => {
                  const u = (box.value || '').trim();
                  if (u && navigator.clipboard) navigator.clipboard.writeText(u).then(() => showMsg('Akış adresi panoya kopyalandı!', 2200));
                };
                document.getElementById('spd').onchange = e => { v.playbackRate = parseFloat(e.target.value) || 1; };
                document.getElementById('pip').onclick = () => { if (document.pictureInPictureElement) document.exitPictureInPicture(); else if (v.requestPictureInPicture) v.requestPictureInPicture().catch(()=>{}); };
                document.getElementById('fs').onclick = () => { if (document.fullscreenElement) document.exitFullscreen(); else v.requestFullscreen().catch(()=>{}); };
                v.ondblclick = () => { if (document.fullscreenElement) document.exitFullscreen(); else v.requestFullscreen().catch(()=>{}); };
                document.addEventListener('keydown', e => {
                  if (document.activeElement === box) return;
                  if (e.code === 'Space') { e.preventDefault(); v.paused ? v.play() : v.pause(); }
                  else if (e.code === 'ArrowRight') { v.currentTime = Math.min(v.duration || 1e9, v.currentTime + 10); }
                  else if (e.code === 'ArrowLeft') { v.currentTime = Math.max(0, v.currentTime - 10); }
                  else if (e.key === 'f' || e.key === 'F') { if (document.fullscreenElement) document.exitFullscreen(); else v.requestFullscreen().catch(()=>{}); }
                  else if (e.key === 'm' || e.key === 'M') { v.muted = !v.muted; }
                });
                if (preferRelay && fallbackUrl) {
                  loadStream(fallbackUrl, initialUrl, forceHlsInitial);
                } else {
                  loadStream(initialUrl, fallbackUrl, forceHlsInitial);
                }
              </script>
            </body>
            </html>
            """;
    }

    private async Task ServeDirectPlayerHtmlAsync(NetworkStream ns, CancellationToken ct)
    {
        StreamConfig cfg;
        lock (_serverLock) cfg = _config;
        var html = BuildDirectPlayerHtml(cfg.UpstreamUrl, cfg.Title, cfg.CandidateStreams, $"/stream?k={_token}");
        var body = Encoding.UTF8.GetBytes(html);
        var hdr = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
        await ns.WriteAsync(hdr, ct).ConfigureAwait(false);
        await ns.WriteAsync(body, ct).ConfigureAwait(false);
        await ns.FlushAsync(ct).ConfigureAwait(false);
    }

    private async Task ServeStreamRelayAsync(NetworkStream ns, bool headOnly, string? rangeHeader, CancellationToken ct, string? explicitTargetUrl = null)
    {
        StreamConfig cfg;
        lock (_serverLock) cfg = _config;
        var targetUrl = string.IsNullOrWhiteSpace(explicitTargetUrl) ? cfg.UpstreamUrl : explicitTargetUrl;
        if (string.IsNullOrWhiteSpace(targetUrl) ||
            !Uri.TryCreate(targetUrl, UriKind.Absolute, out var targetUri) ||
            IsBlockedRelayTarget(targetUri))
        {
            var err = Encoding.ASCII.GetBytes("HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
            await ns.WriteAsync(err, ct).ConfigureAwait(false);
            return;
        }

        using var http = StreamSnifferHelper.CreateDohHttpClient(TimeSpan.FromMinutes(30));
        using var req = new HttpRequestMessage(headOnly ? HttpMethod.Head : HttpMethod.Get, targetUri);
        req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0.0.0 Safari/537.36");
        if (!string.IsNullOrWhiteSpace(cfg.Referer) && Uri.TryCreate(cfg.Referer, UriKind.Absolute, out var refUri))
        {
            req.Headers.Referrer = refUri;
            req.Headers.TryAddWithoutValidation("Origin", $"{refUri.Scheme}://{refUri.Authority}");
            if (!string.IsNullOrWhiteSpace(cfg.CookieHeader) && HostsShareRegistrableScope(targetUri.Host, refUri.Host))
                req.Headers.TryAddWithoutValidation("Cookie", cfg.CookieHeader);
        }
        if (!string.IsNullOrWhiteSpace(rangeHeader))
            req.Headers.TryAddWithoutValidation("Range", SanitizeHeaderValue(rangeHeader));

        using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        var contentType = SanitizeHeaderValue(resp.Content.Headers.ContentType?.ToString() ?? MediaCastService.InferMimeType(targetUrl));
        if (string.IsNullOrEmpty(contentType) || contentType.Contains("octet-stream", StringComparison.OrdinalIgnoreCase))
            contentType = MediaCastService.InferMimeType(targetUrl);
        bool isM3u8 = !headOnly && resp.IsSuccessStatusCode &&
                      (contentType.Contains("mpegurl", StringComparison.OrdinalIgnoreCase) ||
                       targetUrl.Contains(".m3u8", StringComparison.OrdinalIgnoreCase));

        if (isM3u8)
        {
            var rawPlaylist = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var rewritten = RewriteHlsPlaylist(rawPlaylist, resp.RequestMessage?.RequestUri ?? targetUri, _token);
            var bytes = Encoding.UTF8.GetBytes(rewritten);
            var hdr = Encoding.ASCII.GetBytes(
                $"HTTP/1.1 200 OK\r\nContent-Type: application/vnd.apple.mpegurl; charset=utf-8\r\nContent-Length: {bytes.Length}\r\nAccess-Control-Allow-Origin: *\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
            await ns.WriteAsync(hdr, ct).ConfigureAwait(false);
            await ns.WriteAsync(bytes, ct).ConfigureAwait(false);
            await ns.FlushAsync(ct).ConfigureAwait(false);
            return;
        }

        var reason = SanitizeHeaderValue(resp.ReasonPhrase);
        if (string.IsNullOrEmpty(reason)) reason = "OK";
        var sb = new StringBuilder();
        sb.Append($"HTTP/1.1 {(int)resp.StatusCode} {reason}\r\n");
        sb.Append($"Content-Type: {contentType}\r\n");
        sb.Append("Accept-Ranges: bytes\r\n");
        sb.Append("Access-Control-Allow-Origin: *\r\n");
        if (resp.Content.Headers.ContentLength is long cl)
            sb.Append($"Content-Length: {cl}\r\n");
        if (resp.Content.Headers.ContentRange is not null)
            sb.Append($"Content-Range: {SanitizeHeaderValue(resp.Content.Headers.ContentRange.ToString())}\r\n");
        sb.Append("Connection: close\r\n\r\n");

        await ns.WriteAsync(Encoding.ASCII.GetBytes(sb.ToString()), ct).ConfigureAwait(false);
        if (!headOnly)
        {
            await using var upStream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await upStream.CopyToAsync(ns, 65536, ct).ConfigureAwait(false);
        }
        await ns.FlushAsync(ct).ConfigureAwait(false);
    }

    private static string? ExtractQueryParam(string path, string key)
    {
        int q = path.IndexOf('?');
        if (q < 0) return null;
        var qs = path[(q + 1)..];
        foreach (var part in qs.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0) continue;
            if (part[..eq].Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                try { return Uri.UnescapeDataString(part[(eq + 1)..]); }
                catch { return part[(eq + 1)..]; }
            }
        }
        return null;
    }

    private static string SanitizeHeaderValue(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return value.Replace("\r", string.Empty, StringComparison.Ordinal)
                    .Replace("\n", string.Empty, StringComparison.Ordinal)
                    .Trim();
    }

    private static bool IsBlockedRelayTarget(Uri uri)
    {
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            return true;
        var host = uri.Host;
        if (string.IsNullOrWhiteSpace(host)) return true;
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase))
            return true;
        if (IPAddress.TryParse(host, out var ip))
            return IsPrivateOrLoopbackIp(ip);
        return false;
    }

    private static bool IsPrivateOrLoopbackIp(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.IPv6Loopback))
            return true;
        if (ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();
        var bytes = ip.GetAddressBytes();
        if (bytes.Length == 4)
        {
            return bytes[0] == 10 ||
                   bytes[0] == 127 ||
                   bytes[0] == 0 ||
                   (bytes[0] == 169 && bytes[1] == 254) ||
                   (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
                   (bytes[0] == 192 && bytes[1] == 168) ||
                   (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127);
        }
        return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || (bytes.Length == 16 && (bytes[0] & 0xFE) == 0xFC);
    }

    private static bool HostsShareRegistrableScope(string a, string b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        if (a.Equals(b, StringComparison.OrdinalIgnoreCase)) return true;
        var pa = a.Split('.');
        var pb = b.Split('.');
        if (pa.Length < 2 || pb.Length < 2) return false;
        return pa[^1].Equals(pb[^1], StringComparison.OrdinalIgnoreCase) &&
               pa[^2].Equals(pb[^2], StringComparison.OrdinalIgnoreCase);
    }

    public static string RewriteHlsPlaylist(string content, Uri baseUri, string? token = null)
    {
        var tokenPrefix = string.IsNullOrEmpty(token) ? string.Empty : $"k={Uri.EscapeDataString(token)}&";
        var sb = new StringBuilder(content.Length + 512);
        using var sr = new StringReader(content);
        string? line;
        while ((line = sr.ReadLine()) is not null)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                sb.AppendLine();
                continue;
            }
            if (trimmed.StartsWith("#", StringComparison.Ordinal))
            {
                // Rewrite URI="..." inside #EXT-X-KEY / #EXT-X-MEDIA / #EXT-X-MAP
                var rewrittenTag = System.Text.RegularExpressions.Regex.Replace(
                    line,
                    @"URI=""([^""]+)""",
                    m =>
                    {
                        var abs = Uri.TryCreate(baseUri, m.Groups[1].Value, out var u) ? u.AbsoluteUri : m.Groups[1].Value;
                        return $"URI=\"/proxy?{tokenPrefix}u={Uri.EscapeDataString(abs)}\"";
                    });
                sb.AppendLine(rewrittenTag);
            }
            else
            {
                var abs = Uri.TryCreate(baseUri, trimmed, out var u) ? u.AbsoluteUri : trimmed;
                sb.AppendLine($"/proxy?{tokenPrefix}u={Uri.EscapeDataString(abs)}");
            }
        }
        return sb.ToString();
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

public sealed record StreamProbeInfo(
    string Url,
    string Kind,
    double? DurationSeconds,
    string QualityLabel,
    bool IsLive,
    bool IsLikelyAd,
    long? ContentLengthBytes)
{
    public bool IsShortAdClip =>
        IsLikelyAd ||
        (!IsLive && DurationSeconds is > 0 and < 120.0) ||
        (!IsLive && DurationSeconds is null && ContentLengthBytes is > 0 and < 2_000_000 &&
         !Kind.Contains("M3U", StringComparison.OrdinalIgnoreCase));

    public string FormatDuration()
    {
        if (IsLive) return "CANLI";
        if (DurationSeconds is not > 0) return string.Empty;
        var ts = TimeSpan.FromSeconds(DurationSeconds.Value);
        return ts.TotalHours >= 1 ? ts.ToString(@"h\:mm\:ss") : ts.ToString(@"m\:ss");
    }
}

/// <summary>
/// Stream classifier &amp; duration/quality prober inspired by DizdarTvBrowser's StreamSniffer —
/// detects playable HLS (.m3u8), IPTV (.m3u), DASH (.mpd), MP4, WebM, MKV streams, parses
/// M3U8 #EXTINF / RESOLUTION and MP4 mvhd duration atoms to filter out short (&lt;2 min) ad clips.
/// </summary>
public static class StreamSnifferHelper
{
    private sealed record CacheEntry<T>(T Value, DateTimeOffset ExpiresUtc);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, CacheEntry<StreamProbeInfo>> _probeCache =
        new(StringComparer.OrdinalIgnoreCase);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, CacheEntry<IPAddress[]>> _dohCache =
        new(StringComparer.OrdinalIgnoreCase);

    private static readonly HttpClient _sharedDohLookupClient = new() { Timeout = TimeSpan.FromSeconds(3) };

    private static readonly SocketsHttpHandler _sharedDohSocketsHandler = new()
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        ConnectCallback = async (ctx, ct) =>
        {
            var host = ctx.DnsEndPoint.Host;
            IPAddress[]? ips = null;
            if (IPAddress.TryParse(host, out var literal))
            {
                ips = new[] { literal };
            }
            else if (_dohCache.TryGetValue(host, out var cached) && cached.ExpiresUtc > DateTimeOffset.UtcNow)
            {
                ips = cached.Value;
            }
            else
            {
                ips = await ResolveVia1111DoHAsync(host, ct).ConfigureAwait(false);
                if (ips is { Length: > 0 })
                {
                    if (_dohCache.Count > 512) _dohCache.Clear();
                    _dohCache[host] = new CacheEntry<IPAddress[]>(ips, DateTimeOffset.UtcNow.AddMinutes(10));
                }
            }

            if (ips is null || ips.Length == 0)
                ips = await Dns.GetHostAddressesAsync(host, ct).ConfigureAwait(false);

            var sock = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await sock.ConnectAsync(ips, ctx.DnsEndPoint.Port, ct).ConfigureAwait(false);
                return new NetworkStream(sock, ownsSocket: true);
            }
            catch
            {
                sock.Dispose();
                throw;
            }
        }
    };

    /// <summary>
    /// Creates an HttpClient backed by a shared pooled SocketsHttpHandler that resolves hostnames
    /// via Cloudflare 1.1.1.1 DoH first before falling back to system DNS.
    /// </summary>
    public static HttpClient CreateDohHttpClient(TimeSpan timeout)
        => new(_sharedDohSocketsHandler, disposeHandler: false) { Timeout = timeout };

    private static async Task<IPAddress[]?> ResolveVia1111DoHAsync(string host, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://1.1.1.1/dns-query?name={Uri.EscapeDataString(host)}&type=A");
            req.Headers.TryAddWithoutValidation("Accept", "application/dns-json");
            using var resp = await _sharedDohLookupClient.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("Answer", out var ans) || ans.ValueKind != System.Text.Json.JsonValueKind.Array)
                return null;
            var list = new List<IPAddress>();
            foreach (var item in ans.EnumerateArray())
            {
                if (item.TryGetProperty("type", out var tp) && tp.GetInt32() == 1 &&
                    item.TryGetProperty("data", out var d) && IPAddress.TryParse(d.GetString(), out var ip))
                    list.Add(ip);
            }
            return list.Count > 0 ? list.ToArray() : null;
        }
        catch
        {
            return null;
        }
    }

    private static readonly string[] AdVideoUrlMarkers =
    {
        "vast", "vpaid", "preroll", "pre-roll", "midroll", "mid-roll", "ad_video", "advideo",
        "/ads/", "/ad/", "doubleclick", "googlesyndication", "exoclick", "tsyndicate",
        "trafficjunky", "juicyads", "adsterra", "hilltopads", "realsrv", "magsrv", "bidgear",
        "popads", "popcash", "monetag", "clickadu", "admaven", "bumper", "sponsor",
        "banner", "promo_", "/promo/", "bet365", "1xbet", "bahis", "casino"
    };

    public static bool IsLikelyAdVideoUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        var low = url.ToLowerInvariant();
        foreach (var m in AdVideoUrlMarkers)
        {
            if (low.Contains(m, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    public static string ExtractQualityLabelFromUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return string.Empty;
        var m = System.Text.RegularExpressions.Regex.Match(url, @"(?<![0-9])(2160|1440|1080|720|480|360|240)p(?![a-z0-9])", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (m.Success) return m.Groups[1].Value + "p";
        if (System.Text.RegularExpressions.Regex.IsMatch(url, @"(?<![a-z0-9])(4k|uhd)(?![a-z0-9])", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            return "4K";
        if (System.Text.RegularExpressions.Regex.IsMatch(url, @"(?<![a-z0-9])fhd(?![a-z0-9])", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            return "1080p";
        return string.Empty;
    }

    public static string? ClassifyStreamUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return null;

        var lower = url.ToLowerInvariant();
        var cleanPath = lower.Split('?', '#')[0];
        if (cleanPath.EndsWith(".js") || cleanPath.EndsWith(".css") || cleanPath.EndsWith(".png") ||
            cleanPath.EndsWith(".jpg") || cleanPath.EndsWith(".jpeg") || cleanPath.EndsWith(".webp") ||
            cleanPath.EndsWith(".svg") || cleanPath.EndsWith(".woff2") || cleanPath.EndsWith(".ico") ||
            cleanPath.EndsWith(".gif"))
            return null;

        if (cleanPath.EndsWith(".m3u8") || lower.Contains(".m3u8?") || lower.Contains("master.m3u8") || lower.Contains("playlist.m3u8"))
            return "HLS (M3U8)";
        if (cleanPath.EndsWith(".m3u") || lower.Contains(".m3u?") || lower.Contains("type=m3u"))
            return "IPTV (M3U)";
        if (cleanPath.EndsWith(".mpd") || lower.Contains(".mpd?"))
            return "DASH (MPD)";
        if (cleanPath.EndsWith(".mp4") || lower.Contains(".mp4?"))
            return "MP4 Video";
        if (cleanPath.EndsWith(".mkv") || cleanPath.EndsWith(".webm"))
            return "Video";
        return null;
    }

    public static (double? DurationSeconds, List<string> Qualities, bool IsLive, string? FirstSubPlaylist) ParseM3u8Info(string content, Uri? baseUri = null)
    {
        double totalSec = 0;
        int extInfCount = 0;
        bool hasEndList = false;
        bool isMaster = false;
        var heights = new HashSet<int>();
        string? firstSub = null;
        bool nextIsSub = false;

        using var sr = new StringReader(content ?? string.Empty);
        string? raw;
        while ((raw = sr.ReadLine()) is not null)
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("#EXT-X-ENDLIST", StringComparison.OrdinalIgnoreCase))
            {
                hasEndList = true;
            }
            else if (line.StartsWith("#EXT-X-STREAM-INF:", StringComparison.OrdinalIgnoreCase))
            {
                isMaster = true;
                nextIsSub = true;
                var rm = System.Text.RegularExpressions.Regex.Match(line, @"RESOLUTION=\d+x(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (rm.Success && int.TryParse(rm.Groups[1].Value, out int h) && h >= 144)
                    heights.Add(h);
            }
            else if (line.StartsWith("#EXTINF:", StringComparison.OrdinalIgnoreCase))
            {
                var numPart = line[8..].Split(',')[0].Trim();
                if (double.TryParse(numPart, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double sec) && sec > 0)
                {
                    totalSec += sec;
                    extInfCount++;
                }
            }
            else if (!line.StartsWith("#", StringComparison.Ordinal) && nextIsSub)
            {
                nextIsSub = false;
                if (firstSub is null)
                    firstSub = (baseUri is not null && Uri.TryCreate(baseUri, line, out var u)) ? u.AbsoluteUri : line;
            }
        }

        var quals = heights.OrderByDescending(h => h).Select(h => $"{h}p").ToList();
        double? dur = extInfCount > 0 ? totalSec : null;
        bool isLive = !isMaster && extInfCount > 0 && !hasEndList && totalSec < 120.0;
        return (dur, quals, isLive, firstSub);
    }

    /// <summary>
    /// Parses exact MP4 duration in seconds from the standard ISO BMFF `mvhd` atom (v0 or v1).
    /// </summary>
    public static double? TryParseMp4DurationSeconds(byte[] data)
    {
        if (data is null || data.Length < 36) return null;
        for (int i = 4; i <= data.Length - 28; i++)
        {
            if (data[i] == (byte)'m' && data[i + 1] == (byte)'v' && data[i + 2] == (byte)'h' && data[i + 3] == (byte)'d')
            {
                uint boxSize = ReadUInt32BE(data, i - 4);
                if (boxSize != 0 && boxSize != 1 && (boxSize < 100 || boxSize > 256))
                    continue;
                int pos = i + 4;
                if (pos + 24 > data.Length) return null;
                byte version = data[pos];
                if (data[pos + 1] != 0 || data[pos + 2] != 0 || data[pos + 3] != 0)
                    continue;
                if (version == 0)
                {
                    if (pos + 20 > data.Length) return null;
                    uint timescale = ReadUInt32BE(data, pos + 12);
                    uint duration = ReadUInt32BE(data, pos + 16);
                    if (timescale > 0 && duration > 0 && duration != uint.MaxValue)
                        return (double)duration / timescale;
                }
                else if (version == 1)
                {
                    if (pos + 32 > data.Length) return null;
                    uint timescale = ReadUInt32BE(data, pos + 20);
                    ulong duration = ReadUInt64BE(data, pos + 24);
                    if (timescale > 0 && duration > 0 && duration != ulong.MaxValue)
                        return (double)duration / timescale;
                }
            }
        }
        return null;
    }

    private static uint ReadUInt32BE(byte[] b, int o) =>
        ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];

    private static ulong ReadUInt64BE(byte[] b, int o) =>
        ((ulong)ReadUInt32BE(b, o) << 32) | ReadUInt32BE(b, o + 4);

    public static async Task<StreamProbeInfo> ProbeStreamInfoAsync(string url, string? referer = null, CancellationToken ct = default)
    {
        if (_probeCache.TryGetValue(url, out var cached) && cached.ExpiresUtc > DateTimeOffset.UtcNow)
            return cached.Value;

        var kind = ClassifyStreamUrl(url) ?? "Video";
        bool likelyAd = IsLikelyAdVideoUrl(url);
        var urlQual = ExtractQualityLabelFromUrl(url);

        if (likelyAd)
        {
            var adInfo = new StreamProbeInfo(url, kind, null, urlQual, false, true, null);
            if (_probeCache.Count > 512) _probeCache.Clear();
            _probeCache[url] = new CacheEntry<StreamProbeInfo>(adInfo, DateTimeOffset.UtcNow.AddMinutes(30));
            return adInfo;
        }

        double? durationSec = null;
        string qualLabel = urlQual;
        bool isLive = false;
        long? contentLen = null;

        try
        {
            using var http = CreateDohHttpClient(TimeSpan.FromSeconds(4));
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0.0.0 Safari/537.36");
            if (!string.IsNullOrWhiteSpace(referer) && Uri.TryCreate(referer, UriKind.Absolute, out var refUri))
                req.Headers.Referrer = refUri;

            bool isHls = kind.Contains("M3U", StringComparison.OrdinalIgnoreCase);
            if (!isHls)
                req.Headers.TryAddWithoutValidation("Range", "bytes=0-65535");

            using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode)
            {
                if (resp.Content.Headers.ContentRange?.Length is long totalLen)
                    contentLen = totalLen;
                else if (resp.Content.Headers.ContentLength is long cl)
                    contentLen = cl;

                var ctHeader = resp.Content.Headers.ContentType?.ToString() ?? string.Empty;
                if (isHls || ctHeader.Contains("mpegurl", StringComparison.OrdinalIgnoreCase))
                {
                    var text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    var baseUri = resp.RequestMessage?.RequestUri ?? new Uri(url);
                    var parsed = ParseM3u8Info(text, baseUri);
                    durationSec = parsed.DurationSeconds;
                    isLive = parsed.IsLive;
                    if (parsed.Qualities.Count > 0)
                        qualLabel = string.Join("/", parsed.Qualities.Take(3));

                    if (durationSec is null && !string.IsNullOrWhiteSpace(parsed.FirstSubPlaylist))
                    {
                        using var subReq = new HttpRequestMessage(HttpMethod.Get, parsed.FirstSubPlaylist);
                        subReq.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0.0.0 Safari/537.36");
                        if (!string.IsNullOrWhiteSpace(referer) && Uri.TryCreate(referer, UriKind.Absolute, out var refUri2))
                            subReq.Headers.Referrer = refUri2;
                        using var subResp = await http.SendAsync(subReq, ct).ConfigureAwait(false);
                        if (subResp.IsSuccessStatusCode)
                        {
                            var subText = await subResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                            var subParsed = ParseM3u8Info(subText, subResp.RequestMessage?.RequestUri);
                            durationSec = subParsed.DurationSeconds;
                            isLive = subParsed.IsLive;
                        }
                    }
                }
                else
                {
                    await using var s = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                    var buf = new byte[65536];
                    int totalRead = 0;
                    while (totalRead < buf.Length)
                    {
                        int n = await s.ReadAsync(buf.AsMemory(totalRead, buf.Length - totalRead), ct).ConfigureAwait(false);
                        if (n <= 0) break;
                        totalRead += n;
                    }
                    if (totalRead >= 36)
                    {
                        var slice = totalRead == buf.Length ? buf : buf[..totalRead];
                        durationSec = TryParseMp4DurationSeconds(slice);
                    }
                    if (durationSec is null && contentLen is > 131072)
                    {
                        long tailStart = contentLen.Value - 65536;
                        using var tailReq = new HttpRequestMessage(HttpMethod.Get, url);
                        tailReq.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0.0.0 Safari/537.36");
                        if (!string.IsNullOrWhiteSpace(referer) && Uri.TryCreate(referer, UriKind.Absolute, out var refUri3))
                            tailReq.Headers.Referrer = refUri3;
                        tailReq.Headers.TryAddWithoutValidation("Range", $"bytes={tailStart}-{contentLen.Value - 1}");
                        using var tailResp = await http.SendAsync(tailReq, ct).ConfigureAwait(false);
                        if (tailResp.IsSuccessStatusCode)
                        {
                            var tailBytes = await tailResp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
                            durationSec = TryParseMp4DurationSeconds(tailBytes);
                        }
                    }
                }
            }
        }
        catch { }

        var result = new StreamProbeInfo(url, kind, durationSec, qualLabel, isLive, likelyAd, contentLen);
        if (_probeCache.Count > 512) _probeCache.Clear();
        _probeCache[url] = new CacheEntry<StreamProbeInfo>(result, DateTimeOffset.UtcNow.AddMinutes(30));
        return result;
    }
}
