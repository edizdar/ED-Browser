# 📋 ED Browser — Sürüm Notları

---

## v5.4.6 — Kategorize Sağ Tık Menüsü & Kapsamlı Güvenlik / Hata Kontrolü Sertleştirmesi
- 📂 **Kategorilere Ayrılmış Sade Sağ Tık Menüsü (`UI/BrowserTab.cs`):**
  - Uzun sağ tık menüsü düzenli alt menülere toplandı: **`Bağlantı İşlemleri ▸`**, **`Görsel İşlemleri ▸`**, **`Video İşlemleri ▸`**, **`Kaydet & Dışa Aktar ▸`**, **`Çevir ▸`**, **`Paylaş & Görünüm ▸`** ve **`Sayfa & Geliştirici ▸`**.
  - En sık kullanılan bağlamsal işlemler (`Bağlantıyı Yeni Sekmede Aç`, `Resmi Farklı Kaydet…`, `Videoyu Farklı Kaydet…`, `Geri / İleri / Yenile`) doğrudan üst menüde tutuldu.
- 🛡️ **Kapsamlı Güvenlik, Kararlılık & Bellek Denetimi (`hata-kontrolu`):**
  - **`LocalLanCastServer` Sertleştirmesi (`Services/MediaCastService.cs`):** Oturum bazlı rastgele `k=` token doğrulaması, `_directPlayerServer` için `127.0.0.1` loopback bağlama, özel/yerel IP SSRF engellemesi, çerezlerin yalnızca aynı domain kapsamına gönderilmesi, HTTP yanıt başlığı `\r\n` temizliği ve thread-safe `StreamConfig` kilidi.
  - **Akış & DoH Önbelleği + MP4 `mvhd` (`Services/MediaCastService.cs`):** Paylaşılan havuzlu `SocketsHttpHandler` ile soket sızıntısı önlendi; DoH ve stream probe önbellekleri TTL/boyut sınırlı hale getirildi; MP4 `mvhd` süre ayrıştırıcısı atom boyutu ve flag doğrulamasıyla sıkılaştırıldı.
  - **Proxy, Kaldırıcı, AdBlock & DoH Düzeltmeleri:** `ProxyService` CLI argüman enjeksiyonu ve proxy IP/port doğrulaması; `SetupForm` PowerShell ortam değişkeni tabanlı güvenli kaldırma temizliği; `AdBlockerService` `tiktok.com/i18n/pixel` yol kuralı; `VpnPrivacyPopup` DoH kapatma kalıcılığı.
  - **UI & Bellek Sızıntısı Giderimi (`UI/MainForm.cs`, `UI/BrowserTab.cs`):** `SafeUiInvoke` ile form kapanışı yarış durumu koruması, Dikey Sekme (`UseVerticalTabs`) tam ekran çıkışında doğru geri yükleme, kontrol/GDI/olay dinleyicisi temizliği ve `InferSaveFileName` yol geçişi/Windows ayrılmış ad koruması.

---

## v5.4.5 — Chrome Tarzı Sağ Tık "Farklı Kaydet…" (Video, Ses, Fotoğraf, Bağlantı & Belge)
- 💾 **Tam Kapsamlı Sağ Tık "Farklı Kaydet…" Menüsü (`UI/BrowserTab.cs`):**
  - **Video:** **`Videoyu Farklı Kaydet…`** (ve `Videoyu Yeni Sekmede Aç`; `<video>` `blob:` veya boşsa yakalanan medya akışını otomatik kullanır).
  - **Ses:** **`Sesi Farklı Kaydet…`** ve **`Ses Adresini Kopyala`**.
  - **Fotoğraf:** **`Resmi Farklı Kaydet…`** (`data:image/...;base64` inline görseller dahil).
  - **Bağlantı / Belge:** **`Bağlantıyı Farklı Kaydet…`** (PDF, DOCX, ZIP, MP4, HTML veya herhangi bir hedef dosya).
  - **Doğrudan Dosya Sekmesi:** Açık sekme doğrudan `.pdf`, `.mp4`, `.jpg`, `.zip` vb. bir dosya ise **`Farklı Kaydet… (Dosya / Medya)`** seçeneği çıkar.
  - Tüm indirmeler `1.1.1.1` DoH + tarayıcı çerezleri + gerçek `Referer` başlığıyla doğrudan diske akıtılır (`Content-Disposition` / MIME uzantı tanıma) ve İndirilenler panelinde canlı ilerleme gösterir.

---

## v5.4.4 — Gerçek `<iframe>` `Referer` & `Content-Type` Yakalama, CSP'siz Aynı Sekme Oynatıcı & CORS `OPTIONS`
- 🎬 **"Doğrudan Akış Engellendi" Kesin Çözümü (`UI/BrowserTab.cs`, `Services/MediaCastService.cs`, `UI/MainForm.cs`):**
  - Gömülü `<iframe>` oynatıcılardan yakalanan video akışlarının **gerçek `Referer` başlığı** (`e.Request.Headers.GetHeader("Referer")`) ve uzantısız HLS akışlarının **`Content-Type` (`isHls`)** bilgisi artık akış başına kaydedilir.
  - Oynatıcı artık sitenin HTTPS `Content-Security-Policy` / `upgrade-insecure-requests` kısıtlamasına takılmadan temiz aynı sekmede (`NavigateToString`) açılır, adres çubuğunda `127.0.0.1` yerine **gerçek `https://...` video adresini** gösterir ve **`← Siteye Dön`** ile orijinal sayfaya tek tıkla döner.
  - `LocalLanCastServer` içine `OPTIONS` CORS preflight (`204 No Content`) ve `application/octet-stream` MIME düzeltmesi eklendi.

---

## v5.4.3 — Sıfır `127.0.0.1` Yönlendirmesi, Sayfa İçi Doğrudan IPTV Oynatıcı & `1.1.1.1` DoH Yedek Aktarım
- ▶️ **Gerçek Doğrudan Video Oynatma (`UI/BrowserTab.cs`, `UI/MainForm.cs`):**
  - Artık **`▶ Aynı Pencerede`** tıklandığında `http://127.0.0.1:<port>/direct` adresine yönlendirme yapılmaz; video doğrudan bulunduğun sekmenin içinde tam ekran sinema katmanı (`#ed-direct-cinema`) olarak **gerçek video URL'sini doğrudan** oynatır (WebView2'nin `1.1.1.1` DoH, çerezleri ve `Referer` bilgisini birebir kullanır). **`← Siteye Dön`** ile 0 ms'de sayfaya dönülür.
  - **`+Sekme`** seçildiğinde `.mp4`/`.webm` videolar doğrudan kendi gerçek URL'sinde açılır; `.m3u8` yayınları ise `127.0.0.1` göstermeden adres çubuğunda gerçek akış adresini sergiler.
- 🌐 **`1.1.1.1` DoH + Çerez Destekli Yedek Aktarım (`Services/MediaCastService.cs`):**
  - Doğrudan oynatma CORS/Referer engeline takılırsa arka planda otomatik olarak `1.1.1.1` DoH çözümlemeli ve tarayıcı çerezlerini (`CookieManager`) aktaran yedek akış devreye girer.

---

## v5.4.2 — Video Kalite Seçici (`1080p/720p/480p`) & Akıllı Reklam Videosu Filtresi (`< 2 dk`)
- 🎞️ **Canlı Video Kalite Seçici (`Services/MediaCastService.cs`):**
  - Çoklu kalite barındıran adaptif HLS (`master.m3u8`) akışlarında oynatıcı üst çubuğunda otomatik olarak **`Kalite: Otomatik / 1080p / 720p / 480p`** seçicisi (`hls.levels`) belirir; ayrı MP4/M3U8 kalite dosyaları ise sağ yan panelde kalite etiketiyle (`1080p`, `720p`, `4K`) otomatik listelenir.
- 🛡️ **Akıllı Reklam Videosu & Süre Filtresi (`< 2 dk`) (`Services/MediaCastService.cs`, `UI/MainForm.cs`):**
  - Yakalanan `.m3u8` (`#EXTINF` toplamı) ve `.mp4` (ISO BMFF `mvhd` atomu) akışlarının **gerçek süresi** milisaniyeler içinde okunur; **2 dakikadan kısa reklam videoları**, `< 2 MB` kısa klipler ve VAST/pre-roll reklam bağlantıları varsayılan olarak (`☑ Reklam videolarını gizle (< 2 dk)`) otomatik gizlenir.
  - Her video kartında gerçek süre (`1:34:12`, `45:10`, `CANLI`) ve çözünürlük bilgisi görünür; sayfada yalnızca kısa reklam videosu varsa sağ yan panel gereksiz yere açılmaz.

---

