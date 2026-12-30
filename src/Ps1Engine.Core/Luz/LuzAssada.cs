using System.Numerics;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.Luz;

/// <summary>
/// Os números da luz assada (A1, 26/10): quantos raios por ponto, quantos rebatimentos, até onde a luz rebatida
/// viaja (<see cref="Alcance"/>, metros), o raio da sombra de contato da luz ambiente (<see cref="RaioOclusao"/>) e a força
/// do rebatimento (1 = a física: a parede devolve a cor dela vezes a luz que recebe).
/// </summary>
public sealed record LuzAssadaParametros(int Raios = 128, int Rebatimentos = 2, float Alcance = 8f, float RaioOclusao = 1f,
                                         float ForcaOclusao = 1f, float ForcaRebote = 1f)
{
    public static LuzAssadaParametros Padrao { get; } = new();

    public List<string> Validar()
    {
        var p = new List<string>();
        if (Raios is < 16 or > 1024) p.Add("os raios por ponto vão de 16 a 1024");
        if (Rebatimentos is < 0 or > 4) p.Add("os rebatimentos vão de 0 a 4");
        if (!(Alcance is >= 0.5f and <= 32f)) p.Add("o alcance do rebatimento vai de 0,5 a 32 m");
        if (!(RaioOclusao is >= 0.05f and <= 10f)) p.Add("o raio da sombra de contato vai de 0,05 a 10 m");
        if (!(ForcaOclusao is >= 0f and <= 1f)) p.Add("a força da sombra de contato vai de 0 a 1");
        if (!(ForcaRebote is >= 0f and <= 2f)) p.Add("a força do rebatimento vai de 0 a 2");
        return p;
    }
}

/// <summary>
/// A luz assada (A1, 26/10): a luz de cada canto de triângulo do cenário, calculada no PC e gravada no fim do TMD (o
/// bloco "LUZ1"); o console usa a cor pronta em vez de calcular a luz (A2, room_render.c). É o que os jogos de PS1 faziam
/// (Silent Hill, Spyro): a sombra das lâmpadas, o canto escuro e a cor que "sangra" de uma parede para a outra ficam nas
/// cores dos vértices, de graça a cada quadro.
/// <para>
/// A conta, no canto p com a normal n da face (em "vezes a cor de base": 1 = a textura como ela é, como o 128 do PS1):
/// <list type="bullet">
/// <item>ambiente: o ambiente da sala (%/100) vezes a parte da meia esfera que nada tapa até <see cref="LuzAssadaParametros.RaioOclusao"/>
/// (a sombra de contato, a mesma conta da oclusão do item 52a);</item>
/// <item>sol (a luz direcional da sala): cor %/100 · max(0, n·L), se o raio de p na direção da luz não acha nada (a sombra);</item>
/// <item>cada luz pontual fixa: cor %/100 · (1 − d²/r²)² (a mesma queda do console) · cos, se o raio de p até ela chega
/// livre (a sombra);</item>
/// <item>o rebatimento: <see cref="LuzAssadaParametros.Raios"/> raios na meia esfera (pelo cosseno, os pontos de Hammersley:
/// determinístico); o raio que acha a frente de um triângulo até o alcance traz a cor média dele vezes a luz que ele
/// recebe ali (a interpolação dos 3 cantos), da passada anterior; repetido <see cref="LuzAssadaParametros.Rebatimentos"/> vezes.
/// O raio que acha as costas de uma face (o lado de fora da parede) não traz nada.</item>
/// </list>
/// O byte do canto = luz · 128, até 255 (a GPU deixa a textura no máximo ~2 vezes mais clara: textura · cor / 128).
/// </para>
/// </summary>
public static class LuzAssada
{
    /// <summary>A marca do bloco da luz assada no fim do TMD ("LUZ1").</summary>
    public const uint Magica = 0x315A554C;

    /// <summary>Um triângulo do cenário para a luz: os 3 cantos, a normal (unitária) e a cor (0..1) que ele devolve.</summary>
    public readonly record struct Face(Vector3 A, Vector3 B, Vector3 C, Vector3 N, Vector3 Cor);

