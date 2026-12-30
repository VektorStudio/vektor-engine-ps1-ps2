using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// O Modo Edição da malha no PS2 (item 2 das ferramentas estilo Blender, 04/11/2026), aberto pelo ✏ Editar a malha da
/// prévia do objeto: o mesmo Viewport e as mesmas teclas do PS1 (1, 2 e 3; G/R/S; E, F, M, X; I inset, Ctrl+B chanfro,
/// Ctrl+R corte em laço, P separar, H/Shift+H/Alt+H ocultar), com os botões ao lado. ✔ Gravar manda a malha para quem
/// abriu (o modelo do objeto) e cada parte separada com P vira um objeto novo do projeto.
/// </summary>
public sealed class Ps2EditarMalhaWindow : Window
{
    private const string NomeTextura = "ps2edicao";
    private static readonly IBrush Texto = Tema.Pincel("#CDD6F4");
    private readonly Func<SceneMesh, IReadOnlyList<SceneMesh>, string?> _gravar;
    private readonly NumericUpDown _largura = new() { Minimum = 0.01m, Maximum = 5, Increment = 0.05m, Value = 0.1m, FormatString = "0.00", FontSize = 11, Width = 110 };
    private readonly NumericUpDown _inset = new() { Minimum = 0.05m, Maximum = 0.9m, Increment = 0.05m, Value = 0.25m, FormatString = "0.00", FontSize = 11, Width = 110 };
    private readonly TextBlock _info = new() { FontSize = 11, Foreground = Texto, TextWrapping = TextWrapping.Wrap };
    private readonly Guid _principal;

    /// <param name="nome">O nome do objeto.</param>
    /// <param name="malha">A malha do objeto (eixos do Studio; a janela edita uma cópia).</param>
    /// <param name="textura">A textura do objeto para a prévia (ou null).</param>
    /// <param name="gravar">Recebe a malha editada e as partes separadas; devolve null (deu certo) ou o erro.</param>
    public Ps2EditarMalhaWindow(string nome, SceneMesh malha, TextureEntry? textura, Func<SceneMesh, IReadOnlyList<SceneMesh>, string?> gravar)
    {
        _gravar = gravar;
        Title = $"Editar a malha (PS2): {nome}";
        Width = 1200;
        Height = 760;
        Background = Tema.Pincel("#1E1E2E");
        Vista = new Viewport3DControl { Ps1Preview = false, Dithering = false, EixosPs2 = true, Focusable = true };
        Vista.TextureLookup = n => n == NomeTextura ? textura : null;
        var doc = new SceneDocument();
        SceneObject o = doc.Add(malha.Clone(), nome);
        if (textura != null) o.Texture = new ObjectTexture(NomeTextura);
        _principal = o.Id;
        doc.SelectOnly(o.Id);
        doc.EnterEditMode();
        Vista.Scene = doc;
        doc.Changed += Atualizar;

        var lado = new StackPanel { Spacing = 4, Margin = new Thickness(8), Width = 300 };
        lado.Children.Add(new TextBlock { Text = nome, FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Tema.Pincel("#F9E2AF") });
        var modos = new WrapPanel();
        modos.Children.Add(Botao("Vértice (1)", "BtnPs2EdVert", () => Vista.SetSelectMode(MeshSelectMode.Vertex)));
        modos.Children.Add(Botao("Aresta (2)", "BtnPs2EdAresta", () => Vista.SetSelectMode(MeshSelectMode.Edge)));
        modos.Children.Add(Botao("Face (3)", "BtnPs2EdFace", () => Vista.SetSelectMode(MeshSelectMode.Face)));
        lado.Children.Add(modos);
        var ops = new WrapPanel();
        ops.Children.Add(Botao("Inset (I)", "BtnPs2EdInset", () =>
        {
            Vista.FracaoInset = (float)(_inset.Value ?? 0.25m);
            Vista.Inset();
        }));
        ops.Children.Add(Botao("Chanfro (Ctrl+B)", "BtnPs2EdChanfro", () =>
        {
            Vista.LarguraChanfro = (float)(_largura.Value ?? 0.1m);
            Vista.Chanfrar();
        }));
        ops.Children.Add(Botao("Corte em laço (Ctrl+R)", "BtnPs2EdLaco", () => Vista.CorteEmLaco()));
        ops.Children.Add(Botao("Separar (P)", "BtnPs2EdSeparar", () => Vista.Separar()));
        ops.Children.Add(Botao("Ocultar (H)", "BtnPs2EdOcultar", () =>
        {
            if (doc.Edit is { } e && doc.EditObject is { } eo) e.Ocultar(eo.Mesh, outras: false);
            doc.NotifyChanged();
        }));
        ops.Children.Add(Botao("Mostrar tudo (Alt+H)", "BtnPs2EdMostrar", () =>
        {
            doc.Edit?.Ocultas.Clear();
            doc.NotifyChanged();
        }));
        lado.Children.Add(ops);
        lado.Children.Add(Rotulo("Largura do chanfro (m)", _largura));
        lado.Children.Add(Rotulo("Inset (parte do caminho até o centro)", _inset));
        lado.Children.Add(new TextBlock
        {
            Text = "As teclas do Blender valem com o mouse na vista: Tab sai e entra do Modo Edição, G/R/S movem, E extruda, F cria face, M mescla, X apaga, Ctrl+Z desfaz.",
            FontSize = 11, Foreground = Tema.Pincel("#A6ADC8"), TextWrapping = TextWrapping.Wrap,
        });
        lado.Children.Add(_info);
        lado.Children.Add(Botao("✔ Gravar no objeto", "BtnPs2EdGravar", () => Gravar()));

        var raiz = new DockPanel();
        DockPanel.SetDock(lado, Dock.Left);
        raiz.Children.Add(new ScrollViewer { Content = lado });
        raiz.Children.Add(new Border { Background = Tema.Pincel("#11111B"), Child = Vista, Margin = new Thickness(6) });
        Content = raiz;
        Vista.FrameAll();
        Atualizar();
    }

