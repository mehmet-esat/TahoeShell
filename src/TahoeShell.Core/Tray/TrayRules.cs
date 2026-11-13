using System.Buffers.Binary;

namespace TahoeShell.Core.Tray;

/// <summary>Shell_NotifyIcon komutu (NIM_*).</summary>
public enum TrayCommand : uint { Add = 0, Modify = 1, Delete = 2, SetFocus = 3, SetVersion = 4 }

/// <summary>NOTIFYICONDATA uFlags (NIF_*).</summary>
[Flags]
public enum TrayFlags : uint
{
    Message = 0x1, Icon = 0x2, Tip = 0x4, State = 0x8, Info = 0x10, Guid = 0x20, RealTime = 0x40, ShowTip = 0x80,
}

/// <summary>
/// Shell_NotifyIcon'un tepsi penceresine WM_COPYDATA (dwData 1) ile gönderdiği SHELLTRAYDATA: imza, komut ve
/// NOTIFYICONDATA'nın 32 bit tutamaçlı biçimi. Ofsetler 1b-2 spike'ında (build 26300) doğrulandı.
/// </summary>
public readonly record struct TrayMessage(TrayCommand Command, uint Hwnd, uint Uid, TrayFlags Flags, uint CallbackMessage,
    uint IconHandle, string Tip, uint State, uint StateMask, uint Version, Guid Guid)
{
    public const int Signature = 0x34753423;
    private const int Header = 8, TipOffset = 24, TipChars = 128, StateOffset = 280, VersionOffset = 800, GuidOffset = 936;
    public const uint StateHidden = 0x1;

    public static bool TryParse(ReadOnlySpan<byte> data, out TrayMessage message)
    {
        message = default;
        if (data.Length < Header + TipOffset || BinaryPrimitives.ReadInt32LittleEndian(data) != Signature) return false;
        var n = data[Header..];
        uint cbSize = BinaryPrimitives.ReadUInt32LittleEndian(n);
        int avail = cbSize >= TipOffset ? (int)Math.Min(cbSize, (uint)n.Length) : n.Length;
        n = n[..avail];
        var flags = (TrayFlags)U(n, 12);

        string tip = "";
        if ((flags & TrayFlags.Tip) != 0 && n.Length > TipOffset)
        {
            var raw = n[TipOffset..Math.Min(n.Length, TipOffset + 2 * TipChars)];
            var chars = new char[raw.Length / 2];
            int len = 0;
            for (; len < chars.Length; len++)
            {
                char c = (char)BinaryPrimitives.ReadUInt16LittleEndian(raw[(2 * len)..]);
                if (c == '\0') break;
                chars[len] = c;
            }
            tip = new string(chars, 0, len).Trim();
        }
        Guid guid = (flags & TrayFlags.Guid) != 0 && n.Length >= GuidOffset + 16 ? new Guid(n.Slice(GuidOffset, 16)) : Guid.Empty;
        message = new TrayMessage((TrayCommand)BinaryPrimitives.ReadUInt32LittleEndian(data[4..]), U(n, 4), U(n, 8), flags, U(n, 16), U(n, 20),
            tip, U(n, StateOffset), U(n, StateOffset + 4), U(n, VersionOffset), guid);
        return true;
    }

    private static uint U(ReadOnlySpan<byte> n, int o) => o + 4 <= n.Length ? BinaryPrimitives.ReadUInt32LittleEndian(n[o..]) : 0;

    /// <summary>Kimlik: GUID varsa GUID, yoksa (hWnd, uID).</summary>
    public string Key => Guid != Guid.Empty ? "g:" + Guid.ToString("N") : $"w:{Hwnd:X}:{Uid}";
}

/// <summary>Kabuktaki bir tepsi simgesi. <see cref="Icon"/> kabuğun kendi kopyası (CopyIcon), sahibi depo.</summary>
public sealed record TrayIcon(string Key, uint Hwnd, uint Uid, uint CallbackMessage, nint Icon, string Tip, bool Hidden,
    uint Version, bool ShowTip);

/// <param name="Released">Çağıranın yok etmesi gereken simge tutamacı (yoksa 0).</param>
public readonly record struct TrayResult(bool Success, bool Changed, nint Released);

/// <summary>Shell_NotifyIcon komutlarını Explorer'ın kurallarıyla uygular; kayıt sırasını korur (en eski başta).</summary>
public sealed class TrayIconStore
{
    private readonly List<TrayIcon> _icons = [];

    public IReadOnlyList<TrayIcon> Icons => _icons;

