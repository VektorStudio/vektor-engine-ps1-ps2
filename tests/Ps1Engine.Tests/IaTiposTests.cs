using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Ps1Engine.Studio;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Produção IA, segunda rodada: os tipos (medida, faces, textura e jeito de modelar de cada um), o personagem e o
/// monstro feitos do esqueleto pronto (altura, animações, pintura pela imagem), a textura com pontilhado, o cronômetro
/// (as linhas de progresso e a conta do tempo que falta) e, na aba, ouvir a voz, a prévia 3D e a arma na mão.
/// </summary>
[Collection("Studio")]
public sealed class IaTiposTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;
    private readonly string _tempos;

    public IaTiposTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        if (Directory.Exists(IaOrquestrador.PastaIa(_project))) Directory.Delete(IaOrquestrador.PastaIa(_project), true);
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        ProjectContext.SetProject(_project);
        _tempos = Path.Combine(_project, "tempos_teste.json");
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_oldCwd);
        MainWindow.IaExecutor = new IaExecutorProcesso();
        MainWindow.IaTemposPath = null;
        MainWindow.IaSilencio = false;
        try
        {
            CliContractsTests.DeleteTempProject(_project);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    private IaOrquestrador Orq(IaExecutorFalso x) => new(_project, IaFerramentas.DoRepositorio(WorldRoomsCodegenTests.RepoRoot()), x) { Tempos = new IaTempos(_tempos) };

    private static float Maior(SceneMesh m)
    {
        var (min, max) = m.Bounds();
        Vector3 e = max - min;
        return MathF.Max(e.X, MathF.Max(e.Y, e.Z));
    }

    [Fact]
    public async Task EachTypeHasItsSizeFacesAndTexture()
    {
        var x = new IaExecutorFalso();
        IaOrquestrador orq = Orq(x);
        foreach (IaTipo t in new[] { IaTipo.ItemMinusculo, IaTipo.Arma, IaTipo.Objeto, IaTipo.Porta, IaTipo.Portao })
        {
            IaTipoRegra r = IaTipos.Regra(t);
            IaObjeto o = await orq.IdearAsync("teste " + t, 3, t);
            Assert.Equal(r.Medida, o.AlturaMetros);
            await orq.ImagensAsync(o);
            await orq.ModelarAsync(o);
            SceneObject made = Assert.Single(orq.Montar(o));
            Assert.InRange(made.Mesh.Triangles.Count, 1, r.MaxFaces);
            var (min, max) = made.Mesh.Bounds();
            if (r.PorMaiorLado) Assert.Equal(r.Medida, Maior(made.Mesh), 2);
            else Assert.Equal(r.Medida, max.Y - min.Y, 2);
            Assert.Equal(0f, max.Y, 2); // no chão
            TextureEntry tex = TextureLibrary.Scan(_project).Single(e => e.Name == made.Texture!.Name);
            Assert.Equal((r.TexturaLado, r.TexturaLado, 4), (tex.Width, tex.Height, tex.Bpp));
        }
        // a chave é minúscula e leve; a porta é a pronta (plana) com a textura de 128
        Assert.True(IaTipos.Regra(IaTipo.ItemMinusculo).Medida < 0.1f && IaTipos.Regra(IaTipo.ItemMinusculo).MaxFaces <= 40);
        // o pedido de imagem leva a dica do tipo
        Assert.Contains(x.Chamadas, c => c.Args.Any(a => a.Contains("single weapon, side view", StringComparison.Ordinal)));
        // a IA de modelagem roda para chave, arma, objeto e portão; a porta é a pronta
        Assert.Equal(4, x.Chamadas.Count(c => c.Args.Count > 0 && Path.GetFileName(c.Args[0]) == "triposr_malha.py"));
    }

    [Fact]
    public async Task TheOptionOf128PxMakesTheTextureOf128WithTheSame16Colors()
    {
        var x = new IaExecutorFalso();
        IaOrquestrador orq = Orq(x);
        IaObjeto o = await orq.IdearAsync("um armário grande", 3, IaTipo.Objeto);
        o.Textura128 = true;
        o.Save(orq.PastaDo(o));
        Assert.Equal(128, orq.RegraDe(o).TexturaLado);
        await orq.ImagensAsync(o);
        await orq.ModelarAsync(o);
        SceneObject made = Assert.Single(orq.Montar(o));
        TextureEntry tex = TextureLibrary.Scan(_project).Single(e => e.Name == made.Texture!.Name);
        Assert.Equal((128, 128, 4), (tex.Width, tex.Height, tex.Bpp));
        // sem a opção, o lado do tipo (64); a ficha guarda a escolha
        Assert.True(IaObjeto.Load(orq.PastaDo(o)).Textura128);
        o.Textura128 = false;
        Assert.Equal(IaTipos.Regra(IaTipo.Objeto).TexturaLado, orq.RegraDe(o).TexturaLado);
    }

    [Fact]
    public async Task CharacterAndMonsterComeFromTheRigWithAnimationsHeightAndColors()
    {
        var x = new IaExecutorFalso();
        IaOrquestrador orq = Orq(x);
        IaObjeto o = await orq.IdearAsync("um policial", 5, IaTipo.Personagem);
        o.AlturaMetros = 1.6f;
        o.Save(orq.PastaDo(o));
        await orq.ImagensAsync(o);
        await orq.ModelarAsync(o);
        Assert.Equal("Humano", o.Esqueleto);
        Assert.DoesNotContain(x.Chamadas, c => c.Args.Count > 0 && Path.GetFileName(c.Args[0]) == "triposr_malha.py"); // sem IA de malha
        List<SceneObject> objs = orq.Montar(o);
        Assert.True(objs.Count > 5);
        Assert.Equal(o.Nome, objs[0].Name);
        Assert.Equal(1.6f, IaPersonagem.Altura(objs), 2);
        Assert.Contains(objs[0].Clips!, c => c.Name == CharacterPresets.JumpClip);
        Assert.Equal(CharacterPresets.ClipNames, objs[0].Clips!.Select(c => c.Name));
        // as chaves das animações foram junto para a nova altura: o quadril no "parado" fica na mesma proporção
        Keyframe hip = objs[0].Clips![0].Tracks["Quadril"][0];
        Assert.Equal(-0.95f * 1.6f / IaPersonagem.Altura(CharacterPresets.Create("Humano", Vector3.Zero)), hip.Position.Y, 2);
        // pintado pela imagem: alguma peça mudou de cor em relação ao pronto
        List<SceneObject> plain = CharacterPresets.Create("Humano", Vector3.Zero);
        Assert.Contains(objs.Skip(1), p => p.Mesh.Triangles.Count > 0 &&
            !p.Mesh.Triangles[0].Equals(plain.First(q => q.Name == p.Name).Mesh.Triangles[0]));
        // monstro: o corpo escolhido (aranha), com o perfil de inimigo
        IaObjeto m = await orq.IdearAsync("aranha podre", 6, IaTipo.Monstro);
        m.Esqueleto = "Aranha gigante";
        m.Save(orq.PastaDo(m));
        await orq.ImagensAsync(m);
        await orq.ModelarAsync(m);
        List<SceneObject> spider = orq.Montar(m);
        Assert.Equal(Core.Scene.CharacterRole.Inimigo, spider[0].Profile!.Role);
        Assert.Contains(spider[0].Clips!, c => c.Name == "atacar");
    }

    [Fact]
    public void DitherAndWeaponInHand()
    {
        byte[] img = IaExecutorFalso.Imagem(256, true);
        PixelImage plain = IaPosProcesso.Pixelate(img, 64, 16, dither: false), dith = IaPosProcesso.Pixelate(img, 64, 16, dither: true);
        Assert.InRange(dith.Colors, 2, 16);
        Assert.NotEqual(plain.Pixels, dith.Pixels);
        // a arma deitada (maior lado em X) fica de pé ao longo de +Y, com o cabo na mão (Y ≈ 0)
        var gun = new SceneMesh();
        gun.Positions.AddRange([new(0, 0, 0), new(0.5f, 0, 0), new(0, 0.1f, 0), new(0.5f, 0.1f, 0.05f)]);
        gun.Triangles.Add(new MeshTriangle(0, 1, 2, 9, 9, 9));
        gun.Triangles.Add(new MeshTriangle(1, 3, 2, 9, 9, 9));
        SceneMesh hand = IaPersonagem.ArmaNaMao(gun);
        var (min, max) = hand.Bounds();
        Assert.Equal(0.5f, max.Y - min.Y, 3);
        Assert.Equal(-0.03f, min.Y, 3);
    }

    [Fact]
    public void TimerReadsProgressAndEstimates()
    {
        Assert.Equal((0.25 + 0.65 * 2 / 4, "passo 2/4"), IaTempos.LerLinha("  |=========>    | 2/4 - 3.10s/it")!.Value);
        Assert.Equal((0.35, "modelo carregado"), IaTempos.LerLinha("PROGRESSO 0.35 modelo carregado")!.Value);
        // as barras de carga do modelo (MB/s) só trocam o texto: não mexem na fração
        Assert.Equal(((double?)null, "carregando o modelo"), IaTempos.LerLinha(" |#########          | 180/219 - 397.02MB/s")!.Value);
        Assert.Null(IaTempos.LerLinha("carregando tensores"));
        // 25% feito em 10 s: 75% da conta pela média (60 − 10 = 50) + 25% pelo progresso (10 ÷ 0,25 − 10 = 30) = 45, + 20 s das próximas
        Assert.Equal(65, IaTempos.Restante(60, 10, 0.25, 20), 3);
        // perto do fim, vale o progresso: 90% em 54 s → faltam 6 s
        Assert.Equal(0.1 * 6 + 0.9 * 6, IaTempos.Restante(60, 54, 0.9, 0), 3);
        // sem progresso: o esperado menos o que passou (nunca zero antes de acabar)
        Assert.Equal(45, IaTempos.Restante(60, 15, 0, 0), 3);
        Assert.Equal(6, IaTempos.Restante(60, 90, 0, 0), 3);
        Assert.Equal("1 min 05 s", IaTempos.Texto(64.2));
        // aprende com esta máquina e guarda
        var t = new IaTempos(_tempos);
        Assert.Equal(60, t.Esperado(IaEtapa.Imagens));
        t.Registrar(IaEtapa.Imagens, 30);
        t.Registrar(IaEtapa.Audio, 9, unidades: 3);
        var again = new IaTempos(_tempos);
        Assert.Equal(30, again.Esperado(IaEtapa.Imagens));
        Assert.Equal(3, again.Esperado(IaEtapa.Audio));
    }

    /// <summary>
    /// As IAs de verdade (se instaladas): uma chave (item minúsculo: ~8 cm, até 40 faces, textura 32×32) e um personagem
    /// (o esqueleto do Humano a 1,7 m, pintado pela imagem do FLUX), e o cronômetro aprendendo os tempos desta máquina.
    /// </summary>
    [AvaloniaFact]
    [Trait("Category", "Integration")]
    public async Task RealAIsMakeAKeyAndACharacter()
    {
        IaFerramentas f = IaFerramentas.DoRepositorio(WorldRoomsCodegenTests.RepoRoot());
        if (!f.Status().All(s => s.Pronta))
        {
            Assert.False(f.Status().All(s => s.Pronta)); // não instaladas aqui: não há o que provar
            return;
        }
        MainWindow.IaExecutor = new IaExecutorProcesso();
        MainWindow.IaTemposPath = _tempos;
        var w = new MainWindow { Width = 1600, Height = 1000 };
        w.Show();
        IaProducaoViewModel vm = w.IaVm!;
        var crono = new List<string>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.Cronometro) && vm.Cronometro.Length > 0) crono.Add(vm.Cronometro);
        };
        async Task Run(Task t)
        {
            while (!t.IsCompleted)
            {
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                await Task.Delay(50);
            }
            await t;
        }
        vm.TipoIndex = (int)IaTipo.ItemMinusculo;
        vm.Pedido = "uma chave antiga de ferro";
        await Run(vm.EsteiraCommand.ExecuteAsync(null));
        Assert.StartsWith("✔ Esteira", vm.Status, StringComparison.Ordinal);
        IaObjeto key = vm.Atual!;
        Assert.InRange(key.Faces, 4, 40);
        SceneObject keyObj = new IaOrquestrador(_project, f, new IaExecutorProcesso()).Montar(key)[0];
        Assert.Equal(0.08f, Maior(keyObj.Mesh), 2);
        Assert.Contains(crono, c => c.Contains("passo", StringComparison.Ordinal));

        vm.TipoIndex = (int)IaTipo.Personagem;
        vm.Medida = "1.7";
        vm.Pedido = "um policial de uniforme azul";
        await Run(vm.EsteiraCommand.ExecuteAsync(null));
        Assert.StartsWith("✔ Esteira", vm.Status, StringComparison.Ordinal);
        List<SceneObject> cop = new IaOrquestrador(_project, f, new IaExecutorProcesso()).Montar(vm.Atual!);
        Assert.Equal(1.7f, IaPersonagem.Altura(cop), 2);
        Assert.Contains(cop[0].Clips!, c => c.Name == CharacterPresets.JumpClip);
        // o cronômetro já sabe quanto as imagens levam nesta máquina
        Assert.NotEqual(60, new IaTempos(_tempos).Esperado(IaEtapa.Imagens));
        vm.AnimacaoIndex = vm.Animacoes.IndexOf("andar");
        vm.AvancarAnimacao(0.3);
        MainWindow.AbrirAba(w.FindControl<TabItem>("IaTab"));
        w.FindControl<IaProducaoPanel>("IaPanelView")!.FindControl<TabControl>("EtapasTabs")!.SelectedIndex = 2;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        string shots = Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath();
        w.CaptureRenderedFrame()?.Save(Path.Combine(shots, "producao_ia_personagem_real.png"));
        File.WriteAllText(Path.Combine(shots, "producao_ia_tipos_real.txt"),
            $"chave: {key.Nome} {key.Faces} faces | personagem: {vm.Atual!.Nome} {vm.Atual.Faces} faces | {string.Join(" / ", crono.Where((_, i) => i % 15 == 0).Take(12))}");
        w.Close();
    }

    [AvaloniaFact]
    public async Task TabPlaysVoiceShowsThePreviewAnimatesAndPutsTheWeaponInTheHand()
    {
        MainWindow.IaExecutor = new IaExecutorFalso();
        MainWindow.IaTemposPath = _tempos;
        MainWindow.IaSilencio = true;
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        IaProducaoViewModel vm = w.IaVm!;
        var crono = new List<string>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.Cronometro) && vm.Cronometro.Length > 0) crono.Add(vm.Cronometro);
        };

        // personagem: a esteira inteira, o cronômetro andando, a prévia com as animações
        vm.TipoIndex = (int)IaTipo.Personagem;
        Assert.True(vm.EhPersonagem);
        vm.Medida = "1.9";
        vm.Pedido = "um soldado";
        await vm.EsteiraCommand.ExecuteAsync(null);
        Assert.StartsWith("✔ Esteira", vm.Status, StringComparison.Ordinal);
        Assert.Contains(crono, c => c.Contains("Imagens", StringComparison.Ordinal) && c.Contains("passo", StringComparison.Ordinal));
        Assert.Contains(crono, c => c.StartsWith("⏱ Faltam", StringComparison.Ordinal));
        Assert.Equal(1.9f, vm.Atual!.AlturaMetros, 3);
        IaProducaoPanel panel = w.FindControl<IaProducaoPanel>("IaPanelView")!;
        Assert.True(panel.Previa!.Scene.Objects.Count > 5);
        Assert.Contains(CharacterPresets.JumpClip, vm.Animacoes);
        vm.AnimacaoIndex = vm.Animacoes.IndexOf("andar");
        SceneObject leg = panel.Previa.Scene.Objects.First(o => o.Name == "CoxaE");
        Vector3 before = leg.RotationDegrees;
        vm.AvancarAnimacao(0.25);
        Assert.NotEqual(before, leg.RotationDegrees);

        // ouvir a voz
        IaFalaItem fala = vm.Falas.First(f => f.Wav != null);
        vm.TocarCommand.Execute(fala);
        Assert.Equal(fala.Wav, MainWindow.IaUltimoSom);

        // o personagem na cena, e uma arma na mão dele
        await vm.MontarCommand.ExecuteAsync(null);
        SceneObject root = w.Scene.Objects.First(o => o.Clips != null && o.Name == vm.Atual!.Nome);
        vm.TipoIndex = (int)IaTipo.Arma;
        Assert.True(vm.EhArma);
        vm.Pedido = "uma pistola velha";
        await vm.EsteiraCommand.ExecuteAsync(null);
        w.Scene.SelectOnly(root.Id);
        int pieces = CharacterRig.Parts(w.Scene, root).Count;
        await vm.PorNaMaoCommand.ExecuteAsync(null);
        Assert.Contains(vm.Log, l => l.StartsWith('✔') && l.Contains("mão", StringComparison.Ordinal));
        Assert.Equal(pieces + 1, CharacterRig.Parts(w.Scene, root).Count); // o Humano ganhou a peça "Arma" no antebraço
        Assert.Contains(CharacterRig.Parts(w.Scene, root), p => p.Name == "Arma");

        MainWindow.AbrirAba(w.FindControl<TabItem>("IaTab"));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "producao_ia_tipos.png"));
        w.Close();
    }
}
