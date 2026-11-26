using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SuperRename.Core;

namespace SuperRename;

public partial class App : Application
{
    public static Settings Settings { get; private set; }
    public static string DataFolder { get; private set; }
    public static string ExeFolder { get; private set; }

    static Mutex instanceMutex;
    static string PipeName => "superRename-" + Environment.UserName;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Una sola ventana: si ya hay una abierta, se le pasan los archivos y se sale.
        instanceMutex = new Mutex(true, "Local\\superRename-instance-" + Environment.UserName, out bool first);
        if (!first)
        {
            if (SendToRunningInstance(e.Args))
            {
                Shutdown();
                return;
            }
        }

        ExeFolder = AppContext.BaseDirectory;
        DataFolder = Settings.DataFolder(ExeFolder);
        Settings = Settings.Load(Path.Combine(DataFolder, "superRename.json"));
        if (string.IsNullOrWhiteSpace(Settings.CarpetaPresets))
            Settings.CarpetaPresets = Path.Combine(DataFolder, "Presets");

        ApplyTheme(Settings.Tema);
        CreateStyles();
        ApplyColors(Settings);

        DispatcherUnhandledException += OnUnhandled;

        MainWindow main;
        try
        {
            main = new MainWindow(e.Args);
            MainWindow = main;
            main.Show();
        }
        catch (Exception ex)
        {
            // Si la ventana no se puede crear, se avisa y se cierra (para no dejar el programa abierto sin ventana).
            try
            {
                File.AppendAllText(Path.Combine(DataFolder ?? AppContext.BaseDirectory, "superRename.log"),
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  ERROR al iniciar  {ex}{Environment.NewLine}");
            }
            catch { }
            MessageBox.Show("No se ha podido abrir superRename:\n\n" + ex.Message, "superRename", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        if (first) StartPipeServer(main);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { instanceMutex?.ReleaseMutex(); } catch { }
        base.OnExit(e);
    }

    void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            File.AppendAllText(Path.Combine(DataFolder ?? AppContext.BaseDirectory, "superRename.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  ERROR  {e.Exception}{Environment.NewLine}");
        }
        catch { }
        MessageBox.Show("Ha ocurrido un error inesperado:\n\n" + e.Exception.Message +
                        "\n\nLos detalles se han guardado en superRename.log.", "superRename",
                        MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    // ───────── Tema y estilos ─────────

    public static void ApplyTheme(Tema tema)
    {
        Current.ThemeMode = tema switch
        {
            Tema.Claro => ThemeMode.Light,
            Tema.Oscuro => ThemeMode.Dark,
            _ => ThemeMode.System
        };
    }

    /// <summary>Estilos propios basados en los del tema Fluent (se crean en código para heredar del tema activo).</summary>
    static void CreateStyles()
    {
        var res = Current.Resources;
        var baseButton = Current.TryFindResource(typeof(Button)) as Style;

        var tool = new Style(typeof(Button), baseButton);
        tool.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
        tool.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        tool.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 5, 10, 5)));
        tool.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(1)));
        tool.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 32.0));
        res["ToolButton"] = tool;

        var accentBase = Current.TryFindResource("AccentButtonStyle") as Style ?? baseButton;
        var accent = new Style(typeof(Button), accentBase);
        accent.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(18, 6, 18, 6)));
        accent.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
        res["AccentButton"] = accent;

        var card = new Style(typeof(Border));
        card.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(8)));
        card.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1)));
        card.Setters.Add(new Setter(Border.PaddingProperty, new Thickness(12)));
        card.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("CardBackgroundFillColorDefaultBrush")));
        card.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("CardStrokeColorDefaultBrush")));
        res["Card"] = card;
    }

    public static void ApplyColors(Settings s)
    {
        SetBrush("ChangedBrush", s.ColorCambiado, "#0F7B0F");
        SetBrush("FolderBrush", s.ColorCarpeta, "#8764B8");
    }

    static void SetBrush(string key, string hex, string fallback)
    {
        Color c;
        try { c = (Color)ColorConverter.ConvertFromString(string.IsNullOrWhiteSpace(hex) ? fallback : hex); }
        catch { c = (Color)ColorConverter.ConvertFromString(fallback); }
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        Current.Resources[key] = brush;
    }

    // ───────── Instancia única ─────────

    static bool SendToRunningInstance(string[] args)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(5000);
            var payload = Encoding.UTF8.GetBytes(string.Join("\n", args ?? Array.Empty<string>()));
            client.Write(payload, 0, payload.Length);
            client.Flush();
            return true;
        }
        catch
        {
            // Si la otra ventana no responde, se abre una nueva.
            return false;
        }
    }

    static void StartPipeServer(MainWindow main)
    {
        var thread = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte);
                    server.WaitForConnection();
                    using var ms = new MemoryStream();
                    server.CopyTo(ms);
                    var text = Encoding.UTF8.GetString(ms.ToArray());
                    var args = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                    main.Dispatcher.InvokeAsync(() => main.HandleExternalArgs(args));
                }
                catch
                {
                    Thread.Sleep(500);
                }
            }
        })
        { IsBackground = true, Name = "superRename-pipe" };
        thread.Start();
    }
}
