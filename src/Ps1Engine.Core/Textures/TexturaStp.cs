using System.Buffers.Binary;

namespace Ps1Engine.Core.Textures;

/// <summary>
/// DT-421: o bit STP (o 15) das texturas dos objetos misturados. Num polígono com textura e com a mistura ligada, a GPU
/// só mistura os texels com o STP; os sem ele saem opacos (psx-spx, "GPU Texture"). O build do mundo anota as
/// texturas dos objetos com mistura (<c>cache/texturas_stp.txt</c>) e a etapa do CD liga o bit na cópia que vai para o
/// disco: na paleta (TIM de 4 e 8 bits) ou nos texels (15 bits), menos na cor 0x0000, que continua transparente. Nos
/// polígonos opacos o bit não muda nada, então a mesma textura serve aos dois. O arquivo da biblioteca não muda.
/// </summary>
public static class TexturaStp
{
    public const string Arquivo = "texturas_stp.txt";

    private static string Caminho(string projectDir) => Path.Combine(projectDir, "cache", Arquivo);

    /// <summary>Grava a lista (os nomes da biblioteca, um por linha); vazia, o arquivo sai.</summary>
    public static void GravarLista(string projectDir, IEnumerable<string> nomes)
    {
        string p = Caminho(projectDir);
        var lista = nomes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (lista.Count == 0)
        {
            if (File.Exists(p)) File.Delete(p);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, string.Join("\n", lista) + "\n");
    }

    /// <summary>Os nomes do CD (base 8.3, maiúsculas: <c>TEX_VIDR</c>) das texturas da lista.</summary>
    public static HashSet<string> LerLista(string projectDir)
    {
        string p = Caminho(projectDir);
        if (!File.Exists(p)) return [];
        return [.. File.ReadAllLines(p).Where(l => l.Trim().Length > 0).Select(l => Assets.AssetCdStager.ToIsoBase("tex_" + l.Trim()))];
    }

    /// <summary>A TIM com o bit STP ligado nas cores (menos a 0x0000); a TIM que não lê volta como veio.</summary>
    public static byte[] LigarStp(byte[] tim)
    {
        ArgumentNullException.ThrowIfNull(tim);
        if (tim.Length < 8 || BinaryPrimitives.ReadUInt32LittleEndian(tim) != 0x10) return tim;
        byte[] r = (byte[])tim.Clone();
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(r.AsSpan(4));
        int o = 8;
        bool clut = (flags & 8) != 0;
        if (clut)
        {
            if (o + 12 > r.Length) return tim;
            int len = (int)BinaryPrimitives.ReadUInt32LittleEndian(r.AsSpan(o));
            if (len < 12 || o + len > r.Length) return tim;
            Ligar(r.AsSpan(o + 12, len - 12));
            return r;
        }
        if ((flags & 7) != 2 || o + 12 > r.Length) return tim; // 15 bits direto: os texels
        int ilen = (int)BinaryPrimitives.ReadUInt32LittleEndian(r.AsSpan(o));
        if (ilen < 12 || o + ilen > r.Length) return tim;
        Ligar(r.AsSpan(o + 12, ilen - 12));
        return r;
    }

    private static void Ligar(Span<byte> cores)
    {
        for (int i = 0; i + 1 < cores.Length; i += 2)
        {
            ushort c = BinaryPrimitives.ReadUInt16LittleEndian(cores[i..]);
            if (c != 0) BinaryPrimitives.WriteUInt16LittleEndian(cores[i..], (ushort)(c | 0x8000));
        }
    }
}
