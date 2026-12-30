using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>O que a limpeza fez numa malha (para o registro do Studio e os testes).</summary>
public sealed record LimpezaMalha(int VerticesAntes, int VerticesDepois, int TriangulosAntes, int TriangulosDepois,
    int Degeneradas, int Viradas, int PecasFechadasViradas)
{
    public bool Mudou => VerticesAntes != VerticesDepois || TriangulosAntes != TriangulosDepois || Viradas > 0 || PecasFechadasViradas > 0;

    public override string ToString() =>
        $"{VerticesAntes - VerticesDepois} vértice(s) soldado(s), {Degeneradas} triângulo(s) sem área tirado(s), " +
        $"{Viradas} triângulo(s) virado(s) para a mesma volta dos vizinhos, {PecasFechadasViradas} peça(s) fechada(s) virada(s) para fora";
}

/// <summary>
/// A limpeza de uma malha bruta (a da IA, o F19 da fila do megaprompt, docs/FILA_MEGAPROMPT_2026-11-10.md), antes de ela
/// virar TMD ou entrar na cena:
/// <list type="bullet">
/// <item>solda os vértices a até <c>tolerancia</c> metros (0,5 mm por padrão): a UV e a cor ficam no triângulo, então as
/// costuras de textura não se perdem;</item>
/// <item>tira os triângulos sem área (dois cantos iguais, ou os três numa linha: a área menor que a tolerância ao
/// quadrado);</item>
/// <item>acerta a volta dos triângulos: os vizinhos pela aresta têm de percorrê-la em sentidos contrários (a mesma face
/// para fora); a peça é percorrida a partir do triângulo de maior área, que manda;</item>
/// <item>numa peça fechada (toda aresta com dois triângulos), o volume com sinal diz se ela está do avesso: negativo nos
/// eixos do PS1 (Y para baixo, a volta do TMD) vira a peça inteira.</item>
/// </list>
/// Os n-gons já chegam triangulados pelos leitores (OBJ, glTF, PLY, FBX). Mantém a textura, a imagem de origem, as faixas
/// da paleta, a mistura e o decalque.
/// </summary>
public static class MalhaLimpa
{
    public const float ToleranciaPadrao = 0.0005f;

    public static (SceneMesh Malha, LimpezaMalha Relatorio) Limpar(SceneMesh m, float tolerancia = ToleranciaPadrao, bool voltaPositivaParaFora = true)
    {
        ArgumentNullException.ThrowIfNull(m);
        var r = new SceneMesh
        {
            Name = m.Name, Texture = m.Texture, SourceImage = m.SourceImage, Mistura = m.Mistura, Decalque = m.Decalque,
            Faixas = m.Faixas != null ? [] : null,
        };
        // 1. a solda (uma grade de células do tamanho da tolerância)
        var mapa = new int[m.Positions.Count];
        var celula = new Dictionary<(long, long, long), List<int>>();
        float tol = MathF.Max(tolerancia, 1e-9f), inv = 1f / tol;
        for (int i = 0; i < m.Positions.Count; i++)
        {
            Vector3 p = m.Positions[i];
            var k = ((long)MathF.Floor(p.X * inv), (long)MathF.Floor(p.Y * inv), (long)MathF.Floor(p.Z * inv));
            int achado = -1;
            for (long dx = -1; dx <= 1 && achado < 0; dx++)
                for (long dy = -1; dy <= 1 && achado < 0; dy++)
                    for (long dz = -1; dz <= 1 && achado < 0; dz++)
                        if (celula.TryGetValue((k.Item1 + dx, k.Item2 + dy, k.Item3 + dz), out var lista))
                            foreach (int j in lista)
                                if (Vector3.DistanceSquared(r.Positions[j], p) <= tol * tol)
                                {
                                    achado = j;
                                    break;
                                }
            if (achado < 0)
            {
                achado = r.Positions.Count;
                r.Positions.Add(p);
                if (!celula.TryGetValue(k, out var l)) celula[k] = l = [];
                l.Add(achado);
            }
            mapa[i] = achado;
        }
        // 2. os triângulos sem área saem
        int degeneradas = 0;
        for (int t = 0; t < m.Triangles.Count; t++)
        {
            MeshTriangle tr = m.Triangles[t];
            int a = mapa[tr.I0], b = mapa[tr.I1], c = mapa[tr.I2];
            Vector3 pa = r.Positions[a], pb = r.Positions[b], pc = r.Positions[c];
            float area2 = Vector3.Cross(pb - pa, pc - pa).Length(); // o dobro da área
            if (a == b || b == c || a == c || area2 <= tol * tol)
            {
                degeneradas++;
                continue;
            }
            r.Triangles.Add(tr with { I0 = a, I1 = b, I2 = c });
            r.Faixas?.Add(m.Faixas != null && t < m.Faixas.Count ? m.Faixas[t] : (byte)0);
        }
        // 3. a volta dos vizinhos e 4. o avesso das peças fechadas
        (int viradas, int pecas) = AcertarVoltas(r, voltaPositivaParaFora);
        return (r, new LimpezaMalha(m.Positions.Count, r.Positions.Count, m.Triangles.Count, r.Triangles.Count, degeneradas, viradas, pecas));
    }

