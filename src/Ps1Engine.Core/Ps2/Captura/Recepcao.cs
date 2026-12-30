using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using SkiaSharp;

namespace Ps1Engine.Core.Ps2.Captura;

/// <summary>
/// As melhorias da recepção (aval de 2026-10-17; <c>docs/ps2/ANALISE_FREEMOCAP_E_IAS_3D.md</c>, seção 3):
/// <list type="number">
/// <item>continuar de onde parou: o pedaço que já veio fica no <c>.part</c> e o resto vem pelo cabeçalho <c>Range</c>;</item>
/// <item>tentar de novo sozinho (3 vezes) o arquivo que veio diferente do manifesto;</item>
/// <item>abrir de verdade cada foto e vídeo e comparar com as medidas que o app gravou (o SHA-256 confere a cópia, não a
/// gravação no celular);</item>
/// <item>a sessão num <c>.zip</c> (o Quick Share e o Bluetooth), conferida do mesmo jeito;</item>
/// <item>o relatório da recepção (cada arquivo: veio, continuou, tentou de novo, estragado).</item>
/// </list>
/// </summary>
public static partial class Recebimento
{
    public const int Tentativas = 3;

    /// <summary>Baixa um arquivo para <paramref name="destino"/>, continuando o .part que já existir e tentando de novo
    /// até <see cref="Tentativas"/> vezes. Devolve null quando o arquivo chegou igual ao manifesto, ou o motivo.</summary>
    private static async Task<string?> BaixarConferindoAsync(HttpClient http, Uri url, ArquivoCaptura a, string destino, List<string> relatorio, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
        string parte = destino + ".part";
        string? ultimo = null;
        for (int t = 1; t <= Tentativas; t++)
        {
            long ja = File.Exists(parte) ? new FileInfo(parte).Length : 0;
            if (ja > a.Bytes)
            {
                File.Delete(parte);
                ja = 0;
            }
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                if (ja > 0 && ja < a.Bytes) req.Headers.Range = new RangeHeaderValue(ja, null);
                using HttpResponseMessage r = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                r.EnsureSuccessStatusCode();
                bool continua = r.StatusCode == HttpStatusCode.PartialContent && ja > 0;
                await using (Stream s = await r.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
                await using (var f = new FileStream(parte, continua ? FileMode.Append : FileMode.Create, FileAccess.Write))
                    await s.CopyToAsync(f, ct).ConfigureAwait(false);
                if (continua) relatorio.Add($"{a.Caminho}: continuou de {ja / 1024} KB");
            }
            catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                ultimo = $"{a.Caminho}: não veio ({e.Message}).";
                relatorio.Add($"{a.Caminho}: a tentativa {t} caiu ({e.Message})");
                continue;
            }
            long tam = new FileInfo(parte).Length;
            string sha;
            await using (var f = File.OpenRead(parte))
                sha = Convert.ToHexString(await SHA256.HashDataAsync(f, ct).ConfigureAwait(false)).ToLowerInvariant();
            if (tam == a.Bytes && string.Equals(sha, a.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Move(parte, destino, true);
                if (t > 1) relatorio.Add($"{a.Caminho}: certo na tentativa {t}");
                return null;
            }
            ultimo = $"{a.Caminho}: veio diferente do manifesto ({tam} bytes, SHA-256 {sha[..12]}...) em {Tentativas} tentativas; não gravado.";
            relatorio.Add($"{a.Caminho}: a tentativa {t} veio diferente do manifesto");
            File.Delete(parte); // a próxima vem inteira
        }
        return ultimo;
    }