    /// <summary>O resultado: a luz de cada canto (3 por face, na ordem das faces) e os números para o relatório.</summary>
    public sealed record Resultado(Vector3[] Cantos, int Pontos, int Raios, float Media, float Maximo, int Estourados);

    /// <summary>
    /// A luz de cada canto das faces. <paramref name="fixas"/> diz quais luzes pontuais da sala entram (as outras ficam
    /// para o console, "ligáveis": o script pode apagar).
    /// </summary>
    public static Resultado Assar(IReadOnlyList<Face> faces, WorldLightDef luz, IReadOnlyList<bool> fixas, LuzAssadaParametros par)
    {
        ArgumentNullException.ThrowIfNull(faces);
        ArgumentNullException.ThrowIfNull(luz);
        var oc = new OclusaoAmbiente(faces.Select(f => new TrianguloOclusor(f.A, f.B, f.C, f.Cor)).ToList());

        // os pontos únicos (a mesma posição com a mesma normal: os triângulos vizinhos da mesma parede dividem o canto)
        var indice = new Dictionary<(Vector3, Vector3), int>();
        var pontos = new List<(Vector3 P, Vector3 N)>();
        int[] canto = new int[faces.Count * 3];
        for (int t = 0; t < faces.Count; t++)
        {
            Face f = faces[t];
            Vector3[] vs = [f.A, f.B, f.C];
            for (int j = 0; j < 3; j++)
            {
                var chave = (vs[j], f.N);
                if (!indice.TryGetValue(chave, out int k))
                {
                    k = pontos.Count;
                    pontos.Add(chave);
                    indice[chave] = k;
                }
                canto[t * 3 + j] = k;
            }
        }

        Vector3 amb = new Vector3(luz.Ambient[0], luz.Ambient[1], luz.Ambient[2]) / 100f;
        Vector3 sol = new Vector3(luz.Color[0], luz.Color[1], luz.Color[2]) / 100f;
        Vector3 L = luz.DirectionVector();
        var postes = luz.Points.Select((p, i) => (P: new Vector3(p.Position[0], p.Position[1], p.Position[2]), R: p.Radius,
                                                   Cor: new Vector3(p.Color[0], p.Color[1], p.Color[2]) / 100f,
                                                   Fixa: i < fixas.Count && fixas[i]))
                               .Where(p => p.Fixa).ToList();
        var ocPar = new OclusaoParametros(par.RaioOclusao, par.Raios, par.ForcaOclusao, 0f);
        Vector3[] dirs = OclusaoAmbiente.Direcoes(par.Raios);
        long raios = 0;

        // a luz direta (o ambiente com a sombra de contato, o sol e as lâmpadas com sombra)
        var direta = new Vector3[pontos.Count];
        Parallel.For(0, pontos.Count, i =>
        {
            var (p, n) = pontos[i];
            Vector3 o = p + n * 0.005f;
            Vector3 e = amb * oc.Fator(p, n, ocPar, dirs).X;
            float cs = Vector3.Dot(n, L);
            if (cs > 0 && sol != Vector3.Zero && !oc.Acertar(o, L, 64f, out _, out _)) e += sol * cs;
            foreach (var lp in postes)
            {
                Vector3 d = lp.P - p;
                float d2 = d.LengthSquared();
                if (d2 >= lp.R * lp.R || d2 < 1e-8f) continue;
                float dist = MathF.Sqrt(d2);
                Vector3 dn = d / dist;
                float c = Vector3.Dot(n, dn);
                if (c <= 0) continue;
                float a = 1f - d2 / (lp.R * lp.R);
                if (oc.Acertar(o, dn, MathF.Max(0f, dist - 0.02f), out _, out _)) continue; // a sombra
                e += lp.Cor * (a * a * c);
            }
            direta[i] = e;
        });
        raios += (long)pontos.Count * (par.Raios + 1 + postes.Count);

        // o rebatimento: cada passada junta a luz que as outras faces devolvem, com a luz total da passada anterior
        Vector3[] total = (Vector3[])direta.Clone();
        for (int b = 0; b < par.Rebatimentos; b++)
        {
            Vector3[] anterior = total;
            var nova = new Vector3[pontos.Count];
            Parallel.For(0, pontos.Count, i =>
            {
                var (p, n) = pontos[i];
                var (tb, bb) = OclusaoAmbiente.Base(n);
                Vector3 o = p + n * 0.005f, soma = Vector3.Zero;
                foreach (Vector3 dl in dirs)
                {
                    Vector3 d = tb * dl.X + bb * dl.Y + n * dl.Z;
                    if (!oc.Acertar(o, d, par.Alcance, out _, out int t, out float u, out float v)) continue;
                    Face f = faces[t];
                    if (Vector3.Dot(f.N, d) >= 0) continue; // as costas da face: o lado de fora da parede não ilumina
                    Vector3 eHit = anterior[canto[t * 3]] * (1f - u - v) + anterior[canto[t * 3 + 1]] * u + anterior[canto[t * 3 + 2]] * v;
                    soma += f.Cor * eHit;
                }
                nova[i] = direta[i] + soma / dirs.Length * par.ForcaRebote;
            });
            raios += (long)pontos.Count * dirs.Length;
            total = nova;
        }

        var cantos = new Vector3[faces.Count * 3];
        for (int i = 0; i < cantos.Length; i++) cantos[i] = total[canto[i]];
        float media = cantos.Length > 0 ? cantos.Average(c => (c.X + c.Y + c.Z) / 3f) : 0f;
        float max = cantos.Length > 0 ? cantos.Max(c => MathF.Max(c.X, MathF.Max(c.Y, c.Z))) : 0f;
        int estourados = cantos.Count(c => MathF.Max(c.X, MathF.Max(c.Y, c.Z)) * 128f > 255f);
        return new Resultado(cantos, pontos.Count, (int)Math.Min(int.MaxValue, raios), media, max, estourados);
    }

