using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace SuperRename.Core;

/// <summary>Estado de un elemento tras calcular la vista previa.</summary>
public enum ItemState { SinCambios, Cambia, Error }

/// <summary>Un archivo o carpeta de la lista.</summary>
public sealed class FileItem : INotifyPropertyChanged
{
    string _fullPath = "";
    string _newName = "";
    string _status = "";
    ItemState _state;

    public event PropertyChangedEventHandler PropertyChanged;

    public string FullPath
    {
        get => _fullPath;
        set
        {
            if (_fullPath == value) return;
            _fullPath = value ?? "";
            OnChanged();
            OnChanged(nameof(Name));
            OnChanged(nameof(Directory));
            OnChanged(nameof(Extension));
        }
    }

    bool _marcado = true;

    /// <summary>Casilla de la lista: solo los elementos marcados se renombran.</summary>
    public bool Marcado { get => _marcado; set { if (_marcado != value) { _marcado = value; OnChanged(); } } }

    public bool IsFolder { get; set; }
    public long Size { get; set; }
    public DateTime Modified { get; set; }
    public DateTime Created { get; set; }
    public FileAttributes Attributes { get; set; }
    /// <summary>Orden en el que se añadió (para el orden "de adición").</summary>
    public int AddOrder { get; set; }

    public string Name => Path.GetFileName(FullPath);
    public string Directory => Path.GetDirectoryName(FullPath) ?? "";
    public string Extension => IsFolder ? "" : Path.GetExtension(FullPath);

    public string NewName { get => _newName; set { if (_newName != value) { _newName = value ?? ""; OnChanged(); } } }
    public string Status { get => _status; set { if (_status != value) { _status = value ?? ""; OnChanged(); } } }
    public ItemState State { get => _state; set { if (_state != value) { _state = value; OnChanged(); } } }

    public string SizeText => IsFolder ? "" : FormatSize(Size);

    public static string FormatSize(long bytes)
    {
        if (bytes < 1024) return bytes + " B";
        double kb = bytes / 1024.0;
        if (kb < 1024) return kb.ToString("0.#") + " KB";
        double mb = kb / 1024.0;
        if (mb < 1024) return mb.ToString("0.#") + " MB";
        return (mb / 1024.0).ToString("0.##") + " GB";
    }

