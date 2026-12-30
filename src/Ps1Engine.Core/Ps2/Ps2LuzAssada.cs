using System.Numerics;

namespace Ps1Engine.Core.Ps2;

/// <summary>Uma lâmpada da luz pré-calculada (no espaço do jogo: metros, Y para cima; a cor 1 = a cor do objeto sem mudar).</summary>
public sealed record LampadaPs2(Vector3 Pos, Vector3 Cor, float Alcance, bool Sombra);

/// <summary>
/// A conta da luz pré-calculada do jogo de PS2 (item 49c), a mesma do <c>luz_assada.c</c> da engine, para a prévia da aba
/// 🏠 Cena: luz = ambiente + soma(cor × (1 − d/alcance)² × max(0, n·l) × visível); o ponto sai 2 cm da superfície e fica
/// na sombra quando o segmento até a lâmpada (com sombra) cruza a caixa de outro objeto; a cor final vai até
/// <see cref="Teto"/>.
/// </summary>
public static class Ps2LuzAssada
{
    public const float Teto = 2.0f, AmbientePadrao = 0.25f;
    public const int Max = 16;

    /// <summary>O multiplicador da cor (por canal) no ponto <paramref name="p"/> com a normal unitária <paramref name="n"/>.</summary>
    public static Vector3 Luz(Vector3 p, Vector3 n, IReadOnlyList<LampadaPs2> lampadas, Vector3 ambiente, IReadOnlyList<(Vector3 Min, Vector3 Max)> caixas, int propria)
    {
        Vector3 luz = ambiente;
        Vector3 fora = p + n * 0.02f;
        foreach (LampadaPs2 l in lampadas)
        {
            Vector3 d3 = l.Pos - p;
            float d = d3.Length();
            if (d >= l.Alcance) continue;
            float nl = d > 1e-6f ? Vector3.Dot(n, d3) / d : 1f;
            if (nl <= 0) continue;
            if (l.Sombra)
            {
                bool tapa = false;
                for (int c = 0; c < caixas.Count && !tapa; c++)
                    if (c != propria) tapa = Cruza(fora, l.Pos, caixas[c].Min, caixas[c].Max);
                if (tapa) continue;
            }
            float a = 1f - d / l.Alcance;
            luz += l.Cor * (a * a * nl);
        }
        return luz;
    }

    /// <summary>
    /// F55: a luz de uma sonda no ponto <paramref name="q"/> (o Sonda do luz_assada.c): a soma das lâmpadas que chegam
    /// de todos os lados, sem o n·l nem a ambiente, com a sombra pelas caixas. O console monta a grade a cada 2 m.
    /// </summary>
    public static Vector3 Sonda(Vector3 q, IReadOnlyList<LampadaPs2> lampadas, IReadOnlyList<(Vector3 Min, Vector3 Max)> caixas)
    {
        Vector3 luz = Vector3.Zero;
        foreach (LampadaPs2 l in lampadas)
        {
            float d = Vector3.Distance(l.Pos, q);
            if (d >= l.Alcance) continue;
            if (l.Sombra && caixas.Any(c => Cruza(q, l.Pos, c.Min, c.Max))) continue;
            float a = 1f - d / l.Alcance;
            luz += l.Cor * (a * a);
        }
        return luz;
    }

    /// <summary>A cor (0..1 = 0..1 da cor do objeto) depois da luz, com o teto.</summary>
    public static Vector3 Pintar(Vector3 cor, Vector3 luz) => Vector3.Min(cor * luz, new Vector3(Teto));

    /// <summary>O segmento de a até b cruza a caixa? (o mesmo teste das faixas do C)</summary>
    public static bool Cruza(Vector3 a, Vector3 b, Vector3 min, Vector3 max)
    {
        float t0 = 0f, t1 = 1f;
        for (int e = 0; e < 3; e++)
        {
            float ae = a[e], d = b[e] - ae;
            if (MathF.Abs(d) < 1e-9f)
            {
                if (ae < min[e] || ae > max[e]) return false;
                continue;
            }
            float u = (min[e] - ae) / d, v = (max[e] - ae) / d;
            if (u > v) (u, v) = (v, u);
            if (u > t0) t0 = u;
            if (v < t1) t1 = v;
            if (t0 > t1) return false;
        }
        return true;
    }

    /// <summary>As caixas de uma sala no jogo (o JOG_CAIXAS_MAX do jogador.h) e as paredes (o MUNDO_PAREDES do mundo.h).</summary>
    public const int CaixasMax = 72, ParedesMax = 48;

    private static int Q(float v) => (int)MathF.Floor(v * 1024f + 0.5f);
    private static uint Mistura(uint h, int x) => unchecked((h ^ (uint)x) * 16777619u);

