using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Filme3d;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A pista do flash do Filme 3D (item 57; o único efeito da linha do tempo): a conta do branco, a validação, a marca
/// "flash" da cinemática no tempo real do PS2 (o Lua e a engine: cinematica.c, script.c, o CINEMATEST confere o branco
/// no console) e o flash pintado nos quadros do vídeo (a prévia e o MP4/MPEG usam o mesmo desenho).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2Filme3dFlashTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2flash_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2Filme3dFlashTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private string Projeto()
    {
        string p = Path.Combine(_dir, "proj");
        Directory.CreateDirectory(Path.Combine(p, "src"));
        File.WriteAllText(Path.Combine(p, "ps2projeto.json"), "{\"plataforma\": \"PS2\", \"tipo\": \"3D\", \"nome\": \"F\", \"modelo\": \"modelo3d\", \"personagem\": \"Humano\"}");
        string tomada = Path.Combine(_dir, "ex.psmov3d");
        Filme3dExemplo.Gravar(tomada, 4.0);
        var arq = new Filme3dArquivo();
        Filme3dDef f = arq.Importar(p, tomada);
        f.DistanciaM = Vector3.Distance(Filme3dExemplo.Camera(0, 4).Pos, new Vector3(0, Filme3dExemplo.AlturaQuadril, 0));
        f.Flashes = [new FlashFilme { T = 1.0, Segundos = 0.5, Forca = 1 }, new FlashFilme { T = 2.5, Segundos = 0.25, Forca = 0.5f }];
        arq.Salvar(p);
        return p;
    }

    [Fact]
    public void OBrancoSomeEmLinhaRetaEOMaiorVence()
    {
        List<FlashFilme> fl = [new() { T = 1, Segundos = 0.5, Forca = 1 }, new() { T = 1.2, Segundos = 1, Forca = 0.4f }];
        Assert.Equal(0f, Filme3dFlash.Alfa(fl, 0.99));
        Assert.Equal(1f, Filme3dFlash.Alfa(fl, 1.0), 4);
        Assert.Equal(0.5f, Filme3dFlash.Alfa(fl, 1.25), 4);
        Assert.Equal(0.4f * 0.5f, Filme3dFlash.Alfa(fl, 1.7), 4); // o 1º já sumiu; o 2º no meio
        Assert.Equal(0f, Filme3dFlash.Alfa(fl, 2.2));
        // a cor vai para o branco pelo alfa; o alfa da imagem fica
        int[] px = [unchecked((int)0xFF000000), unchecked((int)0xFF204060)];
        Assert.Equal(unchecked((int)0xFFFFFFFF), Filme3dFlash.Aplicar(px, 1)[0]);
        int meio = Filme3dFlash.Aplicar(px, 0.5f)[0];
        Assert.Equal(127, (meio >> 16) & 0xFF);
        Assert.Same(px, Filme3dFlash.Aplicar(px, 0));
    }

    [Fact]
    public void AValidacaoConfereOsFlashes()
    {
        string p = Projeto();
        Filme3dArquivo arq = Filme3dArquivo.Ler(p);
        Assert.Empty(arq.Validar(p).Erros);
        Filme3dDef f = arq.Filmes[0];
        Assert.Equal(2, f.Flashes.Count); // o filme3d.json guarda a pista
        f.Flashes.Add(new FlashFilme { T = 9, Segundos = 0.2 });                 // fora do corte de 4 s
        f.Flashes.Add(new FlashFilme { T = 1, Segundos = 0 });                   // não some
        f.Flashes.Add(new FlashFilme { T = 1, Segundos = 0.2, Forca = 1.5f });   // forte demais
        var erros = arq.Validar(p).Erros;
        Assert.Contains(erros, e => e.Contains("fora do corte", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("some em 0 s", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("força do flash", StringComparison.Ordinal));
        f.Flashes = [.. Enumerable.Range(0, 8).Select(i => new FlashFilme { T = i * 0.4, Segundos = 0.1 })];
        Assert.Contains(arq.Validar(p).Erros, e => e.Contains("o máximo é 7", StringComparison.Ordinal));
        // a cópia do filme leva a pista sem dividir a lista
        Filme3dDef c = f.Clone();
        c.Flashes[0].T = 3;
        Assert.Equal(0, f.Flashes[0].T);
    }

    [Fact]
    public void NoTempoRealDoPs2OFlashViraAMarcaDaCinematica()
    {
        string p = Projeto();
        ResultadoFilme3d r = Filme3dEstudio.Exportar(p, "ex", ModoExportacao.TempoReal);
        Assert.True(r.Ok, r.Mensagem);
        Cinematica c = Assert.Single(Ps2Cinematicas.Ler(p), x => x.Nome == "filme_ex");
        var fl = c.Marcas.Where(m => m.Tipo == "flash").ToList();
        Assert.Equal([(1f, 128f, 0.5f), (2.5f, 64f, 0.25f)], fl.Select(m => (m.T, m.Alfa, m.Segundos)));
        Assert.Empty(Ps2Cinematicas.Validar([c]).Erros);
        string lua = Ps2Cinematicas.Lua([c]);
        Assert.Contains("{t = 1, flash = {128, 0.5}}", lua, StringComparison.Ordinal);
        Assert.Contains("{t = 2.5, flash = {64, 0.25}}", lua, StringComparison.Ordinal);
        fl[0].Alfa = 0;
        Assert.NotEmpty(Ps2Cinematicas.Validar([c]).Erros);
    }

    [Fact]
    public void AEngineDoPs2DesenhaOFlashEOLuaLeAMarca()
    {
        string src = Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src");
        string cin = File.ReadAllText(Path.Combine(src, "cinematica.c")), h = File.ReadAllText(Path.Combine(src, "cinematica.h"));
        string scr = File.ReadAllText(Path.Combine(src, "script.c"));
        // o tipo novo no fim do enum (os números dos outros não mudam) e a camada 2D dele
        Assert.Contains("CIN_FIM, CIN_FILME, CIN_FLASH };", h, StringComparison.Ordinal);
        Assert.Contains("#define CIN_C2D_FLASH 28", h, StringComparison.Ordinal);
        Assert.Contains("case CIN_FLASH:", cin, StringComparison.Ordinal);
        Assert.Contains("C2d_Retangulo(CIN_C2D_FLASH, 0, 0, CIN_TELA_L, CIN_TELA_A, 255, 255, 255,", cin, StringComparison.Ordinal);
        Assert.Contains("o flash %d -> %d -> apagado", cin, StringComparison.Ordinal); // o CINEMATEST mede o branco no console
        Assert.Contains("lua_getfield(L, m_ix, \"flash\");", scr, StringComparison.Ordinal);
        // os tipos do Studio são os que o Lua da engine lê
        foreach (string t in Ps2Cinematicas.Tipos.Where(t => t != "fim"))
            Assert.Contains($"lua_getfield(L, m_ix, \"{t}\");", scr, StringComparison.Ordinal);
        // as cópias da engine nos projetos têm o flash (o atualizar-engine)
        foreach (string proj in (string[])["MeuJogoPS2", "MeshDepth"]) // (o Farol fora dos testes, 27/11)
            Assert.Contains("case CIN_FLASH:", File.ReadAllText(Path.Combine(Raiz.Repo(), "projects_ps2", proj, "src", "cinematica.c")), StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task AAbaPoeETiraOFlashNoQuadroEscolhido()
    {
        string p = Path.Combine(_dir, "aba");
        Directory.CreateDirectory(p);
        File.WriteAllText(Path.Combine(p, "ps2projeto.json"), "{\"plataforma\": \"PS2\", \"tipo\": \"3D\", \"nome\": \"A\", \"modelo\": \"modelo3d\", \"personagem\": \"Humano\"}");
        var painel = new Filme3dPanel(() => p);
        var w = new Window { Content = painel, Width = 900, Height = 900 };
        w.Show();
        painel.Recarregar();
        painel.Exemplo();
        T Ctl<T>(string nome) where T : Control => painel.GetLogicalDescendants().OfType<T>().First(x => x.Name == nome);
        Ctl<Slider>("Filme3dQuadro").Value = 60; // 60 quadros de 1001/30000 s = 2,002 s
        Ctl<NumericUpDown>("Filme3dFlashSegundos").Value = 0.5m;
        painel.PorFlash();
        Assert.Equal("2.00 s", Ctl<TextBlock>("Filme3dFlashLista").Text);
        Assert.NotNull(Ctl<Button>("Filme3dFlashAqui"));
        Assert.Equal(6, Filme3dLinhaDoTempo.Pistas.Length); // a pista do flash na linha do tempo
        Assert.Single(Ctl<Filme3dLinhaDoTempo>("Filme3dLinha").Flashes);
        // a exportação grava o filme3d.json com a pista
        Assert.True((await painel.Exportar(ModoExportacao.TempoReal))!.Ok);
        FlashFilme f = Assert.Single(Filme3dArquivo.Ler(p).Filmes[0].Flashes);
        Assert.Equal((2.002, 0.5), (Math.Round(f.T, 3), f.Segundos));
        painel.TirarFlash();
        Assert.Equal("nenhum", Ctl<TextBlock>("Filme3dFlashLista").Text);
        w.Close();
    }

    [Fact]
    public void OVideoEAPreviaTemOFlashPintado()
    {
        string p = Projeto();
        Filme3dDef f = Filme3dArquivo.Ler(p).Filmes[0];
        var problemas = new List<string>();
        Filme3dEstudio.Montado m = Filme3dEstudio.Montar(p, f, problemas)!;
        Assert.NotNull(m);
        int k = Enumerable.Range(0, m.Assado.Quadros.Count).First(i => m.Assado.TempoDoQuadro(i) >= 1.0);
        double Brilho(Filme3dDef d, int q) => Filme3dEstudio.Previa(m, d, q, 160, 90).Average(c => ((c >> 16) & 0xFF) + ((c >> 8) & 0xFF) + (c & 0xFF)) / 3.0;
        Filme3dDef sem = f.Clone();
        sem.Flashes.Clear();
        double antes = Brilho(sem, k), com = Brilho(f, k);
        Assert.True(com > 250, $"no começo do flash a imagem fica quase toda branca ({com:0})");
        Assert.True(antes < 200, $"sem o flash, a imagem normal ({antes:0})");
        // meio segundo depois o flash de 0,5 s já sumiu
        int depois = Enumerable.Range(0, m.Assado.Quadros.Count).First(i => m.Assado.TempoDoQuadro(i) >= 1.55);
        Assert.Equal(Brilho(sem, depois), Brilho(f, depois), 3);
    }
}
