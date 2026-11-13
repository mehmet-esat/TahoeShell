using TahoeShell.Core.Panels;
using TahoeShell.ControlCenter.Tiles;
using TahoeShell.Core.Audio;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Panels.Elements;
using TahoeShell.Services;

namespace TahoeShell.Panels;

/// <summary>
/// Ses paneli (taslak #p-vol) ve denetim merkezindeki ses çıkışı ayrıntısı (#d-out): ses kaydırıcısı,
/// "Çıkış" altında cihazlar (varsayılan beyaz daire + mavi simge, Tahoe'daki gibi onay işareti yok), "Ses Ayarları…". Panel açıkken servis değişiklikleri
/// yerinde uygulanır; cihaz listesi değişirse satırlar yeniden kurulur.
/// </summary>
internal sealed class SoundPanel : PanelStack
{
    private readonly AudioService _audio;
    private readonly PanelContext _ctx;
    private readonly bool _asDetail;
    private ThinSlider _slider = null!;
    private readonly List<(AudioDevice Device, ListRow Row)> _rows = [];

    /// <param name="asDetail">true: başlık yok (denetim merkezi kendi geri başlığını koyar).</param>
    public SoundPanel(ShellHost host, AudioService audio, PanelContext ctx, bool asDetail = false) : base(host)
    {
        _audio = audio;
        _ctx = ctx;
        _asDetail = asDetail;
        Build();
        audio.Changed += OnChanged;
    }

    private static Glyphs.Glyph GlyphFor(AudioKind kind) => kind switch
    {
        AudioKind.Headphones => Glyphs.Headphones,
        AudioKind.Display => Glyphs.Display,
        _ => Glyphs.Speaker,
    };

    private Glyphs.Glyph VolumeGlyph => _audio.Muted ? Glyphs.SpeakerOff : Glyphs.SpeakerLow;

    private void Build()
    {
        Clear();
        _rows.Clear();
        if (!_asDetail) Add(new SwitchHeader(Host, "Ses"));
        // Denetim merkezindeki ince kaydırıcı (Tahoe): solda küçük, sağda büyük hoparlör.
        _slider = new ThinSlider(Host, VolumeGlyph, Glyphs.Volume, _audio.Volume, v => _audio.SetVolume(v))
            { InsetX = PanelMetrics.RowPadX, MarginY = 6 };
        Add(_slider);
        Add(new SeparatorLine(Host));
        Add(new SectionLabel(Host, "Çıkış"));
        if (_audio.Outputs.Count == 0)
            Add(new ListRow(Host, null, "Ses çıkışı bulunamadı") { Dim = true });
        foreach (var d in _audio.Outputs)
        {
            var device = d;
            var row = new ListRow(Host, GlyphFor(d.Kind), d.Name, onClick: () => Select(device));
            _rows.Add((d, row));
            Add(row);
        }
        Add(new SeparatorLine(Host));
        Add(new ListRow(Host, null, "Ses Ayarları…", onClick: () => _ctx.OpenUri("ms-settings:sound")));
        UpdateRows();
    }

    private void Select(AudioDevice device)
    {
        if (!_audio.CanSwitch)
        {
            _ctx.OpenUri("ms-settings:sound");
            return;
        }
        if (device.Id != _audio.DefaultId) _audio.SetDefault(device.Id);
    }

    private void UpdateRows()
    {
        foreach (var (device, row) in _rows)
        {
            bool isDefault = device.Id == _audio.DefaultId;
            row.IconOn = isDefault;
        }
    }

    private void OnChanged()
    {
        bool sameDevices = _rows.Count == _audio.Outputs.Count
            && _rows.Select(r => r.Device).SequenceEqual(_audio.Outputs);
        if (!sameDevices)
        {
            _ctx.AfterRelease(RebuildNow);
            return;
        }
        _slider.Value = _audio.Volume;
        _slider.Glyph = VolumeGlyph;
        UpdateRows();
    }

    private void RebuildNow()
    {
        if (IsDisposed) return;
        Build();
        _ctx.Relayout();
    }

    public override void Dispose()
    {
        _audio.Changed -= OnChanged;
        base.Dispose();
    }
}
