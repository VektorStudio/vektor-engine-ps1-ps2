using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Scripting;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

public sealed class Ps2SistemasUniversaisTests : IDisposable
{
    private readonly string _dir;

    public Ps2SistemasUniversaisTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "ps2_univ_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static byte[] Secao(uint tipo, uint ver, byte[] corpo)
    {
        var b = new byte[12 + corpo.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(b, tipo);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), corpo.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), ver);
        corpo.CopyTo(b, 12);
        return b;
    }

    [Fact]
    public void RwDffNativePs2VifStreamDecodesGeometry()
    {
        // Monta NativeData (0x510) com DMA CNT + VIF UNPACK V3_32 (3 posicoes) + MSCAL
        var vif = new List<byte>();
        void W32(uint v)
        {
            vif.Add((byte)v); vif.Add((byte)(v >> 8)); vif.Add((byte)(v >> 16)); vif.Add((byte)(v >> 24));
        }
        void WF(float f) => vif.AddRange(BitConverter.GetBytes(f));
        W32(4); // platform = 4 (PS2)
        // Split 0: size (64 bytes = 1 DMAtag + 3 qwords) e flags=0
        W32(64); W32(0);
        // DMAtag ID=1 (cnt), qwc=3: lo = (1 << 28) | 3, hi = 0; VIF0=NOP, VIF1=UNPACK V3_32 (0x68, num=3)
        W32((1u << 28) | 3u); W32(0); W32(0); W32((0x68u << 24) | (3u << 16));
        // 3 vertices (9 floats = 36 bytes) + VIF MSCAL (0x14) + 2 NOPs (= 48 bytes = 3 qwords exact)
        WF(0f); WF(0f); WF(0f);
        WF(2f); WF(0f); WF(0f);
        WF(0f); WF(3f); WF(0f);
        W32(0x14u << 24); W32(0); W32(0);

        byte[] natData = Secao(0x01, 0x1803FFFF, [.. vif]);
        byte[] extNative = Secao(0x510, 0x1803FFFF, natData);
        // BinMesh PLG (0x50E): flags=0 (trilist), numSplits=1, totalIndices=3; split indexCount=3, matIndex=0
        var binBody = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(binBody.AsSpan(0), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(binBody.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(binBody.AsSpan(8), 3);
        BinaryPrimitives.WriteUInt32LittleEndian(binBody.AsSpan(12), 3);
        BinaryPrimitives.WriteUInt32LittleEndian(binBody.AsSpan(16), 0);
        byte[] ext = Secao(RwDff.TipoExtensao, 0x1803FFFF, [.. Secao(RwDff.TipoBinMesh, 0x1803FFFF, binBody), .. extNative]);

        // Geometry Struct (0x01) com FlagsNat=0x20 (Native), 0 tri-table tradicional, 3 verts, 1 morph
        var geoSt = new List<byte>();
        void G32(uint v) { geoSt.Add((byte)v); geoSt.Add((byte)(v >> 8)); geoSt.Add((byte)(v >> 16)); geoSt.Add((byte)(v >> 24)); }
        G32(0x01000020); // 1 UV/nat flag (bit 5 = 0x20 -> Native, bit 24 = 1 numUvSets)
        G32(1);          // numTris header (nativo pode vir preenchido)
        G32(3);          // numVerts
        G32(1);          // numMorphTargets
        geoSt.AddRange(new byte[16]); // bounding sphere + hasVert/hasNorm (0 -> native)

        // MaterialList: 1 material (sem textura)
        var matSt = new byte[28];
        matSt[4] = 200; matSt[5] = 150; matSt[6] = 100; matSt[7] = 255;
        byte[] mat = Secao(RwDff.TipoMaterial, 0x1803FFFF, [.. Secao(RwDff.TipoStruct, 0x1803FFFF, matSt), .. Secao(RwDff.TipoExtensao, 0x1803FFFF, [])]);
        var mlSt = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(mlSt, 1);
        BinaryPrimitives.WriteInt32LittleEndian(mlSt.AsSpan(4), -1);
        byte[] ml = Secao(RwDff.TipoListaMateriais, 0x1803FFFF, [.. Secao(RwDff.TipoStruct, 0x1803FFFF, mlSt), .. mat]);

        byte[] geo = Secao(RwDff.TipoGeometria, 0x1803FFFF, [.. Secao(RwDff.TipoStruct, 0x1803FFFF, [.. geoSt]), .. ml, .. ext]);
        byte[] geos = Secao(RwDff.TipoListaGeometrias, 0x1803FFFF, [.. Secao(RwDff.TipoStruct, 0x1803FFFF, [1, 0, 0, 0]), .. geo]);

        // 1 frame + 1 atomic + clump
        var frSt = new byte[60];
        BinaryPrimitives.WriteInt32LittleEndian(frSt, 1);
        Buffer.BlockCopy(BitConverter.GetBytes(1f), 0, frSt, 4, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(1f), 0, frSt, 20, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(1f), 0, frSt, 36, 4);
        BinaryPrimitives.WriteInt32LittleEndian(frSt.AsSpan(52), -1);
        byte[] frames = Secao(RwDff.TipoFrames, 0x1803FFFF, Secao(RwDff.TipoStruct, 0x1803FFFF, frSt));

        var atSt = new byte[16];
        BinaryPrimitives.WriteInt32LittleEndian(atSt.AsSpan(12), 5);
        byte[] atom = Secao(RwDff.TipoAtomic, 0x1803FFFF, Secao(RwDff.TipoStruct, 0x1803FFFF, atSt));
        byte[] clump = Secao(RwDff.TipoClump, 0x1803FFFF, [.. Secao(RwDff.TipoStruct, 0x1803FFFF, [1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]), .. frames, .. geos, .. atom]);

        List<RwGeometria> res = RwDff.Ler(clump);
        Assert.Single(res);
        Assert.True(res[0].Posicoes.Count >= 3);
        Assert.True(res[0].Triangulos.Count >= 1);
    }

    [Fact]
    public void Ps2SistemasUniversaisRoundTripAndLuaCodegen()
    {
        var doc = new Ps2SistemasDoc();
        doc.Ceu24h.Ativo = true;
        doc.Ceu24h.HoraInicial = 18.5;
        doc.Ceu24h.DuracaoDiaSegundos = 240;
        doc.Flipbook.Ativo = true;
        doc.Tentaculos.Add(new Ps2TentaculoDef { Nome = "morpha", X = 1, Y = 0, Z = 2, Modo = 4 });
        doc.FisicaMundo.Caixas.Add(new Ps2CaixaEmpurravelDef { X = 2, Z = 3, Sinal = 5 });
        doc.FisicaMundo.Plataformas.Add(new Ps2PlataformaMovelDef { Y1 = 6 });
        doc.FisicaMundo.Escadas.Add(new Ps2EscadaDef { YTopo = 5 });
        doc.FisicaMundo.Aguas.Add(new Ps2AguaNadoDef { SuperficieY = 1.5 });
        doc.Enigmas.Add(new Ps2EnigmaDef { Id = "cofre", Tipo = 0, Titulo = "COFRE", Dados = "739" });
        doc.Arsenal.Add(new Ps2ArmaDef { Nome = "ESPADA", Tipo = 0, Dano = 30 });
        doc.Loja.Add(new Ps2LojaItemDef { Nome = "ERBA", ItemId = 2, Preco = 50 });
        doc.Batalhas.Add(new Ps2BatalhaTurnoDef { Id = "chefe", Inimigo = "DRAGAO", Hp = 300, Ataque = 25 });
        doc.Dialogos.Add(new NoDialogo
        {
            Id = 10,
            Falante = "Guarda",
            SomId = "sons/fala_01",
            Linhas = ["Alto lá!"],
            Opcoes = [new OpcaoDialogo { Texto = "Passar" }],
        });

        var (jsonPath, luaPath) = Ps2SistemasUniversais.Salvar(_dir, doc);
        Assert.True(File.Exists(jsonPath));
        Assert.True(File.Exists(luaPath));

        Ps2SistemasDoc lido = Ps2SistemasUniversais.Carregar(_dir);
        Assert.True(lido.Ceu24h.Ativo);
        Assert.Equal(18.5, lido.Ceu24h.HoraInicial);
        Assert.Single(lido.Tentaculos);

        string lua = File.ReadAllText(luaPath, Encoding.UTF8);
        foreach (string fn in new[]
        {
            "ps2.hud_layout(",
            "ps2.ceu_ciclo(18.5, 240)",
            "ps2.particulas_flip(",
            "ps2.tentaculo(",
            "ps2.caixa_empurravel(",
            "ps2.plataforma_movel(",
            "ps2.escada(",
            "ps2.agua_nado(",
            "ps2.arma_registrar(",
            "ps2.loja_item(",
            "ps2.enigma_abrir(0,",
            "ps2.batalha_turno(\"DRAGAO\", 300, 25)",
            "ps2.voz(\"sons/fala_01\")",
            "ps2.dialogo(\"Guarda: Alto lá!\"",
        })
        {
            Assert.Contains(fn, lua, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Ps2RwSalaEmitsUvAnimAndMatFxAnd512KbBudget()
    {
        Assert.Equal(512 * 1024L, Ps2RwSala.VramSala);
        Assert.Equal(256, Ps2RwSala.LadoMax);
        var doc = new Ps2RwSalaDoc
        {
            Sala = "agua",
            Modelos =
            [
                new Ps2RwModeloSala
                {
                    Disco = "AGUA.DFF",
                    X = 1, Y = 0, Z = 2,
                    UvVelU = 0.5,
                    UvVelV = -0.25,
                    MatFxBrilho = 0.8,
                    MatFxR = 0.4,
                    MatFxG = 0.8,
                    MatFxB = 1.0,
                },
            ],
        };
        string lua = Ps2RwSala.GerarLua([doc]);
        Assert.Contains("ps2.rw_uv_anim(n, 0.5, -0.25)", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.rw_matfx(n, 0.8, 0.4, 0.8, 1)", lua, StringComparison.Ordinal);
    }

    [Fact]
    public void Ps2FundoCenaEmitsPassagensAsPs2Porta()
    {
        var doc = new Ps2FundoCenaDoc
        {
            Nome = "F01",
            Sala = "praca",
            Passagens =
            [
                new Ps2FundoPassagem
                {
                    Nome = "Portao Sul",
                    Tipo = "Estrada",
                    DestinoSala = "floresta",
                    X = 5.0,
                    Z = -8.0,
                    Raio = 1.5,
                    ChegadaX = 0.0,
                    ChegadaZ = 10.0,
                },
            ],
        };
        string lua = Ps2FundoCena.GerarLua([doc]);
        Assert.Contains("ps2.porta(3.5, 0, -9.5, 6.5, 2.5, -6.5, \"floresta\", 0, 0, 10)", lua, StringComparison.Ordinal);
    }

    [Fact]
    public void VozDspToPs2VagAndOrganicBlocksWork()
    {
        string wav = Path.Combine(_dir, "teste_voz.wav");
        var pcm = new short[2205]; // 0.1 s a 22050 Hz
        for (int i = 0; i < pcm.Length; i++) pcm[i] = (short)(8000 * Math.Sin(2 * Math.PI * 220 * i / 22050.0));
        File.WriteAllBytes(wav, SomEditavel.Wav(pcm, 22050));

        var vm = new Ps2SonsViewModel(_dir);
        bool ok = vm.AplicarVozDsp(wav, "fala_mascara", 1, -0.5, -20, 0.85, 0.1);
        Assert.True(ok);
        string vagPath = Path.Combine(_dir, Ps2Projeto.PastaSons, "fala_mascara.vag");
        Assert.True(File.Exists(vagPath));
        Assert.NotNull(Ps2Projeto.VagParaApcm(File.ReadAllBytes(vagPath)));

        SceneMesh humano = Ps2ModelagemViewModel.MontarMalhaOrganica(0, "heroi", true);
        SceneMesh criatura = Ps2ModelagemViewModel.MontarMalhaOrganica(1, "lobo", true);
        Assert.True(humano.Triangles.Count > 50);
        Assert.True(criatura.Triangles.Count > 50);
    }
}
