using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Video;

namespace Ps1Engine.Core.Audio;

/// <summary>Formato das músicas no CD.</summary>
public enum MusicFormat
{
    /// <summary>Faixas de áudio do CD (44,1 kHz, ~10 MB por minuto).</summary>
    CdDa = 0,

    /// <summary>
    /// XA-ADPCM (37,8 kHz estéreo, 4 bits, ~2,5 MB por minuto): até 8 músicas intercaladas num arquivo; o jogo troca
    /// de uma para outra na hora, só mudando o filtro do leitor (sem procurar no disco).
    /// </summary>
    Xa = 1,
}

/// <summary>
/// Monta os arquivos de música XA: cada música vira XA pelo psxavenc (37800 Hz estéreo, arquivo 1, canal k) e até 8
/// são intercaladas num arquivo, setor a setor: o setor j*8+k do arquivo é o setor j da música do canal k. Em
/// velocidade dupla o leitor lê 150 setores por segundo e uma música 37800 estéreo usa 18,75 por segundo, ou seja, 1
/// a cada 8: com o filtro ligado no canal k, o leitor toca só ela. Músicas mais curtas que a mais longa do arquivo
/// repetem (as com loop) ou ficam em silêncio; a marca de fim de arquivo (submodo 0x80) sai de todos os setores (o
/// jogo recomeça pelo tempo).
/// </summary>
public static class XaMusic
{
    public const int Sector = 2336, ChannelsPerFile = 8, FileNumber = 1;
    public const int SectorsPerSecond = 150; // velocidade dupla

    public static string FileName(int group) => string.Create(CultureInfo.InvariantCulture, $"mus{group + 1}.xa");

    public static string CdPath(int group) => string.Create(CultureInfo.InvariantCulture, $"\\ASSETS\\XA\\MUS{group + 1}.XA;1");

    /// <summary>Um setor XA de silêncio no canal (grupos de som zerados = ADPCM com filtro 0, amostras 0).</summary>
    public static byte[] Silence(int channel, byte coding = 1)
    {
        var s = new byte[Sector];
        byte[] sub = [FileNumber, (byte)channel, 0x64, coding];
        sub.CopyTo(s, 0);
        sub.CopyTo(s, 4);
        return s;
    }

    /// <summary>Intercala até 8 músicas XA (saída do psxavenc, canal k na posição k).</summary>
    public static byte[] Interleave(IReadOnlyList<(byte[] Xa, bool Loop)> channels)
    {
        if (channels.Count is 0 or > ChannelsPerFile) throw new ArgumentException("de 1 a 8 músicas por arquivo XA", nameof(channels));
        foreach (var (xa, _) in channels)
        {
            if (xa.Length == 0 || xa.Length % Sector != 0) throw new InvalidDataException("XA com tamanho que não é múltiplo de 2336 bytes");
        }
        int n = channels.Max(c => c.Xa.Length / Sector);
        var output = new byte[(long)n * ChannelsPerFile * Sector];
        for (int j = 0; j < n; j++)
        {
            for (int k = 0; k < ChannelsPerFile; k++)
            {
                int at = (j * ChannelsPerFile + k) * Sector;
                if (k < channels.Count)
                {
                    var (xa, loop) = channels[k];
                    int m = xa.Length / Sector;
                    if (j < m || loop)
                    {
                        Buffer.BlockCopy(xa, j % m * Sector, output, at, Sector);
                        output[at + 2] &= 0x7F; // sem fim de arquivo (o jogo recomeça pelo tempo)
                        output[at + 6] &= 0x7F;
                        continue;
                    }
                    Silence(k, xa[3]).CopyTo(output, at);
                }
                else
                {
                    Silence(k).CopyTo(output, at);
                }
            }
        }
        return output;
    }

