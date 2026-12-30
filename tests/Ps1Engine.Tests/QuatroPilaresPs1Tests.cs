using System.Buffers.Binary;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.CdRom;
using Ps1Engine.Core.Filme3d;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Scripting;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

public sealed class QuatroPilaresPs1Tests
{
    private static short[] VozSintetica(int taxa = 22050, double seg = 0.6)
    {
        int n = (int)(taxa * seg);
        var pcm = new short[n];
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / taxa;
            double env = i < n / 8 || i > n * 7 / 8 ? 0.0 : 0.7;
            double sig = Math.Sin(2 * Math.PI * 130 * t) * 0.6 +
                         Math.Sin(2 * Math.PI * 520 * t) * 0.3 +
                         Math.Sin(2 * Math.PI * 1400 * t) * 0.15;
            pcm[i] = (short)Math.Clamp(sig * env * 22000, short.MinValue, short.MaxValue);
        }
        return pcm;
    }

    [Fact]
    public void EfeitosVozTodosOs18PresetsRodamEPreservamDuracaoWsola()
    {
        short[] baseVoz = VozSintetica();
        Assert.True(EfeitosVoz.Presets.Count >= 18);

        short[] limpo = EfeitosVoz.LimparVoz(baseVoz, 22050);
        Assert.InRange(limpo.Length, baseVoz.Length / 2, baseVoz.Length);

        foreach (PresetVoz preset in EfeitosVoz.Presets)
        {
            short[] res = EfeitosVoz.AplicarPreset(baseVoz, 22050, preset.Id);
            Assert.NotEmpty(res);
            Assert.Contains(res, s => s != 0);
        }

        // Feminina doce (+5 semitons WSOLA) mantem aproximadamente o mesmo tempo da fala sem acelerar como fita
        short[] fem = EfeitosVoz.AplicarPreset(limpo, 22050, "feminina_doce");
        double ratio = (double)fem.Length / limpo.Length;
        Assert.InRange(ratio, 0.85, 1.15);

        // CadeiaSom suporta voz_limpar e voz_preset em lote
        var cadeia = new CadeiaSom();
        cadeia.Passos.Add(new PassoSom("voz_limpar"));
        cadeia.Passos.Add(new PassoSom("voz_preset", Extra: "mascara_gas"));
        Assert.True(cadeia.SoSomInteiro);
        SomEditavel outSom = cadeia.AplicarEm(baseVoz, 22050);
        Assert.NotEmpty(outSom.Pcm);
    }

    [Fact]
    public void EnigmaTexturaEmiteOpCode40EGeraTijoloDeScript()
    {
        var world = new WorldFile();
        var sala = new WorldRoomDef { Id = 1, Name = "Galeria" };
        sala.Interactions.Add(new WorldInteractionDef
        {
            Kind = InteractionKind.Enigma,
            EnigmaTipo = 4, // deslizante 3x3
            EnigmaTitulo = "QUADRO DO PORAO",
            EnigmaDados = "123450786",
            EnigmaDica = "MONTE A PINTURA",
            EnigmaTextura = "quadro_porao",
            Lines = ["QUADRO DO PORAO"],
        });
        world.Rooms.Add(sala);

        string script = AcoesObjeto.GerarScript(world);
        Assert.Contains("enigma_tex \"\\ASSETS\\TEXTURES\\QUADRO_P.TIM;1\"", script);
        Assert.Contains("enigma deslizante", script);

        CompiledScript compiled = ScriptCompiler.Compile(script);
        Assert.True(compiled.Ok, string.Join("\n", compiled.Errors));
        Assert.Contains((byte)ScriptOp.EnigmaTex, compiled.Code);
        Assert.Contains((byte)ScriptOp.Enigma, compiled.Code);
    }

    [Fact]
    public void PopstarterVcdCriaCabecalho1MbETocBcdValida()
    {
        string dir = Path.Combine(Path.GetTempPath(), "vcd_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            const int setores = 32;
            var bin = new byte[setores * PopstarterVcd.SectorRawBytes];
            for (int s = 0; s < setores; s++) bin[s * PopstarterVcd.SectorRawBytes] = (byte)(s + 1);
            string binPath = Path.Combine(dir, "game.bin");
            string cuePath = Path.Combine(dir, "game.cue");
            string vcdPath = Path.Combine(dir, "MEUJOGO.VCD");
            File.WriteAllBytes(binPath, bin);
            File.WriteAllText(cuePath, """
                FILE "game.bin" BINARY
                  TRACK 01 MODE2/2352
                    INDEX 01 00:00:00
                  TRACK 02 AUDIO
                    INDEX 01 00:00:16
                """);

            ResultadoVcd res = PopstarterVcd.ConverterCueParaVcd(cuePath, vcdPath);
            byte[] vcd = File.ReadAllBytes(vcdPath);

            Assert.Equal(PopstarterVcd.HeaderBytes + bin.Length, vcd.Length);
            Assert.Equal(setores, (int)res.TotalSetores);
            Assert.Equal(2, res.TotalFaixas);
            Assert.Equal((byte)'k', vcd[0x400]);
            Assert.Equal((byte)'H', vcd[0x401]);
            Assert.Equal((byte)'n', vcd[0x402]);
            Assert.Equal((uint)setores, BinaryPrimitives.ReadUInt32LittleEndian(vcd.AsSpan(0x408)));
            Assert.Equal((uint)setores, BinaryPrimitives.ReadUInt32LittleEndian(vcd.AsSpan(0x40C)));

            // TOC: A0 (slot 0), A1 (slot 1), A2 (slot 2), Track 1 (slot 3), Track 2 audio (slot 4)
            Assert.Equal(0x41, vcd[0]);
            Assert.Equal(0xA0, vcd[2]);
            Assert.Equal(0xA1, vcd[12]);
            Assert.Equal(0x02, vcd[17]); // 2 faixas
            Assert.Equal(0xA2, vcd[22]);
            Assert.Equal(0x01, vcd[32]); // faixa 1
            Assert.Equal(0x01, vcd[40]); // ctrl AUDIO = 0x01
            Assert.Equal(0x02, vcd[42]); // faixa 2

            // Payload exato a partir de 0x100000
            for (int s = 0; s < setores; s++)
                Assert.Equal((byte)(s + 1), vcd[PopstarterVcd.HeaderBytes + s * PopstarterVcd.SectorRawBytes]);

            Assert.True(File.Exists(res.GuiaPs2));
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }

    [Fact]
    public void Filme3dParaBvhConverteTomadaSinteticaParaEsqueletoDoStudio()
    {
        string dir = Path.Combine(Path.GetTempPath(), "f3d_bvh_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string arqPsmov = Path.Combine(dir, "andar.psmov3d");
            Filme3dExemplo.Gravar(arqPsmov, segundos: 1.0);
            string bvh = Filme3dParaBvh.ConverterArquivo(arqPsmov);

            Assert.Contains("HIERARCHY", bvh);
            Assert.Contains("ROOT Hips", bvh);
            Assert.Contains("MOTION", bvh);

            string arqBvh = Path.Combine(dir, "andar.bvh");
            File.WriteAllText(arqBvh, bvh);
            EsqueletoAnim esq = Retarget.Ler(arqBvh);
            Assert.Single(esq.Clipes);
            Assert.True(esq.Clipes[0].R.Length >= 5);

            // Deve retargetar direto para o boneco de 11 pecas do PS1 sem erros
            List<SceneObject> objs = CharacterPresets.Create("Humano", System.Numerics.Vector3.Zero);
            SceneObject root = objs.First(o => o.Clips != null);
            var probs = new List<string>();
            AnimationClip? clip = CapturaPs1.Clipe(esq, 0, objs, root, "celular_andar", probs);
            Assert.NotNull(clip);
            Assert.Empty(probs);
            Assert.True(clip!.FrameCount >= 5);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }
}
