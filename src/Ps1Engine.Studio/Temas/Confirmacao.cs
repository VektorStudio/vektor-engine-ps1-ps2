using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Ps1Engine.Studio.Temas;

/// <summary>
/// DSU2 (16/11/2026, docs/ANALISE_UX_STUDIO.md): a pergunta antes de uma ação que não volta (apagar uma pasta, um
/// arquivo, uma sala). Uma janela do próprio Studio, no tema, com "Cancelar" como resposta padrão (Esc e fechar a janela
/// também cancelam). Não usa a caixa nativa do Windows, que trava os testes de interface. Os testes trocam
/// <see cref="Perguntar"/> por uma resposta pronta.
/// </summary>
public static class Confirmacao
{
    /// <summary>Pergunta ao usuário: (janela dona, título, texto, texto do botão que confirma) → sim ou não.</summary>
    public static Func<Window?, string, string, string, Task<bool>> Perguntar { get; set; } = MostrarAsync;

    private static async Task<bool> MostrarAsync(Window? dono, string titulo, string texto, string confirmar)
    {
        if (dono == null) return false; // sem janela não há a quem perguntar: na dúvida, não faz
        var janela = new Window
        {
            Title = titulo,
            Width = 480,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            ShowInTaskbar = false,
            Background = Tema.Pincel(Tema.Fundo2),
        };
        bool resposta = false;
        var cancelar = new Button
        {
            Content = "Cancelar",
            Background = Tema.Pincel(Tema.Sup0),
            Foreground = Tema.Pincel(Tema.Texto),
            Padding = new Avalonia.Thickness(14, 8),
            IsCancel = true,
            IsDefault = true,
        };
        cancelar.Click += (_, _) => janela.Close();
        var sim = new Button
        {
            Content = confirmar,
            Background = Tema.Pincel(Tema.Vermelho),
            Foreground = Tema.Pincel(Tema.Fundo0),
            FontWeight = FontWeight.SemiBold,
            Padding = new Avalonia.Thickness(14, 8),
        };
        sim.Click += (_, _) =>
        {
            resposta = true;
            janela.Close();
        };
        var botoes = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        botoes.Children.Add(cancelar);
        botoes.Children.Add(sim);
        var pilha = new StackPanel { Margin = new Avalonia.Thickness(18), Spacing = 14 };
        pilha.Children.Add(new TextBlock { Text = titulo, FontSize = 16, FontWeight = FontWeight.Bold, Foreground = Tema.Pincel(Tema.Texto) });
        pilha.Children.Add(new TextBlock { Text = texto, Foreground = Tema.Pincel(Tema.Texto2), TextWrapping = TextWrapping.Wrap });
        pilha.Children.Add(botoes);
        janela.Content = pilha;
        await janela.ShowDialog(dono);
        return resposta;
    }
}

/// <summary>
/// DSU2: apagar manda para a Lixeira do Windows, de onde o usuário pode recuperar (antes era Directory.Delete e
/// File.Delete, sem volta). Fora do Windows, ou se a Lixeira recusar, não apaga e devolve o motivo. Os testes trocam
/// <see cref="Mandar"/> para não encher a Lixeira de verdade.
/// </summary>
public static class Lixeira
{
    /// <summary>Manda o arquivo ou a pasta para a Lixeira; devolve null se deu certo ou o motivo da falha.</summary>
    public static Func<string, string?> Mandar { get; set; } = MandarDeVerdade;

    private const uint FoDelete = 0x0003;
    private const ushort FofSilent = 0x0004, FofNoConfirmation = 0x0010, FofAllowUndo = 0x0040, FofNoErrorUi = 0x0400;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileOpStruct
    {
        public IntPtr Hwnd;
        public uint Func;
        public string From;
        public string? To;
        public ushort Flags;
        [MarshalAs(UnmanagedType.Bool)] public bool AnyOperationsAborted;
        public IntPtr NameMappings;
        public string? ProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref ShFileOpStruct op);

