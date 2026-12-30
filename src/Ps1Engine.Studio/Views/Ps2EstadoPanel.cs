using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// DS10 (20/11/2026, o pacote D da docs/AUDITORIA_DESIGN_PS2.md): a sub-aba 🧭 Estado do projeto, a primeira do ⚙ Projeto.
/// Mostra o que falta para o disco sair, cada linha com o botão que leva à etapa onde se resolve, e o último teste que
/// voltou da versão de teste (o FPS e o pior quadro contra a regra 5). A conta é a do Core (<see cref="Ps2Prontidao"/>):
/// só lê os arquivos do projeto.
/// </summary>
public sealed class Ps2EstadoPanel : UserControl
{
    private readonly Action<string> _irPara;
    private readonly Action _conferir;
    private readonly StackPanel _lista = new() { Spacing = 6 };
    private readonly TextBlock _resumo = new() { FontSize = 15, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _teste = new() { Name = "EstadoUltimoTesteText", FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Tema.Pincel(Tema.Texto2) };

    /// <summary>As linhas mostradas agora (os testes conferem por aqui).</summary>
    public IReadOnlyList<Ps2Pendencia> Linhas { get; private set; } = [];

    public Ps2EstadoPanel(Action<string> irPara, Action conferir)
    {
        _irPara = irPara;
        _conferir = conferir;
        Name = "Ps2EstadoRaiz";
        var conferirBotao = new Button { Name = "EstadoConferirBotao", Content = "🔄 Conferir de novo", HorizontalAlignment = HorizontalAlignment.Left };
        conferirBotao.Classes.Add("acao");
        conferirBotao.Click += (_, _) => _conferir();
        var pilha = new StackPanel { Margin = new Thickness(8), Spacing = 10, MaxWidth = 1100, HorizontalAlignment = HorizontalAlignment.Left };
        pilha.Children.Add(Titulo("🧭 O que falta para o disco sair"));
        pilha.Children.Add(Dica("Lido dos arquivos do projeto, sem compilar: o cena.json, os modelos, o jogo.lua, a pasta build e o relatório que volta do console. ✓ pronto, ⚠ falta, ✕ erro; o mesmo sinal aparece ao lado de cada etapa na coluna."));
        pilha.Children.Add(_resumo);
        pilha.Children.Add(_lista);
        pilha.Children.Add(conferirBotao);
        pilha.Children.Add(Titulo("📡 O último teste (a versão de teste, regra 5)"));
        pilha.Children.Add(_teste);
        Content = new ScrollViewer { Content = pilha };
    }

    private static TextBlock Titulo(string t) => Pecas.Titulo(t);

    private static TextBlock Dica(string t)
    {
        var d = new TextBlock { Text = t };
        d.Classes.Add("dica");
        return d;
    }

    /// <summary>A cor de cada sinal, pelo papel do tema.</summary>
    public static string CorDoSinal(Ps2Sinal s) => s switch
    {
        Ps2Sinal.Feito => Tema.Verde,
        Ps2Sinal.Falta => Tema.Amarelo,
        Ps2Sinal.Erro => Tema.Vermelho,
        _ => Tema.Mudo,
    };

    /// <summary>Mostra a conta.</summary>
    public void Mostrar(Ps2EstadoProjeto e)
    {
        Linhas = e.Pendencias;
        _lista.Children.Clear();
        int erros = e.Pendencias.Count(x => x.Sinal == Ps2Sinal.Erro), faltas = e.Pendencias.Count(x => x.Sinal == Ps2Sinal.Falta);
        _resumo.Text = erros + faltas == 0 ? "✓ Nada falta: o disco pode sair." : $"{erros} erro(s) e {faltas} coisa(s) faltando.";
        _resumo.Foreground = Tema.Pincel(erros > 0 ? Tema.Vermelho : faltas > 0 ? Tema.Amarelo : Tema.Verde);
        foreach (Ps2Pendencia p in e.Pendencias)
        {
            var linha = new Border
            {
                Background = Tema.Pincel(Tema.Fundo1),
                BorderBrush = Tema.Pincel(Tema.Sup0),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 6),
            };
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            g.Children.Add(new TextBlock { Text = Ps2Prontidao.Simbolo(p.Sinal), FontSize = 16, Foreground = Tema.Pincel(CorDoSinal(p.Sinal)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            var texto = new TextBlock { Text = p.Texto, TextWrapping = TextWrapping.Wrap, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Foreground = Tema.Pincel(Tema.Texto) };
            Grid.SetColumn(texto, 1);
            g.Children.Add(texto);
            var ir = new Button { Content = "Ir →", Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            ir.Classes.Add("acao");
            string aba = p.Aba;
            ir.Click += (_, _) => _irPara(aba);
            Grid.SetColumn(ir, 2);
            g.Children.Add(ir);
            linha.Child = g;
            _lista.Children.Add(linha);
        }
        _teste.Text = TextoDoTeste(e.UltimoTeste);
    }

    /// <summary>O texto do último teste (também vai para a barra de baixo da janela).</summary>
    public static string TextoDoTeste(Ps2UltimoTeste? t) => t == null
        ? "Nenhum relatório voltou ainda: no 📡 Console, marque \"Com o relatório\" e mande o jogo ao PS2."
        : $"{(t.DentroDaRegra ? "✓" : "✕")} {t.PiorFps:0.0} fps no pior ponto (sala {t.SalaPiorFps}; mínimo {Ps2Prontidao.FpsMinimo:0}), " +
          $"pior quadro {t.PiorQuadroMs:0.0} ms (máximo {Ps2Prontidao.QuadroMaximoMs:0}), {t.Resumos} resumo(s) de sala, em {t.Quando:dd/MM HH:mm}.";
}