    /// <summary>
    /// A3 (26/10): a luz direta (o ambiente com a sombra de contato, o sol e as lâmpadas fixas com sombra) em qualquer
    /// ponto da sala, sem o rebatimento: o que decide onde subdividir (a borda da sombra e o halo da lâmpada mudam
    /// depressa; o rebatimento muda devagar). A mesma conta da luz direta do <see cref="Assar"/>, com menos raios.
    /// </summary>
    public sealed class Oraculo
    {
        private readonly OclusaoAmbiente _oc;
        private readonly Vector3 _amb, _sol, _l;
        private readonly List<(Vector3 P, float R, Vector3 Cor)> _postes;
        private readonly OclusaoParametros _ocPar;
        private readonly Vector3[] _dirs;

        public Oraculo(IReadOnlyList<Face> faces, WorldLightDef luz, IReadOnlyList<bool> fixas, LuzAssadaParametros par)
        {
            _oc = new OclusaoAmbiente(faces.Select(f => new TrianguloOclusor(f.A, f.B, f.C, f.Cor)).ToList());
            _amb = new Vector3(luz.Ambient[0], luz.Ambient[1], luz.Ambient[2]) / 100f;
            _sol = new Vector3(luz.Color[0], luz.Color[1], luz.Color[2]) / 100f;
            _l = luz.DirectionVector();
            _postes = [.. luz.Points.Select((p, i) => (P: new Vector3(p.Position[0], p.Position[1], p.Position[2]), R: p.Radius,
                                                         Cor: new Vector3(p.Color[0], p.Color[1], p.Color[2]) / 100f, Fixa: i < fixas.Count && fixas[i]))
                                    .Where(p => p.Fixa).Select(p => (p.P, p.R, p.Cor))];
            int raios = Math.Clamp(par.Raios / 4, 16, 64);
            _ocPar = new OclusaoParametros(par.RaioOclusao, raios, par.ForcaOclusao, 0f);
            _dirs = OclusaoAmbiente.Direcoes(raios);
        }

