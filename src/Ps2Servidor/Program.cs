using System.Globalization;
using System.Text.Json.Nodes;
using Ps1Engine.Core.Ps2.Rede;

namespace Ps2Servidor;

/// <summary>
/// <c>ps2servidor [--porta 27200] [--max-salas 25] [--paginas 10] [--tick 20] [--upnp] [--segundos S] [--json]</c>: o servidor
/// do jogo online do PS2 sozinho (item 55, E9), o mesmo do <c>ps1cli ps2 servidor</c> (a mesma regra:
/// <see cref="Ps2RedeServidor"/>), num programa pequeno que só precisa do .NET 8 (roda em container Linux).
/// Além do lobby e do cooperativo, retransmite os botões da luta (o <see cref="Ps2RedeTipo.Botoes"/>, item 55 E8). Para a
/// luta, <c>--tick 60</c>: cada jogador recebe os botões dos outros a cada quadro (com 20, a cada 3 quadros, juntados).
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        string? Opt(string n)
        {
            int i = Array.FindIndex(args, a => a.Equals(n, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        int Num(string n, int padrao) => int.TryParse(Opt(n), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : padrao;
        if (args.Contains("--ajuda", StringComparer.OrdinalIgnoreCase) || args.Contains("-h", StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine("Uso: ps2servidor [--porta 27200] [--max-salas 25] [--paginas 10] [--tick 20] [--upnp] [--segundos S] [--json]");
            return 0;
        }
        int porta = Num("--porta", Ps2RedeServidor.PortaPadrao), segundos = Num("--segundos", 0);
        int maxSalas = Num("--max-salas", Ps2RedeServidor.MaxSalas), paginas = Num("--paginas", Ps2RedeServidor.MaxPaginas), tick = Num("--tick", 20);
        bool upnp = args.Contains("--upnp", StringComparer.OrdinalIgnoreCase), json = args.Contains("--json", StringComparer.OrdinalIgnoreCase);
        void Dizer(string evento, string texto)
        {
            if (json) Console.WriteLine(new JsonObject { ["evento"] = evento, ["texto"] = texto }.ToJsonString());
            else Console.WriteLine(texto);
        }
        Ps2RedeServidorUdp srv;
        try
        {
            srv = new Ps2RedeServidorUdp(porta, new Ps2RedeServidor(0, maxSalas, paginas), tick);
        }
        catch (System.Net.Sockets.SocketException e)
        {
            Console.Error.WriteLine($"ERRO: a porta UDP {porta} não abriu ({e.Message}). Outro servidor já está rodando? Use --porta.");
            return 1;
        }
        using (srv)
        {
            var ips = Ps2RedeServidorUdp.EnderecosLocais();
            var (s, pag) = srv.Ler(x => (x.SalasMaximas, x.PaginasMaximas));
            Dizer("inicio", $"[PS2 SERVIDOR] escutando a porta UDP {srv.Porta}; até {s} salas em até {pag} páginas; {srv.Tick} trocas por segundo com cada jogador; "
                            + $"{Environment.OSVersion.Platform} ({System.Runtime.InteropServices.RuntimeInformation.OSDescription}).");
            Dizer("enderecos", ips.Count > 0
                ? $"No jogo (Rede > Servidor), digite um destes endereços: {string.Join(", ", ips)} (porta {srv.Porta})."
                : "Nenhuma placa de rede ligada: o PS2 não vai achar o servidor.");
            if (upnp)
            {
                var (ok, msg) = Ps2RedeUpnp.AbrirAsync(srv.Porta, ips.FirstOrDefault() ?? "").GetAwaiter().GetResult();
                Dizer("upnp", ok ? $"UPnP: porta {srv.Porta} aberta no roteador ({msg})." : $"UPnP: não abriu ({msg}).");
                upnp = ok;
            }
            using var cts = segundos > 0 ? new CancellationTokenSource(TimeSpan.FromSeconds(segundos)) : new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
            };
            // no container o "docker stop" manda SIGTERM: para limpo também (o aviso sai antes do cts acabar)
            EventHandler sair = (_, _) =>
            {
                try
                {
                    cts.Cancel();
                }
                catch (ObjectDisposedException)
                {
                    // já parou
                }
            };
            AppDomain.CurrentDomain.ProcessExit += sair;
            srv.Rodar(cts.Token, l => Dizer("registro", json ? l : "  " + l));
            AppDomain.CurrentDomain.ProcessExit -= sair;
            if (upnp)
            {
                var (ok, msg) = Ps2RedeUpnp.FecharAsync(srv.Porta).GetAwaiter().GetResult();
                Dizer("upnp", ok ? "UPnP: porta fechada no roteador." : $"UPnP: não fechou ({msg}).");
            }
            var botoes = srv.Ler(x => x.BotoesRepassados);
            Dizer("fim", $"[PS2 SERVIDOR] parado: {srv.PacotesRecebidos} pacotes recebidos ({srv.BytesRecebidos} bytes), {srv.PacotesMandados} mandados em "
                         + $"{srv.DatagramasMandados} datagramas ({srv.BytesMandados} bytes); {botoes} pacotes de botões da luta repassados.");
        }
        return 0;
    }
}
