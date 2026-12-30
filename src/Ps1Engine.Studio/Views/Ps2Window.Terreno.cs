using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Media;
using Ps1Engine.Studio.Temas;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// GP10 (20/11/2026): desenhar a estrada e os lugares planos clicando na vista de cima do terreno (a prévia do
/// <c>altura.png</c> em 🗺 Mundo → 🏔 Terreno). O clique põe o ponto no fim da estrada; o Shift+clique põe um lugar plano
/// na altura do chão ali. A conta fica no modelo da tela (<see cref="ViewModels.Ps2ProjetoViewModel.TerrenoClique"/>);
/// aqui só o clique e as marcas por cima da imagem (a linha da estrada e os círculos dos planos).
/// </summary>
public partial class Ps2Window
{
    private void IniciarTerrenoClique()
    {
        TerVistaPainel.Cursor = new Cursor(StandardCursorType.Cross);
        TerVistaPainel.PointerPressed += (_, e) =>
        {
            if (Vm == null || !e.GetCurrentPoint(TerVistaPainel).Properties.IsLeftButtonPressed) return;
            Point p = e.GetPosition(TerVistaPainel);
            double w = TerVistaPainel.Bounds.Width, h = TerVistaPainel.Bounds.Height;
            if (w <= 0 || h <= 0) return;
            Vm.TerrenoClique(p.X / w, p.Y / h, (e.KeyModifiers & KeyModifiers.Shift) != 0);
            e.Handled = true;
        };
        if (Vm != null)
            Vm.PropertyChanged += (_, ev) =>
            {
                if (ev.PropertyName is nameof(ViewModels.Ps2ProjetoViewModel.TerEstrada) or nameof(ViewModels.Ps2ProjetoViewModel.TerPlanos)
                    or nameof(ViewModels.Ps2ProjetoViewModel.TerPrevia))
                    DesenharMarcasTerreno();
            };
        DesenharMarcasTerreno();
    }

    /// <summary>A linha da estrada (com um ponto em cada vértice) e os círculos dos lugares planos por cima da prévia.</summary>
    private void DesenharMarcasTerreno()
    {
        TerMarcasCanvas.Children.Clear();
        if (Vm == null) return;
        double w = TerVistaPainel.Width, h = TerVistaPainel.Height;
        var (estrada, planos) = Vm.TerrenoMarcas();
        IBrush laranja = Tema.Pincel(Tema.Laranja), azul = Tema.Pincel(Tema.Azul);
        if (estrada.Count >= 2)
            TerMarcasCanvas.Children.Add(new Polyline
            {
                Points = [.. estrada.Select(q => new Point(q.U * w, q.V * h))],
                Stroke = laranja,
                StrokeThickness = 3,
                IsHitTestVisible = false,
            });
        foreach ((double u, double v) in estrada)
        {
            var bola = new Ellipse { Width = 7, Height = 7, Fill = laranja, IsHitTestVisible = false };
            Canvas.SetLeft(bola, u * w - 3.5);
            Canvas.SetTop(bola, v * h - 3.5);
            TerMarcasCanvas.Children.Add(bola);
        }
        foreach ((double u, double v, double r) in planos)
        {
            double d = Math.Max(6, r * 2 * w);
            var anel = new Ellipse { Width = d, Height = d, Stroke = azul, StrokeThickness = 2, IsHitTestVisible = false };
            Canvas.SetLeft(anel, u * w - d / 2);
            Canvas.SetTop(anel, v * h - d / 2);
            TerMarcasCanvas.Children.Add(anel);
        }
    }
}
