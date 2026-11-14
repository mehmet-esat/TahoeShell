using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using TahoeShell.Core.Dock;
using TahoeShell.Core.Menus;
using TahoeShell.Core.Spotlight;
using TahoeShell.Core.Theming;
using TahoeShell.Dock;
using TahoeShell.Glass;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Menus;
using TahoeShell.Monitors;
using TahoeShell.Text;
using Windows.UI.Composition;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace TahoeShell.Spotlight;

internal enum SpotlightMode { All, Apps, Files }

/// <summary>
/// Spotlight (macOS Tahoe tanıtım videosundan): boşken ekranın üst kısmında cam bir arama kapsülü ve yanında
/// yuvarlak kip düğmeleri (Uygulamalar, Dosyalar). Yazınca ya da bir kip seçilince tek cam panele dönüşür:
/// üstte arama satırı, altında bölümlü sonuçlar; Uygulamalar kipinde 5 sütunlu ikon ızgarası.
/// Klavye: yaz, ↑↓ (ızgarada ←→ de), Enter aç, Ctrl+Enter dosyayı klasöründe göster, Ctrl+Shift+Enter (ya da
/// Ctrl+Shift+tık) uygulamayı yönetici olarak çalıştır, sağ tık uygulama menüsü, Tab kip değiştir,
/// Esc önce metni, sonra kipi temizler, sonra kapatır. Dışarı tıklama ya da odak kaybı kapatır.
/// </summary>
internal sealed partial class SpotlightWindow : SurfaceWindow
{
    // ---- Ölçüler (DIP; videodaki oranlar: kapsül ≈ 6,6:1, daireler kapsül yüksekliğinde) ----
    private const float FieldH = 48, FieldW = 400, CircleGap = 10, PanelW = 600, PanelRadius = 26, Margin = 40;
    private const float RowH = 46, HeaderH = 28, PadX = 10, ResultsMaxH = 430, BottomPad = 8;
    private const float CellW = (PanelW - 2 * 16) / 5f, CellH = 108, CellIcon = 58;
    private const float QueryText = 21, TitleText = 14, SubText = 11.5f, HeaderText = 12, CellText = 12;

    private static readonly SpotlightMode[] ModeButtons = [SpotlightMode.Apps, SpotlightMode.Files];

    private enum ItemKind { Header, Row, Cell }

    private sealed class Item
    {
        public ItemKind Kind;
        public Vector2 Pos, Size; // DIP, sonuç içeriğine göre
        public string Title = "";
        public string? Sub;
        public Func<IconVisual?>? MakeIcon;
        public Action<bool>? Run; // bool: Ctrl (klasörde göster)
        public AppEntry? App; // uygulama öğesi: sağ tık menüsü ve Ctrl+Shift ile yönetici olarak çalıştırma
        public ContainerVisual? Visual;
        public ShapeVisual? Highlight;
        public TextVisual? T1, T2;
        public IconVisual? Icon;
    }

    private readonly AppCatalog _apps;
    private readonly FileIndex _files;
    private readonly DockIcons _icons;
    private readonly HWND _previousForeground;
    private readonly MonitorInfo _monitor;
    private readonly GlassStyle _style;

    private readonly ContainerVisual _collapsed;
    private readonly GlassSurface _fieldGlass;
    private readonly List<(SpotlightMode Mode, GlassSurface Glass, IconVisual Icon)> _modeButtons = [];
    private readonly GlassSurface _panel;
    private readonly ContainerVisual _field, _fieldClip, _resultsClip, _results;
    private IconVisual _fieldIcon;
    private readonly TextVisual _query, _placeholder;
    private readonly SpriteVisual _caret, _separator, _selection;
    private readonly Windows.System.DispatcherQueueTimer _blink;

    private readonly List<Item> _items = [];
    private readonly List<int> _selectable = [];
    private int _sel = -1;
    private float _scroll, _contentH;
    private readonly TahoeShell.Core.Spotlight.QueryEditor _editor = new();
    private string _text => _editor.Text;
    private SpotlightMode _mode;
    private bool _expanded, _closing, _shown;
    private int _hoverButton = -1;

    public event Action? Closed;
    public bool IsClosed => _closing;

    public SpotlightWindow(ShellHost host, MonitorInfo monitor, AppCatalog apps, FileIndex files, DockIcons icons,
        SpotlightMode mode, HWND previousForeground)
        : base(host, Place(monitor), activatable: true)
    {
        _apps = apps;
        _files = files;
        _icons = icons;
        _mode = mode;
        _previousForeground = previousForeground;
        _monitor = monitor;
        _style = Themes.For(host.Theme);
        var c = host.Compositor;

        // Kapalı hâl: kapsül + kip daireleri
        _collapsed = c.CreateContainerVisual();
        Root.Children.InsertAtTop(_collapsed);
        _fieldGlass = new GlassSurface(host, new GlassShape.Pill());
        _collapsed.Children.InsertAtTop(_fieldGlass.Visual);
        foreach (var m in ModeButtons)
        {
            var g = new GlassSurface(host, new GlassShape.Circle());
            var icon = new IconVisual(host, GlyphFor(m), _style.Text, new Vector2(20));
            g.Content.Children.InsertAtTop(icon.Visual);
            _collapsed.Children.InsertAtTop(g.Visual);
            _modeButtons.Add((m, g, icon));
        }

        // Açık hâl: tek panel
        _panel = new GlassSurface(host, new GlassShape.RoundedRect(PanelRadius));
        Root.Children.InsertAtTop(_panel.Visual);

        // Arama satırı (iki hâl arasında taşınır)
        _field = c.CreateContainerVisual();
        _fieldIcon = new IconVisual(host, GlyphFor(_mode), _style.TextSecondary, new Vector2(20));
        _field.Children.InsertAtTop(_fieldIcon.Visual);
        _fieldClip = c.CreateContainerVisual();
        _fieldClip.Clip = c.CreateInsetClip();
        _field.Children.InsertAtTop(_fieldClip);
        _placeholder = new TextVisual(host, Placeholder(_mode), QueryText, FontWeight.Regular, Faded(_style.Text, 90));
        _query = new TextVisual(host, "", QueryText, FontWeight.Regular, _style.Text) { MeasureCarets = true };
        _selection = c.CreateSpriteVisual();
        _selection.Brush = c.CreateColorBrush(Faded(_style.Accent, 90).ToColor());
        _fieldClip.Children.InsertAtTop(_selection);
        _fieldClip.Children.InsertAtTop(_placeholder.Visual);
        _fieldClip.Children.InsertAtTop(_query.Visual);
        _caret = c.CreateSpriteVisual();
        _caret.Brush = c.CreateColorBrush(_style.Accent.ToColor());
        _fieldClip.Children.InsertAtTop(_caret);

        _separator = c.CreateSpriteVisual();
        _separator.Brush = c.CreateColorBrush(Faded(_style.Text, 28).ToColor());
        _panel.Content.Children.InsertAtTop(_separator);
        _resultsClip = c.CreateContainerVisual();
        _resultsClip.Clip = c.CreateInsetClip();
        _results = c.CreateContainerVisual();
        _resultsClip.Children.InsertAtTop(_results);
        _panel.Content.Children.InsertAtTop(_resultsClip);

        _blink = Windows.System.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _blink.Interval = TimeSpan.FromMilliseconds(530);
        _blink.Tick += (_, _) => _caret.IsVisible = !_caret.IsVisible;
        _blink.Start();

        _apps.Changed += OnSourcesChanged;
        _files.Changed += OnSourcesChanged;
        _apps.Refresh();
        _files.Refresh();

        Rebuild();
        AnimateIn();
        PInvoke.ShowWindow(Handle, SHOW_WINDOW_CMD.SW_SHOW);
        _shown = true;
        if (!Foreground.TryActivate(Handle))
        {
            host.LogError(new InvalidOperationException("Spotlight odağı alamadı; kapatıldı."));
            Close(restoreFocus: false);
        }
    }