    public Viewport3DControl Vista { get; }

    public string InfoText => _info.Text ?? string.Empty;

    /// <summary>Quantas vezes o Gravar deu certo.</summary>
    public int Gravados { get; private set; }

    /// <summary>Grava a malha e as partes separadas; devolve se deu certo.</summary>
    public bool Gravar()
    {
        SceneDocument doc = Vista.Scene;
        if (doc.Find(_principal) is not { } o)
        {
            _info.Text = "✖ O objeto principal saiu da cena.";
            return false;
        }
        var partes = doc.Objects.Where(x => x.Id != _principal).Select(x => x.Mesh).ToList();
        string? erro = _gravar(o.Mesh, partes);
        _info.Text = erro != null ? "✖ " + erro : $"✔ Gravado: {o.Mesh.Triangles.Count} triângulos" + (partes.Count > 0 ? $" e {partes.Count} parte(s) separada(s) como objeto(s) novo(s)." : ".");
        if (erro == null) Gravados++;
        return erro == null;
    }

    private void Atualizar()
    {
        if (Vista.Scene.Find(_principal) is not { } o) return;
        string modo = Vista.EditStatus();
        int partes = Vista.Scene.Objects.Count - 1;
        _info.Text = (modo.Length > 0 ? modo : $"{o.Mesh.Triangles.Count} triângulos") + (partes > 0 ? $"\n{partes} parte(s) separada(s): o Gravar as põe como objetos novos." : "");
    }

    private static StackPanel Rotulo(string texto, Control c)
    {
        var p = new StackPanel { Spacing = 2 };
        p.Children.Add(new TextBlock { Text = texto, FontSize = 11, Foreground = Texto });
        p.Children.Add(c);
        return p;
    }

    private Button Botao(string texto, string nome, Action acao)
    {
        var b = new Button { Name = nome, Content = texto, FontSize = 11, Padding = new Thickness(8, 4), Margin = new Thickness(0, 2, 4, 2), Background = Tema.Pincel("#313244"), Foreground = Texto };
        b.Click += (_, _) =>
        {
            acao();
            Vista.Focus();
        };
        return b;
    }
}
