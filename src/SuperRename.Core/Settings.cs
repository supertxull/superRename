using System.Text.Json;
using System.Text.Json.Serialization;

namespace SuperRename.Core;

public enum DobleClicArchivo { Abrir, RenombrarAMano }
public enum DobleClicCarpeta { CambiarCarpeta, RenombrarAMano }
public enum CarpetaInicio { Ultima, Personalizada, Actual }
public enum Tema { Sistema, Claro, Oscuro }
public enum OrdenLista { Adicion, Nombre, Extension, Carpeta, Modificado, Creado, Tamano, FechaExif, NombreNuevo }

/// <summary>Toda la configuración. Se guarda en superRename.json junto al programa (portable).</summary>
public sealed class Settings
{
    // General
    public DobleClicArchivo DobleClicArchivo { get; set; } = DobleClicArchivo.Abrir;
    public DobleClicCarpeta DobleClicCarpeta { get; set; } = DobleClicCarpeta.CambiarCarpeta;
    public string EditorEtiquetasExterno { get; set; } = "";
    public bool CargarPresetAlAbrirDesdeExplorador { get; set; } = true;

    // Renombrar
    public EngineOptions Motor { get; set; } = new();
    public bool OrdenarPorCarpetaAntesDeRenombrar { get; set; }
    public DestinoModo Destino { get; set; } = DestinoModo.EnSuSitio;
    public string CarpetaDestino { get; set; } = "";
    public bool SaltarSiExiste { get; set; }

    // Inicio
    public CarpetaInicio CarpetaInicio { get; set; } = CarpetaInicio.Ultima;
    public string CarpetaPersonalizada { get; set; } = "";
    public string UltimaCarpeta { get; set; } = "";
    public bool ActualizarArbol { get; set; } = true;

    // Apariencia
    public Tema Tema { get; set; } = Tema.Sistema;
    public string FuenteLista { get; set; } = "Segoe UI";
    public double TamanoFuente { get; set; } = 13;
    public string ColorCambiado { get; set; } = "#0F7B0F";
    public string ColorCarpeta { get; set; } = "#8764B8";
    public bool MostrarIconos { get; set; } = true;
    public bool ArbolCarpetasOcultas { get; set; }
    public bool ArbolExpandirAuto { get; set; }
    /// <summary>1 = reglas a la izquierda; 2 = reglas debajo de la lista.</summary>
    public int Distribucion { get; set; } = 1;
    public bool MostrarArbol { get; set; } = true;
    public bool MostrarPanelDerecho { get; set; } = true;

    // Atajos: acción → combinación ("Ctrl+F").
    public Dictionary<string, string> Atajos { get; set; } = new();

    // Historial
    public bool HistorialRuta { get; set; } = true;
    public bool HistorialFiltro { get; set; } = true;
    public bool HistorialExcluir { get; set; } = true;
    public bool HistorialReemplazo { get; set; } = true;
    public List<string> Rutas { get; set; } = new();
    public List<string> Filtros { get; set; } = new();
    public List<string> Exclusiones { get; set; } = new();
    public List<string> Busquedas { get; set; } = new();

    // Lista y filtros
    public ScanOptions Escaneo { get; set; } = new();
    public bool ArrastrarCarpetas { get; set; } = true;
    public bool ArrastrarArchivos { get; set; } = true;
    public bool ArrastrarSubcarpetas { get; set; } = true;
    public bool VaciarAntesDeArrastrar { get; set; }
    public OrdenLista Orden { get; set; } = OrdenLista.Nombre;
    public bool OrdenDescendente { get; set; }
    public bool OrdenNatural { get; set; } = true;

    // Reglas y conjuntos
    public List<Rule> Reglas { get; set; } = new();
    public string ConjuntoActual { get; set; } = "";
    public string CarpetaPresets { get; set; } = "";
    public string PresetPredeterminado { get; set; } = "";
    public List<string> Favoritos { get; set; } = new();
    /// <summary>Búsquedas guardadas de la regla Reemplazar: nombre → "buscar|||reemplazar".</summary>
    public Dictionary<string, string> BusquedasGuardadas { get; set; } = new();

