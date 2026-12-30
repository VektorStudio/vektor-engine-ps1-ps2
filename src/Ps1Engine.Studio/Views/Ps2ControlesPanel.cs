using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Input;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// A aba 🎮 Controles do PS2, o par da aba Controles do PS1. Mostra o DualShock 2 desenhado (o mesmo desenho do PS1,
/// <see cref="PadView"/>); clicar num botão diz o nome que o Lua usa no <c>ps2.botao</c> (a tabela BOTOES do script.c),
/// um exemplo, se o botão tem pressão (o <c>ps2.pressao</c>, os 12 do controle.h) e o que a engine já faz com ele. Traz
/// ainda os motores (<c>ps2.vibrar</c>), os analógicos e a tabela dos comandos que o jogo genérico (main.c, mundo.c,
/// pausa.c e doutor.c) já usa. O campo de baixo edita os <c>comandos</c> do ps2projeto.json: o texto da página de
/// comandos do manual, não um remapeamento (a troca de botões de verdade é o <c>ps2.trocar_botao</c> no script).
/// </summary>
public sealed class Ps2ControlesPanel : UserControl
{
    /// <summary>Um botão do controle: o nome na tela, o nome do Lua e o bit do controle (o mesmo PAD_* do libpad).</summary>
    private sealed record BotaoPs2(PadButton Bit, string Rotulo, string Lua);

    /// <summary>Os botões que o <c>ps2.botao</c> aceita, na ordem da tabela BOTOES do script.c.</summary>
    private static readonly BotaoPs2[] Tabela =
    [
        new(PadButton.Up, "▲ Cima", "cima"),
        new(PadButton.Down, "▼ Baixo", "baixo"),
        new(PadButton.Left, "◀ Esquerda", "esquerda"),
        new(PadButton.Right, "▶ Direita", "direita"),
        new(PadButton.Cross, "✕ Xis", "x"),
        new(PadButton.Square, "□ Quadrado", "quadrado"),
        new(PadButton.Circle, "○ Bola", "circulo"),
        new(PadButton.Triangle, "△ Triângulo", "triangulo"),
        new(PadButton.L1, "L1", "l1"),
        new(PadButton.R1, "R1", "r1"),
        new(PadButton.L2, "L2", "l2"),
        new(PadButton.R2, "R2", "r2"),
        new(PadButton.Start, "START", "start"),
        new(PadButton.Select, "SELECT", "select"),
    ];

    /// <summary>Os nomes que o <c>ps2.pressao</c> aceita (o L_pressao do script.c, na ordem do controle.h).</summary>
    private static readonly string[] Pressoes = ["direita", "esquerda", "cima", "baixo", "triangulo", "circulo", "x", "quadrado", "l1", "r1", "l2", "r2"];

