using System.Diagnostics;
using System.Numerics;
using TahoeShell.Core.Panels;
using TahoeShell.Core.Phone;
using TahoeShell.Core.Theming;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Panels.Elements;
using TahoeShell.Services;

namespace TahoeShell.Panels;

/// <summary>
/// Telefon paneli: denetim merkezindeki AirDrop dairesinden (geri oklu) ya da menü çubuğundaki telefon simgesinden
/// açılır. Durum ve pil, dosya gönderme, çaldırma, son aktarımlar; eşleşme yoksa ya da yenileniyorsa QR kodu.
/// </summary>
internal sealed class PhonePanel : PanelStack
{
    private readonly PhoneService _phone;
    private readonly PanelContext _ctx;
    private readonly Action? _onBack;
    private readonly List<(string Id, ListRow Row)> _transferRows = [];
    private string _built = "";
    private string? _confirming;

    public PhonePanel(ShellHost host, PhoneService phone, PanelContext ctx, Action? onBack = null) : base(host)
    {
        _phone = phone;
        _ctx = ctx;
        _onBack = onBack;
        phone.Changed += OnChanged;
        Build();
    }

    private PhoneFeed Feed => _phone.Feed;

    /// <summary>Bu değişmedikçe satırlar yerinde kalır, yalnızca yazıları yenilenir (ilerleme saniyede birkaç kez gelir).</summary>
    private string Structure() => string.Join('|', Feed.Running, _phone.CanStartAgent, Feed.State, Feed.Phone, Feed.Ringing, Feed.Problem,
        Feed.Qr is { } qr ? string.Concat(qr).GetHashCode() : 0, _confirming,
        Feed.Transfers.Count - Feed.Shown.Count, string.Join(',', Feed.Shown.Select(t => t.Id + t.State)));

    private void Build()
    {
        Clear();
        _transferRows.Clear();
        _built = Structure();
        Add(new SwitchHeader(Host, "Telefon", onBack: _onBack));
        if (!Feed.Running) BuildStopped();
        else if (Feed.State == "pairing") BuildPairing();
        else if (Feed.State == "unpaired")
        {
            Add(new ListRow(Host, null, "Eşleşmiş telefon yok") { Dim = true });
            Add(new ListRow(Host, Glyphs.Phone, "Telefon Eşleştir…", onClick: _phone.Pair));
        }
        else BuildPhone();
        if (PhoneText.Problem(Feed.Problem) is { } problem) Add(new ListRow(Host, null, problem) { Dim = true });
    }

    private void BuildStopped()
    {
        Add(new ListRow(Host, null, "Köprü çalışmıyor") { Dim = true });
        if (_phone.CanStartAgent) Add(new ListRow(Host, Glyphs.Phone, "Başlat", onClick: _phone.StartAgent));
    }

    private void BuildPairing()
    {
        if (Feed.Qr is { } rows)
        {
            Add(new QrCode(Host, rows));
            Add(new ListRow(Host, null, "Telefonda Köprü'yü açıp kodu okutun") { Dim = true });
        }
        // Eşleştirmeyi başka bir program başlattıysa kodu yalnızca o biliyor; istenince yenisi gelir.
        else Add(new ListRow(Host, Glyphs.Phone, "Kodu Göster", onClick: _phone.Pair));
        Add(new SeparatorLine(Host));
        Add(new ListRow(Host, null, "Vazgeç", onClick: _phone.CancelPairing));
    }

    private void BuildPhone()
    {
        _status = new ListRow(Host, Glyphs.Phone, Feed.Phone ?? "Telefon", PhoneText.Status(Feed)) { IconOn = Feed.Connected };
        Add(_status);
        if (Feed.Connected)
        {
            Add(new SeparatorLine(Host));
            Add(new ListRow(Host, Glyphs.AirDrop, "Dosya Gönder…", onClick: () => { _ctx.Close(); _phone.PickAndSend(); }));
            Add(new ListRow(Host, Glyphs.Bell, Feed.Ringing ? "Çalmayı Durdur" : "Telefonu Çaldır", onClick: () => _phone.Ring(!Feed.Ringing))
            {
                IconOn = Feed.Ringing,
            });
        }
        if (Feed.Transfers.Count > 0) Add(new SectionLabel(Host, "Aktarımlar"));
        var shown = Feed.Shown;
        foreach (var t in shown)
        {
            var row = new ListRow(Host, null, t.Name, Describe(t), onClick: ActionOf(t));
            _transferRows.Add((t.Id, row));
            Add(row);
        }
        if (Feed.Transfers.Count > shown.Count) Add(new ListRow(Host, null, $"{Feed.Transfers.Count - shown.Count} aktarım daha") { Dim = true });
        Add(new SeparatorLine(Host));
        AddConfirmed("Yeniden Eşleştir…", "Bağlantı kesilecek, yeniden tıklayın", _phone.Pair);
        AddConfirmed("Eşleşmeyi Kaldır", "Kaldırmak için yeniden tıklayın", _phone.Unpair);
    }

