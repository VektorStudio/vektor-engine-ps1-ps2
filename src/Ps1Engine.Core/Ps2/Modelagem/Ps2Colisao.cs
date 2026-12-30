using System.Numerics;
using System.Text.Json;

namespace Ps1Engine.Core.Ps2.Modelagem;

/// <summary>
/// As caixas de colisão de um objeto (DT-112): o <c>colisao.json</c> na pasta do objeto (assets/ia/&lt;nome&gt;), gravado
/// pela planta baixa (cada parede é uma caixa). No PS2, o objeto com caixas colide uma a uma no lugar da caixa que envolve
/// o objeto inteiro (que deixaria a sala maciça). As caixas ficam no espaço do modelo do PS2 (Y para cima) e o arquivo
/// guarda a caixa do modelo na hora em que foi gravado: se o modelo mudar de tamanho depois, as caixas acompanham.
/// </summary>
public static class Ps2Colisao
{
    public const string Arquivo = "colisao.json";

    /// <summary>O máximo de caixas por objeto (o jogador do PS2 aceita 72 caixas por sala, com as dos outros objetos).</summary>
    public const int MaxCaixas = 48;

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    /// <summary>MJ5: as caixas tiradas da malha por objeto (o resto da sala divide as 72 do jogador).</summary>
    public const int MaxCaixasDaMalha = 12;

    /// <summary>MJ5: abaixo deste lado (m, em X e em Z) o objeto fica com a caixa inteira (um banco, um poste).</summary>
    public const float LadoMinimoDaMalha = 2f;

    /// <summary>
    /// MJ5 (27/11/2026): as caixas de colisão tiradas da malha de um objeto grande sem <c>colisao.json</c> (uma casa, um
    /// muro em L), para ele não virar um bloco maciço. A malha (triângulos soltos, no espaço do modelo do PS2) é marcada
    /// numa grade de 25 cm, sem a camada de baixo (o piso, onde o jogador pisa); as células marcadas viram caixas pela
    /// junção gulosa (X, depois Z, depois Y). Com mais de <see cref="MaxCaixasDaMalha"/> caixas, a grade engrossa (até
    /// 2 m); se ainda não couber, ou se o objeto é pequeno, devolve null (fica a caixa inteira) e o motivo.
    /// </summary>
    public static List<float[]>? DaMalha(IReadOnlyList<Vector3> pos, out string? motivo) => DaMalha(pos, out motivo, null);

    /// <summary>MJ5: a inclinação do piso que vira rampa (graus); fora disso é chão (caixa) ou parede.</summary>
    public const float RampaMinGraus = 8f, RampaMaxGraus = 50f;

    /// <summary>MJ5: a rampa começa no chão do objeto (o pé até um degrau acima do piso): o telhado inclinado não é rampa.</summary>
    public const float RampaPeMaximo = 0.35f;

    /// <summary>O sentido em que a rampa sobe, os valores do <c>JOG_RAMPA_*</c> do jogador do PS2 (jogador.h).</summary>
    public const int RampaMaisX = 1, RampaMenosX = 2, RampaMaisZ = 3, RampaMenosZ = 4;

