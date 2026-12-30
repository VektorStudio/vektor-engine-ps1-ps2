using System.Globalization;
using Ps1Engine.Core.Filme3d;
using Ps1Engine.Core.Ps2.Captura;

namespace Ps1Engine.Cli;

public static partial class Program
{
    private const string UsoFilme3d = """
        Uso: ps1cli filme3d <comando> (itens 54c e 54d, o Estúdio de Filme 3D; o mesmo da aba 🎬 Filme 3D)
          exemplo <saida.psmov3d|saida.skel32> [--segundos 4] [--anda 1.0]
                                                                       grava uma tomada sintética (o .skel32: um andar; --anda: o ator
                                                                       anda essa distância, com a lente e os pontos na imagem)
          importar <projeto> <tomada.psmov3d|esqueleto.skel32> [--distancia 2.5] [--camera celular|fixa|jogo] [--x 0 --z 0 --graus 0]
                   [--personagem Otis] [--clipe "de joelhos"] [--inicio 0 --fim 0]
                                                                       copia a tomada para filme3d/tomadas e cria o filme no filme3d.json;
                                                                       com --personagem e/ou --clipe, o filme é só o clipe daquele
                                                                       personagem (PS1: troca o clipe com o mesmo nome no próximo build)
          lista <projeto>                                              os filmes, os erros e os avisos
          info <projeto> <filme>                                       o filme no personagem: os quadros, os dedos, o rosto, a câmera
          analise <projeto> <filme>                                    a análise do movimento: os ângulos do joelho, do quadril e do
                                                                       cotovelo, os pés no chão, os passos por minuto e o tremor
          exportar <projeto> <filme> --modo jogo|video|mp4 [--saida arquivo]
                                                                       jogo: a cena do console (PS2: cinematicas.json; PS1: cutscenes.json)
                                                                       video: STR no PS1 (videos.json) ou MPEG-2 no PS2; mp4: H.264 + AAC
          previa <projeto> <filme> <saida.ppm> [--quadro 0]            uma imagem do filme (o desenho do vídeo)
          flash <projeto> <filme> <segundos> [--some 0.25] [--forca 1] [--tirar]
                                                                       a pista do flash (item 57): põe (ou tira) um flash no tempo do filme
        O console é o do projeto (ps2projeto.json = PS2). A tomada vem do app de captura (o modo Filme 3D) ou do "exemplo".
        """;

