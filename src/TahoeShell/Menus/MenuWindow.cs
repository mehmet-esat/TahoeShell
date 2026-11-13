using System.Numerics;
using TahoeShell.Core.Menus;
using TahoeShell.Core.Theming;
using TahoeShell.Glass;
using TahoeShell.Hosting;
using TahoeShell.Monitors;
using TahoeShell.Text;
using Windows.UI.Composition;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace TahoeShell.Menus;

/// <summary>
/// Cam açılır menü (onaylı taslaktaki sağ tık menüsüyle aynı görünüm). Odak alır ki klavyeyle gezilebilsin;
/// kapanınca odağı önceki pencereye geri verir. Aynı anda tek menü açıktır.
/// Kapanma: dışarı tıklama / odak kaybı, Esc, öğe seçimi, <see cref="CloseAll"/>.
/// </summary>
internal sealed class MenuWindow : SurfaceWindow
{
    private const float RowDip = 24, HeaderDip = 22, SeparatorDip = 9, PadDip = 5, TextPadDip = 12;
    private const float MinWidthDip = 180, ShortcutGapDip = 28, ShadowMarginDip = 40, SelRadiusDip = 6;
    private const float TextDip = 13, HeaderTextDip = 12;

    private static MenuWindow? _current;

    private sealed record Row(MenuItem Item, float TopDip, float HeightDip, TextVisual? Text, TextVisual? Shortcut);

    private readonly IReadOnlyList<MenuItem> _items;
    private readonly MenuNavigator _nav;
    private readonly GlassSurface _glass;
    private readonly List<Row> _rows = [];
    private readonly ShapeVisual _selection;
    private readonly CompositionRoundedRectangleGeometry _selectionGeometry;
    private readonly List<SpriteVisual> _separators = [];
    private readonly HWND _previousForeground;
    private readonly Action? _onClosed;
    private readonly Vector2 _glassSizeDip;
    private bool _closing;
    private readonly bool _above; // dock: menü çapanın üstünde açılır

    /// <summary>Sol/sağ ok: komşu menü başlığına geç (−1 / +1).</summary>
    public static event Action<int>? NavigateSibling;

    public static bool IsOpen => _current is not null;

    private MenuWindow(ShellHost host, IReadOnlyList<MenuItem> items, System.Drawing.Point anchorPx, MonitorInfo monitor,
        HWND previousForeground, Action? onClosed, bool above)
        : base(host, InitialBounds(anchorPx, monitor), activatable: true)
    {
        _above = above;
        _items = items;
        _nav = new MenuNavigator(items);
        _previousForeground = previousForeground;
        _onClosed = onClosed;
        var style = Themes.For(host.Theme);
        var c = host.Compositor;

        _glass = new GlassSurface(host, new GlassShape.RoundedRect(Radii.Menu));
        Root.Children.InsertAtTop(_glass.Visual);

        _selectionGeometry = c.CreateRoundedRectangleGeometry();
        var selShape = c.CreateSpriteShape(_selectionGeometry);
        selShape.FillBrush = c.CreateColorBrush(style.Accent.ToColor());
        _selection = c.CreateShapeVisual();
        _selection.Shapes.Add(selShape);
        _selection.IsVisible = false;
        _glass.Content.Children.InsertAtTop(_selection);

        // Satırlar
        float y = PadDip, maxText = 0, maxShortcut = 0;
        foreach (var item in items)
        {
            if (item.IsSeparator)
            {
                _rows.Add(new Row(item, y, SeparatorDip, null, null));
                var line = c.CreateSpriteVisual();
                line.Brush = c.CreateColorBrush(SeparatorColor(style).ToColor());
                _glass.Content.Children.InsertAtTop(line);
                _separators.Add(line);
                y += SeparatorDip;
                continue;
            }
            float h = item.IsHeader ? HeaderDip : RowDip;
            string label = item.IsChecked ? "✓  " + item.Text : item.Text;
            var text = new TextVisual(host, label, item.IsHeader ? HeaderTextDip : TextDip, FontWeight.Regular,
                item.IsSelectable ? style.Text : style.TextSecondary) { Scale = Scale };
            _glass.Content.Children.InsertAtTop(text.Visual);
            TextVisual? shortcut = null;
            if (item.Shortcut is { } sc)
            {
                shortcut = new TextVisual(host, sc, TextDip, FontWeight.Regular, style.TextSecondary) { Scale = Scale };
                _glass.Content.Children.InsertAtTop(shortcut.Visual);
                maxShortcut = MathF.Max(maxShortcut, shortcut.SizeDip.X);
            }
            maxText = MathF.Max(maxText, text.SizeDip.X);
            _rows.Add(new Row(item, y, h, text, shortcut));
            y += h;
        }
        float width = MathF.Max(MinWidthDip, 2 * PadDip + 2 * TextPadDip + maxText + (maxShortcut > 0 ? ShortcutGapDip + maxShortcut : 0));
        _glassSizeDip = new Vector2(width, y + PadDip);

        Layout(anchorPx, monitor);
        host.ThemeChanged += Recolor;
    }

