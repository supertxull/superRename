using System.Text.RegularExpressions;

namespace SuperRename.Core;

/// <summary>Imagen incrustada (carátula).</summary>
public sealed class PictureData
{
    public byte[] Data { get; set; }
    public string MimeType { get; set; } = "image/jpeg";
    public int Type { get; set; } = (int)TagLib.PictureType.FrontCover;
    public string Description { get; set; } = "";
}

/// <summary>Campos de etiqueta de un archivo de audio.</summary>
public sealed class TagData
{
    public string Titulo { get; set; } = "";
    public string Artista { get; set; } = "";
    public string Album { get; set; } = "";
    public string ArtistaAlbum { get; set; } = "";
    public string Genero { get; set; } = "";
    public string Comentario { get; set; } = "";
    public string Compositor { get; set; } = "";
    public uint Anio { get; set; }
    public uint Pista { get; set; }
    public uint TotalPistas { get; set; }
    public uint Disco { get; set; }
    public uint TotalDiscos { get; set; }
    public List<PictureData> Imagenes { get; set; } = new();
    /// <summary>Tipos de etiqueta presentes (p. ej. "ID3v2.4, ID3v1"). Solo informativo.</summary>
    public string Formato { get; set; } = "";
}

/// <summary>
/// Cambios que se aplican a uno o varios archivos. Un campo null no se toca;
/// una cadena vacía (o 0) lo borra.
/// </summary>
public sealed class TagEdit
{
    public string Titulo { get; set; }
    public string Artista { get; set; }
    public string Album { get; set; }
    public string ArtistaAlbum { get; set; }
    public string Genero { get; set; }
    public string Comentario { get; set; }
    public string Compositor { get; set; }
    public uint? Anio { get; set; }
    public uint? Pista { get; set; }
    public uint? TotalPistas { get; set; }
    public uint? Disco { get; set; }
    public uint? TotalDiscos { get; set; }
    /// <summary>Nueva carátula (sustituye las imágenes de portada). Null = no cambiar.</summary>
    public PictureData NuevaCaratula { get; set; }
    public bool QuitarImagenes { get; set; }

    public bool IsEmpty =>
        Titulo == null && Artista == null && Album == null && ArtistaAlbum == null && Genero == null &&
        Comentario == null && Compositor == null && Anio == null && Pista == null && TotalPistas == null &&
        Disco == null && TotalDiscos == null && NuevaCaratula == null && !QuitarImagenes;
}

public static class TagService
{
    public static bool CanEdit(string path) => MetadataCache.IsAudio(path);

    public static TagData Read(string path)
    {
        using var f = TagLib.File.Create(path);
        var t = f.Tag;
        var data = new TagData
        {
            Titulo = t.Title ?? "",
            Artista = Join(t.Performers),
            Album = t.Album ?? "",
            ArtistaAlbum = Join(t.AlbumArtists),
            Genero = Join(t.Genres),
            Comentario = t.Comment ?? "",
            Compositor = Join(t.Composers),
            Anio = t.Year,
            Pista = t.Track,
            TotalPistas = t.TrackCount,
            Disco = t.Disc,
            TotalDiscos = t.DiscCount,
            Formato = DescribeFormat(f)
        };
        foreach (var p in t.Pictures ?? Array.Empty<TagLib.IPicture>())
        {
            if (p?.Data == null) continue;
            data.Imagenes.Add(new PictureData
            {
                Data = p.Data.Data,
                MimeType = string.IsNullOrEmpty(p.MimeType) ? "image/jpeg" : p.MimeType,
                Type = (int)p.Type,
                Description = p.Description ?? ""
            });
        }
        return data;
    }

    static string DescribeFormat(TagLib.File f)
    {
        var parts = new List<string>();
        // TagLib crea en memoria ID3v1/ID3v2 vacías en los MP3 al abrirlos: se mira lo que hay en disco.
        var onDisk = f.TagTypesOnDisk;
        bool Has(TagLib.TagTypes t) => (onDisk & t) != 0;
        if (Has(TagLib.TagTypes.Id3v2)) parts.Add(f.GetTag(TagLib.TagTypes.Id3v2, false) is TagLib.Id3v2.Tag v2 ? "ID3v2." + v2.Version : "ID3v2");
        if (Has(TagLib.TagTypes.Id3v1)) parts.Add("ID3v1");
        if (Has(TagLib.TagTypes.Xiph)) parts.Add("Vorbis");
        if (Has(TagLib.TagTypes.Apple)) parts.Add("MP4");
        if (Has(TagLib.TagTypes.Ape)) parts.Add("APE");
        if (Has(TagLib.TagTypes.Asf)) parts.Add("WMA");
        return parts.Count == 0 ? "Sin etiquetas" : string.Join(", ", parts);
    }

