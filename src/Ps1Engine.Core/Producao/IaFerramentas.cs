using System.Diagnostics;
using System.Text;

namespace Ps1Engine.Core.Producao;

/// <summary>Uma etapa da esteira da Produção IA.</summary>
public enum IaEtapa
{
    Ideacao,
    Imagens,
    Modelagem,
    Audio,
}

/// <summary>Se a etapa pode rodar neste computador e, se não, o que falta.</summary>
public sealed record IaEtapaStatus(IaEtapa Etapa, bool Pronta, string Detalhe);

/// <summary>
/// Onde estão as IAs da Produção IA. Ficam em <c>tools/ia/</c> (fora do git: programas e modelos baixados pelo
/// usuário com <c>tools/ia_workers/instalar.sh</c>); os "trabalhadores" Python, que são nossos, em
/// <c>tools/ia_workers/</c>. Cada IA é um processo à parte (o Studio não carrega nenhuma delas).
/// <list type="bullet">
/// <item>Ideação: llama.cpp (<c>llamacpp/llama-completion.exe</c>, MIT) + Qwen2.5-1.5B-Instruct (Apache-2.0);</item>
/// <item>Imagens: stable-diffusion.cpp (<c>sdcpp/sd-cli.exe</c>, MIT, Vulkan) + FLUX.1-schnell Q4 (Apache-2.0); ou o leve,
/// abaixo de 4 GB: o SD 1.5 em Q8_0 (CreativeML OpenRAIL-M) com o LCM-LoRA (openrail++), em 4 passos;</item>
/// <item>Modelagem: TripoSR (MIT) no Python 3.11 de <c>py/</c>; ou o Stable Fast 3D (Stability AI Community License) no
/// PyTorch da AMD de <c>rocm/</c>, com o UV e a textura assada;</item>
/// <item>Áudio: Kokoro-82M (Apache-2.0) pelo kokoro-onnx (MIT), no mesmo Python.</item>
/// </list>
/// </summary>
public sealed class IaFerramentas
{
    public string Root { get; }
    public string Workers { get; }

    public IaFerramentas(string root, string workers)
    {
        Root = root;
        Workers = workers;
    }

    /// <summary>As ferramentas do repositório (<c>tools/ia</c> e <c>tools/ia_workers</c>).</summary>
    public static IaFerramentas DoRepositorio(string repoRoot) =>
        new(Path.Combine(repoRoot, "tools", "ia"), Path.Combine(repoRoot, "tools", "ia_workers"));

    /// <summary>
    /// Resolve os caminhos das ferramentas de IA respeitando <c>VEKTOR_IA_DIR</c> e
    /// <c>VEKTOR_IA_WORKERS_DIR</c>; fora de um workspace usa <c>AppContext.BaseDirectory/tools/ia_workers</c>
    /// e <c>%LOCALAPPDATA%/VektorEngineLite/tools/ia</c>.
    /// </summary>
    public static IaFerramentas DoAmbienteOuRepositorio(string? repoRoot)
    {
        string? pastaIa = Environment.GetEnvironmentVariable("VEKTOR_IA_DIR");
        string? pastaWorkers = Environment.GetEnvironmentVariable("VEKTOR_IA_WORKERS_DIR");
        string workers = !string.IsNullOrWhiteSpace(pastaWorkers)
            ? Path.GetFullPath(pastaWorkers)
            : !string.IsNullOrWhiteSpace(repoRoot) && Directory.Exists(Path.Combine(repoRoot, "tools", "ia_workers"))
                ? Path.Combine(repoRoot, "tools", "ia_workers")
                : Path.Combine(AppContext.BaseDirectory, "tools", "ia_workers");
        string root = !string.IsNullOrWhiteSpace(pastaIa)
            ? Path.GetFullPath(pastaIa)
            : !string.IsNullOrWhiteSpace(repoRoot) && Directory.Exists(Path.Combine(repoRoot, "tools", "ia"))
                ? Path.Combine(repoRoot, "tools", "ia")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VektorEngineLite", "tools", "ia");
        return new(root, workers);
    }

    public string Llama => Path.Combine(Root, "llamacpp", "llama-completion.exe");
    public string Sd => Path.Combine(Root, "sdcpp", "sd-cli.exe");
    public string Python => Path.Combine(Root, "py", "Scripts", "python.exe");
    public string Modelo(string nome) => Path.Combine(Root, "modelos", nome.Replace('/', Path.DirectorySeparatorChar));

