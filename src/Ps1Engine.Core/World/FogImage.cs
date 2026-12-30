using System.Buffers.Binary;
using System.Text.Json.Serialization;

namespace Ps1Engine.Core.World;

/// <summary>Como a camada de neblina se mistura com a cena (o código ABR do GPU: B = fundo, F = textura).</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FogImageBlend : byte
{
    /// <summary>B/2 + F/2: neblina translúcida.</summary>
    Meia = 0,

    /// <summary>B + F: fumaça iluminada, clareia.</summary>
    Soma = 1,

    /// <summary>B − F: escuridão, sombras que passam.</summary>
    Subtrai = 2,

    /// <summary>B + F/4: névoa leve.</summary>
    Quarto = 3,
}

/// <summary>Item 61d: uma camada a mais da neblina em imagem (a mesma textura, outra mistura, cor e vento).</summary>
public sealed class WorldFogLayerDef
{
    public FogImageBlend Blend { get; set; } = FogImageBlend.Quarto;
    public int[] Color { get; set; } = [100, 100, 110];
    public float SpeedU { get; set; } = 4;
    public float SpeedV { get; set; } = 1;
}

/// <summary>
/// Neblina em imagem de uma sala (rooms.json → fogImage): uma camada de textura repetida pela tela, semitransparente e
/// andando com o vento (o fog_layer.c do jogo: texture window + UV que desliza a cada quadro). A textura é gerada pelo
/// Studio (<see cref="FogTexture"/>) com o bit de semitransparência ligado.
/// </summary>
public sealed class WorldFogImageDef
{
    public bool Enabled { get; set; }

    public FogImageBlend Blend { get; set; } = FogImageBlend.Quarto;

    /// <summary>Cor que modula a textura (128 = a cor da textura).</summary>
    public int[] Color { get; set; } = [128, 128, 128];

    /// <summary>Vento: texels por segundo em U e V (a textura tem 64).</summary>
    public float SpeedU { get; set; } = 8;

    public float SpeedV { get; set; } = 2;

    /// <summary>O máximo de camadas extras (item 61d): com a de cima, até 3 na tela.</summary>
    public const int MaxExtras = 2;

    /// <summary>
    /// Item 61d: até 2 camadas a mais com a mesma textura, cada uma com a sua mistura, cor e vento (a de trás devagar, a
    /// da frente mais rápida: a névoa ganha fundo). null ou vazio = só a camada de cima.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<WorldFogLayerDef>? Camadas { get; set; }

    public WorldFogImageDef Clone() => new()
    {
        Enabled = Enabled, Blend = Blend, Color = [.. Color], SpeedU = SpeedU, SpeedV = SpeedV,
        Camadas = Camadas?.Select(c => new WorldFogLayerDef { Blend = c.Blend, Color = [.. c.Color], SpeedU = c.SpeedU, SpeedV = c.SpeedV }).ToList(),
    };

    public List<string> Validate()
    {
        var p = new List<string>();
        if (Color is not { Length: 3 } || Color.Any(c => c is < 0 or > 255)) p.Add("neblina em imagem: cor com 3 valores de 0 a 255");
        if (!float.IsFinite(SpeedU) || !float.IsFinite(SpeedV) || Math.Abs(SpeedU) > 120 || Math.Abs(SpeedV) > 120)
        {
            p.Add("neblina em imagem: vento de −120 a 120 texels por segundo");
        }
        if (Camadas is { Count: > MaxExtras }) p.Add($"neblina em imagem: até {MaxExtras} camadas a mais (3 na tela)");
        foreach (WorldFogLayerDef c in Camadas ?? [])
        {
            if (c.Color is not { Length: 3 } || c.Color.Any(v => v is < 0 or > 255)) p.Add("neblina em imagem: camada com a cor de 3 valores de 0 a 255");
            if (!float.IsFinite(c.SpeedU) || !float.IsFinite(c.SpeedV) || Math.Abs(c.SpeedU) > 120 || Math.Abs(c.SpeedV) > 120)
                p.Add("neblina em imagem: camada com o vento de −120 a 120 texels por segundo");
        }
        return p;
    }

    /// <summary>Velocidade por quadro de vídeo (60/s) em texels Q12 (o speed_u_q12 do FogLayer).</summary>
    public static short PerFrameQ12(float texelsPerSecond) => (short)Math.Clamp((int)MathF.Round(texelsPerSecond * 4096 / 60), short.MinValue, short.MaxValue);
}