    private static RECT Place(MonitorInfo m)
    {
        float s = m.Scale;
        int w = (int)MathF.Ceiling((PanelW + 2 * Margin) * s);
        int h = (int)MathF.Ceiling((FieldH + 6 + ResultsMaxH + BottomPad + 2 * Margin) * s);
        int left = m.Bounds.Left + (m.Bounds.Width - w) / 2;
        int top = m.Bounds.Top + (int)(m.Bounds.Height * 0.18f) - (int)(Margin * s);
        return new RECT { left = left, top = top, right = left + w, bottom = top + h };
    }

    private static Glyphs.Glyph GlyphFor(SpotlightMode m) => m switch
    {
        SpotlightMode.Apps => Glyphs.Apps,
        SpotlightMode.Files => Glyphs.Folder,
        _ => Glyphs.Search,
    };

    private static string Placeholder(SpotlightMode m) => m switch
    {
        SpotlightMode.Apps => "Uygulamalar",
        SpotlightMode.Files => "Dosyalar",
        _ => "Spotlight'ta Ara",
    };

    private static Rgba Faded(Rgba c, byte a) => c with { A = a };

    private void OnSourcesChanged()
    {
        if (!_closing) Rebuild();
    }

    // ---- Sonuçlar ----

    private void Rebuild()
    {
        bool wasExpanded = _expanded;
        foreach (var it in _items) DisposeVisual(it);
        _items.Clear();
        _selectable.Clear();
        _scroll = 0;
        string q = _text.Trim();
        _expanded = q.Length > 0 || _mode != SpotlightMode.All;
        if (_expanded)
        {
            if (_mode == SpotlightMode.Apps) BuildAppsGrid(q);
            else if (_mode == SpotlightMode.Files) BuildFiles(q);
            else BuildAll(q);
        }
        for (int i = 0; i < _items.Count; i++)
            if (_items[i].Kind != ItemKind.Header) _selectable.Add(i);
        _sel = _selectable.Count > 0 ? 0 : -1;
        _contentH = _items.Count == 0 ? 0 : _items.Max(i => i.Pos.Y + i.Size.Y) + 4;
        Layout();
        if (_shown && !wasExpanded && _expanded) AnimateExpand();
        else if (_shown && wasExpanded && !_expanded) AnimateCollapse();
    }

    private float _y;

    private void Header(string title)
    {
        _items.Add(new Item { Kind = ItemKind.Header, Title = title, Pos = new(0, _y), Size = new(PanelW, HeaderH) });
        _y += HeaderH;
    }

    private void Row(string title, string? sub, Func<IconVisual?> icon, Action<bool> run)
    {
        _items.Add(new Item { Kind = ItemKind.Row, Title = title, Sub = sub, MakeIcon = icon, Run = run, Pos = new(0, _y), Size = new(PanelW, RowH) });
        _y += RowH;
    }

