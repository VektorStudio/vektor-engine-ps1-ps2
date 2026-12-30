using System.Net;
using System.Net.Sockets;
using System.Text;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Ps2.Rede;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O analisador de rede (<c>ps1cli ps2 analisador</c>): a rede de teste sem relógio, e um UDP de verdade entre um cliente, o
/// analisador e o servidor do jogo. E o verificador de regras num projeto de PS2.
/// </summary>
public sealed class Ps2RedeAnalisadorTests
{
    private static byte[] Pacote(Ps2RedeTipo tipo = Ps2RedeTipo.Estado, byte numero = 0)
    {
        var p = new Ps2RedePacote(tipo, 1);
        p.D[Ps2RedePacote.Dados - 1] = numero;
        return p.Montar();
    }

    [Fact]
    public void AMesmaSementeDaOMesmoResultado()
    {
        var c = new Ps2RedeCondicoes(Perda: 20, Duplicar: 10, Reordenar: 10, Corromper: 10, AtrasoMs: 5, VariacaoMs: 30, Semente: 42);
        string Rodar()
        {
            var caos = new Ps2RedeCaos(c, new Ps2RedeSentido());
            var sb = new StringBuilder();
            for (int i = 0; i < 500; i++)
                foreach (var (b, t) in caos.Passar(Pacote(), i * 16)) sb.Append(Convert.ToHexString(b)).Append('@').Append(t).Append(';');
            return sb.ToString();
        }
        Assert.Equal(Rodar(), Rodar());
    }

    [Fact]
    public void AsPorcentagensBatemEBitTrocadoSempreCaiNoCrc()
    {
        var s = new Ps2RedeSentido();
        var caos = new Ps2RedeCaos(new Ps2RedeCondicoes(Perda: 10, Duplicar: 5, Corromper: 100, Semente: 7), s);
        const int n = 20000;
        int entregas = 0;
        for (int i = 0; i < n; i++)
        {
            foreach (var (b, _) in caos.Passar(Pacote(), i))
            {
                entregas++;
                Assert.Null(Ps2RedePacote.Ler(b));
            }
        }
        Assert.InRange(s.Perdidos, n * 8 / 100, n * 12 / 100);
        Assert.InRange(s.Duplicados, (n - s.Perdidos) * 3 / 100, (n - s.Perdidos) * 7 / 100);
        Assert.Equal(n - s.Perdidos, s.Corrompidos);
        Assert.Equal(n - s.Perdidos + s.Duplicados, entregas);
    }

    [Fact]
    public void SemNadaDeclaradoPassaIgualENaHora()
    {
        var caos = new Ps2RedeCaos(new Ps2RedeCondicoes(), new Ps2RedeSentido());
        byte[] p = Pacote();
        var (b, t) = Assert.Single(caos.Passar(p, 100));
        Assert.Equal(p, b);
        Assert.Equal(100, t);
    }

    [Fact]
    public void ABandaLimitadaEspacaECortaAFilaCheia()
    {
        var s = new Ps2RedeSentido();
        var caos = new Ps2RedeCaos(new Ps2RedeCondicoes(BandaKBps: 1), s); // 1 KB/s = 1 byte por milissegundo
        var d = new byte[320];
        long a = Assert.Single(caos.Passar(d, 0)).EntregarEm, b = Assert.Single(caos.Passar(d, 0)).EntregarEm;
        Assert.Equal(320, a);
        Assert.Equal(640, b);
        Assert.Empty(caos.Passar(d, 0)); // a próxima esperaria 640 ms: passa dos 500 da fila
        Assert.Equal(1, s.CortadosPelaBanda);
    }

    [Fact]
    public void OPerfilTemOsNumerosDoAutotesteDoJogo()
    {
        Assert.Equal(10, Ps2RedeCondicoes.DoPerfil("casa")!.Perda);
        Assert.Equal(25, Ps2RedeCondicoes.DoPerfil("RUIM")!.Perda);
        Ps2RedeCondicoes p52 = Ps2RedeCondicoes.DoPerfil("pedido52")!;
        Assert.Equal((2, 15, 80), (p52.Perda, p52.AtrasoMs, p52.AtrasoMs + p52.VariacaoMs));
        Assert.Null(Ps2RedeCondicoes.DoPerfil("nada"));
    }

    [Fact]
    public void AContagemSeparaTiposInvalidosEReenvios()
    {
        var s = new Ps2RedeSentido();
        byte[] frase = Pacote(Ps2RedeTipo.Frase, 9);
        s.Registrar("a", frase, 0);
        s.Registrar("a", frase, 100);    // reenvio
        s.Registrar("b", frase, 100);    // outro jogador: não é reenvio
        s.Registrar("a", frase, 5000);   // o número deu a volta depois de muito tempo: não é reenvio
        byte[] estado = Pacote();
        s.Registrar("a", estado, 0);
        s.Registrar("a", estado, 1);     // sem confirmação: repetir não é reenvio
        byte[] ruim = Pacote();
        ruim[10] ^= 1;
        s.Registrar("a", ruim, 2);
        s.Registrar("a", new byte[5], 3);
        Assert.Equal(1, s.Reenvios);
        Assert.Equal(4, s.PorTipo[(int)Ps2RedeTipo.Frase]);
        Assert.Equal(2, s.PorTipo[(int)Ps2RedeTipo.Estado]);
        Assert.Equal(2, s.Invalidos);
    }

