using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.World;
using Ps1Engine.Studio.Temas;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// 🎛 Parâmetros (CP2, 28/11/2026): duas abas, "Parâmetros do jogo" (o global) e "Parâmetros da sala/mapa", em tabela
/// por grupo, com a unidade, a faixa e o valor herdado (o global na aba da sala, o padrão da engine na global). Grava o
/// <c>parametros.json</c> (<see cref="ParametrosDoJogo"/>). Os campos que já moram em outro arquivo (o
/// <c>game_flow.json</c>) aparecem só para ler, com o lugar onde se mudam: nada é guardado em dois lugares.
/// </summary>
public sealed class ParametrosWindow : Window
{
    private readonly string _projeto;
    private readonly ParametrosDoJogo _p;
    private readonly List<(string Id, string Nome)> _salas;
    public Dictionary<string, NumericUpDown> CamposGlobais { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, NumericUpDown> CamposSala { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, TextBlock> HerdadoSala { get; } = new(StringComparer.Ordinal);
    public ComboBox Sala { get; } = new() { MinWidth = 220 };
    public TextBlock Status { get; } = new() { FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly StackPanel _tabelaSala = new() { Spacing = 2 };

    public ParametrosWindow(string projeto, bool ps2 = false)
    {
        _projeto = projeto;
        _p = ParametrosDoJogo.Carregar(projeto, ps2);
        _salas = ps2 ? [] : SalasPs1(projeto);
        Title = "🎛 Parâmetros do jogo e das salas";
        Width = 820;
        Height = 700;
        Background = Tema.Pincel(Tema.Fundo2);

        var global = new StackPanel { Spacing = 2, Margin = new Thickness(10) };
        global.Children.Add(Dica("O valor do jogo inteiro. Vazio = o padrão da engine (a constante de hoje). Vai para o disco no próximo build, sem recompilar a engine."));
        foreach (var grupo in _p.Definicoes.GroupBy(d => d.Grupo))
        {
            global.Children.Add(Secao(grupo.Key));
            foreach (ParametroDef d in grupo)
            {
                NumericUpDown n = Campo(d, _p.Global.TryGetValue(d.Chave, out double v) ? v : null);
                CamposGlobais[d.Chave] = n;
                global.Children.Add(Linha(d, n, $"padrão {Num(d.Padrao)}"));
            }
        }
        if (!ps2) global.Children.Add(JaExistem(projeto));

        var sala = new StackPanel { Spacing = 4, Margin = new Thickness(10) };
        sala.Children.Add(Dica("A sala troca o valor só dentro dela; vazio = herda o do jogo. Os parâmetros que valem só para o jogo inteiro não aparecem aqui."));
        Sala.ItemsSource = _salas.Select(s => $"{s.Id}: {s.Nome}").ToList();
        Sala.SelectionChanged += (_, _) => MontarSala();
        sala.Children.Add(Sala);
        sala.Children.Add(_tabelaSala);
        if (_salas.Count > 0) Sala.SelectedIndex = 0;

        var salvar = new Button { Content = "💾 Salvar o parametros.json", Margin = new Thickness(10, 4) };
        salvar.Click += (_, _) => Salvar();
        var abas = new TabControl
        {
            ItemsSource = new[]
            {
                new TabItem { Header = "Parâmetros do jogo", Content = new ScrollViewer { Content = global } },
                new TabItem { Header = "Parâmetros da sala/mapa", Content = new ScrollViewer { Content = sala } },
            },
        };
        var raiz = new DockPanel();
        var baixo = new StackPanel { Margin = new Thickness(10, 0, 10, 10) };
        baixo.Children.Add(salvar);
        baixo.Children.Add(Status);
        DockPanel.SetDock(baixo, Dock.Bottom);
        raiz.Children.Add(baixo);
        raiz.Children.Add(abas);
        Content = raiz;
    }

    private string? SalaAtual => Sala.SelectedIndex >= 0 && Sala.SelectedIndex < _salas.Count ? _salas[Sala.SelectedIndex].Id : null;

    private void MontarSala()
    {
        LerSala(); // guarda o que estava na sala anterior
        _tabelaSala.Children.Clear();
        CamposSala.Clear();
        HerdadoSala.Clear();
        _salaMontada = SalaAtual;
        if (_salaMontada == null) return;
        _p.Salas.TryGetValue(_salaMontada, out var t);
        foreach (var grupo in _p.Definicoes.Where(d => d.Onde == OndeVale.SalaOuGlobal).GroupBy(d => d.Grupo))
        {
            _tabelaSala.Children.Add(Secao(grupo.Key));
            foreach (ParametroDef d in grupo)
            {
                NumericUpDown n = Campo(d, t != null && t.TryGetValue(d.Chave, out double v) ? v : null);
                CamposSala[d.Chave] = n;
                var herdado = new TextBlock { Text = $"herda {Num(_p.Valor(d.Chave))}", FontSize = 11, Foreground = Tema.Pincel(Tema.Texto3), VerticalAlignment = VerticalAlignment.Center };
                HerdadoSala[d.Chave] = herdado;
                _tabelaSala.Children.Add(Linha(d, n, herdado));
            }
        }
    }

    private string? _salaMontada;

    private void LerSala()
    {
        if (_salaMontada == null) return;
        var t = CamposSala.Where(c => c.Value.Value != null).ToDictionary(c => c.Key, c => (double)c.Value.Value!.Value, StringComparer.Ordinal);
        if (t.Count > 0) _p.Salas[_salaMontada] = t;
        else _p.Salas.Remove(_salaMontada);
    }

    /// <summary>Lê as duas abas e grava; o erro de faixa aparece no lugar do salvar e nada é gravado.</summary>
    public bool Salvar()
    {
        _p.Global.Clear();
        foreach (var (k, n) in CamposGlobais)
            if (n.Value != null) _p.Global[k] = (double)n.Value.Value;
        LerSala();
        try
        {
            _p.Gravar(_projeto);
            Status.Text = $"✔ parametros.json salvo: {_p.Global.Count} valor(es) do jogo e {_p.Salas.Count} sala(s) com valor próprio.";
            foreach (var (k, h) in HerdadoSala) h.Text = $"herda {Num(_p.Valor(k))}";
            return true;
        }
        catch (InvalidDataException x)
        {
            Status.Text = "✖ " + x.Message;
            return false;
        }
    }

    private static List<(string, string)> SalasPs1(string projeto)
    {
        string arq = Path.Combine(projeto, WorldFile.FileName);
        return File.Exists(arq) ? WorldFile.Load(arq).Rooms.Select(r => (r.Id.ToString(CultureInfo.InvariantCulture), r.Name)).ToList() : [];
    }

    /// <summary>Os números que já moram no game_flow.json: aqui só aparecem, com o lugar onde se mudam.</summary>
    private static StackPanel JaExistem(string projeto)
    {
        var s = new StackPanel { Spacing = 2 };
        s.Children.Add(Secao("já no game_flow.json (mude em Editar › ⚖ Regras do jogo)"));
        GameFlowDef g = GameFlowDef.Load(projeto);
        foreach (var (nome, v) in new[] { ("Andar (m/s)", g.PlayerWalkSpeed), ("Correr (m/s)", g.PlayerRunSpeed), ("Fôlego (s)", g.StaminaSeconds) })
            s.Children.Add(new TextBlock { Text = $"{nome}: {Num(v)}", FontSize = 12, Foreground = Tema.Pincel(Tema.Texto3) });
        return s;
    }

    private static NumericUpDown Campo(ParametroDef d, double? v) => new()
    {
        Minimum = (decimal)d.Min, Maximum = (decimal)d.Max, Value = v is { } x ? (decimal)x : null,
        Increment = d.Max - d.Min > 50 ? 1 : 0.1m, FormatString = d.Max - d.Min > 50 ? "0" : "0.##", MinWidth = 130,
        Watermark = "herdado",
    };

    private static Grid Linha(ParametroDef d, NumericUpDown n, object extra)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("260,140,*"), Margin = new Thickness(0, 1) };
        var nome = new TextBlock { Text = d.Nome, FontSize = 12, Foreground = Tema.Pincel(Tema.Texto), VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(nome, $"{d.Chave}: {Num(d.Min)} a {Num(d.Max)} {d.Unidade}");
        var info = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(8, 0) };
        info.Children.Add(new TextBlock { Text = $"{d.Unidade} ({Num(d.Min)} a {Num(d.Max)})", FontSize = 11, Foreground = Tema.Pincel(Tema.Texto3), VerticalAlignment = VerticalAlignment.Center });
        info.Children.Add(extra as Control ?? new TextBlock { Text = extra.ToString(), FontSize = 11, Foreground = Tema.Pincel(Tema.Texto3), VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(n, 1);
        Grid.SetColumn(info, 2);
        g.Children.Add(nome);
        g.Children.Add(n);
        g.Children.Add(info);
        return g;
    }

    private static TextBlock Secao(string t) => new() { Text = t, FontSize = 13, FontWeight = Avalonia.Media.FontWeight.Bold, Foreground = Tema.Pincel(Tema.Azul), Margin = new Thickness(0, 8, 0, 2) };

    private static TextBlock Dica(string t) => new() { Text = t, FontSize = 12, Foreground = Tema.Pincel(Tema.Texto3), TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    private static string Num(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
