using System.Globalization;
using Ps1Engine.Core.Producao;

namespace Ps1Engine.Core.Ps2.Captura;

/// <summary>
/// (05/11/2026) As escolhas das duas webcams do PC, iguais às do app do celular: o temporizador antes de gravar
/// (3, 5, 10 ou 12 s; o padrão é 3) e a parede atrás da pessoa (nenhuma, branca ou verde), que deixa o recorte justo.
/// </summary>
public static class WebcamOpcoes
{
    public static readonly int[] Temporizadores = [3, 5, 10, 12];

    /// <summary>Os valores do --fundo (o "" é sem parede: o recorte só pelo MediaPipe).</summary>
    public static readonly string[] Fundos = ["", "branco", "verde"];

    /// <summary>Os nomes dos <see cref="Fundos"/> para a tela.</summary>
    public static readonly string[] FundosNaTela = ["Sem parede lisa", "Parede branca", "Parede verde"];

    /// <summary>(05/11/2026) O que a webcam grava para o Modelo 3D exato: o corpo inteiro (a 2,5 m) ou o rosto e busto
    /// (sentado a 70 cm numa cadeira giratória, na volta inteira ou na meia volta). Os valores do --alvo e do --volta.</summary>
    public static readonly (string Alvo, string Volta, string NaTela, int Segundos)[] Alvos =
    [
        ("corpo", "inteira", "Corpo inteiro (a 2,5 m, girando de pé)", 25),
        ("busto", "inteira", "Rosto e busto: volta inteira (cadeira giratória, a 70 cm)", 40),
        ("busto", "meia", "Rosto e busto: meia volta (de um lado ao outro pela frente)", 20),
    ];

    /// <summary>As durações do movimento pela webcam (segundos).</summary>
    public static readonly int[] DuracoesMovimento = [5, 10, 20, 30, 60];

    /// <summary>A pasta do repositório (a que tem o tools/captura_webcam), subindo de [inicio], da pasta do programa e da
    /// pasta atual.</summary>
    public static string? Repo(string? inicio = null)
    {
        foreach (string? s in new[] { inicio, AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
            for (DirectoryInfo? d = s != null ? new DirectoryInfo(s) : null; d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "tools", "captura_webcam", "webcam_bvh.py"))) return d.FullName;
        return null;
    }
}

/// <summary>
/// (05/11/2026) O movimento pela webcam do PC num .bvh (o <c>tools/captura_webcam/webcam_bvh.py</c>, o MediaPipe Pose),
/// com o mesmo que o app do celular tem: o temporizador com a contagem falada e os bipes, a prévia com os pontos do corpo
/// e a duração à escolha. O PS1 põe o .bvh no personagem de 11 peças (<c>CapturaPs1</c>) e o PS2 passa para o esqueleto
/// do personagem (<c>Retarget</c>).
/// </summary>
public sealed class WebcamMovimento
{
    private readonly string _repo;
    private readonly IIaExecutor _x;

    public WebcamMovimento(string repoRoot, IIaExecutor executor)
    {
        _repo = repoRoot;
        _x = executor;
    }

    public string Python => Path.Combine(_repo, "tools", "captura_webcam", ".venv", "Scripts", "python.exe");

    public string Script => Path.Combine(_repo, "tools", "captura_webcam", "webcam_bvh.py");

    public int Segundos { get; set; } = 10;

    /// <summary>A contagem antes de gravar (0, 3, 5, 10 ou 12 s).</summary>
    public int Temporizador { get; set; } = 3;

    public int Camera { get; set; }

    public bool Voz { get; set; } = true;

    public bool Previa { get; set; } = true;

    public List<string> Argumentos(string saida)
    {
        int t = Temporizador == 0 || WebcamOpcoes.Temporizadores.Contains(Temporizador) ? Temporizador : 3;
        var a = new List<string>
        {
            Script, "--entrada", Camera.ToString(CultureInfo.InvariantCulture), "--segundos", Math.Clamp(Segundos, 1, 600).ToString(CultureInfo.InvariantCulture),
            "--saida", saida, "--temporizador", t.ToString(CultureInfo.InvariantCulture),
        };
        if (!Voz) a.Add("--sem-voz");
        if (!Previa) a.Add("--sem-previa");
        return a;
    }

    /// <summary>Grava o .bvh em [saida]; a mensagem é o erro ou o resumo do gravador.</summary>
    public async Task<(bool Ok, string Mensagem)> GravarAsync(string saida, Action<string>? linha = null, CancellationToken ct = default)
    {
        if (!File.Exists(Python)) return (false, "Falta o Python da captura (tools/captura_webcam/.venv com o MediaPipe). Veja o docs/MANUAL_DE_USO.md.");
        TimeSpan limite = TimeSpan.FromSeconds(Math.Clamp(Segundos, 1, 600) + Temporizador + 120);
        IaExecucao r = await _x.RodarAsync(Python, Argumentos(saida), new Dictionary<string, string>(), limite, ct, linha).ConfigureAwait(false);
        if (r.Saida != 0 || !File.Exists(saida))
        {
            string fim = (r.Erros + "\n" + r.Texto).Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) ?? "não gravou.";
            return (false, fim.StartsWith("ERRO: ", StringComparison.Ordinal) ? fim[6..] : fim);
        }
        return (true, r.Texto.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("[BVH OK]", StringComparison.Ordinal)) ?? "gravado.");
    }
}
