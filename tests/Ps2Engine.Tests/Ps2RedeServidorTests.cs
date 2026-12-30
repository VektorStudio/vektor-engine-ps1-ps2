using System.Net;
using System.Net.Sockets;
using System.Text;
using Ps1Engine.Core.Ps2.Rede;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O servidor do jogo online (item 50b) com clientes simulados: cada cliente tem o canal dele (o mesmo do jogo) e fala com
/// a regra do servidor por uma rede de mentira (com perda, quando o teste pede). E um teste com o UDP de verdade no PC.
/// </summary>
public sealed class Ps2RedeServidorTests
{
    /// <summary>A rede de mentira: os clientes, o servidor e a perda (0 a 100%).</summary>
    private sealed class Rede
    {
        public Ps2RedeServidor S { get; } = new(semente: 7);
        public int Perda { get; set; }
        private readonly Random _sorte = new(11);
        public List<Cliente> Clientes { get; } = new();

        public Cliente Novo(string nome = "J", ushort item = 0, ushort qtd = 0)
        {
            var c = new Cliente(this, $"10.0.0.{Clientes.Count + 2}:5000");
            Clientes.Add(c);
            var d = new byte[19];
            Encoding.ASCII.GetBytes(nome).CopyTo(d, 0);
            d[12] = (byte)item;
            d[13] = (byte)(item >> 8);
            d[14] = (byte)qtd;
            d[15] = (byte)(qtd >> 8);
            c.Mandar(Ps2RedeTipo.Ola, d);
            Rodar(30);
            Assert.NotEqual(Ps2RedePacote.SemId, c.Id);
            return c;
        }

        public void Entregar(List<Ps2RedeSaida> sai)
        {
            foreach (var s in sai)
                if (_sorte.Next(100) >= Perda) Clientes.First(c => c.Endereco == s.Para).Chegou(s.Bytes);
        }

        public void ParaServidor(string de, byte[] b)
        {
            if (_sorte.Next(100) >= Perda) Entregar(S.Receber(de, b));
        }

        /// <summary>n quadros: o servidor e os clientes reenviam o que falta; quem estiver vivo manda um ping (o ack).</summary>
        public void Rodar(int n, bool vivos = true)
        {
            for (int q = 0; q < n; q++)
            {
                Entregar(S.Passo());
                foreach (var c in Clientes.Where(c => c.Ligado))
                {
                    c.Quadro++;
                    while (c.Canal.Reenviar(c.Quadro) is { } r) ParaServidor(c.Endereco, r.Montar());
                    if (vivos && c.Quadro % 6 == 0) c.Mandar(Ps2RedeTipo.Ping, new byte[4], confiavel: false);
                }
            }
        }
    }

    private sealed class Cliente(Rede rede, string endereco)
    {
        public string Endereco { get; } = endereco;
        public Ps2RedeCanal Canal { get; } = new();
        public int Quadro { get; set; }
        public bool Ligado { get; set; } = true;
        public byte Id { get; private set; } = Ps2RedePacote.SemId;
        public List<Ps2RedePacote> Recebidos { get; } = new();
        public Ps2RedePacote? Ultimo(Ps2RedeTipo t) => Recebidos.LastOrDefault(p => p.Tipo == t);

        public void Mandar(Ps2RedeTipo t, byte[] dados, bool confiavel = true)
        {
            var p = new Ps2RedePacote(t, Id, dados);
            Assert.True(Canal.Enviar(p, confiavel, Quadro));
            rede.ParaServidor(Endereco, p.Montar());
        }

        public void Chegou(byte[] b)
        {
            if (!Ligado || Canal.Receber(b, Quadro) is not { } p) return;
            if (p.Tipo == Ps2RedeTipo.Ola) Id = p.D[0];
            Recebidos.Add(p);
        }

        public byte Criar(int vagas = 4, byte senha = 0, bool temSenha = false)
        {
            Mandar(Ps2RedeTipo.Criar, [(byte)vagas, senha, (byte)(temSenha ? 1 : 0)]);
            rede.Rodar(40);
            var r = Ultimo(Ps2RedeTipo.Criar)!;
            Assert.Equal((byte)Ps2RedeResposta.Ok, r.D[1]);
            return r.D[0];
        }

        public Ps2RedeResposta Entrar(int sala, byte senha = 0)
        {
            Recebidos.RemoveAll(p => p.Tipo == Ps2RedeTipo.Entrar);
            Mandar(Ps2RedeTipo.Entrar, [(byte)sala, senha]);
            rede.Rodar(40);
            return (Ps2RedeResposta)Ultimo(Ps2RedeTipo.Entrar)!.D[1];
        }