## v5.4.1 — BrowseHere Tarzı Sağ Yan Video Paneli, Aynı Pencerede Oynatma & Gelişmiş Akış Yakalayıcı
- 📺 **BrowseHere Tarzı Sağ Yan Panel (`UI/MainForm.cs`):**
  - Yakalanan videolar artık ayrı pencere açmadan doğrudan tarayıcının **sağ yanında** (`🎬 Yakalanan Videolar`) listelenir.
  - Her akış kartında **`▶ Aynı Pencerede`** (doğrudan mevcut sekmede/pencerede açar; üstteki **`← Siteye Dön`** ile anında siteye geri dönülür), **`+Sekme`**, **`📋 Kopyala`** ve **`📺 TV'ye Yayınla`** düğmeleri ile altta manuel `.m3u8`/`.mp4` yapıştırma kutusu bulunur.
- 🔍 **Gelişmiş Akış Yakalayıcı (`UI/BrowserTab.cs`, `Services/MediaCastService.cs`):**
  - Sayfa açılışında `<video>`, `<source>`, `performance` kaynakları ve HTML/JSON içi `.m3u8`/`.mp4`/`.webm`/`.mpd` adresleri otomatik taranır.
  - `WebResourceResponseReceived` ile `Content-Type` (`video/mp4`, `video/webm`, `mpegurl`, `dash+xml`) başlıkları dinlenerek uzantısız ve `<iframe>` içi video akışları da yakalanır.

---

## v5.4.0 — Doğrudan Video Akışı Yakalayıcı (`M3U8` / `M3U` / `MP4` / `MPD`) & Reklamsız Doğrudan Oynatıcı
- 🎬 **Otomatik Video Akışı Yakalayıcı & Üst Bildirim Çubuğu (`Services/MediaCastService.cs`, `UI/BrowserTab.cs`, `UI/MainForm.cs`):**
  - DizdarTvBrowser'daki `StreamSniffer` mantığıyla herhangi bir web sitesindeki `.m3u8` (HLS), `.m3u` (IPTV), `.mp4`, `.webm`, `.mkv` ve `.mpd` akışları arka planda otomatik yakalanır.
  - Video yakalandığında sayfa üstünde ince **`🎬 Video akışı yakalandı → [▶ Reklamsız Doğrudan Oynat] [📋 Adresi Kopyala]`** çubuğu belirir — ister sitedeki oynatıcıyı kullan, ister tek tıkla sıfır reklamlı doğrudan oynatıcıya geç!
- ▶️ **Reklamsız Doğrudan Video Oynatıcı (`UI/DirectStreamPlayerDialog.cs`, `Services/MediaCastService.cs`):**
  - `LocalLanCastServer` içine **HLS `.m3u8` göreceli segment yeniden yazıcı + `Referer` aktarımlı `/proxy?u=...`** eklendi; korumalı `.m3u8` / `.mp4` yayınları `403` veya CORS hatası olmadan oynar.
  - Sürüklenebilir ayrı pencerede `HLS.js` + yerel HTML5 oynatıcı, hız seçici (`0.5x–2.0x`), PiP, klavye kısayolları (`Space`, `←/→`, `F`, `M`), kenarlıksız tam ekran (`F11`/`ESC`), tek tık **Adresi Kopyala (VLC/PotPlayer)** ve **TV'ye Yayınla** butonları yer alır.
  - `⋮` menüsünden ve `Ctrl+K` Komut Paletinden istenilen zaman açılıp manuel `.m3u8` / `.mp4` linki de yapıştırılabilir.

---

## v5.3.5 — Video Oynatıcı Üstü "Close and play" Reklam Katmanı Kapatma & Oynatma Düzeltmesi
- ▶️ **Video Oynatıcı Üstü Reklam Katmanı Kapatma (`UI/BrowserTab.cs`):**
  - Video oynatıcıların üzerinde çıkan *"Close and play" / "Reklamı Kapat" / "Skip Ad"* katmanlarına tıklandığında reklam sekmesi açılmadan katman otomatik gizlenir ve alttaki `<video>` doğrudan oynatılmaya başlar.
  - Popunder açmak için `window.open(...)` kontrolü yapan oynatıcılara reklam açmadan sahte başarı nesnesi döndürülerek oynatıcının takılıp kalması önlendi.

---

## v5.3.4 — 3 Katmanlı Popunder / Reklam Tıklama Kalkanı & Gerçek HTML5 Video Tam Ekran Desteği
- 🛡️ **3 Katmanlı Popunder & Görünmez Reklam Katmanı Engelleyici (`Services/AdBlockerService.cs`, `UI/BrowserTab.cs`):**
  - Film/video sitelerinde herhangi bir bağlantıya veya oynatıcıya tıklandığında yeni sekmede açılan **popunder / bahis / reklam yönlendirmeleri** (Adsterra, Monetag, HilltopAds, Clickadu, PopAds, PopCash ve bilinmeyen yeni yönlendirme alan adları dahil) gerçek kullanıcı link tıklamalarını (`target="_blank"`), aynı site içi bağlantıları ve OAuth girişlerini bozmadan engellenir.
  - Sayfa ve video oynatıcı üzerine yerleştirilen **görünmez şeffaf tıklama katmanları (`z-index >= 99`)** ve gizli `document.createElement('a').click()` popunder betikleri otomatik temizlenir; reklam alan adına zorlanan sayfa yönlendirmeleri durdurulur.
- 🎬 **Gerçek HTML5 Video Tam Ekran Desteği (`UI/BrowserTab.cs`, `UI/MainForm.cs`):**
  - `CoreWebView2.ContainsFullScreenElementChanged` bağlandı; YouTube, film siteleri ve tüm gömülü video oynatıcılardaki **Tam Ekran** düğmesine basıldığında tarayıcı görev çubuğunu da kapatan gerçek kenarlıksız tam ekrana geçer, `ESC` veya tam ekrandan çık düğmesiyle tüm çubukları eski haline döndürür.

---

## v5.3.3 — Gerçek WebView2 `EBWebView\Local State` Özel DNS (`1.1.1.1` DoH) & Temiz Yeniden Başlatma
- 🔒 **Gerçek WebView2 DoH Yapılandırması (`Services/BrowserContext.cs`, `Services/ProxyService.cs`):**
  - WebView2 komut satırı bayraklarını (`--dns-over-https-mode` / `--dns-over-https-templates`) yok saydığı için İSS DNS'ine (ve engelleme yönlendirmelerine) düşme sorunu kökten çözüldü: ED Browser artık `CoreWebView2Environment` oluşturulmadan hemen önce `EBWebView\Local State` JSON dosyasına gerçek Chromium tercihlerini (`dns_over_https.mode = "secure"`, `dns_over_https.templates`, `async_dns.enabled = true`) mevcut profil anahtarlarını koruyarak atomik biçimde yazar.
  - Cloudflare (`https://1.1.1.1/dns-query{?dns} https://1.0.0.1/dns-query{?dns}`) ve Google (`https://8.8.8.8/dns-query{?dns} https://8.8.4.4/dns-query{?dns}`) için doğrudan IP tabanlı RFC 8484 DoH şablonları kullanılır (İSS DNS önyüklemesi gerektirmez).
- 🔄 **Temiz Ağ Yeniden Başlatması (`Program.cs`, `UI/MainForm.cs`):**
  - DNS veya Proxy değiştirilip **"Uygula & Yeniden Başlat"** tıklandığında yeni süreç `--wait-pid <PID>` ile eski WebView2 sürecinin tamamen kapanmasını bekler, böylece `Local State` kilidi çakışmadan yeni ayarlar anında etkinleşir.

---

## v5.3.2 — `ERR_ECH_FALLBACK_CERTIFICATE_INVALID` Kesin Çözümü (Cloudflare ECH Uyumluluğu)
- 🔐 **Encrypted Client Hello (`EncryptedClientHello`) Kapatıldı (`Services/BrowserContext.cs`):**
  - Özel DNS (`1.1.1.1`) açıkken Cloudflare arkasındaki sitelerde İSS/DPI müdahalesi nedeniyle oluşan **`ERR_ECH_FALLBACK_CERTIFICATE_INVALID`** hatası `--disable-features=...,EncryptedClientHello` ile giderildi; siteler standart TLS 1.3 üzerinden sorunsuz açılır.

---

## v5.3.1 — `ERR_QUIC_PROTOCOL_ERROR` Kesin Çözümü & Hızlı Sayfa Açılışı
- ⚡ **QUIC (UDP 443) Zaman Aşımı & Hata Düzeltmesi (`Services/BrowserContext.cs`):**
  - İSS ağlarında UDP 443 (QUIC / HTTP/3) paketlerinin engellenmesi veya geciktirilmesi nedeniyle hem **`ERR_QUIC_PROTOCOL_ERROR`** hatasına hem de site + `one.one.one.one` DoH açılışlarının yavaşlamasına yol açan sorun `--disable-quic` ile kökten çözüldü; tüm bağlantılar anında kararlı HTTP/2 TCP üzerinden kurulur.
