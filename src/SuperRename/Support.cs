using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using SuperRename.Core;

namespace SuperRename;

/// <summary>Colección que puede sustituir todo su contenido con un único aviso (rápido con miles de elementos).</summary>
public sealed class ItemCollection : ObservableCollection<FileItem>
{
    public void ReplaceAll(IEnumerable<FileItem> items)
    {
        var list = items.ToList();
        Items.Clear();
        foreach (var it in list) Items.Add(it);
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}

/// <summary>Fila de la lista de reglas.</summary>
public sealed class RuleRow : INotifyPropertyChanged
{
    readonly Action changed;
    public Rule Rule { get; }
    public RuleRow(Rule rule, Action changed) { Rule = rule; this.changed = changed; }
    public string Title => Rule.Titulo;
    public string Detail => Rule.Describir();
    public bool Activa
    {
        get => Rule.Activa;
        set
        {
            if (Rule.Activa == value) return;
            Rule.Activa = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Activa)));
            changed?.Invoke();
        }
    }
    public event PropertyChangedEventHandler PropertyChanged;
}

/// <summary>Una acción del programa con su atajo de teclado configurable.</summary>
public sealed class ActionDef
{
    public string Id { get; init; }
    public string Label { get; init; }
    public string DefaultGesture { get; init; }
    public Action Run { get; init; }
    /// <summary>Si es true, el atajo no se intercepta mientras se escribe en un cuadro de texto.</summary>
    public bool TextConflict { get; init; }
}

public static class Gestures
{
    public static string Format(ModifierKeys mods, Key key)
    {
        if (key == Key.None) return "";
        var parts = new List<string>();
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Mayús");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        parts.Add(KeyName(key));
        return string.Join("+", parts);
    }

    static string KeyName(Key key) => key switch
    {
        Key.Return => "Intro",
        Key.Delete => "Supr",
        Key.Escape => "Esc",
        Key.Back => "Retroceso",
        Key.Insert => "Insert",
        Key.Space => "Espacio",
        >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(),
        _ => key.ToString()
    };

    /// <summary>Normaliza un texto de atajo ("ctrl+f", "Ctrl + F") a la forma que genera <see cref="Format"/>.</summary>
    public static string Normalize(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var mods = ModifierKeys.None;
        Key key = Key.None;
        foreach (var p in parts)
        {
            switch (p.ToLowerInvariant())
            {
                case "ctrl": case "control": mods |= ModifierKeys.Control; break;
                case "shift": case "mayús": case "mayus": mods |= ModifierKeys.Shift; break;
                case "alt": mods |= ModifierKeys.Alt; break;
                case "intro": case "enter": key = Key.Return; break;
                case "supr": case "del": case "delete": key = Key.Delete; break;
                case "esc": key = Key.Escape; break;
                case "espacio": key = Key.Space; break;
                case "retroceso": key = Key.Back; break;
                default:
                    if (p.Length == 1 && char.IsDigit(p[0])) key = Key.D0 + (p[0] - '0');
                    else if (Enum.TryParse<Key>(p, true, out var k)) key = k;
                    break;
            }
        }
        return Format(mods, key);
    }

    /// <summary>Atajo de una pulsación (tiene en cuenta Alt, que llega como SystemKey).</summary>
    public static string FromEvent(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
            return "";
        return Format(Keyboard.Modifiers, key);
    }
}

