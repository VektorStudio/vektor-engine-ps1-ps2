using System.Net;
using System.Net.Sockets;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Rede;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A aba 🌐 Rede &amp; Jogo Online da janela do PS2 (item 50e): o "online" do projeto ligado pela caixa e gravado no
/// ps2projeto.json (o build passa o REDE=sim), o servidor ligado pela aba recebendo um jogador de verdade pelo UDP do
/// próprio PC, e o REDE.CFG gravado num cartão (o mesmo texto do jogo).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2RedeStudioTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2rede_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2RedeStudioTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    /// <summary>RM2: a caixa do HTTPS grava o "https" no ps2projeto.json (o padrão, desligado, nem aparece) e o projeto
    /// com o HTTPS compila com o REDE=sim e o HTTPS=sim (o build de verdade, o mesmo do ▶ Jogar).</summary>
    [AvaloniaFact]
    public void AbaDaRedeLigaOHttpsDoProjeto()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoHttps");
        var w = new Ps2Window(p, _f);
        w.Show();
        w.FindControl<TabItem>("AbaTestar")!.IsSelected = true;
        w.FindControl<TabItem>("AbaRede")!.IsSelected = true;
        Dispatcher.UIThread.RunJobs();
        Assert.False(Ps2Projeto.Info(p)!.Https);
        Assert.DoesNotContain("\"https\"", File.ReadAllText(Path.Combine(p, "ps2projeto.json")), StringComparison.Ordinal);
        var caixa = w.GetLogicalDescendants().OfType<CheckBox>().First(x => x.Name == "HttpsBox");
        caixa.IsChecked = true;
        Assert.True(w.Vm!.Https);
        w.Vm.SalvarCommand.Execute(null);
        Assert.True(Ps2Projeto.Info(p)!.Https);
        Assert.Contains("\"https\": true", File.ReadAllText(Path.Combine(p, "ps2projeto.json")), StringComparison.Ordinal);
        w.Close();
        // o build de verdade: com o HTTPS, o curl e o wolfSSL entram (o -DPS2_HTTPS e o https.o com o curl no log do make)
        Ps2Build b = Ps2Projeto.Compilar(_f, p);
        Assert.True(b.Ok, string.Join("\n", b.Log.TakeLast(20)));
        Assert.Contains(b.Log, l => l.Contains("-DPS2_HTTPS", StringComparison.Ordinal) && l.Contains("https.c", StringComparison.Ordinal));
        Assert.Contains(b.Log, l => l.Contains("-lcurl", StringComparison.Ordinal) && l.Contains("-lwolfssl", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public void AbaDaRedeLigaOOnlineDoProjetoEOServidor()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoOnline");
        var w = new Ps2Window(p, _f);
        w.Show();
        w.FindControl<TabItem>("AbaTestar")!.IsSelected = true;
        w.FindControl<TabItem>("AbaRede")!.IsSelected = true; // só a aba aberta está na tela
        Dispatcher.UIThread.RunJobs();
        Ps2RedeViewModel rede = w.RedeVm!;
        // o online do projeto: a caixa liga, o 💾 Salvar grava (o padrão, desligado, nem aparece no json)
        Assert.False(Ps2Projeto.Info(p)!.Online);
        Assert.DoesNotContain("\"online\"", File.ReadAllText(Path.Combine(p, "ps2projeto.json")), StringComparison.Ordinal);
        var caixa = w.GetLogicalDescendants().OfType<CheckBox>().First(x => x.Name == "OnlineBox");
        caixa.IsChecked = true;
        Assert.True(w.Vm!.Online);
        w.Vm.SalvarCommand.Execute(null);
        Assert.True(Ps2Projeto.Info(p)!.Online);
        // o servidor: a porta 0 (o sistema escolhe), ligar, um jogador de verdade pelo UDP, a lista, parar
        rede.Porta = 0;
        rede.LigarCommand.Execute(null);
        Assert.True(rede.Ligado);
        Assert.True(rede.PortaAberta > 0);
        Assert.StartsWith("✔", rede.Status, StringComparison.Ordinal);
        using (var cli = new UdpClient(0))
        {
            var canal = new Ps2RedeCanal();
            var ola = new Ps2RedePacote(Ps2RedeTipo.Ola, Ps2RedePacote.SemId, Encoding.ASCII.GetBytes("ESTUDIO"));
            canal.Enviar(ola, true, 0);
            cli.Client.ReceiveTimeout = 5000;
            cli.Send(ola.Montar(), new IPEndPoint(IPAddress.Loopback, rede.PortaAberta));
            IPEndPoint? de = null;
            byte[] r = cli.Receive(ref de);
            Assert.Equal(Ps2RedeTipo.Ola, canal.Receber(r, 1)!.Tipo);
            var criar = new Ps2RedePacote(Ps2RedeTipo.Criar, 0, 3, 0, 0);
            canal.Enviar(criar, true, 2);
            cli.Send(criar.Montar(), new IPEndPoint(IPAddress.Loopback, rede.PortaAberta));
            cli.Receive(ref de);
        }
        rede.Atualizar();
        Assert.Equal("1 jogador", rede.Jogadores);
        Assert.Single(rede.Salas);
        Assert.Contains("Sala 01: 1/3 só o líder, líder ESTUDIO", rede.Salas[0].Texto, StringComparison.Ordinal);
        rede.PararCommand.Execute(null);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (rede.Ligado && sw.ElapsedMilliseconds < 5000) Dispatcher.UIThread.RunJobs(); // (o parar espera o laço do servidor)
        Assert.False(rede.Ligado);
        // o REDE.CFG pede um IP de verdade (o cartão do PCSX2 da engine não é mexido aqui)
        rede.ServidorCartao = "nao e ip";
        rede.GravarCartaoCommand.Execute(null);
        Assert.StartsWith("✖", rede.Status, StringComparison.Ordinal);
        w.Close();
    }

    [Fact]
    public void RedeCfgGravadoNoCartaoEhOTextoDoJogo()
    {
        string img = Path.Combine(_dir, "Mcd001.ps2");
        Ps2Cartao.Formatar().Salvar(img);
        var cfg = new Ps2RedeCfg { Servidor = IPAddress.Parse("192.0.2.252"), Porta = 47251, Nome = Ps2RedeCfg.NomeValido("faroleiro ç!") };
        cfg.GravarNoCartao(img);
        cfg.GravarNoCartao(img); // de novo, com a pasta já criada: troca o arquivo
        string texto = Encoding.ASCII.GetString(Ps2Cartao.Abrir(img).Ler("/PS2ENGINE/REDE.CFG"));
        // as mesmas linhas que o Rede_CfgTexto do rede.c escreve
        Assert.Contains("dhcp=1\n", texto, StringComparison.Ordinal);
        Assert.Contains("servidor=192.0.2.252\nporta=47251\nnome=FAROLEIRO\n", texto, StringComparison.Ordinal);
        var lido = Ps2RedeCfg.Ler(texto.Replace("\n", "\r\n", StringComparison.Ordinal) + "lixo\nip=192.0.2.256\n");
        Assert.Equal(("192.0.2.252", 47251, "FAROLEIRO", "192.168.0.80"), (lido.Servidor.ToString(), lido.Porta, lido.Nome, lido.Ip.ToString()));
    }

    /// <summary>RM5: o DNS e a velocidade da placa no REDE.CFG, com as mesmas linhas do Rede_CfgTexto do rede.c; a
    /// velocidade estranha e o DNS com 300 ficam o padrão, como no jogo.</summary>
    [Fact]
    public void RedeCfgTemODnsEAVelocidadeComoOJogo()
    {
        var cfg = new Ps2RedeCfg { Dhcp = false, Dns = IPAddress.Parse("1.1.1.1"), Dns2 = IPAddress.Parse("8.8.8.8"), Velocidade = "100full" };
        string texto = cfg.Texto();
        Assert.Contains("nome=JOGADOR\ndns=1.1.1.1\ndns2=8.8.8.8\nvelocidade=100full\n", texto, StringComparison.Ordinal);
        var lido = Ps2RedeCfg.Ler(texto);
        Assert.Equal(("1.1.1.1", "8.8.8.8", "100full"), (lido.Dns.ToString(), lido.Dns2.ToString(), lido.Velocidade));
        var ruim = Ps2RedeCfg.Ler("velocidade=1000full\ndns=300.1.1.1\n");
        Assert.Equal(("auto", "0.0.0.0"), (ruim.Velocidade, ruim.Dns.ToString()));
        Assert.Contains("dns=0.0.0.0\ndns2=0.0.0.0\nvelocidade=auto\n", new Ps2RedeCfg().Texto(), StringComparison.Ordinal);
    }
}
