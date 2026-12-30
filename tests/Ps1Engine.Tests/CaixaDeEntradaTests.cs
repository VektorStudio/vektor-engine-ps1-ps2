using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Video;
using Ps1Engine.Core.World;
using SkiaSharp;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>CT2 (28/11/2026): a caixa de entrada num projeto de exemplo do PS1, um arquivo de cada tipo.</summary>
public sealed class CaixaDeEntradaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "entrada_" + Guid.NewGuid().ToString("N"));

    public CaixaDeEntradaTests()
    {
        Directory.CreateDirectory(CaixaDeEntrada.Pasta(_dir));
        var mundo = new WorldFile();
        mundo.Rooms.Add(new WorldRoomDef { Id = 1, Name = "Hall", Scene = "scenes/sala_1.ps1scene.json" });
        mundo.Save(Path.Combine(_dir, WorldFile.FileName));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    /// <summary>Um WAV mono de 16 bits com um tom.</summary>
    internal static void Wav(string arq, int taxa, float segundos)
    {
        int n = (int)(taxa * segundos);
        using var w = new BinaryWriter(File.Create(arq));
        w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(taxa); w.Write(taxa * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(n * 2);
        for (int i = 0; i < n; i++) w.Write((short)(Math.Sin(i * 0.05) * 8000));
    }

    internal static void Png(string arq, int lado)
    {
        using var bmp = new SKBitmap(lado, lado);
        for (int y = 0; y < lado; y++)
            for (int x = 0; x < lado; x++) bmp.SetPixel(x, y, new SKColor((byte)(x * 4), (byte)(y * 4), 90));
        using var s = File.Create(arq);
        bmp.Encode(s, SKEncodedImageFormat.Png, 100);
    }

    internal static void Obj(string arq) =>
        File.WriteAllText(arq, "v 0 0 0\nv 1 0 0\nv 0 1 0\nv 0 0 1\nf 1 2 3\nf 1 3 4\nf 1 4 2\n");

    private string NaCaixa(string nome) => Path.Combine(CaixaDeEntrada.Pasta(_dir), nome);

    private static PedidoEntrada Pedido(string destino = "") => new() { Autor = "Fulano", Licenca = "CC0", Destino = destino };

    [Fact]
    public void ReconheceCadaTipo()
    {
        Obj(NaCaixa("caixa.obj"));
        Png(NaCaixa("tijolo.png"), 32);
        Wav(NaCaixa("porta.wav"), 22050, 1);
        Wav(NaCaixa("tema.wav"), 22050, 10);
        File.WriteAllBytes(NaCaixa("intro.mp4"), [0, 0, 0, 0]);
        File.WriteAllText(NaCaixa("leia.txt"), "?");
        var tipos = CaixaDeEntrada.Listar(_dir).ToDictionary(a => Path.GetFileName(a.Caminho), a => a.Tipo);
        Assert.Equal(TipoEntrada.Modelo, tipos["caixa.obj"]);
        Assert.Equal(TipoEntrada.Imagem, tipos["tijolo.png"]);
        Assert.Equal(TipoEntrada.Som, tipos["porta.wav"]);
        Assert.Equal(TipoEntrada.Musica, tipos["tema.wav"]); // passou de 8 s
        Assert.Equal(TipoEntrada.Video, tipos["intro.mp4"]);
        Assert.Equal(TipoEntrada.Desconhecido, tipos["leia.txt"]);
        Assert.Contains(CaixaDeEntrada.Destinos(_dir, TipoEntrada.Som), d => d.Valor == "som:TIRO");
        Assert.Contains(CaixaDeEntrada.Destinos(_dir, TipoEntrada.Musica), d => d.Valor == "sala:1");
    }

    [Fact]
    public void SemOAutorEALicencaNaoEntra()
    {
        Png(NaCaixa("tijolo.png"), 32);
        ResultadoEntrada r = CaixaDeEntrada.Importar(_dir, NaCaixa("tijolo.png"), new PedidoEntrada { Autor = "Fulano" });
        Assert.False(r.Ok);
        Assert.Contains("licença", r.Erro, StringComparison.Ordinal);
        Assert.True(File.Exists(NaCaixa("tijolo.png")));
    }

    [Fact]
    public void UmArquivoDeCadaTipoNoPs1()
    {
        Obj(NaCaixa("caixa.obj"));
        Png(NaCaixa("tijolo.png"), 256);
        Wav(NaCaixa("porta.wav"), 44100, 1);
        Wav(NaCaixa("tema.wav"), 22050, 10);
        File.WriteAllBytes(NaCaixa("intro.mp4"), [0, 0, 0, 0]);

        ResultadoEntrada m = CaixaDeEntrada.Importar(_dir, NaCaixa("caixa.obj"), Pedido());
        Assert.True(m.Ok, m.Erro);
        Assert.Equal("assets/models/caixa.tmd", m.Chave);
        Assert.True(File.Exists(Path.Combine(_dir, "assets", "models", "caixa.tmd")));

        ResultadoEntrada t = CaixaDeEntrada.Importar(_dir, NaCaixa("tijolo.png"), Pedido());
        Assert.True(t.Ok, t.Erro);
        Assert.True(File.Exists(Path.Combine(_dir, t.Chave)));
        Assert.Contains(t.Avisos, a => a.Contains("128 px", StringComparison.Ordinal)); // 256 px foi reduzido ao limite

        ResultadoEntrada s = CaixaDeEntrada.Importar(_dir, NaCaixa("porta.wav"), Pedido("som:TIRO"));
        Assert.True(s.Ok, s.Erro);
        Assert.Equal("ia:porta.wav", s.Chave);
        Assert.Equal("ia:porta.wav", SoundsFile.LoadOrDefaults(_dir).Slots["TIRO"].Sample);

        ResultadoEntrada mu = CaixaDeEntrada.Importar(_dir, NaCaixa("tema.wav"), Pedido("sala:1"));
        Assert.True(mu.Ok, mu.Erro);
        MusicFile musica = MusicFile.Load(_dir);
        Assert.Contains(musica.Tracks, x => x.Id == "TEMA" && x.Source == "audio/musicas/tema.wav");
        Assert.Equal("TEMA", musica.Rooms[1].Music);

        ResultadoEntrada v = CaixaDeEntrada.Importar(_dir, NaCaixa("intro.mp4"), Pedido());
        Assert.True(v.Ok, v.Erro);
        Assert.Contains(VideosFile.Load(_dir).Videos, x => x.Id == "INTRO" && x.Source == "videos/intro.mp4");

        // a caixa ficou vazia (os originais em entrada/importados), e tudo está no registro e no mapa do jogo
        Assert.Empty(CaixaDeEntrada.Listar(_dir));
        Assert.Equal(5, Directory.GetFiles(Path.Combine(CaixaDeEntrada.Pasta(_dir), "importados")).Length);
        var reg = ConteudoDoJogo.LerRegistro(_dir);
        Assert.Equal(("fora", "Fulano", "CC0", "som:TIRO"), (reg["ia:porta.wav"].Origem, reg["ia:porta.wav"].Autor, reg["ia:porta.wav"].Licenca, reg["ia:porta.wav"].Destino));
        string mapa = File.ReadAllText(Path.Combine(_dir, "MAPA_DO_JOGO.md"));
        Assert.Equal(1, mapa.Split("## A caixa de entrada (CT2)").Length - 1);
        Assert.Contains("- **caixa** (modelo): `assets/models/caixa.tmd`; a origem: fora, o autor: Fulano, a licença: CC0", mapa, StringComparison.Ordinal);
        // e a lista do conteúdo (CT1) mostra cada um como trazido de fora
        List<ItemConteudo> lista = ConteudoDoJogo.Listar(_dir);
        Assert.Equal(EstadoConteudo.TrazidoDeFora, lista.Single(i => i.Chave == "assets/models/caixa.tmd").Estado);
        Assert.Equal(EstadoConteudo.TrazidoDeFora, lista.Single(i => i.Chave == "ia:porta.wav").Estado);
        Assert.Equal(EstadoConteudo.TrazidoDeFora, lista.Single(i => i.Chave == "audio/musicas/tema.wav").Estado);
    }
}
