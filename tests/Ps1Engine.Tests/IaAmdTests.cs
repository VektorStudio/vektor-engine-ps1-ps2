using System.Numerics;
using EngineTests.Comum;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// As IAs da placa AMD no PS1 (aval de 2026-10-16), com o executor falso (sem a placa nem os pesos):
/// <list type="bullet">
/// <item>o Stable Fast 3D como o 2º motor da Modelagem: a malha chega com a UV de cada canto, a UV vira junto com o
/// triângulo (o Y invertido), passa pelo malha.obj (vt e f v/vt) e a textura assada vira a TIM de 4 bits do tipo;</item>
/// <item>o Stable Audio Open: o efeito fica em sons_ia/ do projeto, aparece como a amostra ia:nome.wav e o build dos
/// sons faz o VAG da vaga com ele.</item>
/// </list>
/// A geração de verdade (tempo e memória na placa) está em docs/IAS_AMD.md.
/// </summary>
[Collection("Studio")]
public sealed class IaAmdTests : IDisposable
{
    private readonly string _project = CliContractsTests.CopyGameProjectToTemp();
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "ia_amd_" + Guid.NewGuid().ToString("N")[..8]);

    public IaAmdTests()
    {
        if (Directory.Exists(IaOrquestrador.PastaIa(_project))) Directory.Delete(IaOrquestrador.PastaIa(_project), true);
        if (Directory.Exists(Path.Combine(_project, IaEfeitos.PastaPs1))) Directory.Delete(Path.Combine(_project, IaEfeitos.PastaPs1), true);
    }

    public void Dispose()
    {
        try
        {
            CliContractsTests.DeleteTempProject(_project);
            if (Directory.Exists(_raiz)) Directory.Delete(_raiz, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    /// <summary>Um repositório de mentira com o Python da AMD, os pesos e o trabalhador (arquivos vazios: o executor é falso).</summary>
    private string RepoFalso()
    {
        foreach (string f in new[]
        {
            Path.Combine("tools", "ia", "rocm", "Scripts", "python.exe"), Path.Combine("tools", "ia", "modelos", IaEfeitos.PastaPesos, "model_index.json"),
            Path.Combine("tools", "ia_workers", IaEfeitos.Worker),
        })
        {
            string p = Path.Combine(_raiz, f);
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.WriteAllBytes(p, [0]);
        }
        return _raiz;
    }

    [Fact]
    public void ModelingEngineIsSf3dOnlyWhenItsFilesExist()
    {
        var f = new IaFerramentas(Path.Combine(_raiz, "ia"), Path.Combine(_raiz, "workers"));
        Assert.Equal("triposr", f.MotorModelagem);
        foreach (string a in f.ArquivosSf3d)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(a)!);
            File.WriteAllBytes(a, [0]);
        }
        Assert.Equal("sf3d", f.MotorModelagem);
        Assert.True(f.Status().Single(s => s.Etapa == IaEtapa.Modelagem).Pronta);
        f.MotorModelagemForcado = "triposr"; // escolhido à mão: vale mais
        Assert.Equal("triposr", f.MotorModelagem);
        Assert.Contains("triposr", f.Status().Single(s => s.Etapa == IaEtapa.Modelagem).Detalhe, StringComparison.Ordinal);
        File.Delete(f.ArquivosSf3d[1]); // sem os pesos, o automático volta ao TripoSR
        f.MotorModelagemForcado = null;
        Assert.Equal("triposr", f.MotorModelagem);
    }

    [Fact]
    public void LowPolyTurnsTheUvWithTheTriangle()
    {
        Vector2 a = new(0.1f, 0.2f), b = new(0.9f, 0.2f), c = new(0.5f, 0.8f);
        SceneMesh m = IaPosProcesso.LowPoly([new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)], [(0, 1, 2)], null, "t", 1f, 10, false, [new TriangleUv(a, b, c)]);
        MeshTriangle t = Assert.Single(m.Triangles);
        // o Y invertido troca os cantos 1 e 2: cada canto continua com a própria UV
        var uvDe = new Dictionary<int, Vector2> { [t.I0] = t.Uv!.Value.A, [t.I1] = t.Uv.Value.B, [t.I2] = t.Uv.Value.C };
        Assert.Equal(new[] { a, c, b }, new[] { t.Uv.Value.A, t.Uv.Value.B, t.Uv.Value.C });
        Assert.Equal(3, uvDe.Count);
        Assert.Throws<InvalidDataException>(() => IaPosProcesso.LowPoly([new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)], [(0, 1, 2)], null, "t", 1f, 10, false, []));
    }

    [Fact]
    public void ObjKeepsTheUvOfEveryCorner()
    {
        SceneMesh m = IaOrquestrador.MalhaDaIa(IaExecutorFalso.MalhaComUv(60), "bola", 1f, 120);
        Assert.All(m.Triangles, t => Assert.NotNull(t.Uv));
        string obj = Path.Combine(_raiz, "malha.obj");
        Directory.CreateDirectory(_raiz);
        File.WriteAllText(obj, IaOrquestrador.Obj(m));
        Assert.Contains("\nvt ", File.ReadAllText(obj), StringComparison.Ordinal);
        SceneMesh lida = IaOrquestrador.LerObj(obj, "bola");
        Assert.Equal(m.Triangles.Count, lida.Triangles.Count);
        for (int i = 0; i < m.Triangles.Count; i++)
        {
            TriangleUv u0 = m.Triangles[i].Uv!.Value, u1 = lida.Triangles[i].Uv!.Value;
            Assert.True(Vector2.Distance(u0.A, u1.A) < 1e-5f && Vector2.Distance(u0.B, u1.B) < 1e-5f && Vector2.Distance(u0.C, u1.C) < 1e-5f, $"face {i}");
        }
        // o OBJ antigo (sem UV) continua lido igual
        File.WriteAllText(obj, "v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n");
        Assert.Null(Assert.Single(IaOrquestrador.LerObj(obj, "x").Triangles).Uv);
    }

    [Fact]
    public async Task Sf3dModelingGivesUvAndTheBakedTextureAsA4BitTim()
    {
        var x = new IaExecutorFalso();
        IaFerramentas f = IaFerramentas.DoRepositorio(WorldRoomsCodegenTests.RepoRoot());
        f.MotorModelagemForcado = "sf3d";
        var orq = new IaOrquestrador(_project, f, x);
        IaObjeto o = await orq.IdearAsync("uma lanterna antiga", 3);
        await orq.ImagensAsync(o);
        await orq.ModelarAsync(o);
        var chamada = x.Chamadas.Single(c => c.Args.Count > 0 && Path.GetFileName(c.Args[0]) == "sf3d_malha.py");
        Assert.Equal(f.PythonRocm, chamada.Programa);
        IaTipoRegra regra = orq.RegraDe(o);
        Assert.Equal((regra.MaxFaces / 2).ToString(System.Globalization.CultureInfo.InvariantCulture), chamada.Args[chamada.Args.ToList().IndexOf("--vertices") + 1]);
        Assert.Equal("sf3d", o.MotorModelagem);
        Assert.InRange(o.Faces, 8, regra.MaxFaces);
        string dir = orq.PastaDo(o);
        Assert.True(File.Exists(Path.Combine(dir, "textura_assada.png")));
        SceneObject obj = Assert.Single(orq.Montar(o));
        Assert.All(obj.Mesh.Triangles, t =>
        {
            Assert.NotNull(t.Uv);
            foreach (Vector2 u in new[] { t.Uv!.Value.A, t.Uv.Value.B, t.Uv.Value.C }) Assert.True(u.X is >= 0 and <= 1 && u.Y is >= 0 and <= 1);
        });
        TextureEntry tex = TextureLibrary.Scan(_project).Single(t => t.Name == obj.Texture!.Name);
        Assert.Equal((regra.TexturaLado, regra.TexturaLado, 4), (tex.Width, tex.Height, tex.Bpp));
        // de pé no chão (Y para baixo: o ponto mais baixo em Y = 0) com a altura pedida
        Assert.Equal(0f, obj.Mesh.Positions.Max(p => p.Y), 3);
        Assert.Equal(o.AlturaMetros, obj.Mesh.Positions.Max(p => p.Y) - obj.Mesh.Positions.Min(p => p.Y), 2);
    }

    [Fact]
    public async Task AiSoundEffectBecomesASampleAndTheBuildMakesItsVag()
    {
        var x = new IaExecutorFalso();
        var ia = new IaEfeitos(RepoFalso(), x);
        Assert.Empty(ia.Falta());
        Assert.False((await ia.GerarAsync(_project, "Porta Velha", new PedidoEfeito("door"))).Ok); // nome com espaço e maiúscula
        Assert.False((await ia.GerarAsync(_project, "porta", new PedidoEfeito("door", 20))).Ok); // passa de 8 s
        EfeitoGerado r = await ia.GerarAsync(_project, "porta", new PedidoEfeito("wooden door creaking", 1.5, 9, 50));
        Assert.True(r.Ok, r.Mensagem);
        Assert.Equal("ia:porta.wav", r.Amostra);
        Assert.Equal(9, x.UltimoPedidoEfeito!.Value.GetProperty("semente").GetInt32());
        Assert.Equal(1.5, x.UltimoPedidoEfeito.Value.GetProperty("segundos").GetDouble());
        Assert.True(File.Exists(Path.Combine(_project, IaEfeitos.PastaPs1, "porta.wav")));
        Assert.Equal(["ia:porta.wav"], IaEfeitos.Listar(_project));
        // a vaga ITEM passa a usar o efeito: o build faz o VAG dela
        SoundsFile s = SoundsFile.LoadOrDefaults(_project);
        s.Slots["ITEM"].Sample = r.Amostra!;
        s.Save(_project);
        string vag = GameSounds.VagPath(_project, "ITEM");
        if (File.Exists(vag)) File.Delete(vag);
        SoundBuildResult b = GameSounds.Build(_project, Path.Combine(_raiz, "sem_biblioteca"));
        Assert.DoesNotContain(b.Problems, p => p.Contains("ia:", StringComparison.Ordinal));
        byte[] v = File.ReadAllBytes(vag);
        Assert.Equal("VAGp"u8.ToArray(), v[..4]);
        // sem o WAV: o build avisa (o VAG já feito vale)
        File.Delete(Path.Combine(_project, IaEfeitos.PastaPs1, "porta.wav"));
        File.Delete(vag);
        Assert.Contains(GameSounds.Build(_project, Path.Combine(_raiz, "sem_biblioteca")).Problems, p => p.Contains("sons_ia", StringComparison.Ordinal));
    }

    [Fact]
    public void WithoutTheAmdPythonTheEffectSaysWhatIsMissing()
    {
        var ia = new IaEfeitos(Path.Combine(_raiz, "vazio"), new IaExecutorFalso());
        List<string> falta = ia.Falta();
        Assert.Contains(falta, l => l.Contains("PyTorch da AMD", StringComparison.Ordinal));
        Assert.Contains(falta, l => l.Contains("Stable Audio Open", StringComparison.Ordinal));
    }

    [Fact]
    public void TheChosenModelingEngineIsSavedInTheConfigIni()
    {
        // DT-121: a escolha do motor voltava ao automático ao abrir o Studio de novo
        Directory.CreateDirectory(_raiz);
        string ini = Path.Combine(_raiz, "config.ini");
        var antes = new Ps1Engine.Core.Common.EngineConfig { BiosPath = "bios/minha.bin" };
        antes.Save(ini);
        string? motorAntes = Ps1Engine.Studio.MainWindow.IaMotorModelagem;
        Ps1Engine.Studio.MainWindow.IaConfigPath = ini;
        try
        {
            Ps1Engine.Studio.MainWindow.GuardarMotorModelagem("sf3d");
            Ps1Engine.Core.Common.EngineConfig lido = Ps1Engine.Core.Common.EngineConfig.Load(ini);
            Assert.Equal("sf3d", lido.IaMotorModelagem);
            Assert.Equal("bios/minha.bin", lido.BiosPath); // as outras preferências ficam
            Assert.Equal(2, Ps1Engine.Studio.MainWindow.IndiceMotorModelagem);
            Assert.Equal("sf3d", Ps1Engine.Studio.MainWindow.IaTools().MotorModelagemForcado);
            // o 3º motor (DT-140), o Hunyuan3D-2mini: só escolhido à mão
            Ps1Engine.Studio.MainWindow.GuardarMotorModelagem("hunyuan");
            Assert.Equal("hunyuan", Ps1Engine.Core.Common.EngineConfig.Load(ini).IaMotorModelagem);
            Assert.Equal(3, Ps1Engine.Studio.MainWindow.IndiceMotorModelagem);
            Assert.Equal("hunyuan", Ps1Engine.Studio.MainWindow.IaTools().MotorModelagem);
            Ps1Engine.Studio.MainWindow.GuardarMotorModelagem(null);
            Assert.Equal("", Ps1Engine.Core.Common.EngineConfig.Load(ini).IaMotorModelagem);
            Assert.Equal(0, Ps1Engine.Studio.MainWindow.IndiceMotorModelagem);
        }
        finally
        {
            Ps1Engine.Studio.MainWindow.IaConfigPath = null;
            Ps1Engine.Studio.MainWindow.IaMotorModelagem = motorAntes;
        }
    }
}
