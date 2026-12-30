using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O mapa do jogo (a frente de usabilidade de 21/10, item A e B): o mundo que o script monta, lido no Lua do PC
/// (<see cref="Ps2MapaJogo"/>), na aba 👾 Spawns: as criaturas, as portas e o começo do jogador como marcas, o "Ir para",
/// o 📍 pôr no clique e o clique na marca que escolhe o spawn.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2MapaJogoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2mapa_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2MapaJogoTests() => Directory.CreateDirectory(_dir);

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

    private const string Script = """
        M_CHAVE = 3
        function novo_jogo()
          ps2.ir_para("patio", 1, 0, -6, 0)
        end
        function entrar_sala(nome)
          if nome == "patio" then
            ps2.porta(-1, 0, 7, 1, 2.5, 7.5, "torre", 50, 0, -3, 0)
            local g = ps2.entidade("npc", 2.5, 0, 4)
            ps2.entidade_ator(g, "guarda")
            if ps2.marca(M_CHAVE) then ps2.entidade("mob", -3, 0, 2) end
            cena_que_o_build_gera("abertura") -- o que a compilação acrescenta e o PC não tem: a sala segue
            ps2.spawn("chefe", 0, 0, 5)
          elseif nome == "torre" then
            ps2.porta(49, 0, -4.5, 51, 2.5, -4, "patio", 0, 0, 6, 3.1416)
          end
        end
        """;

    [Fact]
    public void ScriptMapReadsCreaturesDoorsStartAndMarkOnlyThings()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoMapa");
        Directory.CreateDirectory(Path.Combine(p, "scripts"));
        File.WriteAllText(Path.Combine(p, "scripts", "jogo.lua"), Script);
        var problemas = new List<string>();
        Ps2MapaJogo? m = Ps2MapaJogo.Ler(p, problemas);
        Assert.True(m != null, string.Join(" ", problemas));
        Assert.Equal(("patio", 1f, 0f, -6f), (m!.Comeco!.Value.Sala, m.Comeco.Value.X, m.Comeco.Value.Y, m.Comeco.Value.Z));
        Assert.Equal(["patio", "torre"], m.Salas());
        Ps2MapaEntidade guarda = Assert.Single(m.Entidades, e => e.Ator == "guarda");
        Assert.Equal(("patio", "npc", 2.5f, 4f, 0), (guarda.Sala, guarda.Tipo, guarda.X, guarda.Z, guarda.Marca));
        // o mob que só nasce com a marca 3 aparece uma vez, com a marca; o spawn do script depois da função que falta também
        Ps2MapaEntidade mob = Assert.Single(m.Entidades, e => e.Tipo == "mob");
        Assert.Equal(3, mob.Marca);
        Assert.Single(m.Entidades, e => e.DoSpawn && e.Tipo == "chefe");
        Assert.Equal(2, m.Portas.Count);
        Assert.Contains(m.Portas, x => x.Sala == "patio" && x.Destino == "torre" && x.X == 50f);
    }

    [AvaloniaFact]
    public void SpawnsTabShowsTheScriptWorldAndPlacesBySpotClick()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoMapaTela");
        Directory.CreateDirectory(Path.Combine(p, "scripts"));
        File.WriteAllText(Path.Combine(p, "scripts", "jogo.lua"), Script);
        var w = new Ps2Window(p, _f) { Width = 1400, Height = 860 };
        w.Show();
        JanelaPs2Espera.Mapas(w);
        w.FindControl<TabItem>("AbaMundo")!.IsSelected = true;
        w.GetLogicalDescendants().OfType<TabItem>().First(t => Equals(t.Header, "👾 Spawns")).IsSelected = true;
        var painel = w.GetLogicalDescendants().OfType<Ps2SpawnsPanel>().First();
        var svm = (Ps2SpawnsViewModel)painel.DataContext!;
        Assert.NotNull(svm.Mapa);
        Assert.Equal("patio", svm.SalaVista); // a sala do começo do jogo
        List<Ps1Engine.Studio.ViewportOverlay> marcas = svm.Marcas();
        Assert.Contains(marcas, o => o.Label.Contains("npc guarda", StringComparison.Ordinal));
        Assert.Contains(marcas, o => o.Label.Contains("só com a marca 3", StringComparison.Ordinal));
        Assert.Contains(marcas, o => o.Label == "🚪 porta → torre");
        Assert.Contains(marcas, o => o.Label == "🚩 começo do jogador");
        Assert.Contains(svm.Destinos, d => d.Rotulo == "🚪 a porta para torre");

        // 📍 ligado: o clique no chão do mapa cria um spawn ali (sem nenhum escolhido), na sala da vista
        var mapa = painel.FindControl<Ps1Engine.Studio.Viewport3DControl>("Mapa")!;
        w.CaptureRenderedFrame();
        svm.PorNoClique = true;
        Assert.True(mapa.PontoArmado);
        Avalonia.Point meio = new(mapa.Bounds.Width / 2, mapa.Bounds.Height / 2);
        Vector3 esperado = mapa.PontoOuChao(meio)!.Value;
        Avalonia.Point naJanela = mapa.TranslatePoint(meio, w)!.Value;
        w.MouseDown(naJanela, Avalonia.Input.MouseButton.Left);
        w.MouseUp(naJanela, Avalonia.Input.MouseButton.Left);
        SpawnLinha novo = Assert.Single(svm.Pontos);
        Assert.False(svm.PorNoClique);
        Assert.Equal("patio", novo.Sala);
        Assert.Equal(Math.Round(esperado.X, 2), novo.X, 2);
        Assert.Equal(Math.Round(-esperado.Y, 2), novo.Y, 2); // o Y do jogo é o do Studio com o sinal trocado
        Assert.Equal(Math.Round(esperado.Z, 2), novo.Z, 2);

        // a marca do spawn no mapa: escolher outro e clicar na marca do 1º escolhe ele de novo
        svm.Selecionado = null;
        w.CaptureRenderedFrame();
        Assert.Equal(0, mapa.MarcaEm(meio));
        w.MouseDown(naJanela, Avalonia.Input.MouseButton.Left);
        w.MouseUp(naJanela, Avalonia.Input.MouseButton.Left);
        Assert.Same(novo, svm.Selecionado);

        // o "Ir para" a porta: a vista vai até ela (a porta cai no meio da tela)
        svm.Destino = svm.Destinos.First(d => d.Rotulo == "🚪 a porta para torre");
        w.CaptureRenderedFrame();
        Ps1Engine.Core.Scene.ScreenPoint porta = mapa.Camera.Project(Ps2MapaVista.NoStudio(0, 0, 7.25f), (float)mapa.Bounds.Width, (float)mapa.Bounds.Height);
        Assert.True(porta.Visible);
        Assert.InRange(porta.X, mapa.Bounds.Width * 0.3, mapa.Bounds.Width * 0.7);
        w.Close();
    }

    // (27/11) os três testes de tela que copiavam o projeto do Farol saíram: o Farol fora dos testes
}
