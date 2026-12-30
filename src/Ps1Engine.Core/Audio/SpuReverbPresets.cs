namespace Ps1Engine.Core.Audio;

/// <summary>
/// Presets oficiais de reverb da SPU (DT-14/DT-46): fonte única para o Core e o Studio. O jogo tem a mesma
/// tabela em C (<c>projects/MeuJogoPS1/src/spu_audio.c</c>) e um teste confere que as duas são iguais.
/// <para>
/// Tamanhos: Sony, Run-time Library 3.0 Reference, p. 638 (citado no BBS de suporte da SCEA, Technical
/// Reference CD 1998). Registradores: nocash psx-spx, "SPU Reverb Examples" (mesmos tamanhos, 1:1).
/// Índice = SPU_REV_MODE_* da libspu (OFF 0 ... PIPE 9). Antes havia duas tabelas inventadas e diferentes
/// entre si (Hall = 28 KB numa e 24 KB na outra; o oficial é 44.512 bytes).
/// </para>
/// </summary>
public static class SpuReverbPresets
{
    public const int SpuRamBytes = 512 * 1024;

    /// <summary>A engine reserva a área em blocos de 2 KB (limpeza por DMA sem passar de 0x7FFFF).</summary>
    public const int WorkAreaAlign = 2048;

    public static readonly string[] Names =
        ["Off", "Room", "Studio Small", "Studio Medium", "Studio Large", "Hall", "Space Echo", "Echo", "Delay", "Pipe (Half Echo)"];

    /// <summary>Tamanho mínimo da área de trabalho por modo, em bytes (tabela oficial da Sony).</summary>
    public static readonly int[] WorkAreaBytes = [0, 9920, 8000, 18496, 28640, 44512, 63168, 98368, 98368, 15360];

    /// <summary>
    /// 32 valores dos registradores 1F801DC0h..1F801DFEh por modo: dAPF1 dAPF2 vIIR vCOMB1-4 vWALL vAPF1 vAPF2
    /// mLSAME mRSAME mLCOMB1 mRCOMB1 mLCOMB2 mRCOMB2 dLSAME dRSAME mLDIFF mRDIFF mLCOMB3 mRCOMB3 mLCOMB4 mRCOMB4
    /// dLDIFF dRDIFF mLAPF1 mRAPF1 mLAPF2 mRAPF2 vLIN vRIN.
    /// </summary>
    public static readonly ushort[][] Registers =
    [
        [0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0001, 0x0001, 0x0001, 0x0001, 0x0001, 0x0001,
         0x0000, 0x0000, 0x0001, 0x0001, 0x0001, 0x0001, 0x0001, 0x0001, 0x0000, 0x0000, 0x0001, 0x0001, 0x0001, 0x0001, 0x0000, 0x0000],
        [0x007D, 0x005B, 0x6D80, 0x54B8, 0xBED0, 0x0000, 0x0000, 0xBA80, 0x5800, 0x5300, 0x04D6, 0x0333, 0x03F0, 0x0227, 0x0374, 0x01EF,
         0x0334, 0x01B5, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x01B4, 0x0136, 0x00B8, 0x005C, 0x8000, 0x8000],
        [0x0033, 0x0025, 0x70F0, 0x4FA8, 0xBCE0, 0x4410, 0xC0F0, 0x9C00, 0x5280, 0x4EC0, 0x03E4, 0x031B, 0x03A4, 0x02AF, 0x0372, 0x0266,
         0x031C, 0x025D, 0x025C, 0x018E, 0x022F, 0x0135, 0x01D2, 0x00B7, 0x018F, 0x00B5, 0x00B4, 0x0080, 0x004C, 0x0026, 0x8000, 0x8000],
        [0x00B1, 0x007F, 0x70F0, 0x4FA8, 0xBCE0, 0x4510, 0xBEF0, 0xB4C0, 0x5280, 0x4EC0, 0x0904, 0x076B, 0x0824, 0x065F, 0x07A2, 0x0616,
         0x076C, 0x05ED, 0x05EC, 0x042E, 0x050F, 0x0305, 0x0462, 0x02B7, 0x042F, 0x0265, 0x0264, 0x01B2, 0x0100, 0x0080, 0x8000, 0x8000],
        [0x00E3, 0x00A9, 0x6F60, 0x4FA8, 0xBCE0, 0x4510, 0xBEF0, 0xA680, 0x5680, 0x52C0, 0x0DFB, 0x0B58, 0x0D09, 0x0A3C, 0x0BD9, 0x0973,
         0x0B59, 0x08DA, 0x08D9, 0x05E9, 0x07EC, 0x04B0, 0x06EF, 0x03D2, 0x05EA, 0x031D, 0x031C, 0x0238, 0x0154, 0x00AA, 0x8000, 0x8000],
        [0x01A5, 0x0139, 0x6000, 0x5000, 0x4C00, 0xB800, 0xBC00, 0xC000, 0x6000, 0x5C00, 0x15BA, 0x11BB, 0x14C2, 0x10BD, 0x11BC, 0x0DC1,
         0x11C0, 0x0DC3, 0x0DC0, 0x09C1, 0x0BC4, 0x07C1, 0x0A00, 0x06CD, 0x09C2, 0x05C1, 0x05C0, 0x041A, 0x0274, 0x013A, 0x8000, 0x8000],
        [0x033D, 0x0231, 0x7E00, 0x5000, 0xB400, 0xB000, 0x4C00, 0xB000, 0x6000, 0x5400, 0x1ED6, 0x1A31, 0x1D14, 0x183B, 0x1BC2, 0x16B2,
         0x1A32, 0x15EF, 0x15EE, 0x1055, 0x1334, 0x0F2D, 0x11F6, 0x0C5D, 0x1056, 0x0AE1, 0x0AE0, 0x07A2, 0x0464, 0x0232, 0x8000, 0x8000],
        [0x0001, 0x0001, 0x7FFF, 0x7FFF, 0x0000, 0x0000, 0x0000, 0x8100, 0x0000, 0x0000, 0x1FFF, 0x0FFF, 0x1005, 0x0005, 0x0000, 0x0000,
         0x1005, 0x0005, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x1004, 0x1002, 0x0004, 0x0002, 0x8000, 0x8000],
        [0x0001, 0x0001, 0x7FFF, 0x7FFF, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x1FFF, 0x0FFF, 0x1005, 0x0005, 0x0000, 0x0000,
         0x1005, 0x0005, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x1004, 0x1002, 0x0004, 0x0002, 0x8000, 0x8000],
        [0x0017, 0x0013, 0x70F0, 0x4FA8, 0xBCE0, 0x4510, 0xBEF0, 0x8500, 0x5F80, 0x54C0, 0x0371, 0x02AF, 0x02E5, 0x01DF, 0x02B0, 0x01D7,
         0x0358, 0x026A, 0x01D6, 0x011E, 0x012D, 0x00B1, 0x011F, 0x0059, 0x01A0, 0x00E3, 0x0058, 0x0040, 0x0028, 0x0014, 0x8000, 0x8000],
    ];

