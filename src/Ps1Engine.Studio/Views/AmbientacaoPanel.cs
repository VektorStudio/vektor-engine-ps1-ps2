using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Silicon;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio.Views;

/// <summary>Uma linha da lista do que está na sala: o texto e o que acontece ao tirar.</summary>
public sealed record ItemDaSala(string Texto, Action Tirar);

/// <summary>
/// O painel 🌄 Ambientação da aba do Viewport: pôr e tirar, à mão, tudo o que faz o clima de uma sala do PS1, com o número exato.
/// Cada campo só aceita o que a engine aceita (<see cref="AmbienteSala.Validar"/>); o que não passa não entra na sala e a
/// mensagem diz o limite. O Viewport mostra na hora, sem abrir o jogo.
/// </summary>
public sealed class AmbientacaoPanel : UserControl
{
    private static readonly IBrush Texto = Tema.Pincel("#A6ADC8");
    private static readonly IBrush Erro = Tema.Pincel("#F38BA8");
    private static readonly IBrush Certo = Tema.Pincel("#A6E3A1");

    private readonly Func<AmbienteSala?> _ler;
    private readonly Action<AmbienteSala, string> _gravar;
    private readonly Func<IReadOnlyList<(uint Id, string Nome, AmbienteSala Ambiente)>> _salas;
    private readonly Func<IReadOnlyList<ItemDaSala>> _itens;
    private readonly Action _porObjeto;
    private readonly Func<string> _projeto;
    private bool _carregando;

    internal readonly TextBlock _mensagem = new() { FontSize = 11, TextWrapping = TextWrapping.Wrap };
    internal readonly ComboBox _receita = new() { FontSize = 11, MinWidth = 140 };
    private readonly ComboBox _copiar = new() { FontSize = 11, MinWidth = 140 };
    private readonly TextBox _nomeReceita = new() { FontSize = 11, Width = 110, Watermark = "nome" };
    private readonly ComboBox _atmosfera = new() { FontSize = 11, MinWidth = 150 };
    internal readonly CheckBox _neblina = Marca("Neblina própria");
    internal readonly NumericUpDown _perto = Numero(0.1m, 63, 0.1m, "0.0"), _longe = Numero(0.1m, 63, 0.1m, "0.0");
    private readonly CheckBox _corNeblina = Marca("Cor própria da neblina");
    private readonly NumericUpDown _corR = Numero(0, 255), _corG = Numero(0, 255), _corB = Numero(0, 255);
    internal readonly CheckBox _clima = Marca("Clima");
    private readonly ComboBox _climaTipo = new() { FontSize = 11, MinWidth = 80, ItemsSource = new[] { "Chuva", "Neve", "Folhas" } };
    internal readonly NumericUpDown _intensidade = Numero(0, 100), _ventoX = Numero(-20, 20, 0.5m, "0.0"), _ventoZ = Numero(-20, 20, 0.5m, "0.0");
    private readonly CheckBox _imagem = Marca("Neblina em imagem (a camada que anda com o vento)");
    private readonly TextBlock _pocas = new() { FontSize = 11, Foreground = Texto, VerticalAlignment = VerticalAlignment.Center };
    private readonly NumericUpDown _luzR = Numero(0, 200), _luzG = Numero(0, 200), _luzB = Numero(0, 200);
    private readonly NumericUpDown _ambR = Numero(0, 200), _ambG = Numero(0, 200), _ambB = Numero(0, 200);
    private readonly TextBlock _pontos = new() { FontSize = 11, Foreground = Texto, VerticalAlignment = VerticalAlignment.Center };
    private readonly CheckBox _ecoManual = Marca("Eco à mão (desmarcado: pelo tamanho da sala)");
    private readonly ComboBox _eco = new() { FontSize = 11, MinWidth = 150, ItemsSource = SpuReverbPresets.Names };
    private readonly NumericUpDown _som = Numero(0, uint.MaxValue), _faixa = Numero(0, 99);
    internal readonly StackPanel _lista = new() { Spacing = 2 };