        public Vector3 Direta(Vector3 p, Vector3 n)
        {
            Vector3 o = p + n * 0.005f;
            Vector3 e = _amb * _oc.Fator(p, n, _ocPar, _dirs).X;
            float cs = Vector3.Dot(n, _l);
            if (cs > 0 && _sol != Vector3.Zero && !_oc.Acertar(o, _l, 64f, out _, out _)) e += _sol * cs;
            foreach (var lp in _postes)
            {
                Vector3 d = lp.P - p;
                float d2 = d.LengthSquared();
                if (d2 >= lp.R * lp.R || d2 < 1e-8f) continue;
                float dist = MathF.Sqrt(d2);
                Vector3 dn = d / dist;
                float c = Vector3.Dot(n, dn);
                if (c <= 0) continue;
                float a = 1f - d2 / (lp.R * lp.R);
                if (_oc.Acertar(o, dn, MathF.Max(0f, dist - 0.02f), out _, out _)) continue;
                e += lp.Cor * (a * a * c);
            }
            return e;
        }
    }

    /// <summary>
    /// A3: subdivide a malha (triângulos soltos, como sai do TexturePlan) onde a luz direta muda mais do que
    /// <paramref name="tolerancia"/> (em "vezes a cor de base"; 0,06 ≈ 8 de 128) entre o meio de uma aresta e a média das
    /// pontas: essa aresta é cortada no meio, nos dois triângulos que a dividem (sem frestas). Até
    /// <paramref name="niveis"/> vezes, arestas a partir de <paramref name="arestaMin"/> metros, e no máximo
    /// <paramref name="orcamento"/> triângulos a mais (descontado). A UV, a cor, a mistura e a normal seguem o triângulo.
    /// </summary>
    public static Assets.Model.MeshData Subdividir(Assets.Model.MeshData md, Func<Vector3, Vector3, Vector3> direta, float tolerancia,
                                                   float arestaMin, int niveis, ref int orcamento)
    {
        for (int nivel = 0; nivel < niveis && orcamento > 0; nivel++)
        {
            // as arestas a cortar (pela posição, com 1 mm: os triângulos são soltos) e o erro de cada uma
            var erro = new Dictionary<(Vector3, Vector3), float>();
            for (int t = 0; t < md.Triangles.Count; t++)
            {
                var f = md.Triangles[t];
                Vector3[] p = [md.Positions[f.I0], md.Positions[f.I1], md.Positions[f.I2]];
                Vector3 n = Vector3.Cross(p[1] - p[0], p[2] - p[0]);
                if (n.LengthSquared() < 1e-12f) continue;
                n = Vector3.Normalize(n);
                if (f.Normal.LengthSquared() > 1e-12f && Vector3.Dot(n, f.Normal) < 0) n = -n;
                for (int k = 0; k < 3; k++)
                {
                    Vector3 a = p[k], b = p[(k + 1) % 3];
                    if (Vector3.Distance(a, b) < arestaMin) continue;
                    var chave = Chave(a, b);
                    if (erro.ContainsKey(chave)) continue;
                    Vector3 la = direta(a, n), lb = direta(b, n), lm = direta((a + b) / 2, n);
                    Vector3 d = Vector3.Abs(lm - (la + lb) / 2);
                    float e = MathF.Max(d.X, MathF.Max(d.Y, d.Z));
                    if (e > tolerancia) erro[chave] = e;
                }
            }
            if (erro.Count == 0) break;
            // as piores primeiro, até o orçamento (cada aresta cortada soma ~2 triângulos: 1 de cada lado)
            int cabe = Math.Max(0, orcamento / 2);
            var cortar = erro.OrderByDescending(kv => kv.Value).Take(cabe).Select(kv => kv.Key).ToHashSet();
            if (cortar.Count == 0) break;
            int antes = md.Triangles.Count;
            md = CortarArestas(md, cortar);
            orcamento -= md.Triangles.Count - antes;
        }
        return md;
    }

