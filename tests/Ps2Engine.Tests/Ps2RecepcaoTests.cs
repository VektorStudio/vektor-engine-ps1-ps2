using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Ps1Engine.Core.Ps2.Captura;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// As melhorias da recepção (aval de 2026-10-17): continuar de onde parou, tentar de novo, abrir cada foto e vídeo para
/// conferir com as medidas do celular, a sessão num .zip (o Quick Share e o Bluetooth) e a pasta vigiada.
/// </summary>
public sealed class Ps2RecepcaoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2recep_" + Guid.NewGuid().ToString("N"));

    public Ps2RecepcaoTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static string Sha(byte[] d) => Convert.ToHexString(SHA256.HashData(d)).ToLowerInvariant();

    private static byte[] Png(int w, int h)
    {
        using var b = new SKBitmap(w, h);
        b.Erase(new SKColor(200, 120, 90));
        using SKImage i = SKImage.FromBitmap(b);
        using SKData d = i.Encode(SKEncodedImageFormat.Png, 100);
        return d.ToArray();
    }

    private static string Manifesto(Dictionary<string, (byte[] D, string Extra)> arqs) =>
        "{\"versao\":1,\"app\":\"PS2Scan3D\",\"aparelho\":\"A52s\",\"modo\":1,\"Ignore_Audio_Gear\":false,\"esqueleto\":\"\",\"arquivos\":[" +
        string.Join(",", arqs.Select(a => $"{{\"caminho\":\"{a.Key}\",\"bytes\":{a.Value.D.Length},\"sha256\":\"{Sha(a.Value.D)}\"{a.Value.Extra}}}")) + "]}";

    /// <summary>
    /// O celular falso: respeita o Range; na 1ª vez corta o vídeo no meio (a conexão caiu); a foto vem estragada na 1ª
    /// tentativa e certa na 2ª.
    /// </summary>
    private sealed class CelularInstavel(string manifesto, Dictionary<string, byte[]> arquivos) : HttpMessageHandler
    {
        public readonly List<string> Pedidos = [];
        private readonly Dictionary<string, int> _vezes = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            var q = System.Web.HttpUtility.ParseQueryString(req.RequestUri!.Query);
            if (req.RequestUri.AbsolutePath == "/manifesto.json")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(manifesto, Encoding.UTF8, "application/json") });
            string c = q["caminho"]!;
            byte[] d = arquivos[c];
            int vez = _vezes[c] = _vezes.GetValueOrDefault(c) + 1;
            RangeItemHeaderValue? faixa = req.Headers.Range?.Ranges.FirstOrDefault();
            Pedidos.Add($"{c} {vez} {(faixa != null ? "range " + faixa.From : "inteiro")}");
            if (c.EndsWith(".mp4", StringComparison.Ordinal) && vez == 1)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new Cortado(d, d.Length / 2)) });
            if (c.EndsWith(".png", StringComparison.Ordinal) && vez == 1)
            {
                byte[] ruim = (byte[])d.Clone();
                ruim[ruim.Length / 2] ^= 0xFF; // um bit trocado no Wi-Fi
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(ruim) });
            }
            if (faixa?.From is long ini && ini > 0)
            {
                var r = new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new ByteArrayContent(d[(int)ini..]) };
                r.Content.Headers.ContentRange = new ContentRangeHeaderValue(ini, d.Length - 1, d.Length);
                return Task.FromResult(r);
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(d) });
        }
    }

    /// <summary>Um fluxo que entrega os primeiros n bytes e depois cai (como a conexão que cai no meio).</summary>
    private sealed class Cortado(byte[] d, int n) : MemoryStream(d, 0, n)
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            int r = base.Read(buffer, offset, count);
            if (r == 0) throw new IOException("a conexão caiu");
            return r;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            int r = await base.ReadAsync(buffer, cancellationToken);
            if (r == 0) throw new IOException("a conexão caiu");
            return r;
        }
    }

    [Fact]
    public async Task ContinuaDeOndeParouETentaDeNovoOEstragado()
    {
        byte[] video = new byte[200_000];
        new Random(3).NextBytes(video);
        byte[] foto = Png(64, 48);
        var arq = new Dictionary<string, (byte[], string)> { ["videos/x.bin.mp4"] = (video, ""), ["fotos/rosto_0.png"] = (foto, ",\"largura\":64,\"altura\":48") };
        var cel = new CelularInstavel(Manifesto(arq), arq.ToDictionary(a => a.Key, a => a.Value.Item1));
        using var http = new HttpClient(cel);
        string dest = Path.Combine(_dir, "s1");
        ResultadoRecebimento r = await Recebimento.BaixarAsync(http, new Uri("http://192.0.2.5:47321/"), "123456", dest);
        // o vídeo: a 1ª caiu na metade, a 2ª pediu só o resto (Range) e o arquivo ficou igual
        Assert.Contains("videos/x.bin.mp4 2 range 100000", cel.Pedidos);
        Assert.Equal(video, File.ReadAllBytes(Path.Combine(dest, "videos", "x.bin.mp4")));
        Assert.Contains(r.Relatorio!, l => l.StartsWith("videos/x.bin.mp4: continuou de 97 KB", StringComparison.Ordinal));
        // a foto: a 1ª veio com um bit trocado (o SHA-256 pegou), a 2ª certa, e ela abre com as medidas do celular
        Assert.Contains(r.Relatorio!, l => l == "fotos/rosto_0.png: certo na tentativa 2");
        Assert.Contains(r.Relatorio!, l => l == "fotos/rosto_0.png: foto conferida (64x48)");
        Assert.Equal(2, r.Arquivos);
        // o vídeo de mentira não abre no ffprobe: vai para os problemas (o SHA-256 está certo, mas a gravação não)
        Assert.Contains(r.Problemas, p => p.StartsWith("videos/x.bin.mp4: o vídeo não abre", StringComparison.Ordinal));
        Assert.False(Directory.EnumerateFiles(dest, "*.part", SearchOption.AllDirectories).Any());
    }

    [Fact]
    public void FotoComAsMedidasErradasOuEstragadaNaGravacao()
    {
        var rel = new List<string>();
        var prob = new List<string>();
        string ok = Path.Combine(_dir, "ok.png");
        File.WriteAllBytes(ok, Png(32, 16));
        Recebimento.ConferirMidia(ok, new ArquivoCaptura("ok.png", 0, "", 4000, 3000), rel, prob);
        Assert.Contains(prob, p => p.Contains("abriu com 32x16, o celular gravou 4000x3000", StringComparison.Ordinal));
        string ruim = Path.Combine(_dir, "ruim.jpg");
        File.WriteAllBytes(ruim, [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3]);
        Recebimento.ConferirMidia(ruim, new ArquivoCaptura("ruim.jpg", 0, ""), rel, prob);
        Assert.Contains(prob, p => p == "ruim.jpg: a foto não abre (estragada na gravação do celular).");
    }

    [Fact]
    public void VideoDeVerdadeConferidoPeloFfprobe()
    {
        string? ffmpeg = Ps1Engine.Core.Video.Editing.Ffmpeg.Find(_dir) ?? Ps1Engine.Core.Video.Editing.Ffmpeg.Find();
        Assert.True(ffmpeg != null, "falta o FFmpeg do projeto (tools/ffmpeg)");
        string mp4 = Path.Combine(_dir, "v.mp4");
        var psi = new ProcessStartInfo(ffmpeg!) { UseShellExecute = false, RedirectStandardError = true, CreateNoWindow = true };
        foreach (string a in new[] { "-v", "error", "-f", "lavfi", "-i", "testsrc=size=160x90:rate=30", "-frames:v", "45", "-pix_fmt", "yuv420p", "-y", mp4 }) psi.ArgumentList.Add(a);
        using (Process p = Process.Start(psi)!)
        {
            p.StandardError.ReadToEnd();
            p.WaitForExit();
        }
        var rel = new List<string>();
        var prob = new List<string>();
        Recebimento.ConferirMidia(mp4, new ArquivoCaptura("v.mp4", 0, "", 160, 90, 45), rel, prob);
        Assert.Empty(prob);
        Assert.Contains(rel, l => l == "v.mp4: vídeo conferido (160x90, 45 quadros)");
        // o mesmo vídeo cortado no meio (a gravação parou no celular): menos quadros que o manifesto
        byte[] d = File.ReadAllBytes(mp4);
        string cortado = Path.Combine(_dir, "c.mp4");
        File.WriteAllBytes(cortado, d[..(d.Length / 2)]);
        Recebimento.ConferirMidia(cortado, new ArquivoCaptura("c.mp4", 0, "", 160, 90, 45), rel, prob);
        Assert.Single(prob);
    }

    private string Zip(string nome, Dictionary<string, (byte[] D, string Extra)> arqs, Action<Dictionary<string, byte[]>>? estragar = null)
    {
        var conteudo = arqs.ToDictionary(a => a.Key, a => a.Value.D);
        estragar?.Invoke(conteudo);
        string z = Path.Combine(_dir, nome + ".zip");
        using ZipArchive zip = ZipFile.Open(z, ZipArchiveMode.Create);
        using (var w = new StreamWriter(zip.CreateEntry(nome + "/manifesto.json").Open())) w.Write(Manifesto(arqs));
        foreach (var (k, v) in conteudo)
        {
            using Stream s = zip.CreateEntry(nome + "/" + k).Open();
            s.Write(v);
        }
        return z;
    }

    [Fact]
    public void SessaoPeloZipDoQuickShareEDoBluetooth()
    {
        byte[] foto = Png(40, 30);
        byte[] skel = "SK32"u8.ToArray();
        var arqs = new Dictionary<string, (byte[], string)> { ["fotos/rosto_0.png"] = (foto, ",\"largura\":40,\"altura\":30"), ["skeleton_32joints.skel32"] = (skel, "") };
        string z = Zip("20261017_120000", arqs);
        Assert.True(Recebimento.EhSessaoDoApp(z));
        ResultadoRecebimento r = Recebimento.ImportarZip(z, Path.Combine(_dir, "rz"));
        Assert.True(r.Ok, string.Join("; ", r.Problemas));
        Assert.Equal(2, r.Arquivos);
        Assert.Equal(foto, File.ReadAllBytes(Path.Combine(_dir, "rz", "fotos", "rosto_0.png")));
        Assert.Contains(Recebimento.Relatorio(r), l => l.StartsWith("Recepção: 2 de 2 arquivos certos", StringComparison.Ordinal));
        // o .zip com um arquivo trocado no caminho (o Bluetooth perdeu um pedaço): aquele arquivo não entra
        string z2 = Zip("ruim", arqs, c => c["skeleton_32joints.skel32"] = "SK33"u8.ToArray());
        ResultadoRecebimento r2 = Recebimento.ImportarZip(z2, Path.Combine(_dir, "rz2"));
        Assert.False(r2.Ok);
        Assert.Contains(r2.Problemas, p => p.StartsWith("skeleton_32joints.skel32: veio diferente do manifesto no .zip", StringComparison.Ordinal));
        Assert.False(File.Exists(Path.Combine(_dir, "rz2", "skeleton_32joints.skel32")));
        // um .zip qualquer não é sessão; um arquivo que nem é .zip, idem
        File.WriteAllBytes(Path.Combine(_dir, "nada.zip"), [1, 2, 3]);
        Assert.False(Recebimento.EhSessaoDoApp(Path.Combine(_dir, "nada.zip")));
        Assert.Contains("estragado", Recebimento.ImportarZip(Path.Combine(_dir, "nada.zip"), Path.Combine(_dir, "rz3")).Problemas[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task PastaVigiadaAvisaQuandoASessaoChega()
    {
        string pasta = Path.Combine(_dir, "Downloads");
        Directory.CreateDirectory(pasta);
        using var v = new VigiaRecepcao([pasta]);
        var chegou = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        v.Chegou += f => chegou.TrySetResult(f);
        // um .zip que não é sessão não avisa; a sessão do app avisa
        File.WriteAllBytes(Path.Combine(pasta, "outra.zip"), [1, 2, 3]);
        string z = Zip("20261017_130000", new() { ["tempos.json"] = ("{}"u8.ToArray(), "") });
        File.Copy(z, Path.Combine(pasta, "sessao.zip"));
        string f = await chegou.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(Path.Combine(pasta, "sessao.zip"), f);
    }
}
