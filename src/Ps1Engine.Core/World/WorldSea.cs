namespace Ps1Engine.Core.World;

/// <summary>
/// O mar da sala do PS1 (bloco AQ, 17/11/2026; a análise em docs/pesquisas/2026-11-16_agua_praia_ps1_ps2.md): um
/// retângulo de água OPACA no nível dado (decisão do usuário: sem transparência no PS1), com a textura de 32 x 32 em 4
/// bits refeita a cada quadro pela engine (a grade da onda e as manchas, como no PS2) deslizando com a correnteza, a
/// espuma pontilhada por cima (desligável) e a paleta azul escura (o padrão) ou ciano.
/// </summary>
public sealed class WorldSeaDef
{
    /// <summary>A área [x0, z0, x1, z1] em metros, dentro de 31 m do centro da sala.</summary>
    public float[] Area { get; set; } = [-8, -8, 8, 8];

    /// <summary>A altura da superfície em metros (para cima é positivo).</summary>
    public float Nivel { get; set; }

    /// <summary>"escuro" (o padrão) ou "ciano".</summary>
    public string Paleta { get; set; } = "escuro";

    /// <summary>A espuma pontilhada por cima (false = só a água).</summary>
    public bool Espuma { get; set; } = true;

    /// <summary>A correnteza [x, z] em metros por segundo (até 4).</summary>
    public float[] Correnteza { get; set; } = [0.3f, 0.1f];

    public List<string> Validate()
    {
        var p = new List<string>();
        if (Area is not { Length: 4 } || Area.Any(v => !float.IsFinite(v) || MathF.Abs(v) > 31))
            p.Add("mar: a área são 4 números [x0, z0, x1, z1] em metros, dentro de 31 m do centro");
        else if (MathF.Abs(Area[2] - Area[0]) < 1 || MathF.Abs(Area[3] - Area[1]) < 1)
            p.Add("mar: a área tem pelo menos 1 m de cada lado");
        if (!float.IsFinite(Nivel) || MathF.Abs(Nivel) > 16) p.Add("mar: o nível vai de -16 a 16 m");
        if (Paleta is not ("escuro" or "ciano")) p.Add("mar: a paleta é \"escuro\" ou \"ciano\"");
        if (Correnteza is not { Length: 2 } || Correnteza.Any(v => !float.IsFinite(v) || MathF.Abs(v) > 4))
            p.Add("mar: a correnteza são 2 números [x, z] de -4 a 4 m/s");
        return p;
    }

    /// <summary>
    /// Os 8 números da sala no C (o <c>sea[8]</c> do RoomDefinition): x0, z0, x1, z1 e o nível em unidades (o y do PS1
    /// cresce para baixo: o nível vai negativo), os bits (0x80 ligado, 1 ciano, 2 sem espuma) e a correnteza em unidades
    /// por segundo. Sem mar (ou inválido): tudo zero.
    /// </summary>
    public static short[] Codigo(WorldSeaDef? m)
    {
        if (m == null || m.Validate().Count != 0) return new short[8];
        short U(float v) => (short)WorldBuilder.ToUnits(v);
        return
        [
            U(MathF.Min(m.Area[0], m.Area[2])), U(MathF.Min(m.Area[1], m.Area[3])), U(MathF.Max(m.Area[0], m.Area[2])),
            U(MathF.Max(m.Area[1], m.Area[3])), (short)-WorldBuilder.ToUnits(m.Nivel),
            (short)(0x80 | (m.Paleta == "ciano" ? 1 : 0) | (m.Espuma ? 0 : 2)), U(m.Correnteza[0]), U(m.Correnteza[1]),
        ];
    }
}
