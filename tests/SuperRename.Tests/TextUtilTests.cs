namespace SuperRename.Tests;

public class NaturalComparerTests
{
    [Fact]
    public void NumerosSeComparanPorValor()
    {
        Assert.True(NaturalComparer.Instance.Compare("foto 2", "foto 10") < 0);
        Assert.True(NaturalComparer.Instance.Compare("foto 10", "foto 2") > 0);
    }

    [Fact]
    public void NoDistingueMayusculas()
    {
        Assert.Equal(0, NaturalComparer.Instance.Compare("FOTO 2", "foto 2"));
        Assert.True(NaturalComparer.Instance.Compare("a", "B") < 0);
    }

    [Fact]
    public void MismoValor_MenosCerosVaPrimero()
    {
        Assert.True(NaturalComparer.Instance.Compare("foto 2", "foto 02") < 0);
    }

    [Fact]
    public void PrefijoCortoVaPrimero()
    {
        Assert.True(NaturalComparer.Instance.Compare("foto", "foto 1") < 0);
        Assert.Equal(0, NaturalComparer.Instance.Compare(null, ""));
    }

    [Fact]
    public void OrdenaUnaLista()
    {
        var list = new List<string> { "foto 10.jpg", "Foto 1.jpg", "foto 2.jpg", "foto 100.jpg", "album.jpg" };
        list.Sort(NaturalComparer.Instance);
        Assert.Equal(new[] { "album.jpg", "Foto 1.jpg", "foto 2.jpg", "foto 10.jpg", "foto 100.jpg" }, list.ToArray());
    }
}

public class TextUtilTests
{
    [Theory]
    [InlineData("hola mundo", CaseMode.Mayusculas, "HOLA MUNDO")]
    [InlineData("HOLA Mundo", CaseMode.Minusculas, "hola mundo")]
    [InlineData("hOLA mUNDO", CaseMode.Capitalizar, "Hola Mundo")]
    [InlineData("don't stop", CaseMode.Capitalizar, "Don't Stop")]
    [InlineData("  hOLA mUNDO", CaseMode.Frase, "  Hola mundo")]
    [InlineData("aBc", CaseMode.Ninguno, "aBc")]
    [InlineData("ñandú", CaseMode.Mayusculas, "ÑANDÚ")]
    public void ChangeCase(string input, CaseMode mode, string expected)
    {
        Assert.Equal(expected, TextUtil.ChangeCase(input, mode, "'"));
    }

    [Fact]
    public void ChangeCase_NullYVacio()
    {
        Assert.Equal("", TextUtil.ChangeCase(null, CaseMode.Mayusculas, "'"));
        Assert.Equal("", TextUtil.ChangeCase("", CaseMode.Capitalizar, null));
    }

    [Fact]
    public void ChangeCase_CapitalizarSinLetrasExtra()
    {
        Assert.Equal("Don'T", TextUtil.ChangeCase("don't", CaseMode.Capitalizar, null));
    }

    [Fact]
    public void RemoveAccents_QuitaTildesPeroConservaEnye()
    {
        Assert.Equal("Cancion Ñandu pinguino año", TextUtil.RemoveAccents("Canción Ñandú pingüino año"));
    }

    [Fact]
    public void RemoveAccents_OtrosIdiomas()
    {
        Assert.Equal("Ca cafe a", TextUtil.RemoveAccents("Ça café à"));
    }

    [Theory]
    [InlineData("a%20b", CodecMode.UrlDecode, "a b")]
    [InlineData("a+b", CodecMode.UrlDecode, "a+b")]
    [InlineData("a+b", CodecMode.HttpDecode, "a b")]
    [InlineData("a b", CodecMode.HttpEncode, "a+b")]
    [InlineData("a b", CodecMode.UrlEncode, "a%20b")]
    [InlineData("&amp;&lt;", CodecMode.HtmlDecode, "&<")]
    [InlineData("&<", CodecMode.HtmlEncode, "&amp;&lt;")]
    public void Codec(string input, CodecMode mode, string expected)
    {
        Assert.Equal(expected, TextUtil.Codec(input, mode));
    }
}

public class TokensTests
{
    [Theory]
    [InlineData(5, 3, "005")]
    [InlineData(-5, 3, "-005")]
    [InlineData(1234, 2, "1234")]
    [InlineData(7, 0, "7")]
    [InlineData(0, 1, "0")]
    public void Pad(long value, int digits, string expected)
    {
        Assert.Equal(expected, Tokens.Pad(value, digits));
    }

    static TokenContext Ctx(FileItem it, Rule r = null) => new TokenContext
    {
        Item = it,
        OriginalBase = Path.GetFileNameWithoutExtension(it.Name),
        OriginalExt = Path.GetExtension(it.Name),
        CounterIndex = _ => 2,
        Rule = r ?? new Rule(),
        Options = new EngineOptions()
    };

    [Fact]
    public void Expand_TokensBasicos()
    {
        var it = Helpers.Fake(@"C:\fake\fotos\playa.jpg");
        Assert.Equal("fotos-playa-003.jpg", Tokens.Expand("{carpeta}-{nombre}-{n:3}{ext}", Ctx(it)));
    }

    [Fact]
    public void Expand_NoDistingueMayusculasEnElToken()
    {
        var it = Helpers.Fake(@"C:\fake\fotos\playa.jpg");
        Assert.Equal("playa.jpg", Tokens.Expand("{NOMBRE}{Ext}", Ctx(it)));
    }

    [Fact]
    public void Expand_SinTokens_DevuelveIgual()
    {
        var it = Helpers.Fake(@"C:\fake\fotos\playa.jpg");
        Assert.Equal("texto", Tokens.Expand("texto", Ctx(it)));
        Assert.Equal("", Tokens.Expand(null, Ctx(it)));
        Assert.Equal("{raro}", Tokens.Expand("{raro}", Ctx(it)));
    }

    [Fact]
    public void HasTokens()
    {
        Assert.True(Tokens.HasTokens("a{n}"));
        Assert.False(Tokens.HasTokens("abc"));
        Assert.False(Tokens.HasTokens(null));
    }
}
