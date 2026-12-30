using Ps1Engine.Core.Build;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>A conferência das ferramentas ao abrir o Studio (DT-450): acha as que estão no lugar e avisa as que faltam.</summary>
public sealed class ConferenciaFerramentasTests
{
    [Fact]
    public void TheRepoHasFfmpegAndPsxavencAndTheListCoversBothConsoles()
    {
        List<FerramentaConferida> l = ConferenciaFerramentas.Conferir(WorldRoomsCodegenTests.RepoRoot());
        Assert.True(l.Single(f => f.Nome == "FFmpeg").Pronta, "o FFmpeg do projeto (tools/ffmpeg) não foi achado");
        Assert.True(l.Single(f => f.Nome == "psxavenc").Pronta, "o psxavenc do projeto (tools/psxavenc/bin) não foi achado");
        Assert.Contains(l, f => f.ParaQue.Contains("PS1", StringComparison.Ordinal));
        Assert.Contains(l, f => f.ParaQue.Contains("PS2", StringComparison.Ordinal));
    }

    [Fact]
    public void TheWarningNamesOnlyTheMissingTools()
    {
        // o psxavenc também é procurado a partir do próprio programa, então uma pasta vazia ainda o acha: a falta é simulada
        List<FerramentaConferida> l =
        [
            new("FFmpeg", "vídeos", true, "pronto"),
            new("psxavenc", "músicas XA e vídeos STR do PS1", false, "falta: ponha o psxavenc em tools/psxavenc/bin"),
        ];
        string? aviso = ConferenciaFerramentas.Aviso(l);
        Assert.NotNull(aviso);
        Assert.StartsWith("✖", aviso, StringComparison.Ordinal);
        Assert.Contains("psxavenc", aviso, StringComparison.Ordinal);
        Assert.DoesNotContain("FFmpeg", aviso, StringComparison.Ordinal);
        Assert.Null(ConferenciaFerramentas.Aviso([new FerramentaConferida("x", "y", true, "pronto")]));
    }
}
