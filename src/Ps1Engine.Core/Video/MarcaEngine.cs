using Ps1Engine.Core.Build;

namespace Ps1Engine.Core.Video;

/// <summary>
/// O vídeo da Vektor Studios (07/11/2026, pedido do usuário): toca por último na abertura de todo jogo, depois das
/// logos de quem fez o jogo, e não precisa de nada no projeto. O vídeo-mestre fica em <c>engines/marca/rumble_dex.mp4</c>
/// (4:3, com o texto gravado na imagem) e cada console o converte no próprio formato pelo conversor de sempre: no PS1, o
/// psxavenc (.STR do MDEC, <see cref="GameVideos"/>); no PS2, o FFmpeg (MPEG-2 do IPU, <c>Ps2Projeto.IntroVideo</c>).
/// Só vale para projeto dentro do repositório: um projeto de teste, numa pasta temporária, fica sem ele.
/// </summary>
public static class MarcaEngine
{
    /// <summary>O id do vídeo no PS1 (vira \ASSETS\VIDEO\RUMBLE.STR).</summary>
    public const string IdVideo = "RUMBLE";

    /// <summary>O vídeo-mestre, relativo à raiz do repositório.</summary>
    public const string Mestre = "engines/marca/rumble_dex.mp4";

    /// <summary>
    /// O vídeo-mestre do PS2 (18/11/2026, pedido do usuário): o vídeo original inteiro em 16:9 (1280x720, sem o corte das
    /// laterais do mestre 4:3), com o mesmo letreiro. O PS2 o reduz mantendo a proporção: numa TV 4:3 aparece inteiro com
    /// as faixas pretas em cima e embaixo; numa TV larga, maior. O mestre do PS1 (22/11/2026, pedido do usuário) é este
    /// mesmo 16:9 já com as faixas pretas, num quadro 4:3 (960x720): o psxavenc estica para 320x240 sem guardar a
    /// proporção, então as faixas vão gravadas no arquivo e o PS1 mostra o mesmo enquadramento do PS2.
    /// </summary>
    public const string MestrePs2 = "engines/marca/rumble_dex_16x9.mp4";

    /// <summary>O caminho do vídeo-mestre para este projeto, ou null se o projeto está fora do repositório.</summary>
    public static string? Arquivo(string projectDir) => NoRepositorio(projectDir, Mestre);

    /// <summary>O mestre do PS2 (o 16:9; sem ele, o 4:3), ou null se o projeto está fora do repositório.</summary>
    public static string? ArquivoPs2(string projectDir) => NoRepositorio(projectDir, MestrePs2) ?? Arquivo(projectDir);

    private static string? NoRepositorio(string projectDir, string relativo)
    {
        string dir = Path.GetFullPath(projectDir);
        for (DirectoryInfo? d = new(dir); d != null; d = d.Parent)
        {
            if (!File.Exists(Path.Combine(d.FullName, WorkspaceLocator.SolutionFile))) continue;
            string mestre = Path.Combine(d.FullName, relativo);
            return File.Exists(mestre) ? mestre : null;
        }
        return null;
    }

    /// <summary>O vídeo da engine como um vídeo do projeto do PS1, ou null se este projeto não tem acesso ao mestre.</summary>
    public static VideoDef? VideoPs1(string projectDir) =>
        Arquivo(projectDir) is { } mestre ? new VideoDef { Id = IdVideo, Name = "Vektor Engine", Source = mestre, Skippable = true } : null;
}
