using Ps1Engine.Core.Build;
using Ps1Engine.Core.Video;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>O vídeo da Vektor Studios (o último da abertura) e a imagem da tela de título. O jogo tocando é provado no gate "emulator".</summary>
public class MarcaEngineTests
{
    [Fact]
    public void OMestreValeParaProjetoDoRepositorioENaoParaPastaDeFora()
    {
        string raiz = WorkspaceLocator.FindRoot(AppContext.BaseDirectory)!;
        Assert.True(File.Exists(Path.Combine(raiz, MarcaEngine.Mestre)));
        Assert.Equal(Path.GetFullPath(Path.Combine(raiz, MarcaEngine.Mestre)), Path.GetFullPath(MarcaEngine.Arquivo(Path.Combine(raiz, "projects", "MeuJogoPS1"))!));
        Assert.Null(MarcaEngine.Arquivo(Path.Combine(Path.GetTempPath(), "fora_do_repositorio")));
    }

    [Fact]
    public void OCodigoGeradoApontaOVideoDaEngineDepoisDaAbertura()
    {
        var info = new StrInfo(10, 8, 2, 149, 320, 240, 37800, true, []);
        var cartela = new VideoDef { Id = "ABERTURA", Source = VideoGenerator.Prefix + "cartela" };
        var marca = new VideoDef { Id = MarcaEngine.IdVideo, Source = "qualquer.mp4" };
        string c = VideoCodegen.Source([(cartela, info), (marca, info)], "ABERTURA", MarcaEngine.IdVideo);
        Assert.Contains("const int32_t g_IntroVideo = 0;", c, StringComparison.Ordinal);
        Assert.Contains("const int32_t g_EngineVideo = 1;", c, StringComparison.Ordinal);
        Assert.Contains("const uint8_t g_IntroDaEngine = 1;", c, StringComparison.Ordinal);

        string sem = VideoCodegen.Source([(cartela, info)], null);
        Assert.Contains("const int32_t g_EngineVideo = -1;", sem, StringComparison.Ordinal);
        Assert.Contains("const uint8_t g_IntroDaEngine = 0;", sem, StringComparison.Ordinal);
    }

    [Fact]
    public void AImagemDoTituloVaiParaOCodigoEOLogoGeradoEMarcado()
    {
        var flow = new GameFlowDef { Title = "T", PressStart = "S", SplashImage = SplashImage.GeneratedLogo, TitleImage = "assets/splash/titulo.tim" };
        string c = GameFlowCodegen.Source(flow);
        Assert.Contains("g_TitleImage = \"\\\\ASSETS\\\\SPLASH\\\\TITULO.TIM;1\";", c, StringComparison.Ordinal);
        Assert.Contains("const uint8_t g_SplashDaEngine = 1;", c, StringComparison.Ordinal);

        flow.TitleImage = "";
        flow.SplashImage = "assets/splash/hollow.tim";
        c = GameFlowCodegen.Source(flow);
        Assert.Contains("const char *const g_TitleImage = NULL;", c, StringComparison.Ordinal);
        Assert.Contains("const uint8_t g_SplashDaEngine = 0;", c, StringComparison.Ordinal);
    }
}
