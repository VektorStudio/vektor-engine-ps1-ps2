using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Ps1Engine.Core.Ps2.Rede;

/// <summary>O que a rede de teste faz com os datagramas: as porcentagens (0 a 100), o atraso e a banda (0 = sem limite).</summary>
public sealed record Ps2RedeCondicoes(int Perda = 0, int Duplicar = 0, int Reordenar = 0, int Corromper = 0, int AtrasoMs = 0, int VariacaoMs = 0, int BandaKBps = 0, int Semente = 1)
{
    /// <summary>
    /// Os mesmos perfis do autoteste REDECAOS (rede_pacote.h e rede_pacote.c; 1 quadro = 16,7 ms): "casa" (10% de perda, 4 a 10
    /// quadros), "ruim" (25%, 4 a 19 quadros) e "pedido52" (2%, 15 a 80 ms). Os dois primeiros têm 3% de repetidos e 2% quebrados.
    /// </summary>
    public static Ps2RedeCondicoes? DoPerfil(string? nome) => nome?.ToLowerInvariant() switch
    {
        "limpa" => new Ps2RedeCondicoes(),
        "casa" => new Ps2RedeCondicoes(Perda: 10, Duplicar: 3, Corromper: 2, AtrasoMs: 67, VariacaoMs: 100),
        "ruim" => new Ps2RedeCondicoes(Perda: 25, Duplicar: 3, Corromper: 2, AtrasoMs: 67, VariacaoMs: 250),
        "pedido52" => new Ps2RedeCondicoes(Perda: 2, AtrasoMs: 15, VariacaoMs: 65),
        _ => null,
    };

    public override string ToString() =>
        $"perda {Perda}%, repetidos {Duplicar}%, ordem trocada {Reordenar}%, quebrados {Corromper}%, atraso {AtrasoMs}+{VariacaoMs} ms, banda {(BandaKBps > 0 ? BandaKBps + " KB/s" : "sem limite")}";
}

/// <summary>A contagem de um sentido (o PS2 para o servidor, ou o contrário), medida na entrada do analisador.</summary>
public sealed class Ps2RedeSentido
{
    public long Datagramas { get; internal set; }
    public long Bytes { get; internal set; }
    public long Pacotes { get; internal set; }
    /// <summary>Os pedaços de 32 bytes com o CRC errado (ou o datagrama fora do múltiplo de 32) que já chegaram assim.</summary>
    public long Invalidos { get; internal set; }
    public long Perdidos { get; internal set; }
    public long Duplicados { get; internal set; }
    public long Reordenados { get; internal set; }
    public long Corrompidos { get; internal set; }
    /// <summary>Descartados porque a fila da banda limitada passou de <see cref="Ps2RedeCaos.FilaBandaMs"/>.</summary>
    public long CortadosPelaBanda { get; internal set; }
    /// <summary>Confiáveis que passaram de novo (o mesmo tipo e o número do d[19] do mesmo jogador em até 2 s): os reenvios do canal.</summary>
    public long Reenvios { get; internal set; }
    public long[] PorTipo { get; } = new long[Ps2RedePacote.Tipos];
    /// <summary>Os bytes que saíram do analisador em cada segundo (o gráfico e o pico).</summary>
    public List<long> BytesPorSegundo { get; } = [];

    public long PicoBytesPorSegundo => BytesPorSegundo.Count > 0 ? BytesPorSegundo.Max() : 0;

    private readonly Dictionary<(string, int, int), long> _vistos = new();

    /// <summary>Conta um datagrama que entrou: os pacotes de 32 bytes, os tipos, os inválidos e os reenvios.</summary>
    public void Registrar(string quem, ReadOnlySpan<byte> d, long agoraMs)
    {
        Datagramas++;
        Bytes += d.Length;
        if (d.Length % Ps2RedePacote.Tamanho != 0) Invalidos++;
        for (int o = 0; o + Ps2RedePacote.Tamanho <= d.Length; o += Ps2RedePacote.Tamanho)
        {
            Ps2RedePacote? p = Ps2RedePacote.Ler(d.Slice(o, Ps2RedePacote.Tamanho));
            if (p == null)
            {
                Invalidos++;
                continue;
            }
            Pacotes++;
            PorTipo[(int)p.Tipo]++;
            if (Ps2RedePacote.SemConfirmacao(p.Tipo)) continue;
            var chave = (quem, (int)p.Tipo, (int)p.D[Ps2RedePacote.Dados - 1]);
            if (_vistos.TryGetValue(chave, out long antes) && agoraMs - antes <= 2000) Reenvios++;
            _vistos[chave] = agoraMs;
        }
    }

