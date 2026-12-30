using System.Diagnostics;
using System.Text;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// A recarga pela rede de uma textura e do microprograma da VU1 (DT-103, 4.3 do documento mestre), com o jogo rodando pelo
/// ps2link (o <c>host:</c> é a pasta <c>build</c> do projeto): o Studio grava os arquivos e, no console, L3 + R3 troca
/// (junto com o script).
/// <list type="bullet">
/// <item><b>A textura</b> (<c>build/texN.bin</c>, N = a ordem do objeto no jogo, a mesma do <c>modelos_ia.c</c> e do
/// PACOTE.BIN): os mesmos blocos do objeto no PACOTE.BIN v2 (os índices e a paleta, cada um completado até 16 bytes), com um
/// cabeçalho de 64 bytes: "PS2T", 1, N, o lado, os bits (4 ou 8), os bytes dos índices, as cores da paleta, o FNV-1a dos
/// bytes de 64 em diante e o nome do objeto (32 bytes, em 32). Os índices vão na ordem comum (sem o arranjo do GS): a
/// transferência do GS arruma. A engine só aceita se o lado e os bits forem os da textura que está na VRAM (sobe por cima
/// da mesma área).</item>
/// <item><b>O microprograma</b> (<c>build/vu1.bin</c>): o <c>src/vu1.vsm</c> do projeto montado pelo dvp-as do ps2dev e só
/// a seção do código (<c>.vutext</c>). Começa com a tabela de entradas ("VUT1", o número de entradas e o endereço de cada uma
/// em instruções de 64 bits): a engine lê a tabela do arquivo novo, então o código pode mudar de lugar.</item>
/// </list>
/// </summary>
public static class Ps2Recarga
{
    /// <summary>A palavra do começo do microprograma ("VUT1") e o número de entradas da engine (o VU1_ENTRADAS do vu1.h).</summary>
    public const uint MagicaVu1 = 0x31545556;
    public const int EntradasVu1 = 19; // (DT-300, 21/10: a 18ª é a SkinRecorte; I2, 28/11: a 19ª é a Skin4Luz, o VU1_ENTRADAS do vu1.h)
    /// <summary>A memória de instruções da VU1: 16 KB.</summary>
    public const int MaxBytesVu1 = 16384;

    /// <summary>Os bytes do <c>texN.bin</c> (ver a classe).</summary>
    public static byte[] TexturaAvulsa(Ps2Projeto.Ps2Textura tx, int ordem, string nome)
    {
        using var corpo = new MemoryStream();
        using (var w = new BinaryWriter(corpo, Encoding.ASCII, true))
        {
            w.Write(tx.Indices);
            while (corpo.Position % 16 != 0) w.Write((byte)0);
            foreach (uint k in tx.Clut) w.Write(k);
            while (corpo.Position % 16 != 0) w.Write((byte)0);
        }
        byte[] dados = corpo.ToArray();
        using var ms = new MemoryStream();
        using var o = new BinaryWriter(ms);
        o.Write("PS2T"u8.ToArray());
        o.Write(1);
        o.Write(ordem);
        o.Write(tx.Lado);
        o.Write(tx.Bits);
        o.Write(tx.Indices.Length);
        o.Write(tx.Clut.Length);
        o.Write(Ps2Projeto.Fnv1a(dados));
        var n = new byte[32];
        string limpo = new([.. nome.Where(c => c is >= ' ' and <= '~')]);
        Encoding.ASCII.GetBytes(limpo[..Math.Min(31, limpo.Length)]).CopyTo(n, 0);
        o.Write(n);
        o.Write(dados);
        o.Flush();
        return ms.ToArray();
    }

    /// <summary>Grava <c>build/texN.bin</c> do objeto <paramref name="nome"/> do projeto (a textura que o build põe no
    /// jogo). Devolve o caminho, ou nulo com o motivo em <paramref name="problemas"/>.</summary>
    public static string? GravarTextura(string projectDir, string nome, List<string> problemas)
    {
        List<Ps2Projeto.Ps2ModeloColetado> modelos = Ps2Projeto.ColetarModelos(projectDir, []);
        int ordem = modelos.FindIndex(m => string.Equals(m.Nome, nome, StringComparison.Ordinal));
        if (ordem < 0)
        {
            problemas.Add($"o objeto \"{nome}\" não está no jogo (os objetos: {string.Join(", ", modelos.Select(m => m.Nome))})");
            return null;
        }
        if (modelos[ordem].Textura is not { } tx || modelos[ordem].Malha.St == null)
        {
            problemas.Add($"o objeto \"{nome}\" não tem textura");
            return null;
        }
        string pasta = Path.Combine(projectDir, "build");
        Directory.CreateDirectory(pasta);
        string arq = Path.Combine(pasta, $"tex{ordem}.bin");
        File.WriteAllBytes(arq, TexturaAvulsa(tx, ordem, nome));
        return arq;
    }