    /// <summary>
    /// MJ6: a chave das lâmpadas, da ambiente, das paredes e de quantas caixas a sala tem, a mesma do LuzAssada_Chave
    /// do luz_assada.c (os números em 1/1024, FNV-1a, na mesma ordem).
    /// </summary>
    public static uint Chave(IReadOnlyList<LampadaPs2> lampadas, Vector3 ambiente, IReadOnlyList<(Vector3 Min, Vector3 Max)> paredes, int caixas)
    {
        uint h = Mistura(2166136261u, lampadas.Count);
        foreach (LampadaPs2 l in lampadas)
        {
            for (int e = 0; e < 3; e++) h = Mistura(h, Q(l.Pos[e]));
            for (int e = 0; e < 3; e++) h = Mistura(h, Q(l.Cor[e]));
            h = Mistura(Mistura(h, Q(l.Alcance)), l.Sombra ? 1 : 0);
        }
        for (int e = 0; e < 3; e++) h = Mistura(h, Q(ambiente[e]));
        h = Mistura(Mistura(h, caixas), paredes.Count);
        foreach (var (mn, mx) in paredes)
            for (int e = 0; e < 3; e++) h = Mistura(Mistura(h, Q(mn[e])), Q(mx[e]));
        return h;
    }

    /// <summary>
    /// As normais do Luz_Normais do luz.c com o suave ligado: a da face, todas viradas se a soma pesada aponta para
    /// dentro, e cada vértice com a soma das faces no mesmo lugar a menos de 60 graus da sua (grupos de 2 a 64).
    /// </summary>
    public static Vector3[] NormaisSuaves(IReadOnlyList<Vector3> pos)
    {
        int n = pos.Count / 3 * 3;
        var r = new Vector3[pos.Count];
        Array.Fill(r, Vector3.UnitY);
        if (n == 0) return r;
        Vector3 centro = Vector3.Zero;
        for (int i = 0; i < n; i++) centro += pos[i];
        centro /= n;
        float lado = 0f;
        for (int t = 0; t < n; t += 3)
        {
            Vector3 a = pos[t], b = pos[t + 1], c = pos[t + 2];
            Vector3 f = Vector3.Cross(b - a, c - a);
            lado += Vector3.Dot(f, (a + b + c) * (1f / 3f) - centro);
            float m = f.Length();
            Vector3 u = m < 1e-12f ? Vector3.UnitY : f / m;
            r[t] = r[t + 1] = r[t + 2] = u;
        }
        if (lado < 0f)
            for (int i = 0; i < n; i++) r[i] = -r[i];
        var face = new Vector3[n / 3];
        for (int t = 0; t < n / 3; t++) face[t] = r[t * 3];
        int[] ord = [.. Enumerable.Range(0, n).OrderBy(i => pos[i].X).ThenBy(i => pos[i].Y).ThenBy(i => pos[i].Z)];
        for (int g = 0; g < n;)
        {
            int h = g + 1;
            while (h < n && pos[ord[h]] == pos[ord[g]]) h++;
            if (h - g is > 1 and <= 64)
            {
                for (int x = g; x < h; x++)
                {
                    Vector3 fx = face[ord[x] / 3], s = Vector3.Zero;
                    for (int y = g; y < h; y++)
                        if (Vector3.Dot(fx, face[ord[y] / 3]) >= 0.5f) s += face[ord[y] / 3];
                    float m = s.Length();
                    if (m > 1e-6f) r[ord[x]] = s / m;
                }
            }
            g = h;
        }
        return r;
    }

