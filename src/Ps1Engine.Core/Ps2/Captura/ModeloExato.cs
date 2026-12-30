using System.Globalization;
using System.Text;
using System.Text.Json;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Producao.Editor;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.Ps2.Captura;

/// <summary>O que a fotogrametria deu: a pasta da malha exata no projeto, a mensagem e o relatório.</summary>
public sealed record ExatoGerado(bool Ok, string Mensagem, string? Pasta = null, string? Relatorio = null);

/// <summary>
/// O Modelo 3D exato (item 57): a sessão do celular (o jeito 1, em volta, ou o jeito 2, o tripé) vira a malha exata da
/// pessoa pela fotogrametria do PC (<c>tools/captura_pc/fotogrametria.py</c>: o COLMAP e o OpenMVS, pela CPU). A malha
/// exata (em metros, com a textura) fica no projeto em <c>assets/modelo_exato/&lt;sessão&gt;/</c>; cada console recebe a
/// reduzida pelas ferramentas que já existem: o <see cref="IaHumano.Preparar"/> (a redução, a textura e o encaixe do
/// esqueleto da engine pelo <see cref="IaRig"/>), o editor de personagem (<see cref="PersonagemEditavel"/>, que fica
/// salvo ao lado para ajustes) e o <see cref="ConstrucaoConsole"/> (PS2: até 4.500 triângulos o jogador e 2.000 um ator,
/// até 30 ossos e 2 pesos; PS1: as peças rígidas do <see cref="CharacterBuilder"/>).
/// </summary>
public sealed class ModeloExato
{
    public const string PastaProjeto = "assets/modelo_exato";
    public const string ArquivoExato = "modelo_exato.obj";
    public const string ArquivoLeve = "modelo_leve.obj";
    public const string ArquivoRelatorio = "relatorio_exato.json";

    private readonly string _repo;
    private readonly IIaExecutor _x;

    public ModeloExato(string repoRoot, IIaExecutor executor)
    {
        _repo = repoRoot;
        _x = executor;
    }

    /// <summary>O Python que roda a fotogrametria; null = o da AMD (<c>tools/ia/rocm</c>, que tem o NumPy e o Pillow).</summary>
    public string? PythonForcado { get; set; }

    public string Python => PythonForcado ?? Path.Combine(_repo, "tools", "ia", "rocm", "Scripts", "python.exe");

    /// <summary>A fotogrametria de ~100 fotos leva uns minutos na CPU (medido: ver docs/ps2/ANALISE_PEDIDO_57_APP_MODELO_E_FILME.md).</summary>
    public TimeSpan Limite { get; set; } = TimeSpan.FromMinutes(90);

    /// <summary>Os jeitos de achar o centro da pessoa (DT-392): "auto" (o do app; se ele errar mais de 30 cm, o da
    /// malha), "app" (o que o app marcou) e "malha" (o meio do anel das câmeras e a coluna mais cheia da malha).</summary>
    public static readonly string[] Centros = ["auto", "app", "malha"];

    public string Centro { get; set; } = "auto";

    /// <summary>(05/11/2026) A máscara da pessoa em cada foto do jeito 1 e da webcam (o recorte_pessoa.py): o COLMAP não
    /// casa os pontos do fundo. Desligado = as fotos inteiras, como antes.</summary>
    public bool Recorte { get; set; } = true;

    /// <summary>(05/11/2026) O rosto riscado: os riscos de caneta do rosto ajudam a malha e saem das fotos da textura.</summary>
    public bool RostoRiscado { get; set; }

    /// <summary>(05/11/2026) O lado riscado da pessoa ("esquerdo" ou "direito"): a forma dele vai para o outro lado da
    /// cabeça (o espelho). Null = sem o espelho.</summary>
    public string? EspelharRosto { get; set; }

    /// <summary>Os lados do <see cref="EspelharRosto"/> (o lado da pessoa: o esquerdo é a esquerda dela).</summary>
    public static readonly string[] LadosRosto = ["esquerdo", "direito"];

