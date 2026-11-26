using static SuperRename.Tests.Helpers;

namespace SuperRename.Tests;

public class CheckNameTests
{
    [Theory]
    [InlineData("CON")]
    [InlineData("nul.txt")]
    [InlineData("Com1.log")]
    [InlineData("LPT9")]
    [InlineData("con .txt")]
    [InlineData("abc.")]
    [InlineData("abc ")]
    [InlineData("a:b.txt")]
    [InlineData("a?b.txt")]
    [InlineData("a*b.txt")]
    [InlineData("a|b.txt")]
    [InlineData("a\"b.txt")]
    [InlineData("a<b>.txt")]
    [InlineData("a\\b.txt")]
    [InlineData("a/b.txt")]
    [InlineData("")]
    [InlineData("   ")]
    public void CheckName_NombresNoValidos(string name)
    {
        Assert.NotNull(RenameEngine.CheckName(name));
    }

    [Theory]
    [InlineData("normal.txt")]
    [InlineData("CONSOLA.txt")]
    [InlineData("nulo.txt")]
    [InlineData(".gitignore")]
    [InlineData("a b (1).txt")]
    [InlineData("año ñandú.mp3")]
    public void CheckName_NombresValidos(string name)
    {
        Assert.Null(RenameEngine.CheckName(name));
    }

    [Fact]
    public void CheckName_CaracterDeControl_NoValido()
    {
        Assert.NotNull(RenameEngine.CheckName("a\tb.txt"));
    }

    [Fact]
    public void CheckName_MasDe255Caracteres_NoValido()
    {
        Assert.NotNull(RenameEngine.CheckName(new string('a', 252) + ".txt"));
        Assert.Null(RenameEngine.CheckName(new string('a', 251) + ".txt"));
    }
}

public class ValidationTests
{
    static Rule Upper() => new Rule { Tipo = RuleType.Mayusculas, ModoMayusculas = CaseMode.Mayusculas };

    static Func<string, bool> ExistsOnly(params string[] names)
    {
        var set = new HashSet<string>(names.Select(n => Path.Combine(Dir, n)), StringComparer.OrdinalIgnoreCase);
        return set.Contains;
    }

    [Fact]
    public void EstadosYMensajes_SinCambiosYCambia()
    {
        var items = Items("a.txt", "b.txt");
        Run(items, null, Lista("", "c"));
        Assert.Equal(ItemState.SinCambios, items[0].State);
        Assert.Equal("Sin cambios", items[0].Status);
        Assert.Equal(ItemState.Cambia, items[1].State);
        Assert.Equal("Cambiará", items[1].Status);
    }

    [Fact]
    public void CaracterNoValido_MarcaError()
    {
        var it = One("a_b.txt", Reemplazar("_", ":"));
        Assert.Equal(ItemState.Error, it.State);
        Assert.Contains("no válidos", it.Status);
    }

    [Fact]
    public void SustituirInvalidos_CambiaElCaracter()
    {
        var items = Items("a_b.txt");
        Run(items, new EngineOptions { SustituirInvalidos = true, CaracterSustitucion = "-" }, Reemplazar("_", ":"));
        Assert.Equal("a-b.txt", items[0].NewName);
        Assert.Equal(ItemState.Cambia, items[0].State);
    }

    [Fact]
    public void SustituirInvalidos_TodosLosCaracteres()
    {
        var items = Items("a.txt");
        Run(items, new EngineOptions { SustituirInvalidos = true, CaracterSustitucion = "_" }, Plantilla("1<2>3:4?5*6|7\"8{ext}"));
        Assert.Equal("1_2_3_4_5_6_7_8.txt", items[0].NewName);
    }

    [Fact]
    public void NombreReservado_CON_MarcaError()
    {
        var it = One("a.txt", Plantilla("CON{ext}"));
        Assert.Equal(ItemState.Error, it.State);
        Assert.Contains("reservado", it.Status);
    }

    [Fact]
    public void NombreReservado_NulTxt_MarcaError()
    {
        var it = One("a.txt", Plantilla("nul{ext}"));
        Assert.Equal("nul.txt", it.NewName);
        Assert.Equal(ItemState.Error, it.State);
    }

