using System.Text;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.CdRom;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Multi-CD (DT-119): o plano dos discos (rooms.json), o DISCO.ID que o discos.c do jogo lê, a tabela gerada no
/// world_rooms_data.c e a gravação de verdade de um disco por vez pelo tools/cdrom_master.py (o mesmo do make iso).
/// A troca no emulador é do gate emulator (DISCTEST).
/// </summary>
public class MultiDiscoTests
{
    private static WorldFile Mundo(params byte[] discos) => new()
    {
        Title = "Jogo de Teste",
        Rooms = [.. discos.Select((d, i) => new WorldRoomDef { Id = (uint)(i + 1), Name = $"Sala {i + 1}", Disco = d })],
    };

    [Fact]
    public void ODiscoIdTemOFormatoQueOJogoLe()
    {
        string id = Ps1MultiDisco.IdDoJogo("Jogo de Teste");
        Assert.Matches("^[0-9A-F]{8}$", id);
        Assert.Equal(id, Ps1MultiDisco.IdDoJogo("Jogo de Teste"));
        Assert.NotEqual(id, Ps1MultiDisco.IdDoJogo("Outro Jogo"));
        byte[] arq = Ps1MultiDisco.ConteudoDoId(id, 2, 3);
        // o discos.c confere "PS1DISCO\n", 8 letras do id, '\n' na posição 17 e o número depois
        Assert.Equal($"PS1DISCO\n{id}\n2\n3\n", Encoding.ASCII.GetString(arq));
        Assert.Equal((byte)'\n', arq[17]);
        Assert.Equal((id, 2, 3), Ps1MultiDisco.LerId(arq));
        Assert.Null(Ps1MultiDisco.LerId(Encoding.ASCII.GetBytes("OUTRACOISA\n")));
    }

    [Fact]
    public void ODiscoDaSalaVaiDe1A4SemPular()
    {
        Assert.Empty(Ps1MultiDisco.Validar(Mundo(0, 0, 2)));
        Assert.Equal(2, Ps1MultiDisco.TotalDe(Mundo(0, 1, 2)));
        Assert.Equal(1, Ps1MultiDisco.TotalDe(Mundo(0, 0)));
        Assert.Contains(Ps1MultiDisco.Validar(Mundo(0, 3)), p => p.Contains("disco 2 não tem nenhuma sala", StringComparison.Ordinal));
        Assert.Contains(Ps1MultiDisco.Validar(Mundo(0, 5)), p => p.Contains("de 1 a 4", StringComparison.Ordinal));
    }

