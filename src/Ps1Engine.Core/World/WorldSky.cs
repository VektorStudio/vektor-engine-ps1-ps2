using System.Text.Json.Serialization;

namespace Ps1Engine.Core.World;

/// <summary>
/// O céu da sala (N1 + OoT): suporta o degradê clássico estático E o skybox cúbico estilo Ocarina of Time
/// com nuvens rotativas, espelhamento abaixo do horizonte, Sol com blend diurno/entardecer, Lua noturna,
/// estrelas piscantes e ciclo contínuo de 24h sincronizado com a luz e a neblina da sala.
/// </summary>
public sealed class WorldSkyDef
{
    public const int MaxEstrelas = 96;

    public const byte FlagCicloDiaNoite = 1 << 0;
    public const byte FlagSkyboxNuvens = 1 << 1;
    public const byte FlagMostrarSolELua = 1 << 2;
    public const byte FlagSincronizarLuz = 1 << 3;

    /// <summary>A cor do alto da tela [r, g, b] de 0 a 255 (usada no modo degradê clássico).</summary>
    public int[] Topo { get; set; } = [4, 6, 12];

    /// <summary>A cor no meio do caminho até o horizonte; null = média automática.</summary>
    public int[]? Meio { get; set; }

    /// <summary>Quantas estrelas (0 a <see cref="MaxEstrelas"/>); com chuva ou neve na sala não aparecem.</summary>
    public int Estrelas { get; set; }

    /// <summary>O brilho máximo das estrelas (1 a 255).</summary>
    public int Brilho { get; set; } = 200;

    /// <summary>A semente do sorteio das direções (o mesmo céu em toda partida).</summary>
    public int Semente { get; set; } = 1;

    /// <summary>Verdadeiro = o tempo do dia avança continuamente conforme <see cref="DuracaoDiaSegundos"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CicloDiaNoite { get; set; }

    /// <summary>Hora inicial do dia (0..24; ex.: 10 = manhã clara, 17.5 = pôr do sol, 23 = noite).</summary>
    public float HoraInicial { get; set; } = 10f;

    /// <summary>Duração de 24h em segundos no PS1 (0 = hora fixa; 240..314 = ritmo clássico estilo OoT).</summary>
    public float DuracaoDiaSegundos { get; set; } = 240f;

    /// <summary>Ativa o skybox cúbico rotativo de nuvens com espelhamento abaixo do horizonte.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SkyboxNuvens { get; set; }

    /// <summary>Velocidade de giro do céu/nuvens (0..8; 1.0 ≈ 1 volta completa em 5 min 14 s = 314 s).</summary>
    public float VelocidadeNuvens { get; set; } = 1f;

    /// <summary>Renderiza o Sol (blend dia→entardecer + flare) e a Lua cheia no arco celeste.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool MostrarSolELua { get; set; }

    /// <summary>Sincroniza em tempo real a cor de neblina/horizonte e a luz direcional/ambiente da sala.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SincronizarLuzENeblina { get; set; }

    public WorldSkyDef Clone() => new()
    {
        Topo = [.. Topo],
        Meio = Meio is { } m ? [.. m] : null,
        Estrelas = Estrelas,
        Brilho = Brilho,
        Semente = Semente,
        CicloDiaNoite = CicloDiaNoite,
        HoraInicial = HoraInicial,
        DuracaoDiaSegundos = DuracaoDiaSegundos,
        SkyboxNuvens = SkyboxNuvens,
        VelocidadeNuvens = VelocidadeNuvens,
        MostrarSolELua = MostrarSolELua,
        SincronizarLuzENeblina = SincronizarLuzENeblina,
    };

    public byte FlagsByte()
    {
        byte f = 0;
        if (CicloDiaNoite) f |= FlagCicloDiaNoite;
        if (SkyboxNuvens) f |= FlagSkyboxNuvens;
        if (MostrarSolELua) f |= FlagMostrarSolELua;
        if (SincronizarLuzENeblina) f |= FlagSincronizarLuz;
        return f;
    }

    public static ushort HoraParaU16(float hora)
    {
        float h = hora % 24f;
        if (h < 0f) h += 24f;
        return (ushort)Math.Clamp((int)MathF.Round(h / 24f * 65536f), 0, 65535);
    }

