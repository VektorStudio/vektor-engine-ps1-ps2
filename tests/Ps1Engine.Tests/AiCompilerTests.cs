using Avalonia.Headless;
using Avalonia.LogicalTree;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Scripting;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// IA por script (ia/*.ps1ia): a linguagem (unidades, precedência, se/senao, estados, variáveis, erros com a linha),
/// a VM de referência (a mesma conta do ai_vm.c: o AIVMTEST do emulador compara quadro a quadro), o script do exemplo e
/// a aba do Studio com o simulador.
/// </summary>
[Collection("Studio")]
public sealed class AiCompilerTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public AiCompilerTests()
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

    private static AiSense Sense(double meters, int angle = 0, int visible = 1, int health = 100) =>
        new() { Dist = (int)Math.Round(meters * 1024), Angle = angle, Visible = visible, Health = health, HealthMax = 100, AttackRange = 1229, SightRange = 8192 };

    [Fact]
    public void ExpressionsUseUnitsAndPrecedence()
    {
        AiProgram p = AiCompiler.Compile("""
            personagem "T"
            var a = 0
            var b = -3
            estado s
              a = 2 + 3 * 4 - 8m / 1024    # 2 + 12 - 8 = 6
              se a == 6 e nao (b > 0) ou falso
                b = abs(b) * 10 + min(7, 9) % 4   # 30 + 3
              senao
                b = 0
              fim
              girar 1,5s - 1400ms + 90° + min(2,3) - 2    # 100 + 90 (vírgula decimal só com unidade)
            """);
        Assert.True(p.Ok, string.Join("; ", p.Errors));
        var mem = new AiMemory();
        for (int i = 0; i < p.VarInit.Count; i++) mem.Vars[i] = p.VarInit[i];
        AiCompiler.Tick(p, mem, Sense(5), out AiIntent it);
        Assert.Equal(6, mem.Vars[0]);
        Assert.Equal(33, mem.Vars[1]);
        Assert.Equal(190, it.Turn);
    }

    [Fact]
    public void TheFlashlightChangesWhatTheEnemyNotices()
    {
        // 27/10: a função "lanterna" (o Otis do Hollow Creek): acesa, percebe a 7 m; apagada, só a 4 m
        AiProgram p = AiCompiler.Compile("""
            personagem "T"
            estado vigiar
              se (lanterna e distancia <= 7m) ou (nao lanterna e distancia <= 4m)
                ir cacar
              fim
            estado cacar
              parar
            """);
        Assert.True(p.Ok, string.Join("; ", p.Errors));
        int Estado(double m, int lanterna)
        {
            var mem = new AiMemory();
            AiSense s = Sense(m);
            s.Flashlight = lanterna;
            AiCompiler.Tick(p, mem, s, out _);
            return mem.State;
        }
        Assert.Equal(1, Estado(6, 1));   // acesa: a 6 m ele percebe
        Assert.Equal(0, Estado(6, 0));   // apagada: a 6 m, não
        Assert.Equal(1, Estado(3, 0));   // apagada e perto: percebe
    }

    [Fact]
    public void StatesSwitchWithIrAndTimeAndActionsAreDecided()
    {
        AiProgram p = AiCompiler.Compile("""
            personagem "Cão"
            estado vigiar
              girar 15
              se ve e distancia < visao
                ir perseguir
              fim
            estado perseguir
              se distancia <= alcance
                atacar
                animar "morder"
              senao
                andar_para_jogador correndo
              fim
              se tempo > 1s e distancia > 20m
                ir vigiar
              fim
            """);
        Assert.True(p.Ok, string.Join("; ", p.Errors));
        Assert.Equal(["vigiar", "perseguir"], p.States);
        var m = new AiMemory();
        AiCompiler.Tick(p, m, Sense(10), out AiIntent it);           // longe (8 m de visão): só gira
        Assert.Equal((0, 15, 0), (m.State, it.Turn, it.Move));
        AiCompiler.Tick(p, m, Sense(5, visible: 0), out it);         // perto, mas não vê
        Assert.Equal(0, m.State);
        AiCompiler.Tick(p, m, Sense(5), out it);                     // vê: troca e para neste quadro
        Assert.True(m.Changed);
        Assert.Equal(1, m.State);
        AiCompiler.Tick(p, m, Sense(5), out it);
        Assert.Equal((1, 1), (it.Move, it.Run));
        AiCompiler.Tick(p, m, Sense(1), out it);                     // no alcance (1,2 m)
        Assert.Equal(1, it.Attack);
        Assert.Equal("morder", p.Strings[it.Anim]);
        var far = Sense(30);
        far.StateMs = 500;
        AiCompiler.Tick(p, m, far, out _);
        Assert.Equal(1, m.State);                                     // ainda não passou 1 s no estado
        far.StateMs = 1500;
        AiCompiler.Tick(p, m, far, out _);
        Assert.Equal(0, m.State);
    }

    [Fact]
    public void ErrorsComeWithTheLine()
    {
        AiProgram p = AiCompiler.Compile("estado a\n  pular\n  ir b\n  x = 3\n  se distancia < 2.5\n  girar (1 +\nvar tarde = 1\n");
        Assert.False(p.Ok);
        Assert.Contains(p.Errors, e => e.StartsWith("linha 2:", StringComparison.Ordinal) && e.Contains("desconhecido", StringComparison.Ordinal));
        Assert.Contains(p.Errors, e => e.StartsWith("linha 3:", StringComparison.Ordinal) && e.Contains("'b' não existe", StringComparison.Ordinal));
        Assert.Contains(p.Errors, e => e.StartsWith("linha 4:", StringComparison.Ordinal) && e.Contains("não declarada", StringComparison.Ordinal));
        Assert.Contains(p.Errors, e => e.StartsWith("linha 5:", StringComparison.Ordinal) && e.Contains("unidade", StringComparison.Ordinal));
        Assert.Contains(p.Errors, e => e.StartsWith("linha 5:", StringComparison.Ordinal) && e.Contains("sem 'fim'", StringComparison.Ordinal));
        Assert.Contains(p.Errors, e => e.StartsWith("linha 7:", StringComparison.Ordinal) && e.Contains("antes do primeiro", StringComparison.Ordinal));
        Assert.Contains(p.Errors, e => e.Contains("personagem", StringComparison.Ordinal));
        Assert.True(AiCompiler.Compile("").Ok);
    }

    [Fact]
    public void RandomIsTheSameSequenceAsThePs1()
    {
        AiProgram p = AiCompiler.Compile("personagem \"R\"\nvar r = 0\nestado s\n  r = aleatorio(100)\n");
        var m = new AiMemory();
        var seq = new List<int>();
        for (int i = 0; i < 4; i++)
        {
            AiCompiler.Tick(p, m, Sense(1), out _);
            seq.Add(m.Vars[0]);
        }
        // o mesmo gerador do ai_vm.c: r = r * 1103515245 + 12345 (começa em 12345), (r >> 16) % n
        uint r = 12345;
        var expected = new List<int>();
        for (int i = 0; i < 4; i++)
        {
            r = unchecked(r * 1103515245u + 12345u);
            expected.Add((int)((r >> 16) % 100));
        }
        Assert.Equal(expected, seq);
    }

    [Fact]
    public void TheExampleDogScriptCompilesAndTheCheckVisitsEveryState()
    {
        List<AiProgram> progs = AiCompiler.CompileProject(_project);
        AiProgram dog = Assert.Single(progs);
        Assert.True(dog.Ok, string.Join("; ", dog.Errors));
        Assert.Equal("Cão monstro", dog.Character);
        Assert.Contains("Cão monstro", AiCompiler.CharacterNames(_project));
        var trace = AiCompiler.RunCheck(dog, AiCompiler.CheckSenses());
        Assert.Equal(dog.States.Count, trace.Select(t => t.State).Distinct().Count()); // o AIVMTEST passa por todos os estados
        Assert.Contains(trace, t => t.It.Attack == 1);
        Assert.Contains(trace, t => t.It.Move == 2);
        Assert.Empty(AiCompiler.BuildProject(_project));
        string c = File.ReadAllText(Path.Combine(_project, "src", "ai_data.c"));
        Assert.Contains("const uint32_t g_AiProgramCount = 1;", c, StringComparison.Ordinal);
        Assert.Contains("\"C\\303\\243o monstro\"", c, StringComparison.Ordinal);
        Assert.Contains("const AiCheckStep g_AiCheckExpect[48]", c, StringComparison.Ordinal);
        Assert.True(AiCompiler.Compile(AiCompiler.Template("Cão monstro")).Ok); // o modelo do Studio compila
        // script de um personagem que não existe no projeto: o build acusa
        File.WriteAllText(Path.Combine(_project, AiCompiler.Folder, "fantasma.ps1ia"), "personagem \"Fantasma\"\nestado a\n  parar\n");
        Assert.Contains(AiCompiler.BuildProject(_project), e => e.Contains("\"Fantasma\" não existe", StringComparison.Ordinal));
    }

    [Fact]
    public void TheCheckHasTheExpectedOfEveryProgram()
    {
        // DT-405: com dois scripts, o esperado do AIVMTEST tem um bloco por programa (o 2º começa em g_AiCheckCount)
        string other = AiCompiler.CharacterNames(_project).First(n => n != "Cão monstro");
        File.WriteAllText(Path.Combine(_project, AiCompiler.Folder, "outro.ps1ia"), AiCompiler.Template(other));
        Assert.Empty(AiCompiler.BuildProject(_project));
        List<AiProgram> progs = AiCompiler.CompileProject(_project);
        Assert.Equal(2, progs.Count);
        AiSense[] senses = AiCompiler.CheckSenses();
        string c = File.ReadAllText(Path.Combine(_project, "src", "ai_data.c"));
        Assert.Contains("const uint32_t g_AiProgramCount = 2;", c, StringComparison.Ordinal);
        Assert.Contains($"const uint32_t g_AiCheckCount = {senses.Length};", c, StringComparison.Ordinal);
        Assert.Contains($"const AiCheckStep g_AiCheckExpect[{2 * senses.Length}]", c, StringComparison.Ordinal);
        // as linhas do esperado: as do 1º programa e depois as do 2º, na ordem do ai_data.c
        string[] linhas = c[c.IndexOf("g_AiCheckExpect[", StringComparison.Ordinal)..].Split('\n').Skip(1).Take(2 * senses.Length).Select(l => l.Trim()).ToArray();
        var esperado = progs.SelectMany(p => AiCompiler.RunCheck(p, senses))
            .Select(x => $"{{ {x.State}, {x.It.Move}, {x.It.Run}, {x.It.Look}, {x.It.Attack}, {x.It.Turn}, {x.It.Anim}, {x.It.Sound}, {x.It.Signal}, {x.It.Alert}, {x.It.Stalk}, {x.It.Slots} }},").ToArray();
        Assert.Equal(esperado, linhas);
    }

    [AvaloniaFact]
    public void StudioTabEditsSavesAndSimulates()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Contains("Cão monstro", w.AiCharacters);
        w.SelectAiCharacter("Cão monstro");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Contains("estado fugir", w.AiEditorText, StringComparison.Ordinal);
        Assert.False(w.SaveAiScript("personagem \"Cão monstro\"\nestado a\n  voar\n"));
        Assert.Contains("linha 3", w.AiStatusText, StringComparison.Ordinal);
        Assert.False(w.SaveAiScript("personagem \"Corvo\"\nestado a\n  parar\n")); // o script é de outro personagem
        Assert.True(w.SaveAiScript(AiCompiler.Template("Cão monstro")));
        Assert.Contains("2 estado(s)", w.AiStatusText, StringComparison.Ordinal);
        w.SetAiSense(2, 0, sees: true, 50, 50);
        Assert.Contains("vigiar → perseguir", w.StepAiSimulation(), StringComparison.Ordinal);
        Assert.Contains("anda para o jogador", w.StepAiSimulation(), StringComparison.Ordinal);
        w.SetAiSense(1, 0, sees: true, 50, 50);
        Assert.Contains("ATACA", w.StepAiSimulation(), StringComparison.Ordinal);

        // MVVM (T11.2): a tela é a AiPanel; o texto digitado e os botões dela gravam e simulam
        MainWindow.AbrirAba(w.FindControl<TabItem>("AiTab"));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var panel = w.GetLogicalDescendants().OfType<Ps1Engine.Studio.Views.AiPanel>().Distinct().Single();
        Assert.Same(w.AiVm, panel.DataContext);
        Control Named(string n) => panel.GetLogicalDescendants().OfType<Control>().Distinct().Single(x => x.Name == n);
        ((TextBox)Named("AiScriptBox")).Text = "personagem \"Cão monstro\"\nestado parado\n  parar\n";
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var save = (Button)Named("AiSaveButton");
        save.Command!.Execute(null);
        Assert.Contains("1 estado(s) (parado)", w.AiStatusText, StringComparison.Ordinal);
        Assert.Contains("estado parado", File.ReadAllText(AiCompiler.PathFor(_project, "Cão monstro")), StringComparison.Ordinal);
        ((Button)Named("AiStepButton")).Command!.Execute(null);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Contains("movimento: parado", ((TextBlock)Named("AiSimText")).Text, StringComparison.Ordinal);
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "ia_aba.png"));
        w.Close();
    }

    [Fact]
    public void ViewModelWorksWithoutAWindow()
    {
        var vm = new Ps1Engine.Studio.ViewModels.AiScriptViewModel(() => _project);
        Assert.Contains("Cão monstro", vm.Characters);
        vm.SelectedCharacter = "Cão monstro";
        vm.UseTemplateCommand.Execute(null);
        Assert.Contains("personagem \"Cão monstro\"", vm.Script, StringComparison.Ordinal);
        vm.SaveCommand.Execute(null);
        Assert.True(File.Exists(AiCompiler.PathFor(_project, "Cão monstro")));
        vm.Dist = 2;
        Assert.Contains("vigiar → perseguir", vm.Step(), StringComparison.Ordinal);
        vm.RemoveCommand.Execute(null);
        Assert.False(File.Exists(AiCompiler.PathFor(_project, "Cão monstro")));
        Assert.Contains("ainda não tem script", vm.Status, StringComparison.Ordinal);
    }

    /// <summary>E3 (04/12): as vagas de ataque: "vagas_ataque N" vai para a intenção, "vaga" lê o sentido e quem não
    /// tem a vaga rodeia o jogador (movimento 5) em vez de atacar.</summary>
    [Fact]
    public void AttackSlotsCompileAndDecideWhoRoundsThePlayer()
    {
        AiProgram p = AiCompiler.Compile("personagem \"X\"\nestado lutar\n  vagas_ataque 2\n  se vaga\n    atacar\n  senao\n    rodear_jogador correndo\n  fim\n");
        Assert.True(p.Ok, string.Join("; ", p.Errors));
        var mem = new AiMemory();
        AiCompiler.Tick(p, mem, new AiSense { Slot = 1 }, out AiIntent com);
        Assert.Equal((2, 1, 0), (com.Slots, com.Attack, com.Move));
        AiCompiler.Tick(p, mem, new AiSense { Slot = 0 }, out AiIntent sem);
        Assert.Equal((2, 0, 5, 1), (sem.Slots, sem.Attack, sem.Move, sem.Run));
    }
}
