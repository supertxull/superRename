using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;
using SuperRename.Core;

namespace SuperRename;

/// <summary>Ventana para crear o editar una regla. Los cambios se ven en directo en la lista; «Cancelar» los deshace.</summary>
public sealed class RuleEditorWindow : Window
{
    static Settings S => App.Settings;

    readonly Rule rule;
    readonly Rule backup;
    readonly List<FileItem> sample;
    readonly Func<List<FileItem>> allItems;
    readonly Action onChanged;
    readonly ListBox nav;
    readonly StackPanel form;
    readonly TextBlock example;
    readonly Button savedSearches;
    bool building;

    public RuleEditorWindow(Window owner, Rule rule, List<FileItem> sample, bool isNew, Action onChanged, Func<List<FileItem>> allItems = null)
    {
        this.rule = rule;
        backup = rule.Clone();
        this.sample = sample.Select(CloneItem).ToList();
        this.allItems = allItems;
        this.onChanged = onChanged;

        Owner = owner;
        Title = isNew ? "Añadir regla" : "Editar regla";
        Width = 880;
        Height = 660;
        MinWidth = 640;
        MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        nav = new ListBox { Width = 210, BorderThickness = new Thickness(0), Margin = new Thickness(8, 12, 0, 12), Background = Brushes.Transparent };
        foreach (RuleType t in Enum.GetValues(typeof(RuleType)))
            nav.Items.Add(new ListBoxItem { Content = Rule.NombreTipo(t), Tag = t, Padding = new Thickness(10, 7, 10, 7) });
        nav.SelectedIndex = (int)rule.Tipo;
        nav.SelectionChanged += (s, e) =>
        {
            if (building || nav.SelectedItem is not ListBoxItem { Tag: RuleType t }) return;
            var fresh = Rule.Nueva(t);
            rule.CopyFrom(fresh);
            rule.Tipo = t;
            Build();
            Changed();
        };

        form = new StackPanel { Margin = new Thickness(24, 16, 24, 16) };
        example = new TextBlock { FontFamily = new FontFamily("Consolas"), FontSize = 12, TextWrapping = TextWrapping.Wrap };

        var scroll = new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

        savedSearches = Ui.Button("Búsquedas guardadas ▾", ShowSavedSearches);
        var ok = Ui.Button("Guardar regla", () => { DialogResult = true; }, accent: true, minWidth: 130);
        ok.IsDefault = false;
        var cancel = Ui.Button("Cancelar", () => { DialogResult = false; }, minWidth: 110);
        cancel.IsCancel = true;

        var bottom = new DockPanel { Margin = new Thickness(16, 10, 8, 14), LastChildFill = false };
        DockPanel.SetDock(savedSearches, Dock.Left);
        bottom.Children.Add(savedSearches);
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(ok);
        right.Children.Add(cancel);
        DockPanel.SetDock(right, Dock.Right);
        bottom.Children.Add(right);

        var root = new DockPanel();
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        DockPanel.SetDock(nav, Dock.Left);
        root.Children.Add(nav);
        root.Children.Add(scroll);
        Content = root;

        Closed += (s, e) =>
        {
            if (DialogResult != true)
            {
                rule.CopyFrom(backup);
                onChanged?.Invoke();
            }
        };

        Build();
    }

    static FileItem CloneItem(FileItem i)
    {
        var c = new FileItem { IsFolder = i.IsFolder, Size = i.Size, Modified = i.Modified, Created = i.Created, Attributes = i.Attributes, AddOrder = i.AddOrder };
        c.FullPath = i.FullPath;
        return c;
    }

    void Changed()
    {
        if (building) return;
        onChanged?.Invoke();
        UpdateExample();
    }

    void UpdateExample()
    {
        if (sample.Count == 0)
        {
            example.Text = "Añade archivos a la lista para ver un ejemplo.";
            return;
        }
        try
        {
            RenameEngine.Preview(sample, new List<Rule> { rule }, S.Motor, _ => false);
            example.Text = string.Join("\n", sample.Select(i =>
                $"{Trim(i.Name),-34} →  {i.NewName}" + (i.State == ItemState.Error ? "   ⚠ " + i.Status : "")));
        }
        catch (Exception ex)
        {
            example.Text = "Error: " + ex.Message;
        }
    }