    /// <summary>A tabela de entradas de um microprograma (os endereços em instruções de 64 bits), ou nulo se ele não começa
    /// com "VUT1", não tem <see cref="EntradasVu1"/> entradas, passa de 16 KB ou alguma entrada cai fora do código.</summary>
    public static int[]? TabelaVu1(byte[] bin)
    {
        int tabela = (8 + 4 * EntradasVu1 + 7) / 8;
        if (bin.Length < 8 + 4 * EntradasVu1 || bin.Length > MaxBytesVu1 || bin.Length % 8 != 0) return null;
        if (BitConverter.ToUInt32(bin, 0) != MagicaVu1 || BitConverter.ToInt32(bin, 4) != EntradasVu1) return null;
        var e = new int[EntradasVu1];
        for (int k = 0; k < EntradasVu1; k++)
        {
            e[k] = BitConverter.ToInt32(bin, 8 + 4 * k);
            if (e[k] < tabela || e[k] >= bin.Length / 8) return null;
        }
        return e;
    }

    /// <summary>F4: a marca que o jogo de teste olha a cada 2 s (<c>host:recarga.marca</c>, na pasta do ELF).</summary>
    public const string ArquivoMarca = "recarga.marca";

    /// <summary>
    /// F4 (28/11/2026): a assinatura do que a recarga leva (os <c>scripts/*.lua</c> e os <c>.json</c> da raiz do projeto, que
    /// viram o Lua da cena, dos spawns e das fichas): o nome, o tamanho e a hora de cada um. Muda quando um deles muda.
    /// </summary>
    public static string Assinatura(string projectDir)
    {
        var sb = new StringBuilder();
        IEnumerable<string> arqs = Directory.Exists(Path.Combine(projectDir, "scripts"))
            ? Directory.GetFiles(Path.Combine(projectDir, "scripts"), "*.lua", SearchOption.AllDirectories) : [];
        foreach (string a in arqs.Concat(Directory.GetFiles(projectDir, "*.json")).Order(StringComparer.Ordinal))
        {
            var fi = new FileInfo(a);
            sb.Append(Path.GetRelativePath(projectDir, a)).Append('|').Append(fi.Length).Append('|').Append(fi.LastWriteTimeUtc.Ticks).Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>Grava o script inteiro do build em <c>build/jogo.lua</c> e soma 1 no número da marca; devolve o número novo.</summary>
    public static int GravarEMarcar(string projectDir, List<string> avisos)
    {
        string pasta = Path.Combine(projectDir, "build");
        Directory.CreateDirectory(pasta);
        File.WriteAllBytes(Path.Combine(pasta, "jogo.lua"), Ps2Projeto.ScriptCompleto(projectDir, avisos));
        string marca = Path.Combine(pasta, ArquivoMarca);
        int n = File.Exists(marca) && int.TryParse(File.ReadAllText(marca).Trim(), out int v) ? v + 1 : 1;
        File.WriteAllText(marca, n.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return n;
    }

    /// <summary>Monta o <c>src/vu1.vsm</c> do projeto (o dvp-as do ps2dev) e grava <c>build/vu1.bin</c> só com o código
    /// (o objcopy da seção <c>.vutext</c>). Devolve o caminho, ou nulo com o motivo.</summary>
    public static string? GravarMicroprograma(Ps2Ferramentas f, string projectDir, List<string> problemas)
    {
        string vsm = Path.Combine(projectDir, "src", "vu1.vsm");
        string asm = Path.Combine(f.Ps2Dev, "dvp", "bin", Ps2Ferramentas.Exe("dvp-as"));
        string objcopy = Path.Combine(f.Ps2Dev, "ee", "bin", Ps2Ferramentas.Exe("mips64r5900el-ps2-elf-objcopy"));
        if (!File.Exists(vsm))
        {
            problemas.Add($"o projeto não tem {vsm}");
            return null;
        }
        if (!File.Exists(asm) || !File.Exists(objcopy))
        {
            problemas.Add("falta o ps2dev (o dvp-as e o objcopy): rode sh tools/ps2_setup/instalar.sh");
            return null;
        }
        string pasta = Path.Combine(projectDir, "build");
        Directory.CreateDirectory(pasta);
        string obj = Path.Combine(pasta, "vu1_recarga.o"), bin = Path.Combine(pasta, "vu1.bin");
        if (!Rodar(asm, [vsm, "-o", obj], f, out string saida))
        {
            problemas.Add("o dvp-as recusou o vu1.vsm: " + saida.Trim());
            return null;
        }
        if (!Rodar(objcopy, ["-O", "binary", "-j", ".vutext", obj, bin], f, out saida))
        {
            problemas.Add("o objcopy falhou: " + saida.Trim());
            return null;
        }
        File.Delete(obj);
        if (TabelaVu1(File.ReadAllBytes(bin)) == null)
        {
            problemas.Add($"o vu1.bin não começa com a tabela de entradas da engine (\"VUT1\" e {EntradasVu1} entradas dentro do código, até 16 KB)");
            return null;
        }
        return bin;
    }

    private static bool Rodar(string exe, string[] args, Ps2Ferramentas f, out string saida)
    {
        var psi = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string a in args) psi.ArgumentList.Add(a);
        foreach (var (k, v) in f.Ambiente()) psi.Environment[k] = v;
        using Process p = Process.Start(psi)!;
        string o = p.StandardOutput.ReadToEnd(), e = p.StandardError.ReadToEnd();
        p.WaitForExit(60000);
        saida = o + e;
        return p.ExitCode == 0;
    }
}
