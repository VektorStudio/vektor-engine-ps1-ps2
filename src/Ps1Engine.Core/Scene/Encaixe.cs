using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>Uma caixa alinhada aos eixos (AABB) no mundo, em metros.</summary>
public readonly record struct Caixa(Vector3 Min, Vector3 Max)
{
    public Vector3 Centro => (Min + Max) / 2;

    public Caixa Mover(Vector3 d) => new(Min + d, Max + d);

    public static Caixa Uniao(IEnumerable<Caixa> caixas)
    {
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        bool alguma = false;
        foreach (Caixa c in caixas)
        {
            mn = Vector3.Min(mn, c.Min);
            mx = Vector3.Max(mx, c.Max);
            alguma = true;
        }
        return alguma ? new Caixa(mn, mx) : new Caixa(Vector3.Zero, Vector3.Zero);
    }
}

/// <summary>Uma guia tracejada do editor: o segmento no mundo, o tipo e se o alinhamento está exato (verde).</summary>
public sealed record GuiaEncaixe(Vector3 A, Vector3 B, string Tipo, bool Exata);

/// <summary>O movimento depois do encaixe: o deslocamento final, as guias para desenhar e o que encaixou.</summary>
public sealed record ResultadoEncaixe(Vector3 Delta, IReadOnlyList<GuiaEncaixe> Guias, bool Juntou, bool Alinhou);

/// <summary>
/// O encaixe e as guias do editor 3D (item 44), como os editores de nível: ao mover um objeto (G), a caixa dele
/// (AABB) a até <see cref="Distancia"/> de outra parede ou bloco junta as faces sem fresta (a face da esquerda de um na
/// da direita do outro, a de baixo na de cima...) e solta assim que o mouse passa da distância; sem face perto, o centro e
/// as bordas se alinham com os de outro objeto (X e Z), com o centro da sala e com o lugar simétrico de outro objeto
/// em relação ao centro da sala. As guias de alinhamento aparecem tracejadas a partir de <see cref="DistanciaGuia"/> e
/// ficam verdes quando o alinhamento está exato. No PS1 (44c) só entram as caixas de objetos girados em múltiplos de 90°
/// (o encaixe numa diagonal esticaria a textura no hardware sem correção de perspectiva).
/// </summary>
public static class Encaixe
{
    /// <summary>A distância em que as faces se juntam e os alinhamentos encaixam (metros).</summary>
    public const float Distancia = 0.15f;

    /// <summary>A distância em que a guia aparece (amarela) antes de encaixar.</summary>
    public const float DistanciaGuia = 0.5f;

    /// <summary>A sobra para dizer que já está exato (metros).</summary>
    public const float Exato = 0.001f;

    /// <summary>O objeto está girado só em múltiplos de 90° (com 0,5° de folga)?</summary>
    public static bool Alinhado90(Vector3 rotacaoGraus)
    {
        static bool M90(float g)
        {
            float r = MathF.Abs(g % 90f);
            return r < 0.5f || r > 89.5f;
        }
        return M90(rotacaoGraus.X) && M90(rotacaoGraus.Y) && M90(rotacaoGraus.Z);
    }

    /// <summary>A caixa do objeto no mundo (os 8 cantos da caixa da malha pela matriz do mundo).</summary>
    public static Caixa CaixaDoMundo(SceneDocument doc, SceneObject o)
    {
        if (o.Mesh.Positions.Count == 0)
        {
            Vector3 p = doc.WorldPosition(o);
            return new Caixa(p, p);
        }
        var (mn, mx) = o.Mesh.Bounds();
        Matrix4x4 w = doc.WorldMatrix(o);
        Vector3 a = new(float.MaxValue), b = new(float.MinValue);
        for (int k = 0; k < 8; k++)
        {
            var c = new Vector3((k & 1) != 0 ? mx.X : mn.X, (k & 2) != 0 ? mx.Y : mn.Y, (k & 4) != 0 ? mx.Z : mn.Z);
            Vector3 t = Vector3.Transform(c, w);
            a = Vector3.Min(a, t);
            b = Vector3.Max(b, t);
        }
        return new Caixa(a, b);
    }

    private static float Eixo(Vector3 v, int k) => k == 0 ? v.X : k == 1 ? v.Y : v.Z;

    private static Vector3 ComEixo(Vector3 v, int k, float valor) => k == 0 ? v with { X = valor } : k == 1 ? v with { Y = valor } : v with { Z = valor };