        public byte[] Lista(int pagina, int filtro)
        {
            Recebidos.RemoveAll(p => p.Tipo == Ps2RedeTipo.Lista);
            Mandar(Ps2RedeTipo.Lista, [(byte)pagina, (byte)filtro]);
            rede.Rodar(40);
            return Ultimo(Ps2RedeTipo.Lista)!.D;
        }

        public void Estado(float x, float z, uint t)
        {
            var p = new Ps2RedePacote(Ps2RedeTipo.Estado, Id);
            new Ps2RedeEstado { Tempo = t, X = x, Z = z, Hp = 100 }.Por(p);
            Canal.Enviar(p, false, Quadro);
            rede.ParaServidor(Endereco, p.Montar());
        }
    }

    /// <summary>DT-163: o item do cartão de cada jogador vai no OLA (d[12..15]) e volta no RP_NOME (d[13..16]) para todos
    /// da sala: quem entra recebe o dos outros, e os outros recebem o dele (o nome continua nos 12 bytes de antes).</summary>
    [Fact]
    public void OItemDoCartaoVaiComONomeParaASala()
    {
        var r = new Rede();
        var a = r.Novo("FAROLEIRO", item: 2, qtd: 1);
        var b = r.Novo("VISITA", item: 0x1234, qtd: 300);
        byte sala = a.Criar();
        Assert.Equal(Ps2RedeResposta.Ok, b.Entrar(sala));
        r.Rodar(30);
        static (string Nome, int Item, int Qtd) Ler(Ps2RedePacote p) =>
            (Encoding.ASCII.GetString(p.D, 1, 12).TrimEnd('\0'), p.D[13] | p.D[14] << 8, p.D[15] | p.D[16] << 8);
        var deA = b.Recebidos.Where(p => p.Tipo == Ps2RedeTipo.Nome && p.D[0] == a.Id).Select(Ler).ToList();
        var deB = a.Recebidos.Where(p => p.Tipo == Ps2RedeTipo.Nome && p.D[0] == b.Id).Select(Ler).ToList();
        Assert.Contains(("FAROLEIRO", 2, 1), deA);
        Assert.Contains(("VISITA", 0x1234, 300), deB);
        Assert.Equal((ushort)0x1234, r.S.Jogadores.First(j => j.Id == b.Id).Item);
    }

    [Fact]
    public void OlaDaUmNumeroACadaJogadorEQuemNaoDisseOlaEhRecusado()
    {
        var r = new Rede();
        var a = r.Novo("ANA");
        var b = r.Novo("BIA");
        Assert.NotEqual(a.Id, b.Id);
        Assert.Equal("ANA", r.S.Jogador(a.Endereco)!.Nome);
        // um pacote de quem não disse olá (ou quebrado) não cria jogador
        r.S.Receber("10.9.9.9:1", new Ps2RedePacote(Ps2RedeTipo.Criar, 0, 4).Montar());
        r.S.Receber("10.9.9.9:1", new byte[32]);
        Assert.Equal(2, r.S.Jogadores.Count);
        Assert.Equal(2, r.S.Recusados);
    }

    [Fact]
    public void VinteECincoSalasEmPaginasDeTresMostrandoSoAsQueExistem()
    {
        var r = new Rede();
        var cs = Enumerable.Range(0, 26).Select(i => r.Novo($"J{i}")).ToList();
        for (int i = 0; i < 25; i++) Assert.Equal((byte)i, cs[i].Criar());
        // a 26ª não cabe
        cs[25].Mandar(Ps2RedeTipo.Criar, [4, 0, 0]);
        r.Rodar(40);
        Assert.Equal((byte)Ps2RedeResposta.SemSala, cs[25].Ultimo(Ps2RedeTipo.Criar)!.D[1]);
        // 25 salas com o líder sozinho (o filtro padrão): 9 páginas de 3, a última com 1
        var d = cs[25].Lista(0, 0);
        Assert.Equal((0, 25, 9), (d[0], d[1], d[2]));
        Assert.Equal(new byte[] { 0, 1, 2 }, new[] { d[3], d[8], d[13] });
        d = cs[25].Lista(8, 0);
        Assert.Equal((8, 24, 0xFF, 0xFF), (d[0], d[3], d[8], d[13]));
        // o R1 depois da última página fica na última (o jogo não mostra página vazia)
        Assert.Equal(8, cs[25].Lista(9, 0)[0]);
        // a sala 3 fecha (o líder sai): 24 salas, 8 páginas, e a página 0 pula o número 2
        cs[2].Mandar(Ps2RedeTipo.SairSala, []);
        r.Rodar(40);
        d = cs[25].Lista(0, 0);
        Assert.Equal((24, 8), (d[1], d[2]));
        Assert.Equal(new byte[] { 0, 1, 3 }, new[] { d[3], d[8], d[13] });
    }

