using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ps1Engine.Core.Common;

/// <summary>
/// Cache e persistência das configurações locais da engine (DuckStation, BIOS, Toolchain, preferências de boot).
/// Salva de forma persistente em config.ini e config.json.
/// </summary>
public sealed class EngineConfig
{
    public const string DefaultDuckStationPath = "";
    public const string DefaultBiosPath = @"bios/SCPH1001.BIN";
    public const string DefaultToolchainPath = @"tools/toolchain";

    [JsonPropertyName("duckstation_path")]
    public string DuckStationPath { get; set; } = ObterDuckStationPadrao();

    [JsonPropertyName("bios_path")]
    public string BiosPath { get; set; } = DefaultBiosPath;

    [JsonPropertyName("toolchain_path")]
    public string ToolchainPath { get; set; } = DefaultToolchainPath;

    [JsonPropertyName("fast_boot")]
    public bool FastBoot { get; set; } = true;

    [JsonPropertyName("launch_args")]
    public string LaunchArgs { get; set; } = "-batch \"%s\"";

    [JsonPropertyName("default_project_path")]
    public string DefaultProjectPath { get; set; } = "projects/MeuJogoPS1";

    [JsonPropertyName("last_project_path")]
    public string LastProjectPath { get; set; } = "projects/MeuJogoPS1";

    /// <summary>O último projeto de PS2 aberto no Studio (a tela inicial oferece continuar).</summary>
    [JsonPropertyName("last_ps2_project_path")]
    public string LastPs2ProjectPath { get; set; } = string.Empty;

    /// <summary>A plataforma do último projeto aberto: "PS1" ou "PS2" (qual o "Continuar" da tela inicial abre).</summary>
    [JsonPropertyName("last_platform")]
    public string LastPlatform { get; set; } = "PS1";

    [JsonPropertyName("last_cue_path")]
    public string LastCuePath { get; set; } = "output/game.cue";

    [JsonPropertyName("auto_run_after_build")]
    public bool AutoRunAfterBuild { get; set; } = true;

    /// <summary>Pasta da biblioteca de sons local (vazio = procurar em DocumentaçãoExterna/sounds).</summary>
    [JsonPropertyName("sound_library_path")]
    public string SoundLibraryPath { get; set; } = string.Empty;

    /// <summary>O motor de modelagem da Produção IA: "triposr", "sf3d" ou vazio = o automático (DT-121).</summary>
    [JsonPropertyName("ia_motor_modelagem")]
    public string IaMotorModelagem { get; set; } = string.Empty;

    /// <summary>Perfil de aceleração para módulos Python/IA: "auto", "cpu", "vulkan", "cuda" ou "rocm".</summary>
    [JsonPropertyName("ia_perfil_hardware")]
    public string IaPerfilHardware { get; set; } = "auto";

    /// <summary>Caminho relativo em <c>modelos/</c> do modelo de texto/ideação ativo (vazio = padrão).</summary>
    [JsonPropertyName("ia_modelo_texto")]
    public string IaModeloTexto { get; set; } = string.Empty;

    /// <summary>Caminho relativo em <c>modelos/</c> do modelo de código ativo (vazio = padrão).</summary>
    [JsonPropertyName("ia_modelo_codigo")]
    public string IaModeloCodigo { get; set; } = string.Empty;

    /// <summary>Caminho relativo em <c>modelos/</c> do modelo de imagem ativo (vazio = padrão).</summary>
    [JsonPropertyName("ia_modelo_imagem")]
    public string IaModeloImagem { get; set; } = string.Empty;

    /// <summary>ID de um motor 3D plugável em <c>ia-motores-3d.json</c> (vazio = TripoSR/SF3D/Hunyuan).</summary>
    [JsonPropertyName("ia_motor_3d_custom")]
    public string IaMotor3dCustom { get; set; } = string.Empty;

    /// <summary>ID de um motor de voz plugável em <c>ia-motores-3d.json</c> (vazio = Kokoro).</summary>
    [JsonPropertyName("ia_motor_voz_custom")]
    public string IaMotorVozCustom { get; set; } = string.Empty;

    /// <summary>ID de um motor de áudio/SFX plugável em <c>ia-motores-3d.json</c> (vazio = Stable Audio).</summary>
    [JsonPropertyName("ia_motor_audio_custom")]
    public string IaMotorAudioCustom { get; set; } = string.Empty;

    /// <summary>O tema visual do Studio, nas janelas do PS1 e do PS2 (janela 🎨 Aparência).</summary>
    [JsonPropertyName("tema_visual")]
    public string TemaVisual { get; set; } = "classico";

