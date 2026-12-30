using System.Diagnostics;
using System.Text.Json.Nodes;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Sprites;

namespace Ps1Engine.Core.Producao;

/// <summary>O estado de uma dependência no diagnóstico (AG1).</summary>
public enum EstadoDependencia { Instalado, Configurar, Falta, Incompativel }

/// <summary>Uma dependência diagnosticada: o nome, a área, o estado e o que foi provado (ou o que fazer).</summary>
public sealed record DependenciaDiagnosticada(string Nome, string Area, EstadoDependencia Estado, string Detalhe)
{
    public string Rotulo => Estado switch
    {
        EstadoDependencia.Instalado => "INSTALADO",
        EstadoDependencia.Configurar => "CONFIGURAR",
        EstadoDependencia.Falta => "FALTA",
        _ => "INCOMPATÍVEL",
    };
}

/// <summary>
/// AG1 (28/11/2026): o diagnóstico das dependências do modo autônomo (<c>ps1cli ia diagnostico</c>). Cada item é provado
/// rodando (o <c>--version</c>, a resposta do ComfyUI), nunca suposto pela pasta: as toolchains vêm da
/// <see cref="ConferenciaFerramentas"/> (que já roda o compilador), o ComfyUI pelo <c>/system_stats</c> e o
/// <c>/object_info</c> (os nós e os modelos de cada fluxo), o Blender e as IAs locais pelo <c>--version</c>, e os
/// emuladores pela versão gravada no executável (rodá-los abriria a janela).
/// </summary>
public static class IaDiagnostico
{
    public const string ComfyPadrao = "http://127.0.0.1:8188";

    /// <summary>O endereço do ComfyUI: a variável <c>COMFY_URL</c> ou o padrão (o mesmo do cliente do AG3).</summary>
    public static string ComfyUrl => Environment.GetEnvironmentVariable("COMFY_URL") is { Length: > 0 } u ? u.TrimEnd('/') : ComfyPadrao;

    /// <summary>Os fluxos do ComfyUI: o nome, os nós que o grafo usa e os modelos (o carregador, a entrada e o arquivo).</summary>
    public static readonly (string Nome, string[] Nos, (string No, string Entrada, string Arquivo)[] Modelos)[] FluxosComfy =
    [
        ("Qwen Image 2.1", ["UNETLoader", "TextEncodeQwenImage21", "QwenImage21Cache"],
            [("UNETLoader", "unet_name", "qwen_image_2.1_int8_convrot.safetensors"), ("VAELoader", "vae_name", "qwen_image_2.1_vae_bf16.safetensors")]),
        ("TRELLIS.2", ["Trellis2Conditioning", "Trellis2ShapeStage", "Trellis2TextureStage", "VaeDecodeShapeTrellis"],
            [("UNETLoader", "unet_name", "trellis_2_int8_convrot.safetensors"), ("VAELoader", "vae_name", "trellis_2_shape_vae_bf16.safetensors")]),
        ("Pixal3D", ["Pixal3DConditioning", "Pixal3DMultiViewConditioning"], []),
    ];

    /// <summary>A versão mínima do Blender (os scripts de tools/blender usam a API do 4.2 em diante).</summary>
    public static readonly Version BlenderMinimo = new(4, 2);

    public static List<DependenciaDiagnosticada> Diagnosticar(string raiz, Func<string, string?>? http = null,
        Func<string, string, string?>? rodar = null, IaFerramentas? ia = null)
    {
        http ??= Get;
        rodar ??= Rodar;
        var r = new List<DependenciaDiagnosticada>();
        foreach (FerramentaConferida f in ConferenciaFerramentas.Conferir(raiz))
            r.Add(new(f.Nome, "toolchain: " + f.ParaQue, f.Pronta ? EstadoDependencia.Instalado : EstadoDependencia.Falta, f.Detalhe));
        r.AddRange(Comfy(http));
        r.Add(Blender(SpriteRender3d.AcharBlender(), rodar));
        r.AddRange(IasLocais(ia ?? IaFerramentas.DoRepositorio(raiz), rodar));
        r.Add(Emulador("DuckStation (PS1)", EngineConfig.Load().DuckStationPath, obrigatorio: true));
        r.Add(Emulador("Play! (PS2)", new Ps2Ferramentas(raiz).Play, obrigatorio: true));
        r.Add(Emulador("PCSX2 (PS2, opcional)", Ps2Ferramentas.Pcsx2, obrigatorio: false));
        return r;
    }

