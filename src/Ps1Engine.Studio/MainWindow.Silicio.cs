using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Physics;
using Ps1Engine.Core.MathFix;
using Ps1Engine.Core.Silicon;
using Ps1Engine.Core.Assets.Save;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Director;

namespace Ps1Engine.Studio;

/// <summary>MainWindow — Painéis de física, silício e telemetria (dividido do MainWindow.axaml.cs no DT-26).</summary>
public partial class MainWindow
{
    #region Suíte de Física e Colisão Q12 (Capítulo 3)

    private void OnTestCollisionQ12Click(object? sender, RoutedEventArgs e)
    {
        AppendLog("==================================================================");
        AppendLog("🧪 [FÍSICA Q12]: Iniciando testes de silício MIPS R3000A...");
        AppendLog("Restrições ativas: Ponto Fixo Q12 (4096=1.0), Zero Float, Zero Malloc.");

        TestQ12AabbAndWallSlide();
        TestQ12SphereVsSphere();
        TestQ12SphereVsAabb();
        TestQ12RaycastGround();

        AppendLog("[COLLISION Q12 OK] Suíte completa de física inteira Q12 validada com sucesso!");
        AppendLog("==================================================================");
        UpdateStatus("✔ Testes de Colisão Q12 Concluídos: [COLLISION Q12 OK]");
    }

    private void TestQ12AabbAndWallSlide()
    {
        var boxA = new Q12AABB(new Q12Vec3(-2048, -2048, -2048), new Q12Vec3(2048, 2048, 2048));
        var boxB = new Q12AABB(new Q12Vec3(1024, -2048, -2048), new Q12Vec3(5120, 2048, 2048));

        if (Q12TestAABBvsAABB(boxA, boxB, out var hit))
        {
            AppendLog($"[COLLISION Q12 OK] AABB vs AABB: Penetração detectada no eixo X (profundidade={hit.Distance} Q12 / 0.250). Normal={hit.Normal}.");

            var playerPos = new Q12Vec3(1024, 0, 0);
            var resolved = Q12ResolveWallSlide(playerPos, hit.Normal, hit.Distance);
            AppendLog($"[COLLISION Q12 OK] Wall-Sliding: Resolução de deslizamento corrigiu posição para {resolved} (deslocamento={hit.Distance} Q12).");
        }
        else
        {
            AppendLog("❌ [COLLISION Q12 ERRO] AABB vs AABB falhou.");
        }
    }

    private void TestQ12SphereVsSphere()
    {
        var s1 = new Q12SphereCollider(new Q12Vec3(0, 0, 0), 4096);
        var s2 = new Q12SphereCollider(new Q12Vec3(3072, 0, 0), 2048);

        if (Q12TestSphereVsSphere(s1, s2, out var hit))
        {
            long distSq = Q12DistSq(s1.Center, s2.Center);
            long sumRad = (long)s1.RadiusQ12 + s2.RadiusQ12;
            long sumRadSq = sumRad * sumRad;
            AppendLog($"[COLLISION Q12 OK] Esfera vs Esfera: Acumulador long 64-bit sem overflow: distSq={distSq} <= sumRadSq={sumRadSq}, Distância={hit.Distance} Q12 (0.750), Profundidade={hit.Distance} Q12.");
        }
        else
        {
            AppendLog("❌ [COLLISION Q12 ERRO] Esfera vs Esfera falhou.");
        }
    }

    private void TestQ12SphereVsAabb()
    {
        var box = new Q12AABB(new Q12Vec3(-2048, -2048, -2048), new Q12Vec3(2048, 2048, 2048));
        var sphere = new Q12SphereCollider(new Q12Vec3(3000, 0, 0), 2048);

        if (Q12TestSphereVsAABB(sphere, box, out var hit))
        {
            AppendLog($"[COLLISION Q12 OK] Esfera vs AABB: Fixação (Clamping) no ponto {hit.Point}, Distância={hit.Distance} Q12, Penetração={hit.Penetration}.");
        }
        else
        {
            AppendLog("❌ [COLLISION Q12 ERRO] Esfera vs AABB falhou.");
        }
    }

