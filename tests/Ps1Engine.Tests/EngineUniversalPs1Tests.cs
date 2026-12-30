using System.Numerics;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Cutscenes;
using Ps1Engine.Core.Gameplay;
using Ps1Engine.Core.Hud;
using Ps1Engine.Core.Jogo2d;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Scripting;
using Xunit;

namespace Ps1Engine.Tests;

public sealed class EngineUniversalPs1Tests
{
    [Fact]
    public void ArsenalDefSaveLoadECodigoCGeraTabelasCompletas()
    {
        string dir = Path.Combine(Path.GetTempPath(), "arsenal_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            ArsenalFile arq = ArsenalFile.Defaults();
            arq.RpgInitial.InitialGold = 777;
            arq.Weapons[0].Damage = 99;
            arq.Save(dir);

            ArsenalFile lido = ArsenalFile.LoadOrDefaults(dir);
            Assert.Equal(777, lido.RpgInitial.InitialGold);
            Assert.Equal(99, lido.Weapons[0].Damage);

            ArsenalBuildResult build = ArsenalCodegen.BuildIfPresent(dir);
            Assert.True(build.Ok, string.Join("; ", build.Problems));
            string c = File.ReadAllText(Path.Combine(dir, "src", "arsenal_data.c"));
            Assert.Contains("g_ArsenalWeapons", c);
            Assert.Contains("g_ArsenalItems", c);
            Assert.Contains("g_ArsenalRecipes", c);
            Assert.Contains("g_RpgInitialStats", c);
            Assert.Contains("g_RpgSpells", c);
            Assert.Contains("g_RpgShops", c);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }

    [Fact]
    public void ArvoreDialogoCompilaParaScriptValidoEPreservaCodigoManual()
    {
        string dir = Path.Combine(Path.GetTempPath(), "dlg_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string manual = "quando inicio\n  mensagem \"Manual intacto\"\n";
            string scriptPath = Path.Combine(dir, ScriptCompiler.FileName);
            File.WriteAllText(scriptPath, manual);

            DialogoArquivo arq = DialogoArquivo.Defaults();
            arq.Save(dir);
            ArvoreDialogo.SincronizarNoEventosPs1s(dir, arq);

            string ps1s = File.ReadAllText(scriptPath);
            Assert.Contains("Manual intacto", ps1s);
            Assert.Contains(ArvoreDialogo.MarkerStart, ps1s);
            Assert.Contains(ArvoreDialogo.MarkerEnd, ps1s);

            CompiledScript comp = ScriptCompiler.Compile(ps1s);
            Assert.True(comp.Ok, string.Join("; ", comp.Errors));
            Assert.Contains(comp.Handlers, h => h.Event == ScriptEvent.Sinal && h.Arg == 120);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }

    [Fact]
    public void ScriptCompilerCompilaNovosOpcodes41Ate47()
    {
        string src = """
        quando inicio
          dar_ouro 250
          dar_xp 120
          chefe 0 "GUARDIAO"
          coop2p 1
          abrir_inventario
          abrir_loja 0
          batalha_turno 1 12
        """;
        CompiledScript res = ScriptCompiler.Compile(src);
        Assert.True(res.Ok, string.Join("; ", res.Errors));
        Assert.Contains((byte)ScriptOp.DarOuro, res.Code);
        Assert.Contains((byte)ScriptOp.DarXp, res.Code);
        Assert.Contains((byte)ScriptOp.Chefe, res.Code);
        Assert.Contains((byte)ScriptOp.Coop2P, res.Code);
        Assert.Contains((byte)ScriptOp.AbrirInventario, res.Code);
        Assert.Contains((byte)ScriptOp.AbrirLoja, res.Code);
        Assert.Contains((byte)ScriptOp.BatalhaTurno, res.Code);
    }

    [Fact]
    public void GameHudGeraLayoutEMinimapaRetrocompativel()
    {
        var hud = new HudFile
        {
            Style = HudStyle.Orbe,
            MinimapEnabled = true,
            MinimapX = 240,
            MinimapY = 16,
            MinimapSize = 60,
            ShowRpgBar = true,
        };
        string c = GameHud.Generate(hud);
        Assert.Contains("HUD_STYLE_ORBE", c);
        Assert.Contains("const HudLayoutConfig g_HudLayout = { 20, 198, 296, 10, 1, 240, 16, 60, 1, 0 };", c);
    }

    [Fact]
    public void DublagemCutsceneProcessaVozGeraVagELipSyncECue()
    {
        string dir = Path.Combine(Path.GetTempPath(), "dub_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            int taxa = 22050;
            var pcm = new short[taxa];
            for (int i = 0; i < pcm.Length; i++)
                pcm[i] = (short)(Math.Sin(2 * Math.PI * 150 * i / taxa) * 16000);

            var cut = new CutsceneDef { Id = "ABERT", Duration = 2 };
            ResultadoDublagemCutscene r = DublagemCutscene.Processar(
                dir, pcm, taxa, "mascara_gas", "HUNK", "Missao iniciada!", 1.5f, cut);

            Assert.True(File.Exists(r.VagPath));
            Assert.True(File.Exists(r.WavPath));
            Assert.True(r.LipSyncTabela.Length >= 8);
            Assert.Single(cut.Sounds);
            Assert.Single(cut.Texts);
            Assert.Equal("HUNK", cut.Texts[0].Speaker);
            Assert.Equal(r.SoundId, cut.Sounds[0].Sound);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }

    [Fact]
    public void PublicadorFinalAuditaEExportaPacoteMeuJogoPs1()
    {
        string root = Directory.GetCurrentDirectory();
        while (!File.Exists(Path.Combine(root, "Ps1EngineStudio.sln")))
            root = Directory.GetParent(root)!.FullName;

        string proj = Path.Combine(root, "projects", "MeuJogoPS1");
        string outDir = Path.Combine(Path.GetTempPath(), "pub_ps1_" + Guid.NewGuid().ToString("N"));
        try
        {
            ResultadoAuditoriaFinal aud = PublicadorFinal.Auditar(proj);
            Assert.True(aud.ProntoParaPublicar, string.Join("; ", aud.Itens.Select(i => i.Mensagem)));

            ResultadoPacoteFinal pkg = PublicadorFinal.ExportarPacote(proj, outDir);
            Assert.True(File.Exists(pkg.RelatorioPath));
            Assert.NotNull(pkg.VcdGerado);
            Assert.True(File.Exists(pkg.VcdGerado!));
        }
        finally
        {
            try { Directory.Delete(outDir, true); } catch (IOException) { }
        }
    }

    [Fact]
    public void FisicaObjetoConfigRoundTripESrcFisicaMundoData()
    {
        string dir = Path.Combine(Path.GetTempPath(), "fis_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string scenePath = Path.Combine(dir, "sala1.ps1scene.json");
            var caixa = new SceneObject
            {
                Name = "CaixaPuzzle",
                Mesh = Primitives.Create("Cubo"),
                Kind = ObjectKind.Entity,
                Position = new Vector3(1f, 0f, -2f),
                Scale = new Vector3(1.5f, 1f, 1.5f),
                FisicaObj = FisicaObjetoConfig.PresetCaixa(),
            };
            caixa.FisicaObj.SinalPlaca = 9;
            var doc = new SceneDocument();
            doc.ReplaceAll([caixa]);
            SceneFile.Save(doc, scenePath);

            List<SceneObject> loaded = SceneFile.Load(scenePath);
            Assert.Single(loaded);
            Assert.NotNull(loaded[0].FisicaObj);
            Assert.Equal(FisicaObjTipo.Caixa, loaded[0].FisicaObj!.Tipo);
            Assert.Equal(9, loaded[0].FisicaObj!.SinalPlaca);

            var exports = new[]
            {
                FisicaMundoCodegen.FromSceneObject(1, loaded[0].Position, loaded[0].Scale, loaded[0].FisicaObj!),
                FisicaMundoCodegen.FromSceneObject(2, Vector3.Zero, Vector3.One, FisicaObjetoConfig.PresetAgua()),
            };
            FisicaMundoCodegen.WriteToProject(dir, exports);
            string cPath = Path.Combine(dir, "src", "fisica_mundo_data.c");
            Assert.True(File.Exists(cPath));
            string cText = File.ReadAllText(cPath);
            Assert.Contains("const RoomFisicaObj g_RoomFisicaObjs[]", cText);
            Assert.Contains("const uint32_t g_RoomFisicaCount = 2u;", cText);

            FisicaMundoCodegen.WriteToProject(dir, []);
            Assert.False(File.Exists(cPath));
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }

    [Fact]
    public void Motor2dFileFromMapa2dECodigoCGeraGradeELuta()
    {
        string dir = Path.Combine(Path.GetTempPath(), "m2d_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var mapa = new Mapa2d { Largura = 48, Altura = 15, Bloco = 16, Fundo = [60, 90, 140] };
            Camada2d chao = mapa.NovaCamada("chao", 100, colide: true);
            chao.Dados[14 * 48 + 2] = 1; // solido
            chao.Dados[10 * 48 + 5] = 2; // plataforma passavel
            mapa.Objetos.Add(new Objeto2d { Tipo = "item", X = 48, Y = 128 });
            mapa.Objetos.Add(new Objeto2d { Tipo = "saida", X = 160, Y = 192 });

            Motor2dFile m2d = Motor2dFile.FromMapa2d(mapa);
            Assert.Equal(1, m2d.Tiles[14][2]);
            Assert.Equal(2, m2d.Tiles[10][5]);
            Assert.Equal(4, m2d.Tiles[8][3]);
            Assert.Equal(5, m2d.Tiles[12][10]);

            m2d.Save(dir);
            Motor2dCodegenResult res = Motor2dCodegen.BuildIfPresent(dir);
            Assert.True(res.Ok);
            string cPath = Path.Combine(dir, "src", "motor2d_data.c");
            Assert.True(File.Exists(cPath));
            string c = File.ReadAllText(cPath);
            Assert.Contains("const Motor2DMapData g_Motor2DMap", c);
            Assert.Contains("const M2DFightMove g_Motor2DMoves[3]", c);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }

    [Fact]
    public void ScriptCompilerSuportaModo2D()
    {
        CompiledScript res = ScriptCompiler.Compile(
            "quando inicio\n" +
            "  modo_2d 1 5\n" +
            "  modo_2d 2\n");

        Assert.True(res.Ok, string.Join("; ", res.Errors));
        Assert.Equal((byte)ScriptOp.Modo2D, res.Code[0]);
        Assert.Equal(1, res.Code[1]);
        Assert.Equal(5, res.Code[2]);
        Assert.Equal((byte)ScriptOp.Modo2D, res.Code[3]);
        Assert.Equal(2, res.Code[4]);
        Assert.Equal(0, res.Code[5]);
    }
}
