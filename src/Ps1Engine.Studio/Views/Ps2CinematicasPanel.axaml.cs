using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// A aba 🎬 Cinemáticas (ver <see cref="Ps2CinematicasViewModel"/>): as cenas, a linha do tempo de cada uma (o começo, o fim,
/// as marcas por tipo) e a prévia no mapa da sala: a câmera da cena, as faixas de cinema, a legenda, o escuro e o flash,
/// com as contas da engine (<see cref="Ps2CinematicaPrevia"/>).
/// </summary>
public partial class Ps2CinematicasPanel : UserControl
{
    private Ps2CinematicasViewModel? _vm;
    private readonly DispatcherTimer _relogio = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private DateTime _ultimo;

    public Ps2CinematicasPanel()
    {
        InitializeComponent();
        Previa.Ps1Preview = false;
        Previa.Dithering = false;
        Previa.EixosPs2 = true;
        Previa.SomenteVer = true;
        _relogio.Tick += (_, _) => Andar();
        DataContextChanged += (_, _) => Ligar(DataContext as Ps2CinematicasViewModel);
    }

    private void Ligar(Ps2CinematicasViewModel? vm)
    {
        if (_vm != null)
        {
            _vm.Mudou -= Atualizar;
            _vm.PreviaTrocou -= TrocarSala;
        }
        _vm = vm;
        Linha.Vm = vm;
        if (vm == null) return;
        vm.Mudou += Atualizar;
        vm.PreviaTrocou += TrocarSala;
        TrocarSala();
    }

    private void TrocarSala()
    {
        if (_vm == null) return;
        Previa.Scene = _vm.DocumentoPrevia;
        Previa.FrameAll();
        Atualizar();
    }

    /// <summary>A prévia no tempo de agora: a câmera da cena (se já houve uma marca de câmera) e a camada de cinema.</summary>
    public void Atualizar()
    {
        Linha.InvalidateVisual();
        if (_vm?.QuadroDaPrevia() is not { } q)
        {
            Previa.Cinema = null;
            Previa.InvalidateVisual();
            return;
        }
        if (q.Camera is { } c)
        {
            // a câmera do jogo (Y para cima) no viewport (Y para baixo): o alvo, a distância e os ângulos do OrbitCamera
            Vector3 olho = Ps2MapaVista.NoStudio(c[0], c[1], c[2]), alvo = Ps2MapaVista.NoStudio(c[3], c[4], c[5]);
            Vector3 d = olho - alvo;
            float dist = d.Length();
            if (dist > 1e-3f)
            {
                d /= dist;
                Previa.Camera.Target = alvo;
                Previa.Camera.Distance = dist;
                Previa.Camera.Pitch = MathF.Asin(Math.Clamp(-d.Y, -1f, 1f)) * 180f / MathF.PI;
                Previa.Camera.Yaw = MathF.Atan2(-d.X, -d.Z) * 180f / MathF.PI;
                Previa.Camera.FovYDegrees = 36f; // o campo de visão vertical do jogo (DT-337)
            }
        }
        string? legenda = q.Legenda;
        string? quem = null;
        if (legenda != null && legenda.IndexOf(": ", StringComparison.Ordinal) is var k && k > 0)
        {
            quem = legenda[..k];
            legenda = legenda[(k + 2)..];
        }
        bool branco = q.Flash > q.Escuro;
        float fade = (branco ? q.Flash : q.Escuro) / 128f;
        string legendaTempo = $"{_vm.Tempo.ToString("0.0", CultureInfo.CurrentCulture)} s de {_vm.Duracao.ToString("0.0", CultureInfo.CurrentCulture)} s";
        Previa.Cinema = new CinemaOverlay(true, quem, legenda != null ? [legenda] : [], fade, branco, legendaTempo);
        TempoText.Text = legendaTempo;
        Previa.InvalidateVisual();
    }

    private void OnTocar(object? sender, RoutedEventArgs e)
    {
        if (_vm == null) return;
        if (_vm.Tempo >= _vm.Duracao) _vm.Tempo = 0;
        _ultimo = DateTime.Now;
        _relogio.Start();
    }

    private void OnParar(object? sender, RoutedEventArgs e) => _relogio.Stop();

    private void OnComeco(object? sender, RoutedEventArgs e)
    {
        _relogio.Stop();
        if (_vm != null) _vm.Tempo = 0;
    }

