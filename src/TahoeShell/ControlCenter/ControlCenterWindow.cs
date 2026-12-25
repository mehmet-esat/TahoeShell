using System.Numerics;
using TahoeShell.ControlCenter.Tiles;
using TahoeShell.Core.Panels;
using TahoeShell.Core.Theming;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Panels;
using TahoeShell.Panels.Elements;
using TahoeShell.Services;

namespace TahoeShell.ControlCenter;

/// <summary>
/// Denetim merkezi (spec 7.4): menü çubuğunun sağ üstünde, kendi camı olan kutulardan oluşan iki sütunlu ızgara.
/// Ağ / Bluetooth kutusuna ya da ses kaydırıcısının okuna tıklayınca aynı köşede ayrıntı açılır; "‹" ve Esc geri
/// götürür, ana görünümde Esc kapatır.
/// </summary>
internal sealed class ControlCenterWindow : PanelWindow
{
    private readonly SystemServices _services;
    private readonly CcState _state = new();

    /// <summary>Kullanıcı isteği (2026-11-14): denetim merkezi %10 büyük; tüm ölçüler, yazılar ve tıklama alanları birlikte.</summary>
    protected override float Zoom => 1.10f;

    public ControlCenterWindow(ShellHost host, PanelPlacement place, SystemServices services)
        : base(host, place, glassBackground: false, PanelMetrics.CcWidth)
    {
        _services = services;
        SetContent(new ControlCenterMain(host, services, this), animate: false);
        ShowAndActivate();
    }

    public void ShowView(CcView view)
    {
        _state.Show(view);
        SetContent(view == CcView.Main ? new ControlCenterMain(Host, _services, this) : BuildDetail(view), animate: true);
    }

    private void Back()
    {
        _state.Back();
        ShowView(CcView.Main);
    }

    protected override bool OnEscape()
    {
        if (_state.View == CcView.Main) return false;
        Back();
        return true;
    }

    private PanelElement BuildDetail(CcView view)
    {
        var stack = new PanelStack(Host);
        switch (view)
        {
            case CcView.Network when _services.Network is { } net:
                stack.Add(new SwitchHeader(Host, "Ağ", onBack: Back));
                stack.Add(new NetworkPanel(Host, net, Context));
                break;
            case CcView.Bluetooth when _services.Bluetooth is { } bt:
                // Bluetooth ayrıntısının başlığında radyo anahtarı da var; başlığı panel kendisi kurar.
                return new GlassBox(Host, new BluetoothPanel(Host, bt, Context, Back));
            case CcView.Phone:
                return new GlassBox(Host, new PhonePanel(Host, _services.Phone, Context, Back));
            case CcView.Output when _services.Audio is { } audio:
                stack.Add(new SwitchHeader(Host, "Ses", onBack: Back));
                stack.Add(new SoundPanel(Host, audio, Context, asDetail: true));
                break;
            default:
                stack.Add(new SwitchHeader(Host, "", onBack: Back));
                break;
        }
        return new GlassBox(Host, stack);
    }
}

/// <summary>Denetim merkezinin ana ızgarası (koyu-mod-taslak.html .cc yerleşimi).</summary>
internal sealed class ControlCenterMain : PanelElement
{
    private readonly SystemServices _services;
    private readonly ControlCenterWindow _window;
    private readonly List<(PanelElement Element, Vector2 Pos)> _placed = [];

    private readonly Tile _network, _focus;
    private readonly NowPlayingTile _nowPlaying;
    private readonly CircleTile _bluetooth, _airDrop, _stage, _mirror, _dark, _calculator, _timer, _screenshot;
    private readonly EditControlsButton _edit;
    private readonly SliderTile? _volume, _brightness;