    public static byte VelocidadeNuvensQ4(float vel) =>
        (byte)Math.Clamp((int)MathF.Round(vel * 16f), 0, 128);

    public ushort DuracaoDiaU16() =>
        CicloDiaNoite && float.IsFinite(DuracaoDiaSegundos) && DuracaoDiaSegundos > 0f
            ? (ushort)Math.Clamp((int)MathF.Round(DuracaoDiaSegundos), 1, 7200)
            : (ushort)0;

    public static WorldSkyDef PresetCampoAbertoOot() => new()
    {
        Topo = [38, 86, 212],
        Meio = [126, 178, 250],
        Estrelas = 64,
        Brilho = 220,
        Semente = 7,
        CicloDiaNoite = true,
        HoraInicial = 10f,
        DuracaoDiaSegundos = 240f,
        SkyboxNuvens = true,
        VelocidadeNuvens = 1f,
        MostrarSolELua = true,
        SincronizarLuzENeblina = true,
    };

    public static WorldSkyDef PresetPorDoSol() => new()
    {
        Topo = [78, 52, 118],
        Meio = [232, 118, 54],
        Estrelas = 18,
        Brilho = 140,
        Semente = 7,
        CicloDiaNoite = false,
        HoraInicial = 17.6f,
        DuracaoDiaSegundos = 0f,
        SkyboxNuvens = true,
        VelocidadeNuvens = 1f,
        MostrarSolELua = true,
        SincronizarLuzENeblina = true,
    };

    public static WorldSkyDef PresetNoiteComLua() => new()
    {
        Topo = [6, 12, 44],
        Meio = [14, 34, 98],
        Estrelas = 84,
        Brilho = 235,
        Semente = 7,
        CicloDiaNoite = false,
        HoraInicial = 23f,
        DuracaoDiaSegundos = 0f,
        SkyboxNuvens = true,
        VelocidadeNuvens = 0.8f,
        MostrarSolELua = true,
        SincronizarLuzENeblina = true,
    };

    public static WorldSkyDef PresetAmanhecer() => new()
    {
        Topo = [88, 82, 128],
        Meio = [194, 152, 168],
        Estrelas = 12,
        Brilho = 120,
        Semente = 7,
        CicloDiaNoite = false,
        HoraInicial = 6.0f,
        DuracaoDiaSegundos = 0f,
        SkyboxNuvens = true,
        VelocidadeNuvens = 1f,
        MostrarSolELua = true,
        SincronizarLuzENeblina = true,
    };

    public List<string> Validate()
    {
        var p = new List<string>();
        if (!Cor(Topo)) p.Add("céu: o topo são 3 números de 0 a 255");
        if (Meio != null && !Cor(Meio)) p.Add("céu: o meio são 3 números de 0 a 255 (ou vazio)");
        if (Estrelas is < 0 or > MaxEstrelas) p.Add($"céu: de 0 a {MaxEstrelas} estrelas");
        if (Brilho is < 1 or > 255) p.Add("céu: o brilho das estrelas vai de 1 a 255");
        if (Semente is < 0 or > 65535) p.Add("céu: a semente vai de 0 a 65535");
        if (!float.IsFinite(HoraInicial) || HoraInicial < 0f || HoraInicial > 24f) p.Add("céu: hora inicial deve ficar entre 0 e 24");
        if (!float.IsFinite(DuracaoDiaSegundos) || DuracaoDiaSegundos < 0f || DuracaoDiaSegundos > 7200f) p.Add("céu: duração do dia deve ficar entre 0 e 7200 s");
        if (!float.IsFinite(VelocidadeNuvens) || VelocidadeNuvens < 0f || VelocidadeNuvens > 8f) p.Add("céu: velocidade das nuvens deve ficar entre 0 e 8");
        return p;
    }

    private static bool Cor(int[]? c) => c is { Length: 3 } && c.All(v => v is >= 0 and <= 255);

    /// <summary>A cor como o jogo lê (0x01RRGGBB; 0 = sem).</summary>
    public static uint Codigo(int[]? c) => Cor(c) ? 0x01000000u | ((uint)c![0] << 16) | ((uint)c[1] << 8) | (uint)c[2] : 0u;
}
