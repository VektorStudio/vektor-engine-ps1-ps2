using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.World;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// DS12 (20/11/2026): a sub-aba 🌄 Céu, mar e luz do PS1 grava no rooms.json o céu, o mar, a subdivisão e a luz do jogo,
/// só esses campos, com as validações do Core; a sala com céu sem relevo é recusada (regra 19), como o build recusa.
/// </summary>
public sealed class SalaAvancadaPs1Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "salaav_" + Guid.NewGuid().ToString("N")[..8]);

    public SalaAvancadaPs1Tests() => Directory.CreateDirectory(_dir);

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

    private static T Achar<T>(Control raiz, string nome) where T : Control =>
        Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(raiz).OfType<T>().First(c => c.Name == nome);

    private string Arquivo => Path.Combine(_dir, WorldFile.FileName);

    [AvaloniaFact]
    public void OMarEALuzVaoParaORoomsJsonSemMexerNoResto()
    {
        var w = new WorldFile { Rooms = [new WorldRoomDef { Id = 1, Name = "Praia", FogNear = 7 }, new WorldRoomDef { Id = 2, Name = "Casa" }] };
        w.Save(Arquivo);
        var painel = new Ps1SalaAvancadaPanel(() => _dir);
        var janela = new Window { Content = painel };
        janela.Show();
        try
        {
            Achar<CheckBox>(painel, "SalaAvMarBox").IsChecked = true;
            Achar<NumericUpDown>(painel, "SalaAvMarNivel").Value = 0.5m;
            Achar<ComboBox>(painel, "SalaAvMarPaleta").SelectedItem = "ciano";
            Achar<NumericUpDown>(painel, "SalaAvExtraMax").Value = 0;
            Achar<CheckBox>(painel, "MundoLuzAssadaBox").IsChecked = true;
            Achar<NumericUpDown>(painel, "MundoLuzRaios").Value = 256;
            Assert.True(painel.Gravar(), string.Join("; ", painel.Conferir()));

            WorldFile d = WorldFile.Load(Arquivo);
            Assert.NotNull(d.Rooms[0].Mar);
            Assert.Equal(0.5f, d.Rooms[0].Mar!.Nivel);
            Assert.Equal("ciano", d.Rooms[0].Mar!.Paleta);
            Assert.Equal(0, d.Rooms[0].LuzExtraMax);
            Assert.Null(d.Rooms[0].Ceu);
            Assert.Null(d.Rooms[1].Mar);
            Assert.True(d.LuzAssada.Ligada);
            Assert.Equal(256, d.LuzAssada.Raios);
            Assert.Equal(7, d.Rooms[0].FogNear); // o resto da sala ficou como estava
        }
        finally
        {
            janela.Close();
        }
    }

    [AvaloniaFact]
    public void OCeuSemRelevoERecusadoComoNoBuild()
    {
        new WorldFile { Rooms = [new WorldRoomDef { Id = 1, Name = "Campo" }] }.Save(Arquivo);
        var painel = new Ps1SalaAvancadaPanel(() => _dir);
        var janela = new Window { Content = painel };
        janela.Show();
        try
        {
            Achar<CheckBox>(painel, "SalaAvCeuBox").IsChecked = true;
            Assert.Contains(painel.Conferir(), p => p.Contains("regra 19", StringComparison.Ordinal));
            Assert.False(painel.Gravar());
            Assert.Null(WorldFile.Load(Arquivo).Rooms[0].Ceu);
        }
        finally
        {
            janela.Close();
        }
    }

    /// <summary>GP11 (20/11/2026): o terreno por regra numa sala de fora: passa na regra 19, a porta fica no nível zero,
    /// a malha do chão tem os mesmos pontos e o mesmo corte do terreno (o pé pisa onde se vê), a mesma semente dá o mesmo
    /// terreno, gerar de novo troca só o chão gerado na cena e o resto da cena e do rooms.json fica.</summary>
    [AvaloniaFact]
    public void OTerrenoPorRegraPassaNaRegra19EOChaoSegueOTerreno()
    {
        var w = new WorldFile
        {
            Rooms = [new WorldRoomDef { Id = 1, Name = "Campo", Scene = "scenes/sala_1.ps1scene.json", BoundsMin = [-15, -4, -15], BoundsMax = [15, 0, 15], FogNear = 6 },
                     new WorldRoomDef { Id = 2, Name = "Casa" }],
            Portals = [new WorldPortalDef { From = 1, To = 2, TriggerMin = [-1, -2, 13], TriggerMax = [1, 0, 15] }],
        };
        w.Save(Arquivo);
        string cena = Path.Combine(_dir, "scenes", "sala_1.ps1scene.json");
        Directory.CreateDirectory(Path.GetDirectoryName(cena)!);
        var arvore = new Ps1Engine.Core.Scene.SceneMesh { Name = "Arvore" };
        arvore.Positions.Add(new System.Numerics.Vector3(0, 0, 0));
        arvore.Positions.Add(new System.Numerics.Vector3(1, 0, 0));
        arvore.Positions.Add(new System.Numerics.Vector3(0, -2, 0));
        arvore.Triangles.Add(new Ps1Engine.Core.Scene.MeshTriangle(0, 1, 2, 50, 90, 40));
        Ps1Engine.Core.Scene.SceneFile.SaveObjects([new Ps1Engine.Core.Scene.SceneObject { Name = "Arvore", Mesh = arvore }], cena);

        var painel = new Ps1SalaAvancadaPanel(() => _dir);
        var janela = new Window { Content = painel };
        janela.Show();
        try
        {
            string status = "";
            painel.StatusMudou += s => status = s;
            Achar<TextBox>(painel, "SalaAvTerEstrada").Text = "-15,-8; 0,-4; 15,-8";
            WorldTerrenoGerado? gerado = painel.GerarTerreno();
            Assert.True(gerado != null, status);
            WorldTerrenoGerado g = gerado!;
            WorldTerrainDef t = WorldFile.Load(Arquivo).Rooms[0].Terreno!;
            Assert.Empty(WorldTerrainDef.ValidarRelevo(t));                // regra 19: desnível e encosta
            Assert.Empty(g.Avisos);
            Assert.InRange(t.Altura(0, 14)!.Value, -0.05f, 0.05f);         // a chegada da porta no nível zero
            Assert.Equal(6, WorldFile.Load(Arquivo).Rooms[0].FogNear);     // o resto da sala ficou

            // a malha do chão: os mesmos pontos do terreno e o mesmo corte (cada triângulo é metade da placa pela diagonal do terreno)
            List<Ps1Engine.Core.Scene.SceneObject> objs = Ps1Engine.Core.Scene.SceneFile.Load(cena);
            Ps1Engine.Core.Scene.SceneObject chao = Assert.Single(objs, o => o.Name == WorldTerrenoGerador.NomeChao);
            Assert.Contains(objs, o => o.Name == "Arvore");
            Assert.Equal(t.Y.Length, chao.Mesh.Positions.Count);
            Assert.Equal(2 * t.Nx * t.Nz, chao.Mesh.Triangles.Count);
            for (int i = 0; i < chao.Mesh.Positions.Count; i++) Assert.Equal(t.Y[i], chao.Mesh.Positions[i].Y, 3);
            // um ponto no meio de cada triângulo: a altura do terreno é a do plano do triângulo desenhado
            foreach (Ps1Engine.Core.Scene.MeshTriangle tri in chao.Mesh.Triangles.Take(40))
            {
                var c = (chao.Mesh.Positions[tri.I0] + chao.Mesh.Positions[tri.I1] + chao.Mesh.Positions[tri.I2]) / 3f;
                Assert.Equal(c.Y, t.Altura(c.X, c.Z)!.Value, 3);
            }

            // a mesma semente dá o mesmo; gerar de novo deixa um chão só
            painel.GerarTerreno();
            Assert.Equal(t.Y, WorldFile.Load(Arquivo).Rooms[0].Terreno!.Y);
            Assert.Single(Ps1Engine.Core.Scene.SceneFile.Load(cena), o => o.Name == WorldTerrenoGerador.NomeChao);
            // morros zero sem barranco: plano demais, a regra 19 avisa
            Achar<NumericUpDown>(painel, "SalaAvTerMorros").Value = 0;
            Achar<NumericUpDown>(painel, "SalaAvTerBarranco").Value = 0;
            Achar<TextBox>(painel, "SalaAvTerEstrada").Text = "";
            Assert.Contains(painel.GerarTerreno()!.Avisos, a => a.Contains("Regra 19", StringComparison.Ordinal));
        }
        finally
        {
            janela.Close();
        }
    }

    [AvaloniaFact]
    public void OCeuDeUmaSalaComTerrenoVaiEVolta()
    {
        string vale = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "projects", "ValeDoEspinho", WorldFile.FileName);
        if (!File.Exists(vale)) return; // o projeto de exemplo com terreno não está nesta cópia
        File.Copy(vale, Arquivo);
        WorldFile antes = WorldFile.Load(Arquivo);
        int i = antes.Rooms.FindIndex(r => r.Terreno != null && WorldTerrainDef.ValidarRelevo(r.Terreno).Count == 0);
        if (i < 0) return;
        var painel = new Ps1SalaAvancadaPanel(() => _dir);
        var janela = new Window { Content = painel };
        janela.Show();
        try
        {
            Achar<ComboBox>(painel, "SalaAvSalasCombo").SelectedIndex = i;
            Achar<CheckBox>(painel, "SalaAvCeuBox").IsChecked = true;
            Achar<NumericUpDown>(painel, "SalaAvEstrelas").Value = 48;
            Assert.True(painel.Gravar());
            WorldFile d = WorldFile.Load(Arquivo);
            Assert.Equal(48, d.Rooms[i].Ceu!.Estrelas);
            Assert.Equal(antes.Rooms[i].Terreno!.Y, d.Rooms[i].Terreno!.Y); // o terreno não muda
        }
        finally
        {
            janela.Close();
        }
    }
}