    public ControlCenterMain(ShellHost host, SystemServices services, ControlCenterWindow window) : base(host)
    {
        _services = services;
        _window = window;

        // Ok yok (macOS Tahoe'daki gibi): dar sütunda "Ethernet" kesiliyordu; kutuya tıklamak yine ayrıntıyı açar.
        _network = new Tile(host, Glyphs.Ethernet, "Ağ", "", false, ToggleWifi, () => window.ShowView(CcView.Network));
        services.Media.Activate();
        _nowPlaying = new NowPlayingTile(host, services.Media);
        // Bluetooth ve uçak modu macOS Tahoe'daki gibi daire. Bluetooth dairesi ayrıntıyı açar (radyo anahtarı ve
        // cihazlar orada); uçak modu dairesi doğrudan aç/kapa.
        _bluetooth = new CircleTile(host, Glyphs.Bluetooth, false, () => window.ShowView(CcView.Bluetooth));
        // Tahoe fotoğrafındaki düzen (kullanıcı isteği 2026-11-14: birebir). Windows karşılıkları:
        // AirDrop → telefon paneli (Köprü kurulu değilse yakındaki paylaşım ayarı), Stage Manager → Mission Control, Ekran Yansıtma → Yansıt (Win+K),
        // alt sıra mavi daireler: karanlık mod, Hesap Makinesi, Saat (zamanlayıcı), ekran görüntüsü.
        _airDrop = new CircleTile(host, Glyphs.AirDrop, true, () =>
        {
            if (services.Phone.Installed) window.ShowView(CcView.Phone);
            else window.Context.OpenUri("ms-settings:crossdevice");
        });
        _stage = new CircleTile(host, Glyphs.StageManager, false, () => { window.Context.Close(); host.RaiseCommand(7); });
        _mirror = new CircleTile(host, Glyphs.ScreenMirroring, false, () => { window.Context.Close(); SystemToggles.Cast(host.LogError); });
        _dark = new CircleTile(host, Glyphs.DarkMode, false,
            () =>
            {
                window.HoldOpenBriefly();
                SystemToggles.SetDarkMode(host.Theme != Core.Theming.ThemeMode.Dark, host.LogError);
            }, accent: true);
        _calculator = new CircleTile(host, Glyphs.Calculator, false, () => window.Context.OpenUri("calculator:"), accent: true);
        _timer = new CircleTile(host, Glyphs.Timer, false, () => window.Context.OpenUri("ms-clock:"), accent: true);
        _screenshot = new CircleTile(host, Glyphs.Screenshot, false, () =>
        {
            window.Context.Close();
            SystemToggles.Screenshot(host.LogError);
        }, accent: true);
        _edit = new EditControlsButton(host, "Denetimleri Düzenle", () => { window.Context.Close(); SystemToggles.QuickSettings(host.LogError); });
        // Odak: Windows "Rahatsız Etme"yi değiştirmenin kullanılabilir yolu yok (1c spike) → bildirim ayarları.
        _focus = new Tile(host, Glyphs.Moon, "Odak", null, false,
            () => window.Context.OpenUri("ms-settings:notifications"), () => window.Context.OpenUri("ms-settings:notifications"), chevron: true);
        if (services.Audio is { } audio)
        {
            // Sağdaki yuvarlak düğme ses çıkışı ayrıntısını açar (Tahoe'daki AirPlay düğmesinin yeri).
            _volume = new SliderTile(host, "Ses", audio.Muted ? Glyphs.SpeakerOff : Glyphs.SpeakerLow, Glyphs.Volume,
                audio.Volume, v => audio.SetVolume(v), () => window.ShowView(CcView.Output),
                onChevron: () => window.ShowView(CcView.Output));
            audio.Changed += OnAudioChanged;
        }
        if (services.Brightness is { } brightness)
        {
            // Ekran kutusu yalnızca DDC/CI destekleyen monitör varken görünür; açılışta parlaklık bir kez okunur.
            _brightness = new SliderTile(host, "Ekran", Glyphs.Sun, Glyphs.Sun, brightness.Level, brightness.Set,
                () => window.Context.OpenUri("ms-settings:display"), Glyphs.Display);
            brightness.Changed += OnBrightnessChanged;
            brightness.Refresh();
        }

        foreach (var e in Elements)
            if (e != null) Visual.Children.InsertAtTop(e.Visual);

        if (services.Network is { } net) net.Changed += UpdateNetwork;
        if (services.Bluetooth is { } bt) bt.Changed += UpdateBluetooth;
        UpdateBluetooth();
        host.ThemeChanged += UpdateDark;
        UpdateNetwork();
    }

    // ---- Durum ----

    private void UpdateNetwork()
    {
        if (_services.Network is not { } net) return;
        _network.Glyph = NetworkPanel.GlyphFor(net.Glyph);
        if (net.EthernetUp)
        {
            _network.Title = "Ağ";
            _network.Subtitle = "Ethernet";
            _network.On = true;
        }
        else
        {
            _network.Title = "Wi‑Fi";
            _network.Subtitle = net.ConnectedSsid ?? (net.WifiConnected ? "Bağlı" : net.WifiRadioOn ? "Bağlı değil" : "Kapalı");
            _network.On = net.WifiRadioOn;
        }
    }

    private void ToggleWifi()
    {
        // Kabloluyken daire Wi‑Fi'yi değil ağ ayrıntısını açar (simge kabloyu gösteriyor).
        if (_services.Network is not { } net || net.EthernetUp || !net.WifiAvailable)
        {
            _window.ShowView(CcView.Network);
            return;
        }
        if (!net.RadioGate.TryEnter()) return;
        _network.Dim = true;
        _ = Run(net.SetWifiRadioAsync(!net.WifiRadioOn), net.RadioGate, () => _network.Dim = false);
    }

    private void UpdateBluetooth()
    {
        var bt = _services.Bluetooth;
        bool on = bt?.RadioOn ?? false;
        _bluetooth.On = on;
    }

    private void UpdateDark() { } // alt sıradaki daire her zaman mavi (Tahoe); tema anında değişir

