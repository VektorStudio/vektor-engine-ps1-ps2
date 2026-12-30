using System.Numerics;

namespace Ps1Engine.Core.World;

public readonly record struct SkyRgb(byte R, byte G, byte B);

public readonly record struct SkySample(
    SkyRgb Zenith,
    SkyRgb Mid,
    SkyRgb Horizon,
    SkyRgb CloudTint,
    SkyRgb SunColor,
    SkyRgb AmbientColor,
    float EveningBlend,
    float StarAlpha,
    float SunAlpha,
    float MoonAlpha,
    Vector3 SunDirection,
    Vector3 MoonDirection,
    Vector3 LightDirection,
    string PeriodoNome);

/// <summary>
/// Ciclo dia/noite estilo The Legend of Zelda: Ocarina of Time:
/// 4 keyframes principais (Daytime, Sunset, Night, Sunrise) interpolados por cross-fade suave,
/// com blend de textura do Sol (Daytime → Evening) e arcos opostos do Sol (6h..18h) e da Lua (18h..6h).
/// </summary>
public static class SkyCycleMath
{
    private readonly record struct PeriodColors(
        SkyRgb Zenith,
        SkyRgb Mid,
        SkyRgb Horizon,
        SkyRgb CloudTint,
        SkyRgb SunColor,
        SkyRgb Ambient,
        float StarAlpha);

    private static readonly PeriodColors Daytime = new(
        new(38, 86, 212),
        new(126, 178, 250),
        new(205, 226, 250),
        new(255, 255, 255),
        new(255, 252, 232),
        new(128, 128, 134),
        0f);

    private static readonly PeriodColors Sunset = new(
        new(78, 52, 118),
        new(232, 118, 54),
        new(248, 168, 92),
        new(244, 172, 132),
        new(255, 138, 52),
        new(112, 82, 74),
        0.15f);

    private static readonly PeriodColors Night = new(
        new(6, 12, 44),
        new(14, 34, 98),
        new(22, 46, 112),
        new(96, 114, 168),
        new(208, 218, 240),
        new(48, 58, 94),
        1f);

    private static readonly PeriodColors Sunrise = new(
        new(88, 82, 128),
        new(194, 152, 168),
        new(228, 198, 206),
        new(236, 212, 218),
        new(255, 216, 180),
        new(104, 96, 114),
        0.1f);

    public static SkySample Sample(float hora24)
    {
        float h = hora24 % 24f;
        if (h < 0f) h += 24f;

        PeriodColors a, b;
        float t;
        string nome;

        if (h >= 8.0f && h < 15.5f)
        {
            a = b = Daytime;
            t = 0f;
            nome = "Dia";
        }
        else if (h >= 15.5f && h < 17.5f)
        {
            a = Daytime;
            b = Sunset;
            t = (h - 15.5f) / 2.0f;
            nome = "Entardecer";
        }
        else if (h >= 17.5f && h < 18.25f)
        {
            a = b = Sunset;
            t = 0f;
            nome = "Pôr do sol";
        }
        else if (h >= 18.25f && h < 19.5f)
        {
            a = Sunset;
            b = Night;
            t = (h - 18.25f) / 1.25f;
            nome = "Anoitecer";
        }
        else if (h >= 19.5f || h < 4.0f)
        {
            a = b = Night;
            t = 0f;
            nome = "Noite";
        }
        else if (h >= 4.0f && h < 5.5f)
        {
            a = Night;
            b = Sunrise;
            t = (h - 4.0f) / 1.5f;
            nome = "Madrugada";
        }
        else if (h >= 5.5f && h < 6.25f)
        {
            a = b = Sunrise;
            t = 0f;
            nome = "Amanhecer";
        }
        else
        {
            a = Sunrise;
            b = Daytime;
            t = (h - 6.25f) / 1.75f;
            nome = "Manhã";
        }

        // Blend da textura do Sol (Daytime -> Evening: 15h30 = 0%, 18h00 = 100%, mantendo laranja na descida)
        float eveningBlend = h switch
        {
            >= 15.5f and <= 18.0f => (h - 15.5f) / 2.5f,
            > 18.0f and < 20.0f => 1f,
            >= 5.0f and < 8.0f => 1f - (h - 5.0f) / 3.0f,
            _ => 0f,
        };

        // Arco solar (nasce leste +X às 6h, zênite -Y PS1 ao 12h, põe oeste -X às 18h)
        // Eixo PS1 tem Y para baixo => altura acima do horizonte tem vy negativo.
        float sunPhase = (h - 6f) / 12f * MathF.PI;
        float sunSin = MathF.Sin(sunPhase);
        float sunCos = MathF.Cos(sunPhase);
        Vector3 sunDir = Vector3.Normalize(new Vector3(sunCos * 0.92f, -sunSin, -0.36f));
        float sunAlpha = Math.Clamp((-sunDir.Y + 0.14f) / 0.28f, 0f, 1f);

        // Lua exatamente oposta ao Sol (visível entre ~18h e ~6h)
        Vector3 moonDir = Vector3.Normalize(new Vector3(-sunDir.X, -sunDir.Y, -sunDir.Z));
        float moonAlpha = Math.Clamp((-moonDir.Y + 0.12f) / 0.28f, 0f, 1f);

        Vector3 lightDir = sunAlpha >= 0.25f ? sunDir : moonDir;

        return new SkySample(
            Mix(a.Zenith, b.Zenith, t),
            Mix(a.Mid, b.Mid, t),
            Mix(a.Horizon, b.Horizon, t),
            Mix(a.CloudTint, b.CloudTint, t),
            Mix(a.SunColor, b.SunColor, t),
            Mix(a.Ambient, b.Ambient, t),
            Math.Clamp(eveningBlend, 0f, 1f),
            Math.Clamp(Lerp(a.StarAlpha, b.StarAlpha, t), 0f, 1f),
            sunAlpha,
            moonAlpha,
            sunDir,
            moonDir,
            lightDir,
            nome);
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    private static SkyRgb Mix(SkyRgb a, SkyRgb b, float t) => new(
        (byte)Math.Clamp((int)MathF.Round(Lerp(a.R, b.R, t)), 0, 255),
        (byte)Math.Clamp((int)MathF.Round(Lerp(a.G, b.G, t)), 0, 255),
        (byte)Math.Clamp((int)MathF.Round(Lerp(a.B, b.B, t)), 0, 255));
}
