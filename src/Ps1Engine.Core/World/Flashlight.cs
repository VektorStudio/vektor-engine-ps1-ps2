namespace Ps1Engine.Core.World;

/// <summary>
/// Lanterna do jogador (game_flow.json → Flashlight*): um cone de luz preso ao jogador que soma cor no cenário a cada
/// quadro. A conta é de inteiros e é a MESMA do room_render.c (RoomRender_FlashIntensity): o FLASHTEST do emulador
/// compara os valores destes pontos com os do PS1.
/// <para>
/// Para um vértice a d unidades da lanterna: fora do alcance ou atrás = 0; cos = (d · frente) / |d| (só no plano do
/// chão: a lanterna aponta para onde o jogador olha); fora do cone (cos ≤ cos externo) = 0; dentro do cone interno = 1;
/// entre os dois, desce em linha reta; e cai em linha reta com a distância até o alcance. Resultado em Q12 (4096 = 1).
/// </para>
/// </summary>
public static class Flashlight
{
    /// <summary>Altura da lanterna: na mão, 1,25 m acima dos pés (negativo = para cima).</summary>
    public const int HandHeight = -1280;

    public static uint Isqrt(uint v)
    {
        uint r = 0, bit = 1u << 30;
        while (bit > v) bit >>= 2;
        while (bit != 0)
        {
            if (v >= r + bit)
            {
                v -= r + bit;
                r = (r >> 1) + bit;
            }
            else
            {
                r >>= 1;
            }
            bit >>= 2;
        }
        return r;
    }

    /// <summary>cos de metade do ângulo do cone (graus inteiros), em Q12, arredondado.</summary>
    public static int CosQ12(double degrees) => (int)Math.Round(Math.Cos(degrees * Math.PI / 180) * 4096);

    /// <summary>
    /// Intensidade (0..4096) no ponto (x, y, z) da lanterna em (px, py, pz) olhando para (fx, fz) (Q12). Sem raiz
    /// quadrada (o R3000 não tem; a de software custava ~1400 ciclos por vértice): o cone compara cos² = frente² / d² e a
    /// luz cai com o quadrado da distância, 1 − d²/alcance². Duas divisões. Quadrados em 1/16 de unidade (não estouram).
    /// </summary>
    public static int Intensity(int px, int py, int pz, int fx, int fz, int range, int cosIn, int cosOut, int x, int y, int z,
        int fy = 0, int estilo = 0)
    {
        int dx = x - px, dy = y - py, dz = z - pz;
        int sx = dx >> 4, sy = dy >> 4, sz = dz >> 4, r = range >> 4;
        int d2 = sx * sx + sy * sy + sz * sz, r2 = r * r;
        if (d2 >= r2) return 0;
        // a frente: no plano do chão (a clássica) ou com a inclinação do facho (o estilo 1, fy em Q12, Y para baixo)
        int along = (dx * fx + dy * fy + dz * fz) >> 16; // em 1/16 de unidade
        if (along <= 0) return 0;
        // P17 (13/11/2026): o along² << 12 em 32 bits estourava com o alcance acima de ~11,3 m (a luz sumia no fim do facho);
        // em 64 bits, o mesmo número das duas divisões de 32 bits do room_render.c (flash_cos2)
        int cos2 = d2 == 0 ? 4096 : (int)(((long)along * along << 12) / d2);
        if (cos2 > 4096) cos2 = 4096;
        int co2 = cosOut * cosOut >> 12, ci2 = cosIn * cosIn >> 12;
        if (cos2 <= co2) return 0;
        int cone = cos2 >= ci2 || ci2 <= co2 ? 4096 : (cos2 - co2) * (16777216 / (ci2 - co2)) >> 12;
        if (cone > 4096) cone = 4096;
        if (estilo == 1) cone = Refletor(cone);
        // o estilo 1 multiplica pelo inverso pronto (o room_render.c não divide por vértice); a clássica divide
        int atten = estilo == 1 ? ((r2 - d2) >> 4) * (16777216 / Math.Max(1, r2 >> 4)) >> 12 : ((r2 - d2) >> 4 << 12) / Math.Max(1, r2 >> 4);
        return cone * atten >> 12;
    }

    /// <summary>
    /// 09/11/2026 (o estilo 1): a assinatura do refletor parabólico de uma lâmpada incandescente, da borda (0) ao centro do
    /// cone (4096): o núcleo quente, a queda no meio e o anel do refletor (as amostras 5 a 7), em vez da rampa lisa. 16
    /// amostras em Q12, a mesma tabela do room_render.c (RR_REFLETOR).
    /// </summary>
    public static ReadOnlySpan<int> RefletorLut => [0, 180, 520, 1150, 1980, 2420, 2150, 2680, 3100, 3450, 3720, 3910, 4020, 4080, 4096, 4096];

    /// <summary>A tabela do refletor em t (0..4096 da borda ao centro do cone), entre duas amostras em linha reta.</summary>
    public static int Refletor(int t)
    {
        t = Math.Clamp(t, 0, 4096);
        int pos = t * 15, i = pos >> 12, frac = pos & 4095;
        ReadOnlySpan<int> l = RefletorLut;
        return i >= 15 ? l[15] : l[i] + ((l[i + 1] - l[i]) * frac >> 12);
    }

    /// <summary>
    /// Pontos do FLASHTEST: a lanterna na origem olhando para +Z com o alcance e o cone do projeto; pontos na frente, no
    /// meio do cone, na borda, fora dele, atrás e além do alcance (unidades).
    /// </summary>
    public static (int X, int Y, int Z)[] CheckPoints(int range) =>
    [
        (0, 0, range / 4), (0, 0, range / 2), (0, 0, range * 9 / 10), (range / 8, 0, range / 3), (range / 4, 0, range / 3),
        (range / 3, -range / 8, range / 2), (range / 2, 0, range / 4), (0, 0, -range / 3), (0, 0, range + 512),
        (-range / 6, range / 10, range * 2 / 3), (range / 10, 0, range / 10), (0, -range / 5, range / 3),
    ];
}
