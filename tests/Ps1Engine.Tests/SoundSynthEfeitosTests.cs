using Xunit;
using Ps1Engine.Core.Audio;

namespace Ps1Engine.Tests;

/// <summary>Os efeitos novos do sintetizador próprio (item 42b): pulo, moeda, explosão, impacto e laser.</summary>
public class SoundSynthEfeitosTests
{
    [Theory]
    [InlineData("pulo")]
    [InlineData("moeda")]
    [InlineData("explosao")]
    [InlineData("impacto")]
    [InlineData("laser")]
    public void NewEffectsAreAudibleRepeatableAndEndSilent(string id)
    {
        SoundSynth.Preset p = SoundSynth.Find(SoundSynth.Prefix + id)!;
        short[] a = SoundSynth.Generate(id), b = SoundSynth.Generate(id);
        Assert.Equal((int)(p.Seconds * SoundSynth.Rate), a.Length);
        Assert.Equal(a, b); // a mesma semente: igual em qualquer computador
        int pico = a.Max(v => Math.Abs((int)v));
        Assert.InRange(pico, 25000, 29300); // −1 dBFS
        Assert.Equal(0, a[^1]); // sem estalo no fim
    }

    [Fact]
    public void JumpRisesAndLaserFalls()
    {
        // o pulo sobe e o laser desce: os cruzamentos por zero no começo e no fim mostram a direção da frequência
        static int Cruzamentos(short[] s, int de, int ate)
        {
            int n = 0;
            for (int i = de + 1; i < ate; i++) if ((s[i - 1] < 0) != (s[i] < 0)) n++;
            return n;
        }
        short[] pulo = SoundSynth.Generate("pulo"), laser = SoundSynth.Generate("laser");
        int janela = SoundSynth.Rate / 25; // 40 ms
        Assert.True(Cruzamentos(pulo, 0, janela) < Cruzamentos(pulo, 4 * janela, 5 * janela));
        Assert.True(Cruzamentos(laser, 0, janela) > Cruzamentos(laser, 6 * janela, 7 * janela));
    }

    [Fact]
    public void ExplosionIsLongerAndLouderOverallThanImpact()
    {
        short[] ex = SoundSynth.Generate("explosao"), im = SoundSynth.Generate("impacto");
        static double Energia(short[] s) => s.Sum(v => (double)v * v);
        Assert.True(ex.Length > 3 * im.Length);
        Assert.True(Energia(ex) > 2 * Energia(im));
    }
}
