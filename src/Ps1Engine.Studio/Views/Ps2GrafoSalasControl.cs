using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// O grafo de salas do PS2 (a aba 🗺 Grafo de Salas), o par do grafo de salas do PS1: só mostra e navega. Cada sala do
/// <c>cena.json</c> é uma caixa (o nome e quantos objetos ela tem) e cada porta é uma seta da sala para o destino. A porta
/// que leva para uma sala que não existe no editor sai em vermelho, com o nome do destino escrito. Sala sem porta nenhuma
/// (isolada) não é erro: o script pode levar até ela pelo <c>ps2.ir_para</c>. Clicar numa sala avisa quem ouve
/// <see cref="SalaEscolhida"/> (a janela abre a sala na aba 🏠 Cena).
/// </summary>
public sealed class Ps2GrafoSalasControl : Control
{
    /// <summary>Uma sala no desenho: o canto de cima à esquerda da caixa (X, Y), os objetos e os destinos das portas.</summary>
    public sealed record NoGrafo(string Nome, double X, double Y, int Objetos, IReadOnlyList<string> Destinos);

    /// <summary>O tamanho de cada caixa e o espaço entre elas na grade.</summary>
    public const double LarguraNo = 150, AlturaNo = 52, PassoX = 210, PassoY = 120, Margem = 24;

    /// <summary>O texto do destino de uma porta que não tem destino.</summary>
    public const string SemDestino = "(sem destino)";

    private List<NoGrafo> _nos = [];

    /// <summary>A sala clicada (o nome, o mesmo do cena.json).</summary>
    public event Action<string>? SalaEscolhida;

    /// <summary>As caixas que estão no desenho agora.</summary>
    public IReadOnlyList<NoGrafo> Nos => _nos;

    public Ps2GrafoSalasControl()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    /// <summary>
    /// As caixas em grade (colunas = teto da raiz quadrada do número de salas), na ordem do cena.json. Como cada caixa fica
    /// na sua célula e a célula é maior que a caixa, nenhuma cobre a outra. Os destinos são os das portas, sem repetir; a
    /// porta sem destino entra como <see cref="SemDestino"/>.
    /// </summary>
    public static List<NoGrafo> Montar(IReadOnlyList<SalaCena> salas)
    {
        var r = new List<NoGrafo>(salas.Count);
        if (salas.Count == 0) return r;
        int colunas = (int)Math.Ceiling(Math.Sqrt(salas.Count));
        for (int i = 0; i < salas.Count; i++)
        {
            SalaCena s = salas[i];
            List<string> destinos = s.Portas.Select(p => string.IsNullOrWhiteSpace(p.Destino) ? SemDestino : p.Destino)
                .Distinct(StringComparer.Ordinal).ToList();
            r.Add(new NoGrafo(s.Nome, Margem + i % colunas * PassoX, Margem + i / colunas * PassoY, s.Objetos.Count, destinos));
        }
        return r;
    }

    /// <summary>
    /// As portas que não levam a uma sala do editor, como "sala → destino" (a porta sem destino aparece como
    /// <see cref="SemDestino"/>). A mesma comparação do conferidor da cena: o nome exato.
    /// </summary>
    public static List<string> DestinosQuebrados(IReadOnlyList<SalaCena> salas)
    {
        var nomes = new HashSet<string>(salas.Select(s => s.Nome), StringComparer.Ordinal);
        var r = new List<string>();
        foreach (SalaCena s in salas)
            foreach (PortaCena p in s.Portas)
            {
                if (string.IsNullOrWhiteSpace(p.Destino)) r.Add($"{s.Nome} → {SemDestino}");
                else if (!nomes.Contains(p.Destino)) r.Add($"{s.Nome} → {p.Destino}");
            }
        return r;
    }

