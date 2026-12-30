using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Input;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// Aba 🎮 Controles no padrão MVVM (DT-82, R7 da fila do megaprompt, 10/11): o mapa de botões de cada ação, o
/// analógico (ligar no projeto, zona morta, função de cada eixo, correr na borda), atirar só mirando, a conferência de
/// conflitos e o que o jogo faria com o controle simulado. A tela (o trecho da aba no MainWindow.axaml) só liga os
/// campos a estas propriedades; o controle desenhado e o boneco palito ficam na janela, que avisa o view model quando o
/// controle muda (<see cref="Atualizar"/>) e ouve <see cref="Atualizado"/>. Não depende da janela: os testes usam direto.
/// </summary>
public sealed partial class ControlesViewModel : ObservableObject
{
    /// <summary>O item "sem botão" no começo de cada lista de botões.</summary>
    public const string SemBotao = "—";

    private static readonly AxisFunction[] OrdemEixos = [AxisFunction.Nada, AxisFunction.Girar, AxisFunction.Andar, AxisFunction.Lado];

    private readonly Func<PadSnapshot> _pad;
    private readonly Action<string> _log;
    private bool _carregando;

    // lidos na hora (não num campo estático): o pincel do tema é o da thread de quem usa (Tema.Pincel)
    private static IBrush Certo => Tema.Pincel("#A6E3A1");
    private static IBrush Aviso => Tema.Pincel("#F9E2AF");
    private static IBrush Erro => Tema.Pincel("#F38BA8");

    /// <param name="pad">o controle simulado agora (o desenho da aba)</param>
    /// <param name="log">o registro do Studio</param>
    public ControlesViewModel(Func<PadSnapshot> pad, Action<string> log)
    {
        _pad = pad ?? throw new ArgumentNullException(nameof(pad));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        var botoes = new List<string> { SemBotao };
        botoes.AddRange(GameControls.Buttons.Select(b => b.Label));
        Botoes = botoes;
        for (int i = 0; i < GameControls.Actions.Length; i++) Acoes.Add(new ControleAcaoLinha(this, i, Botoes));
        Carregar(ControlsFile.Defaults());
    }

    /// <summary>As escolhas da aba (o que vai para o controls.json).</summary>
    public ControlsFile Controles { get; private set; } = ControlsFile.Defaults();

    /// <summary>Os botões de cada lista: "—" e os 16 do controle.</summary>
    public IReadOnlyList<string> Botoes { get; }

    /// <summary>As funções de cada eixo do analógico, na ordem dos combos.</summary>
    public IReadOnlyList<string> Eixos { get; } = ["nada", "girar", "andar (frente/trás)", "andar de lado"];

    /// <summary>Uma linha por ação do jogador (o botão e o segundo botão da combinação).</summary>
    public ObservableCollection<ControleAcaoLinha> Acoes { get; } = [];

    [ObservableProperty] private bool _analogico;
    [ObservableProperty] private string _zonaMorta = "";
    [ObservableProperty] private int _eixoLX;
    [ObservableProperty] private int _eixoLY;
    [ObservableProperty] private int _eixoRX;
    [ObservableProperty] private int _eixoRY;
    [ObservableProperty] private bool _correrNaBorda;
    [ObservableProperty] private bool _atirarSoMirando;
    [ObservableProperty] private string _padInfo = "";
    [ObservableProperty] private string _problemas = "";
    [ObservableProperty] private IBrush _problemasCor = Certo;

    /// <summary>A ação escolhida por último (pela linha, pelo ▶ ou clicando num botão do controle); -1 = nenhuma.</summary>
    public int AcaoSelecionada { get; private set; } = -1;

    /// <summary>Os botões da ação escolhida, para o controle desenhado destacar.</summary>
    public PadButton Destaque => AcaoSelecionada >= 0 ? Controles.Mask(GameControls.Actions[AcaoSelecionada].Id) : PadButton.None;

    /// <summary>O que o jogo faria com o controle simulado (as ações, o andar e a animação).</summary>
    public ResolvedInput Resolvido => GameControls.Resolve(Controles, _pad());

    /// <summary>O estado da aba mudou (o mapa, uma opção ou o controle): a janela redesenha o boneco e o destaque.</summary>
    public event EventHandler? Atualizado;

