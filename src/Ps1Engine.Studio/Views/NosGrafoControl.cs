using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Ps1Engine.Core.Scripting;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// O desenho do grafo de nós (item 52c): cada nó é uma caixa com a cor do papel (evento, condição, ação, variável), a
/// entrada à esquerda e as saídas à direita ("seguinte"; no "se", também "sim" e "não"). Arrastar a caixa move o nó;
/// arrastar de uma saída e soltar em outro nó liga; clicar numa saída ligada e soltar no vazio desliga; arrastar o
/// fundo anda pela folha; Delete apaga o nó escolhido.
/// </summary>
public sealed class NosGrafoControl : Control
{
    public const double Largura = 190, Topo = 26, Linha = 16;

    private NosViewModel? _vm;
    private Vector _pan = new(10, 10);
    private string? _arrastando;
    private Point _ultimo;
    private (string De, string Saida)? _ligando;
    private Point _ponta;
    private bool _panning;

    public NosGrafoControl()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    public NosViewModel? Vm
    {
        get => _vm;
        set
        {
            if (_vm != null) _vm.GrafoMudou -= InvalidateVisual;
            _vm = value;
            if (_vm != null) _vm.GrafoMudou += InvalidateVisual;
            InvalidateVisual();
        }
    }

    private static readonly IBrush Fundo = Tema.Pincel("#11111B"), Texto = Tema.Pincel("#CDD6F4"), Fraco = Tema.Pincel("#A6ADC8");
    private static readonly IPen Grade = new Pen(Tema.Pincel("#1E1E2E"), 1), Escolhido = new Pen(Tema.Pincel("#F9E2AF"), 2.5), Borda = new Pen(Tema.Pincel("#45475A"), 1);

    private static IBrush Cor(CategoriaNo c) => c switch
    {
        CategoriaNo.Evento => Tema.Pincel("#3B2F5C"),
        CategoriaNo.Condicao => Tema.Pincel("#5C4A1F"),
        CategoriaNo.Variavel => Tema.Pincel("#1F4A5C"),
        _ => Tema.Pincel("#2A3B2A"),
    };

    private static IBrush CorSaida(string s) => s switch
    {
        GrafoScript.Sim => Tema.Pincel("#A6E3A1"),
        GrafoScript.Nao => Tema.Pincel("#F38BA8"),
        _ => Tema.Pincel("#89B4FA"),
    };

    private static string RotuloSaida(string s) => s switch
    {
        GrafoScript.Sim => "sim",
        GrafoScript.Nao => "não",
        _ => "depois",
    };

    private TipoNo? Tipo(NoGrafo n) => _vm == null ? null : CatalogoNos.Tipo(_vm.Alvo, n.Tipo);

    /// <summary>O retângulo do nó na tela.</summary>
    public Rect Caixa(NoGrafo n)
    {
        TipoNo? t = Tipo(n);
        int linhas = Math.Max(1, t?.Valores.Count ?? 0);
        int saidas = t == null ? 0 : GrafoScript.SaidasDe(t.Categoria).Count;
        double h = Topo + Linha * Math.Max(linhas, saidas) + 8;
        return new Rect(n.X + _pan.X, n.Y + _pan.Y, Largura, h);
    }

    /// <summary>O ponto da saída na tela.</summary>
    public Point PontoSaida(NoGrafo n, string saida)
    {
        TipoNo? t = Tipo(n);
        int i = t == null ? 0 : Math.Max(0, GrafoScript.SaidasDe(t.Categoria).ToList().IndexOf(saida));
        Rect r = Caixa(n);
        return new Point(r.Right, r.Top + Topo + Linha * i + Linha / 2);
    }

    public Point PontoEntrada(NoGrafo n)
    {
        Rect r = Caixa(n);
        return new Point(r.Left, r.Top + Topo / 2);
    }

