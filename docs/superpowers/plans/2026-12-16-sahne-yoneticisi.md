# Sahne Yöneticisi Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** macOS Tahoe'daki Sahne Yöneticisi: monitör başına önde tek uygulama, diğerleri ekran dışında, solda canlı küçük resim şeridi.

**Architecture:** Saf kurallar `TahoeShell.Core/Stage` altında (sahne modeli, ekran dışı konum, yuva yerleşimi, kayıt dosyası), testli. Kabuk tarafında `TahoeShell/Stage`: denetleyici ön plan değişimini izler, pencereleri SetWindowPos ile taşır ve kaydeder; monitör başına en üstte olmayan şerit penceresi DWM küçük resimlerini çizer; kısa ömürlü katman geçişi canlandırır.

**Tech Stack:** C# / .NET 10 NativeAOT, Win32 (CsWin32 + LibraryImport), Windows.UI.Composition, DWM thumbnails, System.Text.Json kaynak üretici, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-16-sahne-yoneticisi-design.md`

## Global Constraints
- Kullanıcıya görünen her metin Türkçe; kod yorumları projedeki gibi Türkçe.
- NativeAOT: yansıma yok; JSON yalnızca kaynak üretici bağlamıyla.
- Yuva 190 DIP genişlik, en çok 130 DIP yükseklik, soldan 18 DIP, yuvalar arası 26 DIP; şeritte en fazla 6 uygulama.
- Arka kartlar 6 DIP sağa/yukarı, %92 boyut, %70 opak (yalnızca 2. ve 3. pencere). İkon 34 DIP, sol alt köşenin 10 DIP dışına taşar. Gölge 24 DIP bulanık, %35.
- Geçiş ~280 ms; ön plan birleştirmesi 120 ms; sol kenar bekleme ~300 ms.
- Kayıt dosyası `%APPDATA%\TahoeShell\stage.json`; komut kodu 14 (`--stage`); ayar `ShellConfig.StageManager`.
- Tam ekran önde iken (FullscreenProbe.ForegroundIsFullscreen) hiçbir pencereye dokunulmaz.

## Review Focus
- Ekran dışındayken kapanan pencere: kayıttan düşmeli, geri koyarken hata olmamalı → Task 3 testi (`Without_drops_closed_window`) + Task 5'te `IsWindow` denetimi.
- Hiçbir ekran dışı adayın en yakın monitörü pencerenin kendi monitörü değilse pencereye dokunulmamalı → Task 2 testi (`No_candidate_returns_null`).
- Aynı uygulamanın iki monitörde penceresi: monitörler birbirini etkilememeli → Task 1 testi (`Monitors_are_independent`).
- Kullanıcı ekran dışındaki pencereyi kendisi taşıdıysa geri koyma ona dokunmamalı → Task 3 testi (`Restorable_only_when_still_at_offscreen_spot`).
- Geçici/sahipli pencere ya da kabuğun kendi penceresi öne gelince sahne değişmemeli → Task 5'te `WindowTracker` grubunda olmayan ön plan yok sayılır; ekranda Task 7'de denenir.

---

### Task 0: Önceki düzeltmeleri commit et
- [ ] `git add` ile üst çubuk/Alt+Tab ve önceki oturumların izlenen değişiklikleri + `src/TahoeShell.Core/MenuBar/AppBarRules.cs`, `src/TahoeShell/Hosting/FsTrace.cs`, `src/TahoeShell/Switcher/HotkeyController.cs`, `tests/TahoeShell.Core.Tests/AppBarRulesTests.cs` (`publish-new/` ve `docs/.../ikon-karsilastirma.png` hariç); mesaj: `fix: yer ayırması yansımazsa çubuk/dock yeniden kaydolur; Alt+Tab Windows'a bırakıldı`.

### Task 1: Sahne modeli (Core)

**Files:** Create `src/TahoeShell.Core/Stage/StageModel.cs`; Test `tests/TahoeShell.Core.Tests/StageModelTests.cs`

**Interfaces — Produces:**
```csharp
namespace TahoeShell.Core.Stage;
public sealed class StageModel {
    public const int MaxStrip = 6;
    public string? StageApp(nint monitor);
    public IReadOnlyList<string> Strip(nint monitor);        // en son kullanılan önce, tümü (arayüz ilk 6'yı alır)
    public string? Activate(nint monitor, string appId);      // sahneden şeride inen önceki uygulama ya da null
    public void Remove(nint monitor, string appId);           // o monitörde penceresi kalmadı
    public void Clear();
}
```

