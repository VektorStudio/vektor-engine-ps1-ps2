using Ps1Engine.Core.Common;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps1Engine.Tests;

public sealed class IaHardwareEModelosUsuarioTests
{
    [Fact]
    public void DetectorHardwareRetornaDadosValidosEPersisteConfig()
    {
        IaHardwareInfo hw = IaHardwareDetector.Detectar();
        Assert.True(hw.NucleosCpu >= 1);
        Assert.True(hw.RamTotalBytes > 0);
        Assert.True(IaHardwareDetector.PerfilValido(hw.PerfilRecomendado));
        Assert.Contains("CPU:", hw.Resumo, StringComparison.Ordinal);

        string tmp = Directory.CreateTempSubdirectory("hw_cfg_").FullName;
        try
        {
            string ini = Path.Combine(tmp, "config.ini");
            var cfg = new EngineConfig
            {
                IaPerfilHardware = "cuda",
                IaModeloTexto = "custom/meu-texto.gguf",
                IaModeloCodigo = "qwen2.5-coder-3b-instruct-q4_k_m.gguf",
                IaModeloImagem = "custom/meu-sd.safetensors",
            };
            cfg.Save(ini);

            EngineConfig lido = EngineConfig.Load(ini);
            Assert.Equal("cuda", lido.IaPerfilHardware);
            Assert.Equal("custom/meu-texto.gguf", lido.IaModeloTexto);
            Assert.Equal("qwen2.5-coder-3b-instruct-q4_k_m.gguf", lido.IaModeloCodigo);
            Assert.Equal("custom/meu-sd.safetensors", lido.IaModeloImagem);
        }
        finally
        {
            Directory.Delete(tmp, recursive: true);
        }
    }

    [Fact]
    public void IaFerramentasECatalogosSuportamCudaCpuUniversalEModelo3B()
    {
        string tmp = Directory.CreateTempSubdirectory("hw_env_").FullName;
        try
        {
            string iaDir = Path.Combine(tmp, "ia");
            string workersDir = Path.Combine(tmp, "workers");
            Directory.CreateDirectory(iaDir);
            Directory.CreateDirectory(workersDir);

            var ambientes = new IaGerenciadorAmbientes(iaDir, workersDir).Listar();
            Assert.Contains(ambientes, a => a.Pacote.Id == "env.python-cuda-312");
            Assert.Contains(ambientes, a => a.Pacote.Id == "env.python-gpu-cpu-312");

            var modelos = new IaGerenciadorModelos(iaDir).Listar();
            Assert.Contains(modelos, m => m.Pacote.Id == "texto.qwen25-coder-3b");

            static void Touch(string p)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(p)!);
                File.WriteAllText(p, "py");
            }

            var f = new IaFerramentas(iaDir, workersDir);
            Touch(f.PythonCuda);
            Touch(f.PythonRocm);
            Touch(f.PythonAudio3dCpu);

            f.PerfilHardware = "cuda";
            Assert.Equal(f.PythonCuda, f.PythonAcelerado);

            f.PerfilHardware = "rocm";
            Assert.Equal(f.PythonRocm, f.PythonAcelerado);

            f.PerfilHardware = "cpu";
            Assert.Equal(f.PythonAudio3dCpu, f.PythonAcelerado);

            // Fallback leve 3B em Ps2ScriptIa sem 14B/30B
            Touch(f.Modelo(Ps2ScriptIa.ModeloLeve3B));
            var scriptIa = new Ps2ScriptIa(tmp, f, new IaExecutorProcesso());
            Assert.Equal(Ps2ScriptIa.ModeloLeve3B, scriptIa.ModeloUsado);
            Assert.Equal("Qwen2.5-Coder-3B", scriptIa.NomeModelo);
        }
        finally
        {
            Directory.Delete(tmp, recursive: true);
        }
    }

    [Fact]
    public async Task ModelosUsuarioRegistramSelecionamERemovemSemTocarProjetos()
    {
        string tmp = Directory.CreateTempSubdirectory("usr_mod_").FullName;
        try
        {
            string iaDir = Path.Combine(tmp, "ia");
            string workersDir = Path.Combine(tmp, "workers");
            string projetoAsset = Path.Combine(tmp, "projects", "MeuJogo", "assets", "ia", "prop.obj");
            Directory.CreateDirectory(iaDir);
            Directory.CreateDirectory(workersDir);
            Directory.CreateDirectory(Path.GetDirectoryName(projetoAsset)!);
            await File.WriteAllTextAsync(projetoAsset, "# user asset\n");

            var mgr = new IaModelosUsuario(iaDir);
            string customCod = Path.Combine(mgr.PastaCustom, "meu-coder-7b.gguf");
            Directory.CreateDirectory(mgr.PastaCustom);
            await File.WriteAllTextAsync(customCod, "GGUF_FAKE");

            ModeloUsuarioIa reg = mgr.RegistrarLocal("Meu Coder 7B", IaModelosUsuario.FinalidadeCodigo, "custom/meu-coder-7b.gguf", "user/coder-7b");
            Assert.Equal(IaModelosUsuario.FinalidadeCodigo, reg.Finalidade);
            Assert.Contains("custom/meu-coder-7b.gguf", mgr.ListarModelosDisponiveisPorFinalidade(IaModelosUsuario.FinalidadeCodigo));

            // Ativar modelo customizado reflete em IaFerramentas, Ps2ScriptIa e IaModulosStatus
            var f = new IaFerramentas(iaDir, workersDir) { ModeloCodigoForcado = reg.ArquivoRelativo };
            Directory.CreateDirectory(Path.GetDirectoryName(f.Llama)!);
            File.WriteAllText(f.Llama, "exe");
            Assert.Equal(customCod, f.ArquivoModeloCodigoCustom);
            Assert.True(IaModulosStatus.Obter(f, IaModuloRecurso.Codigo).Pronto);
            var scriptIa = new Ps2ScriptIa(tmp, f, new IaExecutorProcesso());
            Assert.Equal("custom/meu-coder-7b.gguf", scriptIa.ModeloUsado);

            // Rejeita URL insegura ou loopback
            Assert.Throws<InvalidOperationException>(() => IaModelosUsuario.ValidarUrlSegura("http://example.com/a.gguf"));
            Assert.Throws<InvalidOperationException>(() => IaModelosUsuario.ValidarUrlSegura("https://localhost/a.gguf"));

            // Remoção apaga modelo registrado e preserva assets do projeto
            bool removido = await mgr.RemoverAsync(reg.Id);
            Assert.True(removido);
            Assert.False(File.Exists(customCod));
            Assert.Empty(mgr.Listar());
            Assert.True(File.Exists(projetoAsset));
        }
        finally
        {
            Directory.Delete(tmp, recursive: true);
        }
    }
}