    public void Saiu(int bytes, long agoraMs)
    {
        int s = (int)(agoraMs / 1000);
        while (BytesPorSegundo.Count <= s) BytesPorSegundo.Add(0);
        BytesPorSegundo[s] += bytes;
    }
}

/// <summary>
/// A rede de teste, sem sockets (dá para testar sem relógio): decide o que acontece com cada datagrama. A mesma semente dá o
/// mesmo resultado.
/// </summary>
public sealed class Ps2RedeCaos(Ps2RedeCondicoes c, Ps2RedeSentido sentido, int sementeExtra = 0)
{
    /// <summary>A espera que a banda limitada aceita na fila antes de descartar (uma escolha do teste, não um número do console).</summary>
    public const int FilaBandaMs = 500;
    /// <summary>O quanto o datagrama de ordem trocada fica para trás.</summary>
    public const int ReordenarMs = 80;

    private readonly Random _sorte = new(c.Semente + sementeExtra);
    private long _livreEm;

    /// <summary>As entregas (os bytes e o momento) deste datagrama; nenhuma = ele se perdeu.</summary>
    public List<(byte[] Bytes, long EntregarEm)> Passar(ReadOnlySpan<byte> d, long agoraMs)
    {
        var saida = new List<(byte[], long)>(2);
        if (_sorte.Next(100) < c.Perda)
        {
            sentido.Perdidos++;
            return saida;
        }
        long quando = agoraMs + c.AtrasoMs + (c.VariacaoMs > 0 ? _sorte.Next(c.VariacaoMs + 1) : 0);
        if (c.BandaKBps > 0)
        {
            long comeco = Math.Max(_livreEm, agoraMs);
            if (comeco - agoraMs > FilaBandaMs)
            {
                sentido.CortadosPelaBanda++;
                return saida;
            }
            // KB/s = bytes por milissegundo (1 KB = 1.000 bytes aqui, como nos relatórios de banda)
            _livreEm = comeco + Math.Max(1, d.Length / c.BandaKBps);
            quando = Math.Max(quando, _livreEm + c.AtrasoMs);
        }
        if (_sorte.Next(100) < c.Reordenar)
        {
            sentido.Reordenados++;
            quando += ReordenarMs;
        }
        byte[] b = d.ToArray();
        if (b.Length > 0 && _sorte.Next(100) < c.Corromper)
        {
            sentido.Corrompidos++;
            b[_sorte.Next(b.Length)] ^= (byte)(1 << _sorte.Next(8));
        }
        saida.Add((b, quando));
        if (_sorte.Next(100) < c.Duplicar)
        {
            sentido.Duplicados++;
            saida.Add(((byte[])b.Clone(), quando + 1 + _sorte.Next(Math.Max(1, c.VariacaoMs + 1))));
        }
        return saida;
    }
}

/// <summary>
/// O analisador de rede do jogo online do PS2 (<c>ps1cli ps2 analisador</c>): fica entre o jogo e o servidor, conta o que passa
/// (os tipos do pacote da engine, os CRC errados, os reenvios, a banda por segundo) e estraga de propósito o que o teste pede
/// (perda, atraso, ordem trocada, repetidos, bit trocado, banda limitada). É a mesma ideia do Analyzer do NDK da SN Systems, em
/// código próprio e sem pedir kit de desenvolvimento: no jogo, o REDE.CFG aponta para a porta do analisador.
/// </summary>
public sealed class Ps2RedeAnalisador : IDisposable
{
    /// <summary>O teto de banda do jogo (o autoteste REDELOTE, item 52): 48 KB/s.</summary>
    public const long TetoBytesPorSegundo = 48 * 1024;
    public const int PortaPadrao = 27201, ClientesMax = 64;