    private void BuildAll(string q)
    {
        _y = 4;
        if (Calculator.TryEvaluate(q, out double value))
        {
            string text = Calculator.Format(value);
            Header("Hesap Makinesi");
            Row(text, q + " = " + text + "  ·  Enter: kopyala",
                () => new IconVisual(Host, Glyphs.Calculator, _style.Text, new Vector2(26)),
                _ => { CopyText(text); Close(restoreFocus: true); });
        }

        var apps = _apps.Apps
            .Select(a => (App: a, Raw: SearchRules.Score(q, a.Name), Score: SearchRules.Rank(SearchRules.Score(q, a.Name), _apps.LaunchCount(a))))
            .Where(x => x.Raw > 0).OrderByDescending(x => x.Score).ToList();
        var settings = SettingsCatalog.All
            .Select(p => (Page: p, Score: SearchRules.Score(q, p.Title, p.Keywords)))
            .Where(x => x.Score > 0).OrderByDescending(x => x.Score).ToList();
        var files = _files.Search(q, 5);

        // Zayıf (yalnızca harf sırası tutan) eşleşmeler, daha iyi bir sonuç varsa gösterilmez.
        bool anyStrong = apps.Any(a => a.Raw >= SearchRules.Contains) || settings.Any(x => x.Score >= SearchRules.Contains) || files.Count > 0;
        int min = anyStrong ? SearchRules.Contains : 1;
        var appRows = apps.Where(a => a.Raw >= min).Take(6).ToList();
        var settingRows = settings.Where(x => x.Score >= min).Take(3).ToList();

        // Bölümler en iyi eşleşmesine göre sıralanır (macOS'ta en iyi sonuç en üstte).
        var sections = new List<(int Best, Action Build)>();
        if (appRows.Count > 0)
            // Aynı eşleşme türünde (ör. ikisi de baştan eşleşiyor) uygulamalar ayarlardan önce: "görev" → Görev Yöneticisi.
            sections.Add((appRows.Max(a => a.Raw) / 100 * 100 + 50, () => { Header("Uygulamalar"); foreach (var a in appRows) AppRow(a.App); }));
        if (settingRows.Count > 0)
            sections.Add((settingRows[0].Score / 100 * 100, () =>
            {
                Header("Sistem Ayarları");
                foreach (var (page, _) in settingRows)
                    Row(page.Title, "Ayarlar", SettingsIcon, _ => { Open(page.Uri); Close(restoreFocus: false); });
            }));
        if (files.Count > 0)
            sections.Add((SearchRules.Score(q, files[0].Name) - 1, () => { Header("Dosyalar"); foreach (var f in files) FileRow(f); }));
        foreach (var (_, build) in sections.OrderByDescending(x => x.Best)) build();

        if (q.Length > 0)
        {
            Header("Web");
            Row($"“{q}” için web'de ara", "Varsayılan tarayıcıda",
                () => new IconVisual(Host, Glyphs.Globe, _style.Accent, new Vector2(26)),
                _ => { Open("https://www.google.com/search?q=" + Uri.EscapeDataString(q)); Close(restoreFocus: false); });
        }
    }

    private void BuildFiles(string q)
    {
        _y = 4;
        var files = q.Length == 0 ? _files.Recent(12) : _files.Search(q, 30);
        Header(q.Length == 0 ? "Son Değiştirilenler" : "Dosyalar");
        foreach (var f in files) FileRow(f);
    }

    private void BuildAppsGrid(string q)
    {
        _y = 4;
        IEnumerable<AppEntry> list = _apps.Apps;
        if (q.Length > 0)
        {
            list = list.Select(a => (App: a, Score: SearchRules.Rank(SearchRules.Score(q, a.Name), _apps.LaunchCount(a))))
                .Where(x => x.Score > 0).OrderByDescending(x => x.Score).Select(x => x.App).ToList();
            Grid(list.ToList());
            return;
        }
        var suggestions = _apps.Apps.Where(a => _apps.LaunchCount(a) > 0)
            .OrderByDescending(a => _apps.LaunchCount(a)).Take(5).ToList();
        // Sistem araçları ızgarada yok (aramada var); daha önce açılanlar her zaman görünür.
        var visible = _apps.Apps.Where(a => !a.Noise || _apps.LaunchCount(a) > 0).ToList();
        if (suggestions.Count > 0)
        {
            Header("Öneriler");
            Grid(suggestions);
        }
        Header("Tüm Uygulamalar");
        Grid(visible);
    }

    private void Grid(IReadOnlyList<AppEntry> apps)
    {
        for (int i = 0; i < apps.Count; i++)
        {
            var app = apps[i];
            int col = i % 5;
            if (col == 0 && i > 0) _y += CellH;
            _items.Add(new Item
            {
                Kind = ItemKind.Cell, Title = app.Name, Pos = new(16 + col * CellW, _y), Size = new(CellW, CellH),
                MakeIcon = () => AppIcon(app, CellIcon), Run = _ => { _apps.Launch(app); Close(restoreFocus: false); }, App = app,
            });
        }
        if (apps.Count > 0) _y += CellH;
    }

    private void AppRow(AppEntry app)
    {
        Row(app.Name, "Uygulama", () => AppIcon(app, 30), _ => { _apps.Launch(app); Close(restoreFocus: false); });
        _items[^1].App = app;
    }

    private void RunAsAdmin(AppEntry app)
    {
        Close(restoreFocus: false);
        _apps.Launch(app, asAdmin: true);
    }

    private bool _menuOpen;

    /// <summary>
    /// Uygulama öğesinin sağ tık menüsü. Menü odağı alırken Spotlight açık kalır; Esc ile menü kapanınca odak
    /// Spotlight'a döner, başka bir pencereye tıklanınca ikisi birlikte kapanır.
    /// </summary>
    private void ShowAppMenu(AppEntry app)
    {
        var items = new List<MenuItem> { new("Aç", () => { Close(restoreFocus: false); _apps.Launch(app); }) };
        if (AppCatalog.CanRunAsAdmin(app))
            items.Add(new MenuItem("Yönetici Olarak Çalıştır", () => RunAsAdmin(app), Shortcut: "Ctrl+Shift+↵"));
        if ((app.ExePath ?? app.LnkPath) is { } path)
        {
            items.Add(MenuItem.Separator);
            items.Add(new MenuItem("Dosya Konumunda Göster", () => { Close(restoreFocus: false); Open("explorer.exe", $"/select,\"{path}\""); }));
        }
        PInvoke.GetCursorPos(out var pt);
        _menuOpen = true;
        MenuWindow.Show(Host, items, new System.Drawing.Point(pt.X, pt.Y), _monitor, Handle, onClosed: () =>
        {
            _menuOpen = false;
            // Odak yerleştikten sonra bak: Spotlight'a dönmediyse (dışarı tıklandı) Spotlight da kapanır.
            Host.Post(() => { if (!_closing && PInvoke.GetForegroundWindow() != Handle) Close(restoreFocus: false); });
        });
    }

    private void FileRow(FileHit f)
    {
        string folder = Path.GetDirectoryName(f.Path) ?? "";
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (folder.StartsWith(home, StringComparison.OrdinalIgnoreCase)) folder = "~" + folder[home.Length..];
        string sub = (f.IsFolder ? "Klasör" : f.Modified.ToString("d MMM yyyy HH:mm", System.Globalization.CultureInfo.GetCultureInfo("tr-TR"))) + "  ·  " + folder;
        Row(f.Name, sub, () => Icon(_apps.Jumbo(f.Path), 30), ctrl =>
        {
            if (ctrl) Open("explorer.exe", $"/select,\"{f.Path}\"");
            else Open(f.Path);
            Close(restoreFocus: false);
        });
    }