    /// <summary>Menüyü açar (açık olan varsa önce kapatılır).</summary>
    public static void Show(ShellHost host, IReadOnlyList<MenuItem> items, System.Drawing.Point anchorPx, MonitorInfo monitor,
        HWND previousForeground, Action? onClosed = null, bool above = false)
    {
        // Menüden menüye geçerken odağı önceki pencereye geri verme: yeni menü odağı alamazdı
        // (ön plan kilidi) ve tuşlar yanlış pencereye giderdi.
        _current?.Close(restoreFocus: false);
        var menu = new MenuWindow(host, items, anchorPx, monitor, previousForeground, onClosed, above);
        _current = menu;
        menu.Fade(from: 0, to: 1, ms: 90); // kısa solma: "küt" açılmasın
        PInvoke.ShowWindow(menu.Handle, SHOW_WINDOW_CMD.SW_SHOW);
        // Odak alamayan menü takılı kalır (dışarı tıklama ve Esc ulaşmaz): hemen kapat.
        if (!Foreground.TryActivate(menu.Handle))
        {
            host.LogError(new InvalidOperationException("Menü odağı alamadı (ön plan kilidi); kapatıldı."));
            menu.Close(restoreFocus: false);
        }
    }

    /// <summary>Açık menüyü kapatır; odak önceki pencereye döner.</summary>
    public static void CloseAll() => _current?.Close(restoreFocus: true);

    private static RECT InitialBounds(System.Drawing.Point anchor, MonitorInfo m) =>
        new() { left = anchor.X, top = anchor.Y, right = anchor.X + 10, bottom = anchor.Y + 10 };

    private void Layout(System.Drawing.Point anchorPx, MonitorInfo monitor)
    {
        float s = Scale;
        int margin = (int)(ShadowMarginDip * s);
        int gw = (int)MathF.Ceiling(_glassSizeDip.X * s), gh = (int)MathF.Ceiling(_glassSizeDip.Y * s);
        // Camın sol üstü çapada; ekrandan taşmasın.
        int gx = Math.Min(anchorPx.X, monitor.Bounds.Right - gw - (int)(4 * s));
        gx = Math.Max(gx, monitor.Bounds.Left + (int)(4 * s));
        int gy = _above ? anchorPx.Y - gh - (int)(4 * s) : anchorPx.Y + (int)(4 * s);
        // Pencere menü çubuğunun üstüne taşmasın (komşu başlıklar fareyi görmeye devam etsin);
        // gölge aşağı doğru düştüğü için üstte küçük pay yeterli.
        int top = _above ? gy - margin : Math.Max(gy - margin, anchorPx.Y);
        int bottom = _above ? Math.Min(gy + gh + margin, anchorPx.Y) : gy + gh + margin;
        SetBounds(new RECT { left = gx - margin, top = top, right = gx + gw + margin, bottom = bottom });

        _glass.SizeDip = _glassSizeDip;
        _glass.Scale = s;
        _glassOffsetPx = new Vector2(margin, gy - top);
        _glass.Visual.Offset = new Vector3(_glassOffsetPx, 0);

        int sepIndex = 0;
        foreach (var row in _rows)
        {
            if (row.Item.IsSeparator)
            {
                var line = _separators[sepIndex++];
                line.Size = new Vector2((_glassSizeDip.X - 2 * TextPadDip) * s, MathF.Max(1, s));
                line.Offset = new Vector3(MathF.Round(TextPadDip * s), MathF.Round((row.TopDip + SeparatorDip / 2) * s), 0);
                continue;
            }
            var t = row.Text!;
            t.Visual.Offset = new Vector3(MathF.Round((PadDip + TextPadDip) * s),
                MathF.Round((row.TopDip + (row.HeightDip - t.SizeDip.Y) / 2) * s), 0);
            if (row.Shortcut is { } sc)
                sc.Visual.Offset = new Vector3(MathF.Round((_glassSizeDip.X - PadDip - TextPadDip - sc.SizeDip.X) * s),
                    MathF.Round((row.TopDip + (row.HeightDip - sc.SizeDip.Y) / 2) * s), 0);
        }
        UpdateSelection();
    }

