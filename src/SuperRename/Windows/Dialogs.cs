using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SuperRename.Core;

namespace SuperRename;

/// <summary>Ventanas pequeñas: conjuntos, favoritos, copiar/mover, atributos, registro y nombre → etiquetas.</summary>
public static class Dialogs
{
    static Settings S => App.Settings;

    // ───────── Conjuntos de reglas (presets) ─────────

    public static void ShowPresets(MainWindow owner)
    {
        var nameBox = new TextBox { Text = S.ConjuntoActual ?? "", Margin = new Thickness(0, 0, 8, 0) };
        var folderBox = new TextBox { Text = S.CarpetaPresets, IsReadOnly = true, Margin = new Thickness(0, 0, 8, 0) };
        var list = new ListBox { Height = 260, Margin = new Thickness(0, 8, 12, 0) };

        void Reload(string select = null)
        {
            list.Items.Clear();
            foreach (var n in Presets.List(S.CarpetaPresets))
            {
                var label = n == S.PresetPredeterminado ? n + "   (predeterminado)" : n;
                list.Items.Add(new ListBoxItem { Content = label, Tag = n });
            }
            if (select != null)
                list.SelectedItem = list.Items.OfType<ListBoxItem>().FirstOrDefault(i => (string)i.Tag == select);
        }
        string Selected() => (list.SelectedItem as ListBoxItem)?.Tag as string;
        list.SelectionChanged += (s, e) => { if (Selected() != null) nameBox.Text = Selected(); };

        Window w = null;
        void Load(string n)
        {
            if (n == null) return;
            owner.LoadPreset(n);
            owner.PresetSaved();
            w.Close();
        }

        var save = Ui.Button("Guardar", () =>
        {
            var n = Presets.SafeName(nameBox.Text);
            if (string.IsNullOrWhiteSpace(nameBox.Text)) { MessageBox.Show(w, "Escribe un nombre para el conjunto.", "superRename"); return; }
            if (Presets.List(S.CarpetaPresets).Contains(n, StringComparer.OrdinalIgnoreCase) &&
                MessageBox.Show(w, $"Ya existe «{n}». ¿Sustituirlo?", "superRename", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try
            {
                Presets.Save(S.CarpetaPresets, n, S.Reglas);
                S.ConjuntoActual = n;
                owner.PresetSaved();
                Reload(n);
            }
            catch (Exception ex) { MessageBox.Show(w, ex.Message, "superRename", MessageBoxButton.OK, MessageBoxImage.Warning); }
        });
        var location = Ui.Button("Ubicación…", () =>
        {
            var f = Ui.PickFolder(w, "Carpeta de los conjuntos", S.CarpetaPresets);
            if (f == null) return;
            S.CarpetaPresets = f;
            folderBox.Text = f;
            Reload();
        });

        var side = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        Button Side(string text, Action a)
        {
            var b = Ui.Button(text, a, minWidth: 130);
            b.Margin = new Thickness(0, 0, 0, 8);
            side.Children.Add(b);
            return b;
        }
        Side("Cargar", () => Load(Selected()));
        Side("Editar", () => Load(Selected()));
        Side("Predeterminado", () =>
        {
            var n = Selected();
            if (n == null) return;
            S.PresetPredeterminado = S.PresetPredeterminado == n ? "" : n;
            Reload(n);
        });
        Side("Borrar", () =>
        {
            var n = Selected();
            if (n == null) return;
            if (MessageBox.Show(w, $"¿Borrar el conjunto «{n}»?", "superRename", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try { Presets.Delete(S.CarpetaPresets, n); } catch (Exception ex) { MessageBox.Show(w, ex.Message); }
            if (S.PresetPredeterminado == n) S.PresetPredeterminado = "";
            Reload();
        });
        list.MouseDoubleClick += (s, e) => Load(Selected());

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var row1 = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var lbl1 = new TextBlock { Text = "Conjunto actual", Width = 110, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(lbl1, Dock.Left);
        row1.Children.Add(lbl1);
        row1.Children.Add(nameBox);
        Grid.SetRow(row1, 0); grid.Children.Add(row1);
        Grid.SetRow(save, 0); Grid.SetColumn(save, 1); save.Margin = new Thickness(0, 0, 0, 8); save.MinWidth = 130; grid.Children.Add(save);

        var row2 = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var lbl2 = new TextBlock { Text = "Carpeta", Width = 110, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(lbl2, Dock.Left);
        row2.Children.Add(lbl2);
        row2.Children.Add(folderBox);
        Grid.SetRow(row2, 1); grid.Children.Add(row2);
        Grid.SetRow(location, 1); Grid.SetColumn(location, 1); location.MinWidth = 130; location.Margin = new Thickness(0, 0, 0, 4); grid.Children.Add(location);

        Grid.SetRow(list, 2); grid.Children.Add(list);
        Grid.SetRow(side, 2); Grid.SetColumn(side, 1); grid.Children.Add(side);

        var close = Ui.Button("Cerrar", () => w.Close(), minWidth: 110);
        close.IsCancel = true;
        w = Ui.Dialog(owner, "Conjuntos de reglas", grid, 680, 480, close);
        Reload(S.ConjuntoActual);
        w.ShowDialog();
        S.Save();
    }

    // ───────── Favoritos ─────────

    /// <summary>Devuelve la carpeta a la que ir, o null.</summary>
    public static string ShowFavorites(Window owner)
    {
        var list = new ListBox { Margin = new Thickness(0, 0, 12, 0) };
        void Reload(int sel = -1)
        {
            list.Items.Clear();
            foreach (var f in S.Favoritos) list.Items.Add(f);
            if (sel >= 0 && sel < list.Items.Count) list.SelectedIndex = sel;
        }
        Reload();
        string go = null;
        Window w = null;
        var side = new StackPanel();
        void Side(string t, Action a)
        {
            var b = Ui.Button(t, a, minWidth: 120);
            b.Margin = new Thickness(0, 0, 0, 8);
            side.Children.Add(b);
        }
        Side("Ir", () => { go = list.SelectedItem as string; if (go != null) w.Close(); });
        Side("Subir", () =>
        {
            int i = list.SelectedIndex;
            if (i <= 0) return;
            (S.Favoritos[i], S.Favoritos[i - 1]) = (S.Favoritos[i - 1], S.Favoritos[i]);
            Reload(i - 1);
        });
        Side("Bajar", () =>
        {
            int i = list.SelectedIndex;
            if (i < 0 || i >= S.Favoritos.Count - 1) return;
            (S.Favoritos[i], S.Favoritos[i + 1]) = (S.Favoritos[i + 1], S.Favoritos[i]);
            Reload(i + 1);
        });
        Side("Quitar", () =>
        {
            int i = list.SelectedIndex;
            if (i < 0) return;
            S.Favoritos.RemoveAt(i);
            Reload(Math.Min(i, S.Favoritos.Count - 1));
        });
        list.MouseDoubleClick += (s, e) => { go = list.SelectedItem as string; if (go != null) w.Close(); };

        var dock = new DockPanel();
        DockPanel.SetDock(side, Dock.Right);
        dock.Children.Add(side);
        dock.Children.Add(list);
        var close = Ui.Button("Cerrar", () => w.Close(), minWidth: 110);
        close.IsCancel = true;
        w = Ui.Dialog(owner, "Organizar favoritos", dock, 640, 420, close);
        w.ShowDialog();
        S.Save();
        return go;
    }

    // ───────── Copiar / mover a carpeta ─────────

    public static void ShowCopyMove(Window owner)
    {
        var mode = S.Destino;
        var skip = S.SaltarSiExiste;
        var folder = new TextBox { Text = S.CarpetaDestino ?? "" };
        var browse = new Button { Content = "…", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(6, 0, 0, 0) };
        browse.Click += (s, e) => { var f = Ui.PickFolder(Window.GetWindow(browse) ?? owner, "Carpeta de destino", folder.Text); if (f != null) folder.Text = f; };
        var row = new DockPanel { Margin = new Thickness(0, 8, 0, 8) };
        DockPanel.SetDock(browse, Dock.Right);
        row.Children.Add(browse);
        row.Children.Add(folder);

        var sp = new StackPanel();
        sp.Children.Add(Ui.Label("Qué hacer al pulsar «Renombrar»", 14, true, 8));
        sp.Children.Add(Ui.Radios(mode, v => mode = v, true,
            (DestinoModo.EnSuSitio, "Renombrar en su sitio"), (DestinoModo.Copiar, "Copiar a…"), (DestinoModo.Mover, "Mover a…")));
        sp.Children.Add(row);
        sp.Children.Add(Ui.Check("No copiar ni mover si el archivo ya existe en el destino", skip, v => skip = v));
        sp.Children.Add(Ui.Hint("Con «Copiar» los originales no se tocan: las copias se crean en la carpeta de destino con el nombre nuevo."));

        Window w = null;
        var ok = Ui.Button("Aceptar", () =>
        {
            if (mode != DestinoModo.EnSuSitio && string.IsNullOrWhiteSpace(folder.Text))
            {
                MessageBox.Show(w, "Elige la carpeta de destino.", "superRename");
                return;
            }
            S.Destino = mode;
            S.SaltarSiExiste = skip;
            S.CarpetaDestino = folder.Text.Trim();
            w.DialogResult = true;
        }, accent: true, minWidth: 110);
        var cancel = Ui.Button("Cancelar", () => w.DialogResult = false, minWidth: 110);
        cancel.IsCancel = true;
        w = Ui.Dialog(owner, "Copiar o mover a una carpeta", sp, 620, 330, ok, cancel);
        w.ShowDialog();
    }

    // ───────── Atributos ─────────

    public static void ShowAttributes(Window owner, List<FileItem> items)
    {
        CheckBox Tri(string text, FileAttributes a)
        {
            int on = items.Count(i => (i.Attributes & a) != 0);
            return new CheckBox
            {
                Content = text,
                IsThreeState = true,
                IsChecked = on == 0 ? false : on == items.Count ? true : (bool?)null,
                Margin = new Thickness(0, 0, 0, 8)
            };
        }
        var ro = Tri("Solo lectura", FileAttributes.ReadOnly);
        var hidden = Tri("Oculto", FileAttributes.Hidden);
        var archive = Tri("Archivo (pendiente de copia de seguridad)", FileAttributes.Archive);
        var system = Tri("Sistema", FileAttributes.System);
        var sp = new StackPanel();
        sp.Children.Add(Ui.Label($"{items.Count} elemento(s) seleccionado(s)", 13, true, 10));
        sp.Children.Add(ro);
        sp.Children.Add(hidden);
        sp.Children.Add(archive);
        sp.Children.Add(system);
        sp.Children.Add(Ui.Hint("Una casilla a medias deja ese atributo como está en cada archivo."));

        Window w = null;
        var ok = Ui.Button("Aplicar", () =>
        {
            var errors = new List<string>();
            foreach (var it in items)
            {
                try
                {
                    var a = File.GetAttributes(it.FullPath);
                    a = SetFlag(a, FileAttributes.ReadOnly, ro.IsChecked);
                    a = SetFlag(a, FileAttributes.Hidden, hidden.IsChecked);
                    a = SetFlag(a, FileAttributes.Archive, archive.IsChecked);
                    a = SetFlag(a, FileAttributes.System, system.IsChecked);
                    File.SetAttributes(it.FullPath, a);
                }
                catch (Exception ex) { errors.Add($"{it.Name}: {ex.Message}"); }
            }
            if (errors.Count > 0) MessageBox.Show(w, string.Join("\n", errors.Take(12)), "superRename", MessageBoxButton.OK, MessageBoxImage.Warning);
            w.DialogResult = true;
        }, accent: true, minWidth: 110);
        var cancel = Ui.Button("Cancelar", () => w.DialogResult = false, minWidth: 110);
        cancel.IsCancel = true;
        w = Ui.Dialog(owner, "Atributos", sp, 460, 330, ok, cancel);
        w.ShowDialog();
    }

    static FileAttributes SetFlag(FileAttributes a, FileAttributes flag, bool? on) => on switch
    {
        true => a | flag,
        false => a & ~flag,
        _ => a
    };

    // ───────── Registro de errores ─────────

    public static void ShowErrorLog(Window owner, List<string> log)
    {
        var tb = new TextBox
        {
            Text = log.Count == 0 ? "No hay errores en esta sesión." : string.Join(Environment.NewLine, log),
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12
        };
        Window w = null;
        var copy = Ui.Button("Copiar", () => { try { Clipboard.SetText(tb.Text); } catch { } });
        var clear = Ui.Button("Vaciar", () => { log.Clear(); tb.Text = "No hay errores en esta sesión."; });
        var close = Ui.Button("Cerrar", () => w.Close(), minWidth: 110);
        close.IsCancel = true;
        w = Ui.Dialog(owner, "Registro de errores", tb, 820, 520, copy, clear, close);
        w.ShowDialog();
    }

    // ───────── Nombre de archivo → etiquetas ─────────

    static readonly List<string> patternHistory = new() { "{pista} - {titulo}", "{artista} - {titulo}", "{pista} - {artista} - {titulo}", "{artista}\\{album}\\{pista} - {titulo}" };

    public static void ShowFilenameToTags(MainWindow owner, List<FileItem> items)
    {
        var pattern = new ComboBox { IsEditable = true, ItemsSource = patternHistory.ToList(), Text = patternHistory[0], FontFamily = new FontFamily("Consolas"), Margin = new Thickness(0, 0, 0, 8) };
        var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        foreach (var f in FilenameToTags.Campos)
        {
            var token = f;
            var b = new Button { Content = token, FontFamily = new FontFamily("Consolas"), FontSize = 12, Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 6, 6) };
            b.Click += (s, e) => { pattern.Text += token; };
            chips.Children.Add(b);
        }

        var grid = new DataGrid
        {
            AutoGenerateColumns = false,
            IsReadOnly = true,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            GridLinesVisibility = DataGridGridLinesVisibility.None,
            Height = 260,
            CanUserAddRows = false
        };
        foreach (var (h, p) in new[] { ("Archivo", "File"), ("Pista", "Pista"), ("Título", "Titulo"), ("Artista", "Artista"), ("Álbum", "Album"), ("Año", "Anio") })
            grid.Columns.Add(new DataGridTextColumn { Header = h, Binding = new System.Windows.Data.Binding(p), Width = p == "File" ? new DataGridLength(2, DataGridLengthUnitType.Star) : new DataGridLength(1, DataGridLengthUnitType.Star) });

        var status = new TextBlock { FontSize = 12, Margin = new Thickness(0, 6, 0, 0) };
        List<(string path, TagEdit edit)> parsed = new();

        void Update()
        {
            parsed = items.Select(i => (i.FullPath, FilenameToTags.Parse(i.FullPath, pattern.Text))).ToList();
            grid.ItemsSource = parsed.Select(p => new
            {
                File = Path.GetFileName(p.path),
                Pista = p.edit == null ? "✗ no encaja" : p.edit.Pista?.ToString() ?? "",
                Titulo = p.edit?.Titulo ?? "",
                Artista = p.edit?.Artista ?? "",
                Album = p.edit?.Album ?? "",
                Anio = p.edit?.Anio?.ToString() ?? ""
            }).ToList();
            int ok = parsed.Count(p => p.edit != null && !p.edit.IsEmpty);
            status.Text = $"{ok} de {parsed.Count} archivos encajan con el patrón.";
        }
        pattern.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((s, e) => Update()));

        var sp = new StackPanel();
        sp.Children.Add(Ui.Label("Patrón del nombre"));
        sp.Children.Add(pattern);
        sp.Children.Add(chips);
        sp.Children.Add(Ui.Hint("Usa {omitir} para descartar una parte. Con «\\» se leen también las carpetas: {artista}\\{album}\\{pista} - {titulo}. Los campos vacíos no borran la etiqueta que ya hubiera."));
        sp.Children.Add(grid);
        sp.Children.Add(status);

        Window w = null;
        var apply = Ui.Button("Aplicar", () =>
        {
            var work = parsed.Where(p => p.edit != null && !p.edit.IsEmpty).ToList();
            if (work.Count == 0) return;
            patternHistory.Remove(pattern.Text);
            patternHistory.Insert(0, pattern.Text);
            w.DialogResult = true;
            _ = owner.ApplyTagEdits(work, $"Nombre → etiquetas en {work.Count} archivo(s)");
        }, accent: true, minWidth: 110);
        var cancel = Ui.Button("Cancelar", () => w.DialogResult = false, minWidth: 110);
        cancel.IsCancel = true;
        w = Ui.Dialog(owner, "Nombre de archivo → etiquetas", sp, 820, 600, apply, cancel);
        Update();
        w.ShowDialog();
    }
}
