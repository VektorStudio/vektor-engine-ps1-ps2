using System.Text;

namespace Ps1Engine.Core.Ps2;

/// <summary>O resultado de montar a pasta do jogo para a aba Apps do OPL.</summary>
public sealed record Ps2PastaOpl(string Raiz, string Pasta, string Elf, int Arquivos, long Bytes, List<string> Avisos);

/// <summary>
/// O jogo pela aba Apps do Open PS2 Loader (item 55, E6): a pasta <c>APPS/&lt;NOME&gt;/</c> com o <c>JOGO.ELF</c> do build
/// do disco (o mesmo da ISO), o <c>title.cfg</c> que o OPL lê (<c>title=</c> o nome que aparece na lista e <c>boot=</c> o
/// ELF) e os mesmos arquivos que a ISO leva (<see cref="Ps2Iso.ArquivosDoJogo"/>), com os mesmos nomes. No console, a
/// pasta <c>APPS</c> vai para a raiz do pendrive (FAT32) ou do HDD do OPL; o jogo acha os arquivos pela pasta do argv[0]
/// (<c>engines/ps2/modelo3d/src/disco.h</c>).
/// </summary>
public static class Ps2Opl
{
    public const string ArquivoTitulo = "title.cfg";

    /// <summary>O nome da pasta dentro de APPS: as letras e os números do nome do projeto, em maiúsculas (até 32).</summary>
    public static string NomePasta(string nome)
    {
        var sb = new StringBuilder();
        foreach (char c in nome.Normalize(NormalizationForm.FormD))
        {
            if (char.IsAsciiLetterOrDigit(c)) sb.Append(char.ToUpperInvariant(c));
            else if ((c == ' ' || c == '_' || c == '-') && sb.Length > 0 && sb[^1] != '_') sb.Append('_');
            if (sb.Length >= 32) break;
        }
        string s = sb.ToString().Trim('_');
        return s.Length > 0 ? s : "JOGO";
    }

    /// <summary>O texto do title.cfg (o nome do jogo como o OPL mostra e o ELF que ele abre).</summary>
    public static string Titulo(string nome) => $"title={nome.Replace('\n', ' ').Replace('\r', ' ').Trim()}\nboot={Ps2Iso.NomeElf}\n";

    /// <summary>
    /// Monta <paramref name="saida"/>/APPS/&lt;NOME&gt;/ (por padrão em <c>build/opl</c>) com o ELF já compilado do build do
    /// disco. A pasta do jogo é apagada e refeita.
    /// </summary>
    public static Ps2PastaOpl Gerar(string projectDir, string elf, string? saida = null, string? titulo = null)
    {
        var avisos = new List<string>();
        Ps2ProjetoInfo? info = Ps2Projeto.Info(projectDir);
        string nome = string.IsNullOrWhiteSpace(info?.Nome) ? Path.GetFileName(Path.TrimEndingDirectorySeparator(projectDir)) : info!.Nome;
        if (!string.IsNullOrWhiteSpace(titulo)) nome = titulo; // (a versão de teste: "Ponto Morto (TESTE)" em APPS/PONTO_MORTO_TESTE)
        string raiz = Path.GetFullPath(saida ?? Path.Combine(projectDir, "build", "opl"));
        string pasta = Path.Combine(raiz, "APPS", NomePasta(nome));
        if (Directory.Exists(pasta)) Directory.Delete(pasta, true);
        Directory.CreateDirectory(pasta);
        string destinoElf = Path.Combine(pasta, Ps2Iso.NomeElf);
        File.Copy(elf, destinoElf, true);
        File.WriteAllText(Path.Combine(pasta, ArquivoTitulo), Titulo(nome), new UTF8Encoding(false));
        long bytes = new FileInfo(destinoElf).Length;
        Dictionary<string, byte[]> arquivos = Ps2Iso.ArquivosDoJogo(projectDir);
        foreach (var (caminho, dados) in arquivos)
        {
            string f = Path.Combine(pasta, caminho.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(f)!);
            File.WriteAllBytes(f, dados);
            bytes += dados.Length;
        }
        if (!arquivos.ContainsKey("ASSETS/" + Ps2Projeto.ArquivoPacote))
            avisos.Add("Sem o ASSETS/PACOTE.BIN: compile o build do disco antes (ps1cli ps2 opl compila).");
        if (bytes > 4L * 1024 * 1024 * 1024 - 1)
            avisos.Add("A pasta passa de 4 GB: um arquivo assim não cabe no FAT32 do pendrive.");
        return new Ps2PastaOpl(raiz, pasta, destinoElf, arquivos.Count + 2, bytes, avisos);
    }
}
