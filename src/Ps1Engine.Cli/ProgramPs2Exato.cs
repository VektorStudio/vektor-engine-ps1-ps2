using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2.Captura;

namespace Ps1Engine.Cli;

/// <summary>
/// <c>ps1cli ps2 modelo-exato &lt;sessão&gt; [projeto] [--jogador | --ator NOME] [--ps1 PROJETO_PS1] [--sem-gerar] [--centro auto|app|malha] [--python P] [--sem-recorte] [--rosto-riscado] [--espelhar-rosto esquerdo|direito] [--webcam N | --video V] [--segundos S] [--altura M] [--temporizador 0|3|5|10|12] [--fundo branco|verde] [--abertura GRAUS] [--sem-voz] [--sem-previa] [--busto [--meia-volta] [--pupilas CM]]</c>:
/// o Modelo 3D exato (item 57) pela linha de comando. A sessão do celular passa pela fotogrametria (o COLMAP e o OpenMVS,
/// <see cref="ModeloExato.GerarAsync"/>) e a malha exata fica em <c>assets/modelo_exato/&lt;sessão&gt;</c> do projeto de PS2;
/// <c>--jogador</c> ou <c>--ator</c> põem a versão reduzida no jogo de PS2 e <c>--ps1</c> grava o personagem de peças
/// rígidas num projeto de PS1. <c>--sem-gerar</c> usa a malha exata que já está no projeto.
/// </summary>
public static partial class Program
{
    private static int ExecuteModeloExatoPs2(string[] rest, string root)
    {
        string? Opcao(string nome)
        {
            int i = Array.FindIndex(rest, a => a.Equals(nome, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < rest.Length ? rest[i + 1] : null;
        }
        bool Tem(string nome) => rest.Any(a => a.Equals(nome, StringComparison.OrdinalIgnoreCase));
        // as opções sem valor: o que vem depois delas é livre (a sessão, o projeto)
        string[] SemValor = ["--jogador", "--sem-gerar", "--sem-recorte", "--rosto-riscado", "--sem-voz", "--sem-previa", "--busto", "--meia-volta"];
        var livres = rest.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !rest[i - 1].StartsWith("--", StringComparison.Ordinal)
            || SemValor.Contains(rest[i - 1], StringComparer.OrdinalIgnoreCase))).ToList();
        if (livres.Count == 0)
        {
            Console.Error.WriteLine("Uso: ps1cli ps2 modelo-exato <sessão> [projeto] [--jogador | --ator NOME] [--ps1 PROJETO_PS1] [--sem-gerar] [--centro auto|app|malha] [--python P] [--sem-recorte] [--rosto-riscado] [--espelhar-rosto esquerdo|direito] [--webcam N | --video V] [--segundos S] [--altura M] [--temporizador 0|3|5|10|12] [--fundo branco|verde] [--abertura GRAUS] [--sem-voz] [--sem-previa] [--busto [--meia-volta] [--pupilas CM]]");
            return 2;
        }
        string sessao = Path.GetFullPath(livres[0]);
        string projeto = Path.GetFullPath(livres.Count > 1 ? livres[1] : Path.Combine(root, "projects_ps2", "MeuJogoPS2"));
        string pasta = ModeloExato.Pasta(projeto, sessao);
        try
        {
            if (!Tem("--sem-gerar"))
            {
                var m = new ModeloExato(root, new IaExecutorProcesso())
                {
                    PythonForcado = Opcao("--python"), Centro = Opcao("--centro") ?? "auto", Recorte = !Tem("--sem-recorte"),
                    RostoRiscado = Tem("--rosto-riscado"), EspelharRosto = Opcao("--espelhar-rosto"),
                };
                // (05/11/2026) a webcam (ou um vídeo) como fonte: grava a sessão na pasta dada antes da fotogrametria
                if (Tem("--webcam") || Opcao("--video") != null)
                {
                    double seg = double.TryParse(Opcao("--segundos"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double s) ? s : 25;
                    double alt = double.TryParse(Opcao("--altura"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double h) ? h : 1.75;
                    int ncam = int.TryParse(Opcao("--webcam"), out int c) ? c : 0;
                    string? video = Opcao("--video") is { } v ? Path.GetFullPath(v) : null;
                    m.WebcamTemporizador = int.TryParse(Opcao("--temporizador"), out int tp) ? tp : 3;
                    m.WebcamFundo = Opcao("--fundo") ?? "";
                    m.WebcamAbertura = double.TryParse(Opcao("--abertura"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double ab) ? ab : 60;
                    m.WebcamVoz = !Tem("--sem-voz");
                    m.WebcamPrevia = !Tem("--sem-previa");
                    // (05/11/2026) o rosto e busto: a escala pelas pupilas
                    m.WebcamAlvo = Tem("--busto") ? (Tem("--meia-volta") ? 2 : 1) : 0;
                    m.WebcamPupilasCm = double.TryParse(Opcao("--pupilas"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double pu) ? pu : 6.3;
                    if (Opcao("--segundos") == null) seg = WebcamOpcoes.Alvos[m.WebcamAlvo].Segundos;
                    var (wok, wmsg) = m.GravarWebcamAsync(sessao, seg, alt, ncam, video, Console.WriteLine).GetAwaiter().GetResult();
                    Console.WriteLine(wok ? "[PS2 WEBCAM OK] " + wmsg : "ERRO: " + wmsg);
                    if (!wok) return 1;
                }
                ExatoGerado g = m.GerarAsync(projeto, sessao, Console.WriteLine).GetAwaiter().GetResult();
                Console.WriteLine(g.Ok ? "[PS2 MODELO-EXATO OK] " + g.Mensagem : "ERRO: " + g.Mensagem);
                if (!g.Ok) return 1;
            }
            else if (!File.Exists(Path.Combine(pasta, ModeloExato.ArquivoExato)))
            {
                Console.Error.WriteLine($"ERRO: não há malha exata em {pasta} (rode sem --sem-gerar).");
                return 1;
            }
            if (Tem("--jogador")) Console.WriteLine(ModeloExato.ParaPs2(projeto, pasta, false, "jogador"));
            if (Opcao("--ator") is { } ator) Console.WriteLine(ModeloExato.ParaPs2(projeto, pasta, true, ator));
            if (Opcao("--ps1") is { } ps1) Console.WriteLine(ModeloExato.ParaPs1(Path.GetFullPath(ps1), pasta, Path.GetFileName(Path.TrimEndingDirectorySeparator(sessao))));
            return 0;
        }
        catch (Exception ex) when (ex is IaException or IOException or InvalidDataException or ArgumentException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }
}
