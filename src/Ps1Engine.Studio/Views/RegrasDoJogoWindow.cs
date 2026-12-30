using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.World;
using Ps1Engine.Studio.Temas;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// ⚖ Regras do jogo (PS1): as opções do <c>game_flow.json</c> que não tinham campo no Studio (a lanterna, a arma, a
/// granulação, o andar, o fôlego, o pulo e os outros finais). Lê e grava pelo <see cref="GameFlowDef.Load"/> e
/// <see cref="GameFlowDef.Save"/>, os mesmos do resto do Studio, então os outros campos do arquivo ficam como estão. As
/// faixas dos números são as do <see cref="GameFlowDef.Validate"/> e do gerador do C (o <c>Math.Clamp</c> da granulação).
/// </summary>
public sealed class RegrasDoJogoWindow : Window
{
    private readonly string _pasta;
    private readonly TextBlock _status = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly StackPanel _form = new() { Spacing = 4, Margin = new Thickness(10) };
    private readonly Dictionary<string, Control> _controles = [];
    private int _colunas = GameFlowDef.MaxColumns;

    public RegrasDoJogoWindow(string pastaDoProjeto)
    {
        _pasta = pastaDoProjeto;
        Title = "⚖ Regras do jogo (PS1)";
        Width = 720;
        Height = 760;
        Background = Tema.Pincel(Tema.Fundo2);

        _form.Children.Add(new TextBlock
        {
            Text = "Opções do game_flow.json que valem para o jogo inteiro. Vão para o disco no próximo build.",
            FontSize = 12,
            Foreground = Tema.Pincel(Tema.Texto3),
            TextWrapping = TextWrapping.Wrap,
        });

        Secao("🔦 Lanterna");
        Marca(nameof(GameFlowDef.FlashlightShadows), "Sombra da lanterna",
            "Os móveis e as paredes tapam o facho. Custa umas 80 linhas de varredura por quadro numa sala cheia (o Hollow Creek desliga).");
        Marca(nameof(GameFlowDef.FlashlightFunnel), "Facho em funil no chão",
            "Desenha o facho da lanterna longa no chão como um leque de 16 triângulos, para o chão de fora, que tem poucos vértices. Desligado: só a luz nos vértices.");

        Secao("🔫 Arma e munição");
        Numero(nameof(GameFlowDef.WeaponItem), "Item da arma", 0, WorldInteractionDef.MaxItemId, 1, 0,
            $"Sem este item (1 a {WorldInteractionDef.MaxItemId}) no inventário o jogador não mira nem atira. 0 = armado desde o começo.");
        Numero(nameof(GameFlowDef.AmmoItem), "Item da munição", 0, WorldInteractionDef.MaxItemId, 1, 0,
            "Cada tiro gasta 1 deste item; sem nenhum, o tiro não sai (toca o som VAZIO, se o jogo tiver). 0 = munição sem fim.");

        Secao("🎞 Tela");
        Numero(nameof(GameFlowDef.Granulacao), "Granulação de filme", 0, 100, 1, 0, "O grão de filme por cima da tela do jogo: 0 = desligada, 100 = forte.");

        Secao("🏃 Jogador e fôlego");
        Numero(nameof(GameFlowDef.PlayerWalkSpeed), "Andar (m/s)", 0.3m, 4m, 0.1m, 1, "A velocidade andando, de 0,3 a 4 m/s.");
        Numero(nameof(GameFlowDef.PlayerRunSpeed), "Correr (m/s)", 0.3m, 8m, 0.1m, 1, "A velocidade correndo: do andar até 8 m/s.");
        Numero(nameof(GameFlowDef.StaminaSeconds), "Fôlego do jogador (s)", 0, 60, 0.5m, 1,
            "Quantos segundos o jogador corre até cansar; 0 = corre sem cansar. Sem fôlego, só anda até recuperar 40%.");
        Numero(nameof(GameFlowDef.StaminaRecoverSeconds), "Recuperar o fôlego (s)", 0.5m, 60, 0.5m, 1,
            "Os segundos para o fôlego voltar todo, parado ou andando.");
        Numero(nameof(GameFlowDef.EnemyStaminaSeconds), "Fôlego dos inimigos (s)", 0, 60, 0.5m, 1,
            "O mesmo para os inimigos: quantos segundos correm até cansar; 0 = correm sem cansar.");
        Numero(nameof(GameFlowDef.EnemyRecoverSeconds), "Inimigos recuperam (s)", 0.5m, 60, 0.5m, 1,
            "Os segundos para o fôlego dos inimigos voltar todo.");
        Marca(nameof(GameFlowDef.JumpEnabled), "Pulo ligado", "O botão de pular faz alguma coisa. Desligado: o botão não pula.");
        Numero(nameof(GameFlowDef.CorpoSomeSegundos), "Corpo do inimigo some (s)", 0, 120, 1, 0,
            "Os segundos depois da morte até o corpo escurecer em 1 s e sumir, liberando a vaga para outro inimigo. 0 = o corpo fica.");

        Secao("💓 Índice de tensão (H3)");
        Marca("TensaoLigado", "Índice de tensão ligado",
            "Um número de 0 a 100 pela escuridão, pela vida que falta, pelos inimigos perseguindo a até 8 m e pelo tempo longe de uma sala sem inimigos. Segura a camada de tensão da música e o coração no controle.");
        Numero("TensaoPesoEscuro", "Peso da escuridão", 0, 100, 1, 0, "Quanto a luz da sala (a lanterna corta pela metade) pesa no índice.");
        Numero("TensaoPesoVida", "Peso da vida", 0, 100, 1, 0, "Quanto a vida que falta pesa.");
        Numero("TensaoPesoInimigos", "Peso dos inimigos", 0, 100, 1, 0, "Quanto pesam os inimigos que perseguem a até 8 m (cheio com 3).");
        Numero("TensaoPesoLonge", "Peso de estar longe", 0, 100, 1, 0, "Quanto pesa o tempo desde a última sala sem inimigos.");
        Numero("TensaoLongeSegundos", "Longe por inteiro (s)", 10, 3600, 10, 0, "Os segundos longe da sala segura que valem o peso inteiro.");
        Marca("TensaoInclinar", "Inclinar a câmera acima de 70", "A imagem gira de 4 a 7 graus com o índice alto (a vertigem).");
        Marca("TensaoTremer", "Tremer a mira acima de 70", "A mira treme até 2 graus com o índice alto: muda a jogabilidade.");

        Secao("🏁 Outros finais");
        _form.Children.Add(Dica($"Até {GameFlowDef.MaxOtherEndings} textos de final além do principal. O eventos.ps1s escolhe com \"final N\" (1 = o primeiro daqui, 0 = o do roteiro) antes de o jogador chegar à área do final, ou termina na hora com \"terminar\". Uma linha da caixa = uma linha da tela, até {GameFlowDef.MaxEndingLines} linhas; a fonte da BIOS não tem acento. Caixa vazia = sem esse final."));
        for (int k = 1; k <= GameFlowDef.MaxOtherEndings; k++)
        {
            var caixa = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, MinHeight = 60, FontFamily = Tema.FonteMono, FontSize = 12 };
            _controles[$"{nameof(GameFlowDef.OtherEndings)}{k}"] = caixa;
            _form.Children.Add(new TextBlock { Text = $"Final {k}", FontSize = 12, Foreground = Tema.Pincel(Tema.Texto) });
            _form.Children.Add(caixa);
        }

