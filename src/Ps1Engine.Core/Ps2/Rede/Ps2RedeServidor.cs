namespace Ps1Engine.Core.Ps2.Rede;

/// <summary>A situação de uma sala, como a lista do lobby mostra e filtra (os bits do filtro: 1 &lt;&lt; situação).</summary>
public enum Ps2SalaSituacao : byte
{
    /// <summary>Só o líder (o filtro padrão do lobby).</summary>
    Sozinho = 0,
    /// <summary>Mais de um jogador e ainda com vaga.</summary>
    ComVaga = 1,
    /// <summary>Cheia, nem todos prontos.</summary>
    Cheia = 2,
    /// <summary>A partida já começou.</summary>
    EmJogo = 3,
    /// <summary>Todos prontos, esperando o Start do líder.</summary>
    EsperandoStart = 4,
}

/// <summary>Um jogador ligado ao servidor.</summary>
public sealed class Ps2RedeJogador
{
    public required string Endereco { get; init; }
    public byte Id { get; init; }
    public string Nome { get; set; } = "";
    /// <summary>O item do cartão que o jogador mostra na sala de espera (DT-163): o número do inventário do jogo (1 a 65535,
    /// 0 = nenhum) e a quantidade. Vem no OLA (d[12..15]) e vai no RP_NOME (d[13..16]).</summary>
    public ushort Item { get; set; }
    public ushort ItemQtd { get; set; }
    public Ps2RedeCanal Canal { get; } = new();
    public int UltimoQuadro { get; set; }
    public int Sala { get; set; } = -1;
    public bool Pronto { get; set; }
    public Ps2RedeEstado? Estado { get; set; }
    /// <summary>As senhas erradas seguidas por sala, e até quando está bloqueado nela.</summary>
    public Dictionary<int, (int Erros, int AteQuadro)> Tentativas { get; } = new();
    public int EstadosRecebidos { get; set; }
    /// <summary>Os estados dos últimos 500 ms (o quadro do servidor em que chegou), para a compensação de atraso.</summary>
    public List<(int Quadro, Ps2RedeEstado Estado)> Historico { get; } = new();
}

/// <summary>Uma sala do servidor.</summary>
public sealed class Ps2RedeSala
{
    public int Id { get; init; }
    public int Vagas { get; init; }
    public bool TemSenha { get; init; }
    public byte Senha { get; init; }
    /// <summary>Os jogadores na ordem em que entraram: o primeiro é o líder.</summary>
    public List<Ps2RedeJogador> Jogadores { get; } = new();
    public bool EmJogo { get; set; }
    public uint Semente { get; set; }
    public int TrocasDeLider { get; set; }
    public Ps2RedeJogador? Lider => Jogadores.Count > 0 ? Jogadores[0] : null;

    public Ps2SalaSituacao Situacao =>
        EmJogo ? Ps2SalaSituacao.EmJogo
        : Jogadores.Count <= 1 ? Ps2SalaSituacao.Sozinho
        : Jogadores.All(j => j.Pronto) && Jogadores.Count >= 2 ? Ps2SalaSituacao.EsperandoStart
        : Jogadores.Count >= Vagas ? Ps2SalaSituacao.Cheia
        : Ps2SalaSituacao.ComVaga;
}

/// <summary>Um pacote para sair: para quem (o endereço) e os 32 bytes.</summary>
public readonly record struct Ps2RedeSaida(string Para, byte[] Bytes);

