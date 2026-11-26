using System.Text.Json;
using System.Text.Json.Serialization;

namespace SuperRename.Core;

public enum OpKind { Renombrar, Copiar, Mover }

/// <summary>Qué hacer con el resultado: renombrar en el sitio, o copiar/mover a otra carpeta con el nombre nuevo.</summary>
public enum DestinoModo { EnSuSitio, Copiar, Mover }

/// <summary>Una operación hecha en disco (para poder deshacerla).</summary>
public sealed class FileOp
{
    public OpKind Kind { get; set; }
    public string From { get; set; }
    public string To { get; set; }
    public bool Folder { get; set; }
}

/// <summary>Copia de las etiquetas de un archivo antes de editarlas (para deshacer).</summary>
public sealed class TagSnapshot
{
    public string Path { get; set; }
    public TagData Data { get; set; }
}

/// <summary>Una entrada del historial de deshacer.</summary>
public sealed class HistoryEntry
{
    public DateTime When { get; set; } = DateTime.Now;
    public string Description { get; set; } = "";
    public List<FileOp> Ops { get; set; } = new();
    /// <summary>Solo en memoria: no se guarda en disco.</summary>
    [JsonIgnore] public List<TagSnapshot> Tags { get; set; }
    public bool IsTagEdit => Tags != null && Tags.Count > 0;
}

public sealed class OperationResult
{
    public List<FileOp> Done { get; } = new();
    public List<string> Errors { get; } = new();
    public int Skipped { get; set; }
}

public static class FileOperations
{
    /// <summary>
    /// Renombra en dos fases (primero a nombres temporales y luego al definitivo) para que
    /// intercambios como a→b y b→a funcionen. Los elementos más profundos se procesan antes
    /// que sus carpetas padre.
    /// </summary>
    public static OperationResult Rename(IEnumerable<FileOp> moves, bool deepestFirst = true)
    {
        var result = new OperationResult();
        var groups = moves.GroupBy(m => PathUtil.Depth(m.From));
        groups = deepestFirst ? groups.OrderByDescending(g => g.Key) : groups.OrderBy(g => g.Key);

        foreach (var group in groups)
        {
            var staged = new List<(FileOp op, string temp)>();
            foreach (var m in group)
            {
                var dir = System.IO.Path.GetDirectoryName(m.From) ?? "";
                var temp = System.IO.Path.Combine(dir, ".sr~" + Guid.NewGuid().ToString("N").Substring(0, 10));
                try
                {
                    Move(m.From, temp, m.Folder);
                    staged.Add((m, temp));
                }
                catch (Exception ex)
                {
                    result.Errors.Add($"{System.IO.Path.GetFileName(m.From)}: {ex.Message}");
                }
            }
            foreach (var (m, temp) in staged)
            {
                try
                {
                    Move(temp, m.To, m.Folder);
                    result.Done.Add(new FileOp { Kind = OpKind.Renombrar, From = m.From, To = m.To, Folder = m.Folder });
                }
                catch (Exception ex)
                {
                    result.Errors.Add($"{System.IO.Path.GetFileName(m.From)} → {System.IO.Path.GetFileName(m.To)}: {ex.Message}");
                    try { Move(temp, m.From, m.Folder); }
                    catch { result.Errors.Add($"¡Atención! «{m.From}» se ha quedado con el nombre temporal «{temp}»"); }
                }
            }
        }
        return result;
    }

    /// <summary>Copia o mueve cada elemento a la carpeta de destino con su nombre nuevo.</summary>
    public static OperationResult CopyOrMove(IEnumerable<FileOp> ops, bool move, bool skipExisting)
    {
        var result = new OperationResult();
        foreach (var op in ops)
        {
            try
            {
                var destDir = System.IO.Path.GetDirectoryName(op.To);
                if (!string.IsNullOrEmpty(destDir)) System.IO.Directory.CreateDirectory(destDir);
                bool exists = File.Exists(op.To) || System.IO.Directory.Exists(op.To);
                if (exists)
                {
                    if (skipExisting) { result.Skipped++; continue; }
                    result.Errors.Add($"{System.IO.Path.GetFileName(op.To)}: ya existe en el destino");
                    continue;
                }
                if (move) Move(op.From, op.To, op.Folder);
                else if (op.Folder) CopyDirectory(op.From, op.To);
                else File.Copy(op.From, op.To, false);
                MetadataCache.Forget(op.To);
                result.Done.Add(new FileOp { Kind = move ? OpKind.Mover : OpKind.Copiar, From = op.From, To = op.To, Folder = op.Folder });
            }
            catch (Exception ex)
            {
                result.Errors.Add($"{System.IO.Path.GetFileName(op.From)}: {ex.Message}");
            }
        }
        return result;
    }

