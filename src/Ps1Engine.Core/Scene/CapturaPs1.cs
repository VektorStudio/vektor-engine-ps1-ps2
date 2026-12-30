using System.Numerics;
using Ps1Engine.Core.Ps2.Modelagem;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// A captura de movimento para o personagem de 11 peças do PS1 (item 14 do pedido 2, 04/11/2026): um clipe de um
/// esqueleto capturado (o .bvh da webcam, de <c>tools/captura_webcam</c>, ou outro .bvh/.glb com os nomes de sempre) vira
/// um clipe do Studio. Cada peça acha o osso dela pelo <see cref="EsqueletoNomeado"/>; a direção do osso em cada quadro
/// gira a peça a partir da pose de descanso (a do quadril pelas duas coxas e pelo tronco), encadeada do quadril para as
/// pontas; o quadril anda o quanto o osso da raiz andou desde o primeiro quadro, na escala da altura. Os eixos: o .bvh
/// tem Y para cima, a frente em +Z e a esquerda do personagem em +X; o Studio tem Y para baixo e a esquerda em -X.
/// </summary>
public static class CapturaPs1
{
    /// <summary>De onde para onde aponta cada peça (a peça, a peça-ponta da direção); a cabeça segue o tronco.</summary>
    private static readonly (string Peca, string Ponta)[] Direcoes =
    [
        ("Tronco", "Cabeça"),
        ("BraçoE", "AntebraçoE"), ("AntebraçoE", "mãoE"),
        ("BraçoD", "AntebraçoD"), ("AntebraçoD", "mãoD"),
        ("CoxaE", "CanelaE"), ("CanelaE", "péE"),
        ("CoxaD", "CanelaD"), ("CanelaD", "péD"),
    ];

    private static Vector3 ParaStudio(Vector3 v) => new(-v.X, -v.Y, v.Z);

    /// <summary>A rotação mínima que leva a direção a para b.</summary>
    public static Quaternion DeA(Vector3 a, Vector3 b)
    {
        a = Vector3.Normalize(a);
        b = Vector3.Normalize(b);
        float d = Vector3.Dot(a, b);
        if (d > 0.99999f) return Quaternion.Identity;
        if (d < -0.99999f)
        {
            Vector3 eixo = Vector3.Cross(a, Vector3.UnitX);
            if (eixo.LengthSquared() < 1e-6f) eixo = Vector3.Cross(a, Vector3.UnitY);
            return Quaternion.CreateFromAxisAngle(Vector3.Normalize(eixo), MathF.PI);
        }
        Vector3 c = Vector3.Cross(a, b);
        return Quaternion.Normalize(new Quaternion(c, 1 + d));
    }

