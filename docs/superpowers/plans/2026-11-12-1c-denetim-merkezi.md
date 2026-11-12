# TahoeShell 1c — Denetim Merkezi, Ağ ve Ses Panelleri Uygulama Planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Menü çubuğunun sağındaki ağ, ses ve denetim merkezi simgeleri gerçekten çalışsın: ağ paneli, ses paneli, denetim merkezi (Ağ, Bluetooth, Uçak modu, Şu an çalan, Karanlık mod, Ekran görüntüsü, Odak, Ekran parlaklığı, Ses) ve ayrıntı görünümleri; her kontrol gerçek etkisini yapar.

**Architecture:** 1a/1b'nin `ShellHost` / `SurfaceWindow` / `GlassSurface` / `TextVisual` / `IconVisual` üstüne kurulur. Yeni bir panel çatısı (`PanelWindow` + küçük öğe kümesi: satır, anahtar, kaydırıcı, başlık, ayırıcı) açılır menüden ayrıdır, çünkü paneller simge, anahtar ve kaydırıcı içerir. Sistem servisleri (`NetworkService`, `AudioService`, `BluetoothService`, `MediaService`, `BrightnessService`, `FocusService`, `AirplaneService`) UI'dan bağımsızdır; olaylarını UI iş parçacığına aktarır. Saf kurallar (simge seçimi, liste sıralama, adlar, matematik, birleştirici yazma) `TahoeShell.Core`'da birim testlidir; Win32/WinRT kısmı elle, gerçek etkisiyle doğrulanır.

**Tech Stack:** 1a/1b ile aynı (.NET 10 NativeAOT, CsWin32, CsWinRT projeksiyonu, Windows.UI.Composition, D2D/DirectWrite, xUnit) + `Windows.Devices.Radios`, `Windows.Devices.WiFi`, `Windows.Devices.Enumeration`/`Bluetooth`, `Windows.Media.Control` (GSMTC), Core Audio (`IMMDeviceEnumerator`, `IAudioEndpointVolume`, belgelenmemiş `IPolicyConfig`), `dxva2` (DDC/CI), `iphlpapi` (`GetIfTable2`, `NotifyIpInterfaceChange`), `wlanapi` (`WlanGetProfileList`).

**Spec:** `docs/superpowers/specs/2026-11-12-tahoeshell-temel-asama-design.md` — 7.3 sağ taraf (ağ simgesi, ağ paneli, ses paneli), 7.4 denetim merkezi (yerleşim, ayrıntı görünümleri, çalışma şekli), 8 başarı ölçütleri, 9.3–9.4 riskler.
**Onaylı taslaklar:** `docs/superpowers/specs/assets/1c-paneller-taslak.html` (ağ/ses panelleri, ayrıntılar), `koyu-mod-taslak.html` (denetim merkezi kutuları ve tema renkleri; açık = "Açık · koyu yazı").
**Önceki planlar:** `2026-11-12-1a-altyapi-ve-cam.md`, `2026-11-12-1b-menu-cubugu.md`; sonuçlar `docs/superpowers/spikes/2026-11-12-composition-spike.md`.

**Bu planın dışında:** Tepsi simgeleri (1b-2), dock (1d), saate tıklayınca bildirim merkezi (2. aşama). Panellerde tam klavye gezinmesi yok; yalnızca Esc (*benim kararım*: macOS panelleri de fareyle kullanılır, açılır menülerdeki klavye gezinmesi korunur).

## Global Constraints