    public const string ModeloTexto = "qwen2.5-1.5b-instruct-q4_k_m.gguf";
    public const string ModeloImagem = "flux1-schnell-Q4_K_S.gguf";
    public const string ModeloT5 = "t5-v1_1-xxl-encoder-Q4_K_M.gguf";
    public const string ModeloClip = "clip_l.safetensors";
    public const string ModeloVae = "ae.safetensors";
    /// <summary>O motor leve de imagem (menos de 4 GB: ~1,9 GB com a LoRA), o padrão quando os dois arquivos estão lá.</summary>
    public const string ModeloImagemLeve = "sd15-q8_0.gguf";
    /// <summary>O SD 1.5 oficial (o arquivo inteiro, 4,27 GB, do stable-diffusion-v1-5): o mesmo caminho, se o Q8_0 não está.</summary>
    public const string ModeloImagemOficial = "v1-5-pruned-emaonly.safetensors";

    /// <summary>O SD 1.5 ou modelo de imagem customizado escolhido pelo usuário.</summary>
    public string Sd15 => ArquivoModeloImagemCustom ?? (File.Exists(Modelo(ModeloImagemLeve)) ? Modelo(ModeloImagemLeve) : Modelo(ModeloImagemOficial));
    public const string PastaLora = "lora";
    public const string LoraLcm = "lcm-lora-sdv1-5";

    /// <summary>Os arquivos do motor leve (o modelo customizado, ou o SD 1.5 e o LCM-LoRA).</summary>
    public string[] ArquivosImagemLeve => ArquivoModeloImagemCustom is { } custom
        ? [custom]
        : [Sd15, Modelo(Path.Combine(PastaLora, LoraLcm + ".safetensors"))];

    /// <summary>O motor escolhido à mão ("leve" ou "flux"; null = o automático).</summary>
    public string? MotorForcado { get; set; }

    /// <summary>"leve" (o modelo customizado ou SD 1.5 + LCM, quando os arquivos estão lá) ou "flux"; o forçado vale mais.</summary>
    public string MotorImagem => MotorForcado is "leve" or "flux"
        ? MotorForcado
        : (ArquivoModeloImagemCustom != null || ArquivosImagemLeve.All(File.Exists)) ? "leve" : "flux";

    /// <summary>Perfil de hardware para ambientes Python ("auto", "cpu", "vulkan", "cuda" ou "rocm").</summary>
    public string PerfilHardware { get; set; } = "auto";

    /// <summary>Caminhos relativos em <c>modelos/</c> para modelos escolhidos manualmente pelo usuário (null/vazio = padrão).</summary>
    public string? ModeloTextoForcado { get; set; }
    public string? ModeloCodigoForcado { get; set; }
    public string? ModeloImagemForcado { get; set; }

    /// <summary>IDs de motores plugáveis ativos em <c>ia-motores-3d.json</c> (null/vazio = motores integrados padrão).</summary>
    public string? Motor3dCustomId { get; set; }
    public string? MotorVozCustomId { get; set; }
    public string? MotorAudioCustomId { get; set; }

    public MotorPlugavelIa? ObterMotor3dCustomAtivo() =>
        !string.IsNullOrWhiteSpace(Motor3dCustomId) ? new IaMotoresPlugaveis(Root).Obter(Motor3dCustomId) : null;

    public MotorPlugavelIa? ObterMotorVozCustomAtivo() =>
        !string.IsNullOrWhiteSpace(MotorVozCustomId) ? new IaMotoresPlugaveis(Root).Obter(MotorVozCustomId) : null;

    public MotorPlugavelIa? ObterMotorAudioCustomAtivo() =>
        !string.IsNullOrWhiteSpace(MotorAudioCustomId) ? new IaMotoresPlugaveis(Root).Obter(MotorAudioCustomId) : null;

    /// <summary>O Python do PyTorch da AMD (ROCm 7.2.1, Python 3.12, na placa de vídeo): o Stable Fast 3D e o Stable Audio Open.</summary>
    public string PythonRocm => Path.Combine(Root, "rocm", "Scripts", "python.exe");

    /// <summary>O Python do PyTorch NVIDIA CUDA 12.4 (Python 3.12).</summary>
    public string PythonCuda => Path.Combine(Root, "cuda", "Scripts", "python.exe");

    /// <summary>O Python do PyTorch Universal só CPU (Python 3.12, para notebooks sem GPU dedicada).</summary>
    public string PythonAudio3dCpu => Path.Combine(Root, "gpu_cpu", "Scripts", "python.exe");

