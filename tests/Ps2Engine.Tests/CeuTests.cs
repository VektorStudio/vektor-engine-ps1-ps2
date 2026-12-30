using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Sprites;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// HE8 (22/11/2026): o céu da sala (<see cref="Ps2Ceu"/>): o .CEU com o cabeçalho e o tamanho que o ceu.c aceita, a ordem
/// das faces e a cor de cada uma (lida de volta pela paleta), os PNGs da pasta esticados ao lado, a face que falta e o
/// lado fora do formato. O desenho no PS2 é o CEUTEST do gate ps2.
/// </summary>
[Collection("Ps2")]
public sealed class CeuTests : IDisposable
{
    private readonly string _dir;

    public CeuTests()
    {
        string raiz = Path.GetTempPath();
        _dir = Path.Combine(raiz, "testes_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static readonly (byte R, byte G, byte B)[] Cores = [(200, 30, 30), (30, 200, 30), (30, 30, 200), (200, 200, 30), (30, 200, 200), (230, 230, 230)];

    private static ImagemRgba Lisa(int lado, (byte R, byte G, byte B) c) =>
        new(lado, lado, [.. Enumerable.Repeat(new RgbaColor(c.R, c.G, c.B, 255), lado * lado)]);

    /// <summary>A cor do pixel (x, y) da face f lida do arquivo (pela paleta, R no byte de baixo).</summary>
    private static (int R, int G, int B) Pixel(byte[] b, int lado, int f, int x, int y)
    {
        int ini = Ps2Ceu.Cabecalho + f * (Ps2Ceu.BytesPaleta + lado * lado);
        int i = b[ini + Ps2Ceu.BytesPaleta + y * lado + x];
        uint c = BitConverter.ToUInt32(b, ini + 4 * i);
        Assert.Equal(0x80u, c >> 24); // opaco no GS
        return ((int)(c & 0xFF), (int)((c >> 8) & 0xFF), (int)((c >> 16) & 0xFF));
    }

    [Fact]
    public void OArquivoTemOCabecalhoEACorDeCadaFaceNaOrdem()
    {
        foreach (int lado in new[] { 32, 64, 128 })
        {
            byte[] b = Ps2Ceu.Bytes([.. Cores.Select(c => Lisa(lado, c))], lado);
            Assert.Equal(Ps2Ceu.Tamanho(lado), b.Length);
            Assert.Equal((lado, (string?)null), Ps2Ceu.Conferir(b));
            Assert.Equal("CEU1"u8.ToArray(), b[..4]);
            Assert.Equal(6u, BitConverter.ToUInt32(b, 8));
            for (int f = 0; f < 6; f++)
            {
                var (r, g, bl) = Pixel(b, lado, f, lado / 2, lado / 3);
                Assert.InRange(Math.Abs(r - Cores[f].R) + Math.Abs(g - Cores[f].G) + Math.Abs(bl - Cores[f].B), 0, 12);
            }
        }
    }

    [Fact]
    public void AImagemNaoSaiEspelhadaNemDeCabecaParaBaixo()
    {
        // a metade esquerda escura e a de cima clara: o (0, 0) do arquivo é o canto de cima à esquerda da imagem
        const int lado = 64;
        var px = new RgbaColor[lado * lado];
        for (int y = 0; y < lado; y++)
            for (int x = 0; x < lado; x++)
                px[y * lado + x] = new RgbaColor((byte)(x < lado / 2 ? 20 : 220), (byte)(y < lado / 2 ? 220 : 20), 60, 255);
        var faces = Enumerable.Repeat(new ImagemRgba(lado, lado, px), 6).ToList();
        byte[] b = Ps2Ceu.Bytes(faces, lado);
        var cimaEsq = Pixel(b, lado, 0, 5, 5);
        var baixoDir = Pixel(b, lado, 0, lado - 5, lado - 5);
        Assert.True(cimaEsq.R < 60 && cimaEsq.G > 180, $"canto de cima à esquerda {cimaEsq}");
        Assert.True(baixoDir.R > 180 && baixoDir.G < 60, $"canto de baixo à direita {baixoDir}");
    }

    [Fact]
    public void APastaComOsSeisPngsViraOArquivoEAFaceQueFaltaEDita()
    {
        string pasta = Path.Combine(_dir, "faces");
        Directory.CreateDirectory(pasta);
        for (int f = 0; f < 6; f++)
        {
            // 100 x 50: esticada para o lado pedido
            using var bmp = new SkiaSharp.SKBitmap(100, 50);
            bmp.Erase(new SkiaSharp.SKColor(Cores[f].R, Cores[f].G, Cores[f].B));
            using var img = SkiaSharp.SKImage.FromBitmap(bmp);
            using var png = img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(pasta, Ps2Ceu.Faces[f] + ".png"), png.ToArray());
        }
        string saida = Path.Combine(_dir, "proj", "disco", "CEU", "C01.CEU");
        int tam = Ps2Ceu.Converter(pasta, saida, 64);
        byte[] b = File.ReadAllBytes(saida);
        Assert.Equal(tam, b.Length);
        Assert.Equal((64, (string?)null), Ps2Ceu.Conferir(b));
        var (r, g, bl) = Pixel(b, 64, 4, 10, 10); // a de cima
        Assert.InRange(Math.Abs(r - Cores[4].R) + Math.Abs(g - Cores[4].G) + Math.Abs(bl - Cores[4].B), 0, 12);

        File.Delete(Path.Combine(pasta, "baixo.png"));
        var erro = Assert.Throws<FileNotFoundException>(() => Ps2Ceu.Converter(pasta, saida, 64));
        Assert.Contains("baixo", erro.Message);
    }

    [Fact]
    public void OLadoForaDoFormatoEAFaceDeOutroTamanhoSaoRecusados()
    {
        Assert.Throws<ArgumentException>(() => Ps2Ceu.Bytes([.. Cores.Select(c => Lisa(48, c))], 48));
        var faces = Cores.Select(c => Lisa(64, c)).ToList();
        faces[3] = Lisa(32, Cores[3]);
        Assert.Throws<ArgumentException>(() => Ps2Ceu.Bytes(faces, 64));
        Assert.NotNull(Ps2Ceu.Conferir([.. "CEU1"u8.ToArray(), 64, 0, 0, 0, 6, 0, 0, 0, 0, 0, 0, 0]).Erro); // curto
    }
}
