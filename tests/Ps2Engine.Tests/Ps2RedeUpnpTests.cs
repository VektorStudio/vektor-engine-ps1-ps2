using System.Net;
using System.Net.Sockets;
using System.Text;
using Ps1Engine.Core.Ps2.Rede;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O UPnP do servidor (item 50b) sem mexer no roteador de verdade: a resposta do SSDP, a descrição do roteador e o SOAP
/// do AddPortMapping, com um "roteador" HTTP de mentira no próprio PC (127.0.0.1). Se o roteador de casa aceita, só se
/// sabe rodando o ps1cli ps2 servidor --upnp na rede do usuário.
/// </summary>
public sealed class Ps2RedeUpnpTests
{
    private const string Descricao = """
        <?xml version="1.0"?>
        <root xmlns="urn:schemas-upnp-org:device-1-0">
          <device>
            <deviceType>urn:schemas-upnp-org:device:InternetGatewayDevice:1</deviceType>
            <deviceList><device><deviceList><device>
              <serviceList>
                <service>
                  <serviceType>urn:schemas-upnp-org:service:WANIPConnection:1</serviceType>
                  <controlURL>/ctl/IPConn</controlURL>
                </service>
              </serviceList>
            </device></deviceList></device></deviceList>
          </device>
        </root>
        """;

    [Fact]
    public void LeOLocationDaRespostaDoSsdp()
    {
        string r = "HTTP/1.1 200 OK\r\nCACHE-CONTROL: max-age=120\r\nST: urn:schemas-upnp-org:device:InternetGatewayDevice:1\r\nLocation: http://192.168.0.1:5000/rootDesc.xml\r\n\r\n";
        Assert.Equal(new Uri("http://192.168.0.1:5000/rootDesc.xml"), Ps2RedeUpnp.LocalDe(r));
        Assert.Null(Ps2RedeUpnp.LocalDe("HTTP/1.1 200 OK\r\n\r\n"));
        Assert.Contains("ST: urn:schemas-upnp-org:device:InternetGatewayDevice:1", Ps2RedeUpnp.Busca(), StringComparison.Ordinal);
    }

    [Fact]
    public void AchaOControleDoWanIpConnection()
    {
        var c = Ps2RedeUpnp.ControleDe(Descricao, new Uri("http://192.168.0.1:5000/rootDesc.xml"))!.Value;
        Assert.Equal("urn:schemas-upnp-org:service:WANIPConnection:1", c.Servico);
        Assert.Equal(new Uri("http://192.168.0.1:5000/ctl/IPConn"), c.Controle);
        Assert.Null(Ps2RedeUpnp.ControleDe("<root/>", new Uri("http://x/")));
    }

    /// <summary>Um roteador de mentira: GET da descrição e POST do controle (status escolhido); guarda o último POST.</summary>
    private static async Task<(string Post, string Acao)> Roteador(TcpListener l, int statusPost, string corpoPost)
    {
        string post = "", acao = "";
        for (int k = 0; k < 2; k++)
        {
            using var c = await l.AcceptTcpClientAsync();
            using var s = c.GetStream();
            var buf = new byte[65536];
            int n = 0;
            string txt;
            while (true)
            {
                n += await s.ReadAsync(buf.AsMemory(n));
                txt = Encoding.UTF8.GetString(buf, 0, n);
                int fim = txt.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (fim < 0) continue;
                var m = System.Text.RegularExpressions.Regex.Match(txt, @"Content-Length:\s*(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                int corpo = m.Success ? int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
                if (Encoding.UTF8.GetByteCount(txt) - fim - 4 >= corpo) break;
            }
            string resp;
            if (txt.StartsWith("GET", StringComparison.Ordinal)) resp = Resposta(200, Descricao);
            else
            {
                post = txt[(txt.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..];
                acao = System.Text.RegularExpressions.Regex.Match(txt, "SOAPAction: *\"([^\"]+)\"", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Groups[1].Value;
                resp = Resposta(statusPost, corpoPost);
            }
            byte[] r = Encoding.UTF8.GetBytes(resp);
            await s.WriteAsync(r);
        }
        return (post, acao);
    }

    private static string Resposta(int status, string corpo) =>
        $"HTTP/1.1 {status} X\r\nContent-Type: text/xml\r\nContent-Length: {Encoding.UTF8.GetByteCount(corpo)}\r\nConnection: close\r\n\r\n{corpo}";

    [Fact]
    public async Task PedeOAddPortMappingUdpComOsCamposCertos()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        try
        {
            int porta = ((IPEndPoint)l.LocalEndpoint).Port;
            var rot = Roteador(l, 200, "<ok/>");
            var desc = new Uri($"http://127.0.0.1:{porta}/rootDesc.xml");
            var (ok, msg) = await Ps2RedeUpnp.PedirAsync(desc, s => Ps2RedeUpnp.SoapAbrir(s, 27200, "192.168.0.10", "PS2 Engine 27200"), "AddPortMapping");
            var (post, acao) = await rot;
            Assert.True(ok, msg);
            Assert.Equal("urn:schemas-upnp-org:service:WANIPConnection:1#AddPortMapping", acao);
            foreach (string campo in new[] { "<NewExternalPort>27200</NewExternalPort>", "<NewProtocol>UDP</NewProtocol>", "<NewInternalPort>27200</NewInternalPort>",
                                             "<NewInternalClient>192.168.0.10</NewInternalClient>", "<NewEnabled>1</NewEnabled>" })
                Assert.Contains(campo, post, StringComparison.Ordinal);
        }
        finally
        {
            l.Stop();
        }
    }

    [Fact]
    public async Task RoteadorQueRecusaDizOMotivo()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        try
        {
            int porta = ((IPEndPoint)l.LocalEndpoint).Port;
            const string erro = "<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\"><s:Body><s:Fault><detail><UPnPError xmlns=\"urn:schemas-upnp-org:control-1-0\"><errorCode>718</errorCode><errorDescription>ConflictInMappingEntry</errorDescription></UPnPError></detail></s:Fault></s:Body></s:Envelope>";
            var rot = Roteador(l, 500, erro);
            var (ok, msg) = await Ps2RedeUpnp.PedirAsync(new Uri($"http://127.0.0.1:{porta}/d.xml"), s => Ps2RedeUpnp.SoapFechar(s, 27200), "DeletePortMapping");
            await rot;
            Assert.False(ok);
            Assert.Contains("ConflictInMappingEntry", msg, StringComparison.Ordinal);
        }
        finally
        {
            l.Stop();
        }
    }
}
