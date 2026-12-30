using System;
using System.Linq;

namespace Ps1Engine.Core.Silicon;

/// <summary>
/// Presets de atmosfera (neblina da GTE + cor de fundo + FOV) usados pelas salas do jogo. Espelho exato da tabela
/// <c>g_AtmospherePresets</c> de <c>projects/MeuJogoPS1/src/atmosphere.c</c> (o teste <c>AtmospherePresetsTests</c>
/// confere os dois). Distâncias em unidades de profundidade da GTE (1 metro = 1024 no jogo); as distâncias e cores
/// são escolhas artísticas, não valores de hardware. Os registradores vêm de <see cref="Ps1GteDepthQueuing"/>.
/// </summary>
public static class Ps1AtmospherePresets
{
    public const int UnitsPerMeter = 1024;
    public const int DefaultH = 256;
    public const int ScreenHalfWidth = 160;

    public sealed record Preset(byte Id, string Name, int NearZ, int FarZ, int FovDegrees, byte R, byte G, byte B)
    {
        public bool HasFog => NearZ > 0;
    }

    public static readonly Preset[] All =
    [
        new(0, "Limpo", 0, 0, 0, 20, 24, 30),
        new(1, "Silent Hill (neblina)", 4 * UnitsPerMeter, 14 * UnitsPerMeter, 42, 170, 175, 185),
        new(2, "Resident Evil (escuro)", 2 * UnitsPerMeter, 18 * UnitsPerMeter, 0, 8, 8, 12),
        new(3, "MGS (galpão)", 8 * UnitsPerMeter, 26 * UnitsPerMeter, 0, 25, 30, 35),
    ];

    /// <summary>H = (largura/2) / tan(FOV/2), arredondado. O jogo usa o seno inteiro da GTE e pode diferir em ~2.</summary>
    public static int HFromFov(int fovDegrees)
    {
        if (fovDegrees < 10 || fovDegrees > 170) return DefaultH;
        return (int)Math.Round(ScreenHalfWidth / Math.Tan(fovDegrees * Math.PI / 360.0));
    }

    public static int EffectiveH(Preset p) => p.FovDegrees > 0 ? HFromFov(p.FovDegrees) : DefaultH;

    /// <summary>
    /// A atmosfera de uma sala: a predefinição <paramref name="id"/> com a neblina em metros da sala, se houver
    /// (<paramref name="fogFar"/> &gt; 0) e a cor livre, se houver (<paramref name="fogColor"/>); o campo de visão continua
    /// o da predefinição. Igual ao Atmosphere_ApplyRoom do jogo.
    /// </summary>
    public static Preset? ForRoom(byte id, float fogNear, float fogFar, int[]? fogColor = null)
    {
        Preset? p = Array.Find(All, x => x.Id == id);
        if (p == null) return p;
        if (fogFar > 0) p = p with { NearZ = (int)MathF.Round(fogNear * UnitsPerMeter), FarZ = (int)MathF.Round(fogFar * UnitsPerMeter) };
        // a cor livre da sala (23/10) troca a da predefinição, na neblina e no fundo, como o jogo faz
        if (fogColor is { Length: 3 } c && c.All(v => v is >= 0 and <= 255)) p = p with { R = (byte)c[0], G = (byte)c[1], B = (byte)c[2] };
        return p;
    }
}
