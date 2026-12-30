using System.Globalization;
using Ps1Engine.Core.Assets.Textures;

namespace Ps1Engine.Core.World;

/// <summary>
/// Resolução da tela do jogo (game_flow.json → ScreenWidth/ScreenHeight). O GPU do PS1 mostra 256, 320, 368, 512 ou
/// 640 pixels de largura (GP1(08h), psx-spx "GPU Display Control"; o PutDispEnv do SDK escolhe o modo pela largura)
/// e 240 linhas, ou 480 com entrelaçamento (só faz sentido com 512 ou 640).
/// <para>
/// Na VRAM: com 240 linhas são dois framebuffers um embaixo do outro (desenha num, mostra o outro); com 480 linhas não
/// cabem dois, então é um só, entrelaçado: o GPU desenha só as linhas do campo que não está na tela (GP0(E1h) bit 10 =
/// 0). As texturas começam na primeira página de 64 depois dos framebuffers e nunca antes de x = 320 (o vídeo FMV usa
/// 320x240 nos mesmos lugares). As paletas ficam nas linhas 480..511, à esquerda das texturas.
/// </para>
/// </summary>
public static class ScreenMode
{
    public static readonly int[] Widths = [256, 320, 368, 512, 640];

    public const int DefaultWidth = 320;
    public const int DefaultHeight = 240;

    public static bool IsInterlaced(int height) => height == 480;

    /// <summary>Primeira coluna da VRAM das texturas (múltiplo de 64, pelo menos 320).</summary>
    public static int TextureAreaX(int width) => Math.Max(320, (width + 63) / 64 * 64);

    /// <summary>Os framebuffers na VRAM: dois de W x 240, ou um de W x 480 (entrelaçado).</summary>
    public static VramRect[] Framebuffers(int width, int height) =>
        IsInterlaced(height) ? [new(0, 0, width, 480)] : [new(0, 0, width, 240), new(0, 240, width, 240)];

    /// <summary>
    /// As larguras que o jogo pode usar: a do roteiro primeiro e as que o jogador pode escolher nas Opções (só na
    /// altura de 240). A VRAM fica reservada para a maior.
    /// </summary>
    public static List<int> WidthsOf(GameFlowDef f)
    {
        ArgumentNullException.ThrowIfNull(f);
        var list = new List<int> { f.ScreenWidth };
        if (!IsInterlaced(f.ScreenHeight)) list.AddRange((f.PlayerScreenWidths ?? []).Where(w => Widths.Contains(w) && w != f.ScreenWidth).Distinct().OrderBy(w => w));
        return list;
    }

    public static List<string> ValidatePlayer(int width, int height, IReadOnlyList<int>? player)
    {
        var p = new List<string>();
        if (player is not { Count: > 0 }) return p;
        if (IsInterlaced(height)) p.Add("resolução nas Opções: só com a tela de 240 linhas (a de 480 é entrelaçada e não troca no jogo)");
        foreach (int w in player.Where(w => !Widths.Contains(w)).Distinct()) p.Add($"resolução nas Opções: largura {w} não existe no PS1 (use {string.Join(", ", Widths)})");
        if (player.Distinct().Count() != player.Count) p.Add("resolução nas Opções: largura repetida");
        return p;
    }

    public static List<string> Validate(int width, int height)
    {
        var p = new List<string>();
        if (!Widths.Contains(width)) p.Add($"resolução: largura {width} não existe no PS1 (use {string.Join(", ", Widths)})");
        if (height is not (240 or 480)) p.Add("resolução: altura 240, ou 480 (entrelaçado)");
        else if (height == 480 && width < 512) p.Add("resolução: 480 linhas (entrelaçado) só com largura 512 ou 640");
        return p;
    }

    /// <summary>O <c>include/screen_config.h</c> do jogo.</summary>
    public static string Header(int width, int height, IReadOnlyList<int>? widths = null) => string.Create(CultureInfo.InvariantCulture, $$"""
/* Gerado pelo PS1 Engine Studio (ScreenMode) a partir do game_flow.json. Não edite à mão. */
#ifndef SCREEN_CONFIG_H
#define SCREEN_CONFIG_H

/* resolução da tela: largura 256/320/368/512/640, altura 240 ou 480 (entrelaçado, um framebuffer só) */
{{WidthBlock(width, widths)}}
#define SCREEN_H {{height}}
#define SCREEN_INTERLACED {{(IsInterlaced(height) ? 1 : 0)}}

/* área da fonte da BIOS (FntOpen): 36 colunas (288 px) centradas; na tela de 256, 30 colunas */
#define FNT_W (SCREEN_W >= 304 ? 288 : SCREEN_W - 16)
#define FNT_COLS (FNT_W / 8)
#define FNT_X ((SCREEN_W - FNT_W) / 2)
#define FNT_Y 16
#define FNT_H (SCREEN_H - 32)

#endif

""").Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>
    /// A largura no C: fixa (SCREEN_W é um número e tudo some na compilação) ou, com larguras para o jogador escolher
    /// nas Opções, a variável g_ScreenW (main.c), com SCREEN_W_MAX para a VRAM e os vetores do tamanho da tela.
    /// </summary>
    private static string WidthBlock(int width, IReadOnlyList<int>? widths)
    {
        const string nl = "\n";
        if (widths is not { Count: > 1 }) return $"#define SCREEN_W {width}{nl}#define SCREEN_W_MAX SCREEN_W{nl}#define SCREEN_WIDTH_COUNT 1";
        return string.Create(CultureInfo.InvariantCulture,
            $"/* o jogador escolhe a largura nas Opções (a 1ª é a do roteiro); a VRAM fica reservada para a maior */{nl}" +
            $"#include <stdint.h>{nl}extern int16_t g_ScreenW;{nl}#define SCREEN_W g_ScreenW{nl}#define SCREEN_W_DEFAULT {widths[0]}{nl}" +
            $"#define SCREEN_W_MAX {widths.Max()}{nl}#define SCREEN_WIDTH_COUNT {widths.Count}{nl}#define SCREEN_WIDTHS {{ {string.Join(", ", widths)} }}");
    }

    public static void WriteToProject(string projectDir, int width, int height, IReadOnlyList<int>? widths = null)
    {
        string p = Path.Combine(projectDir, "include", "screen_config.h");
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        string text = Header(width, height, widths);
        if (!File.Exists(p) || File.ReadAllText(p) != text) File.WriteAllText(p, text);
    }

    /// <summary>
    /// A resolução do projeto (do game_flow.json; padrão 320x240). Com larguras para o jogador escolher, a maior: é a
    /// que a VRAM reserva para as telas e o pior caso da regra de peso.
    /// </summary>
    public static (int Width, int Height) Of(string projectDir)
    {
        GameFlowDef f = GameFlowDef.Load(projectDir);
        return (WidthsOf(f).Max(), f.ScreenHeight);
    }
}
