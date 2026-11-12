# TahoeShell — 1. Aşama (Temel) Tasarımı

Tarih: 2026-11-12 · Durum: taslak, onay bekliyor

## 1. Amaç ve neden

Kullanıcı macOS arayüzünü seviyor ve Windows 11 masaüstünün macOS **Tahoe** gibi görünmesini ve çalışmasını istiyor. Hazır özelleştirme programları (Seelen UI, Windhawk, MyDockFinder vb.) iki sebeple reddedildi: birebir aynı görünmüyorlar ve çok RAM kullanıyorlar. Bu yüzden kendi masaüstü katmanımızı yazıyoruz.

Uygulama yalnızca kullanıcının kendi bilgisayarında kişisel kullanım içindir, dağıtılmayacak.

Görsel referans: kullanıcının paylaştığı Tahoe ekran görüntüsü [assets/tahoe-referans.png](assets/tahoe-referans.png) (şeffaf menü çubuğu, sağ üstte cam denetim merkezi, altta cam dock) ve onaylanan etkileşimli taslak [assets/temel-asama-taslak.html](assets/temel-asama-taslak.html). Taslakta olmayan parçalar (açılır menüler, Wi‑Fi listesi, ses açılır paneli, dock baloncuğu, "kaldır" ipucu, otomatik gizle) aynı cam dilini izler; her biri kodlanmadan önce benzer bir HTML taslağıyla kullanıcıya gösterilir *(benim kararım)*.

Proje üç aşamaya bölündü; bu belge yalnızca **1. aşamayı** kapsar:

1. **Temel** — Liquid Glass sistemi, menü çubuğu, denetim merkezi, dock *(bu belge)*
2. Gezinme — Spotlight tarzı arama, Launchpad, bildirim merkezi
3. Pencereler — uygulama değiştirici, Mission Control, duvar kağıdı/imleç

## 2. Hedefler

- Görüntü Tahoe referansına çok yakın olacak (kullanıcı kaba görünümü kesinlikle istemiyor).
- Denetim merkezindeki kontroller **gerçekten çalışacak** (Wi‑Fi, Bluetooth, ses, parlaklık, medya, karanlık mod…).
- Düşük RAM: tüm 1. aşama açıkken hedef **≤ 50 MB** (Görev Yöneticisi "Bellek" sütunu, boşta).
- **Öncelik sırası (kullanıcının kararı): görünüm > RAM.** Cam efekti hedeflenen kaliteye ancak daha fazla bellekle ulaşıyorsa RAM **80 MB'a kadar** çıkabilir. Gri kutu ya da sade/ucuz görünen cam kabul edilmez.
- Boşta CPU ~%0; animasyonlar akıcı (60 fps).

## 3. Hedef dışı

- Diğer uygulamaların içini değiştirmek (pencere başlıkları, trafik ışığı butonları, sağ tık menüleri, Ayarlar uygulaması, Gezgin içi, giriş ekranı). Kullanıcı bunları açıkça istemiyor.
- Gerçek uygulama menülerini üst çubuğa taşımak (çoğu uygulama dışarı vermiyor).
- Hava durumu (internet servisi gerektirir), pil göstergesi (masaüstü PC).
- Bildirim rozetleri, Spotlight, Launchpad, bildirim merkezi → 2. aşama.
- Dağıtım, kurulum paketi, çoklu kullanıcı.

## 4. Anti-hedefler (çalışsa bile başarısızlık sayılır)

- Gri kutular, keskin köşeler, cam efektinin pencerenin tamamına yayılması gibi "Windows'ta macOS taklidi" görünen hatalar (ilk WPF denemesinin sorunu).
- Hazır programlar kadar RAM tüketmek (100 MB+).
- Uygulama kapanınca ya da çökünce Windows görev çubuğunun kaybolmuş kalması.
- Oyunlarda / tam ekran videoda üstte çubuk kalması.

## 5. Kısıtlar ve ortam

- Windows 11 Pro (build 26300), .NET 10 SDK kurulu, git/node/python mevcut.
- Masaüstü PC, **2 monitör**. Kullanıcının Windows görev çubuğu şu an **üstte**.
- Üçüncü parti özelleştirme yazılımı yok. Microsoft'un kendi NuGet paketleri (CsWinRT, Win2D vb.) kullanılabilir; bağımlılık sayısı minimum.
- Yazı tipi: Windows'un kendi yazı tipi (Segoe UI Variable) yeterli.
- İkonlar: kullanıcı internetten bulup ekleyecek; uygulama ikon klasöründen okur.
- Kullanıcı Türkçe kullanıyor; tüm arayüz metinleri Türkçe.