/// <summary>
/// O servidor do jogo online (item 50b), sem a rede: recebe os bytes de um endereço e devolve os que têm de sair. O
/// <see cref="Ps2RedeServidorUdp"/> liga isto a um UDP de verdade; os testes ligam a clientes de mentira.
/// <list type="bullet">
/// <item>até <see cref="MaxSalas"/> salas (2 a 4 vagas, senha opcional de 4 botões); a lista do lobby em páginas de 3, pelo filtro;</item>
/// <item>a senha errada <see cref="TentativasSenha"/> vezes seguidas bloqueia o jogador naquela sala por <see cref="BloqueioQuadros"/> quadros;</item>
/// <item>o líder é o primeiro da sala; quando ele sai (ou cai), o próximo vira líder e a partida segue;</item>
/// <item>o servidor é a autoridade: guarda o estado de cada jogador e manda para os outros da sala; os que estão longe
/// (mais de <see cref="RaioInteresse"/> m) recebem só 1 a cada <see cref="LongeACada"/> estados (a área de interesse);</item>
/// <item>quem fica <see cref="SemRespostaQuadros"/> quadros sem mandar nada cai.</item>
/// </list>
/// </summary>
public sealed class Ps2RedeServidor
{
    public const int MaxSalas = 25, MaxJogadores = 100, PorPagina = 3, MaxPaginas = 10, TentativasSenha = 3;
    /// <summary>A compensação de atraso (o pedido 52): o servidor guarda 500 ms (30 quadros) do estado de cada jogador.</summary>
    public const int HistoricoQuadros = 30;
    public const int BloqueioQuadros = 30 * 60, SemRespostaQuadros = 5 * 60, LongeACada = 10;
    public const float RaioInteresse = 60f;
    /// <summary>A porta UDP padrão do jogo online.</summary>
    public const int PortaPadrao = 27200;

    private readonly Dictionary<string, Ps2RedeJogador> _jog = new();
    private readonly Ps2RedeSala?[] _salas;
    private readonly int _paginas;
    private readonly List<Ps2RedeSaida> _saida = new();
    private readonly Random _sorte;
    private readonly List<string> _registro = new();

    /// <param name="maxSalas">até quantas salas (1 a 25, o --max-salas)</param>
    /// <param name="paginas">até quantas páginas a lista mostra (1 a 10, o --paginas)</param>
    public Ps2RedeServidor(int semente = 0, int maxSalas = MaxSalas, int paginas = MaxPaginas)
    {
        _sorte = semente == 0 ? new Random() : new Random(semente);
        _salas = new Ps2RedeSala?[Math.Clamp(maxSalas, 1, MaxSalas)];
        _paginas = Math.Clamp(paginas, 1, MaxPaginas);
    }

    public int SalasMaximas => _salas.Length;
    public int PaginasMaximas => _paginas;

    public int Quadro { get; private set; }
    public IReadOnlyCollection<Ps2RedeJogador> Jogadores => _jog.Values;
    public IEnumerable<Ps2RedeSala> Salas => _salas.OfType<Ps2RedeSala>();
    public Ps2RedeSala? Sala(int id) => id >= 0 && id < _salas.Length ? _salas[id] : null;
    public Ps2RedeJogador? Jogador(string endereco) => _jog.GetValueOrDefault(endereco);
    /// <summary>O que aconteceu (entrou, saiu, trocou o líder...), para a tela e o ps1cli.</summary>
    public IReadOnlyList<string> Registro => _registro;
    public int Recusados { get; private set; }
    public int EstadosRepassados { get; private set; }
    public int EstadosLongeCortados { get; private set; }
    /// <summary>Os pacotes de botões da luta (item 55, E8) repassados.</summary>
    public int BotoesRepassados { get; private set; }

    private void Log(string s) => _registro.Add($"[{Quadro / 60.0:0.0} s] {s}");

    /// <summary>Os bytes que chegaram de um endereço. Devolve os pacotes que têm de sair (e esvazia a fila).</summary>
    public List<Ps2RedeSaida> Receber(string de, ReadOnlySpan<byte> bytes)
    {
        if (!_jog.TryGetValue(de, out var j))
        {
            // quem não tem número só pode pedir um (o OLA), e o pacote tem de estar inteiro
            var ola = Ps2RedePacote.Ler(bytes);
            if (ola is null || ola.Tipo != Ps2RedeTipo.Ola || _jog.Count >= MaxJogadores)
            {
                Recusados++;
                return Tirar();
            }
            j = new Ps2RedeJogador { Endereco = de, Id = NovoId() };
            _jog[de] = j;
            Log($"jogador {j.Id} chegou de {de}");
        }
        j.UltimoQuadro = Quadro;
        // um confiável (até o repetido: o ack de antes pode ter se perdido) pede o ack: se a resposta não levar, um Pong leva
        bool pedeAck = Ps2RedePacote.Ler(bytes) is { } bruto && !Ps2RedePacote.SemConfirmacao(bruto.Tipo);
        var p = j.Canal.Receber(bytes, Quadro);
        if (p is not null) Tratar(j, p);
        if (pedeAck && _jog.ContainsKey(de) && !_saida.Any(s => s.Para == de)) Mandar(j, Ps2RedeTipo.Pong, [], confiavel: false);
        return Tirar();
    }