    public AmbientacaoPanel(Func<AmbienteSala?> ler, Action<AmbienteSala, string> gravar, Func<IReadOnlyList<(uint, string, AmbienteSala)>> salas,
        Func<IReadOnlyList<ItemDaSala>> itens, Action porObjeto, Func<string> projeto)
    {
        (_ler, _gravar, _salas, _itens, _porObjeto, _projeto) = (ler, gravar, salas, itens, porObjeto, projeto);
        _atmosfera.ItemsSource = Ps1AtmospherePresets.All.Select(p => p.Name).ToList();
        Content = Montar();
        foreach (CheckBox c in new[] { _neblina, _corNeblina, _clima, _imagem, _ecoManual }) c.IsCheckedChanged += (_, _) => Editou();
        foreach (NumericUpDown n in new[] { _perto, _longe, _corR, _corG, _corB, _intensidade, _ventoX, _ventoZ, _luzR, _luzG, _luzB, _ambR, _ambG, _ambB, _som, _faixa })
            n.ValueChanged += (_, _) => Editou();
        foreach (ComboBox c in new[] { _atmosfera, _climaTipo, _eco }) c.SelectionChanged += (_, _) => Editou();
    }

    private static CheckBox Marca(string t) => new() { Content = t, FontSize = 11, MinHeight = 22 };

    private static NumericUpDown Numero(decimal min, decimal max, decimal passo = 1, string formato = "0") =>
        new() { Minimum = min, Maximum = max, Increment = passo, FormatString = formato, FontSize = 11, Width = 118, Margin = new Avalonia.Thickness(1), ParsingNumberStyle = NumberStyles.Number };

    private static TextBlock Rotulo(string t) => new() { Text = t, FontSize = 11, Foreground = Texto, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };

    private static WrapPanel Linha(params Control[] c)
    {
        var w = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (Control x in c) w.Children.Add(x);
        return w;
    }

    private static Button Botao(string t, Action a)
    {
        var b = new Button { Content = t, FontSize = 11, Padding = new Avalonia.Thickness(6, 2), Margin = new Avalonia.Thickness(2, 1) };
        b.Click += (_, _) => a();
        return b;
    }

    private StackPanel Montar()
    {
        var s = new StackPanel { Spacing = 3 };
        void Por(params Control[] c)
        {
            foreach (Control x in c) s.Children.Add(x);
        }
        Por(Rotulo("Receita pronta (o que ela não cita fica como está):"), Linha(_receita, Botao("Aplicar", AplicarReceita)));
        Por(Rotulo("Copiar de outra sala (as poças e as luzes pontuais desta ficam):"), Linha(_copiar, Botao("Copiar", CopiarSala)));
        Por(Linha(_nomeReceita, Botao("Guardar como receita", GuardarReceita)));
        Por(Rotulo("Atmosfera:"), _atmosfera);
        Por(_neblina, Linha(Rotulo("começa (m)"), _perto, Rotulo("fecha (m)"), _longe));
        Por(_corNeblina, Linha(Rotulo("R"), _corR, Rotulo("G"), _corG, Rotulo("B"), _corB));
        Por(_clima, Linha(_climaTipo, Rotulo("força"), _intensidade), Linha(Rotulo("vento X"), _ventoX, Rotulo("Z"), _ventoZ));
        Por(_imagem);
        Por(Linha(_pocas, Botao("Tirar as poças", () => Mudar(a => a.Pocas = null, "sem poças"))));
        Por(Rotulo("Luz da sala (%):"), Linha(Rotulo("R"), _luzR, Rotulo("G"), _luzG, Rotulo("B"), _luzB));
        Por(Rotulo("Luz ambiente (%):"), Linha(Rotulo("R"), _ambR, Rotulo("G"), _ambG, Rotulo("B"), _ambB));
        Por(Linha(_pontos, Botao("Tirar as luzes pontuais", () => Mudar(a => a.Luz.Points = [], "sem luzes pontuais"))));
        Por(_ecoManual, _eco);
        Por(Linha(Rotulo("som ambiente (id)"), _som), Linha(Rotulo("faixa do CD"), _faixa));
        Por(_mensagem);
        Por(Rotulo("O que está na sala:"), Linha(Botao("➕ Pôr objeto da biblioteca", () => _porObjeto())), _lista);
        return s;
    }

