# TahoeShell 1a — Altyapı ve Liquid Glass Uygulama Planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Eski WPF kodunu atıp NativeAOT + Win32 + Windows.UI.Composition üzerine kurulu, görev çubuğunu güvenle gizleyen, açık/koyu temalı gerçek Liquid Glass yüzeyleri ve metin çizebilen çalışan bir kabuk iskeleti kurmak.

**Architecture:** Tek süreç, tek UI iş parçacığı (DispatcherQueue + Win32 mesaj döngüsü). Her yüzey bir Win32 penceresi; içeriği `ICompositorDesktopInterop` ile bağlanan Composition görsel ağacı. Saf mantık (tema, ayarlar, çökme işareti) Win32'den bağımsız `TahoeShell.Core` kütüphanesinde ve birim testli; Win32/Composition kodu `TahoeShell` exe'sinde ve elle doğrulanır.

**Tech Stack:** .NET 10 (SDK 10.0.403), C#, NativeAOT, CsWinRT Windows SDK projeksiyonları (`net10.0-windows10.0.26100.0`), Microsoft.Windows.CsWin32 (P/Invoke üretici), Direct2D/DirectWrite (metin), System.Text.Json kaynak üretici, xUnit.

**Spec:** `docs/superpowers/specs/2026-11-12-tahoeshell-temel-asama-design.md` (özellikle 7.1, 7.2, 7.7, 7.8, 9.1, 9.2)

**Bu plan 1. aşamanın ilk parçasıdır.** Kalan planlar spike sonucuna göre yazılır: **1b** Menü çubuğu + açılır menüler + tepsi simgeleri, **1c** Denetim merkezi, **1d** Dock + ikonlar.

## Global Constraints