    /// <summary>Aplica los cambios a un archivo.</summary>
    public static void Write(string path, TagEdit e)
    {
        using var f = TagLib.File.Create(path);
        EnsureTag(f);
        var t = f.Tag;
        if (e.Titulo != null) t.Title = NullIfEmpty(e.Titulo);
        if (e.Artista != null) t.Performers = Split(e.Artista);
        if (e.Album != null) t.Album = NullIfEmpty(e.Album);
        if (e.ArtistaAlbum != null) t.AlbumArtists = Split(e.ArtistaAlbum);
        if (e.Genero != null) t.Genres = Split(e.Genero);
        if (e.Comentario != null) t.Comment = NullIfEmpty(e.Comentario);
        if (e.Compositor != null) t.Composers = Split(e.Compositor);
        if (e.Anio.HasValue) t.Year = e.Anio.Value;
        if (e.Pista.HasValue) t.Track = e.Pista.Value;
        if (e.TotalPistas.HasValue) t.TrackCount = e.TotalPistas.Value;
        if (e.Disco.HasValue) t.Disc = e.Disco.Value;
        if (e.TotalDiscos.HasValue) t.DiscCount = e.TotalDiscos.Value;

        if (e.QuitarImagenes)
        {
            t.Pictures = Array.Empty<TagLib.IPicture>();
        }
        else if (e.NuevaCaratula?.Data != null)
        {
            // Se conservan las imágenes que no son portada (contraportada, artista…).
            var others = (t.Pictures ?? Array.Empty<TagLib.IPicture>()).Where(p => p.Type != TagLib.PictureType.FrontCover).ToList();
            others.Insert(0, ToPicture(e.NuevaCaratula));
            t.Pictures = others.ToArray();
        }
        f.Save();
        MetadataCache.Forget(path);
    }

    /// <summary>Restaura todas las etiquetas a como estaban (deshacer).</summary>
    public static void Restore(string path, TagData d)
    {
        using var f = TagLib.File.Create(path);
        EnsureTag(f);
        var t = f.Tag;
        t.Title = NullIfEmpty(d.Titulo);
        t.Performers = Split(d.Artista);
        t.Album = NullIfEmpty(d.Album);
        t.AlbumArtists = Split(d.ArtistaAlbum);
        t.Genres = Split(d.Genero);
        t.Comment = NullIfEmpty(d.Comentario);
        t.Composers = Split(d.Compositor);
        t.Year = d.Anio;
        t.Track = d.Pista;
        t.TrackCount = d.TotalPistas;
        t.Disc = d.Disco;
        t.DiscCount = d.TotalDiscos;
        t.Pictures = (d.Imagenes ?? new List<PictureData>()).Where(p => p.Data != null).Select(ToPicture).ToArray();
        f.Save();
        MetadataCache.Forget(path);
    }

    /// <summary>Crea la etiqueta principal si el archivo no tiene ninguna.</summary>
    static void EnsureTag(TagLib.File f)
    {
        var ext = Path.GetExtension(f.Name).ToLowerInvariant();
        switch (ext)
        {
            case ".mp3":
                f.GetTag(TagLib.TagTypes.Id3v2, true);
                break;
            case ".flac":
            case ".ogg":
            case ".oga":
            case ".opus":
                f.GetTag(TagLib.TagTypes.Xiph, true);
                break;
            case ".m4a":
            case ".mp4":
            case ".aac":
                f.GetTag(TagLib.TagTypes.Apple, true);
                break;
        }
    }

    public static PictureData LoadPicture(string imagePath)
    {
        var bytes = File.ReadAllBytes(imagePath);
        var ext = Path.GetExtension(imagePath).ToLowerInvariant();
        return new PictureData
        {
            Data = bytes,
            MimeType = ext == ".png" ? "image/png" : ext == ".gif" ? "image/gif" : ext == ".bmp" ? "image/bmp" : "image/jpeg",
            Type = (int)TagLib.PictureType.FrontCover
        };
    }

    public static string ExtensionFor(PictureData p) => (p?.MimeType ?? "").ToLowerInvariant() switch
    {
        "image/png" => ".png",
        "image/gif" => ".gif",
        "image/bmp" => ".bmp",
        _ => ".jpg"
    };

