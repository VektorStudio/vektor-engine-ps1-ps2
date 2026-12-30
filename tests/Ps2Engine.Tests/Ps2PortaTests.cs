using System.Numerics;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A porta que recorta a parede no editor de cena do PS2 (item 52c, 2.4): o modelo novo da parede (a malha cortada e o
/// colisao.json com as caixas sem o vão, só aquele objeto usa), a porta da sala no vão (o ps2.porta), as caixas que o build
/// leva para o jogo deixando a passagem aberta e o lado fechado, e pela janela: soltar a porta, desfazer e refazer.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2PortaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2porta_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2PortaTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
        }
    }

    private string Projeto(string nome)
    {
        string p = Ps2Projeto.Criar(_f, _dir, nome);
        Ps2Modelagem.CriarAsset(p, "Parede", Props.Create("Parede"), new OrigemAsset { Fonte = "teste", Licenca = "do autor", Atribuicao = "Parede de teste" });
        Ps2Modelagem.CriarAsset(p, "Porta", Props.Create("Porta"), new OrigemAsset { Fonte = "teste", Licenca = "do autor" });
        return p;
    }

    /// <summary>As caixas do modelo no jogo (como o mundo.c põe: girada de 90 em 90 graus vira a caixa dos cantos, levada).</summary>
    private static List<ColliderBox> CaixasNoJogo(List<float[]> caixas, ObjetoCena o)
    {
        var r = new List<ColliderBox>();
        float c = MathF.Cos(o.Giro), s = MathF.Sin(o.Giro);
        foreach (float[] b in caixas)
        {
            Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
            for (int i = 0; i < 4; i++)
            {
                float x = ((i & 1) != 0 ? b[3] : b[0]) * o.Escala, z = ((i & 2) != 0 ? b[5] : b[2]) * o.Escala;
                var p = new Vector3(o.X + x * c + z * s, 0, o.Z - x * s + z * c);
                mn = Vector3.Min(mn, p);
                mx = Vector3.Max(mx, p);
            }
            r.Add(new ColliderBox(mn with { Y = o.Y + b[1] * o.Escala }, mx with { Y = o.Y + b[4] * o.Escala }, "parede", 0));
        }
        return r;
    }

    private static bool Passa(List<ColliderBox> cx, Vector3 de, Vector3 para)
    {
        var p = new Vector2(de.X, de.Z);
        var alvo = new Vector2(para.X, para.Z);
        for (int i = 0; i < 150 && Vector2.Distance(p, alvo) > 0.05f; i++)
        {
            Vector2 d = alvo - p;
            p += d / d.Length() * MathF.Min(0.04f, d.Length());
            (float x, float z) = RoomCollision.Resolve(cx, p.X, p.Y, 0.3f);
            p = new Vector2(x, z);
        }
        return Vector2.Distance(p, alvo) <= 0.05f;
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(MathF.PI / 2)]
    public void OCorteGravaUmModeloNovoComAsCaixasSemOVaoEAPortaDaSala(float giro)
    {
        string p = Projeto("JogoPorta" + (giro > 0 ? "G" : ""));
        Ps2Cena.Salvar(p, [new SalaCena { Nome = "hall", Objetos = [new ObjetoCena { Modelo = "Parede", X = 1, Z = 3, Giro = giro }] }, new SalaCena { Nome = "porao" }]);
        float em = giro > 0 ? 3.5f : 1.5f; // meio metro do centro da parede, no comprimento dela
        PortaCena porta = Ps2PortaRecortada.CortarNoProjeto(p, "hall", 0, em, 1, 2.1f, "porao");
        List<SalaCena> salas = Ps2Cena.Ler(p);
        ObjetoCena oc = salas[0].Objetos[0];
        Assert.Equal("Parede com porta", oc.Modelo);
        Assert.Equal(porta.Min, salas[0].Portas.Single().Min);
        Assert.Equal("porao", porta.Destino);
        // o modelo novo: a malha cortada sem degenerado, a textura e a origem copiadas, e o original intacto
        Assert.Contains("Parede com porta", Ps2Projeto.NomesModelos(p));
        Assert.Contains("Parede", Ps2Projeto.NomesModelos(p));
        SceneMesh m = Ps2PortaRecortada.MalhaDoModelo(p, "Parede com porta", out string pasta)!;
        Assert.Equal((0, 0), MeshOps.Check(m));
        Assert.Equal(12, Ps2PortaRecortada.MalhaDoModelo(p, "Parede", out _)!.Triangles.Count);
        Assert.Contains("Parede de teste", Ps2Modelagem.Atribuicoes(p));
        // o vão no jogo (Y para cima): a porta da sala vai do chão a 2,1 m, de lado a lado da parede
        Assert.Equal(0, porta.Min[1], 3);
        Assert.Equal(2.1f, porta.Max[1], 3);
        var centro = new Vector3((porta.Min[0] + porta.Max[0]) / 2, 1, (porta.Min[2] + porta.Max[2]) / 2);
        Assert.Equal(giro > 0 ? 1f : 1.5f, centro.X, 3);
        Assert.Equal(giro > 0 ? 3.5f : 3f, centro.Z, 3);
        // as caixas do colisao.json: os dois lados e a verga; o build leva para o jogo
        Ps2Colisao.Dados d = Ps2Colisao.Ler(pasta)!;
        Assert.Equal(3, d.Caixas.Count);
        Ps2Projeto.Ps2ModeloColetado col = Ps2Projeto.ColetarModelos(p, []).Single(x => x.Nome == "Parede com porta");
        Assert.Equal(3, col.Colisao!.Count);
        List<ColliderBox> noJogo = CaixasNoJogo([.. col.Colisao], oc);
        Assert.DoesNotContain(noJogo, b => b.Min.Y < 1.8f && b.Max.Y > 0.2f && centro.X > b.Min.X && centro.X < b.Max.X && centro.Z > b.Min.Z && centro.Z < b.Max.Z);
        // o jogador atravessa pelo vão; 1,5 m ao lado a parede segura
        Vector3 ax = giro > 0 ? Vector3.UnitX : Vector3.UnitZ, lado = giro > 0 ? Vector3.UnitZ : Vector3.UnitX;
        List<ColliderBox> corpo = [.. noJogo.Where(b => b.Min.Y < 1.8f && b.Max.Y > 0.2f)];
        Assert.True(Passa(corpo, centro - ax * 1.5f, centro + ax * 1.5f));
        Assert.False(Passa(corpo, centro - ax * 1.5f + lado * 1.5f, centro + ax * 1.5f + lado * 1.5f));
        Assert.True(centro.X > porta.Min[0] && centro.X < porta.Max[0] && centro.Z > porta.Min[2] && centro.Z < porta.Max[2]);
        // o Lua da cena põe a porta
        Assert.Contains("ps2.porta(", Ps2Cena.Lua(salas, Ps2Projeto.NomesModelos(p)), StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void NaJanelaSoltarAPortaRecortaEODesfazerVoltaAPortaDaSala()
    {
        string p = Projeto("JogoPortaJanela");
        var w = new Ps2Window(p, _f) { Width = 1280, Height = 800 };
        w.Show();
        var painel = w.GetLogicalDescendants().OfType<Ps2CenaPanel>().First();
        var vm = (Ps2CenaViewModel)painel.DataContext!;
        vm.NovaSalaCommand.Execute(null);
        vm.NovaSalaCommand.Execute(null);
        vm.SalaIndex = 0;
        vm.ModeloIndex = vm.Modelos.IndexOf("Parede");
        vm.PorModeloCommand.Execute(null);
        SceneObject parede = vm.Documento.Objects.Single();
        parede.Position = new Vector3(0, 0, 3);
        vm.ModeloIndex = vm.Modelos.IndexOf("Porta");
        vm.PorModeloCommand.Execute(null);
        SceneObject porta = vm.Documento.Objects.Single(o => o.Name == "Porta");
        porta.Position = new Vector3(-0.6f, 0, 3.05f);
        vm.Documento.SelectOnly(porta.Id);
        int trisAntes = parede.Mesh.Triangles.Count;
        var vista = painel.GetLogicalDescendants().OfType<Viewport3DControl>().First();
        Assert.True(vista.BeginTransform(TransformMode.Move, new Avalonia.Point(300, 200)));
        vista.ConfirmTransform();
        Assert.True(vm.Status.StartsWith('✔'), vm.Status);
        Assert.Contains("Parede com porta", vm.Modelos);
        Assert.NotEqual(trisAntes, vm.Documento.Find(parede.Id)!.Mesh.Triangles.Count);
        Assert.Single(vm.Portas);
        Assert.Equal("sala2", vm.PortaDestino);
        Assert.Contains(vm.CaixasPortas(), c => c.Rotulo == "porta → sala2");
        // Ctrl+Z: a parede inteira e a sala sem a porta; refazer: de volta
        vm.Documento.Undo();
        Assert.Equal(trisAntes, vm.Documento.Find(parede.Id)!.Mesh.Triangles.Count);
        Assert.Empty(vm.Portas);
        vm.Documento.Redo();
        Assert.Single(vm.Portas);
        vm.SalvarCommand.Execute(null);
        SalaCena s = Ps2Cena.Ler(p)[0];
        Assert.Equal("Parede com porta|Porta", string.Join("|", s.Objetos.Select(o => o.Modelo)));
        Assert.False(s.Objetos[1].Colide); // a porta no vão é atravessável
        Assert.Equal("sala2", s.Portas.Single().Destino);
        w.Close();
    }

    // ------------------------------------------------------------------ DT-211: o desfazer e a pasta do modelo novo

    /// <summary>Na janela: duas salas, a parede na 1ª e a porta solta sobre ela (o corte).</summary>
    private (Ps2Window W, Ps2CenaViewModel Vm) CortarNaJanela(string p)
    {
        var w = new Ps2Window(p, _f) { Width = 1280, Height = 800 };
        w.Show();
        var painel = w.GetLogicalDescendants().OfType<Ps2CenaPanel>().First();
        var vm = (Ps2CenaViewModel)painel.DataContext!;
        vm.NovaSalaCommand.Execute(null);
        vm.NovaSalaCommand.Execute(null);
        vm.SalaIndex = 0;
        vm.ModeloIndex = vm.Modelos.IndexOf("Parede");
        vm.PorModeloCommand.Execute(null);
        vm.Documento.Objects.Single().Position = new Vector3(0, 0, 3);
        vm.ModeloIndex = vm.Modelos.IndexOf("Porta");
        vm.PorModeloCommand.Execute(null);
        SceneObject porta = vm.Documento.Objects.Single(o => o.Name == "Porta");
        porta.Position = new Vector3(-0.6f, 0, 3.05f);
        vm.Documento.SelectOnly(porta.Id);
        var vista = painel.GetLogicalDescendants().OfType<Viewport3DControl>().First();
        Assert.True(vista.BeginTransform(TransformMode.Move, new Avalonia.Point(300, 200)));
        vista.ConfirmTransform();
        Assert.True(vm.Status.StartsWith('✔'), vm.Status);
        return (w, vm);
    }

    /// <summary>Os arquivos da pasta e o SHA-256 de cada um (para ver que o refazer traz a pasta igual).</summary>
    private static SortedDictionary<string, string> Arquivos(string pasta) =>
        new(Directory.GetFiles(pasta, "*", SearchOption.AllDirectories).ToDictionary(
            f => Path.GetRelativePath(pasta, f), f => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))), StringComparer.Ordinal);

    [AvaloniaFact]
    public void ODesfazerTiraAPastaDoModeloCortadoEORefazerTrazIgual()
    {
        string p = Projeto("JogoPortaDesfazer");
        (Ps2Window w, Ps2CenaViewModel vm) = CortarNaJanela(p);
        Assert.NotNull(Ps2PortaRecortada.MalhaDoModelo(p, "Parede com porta", out string pasta));
        string nome = Path.GetFileName(pasta), origem = Ps2Modelagem.ArquivoOrigem(p, nome);
        SortedDictionary<string, string> antes = Arquivos(pasta);
        Assert.True(File.Exists(origem));

        // Ctrl+Z: ninguém usa o modelo novo, a pasta (e a origem) vai para a lixeira do projeto; o build não vê
        vm.Documento.Undo();
        Assert.False(Directory.Exists(pasta));
        Assert.False(File.Exists(origem));
        Assert.True(Directory.Exists(Path.Combine(Ps2Previa.Fora(p), nome)));
        Assert.DoesNotContain("Parede com porta", Ps2Projeto.NomesModelos(p));
        Assert.DoesNotContain("Parede com porta", vm.Modelos);
        Assert.Contains("Parede", Ps2Projeto.NomesModelos(p));

        // Ctrl+Y: a mesma pasta, igual, de volta
        vm.Documento.Redo();
        Assert.True(Directory.Exists(pasta));
        Assert.Equal(antes, Arquivos(pasta));
        Assert.True(File.Exists(origem));
        Assert.Contains("Parede com porta", vm.Modelos);
        Assert.Single(vm.Portas);

        // gravado e depois desfeito: o cena.json gravado ainda usa o modelo, a pasta fica até o próximo 💾 Salvar
        vm.SalvarCommand.Execute(null);
        Assert.Equal("Parede com porta", Ps2Cena.Ler(p)[0].Objetos[0].Modelo);
        vm.Documento.Undo();
        Assert.True(Directory.Exists(pasta));
        vm.SalvarCommand.Execute(null);
        Assert.Equal("Parede", Ps2Cena.Ler(p)[0].Objetos[0].Modelo);
        Assert.False(Directory.Exists(pasta));
        Assert.DoesNotContain("Parede com porta", Ps2Projeto.NomesModelos(p));
        vm.Documento.Redo();
        Assert.Equal(antes, Arquivos(pasta));
        w.Close();
    }

    [AvaloniaFact]
    public void ODesfazerDeixaAPastaQuandoOutraSalaOuUmScriptUsaOModelo()
    {
        string p = Projeto("JogoPortaEmUso");
        (Ps2Window w, Ps2CenaViewModel vm) = CortarNaJanela(p);
        Assert.NotNull(Ps2PortaRecortada.MalhaDoModelo(p, "Parede com porta", out string pasta));

        // a 2ª sala também usa o modelo cortado: o Ctrl+Z volta a parede e a porta da sala, a pasta fica
        SalaCena sala2 = vm.Cena()[1];
        sala2.Objetos.Add(new ObjetoCena { Modelo = "Parede com porta", Z = 6 });
        vm.Documento.Undo();
        Assert.Empty(vm.Portas);
        Assert.True(Directory.Exists(pasta));
        Assert.Contains("Parede com porta", vm.Modelos);
        vm.Documento.Redo();
        Assert.Single(vm.Portas);

        // um script do jogo põe o modelo pelo nome: também fica
        sala2.Objetos.Clear();
        Directory.CreateDirectory(Path.Combine(p, "scripts"));
        File.WriteAllText(Path.Combine(p, "scripts", "extra.lua"), "function extra()\n  ps2.objeto(\"Parede com porta\", 0, 0, 6)\nend\n");
        vm.Documento.Undo();
        Assert.True(Directory.Exists(pasta));
        vm.Documento.Redo();

        // sem ninguém: sai
        File.Delete(Path.Combine(p, "scripts", "extra.lua"));
        vm.Documento.Undo();
        Assert.False(Directory.Exists(pasta));
        w.Close();
    }
}
