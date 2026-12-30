using System.Globalization;
using System.Text.Json.Nodes;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Rede;

namespace Ps1Engine.Cli;

/// <summary>
/// <c>ps1cli ps2 servidor [--porta 27200] [--max-salas 25] [--paginas 10] [--tick 20] [--upnp] [--segundos S] [--json]</c>
/// (item 50b e o pedido 52): o servidor do jogo online do PS2 no PC (UDP). Mostra os endereços do PC na rede de casa (o
/// que se digita no jogo, no REDE.CFG) e o que acontece (quem entra, sai, cria sala, o líder que troca). <c>--tick</c>: as
/// trocas por segundo com cada jogador (20 = a cada 3 quadros; 15 = a cada 4); <c>--upnp</c> tenta abrir a porta no
/// roteador (e fecha no fim); <c>--json</c> escreve cada acontecimento como uma linha JSON; <c>--segundos</c> para sozinho
/// (para testes). Ctrl+C para.
/// </summary>
public static partial class Program
{
    /// <summary>
    /// <c>ps1cli ps2 falas-roda [projeto] [--voz pf_dora|pm_alex|pm_santa]</c> (DT-163): grava as 8 frases da roda da sala
    /// de espera pela voz da IA local (o Kokoro) em <c>disco/VOZ/RODA1.VAG</c> a <c>RODA8.VAG</c> do projeto; o jogo toca a
    /// fala quando a frase chega. <c>PS1_IA_DIR</c> aponta a pasta das IAs fora do repositório (num worktree).
    /// </summary>
    private static int ExecuteFalasRodaPs2(string[] rest, string? root)
    {
        int iv = Array.FindIndex(rest, a => a.Equals("--voz", StringComparison.OrdinalIgnoreCase));
        string voz = iv >= 0 && iv + 1 < rest.Length ? rest[iv + 1] : "pf_dora";
        string proj = Path.GetFullPath(rest.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (iv < 0 || i != iv + 1)).FirstOrDefault() ?? ".");
        if (!Ps2Projeto.EhPs2(proj))
        {
            Console.Error.WriteLine($"ERRO: {proj} não é um projeto de PS2 (falta o ps2projeto.json).");
            return 1;
        }
        if (root == null)
        {
            Console.Error.WriteLine("ERRO: não achei a pasta do repositório (tools/ia).");
            return 1;
        }
        IaFerramentas f = IaFerramentas.DoRepositorio(root);
        if (Environment.GetEnvironmentVariable("PS1_IA_DIR") is { Length: > 0 } fora && Directory.Exists(fora)) f = new IaFerramentas(fora, f.Workers);
        try
        {
            var gravados = Ps2RedeFalas.GerarAsync(new IaOrquestrador(proj, f, new IaExecutorProcesso()), voz).GetAwaiter().GetResult();
            foreach (string g in gravados) Console.WriteLine($"{Path.GetRelativePath(proj, g)} ({new FileInfo(g).Length} bytes)");
            Console.WriteLine($"[FALAS OK] {gravados.Count} falas da roda com a voz {voz}.");
            return 0;
        }
        catch (IaException e)
        {
            Console.Error.WriteLine("ERRO: " + e.Message);
            return 1;
        }
    }

    /// <summary>
    /// DT-161: <c>ps1cli ps2 upnp-teste [--saida arquivo]</c>, só leitura. Procura o roteador pelo SSDP, lê a descrição
    /// dele e confere o serviço que abre portas (WANIPConnection/WANPPPConnection), com o mesmo código do servidor
    /// (<see cref="Ps2RedeUpnp"/>). Não abre nem fecha porta nenhuma (nada muda no roteador). Os detalhes (o endereço da
    /// descrição, o fabricante e o modelo que o roteador diz) vão só para o arquivo local (padrão:
    /// Documentos/PS_rede_local/upnp.txt); a tela mostra só se passou.
    /// </summary>
    private static int ExecuteUpnpTestePs2(string[] rest)
    {
        int si = Array.IndexOf(rest, "--saida");
        string saida = si >= 0 && si + 1 < rest.Length ? rest[si + 1]
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PS_rede_local", "upnp.txt");
        var linhas = new List<string> { $"ps1cli ps2 upnp-teste em {DateTime.Now:yyyy-MM-dd HH:mm} (só leitura: nenhuma porta aberta)" };
        Uri? desc = Ps2RedeUpnp.Descobrir(TimeSpan.FromSeconds(4));
        bool leu = false, servico = false;
        if (desc != null)
        {
            linhas.Add("descrição: " + desc);
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                string xml = http.GetStringAsync(desc).GetAwaiter().GetResult();
                leu = true;
                var doc = System.Xml.Linq.XDocument.Parse(xml);
                string V(string n) => doc.Descendants().FirstOrDefault(e => e.Name.LocalName == n)?.Value ?? "?";
                linhas.Add($"fabricante: {V("manufacturer")}; modelo: {V("modelName")} {V("modelNumber")}");
                if (Ps2RedeUpnp.ControleDe(xml, desc) is { } c)
                {
                    servico = true;
                    linhas.Add($"serviço: {c.Servico}; controle: {c.Controle}");
                }
                else linhas.Add("o roteador não tem o serviço WANIPConnection/WANPPPConnection");
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Xml.XmlException)
            {
                linhas.Add("não leu a descrição: " + e.Message);
            }
        }
        else linhas.Add("nenhum roteador respondeu ao SSDP em 4 s (o UPnP desligado no roteador, ou a rede bloqueia o multicast)");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(saida))!);
        File.WriteAllLines(saida, linhas);
        Console.WriteLine($"[UPNP] roteador achado: {(desc != null ? "sim" : "não")}; descrição lida: {(leu ? "sim" : "não")}; serviço de abrir porta: {(servico ? "sim" : "não")}");
        Console.WriteLine("[UPNP] os detalhes ficaram só no arquivo local: " + saida);
        return desc != null && leu && servico ? 0 : 1;
    }

    private static int ExecuteServidorPs2(string[] rest)
    {
        string? Opt(string n)
        {
            int i = Array.FindIndex(rest, a => a.Equals(n, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < rest.Length ? rest[i + 1] : null;
        }
        int Num(string n, int padrao) => int.TryParse(Opt(n), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : padrao;
        int porta = Num("--porta", Ps2RedeServidor.PortaPadrao), segundos = Num("--segundos", 0);
        int maxSalas = Num("--max-salas", Ps2RedeServidor.MaxSalas), paginas = Num("--paginas", Ps2RedeServidor.MaxPaginas), tick = Num("--tick", 20);
        bool upnp = rest.Contains("--upnp", StringComparer.OrdinalIgnoreCase), json = rest.Contains("--json", StringComparer.OrdinalIgnoreCase);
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
            Dizer("inicio", $"[PS2 SERVIDOR] escutando a porta UDP {srv.Porta}; até {s} salas em até {pag} páginas; {srv.Tick} trocas por segundo com cada jogador.");
            Dizer("enderecos", ips.Count > 0
                ? $"No jogo (Rede > Servidor), digite um destes endereços do PC: {string.Join(", ", ips)} (porta {srv.Porta})."
                : "Nenhuma placa de rede ligada: o PS2 não vai achar o servidor.");
            if (!json) Console.WriteLine("Se o Firewall do Windows perguntar, permita a rede privada (a de casa).");
            if (upnp)
            {
                var (ok, msg) = Ps2RedeUpnp.AbrirAsync(srv.Porta, ips.FirstOrDefault() ?? "").GetAwaiter().GetResult();
                Dizer("upnp", ok ? $"UPnP: porta {srv.Porta} aberta no roteador ({msg})." : $"UPnP: não abriu ({msg}). O jogo segue na rede de casa.");
                upnp = ok;
            }
            using var cts = segundos > 0 ? new CancellationTokenSource(TimeSpan.FromSeconds(segundos)) : new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
            };
            srv.Rodar(cts.Token, l => Dizer("registro", json ? l : "  " + l));
            if (upnp)
            {
                var (ok, msg) = Ps2RedeUpnp.FecharAsync(srv.Porta).GetAwaiter().GetResult();
                Dizer("upnp", ok ? "UPnP: porta fechada no roteador." : $"UPnP: não fechou ({msg}).");
            }
            Dizer("fim", $"[PS2 SERVIDOR] parado: {srv.PacotesRecebidos} pacotes recebidos ({srv.BytesRecebidos} bytes), {srv.PacotesMandados} mandados em {srv.DatagramasMandados} datagramas ({srv.BytesMandados} bytes).");
        }
        return 0;
    }
}
