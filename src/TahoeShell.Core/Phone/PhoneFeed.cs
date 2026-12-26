using System.Text.Json;

namespace TahoeShell.Core.Phone;

public sealed record PhoneNotification(string Key, string App, string Title, string Text, DateTimeOffset Time, string? Icon, bool Urgent = false);

/// <summary>Telefonda çalan arama. <paramref name="Answer"/> ve <paramref name="Decline"/>: buradan yapılabilir mi.</summary>
/// <param name="Text">Telefonun adın altında gösterdiği yazı, çoğu zaman numara.</param>
public sealed record PhoneCall(string Key, string App, string Name, string Text, bool Answer, bool Decline);

/// <param name="State">"waiting", "active", "done", "failed" ya da "cancelled".</param>
/// <param name="Path">Bu bilgisayardaki dosya; alınan dosyada yalnızca bitince.</param>
/// <param name="Reason">Yalnızca "failed" ile: "full", "offline" ya da "failed".</param>
public sealed record PhoneTransfer(string Id, bool Incoming, string Name, string State, long Done, long? Size, string? Path, string? Reason)
{
    public bool Ended => State is not ("waiting" or "active");
}

/// <param name="Arrived">Balonla gösterilecek yeni bildirim.</param>
public readonly record struct PhoneChange(bool Any, PhoneNotification? Arrived = null);

/// <summary>
/// Köprü'nün kanalından (<c>\\.\pipe\kopru-v1</c>, Apple-eco deposunda protocol/README.md) gelen satırlardan telefonun
/// bilinen durumunu kurar. Tek iş parçacığından kullanılır. Anlaşılmayan satır yok sayılır: Köprü daha yeni olabilir.
/// </summary>
public sealed class PhoneFeed
{
    /// <summary>Panele sığan aktarım sayısı.</summary>
    private const int MaxTransfers = 4;

    private readonly List<PhoneTransfer> _transfers = [];
    private readonly List<PhoneCall> _calls = [];
    private List<PhoneNotification> _notifications = [];

    /// <summary>Köprü'nün arka plan programına bağlı mıyız.</summary>
    public bool Running { get; private set; }

    /// <summary>"unpaired", "pairing", "searching", "connected", "needs-repair" ya da "version".</summary>
    public string State { get; private set; } = "";
    public bool Connected => State == "connected";
    public string? Phone { get; private set; }
    public int? Battery { get; private set; }
    public bool Charging { get; private set; }
    public string? Outdated { get; private set; }
    public bool Ringing { get; private set; }

    /// <summary>Eşleştirme kodunun satırları ("1" koyu), yalnızca eşleştirme sürerken.</summary>
    public IReadOnlyList<string>? Qr { get; private set; }

    /// <summary>
    /// Son isteğin hata kodu, ya da "not-told": eşleşme kaldırıldı ama telefonun haberi yok. Başarılı istekte silinir.
    /// </summary>
    public string? Problem { get; private set; }

    /// <summary>En yenisi üstte. Bekleyenlerin hepsi burada; panel yalnızca <see cref="Shown"/> kadarını gösterir.</summary>
    public IReadOnlyList<PhoneTransfer> Transfers => _transfers;

    /// <summary>Önce sürenler, sonra sırası yakın olanlar, sonra bitenler.</summary>
    public IReadOnlyList<PhoneTransfer> Shown =>
    [
        .. _transfers.Where(t => t.State == "active")
            .Concat(_transfers.Where(t => t.State == "waiting").Reverse())
            .Concat(_transfers.Where(t => t.Ended))
            .Take(MaxTransfers),
    ];

    /// <summary>Yeniden gönderilen aktarımın eskisi: yenisi ayrı bir kimlikle gelir, eskisi için olay gelmez.</summary>
    public void Forget(string transfer) => _transfers.RemoveAll(t => t.Id == transfer);

    /// <summary>En yenisi üstte.</summary>
    public IReadOnlyList<PhoneNotification> Notifications => _notifications;

    /// <summary>Çalan aramalar, en yenisi üstte.</summary>
    public IReadOnlyList<PhoneCall> Calls => _calls;