    /// <summary>
    /// 07/11/2026 (as paredes que entortavam ao andar, que o usuário viu no corredor do Hollow): a GPU do PS1 põe a
    /// textura sem corrigir a perspectiva, e a parede grande perto da câmera entorta; a divisão dinâmica do jogo
    /// (RR_AFFINE_SPLITS) liga e desliga conforme a câmera anda e a textura "pula". Aqui a malha sai do build já dividida:
    /// toda aresta de triângulo com textura maior que <paramref name="arestaMax"/> metros é cortada no meio (pelas mesmas
    /// arestas compartilhadas do <see cref="CortarArestas"/>: sem fresta entre vizinhos), até <paramref name="niveis"/> vezes.
    /// A textura fica estável e o erro cai, sem nada ligando e desligando.
    /// </summary>
    public static Assets.Model.MeshData SubdividirTextura(Assets.Model.MeshData md, float arestaMax, int niveis)
    {
        if (arestaMax <= 0) return md;
        for (int nivel = 0; nivel < niveis; nivel++)
        {
            var cortar = new HashSet<(Vector3, Vector3)>();
            for (int t = 0; t < md.Triangles.Count; t++)
            {
                if (t >= md.FaceTextures.Count || md.FaceTextures[t] == null) continue; // só os triângulos com textura
                var f = md.Triangles[t];
                Vector3[] p = [md.Positions[f.I0], md.Positions[f.I1], md.Positions[f.I2]];
                for (int k = 0; k < 3; k++)
                {
                    Vector3 a = p[k], b = p[(k + 1) % 3];
                    if (Vector3.Distance(a, b) > arestaMax) cortar.Add(Chave(a, b));
                }
            }
            if (cortar.Count == 0) break;
            md = CortarArestas(md, cortar);
        }
        return md;
    }

    private static (Vector3, Vector3) Chave(Vector3 a, Vector3 b)
    {
        static Vector3 Q(Vector3 v) => new(MathF.Round(v.X * 1000f), MathF.Round(v.Y * 1000f), MathF.Round(v.Z * 1000f));
        Vector3 qa = Q(a), qb = Q(b);
        bool menor = qa.X < qb.X || (qa.X == qb.X && (qa.Y < qb.Y || (qa.Y == qb.Y && qa.Z <= qb.Z)));
        return menor ? (qa, qb) : (qb, qa);
    }