    /// <summary>Um quadro do servidor (1/60 s): os reenvios dos confiáveis e quem caiu.</summary>
    public List<Ps2RedeSaida> Passo()
    {
        Quadro++;
        foreach (var j in _jog.Values.ToList())
        {
            if (Quadro - j.UltimoQuadro > SemRespostaQuadros)
            {
                Log($"jogador {j.Id} caiu (sem resposta)");
                Sair(j);
                continue;
            }
            while (j.Canal.Reenviar(Quadro) is { } r) _saida.Add(new(j.Endereco, r.Montar()));
        }
        return Tirar();
    }

    private List<Ps2RedeSaida> Tirar()
    {
        var l = new List<Ps2RedeSaida>(_saida);
        _saida.Clear();
        return l;
    }

    private byte NovoId()
    {
        for (byte i = 0; i < MaxJogadores; i++)
            if (_jog.Values.All(j => j.Id != i)) return i;
        throw new InvalidOperationException("sem número livre");
    }

    private void Mandar(Ps2RedeJogador j, Ps2RedeTipo tipo, byte[] dados, bool confiavel = true, byte de = Ps2RedePacote.SemId)
    {
        var p = new Ps2RedePacote(tipo, de, dados);
        if (!j.Canal.Enviar(p, confiavel, Quadro))
        {
            Log($"jogador {j.Id}: a fila dos confiáveis encheu (o {tipo} ficou de fora)");
            return;
        }
        _saida.Add(new(j.Endereco, p.Montar()));
    }

    private void Tratar(Ps2RedeJogador j, Ps2RedePacote p)
    {
        var d = p.D;
        switch (p.Tipo)
        {
            case Ps2RedeTipo.Ola:
                j.Nome = System.Text.Encoding.ASCII.GetString(d, 0, 12).TrimEnd('\0', ' ');
                j.Item = (ushort)(d[12] | d[13] << 8);
                j.ItemQtd = (ushort)(d[14] | d[15] << 8);
                Mandar(j, Ps2RedeTipo.Ola, [j.Id, (byte)_salas.Length]);
                break;
            case Ps2RedeTipo.Ping:
                Mandar(j, Ps2RedeTipo.Pong, [d[0], d[1], d[2], d[3]], confiavel: false);
                break;
            case Ps2RedeTipo.Lista:
                Mandar(j, Ps2RedeTipo.Lista, Lista(d[0], d[1]));
                break;
            case Ps2RedeTipo.Criar:
                Criar(j, d[0], d[1], d[2] != 0);
                break;
            case Ps2RedeTipo.Entrar:
                Entrar(j, d[0], d[1]);
                break;
            case Ps2RedeTipo.Pronto:
                if (Sala(j.Sala) is { EmJogo: false } sp)
                {
                    j.Pronto = d[0] != 0;
                    AvisarSala(sp);
                }
                break;
            case Ps2RedeTipo.Frase:
                if (Sala(j.Sala) is { } sf)
                    foreach (var o in sf.Jogadores) Mandar(o, Ps2RedeTipo.Frase, [d[0], j.Id], de: j.Id);
                break;
            case Ps2RedeTipo.Comecar:
                Comecar(j);
                break;
            case Ps2RedeTipo.Estado:
                Estado(j, p);
                break;
            case Ps2RedeTipo.Botoes:
                Botoes(j, p);
                break;
            case Ps2RedeTipo.Evento:
                if (Sala(j.Sala) is { EmJogo: true } se)
                    foreach (var o in se.Jogadores.Where(o => o != j)) Mandar(o, Ps2RedeTipo.Evento, d[..19], de: j.Id);
                break;
            case Ps2RedeTipo.SairSala:
                SairDaSala(j);
                break;
            case Ps2RedeTipo.Tchau:
                Log($"jogador {j.Id} saiu");
                Sair(j);
                break;
        }
    }