    private sealed record Saida(byte[] Bytes, Socket Via, EndPoint? Para, Ps2RedeSentido Sentido);

    private readonly Socket _entrada;
    private readonly IPEndPoint _servidor;
    private readonly Ps2RedeCondicoes _c;
    private readonly Ps2RedeCaos _caosSobe, _caosDesce;
    private readonly Dictionary<string, (Socket Socket, EndPoint Cliente)> _clientes = new();
    private readonly Dictionary<Socket, (string Quem, EndPoint Cliente)> _porSocket = new();
    private readonly PriorityQueue<Saida, (long, long)> _fila = new();
    private long _ordem;

    public Ps2RedeSentido Sobe { get; } = new();
    public Ps2RedeSentido Desce { get; } = new();
    public int Porta { get; }
    public int Clientes => _clientes.Count;
    public long ClientesRecusados { get; private set; }
    /// <summary>As vezes em que o Windows avisou que o servidor não respondeu (a porta dele fechada).</summary>
    public long ServidorFora { get; private set; }
    public long Milissegundos { get; private set; }

    public Ps2RedeAnalisador(int porta, IPEndPoint servidor, Ps2RedeCondicoes condicoes)
    {
        _servidor = servidor;
        _c = condicoes;
        _caosSobe = new Ps2RedeCaos(condicoes, Sobe);
        _caosDesce = new Ps2RedeCaos(condicoes, Desce, 1);
        _entrada = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        _entrada.Bind(new IPEndPoint(IPAddress.Any, porta));
        Porta = ((IPEndPoint)_entrada.LocalEndPoint!).Port;
    }