        var gravar = new Button
        {
            Content = "💾 Gravar",
            Background = Tema.Pincel(Tema.Verde),
            Foreground = Tema.Pincel(Tema.Fundo0),
            Padding = new Thickness(12, 4),
            Margin = new Thickness(0, 10, 0, 0),
        };
        gravar.Click += (_, _) => Gravar();
        _form.Children.Add(gravar);
        _form.Children.Add(_status);
        Content = new ScrollViewer { Content = _form };
        Ler();
    }

    /// <summary>Os controles de cada opção, pelo nome da propriedade do <see cref="GameFlowDef"/> (os finais: OtherEndings1..3).</summary>
    public IReadOnlyDictionary<string, Control> Controles => _controles;

    /// <summary>O que a última ação deixou escrito embaixo da janela.</summary>
    public string Status => _status.Text ?? "";

    private void Secao(string titulo) => _form.Children.Add(new TextBlock
    {
        Text = titulo,
        FontSize = 13,
        FontWeight = FontWeight.Bold,
        Foreground = Tema.Pincel(Tema.Azul),
        Margin = new Thickness(0, 10, 0, 2),
    });

    private static TextBlock Dica(string texto) => new()
    {
        Text = texto,
        FontSize = 11,
        Foreground = Tema.Pincel(Tema.Texto3),
        TextWrapping = TextWrapping.Wrap,
    };

    private void Marca(string nome, string rotulo, string dica)
    {
        var c = new CheckBox { Content = rotulo, FontSize = 12, Foreground = Tema.Pincel(Tema.Texto) };
        ToolTip.SetTip(c, dica);
        _controles[nome] = c;
        _form.Children.Add(c);
        _form.Children.Add(Dica(dica));
    }

    private void Numero(string nome, string rotulo, decimal min, decimal max, decimal passo, int casas, string dica)
    {
        var n = new NumericUpDown
        {
            Minimum = min,
            Maximum = max,
            Increment = passo,
            FormatString = casas == 0 ? "0" : "0.0",
            Width = 150,
            FontSize = 12,
        };
        ToolTip.SetTip(n, dica);
        _controles[nome] = n;
        var linha = new Grid { ColumnDefinitions = new ColumnDefinitions("220,Auto"), Margin = new Thickness(0, 2, 0, 0) };
        linha.Children.Add(new TextBlock { Text = rotulo, FontSize = 12, Foreground = Tema.Pincel(Tema.Texto), VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(n, 1);
        linha.Children.Add(n);
        _form.Children.Add(linha);
        _form.Children.Add(Dica(dica));
    }

    private void Escrever(string texto, bool erro)
    {
        _status.Text = texto;
        _status.Foreground = Tema.Pincel(erro ? Tema.Vermelho : Tema.Verde);
    }

    private bool Marcado(string nome) => ((CheckBox)_controles[nome]).IsChecked == true;

    private decimal Valor(string nome) => ((NumericUpDown)_controles[nome]).Value ?? ((NumericUpDown)_controles[nome]).Minimum;

    private void PorMarca(string nome, bool v) => ((CheckBox)_controles[nome]).IsChecked = v;

    private void PorNumero(string nome, double v)
    {
        var n = (NumericUpDown)_controles[nome];
        n.Value = Math.Clamp((decimal)Math.Round(v, 2), n.Minimum, n.Maximum);
    }

    /// <summary>Põe nos controles o que está no game_flow.json.</summary>
    public void Ler()
    {
        GameFlowDef f;
        try
        {
            f = GameFlowDef.Load(_pasta);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Escrever("✖ O game_flow.json não abre: " + e.Message, true);
            return;
        }
        _colunas = GameFlowDef.MaxColumnsFor(f.ScreenWidth);
        PorMarca(nameof(GameFlowDef.FlashlightShadows), f.FlashlightShadows);
        PorMarca(nameof(GameFlowDef.FlashlightFunnel), f.FlashlightFunnel);
        PorNumero(nameof(GameFlowDef.WeaponItem), f.WeaponItem);
        PorNumero(nameof(GameFlowDef.AmmoItem), f.AmmoItem);
        PorNumero(nameof(GameFlowDef.Granulacao), f.Granulacao);
        PorNumero(nameof(GameFlowDef.PlayerWalkSpeed), f.PlayerWalkSpeed);
        PorNumero(nameof(GameFlowDef.PlayerRunSpeed), f.PlayerRunSpeed);
        PorNumero(nameof(GameFlowDef.StaminaSeconds), f.StaminaSeconds);
        PorNumero(nameof(GameFlowDef.StaminaRecoverSeconds), f.StaminaRecoverSeconds);
        PorNumero(nameof(GameFlowDef.EnemyStaminaSeconds), f.EnemyStaminaSeconds);
        PorNumero(nameof(GameFlowDef.EnemyRecoverSeconds), f.EnemyRecoverSeconds);
        PorMarca(nameof(GameFlowDef.JumpEnabled), f.JumpEnabled);
        PorNumero(nameof(GameFlowDef.CorpoSomeSegundos), f.CorpoSomeSegundos);
        TensaoDef tn = f.Tensao ?? new();
        PorMarca("TensaoLigado", tn.Ligado);
        PorNumero("TensaoPesoEscuro", tn.PesoEscuro);
        PorNumero("TensaoPesoVida", tn.PesoVida);
        PorNumero("TensaoPesoInimigos", tn.PesoInimigos);
        PorNumero("TensaoPesoLonge", tn.PesoLonge);
        PorNumero("TensaoLongeSegundos", tn.LongeSegundos);
        PorMarca("TensaoInclinar", tn.InclinarCamera);
        PorMarca("TensaoTremer", tn.TremerMira);
        List<List<string>> finais = f.OtherEndings ?? [];
        for (int k = 1; k <= GameFlowDef.MaxOtherEndings; k++)
            ((TextBox)_controles[$"{nameof(GameFlowDef.OtherEndings)}{k}"]).Text = k <= finais.Count ? string.Join("\n", finais[k - 1]) : "";
    }

    /// <summary>
    /// Grava as opções da janela no game_flow.json (lido de novo do disco na hora, para não perder o que outra tela
    /// mudou). Devolve false com o motivo no <see cref="Status"/> se algo não vale.
    /// </summary>
    public bool Gravar()
    {
        decimal andar = Valor(nameof(GameFlowDef.PlayerWalkSpeed)), correr = Valor(nameof(GameFlowDef.PlayerRunSpeed));
        if (correr < andar)
        {
            Escrever("✖ Correr tem de ser igual ou mais rápido que andar.", true);
            return false;
        }
        var finais = new List<List<string>>();
        bool vazio = false;
        for (int k = 1; k <= GameFlowDef.MaxOtherEndings; k++)
        {
            string texto = ((TextBox)_controles[$"{nameof(GameFlowDef.OtherEndings)}{k}"]).Text ?? "";
            List<string> linhas = [.. texto.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')];
            while (linhas.Count > 0 && linhas[^1].Trim().Length == 0) linhas.RemoveAt(linhas.Count - 1);
            if (linhas.Count == 0)
            {
                vazio = true;
                continue;
            }
            if (vazio)
            {
                Escrever($"✖ O final {k} tem texto mas um final antes dele está vazio: o \"final N\" do eventos.ps1s conta pela ordem. Preencha os finais em seguida.", true);
                return false;
            }
            if (linhas.Count > GameFlowDef.MaxEndingLines)
            {
                Escrever($"✖ O final {k} tem {linhas.Count} linhas; cabem {GameFlowDef.MaxEndingLines}.", true);
                return false;
            }
            int longa = linhas.FindIndex(l => GameFlowDef.ForBiosFont(l).Length > _colunas);
            if (longa >= 0)
            {
                Escrever($"✖ A linha {longa + 1} do final {k} passa de {_colunas} letras (a largura da fonte da BIOS nesta tela).", true);
                return false;
            }
            finais.Add(linhas);
        }
        try
        {
            GameFlowDef f = GameFlowDef.Load(_pasta);
            f.FlashlightShadows = Marcado(nameof(GameFlowDef.FlashlightShadows));
            f.FlashlightFunnel = Marcado(nameof(GameFlowDef.FlashlightFunnel));
            f.WeaponItem = (int)Valor(nameof(GameFlowDef.WeaponItem));
            f.AmmoItem = (int)Valor(nameof(GameFlowDef.AmmoItem));
            f.Granulacao = (int)Valor(nameof(GameFlowDef.Granulacao));
            f.PlayerWalkSpeed = (float)andar;
            f.PlayerRunSpeed = (float)correr;
            f.StaminaSeconds = (float)Valor(nameof(GameFlowDef.StaminaSeconds));
            f.StaminaRecoverSeconds = (float)Valor(nameof(GameFlowDef.StaminaRecoverSeconds));
            f.EnemyStaminaSeconds = (float)Valor(nameof(GameFlowDef.EnemyStaminaSeconds));
            f.EnemyRecoverSeconds = (float)Valor(nameof(GameFlowDef.EnemyRecoverSeconds));
            f.JumpEnabled = Marcado(nameof(GameFlowDef.JumpEnabled));
            f.CorpoSomeSegundos = (int)Valor(nameof(GameFlowDef.CorpoSomeSegundos));
            f.Tensao = new TensaoDef
            {
                Ligado = Marcado("TensaoLigado"), PesoEscuro = (int)Valor("TensaoPesoEscuro"), PesoVida = (int)Valor("TensaoPesoVida"),
                PesoInimigos = (int)Valor("TensaoPesoInimigos"), PesoLonge = (int)Valor("TensaoPesoLonge"),
                LongeSegundos = (int)Valor("TensaoLongeSegundos"), InclinarCamera = Marcado("TensaoInclinar"), TremerMira = Marcado("TensaoTremer"),
            };
            if (f.Tensao.Validate() is { Count: > 0 } tp)
            {
                Escrever("✖ " + string.Join("; ", tp), true);
                return false;
            }
            f.OtherEndings = finais;
            f.Save(_pasta);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Escrever("✖ Não gravei: " + e.Message, true);
            return false;
        }
        Escrever("✔ Gravado; vale no próximo build.", false);
        return true;
    }
}
