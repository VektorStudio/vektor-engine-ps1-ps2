using Ps1Engine.Core.PortPc;
using Xunit;

namespace Ps1Engine.Tests;

public sealed class VektorPortPcTests : IDisposable
{
    private readonly string _outDir = Path.Combine(Path.GetTempPath(), "vektor_port_pc_" + Guid.NewGuid().ToString("N")[..8]);

    public VektorPortPcTests() => Directory.CreateDirectory(_outDir);

    public void Dispose()
    {
        if (Directory.Exists(_outDir))
            Directory.Delete(_outDir, recursive: true);
    }

    private static string AcharRaizRepo()
    {
        string d = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(d))
        {
            if (File.Exists(Path.Combine(d, "Ps1EngineStudio.sln"))) return d;
            string? p = Path.GetDirectoryName(d);
            if (p == d) break;
            d = p!;
        }
        throw new DirectoryNotFoundException("Raiz do repositório não encontrada.");
    }

    [Fact]
    public async Task ExportaProjetoPs1ParaPcNativoComProgressoEExecutavel()
    {
        string projPs1 = Path.Combine(AcharRaizRepo(), "projects", "MeuJogoPS1");
        Assert.True(Directory.Exists(projPs1));

        string outPs1 = Path.Combine(_outDir, "ps1_out");
        var progressoRecebido = new List<ProgressoPortPc>();
        var prog = new Progress<ProgressoPortPc>(p => { lock (progressoRecebido) progressoRecebido.Add(p); });

        ResultadoPortPc res = await VektorPortPc.ExportarAsync(
            new OpcoesPortPc(projPs1, outPs1, EstiloRetro320x240: true, CompilarExecutavel: true),
            prog);

        Assert.True(res.Ok, res.Mensagem);
        Assert.Equal("PS1", res.Plataforma);
        Assert.True(File.Exists(Path.Combine(outPs1, VektorPortPc.NomeManifesto)));
        Assert.True(File.Exists(Path.Combine(outPs1, "assets", "mundo.obj")));
        Assert.True(File.Exists(Path.Combine(outPs1, "runner", "vektor_pc_runner.c")));
        Assert.True(res.TotalTriangulos > 0);
        // Garante que o progresso chegou em 100%
        await Task.Delay(50);
        Assert.Contains(progressoRecebido, p => p.Porcentagem == 100);

        if (VektorPortPc.AcharCompiladorGcc() != null)
        {
            Assert.NotNull(res.CaminhoExe);
            Assert.True(File.Exists(res.CaminhoExe));
            byte[] cabecalho = File.ReadAllBytes(res.CaminhoExe!).Take(2).ToArray();
            Assert.Equal((byte)'M', cabecalho[0]);
            Assert.Equal((byte)'Z', cabecalho[1]);
        }
    }

    [Fact]
    public async Task ExportaProjetoPs2SomenteLeituraParaPcNativo()
    {
        string projPs2 = Path.Combine(AcharRaizRepo(), "projects_ps2", "OFarolDaIlhaCinza");
        Assert.True(Directory.Exists(projPs2));

        string outPs2 = Path.Combine(_outDir, "ps2_out");
        ResultadoPortPc res = await VektorPortPc.ExportarAsync(
            new OpcoesPortPc(projPs2, outPs2, EstiloRetro320x240: false, CompilarExecutavel: true));

        Assert.True(res.Ok, res.Mensagem);
        Assert.Equal("PS2", res.Plataforma);
        Assert.True(File.Exists(Path.Combine(outPs2, VektorPortPc.NomeManifesto)));
        Assert.True(File.Exists(Path.Combine(outPs2, "assets", "mundo.obj")));
        Assert.True(File.Exists(Path.Combine(outPs2, "runner", "vektor_pc_runner.c")));

        if (VektorPortPc.AcharCompiladorGcc() != null)
        {
            Assert.NotNull(res.CaminhoExe);
            Assert.True(File.Exists(res.CaminhoExe));
            Assert.True(res.TamanhoExeBytes > 1024);
        }
    }
}
