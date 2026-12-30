using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Sprites;
using Ps1Engine.Core.Textures;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A aba 🎭 Sprites do PS1 (22/10): criar um sprite, desenhar um quadro vazio no editor de pixel art, trazer uma imagem
/// do PC (fundo recortado, pixelada), animar, mudar a ordem, o sprite.json e pôr o sprite numa sala, tudo sem a linha
/// de comando. E o grafo de salas do Studio, que apagava os sprites das salas ao regravar o rooms.json.
/// </summary>
[Collection("Studio")]
public sealed class SpritesAbaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "spritesaba_" + Guid.NewGuid().ToString("N")[..8]);

    public SpritesAbaTests()
    {
        Directory.CreateDirectory(_dir);
        var w = new WorldFile { Rooms = [new WorldRoomDef { Id = 1, Name = "Porão" }, new WorldRoomDef { Id = 2, Name = "Sótão" }] };
        w.Save(WorldFile.PathIn(_dir));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    /// <summary>Uma "arte" 40×40: um quadrado vermelho com um olho branco, num fundo azul liso.</summary>
    private string Arte()
    {
        var px = new RgbaColor[40 * 40];
        for (int y = 0; y < 40; y++)
        {
            for (int x = 0; x < 40; x++)
            {
                bool dentro = x is >= 10 and < 30 && y is >= 8 && y < 36;
                bool olho = x is >= 14 and < 18 && y is >= 12 and < 16;
                px[y * 40 + x] = olho ? new RgbaColor(255, 255, 255) : dentro ? new RgbaColor(200, 30, 30) : new RgbaColor(20, 40, 200);
            }
        }
        string arq = Path.Combine(_dir, "arte.png");
        new ImagemRgba(40, 40, px).GravarPng(arq);
        return arq;
    }

    [AvaloniaFact]
    public void TheSpriteIsMadeInsideTheStudio()
    {
        var vm = new SpritesViewModel(() => _dir);
        vm.Ler();
        Assert.Empty(vm.Sprites);
        vm.NovoNome = "Gato!";
        Assert.False(vm.Novo());                                          // nome inválido
        vm.NovoNome = "gato";
        Assert.True(vm.Novo());
        Assert.Equal("gato", vm.Escolhido);
        Assert.True(File.Exists(Path.Combine(_dir, "assets", "sprites", "gato", SpriteInfo.Arquivo)));

        // um quadro vazio de 16×24 abre no editor de pixel art; desenhar e salvar grava o PNG
        PixelArtViewModel? editor = null;
        vm.PedirPixelArt += e => editor = e;
        vm.Largura = 16;
        vm.Altura = 24;
        vm.QuadroVazioCommand.Execute(null);
        Assert.NotNull(editor);
        Assert.Equal((16, 24, true), (editor!.Arte.Width, editor.Arte.Height, editor.Arte.Sprite));
        Assert.Equal(16 * 24, editor.Arte.Usage()[0]);                    // todo transparente
        editor.Cor = 8;
        editor.Ferramenta = PixelTool.RetanguloCheio;
        editor.Apertar(4, 4, false);
        editor.Soltar(11, 19);
        Assert.True(editor.Salvar());
        Assert.Single(vm.Quadros);
        ImagemRgba q0 = ImagemRgba.Abrir(Path.Combine(_dir, "assets", "sprites", "gato", "quadro_00.png"));
        Assert.Equal((16, 24), (q0.Largura, q0.Altura));
        Assert.Equal(0, q0[0, 0].A);                                       // o canto ficou transparente
        Assert.Equal(255, q0[6, 10].A);                                    // o retângulo pintado
        Assert.Equal(TextureLibrary.Argb(editor.Arte.Palette[8]) & 0xFFFFFF, q0[6, 10].R << 16 | q0[6, 10].G << 8 | q0[6, 10].B);

        // uma imagem do PC: o fundo azul sai e ela vira pixel art de 16×24 em até 15 cores
        vm.Cores = 15;
        vm.AdicionarImagens([Arte()]);
        Assert.Equal(2, vm.Quadros.Count);
        ImagemRgba q1 = ImagemRgba.Abrir(Path.Combine(_dir, "assets", "sprites", "gato", "quadro_01.png"));
        Assert.Equal((16, 24), (q1.Largura, q1.Altura));
        Assert.DoesNotContain(q1.Px, c => c.A > 128 && c.B > 150 && c.R < 60);   // nada do fundo azul
        Assert.Contains(q1.Px, c => c.A > 128 && c.R > 150 && c.G < 80);         // o vermelho ficou
        Assert.True(q1.Px.Where(c => c.A > 128).Select(c => (c.R, c.G, c.B)).Distinct().Count() <= 15);

        // a ordem, a animação de um quadro e tirar um quadro
        vm.QuadroEscolhido = 1;
        vm.QuadroAntesCommand.Execute(null);
        Assert.Equal(0, vm.QuadroEscolhido);
        Assert.Equal(q1.Valores(), ImagemRgba.Abrir(Path.Combine(_dir, "assets", "sprites", "gato", "quadro_00.png")).Valores());
        vm.Animacao = "sobe";
        vm.AnimarCommand.Execute(null);
        Assert.Equal(5, vm.Quadros.Count);                                  // o quadro 0 virou 4 + o outro
        vm.QuadroEscolhido = 4;
        vm.RemoverQuadroCommand.Execute(null);
        Assert.Equal(4, vm.Quadros.Count);
        Assert.Contains("atlas de", vm.Info, StringComparison.Ordinal);
        Assert.Contains("8 bits", vm.Info, StringComparison.Ordinal);       // atlas pequeno: 8 bits no PS1
        vm.PassoPrevia();
        Assert.NotNull(vm.Previa);

        // o sprite.json
        vm.AlturaMetros = 0.6;
        vm.Fps = 6;
        vm.Modo = "esferico";
        vm.SalvarAjustesCommand.Execute(null);
        var avisos = new List<string>();
        SpriteInfo info = SpriteInfo.Ler(Path.Combine(_dir, "assets", "sprites", "gato"), avisos);
        Assert.Empty(avisos);
        Assert.Equal((0.6f, 6, "esferico"), (info.Altura, info.Fps, info.Modo));

        // pôr numa sala (sem a janela: o rooms.json direto) e tirar
        vm.LerSalas();
        Assert.Equal(["Sala 1: Porão", "Sala 2: Sótão"], vm.Salas);
        vm.SalaIndex = 1;
        vm.PosX = 1.5;
        vm.PosZ = -2;
        Assert.True(vm.PorNaSala());
        WorldSpriteDef posto = Assert.Single(WorldFile.Load(WorldFile.PathIn(_dir)).Rooms.Single(r => r.Id == 2).Sprites);
        Assert.Equal("gato", posto.Atlas);
        Assert.Equal((1.5f, 0f, -2f), (posto.Pos[0], posto.Pos[1], posto.Pos[2]));
        Assert.Single(vm.NaSala);
        vm.NaSalaIndex = 0;
        // FR3: a altura, o quadro, o fps e a frente do sprite posto (escolher na lista traz os campos gravados)
        Assert.Equal(1.5, vm.PosX);
        Assert.Equal(-1, vm.SalaFps);
        vm.SalaAltura = 0.8;
        vm.SalaQuadro = 2;
        vm.SalaFps = 0;
        vm.SalaFrente = 90;
        Assert.True(vm.MudarNaSala());
        posto = Assert.Single(WorldFile.Load(WorldFile.PathIn(_dir)).Rooms.Single(r => r.Id == 2).Sprites);
        Assert.Equal((0.8f, 2, 0, 90f), (posto.Altura, posto.Quadro, posto.Fps, posto.Frente));
        Assert.Contains("parado", vm.NaSala[0], StringComparison.Ordinal);
        vm.SalaFps = 99;                                                     // fora do limite: nada muda
        Assert.False(vm.MudarNaSala());
        Assert.Equal(0, WorldFile.Load(WorldFile.PathIn(_dir)).Rooms.Single(r => r.Id == 2).Sprites[0].Fps);
        vm.SalaFps = 0;
        vm.NaSalaIndex = 0;
        vm.TirarDaSalaCommand.Execute(null);
        Assert.Empty(WorldFile.Load(WorldFile.PathIn(_dir)).Rooms.Single(r => r.Id == 2).Sprites);
        // o atlas que o build do PS1 monta com esses quadros
        Assert.True(SpriteAtlas.DaPasta(Path.Combine(_dir, "assets", "sprites", "gato")).Quadros.Count == 4);
    }
}