    [Fact]
    public void NombreParecidoAReservado_EsValido()
    {
        var it = One("a.txt", Plantilla("CONSOLA{ext}"));
        Assert.Equal(ItemState.Cambia, it.State);
    }

    [Fact]
    public void PuntoFinal_EnCarpeta_MarcaError()
    {
        var items = new List<FileItem> { Fake(Path.Combine(Dir, "carpeta"), folder: true) };
        Run(items, null, Plantilla("carpeta."));
        Assert.Equal(ItemState.Error, items[0].State);
        Assert.Contains("punto o espacio", items[0].Status);
    }

    [Fact]
    public void EspacioFinal_EnCarpeta_MarcaError()
    {
        var items = new List<FileItem> { Fake(Path.Combine(Dir, "carpeta"), folder: true) };
        Run(items, null, Plantilla("carpeta "));
        Assert.Equal(ItemState.Error, items[0].State);
    }

    [Fact]
    public void Duplicados_EnLaMismaCarpeta_ElSegundoEsError()
    {
        var items = Items("a.txt", "b.txt");
        Run(items, null, Plantilla("x{ext}"));
        Assert.Equal(ItemState.Cambia, items[0].State);
        Assert.Equal(ItemState.Error, items[1].State);
        Assert.Equal("Nombre duplicado", items[1].Status);
    }

    [Fact]
    public void Duplicados_NoDistinguenMayusculas()
    {
        var items = Items("a.txt", "b.txt");
        Run(items, null, Lista("X", "x"));
        Assert.Equal(ItemState.Cambia, items[0].State);
        Assert.Equal(ItemState.Error, items[1].State);
    }

    [Fact]
    public void MismoNombre_EnCarpetasDistintas_NoEsDuplicado()
    {
        var items = new List<FileItem> { Fake(@"C:\fake\f1\a.txt"), Fake(@"C:\fake\f2\b.txt") };
        Run(items, null, Plantilla("x{ext}"));
        Assert.All(items, i => Assert.Equal(ItemState.Cambia, i.State));
    }

    [Fact]
    public void NombreNuevoIgualAUnElementoQueNoCambia_EsDuplicado()
    {
        var items = Items("a.txt", "b.txt");
        Run(items, null, Lista("", "a"));
        Assert.Equal(ItemState.SinCambios, items[0].State);
        Assert.Equal(ItemState.Error, items[1].State);
        Assert.Equal("Nombre duplicado", items[1].Status);
    }

    [Fact]
    public void ChocaConArchivoExistenteFueraDeLaLista()
    {
        var items = Items("a.txt");
        RenameEngine.Preview(items, new[] { Plantilla("x{ext}") }, new EngineOptions(), ExistsOnly("a.txt", "x.txt"));
        Assert.Equal(ItemState.Error, items[0].State);
        Assert.Equal("Ya existe un archivo con ese nombre", items[0].Status);
    }

    [Fact]
    public void SoloCambioDeMayusculas_EstaPermitido()
    {
        var items = Items("abc.txt");
        RenameEngine.Preview(items, new[] { Upper() }, new EngineOptions(), _ => true);
        Assert.Equal("ABC.txt", items[0].NewName);
        Assert.Equal(ItemState.Cambia, items[0].State);
    }

    [Fact]
    public void Intercambio_AaB_ByA_EstaPermitido()
    {
        var items = Items("a.txt", "b.txt");
        RenameEngine.Preview(items, new[] { Lista("b", "a") }, new EngineOptions(), ExistsOnly("a.txt", "b.txt"));
        Assert.Equal(new[] { "b.txt", "a.txt" }, NewNames(items));
        Assert.All(items, i => Assert.Equal(ItemState.Cambia, i.State));
    }

    [Fact]
    public void Rotacion_DeTresNombres_EstaPermitida()
    {
        var items = Items("a.txt", "b.txt", "c.txt");
        RenameEngine.Preview(items, new[] { Lista("b", "c", "a") }, new EngineOptions(), ExistsOnly("a.txt", "b.txt", "c.txt"));
        Assert.All(items, i => Assert.Equal(ItemState.Cambia, i.State));
    }

