using System.Text.Json;
using Ps1Engine.Core.Assets.Textures;
using SkiaSharp;

namespace Ps1Engine.Core.Textures;

/// <summary>Uma textura padrão: o nome da biblioteca (4 letras), o rótulo, o lado e os bits da TIM.</summary>
public sealed record TexturaPadraoDef(string Nome, string Rotulo, int Lado, int Bits);

/// <summary>
/// As texturas padrão do Studio (item 9 do pedido 2, 04/11/2026): pele, tecido, jeans, couro, madeira, metal, pedra,
/// terra, grama, tijolo, concreto e ferrugem, feitas por código próprio (ruído periódico, sem imagem de ninguém e sem IA:
/// a licença é própria do projeto). O ruído repete exatamente no lado da textura, então ela emenda nas quatro bordas
/// (<see cref="Emenda"/> confere). Saem como um pacote em <c>tools/texture_packs/padrao</c> (a TIM do PS1 de 4 ou 8 bits e
/// o PNG para o PS2), que aparece no 📦 do Studio. É uma biblioteca da engine: num jogo, a textura só vai para o disco se
/// o usuário escolher e aprovar (regra 11), e tem de seguir a filosofia dele (regra 10).
/// </summary>
public static class TexturasPadrao
{
    public const string Id = "padrao";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static readonly IReadOnlyList<TexturaPadraoDef> Todas =
    [
        new("pd01", "pele clara", 64, 4),
        new("pd02", "pele média", 64, 4),
        new("pd03", "pele escura", 64, 4),
        new("pd04", "tecido (trama)", 64, 4),
        new("pd05", "jeans", 64, 4),
        new("pd06", "couro", 64, 4),
        new("pd07", "madeira", 128, 8),
        new("pd08", "metal escovado", 64, 4),
        new("pd09", "pedra", 128, 8),
        new("pd10", "terra", 64, 4),
        new("pd11", "grama", 64, 4),
        new("pd12", "tijolo", 128, 8),
        new("pd13", "concreto", 64, 4),
        new("pd14", "ferrugem", 64, 4),
    ];

    // ------------------------------------------------------------------ o ruído periódico

