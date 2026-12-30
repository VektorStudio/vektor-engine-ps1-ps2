using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Ps1Engine.Core.Build;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A tela do depurador (item 8, 23/10): o protocolo do GDB (com um servidor de mentira que responde como o do DuckStation,
/// medido em 16/10: "?" = S02, "g" com 73 registradores e os de ponto flutuante "xxxxxxxx", "m", "Z0"/"z0", "c", "s" e
/// o Ctrl-C) e os nomes do ELF; e o ViewModel da aba usando os dois.
/// </summary>
public sealed class DepuradorTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("depurador_").FullName;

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

    /// <summary>Um ELF de 32 bits com uma tabela de símbolos: Main em 80010000 (função, 0x40 bytes) e g_Vida em 80020000.</summary>
    private static byte[] ElfDeTeste()
    {
        byte[] nomes = Encoding.Latin1.GetBytes("\0Main\0g_Vida\0");
        var sym = new byte[16 * 3];
        void Simbolo(int i, uint nome, uint valor, uint tam, byte info)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(sym.AsSpan(i * 16), nome);
            BinaryPrimitives.WriteUInt32LittleEndian(sym.AsSpan(i * 16 + 4), valor);
            BinaryPrimitives.WriteUInt32LittleEndian(sym.AsSpan(i * 16 + 8), tam);
            sym[i * 16 + 12] = info;
        }
        Simbolo(1, 1, 0x80010000, 0x40, 0x12); // GLOBAL FUNC
        Simbolo(2, 6, 0x80020000, 4, 0x11);    // GLOBAL OBJECT
        const int cab = 0x34, shoff = 0x100;
        int symOff = cab, strOff = cab + sym.Length;
        var d = new byte[shoff + 3 * 40];
        d[0] = 0x7F; d[1] = (byte)'E'; d[2] = (byte)'L'; d[3] = (byte)'F'; d[4] = 1; d[5] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(0x20), shoff);
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0x2E), 40);
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0x30), 3);
        sym.CopyTo(d, symOff);
        nomes.CopyTo(d, strOff);
        // seção 1: SYMTAB (link = 2), seção 2: STRTAB
        int s1 = shoff + 40, s2 = shoff + 80;
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(s1 + 4), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(s1 + 16), (uint)symOff);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(s1 + 20), (uint)sym.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(s1 + 24), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(s2 + 4), 3);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(s2 + 16), (uint)strOff);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(s2 + 20), (uint)nomes.Length);
        return d;
    }

    /// <summary>Um servidor GDB de mentira na porta devolvida; guarda os comandos que recebeu.</summary>
    private static (int Porta, List<string> Recebidos, Thread T) Servidor()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int porta = ((IPEndPoint)l.LocalEndpoint).Port;
        var recebidos = new List<string>();
        var memoria = new byte[0x100];
        for (int i = 0; i < memoria.Length; i++) memoria[i] = (byte)i;
        var t = new Thread(() =>
        {
            using TcpClient c = l.AcceptTcpClient();
            using NetworkStream s = c.GetStream();
            var buf = new List<byte>();
            void Responder(string corpo)
            {
                int soma = Encoding.Latin1.GetBytes(corpo).Sum(b => b) & 0xFF;
                s.Write(Encoding.Latin1.GetBytes($"${corpo}#{soma:x2}"));
            }
            var lido = new byte[4096];
            while (true)
            {
                int n;
                try
                {
                    n = s.Read(lido, 0, lido.Length);
                }
                catch (IOException)
                {
                    break;
                }
                if (n <= 0) break;
                buf.AddRange(lido.AsSpan(0, n).ToArray());
                while (true)
                {
                    if (buf.Count > 0 && buf[0] == (byte)'+') { buf.RemoveAt(0); continue; }
                    if (buf.Count > 0 && buf[0] == 0x03) { buf.RemoveAt(0); lock (recebidos) recebidos.Add("^C"); Responder("S02"); continue; }
                    int i = buf.IndexOf((byte)'$'), j = i >= 0 ? buf.IndexOf((byte)'#', i) : -1;
                    if (i < 0 || j < 0 || buf.Count < j + 3) break;
                    string cmd = Encoding.Latin1.GetString(buf.GetRange(i + 1, j - i - 1).ToArray());
                    buf.RemoveRange(0, j + 3);
                    s.WriteByte((byte)'+');
                    lock (recebidos) recebidos.Add(cmd);
                    if (cmd == "?") Responder("S02");
                    else if (cmd == "g")
                    {
                        var sb = new StringBuilder();
                        for (int r = 0; r < 73; r++)
                        {
                            uint v = r == GdbRemoto.RegPc ? 0x80010008u : r == 29 ? 0x801FFF00u : (uint)r;
                            sb.Append(r >= 38 ? "xxxxxxxx" : Convert.ToHexString(BitConverter.GetBytes(v)).ToLowerInvariant());
                        }
                        Responder(sb.ToString());
                    }
                    else if (cmd.StartsWith('m'))
                    {
                        string[] p = cmd[1..].Split(',');
                        uint a = Convert.ToUInt32(p[0], 16);
                        int tam = Convert.ToInt32(p[1], 16);
                        if (a is < 0x80010000 or >= 0x80010100) Responder("E00");
                        else Responder(Convert.ToHexString(memoria, (int)(a - 0x80010000), tam).ToLowerInvariant());
                    }
                    else if (cmd.StartsWith('Z') || cmd.StartsWith('z')) Responder("OK");
                    else if (cmd == "s") Responder("S05");
                    else if (cmd == "c") { }
                    else Responder("");
                }
            }
            l.Stop();
        }) { IsBackground = true };
        t.Start();
        return (porta, recebidos, t);
    }

    [Fact]
    public void TheElfGivesNamesToAddresses()
    {
        string elf = Path.Combine(_dir, "MAIN.ELF");
        File.WriteAllBytes(elf, ElfDeTeste());
        ElfSimbolos s = ElfSimbolos.Ler(elf);
        Assert.Equal(2, s.Simbolos.Count);
        Assert.Equal("Main", s.NomeDe(0x80010000));
        Assert.Equal("Main+0x8", s.NomeDe(0x80010008));
        Assert.Null(s.NomeDe(0x80010040));                                  // depois do fim da função
        Assert.Equal("g_Vida", s.NomeDe(0x80020000));
        Assert.Equal(0x80020000u, s.EnderecoDe("g_Vida"));
        Assert.Null(s.EnderecoDe("nao_existe"));
        File.WriteAllBytes(Path.Combine(_dir, "ruim.elf"), [1, 2, 3]);
        Assert.Throws<InvalidDataException>(() => ElfSimbolos.Ler(Path.Combine(_dir, "ruim.elf")));
    }

    [Fact]
    public void TheGdbProtocolTalksLikeTheDuckStationServer()
    {
        var (porta, recebidos, _) = Servidor();
        using GdbRemoto g = GdbRemoto.Conectar("127.0.0.1", porta);
        uint?[] r = g.Registradores();
        Assert.Equal(73, r.Length);
        Assert.Equal(0x80010008u, r[GdbRemoto.RegPc]);
        Assert.Equal(0x801FFF00u, r[29]);                                   // sp
        Assert.Null(r[40]);                                                 // ponto flutuante: o PS1 não tem
        Assert.Equal([0, 1, 2, 3], g.Ler(0x80010000, 4));
        Assert.Throws<InvalidOperationException>(() => g.Ler(0x1F801000, 4)); // E/S: o servidor recusa (E00)
        g.PontoPor(0x80010010);
        g.PontoTirar(0x80010010);
        Assert.Equal("S05", g.Passo());
        g.Continuar();
        Assert.True(g.Rodando);
        Assert.Throws<InvalidOperationException>(() => g.Registradores()); // rodando: pause antes
        Assert.Equal("S02", g.Pausar());
        Assert.False(g.Rodando);
        lock (recebidos) Assert.Equal(["?", "g", "m80010000,4", "m1f801000,4", "Z0,80010010,4", "z0,80010010,4", "s", "c", "^C"], recebidos);
        Assert.Throws<IOException>(() => GdbRemoto.Conectar("127.0.0.1", 1, 500));
    }

    [Fact]
    public void TheTabShowsRegistersMemoryAndBreakpointsWithNames()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "build"));
        File.WriteAllBytes(Path.Combine(_dir, "build", "MAIN.ELF"), ElfDeTeste());
        var (porta, recebidos, _) = Servidor();
        using var vm = new DepuradorViewModel(() => _dir) { Porta = porta };
        vm.PorPonto();
        Assert.Contains("conecte primeiro", vm.Status, StringComparison.Ordinal);
        vm.Conectar();
        Assert.True(vm.Conectado, vm.Status);
        Assert.Contains("2 símbolos", vm.Status, StringComparison.Ordinal);
        Assert.Equal("pc = 80010008 Main+0x8", vm.Pc);
        Assert.Contains(vm.Registradores, x => x is { Nome: "sp", Valor: "801FFF00" });
        Assert.Equal(38, vm.Registradores.Count);
        Assert.StartsWith("80010000  00 01 02 03", vm.Memoria, StringComparison.Ordinal);
        vm.EnderecoMemoria = "Main";                                        // pelo nome do ELF
        vm.LerMemoria();
        Assert.StartsWith("80010000", vm.Memoria, StringComparison.Ordinal);
        vm.NovoPonto = "Main";
        vm.PorPonto();
        Assert.Equal(["80010000 Main"], vm.Pontos);
        vm.NovoPonto = "zzz";
        vm.PorPonto();
        Assert.Contains("não é um endereço", vm.Status, StringComparison.Ordinal);
        vm.Continuar();
        Assert.True(vm.Rodando);
        vm.Pausar();
        Assert.False(vm.Rodando);
        vm.PontoEscolhido = vm.Pontos[0];
        vm.TirarPonto();
        Assert.Empty(vm.Pontos);
        vm.Desconectar();
        Assert.False(vm.Conectado);
        lock (recebidos) Assert.Contains("Z0,80010000,4", recebidos);
    }
}