    /// <summary>
    /// Abre de verdade a foto ou o vídeo e compara com as medidas do manifesto (a largura, a altura e os quadros que o
    /// celular gravou). A foto pelo decodificador do Studio (SkiaSharp); o vídeo pelo ffprobe do projeto
    /// (<c>tools/ffmpeg</c>), contando os quadros. O que não bate vai para os problemas (o arquivo fica, para conferir).
    /// </summary>
    public static void ConferirMidia(string arquivo, ArquivoCaptura a, List<string> relatorio, List<string> problemas)
    {
        string ext = Path.GetExtension(arquivo).ToLowerInvariant();
        if (ext is ".jpg" or ".jpeg" or ".png")
        {
            using SKBitmap? b = SKBitmap.Decode(arquivo);
            if (b == null)
            {
                problemas.Add($"{a.Caminho}: a foto não abre (estragada na gravação do celular).");
                return;
            }
            if (a.Largura is int w && a.Altura is int h && (b.Width != w || b.Height != h))
                problemas.Add($"{a.Caminho}: a foto abriu com {b.Width}x{b.Height}, o celular gravou {w}x{h}.");
            else relatorio.Add($"{a.Caminho}: foto conferida ({b.Width}x{b.Height})");
            return;
        }
        if (ext == ".psmov3d")
        {
            // a tomada do Filme 3D (item 54b): abre de verdade, confere o áudio embutido com a taxa do cabeçalho
            try
            {
                Psmov3d t = Psmov3d.Ler(arquivo);
                int tw = t.TaxaDoWav();
                if (t.AudioBytes > 0 && tw != t.TaxaAudio)
                    problemas.Add($"{a.Caminho}: o áudio embutido é de {tw} Hz e a tomada diz {t.TaxaAudio} Hz.");
                else
                    relatorio.Add($"{a.Caminho}: tomada conferida ({t.Quadros.Count} quadros, {t.Segundos:0.0} s no relógio do áudio a {t.TaxaAudio} Hz, " +
                                  $"rosto em {t.Quadros.Count(q => q.Feicoes != null)}, mãos em {t.Quadros.Count(q => q.MaoEsquerda != null || q.MaoDireita != null)}, " +
                                  $"câmera {(t.ModoCamera == Psmov3d.CameraArCore ? $"pelo ARCore em {t.Quadros.Count(q => q.Camera != null)}" : "parada")})");
            }
            catch (Exception e) when (e is InvalidDataException or EndOfStreamException or IOException)
            {
                problemas.Add($"{a.Caminho}: a tomada não abre ({e.Message}).");
            }
            return;
        }
        if (ext != ".mp4") return;
        (int W, int H, int Q, string Erro)? v = MedirVideo(arquivo);
        if (v == null)
        {
            relatorio.Add($"{a.Caminho}: vídeo não aberto (falta o ffprobe em tools/ffmpeg)");
            return;
        }
        var (vw, vh, vq, erro) = v.Value;
        if (vq <= 0 || erro.Length > 0)
        {
            problemas.Add($"{a.Caminho}: o vídeo não abre inteiro ({vq} quadros lidos{(erro.Length > 0 ? "; " + erro : "")}).");
            return;
        }
        bool medidas = a.Largura is not int w2 || a.Altura is not int h2 || (vw == w2 && vh == h2) || (vw == h2 && vh == w2);
        bool quadros = a.Quadros is not int q2 || Math.Abs(vq - q2) <= 2;
        if (!medidas || !quadros)
            problemas.Add($"{a.Caminho}: o vídeo abriu com {vw}x{vh} e {vq} quadros, o celular gravou {a.Largura}x{a.Altura} e {a.Quadros} quadros.");
        else relatorio.Add($"{a.Caminho}: vídeo conferido ({vw}x{vh}, {vq} quadros)");
    }

