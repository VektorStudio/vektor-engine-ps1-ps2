using System.Numerics;
using Ps1Engine.Core.Input;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Controles do jogo: mapa de botões (combinações, conflitos), analógico (zona morta, modo do controle, correr no
/// fim), a animação escolhida (a mesma regra do main.c), o controls.json, o C gerado e o boneco palito.
/// A mesma conta roda no PS1 (input_map.c) e é conferida lá pelo INPUTTEST com os casos gerados aqui.
/// </summary>
public class GameControlsTests
{
    private static ResolvedInput R(ControlsFile f, PadButton p) => GameControls.Resolve(f, new PadSnapshot(p));

    [Fact]
    public void DefaultsMatchTheOldFixedButtonsAndChooseTheGameClip()
    {
        ControlsFile f = ControlsFile.Defaults();
        var (errors, warnings) = GameControls.Check(f);
        Assert.Empty(errors);
        Assert.Empty(warnings);
        Assert.Equal("parado", R(f, PadButton.None).Clip);
        ResolvedInput walk = R(f, PadButton.Up);
        Assert.Equal((4096, false, true, "andar"), (walk.Forward, walk.Run, walk.Move, walk.Clip));
        ResolvedInput run = R(f, PadButton.Up | PadButton.Circle);
        Assert.Equal((true, "correr"), (run.Run, run.Clip));
        Assert.Equal("andar", R(f, PadButton.Down | PadButton.Circle).Clip); // de costas não corre
        Assert.Equal(-4096, R(f, PadButton.L1).Side);
        Assert.Equal(4096, R(f, PadButton.Right).Turn);
        Assert.Equal("parado", R(f, PadButton.Right).Clip); // girar no lugar
        Assert.Equal("mirar", R(f, PadButton.R2 | PadButton.Up).Clip); // mirando não anda
        Assert.Equal("atirar", R(f, PadButton.R2 | PadButton.Cross).Clip);
        Assert.Equal("parado", R(f, PadButton.Cross).Clip); // atirar só mirando
        f.FireNeedsAim = false;
        ResolvedInput fire = R(f, PadButton.Cross);
        Assert.Equal((true, true, "atirar"), (fire.Fire, fire.Aim, fire.Clip));
    }

    [Fact]
    public void ComboWinsOverItsSingleButtons()
    {
        ControlsFile f = ControlsFile.Defaults();
        f.Bindings["ATIRAR"] = ["TRIANGULO"];
        f.FireNeedsAim = false;
        ResolvedInput r = R(f, PadButton.Start | PadButton.Triangle);
        Assert.NotEqual(0u, r.Held & (1u << GameControls.ActionIndex("SALVAR")));
        Assert.Equal(0u, r.Held & (1u << GameControls.ActionIndex("ATIRAR")));
        Assert.Equal("atirar", R(f, PadButton.Triangle).Clip);
        // andar não faz parte da combinação: continua valendo junto
        Assert.Equal(4096, R(f, PadButton.Start | PadButton.Triangle | PadButton.Up).Forward);
    }

    [Fact]
    public void ConflictsAndBadBindingsAreReported()
    {
        ControlsFile f = ControlsFile.Defaults();
        f.Bindings["CORRER"] = ["R2"];
        Assert.Contains(GameControls.Check(f).Errors, e => e.Contains("'Correr' e 'Mirar'", StringComparison.Ordinal) || e.Contains("'Mirar' e 'Correr'", StringComparison.Ordinal));
        f = ControlsFile.Defaults();
        f.Bindings["CORRER"] = ["L1", "L2", "R1"];
        Assert.Contains(GameControls.Check(f).Errors, e => e.Contains("no máximo 2", StringComparison.Ordinal));
        f.Bindings["CORRER"] = ["BOTAO_X"];
        Assert.Contains(GameControls.Check(f).Errors, e => e.Contains("não existe", StringComparison.Ordinal));
        f.Bindings["CORRER"] = ["L2", "L2"];
        Assert.Contains(GameControls.Check(f).Errors, e => e.Contains("duas vezes", StringComparison.Ordinal));
        f.Bindings["CORRER"] = ["L3"];
        var (errors, warnings) = GameControls.Check(f);
        Assert.Empty(errors);
        Assert.Contains(warnings, w => w.Contains("L3/R3", StringComparison.Ordinal));
        f.Bindings["CORRER"] = [];
        Assert.Contains(GameControls.Check(f).Warnings, w => w.Contains("sem botão", StringComparison.Ordinal));
        f.Analog.DeadzonePercent = 80;
        Assert.Contains(GameControls.Check(f).Errors, e => e.Contains("Zona morta", StringComparison.Ordinal));
    }

    [Fact]
    public void AnalogNeedsTheControllerInAnalogModeAndTheProjectOption()
    {
        ControlsFile f = ControlsFile.Defaults();
        Assert.Equal(32, GameControls.DeadzoneRaw(f));
        // todo para cima: anda no máximo e corre (correr no fim)
        ResolvedInput full = GameControls.Resolve(f, new PadSnapshot(PadButton.None, true, Ly: 0));
        Assert.Equal((4096, true, "correr"), (full.Forward, full.Run, full.Clip));
        // metade: anda devagar (proporcional depois da zona morta)
        ResolvedInput half = GameControls.Resolve(f, new PadSnapshot(PadButton.None, true, Ly: 64));
        Assert.Equal(((64 - 32) * 4096 / (127 - 32), false, "andar"), (half.Forward, half.Run, half.Clip));
        // dentro da zona morta: nada
        Assert.Equal("parado", GameControls.Resolve(f, new PadSnapshot(PadButton.None, true, Lx: 150, Ly: 110)).Clip);
        // esquerdo X gira, direito X anda de lado
        ResolvedInput turn = GameControls.Resolve(f, new PadSnapshot(PadButton.None, true, Lx: 255, Rx: 0));
        Assert.Equal((4096, -4096), (turn.Turn, turn.Side));
        // controle no modo digital (luz apagada): os direcionais não contam
        Assert.Equal(0, GameControls.Resolve(f, new PadSnapshot(PadButton.None, false, Ly: 0)).Forward);
        // analógico desligado no projeto: também não
        f.Analog.Enabled = false;
        Assert.Equal(0, GameControls.Resolve(f, new PadSnapshot(PadButton.None, true, Ly: 0)).Forward);
        // digital + analógico somam e param no máximo
        f.Analog.Enabled = true;
        Assert.Equal(4096, GameControls.Resolve(f, new PadSnapshot(PadButton.Up, true, Ly: 0)).Forward);
        f.Analog.RunAtEdge = false;
        Assert.Equal("andar", GameControls.Resolve(f, new PadSnapshot(PadButton.None, true, Ly: 0)).Clip);
    }

    [Fact]
    public void RadialDeadzoneKeepsTheWeakDiagonal()
    {
        // P29: com a zona morta 10, a diagonal fraca não cola num eixo (por eixo, o x de 2 zerava)
        var (x1, y1) = GameControls.StickQ12(130, 140, 10);
        Assert.True(x1 > 0 && y1 < 0 && -y1 > x1, $"(130,140) -> ({x1},{y1})");
        var (x2, y2) = GameControls.StickQ12(150, 150, 10);
        Assert.True(x2 > 0 && x2 == -y2, $"(150,150) -> ({x2},{y2})");
        var (x3, y3) = GameControls.StickQ12(128, 200, 10);
        Assert.True(x3 == 0 && y3 < 0, $"(128,200) -> ({x3},{y3})");
        // o ruído dentro do círculo da zona morta dá 0 nos dois eixos
        foreach (var (rx, ry) in new (byte, byte)[] { (137, 128), (119, 128), (128, 137), (128, 119), (135, 135), (121, 121) })
            Assert.Equal((0, 0), GameControls.StickQ12(rx, ry, 10));
        // a diagonal toda inclinada continua 4096 nos dois (não fica mais lenta que antes)
        Assert.Equal((4096, 4096), GameControls.StickQ12(255, 0, 32));
        // a raiz inteira
        Assert.Equal((0, 1, 1, 2, 12, 179), (GameControls.Isqrt(0), GameControls.Isqrt(1), GameControls.Isqrt(3), GameControls.Isqrt(4),
            GameControls.Isqrt(148), GameControls.Isqrt(127 * 127 * 2)));
    }

    [Fact]
    public void JsonRoundTripPartialFileAndInvalidFile()
    {
        string proj = Path.Combine(Path.GetTempPath(), "proj_ctl_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(proj, "src"));
        try
        {
            Assert.Equal(GameControls.Actions.Length, ControlsFile.LoadOrDefaults(proj).Bindings.Count); // sem arquivo: padrão
            ControlsFile f = ControlsFile.Defaults();
            f.Bindings["CORRER"] = ["L3"];
            f.Analog.Enabled = false;
            f.Analog.RightX = AxisFunction.Girar;
            f.Save(proj);
            ControlsFile back = ControlsFile.LoadOrDefaults(proj);
            Assert.Equal(["L3"], back.Bindings["CORRER"]);
            Assert.Equal((false, AxisFunction.Girar), (back.Analog.Enabled, back.Analog.RightX));
            Assert.Contains("\"rightX\": \"Girar\"", File.ReadAllText(ControlsFile.PathIn(proj)), StringComparison.Ordinal);

            File.WriteAllText(ControlsFile.PathIn(proj), "{ \"version\": 1, \"bindings\": { \"MIRAR\": [\"L2\"] } }");
            ControlsFile partial = ControlsFile.LoadOrDefaults(proj);
            Assert.Equal(["L2"], partial.Bindings["MIRAR"]);
            Assert.Empty(partial.Bindings["LANTERNA"]); // ação nova cujo botão padrão já é de outra: fica sem botão, sem quebrar
            Assert.Equal(["CIMA"], partial.Bindings["FRENTE"]);

            // L1 já é "andar de lado": mesmo botão em duas ações para o build
            File.WriteAllText(ControlsFile.PathIn(proj), "{ \"version\": 1, \"bindings\": { \"MIRAR\": [\"L1\"], \"LADO_ESQ\": [\"L1\"] } }");
            Assert.Throws<InvalidDataException>(() => ControlsFile.LoadOrDefaults(proj));
            ControlsBuildResult bad = GameControls.Build(proj);
            Assert.False(bad.Ok);
            Assert.False(File.Exists(Path.Combine(proj, "src", "controls_data.c")));
        }
        finally
        {
            Directory.Delete(proj, true);
        }
    }

    [Fact]
    public void GeneratedCodeHasTheMapAndTheSelfTestCases()
    {
        string proj = Path.Combine(Path.GetTempPath(), "proj_ctlc_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(proj);
        try
        {
            ControlsBuildResult r = GameControls.Build(proj);
            Assert.True(r.Ok && r.DataWritten);
            string c = File.ReadAllText(Path.Combine(proj, "src", "controls_data.c"));
            Assert.Contains("PAD_START | PAD_TRIANGLE, /* ACT_SALVAR", c, StringComparison.Ordinal);
            Assert.Contains("{ AXIS_GIRAR, AXIS_ANDAR, AXIS_LADO, AXIS_NADA }", c, StringComparison.Ordinal);
            Assert.Contains("32, /* zona morta (25%) */", c, StringComparison.Ordinal);
            int cases = GameControls.TestCases(ControlsFile.Defaults()).Count;
            Assert.Contains($"g_InputTestCaseCount = {cases};", c, StringComparison.Ordinal);
            // ↑ + ○: botões no formato do hardware (0 = apertado), ações FRENTE|CORRER, frente 4096, correr+andar, clipe 2
            Assert.Contains("{ 0xDFEF, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x0041, 4096, 0, 0, 9, 2 },", c, StringComparison.Ordinal);
            Assert.False(GameControls.Build(proj).DataWritten); // igual: não regrava
        }
        finally
        {
            Directory.Delete(proj, true);
        }
    }

    [Fact]
    public void StickFigureFollowsTheGamePoses()
    {
        List<SceneObject> objs = CharacterPresets.Create("Soldado", Vector3.Zero);
        SceneObject root = objs[0];
        AnimationClip idle = root.Clips!.Single(c => c.Name == "parado");
        StickPose p = StickFigure.Evaluate(objs, root, idle, 0);
        Assert.NotNull(p.HeadCenter);
        Assert.InRange(p.HeadCenter!.Value.Y, -1.75f, -1.55f); // cabeça a ~1,65 m (Y para baixo)
        Assert.Equal(11, p.Joints.Count); // quadril, tronco, cabeça e 4 por lado (a arma não é junta)
        Assert.Contains(p.Bones, b => b.Prop); // a arma
        // pés no chão: a ponta mais baixa dos ossos fica perto de Y = 0
        Assert.InRange(p.Bones.Max(b => Math.Max(b.A.Y, b.B.Y)), -0.05f, 0.05f);
        // ombros ligados ao tronco (ligação horizontal)
        Assert.Contains(p.Bones, b => b.Part.StartsWith("BraçoE", StringComparison.Ordinal) && Math.Abs(b.A.Y - b.B.Y) < 0.01f);

        // andar: no quadro 0 um pé está à frente do outro; no quadro 16 é o contrário
        AnimationClip walk = root.Clips!.Single(c => c.Name == "andar");
        float Foot(StickPose s, string side) => s.Bones.Where(b => b.Part == "Canela" + side).Max(b => b.B.Z);
        StickPose w0 = StickFigure.Evaluate(objs, root, walk, 0), w16 = StickFigure.Evaluate(objs, root, walk, 16);
        Assert.True(Math.Sign(Foot(w0, "E") - Foot(w0, "D")) == -Math.Sign(Foot(w16, "E") - Foot(w16, "D")));
        Assert.True(Math.Abs(Foot(w0, "E") - Foot(w0, "D")) > 0.2f);
    }
}
