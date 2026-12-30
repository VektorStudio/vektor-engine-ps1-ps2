using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Temas;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// DSU7 no PS2 (17/11/2026, o usuário: "Sim, o do PS2"): o orçamento do hardware do PS2 nos mesmos gráficos do PS1
/// (<see cref="GraficoOrcamento"/>), embaixo da aba ▶ Jogar. Cada gráfico é um limite real da engine (as constantes do build,
/// por <see cref="Ps2Orcamento.Sala"/>): os vértices e os objetos de uma sala (a VU1 e o EE), a RAM deles no EE, as texturas
/// do jogo inteiro, a sobra da memória de vídeo do GS na tela do projeto, as entidades dos spawns, as lâmpadas e as portas.
/// Mostra a pior sala do jogo em cada um. O que se mede só com o jogo rodando (o EE, o DMA, a VU1 e o GS por quadro, o FPS)
/// fica no 📡 Console (<see cref="Ps2ConsoleAoVivoPanel"/>, 03/12/2026), pelas linhas RELAT:TEMPOS da versão de teste.
/// </summary>
public sealed class Ps2OrcamentoPanel : UserControl
{
    /// <summary>Um gráfico do painel: o nome do item (o mesmo do <see cref="Ps2Orcamento.Sala"/>) e a cor.</summary>
    private static readonly (string Item, string Titulo, string Cor)[] Itens =
    [
        ("vértices dos objetos", "Vértices (VU1)", Tema.Ceu),
        ("objetos na sala", "Objetos", Tema.Verde),
        ("RAM dos objetos", "RAM do EE", Tema.Roxo),
        ("VRAM das texturas (o jogo inteiro)", "Texturas", Tema.Laranja),
        ("sobra da VRAM", "VRAM do GS", Tema.Amarelo),
        ("entidades ao mesmo tempo (spawns)", "Entidades", Tema.Rosa),
        ("lâmpadas", "Lâmpadas", Tema.Turquesa),
        ("portas", "Portas", Tema.Azul),
    ];

    private readonly Func<string> _pasta;
    private readonly Dictionary<string, (GraficoOrcamento Grafico, TextBlock Numero)> _graficos = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Border> _cartoes = new(StringComparer.Ordinal);
    private readonly TextBlock _resumo = new() { Classes = { "rotulo" }, TextWrapping = TextWrapping.Wrap };
    /// <summary>U4: a conta por tipo de NPC e a multidão medida (o mesmo do <c>ps1cli ps2 npcs</c>).</summary>
    private readonly TextBlock _npcs = new() { Classes = { "rotulo" }, TextWrapping = TextWrapping.Wrap, FontFamily = Tema.FonteMono };

