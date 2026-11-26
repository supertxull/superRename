using static SuperRename.Tests.Helpers;

namespace SuperRename.Tests;

public class PlantillaTests
{
    [Fact]
    public void Plantilla_NombreYExt_NoCambiaNada()
    {
        var it = One("foto.jpg", Plantilla("{nombre}{ext}"));
        Assert.Equal("foto.jpg", it.NewName);
        Assert.Equal(ItemState.SinCambios, it.State);
    }

    [Fact]
    public void Plantilla_ContadorSimple_NumeraEnOrden()
    {
        var items = Items("a.jpg", "b.jpg", "c.jpg");
        Run(items, null, Plantilla("img_{n}{ext}"));
        Assert.Equal(new[] { "img_1.jpg", "img_2.jpg", "img_3.jpg" }, NewNames(items));
        Assert.All(items, i => Assert.Equal(ItemState.Cambia, i.State));
    }

    [Fact]
    public void Plantilla_ContadorConDigitosEnToken_RellenaConCeros()
    {
        var items = Items("a.jpg", "b.jpg");
        Run(items, null, Plantilla("{nombre}_{n:3}{ext}"));
        Assert.Equal(new[] { "a_001.jpg", "b_002.jpg" }, NewNames(items));
    }

    [Fact]
    public void Plantilla_ContadorInicioPasoYDigitos()
    {
        var r = Plantilla("{n}{ext}");
        r.ContadorInicio = 10;
        r.ContadorPaso = 5;
        r.ContadorDigitos = 3;
        var items = Items("a.jpg", "b.jpg", "c.jpg");
        Run(items, null, r);
        Assert.Equal(new[] { "010.jpg", "015.jpg", "020.jpg" }, NewNames(items));
    }

    [Fact]
    public void Plantilla_Carpeta_DevuelveElNombreDeLaCarpetaPadre()
    {
        Assert.Equal("fotos_a.jpg", NewName("a.jpg", Plantilla("{carpeta}_{nombre}{ext}")));
    }

    [Fact]
    public void Plantilla_ContadorPorCarpeta_EmpiezaDeNuevoEnCadaCarpeta()
    {
        var items = new List<FileItem>
        {
            Fake(@"C:\fake\x\a.jpg"), Fake(@"C:\fake\x\b.jpg"), Fake(@"C:\fake\y\c.jpg"), Fake(@"C:\fake\x\d.jpg")
        };
        var r = Plantilla("{n}{ext}");
        r.ContadorPorCarpeta = true;
        Run(items, null, r);
        Assert.Equal(new[] { "1.jpg", "2.jpg", "1.jpg", "3.jpg" }, NewNames(items));
        Assert.All(items, i => Assert.Equal(ItemState.Cambia, i.State));
    }

    [Fact]
    public void Plantilla_ContadorGlobal_NoReiniciaPorCarpeta()
    {
        var items = new List<FileItem>
        {
            Fake(@"C:\fake\x\a.jpg"), Fake(@"C:\fake\x\b.jpg"), Fake(@"C:\fake\y\c.jpg"), Fake(@"C:\fake\x\d.jpg")
        };
        Run(items, null, Plantilla("{n}{ext}"));
        Assert.Equal(new[] { "1.jpg", "2.jpg", "3.jpg", "4.jpg" }, NewNames(items));
    }

    [Fact]
    public void Plantilla_FechaConFormato_UsaLaFechaDeModificacion()
    {
        Assert.Equal("20240305_a.jpg", NewName("a.jpg", Plantilla("{fecha:yyyyMMdd}_{nombre}{ext}")));
    }

    [Fact]
    public void Plantilla_TokenDesconocido_SeDejaTalCual()
    {
        Assert.Equal("{xyz}_a.jpg", NewName("a.jpg", Plantilla("{xyz}_{nombre}{ext}")));
    }

    [Fact]
    public void Plantilla_SinExt_QuitaLaExtension()
    {
        Assert.Equal("a", NewName("a.jpg", Plantilla("{nombre}")));
    }
}

public class ReemplazarTests
{
    [Fact]
    public void Reemplazar_TextoSimple()
    {
        Assert.Equal("hola tierra.txt", NewName("hola mundo.txt", Reemplazar("mundo", "tierra")));
    }