    /// <summary>
    /// MJ5: as caixas e as rampas da malha. Com <paramref name="rampas"/>, o piso inclinado que parte do chão vira rampa
    /// (x0, y0, z0, x1, y1, z1, sentido: o topo sobe de y0 a y1 no sentido <c>JOG_RAMPA_*</c>) e sai da grade, com os
    /// triângulos que ficam dentro dela (as laterais, o fundo); rampas e caixas somam até <see cref="MaxCaixasDaMalha"/>.
    /// </summary>
    public static List<float[]>? DaMalha(IReadOnlyList<Vector3> pos, out string? motivo, List<float[]>? rampas)
    {
        motivo = null;
        if (pos.Count < 3) return null;
        Vector3 mn = pos[0], mx = pos[0];
        foreach (Vector3 p in pos)
        {
            mn = Vector3.Min(mn, p);
            mx = Vector3.Max(mx, p);
        }
        Vector3 t = mx - mn;
        if (MathF.Max(t.X, t.Z) < LadoMinimoDaMalha) return null;
        // o chão e o terreno (quase nada de parede em pé: menos de 15% da área) ficam com a caixa inteira, que o jogador pisa
        float area = 0, emPe = 0;
        for (int k = 0; k + 2 < pos.Count; k += 3)
        {
            Vector3 n = Vector3.Cross(pos[k + 1] - pos[k], pos[k + 2] - pos[k]);
            float a2 = n.Length();
            area += a2;
            if (a2 > 1e-9f && MathF.Abs(n.Y) / a2 < 0.3f) emPe += a2;
        }
        if (emPe < area * 0.15f) return null;
        var foraDaGrade = new bool[pos.Count / 3];
        if (rampas != null)
        {
            rampas.Clear();
            rampas.AddRange(Rampas(pos, mn.Y, foraDaGrade));
        }
        int maxCaixas = MaxCaixasDaMalha - (rampas?.Count ?? 0);
        for (float cel = 0.25f; cel <= 2.01f && maxCaixas >= 0; cel *= 1.5f)
        {
            int nx = Math.Max(1, (int)MathF.Ceiling(t.X / cel)), ny = Math.Max(1, (int)MathF.Ceiling(t.Y / cel)), nz = Math.Max(1, (int)MathF.Ceiling(t.Z / cel));
            if ((long)nx * ny * nz > 400_000) continue;
            var cheia = new bool[nx, ny, nz];
            void Marcar(Vector3 p)
            {
                int ix = Math.Clamp((int)((p.X - mn.X) / cel), 0, nx - 1), iy = Math.Clamp((int)((p.Y - mn.Y) / cel), 0, ny - 1), iz = Math.Clamp((int)((p.Z - mn.Z) / cel), 0, nz - 1);
                if (iy > 0 || ny == 1) cheia[ix, iy, iz] = true;
            }
            for (int k = 0; k + 2 < pos.Count; k += 3)
            {
                if (foraDaGrade[k / 3]) continue;
                Vector3 a = pos[k], ab = pos[k + 1] - a, ac = pos[k + 2] - a;
                float lado = MathF.Max(MathF.Max(ab.Length(), ac.Length()), (pos[k + 2] - pos[k + 1]).Length());
                int passos = Math.Clamp((int)MathF.Ceiling(lado / (cel * 0.5f)), 1, 4096);
                for (int i = 0; i <= passos; i++)
                    for (int j = 0; i + j <= passos; j++)
                        Marcar(a + ab * (i / (float)passos) + ac * (j / (float)passos));
            }
            var usada = new bool[nx, ny, nz];
            bool Livre(int x, int y, int z) => cheia[x, y, z] && !usada[x, y, z];
            var caixas = new List<float[]>();
            for (int y = 0; y < ny && caixas.Count <= maxCaixas; y++)
                for (int z = 0; z < nz && caixas.Count <= maxCaixas; z++)
                    for (int x = 0; x < nx && caixas.Count <= maxCaixas; x++)
                    {
                        if (!Livre(x, y, z)) continue;
                        int x1 = x, z1 = z, y1 = y;
                        while (x1 + 1 < nx && Livre(x1 + 1, y, z)) x1++;
                        bool Linha(int zz, int yy)
                        {
                            for (int xx = x; xx <= x1; xx++) if (!Livre(xx, yy, zz)) return false;
                            return true;
                        }
                        while (z1 + 1 < nz && Linha(z1 + 1, y)) z1++;
                        while (y1 + 1 < ny && Enumerable.Range(z, z1 - z + 1).All(zz => Linha(zz, y1 + 1))) y1++;
                        for (int yy = y; yy <= y1; yy++)
                            for (int zz = z; zz <= z1; zz++)
                                for (int xx = x; xx <= x1; xx++) usada[xx, yy, zz] = true;
                        caixas.Add([mn.X + x * cel, mn.Y + y * cel, mn.Z + z * cel,
                                    MathF.Min(mx.X, mn.X + (x1 + 1) * cel), MathF.Min(mx.Y, mn.Y + (y1 + 1) * cel), MathF.Min(mx.Z, mn.Z + (z1 + 1) * cel)]);
                    }
            if (caixas.Count == 0 && rampas is not { Count: > 0 }) return null;
            if (caixas.Count <= maxCaixas) return caixas;
        }
        rampas?.Clear();
        motivo = $"as paredes pediriam mais de {MaxCaixasDaMalha} caixas mesmo na grade de 2 m: fica a caixa inteira";
        return null;
    }

