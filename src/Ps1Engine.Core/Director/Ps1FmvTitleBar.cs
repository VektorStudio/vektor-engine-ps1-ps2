using System;

namespace Ps1Engine.Core.Director;

/// <summary>
/// Famílias de fontes suportadas no renderizador de títulos FMV.
/// </summary>
public enum Ps1FmvFontFamily
{
    ArialSans = 0,
    Ps1Bios = 1,
    GothicCinema = 2,
    ClassicSerif = 3,
    Retro8Bit = 4
}

/// <summary>
/// Alinhamento do parágrafo do título.
/// </summary>
public enum Ps1FmvTextAlign
{
    Left = 0,
    Center = 1,
    Right = 2,
    Justified = 3
}

/// <summary>
/// Transformação de caixa de texto (maiúsculas/minúsculas).
/// </summary>
public enum Ps1FmvTextCasing
{
    Normal = 0,
    Uppercase = 1,
    Lowercase = 2
}

/// <summary>
/// Modificadores de estilo de fonte.
/// </summary>
[Flags]
public enum Ps1FmvTitleStyles : byte
{
    None = 0,
    Bold = 1 << 0,
    Italic = 1 << 1,
    Underline = 1 << 2,
    Strikethrough = 1 << 3
}

/// <summary>
/// Efeitos óticos de renderização do título.
/// </summary>
[Flags]
public enum Ps1FmvTitleEffects : byte
{
    None = 0,
    Shadow = 1 << 0,
    Border = 1 << 1,
    Glow = 1 << 2,
    AnimIn = 1 << 3
}

/// <summary>
/// Modelo de configuração de estilo para títulos e legendas FMV.
/// </summary>
public sealed class Ps1FmvTitleStyle
{
    public Ps1FmvFontFamily FontFamily { get; set; } = Ps1FmvFontFamily.ClassicSerif;
    public int FontSize { get; set; } = 24;
    public ushort TextColorBgr555 { get; set; } = 0x577E; // Dourado Cinema
    public string TextColorHex { get; set; } = "#F9E2AF";
    public Ps1FmvTitleStyles StyleFlags { get; set; } = Ps1FmvTitleStyles.Bold;
    public Ps1FmvTextCasing Casing { get; set; } = Ps1FmvTextCasing.Uppercase;
    public Ps1FmvTextAlign Alignment { get; set; } = Ps1FmvTextAlign.Center;
    public Ps1FmvTitleEffects EffectFlags { get; set; } = Ps1FmvTitleEffects.Shadow | Ps1FmvTitleEffects.Border;
    public int PosX { get; set; } = 160;
    public int PosY { get; set; } = 175;
    public ushort BorderColorBgr555 { get; set; } = 0x0842;
    public int ShadowOffset { get; set; } = 2;
    public ushort AnimDurationFrames { get; set; } = 30;
}

/// <summary>
/// Estado da barra de ferramentas e autoria de títulos FMV.
/// </summary>
public sealed class Ps1FmvTitleBarState
{
    public Ps1FmvTitleStyle Style { get; set; } = new();
    public string Text { get; set; } = "FINAL FANTASY VIII";
    public int SelectedSwatchIndex { get; set; } = 1;
}

/// <summary>
/// Serviço utilitário de conversão e formatação para a barra de títulos FMV.
/// </summary>
public static class Ps1FmvTitleBarService
{
    public static ushort RgbToBgr555(byte r, byte g, byte b)
    {
        ushort r5 = (ushort)((r >> 3) & 0x1F);
        ushort g5 = (ushort)((g >> 3) & 0x1F);
        ushort b5 = (ushort)((b >> 3) & 0x1F);
        return (ushort)(r5 | (g5 << 5) | (b5 << 10));
    }

    public static string FormatDisplayText(string text, Ps1FmvTextCasing casing)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        return casing switch
        {
            Ps1FmvTextCasing.Uppercase => text.ToUpperInvariant(),
            Ps1FmvTextCasing.Lowercase => text.ToLowerInvariant(),
            _ => text
        };
    }
}
