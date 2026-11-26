using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using SuperRename.Core;

namespace SuperRename;

/// <summary>Ventana de opciones. Los cambios se guardan solo al pulsar «Aceptar».</summary>
public sealed class OptionsWindow : Window
{
    static Settings S => App.Settings;

    readonly MainWindow main;
    readonly List<Action> commits = new();
    readonly ListBox nav;
    readonly ContentControl page;
    readonly Dictionary<string, Func<UIElement>> pages = new();

    public OptionsWindow(MainWindow owner)
    {
        main = owner;
        Owner = owner;
        Title = "Opciones";
        Width = 900;
        Height = 680;
        MinWidth = 700;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        pages["General"] = PageGeneral;
        pages["Renombrar"] = PageRename;
        pages["Inicio"] = PageStartup;
        pages["Apariencia"] = PageAppearance;
        pages["Arrastrar y soltar"] = PageDrag;
        pages["Atajos de teclado"] = PageShortcuts;
        pages["Historial"] = PageHistory;

        // Cada página se construye una sola vez para que sus cambios se conserven al cambiar de página.
        var built = new Dictionary<string, UIElement>();
        nav = new ListBox { Width = 210, BorderThickness = new Thickness(0), Margin = new Thickness(8, 12, 0, 12), Background = Brushes.Transparent };
        foreach (var name in pages.Keys) nav.Items.Add(new ListBoxItem { Content = name, Padding = new Thickness(10, 7, 10, 7) });
        page = new ContentControl();
        nav.SelectionChanged += (s, e) =>
        {
            var name = (nav.SelectedItem as ListBoxItem)?.Content as string;
            if (name == null) return;
            if (!built.TryGetValue(name, out var el))
            {
                var sp = new StackPanel { Margin = new Thickness(24, 16, 24, 16) };
                sp.Children.Add(Ui.Label(name, 20, true, 14));
                sp.Children.Add(pages[name]());
                el = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                built[name] = el;
            }
            page.Content = el;
        };

        var ok = Ui.Button("Aceptar", () =>
        {
            foreach (var c in commits) c();
            DialogResult = true;
        }, accent: true, minWidth: 110);
        var cancel = Ui.Button("Cancelar", () => DialogResult = false, minWidth: 110);
        cancel.IsCancel = true;
        var note = new TextBlock
        {
            Text = "La configuración se guarda en superRename.json, junto al programa.",
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)Application.Current.FindResource("MutedBrush")
        };
        var bottom = new DockPanel { Margin = new Thickness(20, 10, 8, 14) };
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(ok);
        right.Children.Add(cancel);
        DockPanel.SetDock(right, Dock.Right);
        bottom.Children.Add(right);
        bottom.Children.Add(note);