    /// <summary>As duas caixas se cruzam nos eixos que não são k (com uma sobra)?</summary>
    private static bool Cruzam(Caixa a, Caixa b, int k, float sobra)
    {
        for (int e = 0; e < 3; e++)
        {
            if (e == k) continue;
            if (Eixo(a.Max, e) < Eixo(b.Min, e) - sobra || Eixo(a.Min, e) > Eixo(b.Max, e) + sobra) return false;
        }
        return true;
    }

    /// <summary>
    /// O deslocamento <paramref name="delta"/> da caixa <paramref name="movendo"/> (a do começo do movimento) com o encaixe
    /// nas <paramref name="outras"/>; <paramref name="sala"/> é a caixa da sala (para o centro e a simetria). Sem
    /// <paramref name="usarY"/> (o arrasto pelo chão), a altura não muda.
    /// </summary>
    public static ResultadoEncaixe Calcular(Caixa movendo, Vector3 delta, IReadOnlyList<Caixa> outras, Caixa? sala, bool usarY = true)
    {
        var guias = new List<GuiaEncaixe>();
        bool juntou = false, alinhou = false;
        Vector3 final = delta;
        for (int k = 0; k < 3; k++)
        {
            if (k == 1 && !usarY) continue;
            Caixa m = movendo.Mover(final);
            // 1) as faces: a menor distância entre uma face do que anda e a face oposta de outra caixa que ele cruza
            float melhor = float.MaxValue;
            foreach (Caixa o in outras)
            {
                if (!Cruzam(m, o, k, 0.0f)) continue;
                foreach (float d in new[] { Eixo(o.Max, k) - Eixo(m.Min, k), Eixo(o.Min, k) - Eixo(m.Max, k) })
                    if (MathF.Abs(d) <= Distancia && MathF.Abs(d) < MathF.Abs(melhor)) melhor = d;
            }
            if (melhor != float.MaxValue)
            {
                final = ComEixo(final, k, Eixo(final, k) + melhor);
                juntou = true;
                continue;
            }
            // 2) os alinhamentos (só no chão: X e Z; o Y é a altura)
            if (k == 1) continue;
            // Lado: 0 = o centro, -1 = a borda de baixo (Min), +1 = a de cima (Max); Sim = o lugar simétrico em relação à sala
            var candidatos = new List<(float Ajuste, string Tipo, Vector3 Outro, int Lado)>();
            foreach (Caixa o in outras)
            {
                candidatos.Add((Eixo(o.Centro, k) - Eixo(m.Centro, k), "centro", o.Centro, 0));
                candidatos.Add((Eixo(o.Min, k) - Eixo(m.Min, k), "borda", ComEixo(o.Centro, k, Eixo(o.Min, k)), -1));
                candidatos.Add((Eixo(o.Max, k) - Eixo(m.Max, k), "borda", ComEixo(o.Centro, k, Eixo(o.Max, k)), 1));
                if (sala is { } s) candidatos.Add((2 * Eixo(s.Centro, k) - Eixo(o.Centro, k) - Eixo(m.Centro, k), "simetria", o.Centro, 0));
            }
            if (sala is { } sl) candidatos.Add((Eixo(sl.Centro, k) - Eixo(m.Centro, k), "centro da sala", sl.Centro, 0));
            var perto = candidatos.Where(c => MathF.Abs(c.Ajuste) <= DistanciaGuia).OrderBy(c => MathF.Abs(c.Ajuste)).ToList();
            if (perto.Count == 0) continue;
            var c0 = perto[0];
            bool encaixa = MathF.Abs(c0.Ajuste) <= Distancia;
            if (encaixa)
            {
                final = ComEixo(final, k, Eixo(final, k) + c0.Ajuste);
                alinhou = true;
            }
            // a guia sai do ponto do que anda (o centro ou a borda, já no lugar final) e vai até o ponto do outro
            Caixa mf = movendo.Mover(final);
            Vector3 de = c0.Lado == 0 ? mf.Centro : ComEixo(mf.Centro, k, Eixo(c0.Lado < 0 ? mf.Min : mf.Max, k));
            guias.Add(new GuiaEncaixe(de, c0.Outro, c0.Tipo, encaixa || MathF.Abs(c0.Ajuste) <= Exato));
        }
        return new ResultadoEncaixe(final, guias, juntou, alinhou);
    }
}
