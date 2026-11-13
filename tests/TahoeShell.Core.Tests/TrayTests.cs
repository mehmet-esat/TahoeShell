using System.Buffers.Binary;
using TahoeShell.Core.Tray;

namespace TahoeShell.Core.Tests;

public class TrayTests
{
    // SHELLTRAYDATA: imza, komut, NOTIFYICONDATA32 (spike'ta görülen boyut 1484).
    private static byte[] Data(TrayCommand cmd, uint hwnd, uint uid, TrayFlags flags, uint cb = 0x8001, uint icon = 0,
        string tip = "", uint state = 0, uint stateMask = 0, uint version = 0, Guid guid = default, int size = 1484)
    {
        var b = new byte[size];
        var s = b.AsSpan();
        BinaryPrimitives.WriteInt32LittleEndian(s, TrayMessage.Signature);
        BinaryPrimitives.WriteUInt32LittleEndian(s[4..], (uint)cmd);
        var n = s[8..];
        BinaryPrimitives.WriteUInt32LittleEndian(n, (uint)Math.Min(size - 8, 956));
        BinaryPrimitives.WriteUInt32LittleEndian(n[4..], hwnd);
        BinaryPrimitives.WriteUInt32LittleEndian(n[8..], uid);
        BinaryPrimitives.WriteUInt32LittleEndian(n[12..], (uint)flags);
        BinaryPrimitives.WriteUInt32LittleEndian(n[16..], cb);
        BinaryPrimitives.WriteUInt32LittleEndian(n[20..], icon);
        for (int i = 0; i < tip.Length; i++) BinaryPrimitives.WriteUInt16LittleEndian(n[(24 + 2 * i)..], tip[i]);
        if (size >= 8 + 288)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(n[280..], state);
            BinaryPrimitives.WriteUInt32LittleEndian(n[284..], stateMask);
        }
        if (size >= 8 + 804) BinaryPrimitives.WriteUInt32LittleEndian(n[800..], version);
        if (size >= 8 + 952) guid.TryWriteBytes(n[936..]);
        return b;
    }

    private static TrayMessage Parse(byte[] d)
    {
        Assert.True(TrayMessage.TryParse(d, out var m));
        return m;
    }

    [Fact]
    public void Parses_fields_at_spike_offsets()
    {
        var g = Guid.NewGuid();
        var m = Parse(Data(TrayCommand.Add, 0x1234, 7, TrayFlags.Message | TrayFlags.Icon | TrayFlags.Tip | TrayFlags.Guid,
            cb: 0x401, icon: 0xABC, tip: "Steam", version: 4, guid: g));
        Assert.Equal(TrayCommand.Add, m.Command);
        Assert.Equal(0x1234u, m.Hwnd);
        Assert.Equal(7u, m.Uid);
        Assert.Equal(0x401u, m.CallbackMessage);
        Assert.Equal(0xABCu, m.IconHandle);
        Assert.Equal("Steam", m.Tip);
        Assert.Equal(4u, m.Version);
        Assert.Equal(g, m.Guid);
    }

    [Fact]
    public void Rejects_wrong_signature_and_short_data()
    {
        var d = Data(TrayCommand.Add, 1, 1, TrayFlags.Icon);
        d[0] ^= 0xFF;
        Assert.False(TrayMessage.TryParse(d, out _));
        Assert.False(TrayMessage.TryParse(new byte[20], out _));
    }

    [Fact]
    public void Old_small_struct_parses_without_version_or_guid()
    {
        var m = Parse(Data(TrayCommand.Add, 1, 2, TrayFlags.Icon | TrayFlags.Tip, tip: "Eski", size: 8 + 88));
        Assert.Equal("Eski", m.Tip);
        Assert.Equal(0u, m.Version);
        Assert.Equal(Guid.Empty, m.Guid);
    }

    [Fact]
    public void Guid_is_ignored_without_guid_flag()
    {
        var m = Parse(Data(TrayCommand.Add, 1, 2, TrayFlags.Icon, guid: Guid.NewGuid()));
        Assert.Equal(Guid.Empty, m.Guid);
    }

    [Fact]
    public void Store_add_modify_delete_and_icon_handoff()
    {
        var s = new TrayIconStore();
        var add = s.Apply(Parse(Data(TrayCommand.Add, 1, 1, TrayFlags.Icon | TrayFlags.Tip | TrayFlags.Message, icon: 5, tip: "A")), 100);
        Assert.True(add.Success);
        Assert.True(add.Changed);
        Assert.Equal(0, add.Released);
        Assert.Equal(100, s.Icons[0].Icon);

        // Aynı kimlikle ikinci ADD başarısız; kopyalanan simge geri verilir.
        var dup = s.Apply(Parse(Data(TrayCommand.Add, 1, 1, TrayFlags.Icon, icon: 6)), 101);
        Assert.False(dup.Success);
        Assert.Equal(101, dup.Released);

        // MODIFY simgeyi değiştirir, eskisi bırakılır; ipucu değişmez (Tip bayrağı yok).
        var mod = s.Apply(Parse(Data(TrayCommand.Modify, 1, 1, TrayFlags.Icon, icon: 7)), 102);
        Assert.True(mod.Success);
        Assert.Equal(100, mod.Released);
        Assert.Equal(102, s.Icons[0].Icon);
        Assert.Equal("A", s.Icons[0].Tip);

        var del = s.Apply(Parse(Data(TrayCommand.Delete, 1, 1, 0)), 0);
        Assert.True(del.Success);
        Assert.Equal(102, del.Released);
        Assert.Empty(s.Icons);
    }

    [Fact]
    public void Modify_of_unknown_icon_fails_and_returns_copy()
    {
        var s = new TrayIconStore();
        var r = s.Apply(Parse(Data(TrayCommand.Modify, 9, 9, TrayFlags.Icon, icon: 1)), 55);
        Assert.False(r.Success);
        Assert.Equal(55, r.Released);
    }

    [Fact]
    public void Guid_identity_matches_even_if_hwnd_differs()
    {
        var g = Guid.NewGuid();
        var s = new TrayIconStore();
        s.Apply(Parse(Data(TrayCommand.Add, 1, 3, TrayFlags.Icon | TrayFlags.Guid, icon: 1, guid: g)), 10);
        var r = s.Apply(Parse(Data(TrayCommand.Delete, 0, 0, TrayFlags.Guid, guid: g)), 0);
        Assert.True(r.Success);
        Assert.Empty(s.Icons);
    }

    [Fact]
    public void Hidden_state_and_version_are_tracked()
    {
        var s = new TrayIconStore();
        s.Apply(Parse(Data(TrayCommand.Add, 1, 1, TrayFlags.Icon | TrayFlags.State, icon: 1, state: 1, stateMask: 1)), 10);
        Assert.True(s.Icons[0].Hidden);
        s.Apply(Parse(Data(TrayCommand.Modify, 1, 1, TrayFlags.State, state: 0, stateMask: 1)), 0);
        Assert.False(s.Icons[0].Hidden);
        s.Apply(Parse(Data(TrayCommand.SetVersion, 1, 1, 0, version: 4)), 0);
        Assert.Equal(4u, s.Icons[0].Version);
    }

    [Fact]
    public void RemoveWhere_returns_released_icons()
    {
        var s = new TrayIconStore();
        s.Apply(Parse(Data(TrayCommand.Add, 1, 1, TrayFlags.Icon, icon: 1)), 10);
        s.Apply(Parse(Data(TrayCommand.Add, 2, 1, TrayFlags.Icon, icon: 1)), 20);
        var released = s.RemoveWhere(i => i.Hwnd == 1);
        Assert.Equal([10], released);
        Assert.Single(s.Icons);
        Assert.Equal([20], s.Clear());
    }

    private static TrayIcon Icon(int n, bool hidden = false, nint icon = 1) =>
        new($"k{n}", (uint)n, 0, 0x400, icon, $"t{n}", hidden, 0, false);

    [Fact]
    public void Layout_newest_left_oldest_right_and_overflow_hides_oldest()
    {
        var icons = Enumerable.Range(1, 9).Select(i => Icon(i)).ToList(); // 1 en eski
        var (shown, more) = TrayLayout.Arrange(icons, expanded: false);
        Assert.True(more);
        Assert.Equal(["k9", "k8", "k7", "k6", "k5", "k4", "k3"], shown.Select(i => i.Key));
        var (all, more2) = TrayLayout.Arrange(icons, expanded: true);
        Assert.True(more2);
        Assert.Equal(9, all.Count);
        Assert.Equal("k1", all[^1].Key);
    }

    [Fact]
    public void Layout_skips_hidden_and_iconless()
    {
        var icons = new List<TrayIcon> { Icon(1, hidden: true), Icon(2, icon: 0), Icon(3) };
        var (shown, more) = TrayLayout.Arrange(icons, expanded: false);
        Assert.False(more);
        Assert.Equal(["k3"], shown.Select(i => i.Key));
    }

    [Fact]
    public void Click_version4_sends_anchor_and_select_or_contextmenu()
    {
        var up = TrayClick.For(4, 0x8001, 3, TrayClick.WM_LBUTTONUP, 100, 20);
        Assert.Equal(2, up.Count);
        Assert.Equal((nuint)(100 | (20 << 16)), up[0].WParam);
        Assert.Equal((nint)(TrayClick.WM_LBUTTONUP | (3 << 16)), up[0].LParam);
        Assert.Equal((nint)(TrayClick.NIN_SELECT | (3 << 16)), up[1].LParam);
        var rup = TrayClick.For(4, 0x8001, 3, TrayClick.WM_RBUTTONUP, 100, 20);
        Assert.Equal((nint)(TrayClick.WM_CONTEXTMENU | (3 << 16)), rup[1].LParam);
        Assert.All(rup, p => Assert.Equal(0x8001u, p.Message));
    }

    [Fact]
    public void Click_old_version_sends_uid_and_mouse_message()
    {
        var p = Assert.Single(TrayClick.For(0, 0x401, 7, TrayClick.WM_LBUTTONDBLCLK, 5, 5));
        Assert.Equal((nuint)7, p.WParam);
        Assert.Equal((nint)TrayClick.WM_LBUTTONDBLCLK, p.LParam);
        Assert.Empty(TrayClick.For(0, 0, 7, TrayClick.WM_LBUTTONUP, 5, 5));
    }
}
