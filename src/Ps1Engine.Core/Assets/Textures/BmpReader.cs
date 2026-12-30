using System.Buffers.Binary;
using System.Globalization;

namespace Ps1Engine.Core.Assets.Textures;

/// <summary>
/// Leitor de BMP sem compressão (BI_RGB, 24 ou 32 bits por pixel, de baixo para cima ou de cima para baixo).
/// Formatos não suportados geram <see cref="InvalidDataException"/> com o motivo.
/// </summary>
public static class BmpReader
{
    public static (int Width, int Height, RgbaColor[] Pixels) Read(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Decode(File.ReadAllBytes(path));
    }

    public static (int Width, int Height, RgbaColor[] Pixels) Decode(ReadOnlySpan<byte> d)
    {
        if (d.Length < 54 || d[0] != (byte)'B' || d[1] != (byte)'M')
        {
            throw new InvalidDataException("Não é um arquivo BMP (assinatura 'BM' ausente).");
        }
        int dataOffset = BinaryPrimitives.ReadInt32LittleEndian(d[10..]);
        int width = BinaryPrimitives.ReadInt32LittleEndian(d[18..]);
        int rawHeight = BinaryPrimitives.ReadInt32LittleEndian(d[22..]);
        int bpp = BinaryPrimitives.ReadUInt16LittleEndian(d[28..]);
        int compression = BinaryPrimitives.ReadInt32LittleEndian(d[30..]);
        if (compression != 0 && !(compression == 3 && bpp == 32))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"BMP comprimido (tipo {compression}) não suportado."));
        }
        if (bpp != 24 && bpp != 32)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"BMP de {bpp} bits não suportado (use 24 ou 32)."));
        }
        bool topDown = rawHeight < 0;
        int height = Math.Abs(rawHeight);
        if (width <= 0 || height <= 0 || width > 1024 || height > 512)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Dimensões {width}x{height} inválidas para a VRAM do PS1 (máx. 1024x512)."));
        }
        int bytesPerPixel = bpp / 8;
        int stride = (width * bytesPerPixel + 3) & ~3;
        if (dataOffset < 0 || dataOffset + (long)stride * height > d.Length)
        {
            throw new InvalidDataException("BMP truncado: dados de pixel além do fim do arquivo.");
        }
        var pixels = new RgbaColor[width * height];
        for (int y = 0; y < height; y++)
        {
            int srcRow = topDown ? y : height - 1 - y;
            ReadOnlySpan<byte> row = d.Slice(dataOffset + srcRow * stride, width * bytesPerPixel);
            for (int x = 0; x < width; x++)
            {
                int o = x * bytesPerPixel;
                byte a = bytesPerPixel == 4 ? row[o + 3] : (byte)255;
                pixels[y * width + x] = new RgbaColor(row[o + 2], row[o + 1], row[o], a);
            }
        }
        return (width, height, pixels);
    }
}
