using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Ps1Engine.Studio;
using Ps1Engine.Studio.Temas;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// DSU8 parte a (16/11/2026, docs/ANALISE_UX_STUDIO.md e a prévia DS6): a janela do PS1 em 7 etapas, na ordem de fazer
/// um jogo, com as 25 abas de antes dentro delas, a aba Arquivos do antigo painel da direita e as janelas à parte.
/// </summary>
[Collection("Studio")]
public sealed class EtapasJanelaPs1Tests
{
    private static readonly (string Etapa, string[] Abas)[] Esperado =
    [
        ("⚙ Projeto", ["📦 Conteúdo", "📁 Arquivos", "⚙ Configurações", "⚖ Regras do jogo", "🎨 Aparência", "ℹ Sobre e ajuda"]),
        ("🧱 Modelos", ["🧍 Editor de personagem", "🤖 Criar com IA", "🎭 Sprites", "🖌 Pixel art", "🎨 Ateliê de Ativos"]),
        ("🗺 Mundo", ["🎮 Viewport 3D", "🗺 Grafo de Salas", "🎬 Filme 3D", "🌄 Céu, mar e luz"]),
        ("🔊 Som", ["🔊 Sons", "🎵 Músicas", "🎼 Compositor", "🎙 Editor de som"]),
        ("🎬 Diretor", ["🎬 Game Director", "🔤 Fontes e títulos", "🎬 Vídeos (FMV)", "🎞 Editor de vídeo", "📀 Capa e manual", "💾 Saves do cartão"]),
        ("🧠 Lógica", ["📜 Scripts", "🧩 Nós", "🧠 Comportamento (IA)", "🎮 Controles", "📝 Editor C/C++"]),
        ("▶ Testar e lançar", ["▶ Jogar", "🐞 Depurador", "📀 Compilar e gravar o disco", "📋 Registro e erros", "📺 Mapa da VRAM", "📣 Vitrine", "🧰 Ferramentas do jogo", "🧪 Laboratório"]),
    ];