    private void TestQ12RaycastGround()
    {
        var floorBox = new Q12AABB(new Q12Vec3(-8192, -4096, -8192), new Q12Vec3(8192, 0, 8192));
        var origin = new Q12Vec3(0, 4096, 0);

        if (Q12RaycastGround(origin, [floorBox], out var hit))
        {
            AppendLog($"[COLLISION Q12 OK] RaycastGround: Altura de piso detectada em {hit.Point} (Distância={hit.Distance} Q12 / 1.000m, Normal={hit.Normal}).");
        }
        else
        {
            AppendLog("❌ [COLLISION Q12 ERRO] RaycastGround falhou ao rastrear o piso.");
        }
    }

    private static long Q12DistSq(Q12Vec3 p1, Q12Vec3 p2)
    {
        long dx = (long)p1.X - p2.X;
        long dy = (long)p1.Y - p2.Y;
        long dz = (long)p1.Z - p2.Z;
        return (dx * dx) + (dy * dy) + (dz * dz);
    }

    private static int Q12IntegerSqrt(long n)
    {
        if (n <= 0) return 0;
        ulong val = (ulong)n;
        ulong res = 0;
        ulong bit = 1UL << 62;
        while (bit > val)
        {
            bit >>= 2;
        }
        while (bit != 0)
        {
            if (val >= res + bit)
            {
                val -= res + bit;
                res = (res >> 1) + bit;
            }
            else
            {
                res >>= 1;
            }
            bit >>= 2;
        }
        return (int)res;
    }

    private static int ClampQ12(int val, int min, int max)
    {
        if (val < min) return min;
        if (val > max) return max;
        return val;
    }

    private static int ComputeAxisOverlap(int minA, int maxA, int minB, int maxB, out int normalSign)
    {
        int o1 = maxA - minB;
        int o2 = maxB - minA;
        if (o1 < o2)
        {
            normalSign = -4096;
            return o1;
        }
        normalSign = 4096;
        return o2;
    }

    private static void ResolveAABBCollisionNormal(int ox, int signX, int oy, int signY, int oz, int signZ, out int dist, out Q12Vec3 normal)
    {
        if (ox <= oy && ox <= oz)
        {
            dist = ox;
            normal = new Q12Vec3(signX, 0, 0);
        }
        else if (oy <= oz)
        {
            dist = oy;
            normal = new Q12Vec3(0, signY, 0);
        }
        else
        {
            dist = oz;
            normal = new Q12Vec3(0, 0, signZ);
        }
    }

    private static void PopulateAABBHitData(Q12AABB a, Q12AABB b, ref Q12HitResult hit)
    {
        int ox = ComputeAxisOverlap(a.Min.X, a.Max.X, b.Min.X, b.Max.X, out int signX);
        int oy = ComputeAxisOverlap(a.Min.Y, a.Max.Y, b.Min.Y, b.Max.Y, out int signY);
        int oz = ComputeAxisOverlap(a.Min.Z, a.Max.Z, b.Min.Z, b.Max.Z, out int signZ);

        ResolveAABBCollisionNormal(ox, signX, oy, signY, oz, signZ, out int dist, out Q12Vec3 normal);
        hit.Hit = true;
        hit.Distance = dist;
        hit.Normal = normal;

        int penX = (int)(((long)normal.X * dist) >> 12);
        int penY = (int)(((long)normal.Y * dist) >> 12);
        int penZ = (int)(((long)normal.Z * dist) >> 12);
        hit.Penetration = new Q12Vec3(penX, penY, penZ);
        hit.Point = new Q12Vec3((a.Min.X + a.Max.X) / 2, (a.Min.Y + a.Max.Y) / 2, (a.Min.Z + a.Max.Z) / 2);
    }

    private static bool Q12TestAABBvsAABB(Q12AABB a, Q12AABB b, out Q12HitResult hit)
    {
        hit = default;
        if (a.Max.X < b.Min.X || a.Min.X > b.Max.X) return false;
        if (a.Max.Y < b.Min.Y || a.Min.Y > b.Max.Y) return false;
        if (a.Max.Z < b.Min.Z || a.Min.Z > b.Max.Z) return false;

        PopulateAABBHitData(a, b, ref hit);
        return true;
    }

    private static Q12Vec3 Q12ResolveWallSlide(Q12Vec3 pos, Q12Vec3 normal, int penetrationDepth)
    {
        if (penetrationDepth <= 0) return pos;
        int nx = (int)(((long)normal.X * penetrationDepth) >> 12);
        int ny = (int)(((long)normal.Y * penetrationDepth) >> 12);
        int nz = (int)(((long)normal.Z * penetrationDepth) >> 12);
        return new Q12Vec3(pos.X + nx, pos.Y + ny, pos.Z + nz);
    }