/// <summary>A aba na janela do PS1: o grafo de salas guarda os sprites das salas e o "pôr na sala" passa por ele.</summary>
[Collection("Studio")]
public sealed class SpritesAbaJanelaTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public SpritesAbaJanelaTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        ProjectContext.SetProject(_project);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_oldCwd);
        try
        {
            CliContractsTests.DeleteTempProject(_project);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [AvaloniaFact]
    public void TheRoomGraphKeepsTheSpritesAndTheTabPlacesThem()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.FindControl<TabItem>("SpritesTab")!.IsSelected = true;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        SpritesViewModel vm = w.SpritesVm!;
        Assert.NotEmpty(vm.Salas);
        // um sprite feito na aba (um quadro tirado de uma imagem) e posto na 1ª sala pelo grafo da janela
        vm.NovoNome = "vela";
        Assert.True(vm.Novo());
        var px = new RgbaColor[12 * 20];
        for (int k = 0; k < px.Length; k++) px[k] = k % 12 is >= 4 and < 8 ? new RgbaColor(240, 220, 120) : new RgbaColor(0, 0, 0, 0);
        string png = Path.Combine(Path.GetTempPath(), "vela_" + Guid.NewGuid().ToString("N")[..6] + ".png");
        new ImagemRgba(12, 20, px).GravarPng(png);
        vm.RecortarFundo = false;
        vm.Largura = 12;
        vm.Altura = 20;
        vm.AdicionarImagens([png]);
        File.Delete(png);
        Assert.Single(vm.Quadros);
        vm.SalaIndex = 0;
        int antes = w.WorldFromGraph().Rooms[0].Sprites.Count;
        vm.PosX = 0.5;
        vm.PosZ = 1;
        Assert.True(vm.PorNaSala());
        Assert.Equal(antes + 1, w.WorldFromGraph().Rooms[0].Sprites.Count);
        Assert.Equal(antes + 1, WorldFile.Load(WorldFile.PathIn(_project)).Rooms[0].Sprites.Count);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "ps1_aba_sprites.png"));
        w.Close();

        // outra janela lê o rooms.json para o grafo e regrava: o sprite fica (antes, o grafo não guardava os sprites e
        // qualquer gravação do grafo os apagava)
        var w2 = new MainWindow { Width = 1600, Height = 900 };
        w2.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        WorldSpriteDef d = w2.WorldFromGraph().Rooms[0].Sprites.Last();
        Assert.Equal("vela", d.Atlas);
        Assert.Equal((0.5f, 0f, 1f), (d.Pos[0], d.Pos[1], d.Pos[2]));
        w2.Close();
    }
}
