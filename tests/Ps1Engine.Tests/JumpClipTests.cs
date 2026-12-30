using System.Numerics;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A animação "pular": nos personagens prontos (o jogador e os inimigos que andam; o corvo voa e não tem), o
/// reconhecimento de qual personagem pronto um personagem é, e o "↻ Animações do modelo" (Studio e ps1cli) que
/// acrescenta só o que falta sem mexer nos clipes que já existem.
/// </summary>
[Collection("Studio")]
public sealed class JumpClipTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public JumpClipTests()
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

    [Theory]
    [InlineData("Soldado", true)]
    [InlineData("Humano", true)]
    [InlineData("Cão monstro", true)]
    [InlineData("Pessoa estranha", true)]
    [InlineData("Aranha gigante", true)]
    [InlineData("Corvo", false)]
    public void PresetsHaveTheJumpClipExceptTheFlyer(string preset, bool hasJump)
    {
        List<SceneObject> objs = CharacterPresets.Create(preset, Vector3.Zero);
        AnimationClip? jump = objs[0].Clips!.FirstOrDefault(c => c.Name == CharacterPresets.JumpClip);
        Assert.Equal(hasJump, jump != null);
        if (jump == null) return;
        Assert.False(jump.Loop);                       // não repete: segura a última pose se ficar mais tempo no ar
        Assert.InRange(jump.FrameCount, 10, 24);       // ~0,6 s no ar (a 30 quadros por segundo)
        // a pose muda de verdade ao longo do clipe (não é o "parado" repetido)
        var parts = CharacterRig.Parts(objs, objs[0]).Where(p => p != objs[0] && jump.Tracks.ContainsKey(p.Name)).ToList();
        Assert.Contains(parts, p => jump.Tracks[p.Name].Select(k => k.RotationDegrees).Distinct().Count() > 1);
        // e o personagem pronto se reconhece (o Humano e a Pessoa estranha têm as mesmas peças: o papel separa)
        Assert.Equal(preset, CharacterPresets.PresetOf(objs, objs[0]));
    }

    [Fact]
    public void MissingClipsAreAddedAndEditedOnesAreKept()
    {
        List<SceneObject> objs = CharacterPresets.Create("Cão monstro", Vector3.Zero);
        SceneObject root = objs[0];
        // um personagem antigo: sem o "pular" e com o "andar" editado (mais lento)
        AnimationClip walk = root.Clips!.First(c => c.Name == "andar");
        var slowWalk = new AnimationClip("andar", walk.FrameCount * 2, walk.Loop, walk.Tracks);
        root.Clips = [.. root.Clips!.Where(c => c.Name != CharacterPresets.JumpClip).Select(c => c.Name == "andar" ? slowWalk : c)];
        var (clips, added) = CharacterPresets.WithMissingClips(objs, root);
        Assert.Equal([CharacterPresets.JumpClip], added);
        Assert.Same(slowWalk, clips.First(c => c.Name == "andar"));
        // nada mais a acrescentar
        root.Clips = clips;
        Assert.Empty(CharacterPresets.WithMissingClips(objs, root).Added);
        // feito à mão (peças trocadas): não é de nenhum modelo, nada muda
        objs[1].Name = "Peça nova";
        Assert.Null(CharacterPresets.PresetOf(objs, root));
        Assert.Empty(CharacterPresets.WithMissingClips(objs, root).Added);
    }

    [Fact]
    public void ProjectFilesGetTheJumpClipOnce()
    {
        // tira o "pular" do jogador da cópia do projeto (como um projeto feito antes dele) e atualiza
        string path = CharacterBuilder.FileFor(_project, "Jogador");
        var (root, objs) = CharacterBuilder.Load(path);
        root.Clips = [.. root.Clips!.Where(c => c.Name != CharacterPresets.JumpClip)];
        SceneFile.SaveObjects(objs, path);
        var report = CharacterPresets.UpdateProjectFiles(_project);
        Assert.Contains(report, r => r.Character == "Jogador" && r.Added.SequenceEqual([CharacterPresets.JumpClip]));
        Assert.Contains(CharacterBuilder.Load(path).Root.Clips!, c => c.Name == CharacterPresets.JumpClip);
        Assert.Empty(CharacterPresets.UpdateProjectFiles(_project)); // a 2ª vez não muda nada
        // e o clipe vai para o jogo (o characters_data.c traz o nome)
        Assert.True(CharacterBuilder.Build(_project).Problems.Count == 0);
        Assert.Contains("\"pular\"", File.ReadAllText(Path.Combine(_project, "src", "characters_data.c")), StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void StudioButtonAddsTheJumpClipWithUndo()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        SceneObject root = w.AddCharacter("Soldado");
        w.Scene.SetClips(root.Id, [.. root.Clips!.Where(c => c.Name != CharacterPresets.JumpClip)], "teste: personagem antigo");
        Assert.Equal([CharacterPresets.JumpClip], w.UpdatePresetClips());
        Assert.Contains(w.Scene.Find(root.Id)!.Clips!, c => c.Name == CharacterPresets.JumpClip);
        Assert.Empty(w.UpdatePresetClips());
        w.Scene.Undo();
        Assert.DoesNotContain(w.Scene.Find(root.Id)!.Clips!, c => c.Name == CharacterPresets.JumpClip);
        w.Close();
    }
}