- [ ] **Step 1: Testler** — `First_activation_has_nothing_to_hide` (Activate(m,"a") == null, Strip boş, StageApp=="a"); `Switching_sends_previous_to_strip_front` (a, b, c → Activate c döner "b", Strip == ["b","a"]); `Activating_from_strip_swaps` (a,b → Activate(a) == "b", Strip == ["b"]); `Same_app_is_noop` (Activate(a) iki kez → ikincisi null, Strip boş); `Remove_drops_from_strip_and_stage` (Remove şeritteki → listeden çıkar; Remove sahnedeki → StageApp null); `Monitors_are_independent` (m1: Activate a, Activate b → m1 Strip ["a"]; ardından m2: Activate a → null, m2 Strip boş, m1 Strip hâlâ ["a"], m1 StageApp hâlâ "b").
- [ ] **Step 2:** `dotnet test tests/TahoeShell.Core.Tests` → derleme hatası (StageModel yok).
- [ ] **Step 3:** `StageModel` — monitör başına `(string? stage, List<string> strip)` sözlüğü.
- [ ] **Step 4:** testler geçer.
- [ ] **Step 5:** commit `feat(stage): sahne modeli`.

### Task 2: Ekran dışı konum ve yuva yerleşimi (Core)

**Files:** Create `src/TahoeShell.Core/Stage/StageGeometry.cs`; Test `tests/TahoeShell.Core.Tests/StageGeometryTests.cs`

**Interfaces — Consumes:** `TahoeShell.Core.MenuBar.Rect`, `TahoeShell.Core.Expose.ExposeLayout.Box`. **Produces:**
```csharp
public static class StageGeometry {
    public const float SlotW = 190, SlotMaxH = 130, Left = 18, Gap = 26, Margin = 100;
    public static int NearestMonitor(Rect r, IReadOnlyList<Rect> monitors);   // en büyük kesişim, yoksa en kısa uzaklık (Windows kuralı)
    public static (int X, int Y)? OffscreenSpot(Rect window, IReadOnlyList<Rect> monitors, int home);
    public static Box[] Slots(Box area, int count, float scale);              // monitöre göre piksel; dikeyde ortalı
    public static Box Fit(Box slot, float srcW, float srcH);                  // oran korunur, yuvada ortalı
}
```
OffscreenSpot aday sırası (boyut korunur, tüm monitörlerin birleşiminin `Margin` px dışı): alt (`y = maxBottom+Margin`, `x = window.Left`), üst (`y = minTop - h - Margin`), sol (`x = minLeft - w - Margin`, `y = window.Top`), sağ (`x = maxRight + Margin`). Hiçbir monitörle kesişmeyen ve `NearestMonitor == home` olan ilk aday; yoksa null.

