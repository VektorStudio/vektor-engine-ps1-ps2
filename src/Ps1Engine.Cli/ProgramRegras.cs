using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Ps2.Rede;
using Ps1Engine.Core.Sprites;

namespace Ps1Engine.Cli;

public static partial class Program
{
    private const string UsoRegras = """
        ps1cli regras <projeto> [--estrito]            confere o jogo (PS1 ou PS2) e os assets; 1 = achou erro (--estrito: ou aviso)
        ps1cli regras limites <largura> <altura>       o teto clássico de uma resolução
        ps1cli regras reduzir <img.png> [saida.png]    desfaz a ampliação de uma imagem pré-pixelada
        As regras próprias do jogo ficam no regras_classicas.json do projeto (docs/REGRAS_GRAFICOS_CLASSICOS.md).
        """;

    /// <summary>ps1cli regras: o verificador de regras para assets e jogos (<see cref="RegrasClassicas"/>).</summary>
    private static int ExecuteRegras(string[] args, bool isJson)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine(UsoRegras);
            return 2;
        }
        switch (args[0].ToLowerInvariant())
        {
            case "limites":
                return RegrasLimites(args, isJson);
            case "reduzir":
                return RegrasReduzir(args);
        }
        string projeto = Path.GetFullPath(args[0]);
        if (!Directory.Exists(projeto))
        {
            Console.Error.WriteLine($"ERRO: a pasta {projeto} não existe.");
            return 1;
        }
        RelatorioRegras r = RegrasClassicas.Verificar(projeto);
        Console.WriteLine(isJson ? r.ParaJson() : r.ParaTexto());
        return r.Erros > 0 || (r.Avisos > 0 && args.Contains("--estrito", StringComparer.OrdinalIgnoreCase)) ? 1 : 0;
    }

    private static int RegrasLimites(string[] args, bool isJson)
    {
        if (args.Length < 3 || !int.TryParse(args[1], out int w) || !int.TryParse(args[2], out int h) || w <= 0 || h <= 0)
        {
            Console.Error.WriteLine(UsoRegras);
            return 2;
        }
        LimitesClassicos l = LimitesClassicos.De(w, h);
        if (isJson)
        {
            Console.WriteLine(new JsonObject
            {
                ["largura"] = w, ["altura"] = h, ["cabe"] = l.TelaCabe, ["primitivas"] = l.Primitivas, ["vertices"] = l.Vertices,
                ["textura"] = l.TexturaLado, ["sprite"] = l.SpriteLado, ["sprites"] = l.Sprites,
            }.ToJsonString());
        }
        else
        {
            Console.WriteLine($"{w}×{h}{(l.TelaCabe ? "" : " (passa dos 307.200 pixels)")}: {l.Primitivas} primitivas e {l.Vertices} vértices por quadro; textura até {l.TexturaLado}; sprite até {l.SpriteLado}; {l.Sprites} sprites na tela.");
        }
        return 0;
    }

    private static int RegrasReduzir(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine(UsoRegras);
            return 2;
        }
        ImagemRgba im;
        try
        {
            im = ImagemRgba.Abrir(args[1]);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException)
        {
            Console.Error.WriteLine("ERRO: " + e.Message);
            return 1;
        }
        int[] argb = [.. im.Px.Select(c => (c.A << 24) | (c.R << 16) | (c.G << 8) | c.B)];
        var (gx, gy) = RegrasClassicas.FatorDePrePixel(im.Largura, im.Altura, argb, RegrasClassicas.ToleranciaPng);
        if (gx == 1 && gy == 1)
        {
            Console.WriteLine($"[REGRAS] {args[1]} não está ampliada ({im.Largura}×{im.Altura}): nada a fazer.");
            return 0;
        }
        string saida = args.Length > 2 ? args[2] : Path.ChangeExtension(args[1], null) + "_reduzida.png";
        ImagemRgba menor = RegrasClassicas.Reduzir(im, gx, gy);
        menor.GravarPng(saida);
        Console.WriteLine($"[REGRAS OK] {im.Largura}×{im.Altura} → {menor.Largura}×{menor.Altura} ({gx}×{gy}): {saida}");
        return 0;
    }

    /// <summary>
    /// ps1cli ps2 analisador [--porta 27201] [--servidor 127.0.0.1:27200] [--perfil casa|ruim|pedido52] [--perda %] [--duplicar %]
    /// [--reordenar %] [--corromper %] [--atraso ms] [--variacao ms] [--banda KB/s] [--semente n] [--segundos S] [--csv arquivo]:
    /// o analisador de rede entre o jogo e o servidor (<see cref="Ps2RedeAnalisador"/>). Ctrl+C para e mostra o relatório.
    /// </summary>
    private static int ExecuteAnalisadorPs2(string[] rest)
    {
        string? Opt(string n)
        {
            int i = Array.FindIndex(rest, a => a.Equals(n, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < rest.Length ? rest[i + 1] : null;
        }
        int Num(string n, int padrao) => int.TryParse(Opt(n), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : padrao;

        Ps2RedeCondicoes c = new();
        if (Opt("--perfil") is { } perfil)
        {
            if (Ps2RedeCondicoes.DoPerfil(perfil) is not { } p)
            {
                Console.Error.WriteLine($"ERRO: perfil '{perfil}' não existe (limpa, casa, ruim, pedido52).");
                return 2;
            }
            c = p;
        }
        c = c with
        {
            Perda = Num("--perda", c.Perda), Duplicar = Num("--duplicar", c.Duplicar), Reordenar = Num("--reordenar", c.Reordenar),
            Corromper = Num("--corromper", c.Corromper), AtrasoMs = Num("--atraso", c.AtrasoMs), VariacaoMs = Num("--variacao", c.VariacaoMs),
            BandaKBps = Num("--banda", c.BandaKBps), Semente = Num("--semente", c.Semente),
        };
        if (new[] { c.Perda, c.Duplicar, c.Reordenar, c.Corromper }.Any(v => v is < 0 or > 100) || c.AtrasoMs < 0 || c.VariacaoMs < 0 || c.BandaKBps < 0)
        {
            Console.Error.WriteLine("ERRO: as porcentagens vão de 0 a 100; o atraso, a variação e a banda não podem ser negativos.");
            return 2;
        }
        string destino = Opt("--servidor") ?? $"127.0.0.1:{Ps2RedeServidor.PortaPadrao}";
        if (!IPEndPoint.TryParse(destino, out IPEndPoint? servidor) || servidor.Port == 0)
        {
            Console.Error.WriteLine($"ERRO: o --servidor é IP:porta (veio '{destino}').");
            return 2;
        }
        Ps2RedeAnalisador a;
        try
        {
            a = new Ps2RedeAnalisador(Num("--porta", Ps2RedeAnalisador.PortaPadrao), servidor, c);
        }
        catch (System.Net.Sockets.SocketException e)
        {
            Console.Error.WriteLine($"ERRO: a porta UDP não abriu ({e.Message}). Use --porta.");
            return 1;
        }
        using (a)
        {
            var ips = Ps2RedeServidorUdp.EnderecosLocais();
            Console.WriteLine($"[PS2 ANALISADOR] escutando a porta UDP {a.Porta} e repassando a {servidor}; rede de teste: {c}.");
            Console.WriteLine($"No REDE.CFG do jogo: servidor={(ips.Count > 0 ? ips[0] : "(o IP do PC)")} e porta={a.Porta}.");
            int segundos = Num("--segundos", 0);
            using var cts = segundos > 0 ? new CancellationTokenSource(TimeSpan.FromSeconds(segundos)) : new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
            };
            a.Rodar(cts.Token);
            Console.Write(a.Relatorio());
            if (Opt("--csv") is { } csv)
            {
                File.WriteAllText(csv, a.Csv());
                Console.WriteLine($"O CSV por segundo: {csv}");
            }
        }
        return 0;
    }
}
