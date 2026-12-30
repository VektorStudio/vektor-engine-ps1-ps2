using System.Net;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Ps1Engine.Core.Ps2.Captura;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>O Studio recebe a sessão do celular (item 34): o protocolo do Envio.kt do app, com um celular falso.</summary>
public sealed class Ps2RecebimentoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2rec_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    /// <summary>O servidor do app: só responde com o código; /manifesto.json e /arquivo?caminho=.</summary>
    private sealed class CelularFalso(string codigo, Dictionary<string, byte[]> arquivos, string? manifesto = null) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            var q = System.Web.HttpUtility.ParseQueryString(req.RequestUri!.Query);
            if (q["codigo"] != codigo) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
            if (req.RequestUri.AbsolutePath == "/manifesto.json")
            {
                string m = manifesto ?? "{\"versao\":1,\"app\":\"PS2Scan3D\",\"aparelho\":\"Teste\",\"modo\":2,\"Ignore_Audio_Gear\":true,\"esqueleto\":\"skeleton_32joints.skel32\",\"arquivos\":["
                    + string.Join(",", arquivos.Select(a => $"{{\"caminho\":\"{a.Key}\",\"bytes\":{a.Value.Length},\"sha256\":\"{Convert.ToHexString(SHA256.HashData(a.Value)).ToLowerInvariant()}\"}}")) + "]}";
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(m, Encoding.UTF8, "application/json") });
            }
            if (req.RequestUri.AbsolutePath == "/arquivo" && q["caminho"] is { } c && arquivos.TryGetValue(c, out byte[]? d))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(d) });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    /// <summary>Um .SKEL32 de n quadros (o formato do Skel32.gravar do app): o pé esquerdo parado no chão a -0,9 m.</summary>
    private static byte[] Skel(int n, int fps)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("SK32"u8);
        w.Write(1);
        w.Write(n);
        w.Write(32);
        w.Write(fps);
        w.Write(new byte[12]);
        for (int i = 0; i < n; i++)
        {
            w.Write(i / (float)fps);
            for (int k = 0; k < 32; k++)
            {
                Vector3 p = new(k * 0.01f, k is 20 or 21 or 24 or 25 ? -0.9f : -0.2f, 0);
                w.Write(p.X);
                w.Write(p.Y);
                w.Write(p.Z);
                w.Write(0.9f);
            }
        }
        w.Flush();
        return ms.ToArray();
    }

    [Fact]
    public async Task SessionIsDownloadedCheckedAndTheSkeletonIsRead()
    {
        var arquivos = new Dictionary<string, byte[]>
        {
            ["skeleton_32joints.skel32"] = Skel(30, 15),
            ["videos/frente.mp4"] = [1, 2, 3, 4, 5],
            ["ditado.txt"] = Encoding.UTF8.GetBytes("um bau de madeira\n"),
        };
        using var http = new HttpClient(new CelularFalso("123456", arquivos));
        ResultadoRecebimento r = await Recebimento.BaixarAsync(http, Recebimento.Endereco("192.168.0.20"), "123456", _dir);
        // os 5 bytes do "vídeo" chegam iguais ao manifesto, mas não abrem como vídeo: a conferência da mídia (17/10) avisa
        Assert.StartsWith("videos/frente.mp4: o vídeo não abre", Assert.Single(r.Problemas), StringComparison.Ordinal);
        Assert.Equal(3, r.Arquivos);
        Assert.Equal(2, r.Manifesto!.Modo);
        Assert.True(r.Manifesto.IgnorarAcessorios);
        Assert.Equal([1, 2, 3, 4, 5], File.ReadAllBytes(Path.Combine(_dir, "videos", "frente.mp4")));
        var (fps, quadros) = Skel32.Ler(File.ReadAllBytes(Path.Combine(_dir, "skeleton_32joints.skel32")));
        Assert.Equal((15, 30), (fps, quadros.Count));
        Assert.Equal(-0.9f, quadros[3].Pontos[21].P.Y, 4);
        var (nq, seg, travados) = Recebimento.Limpar(_dir, "skeleton_32joints.skel32");
        Assert.Equal(30, nq);
        Assert.Equal(29 / 15f, seg, 3);
        Assert.True(travados > 0); // o pé parado no chão (o mais baixo da sessão) fica travado
        Assert.True(File.Exists(Path.Combine(_dir, "skeleton_32joints_limpo.skel32")));
    }

    [Fact]
    public async Task WrongCodeTamperedFileAndEscapingPathsAreRefused()
    {
        var arquivos = new Dictionary<string, byte[]> { ["ok.txt"] = [7, 7] };
        using (var http = new HttpClient(new CelularFalso("111111", arquivos)))
        {
            ResultadoRecebimento r = await Recebimento.BaixarAsync(http, Recebimento.Endereco("192.0.2.2:47321"), "222222", _dir);
            Assert.False(r.Ok);
            Assert.Contains("código", r.Problemas[0], StringComparison.Ordinal);
        }
        // o manifesto diz um SHA-256 e o arquivo vem outro; e um caminho que sai da pasta
        string manifesto = "{\"versao\":1,\"arquivos\":[{\"caminho\":\"ok.txt\",\"bytes\":2,\"sha256\":\"" + new string('0', 64) + "\"},{\"caminho\":\"../fora.txt\",\"bytes\":2,\"sha256\":\"x\"}]}";
        using var http2 = new HttpClient(new CelularFalso("111111", arquivos, manifesto));
        ResultadoRecebimento r2 = await Recebimento.BaixarAsync(http2, Recebimento.Endereco("192.0.2.2"), "111111", _dir);
        Assert.Equal(0, r2.Arquivos);
        Assert.Contains(r2.Problemas, p => p.StartsWith("ok.txt", StringComparison.Ordinal) && p.Contains("diferente", StringComparison.Ordinal));
        Assert.Contains(r2.Problemas, p => p.StartsWith("../fora.txt", StringComparison.Ordinal));
        Assert.False(File.Exists(Path.Combine(_dir, "ok.txt")));
        Assert.False(Recebimento.CaminhoSeguro("C:/x"));
        Assert.True(Recebimento.CaminhoSeguro("videos/frente.mp4"));
    }

    [Fact]
    public void BrokenSkeletonIsRefused()
    {
        Assert.Throws<InvalidDataException>(() => Skel32.Ler([1, 2, 3]));
        byte[] cortado = Skel(10, 15)[..100];
        Assert.Throws<InvalidDataException>(() => Skel32.Ler(cortado));
    }
}
