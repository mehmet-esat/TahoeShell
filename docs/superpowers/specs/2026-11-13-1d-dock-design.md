# 1d — Dock ve ikonlar (tasarım)

Kaynak: temel aşama spec'i §7.5–7.6. Taslak: `assets/1d-dock-taslak.html` (onaylı `temel-asama-taslak.html` dock'unun devamı).

## Görünüm (DIP)
- Cam hap: köşe 24, iç boşluk dikey 6 / yatay 8, ikon 52, aralık 7, alttan 8 boşluk. Ayırıcı 1×46, %28 beyaz.
- Büyüme (varsayılan açık): en fazla 1,75×, kosinüs eğrisi, etki yarıçapı 3 ikon (≈177 DIP); ikonlar alta hizalı büyür, hap
  genişler. Fare dock'a girince pencere yukarı büyür (büyümüş ikonlar sığsın), çıkınca küçülür — saydam alan başka
  pencerelerin tıklamasını yutmasın.
- Çalışan uygulama: ikonun 1 DIP altında 4 DIP nokta (tema yazı rengi; 6 DIP iç boşluğa sığsın diye).
- Ad etiketi: üzerine gelince ikonun üstünde cam baloncuk (tepsi ipucuyla aynı, 12 DIP).
- İkon: `%APPDATA%\TahoeShell\icons\<exe adı>.png|.ico`; yoksa Windows'un 256 px ikonu kutusuz, tam boyutta (kullanıcı
  2026-11-13: beyaz squircle istemedi; olmazsa temaya uyan cam kutu denenecek). Klasör izlenir. Çöp Kutusu: `trash.png` / `trash-full.png`, yoksa Windows'un stok ikonu.
- Sağ tık menüsü mevcut cam menü, ikonun üstünde açılır.

## Davranış
- Sıra: sabitlenmiş (config `PinnedApps`) → sabitlenmemiş çalışanlar (ilk görülme sırası) → ayırıcı → Çöp Kutusu.
- Çalışan tespiti: görünür, sahipsiz, araç penceresi olmayan, gizlenmemiş (DWMWA_CLOAKED) üst düzey pencereler, exe adına
  göre; UWP çerçevesinde (ApplicationFrameHost) içteki sürecin exe'si. SetWinEventHook olayları 150 ms birleştirilip
  yeniden sayılır (yoklama yok).
- Tıklama: çalışmıyorsa başlat + 2 zıplama; çalışıyorsa tüm pencereleri öne (küçültülmüşse geri aç).
- Başlatma: kayıt tam yolsa doğrudan; değilse config `AppPaths`'te görülen yol, o da yoksa ShellExecute (App Paths).
  URI (`ms-settings:`) ShellExecute; ikonu SystemSettings.exe'den.
- Sağ tık (ikon): açık pencereler (tıklayınca öne), Dock'ta Tut / Dock'tan Kaldır, Dosya Konumunda Göster, Çıkış
  (WM_CLOSE). Boş alan: Büyütme, Otomatik Gizle (işaretli). Çöp Kutusu: Aç, Çöp Kutusunu Boşalt (Windows onayıyla).
- Düzenleme: ikonu sürükleyip sırayı değiştirme (sabitlenmişler arasında); dock dışına (≥ 60 DIP yukarı) bırakınca
  sabitlemeyi kaldırma, sürüklerken ikon yarı saydam.
- Tek dock: ana monitörde; fare başka monitörün alt kenarında 400 ms durursa dock oraya taşınır (pencere yeniden kurulur).
- Otomatik gizle (varsayılan kapalı): kapalıyken AppBar alt kenarda yer ayırır; açıkken yer ayırmaz, dock aşağı kayar,
  alt kenara gelince çıkar, dock'tan çıkınca 500 ms sonra iner.
- Tam ekran: dock'un monitöründeki menü çubuğu tam ekran nedeniyle gizliyse dock da gizlenir.

## Test edilebilir çekirdek (TahoeShell.Core/Dock)
`DockMagnify` (ölçekler), `DockLayout` (konumlar, toplam genişlik), `DockItems` (birleştirme, sabitle/kaldır/taşı),
`DockIconNames` (dosya adı adayları, URI eşlemesi), `AppWindowRule` (pencere süzgeci), `DockEdge` (alt kenar bekleme).
