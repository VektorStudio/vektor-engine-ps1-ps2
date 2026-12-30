namespace Ps1Engine.Core.World;

/// <summary>
/// Luz pontual (poste, lâmpada, tocha): posição em metros (mundo da sala, Y para baixo), alcance em metros e cor/força
/// por canal em %. Ilumina as faces viradas para ela até o alcance, mais forte perto (queda suave: (1 − d²/r²)²).
/// </summary>
public sealed class PointLightDef
{
    public float[] Position { get; set; } = [0, -2, 0];
    public float Radius { get; set; } = 5;
    public int[] Color { get; set; } = [150, 125, 60];

    /// <summary>
    /// Com a luz assada (A1): a luz "ligável" fica fora do cálculo do PC e o console continua acendendo ela em tempo real
    /// (o script pode apagar com apagar_luz); a fixa (o padrão) entra na luz assada, com sombra e rebatimento.
    /// </summary>
    public bool Ligavel { get; set; }

    public PointLightDef Clone() => new() { Position = [.. Position], Radius = Radius, Color = [.. Color], Ligavel = Ligavel };

    public List<string> Validate()
    {
        var p = new List<string>();
        if (Position is not { Length: 3 } || Position.Any(v => !float.IsFinite(v) || MathF.Abs(v) > 31)) p.Add("posição: 3 números em metros (até 31 m do centro)");
        if (!float.IsFinite(Radius) || Radius < 0.5f || Radius > 16) p.Add("alcance de 0,5 a 16 m");
        if (Color is not { Length: 3 } || Color.Any(c => c is < 0 or > 200)) p.Add("cor: 3 números de 0 a 200 (%)");
        return p;
    }

    /// <summary>Tipos de luz pontual prontos (o usuário ajusta depois).</summary>
    public static readonly (string Name, PointLightDef Light)[] Presets =
    [
        ("Poste (amarela)", new PointLightDef { Radius = 5, Color = [150, 125, 60] }),
        ("Lâmpada (branca)", new PointLightDef { Radius = 4, Color = [70, 70, 70] }),
        ("Tocha (laranja)", new PointLightDef { Radius = 3, Color = [90, 50, 15] }),
        ("Neon (azul)", new PointLightDef { Radius = 3, Color = [25, 45, 95] }),
        ("Alarme (vermelha)", new PointLightDef { Radius = 5, Color = [100, 15, 10] }),
    ];
}

/// <summary>Luz pontual para o C: posição e alcance em unidades do mundo (1 m = 1024), cor por canal em Q12.</summary>
public sealed record PointLightExport(short[] Position, ushort Radius, ushort[] Color, ushort Flags = 0)
{
    /// <summary>O bit da luz que já está na luz assada da sala (A2): o cenário não soma de novo; os modelos somam.</summary>
    public const ushort FlagAssada = 1;

    public static PointLightExport From(PointLightDef p) => From(p, false);

    public static PointLightExport From(PointLightDef p, bool assada)
    {
        static short U(float m) => (short)MathF.Round(m * 1024);
        static ushort Q(int pct) => (ushort)(pct * 4096 / 100);
        return new PointLightExport([U(p.Position[0]), U(p.Position[1]), U(p.Position[2])], (ushort)MathF.Round(p.Radius * 1024),
            [Q(p.Color[0]), Q(p.Color[1]), Q(p.Color[2])], assada ? FlagAssada : (ushort)0);
    }
}

/// <summary>
/// A conta INTEIRA das luzes pontuais, igual à do room_render.c (a Prévia PS1, os testes e o verify.py usam a mesma).
/// Sem raiz quadrada e sem divisão por triângulo: a distância fica ao quadrado e o 1/r² é calculado uma vez por sala.
/// <list type="bullet">
/// <item>centro do triângulo: (v0 + v1 + v2) · 21845 >> 16 (≈ /3, sem divisão);</item>
/// <item>longe (|dx|, |dy| ou |dz| ≥ r, ou d² ≥ r²) ou face de costas para a luz (n · (luz − centro) ≤ 0): nada;</item>
/// <item>t = (d² >> 10) · inv >> 16, com inv = 2²⁸ / (r² >> 10) (t = d²/r² em Q12); a = (4096 − t)² >> 12;</item>
/// <item>cada canal soma cor · a >> 12 à luz ambiente da face.</item>
/// </list>
/// </summary>
public static class PointLightMath
{
    public const int AllLights = 0xFF;

    /// <summary>2²⁸ / (r² >> 10), o "1/r²" da sala (r em unidades, de 512 a 16384).</summary>
    public static uint InvR2(int radius) => 268435456u / (uint)((radius * radius) >> 10);

    public static int[] Centroid(int[] a, int[] b, int[] c) =>
        [((a[0] + b[0] + c[0]) * 21845) >> 16, ((a[1] + b[1] + c[1]) * 21845) >> 16, ((a[2] + b[2] + c[2]) * 21845) >> 16];

    /// <summary>Força (Q12, 0..4096) da luz no ponto; <paramref name="normal"/> (Q12) ou null = sem teste de lado (modelos inteiros).</summary>
    public static int Attenuation(PointLightExport p, int[] at, short[]? normal)
    {
        int r = p.Radius;
        int dx = at[0] - p.Position[0], dy = at[1] - p.Position[1], dz = at[2] - p.Position[2];
        if (dx <= -r || dx >= r || dy <= -r || dy >= r || dz <= -r || dz >= r) return 0;
        int d2 = dx * dx + dy * dy + dz * dz;
        if (d2 >= r * r) return 0;
        if (normal != null && -(normal[0] * dx + normal[1] * dy + normal[2] * dz) <= 0) return 0;
        int t = (int)(((uint)(d2 >> 10) * InvR2(r)) >> 16);
        int a = 4096 - t;
        if (a < 0) a = 0;
        return (a * a) >> 12;
    }

    /// <summary>Luz somada das luzes pontuais (Q12 por canal) no ponto.</summary>
    public static int[] Sum(RoomLightExport light, int[] at, short[]? normal, int mask)
    {
        int[] add = new int[3];
        for (int i = 0; i < light.Points.Count; i++)
        {
            if ((mask & (1 << i)) == 0) continue;
            int a = Attenuation(light.Points[i], at, normal);
            if (a == 0) continue;
            for (int k = 0; k < 3; k++) add[k] += (light.Points[i].Color[k] * a) >> 12;
        }
        return add;
    }

    /// <summary>Cor final de uma face do cenário (normal Q12 no mundo, centro em unidades), como o ctx_light do jogo.</summary>
    public static (byte R, byte G, byte B) Shade(RoomLightExport light, byte[] rgb, short[] normal, int[] centroid, int mask)
    {
        int d = (normal[0] * light.Direction[0] + normal[1] * light.Direction[1] + normal[2] * light.Direction[2]) >> 12;
        d = Math.Clamp(d, 0, 4096);
        int[] add = Sum(light, centroid, normal, mask);
        byte C(int k)
        {
            int s = light.Ambient[k] + ((light.Color[k] * d) >> 12) + add[k];
            return (byte)Math.Min(255, (rgb[k] * s) >> 12);
        }
        return (C(0), C(1), C(2));
    }
}
