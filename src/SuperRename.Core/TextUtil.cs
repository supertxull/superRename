using System.Globalization;
using System.Net;
using System.Text;

namespace SuperRename.Core;

public static class TextUtil
{
    public static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Cambia mayúsculas/minúsculas. <paramref name="extraLetters"/> son caracteres que cuentan como parte de una palabra (p. ej. el apóstrofo).</summary>
    public static string ChangeCase(string s, CaseMode mode, string extraLetters)
    {
        if (string.IsNullOrEmpty(s)) return s ?? "";
        switch (mode)
        {
            case CaseMode.Mayusculas:
                return s.ToUpper(Es);
            case CaseMode.Minusculas:
                return s.ToLower(Es);
            case CaseMode.Frase:
            {
                var lower = s.ToLower(Es);
                for (int i = 0; i < lower.Length; i++)
                {
                    if (char.IsLetter(lower[i]))
                        return lower.Substring(0, i) + char.ToUpper(lower[i], Es) + lower.Substring(i + 1);
                }
                return lower;
            }
            case CaseMode.Capitalizar:
            {
                var sb = new StringBuilder(s.Length);
                bool inWord = false;
                foreach (char c in s)
                {
                    bool wordChar = char.IsLetterOrDigit(c) || (extraLetters != null && extraLetters.IndexOf(c) >= 0);
                    if (!wordChar)
                    {
                        sb.Append(c);
                        inWord = false;
                    }
                    else if (!inWord)
                    {
                        sb.Append(char.ToUpper(c, Es));
                        inWord = true;
                    }
                    else
                    {
                        sb.Append(char.ToLower(c, Es));
                    }
                }
                return sb.ToString();
            }
            default:
                return s;
        }
    }

    public static string Codec(string s, CodecMode mode)
    {
        if (string.IsNullOrEmpty(s)) return s ?? "";
        return mode switch
        {
            CodecMode.HtmlDecode => WebUtility.HtmlDecode(s),
            CodecMode.HtmlEncode => WebUtility.HtmlEncode(s),
            // HTTP: formularios web, donde el espacio es "+".
            CodecMode.HttpDecode => WebUtility.UrlDecode(s),
            CodecMode.HttpEncode => WebUtility.UrlEncode(s),
            // URL: el espacio es "%20" y "+" se conserva.
            CodecMode.UrlDecode => SafeUnescape(s),
            CodecMode.UrlEncode => Uri.EscapeDataString(s),
            _ => s
        };
    }

    static string SafeUnescape(string s)
    {
        try { return Uri.UnescapeDataString(s); }
        catch { return s; }
    }

    public static string RemoveAccents(string s)
    {
        if (string.IsNullOrEmpty(s)) return s ?? "";
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
        {
            if (c == 'ñ' || c == 'Ñ') { sb.Append(c); continue; }
            foreach (char d in c.ToString().Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(d) != UnicodeCategory.NonSpacingMark) sb.Append(d);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}

/// <summary>Orden "natural": "foto 2" va antes que "foto 10". No distingue mayúsculas.</summary>
public sealed class NaturalComparer : IComparer<string>
{
    public static readonly NaturalComparer Instance = new();

    public int Compare(string a, string b)
    {
        a ??= "";
        b ??= "";
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
            {
                int si = i, sj = j;
                while (si < a.Length && a[si] == '0') si++;
                while (sj < b.Length && b[sj] == '0') sj++;
                int ei = si, ej = sj;
                while (ei < a.Length && char.IsDigit(a[ei])) ei++;
                while (ej < b.Length && char.IsDigit(b[ej])) ej++;
                int lenA = ei - si, lenB = ej - sj;
                if (lenA != lenB) return lenA.CompareTo(lenB);
                int c = string.CompareOrdinal(a, si, b, sj, lenA);
                if (c != 0) return c;
                // Mismo valor: el que tenga menos ceros a la izquierda va primero.
                int za = si - i, zb = sj - j;
                if (za != zb) return za.CompareTo(zb);
                i = ei;
                j = ej;
            }
            else
            {
                int c = string.Compare(a, i, b, j, 1, TextUtil.Es, CompareOptions.IgnoreCase);
                if (c != 0) return c;
                i++;
                j++;
            }
        }
        return (a.Length - i).CompareTo(b.Length - j);
    }
}
