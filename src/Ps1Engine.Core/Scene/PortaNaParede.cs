using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// O vão que a porta abre na parede (no espaço do Studio: metros, Y para baixo; o chão é a base da parede): a caixa do
/// vão atravessando a parede, o eixo da espessura (0 = X, 2 = Z), o lado de cada face e onde a porta fica.
/// </summary>
public sealed record VaoDaPorta(Vector3 Min, Vector3 Max, int EixoEspessura, float FaceA, float FaceB, bool Janela)
{
    /// <summary>O eixo do comprimento da parede (o outro horizontal).</summary>
    public int EixoComprimento => EixoEspessura == 0 ? 2 : 0;

    public Vector3 Centro => (Min + Max) / 2;

    /// <summary>A largura e a altura do vão.</summary>
    public float Largura => PortaNaParede.Eixo(Max - Min, EixoComprimento);

    public float Altura => Max.Y - Min.Y;

    /// <summary>Um ponto a <paramref name="metros"/> do vão, de um lado (+1) ou do outro (−1) da parede, no chão.</summary>
    public Vector3 Fora(int lado, float metros)
    {
        Vector3 c = Centro;
        float face = lado > 0 ? MathF.Max(FaceA, FaceB) : MathF.Min(FaceA, FaceB);
        c = PortaNaParede.ComEixo(c, EixoEspessura, face + lado * metros);
        return new Vector3(c.X, Janela ? Max.Y : 0, c.Z);
    }
}

/// <summary>O resultado do corte: a malha nova da parede (no espaço do objeto) e o vão.</summary>
public sealed record CorteDaParede(SceneMesh Malha, VaoDaPorta Vao);

/// <summary>
/// A porta que recorta a parede (item 52c, parte 2.4), comum ao PS1 e ao editor de cena do PS2: a porta posta sobre uma
/// parede alinhada (girada só de 90 em 90 graus em volta do Y) tira da malha da parede o vão do tamanho da porta, de
/// lado a lado da espessura, e fecha os lados do vão (os batentes e a verga). O corte é feito no espaço do mundo, com
/// planos alinhados aos eixos (Sutherland–Hodgman), e a malha volta para o espaço do objeto; a UV de cada pedaço é
/// interpolada; pedaços sem área não entram (nenhum triângulo degenerado). Quem chama refaz o portal, a colisão e a
/// grade de navegação (que saem da malha) e guarda o passo no desfazer.
/// </summary>
public static class PortaNaParede
{
    /// <summary>A parede tem de sobrar dos dois lados e em cima do vão (metros).</summary>
    public const float Sobra = 0.05f;

    /// <summary>A parede mais grossa que a porta atravessa (metros).</summary>
    public const float EspessuraMax = 0.6f;

    /// <summary>A porta encostada no chão até esta altura vira um vão até o chão (senão é uma janela).</summary>
    public const float ChaoAte = 0.15f;

    internal static float Eixo(Vector3 v, int i) => i == 0 ? v.X : i == 1 ? v.Y : v.Z;

    internal static Vector3 ComEixo(Vector3 v, int i, float x) => i == 0 ? new Vector3(x, v.Y, v.Z) : i == 1 ? new Vector3(v.X, x, v.Z) : new Vector3(v.X, v.Y, x);

    /// <summary>É uma porta (os objetos "Porta" do Studio; "Parede com porta" não).</summary>
    public static bool EhPorta(SceneObject o) =>
        o.Name.StartsWith("Porta", StringComparison.OrdinalIgnoreCase) && o.Kind != ObjectKind.Camera;

    /// <summary>A parede está alinhada: girada só em volta do Y, de 90 em 90 graus, sem espelho.</summary>
    public static bool Alinhada(SceneObject o) =>
        Encaixe.Alinhado90(o.RotationDegrees) && Near0(o.RotationDegrees.X) && Near0(o.RotationDegrees.Z) && o.Scale.X > 0 && o.Scale.Y > 0 && o.Scale.Z > 0;

    private static bool Near0(float deg)
    {
        float d = SceneDocument.WrapDegrees(deg);
        return d < 0.01f || d > 359.99f;
    }