    /// <summary>Troca as salas do desenho.</summary>
    public void Mostrar(IReadOnlyList<SalaCena> salas)
    {
        _nos = Montar(salas);
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>A sala no ponto (coordenadas do controle) ou null.</summary>
    public string? SalaNoPonto(Point p) =>
        _nos.FirstOrDefault(n => new Rect(n.X, n.Y, LarguraNo, AlturaNo).Contains(p))?.Nome;

    /// <summary>Clica no ponto: se cair numa sala, dispara <see cref="SalaEscolhida"/> e devolve true (os testes usam).</summary>
    public bool ClicarEm(Point p)
    {
        string? nome = SalaNoPonto(p);
        if (nome == null) return false;
        SalaEscolhida?.Invoke(nome);
        return true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (ClicarEm(e.GetPosition(this))) e.Handled = true;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_nos.Count == 0) return new Size(0, 0);
        double w = _nos.Max(n => n.X) + LarguraNo + Margem, h = _nos.Max(n => n.Y) + AlturaNo + Margem + 40;
        return new Size(w, h);
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Tema.Pincel(Tema.Fundo1), new Rect(Bounds.Size));
        if (_nos.Count == 0)
        {
            Texto(context, "Nenhuma sala no cena.json. Monte as salas na aba 🏠 Cena.", new Point(Margem, Margem), 13, Tema.Pincel(Tema.Mudo));
            return;
        }
        var porNome = new Dictionary<string, NoGrafo>(StringComparer.Ordinal);
        foreach (NoGrafo n in _nos) porNome.TryAdd(n.Nome, n);
        var linha = new Pen(Tema.Pincel(Tema.Azul), 1.5);
        var linhaRuim = new Pen(Tema.Pincel(Tema.Vermelho), 1.5, new DashStyle([4, 3], 0));
        IBrush vermelho = Tema.Pincel(Tema.Vermelho);

        // as setas primeiro, para as caixas ficarem por cima
        foreach (NoGrafo n in _nos)
        {
            int quebradas = 0;
            foreach (string d in n.Destinos)
            {
                if (porNome.TryGetValue(d, out NoGrafo? alvo))
                {
                    if (ReferenceEquals(alvo, n)) continue; // a porta que volta para a mesma sala: sem seta
                    Seta(context, linha, Centro(n), Centro(alvo));
                }
                else
                {
                    // o destino que não existe: uma seta curta para baixo, em vermelho, com o nome escrito
                    double y = n.Y + AlturaNo + 6 + quebradas * 16;
                    Point a = new(n.X + 10, n.Y + AlturaNo), b = new(n.X + 10, y + 8);
                    context.DrawLine(linhaRuim, a, b);
                    Texto(context, "→ " + d, new Point(n.X + 16, y), 11, vermelho);
                    quebradas++;
                }
            }
        }

        foreach (NoGrafo n in _nos)
        {
            var caixa = new Rect(n.X, n.Y, LarguraNo, AlturaNo);
            bool temQuebrada = n.Destinos.Any(d => !porNome.ContainsKey(d));
            context.DrawRectangle(Tema.Pincel(Tema.Sup0), new Pen(temQuebrada ? vermelho : Tema.Pincel(Tema.Sup2), 1.5), caixa, 8, 8);
            Texto(context, Cortar(n.Nome, 20), new Point(n.X + 8, n.Y + 6), 13, Tema.Pincel(Tema.Texto));
            string resumo = $"{n.Objetos} objeto(s), {n.Destinos.Count} saída(s)";
            Texto(context, resumo, new Point(n.X + 8, n.Y + 28), 11, Tema.Pincel(Tema.Texto3));
        }
    }

    private static Point Centro(NoGrafo n) => new(n.X + LarguraNo / 2, n.Y + AlturaNo / 2);

    /// <summary>O ponto onde a reta do centro da caixa até <paramref name="para"/> sai da borda da caixa.</summary>
    private static Point NaBorda(Point centro, Point para)
    {
        double dx = para.X - centro.X, dy = para.Y - centro.Y;
        if (Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9) return centro;
        double tx = Math.Abs(dx) < 1e-9 ? double.MaxValue : LarguraNo / 2 / Math.Abs(dx);
        double ty = Math.Abs(dy) < 1e-9 ? double.MaxValue : AlturaNo / 2 / Math.Abs(dy);
        double t = Math.Min(tx, ty);
        return new Point(centro.X + dx * t, centro.Y + dy * t);
    }

    /// <summary>A linha de borda a borda, com a ponta da seta no destino.</summary>
    private static void Seta(DrawingContext c, Pen pen, Point de, Point para)
    {
        Point a = NaBorda(de, para), b = NaBorda(para, de);
        c.DrawLine(pen, a, b);
        double ang = Math.Atan2(b.Y - a.Y, b.X - a.X);
        const double tam = 9, abre = 0.45;
        var p1 = new Point(b.X - tam * Math.Cos(ang - abre), b.Y - tam * Math.Sin(ang - abre));
        var p2 = new Point(b.X - tam * Math.Cos(ang + abre), b.Y - tam * Math.Sin(ang + abre));
        c.DrawLine(pen, b, p1);
        c.DrawLine(pen, b, p2);
    }

    private static string Cortar(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    private static void Texto(DrawingContext c, string s, Point p, double tamanho, IBrush pincel) =>
        c.DrawText(new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, tamanho, pincel), p);
}
