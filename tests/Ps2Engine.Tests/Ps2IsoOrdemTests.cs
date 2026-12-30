using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// FR5 (21/11/2026, a pesquisa do kit da Sony, itens 4 e 5): a ordem dos arquivos na ISO (o <c>ordemDisco</c> do
/// ps2projeto.json), o mapa <c>build/jogo_lba.txt</c> e o teto de um DVD de uma camada.
/// </summary>
public sealed class Ps2IsoOrdemTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2isoordem_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2IsoOrdemTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static Dictionary<string, byte[]> Arquivos() => new(StringComparer.Ordinal)
    {
        ["ASSETS/PACOTE.BIN"] = Enumerable.Range(0, 5000).Select(i => (byte)i).ToArray(),
        ["ASSETS/TESTE.BIN"] = Enumerable.Range(0, 3000).Select(i => (byte)(i * 7)).ToArray(),
        ["VIDEO/INTRO.M2V"] = Enumerable.Range(0, 9000).Select(i => (byte)(i * 3 + 1)).ToArray(),
        ["AVISOS.TXT"] = "ola"u8.ToArray(),
    };

    [Fact]
    public void OOrdemDiscoPoeOsCitadosNoComecoEOMapaApontaParaOsBytes()
    {
        string iso = Path.Combine(_dir, "a.iso");
        var mapa = new List<Ps2LbaArquivo>();
        Ps2Iso.Gravar(iso, new byte[100], Arquivos(), ordemDisco: ["VIDEO/*", "assets/teste.bin"], mapa: mapa);
        // o SYSTEM.CNF e o ELF primeiro; depois os citados, na ordem da lista; o resto na ordem de sempre
        Assert.Equal("JOGO.ELF|SYSTEM.CNF|VIDEO/INTRO.M2V|ASSETS/TESTE.BIN|AVISOS.TXT|ASSETS/PACOTE.BIN", string.Join('|', mapa.Select(m => m.Caminho)));
        // contíguos, um depois do outro, e o conteúdo de cada um no setor que o mapa diz
        for (int i = 1; i < mapa.Count; i++) Assert.Equal(mapa[i - 1].Lba + mapa[i - 1].Setores, mapa[i].Lba);
        byte[] b = File.ReadAllBytes(iso);
        Dictionary<string, byte[]> arq = Arquivos();
        foreach (Ps2LbaArquivo m in mapa.Where(m => arq.ContainsKey(m.Caminho)))
        {
            Assert.Equal(arq[m.Caminho].Length, m.Bytes);
            Assert.Equal(arq[m.Caminho], b.AsSpan(m.Lba * Ps2Iso.Setor, m.Bytes).ToArray());
        }
    }

    [Fact]
    public void SemOOrdemDiscoAIsoSaiComoAntes()
    {
        // sem a lista: pasta por pasta e em ordem alfabética (a raiz, ASSETS, VIDEO), como sempre
        var mapa = new List<Ps2LbaArquivo>();
        string a = Path.Combine(_dir, "sem.iso"), b = Path.Combine(_dir, "vazia.iso");
        Ps2Iso.Gravar(a, new byte[100], Arquivos(), mapa: mapa);
        Ps2Iso.Gravar(b, new byte[100], Arquivos(), ordemDisco: []);
        Assert.Equal("AVISOS.TXT|JOGO.ELF|SYSTEM.CNF|ASSETS/PACOTE.BIN|ASSETS/TESTE.BIN|VIDEO/INTRO.M2V", string.Join('|', mapa.Select(m => m.Caminho)));
        // a única diferença entre as duas é a hora gravada no volume e nos diretórios: os tamanhos e os LBAs iguais
        Assert.Equal(new FileInfo(a).Length, new FileInfo(b).Length);
    }

    [Fact]
    public void OPadraoCasaComAsteriscoESemDiferencaDeMaiuscula()
    {
        Assert.Equal(0, Ps2Iso.PosicaoNaOrdem("VIDEO/INTRO.M2V", ["video/*"]));
        Assert.Equal(1, Ps2Iso.PosicaoNaOrdem("ASSETS/PACOTE.BIN", ["VIDEO/*", "*.BIN"]));
        Assert.Equal(-1, Ps2Iso.PosicaoNaOrdem("AVISOS.TXT", ["VIDEO/*", "ASSETS/*"]));
        Assert.Equal(4_700_000_000L, Ps2Iso.Dvd5Bytes);
    }

    [Fact]
    public void OMapaLbaSaiNoArquivoComOTotal()
    {
        var mapa = new List<Ps2LbaArquivo>();
        int setores = Ps2Iso.Gravar(Path.Combine(_dir, "m.iso"), new byte[100], Arquivos(), mapa: mapa);
        string txt = Path.Combine(_dir, "build", "jogo_lba.txt");
        Ps2Iso.GravarMapaLba(txt, mapa, setores);
        string[] linhas = File.ReadAllLines(txt);
        Assert.Equal(mapa.Count + 2, linhas.Length);
        Assert.EndsWith("ASSETS/PACOTE.BIN", linhas[4], StringComparison.Ordinal);
        Assert.Contains($"{setores} setores", linhas[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void AEntregaProntaConfereOIdOBoot2EOTamanho()
    {
        // ES9: a ISO com o ELF de boot pelo ID passa; o mesmo disco com outro ID (o OPL não acharia) e sem o ELF dos Apps, não
        string iso = Path.Combine(_dir, "HABC_123.45.Jogo.iso"), elf = Path.Combine(_dir, "JOGO.ELF");
        int setores = Ps2Iso.Gravar(iso, new byte[100], Arquivos(), nomeElf: "HABC_123.45");
        File.WriteAllBytes(elf, new byte[100]);
        var apps = new Ps2PastaOpl(_dir, _dir, elf, 1, 100, []);
        var disco = new Ps2Disco(iso, setores, 4, []);
        Assert.Empty(Ps2Entrega.Conferir(new Ps2EntregaPronta(_dir, disco, apps, "HABC_123.45")));
        List<string> ruim = Ps2Entrega.Conferir(new Ps2EntregaPronta(_dir, disco, apps with { Elf = elf + ".nao" }, "HXYZ_999.99"));
        Assert.Contains(ruim, p => p.Contains("BOOT2", StringComparison.Ordinal));
        Assert.Contains(ruim, p => p.Contains("aba Apps", StringComparison.Ordinal));
        Assert.Contains(Ps2Entrega.Conferir(new Ps2EntregaPronta(_dir, disco with { Setores = setores + 1 }, apps, "HABC_123.45")),
                        p => p.Contains("setores", StringComparison.Ordinal));
    }
}