    [Fact]
    public void ODiscoUmNaoEntraNoRoomsJson()
    {
        string tmp = Directory.CreateTempSubdirectory("ps1disco_").FullName;
        try
        {
            string p = Path.Combine(tmp, WorldFile.FileName);
            Mundo(0, 2).Save(p);
            string json = File.ReadAllText(p);
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(json, "\"disco\""));
            WorldFile w = WorldFile.Load(p);
            Assert.Equal([1, 2], w.Rooms.Select(Ps1MultiDisco.DiscoDa));
        }
        finally
        {
            Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public void ArquivoDeUmaSalaSoVaiNoDiscoDela()
    {
        var plano = new PlanoDeDiscos("12345678", 2,
        [
            new(1, "A", 1, ["ASSETS/MODELS/SALA1.TMD", "ASSETS/TEXTURES/PAREDE.TIM"]),
            new(2, "B", 2, ["ASSETS/MODELS/SALA2.TMD", "ASSETS/TEXTURES/PAREDE.TIM"]),
        ]);
        Assert.Equal(["ASSETS/MODELS/SALA2.TMD"], Ps1MultiDisco.ForaDoDisco(plano, 1));
        Assert.Equal(["ASSETS/MODELS/SALA1.TMD"], Ps1MultiDisco.ForaDoDisco(plano, 2));
        Assert.Equal("ASSETS/MODELS/X.TMD", Ps1MultiDisco.DoCaminhoDoCd("\\ASSETS\\MODELS\\X.TMD;1"));
    }

    [Fact]
    public void OsArquivosDaSalaIncluemCelulasEntidadesELods()
    {
        var r = new RoomGraphRoom(1, "S", "", "", 0, 0, 0, 1, 1, 1, 1, 0, 0, 0)
        {
            TmdCdPath = "\\ASSETS\\MODELS\\SALA1.TMD;1",
            Cells = [new RoomCellExport("\\ASSETS\\MODELS\\R01C000.TMD;1", [0, 0, 0], 1, 0, 0, 0, 0, 0)],
            Entities = [new RoomEntityExport("\\ASSETS\\MODELS\\BAU.TMD;1", new GteMatrix([4096, 0, 0, 0, 4096, 0, 0, 0, 4096], [0, 0, 0])) { LodCdPaths = ["\\ASSETS\\MODELS\\BAU1.TMD;1", null] }],
            Textures = ["\\ASSETS\\TEXTURES\\PAREDE.TIM;1"],
        };
        Assert.Equal(["ASSETS/MODELS/SALA1.TMD", "ASSETS/MODELS/R01C000.TMD", "ASSETS/MODELS/BAU.TMD", "ASSETS/MODELS/BAU1.TMD", "ASSETS/TEXTURES/PAREDE.TIM"],
            Ps1MultiDisco.ArquivosDa(r));
    }

    [Fact]
    public void OCGeradoTemODiscoDeCadaSalaEAIdentidade()
    {
        RoomGraphRoom[] rooms =
        [
            new(1, "A", "A.TMD", "", -512, -512, -512, 512, 512, 512, 1, 0, 0, 0),
            new(2, "B", "B.TMD", "", -512, -512, -512, 512, 512, 512, 1, 0, 0, 0) { Disc = 2 },
        ];
        string c = WorldRoomsCodegen.GenerateDataSource("Jogo de Teste", rooms, []);
        Assert.Contains("const uint8_t g_WorldRoomDisc[2] = { 1, 2 };", c, StringComparison.Ordinal);
        Assert.Contains("const uint8_t g_WorldDiscCount = 2;", c, StringComparison.Ordinal);
        Assert.Contains($"const char g_WorldDiscGameId[9] = \"{Ps1MultiDisco.IdDoJogo("Jogo de Teste")}\";", c, StringComparison.Ordinal);
    }

    [Fact]
    public void OJogoDeExemploDeclaraOsDadosQueODiscosCUsa()
    {
        // o discos.c lê estas tabelas do world_rooms_data.c gerado (o do repositório tem de estar em dia)
        string data = File.ReadAllText(Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "projects", "MeuJogoPS1", "src", "world_rooms_data.c"));
        Assert.Contains("g_WorldRoomDisc[", data, StringComparison.Ordinal);
        Assert.Contains("g_WorldDiscCount", data, StringComparison.Ordinal);
        Assert.Contains("g_WorldDiscGameId", data, StringComparison.Ordinal);
        string mk = File.ReadAllText(Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "projects", "MeuJogoPS1", "Makefile"));
        Assert.Contains(" discos ", mk, StringComparison.Ordinal); /* P07: na lista ENGINE_C (engines/ps1/src/discos.c) */
    }

    [Fact]
    public void GravaUmDiscoPorVezSoComOsArquivosDasSalasDele()
    {
        Ps1ToolchainReport tc = new ToolchainManager().CheckPs1();
        Assert.True(tc.Python.Ok, "o Python do build não foi achado: " + tc.Python.Problem);
        string root = WorldRoomsCodegenTests.RepoRoot();
        string tmp = Directory.CreateTempSubdirectory("ps1discos_").FullName;
        try
        {
            string proj = Path.Combine(tmp, "projects", "Jogo");
            Directory.CreateDirectory(Path.Combine(tmp, "tools"));
            File.Copy(Path.Combine(root, "tools", "cdrom_master.py"), Path.Combine(tmp, "tools", "cdrom_master.py"));
            string cd = Path.Combine(proj, "cd");
            Directory.CreateDirectory(Path.Combine(cd, "ASSETS", "MODELS"));
            byte[] exe = new byte[4096];
            "PS-X EXE"u8.CopyTo(exe); // o cdrom_master confere o cabeçalho do executável do BOOT
            File.WriteAllBytes(Path.Combine(cd, "MAIN.EXE"), exe);
            File.WriteAllText(Path.Combine(cd, "SYSTEM.CNF"), "BOOT = cdrom:\\MAIN.EXE;1\r\nTCB = 4\r\nEVENT = 16\r\nSTACK = 801FFFF0\r\n");
            File.WriteAllBytes(Path.Combine(cd, "ASSETS", "MODELS", "SALAUM.TMD"), new byte[3000]);
            File.WriteAllBytes(Path.Combine(cd, "ASSETS", "MODELS", "SALADOIS.TMD"), new byte[3000]);
            File.WriteAllBytes(Path.Combine(cd, "ASSETS", "MODELS", "COMUM.TMD"), new byte[100]);
            Ps1MultiDisco.GravarManifesto(proj, new PlanoDeDiscos("CAFE0123", 2,
            [
                new(1, "Um", 1, ["ASSETS/MODELS/SALAUM.TMD", "ASSETS/MODELS/COMUM.TMD"]),
                new(2, "Dois", 2, ["ASSETS/MODELS/SALADOIS.TMD", "ASSETS/MODELS/COMUM.TMD"]),
            ]));

            MultiDiscoResult r = Ps1MultiDisco.Masterizar(proj, tc.Python.Path!);
            Assert.True(r.Ok, string.Join("; ", r.Erros));
            Assert.Equal(2, r.Discos.Count);
            Assert.Equal("game_disco1.cue\ngame_disco2.cue\n", File.ReadAllText(r.M3uPath));
            for (int d = 1; d <= 2; d++)
            {
                DiscoGravado g = r.Discos[d - 1];
                Assert.Null(Ps1ProjectBuilder.ValidateDisc(g.BinPath, g.CuePath));
                Assert.Equal(1, g.ArquivosDeFora);
                string img = Encoding.Latin1.GetString(File.ReadAllBytes(g.BinPath));
                Assert.Contains("DISCO.ID;1", img, StringComparison.Ordinal);
                Assert.Contains($"PS1DISCO\nCAFE0123\n{d}\n2\n", img, StringComparison.Ordinal);
                Assert.Contains("COMUM.TMD;1", img, StringComparison.Ordinal);
                Assert.Contains("MAIN.EXE;1", img, StringComparison.Ordinal);
                Assert.Equal(d == 1, img.Contains("SALAUM.TMD;1", StringComparison.Ordinal));
                Assert.Equal(d == 2, img.Contains("SALADOIS.TMD;1", StringComparison.Ordinal));
            }
        }
        finally
        {
            Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public void ComUmDiscoSoNaoGravaNada()
    {
        string tmp = Directory.CreateTempSubdirectory("ps1discos_").FullName;
        try
        {
            Ps1MultiDisco.GravarManifesto(tmp, new PlanoDeDiscos("CAFE0123", 1, [new(1, "Um", 1, [])]));
            MultiDiscoResult r = Ps1MultiDisco.Masterizar(tmp, "python-que-nao-roda");
            Assert.True(r.Ok);
            Assert.Empty(r.Discos);
            Assert.False(Directory.Exists(Path.Combine(tmp, "output")));
        }
        finally
        {
            Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public void OPlanoNaTelaListaAsSalasDeCadaDisco()
    {
        List<string> t = Studio.MainWindow.TextoDoPlano(Mundo(0, 2, 0));
        Assert.Equal("💿 Multi-CD: 2 discos.", t[0]);
        Assert.Equal("   disco 1: 1 Sala 1, 3 Sala 3", t[1]);
        Assert.Equal("   disco 2: 2 Sala 2", t[2]);
        Assert.Contains("disco 1", Studio.MainWindow.TextoDoPlano(Mundo(0, 0))[0], StringComparison.Ordinal);
    }
}
