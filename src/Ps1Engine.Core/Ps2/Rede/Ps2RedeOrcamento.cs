using System.Buffers.Binary;
using System.Text;

namespace Ps1Engine.Core.Ps2.Rede;

/// <summary>Um módulo do IOP e o quanto ele ocupa fixo (o texto, os dados e o bss do cabeçalho .iopmod).</summary>
public sealed record Ps2ModuloIop(string Arquivo, int Texto, int Dados, int Bss)
{
    public int Total => Texto + Dados + Bss;
}

/// <summary>
/// O orçamento da rede no IOP (o pedido 52: a rede não passa de 384 KB da RAM do IOP). O que é fixo se lê dos módulos que
/// o jogo carrega (o ps2dev9, o netman, o smap, o TCP/IP ps2ip-nm e o ps2ips do ps2sdk instalado: o texto, os dados e o
/// bss de cada um, no cabeçalho .iopmod). O que eles alocam ao rodar só se mede com a rede ligada: o REDEIOP mede o maior
/// bloco livre do IOP antes e depois (no PCSX2 com a rede ou no console). A CPU do IOP não tem como ser medida de dentro do
/// jogo com o ps2sdk: só estimada.
/// </summary>
public static class Ps2RedeOrcamento
{
    public const int LimiteKb = 384;
    public static readonly string[] Modulos = ["ps2dev9.irx", "netman.irx", "smap.irx", "ps2ip-nm.irx", "ps2ips.irx"];

    /// <summary>Os módulos da rede de uma pasta de .irx (a do ps2sdk: <c>ps2sdk/iop/irx</c>).</summary>
    public static List<Ps2ModuloIop> LerPasta(string pastaIrx) => Modulos.Select(m => Ler(Path.Combine(pastaIrx, m))).ToList();

    /// <summary>Um .irx (um ELF do IOP): o cabeçalho .iopmod tem o texto, os dados e o bss (bytes 12, 16 e 20).</summary>
    public static Ps2ModuloIop Ler(string irx)
    {
        byte[] b = File.ReadAllBytes(irx);
        if (b.Length < 0x34 || b[0] != 0x7F || b[1] != (byte)'E') throw new InvalidDataException($"{Path.GetFileName(irx)} não é um ELF");
        int shoff = (int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(0x20));
        int shentsize = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(0x2E));
        int shnum = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(0x30));
        int shstrndx = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(0x32));
        int nomes = (int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(shoff + shstrndx * shentsize + 16));
        for (int i = 0; i < shnum; i++)
        {
            int s = shoff + i * shentsize;
            int nome = nomes + (int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(s));
            int fim = Array.IndexOf(b, (byte)0, nome);
            if (Encoding.ASCII.GetString(b, nome, fim - nome) != ".iopmod") continue;
            int o = (int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(s + 16));
            return new Ps2ModuloIop(Path.GetFileName(irx), (int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o + 12)),
                (int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o + 16)), (int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o + 20)));
        }
        throw new InvalidDataException($"{Path.GetFileName(irx)} não tem o .iopmod");
    }

    /// <summary>O texto para a tela: cada módulo e o total contra o limite.</summary>
    public static string Resumo(IReadOnlyList<Ps2ModuloIop> m)
    {
        ArgumentNullException.ThrowIfNull(m);
        int total = m.Sum(x => x.Total);
        return $"A rede ocupa {total / 1024.0:0.0} KB fixos no IOP (limite {LimiteKb} KB): " +
               string.Join(", ", m.Select(x => $"{x.Arquivo} {x.Total / 1024.0:0.0}")) + ". O que ela aloca ao rodar mede o REDEIOP (com a rede ligada).";
    }
}
