using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2.Captura;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// (05/11/2026) As duas webcams do PC com o mesmo que o app do celular: o temporizador de 3, 5, 10 ou 12 s, a parede
/// (branca ou verde) do Modelo 3D exato, a duração do movimento, a voz e a prévia; e o movimento pela webcam na aba
/// 🧱 Modelagem 3D do PS2 vira um clipe do personagem (o .bvh gravado passa pelo retarget). Sem webcam: um executor
/// falso que escreve o que o Python escreveria.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2WebcamPcTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2webcam_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2WebcamPcTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    /// <summary>O executor falso: guarda os argumentos e, no lugar do webcam_bvh.py, copia o .bvh de exemplo para a saída.</summary>
    private sealed class Falso : IIaExecutor
    {
        public List<string> Args { get; } = [];

        public Task<IaExecucao> RodarAsync(string programa, IReadOnlyList<string> argumentos, IReadOnlyDictionary<string, string>? ambiente, TimeSpan limite,
            CancellationToken cancelar, Action<string>? linha = null)
        {
            Args.AddRange(argumentos);
            int i = argumentos.ToList().IndexOf("--saida");
            if (argumentos[0].EndsWith("webcam_bvh.py", StringComparison.Ordinal))
                File.Copy(Path.Combine(Raiz.Repo(), "tools", "captura_webcam", "exemplo_braco.bvh"), argumentos[i + 1], true);
            return Task.FromResult(new IaExecucao(0, "[BVH OK] " + argumentos[i + 1] + ": 31 quadros, 15 juntas", "", false));
        }
    }

    [Fact]
    public void AsOpcoesSaoAsDoCelular()
    {
        Assert.Equal("3,5,10,12", string.Join(",", WebcamOpcoes.Temporizadores));
        Assert.Equal(",branco,verde", string.Join(",", WebcamOpcoes.Fundos));
        Assert.Equal(WebcamOpcoes.Fundos.Length, WebcamOpcoes.FundosNaTela.Length);
        Assert.Equal(Raiz.Repo(), WebcamOpcoes.Repo(_dir)); // de uma pasta qualquer, acha o repositório pela pasta do programa
    }

    [Fact]
    public async Task AWebcamDoModeloLevaAParedeOTemporizadorEALente()
    {
        var x = new Falso();
        var m = new ModeloExato(Raiz.Repo(), x) { WebcamTemporizador = 10, WebcamFundo = "verde", WebcamAbertura = 78, WebcamVoz = false, WebcamPrevia = false };
        if (!File.Exists(m.PythonWebcam)) return; // sem o Python da webcam, o método só avisa (o Ps2ModeloExatoTests confere)
        await m.GravarWebcamAsync(Path.Combine(_dir, "s"), 25, 1.7);
        List<string> a = x.Args;
        Assert.Equal("78", a[a.IndexOf("--abertura") + 1]);
        Assert.Equal("10", a[a.IndexOf("--temporizador") + 1]);
        Assert.Equal("verde", a[a.IndexOf("--fundo") + 1]);
        Assert.Contains("--sem-voz", a);
        Assert.Contains("--sem-previa", a);
        // um valor fora das opções volta ao padrão, e sem parede o --fundo não vai
        x.Args.Clear();
        m.WebcamTemporizador = 7;
        m.WebcamFundo = "azul";
        await m.GravarWebcamAsync(Path.Combine(_dir, "s2"), 25, 1.7);
        Assert.Equal("3", x.Args[x.Args.IndexOf("--temporizador") + 1]);
        Assert.DoesNotContain("--fundo", x.Args);
    }

    /// <summary>(05/11/2026) O rosto e busto: o --alvo, a volta, as pupilas (a escala) e as fotos de cada um; o corpo
    /// inteiro continua sem esses argumentos.</summary>
    [Fact]
    public async Task ORostoEBustoLevaOAlvoAVoltaEAsPupilas()
    {
        var x = new Falso();
        var m = new ModeloExato(Raiz.Repo(), x) { WebcamAlvo = 2, WebcamPupilasCm = 6.1 };
        if (!File.Exists(m.PythonWebcam)) return;
        await m.GravarWebcamAsync(Path.Combine(_dir, "b"), 20, 1.7);
        List<string> a = x.Args;
        Assert.Equal("busto", a[a.IndexOf("--alvo") + 1]);
        Assert.Equal("meia", a[a.IndexOf("--volta") + 1]);
        Assert.Equal("6.1", a[a.IndexOf("--pupilas") + 1]);
        Assert.Equal("60", a[a.IndexOf("--fotos") + 1]);
        x.Args.Clear();
        m.WebcamAlvo = 1;
        m.WebcamPupilasCm = 20; // fora da faixa: presa em 8,5
        await m.GravarWebcamAsync(Path.Combine(_dir, "b2"), 40, 1.7);
        Assert.Equal("inteira", x.Args[x.Args.IndexOf("--volta") + 1]);
        Assert.Equal("8.5", x.Args[x.Args.IndexOf("--pupilas") + 1]);
        Assert.Equal("96", x.Args[x.Args.IndexOf("--fotos") + 1]);
        x.Args.Clear();
        m.WebcamAlvo = 0;
        await m.GravarWebcamAsync(Path.Combine(_dir, "c"), 25, 1.7);
        Assert.DoesNotContain("--alvo", x.Args);
        Assert.Equal(25, WebcamOpcoes.Alvos[0].Segundos);
        Assert.Equal(40, WebcamOpcoes.Alvos[1].Segundos);
        Assert.Equal(20, WebcamOpcoes.Alvos[2].Segundos);
    }

    [Fact]
    public void OMovimentoPelaWebcamTemDuracaoTemporizadorVozEPrevia()
    {
        var w = new WebcamMovimento(Raiz.Repo(), new Falso()) { Segundos = 30, Temporizador = 12, Camera = 1 };
        List<string> a = w.Argumentos("x.bvh");
        Assert.EndsWith(Path.Combine("tools", "captura_webcam", "webcam_bvh.py"), a[0], StringComparison.Ordinal);
        Assert.Equal(["--entrada", "1", "--segundos", "30", "--saida", "x.bvh", "--temporizador", "12"], a.Skip(1).ToList());
        w.Voz = false;
        w.Previa = false;
        w.Temporizador = 4;
        a = w.Argumentos("x.bvh");
        Assert.Equal("3", a[a.IndexOf("--temporizador") + 1]);
        Assert.Contains("--sem-voz", a);
        Assert.Contains("--sem-previa", a);
    }

    [Fact]
    public async Task AWebcamDaModelagemViraUmClipeDoPersonagem()
    {
        File.Copy(Path.Combine(Raiz.Repo(), "tools", "modelos_padrao", "corpo_m_1200.glb"), Path.Combine(_dir, "corpo.glb"));
        var x = new Falso();
        var vm = new Ps2ModelagemViewModel(_dir) { Executor = x, NomeClipe = "acenar", WebcamDuracaoIndex = 2, WebcamTemporizadorIndex = 1 };
        vm.Personagens.Clear();
        vm.Personagens.Add("corpo.glb");
        vm.PersonagemIndex = 0;
        var w = new WebcamMovimento(Raiz.Repo(), x);
        if (!File.Exists(w.Python))
        {
            await vm.GravarWebcamAnimacao();
            Assert.Contains("Falta o Python da captura", vm.Status, StringComparison.Ordinal);
            return;
        }
        await vm.GravarWebcamAnimacao();
        Assert.StartsWith("✔", vm.Status, StringComparison.Ordinal);
        Assert.Equal("20", x.Args[x.Args.IndexOf("--segundos") + 1]); // a duração escolhida: 5, 10, [20], 30, 60
        Assert.Equal("5", x.Args[x.Args.IndexOf("--temporizador") + 1]);
        Assert.True(File.Exists(Path.Combine(_dir, "assets", "captura_webcam", "acenar.bvh"))); // o .bvh fica no projeto
        Assert.Contains(Retarget.Ler(Path.Combine(_dir, "corpo.glb")).Clipes, c => c.Nome == "acenar");
    }
}
