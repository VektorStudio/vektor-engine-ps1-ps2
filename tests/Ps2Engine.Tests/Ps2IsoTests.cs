using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O gravador de ISO9660 do PS2 (Ps2Iso): a imagem é relida aqui por um leitor mínimo (o volume, as path tables e os
/// diretórios), e o gate ps2 a confere de novo com um leitor em Python e dá boot por ela no Play!.
/// </summary>
public sealed class Ps2IsoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2iso_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2IsoTests()
    {
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    private static Dictionary<string, byte[]> Ler(byte[] d)
    {
        const int S = Ps2Iso.Setor;
        var r = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        void Pasta(int lba, int tam, string pre)
        {
            for (int o = lba * S; o < lba * S + tam;)
            {
                int n = d[o];
                if (n == 0)
                {
                    o = (o / S + 1) * S;
                    continue;
                }
                int ext = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(o + 2)), size = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(o + 10));
                Assert.Equal(ext, BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(o + 6)));
                string id = Encoding.ASCII.GetString(d, o + 33, d[o + 32]);
                if (id is not "\0" and not "\u0001")
                {
                    if ((d[o + 25] & 2) != 0) Pasta(ext, size, pre + id + "/");
                    else r[pre + id] = d.AsSpan(ext * S, size).ToArray();
                }
                o += n;
            }
        }
        int raiz = 16 * S + 156;
        Pasta(BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(raiz + 2)), BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(raiz + 10)), "");
        return r;
    }

    [Fact]
    public void WritesAVolumeWithBootFileFoldersAndFilesThatReadBack()
    {
        byte[] elf = Encoding.ASCII.GetBytes(new string('E', 5000));
        var grande = new byte[Ps2Iso.Setor * 3 + 17];
        new Random(5).NextBytes(grande);
        var arquivos = new Dictionary<string, byte[]>
        {
            ["ASSETS/GRANDE.BIN"] = grande,
            ["ASSETS/SONS/PORTA.ADP"] = [1, 2, 3],
            ["LEIAME.TXT"] = Encoding.ASCII.GetBytes("ola"),
            ["VAZIO.DAT"] = [],
        };
        // muitos arquivos numa pasta: o diretório passa de um setor (um registro nunca atravessa o setor)
        for (int i = 0; i < 80; i++) arquivos[$"MUITOS/ARQ{i:000}.BIN"] = [(byte)i];
        string iso = Path.Combine(_dir, "t.iso");
        int setores = Ps2Iso.Gravar(iso, elf, arquivos, "teste");
        byte[] d = File.ReadAllBytes(iso);
        Assert.Equal(setores * Ps2Iso.Setor, d.Length);
        Assert.All(d.AsSpan(0, 16 * Ps2Iso.Setor).ToArray(), b => Assert.Equal(0, b)); // área de sistema
        Assert.Equal("CD001", Encoding.ASCII.GetString(d, 16 * Ps2Iso.Setor + 1, 5));
        Assert.Equal("PLAYSTATION", Encoding.ASCII.GetString(d, 16 * Ps2Iso.Setor + 8, 11));
        Assert.Equal("TESTE", Encoding.ASCII.GetString(d, 16 * Ps2Iso.Setor + 40, 5));
        Assert.Equal(setores, BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(16 * Ps2Iso.Setor + 80)));
        Assert.Equal(255, d[17 * Ps2Iso.Setor]);
        Dictionary<string, byte[]> lido = Ler(d);
        Assert.Equal("BOOT2 = cdrom0:\\JOGO.ELF;1\r\nVER = 1.00\r\nVMODE = NTSC\r\n", Encoding.ASCII.GetString(lido["SYSTEM.CNF;1"]));
        Assert.Equal(elf, lido["JOGO.ELF;1"]);
        Assert.Equal(grande, lido["ASSETS/GRANDE.BIN;1"]);
        Assert.Equal([1, 2, 3], lido["ASSETS/SONS/PORTA.ADP;1"]);
        Assert.Empty(lido["VAZIO.DAT;1"]);
        Assert.Equal(80, lido.Keys.Count(k => k.StartsWith("MUITOS/", StringComparison.Ordinal)));
        Assert.Equal([79], lido["MUITOS/ARQ079.BIN;1"]);
        // a path table L tem a raiz e as 3 pastas de 1º nível (ASSETS, MUITOS) e de 2º (SONS), em ordem de nível
        int lbaL = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(16 * Ps2Iso.Setor + 140));
        int tamL = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(16 * Ps2Iso.Setor + 132));
        var nomes = new List<string>();
        for (int o = lbaL * Ps2Iso.Setor; o < lbaL * Ps2Iso.Setor + tamL;)
        {
            int n = d[o];
            nomes.Add(Encoding.ASCII.GetString(d, o + 8, n));
            o += 8 + n + (n % 2);
        }
        Assert.Equal(["\0", "ASSETS", "MUITOS", "SONS"], nomes);
    }

    [Fact]
    public void RejectsNamesOutsideIsoLevel1()
    {
        string iso = Path.Combine(_dir, "x.iso");
        Assert.Throws<ArgumentException>(() => Ps2Iso.Gravar(iso, [1], new Dictionary<string, byte[]> { ["nome comprido demais.bin"] = [1] }));
        Assert.Throws<ArgumentException>(() => Ps2Iso.Gravar(iso, [1], new Dictionary<string, byte[]> { ["A-B.BIN"] = [1] }));
        Assert.Throws<ArgumentException>(() => Ps2Iso.Gravar(iso, [1], new Dictionary<string, byte[]> { ["PASTACOMPRIDA/A.BIN"] = [1] }));
        Assert.Throws<ArgumentException>(() => Ps2Iso.Gravar(iso, [1], new Dictionary<string, byte[]> { ["JOGO.ELF"] = [1] })); // repetido
    }

    [Fact]
    public void ProjectDiscHasTheTestFileAndTheDiscoFolderAndMatchesTheGame()
    {
        string p = Ps2Projeto.Criar(new Ps2Ferramentas(Raiz.Repo()), _dir, "JogoDisco");
        Directory.CreateDirectory(Path.Combine(p, "disco", "sons"));
        File.WriteAllBytes(Path.Combine(p, "disco", "sons", "porta.adp"), [9, 8, 7]);
        string elf = Path.Combine(_dir, "jogo.elf");
        File.WriteAllBytes(elf, [0x7F, (byte)'E', (byte)'L', (byte)'F']);
        Ps2Disco disco = Ps2Iso.Gerar(p, elf);
        Dictionary<string, byte[]> lido = Ler(File.ReadAllBytes(disco.Iso));
        Assert.Equal([9, 8, 7], lido["SONS/PORTA.ADP;1"]);
        byte[] teste = lido["ASSETS/TESTE.BIN;1"];
        Assert.Equal(Ps2Iso.TamanhoTeste, teste.Length);
        Assert.All(Enumerable.Range(0, teste.Length).Where(i => i % 101 == 0), i => Assert.Equal(Ps2Iso.ByteTeste(i), teste[i]));
        Assert.Equal("JOGODISCO", Encoding.ASCII.GetString(File.ReadAllBytes(disco.Iso), 16 * Ps2Iso.Setor + 40, 9));
        // o jogo confere com o mesmo tamanho e a mesma fórmula
        string main = File.ReadAllText(Path.Combine(new Ps2Ferramentas(Raiz.Repo()).Modelos, "modelo3d", "src", "main.c"));
        Assert.Matches($@"#define DISCO_TESTE_TAMANHO {Ps2Iso.TamanhoTeste}\b", main);
        Assert.Contains("(unsigned char)((k * 31 + 7) ^ (k >> 8))", main, StringComparison.Ordinal);
        Assert.Contains("\"ASSETS/" + Ps2Iso.ArquivoTeste + "\"", main, StringComparison.Ordinal);
    }

    /// <summary>
    /// A marca da engine no disco (18/11): o mestre 16:9 do PS2 (o vídeo original inteiro, 1280x720); o PS1 fica no 4:3;
    /// o "semMarcaEngine" do projeto tira a marca. O Ponto Morto vai sem ela (o usuário desligou).
    /// </summary>
    [Fact]
    public void Ps2DiscUsesTheWideEngineVideoAndAProjectCanTurnItOff()
    {
        string raiz = Raiz.Repo();
        string pm = Path.Combine(raiz, "projects_ps2", "PontoMorto");
        string? marca16 = Ps1Engine.Core.Video.MarcaEngine.ArquivoPs2(pm);
        Assert.NotNull(marca16);
        Assert.EndsWith("rumble_dex_16x9.mp4", marca16, StringComparison.Ordinal);
        Assert.EndsWith("rumble_dex.mp4", Ps1Engine.Core.Video.MarcaEngine.Arquivo(pm), StringComparison.Ordinal); // o PS1 no 4:3
        Assert.Null(Ps2Projeto.MarcaDoDisco(pm)); // o Ponto Morto desligou
        Assert.Equal(marca16, Ps2Projeto.MarcaDoDisco(Path.Combine(raiz, "projects_ps2", "MeuJogoPS2")));
        // o "semMarcaEngine" lido e gravado de volta só quando ligado
        string p = Ps2Projeto.Criar(new Ps2Ferramentas(raiz), _dir, "SemMarca");
        Ps2ProjetoInfo info = Ps2Projeto.Info(p)!;
        Assert.False(info.SemMarcaEngine);
        info.SemMarcaEngine = true;
        Ps2Projeto.Salvar(p, info);
        Assert.Contains("\"semMarcaEngine\": true", File.ReadAllText(Path.Combine(p, Ps2ProjetoInfo.FileName)), StringComparison.Ordinal);
        Assert.True(Ps2Projeto.Info(p)!.SemMarcaEngine);
    }

    /// <summary>
    /// A ISO de entrega (17/11): o ELF de boot com o ID do jogo no formato dos discos (o OPL lê o ID do BOOT2 e mostrava
    /// "JOGO.ELF" no PS2 do usuário), começando com H (nunca o prefixo S ou P de um jogo da Sony), sem o TESTE.BIN, e a
    /// engine com o ENTREGA no Makefile e no main.c (os autotestes de fora).
    /// </summary>
    [Fact]
    public void DeliveryDiscBootsByTheGameIdAndLeavesTheTestsOut()
    {
        string p = Ps2Projeto.Criar(new Ps2Ferramentas(Raiz.Repo()), _dir, "Ponto Morto");
        string id = Ps2Iso.IdDoJogo(p);
        Assert.Matches(@"^HPON_\d{3}\.\d{2}$", id);
        Assert.Equal(id, Ps2Iso.IdDoJogo(p)); // sempre o mesmo
        Assert.True(Ps2Iso.IdValido(id));
        Assert.False(Ps2Iso.IdValido("JOGO.ELF"));
        string elf = Path.Combine(_dir, "jogo.elf");
        File.WriteAllBytes(elf, [0x7F, (byte)'E', (byte)'L', (byte)'F']);
        string iso = Path.Combine(_dir, "DVD", id + ".Ponto Morto.iso");
        Ps2Disco disco = Ps2Iso.Gerar(p, elf, true, iso);
        Dictionary<string, byte[]> lido = Ler(File.ReadAllBytes(disco.Iso));
        Assert.Equal($"BOOT2 = cdrom0:\\{id};1\r\nVER = 1.00\r\nVMODE = NTSC\r\n", Encoding.ASCII.GetString(lido["SYSTEM.CNF;1"]));
        Assert.Equal([0x7F, (byte)'E', (byte)'L', (byte)'F'], lido[id + ";1"]);
        Assert.False(lido.ContainsKey("ASSETS/TESTE.BIN;1"));
        Assert.False(lido.ContainsKey("JOGO.ELF;1"));
        string modelo = Path.Combine(new Ps2Ferramentas(Raiz.Repo()).Modelos, "modelo3d");
        Assert.Contains("-DPS2_ENTREGA", File.ReadAllText(Path.Combine(modelo, "Makefile")), StringComparison.Ordinal);
        string main = File.ReadAllText(Path.Combine(modelo, "src", "main.c"));
        Assert.True(Regex.Matches(main, @"#ifn?def PS2_ENTREGA").Count >= 14, "os autotestes do boot e do laço ficam fora da entrega");
    }

    /// <summary>
    /// GID3 (20/11/2026): o ID sorteado na primeira ISO fica gravado no ps2projeto.json, e as ISOs seguintes saem com o
    /// mesmo (o OPL guarda a capa, a configuração e o cartão virtual por ele); o campo apagado sorteia de novo.
    /// </summary>
    [Fact]
    public void DrawnIdIsSavedInTheProjectAndReusedByTheNextDiscs()
    {
        string p = Ps2Projeto.Criar(new Ps2Ferramentas(Raiz.Repo()), _dir, "Casa Velha");
        Assert.Null(Ps2Projeto.Info(p)!.Id);
        string id = Ps2Iso.IdDoJogo(p);
        Assert.Matches(@"^HCAS_\d{3}\.\d{2}$", id);
        Assert.Equal(id, Ps2Projeto.Info(p)!.Id);
        string elf = Path.Combine(_dir, "jogo.elf");
        File.WriteAllBytes(elf, [0x7F, (byte)'E', (byte)'L', (byte)'F']);
        for (int i = 0; i < 2; i++)
        {
            Dictionary<string, byte[]> lido = Ler(File.ReadAllBytes(Ps2Iso.Gerar(p, elf, true, Path.Combine(_dir, $"d{i}.iso")).Iso));
            Assert.StartsWith($"BOOT2 = cdrom0:\\{id};1\r\n", Encoding.ASCII.GetString(lido["SYSTEM.CNF;1"]), StringComparison.Ordinal);
            Assert.True(lido.ContainsKey(id + ";1"));
        }
        Ps2Iso.GravarId(p, null);
        Assert.Null(Ps2Projeto.Info(p)!.Id);
        Assert.Matches(@"^HCAS_\d{3}\.\d{2}$", Ps2Iso.IdDoJogo(p));
    }

    /// <summary>
    /// GID3: o ID escolhido pelo desenvolvedor vai para o BOOT2 e para o nome do ELF; a gravação mexe só no campo id
    /// (os outros campos do ps2projeto.json, até os desconhecidos, ficam); o formato errado é recusado.
    /// </summary>
    [Fact]
    public void ChosenIdGoesToTheDiscAndKeepsTheOtherProjectFields()
    {
        string p = Ps2Projeto.Criar(new Ps2Ferramentas(Raiz.Repo()), _dir, "Casa Velha");
        string arq = Path.Combine(p, Ps2ProjetoInfo.FileName);
        File.WriteAllText(arq, File.ReadAllText(arq).TrimEnd().TrimEnd('}').TrimEnd() + ",\n  \"campoDoFuturo\": 7\n}\n");
        var avisos = new List<string>();
        string? id = Ps2Iso.ConferirId(" habc_042.07 ", avisos, out string erro);
        Assert.Equal("HABC_042.07", id);
        Assert.Empty(avisos);
        Assert.Equal("", erro);
        Ps2Iso.GravarId(p, id);
        Assert.Contains("\"campoDoFuturo\": 7", File.ReadAllText(arq), StringComparison.Ordinal);
        Assert.Equal("Casa Velha", Ps2Projeto.Info(p)!.Nome);
        Assert.Equal("HABC_042.07", Ps2Iso.IdDoJogo(p));
        string elf = Path.Combine(_dir, "jogo.elf");
        File.WriteAllBytes(elf, [0x7F, (byte)'E', (byte)'L', (byte)'F']);
        Dictionary<string, byte[]> lido = Ler(File.ReadAllBytes(Ps2Iso.Gerar(p, elf, true, Path.Combine(_dir, "e.iso")).Iso));
        Assert.StartsWith("BOOT2 = cdrom0:\\HABC_042.07;1\r\n", Encoding.ASCII.GetString(lido["SYSTEM.CNF;1"]), StringComparison.Ordinal);
        Assert.True(lido.ContainsKey("HABC_042.07;1"));

        // o prefixo de disco da Sony passa com aviso; o formato errado é recusado
        Assert.Equal("SLUS_123.45", Ps2Iso.ConferirId("SLUS_123.45", avisos, out _));
        Assert.Single(avisos);
        foreach (string ruim in new[] { "", "HAB_123.45", "HABC-123.45", "HABC_12.345", "HABC_123.4", "HÁBC_123.45", "HABC_123.45X" })
        {
            Assert.Null(Ps2Iso.ConferirId(ruim, new List<string>(), out string e));
            Assert.NotEqual("", e);
        }

        // um ID gravado à mão fora do formato para a entrega com o erro, em vez de sortear outro calado
        Ps2Iso.GravarId(p, "XYZ");
        Assert.Throws<ArgumentException>(() => Ps2Iso.IdDoJogo(p));
    }

    [Fact]
    public void OfficialSerialListIsReadAndHasKnownDiscs()
    {
        // GID1: a lista tirada do GameIndex.yaml do PCSX2; o GTA III americano e o europeu e um japonês da Sony estão nela
        Assert.True(Ps2Iso.SeriaisOficiais.Count > 12000, $"{Ps2Iso.SeriaisOficiais.Count} seriais");
        Assert.All(Ps2Iso.SeriaisOficiais, s => Assert.True(Ps2Iso.IdValido(s), s));
        foreach (string s in new[] { "SLUS_200.62", "SLES_503.30", "SCPS_150.01", " slus_200.62 " })
            Assert.True(Ps2Iso.SerialOficial(s), s);
        Assert.False(Ps2Iso.SerialOficial("HABC_042.07"));
        Assert.DoesNotContain(Ps2Iso.SeriaisOficiais, s => s[0] == 'H'); // o H do sorteio fica fora da lista
        // GID2: o sorteio que cai num serial da lista sorteia de novo
        var numeros = new Queue<int>([20062, 20062, 4207]);
        var vistos = new List<string>();
        string id = Ps2Iso.SortearId("Sl", () => numeros.Dequeue(), s => { vistos.Add(s); return s == "HSLX_200.62"; });
        Assert.Equal(["HSLX_200.62", "HSLX_200.62", "HSLX_042.07"], vistos);
        Assert.Equal("HSLX_042.07", id);
        Assert.False(Ps2Iso.SerialOficial(Ps2Iso.SortearId("Casa")));
        var avisos = new List<string>();
        Assert.Equal("SLUS_200.62", Ps2Iso.ConferirId("slus_200.62", avisos, out _));
        Assert.Contains("disco oficial", Assert.Single(avisos), StringComparison.Ordinal);
        long bytes = new FileInfo(Path.Combine(Raiz.Repo(), "src", "Ps1Engine.Core", "Ps2", "Ps2SeriaisOficiais.txt")).Length;
        Assert.InRange(bytes, 100_000, 300_000);
    }
}
