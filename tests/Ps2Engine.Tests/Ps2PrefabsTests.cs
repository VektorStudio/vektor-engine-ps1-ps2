using System.Numerics;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// Os prefabs da 🏠 Cena do PS2 (08/11/2026, reescritos na DT-452): o grupo é gravado relativo ao apoio (o meio em X e Z,
/// o mais baixo em Y), posto noutro ponto sem mudar o giro, o tamanho e a colisão, e recusado quando passaria do limite de
/// objetos da sala da engine.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2PrefabsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2prefab_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2PrefabsTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static List<ObjetoCena> Grupo() =>
    [
        new() { Modelo = "mesa", X = 2, Y = 1, Z = 4, Giro = 0.5f, Escala = 2, Colide = true },
        new() { Modelo = "vaso", X = 4, Y = 1.8f, Z = 6, Giro = 1, Escala = 1, Colide = false },
    ];

    [Fact]
    public void GravaRelativoAoApoioELeDeVolta()
    {
        // o apoio: X = (2 + 4) / 2 = 3; Y = o menor, 1; Z = (4 + 6) / 2 = 5
        Assert.Equal((3f, 1f, 5f), Ps2Prefabs.Apoio(Grupo()));
        Ps2Prefabs.Gravar(_dir, "canto", Grupo());
        List<ObjetoCena> lido = Ps2Prefabs.Ler(_dir, "canto");
        Assert.Equal(2, lido.Count);
        Assert.Equal(("mesa", -1f, 0f, -1f, 0.5f, 2f, true), (lido[0].Modelo, lido[0].X, lido[0].Y, lido[0].Z, lido[0].Giro, lido[0].Escala, lido[0].Colide));
        Assert.Equal(("vaso", 1f, 0.8f, 1f, 1f, 1f, false), (lido[1].Modelo, lido[1].X, lido[1].Y, lido[1].Z, lido[1].Giro, lido[1].Escala, lido[1].Colide), new TuplaPerto());
        Assert.Equal(["canto"], Ps2Prefabs.Listar(_dir));
    }

    [Fact]
    public void ColocarLevaOApoioAoPonto()
    {
        Ps2Prefabs.Gravar(_dir, "canto", Grupo());
        List<ObjetoCena> postos = Ps2Prefabs.Colocar(Ps2Prefabs.Ler(_dir, "canto"), 10, 0, -3);
        // a mesa estava 1 m antes do apoio em X e Z e no chão do grupo: vai para (9, 0, -4)
        Assert.Equal((9f, 0f, -4f), (postos[0].X, postos[0].Y, postos[0].Z));
        Assert.Equal((11f, -3f + 1f), (postos[1].X, postos[1].Z));
        Assert.Equal(0.8f, postos[1].Y, 4);
    }

    [Fact]
    public void RecusaNomeRuimGrupoVazioEArquivoQueNaoEPrefab()
    {
        Assert.Throws<ArgumentException>(() => Ps2Prefabs.Gravar(_dir, "Com Espaço", Grupo()));
        Assert.Throws<ArgumentException>(() => Ps2Prefabs.Gravar(_dir, "vazio", []));
        Assert.Throws<FileNotFoundException>(() => Ps2Prefabs.Ler(_dir, "naoexiste"));
        Directory.CreateDirectory(Path.Combine(_dir, Ps2Prefabs.Pasta));
        File.WriteAllText(Ps2Prefabs.Caminho(_dir, "torto"), "{ isto não é json");
        Assert.Throws<InvalidDataException>(() => Ps2Prefabs.Ler(_dir, "torto"));
        File.WriteAllText(Ps2Prefabs.Caminho(_dir, "velho"), "{\"versao\": 9, \"objetos\": []}");
        Assert.Throws<InvalidDataException>(() => Ps2Prefabs.Ler(_dir, "velho"));
    }

    private static SceneMesh Peca()
    {
        var m = new SceneMesh { Name = "Peca" };
        m.Positions.AddRange([new Vector3(0.5f, -1, 0), new Vector3(-0.5f, 0, 0), new Vector3(0, 0, 0.5f)]);
        m.Triangles.Add(new MeshTriangle(0, 1, 2, 200, 50, 50));
        return m;
    }

    [AvaloniaFact]
    public void NaCenaSalvaOsEscolhidosInsereNoutraSalaERespeitaOLimite()
    {
        string p = Ps2Projeto.Criar(new Ps2Ferramentas(Raiz.Repo()), _dir, "JogoPrefab");
        Ps2Modelagem.CriarAsset(p, "Peca", Peca(), new OrigemAsset { Fonte = "teste", Licenca = "do autor" });
        var vm = new Ps2CenaViewModel(p);
        vm.NovaSalaCommand.Execute(null);
        vm.PorModeloCommand.Execute(null);
        vm.Documento.Objects[0].Position = new Vector3(1, 0, 1);
        vm.PorModeloCommand.Execute(null);
        vm.Documento.Objects[1].Position = new Vector3(3, -2, 1); // 2 m acima do chão (Y do Studio para baixo)
        vm.Documento.Objects[1].RotationDegrees = new Vector3(0, 90, 0);

        vm.Documento.DeselectAll();
        vm.NomePrefab = "par";
        vm.SalvarPrefabEscolhidoCommand.Execute(null);
        Assert.StartsWith("✖", vm.Status, StringComparison.Ordinal); // nada escolhido no viewport
        vm.Documento.SelectAll();
        vm.SalvarPrefabEscolhidoCommand.Execute(null);
        Assert.StartsWith("📦", vm.Status, StringComparison.Ordinal);
        Assert.Equal(["par"], vm.Prefabs);

        vm.NovaSalaCommand.Execute(null);
        Assert.Empty(vm.Documento.Objects);
        Assert.True(vm.InserirPrefab("par", 5, 0, 5), vm.Status);
        Assert.Equal(2, vm.Documento.Objects.Count);
        // o apoio do par era (2, 0, 1): a primeira peça (1 m antes em X) vai para (4, 0, 5); a segunda, (6, 2 m acima, 5)
        Assert.Equal(new Vector3(4, 0, 5), vm.Documento.Objects[0].Position);
        Assert.True(Vector3.Distance(new Vector3(6, -2, 5), vm.Documento.Objects[1].Position) < 1e-4f);
        Assert.Equal(90f, vm.Documento.Objects[1].RotationDegrees.Y, 3);

        // a sala da engine leva 64 objetos: com 63, o par (2) não cabe e nada entra
        while (vm.Documento.Objects.Count < Ps2Cena.ObjetosPorSala - 1) vm.PorModeloCommand.Execute(null);
        Assert.False(vm.InserirPrefab("par", 0, 0, 0));
        Assert.Equal(Ps2Cena.ObjetosPorSala - 1, vm.Documento.Objects.Count);
        Assert.Contains($"{Ps2Cena.ObjetosPorSala}", vm.Status, StringComparison.Ordinal);
    }

    private sealed class TuplaPerto : IEqualityComparer<(string, float, float, float, float, float, bool)>
    {
        public bool Equals((string, float, float, float, float, float, bool) a, (string, float, float, float, float, float, bool) b) =>
            a.Item1 == b.Item1 && a.Item7 == b.Item7
            && MathF.Abs(a.Item2 - b.Item2) < 1e-4f && MathF.Abs(a.Item3 - b.Item3) < 1e-4f && MathF.Abs(a.Item4 - b.Item4) < 1e-4f
            && MathF.Abs(a.Item5 - b.Item5) < 1e-4f && MathF.Abs(a.Item6 - b.Item6) < 1e-4f;

        public int GetHashCode((string, float, float, float, float, float, bool) t) => t.Item1.GetHashCode(StringComparison.Ordinal);
    }
}
