using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Cutscenes;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Cenas (cutscenes): regras, contas, o C gerado, o editor de linha do tempo e o build com o mundo.</summary>
public class CutscenesTests
{
    [Fact]
    public void CurveCameraPassesTheKeysWithoutAJumpAndMatchesTheConsole()
    {
        // P37: a soma dos 200 pontos da conta inteira = a do console (o CUTCURVA do main.c)
        Assert.Equal(1836507477, CutsceneMath.CurvaTesteSoma());
        // a inteira e a de ponto flutuante dão o mesmo (até 2 unidades do arredondamento)
        for (int i = 0; i <= 64; i++)
        {
            int t = i * 64;
            float f = CutsceneMath.Curva(-3000, 1200, 5000, 2600, t / 4096f);
            Assert.InRange(CutsceneMath.CurvaQ12(-3000, 1200, 5000, 2600, t), f - 2, f + 2);
        }
        // a câmera com a curva passa pelas chaves, e a velocidade é a mesma dos dois lados da chave do meio
        var c = new CutsceneDef
        {
            Id = "CURVA", Duration = 6,
            Camera =
            [
                new CameraKey { Time = 0, Position = [0, 0, 0], Ease = CutsceneEase.Curva },
                new CameraKey { Time = 2, Position = [2, 0, 1], Ease = CutsceneEase.Curva },
                new CameraKey { Time = 4, Position = [3, 0, 4], Ease = CutsceneEase.Curva },
                new CameraKey { Time = 6, Position = [6, 0, 4], Ease = CutsceneEase.Curva },
            ],
        };
        Assert.Equal(2f, CutsceneMath.CameraAt(c, 2).Position.X, 3);
        Assert.Equal(4f, CutsceneMath.CameraAt(c, 4).Position.Z, 3);
        const float h = 0.001f;
        Vector3 antes = (CutsceneMath.CameraAt(c, 2).Position - CutsceneMath.CameraAt(c, 2 - h).Position) / h;
        Vector3 depois = (CutsceneMath.CameraAt(c, 2 + h).Position - CutsceneMath.CameraAt(c, 2).Position) / h;
        Assert.True((antes - depois).Length() < 0.05f, $"velocidade antes {antes}, depois {depois}");
    }

    private static CutsceneDef Sample() => new()
    {
        Id = "TESTE", Name = "Teste", Room = 1, Trigger = CutsceneTrigger.Area, Duration = 4,
        Camera =
        [
            new CameraKey { Time = 0, Position = [0, -1.5f, -3], Yaw = 0, Pitch = -10, Ease = CutsceneEase.Linear },
            new CameraKey { Time = 2, Position = [2, -1.5f, -3], Yaw = 90, Pitch = -10, Ease = CutsceneEase.Suave },
            new CameraKey { Time = 4, Position = [2, -2, 0], Yaw = 170, Pitch = 0 },
        ],
        Actor = [new ActorKey { Time = 0, Position = [0, 0, 0], Clip = "andar" }, new ActorKey { Time = 2, Position = [0, 0, 2], Clip = "parado" }],
        Texts = [new TextClip { Start = 0.5f, End = 2, Speaker = "ANA", Lines = ["OLÁ"] }],
        Sounds = [new SoundCue { Time = 1, Sound = "PORTA" }],
        Fades = [new FadeClip { Start = 0, End = 0.5f, Kind = FadeKind.DoPreto }, new FadeClip { Start = 3, End = 4, Kind = FadeKind.ParaBranco }],
    };

    private static readonly WorldFile World1 = new() { Rooms = [new WorldRoomDef { Id = 1 }] };

