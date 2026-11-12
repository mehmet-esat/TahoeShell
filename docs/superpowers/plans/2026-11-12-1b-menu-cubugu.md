# TahoeShell 1b — Menü Çubuğu Uygulama Planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Her monitörde, üstte yer ayıran, tamamen şeffaf, duvar kağıdına göre yazı rengi seçen; logo menüsü, aktif uygulama adı, genel menüler, denetim merkezi düğmesi ve saat içeren macOS Tahoe menü çubuğu.

**Architecture:** 1a'nın `ShellHost` / `SurfaceWindow` / `GlassSurface` / `TextVisual` üstüne kurulur. Her monitöre bir `MenuBarWindow` (AppBar). Açılır menüler ortak bir `MenuWindow` (cam, klavyeyle gezilebilir). Saf mantık (saat biçimi, parlaklık eşiği, yerleşim, menü gezinmesi, tam ekran tespiti, uygulama adı) `TahoeShell.Core`'da birim testli; Win32 kısmı elle doğrulanır.

**Tech Stack:** 1a ile aynı (.NET 10 NativeAOT, CsWin32, Windows.UI.Composition, D2D/DirectWrite, xUnit) + WIC (duvar kağıdı örnekleme), `IDesktopWallpaper`.

**Spec:** `docs/superpowers/specs/2026-11-12-tahoeshell-temel-asama-design.md` — 7.3 (menü çubuğu), 7.8 (ayarlar/başlangıç).
**Önceki plan:** `docs/superpowers/plans/2026-11-12-1a-altyapi-ve-cam.md` ve sonuç belgesi `docs/superpowers/spikes/2026-11-12-composition-spike.md`.

**Bu planın dışında (ayrı planlar):** Bildirim alanı (tepsi) simgeleri → **1b-2** (spec 9.5 riski; önce spike). Wi‑Fi listesi ve ses paneli → **1c** (denetim merkeziyle aynı sistem servislerini kullanır). Menü çubuğunda Wi‑Fi ve ses simgeleri bu planda yalnızca simge olarak çizilir; tıklama 1c'de bağlanır.

## Global Constraints