    /// <summary>Índices (em <see cref="Registers"/>) dos registradores que são endereços no buffer (em unidades de 8 bytes).</summary>
    public static readonly int[] AddressRegisterIndices = [0, 1, .. Enumerable.Range(10, 20)];

    public static bool IsValidMode(int mode) => mode >= 0 && mode < WorkAreaBytes.Length;

    /// <summary>Área reservada pela engine (tamanho oficial arredondado para 2 KB); 0 quando desligado.</summary>
    public static int ReservedBytes(int mode)
    {
        if (!IsValidMode(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), "Modo de reverb vai de 0 (Off) a 9 (Pipe).");
        }
        return (WorkAreaBytes[mode] + WorkAreaAlign - 1) / WorkAreaAlign * WorkAreaAlign;
    }

    /// <summary>Endereço inicial da área na Sound RAM (a área fica sempre no topo, até 0x7FFFF).</summary>
    public static int WorkAreaStart(int mode) => SpuRamBytes - ReservedBytes(mode);

    /// <summary>
    /// O reverb automático da sala (item 52b): os modos "de sala" da tabela oficial na ordem do tamanho da área de
    /// trabalho (o atraso mais longo pede mais área): Studio Small (8.000 bytes) &lt; Room (9.920) &lt; Studio Medium
    /// (18.496) &lt; Studio Large (28.640) &lt; Hall (44.512) &lt; Space Echo (63.168). Echo, Delay e Pipe são efeitos, não
    /// salas, e ficam só para a escolha à mão. Cada faixa de volume (em m³) pega o seguinte da ordem. As faixas são escolha
    /// do Studio (ajustáveis aqui), não valores de hardware: <see cref="FaixasAuto"/>.
    /// </summary>
    public static readonly (double AteM3, int Modo)[] FaixasAuto =
        [(40, 2), (150, 1), (500, 3), (1500, 4), (6000, 5), (double.PositiveInfinity, 6)];

    /// <summary>O modo pelo volume da sala em m³ (0 ou inválido = Room, o padrão de sempre).</summary>
    public static int ModoPeloVolume(double volumeM3)
    {
        if (!(volumeM3 > 0) || double.IsNaN(volumeM3)) return 1;
        foreach (var (ate, modo) in FaixasAuto)
        {
            if (volumeM3 < ate) return modo;
        }
        return 6;
    }
}