    /// <summary>A largura, a altura e os quadros lidos de um vídeo pelo ffprobe (decodifica tudo); null sem o ffprobe.</summary>
    public static (int W, int H, int Q, string Erro)? MedirVideo(string arquivo)
    {
        string? ffmpeg = Video.Editing.Ffmpeg.Find(Path.GetDirectoryName(Path.GetFullPath(arquivo)));
        ffmpeg ??= Video.Editing.Ffmpeg.Find();
        if (ffmpeg == null) return null;
        string probe = Path.Combine(Path.GetDirectoryName(ffmpeg)!, OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe");
        if (!File.Exists(probe)) return null;
        var psi = new ProcessStartInfo(probe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string x in new[] { "-v", "error", "-count_frames", "-select_streams", "v:0", "-show_entries", "stream=width,height,nb_read_frames", "-of", "csv=p=0", arquivo })
            psi.ArgumentList.Add(x);
        using Process? p = Process.Start(psi);
        if (p == null) return null;
        Task<string> err = p.StandardError.ReadToEndAsync();
        string o = p.StandardOutput.ReadToEnd();
        p.WaitForExit(120_000);
        string[] c = o.Trim().Split(',');
        int Num(int i) => i < c.Length && int.TryParse(c[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;
        string e = err.Result.Trim();
        return (Num(0), Num(1), Num(2), e.Length > 200 ? e[..200] : e);
    }

    /// <summary>
    /// A sessão que chegou num .zip (o botão "ZIP: QUICK SHARE / BT" do app): abre num lugar temporário, só com caminhos
    /// de dentro da sessão, lê o manifesto e confere cada arquivo pelo tamanho, pelo SHA-256 e pelas medidas; o que
    /// passou vai para <paramref name="pastaDestino"/>.
    /// </summary>
    public static ResultadoRecebimento ImportarZip(string zip, string pastaDestino)
    {
        var problemas = new List<string>();
        var relatorio = new List<string>();
        string tmp = Path.Combine(Path.GetTempPath(), "captura_zip_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            using (ZipArchive z = ZipFile.OpenRead(zip))
            {
                foreach (ZipArchiveEntry e in z.Entries)
                {
                    if (e.FullName.EndsWith('/')) continue;
                    if (!CaminhoSeguro(e.FullName))
                    {
                        problemas.Add($"{e.FullName}: caminho fora da sessão no .zip; ignorado.");
                        continue;
                    }
                    string alvo = Path.GetFullPath(Path.Combine(tmp, e.FullName.Replace('/', Path.DirectorySeparatorChar)));
                    if (!alvo.StartsWith(Path.GetFullPath(tmp) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(alvo)!);
                    e.ExtractToFile(alvo, true);
                }
            }
            string? man = Directory.Exists(tmp) ? Directory.GetFiles(tmp, "manifesto.json", SearchOption.AllDirectories).OrderBy(f => f.Length).FirstOrDefault() : null;
            if (man == null) return new ResultadoRecebimento(pastaDestino, null, 0, 0, ["o .zip não tem o manifesto.json da sessão do app"]);
            string raiz = Path.GetDirectoryName(man)!;
            string bruto = File.ReadAllText(man);
            ManifestoCaptura m;
            try
            {
                m = ManifestoCaptura.Ler(bruto);
            }
            catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException or KeyNotFoundException or InvalidOperationException)
            {
                return new ResultadoRecebimento(pastaDestino, null, 0, 0, [$"o manifesto do .zip não abre: {e.Message}"]);
            }
            Directory.CreateDirectory(pastaDestino);
            int ok = 0;
            long total = 0;
            foreach (ArquivoCaptura a in m.Arquivos)
            {
                if (!CaminhoSeguro(a.Caminho))
                {
                    problemas.Add($"{a.Caminho}: caminho fora da sessão; não gravado.");
                    continue;
                }
                string de = Path.Combine(raiz, a.Caminho.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(de))
                {
                    problemas.Add($"{a.Caminho}: não está no .zip.");
                    continue;
                }
                string sha;
                using (FileStream f = File.OpenRead(de))
                    sha = Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant();
                long tam = new FileInfo(de).Length;
                if (tam != a.Bytes || !string.Equals(sha, a.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    problemas.Add($"{a.Caminho}: veio diferente do manifesto no .zip ({tam} bytes, SHA-256 {sha[..12]}...); não gravado. Mande de novo.");
                    continue;
                }
                string para = Path.Combine(pastaDestino, a.Caminho.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(para)!);
                File.Copy(de, para, true);
                ConferirMidia(para, a, relatorio, problemas);
                ok++;
                total += tam;
            }
            File.WriteAllText(Path.Combine(pastaDestino, "manifesto.json"), bruto);
            return new ResultadoRecebimento(pastaDestino, m, ok, total, problemas, relatorio);
        }
        catch (InvalidDataException e)
        {
            return new ResultadoRecebimento(pastaDestino, null, 0, 0, [$"o .zip está estragado ({e.Message}): mande de novo"]);
        }
        finally
        {
            try
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>O .zip é uma sessão do app (tem um manifesto.json do PS2Scan3D)?</summary>
    public static bool EhSessaoDoApp(string zip)
    {
        try
        {
            using ZipArchive z = ZipFile.OpenRead(zip);
            ZipArchiveEntry? e = z.Entries.FirstOrDefault(x => x.Name == "manifesto.json");
            if (e == null) return false;
            using var r = new StreamReader(e.Open());
            return r.ReadToEnd().Contains("\"PS2Scan3D\"", StringComparison.Ordinal);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>O relatório da recepção em linhas para o registro da aba Captura.</summary>
    public static IEnumerable<string> Relatorio(ResultadoRecebimento r)
    {
        yield return $"Recepção: {r.Arquivos} de {r.Manifesto?.Arquivos.Count ?? 0} arquivos certos ({r.Bytes / 1024} KB), {r.Problemas.Count} problema(s).";
        foreach (string l in r.Relatorio ?? []) yield return "  · " + l;
        foreach (string p in r.Problemas) yield return "  ✖ " + p;
    }
}

/// <summary>
/// Vigia as pastas onde o Windows grava o que chega pelo Quick Share (a Downloads, por padrão) e pelo Bluetooth (a pasta
/// que o "Receber um arquivo" escolhe): cada .zip novo que for uma sessão do app dispara <see cref="Chegou"/>, depois que o
/// arquivo parar de crescer.
/// </summary>
public sealed class VigiaRecepcao : IDisposable
{
    private readonly List<FileSystemWatcher> _w = [];
    private readonly HashSet<string> _vistos = new(StringComparer.OrdinalIgnoreCase);

    public event Action<string>? Chegou;

    public IReadOnlyList<string> Pastas { get; }

    /// <summary>As pastas de costume: a Downloads (o Quick Share) e as do Bluetooth que existirem.</summary>
    public static List<string> PastasPadrao()
    {
        string casa = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return [.. new[] { Path.Combine(casa, "Downloads"), Path.Combine(casa, "Downloads", "Quick Share"), Path.Combine(docs, "Bluetooth Exchange Folder"),
            Path.Combine(docs, "Bluetooth") }.Where(Directory.Exists)];
    }

    public VigiaRecepcao(IEnumerable<string> pastas)
    {
        Pastas = [.. pastas.Where(Directory.Exists)];
        foreach (string p in Pastas)
        {
            var w = new FileSystemWatcher(p, "*.zip") { NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite };
            w.Created += (_, e) => Ver(e.FullPath);
            w.Renamed += (_, e) => Ver(e.FullPath);
            w.Changed += (_, e) => Ver(e.FullPath);
            w.EnableRaisingEvents = true;
            _w.Add(w);
        }
    }

    private void Ver(string arquivo)
    {
        lock (_vistos)
        {
            if (!_vistos.Add(arquivo)) return;
        }
        _ = Task.Run(async () =>
        {
            // espera o arquivo parar de crescer (o Bluetooth é lento) e poder ser aberto
            long antes = -1;
            for (int i = 0; i < 600; i++)
            {
                await Task.Delay(1000).ConfigureAwait(false);
                long agora;
                try
                {
                    agora = new FileInfo(arquivo).Length;
                    using FileStream f = File.Open(arquivo, FileMode.Open, FileAccess.Read, FileShare.Read);
                }
                catch (IOException)
                {
                    continue;
                }
                catch (UnauthorizedAccessException)
                {
                    continue;
                }
                if (agora == antes && agora > 0) break;
                antes = agora;
            }
            if (Recebimento.EhSessaoDoApp(arquivo)) Chegou?.Invoke(arquivo);
            else
            {
                lock (_vistos) _vistos.Remove(arquivo);
            }
        });
    }

    public void Dispose()
    {
        foreach (FileSystemWatcher w in _w) w.Dispose();
        _w.Clear();
    }
}
