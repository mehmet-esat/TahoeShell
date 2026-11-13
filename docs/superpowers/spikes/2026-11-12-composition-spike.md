# Spike — Composition cam hap + DirectWrite metin (2026-11-12)

Plan: `docs/superpowers/plans/2026-11-12-1a-altyapi-ve-cam.md`, Task 2. Spec riskleri 9.1 ve 9.2.

## Sonuç özeti

| Soru | Sonuç |
|---|---|
| NativeAOT + CsWinRT + Composition + D2D/DirectWrite birlikte derleniyor mu? | **Evet.** AOT/trim uyarısı 0, tek exe 3,9 MB. |
| RAM (özel çalışma kümesi = Görev Yöneticisi "Bellek", 30 sn boşta) | **16,2 MB** (doygunluk efektli), 16,4 MB (efektsiz). Hedef ≤ 50 MB. |
| Boşta CPU | **%0** |
| Win2D gerekli mi? | Hayır. Metin D2D/DirectWrite → `CompositionDrawingSurface`; efekt grafiği elle yazılmış COM vtable'larıyla (`Glass/ColorMatrixEffect.cs`). |
| Seçilen cam yolu | **Host backdrop + ColorMatrix (doygunluk 1,9, parlaklık 1,08)** — taslaktaki `saturate(190%) brightness(1.08)` karşılığı. |

## Denenen cam yolları

1. **Host backdrop, efektsiz** — `assets/spike-host-duz.png`. Şekil, kenar ışığı, gölge doğru; ama renkler soluk, hafif gri. Taslaktan zayıf.
2. **Host backdrop + ColorMatrix (doygunluk/parlaklık)** — `assets/spike-host-canli.png`. Referans görüntüdeki Tahoe denetim merkezi düğmeleriyle aynı mavi-mor, canlı cam. **Seçildi.** RAM farkı yok.
3. **DWM acrylic** (`SetWindowCompositionAttribute`) — `assets/spike-acrylic.png`. Bulanıklık **tüm pencere dikdörtgenine** uygulanıyor → gri kutu (spec 4 anti-hedefi). **Elendi.**
4. Arka planı yakalayıp kendimiz bulanıklaştırma — 2 numara yeterli olduğu için denenmedi.

## Ortam notları

- NativeAOT için VS 2026 Community'ye `VC.Tools.x86.x64` + Windows 11 SDK 26100 eklendi.
- VS 2026'nın `vcvarsall.bat`'ı `vswhere.exe`'yi PATH'te arıyor; yayın komutu öncesi
  `C:\Program Files (x86)\Microsoft Visual Studio\Installer` PATH'e eklenmeli. Git Bash'ten yayın çalışmaz (`ProgramFiles(x86)` aktarılmıyor) — PowerShell kullan.
- Türkçe Windows'ta `Get-Counter '\Process(...)'` İngilizce sayaç adlarını bulamıyor; ölçüm `Get-CimInstance Win32_PerfFormattedData_PerfProc_Process` (`WorkingSetPrivate`, `PercentProcessorTime`) ile.
- Smart App Control zorunlu modda; ilk `dotnet test` çalıştırmasında test DLL'i bir kez engellendi, tekrarında geçti. Yerel derlenmiş dosyalarda ara sıra görülebilir.

## Ölçüm komutu

```powershell
$p = Start-Process publish\TahoeShell.exe -ArgumentList '--spike','host','1.9','1.08' -PassThru
Start-Sleep 30
$c = Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter "IDProcess=$($p.Id)"
"{0:N1} MB, CPU {1}%" -f ($c.WorkingSetPrivate/1MB), $c.PercentProcessorTime
```

## Sonraki görevlere etkisi

- `GlassStyle.Saturation = 1.9`, `Brightness = 1.08` (Task 3; plan arayüzüne `Brightness` alanı eklenir).
- `GlassSurface` arka planı = `ColorMatrixEffect` fırçası, kaynak `CreateHostBackdropBrush()` (Task 7).
- Spike'ta metin 15 px; taslak ölçüsü Task 6/7 doğrulamasında ayarlanır.

## 1a doğrulama — Task 5 (görev çubuğu)

