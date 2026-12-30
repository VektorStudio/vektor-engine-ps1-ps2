using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Ps1Engine.Studio;

/// <summary>
/// Grava do microfone pelo Windows (a API waveIn do winmm.dll, a mesma família do PlaySound que o Studio já usa para
/// tocar), sem pacote novo: PCM mono de 16 bits na taxa pedida, em buffers de 100 ms que uma linha de execução recolhe
/// quando o Windows marca como prontos (WHDR_DONE). No Linux (Debian, Ubuntu, Mint...) grava pelo <c>parecord</c>
/// (PulseAudio/PipeWire) ou pelo <c>arecord</c> (ALSA) num WAV temporário e lê o PCM ao parar.
/// </summary>
public sealed class GravadorMicrofone : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct WaveFormatEx
    {
        public ushort FormatTag, Channels;
        public uint SamplesPerSec, AvgBytesPerSec;
        public ushort BlockAlign, BitsPerSample, CbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHdr
    {
        public IntPtr Data;
        public uint BufferLength, BytesRecorded;
        public IntPtr User;
        public uint Flags, Loops;
        public IntPtr Next, Reserved;
    }

    private const uint WaveMapper = 0xFFFFFFFF, WhdrDone = 1;
    private const int Buffers = 4;

    [DllImport("winmm.dll")] private static extern uint waveInGetNumDevs();
    [DllImport("winmm.dll")] private static extern uint waveInOpen(out IntPtr h, uint device, ref WaveFormatEx fmt, IntPtr cb, IntPtr inst, uint flags);
    [DllImport("winmm.dll")] private static extern uint waveInPrepareHeader(IntPtr h, IntPtr hdr, uint size);
    [DllImport("winmm.dll")] private static extern uint waveInUnprepareHeader(IntPtr h, IntPtr hdr, uint size);
    [DllImport("winmm.dll")] private static extern uint waveInAddBuffer(IntPtr h, IntPtr hdr, uint size);
    [DllImport("winmm.dll")] private static extern uint waveInStart(IntPtr h);
    [DllImport("winmm.dll")] private static extern uint waveInStop(IntPtr h);
    [DllImport("winmm.dll")] private static extern uint waveInReset(IntPtr h);
    [DllImport("winmm.dll")] private static extern uint waveInClose(IntPtr h);

    [DllImport("libc", EntryPoint = "kill")] private static extern int KillLinux(int pid, int sinal);

    private Process? _linux;
    private string? _arquivoLinux;
    private readonly Stopwatch _relogioLinux = new();

    private IntPtr _h;
    private readonly IntPtr[] _hdr = new IntPtr[Buffers];
    private readonly IntPtr[] _dados = new IntPtr[Buffers];
    private readonly List<short> _gravado = [];
    private Thread? _linha;
    private volatile bool _gravando;
    private int _bytes;

    public int Taxa { get; private set; }

    public bool Gravando => _gravando;

    /// <summary>Quantos microfones o sistema tem (no Linux: 1 se há o parecord ou o arecord; 0 se não há como gravar).</summary>
    public static int Microfones() =>
        OperatingSystem.IsWindows() ? (int)waveInGetNumDevs()
        : OperatingSystem.IsLinux() && Ps1Engine.Core.Common.SistemaOperacional.EncontrarExecutavelNoPath("parecord", "arecord") != null ? 1 : 0;

    /// <summary>Segundos já gravados.</summary>
    public double Segundos
    {
        get
        {
            if (_linux != null) return _relogioLinux.Elapsed.TotalSeconds;
            lock (_gravado) return Taxa == 0 ? 0 : (double)_gravado.Count / Taxa;
        }
    }

    /// <summary>Começa a gravar; null se começou, senão o motivo.</summary>
    public string? Iniciar(int taxa = 22050)
    {
        if (_gravando) return "Já está gravando.";
        if (OperatingSystem.IsLinux()) return IniciarLinux(taxa);
        if (!OperatingSystem.IsWindows()) return "Gravar do microfone dentro do Studio só funciona no Windows e no Linux.";
        if (Microfones() == 0) return "O Windows não tem nenhum microfone ligado.";
        Taxa = taxa;
        var fmt = new WaveFormatEx { FormatTag = 1, Channels = 1, SamplesPerSec = (uint)taxa, AvgBytesPerSec = (uint)taxa * 2, BlockAlign = 2, BitsPerSample = 16 };
        uint r = waveInOpen(out _h, WaveMapper, ref fmt, IntPtr.Zero, IntPtr.Zero, 0);
        if (r != 0) return $"O Windows não abriu o microfone (erro {r} do waveInOpen).";
        _bytes = taxa / 10 * 2; // 100 ms
        lock (_gravado) _gravado.Clear();
        for (int i = 0; i < Buffers; i++)
        {
            _dados[i] = Marshal.AllocHGlobal(_bytes);
            _hdr[i] = Marshal.AllocHGlobal(Marshal.SizeOf<WaveHdr>());
            Marshal.StructureToPtr(new WaveHdr { Data = _dados[i], BufferLength = (uint)_bytes }, _hdr[i], false);
            uint e1 = waveInPrepareHeader(_h, _hdr[i], (uint)Marshal.SizeOf<WaveHdr>()), e2 = e1 == 0 ? waveInAddBuffer(_h, _hdr[i], (uint)Marshal.SizeOf<WaveHdr>()) : 0;
            if (e1 != 0 || e2 != 0)
            {
                Fechar();
                return $"O Windows não aceitou o buffer de gravação (erro {(e1 != 0 ? e1 : e2)}).";
            }
        }
        r = waveInStart(_h);
        if (r != 0)
        {
            Fechar();
            return $"O Windows não começou a gravar (erro {r} do waveInStart).";
        }
        _gravando = true;
        _linha = new Thread(Recolher) { IsBackground = true, Name = "Gravador do microfone" };
        _linha.Start();
        return null;
    }

    /// <summary>Recolhe os buffers prontos e devolve cada um ao Windows.</summary>
    private void Recolher()
    {
        int tam = Marshal.SizeOf<WaveHdr>();
        var tmp = new short[_bytes / 2];
        while (_gravando)
        {
            bool algum = false;
            for (int i = 0; i < Buffers; i++)
            {
                var hdr = Marshal.PtrToStructure<WaveHdr>(_hdr[i]);
                if ((hdr.Flags & WhdrDone) == 0) continue;
                algum = true;
                int n = (int)hdr.BytesRecorded / 2;
                Marshal.Copy(_dados[i], tmp, 0, n);
                lock (_gravado) _gravado.AddRange(tmp.AsSpan(0, n).ToArray());
                _ = waveInUnprepareHeader(_h, _hdr[i], (uint)tam);
                Marshal.StructureToPtr(new WaveHdr { Data = _dados[i], BufferLength = (uint)_bytes }, _hdr[i], false);
                _ = waveInPrepareHeader(_h, _hdr[i], (uint)tam);
                if (_gravando) _ = waveInAddBuffer(_h, _hdr[i], (uint)tam);
            }
            if (!algum) Thread.Sleep(10);
        }
    }

    /// <summary>Para e devolve o que gravou (mono, 16 bits, na <see cref="Taxa"/>).</summary>
    public short[] Parar()
    {
        if (_linux != null) return PararLinux();
        if (!_gravando) return [];
        _gravando = false;
        _linha?.Join(1000);
        _ = waveInStop(_h);
        // o que já estava nos buffers prontos entra também
        int tam = Marshal.SizeOf<WaveHdr>();
        for (int i = 0; i < Buffers; i++)
        {
            var hdr = Marshal.PtrToStructure<WaveHdr>(_hdr[i]);
            if ((hdr.Flags & WhdrDone) == 0 || hdr.BytesRecorded == 0) continue;
            var tmp = new short[hdr.BytesRecorded / 2];
            Marshal.Copy(_dados[i], tmp, 0, tmp.Length);
            lock (_gravado) _gravado.AddRange(tmp);
        }
        Fechar();
        lock (_gravado) return [.. _gravado];
    }

    // ---------------------------------------------------------------- Linux

    private string? IniciarLinux(int taxa)
    {
        string? parecord = Ps1Engine.Core.Common.SistemaOperacional.EncontrarExecutavelNoPath("parecord");
        string? arecord = parecord == null ? Ps1Engine.Core.Common.SistemaOperacional.EncontrarExecutavelNoPath("arecord") : null;
        if (parecord == null && arecord == null)
            return "Nenhum gravador de áudio encontrado. No Debian/Ubuntu: sudo apt install pulseaudio-utils alsa-utils";
        Taxa = taxa;
        try
        {
            string pasta = Path.Combine(Path.GetTempPath(), "vektor_audio");
            Directory.CreateDirectory(pasta);
            _arquivoLinux = Path.Combine(pasta, $"mic_{Guid.NewGuid():N}.wav");
            var psi = new ProcessStartInfo(parecord ?? arecord!) { UseShellExecute = false, CreateNoWindow = true };
            string rate = taxa.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (parecord != null)
            {
                psi.ArgumentList.Add("--format=s16le");
                psi.ArgumentList.Add("--rate=" + rate);
                psi.ArgumentList.Add("--channels=1");
                psi.ArgumentList.Add("--file-format=wav");
            }
            else
            {
                psi.ArgumentList.Add("-q");
                psi.ArgumentList.Add("-f");
                psi.ArgumentList.Add("S16_LE");
                psi.ArgumentList.Add("-r");
                psi.ArgumentList.Add(rate);
                psi.ArgumentList.Add("-c");
                psi.ArgumentList.Add("1");
                psi.ArgumentList.Add("-t");
                psi.ArgumentList.Add("wav");
            }
            psi.ArgumentList.Add(_arquivoLinux);
            _linux = Process.Start(psi);
            if (_linux == null) return "O gravador de áudio não iniciou.";
            _relogioLinux.Restart();
            _gravando = true;
            return null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            _linux = null;
            return "Não foi possível começar a gravar: " + ex.Message;
        }
    }

    private short[] PararLinux()
    {
        Process? p = _linux;
        string? arquivo = _arquivoLinux;
        _linux = null;
        _arquivoLinux = null;
        _gravando = false;
        _relogioLinux.Stop();
        if (p == null || arquivo == null) return [];
        try
        {
            // SIGINT: o parecord e o arecord fecham o cabeçalho do WAV com o tamanho certo
            if (!p.HasExited && KillLinux(p.Id, 2) != 0 && !p.HasExited) p.Kill();
            if (!p.WaitForExit(3000))
            {
                p.Kill();
                p.WaitForExit(2000);
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or DllNotFoundException or EntryPointNotFoundException)
        {
            Trace.TraceWarning($"[GravadorMicrofone] Falha ao parar o gravador: {ex.Message}");
        }
        finally
        {
            p.Dispose();
        }
        try
        {
            return File.Exists(arquivo) ? LerWavPcm16(File.ReadAllBytes(arquivo)) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"[GravadorMicrofone] Falha ao ler a gravação: {ex.Message}");
            return [];
        }
        finally
        {
            try
            {
                File.Delete(arquivo);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning($"[GravadorMicrofone] Não apagou {arquivo}: {ex.Message}");
            }
        }
    }

    /// <summary>Lê o PCM de 16 bits do chunk "data" de um WAV (aceita o tamanho 0 ou gigante de quem foi cortado).</summary>
    internal static short[] LerWavPcm16(byte[] wav)
    {
        ArgumentNullException.ThrowIfNull(wav);
        int pos = 12;
        while (pos + 8 <= wav.Length)
        {
            uint tam = BitConverter.ToUInt32(wav, pos + 4);
            bool ehData = wav[pos] == (byte)'d' && wav[pos + 1] == (byte)'a' && wav[pos + 2] == (byte)'t' && wav[pos + 3] == (byte)'a';
            int inicio = pos + 8;
            if (ehData)
            {
                long resto = wav.Length - inicio;
                long bytes = tam == 0 || tam > resto ? resto : tam;
                var r = new short[bytes / 2];
                Buffer.BlockCopy(wav, inicio, r, 0, r.Length * 2);
                return r;
            }
            pos = inicio + (int)Math.Min(tam + (tam & 1), int.MaxValue - inicio);
        }
        return [];
    }

    private void Fechar()
    {
        if (_h == IntPtr.Zero) return;
        _ = waveInReset(_h);
        int tam = Marshal.SizeOf<WaveHdr>();
        for (int i = 0; i < Buffers; i++)
        {
            if (_hdr[i] == IntPtr.Zero) continue;
            _ = waveInUnprepareHeader(_h, _hdr[i], (uint)tam);
            Marshal.FreeHGlobal(_hdr[i]);
            Marshal.FreeHGlobal(_dados[i]);
            _hdr[i] = _dados[i] = IntPtr.Zero;
        }
        _ = waveInClose(_h);
        _h = IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_gravando) Parar();
        else Fechar();
    }
}