    [AvaloniaFact]
    public void AsSeteEtapasTemTodasAsAbasNaOrdem()
    {
        string projeto = CliContractsTests.CopyGameProjectToTemp();
        string raiz = Path.GetFullPath(Path.Combine(projeto, "..", ".."));
        string antes = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(raiz);
        File.WriteAllText(Path.Combine(raiz, "config.ini"), "[Project]\nlast_project_path = " + projeto + "\n");
        ProjectContext.SetProject(projeto);
        try
        {
            var w = new MainWindow { Width = 1340, Height = 820 };
            w.Show();
            Dispatcher.UIThread.RunJobs();
            TabControl etapas = w.FindControl<TabControl>("MainTabControl")!;

            // as 7 etapas, na ordem, e cada aba na sua
            var achado = etapas.Items.OfType<TabItem>()
                .Select(e => (Etapa: e.Header?.ToString() ?? "", Abas: ((TabControl)e.Content!).Items.OfType<TabItem>().Select(a => a.Header?.ToString() ?? "").ToArray()))
                .ToArray();
            Assert.Equal(Esperado.Select(x => x.Etapa), achado.Select(x => x.Etapa));
            for (int i = 0; i < Esperado.Length; i++) Assert.Equal(Esperado[i].Abas, achado[i].Abas);

            // as etapas ficam sempre de lado, mesmo no tema que põe as abas em cima
            Assert.Equal(Dock.Left, etapas.TabStripPlacement);

            // a janela abre na Cena (Mundo › Viewport 3D), como abria antes no Viewport
            Assert.Same(w.FindControl<TabItem>("ViewportTab"), w.AbaAtual);

            // a busca (Ctrl+K) acha uma aba dentro de uma etapa e abre o caminho até ela
            var itens = JanelaViva.Filtrar(JanelaViva.Indexar(w), "compositor");
            Assert.Contains(itens, i => ReferenceEquals(i.Alvo, w.FindControl<TabItem>("CompositorTab")));
            JanelaViva.IrPara(w.FindControl<TabItem>("CompositorTab")!);
            Dispatcher.UIThread.RunJobs();
            Assert.Same(w.FindControl<TabItem>("EtapaSom"), etapas.SelectedItem);
            Assert.Same(w.FindControl<TabItem>("CompositorTab"), w.AbaAtual);

            // o Game Director em 6 abas, na ordem em que o jogador vê (DSU8 b), e a busca chega no Roteiro
            TabControl diretor = w.FindControl<TabControl>("DirectorAbas")!;
            Assert.Equal(["🎬 Abertura", "📺 Menu de título", "🗺 Estrutura do jogo", "📜 Créditos", "💾 Cartão de memória", "🧭 Roteiro"],
                diretor.Items.OfType<TabItem>().Select(a => a.Header?.ToString() ?? ""));
            Assert.Null(w.FindControl<Button>("BtnDirectorSubFlow")); // os botões que escondiam painéis saíram
            JanelaViva.IrPara(w.FindControl<TabItem>("DirectorAbaRoteiro")!);
            Dispatcher.UIThread.RunJobs();
            Assert.Same(w.FindControl<TabItem>("EtapaDiretor"), etapas.SelectedItem);
            Assert.Same(w.FindControl<TabItem>("DirectorAbaRoteiro"), diretor.SelectedItem);
            if (Environment.GetEnvironmentVariable("TEMAS_SAIDA") is { } fotoDiretor)
            {
                Directory.CreateDirectory(fotoDiretor);
                Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)?.Save(Path.Combine(fotoDiretor, "diretor_roteiro.png"));
            }
            diretor.SelectedIndex = 0;

            // DSU8 parte e: os menus em português e a barra de cima limpa (só o ▶ Jogar em destaque, os laboratórios num menu)
            Assert.Equal(["Arquivo", "Editar", "Ferramentas", "Ajuda"],
                w.GetLogicalDescendants().OfType<Menu>().First().Items.OfType<MenuItem>().Select(m => m.Header?.ToString() ?? ""));
            Assert.Equal("▶ Jogar (F5)", w.FindControl<Button>("BtnJogarF5")!.Content);
            var labs = (Flyout)w.FindControl<DropDownButton>("BtnLaboratorios")!.Flyout!;
            Assert.Equal(4, ((Control)labs.Content!).GetLogicalDescendants().OfType<Button>().Count());
            Assert.DoesNotContain(w.GetLogicalDescendants().OfType<Button>(), b => (b.Content?.ToString() ?? "").Contains("Build", StringComparison.Ordinal)
                || (b.Content?.ToString() ?? "").Contains("(Undo)", StringComparison.Ordinal));

            // as janelas à parte têm, na etapa delas, o botão que abre a janela
            TabItem lab = w.TodasAsAbas().First(a => Equals(a.Header, "🧪 Laboratório"));
            Assert.Equal(4, lab.GetLogicalDescendants().OfType<Button>().Count());
            Assert.True(w.TodasAsAbas().Count() >= 35, "as abas de todas as etapas");

            string? saida = Environment.GetEnvironmentVariable("TEMAS_SAIDA");
            if (saida != null)
            {
                Directory.CreateDirectory(saida);
                if (Environment.GetEnvironmentVariable("TEMAS_SAIDA_GRANDE") != null)
                {
                    // a revisão (17/11): as fotos no tamanho de uma tela Full HD
                    w.Width = 1920;
                    w.Height = 1080;
                    Dispatcher.UIThread.RunJobs();
                }
                foreach (TabItem e in etapas.Items.OfType<TabItem>())
                {
                    MainWindow.AbrirAba(e);
                    etapas.SelectedItem = e;
                    Dispatcher.UIThread.RunJobs();
                    Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)?.Save(Path.Combine(saida, "etapa_" + e.Name + ".png"));
                    // a revisão (17/11): a foto de cada sub-aba, para achar o que está vazio, fora do lugar ou feio
                    int n = 0;
                    foreach (TabItem a in ((TabControl)e.Content!).Items.OfType<TabItem>())
                    {
                        MainWindow.AbrirAba(a);
                        w.MontarAba(a);
                        Dispatcher.UIThread.RunJobs();
                        Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)?.Save(Path.Combine(saida, $"aba_{e.Name}_{n++}.png"));
                    }
                }
            }
            w.Close();
        }
        finally
        {
            Directory.SetCurrentDirectory(antes);
            try
            {
                CliContractsTests.DeleteTempProject(projeto);
            }
            catch (IOException)
            {
                // o log do Studio pode ainda estar aberto; a pasta é temporária
            }
        }
    }
}
