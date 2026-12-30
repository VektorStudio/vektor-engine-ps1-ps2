namespace Ps1Engine.Core.World;

/// <summary>Pose de uma peça no PS1: quatérnio da rotação (Q14: 16384 = 1,0; w, x, y, z) e posição (unidades).</summary>
public readonly record struct CharPose(short W, short X, short Y, short Z, short Tx, short Ty, short Tz);

/// <summary>Uma pose já interpolada ou misturada (as contas de inteiros do PS1, antes de virar matriz): o quatérnio em
/// Q14 sem normalizar e a posição em unidades.</summary>
public readonly record struct PoseQ(int W, int X, int Y, int Z, int Tx, int Ty, int Tz);

/// <summary>
/// Poses compactas dos personagens (DT-77). Antes cada peça ia como uma MATRIX de 32 bytes por quadro a 30 quadros/s
/// (o jogo de exemplo tinha 363 KB só de poses). Agora cada pose é o quatérnio da rotação e a posição (16 bytes), e o PS1
/// monta a matriz com contas de inteiros (character.c) — as mesmas desta classe, para o Studio conferir o resultado
/// (<see cref="ToGte"/>). Cada clipe guarda 15 poses por segundo (passo 2: o PS1 interpola o quadro do meio) quando a
/// interpolação fica perto do quadro original (até <see cref="MaxMidError"/>); num movimento brusco (um tranco, um
/// recuo de tiro) o clipe fica com as 30 (passo 1).
/// A escala das peças já está nos vértices: a pose é só rotação e posição.
/// </summary>
public static class CharPoseCodec
{
    public const int SourceFps = 30;

    /// <summary>Diferença máxima (1/4096, ~1,3 grau) entre o quadro interpolado e o original para guardar só metade.</summary>
    public const int MaxMidError = 96;
    private const int One = 16384; // Q14

    /// <summary>Quantas poses um clipe de <paramref name="frames"/> quadros (30/s) guarda com o passo dado (2 = 15/s).</summary>
    public static int KeyCount(int frames, int step = 2) => (frames + step - 1) / step;

    /// <summary>O quadro (30/s) que a pose k guarda.</summary>
    public static int KeyFrame(int k, int frames, int step = 2) => Math.Min(step * k, frames - 1);

    /// <summary>Um quadro de 30/s na contagem de poses (passos, quadro do golpe).</summary>
    public static int ToKey(int frame, int step = 2) => frame / step;

    /// <summary>Poses por segundo com o passo dado.</summary>
    public static int Fps(int step) => SourceFps / step;

