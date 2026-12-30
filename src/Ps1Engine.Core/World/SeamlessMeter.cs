using System.Globalization;
using System.Numerics;

namespace Ps1Engine.Core.World;

/// <summary>
/// Item 59d: as contas do Studio para a porta sem tela de carregamento. A abertura (o retângulo de pé no meio do lado
/// mais fino da caixa da porta, em metros, como o <see cref="WorldBuilder.SeamlessLink"/> faz em unidades) e o medidor:
/// quanto o jogo leva para ler a sala de lá (a procura medida no gate mais os bytes no drive 2x) contra quanto o jogador
/// leva correndo da chegada mais perto da sala até a porta.
/// </summary>
public static class SeamlessMeter
{
    /// <summary>
    /// A procura no disco, medida no gate (item 58, 0): ler a sala 2 do jogo de exemplo (14 KB) levou ~92 vblanks, quase
    /// tudo a cabeça voltando da faixa de música; os bytes em si levam ~3.
    /// </summary>
    public const double SeekSeconds = 1.5;

    /// <summary>O drive 2x: 300 KB por segundo.</summary>
    public const double BytesPerSecond = 300.0 * 1024;

    /// <summary>O jogador correndo (o INPUTPLAY do gate: 4 m/s).</summary>
    public const double RunMetersPerSecond = 4.0;

    /// <summary>O tempo de ler a sala de lá, em segundos.</summary>
    public static double ReadSeconds(long bytes) => SeekSeconds + Math.Max(0, bytes) / BytesPerSecond;

    /// <summary>A abertura em metros: uma caixa achatada (o retângulo de pé) no meio do lado mais fino da caixa da porta.</summary>
    public static (Vector3 Min, Vector3 Max) Opening(float[] min, float[] max)
    {
        ArgumentNullException.ThrowIfNull(min);
        ArgumentNullException.ThrowIfNull(max);
        bool alongX = max[0] - min[0] <= max[2] - min[2];
        if (alongX)
        {
            float mid = (min[0] + max[0]) / 2;
            return (new Vector3(mid, min[1], min[2]), new Vector3(mid, max[1], max[2]));
        }
        float midZ = (min[2] + max[2]) / 2;
        return (new Vector3(min[0], min[1], midZ), new Vector3(max[0], max[1], midZ));
    }

    /// <summary>O tempo correndo, em segundos, da chegada mais perto (no chão) até o centro da porta; sem chegada, null.</summary>
    public static double? WalkSeconds(IEnumerable<float[]> spawns, float[] min, float[] max)
    {
        ArgumentNullException.ThrowIfNull(spawns);
        var c = new Vector2((min[0] + max[0]) / 2, (min[2] + max[2]) / 2);
        double? best = null;
        foreach (float[] s in spawns)
        {
            double d = Vector2.Distance(new Vector2(s[0], s[2]), c);
            if (best == null || d < best) best = d;
        }
        return best / RunMetersPerSecond;
    }

    /// <summary>O texto do medidor no painel da sala.</summary>
    public static string Describe(long bytes, double? walk)
    {
        double read = ReadSeconds(bytes);
        string r = string.Create(CultureInfo.InvariantCulture, $"Ler a sala de lá: ~{read:0.0} s ({bytes / 1024.0:0} KB do modelo + {SeekSeconds:0.0} s de procura no disco, medida).");
        if (walk == null) return r + " Sem chegada nesta sala para medir o tempo até a porta.";
        string w = string.Create(CultureInfo.InvariantCulture, $" Da chegada mais perto até a porta: ~{walk:0.0} s correndo.");
        return read <= walk
            ? r + w + " ✔ Dá tempo: a sala de lá chega antes do jogador."
            : r + w + " ⚠ A leitura demora mais: a abertura mostra o fundo até a sala chegar (afaste a porta da chegada ou deixe a sala de lá menor).";
    }
}
