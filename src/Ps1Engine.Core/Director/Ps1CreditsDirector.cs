using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Ps1Engine.Core.Director;

/// <summary>
/// Alinhamento horizontal das linhas de texto dos créditos.
/// </summary>
public enum CreditsAlignment
{
    Center = 0,
    Left = 1,
    Right = 2
}

/// <summary>
/// Estilo visual e tipográfico da linha nos créditos.
/// </summary>
public enum CreditsTextStyle
{
    Normal = 0,
    Title = 1,
    SectionHeader = 2,
    SmallNote = 3
}

/// <summary>
/// Presets de velocidade de rolamento em ponto fixo Q16.16 (60 FPS NTSC).
/// </summary>
public enum CreditsSpeedPreset
{
    Slow = 32768,      // 0.5 px/frame
    Normal = 65536,    // 1.0 px/frame
    Fast = 98304,      // 1.5 px/frame
    VeryFast = 131072  // 2.0 px/frame
}

/// <summary>
/// Presets canônicos de diagramação de créditos de encerramento.
/// </summary>
public enum CreditsLayoutPreset
{
    ClassicCinema = 0,
    DualColumn = 1,
    SpecialThanks = 2
}

/// <summary>
/// Modo de áudio vinculado à rolagem de créditos de encerramento.
/// </summary>
public enum CreditsAudioType
{
    None = 0,
    CdDaTrack = 1,
    SpuVagLoop = 2
}

/// <summary>
/// Linha individual estruturada para exibição no rolo de créditos.
/// </summary>
public sealed class CreditsLineItem
{
    public string Text { get; set; } = string.Empty;
    public CreditsAlignment Alignment { get; set; } = CreditsAlignment.Center;
    public CreditsTextStyle Style { get; set; } = CreditsTextStyle.Normal;
    public int LineSpacingQ16 { get; set; } = 16 * 65536; // 16 pixels em Q16.16
    public ushort ColorBgr555 { get; set; } = 0x7FFF;     // Branco 15-bit (BGR555)

    public int GetLineHeightPx()
    {
        return Style switch
        {
            CreditsTextStyle.Title => 24,
            CreditsTextStyle.SectionHeader => 18,
            CreditsTextStyle.SmallNote => 12,
            _ => 14
        };
    }
}

/// <summary>
/// Estado completo do Submódulo 4 (Rolador de Créditos Finais).
/// </summary>
public sealed class Ps1CreditsDirectorState
{
    public const int DefaultBufferCapacity = 8192;
    public const int DefaultReturnDelayFrames = 180; // 3 segundos a 60 Hz

    public string TextRaw { get; set; } = string.Empty;
    public List<CreditsLineItem> Lines { get; } = new();
    public string BgAudioPath { get; set; } = "cdrom:\\AUDIO\\CREDITS.DA;1";
    public CreditsAudioType AudioType { get; set; } = CreditsAudioType.CdDaTrack;
    public int CdDaTrackNumber { get; set; } = 2;
    public string SpuVagPath { get; set; } = "assets/audio/credits.vag";
    public int VolumeQ12 { get; set; } = 4096; // 1.0 (100% SPU)
    public int FadeOutFrames { get; set; } = 120; // 2 segundos a 60 Hz
    public int ScrollSpeedQ16 { get; set; } = (int)CreditsSpeedPreset.Normal;
    public int CurrentScrollYQ16 { get; set; }
    public int AutoReturnDelayFrames { get; set; } = DefaultReturnDelayFrames;
    public bool AllowSkipWithButton { get; set; } = true;
    public int FastForwardMultiplierQ16 { get; set; } = 3 * 65536; // 3.0x
    public bool IsFastForwarding { get; set; }
    public bool IsPaused { get; set; }
    public int WaitFramesRemaining { get; set; }
    public bool HasFinishedPlayback { get; set; }
    public int ActiveTab { get; set; } // 0 = Roteiro, 1 = Estilo, 2 = Áudio
    public bool IsPreviewScrolling { get; set; }
    public int PreviewFramesElapsed { get; set; }
}

