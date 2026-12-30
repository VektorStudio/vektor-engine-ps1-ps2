using System.Buffers.Binary;
using Ps1Engine.Core.Assets.Textures;

namespace Ps1Engine.Core.Textures;

/// <summary>
/// Textura escolhida para um objeto: nome na biblioteca do projeto, a cada quantos metros ela se repete e a variante de
/// paleta (B3: 0 = a original; 1, 2... = as variantes do variantes.json, como "sujo" ou "sangue", na mesma imagem) e a
/// faixa de acabamento (B4: 0 = a textura inteira; 1, 2... = as faixas do faixas.json, como o rodapé ou o batente).
/// </summary>
public sealed record ObjectTexture(string Name, float TileMeters = 1f, int Variante = 0, int Faixa = 0)
{
    public const float MinTile = 0.1f, MaxTile = 16f;
}

/// <summary>Uma textura da biblioteca: tamanho em pixels, bits por pixel e as cores (0xAARRGGBB; alfa 0 = transparente).</summary>
public sealed record TextureEntry(string Name, string Path, int Width, int Height, int Bpp, int[] Argb);

/// <summary>
/// Biblioteca de texturas do projeto: <c>assets/textures/tex_&lt;nome&gt;.tim</c> (TIM de 4 ou 8 bits com paleta). Vai
/// para o CD e para a VRAM como as outras TIM (alocador do projeto). Na primeira vez a engine gera texturas simples de
/// exemplo (64×64, 16 cores); o usuário importa as suas (PNG/BMP) e troca a textura de cada objeto no Viewport.
/// <para>No PS1 a cor 0x0000 da paleta é transparente; as texturas geradas não a usam.</para>
/// </summary>
public static class TextureLibrary
{
    public const string Prefix = "tex_";
    public const int MaxSize = 256;

    public static string Folder(string projectDir) => System.IO.Path.Combine(projectDir, "assets", "textures");

    public static string PathFor(string projectDir, string name) => System.IO.Path.Combine(Folder(projectDir), Prefix + name + ".tim");

    /// <summary>Nome válido: letras minúsculas sem acento, números e _ (vira o nome 8.3 do CD).</summary>
    public static bool ValidName(string name) =>
        name.Length is > 0 and <= 4 && name.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_');

    /// <summary>Lê as texturas da biblioteca (as TIM com prefixo tex_), em ordem de nome.</summary>
    public static List<TextureEntry> Scan(string projectDir)
    {
        var list = new List<TextureEntry>();
        string dir = Folder(projectDir);
        if (!Directory.Exists(dir)) return list;
        foreach (string f in Directory.GetFiles(dir, Prefix + "*.tim").OrderBy(x => x, StringComparer.Ordinal))
        {
            try
            {
                var (w, h, bpp, argb) = Decode(File.ReadAllBytes(f));
                list.Add(new TextureEntry(System.IO.Path.GetFileNameWithoutExtension(f)[Prefix.Length..], f, w, h, bpp, argb));
            }
            catch (InvalidDataException)
            {
                // TIM inválida: o validador de assets acusa no build
                list.Add(new TextureEntry(System.IO.Path.GetFileNameWithoutExtension(f)[Prefix.Length..], f, 0, 0, 0, []));
            }
        }
        return list;
    }

    /// <summary>Decodifica uma TIM de 4, 8, 16 ou 24 bits em pixels 0xAARRGGBB (cor 0x0000 = transparente).</summary>
    public static (int Width, int Height, int Bpp, int[] Argb) Decode(ReadOnlySpan<byte> tim)
    {
        var (b, wUnits, hh, _, _) = VramAllocator.ReadTimGeometry(tim);
        if (b is 16 or 24)
        {
            int off = 8 + ((BinaryPrimitives.ReadUInt32LittleEndian(tim[4..]) & 8) != 0 ? (int)BinaryPrimitives.ReadUInt32LittleEndian(tim[8..]) : 0);
            ReadOnlySpan<byte> d = tim[(off + 12)..];
            int ww = b == 16 ? wUnits : wUnits * 2 / 3, stride = wUnits * 2;
            var px = new int[ww * hh];
            for (int y = 0; y < hh; y++)
                for (int x = 0; x < ww; x++)
                    px[y * ww + x] = b == 16
                        ? Argb(BinaryPrimitives.ReadUInt16LittleEndian(d[(y * stride + x * 2)..]))
                        : unchecked((int)0xFF000000) | d[y * stride + x * 3] << 16 | d[y * stride + x * 3 + 1] << 8 | d[y * stride + x * 3 + 2];
            return (ww, hh, b, px);
        }
        var (w, h, bpp, clut, indices) = DecodeIndexed(tim);
        var argb = new int[w * h];
        for (int i = 0; i < argb.Length; i++) argb[i] = Argb(indices[i] < clut.Length ? clut[indices[i]] : (ushort)0);
        return (w, h, bpp, argb);
    }