    [Fact]
    public void Reemplazar_PorDefectoNoDistingueMayusculas()
    {
        Assert.Equal("img img img.jpg", NewName("Foto FOTO foto.jpg", Reemplazar("foto", "img")));
    }

    [Fact]
    public void Reemplazar_DistinguirMayusculas_SoloCoincidenciaExacta()
    {
        var r = Reemplazar("foto", "img");
        r.DistinguirMayusculas = true;
        Assert.Equal("Foto FOTO img.jpg", NewName("Foto FOTO foto.jpg", r));
    }

    [Fact]
    public void Reemplazar_VariasPalabrasSeparadasPorBarra()
    {
        Assert.Equal("color y color.txt", NewName("rojo y verde.txt", Reemplazar("rojo|verde", "color")));
    }

    [Fact]
    public void Reemplazar_SoloLaPrimera()
    {
        var r = Reemplazar("-", "_");
        r.ReemplazarTodas = false;
        Assert.Equal("a_b-c.txt", NewName("a-b-c.txt", r));
    }

    [Fact]
    public void Reemplazar_RegexConGrupos()
    {
        var r = Reemplazar(@"^(\d{4})-(\d{2}) (.*)$", "$3 $2-$1");
        r.UsarRegex = true;
        Assert.Equal("informe 03-2024.pdf", NewName("2024-03 informe.pdf", r));
    }

    [Fact]
    public void Reemplazar_SinRegex_ElDolarEsLiteral()
    {
        Assert.Equal("$1.txt", NewName("x.txt", Reemplazar("x", "$1")));
    }

    [Fact]
    public void Reemplazar_SinRegex_LosCaracteresEspecialesSonLiterales()
    {
        Assert.Equal("a-b.txt", NewName("a.+b.txt", Reemplazar(".+", "-")));
    }

    [Fact]
    public void Reemplazar_RegexNoValida_MarcaError()
    {
        var r = Reemplazar("(abc", "x");
        r.UsarRegex = true;
        var it = One("abc.txt", r);
        Assert.Equal(ItemState.Error, it.State);
        Assert.Equal("abc.txt", it.NewName);
        Assert.Contains("regular", it.Status);
    }

    [Fact]
    public void Reemplazar_BuscarVacio_NoCambia()
    {
        var it = One("abc.txt", Reemplazar("", "x"));
        Assert.Equal("abc.txt", it.NewName);
        Assert.Equal(ItemState.SinCambios, it.State);
    }

    [Fact]
    public void Reemplazar_PorDefectoNoTocaLaExtension()
    {
        Assert.Equal("x.txt", NewName("txt.txt", Reemplazar("txt", "x")));
    }

    [Fact]
    public void Reemplazar_AmbitoExtension_SoloLaExtension()
    {
        var r = Reemplazar("jpeg", "jpg");
        r.Ambito = Ambito.Extension;
        Assert.Equal("jpeg.jpg", NewName("jpeg.jpeg", r));
    }

    [Fact]
    public void Reemplazar_AmbitoCompleto_IncluyeElPunto()
    {
        var r = Reemplazar(".", "_");
        r.Ambito = Ambito.Completo;
        Assert.Equal("a_b_txt", NewName("a.b.txt", r));
    }

    [Fact]
    public void Reemplazar_ConContadorEnElReemplazo()
    {
        var items = Items("x a.txt", "x b.txt");
        Run(items, null, Reemplazar("x", "{n:2}"));
        Assert.Equal(new[] { "01 a.txt", "02 b.txt" }, NewNames(items));
    }
}

public class MayusculasTests
{
    static Rule M(CaseMode mode, bool nombre = true, bool ext = false) =>
        new Rule { Tipo = RuleType.Mayusculas, ModoMayusculas = mode, AplicarNombre = nombre, AplicarExtension = ext };

    [Fact]
    public void Mayusculas_SoloNombre()
    {
        Assert.Equal("HOLA MUNDO.txt", NewName("hola mundo.txt", M(CaseMode.Mayusculas)));
    }

    [Fact]
    public void Mayusculas_ConEnye()
    {
        Assert.Equal("AÑO.txt", NewName("año.txt", M(CaseMode.Mayusculas)));
    }