/// <summary>
/// Serviços de cálculo matemático em ponto fixo Q16.16, formatação e exportação C99.
/// </summary>
public static class Ps1CreditsDirectorService
{
    public static void InitDefault(Ps1CreditsDirectorState state)
    {
        if (state == null) return;
        state.ScrollSpeedQ16 = (int)CreditsSpeedPreset.Normal;
        state.CurrentScrollYQ16 = 0;
        state.AutoReturnDelayFrames = Ps1CreditsDirectorState.DefaultReturnDelayFrames;
        state.AllowSkipWithButton = true;
        state.AudioType = CreditsAudioType.CdDaTrack;
        state.CdDaTrackNumber = 2;
        state.SpuVagPath = "assets/audio/credits.vag";
        state.VolumeQ12 = 4096;
        state.FadeOutFrames = 120;
        state.FastForwardMultiplierQ16 = 3 * 65536;
        state.IsFastForwarding = false;
        state.IsPaused = false;
        state.WaitFramesRemaining = 0;
        state.HasFinishedPlayback = false;
        state.IsPreviewScrolling = false;
        state.PreviewFramesElapsed = 0;
        ApplyPreset(state, CreditsLayoutPreset.ClassicCinema);
    }

    public static void ResetScroll(Ps1CreditsDirectorState state)
    {
        if (state == null) return;
        state.CurrentScrollYQ16 = 0;
        state.PreviewFramesElapsed = 0;
        state.WaitFramesRemaining = 0;
        state.HasFinishedPlayback = false;
        state.IsFastForwarding = false;
    }

    public static int CalculateEffectiveSpeedQ16(Ps1CreditsDirectorState state, bool isFastForwardHeld)
    {
        if (state == null || state.IsPaused) return 0;
        if (!isFastForwardHeld) return state.ScrollSpeedQ16;

        long multiplied = ((long)state.ScrollSpeedQ16 * state.FastForwardMultiplierQ16) >> 16;
        return (int)multiplied;
    }

    public static int CalculateTotalHeightQ16(Ps1CreditsDirectorState state)
    {
        if (state == null || state.Lines.Count == 0) return 0;
        int totalQ16 = 0;
        for (int i = 0; i < state.Lines.Count; i++)
        {
            var line = state.Lines[i];
            totalQ16 += line.GetLineHeightPx() * 65536;
            totalQ16 += line.LineSpacingQ16;
        }
        return totalQ16;
    }

    public static void ParseRawTextToLines(Ps1CreditsDirectorState state)
    {
        if (state == null) return;
        state.Lines.Clear();
        if (string.IsNullOrWhiteSpace(state.TextRaw)) return;

        string[] rawLines = state.TextRaw.Split(["\r\n", "\r", "\n"], StringSplitOptions.None);
        for (int i = 0; i < rawLines.Length; i++)
        {
            string trimmed = rawLines[i].Trim();
            var item = new CreditsLineItem();

            if (trimmed.StartsWith("##", StringComparison.Ordinal))
            {
                item.Text = trimmed.TrimStart('#').Trim();
                item.Style = CreditsTextStyle.SectionHeader;
                item.LineSpacingQ16 = 18 * 65536;
                item.ColorBgr555 = 0x03FF; // Dourado/Amarelo
            }
            else if (trimmed.StartsWith('#'))
            {
                item.Text = trimmed.TrimStart('#').Trim();
                item.Style = CreditsTextStyle.Title;
                item.LineSpacingQ16 = 24 * 65536;
                item.ColorBgr555 = 0x7FFF; // Branco brilhante
            }
            else if (trimmed.StartsWith('*'))
            {
                item.Text = trimmed.TrimStart('*').Trim();
                item.Style = CreditsTextStyle.SmallNote;
                item.LineSpacingQ16 = 10 * 65536;
                item.ColorBgr555 = 0x5AD6; // Cinza claro
            }
            else
            {
                item.Text = trimmed;
                item.Style = CreditsTextStyle.Normal;
                item.LineSpacingQ16 = 14 * 65536;
                item.ColorBgr555 = 0x7BEF; // Branco suave
            }

            state.Lines.Add(item);
        }
    }

