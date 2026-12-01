using static SuperRename.Tests.Helpers;

namespace SuperRename.Tests;

/// <summary>Solo se renombran los elementos marcados con la casilla.</summary>
public class MarcadoTests
{
    [Fact]
    public void NoMarcado_NoSeRenombra()
    {
        var items = Items("a.jpg", "b.jpg");
        items[1].Marcado = false;
        Run(items, null, Plantilla("x_{nombre}{ext}"));
        Assert.Equal("x_a.jpg", items[0].NewName);
        Assert.Equal(ItemState.Cambia, items[0].State);
        Assert.Equal("b.jpg", items[1].NewName);
        Assert.Equal(ItemState.SinCambios, items[1].State);
        Assert.Equal("No marcado", items[1].Status);
    }

    [Fact]
    public void ElContador_SeSaltaLosNoMarcados()
    {
        var items = Items("a.jpg", "b.jpg", "c.jpg");
        items[1].Marcado = false;
        Run(items, null, Plantilla("img_{n}{ext}"));
        Assert.Equal(new[] { "img_1.jpg", "b.jpg", "img_2.jpg" }, NewNames(items));
    }

    [Fact]
    public void NoMarcado_SigueOcupandoSuNombre()
    {
        var items = Items("a.jpg", "b.jpg");
        items[1].Marcado = false;
        Run(items, null, Plantilla("b{ext}"));
        Assert.Equal(ItemState.Error, items[0].State);
        Assert.Equal(ItemState.SinCambios, items[1].State);
    }

    [Fact]
    public void AutoZeroFill_CuentaSoloLosMarcados()
    {
        var names = Enumerable.Range(1, 12).Select(i => $"f{i}.jpg").ToArray();
        var items = Items(names);
        for (int i = 9; i < 12; i++) items[i].Marcado = false; // quedan 9 marcados → 1 cifra
        Run(items, new EngineOptions { AutoZeroFill = true }, Plantilla("{n}{ext}"));
        Assert.Equal("1.jpg", items[0].NewName);
        Assert.Equal("9.jpg", items[8].NewName);
    }
}
