using System.Buffers.Binary;
using System.Text;
using Ps1Engine.Core.Assets.Save;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Core.Saves;

/// <summary>Os campos do save do jogo de PS1 (o GameSavePayload do memcard.h, logo depois do cabeçalho "SC" de 512 bytes).</summary>
public sealed class SavePs1
{
    public const int Payload = MemoryCardFormat.HeaderSize;
    public const uint Magia = 0x53415645; // "SAVE"
    /// <summary>O bloco do inventário com as quantidades (item 48c, o InventoryBlock do memcard.c): depois do payload (44 bytes) e
    /// das opções (20 bytes); "INVT", a versão 1, 32 quantidades de 16 bits e o XOR das 18 palavras ^ 0x1A7E5.</summary>
    public const int PosInventario = Payload + 44 + 20, InventarioBytes = 76, InventarioItens = 32;
    public const uint MagiaInventario = 0x54564E49; // "INVT"

    public string Arquivo { get; init; } = "";
    public string Titulo { get; init; } = "";
    public int Quadros { get; init; }
    /// <summary>O 1º quadro do ícone em RGBA (16x16), para a prévia.</summary>
    public uint[] Icone { get; init; } = [];
    public bool DaEngine { get; init; }
    public uint Versao { get; set; }
    public uint Sala { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Z { get; set; }
    public short Giro { get; set; }
    public short Vida { get; set; }
    /// <summary>Os itens do jogador (bit i-1 = item i, de 1 a 16): o inventário do PS1.</summary>
    public ushort Itens { get; set; }
    /// <summary>As cenas já vistas (os bits 16 a 31 do flags).</summary>
    public ushort Cenas { get; set; }
    public uint Segundos { get; set; }
    public uint ScriptFlags { get; set; }
    public bool SomaOk { get; init; }
    /// <summary>O save tem o bloco INVT (os saves de antes dele não têm: o jogo conta 1 de cada item dos bits).</summary>
    public bool TemInventario { get; set; }
    public bool InventarioOk { get; init; }
    /// <summary>As quantidades dos itens 1..32 que não são zero.</summary>
    public List<(ushort Id, ushort Qtd)> Inventario { get; set; } = [];
}

/// <summary>Um save da engine no cartão do PS2: a pasta, os arquivos, o texto do SAVE.BIN e o inventário.</summary>
public sealed class SavePs2
{
    public string Pasta { get; init; } = "";
    public IReadOnlyList<Ps2CartaoEntrada> Arquivos { get; init; } = [];
    /// <summary>O texto do ps2.salvar (SAVE.BIN); null = não tem ou a soma não bate.</summary>
    public string? Texto { get; set; }
    public bool SomaOk { get; init; }
    /// <summary>O inventário padrão (INVENT.BIN: id e quantidade); vazio = não tem.</summary>
    public List<(ushort Id, ushort Qtd)> Inventario { get; set; } = [];
    /// <summary>A textura do ícone (128x128 em RGBA), do fim do JOGO.ICN; vazio = sem ícone.</summary>
    public uint[] Icone { get; init; } = [];
}

/// <summary>
/// Os saves dos cartões de memória do PC (itens 40e e 40f): o <c>.mcr</c> do PS1 (o DuckStation) e o <c>.ps2</c> do PS2
/// (o PCSX2). Lista os saves com o título e o ícone, mostra e muda os campos do save da engine (no PS1 a sala, a vida,
/// os itens e o tempo; no PS2 o texto do ps2.salvar e o inventário padrão) recalculando a soma de conferência, e apaga.
/// </summary>
public static class SavesPc
{
    // ------------------------------------------------------------------ PS1

    /// <summary>As letras de largura cheia da Sony de volta para o ASCII (o que não tiver par vira "?").</summary>
    public static string TituloPs1(ReadOnlySpan<byte> t)
    {
        var sb = new StringBuilder();
        for (int i = 0; i + 1 < t.Length; i += 2)
        {
            ushort v = (ushort)((t[i] << 8) | t[i + 1]);
            if (v == 0) break;
            char c = '?';
            for (char a = ' '; a <= '~'; a++)
                if (MemoryCardFormat.AsciiToSonySjis(a) == v)
                {
                    c = a;
                    break;
                }
            sb.Append(c);
        }
        return sb.ToString().TrimEnd();
    }

