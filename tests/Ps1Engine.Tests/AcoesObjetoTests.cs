using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Ps1Engine.Core.Input;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Scripting;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>A ação do modelo clicado: o cadeado vira script que compila, a porta leva o modelo e o painel grava na sala.</summary>
public sealed class AcoesObjetoTests
{
    private static WorldInteractionDef Cadeado(params byte[] chaves) => new()
    {
        Kind = InteractionKind.Cadeado, Lines = ["CADEADO"], Chaves = [.. chaves], Libera = 9, TextoFalta = "FALTA", TextoAbriu = "ABRIU",
    };

    private static WorldFile Mundo(WorldInteractionDef c) => new() { Rooms = [new WorldRoomDef { Id = 2, Interactions = [new WorldInteractionDef { Lines = ["OI"] }, c] }] };

    [Theory]
    [InlineData(new byte[] { 1 })]
    [InlineData(new byte[] { 1, 2, 3, 4 })]
    public void OCadeadoViraScriptQueCompila(byte[] chaves)
    {
        WorldInteractionDef c = Cadeado(chaves);
        c.GastaChaves = true;
        c.LigaFlag = 7;
        string src = AcoesObjeto.GerarScript(Mundo(c));
        Assert.Contains("quando interagir 2 2", src, StringComparison.Ordinal); // a 2ª interação da sala 2
        foreach (byte k in chaves)
        {
            Assert.Contains($"se_item {k}\n", src, StringComparison.Ordinal);
            Assert.Contains($"tirar_item {k}\n", src, StringComparison.Ordinal);
        }
        CompiledScript s = ScriptCompiler.Compile(src);
        Assert.True(s.Ok, string.Join("; ", s.Errors));
        Assert.Contains((2u, (byte)9), ScriptCompiler.ItensDados(src)); // o item liberado conta para a porta alcançável
    }

    [Fact]
    public void SemCadeadoNaoGeraNada() => Assert.Equal("", AcoesObjeto.GerarScript(new WorldFile { Rooms = [new WorldRoomDef { Interactions = [new WorldInteractionDef()] }] }));

    [Fact]
    public void CadeadoErradoERecusado()
    {
        Assert.Contains(Cadeado().Validate(), p => p.Contains("chaves", StringComparison.Ordinal));
        Assert.Contains(Cadeado(1, 1).Validate(), p => p.Contains("repetida", StringComparison.Ordinal));
        Assert.Contains(Cadeado(9).Validate(), p => p.Contains("libera", StringComparison.Ordinal));
        Assert.Contains(Cadeado(1, 2, 3, 4, 5).Validate(), p => p.Contains("chaves", StringComparison.Ordinal));
        WorldInteractionDef aspas = Cadeado(1);
        aspas.TextoAbriu = "A\"B";
        Assert.Contains(aspas.Validate(), p => p.Contains("abrir", StringComparison.Ordinal));
        Assert.Empty(Cadeado(1).Validate());
    }

    [Fact]
    public void ONumeroDeItemLivreNaoPegaOQueOCadeadoUsa()
    {
        Assert.Equal(1, AcoesObjeto.ItemLivre([]));
        Assert.Equal(4, AcoesObjeto.ItemLivre([Cadeado(1, 2), new WorldInteractionDef { Kind = InteractionKind.Item, ItemId = 3 }, new WorldInteractionDef { Kind = InteractionKind.Cadeado, Libera = 5, Chaves = [6] }]));
    }

    [Fact]
    public void TrocarOBotaoNaoDeixaDoisNoMesmo()
    {
        ControlsFile f = ControlsFile.Defaults();
        Assert.Equal(["XIS"], f.Bindings["ATIRAR"]);
        AcoesObjeto.InteragirCom(f, "XIS");
        Assert.Equal(["XIS"], f.Bindings["INTERAGIR"]);
        Assert.Equal(["QUADRADO"], f.Bindings["ATIRAR"]); // quem usava o X fica com o antigo
        Assert.Empty(GameControls.Check(f).Errors);
    }