- 1a/1b'nin tüm kısıtları geçerli: arayüz metni Türkçe, yalnızca Microsoft paketleri, AOT/trim uyarısı **0**, RAM ≤ **50 MB** (görünüm gerektirirse ≤ 80 MB), her renk temadan.
- Yayın PowerShell'den, `C:\Program Files (x86)\Microsoft Visual Studio\Installer` PATH'teyken (Git Bash'ten çalışmaz).
- Hiçbir servis hatası kabuğu kapatmaz: her sistem çağrısı `host.LogError` ile günlüğe yazar ve kontrol önceki durumunda kalır.
- WinRT/COM tamamlanmaları ve bildirimleri UI iş parçacığına `ShellHost.Post` ile aktarılır. Kapanmış bir panele gelen tamamlanma sessizce yok sayılır.
- Yoklama yok (bildirim ya da açılışta bir kez okuma). Tek istisna: parlaklık, denetim merkezi açılınca bir kez okunur.
- Menü çubuğu öğe kimlikleri: `"network"` (eski `"wifi"`), `"volume"`, `"cc"`, `"clock"`.
- Ayarlar sayfaları: ağ `ms-settings:network`, ses `ms-settings:sound`, Bluetooth `ms-settings:bluetooth`, konum izni `ms-settings:privacy-location`, bildirimler `ms-settings:notifications`, parolalı yeni ağ `ms-availablenetworks:`, ekran görüntüsü `ms-screenclip:`. Bir bağlantı açılmadan önce panel kapanır.
- Ölçüler taslaktan: **1 cqw = 12,4 DIP** (panel metni 13 DIP = taslağın 1,05 cqw'si). Değerler aşağıdaki `PanelMetrics` tablosunda; elle yeniden hesaplanmaz.
- Açılış animasyonu: 220 ms, ölçek 0,92 → 1 ve opaklık 0 → 1, eğri `cubic-bezier(.2,1.3,.4,1)`, merkez sağ üst köşe. Ayrıntı görünümüne geçişte de aynısı. `SPI_GETCLIENTAREAANIMATION` kapalıysa animasyonsuz.
- Bluetooth ya da uçak modunu doğrulama sırasında kapatmadan önce kullanıcıya sorulur: Bluetooth klavye/fare kullanıyorsa bağlantısı kopar. Ses çıkışını değiştirmeden ve Wi‑Fi ağına bağlanmadan önce de sorulur.

### PanelMetrics (DIP; `src/TahoeShell.Core/Panels/PanelMetrics.cs`, `const float`)

| Ad | Değer | Taslak |
|---|---|---|
| `PopoverWidth` / `PopoverRadius` / `PopoverPad` | 310 / 27 / 10 | `.pop` 25 / 2,2 / ,8 cqw |
| `CcWidth` / `CcGap` / `TilePad` / `TileRadius` | 291 / 12 / 12 / 32 | `.cc` 23,5 / 1, `.tile` 1 / 2,6 |
| `TileIcon` / `RowIcon` / `Circle` / `Art` / `ArtRadius` | 38 / 28 / 64 / 55 / 12 | `.ic` 3,1, `.ic.sm` 2,5 (31 yerine 28: satır 36'ya sığsın, *benim kararım*), `.circ` 5,2, `.art` 4,4 / 1 |
| `RowHeight` / `RowHeight2` / `RowRadius` / `RowPadX` / `RowGap` | 36 / 42 / 10 / 9 / 10 | `.it` (tek / iki satır) |
| `HeaderHeight` / `SectionHeight` / `SeparatorHeight` | 30 / 22 / 9 | `.hd`, `.sec`, `hr` |
| `SwitchW` / `SwitchH` / `Knob` | 42 / 24 / 19 | `.sw` |
| `SliderH` / `SliderIcon` / `SliderIconInset` | 26 / 16 / 7 | `.sl` |
| `GlyphSmall` (onay, kilit, ok) / `Spinner` | 15 / 16 | `.chk`, `.lock`, `.arr`, `.spin` |
| `TopGap` / `EdgeGap` | 6 / 12 | panelin üstü = çubuk altı + 6; sağ kenar en fazla monitör − 12 |
| Metin | başlık 14 Semibold, satır 13 Regular, ikinci satır 12 (%65), bölüm 11,5 Semibold (%60), kutu başlığı 13 Semibold, kutu alt satırı 12 (%72) | |

---

## Review Focus

1. **Wi‑Fi kartı yok/devre dışı ya da konum izni kapalı** → ağ panelinde Wi‑Fi bölümü "Wi‑Fi bulunamadı" ya da "Ağları görmek için konum izni gerekli · Aç" satırı gösterir; çökme ya da sonsuz dönen gösterge yok (Task 5 testi `Empty_scan_yields_empty_sections` + elle doğrulama).
2. **Varsayılan ses cihazı dışarıdan değişir ya da çıkarılır (kulaklık çıkar, Windows ayarından değişir)** panel açıkken → liste ve kaydırıcı yeni cihaza geçer; geçersiz cihaz işaretçisiyle çökme yok (Task 4 elle doğrulama: Ayarlar → Ses'ten varsayılanı değiştir).
3. **DDC/CI'yi desteklemeyen ya da kapatılan monitör** → kaydırıcı yalnızca destekleyenleri sürer; yazma hatası UI'yı dondurmaz, diğer monitör çalışmaya devam eder (Task 2 testi `Worker_survives_action_exception`, Task 7 elle doğrulama).
4. **Art arda hızlı tıklama** (Wi‑Fi anahtarı, Bluetooth bağlan, uçak modu) işlem sürerken → işlem bitene kadar o öğe yeni tıklamayı yok sayar; son durum gerçek durumla aynı (Task 3 testi `Busy_gate_ignores_reentry`).
5. **Panel açıkken tema değişir, monitör düzeni değişir ya da Explorer yeniden başlar** → tema anında uygulanır; çubuklar yeniden kurulurken panel temizce kapanır (Task 3 elle doğrulama).

---

## Dosya yapısı

```
src/TahoeShell.Core/
  Panels/PanelMetrics.cs        yukarıdaki tablo
  Panels/PanelRules.cs          panel geçişi, denetim merkezi görünümü, BusyGate
  Theming/PanelColors.cs        iz/dolgu/üzerinde/ayırıcı/kapalı simge renkleri
  Network/NetworkRules.cs       simge seçimi, kablolu bağdaştırıcı seçimi, hız metni
  Network/WifiListModel.cs      Wi‑Fi listesi bölümleri ve tıklama eylemi
  Audio/AudioRules.cs           ses matematiği, cihaz türü, görünen ad
  Devices/DeviceRules.cs        Bluetooth türü/alt satırı, uçak modu, şu an çalan metni, parlaklık eşlemesi
  Devices/CoalescingWorker.cs   son değer kazanır arka plan yazıcısı (DDC)
src/TahoeShell/
  Hosting/ShellHost.cs          + Post(Action)
  Panels/PanelWindow.cs         cam, odak alan açılır panel penceresi (konum, animasyon, kapanma)
  Panels/Elements/*.cs          PanelElement, PanelStack, ListRow, SwitchHeader, SliderRow, SectionLabel, SeparatorLine, BackHeader
  Panels/PanelController.cs     menü çubuğu öğesi → panel; vurgu; açılır menüyle karşılıklı dışlama
  Panels/NetworkPanel.cs        ağ içeriği (açılır panel ve ayrıntı)
  Panels/SoundPanel.cs          ses içeriği (açılır panel ve ayrıntı)
  Panels/BluetoothPanel.cs      Bluetooth ayrıntısı
  ControlCenter/ControlCenterWindow.cs   kutular ızgarası + ayrıntı görünümleri
  ControlCenter/Tiles/*.cs      Tile, CircleTile, NowPlayingTile, SliderTile
  Services/SystemServices.cs    servis kabı (ağ hep açık, diğerleri ilk kullanımda)
  Services/NetworkService.cs, AudioService.cs, BluetoothService.cs, MediaService.cs,
           BrightnessService.cs, FocusService.cs, AirplaneService.cs, SystemToggles.cs
  Interop/CoreAudio.cs          [GeneratedComInterface] Core Audio + IPolicyConfig + geri çağrılar
  Dev/Spike1c.cs                --spike1c deneme kipleri (atılabilir)
  MenuBar/Glyphs.cs             + Ethernet, WiFi1, WiFi2, WiFiDisconnected, WiFiOff
  MenuBar/IconVisual.cs         + Glyph ayarlanabilir, + bellekteki görselden oluşturma
  MenuBar/MenuBarWindow.cs      "network" kimliği, SetNetworkGlyph, ItemWheel olayı
tests/TahoeShell.Core.Tests/PanelRulesTests.cs, NetworkRulesTests.cs, AudioRulesTests.cs, DeviceRulesTests.cs
```

---

### Task 1: Spike — riskli sistem API'leri bu bilgisayarda çalışıyor mu

Atılabilir deneme; test yok. Sonuç sonraki görevlerdeki yedek yolları seçer.

**Files:** Create `src/TahoeShell/Dev/Spike1c.cs`; Modify `Program.cs` (`--spike1c <kip>` → kipi çalıştır, sonucu `%APPDATA%\TahoeShell\spike1c.txt`'ye yaz, çık), `NativeMethods.txt`.

- [ ] **Step 1:** Kipleri yaz:
  - `winrt` — `Radio.RequestAccessAsync` + `Radio.GetRadiosAsync` (tür, durum); `WiFiAdapter.RequestAccessAsync` + `FindAllAdaptersAsync` + `ScanAsync` (ağ sayısı ya da erişim reddi); `GlobalSystemMediaTransportControlsSessionManager.RequestAsync` (o anki oturumun başlığı); `DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true))` (ad, `System.Devices.Aep.IsConnected`).
  - `policyconfig` — çıkış cihazlarını listele; varsayılanı ikinciye al, 3 sn bekle, eskisine döndür.
  - `ddc` — her `HMONITOR` için fiziksel monitör sayısı, `GetMonitorBrightness` min/şimdi/max, bir yazmanın süresi (ms); değeri −10 yap, 2 sn sonra geri al.
  - `focus` — sırayla dene: (a) `Windows.UI.Shell.FocusSessionManager.IsSupported` / `GetDefault()` / `TryStartFocusSession` + `TryEnd`; (b) WNF ile Rahatsız Etme durumunu okuma (`NtQueryWnfStateData`); her birinin sonucunu yaz.
  - `btaudio` — eşleşmiş Bluetooth ses cihazının KS filtresine `KSPROPERTY_ONESHOT_DISCONNECT`, 3 sn sonra `KSPROPERTY_ONESHOT_RECONNECT`.
- [ ] **Step 2:** AOT yayın → uyarı 0 (WinRT türleri trim edilmiyor mu).
- [ ] **Step 3:** Kullanıcıya sorarak kipleri çalıştır. `policyconfig`, `ddc`, `btaudio` gerçekten ses/parlaklık/bağlantı değiştirir; her birinin etkisini gözle ya da Windows ayarlarıyla doğrula.
- [ ] **Step 4:** Sonuçları spike belgesine **"1c spike"** bölümü olarak yaz ve aşağıdaki karar tablosunu doldur:

| Konu | Çalışırsa | Çalışmazsa (yedek) |
|---|---|---|
| Odak | Kutu aç/kapa yapar, durumu gösterir | Kutu durum göstermez, tıklayınca `ms-settings:notifications` açar |
| IPolicyConfig | Çıkış listesi tıklanınca ses o cihaza geçer | Çıkış satırına tıklayınca `ms-settings:sound` açılır |
| DDC/CI | Parlaklık kaydırıcısı | Destekleyen monitör yoksa satır gizli (spec) |
| BT ses bağlan/kopar | Ses cihazlarında satıra tıklayınca bağlan/kopar | Satıra tıklayınca `ms-settings:bluetooth` açılır |
| Wi‑Fi tarama | Liste | Konum izni satırı (Review Focus 1) |

- [ ] **Step 5:** Commit `spike: 1c sistem API denemeleri ve sonuçları`

---

### Task 2: Saf kurallar

**Files:** Create the Core files listed in the file structure (`PanelMetrics`, `PanelRules`, `PanelColors`, `NetworkRules`, `WifiListModel`, `AudioRules`, `DeviceRules`, `CoalescingWorker`); Test: `tests/TahoeShell.Core.Tests/{PanelRules,NetworkRules,AudioRules,DeviceRules}Tests.cs`

**Interfaces — Produces:**
- `enum PanelKind { Network, Volume, ControlCenter }`; `static PanelKind? PanelRules.Next(PanelKind? open, PanelKind clicked)`: aynısı açıkken tıklanırsa null, değilse tıklanan.
- `enum CcView { Main, Network, Bluetooth, Output }`; `sealed class CcState { CcView View; void Show(CcView v); bool Back(); }`: `Back` ayrıntıdaysa Main'e döner ve true döner, Main'deyse false döner (çağıran kapatır).
- `sealed class BusyGate { bool IsBusy; bool TryEnter(); void Exit(); }`
- `sealed record PanelColors(Rgba Track, Rgba Fill, Rgba Hover, Rgba Separator, Rgba IconOffBg, Rgba IconOffFg, Rgba IconOnBg, Rgba IconOnFg, Rgba SliderIcon)`; `static PanelColors PanelColors.For(ThemeMode)`. Koyu: iz `(255,255,255,36)`, dolgu `#f5f5f7`, üzerinde `(255,255,255,31)`, ayırıcı `(255,255,255,36)`, kapalı simge `(255,255,255,36)` / `#f5f5f7`. Açık: iz `(0,0,0,26)`, dolgu `#ffffff`, üzerinde `(0,0,0,15)`, ayırıcı `(0,0,0,31)`, kapalı simge `(0,0,0,20)` / `#1d1d1f`. İkisinde de açık simge `#2f6bff` / beyaz, kaydırıcı simgesi `#8a8a92`.
- `enum NetworkGlyph { Ethernet, WiFi1, WiFi2, WiFi3, WiFiDisconnected, WiFiOff }`; `static NetworkGlyph NetworkRules.Glyph(bool ethernetUp, bool wifiConnected, int wifiBars, bool wifiRadioOn)`. Sıra: kablo bağlıysa Ethernet; Wi‑Fi bağlıysa çubuk ≤ 1 → WiFi1, 2 → WiFi2, ≥ 3 → WiFi3; Wi‑Fi radyosu kapalıysa WiFiOff; aksi halde WiFiDisconnected.
- `readonly record struct AdapterInfo(uint IfType, bool IsHardware, bool IsUp, ulong SpeedBps, string Alias)`; `static AdapterInfo? NetworkRules.PickWired(IEnumerable<AdapterInfo>)`: `IfType == 6`, donanım, açık; birden çoksa en hızlısı.
- `static string NetworkRules.Speed(ulong bps)`: binlik değil ondalık virgül, tr-TR.
- `sealed record WifiNetwork(string Ssid, int Bars, bool Secured)`; `sealed record WifiList(IReadOnlyList<WifiNetwork> Known, IReadOnlyList<WifiNetwork> Others)`; `static WifiList WifiListModel.Build(IEnumerable<WifiNetwork> scanned, IReadOnlySet<string> profiles, string? connectedSsid)`: boş SSID atılır; aynı SSID'den en güçlüsü kalır; bilinen = profilde ya da bağlı (bağlı önce, sonra çubuk azalan, sonra ad); diğer = çubuk azalan, sonra ad, en fazla **10**. `enum WifiClick { None, Connect, OpenWindowsPanel }`; `static WifiClick WifiListModel.OnClick(WifiNetwork n, IReadOnlySet<string> profiles, string? connectedSsid)`.
- `static float AudioRules.FromPointer(float xDip, float widthDip)` (0–1 kırpılmış); `static float AudioRules.Wheel(float current, int wheelDelta)`: 120 başına ±0,02 (*benim kararım*: Windows'un kendi ses simgesiyle aynı adım), kırpılmış.
- `enum AudioKind { Speakers, Headphones, Display, Other }`; `static AudioKind AudioRules.Kind(uint formFactor)`: 1 → Speakers, 3 ve 5 → Headphones, 9 → Display, diğer → Other.
- `static IReadOnlyList<string> AudioRules.DisplayNames(IReadOnlyList<(string Desc, string Friendly)>)`: `DeviceDesc` benzersizse o, tekrar ediyorsa `FriendlyName`.
- `enum BtKind { Headphones, Keyboard, Mouse, Phone, Other }`; `static BtKind DeviceRules.KindFromClassOfDevice(uint cod)`: ana sınıf `(cod >> 8) & 0x1F`: 4 → Headphones; 5 ise `(cod >> 6) & 3`: 1 → Keyboard, 2 → Mouse; 2 → Phone; diğer → Other. `static BtKind DeviceRules.KindFromAppearance(ushort a)`: `a >> 6 == 15` ise `a & 0x3F`: 1 → Keyboard, 2 → Mouse; diğer → Other.
- `static string DeviceRules.BtSubtitle(bool connected, int? battery)`.
- `static bool DeviceRules.AirplaneOn(IReadOnlyList<bool> radioOn)`: en az bir radyo var ve hepsi kapalı.
- `static (string Title, string Subtitle) DeviceRules.NowPlaying(string? title, string? artist, string? app, bool hasSession)`.
- `static uint DeviceRules.ToMonitor(float level, uint min, uint max)` (yuvarla); `static float DeviceRules.FromMonitors(IEnumerable<(uint Cur, uint Min, uint Max)>)` (normalleştirilmiş ortalama, boşsa 0).
- `sealed class CoalescingWorker<T> : IDisposable { CoalescingWorker(Action<T> apply, Action<Exception> onError); void Push(T value); }`: tek arka plan iş parçacığı; uygularken gelen değerlerden yalnızca sonuncusu uygulanır; bir hata `onError`'a gider, iş parçacığı sürer.

- [ ] **Step 1: Failing testler**

```csharp
[Fact] public void Same_panel_click_closes_other_switches() {
    Assert.Null(PanelRules.Next(PanelKind.Volume, PanelKind.Volume));
    Assert.Equal(PanelKind.ControlCenter, PanelRules.Next(PanelKind.Volume, PanelKind.ControlCenter));
}
[Fact] public void Back_from_detail_then_close() {
    var s = new CcState(); s.Show(CcView.Bluetooth);
    Assert.True(s.Back()); Assert.Equal(CcView.Main, s.View); Assert.False(s.Back());
}
[Fact] public void Busy_gate_ignores_reentry() {
    var g = new BusyGate(); Assert.True(g.TryEnter()); Assert.False(g.TryEnter()); g.Exit(); Assert.True(g.TryEnter());
}
[Theory, InlineData(true, true, 3, true, NetworkGlyph.Ethernet), InlineData(false, true, 1, true, NetworkGlyph.WiFi1),
 InlineData(false, true, 2, true, NetworkGlyph.WiFi2), InlineData(false, true, 4, true, NetworkGlyph.WiFi3),
 InlineData(false, false, 0, false, NetworkGlyph.WiFiOff), InlineData(false, false, 0, true, NetworkGlyph.WiFiDisconnected)]
public void Network_glyph(bool eth, bool wifi, int bars, bool radio, NetworkGlyph g) => Assert.Equal(g, NetworkRules.Glyph(eth, wifi, bars, radio));
[Fact] public void Wired_ignores_virtual_and_wifi() {
    var r = NetworkRules.PickWired([new(6, false, true, 10_000_000_000, "vEthernet (Default Switch)"),
        new(71, true, true, 866_000_000, "Wi-Fi"), new(6, true, true, 2_500_000_000, "Ethernet")]);
    Assert.Equal("Ethernet", r!.Value.Alias);
    Assert.Null(NetworkRules.PickWired([new(6, true, false, 1_000_000_000, "Ethernet")]));
}
[Theory, InlineData(2_500_000_000UL, "2,5 Gbit/sn"), InlineData(1_000_000_000UL, "1 Gbit/sn"), InlineData(100_000_000UL, "100 Mbit/sn"), InlineData(0UL, "")]
public void Speed_text(ulong bps, string s) => Assert.Equal(s, NetworkRules.Speed(bps));
[Fact] public void Wifi_list_sections() {
    var l = WifiListModel.Build([new("Kafe", 3, false), new("Ev", 2, true), new("", 4, true), new("Komşu", 1, true), new("Ev", 4, true)],
        new HashSet<string> { "Ev" }, connectedSsid: null);
    Assert.Equal(["Ev"], l.Known.Select(n => n.Ssid)); Assert.Equal(4, l.Known[0].Bars);
    Assert.Equal(["Kafe", "Komşu"], l.Others.Select(n => n.Ssid));
}
[Fact] public void Empty_scan_yields_empty_sections() {
    var l = WifiListModel.Build([], new HashSet<string>(), null); Assert.Empty(l.Known); Assert.Empty(l.Others);
}
[Fact] public void Wifi_click_action() {
    var p = new HashSet<string> { "Ev" };
    Assert.Equal(WifiClick.Connect, WifiListModel.OnClick(new("Ev", 2, true), p, null));
    Assert.Equal(WifiClick.Connect, WifiListModel.OnClick(new("Kafe", 3, false), p, null));
    Assert.Equal(WifiClick.OpenWindowsPanel, WifiListModel.OnClick(new("Komşu", 1, true), p, null));
    Assert.Equal(WifiClick.None, WifiListModel.OnClick(new("Ev", 2, true), p, "Ev"));
}
[Fact] public void Volume_math() {
    Assert.Equal(0f, AudioRules.FromPointer(-5, 200)); Assert.Equal(0.5f, AudioRules.FromPointer(100, 200)); Assert.Equal(1f, AudioRules.FromPointer(250, 200));
    Assert.Equal(0.52f, AudioRules.Wheel(0.5f, 120), 3); Assert.Equal(0.46f, AudioRules.Wheel(0.5f, -240), 3); Assert.Equal(1f, AudioRules.Wheel(0.99f, 120));
}
[Theory, InlineData(1u, AudioKind.Speakers), InlineData(3u, AudioKind.Headphones), InlineData(5u, AudioKind.Headphones), InlineData(9u, AudioKind.Display), InlineData(4u, AudioKind.Other)]
public void Audio_kind(uint ff, AudioKind k) => Assert.Equal(k, AudioRules.Kind(ff));
[Fact] public void Audio_names_fall_back_to_friendly_on_duplicates() =>
    Assert.Equal(["Hoparlörler", "SAMSUNG (NVIDIA High Definition Audio)", "SAMSUNG (Realtek)"],
        AudioRules.DisplayNames([("Hoparlörler", "Hoparlörler (Realtek)"), ("SAMSUNG", "SAMSUNG (NVIDIA High Definition Audio)"), ("SAMSUNG", "SAMSUNG (Realtek)")]));
[Theory, InlineData(0x240404u, BtKind.Headphones), InlineData(0x002540u, BtKind.Keyboard), InlineData(0x002580u, BtKind.Mouse), InlineData(0x5A020Cu, BtKind.Phone), InlineData(0u, BtKind.Other)]
public void Bt_kind_from_cod(uint cod, BtKind k) => Assert.Equal(k, DeviceRules.KindFromClassOfDevice(cod));
[Theory, InlineData((ushort)0x03C1, BtKind.Keyboard), InlineData((ushort)0x03C2, BtKind.Mouse), InlineData((ushort)0x0941, BtKind.Other)]
public void Bt_kind_from_appearance(ushort a, BtKind k) => Assert.Equal(k, DeviceRules.KindFromAppearance(a));
[Fact] public void Bt_subtitle() {
    Assert.Equal("Bağlı · %80", DeviceRules.BtSubtitle(true, 80)); Assert.Equal("Bağlı", DeviceRules.BtSubtitle(true, null));
    Assert.Equal("Bağlı değil", DeviceRules.BtSubtitle(false, 50));
}
[Fact] public void Airplane_rule() {
    Assert.True(DeviceRules.AirplaneOn([false, false])); Assert.False(DeviceRules.AirplaneOn([false, true])); Assert.False(DeviceRules.AirplaneOn([]));
}
[Fact] public void Now_playing_text() {
    Assert.Equal(("Çalan bir şey yok", ""), DeviceRules.NowPlaying(null, null, null, false));
    Assert.Equal(("Şarkı", "Sanatçı"), DeviceRules.NowPlaying("Şarkı", "Sanatçı", "Spotify", true));
    Assert.Equal(("Video", "Chrome"), DeviceRules.NowPlaying("Video", "", "Chrome", true));
    Assert.Equal(("Chrome", ""), DeviceRules.NowPlaying("", null, "Chrome", true));
}
[Fact] public void Brightness_mapping() {
    Assert.Equal(50u, DeviceRules.ToMonitor(0.5f, 0, 100)); Assert.Equal(60u, DeviceRules.ToMonitor(0.5f, 20, 100));
    Assert.Equal(0.5f, DeviceRules.FromMonitors([(50, 0, 100), (60, 20, 100)]), 3); Assert.Equal(0f, DeviceRules.FromMonitors([]));
}
[Fact] public void Worker_applies_first_then_latest() {
    var gate = new ManualResetEventSlim(); var applied = new List<int>(); var done = new CountdownEvent(2);
    using var w = new CoalescingWorker<int>(v => { if (v == 1) gate.Wait(); lock (applied) applied.Add(v); done.Signal(); }, _ => { });
    w.Push(1); Thread.Sleep(50); for (int i = 2; i <= 100; i++) w.Push(i); gate.Set();
    Assert.True(done.Wait(2000)); Assert.Equal([1, 100], applied);
}
[Fact] public void Worker_survives_action_exception() {
    var ok = new ManualResetEventSlim(); int errors = 0;
    using var w = new CoalescingWorker<int>(v => { if (v == 1) throw new IOException(); ok.Set(); }, _ => Interlocked.Increment(ref errors));
    w.Push(1); Thread.Sleep(50); w.Push(2);
    Assert.True(ok.Wait(2000)); Assert.Equal(1, errors);
}
[Fact] public void Panel_colors_match_taslak() {
    Assert.Equal(new Rgba(0x2f, 0x6b, 0xff, 255), PanelColors.For(ThemeMode.Dark).IconOnBg);
    Assert.Equal(new Rgba(255, 255, 255, 255), PanelColors.For(ThemeMode.Light).Fill);
}
```

- [ ] **Step 2:** `dotnet test tests/TahoeShell.Core.Tests` → derleme hatası (türler yok).
- [ ] **Step 3:** Uygula.
- [ ] **Step 4:** Aynı komut → tümü PASS (önceki 68 dahil).
- [ ] **Step 5:** Commit `feat(core): 1c saf kuralları — panel geçişi, ağ, ses, cihazlar, birleştirici yazıcı`

---

### Task 3: Panel çatısı ve menü çubuğu bağlantısı

**Files:** Create `src/TahoeShell/Panels/PanelWindow.cs`, `Panels/Elements/*.cs`, `Panels/PanelController.cs`; Modify `Hosting/ShellHost.cs`, `MenuBar/MenuBarWindow.cs`, `MenuBar/MenuBarController.cs`, `MenuBar/Glyphs.cs`, `MenuBar/IconVisual.cs`, `Menus/MenuWindow.cs`, `Program.cs`.

**Interfaces:**
- Consumes: `PanelMetrics`, `PanelColors`, `PanelKind`, `PanelRules.Next`, `BusyGate` (Task 2); `GlassSurface`, `TextVisual`, `IconVisual`, `SurfaceWindow`, `MenuWindow`.
- Produces:
  - `ShellHost.Post(Action a)`: `DispatcherQueue.TryEnqueue`, istisnayı `LogError`'a yazar.
  - `abstract class PanelElement : IDisposable { ContainerVisual Visual; float HeightDip; virtual void Layout(float widthDip, float scale); virtual void Recolor(GlassStyle s, PanelColors c); virtual bool HitTest(Vector2 posDip); virtual void OnHover(bool on); virtual void OnPress(Vector2 posDip); virtual void OnDrag(Vector2 posDip); virtual void OnRelease(Vector2 posDip); virtual bool OnWheel(int delta); }`. Konumlar öğenin sol üstüne göre DIP.
  - `sealed class PanelStack : PanelElement { void Add(PanelElement e); void Replace(int index, PanelElement e); void Clear(); event Action? HeightChanged; }`: dikey yığın, isabet testini çocuklara dağıtır.
  - Öğeler: `ListRow(host, Glyph? icon, string title, string? subtitle, RowTrailing trailing, Action? onClick)` + `bool IconOn`, `string Title`, `string? Subtitle`, `RowTrailing Trailing` (`enum RowTrailing { None, Check, Lock, Spinner, Chevron }`), `bool Busy`; `SwitchHeader(host, string title, bool on, Action<bool> onToggle)` + `bool On`, `bool Busy`; `SliderRow(host, Glyph icon, float value, Action<float> onChange)` + `float Value` (sürükleme `SetCapture` ile, tekerlek `AudioRules.Wheel`); `SectionLabel(host, string)`; `SeparatorLine(host)`; `BackHeader(host, string title, Action onBack, SwitchHeader? trailing)`; `LinkRow` = simgesiz `ListRow`. Üzerine gelince satır arkası `PanelColors.Hover`, köşe `RowRadius`. Dönen gösterge Composition `RotationAngle` animasyonu (800 ms, sonsuz).
  - `class PanelWindow : SurfaceWindow { static PanelWindow? Current; static void CloseAll(); PanelWindow(ShellHost host, MonitorInfo monitor, int anchorRightPx, HWND previousForeground, PanelElement content, bool glassBackground = true, float widthDip = PanelMetrics.PopoverWidth); event Action? Closed; void Relayout(); virtual bool OnEscape(); }`: **etkinleştirilebilir** pencere. Cam (`RoundedRect(PopoverRadius)`, iç boşluk `PopoverPad`) ya da camsız (denetim merkezi kendi kutularını çizer). Konum: üst = çubuk altı + `TopGap`, sağ = `anchorRightPx`, monitör sağından en az `EdgeGap` içeride. Açılış animasyonu Global Constraints'teki gibi. Kapanma: `WM_ACTIVATE` (WA_INACTIVE), camın dışına basma, Esc (`OnEscape` false dönerse), `CloseAll`. Tek panel açık; kapanınca odak `previousForeground`'a döner (1b `MenuWindow` deseni). `host.ThemeChanged` → tüm öğelere `Recolor`.
  - `MenuBarWindow`: `"wifi"` kimliği `"network"` olur; `void SetNetworkGlyph(Glyphs.Glyph g)`; `event Action<MenuBarWindow, string, int>? ItemWheel` (`WM_MOUSEWHEEL`, imlecin altındaki öğe); `bool TryGetItemRight(string id, out int screenRightPx)` (vurgu hapının sağ kenarı).
  - `Glyphs`: `Ethernet` (taslaktaki `#i-eth` yolu), `WiFi1`/`WiFi2` (taslak Wi‑Fi yolu; dış yaylar `{c}` opaklık 0,3), `WiFiDisconnected` (tüm yaylar 0,3), `WiFiOff` (Wi‑Fi + `M3 1.5 21 16.5` 2 px çizgi), ayrıca panel simgeleri: `Check`, `Lock`, `Chevron`, `Back`, `Sun`, `Speaker`, `Headphones`, `Display`, `Keyboard`, `Mouse`, `Phone`, `Bluetooth`, `Airplane`, `Moon`, `HalfCircle`, `Screenshot`, `Previous`, `PlayPause`, `Next`. Yollar `1c-paneller-taslak.html`'deki `<symbol>`'lerden ve `koyu-mod-taslak.html`'deki `.cc` yollarından birebir.
  - `IconVisual`: `Glyph` ayarlanabilir özellik (yeniden çizer); `IconVisual(ShellHost, ReadOnlyMemory<byte> encodedImage, Vector2 sizeDip)` (WIC `SHCreateMemStream` ile, şu an çalan kapağı için).
  - `sealed class PanelController : IDisposable { PanelController(ShellHost host, MenuBarManager bars, SystemServices services); }`: `"network"`, `"volume"`, `"cc"` tıklamalarını `PanelRules.Next` ile işler, açıkken çubuk öğesini `SetHighlighted` ile vurgular, kapanınca kaldırır. Panel açılırken `MenuWindow.CloseAll()`; `MenuWindow.Show` çağrılmadan önce `PanelWindow.CloseAll()`. `BarsRebuilding` → `PanelWindow.CloseAll()`.

- [ ] **Step 1:** `ShellHost.Post`, öğeler, `PanelWindow`, `PanelController`, çubuk değişikliklerini uygula. Servisler henüz yokken `"network"` sahte içerikli bir panel açar (bir `SwitchHeader`, iki `ListRow`, bir `SliderRow`, `SeparatorLine`, `LinkRow`); Task 5'te gerçek içerik gelir.
- [ ] **Step 2: Elle doğrulama:** sahte paneli koyu ve açık temada aç, `1c-paneller-taslak.html` ile yan yana ekran görüntüsünü kullanıcıya göster (köşe, boşluklar, anahtar, kaydırıcı, üzerinde vurgusu). Kapanma: dışarı tıklama, Esc, aynı simgeye tekrar tıklama, logo menüsünü açma (panel kapanıp menü açılır) ve tersi, Alt+Tab. Panel açıkken Windows'tan temayı değiştir → anında yeni tema. Panel açıkken ikinci monitörün ölçeğini değiştir → panel temizce kapanır (Review Focus 5). Kaydırıcı sürükleme ve tekerlek çalışıyor.
- [ ] **Step 3:** `dotnet test` tamamı geçiyor. Commit `feat: panel çatısı ve menü çubuğu bağlantısı`

---

### Task 4: Ses — servis, ses paneli, menü çubuğunda tekerlek

**Files:** Create `Interop/CoreAudio.cs`, `Services/AudioService.cs`, `Services/SystemServices.cs`, `Panels/SoundPanel.cs`; Modify `PanelController.cs`.

**Interfaces:**
- Consumes: `AudioRules` (Task 2), öğeler ve `PanelWindow` (Task 3), Task 1'in IPolicyConfig sonucu.
- Produces:
  - `Interop/CoreAudio.cs`: `IMMDeviceEnumerator`, `IMMDeviceCollection`, `IMMDevice`, `IPropertyStore`, `IAudioEndpointVolume`, `IAudioEndpointVolumeCallback`, `IMMNotificationClient`, `IPolicyConfig` (`{f8679f50-850a-41cf-9c72-430f290290c8}`) `[GeneratedComInterface]` ile, `StrategyBasedComWrappers` üzerinden (*benim kararım*: CsWin32 `allowMarshaling:false` iken geri çağrı arayüzü uygulanamıyor; kaynak üretilen COM AOT uyumlu).
  - `sealed record AudioDevice(string Id, string Name, AudioKind Kind)`; `sealed class AudioService : IDisposable { float Volume; bool Muted; string? DefaultId; IReadOnlyList<AudioDevice> Outputs; bool CanSwitch; event Action? Changed; void SetVolume(float v); void ToggleMute(); void SetDefault(string id); }`: yalnızca etkin çıkışlar (`eRender`, `DEVICE_STATE_ACTIVE`); ad `AudioRules.DisplayNames`, tür `PKEY_AudioEndpoint_FormFactor`. Varsayılan cihaz değişince (`OnDefaultDeviceChanged`, `eConsole`) ses arayüzü yeni cihaza yeniden bağlanır; ses değişince `OnNotify`. Bildirimler `Post` ile UI'ya. `CanSwitch` Task 1 sonucundan.
  - `sealed class SystemServices : IDisposable { SystemServices(ShellHost host); AudioService Audio { get; } … }`: her servis ilk erişimde oluşturulur ve kabuk kapanana kadar kalır; `NetworkService` (Task 5) hemen.
  - `static class SoundPanel { PanelStack Build(ShellHost host, AudioService audio, PanelContext ctx, bool asDetail = false); }`; `sealed record PanelContext(Action Close, Action<string> OpenUri, Action Relayout)`. İçerik (taslak `#p-vol`): başlık "Ses" (`asDetail` iken yok; denetim merkezi kendi `BackHeader`'ını koyar), `SliderRow` (ses simgesi), ayırıcı, "Çıkış", her cihaz için `ListRow` (tür simgesi, varsayılansa simge mavi + `Check`), ayırıcı, `LinkRow` "Ses Ayarları…". `CanSwitch` false ise satır tıklaması `ms-settings:sound` açar. Servis `Changed` → satırlar yerinde güncellenir, cihaz sayısı değişirse yığın yeniden kurulur ve `Relayout`.
  - Menü çubuğunda `"volume"` üzerinde `ItemWheel` → `audio.SetVolume(AudioRules.Wheel(audio.Volume, delta))`.

- [ ] **Step 1:** Uygula.
- [ ] **Step 2: Elle doğrulama:** kaydırıcı Windows ses düzeyini değiştiriyor ve Windows'tan (klavye ses tuşu) yapılan değişiklik panelde anında görünüyor; tekerlek çalışıyor. Kullanıcıya sorarak çıkış cihazını değiştir → ses gerçekten o cihaza geçiyor, Windows ses ayarında da görünüyor; eskisine dön. Review Focus 2: panel açıkken Ayarlar → Ses'ten varsayılanı değiştir → panel güncelleniyor, çökme yok. Ekran görüntüsünü taslakla yan yana kullanıcıya göster.
- [ ] **Step 3:** Commit `feat: ses servisi ve ses paneli`

---

### Task 5: Ağ — servis, değişen menü çubuğu simgesi, ağ paneli

**Files:** Create `Services/NetworkService.cs`, `Panels/NetworkPanel.cs`; Modify `SystemServices.cs`, `PanelController.cs`, `MenuBarController.cs` ya da `PanelController` (simge güncellemesi), `NativeMethods.txt`.

**Interfaces:**
- Consumes: `NetworkRules`, `WifiListModel` (Task 2); öğeler, `PanelContext`, `SystemServices` (Task 3–4).
- Produces:
  - `sealed record WifiScan(WifiList List, bool LocationDenied, bool NoAdapter)`; `sealed class NetworkService : IDisposable { bool EthernetUp; string EthernetAlias; ulong EthernetSpeedBps; bool WifiAvailable; bool WifiRadioOn; string? ConnectedSsid; int ConnectedBars; NetworkGlyph Glyph; event Action? Changed; Task<WifiScan> ScanAsync(); Task SetWifiRadioAsync(bool on); Task<bool> ConnectAsync(WifiNetwork n); }`. Kablolu: `GetIfTable2` → `AdapterInfo` → `NetworkRules.PickWired`; değişiklik `NotifyIpInterfaceChange` (geri çağrı iş parçacığından `Post`). Wi‑Fi: `WiFiAdapter` (ilk bağdaştırıcı; `AvailableNetworksChanged`), bağlı ağ `NetworkAdapter.GetConnectedProfileAsync`, radyo `Radio` (`RadioKind.WiFi`, `StateChanged`). Profiller `WlanGetProfileList`. Bağlanma `WiFiAdapter.ConnectAsync(ağ, WiFiReconnectionKind.Automatic)`; `WiFiConnectionStatus.Success` değilse false. Erişim reddi → `LocationDenied`.
  - Menü çubuğu: `Changed` → tüm çubuklarda `SetNetworkGlyph` (`NetworkGlyph` → `Glyphs.*`).
  - `static class NetworkPanel { PanelStack Build(ShellHost host, NetworkService net, PanelContext ctx); }` (taslak `#p-net`): kablo bağlıysa `ListRow` (Ethernet simgesi mavi, "Ethernet", `"Bağlı · " + NetworkRules.Speed`), ayırıcı; `SwitchHeader` "Wi‑Fi"; açıkken "Bilinen ağ"/"Bilinen ağlar" (tek/çok) ve "Diğer ağlar" bölümleri (`WifiListModel`; bağlı olan simge mavi; kilit `Lock`; bağlanırken `Spinner`); kapalıyken "Wi‑Fi kapalı"; bağdaştırıcı yoksa "Wi‑Fi bulunamadı"; `LocationDenied` ise "Ağları görmek için konum izni gerekli" + `LinkRow` "Konum Ayarlarını Aç" (`ms-settings:privacy-location`); ayırıcı; `LinkRow` "Ağ Ayarları…". Panel açılınca `ScanAsync` bir kez; tarama sürerken bilinen bölüm varsa gösterilir. Tıklama `WifiListModel.OnClick`: `Connect` → satır `Busy` (`BusyGate`), sonuçta liste yenilenir; `OpenWindowsPanel` → `ms-availablenetworks:`.

- [ ] **Step 1:** Uygula.
- [ ] **Step 2: Elle doğrulama:** kablo bağlıyken çubukta kablo simgesi, panelde "Ethernet · Bağlı · 2,5 Gbit/sn". Wi‑Fi anahtarı radyoyu gerçekten kapatıp açıyor (Windows ağ ayarında görünüyor). Çevredeki ağlar listede; kilitli yeni ağa tıklayınca Windows'un ağ paneli açılıyor. Kullanıcıya sorarak kablo çıkarılırsa ya da Wi‑Fi'ye bağlanılırsa simge Wi‑Fi'ye dönüyor (soramazsan bu adımı "denenmedi" diye kaydet). Konum iznini kullanıcı kapatabilirse Review Focus 1'i dene. Ekran görüntüsünü taslakla yan yana kullanıcıya göster.
- [ ] **Step 3:** Commit `feat: ağ servisi, bağlantıya göre simge ve ağ paneli`

---

### Task 6: Denetim merkezi — ızgara, basit kutular, ağ ve ses ayrıntıları

**Files:** Create `ControlCenter/ControlCenterWindow.cs`, `ControlCenter/Tiles/{Tile,CircleTile,SliderTile}.cs`, `Services/SystemToggles.cs`, `Services/AirplaneService.cs`, `Services/FocusService.cs`; Modify `PanelController.cs`, `SystemServices.cs`.

**Interfaces:**
- Consumes: `CcState`, `DeviceRules.AirplaneOn` (Task 2); `PanelWindow` (camsız), öğeler, `NetworkPanel`, `SoundPanel` (Task 3–5); Task 1'in odak sonucu.
- Produces:
  - `sealed class ControlCenterWindow : PanelWindow { ControlCenterWindow(ShellHost host, MonitorInfo monitor, int anchorRightPx, HWND prev, SystemServices services); void ShowView(CcView v); override bool OnEscape(); }`: genişlik `CcWidth`, iki sütun, aralık `CcGap`; yerleşim spec 7.4 tablosu ve `koyu-mod-taslak.html` `.cc`. Her kutu kendi `GlassSurface`'ı (`RoundedRect(TileRadius)`; odak/ekran/ses kutuları tam genişlik). Ayrıntı görünümleri aynı köşede `CcWidth` genişlikte tek cam panel: `BackHeader` + `NetworkPanel`/`SoundPanel` içeriği (Bluetooth Task 8'de). `OnEscape` → `CcState.Back()`.
  - `Tile(host, Glyph icon, string title, string subtitle, bool on, Action onIconClick, Action? onTileClick, bool chevron)`: kutuya tıklama ayrıntıyı açar, soldaki daireye tıklama aç/kapa yapar (spec 7.4); ayrıntısı olmayan kutuda (Uçak modu) her yer aç/kapa.
  - `CircleTile(host, Glyph icon, bool on, Action onClick)` (`Circle` çapında cam daire, açıkken `IconOnBg`).
  - `SliderTile(host, string title, Glyph icon, float value, Action<float> onChange, Action? onChevron)`.
  - Kutular: **Ağ** (simge `NetworkGlyph`'e göre; kabloluyken "Ağ" / "Ethernet", yalnız Wi‑Fi'deyken "Wi‑Fi" / SSID, hiçbiri yokken "Wi‑Fi" / "Bağlı değil" ya da radyo kapalıysa "Kapalı"; daire Wi‑Fi radyosunu aç/kapa; kutu → `CcView.Network`), **Uçak Modu** ("Açık"/"Kapalı"), **Karanlık mod** dairesi (Windows koyu modda açık), **Ekran görüntüsü** dairesi, **Odak** (tam genişlik), **Ses** `SliderTile` (ok → `CcView.Output`). Şu an çalan, Ekran ve Bluetooth için yer tutucu kutular (Task 7–8).
  - `static class SystemToggles { void SetDarkMode(bool dark); void Screenshot(); }`: `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize` `AppsUseLightTheme` ve `SystemUsesLightTheme` (0 = koyu) + `SendMessageTimeout(HWND_BROADCAST, WM_SETTINGCHANGE, 0, "ImmersiveColorSet", SMTO_ABORTIFHUNG, 200)`; ekran görüntüsü önce paneli kapatır, 150 ms sonra `ms-screenclip:`.
  - `sealed class AirplaneService { Task<bool> IsOnAsync(); Task SetAsync(bool on); event Action? Changed; }`: tüm `Radio`'lar; açarken hangi radyoların açık olduğunu bellekte saklar, kapatırken yalnızca onları açar (bilinmiyorsa hepsini) (*benim kararım*: Windows'un uçak modu da önceki durumu geri getirir).
  - `sealed class FocusService { bool Supported; bool IsOn; event Action? Changed; void Toggle(); }`: Task 1 sonucuna göre; desteklenmiyorsa `Toggle` `ms-settings:notifications` açar ve kutu alt satırsız görünür.

- [ ] **Step 1:** Uygula.
- [ ] **Step 2: Elle doğrulama:** Denetim merkezini koyu ve açık temada aç, `koyu-mod-taslak.html` (Koyu / Açık · koyu yazı) ile yan yana ekran görüntüsünü kullanıcıya göster. Karanlık mod dairesi Windows'u gerçekten değiştiriyor ve tüm kabuk anında yeni temaya geçiyor (geri al). Ekran görüntüsü aracı açılıyor, denetim merkezi görüntüde yok. Ağ ve ses ayrıntıları açılıyor, sol üstteki ok ve Esc geri götürüyor, ikinci Esc kapatıyor. Uçak modu: **kullanıcıya sorduktan sonra** aç → Wi‑Fi ve Bluetooth kapanıyor, kapat → önceki hallerine dönüyor. Odak: Task 1 sonucuna göre gerçek etki ya da ayarlar sayfası.
- [ ] **Step 3:** Commit `feat: denetim merkezi ızgarası, karanlık mod, ekran görüntüsü, uçak modu, odak`

---

### Task 7: Şu an çalan ve ekran parlaklığı

**Files:** Create `Services/MediaService.cs`, `Services/BrightnessService.cs`, `ControlCenter/Tiles/NowPlayingTile.cs`; Modify `ControlCenterWindow.cs`, `SystemServices.cs`, `NativeMethods.txt`.

**Interfaces:**
- Consumes: `DeviceRules.NowPlaying`, `ToMonitor`, `FromMonitors`, `CoalescingWorker<float>` (Task 2); `IconVisual(ReadOnlyMemory<byte>, …)` (Task 3); `SliderTile` (Task 6); `MonitorManager` (1b).
- Produces:
  - `sealed class MediaService : IDisposable { bool HasSession; string Title; string Subtitle; bool IsPlaying; byte[]? Artwork; event Action? Changed; Task PreviousAsync(); Task TogglePlayPauseAsync(); Task NextAsync(); }`: `GlobalSystemMediaTransportControlsSessionManager` (`CurrentSessionChanged`, oturumun `MediaPropertiesChanged`, `PlaybackInfoChanged`); uygulama adı `SourceAppUserModelId`'den; kapak `Thumbnail.OpenReadAsync` → bayt dizisi (en fazla 1 MB). Yalnızca denetim merkezi açıkken abone olunur.
  - `NowPlayingTile` (taslak `.np`, 2 satır yükseklik): kapak `Art`/`ArtRadius` (yoksa taslaktaki degrade), başlık/alt satır, geri/oynat‑durdur/ileri simgeleri (oynarken duraklat simgesi). Oturum yokken düğmeler %40 opak ve tıklanmaz.
  - `sealed class BrightnessService : IDisposable { bool Supported; float Level; event Action? Changed; void Refresh(); void Set(float level); }`: `Refresh` arka planda tüm `HMONITOR`'lar için `GetPhysicalMonitorsFromHMONITOR` + `GetMonitorBrightness`; destekleyenleri saklar, `Level = FromMonitors`. `Set` → `CoalescingWorker` her monitöre `SetMonitorBrightness(ToMonitor(level, min, max))`. Hata → `LogError`, diğer monitör sürer. `DestroyPhysicalMonitors` `Dispose`'ta ve monitör değişiminde.
  - Ekran `SliderTile` (güneş simgesi): `Supported` false ise kutu gizli ve ızgara kayar.

- [ ] **Step 1:** Uygula.
- [ ] **Step 2: Elle doğrulama:** Spotify ya da YouTube'da çalarken başlık, sanatçı ve kapak doğru; üç düğme gerçekten çalışıyor; şarkı değişince kutu güncelleniyor; hiçbir şey çalmazken "Çalan bir şey yok". Parlaklık kaydırıcısı iki monitörü birlikte değiştiriyor, hızlı sürüklemede UI takılmıyor (Review Focus 3); bir monitör desteklemiyorsa diğeri çalışıyor. RAM ölçümü (denetim merkezi açılıp kapanmış) ≤ 50 MB.
- [ ] **Step 3:** Commit `feat: şu an çalan ve ekran parlaklığı`

---

### Task 8: Bluetooth — servis, kutu, ayrıntı

**Files:** Create `Services/BluetoothService.cs`, `Panels/BluetoothPanel.cs`; Modify `ControlCenterWindow.cs`, `SystemServices.cs`.

**Interfaces:**
- Consumes: `DeviceRules.KindFromClassOfDevice`, `KindFromAppearance`, `BtSubtitle`, `BusyGate` (Task 2); öğeler, `BackHeader`, `Tile` (Task 3, 6); Task 1'in BT ses sonucu.
- Produces:
  - `sealed record BtDevice(string Id, string Name, BtKind Kind, bool Connected, int? Battery, bool CanToggle)`; `sealed class BluetoothService : IDisposable { bool Available; bool RadioOn; IReadOnlyList<BtDevice> Devices; event Action? Changed; Task SetRadioAsync(bool on); Task<bool> ToggleConnectionAsync(BtDevice d); }`: radyo `Radio` (`RadioKind.Bluetooth`); eşleşmiş klasik ve LE cihazlar `DeviceWatcher` (`BluetoothDevice.GetDeviceSelectorFromPairingState(true)`, `BluetoothLEDevice` karşılığı; ek özellik `System.Devices.Aep.IsConnected`); tür klasikte `ClassOfDevice.RawValue`, LE'de `Appearance.RawValue`; pil `DEVPKEY_Bluetooth_Battery` (`{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2`) okunabiliyorsa. `CanToggle`: Task 1 başarılıysa ses cihazlarında true (KS oneshot), diğerlerinde false. Watcher yalnızca denetim merkezi açıkken çalışır.
  - Bluetooth kutusu: daire radyoyu aç/kapa, alt satır "Açık"/"Kapalı", kutu → `CcView.Bluetooth`.
  - `static class BluetoothPanel { PanelStack Build(ShellHost host, BluetoothService bt, PanelContext ctx, Action onBack); }` (taslak `#d-bt`): `BackHeader` "Bluetooth" + anahtar, "Cihazlar", her cihaz `ListRow` (tür simgesi, bağlıysa mavi, alt satır `BtSubtitle`, bağlanırken `Spinner`), kapalıyken "Bluetooth kapalı", cihaz yoksa "Eşleşmiş cihaz yok", ayırıcı, `LinkRow` "Bluetooth Ayarları…". `CanToggle` false olan satır `ms-settings:bluetooth` açar.

- [ ] **Step 1:** Uygula.
- [ ] **Step 2: Elle doğrulama:** eşleşmiş cihazlar doğru tür simgesi ve bağlantı durumuyla listede. Kullanıcıya sorarak: Bluetooth anahtarı radyoyu kapatıp açıyor (Bluetooth klavye/fare varsa önce uyar); ses cihazında bağlan/kopar gerçekten çalışıyor (ya da Task 1 yedeğine göre ayarlar açılıyor). Hızlı çift tıklamada ikinci tıklama yok sayılıyor (Review Focus 4). Ekran görüntüsünü taslakla yan yana kullanıcıya göster.
- [ ] **Step 3:** Commit `feat: Bluetooth servisi, kutusu ve ayrıntısı`

---

### Task 9: Son doğrulama

- [ ] **Step 1:** `dotnet test` tamamı geçiyor; AOT yayın uyarısız.
- [ ] **Step 2:** spec 8'deki ölçütler: iki monitör, iki çubuk, denetim merkezi ve iki panel birer kez açılıp kapanmış, 30 sn boşta RAM (1a ölçüm komutu) ≤ 50 MB, CPU %0. Her kontrol gerçek etkisiyle denenmiş (Task 4–8 doğrulamalarının özeti).
- [ ] **Step 3:** Review Focus 1–5'in her birinin sonucu spike belgesinin "1c doğrulama" bölümüne; denenemeyenler "denenmedi" diye.
- [ ] **Step 4:** Commit `docs: 1c doğrulama sonuçları`; ardından bağımsız inceleme ve 1b-2 (tepsi) ya da 1d (dock) planı.
