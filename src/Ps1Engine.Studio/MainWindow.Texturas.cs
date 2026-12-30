using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;

namespace Ps1Engine.Studio;

/// <summary>
/// MainWindow — texturas no Viewport: a biblioteca do projeto (<c>assets/textures/tex_*.tim</c>, com as de exemplo
/// geradas na primeira vez), a textura dos objetos selecionados com a repetição em metros (com desfazer), a miniatura e
/// a importação de imagens (PNG/BMP/JPG → TIM de 16 ou 256 cores).
/// </summary>
public partial class MainWindow
{
    private List<TextureEntry> _textureLibrary = [];
    private bool _syncingTextureUi;

    private const string NoTexture = "(nenhuma — cor por face)";

    private TexturePlan? _texturePlan;

    /// <summary>Plano da VRAM das texturas (lugar de cada uma), guardado até a biblioteca mudar (a regra de peso usa a cada mudança da cena).</summary>
    internal TexturePlan CurrentTexturePlan() => _texturePlan ??= TexturePlan.Build(ProjectContext.ProjectDir);

    internal IReadOnlyList<TextureEntry> TextureLibraryItems => _textureLibrary;

    /// <summary>Lê a biblioteca do projeto (cria as de exemplo se estiver vazia) e liga o viewport a ela.</summary>
    internal void InitTextureLibrary()
    {
        try
        {
            int created = TextureLibrary.EnsureDefaults(ProjectContext.ProjectDir);
            if (created > 0) AppendLog($"🧱 {created} texturas de exemplo criadas em assets/textures (tex_*.tim).");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppendLog("✖ Não deu para criar as texturas de exemplo: " + ex.Message);
        }
        _textureLibrary = TextureLibrary.Scan(ProjectContext.ProjectDir);
        _textureLabels = TexturePacks.Labels(ProjectContext.ProjectDir);
        _texturePlan = null;
        if (Viewport3D != null)
        {
            Viewport3D.TextureLookup = name => _textureLibrary.FirstOrDefault(t => t.Name == name);
            Viewport3D.InvalidateVisual();
        }
        RefreshTexturePanel();
    }

    private Dictionary<string, string> _textureLabels = [];

    private string Label(TextureEntry t)
    {
        string friendly = TextureLibrary.Defaults.FirstOrDefault(d => d.Name == t.Name).Label ?? _textureLabels.GetValueOrDefault(t.Name) ?? t.Name;
        return t.Width == 0 ? $"{friendly} ({t.Name}) — TIM inválida" : $"{friendly} ({t.Name}) {t.Width}×{t.Height}, {t.Bpp} bits";
    }

    /// <summary>Mostra a textura do objeto ativo no painel.</summary>
    private void RefreshTexturePanel()
    {
        if (VpTexCombo == null) return;
        _syncingTextureUi = true;
        try
        {
            var items = new List<string> { NoTexture };
            items.AddRange(_textureLibrary.Select(Label));
            VpTexCombo.ItemsSource = items;
            SceneObject? a = Scene.Active;
            SceneObject? charRoot = a != null ? CharacterRig.RootOf(Scene, a) : null;
            bool editFaces = Scene.Edit is { Mode: MeshSelectMode.Face, Faces.Count: > 0 } && Scene.EditObject is { } eo && CharacterRig.RootOf(Scene, eo) == null;
            bool can = a != null && a.Kind != ObjectKind.Camera;
            if (VpTexPanel != null) VpTexPanel.IsEnabled = can;
            if (VpTexTile != null) VpTexTile.IsEnabled = can && charRoot == null;
            string? activeTexName = charRoot != null
                ? charRoot.Profile?.CorpoTextura
                : editFaces && Scene.Edit is { } ed && Scene.EditObject is { } eobj
                    ? ed.Faces.Where(f => f >= 0 && f < eobj.Mesh.Triangles.Count).Select(f => eobj.Mesh.Triangles[f].TextureName).FirstOrDefault() ?? eobj.Texture?.Name
                    : a?.Texture?.Name;
            int idx = activeTexName is { } tn ? _textureLibrary.FindIndex(t => t.Name == tn) + 1 : 0;
            VpTexCombo.SelectedIndex = Math.Max(0, idx);
            if (VpTexTile != null && !VpTexTile.IsFocused) VpTexTile.Text = (a?.Texture?.TileMeters ?? 2f).ToString("0.##", CultureInfo.InvariantCulture);
            TextureEntry? e = idx > 0 ? _textureLibrary[idx - 1] : null;
            if (VpTexPreview != null) VpTexPreview.Source = e != null && e.Width > 0 ? ToBitmap(e) : null;
            if (VpTexInfo != null)
            {
                VpTexInfo.Text = !can ? "Câmeras não usam textura."
                    : charRoot != null ? "Textura do corpo do personagem (atlas do PS1 para peças com UV). Use AutoUV/Editor UV/Pintar 3D."
                    : editFaces ? $"Modo Edição (Faces): a textura escolhida pinta só as {Scene.Edit!.Faces.Count} face(s) selecionadas."
                    : a?.Texture is { } t2 && e == null ? $"⚠ A textura '{t2.Name}' não está na biblioteca: o build vai acusar."
                    : e != null ? $"Projeção em caixa (cada face pega o plano mais próximo); no PS1 cada repetição vira 2 triângulos. {Label(e)}."
                    : "Sem textura: o objeto usa a cor de cada face.";
            }
        }
        finally
        {
            _syncingTextureUi = false;
        }
    }

