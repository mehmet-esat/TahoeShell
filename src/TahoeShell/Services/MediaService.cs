using TahoeShell.Core.Devices;
using TahoeShell.Hosting;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace TahoeShell.Services;

/// <summary>
/// Şu an çalan (Windows'un medya oturumları, GSMTC). Yalnızca denetim merkezi açıkken (<see cref="Activate"/> /
/// <see cref="Deactivate"/>) oturum olaylarına abone olunur; son okunan durum kapanınca da kalır, böylece yeniden
/// açılışta kutu boş başlamaz. Tüm durum ve <see cref="Changed"/> UI iş parçacığında.
/// </summary>
internal sealed class MediaService : IDisposable
{
    private const ulong MaxArtworkBytes = 1 << 20;

    private readonly ShellHost _host;
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private int _active, _generation;
    private bool _managerSubscribed, _disposed;

    public bool HasSession { get; private set; }
    public string Title { get; private set; } = DeviceRules.NowPlaying(null, null, null, false).Title;
    public string Subtitle { get; private set; } = "";
    public bool IsPlaying { get; private set; }
    public byte[]? Artwork { get; private set; }
    public event Action? Changed;

    public MediaService(ShellHost host) => _host = host;

    public void Activate()
    {
        if (_active++ > 0) return;
        _ = StartAsync();
    }

    public void Deactivate()
    {
        if (_active == 0 || --_active > 0) return;
        if (_managerSubscribed && _manager != null)
        {
            _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
            _managerSubscribed = false;
        }
        AttachSession(null);
    }

    private async Task StartAsync()
    {
        GlobalSystemMediaTransportControlsSessionManager manager;
        try { manager = _manager ?? await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); }
        catch (Exception e) { _host.LogError(e); return; }
        _host.Post(() =>
        {
            _manager = manager;
            if (_disposed || _active == 0 || _managerSubscribed) return;
            manager.CurrentSessionChanged += OnCurrentSessionChanged;
            _managerSubscribed = true;
            SetSession(SafeCurrent());
        });
    }

    private GlobalSystemMediaTransportControlsSession? SafeCurrent()
    {
        try { return _manager?.GetCurrentSession(); }
        catch (Exception e) { _host.LogError(e); return null; }
    }

    private void OnCurrentSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args) =>
        _host.Post(() => { if (!_disposed && _active > 0) SetSession(SafeCurrent()); });

    private void OnPropertiesChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args) =>
        _host.Post(() => { if (!_disposed && _active > 0 && sender == _session) _ = ReloadAsync(sender, properties: true); });

    private void OnPlaybackChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args) =>
        _host.Post(() => { if (!_disposed && _active > 0 && sender == _session) _ = ReloadAsync(sender, properties: false); });

    private void AttachSession(GlobalSystemMediaTransportControlsSession? session)
    {
        if (_session != null)
        {
            try
            {
                _session.MediaPropertiesChanged -= OnPropertiesChanged;
                _session.PlaybackInfoChanged -= OnPlaybackChanged;
            }
            catch (Exception e) { _host.LogError(e); }
        }
        _session = session;
        if (session != null)
        {
            session.MediaPropertiesChanged += OnPropertiesChanged;
            session.PlaybackInfoChanged += OnPlaybackChanged;
        }
    }

    private void SetSession(GlobalSystemMediaTransportControlsSession? session)
    {
        try { AttachSession(session); }
        catch (Exception e) { _host.LogError(e); _session = null; }
        if (_session is null)
        {
            _generation++;
            Apply(false, null, null, null, false, null);
            return;
        }
        _ = ReloadAsync(_session, properties: true);
    }

    /// <summary>Oturumun bilgilerini arka planda okur; bu arada başka bir okuma başladıysa sonucu atar.</summary>
    private async Task ReloadAsync(GlobalSystemMediaTransportControlsSession session, bool properties)
    {
        int gen = properties ? ++_generation : _generation;
        try
        {
            if (!properties)
            {
                bool playing = IsSessionPlaying(session);
                _host.Post(() => { if (gen == _generation && session == _session) { IsPlaying = playing; Changed?.Invoke(); } });
                return;
            }
            string? app = DeviceRules.MediaAppName(session.SourceAppUserModelId);
            var props = await session.TryGetMediaPropertiesAsync();
            byte[]? art = props?.Thumbnail is { } thumb ? await ReadArtworkAsync(thumb) : null;
            _host.Post(() =>
            {
                if (_disposed || gen != _generation || session != _session) return;
                // Çalma durumu await'ler bittikten sonra okunur: arada gelen oynat/duraklat ezilmesin.
                Apply(true, props?.Title, props?.Artist, app, IsSessionPlaying(session), art);
            });
        }
        catch (Exception e) { _host.LogError(e); }
    }

    private bool IsSessionPlaying(GlobalSystemMediaTransportControlsSession session)
    {
        try { return session.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; }
        catch (Exception e) { _host.LogError(e); return false; }
    }

    private async Task<byte[]?> ReadArtworkAsync(IRandomAccessStreamReference thumb)
    {
        try
        {
            using var stream = await thumb.OpenReadAsync();
            if (stream.Size == 0 || stream.Size > MaxArtworkBytes) return null;
            using var reader = new DataReader(stream);
            uint n = await reader.LoadAsync((uint)stream.Size);
            var bytes = new byte[n];
            reader.ReadBytes(bytes);
            return bytes;
        }
        catch (Exception e)
        {
            _host.LogError(e);
            return null;
        }
    }

    private void Apply(bool hasSession, string? title, string? artist, string? app, bool playing, byte[]? art)
    {
        var (t, s) = DeviceRules.NowPlaying(title, artist, app, hasSession);
        HasSession = hasSession;
        Title = t;
        Subtitle = s;
        IsPlaying = playing;
        Artwork = art;
        Changed?.Invoke();
    }

    public Task PreviousAsync() => Command(s => s.TrySkipPreviousAsync());
    public Task TogglePlayPauseAsync() => Command(s => s.TryTogglePlayPauseAsync());
    public Task NextAsync() => Command(s => s.TrySkipNextAsync());

    private async Task Command(Func<GlobalSystemMediaTransportControlsSession, Windows.Foundation.IAsyncOperation<bool>> op)
    {
        if (_session is not { } s) return;
        try { await op(s); }
        catch (Exception e) { _host.LogError(e); }
    }

    public void Dispose()
    {
        _disposed = true;
        _active = 1;
        Deactivate();
    }
}
