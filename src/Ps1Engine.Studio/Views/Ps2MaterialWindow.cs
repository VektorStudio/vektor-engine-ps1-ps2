using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using SkiaSharp;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// O "Material do console" do PS2 (item 7 das ferramentas estilo Blender, 04/11/2026), aberto pelo botão 🎨 Material
/// da aba 🏠 Cena com o objeto escolhido na lista: a textura do objeto como o build a converte para o GS (o lado, 8 ou 4
/// bits, as cores da paleta e os bytes de VRAM, pela mesma <see cref="Ps2Projeto.TexturaDoObjeto"/>), a prévia do
/// modelo com ela e a troca da imagem (Trocar a textura...). O runtime em C não muda.
/// </summary>
public sealed class Ps2MaterialWindow : Window
{
    private const string NomeTextura = "material";
    private static readonly IBrush Texto = Tema.Pincel("#CDD6F4");
    private readonly string _pastaObjeto;
    private readonly IaObjeto _obj;
    private readonly SceneMesh? _malha;
    private readonly Action _aoMudar;
    private readonly TextBlock _resumo = new() { FontSize = 11, Foreground = Texto, TextWrapping = TextWrapping.Wrap };
    private TextureEntry? _textura;

    private Ps2MaterialWindow(string pastaObjeto, IaObjeto obj, SceneMesh? malha, Action aoMudar)
    {
        _pastaObjeto = pastaObjeto;
        _obj = obj;
        _malha = malha;
        _aoMudar = aoMudar;
        Title = $"Material do console (PS2): {obj.Nome}";
        Width = 1000;
        Height = 600;
        Background = Tema.Pincel("#1E1E2E");
        Vista = new Viewport3DControl { Ps1Preview = false, Dithering = false, EixosPs2 = true };
        Vista.TextureLookup = n => n == NomeTextura ? _textura : null;

        var form = new StackPanel { Spacing = 6, Margin = new Thickness(8), Width = 340 };
        form.Children.Add(new TextBlock { Text = obj.Nome, FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Tema.Pincel("#F9E2AF") });
        var trocar = new Button { Name = "BtnMaterialTrocar", Content = "🖼 Trocar a textura...", FontSize = 11, Padding = new Thickness(8, 4), Background = Tema.Pincel("#313244"), Foreground = Texto };
        ToolTip.SetTip(trocar, "Um PNG vira a textura.png do objeto. O build a converte para o GS: quadrada, lado potência de 2 de 8 a 256, até 256 cores (ou 16 em 4 bits).");
        trocar.Click += async (_, _) => await EscolherImagem();
        form.Children.Add(trocar);
        // item 9 do pedido 2: as texturas padrão do Studio (o PNG do pacote tools/texture_packs/padrao)
        var padrao = new ComboBox { Name = "Ps2MaterialPadrao", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = "Textura padrão do Studio..." };
        padrao.ItemsSource = TexturasPadrao.Todas.Select(t => $"{t.Rotulo} ({t.Lado} px)").ToList();
        ToolTip.SetTip(padrao, "As texturas padrão do Studio (pele, tecido, jeans, couro, madeira, metal, pedra...), feitas por código próprio e que emendam nas bordas");
        padrao.SelectionChanged += (_, _) =>
        {
            if (padrao.SelectedIndex >= 0 && UsarPadrao(TexturasPadrao.Todas[padrao.SelectedIndex].Nome) is { } erro) _resumo.Text = erro;
        };
        form.Children.Add(padrao);
        form.Children.Add(new TextBlock { Text = "O que o console vai fazer", FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Tema.Pincel("#89B4FA"), Margin = new Thickness(0, 8, 0, 0) });
        form.Children.Add(_resumo);

        var grade = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        grade.Children.Add(new ScrollViewer { Content = form });
        var direita = new Border { Background = Tema.Pincel("#11111B"), Child = Vista, Margin = new Thickness(6) };
        Grid.SetColumn(direita, 1);
        grade.Children.Add(direita);
        Content = grade;
        Ler();
        Vista.FrameAll();
    }

