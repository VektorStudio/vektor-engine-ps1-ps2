using SkiaSharp;

namespace Ps1Engine.Core.Assets;

/// <summary>
/// Configuração editável de partículas flipbook 8×(32×32) estilo Epona / Ocarina of Time:
/// - Quadro 0: puff denso/opaco (para impactos fortes, saltos e colisões);
/// - Quadros 1..7: expansão suave e dissipação usada na poeira corrida (pula o quadro 0 por padrão).
/// </summary>
public sealed class PoeiraFxConfig
{
    public string PresetNome { get; set; } = "Poeira Epona (Quadros 1–7)";
    public int QuadroInicial { get; set; } = 1;
    public int QuadroFinal { get; set; } = 7;
    public float Fps { get; set; } = 12f;
    public float EscalaInicial { get; set; } = 0.65f;
    public float EscalaFinal { get; set; } = 1.45f;
    public float Opacidade { get; set; } = 0.85f;
    public byte[] Cor { get; set; } = [212, 196, 170];
    public bool ModoDebugMagenta { get; set; }

    public PoeiraFxConfig Clone() => new()
    {
        PresetNome = PresetNome,
        QuadroInicial = QuadroInicial,
        QuadroFinal = QuadroFinal,
        Fps = Fps,
        EscalaInicial = EscalaInicial,
        EscalaFinal = EscalaFinal,
        Opacidade = Opacidade,
        Cor = [.. Cor],
        ModoDebugMagenta = ModoDebugMagenta,
    };

    public static PoeiraFxConfig PresetEponaPoeira() => new()
    {
        PresetNome = "Poeira Epona (Quadros 1–7)",
        QuadroInicial = 1,
        QuadroFinal = 7,
        Fps = 12f,
        EscalaInicial = 0.70f,
        EscalaFinal = 1.55f,
        Opacidade = 0.85f,
        Cor = [212, 196, 170],
        ModoDebugMagenta = false,
    };

    public static PoeiraFxConfig PresetImpactoDenso() => new()
    {
        PresetNome = "Impacto Denso (Quadros 0–7)",
        QuadroInicial = 0,
        QuadroFinal = 7,
        Fps = 14f,
        EscalaInicial = 0.85f,
        EscalaFinal = 1.75f,
        Opacidade = 1.0f,
        Cor = [230, 220, 200],
        ModoDebugMagenta = false,
    };

    public static PoeiraFxConfig PresetFumaca() => new()
    {
        PresetNome = "Fumaça / Vapor",
        QuadroInicial = 0,
        QuadroFinal = 7,
        Fps = 9f,
        EscalaInicial = 0.75f,
        EscalaFinal = 2.0f,
        Opacidade = 0.78f,
        Cor = [190, 198, 210],
        ModoDebugMagenta = false,
    };

    public static PoeiraFxConfig PresetDebugMagenta() => new()
    {
        PresetNome = "Debug Magenta (igual vídeo)",
        QuadroInicial = 1,
        QuadroFinal = 7,
        Fps = 12f,
        EscalaInicial = 0.75f,
        EscalaFinal = 1.65f,
        Opacidade = 0.92f,
        Cor = [255, 42, 236],
        ModoDebugMagenta = true,
    };
}

/// <summary>
/// Gera a tira flipbook determinística de 8 texturas 32×32 (atlas 256×32) compatível com a VRAM do PS1.
/// </summary>
public static class Ps1PoeiraFlipbook
{
    public const int Quadros = 8;
    public const int TamanhoQuadro = 32;
    public const int AtlasLargura = Quadros * TamanhoQuadro; // 256 px
    public const int AtlasAltura = TamanhoQuadro;          // 32 px

    private static readonly Lazy<int[][]> CachedFrames = new(GerarQuadrosInterno);

    /// <summary>Retorna 8 quadros 32×32 ARGB (branco puro com alfa suave na borda, pronto para tintagem).</summary>
    public static int[][] GerarQuadros32x32() => CachedFrames.Value;

