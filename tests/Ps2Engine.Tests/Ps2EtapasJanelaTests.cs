using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// DS7 a DS9 (20/11/2026): a janela do PS2 com as etapas sempre na coluna da esquerda, como a do PS1, e cada sub-aba no
/// lugar dela: as cinemáticas, o Filme 3D e o editor de vídeo no 🎬 Diretor; o editor de quadros dos sprites nos
/// 🧱 Modelos 3D; no ▶ Testar e lançar, primeiro o que testa e depois o que entrega.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2EtapasJanelaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Raiz.Repo(), "build", "ps2etapas_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2EtapasJanelaTests() => Directory.CreateDirectory(_dir);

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

    private static List<string> SubAbas(Ps2Window w, string etapa) =>
        w.FindControl<TabItem>(etapa)!.GetLogicalDescendants().OfType<TabControl>().First()
            .Items.OfType<TabItem>().Select(t => (string)t.Header!).ToList();

    [AvaloniaFact]
    public void AsEtapasFicamDeLadoECadaSubAbaNoLugarDela()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoEtapas");
        var w = new Ps2Window(p, _f) { Width = 1600, Height = 980 };
        w.Show();
        try
        {
            var abas = w.FindControl<TabControl>("Abas")!;
            Assert.Equal(Avalonia.Controls.Dock.Left, abas.TabStripPlacement);
            Assert.Contains("lateral", abas.Classes);

            Assert.Equal(["📋 Créditos e menu", "🎞 Abertura e telas", "🎬 Cinemáticas", "🎬 Filme 3D", "🎞 Editor de vídeo"], SubAbas(w, "AbaDiretor"));
            Assert.Equal(["🏠 Cena", "🏔 Terreno", "👾 Spawns", "🕸 Grafo de salas", "🌫 Sprites no mundo"], SubAbas(w, "AbaMundo"));
            Assert.Contains("🎭 Sprites (quadros)", SubAbas(w, "AbaModelos"));
            Assert.Equal(["▶ Jogar", "🕹 Jogar aqui dentro", "📊 Hardware e VRAM", "📡 Console", "💿 Disco, capa e saves",
                "💾 Cartão de memória", "📣 Vitrine", "🌐 Rede e jogo online", "📄 Manuais"], SubAbas(w, "AbaTestar"));
        }
        finally
        {
            w.Close();
        }
    }

    [AvaloniaFact]
    public void ACenaTemAsSecoesEAsFerramentasEmGrupos()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoCena");
        var w = new Ps2Window(p, _f) { Width = 1600, Height = 980 };
        w.Show();
        try
        {
            w.FindControl<TabItem>("AbaMundo")!.IsSelected = true;
            var cena = w.FindControl<Ps2CenaPanel>("CenaPanel")!;
            // as que se usam sempre ficam abertas; as outras, fechadas, mas a um clique
            foreach (string aberta in new[] { "CenaSecaoSalasAbre", "CenaSecaoObjetosAbre", "CenaSecaoConferirAbre" })
                Assert.True(cena.FindControl<Avalonia.Controls.Primitives.ToggleButton>(aberta)!.IsChecked, aberta);
            foreach (string fechada in new[] { "CenaSecaoClimaAbre", "CenaSecaoPortasAbre", "CenaSecaoItensAbre", "CenaSecaoGatilhosAbre", "CenaSecaoLuzSomAbre" })
                Assert.False(cena.FindControl<Avalonia.Controls.Primitives.ToggleButton>(fechada)!.IsChecked, fechada);
            // os botões da barra dentro dos grupos, com os mesmos nomes de antes
            foreach (string b in new[] { "FerrSelecionarBotao", "FerrMoverBotao", "QuatroVistasBotao", "DesfazerBotao" })
            {
                Control c = cena.FindControl<Button>(b)!;
                Assert.Contains(c.GetLogicalAncestors().OfType<Border>(), x => x.Classes.Contains("grupo"));
            }
        }
        finally
        {
            w.Close();
        }
    }
}
