using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio;

/// <summary>
/// A tela em 4 vistas de um <see cref="Viewport3DControl"/> (Ctrl+Alt+Q, como o "Toggle Quad View" do Blender): Topo em
/// cima à esquerda, a vista livre (a de sempre) em cima à direita, Frente embaixo à esquerda e Direita embaixo à direita.
/// As três vistas fixas são ortográficas, não giram (arrastar move a vista) e mexem na mesma cena: a mesma seleção, o
/// mesmo Modo Edição e o mesmo desfazer, porque o <see cref="SceneDocument"/> é um só. O jeito de desenhar (sombra,
/// aramado, texturas, eixos) segue a vista livre; a Prévia PS1 fica só nela (nas vistas fixas a forma importa mais que a
/// neblina). Serve ao Viewport do PS1 (MainWindow) e às vistas do PS2 (Cena e Modelos): a vista livre precisa estar
/// dentro de um <see cref="Decorator"/> (um Border).
/// </summary>
public sealed class QuatroVistas
{
    private readonly Viewport3DControl _livre;
    private readonly List<Viewport3DControl> _fixas = [];
    private Grid? _grade;
    private Decorator? _lugar;

    public QuatroVistas(Viewport3DControl livre)
    {
        _livre = livre;
        livre.QuatroVistasPedidas += Alternar;
    }

    /// <summary>A tela está em 4 vistas.</summary>
    public bool Ligada => _grade != null;

    /// <summary>As três vistas fixas (Topo, Frente, Direita), na ordem; vazio com a tela em uma vista.</summary>
    public IReadOnlyList<Viewport3DControl> Fixas => _fixas;

    /// <summary>Recados para a barra de status.</summary>
    public event Action<string>? Status;

    /// <summary>Ligou ou desligou.</summary>
    public event Action? Mudou;

    /// <summary>A janela liga os eventos dela em cada vista fixa nova (menu de adicionar, status, renomear).</summary>
    public Action<Viewport3DControl>? Preparar { get; set; }

    /// <summary>Liga ou desliga a tela em 4 vistas.</summary>
    public void Alternar()
    {
        if (_grade != null) Desligar();
        else Ligar();
        _livre.Focus();
        Mudou?.Invoke();
    }

    private void Ligar()
    {
        if (_livre.Parent is not Decorator lugar) return;
        _lugar = lugar;
        lugar.Child = null;
        _grade = new Grid { RowDefinitions = new RowDefinitions("*,*"), ColumnDefinitions = new ColumnDefinitions("*,*") };
        Celula(Fixa(ViewPreset.Top), 0, 0);
        Celula(_livre, 0, 1);
        Celula(Fixa(ViewPreset.Front), 1, 0);
        Celula(Fixa(ViewPreset.Right), 1, 1);
        lugar.Child = _grade;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            foreach (Viewport3DControl v in _fixas) v.FrameAll(); // depois do layout: o enquadramento usa o tamanho da vista
        });
        Status?.Invoke("Tela em 4 vistas: Topo, Frente e Direita (ortográficas, não giram) e a vista livre. Ctrl+Alt+Q volta para uma.");
    }

    private void Desligar()
    {
        if (_grade == null || _lugar == null) return;
        _livre.SoltarEspelhos();
        _fixas.Clear();
        foreach (Border celula in _grade.Children.OfType<Border>()) celula.Child = null; // a vista livre sai do quadro dela
        _grade.Children.Clear();
        _lugar.Child = _livre;
        _grade = null;
        _lugar = null;
        Status?.Invoke("Tela em uma vista.");
    }

    private void Celula(Control c, int linha, int coluna)
    {
        var borda = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x31, 0x32, 0x44)),
            BorderThickness = new Thickness(coluna == 1 ? 1 : 0, linha == 1 ? 1 : 0, 0, 0),
            ClipToBounds = true,
            Child = c,
        };
        Grid.SetRow(borda, linha);
        Grid.SetColumn(borda, coluna);
        _grade!.Children.Add(borda);
    }

    private Viewport3DControl Fixa(ViewPreset vista)
    {
        var v = new Viewport3DControl { GiroTravado = true, Ps1Preview = false, Focusable = true };
        v.Camera.SetView(vista);
        v.Camera.Orthographic = true;
        v.QuatroVistasPedidas += Alternar;
        _livre.LigarEspelho(v);
        Preparar?.Invoke(v);
        _fixas.Add(v);
        return v;
    }
}