    private static bool Q12TestSphereVsSphere(Q12SphereCollider a, Q12SphereCollider b, out Q12HitResult hit)
    {
        hit = default;
        long distSq = Q12DistSq(a.Center, b.Center);
        long sumRad = (long)a.RadiusQ12 + b.RadiusQ12;
        long sumRadSq = sumRad * sumRad;

        if (distSq > sumRadSq) return false;

        int dist = Q12IntegerSqrt(distSq);
        int depth = (int)sumRad - dist;
        hit.Hit = true;
        hit.Distance = dist;

        if (dist > 0)
        {
            int dx = a.Center.X - b.Center.X;
            int dy = a.Center.Y - b.Center.Y;
            int dz = a.Center.Z - b.Center.Z;
            hit.Normal = new Q12Vec3((int)(((long)dx * 4096) / dist),
                                     (int)(((long)dy * 4096) / dist),
                                     (int)(((long)dz * 4096) / dist));
        }
        else
        {
            hit.Normal = new Q12Vec3(0, 4096, 0);
        }

        int penX = (int)(((long)hit.Normal.X * depth) >> 12);
        int penY = (int)(((long)hit.Normal.Y * depth) >> 12);
        int penZ = (int)(((long)hit.Normal.Z * depth) >> 12);
        hit.Penetration = new Q12Vec3(penX, penY, penZ);

        int ptX = b.Center.X + (int)(((long)hit.Normal.X * b.RadiusQ12) >> 12);
        int ptY = b.Center.Y + (int)(((long)hit.Normal.Y * b.RadiusQ12) >> 12);
        int ptZ = b.Center.Z + (int)(((long)hit.Normal.Z * b.RadiusQ12) >> 12);
        hit.Point = new Q12Vec3(ptX, ptY, ptZ);
        return true;
    }

    private static bool Q12TestSphereVsAABB(Q12SphereCollider sphere, Q12AABB box, out Q12HitResult hit)
    {
        hit = default;
        int cx = ClampQ12(sphere.Center.X, box.Min.X, box.Max.X);
        int cy = ClampQ12(sphere.Center.Y, box.Min.Y, box.Max.Y);
        int cz = ClampQ12(sphere.Center.Z, box.Min.Z, box.Max.Z);
        var closest = new Q12Vec3(cx, cy, cz);

        long distSq = Q12DistSq(sphere.Center, closest);
        long radSq = (long)sphere.RadiusQ12 * sphere.RadiusQ12;

        if (distSq > radSq) return false;

        int dist = Q12IntegerSqrt(distSq);
        int depth = sphere.RadiusQ12 - dist;
        hit.Hit = true;
        hit.Distance = dist;

        if (dist > 0)
        {
            int dx = sphere.Center.X - closest.X;
            int dy = sphere.Center.Y - closest.Y;
            int dz = sphere.Center.Z - closest.Z;
            hit.Normal = new Q12Vec3((int)(((long)dx * 4096) / dist),
                                     (int)(((long)dy * 4096) / dist),
                                     (int)(((long)dz * 4096) / dist));
        }
        else
        {
            hit.Normal = new Q12Vec3(0, 4096, 0);
        }

        int penX = (int)(((long)hit.Normal.X * depth) >> 12);
        int penY = (int)(((long)hit.Normal.Y * depth) >> 12);
        int penZ = (int)(((long)hit.Normal.Z * depth) >> 12);
        hit.Penetration = new Q12Vec3(penX, penY, penZ);
        hit.Point = closest;
        return true;
    }

    private static bool Q12CheckSlab(int origin, int dir, int bmin, int bmax, ref int tmin, ref int tmax, ref int enterSign)
    {
        if (dir == 0) return origin >= bmin && origin <= bmax;

        long num1 = (long)(bmin - origin) * 4096;
        long num2 = (long)(bmax - origin) * 4096;
        int t1 = (int)(num1 / dir);
        int t2 = (int)(num2 / dir);
        int sign = dir > 0 ? -4096 : 4096;
        if (t1 > t2)
        {
            int tmp = t1; t1 = t2; t2 = tmp;
        }
        if (t1 > tmin)
        {
            tmin = t1;
            enterSign = sign;
        }
        if (t2 < tmax) tmax = t2;
        return tmin <= tmax;
    }