    private static string? MandarDeVerdade(string caminho)
    {
        if (!File.Exists(caminho) && !Directory.Exists(caminho)) return "o caminho não existe mais";
        if (OperatingSystem.IsLinux()) return MandarParaLixeiraLinux(caminho);
        if (!OperatingSystem.IsWindows()) return "a Lixeira só existe no Windows e no Linux";
        var op = new ShFileOpStruct
        {
            Func = FoDelete,
            From = Path.GetFullPath(caminho) + "\0\0", // a lista do Windows termina com dois zeros
            Flags = (ushort)(FofAllowUndo | FofNoConfirmation | FofSilent | FofNoErrorUi),
        };
        int r = SHFileOperationW(ref op);
        if (r != 0) return $"o Windows recusou (código {r})";
        if (op.AnyOperationsAborted) return "a operação foi interrompida";
        return File.Exists(caminho) || Directory.Exists(caminho) ? "o arquivo continua no lugar" : null;
    }

    /// <summary>
    /// A Lixeira do Linux (FreeDesktop Trash 1.0, a de Debian, Ubuntu, Mint, Pop!_OS...): primeiro o <c>gio trash</c> ou o
    /// <c>trash-put</c> se existirem; senão grava direto em <c>~/.local/share/Trash</c> (files/ + info/*.trashinfo), de onde o
    /// gerenciador de arquivos restaura.
    /// </summary>
    private static string? MandarParaLixeiraLinux(string caminho)
    {
        string completo = Path.GetFullPath(caminho);
        foreach (string programa in new[] { "gio", "trash-put" })
        {
            string? exe = Ps1Engine.Core.Common.SistemaOperacional.EncontrarExecutavelNoPath(programa);
            if (exe == null) continue;
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
            if (programa == "gio") psi.ArgumentList.Add("trash");
            psi.ArgumentList.Add(completo);
            try
            {
                using Process? p = Process.Start(psi);
                if (p != null && p.WaitForExit(20000) && p.ExitCode == 0 && !File.Exists(completo) && !Directory.Exists(completo)) return null;
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                Trace.TraceWarning($"[Lixeira] {programa} falhou: {ex.Message}");
            }
        }
        return MandarParaLixeiraXdg(completo);
    }

    private static string? MandarParaLixeiraXdg(string completo)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string dados = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } x ? x : Path.Combine(home, ".local", "share");
        string lixeira = Path.Combine(dados, "Trash");
        string arquivos = Path.Combine(lixeira, "files"), infos = Path.Combine(lixeira, "info");
        try
        {
            Directory.CreateDirectory(arquivos);
            Directory.CreateDirectory(infos);
            string nome = Path.GetFileName(completo.TrimEnd('/'));
            string alvo = nome;
            for (int n = 2; File.Exists(Path.Combine(arquivos, alvo)) || Directory.Exists(Path.Combine(arquivos, alvo)) || File.Exists(Path.Combine(infos, alvo + ".trashinfo")); n++)
                alvo = $"{nome}.{n.ToString(CultureInfo.InvariantCulture)}";
            string caminhoCodificado = string.Join("/", completo.Split('/').Select(Uri.EscapeDataString));
            string info = "[Trash Info]\nPath=" + caminhoCodificado + "\nDeletionDate=" + DateTime.Now.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + "\n";
            string arquivoInfo = Path.Combine(infos, alvo + ".trashinfo");
            File.WriteAllText(arquivoInfo, info, new System.Text.UTF8Encoding(false));
            try
            {
                if (Directory.Exists(completo)) Directory.Move(completo, Path.Combine(arquivos, alvo));
                else File.Move(completo, Path.Combine(arquivos, alvo));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                File.Delete(arquivoInfo);
                return "a Lixeira recusou (outro disco ou sem permissão): " + ex.Message;
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "não foi possível usar a Lixeira do Linux: " + ex.Message;
        }
    }
}