    [Fact]
    public void FiltrosSeparamSozinhoComVagaCheiaEsperandoStartEEmJogo()
    {
        var r = new Rede();
        var c = Enumerable.Range(0, 12).Select(i => r.Novo($"J{i}")).ToList();
        byte sozinho = c[0].Criar(4);
        byte comVaga = c[1].Criar(4);
        Assert.Equal(Ps2RedeResposta.Ok, c[2].Entrar(comVaga));
        byte cheia = c[3].Criar(2);
        Assert.Equal(Ps2RedeResposta.Ok, c[4].Entrar(cheia));
        byte pronta = c[5].Criar(2);
        Assert.Equal(Ps2RedeResposta.Ok, c[6].Entrar(pronta));
        c[5].Mandar(Ps2RedeTipo.Pronto, [1]);
        c[6].Mandar(Ps2RedeTipo.Pronto, [1]);
        byte jogo = c[7].Criar(2);
        Assert.Equal(Ps2RedeResposta.Ok, c[8].Entrar(jogo));
        c[7].Mandar(Ps2RedeTipo.Pronto, [1]);
        c[8].Mandar(Ps2RedeTipo.Pronto, [1]);
        r.Rodar(40);
        c[7].Mandar(Ps2RedeTipo.Comecar, []);
        r.Rodar(40);
        byte Unica(int filtro)
        {
            var d = c[11].Lista(0, filtro);
            Assert.Equal(1, d[1]);
            return d[3];
        }
        Assert.Equal(sozinho, Unica(0)); // o padrão: só o líder sozinho
        Assert.Equal(comVaga, Unica(1 << (int)Ps2SalaSituacao.ComVaga));
        Assert.Equal(cheia, Unica(1 << (int)Ps2SalaSituacao.Cheia));
        Assert.Equal(pronta, Unica(1 << (int)Ps2SalaSituacao.EsperandoStart));
        Assert.Equal(jogo, Unica(1 << (int)Ps2SalaSituacao.EmJogo));
        Assert.Equal(5, c[11].Lista(0, 31)[1]);
        // em jogo não aceita mais ninguém; cheia também não
        Assert.Equal(Ps2RedeResposta.EmJogo, c[9].Entrar(jogo));
        Assert.Equal(Ps2RedeResposta.Cheia, c[9].Entrar(cheia));
        Assert.Equal(Ps2RedeResposta.NaoExiste, c[9].Entrar(20));
    }

    [Fact]
    public void SenhaErradaTresVezesBloqueiaPorTrintaSegundos()
    {
        var r = new Rede();
        var dono = r.Novo("DONO");
        var outro = r.Novo("OUTRO");
        const byte senha = 0b11_01_10_00; // △ ○ ✕ □ (2 bits por botão)
        byte sala = dono.Criar(4, senha, temSenha: true);
        Assert.Equal(0x80, dono.Lista(0, 0)[4] & 0x80); // a lista marca o cadeado
        Assert.Equal(Ps2RedeResposta.Senha, outro.Entrar(sala, 1));
        Assert.Equal(Ps2RedeResposta.Senha, outro.Entrar(sala, 2));
        Assert.Equal(Ps2RedeResposta.Bloqueado, outro.Entrar(sala, 3));
        Assert.Equal(Ps2RedeResposta.Bloqueado, outro.Entrar(sala, senha)); // até a certa, durante o bloqueio
        r.Rodar(Ps2RedeServidor.BloqueioQuadros);
        Assert.Equal(Ps2RedeResposta.Ok, outro.Entrar(sala, senha));
        Assert.Contains(r.S.Registro, l => l.Contains("bloqueado por 30 s", StringComparison.Ordinal));
    }

