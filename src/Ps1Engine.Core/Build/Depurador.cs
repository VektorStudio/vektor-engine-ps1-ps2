using System.Buffers.Binary;
using System.Globalization;
using System.Net.Sockets;
using System.Text;

namespace Ps1Engine.Core.Build;

/// <summary>
/// O cliente do protocolo remoto do GDB para o servidor do DuckStation (item 8, 23/10: a tela do depurador no Studio; a
/// mesma conta do <c>tools/ps1debug/gdb.py</c>). O que o servidor do DuckStation faz (medido em 16/10 na 0.1-12070): ao
/// conectar a CPU para; "g" devolve 73 registradores de 32 bits (r0..r31, sr, lo, hi, bad, cause, pc e os de ponto
/// flutuante, que vêm "xxxxxxxx"); "m" lê a RAM, o scratchpad e a BIOS, mas não os registradores de E/S (E00); "Z0"/"z0",
/// "c", "s" e o Ctrl-C (03h) funcionam. O servidor liga com <c>[Debug] EnableGDBServer = true</c> (porta 2345).
/// </summary>
public sealed class GdbRemoto : IDisposable
{
    public const int Porta = 2345;
    public const int RegSr = 32, RegLo = 33, RegHi = 34, RegBad = 35, RegCause = 36, RegPc = 37;

    public static readonly string[] NomesGpr =
    [
        "zero", "at", "v0", "v1", "a0", "a1", "a2", "a3", "t0", "t1", "t2", "t3", "t4", "t5", "t6", "t7",
        "s0", "s1", "s2", "s3", "s4", "s5", "s6", "s7", "t8", "t9", "k0", "k1", "gp", "sp", "fp", "ra",
    ];

    private readonly TcpClient _tcp;
    private readonly NetworkStream _s;
    private readonly List<byte> _buf = [];

    /// <summary>A CPU está correndo (depois de um continuar).</summary>
    public bool Rodando { get; private set; }

    private GdbRemoto(TcpClient tcp)
    {
        _tcp = tcp;
        _s = tcp.GetStream();
    }

    /// <summary>Conecta ao servidor GDB (a CPU para ao conectar). Lança <see cref="IOException"/> sem o servidor.</summary>
    public static GdbRemoto Conectar(string host = "127.0.0.1", int porta = Porta, int prazoMs = 3000)
    {
        var tcp = new TcpClient();
        try
        {
            if (!tcp.ConnectAsync(host, porta).Wait(prazoMs)) throw new IOException($"sem resposta do servidor GDB em {host}:{porta}");
        }
        catch (AggregateException ex) when (ex.InnerException is SocketException se)
        {
            tcp.Dispose();
            throw new IOException($"sem o servidor GDB do DuckStation em {host}:{porta} ({se.Message}); ligue [Debug] EnableGDBServer = true", se);
        }
        var g = new GdbRemoto(tcp);
        g.Comando("?");
        return g;
    }

    public void Dispose()
    {
        _s.Dispose();
        _tcp.Dispose();
    }

    private void Enviar(string corpo)
    {
        int soma = 0;
        foreach (byte b in Encoding.Latin1.GetBytes(corpo)) soma += b;
        _s.Write(Encoding.Latin1.GetBytes($"${corpo}#{soma & 0xFF:x2}"));
    }

    private string Pacote(int prazoMs)
    {
        _s.ReadTimeout = prazoMs;
        var lido = new byte[65536];
        while (true)
        {
            int i = _buf.IndexOf((byte)'$');
            int j = i >= 0 ? _buf.IndexOf((byte)'#', i + 1) : -1;
            if (i >= 0 && j >= 0 && _buf.Count >= j + 3)
            {
                string corpo = Encoding.Latin1.GetString(_buf.GetRange(i + 1, j - i - 1).ToArray());
                _buf.RemoveRange(0, j + 3);
                _s.WriteByte((byte)'+');
                return corpo;
            }
            int n = _s.Read(lido, 0, lido.Length);
            if (n <= 0) throw new IOException("o DuckStation fechou a conexão do GDB");
            _buf.AddRange(lido.AsSpan(0, n).ToArray());
        }
    }

    /// <summary>Um comando com a CPU parada; a resposta. "E.." do servidor vira <see cref="InvalidOperationException"/>.</summary>
    public string Comando(string c, int prazoMs = 10000)
    {
        if (Rodando) throw new InvalidOperationException("a CPU está rodando: pause antes");
        Enviar(c);
        string r = Pacote(prazoMs);
        if (r.Length == 3 && r[0] == 'E') throw new InvalidOperationException($"o GDB recusou '{(c.Length > 24 ? c[..24] : c)}': {r}");
        return r;
    }

    public void Continuar()
    {
        if (Rodando) return;
        Enviar("c");
        Rodando = true;
    }

    /// <summary>Para a CPU (Ctrl-C); a resposta de parada.</summary>
    public string Pausar(int prazoMs = 5000)
    {
        if (!Rodando) return "já pausado";
        _s.WriteByte(0x03);
        string r = Pacote(prazoMs);
        Rodando = false;
        return r;
    }

    /// <summary>Depois de continuar: espera a CPU parar (um ponto de parada). null = não parou no prazo (segue rodando).</summary>
    public string? EsperarParada(int prazoMs)
    {
        try
        {
            string r = Pacote(prazoMs);
            Rodando = false;
            return r;
        }
        catch (IOException ex) when (ex.InnerException is SocketException { SocketErrorCode: SocketError.TimedOut })
        {
            return null;
        }
    }

