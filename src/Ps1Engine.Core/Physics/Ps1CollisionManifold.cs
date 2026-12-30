namespace Ps1Engine.Core.Physics;

/// <summary>
/// Estrutura de contato e manifold de colisão em ponto fixo Q12 (4096 = 1.0).
/// </summary>
public sealed class Ps1ManifoldContact
{
    public bool HasCollision { get; set; }
    public int PenetrationQ12 { get; set; }
    public int NormalX { get; set; }
    public int NormalY { get; set; }
    public int NormalZ { get; set; }
    public int ContactAx { get; set; }
    public int ContactAy { get; set; }
    public int ContactAz { get; set; }
    public int ContactBx { get; set; }
    public int ContactBy { get; set; }
    public int ContactBz { get; set; }
    public int MinAxis { get; set; } // 0=X, 1=Y, 2=Z
}

/// <summary>
/// Algoritmos de detecção analítica e contínua de colisão para PlayStation 1.
/// Conforme documentação de física: Esfera/Esfera duplo ponto, AABB/AABB min-axis,
/// Caixa/Esfera clamp, e Swept Sphere CCD anti-tunneling via caixa de Minkowski.
/// </summary>
public static class Ps1CollisionManifold
{
    public const int Q12One = 4096;
    public const int Q12Shift = 12;

    public static Ps1ManifoldContact CollideSphereSphere(
        int p1X, int p1Y, int p1Z, int r1Q12,
        int p2X, int p2Y, int p2Z, int r2Q12)
    {
        Ps1ManifoldContact contact = new();
        long dx = p2X - p1X;
        long dy = p2Y - p1Y;
        long dz = p2Z - p1Z;

        // a raiz sai da soma inteira dos quadrados (antes ela perdia 12 bits: a penetração errava até 5 unidades perto)
        long distSq = (dx * dx) + (dy * dy) + (dz * dz);
        long rSum = r1Q12 + r2Q12;
        long rSumSq = rSum * rSum;

        if (distSq > rSumSq)
        {
            contact.HasCollision = false;
            return contact;
        }

        int dist = (int)Sqrt64(distSq);
        if (dist <= 0) dist = 1;

        contact.HasCollision = true;
        contact.PenetrationQ12 = (int)rSum - dist;
        (contact.NormalX, contact.NormalY, contact.NormalZ) = Normal(dx, dy, dz, distSq);

        // Pontos tangenciais de contato
        contact.ContactAx = p1X + (int)(((long)contact.NormalX * r1Q12) >> Q12Shift);
        contact.ContactAy = p1Y + (int)(((long)contact.NormalY * r1Q12) >> Q12Shift);
        contact.ContactAz = p1Z + (int)(((long)contact.NormalZ * r1Q12) >> Q12Shift);

        contact.ContactBx = p2X - (int)(((long)contact.NormalX * r2Q12) >> Q12Shift);
        contact.ContactBy = p2Y - (int)(((long)contact.NormalY * r2Q12) >> Q12Shift);
        contact.ContactBz = p2Z - (int)(((long)contact.NormalZ * r2Q12) >> Q12Shift);

        return contact;
    }

    public static Ps1ManifoldContact CollideAabbAabb(
        int aMinX, int aMinY, int aMinZ, int aMaxX, int aMaxY, int aMaxZ,
        int bMinX, int bMinY, int bMinZ, int bMaxX, int bMaxY, int bMaxZ)
    {
        Ps1ManifoldContact contact = new();

        int overlapX1 = aMaxX - bMinX;
        int overlapX2 = bMaxX - aMinX;
        int overlapY1 = aMaxY - bMinY;
        int overlapY2 = bMaxY - aMinY;
        int overlapZ1 = aMaxZ - bMinZ;
        int overlapZ2 = bMaxZ - aMinZ;

        if (overlapX1 <= 0 || overlapX2 <= 0 || overlapY1 <= 0 || overlapY2 <= 0 || overlapZ1 <= 0 || overlapZ2 <= 0)
        {
            contact.HasCollision = false;
            return contact;
        }

        int penX = Math.Min(overlapX1, overlapX2);
        int penY = Math.Min(overlapY1, overlapY2);
        int penZ = Math.Min(overlapZ1, overlapZ2);

        contact.HasCollision = true;

        if (penX <= penY && penX <= penZ)
        {
            contact.MinAxis = 0;
            contact.PenetrationQ12 = penX;
            contact.NormalX = overlapX1 < overlapX2 ? -Q12One : Q12One;
            contact.NormalY = 0;
            contact.NormalZ = 0;
        }
        else if (penY <= penX && penY <= penZ)
        {
            contact.MinAxis = 1;
            contact.PenetrationQ12 = penY;
            contact.NormalX = 0;
            contact.NormalY = overlapY1 < overlapY2 ? -Q12One : Q12One;
            contact.NormalZ = 0;
        }
        else
        {
            contact.MinAxis = 2;
            contact.PenetrationQ12 = penZ;
            contact.NormalX = 0;
            contact.NormalY = 0;
            contact.NormalZ = overlapZ1 < overlapZ2 ? -Q12One : Q12One;
        }

        return contact;
    }