    private void OnAudioChanged()
    {
        if (_services.Audio is not { } audio || _volume is null) return;
        _volume.Slider.Value = audio.Volume;
        _volume.Slider.Glyph = audio.Muted ? Glyphs.SpeakerOff : Glyphs.SpeakerLow;
    }

    private PanelElement?[] Elements =>
        [_network, _nowPlaying, _bluetooth, _airDrop, _focus, _stage, _mirror, _brightness, _volume, _dark, _calculator, _timer, _screenshot, _edit];

    private bool _brightnessShown;

    private void OnBrightnessChanged()
    {
        if (_services.Brightness is not { } b || _brightness is null) return;
        _brightness.Slider.Value = b.Level;
        if (b.Supported != _brightnessShown) _window.Context.Relayout();
    }

    private bool _disposed;

    /// <summary>İşi bekler; <paramref name="gate"/> her durumda bırakılır (servisteki kilit pencereden uzun yaşar),
    /// <paramref name="then"/> yalnızca pencere hâlâ açıksa çalışır.</summary>
    private async Task Run(Task work, Core.Panels.BusyGate gate, Action then)
    {
        try { await work.ConfigureAwait(false); }
        catch (Exception e) { Host.LogError(e); }
        Host.Post(() =>
        {
            gate.Exit();
            if (!_disposed) then();
        });
    }

    // ---- Yerleşim ----

    private void Place(PanelElement e, float x, float y, float w)
    {
        e.OriginDip = OriginDip + new Vector2(x, y);
        e.Layout(w, Scale);
        e.Visual.Offset = PxOffset(x, y);
        _placed.Add((e, new Vector2(x, y)));
    }

    protected override void OnLayout()
    {
        _placed.Clear();
        float gap = PanelMetrics.CcGap, w = WidthDip, cw = (w - gap) / 2;
        float th = PanelMetrics.TileHeight;

        // macOS Tahoe düzeni: [Ağ | Şu an çalan], [Bluetooth, Uçak modu | ↑], [Odak | Karanlık, Ekran görüntüsü],
        // Ekran, Ses. Daireler yarım sütunun ortasında.
        float c = PanelMetrics.Circle, half = (cw - gap) / 2;
        float CircleX(float colX, int i) => colX + i * (half + gap) + (half - c) / 2;

        Place(_network, 0, 0, cw);
        _nowPlaying.FixedHeight = 2 * th + gap;
        Place(_nowPlaying, cw + gap, 0, cw);
        float y = th + gap;
        Place(_bluetooth, CircleX(0, 0), y + (th - c) / 2, c);
        Place(_airDrop, CircleX(0, 1), y + (th - c) / 2, c);
        y += th + gap;

        Place(_focus, 0, y, cw);
        Place(_stage, CircleX(cw + gap, 0), y + (th - c) / 2, c);
        Place(_mirror, CircleX(cw + gap, 1), y + (th - c) / 2, c);
        y += th;
        _brightnessShown = _brightness != null && _services.Brightness?.Supported == true;
        if (_brightness != null) _brightness.Visual.IsVisible = _brightnessShown;
        if (_brightnessShown)
        {
            y += gap;
            Place(_brightness!, 0, y, w);
            y += _brightness!.HeightDip;
        }
        if (_volume != null)
        {
            y += gap;
            Place(_volume, 0, y, w);
            y += _volume.HeightDip;
        }
        // Alt sıra: dört mavi daire, sütunlarla hizalı.
        y += gap;
        Place(_dark, CircleX(0, 0), y, c);
        Place(_calculator, CircleX(0, 1), y, c);
        Place(_timer, CircleX(cw + gap, 0), y, c);
        Place(_screenshot, CircleX(cw + gap, 1), y, c);
        y += c + 18;
        _edit.Layout(0, Scale);
        Place(_edit, (w - _edit.WidthHint) / 2, y, _edit.WidthHint);
        y += _edit.HeightDip;
        HeightDip = y;
    }

    public override void Recolor()
    {
        foreach (var e in Elements) e?.Recolor();
    }

    public override PanelElement? HitTest(Vector2 local)
    {
        foreach (var (e, pos) in _placed)
        {
            var p = local - pos;
            if (p.X >= 0 && p.Y >= 0 && p.X < e.WidthDip && p.Y < e.HeightDip) return e.HitTest(p);
        }
        return null;
    }

    public override void Dispose()
    {
        _disposed = true;
        if (_services.Network is { } net) net.Changed -= UpdateNetwork;
        if (_services.Bluetooth is { } bt) bt.Changed -= UpdateBluetooth;
        if (_services.Audio is { } audio) audio.Changed -= OnAudioChanged;
        if (_services.Brightness is { } brightness) brightness.Changed -= OnBrightnessChanged;
        _services.Media.Deactivate();
        Host.ThemeChanged -= UpdateDark;
        foreach (var e in Elements) e?.Dispose();
        base.Dispose();
    }
}
