using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Ps1Engine.Studio;
using Ps1Engine.Studio.ViewModels;
using SkiaSharp;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Produção IA: o pós-processamento (64×64 com 16 cores, ícone 32×32, no máximo 120 faces de pé no chão, mono na taxa
/// retrô com VAG), a esteira inteira com o executor falso (arquivos, ficha, erros e a ordem das etapas), a Montagem
/// (textura na biblioteca, objeto com textura) e a aba no Studio.
/// </summary>
[Collection("Studio")]
public sealed class IaProducaoTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public IaProducaoTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        // a cópia leva o que a pessoa já produziu no projeto de verdade: aqui o teste começa sem objetos
        if (Directory.Exists(IaOrquestrador.PastaIa(_project))) Directory.Delete(IaOrquestrador.PastaIa(_project), true);
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        ProjectContext.SetProject(_project);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_oldCwd);
        MainWindow.IaExecutor = new IaExecutorProcesso();
        try
        {
            CliContractsTests.DeleteTempProject(_project);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    private IaOrquestrador Orq(IaExecutorFalso x) => new(_project, IaFerramentas.DoRepositorio(WorldRoomsCodegenTests.RepoRoot()), x);

    [Fact]
    public void PixelateGives64By64WithAtMost16Colors()
    {
        PixelImage t = IaPosProcesso.Pixelate(IaExecutorFalso.Imagem(512, true));
        Assert.Equal((64, 64), (t.Width, t.Height));
        Assert.InRange(t.Colors, 2, 16);
        Assert.InRange(t.Pixels.Select(p => (p.R, p.G, p.B)).Distinct().Count(), 2, 16);
        PixelImage icon = IaPosProcesso.Pixelate(IaExecutorFalso.Imagem(300, false), IaPosProcesso.IconSide);
        Assert.Equal((32, 32), (icon.Width, icon.Height));
        Assert.InRange(icon.Colors, 2, 16);
        // o PNG volta igual (o que a tela mostra é o que vai para o PS1)
        using SKBitmap png = SKBitmap.Decode(IaPosProcesso.ToPng(t));
        Assert.Equal((64, 64), (png.Width, png.Height));
        Assert.Throws<InvalidDataException>(() => IaPosProcesso.Pixelate([1, 2, 3]));
    }

    [Fact]
    public void DenseMeshBecomesAtMost120FacesStandingOnTheFloor()
    {
        SceneMesh m = IaOrquestrador.MalhaDaIa(IaExecutorFalso.MalhaDensa(), "Esfera", 1.2f);
        Assert.InRange(m.Triangles.Count, 12, IaPosProcesso.MaxFaces);
        float minY = m.Positions.Min(p => p.Y), maxY = m.Positions.Max(p => p.Y);
        Assert.Equal(0f, maxY, 3);           // os pés no chão (Y para baixo: o ponto mais baixo é Y = 0)
        Assert.Equal(-1.2f, minY, 2);        // 1,2 m de altura
        Assert.Contains(m.Triangles, t => t.G > 100); // a cor dos vértices chegou às faces
        // o OBJ grava e volta com as mesmas faces
        string obj = Path.Combine(_project, "t.obj");
        File.WriteAllText(obj, IaOrquestrador.Obj(m));
        Assert.Equal(m.Triangles.Count, IaOrquestrador.LerObj(obj, "x").Triangles.Count);
        Assert.Throws<InvalidDataException>(() => IaPosProcesso.LowPoly([], [], null, "vazia"));
    }

    [Fact]
    public void StereoVoiceBecomesMonoRetroVag()
    {
        var (pcm, vag) = IaPosProcesso.RetroAudio(IaExecutorFalso.WavEstereo(24000, 1.0), "FALA1");
        Assert.InRange(pcm.Length, IaPosProcesso.RetroRate - 2, IaPosProcesso.RetroRate + 2); // 1 s mono a 11025 Hz
        Assert.Equal("VAGp"u8.ToArray(), vag[..4]);
        Assert.Equal(IaPosProcesso.RetroRate, (vag[16] << 24) | (vag[17] << 16) | (vag[18] << 8) | vag[19]); // taxa no cabeçalho (big-endian)
        byte[] wav = IaPosProcesso.ToWav(pcm, IaPosProcesso.RetroRate);
        Assert.Equal(1, BitConverter.ToInt16(wav, 22)); // mono
    }

    [Fact]
    public async Task WholePipelineWithFakeAIsAndAssembly()
    {
        var x = new IaExecutorFalso();
        IaOrquestrador orq = Orq(x);
        IaObjeto o = await orq.EsteiraAsync("uma lanterna antiga", 11);
        string dir = orq.PastaDo(o);
        Assert.Equal("lanterna_velha", o.Pasta);
        Assert.Equal(["Ideacao", "Imagens", "Modelagem", "Audio"], o.Etapas);
        foreach (string f in new[] { "objeto.json", "imagem.png", "icone.png", "textura.png", "malha.obj", "fala1.vag", "fala2.vag", "fala1.wav" }) Assert.True(File.Exists(Path.Combine(dir, f)), f);
        Assert.InRange(o.Faces, 12, IaPosProcesso.MaxFaces);
        Assert.Equal(2, o.Falas.Count(f => f.Vag.Length > 0));
        // o pedido de imagem leva o fundo branco (a Modelagem recorta por ele) e a semente
        var sd = x.Chamadas.Where(c => Path.GetFileName(c.Programa).StartsWith("sd", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, sd.Count);
        Assert.Contains("plain white background", sd[0].Args[sd[0].Args.ToList().IndexOf("-p") + 1], StringComparison.Ordinal);
        Assert.Equal("11", sd[0].Args[sd[0].Args.ToList().IndexOf("-s") + 1]);
        // a ficha volta do disco igual
        Assert.Equal(o.Faces, IaObjeto.Load(dir).Faces);
        Assert.Single(orq.Objetos());
        // Montagem: textura de 4 bits 64×64 na biblioteca e o objeto com ela
        SceneObject obj = Assert.Single(orq.Montar(o));
        Assert.Equal(o.Faces, obj.Mesh.Triangles.Count);
        Assert.NotNull(obj.Texture);
        TextureEntry tex = TextureLibrary.Scan(_project).Single(t => t.Name == obj.Texture!.Name);
        Assert.Equal((64, 64, 4), (tex.Width, tex.Height, tex.Bpp));
        Assert.Equal($"IA: {o.Nome}", TexturePacks.Labels(_project)[tex.Name]);
        // de novo: a mesma textura (não cria outra)
        Assert.Equal(obj.Texture!.Name, orq.Montar(IaObjeto.Load(dir))[0].Texture!.Name);
        // outra produção com o mesmo nome vai para outra pasta
        Assert.Equal("lanterna_velha_2", (await orq.IdearAsync("outra lanterna")).Pasta);
    }

    [Fact]
    public async Task ErrorsAreClearAndStagesKeepTheirOrder()
    {
        var x = new IaExecutorFalso { RespostaTexto = "não sei" };
        IaOrquestrador orq = Orq(x);
        var e1 = await Assert.ThrowsAsync<IaException>(() => orq.IdearAsync("um baú"));
        Assert.Contains("ficha", e1.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<IaException>(() => orq.IdearAsync("  "));
        x.RespostaTexto = new IaExecutorFalso().RespostaTexto;
        IaObjeto o = await orq.IdearAsync("um baú");
        var e2 = await Assert.ThrowsAsync<IaException>(() => orq.ModelarAsync(o)); // sem as Imagens
        Assert.Contains("Imagens", e2.Message, StringComparison.Ordinal);
        x.FalharCom = 3;
        var e3 = await Assert.ThrowsAsync<IaException>(() => orq.ImagensAsync(o));
        Assert.Contains("sem memória na placa de vídeo", e3.Message, StringComparison.Ordinal); // o erro da IA chega à pessoa
        Assert.Equal(["Ideacao"], IaObjeto.Load(orq.PastaDo(o)).Etapas); // a ficha não foi estragada
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        x.FalharCom = null;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => orq.ImagensAsync(o, cts.Token));
    }

    [Fact]
    public void LightImageEngineIsUsedWhenItsFilesExist()
    {
        // sem os arquivos do leve: o FLUX, como antes; com o SD 1.5 e o LCM-LoRA na pasta: o leve (abaixo de 4 GB)
        string raiz = Path.Combine(_project, "ia_leve");
        var f = new IaFerramentas(raiz, Path.Combine(raiz, "workers"));
        Assert.Equal("flux", f.MotorImagem);
        foreach (string a in new[] { f.Modelo(IaFerramentas.ModeloImagemLeve), f.Modelo(Path.Combine(IaFerramentas.PastaLora, IaFerramentas.LoraLcm + ".safetensors")) })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(a)!);
            File.WriteAllBytes(a, [0]);
        }
        Assert.Equal("leve", f.MotorImagem);
        Assert.Contains("sd-cli", f.Status().Single(x => x.Etapa == IaEtapa.Imagens).Detalhe, StringComparison.Ordinal); // falta só o programa
        List<string> a2 = IaOrquestrador.SdArgsLeve(f, "a wooden chest", 7, "saida.png");
        Assert.Equal("-m", a2[0]);
        Assert.EndsWith(IaFerramentas.ModeloImagemLeve, a2[1], StringComparison.Ordinal);
        // sem o Q8_0, o oficial (o mesmo caminho)
        File.Delete(f.Modelo(IaFerramentas.ModeloImagemLeve));
        Assert.Equal("flux", f.MotorImagem);
        File.WriteAllBytes(f.Modelo(IaFerramentas.ModeloImagemOficial), [0]);
        Assert.Equal("leve", f.MotorImagem);
        Assert.EndsWith(IaFerramentas.ModeloImagemOficial, IaOrquestrador.SdArgsLeve(f, "x", 1, "o.png")[1], StringComparison.Ordinal);
        Assert.Contains("lcm", a2);
        Assert.Contains("<lora:lcm-lora-sdv1-5:1> a wooden chest", a2);
        Assert.Equal("4", a2[a2.IndexOf("--steps") + 1]);
        Assert.Equal("1.0", a2[a2.IndexOf("--cfg-scale") + 1]);
    }

    [Fact]
    public void ToolsStatusSaysWhatIsMissing()
    {
        var f = new IaFerramentas(Path.Combine(_project, "nao_existe"), Path.Combine(_project, "nao_existe2"));
        List<IaEtapaStatus> s = f.Status();
        Assert.Equal(4, s.Count);
        Assert.All(s, x => Assert.False(x.Pronta));
        Assert.Contains("flux1-schnell", s.Single(x => x.Etapa == IaEtapa.Imagens).Detalhe, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task TheTabRunsThePipelineAndPutsTheObjectInTheScene()
    {
        MainWindow.IaExecutor = new IaExecutorFalso();
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal("🤖 Criar com IA", w.FindControl<TabItem>("IaTab")!.Header); // o nome simples (DSU4, 17/11)
        IaProducaoViewModel vm = w.IaVm!;
        Assert.Equal(4, vm.Etapas.Count);
        vm.Pedido = "uma lanterna antiga";
        await vm.EsteiraCommand.ExecuteAsync(null);
        Assert.StartsWith("✔ Esteira", vm.Status, StringComparison.Ordinal);
        Assert.NotNull(vm.TexturaPath);
        Assert.Contains("faces", vm.ModelagemTexto, StringComparison.Ordinal);
        Assert.Equal(2, vm.Falas.Count(f => f.Wav != null));
        // a pessoa muda uma fala: a voz dela é refeita só na etapa Áudio
        vm.FalasTexto = "Ainda acende.\nOutra fala nova.";
        await vm.AudioCommand.ExecuteAsync(null);
        Assert.Contains(vm.Falas, f => f.Texto == "Outra fala nova." && f.Wav != null);
        int before = w.Scene.Objects.Count;
        await vm.MontarCommand.ExecuteAsync(null);
        Assert.Equal(before + 1, w.Scene.Objects.Count);
        SceneObject added = w.Scene.Objects[^1];
        Assert.Equal("Lanterna Velha", added.Name);
        Assert.NotNull(added.Texture);
        Assert.InRange(added.Mesh.Triangles.Count, 12, IaPosProcesso.MaxFaces);
        MainWindow.AbrirAba(w.FindControl<TabItem>("IaTab"));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "producao_ia_aba.png"));
        w.Close();
    }

    /// <summary>
    /// As IAs de verdade (se instaladas em tools/ia): a esteira inteira para "uma lanterna antiga enferrujada" e os
    /// assets dentro dos limites do PS1. Leva ~1 min (a imagem na placa de vídeo, a malha no processador).
    /// </summary>
    [Fact]
    [Trait("Category", "Integration")]
    public async Task RealAIsProduceAPs1ReadyObject()
    {
        IaFerramentas f = IaFerramentas.DoRepositorio(WorldRoomsCodegenTests.RepoRoot());
        if (!f.Status().All(s => s.Pronta))
        {
            Assert.False(f.Status().All(s => s.Pronta)); // não instaladas aqui: não há o que provar
            return;
        }
        var orq = new IaOrquestrador(_project, f, new IaExecutorProcesso());
        IaObjeto o = await orq.EsteiraAsync("uma lanterna antiga enferrujada", 7);
        string dir = orq.PastaDo(o);
        Assert.InRange(o.Faces, 12, IaPosProcesso.MaxFaces);
        PixelImage t = IaPosProcesso.Pixelate(File.ReadAllBytes(Path.Combine(dir, o.Textura)));
        Assert.InRange(t.Colors, 1, 16);
        Assert.All(o.Falas, fl => Assert.True(File.Exists(Path.Combine(dir, fl.Vag)) && fl.Segundos > 0.3, fl.Id));
        SceneObject obj = orq.Montar(o)[0];
        Assert.Equal(o.Faces, obj.Mesh.Triangles.Count);
        File.WriteAllText(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "producao_ia_real.txt"),
            string.Create(CultureInfo.InvariantCulture, $"{o.Nome}|{o.Faces} faces|{t.Colors} cores|{string.Join(";", o.Falas.Select(x => x.Texto))}|{dir}"));
    }
}