    /// <summary>Corta as arestas marcadas no meio: o triângulo com 1, 2 ou 3 arestas cortadas vira 2, 3 ou 4 (mesma ordem de vértices).</summary>
    private static Assets.Model.MeshData CortarArestas(Assets.Model.MeshData md, HashSet<(Vector3, Vector3)> cortar)
    {
        var r = new Assets.Model.MeshData();
        for (int t = 0; t < md.Triangles.Count; t++)
        {
            var f = md.Triangles[t];
            Vector3[] p = [md.Positions[f.I0], md.Positions[f.I1], md.Positions[f.I2]];
            Assets.Model.FaceTexture? ft = t < md.FaceTextures.Count ? md.FaceTextures[t] : null;
            Vector2[] uv = ft is { } x ? [new(x.U0, x.V0), new(x.U1, x.V1), new(x.U2, x.V2)] : [Vector2.Zero, Vector2.Zero, Vector2.Zero];
            Vector4 cor = t < md.FaceColors.Count ? md.FaceColors[t] : Vector4.One;
            byte mistura = t < md.FaceBlend.Count ? md.FaceBlend[t] : (byte)0;
            bool[] corta = [cortar.Contains(Chave(p[0], p[1])), cortar.Contains(Chave(p[1], p[2])), cortar.Contains(Chave(p[2], p[0]))];
            void Tri((Vector3 P, Vector2 Uv) a, (Vector3 P, Vector2 Uv) b, (Vector3 P, Vector2 Uv) c)
            {
                int i0 = r.Positions.Count;
                r.Positions.Add(a.P);
                r.Positions.Add(b.P);
                r.Positions.Add(c.P);
                r.Triangles.Add(new Assets.Model.TriangleFace(i0, i0 + 1, i0 + 2, f.MaterialId, f.Normal));
                r.FaceColors.Add(cor);
                r.FaceBlend.Add(mistura);
                static byte B(float v) => (byte)Math.Clamp((int)MathF.Round(v), 0, 255);
                r.FaceTextures.Add(ft is { } x2 ? x2 with { U0 = B(a.Uv.X), V0 = B(a.Uv.Y), U1 = B(b.Uv.X), V1 = B(b.Uv.Y), U2 = B(c.Uv.X), V2 = B(c.Uv.Y) } : null);
            }
            var v = new (Vector3 P, Vector2 Uv)[3];
            for (int k = 0; k < 3; k++) v[k] = (p[k], uv[k]);
            (Vector3, Vector2) M(int k) => ((p[k] + p[(k + 1) % 3]) / 2, (uv[k] + uv[(k + 1) % 3]) / 2);
            int n = corta.Count(c => c);
            if (n == 0) { Tri(v[0], v[1], v[2]); continue; }
            if (n == 3)
            {
                var m0 = M(0); var m1 = M(1); var m2 = M(2);
                Tri(v[0], m0, m2); Tri(m0, v[1], m1); Tri(m2, m1, v[2]); Tri(m0, m1, m2);
                continue;
            }
            if (n == 1)
            {
                int k = Array.IndexOf(corta, true);
                var m = M(k);
                Tri(v[k], m, v[(k + 2) % 3]);
                Tri(m, v[(k + 1) % 3], v[(k + 2) % 3]);
                continue;
            }
            // 2 arestas: a que não corta é k; as cortadas são k+1 e k+2
            {
                int k = Array.IndexOf(corta, false);
                int a = (k + 1) % 3, b = (k + 2) % 3; // as arestas (a, a+1) e (b, b+1); o vértice comum é b
                var ma = M(a); var mb = M(b);
                // o canto comum (o vértice b) vira um triângulo; o resto (um quadrilátero) vira dois
                Tri(ma, v[b], mb);
                Tri(v[a], ma, mb);
                Tri(v[a], mb, v[(b + 1) % 3]);
            }
        }
        return r;
    }

