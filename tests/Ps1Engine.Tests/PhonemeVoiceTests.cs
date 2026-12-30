using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Audio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Bloco 3 (29/10): o banco de fonemas da voz dos NPCs: 16 pedaços de 84 amostras (3 blocos, 48 bytes cada: 768 bytes),
/// o laço de cada vogal no próprio pedaço, as plosivas terminando mudas, o filtro 0 no começo de cada pedaço e a forma
/// de onda que volta da SPU parecida com a que foi feita.
/// </summary>
public class PhonemeVoiceTests
{
    [Fact]
    public void TheBankHas16PhonemesOf48BytesEach()
    {
        byte[] vag = PhonemeVoice.BuildVag();
        Assert.Equal(48, PhonemeVoice.BytesEach);
        Assert.Equal(48 + PhonemeVoice.Count * 48 + 16, vag.Length); // o cabeçalho, os 16 pedaços e o terminador
        Assert.Equal(16, PhonemeVoice.Names.Length);
        Assert.Equal("AEIOUMNSFXPTKLRB", string.Concat(PhonemeVoice.Names));
    }

    [Fact]
    public void EachPhonemeLoopsOnItselfOrEndsMuted()
    {
        byte[] vag = PhonemeVoice.BuildVag();
        for (int k = 0; k < PhonemeVoice.Count; k++)
        {
            byte f0 = vag[48 + k * 48 + 1], f1 = vag[48 + k * 48 + 16 + 1], f2 = vag[48 + k * 48 + 32 + 1];
            bool laco = PhonemeVoice.IsLooped(k);
            Assert.True(laco ? f0 == 0x04 && f1 == 0 && f2 == 0x03 : f0 == 0 && f1 == 0 && f2 == 0x01,
                $"{PhonemeVoice.Names[k]}: flags {f0:X2} {f1:X2} {f2:X2}");
            // o primeiro bloco do pedaço não depende das amostras de antes (o filtro 0): a voz começa no meio do arquivo
            Assert.Equal(0, (vag[48 + k * 48] >> 4) & 7);
        }
        Assert.Equal(0x07, vag[48 + PhonemeVoice.Count * 48 + 1]);
    }

    [Fact]
    public void TheVowelsDecodeCloseToTheWaveAndDiffer()
    {
        byte[] vag = PhonemeVoice.BuildVag();
        Assert.Equal(11025u, VagDecoder.Decode(vag).SampleRate);
        for (int k = 0; k < 5; k++)
        {
            short[] feito = PhonemeVoice.Generate(k);
            short[] pcm = Pedaco(vag, k);
            double erro = 0, energia = 0;
            for (int i = 0; i < feito.Length; i++)
            {
                double d = pcm[i] - feito[i];
                erro += d * d;
                energia += (double)feito[i] * feito[i];
            }
            Assert.True(erro < energia * 0.05, $"{PhonemeVoice.Names[k]}: o ADPCM errou {erro / energia:P1}");
        }
        // o A e o I são ondas diferentes (os formantes)
        short[] a = PhonemeVoice.Generate(0), ii = PhonemeVoice.Generate(2);
        Assert.True(a.Zip(ii).Sum(p => Math.Abs(p.First - p.Second)) > 84 * 2000);
    }

    private static readonly int[,] Filtros = { { 0, 0 }, { 60, 0 }, { 115, -52 }, { 98, -55 }, { 122, -60 } };

    /// <summary>O pedaço k decodificado como a SPU faz quando a voz começa nele (a história zerada).</summary>
    private static short[] Pedaco(byte[] vag, int k)
    {
        var r = new short[84];
        int s1 = 0, s2 = 0;
        for (int b = 0; b < 3; b++)
        {
            int off = 48 + k * 48 + b * 16, shift = vag[off] & 0x0F, filtro = Math.Min((vag[off] >> 4) & 7, 4);
            for (int i = 0; i < 28; i++)
            {
                int nib = (vag[off + 2 + (i >> 1)] >> ((i & 1) * 4)) & 0x0F;
                int x = ((short)(nib << 12) >> Math.Min(shift, 12)) + ((s1 * Filtros[filtro, 0] + s2 * Filtros[filtro, 1]) >> 6);
                x = Math.Clamp(x, short.MinValue, short.MaxValue);
                s2 = s1;
                s1 = x;
                r[b * 28 + i] = (short)x;
            }
        }
        return r;
    }

    [Fact]
    public void LettersAndPitchMatchTheConsole()
    {
        // as mesmas letras do VOZTEST (voz.c)
        Assert.Equal(0, PhonemeVoice.Fonema('A', '\0'));
        Assert.Equal(7, PhonemeVoice.Fonema('ç', '\0'));
        Assert.Equal(0, PhonemeVoice.Fonema('ã', '\0'));
        Assert.Equal(1, PhonemeVoice.Fonema('É', '\0'));
        Assert.Equal(9, PhonemeVoice.Fonema('c', 'h'));
        Assert.Equal(7, PhonemeVoice.Fonema('c', 'e'));
        Assert.Equal(12, PhonemeVoice.Fonema('c', 'a'));
        Assert.Equal(2, PhonemeVoice.Fonema('l', 'h'));
        Assert.Equal(-1, PhonemeVoice.Fonema('h', 'a'));
        Assert.Equal(-2, PhonemeVoice.Fonema('?', '\0'));
        Assert.Equal(9, PhonemeVoice.Fonema('g', 'e'));
        Assert.Equal(12, PhonemeVoice.Fonema('g', 'a'));
        // o tom: o homem em 819, o "i" +40, a pergunta +320 na última letra, o chiado no tom cheio, a frase caindo
        Assert.Equal(819, PhonemeVoice.Pitch(0, 0, -1, 0));
        Assert.Equal(859, PhonemeVoice.Pitch(0, 2, -1, 0));
        Assert.Equal(819 + PhonemeVoice.PerguntaSobe, PhonemeVoice.Pitch(0, 0, 0, 0));
        Assert.Equal(0x1000, PhonemeVoice.Pitch(1, 7, -1, 0));
        Assert.Equal(799, PhonemeVoice.Pitch(0, 0, -1, 10));
    }

    [Fact]
    public void TheVoiceTesterSpeaksWithPauses()
    {
        short[] a = PhonemeVoice.Falar(["OLA TUDO BEM"], 1), b = PhonemeVoice.Falar(["OLA, TUDO BEM."], 1);
        Assert.NotEmpty(a);
        Assert.Contains(a, x => x != 0);
        // a vírgula e o ponto seguram: 160 + 320 ms a mais (e as duas letras deles)
        int extra = b.Length - a.Length;
        Assert.InRange(extra, 22050 * 480 / 1000, 22050 * 480 / 1000 + 2 * (22050 / 30) + 10);
    }

    [Fact]
    public void SegmentsMustBeWholeBlocks()
    {
        Assert.Throws<ArgumentException>(() => VagAdpcmEncoder.EncodeSegments([(new short[30], true)], 11025, "X"));
    }
}