    /// <summary>O ComfyUI e cada fluxo: sem resposta é CONFIGURAR (ligar o servidor); o nó ou o modelo ausente, FALTA.</summary>
    public static List<DependenciaDiagnosticada> Comfy(Func<string, string?> http)
    {
        var r = new List<DependenciaDiagnosticada>();
        JsonNode? stats = Json(http(ComfyUrl + "/system_stats"));
        if (stats == null)
        {
            r.Add(new("ComfyUI", "IA de imagem e malha", EstadoDependencia.Configurar, $"sem resposta em {ComfyUrl}: ligue o ComfyUI (ou ponha o endereço em COMFY_URL)"));
            return r;
        }
        string versao = stats["system"]?["comfyui_version"]?.GetValue<string>() ?? "?";
        JsonNode? dev = stats["devices"]?.AsArray().FirstOrDefault();
        string placa = dev == null ? "sem placa" : $"{dev["name"]?.GetValue<string>()} ({(dev["vram_free"]?.GetValue<long>() ?? 0) / 1e9:0.0} GB livres)";
        r.Add(new("ComfyUI", "IA de imagem e malha", EstadoDependencia.Instalado, $"{versao} respondeu em {ComfyUrl}; {placa}"));
        JsonObject? info = Json(http(ComfyUrl + "/object_info")) as JsonObject;
        foreach (var (nome, nos, modelos) in FluxosComfy)
        {
            if (info == null)
            {
                r.Add(new(nome, "fluxo do ComfyUI", EstadoDependencia.Configurar, "o /object_info não respondeu"));
                continue;
            }
            var faltaNo = nos.Where(n => !info.ContainsKey(n)).ToList();
            var faltaModelo = modelos.Where(m => !Opcoes(info, m.No, m.Entrada).Contains(m.Arquivo)).Select(m => m.Arquivo).ToList();
            r.Add(faltaNo.Count + faltaModelo.Count == 0
                ? new(nome, "fluxo do ComfyUI", EstadoDependencia.Instalado, $"{nos.Length} nós e {modelos.Length} modelos achados no /object_info")
                : new(nome, "fluxo do ComfyUI", EstadoDependencia.Falta,
                    string.Join("; ", new[] { faltaNo.Count > 0 ? "nós: " + string.Join(", ", faltaNo) : null, faltaModelo.Count > 0 ? "modelos: " + string.Join(", ", faltaModelo) : null }.Where(s => s != null))));
        }
        return r;
    }

    /// <summary>As opções de uma entrada de lista de um nó no /object_info (o formato antigo e o "COMBO").</summary>
    public static HashSet<string> Opcoes(JsonObject info, string no, string entrada)
    {
        JsonNode? e = info[no]?["input"]?["required"]?[entrada];
        var r = new HashSet<string>(StringComparer.Ordinal);
        if (e is not JsonArray a || a.Count == 0) return r;
        JsonNode? lista = a[0] is JsonArray ? a[0] : a.Count > 1 ? a[1]?["options"] : null;
        if (lista is JsonArray l)
            foreach (JsonNode? x in l)
                if (x?.GetValue<string>() is { } s) r.Add(s);
        return r;
    }

