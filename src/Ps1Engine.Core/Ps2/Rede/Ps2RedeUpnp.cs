using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;

namespace Ps1Engine.Core.Ps2.Rede;

/// <summary>
/// Abre (e fecha) a porta UDP do servidor no roteador pelo UPnP (o "Internet Gateway Device" da UPnP Forum): procura o
/// roteador pelo SSDP (o M-SEARCH em 239.255.255.250:1900), lê a descrição dele (o LOCATION), acha o serviço
/// WANIPConnection (ou WANPPPConnection) e pede o AddPortMapping pelo SOAP. Só funciona se o roteador tiver o UPnP ligado;
/// atrás de CGNAT (o IP de fora é da operadora, comum no Brasil) a porta abre no roteador mas não chega da internet: aí só
/// um servidor público resolve, que o projeto não tem (decisão do usuário de 17/10).
/// </summary>
public static class Ps2RedeUpnp
{
    private static readonly string[] Servicos =
    [
        "urn:schemas-upnp-org:service:WANIPConnection:2", "urn:schemas-upnp-org:service:WANIPConnection:1",
        "urn:schemas-upnp-org:service:WANPPPConnection:1",
    ];

    /// <summary>O M-SEARCH do SSDP que procura o roteador.</summary>
    public static string Busca() =>
        "M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: urn:schemas-upnp-org:device:InternetGatewayDevice:1\r\n\r\n";

    /// <summary>O LOCATION de uma resposta do SSDP (null se não tem).</summary>
    public static Uri? LocalDe(string resposta)
    {
        ArgumentNullException.ThrowIfNull(resposta);
        foreach (string linha in resposta.Split("\r\n"))
        {
            int i = linha.IndexOf(':', StringComparison.Ordinal);
            if (i > 0 && linha[..i].Trim().Equals("LOCATION", StringComparison.OrdinalIgnoreCase) &&
                Uri.TryCreate(linha[(i + 1)..].Trim(), UriKind.Absolute, out var u))
                return u;
        }
        return null;
    }

    /// <summary>Na descrição do roteador, o serviço de conexão e o endereço do controle (relativo à descrição).</summary>
    public static (string Servico, Uri Controle)? ControleDe(string xml, Uri descricao)
    {
        ArgumentNullException.ThrowIfNull(descricao);
        XDocument doc = XDocument.Parse(xml);
        foreach (string tipo in Servicos)
            foreach (var s in doc.Descendants().Where(e => e.Name.LocalName == "service"))
            {
                string? st = s.Elements().FirstOrDefault(e => e.Name.LocalName == "serviceType")?.Value.Trim();
                string? cu = s.Elements().FirstOrDefault(e => e.Name.LocalName == "controlURL")?.Value.Trim();
                if (st == tipo && !string.IsNullOrEmpty(cu)) return (tipo, new Uri(descricao, cu));
            }
        return null;
    }

    /// <summary>O corpo SOAP do AddPortMapping (UDP, a mesma porta fora e dentro, sem prazo).</summary>
    public static string SoapAbrir(string servico, int porta, string ipLocal, string descricao) =>
        Soap(servico, "AddPortMapping",
            $"<NewRemoteHost></NewRemoteHost><NewExternalPort>{porta}</NewExternalPort><NewProtocol>UDP</NewProtocol>" +
            $"<NewInternalPort>{porta}</NewInternalPort><NewInternalClient>{ipLocal}</NewInternalClient><NewEnabled>1</NewEnabled>" +
            $"<NewPortMappingDescription>{System.Security.SecurityElement.Escape(descricao)}</NewPortMappingDescription><NewLeaseDuration>0</NewLeaseDuration>");

    public static string SoapFechar(string servico, int porta) =>
        Soap(servico, "DeletePortMapping", $"<NewRemoteHost></NewRemoteHost><NewExternalPort>{porta}</NewExternalPort><NewProtocol>UDP</NewProtocol>");

    private static string Soap(string servico, string acao, string args) =>
        "<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\">" +
        $"<s:Body><u:{acao} xmlns:u=\"{servico}\">{args}</u:{acao}></s:Body></s:Envelope>";

    /// <summary>Procura o roteador pelo SSDP (espera até o tempo dado). null = nenhum respondeu (o UPnP desligado ou sem roteador).</summary>
    public static Uri? Descobrir(TimeSpan espera) => DescobrirComIp(espera)?.Descricao;

