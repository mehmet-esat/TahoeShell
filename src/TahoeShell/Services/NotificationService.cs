using TahoeShell.Core.Phone;
using TahoeShell.Hosting;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace TahoeShell.Services;

internal sealed record NotificationItem(uint Id, string App, string? Aumid, string Title, string Body, DateTimeOffset Time, byte[]? Logo)
{
    /// <summary>Telefondan geldiyse oradaki anahtarı.</summary>
    public string? PhoneKey { get; init; }

    /// <summary>Alarm, hatırlatma ya da etkinlik.</summary>
    public bool Urgent { get; init; }

    /// <summary>Balonları aynı yerde biriken bildirimler.</summary>
    public string Group => (PhoneKey is null ? "w:" : "p:") + (Aumid ?? App);
}

/// <summary>
/// Windows bildirimleri ve bağlı telefonunkiler tek listede. Windows'unkiler (UserNotificationListener; paketsiz uygulamada da çalıştığı 2026-11-14'te denendi).
/// Yalnızca bildirim merkezi açılınca okunur (yoklama yok). Erişim yoksa <see cref="Allowed"/> false, merkez
/// Windows'un bildirim ayarını açan bir satır gösterir. <see cref="Changed"/> UI iş parçacığında.
/// </summary>
internal sealed class NotificationService
{
    private readonly ShellHost _host;
    private readonly Dictionary<string, byte[]?> _logos = [];
    private readonly PhoneService _phone;
    private IReadOnlyList<NotificationItem> _windows = [], _fromPhone = [];
    private int _loading;

    public bool Allowed { get; private set; } = true;
    /// <summary>En az bir kez okundu mu (balonlar ilk okumada var olanları yeni saymasın).</summary>
    public bool Loaded { get; private set; }
    public IReadOnlyList<NotificationItem> Items { get; private set; } = [];

    /// <summary>Telefonun yeni bildirimi; yoklamayı beklemez.</summary>
    public event Action<NotificationItem>? PhoneArrived;
    public event Action? Changed;

    public NotificationService(ShellHost host, PhoneService phone)
    {
        _host = host;
        _phone = phone;
        phone.Changed += OnPhoneChanged;
        phone.Arrived += n => PhoneArrived?.Invoke(FromPhone(n));
        OnPhoneChanged();
    }

    private IReadOnlyList<PhoneNotification> _shownPhone = [];

    private void OnPhoneChanged()
    {
        if (_shownPhone.SequenceEqual(_phone.Feed.Notifications)) return; // pil ya da aktarım değişti
        _shownPhone = [.. _phone.Feed.Notifications];
        _fromPhone = [.. _shownPhone.Select(FromPhone)];
        Merge();
    }

    private void Merge()
    {
        Items = _fromPhone.Count == 0 ? _windows : [.. _windows.Concat(_fromPhone).OrderByDescending(i => i.Time)];
        Changed?.Invoke();
    }

    private NotificationItem FromPhone(PhoneNotification n) =>
        new(0, n.App, null, n.Title.Length > 0 ? n.Title : n.App, n.Text, n.Time, PhoneLogo(n.Icon)) { PhoneKey = n.Key, Urgent = n.Urgent };

    private byte[]? PhoneLogo(string? path)
    {
        if (path is null) return null;
        lock (_logos) if (_logos.TryGetValue(path, out var cached)) return cached;
        byte[]? bytes = null;
        try { bytes = File.ReadAllBytes(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        lock (_logos) _logos[path] = bytes;
        return bytes;
    }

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
                    _host.Post(() => { Allowed = false; _windows = []; Merge(); });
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
                    bool same = Allowed && _windows.Count == list.Count && _windows.Select(i => i.Id).SequenceEqual(list.Select(i => i.Id));
                    Allowed = true;
                    Loaded = true;
                    if (same) return;
                    _windows = list;
                    Merge();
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

    public void Remove(NotificationItem item)
    {
        if (item.PhoneKey is { } key)
        {
            _phone.Dismiss(key); // telefon kapatınca listeden de kalkar
            return;
        }
        try { UserNotificationListener.Current.RemoveNotification(item.Id); }
        catch (Exception e) { _host.LogError(e); }
        _windows = _windows.Where(i => i.Id != item.Id).ToList();
        Merge();
    }

    public void Clear()
    {
        try { UserNotificationListener.Current.ClearNotifications(); }
        catch (Exception e) { _host.LogError(e); }
        _windows = [];
        Merge();
        if (_fromPhone.Count > 0) _phone.ClearNotifications();
    }
}