    /// <summary>Crea un elemento leyendo la información del disco. Devuelve null si no se puede leer.</summary>
    public static FileItem Create(string path, bool isFolder, int addOrder)
    {
        try
        {
            FileSystemInfo info = isFolder ? new DirectoryInfo(path) : new FileInfo(path);
            if (!info.Exists) return null;
            var item = new FileItem
            {
                IsFolder = isFolder,
                Modified = info.LastWriteTime,
                Created = info.CreationTime,
                Attributes = info.Attributes,
                Size = isFolder ? 0 : ((FileInfo)info).Length,
                AddOrder = addOrder
            };
            item.FullPath = PathUtil.Normalize(info.FullName);
            item.NewName = item.Name;
            return item;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Vuelve a leer fechas, tamaño y atributos del disco.</summary>
    public bool Refresh()
    {
        try
        {
            FileSystemInfo info = IsFolder ? new DirectoryInfo(FullPath) : new FileInfo(FullPath);
            if (!info.Exists) return false;
            Modified = info.LastWriteTime;
            Created = info.CreationTime;
            Attributes = info.Attributes;
            if (!IsFolder) Size = ((FileInfo)info).Length;
            OnChanged(nameof(SizeText));
            OnChanged(nameof(Modified));
            return true;
        }
        catch
        {
            return false;
        }
    }

    void OnChanged([CallerMemberName] string name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public static class PathUtil
{
    /// <summary>Quita la barra final salvo en la raíz de una unidad ("C:\").</summary>
    public static string Normalize(string path)
    {
        if (string.IsNullOrEmpty(path)) return path ?? "";
        var trimmed = path.TrimEnd('\\', '/');
        if (trimmed.Length == 2 && trimmed[1] == ':') return trimmed + "\\";
        return trimmed.Length == 0 ? path : trimmed;
    }

    public static int Depth(string path) => string.IsNullOrEmpty(path) ? 0 : path.Count(c => c == '\\' || c == '/');

    public static bool IsUnder(string path, string folder) =>
        path.Length > folder.Length + 1 &&
        path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) &&
        (path[folder.Length] == '\\' || path[folder.Length] == '/');
}

// ───────────────────────────── Reglas ─────────────────────────────

public enum RuleType { Plantilla, Reemplazar, Mayusculas, Eliminar, Insertar, Codificar, Lista }

/// <summary>Parte del nombre a la que se aplica una regla.</summary>
public enum Ambito { Nombre, Extension, Completo }

public enum PosModo { PorPosicion, PorTexto }

public enum TextoRef { Antes, Despues, Entre }

public enum CaseMode { Ninguno, Mayusculas, Minusculas, Capitalizar, Frase }

public enum CodecMode { HtmlDecode, HtmlEncode, HttpDecode, HttpEncode, UrlDecode, UrlEncode }

/// <summary>Una regla (acción) de la cadena de renombrado. Se guarda en JSON.</summary>
public sealed class Rule
{
    public RuleType Tipo { get; set; }
    public bool Activa { get; set; } = true;
    public Ambito Ambito { get; set; } = Ambito.Nombre;

    // Plantilla (macro). El resultado es el nombre completo; {ext} incluye el punto.
    public string Patron { get; set; } = "{nombre}{ext}";
    public int ContadorInicio { get; set; } = 1;
    public int ContadorPaso { get; set; } = 1;
    public int ContadorDigitos { get; set; } = 1;
    public bool ContadorPorCarpeta { get; set; }
    /// <summary>Leer las etiquetas de audio de ID3v1 en lugar de ID3v2.</summary>
    public bool UsarId3v1 { get; set; }

    // Reemplazar
    public string Buscar { get; set; } = "";
    public string ReemplazarPor { get; set; } = "";
    public bool DistinguirMayusculas { get; set; }
    public bool ReemplazarTodas { get; set; } = true;
    public bool UsarRegex { get; set; }

    // Mayúsculas / minúsculas
    public CaseMode ModoMayusculas { get; set; } = CaseMode.Mayusculas;
    public bool AplicarNombre { get; set; } = true;
    public bool AplicarExtension { get; set; }
    public string TratarComoLetra { get; set; } = "'";

    // Eliminar / Insertar
    public PosModo Modo { get; set; } = PosModo.PorPosicion;
    /// <summary>Posición en base 1 (1 = primer carácter).</summary>
    public int Posicion { get; set; } = 1;
    public bool DesdeFinal { get; set; }
    public int Cantidad { get; set; } = 1;
    public bool HastaElFinal { get; set; }
    public TextoRef Referencia { get; set; } = TextoRef.Entre;
    public string Delimitador1 { get; set; } = "(";
    public string Delimitador2 { get; set; } = ")";
    public bool IncluirDelimitadores { get; set; } = true;
    public string Texto { get; set; } = "";

    // Codificar / decodificar
    public CodecMode Codec { get; set; } = CodecMode.UrlDecode;

    // Importar lista
    public List<string> Lineas { get; set; } = new();
    public bool SoloNombreNuevo { get; set; } = true;
    public bool AnadirExtOriginal { get; set; } = true;
    public bool Intercambiar { get; set; }

    static readonly JsonSerializerOptions CloneOptions = new();

    public Rule Clone() => JsonSerializer.Deserialize<Rule>(JsonSerializer.Serialize(this, CloneOptions), CloneOptions);

    public void CopyFrom(Rule other)
    {
        foreach (var p in typeof(Rule).GetProperties())
            if (p.CanRead && p.CanWrite) p.SetValue(this, p.GetValue(other));
        Lineas = other.Lineas == null ? new List<string>() : new List<string>(other.Lineas);
    }

    public static Rule Nueva(RuleType tipo)
    {
        var r = new Rule { Tipo = tipo };
        switch (tipo)
        {
            case RuleType.Plantilla: r.Ambito = Ambito.Completo; break;
            case RuleType.Codificar: r.Ambito = Ambito.Nombre; break;
            case RuleType.Lista: r.Ambito = Ambito.Completo; break;
            case RuleType.Insertar: r.Modo = PosModo.PorPosicion; r.Referencia = TextoRef.Antes; break;
        }
        return r;
    }

    public static string NombreTipo(RuleType t) => t switch
    {
        RuleType.Plantilla => "Plantilla (macro)",
        RuleType.Reemplazar => "Reemplazar texto",
        RuleType.Mayusculas => "Mayúsculas / minúsculas",
        RuleType.Eliminar => "Eliminar",
        RuleType.Insertar => "Insertar",
        RuleType.Codificar => "Codificar / decodificar",
        RuleType.Lista => "Importar lista",
        _ => t.ToString()
    };

    public string Titulo => NombreTipo(Tipo);

    /// <summary>Resumen corto que se muestra en la lista de reglas.</summary>
    public string Describir()
    {
        string d;
        switch (Tipo)
        {
            case RuleType.Plantilla:
                d = Patron + $"  ·  contador {ContadorInicio}, +{ContadorPaso}, {ContadorDigitos} díg." + (ContadorPorCarpeta ? ", por carpeta" : "");
                break;
            case RuleType.Reemplazar:
                d = $"«{Buscar}» → «{ReemplazarPor}»" + (UsarRegex ? " · regex" : "") + (DistinguirMayusculas ? " · may/min" : "") + (ReemplazarTodas ? "" : " · solo la 1.ª");
                if (Ambito == Ambito.Completo) d += " · con extensión";
                break;
            case RuleType.Mayusculas:
                d = (ModoMayusculas switch
                {
                    CaseMode.Mayusculas => "MAYÚSCULAS",
                    CaseMode.Minusculas => "minúsculas",
                    CaseMode.Capitalizar => "Cada Palabra",
                    CaseMode.Frase => "Primera letra",
                    _ => "sin cambios"
                }) + " · " + (AplicarNombre && AplicarExtension ? "nombre y extensión" : AplicarExtension ? "extensión" : "nombre");
                break;
            case RuleType.Eliminar:
                d = Modo == PosModo.PorPosicion
                    ? $"desde la posición {Posicion}{(DesdeFinal ? " (desde el final)" : "")}, " + (HastaElFinal ? "hasta el final" : $"{Cantidad} caracteres")
                    : Referencia switch
                    {
                        TextoRef.Antes => $"lo que hay antes de «{Delimitador1}»",
                        TextoRef.Despues => $"lo que hay después de «{Delimitador2}»",
                        _ => $"entre «{Delimitador1}» y «{Delimitador2}»"
                    } + (IncluirDelimitadores ? " (incluidos)" : "");
                d += Ambito == Ambito.Extension ? " · extensión" : "";
                break;
            case RuleType.Insertar:
                d = $"«{Texto}» " + (Modo == PosModo.PorPosicion
                    ? $"en la posición {Posicion}{(DesdeFinal ? " desde el final" : "")}"
                    : Referencia == TextoRef.Despues ? $"después de «{Delimitador2}»" : $"antes de «{Delimitador1}»");
                d += Ambito == Ambito.Extension ? " · extensión" : "";
                break;
            case RuleType.Codificar:
                d = Codec switch
                {
                    CodecMode.HtmlDecode => "Decodificar HTML",
                    CodecMode.HtmlEncode => "Codificar HTML",
                    CodecMode.HttpDecode => "Decodificar HTTP",
                    CodecMode.HttpEncode => "Codificar HTTP",
                    CodecMode.UrlDecode => "Decodificar URL",
                    _ => "Codificar URL"
                };
                break;
            case RuleType.Lista:
                d = $"{(Lineas?.Count ?? 0)} líneas · " + (SoloNombreNuevo ? "solo nombres nuevos" : "Carpeta|Archivo|Nuevo") + (Intercambiar ? " · intercambiado" : "");
                break;
            default:
                d = "";
                break;
        }
        return d;
    }
}

/// <summary>Opciones del motor que vienen de la configuración.</summary>
public sealed class EngineOptions
{
    public bool SufijoDuplicados { get; set; }
    /// <summary>Formato del sufijo; "#" se sustituye por el número (1, 2, 3…).</summary>
    public string FormatoSufijo { get; set; } = "_(#)";
    public string FormatoFecha { get; set; } = "yyyy-MM-dd HH.mm.ss";
    public bool SustituirInvalidos { get; set; }
    public string CaracterSustitucion { get; set; } = "_";
    public bool IgnorarExtensionCarpetas { get; set; } = true;
    /// <summary>Ajusta los dígitos del contador al número de elementos (p. ej. 128 → 3 dígitos).</summary>
    public bool AutoZeroFill { get; set; }
    /// <summary>Los archivos con el mismo nombre (distinta extensión) en la misma carpeta comparten número.</summary>
    public bool AgruparPorNombre { get; set; }
}
