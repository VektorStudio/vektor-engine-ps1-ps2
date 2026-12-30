using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Audio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>F8: a conferência do volume dos sons (o pico e o RMS medidos e os avisos).</summary>
public sealed class ConferenciaVolumeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "volume_" + Guid.NewGuid().ToString("N")[..8]);

    public ConferenciaVolumeTests() => Directory.CreateDirectory(Path.Combine(_dir, "assets", "sons"));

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

    private static short[] Seno(double amplitude, int n = 22050) =>
        Enumerable.Range(0, n).Select(i => (short)Math.Round(amplitude * 32767 * Math.Sin(i * 2 * Math.PI * 440 / 22050))).ToArray();

    [Fact]
    public void OSenoTemOPicoEORmsConhecidos()
    {
        // o seno de meia escala: pico -6,02 dB e RMS 3,01 dB abaixo dele (-9,03 dB)
        var (p, rms) = ConferenciaVolume.Medir(Seno(0.5));
        Assert.InRange(p, -6.1, -5.9);
        Assert.InRange(rms, -9.2, -8.9);
        Assert.Equal((-120, -120), ConferenciaVolume.Medir(new short[100]));
    }

    [Fact]
    public void OsAvisosDoPicoEDoRms()
    {
        Assert.Null(ConferenciaVolume.Avisar(-3, -16));
        Assert.Contains("pico", ConferenciaVolume.Avisar(-0.2, -16), StringComparison.Ordinal);
        Assert.Contains("baixo", ConferenciaVolume.Avisar(-20, -30), StringComparison.Ordinal);
        Assert.Contains("alto", ConferenciaVolume.Avisar(-1.5, -6), StringComparison.Ordinal);
        Assert.Null(ConferenciaVolume.Avisar(-120, -120)); // o silêncio não tem RMS para avisar
    }

    [Fact]
    public void OProjetoTodoEMedidoSemMudarOsSons()
    {
        // um .vag alto demais (o pico na escala cheia) e um no ponto (o seno de -16 dB RMS)
        string alto = Path.Combine(_dir, "assets", "sons", "alto.vag"), bom = Path.Combine(_dir, "assets", "sons", "bom.vag");
        File.WriteAllBytes(alto, VagAdpcmEncoder.Encode(Seno(1.0), 22050, "ALTO"));
        File.WriteAllBytes(bom, VagAdpcmEncoder.Encode(Seno(Math.Pow(10, -13.0 / 20)), 22050, "BOM"));
        byte[] antes = File.ReadAllBytes(alto);
        List<VolumeSom> r = ConferenciaVolume.Conferir(_dir);
        Assert.Equal(2, r.Count);
        Assert.NotNull(r.Single(s => s.Arquivo.EndsWith("alto.vag", StringComparison.Ordinal)).Aviso);
        Assert.Null(r.Single(s => s.Arquivo.EndsWith("bom.vag", StringComparison.Ordinal)).Aviso);
        Assert.Equal(antes, File.ReadAllBytes(alto));
    }
}