    /// <summary>As abas numa coluna à esquerda, em vez de em cima.</summary>
    [JsonPropertyName("abas_laterais")]
    public bool AbasLaterais { get; set; }

    /// <summary>Os avisos flutuantes quando uma ação termina.</summary>
    [JsonPropertyName("avisos_flutuantes")]
    public bool AvisosFlutuantes { get; set; } = true;

    /// <summary>O idioma da interface do Studio: pt-BR, en-US ou es-ES (vale ao abrir o Studio de novo).</summary>
    [JsonPropertyName("idioma")]
    public string Idioma { get; set; } = "pt-BR";

    private static readonly JsonSerializerOptions JsonIndentedOptions = new() { WriteIndented = true };

    /// <summary>O DuckStation padrão do sistema: o da pasta do usuário no Windows; <c>/usr/bin/duckstation-qt</c> no Linux.</summary>
    public static string ObterDuckStationPadrao() =>
        OperatingSystem.IsWindows()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "DuckStation", "duckstation-qt-x64-ReleaseLTCG.exe")
            : "/usr/bin/duckstation-qt";

    /// <summary>
    /// Problemas encontrados ao ler ou gravar a configuração (DT-28). Antes eram engolidos por <c>catch</c> vazios
    /// e a configuração voltava ao padrão sem aviso. O Studio mostra estes avisos no log.
    /// </summary>
    [JsonIgnore]
    public List<string> Warnings { get; } = [];

    public static string GetDefaultIniPath() => Path.Combine(Directory.GetCurrentDirectory(), "config.ini");
    public static EngineConfig Load(string? filePath = null)
    {
        string iniPath = filePath ?? GetDefaultIniPath();
        var config = new EngineConfig();

        if (File.Exists(iniPath))
        {
            try
            {
                foreach (string rawLine in File.ReadAllLines(iniPath))
                {
                    string line = rawLine.Trim();
                    if (line.StartsWith(';') || line.StartsWith('#') || line.StartsWith('[')) continue;
                    int eqIdx = line.IndexOf('=', StringComparison.Ordinal);
                    if (eqIdx <= 0) continue;

                    string key = line[..eqIdx].Trim();
                    string val = line[(eqIdx + 1)..].Trim();

                    if (key.Equals("duckstation_path", StringComparison.OrdinalIgnoreCase)) config.DuckStationPath = val;
                    else if (key.Equals("bios_path", StringComparison.OrdinalIgnoreCase)) config.BiosPath = val;
                    else if (key.Equals("toolchain_path", StringComparison.OrdinalIgnoreCase)) config.ToolchainPath = val;
                    else if (key.Equals("fast_boot", StringComparison.OrdinalIgnoreCase) || key.Equals("fastboot", StringComparison.OrdinalIgnoreCase)) config.FastBoot = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
                    else if (key.Equals("launch_args", StringComparison.OrdinalIgnoreCase)) config.LaunchArgs = val;
                    else if (key.Equals("default_project_path", StringComparison.OrdinalIgnoreCase)) config.DefaultProjectPath = val;
                    else if (key.Equals("last_project_path", StringComparison.OrdinalIgnoreCase)) config.LastProjectPath = val;
                    else if (key.Equals("last_cue_path", StringComparison.OrdinalIgnoreCase)) config.LastCuePath = val;
                    else if (key.Equals("last_ps2_project_path", StringComparison.OrdinalIgnoreCase)) config.LastPs2ProjectPath = val;
                    else if (key.Equals("tema_visual", StringComparison.OrdinalIgnoreCase)) config.TemaVisual = val;
                    else if (key.Equals("abas_laterais", StringComparison.OrdinalIgnoreCase)) config.AbasLaterais = val == "1";
                    else if (key.Equals("avisos_flutuantes", StringComparison.OrdinalIgnoreCase)) config.AvisosFlutuantes = val != "0";
                    else if (key.Equals("idioma", StringComparison.OrdinalIgnoreCase)) config.Idioma = val;
                    else if (key.Equals("last_platform", StringComparison.OrdinalIgnoreCase)) config.LastPlatform = val;
                    else if (key.Equals("auto_run_after_build", StringComparison.OrdinalIgnoreCase)) config.AutoRunAfterBuild = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
                    else if (key.Equals("sound_library_path", StringComparison.OrdinalIgnoreCase)) config.SoundLibraryPath = val;
                    else if (key.Equals("ia_motor_modelagem", StringComparison.OrdinalIgnoreCase)) config.IaMotorModelagem = val;
                    else if (key.Equals("ia_perfil_hardware", StringComparison.OrdinalIgnoreCase)) config.IaPerfilHardware = val;
                    else if (key.Equals("ia_modelo_texto", StringComparison.OrdinalIgnoreCase)) config.IaModeloTexto = val;
                    else if (key.Equals("ia_modelo_codigo", StringComparison.OrdinalIgnoreCase)) config.IaModeloCodigo = val;
                    else if (key.Equals("ia_modelo_imagem", StringComparison.OrdinalIgnoreCase)) config.IaModeloImagem = val;
                    else if (key.Equals("ia_motor_3d_custom", StringComparison.OrdinalIgnoreCase)) config.IaMotor3dCustom = val;
                    else if (key.Equals("ia_motor_voz_custom", StringComparison.OrdinalIgnoreCase)) config.IaMotorVozCustom = val;
                    else if (key.Equals("ia_motor_audio_custom", StringComparison.OrdinalIgnoreCase)) config.IaMotorAudioCustom = val;
                }
                return config;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                config = new EngineConfig();
                config.Warnings.Add($"Não foi possível ler {iniPath} ({ex.Message}); usando config.json ou os valores padrão.");
            }
        }

        string jsonPath = Path.ChangeExtension(iniPath, ".json");
        if (File.Exists(jsonPath))
        {
            try
            {
                string json = File.ReadAllText(jsonPath);
                var loaded = JsonSerializer.Deserialize<EngineConfig>(json);
                if (loaded != null)
                {
                    loaded.Warnings.AddRange(config.Warnings);
                    return loaded;
                }
                config.Warnings.Add($"{jsonPath} está vazio; usando os valores padrão.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                config.Warnings.Add($"{jsonPath} inválido ou ilegível ({ex.Message}); usando os valores padrão.");
            }
        }

        return config;
    }

    /// <summary>
    /// Grava config.ini (falha lança exceção) e espelha em config.json e tools/bin/studio/. Falhas nas cópias
    /// espelho não impedem o salvamento principal e ficam em <see cref="Warnings"/>.
    /// </summary>
    public void Save(string? filePath = null)
    {
        string iniPath = filePath ?? GetDefaultIniPath();
        string content =
$@"; ==============================================================================
; VEKTOR ENGINE - CONFIGURACOES DE AMBIENTE E EMULACAO
; ==============================================================================

[Emulator]
duckstation_path = {DuckStationPath}
bios_path = {BiosPath}
fast_boot = {(FastBoot ? "1" : "0")}
launch_args = {LaunchArgs}

[Toolchain]
toolchain_path = {ToolchainPath}

[Project]
default_project_path = {DefaultProjectPath}
last_project_path = {LastProjectPath}
last_ps2_project_path = {LastPs2ProjectPath}
last_platform = {LastPlatform}
last_cue_path = {LastCuePath}
auto_run_after_build = {(AutoRunAfterBuild ? "1" : "0")}

[Aparencia]
tema_visual = {TemaVisual}
abas_laterais = {(AbasLaterais ? "1" : "0")}
avisos_flutuantes = {(AvisosFlutuantes ? "1" : "0")}
idioma = {Idioma}

[Sons]
sound_library_path = {SoundLibraryPath}

[ProducaoIa]
ia_motor_modelagem = {IaMotorModelagem}
ia_perfil_hardware = {IaPerfilHardware}
ia_modelo_texto = {IaModeloTexto}
ia_modelo_codigo = {IaModeloCodigo}
ia_modelo_imagem = {IaModeloImagem}
ia_motor_3d_custom = {IaMotor3dCustom}
ia_motor_voz_custom = {IaMotorVozCustom}
ia_motor_audio_custom = {IaMotorAudioCustom}
";
        File.WriteAllText(iniPath, content);

        // Espelha também em config.json
        try
        {
            string jsonPath = Path.ChangeExtension(iniPath, ".json");
            string json = JsonSerializer.Serialize(this, JsonIndentedOptions);
            File.WriteAllText(jsonPath, json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Warnings.Add($"config.json não foi atualizado: {ex.Message}");
        }

        // Sincroniza em tools/bin/studio/ se existir
        try
        {
            string studioDir = Path.Combine(Directory.GetCurrentDirectory(), "tools", "bin", "studio");
            // só ao salvar a configuração padrão: um caminho explícito (ex.: testes) nunca toca tools/bin/studio
            if (filePath == null && Directory.Exists(studioDir))
            {
                File.WriteAllText(Path.Combine(studioDir, "config.ini"), content);
                string studioJson = Path.Combine(studioDir, "config.json");
                File.WriteAllText(studioJson, JsonSerializer.Serialize(this, JsonIndentedOptions));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Warnings.Add($"Cópia da configuração em tools/bin/studio não foi atualizada: {ex.Message}");
        }
    }
}