    /// <summary>Kanal kapandı: hiçbir şey bilinmiyor.</summary>
    public void Reset()
    {
        Running = false;
        Problem = null;
        SetState("", null, null, false, null);
        _transfers.Clear();
    }

    public PhoneChange Apply(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var o = document.RootElement;
            if (o.ValueKind != JsonValueKind.Object) return default;
            switch (Text(o, "ev"))
            {
                case null:
                    if (!o.TryGetProperty("ok", out var ok)) return default;
                    string? problem = ok.ValueKind != JsonValueKind.True ? Text(o, "error") ?? "failed"
                        : o.TryGetProperty("told", out var told) && told.ValueKind == JsonValueKind.False ? "not-told" : null;
                    bool changed = problem != Problem;
                    Problem = problem;
                    return new(changed);
                case "state":
                    Running = true;
                    SetState(Text(o, "state") ?? "", Text(o, "phone"), Number(o, "battery") is { } b ? (int)b : null, Flag(o, "charging"), Text(o, "outdated"));
                    return new(true);
                case "pair" when o.TryGetProperty("rows", out var rows):
                    Qr = [.. rows.EnumerateArray().Select(r => r.GetString() ?? "")];
                    return new(true);
                case "file" when Text(o, "xfer") is { } id:
                    var t = new PhoneTransfer(id, Text(o, "dir") == "in", Text(o, "name") ?? "", Text(o, "state") ?? "",
                        Number(o, "done") ?? 0, Number(o, "size"), Text(o, "path"), Text(o, "reason"));
                    int at = _transfers.FindIndex(x => x.Id == id);
                    if (at >= 0) _transfers[at] = t;
                    else _transfers.Insert(0, t);
                    // Süren aktarım, bitmişler yüzünden listeden düşmesin.
                    while (_transfers.Count > MaxTransfers && _transfers.FindLastIndex(x => x.Ended) is >= 0 and var last) _transfers.RemoveAt(last);
                    return new(true);
                case "notifs" when o.TryGetProperty("items", out var items):
                    _notifications = [.. items.EnumerateArray().Select(Notification).OfType<PhoneNotification>()];
                    return new(true);
                case "notif" when o.TryGetProperty("item", out var item) && Notification(item) is { } n:
                    _notifications.RemoveAll(x => x.Key == n.Key);
                    _notifications.Add(n);
                    _notifications = [.. _notifications.OrderByDescending(x => x.Time)];
                    return new(true, Flag(o, "news") ? n : null);
                case "notif.gone" when Text(o, "key") is { } key:
                    return new(_notifications.RemoveAll(x => x.Key == key) > 0);
                case "call" when Text(o, "key") is { } key:
                    _calls.RemoveAll(c => c.Key == key);
                    _calls.Insert(0, new PhoneCall(key, Text(o, "app") ?? "Telefon", Text(o, "name") ?? "", Text(o, "text") ?? "", Flag(o, "answer"), Flag(o, "decline")));
                    return new(true);
                case "call.gone" when Text(o, "key") is { } key:
                    return new(_calls.RemoveAll(c => c.Key == key) > 0);
                case "ring":
                    Ringing = Flag(o, "on");
                    return new(true);
                default:
                    return default;
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            return default;
        }
    }

    private void SetState(string state, string? phone, int? battery, bool charging, string? outdated)
    {
        // Durum değişince eski hata geçersizdir ("telefon bağlı değil"); eşleşme uyarısı, yanıttan sonra gelen durumla silinmesin.
        if (state != State && Problem != "not-told") Problem = null;
        (State, Phone, Battery, Charging, Outdated) = (state, phone, battery, charging, outdated);
        if (state != "pairing") Qr = null;
        if (Connected) return;
        _notifications = [];
        _calls.Clear();
        Ringing = false;
    }

    private static PhoneNotification? Notification(JsonElement o) =>
        Text(o, "key") is { } key && o.TryGetProperty("time", out var time) && time.TryGetDateTimeOffset(out var at)
            ? new PhoneNotification(key, Text(o, "app") ?? "Telefon", Text(o, "title") ?? "", Text(o, "text") ?? "", at, Text(o, "icon"), Flag(o, "urgent"))
            : null;

    private static string? Text(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static long? Number(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long n) ? n : null;

    private static bool Flag(JsonElement o, string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}
