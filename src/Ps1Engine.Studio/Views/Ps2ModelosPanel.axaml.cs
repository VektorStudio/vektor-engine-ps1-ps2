using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// A aba 🧱 Modelos 3D do PS2 (aval de 2026-10-16): a lista dos objetos, o modelo escolhido aberto na vista 3D (como o
/// PS2 mostra: a textura do GS, Y para cima) e as ações. Importar pergunta o destino de um modelo com esqueleto (o
/// jogador, um ator ou um objeto parado) em vez de trocar o jogador sozinho.
/// </summary>
public partial class Ps2ModelosPanel : UserControl
{
    private const string NomeTextura = "ps2modelo";
    private TextureEntry? _tex;

    /// <summary>A tela em 4 vistas do modelo (Topo, Frente, Direita e a livre).</summary>
    public QuatroVistas Quatro { get; }

    private void OnQuatroVistasClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Quatro.Alternar();

    public Ps2ModelosPanel()
    {
        InitializeComponent();
        ModeloVista.Ps1Preview = false;
        ModeloVista.Dithering = false;
        ModeloVista.EixosPs2 = true;
        ModeloVista.TextureLookup = n => n == NomeTextura ? _tex : null;
        Quatro = new QuatroVistas(ModeloVista); // Ctrl+Alt+Q ou o botão ▦ 4 vistas
        // (21/10, o defeito achado: escolher um ator na lista não mostrava nada) o ator escolhido abre na vista 3D
        AtoresList.SelectionChanged += (_, _) =>
        {
            if (AtoresList.SelectedIndex >= 0) AbrirAtor(AtoresList.SelectedIndex);
        };
        AtualizarObbCodigo();
    }