    [Fact]
    public void ADobradicaFicaNaBordaMaisCompridaSemMoverAPorta()
    {
        var m = new SceneMesh();
        m.Positions.AddRange([new Vector3(-0.5f, -2, -0.05f), new Vector3(0.5f, -2, -0.05f), new Vector3(0.5f, 0, 0.05f), new Vector3(-0.5f, 0, 0.05f)]);
        var (malha, d) = AcoesObjeto.DobradicaLocal(m);
        Assert.Equal(new Vector3(-0.5f, 0, 0), d);
        Assert.Equal(0f, malha.Positions.Min(p => p.X));
        Assert.Equal(1f, malha.Positions.Max(p => p.X));
        Assert.Equal(new Vector3(0.5f, -2, -0.05f), malha.Positions[0] with { X = 0.5f }); // só desloca
        for (int i = 0; i < 4; i++) Assert.Equal(m.Positions[i], malha.Positions[i] + d);
    }

    [Theory]
    [InlineData(32f, 1f, 60, "destino")]
    [InlineData(1f, 17f, 60, "arco")]
    [InlineData(1f, -1f, 60, "arco")]
    [InlineData(1f, 1f, 9, "quadros")]
    [InlineData(1f, 1f, 601, "quadros")]
    public void ATravessiaForaDoLimiteERecusada(float x, float arco, int quadros, string palavra)
    {
        var t = new WorldInteractionDef { Kind = InteractionKind.Travessia, Lines = ["GANCHO"], Destino = [x, 0, 0], Arco = arco, Quadros = quadros };
        Assert.Contains(t.Validate(), p => p.Contains(palavra, StringComparison.Ordinal));
    }

    [Fact]
    public void ATravessiaCertaPassaEVaiParaOConsole()
    {
        var t = new WorldInteractionDef { Kind = InteractionKind.Travessia, Min = [0, -2, 0], Max = [1, 0, 1], Lines = ["GANCHO"], Destino = [4, -2, 8], Arco = 1, Quadros = 60 };
        Assert.Empty(t.Validate());
        WorldInteractionDef c = t.Clone();
        c.Destino[0] = 9;
        Assert.Equal(4f, t.Destino[0]); // a cópia não divide o destino
        var e = new RoomInteractionExport([0, 0, 0], [1, 1, 1], 5, 0, ["GANCHO"]) { Destino = [4096, -2048, 8192], Arco = 1024, Quadros = 60 };
        Assert.Equal(5, e.Kind);
    }

    [Fact]
    public void ACodegenLevaAPortaEOEstilo()
    {
        var link = new RoomGraphLink(1, 2, 1) { DoorHash = 1234u, DoorDegrees = -90, RequiresItem = 3, LockedText = "X", LinkOffset = [0, 0, 0], Opening = new int[12] };
        Assert.Equal(1234u, link.DoorHash);
        var it = new RoomInteractionExport([0, 0, 0], [1, 1, 1], 0, 0, ["OI"]) { Style = 2 };
        Assert.Equal(2, it.Style);
        var p = new List<string>();
        Assert.Equal(0, AcoesObjeto.IndiceDoEstilo(Path.GetTempPath(), "", p));
        Assert.Empty(p);
        Assert.Equal(0, AcoesObjeto.IndiceDoEstilo(Path.GetTempPath(), "Não existe", p));
        Assert.Contains(p, x => x.Contains("Não existe", StringComparison.Ordinal));
    }
}

/// <summary>O painel 🎯 na janela de verdade, sem tela e sem abrir o jogo.</summary>
[Collection("Studio")]
public sealed class AcaoObjetoUiTests : IDisposable
{
    private readonly string _root;
    private readonly string _project;
    private readonly string _oldCwd;

    public AcaoObjetoUiTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        _root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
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
    public void ClicarNoModeloEEscolherAAcaoGravaNaSala()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var combo = w.FindControl<ComboBox>("VpRoomCombo")!;
        combo.SelectedIndex = (combo.ItemsSource as IEnumerable<string>)!.ToList().IndexOf("Sala 3: Rua");
        Dispatcher.UIThread.RunJobs();
        SceneObject poste = w.Scene.Objects.First(o => o.Name.StartsWith("Poste", StringComparison.Ordinal));
        w.Scene.SelectOnly(poste.Id);
        var p = w.AbrirAcaoObjeto();
        Dispatcher.UIThread.RunJobs();
        WorldRoomDef Sala() => w.WorldFromGraph().Rooms.Single(r => r.Id == 3);
        int antes = Sala().Interactions.Count;