    private static Rgba SeparatorColor(GlassStyle style) =>
        style.Text.R > 128 ? new Rgba(255, 255, 255, 36) : new Rgba(0, 0, 0, 31);

    private void Recolor()
    {
        var style = Themes.For(Host.Theme);
        foreach (var r in _rows)
        {
            if (r.Text is { } t) t.Color = r.Item.IsSelectable ? style.Text : style.TextSecondary;
            if (r.Shortcut is { } sc) sc.Color = style.TextSecondary;
        }
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        var style = Themes.For(Host.Theme);
        for (int i = 0; i < _rows.Count; i++)
        {
            var r = _rows[i];
            if (r.Text is null) continue;
            bool sel = i == _nav.Selected;
            r.Text.Color = sel ? new Rgba(255, 255, 255, 255) : r.Item.IsSelectable ? style.Text : style.TextSecondary;
            if (r.Shortcut is { } sc) sc.Color = sel ? new Rgba(255, 255, 255, 220) : style.TextSecondary;
        }
        if (_nav.Selected < 0)
        {
            _selection.IsVisible = false;
            return;
        }
        float s = Scale;
        var row = _rows[_nav.Selected];
        var size = new Vector2((_glassSizeDip.X - 2 * PadDip) * s, row.HeightDip * s);
        _selection.Size = size;
        _selection.Offset = new Vector3(MathF.Round(PadDip * s), MathF.Round(row.TopDip * s), 0);
        _selectionGeometry.Size = size;
        _selectionGeometry.CornerRadius = new Vector2(SelRadiusDip * s);
        _selection.IsVisible = true;
    }

    private Vector2 _glassOffsetPx;

    private int RowAt(LPARAM l)
    {
        float s = Scale;
        float x = ((short)(l.Value & 0xFFFF) - _glassOffsetPx.X) / s;
        float y = ((short)((l.Value >> 16) & 0xFFFF) - _glassOffsetPx.Y) / s;
        if (x < 0 || x >= _glassSizeDip.X || y < 0 || y >= _glassSizeDip.Y) return -2; // camın dışı
        for (int i = 0; i < _rows.Count; i++)
            if (y >= _rows[i].TopDip && y < _rows[i].TopDip + _rows[i].HeightDip) return i;
        return -1;
    }

    private void Activate()
    {
        if (_nav.Selected < 0 || !_items[_nav.Selected].IsSelectable) return;
        var item = _items[_nav.Selected];
        Close(restoreFocus: true);       // önce odağı önceki pencereye ver ki komut ona gitsin
        // Hiçbir menü komutunun hatası kabuğu kapatmamalı (kilitli kayıt, başarısız Uyku…): günlüğe yaz.
        try { item.Invoke?.Invoke(); }
        catch (Exception e) { Host.LogError(e); }
    }