    /// <summary>Roda até o cancelamento. <paramref name="aCadaSegundo"/> é chamado na mesma thread, uma vez por segundo.</summary>
    public void Rodar(CancellationToken ct, Action? aCadaSegundo = null)
    {
        var buf = new byte[2048];
        var relogio = Stopwatch.StartNew();
        long segundo = 0;
        while (!ct.IsCancellationRequested)
        {
            var prontos = new List<Socket>(_porSocket.Count + 1) { _entrada };
            prontos.AddRange(_porSocket.Keys);
            Socket.Select(prontos, null, null, 1000);
            long agora = relogio.ElapsedMilliseconds;
            foreach (Socket s in prontos) Receber(s, buf, agora);
            agora = relogio.ElapsedMilliseconds;
            while (_fila.TryPeek(out Saida? _, out var p) && p.Item1 <= agora)
            {
                Saida x = _fila.Dequeue();
                try
                {
                    if (x.Para != null) x.Via.SendTo(x.Bytes, x.Para);
                    else x.Via.Send(x.Bytes);
                    x.Sentido.Saiu(x.Bytes.Length, agora);
                }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionReset)
                {
                    ServidorFora++;
                }
            }
            Milissegundos = agora;
            if (agora / 1000 > segundo)
            {
                segundo = agora / 1000;
                aCadaSegundo?.Invoke();
            }
        }
    }

    private void Receber(Socket s, byte[] buf, long agora)
    {
        try
        {
            if (ReferenceEquals(s, _entrada))
            {
                EndPoint de = new IPEndPoint(IPAddress.Any, 0);
                int n = _entrada.ReceiveFrom(buf, ref de);
                string quem = de.ToString()!;
                if (!_clientes.TryGetValue(quem, out var cli))
                {
                    if (_clientes.Count >= ClientesMax)
                    {
                        ClientesRecusados++;
                        return;
                    }
                    var via = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                    via.Connect(_servidor);
                    cli = (via, de);
                    _clientes[quem] = cli;
                    _porSocket[via] = (quem, de);
                }
                Sobe.Registrar(quem, buf.AsSpan(0, n), agora);
                foreach (var (b, t) in _caosSobe.Passar(buf.AsSpan(0, n), agora))
                    _fila.Enqueue(new Saida(b, cli.Socket, null, Sobe), (t, _ordem++));
            }
            else
            {
                var (quem, cliente) = _porSocket[s];
                int n = s.Receive(buf);
                Desce.Registrar(quem, buf.AsSpan(0, n), agora);
                foreach (var (b, t) in _caosDesce.Passar(buf.AsSpan(0, n), agora))
                    _fila.Enqueue(new Saida(b, _entrada, cliente, Desce), (t, _ordem++));
            }
        }
        catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionReset)
        {
            ServidorFora++; // o Windows avisa assim que um datagrama mandado antes não teve quem recebesse
        }
    }

    /// <summary>O gráfico de uma linha: uma coluna por segundo, da menor à maior (o maior do gráfico é o <paramref name="teto"/>).</summary>
    public static string Grafico(IReadOnlyList<long> valores, long teto)
    {
        ArgumentNullException.ThrowIfNull(valores);
        const string colunas = "▁▂▃▄▅▆▇█";
        var sb = new StringBuilder(valores.Count);
        foreach (long v in valores)
            sb.Append(colunas[(int)Math.Clamp(teto > 0 ? v * (colunas.Length - 1) / teto : 0, 0, colunas.Length - 1)]);
        return sb.ToString();
    }

    /// <summary>O relatório de fim: os dois sentidos, os tipos, o gráfico e a banda contra o teto do jogo.</summary>
    public string Relatorio()
    {
        var sb = new StringBuilder();
        var ci = CultureInfo.InvariantCulture;
        sb.AppendLine(ci, $"[PS2 ANALISADOR] {Milissegundos / 1000.0:0.0} s, {Clientes} jogador(es); rede de teste: {_c}.");
        foreach (var (nome, s) in new[] { ("PS2 → servidor", Sobe), ("servidor → PS2", Desce) })
        {
            sb.AppendLine(ci, $"{nome}: {s.Datagramas} datagramas, {s.Bytes} bytes, {s.Pacotes} pacotes válidos, {s.Invalidos} inválidos, {s.Reenvios} reenvios.");
            sb.AppendLine(ci, $"  estragados pelo teste: {s.Perdidos} perdidos, {s.Duplicados} repetidos, {s.Reordenados} fora de ordem, {s.Corrompidos} com bit trocado, {s.CortadosPelaBanda} cortados pela banda.");
            var tipos = Enumerable.Range(0, Ps2RedePacote.Tipos).Where(i => s.PorTipo[i] > 0).Select(i => $"{(Ps2RedeTipo)i} {s.PorTipo[i]}");
            sb.AppendLine(ci, $"  tipos: {string.Join(", ", tipos.DefaultIfEmpty("nenhum"))}.");
            string aviso = s.PicoBytesPorSegundo > TetoBytesPorSegundo ? " PASSOU DO TETO do jogo" : "";
            sb.AppendLine(ci, $"  banda: pico de {s.PicoBytesPorSegundo / 1024.0:0.0} KB/s (teto do jogo: {TetoBytesPorSegundo / 1024} KB/s){aviso}.");
            if (s.BytesPorSegundo.Count > 0) sb.AppendLine(ci, $"  {Grafico(s.BytesPorSegundo, TetoBytesPorSegundo)}");
        }
        if (ServidorFora > 0) sb.AppendLine(ci, $"O servidor não respondeu {ServidorFora} vez(es): ele está ligado em {_servidor}?");
        if (ClientesRecusados > 0) sb.AppendLine(ci, $"{ClientesRecusados} datagramas de jogadores além de {ClientesMax} ficaram de fora.");
        return sb.ToString();
    }

    /// <summary>O CSV por segundo (segundo, bytes subindo, bytes descendo), para abrir numa planilha.</summary>
    public string Csv()
    {
        var sb = new StringBuilder("segundo;bytes_ps2_servidor;bytes_servidor_ps2\n");
        int n = Math.Max(Sobe.BytesPorSegundo.Count, Desce.BytesPorSegundo.Count);
        for (int i = 0; i < n; i++)
        {
            long a = i < Sobe.BytesPorSegundo.Count ? Sobe.BytesPorSegundo[i] : 0, b = i < Desce.BytesPorSegundo.Count ? Desce.BytesPorSegundo[i] : 0;
            sb.Append(CultureInfo.InvariantCulture, $"{i};{a};{b}\n");
        }
        return sb.ToString();
    }

    public void Dispose()
    {
        foreach (Socket s in _porSocket.Keys) s.Dispose();
        _entrada.Dispose();
    }
}