    private static int[][] GerarQuadrosInterno()
    {
        var frames = new int[Quadros][];
        // Lobes da nuvem (dx, dy, raio base) para formar puff orgânico estilo N64/PS1
        (float Cx, float Cy, float R, float W)[] lobes =
        [
            (-2.5f, -1.8f, 9.2f, 1.00f),
            ( 3.2f,  2.2f, 8.6f, 0.94f),
            (-1.2f,  3.0f, 7.6f, 0.80f),
            ( 2.8f, -2.8f, 6.8f, 0.72f),
        ];

        for (int f = 0; f < Quadros; f++)
        {
            var buf = new int[TamanhoQuadro * TamanhoQuadro];
            float t = f / (float)(Quadros - 1);
            // Quadro 0 é o mais compacto e denso; quadros 1..7 expandem e reduzem opacidade até dissipar
            float spread = 0.80f + t * 0.56f;
            float fade = f == 0 ? 1.00f : MathF.Max(0.14f, 0.84f * MathF.Pow(1f - t * 0.84f, 1.15f));
            float breakup = t * 0.52f;

            for (int y = 0; y < TamanhoQuadro; y++)
            {
                for (int x = 0; x < TamanhoQuadro; x++)
                {
                    float px = x - 15.5f;
                    float py = y - 15.5f;
                    float density = 0f;
                    for (int k = 0; k < lobes.Length; k++)
                    {
                        float jitterX = MathF.Sin((f * 1.7f) + k * 2.1f) * (1.2f + t * 2.4f);
                        float jitterY = MathF.Cos((f * 1.3f) + k * 1.9f) * (1.1f + t * 2.1f);
                        float lx = lobes[k].Cx * spread + jitterX;
                        float ly = lobes[k].Cy * spread + jitterY;
                        float rad = lobes[k].R * (0.92f + t * 0.34f);
                        float d2 = ((px - lx) * (px - lx) + (py - ly) * (py - ly)) / (rad * rad);
                        if (d2 < 1f)
                        {
                            float fall = 1f - d2;
                            density = MathF.Max(density, fall * fall * lobes[k].W);
                        }
                    }

                    // Micro-turbulência que fragmenta as bordas nos quadros 4..7
                    uint h = (uint)(((x + f * 5) * 374761393) ^ ((y + f * 3) * 668265263));
                    h = (h ^ (h >> 13)) * 1274126177u;
                    float grain = ((h >> 24) & 255) / 255f;
                    float sculpted = Math.Clamp(density - breakup * (0.35f + 0.55f * grain), 0f, 1f);
                    float aNorm = Math.Clamp(sculpted * fade, 0f, 1f);
                    byte a = (byte)Math.Clamp((int)MathF.Round(aNorm * 255f), 0, 255);
                    if (a < 6) continue;
                    byte shade = (byte)Math.Clamp((int)MathF.Round((205f + 50f * sculpted) * (1f - 0.18f * t)), 0, 255);
                    buf[y * TamanhoQuadro + x] = (a << 24) | (shade << 16) | (shade << 8) | shade;
                }
            }
            frames[f] = buf;
        }
        return frames;
    }

    /// <summary>Calcula a densidade média (alfa total) de um quadro 32×32 (usado em testes e diagnósticos).</summary>
    public static long SomaOpacidadeQuadro(int frameIndex)
    {
        int idx = Math.Clamp(frameIndex, 0, Quadros - 1);
        int[] px = GerarQuadros32x32()[idx];
        long sum = 0;
        for (int i = 0; i < px.Length; i++) sum += (px[i] >> 24) & 255;
        return sum;
    }