    private static WriteableBitmap ToBitmap(TextureEntry t)
    {
        var bmp = new WriteableBitmap(new PixelSize(t.Width, t.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using ILockedFramebuffer fb = bmp.Lock();
        for (int y = 0; y < t.Height; y++) Marshal.Copy(t.Argb, y * t.Width, fb.Address + y * fb.RowBytes, t.Width);
        return bmp;
    }

    private IEnumerable<Guid> TextureTargets() =>
        Scene.Objects.Where(o => Scene.IsSelected(o.Id) && o.Kind != ObjectKind.Camera && o.Clips == null).Select(o => o.Id);

    private void OnTextureComboChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingTextureUi || VpTexCombo == null) return;
        ApplyTexture(VpTexCombo.SelectedIndex <= 0 ? null : _textureLibrary[VpTexCombo.SelectedIndex - 1].Name);
    }

    /// <summary>Põe a textura (nome da biblioteca, ou null para tirar) nos objetos selecionados (ou faces selecionadas no Modo Edição, ou CorpoTextura do personagem).</summary>
    internal int ApplyTexture(string? name)
    {
        if (ActiveCharacter is { } charRoot && Scene.Active is { } active && CharacterRig.RootOf(Scene, active)?.Id == charRoot.Id)
        {
            CharacterProfile next = (charRoot.Profile ?? new CharacterProfile()) with { CorpoTextura = name };
            Scene.SetProfile(charRoot.Id, next, name == null ? "Tirar textura do personagem" : "Textura do personagem");
            foreach (SceneObject p in CharacterRig.Parts(Scene.Objects, charRoot)) p.Texture = null;
            UpdateStatus(name == null ? $"Textura removida de '{charRoot.Name}'." : $"Textura '{name}' aplicada ao corpo de '{charRoot.Name}' (gere UV nas peças para exibir).");
            return 1;
        }
        if (Scene.Edit is { Mode: MeshSelectMode.Face, Faces.Count: > 0 } && Scene.EditObject is { } eo && CharacterRig.RootOf(Scene, eo) == null)
        {
            int count = 0;
            bool ok = Scene.ApplyMeshEdit(name == null ? "Tirar textura das faces" : "Textura nas faces", (m, st) =>
            {
                bool changed = false;
                foreach (int f in st.Faces)
                {
                    if (f < 0 || f >= m.Triangles.Count || m.Triangles[f].TextureName == name) continue;
                    m.Triangles[f] = m.Triangles[f] with { TextureName = name };
                    changed = true;
                    count++;
                }
                if (!changed) return null;
                m.Touch();
                return m;
            });
            UpdateStatus(ok ? (name == null ? $"Textura removida de {count} face(s)." : $"Textura '{name}' em {count} face(s) selecionadas.") : "Nenhuma face alterada.");
            return ok ? count : 0;
        }
        float tile = ReadTile() ?? 2f;
        int n = Scene.SetTexture(TextureTargets(), name == null ? null : new ObjectTexture(name, tile), name == null ? "Tirar textura" : "Textura");
        UpdateStatus(n == 0 ? "Selecione objetos de cenário ou entidades para pôr textura." : name == null ? $"Textura tirada de {n} objeto(s)." : $"Textura '{name}' em {n} objeto(s).");
        return n;
    }

