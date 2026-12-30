using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Ps1Engine.Studio.Temas;

namespace Ps1Engine.Studio.Views;

/// <summary>Como uma medida está contra o limite do hardware.</summary>
public enum EstadoOrcamento
{
    /// <summary>Sem medida: o jogo não está aberto, ou não manda este número.</summary>
    SemDados,
    Dentro,
    Perto,
    Passou,
}

/// <summary>
/// DSU8 parte d (16/11/2026): um gráfico pequeno de orçamento do hardware. A linha das últimas medidas, o limite tracejado e,
/// em cima, o estado com ícone e texto (✔ dentro, ⚠ perto, ✖ passou, — sem dados e o porquê), para não depender só da cor.
/// Com uma medida só (a do último build ou a da sala aberta) a linha fica reta, com o rótulo de onde veio o número.
/// Nada é inventado: sem medida, o gráfico diz que não tem e por quê.
/// </summary>
public sealed class GraficoOrcamento : Control
{
    private IReadOnlyList<double> _valores = [];

    /// <summary>A cor da linha (um papel da paleta do tema, ex. "#89DCEB").</summary>
    public string CorHex { get; set; } = "#89B4FA";

    /// <summary>O limite do hardware (a linha tracejada); null = sem limite.</summary>
    public double? Limite { get; private set; }

    /// <summary>O nome do limite (ex. "526 linhas", "mínimo 26").</summary>
    public string RotuloLimite { get; private set; } = "";

    /// <summary>Para o FPS: mais é melhor (passou = abaixo do limite).</summary>
    public bool MaiorMelhor { get; private set; }

    /// <summary>De onde veio a medida (ex. "jogo aberto", "último build", "sala aberta").</summary>
    public string Origem { get; private set; } = "";

    /// <summary>Por que não há medida (com <see cref="EstadoOrcamento.SemDados"/>).</summary>
    public string Motivo { get; private set; } = "sem medida";

    public IReadOnlyList<double> Valores => _valores;

    public EstadoOrcamento Estado { get; private set; } = EstadoOrcamento.SemDados;

    /// <summary>O estado em palavras, com o ícone (os testes e a dica olham).</summary>
    public string TextoEstado => Estado switch
    {
        EstadoOrcamento.Dentro => "✔ dentro",
        EstadoOrcamento.Perto => "⚠ perto do limite",
        EstadoOrcamento.Passou => "✖ passou do limite",
        _ => "— " + Motivo,
    };

    public GraficoOrcamento()
    {
        Height = 54;
        ClipToBounds = true;
    }

    /// <summary>Mostra as medidas contra o limite.</summary>
    public void Mostrar(IReadOnlyList<double> valores, double? limite, string rotuloLimite, string origem, bool maiorMelhor = false)
    {
        _valores = valores;
        Limite = limite;
        RotuloLimite = rotuloLimite;
        Origem = origem;
        MaiorMelhor = maiorMelhor;
        Estado = valores.Count == 0 ? EstadoOrcamento.SemDados : Avaliar(valores[^1], limite, maiorMelhor);
        if (Estado == EstadoOrcamento.SemDados) Motivo = "sem medida";
        ToolTip.SetTip(this, TextoEstado + (origem.Length > 0 ? " (" + origem + ")" : "") + (rotuloLimite.Length > 0 ? "; limite: " + rotuloLimite : ""));
        InvalidateVisual();
    }

    /// <summary>Sem medida, com o porquê (ex. "abra o jogo", "o jogo não manda", "compile o projeto").</summary>
    public void SemMedida(string motivo, double? limite = null, string rotuloLimite = "")
    {
        _valores = [];
        Limite = limite;
        RotuloLimite = rotuloLimite;
        Origem = "";
        Motivo = motivo;
        Estado = EstadoOrcamento.SemDados;
        ToolTip.SetTip(this, TextoEstado);
        InvalidateVisual();
    }

    /// <summary>Perto: a 85% do limite (ou, quando mais é melhor, até 10% acima dele).</summary>
    public static EstadoOrcamento Avaliar(double v, double? limite, bool maiorMelhor)
    {
        if (limite is not { } l || l <= 0) return EstadoOrcamento.Dentro;
        if (maiorMelhor) return v < l ? EstadoOrcamento.Passou : v < l * 1.1 ? EstadoOrcamento.Perto : EstadoOrcamento.Dentro;
        return v > l ? EstadoOrcamento.Passou : v >= l * 0.85 ? EstadoOrcamento.Perto : EstadoOrcamento.Dentro;
    }

    public override void Render(DrawingContext context)
    {
        DrawingContext ctx = context;
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 4 || h < 4) return;
        ctx.FillRectangle(Tema.Pincel("#11111B"), new Rect(0, 0, w, h), 3);
        const double topo = 13; // a faixa do estado
        double area = h - topo - 2;
        double teto = Teto();
        double Y(double v) => topo + area - Math.Clamp(v / teto, 0, 1) * area;

        // o limite, tracejado, com o nome
        if (Limite is { } l && l > 0)
        {
            double y = Math.Round(Y(l)) + 0.5;
            var tracejado = new Pen(Tema.Pincel("#F38BA8"), 1, new DashStyle([3, 3], 0));
            ctx.DrawLine(tracejado, new Point(0, y), new Point(w, y));
            Texto(ctx, RotuloLimite, 9, "#F38BA8", w - 2, y + 1, alinharDireita: true); // embaixo da linha: em cima fica o estado
        }

        // as medidas
        IBrush cor = Tema.Pincel(CorHex);
        if (_valores.Count == 1)
        {
            double y = Y(_valores[0]);
            ctx.DrawLine(new Pen(cor, 1.8), new Point(0, y), new Point(w, y));
        }
        else if (_valores.Count > 1)
        {
            var geo = new StreamGeometry();
            using (StreamGeometryContext g = geo.Open())
            {
                int n = _valores.Count;
                for (int i = 0; i < n; i++)
                {
                    var p = new Point(i * w / (n - 1), Y(_valores[i]));
                    if (i == 0) g.BeginFigure(p, false);
                    else g.LineTo(p);
                }
                g.EndFigure(false);
            }
            ctx.DrawGeometry(null, new Pen(cor, 1.8), geo);
        }

        // o estado, com ícone e texto (não só a cor)
        string corEstado = Estado switch
        {
            EstadoOrcamento.Dentro => "#A6E3A1",
            EstadoOrcamento.Perto => "#FAB387",
            EstadoOrcamento.Passou => "#F38BA8",
            _ => "#A6ADC8",
        };
        Texto(ctx, TextoEstado, 9.5, corEstado, 3, 1, alinharDireita: false);
        if (Origem.Length > 0 && Estado != EstadoOrcamento.SemDados) Texto(ctx, Origem, 9, "#6C7086", w - 2, 1, alinharDireita: true);
    }

    /// <summary>A escala de cima: o maior entre 1,3 × limite e a maior medida.</summary>
    private double Teto()
    {
        double max = _valores.Count > 0 ? _valores.Max() : 0;
        double l = Limite ?? 0;
        return Math.Max(1, Math.Max(l * 1.3, max * 1.1));
    }

    private static void Texto(DrawingContext ctx, string s, double tamanho, string corHex, double x, double y, bool alinharDireita)
    {
        if (s.Length == 0) return;
        var ft = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, tamanho, Tema.Pincel(corHex));
        ctx.DrawText(ft, new Point(alinharDireita ? x - ft.Width : x, y));
    }
}