    private static MeshTriangle Virar(MeshTriangle t) => t with { I1 = t.I2, I2 = t.I1, Uv = t.Uv?.Flipped(), Cores = t.Cores?.Flipped() };

    private static (int A, int B) Aresta(MeshTriangle t, int k) => k switch
    {
        0 => (t.I0, t.I1),
        1 => (t.I1, t.I2),
        _ => (t.I2, t.I0),
    };

    private static (int, int) Chave(int a, int b) => a < b ? (a, b) : (b, a);

    /// <summary>O volume com sinal (o teorema da divergência): positivo com as faces na volta de fora.</summary>
    public static double Volume(SceneMesh m, IEnumerable<int> triangulos)
    {
        double v = 0;
        foreach (int t in triangulos)
        {
            MeshTriangle tr = m.Triangles[t];
            Vector3 a = m.Positions[tr.I0], b = m.Positions[tr.I1], c = m.Positions[tr.I2];
            v += Vector3.Dot(a, Vector3.Cross(b, c));
        }
        return v / 6.0;
    }

    private static (int Viradas, int Pecas) AcertarVoltas(SceneMesh m, bool positivaParaFora)
    {
        int n = m.Triangles.Count;
        var porAresta = new Dictionary<(int, int), List<int>>();
        for (int t = 0; t < n; t++)
            for (int k = 0; k < 3; k++)
            {
                (int a, int b) = Aresta(m.Triangles[t], k);
                var ch = Chave(a, b);
                if (!porAresta.TryGetValue(ch, out var l)) porAresta[ch] = l = [];
                l.Add(t);
            }
        var visto = new bool[n];
        int viradas = 0, pecas = 0;
        // as peças começam pelo maior triângulo ainda não visto (ele manda na volta)
        int[] ordem = [.. Enumerable.Range(0, n).OrderByDescending(t => Area(m, t))];
        foreach (int semente in ordem)
        {
            if (visto[semente]) continue;
            var peca = new List<int>();
            var fila = new Queue<int>();
            fila.Enqueue(semente);
            visto[semente] = true;
            bool fechada = true;
            while (fila.Count > 0)
            {
                int t = fila.Dequeue();
                peca.Add(t);
                for (int k = 0; k < 3; k++)
                {
                    (int a, int b) = Aresta(m.Triangles[t], k);
                    List<int> viz = porAresta[Chave(a, b)];
                    if (viz.Count != 2) fechada = false; // borda aberta ou aresta de 3+ faces
                    if (viz.Count != 2) continue; // só a aresta de duas faces diz a volta
                    int u = viz[0] == t ? viz[1] : viz[0];
                    if (visto[u]) continue;
                    visto[u] = true;
                    // o vizinho tem de percorrer a aresta ao contrário (b, a)
                    bool mesmo = false;
                    for (int j = 0; j < 3; j++)
                    {
                        (int c, int d) = Aresta(m.Triangles[u], j);
                        if (c == a && d == b) mesmo = true;
                    }
                    if (mesmo)
                    {
                        m.Triangles[u] = Virar(m.Triangles[u]);
                        if (m.Faixas != null) { } // a faixa é do triângulo: não muda
                        viradas++;
                    }
                    fila.Enqueue(u);
                }
            }
            if (fechada && peca.Count >= 4)
            {
                double vol = Volume(m, peca);
                if (positivaParaFora ? vol < 0 : vol > 0)
                {
                    foreach (int t in peca) m.Triangles[t] = Virar(m.Triangles[t]);
                    pecas++;
                }
            }
        }
        return (viradas, pecas);
    }

    private static float Area(SceneMesh m, int t)
    {
        MeshTriangle tr = m.Triangles[t];
        Vector3 a = m.Positions[tr.I0], b = m.Positions[tr.I1], c = m.Positions[tr.I2];
        return Vector3.Cross(b - a, c - a).Length();
    }
}
