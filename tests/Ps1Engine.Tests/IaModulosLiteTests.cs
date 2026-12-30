using Ps1Engine.Core.Build;
using Ps1Engine.Core.Producao;
using Xunit;

namespace Ps1Engine.Tests;

public sealed class IaModulosLiteTests
{
    private static string FindRepoRoot() =>
        WorkspaceLocator.FindRoot() ?? throw new InvalidOperationException("Raiz do repositório não encontrada.");

    [Fact]
    public void CatalogosEmbutidosCarregamRuntimesAmbientesEModelos()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "ia_cat_test_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempRoot);
        try
        {
            var runtimes = new IaGerenciadorRuntime(tempRoot).Listar();
            var ambientes = new IaGerenciadorAmbientes(tempRoot, Path.Combine(tempRoot, "workers")).Listar();
            var modelos = new IaGerenciadorModelos(tempRoot).Listar();

            Assert.True(runtimes.Count >= 2);
            Assert.Contains(ambientes, a => a.Pacote.Id == "workers.vektor-core");
            Assert.Contains(ambientes, a => a.Pacote.Id == "env.python-cpu-311");
            Assert.Contains(ambientes, a => a.Pacote.Id == "env.python-acestep-311");
            Assert.Contains(ambientes, a => a.Pacote.Id == "env.python-rocm-312");
            Assert.Contains(ambientes, a => a.Pacote.Id == "repo.triposr");
            Assert.Contains(ambientes, a => a.Pacote.Id == "repo.acestep-1.5");
            Assert.Contains(ambientes, a => a.Pacote.Id == "repo.sf3d");
            Assert.Contains(ambientes, a => a.Pacote.Id == "repo.hunyuan3d-2");

            Assert.Contains(modelos, m => m.Pacote.Id == "texto.qwen3-coder-30b");
            Assert.Contains(modelos, m => m.Pacote.Id == "audio.acestep-1.5" && m.Pacote.EhSnapshot);
            Assert.Contains(modelos, m => m.Pacote.Id == "audio.stable-audio-open-1.0" && m.Pacote.RequerAceite);
            Assert.Contains(modelos, m => m.Pacote.Id == "modelagem.sf3d" && m.Pacote.RequerAceite);
            Assert.Contains(modelos, m => m.Pacote.Id == "modelagem.hunyuan3d-2mini" && m.Pacote.RequerAceite);
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Theory]
    [InlineData("modelagem.sf3d")]
    [InlineData("modelagem.hunyuan3d-2mini")]
    [InlineData("audio.stable-audio-open-1.0")]
    public async Task ModelosRestritosExigemAceiteExplicitoDeLicenca(string id)
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "ia_gate_test_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempRoot);
        try
        {
            var gerenciador = new IaGerenciadorModelos(tempRoot);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                gerenciador.InstalarAsync(id, aceiteConfirmado: false));
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task GerenciadorAmbientesPreservaExternoEInstalaRemoveWorkersSemTocarAssets()
    {
        string repo = FindRepoRoot();
        string origWorkers = Path.Combine(repo, "VektorEngineLite", "PS1", "tools", "ia_workers");
        string sandbox = Path.Combine(Path.GetTempPath(), "ia_workers_test_" + Guid.NewGuid().ToString("N")[..8]);
        string iaDir = Path.Combine(sandbox, "ia");
        string workersDst = Path.Combine(sandbox, "ia_workers");
        string projetoAssetsIa = Path.Combine(sandbox, "projects", "JogoTeste", "assets", "ia", "heroi.obj");
        Directory.CreateDirectory(iaDir);
        Directory.CreateDirectory(Path.GetDirectoryName(projetoAssetsIa)!);
        await File.WriteAllTextAsync(projetoAssetsIa, "# usuario\nv 0 0 0\n");

        try
        {
            // 1. Pasta pré-existente sem manifesto é detectada como Externo e preservada
            string extPython = Path.Combine(iaDir, "py", "Scripts", "python.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(extPython)!);
            await File.WriteAllTextAsync(extPython, "external");

            var ger = new IaGerenciadorAmbientes(iaDir, workersDst, origWorkers);
            Assert.Equal(EstadoAmbienteIa.Externo, ger.Listar().First(x => x.Pacote.Id == "env.python-cpu-311").Estado);
            await Assert.ThrowsAsync<InvalidOperationException>(() => ger.RemoverAsync("env.python-cpu-311"));
            Assert.True(File.Exists(extPython));

            // 2. Instala workers.vektor-core pelo workers-manifesto.json, verifica por SHA-256 e remove com segurança
            Assert.Equal(EstadoAmbienteIa.Ausente, ger.Listar().First(x => x.Pacote.Id == "workers.vektor-core").Estado);
            await ger.InstalarAsync("workers.vektor-core");

            EstadoPacoteAmbienteIa verificado = await ger.VerificarAsync("workers.vektor-core");
            Assert.Equal(EstadoAmbienteIa.Instalado, verificado.Estado);
            Assert.True(verificado.Arquivos >= 11);
            Assert.Equal(0, verificado.ArquivosDivergentes);

            IReadOnlyList<string> preservados = await ger.RemoverAsync("workers.vektor-core");
            Assert.Empty(preservados);
            Assert.Equal(EstadoAmbienteIa.Ausente, ger.Listar().First(x => x.Pacote.Id == "workers.vektor-core").Estado);

            // Assets do usuário nunca são tocados
            Assert.True(File.Exists(projetoAssetsIa));
        }
        finally
        {
            if (Directory.Exists(sandbox)) Directory.Delete(sandbox, recursive: true);
        }
    }

    [Fact]
    public void StatusModulosRefleteAusenteEProntoPorDependencia()
    {
        string sandbox = Path.Combine(Path.GetTempPath(), "ia_status_test_" + Guid.NewGuid().ToString("N")[..8]);
        string iaDir = Path.Combine(sandbox, "ia");
        string workersDir = Path.Combine(sandbox, "ia_workers");
        Directory.CreateDirectory(iaDir);
        Directory.CreateDirectory(workersDir);
        try
        {
            var ferramentas = new IaFerramentas(iaDir, workersDir);
            IReadOnlyList<IaModuloDisponibilidade> inicial = IaModulosStatus.Avaliar(ferramentas);
            Assert.Equal(7, inicial.Count);
            Assert.All(inicial, m => Assert.False(m.Pronto));

            static void Criar(string path)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "ok");
            }

            // Simula instalação apenas de Ideação + Voz Kokoro + Código
            Criar(ferramentas.Llama);
            Criar(ferramentas.Modelo(IaFerramentas.ModeloTexto));
            Criar(ferramentas.Python);
            Criar(ferramentas.Modelo(Path.Combine("kokoro", "kokoro-v1.0.onnx")));
            Criar(ferramentas.Modelo(Path.Combine("kokoro", "voices-v1.0.bin")));
            Criar(Path.Combine(workersDir, "kokoro_falas.py"));
            Criar(ferramentas.Modelo("qwen2.5-coder-14b-instruct-q4_k_m.gguf"));

            Assert.True(IaModulosStatus.Obter(ferramentas, IaModuloRecurso.Ideacao).Pronto);
            Assert.True(IaModulosStatus.Obter(ferramentas, IaModuloRecurso.VozKokoro).Pronto);
            Assert.True(IaModulosStatus.Obter(ferramentas, IaModuloRecurso.Codigo).Pronto);
            Assert.False(IaModulosStatus.Obter(ferramentas, IaModuloRecurso.ImagensECapa).Pronto);
            Assert.False(IaModulosStatus.Obter(ferramentas, IaModuloRecurso.MusicaAceStep).Pronto);
            Assert.False(IaModulosStatus.Obter(ferramentas, IaModuloRecurso.EfeitosStableAudio).Pronto);
        }
        finally
        {
            if (Directory.Exists(sandbox)) Directory.Delete(sandbox, recursive: true);
        }
    }
}