    public Ps2OrcamentoPanel(Func<string> pasta)
    {
        _pasta = pasta;
        Name = "Ps2OrcamentoRaiz";
        var grade = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach ((string item, string titulo, string cor) in Itens)
        {
            var g = new GraficoOrcamento { Name = "Ps2Grafico_" + titulo.Split(' ')[0], CorHex = cor, Margin = new Thickness(0, 4) };
            var numero = new TextBlock { FontSize = 10, Foreground = Tema.Pincel(Tema.Texto2), HorizontalAlignment = HorizontalAlignment.Center, Text = "—" };
            var cabeca = new TextBlock { Text = titulo, FontWeight = FontWeight.Bold, FontSize = 11, Foreground = Tema.Pincel(cor) };
            var cartao = new Border
            {
                Width = 180,
                Margin = new Thickness(3),
                Padding = new Thickness(8, 6),
                CornerRadius = new CornerRadius(6),
                Background = Tema.Pincel(Tema.Fundo1),
                BorderBrush = Tema.Pincel(Tema.Sup0),
                BorderThickness = new Thickness(1),
                Child = new StackPanel { Children = { cabeca, g, numero } },
            };
            grade.Children.Add(cartao);
            _graficos[item] = (g, numero);
            _cartoes[item] = cartao;
        }
        var cabecalho = new TextBlock
        {
            Classes = { "rotulo" },
            TextWrapping = TextWrapping.Wrap,
            Text = "📊 O orçamento do hardware do PS2: a pior sala do jogo contra cada limite da engine (o limite tracejado e o estado: ✔ dentro, ⚠ perto, ✖ passou). Os números por quadro (EE, VU1, GS, os 58 fps) vêm com o jogo rodando, no gate do percurso.",
        };
        Content = new Border
        {
            BorderBrush = Tema.Pincel(Tema.Sup0),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 6, 0, 0),
            Child = new StackPanel { Spacing = 2, Children = { cabecalho, grade, _resumo, _npcs } },
        };
    }

    /// <summary>A pior sala de cada item: a linha com o maior uso contra o limite, e o nome da sala.</summary>
    public static Dictionary<string, (LinhaOrcamento Linha, string Sala)> PiorDoJogo(string pasta)
    {
        List<GastoModelo> modelos = Ps2Orcamento.Modelos(pasta);
        List<SalaCena> salas = Ps2Cena.Ler(pasta);
        List<PontoSpawn> spawns;
        try
        {
            spawns = Ps2Spawns.Ler(pasta);
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
        {
            spawns = [];
        }
        string? tela = Ps2Projeto.Info(pasta)?.Tela;
        var pior = new Dictionary<string, (LinhaOrcamento, string)>(StringComparer.Ordinal);
        if (salas.Count == 0)
        {
            // o jogo monta as salas no código (sem o cena.json da aba 🏠 Cena, como o Ponto Morto): as texturas e a VRAM
            // valem para o jogo inteiro e saem dos modelos; o que é de cada sala fica sem medida (e diz por quê)
            foreach (LinhaOrcamento l in Ps2Orcamento.Sala(new SalaCena { Nome = "jogo inteiro" }, modelos, spawns, tela))
            {
                if (l.Item.StartsWith("VRAM das texturas", StringComparison.Ordinal)) pior[l.Item] = (l, "jogo inteiro");
                else if (l.Item.StartsWith("sobra da VRAM", StringComparison.Ordinal)) pior["sobra da VRAM"] = (l, "jogo inteiro");
            }
            return pior;
        }
        foreach (SalaCena s in salas)
        {
            foreach (LinhaOrcamento l in Ps2Orcamento.Sala(s, modelos, spawns, tela))
            {
                string chave = l.Item.StartsWith("sobra da VRAM", StringComparison.Ordinal) ? "sobra da VRAM" : l.Item;
                double uso = l.Limite > 0 ? l.Usado / (double)l.Limite : 0;
                if (!pior.TryGetValue(chave, out var atual) || uso > (atual.Item1.Limite > 0 ? atual.Item1.Usado / (double)atual.Item1.Limite : 0))
                {
                    pior[chave] = (l, s.Nome);
                }
            }
        }
        return pior;
    }

    /// <summary>Lê o projeto e mostra (a coleta dos modelos pode demorar: sai fora da interface).</summary>
    public async void Atualizar()
    {
        string pasta = _pasta();
        _resumo.Text = "⏳ Medindo as salas e os modelos do projeto...";
        Dictionary<string, (LinhaOrcamento Linha, string Sala)> pior;
        try
        {
            pior = await Task.Run(() => PiorDoJogo(pasta));
            _npcs.Text = "👥 Os NPCs (por tipo, o modelo uma vez só):\n" + await Task.Run(() => Ps2Npcs.Relatorio(pasta));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or ArgumentException or InvalidOperationException)
        {
            _resumo.Text = "✖ Não deu para medir o projeto: " + e.Message;
            return;
        }
        Mostrar(pior);
    }

    /// <summary>Põe cada pior caso no seu gráfico (os testes chamam direto).</summary>
    public void Mostrar(Dictionary<string, (LinhaOrcamento Linha, string Sala)> pior)
    {
        foreach ((string item, (GraficoOrcamento g, TextBlock numero)) in _graficos)
        {
            // sem a medida (o jogo monta as salas no código, sem o cena.json da 🏠 Cena), o cartão não aparece: nada vazio
            bool tem = pior.TryGetValue(item, out var p);
            _cartoes[item].IsVisible = tem;
            if (!tem)
            {
                g.SemMedida("salas no código, sem a 🏠 Cena");
                numero.Text = "—";
                continue;
            }
            LinhaOrcamento l = p.Linha;
            g.Mostrar([l.Usado], l.Limite, $"{l.Limite:N0} {l.Unidade}", p.Sala);
            numero.Text = $"{l.Usado:N0} de {l.Limite:N0} {l.Unidade}";
            ToolTip.SetTip(numero, l.Aviso.Length > 0 ? l.Aviso : null);
        }
        bool soJogoInteiro = pior.Values.All(v => v.Sala == "jogo inteiro");
        _resumo.Text = pior.Count == 0
            ? "Sem modelos nem salas para medir ainda."
            : soJogoInteiro
                ? "As texturas e a VRAM do GS valem para o jogo inteiro (os modelos do projeto). Este jogo monta as salas no código: os gráficos de cada sala (vértices, objetos, RAM do EE, entidades, lâmpadas, portas) aparecem quando as salas estão na aba 🏠 Cena, e o gasto delas com o jogo rodando sai no gate do percurso. O que passa da sobra da VRAM não some: vai pelo anel de texturas, mais lento."
                : $"{pior.Values.Select(v => v.Sala).Distinct().Count()} sala(s) com o pior caso; o que passa da sobra da VRAM não some: vai pelo anel de texturas, mais lento.";
    }

    /// <summary>O gráfico de um item (os testes olham).</summary>
    public GraficoOrcamento Grafico(string item) => _graficos[item].Grafico;
}
