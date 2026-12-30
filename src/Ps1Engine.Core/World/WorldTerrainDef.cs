using System.Text.Json.Serialization;

namespace Ps1Engine.Core.World;

/// <summary>
/// O terreno de uma sala aberta (10/11/2026, o Hollow Creek): a altura do chão em cada ponto de uma grade, com os
/// mesmos pontos e o mesmo corte das placas da malha que é desenhada. O jogo tira a altura dos pés (do jogador, dos
/// inimigos, da poça, de tudo o que usa o <c>Collision_GroundY</c>) do triângulo certo dessa grade, em vez das caixas
/// de piso planas. Assim o chão em que se pisa é o chão que se vê: as pernas não afundam no morro e nada flutua.
/// </summary>
/// <remarks>
/// Os pontos: <see cref="X"/> (nx + 1 valores) e <see cref="Z"/> (nz + 1), crescentes, em metros; a grade pode ter as
/// pontas menores (a sala de 30 m com placas de 3 m a partir do zero). <see cref="Y"/>: a altura em metros (negativa =
/// acima do zero, como as posições da cena), (nx + 1) x (nz + 1) valores, o índice <c>ix * (nz + 1) + iz</c>.
/// <see cref="Diagonal"/>: nx x nz valores (índice <c>ix * nz + iz</c>): 0 = a placa partida do canto (x0, z0) ao
/// (x1, z1); 1 = do (x1, z0) ao (x0, z1). Fora da grade o terreno não vale (o chão é o das caixas, como antes).
/// </remarks>
public sealed class WorldTerrainDef
{
    /// <summary>O máximo de placas por lado (a grade do console guarda os lados num byte e procura a placa por um laço).</summary>
    public const int MaxPlacas = 32;

    public float[] X { get; set; } = [];

    public float[] Z { get; set; } = [];

    public float[] Y { get; set; } = [];

    public int[] Diagonal { get; set; } = [];

    [JsonIgnore]
    public int Nx => X.Length - 1;

    [JsonIgnore]
    public int Nz => Z.Length - 1;

    /// <summary>Os problemas da grade (vazia = certa).</summary>
    public List<string> Validate()
    {
        var p = new List<string>();
        if (X.Length < 2 || Z.Length < 2 || X.Length > MaxPlacas + 1 || Z.Length > MaxPlacas + 1)
        {
            p.Add($"terreno: de 1 a {MaxPlacas} placas por lado (x e z com 2 a {MaxPlacas + 1} pontos)");
            return p;
        }
        bool Crescente(float[] v)
        {
            for (int i = 0; i < v.Length; i++)
            {
                if (!float.IsFinite(v[i]) || MathF.Abs(v[i]) > 31) return false;
                if (i > 0 && v[i] - v[i - 1] < 0.25f) return false;
            }
            return true;
        }
        if (!Crescente(X) || !Crescente(Z)) p.Add("terreno: x e z crescentes, de 25 cm em 25 cm no mínimo, dentro de 31 m do centro");
        if (Y.Length != X.Length * Z.Length) p.Add($"terreno: y com {X.Length * Z.Length} alturas ((nx + 1) x (nz + 1))");
        else if (Y.Any(v => !float.IsFinite(v) || MathF.Abs(v) > 8)) p.Add("terreno: as alturas até 8 m do zero");
        if (Diagonal.Length != Nx * Nz || Diagonal.Any(d => d is not (0 or 1))) p.Add($"terreno: diagonal com {Nx * Nz} valores 0 ou 1 (nx x nz)");
        return p;
    }

    /// <summary>
    /// A altura do terreno em (x, z), em metros (negativa = acima do zero), pela placa e pelo triângulo dela; null fora da
    /// grade. A mesma conta do <c>Collision_GroundY</c> do console (em ponto fixo lá).
    /// </summary>
    public float? Altura(float x, float z)
    {
        if (Validate().Count > 0 || x < X[0] || x > X[^1] || z < Z[0] || z > Z[^1]) return null;
        int ix = 0, iz = 0;
        while (ix < Nx - 1 && x >= X[ix + 1]) ix++;
        while (iz < Nz - 1 && z >= Z[iz + 1]) iz++;
        float u = (x - X[ix]) / (X[ix + 1] - X[ix]), v = (z - Z[iz]) / (Z[iz + 1] - Z[iz]);
        float a = Y[ix * (Nz + 1) + iz], b = Y[(ix + 1) * (Nz + 1) + iz], c = Y[(ix + 1) * (Nz + 1) + iz + 1], d = Y[ix * (Nz + 1) + iz + 1];
        return Diagonal[ix * Nz + iz] == 0
            ? (u >= v ? a + u * (b - a) + v * (c - b) : a + u * (c - d) + v * (d - a))
            : (u + v <= 1 ? a + u * (b - a) + v * (d - a) : c + (1 - u) * (d - c) + (1 - v) * (b - c));
    }

    /// <summary>
    /// A regra 19 (12/11/2026, o usuário: "todo o mapa não seja plano"): a sala de céu aberto do PS1 tem relevo de
    /// verdade. O desnível mínimo entre o ponto mais baixo e o mais alto da grade (m).
    /// </summary>
    public const float DesnivelMinimo = 1.5f;

    /// <summary>A encosta mais íngreme numa placa (graus): acima disso o pé sobe "de degrau" e o morro parece parede.</summary>
    public const float InclinacaoMaxima = 24f;

    /// <summary>O desnível da grade em metros (0 se a grade estiver errada).</summary>
    public float Desnivel() => Validate().Count > 0 || Y.Length == 0 ? 0f : Y.Max() - Y.Min();

    /// <summary>A maior inclinação (graus) entre dois cantos vizinhos da grade (as arestas e as diagonais das placas).</summary>
    public float MaiorInclinacao()
    {
        if (Validate().Count > 0) return 0f;
        float maior = 0f;
        float H(int i, int k) => Y[i * (Nz + 1) + k];
        void Ver(float dy, float dist)
        {
            float g = MathF.Atan(MathF.Abs(dy) / dist) * 180f / MathF.PI;
            if (g > maior) maior = g;
        }
        for (int i = 0; i <= Nx; i++)
            for (int k = 0; k <= Nz; k++)
            {
                if (i < Nx) Ver(H(i + 1, k) - H(i, k), X[i + 1] - X[i]);
                if (k < Nz) Ver(H(i, k + 1) - H(i, k), Z[k + 1] - Z[k]);
            }
        return maior;
    }

    /// <summary>
    /// Os problemas do relevo de uma sala de céu aberto (regra 19): sem terreno, plano demais ou íngreme demais. Vazio =
    /// certo. A sala de dentro (sem céu) pode ter o piso plano.
    /// </summary>
    public static List<string> ValidarRelevo(WorldTerrainDef? t)
    {
        var p = new List<string>();
        if (t == null || t.Validate().Count > 0)
        {
            p.Add($"sala de céu aberto sem terreno: o mapa de fora não pode ser plano (regra 19: o \"terreno\" com pelo menos {DesnivelMinimo:0.0} m de desnível)");
            return p;
        }
        float d = t.Desnivel();
        if (d < DesnivelMinimo) p.Add($"o terreno tem só {d:0.00} m de desnível: plano demais (regra 19: pelo menos {DesnivelMinimo:0.0} m entre o mais baixo e o mais alto)");
        float g = t.MaiorInclinacao();
        if (g > InclinacaoMaxima) p.Add($"o terreno tem uma encosta de {g:0} graus: íngreme demais para andar (regra 19: até {InclinacaoMaxima:0} graus por placa)");
        return p;
    }
}