    /// <summary>A página da lista: d[0] = a página, d[1] = quantas passam no filtro, d[2] = as páginas, e até 3 salas de 5
    /// bytes (o número, a situação com o bit 7 = tem senha, os jogadores, as vagas, o número do líder).</summary>
    public byte[] Lista(int pagina, int filtro)
    {
        if (filtro == 0) filtro = 1 << (int)Ps2SalaSituacao.Sozinho;
        var todas = Salas.Where(s => (filtro >> (int)s.Situacao & 1) != 0).OrderBy(s => s.Id).ToList();
        var passam = todas.Take(PorPagina * _paginas).ToList(); // (o total diz todas; as páginas mostram até o limite)
        int paginas = Math.Max(1, (passam.Count + PorPagina - 1) / PorPagina);
        pagina = Math.Clamp(pagina, 0, paginas - 1);
        var d = new byte[19];
        d[0] = (byte)pagina;
        d[1] = (byte)todas.Count;
        d[2] = (byte)paginas;
        int k = 3;
        foreach (var s in passam.Skip(pagina * PorPagina).Take(PorPagina))
        {
            d[k++] = (byte)s.Id;
            d[k++] = (byte)((byte)s.Situacao | (s.TemSenha ? 0x80 : 0));
            d[k++] = (byte)s.Jogadores.Count;
            d[k++] = (byte)s.Vagas;
            d[k++] = s.Lider?.Id ?? Ps2RedePacote.SemId;
        }
        for (; k < 18; k += 5) d[k] = 0xFF; // as vagas da página sem sala
        return d;
    }

    private void Criar(Ps2RedeJogador j, int vagas, byte senha, bool temSenha)
    {
        if (j.Sala >= 0) SairDaSala(j);
        int livre = Array.FindIndex(_salas, s => s is null);
        if (livre < 0)
        {
            Mandar(j, Ps2RedeTipo.Criar, [0xFF, (byte)Ps2RedeResposta.SemSala]);
            return;
        }
        var s = new Ps2RedeSala { Id = livre, Vagas = Math.Clamp(vagas, 2, 4), TemSenha = temSenha, Senha = senha };
        _salas[livre] = s;
        s.Jogadores.Add(j);
        j.Sala = livre;
        j.Pronto = false;
        Log($"jogador {j.Id} criou a sala {livre + 1} ({s.Vagas} vagas{(temSenha ? ", com senha" : "")})");
        Mandar(j, Ps2RedeTipo.Criar, [(byte)livre, (byte)Ps2RedeResposta.Ok]);
        Nomes(s, j);
        AvisarSala(s);
    }

    private void Entrar(Ps2RedeJogador j, int sala, byte senha)
    {
        var s = Sala(sala);
        Ps2RedeResposta r;
        if (s is null) r = Ps2RedeResposta.NaoExiste;
        else if (j.Tentativas.TryGetValue(sala, out var t) && t.AteQuadro > Quadro) r = Ps2RedeResposta.Bloqueado;
        else if (s.EmJogo) r = Ps2RedeResposta.EmJogo;
        else if (s.Jogadores.Count >= s.Vagas) r = Ps2RedeResposta.Cheia;
        else if (s.TemSenha && senha != s.Senha)
        {
            int erros = (j.Tentativas.TryGetValue(sala, out t) ? t.Erros : 0) + 1;
            bool bloqueia = erros >= TentativasSenha;
            j.Tentativas[sala] = bloqueia ? (0, Quadro + BloqueioQuadros) : (erros, 0);
            r = bloqueia ? Ps2RedeResposta.Bloqueado : Ps2RedeResposta.Senha;
            if (bloqueia) Log($"jogador {j.Id} errou a senha da sala {sala + 1} {TentativasSenha} vezes: bloqueado por {BloqueioQuadros / 60} s");
        }
        else r = Ps2RedeResposta.Ok;
        if (r != Ps2RedeResposta.Ok)
        {
            Mandar(j, Ps2RedeTipo.Entrar, [(byte)sala, (byte)r]);
            return;
        }
        if (j.Sala >= 0) SairDaSala(j);
        j.Tentativas.Remove(sala);
        s!.Jogadores.Add(j);
        j.Sala = sala;
        j.Pronto = false;
        Log($"jogador {j.Id} entrou na sala {sala + 1}");
        Mandar(j, Ps2RedeTipo.Entrar, [(byte)sala, (byte)Ps2RedeResposta.Ok]);
        Nomes(s, j);
        AvisarSala(s);
    }

