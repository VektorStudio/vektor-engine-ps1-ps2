using System.Globalization;
using System.Net;
using System.Text;

namespace Ps1Engine.Core.Ps2.Rede;

/// <summary>
/// O REDE.CFG do jogo (o mesmo texto do <c>rede.c</c>: uma opção por linha, "nome=valor"): o DHCP ou o IP fixo, o servidor
/// do PC, a porta e o nome do jogador. O jogo grava no cartão pelo teclado na tela; o Studio grava no cartão do PCSX2
/// para o teste (a pasta /PS2ENGINE).
/// </summary>
public sealed class Ps2RedeCfg
{
    public const string Arquivo = "REDE.CFG", Pasta = "/PS2ENGINE";

    public bool Dhcp { get; set; } = true;
    public IPAddress Ip { get; set; } = IPAddress.Parse("192.168.0.80");
    public IPAddress Mascara { get; set; } = IPAddress.Parse("255.255.255.0");
    public IPAddress Roteador { get; set; } = IPAddress.Parse("192.168.0.1");
    public IPAddress Servidor { get; set; } = IPAddress.Any;
    public int Porta { get; set; } = Ps2RedeServidor.PortaPadrao;
    public string Nome { get; set; } = "JOGADOR";
    /// <summary>RM5: o DNS do IP fixo (0.0.0.0 = nenhum; com o DHCP, o roteador manda o dele).</summary>
    public IPAddress Dns { get; set; } = IPAddress.Any;
    public IPAddress Dns2 { get; set; } = IPAddress.Any;
    /// <summary>RM5: a velocidade da placa, como o jogo grava: "auto", "10", "10full", "100" ou "100full".</summary>
    public string Velocidade { get; set; } = "auto";

    /// <summary>Os nomes da velocidade no REDE.CFG (os do <c>Rede_CfgVelocidade</c> do rede.c).</summary>
    public static readonly string[] Velocidades = ["auto", "10", "10full", "100", "100full"];

    public string Texto() => string.Create(CultureInfo.InvariantCulture,
        $"# REDE.CFG do jogo online (dhcp=1: o roteador da o IP)\ndhcp={(Dhcp ? 1 : 0)}\nip={Ip}\nmascara={Mascara}\nroteador={Roteador}\nservidor={Servidor}\nporta={Porta}\nnome={NomeValido(Nome)}\n" +
        $"dns={Dns}\ndns2={Dns2}\nvelocidade={(Velocidades.Contains(Velocidade) ? Velocidade : "auto")}\n");

    /// <summary>O nome como o jogo aceita: até 12 letras do teclado da tela (A-Z, 0-9, . - _ e espaço), em maiúsculas.</summary>
    public static string NomeValido(string nome)
    {
        ArgumentNullException.ThrowIfNull(nome);
        var sb = new StringBuilder();
        foreach (char c in nome.ToUpperInvariant())
            if (sb.Length < 12 && (c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '-' or '_' or ' ')) sb.Append(c);
        string n = sb.ToString().Trim(); // (o jogo tira o espaço do fim da linha ao ler)
        return n.Length > 0 ? n : "JOGADOR";
    }

    /// <summary>Lê o texto como o jogo: o que faltar fica o padrão, a linha estranha é ignorada.</summary>
    public static Ps2RedeCfg Ler(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var c = new Ps2RedeCfg();
        foreach (string bruta in texto.Split('\n'))
        {
            string l = bruta.TrimEnd('\r', ' ');
            int i = l.IndexOf('=', StringComparison.Ordinal);
            if (l.StartsWith('#') || i < 0) continue;
            string k = l[..i], v = l[(i + 1)..];
            static IPAddress? Ip4(string v) => IPAddress.TryParse(v, out var a) && a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && v.Count(x => x == '.') == 3 ? a : null;
            switch (k)
            {
                case "dhcp": c.Dhcp = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int d) && d != 0; break;
                case "ip": c.Ip = Ip4(v) ?? c.Ip; break;
                case "mascara": c.Mascara = Ip4(v) ?? c.Mascara; break;
                case "roteador": c.Roteador = Ip4(v) ?? c.Roteador; break;
                case "servidor": c.Servidor = Ip4(v) ?? c.Servidor; break;
                case "porta":
                    if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int p) && p is > 0 and < 65536) c.Porta = p;
                    break;
                case "nome":
                    if (v.Length > 0) c.Nome = v.Length > 12 ? v[..12] : v;
                    break;
                case "dns": c.Dns = Ip4(v) ?? c.Dns; break;
                case "dns2": c.Dns2 = Ip4(v) ?? c.Dns2; break;
                case "velocidade":
                    if (Velocidades.Contains(v)) c.Velocidade = v; // (o nome estranho fica "auto", como no jogo)
                    break;
            }
        }
        return c;
    }

    /// <summary>Grava no cartão (a imagem .ps2 do PCSX2), na pasta do jogo (cria se não tem).</summary>
    public void GravarNoCartao(string imagem)
    {
        var c = Ps2Cartao.Abrir(imagem);
        if (!c.Existe(Pasta)) c.CriarPasta(Pasta);
        c.Gravar(Pasta + "/" + Arquivo, Encoding.ASCII.GetBytes(Texto()));
        c.Salvar(imagem);
    }
}
