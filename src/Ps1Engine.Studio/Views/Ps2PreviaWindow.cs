using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// A prévia de um objeto do projeto como o PS2 mostra (item 49d): o modelo girando no viewport com a textura já
/// convertida como o build converte (o lado, os 4 ou 8 bits, a paleta), a textura ampliada pixel a pixel, os números
/// (triângulos, RAM, VRAM, LOD) e o que fazer: aprovar, tirar do jogo (assets/ia_fora) ou trazer de volta.
/// </summary>
public sealed class Ps2PreviaWindow : Window
{
    private const string NomeTextura = "ps2previa";
    private readonly string _projeto;
    private string _pasta;
    private readonly Viewport3DControl _vista = new() { Ps1Preview = false, Dithering = false, EixosPs2 = true };
    private readonly TextBlock _info = new() { Foreground = Tema.Pincel(Tema.Texto), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4) };
    private readonly Image _textura = new() { Width = 256, Height = 256, Stretch = Stretch.Uniform };
    private readonly Button _tirar = new() { Margin = new Thickness(4) };
    private readonly Button _pintar = new() { Content = "🎨 Abrir em UV e pintar", Margin = new Thickness(4) };
    private readonly Button _voltar = new() { Content = "↩ Voltar à textura em caixa", Margin = new Thickness(4) };
    private readonly Button _editarUv = new() { Content = "✏ Editar a UV...", Margin = new Thickness(4), Name = "BtnEditarUvPs2" };
    private readonly Button _pintarMalha = new() { Content = "🖌 Pintar na malha...", Margin = new Thickness(4), Name = "BtnPintarMalhaPs2" };
    private readonly Button _editarMalha = new() { Content = "✏ Editar a malha...", Margin = new Thickness(4), Name = "BtnEditarMalhaPs2" };
    private readonly Button _perfil = new() { Content = "📏 Perfil...", Margin = new Thickness(4), Name = "BtnPerfilPs2" };
    private readonly NumericUpDown _detalhe = new() { Minimum = 0, Maximum = 1, Increment = 0.05m, Value = 0.35m, FormatString = "0.00", Width = 90 };
    private TextureEntry? _tex;

    /// <summary>O que aconteceu (para a janela do projeto atualizar a lista).</summary>
    public bool Mudou { get; private set; }
    public PreviaPs2? Previa { get; private set; }

    public Ps2PreviaWindow(string projeto, string pasta)
    {
        _projeto = projeto;
        _pasta = pasta;
        Title = "Como o PS2 mostra: " + pasta;
        Width = 1100;
        Height = 700;
        Background = Tema.Pincel(Tema.Fundo2); // DS7 (20/11/2026): pelo tema (antes fixo: ficava escuro nos temas claros)
        _vista.TextureLookup = n => n == NomeTextura ? _tex : null;
        var aprovar = new Button { Content = "✔ Aprovar (fica no jogo)", Margin = new Thickness(4) };
        aprovar.Click += (_, _) => Close();
        _tirar.Click += (_, _) => TrocarFora();
        _pintar.Click += (_, _) => Pintar();
        _voltar.Click += (_, _) => Voltar();
        _editarUv.Click += (_, _) => EditorUv()?.Show(this);
        _pintarMalha.Click += (_, _) => Pintura()?.Show(this);
        _editarMalha.Click += (_, _) => EditarMalha()?.Show(this);
        _perfil.Click += (_, _) => Perfil()?.Show(this);
        ToolTip.SetTip(_perfil, "O orçamento medido do tipo do objeto no PS2, a conferência, a redução para o perfil (grava o modelo) e o esqueleto nomeado");
        ToolTip.SetTip(_editarMalha, "O Modo Edição do objeto, com as teclas do Blender: vértice, aresta e face, extrudar, inset, chanfro, corte em laço, separar e ocultar; o Gravar grava o modelo do objeto");
        ToolTip.SetTip(_pintarMalha, "Pinta a textura direto no modelo 3D (pincel, conta-gotas, balde) na paleta da textura do GS; Gravar grava o PNG do objeto (só os pixels pintados mudam de cor)");
        ToolTip.SetTip(_editarUv, "Abre a UV do objeto no editor de UV: arrastar pontos e ilhas, girar, escalar, espelhar, encaixar no pixel e costurar; o Aplicar grava o modelo do objeto");
        var lado = new StackPanel { Width = 290, Margin = new Thickness(8) };
        lado.Children.Add(new TextBlock { Text = "A textura no GS (como o jogo leva)", Foreground = Tema.Pincel(Tema.Texto), FontWeight = FontWeight.Bold });
        lado.Children.Add(new Border { Background = Brushes.Black, Child = _textura, Margin = new Thickness(0, 4) });
        lado.Children.Add(_info);
        lado.Children.Add(new TextBlock
        {
            Text = "Gire a vista com o botão do meio do mouse e aproxime com a roda. Se o modelo saiu torto ou a textura ficou ruim, tire do jogo e gere de novo na 🤖 Produção IA.",
            Foreground = Tema.Pincel(Tema.Texto3), FontSize = 11, TextWrapping = TextWrapping.Wrap,
        });
        var botoes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8) };
        botoes.Children.Add(aprovar);
        botoes.Children.Add(_tirar);
        lado.Children.Add(botoes);
        // o UV e a textura pintada (item 49g): as cores do próprio modelo e o detalhe do material por cima
        lado.Children.Add(new TextBlock
        {
            Text = "UV e textura: abre o modelo em ilhas planas e pinta a textura com as cores dele (as do TripoSR) e o detalhe do material na força ao lado (0 = só as cores do modelo, 1 = só o material).",
            Foreground = Tema.Pincel(Tema.Texto3), FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0),
        });
        var uv = new StackPanel { Orientation = Orientation.Horizontal };
        uv.Children.Add(_detalhe);
        uv.Children.Add(_pintar);
        lado.Children.Add(uv);
        lado.Children.Add(_voltar);
        lado.Children.Add(_editarUv);
        lado.Children.Add(_pintarMalha);
        lado.Children.Add(_editarMalha);
        lado.Children.Add(_perfil);
        var raiz = new DockPanel();
        DockPanel.SetDock(lado, Dock.Left);
        raiz.Children.Add(lado);
        // o fundo da vista 3D e o da textura ficam escuros de propósito: é onde o modelo aparece, como na tela do console
        raiz.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(0x11, 0x11, 0x1B)), Child = _vista, Margin = new Thickness(8) });
        Content = raiz;
        Carregar();
    }

    private void Carregar()
    {
        try
        {
            Previa = Ps2Previa.De(_projeto, _pasta);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            _info.Text = "✖ " + e.Message;
            return;
        }
        PreviaPs2 p = Previa;
        Title = $"Como o PS2 mostra: {p.Nome}{(p.ForaDoJogo ? " (fora do jogo)" : "")}";
        _tirar.Content = p.ForaDoJogo ? "♻ Trazer de volta para o jogo" : "🗑 Tirar do jogo";
        _tex = p.Textura is { } t ? new TextureEntry(NomeTextura, "", t.Lado, t.Lado, t.Bits, t.Argb()) : null;
        _textura.Source = p.Textura is { } tx ? Imagem(tx) : null;
        var doc = new SceneDocument();
        if (p.Malha is { } m)
        {
            SceneObject o = doc.Add(m, p.Nome);
            if (_tex != null) o.Texture = new ObjectTexture(NomeTextura);
            doc.DeselectAll();
        }
        _vista.Scene = doc;
        if (doc.Objects.Count > 0) _vista.FrameAll();
        _info.Text = p.Resumo() + (p.Problemas.Count > 0 ? "\n⚠ " + string.Join("\n⚠ ", p.Problemas) : "") +
                     (p.ForaDoJogo ? "\n⛔ Fora do jogo: o build não leva este objeto." : "");
    }

    /// <summary>A textura em pixels do GS (a ampliação é sem filtro, pixel a pixel).</summary>
    private static Bitmap Imagem(Ps2Projeto.Ps2Textura t)
    {
        int[] argb = t.Argb();
        using var bmp = new SkiaSharp.SKBitmap(t.Lado, t.Lado, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Opaque);
        for (int y = 0; y < t.Lado; y++)
            for (int x = 0; x < t.Lado; x++) bmp.SetPixel(x, y, new SkiaSharp.SKColor(unchecked((uint)argb[y * t.Lado + x])));
        using var big = bmp.Resize(new SkiaSharp.SKImageInfo(256, 256), SkiaSharp.SKFilterQuality.None);
        using SkiaSharp.SKData png = (big ?? bmp).Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        using var ms = new MemoryStream(png.ToArray());
        return new Bitmap(ms);
    }

    private void Pintar()
    {
        if (Previa is not { ForaDoJogo: false } p) return;
        try
        {
            AtlasResultado r = Ps2Modelagem.UvEPintar(_projeto, p.Pasta, (float)(_detalhe.Value ?? 0.35m), Math.Max(64, p.Textura?.Lado ?? 128));
            Mudou = true;
            Carregar();
            _info.Text = $"✔ {r.Ilhas} ilhas numa textura de {r.Lado}x{r.Lado} ({r.Aproveitamento:P0} usada).\n" + _info.Text;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or System.Text.Json.JsonException)
        {
            _info.Text = "✖ " + e.Message;
        }
    }

    /// <summary>A janela do editor de UV para o objeto (null, com o porquê, quando não há malha com UV).</summary>
    public UvEditorWindow? EditorUv()
    {
        if (Previa is not { ForaDoJogo: false, Malha: { } m } p)
        {
            _info.Text = "Editor de UV: o objeto precisa estar no jogo e ter malha.\n" + _info.Text;
            return null;
        }
        if (!m.Triangles.Any(t => t.Uv != null))
        {
            _info.Text = "Editor de UV: este objeto ainda não tem UV. Use 🎨 Abrir em UV e pintar antes.\n" + _info.Text;
            return null;
        }
        string pasta = p.Pasta;
        return new UvEditorWindow(p.Nome, m, _tex, null, nova =>
        {
            try
            {
                Ps2Modelagem.GravarUv(_projeto, pasta, nova);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException)
            {
                return e.Message;
            }
            Mudou = true;
            Carregar();
            return null;
        }, ps2: true);
    }

    /// <summary>
    /// O Modo Edição da malha do objeto (item 2 das ferramentas estilo Blender): o Gravar grava o modelo do objeto e cada
    /// parte separada com P vira um objeto novo do projeto, com uma cópia da textura. null (com o porquê) sem malha.
    /// </summary>
    public Ps2EditarMalhaWindow? EditarMalha()
    {
        if (Previa is not { ForaDoJogo: false, Malha: { } m } p)
        {
            _info.Text = "Editar a malha: o objeto precisa estar no jogo e ter malha.\n" + _info.Text;
            return null;
        }
        string pasta = p.Pasta, nome = p.Nome;
        return new Ps2EditarMalhaWindow(nome, m, _tex, (nova, partes) =>
        {
            try
            {
                Ps2Modelagem.GravarMalha(_projeto, pasta, nova);
                string dir = Path.Combine(Ps1Engine.Core.Producao.IaOrquestrador.PastaIa(_projeto), pasta);
                var obj = Ps1Engine.Core.Producao.IaObjeto.Load(dir);
                string? png = obj.Textura.Length > 0 && File.Exists(Path.Combine(dir, obj.Textura)) ? Path.Combine(dir, obj.Textura) : null;
                foreach (SceneMesh parte in partes)
                    Ps2Modelagem.CriarObjeto(_projeto, nome + " separado", parte, png, "Separado no Modo Edição do Studio", $"Separado de '{nome}' no Studio", obj.AlturaMetros);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException)
            {
                return e.Message;
            }
            Mudou = true;
            Carregar();
            return null;
        });
    }

    /// <summary>Os perfis de modelo 3D do PS2 para o objeto: a redução grava o modelo do objeto. null sem malha.</summary>
    public PerfilModeloWindow? Perfil()
    {
        if (Previa is not { ForaDoJogo: false, Malha: not null } p)
        {
            _info.Text = "Perfil: o objeto precisa estar no jogo e ter malha.\n" + _info.Text;
            return null;
        }
        string pasta = p.Pasta;
        return new PerfilModeloWindow("PS2", p.Nome, () => Previa?.Malha, () => _tex, r =>
        {
            try
            {
                Ps2Modelagem.GravarMalha(_projeto, pasta, r);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException)
            {
                return e.Message;
            }
            Mudou = true;
            Carregar();
            return null;
        });
    }

    /// <summary>A janela da pintura na malha para o objeto (null, com o porquê, sem malha com UV ou sem textura).</summary>
    public PinturaMalhaWindow? Pintura()
    {
        if (Previa is not { ForaDoJogo: false, Malha: { } m, Textura: { } t } p || !m.Triangles.Any(x => x.Uv != null))
        {
            _info.Text = "Pintar na malha: o objeto precisa estar no jogo, ter UV e textura (use 🎨 Abrir em UV e pintar antes).\n" + _info.Text;
            return null;
        }
        int lado = t.Lado;
        var original = t.Argb().Select(c => new Ps1Engine.Core.Assets.Textures.RgbaColor((byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)((uint)c >> 24))).ToArray();
        PixelArt arte = PixelArt.FromImage(lado, lado, original, eightBit: t.Bits == 8);
        PixelArt antes = PixelArt.FromTim(arte.ToTim());
        string pasta = p.Pasta;
        return new PinturaMalhaWindow(p.Nome, m, arte, a =>
        {
            try
            {
                Ps2Modelagem.GravarTextura(_projeto, pasta, lado, lado, PinturaNaMalha.Mesclar(antes, a, original));
            }
            catch (Exception e) when (e is IOException or ArgumentException or System.Text.Json.JsonException)
            {
                return e.Message;
            }
            Mudou = true;
            Carregar();
            return null;
        }, ps2: true);
    }

    private void Voltar()
    {
        if (Previa is not { ForaDoJogo: false } p) return;
        try
        {
            bool v = Ps2Modelagem.VoltarDoUv(_projeto, p.Pasta);
            Mudou |= v;
            Carregar();
            if (!v) _info.Text = "Este objeto ainda não foi pintado em UV.\n" + _info.Text;
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
        {
            _info.Text = "✖ " + e.Message;
        }
    }

    private void TrocarFora()
    {
        if (Previa is not { } p) return;
        try
        {
            _pasta = Path.GetFileName(Ps2Previa.Descartar(_projeto, p.Pasta, !p.ForaDoJogo));
            Mudou = true;
            Carregar();
        }
        catch (IOException e)
        {
            _info.Text = "✖ " + e.Message;
        }
    }
}
