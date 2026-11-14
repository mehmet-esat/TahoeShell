using System.Numerics;
using TahoeShell.Core.Theming;
using TahoeShell.Dock;
using TahoeShell.Glass;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Monitors;
using TahoeShell.Text;
using Windows.Win32.Foundation;

namespace TahoeShell.Switcher;

/// <summary>
/// Uygulama değiştirici (macOS Cmd+Tab → Alt+Tab): Alt+Tab ortada cam bir şerit açar; çalışan uygulamalar en son
/// kullanılan sırayla (ilk seçili olan bir önceki uygulama), Tab/Shift+Tab ve oklar gezinir, Alt bırakılınca seçilen
/// uygulamanın pencereleri öne gelir, Esc vazgeçer. Uygulama başına tek ikon (pencere değil), macOS'taki gibi.
/// </summary>
internal sealed class SwitcherController : IDisposable
{
    private readonly ShellHost _host;
    private readonly MenuBarManager _bars;
    private readonly DockController _dock;
    private SwitcherWindow? _window;

    /// <summary>Windows tuşu tek başına basıldı (Başlat yerine Tahoe Uygulamalar açılır).</summary>
    public event Action? LauncherRequested;

    /// <summary>Klavyedeki ses tuşu: +1, -1, 0 (sessiz).</summary>
    public event Action<int>? VolumeKey;

    public SwitcherController(ShellHost host, MenuBarManager bars, DockController dock)
    {
        _host = host;
        _bars = bars;
        _dock = dock;
        KeyboardHook.Start(key => host.Post(() => OnKey(key)));
        // Deneme/otomasyon: --switcher (aç), --switcher-next, --switcher-cancel
        host.CommandReceived += code =>
        {
            if (code == 4) { KeyboardHook.Open = true; OnKey(SwitchKey.OpenNext); }
            else if (code == 5) OnKey(SwitchKey.Next);
            else if (code == 6) { KeyboardHook.Open = false; OnKey(SwitchKey.Cancel); }
            else if (code == 11) OnKey(SwitchKey.VolumeUp);
            else if (code == 12) OnKey(SwitchKey.VolumeDown);
        };
    }

    private void OnKey(SwitchKey key)
    {
        switch (key)
        {
            case SwitchKey.OpenNext or SwitchKey.OpenPrev:
                Open(key == SwitchKey.OpenPrev);
                break;
            case SwitchKey.Next: _window?.Move(1); break;
            case SwitchKey.Prev: _window?.Move(-1); break;
            case SwitchKey.Commit:
                var target = _window?.Selected;
                CloseWindow();
                if (target != null) DockController.ActivateWindows(target.Windows);
                break;
            case SwitchKey.Cancel:
                CloseWindow();
                break;
            case SwitchKey.Launcher:
                LauncherRequested?.Invoke();
                break;
            case SwitchKey.VolumeUp: VolumeKey?.Invoke(1); break;
            case SwitchKey.VolumeDown: VolumeKey?.Invoke(-1); break;
            case SwitchKey.VolumeMute: VolumeKey?.Invoke(0); break;
        }
    }

    private void Open(bool backwards)
    {
        CloseWindow();
        var groups = Ordered();
        if (groups.Count == 0) { KeyboardHook.Open = false; return; }
        var monitor = MonitorOfForeground();
        if (monitor is null) { KeyboardHook.Open = false; return; }
        _window = new SwitcherWindow(_host, monitor, groups, _dock.Icons);
        _window.Move(backwards ? -1 : (groups.Count > 1 ? 1 : 0));
    }

    private void CloseWindow()
    {
        _window?.Dispose();
        _window = null;
    }

    /// <summary>Uygulamalar, en üstteki penceresinin Z sırasına göre (en son kullanılan önce); küçültülmüşler sonda.</summary>
    private List<WindowTracker.AppGroup> Ordered()
    {
        var z = WindowTracker.TopLevelZOrder();
        var index = new Dictionary<nint, int>();
        for (int i = 0; i < z.Count; i++) index[z[i]] = i;
        return _dock.Tracker.Groups
            .Where(g => g.Windows.Count > 0)
            .OrderBy(g => g.Windows.All(WindowTracker.IsIconic) ? 1 : 0)
            .ThenBy(g => g.Windows.Select(h => index.GetValueOrDefault(h, int.MaxValue)).Min())
            .ToList();
    }

    private MonitorInfo? MonitorOfForeground()
    {
        var bar = _bars.Bars.FirstOrDefault(b => b.IsActive);
        return bar?.Monitor ?? _bars.Monitors.Monitors.FirstOrDefault(m => m.IsPrimary);
    }

    public void Dispose()
    {
        KeyboardHook.Stop();
        CloseWindow();
    }
}

internal sealed class SwitcherWindow : SurfaceWindow
{
    private const float Pad = 16, Gap = 6, Radius = 30, NameH = 28, Margin = 40;

    private readonly IReadOnlyList<WindowTracker.AppGroup> _groups;
    private readonly GlassSurface _glass;
    private readonly ShapeVisualHolder _highlight;
    private readonly List<IconVisual> _icons = [];
    private readonly TextVisual _name;
    private readonly GlassStyle _style;
    private readonly float _icon, _cell;
    private int _sel;

    public WindowTracker.AppGroup? Selected => _sel >= 0 && _sel < _groups.Count ? _groups[_sel] : null;

