# 1b-2 — Bildirim alanı (tepsi) simgeleri (tasarım)

Taslak: `assets/1b2-tepsi-taslak.html`. Spike: `docs/superpowers/spikes/2026-11-12-composition-spike.md` ("1b-2 spike").

## Görünüm
- Sağ tarafta, ağ simgesinin solunda; uygulamanın kendi renkli simgesi 16×16 DIP, öğe aralığı 15 DIP (sağ öğelerle aynı),
  üzerine gelince menü başlıklarıyla aynı vurgu.
- Sıra: en eski kayıt en sağda (sistem simgelerine yakın), yeniler sola eklenir.
- En fazla 7 simge görünür; fazlası olursa en solda "»" (Chevron) düğmesi. Basınca gizli simgeler çubukta açılır
  (sol menü başlıkları yer gerekiyorsa mevcut kurala göre gizlenir), yeniden basınca ya da 20 sn sonra kapanır.
- İpucu: üzerine gelip 600 ms beklenince simgenin altında cam baloncuk (12 DIP metin, 9 DIP köşe, odak almaz);
  yalnızca sürüm < 4 ya da NIF_SHOWTIP olan simgelerde (diğerleri kendi açılır penceresini gösterir).
- Yalnızca etkin monitörün çubuğunda; Explorer'ın kendi simgeleri (ses, mikrofon, donanım kaldır) gösterilmez.

## Davranış
- Kendi `Shell_TrayWnd` penceremiz (en üstte, 0×0); gelen her WM_COPYDATA Explorer'ın tepsisine iletilir
  (appbar mesajlarının sonucu Explorer'ınki). Açılışta ve kapanışta TaskbarCreated yayınlanır; kabuk kendi yayınına
  1,5 sn tepki vermez (çubuklar yeniden kurulmaz, görev çubuğu yeniden gizlenmez).
- 1 sn'lik zamanlayıcı en üstte kalmayı denetler; Explorer öne geçerse geri alınır.
- Kimlik: GUID varsa GUID, yoksa (hWnd, uID). NIM_ADD/MODIFY/DELETE/SETVERSION; NIS_HIDDEN gizler; sahibi
  pencere yok olmuşsa simge düşer (zamanlayıcıda IsWindow).
- Tıklama: sol bas/bırak, sağ bas/bırak, çift tık uygulamanın geri çağırma mesajına iletilir
  (sürüm 4: wParam = çapa x/y, lParam = mesaj|uID<<16, bırakınca NIN_SELECT / WM_CONTEXTMENU; eski sürüm: wParam = uID,
  lParam = mesaj). Göndermeden önce AllowSetForegroundWindow(sahip süreç).
- Shell_NotifyIconGetRect (dwData 3): bilinen simgede çubuktaki dikdörtgen, değilse Explorer'a iletilir.
- Bekçi: ana süreç çökerse TaskbarCreated yayınlar (simgeler Explorer'da zaten var, iletim sayesinde).

## Test edilebilir çekirdek (TahoeShell.Core/Tray)
`TrayMessage.TryParse`, `TrayIconStore` (ekle/değiştir/sil/gizle, sıra, simge tutamacı devri), `TrayLayout`
(görünür/taşan), `TrayClick` (sürüme göre gönderilecek mesajlar).