    /// <summary>Mostra estas escolhas na aba (sem gravar nada).</summary>
    public void Carregar(ControlsFile controles)
    {
        Controles = controles ?? throw new ArgumentNullException(nameof(controles));
        _carregando = true;
        try
        {
            for (int i = 0; i < Acoes.Count; i++)
            {
                List<string> b = Controles.Bindings.GetValueOrDefault(GameControls.Actions[i].Id) ?? [];
                Acoes[i].Primeiro = IndiceDoBotao(b.ElementAtOrDefault(0));
                Acoes[i].Segundo = IndiceDoBotao(b.ElementAtOrDefault(1));
            }
            Analogico = Controles.Analog.Enabled;
            ZonaMorta = Controles.Analog.DeadzonePercent.ToString(CultureInfo.InvariantCulture);
            EixoLX = Array.IndexOf(OrdemEixos, Controles.Analog.LeftX);
            EixoLY = Array.IndexOf(OrdemEixos, Controles.Analog.LeftY);
            EixoRX = Array.IndexOf(OrdemEixos, Controles.Analog.RightX);
            EixoRY = Array.IndexOf(OrdemEixos, Controles.Analog.RightY);
            CorrerNaBorda = Controles.Analog.RunAtEdge;
            AtirarSoMirando = Controles.FireNeedsAim;
        }
        finally
        {
            _carregando = false;
        }
        Atualizar();
    }

    private static int IndiceDoBotao(string? id) => id == null ? 0 : Array.FindIndex(GameControls.Buttons, b => b.Id == id) + 1;

    /// <summary>Troca os botões de uma ação (ids do controls.json; null = sem).</summary>
    public void TrocarBotoes(string acaoId, string? primeiro, string? segundo)
    {
        int i = GameControls.ActionIndex(acaoId);
        if (i < 0) throw new ArgumentException("ação desconhecida", nameof(acaoId));
        Acoes[i].Primeiro = IndiceDoBotao(primeiro);
        Acoes[i].Segundo = IndiceDoBotao(segundo);
        LinhaMudou(i); // mesmo sem mudar (os mesmos botões), a ação fica escolhida e a conferência refeita
    }

    /// <summary>Uma linha mudou na tela: os botões dela vão para o mapa.</summary>
    internal void LinhaMudou(int indice)
    {
        if (_carregando) return;
        ControleAcaoLinha l = Acoes[indice];
        var ids = new List<string>();
        foreach (int b in new[] { l.Primeiro, l.Segundo })
        {
            if (b > 0) ids.Add(GameControls.Buttons[b - 1].Id);
        }
        Controles.Bindings[GameControls.Actions[indice].Id] = ids;
        AcaoSelecionada = indice;
        Atualizar();
    }

    partial void OnAnalogicoChanged(bool value) => Opcao(() => Controles.Analog.Enabled = value);

    partial void OnCorrerNaBordaChanged(bool value) => Opcao(() => Controles.Analog.RunAtEdge = value);

    partial void OnAtirarSoMirandoChanged(bool value) => Opcao(() => Controles.FireNeedsAim = value);

    partial void OnEixoLXChanged(int value) => Opcao(() => Controles.Analog.LeftX = Eixo(value, Controles.Analog.LeftX));

    partial void OnEixoLYChanged(int value) => Opcao(() => Controles.Analog.LeftY = Eixo(value, Controles.Analog.LeftY));

    partial void OnEixoRXChanged(int value) => Opcao(() => Controles.Analog.RightX = Eixo(value, Controles.Analog.RightX));

    partial void OnEixoRYChanged(int value) => Opcao(() => Controles.Analog.RightY = Eixo(value, Controles.Analog.RightY));

    private static AxisFunction Eixo(int indice, AxisFunction antes) => indice >= 0 && indice < OrdemEixos.Length ? OrdemEixos[indice] : antes;

    private void Opcao(Action aplicar)
    {
        if (_carregando) return;
        aplicar();
        Atualizar();
    }

    /// <summary>Lê a zona morta digitada (5..60%). Fora disso, recusa e volta ao valor anterior.</summary>
    public bool AplicarZonaMorta()
    {
        if (int.TryParse(ZonaMorta, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) && v is >= 5 and <= 60)
        {
            Controles.Analog.DeadzonePercent = v;
            Atualizar();
            return true;
        }
        _log("✖ Zona morta deve ser um número de 5 a 60 (%).");
        ZonaMorta = Controles.Analog.DeadzonePercent.ToString(CultureInfo.InvariantCulture);
        return false;
    }

    /// <summary>Volta aos controles padrão (ainda sem gravar).</summary>
    [RelayCommand]
    public void Padrao()
    {
        Carregar(ControlsFile.Defaults());
        _log("🎮 Controles voltaram ao padrão (ainda não salvos).");
    }

