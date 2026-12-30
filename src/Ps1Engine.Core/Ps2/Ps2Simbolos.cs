using System.Globalization;
using Ps1Engine.Core.Build;

namespace Ps1Engine.Core.Ps2;

/// <summary>Uma variável do jogo: o nome, o endereço na RAM do EE, o tamanho em bytes e se é de leitura só.</summary>
public sealed record Ps2Simbolo(string Nome, uint Endereco, uint Tamanho, bool SoLeitura);

/// <summary>
/// As variáveis globais do jogo (07/11/2026, para o 🐞 Depurador do EE): lidas pelo <c>nm</c> do ps2dev no
/// <c>build/jogo_simbolos.elf</c>, a cópia com os nomes que o Makefile guarda antes do strip. Só os dados (D/d: com valor
/// inicial; B/b: zerados; R/r: de leitura só), com o tamanho.
/// </summary>
public static class Ps2Simbolos
{
    public const string ArquivoElf = "jogo_simbolos.elf";

    public static string Nm(Ps2Ferramentas f) => Path.Combine(Path.GetDirectoryName(f.GccEe)!, OperatingSystem.IsWindows() ? "mips64r5900el-ps2-elf-nm.exe" : "mips64r5900el-ps2-elf-nm");

    public static string ElfDoProjeto(string projectDir) => Path.Combine(projectDir, "build", ArquivoElf);

    /// <summary>Lê as variáveis (vazia + o motivo quando não dá: sem o ELF com os nomes ou sem o nm).</summary>
    public static (List<Ps2Simbolo> Simbolos, string? Problema) Ler(Ps2Ferramentas f, string elf)
    {
        if (!File.Exists(elf)) return ([], $"falta o {Path.GetFileName(elf)}: compile o jogo de novo (o build guarda a cópia com os nomes)");
        string nm = Nm(f);
        if (!File.Exists(nm)) return ([], "falta o nm do ps2dev (" + nm + ")");
        ProcessResult r = ProcessRunner.Run(nm, ["-S", "--defined-only", elf], null, TimeSpan.FromSeconds(30));
        if (!r.Succeeded) return ([], "o nm não leu o ELF: " + (r.StartError ?? r.CombinedOutput.Trim()));
        return (Interpretar(r.StdOut), null);
    }

    /// <summary>A saída do <c>nm -S</c>: "endereço tamanho tipo nome" (os sem tamanho ficam de fora).</summary>
    public static List<Ps2Simbolo> Interpretar(string saida)
    {
        var lista = new List<Ps2Simbolo>();
        foreach (string linha in saida.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] p = linha.Split(' ', 4, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length != 4 || p[2].Length != 1 || "DdBbRr".IndexOf(p[2][0], StringComparison.Ordinal) < 0) continue;
            if (!uint.TryParse(p[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint end) ||
                !uint.TryParse(p[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint tam) || tam == 0) continue;
            lista.Add(new Ps2Simbolo(p[3], end, tam, p[2] is "R" or "r"));
        }
        lista.Sort((a, b) => string.CompareOrdinal(a.Nome, b.Nome));
        return lista;
    }

    /// <summary>O valor lido mostrado como o tamanho pede: 1, 2 ou 4 bytes como número (e o float, nos 4), o resto em hexa.</summary>
    public static string Mostrar(byte[] b)
    {
        string hexa = Convert.ToHexString(b);
        return b.Length switch
        {
            1 => string.Create(CultureInfo.InvariantCulture, $"{b[0]} (0x{hexa})"),
            2 => string.Create(CultureInfo.InvariantCulture, $"{BitConverter.ToInt16(b)} (0x{BitConverter.ToUInt16(b):X4})"),
            4 => string.Create(CultureInfo.InvariantCulture, $"{BitConverter.ToInt32(b)} (0x{BitConverter.ToUInt32(b):X8}, float {BitConverter.ToSingle(b):0.####})"),
            _ => hexa,
        };
    }
}
