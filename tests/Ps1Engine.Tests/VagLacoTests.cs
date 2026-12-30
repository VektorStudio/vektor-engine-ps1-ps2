using Ps1Engine.Core.Assets.Audio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O VAG com laço (bloco 2 das ferramentas, 23/10): os pontos no múltiplo de 28 amostras mais perto, o bit 2 (início do
/// laço, 0x04) e os bits 0 e 1 (fim com repetição, 0x03) só nos blocos certos, a emenda sem salto e a rampa de 2 ms.
/// </summary>
public class VagLacoTests
{
    private static short[] Seno(int n, double periodo) =>
        [.. Enumerable.Range(0, n).Select(i => (short)(12000 * Math.Sin(2 * Math.PI * i / periodo)))];

    [Fact]
    public void TheLoopPointsSnapToBlocksOf28Samples()
    {
        Assert.Equal((112, 1008), VagAdpcmEncoder.SnapLoop(100, 1000, 2000)); // 100/28 = 3,6 → 4; 1000/28 = 35,7 → 36
        Assert.Equal((0, 28), VagAdpcmEncoder.SnapLoop(0, 5, 2000));          // o fim, pelo menos um bloco depois do início
        Assert.Equal((0, 2016), VagAdpcmEncoder.SnapLoop(-50, 9999, 2000));   // dentro do som (2000 amostras = 72 blocos)
        Assert.Throws<ArgumentException>(() => VagAdpcmEncoder.SnapLoop(0, 10, 10));
        Assert.Equal(44, VagAdpcmEncoder.RampSamples(22050));                 // 2 ms a 22050 Hz
    }

    [Fact]
    public void OnlyTheLoopBlocksCarryTheLoopFlags()
    {
        short[] pcm = Seno(2000, 56);
        var (vag, ini, fim) = VagAdpcmEncoder.EncodeLooped(pcm, 100, 1000, 22050, "LACO");
        Assert.Equal((112, 1008), (ini, fim));
        int blocos = (vag.Length - 48) / 16;
        Assert.Equal(1008 / 28 + 1, blocos);                                  // os blocos até o fim do laço e o terminador
        for (int b = 0; b < blocos - 1; b++)
        {
            byte f = vag[48 + b * 16 + 1];
            byte esperado = b == 112 / 28 ? (byte)0x04 : b == 1008 / 28 - 1 ? (byte)0x03 : (byte)0x00;
            Assert.True(f == esperado, $"bloco {b}: flags {f:X2}, esperado {esperado:X2}");
        }
        // o som de uma vez só continua como antes: só o último bloco com o fim (0x01)
        byte[] solto = VagAdpcmEncoder.Encode(pcm, 22050, "SOLTO");
        int n = (solto.Length - 48) / 16 - 1;
        Assert.Equal(0x01, solto[48 + (n - 1) * 16 + 1]);
        Assert.All(Enumerable.Range(0, n - 1), b => Assert.Equal(0, solto[48 + b * 16 + 1]));
    }

    [Fact]
    public void TheSeamDoesNotJump()
    {
        // um seno cujo período não cabe no laço: sem a rampa, o fim do laço e a amostra do início não emendam
        short[] pcm = Seno(4000, 50.7);
        var (vag, ini, fim) = VagAdpcmEncoder.EncodeLooped(pcm, 280, 3000, 22050, "EMENDA");
        short[] dec = VagDecoder.Decode(vag).Samples;
        int saltoSem = Math.Abs(pcm[fim - 1] - pcm[ini - 1]);
        // depois da rampa, a última amostra antes do pulo é quase a que vinha antes do início (a onda continua)
        int saltoCom = Math.Abs(dec[fim - 1] - dec[ini - 1]);
        Assert.True(saltoCom * 4 < Math.Max(saltoSem, 2000), $"salto na emenda: {saltoCom} (sem a rampa {saltoSem})");
    }

    [Fact]
    public void TheOneShotSoundHas2msRampsAtTheEdges()
    {
        short[] pcm = [.. Enumerable.Repeat((short)10000, 1000)];
        short[] r = VagAdpcmEncoder.WithEdgeRamps(pcm, 22050);
        Assert.Equal(0, r[0]);
        Assert.Equal(0, r[^1]);
        Assert.Equal(10000, r[500]);                                          // o meio não muda
        Assert.True(r[22] is > 0 and < 10000);                                // a rampa dura 2 ms (44 amostras)
        Assert.Equal(10000, r[44]);
    }
}
