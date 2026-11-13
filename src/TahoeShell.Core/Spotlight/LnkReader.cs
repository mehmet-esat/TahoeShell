using System.Text;

namespace TahoeShell.Core.Spotlight;

/// <summary>
/// .lnk kısayolundan hedef yolu okur (MS-SHLLINK: LinkInfo yerel yolu, yoksa ortam değişkenli hedef bloğu).
/// COM (IShellLink) gerektirmez; MSI "reklamlı" kısayolların hedefi yoktur → null.
/// </summary>
public static class LnkReader
{
    private const uint HasIdList = 0x1, HasLinkInfo = 0x2, IsUnicode = 0x80;
    private const uint EnvBlockSig = 0xA0000001;

    public static string? ReadTarget(string path)
    {
        try { return Parse(File.ReadAllBytes(path)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException) { return null; }
    }

    public static string? Parse(ReadOnlySpan<byte> b)
    {
        if (b.Length < 0x4C || BitConverter.ToUInt32(b[..4]) != 0x4C) return null;
        uint flags = BitConverter.ToUInt32(b.Slice(20, 4));
        int pos = 0x4C;
        if ((flags & HasIdList) != 0) pos += 2 + BitConverter.ToUInt16(b.Slice(pos, 2));
        string? local = null;
        if ((flags & HasLinkInfo) != 0)
        {
            int start = pos;
            int size = (int)BitConverter.ToUInt32(b.Slice(start, 4));
            int headerSize = (int)BitConverter.ToUInt32(b.Slice(start + 4, 4));
            uint infoFlags = BitConverter.ToUInt32(b.Slice(start + 8, 4));
            if ((infoFlags & 1) != 0)
            {
                if (headerSize >= 0x24)
                {
                    int baseU = (int)BitConverter.ToUInt32(b.Slice(start + 0x1C, 4));
                    int suffixU = (int)BitConverter.ToUInt32(b.Slice(start + 0x20, 4));
                    local = Utf16Z(b, start + baseU) + (suffixU > 0 ? Utf16Z(b, start + suffixU) : "");
                }
                else
                {
                    int baseA = (int)BitConverter.ToUInt32(b.Slice(start + 0x10, 4));
                    int suffixA = (int)BitConverter.ToUInt32(b.Slice(start + 0x18, 4));
                    local = AnsiZ(b, start + baseA) + (suffixA > 0 ? AnsiZ(b, start + suffixA) : "");
                }
            }
            pos = start + size;
        }
        if (!string.IsNullOrEmpty(local)) return local;

        // StringData (ad, göreli yol, çalışma klasörü, argümanlar, simge) atlanır.
        bool unicode = (flags & IsUnicode) != 0;
        for (uint bit = 0x4; bit <= 0x40; bit <<= 1)
            if ((flags & bit) != 0)
            {
                int count = BitConverter.ToUInt16(b.Slice(pos, 2));
                pos += 2 + count * (unicode ? 2 : 1);
            }

        // ExtraData: ortam değişkenli hedef ("%ProgramFiles%\…\app.exe").
        while (pos + 8 <= b.Length)
        {
            int blockSize = (int)BitConverter.ToUInt32(b.Slice(pos, 4));
            if (blockSize < 8) break;
            if (BitConverter.ToUInt32(b.Slice(pos + 4, 4)) == EnvBlockSig && blockSize >= 8 + 260 + 520)
            {
                string target = Utf16Z(b, pos + 8 + 260);
                if (target.Length == 0) target = AnsiZ(b, pos + 8);
                return target.Length == 0 ? null : Environment.ExpandEnvironmentVariables(target);
            }
            pos += blockSize;
        }
        return null;
    }

    private static string Utf16Z(ReadOnlySpan<byte> b, int at)
    {
        int end = at;
        while (end + 1 < b.Length && (b[end] != 0 || b[end + 1] != 0)) end += 2;
        return Encoding.Unicode.GetString(b[at..end]);
    }

    private static string AnsiZ(ReadOnlySpan<byte> b, int at)
    {
        int end = at;
        while (end < b.Length && b[end] != 0) end++;
        return Encoding.Latin1.GetString(b[at..end]);
    }
}