    /// <summary>Grava o controls.json na pasta do projeto. Com erro no mapa, não grava e devolve false.</summary>
    public bool Gravar(string pastaDoProjeto)
    {
        AplicarZonaMorta();
        var (erros, _) = GameControls.Check(Controles);
        if (erros.Count > 0)
        {
            foreach (string e in erros) _log("✖ Controles: " + e);
            Atualizar();
            return false;
        }
        Controles.Save(pastaDoProjeto);
        return true;
    }

    /// <summary>
    /// Os botões que o ▶ de uma ação aperta no controle (e o que ela precisa: andar para correr, mirar para atirar); a
    /// ação fica escolhida.
    /// </summary>
    public PadButton BotoesParaMostrar(int indice)
    {
        GameActionDef a = GameControls.Actions[indice];
        PadButton m = Controles.Mask(a.Id);
        if (a.Id == "CORRER") m |= Controles.Mask("FRENTE");
        if (a.Id == "ATIRAR" && Controles.FireNeedsAim) m |= Controles.Mask("MIRAR");
        AcaoSelecionada = indice;
        return m;
    }

    /// <summary>Um botão do controle desenhado foi clicado: escolhe a ação que usa esse botão.</summary>
    public void BotaoClicado(PadButton b)
    {
        AcaoSelecionada = Array.FindIndex(GameControls.Actions, a => (Controles.Mask(a.Id) & b) != 0);
        Atualizar();
    }

    /// <summary>O ▶ de uma linha: a janela aperta os botões no controle desenhado.</summary>
    public event EventHandler<int>? MostrarPedido;

    internal void PedirMostrar(int indice) => MostrarPedido?.Invoke(this, indice);

    /// <summary>Recalcula o que o jogo faria com o controle simulado e a conferência do mapa.</summary>
    public void Atualizar()
    {
        ResolvedInput r = Resolvido;
        PadSnapshot pad = _pad();
        var seguradas = GameControls.Actions.Where((_, i) => (r.Held & (1u << i)) != 0).Select(a => a.Label).ToList();
        var apertados = GameControls.Buttons.Where(b => (pad.Pressed & b.Button) != 0).Select(b => b.Label).ToList();
        static string Pct(int q) => (q * 100 / 4096).ToString(CultureInfo.InvariantCulture) + "%";
        PadInfo =
            $"Apertados: {(apertados.Count == 0 ? "nada" : string.Join(" + ", apertados))}{(pad.AnalogMode ? " · ANALOG ligado" : string.Empty)}\n" +
            $"Ações: {(seguradas.Count == 0 ? "nenhuma" : string.Join(", ", seguradas))}\n" +
            $"Frente {Pct(r.Forward)} · lado {Pct(r.Side)} · giro {Pct(r.Turn)}{(r.Run ? " · correndo" : string.Empty)}" +
            (pad.AnalogMode && !Controles.Analog.Enabled ? "\n(o analógico está desligado no projeto: o jogo ignora os direcionais)" : string.Empty);
        var (erros, avisos) = GameControls.Check(Controles);
        Problemas = erros.Count + avisos.Count == 0
            ? "✔ Mapa de botões sem conflitos."
            : string.Join("\n", erros.Select(x => "✖ " + x).Concat(avisos.Select(x => "⚠ " + x)));
        ProblemasCor = erros.Count > 0 ? Erro : avisos.Count > 0 ? Aviso : Certo;
        Atualizado?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>Uma ação do jogador na aba Controles: o nome, a dica e os dois botões (o índice na lista, 0 = sem).</summary>
public sealed partial class ControleAcaoLinha : ObservableObject
{
    private readonly ControlesViewModel _dono;

    internal ControleAcaoLinha(ControlesViewModel dono, int indice, IReadOnlyList<string> botoes)
    {
        _dono = dono;
        Indice = indice;
        Botoes = botoes;
        GameActionDef a = GameControls.Actions[indice];
        Nome = a.Label;
        Dica = $"{a.Help}. Animação: {a.Clip}.";
    }

    public int Indice { get; }

    public string Nome { get; }

    public string Dica { get; }

    public IReadOnlyList<string> Botoes { get; }

    [ObservableProperty] private int _primeiro;
    [ObservableProperty] private int _segundo;

    partial void OnPrimeiroChanged(int value) => _dono.LinhaMudou(Indice);

    partial void OnSegundoChanged(int value) => _dono.LinhaMudou(Indice);

    /// <summary>O ▶: aperta estes botões no controle e mostra a animação.</summary>
    [RelayCommand]
    private void Mostrar() => _dono.PedirMostrar(Indice);
}
