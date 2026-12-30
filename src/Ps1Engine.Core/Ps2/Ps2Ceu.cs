using System.Text;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Sprites;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// HE8 (22/11/2026), o céu da sala do PS2 (<c>engines/ps2/modelo3d/src/ceu.h</c>): 6 imagens quadradas viram o
/// <c>.CEU</c> v1, cada face no lado pedido (32, 64 ou 128 px) e em 256 cores (a paleta de cada face pelo
/// <see cref="Ps2Fundo.Reduzir256"/>). A ordem e o sentido das faces: <see cref="Faces"/>; cada imagem é a vista de
/// dentro do cubo (a frente é o que o jogador vê com o yaw 0, olhando para -Z).
/// </summary>
public static class Ps2Ceu
{
    /// <summary>Os nomes das faces na ordem do arquivo (os arquivos de entrada: frente.png, tras.png, ...).</summary>
    public static readonly string[] Faces = ["frente", "tras", "direita", "esquerda", "cima", "baixo"];

    public const int Cabecalho = 16, BytesPaleta = 1024;

    public static int Tamanho(int lado) => Cabecalho + Faces.Length * (BytesPaleta + lado * lado);

    /// <summary>Uma imagem do disco esticada para lado × lado (o filtro alto do Skia), sem o alfa (sobre o preto).</summary>
    public static ImagemRgba Abrir(string arquivo, int lado)
    {
        using SkiaSharp.SKBitmap src = SkiaSharp.SKBitmap.Decode(arquivo) ?? throw new InvalidDataException($"{Path.GetFileName(arquivo)} não abre como imagem");
        using var dst = new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(lado, lado, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Premul));
        using (var tela = new SkiaSharp.SKCanvas(dst))
        using (var tinta = new SkiaSharp.SKPaint { FilterQuality = SkiaSharp.SKFilterQuality.High, IsAntialias = true })
        {
            tela.Clear(SkiaSharp.SKColors.Black);
            tela.DrawBitmap(src, new SkiaSharp.SKRect(0, 0, src.Width, src.Height), new SkiaSharp.SKRect(0, 0, lado, lado), tinta);
        }
        return new ImagemRgba(lado, lado, [.. dst.Pixels.Select(c => new RgbaColor(c.Red, c.Green, c.Blue, 255))]);
    }

    /// <summary>O .CEU v1 das 6 imagens (na ordem de <see cref="Faces"/>, todas lado × lado).</summary>
    public static byte[] Bytes(IReadOnlyList<ImagemRgba> faces, int lado)
    {
        if (lado is not (32 or 64 or 128)) throw new ArgumentException($"o lado do céu é 32, 64 ou 128 (veio {lado})");
        if (faces.Count != Faces.Length) throw new ArgumentException($"o céu tem {Faces.Length} faces (vieram {faces.Count})");
        using var ms = new MemoryStream(Tamanho(lado));
        using (var w = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true))
        {
            w.Write(Encoding.ASCII.GetBytes("CEU1"));
            w.Write((ushort)lado);
            w.Write((ushort)0);
            w.Write((uint)Faces.Length);
            w.Write(0u);
            foreach (ImagemRgba im in faces)
            {
                if (im.Largura != lado || im.Altura != lado) throw new ArgumentException($"face de {im.Largura}x{im.Altura} (esperado {lado}x{lado})");
                var (paleta, indices, _) = Ps2Fundo.Reduzir256(im);
                foreach (uint c in paleta) w.Write(c);
                w.Write(indices);
            }
        }
        return ms.ToArray();
    }

    /// <summary>
    /// Os 6 arquivos <c>frente.png</c> ... <c>baixo.png</c> da pasta viram o .CEU em <paramref name="saida"/>.
    /// Devolve o tamanho gravado.
    /// </summary>
    public static int Converter(string pasta, string saida, int lado)
    {
        var faces = new List<ImagemRgba>();
        foreach (string f in Faces)
        {
            string? arq = Directory.EnumerateFiles(pasta, f + ".*").FirstOrDefault(a => a.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                || a.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || a.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase));
            if (arq == null) throw new FileNotFoundException($"falta a face \"{f}\" (frente, tras, direita, esquerda, cima e baixo em .png ou .jpg) em {pasta}");
            faces.Add(Abrir(arq, lado));
        }
        byte[] b = Bytes(faces, lado);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(saida))!);
        File.WriteAllBytes(saida, b);
        return b.Length;
    }

    /// <summary>Confere um .CEU: o lado, ou o motivo de não valer.</summary>
    public static (int Lado, string? Erro) Conferir(byte[] b)
    {
        if (b.Length < Cabecalho || Encoding.ASCII.GetString(b, 0, 4) != "CEU1") return (0, "não é um .CEU v1");
        int lado = b[4] | b[5] << 8;
        if (lado is not (32 or 64 or 128) || BitConverter.ToUInt32(b, 8) != Faces.Length) return (lado, $"lado {lado} ou faces {BitConverter.ToUInt32(b, 8)} fora do formato");
        return b.Length == Tamanho(lado) ? (lado, null) : (lado, $"{b.Length} bytes (esperado {Tamanho(lado)})");
    }
}
