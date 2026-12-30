using System.Buffers.Binary;
using System.Text;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A fita do PS2 (item 49k), do lado do Studio: o FITA.BIN no formato do fita.c lido (e o estragado recusado), recolhido
/// do host: para fitas/ do projeto com a data, e as fitas listadas da mais nova para a mais velha. (A gravação e a
/// repetição de verdade, no Play!, são das rodadas "fita: gravar" e "fita: repetir" do gate ps2.)
/// </summary>
[Collection("Ps2")]
public sealed class Ps2FitaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2fita_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2FitaTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    /// <summary>Uma fita como o fita.c grava: "PS2FITA2", as entradas, os quadros, o quadro do fim, o resumo e 32 bytes por
    /// entrada (com os botões dos 4 lutadores, item 55); com v1, a versão antiga de 24 bytes por entrada.</summary>
    private static byte[] Fita(params int[] repeticoes) => FitaV(false, repeticoes);

    private static byte[] FitaV(bool v1, params int[] repeticoes)
    {
        int t = v1 ? 24 : 32;
        var d = new byte[24 + t * repeticoes.Length];
        Encoding.ASCII.GetBytes(v1 ? "PS2FITA1" : "PS2FITA2").CopyTo(d, 0);
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(8), repeticoes.Length);
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(12), repeticoes.Sum());
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(16), repeticoes.Sum());
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(20), 0xC0FFEE11);
        for (int i = 0; i < repeticoes.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(24 + t * i), (ushort)repeticoes[i]);
            BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(24 + t * i + 4), (uint)(i * 16)); // os botões
            if (!v1) BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(24 + t * i + 26), (ushort)(0x0012 + i)); // o 2º lutador
        }
        return d;
    }

    [Fact]
    public void TapeFromTheGameIsReadAndTheBrokenOneRefused()
    {
        Ps2FitaInfo i = Ps2Fita.Ler(Fita(205, 4, 51, 50))!;
        Assert.Equal((4, 310, 310, 0xC0FFEE11u), (i.Entradas, i.Quadros, i.QuadroFinal, i.Resumo));
        Assert.Equal(310 / 60.0, i.Segundos, 6);
        // a versão 1 (sem os lutadores) ainda é lida; cortada no meio, não
        Ps2FitaInfo v1 = Ps2Fita.Ler(FitaV(true, 205, 4, 51, 50))!;
        Assert.Equal((4, 310), (v1.Entradas, v1.Quadros));
        Assert.Equal(24, Ps2Fita.BytesPorEntrada(FitaV(true, 1)));
        Assert.Equal(32, Ps2Fita.BytesPorEntrada(Fita(1)));
        Assert.Null(Ps2Fita.Ler(Fita(205, 4, 51, 50)[..^8]));
        byte[] ruim = Fita(10, 20);
        ruim[0] = (byte)'X';
        Assert.Null(Ps2Fita.Ler(ruim));
        ruim = Fita(10, 20);
        BinaryPrimitives.WriteUInt16LittleEndian(ruim.AsSpan(24), 0); // uma entrada sem repetição
        Assert.Null(Ps2Fita.Ler(ruim));
        ruim = Fita(10, 20);
        BinaryPrimitives.WriteInt32LittleEndian(ruim.AsSpan(12), 31); // os quadros não batem com as entradas
        Assert.Null(Ps2Fita.Ler(ruim));
        Assert.Null(Ps2Fita.Ler(Fita(10, 20)[..30])); // cortada
    }

    [Fact]
    public void RecordedTapeGoesToTheProjectAndIsListedNewestFirst()
    {
        string host = Path.Combine(_dir, "host"), proj = Path.Combine(_dir, "proj");
        Directory.CreateDirectory(host);
        Directory.CreateDirectory(proj);
        Assert.Null(Ps2Fita.Recolher(proj, host, DateTime.Now)); // o jogo não gravou nada
        File.WriteAllBytes(Path.Combine(host, Ps2Fita.ArquivoHost), [1, 2, 3]);
        Assert.Null(Ps2Fita.Recolher(proj, host, DateTime.Now)); // nem uma fita
        File.WriteAllBytes(Path.Combine(host, Ps2Fita.ArquivoHost), Fita(100));
        string a = Ps2Fita.Recolher(proj, host, new DateTime(2026, 10, 15, 20, 1, 2))!;
        Assert.Equal(Path.Combine(proj, "fitas", "partida_20261015_200102.fita2"), a);
        Assert.False(File.Exists(Path.Combine(host, Ps2Fita.ArquivoHost))); // saiu do host: (a próxima gravação começa limpa)
        File.SetLastWriteTimeUtc(a, DateTime.UtcNow.AddMinutes(-5));
        File.WriteAllBytes(Path.Combine(host, Ps2Fita.ArquivoHost), Fita(50, 50));
        string b = Ps2Fita.Recolher(proj, host, new DateTime(2026, 10, 15, 20, 9, 0))!;
        Assert.Equal([b, a], Ps2Fita.Listar(proj));
        Assert.Equal(100, Ps2Fita.Ler(File.ReadAllBytes(b))!.Quadros);
    }
}