- [ ] **Step 1: Testler** (kullanıcının düzeni `m1 = (0,0,2560,1440)`, `m2 = (-595,-2160,3245,0)`):
  - `Main_monitor_window_goes_below` — pencere (-8,20,2568,1328), home 0 → spot.Y ≥ 1540, sonuç dikdörtgen hiçbir monitörle kesişmez, `NearestMonitor == 0`.
  - `Upper_monitor_window_goes_above` — pencere (-606,-2129,3256,11), home 1 → kesişme yok, `NearestMonitor == 1`, spot.Y + h ≤ -2260.
  - `No_candidate_returns_null` — monitörler 3×3 ızgara (her biri 100×100, (0,0)'dan), ortadaki home=4, pencere (110,110,190,190) → null.
  - `Slots_are_centered_and_sized` — area (0,28,2560,1292), count 3, scale 1 → W=190, H=130, X=18, aralık 26, toplam blok dikeyde ortalı (ilk Y = 28 + (1292-(3*130+2*26))/2).
  - `Slots_shrink_to_fit` — area (0,0,800,500), count 6, scale 1 → son yuvanın altı ≤ 500, yuvalar çakışmaz, oranı 190:130.
  - `Fit_keeps_aspect` — Fit((0,0,190,130), 2560, 1440) → W=190, H≈106.9, Y ≈ 11.6.
- [ ] **Step 2:** testler derlenmez.
- [ ] **Step 3:** uygula. `Slots`: sığmazsa W ve H aynı oranla küçülür.
- [ ] **Step 4:** testler geçer.
- [ ] **Step 5:** commit `feat(stage): ekran dışı konum ve şerit yerleşimi`.

### Task 3: Kayıt dosyası (Core)

**Files:** Create `src/TahoeShell.Core/Stage/StageRecord.cs`; Test `tests/TahoeShell.Core.Tests/StageRecordTests.cs`

**Interfaces — Produces:**
```csharp
public readonly record struct MovedWindow(long Hwnd, int Left, int Top, int OffLeft, int OffTop) {
    public bool IsRestorable(int currentLeft, int currentTop);   // hâlâ bizim koyduğumuz yerde mi
}
public sealed class StageRecordStore(string directory) {         // dosya: stage.json
    public List<MovedWindow> Load();                               // yok/bozuk → boş
    public void Save(IReadOnlyList<MovedWindow> windows);          // boş → dosyayı sil
    public static List<MovedWindow> Without(IReadOnlyList<MovedWindow> list, long hwnd);
}
```
JSON kaynak üretici bağlamı aynı dosyada (`StageRecordJsonContext`).

- [ ] **Step 1: Testler** (`TempDir` kullan): `Roundtrip`; `Empty_save_deletes_file`; `Corrupt_file_loads_empty`; `Without_drops_closed_window`; `Restorable_only_when_still_at_offscreen_spot` (OffLeft/OffTop ile aynıysa true, kullanıcı taşıdıysa false).
- [ ] **Step 2–4:** kırmızı → uygula → yeşil.
- [ ] **Step 5:** commit `feat(stage): taşınan pencerelerin kaydı`.

### Task 4: Şerit penceresi

**Files:** Modify `src/TahoeShell/Hosting/SurfaceWindow.cs`; Create `src/TahoeShell/Stage/StageStripWindow.cs`

**Interfaces — Consumes:** Task 2 `StageGeometry.Slots/Fit`; `DockIcons.Resolve(id, exePath)`, `IconVisual` (Switcher'daki kullanım gibi); Mission Control'deki DWM küçük resim P/Invoke'ları. **Produces:**
```csharp
// SurfaceWindow: yeni isteğe bağlı parametre
protected SurfaceWindow(ShellHost host, RECT boundsPx, bool activatable = false, bool topmost = true);
// topmost=false: WS_EX_TOPMOST yok, SetBounds SWP_NOZORDER kullanır.

internal sealed record StripApp(string Id, string ExePath, IReadOnlyList<nint> Windows);
internal sealed class StageStripWindow : SurfaceWindow {
    public StageStripWindow(ShellHost host, MonitorInfo monitor, Rect workArea, DockIcons icons, Action<string> clicked);
    public void SetApps(IReadOnlyList<StripApp> apps);   // en çok 6; küçük resimleri yeniden kaydeder, yerleşimi yeniler
    public RECT? SlotScreenRect(string appId);           // geçiş hedefi (ekran pikseli)
    public void PlaceAboveDesktop();                     // Z: en üstteki Progman/WorkerW'nin hemen üstü
    public void Raise();                                 // sol kenar: normal pencerelerin üstüne (NOACTIVATE)
    public bool ContainsScreenPoint(int x, int y);
}
```
Pencere yalnızca yuvaların sınır kutusu kadar (+gölge payı). Gölge ve arka kartlar en üstte olmayan ikinci `DesktopWindowTarget`'ta (Mission Control'deki gibi) küçük resimlerin altında; ikon üst hedefte. Tıklama `WM_LBUTTONUP` → yuva isabeti → `clicked(id)`. Uygulama yoksa pencere gizlenir.

- [ ] **Step 1:** SurfaceWindow parametresi; `dotnet build src/TahoeShell -c Release` hatasız.
- [ ] **Step 2:** StageStripWindow; derleme hatasız.
- [ ] **Step 3:** commit `feat(stage): şerit penceresi`.

### Task 5: Denetleyici ve geçiş

**Files:** Create `src/TahoeShell/Stage/StageManagerController.cs`, `src/TahoeShell/Stage/StageTransition.cs`, `src/TahoeShell/Stage/WindowMover.cs`

**Interfaces — Consumes:** Task 1–4; `MenuBarManager.Foreground` (`Changed`, `Foreground`), `MenuBarManager.Monitors` (`Monitors`, `Changed`), `DockController.Tracker` (`Groups`, `Changed`), `FullscreenProbe.ForegroundIsFullscreen()`, `ShellHost` (`Post`, `After`, `CommandReceived`, `Config`, `ConfigStore`, `DataDirectory`, `LogError`). **Produces:**
```csharp
internal static class WindowMover {
    public static bool TryGetRect(nint h, out Rect r);
    public static bool MoveTo(nint h, int x, int y);                 // SWP_NOSIZE|NOZORDER|NOACTIVATE|NOOWNERZORDER
    public static void RestoreAll(IEnumerable<MovedWindow> moved);   // IsWindow + IsRestorable olanları eski yerine (bekçi de kullanır)
}
internal sealed class StageTransition : SurfaceWindow {               // tam monitör, en üstte, ~280 ms ease-out
    public StageTransition(ShellHost host, MonitorInfo monitor, IReadOnlyList<(nint Source, RECT From, RECT To)> moves, Action done);
}
internal sealed class StageManagerController : IDisposable {
    public StageManagerController(ShellHost host, MenuBarManager bars, DockController dock);
    public bool Enabled { get; }
    public void Toggle();                         // ayarı kaydeder
    public static bool IsHidden(nint hwnd);       // Mission Control için
}
```
Kurallar spec'in "Davranış kuralları" ve "Benim kararlarım" bölümlerindeki gibi. Akış: ön plan değişimi → 120 ms sonra ön plan penceresi bir `WindowTracker` grubundaysa ve tam ekran değilse → monitörü (ekran dışındaysa kayıttaki eski konumdan) belirle → `StageModel.Activate` → inen uygulamanın o monitördeki görünür, küçültülmemiş pencereleri `OffscreenSpot` ile taşınır ve kaydedilir; gelen uygulamanın kayıtlı pencereleri geçiş bitince eski yerine; şerit `SetApps`; kayıt `Save`. Açılışta/aç: monitör başına Z sırasında en üstteki uygulama sahnede, diğerleri şeride. Kapat/Dispose: `RestoreAll`, kayıt silinir, şeritler kapanır. Tracker değişince: kapanan pencereler kayıttan, penceresiz uygulamalar modelden düşer. Monitör değişince: `RestoreAll`, 2 sn sonra yeniden dağıt. 100 ms imleç yoklaması: imleç monitörün sol kenarında (x ≤ sol+1) ve şeridin dikey aralığında 300 ms → `Raise`; şeritten çıkınca `PlaceAboveDesktop`.

- [ ] **Step 1:** WindowMover + StageTransition; derleme.
- [ ] **Step 2:** StageManagerController; derleme.
- [ ] **Step 3:** commit `feat(stage): sahne yöneticisi denetleyicisi ve geçiş`.

### Task 6: Bağlantılar

**Files:** Modify `src/TahoeShell.Core/Config/ShellConfig.cs` (`public bool StageManager { get; set; }`), `src/TahoeShell/ControlCenter/ControlCenterWindow.cs` (daire `On = host.Config.StageManager`, tıklayınca `On` tersine + `host.RaiseCommand(14)`, panel açık kalır), `src/TahoeShell/Program.cs` (`--stage` → 14; dock'tan sonra `new Stage.StageManagerController(host, menuBars, dock)`; açılışta ve bekçide `WindowMover.RestoreAll(store.Load())` + `store.Save([])`), `src/TahoeShell/Expose/MissionControl.cs` (`StageManagerController.IsHidden` olanları atla); `ControlCenterWindow.cs`'teki "Stage Manager → Mission Control" yorumu güncellenir.

- [ ] **Step 1:** değişiklikler; `dotnet build` hatasız, `dotnet test` tümü geçer.
- [ ] **Step 2:** commit `feat(stage): denetim merkezi düğmesi, --stage, bekçi geri yüklemesi`.

### Task 7: Yayınla ve ekranda dene
- [ ] Oyun açık mı bak (steamapps süreçleri, ana monitör ortası), yayınla (`publish-new`), kabuğu yeniden başlat (WMI).
- [ ] `TahoeShell.exe --stage` ile aç; ekran görüntüsü (tek, küçük): şerit, ikonlar, gölge. Şeride tıkla (kendi pencerelerimiz dışında güvenli bir uygulama, ör. Not Defteri) → geçiş ve yer değiştirme. `--stage` ile kapat → pencereler eski yerinde (konumları önce/sonra karşılaştır).
- [ ] Kabuğu zorla öldür (Sahne Yöneticisi açıkken) → bekçinin pencereleri geri koyduğunu doğrula.
- [ ] RAM ölçümü (özel çalışma kümesi) Sahne Yöneticisi açıkken.