    /// <summary>Os argumentos do <c>python -m captura_pc exato</c> com as opções escolhidas.</summary>
    public List<string> Argumentos(string pastaSessao, string saida)
    {
        var a = new List<string> { "-m", "captura_pc", "exato", pastaSessao, saida, "--centro", Centro };
        if (!Recorte) a.Add("--sem-recorte");
        if (RostoRiscado) a.Add("--rosto-riscado");
        if (EspelharRosto != null)
        {
            a.Add("--espelhar-rosto");
            a.Add(EspelharRosto);
        }
        return a;
    }

    /// <summary>(05/11/2026) A contagem antes de gravar pela webcam (0, 3, 5, 10 ou 12 s), falada e com bipes.</summary>
    public int WebcamTemporizador { get; set; } = 3;

    /// <summary>(05/11/2026) A parede atrás da pessoa na webcam ("", "branco" ou "verde"): vai para o manifesto e o
    /// recorte usa a cor dela.</summary>
    public string WebcamFundo { get; set; } = "";

    /// <summary>A abertura horizontal da webcam em graus (a focal inicial; o COLMAP refina).</summary>
    public double WebcamAbertura { get; set; } = 60;

    /// <summary>(05/11/2026) O que a webcam grava: o índice em <see cref="WebcamOpcoes.Alvos"/> (0 o corpo inteiro, 1 o
    /// rosto e busto na volta inteira, 2 na meia volta).</summary>
    public int WebcamAlvo { get; set; }

    /// <summary>(05/11/2026) A distância entre as pupilas em cm: a escala do rosto e busto (6,3 é a média dos adultos).</summary>
    public double WebcamPupilasCm { get; set; } = 6.3;

    /// <summary>A voz e a prévia da webcam ao vivo (os testes desligam).</summary>
    public bool WebcamVoz { get; set; } = true;

    public bool WebcamPrevia { get; set; } = true;

    /// <summary>O Python da webcam (o que tem o MediaPipe e o OpenCV: tools/captura_webcam/.venv).</summary>
    public string PythonWebcam => Path.Combine(_repo, "tools", "captura_webcam", ".venv", "Scripts", "python.exe");

