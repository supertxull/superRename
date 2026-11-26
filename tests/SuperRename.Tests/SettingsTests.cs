namespace SuperRename.Tests;

public sealed class SettingsTests : IDisposable
{
    readonly TempDir tmp = new();
    public void Dispose() => tmp.Dispose();

    [Fact]
    public void Load_ArchivoInexistente_DevuelveValoresPorDefecto()
    {
        var file = tmp.P("superRename.json");
        var s = Settings.Load(file);
        Assert.Equal(file, s.FilePath);
        Assert.Equal(Tema.Sistema, s.Tema);
        Assert.NotNull(s.Motor);
        Assert.NotNull(s.Escaneo);
        Assert.Empty(s.Reglas);
    }

    [Fact]
    public void SaveYLoad_IdaYVuelta()
    {
        var file = tmp.P("superRename.json");
        var s = Settings.Load(file);
        s.Tema = Tema.Oscuro;
        s.TamanoFuente = 15.5;
        s.Motor.SufijoDuplicados = true;
        s.Motor.FormatoSufijo = " (#)";
        s.Escaneo.Filtro = "*.jpg";
        s.Rutas.Add(@"C:\fotos");
        s.Atajos["Renombrar"] = "Ctrl+R";
        s.Reglas.Add(new Rule { Tipo = RuleType.Reemplazar, Buscar = "a", ReemplazarPor = "b", Activa = false });
        s.Reglas.Add(new Rule { Tipo = RuleType.Lista, Lineas = new List<string> { "uno", "dos" } });
        Assert.True(s.Save());
        Assert.False(File.Exists(file + ".tmp"));

        var t = Settings.Load(file);
        Assert.Equal(Tema.Oscuro, t.Tema);
        Assert.Equal(15.5, t.TamanoFuente);
        Assert.True(t.Motor.SufijoDuplicados);
        Assert.Equal(" (#)", t.Motor.FormatoSufijo);
        Assert.Equal("*.jpg", t.Escaneo.Filtro);
        Assert.Equal(new[] { @"C:\fotos" }, t.Rutas.ToArray());
        Assert.Equal("Ctrl+R", t.Atajos["Renombrar"]);
        Assert.Equal(2, t.Reglas.Count);
        Assert.Equal(RuleType.Reemplazar, t.Reglas[0].Tipo);
        Assert.Equal("a", t.Reglas[0].Buscar);
        Assert.False(t.Reglas[0].Activa);
        Assert.Equal(new[] { "uno", "dos" }, t.Reglas[1].Lineas.ToArray());
    }

    [Fact]
    public void Load_ArchivoDanado_DevuelveValoresPorDefectoYGuardaCopia()
    {
        var file = tmp.MakeFile("superRename.json", "{ esto no es json");
        var s = Settings.Load(file);
        Assert.NotNull(s);
        Assert.Equal(Tema.Sistema, s.Tema);
        Assert.Empty(s.Reglas);
        Assert.Equal(file, s.FilePath);
        Assert.True(File.Exists(file + ".dañado"));
    }

    [Fact]
    public void Load_ListasNulasEnElJson_SeInicializan()
    {
        var file = tmp.MakeFile("superRename.json", "{\"Motor\":null,\"Reglas\":[{\"Tipo\":\"Lista\",\"Lineas\":null}],\"Rutas\":null}");
        var s = Settings.Load(file);
        Assert.NotNull(s.Motor);
        Assert.NotNull(s.Rutas);
        Assert.Single(s.Reglas);
        Assert.Equal(RuleType.Lista, s.Reglas[0].Tipo);
        Assert.NotNull(s.Reglas[0].Lineas);
    }

    [Fact]
    public void Remember_MueveDuplicadosAlPrincipioYRespetaElMaximo()
    {
        var list = new List<string>();
        Settings.Remember(list, "a", 3);
        Settings.Remember(list, "b", 3);
        Settings.Remember(list, "c", 3);
        Settings.Remember(list, "A", 3);
        Assert.Equal(new[] { "A", "c", "b" }, list.ToArray());
        Settings.Remember(list, "d", 3);
        Assert.Equal(new[] { "d", "A", "c" }, list.ToArray());
    }

    [Fact]
    public void Remember_IgnoraVaciosYNull()
    {
        var list = new List<string> { "a" };
        Settings.Remember(list, "  ");
        Settings.Remember(list, null);
        Settings.Remember(null, "x");
        Assert.Equal(new[] { "a" }, list.ToArray());
    }

    [Fact]
    public void Presets_GuardarListarCargarYBorrar()
    {
        var folder = tmp.P("presets");
        var rules = new List<Rule>
        {
            Helpers.Plantilla("{n:3}{ext}"),
            new Rule { Tipo = RuleType.Mayusculas, ModoMayusculas = CaseMode.Capitalizar, TratarComoLetra = "'" }
        };
        Presets.Save(folder, "Mi preset", rules);
        Presets.Save(folder, "p10", new List<Rule>());
        Presets.Save(folder, "p2", new List<Rule>());

        Assert.Equal(new[] { "Mi preset", "p2", "p10" }, Presets.List(folder).ToArray());

        var loaded = Presets.Load(folder, "Mi preset");
        Assert.Equal(2, loaded.Count);
        Assert.Equal(RuleType.Plantilla, loaded[0].Tipo);
        Assert.Equal("{n:3}{ext}", loaded[0].Patron);
        Assert.Equal(Ambito.Completo, loaded[0].Ambito);
        Assert.Equal(CaseMode.Capitalizar, loaded[1].ModoMayusculas);

        Presets.Delete(folder, "Mi preset");
        Assert.DoesNotContain("Mi preset", Presets.List(folder));
    }

    [Fact]
    public void Presets_ListDeCarpetaInexistente_Vacia()
    {
        Assert.Empty(Presets.List(tmp.P("no-existe")));
    }

    [Fact]
    public void Presets_SaveFileYLoadFile()
    {
        var file = tmp.P("reglas.json");
        Presets.SaveFile(file, new List<Rule> { new Rule { Tipo = RuleType.Codificar, Codec = CodecMode.HtmlDecode } });
        var r = Presets.LoadFile(file);
        Assert.Single(r);
        Assert.Equal(CodecMode.HtmlDecode, r[0].Codec);
        Assert.NotNull(r[0].Lineas);
    }

    [Fact]
    public void Presets_SafeName()
    {
        Assert.Equal("a_b", Presets.SafeName("a/b"));
        Assert.Equal("Sin nombre", Presets.SafeName("   "));
        Assert.Equal("Sin nombre", Presets.SafeName(null));
    }

    [Fact]
    public void Rule_Clone_EsIndependiente()
    {
        var r = new Rule { Tipo = RuleType.Lista, Buscar = "x", Lineas = new List<string> { "a" } };
        var c = r.Clone();
        Assert.Equal(RuleType.Lista, c.Tipo);
        Assert.Equal("x", c.Buscar);
        c.Lineas.Add("b");
        Assert.Single(r.Lineas);
    }

    [Fact]
    public void Rule_CopyFrom_CopiaTodoYDuplicaLaLista()
    {
        var src = new Rule { Tipo = RuleType.Insertar, Texto = "hola", Posicion = 3, Lineas = new List<string> { "a" } };
        var dst = new Rule();
        dst.CopyFrom(src);
        Assert.Equal(RuleType.Insertar, dst.Tipo);
        Assert.Equal("hola", dst.Texto);
        Assert.Equal(3, dst.Posicion);
        Assert.NotSame(src.Lineas, dst.Lineas);
        Assert.Equal(new[] { "a" }, dst.Lineas.ToArray());
    }
}