    private static float Hash(int x, int y, int semente)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + semente * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }

    /// <summary>Ruído de valor em (u, v) de 0 a 1, com <paramref name="celulas"/> células por lado, que repete na borda.</summary>
    private static float Valor(float u, float v, int celulas, int semente)
    {
        float x = u * celulas, y = v * celulas;
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        int M(int a) => ((a % celulas) + celulas) % celulas;
        float a00 = Hash(M(x0), M(y0), semente), a10 = Hash(M(x0 + 1), M(y0), semente);
        float a01 = Hash(M(x0), M(y0 + 1), semente), a11 = Hash(M(x0 + 1), M(y0 + 1), semente);
        return (a00 + (a10 - a00) * fx) + ((a01 + (a11 - a01) * fx) - (a00 + (a10 - a00) * fx)) * fy;
    }

    /// <summary>Soma de oitavas (cada uma com o dobro de células: todas repetem no mesmo lado).</summary>
    private static float Fbm(float u, float v, int celulas, int oitavas, int semente)
    {
        float s = 0, amp = 1, total = 0;
        for (int o = 0; o < oitavas; o++)
        {
            s += Valor(u, v, celulas << o, semente + o * 31) * amp;
            total += amp;
            amp *= 0.5f;
        }
        return s / total;
    }

    private static RgbaColor Mistura((int R, int G, int B) a, (int R, int G, int B) b, float t)
    {
        t = Math.Clamp(t, 0, 1);
        return new RgbaColor((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t), 255);
    }

    // ------------------------------------------------------------------ as texturas

    /// <summary>Os pixels de uma textura padrão (linha a linha, lado × lado).</summary>
    public static RgbaColor[] Gerar(TexturaPadraoDef d)
    {
        int n = d.Lado;
        var px = new RgbaColor[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = x / (float)n, v = y / (float)n;
                px[y * n + x] = Pixel(d.Nome, u, v);
            }
        return px;
    }

    private static RgbaColor Pixel(string nome, float u, float v)
    {
        const float Pi2 = MathF.PI * 2;
        switch (nome)
        {
            case "pd01": return Mistura((214, 170, 140), (232, 192, 160), Fbm(u, v, 4, 3, 1));
            case "pd02": return Mistura((166, 118, 84), (190, 140, 102), Fbm(u, v, 4, 3, 2));
            case "pd03": return Mistura((88, 58, 40), (112, 76, 54), Fbm(u, v, 4, 3, 3));
            case "pd04":
            {
                // a trama: fios em cruz (4 por lado em cada direção a cada 16 px de 64)
                float fu = MathF.Sin(u * Pi2 * 16), fv = MathF.Sin(v * Pi2 * 16);
                bool cima = ((int)MathF.Floor(u * 16) + (int)MathF.Floor(v * 16)) % 2 == 0;
                float t = 0.5f + 0.25f * (cima ? fu : fv) + 0.25f * Fbm(u, v, 8, 2, 4);
                return Mistura((92, 96, 110), (140, 146, 160), t);
            }
            case "pd05":
            {
                // a sarja do jeans: a diagonal que repete (16 voltas em u + v)
                float d = MathF.Sin((u + v) * Pi2 * 16);
                return Mistura((36, 56, 96), (82, 108, 150), 0.45f + 0.3f * d + 0.25f * Fbm(u, v, 8, 2, 5));
            }
            case "pd06": return Mistura((70, 42, 24), (120, 76, 44), MathF.Pow(Fbm(u, v, 6, 3, 6), 1.5f));
            case "pd07":
            {
                // os veios: as faixas ao longo de v, entortadas pelo ruído (4 veios por lado)
                float t = 0.5f + 0.5f * MathF.Sin((u * 4 + Fbm(u, v, 2, 3, 7) * 1.5f) * Pi2);
                return Mistura((96, 58, 30), (150, 98, 54), t * 0.8f + 0.2f * Fbm(u, v, 16, 2, 8));
            }
            case "pd08":
            {
                // escovado: o ruído esticado em u (64 células em v, 2 em u)
                float t = Valor(u, v, 2, 9) * 0.3f + Valor(v, u, 64, 10) * 0.7f;
                return Mistura((120, 124, 130), (176, 180, 186), t);
            }
            case "pd09": return Mistura((92, 90, 86), (150, 146, 138), Fbm(u, v, 4, 4, 11));
            case "pd10": return Mistura((74, 52, 34), (120, 90, 60), Fbm(u, v, 4, 4, 12));
            case "pd11": return Mistura((44, 82, 30), (96, 140, 52), Fbm(u, v, 8, 3, 13));
            case "pd12":
            {
                // 4 fileiras de 2 tijolos, a fileira de baixo meio tijolo para o lado; 1/16 de argamassa
                // as juntas ficam longe da borda (meia fileira e um quarto de tijolo para dentro): a borda é tijolo
                float fy = v * 4 + 0.5f, row = MathF.Floor(fy);
                float fx = u * 2 + 0.25f + (row % 2 == 0 ? 0 : 0.5f);
                bool argamassa = fy - row < 1 / 8f || fx - MathF.Floor(fx) < 1 / 16f;
                return argamassa ? Mistura((150, 146, 138), (176, 172, 164), Fbm(u, v, 16, 2, 14))
                    : Mistura((118, 52, 36), (164, 80, 54), Fbm(u, v, 8, 3, 15));
            }
            case "pd13": return Mistura((118, 118, 114), (156, 156, 150), Fbm(u, v, 8, 4, 16));
            case "pd14":
            {
                float t = Fbm(u, v, 4, 4, 17);
                return t > 0.55f ? Mistura((130, 60, 24), (170, 90, 36), (t - 0.55f) * 3) : Mistura((80, 70, 64), (120, 100, 84), t * 1.8f);
            }
            default: throw new ArgumentException("textura padrão desconhecida: " + nome);
        }
    }

    /// <summary>
    /// A emenda: a diferença média entre a última e a primeira coluna (e linha), dividida pela diferença média entre
    /// colunas vizinhas de dentro. Perto de 1 = a borda é igual ao miolo; uma textura que não emenda passa bem de 2.
    /// </summary>
    public static float Emenda(RgbaColor[] px, int lado)
    {
        float Dif(RgbaColor a, RgbaColor b) => (MathF.Abs(a.R - b.R) + MathF.Abs(a.G - b.G) + MathF.Abs(a.B - b.B)) / 3f;
        double borda = 0, dentro = 0;
        for (int i = 0; i < lado; i++)
        {
            borda += Dif(px[i * lado + lado - 1], px[i * lado]) + Dif(px[(lado - 1) * lado + i], px[i]);
            for (int k = 0; k + 1 < lado; k++) dentro += (Dif(px[i * lado + k], px[i * lado + k + 1]) + Dif(px[k * lado + i], px[(k + 1) * lado + i])) / (lado - 1);
        }
        return (float)(borda / Math.Max(1e-6, dentro));
    }

    /// <summary>
    /// Grava o pacote em <c>tools/texture_packs/padrao</c>: a TIM de cada textura (a paleta pelo compilador de TIM), o PNG
    /// para o PS2 (pasta png), o pacote.json e a licença.
    /// </summary>
    public static TexturePack GerarPacote(string repoRoot)
    {
        string dir = Path.Combine(TexturePacks.Root(repoRoot), Id);
        string pngDir = Path.Combine(dir, "png");
        Directory.CreateDirectory(pngDir);
        var lista = new List<PackTexture>();
        foreach (TexturaPadraoDef d in Todas)
        {
            RgbaColor[] px = Gerar(d);
            File.WriteAllBytes(Path.Combine(dir, TextureLibrary.Prefix + d.Nome + ".tim"),
                TimTextureCompiler.Compile(d.Lado, d.Lado, px, d.Bits == 8 ? TimBppMode.Bpp8 : TimBppMode.Bpp4));
            using (var bmp = new SKBitmap(d.Lado, d.Lado, SKColorType.Rgba8888, SKAlphaType.Opaque))
            {
                for (int i = 0; i < px.Length; i++) bmp.SetPixel(i % d.Lado, i / d.Lado, new SKColor(px[i].R, px[i].G, px[i].B));
                using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
                File.WriteAllBytes(Path.Combine(pngDir, d.Nome + ".png"), png.ToArray());
            }
            lista.Add(new PackTexture(d.Nome, d.Rotulo, "gerada (src/Ps1Engine.Core/Textures/TexturasPadrao.cs)", d.Lado, d.Lado, d.Bits));
        }
        File.WriteAllText(Path.Combine(dir, "LICENCA.txt"),
            "Texturas padrão do Studio: geradas por código próprio do projeto (src/Ps1Engine.Core/Textures/TexturasPadrao.cs),\n" +
            "por ruído periódico, sem imagem de terceiros e sem IA. Licença: a do próprio projeto.\n");
        var pack = new TexturePack(Id, "Padrão do Studio", "própria (gerada no projeto)", "Studio (código próprio)", "src/Ps1Engine.Core/Textures/TexturasPadrao.cs", lista);
        File.WriteAllText(Path.Combine(dir, TexturePacks.PackFile), JsonSerializer.Serialize(pack, Json));
        return pack;
    }

    /// <summary>O PNG de uma textura padrão (para o PS2), ou null se o pacote ainda não foi gerado.</summary>
    public static string? Png(string repoRoot, string nome)
    {
        string f = Path.Combine(TexturePacks.Root(repoRoot), Id, "png", nome + ".png");
        return File.Exists(f) ? f : null;
    }
}
