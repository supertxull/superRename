namespace SuperRename.Tests;

public sealed class FileScannerTests : IDisposable
{
    readonly TempDir tmp = new();
    public void Dispose() => tmp.Dispose();

    public FileScannerTests()
    {
        tmp.MakeFile("a.jpg");
        tmp.MakeFile("b.png");
        tmp.MakeFile("c.txt");
        tmp.MakeFile("LEEME");
        tmp.MakeFile(Path.Combine("sub", "d.jpg"));
        tmp.MakeFile(Path.Combine("excluida", "e.jpg"));
    }

    static string[] Names(List<(string Path, bool IsFolder)> r) =>
        r.Select(x => Path.GetFileName(x.Path)).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray();

    List<(string Path, bool IsFolder)> Scan(ScanOptions o) => FileScanner.Scan(tmp.Root, o);

    [Fact]
    public void AsteriscoPuntoAsterisco_IncluyeArchivosSinExtension()
    {
        var r = Scan(new ScanOptions { Filtro = "*.*" });
        Assert.Equal(new[] { "a.jpg", "b.png", "c.txt", "LEEME" }, Names(r));
        Assert.All(r, x => Assert.False(x.IsFolder));
    }

    [Fact]
    public void AsteriscoPunto_SoloArchivosSinExtension()
    {
        Assert.Equal(new[] { "LEEME" }, Names(Scan(new ScanOptions { Filtro = "*." })));
    }

    [Fact]
    public void VariosPatrones()
    {
        Assert.Equal(new[] { "a.jpg", "b.png" }, Names(Scan(new ScanOptions { Filtro = "*.jpg;*.png" })));
    }

    [Fact]
    public void Excluir()
    {
        Assert.Equal(new[] { "a.jpg", "c.txt", "LEEME" }, Names(Scan(new ScanOptions { Filtro = "*.*", Excluir = "*.png" })));
    }

    [Fact]
    public void ModoRegex()
    {
        Assert.Equal(new[] { "a.jpg", "b.png" }, Names(Scan(new ScanOptions { Filtro = @"^[ab]\.", UsarRegex = true })));
    }

    [Fact]
    public void SinSubcarpetas_NoEntra()
    {
        Assert.Equal(new[] { "a.jpg" }, Names(Scan(new ScanOptions { Filtro = "*.jpg" })));
    }

    [Fact]
    public void ConSubcarpetas_Entra()
    {
        Assert.Equal(new[] { "a.jpg", "d.jpg", "e.jpg" }, Names(Scan(new ScanOptions { Filtro = "*.jpg", Subcarpetas = true })));
    }

    [Fact]
    public void ConSubcarpetas_NoEntraEnCarpetasExcluidas()
    {
        var r = Scan(new ScanOptions { Filtro = "*.jpg", Subcarpetas = true, Excluir = "excluida" });
        Assert.Equal(new[] { "a.jpg", "d.jpg" }, Names(r));
    }

    [Fact]
    public void Carpetas_SoloSiSeMarca()
    {
        var sin = Scan(new ScanOptions { Filtro = "*.jpg", Carpetas = false });
        Assert.DoesNotContain(sin, x => x.IsFolder);

        var con = Scan(new ScanOptions { Filtro = "*.jpg", Carpetas = true });
        // El filtro de nombre no se aplica a las carpetas.
        Assert.Equal(new[] { "excluida", "sub" }, Names(con.Where(x => x.IsFolder).ToList()));
        Assert.Equal(new[] { "a.jpg" }, Names(con.Where(x => !x.IsFolder).ToList()));
    }

    [Fact]
    public void CarpetaInexistente_ListaVacia()
    {
        Assert.Empty(FileScanner.Scan(tmp.P("no-existe"), new ScanOptions()));
    }

