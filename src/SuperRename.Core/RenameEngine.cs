using System.Text.RegularExpressions;

namespace SuperRename.Core;

/// <summary>Calcula los nombres nuevos aplicando la cadena de reglas y los valida.</summary>
public static class RenameEngine
{
    static readonly char[] InvalidChars = { '\\', '/', ':', '*', '?', '"', '<', '>', '|' };

    static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    static readonly Dictionary<(string, RegexOptions), Regex> regexCache = new();
    static readonly object regexLock = new();

    /// <summary>
    /// Calcula NewName, State y Status de todos los elementos.
    /// <paramref name="exists"/> permite sustituir la comprobación del disco (para pruebas).
    /// </summary>
    public static void Preview(IList<FileItem> items, IList<Rule> rules, EngineOptions options, Func<string, bool> exists = null)
    {
        options ??= new EngineOptions();
        exists ??= p => File.Exists(p) || System.IO.Directory.Exists(p);
        var active = rules.Where(r => r.Activa).ToList();
        var counters = new CounterTable(items, options);

        for (int i = 0; i < items.Count; i++)
        {
            var it = items[i];
            if (!it.Marcado)
            {
                it.NewName = it.Name;
                it.State = ItemState.SinCambios;
                continue;
            }
            try
            {
                it.NewName = Compute(it, i, active, options, counters);
                it.State = ItemState.SinCambios;
                it.Status = "";
            }
            catch (RegexParseException)
            {
                it.NewName = it.Name;
                it.State = ItemState.Error;
                it.Status = "Expresión regular no válida";
            }
            catch (RegexMatchTimeoutException)
            {
                it.NewName = it.Name;
                it.State = ItemState.Error;
                it.Status = "La expresión regular tarda demasiado";
            }
            catch (Exception ex)
            {
                it.NewName = it.Name;
                it.State = ItemState.Error;
                it.Status = "Error: " + ex.Message;
            }
        }

        Validate(items, options, exists);
    }

    // ───────────── Cálculo del nombre ─────────────

    internal static string Compute(FileItem it, int index, List<Rule> rules, EngineOptions options, CounterTable counters)
    {
        SplitName(it, it.Name, options, out var b, out var e);
        var ctx = new TokenContext
        {
            Item = it,
            OriginalBase = b,
            OriginalExt = e.Length > 0 ? "." + e : "",
            CounterIndex = r => counters.Index(index, r.ContadorPorCarpeta),
            AutoDigits = r => counters.AutoDigits(index, r),
            Options = options
        };

        foreach (var r in rules)
        {
            ctx.Rule = r;
            ctx.CurrentBase = b;
            switch (r.Tipo)
            {
                case RuleType.Plantilla:
                case RuleType.Lista:
                {
                    // Producen el nombre completo.
                    var full = r.Tipo == RuleType.Plantilla ? Tokens.Expand(r.Patron ?? "", ctx) : ApplyList(r, it, index, Join(b, e));
                    SplitName(it, full, options, out b, out e);
                    break;
                }
                case RuleType.Mayusculas:
                    if (r.AplicarNombre) b = TextUtil.ChangeCase(b, r.ModoMayusculas, r.TratarComoLetra);
                    if (r.AplicarExtension) e = TextUtil.ChangeCase(e, r.ModoMayusculas, r.TratarComoLetra);
                    break;
                default:
                    switch (r.Ambito)
                    {
                        case Ambito.Extension:
                            if (it.IsFolder && options.IgnorarExtensionCarpetas) break;
                            e = ApplyText(r, e, ctx);
                            break;
                        case Ambito.Completo:
                        {
                            var full = ApplyText(r, Join(b, e), ctx);
                            SplitName(it, full, options, out b, out e);
                            break;
                        }
                        default:
                            b = ApplyText(r, b, ctx);
                            break;
                    }
                    break;
            }
        }

        var result = Join(b, e);
        if (options.SustituirInvalidos)
        {
            var rep = options.CaracterSustitucion ?? "";
            foreach (var ch in InvalidChars) result = result.Replace(ch.ToString(), rep);
        }
        return result;
    }

    /// <summary>Separa nombre y extensión (sin punto). Las carpetas no tienen extensión si así se configura.</summary>
    public static void SplitName(FileItem it, string name, EngineOptions options, out string baseName, out string ext)
    {
        name ??= "";
        if (it.IsFolder && options.IgnorarExtensionCarpetas)
        {
            baseName = name;
            ext = "";
            return;
        }
        int dot = name.LastIndexOf('.');
        if (dot < 0)
        {
            baseName = name;
            ext = "";
        }
        else
        {
            baseName = name.Substring(0, dot);
            ext = name.Substring(dot + 1);
        }
    }

    public static string Join(string b, string e) => string.IsNullOrEmpty(e) ? b ?? "" : (b ?? "") + "." + e;

