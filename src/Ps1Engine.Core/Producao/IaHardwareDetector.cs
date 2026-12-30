using System.Globalization;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Ps1Engine.Core.Producao;

public sealed record IaHardwareInfo(
    int NucleosCpu,
    long RamTotalBytes,
    IReadOnlyList<string> Gpus,
    string FabricanteGpu,
    string PerfilRecomendado,
    string Resumo);

/// <summary>
/// Detecta CPU, RAM e adaptadores de vídeo do computador atual sem disparar processos externos, recomendando o melhor
/// perfil de execução (<c>cuda</c>, <c>rocm</c>, <c>vulkan</c> ou <c>cpu</c>) para notebooks de viagem ou estações locais.
/// </summary>
public static class IaHardwareDetector
{
    public static readonly IReadOnlyList<string> Perfis = ["auto", "cpu", "vulkan", "cuda", "rocm"];

    public static bool PerfilValido(string? perfil) =>
        perfil is "auto" or "cpu" or "vulkan" or "cuda" or "rocm";

    public static string RotuloPerfil(string? perfil) => perfil switch
    {
        "cpu" => "Só CPU (Notebook leve / sem GPU dedicada)",
        "vulkan" => "GPU Vulkan (AMD / NVIDIA / Intel)",
        "cuda" => "NVIDIA CUDA",
        "rocm" => "AMD ROCm",
        _ => "Automático (recomendado)",
    };

    public static IaHardwareInfo Detectar()
    {
        int nucleos = Math.Max(1, Environment.ProcessorCount);
        long ram = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        if (ram <= 0) ram = 8L * 1024 * 1024 * 1024;
        double ramGiB = ram / (1024d * 1024d * 1024d);

        List<string> gpus = OperatingSystem.IsWindows() ? LerGpusWindows() : [];
        string fabricante = ClassificarFabricante(gpus);
        string perfil = fabricante switch
        {
            "nvidia" => "cuda",
            "amd" => "rocm",
            _ => gpus.Count > 0 && ramGiB >= 7.5 ? "vulkan" : "cpu",
        };
        string gpuTexto = gpus.Count > 0 ? string.Join(" | ", gpus) : "nenhuma GPU dedicada detectada";
        string resumo = string.Create(CultureInfo.InvariantCulture,
            $"CPU: {nucleos} núcleos · RAM: {ramGiB:0.#} GiB · GPU: {gpuTexto} · recomendado: {RotuloPerfil(perfil)}");
        return new IaHardwareInfo(nucleos, ram, gpus, fabricante, perfil, resumo);
    }

    private static string ClassificarFabricante(IReadOnlyList<string> gpus)
    {
        if (gpus.Any(g => g.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)
                       || g.Contains("GEFORCE", StringComparison.OrdinalIgnoreCase)
                       || g.Contains("RTX", StringComparison.OrdinalIgnoreCase)
                       || g.Contains("GTX", StringComparison.OrdinalIgnoreCase)))
            return "nvidia";

        if (gpus.Any(g => g.Contains("RADEON", StringComparison.OrdinalIgnoreCase)
                       || g.Contains("AMD", StringComparison.OrdinalIgnoreCase)))
            return "amd";

        if (gpus.Any(g => g.Contains("INTEL", StringComparison.OrdinalIgnoreCase)
                       || g.Contains("ARC", StringComparison.OrdinalIgnoreCase)
                       || g.Contains("IRIS", StringComparison.OrdinalIgnoreCase)
                       || g.Contains("UHD", StringComparison.OrdinalIgnoreCase)))
            return "intel";

        return "desconhecido";
    }

    [SupportedOSPlatform("windows")]
    private static List<string> LerGpusWindows()
    {
        var lista = new List<string>();
        const string chave = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002b2e1000}";
        try
        {
            using RegistryKey? baseKey = Registry.LocalMachine.OpenSubKey(chave);
            if (baseKey == null) return lista;
            for (int i = 0; i < 16; i++)
            {
                string sub = i.ToString("D4", CultureInfo.InvariantCulture);
                try
                {
                    using RegistryKey? dev = baseKey.OpenSubKey(sub);
                    if (dev?.GetValue("DriverDesc") is string desc && !string.IsNullOrWhiteSpace(desc))
                    {
                        string limpo = desc.Trim();
                        if (!limpo.Contains("Basic Display", StringComparison.OrdinalIgnoreCase)
                            && !limpo.Contains("Indirect Display", StringComparison.OrdinalIgnoreCase)
                            && !lista.Contains(limpo, StringComparer.OrdinalIgnoreCase))
                        {
                            lista.Add(limpo);
                        }
                    }
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
                {
                    // subchave sem permissão: ignora com segurança
                    System.Diagnostics.Trace.TraceWarning($"[IaHardwareDetector] Leitura de registro GPU ignorada: {ex.Message}");
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            // registro indisponível: retorna vazio e recomenda CPU/auto
            System.Diagnostics.Trace.TraceWarning($"[IaHardwareDetector] Registro indisponível: {ex.Message}");
        }
        return lista;
    }
}