    /// <summary>
    /// Resolve o ambiente Python de aceleração segundo <see cref="PerfilHardware"/> (e fallback entre ambientes
    /// instalados caso o perfil configurado seja "auto").
    /// </summary>
    public string PythonAcelerado
    {
        get
        {
            static string? PrimeiroExistente(params string[] caminhos) => caminhos.FirstOrDefault(File.Exists);
            return PerfilHardware switch
            {
                "cuda" => PrimeiroExistente(PythonCuda, PythonRocm, PythonAudio3dCpu) ?? PythonCuda,
                "rocm" => PrimeiroExistente(PythonRocm, PythonCuda, PythonAudio3dCpu) ?? PythonRocm,
                "cpu" or "vulkan" => PrimeiroExistente(PythonAudio3dCpu, PythonCuda, PythonRocm) ?? PythonAudio3dCpu,
                _ => PrimeiroExistente(PythonRocm, PythonCuda, PythonAudio3dCpu)
                     ?? (IaHardwareDetector.Detectar().PerfilRecomendado switch
                     {
                         "cuda" => PythonCuda,
                         "rocm" => PythonRocm,
                         _ => PythonAudio3dCpu,
                     }),
            };
        }
    }

    public string ArquivoModeloTexto =>
        !string.IsNullOrWhiteSpace(ModeloTextoForcado) && File.Exists(Modelo(ModeloTextoForcado!))
            ? Modelo(ModeloTextoForcado!)
            : Modelo(ModeloTexto);

    public string? ArquivoModeloCodigoCustom =>
        !string.IsNullOrWhiteSpace(ModeloCodigoForcado) && File.Exists(Modelo(ModeloCodigoForcado!))
            ? Modelo(ModeloCodigoForcado!)
            : null;

    public string? ArquivoModeloImagemCustom =>
        !string.IsNullOrWhiteSpace(ModeloImagemForcado) && File.Exists(Modelo(ModeloImagemForcado!))
            ? Modelo(ModeloImagemForcado!)
            : null;

    /// <summary>
    /// Os arquivos do 2º motor de modelagem, o Stable Fast 3D (Stability AI Community License): a malha já com o UV
    /// desdobrado e a textura assada nele, em vez das cores por vértice do TripoSR.
    /// </summary>
    public string[] ArquivosSf3d =>
    [
        PythonAcelerado, Modelo(Path.Combine("stable-fast-3d", "model.safetensors")), Modelo(Path.Combine("stable-fast-3d", "config.yaml")),
        Path.Combine(Root, "sf3d", "sf3d", "system.py"), Path.Combine(Workers, "sf3d_malha.py"),
    ];

    /// <summary>
    /// Os arquivos do 3º motor de modelagem, o Hunyuan3D-2mini (Tencent Hunyuan 3D 2.0 Community License: fora da União
    /// Europeia, do Reino Unido e da Coreia do Sul; comercial abaixo de 1 milhão de usuários ativos por mês; quem
    /// distribuir leva o NOTICE). Só a forma (a textura dele pede CUDA): a cor sai da imagem pelo caminho do Studio
    /// (<see cref="IaHumano.CoresPelaVista"/>), e a redução também. Instalado por <c>tools/ia_workers/instalar_hunyuan.sh</c>.
    /// </summary>
    public string[] ArquivosHunyuan =>
    [
        PythonAcelerado, Modelo(Path.Combine("hunyuan3d-2mini", "hunyuan3d-dit-v2-mini-turbo", "model.fp16.safetensors")),
        Modelo(Path.Combine("hunyuan3d-2mini", "hunyuan3d-vae-v2-mini-turbo", "model.fp16.safetensors")),
        Path.Combine(Root, "hunyuan3d", "hy3dgen", "shapegen", "pipelines.py"), Path.Combine(Workers, "hunyuan_forma.py"),
    ];

    /// <summary>Os motores de modelagem que dá para escolher à mão.</summary>
    public static bool MotorModelagemValido(string? motor) => motor is "triposr" or "sf3d" or "hunyuan";

    /// <summary>O motor de modelagem escolhido à mão ("triposr", "sf3d" ou "hunyuan"; null = o automático).</summary>
    public string? MotorModelagemForcado { get; set; }

    /// <summary>
    /// "sf3d" quando os arquivos dele estão lá (a textura encaixada no UV); senão "triposr"; o forçado vale mais. O
    /// Hunyuan3D-2mini só entra escolhido à mão (a licença tem território e ele é o mais lento: DT-140).
    /// </summary>
    public string MotorModelagem => MotorModelagemValido(MotorModelagemForcado) ? MotorModelagemForcado! : ArquivosSf3d.All(File.Exists) ? "sf3d" : "triposr";

