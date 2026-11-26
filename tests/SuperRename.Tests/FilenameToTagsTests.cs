namespace SuperRename.Tests;

public class FilenameToTagsTests
{
    [Fact]
    public void PistaYTitulo()
    {
        var e = FilenameToTags.Parse(@"C:\Musica\01 - Intro.mp3", "{pista} - {titulo}");
        Assert.NotNull(e);
        Assert.Equal((uint?)1, e.Pista);
        Assert.Equal("Intro", e.Titulo);
        Assert.Null(e.Artista);
        Assert.Null(e.Album);
        Assert.Null(e.TotalPistas);
    }

    [Fact]
    public void ArtistaYAlbumDesdeLasCarpetas()
    {
        var e = FilenameToTags.Parse(@"C:\Musica\Queen\Jazz\03 - Mustapha.mp3", @"{artista}\{album}\{pista} - {titulo}");
        Assert.NotNull(e);
        Assert.Equal("Queen", e.Artista);
        Assert.Equal("Jazz", e.Album);
        Assert.Equal((uint?)3, e.Pista);
        Assert.Equal("Mustapha", e.Titulo);
    }

    [Fact]
    public void BarraNormalEnElPatron_EquivaleABarraInvertida()
    {
        var e = FilenameToTags.Parse(@"C:\Musica\Queen\Jazz\03 - Mustapha.mp3", "{artista}/{album}/{pista} - {titulo}");
        Assert.NotNull(e);
        Assert.Equal("Queen", e.Artista);
        Assert.Equal("Jazz", e.Album);
    }

    [Fact]
    public void Omitir_DescartaEsaParte()
    {
        var e = FilenameToTags.Parse(@"C:\Musica\05 - Grupo - Tema.mp3", "{pista} - {omitir} - {titulo}");
        Assert.NotNull(e);
        Assert.Equal((uint?)5, e.Pista);
        Assert.Equal("Tema", e.Titulo);
        Assert.Null(e.Artista);
    }

    [Fact]
    public void AnioConEnyeYCampoConTilde()
    {
        var e = FilenameToTags.Parse(@"C:\Musica\01 - Intro (1999).mp3", "{pista} - {título} ({año})");
        Assert.NotNull(e);
        Assert.Equal("Intro", e.Titulo);
        Assert.Equal((uint?)1999, e.Anio);
    }

    [Fact]
    public void NoEncaja_DevuelveNull()
    {
        Assert.Null(FilenameToTags.Parse(@"C:\Musica\Intro.mp3", "{pista} - {titulo}"));
    }

    [Fact]
    public void PatronVacio_DevuelveNull()
    {
        Assert.Null(FilenameToTags.Parse(@"C:\Musica\Intro.mp3", ""));
    }

    [Fact]
    public void UnCampoNoSaltaDeUnaCarpetaAOtra()
    {
        // Sin carpetas en el patrón solo se analiza el nombre del archivo.
        var e = FilenameToTags.Parse(@"C:\Musica\Grupo\Tema.mp3", "{artista}");
        Assert.NotNull(e);
        Assert.Equal("Tema", e.Artista);
    }

    [Fact]
    public void CampoVacio_NoBorraLaEtiqueta()
    {
        var e = FilenameToTags.Parse(@"C:\Musica\01 - .mp3", "{pista} - {titulo}");
        Assert.NotNull(e);
        Assert.Equal((uint?)1, e.Pista);
        Assert.Null(e.Titulo);
    }

    [Fact]
    public void PistaNoNumerica_QuedaNull()
    {
        var e = FilenameToTags.Parse(@"C:\Musica\AB - Intro.mp3", "{pista} - {titulo}");
        Assert.NotNull(e);
        Assert.Null(e.Pista);
        Assert.Equal("Intro", e.Titulo);
    }
}
