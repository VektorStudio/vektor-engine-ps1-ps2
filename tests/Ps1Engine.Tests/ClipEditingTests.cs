using System.Numerics;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A folha de chaves (item 6 das ferramentas estilo Blender): a suavização de cada trecho com os valores da conta
/// (smoothstep, quadrática de entrada e de saída, degrau), mover/apagar/copiar/colar várias chaves, o ciclo espelhado
/// do andar e a suavização gravada e lida no .ps1char.json (os arquivos antigos, sem ela, abrem como linear).
/// </summary>
public sealed class ClipEditingTests
{
    private static Keyframe K(int f, float x, KeyEase e = KeyEase.Linear) => new(f, new Vector3(x, 0, 0), Vector3.Zero, e);

    private static AnimationClip Clip(KeyEase ease, bool loop = false) =>
        new("t", 11, loop, new Dictionary<string, IReadOnlyList<Keyframe>> { ["A"] = [K(0, 0, ease), K(10, 10)] });

    [Theory]
    [InlineData(KeyEase.Linear, 5f, 5f)]
    [InlineData(KeyEase.Linear, 2.5f, 2.5f)]
    [InlineData(KeyEase.Suave, 2.5f, 1.5625f)] // 3t² − 2t³ com t = 0,25
    [InlineData(KeyEase.Suave, 5f, 5f)]
    [InlineData(KeyEase.Entrada, 5f, 2.5f)] // t²
    [InlineData(KeyEase.Saida, 5f, 7.5f)] // 1 − (1 − t)²
    [InlineData(KeyEase.Constante, 9.9f, 0f)] // segura até a próxima chave
    [InlineData(KeyEase.Constante, 10f, 10f)]
    public void ASuavizacaoMudaOMeioDoTrecho(KeyEase ease, float frame, float esperado)
    {
        Assert.Equal(esperado, Clip(ease).Sample("A", frame)!.Value.Position.X, 4);
    }

    [Fact]
    public void ASuavizacaoValeDoTrechoQueComecaNaChave()
    {
        // a chave 10 é Constante, mas é a última: o trecho 0→10 é da chave 0 (linear)
        var c = new AnimationClip("t", 11, false, new Dictionary<string, IReadOnlyList<Keyframe>> { ["A"] = [K(0, 0), K(10, 10, KeyEase.Constante)] });
        Assert.Equal(5f, c.Sample("A", 5)!.Value.Position.X, 4);
        // no laço, o trecho da última chave até a primeira (que volta no quadro 11) usa a suavização da última
        var l = new AnimationClip("t", 12, true, new Dictionary<string, IReadOnlyList<Keyframe>> { ["A"] = [K(0, 0), K(10, 10, KeyEase.Constante)] });
        Assert.Equal(10f, l.Sample("A", 11)!.Value.Position.X, 4);
    }

    private static AnimationClip TresChaves() => new("t", 20, false, new Dictionary<string, IReadOnlyList<Keyframe>>
    {
        ["A"] = [K(0, 0), K(5, 5), K(10, 10)],
        ["B"] = [K(5, 50)],
    });

    [Fact]
    public void MoverLevaAsEscolhidasESubstituiAQueEstavaNoLugar()
    {
        var (c, movidas) = ClipEditing.Move(TresChaves(), [new KeyRef("A", 5), new KeyRef("B", 5)], 5);
        Assert.Equal([0, 10], c.Tracks["A"].Select(k => k.Frame));
        Assert.Equal(5f, c.Tracks["A"].Single(k => k.Frame == 10).Position.X); // a de 5 caiu em cima da de 10 e ficou
        Assert.Equal([10], c.Tracks["B"].Select(k => k.Frame));
        Assert.Equal([new KeyRef("A", 10), new KeyRef("B", 10)], movidas.OrderBy(k => k.Part));
        // não passa do fim nem do começo: o movimento é limitado
        var (c2, _) = ClipEditing.Move(TresChaves(), [new KeyRef("A", 10)], 50);
        Assert.Equal([0, 5, 19], c2.Tracks["A"].Select(k => k.Frame));
        var (c3, _) = ClipEditing.Move(TresChaves(), [new KeyRef("A", 5), new KeyRef("A", 10)], -50);
        Assert.Equal([0, 5], c3.Tracks["A"].Select(k => k.Frame)); // limitado a −5: a de 5 foi para 0 (substituiu) e a de 10 para 5
        Assert.Equal(5f, c3.Tracks["A"][0].Position.X);
    }

