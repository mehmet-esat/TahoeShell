# 1c kapanış — karanlık mod ve menü çubuğu panelleri (tasarım + plan)

Taslak: `assets/1c-menu-panelleri-tahoe.html`.

## Tasarım
- **Karanlık mod dairesi:** basınca denetim merkezi açık kalır (macOS'taki gibi). Tema yayını sırasında odak kaybı
  kullanıcı kaynaklı değilse (fare düğmesi / Alt / Win basılı değil) panel kapanmaz, odağı geri alır; süre 2,5 sn.
- **Ağ ve ses panelleri** denetim merkeziyle aynı dil:
  - açık durum satır simgesi beyaz daire + mavi simge (TileOnBg/TileOnFg); kapalı daire aynı (%14 beyaz / %8 siyah);
  - ses kaydırıcısı denetim merkezindeki ince iz (9 DIP, solda küçük, sağda büyük hoparlör), satırlarla hizalı
    (RowPadX), üst/alt 6 DIP;
  - seçili ses çıkışında onay işareti yok (Tahoe seçimi simge dairesiyle gösterir);
  - başlık anahtarı mavi kalır (macOS anahtarları vurgu renginde).
- Denetim merkezinin ağ/ses ayrıntıları aynı sınıfları kullandığı için onlar da aynı görünür.

## Plan
1. PanelWindow: `HoldOpenBriefly()` + WA_INACTIVE'de kullanıcı kaynaklı değilse `Foreground.TryActivate`; karanlık mod dairesi çağırır.
2. ListRow açık rengi TileOn; ThinSlider'a `InsetX`/`MarginY`; SoundPanel ve örnek içerik ThinSlider; SliderRow silinir.
3. Derle, test, commit; ekranda doğrulama oyun kapalıyken (sona bırakıldı).