    public static void ApplyPreset(Ps1CreditsDirectorState state, CreditsLayoutPreset preset)
    {
        if (state == null) return;
        var sb = new StringBuilder();

        switch (preset)
        {
            case CreditsLayoutPreset.ClassicCinema:
                sb.AppendLine("# VEKTOR ENGINE");
                sb.AppendLine("*Criado com a Vektor Engine*");
                sb.AppendLine();
                sb.AppendLine("## PRODUCAO EXECUTIVA");
                sb.AppendLine("Antigravity Games Studio");
                sb.AppendLine();
                sb.AppendLine("## DIRECAO E ENGENHARIA DE SILICIO");
                sb.AppendLine("Samuel Lucas & Equipe MIPS");
                sb.AppendLine();
                sb.AppendLine("## ARTE 3D E TEXTURAS TIM");
                sb.AppendLine("Equipe de Modelagem Retro");
                sb.AppendLine();
                sb.AppendLine("## TRILHA SONORA E SPU ADPCM");
                sb.AppendLine("Compositores de CD-Audio");
                sb.AppendLine();
                sb.AppendLine("# OBRIGADO POR JOGAR!");
                break;

            case CreditsLayoutPreset.DualColumn:
                sb.AppendLine("# CREDITOS DO PROJETO");
                sb.AppendLine();
                sb.AppendLine("## EQUIPE DE DESENVOLVIMENTO");
                sb.AppendLine("Diretor de Jogo ....... Samuel Lucas");
                sb.AppendLine("Engenharia Core ....... Antigravity Team");
                sb.AppendLine("Programacao MIPS ...... PSn00bSDK Clean Room");
                sb.AppendLine("Pipeline Grafica ...... Raylib & Avalonia");
                sb.AppendLine();
                sb.AppendLine("## AGRADECIMENTOS ESPECIAIS");
                sb.AppendLine("Comunidade Retro Homebrew");
                sb.AppendLine("Emuladores DuckStation & PCSX2");
                sb.AppendLine();
                sb.AppendLine("*FIM DE JOGO*");
                break;

            case CreditsLayoutPreset.SpecialThanks:
                sb.AppendLine("# AGRADECIMENTOS E APOIADORES");
                sb.AppendLine();
                sb.AppendLine("## PATROCINADORES E COMUNIDADE");
                sb.AppendLine("A todos os apoiadores e entusiastas do console de 32-bit.");
                sb.AppendLine("Obrigado pelo suporte incondicional durante o desenvolvimento.");
                sb.AppendLine();
                sb.AppendLine("## BIBLIOTECAS DE CODIGO ABERTO");
                sb.AppendLine("PSn00bSDK - Compilacao MIPS R3000A");
                sb.AppendLine("Raylib C99 - Interface Retro");
                sb.AppendLine("Avalonia UI - Desktop Studio");
                sb.AppendLine();
                sb.AppendLine("# 1994 - 2026 RETRO ENGINE");
                break;
        }

        state.TextRaw = sb.ToString();
        ParseRawTextToLines(state);
        ResetScroll(state);
    }