    private float? ReadTile()
    {
        string txt = (VpTexTile?.Text ?? string.Empty).Trim().Replace(',', '.');
        return float.TryParse(txt, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && v >= ObjectTexture.MinTile && v <= ObjectTexture.MaxTile ? v : null;
    }

    private void OnTextureTileKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ApplyTextureTile();
    }

    private void OnTextureTileLostFocus(object? sender, RoutedEventArgs e) => ApplyTextureTile();

    /// <summary>Aplica a repetição digitada aos selecionados que já têm textura. Fora de 0,1..16 m, recusa.</summary>
    internal bool ApplyTextureTile()
    {
        if (ReadTile() is not { } tile)
        {
            UpdateStatus($"✖ Repetição: um número de {ObjectTexture.MinTile.ToString(CultureInfo.InvariantCulture)} a {ObjectTexture.MaxTile.ToString(CultureInfo.InvariantCulture)} metros.", "#F38BA8");
            RefreshTexturePanel();
            return false;
        }
        var targets = Scene.Objects.Where(o => Scene.IsSelected(o.Id) && o.Texture != null && o.Texture.TileMeters != tile).ToList();
        foreach (var group in targets.GroupBy(o => o.Texture!.Name))
        {
            Scene.SetTexture(group.Select(o => o.Id), new ObjectTexture(group.Key, tile), "Repetição da textura");
        }
        return true;
    }