    /// <summary>
    /// Procura o roteador pelo SSDP por <b>cada placa de rede</b> ligada (DT-161, 24/10): com várias placas (as virtuais do
    /// WSL, do Hyper-V, de VPN), o multicast mandado pela placa que o Windows escolhe não chegava ao roteador (medido no
    /// PC do usuário: 7 placas, só 1 com resposta). Devolve a descrição do roteador e o IP da placa que falou com ele (o
    /// que o AddPortMapping tem de pedir como destino).
    /// </summary>
    public static (Uri Descricao, IPAddress Ip)? DescobrirComIp(TimeSpan espera)
    {
        byte[] b = Encoding.ASCII.GetBytes(Busca());
        var grupo = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900);
        var socks = new List<(Socket S, IPAddress Ip)>();
        try
        {
            foreach (IPAddress ip in Ipv4Locais())
            {
                var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                try
                {
                    s.Bind(new IPEndPoint(ip, 0));
                    s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, ip.GetAddressBytes());
                    s.SendTo(b, grupo);
                    s.SendTo(b, grupo);
                    socks.Add((s, ip));
                }
                catch (SocketException)
                {
                    s.Dispose(); // a placa que não manda multicast fica de fora
                }
            }
            var buf = new byte[4096];
            DateTime fim = DateTime.UtcNow + espera;
            while (DateTime.UtcNow < fim && socks.Count > 0)
            {
                var prontos = socks.Select(x => x.S).ToList();
                Socket.Select(prontos, null, null, 100_000);
                foreach (Socket s in prontos)
                {
                    int n = s.Receive(buf);
                    if (LocalDe(Encoding.ASCII.GetString(buf, 0, n)) is { } u) return (u, socks.First(x => x.S == s).Ip);
                }
            }
            return null;
        }
        finally
        {
            foreach (var (s, _) in socks) s.Dispose();
        }
    }

    /// <summary>Os IPv4 das placas de rede ligadas (sem a de loopback).</summary>
    private static IEnumerable<IPAddress> Ipv4Locais() =>
        System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up &&
                        n.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
            .Distinct();

    /// <summary>Lê a descrição e manda a ação SOAP. (ok, a mensagem para o usuário).</summary>
    public static async Task<(bool Ok, string Mensagem)> PedirAsync(Uri descricao, Func<string, string> corpo, string acao, HttpClient? http = null)
    {
        ArgumentNullException.ThrowIfNull(corpo);
        bool meu = http is null;
        http ??= new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        try
        {
            string xml = await http.GetStringAsync(descricao).ConfigureAwait(false);
            if (ControleDe(xml, descricao) is not { } c) return (false, "o roteador respondeu, mas não tem o serviço WANIPConnection/WANPPPConnection");
            using var req = new HttpRequestMessage(HttpMethod.Post, c.Controle) { Content = new StringContent(corpo(c.Servico), Encoding.UTF8, "text/xml") };
            req.Headers.TryAddWithoutValidation("SOAPAction", $"\"{c.Servico}#{acao}\"");
            using var r = await http.SendAsync(req).ConfigureAwait(false);
            string txt = await r.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (r.IsSuccessStatusCode) return (true, $"o roteador aceitou o {acao} ({c.Servico})");
            string? erro = XmlValor(txt, "errorDescription") ?? XmlValor(txt, "errorCode");
            return (false, $"o roteador recusou o {acao} ({(int)r.StatusCode}{(erro is null ? "" : ": " + erro)})");
        }
        catch (HttpRequestException e)
        {
            return (false, "não falou com o roteador: " + e.Message);
        }
        catch (TaskCanceledException)
        {
            return (false, "o roteador não respondeu a tempo");
        }
        finally
        {
            if (meu) http.Dispose();
        }
    }

    private static string? XmlValor(string xml, string nome)
    {
        try
        {
            return XDocument.Parse(xml).Descendants().FirstOrDefault(e => e.Name.LocalName == nome)?.Value;
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
    }

    /// <summary>Abre a porta UDP no roteador (procura, lê, pede). O ipLocal é o do PC na rede de casa.</summary>
    public static async Task<(bool Ok, string Mensagem)> AbrirAsync(int porta, string ipLocal)
    {
        if (DescobrirComIp(TimeSpan.FromSeconds(3)) is not { } d) return (false, "nenhum roteador com UPnP respondeu (o UPnP do roteador pode estar desligado)");
        // o destino é o IP da placa que falou com o roteador (DT-161: o 1º IP da lista podia ser o de uma placa virtual)
        string destino = d.Ip.ToString();
        return await PedirAsync(d.Descricao, s => SoapAbrir(s, porta, destino, "Vektor Engine " + porta.ToString(CultureInfo.InvariantCulture)), "AddPortMapping").ConfigureAwait(false);
    }

    public static async Task<(bool Ok, string Mensagem)> FecharAsync(int porta)
    {
        if (Descobrir(TimeSpan.FromSeconds(3)) is not { } d) return (false, "nenhum roteador com UPnP respondeu");
        return await PedirAsync(d, s => SoapFechar(s, porta), "DeletePortMapping").ConfigureAwait(false);
    }
}
