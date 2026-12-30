using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Input;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// O painel 🎯 Ação do objeto: clique no modelo no Viewport e escolha o que ele faz no jogo quando o jogador aperta o botão de
/// interagir (ou entra numa área): mostrar uma mensagem, pegar item com fala opcional, abrir porta, cadeado, travessia,
/// fala em cena/área ou puzzles/enigmas interativos (7 arquétipos).
/// </summary>
public sealed class AcaoObjetoPanel : UserControl
{
    private static readonly IBrush Cinza = Tema.Pincel("#A6ADC8");
    private static readonly IBrush Erro = Tema.Pincel("#F38BA8");
    private static readonly IBrush Certo = Tema.Pincel("#A6E3A1");
    private static readonly IBrush Destaque = Tema.Pincel("#89B4FA");
    private const string EstiloDoJogo = "(o estilo do jogo)";
    private const string SemTextura = "(visual padrão colorido)";
    private const string SemPorta = "(nenhuma porta)";
    private const string EstaSala = "(esta sala)";

    private readonly MainWindow _w;
    private readonly TextBlock _objeto = new() { FontSize = 11, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap };
    internal readonly ComboBox _acao = new()
    {
        FontSize = 11,
        MinWidth = 220,
        SelectedIndex = 0,
        ItemsSource = new[]
        {
            "💬 Mostrar mensagem",
            "🔑 Pegar item (+ fala opcional)",
            "🚪 Abrir porta",
            "🔒 Cadeado com chaves",
            "🪝 Gancho (voar até um ponto)",
            "🗣️ Fala do personagem (cena / área)",
            "🧩 Puzzle / Enigma interativo (7 tipos)",
        },
    };
    private readonly StackPanel _campos = new() { Spacing = 3 };
    internal readonly TextBlock _mensagem = new() { FontSize = 11, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _lista = new() { Spacing = 2 };

    // 0: mensagem
    internal readonly TextBox _l1 = Campo("NÃO HÁ NADA DE INTERESSANTE AQUI."), _l2 = Campo(""), _l3 = Campo("");
    internal readonly ComboBox _estilo = new() { FontSize = 11, MinWidth = 170 };

    // 1: item + fala opcional
    internal readonly TextBox _nomeItem = Campo("CHAVE");
    internal readonly NumericUpDown _numeroItem = Numero(1, WorldInteractionDef.MaxItemId);
    internal readonly TextBox _itemFala1 = Campo(""), _itemFala2 = Campo("");
    internal readonly ComboBox _itemTimbre = new() { FontSize = 11, MinWidth = 170, ItemsSource = AcoesObjeto.TimbresVoz, SelectedIndex = 1 };
    internal readonly TextBox _itemAudio = Campo("");

    // 2: porta
    internal readonly ComboBox _destino = new() { FontSize = 11, MinWidth = 170 };
    internal readonly NumericUpDown _cx = Numero(-31, 31, 0.1m, "0.0"), _cy = Numero(-31, 31, 0.1m, "0.0"), _cz = Numero(-31, 31, 0.1m, "0.0");
    internal readonly NumericUpDown _trancaItem = Numero(0, WorldInteractionDef.MaxItemId);
    internal readonly TextBox _textoTrancada = Campo("A PORTA ESTÁ TRANCADA.");
    internal readonly CheckBox _modeloGira = new() { Content = "O modelo gira ao abrir", FontSize = 11, IsChecked = true };
    internal readonly NumericUpDown _graus = Numero(-180, 180);

    // 3: cadeado
    internal readonly TextBox _chaves = Campo("1");
    internal readonly CheckBox _gasta = new() { Content = "Abrir gasta as chaves", FontSize = 11 };
    internal readonly NumericUpDown _flag = Numero(0, 255);
    internal readonly TextBox _cena = Campo("");
    internal readonly TextBox _falta = Campo("PRECISO DA CHAVE."), _abriu = Campo("ABRIU.");
    internal readonly ComboBox _portaTrancada = new() { FontSize = 11, MinWidth = 170 };

    // 4: gancho
    internal readonly TextBox _nomeGancho = Campo("GANCHO");
    internal readonly ComboBox _salaGancho = new() { FontSize = 11, MinWidth = 170 };
    internal readonly NumericUpDown _gx = Numero(-31, 31, 0.1m, "0.0"), _gy = Numero(-31, 31, 0.1m, "0.0"), _gz = Numero(-31, 31, 0.1m, "0.0");
    internal readonly NumericUpDown _arco = Numero(0, 16, 0.5m, "0.0"), _quadros = Numero(10, 600, 5m);

    // 5: fala em cena / área
    internal readonly CheckBox _falaAoEntrar = new() { Content = "Falar automaticamente ao entrar na área (senão ao interagir)", FontSize = 11, IsChecked = true };
    internal readonly CheckBox _falaUmaVez = new() { Content = "Falar apenas uma vez (salvo no Memory Card)", FontSize = 11, IsChecked = true };
    internal readonly TextBox _falaL1 = Campo("QUE LUGAR ESTRANHO..."), _falaL2 = Campo(""), _falaL3 = Campo("");
    internal readonly ComboBox _falaTimbre = new() { FontSize = 11, MinWidth = 170, ItemsSource = AcoesObjeto.TimbresVoz, SelectedIndex = 1 };
    internal readonly TextBox _falaAudio = Campo("");
    internal readonly NumericUpDown _falaFlag = Numero(0, 255);
    internal readonly TextBox _falaCena = Campo("");

    // 6: puzzle / enigma (7 tipos)
    internal readonly ComboBox _enigmaTipo = new()
    {
        FontSize = 11,
        MinWidth = 220,
        ItemsSource = AcoesObjeto.EnigmaModelos.Select(m => m.Rotulo).ToList(),
        SelectedIndex = 2,
    };
    internal readonly TextBlock _enigmaDesc = new() { FontSize = 10, Foreground = Destaque, TextWrapping = TextWrapping.Wrap };
    internal readonly TextBlock _enigmaFmt = new() { FontSize = 10, Foreground = Cinza, TextWrapping = TextWrapping.Wrap };
    internal readonly TextBox _enigmaTitulo = Campo("");
    internal readonly TextBox _enigmaDados = Campo("");
    internal readonly TextBox _enigmaDica = Campo("");
    internal readonly ComboBox _enigmaTextura = new() { FontSize = 11, MinWidth = 220 };
    internal readonly NumericUpDown _enigmaItem = Numero(0, WorldInteractionDef.MaxItemId);
    internal readonly NumericUpDown _enigmaFlag = Numero(0, 255);
    internal readonly TextBox _enigmaCena = Campo("");
    internal readonly TextBox _enigmaFala = Campo("");
    internal readonly ComboBox _enigmaTimbre = new() { FontSize = 11, MinWidth = 170, ItemsSource = AcoesObjeto.TimbresVoz, SelectedIndex = 1 };
    internal readonly TextBox _enigmaAudio = Campo("");

    // o botão
    internal readonly ComboBox _botao = new() { FontSize = 11, MinWidth = 120, ItemsSource = new[] { "XIS", "QUADRADO", "CIRCULO", "TRIANGULO" } };
    private bool _carregando;

    public AcaoObjetoPanel(MainWindow w)
    {
        _w = w;
        _graus.Value = 90;
        _arco.Value = 1;
        _quadros.Value = 60;
        var s = new StackPanel { Spacing = 4 };
        s.Children.Add(_objeto);
        s.Children.Add(Rotulo("Quando o jogador chegar perto e apertar o botão (ou entrar na área):"));
        s.Children.Add(_acao);
        s.Children.Add(_campos);
        var aplicar = new Button { Content = "✔ Pôr no modelo", FontSize = 11, FontWeight = FontWeight.Bold, Padding = new Thickness(8, 3) };
        aplicar.Click += (_, _) => Aplicar();
        s.Children.Add(aplicar);
        s.Children.Add(_mensagem);
        s.Children.Add(Rotulo("Botão de interagir (quem já usava esse botão fica com o antigo):"));
        s.Children.Add(_botao);
        s.Children.Add(Rotulo("O que esta sala já faz:"));
        s.Children.Add(_lista);
        Content = s;
        _acao.SelectionChanged += (_, _) => MostrarCampos();
        _enigmaTipo.SelectionChanged += (_, _) => AtualizarAjudaEnigma(preencherVazio: true);
        _botao.SelectionChanged += (_, _) => TrocarBotao();
        MontarCampos();
        AplicarExemploEnigma();
    }

    private static TextBox Campo(string t) => new() { Text = t, FontSize = 11, Margin = new Thickness(1) };

    private static NumericUpDown Numero(decimal min, decimal max, decimal passo = 1, string formato = "0") =>
        new() { Minimum = min, Maximum = max, Increment = passo, FormatString = formato, FontSize = 11, Width = 118, Margin = new Thickness(1), Value = min > 0 ? min : 0 };

    private static TextBlock Rotulo(string t) => new() { Text = t, FontSize = 11, Foreground = Cinza, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

    private static WrapPanel Linha(params Control[] c)
    {
        var w = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (Control x in c) w.Children.Add(x);
        return w;
    }

    private static Button Botao(string t, Action a)
    {
        var b = new Button { Content = t, FontSize = 11, Padding = new Thickness(6, 2), Margin = new Thickness(2, 1) };
        b.Click += (_, _) => a();
        return b;
    }

    /// <summary>Os sete grupos de campos ficam montados: trocar de ação só mostra o escolhido.</summary>
    private void MontarCampos()
    {
        StackPanel G(params Control[] c)
        {
            var g = new StackPanel { Spacing = 3 };
            foreach (Control x in c) g.Children.Add(x);
            _campos.Children.Add(g);
            return g;
        }
        // 0: mensagem
        G(Rotulo($"Texto (até 3 linhas de {GameFlowDef.MaxColumns} letras):"), _l1, _l2, _l3,
            Rotulo("Estilo (a fonte, a cor, o tamanho e o efeito):"), _estilo, Botao("🔤 Criar ou editar estilos", _w.AbrirFontes));
        // 1: item + fala opcional
        G(Rotulo("Nome do item:"), _nomeItem, Linha(Rotulo("número"), _numeroItem),
            Rotulo("O modelo some da sala quando o jogador pega."),
            Rotulo("🗣️ Fala do personagem ao pegar (opcional):"), _itemFala1, _itemFala2,
            Rotulo("Timbre de voz sintética:"), _itemTimbre,
            Rotulo("Áudio de voz no banco SPU (ex: VOZ_CHAVE; opcional):"),
            Linha(_itemAudio, Botao("🎙 Estúdio de Dublagem", () => _w.AbrirEditorSom().Show(_w))));
        // 2: porta
        G(Rotulo("Leva para a sala:"), _destino,
            Rotulo("Onde o jogador chega na outra sala (metros):"), Linha(Rotulo("X"), _cx, Rotulo("Y"), _cy, Rotulo("Z"), _cz),
            Linha(Rotulo("trancada pelo item (0 = aberta)"), _trancaItem), Rotulo("Mensagem de trancada:"), _textoTrancada,
            _modeloGira, Linha(Rotulo("graus"), _graus), Botao("📍 Pôr a origem na dobradiça", () => Dizer(_w.OrigemNaDobradica(), "A porta agora gira pela borda.")));
        // 3: cadeado
        G(Rotulo($"Números dos itens que abrem, separados por espaço (até {WorldInteractionDef.MaxChaves} chaves):"), _chaves, _gasta,
            Rotulo("Destranca a porta para a sala:"), _portaTrancada,
            Rotulo("Mensagem sem as chaves:"), _falta, Rotulo("Mensagem ao abrir:"), _abriu,
            Linha(Rotulo("liga a flag do puzzle (0 = nenhuma)"), _flag), Rotulo("Cena de perto ao abrir (o id da cutscene; vazio = nenhuma):"), _cena);
        // 4: gancho
        G(Rotulo("O jogador aperta o botão perto deste modelo e voa até o destino. Serve para gancho, tirolesa ou salto longo."),
            Rotulo("Vai para a sala:"), _salaGancho,
            Rotulo("Destino (metros; em outra sala, nas coordenadas dela):"), Linha(Rotulo("X"), _gx, Rotulo("Y"), _gy, Rotulo("Z"), _gz),
            Botao("📍 Usar o pé do modelo selecionado", UsarPe),
            Linha(Rotulo("arco (m)"), _arco, Rotulo("quadros (60 = 1 s)"), _quadros),
            Rotulo("Nome da ação:"), _nomeGancho, Rotulo("Selecione de novo o modelo de onde o jogador sai antes de pôr."));
        // 5: fala em cena / área
        G(_falaAoEntrar, _falaUmaVez,
            Rotulo($"Fala do personagem (até 3 linhas de {GameFlowDef.MaxColumns} letras):"), _falaL1, _falaL2, _falaL3,
            Rotulo("Timbre de voz sintética (por fonemas):"), _falaTimbre,
            Rotulo("Áudio gravado / IA no banco SPU (nome sem espaço; vazio = só texto/timbre):"),
            Linha(_falaAudio, Botao("🎙 Gravar / Aplicar efeitos de voz", () => _w.AbrirEditorSom().Show(_w))),
            Linha(Rotulo("ligar flag (0 = auto)"), _falaFlag),
            Rotulo("Disparar cutscene após a fala (ID da cena; vazio = nenhuma):"), _falaCena);
        // 6: puzzle / enigma
        G(Rotulo("Tipo de puzzle / problema lógico:"), _enigmaTipo,
            _enigmaDesc, _enigmaFmt,
            Botao("✨ Preencher exemplo pronto para este tipo", AplicarExemploEnigma),
            Rotulo("Título do puzzle:"), _enigmaTitulo,
            Rotulo("Configuração / Solução:"), _enigmaDados,
            Rotulo("Dica no rodapé (opcional):"), _enigmaDica,
            Rotulo("🎨 Textura / Skin do puzzle (fundo ou peças 3x3 no Deslizante):"), _enigmaTextura,
            Rotulo("🎁 Recompensa ao resolver:"),
            Linha(Rotulo("entregar item (0=nenhum)"), _enigmaItem, Rotulo("ligar flag (0=auto)"), _enigmaFlag),
            Rotulo("Cutscene ao resolver (ID; opcional):"), _enigmaCena,
            Rotulo("Fala do personagem ao resolver (opcional):"), _enigmaFala,
            Rotulo("Timbre da fala:"), _enigmaTimbre,
            Rotulo("Áudio de voz ao resolver (opcional):"), _enigmaAudio);
        MostrarCampos();
    }

    private void MostrarCampos()
    {
        for (int i = 0; i < _campos.Children.Count; i++) _campos.Children[i].IsVisible = i == _acao.SelectedIndex;
    }

    private void AtualizarAjudaEnigma(bool preencherVazio)
    {
        int idx = Math.Clamp(_enigmaTipo.SelectedIndex, 0, AcoesObjeto.EnigmaModelos.Count - 1);
        EnigmaModelo m = AcoesObjeto.EnigmaModelos[idx];
        _enigmaDesc.Text = m.Descricao;
        _enigmaFmt.Text = "Formato: " + m.FormatoDados;
        if (preencherVazio && string.IsNullOrWhiteSpace(_enigmaDados.Text))
            AplicarExemploEnigma();
    }

    /// <summary>Preenche título, solução e dica prontos para o arquétipo de puzzle selecionado.</summary>
    internal void AplicarExemploEnigma()
    {
        int idx = Math.Clamp(_enigmaTipo.SelectedIndex, 0, AcoesObjeto.EnigmaModelos.Count - 1);
        EnigmaModelo m = AcoesObjeto.EnigmaModelos[idx];
        _enigmaTitulo.Text = m.ExemploTitulo;
        _enigmaDados.Text = m.ExemploDados;
        _enigmaDica.Text = m.ExemploDica;
        AtualizarAjudaEnigma(preencherVazio: false);
    }

    /// <summary>Lê o objeto clicado, as salas e os estilos de novo.</summary>
    public void Recarregar()
    {
        _carregando = true;
        try
        {
            string? nome = _w.NomeDoObjetoAtivo;
            _objeto.Text = nome != null ? $"Modelo: {nome}" : "Clique num modelo no Viewport.";
            _objeto.Foreground = nome != null ? Certo : Erro;
            object? e = _estilo.SelectedItem;
            var estilos = new List<string> { EstiloDoJogo };
            estilos.AddRange(MainWindow.EstilosDeTexto());
            _estilo.ItemsSource = estilos;
            _estilo.SelectedItem = e is string x && estilos.Contains(x) ? x : EstiloDoJogo;
            object? tx = _enigmaTextura.SelectedItem;
            var texturas = new List<string> { SemTextura };
            texturas.AddRange(MainWindow.TexturasDoProjeto());
            _enigmaTextura.ItemsSource = texturas;
            _enigmaTextura.SelectedItem = tx is string t && texturas.Contains(t) ? t : SemTextura;
            var salas = _w.SalasParaPorta.Select(s => $"{s.Id}: {s.Nome}").ToList();
            _destino.ItemsSource = salas;
            if (_destino.SelectedIndex < 0 && salas.Count > 0) _destino.SelectedIndex = 0;
            var portas = new List<string> { SemPorta };
            portas.AddRange(salas);
            _portaTrancada.ItemsSource = portas;
            if (_portaTrancada.SelectedIndex < 0) _portaTrancada.SelectedIndex = 0;
            var destinos = new List<string> { EstaSala };
            destinos.AddRange(salas);
            _salaGancho.ItemsSource = destinos;
            if (_salaGancho.SelectedIndex < 0) _salaGancho.SelectedIndex = 0;
            _numeroItem.Value = Math.Max((byte)1, _w.ProximoItemLivre());
            _botao.SelectedItem = MainWindow.BotaoDeInteragirAtual();
            _lista.Children.Clear();
            foreach (ItemDaSala i in _w.AcoesDaSala())
            {
                _lista.Children.Add(Linha(Botao("✖ Tirar", () =>
                {
                    i.Tirar();
                    Recarregar();
                }), Rotulo(i.Texto)));
            }
        }
        finally
        {
            _carregando = false;
        }
    }

    private static uint IdDa(object? item) => item is string s && s.Contains(':', StringComparison.Ordinal) && uint.TryParse(s[..s.IndexOf(':', StringComparison.Ordinal)], out uint id) ? id : 0;

    private static float F(NumericUpDown n) => (float)(n.Value ?? 0);

    /// <summary>Põe a ação escolhida no modelo ativo.</summary>
    internal void Aplicar()
    {
        string? erro = _acao.SelectedIndex switch
        {
            0 => _w.AcaoMensagem([_l1.Text ?? "", _l2.Text ?? "", _l3.Text ?? ""], _estilo.SelectedItem is string e && e != EstiloDoJogo ? e : string.Empty),
            1 => _w.AcaoItem((_nomeItem.Text ?? "").Trim(), (byte)(_numeroItem.Value ?? 1), [_itemFala1.Text ?? "", _itemFala2.Text ?? ""], Math.Max(0, _itemTimbre.SelectedIndex), _itemAudio.Text ?? ""),
            2 => _w.AcaoPorta(IdDa(_destino.SelectedItem), [F(_cx), F(_cy), F(_cz)], (byte)(_trancaItem.Value ?? 0), _textoTrancada.Text ?? "", (int)(_graus.Value ?? 90), _modeloGira.IsChecked == true),
            4 => _w.AcaoTravessia(_nomeGancho.Text ?? "", [F(_gx), F(_gy), F(_gz)], IdDa(_salaGancho.SelectedItem), F(_arco), (int)(_quadros.Value ?? 60)),
            5 => _w.AcaoFalaCena([_falaL1.Text ?? "", _falaL2.Text ?? "", _falaL3.Text ?? ""], Math.Max(0, _falaTimbre.SelectedIndex), _falaAudio.Text ?? "", _falaAoEntrar.IsChecked == true, _falaUmaVez.IsChecked == true, (byte)(_falaFlag.Value ?? 0), _falaCena.Text ?? ""),
            6 => _w.AcaoEnigma(Math.Max(0, _enigmaTipo.SelectedIndex), _enigmaTitulo.Text ?? "", _enigmaDados.Text ?? "", _enigmaDica.Text ?? "", (byte)(_enigmaItem.Value ?? 0), (byte)(_enigmaFlag.Value ?? 0), _enigmaCena.Text ?? "", _enigmaFala.Text ?? "", Math.Max(0, _enigmaTimbre.SelectedIndex), _enigmaAudio.Text ?? "", _enigmaTextura.SelectedItem is string tex && tex != SemTextura ? tex : ""),
            _ => Cadeado(),
        };
        Dizer(erro, "Pronto: o modelo faz isso no jogo.");
        Recarregar();
    }

    private void UsarPe()
    {
        if (_w.PeDoObjetoAtivo() is not { } p)
        {
            Dizer("Clique no modelo do destino primeiro.", "");
            return;
        }
        (_gx.Value, _gy.Value, _gz.Value) = ((decimal)p[0], (decimal)p[1], (decimal)p[2]);
        Dizer(null, "Destino marcado. Agora selecione o modelo de onde o jogador sai e clique em Pôr no modelo.");
    }

    private string? Cadeado()
    {
        var chaves = new List<byte>();
        foreach (string t in (_chaves.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!byte.TryParse(t, out byte k)) return $"'{t}' não é um número de item.";
            chaves.Add(k);
        }
        return _w.AcaoCadeado(chaves, _gasta.IsChecked == true, (byte)(_flag.Value ?? 0), (_cena.Text ?? "").Trim(), _falta.Text ?? "", _abriu.Text ?? "", IdDa(_portaTrancada.SelectedItem));
    }

    private void TrocarBotao()
    {
        if (_carregando || _botao.SelectedItem is not string b) return;
        Dizer(MainWindow.BotaoDeInteragir(b), $"Interagir agora é {GameControls.ButtonById(b)?.Id ?? b}.");
    }

    private void Dizer(string? erro, string certo)
    {
        _mensagem.Text = erro != null ? "✖ " + erro : "✔ " + certo;
        _mensagem.Foreground = erro != null ? Erro : Certo;
    }
}
