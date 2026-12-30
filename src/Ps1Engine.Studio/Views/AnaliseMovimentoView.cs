using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Ps1Engine.Core.Filme3d;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// 31/10 (item A da captura): o desenho da análise do movimento na aba 🎬 Filme 3D, como os programas de captura de
/// laboratório: o esqueleto do quadro de agora de frente e de lado com o caminho dos tornozelos no corte inteiro (o
/// esquerdo em azul, o direito em vermelho), e os gráficos do joelho, do quadril e do cotovelo no tempo, com as faixas
/// do pé no chão embaixo e a linha do quadro de agora. Os números saem do <see cref="AnaliseMovimento"/>.
/// </summary>
public sealed class AnaliseMovimentoView : Control
{
    /// <summary>Os ossos da árvore de 32 pontos (o tronco, os braços, as pernas e a cabeça).</summary>
    public static readonly (int A, int B)[] Ossos =
    [
        (0, 1), (1, 2), (2, 3), (3, 4), (4, 5), (5, 6), (6, 7), (7, 8), (3, 11), (11, 12), (12, 13), (13, 14), (14, 15),
        (0, 18), (18, 19), (19, 20), (20, 21), (0, 22), (22, 23), (23, 24), (24, 25), (3, 26), (26, 27),
    ];

    private static readonly Color Esq = Color.FromRgb(0x89, 0xB4, 0xFA), Dir = Color.FromRgb(0xF3, 0x8B, 0xA8), Meio = Color.FromRgb(0xA6, 0xE3, 0xA1);
    private Filme3dAssado? _a;
    private List<QuadroAnalise> _q = [];
    private int _agora;

    public void Mostrar(Filme3dAssado? a, List<QuadroAnalise> q, int agora)
    {
        (_a, _q, _agora) = (a, q, agora);
        InvalidateVisual();
    }