    // Si un elemento no se puede renombrar (error), su nombre actual sigue ocupado:
    // otro elemento no puede tomarlo.
    [Fact]
    public void ElementoConErrorDeColision_SigueOcupandoSuNombre()
    {
        var items = Items("a.txt", "c.txt");
        RenameEngine.Preview(items, new[] { Lista("b", "a") }, new EngineOptions(), ExistsOnly("a.txt", "b.txt", "c.txt"));
        Assert.Equal(ItemState.Error, items[0].State); // b.txt ya existe fuera de la lista
        Assert.Equal(ItemState.Error, items[1].State); // a.txt no se libera
    }

    [Fact]
    public void ElementoConErrorDeDuplicado_SigueOcupandoSuNombre()
    {
        var items = Items("a.txt", "b.txt", "c.txt");
        RenameEngine.Preview(items, new[] { Lista("x", "x", "b") }, new EngineOptions(), ExistsOnly("a.txt", "b.txt", "c.txt"));
        Assert.Equal(ItemState.Cambia, items[0].State);
        Assert.Equal(ItemState.Error, items[1].State); // duplicado: b.txt se queda como está
        Assert.Equal(ItemState.Error, items[2].State); // por tanto c.txt no puede llamarse b.txt
    }

    [Fact]
    public void SufijoDuplicados_NumeraLosRepetidos()
    {
        var items = Items("a.txt", "b.txt", "c.txt");
        Run(items, new EngineOptions { SufijoDuplicados = true, FormatoSufijo = "_(#)" }, Plantilla("x{ext}"));
        Assert.Equal(new[] { "x.txt", "x_(1).txt", "x_(2).txt" }, NewNames(items));
        Assert.All(items, i => Assert.Equal(ItemState.Cambia, i.State));
    }

    [Fact]
    public void SufijoDuplicados_FormatoPorDefecto()
    {
        Assert.Equal("_(#)", new EngineOptions().FormatoSufijo);
        var items = Items("a.txt", "b.txt");
        Run(items, new EngineOptions { SufijoDuplicados = true }, Plantilla("x{ext}"));
        Assert.Equal(new[] { "x.txt", "x_(1).txt" }, NewNames(items));
    }

    [Fact]
    public void SufijoDuplicados_FormatoSinAlmohadilla_AnadeElNumeroAlFinal()
    {
        var items = Items("a.txt", "b.txt");
        Run(items, new EngineOptions { SufijoDuplicados = true, FormatoSufijo = "-" }, Plantilla("x{ext}"));
        Assert.Equal(new[] { "x.txt", "x-1.txt" }, NewNames(items));
    }

    [Fact]
    public void SufijoDuplicados_EvitaArchivoExistente()
    {
        var items = Items("a.txt");
        RenameEngine.Preview(items, new[] { Plantilla("x{ext}") }, new EngineOptions { SufijoDuplicados = true }, ExistsOnly("a.txt", "x.txt"));
        Assert.Equal("x_(1).txt", items[0].NewName);
        Assert.Equal(ItemState.Cambia, items[0].State);
    }

    [Fact]
    public void SufijoDuplicados_FormatoPersonalizado()
    {
        var items = Items("a.txt", "b.txt");
        Run(items, new EngineOptions { SufijoDuplicados = true, FormatoSufijo = " (#)" }, Plantilla("x{ext}"));
        Assert.Equal(new[] { "x.txt", "x (1).txt" }, NewNames(items));
    }

    [Fact]
    public void AutoZeroFill_DoceElementos_DosDigitos()
    {
        var items = Items(Enumerable.Range(1, 12).Select(i => $"f{i}.txt").ToArray());
        Run(items, new EngineOptions { AutoZeroFill = true }, Plantilla("{n}{ext}"));
        Assert.Equal("01.txt", items[0].NewName);
        Assert.Equal("09.txt", items[8].NewName);
        Assert.Equal("12.txt", items[11].NewName);
    }