    [Fact]
    public void ValidationCatchesBadCutscenes()
    {
        Assert.Empty(Sample().Validate(World1));
        CutsceneDef Bad(Action<CutsceneDef> f)
        {
            CutsceneDef c = Sample();
            f(c);
            return c;
        }
        Assert.Contains(Bad(c => c.Id = "com espaco").Validate(World1), p => p.Contains("id", StringComparison.Ordinal));
        Assert.Contains(Bad(c => c.Room = 9).Validate(World1), p => p.Contains("não existe", StringComparison.Ordinal));
        Assert.Contains(Bad(c => c.Camera.Clear()).Validate(World1), p => p.Contains("câmera", StringComparison.Ordinal));
        Assert.Contains(Bad(c => c.Sounds[0].Time = 9).Validate(World1), p => p.Contains("fora da duração", StringComparison.Ordinal));
        Assert.Contains(Bad(c => c.Texts[0].Lines = [new string('A', 40)]).Validate(World1), p => p.Contains("letras", StringComparison.Ordinal));
        Assert.Contains(Bad(c => c.Sounds[0].Sound = "NADA").Validate(World1), p => p.Contains("não existe", StringComparison.Ordinal));
        Assert.Contains(Bad(c => c.Actor[0].Position = [40, 0, 0]).Validate(World1), p => p.Contains("31 m", StringComparison.Ordinal));
        Assert.Contains(Bad(c => c.Actor[0].Clip = "voar").Validate(World1), p => p.Contains("animação", StringComparison.Ordinal));
        Assert.Contains(Bad(c => c.Fades[0].End = 0).Validate(World1), p => p.Contains("fim antes", StringComparison.Ordinal));
        var file = new CutscenesFile { Cutscenes = [Sample(), Sample()] };
        Assert.Contains(file.Validate(World1), p => p.Contains("duas cenas", StringComparison.Ordinal));
        // ida e volta pelo JSON
        CutscenesFile back = CutscenesFile.FromJson(new CutscenesFile { Cutscenes = [Sample()] }.ToJson());
        Assert.Equal(Sample().Camera[1].Yaw, back.Cutscenes[0].Camera[1].Yaw);
        Assert.Equal(FadeKind.ParaBranco, back.Cutscenes[0].Fades[1].Kind);
    }

    [Fact]
    public void MathInterpolatesLikeTheGame()
    {
        CutsceneDef c = Sample();
        var (p0, y0, _) = CutsceneMath.CameraAt(c, 0);
        Assert.Equal(new Vector3(0, -1.5f, -3), p0);
        Assert.Equal(0, y0);
        var (p1, _, _) = CutsceneMath.CameraAt(c, 1); // linear: no meio
        Assert.Equal(1, p1.X, 3);
        var (_, y3, _) = CutsceneMath.CameraAt(c, 3); // suave no meio = metade
        Assert.Equal(130, y3, 2);
        Assert.Equal(190, CutsceneMath.LerpAngle(170, -170, 1), 2); // pelo caminho curto (passa por 180)
        Assert.Equal(180, CutsceneMath.LerpAngle(170, -170, 0.5f), 2);
        Assert.Equal("andar", CutsceneMath.ActorAt(c, 1)!.Value.Clip);
        Assert.Equal(1, CutsceneMath.ActorAt(c, 1)!.Value.Position.Z, 3);
        Assert.Equal("ANA", CutsceneMath.TextAt(c, 1)!.Speaker);
        Assert.Null(CutsceneMath.TextAt(c, 2.5f));
        Assert.Equal(1, CutsceneMath.FadeAt(c, 0).Amount, 3);  // do preto: começa coberta
        Assert.Equal(0, CutsceneMath.FadeAt(c, 1).Amount, 3);  // depois do fade de entrada: à mostra
        var (a, white) = CutsceneMath.FadeAt(c, 3.5f);
        Assert.Equal(0.5f, a, 3);
        Assert.True(white);
        Assert.Equal(1, CutsceneMath.FadeAt(c, 4).Amount, 3);  // para o branco: fica branca no fim
    }

    [Fact]
    public void CodegenWritesTracksInUnitsAndTheCheck()
    {
        Assert.Equal(-228, CutsceneCodegen.Angle(-20));
        Assert.Equal(-2048, CutsceneCodegen.Angle(180));
        Assert.Equal(1024, CutsceneCodegen.Angle(90));
        string src = CutsceneCodegen.Source(new CutscenesFile { Cutscenes = [Sample()] });
        Assert.Contains("{ 2000, {2048, -1536, -3072, 0}, 1024, -114, 1, {0, 0, 0} },", src, StringComparison.Ordinal);
        Assert.Contains("{ 0, {0, 0, 0, 0}, 0, 0, 1 },", src, StringComparison.Ordinal);             // jogador andando (clip 1)
        Assert.Contains("\"ANA\", { \"OL\\303\\201\", NULL }, 1,", src, StringComparison.Ordinal);    // UTF-8 (o jogo tira o acento para a BIOS)
        Assert.Contains("{ 1000, \"PORTA\" },", src, StringComparison.Ordinal);
        Assert.Contains("{ 3000, 4000, 3, {0, 0, 0} },", src, StringComparison.Ordinal);
        Assert.Contains("const uint32_t g_CutsceneCount = 1;", src, StringComparison.Ordinal);
        Assert.Contains("const uint32_t g_CutsceneCheckCount = 3;", src, StringComparison.Ordinal);
        Assert.Contains("const uint32_t g_CutsceneCount = 0;", CutsceneCodegen.Source(new CutscenesFile()), StringComparison.Ordinal);
        // G7: sem cor, as flags em 0; a cor de quem fala vale para todas as cenas, e a da fala ganha dela
        Assert.Contains("\"ANA\", { \"OL\\303\\201\", NULL }, 1, 0, {0, 0}, { 0, 0, 0, 0 } },", src, StringComparison.Ordinal);
        CutsceneDef g7 = Sample();
        var file7 = new CutscenesFile { Cutscenes = [g7], SpeakerColors = new() { ["ANA"] = "#C04020" } };
        Assert.Contains("1, 1, {0, 0}, { 192, 64, 32, 0 } },", CutsceneCodegen.Source(file7), StringComparison.Ordinal);
        g7.Texts[0].Color = "102030";
        g7.Texts[0].Shake = true;
        Assert.Contains("1, 3, {0, 0}, { 16, 32, 48, 0 } },", CutsceneCodegen.Source(file7), StringComparison.Ordinal);
        Assert.Null(TextClip.ParseColor("#12345"));
        // a conferência usa os pontos-chave arredondados como o C (ângulo em 4096 = 360)
        CutsceneDef q = CutsceneCodegen.Quantized(Sample());
        Assert.Equal(-114 * 360f / 4096f, q.Camera[0].Pitch, 4);
    }