    // Ventana
    public double VentanaAncho { get; set; } = 1280;
    public double VentanaAlto { get; set; } = 820;
    public bool VentanaMaximizada { get; set; }

    // ───────── Carga y guardado ─────────

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        PropertyNameCaseInsensitive = true
    };

    [JsonIgnore] public string FilePath { get; private set; }

    /// <summary>Carpeta del programa (portable). Si no se puede escribir, se usa %APPDATA%\superRename.</summary>
    public static string DataFolder(string exeFolder)
    {
        try
        {
            var probe = Path.Combine(exeFolder, ".sr-write-test");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return exeFolder;
        }
        catch
        {
            var alt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "superRename");
            System.IO.Directory.CreateDirectory(alt);
            return alt;
        }
    }

    public static Settings Load(string file)
    {
        Settings s = null;
        try
        {
            if (File.Exists(file)) s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(file), Json);
        }
        catch
        {
            // Configuración dañada: se guarda una copia y se empieza de cero.
            try { File.Copy(file, file + ".dañado", true); } catch { }
        }
        s ??= new Settings();
        s.FilePath = file;
        s.Motor ??= new EngineOptions();
        s.Escaneo ??= new ScanOptions();
        s.Reglas ??= new();
        s.Atajos ??= new();
        s.Rutas ??= new();
        s.Filtros ??= new();
        s.Exclusiones ??= new();
        s.Busquedas ??= new();
        s.Favoritos ??= new();
        s.BusquedasGuardadas ??= new();
        foreach (var r in s.Reglas) r.Lineas ??= new();
        return s;
    }

    public bool Save()
    {
        if (FilePath == null) return false;
        try
        {
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
            File.Move(tmp, FilePath, true);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Añade un valor al principio de una lista de historial (sin repetir, máx. 20).</summary>
    public static void Remember(List<string> list, string value, int max = 20)
    {
        if (list == null || string.IsNullOrWhiteSpace(value)) return;
        list.RemoveAll(v => string.Equals(v, value, StringComparison.OrdinalIgnoreCase));
        list.Insert(0, value);
        if (list.Count > max) list.RemoveRange(max, list.Count - max);
    }
}

/// <summary>Conjuntos de reglas guardados como archivos .json en una carpeta.</summary>
public static class Presets
{
    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        PropertyNameCaseInsensitive = true
    };

    public static List<string> List(string folder)
    {
        try
        {
            if (!System.IO.Directory.Exists(folder)) return new List<string>();
            return System.IO.Directory.GetFiles(folder, "*.json")
                .Select(Path.GetFileNameWithoutExtension)
                .OrderBy(n => n, NaturalComparer.Instance)
                .ToList();
        }
        catch
        {
            return new List<string>();
        }
    }

    public static string PathFor(string folder, string name) => Path.Combine(folder, SafeName(name) + ".json");

    public static void Save(string folder, string name, List<Rule> rules)
    {
        System.IO.Directory.CreateDirectory(folder);
        File.WriteAllText(PathFor(folder, name), JsonSerializer.Serialize(rules, Json));
    }

    public static List<Rule> Load(string folder, string name) => LoadFile(PathFor(folder, name));

    public static List<Rule> LoadFile(string file)
    {
        var rules = JsonSerializer.Deserialize<List<Rule>>(File.ReadAllText(file), Json) ?? new List<Rule>();
        foreach (var r in rules) r.Lineas ??= new();
        return rules;
    }

    public static void SaveFile(string file, List<Rule> rules) => File.WriteAllText(file, JsonSerializer.Serialize(rules, Json));

    public static void Delete(string folder, string name)
    {
        var p = PathFor(folder, name);
        if (File.Exists(p)) File.Delete(p);
    }

    public static string SafeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string((name ?? "").Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return clean.Length == 0 ? "Sin nombre" : clean;
    }
}