    private void Close(bool restoreFocus)
    {
        if (_closing) return;
        _closing = true;
        if (_current == this) _current = null;
        if (restoreFocus && !_previousForeground.IsNull) PInvoke.SetForegroundWindow(_previousForeground);
        _onClosed?.Invoke();
        // macOS: menü kapanırken solar (150 ms); bu sürede girdi almaz, sonra bırakılır.
        PInvoke.EnableWindow(Handle, false);
        Fade(from: null, to: 0, ms: 150);
        var timer = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(160);
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            try { Dispose(); }
            catch (Exception e) { Host.LogError(e); }
        };
        timer.Start();
    }

    private void Fade(float? from, float to, int ms)
    {
        var c = Host.Compositor;
        var a = c.CreateScalarKeyFrameAnimation();
        if (from is { } f) a.InsertKeyFrame(0, f);
        a.InsertKeyFrame(1, to, c.CreateCubicBezierEasingFunction(new Vector2(0.3f, 0f), new Vector2(0.3f, 1f)));
        a.Duration = TimeSpan.FromMilliseconds(ms);
        Root.StartAnimation("Opacity", a);
    }

    protected override nint WndProc(uint msg, WPARAM w, LPARAM l, out bool handled)
    {
        handled = true;
        switch (msg)
        {
            case PInvoke.WM_ACTIVATE when (w.Value & 0xFFFF) == 0: // WA_INACTIVE: başka yere tıklandı / Alt+Tab
                Close(restoreFocus: false);
                return 0;

            case PInvoke.WM_MOUSEMOVE:
                int hover = RowAt(l);
                if (hover >= 0)
                {
                    _nav.HoverAt(hover);
                    UpdateSelection();
                }
                return 0;

            // Dışarı tıklama basmada algılanır: menüyü açan tıklamanın bırakma anı gölge payına
            // (menü çubuğunun üstüne) düşebilir ve menüyü hemen kapatmamalı.
            case PInvoke.WM_LBUTTONDOWN:
                if (RowAt(l) == -2) Close(restoreFocus: true);
                return 0;

            // Seçim bırakmada: macOS'taki gibi başlıkta basılı tutup satıra kaydırıp bırakmak da çalışır.
            case PInvoke.WM_LBUTTONUP:
                int row = RowAt(l);
                if (row >= 0)
                {
                    _nav.HoverAt(row);
                    Activate();
                }
                return 0;

            // Enter/Boşluk bırakmada: basmada çalışsaydı basılı tuşun tekrarları hedef uygulamaya
            // (ör. Not Defteri'ne yeni satır) giderdi.
            case PInvoke.WM_KEYUP when (VIRTUAL_KEY)(ushort)w.Value is VIRTUAL_KEY.VK_RETURN or VIRTUAL_KEY.VK_SPACE:
                Activate();
                return 0;

            case PInvoke.WM_KEYDOWN:
                switch ((VIRTUAL_KEY)(ushort)w.Value)
                {
                    case VIRTUAL_KEY.VK_DOWN: _nav.Down(); UpdateSelection(); break;
                    case VIRTUAL_KEY.VK_UP: _nav.Up(); UpdateSelection(); break;
                    case VIRTUAL_KEY.VK_HOME: _nav.Home(); UpdateSelection(); break;
                    case VIRTUAL_KEY.VK_END: _nav.End(); UpdateSelection(); break;
                    case VIRTUAL_KEY.VK_ESCAPE: Close(restoreFocus: true); break;
                    case VIRTUAL_KEY.VK_LEFT: NavigateSibling?.Invoke(-1); break;
                    case VIRTUAL_KEY.VK_RIGHT: NavigateSibling?.Invoke(+1); break;
                }
                return 0;
        }
        handled = false;
        return 0;
    }

    public override void Dispose()
    {
        Host.ThemeChanged -= Recolor;
        foreach (var r in _rows)
        {
            r.Text?.Dispose();
            r.Shortcut?.Dispose();
        }
        _glass.Dispose();
        base.Dispose();
    }
}