    /// <summary>A janela do objeto <paramref name="modelo"/> do projeto (a pasta dele em assets/ia), ou null se ele não existe.</summary>
    public static Ps2MaterialWindow? Abrir(string projeto, string modelo, SceneMesh? malha, Action aoMudar)
    {
        string ia = IaOrquestrador.PastaIa(projeto);
        if (!Directory.Exists(ia)) return null;
        foreach (string dir in Directory.GetDirectories(ia).Order(StringComparer.Ordinal))
        {
            if (!File.Exists(Path.Combine(dir, IaObjeto.FileName))) continue;
            IaObjeto o = IaObjeto.Load(dir);
            if (o.Nome == modelo) return new Ps2MaterialWindow(dir, o, malha, aoMudar);
        }
        return null;
    }

    public Viewport3DControl Vista { get; }

    public string Resumo => _resumo.Text ?? string.Empty;

    /// <summary>A textura convertida para o GS (null sem textura).</summary>
    public Ps2Projeto.Ps2Textura? Convertida { get; private set; }

    /// <summary>Troca a textura do objeto por <paramref name="png"/> (gravada como textura.png); devolve o erro ou null.</summary>
    public string? TrocarTextura(string png)
    {
        using SKBitmap? b = SKBitmap.Decode(png);
        if (b == null) return "✖ A imagem não abre.";
        using SKData d = b.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(_pastaObjeto, "textura.png"), d.ToArray());
        _obj.Textura = "textura.png";
        _obj.Save(_pastaObjeto);
        Ler();
        _aoMudar();
        return null;
    }

    /// <summary>Usa uma textura padrão do Studio (o nome, como "pd05") como a textura do objeto; devolve o erro ou null.</summary>
    public string? UsarPadrao(string nome)
    {
        string? raiz = null;
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d != null && raiz == null; d = d.Parent)
            if (Directory.Exists(TexturePacks.Root(d.FullName))) raiz = d.FullName;
        if (raiz == null || TexturasPadrao.Png(raiz, nome) is not { } png) return "✖ O pacote de texturas padrão não está aqui (ps1cli texturas gerar-padrao).";
        return TrocarTextura(png);
    }

    private async Task EscolherImagem()
    {
        IReadOnlyList<IStorageFile> f = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "A nova textura do objeto",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Imagem") { Patterns = ["*.png", "*.bmp", "*.jpg"] }],
        });
        if (f.Count == 0 || f[0].TryGetLocalPath() is not { } p) return;
        if (TrocarTextura(p) is { } erro) _resumo.Text = erro;
    }

    private void Ler()
    {
        var problemas = new List<string>();
        Convertida = Ps2Projeto.TexturaDoObjeto(_pastaObjeto, _obj, problemas);
        string arq = Path.Combine(_pastaObjeto, _obj.Textura);
        _textura = _obj.Textura.Length > 0 && File.Exists(arq) ? FolhagemWindow.LerImagem(arq) : null;
        int transparentes = _textura?.Argb.Count(c => (c >>> 24) < 64) ?? 0;
        int faces = _malha?.Triangles.Count ?? _obj.Faces;
        List<string> linhas = MaterialConsole.ResumoPs2(Convertida, transparentes, faces);
        linhas.AddRange(problemas);
        if (_obj.Pontilhado) linhas.Add("A textura foi feita com pontilhado (mais tons com poucas cores).");
        _resumo.Text = string.Join("\n", linhas.Select(l => "• " + l));

        var doc = new SceneDocument();
        if (_malha != null)
        {
            SceneObject so = doc.Add(_malha, _obj.Nome);
            if (_textura != null) so.Texture = new ObjectTexture(NomeTextura);
            doc.DeselectAll();
        }
        Vista.Scene = doc;
        Vista.InvalidateVisual();
    }
}