    private IconVisual? AppIcon(AppEntry app, float size)
    {
        var (file, hicon, bytes) = _apps.IconFor(app);
        if (file != null) return new IconVisual(Host, file, new Vector2(size));
        if (bytes != null) return new IconVisual(Host, bytes, new Vector2(size));
        return Icon(hicon, size);
    }

    private IconVisual? Icon(nint hicon, float size) => hicon != 0 ? new IconVisual(Host, hicon, new Vector2(size)) : null;

    private IconVisual? SettingsIcon()
    {
        var src = _icons.Resolve("ms-settings:", null);
        if (src.File != null) return new IconVisual(Host, src.File, new Vector2(30));
        return Icon(src.HIcon, 30);
    }

    // ---- Yerleşim ve çizim ----

    private float PanelHeight => FieldH + 6 + Math.Min(_contentH, ResultsMaxH) + (_contentH > 0 ? BottomPad : 0);

    private float CollapsedWidth => FieldW + ModeButtons.Length * (CircleGap + FieldH);

    private void Layout()
    {
        if (_closing) return;
        float s = Scale, m = Margin;
        _collapsed.IsVisible = !_expanded;
        _panel.Visual.IsVisible = _expanded;

        // Arama satırını doğru kaba taşı
        var parent = _expanded ? _panel.Content : _fieldGlass.Content;
        if (_field.Parent != parent)
        {
            _field.Parent?.Children.Remove(_field);
            parent.Children.InsertAtTop(_field);
        }

        if (_expanded)
        {
            _panel.Scale = s;
            _panel.SizeDip = new Vector2(PanelW, PanelHeight);
            _panel.Visual.Offset = new Vector3(MathF.Round(m * s), MathF.Round(m * s), 0);
            LayoutField(PanelW, FieldH + 6, 20);
            _separator.IsVisible = _contentH > 0;
            _separator.Size = new Vector2(MathF.Round((PanelW - 32) * s), MathF.Max(1, MathF.Round(s * 0.8f)));
            _separator.Offset = new Vector3(MathF.Round(16 * s), MathF.Round((FieldH + 6) * s), 0);
            _resultsClip.Offset = new Vector3(0, MathF.Round((FieldH + 6) * s), 0);
            _resultsClip.Size = new Vector2(MathF.Round(PanelW * s), MathF.Round(Math.Min(_contentH, ResultsMaxH) * s));
        }
        else
        {
            float x0 = (PanelW - CollapsedWidth) / 2;
            _fieldGlass.Scale = s;
            _fieldGlass.SizeDip = new Vector2(FieldW, FieldH);
            _fieldGlass.Visual.Offset = new Vector3(MathF.Round((m + x0) * s), MathF.Round(m * s), 0);
            LayoutField(FieldW, FieldH, 16);
            for (int i = 0; i < _modeButtons.Count; i++)
            {
                var (_, g, icon) = _modeButtons[i];
                g.Scale = s;
                g.SizeDip = new Vector2(FieldH);
                float bx = x0 + FieldW + CircleGap + i * (FieldH + CircleGap);
                g.Visual.Offset = new Vector3(MathF.Round((m + bx) * s), MathF.Round(m * s), 0);
                icon.Scale = s;
                icon.Visual.Offset = new Vector3(MathF.Round((FieldH - 20) / 2 * s), MathF.Round((FieldH - 20) / 2 * s), 0);
                icon.Color = i == _hoverButton ? _style.Accent : _style.Text;
            }
        }
        LayoutResults();
    }

    private float _fieldShift, _textLeftInField;

    /// <summary>Arama kutusuna tıklandıysa imleci tıklanan harf aralığına koyar (Shift ile seçer).</summary>
    private bool ClickInField(Vector2 p)
    {
        float originX = _expanded ? 0 : (PanelW - CollapsedWidth) / 2;
        float fieldH = _expanded ? FieldH + 6 : FieldH;
        float x = p.X - originX - _textLeftInField + _fieldShift;
        if (p.Y < 0 || p.Y >= fieldH || x < -4) return false;
        var xs = _query.CaretXs;
        int best = 0;
        for (int i = 1; i < xs.Length && i <= _text.Length; i++)
            if (MathF.Abs(xs[i] - x) < MathF.Abs(xs[best] - x)) best = i;
        _editor.MoveTo(_text.Length == 0 ? 0 : best, Shift);
        Edited();
        return true;
    }

    private void LayoutField(float width, float height, float iconX)
    {
        float s = Scale;
        _fieldIcon.Scale = s;
        _fieldIcon.Visual.Offset = new Vector3(MathF.Round(iconX * s), MathF.Round((height - 20) / 2 * s), 0);
        float textX = iconX + 20 + 10, textW = width - textX - 18;
        _textLeftInField = textX;
        _fieldClip.Offset = new Vector3(MathF.Round(textX * s), 0, 0);
        _fieldClip.Size = new Vector2(MathF.Round(textW * s), MathF.Round(height * s));
        _query.Scale = s;
        _placeholder.Scale = s;
        _query.Text = _text;
        _placeholder.Visual.IsVisible = _text.Length == 0;
        float ty = (height - _placeholder.SizeDip.Y) / 2;
        var xs = _query.CaretXs;
        float X(int i) => _text.Length == 0 || i >= xs.Length ? 1 : xs[i];
        float cx = X(_editor.Caret);
        // Kaydırma: imleç görünür kalsın; metin kısalınca boşluk kalmasın.
        _fieldShift = Math.Clamp(_fieldShift, MathF.Max(0, cx + 4 - textW), cx);
        _fieldShift = MathF.Max(0, MathF.Min(_fieldShift, X(_text.Length) + 4 - textW));
        float shift = _fieldShift;
        _query.Visual.Offset = new Vector3(MathF.Round(-shift * s), MathF.Round(ty * s), 0);
        _placeholder.Visual.Offset = new Vector3(0, MathF.Round(ty * s), 0);
        _caret.Size = new Vector2(MathF.Max(2, MathF.Round(2 * s)), MathF.Round(24 * s));
        _caret.Offset = new Vector3(MathF.Round((cx - shift) * s), MathF.Round((height - 24) / 2 * s), 0);
        _selection.IsVisible = _editor.HasSelection;
        if (_editor.HasSelection)
        {
            float a = X(_editor.SelStart), b = X(_editor.SelEnd);
            _selection.Offset = new Vector3(MathF.Round((a - shift) * s), MathF.Round((height - 24) / 2 * s), 0);
            _selection.Size = new Vector2(MathF.Round((b - a) * s), MathF.Round(24 * s));
        }
    }