    /// <summary>De que lado é o ponto (0 = o meio, 1 = a esquerda do ator, 2 = a direita).</summary>
    public static int Lado(int p) => p is >= 4 and <= 10 or >= 18 and <= 21 or 28 or 29 ? 1 : p is >= 11 and <= 17 or >= 22 and <= 25 or 30 or 31 ? 2 : 0;

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        context.FillRectangle(new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x2E)), new Rect(0, 0, w, h));
        var texto = new SolidColorBrush(Color.FromRgb(0xCD, 0xD6, 0xF4));
        void Escrever(string s, double x, double y, double tam = 11) =>
            context.DrawText(new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, tam, texto), new Point(x, y));
        if (_a == null || _a.Quadros.Count == 0 || w < 200)
        {
            Escrever("Sem o corpo para analisar.", 8, 8);
            return;
        }
        double lado = Math.Min(h, w * 0.22);
        Esqueleto(context, new Rect(0, 0, lado, h), v => v.X, "Frente", Escrever);
        Esqueleto(context, new Rect(lado, 0, lado, h), v => v.Z, "Lado (a frente à direita)", Escrever);
        Graficos(context, new Rect(2 * lado + 8, 0, w - 2 * lado - 8, h), Escrever);
    }

    private void Esqueleto(DrawingContext ctx, Rect r, Func<Vector3, float> horiz, string titulo, Action<string, double, double, double> escrever)
    {
        escrever(titulo, r.X + 4, r.Y + 2, 11);
        // a escala: 2,1 m de altura no quadro (o quadril no meio, um pouco acima)
        double esc = (r.Height - 20) / 2.1, cx = r.X + r.Width / 2, cy = r.Y + 20 + 0.9 * esc;
        Point P(Vector3 v) => new(cx + horiz(v) * esc, cy - v.Y * esc);
        // o caminho dos tornozelos no corte inteiro (no espaço do quadril, como na esteira)
        foreach (int l in (int[])[0, 1])
        {
            int t = l == 0 ? 20 : 24;
            var g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                bool comecou = false;
                foreach (QuadroAssado q in _a!.Quadros)
                {
                    if (q.Corpo == null) continue;
                    Point p = P(q.Corpo[t]);
                    if (!comecou) c.BeginFigure(p, false);
                    else c.LineTo(p);
                    comecou = true;
                }
                if (comecou) c.EndFigure(false);
            }
            ctx.DrawGeometry(null, new Pen(new SolidColorBrush(l == 0 ? Esq : Dir, 0.7), 1.2), g);
        }
        int k = Math.Clamp(_agora, 0, _a!.Quadros.Count - 1);
        if (_a.Quadros[k].Corpo is not { } corpo) return;
        foreach (var (a, b) in Ossos)
        {
            int s = Math.Max(Lado(a), Lado(b));
            ctx.DrawLine(new Pen(new SolidColorBrush(s == 1 ? Esq : s == 2 ? Dir : Meio), 3), P(corpo[a]), P(corpo[b]));
        }
        foreach (Vector3 v in corpo) ctx.DrawEllipse(Brushes.White, null, P(v), 1.6, 1.6);
    }

    private void Graficos(DrawingContext ctx, Rect r, Action<string, double, double, double> escrever)
    {
        if (_q.Count < 2) return;
        double t0 = _q[0].T, t1 = Math.Max(_q[^1].T, t0 + 1e-6);
        double faixaApoio = 22, alto = (r.Height - faixaApoio - 6) / 3;
        double X(double t) => r.X + 40 + (r.Width - 44) * (t - t0) / (t1 - t0);
        (string Nome, Func<QuadroAnalise, float[]> F, float Min, float Max)[] g =
        [
            ("Joelho", x => x.Joelho, 0, 120), ("Quadril", x => x.Quadril, -40, 80), ("Cotovelo", x => x.Cotovelo, 0, 150),
        ];
        for (int i = 0; i < g.Length; i++)
        {
            double y0 = r.Y + i * alto, y1 = y0 + alto - 4;
            ctx.FillRectangle(new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x25)), new Rect(r.X + 40, y0, r.Width - 44, alto - 4));
            escrever(g[i].Nome, r.X, y0 + 2, 10);
            escrever(string.Create(CultureInfo.InvariantCulture, $"{g[i].Max:0}°"), r.X, y0 + 14, 9);
            escrever(string.Create(CultureInfo.InvariantCulture, $"{g[i].Min:0}°"), r.X, y1 - 12, 9);
            double Y(float v) => y1 - (y1 - y0) * Math.Clamp((v - g[i].Min) / (g[i].Max - g[i].Min), 0, 1);
            foreach (int l in (int[])[0, 1])
            {
                var geo = new StreamGeometry();
                using (StreamGeometryContext c = geo.Open())
                {
                    c.BeginFigure(new Point(X(_q[0].T), Y(g[i].F(_q[0])[l])), false);
                    for (int k = 1; k < _q.Count; k++) c.LineTo(new Point(X(_q[k].T), Y(g[i].F(_q[k])[l])));
                    c.EndFigure(false);
                }
                ctx.DrawGeometry(null, new Pen(new SolidColorBrush(l == 0 ? Esq : Dir), 1.5), geo);
            }
        }
        // o pé no chão: uma faixa por pé
        double ya = r.Y + 3 * alto;
        escrever("No chão", r.X, ya + 2, 10);
        foreach (int l in (int[])[0, 1])
        {
            var pincel = new SolidColorBrush(l == 0 ? Esq : Dir);
            for (int k = 0; k < _q.Count; k++)
            {
                if (!_q[k].Apoio[l]) continue;
                double xa = X(_q[k].T), xb = k + 1 < _q.Count ? X(_q[k + 1].T) : xa + 2;
                ctx.FillRectangle(pincel, new Rect(xa, ya + l * (faixaApoio / 2), Math.Max(1, xb - xa), faixaApoio / 2 - 2));
            }
        }
        if (_a != null && _agora >= 0 && _agora < _a.Quadros.Count)
        {
            double xn = X(_a.Quadros[_agora].T);
            ctx.DrawLine(new Pen(Brushes.White, 1.5), new Point(xn, r.Y), new Point(xn, r.Bottom));
        }
    }
}