- Tüm arayüz metinleri Türkçe; kod tanımlayıcıları İngilizce.
- Üçüncü parti özelleştirme yazılımı yok; NuGet yalnızca Microsoft paketleri (CsWin32, CsWinRT/Windows SDK, xUnit test için).
- **Win2D kullanılmaz** (karar, bu plan): Win2D masaüstünde yalnızca `Microsoft.UI.Composition` ile çalışır, biz `Windows.UI.Composition` kullanıyoruz. Metin Direct2D/DirectWrite → `CompositionDrawingSurface` ile çizilir (spec 9.1'deki yedek yol birincil yol olur).
- Yayın: `dotnet publish -c Release -r win-x64` ile `PublishAot=true`, AOT/trim uyarısı **sıfır**.
- RAM: boşta Görev Yöneticisi "Bellek" (özel çalışma kümesi) ≤ 50 MB; cam kalitesi gerektirirse ≤ 80 MB. Görünüm > RAM.
- Pencere stilleri: `WS_EX_NOREDIRECTIONBITMAP | WS_EX_TOOLWINDOW | WS_EX_TOPMOST` (+ `WS_EX_NOACTIVATE` yüzeyler odak çalmasın diye), Alt+Tab'da görünmez.
- DPI: Per-Monitor V2 (app.manifest).
- Yazı tipi: Segoe UI Variable.
- Her renk/opaklık/yarıçap tema tanımından okunur; kodda sabit renk yok.
- Ayarlar ve işaretler `%APPDATA%\TahoeShell\` altında.
- Cam yüzeyde keskin köşe, dikdörtgen gölge, gri kutu = başarısızlık (spec 4).

## Review Focus

1. **İkinci kopya başlatılır** → hemen çıkar; görev çubuğuna dokunmaz, ilk kopyanın kaydettiği "özgün durum"un üstüne yazmaz (Task 4 ve Task 5'te test).
2. **Çökme sonrası, işaret içinde özgün durum "gizli değil"** → bir sonraki açılış görev çubuğunu özgün durumuna döndürür; çökme sırasında gizli hali "özgün" sanmaz (Task 4 testi).
3. **Explorer çalışırken yeniden başlar** (`TaskbarCreated`) → görev çubukları yeniden gizlenir, yüzeyler yerinde kalır (Task 5 elle doğrulama).
4. **Windows "Saydamlık efektleri" kapalı** → cam yarı saydam düz tinte düşer, gri/siyah kutu yok; açılınca geri gelir (Task 7 elle doğrulama + Task 2 testi).
5. **Tema geçiş animasyonu sürerken tema tekrar değişir** → son tema doğru biter, ara renkte takılmaz (Task 2 testi `Lerp` + Task 7 doğrulama).
6. **config.json bozuk/yarım** → varsayılanlarla açılır, bozuk dosya `.bak` olarak saklanır (Task 3 testi).

---

## Dosya yapısı

```
TahoeShell.sln
.gitignore                      (bin/ obj/ .superpowers/ publish/)
src/TahoeShell.Core/            saf mantık, Win32 yok
  TahoeShell.Core.csproj        net10.0
  Theming/ThemeMode.cs          enum Light, Dark
  Theming/Rgba.cs               renk struct + Lerp
  Theming/GlassStyle.cs         bir temadaki tüm cam değerleri (record)
  Theming/Themes.cs             Light/Dark varsayılanları + For(mode)
  Config/ShellConfig.cs         ayar modeli + JSON kaynak üretici bağlamı
  Config/ConfigStore.cs         yükle/kaydet
  Taskbar/TaskbarMarker.cs      çökme işareti dosyası
src/TahoeShell/                 exe, Win32 + Composition
  TahoeShell.csproj             net10.0-windows10.0.26100.0, PublishAot
  app.manifest                  PerMonitorV2, Win10+ uyumluluk
  NativeMethods.txt             CsWin32 API listesi
  Program.cs                    giriş, tek kopya, mesaj döngüsü
  Interop/ComInterop.cs         ICompositorDesktopInterop, ICompositorInterop, ICompositionDrawingSurfaceInterop ([GeneratedComInterface])
  Hosting/ShellHost.cs          DispatcherQueue, Compositor, D2D cihazı, yaşam döngüsü
  Hosting/SurfaceWindow.cs      Win32 pencere + DesktopWindowTarget taban sınıfı
  Hosting/SystemSettingsWatcher.cs  tema + saydamlık değişikliği
  Taskbar/TaskbarController.cs  Shell_TrayWnd gizle/geri yükle
  Glass/GlassShape.cs           Pill, RoundedRect(radius), Circle
  Glass/GlassSurface.cs         cam görsel ağacı
  Text/TextVisual.cs            DirectWrite ile metin görseli
  Dev/GalleryWindow.cs          cam şekillerini gösteren geliştirme penceresi
tests/TahoeShell.Core.Tests/    xUnit
docs/superpowers/spikes/2026-11-12-composition-spike.md   spike ölçümleri
```

---

### Task 1: Depo temizliği ve iskelet

**Files:**
- Delete: `App.xaml`, `App.xaml.cs`, `AssemblyInfo.cs`, `DockWindow.xaml(.cs)`, `MenuBarWindow.xaml(.cs)`, `Native.cs`, `TahoeShell.csproj`, `macos-look.ps1` (hazır programları kuran reddedilmiş betik), `bin/`, `obj/`
- Create: `.gitignore`, `TahoeShell.sln`, `src/TahoeShell.Core/TahoeShell.Core.csproj`, `src/TahoeShell/TahoeShell.csproj`, `src/TahoeShell/app.manifest`, `src/TahoeShell/NativeMethods.txt`, `src/TahoeShell/Program.cs`, `tests/TahoeShell.Core.Tests/TahoeShell.Core.Tests.csproj`, `tests/TahoeShell.Core.Tests/SmokeTests.cs`

**Interfaces:**
- Produces: derlenen çözüm; `TahoeShell.Core` namespace kökü; test projesi Core'a referans verir.

- [ ] **Step 1:** Eski dosyaları sil, `git init`, `.gitignore` yaz (`bin/`, `obj/`, `.superpowers/`, `publish/`, `*.user`, `.vs/`).
- [ ] **Step 2:** Projeleri oluştur. `TahoeShell.csproj`: `OutputType=WinExe`, `TargetFramework=net10.0-windows10.0.26100.0`, `PublishAot=true`, `Nullable=enable`, `AllowUnsafeBlocks=true`, `ApplicationManifest=app.manifest`, `InvariantGlobalization=false` (Türkçe tarih biçimi için), paket `Microsoft.Windows.CsWin32`. `Program.cs` şimdilik boş `Main` döner.
- [ ] **Step 3:** Smoke testi yaz: `Assert.True(typeof(TahoeShell.Core.Theming.ThemeMode).IsEnum)` — derlenmesi için `ThemeMode { Light, Dark }` enum'unu ekle.
- [ ] **Step 4:** Çalıştır: `dotnet build TahoeShell.sln` → 0 hata; `dotnet test` → 1 geçti.
- [ ] **Step 5:** Çalıştır: `dotnet publish src/TahoeShell -c Release -r win-x64 -o publish` → AOT uyarısı yok, `publish/TahoeShell.exe` var.
- [ ] **Step 6:** Commit: `chore: eski WPF kodunu kaldır, NativeAOT iskeletini kur`

---

### Task 2: Spike — tek cam hap + metin, RAM ve görünüm ölçümü (KARAR KAPISI)

Bu görev spec 9.1 ve 9.2 risklerini kapatır. Kod sonraki görevlerde temizlenip yeniden kullanılacak ama burada amaç **ölçmek**. Sonuç olumsuzsa plan durur, kullanıcıyla konuşulur.

**Files:**
- Create: `src/TahoeShell/Interop/ComInterop.cs`, `src/TahoeShell/Spike/SpikeWindow.cs` (Task 7'den sonra silinir), `docs/superpowers/spikes/2026-11-12-composition-spike.md`
- Modify: `src/TahoeShell/Program.cs`, `NativeMethods.txt`

**Interfaces:**
- Produces (Task 5–8 kullanır, aynı imzalarla):
  - `[GeneratedComInterface] partial interface ICompositorDesktopInterop { void CreateDesktopWindowTarget(HWND hwnd, [MarshalAs(Bool)] bool isTopmost, out nint target); }` IID `29E691FA-4567-4DCA-B319-D0F207EB6807`
  - `ICompositorInterop` IID `25297D5C-3AD4-4C9C-B5CF-E36A38512330` → `CreateGraphicsDevice(nint renderingDevice, out nint graphicsDevice)`
  - `ICompositionDrawingSurfaceInterop` IID `FD04E6E3-FE0C-4C3C-AB19-A07601A576EE` → `BeginDraw(RECT* updateRect, in Guid iid, out nint updateObject, out POINT offset)`, `EndDraw()`, `Resize(SIZE)`
  - WinRT nesnesinden ham arayüze: `WinRT.MarshalInterface<T>` değil, `((WinRT.IWinRTObject)obj).NativeObject.GetRef()` + `ComWrappers`/`StrategyBasedComWrappers` ile `QueryInterface`. Bu çözüm `ComInterop.As<T>(object winrtObj)` yardımcısında toplanır.

- [ ] **Step 1:** UI iş parçacığında `CreateDispatcherQueueController(DQTYPE_THREAD_CURRENT, DQTAT_COM_STA)`, ardından `new Compositor()`.
- [ ] **Step 2:** 320×64 px hap pencere (Global Constraints'teki stiller), `DwmSetWindowAttribute(DWMWA_USE_HOSTBACKDROPBRUSH=17, TRUE)`, `CreateDesktopWindowTarget`, kök `ContainerVisual`.
- [ ] **Step 3:** Hap: `SpriteVisual` + `Compositor.CreateHostBackdropBrush()`, `CompositionGeometricClip` ← `CompositionRoundedRectangleGeometry` (CornerRadius = yükseklik/2). Üstüne `CompositionLinearGradientBrush` tint, `ShapeVisual` ile 1 px kenar çizgisi (`StrokeBrush` sol üst %75 beyaz → sağ alt %28), `DropShadow` (şekle uyan maske: `CompositionVisualSurface` veya aynı geometrinin `ShapeVisual`'ından).
- [ ] **Step 4:** Metin: `D3D11CreateDevice(BGRA_SUPPORT)` → `D2D1CreateDevice` → `ICompositorInterop.CreateGraphicsDevice` → `CompositionDrawingSurface` (B8G8R8A8, Premultiplied) → `BeginDraw` ile `ID2D1DeviceContext` alıp DirectWrite `IDWriteTextLayout` ("Per 12 Kas 00:33", Segoe UI Variable, 13 DIP) çiz. D2D/DWrite COM arayüzleri CsWin32'den (`NativeMethods.txt`: `D2D1CreateFactory`, `DWriteCreateFactory`, `D3D11CreateDevice`, `ID2D1DeviceContext`, `IDWriteTextLayout` …).
- [ ] **Step 5:** AOT yayınla ve çalıştır; renkli duvar kağıdı önünde ekran görüntüsü al (`docs/superpowers/spikes/assets/spike-hap.png`), `docs/superpowers/specs/assets/temel-asama-taslak.html` ile yan yana koy.
- [ ] **Step 6:** RAM ölç (30 sn boşta sonra):
  `(Get-Counter '\Process(TahoeShell)\Working Set - Private').CounterSamples.CookedValue / 1MB`
  Ayrıca CPU: `(Get-Counter '\Process(TahoeShell)\% Processor Time' -SampleInterval 5).CounterSamples.CookedValue` ≈ 0.
- [ ] **Step 7:** Bulanıklık yetersizse spec 7.2 yedek sırasını dene ve her birini ölç: (1) `CompositionEffectBrush` ile host backdrop üstüne doygunluk — Win2D olmadığından `IGraphicsEffect` + `IGraphicsEffectD2D1Interop`'u Saturation efekti (CLSID_D2D1Saturation `5CB2D9CF-327D-459F-A0CE-40C0B2086BF7`) için kendimiz uygularız; (2) DWM acrylic `SetWindowCompositionAttribute(WCA_ACCENT_POLICY, ACCENT_ENABLE_ACRYLICBLURBEHIND)`.
- [ ] **Step 8:** Sonuçları `docs/superpowers/spikes/2026-11-12-composition-spike.md`'ye yaz: AOT uyarıları, RAM, CPU, denenen cam yolları ve ekran görüntüleri, seçilen yol.
- [ ] **Step 9 (KAPI):** Ekran görüntüsünü ve ölçümleri kullanıcıya göster. Kullanıcı görünümü onaylamadan veya RAM > 80 MB ise Task 3'e geçme.
- [ ] **Step 10:** Commit: `spike: Composition cam hap + DirectWrite metin, ölçümler`

---

### Task 3: Tema tanımı (açık/koyu) ve geçiş aradeğeri

Koyu mod değerleri, kodlamadan önce kullanıcıya gösterilen **koyu mod HTML taslağından** alınır (hub'daki açık iş).

**Files:**
- Create: `src/TahoeShell.Core/Theming/Rgba.cs`, `GlassStyle.cs`, `Themes.cs`
- Test: `tests/TahoeShell.Core.Tests/ThemeTests.cs`

**Interfaces:**
- Produces:
  - `readonly record struct Rgba(byte R, byte G, byte B, byte A)` + `static Rgba Lerp(Rgba a, Rgba b, double t)` (t 0..1'e kırpılır, kanal başına yuvarlama)
  - `sealed record GlassStyle(Rgba TintTop, Rgba TintBottom, Rgba EdgeLightStrong, Rgba EdgeLightWeak, Rgba TopGlow, Rgba ShadowColor, float ShadowBlur, float ShadowOffsetY, float BlurAmount, float Saturation, Rgba FallbackFill, Rgba Text, Rgba TextSecondary, Rgba Accent)` + `static GlassStyle Lerp(GlassStyle a, GlassStyle b, double t)`
  - `static class Themes { GlassStyle Light; GlassStyle Dark; GlassStyle For(ThemeMode m); }`
  - `static class Radii { const float Menu = 12, Panel = 22, Tile = 16; }` (DIP; hap = yükseklik/2)

- [ ] **Step 0:** Koyu mod HTML taslağı hazırla (onaylı açık taslağın koyu karşılığı: füme cam, beyaz yazı) ve Artifact olarak kullanıcıya göster; onaylanan renkleri not al.
- [ ] **Step 1: Failing testler**

```csharp
[Fact] public void Light_values_match_spec() {
    Assert.Equal(new Rgba(255,255,255,191), Themes.Light.EdgeLightStrong); // ≈%75
    Assert.Equal(new Rgba(255,255,255,71),  Themes.Light.EdgeLightWeak);   // ≈%28
    Assert.Equal(new Rgba(0x2f,0x6b,0xff,255), Themes.Light.Accent);
    Assert.Equal(1.9f, Themes.Light.Saturation);
}
[Fact] public void For_returns_matching_theme() {
    Assert.Same(Themes.Dark, Themes.For(ThemeMode.Dark));
}
[Fact] public void Text_contrasts_with_theme() {
    Assert.True(Themes.Light.Text.R < 64);   // koyu yazı
    Assert.True(Themes.Dark.Text.R > 191);   // beyaz yazı
}
[Theory, InlineData(-1, 0), InlineData(0, 0), InlineData(1, 255), InlineData(2, 255)]
public void Lerp_clamps(double t, byte expected) =>
    Assert.Equal(expected, Rgba.Lerp(new(0,0,0,0), new(255,255,255,255), t).R);
[Fact] public void Style_lerp_endpoints_equal_inputs() {
    Assert.Equal(Themes.Light, GlassStyle.Lerp(Themes.Light, Themes.Dark, 0));
    Assert.Equal(Themes.Dark,  GlassStyle.Lerp(Themes.Light, Themes.Dark, 1));
}
[Fact] public void Fallback_fill_is_not_transparent_and_not_gray_box() {
    foreach (var s in new[]{Themes.Light, Themes.Dark}) {
        Assert.InRange(s.FallbackFill.A, 200, 245);    // yarı saydam ama okunur
    }
}
```

- [ ] **Step 2:** `dotnet test --filter ThemeTests` → derleme hatası/FAIL.
- [ ] **Step 3:** Türleri yaz; açık değerler spec 7.2 + onaylı taslaktan, koyu değerler Step 0'dan. `BlurAmount` spike'ta seçilen değer.
- [ ] **Step 4:** `dotnet test --filter ThemeTests` → PASS.
- [ ] **Step 5:** Commit: `feat(core): açık/koyu cam teması ve geçiş aradeğeri`

---

### Task 4: Ayarlar ve çökme işareti

**Files:**
- Create: `src/TahoeShell.Core/Config/ShellConfig.cs`, `ConfigStore.cs`, `src/TahoeShell.Core/Taskbar/TaskbarMarker.cs`
- Test: `tests/TahoeShell.Core.Tests/ConfigStoreTests.cs`, `TaskbarMarkerTests.cs`

**Interfaces:**
- Produces:
  - `sealed class ShellConfig { List<string> PinnedApps; bool Magnification = true; bool AutoHideDock = false; string? LogoImagePath; }` — `PinnedApps` varsayılanı `["explorer.exe","chrome.exe","discord.exe","steam.exe","code.exe","ms-settings:"]` (kurulu olmayanların elenmesi 1d'nin işi).
  - `[JsonSerializable(typeof(ShellConfig))] partial class ShellConfigJsonContext : JsonSerializerContext`
  - `sealed class ConfigStore(string directory) { ShellConfig Load(); void Save(ShellConfig c); }` — Save atomik (`config.json.tmp` yaz → `File.Move(overwrite:true)`).
  - `sealed record TaskbarOriginalState(bool WasAutoHide)`
  - `sealed class TaskbarMarker(string directory) { bool TryReadStale(out TaskbarOriginalState state); void Write(TaskbarOriginalState s); void Clear(); }` — dosya `taskbar-modified.json`.

- [ ] **Step 1: Failing testler** (her test kendi geçici klasörünü kullanır)

```csharp
[Fact] public void Missing_file_gives_defaults() {
    var c = new ConfigStore(tmp).Load();
    Assert.True(c.Magnification); Assert.False(c.AutoHideDock);
    Assert.Equal("explorer.exe", c.PinnedApps[0]);
}
[Fact] public void Roundtrip_preserves_values() { /* PinnedApps sırası, Magnification=false */ }
[Fact] public void Corrupt_file_gives_defaults_and_keeps_backup() {
    File.WriteAllText(Path.Combine(tmp,"config.json"), "{ yarım");
    var c = new ConfigStore(tmp).Load();
    Assert.True(c.Magnification);
    Assert.True(File.Exists(Path.Combine(tmp,"config.json.bak")));
}
[Fact] public void Marker_absent_means_no_stale_state() =>
    Assert.False(new TaskbarMarker(tmp).TryReadStale(out _));
[Fact] public void Marker_survives_crash_and_returns_original() {
    new TaskbarMarker(tmp).Write(new(WasAutoHide:false));
    Assert.True(new TaskbarMarker(tmp).TryReadStale(out var s));   // yeni süreç
    Assert.False(s.WasAutoHide);
}
[Fact] public void Clear_removes_marker() { /* Write, Clear, TryReadStale == false */ }
[Fact] public void Unreadable_marker_assumes_not_autohide() {
    File.WriteAllText(Path.Combine(tmp,"taskbar-modified.json"), "çöp");
    Assert.True(new TaskbarMarker(tmp).TryReadStale(out var s));
    Assert.False(s.WasAutoHide);   // güvenli taraf: görev çubuğunu göster
}
```

- [ ] **Step 2:** `dotnet test --filter "ConfigStoreTests|TaskbarMarkerTests"` → FAIL.
- [ ] **Step 3:** Uygula (yalnızca kaynak üretici JSON; reflection yok).
- [ ] **Step 4:** Aynı komut → PASS.
- [ ] **Step 5:** Commit: `feat(core): ayar deposu ve görev çubuğu çökme işareti`

---

### Task 5: Kabuk ana bilgisayarı, tek kopya ve görev çubuğu denetimi

**Files:**
- Create: `src/TahoeShell/Hosting/ShellHost.cs`, `Hosting/SurfaceWindow.cs`, `Hosting/SystemSettingsWatcher.cs`, `Taskbar/TaskbarController.cs`
- Modify: `src/TahoeShell/Program.cs`, `NativeMethods.txt`

**Interfaces:**
- Consumes: `ComInterop.As<T>`, `ICompositorDesktopInterop` (Task 2), `TaskbarMarker`, `ConfigStore` (Task 4), `ThemeMode` (Task 1).
- Produces:
  - `sealed class ShellHost : IDisposable { Compositor Compositor; DrawingDevice Drawing; ShellConfig Config; ThemeMode Theme; bool TransparencyEnabled; event Action? ThemeChanged; event Action? TransparencyChanged; event Action? TaskbarRecreated; void Run(); void Exit(); }` — `Run` mesaj döngüsü, `Exit` temiz kapanış (görev çubuğunu geri yükle → işareti sil → `PostQuitMessage`).
  - `sealed class DrawingDevice { CompositionGraphicsDevice Graphics; nint DWriteFactory; }` (Task 2 Step 4'teki zincir, cihaz kaybında `RenderingDeviceReplaced` ile yeniden kurulur)
  - `abstract class SurfaceWindow : IDisposable { protected SurfaceWindow(ShellHost host, RECT boundsPx); HWND Handle; ContainerVisual Root; float Scale; void SetBounds(RECT px); protected virtual nint WndProc(uint msg, nuint w, nint l); protected virtual void OnDpiChanged(float scale); }` — `WM_DPICHANGED`'te önerilen dikdörtgeni uygular ve `OnDpiChanged` çağırır.
  - `sealed class TaskbarController { void HideAll(); void RestoreAll(TaskbarOriginalState s); TaskbarOriginalState ReadCurrent(); }` — `Shell_TrayWnd` + tüm `Shell_SecondaryTrayWnd` (`EnumWindows` ile), `SHAppBarMessage(ABM_SETSTATE, ABS_AUTOHIDE)` + `ShowWindow(SW_HIDE)`; geri yüklemede `SW_SHOW` + özgün durum.

- [ ] **Step 1:** `Program.Main` sırası: (a) `CreateMutex("Local\\TahoeShell.Single")` zaten varsa **hiçbir şeye dokunmadan** çık; (b) `TaskbarMarker.TryReadStale` → varsa önce `RestoreAll(stale)`; (c) `ReadCurrent()` → `Write(state)` → `HideAll()`; (d) `ShellHost.Run()`; (e) temiz çıkış yolları — `finally`, `AppDomain.UnhandledException` ve oturum kapanırken `WM_ENDSESSION` — hepsi `RestoreAll(özgün)` + `Clear()` çağırır.
- [ ] **Step 2:** `RegisterWindowMessage("TaskbarCreated")` gizli mesaj penceresinde dinlenir → `HideAll()` + `TaskbarRecreated` olayı.
- [ ] **Step 3:** `SystemSettingsWatcher`: `WM_SETTINGCHANGE` + `lParam == "ImmersiveColorSet"` → `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize` `AppsUseLightTheme` oku → `ThemeChanged`; aynı anahtardaki `EnableTransparency` → `TransparencyChanged`.
- [ ] **Step 4:** Geçici çıkış yolu (logo menüsü 1b'de gelene kadar): genel kısayol `Ctrl+Alt+Shift+Q` (`RegisterHotKey`) → `Exit()`.
- [ ] **Step 5: Elle doğrulama** (her birinin sonucunu commit mesajına değil `docs/superpowers/spikes/2026-11-12-composition-spike.md` sonundaki "1a doğrulama" bölümüne yaz):
  1. Çalıştır → iki monitörde görev çubuğu kaybolur, büyütülmüş pencere ekranın üstüne kadar uzanır. `Ctrl+Alt+Shift+Q` → ikisi de geri gelir, eski konum/durumda.
  2. Çalışırken ikinci kez başlat → ikinci süreç 1 sn içinde kapanır, görev çubuğu gizli kalır; sonra `Ctrl+Alt+Shift+Q` → görev çubuğu geri gelir (ikinci kopya özgün durumu bozmadı).
  3. `Stop-Process -Name TahoeShell -Force` → görev çubuğu gizli kalır (beklenen); tekrar başlat → önce görünür olur, sonra yeniden gizlenir; `Ctrl+Alt+Shift+Q` → görünür.
  4. `Stop-Process -Name explorer -Force; Start-Process explorer` → birkaç saniye içinde görev çubukları yine gizli.
  5. Ayarlar'dan açık↔koyu değiştir → hata ayıklama çıktısında `ThemeChanged` görülür.
- [ ] **Step 6:** Commit: `feat: kabuk ana bilgisayarı, tek kopya, güvenli görev çubuğu gizleme`

---

### Task 6: Metin görseli

**Files:**
- Create: `src/TahoeShell/Text/TextVisual.cs`

**Interfaces:**
- Consumes: `DrawingDevice` (Task 5), `Rgba` (Task 3).
- Produces: `sealed class TextVisual { TextVisual(ShellHost host, string text, float sizeDip, FontWeight weight, Rgba color); SpriteVisual Visual; string Text {set;} Rgba Color {set;} float Scale {set;} Vector2 SizeDip {get;} bool Shadow {set;} }` — metin/renk/ölçek değişince yüzeyi yeniden çizer; `Shadow=true` menü çubuğu için hafif metin gölgesi (spec 7.3) ekler. `FontWeight` = `Regular | Semibold | Bold`.

- [ ] **Step 1:** Spike'taki metin kodunu bu sınıfa taşı; boyut DirectWrite `GetMetrics` ile ölçülür, yüzey fiziksel piksel = DIP × ölçek (bulanık metin olmasın diye tam piksele yuvarlanır), ClearType değil grayscale antialias (saydam zemin).
- [ ] **Step 2:** Elle doğrulama: galeride (Task 7) %100 ve %150 ölçekli monitörlerde "Per 12 Kas 00:33" ve "Gezgin" (Bold) — keskin, kesilmemiş, Türkçe karakterler (ş, ğ, İ, ı) doğru. Pencereyi monitörler arası sürükle → ölçek değişince yeniden çizilir.
- [ ] **Step 3:** Commit: `feat: DirectWrite metin görseli`

---

### Task 7: Liquid Glass yüzeyi ve geliştirme galerisi

**Files:**
- Create: `src/TahoeShell/Glass/GlassShape.cs`, `Glass/GlassSurface.cs`, `Dev/GalleryWindow.cs`
- Delete: `src/TahoeShell/Spike/`
- Modify: `Program.cs` (`--gallery` argümanıyla galeri açılır)

**Interfaces:**
- Consumes: `ShellHost` (olaylar, `Compositor`, `TransparencyEnabled`), `GlassStyle`, `Themes`, `Radii` (Task 3), `SurfaceWindow` (Task 5).
- Produces:
  - `abstract record GlassShape { record Pill; record RoundedRect(float RadiusDip); record Circle; }`
  - `sealed class GlassSurface : IDisposable { GlassSurface(ShellHost host, GlassShape shape); ContainerVisual Visual; ContainerVisual Content; Vector2 SizeDip {get;set;} float Scale {set;} void ApplyStyle(GlassStyle s); }` — `Content` cam katmanlarının üstüne konan çocuklar için (metin, ikon). Katman sırası spec 7.2: gölge → backdrop (kırpılmış) → tint → üst radyal parlama → kenar ışığı → Content.
  - Tema geçişi: `ThemeChanged` gelince her `GlassSurface` 250 ms'de `GlassStyle.Lerp` ile yeni temaya geçer (her karede değil, Composition renk animasyonlarıyla: `ColorKeyFrameAnimation` brush renklerinde). Geçiş sürerken yeni değişiklik gelirse animasyon mevcut değerden yeni hedefe yeniden başlar.
  - Saydamlık kapalıysa backdrop yerine `FallbackFill` renkli `CompositionColorBrush`; `TransparencyChanged` ile anında değişir.
  - Gölge pencere sınırına sığsın diye `SurfaceWindow` boyutu = şekil + her yönde `ShadowBlur` kadar kenar boşluğu; boşluk alanında `WM_NCHITTEST` → `HTTRANSPARENT`.

- [ ] **Step 1:** `GlassSurface`'ı Task 2'deki spike kodundan çıkar; değerleri yalnızca `GlassStyle`'dan al.
- [ ] **Step 2:** `GalleryWindow`: büyük, kenarlıksız şeffaf pencere; içinde taslaktaki parçaların cam karşılıkları — 320×64 hap ("Per 12 Kas 00:33" metniyle), 360×220 `RoundedRect(Radii.Panel)`, 64×64 `Circle`, 160×64 `RoundedRect(Radii.Tile)`. `--gallery` yokken açılmaz.
- [ ] **Step 3:** Spike penceresini sil; `dotnet publish` AOT uyarısı yok.
- [ ] **Step 4: Elle doğrulama** (ekran görüntüleri `docs/superpowers/spikes/assets/` altına):
  1. Açık temada galeri, onaylı taslakla yan yana: köşeler yuvarlak, gölge şekle uyuyor, kenar ışığı sol üstte parlak.
  2. Koyu temaya geç → 250 ms'de yumuşak geçiş, koyu taslakla yan yana eşleşiyor.
  3. Açık↔koyu hızla 5 kez değiştir → son tema doğru, ara renkte kalan yüzey yok.
  4. Ayarlar → Kişiselleştirme → Saydamlık efektleri kapat → yarı saydam düz dolgu, gri/siyah kutu yok; aç → cam geri.
  5. Galeriyi %100 ve %150 monitörler arasında taşı → keskin, doğru boyut.
- [ ] **Step 5: RAM/CPU kapısı:** galeri açık, 2 test yüzeyi, 30 sn boşta → Task 2 Step 6 komutları; ≤ 50 MB (≤ 80 MB kabul) ve CPU ≈ 0. Sonucu spike belgesine ekle.
- [ ] **Step 6:** Kullanıcıya ekran görüntülerini göster, onay al.
- [ ] **Step 7:** Commit: `feat: Liquid Glass yüzeyi, tema geçişi, saydamlık yedeği ve galeri`

---

### Task 8: Plan 1a kapanışı

- [ ] **Step 1:** `dotnet test` tamamı geçiyor; `dotnet publish` uyarısız.
- [ ] **Step 2:** Spike belgesindeki ölçümlere göre 1b (Menü çubuğu + tepsi) planını yaz — spike'ta seçilen cam yolu ve metin yaklaşımı orada sabit kabul edilir.
- [ ] **Step 3:** Commit: `docs: 1a doğrulama sonuçları`