    public SwitcherWindow(ShellHost host, MonitorInfo m, IReadOnlyList<WindowTracker.AppGroup> groups, DockIcons icons)
        : base(host, Place(m, groups.Count, out float icon), activatable: false)
    {
        _groups = groups;
        _icon = icon;
        _cell = icon + 20;
        _style = Themes.For(host.Theme);
        _glass = new GlassSurface(host, new GlassShape.RoundedRect(Radius));
        Root.Children.InsertAtTop(_glass.Visual);
        _highlight = new ShapeVisualHolder(host.Compositor);
        _glass.Content.Children.InsertAtTop(_highlight.Visual);
        foreach (var g in groups)
        {
            var src = icons.Resolve(g.Id, g.ExePath);
            IconVisual v = src.File != null ? new IconVisual(host, src.File, new Vector2(icon))
                : new IconVisual(host, src.HIcon, new Vector2(icon * 0.9f));
            _icons.Add(v);
            _glass.Content.Children.InsertAtTop(v.Visual);
        }
        _name = new TextVisual(host, "", 13, FontWeight.Regular, _style.Text);
        _glass.Content.Children.InsertAtTop(_name.Visual);
        Layout();
        Show();
    }

    /// <summary>Simge boyutu: macOS'taki gibi büyük (96), çok uygulama varsa monitöre sığacak kadar küçülür.</summary>
    private static RECT Place(MonitorInfo m, int count, out float icon)
    {
        float s = m.Scale;
        float maxW = m.Bounds.Width / s * 0.9f;
        icon = 96;
        while (icon > 40 && 2 * Pad + count * (icon + 20) + (count - 1) * Gap > maxW) icon -= 4;
        float w = 2 * Pad + count * (icon + 20) + Math.Max(0, count - 1) * Gap;
        float h = Pad + icon + 20 + NameH + Pad / 2;
        int pw = (int)MathF.Ceiling((w + 2 * Margin) * s), ph = (int)MathF.Ceiling((h + 2 * Margin) * s);
        int left = m.Bounds.Left + (m.Bounds.Width - pw) / 2, top = m.Bounds.Top + (m.Bounds.Height - ph) / 2;
        return new RECT { left = left, top = top, right = left + pw, bottom = top + ph };
    }

    private float W => 2 * Pad + _groups.Count * _cell + Math.Max(0, _groups.Count - 1) * Gap;
    private float H => Pad + _cell + NameH + Pad / 2;

    public void Move(int delta)
    {
        if (_groups.Count == 0) return;
        _sel = ((_sel + delta) % _groups.Count + _groups.Count) % _groups.Count;
        Layout();
    }

    private void Layout()
    {
        float s = Scale;
        _glass.Scale = s;
        _glass.SizeDip = new Vector2(W, H);
        _glass.Visual.Offset = new Vector3(MathF.Round(Margin * s), MathF.Round(Margin * s), 0);
        for (int i = 0; i < _icons.Count; i++)
        {
            var v = _icons[i];
            v.Scale = s;
            float x = Pad + i * (_cell + Gap) + (_cell - v.SizeDip.X) / 2;
            float y = Pad + (_cell - v.SizeDip.Y) / 2;
            v.Visual.Offset = new Vector3(MathF.Round(x * s), MathF.Round(y * s), 0);
        }
        float hx = Pad + _sel * (_cell + Gap);
        _highlight.Set(new Vector2(hx, Pad) * s, new Vector2(_cell) * s, 20 * s, _style.Text with { A = 38 });
        _name.Scale = s;
        _name.Text = Selected is { } g ? AppName(g) : "";
        _name.MaxWidthDip = W - 2 * Pad;
        float nx = Math.Clamp(hx + _cell / 2 - _name.SizeDip.X / 2, Pad, W - Pad - _name.SizeDip.X);
        _name.Visual.Offset = new Vector3(MathF.Round(nx * s), MathF.Round((Pad + _cell + 5) * s), 0);
    }

    private static string AppName(WindowTracker.AppGroup g)
    {
        try
        {
            var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(g.ExePath);
            if (!string.IsNullOrWhiteSpace(info.FileDescription)) return info.FileDescription!;
        }
        catch (Exception) { }
        return Path.GetFileNameWithoutExtension(g.ExePath);
    }

    public override void Dispose()
    {
        foreach (var v in _icons) v.Dispose();
        _name.Dispose();
        _highlight.Dispose();
        _glass.Dispose();
        base.Dispose();
    }
}

/// <summary>Tek renkli yuvarlak dikdörtgen (seçim vurgusu).</summary>
internal sealed class ShapeVisualHolder : IDisposable
{
    private readonly Windows.UI.Composition.CompositionRoundedRectangleGeometry _geo;
    private readonly Windows.UI.Composition.CompositionColorBrush _brush;
    public Windows.UI.Composition.ShapeVisual Visual { get; }

    public ShapeVisualHolder(Windows.UI.Composition.Compositor c)
    {
        _geo = c.CreateRoundedRectangleGeometry();
        _brush = c.CreateColorBrush();
        var shape = c.CreateSpriteShape(_geo);
        shape.FillBrush = _brush;
        Visual = c.CreateShapeVisual();
        Visual.Shapes.Add(shape);
    }

    public void Set(Vector2 offsetPx, Vector2 sizePx, float radiusPx, Rgba color)
    {
        Visual.Offset = new Vector3(MathF.Round(offsetPx.X), MathF.Round(offsetPx.Y), 0);
        Visual.Size = sizePx;
        _geo.Size = sizePx;
        _geo.CornerRadius = new Vector2(radiusPx);
        _brush.Color = color.ToColor();
    }

    public void Dispose() => Visual.Dispose();
}
