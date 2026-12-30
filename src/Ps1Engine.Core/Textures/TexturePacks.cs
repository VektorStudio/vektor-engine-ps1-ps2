using System.Text.Json;
using Ps1Engine.Core.Assets.Textures;
using SkiaSharp;

namespace Ps1Engine.Core.Textures;

/// <summary>Uma textura de um pacote: nome da biblioteca (4 letras), rótulo, arquivo de origem e formato.</summary>
public sealed record PackTexture(string Name, string Label, string Original, int Width, int Height, int Bpp);

/// <summary>Um pacote de texturas livres (CC0) já convertido para TIM, em <c>tools/texture_packs/&lt;id&gt;/</c>.</summary>
public sealed record TexturePack(string Id, string Title, string License, string Author, string Source, List<PackTexture> Textures)
{
    /// <summary>VRAM do pacote inteiro (bytes: pixels + paletas).</summary>
    public int VramBytes => Textures.Sum(t => TextureRules.VramBytes(t.Width, t.Height, t.Bpp));
}

/// <summary>Como gerar um pacote: a pasta de origem (dentro da documentação externa), filtro, tamanho e formato.</summary>
public sealed record TexturePackSpec(string Id, string Title, string Author, string SourceDir, string LicenseFile, string Prefix, int Size,
    bool EightBit, Func<string, bool> Include, Func<string, string> Label);

/// <summary>
/// Texturas padrão livres (CC0) para editar o ambiente: os pacotes ficam convertidos em TIM no repositório
/// (<c>tools/texture_packs</c>, com a licença junto) e o Studio copia para o projeto só as escolhidas (cada textura da
/// pasta do projeto ocupa VRAM). O rótulo de cada uma vai para <c>assets/textures/rotulos.json</c> do projeto.
/// <para>Pacotes: Protótipo 32×32 e Papel PSX 32×32 (CC0, "use para qualquer fim"), Estradas da Kenney (CC0) e
/// Arbustos do Nobiax (CC0, com transparência). Sem licença escrita (casca de árvore, tijolos, terra, grama) não entram.</para>
/// </summary>
public static class TexturePacks
{
    public const string PackFile = "pacote.json", LabelsFile = "rotulos.json";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string Root(string repoRoot) => Path.Combine(repoRoot, "tools", "texture_packs");

    /// <summary>Os pacotes disponíveis (lê o pacote.json de cada pasta).</summary>
    public static List<TexturePack> List(string repoRoot)
    {
        string root = Root(repoRoot);
        if (!Directory.Exists(root)) return [];
        var list = new List<TexturePack>();
        foreach (string d in Directory.GetDirectories(root).OrderBy(x => x, StringComparer.Ordinal))
        {
            string f = Path.Combine(d, PackFile);
            if (File.Exists(f) && JsonSerializer.Deserialize<TexturePack>(File.ReadAllText(f)) is { } p) list.Add(p);
        }
        return list;
    }

    /// <summary>A TIM de uma textura de um pacote.</summary>
    public static string TimPath(string repoRoot, TexturePack pack, PackTexture t) =>
        Path.Combine(Root(repoRoot), pack.Id, TextureLibrary.Prefix + t.Name + ".tim");

    /// <summary>
    /// Copia texturas de um pacote para a biblioteca do projeto (as que já existem com o mesmo nome ficam) e grava os
    /// rótulos. Devolve os nomes copiados.
    /// </summary>
    public static List<string> AddToProject(string repoRoot, TexturePack pack, IEnumerable<string> names, string projectDir)
    {
        var copied = new List<string>();
        Directory.CreateDirectory(TextureLibrary.Folder(projectDir));
        Dictionary<string, string> labels = Labels(projectDir);
        foreach (string n in names)
        {
            PackTexture? t = pack.Textures.FirstOrDefault(x => x.Name == n);
            if (t == null) continue;
            string dest = TextureLibrary.PathFor(projectDir, t.Name);
            if (!File.Exists(dest))
            {
                File.Copy(TimPath(repoRoot, pack, t), dest);
                copied.Add(t.Name);
            }
            labels[t.Name] = $"{pack.Title}: {t.Label}";
        }
        File.WriteAllText(Path.Combine(TextureLibrary.Folder(projectDir), LabelsFile), JsonSerializer.Serialize(labels, Json));
        return copied;
    }

