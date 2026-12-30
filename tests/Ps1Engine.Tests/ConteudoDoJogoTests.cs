using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>CT1 (28/11/2026): a lista do conteúdo tirada de um projeto de exemplo do PS1, o estado de cada coisa e os
/// avisos do build.</summary>
public sealed class ConteudoDoJogoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "conteudo_" + Guid.NewGuid().ToString("N"));

    public ConteudoDoJogoTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "scenes"));
        File.WriteAllText(Path.Combine(_dir, "scenes", "sala_1.ps1scene.json"), "{}");
        var mundo = new WorldFile();
        var sala1 = new WorldRoomDef { Id = 1, Name = "Hall", Scene = "scenes/sala_1.ps1scene.json" };
        sala1.Interactions.Add(new WorldInteractionDef { Kind = InteractionKind.Item, ItemId = 1, Lines = ["Chave"], ItemObject = "chave" });
        sala1.Interactions.Add(new WorldInteractionDef { Kind = InteractionKind.Item, ItemId = 2, Lines = ["Mapa"] });
        mundo.Rooms.Add(sala1);
        mundo.Rooms.Add(new WorldRoomDef { Id = 2, Name = "Porão", Scene = "scenes/sala_2.ps1scene.json" });
        mundo.Save(Path.Combine(_dir, WorldFile.FileName));
        var musica = new MusicFile();
        musica.Tracks.Add(new MusicTrackDef { Id = "TEMA", Title = "Tema", Source = "audio/musicas/tema.wav" });
        musica.Save(_dir);
        string ia = Path.Combine(_dir, "assets", "ia", "cadeira");
        Directory.CreateDirectory(ia);
        File.WriteAllText(Path.Combine(ia, "cadeira.glb"), "glb");
        new IaObjeto { Nome = "cadeira", Pasta = "cadeira", Malha = "cadeira.glb", Falas = [new IaFala { Id = "f1", Texto = "Olá" }] }.Save(ia);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private ItemConteudo Achar(TipoConteudo t, string nome) => ConteudoDoJogo.Listar(_dir).Single(i => i.Tipo == t && i.Nome == nome);

    [Fact]
    public void ListaCadaCoisaComOEstado()
    {
        Assert.Equal(EstadoConteudo.FeitoNoStudio, Achar(TipoConteudo.Sala, "Hall").Estado);
        Assert.Equal(EstadoConteudo.Falta, Achar(TipoConteudo.Sala, "Porão").Estado);
        Assert.Equal(EstadoConteudo.FeitoNoStudio, Achar(TipoConteudo.Item, "Chave").Estado);
        Assert.Equal(EstadoConteudo.Falta, Achar(TipoConteudo.Item, "Mapa").Estado);
        Assert.Equal(EstadoConteudo.Falta, Achar(TipoConteudo.Musica, "Tema").Estado);
        ItemConteudo cadeira = Achar(TipoConteudo.Objeto, "cadeira");
        Assert.Equal((EstadoConteudo.FeitoPelaIa, "ia", "assets/ia/cadeira/cadeira.glb"), (cadeira.Estado, cadeira.Origem, cadeira.Chave));
        Assert.Equal(EstadoConteudo.Falta, Achar(TipoConteudo.Fala, "cadeira: Olá").Estado); // a fala ainda sem voz
        // os espaços de som vazios do sounds.json padrão também aparecem como falta
        Assert.Contains(ConteudoDoJogo.Listar(_dir), i => i.Tipo == TipoConteudo.Som);
    }

    [Fact]
    public void ORegistroDaOrigemAAprovacaoEODisco()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "audio", "musicas"));
        File.WriteAllText(Path.Combine(_dir, "audio", "musicas", "tema.wav"), "wav");
        Assert.Equal((EstadoConteudo.SemOrigem, ""), (Achar(TipoConteudo.Musica, "Tema").Estado, Achar(TipoConteudo.Musica, "Tema").Origem));
        ConteudoDoJogo.Registrar(_dir, "audio/musicas/tema.wav", new RegistroConteudo { Origem = "fora", Autor = "Fulano", Licenca = "CC0" });
        Assert.Equal(EstadoConteudo.TrazidoDeFora, Achar(TipoConteudo.Musica, "Tema").Estado);
        ConteudoDoJogo.Registrar(_dir, "audio/musicas/tema.wav", new RegistroConteudo { Origem = "fora", Licenca = "CC0", Aprovado = true });
        Assert.Equal(EstadoConteudo.Aprovado, Achar(TipoConteudo.Musica, "Tema").Estado);
        Assert.Equal(1, ConteudoDoJogo.MarcarNoDisco(_dir));
        Assert.Equal(EstadoConteudo.NoDisco, Achar(TipoConteudo.Musica, "Tema").Estado);
        Assert.Equal(0, ConteudoDoJogo.MarcarNoDisco(_dir));
    }

    [Fact]
    public void OBuildAvisaOQueFalta()
    {
        List<string> avisos = ConteudoDoJogo.AvisosDoBuild(_dir);
        Assert.Contains("Conteúdo: falta a sala \"Porão\" (scenes/sala_2.ps1scene.json).", avisos);
        Assert.Contains("Conteúdo: falta o item \"Mapa\" (item:2).", avisos);
        Assert.Contains("Conteúdo: falta a música \"Tema\" (audio/musicas/tema.wav).", avisos);
        Assert.Contains("Conteúdo: falta a voz da fala \"cadeira: Olá\" (fala:cadeira/f1).", avisos);
        // a cadeira da IA e os sons padrão da biblioteca (trazidos de fora), nenhum aprovado ainda
        int semAval = ConteudoDoJogo.Listar(_dir).Count(i => i.Estado is EstadoConteudo.FeitoPelaIa or EstadoConteudo.TrazidoDeFora or EstadoConteudo.SemOrigem);
        Assert.True(semAval > 1);
        Assert.Contains($"Conteúdo: {semAval} coisa(s) sem a aprovação do usuário (a lista do conteúdo).", avisos);
    }
}