    private void LayoutResults()
    {
        float s = Scale;
        _results.Offset = new Vector3(0, MathF.Round(-_scroll * s), 0);
        float viewTop = _scroll - ResultsMaxH, viewBottom = _scroll + 2 * ResultsMaxH;
        for (int i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            bool near = it.Pos.Y + it.Size.Y >= viewTop && it.Pos.Y <= viewBottom;
            if (!near) { DisposeVisual(it); continue; }
            if (it.Visual is null) CreateVisual(it);
            it.Visual!.Offset = new Vector3(MathF.Round(it.Pos.X * s), MathF.Round(it.Pos.Y * s), 0);
        }
        UpdateSelectionVisuals();
    }

    private void CreateVisual(Item it)
    {
        var c = Host.Compositor;
        float s = Scale;
        it.Visual = c.CreateContainerVisual();
        _results.Children.InsertAtTop(it.Visual);
        switch (it.Kind)
        {
            case ItemKind.Header:
                it.T1 = new TextVisual(Host, it.Title, HeaderText, FontWeight.Semibold, _style.TextSecondary) { Scale = s };
                it.T1.Visual.Offset = new Vector3(MathF.Round(18 * s), MathF.Round((HeaderH - it.T1.SizeDip.Y - 2) * s), 0);
                it.Visual.Children.InsertAtTop(it.T1.Visual);
                break;

            case ItemKind.Row:
            {
                it.Highlight = RoundedRect(new Vector2(PanelW - 2 * PadX, RowH - 4), 10);
                it.Highlight.Offset = new Vector3(MathF.Round(PadX * s), MathF.Round(2 * s), 0);
                it.Visual.Children.InsertAtTop(it.Highlight);
                it.Icon = SafeIcon(it);
                if (it.Icon != null)
                {
                    it.Icon.Scale = s;
                    it.Icon.Visual.Offset = new Vector3(MathF.Round(20 * s), MathF.Round((RowH - it.Icon.SizeDip.Y) / 2 * s), 0);
                    it.Visual.Children.InsertAtTop(it.Icon.Visual);
                }
                float tx = 62, tw = PanelW - tx - 24;
                it.T1 = new TextVisual(Host, it.Title, TitleText, FontWeight.Regular, _style.Text) { Scale = s, MaxWidthDip = tw };
                it.Visual.Children.InsertAtTop(it.T1.Visual);
                if (it.Sub != null)
                {
                    it.T2 = new TextVisual(Host, it.Sub, SubText, FontWeight.Regular, _style.TextSecondary) { Scale = s, MaxWidthDip = tw };
                    it.Visual.Children.InsertAtTop(it.T2.Visual);
                    float total = it.T1.SizeDip.Y + it.T2.SizeDip.Y;
                    float y0 = (RowH - total) / 2;
                    it.T1.Visual.Offset = new Vector3(MathF.Round(tx * s), MathF.Round(y0 * s), 0);
                    it.T2.Visual.Offset = new Vector3(MathF.Round(tx * s), MathF.Round((y0 + it.T1.SizeDip.Y) * s), 0);
                }
                else it.T1.Visual.Offset = new Vector3(MathF.Round(tx * s), MathF.Round((RowH - it.T1.SizeDip.Y) / 2 * s), 0);
                break;
            }

            case ItemKind.Cell:
            {
                it.Highlight = RoundedRect(new Vector2(CellW - 8, CellH - 6), 14);
                it.Highlight.Offset = new Vector3(MathF.Round(4 * s), MathF.Round(3 * s), 0);
                it.Visual.Children.InsertAtTop(it.Highlight);
                it.Icon = SafeIcon(it);
                if (it.Icon != null)
                {
                    it.Icon.Scale = s;
                    it.Icon.Visual.Offset = new Vector3(MathF.Round((CellW - CellIcon) / 2 * s), MathF.Round(14 * s), 0);
                    it.Visual.Children.InsertAtTop(it.Icon.Visual);
                }
                it.T1 = new TextVisual(Host, it.Title, CellText, FontWeight.Regular, _style.Text) { Scale = s, MaxWidthDip = CellW - 12 };
                it.T1.Visual.Offset = new Vector3(MathF.Round((CellW - it.T1.SizeDip.X) / 2 * s), MathF.Round((14 + CellIcon + 8) * s), 0);
                it.Visual.Children.InsertAtTop(it.T1.Visual);
                break;
            }
        }
    }

    private IconVisual? SafeIcon(Item it)
    {
        try { return it.MakeIcon?.Invoke(); }
        catch (Exception e) { Host.LogError(e); return null; }
    }

    private ShapeVisual RoundedRect(Vector2 sizeDip, float radiusDip)
    {
        var c = Host.Compositor;
        float s = Scale;
        var geo = c.CreateRoundedRectangleGeometry();
        geo.Size = sizeDip * s;
        geo.CornerRadius = new Vector2(radiusDip * s);
        var shape = c.CreateSpriteShape(geo);
        shape.FillBrush = c.CreateColorBrush(default);
        var v = c.CreateShapeVisual();
        v.Size = sizeDip * s;
        v.Shapes.Add(shape);
        return v;
    }

    private static void SetFill(ShapeVisual v, Windows.UI.Color color) =>
        ((CompositionColorBrush)((CompositionSpriteShape)v.Shapes[0]).FillBrush).Color = color;