    /// <summary>
    /// A4 (26/10): a luz que chega num ponto do ar (um personagem ali) vinda de todos os lados, depois da luz assada: os
    /// raios na esfera inteira; o que acha a frente de uma face traz a cor dela vezes a luz assada naquele lugar (a
    /// parede iluminada clareia o personagem, a parede de tijolo o avermelha); o que não acha nada traz o ambiente da
    /// sala; as lâmpadas fixas somam com sombra (sem lado: o personagem é visto de todos os lados). O sol fica à parte:
    /// <c>Sol</c> = a parte de <paramref name="amostras"/> pontos em volta que vê o sol (0..1), para o console somar a luz
    /// direcional com o lado certo só onde ela chega.
    /// </summary>
    public static (Vector3 Luz, float Sol)[] Sondas(IReadOnlyList<Face> faces, Resultado assada, WorldLightDef luz, IReadOnlyList<bool> fixas,
                                                    LuzAssadaParametros par, IReadOnlyList<Vector3> pontos, int amostras = 4)
    {
        var oc = new OclusaoAmbiente(faces.Select(f => new TrianguloOclusor(f.A, f.B, f.C, f.Cor)).ToList());
        Vector3 amb = new Vector3(luz.Ambient[0], luz.Ambient[1], luz.Ambient[2]) / 100f;
        Vector3 L = luz.DirectionVector();
        var postes = luz.Points.Select((p, i) => (P: new Vector3(p.Position[0], p.Position[1], p.Position[2]), R: p.Radius,
                                                   Cor: new Vector3(p.Color[0], p.Color[1], p.Color[2]) / 100f, Fixa: i < fixas.Count && fixas[i]))
                               .Where(p => p.Fixa).ToList();
        // a esfera: a meia esfera de +Z e a de −Z (as mesmas direções de Hammersley, viradas)
        Vector3[] meia = OclusaoAmbiente.Direcoes(Math.Max(16, par.Raios / 2));
        Vector3[] esfera = [.. meia, .. meia.Select(d => new Vector3(d.X, d.Y, -d.Z))];
        var r = new (Vector3, float)[pontos.Count];
        Parallel.For(0, pontos.Count, i =>
        {
            Vector3 p = pontos[i], soma = Vector3.Zero;
            foreach (Vector3 d in esfera)
            {
                // o ambiente é a luz de preenchimento da sala, com a sombra de contato (como nas superfícies): o que tapa
                // a menos de RaioOclusao tira a parte dele; mais longe, não (a sala fechada não fica sem ambiente)
                if (!oc.Acertar(p, d, par.Alcance, out float dist, out int t, out float u, out float v)) { soma += amb; continue; }
                soma += amb * Math.Clamp(1f - par.ForcaOclusao * (1f - dist / par.RaioOclusao), 0f, 1f);
                Face f = faces[t];
                if (Vector3.Dot(f.N, d) >= 0) continue; // as costas de uma face: nada (o lado de fora da parede)
                Vector3 e = assada.Cantos[t * 3] * (1f - u - v) + assada.Cantos[t * 3 + 1] * u + assada.Cantos[t * 3 + 2] * v;
                soma += f.Cor * e * par.ForcaRebote;
            }
            Vector3 e2 = soma / esfera.Length;
            foreach (var lp in postes)
            {
                Vector3 dd = lp.P - p;
                float d2 = dd.LengthSquared();
                if (d2 >= lp.R * lp.R || d2 < 1e-8f) continue;
                float dist = MathF.Sqrt(d2);
                if (oc.Acertar(p, dd / dist, MathF.Max(0f, dist - 0.02f), out _, out _)) continue;
                float a = 1f - d2 / (lp.R * lp.R);
                e2 += lp.Cor * (a * a);
            }
            // o sol: a parte dos pontos em volta (30 cm) que vê o sol
            int ve = 0;
            for (int k = 0; k < amostras; k++)
            {
                float ang = k * MathF.PI * 2 / amostras;
                Vector3 q = p + new Vector3(MathF.Cos(ang), 0, MathF.Sin(ang)) * 0.3f;
                if (!oc.Acertar(q, L, 64f, out _, out _)) ve++;
            }
            r[i] = (e2, amostras > 0 ? ve / (float)amostras : 1f);
        });
        return r;
    }

    /// <summary>A grade das sondas de uma sala (A4): o canto, o passo (m) e quantos pontos em X e em Z.</summary>
    public sealed record Grade(float X0, float Z0, float Passo, int Nx, int Nz, float Altura)
    {
        /// <summary>A grade sobre o retângulo do chão: passo de 1 m, maior se passar de 512 pontos; a 1 m do chão.</summary>
        public static Grade Sobre(float x0, float z0, float x1, float z1)
        {
            // 30 cm para dentro das paredes (o ponto na linha da parede fica dentro dela, no escuro); o console usa a
            // borda da grade fora dela
            const float recuo = 0.3f;
            if (x1 - x0 > 2 * recuo + 0.1f) { x0 += recuo; x1 -= recuo; }
            if (z1 - z0 > 2 * recuo + 0.1f) { z0 += recuo; z1 -= recuo; }
            float w = MathF.Max(0.5f, x1 - x0), d = MathF.Max(0.5f, z1 - z0), passo = 1f;
            while ((int)(w / passo + 1) * (int)(d / passo + 1) > 512) passo += 0.5f;
            return new Grade(x0, z0, passo, Math.Min(255, (int)(w / passo) + 1), Math.Min(255, (int)(d / passo) + 1), -1f);
        }

        public IEnumerable<Vector3> Pontos()
        {
            for (int z = 0; z < Nz; z++)
                for (int x = 0; x < Nx; x++)
                    yield return new Vector3(X0 + x * Passo, Altura, Z0 + z * Passo);
        }
    }

