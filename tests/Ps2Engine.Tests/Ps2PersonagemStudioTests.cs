using System.Numerics;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O lado PS2 da pose e da folha de chaves (itens 5 e 6 das ferramentas estilo Blender): um personagem de peças do Studio
/// gravado como .ps1char.json em assets/personagem é o personagem do projeto do PS2. Cada peça vira um osso, e os clipes
/// chegam ao jogo quadro a quadro com as chaves e a suavização feitas no Viewport.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2PersonagemStudioTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2chr_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2PersonagemStudioTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    /// <summary>Grava o personagem como o Studio grava e o põe na pasta do personagem de um projeto do PS2.</summary>
    private string Gravar(List<SceneObject> objs, SceneObject raiz, string projeto)
    {
        string salvo = CharacterBuilder.Save(Path.Combine(_dir, "studio"), objs, raiz);
        string destino = Path.Combine(projeto, Ps2Personagem.PastaPersonagem, "heroi" + CharacterBuilder.Extension);
        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
        File.Copy(salvo, destino, overwrite: true);
        return destino;
    }

    private static void Iguais(Ps2PersClipe a, Ps2PersClipe b)
    {
        Assert.Equal(a.Quadros.Count, b.Quadros.Count);
        for (int f = 0; f < a.Quadros.Count; f++)
            for (int o = 0; o < a.Quadros[f].Length; o++)
                Assert.True(Vector4.Distance(new Vector4(a.Quadros[f][o].M41, a.Quadros[f][o].M42, a.Quadros[f][o].M43, a.Quadros[f][o].M11),
                    new Vector4(b.Quadros[f][o].M41, b.Quadros[f][o].M42, b.Quadros[f][o].M43, b.Quadros[f][o].M11)) < 1e-4f, $"quadro {f}, osso {o}");
    }

    [Fact]
    public void OPersonagemDoStudioViraOPersonagemDoPs2ComAsChaves()
    {
        // sem mudança: o .ps1char.json do Soldado dá o mesmo personagem que o "preset:Soldado"
        List<SceneObject> objs = CharacterPresets.Create("Soldado", Vector3.Zero);
        SceneObject raiz = objs[0];
        string projeto = Path.Combine(_dir, "JogoChr");
        string arq = Gravar(objs, raiz, projeto);
        Assert.Equal(arq, Ps2Personagem.Fonte(projeto));
        var problemas = new List<string>();
        Ps2PersonagemDados d = Ps2Personagem.Ler(arq, problemas)!;
        Assert.Empty(problemas);
        Ps2PersonagemDados pronto = Ps2Personagem.Ler("preset:Soldado", [])!;
        Assert.Equal(pronto.NOssos, d.NOssos);
        Assert.Equal(pronto.Pos.Count, d.Pos.Count);
        Assert.Equal(pronto.Clipes.Select(c => c.Nome), d.Clipes.Select(c => c.Nome));
        for (int c = 0; c < d.Clipes.Count; c++) Iguais(pronto.Clipes[c], d.Clipes[c]);

        // um clipe novo, só com o tronco subindo 30 cm do quadro 0 ao 20: com "Suave" e com "Linear"
        SceneObject peca = objs[1];
        const int meio = 20;
        AnimationClip Clipe(KeyEase e) => new("teste", meio + 1, false, new Dictionary<string, IReadOnlyList<Keyframe>>
        {
            [peca.Name] = [new Keyframe(0, peca.Position, peca.RotationDegrees, e), new Keyframe(meio, peca.Position + new Vector3(0, -0.3f, 0), peca.RotationDegrees, e)],
        });
        raiz.Clips = [Clipe(KeyEase.Suave)];
        Ps2PersonagemDados ds = Ps2Personagem.Ler(Gravar(objs, raiz, projeto), [])!;
        raiz.Clips = [Clipe(KeyEase.Linear)];
        Ps2PersonagemDados dl = Ps2Personagem.Ler(Gravar(objs, raiz, projeto), [])!;
        Assert.Equal("teste", ds.Clipes[0].Nome);
        int osso = Enumerable.Range(0, ds.NOssos).First(o => Enumerable.Range(0, meio).Any(f =>
            MathF.Abs(ds.Clipes[0].Quadros[f][o].M42 - dl.Clipes[0].Quadros[f][o].M42) > 1e-3f));
        // nas chaves as duas curvas passam pelo mesmo ponto; no meio do trecho a suave fica para trás da linear
        Assert.Equal(dl.Clipes[0].Quadros[0][osso].M42, ds.Clipes[0].Quadros[0][osso].M42, 4);
        Assert.Equal(dl.Clipes[0].Quadros[meio][osso].M42, ds.Clipes[0].Quadros[meio][osso].M42, 4);
        int q = meio / 4;
        float yIni = ds.Clipes[0].Quadros[0][osso].M42, yFim = ds.Clipes[0].Quadros[meio][osso].M42;
        float ts = (ds.Clipes[0].Quadros[q][osso].M42 - yIni) / (yFim - yIni), tl = (dl.Clipes[0].Quadros[q][osso].M42 - yIni) / (yFim - yIni);
        float t = q / (float)meio;
        Assert.Equal(t, tl, 2);
        Assert.Equal(t * t * (3 - 2 * t), ts, 2);
    }
}
