using System.Text;
using Ps1Engine.Core.Build;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// P2 (30/10): a fita 2 (em trechos). O cabeçalho é o mesmo da fita 1 com o magic "PS1FITA2"; a fita só está pronta
/// quando o jogo reescreve o cabeçalho com os quadros (antes, 0: a gravação ainda vai aos pedaços); os trechos abrem em
/// quadros pelo count (os bytes 10 e 11; 0 vale 1); e o tape.h do jogo diz o mesmo formato.
/// </summary>
public sealed class TapeFita2Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "fita2_" + Guid.NewGuid().ToString("N"));

    public TapeFita2Tests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    private static byte[] Fita2(int quadros, params (byte Botao, int Count)[] trechos)
    {
        var b = new List<byte>(Encoding.ASCII.GetBytes("PS1FITA2"));
        b.AddRange(BitConverter.GetBytes(quadros));
        b.AddRange(BitConverter.GetBytes(quadros));
        b.AddRange(BitConverter.GetBytes(0x1234u));
        b.AddRange(BitConverter.GetBytes(trechos.Length));
        foreach (var (botao, count) in trechos)
        {
            var t = new byte[12];
            t[2] = botao;
            t[8] = 1; // 1 VSync
            t[10] = (byte)(count & 0xFF);
            t[11] = (byte)(count >> 8);
            b.AddRange(t);
        }
        return [.. b];
    }

    [Fact]
    public void OsTrechosAbremEmQuadros()
    {
        string f = Path.Combine(_dir, "a.fita");
        File.WriteAllBytes(f, Fita2(7010, (1, 7000), (2, 0), (3, 9)));
        Assert.Equal((7010, 7010, 0x1234u), TapeSession.ReadHeader(f));
        List<byte[]> q = TapeSession.Quadros(f);
        Assert.Equal(7010, q.Count); // 7000 + 1 (o count 0 vale 1) + 9
        Assert.Equal(1, q[0][2]);
        Assert.Equal(1, q[6999][2]);
        Assert.Equal(2, q[7000][2]);
        Assert.Equal(3, q[7009][2]);
        Assert.Equal(0, q[7009][10]); // o quadro aberto não leva o count
    }

    [Fact]
    public void AFitaSoEstaProntaComOsQuadrosNoCabecalho()
    {
        string f = Path.Combine(_dir, "b.fita");
        File.WriteAllBytes(f, Fita2(0)); // a gravação começou: o cabeçalho com 0 quadros
        Assert.False(TapeSession.Pronta(f));
        File.WriteAllBytes(f, Fita2(60, (5, 60)));
        Assert.True(TapeSession.Pronta(f));
        File.WriteAllBytes(f, Encoding.ASCII.GetBytes("OUTRACOISA").Concat(new byte[20]).ToArray());
        Assert.False(TapeSession.Pronta(f));
        Assert.Null(TapeSession.ReadHeader(f));
    }

    [Fact]
    public void OTapeDoJogoDizOMesmoFormato()
    {
        string raiz = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(raiz, "projects", "MeuJogoPS1"))) raiz = Path.GetDirectoryName(raiz)!;
        string h = File.ReadAllText(Path.Combine(raiz, "engines", "ps1", "include", "tape.h"));
        Assert.Contains("#define TAPE_MAGIC2 \"PS1FITA2\"", h, StringComparison.Ordinal);
        Assert.Contains("#define TAPE_RUN_BUF 512u", h, StringComparison.Ordinal);
        string c = File.ReadAllText(Path.Combine(raiz, "engines", "ps1", "src", "tape.c"));
        Assert.Contains("(uint32_t)t->spare[1] | ((uint32_t)t->spare[2] << 8)", c, StringComparison.Ordinal); // o count nos bytes 10 e 11
    }
}