    private static CutsceneEditor EditorWithSample()
    {
        var ed = new CutsceneEditor(new CutscenesFile { Cutscenes = [Sample()] });
        ed.Open(0);
        return ed;
    }

    [Fact]
    public void EditorMovesTrimsWithSnapAndUndoes()
    {
        CutsceneEditor ed = EditorWithSample();
        CutsceneDef c = ed.Current!;
        TextClip text = c.Texts[0];
        ed.Select(text);
        // mover 1 s: vai de 0,5..2 para 1,5..3 e encaixa no fade (começo 3) que fica perto
        Assert.True(ed.BeginDrag());
        ed.DragMove(1.02f);
        Assert.True(ed.EndDrag());
        Assert.Equal(3, ed.Current!.Texts[0].End, 3);
        Assert.Equal(1.5f, ed.Current.Texts[0].Start, 3);
        // não sai da cena
        ed.Select(ed.Current.Texts[0]);
        ed.BeginDrag();
        ed.DragMove(-50);
        ed.EndDrag();
        Assert.Equal(0, ed.Current.Texts[0].Start, 3);
        // aparar: o fim não passa do começo (fica com 50 ms)
        TextClip t = ed.Current.Texts[0];
        ed.Select(t);
        ed.BeginDrag();
        ed.DragTrim(t, start: false, -1);
        ed.EndDrag();
        Assert.Equal(CutsceneEditor.MinClip, t.End - t.Start, 3);
        // desfazer volta passo a passo; refazer de novo
        Assert.True(ed.Undo());
        Assert.Equal(1.5f, ed.Current.Texts[0].End, 3);
        Assert.True(ed.Undo());
        Assert.True(ed.Undo());
        Assert.Equal(0.5f, ed.Current.Texts[0].Start, 3);
        Assert.False(ed.Undo());
        Assert.True(ed.Redo());
        Assert.Equal(1.5f, ed.Current.Texts[0].Start, 3);
        Assert.Single(ed.Selection); // a seleção sobrevive (pela trilha e posição)
        // Esc no arrasto: volta como estava e não entra no desfazer
        ed.Select(ed.Current.Sounds[0]);
        ed.BeginDrag();
        ed.DragMove(1);
        ed.EndDrag(cancel: true);
        Assert.Equal(1, ed.Current.Sounds[0].Time, 3);
    }