    /// <summary>Texto dentro de aspas no C: barra invertida e aspas escapadas (o caminho do CD tem "\AUDIO\\").</summary>
    private static string CString(string s) => s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);

    public static string GenerateCHeader(Ps1CreditsDirectorState state)
    {
        var sb = new StringBuilder();
        sb.AppendLine("/* ============================================================================ */");
        sb.AppendLine("/* PS1 ENGINE - ROLADOR DE CREDITOS FINAIS (AUTOGERADO PELO STUDIO)            */");
        sb.AppendLine("/* Target: Sony PlayStation 1 (MIPS R3000A / PSn00bSDK) - Zero Float/Malloc    */");
        sb.AppendLine("/* ============================================================================ */");
        sb.AppendLine();
        sb.AppendLine("#ifndef CREDITS_DATA_H");
        sb.AppendLine("#define CREDITS_DATA_H");
        sb.AppendLine();
        sb.AppendLine("#include <stdint.h>");
        sb.AppendLine("#include <stdbool.h>");
        sb.AppendLine("#include \"ps1_opt.h\"");
        sb.AppendLine();
        sb.AppendLine("#ifdef __cplusplus");
        sb.AppendLine("extern \"C\" {");
        sb.AppendLine("#endif");
        sb.AppendLine();
        sb.AppendLine("typedef struct {");
        sb.AppendLine("    const char *text;");
        sb.AppendLine("    uint8_t     alignment;  /* 0=Centro, 1=Esquerda, 2=Direita */");
        sb.AppendLine("    uint8_t     style;      /* 0=Normal, 1=Titulo, 2=Secao, 3=Nota */");
        sb.AppendLine("    int32_t     spacing_q16;");
        sb.AppendLine("    uint16_t    color_bgr555;");
        sb.AppendLine("} PS1_ALIGNED4 Ps1CreditsLine;");
        sb.AppendLine();
        sb.AppendLine("typedef struct {");
        sb.AppendLine("    const Ps1CreditsLine *lines;");
        sb.AppendLine("    uint32_t              line_count;");
        sb.AppendLine("    int32_t               scroll_speed_q16;");
        sb.AppendLine("    int32_t               total_height_q16;");
        sb.AppendLine("    int32_t               auto_return_delay_frames;");
        sb.AppendLine("    bool                  allow_skip;");
        sb.AppendLine("    const char           *bg_audio_path;");
        sb.AppendLine("    uint8_t               audio_type;");
        sb.AppendLine("    uint8_t               cd_da_track;");
        sb.AppendLine("    const char           *spu_vag_path;");
        sb.AppendLine("    int32_t               volume_q12;");
        sb.AppendLine("    int32_t               fade_out_frames;");
        sb.AppendLine("    int32_t               fast_forward_mult_q16;");
        sb.AppendLine("} PS1_ALIGNED4 Ps1CreditsDefinition;");
        sb.AppendLine();
        sb.AppendLine("extern const Ps1CreditsDefinition g_CreditsDefinition;");
        sb.AppendLine();
        sb.AppendLine("#ifdef __cplusplus");
        sb.AppendLine("}");
        sb.AppendLine("#endif");
        sb.AppendLine();
        sb.AppendLine("#endif /* CREDITS_DATA_H */");
        return sb.ToString();
    }

    public static string GenerateCSource(Ps1CreditsDirectorState state)
    {
        if (state == null) return string.Empty;
        var sb = new StringBuilder();
        sb.AppendLine("/* ============================================================================ */");
        sb.AppendLine("/* PS1 ENGINE - ROLADOR DE CREDITOS FINAIS (AUTOGERADO PELO STUDIO)            */");
        sb.AppendLine("/* Target: Sony PlayStation 1 (MIPS R3000A / PSn00bSDK) - Zero Float/Malloc    */");
        sb.AppendLine("/* ============================================================================ */");
        sb.AppendLine();
        sb.AppendLine("#include \"credits_data.h\"");
        sb.AppendLine();

        int count = state.Lines.Count;
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
            "static const Ps1CreditsLine s_CreditsLines[{0}] __attribute__((aligned(4))) = {{", Math.Max(1, count)));

        for (int i = 0; i < count; i++)
        {
            var l = state.Lines[i];
            string safeText = CString(Ps1Engine.Core.World.GameFlowDef.ForBiosFont(l.Text)); // a fonte da BIOS não tem acento
            string comma = (i == count - 1) ? "" : ",";
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "    {{ \"{0}\", {1}, {2}, {3}, 0x{4:X4} }}{5}",
                safeText, (byte)l.Alignment, (byte)l.Style, l.LineSpacingQ16, l.ColorBgr555, comma));
        }

        if (count == 0)
        {
            sb.AppendLine("    { \"\", 0, 0, 0, 0x7FFF }");
        }

        sb.AppendLine("};");
        sb.AppendLine();

        int totalH = CalculateTotalHeightQ16(state);
        sb.AppendLine("const Ps1CreditsDefinition g_CreditsDefinition __attribute__((aligned(4))) = {");
        sb.AppendLine("    s_CreditsLines,");
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "    {0},", count));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "    {0}, /* scroll_speed_q16 */", state.ScrollSpeedQ16));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "    {0}, /* total_height_q16 */", totalH));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "    {0}, /* auto_return_delay_frames */", state.AutoReturnDelayFrames));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "    {0},", state.AllowSkipWithButton ? "true" : "false"));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "    \"{0}\",", CString(state.BgAudioPath)));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "    {0}, /* audio_type */", (byte)state.AudioType));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "    {0}, /* cd_da_track */", state.CdDaTrackNumber));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "    \"{0}\",", CString(state.SpuVagPath)));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "    {0}, /* volume_q12 */", state.VolumeQ12));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "    {0}, /* fade_out_frames */", state.FadeOutFrames));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "    {0}  /* fast_forward_mult_q16 */", state.FastForwardMultiplierQ16));
        sb.AppendLine("};");
        return sb.ToString();
    }

    /// <summary>
    /// Grava include/credits_data.h e src/credits_data.c no projeto. Devolve false só para entrada inválida;
    /// erros de disco sobem como exceção (antes eram engolidos e o Studio anunciava sucesso, DT-29).
    /// </summary>
    public static bool BakeCreditsToProject(Ps1CreditsDirectorState state, string projectRoot)
    {
        if (state == null || string.IsNullOrWhiteSpace(projectRoot)) return false;
        string hCode = GenerateCHeader(state);
        string cCode = GenerateCSource(state);
        string incDir = System.IO.Path.Combine(projectRoot, "include");
        string srcDir = System.IO.Path.Combine(projectRoot, "src");
        System.IO.Directory.CreateDirectory(incDir);
        System.IO.Directory.CreateDirectory(srcDir);
        System.IO.File.WriteAllText(System.IO.Path.Combine(incDir, "credits_data.h"), hCode, Encoding.UTF8);
        System.IO.File.WriteAllText(System.IO.Path.Combine(srcDir, "credits_data.c"), cCode, Encoding.UTF8);
        return true;
    }
}
