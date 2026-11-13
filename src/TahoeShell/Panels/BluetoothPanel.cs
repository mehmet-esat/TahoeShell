using TahoeShell.Core.Devices;
using TahoeShell.Core.Panels;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Panels.Elements;
using TahoeShell.Services;

namespace TahoeShell.Panels;

/// <summary>
/// Denetim merkezindeki Bluetooth ayrıntısı (taslak #d-bt): geri oku ve radyo anahtarı olan başlık, "Cihazlar"
/// altında eşleşmiş cihazlar (bağlıysa mavi), "Bluetooth Ayarları…". Açıkken cihaz izleyicisi çalışır.
/// Bağlan/kopar desteklenmediği için (1c spike) cihaz satırı Bluetooth ayarlarını açar.
/// </summary>
internal sealed class BluetoothPanel : PanelStack
{
    private readonly BluetoothService _bt;
    private readonly PanelContext _ctx;
    private readonly Action _onBack;
    private readonly BusyGate _radioGate = new();
    private SwitchHeader _header = null!;
    private bool _builtRadioOn;
    private IReadOnlyList<BtDevice> _builtDevices = [];
    private bool _disposed;

    public BluetoothPanel(ShellHost host, BluetoothService bt, PanelContext ctx, Action onBack) : base(host)
    {
        _bt = bt;
        _ctx = ctx;
        _onBack = onBack;
        bt.Changed += OnChanged;
        bt.Activate();
        Build();
    }

    public static Glyphs.Glyph GlyphFor(BtKind kind) => kind switch
    {
        BtKind.Headphones => Glyphs.Headphones,
        BtKind.Keyboard => Glyphs.Keyboard,
        BtKind.Mouse => Glyphs.Mouse,
        BtKind.Phone => Glyphs.Phone,
        _ => Glyphs.Bluetooth,
    };

    private void Build()
    {
        Clear();
        _builtRadioOn = _bt.RadioOn;
        _builtDevices = _bt.Devices;
        _header = new SwitchHeader(Host, "Bluetooth", _bt.Available ? _bt.RadioOn : null, ToggleRadio, _onBack)
        {
            Busy = _radioGate.IsBusy,
        };
        Add(_header);
        if (!_bt.Available)
            Add(new ListRow(Host, null, "Bluetooth bulunamadı") { Dim = true });
        else if (!_bt.RadioOn)
            Add(new ListRow(Host, null, "Bluetooth kapalı") { Dim = true });
        else
        {
            Add(new SectionLabel(Host, "Cihazlar"));
            if (_bt.Devices.Count == 0)
                Add(new ListRow(Host, null, "Eşleşmiş cihaz yok") { Dim = true });
            foreach (var d in _bt.Devices)
            {
                Add(new ListRow(Host, GlyphFor(d.Kind), d.Name, DeviceRules.BtSubtitle(d.Connected, d.Battery),
                    onClick: () => _ctx.OpenUri("ms-settings:bluetooth")) { IconOn = d.Connected });
            }
        }
        Add(new SeparatorLine(Host));
        Add(new ListRow(Host, null, "Bluetooth Ayarları…", onClick: () => _ctx.OpenUri("ms-settings:bluetooth")));
    }

    private void ToggleRadio(bool on)
    {
        if (!_radioGate.TryEnter()) return;
        _header.Busy = true;
        _ = RunToggle(on);
    }

    private async Task RunToggle(bool on)
    {
        try { await _bt.SetRadioAsync(on).ConfigureAwait(false); }
        catch (Exception e) { Host.LogError(e); }
        Host.Post(() =>
        {
            _radioGate.Exit();
            if (_disposed) return;
            _header.Busy = false;
            // Başarısızsa anahtar gerçek duruma döner.
            _header.On = _bt.RadioOn;
        });
    }

    private void OnChanged()
    {
        if (_builtRadioOn == _bt.RadioOn && ReferenceEquals(_builtDevices, _bt.Devices))
        {
            _header.On = _bt.RadioOn;
            return;
        }
        _ctx.AfterRelease(RebuildNow);
    }

    private void RebuildNow()
    {
        if (_disposed) return;
        Build();
        _ctx.Relayout();
    }

    public override void Dispose()
    {
        _disposed = true;
        _bt.Changed -= OnChanged;
        _bt.Deactivate();
        base.Dispose();
    }
}