    /// <summary>Uma TIM de 4 ou 8 bits como ela é: a paleta (BGR555) e o índice de cada pixel.</summary>
    public static (int Width, int Height, int Bpp, ushort[] Clut, byte[] Indices) DecodeIndexed(ReadOnlySpan<byte> tim)
    {
        var (bpp, wUnits, h, cw, ch) = VramAllocator.ReadTimGeometry(tim);
        if (bpp is not (4 or 8) || cw == 0) throw new InvalidDataException("Só TIM de 4 ou 8 bits com paleta.");
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(tim[4..]);
        int off = 8;
        var clut = new ushort[cw * ch];
        for (int i = 0; i < clut.Length; i++) clut[i] = BinaryPrimitives.ReadUInt16LittleEndian(tim[(off + 12 + i * 2)..]);
        if ((flags & 8) != 0) off += (int)BinaryPrimitives.ReadUInt32LittleEndian(tim[off..]);
        int w = wUnits * (16 / bpp);
        ReadOnlySpan<byte> data = tim[(off + 12)..];
        var indices = new byte[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                indices[y * w + x] = (byte)(bpp == 4 ? (data[y * wUnits * 2 + x / 2] >> ((x & 1) * 4)) & 15 : data[y * wUnits * 2 + x]);
            }
        }
        return (w, h, bpp, clut, indices);
    }

    /// <summary>Uma cor BGR555 do PS1 em 0xAARRGGBB (0x0000 = transparente; o bit STP não muda a cor).</summary>
    public static int Argb(ushort c) =>
        c == 0 ? 0 : unchecked((int)0xFF000000) | ((c & 31) * 255 / 31 << 16) | (((c >> 5) & 31) * 255 / 31 << 8) | ((c >> 10) & 31) * 255 / 31;

    /// <summary>Confere tamanho de uma imagem para virar textura (devolve o problema ou null).</summary>
    public static string? CheckSize(int w, int h) =>
        w < 8 || h < 8 || w > MaxSize || h > MaxSize ? $"A textura deve ter de 8 a {MaxSize} pixels de lado (tem {w}×{h})."
        : w % 4 != 0 ? "A largura deve ser múltipla de 4 pixels." : null;

    /// <summary>Grava uma imagem como textura da biblioteca (4 bits = 16 cores, 8 bits = 256 cores). O dithering de
    /// Floyd–Steinberg é o padrão (B2: o degradê da foto ou da IA sem degraus); a imagem que já cabe na paleta sai igual.</summary>
    public static string Save(string projectDir, string name, int w, int h, RgbaColor[] pixels, bool eightBit,
                              TimDither dither = TimDither.FloydSteinberg)
    {
        if (!ValidName(name)) throw new ArgumentException("Nome da textura: até 4 letras minúsculas, números ou _ (vira o nome do CD).", nameof(name));
        if (CheckSize(w, h) is { } p) throw new ArgumentException(p, nameof(w));
        Directory.CreateDirectory(Folder(projectDir));
        string path = PathFor(projectDir, name);
        File.WriteAllBytes(path, TimTextureCompiler.Compile(w, h, pixels, eightBit ? TimBppMode.Bpp8 : TimBppMode.Bpp4, dither));
        return path;
    }

    // ---------------------------------------------------------------- texturas de exemplo

    /// <summary>Texturas de exemplo (nome, descrição).</summary>
    public static readonly (string Name, string Label)[] Defaults =
    [
        ("tijo", "Tijolo"), ("made", "Madeira"), ("pedr", "Pedra"), ("ladr", "Ladrilho"),
        ("conc", "Concreto"), ("meta", "Metal"), ("gram", "Grama"), ("terr", "Terra"),
    ];

    /// <summary>
    /// Gera as texturas de exemplo quando a biblioteca está vazia (projeto novo). Se o usuário apagar uma, ela não volta
    /// sozinha. Devolve quantas criou.
    /// </summary>
    public static int EnsureDefaults(string projectDir)
    {
        if (Scan(projectDir).Count > 0) return 0;
        int n = 0;
        foreach (var (name, _) in Defaults)
        {
            if (File.Exists(PathFor(projectDir, name))) continue;
            Save(projectDir, name, 64, 64, Generate(name), eightBit: false);
            n++;
        }
        return n;
    }

    /// <summary>Pixels 64×64 de uma textura de exemplo (padrão simples, poucas cores).</summary>
    public static RgbaColor[] Generate(string name)
    {
        const int S = 64;
        var px = new RgbaColor[S * S];
        uint seed = 2166136261;
        foreach (char ch in name) seed = (seed ^ ch) * 16777619;
        // ruído determinístico por pixel (0..1)
        float Noise(int x, int y)
        {
            uint h = (uint)(x * 374761393 + y * 668265263) ^ seed;
            h = (h ^ (h >> 13)) * 1274126177;
            return (h ^ (h >> 16)) % 1000 / 1000f;
        }
        RgbaColor C(int r, int g, int b, float k)
        {
            k = Math.Clamp(k, 0.4f, 1.3f);
            return new RgbaColor((byte)Math.Clamp(r * k, 8, 255), (byte)Math.Clamp(g * k, 8, 255), (byte)Math.Clamp(b * k, 8, 255));
        }
        for (int y = 0; y < S; y++)
        {
            for (int x = 0; x < S; x++)
            {
                float n = Noise(x, y), q = MathF.Round(n * 3) / 3f; // poucos tons (cabe em 16 cores)
                RgbaColor c = name switch
                {
                    // tijolos 16×8 com junta clara, fileiras desencontradas
                    "tijo" => (y % 8 == 0 || (x + (y / 8 % 2) * 8) % 16 == 0) ? C(170, 165, 150, 0.9f + q * 0.1f) : C(150, 60, 40, 0.8f + q * 0.3f),
                    // tábuas verticais de 16 px com veios
                    "made" => x % 16 == 0 ? C(60, 35, 20, 1) : C(140, 90, 50, 0.85f + 0.15f * MathF.Sin((y + (x / 16) * 13) * 0.4f) + q * 0.1f),
                    // pedras irregulares (células) com rejunte escuro
                    "pedr" => Cell(x, y) ? C(70, 70, 75, 1) : C(120, 118, 115, 0.8f + q * 0.35f),
                    // ladrilho 32×32 xadrez com rejunte
                    "ladr" => (x % 32 == 0 || y % 32 == 0) ? C(90, 90, 90, 1) : ((x / 32 + y / 32) % 2 == 0 ? C(200, 195, 185, 0.95f + q * 0.05f) : C(120, 60, 50, 0.95f + q * 0.05f)),
                    "conc" => C(140, 140, 135, 0.8f + q * 0.3f),
                    // chapas 32×32 com rebites nos cantos
                    "meta" => (x % 32 == 0 || y % 32 == 0) ? C(50, 55, 60, 1) : ((x % 32 is 3 or 28) && (y % 32 is 3 or 28)) ? C(200, 205, 210, 1) : C(110, 118, 125, 0.85f + q * 0.15f),
                    "gram" => C(60, 130, 50, 0.7f + q * 0.5f),
                    "terr" => C(110, 80, 50, 0.7f + q * 0.45f),
                    _ => C(128, 128, 128, 1),
                };
                px[y * S + x] = c;
            }
        }
        return px;

        // borda de "pedra": distância à grade irregular de centros
        bool Cell(int x, int y)
        {
            float best = 1e9f, second = 1e9f;
            for (int cy = -1; cy <= 4; cy++)
            {
                for (int cx = -1; cx <= 4; cx++)
                {
                    float px0 = cx * 16 + 4 + Noise(cx & 3, cy & 3) * 8, py0 = cy * 16 + 4 + Noise((cy & 3) + 7, (cx & 3) + 3) * 8;
                    float dx = Math.Abs(x - px0), dy = Math.Abs(y - py0);
                    dx = Math.Min(dx, 64 - dx);
                    dy = Math.Min(dy, 64 - dy);
                    float d = dx * dx + dy * dy;
                    if (d < best)
                    {
                        second = best;
                        best = d;
                    }
                    else if (d < second)
                    {
                        second = d;
                    }
                }
            }
            return MathF.Sqrt(second) - MathF.Sqrt(best) < 1.6f;
        }
    }
}
