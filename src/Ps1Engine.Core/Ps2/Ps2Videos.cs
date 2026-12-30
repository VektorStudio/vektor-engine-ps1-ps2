namespace Ps1Engine.Core.Ps2;

/// <summary>
/// Os vídeos que o script toca no meio do jogo (<c>ps2.video("NOME")</c> e o gatilho "video" da 🏠 Cena). Cada arquivo de
/// <c>assets/videos/</c> do projeto passa pela mesma conversão da intro (<see cref="Ps2Projeto.ConverterVideo"/>): o
/// formato do projeto (MPEG-2 até 640x448 no IPU, ou Theora no EE), 30 quadros por segundo, o som em Vorbis. No disco
/// eles ficam em <c>VIDEO/&lt;NOME&gt;.M2V</c> (com o som em <c>VIDEO/&lt;NOME&gt;.OGG</c>) ou <c>VIDEO/&lt;NOME&gt;.OGV</c>,
/// como a intro. Só vão no disco: o ELF não leva nenhum deles (o jogo lê do disco na hora de tocar).
/// </summary>
public static class Ps2Videos
{
    /// <summary>A pasta do disco onde ficam os vídeos (a mesma da intro).</summary>
    public const string PastaNoDisco = "VIDEO";

    /// <summary>O maior nome no disco: 8 caracteres (ISO9660 nível 1).</summary>
    public const int NomeMax = 8;

    /// <summary>O nome que a intro usa no disco: um vídeo com esse nome passaria por cima dela.</summary>
    public const string NomeReservado = "INTRO";

    /// <summary>Um vídeo pronto para o disco: o nome (sem extensão), o arquivo de origem e a conversão.</summary>
    public sealed record VideoNoDisco(string Nome, string Fonte, Ps2Projeto.Ps2Intro Video);

    /// <summary>A pasta dos vídeos do projeto: <c>assets/videos/</c>.</summary>
    public static string Pasta(string projectDir) => Path.Combine(projectDir, "assets", "videos");

    /// <summary>
    /// O nome do vídeo no disco a partir do nome do arquivo (com ou sem pasta e extensão): em maiúsculas, de 1 a 8
    /// caracteres, só A-Z, 0-9 e _ (os mesmos que o gravador da ISO aceita). Nulo se o nome não serve.
    /// </summary>
    public static string? NomeNoDisco(string arquivo)
    {
        string nome = Path.GetFileNameWithoutExtension(arquivo.Trim()).ToUpperInvariant();
        if (nome.Length is 0 or > NomeMax) return null;
        foreach (char c in nome)
        {
            if (c is not (>= 'A' and <= 'Z' or >= '0' and <= '9' or '_')) return null;
        }
        return nome;
    }

    /// <summary>Os arquivos de vídeo de <c>assets/videos/</c> (as extensões que a intro aceita), em ordem de nome.</summary>
    public static List<string> Listar(string projectDir)
    {
        string pasta = Pasta(projectDir);
        if (!Directory.Exists(pasta)) return [];
        return [.. Directory.EnumerateFiles(pasta)
            .Where(f => Ps2Projeto.ExtensoesVideo.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Converte todos os vídeos do projeto. Um nome que não serve, dois arquivos com o mesmo nome ou uma conversão que
    /// falhou vão para <paramref name="problemas"/> e aquele vídeo fica de fora; os outros seguem.
    /// </summary>
    public static List<VideoNoDisco> Converter(string projectDir, List<string> problemas)
    {
        var prontos = new List<VideoNoDisco>();
        var usados = new Dictionary<string, string>(StringComparer.Ordinal);
        Ps2Projeto.Ps2FormatoVideo formato = Ps2Projeto.FormatoVideo(projectDir);
        foreach (string fonte in Listar(projectDir))
        {
            string arquivo = Path.GetFileName(fonte);
            string? nome = NomeNoDisco(arquivo);
            if (nome == null)
            {
                problemas.Add($"assets/videos/{arquivo}: o nome tem de ter de 1 a {NomeMax} letras sem acento, números ou _ (o nome no disco); o vídeo ficou de fora.");
                continue;
            }
            if (nome == NomeReservado)
            {
                problemas.Add($"assets/videos/{arquivo}: o nome \"{NomeReservado}\" é o da intro no disco (a intro fica em assets/video/intro.*); troque o nome.");
                continue;
            }
            if (usados.TryGetValue(nome, out string? outro))
            {
                problemas.Add($"assets/videos/{arquivo}: tem o mesmo nome no disco ({nome}) que {outro}; só o {outro} entrou.");
                continue;
            }
            usados[nome] = arquivo;
            var problemasDele = new List<string>();
            Ps2Projeto.Ps2Intro? video = Ps2Projeto.ConverterVideo(projectDir, fonte, formato, problemasDele, "ps2_video_", "o vídeo");
            problemas.AddRange(problemasDele);
            if (video != null) prontos.Add(new VideoNoDisco(nome, fonte, video));
        }
        return prontos;
    }

    /// <summary>A extensão no disco de um vídeo convertido: M2V (MPEG-2) ou OGV (Theora).</summary>
    public static string Extensao(Ps2Projeto.Ps2FormatoVideo formato) => formato == Ps2Projeto.Ps2FormatoVideo.Mpeg ? "M2V" : "OGV";

    /// <summary>
    /// Os arquivos dos vídeos com o caminho do disco: <c>VIDEO/NOME.M2V</c> mais o som em <c>VIDEO/NOME.OGG</c>, ou
    /// <c>VIDEO/NOME.OGV</c> (o Theora leva o som dentro). Os problemas vão para <paramref name="problemas"/>.
    /// </summary>
    public static Dictionary<string, byte[]> ParaODisco(string projectDir, List<string> problemas)
    {
        var arquivos = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (VideoNoDisco v in Converter(projectDir, problemas))
        {
            arquivos[$"{PastaNoDisco}/{v.Nome}.{Extensao(v.Video.Formato)}"] = v.Video.Dados;
            if (v.Video.Som != null) arquivos[$"{PastaNoDisco}/{v.Nome}.OGG"] = v.Video.Som;
        }
        return arquivos;
    }
}
