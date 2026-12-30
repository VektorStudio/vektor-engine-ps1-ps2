using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Ps1Engine.Core.Ps2.Rede;

/// <summary>
/// O <see cref="Ps2RedeServidor"/> num UDP de verdade (o <c>ps1cli ps2 servidor</c> e a aba 🌐 Rede &amp; Jogo Online):
/// escuta a porta em todas as placas do PC, entrega cada pacote à regra e manda o que ela devolve; 60 vezes por segundo
/// chama o passo (os reenvios e quem caiu). O servidor fica no PC e na rede local; de fora de casa, só com a porta aberta
/// no roteador (o <see cref="Ps2RedeUpnp"/>, quando o roteador aceita).
/// </summary>
public sealed class Ps2RedeServidorUdp : IDisposable
{
    private readonly Socket _s;
    private readonly object _trava = new();
    private readonly Ps2RedeServidor _logica;

    /// <param name="tick">as trocas por segundo com cada jogador (20 = a cada 3 quadros, o padrão; 15 = a cada 4)</param>
    public Ps2RedeServidorUdp(int porta = Ps2RedeServidor.PortaPadrao, Ps2RedeServidor? logica = null, int tick = 20)
    {
        Tick = Math.Clamp(tick, 5, 60);
        _logica = logica ?? new Ps2RedeServidor();
        _s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        _s.Bind(new IPEndPoint(IPAddress.Any, porta));
        Porta = ((IPEndPoint)_s.LocalEndPoint!).Port;
    }

    /// <summary>A porta em que escuta (a pedida, ou a que o sistema deu se foi 0).</summary>
    public int Porta { get; }
    public long PacotesRecebidos { get; private set; }
    public long PacotesMandados { get; private set; }
    /// <summary>Os datagramas mandados (cada um junta até 16 pacotes de 32 bytes de um jogador) e as trocas por segundo.</summary>
    public long DatagramasMandados { get; private set; }
    public long BytesMandados { get; private set; }
    public long BytesRecebidos { get; private set; }
    public int Tick { get; }
    private readonly Dictionary<string, List<byte[]>> _fila = new();

    /// <summary>Olha a regra com a trava (a tela lê de outra thread).</summary>
    public T Ler<T>(Func<Ps2RedeServidor, T> f)
    {
        ArgumentNullException.ThrowIfNull(f);
        lock (_trava) return f(_logica);
    }

    /// <summary>Roda até o cancelamento. Cada linha nova do registro da regra vai para o log.</summary>
    public void Rodar(CancellationToken ct, Action<string>? log = null)
    {
        var buf = new byte[1500];
        EndPoint de = new IPEndPoint(IPAddress.Any, 0);
        var relogio = Stopwatch.StartNew();
        long passos = 0;
        int vistos = 0;
        while (!ct.IsCancellationRequested)
        {
            if (_s.Poll(2000, SelectMode.SelectRead))
            {
                int n;
                try
                {
                    n = _s.ReceiveFrom(buf, ref de);
                }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionReset)
                {
                    continue; // o Windows avisa assim que um pacote mandado antes não teve quem recebesse
                }
                BytesRecebidos += n;
                // o jogo junta os pacotes da troca num datagrama só (k x 32 bytes): cada pedaço é um pacote
                string quem = de.ToString()!;
                for (int o = 0; o + Ps2RedePacote.Tamanho <= n; o += Ps2RedePacote.Tamanho)
                {
                    PacotesRecebidos++;
                    List<Ps2RedeSaida> sai;
                    lock (_trava) sai = _logica.Receber(quem, buf.AsSpan(o, Ps2RedePacote.Tamanho));
                    Enfileirar(sai);
                }
            }
            while (passos < relogio.ElapsedMilliseconds * 60 / 1000)
            {
                passos++;
                List<Ps2RedeSaida> sai;
                lock (_trava) sai = _logica.Passo();
                Enfileirar(sai);
                if (passos % Math.Max(1, 60 / Tick) == 0) Esvaziar(); // a troca: um datagrama por jogador
            }
            if (log != null)
                lock (_trava)
                    for (; vistos < _logica.Registro.Count; vistos++) log(_logica.Registro[vistos]);
        }
    }

    private void Enfileirar(List<Ps2RedeSaida> sai)
    {
        foreach (var s in sai)
        {
            if (!_fila.TryGetValue(s.Para, out var l)) _fila[s.Para] = l = new List<byte[]>();
            l.Add(s.Bytes);
            PacotesMandados++;
        }
    }

    /// <summary>Manda o que juntou para cada jogador: até 16 pacotes por datagrama (o mesmo lote do jogo).</summary>
    private void Esvaziar()
    {
        foreach (var (para, l) in _fila)
        {
            if (l.Count == 0 || !IPEndPoint.TryParse(para, out var ep)) continue;
            foreach (var bloco in Juntar(l))
            {
                _s.SendTo(bloco, ep);
                DatagramasMandados++;
                BytesMandados += bloco.Length;
            }
            l.Clear();
        }
    }

    /// <summary>Os pacotes em datagramas de até 16 (512 bytes).</summary>
    public static List<byte[]> Juntar(IReadOnlyList<byte[]> pacotes)
    {
        ArgumentNullException.ThrowIfNull(pacotes);
        var r = new List<byte[]>();
        for (int i = 0; i < pacotes.Count; i += 16)
            r.Add(pacotes.Skip(i).Take(16).SelectMany(x => x).ToArray());
        return r;
    }

    public void Dispose() => _s.Dispose();

    /// <summary>Os endereços IPv4 do PC na rede local (o que se digita no REDE.CFG do jogo), das placas ligadas: primeiro as
    /// que têm roteador (a rede de casa); sem os 169.254 (a placa que não pegou endereço).</summary>
    public static List<string> EnderecosLocais()
    {
        var l = new List<(string Ip, bool Roteador)>();
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            var props = ni.GetIPProperties();
            bool roteador = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
            foreach (var a in props.UnicastAddresses)
                if (a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address) && !a.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
                    l.Add((a.Address.ToString(), roteador));
        }
        return l.OrderByDescending(x => x.Roteador).Select(x => x.Ip).ToList();
    }
}
