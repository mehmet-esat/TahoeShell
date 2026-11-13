using System.Globalization;
using System.Text;

namespace TahoeShell.Core.Spotlight;

/// <summary>
/// Spotlight eşleştirme ve sıralama. Karşılaştırma Türkçe harfleri katlayarak yapılır (ı/İ → i, ş → s…),
/// böylece "ayarlar" "Ayarlar"ı, "gorev" "Görev Yöneticisi"ni bulur. Puan 0 = eşleşme yok.
/// </summary>
public static class SearchRules
{
    public const int Exact = 1000, Prefix = 900, WordPrefix = 700, Initials = 600, Keyword = 500, Contains = 400, Fuzzy = 100;

    /// <summary>Küçük harfe çevirir ve aksanları atar (Türkçe dahil).</summary>
    public static string Fold(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char ch in s)
        {
            sb.Append(ch switch
            {
                'İ' or 'I' or 'ı' => 'i',
                'Ş' or 'ş' => 's',
                'Ğ' or 'ğ' => 'g',
                'Ü' or 'ü' => 'u',
                'Ö' or 'ö' => 'o',
                'Ç' or 'ç' => 'c',
                _ => char.ToLowerInvariant(ch),
            });
        }
        string lower = sb.ToString();
        bool ascii = true;
        foreach (char c in lower) if (c > 0x7F) { ascii = false; break; }
        if (ascii) return lower;
        var d = lower.Normalize(NormalizationForm.FormD);
        sb.Clear();
        foreach (char c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }

    /// <summary>Sorgunun ada (ve isteğe bağlı anahtar sözcüklere) uyma puanı; 0 = uymuyor.</summary>
    public static int Score(string query, string name, IReadOnlyList<string>? keywords = null)
    {
        string q = Fold(query.Trim());
        if (q.Length == 0) return 0;
        string n = Fold(name);
        int extra = Math.Min(99, Math.Max(0, n.Length - q.Length));
        if (n == q) return Exact;
        if (n.StartsWith(q, StringComparison.Ordinal)) return Prefix - extra;
        var words = Words(n);
        if (words.Any(w => w.StartsWith(q, StringComparison.Ordinal))) return WordPrefix - extra;
        // Çok sözcüklü sorgu: her sözcük adın bir sözcüğünün başı olmalı ("vis code" → "Visual Studio Code").
        var qWords = Words(q);
        if (qWords.Count > 1 && qWords.All(qw => words.Any(w => w.StartsWith(qw, StringComparison.Ordinal))))
            return WordPrefix - 50;
        if (q.Length >= 2 && words.Count >= q.Length && Initials_(words).StartsWith(q, StringComparison.Ordinal)) return Initials;
        if (keywords != null)
            foreach (var k in keywords)
            {
                string fk = Fold(k);
                if (Words(fk).Any(w => w.StartsWith(q, StringComparison.Ordinal))) return Keyword;
            }
        if (q.Length >= 2 && n.Contains(q, StringComparison.Ordinal)) return Contains;
        if (q.Length >= 3 && IsSubsequence(q, n)) return Fuzzy;
        return 0;
    }

    /// <summary>Puan ve kullanım sayısını birleştirir: sık açılan uygulama aynı eşleşme türünde öne geçer.</summary>
    public static int Rank(int score, int launches) => score == 0 ? 0 : score + Math.Min(200, launches * 20);

    private static List<string> Words(string s)
    {
        var list = new List<string>();
        int start = -1;
        for (int i = 0; i <= s.Length; i++)
        {
            bool sep = i == s.Length || !char.IsLetterOrDigit(s[i]);
            if (!sep && start < 0) start = i;
            else if (sep && start >= 0) { list.Add(s[start..i]); start = -1; }
        }
        return list;
    }

    private static string Initials_(List<string> words) => string.Concat(words.Select(w => w[0]));

    private static bool IsSubsequence(string q, string n)
    {
        int j = 0;
        foreach (char c in n)
            if (j < q.Length && c == q[j]) j++;
        return j == q.Length;
    }
}
