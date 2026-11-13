using System.Globalization;

namespace TahoeShell.Core.Spotlight;

/// <summary>
/// Spotlight hesap makinesi: + - * / (× ÷ x : da olur), ^, %, parantez, tekli eksi. Ondalık ayırıcı virgül ya da
/// nokta. İşlem içermeyen girdi (yalnızca "42") hesap sayılmaz, böylece sayılı uygulama adları aranabilir.
/// </summary>
public static class Calculator
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public static bool TryEvaluate(string input, out double result)
    {
        result = 0;
        string s = input.Trim();
        if (s.Length < 2 || !s.Any(char.IsDigit) || !HasOperator(s)) return false;
        var p = new Parser(s);
        try
        {
            double v = p.ParseExpression();
            p.SkipSpaces();
            if (!p.AtEnd || double.IsNaN(v) || double.IsInfinity(v)) return false;
            result = v;
            return true;
        }
        catch (FormatException) { return false; }
    }

    /// <summary>Sonucu Türkçe biçimde yazar (en fazla 10 ondalık, gereksiz sıfırlar yok).</summary>
    public static string Format(double v)
    {
        if (v != 0 && (Math.Abs(v) >= 1e15 || Math.Abs(v) < 1e-9)) return v.ToString("0.#########E+0", Tr);
        return Math.Round(v, 10).ToString("#,0.##########", Tr);
    }

    private static bool HasOperator(string s)
    {
        for (int k = 1; k < s.Length; k++)
            if ("+-*/×÷^x:".Contains(s[k])) return true;
        return s.EndsWith('%') && s.Length > 1;
    }

    private sealed class Parser(string s)
    {
        private int _i;

        public bool AtEnd => _i >= s.Length;

        public void SkipSpaces() { while (_i < s.Length && s[_i] == ' ') _i++; }

        private char Peek() { SkipSpaces(); return _i < s.Length ? s[_i] : '\0'; }

        public double ParseExpression()
        {
            double v = ParseTerm();
            while (true)
            {
                char c = Peek();
                if (c == '+') { _i++; v += ParseTerm(); }
                else if (c is '-' or '−') { _i++; v -= ParseTerm(); }
                else return v;
            }
        }

        private double ParseTerm()
        {
            double v = ParseFactor();
            while (true)
            {
                char c = Peek();
                if (c is '*' or '×' or 'x') { _i++; v *= ParseFactor(); }
                else if (c is '/' or '÷' or ':') { _i++; v /= ParseFactor(); }
                else return v;
            }
        }

        private double ParseFactor()
        {
            double b = ParseUnary();
            if (Peek() == '^') { _i++; return Math.Pow(b, ParseFactor()); }
            return b;
        }

        private double ParseUnary()
        {
            char c = Peek();
            if (c is '-' or '−') { _i++; return -ParseUnary(); }
            if (c == '+') { _i++; return ParseUnary(); }
            double v = ParsePrimary();
            while (Peek() == '%') { _i++; v /= 100; }
            return v;
        }

        private double ParsePrimary()
        {
            if (Peek() == '(')
            {
                _i++;
                double v = ParseExpression();
                if (Peek() != ')') throw new FormatException();
                _i++;
                return v;
            }
            int start = _i;
            while (_i < s.Length && (char.IsDigit(s[_i]) || s[_i] is '.' or ',')) _i++;
            if (start == _i) throw new FormatException();
            string num = s[start.._i];
            // Son ayırıcı ondalıktır; öncekiler binlik ("1.234,5" → 1234.5).
            int last = Math.Max(num.LastIndexOf('.'), num.LastIndexOf(','));
            if (last >= 0) num = num[..last].Replace(".", "").Replace(",", "") + "." + num[(last + 1)..];
            if (!double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out double r)) throw new FormatException();
            return r;
        }
    }
}