    [Fact]
    public void Minusculas_NombreYExtension()
    {
        Assert.Equal("hola.txt", NewName("HOLA.TXT", M(CaseMode.Minusculas, true, true)));
    }

    [Fact]
    public void Mayusculas_SoloExtension()
    {
        Assert.Equal("foto.JPG", NewName("foto.jpg", M(CaseMode.Mayusculas, false, true)));
    }

    [Fact]
    public void Capitalizar_ApostrofoCuentaComoLetra()
    {
        Assert.Equal("Don't Stop.mp3", NewName("don't stop.mp3", M(CaseMode.Capitalizar)));
    }

    [Fact]
    public void Capitalizar_SinApostrofoComoLetra_LaTSeCapitaliza()
    {
        var r = M(CaseMode.Capitalizar);
        r.TratarComoLetra = "";
        Assert.Equal("Don'T Stop.mp3", NewName("don't stop.mp3", r));
    }

    [Fact]
    public void Capitalizar_PasaElRestoAMinusculas()
    {
        Assert.Equal("Hola Mundo-Feliz.txt", NewName("hOLA mUNDO-fELIZ.txt", M(CaseMode.Capitalizar)));
    }

    [Fact]
    public void Frase_SoloLaPrimeraLetra()
    {
        Assert.Equal("El gran día.txt", NewName("eL gRAN DÍA.txt", M(CaseMode.Frase)));
    }

    [Fact]
    public void Ninguno_NoCambia()
    {
        var it = One("aBc.txt", M(CaseMode.Ninguno));
        Assert.Equal("aBc.txt", it.NewName);
        Assert.Equal(ItemState.SinCambios, it.State);
    }
}

public class EliminarTests
{
    static Rule Pos(int pos, int cant, bool desdeFinal = false, bool hastaFinal = false) => new Rule
    {
        Tipo = RuleType.Eliminar, Modo = PosModo.PorPosicion, Posicion = pos, Cantidad = cant, DesdeFinal = desdeFinal, HastaElFinal = hastaFinal
    };

    static Rule Txt(TextoRef referencia, string d1, string d2, bool incluir = true) => new Rule
    {
        Tipo = RuleType.Eliminar, Modo = PosModo.PorTexto, Referencia = referencia, Delimitador1 = d1, Delimitador2 = d2, IncluirDelimitadores = incluir
    };

    [Fact]
    public void Eliminar_PorPosicion_DesdeElPrincipio()
    {
        Assert.Equal("aef.txt", NewName("abcdef.txt", Pos(2, 3)));
    }

    [Fact]
    public void Eliminar_PorPosicion_DesdeElFinal()
    {
        Assert.Equal("abcd.txt", NewName("abcdef.txt", Pos(1, 2, desdeFinal: true)));
    }

    [Fact]
    public void Eliminar_PorPosicion_DesdeElFinalConDesplazamiento()
    {
        Assert.Equal("abcf.txt", NewName("abcdef.txt", Pos(2, 2, desdeFinal: true)));
    }

    [Fact]
    public void Eliminar_PorPosicion_HastaElFinal()
    {
        Assert.Equal("ab.txt", NewName("abcdef.txt", Pos(3, 1, hastaFinal: true)));
    }

    [Fact]
    public void Eliminar_PorPosicion_CantidadMayorQueElNombre_BorraHastaElFinal()
    {
        Assert.Equal("ab.txt", NewName("abcdef.txt", Pos(3, 100)));
    }

    [Fact]
    public void Eliminar_PorPosicion_FueraDeRango_NoCambia()
    {
        var it = One("abcdef.txt", Pos(10, 2));
        Assert.Equal("abcdef.txt", it.NewName);
        Assert.Equal(ItemState.SinCambios, it.State);
    }

    [Fact]
    public void Eliminar_PorPosicion_DesdeElFinalFueraDeRango_NoCambia()
    {
        Assert.Equal("abc.txt", NewName("abc.txt", Pos(10, 2, desdeFinal: true)));
    }

    [Fact]
    public void Eliminar_PorPosicion_EnLaExtension()
    {
        var r = Pos(4, 1);
        r.Ambito = Ambito.Extension;
        Assert.Equal("a.jpe", NewName("a.jpeg", r));
    }