    static TagLib.IPicture ToPicture(PictureData p) => new TagLib.Picture(new TagLib.ByteVector(p.Data))
    {
        MimeType = p.MimeType,
        Type = (TagLib.PictureType)p.Type,
        Description = p.Description ?? ""
    };

    static string NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    static string[] Split(string s) => string.IsNullOrWhiteSpace(s)
        ? Array.Empty<string>()
        : s.Split(';').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();

    static string Join(string[] values) => values == null ? "" : string.Join("; ", values.Where(v => !string.IsNullOrWhiteSpace(v)));
}

/// <summary>Saca etiquetas del nombre del archivo (y de sus carpetas) con un patrón como "{pista} - {titulo}".</summary>
public static class FilenameToTags
{
    public static readonly string[] Campos = { "{pista}", "{titulo}", "{artista}", "{album}", "{artistaalbum}", "{anio}", "{genero}", "{disco}", "{comentario}", "{compositor}", "{omitir}" };

    static readonly Regex FieldRx = new(@"\{([a-zñáéíóú]+)\}", RegexOptions.IgnoreCase);

    /// <summary>Devuelve null si el nombre no encaja con el patrón.</summary>
    public static TagEdit Parse(string fullPath, string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return null;
        pattern = pattern.Replace('/', '\\');
        int levels = pattern.Count(c => c == '\\');

        // Texto a analizar: las últimas carpetas que pida el patrón + el nombre sin extensión.
        var segments = new List<string> { Path.GetFileNameWithoutExtension(fullPath) };
        var dir = Path.GetDirectoryName(fullPath);
        for (int i = 0; i < levels; i++)
        {
            if (string.IsNullOrEmpty(dir)) return null;
            segments.Insert(0, Path.GetFileName(PathUtil.Normalize(dir)));
            dir = Path.GetDirectoryName(dir);
        }
        var subject = string.Join("\\", segments);

        var names = new List<string>();
        var rx = new System.Text.StringBuilder("^");
        int last = 0;
        foreach (Match m in FieldRx.Matches(pattern))
        {
            rx.Append(Regex.Escape(pattern.Substring(last, m.Index - last)));
            var field = Normalize(m.Groups[1].Value);
            if (field == "omitir")
            {
                rx.Append("(?:[^\\\\]*?)"); // un campo no salta de una carpeta a otra
            }
            else
            {
                var group = "f" + names.Count;
                names.Add(field);
                rx.Append("(?<").Append(group).Append(">[^\\\\]*?)");
            }
            last = m.Index + m.Length;
        }
        rx.Append(Regex.Escape(pattern.Substring(last))).Append('$');

        Match match;
        try { match = Regex.Match(subject, rx.ToString(), RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)); }
        catch (RegexMatchTimeoutException) { return null; }
        if (!match.Success) return null;

        var edit = new TagEdit();
        for (int i = 0; i < names.Count; i++)
        {
            var value = match.Groups["f" + i].Value.Trim();
            // Un campo vacío en el nombre no borra la etiqueta que ya tenga el archivo.
            if (value.Length == 0) continue;
            switch (names[i])
            {
                case "titulo": edit.Titulo = value; break;
                case "artista": edit.Artista = value; break;
                case "album": edit.Album = value; break;
                case "artistaalbum": edit.ArtistaAlbum = value; break;
                case "genero": edit.Genero = value; break;
                case "comentario": edit.Comentario = value; break;
                case "compositor": edit.Compositor = value; break;
                case "anio": edit.Anio = ParseNumber(value); break;
                case "pista":
                    edit.Pista = ParseNumber(value);
                    var slash = value.IndexOf('/');
                    if (slash >= 0) edit.TotalPistas = ParseNumber(value.Substring(slash + 1));
                    break;
                case "disco": edit.Disco = ParseNumber(value); break;
            }
        }
        return edit;
    }

    static string Normalize(string field) => field.ToLowerInvariant()
        .Replace('á', 'a').Replace('é', 'e').Replace('í', 'i').Replace('ó', 'o').Replace('ú', 'u') switch
        {
            "año" => "anio",
            var x => x
        };

    static uint? ParseNumber(string s)
    {
        var digits = new string((s ?? "").TakeWhile(char.IsDigit).ToArray());
        return uint.TryParse(digits, out var n) ? n : null;
    }
}