    /// <summary>Converte um WAV para XA no canal (psxavenc -t xa -f 37800 -c 2 -F 1 -C k). Devolve o erro ou null.</summary>
    public static string? Encode(string tool, string wav, int channel, string output)
    {
        ProcessResult r = ProcessRunner.Run(tool, ["-q", "-t", "xa", "-f", "37800", "-c", "2", "-F", FileNumber.ToString(CultureInfo.InvariantCulture),
            "-C", channel.ToString(CultureInfo.InvariantCulture), wav, output], Path.GetDirectoryName(output), TimeSpan.FromMinutes(10), null, null);
        if (r.Succeeded && File.Exists(output)) return null;
        return r.StartError ?? (r.TimedOut ? "o psxavenc passou de 10 minutos" : $"o psxavenc saiu com código {r.ExitCode}: {r.CombinedOutput.Trim()}");
    }

    /// <summary>
    /// Os arquivos XA das músicas (grupos de 8, na ordem do plano): converte as que mudaram, intercala e apaga os que
    /// sobraram. wavs = o WAV de cada música (mesma ordem do plano). Devolve (grupo, canal, setores do arquivo) por música.
    /// </summary>
    public static List<(int Group, int Channel, int FileSectors)> Build(string projectDir, IReadOnlyList<(CdMusicItem Item, string Wav, bool Loop)> items,
        List<string> problems, List<string> log)
    {
        var result = new List<(int, int, int)>();
        string dir = Path.Combine(projectDir, "assets", "xa");
        Directory.CreateDirectory(dir);
        string? tool = VideoEncoder.FindTool(projectDir);
        int groups = (items.Count + ChannelsPerFile - 1) / ChannelsPerFile;
        for (int g = 0; g < groups; g++)
        {
            var members = items.Skip(g * ChannelsPerFile).Take(ChannelsPerFile).ToList();
            string xa = Path.Combine(dir, FileName(g)), stamp = xa + ".fonte";
            var sb = new StringBuilder("xa v1");
            foreach (var (it, wav, loop) in members)
            {
                sb.Append('|').Append(it.Key).Append(':').Append(loop).Append(':');
                sb.Append(File.Exists(wav + ".fonte") ? File.ReadAllText(wav + ".fonte") : File.Exists(wav) ? new FileInfo(wav).Length.ToString(CultureInfo.InvariantCulture) : "falta");
            }
            string want = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
            if (!(File.Exists(xa) && File.Exists(stamp) && File.ReadAllText(stamp) == want))
            {
                if (tool == null)
                {
                    if (!File.Exists(xa))
                    {
                        problems.Add("Músicas: o formato XA precisa do psxavenc (tools/psxavenc), que não está neste computador.");
                        return result;
                    }
                    log.Add($"Músicas: sem o psxavenc, uso '{FileName(g)}' como está (pode estar desatualizado).");
                }
                else
                {
                    var parts = new List<(byte[], bool)>();
                    for (int k = 0; k < members.Count; k++)
                    {
                        string tmp = Path.Combine(Path.GetTempPath(), $"ps1xa_{Guid.NewGuid():N}.xa");
                        try
                        {
                            string? why = Encode(tool, members[k].Wav, k, tmp);
                            if (why != null)
                            {
                                problems.Add($"Músicas: '{members[k].Item.Key}' para XA: {why}.");
                                return result;
                            }
                            parts.Add((File.ReadAllBytes(tmp), members[k].Loop));
                        }
                        finally
                        {
                            if (File.Exists(tmp)) File.Delete(tmp);
                        }
                    }
                    File.WriteAllBytes(xa, Interleave(parts));
                    File.WriteAllText(stamp, want);
                    log.Add(string.Create(CultureInfo.InvariantCulture, $"Músicas: {FileName(g)} com {members.Count} música(s) intercalada(s), {new FileInfo(xa).Length / 1024.0 / 1024.0:0.0} MB."));
                }
            }
            int sectors = (int)(new FileInfo(xa).Length / Sector);
            for (int k = 0; k < members.Count; k++) result.Add((g, k, sectors));
        }
        foreach (string old in Directory.GetFiles(dir, "mus*.xa"))
        {
            if (Enumerable.Range(0, groups).All(g => !string.Equals(Path.GetFileName(old), FileName(g), StringComparison.OrdinalIgnoreCase)))
            {
                File.Delete(old);
                if (File.Exists(old + ".fonte")) File.Delete(old + ".fonte");
            }
        }
        return result;
    }
}