    public string Passo() => Comando("s", 5000);

    public void PontoPor(uint endereco) => Comando($"Z0,{endereco:x},4");

    public void PontoTirar(uint endereco) => Comando($"z0,{endereco:x},4");

    /// <summary>Os registradores na ordem do GDB para MIPS (null = o servidor não tem: os de ponto flutuante).</summary>
    public uint?[] Registradores()
    {
        string g = Comando("g");
        var r = new uint?[g.Length / 8];
        for (int k = 0; k < r.Length; k++)
        {
            string h = g.Substring(k * 8, 8);
            r[k] = h.Contains('x', StringComparison.Ordinal) ? null : BinaryPrimitives.ReadUInt32LittleEndian(Convert.FromHexString(h));
        }
        return r;
    }

    /// <summary>Lê a memória (a RAM, o scratchpad, a BIOS; os registradores de E/S o servidor recusa).</summary>
    public byte[] Ler(uint endereco, int tamanho)
    {
        var saida = new List<byte>(tamanho);
        while (tamanho > 0)
        {
            int n = Math.Min(tamanho, 0x1800);
            saida.AddRange(Convert.FromHexString(Comando($"m{endereco:x},{n:x}")));
            endereco += (uint)n;
            tamanho -= n;
        }
        return [.. saida];
    }
}

/// <summary>Um símbolo do <c>MAIN.ELF</c>: o nome, o endereço, o tamanho e se é uma função.</summary>
public sealed record SimboloElf(string Nome, uint Endereco, uint Tamanho, bool Funcao);

/// <summary>
/// Os símbolos do <c>build/MAIN.ELF</c> do jogo (a mesma conta do <c>tools/ps1debug/elf.py</c>): o nome de um endereço
/// ("funcao+0x1C") e o endereço de um nome, para a tela do depurador.
/// </summary>
public sealed class ElfSimbolos
{
    public IReadOnlyList<SimboloElf> Simbolos { get; }
    private readonly Dictionary<string, SimboloElf> _porNome = [];

    private ElfSimbolos(List<SimboloElf> s)
    {
        s.Sort((a, b) => a.Endereco.CompareTo(b.Endereco));
        Simbolos = s;
        foreach (SimboloElf x in s) _porNome.TryAdd(x.Nome, x);
    }

    public static ElfSimbolos Ler(string arquivo)
    {
        byte[] d = File.ReadAllBytes(arquivo);
        if (d.Length < 0x34 || d[0] != 0x7F || d[1] != (byte)'E' || d[2] != (byte)'L' || d[3] != (byte)'F' || d[4] != 1 || d[5] != 1)
        {
            throw new InvalidDataException($"{arquivo} não é um ELF de 32 bits little-endian");
        }
        uint U32(int o) => BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(o));
        ushort U16(int o) => BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(o));
        int shoff = (int)U32(0x20), shentsize = U16(0x2E), shnum = U16(0x30);
        var simbolos = new List<SimboloElf>();
        for (int i = 0; i < shnum; i++)
        {
            int c = shoff + i * shentsize;
            if (U32(c + 4) != 2) continue; // SHT_SYMTAB
            int off = (int)U32(c + 16), tam = (int)U32(c + 20), link = (int)U32(c + 24);
            int strOff = (int)U32(shoff + link * shentsize + 16);
            for (int k = 0; k + 16 <= tam; k += 16)
            {
                int e = off + k;
                uint nome = U32(e), valor = U32(e + 4), tamanho = U32(e + 8);
                int tipo = d[e + 12] & 0xF;
                if (nome == 0 || valor < 0x80000000u || tipo is not (0 or 1 or 2)) continue;
                int ini = strOff + (int)nome, fim = Array.IndexOf(d, (byte)0, ini);
                simbolos.Add(new SimboloElf(Encoding.Latin1.GetString(d, ini, fim - ini), valor, tamanho, tipo == 2));
            }
        }
        return new ElfSimbolos(simbolos);
    }

    /// <summary>"funcao+0x1C" para um endereço dentro de uma função (ou até 64 KB depois de um símbolo sem tamanho).</summary>
    public string? NomeDe(uint endereco)
    {
        int lo = 0, hi = Simbolos.Count - 1, i = -1;
        while (lo <= hi)
        {
            int m = (lo + hi) / 2;
            if (Simbolos[m].Endereco <= endereco)
            {
                i = m;
                lo = m + 1;
            }
            else
            {
                hi = m - 1;
            }
        }
        for (; i >= 0; i--)
        {
            SimboloElf s = Simbolos[i];
            if (!s.Funcao && s.Tamanho == 0) continue;
            bool dentro = s.Tamanho > 0 ? endereco < s.Endereco + s.Tamanho : endereco - s.Endereco < 0x10000;
            if (!dentro) return null;
            uint o = endereco - s.Endereco;
            return o == 0 ? s.Nome : s.Nome + "+0x" + o.ToString("X", CultureInfo.InvariantCulture);
        }
        return null;
    }

    public uint? EnderecoDe(string nome) => _porNome.TryGetValue(nome, out SimboloElf? s) ? s.Endereco : null;
}
