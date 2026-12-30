using System.Diagnostics;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// Os manuais em PDF da engine de PS2 (docs/ps2/manuais): o Studio do PS2 os lista na aba "📄 Manuais" e os abre no
/// leitor de PDF que o Windows usa para .pdf (o arquivo de verdade, não o código nem um editor).
/// </summary>
public static class Ps2Manuais
{
    public const string PastaRelativa = "docs/ps2/manuais";

    public static string Pasta(string repoRoot) => Path.Combine(repoRoot, "docs", "ps2", "manuais");

    /// <summary>Os PDFs da pasta (workspace ou diretório Lite), em ordem de nome.</summary>
    public static IReadOnlyList<string> Listar(string repoRoot)
    {
        var achados = new List<string>();
        foreach (string dir in new[]
        {
            string.IsNullOrWhiteSpace(repoRoot) ? "" : Pasta(repoRoot),
            Path.Combine(AppContext.BaseDirectory, "docs", "manuais"),
            Path.Combine(AppContext.BaseDirectory, "docs", "ps2", "manuais"),
        })
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) continue;
            foreach (string f in Directory.EnumerateFiles(dir, "*.pdf", SearchOption.TopDirectoryOnly))
            {
                string full = Path.GetFullPath(f);
                if (!achados.Contains(full, StringComparer.OrdinalIgnoreCase))
                    achados.Add(full);
            }
        }
        achados.Sort(StringComparer.OrdinalIgnoreCase);
        return achados;
    }

    /// <summary>O nome que a aba mostra: o do arquivo, sem a extensão e com espaços no lugar dos "_".</summary>
    public static string Titulo(string arquivo) => Path.GetFileNameWithoutExtension(arquivo).Replace('_', ' ');

    /// <summary>
    /// Como abrir o PDF: pelo programa que o sistema associa a .pdf (UseShellExecute). Recusa o que não é um .pdf que
    /// existe (a aba só passa arquivos da lista, mas a CLI pode passar qualquer caminho).
    /// </summary>
    public static ProcessStartInfo ComoAbrir(string arquivo)
    {
        if (!string.Equals(Path.GetExtension(arquivo), ".pdf", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"não é um PDF: {arquivo}", nameof(arquivo));
        if (!File.Exists(arquivo)) throw new FileNotFoundException("o manual não existe", arquivo);
        string completo = Path.GetFullPath(arquivo);
        if (OperatingSystem.IsWindows()) return new ProcessStartInfo(completo) { UseShellExecute = true };
        // Linux/macOS: o abridor padrão do sistema (xdg-open no Debian/Ubuntu), sem o shell do Windows
        string abridor = OperatingSystem.IsMacOS() ? "open" : Ps1Engine.Core.Common.SistemaOperacional.EncontrarExecutavelNoPath("xdg-open") ?? "xdg-open";
        var psi = new ProcessStartInfo(abridor) { UseShellExecute = false };
        psi.ArgumentList.Add(completo);
        return psi;
    }
}