    public override void Render(DrawingContext context)
    {
        DrawingContext ctx = context;
        Rect b = new(Bounds.Size);
        ctx.FillRectangle(Fundo, b);
        for (double x = _pan.X % 40; x < b.Width; x += 40) ctx.DrawLine(Grade, new Point(x, 0), new Point(x, b.Height));
        for (double y = _pan.Y % 40; y < b.Height; y += 40) ctx.DrawLine(Grade, new Point(0, y), new Point(b.Width, y));
        if (_vm == null) return;
        GrafoScript g = _vm.Grafo;
        foreach (LigacaoGrafo l in g.Ligacoes)
        {
            if (g.No(l.De) is not { } a || g.No(l.Para) is not { } c) continue;
            Curva(ctx, PontoSaida(a, l.Saida), PontoEntrada(c), CorSaida(l.Saida));
        }
        if (_ligando is { } lig && g.No(lig.De) is { } origem) Curva(ctx, PontoSaida(origem, lig.Saida), _ponta, CorSaida(lig.Saida));
        foreach (NoGrafo n in g.Nos)
        {
            TipoNo? t = Tipo(n);
            Rect r = Caixa(n);
            ctx.DrawRectangle(t == null ? Brushes.DarkRed : Cor(t.Categoria), n.Id == _vm.SelecionadoId ? Escolhido : Borda, r, 6, 6);
            Escrever(ctx, (t?.Rotulo ?? "? " + n.Tipo), new Point(r.X + 8, r.Y + 5), Texto, 12, FontWeight.Bold);
            if (t == null) continue;
            for (int i = 0; i < t.Valores.Count; i++)
            {
                ValorNo v = t.Valores[i];
                string val = n.Valores.TryGetValue(v.Chave, out string? s) ? s : v.Padrao;
                val = val.Replace("\n", " ⏎ ", StringComparison.Ordinal); // o texto livre tem várias linhas
                if (val.Length > 18) val = val[..17] + "…";
                Escrever(ctx, $"{v.Chave}: {val}", new Point(r.X + 8, r.Y + Topo + Linha * i), Fraco, 10.5, FontWeight.Normal);
            }
            if (GrafoScript.TemEntrada(t.Categoria)) ctx.DrawEllipse(Tema.Pincel("#BAC2DE"), null, PontoEntrada(n), 5, 5);
            foreach (string s in GrafoScript.SaidasDe(t.Categoria))
            {
                Point p = PontoSaida(n, s);
                ctx.DrawEllipse(CorSaida(s), null, p, 5, 5);
                var ft = Medir(RotuloSaida(s), 10);
                ctx.DrawText(ft, new Point(p.X - ft.Width - 8, p.Y - ft.Height / 2));
            }
        }
    }

    private static FormattedText Medir(string s, double tam, FontWeight peso = FontWeight.Normal, IBrush? cor = null) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, peso), tam, cor ?? Fraco);

    private static void Escrever(DrawingContext ctx, string s, Point p, IBrush cor, double tam, FontWeight peso) => ctx.DrawText(Medir(s, tam, peso, cor), p);

    private static void Curva(DrawingContext ctx, Point a, Point c, IBrush cor)
    {
        double dx = Math.Max(40, Math.Abs(c.X - a.X) / 2);
        var geo = new StreamGeometry();
        using (StreamGeometryContext s = geo.Open())
        {
            s.BeginFigure(a, false);
            s.CubicBezierTo(new Point(a.X + dx, a.Y), new Point(c.X - dx, c.Y), c);
            s.EndFigure(false);
        }
        ctx.DrawGeometry(null, new Pen(cor, 2), geo);
    }

    /// <summary>O nó sob o ponto (o de cima, o último da lista).</summary>
    public NoGrafo? NoEm(Point p) => _vm?.Grafo.Nos.LastOrDefault(n => Caixa(n).Contains(p));

    /// <summary>A saída sob o ponto (a 9 px da bolinha).</summary>
    public (NoGrafo No, string Saida)? SaidaEm(Point p)
    {
        if (_vm == null) return null;
        foreach (NoGrafo n in _vm.Grafo.Nos)
        {
            if (Tipo(n) is not { } t) continue;
            foreach (string s in GrafoScript.SaidasDe(t.Categoria))
            {
                Point q = PontoSaida(n, s);
                if (Math.Abs(q.X - p.X) <= 9 && Math.Abs(q.Y - p.Y) <= 9) return (n, s);
            }
        }
        return null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (_vm == null) return;
        Point p = e.GetPosition(this);
        _ultimo = p;
        if (SaidaEm(p) is { } s)
        {
            // uma saída já ligada: arrastar dela de novo troca (soltar no vazio desliga)
            _ligando = (s.No.Id, s.Saida);
            _ponta = p;
            e.Pointer.Capture(this);
            return;
        }
        if (NoEm(p) is { } n)
        {
            _vm.SelecionadoId = n.Id;
            _arrastando = n.Id;
            e.Pointer.Capture(this);
            InvalidateVisual();
            return;
        }
        _vm.SelecionadoId = null;
        _panning = true;
        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_vm == null) return;
        Point p = e.GetPosition(this);
        Vector d = p - _ultimo;
        _ultimo = p;
        if (_ligando != null)
        {
            _ponta = p;
            InvalidateVisual();
        }
        else if (_arrastando != null && _vm.Grafo.No(_arrastando) is { } n) _vm.Mover(n.Id, n.X + d.X, n.Y + d.Y);
        else if (_panning)
        {
            _pan += d;
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_vm != null && _ligando is { } lig)
        {
            NoGrafo? alvo = NoEm(e.GetPosition(this));
            if (alvo != null && alvo.Id != lig.De) _vm.Ligar(lig.De, lig.Saida, alvo.Id);
            else if (alvo == null) _vm.Desligar(lig.De, lig.Saida);
        }
        _ligando = null;
        _arrastando = null;
        _panning = false;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_vm != null && e.Key == Key.Delete && _vm.SelecionadoId != null)
        {
            _vm.Apagar();
            e.Handled = true;
        }
    }
}