    /// <summary>MJ5: a inclinação da rampa (x0, y0, z0, x1, y1, z1, sentido) em graus: a subida sobre o comprimento.</summary>
    public static float GrausDaRampa(float[] r)
    {
        float l = r[6] <= RampaMenosX ? r[3] - r[0] : r[5] - r[2];
        return MathF.Atan2(r[4] - r[1], l) * 180f / MathF.PI;
    }

    /// <summary>
    /// MJ5: o piso inclinado (de <see cref="RampaMinGraus"/> a <see cref="RampaMaxGraus"/>, voltado para cima) agrupado
    /// pelos vértices em comum e pelo sentido da subida; cada grupo que parte do chão (<paramref name="chao"/> mais
    /// <see cref="RampaPeMaximo"/>) vira a rampa que o envolve. Marca em <paramref name="fora"/> os triângulos da rampa e
    /// os que cabem dentro dela.
    /// </summary>
    private static List<float[]> Rampas(IReadOnlyList<Vector3> pos, float chao, bool[] fora)
    {
        int nt = fora.Length;
        var sentido = new int[nt];
        float cosMin = MathF.Cos(RampaMaxGraus * MathF.PI / 180f), cosMax = MathF.Cos(RampaMinGraus * MathF.PI / 180f);
        for (int t = 0; t < nt; t++)
        {
            Vector3 n = Vector3.Cross(pos[3 * t + 1] - pos[3 * t], pos[3 * t + 2] - pos[3 * t]);
            float l = n.Length();
            if (l < 1e-9f) continue;
            if (n.Y < 0) n = -n;
            float c = n.Y / l;
            if (c < cosMin || c > cosMax) continue;
            // a normal aponta para o lado baixo: a rampa sobe no sentido contrário
            sentido[t] = MathF.Abs(n.X) >= MathF.Abs(n.Z) ? (n.X < 0 ? RampaMaisX : RampaMenosX) : (n.Z < 0 ? RampaMaisZ : RampaMenosZ);
        }
        // os grupos: triângulos do mesmo sentido ligados por um vértice (no milímetro)
        var pai = Enumerable.Range(0, nt).ToArray();
        int Raiz(int a) { while (pai[a] != a) a = pai[a] = pai[pai[a]]; return a; }
        var dono = new Dictionary<(int, int, int, int), int>();
        for (int t = 0; t < nt; t++)
        {
            if (sentido[t] == 0) continue;
            for (int v = 0; v < 3; v++)
            {
                Vector3 p = pos[3 * t + v];
                var chave = ((int)MathF.Round(p.X * 1000), (int)MathF.Round(p.Y * 1000), (int)MathF.Round(p.Z * 1000), sentido[t]);
                if (dono.TryGetValue(chave, out int o)) pai[Raiz(t)] = Raiz(o);
                else dono[chave] = t;
            }
        }
        var r = new List<float[]>();
        foreach (var g in Enumerable.Range(0, nt).Where(t => sentido[t] != 0).GroupBy(Raiz))
        {
            Vector3 a = pos[3 * g.First()], b = a;
            foreach (int t in g)
                for (int v = 0; v < 3; v++)
                {
                    a = Vector3.Min(a, pos[3 * t + v]);
                    b = Vector3.Max(b, pos[3 * t + v]);
                }
            if (a.Y > chao + RampaPeMaximo) continue; // o telhado, o piso de cima
            float[] rampa = [a.X, a.Y, a.Z, b.X, b.Y, b.Z, sentido[g.Key]];
            r.Add(rampa);
            for (int t = 0; t < nt; t++)
            {
                bool dentro = true;
                for (int v = 0; v < 3 && dentro; v++)
                {
                    Vector3 p = pos[3 * t + v];
                    dentro = p.X >= a.X - 0.01f && p.X <= b.X + 0.01f && p.Y >= a.Y - 0.01f && p.Y <= b.Y + 0.01f && p.Z >= a.Z - 0.01f && p.Z <= b.Z + 0.01f;
                }
                if (dentro) fora[t] = true;
            }
        }
        return r;
    }

