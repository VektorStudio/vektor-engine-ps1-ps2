using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>A aba 👾 Spawns (ver <see cref="Ps2SpawnsViewModel"/>): a lista, o mapa 3D da sala e a vista de cima.</summary>
public partial class Ps2SpawnsPanel : UserControl
{
    private Ps2SpawnsViewModel? _vm;

    public Ps2SpawnsPanel()
    {
        InitializeComponent();
        // o PS2 não desenha como o PS1: a prévia vai lisa, com os eixos do PS2; o mapa só mostra (não move os objetos)
        Mapa.Ps1Preview = false;
        Mapa.Dithering = false;
        Mapa.EixosPs2 = true;
        Mapa.SomenteVer = true;
        Mapa.PontoEscolhido += v => _vm?.PorEm(v);
        Mapa.MarcaClicada += i => _vm?.EscolherPorIndice(i);
        DataContextChanged += (_, _) => Ligar(DataContext as Ps2SpawnsViewModel);
    }

    private void Ligar(Ps2SpawnsViewModel? vm)
    {
        if (_vm != null)
        {
            _vm.Mudou -= DesenharMarcas;
            _vm.DocumentoTrocou -= TrocarSala;
            _vm.IrPara -= IrPara;
            _vm.PropertyChanged -= OnVmMudou;
        }
        _vm = vm;
        Vista.Vm = vm;
        if (vm == null) return;
        vm.Mudou += DesenharMarcas;
        vm.DocumentoTrocou += TrocarSala;
        vm.IrPara += IrPara;
        vm.PropertyChanged += OnVmMudou;
        TrocarSala();
    }

    private void OnVmMudou(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Ps2SpawnsViewModel.PorNoClique) && _vm != null)
        {
            Mapa.PontoArmado = _vm.PorNoClique;
            AbaMapa3d.IsSelected = AbaMapa3d.IsSelected || _vm.PorNoClique;
        }
    }

    private void TrocarSala()
    {
        if (_vm == null) return;
        Mapa.Scene = _vm.Documento;
        DesenharMarcas();
        // enquadra a sala (sem o terreno, que é o mundo todo) e, sem objetos, as marcas
        if (_vm.Destinos.FirstOrDefault() is { } d) Mapa.FrameCaixa(d.Min, d.Max);
        else if (Mapa.Overlays.Count > 0) Mapa.FrameCaixa(Mapa.Overlays.Select(o => o.Min).Aggregate(System.Numerics.Vector3.Min),
                                                          Mapa.Overlays.Select(o => o.Max).Aggregate(System.Numerics.Vector3.Max));
        else Mapa.FrameAll();
    }

    private void DesenharMarcas()
    {
        if (_vm == null) return;
        Mapa.Overlays.Clear();
        Mapa.Overlays.AddRange(_vm.Marcas());
        Mapa.InvalidateVisual();
        Vista.InvalidateVisual();
    }

    private void IrPara(System.Numerics.Vector3 min, System.Numerics.Vector3 max)
    {
        AbaMapa3d.IsSelected = true;
        Mapa.FrameCaixa(min, max);
        Mapa.InvalidateVisual();
    }
}

/// <summary>
/// A vista de cima dos spawns de uma sala: a grade de 1 m, cada ponto com a seta do giro e a cor do tipo (mob vermelho,
/// NPC verde, chefe roxo); arrastar move o ponto (de 0,25 em 0,25 m), a roda sobre o ponto gira 15° e fora dele aproxima.
/// </summary>
public sealed class VistaSpawns : Control
{
    private Ps2SpawnsViewModel? _vm;
    private double _metros = 24; // o lado visível
    private SpawnLinha? _arrastando;

    public Ps2SpawnsViewModel? Vm
    {
        get => _vm;
        set
        {
            if (_vm != null) _vm.Mudou -= InvalidateVisual;
            _vm = value;
            if (_vm != null) _vm.Mudou += InvalidateVisual;
            InvalidateVisual();
        }
    }

    public VistaSpawns()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    private double Escala => Math.Min(Bounds.Width, Bounds.Height) / _metros;

    /// <summary>O meio da vista: o meio dos objetos da sala (a casa do Farol fica em x = 200); sem objetos, a origem.</summary>
    private (double X, double Z) Centro()
    {
        if (_vm?.Destinos.FirstOrDefault(d => d.Rotulo.StartsWith("🏠", StringComparison.Ordinal)) is { } d)
            return (Math.Round((d.Min.X + d.Max.X) / 2), Math.Round((d.Min.Z + d.Max.Z) / 2));
        return (0, 0);
    }

    private Point NaTela(double x, double z)
    {
        var (cx, cz) = Centro();
        return new(Bounds.Width / 2 + (x - cx) * Escala, Bounds.Height / 2 - (z - cz) * Escala);
    }

    private (double X, double Z) NoMundo(Point p)
    {
        var (cx, cz) = Centro();
        return (cx + (p.X - Bounds.Width / 2) / Escala, cz - (p.Y - Bounds.Height / 2) / Escala);
    }

