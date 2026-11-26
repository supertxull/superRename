namespace SuperRename.Tests;

public sealed class FileOperationsTests : IDisposable
{
    readonly TempDir tmp = new();
    public void Dispose() => tmp.Dispose();

    static FileOp Ren(string from, string to, bool folder = false) =>
        new FileOp { Kind = OpKind.Renombrar, From = from, To = to, Folder = folder };

    static HistoryEntry Entry(OperationResult r) => new HistoryEntry { Description = "prueba", Ops = r.Done.ToList() };

    [Fact]
    public void Rename_Simple()
    {
        var a = tmp.MakeFile("a.txt", "A");
        var r = FileOperations.Rename(new[] { Ren(a, tmp.P("b.txt")) });
        Assert.Empty(r.Errors);
        Assert.Single(r.Done);
        Assert.Equal(new[] { "b.txt" }, tmp.FileNames());
        Assert.Equal("A", File.ReadAllText(tmp.P("b.txt")));
    }

    [Fact]
    public void Rename_IntercambioDeDosNombres()
    {
        var a = tmp.MakeFile("a.txt", "A");
        var b = tmp.MakeFile("b.txt", "B");
        var r = FileOperations.Rename(new[] { Ren(a, b), Ren(b, a) });
        Assert.Empty(r.Errors);
        Assert.Equal(2, r.Done.Count);
        Assert.Equal("B", File.ReadAllText(a));
        Assert.Equal("A", File.ReadAllText(b));
        Assert.Equal(new[] { "a.txt", "b.txt" }, tmp.FileNames());
    }

    [Fact]
    public void Rename_SoloMayusculas()
    {
        var a = tmp.MakeFile("foto.jpg", "F");
        var r = FileOperations.Rename(new[] { Ren(a, tmp.P("FOTO.jpg")) });
        Assert.Empty(r.Errors);
        Assert.Equal(new[] { "FOTO.jpg" }, tmp.FileNames());
    }

    [Fact]
    public void Rename_CarpetaYArchivoDentro_EnElMismoLote()
    {
        var dir = tmp.MakeDir("album");
        var file = tmp.MakeFile(Path.Combine("album", "a.txt"), "A");
        // La carpeta va primero en la lista: el motor debe procesar antes el archivo (más profundo).
        var ops = new[] { Ren(dir, tmp.P("disco"), folder: true), Ren(file, tmp.P("album", "b.txt")) };
        var r = FileOperations.Rename(ops);
        Assert.Empty(r.Errors);
        Assert.Equal(2, r.Done.Count);
        Assert.False(Directory.Exists(dir));
        Assert.True(File.Exists(tmp.P("disco", "b.txt")));
        Assert.Equal("A", File.ReadAllText(tmp.P("disco", "b.txt")));
    }

    [Fact]
    public void Undo_RestauraCarpetaYArchivo()
    {
        var dir = tmp.MakeDir("album");
        var file = tmp.MakeFile(Path.Combine("album", "a.txt"), "A");
        var r = FileOperations.Rename(new[] { Ren(dir, tmp.P("disco"), folder: true), Ren(file, tmp.P("album", "b.txt")) });
        Assert.Empty(r.Errors);

        var u = FileOperations.Undo(Entry(r));
        Assert.Empty(u.Errors);
        Assert.True(File.Exists(file));
        Assert.False(Directory.Exists(tmp.P("disco")));
        Assert.Equal(new[] { "a.txt" }, tmp.FileNames(dir));
    }

    [Fact]
    public void Undo_RestauraIntercambioYMayusculas()
    {
        var a = tmp.MakeFile("a.txt", "A");
        var b = tmp.MakeFile("b.txt", "B");
        var c = tmp.MakeFile("c.txt", "C");
        var r = FileOperations.Rename(new[] { Ren(a, b), Ren(b, a), Ren(c, tmp.P("C.txt")) });
        Assert.Empty(r.Errors);

        var u = FileOperations.Undo(Entry(r));
        Assert.Empty(u.Errors);
        Assert.Equal("A", File.ReadAllText(a));
        Assert.Equal("B", File.ReadAllText(b));
        Assert.Equal(new[] { "a.txt", "b.txt", "c.txt" }, tmp.FileNames());
    }

    [Fact]
    public void Rename_DestinoYaExiste_DaErrorYConservaElOriginal()
    {
        var a = tmp.MakeFile("a.txt", "A");
        var b = tmp.MakeFile("b.txt", "B");
        var r = FileOperations.Rename(new[] { Ren(a, b) });
        Assert.Single(r.Errors);
        Assert.Empty(r.Done);
        Assert.Equal("A", File.ReadAllText(a));
        Assert.Equal("B", File.ReadAllText(b));
        Assert.Empty(Directory.GetFileSystemEntries(tmp.Root, ".sr~*"));
    }

    [Fact]
    public void Copy_YDeshacerBorraLasCopias()
    {
        var src = tmp.MakeFile(Path.Combine("origen", "a.txt"), "A");
        var dest = tmp.P("destino", "nuevo.txt");
        var r = FileOperations.CopyOrMove(new[] { new FileOp { From = src, To = dest } }, move: false, skipExisting: false);
        Assert.Empty(r.Errors);
        Assert.Single(r.Done);
        Assert.Equal(OpKind.Copiar, r.Done[0].Kind);
        Assert.True(File.Exists(src));
        Assert.Equal("A", File.ReadAllText(dest));

        var u = FileOperations.Undo(Entry(r));
        Assert.Empty(u.Errors);
        Assert.False(File.Exists(dest));
        Assert.True(File.Exists(src));
    }

