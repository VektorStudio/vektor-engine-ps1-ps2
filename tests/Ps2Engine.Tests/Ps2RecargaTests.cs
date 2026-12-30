using System.Text;
using System.Text.Json;
using EngineTests.Comum;
using Ps1Engine.Core.Ps2;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// DT-103: a recarga pela rede de uma textura (o <c>build/texN.bin</c>) e do microprograma da VU1 (o <c>build/vu1.bin</c> com
/// a tabela de entradas no começo). A troca no jogo é provada no gate ps2 (RECARGATEX e RECARGAVU, na rodada do disco).
/// </summary>
public sealed class Ps2RecargaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2recarga_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2RecargaTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    private static readonly string[] Etapas = ["Ideacao", "Imagens", "Modelagem"];

    /// <summary>Um objeto da Produção IA com malha e textura (os arquivos que a esteira grava).</summary>
    internal static void Objeto(string projeto, string pasta, string nome, SKColor a, SKColor b, bool lotePronto = false, bool mipmap = false)
    {
        string d = Path.Combine(projeto, "assets", "ia", pasta);
        Directory.CreateDirectory(d);
        File.WriteAllText(Path.Combine(d, "malha.obj"),
            "v -0.5 -1 0 1 1 1\nv 0.5 -1 0 1 1 1\nv 0 0 0 1 1 1\nvt 0 0\nvt 1 0\nvt 0.5 1\nf 1/1 2/2 3/3\n", Encoding.ASCII);
        using (var bmp = new SKBitmap(32, 32))
        {
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                    bmp.SetPixel(x, y, (x / 8 + y / 8) % 2 == 0 ? a : b);
            using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(d, "textura.png"), png.ToArray());
        }
        File.WriteAllText(Path.Combine(d, "objeto.json"), JsonSerializer.Serialize(new
        {
            versao = 1, pasta, nome, tipo = "Objeto", alturaMetros = 1, malha = "malha.obj", textura = "textura.png", faces = 1,
            etapas = Etapas, lotePronto, mipmap,
        }));
    }

    [Fact]
    public void LooseTextureFileHasTheObjectOrderTheBlocksAndTheChecksum()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoRecarga");
        Objeto(p, "a_primeiro", "Primeiro", SKColors.Red, SKColors.Blue);
        Objeto(p, "b_segundo", "Segundo", SKColors.Yellow, SKColors.Green);
        List<Ps2Projeto.Ps2ModeloColetado> modelos = Ps2Projeto.ColetarModelos(p, []);
        int ordem = modelos.FindIndex(m => m.Nome == "Segundo");
        Assert.True(ordem >= 0);
        var problemas = new List<string>();
        string arq = Ps2Recarga.GravarTextura(p, "Segundo", problemas)!;
        Assert.Empty(problemas);
        Assert.Equal($"tex{ordem}.bin", Path.GetFileName(arq));
        byte[] b = File.ReadAllBytes(arq);
        Ps2Projeto.Ps2Textura tx = modelos[ordem].Textura!;
        Assert.Equal("PS2T", Encoding.ASCII.GetString(b, 0, 4));
        Assert.Equal((1, ordem, tx.Lado, tx.Bits, tx.Indices.Length, tx.Clut.Length),
            (BitConverter.ToInt32(b, 4), BitConverter.ToInt32(b, 8), BitConverter.ToInt32(b, 12), BitConverter.ToInt32(b, 16), BitConverter.ToInt32(b, 20),
             BitConverter.ToInt32(b, 24)));
        Assert.Equal("Segundo", Encoding.ASCII.GetString(b, 32, 32).TrimEnd('\0'));
        Assert.Equal(Ps2Projeto.Fnv1a(b.AsSpan(64)), BitConverter.ToUInt32(b, 28));
        // os índices (completados até 16) e a paleta, como no objeto do PACOTE.BIN
        int ib = (tx.Indices.Length + 15) & ~15;
        Assert.Equal(tx.Indices, b.AsSpan(64, tx.Indices.Length).ToArray());
        Assert.Equal(64 + ib + 4 * tx.Clut.Length, b.Length % 16 == 0 ? b.Length : -1);
        Assert.Equal(tx.Clut[1], BitConverter.ToUInt32(b, 64 + ib + 4));
        // um objeto que não existe: o motivo, sem arquivo
        Assert.Null(Ps2Recarga.GravarTextura(p, "Nao existe", problemas));
        Assert.Contains(problemas, x => x.Contains("não está no jogo", StringComparison.Ordinal));
    }

    [Fact]
    public void VuProgramTableIsReadAndBrokenOnesAreRefused()
    {
        // um programa de mentira: "VUT1", as entradas logo depois da tabela (I2, 28/11: 19 entradas, 84 bytes = 11 instruções),
        // 64 instruções
        int ini = (8 + 4 * Ps2Recarga.EntradasVu1 + 7) / 8;
        byte[] bin = new byte[64 * 8];
        BitConverter.GetBytes(Ps2Recarga.MagicaVu1).CopyTo(bin, 0);
        BitConverter.GetBytes(Ps2Recarga.EntradasVu1).CopyTo(bin, 4);
        for (int k = 0; k < Ps2Recarga.EntradasVu1; k++) BitConverter.GetBytes(ini + k).CopyTo(bin, 8 + 4 * k);
        Assert.Equal(Enumerable.Range(ini, Ps2Recarga.EntradasVu1), Ps2Recarga.TabelaVu1(bin)!);
        byte[] dentro = (byte[])bin.Clone();
        BitConverter.GetBytes(3).CopyTo(dentro, 8); // a 1ª entrada dentro da própria tabela
        Assert.Null(Ps2Recarga.TabelaVu1(dentro));
        byte[] fora = (byte[])bin.Clone();
        BitConverter.GetBytes(64).CopyTo(fora, 12); // depois do fim do código
        Assert.Null(Ps2Recarga.TabelaVu1(fora));
        byte[] magica = (byte[])bin.Clone();
        magica[0] ^= 1;
        Assert.Null(Ps2Recarga.TabelaVu1(magica));
        Assert.Null(Ps2Recarga.TabelaVu1(new byte[16392])); // mais que os 16 KB da VU1
        // o vu1.vsm da engine começa com a tabela da engine (a palavra e o número de entradas do vu1.h)
        string vsm = File.ReadAllText(Path.Combine(_f.Modelos, "modelo3d", "src", "vu1.vsm"));
        Assert.Contains($".word\t0x{Ps2Recarga.MagicaVu1:X8}, {Ps2Recarga.EntradasVu1}", vsm, StringComparison.OrdinalIgnoreCase);
        string h = File.ReadAllText(Path.Combine(_f.Modelos, "modelo3d", "src", "vu1.h"));
        Assert.Contains("VU1E_SKINRECORTE, VU1E_SKIN4LUZ, VU1_ENTRADAS };", h, StringComparison.Ordinal); // (DT-300: a 18ª; I2: a 19ª)
        Assert.Equal(Ps2Recarga.EntradasVu1, h[h.IndexOf("enum { VU1E_COR", StringComparison.Ordinal)..h.IndexOf("VU1_ENTRADAS };", StringComparison.Ordinal)].Count(c => c == ','));
        // sem o vu1.vsm no projeto: o motivo
        var problemas = new List<string>();
        Assert.Null(Ps2Recarga.GravarMicroprograma(_f, _dir, problemas));
        Assert.Contains(problemas, x => x.Contains("vu1.vsm", StringComparison.Ordinal));
    }
}