    static string Trim(string s) => s.Length <= 34 ? s : s.Substring(0, 31) + "…";

    // ───────── Formularios ─────────

    void Build()
    {
        building = true;
        form.Children.Clear();
        savedSearches.Visibility = rule.Tipo == RuleType.Reemplazar ? Visibility.Visible : Visibility.Collapsed;
        form.Children.Add(Ui.Label(Rule.NombreTipo(rule.Tipo), 20, true, 14));

        switch (rule.Tipo)
        {
            case RuleType.Plantilla: BuildTemplate(); break;
            case RuleType.Reemplazar: BuildReplace(); break;
            case RuleType.Mayusculas: BuildCase(); break;
            case RuleType.Eliminar: BuildRemove(); break;
            case RuleType.Insertar: BuildInsert(); break;
            case RuleType.Codificar: BuildCodec(); break;
            case RuleType.Lista: BuildList(); break;
        }

        var exampleBox = new StackPanel();
        exampleBox.Children.Add(Ui.Label("Ejemplo con los primeros elementos de la lista", 12, false, 6));
        // El bloque de ejemplo se reutiliza: hay que sacarlo del panel anterior antes de volver a añadirlo.
        (example.Parent as Panel)?.Children.Remove(example);
        exampleBox.Children.Add(example);
        form.Children.Add(Ui.Card(exampleBox, 0));
        building = false;
        UpdateExample();
    }

    void Add(UIElement e) => form.Children.Add(e);

