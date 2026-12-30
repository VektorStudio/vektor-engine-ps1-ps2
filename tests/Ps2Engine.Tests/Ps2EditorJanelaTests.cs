using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using EngineTests.Comum;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A aba 🧍 Editor de personagem na janela do PS2 (item 53): fica em 🧱 Modelos 3D, os destinos são o jogador e os atores
/// do PS2, tocar no corpo no Viewport (um clique de verdade) escolhe a parte, a conversa da malha (o executor falso no
/// lugar do Qwen) mostra a lista antes de aplicar e o "Gravar" põe um ator com as paletas por faixa no atores.json.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2EditorJanelaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2editor_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2EditorJanelaTests() => Directory.CreateDirectory(_dir);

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

    [AvaloniaFact]
    public async Task ThePs2TabPicksAPartByClickTalksAndSavesAnActorWithPalettes()
    {
        var x = new IaExecutorFalso { RespostaTexto = """{"operacoes":[{"op":"escalar","alvo":"Cabeça","valor":1.1}]}""" };
        string p = Ps2Projeto.Criar(_f, _dir, "JogoEditor");
        var w = new Ps2Window(p, _f) { Width = 1400, Height = 900 };
        w.Show();
        w.FindControl<TabItem>("AbaModelos")!.IsSelected = true;
        w.FindControl<TabItem>("AbaEditorPersonagem")!.IsSelected = true;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        EditorPersonagemPanel painel = w.GetLogicalDescendants().OfType<EditorPersonagemPanel>().Distinct().Single();
        Assert.Same(w.EditorVm, painel.DataContext);
        Assert.Equal(["Jogador do PS2", "Ator do PS2 (inimigo ou NPC)"], w.EditorVm!.Destinos);
        // a conversa com as IAs falsas (o executor de verdade chamaria o Qwen): o mesmo ViewModel da janela, com o falso
        var vm = new EditorPersonagemViewModel(new EditorPersonagemActions
        {
            Projeto = () => p,
            Ps2 = true,
            Conversa = () => new Ps1Engine.Core.Producao.Editor.ConversaEditor(
                new IaFerramentas(Path.Combine(Path.GetTempPath(), "ia_falsa"), Path.Combine(Path.GetTempPath(), "ia_falsa_workers")), x),
        });
        painel.DataContext = vm;
        Assert.True(painel.Viewport!.EixosPs2);
        vm.DemoCommand.Execute(null);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame();

        // um clique de verdade no meio do Viewport: o corpo do personagem (a câmera enquadra o personagem inteiro)
        Viewport3DControl v = painel.Viewport;
        Point meio = v.TranslatePoint(new Point(v.Bounds.Width / 2, v.Bounds.Height / 2), w)!.Value;
        w.MouseDown(meio, Avalonia.Input.MouseButton.Left);
        w.MouseUp(meio, Avalonia.Input.MouseButton.Left);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.StartsWith("Parte escolhida:", vm.Status, StringComparison.Ordinal);
        Assert.NotNull(vm.Alvo);

        // a conversa da malha: a lista aparece antes; aplicar entra no histórico
        vm.AlvoIndex = vm.Alvos.IndexOf("Cabeça");
        vm.Pedido = "cabeça um pouco maior"; // o intérprete próprio entende ("um pouco" + "maior")
        await vm.PedirMalhaCommand.ExecuteAsync(null);
        Assert.Equal(["• Escalar Cabeça para 108%"], vm.OpsPropostas);
        vm.Pedido = "como a de um alienígena"; // sem palavra conhecida: a IA (o executor falso)
        await vm.PedirMalhaCommand.ExecuteAsync(null);
        Assert.Equal(["• Escalar Cabeça para 110%"], vm.OpsPropostas);
        Assert.Contains(x.Chamadas, c => Path.GetFileName(c.Programa).StartsWith("llama", StringComparison.Ordinal));
        Assert.True(vm.TemProposta);
        int passos = vm.Passos.Count;
        vm.AplicarCommand.Execute(null);
        Assert.Equal(passos + 1, vm.Passos.Count);
        Assert.False(vm.TemProposta);

        // DT-126: a altura no jogo pelo campo da janela (1,20 m) e o botão Aplicar
        NumericUpDown alturaBox = painel.FindControl<NumericUpDown>("EditorAlturaBox")!;
        Assert.Equal(1.75, (double)alturaBox.Value!.Value, 2);
        alturaBox.Value = 1.2m;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        painel.FindControl<Button>("EditorAlturaButton")!.Command!.Execute(null);
        Assert.Equal("Feito: altura 1.20 m.", vm.Status);

        // gravar como ator com 2 variações de cor
        vm.DestinoIndex = 1;
        vm.NomeAtor = "morador";
        vm.CoresN = 2;
        vm.GravarCommand.Execute(null);
        Assert.StartsWith("No PS2:", vm.Status, StringComparison.Ordinal);
        AtorDef ator = Assert.Single(Ps2Atores.Ler(p), a => a.Nome == "morador");
        Ps2PersonagemDados? d = Ps2Personagem.Ler(Path.Combine(p, ator.Fonte), []);
        Assert.NotNull(d);
        Assert.Equal(3, d!.Paletas!.Count);
        Assert.True(d.Pos.Count / 3 <= IaHumano.MaxTriangulosAtor);
        // o .glb leva a altura da edição e a mandíbula (DT-126 e DT-180): o corpo tem 1,20 m e a altura do .glb é a do
        // personagem inteiro (o cabelo e as peças presas podem passar um pouco do corpo); no jogo o ator fica do tamanho do
        // .glb, então o corpo continua com 1,20 m
        float doGlb = Ps2Personagem.AlturaDoGlb(Path.Combine(p, ator.Fonte))!.Value;
        Assert.InRange(doGlb, 1.2f, 1.25f);
        Assert.Equal(doGlb, Ps2BocaAlturaTests.AlturaNoJogo(Ps2Personagem.LerAtor(Path.Combine(p, ator.Fonte), [])!), 2);
        Assert.Contains("Mandíbula", d.NomesOssos!);
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "editor_personagem_ps2.png"));
        w.Close();
    }

    /// <summary>
    /// DT-235: um objeto da Produção IA arrastado da lista e solto (o arrastar de verdade do Avalonia, com o formato do
    /// objeto) em cima da mão esquerda do personagem no Viewport cai no encaixe "MãoE"; solto no vazio, nada muda.
    /// </summary>
    /// <summary>
    /// PA1: o "📂 Abrir arquivo…" abre um .glb com esqueleto para editar (o do próprio editor: o demo gravado para o PS2),
    /// com os ossos, os clipes e a mesma pose no jogo depois de gravar de novo; um arquivo sem esqueleto avisa e vai para
    /// 📦 Modelos.
    /// </summary>
    [AvaloniaFact]
    public void OpenFileEditsASkinnedGlbAndSendsAStaticModelToModels()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoAbrirArquivo");
        var w = new Ps2Window(p, _f) { Width = 1400, Height = 900 };
        w.Show();
        w.FindControl<TabItem>("AbaModelos")!.IsSelected = true;
        w.FindControl<TabItem>("AbaEditorPersonagem")!.IsSelected = true;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(w.FindControl<Button>("EditorAbrirArquivoButton") is { IsVisible: true } || w.GetLogicalDescendants().OfType<Button>().Any(b => b.Name == "EditorAbrirArquivoButton" && b.IsVisible));
        EditorPersonagemViewModel vm = w.EditorVm!;

        // o .glb de origem: o demo do editor gravado para o PS2 (com esqueleto, pesos e clipes)
        var (r, _) = Ps1Engine.Core.Producao.Editor.ConstrucaoConsole.Ps2(Ps1Engine.Core.Producao.Editor.EditorDemo.Heroi());
        string glb = Path.Combine(_dir, "heroi_fora.glb");
        File.WriteAllBytes(glb, r.Glb);
        Assert.True(vm.AbrirArquivo(glb), vm.Status);
        Assert.StartsWith("Aberto: heroi_fora", vm.Status, StringComparison.Ordinal);
        var ed = vm.Atual!;
        var antes = Ps2Personagem.Ler(glb, [])!;
        Assert.Equal(antes.NOssos, ed.Rig.Ossos.Length);
        Assert.Equal(antes.Clipes.Count, ed.Rig.Clipes.Count);
        for (int b = 0; b < ed.Rig.Ossos.Length; b++) Assert.True(ed.Rig.Ossos[b].Pai < b, $"o osso {ed.Rig.Ossos[b].Nome} vem antes do pai");
        Assert.True(vm.Previa.Objects.Count > 0);

        // gravar de novo: a pose de um quadro do meio de um clipe fica no mesmo lugar (a caixa dos vértices, até 2 cm)
        var (r2, _) = Ps1Engine.Core.Producao.Editor.ConstrucaoConsole.Ps2(ed);
        string glb2 = Path.Combine(_dir, "heroi_de_novo.glb");
        File.WriteAllBytes(glb2, r2.Glb);
        var depois = Ps2Personagem.Ler(glb2, [])!;
        int c = antes.Clipes.FindIndex(x => x.Quadros.Count > 10);
        Assert.True(c >= 0);
        int c2 = depois.Clipes.FindIndex(x => x.Nome == antes.Clipes[c].Nome);
        Assert.True(c2 >= 0);
        (System.Numerics.Vector3 Mn, System.Numerics.Vector3 Mx) Caixa(Ps2PersonagemDados d, int ci)
        {
            var mn = new System.Numerics.Vector3(float.MaxValue);
            var mx = new System.Numerics.Vector3(float.MinValue);
            for (int v = 0; v < d.Pos.Count; v++)
            {
                var q = Ps2Personagem.PosicaoNoJogo(d, ci, 10, v);
                mn = System.Numerics.Vector3.Min(mn, q);
                mx = System.Numerics.Vector3.Max(mx, q);
            }
            return (mn, mx);
        }
        var (a0, a1) = Caixa(antes, c);
        var (b0, b1) = Caixa(depois, c2);
        Assert.True(System.Numerics.Vector3.Distance(a0, b0) < 0.02f && System.Numerics.Vector3.Distance(a1, b1) < 0.02f, $"{a0} {a1} x {b0} {b1}");

        // sem esqueleto: avisa e leva para 📦 Modelos
        string obj = Path.Combine(_dir, "caixa.obj");
        File.WriteAllLines(obj, ["v 0 0 0", "v 1 0 0", "v 0 1 0", "f 1 2 3"]);
        Assert.False(vm.AbrirArquivo(obj));
        Assert.Contains("📦 Modelos", vm.Status, StringComparison.Ordinal);
        Assert.True(w.FindControl<TabItem>("AbaListaModelos")!.IsSelected);
        w.Close();
    }

    [AvaloniaFact]
    public void AnAiObjectDroppedOnTheHandGoesToTheNearestSocket()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoArrastar");
        string d = Path.Combine(IaOrquestrador.PastaIa(p), "lanterna");
        Directory.CreateDirectory(d);
        File.WriteAllLines(Path.Combine(d, "malha.obj"), ["v -0.05 0 -0.05", "v 0.05 0 -0.05", "v 0.05 0 0.05", "v -0.05 0 0.05", "v 0 -0.2 0",
            "f 1 2 5", "f 2 3 5", "f 3 4 5", "f 4 1 5", "f 1 3 2", "f 1 4 3"]);
        new IaObjeto { Pasta = "lanterna", Nome = "lanterna", Malha = "malha.obj", Faces = 6 }.Save(d);
        var w = new Ps2Window(p, _f) { Width = 1400, Height = 900 };
        w.Show();
        w.FindControl<TabItem>("AbaModelos")!.IsSelected = true;
        w.FindControl<TabItem>("AbaEditorPersonagem")!.IsSelected = true;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        EditorPersonagemPanel painel = w.GetLogicalDescendants().OfType<EditorPersonagemPanel>().Distinct().Single();
        EditorPersonagemViewModel vm = w.EditorVm!;
        vm.RecarregarCommand.Execute(null);
        vm.DemoCommand.Execute(null);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Contains("lanterna", vm.Objetos);
        ListBox lista = painel.FindControl<ListBox>("EditorObjetosArrastar")!;
        Assert.Contains("lanterna", lista.ItemsSource!.Cast<string>());
        w.CaptureRenderedFrame();
        Viewport3DControl v = painel.Viewport!;
        int antes = vm.Pecas.Count;

        // solto no canto do Viewport (o vazio): nada muda
        var dados = new Avalonia.Input.DataObject();
        dados.Set(Viewport3DControl.FormatoObjetoIa, "lanterna");
        Point canto = v.TranslatePoint(new Point(3, 3), w)!.Value;
        w.DragDrop(canto, Avalonia.Input.Raw.RawDragEventType.DragEnter, dados, Avalonia.Input.DragDropEffects.Copy);
        w.DragDrop(canto, Avalonia.Input.Raw.RawDragEventType.Drop, dados, Avalonia.Input.DragDropEffects.Copy);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(antes, vm.Pecas.Count);

        // solto em cima da mão esquerda (a marca do encaixe levada para a tela pela câmera do Viewport)
        var (mao, _) = vm.MarcasEncaixe.First(m => m.Nome == "MãoE");
        var sp = v.Camera.Project(mao, (float)v.Bounds.Width, (float)v.Bounds.Height);
        Assert.True(sp.Visible);
        Point alvo = new(sp.X, sp.Y);
        Assert.NotNull(v.PontoNaCena(alvo));
        Point naJanela = v.TranslatePoint(alvo, w)!.Value;
        w.DragDrop(naJanela, Avalonia.Input.Raw.RawDragEventType.DragEnter, dados, Avalonia.Input.DragDropEffects.Copy);
        w.DragDrop(naJanela, Avalonia.Input.Raw.RawDragEventType.Drop, dados, Avalonia.Input.DragDropEffects.Copy);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(antes + 1, vm.Pecas.Count);
        Assert.Contains(vm.Pecas, x => x.Nome == "lanterna" && x.Encaixe == "MãoE");
        Assert.Equal("Feito: prender lanterna em MãoE.", vm.Status);
        w.Close();
    }
}
