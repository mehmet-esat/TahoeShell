using System.Diagnostics;
using System.IO.Pipes;
using TahoeShell.Core.Phone;
using TahoeShell.Hosting;
using Windows.Win32;
using Windows.Win32.UI.Controls.Dialogs;

namespace TahoeShell.Services;

/// <summary>
/// Köprü'nün (Apple-eco) arka plan programıyla konuşur: telefonun durumu, pili, bildirimleri ve dosya aktarımı.
/// Ağ işini Köprü yapar, burada yalnızca adlandırılmış kanal var. Program çalışmıyorsa sessizce yeniden denenir.
/// Köprü kurulu değilse hiçbir şey yapmaz. Durum ve olaylar UI iş parçacığında.
/// </summary>
internal sealed class PhoneService : IDisposable
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(3);

    private const int MaxPathsPerRequest = 50; // Köprü'de istek satırı en çok 64 KB

    private readonly ShellHost _host;
    private readonly PhoneEndpoint _endpoint;
    private readonly bool _trial;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _writing = new(1);
    private NamedPipeClientStream? _pipe;
    private long _lastId;
    private bool _started;
    private int _picking;

    public PhoneService(ShellHost host)
    {
        _host = host;
        string? overridden = Environment.GetEnvironmentVariable("KOPRU_DIR");
        _trial = !string.IsNullOrEmpty(overridden);
        _endpoint = PhoneEndpoint.Of(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), overridden);
        _ = Installed;
    }

    public PhoneFeed Feed { get; } = new();
    public event Action? Changed;

    /// <summary>Kullanıcının görmesi gereken yeni bir telefon bildirimi.</summary>
    public event Action<PhoneNotification>? Arrived;

    /// <summary>
    /// Köprü bu bilgisayarda var mı; kabuk çalışırken kurulup kaldırılması da görülür. Klasöre bakılmaz, kaldırınca
    /// eşleşme orada kalıyor.
    /// </summary>
    public bool Installed
    {
        get
        {
            if (!Present) return false;
            if (!_started)
            {
                _started = true;
                _ = Task.Run(RunAsync);
            }
            return true;
        }
    }

    private bool Present => _trial || CanStartAgent;

    public bool CanStartAgent => File.Exists(_endpoint.AgentPath);

    public void StartAgent()
    {
        try { Process.Start(new ProcessStartInfo(_endpoint.AgentPath) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) { _host.LogError(e); }
    }

    public void Pair() => Write(PhoneRequests.Simple(NextId, "pair"));
    public void CancelPairing() => Write(PhoneRequests.Simple(NextId, "pair.cancel"));
    public void Unpair() => Write(PhoneRequests.Simple(NextId, "unpair"));
    public void Ring(bool on) => Write(PhoneRequests.Ring(NextId, on));
    public void CancelTransfer(string id) => Write(PhoneRequests.Transfer(NextId, "file.cancel", id));
    public void RetryTransfer(string id)
    {
        Write(PhoneRequests.Transfer(NextId, "file.retry", id));
        Feed.Forget(id);
        Changed?.Invoke();
    }
    public void Dismiss(string key) => Write(PhoneRequests.Dismiss(NextId, key));
    public void HandleCall(string key, bool answer) => Write(PhoneRequests.Call(NextId, key, answer));
    public void ClearNotifications() => Write(PhoneRequests.Simple(NextId, "notif.clear"));

    /// <summary>Dosya seçme penceresini açar ve seçilenleri gönderir. Pencere kendi iş parçacığında: kabuk donmasın.</summary>
    public void PickAndSend()
    {
        if (Interlocked.Exchange(ref _picking, 1) == 1) return;
        var thread = new Thread(() =>
        {
            try
            {
                foreach (var paths in Pick().Chunk(MaxPathsPerRequest)) Write(PhoneRequests.Send(NextId, paths));
            }
            catch (Exception e) { _host.LogError(e); }
            finally { Volatile.Write(ref _picking, 0); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    private static unsafe IReadOnlyList<string> Pick()
    {
        var buffer = new char[64 * 1024];
        fixed (char* file = buffer)
        fixed (char* title = "Telefona gönder")
        {
            var dialog = new OPENFILENAMEW
            {
                lStructSize = (uint)sizeof(OPENFILENAMEW),
                lpstrFile = file,
                nMaxFile = (uint)buffer.Length,
                lpstrTitle = title,
                Flags = OPEN_FILENAME_FLAGS.OFN_EXPLORER | OPEN_FILENAME_FLAGS.OFN_ALLOWMULTISELECT
                    | OPEN_FILENAME_FLAGS.OFN_FILEMUSTEXIST | OPEN_FILENAME_FLAGS.OFN_NOCHANGEDIR | OPEN_FILENAME_FLAGS.OFN_HIDEREADONLY,
            };
            return PInvoke.GetOpenFileName(&dialog) ? FileDialogResult.Parse(buffer) : [];
        }
    }

    private long NextId => Interlocked.Increment(ref _lastId);

    private void Write(byte[] line) => _ = Task.Run(async () =>
    {
        if (Volatile.Read(ref _pipe) is not { } pipe) return; // panel zaten "çalışmıyor" gösteriyor
        try
        {
            await _writing.WaitAsync(_stop.Token);
            try { await pipe.WriteAsync(line, _stop.Token); }
            finally { _writing.Release(); }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException or OperationCanceledException) { }
    });

    private async Task RunAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            if (Present) try
            {
                await using var pipe = new NamedPipeClientStream(".", _endpoint.PipeName, PipeDirection.InOut,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.ConnectAsync(0, _stop.Token); // tek deneme: beklerken işlemci harcamasın
                Volatile.Write(ref _pipe, pipe);
                using var reader = new StreamReader(pipe);
                while (await reader.ReadLineAsync(_stop.Token) is { } line) _host.Post(() => Apply(line));
            }
            catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { }
            catch (OperationCanceledException) { return; }
            catch (Exception e) { _host.LogError(e); }

            if (Interlocked.Exchange(ref _pipe, null) != null)
                _host.Post(() => { Feed.Reset(); Changed?.Invoke(); });
            try { await Task.Delay(RetryDelay, _stop.Token); }
            catch (OperationCanceledException) { return; }
        }
    }

    private void Apply(string line)
    {
        var change = Feed.Apply(line);
        if (change.Any) Changed?.Invoke();
        if (change.Arrived is { } n) Arrived?.Invoke(n);
    }

    public void Dispose() => _stop.Cancel();
}
