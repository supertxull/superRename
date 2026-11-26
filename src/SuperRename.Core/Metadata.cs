using System.Collections.Concurrent;
using System.Globalization;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;

namespace SuperRename.Core;

/// <summary>Datos EXIF que se pueden usar en las plantillas.</summary>
public sealed class ExifInfo
{
    public DateTime? Fecha { get; set; }
    public string Fabricante { get; set; } = "";
    public string Modelo { get; set; } = "";
    public string Software { get; set; } = "";
    public string NumeroF { get; set; } = "";

    public static readonly ExifInfo Vacio = new();
}

/// <summary>Etiquetas de audio que se pueden usar en las plantillas.</summary>
public sealed class AudioInfo
{
    public string Artista { get; set; } = "";
    public string Titulo { get; set; } = "";
    public string Album { get; set; } = "";
    public string ArtistaAlbum { get; set; } = "";
    public string Genero { get; set; } = "";
    public string Comentario { get; set; } = "";
    public uint Pista { get; set; }
    public uint Anio { get; set; }
    public uint Disco { get; set; }

    public static readonly AudioInfo Vacio = new();
}

/// <summary>Lee (y guarda en caché) los metadatos EXIF y de audio.</summary>
public static class MetadataCache
{
    static readonly ConcurrentDictionary<string, ExifInfo> exif = new(StringComparer.OrdinalIgnoreCase);
    static readonly ConcurrentDictionary<string, AudioInfo> audioV2 = new(StringComparer.OrdinalIgnoreCase);
    static readonly ConcurrentDictionary<string, AudioInfo> audioV1 = new(StringComparer.OrdinalIgnoreCase);

    public static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".jpe", ".jfif", ".tif", ".tiff", ".png", ".heic", ".heif", ".webp",
        ".cr2", ".cr3", ".nef", ".arw", ".dng", ".orf", ".rw2", ".raf", ".bmp", ".gif"
    };

    public static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".flac", ".ogg", ".oga", ".opus", ".m4a", ".mp4", ".aac", ".wma", ".wav", ".aif", ".aiff", ".ape", ".wv", ".mpc"
    };

    public static bool IsImage(string path) => ImageExtensions.Contains(Path.GetExtension(path ?? ""));
    public static bool IsAudio(string path) => AudioExtensions.Contains(Path.GetExtension(path ?? ""));

    public static void Clear()
    {
        exif.Clear();
        audioV2.Clear();
        audioV1.Clear();
    }

    public static void Forget(string path)
    {
        if (path == null) return;
        exif.TryRemove(path, out _);
        audioV2.TryRemove(path, out _);
        audioV1.TryRemove(path, out _);
    }

    public static ExifInfo Exif(string path) => exif.GetOrAdd(path, ReadExif);

    public static AudioInfo Audio(string path, bool id3v1 = false) =>
        id3v1 ? audioV1.GetOrAdd(path, p => ReadAudio(p, true)) : audioV2.GetOrAdd(path, p => ReadAudio(p, false));

    static ExifInfo ReadExif(string path)
    {
        if (!IsImage(path)) return ExifInfo.Vacio;
        try
        {
            var dirs = ImageMetadataReader.ReadMetadata(path);
            var info = new ExifInfo();
            var ifd0 = dirs.OfType<ExifIfd0Directory>().FirstOrDefault();
            var sub = dirs.OfType<ExifSubIfdDirectory>().FirstOrDefault();

            if (sub != null && sub.TryGetDateTime(ExifDirectoryBase.TagDateTimeOriginal, out var dt)) info.Fecha = dt;
            else if (sub != null && sub.TryGetDateTime(ExifDirectoryBase.TagDateTimeDigitized, out dt)) info.Fecha = dt;
            else if (ifd0 != null && ifd0.TryGetDateTime(ExifDirectoryBase.TagDateTime, out dt)) info.Fecha = dt;

            if (ifd0 != null)
            {
                info.Fabricante = (ifd0.GetString(ExifDirectoryBase.TagMake) ?? "").Trim();
                info.Modelo = (ifd0.GetString(ExifDirectoryBase.TagModel) ?? "").Trim();
                info.Software = (ifd0.GetString(ExifDirectoryBase.TagSoftware) ?? "").Trim();
            }
            if (sub != null && sub.TryGetRational(ExifDirectoryBase.TagFNumber, out var f) && f.Denominator != 0)
                info.NumeroF = f.ToDouble().ToString("0.#", CultureInfo.InvariantCulture);
            return info;
        }
        catch
        {
            return ExifInfo.Vacio;
        }
    }

    static AudioInfo ReadAudio(string path, bool id3v1)
    {
        if (!IsAudio(path)) return AudioInfo.Vacio;
        try
        {
            using var file = TagLib.File.Create(path);
            TagLib.Tag tag = id3v1 ? file.GetTag(TagLib.TagTypes.Id3v1, false) : file.Tag;
            if (tag == null) return AudioInfo.Vacio;
            return new AudioInfo
            {
                Artista = FirstNonEmpty(tag.Performers) ?? FirstNonEmpty(tag.AlbumArtists) ?? "",
                Titulo = tag.Title ?? "",
                Album = tag.Album ?? "",
                ArtistaAlbum = FirstNonEmpty(tag.AlbumArtists) ?? "",
                Genero = FirstNonEmpty(tag.Genres) ?? "",
                Comentario = tag.Comment ?? "",
                Pista = tag.Track,
                Anio = tag.Year,
                Disco = tag.Disc
            };
        }
        catch
        {
            return AudioInfo.Vacio;
        }
    }

    static string FirstNonEmpty(string[] values) => values?.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();
}
