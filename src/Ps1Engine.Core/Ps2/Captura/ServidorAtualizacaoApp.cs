using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Ps1Engine.Core.Ps2.Captura;

/// <summary>
/// Servidor local HTTP (porta <see cref="PortaHttp"/>) + respondedor de descoberta UDP (porta <see cref="PortaDescoberta"/>)
/// para enviar atualizações do APK do app PS2Scan3D direto do PC para o celular pela rede Wi-Fi (OTA local, sem internet).
/// Usa <see cref="TcpListener"/> (não <c>HttpListener</c>), então não exige administrador nem <c>netsh http add urlacl</c> no Windows.
/// </summary>
public sealed class ServidorAtualizacaoApp : IDisposable
{
    public const int PortaHttp = 47323;
    public const int PortaDescoberta = 47324;
    public const string MsgDescoberta = "PS2STUDIO_DISCOVER";

    private readonly string _apkPath;
    private readonly int _versionCode;
    private readonly string _versionName;
    private readonly string _notas;
    private readonly string _sha256;
    private readonly long _bytes;
    private readonly TcpListener _tcp;
    private readonly UdpClient? _udp;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _lacoHttp;
    private readonly Task? _lacoUdp;
    private int _downloads;

    public int PortaLocal => ((IPEndPoint)_tcp.LocalEndpoint).Port;
    public int PortaUdpLocal => _udp?.Client.LocalEndPoint is IPEndPoint ep ? ep.Port : 0;
    public int VersionCode => _versionCode;
    public string VersionName => _versionName;
    public string Sha256 => _sha256;
    public long Bytes => _bytes;
    public int Downloads => Volatile.Read(ref _downloads);

    public event Action<string>? Mensagem;

    public ServidorAtualizacaoApp(string apkPath, int versionCode, string versionName, string notas = "", int portaHttp = PortaHttp, int portaDescoberta = PortaDescoberta)
    {
        if (!File.Exists(apkPath)) throw new FileNotFoundException("APK não encontrado.", apkPath);
        _apkPath = Path.GetFullPath(apkPath);
        _versionCode = versionCode;
        _versionName = versionName;
        _notas = notas;
        var fi = new FileInfo(_apkPath);
        _bytes = fi.Length;
        using (var fs = File.OpenRead(_apkPath))
            _sha256 = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();

        _tcp = new TcpListener(IPAddress.Any, portaHttp);
        _tcp.Start();

        try
        {
            var u = new UdpClient(AddressFamily.InterNetwork);
            u.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            u.Client.Bind(new IPEndPoint(IPAddress.Any, portaDescoberta));
            _udp = u;
        }
        catch (SocketException)
        {
            // Se a porta UDP de descoberta estiver ocupada, o HTTP ainda funciona pelo IP digitado.
            _udp = null;
        }

        _lacoHttp = Task.Run(AceitarHttpAsync);
        _lacoUdp = _udp != null ? Task.Run(EscutarDescobertaAsync) : null;
    }

    public static ServidorAtualizacaoApp IniciarDaPasta(string pastaApp, bool preferirRelease = false, string notas = "", int portaHttp = PortaHttp, int portaDescoberta = PortaDescoberta)
    {
        string apk = AppCelular.ApkPreferencial(pastaApp, preferirRelease)
            ?? throw new FileNotFoundException("Nenhum APK encontrado em tools/ps2_captura_android.");
        var (code, nome) = AppCelular.LerVersaoApk(pastaApp, apk);
        return new ServidorAtualizacaoApp(apk, code, nome, notas, portaHttp, portaDescoberta);
    }

    public string ManifestoJson() => JsonSerializer.Serialize(new
    {
        versionCode = _versionCode,
        versionName = _versionName,
        bytes = _bytes,
        sha256 = _sha256,
        arquivo = "/app.apk",
        notas = _notas,
        apk = Path.GetFileName(_apkPath),
    });