    // DS7 (20/11/2026): as cores do mapa pelos papéis do tema (antes fixas: o mapa ficava escuro e o texto branco nos temas
    // claros); a cor de cada tipo é o papel dele, que cada tema pinta à sua maneira
    private static IBrush Cor(string tipo) => tipo switch
    {
        "npc" => Temas.Tema.Pincel(Temas.Tema.Verde),
        "chefe" => Temas.Tema.Pincel(Temas.Tema.Roxo),
        _ => Temas.Tema.Pincel(Temas.Tema.Vermelho),
    };

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Temas.Tema.Pincel(Temas.Tema.Fundo0), new Rect(Bounds.Size));
        var grade = new Pen(Temas.Tema.Pincel(Temas.Tema.Sup0), 1);
        var eixo = new Pen(Temas.Tema.Pincel(Temas.Tema.Sup2), 1.5);
        IBrush texto = Temas.Tema.Pincel(Temas.Tema.Texto);
        int n = (int)Math.Ceiling(_metros / 2) + 1;
        var (gx, gz) = Centro();
        for (int i = -n; i <= n; i++)
        {
            Pen p = i == 0 ? eixo : grade;
            context.DrawLine(p, NaTela(gx + i, gz - n), NaTela(gx + i, gz + n));
            context.DrawLine(p, NaTela(gx - n, gz + i), NaTela(gx + n, gz + i));
        }
        if (_vm == null) return;
        // a planta dos objetos da sala (os triângulos vistos de cima, em cinza; o terreno fica de fora)
        var planta = new SolidColorBrush(Color.FromArgb(0x50, 0x9A, 0x9F, 0xB5));
        foreach (SceneObject o in _vm.Documento.Objects.Where(o => o.Name != "terreno"))
        {
            System.Numerics.Matrix4x4 w = _vm.Documento.WorldMatrix(o);
            var pts = o.Mesh.Positions.Select(v => System.Numerics.Vector3.Transform(v, w)).ToList();
            foreach (MeshTriangle t in o.Mesh.Triangles)
            {
                var g = new StreamGeometry();
                using (StreamGeometryContext c = g.Open())
                {
                    c.BeginFigure(NaTela(pts[t.I0].X, pts[t.I0].Z), true);
                    c.LineTo(NaTela(pts[t.I1].X, pts[t.I1].Z));
                    c.LineTo(NaTela(pts[t.I2].X, pts[t.I2].Z));
                    c.EndFigure(true);
                }
                context.DrawGeometry(planta, null, g);
            }
        }
        double r = Math.Max(5, 0.35 * Escala);
        foreach (SpawnLinha s in _vm.PontosDaVista())
        {
            Point c = NaTela(s.X, s.Z);
            IBrush cor = Cor(s.Tipo);
            if (s.Gatilho == "perto" && s.Distancia > 0)
                context.DrawEllipse(null, new Pen(cor, 1, DashStyle.Dash), c, s.Distancia * Escala, s.Distancia * Escala);
            context.DrawEllipse(cor, ReferenceEquals(s, _vm.Selecionado) ? new Pen(texto, 2) : null, c, r, r);
            // a seta do giro: o yaw 0 olha para +Z (para cima na vista)
            double a = s.YawGraus * Math.PI / 180;
            context.DrawLine(new Pen(texto, 2), c, new Point(c.X + Math.Sin(a) * r * 2, c.Y - Math.Cos(a) * r * 2));
            var t = new FormattedText($"{s.Nome} ({s.Tipo} x{(int)s.Maximo})", System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, Typeface.Default, 11, texto);
            context.DrawText(t, new Point(c.X + r + 3, c.Y - 7));
        }
    }

    private SpawnLinha? Achar(Point p)
    {
        if (_vm == null) return null;
        double r = Math.Max(8, 0.5 * Escala);
        return _vm.PontosDaVista().LastOrDefault(s =>
        {
            Point c = NaTela(s.X, s.Z);
            return Math.Abs(c.X - p.X) <= r && Math.Abs(c.Y - p.Y) <= r;
        });
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_vm == null) return;
        _arrastando = Achar(e.GetPosition(this));
        if (_arrastando != null)
        {
            _vm.Selecionado = _arrastando;
            e.Pointer.Capture(this);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_arrastando == null) return;
        var (x, z) = NoMundo(e.GetPosition(this));
        _arrastando.X = Math.Round(x * 4) / 4;
        _arrastando.Z = Math.Round(z * 4) / 4;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _arrastando = null;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Achar(e.GetPosition(this)) is { } s)
        {
            double g = s.YawGraus + (e.Delta.Y > 0 ? 15 : -15);
            s.YawGraus = ((g % 360) + 360) % 360;
        }
        else
        {
            _metros = Math.Clamp(_metros * (e.Delta.Y > 0 ? 0.8 : 1.25), 4, 200);
            InvalidateVisual();
        }
        e.Handled = true;
    }
}