    /// <summary>O conteúdo do colisao.json: a caixa do modelo (min e max) e as caixas (x0, y0, z0, x1, y1, z1).</summary>
    public sealed class Dados
    {
        public int Versao { get; set; } = 1;
        public float[] Min { get; set; } = [0, 0, 0];
        public float[] Max { get; set; } = [0, 0, 0];
        public List<float[]> Caixas { get; set; } = [];
    }

    /// <summary>Grava as caixas (no espaço do modelo do PS2) na pasta do objeto; a caixa do modelo é a que junta todas.</summary>
    public static void Salvar(string pastaObjeto, IReadOnlyList<float[]> caixas)
    {
        if (caixas.Count == 0) return;
        var d = new Dados { Caixas = [.. caixas.Select(c => (float[])c.Clone())] };
        for (int e = 0; e < 3; e++)
        {
            d.Min[e] = caixas.Min(c => MathF.Min(c[e], c[3 + e]));
            d.Max[e] = caixas.Max(c => MathF.Max(c[e], c[3 + e]));
        }
        File.WriteAllText(Path.Combine(pastaObjeto, Arquivo), JsonSerializer.Serialize(d, Json));
    }

    /// <summary>Lê o colisao.json (null se não tem, ou se está quebrado: aí o problema vai para a lista).</summary>
    public static Dados? Ler(string pastaObjeto, List<string>? problemas = null)
    {
        string arq = Path.Combine(pastaObjeto, Arquivo);
        if (!File.Exists(arq)) return null;
        try
        {
            Dados? d = JsonSerializer.Deserialize<Dados>(File.ReadAllText(arq), Json);
            if (d == null || d.Min.Length != 3 || d.Max.Length != 3 || d.Caixas.Any(c => c.Length != 6)) throw new JsonException("formato");
            return d;
        }
        catch (JsonException e)
        {
            problemas?.Add($"{Path.GetFileName(pastaObjeto)}/{Arquivo} não abre ({e.Message}): o objeto colide pela caixa inteira.");
            return null;
        }
    }

    /// <summary>
    /// As caixas levadas para a caixa atual do modelo (<paramref name="min"/>, <paramref name="max"/>, as do PS2), pela
    /// mesma escala e deslocamento em cada eixo que levam a caixa gravada até ela. No máximo <see cref="MaxCaixas"/>.
    /// </summary>
    public static List<float[]> Ajustar(Dados d, Vector3 min, Vector3 max)
    {
        float[] fmin = [min.X, min.Y, min.Z], fmax = [max.X, max.Y, max.Z];
        var r = new List<float[]>();
        foreach (float[] c in d.Caixas.Take(MaxCaixas))
        {
            var n = new float[6];
            for (int e = 0; e < 3; e++)
            {
                float o = d.Max[e] - d.Min[e], f = fmax[e] - fmin[e];
                float k = MathF.Abs(o) > 1e-6f ? f / o : 1f;
                float a = fmin[e] + (c[e] - d.Min[e]) * k, b = fmin[e] + (c[3 + e] - d.Min[e]) * k;
                n[e] = MathF.Min(a, b);
                n[3 + e] = MathF.Max(a, b);
            }
            r.Add(n);
        }
        return r;
    }
}