    private static int ExecuteFilme3d(string[] args)
    {
        string? Opt(string nome)
        {
            int i = Array.FindIndex(args, a => a.Equals(nome, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        var pos = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith("--", StringComparison.Ordinal)) i++;
            else pos.Add(args[i]);
        }
        if (pos.Count < 2)
        {
            Console.Error.WriteLine(UsoFilme3d);
            return 2;
        }
        var ci = CultureInfo.InvariantCulture;
        float Num(string nome, float padrao) => Opt(nome) is { } s ? float.Parse(s, ci) : padrao;
        string cmd = pos[0].ToLowerInvariant();
        try
        {
            switch (cmd)
            {
                case "exemplo":
                    {
                        double seg = Num("--segundos", 4);
                        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(pos[1]))!);
                        // 31/10: o .skel32 é o andar sintético (o esqueleto do Modelo 3D / FreeMoCap, item B da captura)
                        if (pos[1].EndsWith(".skel32", StringComparison.OrdinalIgnoreCase)) Filme3dExemplo.GravarSkel32(pos[1], seg);
                        else Filme3dExemplo.Gravar(pos[1], seg, Num("--anda", 0)); // 31/10 (DT-334): --anda 1.0, o ator anda 1 m (com a lente e os pontos na imagem)
                        Psmov3d t = Psmov3d.Ler(pos[1]);
                        if (t.DoSkel32)
                        {
                            Console.WriteLine(string.Create(ci, $"[FILME3D OK] {pos[1]}: o andar sintético, {t.Quadros.Count} quadros a {t.Fps}/s, {t.Segundos:0.##} s (só o corpo)"));
                            return 0;
                        }
                        Console.WriteLine(string.Create(ci, $"[FILME3D OK] {pos[1]}: {t.Quadros.Count} quadros a {t.Fps}/s, áudio a {t.TaxaAudio} Hz, {t.Segundos:0.##} s (a distância do celular ao quadril no começo: {System.Numerics.Vector3.Distance(Filme3dExemplo.Camera(0, seg).Pos, new System.Numerics.Vector3(0, Filme3dExemplo.AlturaQuadril, 0)):0.###} m)"));
                        return 0;
                    }
                case "importar":
                    {
                        if (pos.Count < 3) break;
                        Filme3dArquivo arq = Filme3dArquivo.Ler(pos[1]);
                        Filme3dDef f = arq.Importar(pos[1], pos[2]);
                        if (Opt("--distancia") != null) f.DistanciaM = Num("--distancia", 0);
                        if (Opt("--camera") is { } c) f.Camera = c.ToLowerInvariant() switch { "fixa" => CameraFilme.Fixa, "jogo" => CameraFilme.Jogo, _ => CameraFilme.Celular };
                        f.AncoraX = Num("--x", 0);
                        f.AncoraZ = Num("--z", 0);
                        f.AncoraYaw = Num("--graus", 0);
                        if (Opt("--personagem") is { } quem) f.Personagem = quem;
                        if (Opt("--clipe") is { } clipe) f.ClipeNome = clipe;
                        if (Opt("--inicio") != null) f.Inicio = Num("--inicio", 0);
                        if (Opt("--fim") != null) f.Fim = Num("--fim", 0);
                        arq.Salvar(pos[1]);
                        var (erros, avisos) = arq.Validar(pos[1]);
                        foreach (string a in avisos) Console.WriteLine("aviso: " + a);
                        foreach (string e in erros) Console.Error.WriteLine("ERRO: " + e);
                        Console.WriteLine($"[FILME3D OK] o filme \"{f.Nome}\" ({f.Tomada}) no {Filme3dArquivo.Arquivo}");
                        return erros.Count == 0 ? 0 : 1;
                    }
                case "flash":
                    {
                        if (pos.Count < 4) break;
                        Filme3dArquivo arq = Filme3dArquivo.Ler(pos[1]);
                        Filme3dDef? f = arq.Filmes.FirstOrDefault(x => x.Nome == pos[2]);
                        if (f == null)
                        {
                            Console.Error.WriteLine($"ERRO: o filme \"{pos[2]}\" não existe no {Filme3dArquivo.Arquivo}");
                            return 1;
                        }
                        double t = double.Parse(pos[3], ci);
                        f.Flashes.RemoveAll(x => Math.Abs(x.T - t) < 1e-3);
                        if (!args.Any(a => a.Equals("--tirar", StringComparison.OrdinalIgnoreCase)))
                            f.Flashes.Add(new FlashFilme { T = t, Segundos = Num("--some", 0.25f), Forca = Num("--forca", 1) });
                        f.Flashes.Sort((a, b) => a.T.CompareTo(b.T));
                        arq.Salvar(pos[1]);
                        var (erros, _) = arq.Validar(pos[1]);
                        foreach (string e in erros) Console.Error.WriteLine("ERRO: " + e);
                        Console.WriteLine(string.Create(ci, $"[FILME3D OK] o filme \"{f.Nome}\" com {f.Flashes.Count} flash(es): {string.Join(", ", f.Flashes.Select(x => x.T.ToString("0.##", ci) + " s"))}"));
                        return erros.Count == 0 ? 0 : 1;
                    }
                case "lista":
                    {
                        Filme3dArquivo arq = Filme3dArquivo.Ler(pos[1]);
                        foreach (Filme3dDef f in arq.Filmes)
                            Console.WriteLine(string.Create(ci, $"{f.Nome}: {(f.SoClipe ? $"o clipe \"{(f.ClipeNome.Length > 0 ? f.ClipeNome : Filme3dExportar.Clipe(f))}\" de {(f.Personagem.Length > 0 ? f.Personagem : "o jogador")}, " : "")}{f.Tomada}, corte {f.Inicio:0.##}–{(f.Fim > 0 ? f.Fim.ToString("0.##", ci) : "fim")} s, câmera {f.Camera}, pistas: {(f.Corpo ? "corpo " : "")}{(f.Rosto ? "rosto " : "")}{(f.Maos ? "mãos " : "")}{(f.Audio ? "áudio" : "")}"));
                        var (erros, avisos) = arq.Validar(pos[1]);
                        foreach (string a in avisos) Console.WriteLine("aviso: " + a);
                        foreach (string e in erros) Console.Error.WriteLine("ERRO: " + e);
                        Console.WriteLine($"[FILME3D OK] {arq.Filmes.Count} filme(s), {erros.Count} erro(s)");
                        return erros.Count == 0 ? 0 : 1;
                    }
                case "analise":
                    {
                        // 31/10 (item A da captura): a análise do movimento (os ângulos, os pés no chão, a cadência)
                        if (pos.Count < 3) break;
                        Filme3dDef? f = Filme3dArquivo.Ler(pos[1]).Filmes.FirstOrDefault(x => x.Nome == pos[2]);
                        if (f == null)
                        {
                            Console.Error.WriteLine($"ERRO: o filme \"{pos[2]}\" não existe");
                            return 1;
                        }
                        var problemas = new List<string>();
                        Filme3dEstudio.Montado? m = Filme3dEstudio.Montar(pos[1], f, problemas);
                        foreach (string p in problemas) Console.WriteLine(p);
                        if (m == null) return 1;
                        var (_, resumo) = AnaliseMovimento.Analisar(m.Assado);
                        Console.WriteLine($"[FILME3D OK] análise do \"{f.Nome}\": {resumo.Texto()}");
                        return 0;
                    }
                case "info":
                case "previa":
                    {
                        if (pos.Count < 3) break;
                        Filme3dDef? f = Filme3dArquivo.Ler(pos[1]).Filmes.FirstOrDefault(x => x.Nome == pos[2]);
                        if (f == null)
                        {
                            Console.Error.WriteLine($"ERRO: o filme \"{pos[2]}\" não existe");
                            return 1;
                        }
                        var problemas = new List<string>();
                        Filme3dEstudio.Montado? m = Filme3dEstudio.Montar(pos[1], f, problemas);
                        foreach (string p in problemas) Console.WriteLine(p);
                        if (m == null) return 1;
                        if (cmd == "previa")
                        {
                            if (pos.Count < 4) break;
                            int k = (int)Num("--quadro", 0);
                            int[] px = Filme3dEstudio.Previa(m, f, k, 320, 240);
                            using var s = File.Create(pos[3]);
                            s.Write(System.Text.Encoding.ASCII.GetBytes("P6\n320 240\n255\n"));
                            foreach (int c in px) s.Write([(byte)(c >> 16), (byte)(c >> 8), (byte)c]);
                            Console.WriteLine($"[FILME3D OK] {pos[3]}: o quadro {k}");
                            return 0;
                        }
                        Filme3dAssado a = m.Assado;
                        Console.WriteLine(string.Create(ci, $"console: {Filme3dEstudio.ConsoleDo(pos[1])}; {a.Quadros.Count} quadros a {a.QuadrosPorSegundo:0.###}/s ({a.Segundos:0.###} s); {m.Malha.NOssos} ossos; alvos de morph: {(m.Morphs.Count > 0 ? string.Join(", ", m.Morphs) : "nenhum")}"));
                        Console.WriteLine(string.Create(ci, $"câmera do 1º quadro: {a.Quadros[0].CamPos} olhando {a.Quadros[0].CamAlvo}; passos: {string.Join(" ", Filme3dExportar.Passos(a).Select(x => x.ToString("0.00", ci)))}"));
                        foreach (string av in a.Avisos) Console.WriteLine("aviso: " + av);
                        Console.WriteLine("[FILME3D OK]");
                        return 0;
                    }
                case "exportar":
                    {
                        if (pos.Count < 3) break;
                        ModoExportacao modo = (Opt("--modo") ?? "").ToLowerInvariant() switch
                        {
                            "jogo" => ModoExportacao.TempoReal,
                            "video" or "vídeo" => ModoExportacao.VideoConsole,
                            "mp4" => ModoExportacao.Mp4,
                            _ => throw new ArgumentException("--modo jogo, video ou mp4"),
                        };
                        ResultadoFilme3d r = Filme3dEstudio.Exportar(pos[1], pos[2], modo, null, Opt("--saida"), Console.WriteLine);
                        foreach (string a in r.Avisos) Console.WriteLine("aviso: " + a);
                        if (!r.Ok)
                        {
                            Console.Error.WriteLine("ERRO: " + r.Mensagem);
                            return 1;
                        }
                        Console.WriteLine("[FILME3D OK] " + r.Mensagem);
                        return 0;
                    }
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or FormatException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
        Console.Error.WriteLine(UsoFilme3d);
        return 2;
    }
}