    /// <summary>İlk tıklamada sorar, ikincide yapar.</summary>
    private void AddConfirmed(string title, string question, Action action) =>
        Add(new ListRow(Host, null, _confirming == title ? question : title, onClick: () =>
        {
            bool confirmed = _confirming == title;
            _confirming = confirmed ? null : title;
            if (confirmed) action();
            OnChanged();
        }));

    private ListRow? _status;

    private static string Describe(PhoneTransfer t)
    {
        string text = PhoneText.Transfer(t);
        if (!t.Ended) return text + ". İptal için tıklayın";
        if (t is { State: "done", Incoming: true }) return text + ". Klasörde göster";
        return t is { Incoming: false, State: "failed" or "cancelled" } ? text + ". Yeniden dene" : text;
    }

    private Action? ActionOf(PhoneTransfer t)
    {
        if (!t.Ended) return () => _phone.CancelTransfer(t.Id);
        if (t is { State: "done", Incoming: true, Path: { } path }) return () => { _ctx.Close(); ShowInFolder(path); };
        return t is { Incoming: false, State: "failed" or "cancelled" } ? () => _phone.RetryTransfer(t.Id) : null;
    }

    private void ShowInFolder(string path)
    {
        // Dosya adında tırnak olamaz; yol tek parça kalsın diye bütün argüman elle yazılır.
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\""))?.Dispose(); }
        catch (Exception e) { Host.LogError(e); }
    }

    private void OnChanged()
    {
        if (IsDisposed) return;
        if (Structure() == _built)
        {
            if (_status != null) _status.Subtitle = PhoneText.Status(Feed);
            foreach (var (id, row) in _transferRows)
                if (Feed.Transfers.FirstOrDefault(t => t.Id == id) is { } t) row.Subtitle = Describe(t);
            return;
        }
        _ctx.AfterRelease(Rebuild);
    }

    private void Rebuild()
    {
        if (IsDisposed) return;
        _status = null;
        Build();
        _ctx.Relayout();
    }

    public override void Dispose()
    {
        _phone.Changed -= OnChanged;
        base.Dispose();
    }
}

/// <summary>Eşleştirme kodu: her temada beyaz zeminde siyah, yoksa telefon okuyamaz.</summary>
internal sealed class QrCode : PanelElement
{
    private const float Side = 220, Gap = 8;
    private readonly float _quiet;

    private readonly RoundRect _paper;
    private readonly IconVisual _code;

    public QrCode(ShellHost host, IReadOnlyList<string> rows) : base(host)
    {
        _quiet = Side * 4 / (rows.Count + 8); // QR ölçünü: çevrede 4 karelik boşluk
        _paper = new RoundRect(C) { Color = new Rgba(255, 255, 255, 255) };
        var glyph = new Glyphs.Glyph(
            $$"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {{rows.Count}} {{rows.Count}}"><path fill="{c}" shape-rendering="crispEdges" d="{{PhoneDrawing.QrPath(rows)}}"/></svg>""",
            Side, Side);
        _code = new IconVisual(host, glyph, new Rgba(0, 0, 0, 255), new Vector2(Side - 2 * _quiet));
        Visual.Children.InsertAtTop(_paper.Visual);
        Visual.Children.InsertAtTop(_code.Visual);
    }

    protected override void OnLayout()
    {
        HeightDip = Side + 2 * Gap;
        float x = (WidthDip - Side) / 2;
        _paper.Set(new Vector2(Px(x), Px(Gap)), new Vector2(Px(Side)), Px(PanelMetrics.RowRadius));
        _code.Scale = Scale;
        _code.Visual.Offset = PxOffset(x + _quiet, Gap + _quiet);
    }

    public override void Dispose()
    {
        _paper.Dispose();
        _code.Dispose();
        base.Dispose();
    }
}
