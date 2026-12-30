using Ps1Engine.Core.Build;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>E2: o perfil do PS2 medido sai do ELF e das linhas do registro do teste (as mesmas do gate).</summary>
[Collection("Ps2")]
public sealed class Ps2PerfilMedidoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2perfil_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2PerfilMedidoTests() => Directory.CreateDirectory(Path.Combine(_dir, "build"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void TheNumbersComeFromTheGateLogLines()
    {
        File.WriteAllBytes(Path.Combine(_dir, "build", "jogo.elf"), new byte[2048]);
        File.WriteAllText(Path.Combine(_dir, "build", "ps2engine.log"), string.Join("\n",
            "PS2ENGINE:VRAMTEST OK duas telas em 0 e 286720, zbuffer em 573440, livre a partir de 3440640 bytes de 4194304 (tela e zbuffer de 32 bits)",
            "PS2ENGINE:MAPATEST OK ELF 0x0100000-0x05CA158; heap ate 0x15F8000 (16567 KB, EndOfHeap); arena do nivel 0x15F8000-0x1FDE400 (10137 de 10144 KB); pilha em 0x1FFE230",
            "PS2ENGINE:SPU2CHEIO OK 22 vozes de ADPCM juntas, uma por quadro (21 tocando no SPU2, 0 canais repetidos), a 23a recusada (-7) com o reverb eco ligado; o roubo: a voz 1 com o som 1 (tocando); 18 som(ns) de 0x5010 a 0x4F2C0, abaixo do reverb (0x1E7FC0): 0 fora, 0 encostados"));
        Assert.Equal(4, PerfilMedido.Preencher(_dir, ps2: true));
        string mapa = File.ReadAllText(Path.Combine(_dir, GddInicial.Mapa));
        Assert.Contains("| Tamanho do ELF | 2.0 KB | build/jogo.elf |", mapa, StringComparison.Ordinal);
        Assert.Contains("| Arena livre | 10137 de 10144 KB |", mapa, StringComparison.Ordinal);
        Assert.Contains("| VRAM livre | 736.0 KB de 4096.0 KB |", mapa, StringComparison.Ordinal); // 4194304 - 3440640
        Assert.Contains("| SPU2 usada | 296.7 KB em 18 som(ns) de 2048 KB |", mapa, StringComparison.Ordinal); // 0x4F2C0 - 0x5010
        Assert.DoesNotContain("| SPU2 usada | não medido", mapa, StringComparison.Ordinal);
    }
}