    /// <summary>Os 4 bytes de cada sonda (R, G, B: luz · 128, até 255; o sol: 0..128), na ordem da grade.</summary>
    public static byte[] SondasBytes((Vector3 Luz, float Sol)[] s)
    {
        byte[] b = new byte[s.Length * 4];
        for (int i = 0; i < s.Length; i++)
        {
            b[i * 4] = Byte(s[i].Luz.X);
            b[i * 4 + 1] = Byte(s[i].Luz.Y);
            b[i * 4 + 2] = Byte(s[i].Luz.Z);
            b[i * 4 + 3] = (byte)Math.Clamp((int)MathF.Round(s[i].Sol * 128f), 0, 128);
        }
        return b;
    }

    /// <summary>O byte de um canal: luz · 128, até 255 (128 = a cor de base inteira).</summary>
    public static byte Byte(float f) => (byte)Math.Clamp((int)MathF.Round(f * 128f), 0, 255);

    /// <summary>
    /// O bloco "LUZ1" de uma parte (as faces de <paramref name="primeira"/> a primeira + quantas, na ordem do TMD dela):
    /// "LUZ1", u32 primitivas e 3 cantos × R, G, B por primitiva, até múltiplo de 4 (o mesmo formato do "AOC1").
    /// </summary>
    public static byte[] Bloco(Resultado r, int primeira, int quantas) => Bloco(r, primeira, quantas, LisoAte);

    /// <summary>
    /// A diferença (em bytes, por canal) entre os cantos de um triângulo até a qual ele sai liso: os 3 cantos com a média.
    /// O console desenha o triângulo com os 3 cantos iguais sem degradê (F3/FT3), que custa menos que o G3/GT3; 6 de
    /// 255 (~2%) não se vê no cenário escuro e devolve ao liso as paredes de luz uniforme (o LUZTEST mede o custo).
    /// </summary>
    public const int LisoAte = 6;

    /// <summary>Igual, com a diferença de liso dada (0 = todo triângulo com os cantos como saíram).</summary>
    public static byte[] Bloco(Resultado r, int primeira, int quantas, int lisoAte)
    {
        byte[] b = new byte[(8 + quantas * 9 + 3) & ~3];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(b, Magica);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), (uint)quantas);
        for (int i = 0; i < quantas * 3; i++)
        {
            Vector3 c = r.Cantos[primeira * 3 + i];
            b[8 + i * 3] = Byte(c.X);
            b[9 + i * 3] = Byte(c.Y);
            b[10 + i * 3] = Byte(c.Z);
        }
        for (int t = 0; t < quantas && lisoAte > 0; t++)
        {
            int o = 8 + t * 9, maior = 0;
            for (int k = 0; k < 3; k++)
            {
                int mn = Math.Min(b[o + k], Math.Min(b[o + 3 + k], b[o + 6 + k]));
                int mx = Math.Max(b[o + k], Math.Max(b[o + 3 + k], b[o + 6 + k]));
                maior = Math.Max(maior, mx - mn);
            }
            if (maior > lisoAte) continue;
            for (int k = 0; k < 3; k++)
            {
                byte m = (byte)((b[o + k] + b[o + 3 + k] + b[o + 6 + k] + 1) / 3);
                b[o + k] = b[o + 3 + k] = b[o + 6 + k] = m;
            }
        }
        return b;
    }

    /// <summary>Quantos triângulos do bloco saem lisos (os 3 cantos iguais): o relatório do custo.</summary>
    public static int Lisos(byte[] bloco)
    {
        int n = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bloco.AsSpan(4)), lisos = 0;
        for (int t = 0; t < n; t++)
        {
            int o = 8 + t * 9;
            if (bloco[o] == bloco[o + 3] && bloco[o] == bloco[o + 6] && bloco[o + 1] == bloco[o + 4] && bloco[o + 1] == bloco[o + 7] &&
                bloco[o + 2] == bloco[o + 5] && bloco[o + 2] == bloco[o + 8]) lisos++;
        }
        return lisos;
    }
}
