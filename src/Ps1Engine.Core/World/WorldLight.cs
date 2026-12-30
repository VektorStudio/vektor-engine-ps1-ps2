using System.Numerics;

namespace Ps1Engine.Core.World;

/// <summary>
/// Luz de uma sala: uma luz direcional (de onde vem, cor/força por canal) e a luz ambiente (por canal). Cor da face no
/// jogo = cor de base × (ambiente + luz × cos), por canal, com o cosseno entre a normal e a direção da luz (só o lado
/// iluminado). Porcentagens de 0 a 200 (100 = a cor de base inteira). O padrão (50 + 50) é a luz que o jogo sempre usou.
/// </summary>
public sealed class WorldLightDef
{
    /// <summary>Direção que aponta PARA a luz (eixos do PS1: Y para baixo, então "de cima" tem Y negativo).</summary>
    public float[] Direction { get; set; } = [1241f / 4096f, -3310f / 4096f, -2069f / 4096f];

    /// <summary>Força da luz direcional por canal (R, G, B), em %.</summary>
    public int[] Color { get; set; } = [50, 50, 50];

    /// <summary>Luz ambiente (que chega em todo lado) por canal, em %.</summary>
    public int[] Ambient { get; set; } = [50, 50, 50];

    /// <summary>Luzes pontuais da sala (poste, lâmpada, tocha), no máximo <see cref="MaxPoints"/>.</summary>
    public List<PointLightDef> Points { get; set; } = [];

    /// <summary>Limite de luzes pontuais por sala (cada uma custa processador do PS1 nos triângulos perto dela).</summary>
    public const int MaxPoints = 4;

    public WorldLightDef Clone() => new() { Direction = [.. Direction], Color = [.. Color], Ambient = [.. Ambient], Points = Points.Select(p => p.Clone()).ToList() };

    public List<string> Validate()
    {
        var p = new List<string>();
        if (Direction is not { Length: 3 } || new Vector3(Direction[0], Direction[1], Direction[2]).LengthSquared() < 1e-6f) p.Add("direção da luz precisa de 3 números (não todos zero)");
        if (Color is not { Length: 3 } || Color.Any(c => c is < 0 or > 200)) p.Add("cor da luz: 3 números de 0 a 200 (%)");
        if (Ambient is not { Length: 3 } || Ambient.Any(c => c is < 0 or > 200)) p.Add("luz ambiente: 3 números de 0 a 200 (%)");
        if (Points is null)
        {
            p.Add("lista de luzes pontuais ausente");
            return p;
        }
        if (Points.Count > MaxPoints) p.Add($"no máximo {MaxPoints} luzes pontuais por sala (tem {Points.Count})");
        for (int i = 0; i < Points.Count; i++)
        {
            foreach (string e in Points[i].Validate()) p.Add($"luz pontual {i + 1}: {e}");
        }
        return p;
    }

    public Vector3 DirectionVector() => Vector3.Normalize(new Vector3(Direction[0], Direction[1], Direction[2]));

    /// <summary>Direção a partir de ângulos: giro (graus, 0 = luz vindo de +Z) e altura (graus acima do horizonte).</summary>
    public static float[] FromAngles(float yawDeg, float heightDeg)
    {
        float y = yawDeg * MathF.PI / 180f, h = heightDeg * MathF.PI / 180f;
        return [MathF.Cos(h) * MathF.Sin(y), -MathF.Sin(h), MathF.Cos(h) * MathF.Cos(y)];
    }

    /// <summary>Os ângulos (giro, altura) da direção, para mostrar no Studio.</summary>
    public (float Yaw, float Height) Angles()
    {
        Vector3 d = DirectionVector();
        return (MathF.Atan2(d.X, d.Z) * 180f / MathF.PI, MathF.Asin(Math.Clamp(-d.Y, -1, 1)) * 180f / MathF.PI);
    }

    /// <summary>Cor final (0..255) de uma face com cor de base e normal (unitária), como o room_render.c calcula.</summary>
    public (byte R, byte G, byte B) Shade(byte r, byte g, byte b, Vector3 normal)
    {
        float d = Math.Clamp(Vector3.Dot(normal, DirectionVector()), 0f, 1f);
        byte C(byte c, int i) => (byte)Math.Clamp((int)(c * (Ambient[i] + Color[i] * d) / 100f), 0, 255);
        return (C(r, 0), C(g, 1), C(b, 2));
    }

