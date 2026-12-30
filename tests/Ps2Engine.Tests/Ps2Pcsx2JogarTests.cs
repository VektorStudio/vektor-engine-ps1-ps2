using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O botão Jogar no PCSX2 (19/10/2026, o "erro de patch" que o usuário viu): a pasta de dados própria, separada da dos
/// gates, e os patches de compatibilidade ligados só nela (sem o aviso "[Unsafe Settings]" na tela); os gates ficam como
/// estavam.
/// </summary>
public sealed class Ps2Pcsx2JogarTests
{
    private static string Ini(string pasta) => File.ReadAllText(Path.Combine(pasta, "PCSX2", "inis", "PCSX2.ini"));

    [Fact]
    public void JogarTemPastaPropriaComPatchesEOGateNao()
    {
        string raiz = Path.Combine(Path.GetTempPath(), "pcsx2_jogar_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(raiz);
        try
        {
            var f = new Ps2Ferramentas(raiz);
            Assert.NotEqual(Ps2Pcsx2.PastaDados(f), Ps2Pcsx2.PastaJogar(f));

            Ps2Pcsx2.Preparar(f, "bios.bin", pasta: Ps2Pcsx2.PastaJogar(f), patches: true);
            Ps2Pcsx2.Preparar(f, "bios.bin");

            Assert.Contains("EnablePatches = true", Ini(Ps2Pcsx2.PastaJogar(f)), StringComparison.Ordinal);
            Assert.Contains("EnablePatches = false", Ini(Ps2Pcsx2.PastaDados(f)), StringComparison.Ordinal);
            // cada pasta com o seu cartão formatado pela engine: o Jogar não usa o cartão do gate
            Assert.Equal(Ps2Pcsx2.Cartao1(f), Ps2Pcsx2.Cartao1Em(Ps2Pcsx2.PastaDados(f)));
            Ps2Cartao.Abrir(Ps2Pcsx2.Cartao1Em(Ps2Pcsx2.PastaJogar(f)));
            Ps2Cartao.Abrir(Ps2Pcsx2.Cartao1(f));
        }
        finally
        {
            Directory.Delete(raiz, true);
        }
    }

    /// <summary>ED4b (28/11): o W, A, S, D do teclado no direcional do controle 1, uma vez só no .ini, com e sem o multitap
    /// (antes não havia [Pad1] sem o multitap e o teclado não mexia no controle).</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OTecladoMexeNoControle1ComOWasdNoDirecional(bool multitap)
    {
        string raiz = Path.Combine(Path.GetTempPath(), "pcsx2_wasd_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(raiz);
        try
        {
            var f = new Ps2Ferramentas(raiz);
            Ps2Pcsx2.Preparar(f, "bios.bin", multitap: multitap);
            string[] linhas = [.. Ini(Ps2Pcsx2.PastaDados(f)).Split('\n').Select(l => l.Trim())];
            Assert.Single(linhas, "[Pad1]");
            int p1 = Array.IndexOf(linhas, "[Pad1]");
            int fim = Array.FindIndex(linhas, p1 + 1, l => l.StartsWith('['));
            string[] pad1 = linhas[p1..(fim < 0 ? linhas.Length : fim)];
            foreach (string b in new[] { "Type = DualShock2", "Up = Keyboard/W", "Left = Keyboard/A", "Down = Keyboard/S", "Right = Keyboard/D" })
                Assert.Contains(b, pad1);
            Assert.Equal(multitap, linhas.Contains("MultitapPort1 = true"));
        }
        finally
        {
            Directory.Delete(raiz, true);
        }
    }
}
