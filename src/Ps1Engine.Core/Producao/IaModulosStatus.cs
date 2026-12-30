using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Core.Producao;

public enum IaModuloRecurso
{
    Ideacao,
    ImagensECapa,
    VozKokoro,
    Modelagem3D,
    MusicaAceStep,
    EfeitosStableAudio,
    Codigo,
}

public sealed record IaModuloDisponibilidade(
    IaModuloRecurso Recurso,
    string Nome,
    bool Pronto,
    string Detalhe,
    IReadOnlyList<string> Faltando,
    string Hardware,
    string Licenca);

/// <summary>
/// Avalia a disponibilidade real de cada módulo de IA (runtime + ambiente Python + worker + pesos) sem exigir workspace.
/// </summary>
public static class IaModulosStatus
{
    public static IReadOnlyList<IaModuloDisponibilidade> Avaliar(IaFerramentas f)
    {
        ArgumentNullException.ThrowIfNull(f);

        static IaModuloDisponibilidade Item(IaModuloRecurso recurso, string nome, string hardware, string licenca, params (string Label, string Caminho)[] reqs)
        {
            var faltam = reqs.Where(r => !File.Exists(r.Caminho)).Select(r => r.Label).ToList();
            bool pronto = faltam.Count == 0;
            string detalhe = pronto ? "pronto" : "falta: " + string.Join(", ", faltam);
            return new IaModuloDisponibilidade(recurso, nome, pronto, detalhe, faltam, hardware, licenca);
        }

        // Ideação
        var ideacao = Item(IaModuloRecurso.Ideacao,
            f.ArquivoModeloTexto != f.Modelo(IaFerramentas.ModeloTexto)
                ? $"Ideação / Texto ({Path.GetFileNameWithoutExtension(f.ArquivoModeloTexto)})"
                : "Ideação / Texto (Qwen2.5 1.5B)",
            "CPU ou GPU Vulkan (~1,04 GiB)", "MIT + Apache-2.0",
            ("llama.cpp", f.Llama), ("Modelo texto", f.ArquivoModeloTexto));

        // Imagens e Capa (Custom, SD 1.5 leve ou FLUX)
        bool temCustomImg = f.ArquivoModeloImagemCustom != null;
        bool temLeve = !temCustomImg && f.ArquivosImagemLeve.All(File.Exists);
        IaModuloDisponibilidade imagens = temCustomImg
            ? Item(IaModuloRecurso.ImagensECapa, $"Imagens e Capa ({Path.GetFileNameWithoutExtension(f.ArquivoModeloImagemCustom!)})", "GPU Vulkan ou CPU", "Conforme modelo escolhido",
                ("stable-diffusion.cpp", f.Sd), ("Modelo imagem customizado", f.ArquivoModeloImagemCustom!))
            : temLeve
            ? Item(IaModuloRecurso.ImagensECapa, "Imagens e Capa (SD 1.5 + LCM)", "GPU Vulkan 4+ GiB (~1,90 GiB)", "MIT + OpenRAIL-M/++",
                ("stable-diffusion.cpp", f.Sd), ("SD 1.5", f.Sd15), ("LCM-LoRA", f.Modelo(Path.Combine(IaFerramentas.PastaLora, IaFerramentas.LoraLcm + ".safetensors"))))
            : Item(IaModuloRecurso.ImagensECapa, "Imagens e Capa (FLUX.1 / SD 1.5)", "GPU Vulkan 4–12 GiB", "MIT + Apache-2.0",
                ("stable-diffusion.cpp", f.Sd), ("FLUX Q4", f.Modelo(IaFerramentas.ModeloImagem)),
                ("T5 Q4", f.Modelo(IaFerramentas.ModeloT5)), ("CLIP", f.Modelo(IaFerramentas.ModeloClip)), ("VAE", f.Modelo(IaFerramentas.ModeloVae)));

        // Voz (plugável customizada ou Kokoro)
        MotorPlugavelIa? vozCustom = f.ObterMotorVozCustomAtivo();
        IaModuloDisponibilidade voz = vozCustom != null
            ? new IaModuloDisponibilidade(IaModuloRecurso.VozKokoro, $"Voz plugável ({vozCustom.Nome})", true,
                $"ativa ({vozCustom.Modo})", [], IaHardwareDetector.RotuloPerfil(vozCustom.PerfilHardware), "Motor externo registrado")
            : Item(IaModuloRecurso.VozKokoro, "Voz sintetizada (Kokoro 82M)", "CPU x64 (~0,33 GiB + Python 3.11)", "Apache-2.0 + MIT",
                ("Python 3.11 (env.python-cpu-311)", f.Python),
                ("kokoro-v1.0.onnx", f.Modelo(Path.Combine("kokoro", "kokoro-v1.0.onnx"))),
                ("voices-v1.0.bin", f.Modelo(Path.Combine("kokoro", "voices-v1.0.bin"))),
                ("worker kokoro_falas.py", Path.Combine(f.Workers, "kokoro_falas.py")));

        // Modelagem 3D (plugável customizada ou TripoSR / SF3D / Hunyuan)
        MotorPlugavelIa? motor3dCustom = f.ObterMotor3dCustomAtivo();
        string motor3d = f.MotorModelagem;
        IaModuloDisponibilidade modelagem = motor3dCustom != null
            ? new IaModuloDisponibilidade(IaModuloRecurso.Modelagem3D, $"Modelagem 3D plugável ({motor3dCustom.Nome})", true,
                $"ativa ({motor3dCustom.Modo}, eixos: {motor3dCustom.Eixos})", [], IaHardwareDetector.RotuloPerfil(motor3dCustom.PerfilHardware), "Motor externo registrado")
            : motor3d switch
        {
            "sf3d" => Item(IaModuloRecurso.Modelagem3D, "Modelagem 3D (Stable Fast 3D)", "GPU AMD ROCm / NVIDIA CUDA / CPU", "Stability AI Community License",
                ("Python acelerado (" + IaHardwareDetector.RotuloPerfil(f.PerfilHardware) + ")", f.PythonAcelerado),
                ("SF3D pesos", f.Modelo(Path.Combine("stable-fast-3d", "model.safetensors"))),
                ("SF3D config", f.Modelo(Path.Combine("stable-fast-3d", "config.yaml"))), ("SF3D código", Path.Combine(f.Root, "sf3d", "sf3d", "system.py")),
                ("worker sf3d_malha.py", Path.Combine(f.Workers, "sf3d_malha.py"))),
            "hunyuan" => Item(IaModuloRecurso.Modelagem3D, "Modelagem 3D (Hunyuan3D-2mini)", "GPU AMD ROCm / NVIDIA CUDA / CPU", "Tencent Hunyuan 3D 2.0 (fora UE/UK/KR)",
                ("Python acelerado (" + IaHardwareDetector.RotuloPerfil(f.PerfilHardware) + ")", f.PythonAcelerado),
                ("Hunyuan DiT", f.Modelo(Path.Combine("hunyuan3d-2mini", "hunyuan3d-dit-v2-mini-turbo", "model.fp16.safetensors"))),
                ("Hunyuan VAE", f.Modelo(Path.Combine("hunyuan3d-2mini", "hunyuan3d-vae-v2-mini-turbo", "model.fp16.safetensors"))),
                ("Hunyuan código", Path.Combine(f.Root, "hunyuan3d", "hy3dgen", "shapegen", "pipelines.py")),
                ("worker hunyuan_forma.py", Path.Combine(f.Workers, "hunyuan_forma.py"))),
            _ => Item(IaModuloRecurso.Modelagem3D, "Modelagem 3D (TripoSR)", "CPU x64 (~1,56 GiB + Python 3.11)", "MIT",
                ("Python 3.11 (env.python-cpu-311)", f.Python),
                ("TripoSR model.ckpt", f.Modelo(Path.Combine("triposr", "model.ckpt"))),
                ("TripoSR código", Path.Combine(f.Root, "triposr", "tsr", "system.py")),
                ("worker triposr_malha.py", Path.Combine(f.Workers, "triposr_malha.py"))),
        };

        // Música ACE-Step 1.5
        var musica = Item(IaModuloRecurso.MusicaAceStep, "Música instrumental (ACE-Step 1.5)", "CPU x64 (~9,40 GiB + env Python)", "MIT",
            ("Python ACE-Step (env.python-acestep-311)", Path.Combine(f.Root, "acestep", "py", "Scripts", "python.exe")),
            ("ACE-Step pesos", Path.Combine(f.Root, "acestep", "codigo", "checkpoints", "acestep-v15-turbo", "model.safetensors")),
            ("worker acestep_musica.py", Path.Combine(f.Workers, "acestep_musica.py")));

        // Efeitos sonoros Stable Audio Open 1.0
        var efeitos = Item(IaModuloRecurso.EfeitosStableAudio, "Efeitos sonoros (Stable Audio Open 1.0)", "GPU AMD ROCm / NVIDIA CUDA / CPU (~9,50 GiB)", "Stability AI Community License",
            ("Python acelerado (" + IaHardwareDetector.RotuloPerfil(f.PerfilHardware) + ")", f.PythonAcelerado),
            ("Stable Audio pesos", Path.Combine(f.Modelo(IaEfeitos.PastaPesos), "model_index.json")),
            ("worker stableaudio_efeitos.py", Path.Combine(f.Workers, IaEfeitos.Worker)));

        // Código (Custom, Qwen3-Coder-30B, Qwen2.5-Coder-14B ou Qwen2.5-Coder-3B)
        string arqCod;
        string nomeCod;
        if (f.ArquivoModeloCodigoCustom is { } customCod)
        {
            arqCod = customCod;
            nomeCod = Path.GetFileNameWithoutExtension(customCod);
        }
        else if (File.Exists(f.Modelo(Ps2ScriptIa.Modelo30)))
        {
            arqCod = f.Modelo(Ps2ScriptIa.Modelo30);
            nomeCod = "Qwen3-Coder 30B";
        }
        else if (File.Exists(f.Modelo(Ps2ScriptIa.Modelo)))
        {
            arqCod = f.Modelo(Ps2ScriptIa.Modelo);
            nomeCod = "Qwen2.5-Coder 14B";
        }
        else if (File.Exists(f.Modelo(Ps2ScriptIa.ModeloLeve3B)))
        {
            arqCod = f.Modelo(Ps2ScriptIa.ModeloLeve3B);
            nomeCod = "Qwen2.5-Coder 3B";
        }
        else
        {
            arqCod = f.Modelo(Ps2ScriptIa.Modelo);
            nomeCod = "Qwen2.5-Coder 14B (ou 3B leve)";
        }
        var codigo = Item(IaModuloRecurso.Codigo, "Geração de código (" + nomeCod + ")", "CPU ou GPU Vulkan (1,9–18,6 GiB)", "MIT + Apache-2.0",
            ("llama.cpp", f.Llama),
            (nomeCod, arqCod));

        return [ideacao, imagens, voz, modelagem, musica, efeitos, codigo];
    }

    public static IaModuloDisponibilidade Obter(IaFerramentas f, IaModuloRecurso recurso) =>
        Avaliar(f).First(x => x.Recurso == recurso);
}