    private string _pasta;
    private readonly PadView _pad = new() { Width = 440, Height = 250, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _detalhe = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Tema.Pincel(Tema.Texto) };
    private readonly TextBox _comandos = new() { AcceptsReturn = true, MinHeight = 110, TextWrapping = TextWrapping.Wrap, FontFamily = Tema.FonteMono };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Tema.Pincel(Tema.Texto3) };

    /// <summary>O que aconteceu por último (salvar, ler, escolher um botão).</summary>
    public string Status
    {
        get => _status.Text ?? "";
        private set => _status.Text = value;
    }

    /// <summary>O texto do campo dos comandos do manual ("ação = botões", uma por linha).</summary>
    public string TextoComandos
    {
        get => _comandos.Text ?? "";
        set => _comandos.Text = value;
    }

    /// <summary>O texto mostrado do último botão clicado.</summary>
    public string Detalhe => _detalhe.Text ?? "";

    public Ps2ControlesPanel(string pasta)
    {
        _pasta = pasta;
        Name = "Ps2ControlesRaiz";
        _detalhe.Text = "Clique num botão do controle para ver o nome que o Lua usa.";
        _pad.ButtonClicked += (_, b) => Escolher(b);

        var pilha = new StackPanel { Margin = new Thickness(8), Spacing = 10 };
        pilha.Children.Add(Titulo("🎮 O controle (DualShock 2)"));
        pilha.Children.Add(_pad);
        pilha.Children.Add(new Border
        {
            Background = Tema.Pincel(Tema.Sup0),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8),
            Child = _detalhe,
        });
        pilha.Children.Add(Titulo("👆 A pressão dos botões"));
        pilha.Children.Add(Bloco(TextoPressao()));
        pilha.Children.Add(Titulo("📳 A vibração e os analógicos"));
        pilha.Children.Add(Bloco(TextoVibracao()));
        pilha.Children.Add(Titulo("📋 O que o jogo genérico já faz com o controle"));
        pilha.Children.Add(TabelaEngine());
        pilha.Children.Add(Titulo("📖 Comandos para a página de comandos do manual"));
        pilha.Children.Add(Bloco("Este texto vai só para a página de comandos do manual (a capa do disco), depois dos comandos "
                                 + "da engine; não troca nenhum botão no jogo. Uma linha por comando, no formato "
                                 + "\"ação = botões\" (ex.: Pegar e falar = △ Triângulo). A mesma ação de um comando da engine "
                                 + "troca o texto dele. Para trocar botões de verdade, use ps2.trocar_botao(\"x\", \"circulo\") no script."));
        pilha.Children.Add(_comandos);
        var salvar = new Button { Content = "💾 Salvar os comandos do manual" };
        salvar.Click += (_, _) => SalvarComandos();
        var reler = new Button { Content = "🔄 Ler de novo" };
        reler.Click += (_, _) => Carregar(_pasta);
        pilha.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { salvar, reler } });
        pilha.Children.Add(_status);
        Content = new ScrollViewer { Content = pilha };
    }

    /// <summary>Os botões que o <c>ps2.botao</c> aceita: o nome na tela e o nome do Lua (o L3 e o R3 não entram: o Lua não lê).</summary>
    public static IReadOnlyList<(string Botao, string NomeLua)> Botoes() => [.. Tabela.Select(b => (b.Rotulo, b.Lua))];

    /// <summary>Os nomes que o <c>ps2.pressao</c> aceita (devolve 0..255).</summary>
    public static IReadOnlyList<string> BotoesComPressao() => Pressoes;

    /// <summary>
    /// Os comandos que o jogo genérico já usa, do código da engine: os botões, o que fazem e o arquivo de onde vem. O jogo
    /// pode somar os dele pelo script (o <c>ps2.botao</c>).
    /// </summary>
    public static IReadOnlyList<(string Botoes, string Acao, string Arquivo)> ComandosDaEngine() =>
    [
        ("Direcional", "Andar, em relação à câmera", "mundo.c"),
        ("✕", "Pular; avançar o diálogo e falar com quem está perto", "mundo.c, main.c"),
        ("L1 / R1", "Girar a câmera", "mundo.c"),
        ("L2 / R2", "Aproximar e afastar a câmera (de 4 a 20 m)", "mundo.c"),
        ("START", "Abrir e fechar a pausa; pular a cinemática", "pausa.c, main.c"),
        ("△ na pausa", "Modo foto (quando o jogo liga)", "pausa.c"),
        ("SELECT na pausa", "Sala de espera do jogo online (só no jogo com rede)", "main.c"),
        ("Botão do item (✕ por padrão)", "Pegar o item no chão (escolhido na aba 🏠 Cena)", "cena.json"),
        ("△ + ✕ nos 3 primeiros segundos", "Passar para 480p", "main.c"),
        ("L1 + R1 + SELECT", "Barras do tempo do quadro (o Doutor)", "doutor.c"),
        ("L3 + R3", "Recarregar o jogo.lua do PC (desenvolvimento)", "main.c"),
        ("SELECT + R3", "Ligar e desligar o inspetor de VRAM (desenvolvimento)", "main.c"),
        ("SELECT + L3", "Câmera livre: voar sem colisão; L2 e R2 descem e sobem (desenvolvimento)", "main.c"),
        ("SELECT + △ / ▢ / ○", "Câmera lenta / parar o mundo / avançar um quadro parado (desenvolvimento)", "main.c"),
    ];

    /// <summary>O texto dos comandos do manual gravados no projeto ("ação = botões", uma por linha; vazio se não houver).</summary>
    public static string LerTextoComandos(string pasta) =>
        Ps2Projeto.Info(pasta) is { } info ? string.Join("\n", info.Comandos.Select(c => $"{c.Key} = {c.Value}")) : "";

    /// <summary>
    /// Grava os comandos do manual no ps2projeto.json (o resto do projeto fica igual). Linha sem "=" ou com um lado vazio não
    /// entra. Devolve quantos comandos ficaram; -1 se a pasta não é de um projeto de PS2.
    /// </summary>
    public static int GravarTextoComandos(string pasta, string texto)
    {
        Ps2ProjetoInfo? info = Ps2Projeto.Info(pasta);
        if (info == null) return -1;
        info.Comandos = Ps2ProjetoViewModel.LerComandos(texto.Replace("\r", "", StringComparison.Ordinal));
        Ps2Projeto.Salvar(pasta, info);
        return info.Comandos.Count;
    }

    /// <summary>Lê os comandos do manual do projeto (a janela chama ao abrir a aba).</summary>
    public void Carregar(string pasta)
    {
        _pasta = pasta;
        try
        {
            if (!Ps2Projeto.EhPs2(pasta))
            {
                TextoComandos = "";
                Status = "Abra um projeto de PS2 para editar os comandos do manual.";
                return;
            }
            TextoComandos = LerTextoComandos(pasta);
            Status = TextoComandos.Length == 0 ? "O projeto ainda não tem comandos próprios no manual (só os da engine)." : "Comandos do manual lidos do ps2projeto.json.";
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Status = "✖ O ps2projeto.json não abre: " + e.Message;
        }
    }

    /// <summary>O botão 💾: grava o campo no ps2projeto.json e diz no Status quantos comandos ficaram.</summary>
    public bool SalvarComandos()
    {
        try
        {
            int n = GravarTextoComandos(_pasta, TextoComandos);
            if (n < 0)
            {
                Status = "Abra um projeto de PS2 primeiro: esta pasta não tem o ps2projeto.json.";
                return false;
            }
            Status = n == 0 ? "Salvo: nenhum comando próprio (o manual mostra só os da engine)." : $"Salvo: {n} comando(s) na página de comandos do manual.";
            return true;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Status = "✖ Não deu para gravar o ps2projeto.json: " + e.Message;
            return false;
        }
    }

    /// <summary>Mostra o que o botão é para o Lua (o mesmo que clicar nele no desenho).</summary>
    public void Escolher(PadButton b)
    {
        _pad.Highlight = b;
        _pad.Pressed = b; // um botão de cada vez no desenho (o clique do PadView alterna)
        BotaoPs2? info = Tabela.FirstOrDefault(t => t.Bit == b);
        if (info == null)
        {
            string nome = b == PadButton.L3 ? "L3" : b == PadButton.R3 ? "R3" : b.ToString();
            _detalhe.Text = $"{nome} (apertar o analógico): o ps2.botao não lê este botão. A engine usa L3 + R3 para recarregar o "
                            + "jogo.lua do PC e SELECT + R3 para o inspetor de VRAM (só no desenvolvimento).";
            Status = $"{nome}: sem nome no Lua.";
            return;
        }
        bool pressao = Pressoes.Contains(info.Lua);
        string usos = string.Join("; ", ComandosDaEngine().Where(c => Usa(c.Botoes, info)).Select(c => c.Acao));
        _detalhe.Text = $"{info.Rotulo}\n"
                        + $"No Lua: ps2.botao(\"{info.Lua}\") devolve true enquanto o botão está apertado.\n"
                        + $"Exemplo: if ps2.botao(\"{info.Lua}\") then ps2.log(\"{info.Lua} apertado\") end\n"
                        + (pressao
                            ? $"Pressão: ps2.pressao(\"{info.Lua}\") devolve de 0 (solto) a 255 (no fundo); sem o modo de pressão, só 0 ou 255.\n"
                            : "Este botão não tem pressão (o ps2.pressao não aceita).\n")
                        + (usos.Length > 0 ? "A engine já usa para: " + usos : "A engine não usa este botão sozinho: fica livre para o jogo.");
        Status = $"{info.Rotulo}: \"{info.Lua}\" no Lua.";
    }

    private static bool Usa(string botoes, BotaoPs2 b) => b.Bit switch
    {
        PadButton.Up or PadButton.Down or PadButton.Left or PadButton.Right => botoes.StartsWith("Direcional", StringComparison.Ordinal),
        PadButton.Cross => botoes.Contains('✕', StringComparison.Ordinal),
        PadButton.Triangle => botoes.Contains('△', StringComparison.Ordinal),
        _ => botoes.Split([' ', '/', '+'], StringSplitOptions.RemoveEmptyEntries).Contains(b.Rotulo, StringComparer.Ordinal),
    };

    private static string TextoPressao() =>
        "Doze botões têm pressão: o ps2.pressao(nome) devolve de 0 a 255 o quanto o botão está apertado. Os nomes: "
        + string.Join(", ", Pressoes) + ". START e SELECT não têm. A engine liga o modo de pressão sozinha quando o controle "
        + "tem; sem ele (controle comum ou módulo sem pressão), o valor é só 0 ou 255.";

    private static string TextoVibracao() =>
        "ps2.vibrar(segundos_pequeno, forca_grande, segundos_grande) liga os dois motores: o pequeno só liga e desliga, pelo "
        + "tempo dado; o grande vibra com a força de 0 a 255 pelo tempo dado. A engine conta o tempo em quadros (segundos × 60). "
        + "Vários pedidos ao mesmo tempo ficam com o maior de cada motor. Com a vibração desligada nas opções do jogo, nada vibra. "
        + "Ex.: ps2.vibrar(0.2, 180, 0.5).\n"
        + "ps2.analogico() devolve lx, ly, rx, ry de -1 a 1 (0 no modo digital).";

    private static Grid TabelaEngine()
    {
        IReadOnlyList<(string Botoes, string Acao, string Arquivo)> linhas = ComandosDaEngine();
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), RowDefinitions = new RowDefinitions(string.Join(",", Enumerable.Repeat("Auto", linhas.Count + 1))) };
        Celula(g, 0, 0, "Botões", true);
        Celula(g, 0, 1, "O que faz", true);
        Celula(g, 0, 2, "Onde", true);
        for (int i = 0; i < linhas.Count; i++)
        {
            Celula(g, i + 1, 0, linhas[i].Botoes, false);
            Celula(g, i + 1, 1, linhas[i].Acao, false);
            Celula(g, i + 1, 2, linhas[i].Arquivo, false);
        }
        return g;
    }

    private static void Celula(Grid g, int linha, int coluna, string texto, bool cabecalho)
    {
        var t = new TextBlock
        {
            Text = texto,
            FontSize = 12,
            Margin = new Thickness(0, 2, 14, 2),
            TextWrapping = TextWrapping.Wrap,
            FontWeight = cabecalho ? FontWeight.Bold : FontWeight.Normal,
            Foreground = Tema.Pincel(cabecalho ? Tema.Texto : coluna == 2 ? Tema.Mudo : Tema.Texto2),
        };
        Grid.SetRow(t, linha);
        Grid.SetColumn(t, coluna);
        g.Children.Add(t);
    }

    private static TextBlock Titulo(string t) => Pecas.Titulo(t);

    private static TextBlock Bloco(string t) => Pecas.Bloco(t);
}
