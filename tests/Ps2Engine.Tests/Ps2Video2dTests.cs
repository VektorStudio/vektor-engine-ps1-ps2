using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>DT-451 parte B (03/12/2026): o vídeo da marca da engine no 2D do PS2, com os arquivos do vídeo da engine 3D.</summary>
public sealed class Ps2Video2dTests
{
    [Theory]
    [InlineData("tela_video.c")]
    [InlineData("tela_video.h")]
    [InlineData("video.c")]
    [InlineData("video.h")]
    [InlineData("som_video.c")]
    [InlineData("som_video.h")]
    [InlineData("ogg_leitor.c")]
    [InlineData("ogg_leitor.h")]
    public void TheVideoFilesOfThe2dAreTheSameAsThe3d(string arquivo)
    {
        string ps2 = Path.Combine(Raiz.Repo(), "engines", "ps2");
        Assert.Equal(File.ReadAllText(Path.Combine(ps2, "modelo3d", "src", arquivo)), File.ReadAllText(Path.Combine(ps2, "modelo2d", "src", arquivo)));
    }

    [Fact]
    public void The2dModelIsRecognizedAndThe3dIsNot()
    {
        string ps2 = Path.Combine(Raiz.Repo(), "engines", "ps2");
        Assert.True(Ps2Projeto.Eh2d(Path.Combine(ps2, "modelo2d")));
        Assert.False(Ps2Projeto.Eh2d(Path.Combine(ps2, "modelo3d")));
    }
}