    /// <summary>Deshace una entrada del historial de archivos.</summary>
    public static OperationResult Undo(HistoryEntry entry)
    {
        var result = new OperationResult();
        var renames = entry.Ops.Where(o => o.Kind != OpKind.Copiar).ToList();
        var copies = entry.Ops.Where(o => o.Kind == OpKind.Copiar).ToList();

        // Al deshacer, las carpetas padre se restauran primero (están en las rutas de sus hijos).
        var back = renames.Select(o => new FileOp { Kind = o.Kind, From = o.To, To = o.From, Folder = o.Folder }).ToList();
        var renameBack = back.Where(o => o.Kind == OpKind.Renombrar).ToList();
        var moveBack = back.Where(o => o.Kind == OpKind.Mover).ToList();

        if (renameBack.Count > 0)
        {
            var r = Rename(renameBack, deepestFirst: false);
            result.Done.AddRange(r.Done);
            result.Errors.AddRange(r.Errors);
        }
        foreach (var op in moveBack)
        {
            try
            {
                Move(op.From, op.To, op.Folder);
                result.Done.Add(op);
            }
            catch (Exception ex)
            {
                result.Errors.Add($"{System.IO.Path.GetFileName(op.From)}: {ex.Message}");
            }
        }
        foreach (var op in copies)
        {
            try
            {
                if (op.Folder) System.IO.Directory.Delete(op.To, true);
                else File.Delete(op.To);
                result.Done.Add(op);
            }
            catch (Exception ex)
            {
                result.Errors.Add($"{System.IO.Path.GetFileName(op.To)}: {ex.Message}");
            }
        }
        return result;
    }

    static void Move(string from, string to, bool folder)
    {
        if (!folder) File.Move(from, to);
        else if (string.Equals(System.IO.Path.GetPathRoot(from), System.IO.Path.GetPathRoot(to), StringComparison.OrdinalIgnoreCase))
            System.IO.Directory.Move(from, to);
        else
        {
            // Directory.Move no funciona entre unidades distintas: se copia y se borra el original.
            if (File.Exists(to) || System.IO.Directory.Exists(to)) throw new IOException("Ya existe en el destino");
            CopyDirectory(from, to);
            System.IO.Directory.Delete(from, true);
        }
        // La caché de metadatos va por ruta: tras mover, las dos rutas pueden apuntar a otro archivo.
        MetadataCache.Forget(from);
        MetadataCache.Forget(to);
    }

    static void CopyDirectory(string from, string to)
    {
        System.IO.Directory.CreateDirectory(to);
        foreach (var f in System.IO.Directory.GetFiles(from))
            File.Copy(f, System.IO.Path.Combine(to, System.IO.Path.GetFileName(f)));
        foreach (var d in System.IO.Directory.GetDirectories(from))
            CopyDirectory(d, System.IO.Path.Combine(to, System.IO.Path.GetFileName(d)));
    }

    /// <summary>Actualiza las rutas de la lista tras mover <paramref name="from"/> a <paramref name="to"/>.</summary>
    public static void UpdatePaths(IEnumerable<FileItem> items, string from, string to, bool folder)
    {
        foreach (var it in items)
        {
            if (string.Equals(it.FullPath, from, StringComparison.OrdinalIgnoreCase))
                it.FullPath = to;
            else if (folder && PathUtil.IsUnder(it.FullPath, from))
                it.FullPath = to + it.FullPath.Substring(from.Length);
        }
    }
}

/// <summary>Historial de deshacer. Las operaciones de archivo se guardan en disco; las de etiquetas solo durante la sesión.</summary>
public sealed class History
{
    readonly string file;
    public List<HistoryEntry> Entries { get; private set; } = new();
    public int MaxEntries { get; set; } = 50;

    static readonly JsonSerializerOptions Json = new() { WriteIndented = false, Converters = { new JsonStringEnumConverter() } };

    public History(string file)
    {
        this.file = file;
        try
        {
            if (file != null && File.Exists(file))
                Entries = JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(file), Json) ?? new();
        }
        catch
        {
            Entries = new();
        }
    }

    public void Push(HistoryEntry e)
    {
        Entries.Add(e);
        while (Entries.Count > MaxEntries) Entries.RemoveAt(0);
        Save();
    }

    public HistoryEntry Pop()
    {
        if (Entries.Count == 0) return null;
        var e = Entries[^1];
        Entries.RemoveAt(Entries.Count - 1);
        Save();
        return e;
    }

    public void Clear()
    {
        Entries.Clear();
        Save();
    }

    public void Save()
    {
        if (file == null) return;
        try
        {
            var persist = Entries.Where(e => !e.IsTagEdit).ToList();
            File.WriteAllText(file, JsonSerializer.Serialize(persist, Json));
        }
        catch
        {
            // El historial es una ayuda: si no se puede guardar, se sigue trabajando.
        }
    }
}
