using System.Globalization;
using System.Numerics;
using System.Text;
using SkiaSharp;

namespace Ps1Engine.Core.Ps2;

public sealed record PerfilBlinnBumpPs2(
    float Forca,
    float Brilho,
    float Bump,
    float Fresnel,
    float R,
    float G,
    float B);

public sealed record ResultadoBlinnBumpPs2(
    string CaminhoMatcapPng,
    string CaminhoHeaderC99,
    string? CaminhoNormalPng,
    int LadoMatcap,
    int BytesVramMatcap);

/// <summary>
/// Pipeline PC de Blinn-Phong + Bump Mapping para o PlayStation 2:
/// - Gera Normal Map tangent-space via Sobel 3×3 com wrap toroidal (sem costuras de tiling);
/// - Gera Matcap especular Blinn-Phong + Fresnel 64×64 RGBA (16 KB na VRAM do GS) para 2º passe VU1Motor_Reflexo;
/// - Exporta header C99 <c>build/blinn_bump_ia.h</c> pronto para uso direto na engine sem malloc em runtime.
/// </summary>
public static class Ps2BlinnBump
{
    public const int MatcapLadoPadrao = 64;

    public static PerfilBlinnBumpPs2 CalcularPerfilBlinn(string? materialGs) => (materialGs ?? "").Trim() switch
    {
        "parede_umida_noir" => new(Forca: 0.72f, Brilho: 42f, Bump: 0.85f, Fresnel: 0.65f, R: 0.90f, G: 0.95f, B: 1.00f),
        "metal_matcap" => new(Forca: 1.15f, Brilho: 64f, Bump: 0.55f, Fresnel: 0.85f, R: 1.00f, G: 0.96f, B: 0.88f),
        "espelho_stencil" => new(Forca: 1.35f, Brilho: 96f, Bump: 0.25f, Fresnel: 0.95f, R: 0.95f, G: 0.98f, B: 1.00f),
        "folhagem_podada" => new(Forca: 0.20f, Brilho: 12f, Bump: 0.35f, Fresnel: 0.20f, R: 0.80f, G: 0.95f, B: 0.75f),
        "neblina_fatias_crt" => new(Forca: 0.15f, Brilho: 8f, Bump: 0.00f, Fresnel: 0.10f, R: 0.85f, G: 0.90f, B: 0.95f),
        _ => new(Forca: 0.55f, Brilho: 32f, Bump: 0.45f, Fresnel: 0.50f, R: 1.00f, G: 0.96f, B: 0.90f)
    };

    private static float PowRapido(float baseVal, float expVal)
    {
        float b = Math.Clamp(baseVal, 0f, 1f);
        float e = Math.Clamp(expVal, 2f, 128f);
        if (b <= 0f) return 0f;
        if (b >= 1f) return 1f;
        float p2 = b * b, p4 = p2 * p2, p8 = p4 * p4, p16 = p8 * p8, p32 = p16 * p16, p64 = p32 * p32, p128 = p64 * p64;
        (float lo, float hi, float el, float eh) = e switch
        {
            <= 4f => (p2, p4, 2f, 4f),
            <= 8f => (p4, p8, 4f, 8f),
            <= 16f => (p8, p16, 8f, 16f),
            <= 32f => (p16, p32, 16f, 32f),
            <= 64f => (p32, p64, 32f, 64f),
            _ => (p64, p128, 64f, 128f)
        };
        return lo + (hi - lo) * ((e - el) / (eh - el));
    }

    private static float FresnelSchlick(float nDotV, float f0)
    {
        float x = 1f - Math.Clamp(nDotV, 0f, 1f);
        float x2 = x * x;
        return Math.Clamp(f0 + (1f - f0) * (x2 * x2), 0f, 1f);
    }