    [Fact]
    public void CopyCarpeta_YDeshacer()
    {
        tmp.MakeFile(Path.Combine("origen", "sub", "a.txt"), "A");
        var src = tmp.P("origen");
        var dest = tmp.P("destino", "copia");
        var r = FileOperations.CopyOrMove(new[] { new FileOp { From = src, To = dest, Folder = true } }, move: false, skipExisting: false);
        Assert.Empty(r.Errors);
        Assert.Equal("A", File.ReadAllText(Path.Combine(dest, "sub", "a.txt")));

        var u = FileOperations.Undo(Entry(r));
        Assert.Empty(u.Errors);
        Assert.False(Directory.Exists(dest));
        Assert.True(File.Exists(tmp.P("origen", "sub", "a.txt")));
    }

    [Fact]
    public void Move_YDeshacer()
    {
        var src = tmp.MakeFile(Path.Combine("origen", "a.txt"), "A");
        var dest = tmp.P("destino", "nuevo.txt");
        var r = FileOperations.CopyOrMove(new[] { new FileOp { From = src, To = dest } }, move: true, skipExisting: false);
        Assert.Empty(r.Errors);
        Assert.Equal(OpKind.Mover, r.Done[0].Kind);
        Assert.False(File.Exists(src));
        Assert.True(File.Exists(dest));

        var u = FileOperations.Undo(Entry(r));
        Assert.Empty(u.Errors);
        Assert.True(File.Exists(src));
        Assert.False(File.Exists(dest));
    }

    [Fact]
    public void CopyOrMove_SaltarSiExiste()
    {
        var src = tmp.MakeFile(Path.Combine("origen", "a.txt"), "nuevo");
        var dest = tmp.MakeFile(Path.Combine("destino", "a.txt"), "viejo");
        var r = FileOperations.CopyOrMove(new[] { new FileOp { From = src, To = dest } }, move: false, skipExisting: true);
        Assert.Equal(1, r.Skipped);
        Assert.Empty(r.Errors);
        Assert.Empty(r.Done);
        Assert.Equal("viejo", File.ReadAllText(dest));
    }

    [Fact]
    public void CopyOrMove_SinSaltar_SiExisteDaError()
    {
        var src = tmp.MakeFile(Path.Combine("origen", "a.txt"), "nuevo");
        var dest = tmp.MakeFile(Path.Combine("destino", "a.txt"), "viejo");
        var r = FileOperations.CopyOrMove(new[] { new FileOp { From = src, To = dest } }, move: true, skipExisting: false);
        Assert.Equal(0, r.Skipped);
        Assert.Single(r.Errors);
        Assert.True(File.Exists(src));
        Assert.Equal("viejo", File.ReadAllText(dest));
    }

    [Fact]
    public void UpdatePaths_ActualizaElementoYSuContenido()
    {
        var dir = Helpers.Fake(@"C:\t\dir", folder: true);
        var inner = Helpers.Fake(@"C:\t\dir\a.txt");
        var deep = Helpers.Fake(@"C:\t\dir\sub\b.txt");
        var similar = Helpers.Fake(@"C:\t\dirx\c.txt");
        var items = new[] { dir, inner, deep, similar };

        FileOperations.UpdatePaths(items, @"C:\t\dir", @"C:\t\nuevo", folder: true);

        Assert.Equal(@"C:\t\nuevo", dir.FullPath);
        Assert.Equal(@"C:\t\nuevo\a.txt", inner.FullPath);
        Assert.Equal(@"C:\t\nuevo\sub\b.txt", deep.FullPath);
        Assert.Equal(@"C:\t\dirx\c.txt", similar.FullPath);
    }

    [Fact]
    public void UpdatePaths_Archivo_SoloCambiaEseElemento()
    {
        var a = Helpers.Fake(@"C:\t\a.txt");
        var b = Helpers.Fake(@"C:\t\b.txt");
        FileOperations.UpdatePaths(new[] { a, b }, @"C:\T\A.TXT", @"C:\t\z.txt", folder: false);
        Assert.Equal(@"C:\t\z.txt", a.FullPath);
        Assert.Equal(@"C:\t\b.txt", b.FullPath);
    }

    [Fact]
    public void History_SeGuardaYSeCargaDeDisco()
    {
        var file = tmp.P("historial.json");
        var h = new History(file);
        h.Push(new HistoryEntry { Description = "uno", Ops = { Ren(@"C:\a.txt", @"C:\b.txt") } });
        h.Push(new HistoryEntry { Description = "etiquetas", Tags = new List<TagSnapshot> { new TagSnapshot { Path = @"C:\a.mp3", Data = new TagData() } } });

        var h2 = new History(file);
        Assert.Single(h2.Entries); // las ediciones de etiquetas no se guardan
        Assert.Equal("uno", h2.Entries[0].Description);
        Assert.Equal(@"C:\b.txt", h2.Entries[0].Ops[0].To);

        var popped = h2.Pop();
        Assert.Equal("uno", popped.Description);
        Assert.Null(h2.Pop());
        Assert.Empty(new History(file).Entries);
    }

    [Fact]
    public void History_RespetaElMaximo()
    {
        var h = new History(null) { MaxEntries = 3 };
        for (int i = 0; i < 5; i++) h.Push(new HistoryEntry { Description = i.ToString() });
        Assert.Equal(new[] { "2", "3", "4" }, h.Entries.Select(e => e.Description).ToArray());
    }

    [Fact]
    public void History_ArchivoDanado_EmpiezaVacio()
    {
        var file = tmp.MakeFile("historial.json", "{ esto no es json");
        Assert.Empty(new History(file).Entries);
    }
}
