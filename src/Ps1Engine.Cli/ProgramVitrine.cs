using System.Globalization;
using Ps1Engine.Core.Video;
using Ps1Engine.Core.Video.Editing;

namespace Ps1Engine.Cli;

public static partial class Program
{
    private const string UsoVitrine = """
        Uso: ps1cli vitrine <comando> (item 56e, o vídeo vitrine do jogo para postar)
          gravar <saida.mp4> --janela "<título da janela do emulador>"|tela [--segundos 20]   grava a janela (só no Windows; sem o som)
          modelo <vitrine.json>                                                           escreve um roteiro de exemplo para editar
          conferir <vitrine.json>                                                         confere arquivos, cortes e transições
          montar <vitrine.json> <saida.mp4>                                               monta o MP4 (títulos, fusões, música, créditos, marca)
        """;

    /// <summary>ps1cli vitrine ...: grava o emulador e monta o vídeo vitrine (<see cref="Vitrine"/>).</summary>
    private static int ExecuteVitrine(string[] args)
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
            Console.Error.WriteLine(UsoVitrine);
            return 2;
        }
        string cmd = pos[0].ToLowerInvariant();
        try
        {
            if (cmd == "modelo")
            {
                if (File.Exists(pos[1]))
                {
                    Console.Error.WriteLine($"ERRO: {pos[1]} já existe (não sobrescrevo)");
                    return 1;
                }
                new VitrineRoteiro
                {
                    Trechos =
                    [
                        new VitrineTrecho { Arquivo = "gravacao1.mp4", Inicio = 2, Fim = 8, Titulo = "Explore a ilha" },
                        new VitrineTrecho { Arquivo = "gravacao2.mp4", Inicio = 0, Fim = 6, Titulo = "Enfrente o farol" },
                    ],
                    Musica = "musica.ogg",
                    Creditos = "Nome do Jogo\nFeito com a engine PS1/PS2\nArte e som com IA local",
                    Marca = "PS1/PS2",
                }.Gravar(pos[1]);
                Console.WriteLine($"[VITRINE OK] {pos[1]}: troque os arquivos, os cortes e os textos e rode ps1cli vitrine montar");
                return 0;
            }
            if (cmd == "conferir")
            {
                string? ff = Ffmpeg.Find(Path.GetDirectoryName(Path.GetFullPath(pos[1])));
                ff ??= Ffmpeg.Find();
                List<string> probs = Vitrine.Conferir(VitrineRoteiro.Ler(pos[1]), Path.GetDirectoryName(Path.GetFullPath(pos[1]))!, ff);
                foreach (string p in probs) Console.WriteLine("  ! " + p);
                Console.WriteLine(probs.Count == 0 ? $"[VITRINE OK] roteiro válido, {Vitrine.Duracao(VitrineRoteiro.Ler(pos[1])).ToString("0.##", CultureInfo.InvariantCulture)} s" : "[VITRINE COM PROBLEMAS]");
                return probs.Count == 0 ? 0 : 1;
            }
            string? ffmpeg = Ffmpeg.Find();
            if (ffmpeg == null)
            {
                Console.Error.WriteLine("ERRO: falta o FFmpeg (tools/ffmpeg)");
                return 1;
            }
            string? erro;
            switch (cmd)
            {
                case "gravar":
                {
                    string? janela = Opt("--janela");
                    if (janela == null)
                    {
                        Console.Error.WriteLine("ERRO: falta --janela \"<título>\" (ou --janela tela)");
                        return 2;
                    }
                    double seg = double.Parse(Opt("--segundos") ?? "20", CultureInfo.InvariantCulture);
                    erro = Vitrine.Gravar(ffmpeg, janela, seg, pos[1]);
                    if (erro == null) Console.WriteLine($"[VITRINE OK] {pos[1]} ({seg.ToString("0.##", CultureInfo.InvariantCulture)} s de {janela})");
                    break;
                }
                case "montar":
                    if (pos.Count < 3)
                    {
                        Console.Error.WriteLine(UsoVitrine);
                        return 2;
                    }
                    erro = Vitrine.Montar(ffmpeg, pos[1], pos[2], m => Console.WriteLine("  " + m));
                    if (erro == null)
                    {
                        double? d = Ffmpeg.Duration(ffmpeg, pos[2]);
                        Console.WriteLine($"[VITRINE OK] {pos[2]} ({new FileInfo(pos[2]).Length / 1024} KB{(d is double x ? ", " + x.ToString("0.##", CultureInfo.InvariantCulture) + " s lidos de volta pelo ffprobe" : "")})");
                    }
                    break;
                default:
                    Console.Error.WriteLine($"Comando desconhecido: vitrine {cmd}");
                    Console.Error.WriteLine(UsoVitrine);
                    return 2;
            }
            if (erro != null) Console.Error.WriteLine("ERRO: " + erro);
            return erro == null ? 0 : 1;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or FormatException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }
}
