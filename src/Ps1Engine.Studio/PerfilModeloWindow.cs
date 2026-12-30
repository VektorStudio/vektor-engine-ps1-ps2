using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;

namespace Ps1Engine.Studio;

/// <summary>
/// Os perfis de modelo 3D e o esqueleto nomeado (itens 11 e 12 do pedido 2, 04/11/2026), a mesma janela no PS1 (botão
/// 📏 Perfil do painel de Textura) e no PS2 (a prévia do objeto): escolher o tipo (herói, NPC, inimigo, objeto,
/// acessório, cenário) mostra o orçamento medido daquele console e de onde ele saiu; o modelo é conferido contra ele e
/// <b>Reduzir para o perfil</b> leva a malha aos triângulos do perfil. Embaixo, a tabela das 11 peças do PS1 com os nomes
/// do Blender e do Mixamo.
/// </summary>
public sealed class PerfilModeloWindow : Window
{
    private static readonly IBrush Texto = Tema.Pincel("#CDD6F4");
    private readonly string _console;
    private readonly Func<SceneMesh?> _malha;
    private readonly Func<TextureEntry?> _textura;
    private readonly Func<SceneMesh, string?> _trocar;
    private readonly ComboBox _tipo = new() { FontSize = 11, Width = 260 };
    private readonly TextBlock _perfil = new() { FontSize = 11, Foreground = Texto, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _conferencia = new() { FontSize = 11, TextWrapping = TextWrapping.Wrap };
    private readonly List<PerfilModelo> _perfis;

    /// <param name="console">"PS1" ou "PS2".</param>
    /// <param name="nome">O nome do modelo.</param>
    /// <param name="malha">A malha atual do modelo.</param>
    /// <param name="textura">A textura atual (ou null).</param>
    /// <param name="trocar">Grava a malha reduzida; devolve null (deu certo) ou o erro.</param>
    public PerfilModeloWindow(string console, string nome, Func<SceneMesh?> malha, Func<TextureEntry?> textura, Func<SceneMesh, string?> trocar)
    {
        _console = console;
        _malha = malha;
        _textura = textura;
        _trocar = trocar;
        _perfis = [.. PerfisModelo3D.Todos.Where(p => p.Console == console)];
        Title = $"Perfil do modelo ({console}): {nome}";
        Width = 760;
        Height = 640;
        Background = Tema.Pincel("#1E1E2E");
        _tipo.ItemsSource = _perfis.Select(p => p.Rotulo).ToList();
        _tipo.SelectedIndex = 0;
        _tipo.SelectionChanged += (_, _) => Atualizar();

        var p = new StackPanel { Spacing = 6, Margin = new Thickness(10) };
        p.Children.Add(new TextBlock { Text = nome, FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Tema.Pincel("#F9E2AF") });
        var linha = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        linha.Children.Add(new TextBlock { Text = "Tipo no jogo", FontSize = 11, Foreground = Texto, VerticalAlignment = VerticalAlignment.Center });
        linha.Children.Add(_tipo);
        p.Children.Add(linha);
        p.Children.Add(_perfil);
        p.Children.Add(_conferencia);
        var reduzir = new Button { Name = "BtnPerfilReduzir", Content = "✂ Reduzir para o perfil", FontSize = 11, Padding = new Thickness(8, 4), Background = Tema.Pincel("#313244"), Foreground = Texto };
        ToolTip.SetTip(reduzir, "Leva a malha aos triângulos do perfil pelo QEM (o mesmo do LOD do Studio). Só quando o perfil tem o número medido.");
        reduzir.Click += (_, _) => Reduzir();
        p.Children.Add(reduzir);
        p.Children.Add(new TextBlock { Text = "Esqueleto nomeado: as 11 peças do PS1", FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Tema.Pincel("#89B4FA"), Margin = new Thickness(0, 10, 0, 0) });
        p.Children.Add(new TextBlock
        {
            Text = "O import e o retarget leem os ossos de qualquer esqueleto (Mixamo, Blender, BVH, o do PS2) pelo papel e pelo lado; mão, pé, ombro e pescoço vão junto da peça que os carrega.",
            FontSize = 11, Foreground = Tema.Pincel("#A6ADC8"), TextWrapping = TextWrapping.Wrap,
        });
        p.Children.Add(new TextBlock
        {
            Text = string.Join("\n", EsqueletoNomeado.Pecas.Select(x => $"{x.Peca,-11} ← {x.Pai ?? "(raiz)",-9}  Blender: {x.Blender,-12}  Mixamo: {x.Mixamo}")),
            FontFamily = Tema.FonteMono, FontSize = 11, Foreground = Texto,
        });
        Content = new ScrollViewer { Content = p };
        Atualizar();
    }

    public string PerfilTexto => _perfil.Text ?? string.Empty;

    public string Conferencia => _conferencia.Text ?? string.Empty;

    public TipoModelo Tipo
    {
        get => _perfis[Math.Max(0, _tipo.SelectedIndex)].Tipo;
        set => _tipo.SelectedIndex = _perfis.FindIndex(p => p.Tipo == value);
    }

    /// <summary>Reduz a malha para o perfil escolhido; devolve se trocou.</summary>
    public bool Reduzir()
    {
        PerfilModelo pf = _perfis[Math.Max(0, _tipo.SelectedIndex)];
        if (_malha() is not { } m || PerfisModelo3D.Reduzir(pf, m) is not { } r)
        {
            _conferencia.Text = pf.MaxTriangulos == null ? "Este perfil não tem o número de triângulos medido: nada a reduzir." : "A malha já cabe no perfil.";
            return false;
        }
        if (_trocar(r) is { } erro)
        {
            _conferencia.Text = "✖ " + erro;
            return false;
        }
        Atualizar();
        return true;
    }

    private void Atualizar()
    {
        PerfilModelo pf = _perfis[Math.Max(0, _tipo.SelectedIndex)];
        string N(int? v, string un) => v is { } x ? $"{x} {un}" : "não medido";
        _perfil.Text = $"Triângulos: {N(pf.MaxTriangulos, "no máximo")}\nTextura: {N(pf.TexturaLado, "px")}, {N(pf.Bits, "bits")}\nEsqueleto: {pf.Esqueleto}\nDe onde: {pf.Fonte}";
        SceneMesh? m = _malha();
        if (m == null)
        {
            _conferencia.Text = "Sem malha.";
            return;
        }
        List<string> fora = PerfisModelo3D.Conferir(pf, m, _textura());
        _conferencia.Text = fora.Count == 0 ? $"✔ Dentro do perfil ({m.Triangles.Count} triângulos)." : "✖ " + string.Join("\n✖ ", fora);
        _conferencia.Foreground = Tema.Pincel(fora.Count == 0 ? "#A6E3A1" : "#F38BA8");
    }
}