    [Fact]
    public void Eliminar_Antes_ConDelimitador()
    {
        Assert.Equal("Tema.mp3", NewName("Grupo_Tema.mp3", Txt(TextoRef.Antes, "_", ")")));
    }

    [Fact]
    public void Eliminar_Antes_SinDelimitador()
    {
        Assert.Equal("_Tema.mp3", NewName("Grupo_Tema.mp3", Txt(TextoRef.Antes, "_", ")", incluir: false)));
    }

    [Fact]
    public void Eliminar_Despues_ConDelimitador()
    {
        Assert.Equal("Tema.mp3", NewName("Tema_v2.mp3", Txt(TextoRef.Despues, "(", "_")));
    }

    [Fact]
    public void Eliminar_Despues_SinDelimitador()
    {
        Assert.Equal("Tema_.mp3", NewName("Tema_v2.mp3", Txt(TextoRef.Despues, "(", "_", incluir: false)));
    }

    [Fact]
    public void Eliminar_Entre_VariosParentesis_ConDelimitadores()
    {
        Assert.Equal("Canción.mp3", NewName("Canción (live) (2020).mp3", Txt(TextoRef.Entre, "(", ")")));
    }

    [Fact]
    public void Eliminar_Entre_GruposEnMedio_QuitaEspaciosDobles()
    {
        Assert.Equal("a b [y] c.txt", NewName("a (x) b [y] (z) c.txt", Txt(TextoRef.Entre, "(", ")")));
    }

    [Fact]
    public void Eliminar_Entre_SinDelimitadores_DejaLosParentesisVacios()
    {
        Assert.Equal("a () ().txt", NewName("a (x) (y).txt", Txt(TextoRef.Entre, "(", ")", incluir: false)));
    }

    [Fact]
    public void Eliminar_Entre_SinCoincidencias_NoTocaLosEspacios()
    {
        var it = One("a  b.txt", Txt(TextoRef.Entre, "(", ")"));
        Assert.Equal("a  b.txt", it.NewName);
        Assert.Equal(ItemState.SinCambios, it.State);
    }

    [Fact]
    public void Eliminar_Entre_DelimitadoresPersonalizados()
    {
        Assert.Equal("foto.jpg", NewName("foto [copia].jpg", Txt(TextoRef.Entre, "[", "]")));
    }

    [Fact]
    public void Eliminar_Entre_SinCierre_NoCambia()
    {
        Assert.Equal("foto (copia.jpg", NewName("foto (copia.jpg", Txt(TextoRef.Entre, "(", ")")));
    }
}

public class InsertarTests
{
    static Rule Pos(string texto, int pos, bool desdeFinal = false)
    {
        var r = Rule.Nueva(RuleType.Insertar);
        r.Texto = texto;
        r.Posicion = pos;
        r.DesdeFinal = desdeFinal;
        return r;
    }

    static Rule Txt(string texto, TextoRef referencia, string delim)
    {
        var r = Rule.Nueva(RuleType.Insertar);
        r.Modo = PosModo.PorTexto;
        r.Texto = texto;
        r.Referencia = referencia;
        r.Delimitador1 = delim;
        r.Delimitador2 = delim;
        return r;
    }

    [Fact]
    public void Insertar_AlPrincipio()
    {
        Assert.Equal("Xabc.txt", NewName("abc.txt", Pos("X", 1)));
    }

    [Fact]
    public void Insertar_EnMedio()
    {
        Assert.Equal("abXc.txt", NewName("abc.txt", Pos("X", 3)));
    }

    [Fact]
    public void Insertar_DesdeElFinal_Posicion1_AlFinalDelNombre()
    {
        Assert.Equal("abcX.txt", NewName("abc.txt", Pos("X", 1, desdeFinal: true)));
    }

    [Fact]
    public void Insertar_PosicionFueraDeRango_SeAnadeAlFinal()
    {
        Assert.Equal("abcX.txt", NewName("abc.txt", Pos("X", 100)));
    }

    [Fact]
    public void Insertar_AntesDeTexto()
    {
        Assert.Equal("Grupo! - Tema.mp3", NewName("Grupo - Tema.mp3", Txt("!", TextoRef.Antes, " - ")));
    }

    [Fact]
    public void Insertar_DespuesDeTexto()
    {
        Assert.Equal("Grupo - 01 Tema.mp3", NewName("Grupo - Tema.mp3", Txt("01 ", TextoRef.Despues, " - ")));
    }