    /// <summary>Os nomes (o RP_NOME): quem entrou recebe o de todos; os outros, o dele. Com o nome vai o item do cartão
    /// (DT-163): d[13..14] o número e d[15..16] a quantidade.</summary>
    private void Nomes(Ps2RedeSala s, Ps2RedeJogador novo)
    {
        static byte[] Dados(Ps2RedeJogador j)
        {
            var d = new byte[17];
            d[0] = j.Id;
            System.Text.Encoding.ASCII.GetBytes(j.Nome.Length > 12 ? j.Nome[..12] : j.Nome).CopyTo(d, 1);
            d[13] = (byte)j.Item;
            d[14] = (byte)(j.Item >> 8);
            d[15] = (byte)j.ItemQtd;
            d[16] = (byte)(j.ItemQtd >> 8);
            return d;
        }
        foreach (var o in s.Jogadores)
        {
            Mandar(novo, Ps2RedeTipo.Nome, Dados(o));
            if (o != novo) Mandar(o, Ps2RedeTipo.Nome, Dados(novo));
        }
    }

    /// <summary>O RP_SALA para todos da sala: o número, o líder, quantos, os números (4), os prontos (bits), a situação, as
    /// vagas, a senha e a semente da partida.</summary>
    private void AvisarSala(Ps2RedeSala s)
    {
        var d = new byte[19];
        d[0] = (byte)s.Id;
        d[1] = s.Lider?.Id ?? Ps2RedePacote.SemId;
        d[2] = (byte)s.Jogadores.Count;
        for (int i = 0; i < 4; i++) d[3 + i] = i < s.Jogadores.Count ? s.Jogadores[i].Id : Ps2RedePacote.SemId;
        for (int i = 0; i < s.Jogadores.Count; i++) d[7] |= (byte)(s.Jogadores[i].Pronto ? 1 << i : 0);
        d[8] = (byte)s.Situacao;
        d[9] = (byte)s.Vagas;
        d[10] = (byte)(s.TemSenha ? 1 : 0);
        BitConverter.GetBytes(s.Semente).CopyTo(d, 11);
        foreach (var j in s.Jogadores) Mandar(j, Ps2RedeTipo.Sala, d);
    }

    private void Comecar(Ps2RedeJogador j)
    {
        var s = Sala(j.Sala);
        if (s is null || s.Lider != j || s.EmJogo || s.Situacao != Ps2SalaSituacao.EsperandoStart)
        {
            Recusados++;
            return;
        }
        s.EmJogo = true;
        s.Semente = (uint)_sorte.Next(1, int.MaxValue);
        Log($"a sala {s.Id + 1} começou ({s.Jogadores.Count} jogadores, semente {s.Semente})");
        foreach (var o in s.Jogadores) Mandar(o, Ps2RedeTipo.Comecar, BitConverter.GetBytes(s.Semente));
        AvisarSala(s);
    }