    private static uint Rgba(ushort bgr555)
    {
        if (bgr555 == 0) return 0;
        uint r = (uint)(bgr555 & 31) << 3, g = (uint)((bgr555 >> 5) & 31) << 3, b = (uint)((bgr555 >> 10) & 31) << 3;
        return r | (g << 8) | (b << 16) | 0xFF000000u;
    }

    public static List<SavePs1> ListarPs1(byte[] cartao)
    {
        var (_, arquivos) = MemoryCardFormat.Validate(cartao);
        var r = new List<SavePs1>();
        foreach (MemoryCardFile f in arquivos)
        {
            byte[] d = f.Data;
            if (d.Length < MemoryCardFormat.HeaderSize || d[0] != 'S' || d[1] != 'C') continue;
            int quadros = Math.Clamp(d[2] - 0x10, 0, 3);
            var icone = new uint[256];
            if (quadros > 0)
            {
                for (int p = 0; p < 256; p++)
                {
                    int nib = (d[0x80 + p / 2] >> (p % 2 == 0 ? 0 : 4)) & 15;
                    icone[p] = Rgba(BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(0x60 + nib * 2)));
                }
            }
            bool daEngine = d.Length >= SavePs1.Payload + 44 && BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(SavePs1.Payload)) == SavePs1.Magia;
            var s = new SavePs1
            {
                Arquivo = f.FileName,
                Titulo = TituloPs1(d.AsSpan(4, 64)),
                Quadros = quadros,
                Icone = icone,
                DaEngine = daEngine,
                SomaOk = daEngine && SomaPs1(d) == BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(SavePs1.Payload + 40)),
                InventarioOk = d.Length >= SavePs1.PosInventario + SavePs1.InventarioBytes && SomaInventarioPs1(d) == BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(SavePs1.PosInventario + 72)),
            };
            if (daEngine)
            {
                var p = d.AsSpan(SavePs1.Payload);
                s.Versao = BinaryPrimitives.ReadUInt32LittleEndian(p[4..]);
                s.Sala = BinaryPrimitives.ReadUInt32LittleEndian(p[8..]);
                s.X = BinaryPrimitives.ReadInt32LittleEndian(p[12..]);
                s.Y = BinaryPrimitives.ReadInt32LittleEndian(p[16..]);
                s.Z = BinaryPrimitives.ReadInt32LittleEndian(p[20..]);
                s.Giro = BinaryPrimitives.ReadInt16LittleEndian(p[24..]);
                s.Vida = BinaryPrimitives.ReadInt16LittleEndian(p[26..]);
                uint flags = BinaryPrimitives.ReadUInt32LittleEndian(p[28..]);
                s.Itens = (ushort)flags;
                s.Cenas = (ushort)(flags >> 16);
                s.Segundos = BinaryPrimitives.ReadUInt32LittleEndian(p[32..]);
                s.ScriptFlags = BinaryPrimitives.ReadUInt32LittleEndian(p[36..]);
                if (d.Length >= SavePs1.PosInventario + SavePs1.InventarioBytes && BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(SavePs1.PosInventario)) == SavePs1.MagiaInventario)
                {
                    s.TemInventario = true;
                    for (int k = 0; k < SavePs1.InventarioItens; k++)
                    {
                        ushort q = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(SavePs1.PosInventario + 8 + k * 2));
                        if (q > 0) s.Inventario.Add(((ushort)(k + 1), q));
                    }
                }
            }
            r.Add(s);
        }
        return r;
    }

    /// <summary>A soma do bloco INVT do PS1 (item 48c): o XOR das 18 palavras antes dela ^ 0x1A7E5 (o inventory_checksum do memcard.c).</summary>
    public static uint SomaInventarioPs1(ReadOnlySpan<byte> arquivo)
    {
        uint s = 0;
        for (int i = 0; i < 18; i++) s ^= BinaryPrimitives.ReadUInt32LittleEndian(arquivo[(SavePs1.PosInventario + i * 4)..]);
        return s ^ 0x1A7E5u;
    }

    /// <summary>A soma do save do PS1: o XOR das 10 palavras antes dela (o MemCard_CalculateChecksum).</summary>
    public static uint SomaPs1(ReadOnlySpan<byte> arquivo)
    {
        uint s = 0;
        for (int i = 0; i < 10; i++) s ^= BinaryPrimitives.ReadUInt32LittleEndian(arquivo[(SavePs1.Payload + i * 4)..]);
        return s;
    }

    /// <summary>Grava os campos do save da engine de volta no cartão (com a soma recalculada) e devolve o cartão novo.</summary>
    public static byte[] GravarPs1(byte[] cartao, SavePs1 s)
    {
        var (_, arquivos) = MemoryCardFormat.Validate(cartao);
        var novos = new List<MemoryCardFile>();
        bool achou = false;
        foreach (MemoryCardFile f in arquivos)
        {
            if (f.FileName != s.Arquivo)
            {
                novos.Add(f);
                continue;
            }
            byte[] d = (byte[])f.Data.Clone();
            if (d.Length < SavePs1.Payload + 44 || BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(SavePs1.Payload)) != SavePs1.Magia)
                throw new InvalidDataException($"{s.Arquivo} não é um save da engine (sem o \"SAVE\" depois do cabeçalho)");
            var p = d.AsSpan(SavePs1.Payload);
            BinaryPrimitives.WriteUInt32LittleEndian(p[8..], s.Sala);
            BinaryPrimitives.WriteInt32LittleEndian(p[12..], s.X);
            BinaryPrimitives.WriteInt32LittleEndian(p[16..], s.Y);
            BinaryPrimitives.WriteInt32LittleEndian(p[20..], s.Z);
            BinaryPrimitives.WriteInt16LittleEndian(p[24..], s.Giro);
            BinaryPrimitives.WriteInt16LittleEndian(p[26..], s.Vida);
            BinaryPrimitives.WriteUInt32LittleEndian(p[28..], s.Itens | ((uint)s.Cenas << 16));
            BinaryPrimitives.WriteUInt32LittleEndian(p[32..], s.Segundos);
            BinaryPrimitives.WriteUInt32LittleEndian(p[36..], s.ScriptFlags);
            BinaryPrimitives.WriteUInt32LittleEndian(p[40..], SomaPs1(d));
            if (s.TemInventario)
            {
                // o bloco INVT inteiro (as quantidades de agora e a soma refeita), como o MemCard_SaveGame grava
                if (d.Length < SavePs1.PosInventario + SavePs1.InventarioBytes) throw new InvalidDataException("o save é pequeno demais para o inventário");
                var inv = d.AsSpan(SavePs1.PosInventario, SavePs1.InventarioBytes);
                inv.Clear();
                BinaryPrimitives.WriteUInt32LittleEndian(inv, SavePs1.MagiaInventario);
                BinaryPrimitives.WriteUInt32LittleEndian(inv[4..], 1);
                foreach (var (id, qtd) in s.Inventario)
                {
                    if (id is < 1 or > SavePs1.InventarioItens) throw new InvalidDataException($"o item {id} não existe no PS1 (1 a {SavePs1.InventarioItens})");
                    BinaryPrimitives.WriteUInt16LittleEndian(inv[(8 + (id - 1) * 2)..], Math.Min(qtd, (ushort)9999));
                }
                BinaryPrimitives.WriteUInt32LittleEndian(inv[72..], SomaInventarioPs1(d));
            }
            novos.Add(f with { Data = d });
            achou = true;
        }
        if (!achou) throw new InvalidDataException($"o save {s.Arquivo} não está no cartão");
        return MemoryCardFormat.BuildCardImage(novos);
    }

    public static byte[] ApagarPs1(byte[] cartao, string arquivo)
    {
        var (_, arquivos) = MemoryCardFormat.Validate(cartao);
        return MemoryCardFormat.BuildCardImage(arquivos.Where(f => f.FileName != arquivo));
    }

    // ------------------------------------------------------------------ PS2

    public const string SaveBin = "SAVE.BIN", InventBin = "INVENT.BIN", Icn = "JOGO.ICN";

    /// <summary>O inventário padrão (INVENT.BIN, dentro do cabeçalho "PS2S" do cartao.c): "PS2I", a versão 1, quantos e os pares (id, quantidade).</summary>
    public static byte[] InventarioBytes(IReadOnlyList<(ushort Id, ushort Qtd)> itens)
    {
        var b = new byte[12 + itens.Count * 4];
        "PS2I"u8.CopyTo(b);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), (uint)itens.Count);
        for (int i = 0; i < itens.Count; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(12 + i * 4), itens[i].Id);
            BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(14 + i * 4), itens[i].Qtd);
        }
        return b;
    }

    public static List<(ushort Id, ushort Qtd)> InventarioDe(byte[] d)
    {
        if (d.Length < 12 || d[0] != 'P' || d[1] != 'S' || d[2] != '2' || d[3] != 'I' || BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(4)) != 1)
            throw new InvalidDataException("não é um INVENT.BIN da versão 1");
        int n = (int)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(8));
        if (n < 0 || 12 + (long)n * 4 > d.Length) throw new InvalidDataException("o INVENT.BIN está cortado");
        var r = new List<(ushort, ushort)>(n);
        for (int i = 0; i < n; i++) r.Add((BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(12 + i * 4)), BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(14 + i * 4))));
        return r;
    }

    public static List<SavePs2> ListarPs2(Ps2Cartao c)
    {
        var r = new List<SavePs2>();
        foreach (Ps2CartaoEntrada p in c.Listar("/").Where(e => e.Pasta && e.Nome is not ("." or "..")))
        {
            string pasta = "/" + p.Nome;
            var arquivos = c.Listar(pasta).Where(e => !e.Pasta).ToList();
            string? texto = null;
            bool soma = true;
            if (arquivos.Any(a => a.Nome == SaveBin))
            {
                try
                {
                    texto = Encoding.UTF8.GetString(Ps2Cartao.DadosDoSave(c.Ler(pasta + "/" + SaveBin)));
                }
                catch (InvalidDataException)
                {
                    soma = false;
                }
            }
            var inv = new List<(ushort, ushort)>();
            if (arquivos.Any(a => a.Nome == InventBin))
            {
                try
                {
                    inv = InventarioDe(Ps2Cartao.DadosDoSave(c.Ler(pasta + "/" + InventBin)));
                }
                catch (InvalidDataException)
                {
                    soma = false;
                }
            }
            uint[] icone = [];
            if (arquivos.Any(a => a.Nome == Icn))
            {
                byte[] icn = c.Ler(pasta + "/" + Icn);
                int t = Ps2Icone.Textura * Ps2Icone.Textura * 2;
                if (icn.Length >= t)
                {
                    icone = new uint[Ps2Icone.Textura * Ps2Icone.Textura];
                    for (int i = 0; i < icone.Length; i++)
                    {
                        ushort v = BinaryPrimitives.ReadUInt16LittleEndian(icn.AsSpan(icn.Length - t + i * 2));
                        icone[i] = ((uint)(v & 31) << 3) | ((uint)((v >> 5) & 31) << 11) | ((uint)((v >> 10) & 31) << 19) | 0xFF000000u;
                    }
                }
            }
            r.Add(new SavePs2 { Pasta = pasta, Arquivos = arquivos, Texto = texto, SomaOk = soma, Inventario = inv, Icone = icone });
        }
        return r;
    }

    /// <summary>Grava o texto e o inventário de volta (cada um com o cabeçalho "PS2S" e a soma FNV-1a recalculada).</summary>
    public static void GravarPs2(Ps2Cartao c, SavePs2 s)
    {
        if (s.Texto != null) c.Gravar(s.Pasta + "/" + SaveBin, Ps2Cartao.SaveDaEngine(Encoding.UTF8.GetBytes(s.Texto)));
        if (s.Inventario.Count > 0 || c.Existe(s.Pasta + "/" + InventBin))
            c.Gravar(s.Pasta + "/" + InventBin, Ps2Cartao.SaveDaEngine(InventarioBytes(s.Inventario)));
    }

    /// <summary>Apaga a pasta do save inteira (os arquivos e a pasta).</summary>
    public static void ApagarPs2(Ps2Cartao c, string pasta) => c.Apagar(pasta);
}