    [Fact]
    public void Insertar_TextoNoEncontrado_NoCambia()
    {
        Assert.Equal("abc.txt", NewName("abc.txt", Txt("X", TextoRef.Despues, "#")));
    }

    [Fact]
    public void Insertar_ConContador()
    {
        var items = Items("a.txt", "b.txt");
        Run(items, null, Pos("{n:2} ", 1));
        Assert.Equal(new[] { "01 a.txt", "02 b.txt" }, NewNames(items));
    }
}

public class CodificarTests
{
    static Rule C(CodecMode m)
    {
        var r = Rule.Nueva(RuleType.Codificar);
        r.Codec = m;
        return r;
    }

    [Fact]
    public void UrlDecode_Porcentaje20EsEspacio()
    {
        Assert.Equal("a b.txt", NewName("a%20b.txt", C(CodecMode.UrlDecode)));
    }

    [Fact]
    public void UrlDecode_ConservaElMas()
    {
        Assert.Equal("a+b.txt", NewName("a+b.txt", C(CodecMode.UrlDecode)));
    }

    [Fact]
    public void HttpDecode_MasEsEspacio()
    {
        Assert.Equal("a b!.txt", NewName("a+b%21.txt", C(CodecMode.HttpDecode)));
    }

    [Fact]
    public void HtmlDecode_Entidades()
    {
        Assert.Equal("Tom & Jerry.txt", NewName("Tom &amp; Jerry.txt", C(CodecMode.HtmlDecode)));
    }

    [Fact]
    public void UrlEncode_EspacioEsPorcentaje20()
    {
        Assert.Equal("a%20b.txt", NewName("a b.txt", C(CodecMode.UrlEncode)));
    }
}

public class ListaTests
{
    [Fact]
    public void Lista_SoloNombreNuevo_AnadeLaExtensionOriginal()
    {
        var items = Items("a.txt", "b.jpg", "c.txt");
        Run(items, null, Lista("uno", "dos"));
        Assert.Equal(new[] { "uno.txt", "dos.jpg", "c.txt" }, NewNames(items));
        Assert.Equal(ItemState.SinCambios, items[2].State);
    }

    [Fact]
    public void Lista_SoloNombreNuevo_NoDuplicaLaExtension()
    {
        Assert.Equal("uno.txt", NewName("a.txt", Lista("uno.txt")));
    }

    [Fact]
    public void Lista_SinAnadirExtension()
    {
        var r = Lista("uno");
        r.AnadirExtOriginal = false;
        Assert.Equal("uno", NewName("a.txt", r));
    }

    [Fact]
    public void Lista_LineaVacia_DejaElNombre()
    {
        var items = Items("a.txt", "b.txt");
        Run(items, null, Lista("", "dos"));
        Assert.Equal(new[] { "a.txt", "dos.txt" }, NewNames(items));
    }

    [Fact]
    public void Lista_CarpetaArchivoNuevo_BuscaPorNombreYCarpeta()
    {
        var items = Items("a.txt", "b.txt", "c.txt");
        var r = Lista(Helpers.Dir + "|a.txt|primero", @"C:\otra|b.txt|no", "B.TXT|segundo");
        r.SoloNombreNuevo = false;
        Run(items, null, r);
        Assert.Equal(new[] { "primero.txt", "segundo.txt", "c.txt" }, NewNames(items));
    }

    [Fact]
    public void Lista_Intercambiar_ColumnasAlReves()
    {
        var r = Lista("nuevo|a.txt");
        r.SoloNombreNuevo = false;
        r.Intercambiar = true;
        Assert.Equal("nuevo.txt", NewName("a.txt", r));
    }

    [Fact]
    public void Lista_SoloNombreNuevo_ConColumnas_UsaLaUltimaOLaPenultimaSiIntercambia()
    {
        Assert.Equal("der.txt", NewName("a.txt", Lista("izq|der")));
        var r = Lista("izq|der");
        r.Intercambiar = true;
        Assert.Equal("izq.txt", NewName("a.txt", r));
    }
}