    public static DependenciaDiagnosticada Blender(string? exe, Func<string, string, string?> rodar)
    {
        if (exe == null) return new("Blender", "modelagem e render", EstadoDependencia.Falta, "não achado (instale o Blender 5.0 ou ponha o caminho em PS1_BLENDER)");
        string? saida = rodar(exe, "--version");
        var m = saida == null ? null : System.Text.RegularExpressions.Regex.Match(saida, @"Blender (\d+)\.(\d+)");
        if (m == null || !m.Success) return new("Blender", "modelagem e render", EstadoDependencia.Configurar, $"{exe} não respondeu ao --version");
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var v = new Version(int.Parse(m.Groups[1].Value, inv), int.Parse(m.Groups[2].Value, inv));
        return v < BlenderMinimo
            ? new("Blender", "modelagem e render", EstadoDependencia.Incompativel, $"{v} (o mínimo é {BlenderMinimo})")
            : new("Blender", "modelagem e render", EstadoDependencia.Instalado, $"{v} respondeu ({exe})");
    }

    /// <summary>As IAs locais da esteira (tools/ia): o programa respondendo ao --version e o modelo no disco.</summary>
    public static List<DependenciaDiagnosticada> IasLocais(IaFerramentas f, Func<string, string, string?> rodar)
    {
        DependenciaDiagnosticada Um(string nome, string exe, string[] modelos)
        {
            if (!File.Exists(exe)) return new(nome, "IA local (tools/ia)", EstadoDependencia.Falta, $"falta {exe}");
            if (rodar(exe, "--version") == null) return new(nome, "IA local (tools/ia)", EstadoDependencia.Incompativel, $"{Path.GetFileName(exe)} não rodou o --version");
            var faltam = modelos.Where(m => !File.Exists(m)).Select(Path.GetFileName).ToList();
            return faltam.Count > 0
                ? new(nome, "IA local (tools/ia)", EstadoDependencia.Falta, "modelo: " + string.Join(", ", faltam))
                : new(nome, "IA local (tools/ia)", EstadoDependencia.Instalado, "o programa respondeu e os modelos estão no disco");
        }
        return
        [
            Um("llama.cpp (texto)", f.Llama, [f.Modelo(IaFerramentas.ModeloTexto)]),
            // os arquivos do motor que a esteira escolhe (o leve quando está lá, senão o FLUX.1-schnell)
            Um($"stable-diffusion.cpp (imagem, motor {f.MotorImagem})", f.Sd, f.MotorImagem == "leve" ? f.ArquivosImagemLeve
                : [f.Modelo(IaFerramentas.ModeloImagem), f.Modelo(IaFerramentas.ModeloT5), f.Modelo(IaFerramentas.ModeloClip), f.Modelo(IaFerramentas.ModeloVae)]),
            Um("Python das IAs (TripoSR, Kokoro)", f.Python, []),
        ];
    }

    public static DependenciaDiagnosticada Emulador(string nome, string exe, bool obrigatorio)
    {
        if (!File.Exists(exe))
            return new(nome, "emulador", obrigatorio ? EstadoDependencia.Falta : EstadoDependencia.Configurar, $"não achado em {exe}");
        string? v = FileVersionInfo.GetVersionInfo(exe).ProductVersion;
        return new(nome, "emulador", EstadoDependencia.Instalado, $"versão {(string.IsNullOrWhiteSpace(v) ? "sem número no executável" : v)} ({exe})");
    }

    /// <summary>O texto do diagnóstico, uma linha por dependência.</summary>
    public static string Texto(IEnumerable<DependenciaDiagnosticada> l) =>
        string.Join(Environment.NewLine, l.Select(d => $"{d.Rotulo,-12} {d.Nome} [{d.Area}]: {d.Detalhe}"));

    private static JsonNode? Json(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        try { return JsonNode.Parse(s); }
        catch (System.Text.Json.JsonException) { return null; }
    }

    private static string? Get(string url)
    {
        try
        {
            using var c = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            return c.GetStringAsync(url).GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? Rodar(string exe, string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, args)
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            });
            if (p == null) return null;
            Task<string> o = p.StandardOutput.ReadToEndAsync(), e = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(60_000))
            {
                p.Kill(true);
                return null;
            }
            return p.ExitCode == 0 ? o.Result + e.Result : null;
        }
        catch (Exception x) when (x is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }
}
