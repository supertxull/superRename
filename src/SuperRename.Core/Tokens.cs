using System.Globalization;
using System.Text.RegularExpressions;

namespace SuperRename.Core;

/// <summary>Datos de un elemento mientras se calcula su nombre nuevo.</summary>
public sealed class TokenContext
{
    public FileItem Item { get; init; }
    /// <summary>Nombre original sin extensión.</summary>
    public string OriginalBase { get; init; } = "";
    /// <summary>Extensión original con el punto (".jpg") o vacía.</summary>
    public string OriginalExt { get; init; } = "";
    /// <summary>Índice del contador (0, 1, 2…) según las opciones de la regla.</summary>
    public Func<Rule, int> CounterIndex { get; init; }
    /// <summary>Dígitos mínimos calculados por "Auto Zero Fill" para una regla (0 = sin ajuste).</summary>
    public Func<Rule, int> AutoDigits { get; init; }
    public EngineOptions Options { get; init; }
    /// <summary>Nombre (sin extensión) tal como va tras las reglas anteriores: etiqueta {actual}.</summary>
    public string CurrentBase { get; set; } = "";
    /// <summary>Regla que se está aplicando (para el contador y la versión de ID3).</summary>
    public Rule Rule { get; set; }
}

/// <summary>
/// Etiquetas de las plantillas: {nombre} {actual} {ext} {n} {n:3} {carpeta} {fecha} {fecha:formato} {creado} {hoy}
/// {exif:fecha} {exif:fecha:formato} {exif:fabricante} {exif:modelo} {exif:software} {exif:f}
/// {artista} {titulo} {album} {artistaalbum} {pista} {pista:2} {genero} {anio} {disco} {comentario}
/// </summary>
public static class Tokens
{
    static readonly Regex TokenRx = new(@"\{([a-zA-ZñÑáéíóú_]+)(?::([^{}]*))?\}", RegexOptions.Compiled);

    public static readonly string[] Lista =
    {
        "{nombre}", "{actual}", "{ext}", "{n}", "{n:3}", "{carpeta}", "{fecha}", "{creado}", "{hoy}",
        "{exif:fecha}", "{exif:fabricante}", "{exif:modelo}", "{exif:software}", "{exif:f}",
        "{artista}", "{titulo}", "{album}", "{artistaalbum}", "{pista:2}", "{genero}", "{anio}", "{disco}", "{comentario}"
    };

    public static bool HasTokens(string text) => !string.IsNullOrEmpty(text) && TokenRx.IsMatch(text);

    public static string Expand(string text, TokenContext c)
    {
        if (string.IsNullOrEmpty(text) || text.IndexOf('{') < 0) return text ?? "";
        return TokenRx.Replace(text, m =>
        {
            string arg = m.Groups[2].Success ? m.Groups[2].Value : null;
            return Resolve(m.Groups[1].Value.ToLowerInvariant(), arg, c) ?? m.Value;
        });
    }

    static string Resolve(string name, string arg, TokenContext c)
    {
        var item = c.Item;
        switch (name)
        {
            case "nombre": return c.OriginalBase;
            case "actual": return c.CurrentBase;
            case "ext": return c.OriginalExt;
            case "n":
            case "contador":
            {
                var r = c.Rule ?? new Rule();
                long value = r.ContadorInicio + (long)r.ContadorPaso * (c.CounterIndex?.Invoke(r) ?? 0);
                int digits = int.TryParse(arg, out var d) ? d : Math.Max(r.ContadorDigitos, c.AutoDigits?.Invoke(r) ?? 0);
                return Pad(value, digits);
            }
            case "carpeta": return Path.GetFileName(PathUtil.Normalize(item.Directory)) ?? "";
            case "fecha":
            case "modificado": return FormatDate(item.Modified, arg, c);
            case "creado": return FormatDate(item.Created, arg, c);
            case "hoy": return FormatDate(DateTime.Now, arg, c);
            case "exif": return ResolveExif(arg, c);
            case "artista": return Audio(c).Artista;
            case "titulo":
            case "título": return Audio(c).Titulo;
            case "album":
            case "álbum": return Audio(c).Album;
            case "artistaalbum": return Audio(c).ArtistaAlbum;
            case "genero":
            case "género": return Audio(c).Genero;
            case "comentario": return Audio(c).Comentario;
            case "pista": { var a = Audio(c); return a.Pista == 0 ? "" : Pad(a.Pista, ParseDigits(arg)); }
            case "anio":
            case "año": { var a = Audio(c); return a.Anio == 0 ? "" : a.Anio.ToString(CultureInfo.InvariantCulture); }
            case "disco": { var a = Audio(c); return a.Disco == 0 ? "" : Pad(a.Disco, ParseDigits(arg)); }
            default: return null;
        }
    }

    static AudioInfo Audio(TokenContext c) => MetadataCache.Audio(c.Item.FullPath, c.Rule?.UsarId3v1 ?? false);

    static string ResolveExif(string arg, TokenContext c)
    {
        string sub = arg ?? "fecha", fmt = null;
        int colon = sub.IndexOf(':');
        if (colon >= 0)
        {
            fmt = sub.Substring(colon + 1);
            sub = sub.Substring(0, colon);
        }
        var e = MetadataCache.Exif(c.Item.FullPath);
        switch (sub.ToLowerInvariant())
        {
            case "fecha": return e.Fecha.HasValue ? FormatDate(e.Fecha.Value, fmt, c) : "";
            case "fabricante": return e.Fabricante;
            case "modelo": return e.Modelo;
            case "software": return e.Software;
            case "f": return e.NumeroF;
            default:
                // {exif:yyyyMMdd} se interpreta como fecha con ese formato.
                return e.Fecha.HasValue ? FormatDate(e.Fecha.Value, arg, c) : "";
        }
    }

    static int ParseDigits(string arg) => int.TryParse(arg, out var d) ? d : 1;

    public static string Pad(long value, int digits)
    {
        digits = Math.Clamp(digits, 1, 18);
        return value < 0
            ? "-" + (-value).ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0')
            : value.ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0');
    }

    static string FormatDate(DateTime d, string fmt, TokenContext c)
    {
        if (string.IsNullOrEmpty(fmt)) fmt = c.Options?.FormatoFecha;
        if (string.IsNullOrEmpty(fmt)) fmt = "yyyy-MM-dd";
        try { return d.ToString(fmt, TextUtil.Es); }
        catch (FormatException) { return ""; }
    }
}