    [Fact]
    public void OsBotoesDaLutaVaoParaOsOutrosDaSalaSemConfirmacao()
    {
        // item 55, E8/E9: o servidor só retransmite os botões (o relay), com o número de quem mandou, e só na partida
        var r = new Rede();
        var a = r.Novo("A");
        var b = r.Novo("B");
        var c = r.Novo("C");
        byte sala = a.Criar(3);
        b.Entrar(sala);
        c.Entrar(sala);
        var botoes = new byte[20];
        BitConverter.GetBytes(42).CopyTo(botoes, 0);
        for (int k = 0; k < 8; k++) BitConverter.GetBytes((ushort)(0x10 + k)).CopyTo(botoes, 4 + 2 * k);
        a.Mandar(Ps2RedeTipo.Botoes, botoes, confiavel: false);
        r.Rodar(5);
        Assert.Null(b.Ultimo(Ps2RedeTipo.Botoes)); // fora da partida, nada
        foreach (var x in new[] { a, b, c }) x.Mandar(Ps2RedeTipo.Pronto, [1]);
        r.Rodar(40);
        a.Mandar(Ps2RedeTipo.Comecar, []);
        r.Rodar(40);
        Assert.True(r.S.Sala(sala)!.EmJogo);
        a.Mandar(Ps2RedeTipo.Botoes, botoes, confiavel: false);
        r.Rodar(5);
        foreach (var x in new[] { b, c })
        {
            var p = x.Ultimo(Ps2RedeTipo.Botoes)!;
            Assert.Equal(a.Id, p.De);
            Assert.Equal(botoes, p.D);
        }
        Assert.Null(a.Ultimo(Ps2RedeTipo.Botoes)); // quem mandou não recebe de volta
        Assert.Equal(2, r.S.BotoesRepassados);
        Assert.True(Ps2RedePacote.SemConfirmacao(Ps2RedeTipo.Botoes));
    }

    [Fact]
    public void LiderQueSaiPassaALiderancaEAPartidaSegue()
    {
        var r = new Rede();
        var a = r.Novo("A");
        var b = r.Novo("B");
        var c = r.Novo("C");
        byte sala = a.Criar(4);
        b.Entrar(sala);
        c.Entrar(sala);
        // só o líder começa, e só com todos prontos
        b.Mandar(Ps2RedeTipo.Pronto, [1]);
        c.Mandar(Ps2RedeTipo.Pronto, [1]);
        r.Rodar(40);
        a.Mandar(Ps2RedeTipo.Comecar, []);
        r.Rodar(40);
        Assert.False(r.S.Sala(sala)!.EmJogo); // o A não estava pronto
        a.Mandar(Ps2RedeTipo.Pronto, [1]);
        r.Rodar(40);
        b.Mandar(Ps2RedeTipo.Comecar, []); // o B não é o líder
        r.Rodar(40);
        Assert.False(r.S.Sala(sala)!.EmJogo);
        a.Mandar(Ps2RedeTipo.Comecar, []);
        r.Rodar(40);
        Assert.True(r.S.Sala(sala)!.EmJogo);
        uint semente = BitConverter.ToUInt32(b.Ultimo(Ps2RedeTipo.Comecar)!.D, 0);
        Assert.Equal(semente, BitConverter.ToUInt32(c.Ultimo(Ps2RedeTipo.Comecar)!.D, 0));
        // o líder sai: o B (o próximo que entrou) vira o líder, a partida continua
        a.Mandar(Ps2RedeTipo.Tchau, []);
        r.Rodar(40);
        var s = r.S.Sala(sala)!;
        Assert.Equal((b.Id, true, 1), (s.Lider!.Id, s.EmJogo, s.TrocasDeLider));
        Assert.Equal(b.Id, c.Ultimo(Ps2RedeTipo.Sala)!.D[1]);
        // o B cai (a rede dele some): depois de 5 s sem nada, sai; o C é o líder
        b.Ligado = false;
        r.Rodar(Ps2RedeServidor.SemRespostaQuadros + 30);
        Assert.Equal((c.Id, true, 2), (s.Lider!.Id, s.EmJogo, s.TrocasDeLider));
        Assert.Null(r.S.Jogador(b.Endereco));
        // o último sai: a sala fecha
        c.Mandar(Ps2RedeTipo.SairSala, []);
        r.Rodar(40);
        Assert.Null(r.S.Sala(sala));
    }