    /// <param name="copiedIcon">Mesajda simge varsa kabuğun kopyası; kullanılmazsa sonuçta geri verilir.</param>
    public TrayResult Apply(in TrayMessage m, nint copiedIcon)
    {
        string key = m.Key;
        int i = _icons.FindIndex(x => x.Key == key);
        bool hasIcon = (m.Flags & TrayFlags.Icon) != 0;
        nint unused = hasIcon ? copiedIcon : 0;
        switch (m.Command)
        {
            case TrayCommand.Add:
                if (i >= 0) return new(false, false, unused);
                _icons.Add(new TrayIcon(key, m.Hwnd, m.Uid,
                    (m.Flags & TrayFlags.Message) != 0 ? m.CallbackMessage : 0,
                    hasIcon ? copiedIcon : 0,
                    (m.Flags & TrayFlags.Tip) != 0 ? m.Tip : "",
                    (m.Flags & TrayFlags.State) != 0 && (m.State & m.StateMask & TrayMessage.StateHidden) != 0,
                    0, (m.Flags & TrayFlags.ShowTip) != 0));
                return new(true, true, 0);

            case TrayCommand.Modify:
            {
                if (i < 0) return new(false, false, unused);
                var old = _icons[i];
                var n = old;
                if ((m.Flags & TrayFlags.Message) != 0) n = n with { CallbackMessage = m.CallbackMessage };
                if (hasIcon) n = n with { Icon = copiedIcon };
                if ((m.Flags & TrayFlags.Tip) != 0) n = n with { Tip = m.Tip };
                if ((m.Flags & TrayFlags.State) != 0 && (m.StateMask & TrayMessage.StateHidden) != 0)
                    n = n with { Hidden = (m.State & TrayMessage.StateHidden) != 0 };
                n = n with { ShowTip = (m.Flags & TrayFlags.ShowTip) != 0 || (old.ShowTip && (m.Flags & TrayFlags.Tip) == 0) };
                if (m.Hwnd != 0) n = n with { Hwnd = m.Hwnd };
                _icons[i] = n;
                return new(true, n != old, hasIcon ? old.Icon : 0);
            }

            case TrayCommand.Delete:
            {
                if (i < 0) return new(false, false, unused);
                nint released = _icons[i].Icon;
                _icons.RemoveAt(i);
                return new(true, true, released);
            }

            case TrayCommand.SetVersion:
                if (i < 0) return new(false, false, unused);
                _icons[i] = _icons[i] with { Version = m.Version };
                return new(true, false, unused);

            default:
                return new(i >= 0, false, unused);
        }
    }

    /// <summary>Koşulu sağlayan simgeleri siler (ör. sahibi pencere yok olmuş); bırakılacak tutamaçları döner.</summary>
    public List<nint> RemoveWhere(Func<TrayIcon, bool> predicate)
    {
        var released = new List<nint>();
        for (int i = _icons.Count - 1; i >= 0; i--)
        {
            if (!predicate(_icons[i])) continue;
            if (_icons[i].Icon != 0) released.Insert(0, _icons[i].Icon);
            _icons.RemoveAt(i);
        }
        return released;
    }

    public List<nint> Clear() => RemoveWhere(_ => true);
}

/// <summary>Menü çubuğundaki dizilim: yeni simgeler solda, en eski en sağda; fazlası "»" ile.</summary>
public static class TrayLayout
{
    public const int MaxVisible = 7;

    /// <returns>Soldan sağa gösterilecek simgeler ve "»" gerekip gerekmediği.</returns>
    public static (IReadOnlyList<TrayIcon> Shown, bool HasMore) Arrange(IReadOnlyList<TrayIcon> icons, bool expanded)
    {
        var visible = icons.Where(i => !i.Hidden && i.Icon != 0).Reverse().ToList(); // en yeni başta
        bool more = visible.Count > MaxVisible;
        if (more && !expanded) visible = visible.Take(MaxVisible).ToList();
        return (visible, more);
    }
}

public readonly record struct TrayPost(uint Message, nuint WParam, nint LParam);

/// <summary>Bir fare olayının uygulamanın geri çağırma mesajına çevrilmesi (NOTIFYICON_VERSION_4 ve öncesi).</summary>
public static class TrayClick
{
    public const uint WM_CONTEXTMENU = 0x007B, WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202,
        WM_LBUTTONDBLCLK = 0x0203, WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205, NIN_SELECT = 0x0400;

    public static IReadOnlyList<TrayPost> For(uint version, uint callbackMessage, uint uid, uint mouseMsg, int x, int y)
    {
        if (callbackMessage == 0) return [];
        if (version < 4) return [new TrayPost(callbackMessage, uid, (nint)mouseMsg)];
        nuint w = (nuint)(uint)((ushort)x | ((ushort)y << 16));
        nint L(uint msg) => (nint)(uint)((ushort)msg | ((ushort)uid << 16));
        var list = new List<TrayPost> { new(callbackMessage, w, L(mouseMsg)) };
        if (mouseMsg == WM_LBUTTONUP) list.Add(new(callbackMessage, w, L(NIN_SELECT)));
        if (mouseMsg == WM_RBUTTONUP) list.Add(new(callbackMessage, w, L(WM_CONTEXTMENU)));
        return list;
    }
}
