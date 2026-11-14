using TahoeShell.Hosting;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace TahoeShell.Services;

internal sealed record NotificationItem(uint Id, string App, string? Aumid, string Title, string Body, DateTimeOffset Time, byte[]? Logo);

/// <summary>
/// Windows bildirimleri (UserNotificationListener; paketsiz uygulamada da çalıştığı 2026-11-14'te denendi).
/// Yalnızca bildirim merkezi açılınca okunur (yoklama yok). Erişim yoksa <see cref="Allowed"/> false, merkez
/// Windows'un bildirim ayarını açan bir satır gösterir. <see cref="Changed"/> UI iş parçacığında.
/// </summary>
internal sealed class NotificationService
{
    private readonly ShellHost _host;
    private readonly Dictionary<string, byte[]?> _logos = [];
    private int _loading;

    public bool Allowed { get; private set; } = true;
    /// <summary>En az bir kez okundu mu (balonlar ilk okumada var olanları yeni saymasın).</summary>
    public bool Loaded { get; private set; }
    public IReadOnlyList<NotificationItem> Items { get; private set; } = [];
    public event Action? Changed;

    public NotificationService(ShellHost host) => _host = host;

    public void Refresh()
    {
        if (Interlocked.Exchange(ref _loading, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            try
            {
                var listener = UserNotificationListener.Current;
                var status = listener.GetAccessStatus();
                if (status == UserNotificationListenerAccessStatus.Unspecified)
                    status = await listener.RequestAccessAsync();
                if (status != UserNotificationListenerAccessStatus.Allowed)
                {
                    _host.Post(() => { Allowed = false; Items = []; Changed?.Invoke(); });
                    return;
                }
                var raw = await listener.GetNotificationsAsync(NotificationKinds.Toast);
                var list = new List<NotificationItem>();
                foreach (var n in raw.OrderByDescending(n => n.CreationTime))
                {
                    try
                    {
                        var binding = n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
                        var texts = binding?.GetTextElements().Select(t => t.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToList() ?? [];
                        string app = n.AppInfo?.DisplayInfo?.DisplayName ?? "Bildirim";
                        string? aumid = n.AppInfo?.AppUserModelId;
                        list.Add(new NotificationItem(n.Id, app, aumid, texts.FirstOrDefault() ?? app,
                            string.Join("\n", texts.Skip(1)), n.CreationTime, await LogoAsync(n.AppInfo)));
                    }
                    catch (Exception) { } // okunamayan tek bildirim atlanır
                }
                _host.Post(() =>
                {
                    // Yoklamada aynı liste gelirse bildirim merkezi boşuna yeniden çizilmesin.
                    bool same = Allowed && Items.Count == list.Count && Items.Select(i => i.Id).SequenceEqual(list.Select(i => i.Id));
                    Allowed = true;
                    Items = list;
                    Loaded = true;
                    if (!same) Changed?.Invoke();
                });
            }
            catch (Exception e)
            {
                _host.LogError(e);
                _host.Post(() => { Allowed = false; Changed?.Invoke(); });
            }
            finally { Volatile.Write(ref _loading, 0); }
        });
    }

    private async Task<byte[]?> LogoAsync(Windows.ApplicationModel.AppInfo? info)
    {
        if (info is null) return null;
        string key = info.AppUserModelId ?? info.DisplayInfo.DisplayName;
        lock (_logos) if (_logos.TryGetValue(key, out var cached)) return cached;
        byte[]? bytes = null;
        try
        {
            var stream = await info.DisplayInfo.GetLogo(new Windows.Foundation.Size(64, 64)).OpenReadAsync();
            using var reader = new Windows.Storage.Streams.DataReader(stream);
            uint n = await reader.LoadAsync((uint)Math.Min(stream.Size, 1 << 20));
            bytes = new byte[n];
            reader.ReadBytes(bytes);
            stream.Dispose();
        }
        catch (Exception) { }
        lock (_logos) _logos[key] = bytes;
        return bytes;
    }

    public void Remove(uint id)
    {
        try { UserNotificationListener.Current.RemoveNotification(id); }
        catch (Exception e) { _host.LogError(e); }
        Items = Items.Where(i => i.Id != id).ToList();
        Changed?.Invoke();
    }

    public void Clear()
    {
        try { UserNotificationListener.Current.ClearNotifications(); }
        catch (Exception e) { _host.LogError(e); }
        Items = [];
        Changed?.Invoke();
    }
}
