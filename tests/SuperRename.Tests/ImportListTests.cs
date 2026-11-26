namespace SuperRename.Tests;

public sealed class ImportListTests : IDisposable
{
    readonly TempDir tmp = new();
    public void Dispose() => tmp.Dispose();

    [Fact]
    public void Parse_SoloNombreNuevo_UnaEntradaPorLineaIncluidasVacias()
    {
        var r = ImportList.Parse(new[] { "uno", " a | dos ", "", "tres\r" }, newNameOnly: true, swap: false);
        Assert.Equal(new[] { "uno", "dos", "", "tres" }, r.Select(e => e.NewName).ToArray());
        Assert.All(r, e => Assert.Equal("", e.FileName));
    }

    [Fact]
    public void Parse_SoloNombreNuevo_Intercambiar_UsaLaPenultimaColumna()
    {
        var r = ImportList.Parse(new[] { "a|dos", "solo" }, newNameOnly: true, swap: true);
        Assert.Equal(new[] { "a", "solo" }, r.Select(e => e.NewName).ToArray());
    }

    [Fact]
    public void Parse_TresColumnas()
    {
        var r = ImportList.Parse(new[] { @" C:\fotos | a.jpg | b.jpg " }, newNameOnly: false, swap: false);
        Assert.Single(r);
        Assert.Equal(new ListEntry(@"C:\fotos", "a.jpg", "b.jpg"), r[0]);
    }

    [Fact]
    public void Parse_DosColumnas_SinCarpeta()
    {
        var r = ImportList.Parse(new[] { "a.jpg|b.jpg" }, newNameOnly: false, swap: false);
        Assert.Equal(new ListEntry("", "a.jpg", "b.jpg"), r[0]);
    }

    [Fact]
    public void Parse_IgnoraLineasVaciasYDeUnaColumna()
    {
        var r = ImportList.Parse(new[] { "", "   ", "sincolumnas", "a|b" }, newNameOnly: false, swap: false);
        Assert.Single(r);
        Assert.Equal("a", r[0].FileName);
    }

    [Fact]
    public void Parse_Intercambiar()
    {
        var r = ImportList.Parse(new[] { @"C:\f|nuevo.jpg|viejo.jpg" }, newNameOnly: false, swap: true);
        Assert.Equal(new ListEntry(@"C:\f", "viejo.jpg", "nuevo.jpg"), r[0]);
    }

    [Fact]
    public void Parse_Null_ListaVacia()
    {
        Assert.Empty(ImportList.Parse(null, true, false));
    }

    [Fact]
    public void Clean_QuitaEspaciosYLineasVaciasAlFinal()
    {
        var r = ImportList.Clean(new[] { "  a ", "", "b", "", "   " });
        Assert.Equal(new[] { "a", "", "b" }, r.ToArray());
    }

    [Fact]
    public void FromItems_GeneraCarpetaArchivoNuevo()
    {
        var a = Helpers.Fake(@"C:\fotos\a.jpg");
        a.NewName = "b.jpg";
        Assert.Equal(new[] { @"C:\fotos|a.jpg|b.jpg" }, ImportList.FromItems(new[] { a }, useNewName: true).ToArray());
        Assert.Equal(new[] { @"C:\fotos|a.jpg|a.jpg" }, ImportList.FromItems(new[] { a }, useNewName: false).ToArray());
    }

    [Fact]
    public void FromItems_YParse_IdaYVuelta()
    {
        var a = Helpers.Fake(@"C:\fotos\a.jpg");
        a.NewName = "b.jpg";
        var e = ImportList.Parse(ImportList.FromItems(new[] { a }, true), false, false).Single();
        Assert.Equal(new ListEntry(@"C:\fotos", "a.jpg", "b.jpg"), e);
    }

    [Fact]
    public void LoadFile_M3u_IgnoraComentariosYQuitaRutas()
    {
        var p = tmp.MakeFile("lista.m3u",
            "#EXTM3U\r\n#EXTINF:123,Artista - Tema\r\nC:\\Musica\\01 - Tema.mp3\r\n\r\n#EXTINF:200,Otro\r\nsub\\02 - Otro.mp3\r\n");
        Assert.Equal(new[] { "01 - Tema.mp3", "02 - Otro.mp3" }, ImportList.LoadFile(p).ToArray());
    }

    [Fact]
    public void LoadFile_Pls_SoloLineasFile()
    {
        var p = tmp.MakeFile("lista.pls",
            "[playlist]\nFile1=C:\\Musica\\a.mp3\nTitle1=A\nLength1=10\nFile2=b.mp3\nNumberOfEntries=2\nVersion=2\n");
        Assert.Equal(new[] { "a.mp3", "b.mp3" }, ImportList.LoadFile(p).ToArray());
    }

    [Fact]
    public void LoadFile_Wpl_DecodificaEntidades()
    {
        var p = tmp.MakeFile("lista.wpl",
            "<?wpl version=\"1.0\"?><smil><body><seq><media src=\"..\\Musica\\a &amp; b.mp3\"/><media src=\"c.mp3\"/></seq></body></smil>");
        Assert.Equal(new[] { "a & b.mp3", "c.mp3" }, ImportList.LoadFile(p).ToArray());
    }

    [Fact]
    public void LoadFile_Txt_SeLimpia()
    {
        var p = tmp.MakeFile("lista.txt", " uno \r\ndos\r\n\r\n");
        Assert.Equal(new[] { "uno", "dos" }, ImportList.LoadFile(p).ToArray());
    }
}