public class CadenaDeReglasTests
{
    [Fact]
    public void ReglaInactiva_SeIgnora()
    {
        var r = new Rule { Tipo = RuleType.Mayusculas, ModoMayusculas = CaseMode.Mayusculas, Activa = false };
        var it = One("abc.txt", r);
        Assert.Equal("abc.txt", it.NewName);
        Assert.Equal(ItemState.SinCambios, it.State);
    }

    [Fact]
    public void ElOrdenDeLasReglasImporta()
    {
        var upper = new Rule { Tipo = RuleType.Mayusculas, ModoMayusculas = CaseMode.Mayusculas };
        Assert.Equal("XBC.txt", NewName("abc.txt", Reemplazar("a", "x"), upper));
        Assert.Equal("xBC.txt", NewName("abc.txt", upper, Reemplazar("a", "x")));
    }

    [Fact]
    public void VariasReglasSeEncadenan()
    {
        var del = new Rule { Tipo = RuleType.Eliminar, Modo = PosModo.PorTexto, Referencia = TextoRef.Entre };
        var cap = new Rule { Tipo = RuleType.Mayusculas, ModoMayusculas = CaseMode.Capitalizar };
        Assert.Equal("Mi Cancion.mp3", NewName("mi_cancion (copia).mp3", Reemplazar("_", " "), del, cap));
    }
}

/// <summary>Vista previa con elementos creados desde archivos reales.</summary>
public sealed class PreviewEnDiscoTests : IDisposable
{
    readonly TempDir tmp = new();
    public void Dispose() => tmp.Dispose();

    [Fact]
    public void FileItemCreate_LeeDatosDelDisco()
    {
        var p = tmp.MakeFile("foto.jpg", "12345");
        var it = FileItem.Create(p, false, 7);
        Assert.NotNull(it);
        Assert.Equal("foto.jpg", it.Name);
        Assert.Equal("foto.jpg", it.NewName);
        Assert.Equal(".jpg", it.Extension);
        Assert.Equal(5, it.Size);
        Assert.Equal(7, it.AddOrder);
        Assert.False(it.IsFolder);
    }

    [Fact]
    public void FileItemCreate_ArchivoInexistente_DevuelveNull()
    {
        Assert.Null(FileItem.Create(tmp.P("no-existe.txt"), false, 0));
    }

    [Fact]
    public void Preview_Carpeta_UsaLaCarpetaReal()
    {
        var it = FileItem.Create(tmp.MakeFile("a.txt"), false, 0);
        RenameEngine.Preview(new[] { it }, new[] { Plantilla("{carpeta}-{n:2}{ext}") }, new EngineOptions());
        Assert.Equal(Path.GetFileName(tmp.Root) + "-01.txt", it.NewName);
        Assert.Equal(ItemState.Cambia, it.State);
    }

    [Fact]
    public void Preview_ChocaConArchivoRealFueraDeLaLista()
    {
        tmp.MakeFile("x.txt");
        var it = FileItem.Create(tmp.MakeFile("a.txt"), false, 0);
        RenameEngine.Preview(new[] { it }, new[] { Plantilla("x{ext}") }, new EngineOptions());
        Assert.Equal(ItemState.Error, it.State);
        Assert.Equal("Ya existe un archivo con ese nombre", it.Status);
    }

    [Fact]
    public void Preview_SoloMayusculas_EnDisco_Permitido()
    {
        var it = FileItem.Create(tmp.MakeFile("abc.txt"), false, 0);
        var rule = new Rule { Tipo = RuleType.Mayusculas, ModoMayusculas = CaseMode.Mayusculas };
        RenameEngine.Preview(new[] { it }, new[] { rule }, new EngineOptions());
        Assert.Equal("ABC.txt", it.NewName);
        Assert.Equal(ItemState.Cambia, it.State);
    }

    [Fact]
    public void Preview_Intercambio_EnDisco_Permitido()
    {
        var a = FileItem.Create(tmp.MakeFile("a.txt"), false, 0);
        var b = FileItem.Create(tmp.MakeFile("b.txt"), false, 1);
        RenameEngine.Preview(new[] { a, b }, new[] { Lista("b", "a") }, new EngineOptions());
        Assert.Equal("b.txt", a.NewName);
        Assert.Equal("a.txt", b.NewName);
        Assert.Equal(ItemState.Cambia, a.State);
        Assert.Equal(ItemState.Cambia, b.State);
    }
}