    internal static string ApplyText(Rule r, string s, TokenContext ctx)
    {
        s ??= "";
        switch (r.Tipo)
        {
            case RuleType.Reemplazar: return ApplyReplace(r, s, ctx);
            case RuleType.Eliminar: return ApplyRemove(r, s);
            case RuleType.Insertar: return ApplyInsert(r, s, ctx);
            case RuleType.Codificar: return TextUtil.Codec(s, r.Codec);
            default: return s;
        }
    }

    static string ApplyReplace(Rule r, string s, TokenContext ctx)
    {
        if (string.IsNullOrEmpty(r.Buscar)) return s;
        string pattern;
        if (r.UsarRegex)
        {
            pattern = r.Buscar;
        }
        else
        {
            // Varias palabras separadas por "|".
            var words = r.Buscar.Split('|').Where(w => w.Length > 0).Select(Regex.Escape).ToArray();
            if (words.Length == 0) return s;
            pattern = string.Join("|", words);
        }
        var rx = GetRegex(pattern, r.DistinguirMayusculas ? RegexOptions.None : RegexOptions.IgnoreCase);
        var repl = Tokens.Expand(r.ReemplazarPor ?? "", ctx);
        if (!r.UsarRegex) repl = repl.Replace("$", "$$");
        return r.ReemplazarTodas ? rx.Replace(s, repl) : rx.Replace(s, repl, 1);
    }

    static string ApplyRemove(Rule r, string s)
    {
        if (r.Modo == PosModo.PorPosicion)
        {
            int len = s.Length;
            int pos = Math.Max(1, r.Posicion);
            int count = Math.Max(0, r.Cantidad);
            if (!r.DesdeFinal)
            {
                int start = pos - 1;
                if (start >= len) return s;
                int n = r.HastaElFinal ? len - start : Math.Min(count, len - start);
                return s.Remove(start, n);
            }
            else
            {
                // Desde el final: la posición 1 es el último carácter y se borra hacia la izquierda.
                int end = len - (pos - 1); // índice exclusivo
                if (end <= 0) return s;
                int start = r.HastaElFinal ? 0 : Math.Max(0, end - count);
                return s.Remove(start, end - start);
            }
        }

        string d1 = r.Delimitador1 ?? "", d2 = r.Delimitador2 ?? "";
        switch (r.Referencia)
        {
            case TextoRef.Antes:
            {
                if (d1.Length == 0) return s;
                int i = s.IndexOf(d1, StringComparison.OrdinalIgnoreCase);
                if (i < 0) return s;
                return r.IncluirDelimitadores ? s.Substring(i + d1.Length) : s.Substring(i);
            }
            case TextoRef.Despues:
            {
                if (d2.Length == 0) return s;
                int i = s.IndexOf(d2, StringComparison.OrdinalIgnoreCase);
                if (i < 0) return s;
                return r.IncluirDelimitadores ? s.Substring(0, i) : s.Substring(0, i + d2.Length);
            }
            default:
            {
                if (d1.Length == 0 || d2.Length == 0) return s;
                int from = 0;
                bool removed = false;
                while (from < s.Length)
                {
                    int i = s.IndexOf(d1, from, StringComparison.OrdinalIgnoreCase);
                    if (i < 0) break;
                    int j = s.IndexOf(d2, i + d1.Length, StringComparison.OrdinalIgnoreCase);
                    if (j < 0) break;
                    removed = true;
                    if (r.IncluirDelimitadores)
                    {
                        s = s.Remove(i, j + d2.Length - i);
                        from = i;
                    }
                    else
                    {
                        s = s.Remove(i + d1.Length, j - i - d1.Length);
                        from = i + d1.Length + d2.Length;
                    }
                }
                // Al quitar "(…)" suelen quedar espacios dobles o al final (solo si se ha quitado algo).
                if (r.IncluirDelimitadores && removed) s = Regex.Replace(s, " {2,}", " ").Trim();
                return s;
            }
        }
    }

    static string ApplyInsert(Rule r, string s, TokenContext ctx)
    {
        var text = Tokens.Expand(r.Texto ?? "", ctx);
        if (text.Length == 0) return s;
        if (r.Modo == PosModo.PorPosicion)
        {
            int pos = Math.Max(1, r.Posicion);
            int index = r.DesdeFinal ? s.Length - (pos - 1) : pos - 1;
            index = Math.Clamp(index, 0, s.Length);
            return s.Insert(index, text);
        }
        if (r.Referencia == TextoRef.Despues)
        {
            var d = r.Delimitador2 ?? "";
            if (d.Length == 0) return s;
            int i = s.IndexOf(d, StringComparison.OrdinalIgnoreCase);
            return i < 0 ? s : s.Insert(i + d.Length, text);
        }
        else
        {
            var d = r.Delimitador1 ?? "";
            if (d.Length == 0) return s;
            int i = s.IndexOf(d, StringComparison.OrdinalIgnoreCase);
            return i < 0 ? s : s.Insert(i, text);
        }
    }

