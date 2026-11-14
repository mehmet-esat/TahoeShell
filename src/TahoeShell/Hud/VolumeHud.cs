using System.Numerics;
using TahoeShell.ControlCenter.Tiles;
using TahoeShell.Core.Audio;
using TahoeShell.Core.Panels;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Monitors;
using TahoeShell.Services;
using Windows.UI.Composition;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace TahoeShell.Hud;

/// <summary>
/// Ses göstergesi: klavyedeki ses tuşları Windows'un kendi kutusunu açmaz, Tahoe'daki gibi etkin monitörün sağ
/// üstünde (menü çubuğunun altında) denetim merkezinin "Ses" kutusuyla aynı görünümde cam bir gösterge belirir.
/// Adım macOS gibi 1/16. Tuşlara basılmayınca 1,5 sn sonra solarak kaybolur. Tam ekran oyunda klavye kancası
/// karışmaz, Windows'unki çalışır.
/// </summary>
internal sealed class VolumeHudController : IDisposable
{
    private readonly ShellHost _host;
    private readonly MenuBarManager _bars;
    private readonly SystemServices _services;
    private VolumeHudWindow? _window;
    private readonly Windows.System.DispatcherQueueTimer _hide;

    public VolumeHudController(ShellHost host, MenuBarManager bars, SystemServices services)
    {
        _host = host;
        _bars = bars;
        _services = services;
        _hide = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _hide.Interval = TimeSpan.FromMilliseconds(1500);
        _hide.IsRepeating = false;
        _hide.Tick += (_, _) => _window?.FadeOutAndClose(() => _window = null);
    }

    public void OnKey(int direction) // +1 yukarı, -1 aşağı, 0 sessiz
    {
        if (_services.Audio is not { } audio) return;
        if (direction == 0)
        {
            bool muted = !audio.Muted;
            audio.ToggleMute();
            Show(muted ? 0 : audio.Volume, muted);
            return;
        }
        float v = AudioRules.Key(audio.Volume, direction > 0);
        audio.SetVolume(v); // sesi açmak sessizi de kaldırır
        Show(v, v == 0);
    }

    private void Show(float level, bool muted)
    {
        var bar = _bars.Bars.FirstOrDefault(b => b.IsActive) ?? _bars.Bars.FirstOrDefault();
        if (bar is null) return;
        if (_window is null || _window.IsClosing || _window.Monitor.Handle != bar.Monitor.Handle)
        {
            _window?.Dispose();
            _window = new VolumeHudWindow(_host, bar.Monitor, bar.Bounds.bottom);
        }
        _window.Set(level, muted);
        _hide.Stop();
        _hide.Start();
    }

    public void Dispose()
    {
        _hide.Stop();
        _window?.Dispose();
    }
}

internal sealed class VolumeHudWindow : SurfaceWindow
{
    private const float Width = 300, Margin = 30, EdgeGap = 12, TopGap = 8;

    private readonly SliderTile _tile;
    public MonitorInfo Monitor { get; }
    public bool IsClosing { get; private set; }
    private bool _disposed;

    public VolumeHudWindow(ShellHost host, MonitorInfo monitor, int barBottomPx)
        : base(host, Place(monitor, barBottomPx), activatable: false)
    {
        Monitor = monitor;
        _tile = new SliderTile(host, "Ses", Glyphs.SpeakerLow, Glyphs.Volume, 0, _ => { });
        Root.Children.InsertAtTop(_tile.Visual);
        float s = Scale;
        _tile.Layout(Width, s);
        _tile.Visual.Offset = new Vector3(MathF.Round(Margin * s), MathF.Round(Margin * s), 0);
        // Açılış: hafif aşağı kayarak ve solarak (denetim merkeziyle aynı dil).
        var c = host.Compositor;
        var ease = c.CreateCubicBezierEasingFunction(new Vector2(0.2f, 1f), new Vector2(0.4f, 1f));
        var opacity = c.CreateScalarKeyFrameAnimation();
        opacity.InsertKeyFrame(0, 0);
        opacity.InsertKeyFrame(1, 1, ease);
        opacity.Duration = TimeSpan.FromMilliseconds(160);
        var offset = c.CreateScalarKeyFrameAnimation();
        offset.InsertKeyFrame(0, -8 * s);
        offset.InsertKeyFrame(1, 0, ease);
        offset.Duration = TimeSpan.FromMilliseconds(220);
        Root.StartAnimation("Opacity", opacity);
        Root.StartAnimation("Offset.Y", offset);
        Show();
    }

    private static RECT Place(MonitorInfo m, int barBottomPx)
    {
        float s = m.Scale;
        int w = (int)MathF.Ceiling((Width + 2 * Margin) * s);
        int h = (int)MathF.Ceiling((PanelMetrics.SliderTileHeight + 2 * Margin) * s);
        int right = m.Bounds.Right - (int)(EdgeGap * s) + (int)(Margin * s);
        int top = barBottomPx + (int)(TopGap * s) - (int)(Margin * s);
        return new RECT { left = right - w, top = top, right = right, bottom = top + h };
    }

    public void Set(float level, bool muted)
    {
        _tile.Slider.Value = level;
        _tile.Slider.Glyph = muted ? Glyphs.SpeakerOff : Glyphs.SpeakerLow;
    }

    public void FadeOutAndClose(Action onClosed)
    {
        if (IsClosing) return;
        IsClosing = true;
        var c = Host.Compositor;
        var opacity = c.CreateScalarKeyFrameAnimation();
        opacity.InsertKeyFrame(1, 0);
        opacity.Duration = TimeSpan.FromMilliseconds(250);
        Root.StartAnimation("Opacity", opacity);
        var t = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        t.Interval = TimeSpan.FromMilliseconds(270);
        t.IsRepeating = false;
        t.Tick += (_, _) => { Dispose(); onClosed(); };
        t.Start();
    }

    // Göstergeye tıklama alttaki pencereye geçer.
    protected override nint WndProc(uint msg, WPARAM w, LPARAM l, out bool handled)
    {
        if (msg == PInvoke.WM_NCHITTEST) { handled = true; return -1; } // HTTRANSPARENT
        handled = false;
        return 0;
    }

    public override void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _tile.Dispose();
        base.Dispose();
    }
}
