using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Ps1Engine.Core.World;
using Ps1Engine.Studio.Temas;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// 🏁 O traçado da pista (KC2, 28/11/2026): os pontos de controle (x, z e a largura, em metros, um por linha), a prévia
/// de cima com a linha do meio e as bordas da curva amostrada, e o "Gerar" que grava o <c>pista.json</c>, o
/// <c>src/pista_data.c</c> e os <c>assets/models/pista_NN.tmd</c> (<see cref="PistaCurva"/>).
/// </summary>
public sealed class PistaWindow : Window
{
    private readonly string _projeto;
    public TextBox Pontos { get; } = new() { AcceptsReturn = true, Height = 220, FontFamily = Tema.FonteMono, FontSize = 12 };
    public NumericUpDown Passo { get; } = new() { Minimum = 1, Maximum = 20, Increment = 1, FormatString = "0", Value = 4, MinWidth = 110 };
    public Canvas Previa { get; } = new() { Width = 420, Height = 420, Background = Tema.Pincel(Tema.Fundo0) };
    public TextBlock Status { get; } = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };

    public PistaWindow(string projeto)
    {
        _projeto = projeto;
        Title = "🏁 O traçado da pista (PS1)";
        Width = 900;
        Height = 560;
        Background = Tema.Pincel(Tema.Fundo2);
        PistaCurva p = File.Exists(System.IO.Path.Combine(projeto, PistaCurva.Arquivo)) ? PistaCurva.Carregar(projeto) : PistaCurva.Oval();
        Pontos.Text = string.Join("\n", p.Controles.Select(c => string.Create(CultureInfo.InvariantCulture, $"{c.X} {c.Z} {c.Largura}")));
        Passo.Value = (decimal)p.Passo;
        Pontos.TextChanged += (_, _) => Desenhar();
        Passo.ValueChanged += (_, _) => Desenhar();
        var gerar = new Button { Content = "🏁 Gerar a pista (pista.json, pista_data.c e os pista_NN.tmd)" };
        gerar.Click += (_, _) => Gerar();
        var esq = new StackPanel { Spacing = 6, Margin = new Thickness(12), Width = 420 };
        esq.Children.Add(new TextBlock { Text = "Os pontos de controle: x z largura (metros), um por linha; a pista fecha no primeiro.", FontSize = 12, Foreground = Tema.Pincel(Tema.Texto3), TextWrapping = TextWrapping.Wrap });
        esq.Children.Add(Pontos);
        var linha = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        linha.Children.Add(new TextBlock { Text = "Passo (m):", VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, Foreground = Tema.Pincel(Tema.Texto) });
        linha.Children.Add(Passo);
        esq.Children.Add(linha);
        esq.Children.Add(gerar);
        esq.Children.Add(Status);
        var raiz = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal };
        raiz.Children.Add(esq);
        raiz.Children.Add(new Border { Child = Previa, Margin = new Thickness(12) });
        Content = raiz;
        Desenhar();
    }

    /// <summary>O traçado da caixa de texto (nulo com a linha errada, que vai para o status).</summary>
    public PistaCurva? Ler()
    {
        var p = new PistaCurva { Passo = (float)(Passo.Value ?? 4) };
        int n = 0;
        foreach (string l in (Pontos.Text ?? "").Split('\n'))
        {
            n++;
            string[] t = l.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (t.Length == 0) continue;
            if (t.Length != 3 || !t.All(x => float.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out _)))
            {
                Status.Text = $"✖ linha {n}: escreva x z largura (ex.: 30 -15 12)";
                return null;
            }
            float[] v = t.Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            p.Controles.Add(new(v[0], v[1], v[2]));
        }
        return p;
    }

    /// <summary>A prévia de cima: as bordas e a linha do meio, a chegada em branco.</summary>
    public void Desenhar()
    {
        Previa.Children.Clear();
        PistaCurva? p = Ler();
        if (p == null) return;
        var erros = p.Validar();
        Status.Text = erros.Count > 0 ? "⚠ " + string.Join("; ", erros) : $"{p.Amostrar().Count} pontos na pista";
        var a = p.Amostrar();
        if (a.Count < 2) return;
        var malha = p.Malha();
        float minX = malha.Positions.Min(v => v.X), maxX = malha.Positions.Max(v => v.X), minZ = malha.Positions.Min(v => v.Z), maxZ = malha.Positions.Max(v => v.Z);
        double esc = 400.0 / Math.Max(1f, Math.Max(maxX - minX, maxZ - minZ));
        Point P(float x, float z) => new(10 + (x - minX) * esc, 410 - (z - minZ) * esc);
        Polyline Linha(IEnumerable<Point> pts, string cor, double esp) => new() { Points = pts.ToList(), Stroke = Tema.Pincel(cor), StrokeThickness = esp };
        int n = a.Count;
        Previa.Children.Add(Linha(Enumerable.Range(0, n + 1).Select(i => P(malha.Positions[2 * (i % n)].X, malha.Positions[2 * (i % n)].Z)), Tema.Texto2, 1.5));
        Previa.Children.Add(Linha(Enumerable.Range(0, n + 1).Select(i => P(malha.Positions[2 * (i % n) + 1].X, malha.Positions[2 * (i % n) + 1].Z)), Tema.Texto2, 1.5));
        Previa.Children.Add(Linha(Enumerable.Range(0, n + 1).Select(i => P(a[i % n].X, a[i % n].Z)), Tema.Amarelo, 1));
        Previa.Children.Add(Linha([P(malha.Positions[0].X, malha.Positions[0].Z), P(malha.Positions[1].X, malha.Positions[1].Z)], Tema.Verde, 3));
    }

    public bool Gerar()
    {
        PistaCurva? p = Ler();
        if (p == null) return false;
        try
        {
            var feitos = p.Gerar(_projeto);
            p.Gravar(_projeto);
            Status.Text = $"✔ {p.Amostrar().Count} pontos: pista.json, {string.Join(", ", feitos)}.";
            return true;
        }
        catch (InvalidDataException x)
        {
            Status.Text = "✖ " + x.Message;
            return false;
        }
    }
}
