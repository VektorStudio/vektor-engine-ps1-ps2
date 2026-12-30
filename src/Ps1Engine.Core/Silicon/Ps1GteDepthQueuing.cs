using System;

namespace Ps1Engine.Core.Silicon;

/// <summary>
/// Neblina (depth cueing) da GTE no formato dos registradores do hardware (DT-53).
/// <para>
/// Fontes: Sony, Run-time Library Reference p. 8-201 (<c>SetFogNearFar(a, b, h)</c>: K = -a*b/(b-a),
/// c = (b&lt;&lt;12)/(b-a), DQA = (K/h)&lt;&lt;8, DQB = c&lt;&lt;12; 0 &lt; a,b &lt; 65536, b-a &gt;= 100) e psx-spx (GTE):
/// DQA = 16 bits com sinal, 8 bits de fração (1.7.8); DQB = 32 bits, 24 bits de fração; o hardware calcula
/// <c>MAC0 = (((H*20000h/SZ3)+1)/2)*DQA + DQB</c> e <c>IR0 = MAC0/1000h</c> (0..1000h).
/// </para>
/// <para>
/// Antes este módulo usava Q12 nos dois registradores: o fator final era coerente, mas os DQA/DQB mostrados
/// no Studio não eram os do hardware (DQA 16x maior, DQB 4096x menor). Aqui as contas são feitas com 64 bits e
/// a divisão só no fim (a forma literal "(K/h)&lt;&lt;8" do manual descarta os bits de fração antes do shift).
/// </para>
/// </summary>
public static class Ps1GteDepthQueuing
{
    /// <summary>Fator máximo de neblina (IR0): 1000h = 100% na cor distante (RFC/GFC/BFC).</summary>
    public const int MaxFogFactor = 4096;
    public const int FixedOneQ12 = 4096;

    /// <summary>Faixa aceita pelo SetFogNearFar da Sony.</summary>
    public static bool IsValidRange(int nearZ, int farZ) => nearZ > 0 && farZ < 65536 && farZ - nearZ >= 100;

    /// <summary>
    /// DQA (1.7.8) e DQB (24 bits de fração) para neblina 0% em Z = <paramref name="nearZ"/> e 100% em
    /// Z = <paramref name="farZ"/>, com distância de tela <paramref name="h"/>. Fora da faixa válida devolve 0/0
    /// (sem neblina).
    /// </summary>
    public static void ComputeFogCoefficients(int nearZ, int farZ, int h, out short dqa, out int dqb)
    {
        if (!IsValidRange(nearZ, farZ) || h <= 0)
        {
            dqa = 0;
            dqb = 0;
            return;
        }
        long span = farZ - nearZ;
        // DQA = -a*b/((b-a)*h) em 1.7.8
        long a = -(long)nearZ * farZ * 256 / (span * h);
        dqa = (short)Math.Clamp(a, short.MinValue, short.MaxValue);
        // DQB = b/(b-a) com 24 bits de fração
        dqb = (int)Math.Clamp(((long)farZ << 24) / span, int.MinValue, int.MaxValue);
    }

    /// <summary>Fator IR0 (0..4096) que o hardware calcula para a profundidade <paramref name="sz"/>.</summary>
    public static int EvaluateDepthCueFactor(short dqa, int dqb, int h, int sz)
    {
        if (sz <= 0) sz = 1;
        // divisão "UNR" da GTE: ((H*20000h/SZ3)+1)/2, limitada a 1FFFFh
        long q = Math.Min(0x1FFFFL, ((((long)h * 0x20000) / sz) + 1) / 2);
        long mac0 = q * dqa + dqb;
        long ir0 = mac0 / 4096;
        return (int)Math.Clamp(ir0, 0, MaxFogFactor);
    }

    /// <summary>Mistura a cor do vértice com a cor distante pelo fator p (0..4096), como as instruções DPCS/NCDS.</summary>
    public static void ApplyDepthCueColor(
        int p,
        byte vertR, byte vertG, byte vertB,
        byte fogR, byte fogG, byte fogB,
        out byte outR, out byte outG, out byte outB)
    {
        p = Math.Clamp(p, 0, MaxFogFactor);
        int inv = MaxFogFactor - p;
        outR = (byte)(((int)vertR * inv + (int)fogR * p) >> 12);
        outG = (byte)(((int)vertG * inv + (int)fogG * p) >> 12);
        outB = (byte)(((int)vertB * inv + (int)fogB * p) >> 12);
    }
}
