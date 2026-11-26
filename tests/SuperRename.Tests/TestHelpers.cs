namespace SuperRename.Tests;

/// <summary>Utilidades comunes: elementos en memoria (sin disco) y reglas.</summary>
internal static class Helpers
{
    public static readonly string Dir = @"C:\fake\fotos";
    public static readonly DateTime Fecha = new DateTime(2024, 3, 5, 10, 20, 30);

    public static FileItem Fake(string path, bool folder = false)
    {
        var it = new FileItem { IsFolder = folder, Modified = Fecha, Created = Fecha };
        it.FullPath = path;
        it.NewName = it.Name;
        return it;
    }

    public static List<FileItem> Items(params string[] names) =>
        names.Select(n => Fake(Path.Combine(Dir, n))).ToList();

    /// <summary>Vista previa sin tocar el disco: ningún archivo existe fuera de la lista.</summary>
    public static void Run(IList<FileItem> items, EngineOptions options, params Rule[] rules) =>
        RenameEngine.Preview(items, rules, options ?? new EngineOptions(), _ => false);

    public static FileItem One(string name, params Rule[] rules)
    {
        var items = Items(name);
        Run(items, null, rules);
        return items[0];
    }

    public static string NewName(string name, params Rule[] rules) => One(name, rules).NewName;

    public static string[] NewNames(IList<FileItem> items) => items.Select(i => i.NewName).ToArray();

    public static Rule Plantilla(string patron)
    {
        var r = Rule.Nueva(RuleType.Plantilla);
        r.Patron = patron;
        return r;
    }

    public static Rule Lista(params string[] lines)
    {
        var r = Rule.Nueva(RuleType.Lista);
        r.Lineas = lines.ToList();
        return r;
    }

    public static Rule Reemplazar(string buscar, string por) =>
        new Rule { Tipo = RuleType.Reemplazar, Buscar = buscar, ReemplazarPor = por };
}

/// <summary>Carpeta temporal única que se borra al terminar.</summary>
internal sealed class TempDir : IDisposable
{
    public string Root { get; }

    public TempDir()
    {
        Root = Path.Combine(Path.GetTempPath(), "srtests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    public string P(params string[] parts)
    {
        var all = new string[parts.Length + 1];
        all[0] = Root;
        Array.Copy(parts, 0, all, 1, parts.Length);
        return Path.Combine(all);
    }

    public string MakeFile(string relative, string content = "x")
    {
        var p = P(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(p));
        File.WriteAllText(p, content);
        return p;
    }

    public string MakeDir(string relative)
    {
        var p = P(relative);
        Directory.CreateDirectory(p);
        return p;
    }

    /// <summary>Nombres (con su mayúscula/minúscula real) de los archivos de una carpeta.</summary>
    public string[] FileNames(string folder = null) =>
        new DirectoryInfo(folder ?? Root).GetFiles().Select(f => f.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();

    public void Dispose()
    {
        try
        {
            if (!Directory.Exists(Root)) return;
            foreach (var f in Directory.GetFiles(Root, "*", SearchOption.AllDirectories))
                File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(Root, true);
        }
        catch
        {
            // Limpieza de mejor esfuerzo.
        }
    }
}