    public static Ps1ManifoldContact CollideBoxSphere(
        int bMinX, int bMinY, int bMinZ, int bMaxX, int bMaxY, int bMaxZ,
        int spX, int spY, int spZ, int radiusQ12)
    {
        Ps1ManifoldContact contact = new();

        int clampX = Math.Clamp(spX, bMinX, bMaxX);
        int clampY = Math.Clamp(spY, bMinY, bMaxY);
        int clampZ = Math.Clamp(spZ, bMinZ, bMaxZ);

        long dx = spX - clampX;
        long dy = spY - clampY;
        long dz = spZ - clampZ;

        long distSq = (dx * dx) + (dy * dy) + (dz * dz);
        long rSq = (long)radiusQ12 * radiusQ12;

        if (distSq > rSq)
        {
            contact.HasCollision = false;
            return contact;
        }

        int dist = (int)Sqrt64(distSq);
        if (dist <= 0) dist = 1;

        contact.HasCollision = true;
        contact.PenetrationQ12 = radiusQ12 - dist;
        (contact.NormalX, contact.NormalY, contact.NormalZ) = Normal(dx, dy, dz, distSq);
        contact.ContactAx = clampX;
        contact.ContactAy = clampY;
        contact.ContactAz = clampZ;

        return contact;
    }

    public static bool DetectTunnelingSweptSphere(
        int sphereStartX, int sphereStartY, int sphereStartZ,
        int velX, int velY, int velZ,
        int radiusQ12,
        int boxMinX, int boxMinY, int boxMinZ,
        int boxMaxX, int boxMaxY, int boxMaxZ,
        out int hitTimeQ12, out int hitX, out int hitY, out int hitZ)
    {
        // Caixa de Minkowski expandida pelo raio da esfera
        int expMinX = boxMinX - radiusQ12;
        int expMinY = boxMinY - radiusQ12;
        int expMinZ = boxMinZ - radiusQ12;
        int expMaxX = boxMaxX + radiusQ12;
        int expMaxY = boxMaxY + radiusQ12;
        int expMaxZ = boxMaxZ + radiusQ12;

        hitTimeQ12 = 0;
        hitX = sphereStartX;
        hitY = sphereStartY;
        hitZ = sphereStartZ;

        long tMin = 0;
        long tMax = Q12One;

        if (!ClipRayAxis(sphereStartX, velX, expMinX, expMaxX, ref tMin, ref tMax)) return false;
        if (!ClipRayAxis(sphereStartY, velY, expMinY, expMaxY, ref tMin, ref tMax)) return false;
        if (!ClipRayAxis(sphereStartZ, velZ, expMinZ, expMaxZ, ref tMin, ref tMax)) return false;

        if (tMin > tMax || tMax < 0 || tMin > Q12One) return false;

        hitTimeQ12 = (int)Math.Max(0, tMin);
        hitX = sphereStartX + (int)(((long)velX * hitTimeQ12) >> Q12Shift);
        hitY = sphereStartY + (int)(((long)velY * hitTimeQ12) >> Q12Shift);
        hitZ = sphereStartZ + (int)(((long)velZ * hitTimeQ12) >> Q12Shift);
        return true;
    }

    private static bool ClipRayAxis(int origin, int vel, int minBound, int maxBound, ref long tMin, ref long tMax)
    {
        if (vel == 0)
        {
            return origin >= minBound && origin <= maxBound;
        }

        long t0 = (((long)minBound - origin) * Q12One) / vel;
        long t1 = (((long)maxBound - origin) * Q12One) / vel;

        if (t0 > t1)
        {
            (t0, t1) = (t1, t0);
        }

        if (t0 > tMin) tMin = t0;
        if (t1 < tMax) tMax = t1;

        return tMin <= tMax;
    }

    /// <summary>Raiz quadrada inteira (arredondada para baixo) de um valor de 64 bits.</summary>
    /// <summary>
    /// O vetor (dx, dy, dz) com comprimento 4096 (Q12). A raiz sai com 12 bits a mais (a distância em Q12), senão a
    /// divisão pela distância inteira errava ~2% perto (distância 17,3 virava 17; o Laboratório achou, 2026-10-16).
    /// </summary>
    private static (int X, int Y, int Z) Normal(long dx, long dy, long dz, long distSq)
    {
        if (distSq <= 0) return (0, 0, 0);
        if (distSq < 1L << 38)
        {
            long lenQ12 = Sqrt64(distSq << 24); // a distância vezes 4096
            return ((int)((dx << 24) / lenQ12), (int)((dy << 24) / lenQ12), (int)((dz << 24) / lenQ12));
        }
        long d = Sqrt64(distSq); // longe: a parte inteira já tem precisão de sobra
        return ((int)(dx * Q12One / d), (int)(dy * Q12One / d), (int)(dz * Q12One / d));
    }

    public static long Sqrt64(long v)
    {
        if (v <= 0) return 0;
        long root = 0, bit = 1L << 62;
        while (bit > v) bit >>= 2;
        while (bit != 0)
        {
            if (v >= root + bit)
            {
                v -= root + bit;
                root = (root >> 1) + bit;
            }
            else
            {
                root >>= 1;
            }
            bit >>= 2;
        }
        return root;
    }
}
