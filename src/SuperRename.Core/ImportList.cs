namespace SuperRename.Core;

/// <summary>Una línea de la lista importada.</summary>
public sealed record ListEntry(string Folder, string FileName, string NewName);

/// <summary>
/// Listas de nombres en formato "Carpeta|Archivo|Nombre nuevo" (también "Archivo|Nombre nuevo")
/// o, con "solo nombre nuevo", una línea por elemento en el orden de la lista.
/// </summary>
public static class ImportList
{
    public static List<ListEntry> Parse(IEnumerable<string> lines, bool newNameOnly, bool swap)
    {
        var result = new List<ListEntry>();
        if (lines == null) return result;
        foreach (var raw in lines)
        {
            var line = (raw ?? "").TrimEnd('\r');
            if (newNameOnly)
            {
                // Si la línea trae columnas, el nombre nuevo es la última.
                var parts = line.Split('|');
                var name = parts[^1].Trim();
                if (swap && parts.Length >= 2) name = parts[^2].Trim();
                result.Add(new ListEntry("", "", name));
                continue;
            }
            if (string.IsNullOrWhiteSpace(line)) continue;
            var cols = line.Split('|');
            string folder = "", file, nw;
            if (cols.Length >= 3)
            {
                folder = cols[0].Trim();
                file = cols[1].Trim();
                nw = cols[2].Trim();
            }
            else if (cols.Length == 2)
            {
                file = cols[0].Trim();
                nw = cols[1].Trim();
            }
            else
            {
                continue;
            }
            if (swap) (file, nw) = (nw, file);
            result.Add(new ListEntry(folder, file, nw));
        }
        return result;
    }

    /// <summary>Genera las líneas "Carpeta|Archivo|Nombre nuevo" de una lista de elementos.</summary>
    public static List<string> FromItems(IEnumerable<FileItem> items, bool useNewName) =>
        items.Select(i => $"{i.Directory}|{i.Name}|{(useNewName ? i.NewName : i.Name)}").ToList();

    /// <summary>"Limpiar": quita espacios sobrantes y líneas vacías al final.</summary>
    public static List<string> Clean(IEnumerable<string> lines)
    {
        var list = (lines ?? Enumerable.Empty<string>()).Select(l => (l ?? "").Trim()).ToList();
        while (list.Count > 0 && list[^1].Length == 0) list.RemoveAt(list.Count - 1);
        return list;
    }

    /// <summary>Lee una lista de texto o de reproducción (m3u, m3u8, pls, wpl) y devuelve los nombres.</summary>
    public static List<string> LoadFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        var text = File.ReadAllText(path);
        var lines = text.Replace("\r\n", "\n").Split('\n');
        switch (ext)
        {
            case ".m3u":
            case ".m3u8":
                return lines.Where(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith('#'))
                            .Select(l => Path.GetFileName(l.Trim())).ToList();
            case ".pls":
                return lines.Select(l => l.Trim())
                            .Where(l => l.StartsWith("File", StringComparison.OrdinalIgnoreCase) && l.Contains('='))
                            .Select(l => Path.GetFileName(l.Substring(l.IndexOf('=') + 1).Trim())).ToList();
            case ".wpl":
            {
                var list = new List<string>();
                var rx = new System.Text.RegularExpressions.Regex("src=\"([^\"]+)\"", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                foreach (System.Text.RegularExpressions.Match m in rx.Matches(text))
                    list.Add(Path.GetFileName(System.Net.WebUtility.HtmlDecode(m.Groups[1].Value)));
                return list;
            }
            default:
                return Clean(lines);
        }
    }
}
