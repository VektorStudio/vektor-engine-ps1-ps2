using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Ps1Engine.Core.Director;
using Ps1Engine.Core.Hud;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Estrutura do jogo (Game Director, submódulo 3): a análise do Core (menu lido do C gerado, sala do Novo jogo, portas,
/// salas sem caminho), o view model sem janela e a tela de verdade — clicar no submódulo, escolher a sala inicial (grava
/// no game_flow.json), mudar a posição, abrir uma sala no Viewport. O jogo de verdade é o gate "estrutura"
/// (MENUTEST e STARTROOMTEST no emulador, com a sala inicial na 2ª sala).
/// </summary>
[Collection("Studio")]
public sealed class GameStructureTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public GameStructureTests()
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

    private static WorldFile World(params (uint Id, string Scene)[] rooms) => new()
    {
        Rooms = [.. rooms.Select(r => new WorldRoomDef { Id = r.Id, Name = "S" + r.Id, Scene = r.Scene })],
    };

    [Fact]
    public void ReadsTheMenuTheGameCompiles()
    {
        List<TitleMenuButton> menu = GameStructure.ReadMenu(_project);
        Assert.Equal(["NOVO JOGO", "CONTINUAR", "OPCOES", "CREDITOS", "SALA DE SOM"], menu.Select(b => b.Label));
        Assert.Equal(
            [TitleMenuActionKind.NewGame, TitleMenuActionKind.LoadGame, TitleMenuActionKind.Options, TitleMenuActionKind.Credits, TitleMenuActionKind.SoundTest],
            menu.Select(b => b.Action));
        // o que o gerador escreve, o leitor lê igual (aspas no nome também)
        string c = TitleMenuCodegen.GenerateCSource([new("O \"FIM\"", TitleMenuActionKind.Exit, 1, 2, 3)], "a", "b", "c", "d");
        Assert.Equal(new TitleMenuButton("O \"FIM\"", TitleMenuActionKind.Exit, 1, 2, 3), Assert.Single(GameStructure.ParseMenu(c)));
    }

    [Fact]
    public void StartRoomIsTheFlowsOrTheFirst()
    {
        WorldFile w = World((1, "a"), (2, "b"));
        Assert.Equal(1u, GameStructure.EffectiveStartRoom(w, new GameFlowDef()));
        Assert.Equal(2u, GameStructure.EffectiveStartRoom(w, new GameFlowDef { StartRoom = 2 }));
        Assert.Equal(1u, GameStructure.EffectiveStartRoom(w, new GameFlowDef { StartRoom = 9 })); // como o StartRoomId do main.c
        Assert.Contains(new GameFlowDef { StartRoom = 9 }.Validate(w), p => p.Contains("sala inicial (9)", StringComparison.Ordinal));
        Assert.DoesNotContain(new GameFlowDef { StartRoom = 2 }.Validate(w), p => p.Contains("sala inicial", StringComparison.Ordinal));
        string c = GameFlowCodegen.Source(new GameFlowDef { StartRoom = 2 });
        Assert.Contains("    2,\n    4095, 0, 10, 10,\n", c, StringComparison.Ordinal); // start_room e, depois, as opções padrão
    }

    [Fact]
    public void FindsBrokenDoorsMissingScenesAndRoomsWithoutAWay()
    {
        File.WriteAllText(Path.Combine(_project, "scenes", "x.json"), "{}");
        WorldFile w = World((1, "scenes/x.json"), (2, "scenes/x.json"), (3, "scenes/x.json"), (4, "scenes/nao_tem.json"));
        w.Portals.Add(new WorldPortalDef { From = 1, To = 2 });
        w.Portals.Add(new WorldPortalDef { From = 2, To = 7 });
        GameStructureReport r = GameStructure.Analyze(_project, w, new GameFlowDef { EndingRoom = 3 },
            [new("JOGAR", TitleMenuActionKind.NewGame, 0, 0, 0), new("CONTINUAR", TitleMenuActionKind.LoadGame, 0, 0, 0)]);
        Assert.Equal(1u, r.StartRoom);
        Assert.Contains(r.Problems, p => p.Contains("sala 7, que não existe", StringComparison.Ordinal));
        Assert.Contains(r.Problems, p => p.Contains("scenes/nao_tem.json não existe", StringComparison.Ordinal));
        Assert.Contains(r.Warnings, p => p.Contains("sala 3 \"S3\"", StringComparison.Ordinal));
        Assert.Contains(r.Warnings, p => p.Contains("o final fica na sala 3", StringComparison.Ordinal));
        Assert.Equal([true, true, false, false], r.Rooms.Select(x => x.Reachable));
        Assert.Equal([2u], r.Rooms[0].DoorsTo);
        Assert.StartsWith("começa na sala 1 \"S1\"", r.Menu[0].Destination, StringComparison.Ordinal);
        Assert.Contains("Sem save, o botão fica apagado", r.Menu[1].Destination, StringComparison.Ordinal);
        // menu sem Novo jogo e projeto sem salas
        GameStructureReport empty = GameStructure.Analyze(_project, new WorldFile(), new GameFlowDef(), [new("SAIR", TitleMenuActionKind.Exit, 0, 0, 0)]);
        Assert.Contains(empty.Problems, p => p.Contains("não tem \"Novo jogo\"", StringComparison.Ordinal));
        Assert.Contains(empty.Problems, p => p.Contains("não tem salas", StringComparison.Ordinal));
    }

    [Fact]
    public void OptionsScreenGoesToTheGame()
    {
        var o = new GameOptionsDef { Show = ["musica", "mira"], Brightness = -2, Music = 7, Sfx = 3, Mono = true, Difficulty = 2, TextSpeed = 3, AutoAim = true };
        Assert.Equal((1 << 1) | (1 << 6), o.ItemBits); // a ordem dos bits é a do options.h (OPT_ITEM_MUSICA, OPT_ITEM_MIRA)
        string c = GameFlowCodegen.Source(new GameFlowDef { OptionsScreen = o });
        Assert.Contains("    66, -2, 7, 3,\n    1, 2, 3, 1,\n    16, 2, 60, 20, 0, 0, 0, 0,\n    1400, 4000,\n    0, 6000, 0, 4000,\n    1, 0, { 0, 0 },\n    0, 25, 30, 30, 15, 0, 0, 0,\n    300, 0,\n};", c, StringComparison.Ordinal); // (Q5: o corpo_some_s 0 entre o pulo e o resto) depois, a textura perto da câmera (normal = 16 px), o tremor (normal = 2, item 52d), o alvo de quadros (60), a demonstração (20 s, item 58) e a arma e a munição (0 = sem a regra, 25/10)
        Assert.Contains("uint16_t opt_items;", GameFlowCodegen.Header, StringComparison.Ordinal);
        Assert.Equal("a tela de Opções: volume da música, mira automática", GameStructure.OptionsDestination(o));
        Assert.Contains("só com \"Voltar\"", GameStructure.OptionsDestination(new GameOptionsDef { Show = [] }), StringComparison.Ordinal);
        Assert.Empty(new GameOptionsDef().Validate());
        Assert.Equal(5, new GameOptionsDef { Show = ["voar"], Brightness = 5, Music = 11, Difficulty = 3, TextSpeed = 4 }.Validate().Count);
        Assert.Contains(new GameFlowDef { OptionsScreen = new GameOptionsDef { Sfx = -1 } }.Validate(null), p => p.Contains("volumes", StringComparison.Ordinal));
        // a ordem dos itens é a mesma do C (options.h)
        string h = File.ReadAllText(Ps1Engine.Core.Build.AtualizarEngine.CaminhoPs1(_project, "include/options.h")); // P07: da engine única
        for (int i = 0; i < GameOptionsDef.Items.Length; i++)
        {
            Assert.Contains($"(1u << {i})", h.Split('\n').Single(l => l.Contains("#define OPT_ITEM_" + GameOptionsDef.Items[i].Id.ToUpperInvariant(), StringComparison.Ordinal)), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void BudgetAddsTheMeasuredTextureCorrectionCost()
    {
        var input = new BudgetInput { ProjectionH = 256 };
        for (int i = 0; i < 100; i++)
        {
            float x = i % 10 - 5, z = 4 + i / 10;
            input.RoomTriangles.Add((new(x, 0, z), new(x, -1, z), new(x + 1, 0, z)));
            input.RoomTriangles.Add((new(x, 0, z), new(x + 1, 0, z), new(x, -1, z)));
            input.RoomTextured.Add(true);
            input.RoomTextured.Add(true);
        }
        int Cpu(int level)
        {
            input.TextureCorrection = level;
            string v = Ps1Budget.Evaluate(input).Single(r => r.Name.StartsWith("Processador", StringComparison.Ordinal)).Value;
            return int.Parse(v[1..v.IndexOf(' ', StringComparison.Ordinal)], System.Globalization.CultureInfo.InvariantCulture);
        }
        int off = Cpu(0), normal = Cpu(1), high = Cpu(2);
        Assert.True(off < normal && normal < high, $"{off} {normal} {high}");
        input.TextureCorrection = 2;
        Assert.Contains("textura perto da câmera", Ps1Budget.Evaluate(input).Single(r => r.Name.StartsWith("Processador", StringComparison.Ordinal)).Value, StringComparison.Ordinal);
    }

    [Fact]
    public void BudgetAddsTheMeasuredBrightnessCost()
    {
        var input = new BudgetInput { ProjectionH = 256 };
        input.RoomTriangles.Add((new(0, 0, 4), new(0, -1, 4), new(1, 0, 4)));
        input.RoomTextured.Add(false);
        int Gpu(bool bright, int w, int h)
        {
            input.Brightness = bright;
            input.ScreenWidth = w;
            input.ScreenHeight = h;
            string v = Ps1Budget.Evaluate(input).Single(r => r.Name.StartsWith("Placa de vídeo", StringComparison.Ordinal)).Value;
            return int.Parse(v[1..v.IndexOf(' ', StringComparison.Ordinal)], System.Globalization.CultureInfo.InvariantCulture);
        }
        Assert.Equal(Ps1Budget.BrightnessLines, Gpu(true, 320, 240) - Gpu(false, 320, 240)); // 26, medido no OPTIONSTEST
        Assert.Equal(52, Gpu(true, 640, 240) - Gpu(false, 640, 240)); // o dobro de pixels
        input.Brightness = true;
        input.ScreenWidth = 320;
        Assert.Contains("+ brilho ~26", Ps1Budget.Evaluate(input).Single(r => r.Name.StartsWith("Placa de vídeo", StringComparison.Ordinal)).Value, StringComparison.Ordinal);
    }

    [Fact]
    public void ViewModelSavesTheStartAndRefusedGoesBack()
    {
        GameFlowDef stored = new();
        WorldFile w = World((1, "a"), (2, "b"));
        var saves = new List<string>();
        var vm = new GameStructureViewModel(() => _project, () => w, () => stored, (next, label) =>
        {
            saves.Add(label);
            if (next.Validate(w).Count > 0) return false;
            stored = next;
            return true;
        });
        vm.Reload();
        Assert.Empty(saves); // mostrar não grava
        Assert.Equal(3, vm.RoomOptions.Count); // "a primeira da lista" + 2 salas
        Assert.Equal(0u, vm.StartRoom!.Id);
        vm.StartRoom = vm.RoomOptions.Single(o => o.Id == 2);
        Assert.Equal(2u, stored.StartRoom);
        Assert.Equal("Novo jogo na sala 2", saves[^1]);
        Assert.Contains("▶ inicial", vm.Rooms.Single(r => r.Id == 2).Badges, StringComparison.Ordinal);
        vm.StartX = 40; // além de 31 m: o roteiro recusa e o campo volta
        Assert.Equal(0f, stored.StartPosition[0]);
        Assert.Equal(0m, vm.StartX);
        vm.StartZ = 3.5m;
        Assert.Equal(3.5f, stored.StartPosition[2]);

        // tela de Opções: tirar um item e mudar um valor inicial gravam no roteiro
        vm.OptionItems.Single(i => i.Id == "brilho").Shown = false;
        Assert.DoesNotContain("brilho", stored.OptionsScreen.Show);
        vm.OptMusic = 6;
        Assert.Equal(6, stored.OptionsScreen.Music);
        vm.OptDifficultyIndex = 2;
        Assert.Equal(2, stored.OptionsScreen.Difficulty);
        Assert.DoesNotContain("brilho", stored.OptionsScreen.Show); // continua fora

        // larguras para o jogador: a do roteiro vem marcada e não muda; marcar 640 grava
        Assert.True(vm.WidthItems.Single(i => i.Id == "320").Shown);
        Assert.False(vm.WidthItems.Single(i => i.Id == "320").Enabled);
        vm.WidthItems.Single(i => i.Id == "640").Shown = true;
        Assert.Equal([640], stored.PlayerScreenWidths);
        Assert.Equal([320, 640], ScreenMode.WidthsOf(stored));
    }

    [AvaloniaFact]
    public void TheTabWorksWithTheRealProject()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var sub = w.FindControl<TabItem>("DirectorAbaEstrutura")!;
        Assert.Equal("🗺 Estrutura do jogo", sub.Header);
        MainWindow.AbrirAba(sub); // Diretor › Game Director › Estrutura (DSU8 b), na tela: as listas criam os controles
        Dispatcher.UIThread.RunJobs();
        Assert.True(sub.IsSelected);
        var panel = w.FindControl<GameStructurePanel>("StructurePanel")!;
        Assert.Same(w.StructureVm, panel.DataContext);
        GameStructureViewModel vm = w.StructureVm!;

        // o projeto de verdade: 4 salas, 5 botões, nada inventado
        Assert.Equal(4, vm.Rooms.Count);
        Assert.Equal(5, vm.Menu.Count);
        Assert.Equal("Continuar", vm.Menu[1].Action);
        var roomList = panel.GetLogicalDescendants().OfType<ItemsControl>().Single(i => i.Name == "RoomList");
        Assert.Equal(4, roomList.ItemCount);

        // escolher a sala inicial na tela grava no game_flow.json
        var box = panel.GetLogicalDescendants().OfType<ComboBox>().Single(c => c.Name == "StartRoomBox");
        box.SelectedItem = vm.RoomOptions.Single(o => o.Id == 3);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3u, GameFlowDef.Load(_project).StartRoom);
        Assert.Equal(3u, (box.SelectedItem as StructureRoomOption)?.Id); // a caixa continua com a sala escolhida
        Assert.Equal(3u, (box.SelectionBoxItem as StructureRoomOption)?.Id); // e mostra ela (não fica em branco)
        Assert.StartsWith("começa na sala 3", vm.Menu[0].Destination, StringComparison.Ordinal);
        var z = panel.GetLogicalDescendants().OfType<NumericUpDown>().Single(n => n.Name == "StartZBox");
        z.Value = 2.5m;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2.5f, GameFlowDef.Load(_project).StartPosition[2]);

        // tela de Opções na aba: desligar a mira automática e mudar o volume da música
        var aimItem = panel.GetLogicalDescendants().OfType<CheckBox>().Single(cb => (cb.Content as string) == "Mira automática");
        aimItem.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain("mira", GameFlowDef.Load(_project).OptionsScreen.Show);
        Assert.DoesNotContain("mira automática", vm.Menu[2].Destination, StringComparison.Ordinal);
        panel.GetLogicalDescendants().OfType<NumericUpDown>().Single(n => n.Name == "OptMusicBox").Value = 4;
        panel.GetLogicalDescendants().OfType<ComboBox>().Single(cb => cb.Name == "OptTextBox").SelectedIndex = 3;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(4, GameFlowDef.Load(_project).OptionsScreen.Music);
        Assert.Equal(3, GameFlowDef.Load(_project).OptionsScreen.TextSpeed);

        // textura perto da câmera na aba: "alta" grava 2 (8 px no C)
        panel.GetLogicalDescendants().OfType<ComboBox>().Distinct().Single(cb => cb.Name == "TextureCorrectionBox").SelectedIndex = 2;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, GameFlowDef.Load(_project).TextureCorrection);
        Assert.Equal(8, GameFlowDef.TextureErrorPx(2));
        Assert.Contains("    8, 2, 30, 20, 0, 0, 0, 0,\n    1400, 4000,\n    0, 6000, 0, 4000,\n    1, 4, { 0, 0 },\n    0, 25, 30, 30, 15, 0, 0, 0,\n    300, 0,\n};", GameFlowCodegen.Source(GameFlowDef.Load(_project)), StringComparison.Ordinal);

        // o tremor da câmera na aba (item 52d): "forte" grava 3, e o C leva o nível (o padrão é o normal, 2)
        panel.GetLogicalDescendants().OfType<ComboBox>().Distinct().Single(cb => cb.Name == "CameraShakeBox").SelectedIndex = 3;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3, GameFlowDef.Load(_project).CameraShake);
        Assert.Contains("    8, 3, 30, 20, 0, 0, 0, 0,\n    1400, 4000,\n    0, 6000, 0, 4000,\n    1, 4, { 0, 0 },\n    0, 25, 30, 30, 15, 0, 0, 0,\n    300, 0,\n};", GameFlowCodegen.Source(GameFlowDef.Load(_project)), StringComparison.Ordinal);
        Assert.Contains("uint8_t shake_level;", GameFlowCodegen.Header, StringComparison.Ordinal);
        GameFlowDef bad = GameFlowDef.Load(_project).Clone();
        bad.CameraShake = 4;
        Assert.Contains(bad.Validate(null), p => p.StartsWith("tremor da câmera", StringComparison.Ordinal));

        // o alvo de quadros por segundo (22/10): o jogo de referência declara 30 (o quadro dele custa ~375 linhas); a aba
        // grava 60 e o C leva o número (o orçamento do robô de QA: 263 ou 526 linhas)
        Assert.Equal(30, GameFlowDef.Load(_project).FramesPerSecond);
        Assert.Equal(1, vm.FpsIndex);
        panel.GetLogicalDescendants().OfType<ComboBox>().Distinct().Single(cb => cb.Name == "FpsBox").SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(60, GameFlowDef.Load(_project).FramesPerSecond);
        Assert.Contains("    8, 3, 60, 20, 0, 0, 0, 0,\n    1400, 4000,\n    0, 6000, 0, 4000,\n    1, 4, { 0, 0 },\n    0, 25, 30, 30, 15, 0, 0, 0,\n    300, 0,\n};", GameFlowCodegen.Source(GameFlowDef.Load(_project)), StringComparison.Ordinal);
        Assert.Contains("uint8_t fps_target;", GameFlowCodegen.Header, StringComparison.Ordinal);
        Assert.Equal((263, 526), (GameFlowDef.LinesBudget(60), GameFlowDef.LinesBudget(30)));
        bad.CameraShake = 2;
        bad.FramesPerSecond = 45;
        Assert.Contains(bad.Validate(null), p => p.StartsWith("quadros por segundo", StringComparison.Ordinal));

        // larguras para o jogador na aba
        var w640 = panel.GetLogicalDescendants().OfType<CheckBox>().Single(cb => (cb.Content as string) == "640x240");
        w640.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([640], GameFlowDef.Load(_project).PlayerScreenWidths);
        Assert.False(panel.GetLogicalDescendants().OfType<CheckBox>().Single(cb => (cb.Content as string) == "320x240").IsEnabled);

        // a barra de vida: um estilo só para o jogo, escolhido aqui (não mais na aba Controles), com a foto do PS1
        Assert.Null(w.FindControl<ComboBox>("CtlHudStyle"));
        Assert.Equal(0, vm.HudStyleIndex);                                 // o hud.json do projeto: ECG
        Assert.NotNull(vm.HudPreview);
        Assert.Contains("o retrato do Rosto fica fora do disco", vm.HudNote, StringComparison.Ordinal);
        panel.GetLogicalDescendants().OfType<ComboBox>().Distinct().Single(cb => cb.Name == "HudStyleBox").SelectedIndex = 2;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(HudStyle.Rosto, HudFile.LoadOrDefaults(_project).Style);
        Assert.Contains("O retrato vai para o disco", vm.HudNote, StringComparison.Ordinal);
        Assert.Equal(192, vm.HudPreview!.PixelSize.Width);                 // a foto do Rosto (192x208), não a do ECG (384x192)
        Assert.Same(vm.HudPreview, panel.GetLogicalDescendants().OfType<Image>().Single(i => i.Name == "HudPreviewImage").Source);
        vm.HudStyleIndex = 0;
        Assert.Equal(HudStyle.Ecg, HudFile.LoadOrDefaults(_project).Style);

        // foto da aba
        MainWindow.AbrirAba(w.FindControl<TabItem>("TabGameDirector"));
        Dispatcher.UIThread.RunJobs();
        string? shots = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(shots ?? Path.GetTempPath(), "estrutura_aba.png"));

        // "Abrir no Viewport" leva para a sala no Viewport 3D
        vm.OpenRoomCommand.Execute(2u);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2u, w.ViewportRoomId);
        Assert.Same(w.FindControl<TabItem>("ViewportTab"), w.AbaAtual); // a Cena (Mundo › Viewport 3D, DSU8)
        Assert.Equal("Sala 2: Corredor", w.FindControl<ComboBox>("VpRoomCombo")!.SelectedItem);

        // o submódulo 2 (Menu) abre o menu do projeto, e não o modelo padrão
        MainWindow.AbrirAba(w.FindControl<TabItem>("DirectorAbaMenu"));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(vm.Menu.Select(m => m.Label), w.MenuLabels);
        w.Close();
    }
}
