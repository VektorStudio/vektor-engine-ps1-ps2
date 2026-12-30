using Ps1Engine.Core.Textures;
using Ps1Engine.Core.Video;

namespace Ps1Engine.Core.World;

/// <summary>
/// A imagem da abertura do estúdio (Game Director, submódulo 1): uma TIM de 16 bits de até 320x240 em assets/splash, que
/// o jogo lê do CD e copia direto para a tela (LoadImage), sem passar pela VRAM das texturas. O Studio converte a
/// imagem escolhida (PNG/BMP/JPG) para cá; "gerado:logo" é o logo da Vektor Studios, feito pelo próprio Studio.
/// </summary>
public static class SplashImage
{
    public const int MaxWidth = 320, MaxHeight = 240;
    public const string Folder = "assets/splash";
    public const string GeneratedLogo = "gerado:logo";

    /// <summary>TIM de 16 bits (BGR555, sem paleta) com os pixels RGB de 24 bits dados (de cima para baixo).</summary>
    public static byte[] Tim16(int width, int height, byte[] rgb)
    {
        if (width < 1 || height < 1 || width > MaxWidth || height > MaxHeight) throw new ArgumentOutOfRangeException(nameof(width), $"{width}x{height}: a imagem da abertura vai até {MaxWidth}x{MaxHeight}");
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(0x10);                      // id da TIM
        w.Write(2);                         // 16 bits, sem paleta
        w.Write(12 + width * height * 2);   // tamanho do bloco de pixels
        w.Write((short)0);                  // x, y na VRAM: o jogo põe no meio da tela, não usa estes
        w.Write((short)0);
        w.Write((short)width);
        w.Write((short)height);
        for (int i = 0; i < width * height; i++)
        {
            int r = rgb[i * 3] >> 3, g = rgb[i * 3 + 1] >> 3, b = rgb[i * 3 + 2] >> 3;
            ushort c = (ushort)(r | (g << 5) | (b << 10));
            if (c == 0) c = 0x8000; // preto puro com o bit STP: não some como transparente em nenhum modo
            w.Write(c);
        }
        return ms.ToArray();
    }

    /// <summary>Grava o logo gerado (o último quadro da abertura da Vektor Studios) e devolve o caminho relativo ao projeto.</summary>
    public static string WriteGeneratedLogo(string projectDir)
    {
        RgbFrame f = VideoGenerator.Frame("cartela", VideoGenerator.FrameCount("cartela") - 1);
        string rel = Folder + "/logo.tim";
        string p = Path.Combine(projectDir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllBytes(p, Tim16(f.Width, f.Height, f.Pixels));
        return rel;
    }

    /// <summary>O arquivo da imagem dentro do projeto ("gerado:logo" é gravado em assets/splash/logo.tim).</summary>
    public static string Resolve(string projectDir, string splashImage) =>
        splashImage == GeneratedLogo ? WriteGeneratedLogo(projectDir) : splashImage;

    /// <summary>Caminho do CD da imagem (\ASSETS\SPLASH\NOME.TIM;1, como o AssetCdStager copia).</summary>
    public static string CdPath(string relative) =>
        $"\\ASSETS\\SPLASH\\{Assets.AssetCdStager.ToIsoBase(Path.GetFileNameWithoutExtension(relative))}.TIM;1";

    /// <summary>A cor média (8x8) do centro da imagem, como o jogo a lê da tela (5 bits por cor → 0..255).</summary>
    public static (byte R, byte G, byte B)? CenterColor(byte[] tim)
    {
        if (tim.Length < 20 || BitConverter.ToInt32(tim, 0) != 0x10 || (BitConverter.ToInt32(tim, 4) & 7) != 2) return null;
        int w = BitConverter.ToInt16(tim, 16), h = BitConverter.ToInt16(tim, 18);
        if (tim.Length < 20 + w * h * 2) return null;
        int sr = 0, sg = 0, sb = 0;
        for (int y = h / 2 - 4; y < h / 2 + 4; y++)
        {
            for (int x = w / 2 - 4; x < w / 2 + 4; x++)
            {
                ushort c = BitConverter.ToUInt16(tim, 20 + (y * w + x) * 2);
                sr += c & 31;
                sg += (c >> 5) & 31;
                sb += (c >> 10) & 31;
            }
        }
        return ((byte)(sr * 255 / (31 * 64)), (byte)(sg * 255 / (31 * 64)), (byte)(sb * 255 / (31 * 64)));
    }
}