    private void Estado(Ps2RedeJogador j, Ps2RedePacote p)
    {
        if (Sala(j.Sala) is not { EmJogo: true } s) return;
        var e = Ps2RedeEstado.De(p);
        j.Estado = e;
        j.EstadosRecebidos++;
        j.Historico.Add((Quadro, e));
        j.Historico.RemoveAll(h => Quadro - h.Quadro > HistoricoQuadros);
        foreach (var o in s.Jogadores)
        {
            if (o == j) continue;
            // a área de interesse: longe, só 1 a cada LongeACada
            if (o.Estado is { } oe)
            {
                float dx = oe.X - e.X, dz = oe.Z - e.Z;
                if (dx * dx + dz * dz > RaioInteresse * RaioInteresse && j.EstadosRecebidos % LongeACada != 0)
                {
                    EstadosLongeCortados++;
                    continue;
                }
            }
            var c = new Ps2RedePacote { Tipo = Ps2RedeTipo.Estado, De = j.Id };
            p.D.CopyTo(c.D, 0);
            o.Canal.Enviar(c, false, Quadro);
            _saida.Add(new(o.Endereco, c.Montar()));
            EstadosRepassados++;
        }
    }

    /// <summary>
    /// A luta por botões (item 55, E8): o servidor só retransmite (o relay) os botões de quem mandou para os outros da
    /// sala, sem confirmação (o pacote leva os 8 últimos quadros: a perda de um não faz falta), com o número de quem mandou.
    /// Quem roda a luta é cada PS2 (todos com os mesmos botões); o servidor não simula nada.
    /// </summary>
    private void Botoes(Ps2RedeJogador j, Ps2RedePacote p)
    {
        if (Sala(j.Sala) is not { EmJogo: true } s) return;
        foreach (var o in s.Jogadores)
        {
            if (o == j) continue;
            var c = new Ps2RedePacote { Tipo = Ps2RedeTipo.Botoes, De = j.Id };
            p.D.CopyTo(c.D, 0);
            o.Canal.Enviar(c, false, Quadro);
            _saida.Add(new(o.Endereco, c.Montar()));
            BotoesRepassados++;
        }
    }

    /// <summary>
    /// A compensação de atraso: onde o jogador estava há <paramref name="quadrosAtras"/> quadros (até 500 ms; mais que isso
    /// vale o mais velho guardado), pela interpolação entre os dois estados guardados em volta. É o que o servidor usa para
    /// conferir um acerto entre jogadores visto por quem atirou com o atraso dele (o Farol, cooperativo, não precisa).
    /// </summary>
    public Ps2RedeEstado? Rebobinar(byte id, int quadrosAtras)
    {
        var j = _jog.Values.FirstOrDefault(x => x.Id == id);
        if (j is null || j.Historico.Count == 0) return null;
        int alvo = Quadro - Math.Clamp(quadrosAtras, 0, HistoricoQuadros);
        var h = j.Historico;
        if (alvo <= h[0].Quadro) return h[0].Estado;
        for (int k = 0; k + 1 < h.Count; k++)
            if (alvo <= h[k + 1].Quadro)
            {
                var (qa, a) = h[k];
                var (qb, b) = h[k + 1];
                float f = (float)(alvo - qa) / (qb - qa);
                var e = a;
                e.X = a.X + (b.X - a.X) * f;
                e.Y = a.Y + (b.Y - a.Y) * f;
                e.Z = a.Z + (b.Z - a.Z) * f;
                return e;
            }
        return h[^1].Estado;
    }

    private void SairDaSala(Ps2RedeJogador j)
    {
        if (Sala(j.Sala) is not { } s) return;
        bool eraLider = s.Lider == j;
        s.Jogadores.Remove(j);
        j.Sala = -1;
        j.Pronto = false;
        j.Estado = null;
        if (s.Jogadores.Count == 0)
        {
            _salas[s.Id] = null;
            Log($"a sala {s.Id + 1} fechou (vazia)");
            return;
        }
        if (eraLider)
        {
            s.TrocasDeLider++;
            Log($"o líder saiu da sala {s.Id + 1}: o jogador {s.Lider!.Id} é o líder agora{(s.EmJogo ? " (a partida segue)" : "")}");
        }
        AvisarSala(s);
    }

    private void Sair(Ps2RedeJogador j)
    {
        SairDaSala(j);
        _jog.Remove(j.Endereco);
    }
}
