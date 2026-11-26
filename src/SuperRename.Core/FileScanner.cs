using System.IO.Enumeration;
using System.Text.RegularExpressions;

namespace SuperRename.Core;

/// <summary>Qué elementos se listan al leer una carpeta.</summary>
public sealed class ScanOptions
{
    /// <summary>Comodines separados por ";" (p. ej. "*.jpg;*.png"), o una expresión regular si <see cref="UsarRegex"/>.</summary>
    public string Filtro { get; set; } = "*.*";
    public string Excluir { get; set; } = "";
    public bool UsarRegex { get; set; }
    public bool Subcarpetas { get; set; }

    // Atributos que se incluyen.
    public bool Archivo { get; set; } = true;
    public bool Oculto { get; set; }
    public bool SoloLectura { get; set; } = true;
    public bool Sistema { get; set; }
    public bool Carpetas { get; set; }
    public bool Todos { get; set; }
}

public static class FileScanner
{
    /// <summary>Devuelve las rutas (archivos y, si se pide, carpetas) que cumplen el filtro.</summary>
    public static List<(string Path, bool IsFolder)> Scan(string folder, ScanOptions o, CancellationToken ct = default)
    {
        var result = new List<(string, bool)>();
        if (string.IsNullOrWhiteSpace(folder) || !System.IO.Directory.Exists(folder)) return result;

        var include = BuildMatcher(o.Filtro, o.UsarRegex, true);
        var exclude = BuildMatcher(o.Excluir, o.UsarRegex, false);
        var eo = new EnumerationOptions
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = true,
            AttributesToSkip = 0,
            ReturnSpecialDirectories = false
        };

        // Recorrido propio (en vez de RecurseSubdirectories) para no entrar en carpetas
        // ocultas, de sistema o excluidas: su contenido tampoco se lista.
        var pending = new Stack<string>();
        pending.Push(folder);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            IEnumerable<FileSystemInfo> entries;
            try { entries = new DirectoryInfo(current).EnumerateFileSystemInfos("*", eo); }
            catch { continue; }

            var subdirs = new List<string>();
            foreach (var info in SafeEnumerate(entries))
            {
                ct.ThrowIfCancellationRequested();
                bool isDir = (info.Attributes & FileAttributes.Directory) != 0;
                bool allowed = AttributesAllowed(info.Attributes, o) && !exclude(info.Name);
                if (isDir)
                {
                    // No se siguen enlaces/uniones para evitar bucles.
                    bool reparse = (info.Attributes & FileAttributes.ReparsePoint) != 0;
                    if (o.Subcarpetas && allowed && !reparse) subdirs.Add(info.FullName);
                    if (!o.Carpetas) continue; // "Todo" se refiere a atributos; las carpetas tienen su propia opción.
                }
                if (!allowed) continue;
                // El filtro de nombre se aplica a los archivos; las carpetas solo pasan por "Excluir".
                if (!isDir && !include(info.Name)) continue;
                result.Add((PathUtil.Normalize(info.FullName), isDir));
            }
            // Se apilan al revés para recorrerlas en orden.
            for (int i = subdirs.Count - 1; i >= 0; i--) pending.Push(subdirs[i]);
        }
        return result;
    }

    static IEnumerable<FileSystemInfo> SafeEnumerate(IEnumerable<FileSystemInfo> source)
    {
        using var e = source.GetEnumerator();
        while (true)
        {
            FileSystemInfo current;
            try
            {
                if (!e.MoveNext()) yield break;
                current = e.Current;
            }
            catch (UnauthorizedAccessException) { continue; }
            catch (IOException) { yield break; }
            yield return current;
        }
    }

    public static bool AttributesAllowed(FileAttributes a, ScanOptions o)
    {
        if (o.Todos) return true;
        bool hidden = (a & FileAttributes.Hidden) != 0;
        bool system = (a & FileAttributes.System) != 0;
        bool readOnly = (a & FileAttributes.ReadOnly) != 0 && (a & FileAttributes.Directory) == 0;
        if (hidden && !o.Oculto) return false;
        if (system && !o.Sistema) return false;
        if (readOnly && !o.SoloLectura) return false;
        // "Archivo" = elementos normales. Si no está marcado, solo pasan los que tienen un atributo especial marcado.
        if (!o.Archivo && !(hidden || system || readOnly)) return (a & FileAttributes.Directory) != 0 && o.Carpetas;
        return true;
    }

    /// <summary>Crea una función que dice si un nombre cumple el patrón. Patrón vacío: todo (incluir) o nada (excluir).</summary>
    public static Func<string, bool> BuildMatcher(string pattern, bool regex, bool emptyMeansAll)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return _ => emptyMeansAll;
        if (regex)
        {
            Regex rx;
            try { rx = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250)); }
            catch (ArgumentException) { return _ => emptyMeansAll; }
            return name =>
            {
                try { return rx.IsMatch(name); }
                catch (RegexMatchTimeoutException) { return false; }
            };
        }
        var parts = pattern.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return _ => emptyMeansAll;
        // Comodines con las reglas de Windows: "*.*" y "foto*.*" incluyen archivos sin extensión, "*." solo los que no tienen.
        var translated = parts.Select(FileSystemName.TranslateWin32Expression).ToArray();
        return name => translated.Any(p => FileSystemName.MatchesWin32Expression(p, name, ignoreCase: true));
    }
}
