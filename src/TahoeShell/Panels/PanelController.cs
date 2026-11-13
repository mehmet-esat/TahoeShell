using TahoeShell.ControlCenter.Tiles;
using TahoeShell.Core.Panels;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Menus;
using TahoeShell.Panels.Elements;
using TahoeShell.Core.Audio;
using TahoeShell.Services;

namespace TahoeShell.Panels;

/// <summary>
/// Menü çubuğunun sağındaki ağ, ses ve denetim merkezi simgelerini panellere bağlar. Aynı simgeye tekrar tıklama
/// paneli kapatır, başka simge o panele geçer; açık panelin simgesi vurgulu kalır. Panel ile açılır menü aynı anda
/// açık olmaz.
/// </summary>
internal sealed class PanelController : IDisposable
{
    private readonly ShellHost _host;
    private readonly MenuBarManager _bars;
    private readonly SystemServices _services;
    private MenuBarWindow? _openBar;
    private PanelKind? _openKind;
    private PanelWindow? _open;

    public PanelController(ShellHost host, MenuBarManager bars, SystemServices services)
    {
        _host = host;
        _bars = bars;
        _services = services;
        bars.BarsRebuilding += CloseForRebuild;
        bars.BarsRebuilt += Subscribe;
        if (services.Network is { } net) net.Changed += UpdateNetworkGlyph;
        Subscribe();
        // "TahoeShell.exe --notifications": etkin menü çubuğunda bildirim merkezi.
        host.CommandReceived += code =>
        {
            string? id = code switch { 3 => "clock", 8 => "cc", 9 => "network", 10 => "volume", _ => null };
            if (id is null) return;
            var bar = _bars.Bars.FirstOrDefault(b => b.IsActive) ?? _bars.Bars.FirstOrDefault();
            if (bar != null) OnItemClicked(bar, id, default);
        };
    }

    /// <summary>Menü çubuğundaki ağ simgesi o anki bağlantıyı gösterir (kablo / Wi‑Fi sinyali / kapalı).</summary>
    private void UpdateNetworkGlyph()
    {
        if (_services.Network is not { } net) return;
        var glyph = NetworkPanel.GlyphFor(net.Glyph);
        foreach (var bar in _bars.Bars) bar.SetNetworkGlyph(glyph);
    }

    private static void CloseForRebuild() => PanelWindow.CloseAll(restoreFocus: false);

    private void Subscribe()
    {
        foreach (var bar in _bars.Bars)
        {
            bar.ItemClicked -= OnItemClicked;
            bar.ItemClicked += OnItemClicked;
            bar.ItemWheel -= OnItemWheel;
            bar.ItemWheel += OnItemWheel;
        }
        UpdateNetworkGlyph();
    }

    private static PanelKind? KindOf(string id) => id switch
    {
        "network" => PanelKind.Network,
        "volume" => PanelKind.Volume,
        "cc" => PanelKind.ControlCenter,
        "clock" => PanelKind.Notifications,
        _ => null,
    };

    private static string IdOf(PanelKind kind) => kind switch
    {
        PanelKind.Network => "network",
        PanelKind.Volume => "volume",
        PanelKind.Notifications => "clock",
        _ => "cc",
    };

    private void OnItemClicked(MenuBarWindow bar, string id, System.Drawing.Point anchor)
    {
        if (KindOf(id) is not { } kind) return;
        PanelKind? open = PanelWindow.IsOpen && _openBar == bar ? _openKind : null;
        if (PanelRules.Next(open, kind) is not { } next)
        {
            PanelWindow.CloseAll();
            return;
        }
        Open(bar, next);
    }

    /// <summary>Ses simgesinin üstünde tekerlek: ses düzeyi.</summary>
    private void OnItemWheel(MenuBarWindow bar, string id, int delta)
    {
        if (id == "volume" && _services.Audio is { } audio)
            audio.SetVolume(AudioRules.Wheel(audio.Volume, delta));
    }

    private void Open(MenuBarWindow bar, PanelKind kind)
    {
        // Açık menü kapanır (odağı önceki pencereye verir); ön plan izleyicisi kendi pencerelerimizi saymaz.
        MenuWindow.CloseAll();
        PanelWindow.CloseAll(restoreFocus: false);
        string id = IdOf(kind);
        if (!bar.TryGetItemRight(id, out int right)) return;
        // Denetim merkezi monitörün sağ üstünde açılır (spec 7.4); ağ ve ses panelleri simgenin altında.
        if (kind is PanelKind.ControlCenter or PanelKind.Notifications) right = bar.Monitor.Bounds.Right;
        var place = new PanelPlacement(bar.Monitor, right, bar.Bounds.bottom, _bars.Foreground.Foreground);

        PanelWindow window = kind switch
        {
            PanelKind.Volume when _services.Audio is { } audio => PanelWindow.Open(_host, place, ctx => new SoundPanel(_host, audio, ctx)),
            PanelKind.Network when _services.Network is { } net => PanelWindow.Open(_host, place, ctx => new NetworkPanel(_host, net, ctx)),
            PanelKind.ControlCenter => new ControlCenter.ControlCenterWindow(_host, place, _services),
            PanelKind.Notifications => new NotificationCenterWindow(_host, place, _services.Notifications),
            _ => PanelWindow.Open(_host, place, ctx => SampleContent(ctx)),
        };
        if (window.IsClosed) return; // odak alamadı
        _open = window;
        _openBar = bar;
        _openKind = kind;
        bar.SetHighlighted(id);
        window.Closed += () =>
        {
            if (_open != window) return; // başka panele geçildi
            bar.SetHighlighted(null);
            _open = null;
            _openBar = null;
            _openKind = null;
        };
    }

    /// <summary>Task 3 çatı denemesi; Task 4–6'da gerçek içeriklerle değişir.</summary>
    private PanelElement SampleContent(PanelContext ctx)
    {
        var stack = new PanelStack(_host);
        stack.Add(new ListRow(_host, Glyphs.Ethernet, "Ethernet", "Bağlı · 2,5 Gbit/sn") { IconOn = true });
        stack.Add(new SeparatorLine(_host));
        SwitchHeader? wifi = null;
        wifi = new SwitchHeader(_host, "Wi‑Fi", on: true, onToggle: v => wifi!.On = v);
        stack.Add(wifi);
        stack.Add(new SectionLabel(_host, "Bilinen ağ"));
        ListRow? home = null;
        home = new ListRow(_host, Glyphs.WiFi, "EvAğı_5G", trailing: RowTrailing.Lock, onClick: () => home!.Busy = !home.Busy);
        stack.Add(home);
        stack.Add(new SectionLabel(_host, "Diğer ağlar"));
        stack.Add(new ListRow(_host, Glyphs.WiFi, "Çok uzun bir kablosuz ağ adı ki satıra sığmasın diye", trailing: RowTrailing.Lock, onClick: () => { }));
        stack.Add(new ThinSlider(_host, Glyphs.SpeakerLow, Glyphs.Volume, 0.34f, _ => { }) { InsetX = PanelMetrics.RowPadX, MarginY = 6 });
        stack.Add(new SeparatorLine(_host));
        stack.Add(new ListRow(_host, null, "Ağ Ayarları…", onClick: () => ctx.OpenUri("ms-settings:network")));
        return stack;
    }

    public void Dispose()
    {
        _bars.BarsRebuilt -= Subscribe;
        _bars.BarsRebuilding -= CloseForRebuild;
        if (_services.Network is { } net) net.Changed -= UpdateNetworkGlyph;
        PanelWindow.CloseAll(restoreFocus: false);
    }
}