    /// <summary>Botones que insertan etiquetas en un cuadro de texto, en la posición del cursor.</summary>
    WrapPanel TokenButtons(TextBox target, bool includeCounter)
    {
        var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        void Chip(string text, string token)
        {
            var b = new Button { Content = text, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 6), FontSize = 12 };
            b.Click += (s, e) => Insert(target, token);
            wrap.Children.Add(b);
        }
        void Menu(string text, params (string label, string token)[] items)
        {
            var b = new Button { Content = text + " ▾", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 6), FontSize = 12 };
            var menu = new ContextMenu { PlacementTarget = b, Placement = PlacementMode.Bottom };
            foreach (var (label, token) in items)
            {
                var mi = new MenuItem { Header = label };
                mi.Click += (s, e) => Insert(target, token);
                menu.Items.Add(mi);
            }
            b.Click += (s, e) => menu.IsOpen = true;
            wrap.Children.Add(b);
        }
        Chip("Nombre", "{nombre}");
        Chip("Ext", "{ext}");
        if (includeCounter) Chip("Contador", "{n}");
        Menu("Fecha", ("Fecha de modificación", "{fecha}"), ("Fecha de creación", "{creado}"), ("Fecha de hoy", "{hoy}"),
            ("Modificación con formato aaaammdd", "{fecha:yyyyMMdd}"));
        Menu("EXIF", ("Fecha de la foto", "{exif:fecha}"), ("Fecha de la foto (aaaa-mm-dd)", "{exif:fecha:yyyy-MM-dd}"),
            ("Fabricante", "{exif:fabricante}"), ("Modelo", "{exif:modelo}"), ("Software", "{exif:software}"), ("Número f", "{exif:f}"));
        Menu("Etiqueta MP3", ("Artista", "{artista}"), ("Título", "{titulo}"), ("Álbum", "{album}"), ("Artista del álbum", "{artistaalbum}"),
            ("Pista (2 cifras)", "{pista:2}"), ("Género", "{genero}"), ("Año", "{anio}"), ("Disco", "{disco}"), ("Comentario", "{comentario}"));
        Chip("Carpeta", "{carpeta}");
        Chip("Nombre actual", "{actual}");
        return wrap;
    }

    static void Insert(TextBox tb, string token)
    {
        int at = tb.SelectionStart;
        tb.Text = tb.Text.Remove(at, tb.SelectionLength).Insert(at, token);
        tb.SelectionStart = at + token.Length;
        tb.SelectionLength = 0;
        tb.Focus();
    }

    void BuildTemplate()
    {
        Add(Ui.Label("Nuevo nombre (incluye la extensión con {ext})"));
        var tb = Ui.Text(rule.Patron, v => { rule.Patron = v; Changed(); });
        tb.FontFamily = new FontFamily("Consolas");
        Add(tb);
        var clear = TokenButtons(tb, includeCounter: true);
        var clearBtn = new Button { Content = "Borrar", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 6), FontSize = 12 };
        clearBtn.Click += (s, e) => { tb.Text = ""; tb.Focus(); };
        clear.Children.Add(clearBtn);
        Add(clear);
        Add(Ui.Hint("{nombre} es el nombre original y {actual} el nombre tal como queda tras las reglas anteriores. {n:3} fuerza 3 cifras en el contador."));

        var counter = new StackPanel();
        counter.Children.Add(Ui.Label("Contador {n}", 14, true, 8));
        var grid = new Grid();
        for (int i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        void Cell(int col, string label, UIElement input)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            sp.Children.Add(Ui.Label(label, 12));
            sp.Children.Add(input);
            Grid.SetColumn(sp, col);
            grid.Children.Add(sp);
        }
        Cell(0, "Empezar en", Ui.Int(rule.ContadorInicio, v => { rule.ContadorInicio = v; Changed(); }));
        Cell(1, "Incremento", Ui.Int(rule.ContadorPaso, v => { rule.ContadorPaso = v; Changed(); }));
        Cell(2, "Cifras mínimas", Ui.Int(rule.ContadorDigitos, v => { rule.ContadorDigitos = Math.Clamp(v, 1, 18); Changed(); }));
        counter.Children.Add(grid);
        counter.Children.Add(Ui.Check("Empezar de nuevo en cada carpeta", rule.ContadorPorCarpeta, v => { rule.ContadorPorCarpeta = v; Changed(); }));
        Add(Ui.Card(counter));

        var tag = new StackPanel();
        tag.Children.Add(Ui.Label("Etiquetas MP3: leer de", 14, true, 8));
        tag.Children.Add(Ui.Radios(rule.UsarId3v1, v => { rule.UsarId3v1 = v; Changed(); }, true, (false, "ID3v2 (recomendado)"), (true, "ID3v1")));
        Add(Ui.Card(tag));
    }

    void BuildReplace()
    {
        Add(Ui.Label("Buscar"));
        var find = new ComboBox { IsEditable = true, Text = rule.Buscar ?? "", Margin = new Thickness(0, 0, 0, 8), ItemsSource = S.Busquedas.ToList() };
        find.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((s, e) => { rule.Buscar = find.Text; Changed(); }));
        find.LostFocus += (s, e) => { if (S.HistorialReemplazo) Settings.Remember(S.Busquedas, find.Text); };
        Add(find);
        Add(Ui.Label("Reemplazar por"));
        var with = Ui.Text(rule.ReemplazarPor, v => { rule.ReemplazarPor = v; Changed(); });
        Add(with);
        Add(TokenButtons(with, includeCounter: true));
        Add(Ui.Hint("Para borrar un texto, deja «Reemplazar por» vacío. Para buscar varias palabras a la vez, sepáralas con | (por ejemplo: copia|copy)."));
        Add(Ui.Check("Distinguir mayúsculas y minúsculas", rule.DistinguirMayusculas, v => { rule.DistinguirMayusculas = v; Changed(); }));
        Add(Ui.Check("Reemplazar todas las coincidencias (si no, solo la primera)", rule.ReemplazarTodas, v => { rule.ReemplazarTodas = v; Changed(); }));
        Add(Ui.Check("Expresión regular (permite $1, $2… en el reemplazo)", rule.UsarRegex, v => { rule.UsarRegex = v; Changed(); }));
        Add(Ui.Check("No tocar la extensión", rule.Ambito != Ambito.Completo, v => { rule.Ambito = v ? Ambito.Nombre : Ambito.Completo; Changed(); }));
    }

    void BuildCase()
    {
        Add(Ui.Radios(rule.ModoMayusculas, v => { rule.ModoMayusculas = v; Changed(); }, true,
            (CaseMode.Ninguno, "Sin cambios"), (CaseMode.Mayusculas, "MAYÚSCULAS"), (CaseMode.Minusculas, "minúsculas"),
            (CaseMode.Capitalizar, "Cada Palabra En Mayúscula"), (CaseMode.Frase, "Solo la primera letra")));
        Add(Ui.Label("Aplicar a", 14, true, 6));
        Add(Ui.Check("Nombre", rule.AplicarNombre, v => { rule.AplicarNombre = v; Changed(); }));
        Add(Ui.Check("Extensión", rule.AplicarExtension, v => { rule.AplicarExtension = v; Changed(); }));
        Add(Ui.Label("Tratar como letra al poner mayúsculas", 13, false, 4));
        Add(Ui.Text(rule.TratarComoLetra, v => { rule.TratarComoLetra = v; Changed(); }, 160));
        Add(Ui.Hint("Con el apóstrofo aquí, «don't» queda «Don't» y no «Don'T»."));
    }

    void TargetNameExt()
    {
        Add(Ui.Label("Aplicar a", 14, true, 6));
        Add(Ui.Radios(rule.Ambito == Ambito.Extension, v => { rule.Ambito = v ? Ambito.Extension : Ambito.Nombre; Changed(); }, true,
            (false, "Nombre"), (true, "Extensión")));
    }

    void BuildRemove()
    {
        Add(Ui.Radios(rule.Modo, v => { rule.Modo = v; Build(); Changed(); }, true, (PosModo.PorPosicion, "Por posición"), (PosModo.PorTexto, "Por texto")));
        var box = new StackPanel();
        if (rule.Modo == PosModo.PorPosicion)
        {
            box.Children.Add(Ui.Label("Empezar en el carácter nº"));
            box.Children.Add(Ui.Int(rule.Posicion, v => { rule.Posicion = Math.Max(1, v); Changed(); }));
            box.Children.Add(Ui.Radios(rule.DesdeFinal, v => { rule.DesdeFinal = v; Changed(); }, true, (false, "Contando desde el principio"), (true, "Contando desde el final")));
            box.Children.Add(Ui.Label("Cuántos caracteres"));
            box.Children.Add(Ui.Int(rule.Cantidad, v => { rule.Cantidad = Math.Max(0, v); Changed(); }));
            box.Children.Add(Ui.Check("Hasta el final (todo lo que queda)", rule.HastaElFinal, v => { rule.HastaElFinal = v; Changed(); }));
            box.Children.Add(Ui.Hint("Contando desde el final, el carácter 1 es el último y se borra hacia la izquierda."));
        }
        else
        {
            box.Children.Add(DelimiterRow(true));
            box.Children.Add(Ui.Check("Borrar también los caracteres de referencia", rule.IncluirDelimitadores, v => { rule.IncluirDelimitadores = v; Changed(); }));
            box.Children.Add(Ui.Hint("«Antes de» borra lo que hay delante de la primera aparición; «Después de», lo que hay detrás. «Entre» quita todos los grupos, p. ej. todos los (…)."));
        }
        Add(Ui.Card(box));
        TargetNameExt();
    }

    /// <summary>Fila «Antes de [ ] · Después de [ ] · Entre [ ] y [ ]».</summary>
    UIElement DelimiterRow(bool allowBetween)
    {
        var sp = new StackPanel();
        var opts = allowBetween
            ? new[] { (TextoRef.Antes, "Antes de"), (TextoRef.Despues, "Después de"), (TextoRef.Entre, "Entre") }
            : new[] { (TextoRef.Antes, "Antes de"), (TextoRef.Despues, "Después de") };
        if (!allowBetween && rule.Referencia == TextoRef.Entre) rule.Referencia = TextoRef.Antes;
        sp.Children.Add(Ui.Radios(rule.Referencia, v => { rule.Referencia = v; Changed(); }, true, opts));
        var row = new WrapPanel();
        row.Children.Add(new TextBlock { Text = "Primer texto", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 8) });
        var d1 = Ui.Text(rule.Delimitador1, v => { rule.Delimitador1 = v; Changed(); }, 90);
        d1.Margin = new Thickness(0, 0, 20, 8);
        row.Children.Add(d1);
        row.Children.Add(new TextBlock { Text = allowBetween ? "Segundo texto («Después de» y «Entre»)" : "Texto para «Después de»", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 8) });
        row.Children.Add(Ui.Text(rule.Delimitador2, v => { rule.Delimitador2 = v; Changed(); }, 90));
        sp.Children.Add(row);
        return sp;
    }

    void BuildInsert()
    {
        Add(Ui.Label("Texto a insertar"));
        var tb = Ui.Text(rule.Texto, v => { rule.Texto = v; Changed(); });
        Add(tb);
        Add(TokenButtons(tb, includeCounter: true));
        Add(Ui.Radios(rule.Modo, v => { rule.Modo = v; Build(); Changed(); }, true, (PosModo.PorPosicion, "Por posición"), (PosModo.PorTexto, "Junto a un texto")));
        var box = new StackPanel();
        if (rule.Modo == PosModo.PorPosicion)
        {
            box.Children.Add(Ui.Label("Insertar en la posición nº"));
            box.Children.Add(Ui.Int(rule.Posicion, v => { rule.Posicion = Math.Max(1, v); Changed(); }));
            box.Children.Add(Ui.Radios(rule.DesdeFinal, v => { rule.DesdeFinal = v; Changed(); }, true, (false, "Contando desde el principio"), (true, "Contando desde el final")));
            box.Children.Add(Ui.Hint("Posición 1 desde el principio = delante de todo; desde el final = detrás de todo."));
        }
        else
        {
            box.Children.Add(DelimiterRow(false));
        }
        Add(Ui.Card(box));
        TargetNameExt();
    }

    void BuildCodec()
    {
        Add(Ui.Radios(rule.Codec, v => { rule.Codec = v; Changed(); }, false,
            (CodecMode.UrlDecode, "Decodificar URL   (Mi%20archivo → Mi archivo)"),
            (CodecMode.UrlEncode, "Codificar URL"),
            (CodecMode.HttpDecode, "Decodificar HTTP   (Mi+archivo → Mi archivo)"),
            (CodecMode.HttpEncode, "Codificar HTTP"),
            (CodecMode.HtmlDecode, "Decodificar HTML   (A &amp; B → A & B)"),
            (CodecMode.HtmlEncode, "Codificar HTML")));
        Add(Ui.Check("No tocar la extensión", rule.Ambito != Ambito.Completo, v => { rule.Ambito = v ? Ambito.Nombre : Ambito.Completo; Changed(); }));
    }

    void BuildList()
    {
        var text = new TextBox
        {
            Text = string.Join(Environment.NewLine, rule.Lineas ?? new List<string>()),
            AcceptsReturn = true,
            AcceptsTab = false,
            TextWrapping = TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Height = 220,
            FontFamily = new FontFamily("Consolas"),
            Margin = new Thickness(0, 0, 0, 6)
        };
        text.TextChanged += (s, e) =>
        {
            rule.Lineas = text.Text.Replace("\r\n", "\n").Split('\n').ToList();
            while (rule.Lineas.Count > 0 && rule.Lineas[^1].Length == 0) rule.Lineas.RemoveAt(rule.Lineas.Count - 1);
            Changed();
        };

        var buttons = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        void B(string label, Action a)
        {
            var b = new Button { Content = label, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 6) };
            b.Click += (s, e) => a();
            buttons.Children.Add(b);
        }
        B("Cargar…", () =>
        {
            var dlg = new OpenFileDialog { Filter = "Listas (*.txt;*.csv;*.m3u;*.m3u8;*.pls;*.wpl)|*.txt;*.csv;*.m3u;*.m3u8;*.pls;*.wpl|Todos (*.*)|*.*" };
            if (dlg.ShowDialog(this) != true) return;
            try { text.Text = string.Join(Environment.NewLine, ImportList.LoadFile(dlg.FileName)); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "superRename", MessageBoxButton.OK, MessageBoxImage.Warning); }
        });
        B("Guardar…", () =>
        {
            var dlg = new SaveFileDialog { Filter = "Texto (*.txt)|*.txt", FileName = "lista.txt" };
            if (dlg.ShowDialog(this) != true) return;
            try { File.WriteAllText(dlg.FileName, text.Text); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "superRename", MessageBoxButton.OK, MessageBoxImage.Warning); }
        });
        B("Vaciar", () => text.Text = "");
        B("Limpiar", () => text.Text = string.Join(Environment.NewLine, ImportList.Clean(text.Text.Replace("\r\n", "\n").Split('\n'))));
        B("Copiar", () => { try { Clipboard.SetText(text.Text); } catch { } });
        B("Pegar", () => { try { if (Clipboard.ContainsText()) text.Text = Clipboard.GetText(); } catch { } });
        B("Desde la lista actual", () =>
        {
            var items = allItems?.Invoke() ?? sample;
            text.Text = string.Join(Environment.NewLine, rule.SoloNombreNuevo
                ? items.Select(i => rule.AnadirExtOriginal && !i.IsFolder ? Path.GetFileNameWithoutExtension(i.Name) : i.Name)
                : ImportList.FromItems(items, useNewName: false));
        });

        Add(buttons);
        Add(text);
        Add(Ui.Hint(rule.SoloNombreNuevo
            ? "Una línea por elemento, en el orden de la lista: la línea 1 es el nombre nuevo del primer elemento. Las líneas vacías no cambian el nombre."
            : "Formato: Carpeta|Archivo|Nombre nuevo (la carpeta puede quedar vacía: |Archivo|Nombre nuevo, o Archivo|Nombre nuevo)."));
        Add(Ui.Check("Solo nombres nuevos (una línea por elemento, en orden)", rule.SoloNombreNuevo, v => { rule.SoloNombreNuevo = v; Build(); Changed(); }));
        Add(Ui.Check("Añadir la extensión original", rule.AnadirExtOriginal, v => { rule.AnadirExtOriginal = v; Changed(); }));
        Add(Ui.Check("Intercambiar nombre actual y nombre nuevo (sirve para volver atrás)", rule.Intercambiar, v => { rule.Intercambiar = v; Changed(); }));
    }

    // ───────── Búsquedas guardadas (Reemplazar) ─────────

    void ShowSavedSearches()
    {
        var menu = new ContextMenu { PlacementTarget = savedSearches, Placement = PlacementMode.Top };
        var save = new MenuItem { Header = "Guardar la búsqueda actual…" };
        save.Click += (s, e) =>
        {
            var name = Ui.Ask(this, "Guardar búsqueda", "Nombre:", rule.Buscar);
            if (string.IsNullOrWhiteSpace(name)) return;
            S.BusquedasGuardadas[name.Trim()] = (rule.Buscar ?? "") + "|||" + (rule.ReemplazarPor ?? "") + "|||" +
                (rule.UsarRegex ? "1" : "0") + (rule.DistinguirMayusculas ? "1" : "0") + (rule.ReemplazarTodas ? "1" : "0");
            S.Save();
        };
        menu.Items.Add(save);
        if (S.BusquedasGuardadas.Count > 0) menu.Items.Add(new Separator());
        foreach (var kv in S.BusquedasGuardadas.OrderBy(k => k.Key, NaturalComparer.Instance))
        {
            var key = kv.Key;
            var value = kv.Value;
            var item = new MenuItem { Header = key.Replace("_", "__") };
            var load = new MenuItem { Header = "Usar" };
            load.Click += (s, e) =>
            {
                var parts = value.Split("|||");
                rule.Buscar = parts.Length > 0 ? parts[0] : "";
                rule.ReemplazarPor = parts.Length > 1 ? parts[1] : "";
                if (parts.Length > 2 && parts[2].Length >= 3)
                {
                    rule.UsarRegex = parts[2][0] == '1';
                    rule.DistinguirMayusculas = parts[2][1] == '1';
                    rule.ReemplazarTodas = parts[2][2] == '1';
                }
                Build();
                Changed();
            };
            var del = new MenuItem { Header = "Borrar" };
            del.Click += (s, e) => { S.BusquedasGuardadas.Remove(key); S.Save(); };
            item.Items.Add(load);
            item.Items.Add(del);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }
}