    /// <summary>A rotação que leva a base (x, y) de descanso para a base (x, y) de agora (os dois pares ortonormalizados).</summary>
    private static Quaternion Base(Vector3 x0, Vector3 y0, Vector3 x1, Vector3 y1)
    {
        static Matrix4x4 M(Vector3 x, Vector3 y)
        {
            y = Vector3.Normalize(y);
            Vector3 z = Vector3.Normalize(Vector3.Cross(x, y));
            x = Vector3.Cross(y, z);
            return new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1);
        }
        Matrix4x4.Invert(M(x0, y0), out Matrix4x4 inv);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(inv * M(x1, y1)));
    }

    /// <summary>Os ângulos (graus) da ordem do Studio (<see cref="SceneObject.LocalMatrix"/>: X, depois Y, depois Z) de uma rotação.</summary>
    public static Vector3 Graus(Quaternion q)
    {
        Matrix4x4 m = Matrix4x4.CreateFromQuaternion(q);
        float y = MathF.Asin(Math.Clamp(-m.M13, -1f, 1f));
        float x = MathF.Atan2(m.M23, m.M33), z = MathF.Atan2(m.M12, m.M11);
        const float G = 180f / MathF.PI;
        return new Vector3(x * G, y * G, z * G);
    }

    /// <summary>
    /// O clipe <paramref name="clipe"/> de <paramref name="fonte"/> para o personagem (<paramref name="objs"/>, a raiz e as
    /// 11 peças com os nomes do Studio). null, com o motivo em <paramref name="problemas"/>, se faltam ossos.
    /// </summary>
    public static AnimationClip? Clipe(EsqueletoAnim fonte, int clipe, IReadOnlyList<SceneObject> objs, SceneObject raiz, string nome, List<string> problemas)
    {
        if (clipe < 0 || clipe >= fonte.Clipes.Count)
        {
            problemas.Add("a captura não tem animação.");
            return null;
        }
        // o osso da fonte de cada peça (o dela, não o juntado) e as pontas (a mão e o pé) para a direção do antebraço e da canela
        var osso = new Dictionary<string, int>();
        for (int i = 0; i < fonte.N; i++)
        {
            if (EsqueletoNomeado.PecaDe(fonte.Nomes[i], out bool juntado) is not { } p) continue;
            string chave = juntado && p.StartsWith("Antebraço", StringComparison.Ordinal) ? "mão" + p[^1]
                : juntado && p.StartsWith("Canela", StringComparison.Ordinal) ? "pé" + p[^1] : juntado ? "" : p;
            if (chave.Length > 0) osso.TryAdd(chave, i);
        }
        string[] precisa = ["Quadril", "Tronco", "BraçoE", "AntebraçoE", "BraçoD", "AntebraçoD", "CoxaE", "CanelaE", "CoxaD", "CanelaD", "mãoE", "mãoD", "péE", "péD"];
        List<string> faltam = [.. precisa.Where(p => !osso.ContainsKey(p))];
        if (faltam.Count > 0)
        {
            problemas.Add("a captura não tem os ossos de: " + string.Join(", ", faltam) + ".");
            return null;
        }
        var pecas = EsqueletoNomeado.Pecas.Select(p => objs.FirstOrDefault(o => o.Name == p.Peca)).ToList();
        if (pecas.Any(p => p == null))
        {
            problemas.Add("o personagem não tem as 11 peças com os nomes do Studio (Quadril, Tronco, Cabeça, BraçoE...).");
            return null;
        }
        // o descanso do personagem: a posição e a rotação de cada peça no modelo
        var repouso = CharacterRig.ModelSpace(objs, raiz, null, 0).ToDictionary(x => x.Part.Name, x => x.Model);
        Vector3 P(string peca) => repouso[peca].Translation;
        Quaternion RotRep(string peca) => Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(repouso[peca]));
        // a direção de descanso de cada peça: até a peça-ponta; o antebraço e a canela retos, como o braço e a coxa
        var dirRep = new Dictionary<string, Vector3>
        {
            ["Tronco"] = P("Cabeça") - P("Tronco"),
            ["BraçoE"] = P("AntebraçoE") - P("BraçoE"), ["BraçoD"] = P("AntebraçoD") - P("BraçoD"),
            ["CoxaE"] = P("CanelaE") - P("CoxaE"), ["CoxaD"] = P("CanelaD") - P("CoxaD"),
        };
        dirRep["AntebraçoE"] = dirRep["BraçoE"];
        dirRep["AntebraçoD"] = dirRep["BraçoD"];
        dirRep["CanelaE"] = dirRep["CoxaE"];
        dirRep["CanelaD"] = dirRep["CoxaD"];
        float alturaRep = MathF.Abs(P("Cabeça").Y - (P("CanelaE").Y + dirRep["CanelaE"].Y));
        ClipeAnim c = fonte.Clipes[clipe];
        int n = Math.Min(c.R.Length, AnimationClip.MaxFrames);
        var trilhas = EsqueletoNomeado.Pecas.ToDictionary(p => p.Peca, _ => new List<Keyframe>());
        Vector3? quadril0 = null;
        float escala = 1;
        for (int f = 0; f < n; f++)
        {
            Matrix4x4[] g = fonte.Globais(c.R[f], c.T[f]);
            Vector3 W(string chave) => ParaStudio(g[osso[chave]].Translation);
            if (quadril0 == null)
            {
                quadril0 = W("Quadril");
                float alturaCap = MathF.Abs(W("Tronco").Y - W("péE").Y) * 1.25f;
                escala = alturaCap > 1e-4f ? alturaRep / alturaCap : 1;
            }
            // o quadril: a linha das coxas e o tronco, de descanso para agora
            var delta = new Dictionary<string, Quaternion>
            {
                ["Quadril"] = Base(P("CoxaE") - P("CoxaD"), P("Tronco") - P("Quadril"), W("CoxaE") - W("CoxaD"), W("Tronco") - W("Quadril")),
            };
            foreach (var (peca, ponta) in Direcoes)
            {
                string pai = EsqueletoNomeado.Pecas.First(x => x.Peca == peca).Pai!;
                Quaternion qp = delta[pai];
                // o tronco aponta para a cabeça (sem o osso da cabeça na captura, segue a linha do quadril ao tronco)
                Vector3 agora = ponta != "Cabeça" ? W(ponta) - W(peca) : osso.ContainsKey("Cabeça") ? W("Cabeça") - W("Tronco") : W("Tronco") - W("Quadril");
                Quaternion giro = DeA(Vector3.Transform(dirRep[peca], qp), agora);
                delta[peca] = Quaternion.Normalize(Quaternion.Concatenate(qp, giro));
            }
            delta["Cabeça"] = delta["Tronco"];
            // a rotação local de cada peça: a de descanso girada pelo delta, menos a do pai
            foreach (PecaNomeada pn in EsqueletoNomeado.Pecas)
            {
                SceneObject obj = pecas.First(o => o!.Name == pn.Peca)!;
                Quaternion mundo = Quaternion.Concatenate(RotRep(pn.Peca), delta[pn.Peca]);
                // o pai do quadril é a raiz do personagem, que não gira no espaço do modelo
                Quaternion paiMundo = pn.Pai is { } pai ? Quaternion.Concatenate(RotRep(pai), delta[pai]) : Quaternion.Identity;
                Quaternion local = Quaternion.Normalize(Quaternion.Concatenate(mundo, Quaternion.Inverse(paiMundo)));
                Vector3 pos = obj.Position;
                if (pn.Pai == null) pos += (W("Quadril") - quadril0.Value) * escala;
                trilhas[pn.Peca].Add(new Keyframe(f, pos, Graus(local)));
            }
        }
        return new AnimationClip(nome, Math.Max(1, n), true, trilhas.ToDictionary(t => t.Key, t => (IReadOnlyList<Keyframe>)t.Value));
    }
}