    /// <summary>
    /// A parede sob a porta: um objeto de cenário alinhado, fino (até <see cref="EspessuraMax"/>), cuja caixa cruza a da
    /// porta; com várias, a que tem mais volume em comum. null = nenhuma.
    /// </summary>
    public static SceneObject? ParedeSob(SceneDocument doc, SceneObject porta)
    {
        Caixa p = Encaixe.CaixaDoMundo(doc, porta);
        SceneObject? melhor = null;
        float melhorV = 0;
        foreach (SceneObject o in doc.Objects)
        {
            if (o.Id == porta.Id || o.Hidden || o.Kind != ObjectKind.Scenery || EhPorta(o) || o.Mesh.Triangles.Count == 0 || !Alinhada(o)) continue;
            if (o.ParentId is { } pai && doc.Find(pai) is { } po && !Alinhada(po)) continue;
            Caixa w = Encaixe.CaixaDoMundo(doc, o);
            Vector3 t = w.Max - w.Min;
            if (MathF.Min(t.X, t.Z) > EspessuraMax || MathF.Max(t.X, t.Z) < 0.5f) continue;
            Vector3 a = Vector3.Max(p.Min, w.Min), b = Vector3.Min(p.Max, w.Max);
            Vector3 s = b - a;
            if (s.X <= 0 || s.Y <= 0 || s.Z <= 0) continue;
            float v = s.X * s.Y * s.Z;
            if (v > melhorV)
            {
                melhorV = v;
                melhor = o;
            }
        }
        return melhor;
    }

    /// <summary>
    /// O vão que a porta abre na parede (sem mexer em nada). Devolve null e o motivo se não dá: a porta passa da ponta
    /// ou do alto da parede, não está na parede, a parede não é alinhada.
    /// </summary>
    public static VaoDaPorta? Vao(SceneDocument doc, SceneObject parede, SceneObject porta, out string erro)
    {
        erro = "";
        if (!Alinhada(parede))
        {
            erro = "a parede não está alinhada (gire só de 90 em 90 graus em volta do Y)";
            return null;
        }
        Caixa w = Encaixe.CaixaDoMundo(doc, parede), p = Encaixe.CaixaDoMundo(doc, porta);
        Vector3 tw = w.Max - w.Min;
        int esp = tw.X <= tw.Z ? 0 : 2, com = esp == 0 ? 2 : 0;
        float p0 = Eixo(p.Min, com), p1 = Eixo(p.Max, com), w0 = Eixo(w.Min, com), w1 = Eixo(w.Max, com);
        float centroEsp = (Eixo(p.Min, esp) + Eixo(p.Max, esp)) / 2;
        if (centroEsp < Eixo(w.Min, esp) - 0.3f || centroEsp > Eixo(w.Max, esp) + 0.3f)
        {
            erro = "a porta não está encostada na parede";
            return null;
        }
        if (p0 < w0 + Sobra || p1 > w1 - Sobra)
        {
            erro = "a porta passa da ponta da parede (deixe pelo menos 5 cm de parede de cada lado)";
            return null;
        }
        // Y para baixo: o alto da parede é o menor Y, o chão é o maior
        if (p.Min.Y < w.Min.Y + Sobra)
        {
            erro = "a porta é mais alta que a parede (deixe pelo menos 5 cm de parede em cima)";
            return null;
        }
        bool janela = p.Max.Y < w.Max.Y - ChaoAte;
        float baixo = janela ? p.Max.Y : w.Max.Y;
        Vector3 min = ComEixo(ComEixo(new Vector3(0, p.Min.Y, 0), com, p0), esp, Eixo(w.Min, esp));
        Vector3 max = ComEixo(ComEixo(new Vector3(0, baixo, 0), com, p1), esp, Eixo(w.Max, esp));
        return new VaoDaPorta(min, max, esp, Eixo(w.Min, esp), Eixo(w.Max, esp), janela);
    }

    private readonly record struct V(Vector3 P, Vector2 Uv);