    /// <summary>O número como o C lê do modelos_ia.c (o Num do Ps2Projeto: até 4 casas).</summary>
    public static float ComoNoC(float v) => float.Parse(v.ToString("0.0###", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// MJ6: a luz assada de uma versão de sala no PC, a mesma do MontarObjetos e do LuzAssada_Pintar do mundo.c. As
    /// caixas que fazem sombra saem como o jogo monta: na ordem em que os objetos são postos, as do colisão de cada
    /// modelo (ou a caixa do objeto, que é a própria dele) e depois as paredes. Cada entrada da tabela a partir de
    /// <paramref name="inicio"/> ganha a cor final de cada vértice (128 = 1,0, até 255) e a chave. Sem lâmpada, ou com um
    /// objeto da sala que a tabela não acha (o jogo não teria a mesma chave), nada muda.
    /// </summary>
    public static int Assar(List<Ps2OclusaoObjeto> tabela, int inicio, IReadOnlyList<Ps2Colocacao> sala,
                            IReadOnlyDictionary<string, Ps2Projeto.Ps2ModeloColetado> modelos, Ps2SalaLuz luz, bool comMapa = false)
    {
        // F54: com o mapa, a cor do vértice leva só a oclusão e a luz das lâmpadas vai no lightmap (o 2º passe do console)
        if (luz.Lampadas.Count == 0 || inicio >= tabela.Count) return 0;
        var caixas = new List<(Vector3 Min, Vector3 Max)>();
        var achados = new List<int>();
        var propria = new Dictionary<int, (Ps2Colocacao C, int Caixa)>();
        foreach (Ps2Colocacao c in sala)
        {
            if (!modelos.TryGetValue(c.Modelo, out var m)) continue;
            int verts = m.Malha.Pos.Count, i = Ps2Oclusao.Achar(tabela, c with { Marcas = "" }, verts);
            if (i < 0) return 0;
            achados.Add(i);
            int dona = -1;
            float cy = MathF.Cos(c.Giro), sy = MathF.Sin(c.Giro), esc = c.Escala;
            if (c.Colide && verts > 0 && m.Colisao is { Count: > 0 } col)
            {
                foreach (float[] q0 in col)
                {
                    if (caixas.Count >= CaixasMax) break;
                    float[] q = [.. q0.Select(ComoNoC)];
                    Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
                    for (int t = 0; t < 4; t++)
                    {
                        float px = q[(t & 1) != 0 ? 3 : 0] * esc, pz = q[(t & 2) != 0 ? 5 : 2] * esc;
                        float wx = px * cy + pz * sy + c.X, wz = -px * sy + pz * cy + c.Z;
                        mn = new Vector3(MathF.Min(mn.X, wx), 0, MathF.Min(mn.Z, wz));
                        mx = new Vector3(MathF.Max(mx.X, wx), 0, MathF.Max(mx.Z, wz));
                    }
                    mn.Y = MathF.Min(q[1], q[4]) * esc + c.Y;
                    mx.Y = MathF.Max(q[1], q[4]) * esc + c.Y;
                    caixas.Add((mn, mx));
                }
            }
            else if (c.Colide && verts > 0 && caixas.Count < CaixasMax)
            {
                Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
                foreach (Vector3 p in m.Malha.Pos)
                {
                    Vector3 w = Ps2Oclusao.NoMundo(new Vector3(ComoNoC(p.X), ComoNoC(p.Y), ComoNoC(p.Z)), c);
                    mn = Vector3.Min(mn, w);
                    mx = Vector3.Max(mx, w);
                }
                dona = caixas.Count;
                caixas.Add((mn, mx));
            }
            propria.TryAdd(i, (c, dona));
        }
        foreach (var p in luz.Paredes)
            if (caixas.Count < CaixasMax) caixas.Add(p);
        uint chave = unchecked(Chave(luz.Lampadas, luz.Ambiente, luz.Paredes, caixas.Count) + Ps2Oclusao.Assinatura(achados));
        if (chave == 0) return 0;
        int feitos = 0;
        for (int i = inicio; i < tabela.Count; i++)
        {
            if (!propria.TryGetValue(i, out var dono)) continue;
            Ps2OclusaoObjeto o = tabela[i];
            Ps2Projeto.Ps2ModeloColetado m = modelos[dono.C.Modelo];
            Vector3[] w = [.. m.Malha.Pos.Select(p => Ps2Oclusao.NoMundo(new Vector3(ComoNoC(p.X), ComoNoC(p.Y), ComoNoC(p.Z)), dono.C))];
            Vector3[] n = NormaisSuaves(w);
            Ps2LuzMapa.Mapa? mapa = comMapa ? Ps2LuzMapa.Assar(w, luz.Lampadas, luz.Ambiente, caixas, dono.Caixa) : null;
            byte[] b = new byte[o.Verts * 3];
            for (int v = 0; v < o.Verts; v++)
            {
                Vector3 k = v < m.Malha.Cor.Count ? m.Malha.Cor[v] : Vector3.One;
                Vector3 cor = new(ComoNoC(k.X), ComoNoC(k.Y), ComoNoC(k.Z));
                for (int e = 0; e < 3; e++) cor[e] *= o.Fatores[v * 3 + e] * (1f / 128f);
                Vector3 f = mapa != null ? Vector3.Min(cor, new Vector3(Teto)) : Pintar(cor, Luz(w[v], n[v], luz.Lampadas, luz.Ambiente, caixas, dono.Caixa));
                for (int e = 0; e < 3; e++) b[v * 3 + e] = (byte)Math.Min(255, (int)(f[e] * 128f));
            }
            tabela[i] = o with { Luz = b, LuzChave = chave, Mapa = mapa };
            feitos++;
        }
        return feitos;
    }
}
