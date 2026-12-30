using System.Numerics;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.Producao;

/// <summary>
/// Um osso do personagem feito pela IA: o nome (o do personagem pronto: "CoxaE", "Cabeça"...), o pai (-1 = raiz), a
/// matriz de ligação (a pose em que a malha foi feita, no espaço do modelo: só rotação e posição) e a posição da junta
/// no espaço de ligação do pai (vale na ligação e em todas as animações).
/// </summary>
public sealed record IaOsso(string Nome, int Pai, Matrix4x4 Liga, Vector3 Local);

/// <summary>Um clipe passado do personagem pronto: a rotação local de cada osso em cada quadro (30 por segundo) e a posição da raiz.</summary>
public sealed record IaClipeRig(string Nome, bool Laco, Quaternion[][] Rot, Vector3[] Raiz);

/// <summary>O esqueleto ajustado à malha: os ossos, os pesos de cada vértice (até 2 ossos), os clipes e como foi ajustado.</summary>
public sealed record IaRigResultado(IaOsso[] Ossos, List<(int[] Ossos, float[] Pesos)> Pesos, List<IaClipeRig> Clipes, string Ajuste);

/// <summary>
/// O rigging automático do personagem da IA (item 38), com código próprio. A malha chega no espaço do jogo de PS2: Y para
/// cima, a frente em +Z, a esquerda do personagem em +X, os pés em Y = 0, em metros. O esqueleto é o de um personagem
/// pronto do Studio (<see cref="CharacterPresets"/>: o Humano tem 11 ossos, a Aranha 19, bem abaixo dos 30 da paleta
/// da VU1), porque as animações dele já existem e passam para a malha nova:
/// <list type="number">
/// <item><b>O ajuste.</b> No humano, a altura dá a escala e a malha dá o resto: a largura do peito põe os ombros, a ponta
/// de cada braço (a mão, na pose T ou A) dá a direção e o comprimento do braço e do antebraço, e o centro de cada pé dá
/// a direção e o comprimento da perna. Nos outros (cão, aranha, corvo) o esqueleto é esticado pela caixa da malha em
/// cada eixo.</item>
/// <item><b>Os pesos.</b> Cada osso tem o volume das peças do personagem pronto (as caixas), levado para a pose da
/// malha. Cada vértice vai para o osso mais perto; se o 2º está quase tão perto (a junta), divide entre os dois. Depois
/// os pesos se espalham pelos vizinhos da malha (uma difusão curta, como o calor) e ficam só os 2 maiores: a regra do
/// PS2 de no máximo 2 ossos por vértice.</item>
/// <item><b>As animações.</b> Os clipes do personagem pronto (parado, andar, correr, pular, atacar...) com a rotação de
/// cada osso igual e os comprimentos da malha nova. A diferença entre a pose da malha (os braços abertos) e a do
/// personagem pronto (os braços para baixo) fica na matriz de ligação: no "parado" os braços descem.</item>
/// </list>
/// </summary>
public static class IaRig
{
    /// <summary>Os personagens prontos que servem de esqueleto (o 1º é o humano).</summary>
    public static readonly string[] Esqueletos = ["Humano", "Pessoa estranha", "Soldado", "Cão monstro", "Aranha gigante", "Corvo"];

    /// <summary>A troca do espaço do personagem pronto (o do PS1: Y para baixo, a esquerda em -X) para o do jogo de PS2
    /// (Y para cima, a esquerda em +X): um giro de 180° em volta de Z, sem espelhar.</summary>
    private static readonly Matrix4x4 P = Matrix4x4.CreateScale(-1, -1, 1);

    private static Matrix4x4 Conj(Matrix4x4 m) => P * m * P;

    private static Quaternion Conj(Quaternion q) => new(-q.X, -q.Y, q.Z, q.W);

    private static Vector3 Conj(Vector3 v) => new(-v.X, -v.Y, v.Z);

    private static Matrix4x4 SoRotacao(Matrix4x4 m) => m with { M41 = 0, M42 = 0, M43 = 0 };

    /// <summary>O giro mais curto que leva a direção <paramref name="de"/> para <paramref name="para"/>.</summary>
    public static Quaternion Giro(Vector3 de, Vector3 para)
    {
        de = Vector3.Normalize(de);
        para = Vector3.Normalize(para);
        float d = Vector3.Dot(de, para);
        if (d > 0.99999f) return Quaternion.Identity;
        if (d < -0.99999f)
        {
            Vector3 eixo = MathF.Abs(de.X) < 0.9f ? Vector3.Cross(de, Vector3.UnitX) : Vector3.Cross(de, Vector3.UnitY);
            return Quaternion.CreateFromAxisAngle(Vector3.Normalize(eixo), MathF.PI);
        }
        Vector3 c = Vector3.Cross(de, para);
        return Quaternion.Normalize(new Quaternion(c, 1 + d));
    }

    /// <summary>O personagem pronto no espaço do jogo de PS2, em repouso.</summary>
    private sealed class Modelo
    {
        public required string Nome;
        public required List<SceneObject> Objs;
        public required SceneObject Raiz;
        public required List<SceneObject> Partes; // sem a raiz, pais antes dos filhos
        public required int[] Pais;
        public required Matrix4x4[] Global; // a matriz de repouso de cada peça (rotação + junta)
        public required List<(Vector3 Min, Vector3 Max)>[] Caixas; // no espaço de cada peça
        public Vector3 Min, Max; // a caixa do corpo inteiro