    private async void OnImportTextureClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var top = TopLevel.GetTopLevel(this);
            if (top == null) return;
            var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Importar imagem como textura",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("Imagens (PNG, BMP, JPG)") { Patterns = ["*.png", "*.bmp", "*.jpg", "*.jpeg"] }],
            });
            if (files.Count > 0 && files[0].TryGetLocalPath() is { } p) ImportTexture(p, VpTex8Bit?.IsChecked == true);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            AppendLog("✖ Importar textura: " + ex.Message);
        }
    }

    /// <summary>
    /// Converte a imagem em textura da biblioteca: reduz para caber em 256×256 (largura múltipla de 4), 16 ou 256 cores,
    /// nome curto tirado do arquivo (vira o nome 8.3 do CD). Põe nos selecionados. Devolve o nome ou null.
    /// </summary>
    /// <summary>Raiz do repositório (onde está tools/texture_packs).</summary>
    private static string? RepoRoot()
    {
        for (DirectoryInfo? d = new(ProjectContext.ProjectDir); d != null; d = d.Parent)
        {
            if (Directory.Exists(TexturePacks.Root(d.FullName))) return d.FullName;
        }
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            if (Directory.Exists(TexturePacks.Root(d.FullName))) return d.FullName;
        }
        return null;
    }

    private void OnTexturePacksClick(object? sender, RoutedEventArgs e)
    {
        string? root = RepoRoot();
        List<TexturePack> packs = root == null ? [] : TexturePacks.List(root);
        if (packs.Count == 0 || root == null)
        {
            AppendLog("✖ Pacotes de texturas não encontrados (tools/texture_packs).");
            return;
        }
        var menu = new ContextMenu();
        foreach (TexturePack p in packs)
        {
            var group = new MenuItem { Header = $"{p.Title} ({p.Textures.Count}) — {p.Author}" };
            var all = new MenuItem { Header = string.Create(CultureInfo.InvariantCulture, $"➕ Pôr o pacote inteiro no projeto ({p.VramBytes / 1024.0:0.0} KB de VRAM)") };
            all.Click += (_, _) => AddPackTextures(root, p, p.Textures.Select(t => t.Name), apply: false);
            group.Items.Add(all);
            group.Items.Add(new Separator());
            foreach (PackTexture t in p.Textures)
            {
                var item = new MenuItem { Header = $"{t.Label} ({t.Width}×{t.Height}, {t.Bpp} bits)" };
                item.Click += (_, _) => AddPackTextures(root, p, [t.Name], apply: true);
                group.Items.Add(item);
            }
            menu.Items.Add(group);
        }
        menu.Open(sender as Control ?? VpTexCombo);
    }

    /// <summary>Copia texturas de um pacote para o projeto (e aplica nos objetos escolhidos se for uma só).</summary>
    internal List<string> AddPackTextures(string repoRoot, TexturePack pack, IEnumerable<string> names, bool apply)
    {
        List<string> wanted = names.ToList();
        List<string> copied;
        try
        {
            copied = TexturePacks.AddToProject(repoRoot, pack, wanted, ProjectContext.ProjectDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppendLog("✖ Não deu para copiar as texturas: " + ex.Message);
            return [];
        }
        AppendLog($"🧱 {pack.Title}: {copied.Count} textura(s) postas em assets/textures ({wanted.Count - copied.Count} já estavam). Licença: {pack.License}.");
        InitTextureLibrary();
        if (apply && wanted.Count == 1) ApplyTexture(wanted[0]);
        return copied;
    }

    /// <summary>O editor de pixel art: a textura do objeto escolhido (ou uma nova); ao salvar, a biblioteca relê e o objeto a usa.</summary>
    private void OnPixelArtClick(object? sender, RoutedEventArgs e) => OpenPixelArt().Show(this);

    internal Views.PixelArtWindow OpenPixelArt()
    {
        string? atual = Scene.Active?.Texture?.Name;
        bool temObjeto = TextureTargets().Any();
        var vm = new ViewModels.PixelArtViewModel(ProjectContext.ProjectDir, atual, nome =>
        {
            InitTextureLibrary();
            if (temObjeto) ApplyTexture(nome);
            AppendLog($"🖌 Textura '{nome}' salva pelo editor de pixel art.");
        });
        return new Views.PixelArtWindow(vm);
    }

    internal string? ImportTexture(string path, bool eightBit)
    {
        using var bmp = SkiaSharp.SKBitmap.Decode(path);
        if (bmp == null)
        {
            AppendLog($"✖ '{Path.GetFileName(path)}' não é uma imagem que dá para ler.");
            return null;
        }
        int w = bmp.Width, h = bmp.Height;
        float k = Math.Min(1f, Math.Min(TextureLibrary.MaxSize / (float)w, TextureLibrary.MaxSize / (float)h));
        int nw = Math.Max(8, (int)(w * k) / 4 * 4), nh = Math.Max(8, (int)(h * k));
        using SkiaSharp.SKBitmap img = nw != w || nh != h ? bmp.Resize(new SkiaSharp.SKImageInfo(nw, nh), SkiaSharp.SKFilterQuality.Medium) : bmp.Copy();
        var px = new RgbaColor[nw * nh];
        for (int y = 0; y < nh; y++)
        {
            for (int x = 0; x < nw; x++)
            {
                SkiaSharp.SKColor c = img.GetPixel(x, y);
                px[y * nw + x] = new RgbaColor(c.Red, c.Green, c.Blue, c.Alpha);
            }
        }
        string baseName = new string(Path.GetFileNameWithoutExtension(path).ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD)
            .Where(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9').ToArray());
        if (baseName.Length == 0) baseName = "img";
        string name = baseName.Length > 4 ? baseName[..4] : baseName;
        for (int i = 1; File.Exists(TextureLibrary.PathFor(ProjectContext.ProjectDir, name)); i++)
        {
            string suffix = i.ToString(CultureInfo.InvariantCulture);
            name = baseName[..Math.Min(baseName.Length, 4 - suffix.Length)] + suffix;
        }
        TextureLibrary.Save(ProjectContext.ProjectDir, name, nw, nh, px, eightBit);
        AppendLog($"🧱 Textura '{name}' importada de {Path.GetFileName(path)} ({w}×{h} → {nw}×{nh}, {(eightBit ? 256 : 16)} cores).");
        InitTextureLibrary();
        ApplyTexture(name);
        return name;
    }
}