    private void UpdateSelectionVisuals()
    {
        int selItem = _sel >= 0 && _sel < _selectable.Count ? _selectable[_sel] : -1;
        for (int i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            if (it.Highlight is null) continue;
            bool on = i == selItem;
            if (it.Kind == ItemKind.Row)
            {
                // macOS: seçili satır vurgu renginde, yazı beyaz.
                SetFill(it.Highlight, on ? _style.Accent.ToColor() : default);
                var white = new Rgba(255, 255, 255, 255);
                if (it.T1 != null) it.T1.Color = on ? white : _style.Text;
                if (it.T2 != null) it.T2.Color = on ? new Rgba(255, 255, 255, 200) : _style.TextSecondary;
            }
            else SetFill(it.Highlight, on ? Faded(_style.Text, 30).ToColor() : default);
        }
    }

    private void DisposeVisual(Item it)
    {
        if (it.Visual is null) return;
        _results.Children.Remove(it.Visual);
        it.T1?.Dispose();
        it.T2?.Dispose();
        it.Icon?.Dispose();
        it.Visual.Dispose();
        it.Visual = null;
        it.Highlight = null;
        it.T1 = it.T2 = null;
        it.Icon = null;
    }

    // ---- Seçim ve kaydırma ----

    private void Select(int index, bool scrollIntoView = true)
    {
        if (_selectable.Count == 0) return;
        _sel = Math.Clamp(index, 0, _selectable.Count - 1);
        if (scrollIntoView)
        {
            var it = _items[_selectable[_sel]];
            float top = it.Pos.Y, bottom = it.Pos.Y + it.Size.Y;
            // Bölüm başlığı hemen üstteyse onu da göster.
            int idx = _selectable[_sel];
            if (idx > 0 && _items[idx - 1].Kind == ItemKind.Header && _items[idx - 1].Pos.Y + HeaderH >= top - 0.5f) top = _items[idx - 1].Pos.Y;
            float view = Math.Min(_contentH, ResultsMaxH);
            if (top < _scroll) _scroll = top;
            else if (bottom > _scroll + view) _scroll = bottom - view;
            ClampScroll();
        }
        LayoutResults();
    }