    [Fact]
    public void OcultosYSoloLectura_SegunOpciones()
    {
        if (!OperatingSystem.IsWindows()) return;
        File.SetAttributes(tmp.P("c.txt"), FileAttributes.Hidden);
        File.SetAttributes(tmp.P("b.png"), FileAttributes.ReadOnly);

        Assert.Equal(new[] { "a.jpg", "b.png", "LEEME" }, Names(Scan(new ScanOptions { Filtro = "*.*" })));
        Assert.Equal(new[] { "a.jpg", "b.png", "c.txt", "LEEME" }, Names(Scan(new ScanOptions { Filtro = "*.*", Oculto = true })));
        Assert.Equal(new[] { "a.jpg", "LEEME" }, Names(Scan(new ScanOptions { Filtro = "*.*", SoloLectura = false })));
        Assert.Equal(new[] { "a.jpg", "b.png", "c.txt", "LEEME" }, Names(Scan(new ScanOptions { Filtro = "*.*", SoloLectura = false, Todos = true })));
    }

    [Fact]
    public void ConSubcarpetas_NoEntraEnCarpetasOcultas()
    {
        if (!OperatingSystem.IsWindows()) return;
        var sub = new DirectoryInfo(tmp.P("sub"));
        sub.Attributes |= FileAttributes.Hidden;
        try
        {
            Assert.Equal(new[] { "a.jpg", "e.jpg" }, Names(Scan(new ScanOptions { Filtro = "*.jpg", Subcarpetas = true })));
            Assert.Equal(new[] { "a.jpg", "d.jpg", "e.jpg" }, Names(Scan(new ScanOptions { Filtro = "*.jpg", Subcarpetas = true, Oculto = true })));
        }
        finally
        {
            sub.Attributes &= ~FileAttributes.Hidden;
        }
    }
}

public class AttributesAndMatcherTests
{
    [Fact]
    public void AttributesAllowed_OcultoSoloSiSePide()
    {
        Assert.False(FileScanner.AttributesAllowed(FileAttributes.Hidden, new ScanOptions()));
        Assert.True(FileScanner.AttributesAllowed(FileAttributes.Hidden, new ScanOptions { Oculto = true }));
    }

    [Fact]
    public void AttributesAllowed_SistemaSoloSiSePide()
    {
        Assert.False(FileScanner.AttributesAllowed(FileAttributes.System, new ScanOptions()));
        Assert.True(FileScanner.AttributesAllowed(FileAttributes.System, new ScanOptions { Sistema = true }));
    }

    [Fact]
    public void AttributesAllowed_NormalYTodos()
    {
        Assert.True(FileScanner.AttributesAllowed(FileAttributes.Archive, new ScanOptions()));
        Assert.True(FileScanner.AttributesAllowed(FileAttributes.Hidden | FileAttributes.System, new ScanOptions { Todos = true }));
        Assert.False(FileScanner.AttributesAllowed(FileAttributes.Normal, new ScanOptions { Archivo = false }));
    }

    [Fact]
    public void BuildMatcher_PatronVacio()
    {
        Assert.True(FileScanner.BuildMatcher("", false, true)("loquesea.txt"));
        Assert.False(FileScanner.BuildMatcher("  ", false, false)("loquesea.txt"));
    }

    [Theory]
    [InlineData("*.*", "LEEME", true)]
    [InlineData("*.*", "a.txt", true)]
    [InlineData("foto*.*", "foto1", true)]
    [InlineData("foto*.*", "foto1.jpg", true)]
    [InlineData("foto*.*", "otra.jpg", false)]
    [InlineData("*.", "LEEME", true)]
    [InlineData("*.", "a.txt", false)]
    [InlineData("*.JPG", "a.jpg", true)]
    [InlineData("*.jpg, *.png", "b.png", true)]
    [InlineData("a?.txt", "ab.txt", true)]
    [InlineData("a?.txt", "abc.txt", false)]
    public void BuildMatcher_ComodinesDeWindows(string pattern, string name, bool expected)
    {
        Assert.Equal(expected, FileScanner.BuildMatcher(pattern, false, true)(name));
    }

    [Fact]
    public void BuildMatcher_RegexNoValida_SeComportaComoVacio()
    {
        Assert.True(FileScanner.BuildMatcher("(", true, true)("x"));
        Assert.False(FileScanner.BuildMatcher("(", true, false)("x"));
    }
}
