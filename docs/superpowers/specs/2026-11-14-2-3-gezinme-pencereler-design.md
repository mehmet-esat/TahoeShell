# TahoeShell — 2. aşama (Gezinme) ve 3. aşama (Pencereler) tasarımı

Kullanıcı uyurken "bütün görevleri bitir" dedi (2026-11-14 gecesi); sorulacak kimse olmadığından kararlar
Claude'un, gerekçeleriyle aşağıda. Görsel kaynak: macOS 26 Tahoe tanıtım videosu (özet:
`İndirilenler\_ozetler\…walkthrough.mp4.ozet.md`), kareler ölçülerek.

## 2. aşama

### Spotlight (+ Uygulamalar = Launchpad)
- **Açma:** Alt+Boşluk (Cmd+Boşluk'un karşılığı; Windows'un pencere menüsü kısayolunu devralır), menü
  çubuğunda denetim merkezinin solundaki büyüteç (Tahoe'daki yer), `TahoeShell.exe --spotlight`.
- **Görünüm (videodan):** boşken ekranın %18 yüksekliğinde cam kapsül (400×48) + yanında kapsül yüksekliğinde
  kip daireleri (Uygulamalar, Dosyalar). Yazınca ya da kip seçilince tek panele dönüşür (600 genişlik, köşe 26):
  üstte arama satırı, ince ayırıcı, bölümlü sonuçlar. Seçili satır vurgu mavisi, yazı beyaz.
- **Launchpad kararı:** Tahoe'da Launchpad kalktı, yerine Spotlight'ın "Uygulamalar" kipi geldi (videoda aynı
  pencere, 5 sütunlu ızgara, "Öneriler" + kategoriler). Bu yüzden ayrı tam ekran Launchpad yazılmadı; dock'a
  Finder'ın yanına "Uygulamalar" öğesi eklendi (Tahoe dock'undaki gibi), kendi SVG ikonu.
- **Kaynaklar:** Başlat menüsü kısayolları (.lnk hedefi COM'suz okunur → dock'un Tahoe ikonu bulunur) + Mağaza
  uygulamaları (PackageManager; logolar saydam kenarlarından kırpılır), 30 Windows ayar sayfası (Türkçe ad +
  anahtar sözcük), kullanıcı klasörlerinde dosya araması (50 000 öğe, 5 düzey; Windows Arama dizinine bağımlı
  değil), hesap makinesi (Türkçe ondalık), web araması (Google).
- **Sıralama:** Türkçe harf katlama (ı/İ/ş/ğ/ü/ö/ç); tam > önek > sözcük başı > baş harfler > anahtar sözcük >
  içerir > harf sırası. Zayıf (harf sırası) eşleşme, daha iyi sonuç varsa gösterilmez. Bölümler en iyi
  eşleşmesine göre sıralanır. Açılış sayısı (config `LaunchCounts`) aynı türde öne geçirir ve "Öneriler"i doldurur.
- **Klavye:** ↑↓ (ızgarada ←→), Enter, Ctrl+Enter klasörde göster, Tab/Shift+Tab ya da Ctrl+1/2/3 kip,
  Ctrl+V, Ctrl+Backspace, Esc (metin → kip → kapat).
- Spotlight'taki bir hata kabuğu kapatmaz; yalnızca Spotlight kapanır, günlüğe yazılır.

### Bildirim merkezi
- Menü çubuğundaki saate tıklama (macOS'taki yer), `--notifications`. Denetim merkezi gibi ortak arka panel yok.
- Windows bildirimleri `UserNotificationListener` ile okunur (paketsiz uygulamada çalıştığı denendi). Kart: logo,
  uygulama adı, göreli zaman ("5 dk", "dün"), kalın başlık, gövde (3 satır). Tıklama uygulamayı açar ve bildirimi
  kaldırır; üzerine gelince zaman yerine ×. "Temizle" hepsini siler. Erişim kapalıysa ayara götüren kart.
- Altında takvim aracı: kırmızı ay adı, Pazartesi başlangıçlı ızgara, bugün kırmızı daire.
- Hava durumu gibi ağ isteyen araçlar eklenmedi (dış servis ve anahtar gerekir).

## 3. aşama

### Uygulama değiştirici (Cmd+Tab → Alt+Tab)
- Ayrı iş parçacığında düşük düzey klavye kancası. Yalnızca Alt basılıyken Tab/Esc/oklar yutulur; Alt hiç
  yutulmaz (takılı Alt olmasın), Alt'ın menüyü açmaması için zararsız bir tuş (0xE8) enjekte edilir.
- **Oyun güvenliği:** ön plandaki pencere monitörü tamamen kaplıyorsa kanca hiç karışmaz (Windows'un Alt+Tab'ı).
- Ortada cam şerit, uygulama başına tek ikon (macOS), en son kullanılan sırası; ilk seçili bir önceki uygulama.
  Alt bırakılınca uygulamanın pencereleri öne gelir.

### Mission Control
- Ctrl+Alt+↑ (macOS'taki Ctrl+↑ editörlerde satır taşımayla çakıştığı için), `--mission`.
- Fare hangi monitördeyse oradaki pencereler; canlı DWM küçük resimleri, oran korunarak alanı en iyi kullanan
  ızgarada (büyütme yok). Açılışta yerlerinden kayar (260 ms ease-out), kapanışta geri döner (200 ms); arka plan
  bulanık + karartılmış ve solarak gelir. Üzerine gelince mavi çerçeve + başlık hapı.
- Masaüstleri (Spaces) yok: Windows sanal masaüstlerini değiştirmenin belgelenmiş API'si yok.

### Duvar kağıdı ve imleç
- **Yapılmadı:** Tahoe duvar kağıdı ve macOS imleçleri Apple'ın telifli görselleri; indirip dağıtmak yerine
  kullanıcı kendi duvar kağıdını seçer (menü çubuğu zaten duvar kağıdına göre renk alıyor).

## Komut satırı
`TahoeShell.exe --spotlight | --apps | --notifications | --switcher | --switcher-next | --switcher-cancel | --mission`
çalışan kabuğa kayıtlı pencere mesajıyla iletilir (ek kısayol araçları ve test için).