    [Fact]
    public void AreaDeInteresseMandaMenosParaQuemEstaLonge()
    {
        var r = new Rede();
        var a = r.Novo("A");
        var perto = r.Novo("PERTO");
        var longe = r.Novo("LONGE");
        byte sala = a.Criar(4);
        perto.Entrar(sala);
        longe.Entrar(sala);
        foreach (var x in new[] { a, perto, longe }) x.Mandar(Ps2RedeTipo.Pronto, [1]);
        r.Rodar(40);
        a.Mandar(Ps2RedeTipo.Comecar, []);
        r.Rodar(40);
        perto.Estado(10, 0, 1);
        longe.Estado(500, 0, 1);
        r.Rodar(5);
        perto.Recebidos.Clear();
        longe.Recebidos.Clear();
        for (uint t = 0; t < 100; t++)
        {
            a.Estado(0, t * 0.01f, t);
            r.Rodar(3); // (com o ping de todos: calado por 5 s, o servidor derruba)
        }
        int doAPerto = perto.Recebidos.Count(p => p.Tipo == Ps2RedeTipo.Estado && p.De == a.Id);
        int doALonge = longe.Recebidos.Count(p => p.Tipo == Ps2RedeTipo.Estado && p.De == a.Id);
        Assert.Equal(100, doAPerto);
        Assert.Equal(100 / Ps2RedeServidor.LongeACada, doALonge);
        // o estado que chega é o do A (a posição certa)
        var ult = Ps2RedeEstado.De(perto.Ultimo(Ps2RedeTipo.Estado)!);
        Assert.Equal(99u, ult.Tempo);
        Assert.InRange(ult.Z, 0.99f - 1f / 64, 0.99f + 1f / 64); // a posição vai em 1/64 m
    }

    [Fact]
    public void FrasesEEventosChegamATodosMesmoPerdendoUmTercoDosPacotes()
    {
        var r = new Rede();
        var a = r.Novo("A");
        var b = r.Novo("B");
        byte sala = a.Criar(4);
        Assert.Equal(Ps2RedeResposta.Ok, b.Entrar(sala));
        r.Perda = 33;
        for (byte f = 0; f < 6; f++) a.Mandar(Ps2RedeTipo.Frase, [f]);
        r.Rodar(400);
        var frasesB = b.Recebidos.Where(p => p.Tipo == Ps2RedeTipo.Frase).Select(p => (int)p.D[0]).ToList();
        var frasesA = a.Recebidos.Where(p => p.Tipo == Ps2RedeTipo.Frase).Select(p => (int)p.D[0]).ToList();
        Assert.Equal(Enumerable.Range(0, 6), frasesB.Order());
        Assert.Equal(Enumerable.Range(0, 6), frasesA.Order()); // quem falou também vê o balão dele
        Assert.All(b.Recebidos.Where(p => p.Tipo == Ps2RedeTipo.Frase), p => Assert.Equal(a.Id, p.D[1]));
        Assert.True(a.Canal.Reenvios > 0, "com perda, algum confiável teve de ser reenviado");
    }

    [Fact]
    public void QuemEntraRecebeOsNomesETodoConfiavelTemAck()
    {
        var r = new Rede();
        var a = r.Novo("ANA");
        var b = r.Novo("BIA");
        byte sala = a.Criar(4);
        Assert.Equal(Ps2RedeResposta.Ok, b.Entrar(sala));
        string Nome(Cliente c, byte id) => System.Text.Encoding.ASCII.GetString(c.Recebidos.Last(p => p.Tipo == Ps2RedeTipo.Nome && p.D[0] == id).D, 1, 12).TrimEnd('\0');
        Assert.Equal(("ANA", "BIA", "BIA"), (Nome(b, a.Id), Nome(b, b.Id), Nome(a, b.Id)));
        // sair da sala não tem resposta para quem sai: o servidor manda o ack mesmo assim (antes, o jogo reenviava sem fim)
        b.Mandar(Ps2RedeTipo.SairSala, []);
        r.Rodar(40, vivos: false);
        Assert.Equal((0, 0), (b.Canal.Pendentes, b.Canal.Reenvios));
    }

    [Fact]
    public async Task ServidorUdpDeVerdadeRespondeOOlaNoProprioPc()
    {
        using var srv = new Ps2RedeServidorUdp(0);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var t = Task.Run(() => srv.Rodar(cts.Token));
        using var cli = new UdpClient(0);
        var canal = new Ps2RedeCanal();
        var p = new Ps2RedePacote(Ps2RedeTipo.Ola, Ps2RedePacote.SemId, Encoding.ASCII.GetBytes("PCTESTE"));
        canal.Enviar(p, true, 0);
        var ep = new IPEndPoint(IPAddress.Loopback, srv.Porta);
        await cli.SendAsync(p.Montar(), ep);
        var r = await cli.ReceiveAsync(cts.Token);
        var ola = canal.Receber(r.Buffer, 1);
        Assert.NotNull(ola);
        Assert.Equal((Ps2RedeTipo.Ola, (byte)0, (byte)Ps2RedeServidor.MaxSalas), (ola!.Tipo, ola.D[0], ola.D[1]));
        Assert.Equal(1, srv.Ler(s => s.Jogadores.Count));
        cts.Cancel();
        await t;
    }
}