        public int Osso(string nome) => Partes.FindIndex(p => p.Name == nome);
        public Vector3 Junta(int b) => Global[b].Translation;
    }

    private static Modelo Ler(string preset, bool clipesNaturais)
    {
        List<SceneObject> objs = CharacterPresets.Create(preset, Vector3.Zero);
        SceneObject raiz = objs[0];
        // os clipes de gente no lugar dos do pronto (feitos para as caixas: na malha da IA o andar parecia um robô, DT-130)
        if (clipesNaturais && CharacterPresets.HumanClipsNaturais(preset) is { } naturais)
            raiz.Clips = [.. (raiz.Clips ?? []).Select(c => naturais.FirstOrDefault(x => x.Name == c.Name) ?? c)];
        List<(SceneObject Part, Matrix4x4 Model)> ms = CharacterRig.ModelSpace(objs, raiz, null, 0);
        var partes = ms.Select(x => x.Part).ToList();
        int n = partes.Count;
        var m = new Modelo
        {
            Nome = preset, Objs = objs, Raiz = raiz, Partes = partes,
            Pais = [.. partes.Select(p => partes.FindIndex(q => q.Id == p.ParentId))],
            Global = [.. ms.Select(x => Conj(x.Model))],
            Caixas = new List<(Vector3, Vector3)>[n],
        };
        m.Min = new Vector3(float.MaxValue);
        m.Max = new Vector3(float.MinValue);
        for (int b = 0; b < n; b++)
        {
            // as peças são caixas de 8 vértices (CharacterPresets.Mesh), no espaço da peça
            List<Vector3> pos = partes[b].Mesh.Positions;
            m.Caixas[b] = [];
            for (int i = 0; i + 8 <= pos.Count; i += 8)
            {
                Vector3 a = new(float.MaxValue), z = new(float.MinValue);
                for (int k = 0; k < 8; k++)
                {
                    Vector3 p = Conj(pos[i + k] * partes[b].Scale);
                    a = Vector3.Min(a, p);
                    z = Vector3.Max(z, p);
                    Vector3 g = Vector3.Transform(p, m.Global[b]);
                    m.Min = Vector3.Min(m.Min, g);
                    m.Max = Vector3.Max(m.Max, g);
                }
                m.Caixas[b].Add((a, z));
            }
        }
        return m;
    }

    /// <summary>Se o esqueleto é de gente (duas pernas, dois braços): o ajuste pelas medidas da malha.</summary>
    public static bool EhHumano(string preset) => preset is "Humano" or "Pessoa estranha" or "Soldado";

