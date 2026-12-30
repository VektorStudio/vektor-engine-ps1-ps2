using System.Numerics;
using Ps1Engine.Core.Filme3d;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O Filme 3D como clipe de outro personagem do PS1 (29/10): o filme do Otis com o nome "morrer" troca o "morrer" dele
/// (não duplica) e não vai para o jogador; o do jogador continua só nele; o clipe não precisa da câmera do celular; e o
/// exportar como cena diz que o filme é só o clipe.
/// </summary>
public sealed partial class Filme3dTests
{
    [Fact]
    public void OFilmeViraOClipeDoInimigoETrocaOQueEleTem()
    {
        string dir = ProjetoPs1();
        List<SceneObject> objs = CharacterPresets.Create("Humano", Vector3.Zero);
        objs[0].Name = "Otis";
        objs[0].Profile = new CharacterProfile { Role = CharacterRole.Inimigo };
        CharacterBuilder.Save(dir, objs, objs[0]);
        Filme3dArquivo arq = Filme3dArquivo.Ler(dir);
        Filme3dDef d = Def();
        d.Nome = "otis_morte";
        d.Personagem = "Otis";
        d.ClipeNome = "morrer";
        d.DistanciaM = null; // o clipe não tem câmera: sem a distância do celular, não é erro
        arq.Filmes.Add(d);
        arq.Salvar(dir);
        var (erros, _) = arq.Validar(dir);
        Assert.Empty(erros);

        CharacterBuildResult r = CharacterBuilder.Build(dir);
        Assert.True(r.Ok, string.Join("\n", r.Problems));
        BakedCharacter otis = r.Characters.Single(c => c.Name == "Otis");
        BakedCharacter jog = r.Characters.Single(c => c.Name == "Jogador");
        BakedClip morrer = Assert.Single(otis.Clips, c => c.Name == "morrer");
        Assert.Equal(120, morrer.Frames); // os 4 s do filme, não os 45 quadros do clipe da engine
        Assert.Equal(CharacterPresets.ClipNames.Length, otis.Clips.Count); // trocou no lugar, sem clipe a mais
        Assert.DoesNotContain(otis.Clips, c => c.Name.StartsWith("f3d_", StringComparison.Ordinal));
        Assert.Contains(jog.Clips, c => c.Name == "f3d_exemplo");
        Assert.NotEqual(120, jog.Clips.Single(c => c.Name == "morrer").Frames);

        ResultadoFilme3d e = Filme3dEstudio.Exportar(dir, "otis_morte", ModoExportacao.TempoReal);
        Assert.True(e.Ok, e.Mensagem);
        Assert.Contains("sem cena", e.Mensagem, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(dir, "cutscenes.json")));

        // o nome do clipe com aspas e o clipe sem o corpo são erros
        d.ClipeNome = "mor\"rer";
        d.Corpo = false;
        var (erros2, _) = arq.Validar(dir);
        Assert.Contains(erros2, x => x.Contains("sem aspas", StringComparison.Ordinal));
        Assert.Contains(erros2, x => x.Contains("pista do corpo", StringComparison.Ordinal));
    }
}