/// <summary>Ayudas para construir ventanas y formularios desde código con el estilo Fluent.</summary>
public static class Ui
{
    public static TextBlock Label(string text, double size = 13, bool bold = false, double bottom = 4) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, bottom)
    };

    public static TextBlock Hint(string text) => new()
    {
        Text = text,
        FontSize = 12,
        TextWrapping = TextWrapping.Wrap,
        Foreground = (Brush)Application.Current.FindResource("MutedBrush"),
        Margin = new Thickness(0, 2, 0, 8)
    };

    public static Border Card(UIElement child, double bottom = 10)
    {
        var b = new Border { Child = child, Margin = new Thickness(0, 0, 0, bottom) };
        b.SetResourceReference(FrameworkElement.StyleProperty, "Card");
        return b;
    }

    public static TextBox Text(string value, Action<string> set, double width = double.NaN)
    {
        var tb = new TextBox { Text = value ?? "", Width = width, Margin = new Thickness(0, 0, 0, 8) };
        tb.TextChanged += (s, e) => set?.Invoke(tb.Text);
        return tb;
    }

    public static TextBox Int(int value, Action<int> set, double width = 90)
    {
        var tb = new TextBox { Text = value.ToString(), Width = width, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
        tb.TextChanged += (s, e) =>
        {
            if (int.TryParse(tb.Text.Trim(), out var n)) set?.Invoke(n);
        };
        return tb;
    }

    public static CheckBox Check(string text, bool value, Action<bool> set)
    {
        var cb = new CheckBox { Content = text, IsChecked = value, Margin = new Thickness(0, 0, 0, 6) };
        cb.Click += (s, e) => set?.Invoke(cb.IsChecked == true);
        return cb;
    }

    /// <summary>Grupo de botones de opción. Devuelve el panel; los cambios llaman a <paramref name="set"/>.</summary>
    public static Panel Radios<T>(T value, Action<T> set, bool horizontal, params (T val, string text)[] options)
    {
        var panel = horizontal ? (Panel)new WrapPanel { Margin = new Thickness(0, 0, 0, 6) } : new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
        var group = "g" + Guid.NewGuid().ToString("N");
        foreach (var (val, text) in options)
        {
            var rb = new RadioButton
            {
                Content = text,
                GroupName = group,
                IsChecked = EqualityComparer<T>.Default.Equals(val, value),
                Margin = horizontal ? new Thickness(0, 0, 16, 4) : new Thickness(0, 0, 0, 4),
                MinWidth = 0
            };
            var captured = val;
            rb.Checked += (s, e) => set?.Invoke(captured);
            panel.Children.Add(rb);
        }
        return panel;
    }

    public static StackPanel Row(params UIElement[] children)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var c in children) sp.Children.Add(c);
        return sp;
    }

    public static Button Button(string text, Action click, bool accent = false, double minWidth = 0)
    {
        var b = new Button { Content = text, MinWidth = minWidth, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(12, 5, 12, 5) };
        if (accent) b.SetResourceReference(FrameworkElement.StyleProperty, "AccentButton");
        b.Click += (s, e) => click?.Invoke();
        return b;
    }

    /// <summary>Ventana de diálogo estándar: contenido arriba y botones a la derecha abajo.</summary>
    public static Window Dialog(Window owner, string title, UIElement content, double width, double height, params Button[] buttons)
    {
        var w = new Window
        {
            Title = title,
            Owner = owner,
            Width = width,
            Height = height,
            MinWidth = Math.Min(width, 420),
            MinHeight = Math.Min(height, 260),
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            ShowInTaskbar = false,
            ResizeMode = ResizeMode.CanResizeWithGrip
        };
        var dock = new DockPanel();
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(16, 8, 8, 14) };
        foreach (var b in buttons) bar.Children.Add(b);
        DockPanel.SetDock(bar, Dock.Bottom);
        dock.Children.Add(bar);
        var host = new ContentControl { Content = content, Margin = new Thickness(20, 16, 20, 0) };
        dock.Children.Add(host);
        w.Content = dock;
        return w;
    }

    public static string PickFolder(Window owner, string title, string initial = null)
    {
        var dlg = new OpenFolderDialog { Title = title };
        if (!string.IsNullOrEmpty(initial) && System.IO.Directory.Exists(initial)) dlg.InitialDirectory = initial;
        return dlg.ShowDialog(owner) == true ? dlg.FolderName : null;
    }

    public static string Ask(Window owner, string title, string label, string value)
    {
        var tb = new TextBox { Text = value ?? "", Margin = new Thickness(0, 4, 0, 0) };
        var sp = new StackPanel();
        sp.Children.Add(Label(label));
        sp.Children.Add(tb);
        Window w = null;
        string result = null;
        var ok = Button("Aceptar", () => { result = tb.Text; w.DialogResult = true; }, accent: true, minWidth: 100);
        ok.IsDefault = true;
        var cancel = Button("Cancelar", () => w.DialogResult = false, minWidth: 100);
        cancel.IsCancel = true;
        w = Dialog(owner, title, sp, 480, 210, ok, cancel);
        w.ResizeMode = ResizeMode.NoResize;
        w.Loaded += (s, e) =>
        {
            tb.Focus();
            var name = tb.Text;
            int dot = name.LastIndexOf('.');
            if (dot > 0) tb.Select(0, dot); else tb.SelectAll();
        };
        return w.ShowDialog() == true ? result : null;
    }
}

/// <summary>Añade o quita la opción «Abrir con superRename» del menú contextual del Explorador (solo para el usuario actual).</summary>
public static class ExplorerIntegration
{
    const string Name = "superRename";
    static readonly string[] Keys =
    {
        @"Software\Classes\*\shell\" + Name,
        @"Software\Classes\Directory\shell\" + Name,
        @"Software\Classes\Directory\Background\shell\" + Name
    };

    public static bool IsInstalled()
    {
        using var k = Registry.CurrentUser.OpenSubKey(Keys[1]);
        return k != null;
    }

    public static void Install(string exePath)
    {
        for (int i = 0; i < Keys.Length; i++)
        {
            using var key = Registry.CurrentUser.CreateSubKey(Keys[i]);
            key.SetValue("", "Abrir con superRename");
            key.SetValue("Icon", "\"" + exePath + "\"");
            if (i == 0) key.SetValue("MultiSelectModel", "Player");
            using var cmd = key.CreateSubKey("command");
            var arg = i == 2 ? "%V" : "%1";
            cmd.SetValue("", $"\"{exePath}\" --explorer \"{arg}\"");
        }
    }

    public static void Uninstall()
    {
        foreach (var k in Keys)
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(k, false); } catch { }
        }
    }
}
