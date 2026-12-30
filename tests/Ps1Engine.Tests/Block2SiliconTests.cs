using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Silicon;
using Xunit;

namespace Ps1Engine.Tests;

public class Block2SiliconTests
{
    [Fact]
    public void GteFogCoefficientsAndEvaluationProduceAccurateFactors()
    {
        // Near = 100, Far = 500, h = 240
        Ps1GteDepthQueuing.ComputeFogCoefficients(100, 500, 200, out short dqa, out int dqb); // near >= H/2 (limite do hardware)

        // Documentação oficial da Sony: DQA deve ser negativo para perspectiva inversa
        Assert.True(dqa < 0, "DQA deve ser negativo para interpolação de neblina na GTE.");
        Assert.True(dqb > 0, "DQB deve ser positivo para offset de neblina.");

        // Avaliação em Z = 100 (Near): deve ser próximo a 0 (sem neblina, tolerância de truncamento Q12)
        int pNear = Ps1GteDepthQueuing.EvaluateDepthCueFactor(dqa, dqb, 200, 100);
        Assert.InRange(pNear, 0, 20); // DQA em 1.7.8: erro de quantização do próprio hardware

        // Avaliação em Z = 500 (Far): IR0 = 1000h (neblina total)
        int pFar = Ps1GteDepthQueuing.EvaluateDepthCueFactor(dqa, dqb, 200, 500);
        Assert.InRange(pFar, 4080, 4096);

        // Interpolação de cor: Vértice Branco (255, 255, 255), FarColor Preto (0, 0, 0)
        Ps1GteDepthQueuing.ApplyDepthCueColor(pFar, 255, 255, 255, 0, 0, 0, out byte r, out byte g, out byte b);
        Assert.Equal(0, r);
        Assert.Equal(0, g);
        Assert.Equal(0, b);
    }

    [Fact]
    public void VabSoundBankHeaderAndSizeTableOperateWithShift3()
    {
        // Documentação oficial: entrada na tabela é tamanho dividido por 8 (size >> 3)
        uint originalSize = 16384; // 16 KB
        ushort encoded = Ps1VabSoundBank.EncodeVagSize(originalSize);
        uint decoded = Ps1VabSoundBank.DecodeVagSize(encoded);

        Assert.Equal(0x0800, encoded);
        Assert.Equal(originalSize, decoded);

        // Teste de orçamento com modo de Reverb HALL (28 KB)
        bool fits = Ps1VabSoundBank.ComputeMemoryLayout(
            waveformSize: 200000,
            reverbMode: 5, // Hall
            out uint spuBase,
            out uint freeRam,
            out uint reverbArea);

        Assert.True(fits);
        Assert.Equal(4096u, spuBase);
        // O tamanho da área de reverb por modo ainda NÃO foi conferido com a documentação (DT-46);
        // aqui só se testa a coerência da conta: base + amostras + reverb + livre = 512 KB.
        Assert.Equal(524288u, spuBase + 200000u + reverbArea + freeRam);
    }
}