    /// <summary>Lê a sala de novo para os campos (a sala mudou, ou outro lugar do Studio mudou a ambientação).</summary>
    public void Recarregar()
    {
        AmbienteSala? a = _ler();
        IsEnabled = a != null;
        if (a == null) return;
        _carregando = true;
        try
        {
            _atmosfera.SelectedIndex = a.Atmosfera;
            _neblina.IsChecked = a.NeblinaLonge > 0;
            _perto.Value = a.NeblinaLonge > 0 ? (decimal)a.NeblinaPerto : 2;
            _longe.Value = a.NeblinaLonge > 0 ? (decimal)a.NeblinaLonge : 9;
            _corNeblina.IsChecked = a.NeblinaCor != null;
            int[] cor = a.NeblinaCor ?? [128, 128, 128];
            (_corR.Value, _corG.Value, _corB.Value) = (cor[0], cor[1], cor[2]);
            bool chove = a.Clima is { Tipo: not WeatherKind.Nenhum };
            _clima.IsChecked = chove;
            _climaTipo.SelectedIndex = chove ? (int)a.Clima!.Tipo - 1 : 0;
            _intensidade.Value = chove ? a.Clima!.Intensidade : 60;
            _ventoX.Value = chove ? (decimal)a.Clima!.VentoX : 0;
            _ventoZ.Value = chove ? (decimal)a.Clima!.VentoZ : 0;
            _imagem.IsChecked = a.NeblinaImagem;
            _pocas.Text = $"{a.Pocas?.Count ?? 0} de {WorldWeatherDef.MaxPocas} poças";
            (_luzR.Value, _luzG.Value, _luzB.Value) = (a.Luz.Color[0], a.Luz.Color[1], a.Luz.Color[2]);
            (_ambR.Value, _ambG.Value, _ambB.Value) = (a.Luz.Ambient[0], a.Luz.Ambient[1], a.Luz.Ambient[2]);
            _pontos.Text = $"{a.Luz.Points.Count} de {WorldLightDef.MaxPoints} luzes pontuais";
            _ecoManual.IsChecked = a.EcoManual;
            _eco.SelectedIndex = a.Eco;
            _som.Value = a.SomAmbiente;
            _faixa.Value = a.FaixaCd;
            RecarregarListas();
        }
        finally
        {
            _carregando = false;
        }
    }

    private void RecarregarListas()
    {
        var nomes = Ambientacao.Receitas.Select(r => r.Nome).Concat(Ambientacao.ReceitasDoProjeto(_projeto()).Select(n => "📁 " + n)).ToList();
        object? antes = _receita.SelectedItem;
        _receita.ItemsSource = nomes;
        _receita.SelectedItem = antes != null && nomes.Contains((string)antes) ? antes : nomes[0];
        var outras = _salas().Select(s => $"{s.Id}: {s.Nome}").ToList();
        _copiar.ItemsSource = outras;
        _copiar.SelectedIndex = outras.Count > 0 ? 0 : -1;
        _lista.Children.Clear();
        IReadOnlyList<ItemDaSala> itens = _itens();
        if (itens.Count == 0) _lista.Children.Add(Rotulo("Nada."));
        foreach (ItemDaSala i in itens) _lista.Children.Add(Linha(Botao("✖ Tirar", () =>
        {
            i.Tirar();
            Dizer($"Tirou: {i.Texto}.", false);
            Recarregar();
        }), Rotulo(i.Texto)));
    }

