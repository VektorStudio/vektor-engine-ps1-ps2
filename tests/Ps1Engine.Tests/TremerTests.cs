using Ps1Engine.Core.Cutscenes;
using Ps1Engine.Core.Scripting;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O tremor da câmera pedido pelo roteiro (DT-192): o comando "tremer N" da linguagem de eventos e a trilha "Tremor" das
/// cenas (o modelo, o editor, o C gerado e os arquivos antigos). O tremor no console é o TREMERTEST do emulador.
/// </summary>
public class TremerTests
{
    [Fact]
    public void TremerCompilaParaOpcode16ComOTraumaEmQ12()
    {
        CompiledScript s = ScriptCompiler.Compile("quando sinal 5\n  tremer 50\n");
        Assert.True(s.Ok, string.Join("; ", s.Errors));
        // 16 = Tremer, 2048 = 50 % de 4096 (little-endian), 0 = fim do "quando"
        Assert.Equal(new byte[] { 16, 0x00, 0x08, 0 }, s.Code);
        Assert.Equal(16, (int)ScriptOp.Tremer);
        Assert.Equal(new byte[] { 16, 0x00, 0x10, 0 }, ScriptCompiler.Compile("quando inicio\n  tremer 100\n").Code); // 4096
        Assert.Equal(new byte[] { 16, 40, 0, 0 }, ScriptCompiler.Compile("quando inicio\n  tremer 1\n").Code);          // 1 × 4096 / 100 = 40
        Assert.Contains("tremer N", ScriptCompiler.CommandNames);
        // o mesmo bytecode vai no arquivo da atualização ao vivo (EVENTOS.BIN)
        byte[] blob = ScriptCompiler.Blob(s);
        Assert.Equal(new byte[] { 16, 0x00, 0x08, 0 }, blob.AsSpan(16 + 8, 4).ToArray());
        Assert.Contains("16, 0, 8, 0,", ScriptCompiler.Codegen(s), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tremer 0")]
    [InlineData("tremer 101")]
    [InlineData("tremer muito")]
    [InlineData("tremer")]
    [InlineData("tremer 50 50")]
    public void TremerForaDe1a100DaErroComALinha(string cmd)
    {
        CompiledScript s = ScriptCompiler.Compile("quando inicio\n  " + cmd + "\n");
        Assert.False(s.Ok);
        Assert.Contains(s.Errors, e => e.StartsWith("linha 2:", StringComparison.Ordinal) && e.Contains("tremer", StringComparison.Ordinal));
    }

    [Fact]
    public void ONoTremerDoEditorDeNosViraOComando()
    {
        TipoNo t = CatalogoNos.Tipos(AlvoGrafo.Ps1Eventos).Single(x => x.Id == "tremer");
        var g = new GrafoScript { Alvo = AlvoGrafo.Ps1Eventos };
        NoGrafo quando = g.Adicionar("quando_inicio", 0, 0);
        NoGrafo tremer = g.Adicionar(t.Id, 0, 0);
        tremer.Valores["forca"] = "75";
        Assert.True(g.Ligar(quando.Id, GrafoScript.Seguinte, tremer.Id));
        TextoGerado r = g.Gerar();
        Assert.True(r.Ok, string.Join("; ", r.Erros));
        string texto = r.Texto;
        Assert.Contains("tremer 75", texto, StringComparison.Ordinal);
        CompiledScript s = ScriptCompiler.Compile(texto);
        Assert.True(s.Ok, string.Join("; ", s.Errors));
        Assert.Equal(new byte[] { 16, 3072 & 0xFF, 3072 >> 8, 0 }, s.Code);
    }

    private static CutsceneDef Cena() => new()
    {
        Id = "TREME", Name = "Trovão", Room = 1, Trigger = CutsceneTrigger.Area, Duration = 4,
        Camera = [new CameraKey { Time = 0, Position = [0, -1.5f, -3] }],
        Shakes = [new ShakeCue { Time = 2.5f, Amount = 1 }, new ShakeCue { Time = 1.5f, Amount = 0.5f }],
    };

    private static readonly WorldFile World1 = new() { Rooms = [new WorldRoomDef { Id = 1 }] };

    [Fact]
    public void ATrilhaTremorValidaOrdenaEClona()
    {
        CutsceneDef c = Cena();
        Assert.Empty(c.Validate(World1));
        c.Sort();
        Assert.Equal([1.5f, 2.5f], c.Shakes.Select(k => k.Time));
        CutsceneDef copia = c.Clone();
        copia.Shakes[0].Amount = 0.2f;
        Assert.Equal(0.5f, c.Shakes[0].Amount); // a cópia é funda
        CutsceneDef Ruim(Action<CutsceneDef> f)
        {
            CutsceneDef r = Cena();
            f(r);
            return r;
        }
        Assert.Contains(Ruim(r => r.Shakes[0].Time = 9).Validate(World1), p => p.Contains("fora da duração", StringComparison.Ordinal));
        Assert.Contains(Ruim(r => r.Shakes[0].Amount = 0).Validate(World1), p => p.Contains("tremor", StringComparison.Ordinal));
        Assert.Contains(Ruim(r => r.Shakes[0].Amount = 1.5f).Validate(World1), p => p.Contains("tremor", StringComparison.Ordinal));
        Assert.Contains(Ruim(r => r.Shakes = [.. Enumerable.Range(0, CutsceneDef.MaxShakes + 1).Select(i => new ShakeCue { Time = i * 0.1f })]).Validate(World1),
            p => p.Contains("tremores", StringComparison.Ordinal));
    }

    [Fact]
    public void UmCutscenesJsonAntigoSemATrilhaAbre()
    {
        const string antigo = """
        { "version": 1, "cutscenes": [ { "id": "VELHA", "room": 1, "duration": 2,
          "camera": [ { "time": 0, "position": [0, -1.5, -3], "yaw": 0, "pitch": 0, "ease": "Linear" } ],
          "sounds": [ { "time": 1, "sound": "PORTA" } ] } ] }
        """;
        CutscenesFile f = CutscenesFile.FromJson(antigo);
        CutsceneDef c = Assert.Single(f.Cutscenes);
        Assert.NotNull(c.Shakes);
        Assert.Empty(c.Shakes);
        Assert.Empty(c.Validate(World1));
        // o C sai com a trilha vazia (0 chaves, NULL) no fim do struct
        Assert.Contains("0, 0, NULL },", CutsceneCodegen.Source(f), StringComparison.Ordinal);
        // e um "shakes": null também abre
        CutscenesFile nulo = CutscenesFile.FromJson(antigo.Replace("\"duration\": 2,", "\"duration\": 2, \"shakes\": null,", StringComparison.Ordinal));
        CutsceneDef cn = nulo.Cutscenes[0];
        cn.Sort();
        Assert.Empty(cn.Shakes);
        Assert.Empty(cn.Validate(World1));
        // ida e volta pelo JSON com a trilha
        CutscenesFile volta = CutscenesFile.FromJson(new CutscenesFile { Cutscenes = [Cena()] }.ToJson());
        Assert.Equal(2, volta.Cutscenes[0].Shakes.Count);
        Assert.Equal(1f, volta.Cutscenes[0].Shakes[0].Amount);
    }

    [Fact]
    public void OCodegenEscreveOArrayCutShakeEOsCamposNoFim()
    {
        string src = CutsceneCodegen.Source(new CutscenesFile { Cutscenes = [Cena()] });
        Assert.Contains("static const CutShake s_c0_shk[2] = {\n    { 1500, 2048, 0 },\n    { 2500, 4096, 0 },\n};", src, StringComparison.Ordinal);
        Assert.Contains("NULL, 2, 0, s_c0_shk, 0, 0, NULL },", src, StringComparison.Ordinal); // e sem a trilha Música (DT-333)
        Assert.Equal(1, CutsceneCodegen.ShakeQ12(0.0001f));
        Assert.Equal(4096, CutsceneCodegen.ShakeQ12(1));
        // o struct: o tipo novo e os campos novos depois dos fades (os de antes não mudam de lugar)
        string h = CutsceneCodegen.Header;
        Assert.Contains("typedef struct { uint32_t ms; uint16_t q12; uint16_t pad; } CutShake;", h, StringComparison.Ordinal);
        int fades = h.IndexOf("const CutFade *fades;", StringComparison.Ordinal), shakes = h.IndexOf("const CutShake *shakes;", StringComparison.Ordinal);
        Assert.True(fades > 0 && shakes > fades && h.IndexOf("} Cutscene;", StringComparison.Ordinal) > shakes);
    }

    [Fact]
    public void OsArquivosGeradosDoMeuJogoPS1EstaoEmDia()
    {
        string proj = Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "projects", "MeuJogoPS1");
        string Norm(string p) => File.ReadAllText(p).Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Equal(CutsceneCodegen.Header.Replace("\r\n", "\n", StringComparison.Ordinal), Norm(Path.Combine(proj, "include", "cutscene_data.h")));
        CutscenesFile cuts = CutscenesFile.Load(proj);
        Assert.Contains(cuts.Cutscenes, c => c.Shakes.Count > 0); // a SAIDA treme quando a porta bate (o TREMERTEST usa)
        List<string> ids = Ps1Engine.Core.Video.VideosFile.Load(proj).Videos.Select(v => v.Id).ToList();
        Assert.Equal(CutsceneCodegen.Source(cuts, ids), Norm(Path.Combine(proj, "src", "cutscene_data.c")));
        CompiledScript s = ScriptCompiler.Compile(File.ReadAllText(Path.Combine(proj, ScriptCompiler.FileName)));
        Assert.True(s.Ok, string.Join("; ", s.Errors));
        Assert.Equal(ScriptCompiler.Codegen(s), Norm(Path.Combine(proj, "src", "scripts_data.c")));
        Assert.Contains(s.Handlers, h => h.Event == ScriptEvent.Sinal && h.Arg == 97); // o "tremer 50" do TREMERTEST
    }

    [Fact]
    public void OEditorAcrescentaMoveCopiaEDesfazOTremor()
    {
        var ed = new CutsceneEditor(new CutscenesFile { Cutscenes = [Cena()] });
        ed.Open(0);
        ed.SetPlayhead(0.5f);
        ShakeCue? k = ed.AddShake(0.3f);
        Assert.NotNull(k);
        Assert.Equal(CutTrack.Shake, CutsceneEditor.TrackOf(k!));
        Assert.Equal(3, ed.Current!.Shakes.Count);
        Assert.Equal(0.5f, ed.Current.Shakes[0].Time, 3);
        Assert.Contains(CutsceneEditor.AllItems(ed.Current), x => x.Track == CutTrack.Shake && ReferenceEquals(x.Item, k));
        Assert.Equal(1f, ed.AddShake(7)!.Amount);     // a força fica entre 0,01 e 1
        Assert.True(ed.Undo());
        Assert.Equal(3, ed.Current.Shakes.Count);
        // mover pelo teclado (uma ação de desfazer)
        ed.Select(ed.Current.Shakes[0]);
        Assert.True(ed.Nudge(1));
        Assert.Equal(1.5f, ed.Current.Shakes.Min(x => x.Time), 3);
        Assert.Equal(2, ed.Current.Shakes.Count(x => MathF.Abs(x.Time - 1.5f) < 1e-3f)); // o novo e o que já estava em 1,5 s
        // copiar e colar na agulha
        ed.Select(ed.Current.Shakes.First(x => MathF.Abs(x.Amount - 0.3f) < 1e-4f));
        Assert.True(ed.CopySelection());
        ed.SetPlayhead(3.5f);
        Assert.Null(ed.Paste());
        Assert.Contains(ed.Current.Shakes, x => MathF.Abs(x.Time - 3.5f) < 1e-3f && MathF.Abs(x.Amount - 0.3f) < 1e-4f);
        Assert.Equal(4, ed.Current.Shakes.Count);
        // apagar e desfazer tudo de volta ao começo
        ed.SelectAll();
        Assert.True(ed.DeleteSelection());
        Assert.Empty(ed.Current.Shakes);
        while (ed.Undo())
        {
        }
        Assert.Equal(2, ed.Current.Shakes.Count);
        Assert.Equal([1.5f, 2.5f], ed.Current.Shakes.Select(x => x.Time).Order()); // os dois de antes, com o tempo de antes
        // o limite por trilha
        var cheio = new CutsceneEditor(new CutscenesFile { Cutscenes = [Cena()] });
        cheio.Open(0);
        for (int i = 2; i < CutsceneDef.MaxShakes; i++) Assert.NotNull(cheio.AddShake());
        Assert.Null(cheio.AddShake());
    }

    [Fact]
    public void ThePreviewShakesLikeTheGame()
    {
        // DT-360: a conta da prévia do Studio é a do Shake_Update do jogo
        var c = new CutsceneDef { Shakes = [new ShakeCue { Time = 1.0f, Amount = 1 }] };
        Assert.Equal((0f, 0f, 0f), CutsceneMath.ShakeAt(c, 0.5f, 3));               // antes da chave: parado
        var (dx, dy, roll) = CutsceneMath.ShakeAt(c, 1.1f, 3);
        Assert.True(dx != 0 || dy != 0, "logo depois da chave a vista anda");
        Assert.InRange(MathF.Abs(dx), 0, 80 / 1024f);                               // no forte, até 80 unidades (~7,8 cm)
        Assert.InRange(MathF.Abs(dy), 0, 80 / 1024f);
        Assert.InRange(MathF.Abs(roll), 0, 17 * 360f / 4096f);                      // e até 17/4096 de volta no giro
        Assert.Equal((0f, 0f, 0f), CutsceneMath.ShakeAt(c, 2.1f, 3));               // o trauma cai em 1 s
        Assert.Equal((0f, 0f, 0f), CutsceneMath.ShakeAt(c, 1.1f, 0));               // o tremor desligado no roteiro
        // o forte anda mais que o fraco no mesmo quadro (amplitude 80 contra 24)
        var forte = CutsceneMath.ShakeAt(c, 1.25f, 3);
        var fraco = CutsceneMath.ShakeAt(c, 1.25f, 1);
        Assert.True(MathF.Abs(forte.Dx) + MathF.Abs(forte.Dy) >= MathF.Abs(fraco.Dx) + MathF.Abs(fraco.Dy));
        // meia força: o trauma acaba antes (0,5 s)
        var meia = new CutsceneDef { Shakes = [new ShakeCue { Time = 1.0f, Amount = 0.5f }] };
        Assert.Equal((0f, 0f, 0f), CutsceneMath.ShakeAt(meia, 1.6f, 3));
    }

    [Fact]
    public void AMusicaAbaixaNaFalaPelaTrilhaDaCena()
    {
        // DT-333: a trilha 🔉 Música (o volume da música em %), no editor, no arquivo e no C da cena
        var ed = new CutsceneEditor(new CutscenesFile { Cutscenes = [Cena()] });
        ed.Open(0);
        ed.SetPlayhead(0.5f);
        MusicCue? k = ed.AddMusic(30);
        Assert.NotNull(k);
        Assert.Equal(CutTrack.Music, CutsceneEditor.TrackOf(k!));
        ed.SetPlayhead(1.25f);
        Assert.Equal(100, ed.AddMusic(150)!.Volume);  // de 0 a 100
        Assert.Contains(CutsceneEditor.AllItems(ed.Current!), x => x.Track == CutTrack.Music && ReferenceEquals(x.Item, k));
        Assert.Empty(ed.Current!.Validate(World1));
        Assert.True(ed.Undo());
        Assert.Single(ed.Current.Music);
        string src = CutsceneCodegen.Source(new CutscenesFile { Cutscenes = [ed.Current] });
        Assert.Contains("static const CutMusic s_c0_mus[1] = {\n    { 500, 30, {0, 0, 0} },\n};", src, StringComparison.Ordinal);
        Assert.Contains(", 1, 0, s_c0_mus },", src, StringComparison.Ordinal);
        Assert.Contains("const CutMusic *music;", CutsceneCodegen.Header, StringComparison.Ordinal);
        var ruim = ed.Current.Clone();
        ruim.Music[0].Volume = 101;
        Assert.Contains(ruim.Validate(World1), p => p.Contains("volume da música", StringComparison.Ordinal));
        Assert.Equal(30, ed.Current.Clone().Music[0].Volume); // o Clone leva a trilha
    }
}