    /// <summary>
    /// Gera a imagem BGRA de prévia da tira dos 8 quadros 32×32 com barra magenta abaixo do quadro ativo
    /// (exatamente como no vídeo 3 da Epona) e marcação sutil caso o Quadro 0 esteja pulado.
    /// </summary>
    public static byte[] GerarTiraPreviewBgra(int quadroAtivo, int quadroInicial, byte r, byte g, byte b, out int outW, out int outH, int escala = 2)
    {
        escala = Math.Clamp(escala, 1, 4);
        int cell = TamanhoQuadro * escala;
        outW = Quadros * cell;
        outH = cell + 10; // faixa inferior para barra magenta indicadora
        byte[] bgra = new byte[outW * outH * 4];

        // Fundo escuro limpo (0xFF11111B)
        for (int i = 0; i < bgra.Length; i += 4)
        {
            bgra[i] = 0x1B; bgra[i + 1] = 0x11; bgra[i + 2] = 0x11; bgra[i + 3] = 0xFF;
        }

        int[][] frames = GerarQuadros32x32();
        for (int f = 0; f < Quadros; f++)
        {
            bool skipped = f < quadroInicial;
            int[] src = frames[f];
            int ox = f * cell;
            for (int y = 0; y < cell; y++)
            {
                int sy = y / escala;
                int dstRow = y * outW;
                int srcRow = sy * TamanhoQuadro;
                for (int x = 0; x < cell; x++)
                {
                    int c = src[srcRow + (x / escala)];
                    int a = (c >> 24) & 255;
                    if (a == 0) continue;
                    if (skipped) a = a * 2 / 5; // quadro 0 pulado fica atenuado na prévia
                    byte lum = (byte)((c >> 16) & 255);
                    byte fr = (byte)(r * lum / 255);
                    byte fg = (byte)(g * lum / 255);
                    byte fb = (byte)(b * lum / 255);
                    int di = (dstRow + ox + x) * 4;
                    bgra[di] = (byte)((bgra[di] * (255 - a) + fb * a) / 255);
                    bgra[di + 1] = (byte)((bgra[di + 1] * (255 - a) + fg * a) / 255);
                    bgra[di + 2] = (byte)((bgra[di + 2] * (255 - a) + fr * a) / 255);
                }
            }

            // Barra magenta embaixo do quadro ativo (igual ao vídeo da Epona!)
            if (f == Math.Clamp(quadroAtivo, 0, Quadros - 1))
            {
                for (int y = cell + 2; y < outH - 2; y++)
                {
                    int row = y * outW;
                    for (int x = ox + 4; x < ox + cell - 4; x++)
                    {
                        int di = (row + x) * 4;
                        bgra[di] = 240; bgra[di + 1] = 20; bgra[di + 2] = 255; bgra[di + 3] = 255;
                    }
                }
            }
            else if (skipped)
            {
                // Pequena marca vermelha/cinza indicando quadro pulado
                for (int y = cell + 4; y < outH - 3; y++)
                {
                    int row = y * outW;
                    for (int x = ox + 12; x < ox + cell - 12; x++)
                    {
                        int di = (row + x) * 4;
                        bgra[di] = 75; bgra[di + 1] = 65; bgra[di + 2] = 180; bgra[di + 3] = 255;
                    }
                }
            }
        }
        return bgra;
    }

    /// <summary>Exporta a tira 256×32 (8 quadros 32×32) como PNG RGBA.</summary>
    public static void SalvarAtlasPng(string path, byte r = 255, byte g = 255, byte b = 255)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        int[][] frames = GerarQuadros32x32();
        using var bmp = new SKBitmap(AtlasLargura, AtlasAltura, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (int f = 0; f < Quadros; f++)
        {
            int ox = f * TamanhoQuadro;
            int[] src = frames[f];
            for (int y = 0; y < TamanhoQuadro; y++)
            {
                for (int x = 0; x < TamanhoQuadro; x++)
                {
                    int c = src[y * TamanhoQuadro + x];
                    byte a = (byte)((c >> 24) & 255);
                    byte lum = (byte)((c >> 16) & 255);
                    bmp.SetPixel(ox + x, y, new SKColor((byte)(r * lum / 255), (byte)(g * lum / 255), (byte)(b * lum / 255), a));
                }
            }
        }
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
        using var fs = File.Create(path);
        data.SaveTo(fs);
    }
}