    [Fact]
    public void ApagarCopiarEColar()
    {
        AnimationClip c = ClipEditing.Delete(TresChaves(), [new KeyRef("A", 5), new KeyRef("B", 5), new KeyRef("Z", 3)]);
        Assert.Equal([0, 10], c.Tracks["A"].Select(k => k.Frame));
        Assert.False(c.Tracks.ContainsKey("B")); // ficou sem chave: sai do clipe

        List<CopiedKey> copia = ClipEditing.Copy(TresChaves(), [new KeyRef("A", 5), new KeyRef("A", 10), new KeyRef("B", 5)]);
        Assert.Equal(3, copia.Count);
        Assert.Equal([0, 0, 5], copia.Select(k => k.Offset).OrderBy(o => o));
        var (colado, coladas) = ClipEditing.Paste(TresChaves(), copia, 12);
        Assert.Equal([0, 5, 10, 12, 17], colado.Tracks["A"].Select(k => k.Frame));
        Assert.Equal(10f, colado.Tracks["A"].Single(k => k.Frame == 17).Position.X);
        Assert.Equal(3, coladas.Count);
        var (fim, fora) = ClipEditing.Paste(TresChaves(), copia, 16); // a de +5 cairia no 21: fica de fora
        Assert.Equal(2, fora.Count);
        Assert.DoesNotContain(fim.Tracks["A"], k => k.Frame > 19);
    }

    [Fact]
    public void SuavizacaoNasEscolhidas()
    {
        AnimationClip c = ClipEditing.SetEase(TresChaves(), [new KeyRef("A", 0), new KeyRef("B", 5)], KeyEase.Suave);
        Assert.Equal([KeyEase.Suave, KeyEase.Linear, KeyEase.Linear], c.Tracks["A"].Select(k => k.Ease));
        Assert.Equal(KeyEase.Suave, c.Tracks["B"][0].Ease);
    }

    [Fact]
    public void CicloEspelhadoPoeAMetadeDoOutroLado()
    {
        var andar = new AnimationClip("andar", 20, false, new Dictionary<string, IReadOnlyList<Keyframe>>
        {
            ["CoxaE"] = [new(0, new Vector3(-0.1f, 0.07f, 0), new Vector3(30, 0, 0), KeyEase.Suave), new(15, Vector3.Zero, Vector3.Zero)],
            ["CoxaD"] = [new(0, new Vector3(0.1f, 0.07f, 0), new Vector3(-30, 0, 0))],
            ["Quadril"] = [new(0, new Vector3(0.05f, -0.95f, 0), new Vector3(0, 10, 4))],
        });
        AnimationClip c = ClipEditing.MirrorCycle(andar);
        Assert.True(c.Loop);
        Keyframe d10 = c.Tracks["CoxaD"].Single(k => k.Frame == 10), e10 = c.Tracks["CoxaE"].Single(k => k.Frame == 10);
        Assert.Equal(new Vector3(30, 0, 0), d10.RotationDegrees); // a pose da esquerda no quadro 0 é a da direita no meio
        Assert.Equal(0.1f, d10.Position.X, 5);
        Assert.Equal(KeyEase.Suave, d10.Ease);
        Assert.Equal(new Vector3(-30, 0, 0), e10.RotationDegrees);
        Keyframe q10 = c.Tracks["Quadril"].Single(k => k.Frame == 10);
        Assert.Equal(-0.05f, q10.Position.X, 5);
        Assert.Equal(new Vector3(0, 350, 356), q10.RotationDegrees);
        Assert.DoesNotContain(c.Tracks["CoxaE"], k => k.Frame == 15); // a segunda metade de antes saiu
        Assert.Throws<ArgumentException>(() => ClipEditing.MirrorCycle(new AnimationClip("impar", 21, true)));
    }

    [Fact]
    public void ASuavizacaoVaiEVoltaNoArquivo()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clip_ease_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var doc = new SceneDocument();
            List<SceneObject> objs = doc.AddGroup(CharacterPresets.Create("Humano", Vector3.Zero), "t");
            SceneObject root = objs[0];
            AnimationClip clip = root.Clips![0];
            string peca = clip.Tracks.Keys.First();
            int quadro = clip.Tracks[peca][0].Frame;
            root.Clips = [ClipEditing.SetEase(clip, [new KeyRef(peca, quadro)], KeyEase.Saida), .. root.Clips.Skip(1)];
            string f = Path.Combine(dir, "h.ps1char.json");
            SceneFile.SaveObjects(objs, f);
            Assert.Contains("\"eases\"", File.ReadAllText(f));
            List<SceneObject> lido = SceneFile.Load(f);
            AnimationClip l = lido.Single(o => o.Clips != null).Clips![0];
            Assert.Equal(KeyEase.Saida, l.Tracks[peca].Single(k => k.Frame == quadro).Ease);
            Assert.Equal(clip.Tracks.Values.Sum(k => k.Count) - 1, l.Tracks.Values.Sum(k => k.Count(x => x.Ease == KeyEase.Linear)));

            // sem nenhuma suavização, o arquivo fica como era (sem o campo): os antigos abrem iguais
            SceneFile.SaveObjects(CharacterPresets.Create("Humano", Vector3.Zero), f);
            Assert.DoesNotContain("\"eases\"", File.ReadAllText(f));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
