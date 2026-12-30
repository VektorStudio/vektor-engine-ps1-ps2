using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Ps1Engine.Core.Ps2;

/// <summary>O cabeçalho de uma fita do PS2 (o FITA.BIN do fita.c): as entradas, os quadros, o quadro do fim e o resumo.</summary>
public sealed record Ps2FitaInfo(int Entradas, int Quadros, int QuadroFinal, uint Resumo)
{
    public double Segundos => Quadros / 60.0;
}

/// <summary>O que a repetição deu: se o estado no fim bateu com o gravado, e as linhas do registro.</summary>
public sealed record Ps2FitaRepeticao(bool Ok, string Detalhe, List<string> Linhas);

/// <summary>
/// Gravar e repetir uma partida no PS2 (item 49k; o jogo é o fita.c da engine), pelo Play!:
/// <list type="bullet">
/// <item><see cref="Gravar"/>: compila com <c>FITA=gravar</c> e abre o Play!; a pessoa joga e, para parar, segura Select +
/// Start por 2 s (ou o jogo chama ps2.fita_parar()). O jogo grava o host:FITA.BIN, que vai para
/// <c>fitas/partida_AAAAMMDD_HHMMSS.fita2</c> do projeto;</item>
/// <item><see cref="Repetir"/>: põe a fita no host:, compila com <c>FITA=repetir</c>, roda no Play! até o REPLAYTEST (o
/// estado no fim igual ao gravado) e devolve o resultado.</item>
/// </list>
/// A fita guarda o controle de cada quadro (os botões, os eixos, as pressões e os botões dos 4 lutadores, item 55); o jogo tem de ser o mesmo build e partir do
/// mesmo ponto (a fita sempre começa no primeiro quadro do jogo).
/// </summary>
public static class Ps2Fita
{
    public const string Pasta = "fitas";
    public const string Extensao = ".fita2";
    public const string ArquivoHost = "FITA.BIN";
    /// <summary>A versão 2 (item 55, E3: 32 bytes por entrada, com os botões dos 4 lutadores) e a 1 (24 bytes).</summary>
    private const string Magica = "PS2FITA2", MagicaV1 = "PS2FITA1";

    /// <summary>Os bytes de cada entrada da fita: 32 na versão 2 (o controle e os 4 lutadores), 24 na 1; 0 = não é fita.</summary>
    public static int BytesPorEntrada(byte[] d) => d.Length < 24 ? 0 : Encoding.ASCII.GetString(d, 0, 8) switch { Magica => 32, MagicaV1 => 24, _ => 0 };

    /// <summary>O cabeçalho da fita, ou null se não é uma fita do PS2 (ou está estragada).</summary>
    public static Ps2FitaInfo? Ler(byte[] d)
    {
        int tam = BytesPorEntrada(d);
        if (tam == 0) return null;
        int n = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(8)), quadros = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(12));
        if (n < 0 || d.Length < 24 + (long)tam * n) return null;
        long soma = 0;
        for (int i = 0; i < n; i++)
        {
            int rep = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(24 + tam * i));
            if (rep == 0) return null;
            soma += rep;
        }
        if (soma != quadros) return null;
        return new Ps2FitaInfo(n, quadros, BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(16)), BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(20)));
    }

    /// <summary>As fitas do projeto, da mais nova para a mais velha.</summary>
    public static List<string> Listar(string projectDir)
    {
        string d = Path.Combine(projectDir, Pasta);
        return Directory.Exists(d) ? [.. Directory.GetFiles(d, "*" + Extensao).OrderByDescending(File.GetLastWriteTimeUtc)] : [];
    }

    /// <summary>A fita que o jogo gravou no host: vai para fitas/ do projeto. Devolve o caminho, ou null se não tinha fita.</summary>
    public static string? Recolher(string projectDir, string host, DateTime quando)
    {
        string arq = Path.Combine(host, ArquivoHost);
        if (!File.Exists(arq) || Ler(File.ReadAllBytes(arq)) is null) return null;
        string d = Path.Combine(projectDir, Pasta);
        Directory.CreateDirectory(d);
        string destino = Path.Combine(d, "partida_" + quando.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + Extensao);
        File.Move(arq, destino, overwrite: true);
        return destino;
    }

    /// <summary>Compila o build de gravação e abre o Play! (a pessoa joga; a janela fica aberta). Espera até a fita ser
    /// gravada (a linha FITAGRAVOU) ou o tempo acabar, e recolhe a fita para fitas/.</summary>
    public static (string? Fita, List<string> Linhas, string? Problema) Gravar(Ps2Ferramentas f, string projectDir, TimeSpan esperar)
    {
        string host = Ps2Ferramentas.PastaHostPlay();
        Directory.CreateDirectory(host);
        string velho = Path.Combine(host, ArquivoHost);
        if (File.Exists(velho)) File.Delete(velho); // uma fita de outra vez não passa por esta
        Ps2Build b = Ps2Projeto.Compilar(f, projectDir, fita: "gravar");
        if (!b.Ok || b.Elf is null) return (null, b.Log, "O build de gravação falhou: " + string.Join(" | ", b.Problemas));
        Ps2Execucao r = Ps2Projeto.Rodar(f, b.Elf, esperar, ate: "PS2ENGINE:FITAGRAVOU", fechar: false);
        string? fita = Recolher(projectDir, host, DateTime.Now);
        return (fita, r.Linhas, fita is null ? r.Problema ?? "A fita não foi gravada: segure Select + Start por 2 s no jogo para parar e gravar." : null);
    }

    /// <summary>Repete a fita no Play! (sem precisar de ninguém) e confere o estado no fim.</summary>
    public static Ps2FitaRepeticao Repetir(Ps2Ferramentas f, string projectDir, string fita)
    {
        Ps2FitaInfo? info = File.Exists(fita) ? Ler(File.ReadAllBytes(fita)) : null;
        if (info is null) return new Ps2FitaRepeticao(false, $"{Path.GetFileName(fita)} não é uma fita do PS2.", []);
        string host = Ps2Ferramentas.PastaHostPlay();
        Directory.CreateDirectory(host);
        File.Copy(fita, Path.Combine(host, ArquivoHost), overwrite: true);
        Ps2Build b = Ps2Projeto.Compilar(f, projectDir, fita: "repetir");
        if (!b.Ok || b.Elf is null) return new Ps2FitaRepeticao(false, "O build de repetição falhou: " + string.Join(" | ", b.Problemas), b.Log);
        // o tempo da fita (o Play! anda mais devagar que o console) e a folga do boot
        Ps2Execucao r = Ps2Projeto.Rodar(f, b.Elf, TimeSpan.FromSeconds(60 + 3 * info.Segundos), ate: "PS2ENGINE:REPLAYTEST");
        string? linha = r.Linhas.FirstOrDefault(l => l.StartsWith("PS2ENGINE:REPLAYTEST", StringComparison.Ordinal));
        return linha is null
            ? new Ps2FitaRepeticao(false, r.Problema ?? $"O jogo não chegou ao quadro {info.QuadroFinal} da fita.", r.Linhas)
            : new Ps2FitaRepeticao(linha.StartsWith("PS2ENGINE:REPLAYTEST OK", StringComparison.Ordinal), linha["PS2ENGINE:".Length..], r.Linhas);
    }
}