    [Fact]
    public void ODatagramaJuntadoContaCadaPacote()
    {
        var s = new Ps2RedeSentido();
        s.Registrar("a", [.. Pacote(), .. Pacote(Ps2RedeTipo.Ping), .. Pacote(Ps2RedeTipo.Pong)], 0);
        Assert.Equal((1, 3, 96), (s.Datagramas, s.Pacotes, s.Bytes));
    }

    [Fact]
    public void OGraficoVaiDoMenorAoMaior()
    {
        Assert.Equal("▁▄█", Ps2RedeAnalisador.Grafico([0, 50, 100], 100));
        Assert.Equal("█", Ps2RedeAnalisador.Grafico([500], 100));
    }

    /// <summary>Roda um servidor de verdade e o analisador na frente dele, com um cliente UDP (o papel do PS2).</summary>
    private static async Task ComRede(Ps2RedeCondicoes c, Func<UdpClient, IPEndPoint, Ps2RedeAnalisador, Ps2RedeServidorUdp, CancellationToken, Task> teste)
    {
        using var srv = new Ps2RedeServidorUdp(0);
        using var ana = new Ps2RedeAnalisador(0, new IPEndPoint(IPAddress.Loopback, srv.Porta), c);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var parar = new CancellationTokenSource();
        Task a = Task.Run(() => srv.Rodar(parar.Token)), b = Task.Run(() => ana.Rodar(parar.Token));
        using var cli = new UdpClient(0);
        try
        {
            await teste(cli, new IPEndPoint(IPAddress.Loopback, ana.Porta), ana, srv, cts.Token);
        }
        finally
        {
            await parar.CancelAsync();
            await Task.WhenAll(a, b);
        }
    }

    private static byte[] Ola()
    {
        var canal = new Ps2RedeCanal();
        var p = new Ps2RedePacote(Ps2RedeTipo.Ola, Ps2RedePacote.SemId, Encoding.ASCII.GetBytes("PCTESTE"));
        canal.Enviar(p, true, 0);
        return p.Montar();
    }

    [Fact]
    public async Task UmUdpDeVerdadePassaPeloAnalisadorEVoltaDoServidor()
    {
        await ComRede(new Ps2RedeCondicoes(), async (cli, ep, ana, srv, ct) =>
        {
            await cli.SendAsync(Ola(), ep, ct);
            var r = await cli.ReceiveAsync(ct);
            Assert.Equal(ep.Port, r.RemoteEndPoint.Port); // a resposta vem do analisador, não do servidor direto
            Assert.NotEqual(srv.Porta, r.RemoteEndPoint.Port);
            Ps2RedePacote p = Assert.IsType<Ps2RedePacote>(Ps2RedePacote.Ler(r.Buffer.AsSpan(0, Ps2RedePacote.Tamanho)));
            Assert.Equal(Ps2RedeTipo.Ola, p.Tipo);
            Assert.NotEqual(Ps2RedePacote.SemId, p.D[0]);
        });
    }

    [Fact]
    public async Task OServidorRecusaOQueOAnalisadorQuebra()
    {
        await ComRede(new Ps2RedeCondicoes(Corromper: 100), async (cli, ep, ana, srv, ct) =>
        {
            await cli.SendAsync(Ola(), ep, ct);
            using var espera = CancellationTokenSource.CreateLinkedTokenSource(ct);
            espera.CancelAfter(600);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await cli.ReceiveAsync(espera.Token));
            Assert.Equal(1, ana.Sobe.Corrompidos);
            Assert.Equal(0, srv.Ler(x => x.Jogadores.Count));
        });
    }

    [Fact]
    public async Task ComPerdaOReenvioChegaEApareceNaContagem()
    {
        await ComRede(new Ps2RedeCondicoes(Perda: 50, Semente: 5), async (cli, ep, ana, srv, ct) =>
        {
            byte[] ola = Ola();
            UdpReceiveResult? r = null;
            for (int i = 0; i < 60 && r == null; i++)
            {
                await cli.SendAsync(ola, ep, ct);
                using var espera = CancellationTokenSource.CreateLinkedTokenSource(ct);
                espera.CancelAfter(50);
                try
                {
                    r = await cli.ReceiveAsync(espera.Token);
                }
                catch (OperationCanceledException)
                {
                    // perdeu: manda de novo, como o canal do jogo
                }
            }
            Assert.NotNull(r);
            Assert.True(ana.Sobe.Datagramas >= 1);
            if (ana.Sobe.Datagramas > 1) Assert.True(ana.Sobe.Reenvios > 0, "o Ola repetido conta como reenvio");
        });
    }

    [Fact]
    public void AsRegrasReconhecemOProjetoDePs2()
    {
        string dir = Path.Combine(Path.GetTempPath(), "regras_ps2_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "ps2projeto.json"), "{}");
            RelatorioRegras r = RegrasClassicas.Verificar(dir);
            Assert.Equal("PS2", r.Console);
            Assert.Equal((640, 448, 11946), (r.Limites.Largura, r.Limites.Altura, r.Limites.Primitivas));
            Assert.Empty(r.Achados);
            File.WriteAllText(Path.Combine(dir, "jogo2d.json"), "{}");
            Assert.Equal(320, RegrasClassicas.Verificar(dir).Limites.Largura);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