/// <summary>
/// A textura da neblina em imagem: 64x64, 4 bits, ruído suave que se repete sem emenda (as bordas casam). A paleta tem
/// a cor 0 transparente (0000h) e as outras 15 em tons de cinza com o bit 15 (STP) ligado — no PS1, a semitransparência
/// de uma primitiva com textura só vale nos texels com STP (psx-spx, "GPU Texture"). Vai para a biblioteca do projeto
/// como <c>assets/textures/tex_nevo.tim</c> quando alguma sala usa a neblina em imagem.
/// </summary>
public static class FogTexture
{
    public const string Name = "nevo";
    public const int Size = 64;

    /// <summary>A paleta: 0 transparente, 1..15 cinza crescente com STP.</summary>
    public static ushort[] Clut()
    {
        var c = new ushort[16];
        for (int i = 1; i < 16; i++)
        {
            int g = 4 + i * 27 / 15; // 5 bits: de 5 a 31
            c[i] = (ushort)(0x8000 | g | g << 5 | g << 10);
        }
        return c;
    }

    /// <summary>Os índices (0..15) do ruído: soma de 3 oitavas de ruído de valor em grade periódica, interpolado suave.</summary>
    public static byte[] Indices()
    {
        var idx = new byte[Size * Size];
        static double Hash(int x, int y, int s)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + s * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535.0;
        }
        double Noise(double x, double y, int period, int seed)
        {
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            double fx = x - x0, fy = y - y0;
            double S(double t) => t * t * (3 - 2 * t);
            double V(int i, int j) => Hash(((i % period) + period) % period, ((j % period) + period) % period, seed);
            double a = V(x0, y0), b = V(x0 + 1, y0), c = V(x0, y0 + 1), d = V(x0 + 1, y0 + 1);
            return a + (b - a) * S(fx) + (c - a) * S(fy) + (a - b - c + d) * S(fx) * S(fy);
        }
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                double v = 0, amp = 0.55, total = 0;
                int cells = 4;
                for (int o = 0; o < 3; o++, cells *= 2, amp *= 0.5)
                {
                    v += amp * Noise(x * cells / (double)Size, y * cells / (double)Size, cells, 7 + o);
                    total += amp;
                }
                v /= total;
                // fiapos: abaixo de 0,35 é buraco (transparente); acima, de 1 a 15
                int i = v < 0.35 ? 0 : 1 + (int)Math.Min(14, (v - 0.35) / 0.65 * 15);
                idx[y * Size + x] = (byte)i;
            }
        }
        return idx;
    }

    /// <summary>A TIM (4 bits com CLUT); a posição na VRAM é a do alocador (o estágio do CD regrava).</summary>
    public static byte[] Tim()
    {
        byte[] idx = Indices();
        ushort[] clut = Clut();
        int clutBlock = 12 + 16 * 2, imgBlock = 12 + Size * Size / 2;
        var t = new byte[8 + clutBlock + imgBlock];
        BinaryPrimitives.WriteUInt32LittleEndian(t, 0x10);
        BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(4), 0x08); // 4 bits + CLUT
        int o = 8;
        BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(o), (uint)clutBlock);
        BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(o + 4), 0);
        BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(o + 6), 480);
        BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(o + 8), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(o + 10), 1);
        for (int i = 0; i < 16; i++) BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(o + 12 + i * 2), clut[i]);
        o += clutBlock;
        BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(o), (uint)imgBlock);
        BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(o + 4), 320);
        BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(o + 6), 0);
        BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(o + 8), Size / 4);
        BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(o + 10), Size);
        for (int i = 0; i < Size * Size / 2; i++) t[o + 12 + i] = (byte)(idx[i * 2] | idx[i * 2 + 1] << 4);
        return t;
    }

    /// <summary>Grava a TIM na biblioteca se não existe ou mudou. Devolve true se gravou.</summary>
    public static bool Ensure(string projectDir)
    {
        string p = Textures.TextureLibrary.PathFor(projectDir, Name);
        byte[] tim = Tim();
        if (File.Exists(p) && File.ReadAllBytes(p).AsSpan().SequenceEqual(tim)) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllBytes(p, tim);
        return true;
    }
}
