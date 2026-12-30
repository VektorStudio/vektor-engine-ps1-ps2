using System.Net;
using System.Net.Sockets;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Rede;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// DS11 d (20/11/2026): o PCSX2 com o multitap e com a rede pelo ▶ Jogar (as caixas começam como o projeto) e o
/// analisador de rede dentro da 🌐 Rede: ligado, ele repassa ao servidor e conta os datagramas; desligado, solta a porta.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2PcsxRedeStudioTests : IDisposable
{
    private readonly string _dir = Path.Combine(Raiz.Repo(), "build", "ps2pcsxrede_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2PcsxRedeStudioTests() => Directory.CreateDirectory(_dir);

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

    private static T Achar<T>(Control raiz, string nome) where T : Control =>
        Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(raiz).OfType<T>().First(c => c.Name == nome);

    [Fact]
    public void AsCaixasDoPcsx2ComecamComoOProjeto()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoMultitap");
        Ps2ProjetoInfo i = Ps2Projeto.Info(p)!;
        i.Multitap = true;
        i.Online = true;
        Ps2Projeto.Salvar(p, i);
        var vm = new Ps2ProjetoViewModel(p, _f);
        Assert.True(vm.Pcsx2Multitap);
        Assert.True(vm.Pcsx2Rede);
        string q = Ps2Projeto.Criar(_f, _dir, "JogoSimples");
        var vm2 = new Ps2ProjetoViewModel(q, _f);
        Assert.False(vm2.Pcsx2Multitap);
        Assert.False(vm2.Pcsx2Rede);
    }

    [AvaloniaFact]
    public async Task OAnalisadorRepassaAoServidorEContaOsDatagramas()
    {
        // um "servidor" de mentira que só devolve o que recebe
        using var servidor = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        int portaServidor = ((IPEndPoint)servidor.Client.LocalEndPoint!).Port;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        Task eco = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                try
                {
                    UdpReceiveResult r = await servidor.ReceiveAsync(cts.Token);
                    await servidor.SendAsync(r.Buffer, r.RemoteEndPoint, cts.Token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        });

        var painel = new Ps2AnalisadorRedePanel();
        var w = new Window { Content = painel };
        w.Show();
        try
        {
            Achar<ComboBox>(painel, "AnalisadorPerfilCombo").SelectedItem = "limpa";
            Assert.Equal(0, painel.Condicoes().Perda);
            int porta;
            using (var livre = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0))) porta = ((IPEndPoint)livre.Client.LocalEndPoint!).Port;
            Achar<NumericUpDown>(painel, "AnalisadorPorta").Value = porta;
            Achar<TextBox>(painel, "AnalisadorServidorBox").Text = $"127.0.0.1:{portaServidor}";
            Assert.Null(painel.Ligar());

            using var jogo = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            byte[] pacote = new byte[32];
            for (int k = 0; k < 5; k++) await jogo.SendAsync(pacote, new IPEndPoint(IPAddress.Loopback, porta));
            using var espera = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            UdpReceiveResult volta = await jogo.ReceiveAsync(espera.Token);
            Assert.Equal(32, volta.Buffer.Length); // passou pelo analisador, foi ao servidor e voltou

            painel.Desligar();
            await painel.Rodando.WaitAsync(TimeSpan.FromSeconds(10));
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Contains("PS2 → servidor: 5 datagramas", painel.Relatorio, StringComparison.Ordinal);
        }
        finally
        {
            painel.Desligar();
            w.Close();
            cts.Cancel();
            await eco;
        }
    }
}
