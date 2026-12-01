using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using SuperRename.Core;

namespace SuperRename;

/// <summary>Ayuda del programa: cómo se usa, reglas, etiquetas y atajos.</summary>
public sealed class HelpWindow : Window
{
    readonly MainWindow main;

    public HelpWindow(MainWindow owner, string startTab = null)
    {
        main = owner;
        Owner = owner;
        Title = "Ayuda de superRename";
        Width = 900;
        Height = 700;
        MinWidth = 640;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var tabs = new TabControl { Margin = new Thickness(12, 10, 12, 0) };
        Add(tabs, "Primeros pasos", FirstSteps());
        Add(tabs, "Reglas", Rules());
        Add(tabs, "Etiquetas de plantilla", Tokens());
        Add(tabs, "Lista y selección", ListHelp());
        Add(tabs, "Audio y carátulas", Audio());
        Add(tabs, "Atajos de teclado", Shortcuts());
        Add(tabs, "Opciones y archivos", OptionsHelp());
        if (startTab != null)
            tabs.SelectedItem = tabs.Items.OfType<TabItem>().FirstOrDefault(t => (string)t.Header == startTab) ?? tabs.Items[0];

        var close = Ui.Button("Cerrar", Close, minWidth: 110);
        close.IsCancel = true;
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12, 8, 4, 12) };
        bar.Children.Add(close);
        var dock = new DockPanel();
        DockPanel.SetDock(bar, Dock.Bottom);
        dock.Children.Add(bar);
        dock.Children.Add(tabs);
        Content = dock;
    }

    static void Add(TabControl tabs, string header, StackPanel content)
    {
        content.Margin = new Thickness(8, 12, 16, 16);
        tabs.Items.Add(new TabItem
        {
            Header = header,
            Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }
        });
    }

    // ───────── Piezas de texto ─────────

    static TextBlock H(string text) => new()
    {
        Text = text,
        FontSize = 17,
        FontWeight = FontWeights.SemiBold,
        Margin = new Thickness(0, 14, 0, 6),
        TextWrapping = TextWrapping.Wrap
    };

    /// <summary>Párrafo. El texto entre ** sale en negrita.</summary>
    static TextBlock P(string text)
    {
        var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8), LineHeight = 20 };
        var parts = text.Split("**");
        for (int i = 0; i < parts.Length; i++)
        {
            var run = new Run(parts[i]);
            tb.Inlines.Add(i % 2 == 1 ? new Bold(run) : run);
        }
        return tb;
    }

    static StackPanel Bullets(params string[] items)
    {
        var sp = new StackPanel { Margin = new Thickness(6, 0, 0, 8) };
        foreach (var it in items)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var dot = new TextBlock { Text = "•", Width = 16, FontWeight = FontWeights.Bold };
            DockPanel.SetDock(dot, Dock.Left);
            row.Children.Add(dot);
            row.Children.Add(P(it));
            ((TextBlock)row.Children[1]).Margin = new Thickness(0);
            sp.Children.Add(row);
        }
        return sp;
    }

    /// <summary>Tabla de dos columnas (código o tecla → explicación).</summary>
    static Grid Table(IEnumerable<(string key, string text)> rows, double keyWidth = 200)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(keyWidth) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        int r = 0;
        foreach (var (key, text) in rows)
        {
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var k = new TextBlock { Text = key, FontFamily = new FontFamily("Consolas"), Margin = new Thickness(0, 3, 12, 3), TextWrapping = TextWrapping.Wrap };
            var t = new TextBlock { Text = text, Margin = new Thickness(0, 3, 0, 3), TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(k, r); Grid.SetRow(t, r); Grid.SetColumn(t, 1);
            g.Children.Add(k);
            g.Children.Add(t);
            r++;
        }
        return g;
    }

    static StackPanel Page(params UIElement[] items)
    {
        var sp = new StackPanel();
        foreach (var i in items) sp.Children.Add(i);
        return sp;
    }

    // ───────── Páginas ─────────

    static StackPanel FirstSteps() => Page(
        H("Cómo se renombra"),
        Bullets(
            "**1. Elige los archivos.** Pulsa una carpeta en el árbol de la izquierda, escribe una ruta arriba, o arrastra archivos y carpetas a la ventana.",
            "**2. Añade reglas** con «Añadir» en el panel Reglas. Se aplican de arriba abajo: el resultado de una es la entrada de la siguiente. Doble clic en una regla para editarla; su casilla la activa o desactiva.",
            "**3. Revisa la vista previa.** En verde lo que cambiará, en rojo lo que daría error (nombre repetido, carácter no válido…) y en gris lo que se queda igual o no está marcado.",
            "**4. Marca qué se renombra.** Solo se renombran los elementos con la casilla marcada. La casilla de la cabecera marca o desmarca todos.",
            "**5. Pulsa «Renombrar» (F9).** Si algo no sale como esperabas, «Deshacer» (Ctrl+Z) lo devuelve todo a como estaba, incluso después de cerrar el programa."),
        H("Filtros de la parte superior"),
        Bullets(
            "**Filtro**: qué archivos se leen. Comodines separados por punto y coma: *.jpg;*.png. «*.*» lee todos y «*.» solo los que no tienen extensión.",
            "**Excluir**: nombres que no se leen, por ejemplo *.tmp;Thumbs.db. Tampoco se entra en carpetas excluidas.",
            "**Regex**: usa expresiones regulares en Filtro y Excluir en lugar de comodines.",
            "**Incluir**: qué atributos se listan (normales, ocultos, solo lectura, sistema), si se listan las carpetas para renombrarlas y si se lee el contenido de las subcarpetas."),
        H("Conjuntos de reglas"),
        P("Con «Conjuntos…» guardas las reglas actuales con un nombre para reutilizarlas. Puedes marcar uno como predeterminado: se carga al abrir superRename desde el menú del Explorador."));

    static StackPanel Rules() => Page(
        H("Plantilla (macro)"),
        P("Construye el nombre completo a partir de etiquetas, por ejemplo «{exif:fecha:yyyy-MM-dd} Viaje {n:3}{ext}». Incluye el contador: número inicial, incremento, cifras mínimas y si empieza de nuevo en cada carpeta. Consulta la pestaña «Etiquetas de plantilla»."),
        H("Reemplazar texto"),
        P("Cambia un texto por otro. Varias palabras a la vez separadas con | (copia|copy). Para borrar un texto, deja «Reemplazar por» vacío. Con «Expresión regular» puedes usar patrones y $1, $2… en el reemplazo. «No tocar la extensión» limita el cambio al nombre."),
        H("Mayúsculas / minúsculas"),
        P("MAYÚSCULAS, minúsculas, Cada Palabra En Mayúscula o Solo la primera letra, sobre el nombre, la extensión o ambos. «Tratar como letra» indica signos que forman parte de la palabra (con ' , «don't» queda «Don't»)."),
        H("Eliminar"),
        Bullets(
            "**Por posición**: borra N caracteres desde el carácter nº X, contando desde el principio o desde el final (desde el final, el 1 es el último). «Hasta el final» borra todo lo que queda.",
            "**Por texto**: borra lo que hay antes o después de un texto (la primera vez que aparece) o lo que hay entre dos textos, por ejemplo todos los (…). Puedes elegir si se borran también los textos de referencia."),
        H("Insertar"),
        P("Añade un texto (admite etiquetas) en una posición —la 1 desde el principio es delante de todo; desde el final, detrás de todo— o antes / después de un texto."),
        H("Codificar / decodificar"),
        P("Arregla nombres descargados de internet: «Mi%20archivo» → «Mi archivo» (URL), «Mi+archivo» → «Mi archivo» (HTTP), «A &amp; B» → «A & B» (HTML). También al revés."),
        H("Importar lista"),
        P("Pega o carga una lista de nombres (txt, csv, m3u, pls, wpl). Con «Solo nombres nuevos», la línea 1 es el nombre nuevo del primer elemento, la 2 del segundo, etc. Si no, cada línea es «Carpeta|Archivo|Nombre nuevo». «Desde la lista actual» rellena la lista para que la edites (también en Excel)."));

    static StackPanel Tokens() => Page(
        P("Las etiquetas se escriben entre llaves y se sustituyen por datos de cada archivo. Funcionan en Plantilla, en «Reemplazar por» y en Insertar."),
        H("Nombre y contador"),
        Table(new[]
        {
            ("{nombre}", "Nombre original, sin extensión."),
            ("{actual}", "Nombre tal como queda tras las reglas anteriores."),
            ("{ext}", "Extensión original con el punto (.jpg)."),
            ("{n}", "Contador con las opciones de la regla Plantilla."),
            ("{n:3}", "Contador con 3 cifras como mínimo (001, 002…)."),
            ("{carpeta}", "Nombre de la carpeta que contiene el archivo.")
        }),
        H("Fechas"),
        Table(new[]
        {
            ("{fecha}", "Fecha de modificación, con el formato de Opciones › Renombrar."),
            ("{fecha:yyyyMMdd}", "Con un formato concreto: yyyy año, MM mes, dd día, HH hora, mm minutos, ss segundos."),
            ("{creado}", "Fecha de creación."),
            ("{hoy}", "Fecha de hoy.")
        }),
        H("Fotos (EXIF)"),
        Table(new[]
        {
            ("{exif:fecha}", "Fecha en que se hizo la foto. Admite formato: {exif:fecha:yyyy-MM-dd}."),
            ("{exif:fabricante}", "Marca de la cámara o móvil."),
            ("{exif:modelo}", "Modelo de la cámara o móvil."),
            ("{exif:software}", "Programa que generó la imagen."),
            ("{exif:f}", "Número f (apertura).")
        }),
        H("Audio"),
        Table(new[]
        {
            ("{artista}", "Artista."), ("{titulo}", "Título."), ("{album}", "Álbum."), ("{artistaalbum}", "Artista del álbum."),
            ("{pista} / {pista:2}", "Número de pista (con 2 cifras: 01, 02…)."), ("{disco}", "Número de disco."),
            ("{genero}", "Género."), ("{anio}", "Año."), ("{comentario}", "Comentario.")
        }),
        P("Si un archivo no tiene ese dato, la etiqueta queda vacía. Windows no admite «:» en los nombres: no lo uses en los formatos de fecha."));

    static StackPanel ListHelp() => Page(
        H("Casillas y selección"),
        Bullets(
            "**Casilla**: decide qué se renombra. La de la cabecera marca o desmarca todos. Si cambias la casilla de una fila resaltada junto a otras, el cambio se aplica a todas.",
            "**Resaltado (azul)**: sirve para el panel de etiquetas, el visor, Quitar, Copiar… Ctrl+clic añade o quita una fila; Mayús+clic selecciona un tramo; Esc o clic en la zona vacía lo quita todo.",
            "**Espacio** marca o desmarca las filas resaltadas. En el menú del botón derecho tienes «Marcar solo los seleccionados»."),
        H("Orden"),
        Bullets(
            "Pulsa el título de una columna para ordenar; otra vez para invertir el orden. El orden importa: es el del contador.",
            "Los botones ⇈ ↑ ↓ ⇊ mueven a mano los elementos resaltados.",
            "En el menú del botón derecho: «Orden natural» (foto 2 antes que foto 10), «Auto Zero Fill» (el contador usa las cifras justas para todos: 128 elementos → 001…128) y «Agrupar por nombre» (foto.jpg y foto.raw reciben el mismo número)."),
        H("Otras acciones"),
        Bullets(
            "**Renombrar a mano (F2)**: cambia el nombre del elemento resaltado al momento.",
            "**Copiar/mover a carpeta (Ctrl+M)**: en lugar de renombrar en su sitio, copia o mueve los archivos a otra carpeta con el nombre nuevo.",
            "**Deshacer**: la flecha junto al botón permite deshacer varias operaciones de golpe.",
            "**Archivo › Exportar lista a CSV** la abre en Excel. **Editar › Copiar lista** copia «Carpeta|Archivo|Nombre nuevo».",
            "**Atributos…** (botón derecho) cambia solo lectura, oculto, archivo y sistema."));

    static StackPanel Audio() => Page(
        H("Panel de etiquetas"),
        P("Resalta uno o varios archivos de audio (MP3, FLAC, M4A, OGG, WMA…) y sus etiquetas aparecen en el panel de la derecha. Con varios archivos, los campos que no coinciden muestran «<varios>»: si no los tocas, cada archivo conserva el suyo. Lo que escribas se aplica a todos al pulsar «Guardar etiquetas» (Ctrl+Mayús+S)."),
        P("En Pista y Disco puedes escribir «3» o «3/14». Para varios artistas o géneros, sepáralos con punto y coma."),
        H("Carátulas"),
        Bullets(
            "**Cambiar…**: elige una imagen JPG o PNG; se guarda como portada al pulsar «Guardar etiquetas».",
            "**Extraer…**: guarda la carátula como archivo de imagen.",
            "**Quitar**: elimina las imágenes del archivo al guardar."),
        H("Nombre de archivo → etiquetas"),
        P("Rellena las etiquetas a partir del nombre. Escribe el patrón con los campos, por ejemplo «{pista} - {titulo}» para «01 - Intro.mp3». Con «\\» se leen también las carpetas: «{artista}\\{album}\\{pista} - {titulo}». {omitir} descarta una parte. Los campos que salen vacíos no borran la etiqueta que ya hubiera."),
        H("Deshacer"),
        P("Los cambios de etiquetas también se pueden deshacer con Ctrl+Z mientras el programa esté abierto."));

    StackPanel Shortcuts()
    {
        var rows = main.Actions.Select(a => (main.GestureFor(a.Id) is { Length: > 0 } g ? g : "(sin atajo)", a.Label)).ToList();
        rows.Add(("F1", "Esta ayuda"));
        rows.Add(("Espacio", "Marcar o desmarcar las filas resaltadas"));
        rows.Add(("Esc", "Quitar el resaltado de la lista"));
        rows.Add(("Ctrl+clic / Mayús+clic", "Resaltar varias filas sueltas / un tramo"));
        rows.Add(("Arrastrar + Ctrl", "Añadir solo los archivos de las carpetas arrastradas"));
        rows.Add(("Arrastrar + Alt", "Añadir también el contenido de las subcarpetas"));
        return Page(
            P("Los atajos se pueden cambiar en Herramientas › Opciones › Atajos de teclado. Los que usan teclas de edición (Supr, Ctrl+C, Ctrl+V…) solo actúan sobre la lista cuando no estás escribiendo en un cuadro de texto."),
            Table(rows, 220));
    }

    static StackPanel OptionsHelp() => Page(
        H("Dónde se guarda todo"),
        P("superRename es portable: todo se guarda junto al programa. Si esa carpeta no admite escritura, se usa %APPDATA%\\superRename."),
        Table(new[]
        {
            ("superRename.json", "Configuración, reglas actuales, favoritos e historial."),
            ("superRename.historial.json", "Historial para deshacer renombrados."),
            ("superRename.log", "Registro de errores (también en Herramientas › Registro de errores)."),
            ("Presets\\", "Conjuntos de reglas guardados.")
        }, 230),
        H("Opciones destacadas"),
        Bullets(
            "**Renombrar › Nombres repetidos**: en vez de marcar error, añade un sufijo como _(1).",
            "**Renombrar › Caracteres no válidos**: sustituye \\ / : * ? \" < > | por el carácter que elijas.",
            "**General › Explorador de Windows**: añade «Abrir con superRename» al botón derecho de archivos y carpetas. Solo afecta a tu usuario; si mueves el programa, vuelve a activarlo.",
            "**Apariencia**: tema claro u oscuro, fuente y colores de la lista, y distribución (reglas a la izquierda o debajo de la lista).",
            "**Inicio**: carpeta con la que se abre el programa."));
}