        var root = new DockPanel();
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        DockPanel.SetDock(nav, Dock.Left);
        root.Children.Add(nav);
        root.Children.Add(page);
        Content = root;
        nav.SelectedIndex = 0;
    }

    /// <summary>Registra un valor provisional que se aplica a la configuración al pulsar «Aceptar».</summary>
    T Pending<T>(T initial, Action<T> apply, out Func<T> get, out Action<T> set)
    {
        var box = new T[] { initial };
        get = () => box[0];
        set = v => box[0] = v;
        commits.Add(() => apply(box[0]));
        return initial;
    }

    CheckBox Check(string text, bool value, Action<bool> apply)
    {
        Pending(value, apply, out _, out var set);
        return Ui.Check(text, value, set);
    }

    TextBox Text(string value, Action<string> apply, double width = double.NaN)
    {
        Pending(value, apply, out _, out var set);
        return Ui.Text(value, set, width);
    }

    Panel Radios<T>(T value, Action<T> apply, bool horizontal, params (T, string)[] options)
    {
        Pending(value, apply, out _, out var set);
        return Ui.Radios(value, set, horizontal, options);
    }

    static StackPanel Stack(params UIElement[] children)
    {
        var sp = new StackPanel();
        foreach (var c in children) sp.Children.Add(c);
        return sp;
    }

    UIElement Section(string title, params UIElement[] children)
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.Label(title, 14, true, 8));
        foreach (var c in children) sp.Children.Add(c);
        return Ui.Card(sp);
    }

    UIElement PathPicker(string value, Action<string> apply, bool file, string filter = null)
    {
        Pending(value, apply, out _, out var set);
        var tb = Ui.Text(value, set);
        tb.Margin = new Thickness(0);
        var browse = new Button { Content = "…", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(6, 0, 0, 0) };
        browse.Click += (s, e) =>
        {
            if (file)
            {
                var dlg = new OpenFileDialog { Filter = filter ?? "Programas (*.exe)|*.exe|Todos (*.*)|*.*" };
                if (dlg.ShowDialog(this) == true) tb.Text = dlg.FileName;
            }
            else
            {
                var f = Ui.PickFolder(this, "Elegir carpeta", tb.Text);
                if (f != null) tb.Text = f;
            }
        };
        var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(browse, Dock.Right);
        dock.Children.Add(browse);
        dock.Children.Add(tb);
        return dock;
    }

    // ───────── Páginas ─────────

    UIElement PageGeneral()
    {
        var status = new TextBlock { Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
        void Refresh() => status.Text = ExplorerIntegration.IsInstalled()
            ? "Activado: aparece «Abrir con superRename» al hacer clic derecho en archivos y carpetas."
            : "Desactivado.";
        Refresh();
        var install = Ui.Button("Activar", () =>
        {
            try { ExplorerIntegration.Install(Environment.ProcessPath ?? Path.Combine(App.ExeFolder, "superRename.exe")); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "superRename", MessageBoxButton.OK, MessageBoxImage.Warning); }
            Refresh();
        });
        var uninstall = Ui.Button("Quitar", () => { ExplorerIntegration.Uninstall(); Refresh(); });

        return Stack(
            Section("Integración con el Explorador de Windows",
                status,
                Ui.Row(install, uninstall),
                Ui.Hint("Se guarda solo para tu usuario de Windows. Si mueves el programa a otra carpeta, vuelve a pulsar «Activar»."),
                Check("Al abrir desde el Explorador, cargar el conjunto de reglas predeterminado", S.CargarPresetAlAbrirDesdeExplorador, v => S.CargarPresetAlAbrirDesdeExplorador = v)),
            Section("Doble clic en un archivo",
                Radios(S.DobleClicArchivo, v => S.DobleClicArchivo = v, true, (DobleClicArchivo.Abrir, "Abrirlo"), (DobleClicArchivo.RenombrarAMano, "Renombrarlo a mano"))),
            Section("Doble clic en una carpeta de la lista",
                Radios(S.DobleClicCarpeta, v => S.DobleClicCarpeta = v, true, (DobleClicCarpeta.CambiarCarpeta, "Entrar en ella"), (DobleClicCarpeta.RenombrarAMano, "Renombrarla a mano"))),
            Section("Editor de etiquetas externo (opcional)",
                PathPicker(S.EditorEtiquetasExterno, v => S.EditorEtiquetasExterno = v, true),
                Ui.Hint("Por ejemplo Mp3tag. Se abre con el menú contextual de la lista. El panel «Etiquetas» de la derecha no lo necesita.")));
    }

    UIElement PageRename()
    {
        var preview = new TextBlock { Margin = new Thickness(0, 0, 0, 8), Foreground = (Brush)Application.Current.FindResource("MutedBrush") };
        Pending(S.Motor.FormatoFecha, v => S.Motor.FormatoFecha = v, out _, out var setDate);
        var dateBox = Ui.Text(S.Motor.FormatoFecha, v =>
        {
            setDate(v);
            try { preview.Text = "Vista previa: " + DateTime.Now.ToString(string.IsNullOrEmpty(v) ? "yyyy-MM-dd" : v, TextUtil.Es); }
            catch { preview.Text = "Formato no válido"; }
        }, 240);
        try { preview.Text = "Vista previa: " + DateTime.Now.ToString(S.Motor.FormatoFecha, TextUtil.Es); } catch { }

        return Stack(
            Section("Nombres repetidos",
                Check("Añadir un sufijo cuando el nombre ya existe (en vez de marcarlo como error)", S.Motor.SufijoDuplicados, v => S.Motor.SufijoDuplicados = v),
                Ui.Label("Formato del sufijo (# = número)", 12),
                Text(S.Motor.FormatoSufijo, v => S.Motor.FormatoSufijo = v, 120),
                Ui.Hint("Ejemplo: con «_(#)», foto.jpg pasa a foto_(1).jpg.")),
            Section("Formato de fecha para {fecha}, {creado}, {hoy} y {exif:fecha}",
                dateBox, preview,
                Ui.Hint("yyyy año · MM mes · dd día · HH hora · mm minutos · ss segundos. No uses «:» porque Windows no lo admite en nombres.")),
            Section("Caracteres no válidos",
                Check("Sustituir \\ / : * ? \" < > | por:", S.Motor.SustituirInvalidos, v => S.Motor.SustituirInvalidos = v),
                Text(S.Motor.CaracterSustitucion, v => S.Motor.CaracterSustitucion = v, 60)),
            Section("Otros",
                Check("Ordenar por carpeta antes de renombrar", S.OrdenarPorCarpetaAntesDeRenombrar, v => S.OrdenarPorCarpetaAntesDeRenombrar = v),
                Check("Ignorar la «extensión» de las carpetas (Mi.carpeta es un nombre entero)", S.Motor.IgnorarExtensionCarpetas, v => S.Motor.IgnorarExtensionCarpetas = v),
                Check("Auto Zero Fill: ajustar las cifras del contador al número de elementos (128 → 001…128)", S.Motor.AutoZeroFill, v => S.Motor.AutoZeroFill = v),
                Check("Agrupar por nombre: foto.jpg y foto.raw reciben el mismo número", S.Motor.AgruparPorNombre, v => S.Motor.AgruparPorNombre = v)));
    }

    UIElement PageStartup()
    {
        return Stack(
            Section("Carpeta al abrir el programa",
                Radios(S.CarpetaInicio, v => S.CarpetaInicio = v, false,
                    (CarpetaInicio.Ultima, "La última carpeta usada"),
                    (CarpetaInicio.Personalizada, "Esta carpeta:"),
                    (CarpetaInicio.Actual, "La carpeta desde la que se abre el programa")),
                PathPicker(S.CarpetaPersonalizada, v => S.CarpetaPersonalizada = v, false)),
            Section("Árbol de carpetas",
                Check("Al cambiar de carpeta, mostrarla en el árbol", S.ActualizarArbol, v => S.ActualizarArbol = v)));
    }

    UIElement PageAppearance()
    {
        var fonts = new ComboBox { IsEditable = true, Width = 240, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
        fonts.ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(n => n).ToList();
        fonts.Text = S.FuenteLista;
        commits.Add(() => { if (!string.IsNullOrWhiteSpace(fonts.Text)) S.FuenteLista = fonts.Text.Trim(); });

        Pending(S.TamanoFuente, v => S.TamanoFuente = v, out _, out var setSize);
        var size = Ui.Text(S.TamanoFuente.ToString("0.#"), v => { if (double.TryParse(v, out var d)) setSize(Math.Clamp(d, 8, 28)); }, 70);

        UIElement ColorRow(string label, string value, Action<string> apply)
        {
            Pending(value, apply, out _, out var set);
            var swatch = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 8, 8), BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray };
            void Paint(string hex)
            {
                try { swatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
                catch { swatch.Background = Brushes.Transparent; }
            }
            Paint(value);
            var tb = Ui.Text(value, v => { set(v); Paint(v); }, 110);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(swatch);
            row.Children.Add(tb);
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10, 6, 0, 0) });
            return row;
        }

        return Stack(
            Section("Tema",
                Radios(S.Tema, v => S.Tema = v, true, (Tema.Sistema, "Como Windows"), (Tema.Claro, "Claro"), (Tema.Oscuro, "Oscuro"))),
            Section("Lista de archivos",
                Ui.Label("Fuente", 12), fonts,
                Ui.Label("Tamaño", 12), size,
                ColorRow("Color de los elementos que cambian", S.ColorCambiado, v => S.ColorCambiado = v),
                ColorRow("Color de las carpetas", S.ColorCarpeta, v => S.ColorCarpeta = v),
                Ui.Hint("Colores en formato #RRGGBB, por ejemplo #0F7B0F.")),
            Section("Árbol de carpetas",
                Check("Mostrar iconos", S.MostrarIconos, v => S.MostrarIconos = v),
                Check("Mostrar carpetas ocultas", S.ArbolCarpetasOcultas, v => S.ArbolCarpetasOcultas = v),
                Check("Desplegar la carpeta al seleccionarla", S.ArbolExpandirAuto, v => S.ArbolExpandirAuto = v)),
            Section("Distribución",
                Radios(S.Distribucion, v => S.Distribucion = v, true, (1, "Reglas a la izquierda"), (2, "Reglas debajo de la lista"))));
    }

    UIElement PageDrag()
    {
        return Stack(
            Section("Al arrastrar carpetas a la ventana, añadir",
                Check("La propia carpeta (para renombrarla)", S.ArrastrarCarpetas, v => S.ArrastrarCarpetas = v),
                Check("Los archivos que contiene", S.ArrastrarArchivos, v => S.ArrastrarArchivos = v),
                Check("El contenido de sus subcarpetas", S.ArrastrarSubcarpetas, v => S.ArrastrarSubcarpetas = v),
                Check("Vaciar la lista antes de añadir", S.VaciarAntesDeArrastrar, v => S.VaciarAntesDeArrastrar = v),
                Ui.Hint("Mientras arrastras: con Ctrl se añaden solo los archivos; con Alt, también las subcarpetas.")));
    }

    UIElement PageShortcuts()
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.Hint("Haz clic en un cuadro y pulsa la combinación de teclas. Retroceso lo deja vacío."));
        var boxes = new List<(ActionDef action, TextBox box)>();
        foreach (var a in main.Actions)
        {
            var tb = new TextBox { Text = main.GestureFor(a.Id), Width = 170, IsReadOnly = true, Margin = new Thickness(0, 0, 12, 6) };
            tb.PreviewKeyDown += (s, e) =>
            {
                e.Handled = true;
                if (e.Key == Key.Back && Keyboard.Modifiers == ModifierKeys.None) { tb.Text = ""; return; }
                if (e.Key == Key.Tab) { e.Handled = false; return; }
                var g = Gestures.FromEvent(e);
                if (g.Length > 0) tb.Text = g;
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(tb);
            row.Children.Add(new TextBlock { Text = a.Label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 6) });
            sp.Children.Add(row);
            boxes.Add((a, tb));
        }
        sp.Children.Add(Ui.Button("Restablecer los atajos", () => { foreach (var (a, tb) in boxes) tb.Text = Gestures.Normalize(a.DefaultGesture); }));
        commits.Add(() =>
        {
            S.Atajos.Clear();
            foreach (var (a, tb) in boxes)
            {
                var g = Gestures.Normalize(tb.Text);
                if (g != Gestures.Normalize(a.DefaultGesture)) S.Atajos[a.Id] = g;
            }
        });
        return Ui.Card(sp);
    }

    UIElement PageHistory()
    {
        var clearPending = false;
        commits.Add(() =>
        {
            if (!clearPending) return;
            S.Rutas.Clear();
            S.Filtros.Clear();
            S.Exclusiones.Clear();
            S.Busquedas.Clear();
        });
        var info = new TextBlock { Margin = new Thickness(0, 6, 0, 0), FontSize = 12 };
        return Stack(
            Section("Recordar lo último que se ha escrito en",
                Check("Ruta", S.HistorialRuta, v => S.HistorialRuta = v),
                Check("Filtro", S.HistorialFiltro, v => S.HistorialFiltro = v),
                Check("Excluir", S.HistorialExcluir, v => S.HistorialExcluir = v),
                Check("Buscar (regla Reemplazar)", S.HistorialReemplazo, v => S.HistorialReemplazo = v),
                Ui.Button("Borrar el historial", () => { clearPending = true; info.Text = "Se borrará al pulsar «Aceptar»."; }),
                info));
    }
}