- 🚀 **Anlık DNS Ön-Çözümleme & Ön-Bağlantı:**
  - DNS prefetch ve TCP/TLS preconnect'i engelleyen `--disable-background-networking` kaldırılarak (telemetri kapalı kalmak şartıyla) sayfa ve sekme açılış hızı belirgin biçimde artırıldı; V8 bellek tavanı `384 MB` olarak dengelendi.

---

## v5.3.0 — Özel DNS (`1.1.1.1` / `one.one.one.one` DoH) Kalkanı & `ERR_TUNNEL_CONNECTION_FAILED` / `ERR_CERT_AUTHORITY_INVALID` Kesin Çözümü
- 🛡️ **Zorunlu Yerel Proxy Kaldırıldı (`Services/ProxyService.cs`, `Services/BrowserContext.cs`):**
  - Önceki sürümlerde VPN kapalı olsa bile tüm trafiğin yerel proxy (`127.0.0.1:18745`) üzerinden geçirilmesi nedeniyle oluşan **`ERR_TUNNEL_CONNECTION_FAILED`** hatası ve çoklu pencere port çakışması kökten giderildi.
  - Güvenilmez halka açık ücretsiz proxy'lerden kaynaklanan **`net::ERR_CERT_AUTHORITY_INVALID`** sertifika hataları tamamen ortadan kaldırıldı; mevcut kullanıcılar yükseltmede otomatik olarak doğrudan + `one.one.one.one` Özel DNS moduna geçirilir (`Services/StorageService.cs`).
- 🌐 **Birinci Sınıf Özel DNS (`one.one.one.one` DoH) Kalkanı (`UI/VpnPrivacyPopup.cs`, `UI/MainForm.cs`):**
  - Araç çubuğunda artık canlı **`1.1.1.1`** (veya seçilen `AdGuard`, `Quad9`, `8.8.8.8`) Özel DNS rozeti yer alır; Chromium yerel olarak şifreli **DNS-over-HTTPS (`--enable-features=DnsOverHttps --dns-over-https-mode=secure`)** ile doğrudan, hız kayıpsız bağlanır.
  - İsteğe bağlı **Cloudflare WARP (`127.0.0.1:40000`)**, **Tor (`127.0.0.1:9050`)** ve **Özel SOCKS5/HTTPS Proxy** desteği *"Gelişmiş Proxy & Gizlilik"* çekmecesinde korunur ve yalnızca kullanıcı açıkça açtığında devreye girer.

---

## v5.2.11 — Akıllı WebView2 Kurulum Takibi & Canlı Süre Sayacı
- ⏱️ **2 Saniyede Bir Akıllı Motor Hazırlık Kontrolü (`Services/BrowserContext.cs`, `Installer/SetupForm.cs`):**
  - WebView2 eksik olan bilgisayarlarda artık sessiz (`/silent`) mod yerine Microsoft'un yerel indirme ilerleme penceresi (`/install`) açılır; kullanıcı gerçek indirme yüzdesini görür ve yanlışlıkla zaman aşımına düşülmez.
  - Kurulum sırasında canlı geçen süre sayacı (`mm:ss`) gösterilir, 2 saniyede bir WebView2 motorunun hazır olup olmadığı kontrol edilir (maksimum 8 dk) ve motor hazır olduğu saniye tarayıcı yeniden başlatmaya gerek kalmadan sayfayı otomatik açar.

---

