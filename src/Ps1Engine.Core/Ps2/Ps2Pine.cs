using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;

namespace Ps1Engine.Core.Ps2;

/// <summary>O estado da máquina pelo PINE.</summary>
public enum Ps2PineEstado
{
    Rodando = 0,
    Pausado = 1,
    Desligado = 2,
}

/// <summary>
/// O cliente do PINE (07/11/2026), o canal de controle do PCSX2 (desde a 1.7; ligado no PCSX2.ini por <c>EnablePINE</c> e
/// <c>PINESlot</c>, que o <see cref="Ps2Pcsx2.Preparar"/> escreve). No Windows é um TCP em 127.0.0.1 na porta do slot. Cada
/// pedido: o tamanho total (u32, little-endian, contando os 4 bytes), o código (u8) e os argumentos; a resposta: o tamanho
/// total, o resultado (0 = certo, 0xFF = falhou) e os dados. Lê e escreve a memória do EE e diz o estado; não tem ponto de
/// parada nem os registradores (o PCSX2 2.8 não tem servidor GDB). Conferido contra o PCSX2 2.8.2 no teste
/// <c>Ps2DepuradorTests</c> (a versão, o estado e uma variável do ELF lida com o valor que o jogo escreveu).
/// </summary>
public sealed class Ps2Pine : IDisposable
{
    public const int SlotPadrao = 28011;

    private const byte Ler8 = 0x00, Ler16 = 0x01, Ler32 = 0x02, Ler64 = 0x03, Escrever8 = 0x04, Escrever16 = 0x05, Escrever32 = 0x06,
        Versao = 0x08, GravarEstado = 0x09, CarregarEstado = 0x0A, Titulo = 0x0B, Estado = 0x0F;
    private const byte Certo = 0x00;

    private readonly TcpClient _tcp;
    private readonly NetworkStream _rede;

    private Ps2Pine(TcpClient tcp)
    {
        _tcp = tcp;
        _rede = tcp.GetStream();
        _rede.ReadTimeout = 3000;
        _rede.WriteTimeout = 3000;
    }

    /// <summary>Liga no PCSX2 aberto (null = ninguém escutando no slot: o PCSX2 fechado ou sem o PINE ligado).</summary>
    public static Ps2Pine? Ligar(int slot = SlotPadrao, int esperaMs = 1000)
    {
        var tcp = new TcpClient { NoDelay = true };
        try
        {
            if (!tcp.ConnectAsync("127.0.0.1", slot).Wait(esperaMs))
            {
                tcp.Dispose();
                return null;
            }
            return new Ps2Pine(tcp);
        }
        catch (Exception e) when (e is SocketException or AggregateException or IOException)
        {
            tcp.Dispose();
            return null;
        }
    }

    public void Dispose()
    {
        _rede.Dispose();
        _tcp.Dispose();
    }

    /// <summary>Manda um pedido e devolve os dados da resposta (null = o PCSX2 recusou, por exemplo um endereço fora da RAM
    /// ou a máquina ainda sem jogo).</summary>
    private byte[]? Pedir(byte codigo, ReadOnlySpan<byte> args)
    {
        byte[] pedido = new byte[5 + args.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(pedido, (uint)pedido.Length);
        pedido[4] = codigo;
        args.CopyTo(pedido.AsSpan(5));
        _rede.Write(pedido);
        byte[] cab = LerExato(4);
        int total = (int)BinaryPrimitives.ReadUInt32LittleEndian(cab);
        if (total < 5 || total > 1 << 20) throw new IOException($"PINE: resposta com tamanho {total}");
        byte[] resto = LerExato(total - 4);
        return resto[0] == Certo ? resto[1..] : null;
    }

    private byte[] LerExato(int n)
    {
        byte[] b = new byte[n];
        int lidos = 0;
        while (lidos < n)
        {
            int r = _rede.Read(b, lidos, n - lidos);
            if (r <= 0) throw new IOException("PINE: o PCSX2 fechou a ligação");
            lidos += r;
        }
        return b;
    }

    private static byte[] Endereco(uint endereco)
    {
        byte[] a = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(a, endereco);
        return a;
    }

    /// <summary>A versão do PCSX2 (o texto que ele devolve).</summary>
    public string? LerVersao() => Texto(Pedir(Versao, []));

    /// <summary>O título do jogo aberto.</summary>
    public string? LerTitulo() => Texto(Pedir(Titulo, []));

    private static string? Texto(byte[]? d)
    {
        if (d == null || d.Length < 4) return null;
        int n = (int)BinaryPrimitives.ReadUInt32LittleEndian(d);
        n = Math.Clamp(n, 0, d.Length - 4);
        return Encoding.UTF8.GetString(d, 4, n).TrimEnd('\0');
    }

    public Ps2PineEstado? LerEstado() => Pedir(Estado, []) is { Length: >= 4 } d ? (Ps2PineEstado)BinaryPrimitives.ReadUInt32LittleEndian(d) : null;

    public byte? Ler1(uint endereco) => Pedir(Ler8, Endereco(endereco)) is { Length: >= 1 } d ? d[0] : null;

    public ushort? Ler2(uint endereco) => Pedir(Ler16, Endereco(endereco)) is { Length: >= 2 } d ? BinaryPrimitives.ReadUInt16LittleEndian(d) : null;

    public uint? Ler4(uint endereco) => Pedir(Ler32, Endereco(endereco)) is { Length: >= 4 } d ? BinaryPrimitives.ReadUInt32LittleEndian(d) : null;

    public ulong? Ler8Bytes(uint endereco) => Pedir(Ler64, Endereco(endereco)) is { Length: >= 8 } d ? BinaryPrimitives.ReadUInt64LittleEndian(d) : null;

    /// <summary>Lê um bloco (de 4 em 4 bytes; o que falhar fica null).</summary>
    public byte[]? LerBloco(uint endereco, int tamanho)
    {
        var r = new byte[tamanho];
        for (int i = 0; i < tamanho; i += 4)
        {
            if (Ler4(endereco + (uint)i) is not { } v) return null;
            byte[] b = BitConverter.GetBytes(v);
            Array.Copy(b, 0, r, i, Math.Min(4, tamanho - i));
        }
        return r;
    }

    public bool Escrever1(uint endereco, byte valor) => Pedir(Escrever8, [.. Endereco(endereco), valor]) != null;

    public bool Escrever2(uint endereco, ushort valor)
    {
        byte[] v = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(v, valor);
        return Pedir(Escrever16, [.. Endereco(endereco), .. v]) != null;
    }

    public bool Escrever4(uint endereco, uint valor) => Pedir(Escrever32, [.. Endereco(endereco), .. Endereco(valor)]) != null;

    /// <summary>Grava o estado da máquina no slot (1 a 10) do PCSX2.</summary>
    public bool GravarNoSlot(byte slot) => Pedir(GravarEstado, [slot]) != null;

    public bool CarregarDoSlot(byte slot) => Pedir(CarregarEstado, [slot]) != null;
}