    private void Andar()
    {
        if (_vm == null) return;
        DateTime agora = DateTime.Now;
        double t = _vm.Tempo + (agora - _ultimo).TotalSeconds;
        _ultimo = agora;
        if (t >= _vm.Duracao)
        {
            t = _vm.Duracao;
            _relogio.Stop();
        }
        _vm.Tempo = t;
    }
}

/// <summary>
/// A linha do tempo de uma cena: a régua em segundos, uma faixa por tipo de marca (a câmera, a fala, quem anda...), cada
/// marca como um bloco do começo ao fim dela (as que não duram, um losango), a linha verde do começo, a vermelha do fim
/// (a conta da engine: a marca de fim ou o fim da última coisa que dura) e a amarela do tempo da prévia. Clicar numa marca
/// escolhe ela; arrastar muda o tempo dela (de 0,1 em 0,1 s); clicar no vazio leva a prévia até ali.
/// </summary>
public sealed class LinhaDoTempoCena : Control
{
    private const double Rotulos = 78, Regua = 20, Faixa = 22;
    private Ps2CinematicasViewModel? _vm;
    private MarcaLinha? _arrastando;
    private bool _arrastouTempo;

    public Ps2CinematicasViewModel? Vm
    {
        get => _vm;
        set
        {
            _vm = value;
            InvalidateVisual();
        }
    }

    public LinhaDoTempoCena()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    private static readonly Dictionary<string, Color> Cores = new()
    {
        ["camera"] = Color.FromRgb(0x89, 0xB4, 0xFA), ["fala"] = Color.FromRgb(0xA6, 0xE3, 0xA1), ["andar"] = Color.FromRgb(0xF9, 0xE2, 0xAF),
        ["estado"] = Color.FromRgb(0xFA, 0xB3, 0x87), ["escuro"] = Color.FromRgb(0x6C, 0x70, 0x86), ["musica"] = Color.FromRgb(0xCB, 0xA6, 0xF7),
        ["filme"] = Color.FromRgb(0x94, 0xE2, 0xD5), ["flash"] = Color.FromRgb(0xFF, 0xFF, 0xFF), ["fim"] = Color.FromRgb(0xF3, 0x8B, 0xA8),
    };

    private static readonly Dictionary<string, string> Nomes = new()
    {
        ["camera"] = "📷 câmera", ["fala"] = "💬 fala", ["andar"] = "🚶 anda", ["estado"] = "🎭 estado", ["escuro"] = "🌑 escuro",
        ["musica"] = "🎵 música", ["filme"] = "🎬 filme", ["flash"] = "⚡ flash", ["fim"] = "■ fim",
    };

    private double Total => Math.Max(2, (_vm?.Duracao ?? 0) * 1.08 + 0.5);

    private double X(double t) => Rotulos + t / Total * Math.Max(1, Bounds.Width - Rotulos - 8);

    private double T(double x) => Math.Max(0, (x - Rotulos) / Math.Max(1, Bounds.Width - Rotulos - 8) * Total);

    private static bool Dura(MarcaLinha m) => m.Tipo is "fala" or "andar" or "escuro" or "flash";

    private (MarcaLinha M, Rect R)[] Blocos()
    {
        if (_vm?.Selecionada is not { } c) return [];
        var r = new List<(MarcaLinha, Rect)>();
        IReadOnlyList<string> tipos = Ps2Cinematicas.Tipos;
        foreach (MarcaLinha m in c.Marcas)
        {
            int f = Math.Max(0, tipos.ToList().IndexOf(m.Tipo));
            double y = Regua + f * Faixa + 3, x0 = X(m.T);
            double x1 = Dura(m) ? Math.Max(x0 + 8, X(m.T + Math.Max(0, m.Segundos))) : x0 + 8;
            r.Add((m, new Rect(Dura(m) ? x0 : x0 - 4, y, x1 - x0, Faixa - 6)));
        }
        return [.. r];
    }