    private void ClampScroll() => _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _contentH - ResultsMaxH));

    private void MoveSelection(int dRow, int dCol)
    {
        if (_selectable.Count == 0) return;
        var cur = _items[_selectable[_sel]];
        if (cur.Kind != ItemKind.Cell) { Select(_sel + dRow + dCol); return; }
        if (dCol != 0) { Select(_sel + dCol); return; }
        // Izgara: aynı sütundaki bir üst/alt hücre (bölüm başlıklarını atlayarak).
        float targetX = cur.Pos.X;
        int best = -1;
        float bestDy = float.MaxValue;
        for (int k = 0; k < _selectable.Count; k++)
        {
            var it = _items[_selectable[k]];
            float dy = (it.Pos.Y - cur.Pos.Y) * dRow;
            if (dy <= 0.5f) continue;
            float score = dy * 1000 + MathF.Abs(it.Pos.X - targetX);
            if (score < bestDy) { bestDy = score; best = k; }
        }
        if (best >= 0) Select(best);
    }

    // ---- Girdi ----

    private void SetText(string text)
    {
        _editor.SetText(text);
        Edited();
    }

    /// <summary>Metin ya da imleç değişti: imleç görünür olsun; metin değiştiyse sonuçlar yeniden kurulur.</summary>
    private void Edited()
    {
        _caret.IsVisible = true;
        _blink.Stop();
        _blink.Start();
        if (_editor.Text != _lastQuery) { _lastQuery = _editor.Text; Rebuild(); }
        else Layout();
    }

    private string _lastQuery = "";

    private void SetMode(SpotlightMode mode)
    {
        _mode = mode;
        _field.Children.Remove(_fieldIcon.Visual); // önce ağaçtan çıkar, sonra bırak (bırakılmış görsel çıkarılamaz)
        _fieldIcon.Dispose();
        _fieldIcon = new IconVisual(Host, GlyphFor(mode), _style.TextSecondary, new Vector2(20));
        _field.Children.InsertAtBottom(_fieldIcon.Visual);
        _placeholder.Text = Placeholder(mode);
        Rebuild();
    }

    private void RunSelected(bool ctrl)
    {
        if (_sel < 0 || _sel >= _selectable.Count) return;
        var it = _items[_selectable[_sel]];
        try
        {
            if (ctrl && Shift && it.App is { } app && AppCatalog.CanRunAsAdmin(app)) RunAsAdmin(app); // Başlat menüsündeki gibi
            else it.Run?.Invoke(ctrl);
        }
        catch (Exception e) { Host.LogError(e); }
    }

    private void Open(string target, string? args = null)
    {
        try
        {
            var psi = new ProcessStartInfo(target) { UseShellExecute = true };
            if (args != null) psi.Arguments = args;
            Process.Start(psi)?.Dispose();
        }
        catch (Exception e) { Host.LogError(e); }
    }

    private void CopyText(string text)
    {
        try
        {
            var dp = new Windows.ApplicationModel.DataTransfer.DataPackage();
            dp.SetText(text);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(dp);
            Windows.ApplicationModel.DataTransfer.Clipboard.Flush();
        }
        catch (Exception e) { Host.LogError(e); }
    }

    private async void Paste()
    {
        try
        {
            var content = Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
            if (!content.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Text)) return;
            string t = await content.GetTextAsync();
            if (_closing) return;
            _editor.Insert(t);
            Edited();
        }
        catch (Exception e) { Host.LogError(e); }
    }

    [LibraryImport("user32.dll")] private static partial short GetKeyState(int vk);
    private static bool Ctrl => (GetKeyState(0x11) & 0x8000) != 0;
    private static bool Shift => (GetKeyState(0x10) & 0x8000) != 0;
    private static bool Alt => (GetKeyState(0x12) & 0x8000) != 0;

    private const uint WM_CHAR = 0x0102;

    private bool OnKey(VIRTUAL_KEY key)
    {
        switch (key)
        {
            case VIRTUAL_KEY.VK_ESCAPE:
                if (_text.Length > 0) SetText("");
                else if (_mode != SpotlightMode.All) SetMode(SpotlightMode.All);
                else Close(restoreFocus: true);
                return true;
            case VIRTUAL_KEY.VK_RETURN:
                RunSelected(Ctrl);
                return true;
            case VIRTUAL_KEY.VK_DOWN: MoveSelection(1, 0); return true;
            case VIRTUAL_KEY.VK_UP: MoveSelection(-1, 0); return true;
            case VIRTUAL_KEY.VK_RIGHT when _mode == SpotlightMode.Apps: MoveSelection(0, 1); return true;
            case VIRTUAL_KEY.VK_LEFT when _mode == SpotlightMode.Apps: MoveSelection(0, -1); return true;
            case VIRTUAL_KEY.VK_TAB:
            {
                var order = new[] { SpotlightMode.All, SpotlightMode.Apps, SpotlightMode.Files };
                int i = Array.IndexOf(order, _mode);
                SetMode(order[(i + (Shift ? order.Length - 1 : 1)) % order.Length]);
                return true;
            }
            case VIRTUAL_KEY.VK_V when Ctrl:
                Paste();
                return true;
            case VIRTUAL_KEY.VK_A when Ctrl: _editor.SelectAll(); Edited(); return true;
            case VIRTUAL_KEY.VK_C when Ctrl && _editor.HasSelection: CopyText(_editor.SelectedText); return true;
            case VIRTUAL_KEY.VK_X when Ctrl && _editor.HasSelection: CopyText(_editor.SelectedText); _editor.Backspace(false); Edited(); return true;
            case VIRTUAL_KEY.VK_LEFT: _editor.Move(-1, Ctrl, Shift); Edited(); return true;
            case VIRTUAL_KEY.VK_RIGHT: _editor.Move(1, Ctrl, Shift); Edited(); return true;
            case VIRTUAL_KEY.VK_HOME: _editor.Home(Shift); Edited(); return true;
            case VIRTUAL_KEY.VK_END: _editor.End(Shift); Edited(); return true;
            case VIRTUAL_KEY.VK_DELETE: _editor.Delete(Ctrl); Edited(); return true;
            case (VIRTUAL_KEY)'1' when Ctrl: SetMode(SpotlightMode.All); return true;
            case (VIRTUAL_KEY)'2' when Ctrl: SetMode(SpotlightMode.Apps); return true;
            case (VIRTUAL_KEY)'3' when Ctrl: SetMode(SpotlightMode.Files); return true;
        }
        return false;
    }

    private void OnChar(char ch)
    {
        if (ch == '\b' || ch == (char)0x7F) // 0x7F: Ctrl+Backspace, sözcük sil
        {
            _editor.Backspace(ch == (char)0x7F);
            Edited();
            return;
        }
        if (ch < ' ') return;
        _editor.Insert(ch.ToString());
        Edited();
    }

    // ---- Fare ----

    private Vector2 Dip(LPARAM l) => new Vector2((short)(l.Value & 0xFFFF), (short)((l.Value >> 16) & 0xFFFF)) / Scale - new Vector2(Margin);

    private int ButtonAt(Vector2 p)
    {
        if (_expanded) return -1;
        float x0 = (PanelW - CollapsedWidth) / 2;
        for (int i = 0; i < _modeButtons.Count; i++)
        {
            float bx = x0 + FieldW + CircleGap + i * (FieldH + CircleGap);
            if (Vector2.Distance(p, new Vector2(bx + FieldH / 2, FieldH / 2)) <= FieldH / 2) return i;
        }
        return -1;
    }

    private bool InsideGlass(Vector2 p)
    {
        if (_expanded) return p.X >= 0 && p.Y >= 0 && p.X < PanelW && p.Y < PanelHeight;
        float x0 = (PanelW - CollapsedWidth) / 2;
        return (p.X >= x0 && p.X < x0 + FieldW && p.Y >= 0 && p.Y < FieldH) || ButtonAt(p) >= 0;
    }

    private int SelectableAt(Vector2 p)
    {
        if (!_expanded) return -1;
        float top = FieldH + 6;
        if (p.Y < top || p.Y >= top + Math.Min(_contentH, ResultsMaxH)) return -1;
        var c = new Vector2(p.X, p.Y - top + _scroll);
        for (int k = 0; k < _selectable.Count; k++)
        {
            var it = _items[_selectable[k]];
            if (c.X >= it.Pos.X && c.X < it.Pos.X + it.Size.X && c.Y >= it.Pos.Y && c.Y < it.Pos.Y + it.Size.Y) return k;
        }
        return -1;
    }

    protected override nint WndProc(uint msg, WPARAM w, LPARAM l, out bool handled)
    {
        // Spotlight'taki bir hata tüm kabuğu kapatmasın: günlüğe yaz, yalnızca Spotlight'ı kapat.
        try { return WndProcCore(msg, w, l, out handled); }
        catch (Exception e)
        {
            Host.LogError(e);
            handled = true;
            Host.Post(() => Close(restoreFocus: false));
            return 0;
        }
    }

    private nint WndProcCore(uint msg, WPARAM w, LPARAM l, out bool handled)
    {
        handled = true;
        if (_closing) { handled = false; return 0; }
        switch (msg)
        {
            case PInvoke.WM_ACTIVATE when (w.Value & 0xFFFF) == 0 && _shown && !_menuOpen: // sağ tık menüsü odağı alınca açık kal
                Close(restoreFocus: false);
                return 0;

            case PInvoke.WM_KEYDOWN:
                if (OnKey((VIRTUAL_KEY)(ushort)w.Value)) return 0;
                handled = false;
                return 0;

            case WM_CHAR:
                // AltGr = Ctrl+Alt: Türkçe klavyede @, €, { gibi karakterler bununla yazılır.
                if (!Ctrl || Alt || (char)w.Value == (char)0x7F) OnChar((char)w.Value);
                return 0;

            case PInvoke.WM_MOUSEMOVE:
            {
                var p = Dip(l);
                int b = ButtonAt(p);
                if (b != _hoverButton) { _hoverButton = b; if (!_expanded) Layout(); }
                int k = SelectableAt(p);
                if (k >= 0 && k != _sel) { _sel = k; UpdateSelectionVisuals(); }
                return 0;
            }

            case PInvoke.WM_LBUTTONDOWN:
            {
                var p = Dip(l);
                if (!InsideGlass(p)) { Close(restoreFocus: true); return 0; }
                int b = ButtonAt(p);
                if (b >= 0) { SetMode(_modeButtons[b].Mode); return 0; }
                if (ClickInField(p)) return 0;
                int k = SelectableAt(p);
                if (k >= 0) { _sel = k; RunSelected(Ctrl); }
                return 0;
            }

            case PInvoke.WM_RBUTTONUP:
            {
                int k = SelectableAt(Dip(l));
                if (k >= 0 && _items[_selectable[k]].App is { } app)
                {
                    _sel = k;
                    UpdateSelectionVisuals();
                    ShowAppMenu(app);
                }
                return 0;
            }

            case PInvoke.WM_MOUSEWHEEL:
            {
                int delta = (short)((w.Value >> 16) & 0xFFFF);
                _scroll -= delta / 120f * 60;
                ClampScroll();
                LayoutResults();
                return 0;
            }
        }
        handled = false;
        return 0;
    }

    protected override void OnDpiChanged(float scale) => Rebuild();

    /// <summary>
    /// Açılış (Tahoe videosu, 60 kare/sn): cam 1,06 → 1 hafifçe küçülerek ve solarak gelir (~120 ms); içerik
    /// ~70 ms gecikmeyle ~140 ms'de solar.
    /// </summary>
    private void AnimateIn()
    {
        var c = Host.Compositor;
        float s = Scale;
        Root.CenterPoint = new Vector3((Margin + PanelW / 2) * s, (Margin + FieldH / 2) * s, 0);
        var ease = c.CreateCubicBezierEasingFunction(new Vector2(0.25f, 0.1f), new Vector2(0.25f, 1f));
        var scale = c.CreateVector3KeyFrameAnimation();
        scale.InsertKeyFrame(0, new Vector3(1.06f, 1.06f, 1));
        scale.InsertKeyFrame(1, Vector3.One, ease);
        scale.Duration = TimeSpan.FromMilliseconds(130);
        var opacity = c.CreateScalarKeyFrameAnimation();
        opacity.InsertKeyFrame(0, 0);
        opacity.InsertKeyFrame(1, 1, ease);
        opacity.Duration = TimeSpan.FromMilliseconds(110);
        Root.StartAnimation("Scale", scale);
        Root.StartAnimation("Opacity", opacity);
        FadeContent(delayMs: 70, ms: 140);
    }

    /// <summary>Sonuçlar ve arama satırının içeriği gecikmeli solarak gelir (camdan sonra).</summary>
    private void FadeContent(int delayMs, int ms)
    {
        var c = Host.Compositor;
        foreach (var v in new Windows.UI.Composition.Visual[] { _results, _field })
        {
            var a = c.CreateScalarKeyFrameAnimation();
            a.InsertKeyFrame(0, 0);
            a.InsertKeyFrame(1, 1, c.CreateLinearEasingFunction());
            a.DelayTime = TimeSpan.FromMilliseconds(delayMs);
            a.DelayBehavior = Windows.UI.Composition.AnimationDelayBehavior.SetInitialValueBeforeDelay;
            a.Duration = TimeSpan.FromMilliseconds(ms);
            v.StartAnimation("Opacity", a);
        }
    }

    /// <summary>
    /// Kapsülden panele dönüşüm (videoda ~120 ms): panel, kapsül + dairelerin kapladığı genişlikten ve kapsül
    /// yüksekliğinden başlayıp üst ortadan büyür; içerik ardından solar.
    /// </summary>
    private void AnimateExpand()
    {
        var c = Host.Compositor;
        float s = Scale;
        var v = _panel.Visual;
        v.CenterPoint = new Vector3(PanelW / 2 * s, 0, 0);
        float sx = CollapsedWidth / PanelW, sy = Math.Min(1, FieldH / Math.Max(FieldH, PanelHeight));
        var ease = c.CreateCubicBezierEasingFunction(new Vector2(0.3f, 0f), new Vector2(0.2f, 1f));
        var scale = c.CreateVector3KeyFrameAnimation();
        scale.InsertKeyFrame(0, new Vector3(sx, sy, 1));
        scale.InsertKeyFrame(1, Vector3.One, ease);
        scale.Duration = TimeSpan.FromMilliseconds(130);
        v.StartAnimation("Scale", scale);
        FadeContent(delayMs: 60, ms: 120);
    }

    /// <summary>Panelden kapsüle dönüş: kip daireleri solarak geri gelir.</summary>
    private void AnimateCollapse()
    {
        var c = Host.Compositor;
        var a = c.CreateScalarKeyFrameAnimation();
        a.InsertKeyFrame(0, 0);
        a.InsertKeyFrame(1, 1);
        a.Duration = TimeSpan.FromMilliseconds(140);
        foreach (var (_, g, _) in _modeButtons) g.Visual.StartAnimation("Opacity", a);
    }

    public void Close(bool restoreFocus)
    {
        if (_closing) return;
        _closing = true;
        if (restoreFocus && !_previousForeground.IsNull) PInvoke.SetForegroundWindow(_previousForeground);
        Closed?.Invoke();
        // Kapanış: 120 ms solarak; bu sürede girdi almaz, sonra bırakılır.
        PInvoke.EnableWindow(Handle, false);
        var c = Host.Compositor;
        var opacity = c.CreateScalarKeyFrameAnimation();
        opacity.InsertKeyFrame(1, 0, c.CreateCubicBezierEasingFunction(new Vector2(0.4f, 0f), new Vector2(1f, 1f)));
        opacity.Duration = TimeSpan.FromMilliseconds(120);
        Root.StartAnimation("Opacity", opacity);
        Host.After(TimeSpan.FromMilliseconds(130), Dispose);
    }

    private bool _disposed;

    public override void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _closing = true;
        _blink.Stop();
        _apps.Changed -= OnSourcesChanged;
        _files.Changed -= OnSourcesChanged;
        foreach (var it in _items) DisposeVisual(it);
        _items.Clear();
        _query.Dispose();
        _placeholder.Dispose();
        _fieldIcon.Dispose();
        foreach (var (_, g, icon) in _modeButtons) { icon.Dispose(); g.Dispose(); }
        _fieldGlass.Dispose();
        _panel.Dispose();
        base.Dispose();
    }
}
