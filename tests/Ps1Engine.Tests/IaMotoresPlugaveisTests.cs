using System.Numerics;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

public sealed class IaMotoresPlugaveisTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "vektor_plug_" + Guid.NewGuid().ToString("N")[..8]);

    public IaMotoresPlugaveisTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    private sealed class FakeExecutor(Action<string, IReadOnlyList<string>> onRun) : IIaExecutor
    {
        public Task<IaExecucao> RodarAsync(string programa, IReadOnlyList<string> argumentos, IReadOnlyDictionary<string, string>? ambiente,
            TimeSpan limite, CancellationToken cancelar, Action<string>? linha = null)
        {
            onRun(programa, argumentos);
            return Task.FromResult(new IaExecucao(0, "ok", "", false));
        }
    }

    [Fact]
    public void RegistroPersisteEmIaMotores3dJsonEValidaEntradas()
    {
        var reg = new IaMotoresPlugaveis(_dir);
        MotorPlugavelIa m = reg.AdicionarOuAtualizar(new MotorPlugavelIa(
            Id: "",
            Nome: "TRELLIS Local",
            Categoria: IaMotoresPlugaveis.Categoria3d,
            Modo: IaMotoresPlugaveis.ModoComando,
            Executavel: "python.exe",
            Argumentos: "worker.py --imagem {imagem} --saida {saida} --faces {faces}",
            UrlEndpoint: "",
            PastaTrabalho: "",
            PerfilHardware: "auto",
            Eixos: IaMotoresPlugaveis.EixoYCima,
            Escala: 1.5f,
            TimeoutMinutos: 20,
            RepositorioHf: "microsoft/TRELLIS-image-large",
            CriadoEmUtc: default));

        Assert.True(File.Exists(Path.Combine(_dir, IaMotoresPlugaveis.NomeArquivo)));
        Assert.Equal("trellis-local", m.Id);
        Assert.Single(reg.Listar(IaMotoresPlugaveis.Categoria3d));
        Assert.Equal("TRELLIS Local", reg.Obter("trellis-local")?.Nome);

        // Validação deve rejeitar motor 3D sem {imagem}
        var invalidos = IaMotoresPlugaveis.Validar(m with { Argumentos = "worker.py --saida {saida}" });
        Assert.Contains(invalidos, e => e.Contains("{imagem}", StringComparison.Ordinal));

        Assert.True(reg.Remover(m.Id));
        Assert.Empty(reg.Listar());
    }

    [Fact]
    public void ExpandirArgumentosPreservaAspasESubstituiMarcadores()
    {
        IReadOnlyList<string> args = IaMotoresPlugaveis.ExpandirArgumentos(
            "\"meu worker.py\" --imagem \"{imagem}\" --saida {saida} --faces {faces}",
            new Dictionary<string, string>
            {
                ["imagem"] = @"C:\pasta com espaco\foto.png",
                ["saida"] = @"C:\out\malha.glb",
                ["faces"] = "300",
            });

        Assert.Equal(["meu worker.py", "--imagem", @"C:\pasta com espaco\foto.png", "--saida", @"C:\out\malha.glb", "--faces", "300"], args);
    }

    [Fact]
    public void NormalizarMalhaConverteYCimaZCimaEEscala()
    {
        var yUp = new SceneMesh { Name = "teste" };
        yUp.Positions.Add(new Vector3(1, 2, 3));
        yUp.Positions.Add(new Vector3(0, 0, 0));
        yUp.Positions.Add(new Vector3(1, 0, 0));
        yUp.Triangles.Add(new MeshTriangle(0, 1, 2, 200, 100, 50));

        IaMotoresPlugaveis.NormalizarMalhaSaida(yUp, IaMotoresPlugaveis.EixoYCima, 2f);
        Assert.Equal(new Vector3(2, -4, 6), yUp.Positions[0]);
        // Winding invertido para evitar faces de costas
        Assert.Equal(2, yUp.Triangles[0].I1);
        Assert.Equal(1, yUp.Triangles[0].I2);

        var zUp = new SceneMesh { Name = "z" };
        zUp.Positions.Add(new Vector3(1, 2, 3));
        IaMotoresPlugaveis.NormalizarMalhaSaida(zUp, IaMotoresPlugaveis.EixoZCima, 1f);
        Assert.Equal(new Vector3(1, -3, 2), zUp.Positions[0]);
    }

    [Fact]
    public async Task DryRunValidaScriptEExecutavelSemRodarGeracao()
    {
        string fakeExe = Path.Combine(_dir, "fake_py.exe");
        string fakeWorker = Path.Combine(_dir, "worker.py");
        File.WriteAllText(fakeExe, "");
        File.WriteAllText(fakeWorker, "print('ok')");

        var reg = new IaMotoresPlugaveis(_dir);
        MotorPlugavelIa okMotor = reg.AdicionarOuAtualizar(new MotorPlugavelIa(
            "ok-3d", "Worker OK", "3d", "comando", fakeExe,
            "worker.py --imagem {imagem} --saida {saida} --faces {faces}", "", _dir, "auto", "y_cima", 1f, 10, "", default));
        ResultadoDryRunMotorIa drOk = await reg.DryRunAsync(okMotor.Id);
        Assert.True(drOk.Ok);

        MotorPlugavelIa missingMotor = reg.AdicionarOuAtualizar(new MotorPlugavelIa(
            "miss-3d", "Worker Missing", "3d", "comando", Path.Combine(_dir, "nao_existe.exe"),
            "worker.py --imagem {imagem} --saida {saida}", "", _dir, "auto", "y_cima", 1f, 10, "", default));
        ResultadoDryRunMotorIa drFail = await reg.DryRunAsync(missingMotor.Id);
        Assert.False(drFail.Ok);
    }

    [Fact]
    public async Task EngineConfigEOrquestradorUsamMotor3dEVozPlugaveis()
    {
        string iaRoot = Path.Combine(_dir, "ia");
        string projDir = Path.Combine(_dir, "proj");
        string fakeExe = Path.Combine(_dir, "py_mock.exe");
        File.WriteAllText(fakeExe, "");
        Directory.CreateDirectory(projDir);
        File.WriteAllText(Path.Combine(projDir, "projeto.json"), "{}");

        var reg = new IaMotoresPlugaveis(iaRoot);
        reg.AdicionarOuAtualizar(new MotorPlugavelIa(
            "meu-3d", "Meu 3D", "3d", "comando", fakeExe,
            "w.py --imagem {imagem} --saida {saida} --faces {faces} --formato .json", "", _dir, "cpu", "y_cima", 1f, 5, "", default));
        reg.AdicionarOuAtualizar(new MotorPlugavelIa(
            "minha-voz", "Minha Voz", "voz", "comando", fakeExe,
            "v.py --texto {texto} --saida {saida}", "", _dir, "cpu", "y_baixo", 1f, 5, "", default));

        string cfgPath = Path.Combine(_dir, "config.ini");
        var cfg = new EngineConfig { IaMotor3dCustom = "meu-3d", IaMotorVozCustom = "minha-voz" };
        cfg.Save(cfgPath);
        EngineConfig lido = EngineConfig.Load(cfgPath);
        Assert.Equal("meu-3d", lido.IaMotor3dCustom);
        Assert.Equal("minha-voz", lido.IaMotorVozCustom);

        string objJson = """
        {
          "positions": [0,0,0, 1,0,0, 0,1,0, 0,0,1],
          "faces": [0,1,2, 0,2,3, 0,3,1, 1,3,2],
          "colors": [200,100,100, 100,200,100, 100,100,200, 200,200,100]
        }
        """;
        // Gera um WAV PCM 16-bit válido de 100 ms em 22050 Hz
        byte[] wavValido = IaPosProcesso.ToWav(new short[2205], 22050);

        var tools = new IaFerramentas(iaRoot, Path.Combine(_dir, "workers"))
        {
            Motor3dCustomId = "meu-3d",
            MotorVozCustomId = "minha-voz",
        };
        var exec = new FakeExecutor((_, args) =>
        {
            int idx = args.ToList().IndexOf("--saida");
            string outPath = args[idx + 1];
            if (outPath.EndsWith(".obj", StringComparison.OrdinalIgnoreCase))
            {
                File.WriteAllText(outPath, "v 0 0 0\nv 1 0 0\nv 0 1 0\nv 0 0 1\nf 1 2 3\nf 1 3 4\nf 1 4 2\nf 2 4 3\n");
            }
            else if (outPath.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            {
                File.WriteAllBytes(outPath, wavValido);
            }
            else
            {
                File.WriteAllText(outPath, objJson);
            }
        });

        var orq = new IaOrquestrador(projDir, tools, exec);
        string objDir = Path.Combine(IaOrquestrador.PastaIa(projDir), "caixa");
        Directory.CreateDirectory(objDir);
        File.WriteAllBytes(Path.Combine(objDir, "imagem.png"), [137, 80, 78, 71]);
        var obj = new IaObjeto
        {
            Pasta = "caixa",
            Nome = "Caixa Teste",
            Tipo = nameof(IaTipo.Objeto),
            AlturaMetros = 1f,
            Imagem = "imagem.png",
            Falas = [new IaFala { Id = "f1", Texto = "Ola mundo" }],
        };
        obj.Marcar(IaEtapa.Ideacao);
        obj.Marcar(IaEtapa.Imagens);

        await orq.ModelarAsync(obj);
        Assert.Equal("custom:meu-3d", obj.MotorModelagem);
        Assert.True(File.Exists(Path.Combine(objDir, "malha.obj")));
        Assert.True(obj.Faces > 0);

        await orq.AudioAsync(obj);
        Assert.True(File.Exists(Path.Combine(objDir, "f1.vag")));
        Assert.True(File.Exists(Path.Combine(objDir, "f1.wav")));
    }
}