    /// <summary>A ambientação como os campos estão agora, sobre a da sala (as poças e as luzes pontuais não têm campo aqui).</summary>
    private AmbienteSala? DosCampos()
    {
        if (_ler() is not { } b) return null;
        AmbienteSala a = b.Clone();
        int I(NumericUpDown n) => (int)(n.Value ?? n.Minimum);
        float F(NumericUpDown n) => (float)(n.Value ?? n.Minimum);
        a.Atmosfera = (byte)Math.Max(0, _atmosfera.SelectedIndex);
        bool neblina = _neblina.IsChecked == true;
        (a.NeblinaPerto, a.NeblinaLonge) = neblina ? (F(_perto), F(_longe)) : (0f, 0f);
        a.NeblinaCor = _corNeblina.IsChecked == true ? [I(_corR), I(_corG), I(_corB)] : null;
        a.Clima = _clima.IsChecked == true
            ? new WorldWeatherDef { Tipo = (WeatherKind)(Math.Max(0, _climaTipo.SelectedIndex) + 1), Intensidade = I(_intensidade), VentoX = F(_ventoX), VentoZ = F(_ventoZ) }
            : null;
        a.NeblinaImagem = _imagem.IsChecked == true;
        a.Luz.Color = [I(_luzR), I(_luzG), I(_luzB)];
        a.Luz.Ambient = [I(_ambR), I(_ambG), I(_ambB)];
        a.EcoManual = _ecoManual.IsChecked == true;
        a.Eco = (byte)Math.Max(0, _eco.SelectedIndex);
        a.SomAmbiente = (uint)I(_som);
        a.FaixaCd = (byte)I(_faixa);
        return a;
    }

    private void Editou()
    {
        if (_carregando || DosCampos() is not { } a) return;
        Aceitar(a, "Ambientação da sala");
    }

    private void Mudar(Action<AmbienteSala> f, string oQue)
    {
        if (_ler() is not { } b) return;
        AmbienteSala a = b.Clone();
        f(a);
        Aceitar(a, oQue);
    }

    private bool Aceitar(AmbienteSala a, string oQue)
    {
        List<string> p = a.Validar();
        if (p.Count > 0)
        {
            Dizer("✖ Não entrou: " + string.Join("; ", p) + ".", true);
            return false;
        }
        _gravar(a, oQue);
        Dizer("✔ " + oQue + ".", false);
        Recarregar();
        return true;
    }

    private void Dizer(string t, bool erro)
    {
        _mensagem.Text = t;
        _mensagem.Foreground = erro ? Erro : Certo;
    }

    internal void AplicarReceita()
    {
        if (_ler() is not { } b || _receita.SelectedItem is not string nome) return;
        try
        {
            AmbienteSala a = b.Clone();
            if (nome.StartsWith("📁 ", StringComparison.Ordinal))
            {
                string arq = nome["📁 ".Length..];
                a = Ambientacao.AplicarGravada(Ambientacao.LerReceita(_projeto(), arq), b);
            }
            else Ambientacao.Receita(nome)?.Aplicar(a);
            Aceitar(a, "Receita " + nome);
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            Dizer("✖ " + e.Message, true);
        }
    }

    private void CopiarSala()
    {
        if (_ler() is not { } b || _copiar.SelectedIndex < 0) return;
        var salas = _salas();
        if (_copiar.SelectedIndex >= salas.Count) return;
        var o = salas[_copiar.SelectedIndex];
        Aceitar(Ambientacao.CopiarDe(o.Ambiente, b), $"Copiado da sala {o.Id}");
    }

    private void GuardarReceita()
    {
        if (_ler() is not { } a) return;
        string nome = (_nomeReceita.Text ?? "").Trim();
        try
        {
            string arq = Ambientacao.GravarReceita(_projeto(), nome, a);
            Dizer($"✔ Receita guardada em {Path.GetRelativePath(_projeto(), arq)}.", false);
            Recarregar();
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Dizer("✖ " + e.Message, true);
        }
    }
}