    /// <summary>
    /// Cor final de um triângulo do cenário (vértices em metros, no mundo) com a luz da sala e as luzes pontuais, com a
    /// MESMA conta inteira do room_render.c (<see cref="PointLightMath"/>).
    /// </summary>
    public (byte R, byte G, byte B) ShadeScenery(byte r, byte g, byte b, Vector3 w0, Vector3 w1, Vector3 w2)
    {
        Vector3 n = Vector3.Cross(w1 - w0, w2 - w0);
        float len = n.Length();
        if (len > 0) n /= len;
        short[] nq = [(short)MathF.Round(n.X * 4096), (short)MathF.Round(n.Y * 4096), (short)MathF.Round(n.Z * 4096)];
        static int U(float m) => (int)MathF.Round(m * 1024);
        int[] c = PointLightMath.Centroid([U(w0.X), U(w0.Y), U(w0.Z)], [U(w1.X), U(w1.Y), U(w1.Z)], [U(w2.X), U(w2.Y), U(w2.Z)]);
        return PointLightMath.Shade(RoomLightExport.From(this), [r, g, b], nq, c, PointLightMath.AllLights);
    }

    /// <summary>
    /// Cor de uma face do cenário num vértice (metros, no mundo), com a normal unitária: a conta da luz pronta do jogo
    /// (room_render.c, lit_cache_build), que guarda a cor de cada vértice e deixa a GPU fazer o degradê.
    /// </summary>
    public (byte R, byte G, byte B) ShadeAt(byte r, byte g, byte b, Vector3 normal, Vector3 point)
    {
        short[] nq = [(short)MathF.Round(normal.X * 4096), (short)MathF.Round(normal.Y * 4096), (short)MathF.Round(normal.Z * 4096)];
        int[] at = [(int)MathF.Round(point.X * 1024), (int)MathF.Round(point.Y * 1024), (int)MathF.Round(point.Z * 1024)];
        return PointLightMath.Shade(RoomLightExport.From(this), [r, g, b], nq, at, PointLightMath.AllLights);
    }

    /// <summary>
    /// Cor de uma face de modelo (entidade ou personagem): a luz da sala pela normal e as luzes pontuais pela posição do
    /// modelo (o jogo calcula uma vez por modelo e soma na luz ambiente dele).
    /// </summary>
    public (byte R, byte G, byte B) ShadeModel(byte r, byte g, byte b, Vector3 normal, Vector3 origin)
    {
        RoomLightExport L = RoomLightExport.From(this);
        int[] add = PointLightMath.Sum(L, [(int)MathF.Round(origin.X * 1024), (int)MathF.Round(origin.Y * 1024), (int)MathF.Round(origin.Z * 1024)], null, PointLightMath.AllLights);
        float d = Math.Clamp(Vector3.Dot(normal, DirectionVector()), 0f, 1f);
        byte C(byte c, int i) => (byte)Math.Clamp((int)(c * (L.Ambient[i] + add[i] + L.Color[i] * d) / 4096f), 0, 255);
        return (C(r, 0), C(g, 1), C(b, 2));
    }

    /// <summary>Predefinições de luz (o usuário ajusta depois).</summary>
    public static readonly (string Name, WorldLightDef Light)[] Presets =
    [
        ("Padrão (dia neutro)", new WorldLightDef()),
        ("Interior quente (lâmpada)", new WorldLightDef { Direction = FromAngles(150, 80), Color = [70, 55, 35], Ambient = [35, 28, 22] }),
        ("Noite azulada", new WorldLightDef { Direction = FromAngles(120, 40), Color = [30, 38, 60], Ambient = [18, 20, 32] }),
        ("Caverna escura", new WorldLightDef { Direction = FromAngles(160, 70), Color = [40, 32, 25], Ambient = [12, 10, 10] }),
        ("Meio-dia forte", new WorldLightDef { Direction = FromAngles(140, 75), Color = [75, 72, 65], Ambient = [55, 55, 52] }),
        ("Terror vermelho", new WorldLightDef { Direction = FromAngles(170, 60), Color = [60, 15, 12], Ambient = [25, 8, 8] }),
    ];
}
