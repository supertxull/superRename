using System.IO;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using SuperRename.Core;

namespace SuperRename;

public partial class MainWindow : Window
{
    static Settings S => App.Settings;

    readonly ItemCollection Items = new();
    readonly ObservableCollection<RuleRow> ruleRows = new();
    readonly History history;
    readonly List<string> errorLog = new();
    readonly DispatcherTimer previewTimer;
    readonly DispatcherTimer selectionTimer;
    readonly string[] startArgs;
    readonly Dictionary<string, ActionDef> shortcutMap = new(StringComparer.OrdinalIgnoreCase);
    List<ActionDef> actions;

    string currentFolder;
    int addCounter;
    bool busy;
    bool suppressTree;
    CancellationTokenSource scanCts;

    bool previewRunning, previewPending;
    TaskCompletionSource<bool> previewDone;

    public MainWindow(string[] args)
    {
        InitializeComponent();
        startArgs = args ?? Array.Empty<string>();
        history = new History(Path.Combine(App.DataFolder, "superRename.historial.json"));

        previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        previewTimer.Tick += (s, e) => { previewTimer.Stop(); _ = RunPreviewAsync(); };
        selectionTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        selectionTimer.Tick += (s, e) => { selectionTimer.Stop(); UpdateSidePanels(); };

        Width = Math.Max(MinWidth, S.VentanaAncho);
        Height = Math.Max(MinHeight, S.VentanaAlto);
        if (S.VentanaMaximizada) WindowState = WindowState.Maximized;

        FileGrid.ItemsSource = Items;
        StyleCheckColumnHeader();
        RulesList.ItemsSource = ruleRows;
        ApplyListFont();

        LoadScanOptionsToUi();
        RefreshHistoryCombos();
        BuildTree();
        BuildActions();
        ApplyLayout();
        RefreshRules();
        UpdatePresetName();
        UpdateStatus();

        PreviewKeyDown += Window_PreviewKeyDown;
        DragOver += Window_DragOver;
        Drop += Window_Drop;
        Loaded += Window_Loaded;
        Closing += Window_Closing;
    }

    // ═════════════════════════ Inicio y cierre ═════════════════════════

    void Window_Loaded(object sender, RoutedEventArgs e)
    {
        var real = startArgs.Where(a => !a.StartsWith("--")).ToArray();
        if (real.Length > 0)
        {
            HandleExternalArgs(startArgs);
            return;
        }
        string start = S.CarpetaInicio switch
        {
            CarpetaInicio.Personalizada => S.CarpetaPersonalizada,
            CarpetaInicio.Actual => Environment.CurrentDirectory,
            _ => S.UltimaCarpeta
        };
        if (!string.IsNullOrWhiteSpace(start) && System.IO.Directory.Exists(start)) _ = LoadFolder(start);
    }