    /// <summary>Corta: a malha nova da parede (no espaço dela) e o vão. null e o motivo se não dá.</summary>
    public static CorteDaParede? Cortar(SceneDocument doc, SceneObject parede, SceneObject porta, out string erro)
    {
        VaoDaPorta? vao = Vao(doc, parede, porta, out erro);
        if (vao == null) return null;
        Matrix4x4 mundo = doc.WorldMatrix(parede);
        if (!Matrix4x4.Invert(mundo, out Matrix4x4 inv))
        {
            erro = "a parede tem escala zero";
            return null;
        }
        SceneMesh m = parede.Mesh;
        int com = vao.EixoComprimento;
        float u0 = Eixo(vao.Min, com), u1 = Eixo(vao.Max, com), y0 = vao.Min.Y, y1 = vao.Max.Y;
        var saida = new SceneMesh { Name = m.Name, Texture = m.Texture };
        var indice = new Dictionary<(long, long, long), int>();
        int Ponto(Vector3 mundoP)
        {
            Vector3 l = Vector3.Transform(mundoP, inv);
            var k = ((long)MathF.Round(l.X * 100000), (long)MathF.Round(l.Y * 100000), (long)MathF.Round(l.Z * 100000));
            if (indice.TryGetValue(k, out int i)) return i;
            saida.Positions.Add(l);
            indice[k] = saida.Positions.Count - 1;
            return saida.Positions.Count - 1;
        }
        // as 4 regiões fora do vão no plano (comprimento, altura): esquerda, direita, acima e (na janela) abaixo
        var regioes = new List<(int Eixo, float Valor, bool Menor)[]>
        {
            new[] { (com, u0, true) },
            new[] { (com, u1, false) },
            new[] { (com, u0, false), (com, u1, true), (1, y0, true) },
        };
        if (vao.Janela) regioes.Add([(com, u0, false), (com, u1, true), (1, y1, false)]);
        var cor = (R: (byte)180, G: (byte)180, B: (byte)180);
        bool temCor = false;
        foreach (MeshTriangle t in m.Triangles)
        {
            if (!temCor)
            {
                cor = (t.R, t.G, t.B);
                temCor = true;
            }
            Vector3 a = Vector3.Transform(m.Positions[t.I0], mundo), b = Vector3.Transform(m.Positions[t.I1], mundo), c = Vector3.Transform(m.Positions[t.I2], mundo);
            float tu0 = MathF.Min(Eixo(a, com), MathF.Min(Eixo(b, com), Eixo(c, com))), tu1 = MathF.Max(Eixo(a, com), MathF.Max(Eixo(b, com), Eixo(c, com)));
            float ty0 = MathF.Min(a.Y, MathF.Min(b.Y, c.Y)), ty1 = MathF.Max(a.Y, MathF.Max(b.Y, c.Y));
            if (tu1 <= u0 + 1e-5f || tu0 >= u1 - 1e-5f || ty1 <= y0 + 1e-5f || (vao.Janela && ty0 >= y1 - 1e-5f))
            {
                saida.Triangles.Add(t with { I0 = Ponto(a), I1 = Ponto(b), I2 = Ponto(c) });
                continue;
            }
            Vector3 normal = Vector3.Cross(b - a, c - a);
            List<V> tri = [new(a, t.Uv?.A ?? default), new(b, t.Uv?.B ?? default), new(c, t.Uv?.C ?? default)];
            foreach (var regiao in regioes)
            {
                List<V> poli = tri;
                foreach (var (eixo, valor, menor) in regiao) poli = Recortar(poli, eixo, valor, menor);
                for (int i = 1; i + 1 < poli.Count; i++)
                {
                    V p0 = poli[0], p1 = poli[i], p2 = poli[i + 1];
                    Vector3 n = Vector3.Cross(p1.P - p0.P, p2.P - p0.P);
                    if (n.Length() < 1e-7f || Vector3.Dot(n, normal) <= 0) continue; // sem área (ou virado pelo arredondamento)
                    int i0 = Ponto(p0.P), i1 = Ponto(p1.P), i2 = Ponto(p2.P);
                    if (i0 == i1 || i1 == i2 || i0 == i2) continue;
                    saida.Triangles.Add(new MeshTriangle(i0, i1, i2, t.R, t.G, t.B) { Uv = t.Uv == null ? null : new TriangleUv(p0.Uv, p1.Uv, p2.Uv) });
                }
            }
        }
        // os lados do vão (batentes e verga; na janela, o peitoril), virados para dentro do vão
        float f0 = MathF.Min(vao.FaceA, vao.FaceB), f1 = MathF.Max(vao.FaceA, vao.FaceB);
        if (f1 - f0 > 0.005f)
        {
            int esp = vao.EixoEspessura;
            Vector3 P(float u, float y, float e) => ComEixo(ComEixo(new Vector3(0, y, 0), com, u), esp, e);
            void Quad(Vector3 q0, Vector3 q1, Vector3 q2, Vector3 q3, Vector3 dentro)
            {
                int i0 = Ponto(q0), i1 = Ponto(q1), i2 = Ponto(q2), i3 = Ponto(q3);
                bool virar = Vector3.Dot(Vector3.Cross(q1 - q0, q2 - q0), dentro) < 0;
                saida.Triangles.Add(virar ? new MeshTriangle(i0, i2, i1, cor.R, cor.G, cor.B) : new MeshTriangle(i0, i1, i2, cor.R, cor.G, cor.B));
                saida.Triangles.Add(virar ? new MeshTriangle(i0, i3, i2, cor.R, cor.G, cor.B) : new MeshTriangle(i0, i2, i3, cor.R, cor.G, cor.B));
            }
            Vector3 eixoU = ComEixo(Vector3.Zero, com, 1);
            Quad(P(u0, y0, f0), P(u0, y1, f0), P(u0, y1, f1), P(u0, y0, f1), eixoU);   // batente da esquerda, olhando para +u
            Quad(P(u1, y0, f0), P(u1, y1, f0), P(u1, y1, f1), P(u1, y0, f1), -eixoU);  // batente da direita
            Quad(P(u0, y0, f0), P(u1, y0, f0), P(u1, y0, f1), P(u0, y0, f1), Vector3.UnitY); // verga (olha para baixo: +Y no Studio)
            if (vao.Janela) Quad(P(u0, y1, f0), P(u1, y1, f0), P(u1, y1, f1), P(u0, y1, f1), -Vector3.UnitY);
        }
        MeshOps.Compact(saida);
        saida.Touch();
        return new CorteDaParede(saida, vao);
    }

