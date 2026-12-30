using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;

namespace Ps1Engine.Studio;

/// <summary>
/// UV no Inspetor de Modelos: a textura do objeto ativo com as arestas da UV dele (cinza) e das faces escolhidas no
/// Modo Edição (amarelo), as coordenadas de cada face escolhida (fração 0..1, bytes do PS1 e setor da textura de teste),
/// as regras de textura (<see cref="TextureRules"/>) e o humanoide de teste de UV (<see cref="UvHumanoid"/>).
/// </summary>
public partial class MainWindow
{
    private Image? _uvImage;
    private TextBlock? _uvInfo, _uvRules;

    internal string UvInfoText => _uvInfo?.Text ?? string.Empty;

    internal string UvRulesText => _uvRules?.Text ?? string.Empty;

    /// <summary>A seção de UV no fim do Inspetor.</summary>
    private void AddUvSection(StackPanel body)
    {
        body.Children.Add(new TextBlock
        {
            Text = "UV DA FACE", FontSize = 10, FontWeight = Avalonia.Media.FontWeight.Bold,
            Foreground = Tema.Pincel(Tema.Texto3), Margin = new Thickness(0, 6, 0, 0),
        });
        _uvImage = new Image { Width = 180, Height = 180, Stretch = Avalonia.Media.Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
        Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(_uvImage, BitmapInterpolationMode.None);
        ToolTip.SetTip(_uvImage, "A textura do objeto ativo com a UV: cinza = todas as faces; amarelo = as faces escolhidas no Modo Edição (Tab, 3 = faces)");
        body.Children.Add(_uvImage);
        _uvInfo = new TextBlock { FontSize = 10, Foreground = Tema.Pincel("#CDD6F4"), TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontFamily = new Avalonia.Media.FontFamily("Consolas, monospace") };
        body.Children.Add(_uvInfo);
        _uvRules = new TextBlock { FontSize = 10, Foreground = Tema.Pincel("#A6ADC8"), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        body.Children.Add(_uvRules);
        var editor = new Button
        {
            Content = "✏ Editor de UV...", FontSize = 11, Padding = new Thickness(8, 4), CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Stretch, Background = MarkOffBack, Foreground = MarkOffFore, Name = "BtnEditorUv",
        };
        ToolTip.SetTip(editor, "Abre a UV do objeto ativo numa janela grande: arrastar pontos e ilhas, girar, escalar, espelhar, encaixar no pixel e costurar, com o modelo em 3D ao lado (as faces escolhidas no Modo Edição, ou todas)");
        editor.Click += (_, _) => AbrirEditorUv()?.Show(this);
        body.Children.Add(editor);
        var pintar = new Button
        {
            Content = "🖌 Pintar na malha...", FontSize = 11, Padding = new Thickness(8, 4), CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Stretch, Background = MarkOffBack, Foreground = MarkOffFore, Name = "BtnPintarMalha",
        };
        ToolTip.SetTip(pintar, "Pinta a textura do objeto ativo direto no modelo 3D: pincel, conta-gotas e balde, na paleta da TIM (16 ou 256 cores); Gravar troca a TIM da biblioteca");
        pintar.Click += (_, _) => AbrirPintura()?.Show(this);
        body.Children.Add(pintar);
        var add = new Button
        {
            Content = "➕ Humanoide de teste UV", FontSize = 11, Padding = new Thickness(8, 4), CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Stretch, Background = MarkOffBack, Foreground = MarkOffFore,
        };
        ToolTip.SetTip(add, "Boneco em pose T (cerca de 450 triângulos) com ilhas de UV na textura de teste xadrez numerada (256×256, 16 cores)");
        add.Click += (_, _) => AddUvHumanoid();
        body.Children.Add(add);
        var copy = new Button
        {
            Content = "📋 Copiar tabela de UV", FontSize = 11, Padding = new Thickness(8, 4), CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Stretch, Background = MarkOffBack, Foreground = MarkOffFore,
        };
        ToolTip.SetTip(copy, "Copia a tabela de coordenadas do humanoide (peça, face, setores, U/V e bytes) em Markdown");
        copy.Click += async (_, _) =>
        {
            if (Clipboard != null) await Clipboard.SetTextAsync(UvHumanoid.ToMarkdown());
            UpdateStatus("Tabela de UV do humanoide copiada.");
        };
        body.Children.Add(copy);
    }

    private string? EffectiveTextureName(SceneObject? o) =>
        o == null ? null : o.Texture?.Name ?? CharacterRig.RootOf(Scene, o)?.Profile?.CorpoTextura;

    /// <summary>
    /// Cria a janela do editor de UV (item 3) para o objeto ativo: as faces escolhidas no Modo Edição (ou todas), a textura
    /// dele, e o Aplicar troca a malha com desfazer. null (com o porquê na barra) quando não há objeto ou UV.
    /// </summary>
    internal UvEditorWindow? AbrirEditorUv()
    {
        SceneDocument sc = Scene;
        if ((sc.EditObject ?? sc.Active) is not { } o)
        {
            UpdateStatus("Editor de UV: escolha um objeto.");
            return null;
        }
        if (!o.Mesh.Triangles.Any(t => t.Uv != null))
        {
            UpdateStatus($"Editor de UV: {o.Name} não tem UV própria. Use a UV automática no Modo Edição (Tab) antes.", "#F38BA8");
            return null;
        }
        string? texName = EffectiveTextureName(o);
        TextureEntry? tex = texName != null ? _textureLibrary.FirstOrDefault(t => t.Name == texName) : null;
        IEnumerable<int>? faces = sc.Edit is { Mode: MeshSelectMode.Face, Faces.Count: > 0 } e && e.ObjectId == o.Id ? [.. e.Faces] : null;
        Guid id = o.Id;
        return new UvEditorWindow(o.Name, o.Mesh, tex, faces, m =>
        {
            if (Scene.Find(id) == null) return "o objeto saiu da cena.";
            Scene.SetMesh(id, m, "Editar UV");
            Viewport3D?.InvalidateVisual();
            RefreshUvPanel();
            UpdateStatus("✔ UV aplicada pelo editor (Ctrl+Z na cena desfaz).");
            return null;
        });
    }

    /// <summary>
    /// Cria a janela da pintura na malha (item 4) para o objeto ativo: a TIM da biblioteca que ele usa, pintada direto no
    /// modelo; o Gravar troca a TIM (todos os objetos com essa textura mudam). null (com o porquê) sem objeto, sem UV ou
    /// sem textura da biblioteca.
    /// </summary>
    internal PinturaMalhaWindow? AbrirPintura()
    {
        if ((Scene.EditObject ?? Scene.Active) is not { } o)
        {
            UpdateStatus("Pintar na malha: escolha um objeto.");
            return null;
        }
        if (!o.Mesh.Triangles.Any(t => t.Uv != null))
        {
            UpdateStatus($"Pintar na malha: {o.Name} não tem UV própria. Use a UV automática no Modo Edição (Tab) antes.", "#F38BA8");
            return null;
        }
        if (EffectiveTextureName(o) is not { } texName || _textureLibrary.FirstOrDefault(t => t.Name == texName) is not { } tex)
        {
            UpdateStatus($"Pintar na malha: {o.Name} não tem textura da biblioteca. Escolha uma na seção Textura antes.", "#F38BA8");
            return null;
        }
        PixelArt arte;
        try
        {
            arte = PixelArt.FromTim(File.ReadAllBytes(tex.Path));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            UpdateStatus("✖ A textura não abre: " + ex.Message, "#F38BA8");
            return null;
        }
        string caminho = tex.Path;
        return new PinturaMalhaWindow($"{o.Name} ({tex.Name})", o.Mesh, arte, a =>
        {
            try
            {
                File.WriteAllBytes(caminho, a.ToTim());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return ex.Message;
            }
            _textureLibrary = TextureLibrary.Scan(ProjectContext.ProjectDir);
            _texturePlan = null;
            RefreshTexturePanel();
            RefreshUvPanel();
            Viewport3D?.InvalidateVisual();
            UpdateStatus($"✔ Textura {tex.Name} gravada pela pintura na malha.");
            return null;
        });
    }

    /// <summary>Põe o humanoide de teste no alvo da câmera, com a textura de teste (criada na biblioteca se faltar).</summary>
    internal SceneObject? AddUvHumanoid()
    {
        try
        {
            UvChecker.Ensure(ProjectContext.ProjectDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppendLog("✖ Não deu para criar a textura de teste de UV: " + ex.Message);
            return null;
        }
        _textureLibrary = TextureLibrary.Scan(ProjectContext.ProjectDir);
        _texturePlan = null;
        Vector3 at = Viewport3D?.Camera.Target ?? Vector3.Zero;
        SceneObject o = Scene.Add(UvHumanoid.Create(), "Humanoide UV", at, ObjectKind.Entity);
        Scene.SetTexture([o.Id], new ObjectTexture(UvChecker.TextureName), "Textura de teste de UV");
        Scene.SelectOnly(o.Id);
        RefreshTexturePanel();
        UpdateStatus($"Adicionado: Humanoide UV ({o.Mesh.Triangles.Count} triângulos, textura {UvChecker.TextureName} 256×256 de 4 bits)");
        Viewport3D?.Focus();
        return o;
    }

    /// <summary>
    /// Imagem da UV (lado size): a textura com as arestas de cada face com UV própria (cinza) e das escolhidas (amarelo).
    /// 0xAARRGGBB.
    /// </summary>
    internal static int[] ComposeUvView(TextureEntry? tex, SceneMesh? mesh, IReadOnlySet<int> selected, int size)
    {
        var px = new int[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int c = tex is { Width: > 0 } t ? t.Argb[y * t.Height / size * t.Width + x * t.Width / size] : 0;
                if (c == 0) c = ((x / 8 + y / 8) & 1) == 0 ? unchecked((int)0xFF2A2A3A) : unchecked((int)0xFF1E1E2E);
                px[y * size + x] = c;
            }
        }
        if (mesh == null) return px;
        void Line(Vector2 a, Vector2 b, int col)
        {
            int n = (int)MathF.Ceiling(MathF.Max(MathF.Abs(b.X - a.X), MathF.Abs(b.Y - a.Y)) * size) + 1;
            for (int i = 0; i <= n; i++)
            {
                Vector2 p = Vector2.Lerp(a, b, i / (float)n) * size;
                int x = Math.Clamp((int)p.X, 0, size - 1), y = Math.Clamp((int)p.Y, 0, size - 1);
                px[y * size + x] = col;
            }
        }
        for (int pass = 0; pass < 2; pass++)
        {
            for (int f = 0; f < mesh.Triangles.Count; f++)
            {
                if (mesh.Triangles[f].Uv is not { } uv || selected.Contains(f) != (pass == 1)) continue;
                int col = pass == 1 ? unchecked((int)0xFFF9E2AF) : unchecked((int)0xFF9399B2);
                Line(uv.A, uv.B, col);
                Line(uv.B, uv.C, col);
                Line(uv.C, uv.A, col);
            }
        }
        return px;
    }

    /// <summary>As coordenadas de uma face (fração, bytes do PS1 e setor) numa textura w×h.</summary>
    internal static string FaceUvText(int face, TriangleUv uv, int w, int h)
    {
        CultureInfo ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append(ci, $"Face {face}:");
        foreach (var (name, p) in new[] { ("A", uv.A), ("B", uv.B), ("C", uv.C) })
        {
            byte bu = TriangleUv.ToByte(p.X, w), bv = TriangleUv.ToByte(p.Y, h);
            string sector = w == UvChecker.Size && h == UvChecker.Size ? " " + UvChecker.SectorAt(bu, bv) : string.Empty;
            sb.Append(ci, $"\n {name} {p.X:0.0000},{p.Y:0.0000} = ({bu},{bv}){sector}");
        }
        return sb.ToString();
    }

    /// <summary>Atualiza a imagem, as coordenadas e as regras pelo objeto ativo e pelas faces escolhidas.</summary>
    internal void RefreshUvPanel()
    {
        if (_uvImage == null || _uvInfo == null || _uvRules == null || Viewport3D == null) return;
        SceneDocument sc = Viewport3D.Scene;
        SceneObject? o = sc.EditObject ?? sc.Active;
        string? texName = EffectiveTextureName(o);
        TextureEntry? tex = texName != null ? _textureLibrary.FirstOrDefault(t => t.Name == texName) : null;
        IReadOnlySet<int> sel = sc.Edit is { Mode: MeshSelectMode.Face } e && o != null && e.ObjectId == o.Id ? e.Faces : new HashSet<int>();
        const int S = 180;
        int[] px = ComposeUvView(tex, o?.Mesh, sel, S);
        var bmp = new WriteableBitmap(new PixelSize(S, S), new Avalonia.Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (ILockedFramebuffer fb = bmp.Lock())
        {
            for (int y = 0; y < S; y++) Marshal.Copy(px, y * S, fb.Address + y * fb.RowBytes, S);
        }
        _uvImage.Source = bmp;
        if (o == null)
        {
            _uvInfo.Text = "Escolha um objeto.";
            _uvRules.Text = string.Empty;
            return;
        }
        int w = tex?.Width ?? UvChecker.Size, h = tex?.Height ?? UvChecker.Size;
        var faces = sel.Where(f => f < o.Mesh.Triangles.Count).OrderBy(f => f).ToList();
        if (faces.Count == 0)
        {
            int own = o.Mesh.Triangles.Count(t => t.Uv != null);
            _uvInfo.Text = own == 0 ? $"{o.Name}: sem UV própria (textura projetada pelo mundo)."
                : $"{o.Name}: {own} faces com UV. Tab + 3 e clique numa face para ver as coordenadas.";
        }
        else
        {
            var sb = new StringBuilder();
            foreach (int f in faces.Take(4))
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(o.Mesh.Triangles[f].Uv is { } uv ? FaceUvText(f, uv, w, h) : $"Face {f}: sem UV própria");
            }
            if (faces.Count > 4) sb.Append(CultureInfo.InvariantCulture, $"\n… e mais {faces.Count - 4} faces");
            _uvInfo.Text = sb.ToString();
        }
        var rules = new List<TextureRuleResult>();
        if (tex is { Width: > 0 }) rules.AddRange(TextureRules.CheckTexture(tex.Width, tex.Height, tex.Bpp));
        rules.AddRange(TextureRules.CheckUv(o.Mesh, w, h));
        _uvRules.Text = string.Join("\n", rules.Select(r => (r.Level switch { TextureRuleLevel.Erro => "✖ ", TextureRuleLevel.Aviso => "⚠ ", _ => "✔ " }) + r.Rule + ": " + r.Message));
    }
}
