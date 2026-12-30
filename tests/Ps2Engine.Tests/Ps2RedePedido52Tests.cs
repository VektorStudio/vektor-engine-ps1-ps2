using System.Net;
using System.Net.Sockets;
using System.Text;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Rede;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// As regras do pedido 52 para o online, do lado do PC: o servidor com o número de salas e de páginas escolhido, a
/// compensação de atraso de 500 ms, o envio juntado (vários pacotes de 32 bytes num datagrama, pelo UDP de verdade), o
/// orçamento da rede no IOP (os módulos do ps2sdk instalado contra os 384 KB) e a música do lobby escolhida no Studio.
/// </summary>
public sealed class Ps2RedePedido52Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2rede52_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2RedePedido52Tests() => Directory.CreateDirectory(_dir);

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

    private static byte[] Ola(Ps2RedeCanal c, string nome, int quadro)
    {
        var p = new Ps2RedePacote(Ps2RedeTipo.Ola, Ps2RedePacote.SemId, Encoding.ASCII.GetBytes(nome));
        c.Enviar(p, true, quadro);
        return p.Montar();
    }

    [Fact]
    public void PortaPadraoEhA27200()
    {
        Assert.Equal(27200, Ps2RedeServidor.PortaPadrao);
        Assert.Equal(27200, new Ps2RedeCfg().Porta);
    }

    [Fact]
    public void ServidorComMenosSalasEMenosPaginas()
    {
        var s = new Ps2RedeServidor(1, maxSalas: 5, paginas: 1);
        Assert.Equal((5, 1), (s.SalasMaximas, s.PaginasMaximas));
        for (int i = 0; i < 6; i++)
        {
            var c = new Ps2RedeCanal();
            string end = $"10.1.0.{i + 2}:1";
            s.Receber(end, Ola(c, "J" + i, 0));
            var p = new Ps2RedePacote(Ps2RedeTipo.Criar, (byte)i, 4, 0, 0);
            c.Enviar(p, true, 1);
            var r = s.Receber(end, p.Montar());
            var resp = r.Select(x => c.Receber(x.Bytes, 2)).First(x => x?.Tipo == Ps2RedeTipo.Criar)!;
            Assert.Equal(i < 5 ? (byte)Ps2RedeResposta.Ok : (byte)Ps2RedeResposta.SemSala, resp.D[1]);
        }
        // a lista: 5 salas, mas só 1 página de 3
        byte[] d = s.Lista(0, 0);
        Assert.Equal((5, 1), (d[1], d[2]));
    }

    [Fact]
    public void Compensacao500MsRebobinaOJogador()
    {
        var s = new Ps2RedeServidor(1);
        var ca = new Ps2RedeCanal();
        var cb = new Ps2RedeCanal();
        s.Receber("a:1", Ola(ca, "A", 0));
        s.Receber("b:1", Ola(cb, "B", 0));
        void Manda(Ps2RedeCanal c, string end, Ps2RedeTipo t, params byte[] d)
        {
            var p = new Ps2RedePacote(t, 0, d);
            c.Enviar(p, true, s.Quadro);
            s.Receber(end, p.Montar());
        }
        Manda(ca, "a:1", Ps2RedeTipo.Criar, 2, 0, 0);
        Manda(cb, "b:1", Ps2RedeTipo.Entrar, 0, 0);
        Manda(ca, "a:1", Ps2RedeTipo.Pronto, 1);
        Manda(cb, "b:1", Ps2RedeTipo.Pronto, 1);
        Manda(ca, "a:1", Ps2RedeTipo.Comecar);
        Assert.True(s.Sala(0)!.EmJogo);
        // o A anda 0,1 m por quadro em x, um estado a cada 3 quadros, por 2 s
        byte idA = s.Jogador("a:1")!.Id;
        for (int q = 0; q < 120; q++)
        {
            if (q % 3 == 0)
            {
                var p = new Ps2RedePacote(Ps2RedeTipo.Estado, idA);
                new Ps2RedeEstado { Tempo = (uint)q, X = q * 0.1f }.Por(p);
                ca.Enviar(p, false, q);
                s.Receber("a:1", p.Montar());
            }
            s.Passo();
        }
        // o servidor está no quadro 120; o último estado chegou no 117 (x = 11,7). Há 15 quadros (o 105): x = 10,5; mais de
        // 500 ms (300 quadros) fica nos 30 (o 90: x = 9,0, entre os guardados)
        float agora = s.Rebobinar(idA, 0)!.Value.X, meio = s.Rebobinar(idA, 15)!.Value.X, longe = s.Rebobinar(idA, 300)!.Value.X;
        Assert.InRange(agora, 11.7f - 1f / 64, 11.7f + 1f / 64);
        Assert.InRange(meio, 10.5f - 1f / 64, 10.5f + 1f / 64);
        Assert.InRange(longe, 9.0f - 1f / 64, 9.0f + 1f / 64);
        var hist = s.Jogador("a:1")!.Historico; // (guarda os 30 quadros antes do último estado que chegou)
        Assert.True(hist.All(h => hist[^1].Quadro - h.Quadro <= Ps2RedeServidor.HistoricoQuadros) && hist.Count == 11);
        Assert.Null(s.Rebobinar(99, 5));
    }

    [Fact]
    public void JuntarPoeAte16PacotesPorDatagrama()
    {
        var pacotes = Enumerable.Range(0, 20).Select(i => new Ps2RedePacote(Ps2RedeTipo.Estado, (byte)i).Montar()).ToList();
        var d = Ps2RedeServidorUdp.Juntar(pacotes);
        Assert.Equal([512, 128], d.Select(x => x.Length));
        Assert.Equal(19, Ps2RedePacote.Ler(d[1].AsSpan(96, 32))!.De);
    }

    [Fact]
    public async Task UdpDeVerdadeRecebeEMandaJuntado()
    {
        using var srv = new Ps2RedeServidorUdp(0, tick: 20);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var t = Task.Run(() => srv.Rodar(cts.Token));
        using var cli = new UdpClient(0);
        var canal = new Ps2RedeCanal();
        // um datagrama com dois pacotes (o OLA e um PING), como o lote do jogo
        byte[] ola = Ola(canal, "LOTE", 0);
        var ping = new Ps2RedePacote(Ps2RedeTipo.Ping, Ps2RedePacote.SemId, 7, 0, 0, 0);
        canal.Enviar(ping, false, 0);
        byte[] dois = [.. ola, .. ping.Montar()];
        await cli.SendAsync(dois, new IPEndPoint(IPAddress.Loopback, srv.Porta));
        var r = await cli.ReceiveAsync(cts.Token);
        // a resposta veio junta: o OLA e o PONG no mesmo datagrama
        Assert.Equal(64, r.Buffer.Length);
        var tipos = Enumerable.Range(0, 2).Select(k => canal.Receber(r.Buffer.AsSpan(32 * k, 32), 1)!.Tipo).ToList();
        Assert.Equal([Ps2RedeTipo.Ola, Ps2RedeTipo.Pong], tipos);
        Assert.Equal(2, srv.PacotesRecebidos);
        cts.Cancel();
        await t;
        Assert.True(srv.DatagramasMandados >= 1);
    }

    [Fact]
    public void ARedeCabeNos384KbDoIop()
    {
        string irx = Path.Combine(Raiz.Repo(), "tools", "ps2", "ps2dev", "ps2dev", "ps2sdk", "iop", "irx");
        Assert.True(Directory.Exists(irx), "falta o ps2dev (sh tools/ps2_setup/instalar.sh)");
        var m = Ps2RedeOrcamento.LerPasta(irx);
        Assert.Equal(5, m.Count);
        int total = m.Sum(x => x.Total);
        Assert.InRange(total, 100 * 1024, Ps2RedeOrcamento.LimiteKb * 1024);
        // o TCP/IP (o lwIP) é o maior: o texto e o bss dos buffers
        var tcp = m.Single(x => x.Arquivo == "ps2ip-nm.irx");
        Assert.True(tcp.Total == m.Max(x => x.Total) && tcp.Bss > 32 * 1024, Ps2RedeOrcamento.Resumo(m));
    }

    [Fact]
    public void MusicaDoLobbyVaiParaOIniciarDoScript()
    {
        string p = Path.Combine(_dir, "jogo");
        Directory.CreateDirectory(Path.Combine(p, Ps2Musica.PastaMusica));
        File.WriteAllBytes(Path.Combine(p, Ps2Musica.PastaMusica, "lobby.mid"), [0]);
        var problemas = new List<string>();
        string lua = Ps2Projeto.MusicaLobbyLua("lobby", p, problemas);
        Assert.Empty(problemas);
        Assert.Contains("ps2.musica_lobby(\"lobby\")", lua, StringComparison.Ordinal);
        Assert.Contains("local _iniciar_do_jogo = iniciar", lua, StringComparison.Ordinal);
        Assert.Equal("", Ps2Projeto.MusicaLobbyLua("", p, problemas));
        Assert.Equal("", Ps2Projeto.MusicaLobbyLua("nao_tem", p, problemas));
        Assert.Contains(problemas, x => x.Contains("nao_tem", StringComparison.Ordinal));
    }
}