        // a mensagem
        p._acao.SelectedIndex = 0;
        p._l1.Text = "NÃO POSSO ME DISTRAIR.";
        p.Aplicar();
        Assert.Contains("✔", p._mensagem.Text, StringComparison.Ordinal);
        WorldInteractionDef msg = Sala().Interactions[antes];
        Assert.Equal("NÃO POSSO ME DISTRAIR.", msg.Lines[0]);
        Assert.True(msg.Max[0] > msg.Min[0]);

        // a porta: vira entidade, leva o modelo e abre com a animação
        p._acao.SelectedIndex = 2;
        p._destino.SelectedIndex = 0;
        p._cz.Value = 1.5m;
        p._graus.Value = -90;
        p.Aplicar();
        Assert.Contains("✔", p._mensagem.Text, StringComparison.Ordinal);
        WorldPortalDef porta = w.WorldFromGraph().Portals.Single(x => x.From == 3 && x.PortaObjeto == poste.Name);
        Assert.Equal((1u, -90, 1.5f), (porta.Transition, porta.PortaGraus, porta.Spawn[2]));
        Assert.Equal(ObjectKind.Entity, w.Scene.Find(poste.Id)!.Kind);

        // o cadeado com 2 chaves destranca essa porta e o script compila
        p._acao.SelectedIndex = 3;
        p._chaves.Text = "14 15";
        p._portaTrancada.SelectedIndex = p._destino.SelectedIndex + 1;
        p.Aplicar();
        Assert.Contains("✔", p._mensagem.Text, StringComparison.Ordinal);
        WorldFile mundo = w.WorldFromGraph();
        WorldInteractionDef cad = mundo.Rooms.Single(r => r.Id == 3).Interactions.Last();
        Assert.Equal(InteractionKind.Cadeado, cad.Kind);
        Assert.Equal(cad.Libera, mundo.Portals.Single(x => x.PortaObjeto == poste.Name).RequiresItem);
        CompiledScript s = ScriptCompiler.Compile(AcoesObjeto.GerarScript(mundo));
        Assert.True(s.Ok, string.Join("; ", s.Errors));

        // chave inválida não entra
        int n = mundo.Rooms.Single(r => r.Id == 3).Interactions.Count;
        p._chaves.Text = "abc";
        p.Aplicar();
        Assert.Contains("✖", p._mensagem.Text, StringComparison.Ordinal);
        Assert.Equal(n, Sala().Interactions.Count);

        // o número que o cadeado libera não vira item (abriria a porta sem as chaves)
        Assert.Contains("cadeado", w.AcaoItem("CHAVE FALSA", cad.Libera), StringComparison.Ordinal);

        // tirar o cadeado destranca a porta; tirar a porta do painel só solta o modelo, a ligação entre as salas fica
        w.AcoesDaSala().Single(i => i.Texto.StartsWith("Cadeado", StringComparison.Ordinal)).Tirar();
        WorldPortalDef depois = w.WorldFromGraph().Portals.Single(x => x.PortaObjeto == poste.Name);
        Assert.Equal(0, depois.RequiresItem);
        w.AcoesDaSala().Single(i => i.Texto.StartsWith("Modelo", StringComparison.Ordinal)).Tirar();
        Assert.Contains(w.WorldFromGraph().Portals, x => x.From == depois.From && x.To == depois.To && x.PortaObjeto.Length == 0);

        // o gancho: o destino sai do pé do modelo, e o voo fica gravado na sala
        p._acao.SelectedIndex = 4;
        p._gx.Value = 3;
        p._gy.Value = 0;
        p._gz.Value = 6;
        p._arco.Value = 2;
        p._quadros.Value = 90;
        p.Aplicar();
        Assert.Contains("✔", p._mensagem.Text, StringComparison.Ordinal);
        WorldInteractionDef voo = Sala().Interactions.Last();
        Assert.Equal((InteractionKind.Travessia, 3f, 6f, 2f, 90, 0u), (voo.Kind, voo.Destino[0], voo.Destino[2], voo.Arco, voo.Quadros, voo.SalaDestino));
        Assert.NotNull(w.PeDoObjetoAtivo());

        string? fotos = Environment.GetEnvironmentVariable("VP_SHOTS");
        if (fotos != null)
        {
            p._acao.SelectedIndex = 3;
            p._acao.SelectedIndex = 4;
            Dispatcher.UIThread.RunJobs();
            using var img = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w);
            img?.Save(Path.Combine(fotos, "acao.png"));
        }
        w.Close();
    }
}
