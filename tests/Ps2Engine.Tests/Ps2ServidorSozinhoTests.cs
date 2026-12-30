using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Ps1Engine.Core.Ps2.Rede;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O item 55, E9: o servidor do jogo online num programa pequeno (src/Ps2Servidor), separado do Studio, para o container
/// container Linux. Confere que ele só usa o .NET (nada do Studio nas dependências) e que o executável de verdade responde
/// pela UDP (o OLA dá um número) e para sozinho.
/// </summary>
public sealed class Ps2ServidorSozinhoTests
{
    private static string Pasta()
    {
        string raiz = Raiz.Repo();
        foreach (string conf in (string[])["Debug", "Release"])
        {
            string d = Path.Combine(raiz, "src", "Ps2Servidor", "bin", conf, "net8.0");
            if (File.Exists(Path.Combine(d, "ps2servidor.dll"))) return d;
        }
        throw new FileNotFoundException("o ps2servidor não foi compilado (src/Ps2Servidor)");
    }

    [Fact]
    public void OServidorSozinhoSoPrecisaDoDotnet()
    {
        string raiz = Raiz.Repo();
        string proj = File.ReadAllText(Path.Combine(raiz, "src", "Ps2Servidor", "Ps2Servidor.csproj"));
        Assert.DoesNotContain("PackageReference", proj, StringComparison.Ordinal);
        Assert.DoesNotContain("ProjectReference", proj, StringComparison.Ordinal);
        string deps = File.ReadAllText(Path.Combine(Pasta(), "ps2servidor.deps.json"));
        foreach (string nao in (string[])["SkiaSharp", "Avalonia", "Ps1Engine.Core"])
            Assert.DoesNotContain(nao, deps, StringComparison.Ordinal);
        // os arquivos da rede ligados são os mesmos do Core (a regra do servidor é uma só)
        foreach (string arq in (string[])["Ps2RedePacote.cs", "Ps2RedeServidor.cs", "Ps2RedeServidorUdp.cs", "Ps2RedeUpnp.cs"])
            Assert.Contains(@"..\Ps1Engine.Core\Ps2\Rede\" + arq, proj, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OExecutavelRespondeOOlaPelaUdpEParaSozinho()
    {
        int porta;
        using (var t = new UdpClient(0))
            porta = ((IPEndPoint)t.Client.LocalEndPoint!).Port;
        string exe = Path.Combine(Pasta(), OperatingSystem.IsWindows() ? "ps2servidor.exe" : "ps2servidor");
        var psi = new ProcessStartInfo(exe) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string a in (string[])["--porta", porta.ToString(System.Globalization.CultureInfo.InvariantCulture), "--segundos", "4", "--tick", "60"])
            psi.ArgumentList.Add(a);
        using Process p = Process.Start(psi)!;
        Task<string> saida = p.StandardOutput.ReadToEndAsync();
        using var c = new UdpClient(0);
        c.Client.ReceiveTimeout = 500;
        var ola = new Ps2RedePacote(Ps2RedeTipo.Ola, Ps2RedePacote.SemId, "TESTE"u8.ToArray());
        var canal = new Ps2RedeCanal();
        Ps2RedePacote? resposta = null;
        var relogio = Stopwatch.StartNew();
        while (resposta is null && relogio.Elapsed < TimeSpan.FromSeconds(3))
        {
            var pc = ola.Copia();
            canal.Enviar(pc, true, 1);
            c.Send(pc.Montar(), new IPEndPoint(IPAddress.Loopback, porta));
            try
            {
                IPEndPoint? de = null;
                byte[] b = c.Receive(ref de);
                for (int i = 0; i + 32 <= b.Length && resposta is null; i += 32)
                    if (Ps2RedePacote.Ler(b.AsSpan(i, 32)) is { Tipo: Ps2RedeTipo.Ola } r) resposta = r;
            }
            catch (SocketException)
            {
                // ainda subindo
            }
        }
        Assert.True(p.WaitForExit(10000), "o servidor não parou sozinho com --segundos");
        string texto = await saida;
        Assert.NotNull(resposta);
        Assert.Equal(0, resposta!.D[0]); // o 1º jogador ganha o número 0
        Assert.Contains($"escutando a porta UDP {porta}", texto, StringComparison.Ordinal);
        Assert.Contains("[PS2 SERVIDOR] parado", texto, StringComparison.Ordinal);
        Assert.Equal(0, p.ExitCode);
    }
}