    /// <summary>Rótulos das texturas do projeto vindas de pacotes (nome → rótulo).</summary>
    public static Dictionary<string, string> Labels(string projectDir)
    {
        string f = Path.Combine(TextureLibrary.Folder(projectDir), LabelsFile);
        try
        {
            return File.Exists(f) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(f)) ?? [] : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string Words(string s) => string.Join(' ', s.Replace('_', ' ').Replace('-', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Os pacotes que a engine gera (a origem fica na documentação externa; o resultado vai para o git).</summary>
    public static readonly TexturePackSpec[] Specs =
    [
        new("prototipo", "Protótipo", "GameDev Market / \"Prototyping Textures 32x32\"",
            "modelos_e_engines/3d e texturas/3d_e_texturas/prototyping_textures_32x32px", "READ ME!.txt", "pr", 32, false,
            f => f.EndsWith("_32x32px.png", StringComparison.OrdinalIgnoreCase) && !f.Contains("atlas", StringComparison.OrdinalIgnoreCase),
            f => Words(Path.GetFileNameWithoutExtension(f).Replace("Prototype_", "", StringComparison.OrdinalIgnoreCase).Replace("_32x32px", "", StringComparison.OrdinalIgnoreCase))),
        new("papel", "Papel PSX", "\"PSX Paper Textures 32x32\"",
            "modelos_e_engines/3d e texturas/3d_e_texturas/psx_paper_textures_32x32px", "PSX Paper Textures 32x32px/READ ME!.txt", "pa", 32, false,
            f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && (f.Contains("Cream Paper", StringComparison.Ordinal) || f.Contains("White Paper", StringComparison.Ordinal)),
            f => Words(Path.GetFileNameWithoutExtension(f).Replace("Paper_", "", StringComparison.OrdinalIgnoreCase))),
        new("estradas", "Estradas", "Kenney (www.kenney.nl)",
            "modelos_e_engines/3d e texturas/3d_e_texturas/kenney_roadTextures_2", "License.txt", "rd", 64, false,
            f => f.Replace('\\', '/').Contains("/PNG/Default/", StringComparison.OrdinalIgnoreCase) && f.EndsWith(".png", StringComparison.OrdinalIgnoreCase),
            f => Words(Path.GetFileNameWithoutExtension(f))),
        new("arbustos", "Arbustos", "Nobiax",
            "modelos_e_engines/3d e texturas/3d_e_texturas/bushes", "readme.txt", "ab", 64, true,
            f => Path.GetFileName(f).Equals("diffuse.tga", StringComparison.OrdinalIgnoreCase), // a cor; normal/specular/translucency são mapas de material
            f => "arbusto " + Path.GetFileName(Path.GetDirectoryName(f))),
    ];

    /// <summary>
    /// Gera um pacote: lê cada imagem (PNG/JPG pelo SkiaSharp; TGA pelo leitor próprio), reduz para o tamanho do pacote
    /// (lado em potência de 2), converte para TIM de 4 bits (16 cores) ou 8 bits (256) e grava pacote.json e a licença.
    /// </summary>
    public static TexturePack Build(TexturePackSpec spec, string externalDocsRoot, string repoRoot)
    {
        string src = Path.Combine(externalDocsRoot, spec.SourceDir.Replace('/', Path.DirectorySeparatorChar));
        if (!Directory.Exists(src)) throw new DirectoryNotFoundException($"Origem do pacote '{spec.Title}' não encontrada: {src}");
        string outDir = Path.Combine(Root(repoRoot), spec.Id);
        Directory.CreateDirectory(outDir);
        foreach (string old in Directory.GetFiles(outDir, TextureLibrary.Prefix + "*.tim")) File.Delete(old);
        var textures = new List<PackTexture>();
        int i = 1;
        foreach (string f in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories).Where(spec.Include).OrderBy(x => x, StringComparer.Ordinal))
        {
            RgbaColor[]? px = LoadResized(f, spec.Size, out int w, out int h);
            if (px == null) continue;
            string name = spec.Prefix + i.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
            if (i > 99) name = spec.Prefix[..1] + i.ToString("000", System.Globalization.CultureInfo.InvariantCulture);
            File.WriteAllBytes(Path.Combine(outDir, TextureLibrary.Prefix + name + ".tim"),
                TimTextureCompiler.Compile(w, h, px, spec.EightBit ? TimBppMode.Bpp8 : TimBppMode.Bpp4));
            textures.Add(new PackTexture(name, spec.Label(f), Path.GetRelativePath(src, f).Replace('\\', '/'), w, h, spec.EightBit ? 8 : 4));
            i++;
        }
        string lic = Path.Combine(src, spec.LicenseFile.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(lic)) File.Copy(lic, Path.Combine(outDir, "LICENCA.txt"), overwrite: true);
        var pack = new TexturePack(spec.Id, spec.Title, "CC0 1.0 (domínio público)", spec.Author, spec.SourceDir, textures);
        File.WriteAllText(Path.Combine(outDir, PackFile), JsonSerializer.Serialize(pack, Json));
        return pack;
    }

    /// <summary>Lê uma imagem e reduz para caber em size×size mantendo a proporção (lados em potência de 2, mínimo 8).</summary>
    public static RgbaColor[]? LoadResized(string file, int size, out int w, out int h)
    {
        w = h = 0;
        SKBitmap? bmp = file.EndsWith(".tga", StringComparison.OrdinalIgnoreCase) ? ReadTga(File.ReadAllBytes(file)) : SKBitmap.Decode(file);
        if (bmp == null) return null;
        using (bmp)
        {
            static int Pow2(int v, int max)
            {
                int p = 8;
                while (p * 2 <= Math.Min(v, max)) p *= 2;
                return p;
            }
            float k = Math.Min(1f, size / (float)Math.Max(bmp.Width, bmp.Height));
            w = Pow2(Math.Max(8, (int)MathF.Round(bmp.Width * k)), size);
            h = Pow2(Math.Max(8, (int)MathF.Round(bmp.Height * k)), size);
            using SKBitmap img = bmp.Width != w || bmp.Height != h ? bmp.Resize(new SKImageInfo(w, h), SKFilterQuality.Medium) : bmp.Copy();
            var px = new RgbaColor[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    SKColor c = img.GetPixel(x, y);
                    px[y * w + x] = new RgbaColor(c.Red, c.Green, c.Blue, c.Alpha);
                }
            }
            return px;
        }
    }

    /// <summary>TGA sem compressão ou RLE, 24 ou 32 bits (BGR/BGRA), origem embaixo ou em cima.</summary>
    public static SKBitmap? ReadTga(byte[] d)
    {
        if (d.Length < 18) return null;
        int idLen = d[0], type = d[2], w = d[12] | d[13] << 8, h = d[14] | d[15] << 8, bpp = d[16], desc = d[17];
        if (type is not (2 or 10) || bpp is not (24 or 32) || w == 0 || h == 0) return null;
        int bytes = bpp / 8, pos = 18 + idLen + (d[1] != 0 ? (d[5] | d[6] << 8) * ((d[7] + 7) / 8) : 0);
        var pix = new SKColor[w * h];
        int n = 0;
        SKColor Read()
        {
            byte b = d[pos], g = d[pos + 1], r = d[pos + 2], a = bytes == 4 ? d[pos + 3] : (byte)255;
            pos += bytes;
            return new SKColor(r, g, b, a);
        }
        while (n < pix.Length && pos < d.Length)
        {
            if (type == 2)
            {
                pix[n++] = Read();
                continue;
            }
            int head = d[pos++], count = (head & 127) + 1;
            if ((head & 128) != 0)
            {
                SKColor c = Read();
                for (int k = 0; k < count && n < pix.Length; k++) pix[n++] = c;
            }
            else
            {
                for (int k = 0; k < count && n < pix.Length; k++) pix[n++] = Read();
            }
        }
        bool top = (desc & 0x20) != 0;
        var bmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++) bmp.SetPixel(x, y, pix[(top ? y : h - 1 - y) * w + x]);
        }
        return bmp;
    }
}