    public override void Render(DrawingContext context)
    {
        // as cores pelo tema (DS3, 17/11): o fundo, as linhas e os rótulos seguem o tema claro ou escuro
        IBrush rotulo = Temas.Tema.Pincel(Temas.Tema.Texto3);
        context.FillRectangle(Temas.Tema.Pincel(Temas.Tema.Fundo1), new Rect(Bounds.Size));
        var fino = new Pen(Temas.Tema.Pincel(Temas.Tema.Sup0), 1);
        IReadOnlyList<string> tipos = Ps2Cinematicas.Tipos;
        double altura = Regua + tipos.Count * Faixa;
        for (int f = 0; f < tipos.Count; f++)
        {
            double y = Regua + f * Faixa;
            context.DrawLine(fino, new Point(0, y), new Point(Bounds.Width, y));
            Texto(context, Nomes.GetValueOrDefault(tipos[f], tipos[f]), new Point(4, y + 4), 11, rotulo);
        }
        // a régua: um traço por segundo (com o número) e meio segundo menor
        for (double s = 0; s <= Total; s += 0.5)
        {
            bool inteiro = Math.Abs(s - Math.Round(s)) < 1e-6;
            context.DrawLine(fino, new Point(X(s), inteiro ? 4 : 12), new Point(X(s), inteiro ? altura : Regua));
            if (inteiro) Texto(context, $"{s:0} s", new Point(X(s) + 2, 2), 10, rotulo);
        }
        if (_vm?.Selecionada is null)
        {
            Texto(context, "Escolha ou crie uma cena (➕ Nova cena) para ver a linha do tempo.", new Point(Rotulos, Regua + 30), 13, Temas.Tema.Pincel(Temas.Tema.Texto2));
            return;
        }
        foreach (var (m, r) in Blocos())
        {
            Color cor = Cores.GetValueOrDefault(m.Tipo, Colors.Gray);
            bool escolhida = ReferenceEquals(m, _vm.MarcaSelecionada);
            context.DrawRectangle(new SolidColorBrush(cor, Dura(m) ? 0.75 : 1), escolhida ? new Pen(Temas.Tema.Pincel(Temas.Tema.Texto), 2) : null, r, 3, 3);
            string rot = m.Tipo switch
            {
                "fala" => (m.Quem.Trim().Length > 0 ? m.Quem.Trim() + ": " : "") + m.Texto.Trim(),
                "escuro" => $"até {m.Alfa:0}",
                "estado" => m.Estado,
                "andar" => $"{m.Entidade} → {m.X:0.#}, {m.Z:0.#}",
                "musica" => m.Faixa.Trim().Length > 0 ? m.Faixa.Trim() : $"vol {m.Volume:0}",
                _ => "",
            };
            if (rot.Length > 0 && r.Width > 30)
            {
                using (context.PushClip(r)) Texto(context, rot, new Point(r.X + 4, r.Y + 1), 10, Brushes.Black);
            }
        }
        // o começo (verde), o fim (vermelho) e o tempo da prévia (amarelo)
        double fim = _vm.Duracao;
        IBrush verde = Temas.Tema.Pincel(Temas.Tema.Verde), vermelho = Temas.Tema.Pincel(Temas.Tema.Vermelho);
        context.DrawLine(new Pen(verde, 2), new Point(X(0), Regua), new Point(X(0), altura));
        Texto(context, "▶ começa", new Point(X(0) + 3, altura + 2), 11, verde);
        context.DrawLine(new Pen(vermelho, 2), new Point(X(fim), Regua), new Point(X(fim), altura));
        Texto(context, $"■ termina em {fim.ToString("0.0", CultureInfo.CurrentCulture)} s", new Point(Math.Max(Rotulos, X(fim) - 150), altura + 2), 11, vermelho);
        context.DrawLine(new Pen(Temas.Tema.Pincel(Temas.Tema.Amarelo), 2), new Point(X(_vm.Tempo), 0), new Point(X(_vm.Tempo), altura));
    }

    private static void Texto(DrawingContext ctx, string s, Point p, double tam, IBrush cor) =>
        ctx.DrawText(new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, tam, cor), p);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_vm == null) return;
        Point p = e.GetPosition(this);
        _arrastando = Blocos().LastOrDefault(b => b.R.Inflate(2).Contains(p)).M;
        if (_arrastando != null) _vm.MarcaSelecionada = _arrastando;
        else
        {
            _vm.Tempo = Math.Min(T(p.X), _vm.Duracao);
            _arrastouTempo = true;
        }
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_vm == null) return;
        double t = T(e.GetPosition(this).X);
        if (_arrastando != null)
        {
            _arrastando.T = Math.Round(t * 10) / 10;
            _vm.Tempo = _arrastando.T;
        }
        else if (_arrastouTempo) _vm.Tempo = Math.Min(t, _vm.Duracao);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _arrastando = null;
        _arrastouTempo = false;
        e.Pointer.Capture(null);
    }
}
