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
    private readonly Core.Panels.BusyGate _wifiGate = new(), _airplaneGate = new(), _bluetoothGate = new();

    private readonly Tile _network, _bluetooth, _airplane, _focus;
    private readonly NowPlayingTile _nowPlaying;
    private readonly CircleTile _dark, _screenshot;
    private readonly SliderTile? _volume, _brightness;

    public ControlCenterMain(ShellHost host, SystemServices services, ControlCenterWindow window) : base(host)
    {
        _services = services;
        _window = window;

        // Ok yok (macOS Tahoe'daki gibi): dar sütunda "Ethernet" kesiliyordu; kutuya tıklamak yine ayrıntıyı açar.
        _network = new Tile(host, Glyphs.Ethernet, "Ağ", "", false, ToggleWifi, () => window.ShowView(CcView.Network));
        services.Media.Activate();
        _nowPlaying = new NowPlayingTile(host, services.Media);
        // Okun yeri yok: dar sütunda "Bluetooth" kesiliyordu (taslakta da ok yok).
        _bluetooth = new Tile(host, Glyphs.Bluetooth, "Bluetooth", "Kapalı", false, ToggleBluetooth,
            () => window.ShowView(CcView.Bluetooth));
        var airplane = services.Airplane;
        _airplane = new Tile(host, Glyphs.Airplane, "Uçak Modu", "Kapalı", false, ToggleAirplane, null);
        _dark = new CircleTile(host, Glyphs.DarkMode, host.Theme == Core.Theming.ThemeMode.Dark,
            () => SystemToggles.SetDarkMode(host.Theme != Core.Theming.ThemeMode.Dark, host.LogError));
        _screenshot = new CircleTile(host, Glyphs.Screenshot, false, () =>
        {
            window.Context.Close();
            SystemToggles.Screenshot(host.LogError);
        });
        // Odak: Windows "Rahatsız Etme"yi değiştirmenin kullanılabilir yolu yok (1c spike) → bildirim ayarları.
        _focus = new Tile(host, Glyphs.Moon, "Odak", null, false,
            () => window.Context.OpenUri("ms-settings:notifications"), null);
        if (services.Audio is { } audio)
        {
            // Sağdaki yuvarlak düğme ses çıkışı ayrıntısını açar (Tahoe'daki AirPlay düğmesinin yeri).
            _volume = new SliderTile(host, "Ses", audio.Muted ? Glyphs.SpeakerOff : Glyphs.SpeakerLow, Glyphs.Volume,
                audio.Volume, v => audio.SetVolume(v), () => window.ShowView(CcView.Output));
            audio.Changed += OnAudioChanged;
        }
        if (services.Brightness is { } brightness)
        {
            // Ekran kutusu yalnızca DDC/CI destekleyen monitör varken görünür; açılışta parlaklık bir kez okunur.
            _brightness = new SliderTile(host, "Ekran", Glyphs.Sun, Glyphs.Sun, brightness.Level, brightness.Set);
            brightness.Changed += OnBrightnessChanged;
            brightness.Refresh();
        }

        foreach (var e in Elements)
            if (e != null) Visual.Children.InsertAtTop(e.Visual);

        if (services.Network is { } net) net.Changed += UpdateNetwork;
        if (airplane != null) airplane.Changed += UpdateAirplane;
        if (services.Bluetooth is { } bt) bt.Changed += UpdateBluetooth;
        UpdateBluetooth();
        host.ThemeChanged += UpdateDark;
        UpdateNetwork();
        // Uçak modu bildirimi her zaman gelmez (radyolar zaten kapalıyken): açılışta yeniden oku.
        airplane?.Refresh();
        UpdateAirplane();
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
        if (!_wifiGate.TryEnter()) return;
        _network.Dim = true;
        _ = Run(net.SetWifiRadioAsync(!net.WifiRadioOn), () => { _wifiGate.Exit(); _network.Dim = false; });
    }

    private void UpdateAirplane()
    {
        bool on = _services.Airplane?.IsOn ?? false;
        _airplane.On = on;
        _airplane.Subtitle = on ? "Açık" : "Kapalı";
    }

    private void ToggleAirplane()
    {
        if (_services.Airplane is not { } air || !_airplaneGate.TryEnter()) return;
        _airplane.Dim = true;
        _ = Run(air.SetAsync(!air.IsOn), () => { _airplaneGate.Exit(); _airplane.Dim = false; UpdateAirplane(); });
    }

    private void UpdateBluetooth()
    {
        var bt = _services.Bluetooth;
        bool on = bt?.RadioOn ?? false;
        _bluetooth.On = on;
        _bluetooth.Subtitle = on ? "Açık" : "Kapalı";
    }

    private void ToggleBluetooth()
    {
        if (_services.Bluetooth is not { Available: true } bt)
        {
            _window.Context.OpenUri("ms-settings:bluetooth");
            return;
        }
        if (!_bluetoothGate.TryEnter()) return;
        _bluetooth.Dim = true;
        _ = Run(bt.SetRadioAsync(!bt.RadioOn), () => { _bluetoothGate.Exit(); _bluetooth.Dim = false; UpdateBluetooth(); });
    }

    private void UpdateDark() => _dark.On = Host.Theme == Core.Theming.ThemeMode.Dark;

    private void OnAudioChanged()
    {
        if (_services.Audio is not { } audio || _volume is null) return;
        _volume.Slider.Value = audio.Volume;
        _volume.Slider.Glyph = audio.Muted ? Glyphs.SpeakerOff : Glyphs.SpeakerLow;
    }

    private PanelElement?[] Elements => [_network, _nowPlaying, _bluetooth, _airplane, _dark, _screenshot, _focus, _brightness, _volume];

    private bool _brightnessShown;

    private void OnBrightnessChanged()
    {
        if (_services.Brightness is not { } b || _brightness is null) return;
        _brightness.Slider.Value = b.Level;
        if (b.Supported != _brightnessShown) _window.Context.Relayout();
    }

    private bool _disposed;

    private async Task Run(Task work, Action then)
    {
        try { await work.ConfigureAwait(false); }
        catch (Exception e) { Host.LogError(e); }
        Host.Post(() => { if (!_disposed) then(); });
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

        Place(_network, 0, 0, cw);
        _nowPlaying.FixedHeight = 2 * th + gap;
        Place(_nowPlaying, cw + gap, 0, cw);
        Place(_bluetooth, 0, th + gap, cw);

        float y = 2 * (th + gap);
        Place(_airplane, 0, y, cw);
        float c = PanelMetrics.Circle, half = (cw - gap) / 2;
        Place(_dark, cw + gap + (half - c) / 2, y + (th - c) / 2, c);
        Place(_screenshot, cw + gap + half + gap + (half - c) / 2, y + (th - c) / 2, c);
        y += th + gap;

        Place(_focus, 0, y, w);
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
        if (_services.Airplane is { } air) air.Changed -= UpdateAirplane;
        if (_services.Bluetooth is { } bt) bt.Changed -= UpdateBluetooth;
        if (_services.Audio is { } audio) audio.Changed -= OnAudioChanged;
        if (_services.Brightness is { } brightness) brightness.Changed -= OnBrightnessChanged;
        _services.Media.Deactivate();
        Host.ThemeChanged -= UpdateDark;
        foreach (var e in Elements) e?.Dispose();
        base.Dispose();
    }
}