    [Fact]
    public void EditorSplitsDuplicatesCopiesAndDeletes()
    {
        CutsceneEditor ed = EditorWithSample();
        CutsceneDef c = ed.Current!;
        // cortar a legenda na agulha: duas legendas iguais
        ed.SetPlayhead(1.25f);
        ed.Select(c.Texts[0]);
        Assert.Null(ed.SplitAtPlayhead());
        Assert.Equal(2, ed.Current!.Texts.Count);
        Assert.Equal(1.25f, ed.Current.Texts[0].End, 3);
        Assert.Equal(1.25f, ed.Current.Texts[1].Start, 3);
        // fade não corta
        ed.SetPlayhead(3.5f);
        ed.Select(ed.Current.Fades[1]);
        Assert.NotNull(ed.SplitAtPlayhead());
        // na trilha da câmera: ponto-chave com a pose daquele instante
        ed.SetPlayhead(1);
        ed.Select(ed.Current.Camera[0]);
        Assert.Null(ed.SplitAtPlayhead());
        Assert.Equal(4, ed.Current.Camera.Count);
        Assert.Equal(1, ed.Current.Camera[1].Position[0], 3);
        // duplicar o som: logo depois
        ed.Select(ed.Current.Sounds[0]);
        Assert.Null(ed.DuplicateSelection());
        Assert.Equal(2, ed.Current.Sounds.Count);
        Assert.True(ed.Current.Sounds[1].Time > 1);
        // copiar e colar na agulha
        ed.Select(ed.Current.Texts[0]);
        Assert.True(ed.CopySelection());
        ed.SetPlayhead(2.5f);
        Assert.Null(ed.Paste());
        Assert.Contains(ed.Current.Texts, x => MathF.Abs(x.Start - 2.5f) < 1e-3f);
        // apagar
        int n = ed.Current.Texts.Count;
        Assert.True(ed.DeleteSelection());
        Assert.Equal(n - 1, ed.Current.Texts.Count);
        // limites do PS1: 16 legendas no máximo
        while (ed.Current.Texts.Count < CutsceneDef.MaxTexts) ed.AddText("X");
        Assert.Null(ed.AddText("Y"));
        ed.Select(ed.Current.Texts[0]);
        Assert.NotNull(ed.DuplicateSelection());
    }

    [Fact]
    public void EditorDurationKeysAndCutscenes()
    {
        CutsceneEditor ed = EditorWithSample();
        // diminuir a duração: o que passa encosta no fim
        Assert.Null(ed.SetDuration(2.5f));
        Assert.True(ed.Current!.Camera.All(k => k.Time <= 2.5f));
        Assert.True(ed.Current.Fades.All(f => f.End <= 2.5f && f.End - f.Start >= CutsceneEditor.MinClip - 1e-4f));
        Assert.NotNull(ed.SetDuration(0.1f));
        // ponto-chave no mesmo quadro troca o que estava
        ed.SetPlayhead(0);
        int keys = ed.Current.Camera.Count;
        ed.SetCameraKey(new Vector3(1, -1, 1), 45, -5);
        Assert.Equal(keys, ed.Current.Camera.Count);
        Assert.Equal(45, ed.Current.Camera[0].Yaw);
        // agulha: quadro a quadro e pontos-chave
        ed.StepFrames(3);
        Assert.Equal(3 / 60f, ed.Playhead, 4);
        ed.JumpToEdge(1);
        Assert.Equal(0.5f, ed.Playhead, 3); // fim do fade de entrada / começo da legenda
        // cenas: nova, duplicar (id livre), apagar
        ed.NewCutscene(1, Vector3.Zero, 0, 0);
        Assert.Equal("CENA1", ed.Current.Id);
        ed.DuplicateCutscene();
        Assert.Equal("CENA11", ed.Current.Id);
        Assert.Equal(3, ed.File.Cutscenes.Count);
        Assert.True(ed.DeleteCutscene());
        Assert.Equal(2, ed.File.Cutscenes.Count);
        // o inspetor muda e recusa o inválido (volta como estava)
        CutsceneDef cur = ed.Current!;
        Assert.NotNull(ed.Change(() => cur.Id = "a b", () => cur.Validate(World1).FirstOrDefault()));
        Assert.Equal("CENA1", ed.Current!.Id);
    }

    [Fact]
    public void BuildGeneratesCutscenesAndChecksTriggerRooms()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            WorldBuildResult r = WorldBuilder.BuildIfPresent(proj)!;
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "cutscene_data.c"));
            Assert.Contains("\"SAIDA\", 4, 2,", c, StringComparison.Ordinal); // a do exemplo: sala 4, antes do final
            // "antes do final" fora da sala do final: recusado
            CutscenesFile f = CutscenesFile.Load(proj);
            f.Cutscenes[0].Room = 1;
            f.Save(proj);
            r = WorldBuilder.BuildIfPresent(proj)!;
            Assert.False(r.Ok);
            Assert.Contains(r.Problems, p => p.Contains("sala do final", StringComparison.Ordinal));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}