    /// <summary>Converte altura/albedo (via luminância ITU-R BT.709) em Normal Map Tangent-Space Sobel 3×3 toroidal.</summary>
    public static string GerarNormalMapSobelPng(string inputTexturePath, string outputPngPath, float forca = 2.0f)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputTexturePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPngPath);
        using SKBitmap src = SKBitmap.Decode(inputTexturePath)
            ?? throw new InvalidDataException($"Não foi possível decodificar a textura: {inputTexturePath}");

        int w = src.Width;
        int h = src.Height;
        float f = Math.Clamp(forca, 0.1f, 8.0f);
        var alt = new float[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                SKColor c = src.GetPixel(x, y);
                alt[y * w + x] = (0.2126f * c.Red + 0.7152f * c.Green + 0.0722f * c.Blue) / 255f;
            }

        using var dst = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (int y = 0; y < h; y++)
        {
            int ym = y == 0 ? h - 1 : y - 1;
            int yp = y == h - 1 ? 0 : y + 1;
            for (int x = 0; x < w; x++)
            {
                int xm = x == 0 ? w - 1 : x - 1;
                int xp = x == w - 1 ? 0 : x + 1;

                float tl = alt[ym * w + xm], tc = alt[ym * w + x], tr = alt[ym * w + xp];
                float ml = alt[y * w + xm], mr = alt[y * w + xp];
                float bl = alt[yp * w + xm], bc = alt[yp * w + x], br = alt[yp * w + xp];

                float dx = (tr + 2f * mr + br) - (tl + 2f * ml + bl);
                float dy = (bl + 2f * bc + br) - (tl + 2f * tc + tr);
                Vector3 n = Vector3.Normalize(new Vector3(-dx * f, -dy * f, 1f));
                byte r = (byte)Math.Clamp(n.X * 127.5f + 127.5f, 0f, 255f);
                byte g = (byte)Math.Clamp(n.Y * 127.5f + 127.5f, 0f, 255f);
                byte b = (byte)Math.Clamp(n.Z * 127.5f + 127.5f, 0f, 255f);
                dst.SetPixel(x, y, new SKColor(r, g, b, 255));
            }
        }

        string? dir = Path.GetDirectoryName(outputPngPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using SKData data = SKImage.FromBitmap(dst).Encode(SKEncodedImageFormat.Png, 100);
        using FileStream fs = File.Create(outputPngPath);
        data.SaveTo(fs);
        return outputPngPath;
    }

    /// <summary>Gera textura Matcap RGBA 64×64 (16 KB na VRAM do GS) com lóbulo Blinn-Phong + Fresnel real.</summary>
    public static string GerarMatcapBlinnPhongPng(string outputPngPath, PerfilBlinnBumpPs2 perfil, int lado = MatcapLadoPadrao)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPngPath);
        lado = Math.Clamp(lado, 16, 128);
        Vector3 lDir = Vector3.Normalize(new Vector3(-0.35f, 0.45f, 0.82f));
        Vector3 vDir = Vector3.UnitZ;
        Vector3 hVec = Vector3.Normalize(lDir + vDir);
        var corSpec = new Vector3(perfil.R, perfil.G, perfil.B);

        using var bmp = new SKBitmap(lado, lado, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (int y = 0; y < lado; y++)
        {
            float ny = 1f - (y + 0.5f) * (2f / lado);
            for (int x = 0; x < lado; x++)
            {
                float nx = (x + 0.5f) * (2f / lado) - 1f;
                float r2 = nx * nx + ny * ny;
                float nz;
                if (r2 > 1f)
                {
                    float inv = 1f / MathF.Sqrt(r2);
                    nx *= inv;
                    ny *= inv;
                    nz = 0f;
                }
                else nz = MathF.Sqrt(1f - r2);

                var n = new Vector3(nx, ny, nz);
                float ndl = Math.Max(0f, Vector3.Dot(n, lDir));
                float ndh = Math.Max(0f, Vector3.Dot(n, hVec));
                float ndv = Math.Max(0f, Vector3.Dot(n, vDir));
                float fres = FresnelSchlick(ndv, 0.04f) * perfil.Fresnel + (1f - perfil.Fresnel);
                float spec = perfil.Forca * PowRapido(ndh, perfil.Brilho) * fres * (0.35f + 0.65f * ndl);
                float rim = FresnelSchlick(nz, 0f) * perfil.Fresnel * 0.45f;

                byte r = (byte)Math.Clamp((spec + rim) * corSpec.X * 128f, 0f, 255f);
                byte g = (byte)Math.Clamp((spec + rim) * corSpec.Y * 128f, 0f, 255f);
                byte b = (byte)Math.Clamp((spec + rim) * corSpec.Z * 128f, 0f, 255f);
                bmp.SetPixel(x, y, new SKColor(r, g, b, 255));
            }
        }

        string? dir = Path.GetDirectoryName(outputPngPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using SKData data = SKImage.FromBitmap(bmp).Encode(SKEncodedImageFormat.Png, 100);
        using FileStream fs = File.Create(outputPngPath);
        data.SaveTo(fs);
        return outputPngPath;
    }

    /// <summary>Gera o pacote completo Blinn-Phong + Bump na pasta <c>build/</c> do projeto PS2.</summary>
    public static ResultadoBlinnBumpPs2 ExportarPacoteProjeto(string projectDir, string? materialGs = null, string? texturaModelo = null, float? forcaOverride = null, float? brilhoOverride = null, float? bumpOverride = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDir);
        PerfilBlinnBumpPs2 baseP = CalcularPerfilBlinn(materialGs);
        PerfilBlinnBumpPs2 p = baseP with
        {
            Forca = forcaOverride is { } fo ? Math.Clamp(fo, 0f, 2f) : baseP.Forca,
            Brilho = brilhoOverride is { } bo ? Math.Clamp(bo, 2f, 128f) : baseP.Brilho,
            Bump = bumpOverride is { } bu ? Math.Clamp(bu, 0f, 2f) : baseP.Bump
        };

        string buildDir = Path.Combine(projectDir, "build");
        Directory.CreateDirectory(buildDir);
        string matcapPng = Path.Combine(buildDir, "matcap_blinn_64.png");
        GerarMatcapBlinnPhongPng(matcapPng, p, MatcapLadoPadrao);

        string? normalPng = null;
        if (!string.IsNullOrWhiteSpace(texturaModelo) && File.Exists(texturaModelo))
        {
            string stem = Path.GetFileNameWithoutExtension(Path.GetDirectoryName(texturaModelo) ?? "tex");
            normalPng = Path.Combine(buildDir, $"normal_{stem}.png");
            GerarNormalMapSobelPng(texturaModelo, normalPng, Math.Max(0.5f, p.Bump * 2.5f));
        }

        string headerPath = Path.Combine(buildDir, "blinn_bump_ia.h");
        var sb = new StringBuilder();
        sb.AppendLine("/* AUTO-GERADO pelo Vektor Engine Studio (Ps2BlinnBump). Não edite. */");
        sb.AppendLine("#ifndef PS2_BLINN_BUMP_IA_H");
        sb.AppendLine("#define PS2_BLINN_BUMP_IA_H");
        sb.AppendLine("#include \"blinn_bump_ps2.h\"");
        sb.AppendLine(CultureInfo.InvariantCulture, $"static const VktBlinnMaterial g_BlinnMaterialPadrao = {{");
        sb.AppendLine(CultureInfo.InvariantCulture, $"    {p.Forca:0.###}f, {p.Brilho:0.###}f, {p.Bump:0.###}f, {p.Fresnel:0.###}f,");
        sb.AppendLine(CultureInfo.InvariantCulture, $"    {{ {p.R:0.###}f, {p.G:0.###}f, {p.B:0.###}f }}, 1.0f");
        sb.AppendLine("};");
        sb.AppendLine("#endif");
        File.WriteAllText(headerPath, sb.ToString(), new UTF8Encoding(false));

        return new ResultadoBlinnBumpPs2(
            matcapPng,
            headerPath,
            normalPng,
            MatcapLadoPadrao,
            MatcapLadoPadrao * MatcapLadoPadrao * 4);
    }

    /// <summary>
    /// Extrai bytes RGB (3 bytes/pixel, lado potência de 2 até <paramref name="ladoMax"/>) de um normal map explícito
    /// (<paramref name="jaEhNormalMap"/> = true) ou gera via Sobel 3×3 toroidal a partir de uma textura albedo/altura.
    /// </summary>
    public static (int Largura, int Altura, byte[] Rgb) GerarNormalRgbBytes(string inputPath, int ladoMax = 64, float forca = 2.2f, bool jaEhNormalMap = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
        ladoMax = Math.Clamp(ladoMax, 4, 64);
        using SKBitmap raw = SKBitmap.Decode(inputPath)
            ?? throw new InvalidDataException($"Não foi possível decodificar a imagem de normal/textura: {inputPath}");

        int w = Math.Min(ladoMax, Math.Max(4, raw.Width));
        int h = Math.Min(ladoMax, Math.Max(4, raw.Height));
        using SKBitmap src = (raw.Width == w && raw.Height == h)
            ? raw.Copy()
            : raw.Resize(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul), SKFilterQuality.Medium);

        var rgb = new byte[w * h * 3];
        if (jaEhNormalMap)
        {
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    SKColor c = src.GetPixel(x, y);
                    int off = (y * w + x) * 3;
                    rgb[off + 0] = c.Red;
                    rgb[off + 1] = c.Green;
                    rgb[off + 2] = c.Blue;
                }
            return (w, h, rgb);
        }

        float f = Math.Clamp(forca, 0.1f, 8.0f);
        var alt = new float[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                SKColor c = src.GetPixel(x, y);
                alt[y * w + x] = (0.2126f * c.Red + 0.7152f * c.Green + 0.0722f * c.Blue) / 255f;
            }

        for (int y = 0; y < h; y++)
        {
            int ym = y == 0 ? h - 1 : y - 1;
            int yp = y == h - 1 ? 0 : y + 1;
            for (int x = 0; x < w; x++)
            {
                int xm = x == 0 ? w - 1 : x - 1;
                int xp = x == w - 1 ? 0 : x + 1;
                float tl = alt[ym * w + xm], tc = alt[ym * w + x], tr = alt[ym * w + xp];
                float ml = alt[y * w + xm], mr = alt[y * w + xp];
                float bl = alt[yp * w + xm], bc = alt[yp * w + x], br = alt[yp * w + xp];
                float dx = (tr + 2f * mr + br) - (tl + 2f * ml + bl);
                float dy = (bl + 2f * bc + br) - (tl + 2f * tc + tr);
                Vector3 n = Vector3.Normalize(new Vector3(-dx * f, -dy * f, 1f));
                int off = (y * w + x) * 3;
                rgb[off + 0] = (byte)Math.Clamp(n.X * 127.5f + 127.5f, 0f, 255f);
                rgb[off + 1] = (byte)Math.Clamp(n.Y * 127.5f + 127.5f, 0f, 255f);
                rgb[off + 2] = (byte)Math.Clamp(n.Z * 127.5f + 127.5f, 0f, 255f);
            }
        }
        return (w, h, rgb);
    }

    /// <summary>
    /// Resolve pastas de <c>assets/ia/*/</c> para nomes de modelo (aceita pasta != campo <c>nome</c> em <c>objeto.json</c>)
    /// e delega para <see cref="GerarTabelaNormaisC"/>.
    /// </summary>
    public static (string C, int Quantos, int Bytes) GerarTabelaNormaisC(
        string projectDir, IEnumerable<string> nomesModelos, int ladoMax = 64)
    {
        var iaDir = Path.Combine(projectDir, "assets", "ia");
        var mapa = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(iaDir))
        {
            foreach (string sub in Directory.GetDirectories(iaDir))
            {
                string folder = Path.GetFileName(sub);
                mapa[folder] = sub;
                string objJson = Path.Combine(sub, "objeto.json");
                if (!File.Exists(objJson)) continue;
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(objJson));
                    if (doc.RootElement.TryGetProperty("nome", out var nEl) && nEl.ValueKind == System.Text.Json.JsonValueKind.String)
                    {
                        string? n = nEl.GetString();
                        if (!string.IsNullOrWhiteSpace(n)) mapa[n] = sub;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Trace.TraceWarning($"[Ps2BlinnBump] objeto.json inválido em {sub}: {ex.Message}");
                }
            }
        }
        var pares = nomesModelos
            .Where(n => !string.IsNullOrWhiteSpace(n) && mapa.ContainsKey(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(n => (n, mapa[n]));
        return GerarTabelaNormaisC(projectDir, pares, ladoMax);
    }

    /// <summary>
    /// Gera o trecho C99 <c>g_NormaisIa[]</c> / <c>g_NormaisIaCount</c> para <c>src/colisoes_ia.c</c>.
    /// Prioriza <c>normal.png</c> explícito na pasta do modelo; quando algum objeto da cena tem <c>BumpForca &gt; 0</c>,
    /// também assa o normal map toroidal Sobel de <c>textura.png</c> para os modelos usados.
    /// </summary>
    public static (string C, int Quantos, int Bytes) GerarTabelaNormaisC(
        string projectDir, IEnumerable<(string Nome, string Pasta)> modelos, int ladoMax = 64)
    {
        var modelosComBump = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string cenaPath = Path.Combine(projectDir, "cena.json");
        if (File.Exists(cenaPath))
        {
            try
            {
                foreach (SalaCena s in Ps2Cena.Ler(projectDir))
                    foreach (ObjetoCena o in s.Objetos)
                        if (o.BumpForca > 0f && !string.IsNullOrWhiteSpace(o.Modelo))
                            modelosComBump.Add(o.Modelo);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning($"[Ps2BlinnBump] cena.json inválido ao coletar bump: {ex.Message}");
            }
        }

        var arrays = new StringBuilder();
        var entradas = new List<string>();
        int bytesTotal = 0;
        int idx = 0;

        foreach (var (nome, pasta) in modelos)
        {
            if (string.IsNullOrWhiteSpace(nome) || string.IsNullOrWhiteSpace(pasta) || !Directory.Exists(pasta)) continue;
            string explicitNormal = Path.Combine(pasta, "normal.png");
            string albedo = Path.Combine(pasta, "textura.png");
            bool temExplicito = File.Exists(explicitNormal);
            bool pedeBump = modelosComBump.Contains(nome);
            if (!temExplicito && !(pedeBump && File.Exists(albedo))) continue;

            var (w, h, rgb) = temExplicito
                ? GerarNormalRgbBytes(explicitNormal, ladoMax, jaEhNormalMap: true)
                : GerarNormalRgbBytes(albedo, ladoMax, forca: 2.2f, jaEhNormalMap: false);

            arrays.Append(CultureInfo.InvariantCulture, $"static const uint8_t s_nm{idx}[{rgb.Length}] __attribute__((aligned(16))) = {{\n");
            for (int i = 0; i < rgb.Length; i += 24)
            {
                int fim = Math.Min(rgb.Length, i + 24);
                arrays.Append("    ");
                for (int k = i; k < fim; k++)
                {
                    if (k > i) arrays.Append(',');
                    arrays.Append(rgb[k]);
                }
                arrays.Append(",\n");
            }
            arrays.Append("};\n");
            string nomeEsc = nome.Replace("\\", "\\\\").Replace("\"", "\\\"");
            entradas.Add(string.Create(CultureInfo.InvariantCulture, $"    {{ \"{nomeEsc}\", {w}, {h}, s_nm{idx} }},"));
            bytesTotal += rgb.Length;
            idx++;
        }

        var sb = new StringBuilder();
        sb.Append("\n#include \"blinn_bump_ps2.h\"\n");
        sb.Append(arrays);
        sb.Append(CultureInfo.InvariantCulture, $"\nconst Ps2NormalIa g_NormaisIa[{Math.Max(1, entradas.Count)}] = {{\n");
        sb.Append(entradas.Count == 0 ? "    { \"\", 0, 0, 0 },\n" : string.Join("\n", entradas) + "\n");
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_NormaisIaCount = {entradas.Count};\n");
        return (sb.ToString(), entradas.Count, bytesTotal);
    }
}