    /// <summary>Archivos o carpetas recibidos al abrir el programa o desde otra ventana (menú del Explorador).</summary>
    public void HandleExternalArgs(string[] args)
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        bool fromExplorer = args.Any(a => a == "--explorer");
        var paths = args.Where(a => !a.StartsWith("--"))
                        .Where(p => File.Exists(p) || System.IO.Directory.Exists(p))
                        .ToList();
        if (fromExplorer && S.CargarPresetAlAbrirDesdeExplorador && !string.IsNullOrEmpty(S.PresetPredeterminado))
            LoadPreset(S.PresetPredeterminado, quiet: true);
        if (paths.Count == 1 && System.IO.Directory.Exists(paths[0]))
            _ = LoadFolder(paths[0]);
        else if (paths.Count > 0)
            _ = AddPaths(paths, includeFolderItself: false, includeFiles: true, subfolders: false, clearFirst: false);
    }

    void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        S.VentanaMaximizada = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal)
        {
            S.VentanaAncho = Width;
            S.VentanaAlto = Height;
        }
        SaveScanOptionsFromUi();
        S.Save();
    }

    // ═════════════════════════ Atajos de teclado ═════════════════════════

    void BuildActions()
    {
        actions = new List<ActionDef>
        {
            new() { Id = "AddFiles", Label = "Añadir archivos", DefaultGesture = "Ctrl+F", Run = AddFilesDialog },
            new() { Id = "AddFolder", Label = "Añadir carpeta", DefaultGesture = "Ctrl+D", Run = AddFolderDialog },
            new() { Id = "Options", Label = "Opciones", DefaultGesture = "Ctrl+O", Run = ShowOptions },
            new() { Id = "AddFavorite", Label = "Añadir a favoritos", DefaultGesture = "Ctrl+T", Run = AddFavorite },
            new() { Id = "OrganizeFavorites", Label = "Organizar favoritos", DefaultGesture = "Ctrl+G", Run = OrganizeFavorites },
            new() { Id = "Viewer", Label = "Visor de imágenes", DefaultGesture = "Ctrl+P", Run = ToggleViewer },
            new() { Id = "ToggleTree", Label = "Mostrar/ocultar carpetas", DefaultGesture = "Ctrl+S", Run = ToggleTree },
            new() { Id = "TogglePanel", Label = "Mostrar/ocultar etiquetas e imagen", DefaultGesture = "Ctrl+E", Run = TogglePanel },
            new() { Id = "CopyMove", Label = "Copiar/mover a carpeta", DefaultGesture = "Ctrl+M", Run = ShowCopyMove },
            new() { Id = "Rename", Label = "Renombrar", DefaultGesture = "F9", Run = () => _ = DoRename() },
            new() { Id = "RenameManual", Label = "Renombrar a mano", DefaultGesture = "F2", Run = RenameManual },
            new() { Id = "Undo", Label = "Deshacer", DefaultGesture = "Ctrl+Z", Run = () => _ = UndoAsync(1), TextConflict = true },
            new() { Id = "SelectAll", Label = "Seleccionar todo", DefaultGesture = "Ctrl+A", Run = SelectAll, TextConflict = true },
            new() { Id = "CopyList", Label = "Copiar lista", DefaultGesture = "Ctrl+C", Run = CopyList, TextConflict = true },
            new() { Id = "PasteList", Label = "Pegar lista", DefaultGesture = "Ctrl+V", Run = PasteList, TextConflict = true },
            new() { Id = "Invert", Label = "Invertir selección", DefaultGesture = "Ctrl+I", Run = InvertSelection, TextConflict = true },
            new() { Id = "Remove", Label = "Quitar seleccionados", DefaultGesture = "Supr", Run = RemoveSelected, TextConflict = true },
            new() { Id = "Clear", Label = "Vaciar lista", DefaultGesture = "Ctrl+Supr", Run = ClearList, TextConflict = true },
            new() { Id = "Refresh", Label = "Actualizar", DefaultGesture = "F5", Run = () => _ = RefreshList() },
            new() { Id = "Execute", Label = "Ejecutar (abrir) el archivo", DefaultGesture = "Intro", Run = ExecuteSelected, TextConflict = true },
            new() { Id = "SaveTags", Label = "Guardar etiquetas", DefaultGesture = "Ctrl+Mayús+S", Run = () => _ = SaveTags() },
            new() { Id = "AddRule", Label = "Añadir regla", DefaultGesture = "Ctrl+N", Run = ShowAddRuleMenu },
            new() { Id = "Help", Label = "Ayuda", DefaultGesture = "F1", Run = () => ShowHelp() }
        };
        ApplyShortcuts();
    }

    public IReadOnlyList<ActionDef> Actions => actions;

    public string GestureFor(string id) =>
        S.Atajos.TryGetValue(id, out var g) && !string.IsNullOrWhiteSpace(g)
            ? Gestures.Normalize(g)
            : Gestures.Normalize(actions.First(a => a.Id == id).DefaultGesture);

    public void ApplyShortcuts()
    {
        shortcutMap.Clear();
        foreach (var a in actions)
        {
            var g = GestureFor(a.Id);
            if (g.Length > 0 && !shortcutMap.ContainsKey(g)) shortcutMap[g] = a;
        }
        void Set(MenuItem mi, string id) { if (mi != null) mi.InputGestureText = GestureFor(id); }
        Set(MiAddFiles, "AddFiles");
        Set(MiAddFolder, "AddFolder");
        Set(MiRename, "Rename");
        Set(MiRenameManual, "RenameManual");
        Set(MiUndo, "Undo");
        Set(MiSelectAll, "SelectAll");
        Set(MiCopyList, "CopyList");
        Set(MiPasteList, "PasteList");
        Set(MiInvert, "Invert");
        Set(MiRemove, "Remove");
        Set(MiClear, "Clear");
        Set(MiRefresh, "Refresh");
        Set(MiAddFavorite, "AddFavorite");
        Set(MiOrganizeFavorites, "OrganizeFavorites");
        Set(MiOptions, "Options");
        Set(MiViewer, "Viewer");
        Set(MiCopyMove, "CopyMove");
        Set(MiToggleTree, "ToggleTree");
        Set(MiTogglePanel, "TogglePanel");
        Set(MiHelp, "Help");
        RenameButton.ToolTip = "Aplicar los cambios (" + GestureFor("Rename") + ")";
    }

    void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var g = Gestures.FromEvent(e);
        if (g.Length == 0 || !shortcutMap.TryGetValue(g, out var action)) return;
        if (action.TextConflict)
        {
            // Mientras se escribe en un cuadro de texto, esas teclas son para el texto.
            if (Keyboard.FocusedElement is TextBox || Keyboard.FocusedElement is PasswordBox) return;
            // Las acciones de la lista solo actúan si la lista (o nada en concreto) tiene el foco.
            if (action.Id is "Remove" or "Execute" or "SelectAll" or "Invert" or "CopyList" or "PasteList" or "Clear")
            {
                if (!FileGrid.IsKeyboardFocusWithin && Keyboard.FocusedElement is not Window) return;
            }
        }
        e.Handled = true;
        action.Run();
    }

    void FileGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Los atajos se gestionan en la ventana; aquí solo se evita que Intro salte de fila.
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        switch (e.Key)
        {
            case Key.Return:
                e.Handled = true;
                break;
            case Key.Escape:
                FileGrid.UnselectAll();
                e.Handled = true;
                break;
            case Key.Space:
            {
                // Espacio marca o desmarca los elementos resaltados.
                var sel = FileGrid.SelectedItems.Cast<FileItem>().ToList();
                if (sel.Count == 0) return;
                SetMarked(sel, !sel.All(i => i.Marcado));
                e.Handled = true;
                break;
            }
        }
    }

    // ═════════════════════════ Casillas: qué se renombra ═════════════════════════

    void SetMarked(IEnumerable<FileItem> items, bool value)
    {
        foreach (var it in items) it.Marcado = value;
        UpdateCheckAll();
        SchedulePreview();
    }

    void CheckAll_Click(object sender, RoutedEventArgs e)
    {
        bool allMarked = Items.Count > 0 && Items.All(i => i.Marcado);
        SetMarked(Items, !allMarked);
    }

    void RowCheck_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not FileItem it) return;
        // Si la fila forma parte de una selección de varias, el cambio se aplica a todas.
        var sel = FileGrid.SelectedItems.Cast<FileItem>().ToList();
        if (sel.Count > 1 && sel.Contains(it)) SetMarked(sel, it.Marcado);
        else { UpdateCheckAll(); SchedulePreview(); }
    }

    void MarkSelected_Click(object sender, RoutedEventArgs e)
    {
        var sel = FileGrid.SelectedItems.Cast<FileItem>().ToList();
        switch ((sender as MenuItem)?.Tag as string)
        {
            case "on": SetMarked(sel, true); break;
            case "off": SetMarked(sel, false); break;
            case "only":
                var set = new HashSet<FileItem>(sel);
                foreach (var it in Items) it.Marcado = set.Contains(it);
                UpdateCheckAll();
                SchedulePreview();
                break;
        }
    }

    void UpdateCheckAll()
    {
        int marked = Items.Count(i => i.Marcado);
        CheckAll.IsChecked = Items.Count == 0 || marked == 0 ? false : marked == Items.Count ? true : (bool?)null;
    }

    void FileGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Clic en la zona vacía de la lista: quitar la selección.
        var d = e.OriginalSource as DependencyObject;
        if (FindAncestor<DataGridRow>(d) == null && FindAncestor<DataGridColumnHeader>(d) == null && FindAncestor<ScrollBar>(d) == null)
            FileGrid.UnselectAll();
    }

    // ═════════════════════════ Distribución y paneles ═════════════════════════

    void ApplyLayout()
    {
        CenterGrid.RowDefinitions.Clear();
        CenterGrid.ColumnDefinitions.Clear();
        if (S.Distribucion == 2)
        {
            CenterGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 160 });
            CenterGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            CenterGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(230), MinHeight = 120 });
            Grid.SetColumn(ListPanel, 0); Grid.SetRow(ListPanel, 0);
            Grid.SetColumn(CenterSplitter, 0); Grid.SetRow(CenterSplitter, 1);
            Grid.SetColumn(RulesPanel, 0); Grid.SetRow(RulesPanel, 2);
            CenterSplitter.ResizeDirection = GridResizeDirection.Rows;
            CenterSplitter.Height = 8;
            CenterSplitter.Width = double.NaN;
            CenterSplitter.HorizontalAlignment = HorizontalAlignment.Stretch;
            CenterSplitter.VerticalAlignment = VerticalAlignment.Stretch;
        }
        else
        {
            CenterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(320), MinWidth = 220 });
            CenterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            CenterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 300 });
            Grid.SetRow(RulesPanel, 0); Grid.SetColumn(RulesPanel, 0);
            Grid.SetRow(CenterSplitter, 0); Grid.SetColumn(CenterSplitter, 1);
            Grid.SetRow(ListPanel, 0); Grid.SetColumn(ListPanel, 2);
            CenterSplitter.ResizeDirection = GridResizeDirection.Columns;
            CenterSplitter.Width = 8;
            CenterSplitter.Height = double.NaN;
            CenterSplitter.HorizontalAlignment = HorizontalAlignment.Stretch;
            CenterSplitter.VerticalAlignment = VerticalAlignment.Stretch;
        }
        MiLayout1.IsChecked = S.Distribucion != 2;
        MiLayout2.IsChecked = S.Distribucion == 2;

        bool tree = S.MostrarArbol;
        TreePanel.Visibility = tree ? Visibility.Visible : Visibility.Collapsed;
        TreeSplitter.Visibility = TreePanel.Visibility;
        TreeColumn.Width = tree ? new GridLength(230) : new GridLength(0);
        TreeSplitColumn.Width = tree ? new GridLength(8) : new GridLength(0);

        bool right = S.MostrarPanelDerecho;
        RightPanel.Visibility = right ? Visibility.Visible : Visibility.Collapsed;
        RightSplitter.Visibility = RightPanel.Visibility;
        RightColumn.Width = right ? new GridLength(340) : new GridLength(0);
        RightSplitColumn.Width = right ? new GridLength(8) : new GridLength(0);

        MiAutoZero.IsChecked = S.Motor.AutoZeroFill;
        MiToggleTree.IsChecked = S.MostrarArbol;
        MiTogglePanel.IsChecked = S.MostrarPanelDerecho;
    }

    public void ApplyListFont()
    {
        try { FileGrid.FontFamily = new FontFamily(string.IsNullOrWhiteSpace(S.FuenteLista) ? "Segoe UI" : S.FuenteLista); } catch { }
        FileGrid.FontSize = Math.Clamp(S.TamanoFuente, 8, 28);
    }

    /// <summary>Cabecera de la columna de casillas sin márgenes, para que la casilla quede centrada y entera.</summary>
    void StyleCheckColumnHeader()
    {
        var baseHeader = TryFindResource(typeof(DataGridColumnHeader)) as Style;
        var hs = new Style(typeof(DataGridColumnHeader), baseHeader);
        hs.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        hs.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Center));
        hs.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
        CheckColumn.HeaderStyle = hs;
    }

    void TogglePanel_Click(object sender, RoutedEventArgs e) => TogglePanel();

    void TogglePanel()
    {
        S.MostrarPanelDerecho = !S.MostrarPanelDerecho;
        ApplyLayout();
        UpdateSidePanels();
    }

    void ToggleTree()
    {
        S.MostrarArbol = !S.MostrarArbol;
        ApplyLayout();
    }

    void ToggleViewer()
    {
        if (S.MostrarPanelDerecho && RightTabs.SelectedItem == ImageTab)
        {
            S.MostrarPanelDerecho = false;
        }
        else
        {
            S.MostrarPanelDerecho = true;
            RightTabs.SelectedItem = ImageTab;
        }
        ApplyLayout();
        UpdateSidePanels();
    }

    void SetBusy(bool on, string text = null)
    {
        busy = on;
        Busy.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (text != null) StatusText.Text = text;
        RenameButton.IsEnabled = !on && Items.Any(i => i.State == ItemState.Cambia || (S.Destino != DestinoModo.EnSuSitio && i.Marcado && i.State != ItemState.Error));
        Mouse.OverrideCursor = on ? Cursors.AppStarting : null;
    }

    void UpdateStatus()
    {
        int total = Items.Count;
        int change = 0, err = 0, same = 0;
        foreach (var i in Items)
        {
            switch (i.State)
            {
                case ItemState.Cambia: change++; break;
                case ItemState.Error: err++; break;
                default: same++; break;
            }
        }
        CountTotal.Text = total == 1 ? "1 elemento" : $"{total} elementos";
        CountChange.Text = $"{change} cambiarán";
        CountError.Text = err == 1 ? "1 error" : $"{err} errores";
        CountSame.Text = $"{same} sin cambios";
        UpdateCheckAll();

        int target = S.Destino == DestinoModo.EnSuSitio ? change : Items.Count(i => i.Marcado && i.State != ItemState.Error);
        string verb = S.Destino switch { DestinoModo.Copiar => "Copiar", DestinoModo.Mover => "Mover", _ => "Renombrar" };
        RenameButton.Content = target == 0 ? verb : $"{verb} {target} {(target == 1 ? "elemento" : "elementos")}";
        RenameButton.IsEnabled = !busy && target > 0;
        UndoButton.IsEnabled = history.Entries.Count > 0;
        UndoMenuButton.IsEnabled = history.Entries.Count > 0;

        if (!busy)
        {
            int sel = FileGrid.SelectedItems.Count;
            string dest = S.Destino switch
            {
                DestinoModo.Copiar => "copiar a " + S.CarpetaDestino,
                DestinoModo.Mover => "mover a " + S.CarpetaDestino,
                _ => "renombrar en el sitio"
            };
            int marked = Items.Count(i => i.Marcado);
            StatusText.Text = total == 0
                ? "Arrastra archivos o carpetas a la ventana, o elige una carpeta."
                : $"{marked} de {total} marcados · {sel} resaltados · Destino: {dest}" + (currentFolder != null ? " · " + currentFolder : "");
        }
    }

    // ═════════════════════════ Árbol de carpetas ═════════════════════════

    void BuildTree()
    {
        FolderTree.Items.Clear();
        void Root(string header, string path, string glyph)
        {
            if (!string.IsNullOrEmpty(path) && System.IO.Directory.Exists(path)) FolderTree.Items.Add(MakeNode(header, path, glyph));
        }
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Root("Escritorio", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "\uE8B7");
        Root("Documentos", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "\uE8B7");
        Root("Descargas", Path.Combine(profile, "Downloads"), "\uE8B7");
        Root("Imágenes", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "\uE8B7");
        Root("Música", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "\uE8B7");
        Root("Vídeos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "\uE8B7");

        var pc = new TreeViewItem { Header = NodeHeader("Este equipo", "\uE7F8"), IsExpanded = true };
        foreach (var d in DriveInfo.GetDrives())
        {
            string label = d.Name.TrimEnd('\\');
            try
            {
                if (d.DriveType != DriveType.Network && d.IsReady && !string.IsNullOrWhiteSpace(d.VolumeLabel))
                    label = $"{d.VolumeLabel} ({label})";
            }
            catch { }
            pc.Items.Add(MakeNode(label, d.RootDirectory.FullName, d.DriveType == DriveType.Network ? "\uE8CE" : "\uEDA2"));
        }
        FolderTree.Items.Add(pc);
    }

    TreeViewItem MakeNode(string header, string path, string glyph)
    {
        var item = new TreeViewItem { Header = NodeHeader(header, glyph), Tag = path };
        item.Items.Add("…");
        item.Expanded += Node_Expanded;
        return item;
    }

    object NodeHeader(string text, string glyph)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        if (S.MostrarIconos)
        {
            var icon = new TextBlock { Text = glyph, FontSize = 13, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            icon.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
            icon.Foreground = new SolidColorBrush(Color.FromRgb(0xC9, 0x9A, 0x2E));
            sp.Children.Add(icon);
        }
        sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return sp;
    }

    void Node_Expanded(object sender, RoutedEventArgs e)
    {
        if (sender is not TreeViewItem item || e.OriginalSource != item) return;
        EnsureChildren(item);
    }

    void EnsureChildren(TreeViewItem item)
    {
        if (item.Items.Count != 1 || item.Items[0] is not string) return;
        item.Items.Clear();
        if (item.Tag is not string path) return;
        try
        {
            var dirs = new DirectoryInfo(path).EnumerateDirectories("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 })
                .Where(d => S.ArbolCarpetasOcultas || (d.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                .OrderBy(d => d.Name, NaturalComparer.Instance)
                .ToList();
            foreach (var d in dirs) item.Items.Add(MakeNode(d.Name, d.FullName, "\uE8B7"));
        }
        catch
        {
            // Carpeta sin permiso o desconectada: se queda sin hijos.
        }
    }

    void FolderTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (suppressTree) return;
        if (FolderTree.SelectedItem is TreeViewItem { Tag: string path })
        {
            if (S.ArbolExpandirAuto && FolderTree.SelectedItem is TreeViewItem tvi) tvi.IsExpanded = true;
            _ = LoadFolder(path, fromTree: true);
        }
    }

    /// <summary>Despliega el árbol hasta la carpeta indicada (sin volver a cargarla).</summary>
    void RevealInTree(string folder)
    {
        if (!S.ActualizarArbol || string.IsNullOrEmpty(folder)) return;
        suppressTree = true;
        try
        {
            IEnumerable<TreeViewItem> Level(ItemsControl parent) => parent.Items.OfType<TreeViewItem>();
            TreeViewItem best = null;
            int bestLen = -1;
            void Search(ItemsControl parent, int depth)
            {
                foreach (var n in Level(parent))
                {
                    if (n.Tag is string p)
                    {
                        var np = PathUtil.Normalize(p);
                        if ((string.Equals(np, folder, StringComparison.OrdinalIgnoreCase) || PathUtil.IsUnder(folder, np) || (np.EndsWith('\\') && folder.StartsWith(np, StringComparison.OrdinalIgnoreCase)))
                            && np.Length > bestLen)
                        {
                            best = n;
                            bestLen = np.Length;
                        }
                    }
                    else if (depth == 0)
                    {
                        Search(n, depth + 1);
                    }
                }
            }
            Search(FolderTree, 0);
            if (best == null) return;

            var node = best;
            while (true)
            {
                var np = PathUtil.Normalize((string)node.Tag);
                if (string.Equals(np, folder, StringComparison.OrdinalIgnoreCase)) break;
                EnsureChildren(node);
                node.IsExpanded = true;
                var next = Level(node).FirstOrDefault(c => c.Tag is string cp &&
                    (string.Equals(PathUtil.Normalize(cp), folder, StringComparison.OrdinalIgnoreCase) || PathUtil.IsUnder(folder, PathUtil.Normalize(cp))));
                if (next == null) break;
                node = next;
            }
            node.IsSelected = true;
            node.BringIntoView();
        }
        catch
        {
            // Mostrar la carpeta en el árbol es solo una ayuda visual.
        }
        finally
        {
            suppressTree = false;
        }
    }

    // ═════════════════════════ Ruta, filtros y lectura de carpetas ═════════════════════════

    void LoadScanOptionsToUi()
    {
        var o = S.Escaneo;
        FilterBox.Text = string.IsNullOrWhiteSpace(o.Filtro) ? "*.*" : o.Filtro;
        ExcludeBox.Text = o.Excluir ?? "";
        RegexCheck.IsChecked = o.UsarRegex;
        IncArchive.IsChecked = o.Archivo;
        IncHidden.IsChecked = o.Oculto;
        IncReadOnly.IsChecked = o.SoloLectura;
        IncSystem.IsChecked = o.Sistema;
        IncFolders.IsChecked = o.Carpetas;
        IncSubfolders.IsChecked = o.Subcarpetas;
        IncAll.IsChecked = o.Todos;
    }

    ScanOptions SaveScanOptionsFromUi()
    {
        var o = S.Escaneo;
        o.Filtro = string.IsNullOrWhiteSpace(FilterBox.Text) ? "*.*" : FilterBox.Text.Trim();
        o.Excluir = (ExcludeBox.Text ?? "").Trim();
        o.UsarRegex = RegexCheck.IsChecked == true;
        o.Archivo = IncArchive.IsChecked == true;
        o.Oculto = IncHidden.IsChecked == true;
        o.SoloLectura = IncReadOnly.IsChecked == true;
        o.Sistema = IncSystem.IsChecked == true;
        o.Carpetas = IncFolders.IsChecked == true;
        o.Subcarpetas = IncSubfolders.IsChecked == true;
        o.Todos = IncAll.IsChecked == true;
        return new ScanOptions
        {
            Filtro = o.Filtro, Excluir = o.Excluir, UsarRegex = o.UsarRegex, Archivo = o.Archivo, Oculto = o.Oculto,
            SoloLectura = o.SoloLectura, Sistema = o.Sistema, Carpetas = o.Carpetas, Subcarpetas = o.Subcarpetas, Todos = o.Todos
        };
    }

    void RefreshHistoryCombos()
    {
        PathBox.ItemsSource = S.Rutas.ToList();
        FilterBox.ItemsSource = new[] { "*.*", "*.jpg;*.jpeg;*.png;*.heic", "*.mp3;*.flac;*.m4a", "*.pdf", "*.dwg;*.dxf" }.Concat(S.Filtros).Distinct().ToList();
        ExcludeBox.ItemsSource = S.Exclusiones.ToList();
    }

    void RememberFilters()
    {
        if (S.HistorialFiltro) Settings.Remember(S.Filtros, FilterBox.Text?.Trim());
        if (S.HistorialExcluir) Settings.Remember(S.Exclusiones, ExcludeBox.Text?.Trim());
    }

    void PathBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Return) { e.Handled = true; GoToPathBox(); }
    }

    void PathBox_DropDownClosed(object sender, EventArgs e)
    {
        if (PathBox.SelectedItem is string p && !string.Equals(p, currentFolder, StringComparison.OrdinalIgnoreCase)) _ = LoadFolder(p);
    }

    void PathGo_Click(object sender, RoutedEventArgs e) => GoToPathBox();

    void GoToPathBox()
    {
        var p = (PathBox.Text ?? "").Trim().Trim('"');
        if (p.Length == 0) return;
        if (!System.IO.Directory.Exists(p))
        {
            MessageBox.Show(this, $"No existe la carpeta:\n{p}", "superRename", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _ = LoadFolder(p);
    }

    void FilterBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Return) { e.Handled = true; RememberFilters(); _ = RefreshList(); }
    }

    void FilterBox_DropDownClosed(object sender, EventArgs e) => _ = RefreshList();

    void ScanOption_Click(object sender, RoutedEventArgs e) => _ = RefreshList();

    /// <summary>Lee una carpeta y sustituye la lista por su contenido.</summary>
    public async Task LoadFolder(string folder, bool fromTree = false)
    {
        folder = PathUtil.Normalize(folder);
        if (!System.IO.Directory.Exists(folder)) return;
        currentFolder = folder;
        PathBox.Text = folder;
        S.UltimaCarpeta = folder;
        if (S.HistorialRuta)
        {
            Settings.Remember(S.Rutas, folder);
            PathBox.ItemsSource = S.Rutas.ToList();
            PathBox.Text = folder;
        }
        if (!fromTree) RevealInTree(folder);

        var opts = SaveScanOptionsFromUi();
        scanCts?.Cancel();
        var cts = scanCts = new CancellationTokenSource();
        SetBusy(true, "Leyendo " + folder + "…");
        try
        {
            var newItems = await Task.Run(() =>
            {
                var found = FileScanner.Scan(folder, opts, cts.Token);
                var list = new List<FileItem>(found.Count);
                int order = 0;
                foreach (var (path, isFolder) in found)
                {
                    cts.Token.ThrowIfCancellationRequested();
                    var it = FileItem.Create(path, isFolder, ++order);
                    if (it != null) list.Add(it);
                }
                return list;
            }, cts.Token);
            if (cts != scanCts) return;
            addCounter = newItems.Count;
            MetadataCache.Clear();
            var sorted = await Task.Run(() => SortList(newItems));
            if (cts != scanCts) return;
            Items.ReplaceAll(sorted);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            // Por ejemplo, una expresión regular no válida en Filtro o Excluir.
            Log("Leer carpeta: " + ex.Message);
            if (cts == scanCts) StatusText.Text = "No se ha podido leer la carpeta: " + ex.Message;
            return;
        }
        finally
        {
            if (cts == scanCts) SetBusy(false);
        }
        UpdateSortGlyphs();
        await RunPreviewAsync();
    }

    /// <summary>F5: vuelve a leer la carpeta actual (o comprueba los elementos añadidos a mano).</summary>
    async Task RefreshList()
    {
        SaveScanOptionsFromUi();
        if (currentFolder != null && System.IO.Directory.Exists(currentFolder))
        {
            await LoadFolder(currentFolder, fromTree: true);
            return;
        }
        var keep = Items.Where(i => i.Refresh()).ToList();
        Items.ReplaceAll(keep);
        MetadataCache.Clear();
        await RunPreviewAsync();
    }

    /// <summary>Añade archivos y carpetas a la lista (arrastrar, pegar, abrir con…).</summary>
    async Task AddPaths(IEnumerable<string> paths, bool includeFolderItself, bool includeFiles, bool subfolders, bool clearFirst)
    {
        // Se hacen de una en una: al abrir varios archivos desde el Explorador llegan varias peticiones
        // seguidas y, si se solaparan, una podría pisar la lista de la otra.
        await addLock.WaitAsync();
        try { await AddPathsCore(paths, includeFolderItself, includeFiles, subfolders, clearFirst); }
        finally { addLock.Release(); }
    }

    readonly SemaphoreSlim addLock = new(1, 1);

    async Task AddPathsCore(IEnumerable<string> paths, bool includeFolderItself, bool includeFiles, bool subfolders, bool clearFirst)
    {
        var list = paths.ToList();
        if (list.Count == 0) return;
        if (clearFirst) { Items.ReplaceAll(Array.Empty<FileItem>()); currentFolder = null; }
        var opts = SaveScanOptionsFromUi();
        opts.Subcarpetas = subfolders;
        var known = new HashSet<string>(Items.Select(i => i.FullPath), StringComparer.OrdinalIgnoreCase);
        int start = addCounter;
        SetBusy(true, "Añadiendo…");
        List<FileItem> added;
        try
        {
            added = await Task.Run(() =>
            {
                var result = new List<FileItem>();
                int order = start;
                void Add(string p, bool folder)
                {
                    p = PathUtil.Normalize(p);
                    if (!known.Add(p)) return;
                    var it = FileItem.Create(p, folder, ++order);
                    if (it != null) result.Add(it);
                }
                foreach (var raw in list)
                {
                    if (System.IO.Directory.Exists(raw))
                    {
                        if (includeFolderItself) Add(raw, true);
                        if (includeFiles || subfolders)
                        {
                            foreach (var (p, isFolder) in FileScanner.Scan(raw, opts))
                            {
                                if (!isFolder && !includeFiles) continue;
                                Add(p, isFolder);
                            }
                        }
                    }
                    else if (File.Exists(raw))
                    {
                        Add(raw, false);
                    }
                }
                return result;
            });
        }
        catch (Exception ex)
        {
            Log("Añadir: " + ex.Message);
            StatusText.Text = "No se ha podido añadir: " + ex.Message;
            return;
        }
        finally
        {
            SetBusy(false);
        }
        addCounter = start + added.Count;
        var all = Items.Concat(added).ToList();
        Items.ReplaceAll(await Task.Run(() => SortList(all)));
        await RunPreviewAsync();
    }

    void Window_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    void Window_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        e.Handled = true;
        var files = e.Data.GetData(DataFormats.FileDrop) as string[];
        if (files == null || files.Length == 0) return;
        bool folder = S.ArrastrarCarpetas, filesInside = S.ArrastrarArchivos, sub = S.ArrastrarSubcarpetas;
        // Ctrl: solo archivos. Alt: incluir subcarpetas.
        if (e.KeyStates.HasFlag(DragDropKeyStates.ControlKey)) { folder = false; filesInside = true; }
        if (e.KeyStates.HasFlag(DragDropKeyStates.AltKey)) sub = true;
        _ = AddPaths(files, folder, filesInside, sub, S.VaciarAntesDeArrastrar);
    }

    void AddFiles_Click(object sender, RoutedEventArgs e) => AddFilesDialog();
    void AddFolder_Click(object sender, RoutedEventArgs e) => AddFolderDialog();

    void AddFilesDialog()
    {
        var dlg = new OpenFileDialog { Multiselect = true, Title = "Añadir archivos", Filter = "Todos los archivos (*.*)|*.*" };
        if (currentFolder != null) dlg.InitialDirectory = currentFolder;
        if (dlg.ShowDialog(this) == true) _ = AddPaths(dlg.FileNames, false, true, false, false);
    }

    void AddFolderDialog()
    {
        var folder = Ui.PickFolder(this, "Añadir el contenido de una carpeta", currentFolder);
        if (folder != null) _ = AddPaths(new[] { folder }, IncFolders.IsChecked == true, true, IncSubfolders.IsChecked == true, false);
    }

    // ═════════════════════════ Orden de la lista ═════════════════════════

    List<FileItem> SortList(List<FileItem> list)
    {
        IComparer<string> sc = S.OrdenNatural ? NaturalComparer.Instance : StringComparer.CurrentCultureIgnoreCase;
        Comparison<FileItem> cmp = S.Orden switch
        {
            OrdenLista.Nombre => (a, b) => sc.Compare(a.Name, b.Name),
            OrdenLista.NombreNuevo => (a, b) => sc.Compare(a.NewName, b.NewName),
            OrdenLista.Extension => (a, b) => { int c = string.Compare(a.Extension, b.Extension, StringComparison.OrdinalIgnoreCase); return c != 0 ? c : sc.Compare(a.Name, b.Name); },
            OrdenLista.Carpeta => (a, b) => { int c = sc.Compare(a.Directory, b.Directory); return c != 0 ? c : sc.Compare(a.Name, b.Name); },
            OrdenLista.Modificado => (a, b) => a.Modified.CompareTo(b.Modified),
            OrdenLista.Creado => (a, b) => a.Created.CompareTo(b.Created),
            OrdenLista.Tamano => (a, b) => a.Size.CompareTo(b.Size),
            OrdenLista.FechaExif => (a, b) => (MetadataCache.Exif(a.FullPath).Fecha ?? DateTime.MaxValue).CompareTo(MetadataCache.Exif(b.FullPath).Fecha ?? DateTime.MaxValue),
            _ => (a, b) => a.AddOrder.CompareTo(b.AddOrder)
        };
        var comparer = Comparer<FileItem>.Create(cmp);
        return (S.OrdenDescendente ? list.OrderByDescending(x => x, comparer) : list.OrderBy(x => x, comparer)).ToList();
    }

    async Task SortItemsAsync()
    {
        var list = Items.ToList();
        var sorted = await Task.Run(() => SortList(list));
        Items.ReplaceAll(sorted);
        UpdateSortGlyphs();
        SchedulePreview();
    }

    void FileGrid_Sorting(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        OrdenLista? orden = e.Column.SortMemberPath switch
        {
            "Name" => OrdenLista.Nombre,
            "NewName" => OrdenLista.NombreNuevo,
            "Directory" => OrdenLista.Carpeta,
            "Size" => OrdenLista.Tamano,
            "Modified" => OrdenLista.Modificado,
            _ => null
        };
        if (orden == null) return;
        if (S.Orden == orden.Value) S.OrdenDescendente = !S.OrdenDescendente;
        else { S.Orden = orden.Value; S.OrdenDescendente = false; }
        _ = SortItemsAsync();
    }

    void UpdateSortGlyphs()
    {
        foreach (var c in FileGrid.Columns) c.SortDirection = null;
        string member = S.Orden switch
        {
            OrdenLista.Nombre => "Name",
            OrdenLista.NombreNuevo => "NewName",
            OrdenLista.Carpeta => "Directory",
            OrdenLista.Tamano => "Size",
            OrdenLista.Modificado => "Modified",
            _ => null
        };
        var col = member == null ? null : FileGrid.Columns.FirstOrDefault(c => c.SortMemberPath == member);
        if (col != null) col.SortDirection = S.OrdenDescendente ? System.ComponentModel.ListSortDirection.Descending : System.ComponentModel.ListSortDirection.Ascending;
    }

    void MoveSelected(int mode)
    {
        var selected = FileGrid.SelectedItems.Cast<FileItem>().ToList();
        if (selected.Count == 0) return;
        var set = new HashSet<FileItem>(selected);
        var list = Items.ToList();
        var others = list.Where(i => !set.Contains(i)).ToList();
        var sel = list.Where(set.Contains).ToList();
        List<FileItem> result;
        switch (mode)
        {
            case 0: result = sel.Concat(others).ToList(); break;      // al principio
            case 3: result = others.Concat(sel).ToList(); break;      // al final
            case 1:                                                   // subir
                result = new List<FileItem>(list);
                for (int i = 1; i < result.Count; i++)
                    if (set.Contains(result[i]) && !set.Contains(result[i - 1])) (result[i], result[i - 1]) = (result[i - 1], result[i]);
                break;
            default:                                                  // bajar
                result = new List<FileItem>(list);
                for (int i = result.Count - 2; i >= 0; i--)
                    if (set.Contains(result[i]) && !set.Contains(result[i + 1])) (result[i], result[i + 1]) = (result[i + 1], result[i]);
                break;
        }
        for (int i = 0; i < result.Count; i++) result[i].AddOrder = i + 1;
        S.Orden = OrdenLista.Adicion;
        S.OrdenDescendente = false;
        Items.ReplaceAll(result);
        UpdateSortGlyphs();
        foreach (var it in selected) FileGrid.SelectedItems.Add(it);
        FileGrid.ScrollIntoView(selected[0]);
        SchedulePreview();
    }

    void MoveTop_Click(object sender, RoutedEventArgs e) => MoveSelected(0);
    void MoveUp_Click(object sender, RoutedEventArgs e) => MoveSelected(1);
    void MoveDown_Click(object sender, RoutedEventArgs e) => MoveSelected(2);
    void MoveBottom_Click(object sender, RoutedEventArgs e) => MoveSelected(3);

    void Natural_Click(object sender, RoutedEventArgs e)
    {
        S.OrdenNatural = CmNatural.IsChecked;
        _ = SortItemsAsync();
    }

    void AutoZero_Click(object sender, RoutedEventArgs e)
    {
        S.Motor.AutoZeroFill = ((MenuItem)sender).IsChecked;
        MiAutoZero.IsChecked = S.Motor.AutoZeroFill;
        MiToggleTree.IsChecked = S.MostrarArbol;
        MiTogglePanel.IsChecked = S.MostrarPanelDerecho;
        SchedulePreview();
    }

    void Group_Click(object sender, RoutedEventArgs e)
    {
        S.Motor.AgruparPorNombre = CmGroup.IsChecked;
        SchedulePreview();
    }

    void GridMenu_Opened(object sender, RoutedEventArgs e)
    {
        CmNatural.IsChecked = S.OrdenNatural;
        CmAutoZero.IsChecked = S.Motor.AutoZeroFill;
        CmGroup.IsChecked = S.Motor.AgruparPorNombre;
    }

    // ═════════════════════════ Vista previa ═════════════════════════

    public void SchedulePreview()
    {
        previewTimer.Stop();
        previewTimer.Start();
    }

    /// <summary>Calcula los nombres nuevos en segundo plano. Si llega otra petición mientras tanto, se repite al acabar.</summary>
    public Task RunPreviewAsync()
    {
        if (previewRunning)
        {
            previewPending = true;
            return previewDone?.Task ?? Task.CompletedTask;
        }
        previewDone = new TaskCompletionSource<bool>();
        var done = previewDone;
        _ = RunPreviewLoop(done);
        return done.Task;
    }

    async Task RunPreviewLoop(TaskCompletionSource<bool> done)
    {
        previewRunning = true;
        try
        {
            do
            {
                previewPending = false;
                var list = Items.ToList();
                var rules = S.Reglas.Select(r => r.Clone()).ToList();
                var opts = S.Motor;
                await Task.Run(() => RenameEngine.Preview(list, rules, opts));
            } while (previewPending);
        }
        catch (Exception ex)
        {
            Log("Vista previa: " + ex.Message);
        }
        finally
        {
            previewRunning = false;
            UpdateStatus();
            done.TrySetResult(true);
        }
    }

    // ═════════════════════════ Reglas ═════════════════════════

    void RefreshRules(int select = -1)
    {
        ruleRows.Clear();
        foreach (var r in S.Reglas) ruleRows.Add(new RuleRow(r, SchedulePreview));
        if (select >= 0 && select < ruleRows.Count) RulesList.SelectedIndex = select;
        SchedulePreview();
    }

    Rule SelectedRule => (RulesList.SelectedItem as RuleRow)?.Rule;

    void AddRule_Click(object sender, RoutedEventArgs e) => ShowAddRuleMenu();

    void ShowAddRuleMenu()
    {
        var menu = new ContextMenu { PlacementTarget = AddRuleButton, Placement = PlacementMode.Bottom };
        foreach (RuleType t in Enum.GetValues(typeof(RuleType)))
        {
            var type = t;
            var mi = new MenuItem { Header = Rule.NombreTipo(type) };
            mi.Click += (s, e) => AddRule(type);
            menu.Items.Add(mi);
        }
        menu.IsOpen = true;
    }

    void AddRule(RuleType type)
    {
        var r = Rule.Nueva(type);
        S.Reglas.Add(r);
        RefreshRules(S.Reglas.Count - 1);
        if (!EditRule(r, isNew: true))
        {
            S.Reglas.Remove(r);
            RefreshRules(S.Reglas.Count - 1);
        }
    }

    bool EditRule(Rule r, bool isNew = false)
    {
        var dlg = new RuleEditorWindow(this, r, Items.Take(6).ToList(), isNew, RefreshRulesKeepSelection, () => Items.ToList());
        bool ok = dlg.ShowDialog() == true;
        RefreshRulesKeepSelection();
        if (ok) MarkPresetModified();
        return ok;
    }

    void RefreshRulesKeepSelection()
    {
        int idx = RulesList.SelectedIndex;
        RefreshRules(idx);
    }

    void EditRule_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRule != null) EditRule(SelectedRule);
    }

    void RulesList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SelectedRule != null && FindRow(e.OriginalSource as DependencyObject) != null && FindAncestor<CheckBox>(e.OriginalSource as DependencyObject) == null) EditRule(SelectedRule);
    }

    void RulesList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete) { DeleteRule(); e.Handled = true; }
        else if (e.Key == Key.Return && SelectedRule != null) { EditRule(SelectedRule); e.Handled = true; }
    }

    void MoveRule(int delta)
    {
        var r = SelectedRule;
        if (r == null) return;
        int i = S.Reglas.IndexOf(r), j = i + delta;
        if (j < 0 || j >= S.Reglas.Count) return;
        S.Reglas.RemoveAt(i);
        S.Reglas.Insert(j, r);
        RefreshRules(j);
        MarkPresetModified();
    }

    void RuleUp_Click(object sender, RoutedEventArgs e) => MoveRule(-1);
    void RuleDown_Click(object sender, RoutedEventArgs e) => MoveRule(1);
    void DeleteRule_Click(object sender, RoutedEventArgs e) => DeleteRule();

    void DeleteRule()
    {
        var r = SelectedRule;
        if (r == null) return;
        int i = S.Reglas.IndexOf(r);
        S.Reglas.Remove(r);
        RefreshRules(Math.Min(i, S.Reglas.Count - 1));
        MarkPresetModified();
    }

    void ClearRules_Click(object sender, RoutedEventArgs e)
    {
        if (S.Reglas.Count == 0) return;
        if (MessageBox.Show(this, "¿Borrar todas las reglas?", "superRename", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        S.Reglas.Clear();
        S.ConjuntoActual = "";
        UpdatePresetName();
        RefreshRules();
    }

    // Arrastrar para reordenar reglas.
    Point dragStart;
    RuleRow dragRow;

    void RulesList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        dragStart = e.GetPosition(RulesList);
        dragRow = FindRow(e.OriginalSource as DependencyObject);
        if (FindAncestor<CheckBox>(e.OriginalSource as DependencyObject) != null) dragRow = null;
    }

    void RulesList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (dragRow == null || e.LeftButton != MouseButtonState.Pressed) return;
        var pos = e.GetPosition(RulesList);
        if (Math.Abs(pos.X - dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var row = dragRow;
        dragRow = null;
        DragDrop.DoDragDrop(RulesList, new DataObject(typeof(RuleRow), row), DragDropEffects.Move);
    }

    void RulesList_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(RuleRow))) return;
        e.Handled = true;
        var row = (RuleRow)e.Data.GetData(typeof(RuleRow));
        var target = FindRow(e.OriginalSource as DependencyObject);
        int from = S.Reglas.IndexOf(row.Rule);
        int to = target == null ? S.Reglas.Count - 1 : S.Reglas.IndexOf(target.Rule);
        if (from < 0 || to < 0 || from == to) return;
        S.Reglas.RemoveAt(from);
        S.Reglas.Insert(to, row.Rule);
        RefreshRules(to);
        MarkPresetModified();
    }

    static RuleRow FindRow(DependencyObject d) => FindAncestor<ListBoxItem>(d)?.DataContext as RuleRow;

    static T FindAncestor<T>(DependencyObject d) where T : DependencyObject
    {
        while (d != null && d is not T)
            d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return d as T;
    }

    // Conjuntos (presets)

    void Presets_Click(object sender, RoutedEventArgs e)
    {
        Dialogs.ShowPresets(this);
        UpdatePresetName();
    }

    public void LoadPreset(string name, bool quiet = false)
    {
        try
        {
            var rules = Presets.Load(S.CarpetaPresets, name);
            S.Reglas.Clear();
            S.Reglas.AddRange(rules);
            S.ConjuntoActual = name;
            presetModified = false;
            UpdatePresetName();
            RefreshRules();
        }
        catch (Exception ex)
        {
            if (!quiet) MessageBox.Show(this, "No se ha podido cargar el conjunto:\n" + ex.Message, "superRename", MessageBoxButton.OK, MessageBoxImage.Warning);
            Log($"Cargar conjunto «{name}»: {ex.Message}");
        }
    }

    public void ReloadRules() => RefreshRules();

    bool presetModified;

    void MarkPresetModified()
    {
        presetModified = true;
        UpdatePresetName();
    }

    public void UpdatePresetName()
    {
        if (string.IsNullOrEmpty(S.ConjuntoActual)) { PresetNameRun.Text = "(sin guardar)"; presetModified = false; }
        else PresetNameRun.Text = S.ConjuntoActual + (presetModified ? " *" : "");
    }

    public void PresetSaved()
    {
        presetModified = false;
        UpdatePresetName();
    }

    // ═════════════════════════ Renombrar y deshacer ═════════════════════════

    void Rename_Click(object sender, RoutedEventArgs e) => _ = DoRename();

    async Task DoRename()
    {
        if (busy) return;
        if (S.OrdenarPorCarpetaAntesDeRenombrar && S.Orden != OrdenLista.Carpeta)
        {
            S.Orden = OrdenLista.Carpeta;
            S.OrdenDescendente = false;
            await SortItemsAsync();
        }
        await RunPreviewAsync();

        var mode = S.Destino;
        bool copyMove = mode != DestinoModo.EnSuSitio;
        var targets = copyMove
            ? Items.Where(i => i.Marcado && i.State != ItemState.Error).ToList()
            : Items.Where(i => i.State == ItemState.Cambia).ToList();
        if (targets.Count == 0)
        {
            MessageBox.Show(this, "No hay nada que cambiar.", "superRename", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (copyMove && (string.IsNullOrWhiteSpace(S.CarpetaDestino)))
        {
            MessageBox.Show(this, "Elige primero la carpeta de destino (Herramientas › Copiar/mover a carpeta).", "superRename",
                MessageBoxButton.OK, MessageBoxImage.Information);
            ShowCopyMove();
            return;
        }

        int errors = Items.Count(i => i.State == ItemState.Error);
        string verb = mode switch { DestinoModo.Copiar => "copiar", DestinoModo.Mover => "mover", _ => "renombrar" };
        var msg = $"Se van a {verb} {targets.Count} elemento(s)" + (copyMove ? $" a:\n{S.CarpetaDestino}" : ".");
        if (errors > 0) msg += $"\n\n{errors} elemento(s) con error se dejarán como están.";
        msg += "\n\n¿Continuar?";
        if (MessageBox.Show(this, msg, "superRename", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        SetBusy(true, "Trabajando…");
        OperationResult res;
        try
        {
            if (!copyMove)
            {
                var ops = targets.Select(i => new FileOp { Kind = OpKind.Renombrar, From = i.FullPath, To = Path.Combine(i.Directory, i.NewName), Folder = i.IsFolder }).ToList();
                res = await Task.Run(() => FileOperations.Rename(ops));
            }
            else
            {
                var dest = S.CarpetaDestino;
                bool move = mode == DestinoModo.Mover, skip = S.SaltarSiExiste;
                var ops = targets.Select(i => new FileOp { From = i.FullPath, To = Path.Combine(dest, i.NewName), Folder = i.IsFolder }).ToList();
                res = await Task.Run(() => FileOperations.CopyOrMove(ops, move, skip));
            }
        }
        finally
        {
            SetBusy(false);
        }

        foreach (var op in res.Done.Where(o => o.Kind != OpKind.Copiar))
            FileOperations.UpdatePaths(Items, op.From, op.To, op.Folder);
        if (res.Done.Count > 0)
            history.Push(new HistoryEntry { Description = $"{char.ToUpper(verb[0]) + verb.Substring(1)} {res.Done.Count} elemento(s)", Ops = res.Done });

        foreach (var err in res.Errors) Log(err);
        MetadataCache.Clear();
        foreach (var it in Items) it.Refresh();
        await RunPreviewAsync();

        var summary = $"Hecho: {res.Done.Count} elemento(s)." + (res.Skipped > 0 ? $" Omitidos: {res.Skipped}." : "");
        StatusText.Text = summary + (res.Errors.Count > 0 ? $" Errores: {res.Errors.Count}." : "");
        if (res.Errors.Count > 0)
        {
            MessageBox.Show(this, summary + $"\n\nHa habido {res.Errors.Count} error(es):\n\n" + string.Join("\n", res.Errors.Take(12)) +
                (res.Errors.Count > 12 ? "\n…\n\nLa lista completa está en Herramientas › Registro de errores." : ""),
                "superRename", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    void RenameManual_Click(object sender, RoutedEventArgs e) => RenameManual();

    void RenameManual()
    {
        if (FileGrid.SelectedItem is not FileItem it) return;
        var name = Ui.Ask(this, "Renombrar a mano", "Nombre nuevo:", it.Name);
        if (name == null) return;
        name = name.Trim();
        if (name == it.Name) return;
        var err = RenameEngine.CheckName(name);
        if (err != null)
        {
            MessageBox.Show(this, err, "superRename", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var oldName = it.Name;
        var op = new FileOp { Kind = OpKind.Renombrar, From = it.FullPath, To = Path.Combine(it.Directory, name), Folder = it.IsFolder };
        var res = FileOperations.Rename(new[] { op });
        foreach (var d in res.Done) FileOperations.UpdatePaths(Items, d.From, d.To, d.Folder);
        if (res.Done.Count > 0) history.Push(new HistoryEntry { Description = $"Renombrar a mano «{oldName}»", Ops = res.Done });
        foreach (var x in res.Errors) Log(x);
        if (res.Errors.Count > 0) MessageBox.Show(this, string.Join("\n", res.Errors), "superRename", MessageBoxButton.OK, MessageBoxImage.Warning);
        MetadataCache.Forget(op.From);
        SchedulePreview();
    }

    void Undo_Click(object sender, RoutedEventArgs e) => _ = UndoAsync(1);

    void UndoMenu_Click(object sender, RoutedEventArgs e)
    {
        if (history.Entries.Count == 0) return;
        var menu = new ContextMenu { PlacementTarget = UndoMenuButton, Placement = PlacementMode.Top };
        var entries = history.Entries.AsEnumerable().Reverse().Take(20).ToList();
        for (int i = 0; i < entries.Count; i++)
        {
            int count = i + 1;
            var en = entries[i];
            var mi = new MenuItem { Header = $"{en.When:dd/MM HH:mm}  ·  {en.Description}" + (count > 1 ? $"   (deshace {count} operaciones)" : "") };
            mi.Click += (s, a) => _ = UndoAsync(count);
            menu.Items.Add(mi);
        }
        menu.IsOpen = true;
    }

    async Task UndoAsync(int count)
    {
        if (busy) return;
        if (history.Entries.Count == 0)
        {
            StatusText.Text = "No hay nada que deshacer.";
            return;
        }
        SetBusy(true, "Deshaciendo…");
        int done = 0;
        var errors = new List<string>();
        try
        {
            for (int n = 0; n < count && history.Entries.Count > 0; n++)
            {
                var entry = history.Pop();
                if (entry.IsTagEdit)
                {
                    var snaps = entry.Tags;
                    await Task.Run(() =>
                    {
                        foreach (var s in snaps)
                        {
                            try { TagService.Restore(s.Path, s.Data); }
                            catch (Exception ex) { lock (errors) errors.Add($"{Path.GetFileName(s.Path)}: {ex.Message}"); }
                        }
                    });
                    done += snaps.Count;
                }
                else
                {
                    var res = await Task.Run(() => FileOperations.Undo(entry));
                    foreach (var op in res.Done.Where(o => o.Kind != OpKind.Copiar))
                        FileOperations.UpdatePaths(Items, op.From, op.To, op.Folder);
                    done += res.Done.Count;
                    errors.AddRange(res.Errors);
                }
            }
        }
        finally
        {
            SetBusy(false);
        }
        foreach (var err in errors) Log("Deshacer: " + err);
        MetadataCache.Clear();
        foreach (var it in Items) it.Refresh();
        await RunPreviewAsync();
        UpdateSidePanels();
        StatusText.Text = $"Deshecho: {done} elemento(s)." + (errors.Count > 0 ? $" Errores: {errors.Count}." : "");
        if (errors.Count > 0)
            MessageBox.Show(this, "No se ha podido deshacer todo:\n\n" + string.Join("\n", errors.Take(12)), "superRename", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    void ClearUndo_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "¿Borrar el historial de deshacer? Después no se podrán deshacer los renombrados anteriores.", "superRename",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        history.Clear();
        UpdateStatus();
    }

    // ═════════════════════════ Edición de la lista ═════════════════════════

    void SelectAll_Click(object sender, RoutedEventArgs e) => SelectAll();
    void SelectAll() { FileGrid.Focus(); FileGrid.SelectAll(); }

    void Invert_Click(object sender, RoutedEventArgs e) => InvertSelection();

    void InvertSelection()
    {
        var selected = new HashSet<FileItem>(FileGrid.SelectedItems.Cast<FileItem>());
        FileGrid.UnselectAll();
        foreach (var it in Items) if (!selected.Contains(it)) FileGrid.SelectedItems.Add(it);
    }

    void Remove_Click(object sender, RoutedEventArgs e) => RemoveSelected();

    void RemoveSelected()
    {
        var selected = new HashSet<FileItem>(FileGrid.SelectedItems.Cast<FileItem>());
        if (selected.Count == 0) return;
        Items.ReplaceAll(Items.Where(i => !selected.Contains(i)).ToList());
        SchedulePreview();
    }

    void Clear_Click(object sender, RoutedEventArgs e) => ClearList();

    void ClearList()
    {
        Items.ReplaceAll(Array.Empty<FileItem>());
        currentFolder = null;
        MetadataCache.Clear();
        UpdateStatus();
        UpdateSidePanels();
    }

    void Refresh_Click(object sender, RoutedEventArgs e) => _ = RefreshList();

    List<FileItem> SelectedOrAll()
    {
        var sel = FileGrid.SelectedItems.Cast<FileItem>().ToList();
        return sel.Count > 0 ? Items.Where(sel.Contains).ToList() : Items.ToList();
    }

    void CopyList_Click(object sender, RoutedEventArgs e) => CopyList();

    void CopyList()
    {
        var lines = ImportList.FromItems(SelectedOrAll(), useNewName: true);
        if (lines.Count == 0) return;
        TrySetClipboard(string.Join(Environment.NewLine, lines));
        StatusText.Text = $"Copiadas {lines.Count} líneas (Carpeta|Archivo|Nombre nuevo).";
    }

    void CopyNames_Click(object sender, RoutedEventArgs e)
    {
        var kind = (sender as MenuItem)?.Tag as string;
        var items = SelectedOrAll();
        var lines = items.Select(i => kind == "new" ? i.NewName : kind == "path" ? i.FullPath : i.Name).ToList();
        if (lines.Count > 0) TrySetClipboard(string.Join(Environment.NewLine, lines));
    }

    static void TrySetClipboard(string text)
    {
        try { Clipboard.SetText(text); }
        catch { /* El portapapeles puede estar ocupado por otro programa. */ }
    }

    void PasteList_Click(object sender, RoutedEventArgs e) => PasteList();

    void PasteList()
    {
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                var files = Clipboard.GetFileDropList().Cast<string>().ToList();
                _ = AddPaths(files, true, true, false, false);
                return;
            }
            if (!Clipboard.ContainsText()) return;
            var paths = new List<string>();
            foreach (var raw in Clipboard.GetText().Replace("\r\n", "\n").Split('\n'))
            {
                var line = raw.Trim().Trim('"');
                if (line.Length == 0) continue;
                var cols = line.Split('|');
                var p = cols.Length >= 2 ? Path.Combine(cols[0].Trim(), cols[1].Trim()) : line;
                if (File.Exists(p) || System.IO.Directory.Exists(p)) paths.Add(p);
            }
            if (paths.Count > 0) _ = AddPaths(paths, true, false, false, false);
            else StatusText.Text = "El portapapeles no contiene rutas de archivos existentes.";
        }
        catch (Exception ex)
        {
            Log("Pegar: " + ex.Message);
        }
    }

    void ExportCsv_Click(object sender, RoutedEventArgs e)
    {
        if (Items.Count == 0) return;
        var dlg = new SaveFileDialog { Filter = "CSV para Excel (*.csv)|*.csv", FileName = "superRename-lista.csv" };
        if (dlg.ShowDialog(this) != true) return;
        static string Q(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        var sb = new StringBuilder();
        sb.AppendLine("Carpeta;Nombre actual;Nombre nuevo;Estado;Tamaño (bytes);Modificado");
        foreach (var i in Items)
            sb.AppendLine(string.Join(";", Q(i.Directory), Q(i.Name), Q(i.NewName), Q(i.Status), i.Size, Q(i.Modified.ToString("dd/MM/yyyy HH:mm"))));
        try
        {
            File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "superRename", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    void FileGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject) == null) return;
        if (FileGrid.SelectedItem is not FileItem it) return;
        if (it.IsFolder)
        {
            if (S.DobleClicCarpeta == DobleClicCarpeta.CambiarCarpeta) _ = LoadFolder(it.FullPath);
            else RenameManual();
        }
        else
        {
            if (S.DobleClicArchivo == DobleClicArchivo.Abrir) ExecuteSelected();
            else RenameManual();
        }
    }

    void Execute_Click(object sender, RoutedEventArgs e) => ExecuteSelected();

    void ExecuteSelected()
    {
        foreach (var it in FileGrid.SelectedItems.Cast<FileItem>().Take(10))
        {
            try { Process.Start(new ProcessStartInfo(it.FullPath) { UseShellExecute = true }); }
            catch (Exception ex) { Log($"Abrir {it.Name}: {ex.Message}"); }
        }
    }

    void OpenContaining_Click(object sender, RoutedEventArgs e)
    {
        if (FileGrid.SelectedItem is not FileItem it) return;
        try { Process.Start("explorer.exe", $"/select,\"{it.FullPath}\""); }
        catch (Exception ex) { Log(ex.Message); }
    }

    void Attributes_Click(object sender, RoutedEventArgs e)
    {
        var sel = FileGrid.SelectedItems.Cast<FileItem>().ToList();
        if (sel.Count == 0) return;
        Dialogs.ShowAttributes(this, sel);
        foreach (var it in sel) it.Refresh();
    }

    void ExternalTagEditor_Click(object sender, RoutedEventArgs e)
    {
        var sel = FileGrid.SelectedItems.Cast<FileItem>().Where(i => !i.IsFolder).ToList();
        if (sel.Count == 0) return;
        if (string.IsNullOrWhiteSpace(S.EditorEtiquetasExterno) || !File.Exists(S.EditorEtiquetasExterno))
        {
            MessageBox.Show(this, "Indica el editor de etiquetas en Opciones › General.\n\nTambién puedes usar el panel «Etiquetas» de la derecha.",
                "superRename", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try
        {
            var args = string.Join(" ", sel.Take(200).Select(i => "\"" + i.FullPath + "\""));
            Process.Start(new ProcessStartInfo(S.EditorEtiquetasExterno, args) { UseShellExecute = false });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "superRename", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ═════════════════════════ Menús ═════════════════════════

    void Exit_Click(object sender, RoutedEventArgs e) => Close();
    void Options_Click(object sender, RoutedEventArgs e) => ShowOptions();
    void Viewer_Click(object sender, RoutedEventArgs e) => ToggleViewer();
    void CopyMove_Click(object sender, RoutedEventArgs e) => ShowCopyMove();
    void ErrorLog_Click(object sender, RoutedEventArgs e) => Dialogs.ShowErrorLog(this, errorLog);
    void ToggleTree_Click(object sender, RoutedEventArgs e) => ToggleTree();
    void Layout1_Click(object sender, RoutedEventArgs e) { S.Distribucion = 1; ApplyLayout(); }
    void Layout2_Click(object sender, RoutedEventArgs e) { S.Distribucion = 2; ApplyLayout(); }

    void ShowOptions()
    {
        var oldTema = S.Tema;
        if (new OptionsWindow(this).ShowDialog() != true) return;
        if (S.Tema != oldTema) App.ApplyTheme(S.Tema);
        App.ApplyColors(S);
        ApplyListFont();
        ApplyShortcuts();
        ApplyLayout();
        BuildTree();
        RevealInTree(currentFolder);
        S.Save();
        SchedulePreview();
    }

    void ShowCopyMove()
    {
        Dialogs.ShowCopyMove(this);
        UpdateStatus();
    }

    void ShowHelp(string tab = null) => new HelpWindow(this, tab).Show();
    void Help_Click(object sender, RoutedEventArgs e) => ShowHelp();
    void HelpTokens_Click(object sender, RoutedEventArgs e) => ShowHelp("Etiquetas de plantilla");
    void HelpShortcuts_Click(object sender, RoutedEventArgs e) => ShowHelp("Atajos de teclado");

    void OpenDataFolder_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(App.DataFolder) { UseShellExecute = true }); }
        catch (Exception ex) { Log(ex.Message); }
    }

    void About_Click(object sender, RoutedEventArgs e)
    {
        var v = typeof(App).Assembly.GetName().Version;
        MessageBox.Show(this, $"superRename {v?.Major}.{v?.Minor}.{v?.Build}\n\nRenombrador de archivos por lotes, portable.\nConfiguración en:\n{App.DataFolder}",
            "Acerca de superRename", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // Favoritos

    void FavoritesMenu_Opened(object sender, RoutedEventArgs e)
    {
        while (FavoritesMenu.Items.Count > 3) FavoritesMenu.Items.RemoveAt(3);
        if (S.Favoritos.Count == 0)
        {
            FavoritesMenu.Items.Add(new MenuItem { Header = "(sin favoritos)", IsEnabled = false });
            return;
        }
        foreach (var f in S.Favoritos)
        {
            var path = f;
            var mi = new MenuItem { Header = path.Replace("_", "__") };
            mi.Click += (s, a) => _ = LoadFolder(path);
            FavoritesMenu.Items.Add(mi);
        }
    }

    void AddFavorite_Click(object sender, RoutedEventArgs e) => AddFavorite();

    void AddFavorite()
    {
        var folder = currentFolder ?? (PathBox.Text ?? "").Trim();
        if (string.IsNullOrEmpty(folder) || !System.IO.Directory.Exists(folder)) return;
        if (!S.Favoritos.Contains(folder, StringComparer.OrdinalIgnoreCase)) S.Favoritos.Add(folder);
        StatusText.Text = "Añadida a favoritos: " + folder;
        S.Save();
    }

    void OrganizeFavorites_Click(object sender, RoutedEventArgs e) => OrganizeFavorites();

    void OrganizeFavorites()
    {
        var go = Dialogs.ShowFavorites(this);
        if (go != null) _ = LoadFolder(go);
    }

    public void Log(string message)
    {
        var line = $"{DateTime.Now:dd/MM/yyyy HH:mm:ss}  {message}";
        errorLog.Add(line);
        try { File.AppendAllText(Path.Combine(App.DataFolder, "superRename.log"), line + Environment.NewLine); } catch { }
    }

    // ═════════════════════════ Paneles laterales: etiquetas e imagen ═════════════════════════

    void FileGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        selectionTimer.Stop();
        selectionTimer.Start();
        if (!busy) UpdateStatus();
    }

    void UpdateSidePanels()
    {
        if (!S.MostrarPanelDerecho) return;
        _ = LoadTagPanel();
        LoadImagePreview(FileGrid.SelectedItem as FileItem);
    }

    void LoadImagePreview(FileItem it)
    {
        PreviewImage.Source = null;
        if (it == null || it.IsFolder || !MetadataCache.IsImage(it.FullPath))
        {
            ImageInfo.Text = "Selecciona una imagen para verla aquí.";
            return;
        }
        try
        {
            var bmp = new BitmapImage();
            using (var fs = new FileStream(it.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 900;
                bmp.StreamSource = fs;
                bmp.EndInit();
            }
            bmp.Freeze();
            PreviewImage.Source = bmp;
            var exif = MetadataCache.Exif(it.FullPath);
            var info = $"{it.Name}\n{it.SizeText}";
            if (exif.Fecha.HasValue) info += $" · tomada el {exif.Fecha:dd/MM/yyyy HH:mm}";
            if (!string.IsNullOrEmpty(exif.Modelo)) info += $" · {exif.Fabricante} {exif.Modelo}".TrimEnd();
            ImageInfo.Text = info;
        }
        catch
        {
            ImageInfo.Text = $"{it.Name}\nNo se puede mostrar este formato (por ejemplo, HEIC o RAW sin el códec de Windows).";
        }
    }

    // Etiquetas

    const string Varios = "<varios>";
    List<FileItem> tagTargets = new();
    readonly Dictionary<TextBox, string> tagLoaded = new();
    PictureData pendingCover;
    bool pendingRemoveCover;
    PictureData shownCover;

    TextBox[] TagBoxes => new[] { TagTitle, TagArtist, TagAlbum, TagAlbumArtist, TagYear, TagTrack, TagDisc, TagGenre, TagComposer, TagComment };

    async Task LoadTagPanel()
    {
        var sel = FileGrid.SelectedItems.Cast<FileItem>().Where(i => !i.IsFolder && TagService.CanEdit(i.FullPath)).Take(1000).ToList();
        tagTargets = sel;
        pendingCover = null;
        pendingRemoveCover = false;
        if (sel.Count == 0)
        {
            TagFields.IsEnabled = false;
            TagInfo.Text = "Selecciona uno o varios archivos de audio para ver y editar sus etiquetas.";
            foreach (var tb in TagBoxes) { tb.Text = ""; tagLoaded[tb] = ""; }
            ShowCover(null, "Sin carátula");
            return;
        }
        TagInfo.Text = "Leyendo etiquetas…";
        var datas = await Task.Run(() => sel.Select(i =>
        {
            try { return TagService.Read(i.FullPath); }
            catch { return null; }
        }).ToList());
        if (!ReferenceEquals(tagTargets, sel)) return;

        var ok = datas.Where(d => d != null).ToList();
        int failed = datas.Count - ok.Count;
        static string Num(uint a, uint total) => a == 0 ? "" : total > 0 ? $"{a}/{total}" : a.ToString();
        SetField(TagTitle, ok.Select(d => d.Titulo));
        SetField(TagArtist, ok.Select(d => d.Artista));
        SetField(TagAlbum, ok.Select(d => d.Album));
        SetField(TagAlbumArtist, ok.Select(d => d.ArtistaAlbum));
        SetField(TagYear, ok.Select(d => d.Anio == 0 ? "" : d.Anio.ToString()));
        SetField(TagTrack, ok.Select(d => Num(d.Pista, d.TotalPistas)));
        SetField(TagDisc, ok.Select(d => Num(d.Disco, d.TotalDiscos)));
        SetField(TagGenre, ok.Select(d => d.Genero));
        SetField(TagComposer, ok.Select(d => d.Compositor));
        SetField(TagComment, ok.Select(d => d.Comentario));

        var covers = ok.Select(d => d.Imagenes.FirstOrDefault(p => p.Type == (int)TagLib.PictureType.FrontCover) ?? d.Imagenes.FirstOrDefault()).ToList();
        var first = covers.FirstOrDefault();
        bool allSame = covers.All(c => SamePicture(c, first));
        if (!allSame) ShowCover(null, "Carátulas distintas");
        else ShowCover(first, first == null ? "Sin carátula" : null);

        var formats = string.Join(" / ", ok.Select(d => d.Formato).Distinct().Take(3));
        TagInfo.Text = $"{sel.Count} archivo(s) de audio · {formats}" + (failed > 0 ? $" · {failed} no se pudieron leer" : "");
        TagFields.IsEnabled = ok.Count > 0;
    }

    void SetField(TextBox tb, IEnumerable<string> values)
    {
        var distinct = values.Select(v => v ?? "").Distinct().ToList();
        tb.Text = distinct.Count == 0 ? "" : distinct.Count == 1 ? distinct[0] : Varios;
        tagLoaded[tb] = tb.Text;
    }

    static bool SamePicture(PictureData a, PictureData b)
    {
        if (a == null || b == null) return a == b;
        if (a.Data == null || b.Data == null) return a.Data == b.Data;
        if (a.Data.Length != b.Data.Length) return false;
        int step = Math.Max(1, a.Data.Length / 64);
        for (int i = 0; i < a.Data.Length; i += step) if (a.Data[i] != b.Data[i]) return false;
        return true;
    }

    void ShowCover(PictureData p, string text)
    {
        shownCover = p;
        CoverImage.Source = null;
        CoverInfo.Text = "";
        if (p?.Data != null)
        {
            try
            {
                var bmp = new BitmapImage();
                using var ms = new MemoryStream(p.Data);
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 240;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
                CoverImage.Source = bmp;
                CoverInfo.Text = $"{p.MimeType} · {p.Data.Length / 1024} KB";
            }
            catch
            {
                text = "Carátula no válida";
            }
        }
        CoverText.Text = text ?? "";
        CoverText.Visibility = CoverImage.Source == null ? Visibility.Visible : Visibility.Collapsed;
    }

    void CoverChange_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Elegir carátula", Filter = "Imágenes (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png|Todos (*.*)|*.*" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            pendingCover = TagService.LoadPicture(dlg.FileName);
            pendingRemoveCover = false;
            ShowCover(pendingCover, null);
            CoverInfo.Text += " · sin guardar";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "superRename", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    void CoverExtract_Click(object sender, RoutedEventArgs e)
    {
        var p = pendingCover ?? shownCover;
        if (p?.Data == null) return;
        var baseName = tagTargets.Count == 1 ? Path.GetFileNameWithoutExtension(tagTargets[0].Name) : "caratula";
        var dlg = new SaveFileDialog { FileName = baseName + TagService.ExtensionFor(p), Filter = "Imagen|*" + TagService.ExtensionFor(p) };
        if (tagTargets.Count > 0) dlg.InitialDirectory = tagTargets[0].Directory;
        if (dlg.ShowDialog(this) != true) return;
        try { File.WriteAllBytes(dlg.FileName, p.Data); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "superRename", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    void CoverRemove_Click(object sender, RoutedEventArgs e)
    {
        pendingCover = null;
        pendingRemoveCover = true;
        ShowCover(null, "Se quitará al guardar");
    }

    TagEdit BuildTagEdit()
    {
        string Changed(TextBox tb)
        {
            var loaded = tagLoaded.TryGetValue(tb, out var v) ? v : "";
            return tb.Text != loaded && tb.Text != Varios ? tb.Text.Trim() : null;
        }
        static (uint? a, uint? total) ParsePair(string s)
        {
            if (s == null) return (null, null);
            if (s.Length == 0) return (0, 0);
            var parts = s.Split('/');
            uint? a = uint.TryParse(parts[0].Trim(), out var x) ? x : null;
            uint? t = parts.Length > 1 && uint.TryParse(parts[1].Trim(), out var y) ? y : null;
            return (a, t);
        }
        var e = new TagEdit
        {
            Titulo = Changed(TagTitle),
            Artista = Changed(TagArtist),
            Album = Changed(TagAlbum),
            ArtistaAlbum = Changed(TagAlbumArtist),
            Genero = Changed(TagGenre),
            Compositor = Changed(TagComposer),
            Comentario = Changed(TagComment)
        };
        var year = Changed(TagYear);
        if (year != null) e.Anio = year.Length == 0 ? 0u : uint.TryParse(year, out var y) ? y : (uint?)null;
        var (track, tracks) = ParsePair(Changed(TagTrack));
        e.Pista = track;
        e.TotalPistas = tracks;
        var (disc, discs) = ParsePair(Changed(TagDisc));
        e.Disco = disc;
        e.TotalDiscos = discs;
        if (pendingRemoveCover) e.QuitarImagenes = true;
        else if (pendingCover != null) e.NuevaCaratula = pendingCover;
        return e;
    }

    void SaveTags_Click(object sender, RoutedEventArgs e) => _ = SaveTags();

    async Task SaveTags()
    {
        if (tagTargets.Count == 0 || busy) return;
        var edit = BuildTagEdit();
        if (edit.IsEmpty)
        {
            StatusText.Text = "No hay cambios en las etiquetas.";
            return;
        }
        var targets = tagTargets.ToList();
        await ApplyTagEdits(targets.Select(t => (t.FullPath, edit)).ToList(), $"Editar etiquetas de {targets.Count} archivo(s)");
    }

    /// <summary>Escribe etiquetas guardando antes una copia de las originales para poder deshacer.</summary>
    public async Task ApplyTagEdits(List<(string path, TagEdit edit)> work, string description)
    {
        SetBusy(true, "Guardando etiquetas…");
        var snaps = new List<TagSnapshot>();
        var errors = new List<string>();
        try
        {
            await Task.Run(() =>
            {
                foreach (var (path, edit) in work)
                {
                    if (edit == null || edit.IsEmpty) continue;
                    try
                    {
                        var before = TagService.Read(path);
                        TagService.Write(path, edit);
                        snaps.Add(new TagSnapshot { Path = path, Data = before });
                    }
                    catch (Exception ex)
                    {
                        errors.Add($"{Path.GetFileName(path)}: {ex.Message}");
                    }
                }
            });
        }
        finally
        {
            SetBusy(false);
        }
        if (snaps.Count > 0) history.Push(new HistoryEntry { Description = description, Tags = snaps });
        foreach (var err in errors) Log("Etiquetas: " + err);
        foreach (var s in snaps) MetadataCache.Forget(s.Path);
        StatusText.Text = $"Etiquetas guardadas en {snaps.Count} archivo(s)." + (errors.Count > 0 ? $" Errores: {errors.Count}." : "");
        if (errors.Count > 0)
            MessageBox.Show(this, "Algunos archivos no se han podido guardar (¿están abiertos en otro programa?):\n\n" + string.Join("\n", errors.Take(12)),
                "superRename", MessageBoxButton.OK, MessageBoxImage.Warning);
        await LoadTagPanel();
        SchedulePreview();
        UpdateStatus();
    }

    void FilenameToTags_Click(object sender, RoutedEventArgs e)
    {
        var targets = FileGrid.SelectedItems.Cast<FileItem>().Where(i => !i.IsFolder && TagService.CanEdit(i.FullPath)).ToList();
        if (targets.Count == 0)
        {
            MessageBox.Show(this, "Selecciona primero los archivos de audio.", "superRename", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        Dialogs.ShowFilenameToTags(this, targets);
    }
}