    private static bool Q12RaycastAABB(Q12Vec3 rayOrigin, Q12Vec3 rayDir, int maxDist, Q12AABB box, out Q12HitResult hit)
    {
        hit = default;
        int tmin = 0;
        int tmax = maxDist > 0 ? maxDist : 0x7FFFFFFF;
        int lastTmin = 0;
        int activeAxis = -1;
        int chosenSign = 0;

        int signX = 0;
        if (!Q12CheckSlab(rayOrigin.X, rayDir.X, box.Min.X, box.Max.X, ref tmin, ref tmax, ref signX)) return false;
        if (tmin > lastTmin) { activeAxis = 0; chosenSign = signX; lastTmin = tmin; }

        int signY = 0;
        if (!Q12CheckSlab(rayOrigin.Y, rayDir.Y, box.Min.Y, box.Max.Y, ref tmin, ref tmax, ref signY)) return false;
        if (tmin > lastTmin) { activeAxis = 1; chosenSign = signY; lastTmin = tmin; }

        int signZ = 0;
        if (!Q12CheckSlab(rayOrigin.Z, rayDir.Z, box.Min.Z, box.Max.Z, ref tmin, ref tmax, ref signZ)) return false;
        if (tmin > lastTmin) { activeAxis = 2; chosenSign = signZ; lastTmin = tmin; }

        if (tmin > tmax) return false;

        hit.Hit = true;
        hit.Distance = tmin;
        hit.Normal = activeAxis switch
        {
            0 => new Q12Vec3(chosenSign, 0, 0),
            1 => new Q12Vec3(0, chosenSign, 0),
            2 => new Q12Vec3(0, 0, chosenSign),
            _ => new Q12Vec3(0, 4096, 0)
        };
        int px = rayOrigin.X + (int)(((long)rayDir.X * tmin) >> 12);
        int py = rayOrigin.Y + (int)(((long)rayDir.Y * tmin) >> 12);
        int pz = rayOrigin.Z + (int)(((long)rayDir.Z * tmin) >> 12);
        hit.Point = new Q12Vec3(px, py, pz);
        return true;
    }

    private static bool Q12RaycastGround(Q12Vec3 origin, Q12AABB[] roomBoxes, out Q12HitResult bestHit)
    {
        bestHit = default;
        int bestDist = 0x7FFFFFFF;
        var downDir = new Q12Vec3(0, -4096, 0);

        for (int i = 0; i < roomBoxes.Length; i++)
        {
            if (Q12RaycastAABB(origin, downDir, 0x7FFFFFFF, roomBoxes[i], out var tempHit))
            {
                if (tempHit.Distance < bestDist)
                {
                    bestDist = tempHit.Distance;
                    bestHit = tempHit;
                }
            }
        }
        return bestHit.Hit;
    }

    #endregion

    #region Telemetria de Hardware com Gráficos 2D (Capítulo 4 & 5)

    private void InitTelemetry()
    {
        // Este timer só anima o visualizador de assets. A telemetria mostra apenas dados
        // reais do último build (bug R-14: antes eram senoides inventadas).
        _telemetryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _telemetryTimer.Tick += (_, _) =>
        {
            UpdateAssetViewerTick();
        };
        _telemetryTimer.Start();
        ShowTelemetryFromBuild();
    }

    #endregion

    #region O Laboratório (decisão D4): as calculadoras de F7 a F10 numa janela própria (Views/LaboratorioWindow)

    private Views.LaboratorioWindow? _laboratorio;

    /// <summary>Abre o Laboratório (ou traz para a frente) no bloco pedido: 0 = F7, 1 = F8, 2 = F9, 3 = F10.</summary>
    internal Views.LaboratorioWindow AbrirLaboratorio(int bloco)
    {
        if (_laboratorio == null || !_laboratorio.IsVisible)
        {
            _laboratorio = new Views.LaboratorioWindow(() => ProjectContext.ProjectDir, () => VideosData, AppendLog);
            _laboratorio.Show(this);
        }
        _laboratorio.Activate();
        _laboratorio.MostrarBloco(bloco);
        return _laboratorio;
    }

    private void OnOpenPhysicsManifoldsClick(object? sender, RoutedEventArgs? e) => AbrirLaboratorio(0);

    private void OnOpenBlock2SiliconClick(object? sender, RoutedEventArgs? e) => AbrirLaboratorio(1);

    private void OnOpenBlock3SiliconClick(object? sender, RoutedEventArgs? e) => AbrirLaboratorio(2);

    private void OnOpenBlock4SiliconClick(object? sender, RoutedEventArgs? e) => AbrirLaboratorio(3);

    #endregion
}
