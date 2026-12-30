using System.Buffers.Binary;
using System.Numerics;
using Ps1Engine.Core.Assets.Model;

namespace Ps1Engine.Core.Luz;

/// <summary>A suavização da luz do cenário no rooms.json (item 60d): desligada por padrão; o ângulo de corte em graus.</summary>
public sealed class SuavizacaoOpcao
{
    public bool Ligada { get; set; }

    /// <summary>Faces que se encontram com um ângulo até este (em graus) dividem a normal no canto; acima, a quina fica viva.</summary>
    public float Angulo { get; set; } = Suavizacao.AnguloPadrao;
}

/// <summary>
/// Item 60d: a luz pronta do cenário suavizada (o "auto-smooth"). O TMD tem uma normal por face, e a luz pronta já guarda
/// uma cor em cada canto do triângulo (a GPU faz o degradê); com a normal suave em cada canto, a luz passa de uma face
/// para a vizinha sem degrau. A normal suave de um canto é a média (pesada pela área) das faces que tocam aquele ponto e
/// estão a até <see cref="SuavizacaoOpcao.Angulo"/> graus da face dele: uma parede encontrando o chão (90°) continua com a
/// quina viva; as faces de um objeto redondo viram uma superfície lisa.
/// <para>
/// O bloco vai no fim do TMD, depois do da oclusão (se houver): "SMN1", u32 primitivas e, para cada primitiva na ordem do
/// TMD, os 3 cantos (I0, I1, I2) com 3 bytes com sinal cada (X, Y, Z da normal × 127), até múltiplo de 4. O
/// room_render.c lê na entrada da sala (a luz pronta é calculada uma vez): no quadro, nada muda.
/// </para>
/// </summary>
public static class Suavizacao
{
    public const uint Magica = 0x314E4D53; // "SMN1"
    public const float AnguloPadrao = 55f;

    /// <summary>O corte das entidades com reflexo de metal (item 60e): mais largo, o reflexo corre liso pela lataria.</summary>
    public const float AnguloReflexo = 80f;

    /// <summary>As normais suaves de cada canto (3 por triângulo, na ordem I0, I1, I2), normalizadas.</summary>
    public static Vector3[] Normais(MeshData md, float anguloGraus)
    {
        int nt = md.Triangles.Count;
        var fn = new Vector3[nt];
        var area = new float[nt];
        for (int t = 0; t < nt; t++)
        {
            TriangleFace f = md.Triangles[t];
            Vector3 c = Vector3.Cross(md.Positions[f.I1] - md.Positions[f.I0], md.Positions[f.I2] - md.Positions[f.I0]);
            area[t] = c.Length() / 2;
            // a mesma normal que o TmdWriter grava (a da face, ou a do produto vetorial)
            Vector3 n = f.Normal.LengthSquared() >= 1e-12f ? f.Normal : c;
            fn[t] = n.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(n);
        }
        // os cantos no mesmo lugar (as peças da sala chegam com vértices repetidos): a chave é a posição em milímetros
        var porPonto = new Dictionary<(int, int, int), List<int>>();
        (int, int, int) Chave(Vector3 p) => ((int)MathF.Round(p.X * 1000), (int)MathF.Round(p.Y * 1000), (int)MathF.Round(p.Z * 1000));
        for (int t = 0; t < nt; t++)
        {
            TriangleFace f = md.Triangles[t];
            foreach (int i in new[] { f.I0, f.I1, f.I2 })
            {
                var k = Chave(md.Positions[i]);
                if (!porPonto.TryGetValue(k, out List<int>? l)) porPonto[k] = l = [];
                if (l.Count == 0 || l[^1] != t) l.Add(t);
            }
        }
        float cosCorte = MathF.Cos(Math.Clamp(anguloGraus, 0f, 180f) * MathF.PI / 180f);
        var r = new Vector3[nt * 3];
        for (int t = 0; t < nt; t++)
        {
            TriangleFace f = md.Triangles[t];
            int[] cantos = [f.I0, f.I1, f.I2];
            for (int j = 0; j < 3; j++)
            {
                Vector3 s = Vector3.Zero;
                foreach (int o in porPonto[Chave(md.Positions[cantos[j]])])
                {
                    if (Vector3.Dot(fn[o], fn[t]) + 1e-5f < cosCorte) continue;
                    s += fn[o] * Math.Max(area[o], 1e-9f);
                }
                r[t * 3 + j] = s.LengthSquared() < 1e-12f ? fn[t] : Vector3.Normalize(s);
            }
        }
        return r;
    }

    /// <summary>O bloco "SMN1" do TMD (ver a classe).</summary>
    public static byte[] Bloco(MeshData md, float anguloGraus)
    {
        Vector3[] n = Normais(md, anguloGraus);
        byte[] b = new byte[(8 + n.Length * 3 + 3) & ~3];
        BinaryPrimitives.WriteUInt32LittleEndian(b, Magica);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), (uint)md.Triangles.Count);
        for (int i = 0; i < n.Length; i++)
        {
            b[8 + i * 3] = (byte)(sbyte)Math.Clamp((int)MathF.Round(n[i].X * 127), -127, 127);
            b[9 + i * 3] = (byte)(sbyte)Math.Clamp((int)MathF.Round(n[i].Y * 127), -127, 127);
            b[10 + i * 3] = (byte)(sbyte)Math.Clamp((int)MathF.Round(n[i].Z * 127), -127, 127);
        }
        return b;
    }

    /// <summary>Quantos cantos do bloco ficaram com a normal diferente da face (o que a suavização mudou).</summary>
    public static int Suavizados(MeshData md, float anguloGraus)
    {
        Vector3[] n = Normais(md, anguloGraus);
        int c = 0;
        for (int t = 0; t < md.Triangles.Count; t++)
        {
            TriangleFace f = md.Triangles[t];
            Vector3 c0 = Vector3.Cross(md.Positions[f.I1] - md.Positions[f.I0], md.Positions[f.I2] - md.Positions[f.I0]);
            Vector3 fnn = f.Normal.LengthSquared() >= 1e-12f ? f.Normal : c0;
            fnn = fnn.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(fnn);
            for (int j = 0; j < 3; j++) c += Vector3.Dot(n[t * 3 + j], fnn) < 0.999f ? 1 : 0;
        }
        return c;
    }
}