/// <summary>Editor de cenas pela interface: painel embaixo do Viewport, linha do tempo, inspetor, prévia e gravar.</summary>
[Collection("Studio")]
public sealed class CutscenesUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public CutscenesUiTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        ProjectContext.SetProject(_project);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_oldCwd);
        try
        {
            CliContractsTests.DeleteTempProject(_project);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [AvaloniaFact]
    public void DockTimelineInspectorPreviewAndSave()
    {
        var w = new MainWindow { Width = 1600, Height = 1000 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.ShowCutsceneDock(true);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        CutsceneEditor ed = w.CutEditor;
        Assert.Equal("SAIDA", ed.Current!.Id);
        Assert.NotNull(w.CutTimeline);

        // linha do tempo: o item embaixo do mouse
        CutsceneTimelineControl tl = w.CutTimeline!;
        double x = tl.XOf(ed.Current.Sounds[0].Time), y = CutsceneTimelineControl.TrackY(CutTrack.Sound) + CutsceneTimelineControl.TrackHeight / 2;
        Assert.Same(ed.Current.Sounds[0], tl.HitTest(new Avalonia.Point(x, y))!.Value.Item);
        double xe = tl.XOf(ed.Current.Texts[0].End) - 1, yt = CutsceneTimelineControl.TrackY(CutTrack.Text) + 10;
        Assert.Equal(1, tl.HitTest(new Avalonia.Point(xe, yt))!.Value.Edge); // a ponta do fim (aparar)

        // prévia: abre a sala da cena e olha pela câmera dela, com a tela do PS1
        var vp = w.FindControl<Viewport3DControl>("Viewport3D")!;
        ed.SetPlayhead(1.5f);
        var preview = (CheckBox)FindByContent(w, "🎬 Prévia no Viewport");
        preview.IsChecked = true;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.NotNull(vp.Cinema);
        Assert.True(vp.Cinema!.Letterbox);
        Assert.Contains("A NEBLINA FICA PARA TRAS.", vp.Cinema.Lines);
        var (pos, _, _) = CutsceneMath.CameraAt(ed.Current, 1.5f);
        Assert.True(Vector3.Distance(pos, vp.Camera.Eye) < 0.01f);
        Assert.Contains(vp.Overlays, o => o.Label.Contains("Jogador", StringComparison.Ordinal));
        // foto do editor (prévia + linha do tempo com a legenda selecionada)
        ed.Select(ed.Current.Texts[0]);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        string? shots = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(shots ?? Path.GetTempPath(), "cenas_editor.png"));

        // a câmera da cena pela vista: o ponto-chave novo devolve a mesma vista
        ed.SetPlayhead(1.0f);
        vp.Camera.Yaw = 30;
        vp.Camera.Pitch = 12;
        vp.Camera.Target = new Vector3(0, -1, 18);
        var (eye, f0) = (vp.Camera.Eye, vp.Camera.Basis().Forward);
        preview.IsChecked = false;
        Assert.True(w.CutAddCameraFromView());
        preview.IsChecked = true;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(Vector3.Distance(eye, vp.Camera.Eye) < 0.01f);
        Assert.True(Vector3.Distance(f0, vp.Camera.Basis().Forward) < 0.01f);

        // inspetor: a legenda selecionada muda pelo campo; inválido é recusado
        ed.Select(ed.Current.Texts[0]);
        ((TextBox)w.CutFields["line1"]).Text = "OUTRA FALA";
        Assert.True(w.ApplyCutInspector());
        Assert.Equal("OUTRA FALA", ed.Current.Texts[0].Lines[0]);
        ((TextBox)w.CutFields["line1"]).Text = new string('X', 40);
        Assert.False(w.ApplyCutInspector());
        Assert.Equal("OUTRA FALA", ed.Current.Texts[0].Lines[0]);

        // tocar: a agulha anda pelo relógio, os sons tocam ao passar e no fim para
        w.ToggleCutscenePlay();
        Assert.True(w.CutPlaying);
        w.StopCutscene();
        ed.SetPlayhead(0);
        w.ToggleCutscenePlay();
        int before = w.CutSoundsPlayed;
        w.CutAdvance(10);
        Assert.False(w.CutPlaying);
        Assert.Equal(ed.Current.Duration, ed.Playhead, 3);
        Assert.Equal(before + ed.Current.Sounds.Count, w.CutSoundsPlayed);

        // gravar: vai para o cutscenes.json
        Assert.True(w.SaveCutscenes());
        CutscenesFile saved = CutscenesFile.Load(_project);
        Assert.Equal("OUTRA FALA", saved.Cutscenes[0].Texts[0].Lines[0]);
        Assert.Equal(4, saved.Cutscenes[0].Camera.Count); // + o da vista

        // fechar o painel desliga a prévia
        w.ShowCutsceneDock(false);
        Assert.Null(vp.Cinema);
        w.Close();
    }

    private static ContentControl FindByContent(Control root, string content) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<ContentControl>().First(c => Equals(c.Content, content));
}
