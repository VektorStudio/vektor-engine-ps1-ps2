using System.ComponentModel;
using System.Diagnostics;

namespace Ps1Engine.Core.Common;

/// <summary>
/// Camada de sistema operacional do Studio (Windows e Linux/Debian): abrir pastas, arquivos e endereços no programa
/// padrão, mostrar um arquivo no gerenciador de arquivos, achar um programa no PATH e montar o terminal certo. Antes cada
/// tela chamava o <c>explorer.exe</c> ou o <c>UseShellExecute</c> do Windows direto e quebrava no Linux.
/// </summary>
public static class SistemaOperacional
{
    /// <summary>O primeiro dos <paramref name="nomes"/> que existe numa pasta do PATH (vazio se nenhum).</summary>
    public static string? EncontrarExecutavelNoPath(params string[] nomes)
    {
        ArgumentNullException.ThrowIfNull(nomes);
        string[] pastas = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        foreach (string nome in nomes)
        {
            if (string.IsNullOrWhiteSpace(nome)) continue;
            foreach (string pasta in pastas)
            {
                string limpa = pasta.Trim('"');
                if (limpa.Length == 0) continue;
                string candidato = Path.Combine(limpa, nome);
                if (File.Exists(candidato)) return candidato;
                if (OperatingSystem.IsWindows() && File.Exists(candidato + ".exe")) return candidato + ".exe";
            }
        }
        return null;
    }

    /// <summary>
    /// Abre a pasta, o arquivo ou o endereço no programa padrão do sistema: o Windows pelo shell, o Linux pelo
    /// <c>xdg-open</c> (ou <c>gio open</c>) e o macOS pelo <c>open</c>. Nunca engole o erro: devolve o motivo em <paramref name="erro"/>.
    /// </summary>
    public static bool AbrirNoSistema(string caminhoOuUrl, out string? erro)
    {
        erro = null;
        if (string.IsNullOrWhiteSpace(caminhoOuUrl))
        {
            erro = "Nada para abrir (caminho vazio).";
            return false;
        }
        try
        {
            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo(caminhoOuUrl) { UseShellExecute = true });
                return true;
            }
            string? programa = OperatingSystem.IsMacOS()
                ? EncontrarExecutavelNoPath("open")
                : EncontrarExecutavelNoPath("xdg-open", "gio", "gnome-open", "kde-open");
            if (programa == null)
            {
                erro = "Nenhum abridor de arquivos encontrado. No Debian/Ubuntu: sudo apt install xdg-utils";
                return false;
            }
            var psi = new ProcessStartInfo(programa) { UseShellExecute = false, CreateNoWindow = true };
            if (Path.GetFileName(programa) == "gio") psi.ArgumentList.Add("open");
            psi.ArgumentList.Add(caminhoOuUrl);
            Process.Start(psi);
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or PlatformNotSupportedException)
        {
            erro = $"Não foi possível abrir \"{caminhoOuUrl}\": {ex.Message}";
            return false;
        }
    }

    /// <summary>
    /// O mesmo que <see cref="AbrirNoSistema"/>, mas falha com <see cref="Win32Exception"/> (o erro que os pontos de chamada
    /// do Studio já tratam e mostram na barra de status).
    /// </summary>
    public static void AbrirOuLancar(string caminhoOuUrl)
    {
        if (!AbrirNoSistema(caminhoOuUrl, out string? erro))
            throw new Win32Exception(erro ?? "Não foi possível abrir o caminho.");
    }

    /// <summary>Mostra o arquivo (selecionado) ou a pasta no gerenciador de arquivos do sistema.</summary>
    public static bool RevelarNoGerenciador(string caminho, out string? erro)
    {
        erro = null;
        if (string.IsNullOrWhiteSpace(caminho))
        {
            erro = "Nada para mostrar (caminho vazio).";
            return false;
        }
        bool ehArquivo = File.Exists(caminho);
        if (!ehArquivo && !Directory.Exists(caminho))
        {
            erro = $"O caminho não existe: {caminho}";
            return false;
        }
        string completo = Path.GetFullPath(caminho);
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var psi = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
                if (ehArquivo) psi.ArgumentList.Add("/select," + completo);
                else psi.ArgumentList.Add(completo);
                Process.Start(psi);
                return true;
            }
            if (ehArquivo && !OperatingSystem.IsMacOS())
            {
                foreach (string gerenciador in new[] { "nautilus", "dolphin", "nemo", "caja" })
                {
                    string? exe = EncontrarExecutavelNoPath(gerenciador);
                    if (exe == null) continue;
                    var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
                    psi.ArgumentList.Add("--select");
                    psi.ArgumentList.Add(completo);
                    Process.Start(psi);
                    return true;
                }
            }
            return AbrirNoSistema(ehArquivo ? Path.GetDirectoryName(completo) ?? completo : completo, out erro);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or PlatformNotSupportedException)
        {
            erro = $"Não foi possível mostrar \"{caminho}\": {ex.Message}";
            return false;
        }
    }

    /// <summary>
    /// O programa e os argumentos que abrem um terminal rodando <paramref name="comando"/> no Linux
    /// (x-terminal-emulator, gnome-terminal, konsole, xfce4-terminal ou xterm). Vazio se não há terminal.
    /// </summary>
    public static string[] ArgumentosTerminalLinux(string comando)
    {
        ArgumentNullException.ThrowIfNull(comando);
        string? exe = EncontrarExecutavelNoPath("x-terminal-emulator");
        if (exe != null) return [exe, "-e", "sh", "-c", comando];
        exe = EncontrarExecutavelNoPath("gnome-terminal");
        if (exe != null) return [exe, "--", "sh", "-c", comando];
        exe = EncontrarExecutavelNoPath("konsole");
        if (exe != null) return [exe, "-e", "sh", "-c", comando];
        exe = EncontrarExecutavelNoPath("xfce4-terminal");
        if (exe != null) return [exe, "-x", "sh", "-c", comando];
        exe = EncontrarExecutavelNoPath("xterm");
        if (exe != null) return [exe, "-e", "sh", "-c", comando];
        return [];
    }
}