## v5.2.10 — Arka Planda Otomatik WebView2 Runtime Kurulumu (Portable + Setup)
- ⚡ **Sıfır Müdahale ile Otomatik WebView2 Motor Kurulumu (`Services/BrowserContext.cs`, `UI/BrowserTab.cs`):**
  - WebView2 Runtime hiç kurulu olmayan Windows 10/11 bilgisayarlarda `WebView2RuntimeNotFoundException` hatası oluştuğunda kırmızı hata ekranında takılmak yerine ED Browser resmi Microsoft Evergreen kurucusunu (~1.8 MB) arka planda indirip `/silent /install` ile tek seferlik kurar; kurulum bittiği anda sekme ve sayfa otomatik açılır.
  - Yalnızca gerçek WebView2 motoru barındıran `EdgeWebView\Application` ve `EdgeCore` klasörlerindeki `msedgewebview2.exe` sürüm numarası bazlı taranır (Microsoft'un barındırmaya izin vermediği `Edge\Application` klasörü elendi).
- 🛠️ **Setup Sihirbazı Otomatik WebView2 Kontrolü (`Installer/SetupForm.cs`):**
  - `ED.Browser.Setup.5.2.10.exe` kurulum sırasında hedef bilgisayarda WebView2 Runtime eksikse otomatik olarak sessiz kurulum yapar, böylece ilk açılışta anında çalışır.

---

## v5.2.9 — Evrensel Windows 10/11 WebView2 SDK Uyumluluğu (`WebView2RuntimeNotFoundException` Kesin Çözümü)
- 🌍 **Evrensel WebView2 SDK (`1.0.2592.51` — Edge 126+ Uyumlu) (`EDBrowser.csproj`):**
  - Önceki sürümlerde derleme paketi `Microsoft.Web.WebView2 1.0.4370.26` olduğu için yalnızca en yeni Edge/WebView2 `158+` kurulu bilgisayarlarda açılıyor, standart Windows 10/11 bilgisayarlarda **`WebView2RuntimeNotFoundException (0x80131500)`** hatası veriyordu.
  - SDK sürümü evrensel uyumlu **`1.0.2592.51`** sürümüne çekilerek **Edge/WebView2 126 ve üzeri tüm Windows 10/11 bilgisayarlarda** ek kurulum gerektirmeden tek tıkla açılması sağlandı.
- 🔄 **Otomatik Kurulu Microsoft Edge Yedek Motoru (`Services/BrowserContext.cs`):**
  - Bir bilgisayarda bağımsız WebView2 Runtime kayıt anahtarı eksik veya bozuk olsa bile ED Browser otomatik olarak sistemde kurulu `Microsoft Edge` (`msedge.dll`) klasörünü bulup motoru onun üzerinden başlatır.
- 💾 **Evrensel Sayfayı Farklı Kaydet (`UI/BrowserTab.cs`):**
  - `ShowSaveAsUIAsync` bağımlılığı kaldırılıp tüm WebView2 sürümleriyle çalışan yerel `.mhtml` (CDP `Page.captureSnapshot`) ve `.html` kaydetme penceresi eklendi.

---

## v5.2.8 — 3 Kademeli WebView2 Otomatik Kurtarma & Farklı Bilgisayar Uyumluluk Güvencesi
- 🛡️ **3 Kademeli WebView2 Başlatma & Kontrol Yenileme (`UI/BrowserTab.cs`, `Services/BrowserContext.cs`):**
  - **1. Kademe:** Sabit yerel port (`18745`) ile standart başlatma.
  - **2. Kademe:** Profil kilidi veya `0x8007139F` hatası oluşursa bozulan `WebView2` kontrolünü tamamen imha edip **yeni kontrol + izole oturum klasörü (`WebView2_s<PID>`)** ile sıfırdan başlatır.
  - **3. Kademe:** Farklı Windows bilgisayarlarda özel Chromium bayrakları veya eski WebView2 Runtime nedeniyle hata oluşursa **sıfır özel bayrakla en saf uyumluluk modunda (`WebView2_min<PID>`)** otomatik başlatır.
  - Tüm kademeler başarısız olursa (ör. sistemde WebView2 Runtime hiç kurulu değilse) boş siyah ekran yerine Türkçe hata kodu + tek tıkla **"Microsoft Edge WebView2 Runtime İndir / Onar"** ekranı gösterir.

---

## v5.2.7 — WebView2 `0x8007139F` ("Hata" Sekmesi) Kalıcı Düzeltmesi & Otomatik Oturum Kurtarma
- 🛠️ **WebView2 `0x8007139F` Çakışma Koruması (`Services/LocalVpnRouterService.cs`, `Services/BrowserContext.cs`, `UI/BrowserTab.cs`):**
  - Birden fazla ED Browser kopyası açıldığında veya eski bir `msedgewebview2` işlemi profil klasörünü farklı yerel proxy portuyla kilitlediğinde sekmelerin **"Hata"** verip boş kalmasına yol açan `COMException (0x8007139F)` sorunu kalıcı olarak çözüldü:
    1. `LocalVpnRouterService` artık varsayılan olarak sabit yerel port (`18745`) kullanır (doluysa otomatik yedek porta geçer), böylece yeniden başlatmalarda aynı `--proxy-server` argümanı korunur.
    2. `EnsureCoreWebView2Async` sırasında `0x8007139F` algılanırsa otomatik olarak izole oturum klasörüne (`WebView2_s<PID>`) geçip sekmeyi sıfır kesintiyle kurtarır.
    3. Açılışta eski kapanmış oturumların `WebView2_s*` artık klasörleri otomatik temizlenir.

---

## v5.2.6 — Tarayıcıyı Kilitlemeyen Arka Plan TV Yayını & Aktif Yayın Üst Çubuğu
- 📺 **Kilitlemeyen (`Non-Modal`) Yayın Penceresi & Otomatik Gizleme (`UI/CastToTvDialog.cs`, `UI/MainForm.cs`):**
  - TV'ye bağlantı kurulduğu anda yayın penceresi otomatik arka plana gizlenir; tarayıcıda gezinmeye, sekme değiştirmeye ve tüm bilgisayarı kullanmaya kesintisiz devam edebilirsin.
  - Yayın aktifken araç çubuğundaki Yayınla (`Cast`) simgesi yeşil yanar ve sayfa üstünde ince **`TV Yayını Aktif → [Yayın Kontrolleri] [⏹ Yayını Durdur]`** çubuğu görünür.

---

## v5.2.5 — Ultra Net 1080p (%94–%96) Canlı Ekran Yayını & Kalite Seçici
- 🎯 **Doğal 1080p / Kayıpsıza Yakın Ekran Yansıtma (`UI/CastToTvDialog.cs`):**
  - Önceki 720p/%75 sıkıştırmadan kaynaklanan %20–25 kalite kaybı giderildi: varsayılan yayın artık **Ultra Net (1080p • %94 JPEG + `HighQualityBicubic`)** olarak çalışır.
  - Yayın penceresine 3 kademeli **Kalite Seçici** eklendi: **`Ultra Net (1080p • %94)`**, **`Orijinal Ekran (%96)`** (doğal çözünürlük, küçültmesiz) ve **`Akıcı (720p • %80)`**.

---

## v5.2.4 — Titremesiz Kesintisiz Canlı Ekran Yansıtma (`/mjpeg` Tek Bağlantılı Akış)
- 📺 **Sıfır Titreme & Kesintisiz Canlı Ekran Akışı (`Services/MediaCastService.cs`, `UI/CastToTvDialog.cs`):**
  - Chromecast / Android TV'de her saniye yeni `LOAD` gönderilmesine bağlı oluşan ekran gidip-gelme sorunu giderildi: artık tek bir `LOAD` komutuyla kesintisiz **`multipart/x-mixed-replace` (`/mjpeg`)** canlı akış (8 FPS, 1280px optimize) gönderilir — siyah ekran ve yeniden yükleme olmadan akıcı yansıtma.
  - Yerel Ağ QR Oynatıcısı da doğrudan `/mjpeg` canlı akışını kullanır; DLNA TV'ler için tekil `/tab.jpg` temiz yansıtılır.

---

## v5.2.3 — Tüm Bilgisayar Ekranı & Açık Sekme Canlı Yansıtma (Chromecast / Android TV / QR)
- 🖥️ **Tüm Masaüstü Ekranı & Açık Sekme Canlı Yayını (`UI/CastToTvDialog.cs`, `Services/MediaCastService.cs`):**
  - Artık video olmayan sayfalarda bile (`google.com`, sunum, haber vb.) "önce video oynatın" uyarısı vermeden doğrudan **`🖥️ Tüm Bilgisayar Ekranını Yayınla`** veya **`🌐 Açık Tarayıcı Sekmesini Yayınla`** seçilerek tek tıkla **Chromecast / Android TV**'ye bağlanılır ve ekran canlı yansıtılır.
  - Sağdaki **Yerel Ağ QR Oynatıcısı** da hem video akışını hem canlı tüm ekran / sekme yansıtmasını otomatik destekler.

---

## v5.2.2 — Gerçek Chromecast / Android TV (mDNS + CastV2 :8009), Çoklu Ağ Bağdaştırıcısı & Miracast
- 📡 **Gerçek Chromecast / Android TV Desteği (`Services/MediaCastService.cs` — `ChromecastV2Client`):**
  - `_googlecast._tcp.local` (mDNS `224.0.0.251:5353`) üzerinden aynı ağdaki tüm **Chromecast / Android TV / Google TV** cihazlarını otomatik bulur (`[Chromecast]` etiketiyle).
  - Sıfır bağımlılıklı saf C# **CastV2 TLS (`:8009`) protobuf** istemcisiyle Google Default Media Receiver (`CC1AD845`) başlatıp orijinal kalitede `.mp4` / `.m3u8` akışı gönderir ve **Oynat / Duraklat / Durdur / Ses** uzaktan kontrolü yapar.
- 🌐 **Çoklu Ağ Bağdaştırıcısı (Hyper-V / VMware / VirtualBox) Düzeltmesi:**
  - Hem mDNS hem SSDP/DLNA taraması artık yalnızca tek bir varsayılan arayüz yerine bilgisayardaki tüm aktif IPv4 ağ bağdaştırıcılarından paralel gönderilir; `GetPreferredLanIpAddress()` sanal adaptörleri (`vEthernet`, `VMware`, `VirtualBox`) atlayıp gerçek Wi-Fi/Ethernet IP'sini seçer.
- 📺 **Tek Tıkla Miracast / Kablosuz Ekran (`Win+K`) & Arayüz Düzeltmesi (`UI/CastToTvDialog.cs`):**
  - Pencere içine tek tıkla Windows Kablosuz Ekran (Miracast / Smart View) panelini açan buton eklendi; `Duraklat` butonu ve onay kutusu metin taşmaları düzeltildi.

---

## v5.2.1 — Araç Çubuğunda Özel Yayınla (`Cast`) Simgesi & `⋮` Menüsünde Doğrudan Yayınla Erişimi
- 📺 **Üst Araç Çubuğu Yayınla Simgesi (`UI/ModernControls.cs`, `UI/MainForm.cs`):**
  - Sağ araç çubuğundaki yuvarlak Profil simgesi kaldırılıp yerine özel vektör **TV / Android Yayınla (`Cast`)** simgesi eklendi (`Ctrl+Shift+U`). Profil yönetimi `⋮ → Gizlilik ve Güvenlik → Kullanıcı Profilleri` içinden erişilebilir olmaya devam eder.
- 🗂️ **`⋮` Menüsünde Doğrudan Yayınla Satırı (`UI/AppMenuPopup.cs`):**
  - **`TV'ye / Android'e Yayınla (Ctrl+Shift+U)`** öğesi doğrudan `⋮` menüsünün üst seviyesine (Eklentiler ve Mağaza'nın hemen altına) taşındı.

---

## v5.2.0 — Kalite Kayıpsız TV & Android Yayını (DLNA / UPnP + Yerel Ağ Akış Köprüsü + QR)
- 📺 **Aynı Ağdaki TV / Android TV Otomatik Tarama & Yayın (`Services/MediaCastService.cs`, `UI/CastToTvDialog.cs`):**
  - Chrome'daki ekran sıkıştırmalı "Sekmeyi Yayınla" yerine, SSDP / UPnP (`239.255.255.250:1900`) üzerinden aynı Wi-Fi ağındaki **Samsung, LG, Sony, Philips, Vestel, TCL ve Android TV** (veya VLC / Kodi / BubbleUPnP) alıcılarını otomatik bulur ve videoyu **sıkıştırmadan, 1080p/4K orijinal kalitesinde** doğrudan TV'ye gönderir.
  - Dahili SOAP uzaktan kumanda ile **▶ Oynat**, **⏸ Duraklat**, **⏹ Durdur** ve **🔊 Ses** kontrolü sunar.
- 🔗 **Otomatik Video Akışı Yakalayıcı (`UI/BrowserTab.cs`) & Sıfır Kayıplı Yerel Ağ Köprüsü (`LocalLanCastServer`):**
  - Açık web sayfasındaki `.mp4`, `.m3u8` (HLS), `.webm` video akışlarını otomatik algılar; Referer/çerez korumalı sitelerde videoyu sıkıştırmadan (Range destekli) yerel ağ köprüsü üzerinden TV'ye aktarır.
- 📱 **Android Telefon / TV Tarayıcısı için Tek Tıkla Yerel Ağ Oynatıcısı & Çevrimdışı QR:**
  - DLNA kapalı olan TV'ler veya aynı Wi-Fi'deki herhangi bir Android telefon/tablet için tek tıkla tam ekran HTML5/HLS yerel yayın adresi (`http://192.168.x.x:port`) ve çevrimdışı QR kod üretir.
  - **Erişim:** `Ctrl+Shift+U`, `⋮ → Sayfa ve Çeviri → TV'ye / Android'e Yayınla`, `🔒` site menüsü, sayfa sağ tık menüsü veya `Ctrl+K` Komut Paleti.

---

## v5.1.2 — Telefon Modu Üst Bilgi Çubuğu (Tek Tıkla Cihaz Değiştir & Masaüstüne Dön)
- 📱 **Telefon Modu Üst Bilgi Çubuğu (`UI/MainForm.cs`):**
  - Herhangi bir sekmede Telefon Modu açıldığında sayfanın hemen üstünde belirgin bir şerit belirir: **`Telefon Modu Aktif: <Cihaz>`**, **`Cihaz Değiştir ▾`** ve tek tıkla **`Masaüstüne Dön`** düğmesi. Sekmeler arasında geçişte otomatik güncellenir.
  - Adres çubuğu solundaki **`🔒` Site Güvenliği** menüsünde Telefon Modu açıkken artık doğrudan üst seviyede **`Masaüstü Görünümüne Dön (Telefon Modundan Çık)`** satırı görünür.

---

## v5.1.1 — Gerçek Chromium CDP Telefon Modu (Mobil Görünüm + Touch + Client Hints)
- 📱 **Motor Seviyesinde Gerçek Telefon Modu (`Ctrl+Shift+M` — `UI/BrowserTab.cs`, `UI/MainForm.cs`):**
  - Sıradan tarayıcı eklentileri yalnızca `User-Agent` başlığını değiştirdiği için modern sitelerde (Instagram, TikTok, YouTube Mobile, e-ticaret) başarısız olur. ED Browser artık doğrudan Chromium DevTools Protocol (**CDP**) katmanından 4 sinyali birden gerçek cihaz gibi sunar:
    1. **`Emulation.setUserAgentOverride` + `userAgentMetadata`** (`User-Agent` + `Sec-CH-UA-Mobile: ?1`, `Sec-CH-UA-Platform: "Android"`, `Sec-CH-UA-Model: "Pixel 8"`, `navigator.userAgentData.mobile === true`)
    2. **`Emulation.setDeviceMetricsOverride`** (gerçek mobil viewport + `deviceScaleFactor` + dikey yönelim)
    3. **`Emulation.setTouchEmulationEnabled` (`maxTouchPoints: 5`)**
    4. **`Emulation.setEmitTouchEventsForMouse` (`configuration: "mobile"`)** — fare tıklamaları/sürüklemeleri gerçek dokunmatik olaylara dönüşür.
  - **Sekme Bazlı 3 Hazır Cihaz Profili:** **Android — Google Pixel 8 (412×915)**, **iPhone 15 Pro — iOS 17 Safari (393×852)**, **iPad Air (820×1180)** ve tek tıkla **Masaüstü Görünümüne Dön** (`🔒` site menüsü, `⋮ → Sayfa ve Çeviri`, sağ tık menüsü, `Ctrl+Shift+M` veya `Ctrl+K` Komut Paleti).

---

## v5.1.0 — 7 Yeni Üretkenlik & Gizlilik Özelliği Paketi
- ⌨️ **Hızlı Komut Paleti (`Ctrl+K` — `UI/CommandPalettePopup.cs`):**
  - Açık sekmeler, tüm yer imleri (klasörler dahil), son geçmiş ve 19 tarayıcı komutunda anlık arama ve `↑↓` + `Enter` ile doğrudan çalıştırma.
- 🍪 **Otomatik Çerez Penceresi Engelleyici (`UI/BrowserTab.cs`, `UI/VpnPrivacyPopup.cs`):**
  - OneTrust, Cookiebot, Didomi, Quantcast, FundingChoices ve yaygın GDPR/çerez açılır pencerelerini otomatik gizler ve sayfa kaydırma kilidini açar (varsayılan açık; beyaz liste sitelerine saygı duyar).
- 🌙 **Site Bazlı Zorunlu Koyu Mod (`Force Dark Mode` — `UI/BrowserTab.cs`, `UI/MainForm.cs`):**
  - Koyu teması olmayan beyaz siteleri fotoğraf ve videoların doğal renklerini koruyarak anında göz dostu koyu moda çevirir (`🔒` site güvenliği menüsü, `⋮ → Sayfa ve Çeviri` veya `Ctrl+K` ile site bazlı tek tıkla aç/kapat).
- 📱 **Telefona Gönder — %100 Çevrimdışı QR Kod (`Services/QrCodeGenerator.cs`, `UI/QrCodePopup.cs`):**
  - Hiçbir dış API'ye URL göndermeden tamamen yerel ISO/IEC 18004 QR kod üretir; telefon kamerasıyla okutma, link kopyalama ve `.png` olarak kaydetme destekler.
- 🔊 **Eklentisiz Video Hızlandırıcı (`0.5x–3x`) & Ses Yükseltici (`%300` — `UI/MediaBoostPopup.cs`):**
  - Sayfadaki tüm `<video>` ve `<audio>` öğelerine Web Audio `GainNode` ile %300'e kadar ses yükseltme ve 0.5x–3.0x oynatma hızı kontrolü.
- 🔔 **Sayfa Değişiklik Takipçisi (`Services/PageWatcherService.cs`, `UI/PageWatcherDialog.cs`):**
  - Ürün fiyatı, duyuru veya sınav sonuç sayfalarını tek tıkla takibe alıp arka planda periyodik SHA-256 içerik karşılaştırmasıyla değişiklik olduğunda masaüstü bildirimi verir.
- 📝 **Tek Tıkla Makaleyi Temiz Markdown / Metin (`.md` / `.txt`) Kaydetme:**
  - Reklam, menü ve yan panellerden arındırılmış temiz makale içeriğini başlık ve kaynak bağlantısıyla birlikte `.md` veya `.txt` olarak bilgisayara kaydeder.

---

## v5.0.5 — Opera VPN Tarzı Tek Tık Ücretsiz VPN Arayüzü, Açılışta Hazır Sunucu Havuzu & 6 Kaynaklı Hızlı Tarama
- 🛡️ **Opera VPN Tarzı Sade & Tek Tık VPN Penceresi (`UI/VpnPrivacyPopup.cs`):**
  - Karmaşık teknik ayarlar ilk ekrandan kaldırılıp tek bir büyük **`Ücretsiz VPN` Aç/Kapat** anahtarı, **4 Sanal Konum düğmesi** (`En İyi Konum`, `Avrupa`, `Amerika`, `Asya`), **`↻ Hızlı Sunucuya Geç`**, **`IP Kontrol Et`** ve otomatik çıkış IP göstergesiyle Opera VPN sadeliğine kavuşturuldu.
  - Tüm ileri düzey özellikler (`Kill Switch`, `Cloudflare WARP`, `Tor`, özel proxy profilleri, `Reklam Engelleyici`, `HTTPS-Only`, `WebRTC`, `DoH`) tek tıkla açılıp kapanabilen **`⚙ Gelişmiş Ayarlar & Gizlilik Kalkanı ▾`** çekmecesinde korundu.
- ⚡ **Açılışta Arka Planda Hazır Sunucu Havuzu (`Pre-warmed Pool` — `UI/MainForm.cs`):**
  - Tarayıcı açıldıktan 3 saniye sonra arka planda sessizce en hızlı çoklu-site doğrulamalı sunucular önceden hazırlanır; `VPN` düğmesine basıldığında beklemeden anında bağlanılır.
- 🌍 **6 Canlı Kaynaktan Hızlı Röle Tarama (`Services/ProxyService.cs`):**
  - `monosans/proxy-list` (5 dakikada bir güncellenen HTTP & SOCKS5 listeleri) + ProxyScrape + GeoNode + TheSpeedX kaynakları birleştirilip 36 eşzamanlı bağlantıyla 160 aday üzerinden 3 siteli HTTPS/TLS doğrulaması yapılarak çok daha fazla ve düşük gecikmeli çalışan sunucu bulunur.

---

## v5.0.4 — Kategorize Açılır `⋮` Uygulama Menüsü & Kararlı Çok Kaynaklı VPN Tünel Motoru
- 🗂️ **Kategorize & Açılır Alt Menülü `⋮` Uygulama Menüsü (`UI/AppMenuPopup.cs`):**
  - 34 satırlık uzun dikey menü yerine, kaydırma gerektirmeyen **15 kompakt ana satır + 5 düzenli açılır alt menü (`▸`)** mimarisine geçildi:
    - **Yer İmleri ve Listeler ▸** (`Yer İmleri Yöneticisi`, `Yer İmi Çubuğunu Göster/Gizle`, `Yer İmleri Yan Paneli`, `İçe Aktar`)
    - **Sekme ve Görünüm ▸** (`Kapalı Sekmeyi Yeniden Aç`, `Sabitle`, `Sesi Kapat/Aç`, `Çoğalt`, `Sol Kenar Çubuğu`, `Dikey Sekmeler`, `Bölünmüş Ekran`, `Tam Ekran`)
    - **Sayfa ve Çeviri ▸** (`Sayfayı Türkçeye Çevir / Orijinale Dön`, `Okuyucu Modu`, `Sayfada Ara`, `Farklı Kaydet`, `Yazdır`, `PDF Olarak Kaydet`, `Ekran Görüntüsü Al`)
    - **Gizlilik ve Güvenlik ▸** (`VPN & Gizlilik Kalkanı`, `Şifre Yöneticisi`, `Tarama Verilerini Temizle`, `Kullanıcı Profilleri`)
    - **Diğer Araçlar ▸** (`RAM Optimize Et`, `Görev Yöneticisi`, `Sayfa Kaynağını Görüntüle`, `Geliştirici Araçları`)
  - Alt menüler fare üzerine gelindiğinde (`95 ms`) veya tıklandığında sol yana pürüzsüz açılır; `Esc` önce alt menüyü kapatır ve odak/dışarı tıklama koruması ana + alt menüyü birlikte yönetir.
- 🛡️ **VPN Tünel & Proxy Kararlılık Düzeltmeleri (`Services/LocalVpnRouterService.cs`, `Services/ProxyService.cs`, `UI/VpnPrivacyPopup.cs`, `UI/MainForm.cs`):**
  - **Ölü Önbellek Koruması:** VPN açıldığında önceki oturumdan kalan ölü/zaman aşımına uğramış sunucuya körü körüne bağlanmak yerine sunucu anında canlı doğrulanır; yanıt vermiyorsa veya yedek havuz boşsa otomatik yeni sunucular taranır.
  - **4 Canlı Kaynak + 3 Siteli Gerçek HTTPS/TLS Doğrulaması:** ProxyScrape, GeoNode ve güncel GitHub HTTP/SOCKS5 listelerinden çekilen röleler yalnızca Google/Cloudflare ile değil, genel web TLS testiyle (`google.com/generate_204` + `example.com` + `cloudflare.com/cdn-cgi/trace`) doğrulanır.
  - **TCP Half-Close & 0-Bayt Düşüş Failover Düzeltmesi:** `PumpBidirectionalAsync` içindeki erken iptal hatası `SocketShutdown.Send` + drain süresiyle düzeltildi; `CONNECT` sonrası TLS yanıtı vermeden kopan röleler otomatik tespit edilip bir sonraki sağlam yedek sunucuya geçirilir, havuz tükendiğinde arka planda otomatik yenilenir (`VPN ⟳`).
  - **Çalışmayan WARP / Tor Port Koruması:** Bilgisayarda WARP (`:40000`) veya Tor (`:9050/:9150`) çalışmıyorken bu modlar seçilirse tüm web trafiğini kesmek yerine açık uyarı gösterilir ve tarayıcı erişimi korunur.

---

## v5.0.3 — Chrome Tarzı Yerinde Çeviri, Yenilenen Sağ Tık Menüsü, Tema Uyumlu Araç İpuçları & Mağaza İçi Tek Tık Kurulum
- 🌐 **Chrome Tarzı Yerinde Sayfa & Seçim Çevirisi (`Services/TranslationService.cs`, `UI/MainForm.cs`):**
  - Adres çubuğunun sağındaki yeni **`A文` Çevir** simgesinden (`Sol tık`: Türkçe, `Sağ tık`: dil listesi) veya sayfa sağ tık menüsünden (`Türkçe Diline Çevir` / `Başka Dile Çevir` — 9 dil) sayfayı tasarımını bozmadan yerinde çevirme; üst çubuktan tek tıkla **`Orijinali Göster`** veya **`Dil Değiştir`**.
  - Herhangi bir metni seçip sağ tıklayarak **`Seçili Metni Türkçe'ye Çevir`** seçildiğinde sağ altta kopyalanabilir anlık çeviri kartı açılır.
- 🖱️ **Tam Donanımlı Chrome Tarzı Sağ Tık Menüsü (`UI/BrowserTab.cs`):**
  - Edge WebView2'nin boş **`"Diğer araçlar"`** alt menüsü ve ölü/çift öğeleri `ShouldKeepNativeContextMenuItem` ile tamamen temizlendi (metin kutularında `Geri Al`, `Kes`, `Kopyala`, `Yapıştır`, `Tümünü Seç` korunur).
  - Eksiksiz öğeler eklendi: **Resmi Panoya Kopyala**, **Resmi Farklı Kaydet…**, **Video Resim İçinde Resim (PiP)**, **Bağlantıyı Yeni/Gizli Pencerede Aç**, **Bağlantıyı Yer İmine Ekle**, **Düz Metin Olarak Yapıştır**, **Sayfa Bağlantısını Kopyala**, **Yazdır / PDF / Kaydet / Ekran Görüntüsü / Okuyucu Modu**, **Geri / İleri / Yenile**.
- 💬 **Odak Çalmayan Tema Uyumlu Araç Çubuğu İpuçları (`HoverTooltipManager` — `UI/ModernControls.cs`):**
  - Odak WebView2 sayfasındayken standart WinForms `ToolTip`'in (`ShowAlways = false`) gizlenmesine yol açan sorun çözüldü; tüm adres çubuğu ve araç çubuğu simgelerinde `WS_EX_NOACTIVATE` + `220 ms` / `45 ms` hızlı geçişli tema uyumlu açıklama balonları ve sekme/yer imi çubuklarında `ShowAlways = true` etkinleştirildi.
- 🧩 **Chrome Web Store & Edge Add-ons Sayfa Butonu Köprüsü:**
  - Mağaza detay sayfalarındaki **`Chrome'a Ekle`** / **`Add to Chrome`** / **`Al`** butonlarına tıklandığında WebView2'nin verdiği `Download interrupted` hatası engellenip doğrudan ED Browser'ın eklenti yükleyicisi çalıştırılır ve araç çubuğu sabitli eklenti simgesi anında yenilenir.

---

## v5.0.2 — Tam Özellikli Yer İmleri Yöneticisi, Sürüklenebilir Klasör Menüsü, Otomatik Tarayıcı İçe Aktarımı & Açılış Çubuğu Düzeltmesi
- 🔖 **Tam Özellikli Yer İmleri Yöneticisi (`UI/BookmarkManagerDialog.cs` — `Ctrl+Shift+O`):**
  - Sol tarafta sürükle-bırak destekli klasör ağacı, sağ tarafta koyu/aydınlık temaya tam uyumlu **`ListView` içi sürükle-bırak** (sıralama ve klasöre bırakma), anlık başlık/URL araması, **`+ Yer İmi`**, **`+ Klasör`**, **`Düzenle`**, **`Yukarı` / `Aşağı`**, **`Sil`** ve tek tıkla **`İçe Aktar ▾`** / **`Dışa Aktar (HTML)`**.
  - **Ayarlar → Genel**, **Sağ Yer İmleri Paneli** ve **`⋮` Menü** içinden doğrudan erişim (`Yer İmleri Yöneticisi` ve ayrı **`Yer İmi Çubuğunu Göster / Gizle` (`Ctrl+Shift+B`)** satırları).
- 🖱️ **Sürüklenebilir Klasör Açılır Menüsü (`UI/BookmarkFolderPopup.cs`) & Tek Tıkla Dışarı Çıkarma:**
  - Yer imi çubuğundaki klasörler artık statik menü yerine kaydırılabilir ve **tam sürükle-bırak destekli özel `BookmarkFolderPopup`** ile açılır; öğeleri klasör içinde sıralayabilir, alt klasörlere bırakabilir veya yukarıdaki **Yer İmi Çubuğu üzerine sürükleyip** doğrudan çubuğa çıkarabilirsiniz.
  - Klasörlere sağ tıklayarak **`İçeriği Çubuğa Çıkar`** seçeneğiyle içindeki tüm yer imlerini ve alt klasörleri tek tıkla çubuğa dizebilirsiniz.
- 📥 **Klasör Yapısını Koruyan İçe/Dışa Aktarım & Otomatik Tarayıcı Algılama (`Services/ImportService.cs`):**
  - Chrome, Edge, Brave, Opera, Opera GX, Yandex ve Vivaldi profillerini (`Default`, `Profile 1..3`) otomatik algılayıp tek tıkla çeker (`Doğrudan Yer İmi Çubuğuna aktar` seçeneğiyle).
  - Netscape HTML, Chromium native `Bookmarks` JSON ve Firefox JSON içe aktarımları tüm iç içe klasör yapısını korur; tüm yer imleri standart Netscape HTML biçiminde dışa aktarılabilir.
- 🐛 **Açılışta Yer İmleri Çubuğu Görünürlük & Capture Düzeltmesi:**
  - Tarayıcı kapanıp açıldığında `MainForm` yapıcısındaki `Control.Visible` kontrolü yüzünden yer imi çubuğunun boş görünmesine yol açan hata düzeltildi (`ShowBookmarkBar` ayarı doğrudan kontrol edilir ve `Shown` olayında yeniden hesaplanır).
  - Çubukta klasör menüsü açıkken sürüklemeye başlandığında `Capture`'ın kesilmesine ve `ToolTip` çakışmasına yol açan durum giderildi.

---

## v5.0.1 — Yenilenen Çoklu Çözünürlüklü Uygulama Simgesi, Arayüz Amblemi & Tam Web/GitHub Dokümantasyonu
- 🎨 **Yeni Uygulama İkonu (`Assets/edbrowser.ico` & `Assets/edbrowser.png`):**
  - `v3.1.8` sürümündeki 3B metalik mavi-gümüş **"ED"** küre amblemi modern Windows 11 tasarım diliyle yeniden işlendi; 16 px'ten 256 px'e kadar 7 katmanlı hibrit DIB+PNG `.ico` paketi oluşturuldu.
  - Yeni logo Yeni Sekme sayfasına, Kurulum Sihirbazına ve uygulama pencere başlık çubuğuna doğrudan gömüldü.
- 📄 **Dokümantasyon & Web Sayfası Güncellemesi:** GitHub repo açıklaması/etiketleri, [README.md](README.md), [PRIVACY.md](PRIVACY.md) ve `eroldizdar.tr/p/ed-browser.html` için Blogger uyumlu HTML paketi (`docs/eroldizdar-ed-browser.html`) güncellendi.

---

## v5.0.0 — Tüm 14 Yeni Nesil Özellik Sürümü
- 🧩 **Üretkenlik & Sekme Yönetimi:**
  - **Oturum Kurtarma (`RestoreSessionOnStartup`):** Kapanıp açıldığında son sekmeleri, sabitli sekmeleri ve grupları pasif `0 MB` bellek modunda geri getirir.
  - **Dikey Sekmeler (`Ctrl+Shift+V`) & Renkli Sekme Grupları:** Sol kenarda katlanabilir dikey sekme paneli ve sağ tık menüsünden renkli sekme grubu atama.
  - **Bölünmüş Ekran (`Ctrl+Shift+X`):** Tek pencerede iki web sayfasını yan yana gezme ve sol/sağ değiştirme.
  - **Canlı Omnibox Otomatik Tamamlama:** Yazarken yer imleri, geçmiş ve arama motoru önerilerini gösteren odak çalmayan açılır liste.
- 🛡️ **Gelişmiş VPN, Gizlilik & Reklam Filtresi:**
  - **Bölge Filtreli Sunucu Seçici (`Tümü / EU / US / AS`)**, **Canlı Hız Göstergesi (`↓ / ↑ KB/s`)** ve **VPN Kill Switch** (tünel düşerse gerçek IP sızmasını `503` ile keser).
  - **Dinamik Filtre Listesi (Peter Lowe / EasyList)** güncelleme desteği + **Kozmetik Reklam Gizleme (CSS)** + **Site Bazlı Reklam & HTTPS-Only İstisnaları** (kilit ikonu menüsü).
- 📖 **Okuma, Medya, Profiller & Sistem:**
  - **Okuyucu Modu (`Ctrl+Alt+R`)**, **Resim İçinde Resim (PiP) & Medya Merkezi**, **Çoklu Kullanıcı Profilleri (`--profile`)**, **Eklenti Araç Çubuğu Popup İkonları**, **Site Favicon Önbelleği**, **Görev Yöneticisi (`Shift+Esc`)** ve **Uygulama İçi Otomatik Güncelleyici**.

---

## v4.4.1 — `ERR_TUNNEL_CONNECTION_FAILED` Düzeltmesi, Çoklu Site VPN Doğrulama & Otomatik Yedekli Failover
- 🐛 **Ücretsiz VPN'de `ERR_TUNNEL_CONNECTION_FAILED` Hatası Giderildi:**
  - Yalnızca `cloudflare.com` testine yanıt verip diğer sitelerde (`ip-adresim.net`, `google.com`) bağlantıyı kesen kısıtlı/bozuk proxy düğümleri artık çoklu hedef HTTPS doğrulaması (`google.com/generate_204` + `cloudflare.com/cdn-cgi/trace`) ile baştan eleniyor.
- 🔁 **Otomatik Yedek Sunucuya Geçiş (`LocalVpnRouterService` Failover):**
  - El sıkışma zaman aşımı koruması (`5,5 sn`) ve çalışmayan bir ücretsiz röleden otomatik olarak sıradaki doğrulanmış yedek sunucuya geçiş (`FailoverServerPromoted`) eklendi; rozet yeni sağlıklı ülkeyi otomatik güncelliyor.
  - Açılışta eski (`v4.4.0`) önbellekten kalan bozuk sunucular sıfırlanıp sağlıklı sunucu otomatik doğrulanır.

---

## v4.4.0 — Tek Tıkla Anlık VPN, Sıfır Yeniden Başlatmalı Router & Yerleşik Sunucu Tarayıcısı
- ⚡ **Yeniden Başlatmasız Anlık VPN Anahtarı (`Services/LocalVpnRouterService.cs`):**
  - Tarayıcı başlangıcında `127.0.0.1` üzerinde hafif asenkron HTTP/CONNECT & SOCKS5 (RFC 1928/1929) yönlendirici başlar; WebView2 bu yerel yönlendiriciye bağlı kalır.
  - Üst menüdeki `VPN` rozetinden **VPN Koruması** açılıp kapatıldığında veya ülke/tünel değiştirildiğinde **tarayıcı kapanmadan** bir sonraki bağlantı anında yeni tünel üzerinden geçer; adres çubuğu rozeti canlı olarak `VPN • DE`, `WARP ✓`, `TOR ✓` şeklinde güncellenir.
- 🌍 **"VPN Profili Nereden Bulacağım?" Sorununa Yerleşik Çözüm (`Sunucu Bul`):**
  - VPN paneline **Canlı Ücretsiz VPN Sunucu Tarayıcısı** eklendi (`ProxyService.DiscoverVerifiedFreeRelaysAsync`): GeoNode ve ProxyScrape listelerinden çekilen SOCKS5/HTTP adayları `cloudflare.com/cdn-cgi/trace` üzerinden paralel HTTPS gecikme/ülke doğrulamasından geçirilerek çalışan sunucular anında listelenir ve tek tıkla bağlanır.
  - Ayrıca tek tıkla **WARP İndir**, **Tor İndir**, **VPN Eklentisi (Chrome Web Store)** ve `+ Ekle` ile özel WireGuard/SOCKS5/HTTPS profili ekleme kısayolları panel içine eklendi.
- 🐛 **VPN Paneli Açılır Liste (ComboBox) Kapanma Hatası Düzeltildi:**
  - `VpnPrivacyPopup` içinde açılır listeye tıklandığında dışarı tıklama algılayıcısının popup'ı erken kapatmasına yol açan hata, `_comboDropDownOpen` korumasıyla tamamen giderildi.

---

## v4.3.0 — VPN Tünel Merkezi, Kapsamlı Gizlilik Kalkanı & Şeffaflık Raporu
- 🔐 **Opera/Brave Tarzı VPN & Gizlilik Kalkanı (`VPN` Omnibox Rozeti):**
  - **4 Tünel Modu:** Doğrudan, Sistem Proxy, **Özel VPN / SOCKS5 / HTTPS Profilleri** (kullanıcı adı/şifre desteği dahil), **Tor Ağı (`127.0.0.1:9050` / `9150`)** ve **Cloudflare WARP (`127.0.0.1:40000`)**.
  - Yerel WARP/Tor portlarının açık olup olmadığını otomatik algılama, çıkış IP & ülke doğrulama (`FetchTraceAsync`), ve `Chrome Web Store` VPN eklentilerine hızlı erişim.
- 🛡️ **Gelişmiş Gizlilik Sertleştirme:**
  - **HTTPS-Only Modu:** Harici `http://` bağlantıları otomatik `https://` yapar (SSL desteklemeyen adreslerde güvenli geri dönüş korumalı).
  - **URL İzleme Parametre Temizleyici:** `utm_*`, `fbclid`, `gclid`, `dclid`, `yclid`, `msclkid`, `mc_cid`, `mc_eid`, `igshid`, `si`, `mkt_tok` parametrelerini otomatik kırpar.
  - **WebRTC Yerel IP Sızıntı Koruması:** `--force-webrtc-ip-handling-policy=disable_non_proxied_udp` + `--enforce-webrtc-ip-permission-check`.
  - **Parmak İzi & GPC/DNT Koruması:** Tüm isteklerde `DNT: 1` / `Sec-GPC: 1` başlıkları, `getBattery()` engelleme.
  - **Çoklu Şifreli DNS (DoH):** Cloudflare (`1.1.1.1`), Quad9 (`9.9.9.9`), AdGuard DNS veya Sistem DNS.
  - **Çıkışta Gezinme Geçmişini Otomatik Temizleme** seçeneği + tam şeffaflık için [PRIVACY.md](PRIVACY.md).

---

## v4.2.0 — Gerçek CDP DevTools, Chrome/Edge Eklenti Mağazası, 6 Tarayıcı UX Standartları & Sürükle-Bırak Yenilemesi
- 🛠️ **Gerçek Chrome Tarzı Geliştirici Araçları (`F12` / `Ctrl+Shift+I` / Sağ Tık → İncele):**
  - Eski OS pencere bindirme (HWND overlay) yaklaşımı tamamen kaldırıldı; `CoreWebView2` Chrome DevTools Protocol (CDP) kullanan yerleşik `DevToolsPanel` oluşturuldu.
  - **Öğeler** (DOM ağacı, hesaplanan CSS stilleri, canlı satır içi stil editörü), **Konsol + JS REPL**, **Ağ** (istek/yanıt gövdesi ve önbellek devreden çıkarma), **Depo** (Çerezler, LocalStorage, SessionStorage), **Kaynak** (`Ctrl+U`), **Öğe Seçici (`Ctrl+Shift+C`)** ve **Mobil/Tablet Cihaz Emülasyonu**.
  - Sağa (`Dock Right`), alta (`Dock Bottom`) veya harici Tam Chromium DevTools penceresine tek tıkla geçiş.
- 🧩 **Chromium Eklenti Motoru & Mağaza Entegrasyonu (`Ctrl+Shift+E`):**
  - `CoreWebView2EnvironmentOptions.AreBrowserExtensionsEnabled = true` ve `AddBrowserExtensionAsync` ile gerçek Chromium eklenti desteği.
  - **Chrome Web Store**, **Microsoft Edge Add-ons**, `.crx` (CRX2/CRX3) / `.zip` paketleri ve açık eklenti klasörü yükleme.
  - Mağaza sayfalarında üstte tek tıkla **`ED Browser'a Ekle`** algılama çubuğu.
- 🎛️ **6 Tarayıcı (Opera, Brave, Yandex, Chrome, Edge, Firefox) Referanslı Üst Çubuk & Menü:**
  - Adres çubuğu yanına **`− %100 +` Yakınlaştırma**, araç çubuğuna doğrudan **Ekran Görüntüsü**, **Tam Ekran** ve **Eklentiler** butonları eklendi.
  - İsteğe bağlı Opera/Yandex tarzı **Sol Kenar Çubuğu (`Ctrl+Shift+L`)** eklendi.
  - Plain `ContextMenuStrip` yerine modern yuvarlatılmış, ikonlu, kısayol etiketli ve web sayfasına tıklanınca anında kapanan **`AppMenuPopup`** getirildi.
  - Yeni özellikler: **Kapalı Sekmeyi Yeniden Aç (`Ctrl+Shift+T`)**, **Sekme Sabitleme & Ses Kapatma (`🔊/🔇`)**, **Yeni Pencere (`Ctrl+N`)**, **Tarama Verilerini Temizle (`Ctrl+Shift+Del`)**, **Sayfayı Kaydet (`Ctrl+S`) / PDF Olarak Kaydet**, **Sayfa Kaynağı (`Ctrl+U`)**.
- 🔖 **Sorunsuz Yer İmleri Sürükle-Bırak:**
  - WinForms OLE `DoDragDrop` kaldırılıp özel tek yüzeyli **`BookmarkBarControl`** ile doğrudan fare yakalamalı sürükleme getirildi: hayalet önizleme, ekleme çizgisi, klasör içi vurgulama ve taşan yer imleri için `»` menüsü. Yan panel `TreeView` sürükle-bırak ve `Kök Dizine Taşı` düzeltildi.

---

## v4.1.0 — Ultra Düşük RAM Mimarisi, Kurulum Sihirbazı & Açık Kaynak Sürümü
- 🚀 **Yeni Mimari (WinForms GDI+ + Edge WebView2 Chromium Motoru):** Electron kaldırıldı; arayüz tamamen yerel GDI+ vektör çizime taşındı.
- 📦 **Kurulum Sürümü (`ED.Browser.Setup.4.1.0.exe`):** Masaüstü & Başlat Menüsü kısayolları, Windows Uygulamalar listesi kaydı ve `Uninstall.exe --uninstall` kaldırma sihirbazı eklendi.
- 🔔 **Otomatik Güncelleme Bildirimi:** Açılışta ve `Ayarlar → Sistem & Hakkında` içinden GitHub Releases kontrolü (rate-limit korumalı fallback dahil) + uygulama içi güncelleme çubuğu.
- ⚡ **Gelişmiş RAM Yönetimi:**
  - Pasif sekmelerde `MemoryUsageTargetLevel.Low`
  - Otomatik `TrySuspendAsync()` sekme uyutma (`💤`) ve derin bellek boşaltma (`❄️` — `DeepUnload`)
  - Araç çubuğunda canlı `⚡ XX MB` bellek göstergesi ve tek tıkla RAM temizleme
  - `--renderer-process-limit` ayarı
- 🎨 **Modern Arayüz & DPI Uyumluluğu:** Vektör ikonlu hap omnibox, Chrome tarzı sekmeler, koyu/aydınlık tema uyumlu açılır menüler ve 2 sütunlu ayarlar penceresi.
- 🛠️ **Chrome Tarzı Geliştirici Araçları:** `F12`, `Ctrl+Shift+I` ve sağ tık → `İncele` ile tarayıcının sağına sabitlenen, sürüklenebilir ayırıcılı DevTools paneli.
- 🕐 **Gelişmiş Geçmiş:** Anlık arama kutusu, satır üzeri `×` ile tekil kayıt silme ve sağ tık menüsü (`Bu Sitenin Tüm Geçmişini Sil` dahil).
- 🏠 **Kullanıcı Kontrollü Yeni Sekme:** Varsayılan sabit siteler kaldırıldı; `+ Site Ekle` ile kendi site kısayollarını ekleme, düzenleme ve kaldırma.
- 🔖 **Yer İmleri İyileştirmeleri:** Yer imi çubuğunda basılı tutup sürükleyerek sıralama ve klasör içine taşıma, klasör menüsünün fare çıkınca otomatik kapanması, yıldız penceresinden `+ Yeni Klasör` oluşturma.
- 🔐 **Güçlendirilmiş Şifre Kasası:** Sabit şifre anahtarı yerine **AES-256-GCM + Windows DPAPI** ile kullanıcıya özel yerel şifreleme.
- 🛡️ **Genişletilmiş Reklam Engelleyici:** 150+ reklam, takipçi ve telemetri ağı desteği.
- 🌐 **Proxy & Cloudflare DoH:** Doğrudan / Sistem / Özel HTTP-SOCKS5 / Tor (`127.0.0.1:9050`) + Cloudflare DoH (`1.1.1.1`) ve IP test aracı.

---

## v3.1.8 / v3.1.7 *(Eski Electron Nesli)*
- Versiyon yazım hatası düzeltildi
- Ara versiyonlar bu sorunu çözmek içindir

### v3.1.3
- 🐛 İndirilenler paneli açıldığında liste güncel veriyi göstermiyor sorunu düzeltildi
- 🐛 Adres çubuğuna sağ tıkla → Yapıştır ve Git düzeltildi
- ✨ Adres çubuğu sağ tık menüsüne Kes, Kopyala, Tümünü Seç, Temizle eklendi
- 🐛 Tam ekranda ESC tuşuyla çıkış exe versiyonunda çalışmıyordu, düzeltildi
- 🐛 Görev yöneticisinde uygulama adı görünmüyordu, düzeltildi
- ✨ Yeni sekme butonu sekme çubuğuna taşındı
- 🐛 Resimleri Yükle ayarı kapalıyken düzgün çalışmıyordu, düzeltildi
- ✨ Portable sürüm eklendi

### v3.1.1
- ✨ Ekran görüntüsü özelliği eklendi (Tüm sayfa veya alan seçerek kaydetme)
- ✨ Windows Varsayılan Tarayıcı kaydı iyileştirildi

### v3.1.0
- ✨ Şifre Yöneticisi eklendi (AES-256 şifreleme, otomatik doldurma)
- ✨ Diğer tarayıcıdan içe aktarım (Chrome/Edge/Firefox yer imleri ve şifreler)

### v3.0.0 — İlk Sürüm
- 🚀 ED Browser ilk sürüm yayınlandı

---

*ED Browser — Geliştirici: [Erol Dizdar](https://eroldizdar.tr)*