    static string ApplyList(Rule r, FileItem it, int index, string current)
    {
        var entries = ImportList.Parse(r.Lineas, r.SoloNombreNuevo, r.Intercambiar);
        string newName = null;
        if (r.SoloNombreNuevo)
        {
            if (index < entries.Count) newName = entries[index].NewName;
        }
        else
        {
            foreach (var en in entries)
            {
                if (!string.Equals(en.FileName, it.Name, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(en.Folder) &&
                    !string.Equals(PathUtil.Normalize(en.Folder), PathUtil.Normalize(it.Directory), StringComparison.OrdinalIgnoreCase)) continue;
                newName = en.NewName;
                break;
            }
        }
        if (string.IsNullOrWhiteSpace(newName)) return current;
        newName = newName.Trim();
        if (r.AnadirExtOriginal && !it.IsFolder)
        {
            var ext = Path.GetExtension(it.Name);
            if (ext.Length > 0 && !newName.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) newName += ext;
        }
        return newName;
    }

    internal static Regex GetRegex(string pattern, RegexOptions options)
    {
        lock (regexLock)
        {
            if (!regexCache.TryGetValue((pattern, options), out var rx))
            {
                if (regexCache.Count > 200) regexCache.Clear();
                rx = new Regex(pattern, options | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
                regexCache[(pattern, options)] = rx;
            }
            return rx;
        }
    }

    // ───────────── Validación ─────────────

    public static string CheckName(string n)
    {
        if (string.IsNullOrWhiteSpace(n)) return "Nombre vacío";
        if (n.IndexOfAny(InvalidChars) >= 0 || n.Any(ch => ch < 32)) return "Contiene caracteres no válidos ( \\ / : * ? \" < > | )";
        if (n.EndsWith('.') || n.EndsWith(' ')) return "No puede terminar en punto o espacio";
        if (n == "." || n == "..") return "Nombre no válido";
        var stem = n.Split('.')[0].TrimEnd();
        if (Reserved.Contains(stem)) return "Nombre reservado de Windows";
        if (n.Length > 255) return "Nombre demasiado largo (máx. 255)";
        return null;
    }

    static void Validate(IList<FileItem> items, EngineOptions options, Func<string, bool> exists)
    {
        foreach (var it in items)
        {
            if (it.State == ItemState.Error) continue;
            if (!it.Marcado)
            {
                // No se renombra, pero su nombre sigue ocupado.
                it.State = ItemState.SinCambios;
                it.Status = "No marcado";
                continue;
            }
            var err = CheckName(it.NewName);
            if (err != null)
            {
                it.State = ItemState.Error;
                it.Status = err;
                continue;
            }
            bool changed = !string.Equals(it.NewName, it.Name, StringComparison.Ordinal);
            it.State = changed ? ItemState.Cambia : ItemState.SinCambios;
            it.Status = changed ? "Cambiará" : "Sin cambios";
        }

        // Si un elemento que iba a cambiar acaba en error, su nombre actual sigue ocupado. Si otro
        // elemento contaba con ese hueco, se repite la comprobación con el primero ya fijado como error.
        int n = items.Count;
        var names = new string[n];
        var states = new ItemState[n];
        var statuses = new string[n];
        for (int i = 0; i < n; i++) { names[i] = items[i].NewName; states[i] = items[i].State; statuses[i] = items[i].Status; }

        while (true)
        {
            for (int i = 0; i < n; i++) { items[i].NewName = names[i]; items[i].State = states[i]; items[i].Status = statuses[i]; }
            var claimedBy = ResolveConflicts(items, options, exists);
            bool again = false;
            for (int i = 0; i < n; i++)
            {
                if (states[i] != ItemState.Cambia || items[i].State != ItemState.Error) continue;
                states[i] = ItemState.Error;
                statuses[i] = items[i].Status;
                names[i] = items[i].NewName;
                if (claimedBy.TryGetValue(items[i].FullPath, out var other) && other != i) again = true;
            }
            if (!again) break;
        }
    }

    /// <summary>Detecta duplicados y archivos existentes. Devuelve qué elemento ocupa cada ruta de destino.</summary>
    static Dictionary<string, int> ResolveConflicts(IList<FileItem> items, EngineOptions options, Func<string, bool> exists)
    {
        // Rutas que dejan de estar ocupadas porque su elemento cambia de nombre.
        var leaving = new HashSet<string>(items.Where(i => i.State == ItemState.Cambia).Select(i => i.FullPath), StringComparer.OrdinalIgnoreCase);
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var claimedBy = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // Primero se reservan los nombres de los elementos que no cambian (o que no se pueden renombrar).
        foreach (var it in items.Where(i => i.State != ItemState.Cambia))
            taken.Add(it.FullPath);

        for (int idx = 0; idx < items.Count; idx++)
        {
            var it = items[idx];
            if (it.State != ItemState.Cambia) continue;
            var target = Path.Combine(it.Directory, it.NewName);
            bool caseOnly = string.Equals(target, it.FullPath, StringComparison.OrdinalIgnoreCase);
            bool conflict = taken.Contains(target) || (!caseOnly && !leaving.Contains(target) && exists(target));

            if (conflict && options.SufijoDuplicados)
            {
                var resolved = ResolveWithSuffix(it, options, p => taken.Contains(p) || (!leaving.Contains(p) && exists(p)));
                if (resolved != null)
                {
                    it.NewName = resolved;
                    target = Path.Combine(it.Directory, resolved);
                    conflict = false;
                    if (string.Equals(it.NewName, it.Name, StringComparison.Ordinal))
                    {
                        it.State = ItemState.SinCambios;
                        it.Status = "Sin cambios";
                    }
                }
            }

            if (conflict)
            {
                it.State = ItemState.Error;
                it.Status = taken.Contains(target) ? "Nombre duplicado" : "Ya existe un archivo con ese nombre";
                continue;
            }
            taken.Add(target);
            claimedBy[target] = idx;
        }
        return claimedBy;
    }

    static string ResolveWithSuffix(FileItem it, EngineOptions options, Func<string, bool> isTaken)
    {
        SplitName(it, it.NewName, options, out var b, out var e);
        var fmt = string.IsNullOrEmpty(options.FormatoSufijo) ? "_(#)" : options.FormatoSufijo;
        if (!fmt.Contains('#')) fmt += "#";
        for (int n = 1; n < 10000; n++)
        {
            var candidate = Join(b + fmt.Replace("#", n.ToString()), e);
            if (CheckName(candidate) != null) return null;
            var path = Path.Combine(it.Directory, candidate);
            if (string.Equals(path, it.FullPath, StringComparison.OrdinalIgnoreCase) || !isTaken(path)) return candidate;
        }
        return null;
    }
}

/// <summary>Calcula el índice del contador de cada elemento (global o por carpeta, agrupando por nombre si se pide).</summary>
internal sealed class CounterTable
{
    readonly int[] globalIndex;
    readonly int[] folderIndex;
    readonly int globalCount;
    readonly int[] folderCount;

    public CounterTable(IList<FileItem> items, EngineOptions options)
    {
        int n = items.Count;
        globalIndex = new int[n];
        folderIndex = new int[n];
        folderCount = new int[n];
        var groupsGlobal = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var perFolder = new Dictionary<string, (int count, Dictionary<string, int> groups)>(StringComparer.OrdinalIgnoreCase);
        int g = 0;

        for (int i = 0; i < n; i++)
        {
            var it = items[i];
            if (!it.Marcado) continue; // el contador se salta los no marcados
            string dir = it.Directory;
            string key = dir + "\\" + (it.IsFolder ? it.Name : Path.GetFileNameWithoutExtension(it.Name));

            if (options.AgruparPorNombre)
            {
                if (!groupsGlobal.TryGetValue(key, out var gi)) { gi = g++; groupsGlobal[key] = gi; }
                globalIndex[i] = gi;
            }
            else
            {
                globalIndex[i] = g++;
            }

            if (!perFolder.TryGetValue(dir, out var pf)) pf = (0, new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase));
            if (options.AgruparPorNombre)
            {
                if (!pf.groups.TryGetValue(key, out var fi)) { fi = pf.count++; pf.groups[key] = fi; }
                folderIndex[i] = fi;
            }
            else
            {
                folderIndex[i] = pf.count++;
            }
            perFolder[dir] = pf;
        }
        globalCount = g;
        for (int i = 0; i < n; i++) folderCount[i] = perFolder.TryGetValue(items[i].Directory, out var pf) ? pf.count : 0;
        AutoZeroFill = options.AutoZeroFill;
    }

    bool AutoZeroFill { get; }

    public int Index(int item, bool perFolder) => perFolder ? folderIndex[item] : globalIndex[item];

    /// <summary>Dígitos necesarios para que todos los números de esa serie tengan la misma longitud.</summary>
    public int AutoDigits(int item, Rule r)
    {
        if (!AutoZeroFill) return 0;
        int count = r.ContadorPorCarpeta ? folderCount[item] : globalCount;
        if (count <= 0) return 0;
        long last = r.ContadorInicio + (long)r.ContadorPaso * (count - 1);
        long max = Math.Max(Math.Abs((long)r.ContadorInicio), Math.Abs(last));
        return max.ToString().Length;
    }
}