    /// <summary>(05/11/2026) A webcam como fonte do modelo: a pessoa gira na frente da webcam e sai uma sessão do jeito 1
    /// sem o ARCore em [pastaSessao] (o tools/captura_pc/webcam_modelo.py), pronta para o <see cref="GerarAsync"/>.
    /// [video] no lugar da webcam ao vivo, se dado.</summary>
    public async Task<(bool Ok, string Mensagem)> GravarWebcamAsync(string pastaSessao, double segundos = 25, double alturaPessoa = 1.75,
        int camera = 0, string? video = null, Action<string>? linha = null, CancellationToken ct = default)
    {
        if (!File.Exists(PythonWebcam)) return (false, "Falta o Python da webcam (tools/captura_webcam/.venv).");
        var args = new List<string> { "-I", Path.Combine(_repo, "tools", "captura_pc", "webcam_modelo.py"), "--saida", pastaSessao,
            "--segundos", segundos.ToString(CultureInfo.InvariantCulture), "--altura", alturaPessoa.ToString(CultureInfo.InvariantCulture),
            "--abertura", Math.Clamp(WebcamAbertura, 30, 120).ToString(CultureInfo.InvariantCulture),
            "--temporizador", (WebcamTemporizador == 0 || WebcamOpcoes.Temporizadores.Contains(WebcamTemporizador) ? WebcamTemporizador : 3).ToString(CultureInfo.InvariantCulture) };
        if (WebcamOpcoes.Fundos.Contains(WebcamFundo) && WebcamFundo.Length > 0)
        {
            args.Add("--fundo");
            args.Add(WebcamFundo);
        }
        var alvo = WebcamOpcoes.Alvos[Math.Clamp(WebcamAlvo, 0, WebcamOpcoes.Alvos.Length - 1)];
        if (alvo.Alvo != "corpo")
        {
            args.AddRange(["--alvo", alvo.Alvo, "--volta", alvo.Volta, "--pupilas", Math.Clamp(WebcamPupilasCm, 4.5, 8.5).ToString(CultureInfo.InvariantCulture)]);
            args.AddRange(["--fotos", alvo.Volta == "meia" ? "60" : "96"]);
        }
        if (!WebcamVoz) args.Add("--sem-voz");
        if (!WebcamPrevia) args.Add("--sem-previa");
        if (video != null)
        {
            args.Add("--video");
            args.Add(video);
        }
        else
        {
            args.Add("--camera");
            args.Add(camera.ToString(CultureInfo.InvariantCulture));
        }
        IaExecucao r = await _x.RodarAsync(PythonWebcam, args, new Dictionary<string, string>(), TimeSpan.FromSeconds(segundos + WebcamTemporizador + 180), ct, linha).ConfigureAwait(false);
        if (r.Saida != 0 || !File.Exists(Path.Combine(pastaSessao, "manifesto.json")))
        {
            string fim = string.Join(" ", (r.Erros + "\n" + r.Texto).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).TakeLast(2));
            return (false, "A gravação pela webcam falhou: " + fim);
        }
        string resumo = r.Texto.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith('{')) ?? "";
        return (true, "Sessão da webcam gravada em " + pastaSessao + " " + resumo);
    }

    public List<string> Falta()
    {
        var r = new List<string>();
        if (PythonForcado == null && !File.Exists(Python)) r.Add("o Python da AMD (tools/ia/rocm: sh tools/ia_workers/instalar_amd.sh)");
        if (!File.Exists(Path.Combine(_repo, "tools", "captura_pc", "fotogrametria.py"))) r.Add("o pipeline tools/captura_pc/fotogrametria.py");
        return r;
    }

    /// <summary>A pasta da malha exata de uma sessão no projeto.</summary>
    public static string Pasta(string projectDir, string pastaSessao) =>
        Path.Combine(projectDir, PastaProjeto.Replace('/', Path.DirectorySeparatorChar), Path.GetFileName(Path.TrimEndingDirectorySeparator(pastaSessao)));

    /// <summary>Roda a fotogrametria (o COLMAP e o OpenMVS falam pelo <paramref name="linha"/>) e guarda a malha exata no projeto.</summary>
    public async Task<ExatoGerado> GerarAsync(string projectDir, string pastaSessao, Action<string>? linha = null, CancellationToken ct = default)
    {
        List<string> falta = Falta();
        if (falta.Count > 0) return new(false, "Falta: " + string.Join("; ", falta));
        if (!File.Exists(Path.Combine(pastaSessao, "manifesto.json"))) return new(false, "A pasta não é uma sessão do celular (falta o manifesto.json).");
        string saida = Pasta(projectDir, pastaSessao);
        Directory.CreateDirectory(saida);
        var amb = new Dictionary<string, string> { ["PYTHONPATH"] = Path.Combine(_repo, "tools"), ["PYTHONIOENCODING"] = "utf-8" };
        if (!Centros.Contains(Centro)) return new(false, $"O centro vai como {string.Join(", ", Centros)}.");
        if (EspelharRosto != null && !LadosRosto.Contains(EspelharRosto)) return new(false, $"O lado riscado vai como {string.Join(" ou ", LadosRosto)}.");
        IaExecucao r = await _x.RodarAsync(Python, Argumentos(pastaSessao, saida), amb, Limite, ct, linha).ConfigureAwait(false);
        if (r.Estourou) return new(false, $"A fotogrametria passou de {Limite.TotalMinutes:0} min e foi parada.");
        string rel = Path.Combine(saida, ArquivoRelatorio);
        if (r.Saida != 0 || !File.Exists(Path.Combine(saida, ArquivoExato)) || !File.Exists(rel))
        {
            string fim = string.Join(" ", (r.Erros + "\n" + r.Texto).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).TakeLast(3));
            return new(false, "A fotogrametria falhou: " + fim);
        }
        return new(true, Resumo(rel), saida, rel);
    }

    /// <summary>O resumo do relatório da fotogrametria: as fotos, a malha, as medidas, o ajuste pelo ARCore e o tempo.</summary>
    public static string Resumo(string relatorio)
    {
        using JsonDocument d = JsonDocument.Parse(File.ReadAllText(relatorio));
        JsonElement r = d.RootElement;
        JsonElement e = r.GetProperty("exato");
        var s = new StringBuilder();
        s.Append(CultureInfo.InvariantCulture, $"✔ Modelo 3D exato: {r.GetProperty("fotos_com_pose").GetInt32()} de {r.GetProperty("fotos").GetInt32()} fotos com pose; ");
        s.Append(CultureInfo.InvariantCulture, $"{e.GetProperty("triangulos").GetInt32()} triângulos, {e.GetProperty("altura_m").GetDouble():0.000} m de altura");
        if (e.TryGetProperty("arcore", out JsonElement a))
            s.Append(CultureInfo.InvariantCulture, $"; em metros pelas poses do ARCore (erro médio {a.GetProperty("erro_medio_cm").GetDouble():0.0} cm)");
        else if (e.TryGetProperty("escala_pela_altura", out _))
            s.Append("; a escala pela altura digitada no app (sem o ARCore)");
        if (e.TryGetProperty("profundidade", out JsonElement p))
            s.Append(CultureInfo.InvariantCulture, $"; a profundidade confere em {p.GetProperty("diferenca_mediana_cm").GetDouble():0.0} cm");
        s.Append(CultureInfo.InvariantCulture, $"; {r.GetProperty("tempos_s").GetProperty("total").GetDouble():0} s na CPU.");
        foreach (JsonElement av in r.GetProperty("avisos").EnumerateArray()) s.Append(" Aviso: ").Append(av.GetString()).Append('.');
        return s.ToString();
    }

    // ------------------------------------------------------------------ a malha exata para os consoles

    /// <summary>
    /// O .obj da fotogrametria (em metros, Y para cima, a frente em +Z) no JSON das IAs de modelagem que o
    /// <see cref="IaHumano.Preparar"/> lê: as posições no espaço do trabalhador (a frente em +X: x = z, y = y, z = -x, o
    /// giro que o Preparar desfaz), as faces e a UV de cada canto (o V de cima para baixo, como a TIM). Devolve o JSON, a
    /// textura (os bytes da imagem do .mtl) e a altura medida.
    /// </summary>
    public static (string Json, byte[]? Textura, float Altura) ObjParaIa(string obj)
    {
        var v = new List<float>();
        var vt = new List<float>();
        var faces = new List<int>();
        var uvs = new List<float>();
        string? tex = null;
        string dir = Path.GetDirectoryName(Path.GetFullPath(obj))!;
        float ymin = float.MaxValue, ymax = float.MinValue;
        foreach (string bruta in File.ReadLines(obj))
        {
            string l = bruta.Trim();
            string[] p = l.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length == 0) continue;
            float F(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
            switch (p[0])
            {
                case "v":
                    v.AddRange([F(3), F(2), -F(1)]);
                    ymin = MathF.Min(ymin, F(2));
                    ymax = MathF.Max(ymax, F(2));
                    break;
                case "vt":
                    vt.AddRange([F(1), 1f - F(2)]);
                    break;
                case "f" when p.Length >= 4:
                    for (int k = 1; k <= 3; k++)
                    {
                        string[] q = p[k].Split('/');
                        faces.Add(int.Parse(q[0], CultureInfo.InvariantCulture) - 1);
                        if (q.Length > 1 && q[1].Length > 0)
                        {
                            int t = int.Parse(q[1], CultureInfo.InvariantCulture) - 1;
                            uvs.Add(vt[t * 2]);
                            uvs.Add(vt[t * 2 + 1]);
                        }
                    }
                    break;
                case "mtllib":
                    string mtl = Path.Combine(dir, l[7..].Trim());
                    if (File.Exists(mtl))
                        foreach (string ml in File.ReadLines(mtl))
                            if (ml.TrimStart().StartsWith("map_Kd", StringComparison.Ordinal))
                            {
                                tex = Path.Combine(dir, ml.Trim()[6..].Trim());
                                break;
                            }
                    break;
            }
        }
        if (v.Count == 0 || faces.Count == 0) throw new InvalidDataException($"{Path.GetFileName(obj)} não tem malha");
        var j = new Dictionary<string, object> { ["positions"] = v, ["faces"] = faces, ["up"] = "y" };
        if (uvs.Count == faces.Count * 2) j["uvs"] = uvs;
        byte[]? png = tex != null && File.Exists(tex) ? File.ReadAllBytes(tex) : null;
        return (JsonSerializer.Serialize(j), png, ymax - ymin);
    }

    /// <summary>O personagem editável da malha exata (a base dos dois consoles; <paramref name="maxTriangulos"/> na redução).</summary>
    public static PersonagemEditavel Personagem(string pastaExato, string nome, int maxTriangulos)
    {
        string obj = Path.Combine(pastaExato, File.Exists(Path.Combine(pastaExato, ArquivoLeve)) ? ArquivoLeve : ArquivoExato);
        var (json, tex, altura) = ObjParaIa(obj);
        if (tex == null) throw new IaException("A malha exata veio sem a textura (o .mtl ou a imagem faltam).");
        IaHumanoBase b = IaHumano.Preparar(json, tex, "Humano", nome, altura, maxTriangulos, texturaAssada: tex);
        return PersonagemEditavel.DeIa(b);
    }

    /// <summary>
    /// O PS2: a malha exata reduzida (o jogador até <see cref="IaHumano.MaxTriangulos"/>, um ator até
    /// <see cref="IaHumano.MaxTriangulosAtor"/>), com o esqueleto da engine encaixado, vira o .glb do jogador ou de um ator.
    /// O personagem editável fica em <paramref name="pastaExato"/> (o <c>edicao.json</c>) para o editor (item 53).
    /// </summary>
    public static string ParaPs2(string projectDir, string pastaExato, bool ator, string nome)
    {
        int max = ator ? IaHumano.MaxTriangulosAtor : IaHumano.MaxTriangulos;
        PersonagemEditavel p = Personagem(pastaExato, nome, max);
        var (r, info) = ConstrucaoConsole.Ps2(p, max);
        string glb = Path.Combine(pastaExato, ator ? $"ps2_ator_{IaOrquestrador.Slug(nome)}.glb" : "ps2_jogador.glb");
        File.WriteAllBytes(glb, r.Glb);
        p.Salvar(pastaExato);
        string onde = ator ? "o ator " + IaHumano.UsarComoAtor(projectDir, glb, nome) : IaHumano.UsarComoJogador(projectDir, glb);
        return string.Create(CultureInfo.InvariantCulture, $"✔ PS2: {r.Triangulos} triângulos (de {max} no máximo), {r.Ossos} ossos, {r.Animacoes.Count} animações → {onde}.") +
            (info.Avisos.Count > 0 ? " " + string.Join(" ", info.Avisos) : "");
    }

    /// <summary>O PS1: a malha exata nas peças rígidas do personagem do PS1 (<c>characters/</c> do projeto de PS1).</summary>
    public static string ParaPs1(string ps1ProjectDir, string pastaExato, string nome)
    {
        PersonagemEditavel p = Personagem(pastaExato, nome, IaHumano.MaxTriangulos);
        string arq = ConstrucaoConsole.SalvarPs1(ps1ProjectDir, p, out ConstrucaoResultado info);
        return string.Create(CultureInfo.InvariantCulture, $"✔ PS1: {info.Triangulos} triângulos em {info.Ossos} peças rígidas → {arq}.") +
            (info.Avisos.Count > 0 ? " " + string.Join(" ", info.Avisos) : "");
    }
}
