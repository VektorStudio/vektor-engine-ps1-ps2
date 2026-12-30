using Ps1Engine.Core.Producao;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>AG1: o diagnóstico das dependências classifica pelo que respondeu, nunca pela pasta.</summary>
public sealed class IaDiagnosticoTests
{
    private const string Stats = """{"system":{"comfyui_version":"0.43.0"},"devices":[{"name":"AMD","vram_free":12000000000}]}""";

    [Fact]
    public void ComfyWithoutAnswerAsksToConfigure()
    {
        var r = IaDiagnostico.Comfy(_ => null);
        Assert.Single(r);
        Assert.Equal(EstadoDependencia.Configurar, r[0].Estado);
    }

    [Fact]
    public void MissingNodeAndModelAreReportedByName()
    {
        // o UNETLoader no formato "COMBO" novo, só com o modelo do Qwen; os nós do TRELLIS.2 ausentes
        string info = """
        {"UNETLoader":{"input":{"required":{"unet_name":["COMBO",{"options":["qwen_image_2.1_int8_convrot.safetensors"]}]}}},
         "VAELoader":{"input":{"required":{"vae_name":[["qwen_image_2.1_vae_bf16.safetensors"]]}}},
         "TextEncodeQwenImage21":{},"QwenImage21Cache":{}}
        """;
        var r = IaDiagnostico.Comfy(u => u.EndsWith("/system_stats", StringComparison.Ordinal) ? Stats : info);
        Assert.Equal(EstadoDependencia.Instalado, r.Single(d => d.Nome == "ComfyUI").Estado);
        Assert.Equal(EstadoDependencia.Instalado, r.Single(d => d.Nome == "Qwen Image 2.1").Estado);
        var trellis = r.Single(d => d.Nome == "TRELLIS.2");
        Assert.Equal(EstadoDependencia.Falta, trellis.Estado);
        Assert.Contains("Trellis2ShapeStage", trellis.Detalhe, StringComparison.Ordinal);
        Assert.Contains("trellis_2_int8_convrot.safetensors", trellis.Detalhe, StringComparison.Ordinal);
    }

    [Fact]
    public void OldBlenderIsIncompatibleAndSilentOneIsToConfigure()
    {
        Assert.Equal(EstadoDependencia.Incompativel, IaDiagnostico.Blender("b.exe", (_, _) => "Blender 3.6.2\n").Estado);
        Assert.Equal(EstadoDependencia.Instalado, IaDiagnostico.Blender("b.exe", (_, _) => "Blender 5.0.1\n").Estado);
        Assert.Equal(EstadoDependencia.Configurar, IaDiagnostico.Blender("b.exe", (_, _) => null).Estado);
        Assert.Equal(EstadoDependencia.Falta, IaDiagnostico.Blender(null, (_, _) => "").Estado);
    }

    [Fact]
    public void MissingOptionalEmulatorIsNotAFailure()
    {
        Assert.Equal(EstadoDependencia.Configurar, IaDiagnostico.Emulador("PCSX2", @"Z:\nao\existe.exe", obrigatorio: false).Estado);
        Assert.Equal(EstadoDependencia.Falta, IaDiagnostico.Emulador("Play!", @"Z:\nao\existe.exe", obrigatorio: true).Estado);
    }
}