Ortam kararı (kullanıcı, 2026-11-12): Windows görev çubuğu Ayarlar'dan **alta + otomatik gizle**. Üstteki yerleşik görev çubuğu (`TaskbarLocation=1`) gizliyken ve Windows'un kendi otomatik gizlemesi açıkken bile iki monitörde 48 px ayırıyordu; `ABM_SETSTATE` ve `StuckRects3` bu yapıda etkisiz.

| Senaryo | Sonuç |
|---|---|
| Çalışırken | İki görev çubuğu gizli, çalışma alanı iki monitörde tam ekran |
| İkinci kopya | 2 sn içinde çıktı, görev çubuğuna dokunmadı |
| Temiz çıkış (Ctrl+Alt+Shift+Q) | Görev çubukları geri geldi, işaret silindi |
| Zorla sonlandırma | Görev çubukları gizli kaldı (beklenen), işaret duruyor; yeniden açılış önce geri getirip yeniden gizledi |
| Explorer yeniden başladı | TaskbarCreated ile ikisi de yeniden gizlendi |
| Tema olayı | Task 7 galerisinde görsel olarak doğrulanacak |

## 1a doğrulama — Task 6–7 (metin, cam yüzeyi, galeri)

`TahoeShell.exe --gallery` (çıkış Ctrl+Alt+Shift+Q). 5 cam yüzey (hap, kutucuk, daire, panel, menü) + 9 metin.

| Kontrol | Sonuç |
|---|---|
| Açık tema, referans duvar kağıdı üstünde | `assets/galeri-acik.png` — buzlu lavanta cam, koyu yazı; sağdaki gerçek Tahoe denetim merkeziyle uyumlu |
| Koyu tema | `assets/galeri-koyu.png` — füme cam, beyaz yazı |
| Saydamlık efektleri kapalı | `assets/galeri-saydamlik-kapali.png` — yarı saydam düz dolgu, gri/siyah kutu yok; açınca cam geri geldi |
| Açık↔koyu 5 kez hızlı | `assets/galeri-hizli-gecis.png` — son tema (koyu) doğru, ara renkte kalan yok |
| Türkçe karakterler (ş ğ ı İ ö ç) | Doğru |
| RAM (AOT, 30 sn boşta) | **16,9 MB** özel çalışma kümesi, CPU **%0** |
| AOT/trim uyarısı | 0 |
| Karışık DPI (%100 ↔ %150) | Denenmedi: iki monitör de aynı ölçekte. `WM_DPICHANGED` işleniyor; 1b'de menü çubuğu her monitörde açılınca doğrulanacak |

## 1b doğrulama — menü çubuğu

