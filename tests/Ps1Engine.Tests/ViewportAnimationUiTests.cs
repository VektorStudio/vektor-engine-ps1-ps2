using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Capítulo 5 pela interface: personagem pronto, linha do tempo (clipe, quadro, setas, Espaço), chave com I e
/// Alt+I, desfazer, gravar o personagem no projeto e o passo do F5. Imagens em VP_SHOTS.
/// </summary>
[Collection("Studio")]
public sealed class ViewportAnimationUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public ViewportAnimationUiTests()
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
            // o log do Studio pode ainda estar aberto; a pasta é temporária
        }
    }

    private static (MainWindow W, Viewport3DControl V) Open()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        return (w, v);
    }

    /// <summary>Vista de três quartos de frente para o personagem (ele olha para +Z; a câmera fica em +Z olhando para −Z).</summary>
    private static void LookAtCharacter(Viewport3DControl v)
    {
        v.Camera.Target = new Vector3(0, -0.9f, 0);
        v.Camera.Distance = 4;
        v.Camera.Yaw = 145;
        v.Camera.Pitch = 10;
        v.InvalidateVisual();
    }

    private static void Shot(Window w, string name)
    {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs(); // textos e controles atualizados antes da foto
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "anim_" + name + ".png"));
    }

    private static void Key(Window w, Key k, PhysicalKey pk, RawInputModifiers mods = RawInputModifiers.None) => w.KeyPress(k, mods, pk, null);

    [AvaloniaFact]
    public void AddSoldierTimelinePlayAndStep()
    {
        var (w, v) = Open();
        SceneObject root = w.AddCharacter("Soldado");
        LookAtCharacter(v);
        Assert.True(w.FindControl<Border>("VpTimeline")!.IsVisible);
        var combo = w.FindControl<ComboBox>("VpClipCombo")!;
        Assert.Equal(CharacterPresets.ClipNames, (combo.ItemsSource as IEnumerable<string>)!);
        Shot(w, "soldado_parado");

        combo.SelectedIndex = 1; // andar
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal("andar", w.ActiveClip!.Name);
        v.Focus();
        // → avança um quadro, Shift+→ vai para o fim, Shift+← volta ao início
        Key(w, Avalonia.Input.Key.Right, PhysicalKey.ArrowRight);
        Assert.Equal(1, w.AnimFrame);
        Key(w, Avalonia.Input.Key.Right, PhysicalKey.ArrowRight, RawInputModifiers.Shift);
        Assert.Equal(31, w.AnimFrame);
        Key(w, Avalonia.Input.Key.Left, PhysicalKey.ArrowLeft, RawInputModifiers.Shift);
        Assert.Equal(0, w.AnimFrame);
        // a pose do quadro vai para as peças
        w.SetAnimFrame(16);
        SceneObject thigh = v.Scene.Objects.Single(o => o.Name == "CoxaD");
        Assert.Equal(25f, thigh.RotationDegrees.X, 2); // espelho do quadro 0 (coxa esquerda a 25°)
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(16, w.AnimFrame);
        Assert.Equal(16, w.FindControl<Slider>("VpFrameSlider")!.Value);
        Assert.Contains("quadro 16 de 31", w.FindControl<TextBlock>("VpAnimInfo")!.Text, StringComparison.Ordinal);
        Shot(w, "soldado_andando_q16");
        // Espaço toca e para
        Key(w, Avalonia.Input.Key.Space, PhysicalKey.Space);
        Assert.True(w.AnimPlaying);
        Key(w, Avalonia.Input.Key.Space, PhysicalKey.Space);
        Assert.False(w.AnimPlaying);
        // morrer: última pose
        combo.SelectedIndex = 6;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.SetAnimFrame(44);
        Assert.True(v.Scene.Objects.Single(o => o.Name == "Quadril").Position.Y > -0.2f);
        Shot(w, "soldado_morto");
        w.Close();
    }

    [AvaloniaFact]
    public void InsertKeyWithIAndDeleteWithAltIAndUndo()
    {
        var (w, v) = Open();
        w.AddCharacter("Humano");
        w.SelectClip(0); // parado: chaves em 0 e 30
        w.SetAnimFrame(10);
        SceneObject arm = v.Scene.Objects.Single(o => o.Name == "BraçoD");
        v.Scene.SelectOnly(arm.Id);
        arm.RotationDegrees = new Vector3(-60, 0, 0); // levanta o braço para trás
        v.Focus();
        Key(w, Avalonia.Input.Key.I, PhysicalKey.I);
        Assert.Contains(10, w.ActiveClip!.Tracks["BraçoD"].Select(k => k.Frame));
        Assert.DoesNotContain(10, w.ActiveClip!.Tracks["BraçoE"].Select(k => k.Frame)); // só a peça escolhida
        // a chave vale: no quadro 10 o braço volta para −60 depois de mexer
        w.SetAnimFrame(0);
        w.SetAnimFrame(10);
        Assert.Equal(-60f, v.Scene.Objects.Single(o => o.Name == "BraçoD").RotationDegrees.X, 2);
        Key(w, Avalonia.Input.Key.I, PhysicalKey.I, RawInputModifiers.Alt);
        Assert.DoesNotContain(10, w.ActiveClip!.Tracks["BraçoD"].Select(k => k.Frame));
        Key(w, Avalonia.Input.Key.Z, PhysicalKey.Z, RawInputModifiers.Control); // desfaz o "apagar chave"
        Assert.Contains(10, w.ActiveClip!.Tracks["BraçoD"].Select(k => k.Frame));
        // clipe novo e duração/laço pelos campos
        AnimationClip created = w.NewClip()!;
        Assert.Equal(11, created.Tracks.Count); // as 11 peças do Humano com chave no quadro 0
        w.FindControl<TextBox>("VpClipFrames")!.Text = "12";
        w.FindControl<TextBox>("VpClipName")!.Text = "acenar";
        w.FindControl<CheckBox>("VpClipLoop")!.IsChecked = false;
        Assert.True(w.ApplyClipFields());
        Assert.Equal(("acenar", 12, false), (w.ActiveClip!.Name, w.ActiveClip.FrameCount, w.ActiveClip.Loop));
        w.Close();
    }

    [AvaloniaFact]
    public void EnemyPresetsAndProfilePanel()
    {
        var (w, v) = Open();
        foreach (string preset in CharacterPresets.EnemyNames)
        {
            SceneObject root = w.AddCharacter(preset);
            Assert.Equal(CharacterRole.Inimigo, root.Profile!.Role);
            Assert.Equal(CharacterPresets.ClipNamesOf(preset), (w.FindControl<ComboBox>("VpClipCombo")!.ItemsSource as IEnumerable<string>)!);
        }
        SceneObject dog = v.Scene.Objects.Single(o => o.Name == "Cão monstro");
        v.Scene.SelectOnly(dog.Id);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(w.FindControl<StackPanel>("VpCharPanel")!.IsVisible);
        Assert.Equal("50", w.FindControl<TextBox>("VpProfHealth")!.Text);
        // vida 80 e visão 15 m pelo painel, com desfazer
        w.FindControl<TextBox>("VpProfHealth")!.Text = "80";
        w.FindControl<TextBox>("VpProfSight")!.Text = "15";
        Assert.True(w.ApplyProfileFields());
        Assert.Equal((80, 15f), (v.Scene.Find(dog.Id)!.Profile!.Health, v.Scene.Find(dog.Id)!.Profile!.SightRange));
        Assert.Equal("Perfil do personagem", v.Scene.Undo());
        Assert.Equal(50, v.Scene.Find(dog.Id)!.Profile!.Health);
        // valor fora da faixa é recusado
        w.FindControl<TextBox>("VpProfHealth")!.Text = "0";
        Assert.False(w.ApplyProfileFields());
        // o spawn (item 48d) pelo painel: 3 ao mesmo tempo, 6 no total, perto de 4 m, espera de 1,5 s e "uma vez só"
        Assert.Equal(("1", "1"), (w.FindControl<TextBox>("VpProfSpawnMax")!.Text, w.FindControl<TextBox>("VpProfSpawnTotal")!.Text));
        w.FindControl<TextBox>("VpProfSpawnMax")!.Text = "3";
        w.FindControl<TextBox>("VpProfSpawnTotal")!.Text = "6";
        w.FindControl<TextBox>("VpProfSpawnDist")!.Text = "4";
        w.FindControl<TextBox>("VpProfSpawnWait")!.Text = "1,5";
        w.FindControl<CheckBox>("VpProfSpawnNear")!.IsChecked = true;
        w.FindControl<CheckBox>("VpProfSpawnOnce")!.IsChecked = true;
        Assert.True(w.ApplyProfileFields() || v.Scene.Find(dog.Id)!.Profile!.SpawnOnce); // (as caixas de marcar já aplicam ao mudar)
        CharacterProfile sp = v.Scene.Find(dog.Id)!.Profile!;
        Assert.Equal((3, 6, true, 4f, 1.5f, true), (sp.SpawnMax, sp.SpawnTotal, sp.SpawnNear, sp.SpawnDistance, sp.SpawnCooldown, sp.SpawnOnce));
        // "uma vez só" sem fim é recusado
        w.FindControl<TextBox>("VpProfSpawnTotal")!.Text = "0";
        Assert.False(w.ApplyProfileFields());
        Assert.Equal(6, v.Scene.Find(dog.Id)!.Profile!.SpawnTotal);
        // lado a lado para a foto: cão, pessoa estranha, corvo (no chão, no editor) e aranha
        float x = -2.4f;
        foreach (string preset in CharacterPresets.EnemyNames)
        {
            v.Scene.Objects.Single(o => o.Name == preset).Position = new Vector3(x, 0, 0);
            x += 1.6f;
        }
        v.Scene.SelectOnly(null);
        v.Scene.NotifyChanged();
        v.Camera.Target = new Vector3(0, -0.6f, 0);
        v.Camera.Distance = 6.5f;
        v.Camera.Yaw = 160;
        v.Camera.Pitch = 15;
        Shot(w, "inimigos_prontos");
        w.Close();
    }

    [AvaloniaFact]
    public void SaveCharacterToTheProjectAndF5ResavesIt()
    {
        var (w, v) = Open();
        SceneObject root = w.AddCharacter("Soldado");
        v.Scene.Rename(root.Id, "Jogador"); // o personagem do jogador no jogo
        Assert.True(w.SaveActiveCharacter());
        string file = CharacterBuilder.FileFor(_project, "Jogador");
        Assert.True(File.Exists(file));
        string data = File.ReadAllText(Path.Combine(_project, "src", "characters_data.c"));
        Assert.Contains($"\"Jogador\", 12, {CharacterPresets.ClipNames.Length},", data); // 12 peças, os clipes do Soldado
        // muda a duração do clipe "correr" e aperta o passo do F5: o arquivo do personagem é regravado
        w.SelectClip(2);
        w.FindControl<TextBox>("VpClipFrames")!.Text = "24";
        Assert.True(w.ApplyClipFields());
        Assert.NotNull(w.BuildWorldFromEditors(_project));
        var (saved, _) = CharacterBuilder.Load(file);
        Assert.Equal(24, saved.Clips!.Single(c => c.Name == "correr").FrameCount);
        // o personagem na sala não vira entidade parada no TMD da sala
        Assert.DoesNotContain("QUADRIL", File.ReadAllText(Path.Combine(_project, "src", "world_rooms_data.c")), StringComparison.Ordinal);
        w.Close();
    }
}
