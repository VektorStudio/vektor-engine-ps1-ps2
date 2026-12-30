using System.Buffers.Binary;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Assets;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Neblina em imagem por sala: a textura gerada (TIM válida, cor 0 transparente e as outras com o bit STP, repete sem
/// emenda), a sala no C gerado (campos do fog_layer e a textura na lista da sala), a regra de peso e o painel do Studio.
/// O FOGROOMTEST do emulador confere a textura na VRAM e a imagem.
/// </summary>
[Collection("Studio")]
public sealed class FogImageTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public FogImageTests()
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

    [Fact]
    public void TextureIsAValidSemiTransparentTileThatRepeats()
    {
        byte[] tim = FogTexture.Tim();
        Assert.Empty(AssetValidator.Tim(tim));
        ushort[] clut = FogTexture.Clut();
        Assert.Equal(0, clut[0]);                                     // índice 0: transparente
        Assert.All(clut[1..], c => Assert.True((c & 0x8000) != 0));    // os outros: STP (a semitransparência vale)
        byte[] idx = FogTexture.Indices();
        double holes = idx.Count(i => i == 0) / (double)idx.Length;
        Assert.InRange(holes, 0.1, 0.7);                              // fiapos, não um véu liso nem vazio
        // repete sem emenda: a diferença entre a última e a primeira coluna (e linha) é como a entre vizinhas
        static double Gap(byte[] a, Func<int, (int, int)> pair) => Enumerable.Range(0, 64).Average(i => { var (p, q) = pair(i); return Math.Abs(a[p] - a[q]); });
        double inner = Gap(idx, i => (i * 64 + 31, i * 64 + 32));
        Assert.True(Gap(idx, i => (i * 64 + 63, i * 64)) <= inner * 2 + 1);
        Assert.True(Gap(idx, i => (63 * 64 + i, i)) <= Gap(idx, i => (31 * 64 + i, 32 * 64 + i)) * 2 + 1);
        Assert.Equal(64, BinaryPrimitives.ReadUInt16LittleEndian(tim.AsSpan(8 + 44 + 10))); // altura da imagem
    }

    [Fact]
    public void RoomExportCarriesTheLayerAndTheTexture()
    {
        WorldFile world = WorldFile.Load(WorldFile.PathIn(_project));
        WorldRoomDef av = world.Rooms.Single(r => r.Id == 4);
        Assert.True(av.FogImage.Enabled); // o exemplo: a Avenida
        av.FogImage.Color = [300, 0, 0];
        Assert.Contains(WorldBuilder.Build(_project, world).Problems, p => p.Contains("neblina em imagem: cor", StringComparison.Ordinal));
        av.FogImage.Color = [150, 150, 160];
        WorldBuildResult r = WorldBuilder.Build(_project, world);
        Assert.True(r.Ok, string.Join("\n", r.Problems));
        Assert.True(File.Exists(Ps1Engine.Core.Textures.TextureLibrary.PathFor(_project, FogTexture.Name)));
        string c = File.ReadAllText(Path.Combine(_project, "src", "world_rooms_data.c"));
        Assert.Contains($"{{0, 0, 0}}, 1, {(int)FogImageBlend.Quarto}, 150, 150, 160, {{0, 0, 0}}, ", c, StringComparison.Ordinal);
        // depois do vento, a câmera de seguir (DT-191: 0 e 0 = a câmera fixa da sala) e as câmeras com gatilho (nenhuma)
        Assert.Contains($", {WorldFogImageDef.PerFrameQ12(10)}, {WorldFogImageDef.PerFrameQ12(3)}, 0, 0, 0, 0, NULL, 0x00000000u, 0, 0, NULL, ", c, StringComparison.Ordinal);
        Assert.Contains("TEX_NEVO.TIM", c, StringComparison.Ordinal);
        Assert.Contains($"const uint16_t g_FogImageCheck[2] = {{ {FogTexture.Clut()[15]}, ", c, StringComparison.Ordinal);
        Assert.Contains("{0, 0, 0}, 0, 0, 0, 0, 0, {0, 0, 0}, 0, 0, 0, 0, 0, 0, 0, 0, 0, NULL, 0x00000000u, 0, 0, NULL, ", c, StringComparison.Ordinal); // as outras salas: sem (e a câmera fixa, sem gatilhos)
    }

    [Fact]
    public void BudgetPaintsTheScreenOnceMore()
    {
        var input = new BudgetInput { ProjectionH = 256 };
        int Gpu(bool fog)
        {
            input.FogImage = fog;
            string v = Ps1Budget.Evaluate(input).Single(r => r.Name.StartsWith("Placa de vídeo", StringComparison.Ordinal)).Value;
            return int.Parse(v[1..v.IndexOf(' ', StringComparison.Ordinal)], System.Globalization.CultureInfo.InvariantCulture);
        }
        int off = Gpu(false), on = Gpu(true);
        // a tela inteira com textura: 320 x 240 x 4,75e-4 ≈ 36 linhas a mais
        Assert.InRange(on - off, 30, 42);
    }

    [AvaloniaFact]
    public void StudioPanelSavesTheRoomLayer()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.SwitchViewportRoom(2);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.SetFogImagePanel(true, (int)FogImageBlend.Subtrai, 5, -4);
        Assert.True(w.ApplyFogImage());
        WorldRoomDef corridor = w.WorldFromGraph().Rooms.Single(r => r.Id == 2);
        Assert.True(corridor.FogImage.Enabled);
        Assert.Equal(FogImageBlend.Subtrai, corridor.FogImage.Blend);
        Assert.Equal((5f, -4f), (corridor.FogImage.SpeedU, corridor.FogImage.SpeedV));
        w.SetFogImagePanel(true, (int)FogImageBlend.Subtrai, 500, 0); // vento demais: recusado
        Assert.False(w.ApplyFogImage());
        Assert.Equal(5f, w.WorldFromGraph().Rooms.Single(r => r.Id == 2).FogImage.SpeedU);
        // MVVM (T11.2): a tela é a FogImagePanel ligada ao view model; o que muda nela grava na sala
        // Distinct: a árvore lógica da janela chega ao painel da sala por dois caminhos (o mesmo objeto duas vezes)
        var panel = w.GetLogicalDescendants().OfType<Ps1Engine.Studio.Views.FogImagePanel>().Distinct().Single();
        Assert.Same(w.FogImageVm, panel.DataContext);
        var sv = panel.GetLogicalDescendants().OfType<NumericUpDown>().Distinct().Single(n => n.Name == "FogImgSvBox");
        Assert.Equal(-4m, sv.Value);
        sv.Value = 7;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(7f, w.WorldFromGraph().Rooms.Single(r => r.Id == 2).FogImage.SpeedV);
        // outra sala no Viewport: o painel mostra a dela
        w.SwitchViewportRoom(1);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(w.WorldFromGraph().Rooms.Single(r => r.Id == 1).FogImage.Enabled, w.FogImageVm!.Enabled);
        Assert.NotEqual(7m, sv.Value);
        w.Close();
    }
}