| Kontrol | Sonuç |
|---|---|
| AppBar | Çalışma alanı üstten 28 px (ana, %100) ve 42 px (ikinci, %150); temiz çıkışta 0; zorla sonlandırmada Windows alanı 1 sn içinde geri verdi |
| Karışık DPI | İkinci monitör %150: çubuk ve metin doğru boyutta (`assets/menubar-ikinci-sol.png`) |
| Yazı tonu | Koyu şeritlerde beyaz yazı; açık duvar kağıdı denenmedi (kullanıcı duvar kağıdı değiştirilmedi; kural birim testli) |
| Aktif uygulama adı | Mağaza Not Defteri "Not Defteri" (AUMID'den), oyun dosya açıklamasından (`assets/menubar-not-defteri.png`) |
| Açılır menüler | Düzen/Logo/Git/Pencere/Görünüm cam menüler (`assets/menu-duzen.png`, `menu-logo.png`) |
| Komutlar | Düzen → Tümünü Seç + Kopyala: Not Defteri metni panoya geçti; Pencere → Küçült; Git → İndirilenler; Oturum açınca başlat kaydı eklendi/silindi |
| Onay | Kapat… → cam onay menüsü (`assets/menu-onay.png`) → Vazgeç: hiçbir şey çalışmadı |
| Kapanma | Esc, dışarı tıklama; odak önceki pencereye döndü |
| Menüler arası geçiş | ← / → ve başlık üzerine gelme (`assets/menu-gecis.png`) |
| Tam ekran | Ana monitörü kaplayan pencere → o çubuk gizlendi, alan bırakıldı (ust=0), ikinci monitör etkilenmedi; kapanınca geri geldi |
| RAM (AOT, iki çubuk + bir menü açılıp kapandı, 30 sn boşta) | Ana **21,1 MB**, bekçi **3,4 MB**, CPU **%0**, AOT uyarısı 0 |

## 1c spike — sistem API'leri (2026-11-12)

Komut: `TahoeShell.exe --spike1c <winrt|audio|policyconfig|ddc|ddcset|focus|focusset>` (sonuç `%APPDATA%\TahoeShell\spike1c.txt`). Hem Debug hem AOT yayında çalıştırıldı; AOT/trim uyarısı **0**.

| Konu | Sonuç |
|---|---|
| `Radio` erişimi | İzinli. İki radyo var: Wi‑Fi **kapalı**, Bluetooth **kapalı** (bilgisayar kabloyla bağlı). |
| Wi‑Fi | `WiFiAdapter` erişimi izinli, 1 bağdaştırıcı; radyo kapalıyken tarama 0 ağ, bağlı profil yok. |
| Şu an çalan (GSMTC) | Çalışıyor: Chrome oturumu, başlık/sanatçı, kapak var, durum Playing. |
| Bluetooth eşleşmiş cihazlar | 0 klasik, 0 LE. `DeviceInformation.FindAllAsync(selector, additionalProperties)` CsWinRT'de `IIterable<string>` CCW'si oluşturamadığı için hata veriyor → ek özellik geçilmez; bağlantı durumu `BluetoothDevice/BluetoothLEDevice.ConnectionStatus` ile okunur. |
| Core Audio + `[GeneratedComInterface]` | Çalışıyor (AOT dahil). Çıkışlar: Dijital Çıkış (ff 8), SAMSUNG (ff 9), Q27G42XNE (ff 9), **Hoparlör** (ff 1, varsayılan). `DeviceDesc` hepsinde benzersiz. |
| `IPolicyConfig` | **Çalışıyor:** varsayılan Dijital Çıkış'a geçti ve geri alındı (kullanıcı izniyle). |
| DDC/CI | Monitörlerden biri destekliyor (0–100, şimdi 35, okuma ~60 ms, yazma ~56 ms, yazma doğrulandı); diğeri `0xC0262582` (DDC/CI yok ya da kapalı). |
| Odak | `FocusSessionManager.IsSupported = true`, okuma çalışıyor, ama `TryStartFocusSession` **"Feature com.microsoft.windows.focussessionmanager.1 is not available"** (Sınırlı Erişim Özelliği, kilit belirteci gerekir). WNF sessiz saat durumu bu yapıda yok (`0xC0000034`). |
| BT ses bağlan/kopar | **Denenemedi** — eşleşmiş Bluetooth cihazı yok. |

**Kararlar (plan Task 1 tablosu):**

| Konu | Seçilen yol |
|---|---|
| Odak | **Yedek:** kutu durum göstermez, tıklayınca `ms-settings:notifications` açar. |
| IPolicyConfig | Çıkış listesi tıklanınca ses o cihaza geçer. |
| DDC/CI | Kaydırıcı yalnızca destekleyen monitörü sürer; hiçbiri desteklemezse satır gizli. |
| BT ses bağlan/kopar | **Yedek:** satıra tıklayınca `ms-settings:bluetooth` açılır (KS oneshot denenemediği için körlemesine yazılmadı). |
| Wi‑Fi tarama | Çalışıyor; radyo kapalıyken "Wi‑Fi kapalı", erişim reddinde konum izni satırı. |

## 1c doğrulama — denetim merkezi, ağ ve ses panelleri (2026-11-13)

Ekran görüntüleri: `assets/1c-denetim-merkezi.png`, `assets/1c-su-an-calan.png`, `assets/1c-bluetooth-ayrinti.png`.

**Genel:** `dotnet test` 114/114; AOT yayın uyarısız. İki monitör, iki çubuk; ağ paneli, ses paneli ve denetim merkezi birer kez açılıp kapandıktan sonra 30 sn boşta ana süreç **26,1 MB** + bekçi 3,5 MB, CPU **%0**. `error.log` boş.

**Gerçek etkisiyle denenen kontroller:** ses kaydırıcısı ve tekerlek, ses çıkışı değiştirme (geri alındı), Wi‑Fi radyosu, kilitli ağa tıklayınca Windows Wi‑Fi paneli, karanlık mod (geri alındı), ekran görüntüsü aracı, uçak modu (izinle, geri alındı), şu an çalan oynat/duraklat (Chrome/YouTube), ekran parlaklığı (DDC 35→60→35), Bluetooth radyosu (aç/kapat). Odak kutusu bildirim ayarlarını açar (yedek yol).

| Review Focus | Sonuç |
|---|---|
| 1. Wi‑Fi kartı yok / konum izni kapalı | **Denenmedi** (kart var, izin açık). Radyo kapalıyken "Wi‑Fi kapalı" satırı görüldü, dönen gösterge yok. |
| 2. Varsayılan ses cihazı dışarıdan değişir | **Geçti** — panel açıkken Windows ayarından değiştirildi, liste anında güncellendi, hata yok. |
| 3. DDC/CI desteklemeyen monitör | **Geçti** — ikinci monitör DDC'yi desteklemiyor (`0xC0262582`); kaydırıcı birinciyi sürdü, hızlı sürüklemede (1 sn'de 60 hareket) arayüz takılmadı. |
| 4. Art arda hızlı tıklama | **Geçti** (Bluetooth anahtarı: ikinci tıklama yok sayıldı, son durum gerçek durumla aynı). Gözlem: Task 6'da yeni açılan panelde ilk tıklama iki kez kayboldu (Wi‑Fi anahtarı, uçak modu), yeniden üretilemedi. |
| 5. Panel açıkken tema / monitör düzeni / Explorer | Tema: **geçti** (denetim merkezi açıkken karanlık mod değişti, anında uygulandı). Monitör düzeni değişimi ve Explorer yeniden başlaması panel açıkken **denenmedi** (menülerle aynı yol 1b'de denendi). |

**Denenmedi:** şarkı ileri/geri (kullanıcının çalma sırasını değiştirir) ve şarkı değişince güncelleme, oturum yokken "Çalan bir şey yok", kayıtlı Wi‑Fi ağına bağlanma, kablo çıkınca Wi‑Fi simgesi, eşleşmiş Bluetooth cihaz listesi (bu bilgisayarda eşleşmiş cihaz yok).

## 1b-2 spike — tepsi simgelerini devralma (2026-11-13, build 26300)
`TahoeShell.exe --spike1b2 12` (`src/TahoeShell/Dev/Spike1b2.cs`): kendi `Shell_TrayWnd` penceremiz (WS_EX_TOPMOST, 0×0
popup) açıldı, `FindWindow("Shell_TrayWnd")` bizi döndürdü, `TaskbarCreated` yayınlandı, 12 sn'de 26 Shell_NotifyIcon
kaydı (11 kaynak: Steam, Discord, Blitz, Razer, bdagent, ltk-manager, SecurityHealthSystray, pythonw, claude,
TranslucentTB, explorer) ve 57 appbar mesajı alındı; hepsi Explorer'ın tepsisine iletildi, sonunda pencere kapatılıp
yeniden yayın yapıldı (uygulamalar simgelerini Explorer'a geri ekledi).
- **Sonuç: çalışıyor.** İmza 0x34753423, veri 1484 bayt (NOTIFYICONDATA32 + 520 bayt ek); szTip 24, sürüm 800,
  GUID 936 ofsetinde doğru okundu. Simgeler 32 bit HICON.
- Sürüm 4 (NIN_SELECT/WM_CONTEXTMENU) ve sürüm 0 (eski fare mesajları) uygulamalar karışık.
- Explorer'ın kendi simgeleri de bu yoldan geliyor (Hoparlör, mikrofon kullanımı, Donanımı Güvenle Kaldır;
  GUID 7820ae7x) → sahibi explorer olanlar gösterilmez.
- **Risk:** Explorer tepsisi 12 sn'de 2 kez öne geçti (büyük olasılıkla çalışan kabuğun TaskbarCreated üzerine
  görev çubuğunu yeniden gizlemesi); arada gelen kayıtlar yalnızca Explorer'a gider. Kabukta: zamanlayıcı ile
  en üstte kalma + kendi yayınımıza tepki vermeme.
- Uygulama kendi appbar'ımızın (menü çubuğu) SHAppBarMessage'larını da alıyor → dwData 0 mutlaka Explorer'a iletilip
  sonucu döndürülmeli.
