using System.Net;
using System.Net.Sockets;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Ps1Engine.Core.Build;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O item C da depuração pela rede (18/11/2026): o GDB do console dentro do Studio. Sem o PS2 aqui, um servidor GDB de
/// mentira faz o papel do stub do ps2gdb (o mesmo protocolo): o painel pausa, continua, dá um passo, lê a memória por
/// endereço e põe e tira pontos de parada. A ordem dos registradores do ps2gdb fica para o teste no console (item A).
/// </summary>
public sealed class Ps2DepurarConsoleTests
{
    private const uint Base = 0x00100000;

    [AvaloniaFact]
    public void OPainelDepuraPeloProtocoloDoGdb()
    {
        (int porta, List<string> recebidos, Thread t) = Servidor();
        var p = new Ps2DepurarConsolePanel(_ => Task.FromResult<(GdbRemoto?, ElfSimbolos?, string?)>((null, null, "sem console")), () => { });
        var w = new Window { Content = p, Width = 900, Height = 700 };
        w.Show();
        using GdbRemoto g = GdbRemoto.Conectar("127.0.0.1", porta, 3000);
        p.Usar(g, null);
        Dispatcher.UIThread.RunJobs();
        Button B(string nome) => p.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == nome);
        TextBox T(string nome) => p.GetLogicalDescendants().OfType<TextBox>().Single(b => b.Name == nome);
        void Clicar(string nome)
        {
            B(nome).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
        }

        // ler 64 bytes num endereço: o valor de 4 bytes e o hexa
        T("GdbAlvo").Text = "0x00100010";
        Clicar("GdbLer");
        Assert.Contains("0x00100010: valor (4 bytes) = 319951120 (0x13121110)", p.Saida, StringComparison.Ordinal);
        // um endereço fora da memória do servidor: o erro vira uma linha, o painel segue ligado
        T("GdbAlvo").Text = "0x00200000";
        Clicar("GdbLer");
        Assert.Contains("✖ ler:", p.Saida, StringComparison.Ordinal);
        // um nome sem símbolos: diz que não achou
        T("GdbAlvo").Text = "jogador_vida";
        Clicar("GdbLer");
        Assert.Contains("não achei esse nome", p.Saida, StringComparison.Ordinal);

        // o ponto de parada: Z0 ao pôr, z0 ao tirar
        T("GdbPonto").Text = "0x00100040";
        Clicar("GdbPontoPor");
        Assert.Equal([0x00100040u], p.Pontos);
        Clicar("GdbPontoTirar");
        Assert.Empty(p.Pontos);

        // um passo, continuar e pausar (o Ctrl-C)
        Clicar("GdbPasso");
        Assert.Contains("um ponto de parada ou um passo", p.Saida, StringComparison.Ordinal);
        Clicar("GdbContinuar");
        Assert.True(g.Rodando);
        Clicar("GdbPausar");
        Assert.False(g.Rodando);
        Assert.Contains("⏸ Parou: pausado", p.Saida, StringComparison.Ordinal);

        Clicar("GdbRegistradores");
        Assert.Contains("🧮 Os registradores", p.Saida, StringComparison.Ordinal);

        lock (recebidos)
        {
            Assert.Contains("Z0,100040,4", recebidos);
            Assert.Contains("z0,100040,4", recebidos);
            Assert.Contains("s", recebidos);
            Assert.Contains("c", recebidos);
            Assert.Contains("^C", recebidos);
        }
        if (Environment.GetEnvironmentVariable("TEMAS_SAIDA") is { } saida)
        {
            Directory.CreateDirectory(saida);
            Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)?.Save(Path.Combine(saida, "ps2_gdb_studio.png"));
        }
        Clicar("GdbDesligar");
        Assert.False(B("GdbPausar").IsEnabled);
        w.Close();
        t.Join(3000);
    }

    [Fact]
    public void AParadaDoGdbEmPalavras()
    {
        Assert.StartsWith("um ponto de parada ou um passo", Ps2DepurarConsolePanel.Parada("S05"), StringComparison.Ordinal);
        Assert.StartsWith("falha de memória", Ps2DepurarConsolePanel.Parada("T0b25:00100000;"), StringComparison.Ordinal);
    }

    /// <summary>Um stub GDB de mentira (o protocolo do ps2gdb): a memória de 0x00100000 a 0x001000FF.</summary>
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
                    if (cmd == "?") Responder("S05");
                    else if (cmd == "g") Responder(string.Concat(Enumerable.Repeat("0000000000000000", 40)));
                    else if (cmd.StartsWith('m'))
                    {
                        string[] p = cmd[1..].Split(',');
                        uint a = Convert.ToUInt32(p[0], 16);
                        int tam = Convert.ToInt32(p[1], 16);
                        if (a < Base || a + tam > Base + 0x100) Responder("E01");
                        else Responder(Convert.ToHexString(memoria, (int)(a - Base), tam).ToLowerInvariant());
                    }
                    else if (cmd.StartsWith('Z') || cmd.StartsWith('z')) Responder("OK");
                    else if (cmd == "s") Responder("S05");
                    else if (cmd == "c") { /* roda: só responde ao Ctrl-C */ }
                    else Responder("");
                }
            }
            l.Stop();
        }) { IsBackground = true };
        t.Start();
        return (porta, recebidos, t);
    }
}