    private async Task EscutarDescobertaAsync()
    {
        var u = _udp!;
        while (!_cts.IsCancellationRequested)
        {
            UdpReceiveResult r;
            try
            {
                r = await u.ReceiveAsync(_cts.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }
            string txt = Encoding.UTF8.GetString(r.Buffer).Trim();
            if (!txt.StartsWith(MsgDescoberta, StringComparison.Ordinal)) continue;
            byte[] resp = Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"PS2STUDIO_OK {PortaLocal} {_versionCode} {_versionName}"));
            try
            {
                await u.SendAsync(resp, resp.Length, r.RemoteEndPoint).ConfigureAwait(false);
            }
            catch (Exception e) when (e is ObjectDisposedException or SocketException)
            {
                return;
            }
        }
    }

    private async Task AceitarHttpAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient cli;
            try
            {
                cli = await _tcp.AcceptTcpClientAsync(_cts.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }
            _ = Task.Run(() => AtenderClienteAsync(cli));
        }
    }

    private async Task AtenderClienteAsync(TcpClient cli)
    {
        using (cli)
        {
            try
            {
                cli.ReceiveTimeout = 5000;
                cli.SendTimeout = 30000;
                await using NetworkStream ns = cli.GetStream();
                using var sr = new StreamReader(ns, Encoding.ASCII, leaveOpen: true);
                string? primeira = await sr.ReadLineAsync(_cts.Token).ConfigureAwait(false);
                if (string.IsNullOrEmpty(primeira)) return;
                string[] partes = primeira.Split(' ');
                if (partes.Length < 2) return;
                string metodo = partes[0];
                string caminho = partes[1].Split('?')[0];
                string? rangeHeader = null;
                while (true)
                {
                    string? h = await sr.ReadLineAsync(_cts.Token).ConfigureAwait(false);
                    if (string.IsNullOrEmpty(h)) break;
                    if (h.StartsWith("Range:", StringComparison.OrdinalIgnoreCase))
                        rangeHeader = h["Range:".Length..].Trim();
                }

                if (metodo is not ("GET" or "HEAD"))
                {
                    await ResponderTextoAsync(ns, 405, "Method Not Allowed", "text/plain", "Metodo nao permitido").ConfigureAwait(false);
                    return;
                }

                if (caminho.Equals("/atualizacao.json", StringComparison.OrdinalIgnoreCase) || caminho == "/")
                {
                    string json = ManifestoJson();
                    await ResponderTextoAsync(ns, 200, "OK", "application/json; charset=utf-8", json, metodo == "HEAD").ConfigureAwait(false);
                    Mensagem?.Invoke($"Celular {cli.Client.RemoteEndPoint} verificou atualizações (v{_versionName}, build {_versionCode}).");
                    return;
                }

                if (caminho.Equals("/app.apk", StringComparison.OrdinalIgnoreCase))
                {
                    await EnviarApkAsync(ns, rangeHeader, metodo == "HEAD", cli.Client.RemoteEndPoint?.ToString() ?? "?").ConfigureAwait(false);
                    return;
                }

                await ResponderTextoAsync(ns, 404, "Not Found", "text/plain", "nao encontrado").ConfigureAwait(false);
            }
            catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
                // Cliente desconectou antes de terminar
            }
        }
    }

    private static async Task ResponderTextoAsync(NetworkStream ns, int codigo, string motivo, string tipo, string corpo, bool soCabecalho = false)
    {
        byte[] dados = Encoding.UTF8.GetBytes(corpo);
        string cab = $"HTTP/1.1 {codigo} {motivo}\r\nContent-Type: {tipo}\r\nContent-Length: {dados.Length}\r\nConnection: close\r\n\r\n";
        byte[] cabBytes = Encoding.ASCII.GetBytes(cab);
        await ns.WriteAsync(cabBytes).ConfigureAwait(false);
        if (!soCabecalho) await ns.WriteAsync(dados).ConfigureAwait(false);
        await ns.FlushAsync().ConfigureAwait(false);
    }

    private async Task EnviarApkAsync(NetworkStream ns, string? rangeHeader, bool soCabecalho, string origem)
    {
        long total = _bytes;
        long ini = 0, fim = total - 1;
        bool parcial = false;
        if (!string.IsNullOrEmpty(rangeHeader) && rangeHeader.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
        {
            string[] faixa = rangeHeader["bytes=".Length..].Split('-');
            if (faixa.Length == 2 && long.TryParse(faixa[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long a) && a >= 0 && a < total)
            {
                ini = a;
                fim = long.TryParse(faixa[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long b) && b >= a ? Math.Min(b, total - 1) : total - 1;
                parcial = true;
            }
        }
        long tamEnvio = fim - ini + 1;
        string status = parcial ? "206 Partial Content" : "200 OK";
        string extra = parcial ? $"Content-Range: bytes {ini}-{fim}/{total}\r\n" : "";
        string cab = $"HTTP/1.1 {status}\r\nContent-Type: application/vnd.android.package-archive\r\n" +
                     $"Content-Disposition: attachment; filename=\"PS2Scan3D.apk\"\r\n" +
                     $"Accept-Ranges: bytes\r\n{extra}Content-Length: {tamEnvio}\r\nConnection: close\r\n\r\n";
        await ns.WriteAsync(Encoding.ASCII.GetBytes(cab)).ConfigureAwait(false);
        if (!soCabecalho)
        {
            await using var fs = new FileStream(_apkPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            fs.Position = ini;
            var buf = new byte[1 << 16];
            long falta = tamEnvio;
            while (falta > 0)
            {
                int n = await fs.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, falta)), _cts.Token).ConfigureAwait(false);
                if (n <= 0) break;
                await ns.WriteAsync(buf.AsMemory(0, n), _cts.Token).ConfigureAwait(false);
                falta -= n;
            }
            int d = Interlocked.Increment(ref _downloads);
            Mensagem?.Invoke($"APK v{_versionName} (build {_versionCode}) enviado para {origem} (envio #{d}).");
        }
        await ns.FlushAsync().ConfigureAwait(false);
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _tcp.Stop(); } catch (SocketException) { }
        try { _udp?.Dispose(); } catch (ObjectDisposedException) { }
        try { _lacoHttp.Wait(500); } catch (AggregateException) { }
        try { _lacoUdp?.Wait(500); } catch (AggregateException) { }
        _cts.Dispose();
    }
}