    /// <summary>O que falta para cada etapa (programa, modelo, trabalhador).</summary>
    public List<IaEtapaStatus> Status()
    {
        IaEtapaStatus S(IaEtapa e, params string[] files)
        {
            string[] missing = [.. files.Where(f => !File.Exists(f)).Select(f => Path.GetRelativePath(Path.GetDirectoryName(Root)!, f))];
            return new IaEtapaStatus(e, missing.Length == 0, missing.Length == 0 ? "pronta" : "falta: " + string.Join(", ", missing));
        }
        return
        [
            S(IaEtapa.Ideacao, Llama, ArquivoModeloTexto),
            MotorImagem == "leve" ? S(IaEtapa.Imagens, [Sd, .. ArquivosImagemLeve])
                                  : S(IaEtapa.Imagens, Sd, Modelo(ModeloImagem), Modelo(ModeloT5), Modelo(ModeloClip), Modelo(ModeloVae)),
            ObterMotor3dCustomAtivo() is { } m3d
                ? new IaEtapaStatus(IaEtapa.Modelagem, true, $"plugável ativo: {m3d.Nome} ({m3d.Modo})")
                : MotorModelagem == "sf3d" ? S(IaEtapa.Modelagem, ArquivosSf3d)
                : MotorModelagem == "hunyuan" ? S(IaEtapa.Modelagem, ArquivosHunyuan)
                : S(IaEtapa.Modelagem, Python, Modelo(Path.Combine("triposr", "model.ckpt")), Path.Combine(Root, "triposr", "tsr", "system.py"), Path.Combine(Workers, "triposr_malha.py")),
            ObterMotorVozCustomAtivo() is { } mv
                ? new IaEtapaStatus(IaEtapa.Audio, true, $"plugável ativo: {mv.Nome} ({mv.Modo})")
                : S(IaEtapa.Audio, Python, Modelo(Path.Combine("kokoro", "kokoro-v1.0.onnx")), Modelo(Path.Combine("kokoro", "voices-v1.0.bin")), Path.Combine(Workers, "kokoro_falas.py")),
        ];
    }
}

/// <summary>O que um processo devolveu.</summary>
public sealed record IaExecucao(int Saida, string Texto, string Erros, bool Estourou);

/// <summary>Roda um programa (a IA de uma etapa). Os testes trocam por um falso que escreve os arquivos esperados.</summary>
public interface IIaExecutor
{
    /// <summary>Roda o programa; <paramref name="linha"/> recebe cada linha que ele escreve, na hora (o progresso).</summary>
    Task<IaExecucao> RodarAsync(string programa, IReadOnlyList<string> argumentos, IReadOnlyDictionary<string, string>? ambiente,
        TimeSpan limite, CancellationToken cancelar, Action<string>? linha = null);
}

/// <summary>
/// Executor de verdade: processo sem janela, com limite de tempo e cancelamento (mata a árvore do processo). A saída é
/// lida aos pedaços e cortada em "\r" e "\n" (a barra de progresso do stable-diffusion.cpp se reescreve com "\r").
/// </summary>
public sealed class IaExecutorProcesso : IIaExecutor
{
    private static async Task<string> Ler(StreamReader r, Action<string>? linha, CancellationToken ct)
    {
        var all = new StringBuilder();
        var cur = new StringBuilder();
        var buf = new char[4096];
        int n;
        while ((n = await r.ReadAsync(buf.AsMemory(), ct).ConfigureAwait(false)) > 0)
        {
            all.Append(buf, 0, n);
            for (int i = 0; i < n; i++)
            {
                if (buf[i] is '\r' or '\n')
                {
                    if (cur.Length > 0) linha?.Invoke(cur.ToString());
                    cur.Clear();
                }
                else
                {
                    cur.Append(buf[i]);
                }
            }
        }
        if (cur.Length > 0) linha?.Invoke(cur.ToString());
        return all.ToString();
    }

    public async Task<IaExecucao> RodarAsync(string programa, IReadOnlyList<string> argumentos, IReadOnlyDictionary<string, string>? ambiente,
        TimeSpan limite, CancellationToken cancelar, Action<string>? linha = null)
    {
        var psi = new ProcessStartInfo(programa)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string a in argumentos) psi.ArgumentList.Add(a);
        if (ambiente != null)
        {
            foreach (var (k, v) in ambiente) psi.Environment[k] = v;
        }
        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"Não deu para abrir {Path.GetFileName(programa)}.");
        Task<string> o = Ler(p.StandardOutput, linha, cancelar), e = Ler(p.StandardError, linha, cancelar);
        using var tempo = CancellationTokenSource.CreateLinkedTokenSource(cancelar);
        tempo.CancelAfter(limite);
        bool estourou = false;
        try
        {
            await p.WaitForExitAsync(tempo.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            estourou = !cancelar.IsCancellationRequested;
            try
            {
                p.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // já tinha terminado
            }
            if (!estourou) throw;
        }
        string texto = await o.ConfigureAwait(false), erros = await e.ConfigureAwait(false);
        return new IaExecucao(estourou ? -1 : p.ExitCode, texto, erros, estourou);
    }
}