    /// <summary>Um passo do Sutherland–Hodgman: o que fica do polígono no lado (menor ou maior que o valor) do plano.</summary>
    private static List<V> Recortar(List<V> poli, int eixo, float valor, bool menor)
    {
        var r = new List<V>(poli.Count + 2);
        bool Dentro(V v) => menor ? Eixo(v.P, eixo) <= valor : Eixo(v.P, eixo) >= valor;
        for (int i = 0; i < poli.Count; i++)
        {
            V a = poli[i], b = poli[(i + 1) % poli.Count];
            bool da = Dentro(a), db = Dentro(b);
            if (da) r.Add(a);
            if (da != db)
            {
                float ea = Eixo(a.P, eixo), eb = Eixo(b.P, eixo);
                float k = (valor - ea) / (eb - ea);
                Vector3 p = Vector3.Lerp(a.P, b.P, k);
                r.Add(new V(ComEixo(p, eixo, valor), Vector2.Lerp(a.Uv, b.Uv, k)));
            }
        }
        return r;
    }

    /// <summary>A área da malha (no espaço do mundo, com a matriz do objeto).</summary>
    public static float Area(SceneMesh m, Matrix4x4 mundo)
    {
        float s = 0;
        foreach (MeshTriangle t in m.Triangles)
        {
            Vector3 a = Vector3.Transform(m.Positions[t.I0], mundo), b = Vector3.Transform(m.Positions[t.I1], mundo), c = Vector3.Transform(m.Positions[t.I2], mundo);
            s += Vector3.Cross(b - a, c - a).Length() / 2;
        }
        return s;
    }

    /// <summary>
    /// Põe a porta no meio do vão, na linha do meio da parede, e deixa ela atravessável (o vão é a passagem; quem leva
    /// para a outra sala é o portal).
    /// </summary>
    public static void EncaixarPorta(SceneDocument doc, SceneObject porta, VaoDaPorta vao)
    {
        Caixa p = Encaixe.CaixaDoMundo(doc, porta);
        Vector3 alvo = vao.Centro;
        alvo = ComEixo(alvo, 1, vao.Max.Y - (p.Max.Y - p.Min.Y) / 2);
        Vector3 d = alvo - p.Centro;
        d = ComEixo(d, vao.EixoComprimento, 0); // no comprimento, fica onde foi solta (o vão é do tamanho dela)
        porta.Position += d;
        porta.Collision = World.CollisionMode.Atravessavel;
    }
}
