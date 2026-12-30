using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O Studio com as duas plataformas (DT-87 e DT-93): a tela inicial lembra o último projeto de cada uma e abre a janela
/// certa, o "Novo" separa PS1 e PS2 (o 2D apagado até a documentação), e a janela de PS2 grava o ps2projeto.json, o
/// script e importa os arquivos para as pastas certas.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2StudioTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2studio_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2StudioTests() => Directory.CreateDirectory(_dir);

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

    [Fact]
    public void StartScreenRemembersTheLastProjectOfEachPlatform()
    {
        string ps2 = Ps2Projeto.Criar(_f, _dir, "JogoPs2");
        string ps1 = Path.Combine(_dir, "JogoPs1");
        Directory.CreateDirectory(Path.Combine(ps1, "src"));
        File.WriteAllText(Path.Combine(ps1, "Makefile"), "all:\n");
        Assert.Equal(Plataforma.PS2, StudioInicio.PlataformaDe(ps2));
        Assert.Equal(Plataforma.PS1, StudioInicio.PlataformaDe(ps1));
        Assert.Null(StudioInicio.PlataformaDe(_dir));
        // a escolha vai para a config.ini e volta: o "Continuar" abre o da última plataforma usada
        string ini = Path.Combine(_dir, "config.ini");
        var c = new EngineConfig();
        StudioInicio.Lembrar(c, new ProjetoStudio(Plataforma.PS1, ps1, "JogoPs1"));
        StudioInicio.Lembrar(c, new ProjetoStudio(Plataforma.PS2, ps2, "JogoPs2"));
        c.Save(ini);
        EngineConfig lido = EngineConfig.Load(ini);
        Assert.Equal((ps1, ps2, "PS2"), (lido.LastProjectPath, lido.LastPs2ProjectPath, lido.LastPlatform));
        Assert.Equal(new ProjetoStudio(Plataforma.PS2, Path.GetFullPath(ps2), "JogoPs2"), StudioInicio.Ultimo(lido, _dir));
        lido.LastPlatform = "PS1";
        Assert.Equal(Plataforma.PS1, StudioInicio.Ultimo(lido, _dir)!.Plataforma);
        Assert.True(StudioInicio.Tem2D); // a engine 2D do item 51 (item 46: o 2D liberado na tela de projeto novo)
    }

    [Fact]
    public void StartViewModelOpensChosenProjectAndRefusesBadNames()
    {
        string ps2 = Ps2Projeto.Criar(_f, _dir, "JogoInicio");
        var c = new EngineConfig { LastPs2ProjectPath = ps2, LastPlatform = "PS2" };
        int salvou = 0;
        var vm = new InicioViewModel(_dir, c, _ => salvou++);
        ProjetoStudio? aberto = null;
        vm.Abrir += p => aberto = p;
        Assert.True(vm.TemUltimo);
        vm.ContinuarCommand.Execute(null);
        Assert.Equal(Plataforma.PS2, aberto!.Plataforma);
        Assert.Equal(1, salvou);
        // abrir uma pasta que não é projeto: mensagem, nada abre
        aberto = null;
        vm.AbrirPasta(_dir);
        Assert.Null(aberto);
        Assert.Contains("não é um projeto", vm.Mensagem, StringComparison.Ordinal);
        // o Novo: a plataforma primeiro, depois o nome; nome inválido não cria nada
        vm.NovoCommand.Execute(null);
        Assert.False(vm.PlataformaEscolhida);
        vm.EscolherPlataformaCommand.Execute("PS2");
        Assert.Equal(Plataforma.PS2, vm.Plataforma);
        Assert.False(vm.EhPs1);
        vm.Nome = "nome com espaço/barra";
        vm.CriarCommand.Execute(null);
        Assert.Null(aberto);
        Assert.StartsWith("✖", vm.Mensagem, StringComparison.Ordinal);
    }

    /// <summary>
    /// O PS2EngineStudio (21/10): a tela inicial só do PS2. O último projeto é o último de PS2 (mesmo com um de PS1 aberto
    /// depois), o bloco do PS1 some e o "Novo" já começa no PS2.
    /// </summary>
    [AvaloniaFact]
    public void Ps2EntryShowsOnlyThePs2Side()
    {
        string ps2 = Ps2Projeto.Criar(_f, _dir, "JogoSoPs2");
        var c = new EngineConfig { LastPs2ProjectPath = ps2, LastProjectPath = Path.Combine(_dir, "nao_existe"), LastPlatform = "PS1" };
        var vm = new InicioViewModel(_dir, c, _ => { }, Plataforma.PS2);
        Assert.Equal(Plataforma.PS2, vm.Ultimo!.Plataforma);
        Assert.False(vm.MostraPs1);
        Assert.True(vm.MostraPs2);
        Assert.Equal("Vektor Engine - PS2", vm.Titulo);
        vm.NovoCommand.Execute(null);
        Assert.True(vm.PlataformaEscolhida);
        Assert.Equal(Plataforma.PS2, vm.Plataforma);
        var w = new InicioWindow { DataContext = new InicioViewModel(_dir, c, _ => { }, Plataforma.PS2), Width = 760, Height = 700 };
        w.Show();
        Assert.Equal("Vektor Engine - PS2", w.Title);
        Assert.False(w.FindControl<Button>("BlocoPs1")!.IsVisible);
        Assert.True(w.FindControl<Button>("BlocoPs2")!.IsVisible);
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "ps2_entrada.png"));
        w.Close();
    }

    [AvaloniaFact]
    public void ManualsTabOpensThePdfInTheSystemViewer()
    {
        // o manual do ecossistema está na pasta dos manuais, como PDF de verdade (começa com %PDF)
        IReadOnlyList<string> manuais = Ps2Manuais.Listar(_f.RepoRoot);
        string? eco = manuais.FirstOrDefault(m => Path.GetFileName(m).StartsWith("Manual_Tecnico_Ecossistema", StringComparison.Ordinal));
        Assert.NotNull(eco);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(eco!), 0, 4));
        // a aba lista e o botão pede ao sistema para abrir o .pdf (não um editor): o teste só guarda o pedido
        string p = Ps2Projeto.Criar(_f, _dir, "JogoManuais");
        var w = new Ps2Window(p, _f);
        w.Show();
        Ps2ProjetoViewModel vm = w.Vm!;
        System.Diagnostics.ProcessStartInfo? pedido = null;
        vm.AbrirArquivo = psi => pedido = psi;
        var lista = w.GetLogicalDescendants().OfType<ListBox>().First(x => x.Name == "ManuaisLista");
        Assert.Contains("Manual Tecnico Ecossistema Captura 3D PS2", vm.ManuaisTitulos);
        lista.SelectedIndex = vm.Manuais.IndexOf(eco!);
        vm.AbrirManualCommand.Execute(null);
        Assert.NotNull(pedido);
        Assert.True(pedido!.UseShellExecute);
        Assert.Equal(Path.GetFullPath(eco!), pedido.FileName);
        Assert.StartsWith("✔", vm.Status, StringComparison.Ordinal);
        // o que não é PDF é recusado
        Assert.Throws<ArgumentException>(() => Ps2Manuais.ComoAbrir(Path.Combine(p, "ps2projeto.json")));
        w.Close();
    }

    [AvaloniaFact]
    public void TodosOsViewportsDaJanelaDoPs2MostramOsEixosDoPs2()
    {
        // o gizmo X, Y, Z dizia "Y para baixo (PS1)" na janela do PS2; o jogo de PS2 tem o Y para cima
        string p = Ps2Projeto.Criar(_f, _dir, "JogoEixos");
        var w = new Ps2Window(p, _f);
        w.Show();
        var vistas = w.GetLogicalDescendants().OfType<Ps1Engine.Studio.Viewport3DControl>().ToList();
        Assert.NotEmpty(vistas);
        Assert.All(vistas, v => Assert.True(v.EixosPs2));
        // e nenhuma desenha como o PS1 (a prévia da Produção IA é a mesma aba do PS1 e vinha com a prévia do PS1 ligada)
        Assert.All(vistas, v => Assert.False(v.Ps1Preview));
        Assert.All(vistas, v => Assert.False(v.Dithering));
        Assert.True(new Ps1Engine.Studio.Viewport3DControl().EixosPs2 == false); // o do PS1 continua com o Y para baixo
        w.Close();
    }

    [AvaloniaFact]
    public void Ps2WindowSavesTheProjectAndImportsToTheRightFolders()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoJanela");
        var w = new Ps2Window(p, _f);
        w.Show();
        Ps2ProjetoViewModel vm = w.Vm!;
        Assert.Equal("JogoJanela", vm.Nome);
        var desenho = w.GetLogicalDescendants().OfType<ComboBox>().First(x => x.Name == "DesenhoBox");
        Assert.Equal(0, desenho.SelectedIndex); // VU1, o padrão
        // a tela muda o view model, e o Salvar grava o ps2projeto.json e o script
        desenho.SelectedIndex = 1;
        vm.PersonagemIndex = 1; // o 1º personagem pronto do Studio
        vm.VideoIndex = 1;
        // as opções que a auditoria achou fora da aba (2026-10-16): o recorte, a fonte e os comandos
        var recorte = w.GetLogicalDescendants().OfType<ComboBox>().First(x => x.Name == "RecorteBox");
        Assert.Equal(0, recorte.SelectedIndex); // EE, o padrão
        recorte.SelectedIndex = 1;
        var borda = w.GetLogicalDescendants().OfType<ComboBox>().First(x => x.Name == "SkinNaBordaBox");
        Assert.Equal(0, borda.SelectedIndex); // EE, o padrão (DT-130)
        borda.SelectedIndex = 1;
        int vt = vm.Fontes.IndexOf("VT323 Regular");
        Assert.True(vt >= 0, string.Join(", ", vm.Fontes));
        vm.FonteIndex = vt;
        vm.FonteTamanho = 20;
        vm.Comandos = "Pegar e falar = △ Triângulo\nlinha sem igual\nCorrer = R1";
        vm.Script = "function quadro(n) end\n";
        vm.SalvarCommand.Execute(null);
        Ps2ProjetoInfo info = Ps2Projeto.Info(p)!;
        Assert.Equal(("ee", "theora", Ps1Engine.Core.Scene.CharacterPresets.Names[0]), (info.Desenho, info.Video, info.Personagem));
        Assert.Equal(("vu1", "pacote:vt323/VT323-Regular.ttf", 20), (info.Recorte, info.Fonte, info.FonteTamanho));
        Assert.Equal("vu1", info.SkinNaBorda);
        Assert.Equal(2, info.Comandos.Count);
        Assert.Equal(("△ Triângulo", "R1"), (info.Comandos["Pegar e falar"], info.Comandos["Correr"]));
        Assert.Equal("function quadro(n) end\n", File.ReadAllText(Path.Combine(p, "scripts", "jogo.lua")));
        Assert.Equal("preset:" + Ps1Engine.Core.Scene.CharacterPresets.Names[0], Ps2Personagem.Fonte(p));
        // importar: o .glb com esqueleto pergunta (nada troca o jogador sozinho); escolhido o jogador, vira o personagem
        // (e vale mais que o pronto); o .mid vai para a música
        string glb = Path.Combine(_f.Modelos, "modelo3d", "teste", "personagem_teste.glb");
        Assert.StartsWith("❓", vm.Importar(glb), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(p, "assets", "personagem", "personagem.glb")));
        Assert.StartsWith("✔", vm.Importar(glb, DestinoModelo.Jogador), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(p, "assets", "personagem", "personagem.glb")));
        Assert.Contains("personagem.glb", vm.PersonagemInfo, StringComparison.Ordinal);
        Assert.StartsWith("✔", vm.Importar(Path.Combine(_f.Modelos, "modelo3d", "teste", "musica_teste.mid")), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(p, "assets", "musica", "musica.mid")));
        Assert.StartsWith("✖", vm.Importar(Path.Combine(p, "ps2projeto.json")), StringComparison.Ordinal);
        // ao abrir de novo, a tela lê o que foi gravado
        var vm2 = new Ps2ProjetoViewModel(p, _f);
        Assert.Equal((1, 1, 1), (vm2.DesenhoIndex, vm2.VideoIndex, vm2.PersonagemIndex));
        Assert.Equal((1, vt, 20m), (vm2.RecorteIndex, vm2.FonteIndex, vm2.FonteTamanho));
        Assert.Equal("Pegar e falar = △ Triângulo\nCorrer = R1", vm2.Comandos);
        // a aba 🤖 Produção IA (a auditoria de 2026-10-16): a esteira do Studio com os limites do PS2
        Assert.Contains(w.GetLogicalDescendants().OfType<TabItem>(), t => (t.Header as string) == "🤖 Criar com IA"); // o nome simples, igual ao do PS1 (DSU4, 17/11)
        var ia = w.GetLogicalDescendants().OfType<IaProducaoPanel>().Single();
        Assert.Same(w.IaVm, ia.DataContext);
        Assert.NotNull(w.IaVm);
        // o personagem por IA (malha da IA + esqueleto) só existe no PS2: o tipo aparece, o corpo é um esqueleto pronto e os
        // botões de usar como jogador ou ator ficam na aba Modelagem
        Assert.Equal(Ps1Engine.Core.Producao.IaTipos.Todos.Length, w.IaVm!.Tipos.Count);
        w.IaVm.TipoIndex = (int)Ps1Engine.Core.Producao.IaTipo.PersonagemIa;
        Assert.True(w.IaVm.EhPersonagemIa);
        Assert.True(w.IaVm.MostraMotor);
        Assert.Contains("Humano", w.IaVm.Esqueletos);
        Assert.Contains(ia.GetLogicalDescendants().OfType<Button>(), x => x.Name == "UsarJogadorButton");
        Assert.Contains(ia.GetLogicalDescendants().OfType<Button>(), x => x.Name == "UsarAtorButton");
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "ps2_janela.png"));
        w.Close();
    }

    [AvaloniaFact]
    public void SpawnsTabEditsDragsTurnsAndSavesThePoints()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoSpawns");
        var w = new Ps2Window(p, _f) { Width = 1280, Height = 800 };
        w.Show();
        var painel = w.GetLogicalDescendants().OfType<Ps2SpawnsPanel>().First();
        var svm = (Ps2SpawnsViewModel)painel.DataContext!;
        Assert.Empty(svm.Pontos);
        svm.NovoCommand.Execute(null);
        svm.NovoCommand.Execute(null);
        Assert.Equal(2, svm.Pontos.Count);
        Assert.Equal("inicio", svm.SalaVista);
        SpawnLinha a = svm.Pontos[0], b = svm.Pontos[1];
        a.Nome = "guardas";
        a.Maximo = 2;
        a.Total = 4;
        b.Tipo = "chefe";
        b.Gatilho = "onda";
        b.Depois = "nao_existe";
        Assert.Contains("✖", svm.Validacao, StringComparison.Ordinal);
        b.Depois = "guardas";
        b.Renascer = "uma_vez";
        Assert.DoesNotContain("✖", svm.Validacao, StringComparison.Ordinal);
        Assert.Contains("⚠ os spawns \"uma vez\" sem marca", svm.Validacao, StringComparison.Ordinal);
        // a vista de cima: arrastar o ponto do centro (0, 0) para a direita e girar com a roda
        var aba = w.GetLogicalDescendants().OfType<TabItem>().First(t => Equals(t.Header, "👾 Spawns"));
        w.FindControl<TabItem>("AbaMundo")!.IsSelected = true; // os 👾 Spawns ficam no 🗺 Mundo (as 6 abas de 2026-10-16)
        aba.IsSelected = true; // só a aba aberta está na tela
        w.GetLogicalDescendants().OfType<TabItem>().First(t => t.Name == "AbaVistaCima").IsSelected = true; // (21/10: a vista de cima ao lado do 🌍 Mapa 3D)
        var vista = w.GetLogicalDescendants().OfType<VistaSpawns>().First();
        b.X = 3; // tira o 2º de cima do 1º
        w.CaptureRenderedFrame();
        Avalonia.Point centro = vista.TranslatePoint(new Avalonia.Point(vista.Bounds.Width / 2, vista.Bounds.Height / 2), w)!.Value;
        double m = Math.Min(vista.Bounds.Width, vista.Bounds.Height) / 24; // pixels por metro (24 m visíveis)
        w.MouseDown(centro, Avalonia.Input.MouseButton.Left);
        w.MouseMove(new Avalonia.Point(centro.X - 2 * m, centro.Y - 1 * m));
        w.MouseUp(new Avalonia.Point(centro.X - 2 * m, centro.Y - 1 * m), Avalonia.Input.MouseButton.Left);
        Assert.Same(a, svm.Selecionado);
        Assert.Equal((-2.0, 1.0), (a.X, a.Z));
        w.MouseWheel(new Avalonia.Point(centro.X - 2 * m, centro.Y - 1 * m), new Avalonia.Vector(0, 1));
        Assert.Equal(15.0, a.YawGraus);
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "ps2_spawns.png"));
        svm.SalvarCommand.Execute(null);
        Assert.StartsWith("✔", svm.Status, StringComparison.Ordinal);
        List<PontoSpawn> lidos = Ps2Spawns.Ler(p);
        Assert.Equal(2, lidos.Count);
        Assert.Equal((-2f, 1f, 2, 4), (lidos[0].X, lidos[0].Z, lidos[0].Maximo, lidos[0].Total));
        Assert.Equal(15 * MathF.PI / 180, lidos[0].Yaw, 4);
        Assert.Equal(("chefe", "onda", "guardas", "uma_vez"), (lidos[1].Tipo, lidos[1].Gatilho, lidos[1].Depois, lidos[1].Renascer));
        // o script gerado leva a function spawns_sala
        Assert.Contains("function spawns_sala(sala)", Ps2Spawns.Lua(lidos), StringComparison.Ordinal);
        svm.ApagarCommand.Execute(null);
        Assert.Single(svm.Pontos);
        w.Close();
    }

    [AvaloniaFact]
    public void StartWindowListsProjectsPerPlatformAndAppliesThePs2Options()
    {
        // um projeto de cada plataforma no root de teste (o PS1: o Makefile e o src; o PS2: o ps2projeto.json)
        string ps1 = Path.Combine(_dir, "projects", "JogoUm");
        Directory.CreateDirectory(Path.Combine(ps1, "src"));
        File.WriteAllText(Path.Combine(ps1, "Makefile"), "all:\n");
        Directory.CreateDirectory(Path.Combine(_dir, "projects", "nao_e_projeto"));
        string ps2 = Ps2Projeto.Criar(_f, Path.Combine(_dir, "projects_ps2"), "JogoDois");
        var vm = new InicioViewModel(_dir, new EngineConfig(), _ => { });
        Assert.Equal(["JogoUm"], vm.ProjetosPs1.Select(p => p.Nome));
        Assert.Equal(["JogoDois"], vm.ProjetosPs2.Select(p => p.Nome));
        Assert.All(vm.ProjetosPs2, p => Assert.Equal(Plataforma.PS2, p.Plataforma));
        var w = new InicioWindow { DataContext = vm };
        w.Show();
        ProjetoStudio? aberto = null;
        vm.Abrir += p => aberto = p;
        var botao = w.GetLogicalDescendants().OfType<ItemsControl>().First(x => x.Name == "ListaPs2")
            .GetLogicalDescendants().OfType<Button>().First();
        botao.Command!.Execute(botao.CommandParameter);
        Assert.Equal(Path.GetFullPath(ps2), aberto?.Caminho);
        // as opções do PS2: a tela de 16 bits tira o ps2gl, e o ps2gl tira a tela de 16
        vm.NovoCommand.Execute(null);
        vm.EscolherPlataformaCommand.Execute("PS2");
        vm.DesenhoIndex = 2;
        vm.Tela16 = true;
        Assert.Equal(0, vm.DesenhoIndex);
        vm.DesenhoIndex = 2;
        Assert.False(vm.Tela16);
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "inicio_projetos.png"));
        w.Close();
        // o Core grava as escolhas e recusa a combinação que não vale
        StudioInicio.AplicarOpcoesPs2(ps2, new OpcoesPs2("ee", "16", true));
        Ps2ProjetoInfo info = Ps2Projeto.Info(ps2)!;
        Assert.Equal(("ee", "16", true), (info.Desenho, info.Tela, info.Menu));
        Assert.Throws<ArgumentException>(() => StudioInicio.AplicarOpcoesPs2(ps2, new OpcoesPs2("ps2gl", "16")));
        Assert.Throws<ArgumentException>(() => StudioInicio.Criar(_dir, Plataforma.PS2, "Recusado", false, new OpcoesPs2("gpu")));
        Assert.False(Directory.Exists(Path.Combine(_dir, "projects_ps2", "Recusado")));
    }

    [AvaloniaFact]
    public void StartWindowShowsTheTwoPlatformBlocksAnd2DIsOn()
    {
        // o modelo 2D do PS2 na raiz de teste (o Criar copia de engines/ps2/modelo2d)
        string m2d = Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo2d");
        foreach (string f in Directory.GetFiles(m2d, "*", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}build{Path.DirectorySeparatorChar}")))
        {
            string d = Path.Combine(_dir, "engines", "ps2", "modelo2d", Path.GetRelativePath(m2d, f));
            Directory.CreateDirectory(Path.GetDirectoryName(d)!);
            File.Copy(f, d, true);
        }
        ProjetoStudio? aberto = null;
        var vm = new InicioViewModel(_dir, new EngineConfig { LastProjectPath = Path.Combine(_dir, "nao_existe") }, _ => { });
        vm.Abrir += p => aberto = p;
        var w = new InicioWindow { DataContext = vm };
        w.Show();
        var botoes = w.GetLogicalDescendants().OfType<Button>().Select(b => b.Name).ToList();
        Assert.Contains("BlocoPs1", botoes);
        Assert.Contains("BlocoPs2", botoes);
        Assert.False(w.GetLogicalDescendants().OfType<Button>().First(b => b.Name == "ContinuarBotao").IsEnabled); // não há último
        Assert.True(w.GetLogicalDescendants().OfType<RadioButton>().First(b => b.Name == "Tipo2D").IsEnabled);
        vm.NovoCommand.Execute(null);
        vm.EscolherPlataformaCommand.Execute("PS2");
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "inicio_tela.png"));
        // o 2D do PS2: o projeto sai do modelo2d (o exemplo "Quatro Mundos") com o "tipo": "2D"
        vm.Tipo2D = true;
        vm.Nome = "Jogo2DNovo";
        vm.CriarCommand.Execute(null);
        Assert.NotNull(aberto);
        Assert.Equal(Plataforma.PS2, aberto!.Plataforma);
        Assert.Equal("2D", Ps2Projeto.Info(aberto.Caminho)!.Tipo);
        Assert.True(Ps1Engine.Core.Jogo2d.Jogo2dInfo.Eh2d(aberto.Caminho));
        w.Close();
        // e abre no Editor 2D: as 4 fases, a 1ª escolhida; pintar um bloco e desfazer
        var ed = new Editor2dWindow(aberto.Caminho, true, _dir);
        ed.Show();
        var nomes = ed.GetLogicalDescendants().OfType<Control>().Select(c => c.Name).ToList();
        foreach (string n in new[] { "FasesLista", "MapaImagem", "TilesetImagem", "CamadasLista", "SpritesLista", "QuadroImagem", "AnimacoesLista", "CaixasLista", "CompilarBotao", "JogarBotao" })
            Assert.Contains(n, nomes);
        Ps1Engine.Core.Jogo2d.Mapa2dEditor mapa = ed.MapaAtual!;
        Assert.Equal("Floresta", mapa.Mapa.Nome);
        int antes = mapa.Mapa.Camadas[0].Dados[0];
        ed.Aplicar(0, 0, apagar: false);
        Assert.NotEqual(antes, mapa.Mapa.Camadas[0].Dados[0]);
        Assert.True(mapa.Desfazer());
        Assert.Equal(antes, mapa.Mapa.Camadas[0].Dados[0]);
        string fase = ed.NovaFase("navinha");
        ed.Salvar();
        Assert.Contains(fase, Ps1Engine.Core.Jogo2d.Jogo2dInfo.Ler(aberto.Caminho)!.Fases);
        Assert.True(File.Exists(Ps1Engine.Core.Jogo2d.Mapa2d.Caminho(aberto.Caminho, fase)));
        ed.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "editor2d.png"));
        ed.Close();
    }
}