    /// <summary>Quatérnio e posição de uma matriz da GTE (rotação pura, convenção da GTE: v' = M·v).</summary>
    public static CharPose FromGte(GteMatrix g)
    {
        double m00 = g.M[0] / 4096.0, m01 = g.M[1] / 4096.0, m02 = g.M[2] / 4096.0;
        double m10 = g.M[3] / 4096.0, m11 = g.M[4] / 4096.0, m12 = g.M[5] / 4096.0;
        double m20 = g.M[6] / 4096.0, m21 = g.M[7] / 4096.0, m22 = g.M[8] / 4096.0;
        double w, x, y, z, tr = m00 + m11 + m22;
        if (tr > 0)
        {
            double s = Math.Sqrt(tr + 1) * 2;
            (w, x, y, z) = (0.25 * s, (m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s);
        }
        else if (m00 > m11 && m00 > m22)
        {
            double s = Math.Sqrt(1 + m00 - m11 - m22) * 2;
            (w, x, y, z) = ((m21 - m12) / s, 0.25 * s, (m01 + m10) / s, (m02 + m20) / s);
        }
        else if (m11 > m22)
        {
            double s = Math.Sqrt(1 + m11 - m00 - m22) * 2;
            (w, x, y, z) = ((m02 - m20) / s, (m01 + m10) / s, 0.25 * s, (m12 + m21) / s);
        }
        else
        {
            double s = Math.Sqrt(1 + m22 - m00 - m11) * 2;
            (w, x, y, z) = ((m10 - m01) / s, (m02 + m20) / s, (m12 + m21) / s, 0.25 * s);
        }
        double n = Math.Sqrt(w * w + x * x + y * y + z * z);
        if (n < 1e-9) (w, x, y, z, n) = (1, 0, 0, 0, 1);
        static short Q(double v) => (short)Math.Clamp(Math.Round(v * One), -One, One);
        for (int i = 0; i < 3; i++)
        {
            if (g.T[i] is < short.MinValue or > short.MaxValue) throw new ArgumentOutOfRangeException(nameof(g), $"posição da peça além de 32 m ({g.T[i]} unidades)");
        }
        return new CharPose(Q(w / n), Q(x / n), Q(y / n), Q(z / n), (short)g.T[0], (short)g.T[1], (short)g.T[2]);
    }

    /// <summary>
    /// A matriz que o PS1 monta (character.c, mesmas contas de inteiros): pose a, ou entre a e b na fração f (Q12),
    /// pelo caminho curto do quatérnio; M = R(q)/|q|² (o quatérnio interpolado não precisa ter tamanho 1).
    /// </summary>
    public static GteMatrix ToGte(CharPose a, CharPose? b = null, int f = 0) => ToGte(Lerp(a, b, f));

    /// <summary>A pose a, ou entre a e b na fração f (Q12), sem montar a matriz (o quatérnio fica sem normalizar).</summary>
    public static PoseQ Lerp(CharPose a, CharPose? b = null, int f = 0)
    {
        int w = a.W, x = a.X, y = a.Y, z = a.Z, tx = a.Tx, ty = a.Ty, tz = a.Tz;
        if (b is { } bb && f > 0)
        {
            int bw = bb.W, bx = bb.X, by = bb.Y, bz = bb.Z;
            if (w * bw + x * bx + y * by + z * bz < 0) (bw, bx, by, bz) = (-bw, -bx, -by, -bz);
            w += ((bw - w) * f) >> 12;
            x += ((bx - x) * f) >> 12;
            y += ((by - y) * f) >> 12;
            z += ((bz - z) * f) >> 12;
            tx += ((bb.Tx - tx) * f) >> 12;
            ty += ((bb.Ty - ty) * f) >> 12;
            tz += ((bb.Tz - tz) * f) >> 12;
        }
        return new PoseQ(w, x, y, z, tx, ty, tz);
    }

    /// <summary>
    /// A mistura de várias poses (item 52d, character.c: <c>Character_BlendPose</c>, as mesmas contas): os pesos em Q12
    /// somam 4096; a 1ª pose é a base e cada outra entra como <c>base += ((pose − base) · peso) >> 12</c>, com o quatérnio
    /// virado para o lado da base (o caminho curto). Com 2 poses é a mesma conta da interpolação entre dois quadros
    /// (<see cref="Lerp"/>), bit a bit.
    /// </summary>
    public static PoseQ Blend(ReadOnlySpan<PoseQ> poses, ReadOnlySpan<int> weights)
    {
        if (poses.Length == 0 || poses.Length != weights.Length) throw new ArgumentException("uma pose para cada peso");
        PoseQ b = poses[0];
        int w = b.W, x = b.X, y = b.Y, z = b.Z, tx = b.Tx, ty = b.Ty, tz = b.Tz;
        for (int i = 1; i < poses.Length; i++)
        {
            int f = weights[i];
            if (f <= 0) continue;
            PoseQ p = poses[i];
            int pw = p.W, px = p.X, py = p.Y, pz = p.Z;
            if (b.W * pw + b.X * px + b.Y * py + b.Z * pz < 0) (pw, px, py, pz) = (-pw, -px, -py, -pz);
            w += ((pw - b.W) * f) >> 12;
            x += ((px - b.X) * f) >> 12;
            y += ((py - b.Y) * f) >> 12;
            z += ((pz - b.Z) * f) >> 12;
            tx += ((p.Tx - b.Tx) * f) >> 12;
            ty += ((p.Ty - b.Ty) * f) >> 12;
            tz += ((p.Tz - b.Tz) * f) >> 12;
        }
        return new PoseQ(w, x, y, z, tx, ty, tz);
    }

    /// <summary>A matriz da GTE de uma pose (inteiros, como o character.c): M = R(q)/|q|².</summary>
    public static GteMatrix ToGte(PoseQ p)
    {
        int w = p.W, x = p.X, y = p.Y, z = p.Z, tx = p.Tx, ty = p.Ty, tz = p.Tz;
        int n2 = (w * w + x * x + y * y + z * z) >> 14;
        if (n2 <= 0) n2 = 1;
        int s = (2 << 28) / n2; // Q14 de 2/|q|²
        int xx = (x * x) >> 14, yy = (y * y) >> 14, zz = (z * z) >> 14;
        int xy = (x * y) >> 14, xz = (x * z) >> 14, yz = (y * z) >> 14;
        int wx = (w * x) >> 14, wy = (w * y) >> 14, wz = (w * z) >> 14;
        short[] m =
        [
            (short)(4096 - ((s * (yy + zz)) >> 16)), (short)((s * (xy - wz)) >> 16), (short)((s * (xz + wy)) >> 16),
            (short)((s * (xy + wz)) >> 16), (short)(4096 - ((s * (xx + zz)) >> 16)), (short)((s * (yz - wx)) >> 16),
            (short)((s * (xz - wy)) >> 16), (short)((s * (yz + wx)) >> 16), (short)(4096 - ((s * (xx + yy)) >> 16)),
        ];
        return new GteMatrix(m, [tx, ty, tz]);
    }

    /// <summary>Maior diferença entre duas matrizes (rotação em 1/4096; posição em unidades).</summary>
    public static (int Rotation, int Position) Difference(GteMatrix a, GteMatrix b) =>
        (Enumerable.Range(0, 9).Max(i => Math.Abs(a.M[i] - b.M[i])), Enumerable.Range(0, 3).Max(i => Math.Abs(a.T[i] - b.T[i])));
}