    /// <summary>
    /// Abre o ator <paramref name="i"/> da lista (o .glb, .gltf ou .fbx do atores.json) na vista 3D: a malha com a textura
    /// que vem no arquivo (reduzida a 256 px, como a do GS) e os números embaixo. Os atores prontos do Studio (sem arquivo)
    /// e os arquivos que não abrem dizem o porquê.
    /// </summary>
    public void AbrirAtor(int i)
    {
        if (Vm == null) return;
        List<AtorDef> atores;
        try
        {
            atores = Ps2Atores.Ler(Vm.Pasta);
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
        {
            ModeloInfoText.Text = "✖ O atores.json não abre: " + e.Message;
            return;
        }
        if (i < 0 || i >= atores.Count) return;
        AbrirArquivo(atores[i].Nome, atores[i].Fonte);
    }

    /// <summary>Abre um personagem (o .glb, .gltf ou .fbx relativo à pasta do projeto) na vista 3D, com a textura do arquivo.</summary>
    public void AbrirArquivo(string nome, string fonte)
    {
        if (Vm == null) return;
        AtorDef a = new() { Nome = nome, Fonte = fonte };
        Aberto = null;
        Previa = null;
        string arq = Path.Combine(Vm.Pasta, a.Fonte);
        if (!File.Exists(arq))
        {
            ModeloVista.Scene = new SceneDocument();
            ModeloInfoText.Text = File.Exists(arq) || a.Fonte.Contains('.', StringComparison.Ordinal)
                ? $"✖ {a.Nome}: o arquivo {a.Fonte} não existe na pasta do projeto."
                : $"{a.Nome}: o personagem pronto \"{a.Fonte}\" do Studio (montado na compilação; não tem arquivo para mostrar).";
            return;
        }
        LoadedModel m;
        try
        {
            m = ModelLoader.Load(arq);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException or FormatException or System.Text.Json.JsonException)
        {
            ModeloVista.Scene = new SceneDocument();
            ModeloInfoText.Text = $"✖ {a.Nome}: {a.Fonte} não abre ({e.Message}).";
            return;
        }
        _tex = null;
        var doc = new SceneDocument();
        foreach (SceneMesh malha in m.Meshes)
        {
            SceneObject o = doc.Add(malha, a.Nome);
            if (malha.SourceImage is { } img && TexturaDaImagem(img) is { } t)
            {
                _tex = t;
                o.Texture = new ObjectTexture(NomeTextura);
            }
        }
        doc.DeselectAll();
        ModeloVista.Scene = doc;
        if (doc.Objects.Count > 0) ModeloVista.FrameAll();
        int tris = m.Meshes.Sum(x => x.Triangles.Count), verts = m.Meshes.Sum(x => x.Positions.Count);
        AtualizarEstimativaCompacta(verts, m.Meshes);
        ModeloInfoText.Text = $"👾 {a.Nome} ({a.Fonte}): {tris} triângulos, {verts} vértices{(_tex != null ? $", textura {_tex.Width}x{_tex.Height}" : ", sem textura")}." +
                              (m.Warnings.Count > 0 ? "\n⚠ " + string.Join("\n⚠ ", m.Warnings) : "");
    }

    private void OnVerJogadorClick(object? sender, RoutedEventArgs e) => AbrirArquivo("jogador", Path.Combine("assets", "personagem", "personagem.glb"));

    /// <summary>A imagem que veio no arquivo como textura da vista (no máximo 256 px no maior lado), ou null se não abre.</summary>
    private static TextureEntry? TexturaDaImagem(ImportedImage img)
    {
        using SkiaSharp.SKBitmap? bmp = SkiaSharp.SKBitmap.Decode(img.Data);
        if (bmp == null) return null;
        float k = Math.Min(1f, 256f / Math.Max(bmp.Width, bmp.Height));
        int w = Math.Max(1, (int)(bmp.Width * k)), h = Math.Max(1, (int)(bmp.Height * k));
        using SkiaSharp.SKBitmap? r = k < 1f ? bmp.Resize(new SkiaSharp.SKImageInfo(w, h), SkiaSharp.SKFilterQuality.Medium) : null;
        SkiaSharp.SKBitmap fonte = r ?? bmp;
        var argb = new int[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                SkiaSharp.SKColor c = fonte.GetPixel(x, y);
                argb[y * w + x] = c.Alpha << 24 | c.Red << 16 | c.Green << 8 | c.Blue;
            }
        return new TextureEntry(NomeTextura, "", w, h, 16, argb);
    }

    public Ps2ProjetoViewModel? Vm => DataContext as Ps2ProjetoViewModel;

    /// <summary>Pedido de abrir o objeto na sub-aba 📐 Criar e otimizar (a janela troca de aba).</summary>
    public event Action<string>? OtimizarPedido;

    /// <summary>
    /// Como perguntar o destino de um modelo com esqueleto (os testes trocam: sem janela). null = cancelou.
    /// </summary>
    public Func<string, Task<DestinoModelo?>>? PerguntarDestino { get; set; }

    /// <summary>O objeto aberto (a pasta em assets/ia ou em assets/ia_fora), ou null.</summary>
    public string? Aberto { get; private set; }

    public PreviaPs2? Previa { get; private set; }

    private string? Escolhido => ObjetosList.SelectedItem is string item
        ? item.StartsWith(Ps2ProjetoViewModel.PrefixoFora, StringComparison.Ordinal) ? item[Ps2ProjetoViewModel.PrefixoFora.Length..] : item
        : null;

    private void OnObjetoEscolhido(object? sender, SelectionChangedEventArgs e)
    {
        if (Escolhido is { } p) Abrir(p);
    }

    /// <summary>Abre o objeto na vista 3D, com a textura como o jogo leva e os números embaixo.</summary>
    public void Abrir(string pasta)
    {
        if (Vm == null) return;
        Aberto = pasta;
        try
        {
            Previa = Ps2Previa.De(Vm.Pasta, pasta);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or FormatException)
        {
            Previa = null;
            ModeloVista.Scene = new SceneDocument();
            ModeloInfoText.Text = $"✖ {pasta}: {e.Message}";
            return;
        }
        PreviaPs2 p = Previa;
        _tex = p.Textura is { } t ? new TextureEntry(NomeTextura, "", t.Lado, t.Lado, t.Bits, t.Argb()) : null;
        var doc = new SceneDocument();
        if (p.Malha is { } m)
        {
            SceneObject o = doc.Add(m, p.Nome);
            if (_tex != null) o.Texture = new ObjectTexture(NomeTextura);
            doc.DeselectAll();
            AtualizarEstimativaCompacta(m.Positions.Count, [m]);
        }
        else
        {
            AtualizarEstimativaCompacta(0, []);
        }
        ModeloVista.Scene = doc;
        if (doc.Objects.Count > 0) ModeloVista.FrameAll();
        ModeloInfoText.Text = $"{p.Nome}: " + p.Resumo() + (p.Problemas.Count > 0 ? "\n⚠ " + string.Join("\n⚠ ", p.Problemas) : "") +
                              (p.ForaDoJogo ? "\n⛔ Fora do jogo: o build não leva este objeto." : "");
    }

    /// <summary>Escolhe o objeto na lista (e abre).</summary>
    public void Escolher(string pasta)
    {
        if (Vm == null) return;
        string? item = Vm.Objetos.FirstOrDefault(x => x == pasta || x == Ps2ProjetoViewModel.PrefixoFora + pasta);
        if (item != null) ObjetosList.SelectedItem = item;
        else Abrir(pasta);
    }

    private async void OnImportarClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || TopLevel.GetTopLevel(this) is not { } top) return;
        var arquivos = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Importar um modelo 3D para o jogo de PS2",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("Modelos 3D") { Patterns = ["*.obj", "*.fbx", "*.gltf", "*.glb", "*.ply", "*.dff"] },
                new FilePickerFileType("Tudo o que o PS2 importa (música, vídeo)") { Patterns = ["*.obj", "*.fbx", "*.gltf", "*.glb", "*.ply", "*.dff", "*.mid", "*.midi", "*.sf2", "*.ogg", "*.mp4", "*.mkv", "*.mov", "*.avi", "*.webm", "*.mpg", "*.mpeg", "*.m4v", "*.ogv", "*.m2v"] },
            ],
        });
        foreach (IStorageFile f in arquivos)
            if (f.TryGetLocalPath() is { } p) await ImportarAsync(p);
    }

    /// <summary>MJ7: escolhe um modelo e abre a prévia dele no PCSX2 (um projeto à parte; o jogo não muda).</summary>
    private async void OnPreviaPcsx2Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || TopLevel.GetTopLevel(this) is not { } top) return;
        var arquivos = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Ver um modelo 3D no PCSX2",
            FileTypeFilter = [new FilePickerFileType("Modelos 3D") { Patterns = ["*.obj", "*.fbx", "*.gltf", "*.glb", "*.ply", "*.dff"] }],
        });
        if (arquivos.Count > 0 && arquivos[0].TryGetLocalPath() is { } p) await Vm.PreviaNoPcsx2(p);
    }

    /// <summary>S3 (11/11/2026): um modelo da biblioteca da engine (o prefab de biblioteca/pacotes) como objeto do jogo.</summary>
    private async void OnBibliotecaClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || TopLevel.GetTopLevel(this) is not { } top) return;
        string? raiz = BibliotecaModelos.Raiz(Vm.Pasta);
        if (raiz == null)
        {
            Vm.Status = "✖ A biblioteca (biblioteca/pacotes) não existe: ps1cli biblioteca importar ...";
            return;
        }
        var arquivos = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Modelo da biblioteca para o jogo de PS2",
            AllowMultiple = true,
            SuggestedStartLocation = await top.StorageProvider.TryGetFolderFromPathAsync(raiz),
            FileTypeFilter = [new FilePickerFileType("Modelo da biblioteca (*.prefab.json)") { Patterns = ["*" + Prefabs.Extension] }],
        });
        foreach (IStorageFile f in arquivos)
            if (f.TryGetLocalPath() is { } p) Vm.ImportarDaBiblioteca(p);
    }

    /// <summary>Importa um arquivo; um modelo com esqueleto passa pela pergunta. O objeto novo fica aberto.</summary>
    public async Task<string> ImportarAsync(string arquivo)
    {
        if (Vm == null) return "";
        HashSet<string> antes = [.. Vm.Objetos];
        string msg = Vm.Importar(arquivo);
        if (msg.StartsWith('❓'))
        {
            DestinoModelo? d = await (PerguntarDestino ?? Perguntar)(arquivo);
            if (d == null)
            {
                Vm.Status = $"Importação de {Path.GetFileName(arquivo)} cancelada.";
                return Vm.Status;
            }
            msg = Vm.Importar(arquivo, d.Value);
        }
        if (Vm.Objetos.FirstOrDefault(o => !antes.Contains(o)) is { } novo) Escolher(novo);
        return msg;
    }

    /// <summary>A pergunta de verdade: uma janela com os três destinos.</summary>
    private async Task<DestinoModelo?> Perguntar(string arquivo)
    {
        if (TopLevel.GetTopLevel(this) is not Window dono) return null;
        DestinoModelo? r = null;
        var w = new Window
        {
            Title = "Este modelo tem esqueleto", Width = 520, SizeToContent = SizeToContent.Height, CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Tema.Pincel(Tema.Fundo2), // DS7: pelo tema
        };
        Button B(string texto, DestinoModelo? d)
        {
            var b = new Button { Content = texto, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 3), Padding = new Thickness(10, 8) };
            b.Click += (_, _) =>
            {
                r = d;
                w.Close();
            };
            return b;
        }
        bool glb = Ps2Importar.ExtensoesAnimadas.Contains(Path.GetExtension(arquivo).ToLowerInvariant());
        var painel = new StackPanel { Margin = new Thickness(14) };
        painel.Children.Add(new TextBlock
        {
            Text = $"{Path.GetFileName(arquivo)} tem esqueleto. O que ele é no jogo?", Foreground = Tema.Pincel(Tema.Texto), FontWeight = FontWeight.Bold,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
        });
        if (glb)
        {
            painel.Children.Add(B("🧍 O jogador (troca o personagem atual)", DestinoModelo.Jogador));
            painel.Children.Add(B("👾 Um ator: inimigo ou NPC animado", DestinoModelo.Ator));
        }
        else
        {
            painel.Children.Add(new TextBlock
            {
                Text = "Para andar e animar, o PS2 lê o esqueleto de um .glb, .gltf, .fbx ou de um .dff com skin. Este arquivo pode entrar como objeto parado.",
                Foreground = Tema.Pincel(Tema.Texto3), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6),
            });
        }
        painel.Children.Add(B("📦 Um objeto parado (sem animação)", DestinoModelo.Objeto));
        painel.Children.Add(B("Cancelar", null));
        w.Content = painel;
        await w.ShowDialog(dono);
        return r;
    }

    private void OnPreviaDuplo(object? sender, TappedEventArgs e) => OnPreviaClick(sender, e);

    /// <summary>A janela da prévia (a textura do GS, o UV, aprovar ou tirar); na volta, a lista e a vista são refeitas.</summary>
    private async void OnPreviaClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || Escolhido is not { } pasta || TopLevel.GetTopLevel(this) is not Window dono) return;
        var w = new Ps2PreviaWindow(Vm.Pasta, pasta);
        await w.ShowDialog(dono);
        if (!w.Mudou) return;
        Vm.AtualizarConteudo();
        Escolher(w.Previa?.Pasta ?? pasta);
    }

    private void OnForaClick(object? sender, RoutedEventArgs e) => TrocarFora();

    /// <summary>Tira o objeto aberto do jogo (assets/ia_fora) ou traz de volta.</summary>
    public void TrocarFora()
    {
        if (Vm == null || Previa is not { } p) return;
        try
        {
            string nova = Path.GetFileName(Ps2Previa.Descartar(Vm.Pasta, p.Pasta, !p.ForaDoJogo));
            Vm.AtualizarConteudo();
            Escolher(nova);
            Vm.Status = p.ForaDoJogo ? $"♻ {p.Nome} voltou para o jogo." : $"⛔ {p.Nome} saiu do jogo (fica em assets/{Ps2Previa.PastaFora}).";
        }
        catch (IOException ex)
        {
            Vm.Status = "✖ " + ex.Message;
        }
    }

    private void OnOtimizarClick(object? sender, RoutedEventArgs e)
    {
        if (Escolhido is { } p) OtimizarPedido?.Invoke(p);
        else if (Vm != null) Vm.Status = "Escolha um objeto na lista primeiro.";
    }

    private void OnAbrirPastaObjetoClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        string dir = Previa is { ForaDoJogo: true } p ? Path.Combine(Ps2Previa.Fora(Vm.Pasta), p.Pasta)
            : Escolhido is { } e2 ? Path.Combine(Ps1Engine.Core.Producao.IaOrquestrador.PastaIa(Vm.Pasta), e2) : Ps1Engine.Core.Producao.IaOrquestrador.PastaIa(Vm.Pasta);
        try
        {
            Ps1Engine.Core.Common.SistemaOperacional.AbrirOuLancar(dir);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Vm.Status = "✖ " + ex.Message;
        }
    }

    private const string SnippetVertCompactoC99 =
        """
        #include "vert_compacto.h"

        /* 64 B -> 20 B por vertice (-68.75% RAM/DMA). escala_pos = 1024.0f */
        VertCompacto20 vc;
        float pos[3] = { 0.0f, 0.5f, 0.0f };
        float nrm[3] = { 0.0f, 1.0f, 0.0f };
        uint8_t cor[4] = { 128, 128, 128, 128 };
        float uv[2] = { 0.5f, 0.5f };
        VertCompacto_Empacotar(pos, nrm, cor, uv, 1024.0f, &vc);
        """;

    private void AtualizarEstimativaCompacta(int verts, IEnumerable<SceneMesh> malhas)
    {
        double padraoKiB = (verts * 64.0) / 1024.0;
        double compactKiB = (verts * 20.0) / 1024.0;
        double econKiB = padraoKiB - compactKiB;
        VertCompactoInfoText.Text = verts > 0
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{verts:N0} vértices → Padrão (64 B): {padraoKiB:F1} KiB | VertCompacto20 (20 B): {compactKiB:F1} KiB | Economia: {econKiB:F1} KiB (−68.8%).")
            : "Sem vértices carregados (64 B → 20 B = −68.8% RAM/DMA).";

        bool temPt = false;
        System.Numerics.Vector3 min = default, max = default;
        foreach (SceneMesh malha in malhas)
        {
            foreach (System.Numerics.Vector3 pt in malha.Positions)
            {
                if (!temPt) { min = max = pt; temPt = true; }
                else
                {
                    min = System.Numerics.Vector3.Min(min, pt);
                    max = System.Numerics.Vector3.Max(max, pt);
                }
            }
        }
        if (temPt)
        {
            var c = (min + max) * 0.5f;
            var h = System.Numerics.Vector3.Max((max - min) * 0.5f, new System.Numerics.Vector3(0.05f));
            ObbCentroBox.Text = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{c.X:F3}, {c.Y:F3}, {c.Z:F3}");
            ObbMeiasBox.Text = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{h.X:F3}, {h.Y:F3}, {h.Z:F3}");
        }
        AtualizarObbCodigo();
    }

    private static (float X, float Y, float Z) LerVec3(string? texto, float px, float py, float pz)
    {
        if (string.IsNullOrWhiteSpace(texto)) return (px, py, pz);
        string[] partes = texto.Split(',', StringSplitOptions.TrimEntries);
        float Ler(int i, float d) => i < partes.Length && float.TryParse(partes[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : d;
        return (Ler(0, px), Ler(1, py), Ler(2, pz));
    }

    private void OnObbCamposChanged(object? sender, RoutedEventArgs e) => AtualizarObbCodigo();
    private void OnObbModoChanged(object? sender, SelectionChangedEventArgs e) => AtualizarObbCodigo();

    private void AtualizarObbCodigo()
    {
        if (ObbCodigoBox == null) return;
        var (cx, cy, cz) = LerVec3(ObbCentroBox.Text, 0f, 0.5f, 0f);
        var (hx, hy, hz) = LerVec3(ObbMeiasBox.Text, 0.5f, 0.5f, 0.5f);
        hx = MathF.Max(0.01f, hx); hy = MathF.Max(0.01f, hy); hz = MathF.Max(0.01f, hz);
        float yawDeg = float.TryParse((ObbYawBox.Text ?? "0").Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float yd) ? yd : 0f;
        float yawRad = yawDeg * (MathF.PI / 180f);
        bool lua = ObbModoCombo.SelectedIndex == 1;
        ObbCodigoBox.Text = lua
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"local hit, mx, my, mz = ps2.obb_colisao(\n    {cx:F3}, {cy:F3}, {cz:F3}, {hx:F3}, {hy:F3}, {hz:F3}, {yawRad:F4},\n    bx, by, bz, bhx, bhy, bhz, byaw\n)")
            : string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"#include \"obb_ps2.h\"\nObb3D obb;\nObb_DeYaw(&obb, {cx:F3}f, {cy:F3}f, {cz:F3}f, {hx:F3}f, {hy:F3}f, {hz:F3}f, {yawRad:F4}f);");
    }

    private async void OnCopiarVertCompactoClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } cb)
        {
            await cb.SetTextAsync(SnippetVertCompactoC99);
            if (Vm != null) Vm.Status = "📋 Snippet C99 VertCompacto20 copiado (vert_compacto.h).";
        }
    }

    private async void OnCopiarObbClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } cb)
        {
            await cb.SetTextAsync(ObbCodigoBox.Text ?? string.Empty);
            if (Vm != null) Vm.Status = "📋 Código do colisor OBB copiado.";
        }
    }
}