## 6. Yaklaşımlar

| | Yaklaşım | Artısı | Eksisi |
|---|---|---|---|
| A | WPF (ilk deneme) | En hızlı geliştirme | Arkayı kendi bulanıklaştıramaz, cam yalnızca tüm pencereye; ~80–120 MB |
| **B** | **C# + Win32 pencereler + Windows.UI.Composition, NativeAOT** | Şekle göre gerçek arka plan bulanıklığı (host backdrop), ışık katmanları, ~30–50 MB | Tüm kontroller elle çizilir |
| C | C++ Win32 + DirectComposition/Direct2D | En düşük RAM (~20–30 MB) | Aynı görsel için iş birkaç kat; B'ye göre ~15 MB kazanç buna değmez |

**Seçilen: B** (kullanıcı onayladı). İlk WPF kodu atılacak.

## 7. Tasarım

### 7.1 Ortak altyapı

- **Tek süreç**, tüm yüzeyler (2 menü çubuğu, dock, denetim merkezi, açılır menüler) aynı süreçte; tek UI iş parçacığı + DispatcherQueue.
- Her yüzey bir Win32 penceresi (`WS_EX_NOREDIRECTIONBITMAP | WS_EX_TOOLWINDOW | WS_EX_TOPMOST`, Alt+Tab'da görünmez), içeriği `ICompositorDesktopInterop.CreateDesktopWindowTarget` ile Composition görsel ağacı.
- DPI: Per‑Monitor V2; iki monitörün ölçeği farklı olabilir.
- **NativeAOT** ile tek exe.

### 7.2 Liquid Glass sistemi (tüm parçalar bunu kullanır)

Bir "cam yüzey" bileşeni; her şekil (hap, yuvarlak kutu, daire) için:

1. **Arka plan:** `Compositor.CreateHostBackdropBrush()` → Gauss bulanıklığı + doygunluk artışı (taslaktaki `blur(18px) saturate(190%) brightness(1.08)` hissi), şekle göre kırpılmış (`CompositionGeometricClip` / yuvarlak dikdörtgen geometri).
2. **Tint:** çok hafif beyaz → saydam diyagonal gradyan.
3. **Kenar ışığı:** sol üstte parlak (≈%75 beyaz), sağ altta sönük (≈%28) 1 px iç çizgi; üst kısımda yumuşak radyal parlama.
4. **Gölge:** yumuşak, mavi‑mor tonlu dış gölge (`DropShadow`).
5. Not: Kenarlarda ışık *bükülmesi* (refraction) bu aşamada yok; sonraya bırakılan cila. Host backdrop, Windows "Saydamlık efektleri" kapalıysa düz renge döner — bu durumda yarı saydam düz tint ile zarifçe düşülür.

Değerler (bulanıklık, köşe yarıçapları, opaklıklar, renkler) tek bir tema tanımında tutulur ki görünüm tek yerden ayarlanabilsin.

**Açık ve koyu tema (kullanıcının kararı):** Tüm yüzeyler Windows'un açık/koyu modunu izler — açık modda açık cam + koyu yazı/ikon, koyu modda koyu (füme) cam + beyaz yazı, Tahoe'daki gibi. Mod değişince (denetim merkezindeki düğmeden ya da Windows'tan) yeniden başlatmadan anında, kısa bir geçişle değişir. Tema tanımı baştan iki varyantlı kurulur; her kontrol rengini doğrudan değil tema üzerinden alır. Taslaktaki görünüm açık moddur; koyu mod için kodlamadan önce bir HTML taslağı gösterilir. İstisna: menü çubuğu yazı rengi tema yerine duvar kağıdı parlaklığına göre seçilir (7.3).

**Cam efekti yedek yolu:** İlk denemede host backdrop bulanıklığı küçük hap/dairelerde taslak kalitesine ulaşmazsa sırasıyla denenir: (1) backdrop üstüne ek efekt grafiği (doygunluk/parlaklık), (2) DWM acrylic (`SetWindowCompositionAttribute`, belgelenmemiş), (3) arka planın yakalanıp kendimiz bulanıklaştırılması. Görünüm öncelikli olduğundan (bkz. Hedefler) RAM 80 MB'ı aşmadığı sürece görünüşü en iyi olan seçilir.

### 7.3 Menü çubuğu

- **Her monitörde bir tane**, üstte, ~28 px (DPI'ya göre ölçekli), **tamamen şeffaf zemin** (kullanıcının seçimi A). AppBar olarak üstte yer ayırır, büyütülen pencereler altından başlar.
- **Yazı rengi otomatik:** o monitörün duvar kağıdının üst şeridinin parlaklığına göre beyaz ya da siyah (`IDesktopWallpaper` ile monitör başına duvar kağıdı okunur, duvar kağıdı değişince yeniden hesaplanır). Hafif metin gölgesi.
- **Aktif/pasif:** Ön plandaki pencerenin bulunduğu monitördeki çubuk normal, diğeri soluk (~%55 opaklık).
- **Sol taraf:**
  - Logo simgesi (kullanıcı görseli; yoksa varsayılan basit simge). Menüsü: *Bu Bilgisayar Hakkında* (ms-settings:about), *Sistem Ayarları*, *Uyku*, *Yeniden Başlat…*, *Kapat…*, *Oturumu Kapat*, ayırıcı, *Oturum açınca başlat* (aç/kapa), *TahoeShell'den Çık*.
  - Aktif uygulamanın adı kalın (Gezgin ise "Gezgin"; ad, exe'nin dosya açıklamasından).
  - Genel menüler: Dosya, Düzen, Görünüm, Git, Pencere, Yardım — aktif pencereye uygulanan genel komutlar (ör. Pencere: Küçült/Büyüt/Kapat; Düzen: Geri Al/Kes/Kopyala/Yapıştır/Tümünü Seç kısayolları gönderir; Görünüm: Tam Ekran F11; Git: Masaüstü/Belgeler/İndirilenler/Bu Bilgisayar).
- **Sağ taraf:** **Bildirim alanı simgeleri** (aşağıda), ağ simgesi (tıklayınca ağ paneli), ses simgesi (tıklayınca ses paneli), denetim merkezi düğmesi (açıkken yarı saydam beyaz hap), tarih/saat ("Per 12 Kas 00:33" biçimi). Panel açıkken simgesi de aynı yarı saydam hapla vurgulanır. Paneller onaylanan [assets/1c-paneller-taslak.html](assets/1c-paneller-taslak.html) taslağındaki gibidir.
- **Ağ simgesi o anki bağlantıyı gösterir (kullanıcının onayladığı taslak):** kabloyla bağlıyken kablo (Ethernet) simgesi, yalnız Wi‑Fi bağlıyken Wi‑Fi simgesi (sinyal gücüne göre), hiçbiri yokken üstü çizili Wi‑Fi. Kullanıcının bilgisayarı kabloyla bağlı ve Wi‑Fi kartı boşta; her zaman Wi‑Fi simgesi hep "bağlı değil" görünürdü.
- **Ağ paneli:** üstte kablolu bağlantı satırı (ad, "Bağlı · hız"; kablo yoksa gizli), ayırıcı, "Wi‑Fi" başlığı + anahtar, "Bilinen ağ(lar)" ve "Diğer ağlar" listeleri (simge, ad, kilit; bağlı olan mavi dairede, bağlanırken dönen gösterge), ayırıcı, "Ağ Ayarları…" (`ms-settings:network`). Wi‑Fi kapalıyken listenin yerinde "Wi‑Fi kapalı" yazar.
- **Ses paneli:** "Ses" başlığı, ses kaydırıcısı (sürükleme + fare tekerleği), "Çıkış" başlığı altında çıkış cihazları (seçili olan mavi dairede ve onay işaretli; tıklayınca ses o cihaza geçer), ayırıcı, "Ses Ayarları…" (`ms-settings:sound`). Menü çubuğundaki ses simgesinin üstünde fare tekerleği de sesi değiştirir *(benim kararım)*.
- **Açılır menüler:** cam yüzey, yuvarlak köşeli, seçili satır mavi (#2f6bff), klavye ile gezilebilir, dışarı tıklayınca kapanır.
- **Bildirim alanı (tepsi) simgeleri (kullanıcının kararı):** Görev çubuğu gizlenince kaybolan arka plan uygulaması simgeleri (Discord, Steam, OneDrive, Defender…) macOS'taki menü çubuğu öğeleri gibi **sağ tarafta, Wi‑Fi'nin solunda** küçük simgeler olarak (uygulamanın kendi renkli simgesi) gösterilir. Sol tık / sağ tık / çift tık uygulamaya iletilir, böylece her uygulama kendi menüsünü açar; ipucu metni üzerine gelince cam baloncukta. Uygulama Explorer çalışırken kendi tepsi penceresini oluşturup `Shell_NotifyIcon` mesajlarını alarak ve Explorer'a ileterek (açık kaynak kabuklarda kullanılan yöntem) çalışır; Windows'un kendi Wi‑Fi/ses/pil simgeleri gösterilmez (bizim karşılıklarımız var). Simge çoksa en eski olanlar bir "»" düğmesinin altındaki açılır panele taşınır. Yalnızca aktif menü çubuğunda gösterilir *(benim kararım)*.
- **Tam ekran:** Aynı monitörde tam ekran bir pencere (oyun/video) varsa o monitörün çubuğu gizlenir ve yer ayırmayı bırakır.

### 7.4 Denetim merkezi

Menü çubuğundaki düğmeyle, o monitörün sağ üstünde açılır; büyüyerek açılma animasyonu (sağ üst köşeden, hafif yaylanma). Dışarı tıklayınca/Esc ile kapanır. Yerleşim (onaylanan taslaktaki gibi, 2 sütun):

| Satır | Sol | Sağ |
|---|---|---|
| 1 | Ağ (bağlantıya göre "Ağ · Ethernet" ya da "Wi‑Fi · ağ adı"; ok → ağ ayrıntısı) | Şu an çalan (2 satır yükseklik): kapak, şarkı/sanatçı, geri/oynat‑durdur/ileri |
| 2 | Bluetooth (aç/kapa; ok → cihaz ayrıntısı) | ↑ |
| 3 | Uçak modu (tüm radyolar) | Karanlık mod dairesi + Ekran görüntüsü dairesi |
| 4 | Odak (rahatsız etme) — iki sütun | |
| 5 | Ekran parlaklığı kaydırıcısı — iki sütun | |
| 6 | Ses kaydırıcısı + yanında ok (→ ses çıkışı ayrıntısı) — iki sütun | |

**Ayrıntı görünümleri (onaylanan 1c taslağı):** Ağ kutusuna, Bluetooth kutusuna ya da ses kaydırıcısının yanındaki oka tıklayınca kutular kaybolur ve aynı köşede aynı genişlikte bir ayrıntı paneli büyüyerek açılır; sol üstteki "‹ Başlık" geri götürür, Esc önce geri gider, sonra kapatır *(benim kararım)*. Ağ ayrıntısı ağ paneliyle, ses çıkışı ayrıntısı ses paneliyle aynı içeriktedir. Bluetooth ayrıntısı: başlıkta anahtar, "Cihazlar" altında eşleşmiş cihazlar (tür simgesi, ad, "Bağlı · %pil" ya da "Bağlı değil"; tıklayınca bağlan/kopar, beklerken dönen gösterge), ayırıcı, "Bluetooth Ayarları…" (`ms-settings:bluetooth`). Kutuya tıklamak (ok dahil) ayrıntıyı açar; aç/kapa için kutunun soldaki dairesine tıklanır *(benim kararım, macOS'taki gibi)*.

Çalışma şekli:

- **Wi‑Fi:** `Windows.Devices.Radios` (aç/kapa), `Windows.Devices.WiFi.WiFiAdapter` (tarama, kayıtlı ağlara tek tıkla bağlanma). Windows 11 24H2'den beri ağ taramak ve ağ adını okumak için "Masaüstü uygulamalarının konumuna erişmesine izin ver" açık olmalı; kapalıysa listede bunu açan bir satır gösterilir. **Parola gerektiren yeni bir ağa** tıklanınca kendi metin kutumuzu yazmak yerine Windows'un ağ panelini (`ms-availablenetworks:`) açarız *(benim kararım: Composition'da metin girişi elle yazılması gereken büyük bir iş, bu nadir kullanılır)*.
- **Kablolu bağlantı / hangi simge:** bağlı fiziksel Ethernet bağdaştırıcısı ve hızı `GetIfTable2` ile (sanal Hyper‑V/VPN bağdaştırıcıları sayılmaz); değişiklik `NotifyIpInterfaceChange` bildirimiyle (yoklama yok) *(benim kararım)*.
- **Bluetooth:** `Radios` (aç/kapa), eşleşmiş cihazlar `Windows.Devices.Enumeration` ile listelenir; bağlan/kopar desteklenebildiği ölçüde.
- **Uçak modu:** Windows'un uçak modunu açan genel bir API yok; tüm radyolar `Radios` ile kapatılır/açılır (davranış olarak eşdeğer).
- **Şu an çalan:** `GlobalSystemMediaTransportControlsSessionManager`.
- **Karanlık mod:** `HKCU\...\Themes\Personalize` (`AppsUseLightTheme`, `SystemUsesLightTheme`) + `WM_SETTINGCHANGE "ImmersiveColorSet"`.
- **Ekran görüntüsü:** `ms-screenclip:` başlatır.
- **Odak:** Windows "Rahatsız Etme"yi değiştirmenin belgelenmiş API'si yok. Önce belgelenmemiş yolun (WNF durumu) güvenilirliği denenecek; olmazsa düğme bildirim ayarlarını açar. *Risk olarak işaretli.*
- **Parlaklık:** DDC/CI (`dxva2.dll` `GetMonitorBrightness`/`SetMonitorBrightness`). Kaydırıcı **destekleyen tüm monitörleri birlikte** ayarlar *(benim kararım)*. Hiçbir monitör desteklemiyorsa satır gizlenir. DDC yavaş olduğu için yazmalar kısılır (throttle).
- **Ses:** Core Audio `IAudioEndpointVolume` (seviye, sessiz, değişiklik bildirimi). Çıkış cihazı değiştirme belgelenmemiş `IPolicyConfig` ile (yaygın kullanılan yöntem).

### 7.5 Dock

- **Tek dock**, varsayılan olarak ana monitörün altında ortada. Fare herhangi bir monitörün alt kenarında ~400 ms beklerse dock o monitöre geçer (macOS davranışı); AppBar yer ayırması da onunla taşınır.
- **Görünüm:** cam hap (onaylanan taslak), ikonlar ~52 px taban boyut, çalışanların altında küçük beyaz nokta, ikon üstünde dururken cam baloncukta uygulama adı.
- **Büyüme efekti: varsayılan AÇIK** (kullanıcının seçimi), maks. ~1.75×, kosinüs eğrili yumuşak geçiş; dock sağ tık menüsünden kapatılabilir.
- **İçerik sırası:** sabitlenmiş uygulamalar → sabitlenmemiş çalışan uygulamalar → ayırıcı → Çöp Kutusu.
- **Çalışan uygulama tespiti:** görünür, sahipsiz, araç penceresi olmayan, gizlenmemiş (`DWMWA_CLOAKED`) üst düzey pencereler; exe yoluna (UWP için AppUserModelID'ye) göre gruplanır; olaylar `SetWinEventHook` ile (yoklama yok).
- **Tıklama:** kapalıysa başlatır + 2 kez zıplama animasyonu; açıksa tüm pencerelerini öne getirir (küçültülmüşse geri açar). Ön plana alma kısıtı için standart çözüm kullanılır.
- **Sağ tık menüsü:** açık pencerelerin listesi (birine tıklayınca o öne gelir), *Dock'ta Tut / Dock'tan Kaldır*, *Dosya Konumunda Göster*, *Çıkış* (WM_CLOSE). Boş alana sağ tık: *Büyütmeyi Aç/Kapat*, *Otomatik Gizle*.
- **Düzenleme:** ikonu sürükleyerek sıra değiştirme; dock dışına sürükleyip bırakınca kaldırma (macOS'taki gibi "kaldır" ipucuyla).
- **Çöp Kutusu:** `SHQueryRecycleBin` ile dolu/boş ikonu; tıklayınca `shell:RecycleBinFolder`; sağ tık → *Çöp Kutusunu Boşalt* (Windows onayı ile).
- **Otomatik gizle** (varsayılan kapalı): kapalıyken yer ayırır, açıkken alt kenara gelince kayarak çıkar.

### 7.6 İkonlar

- Klasör: `%APPDATA%\TahoeShell\icons\`. Ad eşleştirme: exe adı küçük harf, ör. `chrome.png`, `discord.png`, `explorer.png`; UWP için paket adı. PNG (tercihen 256 px) veya ICO.
- Bulunamazsa: Windows'un büyük (256 px) ikonu, Tahoe tarzı beyaz yuvarlak kare (squircle) kutunun ortasına oturtulur — uyumsuz durmaması için.
- Klasör izlenir; dosya değişince ikon anında yenilenir.

### 7.7 Windows görev çubuğu

- Çalışırken **her iki** görev çubuğu (`Shell_TrayWnd`, `Shell_SecondaryTrayWnd`) gizlenir ve otomatik gizle durumuna alınır ki çalışma alanı boşalsın.
- Çıkışta eski hali geri yüklenir.
- **Çökme güvenliği:** başlarken diske "değiştirildi" işareti yazılır, temiz çıkışta silinir; bir sonraki açılışta işaret varsa önce görev çubuğu geri yüklenir. Ayrıca `TaskbarCreated` mesajı (Explorer yeniden başladı) gelince yeniden gizlenir.

### 7.8 Ayarlar ve başlangıç

- Ayarlar `%APPDATA%\TahoeShell\config.json` (sabitlenmiş uygulamalar ve sırası, büyütme, otomatik gizle, logo görseli yolu). Ayrı bir ayarlar penceresi bu aşamada yok; ayarlar menülerden değişir *(benim kararım)*.
- Oturum açınca otomatik başlama: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, logo menüsünden aç/kapa.
- İlk açılışta varsayılan sabitlenmiş uygulamalar: Gezgin, Chrome, Discord, Steam, VS Code, Ayarlar (kurulu olanlar).

## 8. Başarı ölçütleri / doğrulama

- RAM: 2 monitör, 2 menü çubuğu, dock, denetim merkezi bir kez açılıp kapanmış halde Görev Yöneticisi "Bellek" ≤ 50 MB (görünüm gerektirirse ≤ 80 MB).
- Açık ve koyu modda tüm yüzeyler doğru temada; mod değişince anında geçiş.
- Discord/Steam gibi tepsi simgeleri menü çubuğunda görünüyor ve tıklayınca kendi menüleri açılıyor.
- Görsel: her parça, onaylanan HTML taslağı ve Tahoe ekran görüntüsüyle yan yana karşılaştırılır; kullanıcı onayı.
- Her kontrol gerçek etkisiyle denenir (Wi‑Fi kapanıyor mu, ses değişiyor mu, monitör parlaklığı değişiyor mu…).
- Çökme simülasyonu (süreci zorla sonlandır) sonrası yeniden açılışta görev çubuğu geri geliyor.
- Tam ekran oyun/video açınca çubuk gizleniyor.

## 9. Riskler / önce denenmesi gerekenler (spike)

1. **NativeAOT + CsWinRT + Composition (+ metin çizimi için Win2D gerekirse)** birlikte AOT derlenebiliyor mu ve RAM hedefi tutuyor mu — ilk iş olarak tek bir cam hap + metin çizen küçük bir deneme ile ölçülmeli. Tutmazsa metin çizimi için Win2D yerine doğrudan Direct2D/DirectWrite interop düşünülür.
2. Host backdrop bulanıklığının görünüşü taslaktaki kadar iyi mi (özellikle hap ve küçük daireler).
3. Odak (rahatsız etme) için belgelenmemiş yol.
4. Ses çıkış cihazı değiştirme (`IPolicyConfig`) ve DDC/CI parlaklık monitörlerde çalışıyor mu.
5. Explorer çalışırken tepsi simgelerini devralma bu Windows sürümünde (build 26300) güvenilir mi; değilse geçici yedek: logo menüsünde "Windows tepsisini göster".
6. Tam ekranda dock da gizlenir; dock'un taşınması ve tam ekran tespiti monitör başına yapılır *(benim kararım)*.

## 10. Builder'a bırakılanlar

Dosya/klasör yapısı, sınıf tasarımı, animasyon zamanlama değerlerinin ince ayarı, menü öğelerinin tam listesi (yukarıdaki çerçevede), hata günlüğü biçimi.