    /// <summary>
    /// Faz o rig da malha <paramref name="pos"/>/<paramref name="tris"/> (o espaço do jogo de PS2, ver a classe) com o
    /// esqueleto do personagem pronto <paramref name="preset"/>. <paramref name="caixa"/> troca a caixa da malha no ajuste
    /// pela caixa (a aranha, DT-127: as patas novas foram feitas pela caixa da malha original). <paramref name="clipesNaturais"/>:
    /// na gente, os clipes de pessoa (<see cref="CharacterPresets.HumanClipsNaturais"/>, o personagem da IA); false = os do
    /// pronto (o próprio pronto aberto no editor de personagem: as peças do PS1 andam com os clipes dele).
    /// </summary>
    public static IaRigResultado Fazer(IReadOnlyList<Vector3> pos, IReadOnlyList<(int A, int B, int C)> tris, string preset, (Vector3 Min, Vector3 Max)? caixa = null,
        bool clipesNaturais = true)
    {
        if (!CharacterPresets.Names.Contains(preset)) throw new IaException($"\"{preset}\" não é um personagem pronto ({string.Join(", ", CharacterPresets.Names)}).");
        if (pos.Count == 0 || tris.Count == 0) throw new IaException("A malha do personagem está vazia.");
        Modelo t = Ler(preset, clipesNaturais);
        int n = t.Partes.Count;
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (Vector3 p in pos)
        {
            mn = Vector3.Min(mn, p);
            mx = Vector3.Max(mx, p);
        }
        if (caixa is { } cx) (mn, mx) = cx;
        // o ajuste: as juntas, a correção de direção e o esticamento de cada osso
        var junta = new Vector3[n];
        var dir = Enumerable.Repeat(Quaternion.Identity, n).ToArray();
        var volume = new Matrix4x4[n];
        var maos = new List<(int Ante, Vector3 Mao)>();
        string ajuste;
        // o pescoço pela forma (DT-231): no humano em que o ajuste pelas medidas falha (os braços fora da pose T)
        float? pescoco = null;
        if (EhHumano(preset) && AjustarHumano(t, pos, tris, mn, mx, junta, dir, volume, null, maos) is { } ok)
        {
            ajuste = ok;
        }
        else if (EhHumano(preset) && (pescoco = Pescoco(pos, tris, mn, mx)) is { } yp &&
            AjustarHumano(t, pos, tris, mn, mx, junta, dir, volume, yp, maos) is { } forma)
        {
            ajuste = forma;
        }
        else
        {
            for (int b = 0; b < n; b++) dir[b] = Quaternion.Identity;
            maos.Clear();
            AjustarPelaCaixa(t, mn, mx, junta, volume);
            ajuste = "pela caixa da malha (o esqueleto do personagem pronto esticado em X, Y e Z)";
            if (pescoco is { } yc) ajuste += $", com a cabeça cortada pela forma (o pescoço a {yc - mn.Y:0.00} m do chão)";
        }
        var giro = Enumerable.Repeat(Matrix4x4.Identity, n).ToArray();
        IaOsso[] ossos = Ossos(t, dir, giro, junta);
        List<(int[], float[])> pesos = Pesos(pos, tris, t, volume, mx.Y - mn.Y);
        if (pescoco is { } corte) CortarCabeca(pesos, pos, t, corte, mx.Y - mn.Y);
        List<IaClipeRig> clipes = Clipes(t, ossos, junta);
        // a mão de lado (DT-130): o giro do antebraço em volta do eixo dele não vem da direção do braço; sem ele a mão descia
        // com a orientação da pose T (de chapa para a frente ou para trás, "aberta ao contrário"). O giro escolhido deixa o
        // plano da mão (medido na malha) de lado no "parado": a palma virada para a coxa
        if (maos.Count > 0 && clipes.FirstOrDefault(c => c.Nome == "parado") is { } parado)
        {
            Matrix4x4[] pose = Pose(ossos, parado, 0);
            var giros = new List<string>();
            foreach (var (ante, mao) in maos)
            {
                if (NormalDaMao(pos, mao, mx.Y - mn.Y) is not { } nm || !Matrix4x4.Invert(ossos[ante].Liga, out Matrix4x4 inv)) continue;
                Vector3 eixo = Vector3.Normalize(mao - junta[ante]);
                Matrix4x4 s0 = SoRotacao(inv * pose[ante]);
                float melhor = -1, angulo = 0;
                for (int g = -180; g < 180; g++)
                {
                    float a = g * MathF.PI / 180;
                    Vector3 v = Vector3.TransformNormal(Vector3.TransformNormal(nm, Matrix4x4.CreateFromAxisAngle(eixo, -a)), s0);
                    // a normal da mão em X (o plano de lado); entre os quase iguais, o menor giro
                    float nota = MathF.Abs(v.X) - 0.0005f * MathF.Abs(g);
                    if (nota > melhor)
                    {
                        melhor = nota;
                        angulo = a;
                    }
                }
                giro[ante] = Matrix4x4.CreateFromAxisAngle(eixo, angulo);
                giros.Add($"{t.Partes[ante].Name} {angulo * 180 / MathF.PI:0}°");
            }
            if (giros.Count > 0)
            {
                ossos = Ossos(t, dir, giro, junta);
                ajuste += $"; a mão de lado pelo giro do antebraço ({string.Join(", ", giros)})";
            }
        }
        return new IaRigResultado(ossos, pesos, clipes, ajuste);
    }

    /// <summary>Os ossos pela correção de direção <paramref name="dir"/>, o giro em volta do eixo do osso <paramref name="giro"/>
    /// (no espaço da malha, em volta da junta) e as juntas.</summary>
    private static IaOsso[] Ossos(Modelo t, Quaternion[] dir, Matrix4x4[] giro, Vector3[] junta)
    {
        int n = t.Partes.Count;
        var liga = new Matrix4x4[n];
        for (int b = 0; b < n; b++)
            liga[b] = SoRotacao(t.Global[b]) * Matrix4x4.CreateFromQuaternion(dir[b]) * giro[b] * Matrix4x4.CreateTranslation(junta[b]);
        var ossos = new IaOsso[n];
        for (int b = 0; b < n; b++)
        {
            int pai = t.Pais[b];
            Vector3 local = pai < 0 ? junta[b] : Vector3.Transform(junta[b] - junta[pai], Matrix4x4.Transpose(SoRotacao(liga[pai])));
            ossos[b] = new IaOsso(t.Partes[b].Name, pai, liga[b], local);
        }
        return ossos;
    }