- 1a'nın tüm kısıtları geçerli (Türkçe metin, yalnızca Microsoft paketleri, AOT uyarısı 0, RAM ≤ 50 MB / ≤ 80 MB, tema üzerinden renk).
- Yayın komutu PowerShell'den ve `C:\Program Files (x86)\Microsoft Visual Studio\Installer` PATH'teyken çalışır (Git Bash'ten çalışmaz).
- Windows görev çubuğu kullanıcı ayarıyla **altta + otomatik gizle**; TahoeShell bu ayara dokunmaz.
- Menü çubuğu yüksekliği **28 DIP**, zemin **tamamen şeffaf**; yazı gölgesi `0 0 6px rgba(0,0,0,.18)` (taslak).
- Yazı rengi temadan değil, o monitörün duvar kağıdının üst şeridinin parlaklığından: beyaz `#FFFFFF` veya koyu `#1D1D1F`.
- Pasif monitördeki çubuk opaklığı **0,55**.
- Açılır menü: cam, köşe `Radii.Menu` (12 DIP), seçili satır `#2f6bff` beyaz yazı, ayırıcı tema `Hr` rengi; onaylı taslaktaki dock sağ tık menüsüyle aynı görünüm (yeni taslak gerekmez).
- Saat biçimi: `"ddd d MMM HH:mm"`, tr-TR → `Per 12 Kas 00:33`.
- Tam ekran pencere olan monitörde çubuk gizlenir ve yer ayırmayı bırakır.

## Review Focus

1. **Monitör tak/çıkar veya çözünürlük değişir** → çubuklar yeni monitör düzenine göre yeniden kurulur, eski monitörün AppBar yeri bırakılır (Task 3 elle doğrulama).
2. **TahoeShell çökerse AppBar yeri** → Windows ölü pencerenin AppBar kaydını kendisi temizler mi? Zorla sonlandırmada çalışma alanı geri geliyor mu (Task 3 elle doğrulama; gelmiyorsa bir sonraki açılışta `ABM_REMOVE` + çalışma alanı yenileme).
3. **Duvar kağıdı slayt gösterisi / düz renk / okunamayan dosya** → okunamazsa beyaz yazı + gölge (Task 4 testi `Unreadable_wallpaper_defaults_to_white`).
4. **Aktif uygulamanın dosya açıklaması boş veya erişim reddedildi (yönetici süreci)** → exe adı, uzantısız, baş harfi büyük (Task 5 testi).
5. **Menü açıkken dışarı tıklama, Esc, Alt+Tab, başka monitöre geçiş** → menü kapanır, odak eski pencereye döner, takılı kalan menü yok (Task 6 elle doğrulama).

---

## Dosya yapısı

```
src/TahoeShell.Core/
  MenuBar/ClockFormat.cs          saat metni
  MenuBar/TextTone.cs             parlaklık → beyaz/koyu yazı
  MenuBar/MenuBarLayout.cs        öğe x konumları, sığmayan menülerin düşürülmesi
  MenuBar/AppName.cs              exe yolu + dosya açıklaması → görünen ad
  MenuBar/FullscreenRule.cs       pencere/monitör dikdörtgeni → tam ekran mı
  Menus/MenuItem.cs               menü modeli (komut, ayırıcı, onay işareti, devre dışı)
  Menus/MenuNavigator.cs          klavye gezinmesi
src/TahoeShell/
  Monitors/MonitorManager.cs      monitör listesi, DPI, değişiklik olayı
  MenuBar/AppBar.cs               ABM_NEW/QUERYPOS/SETPOS/REMOVE, ABN_* bildirimleri
  MenuBar/MenuBarWindow.cs        bir monitörün çubuğu
  MenuBar/WallpaperSampler.cs     IDesktopWallpaper + WIC, üst şerit parlaklığı
  MenuBar/ForegroundTracker.cs    EVENT_SYSTEM_FOREGROUND → aktif pencere/monitör/uygulama
  MenuBar/Glyphs.cs               logo, Wi‑Fi, ses, denetim merkezi simgeleri (Composition şekilleri)
  Menus/MenuWindow.cs             cam açılır menü
  Menus/MenuCommands.cs           genel menülerin komutları (SendInput, WM_SYSCOMMAND, kabuk klasörleri, güç)
  Startup/AutoStart.cs            HKCU\...\Run aç/kapa
tests/TahoeShell.Core.Tests/MenuBar*.cs, Menus*.cs
```

---

### Task 1: Saf mantık — saat, yazı tonu, yerleşim, uygulama adı, tam ekran

**Files:** `src/TahoeShell.Core/MenuBar/*.cs`; Test: `tests/TahoeShell.Core.Tests/MenuBarLogicTests.cs`

**Interfaces — Produces:**
- `static string ClockFormat.Format(DateTime local)` (tr-TR sabit)
- `enum TextTone { Light, Dark }`; `static TextTone TextToneRule.For(double meanRelativeLuminance)` — eşik **0,6** (≥ 0,6 → Dark yazı); `static double TextToneRule.RelativeLuminance(ReadOnlySpan<byte> bgra)` (sRGB → doğrusal, 0,2126/0,7152/0,0722, piksel ortalaması)
- `readonly record struct BarItem(string Id, float WidthDip)`; `static MenuBarLayoutResult MenuBarLayout.Arrange(IReadOnlyList<BarItem> left, IReadOnlyList<BarItem> right, float barWidthDip)` → her öğenin `X` değeri ve `Hidden` listesi. Sabitler: kenar boşluğu 16, sol öğe aralığı 17, sağ öğe aralığı 15 (taslaktaki cqw değerlerinin 1000 px karşılığı). Sığmazsa **sağdan başlayarak** sol genel menüler gizlenir; logo ve uygulama adı asla gizlenmez.
- `static string AppName.Display(string exePath, string? fileDescription)` — özel eşleme: `explorer.exe` → `Gezgin`; açıklama boş/null → exe adı uzantısız, ilk harf büyük (tr-TR).
- `static bool FullscreenRule.IsFullscreen(Rect window, Rect monitor, bool isDesktopOrShell)` — pencere monitörü tamamen kaplıyorsa ve masaüstü/kabuk penceresi değilse true.

- [ ] **Step 1: Failing testler**

```csharp
[Fact] public void Clock_matches_taslak() =>
    Assert.Equal("Per 12 Kas 00:33", ClockFormat.Format(new DateTime(2026, 11, 12, 0, 33, 0)));
[Theory, InlineData(0.9, TextTone.Dark), InlineData(0.6, TextTone.Dark), InlineData(0.59, TextTone.Light), InlineData(0.05, TextTone.Light)]
public void Tone_threshold(double lum, TextTone t) => Assert.Equal(t, TextToneRule.For(lum));
[Fact] public void Luminance_of_white_and_black() {
    Assert.Equal(1.0, TextToneRule.RelativeLuminance([255,255,255,255]), 3);
    Assert.Equal(0.0, TextToneRule.RelativeLuminance([0,0,0,255]), 3);
}
[Fact] public void Layout_hides_rightmost_menus_first_and_never_logo_or_app() {
    var left = new BarItem[] { new("logo",15), new("app",60), new("Dosya",40), new("Düzen",40), new("Yardım",45) };
    var right = new BarItem[] { new("clock",110) };
    var r = MenuBarLayout.Arrange(left, right, 330);
    Assert.Contains("Yardım", r.Hidden); Assert.DoesNotContain("logo", r.Hidden); Assert.DoesNotContain("app", r.Hidden);
}
[Fact] public void Layout_right_items_end_at_margin() {
    var r = MenuBarLayout.Arrange([new("logo",15)], [new("a",20), new("clock",110)], 1000);
    Assert.Equal(1000 - 16 - 110, r.X["clock"], 3);
    Assert.Equal(1000 - 16 - 110 - 15 - 20, r.X["a"], 3);
}
[Theory, InlineData(@"C:\Windows\explorer.exe", null, "Gezgin"), InlineData(@"C:\x\chrome.exe", "Google Chrome", "Google Chrome"),
          InlineData(@"C:\x\steam.exe", "", "Steam"), InlineData(@"C:\x\ıslak.exe", null, "Islak")]
public void App_name(string path, string? desc, string expected) => Assert.Equal(expected, AppName.Display(path, desc));
[Fact] public void Fullscreen_rule() {
    var mon = new Rect(0,0,2560,1440);
    Assert.True(FullscreenRule.IsFullscreen(new(0,0,2560,1440), mon, false));
    Assert.False(FullscreenRule.IsFullscreen(new(0,0,2560,1440), mon, true));   // masaüstü
    Assert.False(FullscreenRule.IsFullscreen(new(0,28,2560,1440), mon, false)); // büyütülmüş
}
```
(`Rect` = Core'da `readonly record struct Rect(int Left, int Top, int Right, int Bottom)`.)

- [ ] **Step 2:** `dotnet test --filter MenuBarLogicTests` → derleme hatası.
- [ ] **Step 3:** Uygula.
- [ ] **Step 4:** Aynı komut → PASS.
- [ ] **Step 5:** Commit `feat(core): menü çubuğu saf mantığı`

---

### Task 2: Menü modeli ve klavye gezinmesi

**Files:** `src/TahoeShell.Core/Menus/MenuItem.cs`, `MenuNavigator.cs`; Test: `tests/TahoeShell.Core.Tests/MenuNavigatorTests.cs`

**Interfaces — Produces:**
- `sealed record MenuItem(string Text, Action? Invoke = null, bool IsSeparator = false, bool IsEnabled = true, bool IsChecked = false, string? Shortcut = null, bool IsHeader = false)`; `static MenuItem Separator`.
- `sealed class MenuNavigator(IReadOnlyList<MenuItem> items) { int Selected {get;} void Down(); void Up(); void Home(); void End(); bool Activate(); void HoverAt(int index); }` — ayırıcı, başlık ve devre dışı öğeleri atlar, uçlarda sarar; başlangıçta `Selected = -1`; `Activate` seçili öğenin `Invoke`'unu çağırır ve true döner.

- [ ] **Step 1: Failing testler** — `Down_skips_separators_and_disabled`, `Up_from_none_selects_last`, `Wraps_at_ends`, `Activate_invokes_selected`, `Activate_with_none_selected_returns_false`, `Hover_on_separator_keeps_selection`.
- [ ] **Step 2–4:** RED → uygula → GREEN (`dotnet test --filter MenuNavigatorTests`).
- [ ] **Step 5:** Commit `feat(core): menü modeli ve klavye gezinmesi`

---

### Task 3: Monitörler ve AppBar — her monitörde boş, yer ayıran çubuk

**Files:** `src/TahoeShell/Monitors/MonitorManager.cs`, `src/TahoeShell/MenuBar/AppBar.cs`, `src/TahoeShell/MenuBar/MenuBarWindow.cs` (iskelet), `Program.cs`

**Interfaces:**
- Consumes: `ShellHost`, `SurfaceWindow` (1a).
- Produces:
  - `sealed record MonitorInfo(nint Handle, string DeviceName, Rect Bounds, float Scale, bool IsPrimary)`; `sealed class MonitorManager { IReadOnlyList<MonitorInfo> Monitors; event Action? Changed; MonitorInfo? FromWindow(HWND); }` — `WM_DISPLAYCHANGE` ve `WM_DPICHANGED` sonrası 500 ms gecikmeyle yeniden sayar.
  - `sealed class AppBar : IDisposable { AppBar(HWND window, uint callbackMessage); RECT Reserve(Rect monitor, int heightPx); void Release(); event Action<bool>? FullscreenChanged; }` — `ABM_NEW`, `ABM_QUERYPOS`+`ABM_SETPOS` (üst kenar), `ABN_POSCHANGED`'de yeniden `Reserve`, `ABN_FULLSCREENAPP` → `FullscreenChanged`.
  - `ShellHost` her monitöre bir `MenuBarWindow`; `MonitorManager.Changed`'de hepsini yok edip yeniden kurar.

- [ ] **Step 1:** Uygula; `--gallery` olmadan da çubuklar açılır.
- [ ] **Step 2: Elle doğrulama** (sonuçları sonuç belgesine "1b doğrulama" bölümüne yaz): (1) iki monitörde büyütülmüş pencere 28 DIP altından başlıyor; (2) temiz çıkışta çalışma alanı tam ekrana dönüyor; (3) `Stop-Process -Force` sonrası çalışma alanı geri geliyor mu — gelmiyorsa `Program` açılışında eski çubuk sınıfı için `ABM_REMOVE` + `SPI_SETWORKAREA` yenilemesi ekle ve tekrar dene; (4) Ayarlar → Ekran'dan ikinci monitörün ölçeğini %125 yap → o çubuk doğru yükseklikte (1a'dan devreden karışık DPI doğrulaması), sonra eski ölçeğe döndür.
- [ ] **Step 3:** Commit `feat: monitör yöneticisi ve AppBar menü çubuğu iskeleti`

---

### Task 4: Duvar kağıdına göre yazı rengi

**Files:** `src/TahoeShell/MenuBar/WallpaperSampler.cs`; Test (Core): `MenuBarLogicTests.Unreadable_wallpaper_defaults_to_white` için `TextToneRule.ForOrDefault(double? lum)` (null → Light)

**Interfaces — Produces:** `sealed class WallpaperSampler { double? SampleTopStrip(MonitorInfo m, int stripHeightPx); event Action? WallpaperChanged; }` — `IDesktopWallpaper.GetWallpaper(monitorId)` + `GetPosition` (doldur/sığdır/ortala/döşe/yay); dosyayı WIC ile 1/8 ölçekte çözer, monitörün üst `stripHeightPx` şeridine denk gelen kaynak bölgesinin ortalama parlaklığını döner; düz renk duvar kağıdında `GetBackgroundColor`; hata → null. `WM_SETTINGCHANGE` `SPI_SETDESKWALLPAPER` → `WallpaperChanged`.

- [ ] **Step 1:** Failing test `Unreadable_wallpaper_defaults_to_white`; RED.
- [ ] **Step 2:** `ForOrDefault` + `WallpaperSampler` uygula; GREEN.
- [ ] **Step 3: Elle doğrulama:** koyu duvar kağıdında beyaz, açık duvar kağıdında koyu yazı; duvar kağıdını değiştirince yeniden başlatmadan değişir; iki monitörde farklı duvar kağıdı → farklı ton olabilir.
- [ ] **Step 4:** Commit `feat: duvar kağıdına göre menü çubuğu yazı rengi`

---

### Task 5: Çubuk içeriği — logo, uygulama adı, menü başlıkları, simgeler, saat; aktif/pasif

**Files:** `MenuBarWindow.cs`, `ForegroundTracker.cs`, `Glyphs.cs`

**Interfaces:**
- Consumes: `TextVisual` (Shadow=true), `MenuBarLayout`, `AppName`, `ClockFormat`, `TextToneRule`.
- Produces: `sealed class ForegroundTracker { HWND Foreground; string AppDisplayName; nint MonitorHandle; event Action? Changed; }` (`EVENT_SYSTEM_FOREGROUND`, kendi süreç pencerelerini yok sayar; dosya açıklaması `FileVersionInfo` ile, erişim reddinde `QueryFullProcessImageName` + null açıklama). `static class Glyphs { ShapeVisual Logo(Compositor, float sizePx, Color); ShapeVisual WiFi(...); ShapeVisual Volume(...); ShapeVisual ControlCenter(...); }` — yollar taslaktaki SVG yollarının birebir karşılığı (`docs/superpowers/specs/assets/temel-asama-taslak.html`, `.mb` bölümü). `config.LogoImagePath` varsa logo PNG'den (WIC → drawing surface).
- Saat: bir sonraki dakika başına zamanlanmış `DispatcherQueueTimer`, sonra 60 sn.
- Aktif/pasif: `ForegroundTracker.MonitorHandle` bu monitör değilse `Root.Opacity = 0.55` (150 ms animasyon).
- Fare: `WM_MOUSEMOVE`/`WM_LBUTTONDOWN` ile öğe isabet testi; üzerine gelince öğenin arkasında `rgba(255,255,255,.32)` köşe 8 DIP hap (taslak `.ccbtn.on`).

- [ ] **Step 1:** Uygula. **Step 2: Elle doğrulama:** onaylı taslakla yan yana ekran görüntüsü (iki monitör, açık + koyu duvar kağıdı) → kullanıcıya göster; Chrome/Gezgin/Steam/yönetici olarak açılmış bir uygulama arasında geçişte ad doğru; diğer monitörün çubuğu soluk; saat dakika başında değişiyor. **Step 3:** RAM ölçümü (1a ölçüm komutu) ≤ 50 MB. **Step 4:** Commit `feat: menü çubuğu içeriği, aktif uygulama adı, saat`

---

### Task 6: Cam açılır menü ve menü komutları

**Files:** `src/TahoeShell/Menus/MenuWindow.cs`, `MenuCommands.cs`, `src/TahoeShell/Startup/AutoStart.cs`

**Interfaces:**
- Consumes: `MenuItem`, `MenuNavigator` (Task 2), `GlassSurface(RoundedRect(Radii.Menu))`, `TextVisual`.
- Produces:
  - `sealed class MenuWindow : SurfaceWindow { static void Show(ShellHost host, IReadOnlyList<MenuItem> items, Vector2 anchorPx, MonitorInfo monitor); static void CloseAll(); }` — **etkinleştirilebilir** pencere (klavye için `WS_EX_NOACTIVATE` yok); açılmadan önceki ön plan penceresini saklar, kapanınca ona döner. Kapanma: `WM_ACTIVATE` (WA_INACTIVE), Esc, öğe seçimi, `ForegroundTracker.Changed`. Açıkken çubukta başka başlığa gelince o menüye geçer (macOS davranışı). Satır yüksekliği 24 DIP, yatay iç boşluk 12, kısayol metni sağa yaslı `TextSecondary`.
  - `static class MenuCommands { IReadOnlyList<MenuItem> Logo(ShellHost); File(); Edit(); View(); Go(); Window(); Help(); }` — spec 7.3 listesi:
    - Logo: *Bu Bilgisayar Hakkında* (`ms-settings:about`), *Sistem Ayarları* (`ms-settings:`), ayırıcı, *Uyku* (`SetSuspendState(false,false,false)`), *Yeniden Başlat…* ve *Kapat…* (ikisi de Windows'un kapatma iletişim kutusu: `Shell.Application.ShutdownWindows()` — onayı Windows sorar), *Oturumu Kapat* (`ExitWindowsEx(EWX_LOGOFF)`), ayırıcı, *Oturum açınca başlat* (onay işaretli, `AutoStart`), *TahoeShell'den Çık* (`host.Exit()`; 1a'daki Ctrl+Alt+Shift+Q kısayolu kaldırılır).
    - Dosya: *Yeni Pencere* (Ctrl+N), *Kapat* (Ctrl+W). Düzen: Geri Al/Kes/Kopyala/Yapıştır/Tümünü Seç (Ctrl+Z/X/C/V/A) — `SendInput` ile **saklanan ön plan penceresine**, önce o pencere öne alınır. Görünüm: *Tam Ekran* (F11). Git: Masaüstü, Belgeler, İndirilenler (`SHGetKnownFolderPath`), Bu Bilgisayar (`shell:MyComputerFolder`). Pencere: Küçült/Büyüt/Kapat (`WM_SYSCOMMAND` SC_MINIMIZE/SC_MAXIMIZE veya SC_RESTORE/SC_CLOSE). Yardım: *Windows Yardımı* (`ms-contact-support:` yoksa `https://support.microsoft.com`).
  - `static class AutoStart { bool IsEnabled(); void Set(bool on); }` — `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\TahoeShell` = `"<exe yolu>"`.

- [ ] **Step 1:** Uygula. **Step 2: Elle doğrulama:** Review Focus 5'teki tüm kapanma yolları; Not Defteri'nde Düzen → Tümünü Seç ve Kopyala çalışıyor; Pencere → Küçült; Git → İndirilenler; *Oturum açınca başlat* kaydı ekleyip siliyor (Run anahtarını gözle); *TahoeShell'den Çık* görev çubuğunu geri getiriyor. Uyku/Kapat/Oturumu Kapat **çalıştırılmaz**, yalnızca Kapat… iletişim kutusunun açıldığı görülüp İptal edilir. **Step 3:** Menü ekran görüntüsünü onaylı taslaktaki sağ tık menüsüyle yan yana kullanıcıya göster. **Step 4:** Commit `feat: cam açılır menüler ve menü komutları`

---

### Task 7: Tam ekran ve kapanış

- [ ] **Step 1:** `AppBar.FullscreenChanged(true)` → o monitörün çubuğu `Hide()` + `Release()`; false → `Show()` + `Reserve`. Ayrıca `ForegroundTracker.Changed`'de `FullscreenRule` ile çift kontrol (bazı oyunlar ABN_FULLSCREENAPP göndermez).
- [ ] **Step 2: Elle doğrulama:** YouTube tam ekran (F) ve bir tam ekran oyun → o monitörde çubuk yok, diğer monitörde var; çıkınca geri geliyor.
- [ ] **Step 3:** `dotnet test` tamamı geçiyor; AOT yayın uyarısız; RAM ölçümü (iki çubuk + bir menü açılıp kapanmış) sonuç belgesine.
- [ ] **Step 4:** Commit `feat: tam ekranda menü çubuğunu gizle`; ardından 1b-2 (tepsi simgeleri) planını yaz.
