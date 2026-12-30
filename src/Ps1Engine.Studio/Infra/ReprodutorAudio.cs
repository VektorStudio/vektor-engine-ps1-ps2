using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;

namespace Ps1Engine.Studio.Infra;

/// <summary>
/// Reprodutor de WAV do Studio para Windows e Linux (Debian, Ubuntu, Mint, Pop!_OS...). No Windows usa o
/// <c>SoundPlayer</c>; no Linux grava o WAV numa pasta temporária e chama o primeiro tocador instalado:
/// <c>pw-play</c> (PipeWire), <c>paplay</c> (PulseAudio), <c>aplay</c> (ALSA) ou <c>ffplay</c>.
/// Antes o <c>System.Media.SoundPlayer</c> lançava <see cref="PlatformNotSupportedException"/> no Linux.
/// </summary>
public sealed class ReprodutorAudio : IDisposable
{
    private static readonly string[] TocadoresLinux = ["pw-play", "paplay", "aplay", "ffplay"];

    private Process? _processo;
    private string? _temporario;
    private object? _windows; // System.Media.SoundPlayer (só no Windows)
    private MemoryStream? _windowsStream;

    /// <summary>A pasta temporária dos WAVs que o Linux toca.</summary>
    public static string PastaTemporaria => Path.Combine(Path.GetTempPath(), "vektor_audio");

    /// <summary>O nome do tocador que o sistema tem (null = nenhum).</summary>
    public static string? TocadorDisponivel()
    {
        if (OperatingSystem.IsWindows()) return "SoundPlayer";
        foreach (string nome in TocadoresLinux)
            if (Ps1Engine.Core.Common.SistemaOperacional.EncontrarExecutavelNoPath(nome) != null) return nome;
        return null;
    }

    /// <summary>Toca o WAV da memória (sem esperar acabar). O som anterior para.</summary>
    public bool Tocar(byte[] wav, out string? erro)
    {
        ArgumentNullException.ThrowIfNull(wav);
        Parar();
        erro = null;
        if (wav.Length == 0)
        {
            erro = "O som está vazio.";
            return false;
        }
        if (OperatingSystem.IsWindows()) return TocarWindows(wav, null, out erro);
        try
        {
            Directory.CreateDirectory(PastaTemporaria);
            LimparAntigos();
            string arquivo = Path.Combine(PastaTemporaria, $"som_{Guid.NewGuid():N}.wav");
            File.WriteAllBytes(arquivo, wav);
            _temporario = arquivo;
            return TocarLinux(arquivo, out erro);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            erro = "Não foi possível preparar o som para tocar: " + ex.Message;
            return false;
        }
    }

    /// <summary>Toca um arquivo WAV do disco (sem esperar acabar). O som anterior para.</summary>
    public bool TocarArquivo(string caminhoWav, out string? erro)
    {
        Parar();
        erro = null;
        if (string.IsNullOrWhiteSpace(caminhoWav) || !File.Exists(caminhoWav))
        {
            erro = "O arquivo de som não existe: " + caminhoWav;
            return false;
        }
        if (OperatingSystem.IsWindows()) return TocarWindows(null, caminhoWav, out erro);
        return TocarLinux(caminhoWav, out erro);
    }

    /// <summary>Para o som que estiver tocando.</summary>
    public void Parar()
    {
        if (OperatingSystem.IsWindows()) PararWindows();
        Process? p = _processo;
        _processo = null;
        if (p != null)
        {
            try
            {
                if (!p.HasExited) p.Kill();
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
            {
                Trace.TraceWarning($"[ReprodutorAudio] Não foi possível parar o tocador: {ex.Message}");
            }
            p.Dispose();
        }
        ApagarTemporario();
    }

    public void Dispose() => Parar();

    // ---------------------------------------------------------------- Windows

    [SupportedOSPlatform("windows")]
    private bool TocarWindows(byte[]? wav, string? arquivo, out string? erro)
    {
        erro = null;
        try
        {
            System.Media.SoundPlayer player;
            if (wav != null)
            {
                _windowsStream = new MemoryStream(wav);
                player = new System.Media.SoundPlayer(_windowsStream);
            }
            else
            {
                player = new System.Media.SoundPlayer(arquivo!);
            }
            _windows = player;
            player.Play();
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or TimeoutException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            erro = "O Windows não tocou o som: " + ex.Message;
            return false;
        }
    }

    [SupportedOSPlatform("windows")]
    private void PararWindows()
    {
        if (_windows is System.Media.SoundPlayer player)
        {
            try
            {
                player.Stop();
            }
            catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException)
            {
                Trace.TraceWarning($"[ReprodutorAudio] Falha ao parar o SoundPlayer: {ex.Message}");
            }
            player.Dispose();
        }
        _windows = null;
        _windowsStream?.Dispose();
        _windowsStream = null;
    }

    // ---------------------------------------------------------------- Linux

    private bool TocarLinux(string arquivo, out string? erro)
    {
        erro = null;
        string? exe = null;
        string? nome = null;
        foreach (string candidato in TocadoresLinux)
        {
            exe = Ps1Engine.Core.Common.SistemaOperacional.EncontrarExecutavelNoPath(candidato);
            if (exe != null)
            {
                nome = candidato;
                break;
            }
        }
        if (exe == null || nome == null)
        {
            erro = "Instale pipewire-audio-client-libraries, pulseaudio-utils ou alsa-utils para ouvir a prévia no Linux (sudo apt install pulseaudio-utils alsa-utils).";
            return false;
        }
        try
        {
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            if (nome == "ffplay")
            {
                psi.ArgumentList.Add("-nodisp");
                psi.ArgumentList.Add("-autoexit");
                psi.ArgumentList.Add("-loglevel");
                psi.ArgumentList.Add("quiet");
            }
            else if (nome == "aplay")
            {
                psi.ArgumentList.Add("-q");
            }
            psi.ArgumentList.Add(arquivo);
            Process? p = Process.Start(psi);
            if (p == null)
            {
                erro = $"O tocador {nome} não iniciou.";
                return false;
            }
            p.EnableRaisingEvents = true;
            string? temp = _temporario;
            p.Exited += (_, _) => ApagarArquivo(temp == arquivo ? temp : null);
            _processo = p;
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            erro = $"O tocador {nome} falhou: {ex.Message}";
            return false;
        }
    }

    private void ApagarTemporario()
    {
        string? t = _temporario;
        _temporario = null;
        ApagarArquivo(t);
    }

    private static void ApagarArquivo(string? caminho)
    {
        if (caminho == null) return;
        try
        {
            File.Delete(caminho);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"[ReprodutorAudio] Não foi possível apagar {caminho}: {ex.Message}");
        }
    }

    private static void LimparAntigos()
    {
        try
        {
            foreach (string f in Directory.EnumerateFiles(PastaTemporaria, "som_*.wav"))
                if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddMinutes(-10)) File.Delete(f);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"[ReprodutorAudio] Limpeza dos temporários falhou: {ex.Message}");
        }
    }
}