    /// <summary>
    /// A normal do plano da mão (a direção em que os vértices da mão menos se espalham, pela covariância), ou null se a
    /// malha tem poucos vértices ali ou a mão não é achatada (um toco redondo: o giro não importa).
    /// </summary>
    private static Vector3? NormalDaMao(IReadOnlyList<Vector3> pos, Vector3 mao, float altura)
    {
        float raio = 0.08f * altura;
        var v = pos.Where(p => Vector3.Distance(p, mao) < raio).ToList();
        if (v.Count < 8) return null;
        Vector3 c = v.Aggregate(Vector3.Zero, (a, p) => a + p) / v.Count;
        var m = new float[3, 3];
        foreach (Vector3 p in v)
        {
            Vector3 d = p - c;
            float[] e = [d.X, d.Y, d.Z];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++) m[i, j] += e[i] * e[j];
        }
        // Jacobi: os autovalores e os autovetores da matriz simétrica 3 x 3
        var vec = new float[3, 3] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
        for (int it = 0; it < 30; it++)
        {
            int pp = 0, qq = 1;
            if (MathF.Abs(m[0, 2]) > MathF.Abs(m[pp, qq])) (pp, qq) = (0, 2);
            if (MathF.Abs(m[1, 2]) > MathF.Abs(m[pp, qq])) (pp, qq) = (1, 2);
            if (MathF.Abs(m[pp, qq]) < 1e-12f) break;
            float th = 0.5f * MathF.Atan2(2 * m[pp, qq], m[qq, qq] - m[pp, pp]);
            float cs = MathF.Cos(th), sn = MathF.Sin(th);
            for (int k = 0; k < 3; k++)
            {
                float a = m[k, pp], b = m[k, qq];
                m[k, pp] = cs * a - sn * b;
                m[k, qq] = sn * a + cs * b;
            }
            for (int k = 0; k < 3; k++)
            {
                float a = m[pp, k], b = m[qq, k];
                m[pp, k] = cs * a - sn * b;
                m[qq, k] = sn * a + cs * b;
            }
            for (int k = 0; k < 3; k++)
            {
                float a = vec[k, pp], b = vec[k, qq];
                vec[k, pp] = cs * a - sn * b;
                vec[k, qq] = sn * a + cs * b;
            }
        }
        int menor = 0, maior = 0;
        for (int i = 1; i < 3; i++)
        {
            if (m[i, i] < m[menor, menor]) menor = i;
            if (m[i, i] > m[maior, maior]) maior = i;
        }
        int meio = 3 - menor - maior;
        // a malha da IA faz a mão em bloco (uns 20 vértices no jogador de 2.000 triângulos): menor/meio perto de 0,65 já dá o plano
        if (menor == maior || m[menor, menor] > 0.85f * m[meio, meio]) return null;
        return Vector3.Normalize(new Vector3(vec[0, menor], vec[1, menor], vec[2, menor]));
    }

    // ------------------------------------------------------------------ o ajuste

    /// <summary>
    /// A metade da largura da malha numa faixa de altura, do meio (X = 0) até o 1º buraco do lado <paramref name="lado"/>:
    /// cada triângulo cortado na faixa dá um trecho de X, e os trechos que se encostam (a menos de <paramref name="buraco"/>)
    /// a partir do meio formam o tronco. Não depende de quantos vértices a malha tem.
    /// </summary>
    private static float Meia(IReadOnlyList<Vector3> pos, IReadOnlyList<(int A, int B, int C)> tris, float y0, float y1, int lado, float buraco)
    {
        var trechos = new List<(float A, float B)>();
        var poli = new List<Vector3>();
        var cortado = new List<Vector3>();
        foreach (var (a, b, c) in tris)
        {
            poli.Clear();
            poli.AddRange([pos[a], pos[b], pos[c]]);
            // o triângulo cortado pelos planos Y = y0 (fica o de cima) e Y = y1 (fica o de baixo)
            foreach (var (y, cima) in new[] { (y0, true), (y1, false) })
            {
                cortado.Clear();
                for (int i = 0; i < poli.Count; i++)
                {
                    Vector3 p = poli[i], q = poli[(i + 1) % poli.Count];
                    bool pd = cima ? p.Y >= y : p.Y <= y, qd = cima ? q.Y >= y : q.Y <= y;
                    if (pd) cortado.Add(p);
                    if (pd != qd) cortado.Add(Vector3.Lerp(p, q, (y - p.Y) / (q.Y - p.Y)));
                }
                (poli, cortado) = (cortado, poli);
                if (poli.Count == 0) break;
            }
            if (poli.Count == 0) continue;
            float mn = poli.Min(p => p.X * lado), mx = poli.Max(p => p.X * lado);
            if (mx >= 0) trechos.Add((MathF.Max(0, mn), mx));
        }
        if (trechos.Count == 0) return 0;
        float r = 0;
        foreach (var (a, b) in trechos.OrderBy(t => t.A))
        {
            if (a > r + buraco) break;
            r = MathF.Max(r, b);
        }
        return r;
    }

    /// <summary>
    /// O pescoço pela forma da malha (DT-231): a fatia mais fina do meio (X = 0) entre 76% e 94% da altura (o pescoço, ou a
    /// cabeça quando ela não é mais larga que ele) e, dali para baixo, enquanto a largura não passa de 1,25 vez a dela; o
    /// corte é onde os ombros começam (pelo menos 1,5 vez mais largos). Não depende da pose dos braços (eles ficam abaixo
    /// do pescoço na pose T, na pose A e caídos). Devolve a altura do corte (no Y da malha) ou null se não há pescoço.
    /// </summary>
    public static float? Pescoco(IReadOnlyList<Vector3> pos, IReadOnlyList<(int A, int B, int C)> tris, Vector3 mn, Vector3 mx)
    {
        float h = mx.Y - mn.Y;
        if (h < 1e-3f) return null;
        float Largura(int i) => Meia(pos, tris, mn.Y + 0.01f * i * h, mn.Y + 0.01f * (i + 1) * h, 1, 0.01f * h) +
            Meia(pos, tris, mn.Y + 0.01f * i * h, mn.Y + 0.01f * (i + 1) * h, -1, 0.01f * h);
        float melhor = float.MaxValue;
        int ip = 0;
        for (int i = 76; i <= 94; i++)
        {
            float w = Largura(i);
            if (w > 0 && w < melhor)
            {
                melhor = w;
                ip = i;
            }
        }
        // um pescoço (ou uma cabeça) de gente tem bem menos de um quarto da altura de largura
        if (melhor == float.MaxValue || melhor > 0.22f * h) return null;
        int fundo = ip;
        while (fundo > 60 && Largura(fundo - 1) is var w && w > 0 && w <= melhor * 1.25f) fundo--;
        // abaixo do corte, os ombros; acima, a cabeça com pelo menos 8% da altura
        float ombros = 0;
        for (int i = fundo - 8; i < fundo; i++) ombros = MathF.Max(ombros, Largura(i));
        if (ombros < melhor * 1.5f || fundo > 92 || fundo < 70) return null;
        return mn.Y + 0.01f * fundo * h;
    }

    /// <summary>
    /// O corte da cabeça no pescoço (DT-231): acima do pescoço o vértice é só da cabeça, abaixo ele não pega a cabeça, e
    /// numa faixa de 2% da altura em volta do corte a cabeça se mistura com o pai (o tronco), em no máximo 2 ossos.
    /// </summary>
    private static void CortarCabeca(List<(int[] Ossos, float[] Pesos)> pesos, IReadOnlyList<Vector3> pos, Modelo t, float yPescoco, float altura)
    {
        int cab = t.Osso("Cabeça");
        if (cab < 0 || t.Pais[cab] < 0) return;
        int pai = t.Pais[cab];
        float banda = 0.02f * altura;
        for (int v = 0; v < pos.Count; v++)
        {
            float d = pos[v].Y - yPescoco;
            if (d >= banda)
            {
                pesos[v] = ([cab], [1f]);
            }
            else if (d <= -banda)
            {
                int i = Array.IndexOf(pesos[v].Ossos, cab);
                if (i < 0) continue;
                // sai a cabeça; fica o outro osso (ou o pai, se só tinha a cabeça)
                pesos[v] = pesos[v].Ossos.Length == 1 ? ([pai], [1f]) : ([pesos[v].Ossos[1 - i]], [1f]);
            }
            else
            {
                float wc = (d + banda) / (2 * banda);
                pesos[v] = wc >= 0.999f ? ([cab], [1f]) : wc <= 0.001f ? ([pai], [1f]) : ([cab, pai], [wc, 1 - wc]);
            }
        }
    }

    /// <summary>
    /// O ajuste do humano pelas medidas da malha. Devolve null se a malha não parece um corpo de pé (aí vale o da caixa).
    /// Com <paramref name="pescoco"/> (o ajuste "pela forma", DT-231) os braços não precisam estar em T: o ombro sai da
    /// altura do pescoço, a mão é o ponto mais longe do ombro entre os que ficam por fora das pernas, e a cabeça começa
    /// no pescoço.
    /// </summary>
    private static string? AjustarHumano(Modelo t, IReadOnlyList<Vector3> pos, IReadOnlyList<(int A, int B, int C)> tris, Vector3 mn, Vector3 mx, Vector3[] junta, Quaternion[] dir, Matrix4x4[] volume, float? pescoco,
        List<(int Ante, Vector3 Mao)> maos)
    {
        maos.Clear(); // de uma tentativa anterior que falhou (o ajuste pelas medidas antes do pela forma)
        float h = mx.Y - mn.Y, ht = t.Max.Y - t.Min.Y;
        if (h < 1e-3f || ht < 1e-3f) return null;
        float s = h / ht;
        int n = t.Partes.Count;
        for (int b = 0; b < n; b++) junta[b] = t.Junta(b) * s;
        // a ponta de cada osso dos membros: a junta do filho, ou (no antebraço e na canela) o fim das caixas dele
        var pontaT = new Vector3?[n];
        var ponta = new Vector3?[n];
        string[] membros = ["Braço", "Antebraço", "Coxa", "Canela"];
        foreach (string lado in new[] { "E", "D" })
        {
            foreach (string m in membros)
            {
                int b = t.Osso(m + lado);
                if (b < 0) return null;
                int filho = Enumerable.Range(0, n).FirstOrDefault(f => t.Pais[f] == b && membros.Any(x => t.Partes[f].Name == x + lado), -1);
                if (filho >= 0)
                {
                    pontaT[b] = t.Junta(filho);
                    continue;
                }
                Vector3 eixo = Vector3.Normalize(t.Junta(b) - t.Junta(t.Pais[b]));
                float longe = 0;
                foreach (var (a, z) in t.Caixas[b])
                {
                    for (int k = 0; k < 8; k++)
                    {
                        Vector3 c = new((k & 1) != 0 ? z.X : a.X, (k & 2) != 0 ? z.Y : a.Y, (k & 4) != 0 ? z.Z : a.Z);
                        longe = MathF.Max(longe, Vector3.Dot(Vector3.Transform(c, t.Global[b]) - t.Junta(b), eixo));
                    }
                }
                pontaT[b] = t.Junta(b) + eixo * longe;
            }
        }
        var medidas = new List<string>();
        foreach (var (lado, sx) in new[] { ("E", 1), ("D", -1) })
        {
            int braco = t.Osso("Braço" + lado), ante = t.Osso("Antebraço" + lado), coxa = t.Osso("Coxa" + lado), canela = t.Osso("Canela" + lado);
            Vector3 ombro;
            Vector3? mao = null;
            float dm = 0;
            if (pescoco is { } yp)
            {
                // pela forma: o ombro logo abaixo do pescoço, na largura dos ombros
                float largOmbro = Meia(pos, tris, yp - 0.09f * h, yp - 0.05f * h, sx, 0.01f * h);
                if (largOmbro <= 0) return null;
                ombro = new Vector3(sx * Math.Clamp(largOmbro * 0.8f, 0.08f * h, 0.14f * h),
                    Math.Clamp(yp - 0.05f * h, mn.Y + 0.74f * h, mn.Y + 0.86f * h), junta[braco].Z);
                // a mão: o ponto mais longe do ombro entre os que ficam por fora das pernas (medidas na altura das coxas,
                // onde a mão caída não chega) e acima de 30% da altura
                float perna = 0;
                foreach (Vector3 p in pos)
                    if (p.Y >= mn.Y + 0.22f * h && p.Y <= mn.Y + 0.30f * h && p.X * sx > 0) perna = MathF.Max(perna, p.X * sx);
                if (perna <= 0) return null;
                foreach (Vector3 p in pos)
                {
                    if (p.X * sx <= perna * 1.15f || p.Y < mn.Y + 0.30f * h || p.Y > ombro.Y + 0.10f * h) continue;
                    float d = Vector3.Distance(p, ombro);
                    if (d > dm)
                    {
                        dm = d;
                        mao = p;
                    }
                }
            }
            else
            {
                // o tronco na barriga (de 58 a 64% da altura: abaixo dos braços na pose T, separado deles na pose A); num corpo
                // baixo de cabeça grande os braços abertos ficam nessa altura (o "tronco" passa de 20% da altura): desce a faixa
                float peito = 0;
                foreach (float faixa in new[] { 0.58f, 0.52f, 0.46f })
                {
                    peito = Meia(pos, tris, mn.Y + faixa * h, mn.Y + (faixa + 0.06f) * h, sx, 0.01f * h);
                    if (peito <= 0.2f * h) break;
                }
                if (peito < 0.04f * h || peito > 0.2f * h) return null;
                // a altura do ombro: o meio da raiz do braço (os vértices logo fora do tronco, acima da barriga)
                var raizBraco = pos.Where(p => p.Y > mn.Y + 0.64f * h && p.X * sx > peito + 0.03f * h && p.X * sx < peito + 0.12f * h).ToList();
                float yOmbro = raizBraco.Count > 0 ? Math.Clamp(raizBraco.Average(p => p.Y), mn.Y + 0.74f * h, mn.Y + 0.86f * h) : junta[braco].Y;
                ombro = new Vector3(sx * Math.Clamp(peito, 0.08f * h, 0.14f * h), yOmbro, junta[braco].Z);
                // o braço: os vértices de fora do tronco acima da cintura; a ponta é o mais longe do ombro
                foreach (Vector3 p in pos)
                {
                    if (p.X * sx < peito + 0.03f * h || p.Y < mn.Y + 0.45f * h) continue;
                    float d = Vector3.Distance(p, ombro);
                    if (d > dm)
                    {
                        dm = d;
                        mao = p;
                    }
                }
            }
            if (mao is not { } ponMao || dm < 0.2f * h) return null;
            float fracCotovelo = Vector3.Distance(t.Junta(braco), pontaT[braco]!.Value) /
                (Vector3.Distance(t.Junta(braco), pontaT[braco]!.Value) + Vector3.Distance(t.Junta(ante), pontaT[ante]!.Value));
            junta[braco] = ombro;
            junta[ante] = ombro + (ponMao - ombro) * fracCotovelo;
            ponta[braco] = junta[ante];
            ponta[ante] = ponMao;
            maos.Add((ante, ponMao));
            // a perna: o centro do pé (os vértices até 8% da altura, do lado dele)
            var pe = pos.Where(p => p.Y <= mn.Y + 0.08f * h && p.X * sx > 0).ToList();
            if (pe.Count < 3) return null;
            var sola = new Vector3(pe.Average(p => p.X), mn.Y, pe.Average(p => p.Z));
            float fracJoelho = Vector3.Distance(t.Junta(coxa), pontaT[coxa]!.Value) /
                (Vector3.Distance(t.Junta(coxa), pontaT[coxa]!.Value) + Vector3.Distance(t.Junta(canela), pontaT[canela]!.Value));
            // o joelho fica no caminho do quadril até a sola, um pouco à frente (como no personagem pronto)
            junta[canela] = junta[coxa] + (sola - junta[coxa]) * fracJoelho;
            ponta[coxa] = junta[canela];
            ponta[canela] = sola;
            medidas.Add($"{(lado == "E" ? "esquerda" : "direita")}: ombro a {MathF.Abs(ombro.X):0.00} m do meio e {ombro.Y:0.00} m do chão, braço {dm:0.00} m");
        }
        if (pescoco is { } yc && t.Osso("Cabeça") is int cab and >= 0) junta[cab] = junta[cab] with { Y = yc };
        // a correção de direção e o esticamento de cada membro; o resto só na escala da altura
        for (int b = 0; b < n; b++)
        {
            Matrix4x4 rot = SoRotacao(t.Global[b]);
            if (ponta[b] is { } pf && pontaT[b] is { } pt)
            {
                Vector3 dt = pt - t.Junta(b), df = pf - junta[b];
                dir[b] = Giro(dt, df);
                float k = df.Length() / MathF.Max(1e-5f, dt.Length());
                // o eixo do osso, no espaço da peça (o do pai até a junta, a mesma conta de pontaT)
                Vector3 eixoLocal = Vector3.Normalize(Vector3.Transform(dt, Matrix4x4.Transpose(rot)));
                volume[b] = Esticar(eixoLocal, k, s) * rot * Matrix4x4.CreateFromQuaternion(dir[b]) * Matrix4x4.CreateTranslation(junta[b]);
            }
            else
            {
                volume[b] = Matrix4x4.CreateScale(s) * rot * Matrix4x4.CreateTranslation(junta[b]);
            }
        }
        return pescoco is { } pc
            ? $"pela forma da malha, fora da pose T (altura {h:0.00} m; pescoço a {pc - mn.Y:0.00} m; {string.Join("; ", medidas)})"
            : $"pelas medidas da malha (altura {h:0.00} m; {string.Join("; ", medidas)})";
    }

    /// <summary>Uma escala de <paramref name="k"/> ao longo de <paramref name="eixo"/> e <paramref name="s"/> nas outras direções.</summary>
    private static Matrix4x4 Esticar(Vector3 eixo, float k, float s)
    {
        // s·I + (k - s)·e·eᵀ
        float d = k - s;
        return new Matrix4x4(
            s + d * eixo.X * eixo.X, d * eixo.X * eixo.Y, d * eixo.X * eixo.Z, 0,
            d * eixo.Y * eixo.X, s + d * eixo.Y * eixo.Y, d * eixo.Y * eixo.Z, 0,
            d * eixo.Z * eixo.X, d * eixo.Z * eixo.Y, s + d * eixo.Z * eixo.Z, 0,
            0, 0, 0, 1);
    }

    /// <summary>O ajuste pela caixa: o esqueleto e as peças esticados para a caixa da malha em cada eixo.</summary>
    private static void AjustarPelaCaixa(Modelo t, Vector3 mn, Vector3 mx, Vector3[] junta, Matrix4x4[] volume)
    {
        Vector3 et = t.Max - t.Min, em = mx - mn;
        Vector3 k = new(et.X > 1e-4f ? em.X / et.X : 1, et.Y > 1e-4f ? em.Y / et.Y : 1, et.Z > 1e-4f ? em.Z / et.Z : 1);
        Vector3 ct = new((t.Min.X + t.Max.X) / 2, t.Min.Y, (t.Min.Z + t.Max.Z) / 2), cm = new((mn.X + mx.X) / 2, mn.Y, (mn.Z + mx.Z) / 2);
        Matrix4x4 mapa = Matrix4x4.CreateTranslation(-ct) * Matrix4x4.CreateScale(k) * Matrix4x4.CreateTranslation(cm);
        for (int b = 0; b < t.Partes.Count; b++)
        {
            junta[b] = Vector3.Transform(t.Junta(b), mapa);
            volume[b] = t.Global[b] * mapa;
        }
    }

    /// <summary>
    /// As peças (as caixas) de cada osso do personagem pronto <paramref name="preset"/> esticadas para a caixa
    /// (<paramref name="mn"/>, <paramref name="mx"/>), como no ajuste pela caixa do <see cref="Fazer"/>: o osso, o centro e os
    /// 3 eixos da caixa (cada um com o comprimento da meia medida), no espaço do jogo.
    /// </summary>
    public static List<(string Osso, Vector3 Centro, Vector3 Ex, Vector3 Ey, Vector3 Ez)> PecasPelaCaixa(string preset, Vector3 mn, Vector3 mx)
    {
        Modelo t = Ler(preset, false);
        int n = t.Partes.Count;
        var junta = new Vector3[n];
        var volume = new Matrix4x4[n];
        AjustarPelaCaixa(t, mn, mx, junta, volume);
        var r = new List<(string, Vector3, Vector3, Vector3, Vector3)>();
        for (int b = 0; b < n; b++)
            foreach (var (a, z) in t.Caixas[b])
            {
                Vector3 c = (a + z) / 2, h = (z - a) / 2;
                r.Add((t.Partes[b].Name, Vector3.Transform(c, volume[b]), Vector3.TransformNormal(new Vector3(h.X, 0, 0), volume[b]),
                    Vector3.TransformNormal(new Vector3(0, h.Y, 0), volume[b]), Vector3.TransformNormal(new Vector3(0, 0, h.Z), volume[b])));
            }
        return r;
    }

    // ------------------------------------------------------------------ os pesos

    /// <summary>A distância do ponto ao volume do osso (0 dentro de uma caixa).</summary>
    private static float Distancia(Vector3 p, Modelo t, int b, Matrix4x4 vol, Matrix4x4 inv)
    {
        Vector3 local = Vector3.Transform(p, inv);
        float melhor = float.MaxValue;
        foreach (var (a, z) in t.Caixas[b])
        {
            Vector3 c = Vector3.Clamp(local, a, z);
            melhor = MathF.Min(melhor, Vector3.Distance(p, Vector3.Transform(c, vol)));
        }
        return melhor;
    }

    private static List<(int[], float[])> Pesos(IReadOnlyList<Vector3> pos, IReadOnlyList<(int A, int B, int C)> tris, Modelo t, Matrix4x4[] volume, float altura)
    {
        int n = t.Partes.Count, nv = pos.Count;
        var inv = new Matrix4x4[n];
        for (int b = 0; b < n; b++)
            if (!Matrix4x4.Invert(volume[b], out inv[b])) throw new IaException($"O osso {t.Partes[b].Name} ficou sem volume no ajuste.");
        float junta = 0.04f * altura; // a faixa em que dois ossos dividem o vértice
        var w = new float[nv, n];
        var dist = new float[n];
        for (int v = 0; v < nv; v++)
        {
            for (int b = 0; b < n; b++) dist[b] = Distancia(pos[v], t, b, volume[b], inv[b]);
            int b1 = 0;
            for (int b = 1; b < n; b++)
                if (dist[b] < dist[b1]) b1 = b;
            int b2 = -1;
            for (int b = 0; b < n; b++)
                if (b != b1 && (b2 < 0 || dist[b] < dist[b2])) b2 = b;
            float dif = b2 >= 0 ? dist[b2] - dist[b1] : float.MaxValue;
            if (dif >= junta)
            {
                w[v, b1] = 1;
            }
            else
            {
                float w2 = 0.5f * (1 - dif / junta);
                w[v, b1] = 1 - w2;
                w[v, b2] = w2;
            }
        }
        // a difusão: os pesos se misturam com os dos vizinhos da malha (2 passadas)
        var viz = Enumerable.Range(0, nv).Select(_ => new HashSet<int>()).ToArray();
        foreach (var (a, b, c) in tris)
        {
            viz[a].Add(b); viz[a].Add(c);
            viz[b].Add(a); viz[b].Add(c);
            viz[c].Add(a); viz[c].Add(b);
        }
        for (int passo = 0; passo < 2; passo++)
        {
            var nw = new float[nv, n];
            for (int v = 0; v < nv; v++)
            {
                int k = viz[v].Count;
                for (int b = 0; b < n; b++)
                {
                    float soma = 0;
                    foreach (int u in viz[v]) soma += w[u, b];
                    nw[v, b] = k > 0 ? 0.5f * w[v, b] + 0.5f * soma / k : w[v, b];
                }
            }
            w = nw;
        }
        // só os 2 maiores, somando 1
        var r = new List<(int[], float[])>(nv);
        for (int v = 0; v < nv; v++)
        {
            int b1 = 0;
            for (int b = 1; b < n; b++)
                if (w[v, b] > w[v, b1]) b1 = b;
            int b2 = -1;
            for (int b = 0; b < n; b++)
                if (b != b1 && w[v, b] > 0 && (b2 < 0 || w[v, b] > w[v, b2])) b2 = b;
            float s1 = w[v, b1], s2 = b2 >= 0 ? w[v, b2] : 0;
            if (b2 < 0 || s2 < 0.02f * (s1 + s2)) r.Add(([b1], [1f]));
            else r.Add(([b1, b2], [s1 / (s1 + s2), s2 / (s1 + s2)]));
        }
        return r;
    }

    // ------------------------------------------------------------------ as animações

    private static List<IaClipeRig> Clipes(Modelo t, IaOsso[] ossos, Vector3[] junta)
    {
        int n = t.Partes.Count;
        int raiz = Array.FindIndex(ossos, o => o.Pai < 0);
        Vector3 jt = t.Junta(raiz), jf = junta[raiz];
        // a raiz anda na mesma proporção do esqueleto (a altura do quadril)
        float s = jt.Y > 1e-4f ? jf.Y / jt.Y : 1;
        var lista = new List<IaClipeRig>();
        foreach (AnimationClip c in t.Raiz.Clips ?? [])
        {
            int quadros = Math.Min(c.FrameCount, Ps2.Ps2Personagem.MaxQuadros);
            var rot = new Quaternion[quadros][];
            var pr = new Vector3[quadros];
            for (int f = 0; f < quadros; f++)
            {
                rot[f] = new Quaternion[n];
                for (int b = 0; b < n; b++)
                {
                    SceneObject p = t.Partes[b];
                    if (c.Sample(p.Name, f) is { } amostra)
                    {
                        rot[f][b] = Quaternion.Normalize(Conj(amostra.Rotation));
                        if (b == raiz) pr[f] = jf + (Conj(amostra.Position) - jt) * s;
                    }
                    else
                    {
                        rot[f][b] = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(SoRotacao(Conj(CharacterRig.LocalAt(p, null, 0)))));
                        if (b == raiz) pr[f] = jf;
                    }
                }
            }
            lista.Add(new IaClipeRig(c.Name, c.Loop, rot, pr));
        }
        return lista;
    }

    /// <summary>A matriz de cada osso no quadro <paramref name="f"/> do clipe (espaço do modelo), a partir das rotações locais e das juntas.</summary>
    public static Matrix4x4[] Pose(IaOsso[] ossos, IaClipeRig c, int f)
    {
        var g = new Matrix4x4[ossos.Length];
        for (int b = 0; b < ossos.Length; b++)
        {
            Vector3 tr = ossos[b].Pai < 0 ? c.Raiz[f] : ossos[b].Local;
            Matrix4x4 local = Matrix4x4.CreateFromQuaternion(c.Rot[f][b]) * Matrix4x4.CreateTranslation(tr);
            g[b] = ossos[b].Pai < 0 ? local : local * g[ossos[b].Pai];
        }
        return g;
    }

    /// <summary>A rotação local de ligação de cada osso (a da ligação em relação à do pai).</summary>
    public static Quaternion RotacaoLocalDeLiga(IaOsso[] ossos, int b)
    {
        Matrix4x4 r = SoRotacao(ossos[b].Liga);
        if (ossos[b].Pai >= 0) r *= Matrix4x4.Transpose(SoRotacao(ossos[ossos[b].Pai].Liga));
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(r));
    }
}