    [Fact]
    public void AutoZeroFill_NueveElementos_UnDigito()
    {
        var items = Items(Enumerable.Range(1, 9).Select(i => $"f{i}.txt").ToArray());
        Run(items, new EngineOptions { AutoZeroFill = true }, Plantilla("{n}{ext}"));
        Assert.Equal("1.txt", items[0].NewName);
        Assert.Equal("9.txt", items[8].NewName);
    }

    [Fact]
    public void AutoZeroFill_Desactivado_SinCeros()
    {
        var items = Items(Enumerable.Range(1, 12).Select(i => $"f{i}.txt").ToArray());
        Run(items, new EngineOptions { AutoZeroFill = false }, Plantilla("{n}{ext}"));
        Assert.Equal("1.txt", items[0].NewName);
    }

    [Fact]
    public void AutoZeroFill_DigitosExplicitosEnElToken_Mandan()
    {
        var items = Items(Enumerable.Range(1, 12).Select(i => $"f{i}.txt").ToArray());
        Run(items, new EngineOptions { AutoZeroFill = true }, Plantilla("{n:3}{ext}"));
        Assert.Equal("001.txt", items[0].NewName);
    }

    [Fact]
    public void AgruparPorNombre_MismoNombreComparteNumero()
    {
        var items = Items("foto.jpg", "foto.raw", "otra.jpg");
        Run(items, new EngineOptions { AgruparPorNombre = true }, Plantilla("img{n}{ext}"));
        Assert.Equal(new[] { "img1.jpg", "img1.raw", "img2.jpg" }, NewNames(items));
        Assert.All(items, i => Assert.Equal(ItemState.Cambia, i.State));
    }

    [Fact]
    public void SinAgruparPorNombre_CadaArchivoSuNumero()
    {
        var items = Items("foto.jpg", "foto.raw", "otra.jpg");
        Run(items, new EngineOptions { AgruparPorNombre = false }, Plantilla("img{n}{ext}"));
        Assert.Equal(new[] { "img1.jpg", "img2.raw", "img3.jpg" }, NewNames(items));
    }

    [Fact]
    public void IgnorarExtensionCarpetas_NoTocaLaExtensionDeCarpetas()
    {
        var rule = new Rule { Tipo = RuleType.Mayusculas, ModoMayusculas = CaseMode.Mayusculas, AplicarNombre = false, AplicarExtension = true };

        var a = new List<FileItem> { Fake(Path.Combine(Dir, "Mi.Carpeta"), folder: true) };
        Run(a, new EngineOptions { IgnorarExtensionCarpetas = true }, rule);
        Assert.Equal("Mi.Carpeta", a[0].NewName);

        var b = new List<FileItem> { Fake(Path.Combine(Dir, "Mi.Carpeta"), folder: true) };
        Run(b, new EngineOptions { IgnorarExtensionCarpetas = false }, rule);
        Assert.Equal("Mi.CARPETA", b[0].NewName);
    }

    [Fact]
    public void IgnorarExtensionCarpetas_PlantillaTrataTodoComoNombre()
    {
        var a = new List<FileItem> { Fake(Path.Combine(Dir, "Mi.Carpeta"), folder: true) };
        Run(a, new EngineOptions { IgnorarExtensionCarpetas = true }, Plantilla("{nombre}_v2{ext}"));
        Assert.Equal("Mi.Carpeta_v2", a[0].NewName);

        var b = new List<FileItem> { Fake(Path.Combine(Dir, "Mi.Carpeta"), folder: true) };
        Run(b, new EngineOptions { IgnorarExtensionCarpetas = false }, Plantilla("{nombre}_v2{ext}"));
        Assert.Equal("Mi_v2.Carpeta", b[0].NewName);
    }

    [Fact]
    public void IgnorarExtensionCarpetas_ReglaDeExtensionNoAfectaACarpetas()
    {
        var r = Reemplazar("Carpeta", "X");
        r.Ambito = Ambito.Extension;
        var items = new List<FileItem> { Fake(Path.Combine(Dir, "Mi.Carpeta"), folder: true) };
        Run(items, new EngineOptions { IgnorarExtensionCarpetas = true }, r);
        Assert.Equal("Mi.Carpeta", items[0].NewName);
        Assert.Equal(ItemState.SinCambios, items[0].State);
    }
}
