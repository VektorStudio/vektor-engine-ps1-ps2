using System.Buffers.Binary;
using Ps1Engine.Core.Assets;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Hud;
using Ps1Engine.Core.Input;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Barra de vida e veneno do lado do Studio: hud.json → hud_data.c (o jogo usa só o estilo escolhido), o retrato
/// provisório (TIM 4 bits, 4 rostos) só com o Rosto e só ele no disco, e o veneno no perfil do personagem (até o C).
/// As contas da barra no PS1 são conferidas no emulador (HUDTEST, POISONTEST, HUDSHOT).
/// </summary>
public class GameHudTests
{
    [Fact]
    public void BuildWritesTheChosenStyleAndThePortraitOnlyForTheFace()
    {
        string proj = Path.Combine(Path.GetTempPath(), "proj_hud_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(proj);
        try
        {
            string portrait = Path.Combine(proj, "assets", "textures", "hud_rosto.tim");
            HudBuildResult r = GameHud.Build(proj);
            Assert.True(r.Ok);
            Assert.Contains("g_HudDefaultStyle = HUD_STYLE_ECG;", File.ReadAllText(Path.Combine(proj, "src", "hud_data.c")), StringComparison.Ordinal);
            Assert.False(File.Exists(portrait));                            // o ECG não precisa do retrato

            new HudFile { Style = HudStyle.Rosto }.Save(proj);
            Assert.True(GameHud.Build(proj).Ok);
            Assert.Contains("HUD_STYLE_ROSTO;", File.ReadAllText(Path.Combine(proj, "src", "hud_data.c")), StringComparison.Ordinal);
            byte[] tim = File.ReadAllBytes(portrait);                       // o Rosto ganha o provisório
            var (bpp, w, h, clutW, _) = VramAllocator.ReadTimGeometry(tim);
            Assert.Equal((4, 32, 32), (bpp, w, h)); // 128 pixels de 4 bits = 32 unidades de 16 bits
            Assert.InRange(clutW, 2, 16);

            new HudFile { Style = HudStyle.Orbe }.Save(proj);
            Assert.True(GameHud.Build(proj).Ok);
            Assert.Contains("HUD_STYLE_ORBE;", File.ReadAllText(Path.Combine(proj, "src", "hud_data.c")), StringComparison.Ordinal);
            Assert.Contains("\"style\": \"Orbe\"", File.ReadAllText(HudFile.PathIn(proj)), StringComparison.Ordinal);
            // o retrato do usuário não é sobrescrito nem apagado quando o estilo muda
            File.WriteAllBytes(portrait, tim[..^2].Concat(new byte[] { 1, 2 }).ToArray());
            GameHud.Build(proj);
            Assert.Equal(new byte[] { 1, 2 }, File.ReadAllBytes(portrait)[^2..]);

            File.WriteAllText(HudFile.PathIn(proj), "{ \"version\": 1, \"style\": \"Vitral\" }");
            Assert.False(GameHud.Build(proj).Ok);
        }
        finally
        {
            Directory.Delete(proj, true);
        }
    }

    [Fact]
    public void ThePortraitGoesToTheDiscOnlyWithTheFaceStyle()
    {
        string proj = Path.Combine(Path.GetTempPath(), "proj_hudcd_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(proj);
        try
        {
            new HudFile { Style = HudStyle.Rosto }.Save(proj);
            Assert.True(GameHud.Build(proj).Ok);
            string onCd = Path.Combine(proj, "cd", "ASSETS", "TEXTURES", "HUD_ROST.TIM");
            AssetStageResult a = AssetCdStager.Stage(proj);
            Assert.True(a.Success, string.Join("; ", a.Errors));
            Assert.True(File.Exists(onCd));
            Assert.Contains(AssetCdStager.TextureInputs(proj), t => t.CdName == "HUD_ROST.TIM");

            // outro estilo: o retrato fica na pasta do projeto, sai do disco (a cópia do build antigo também) e da VRAM
            new HudFile { Style = HudStyle.Ecg }.Save(proj);
            AssetStageResult b = AssetCdStager.Stage(proj);
            Assert.True(b.Success, string.Join("; ", b.Errors));
            Assert.False(File.Exists(onCd));
            Assert.True(File.Exists(Path.Combine(proj, "assets", "textures", "hud_rosto.tim")));
            Assert.DoesNotContain(b.Staged, s => s.CdPath.Contains("HUD_ROST", StringComparison.Ordinal));
            Assert.DoesNotContain(AssetCdStager.TextureInputs(proj), t => t.CdName == "HUD_ROST.TIM");
            Assert.DoesNotContain(b.Vram!.Placements, pl => pl.Name == "HUD_ROST.TIM");
        }
        finally
        {
            Directory.Delete(proj, true);
        }
    }

    [Fact]
    public void DefaultPortraitsAreFourDifferentFacesWithTransparentBackground()
    {
        RgbaColor[] px = GameHud.DefaultPortraits();
        Assert.Equal(128 * 32, px.Length);
        Assert.Equal(0, px[0].A); // canto transparente
        var frames = Enumerable.Range(0, 4).Select(f =>
            string.Concat(Enumerable.Range(0, 32 * 32).Select(i => { RgbaColor c = px[(i / 32) * 128 + f * 32 + i % 32]; return $"{c.R},{c.G},{c.B},{c.A};"; }))).ToList();
        Assert.Equal(4, frames.Distinct().Count());
        int colors = px.Select(c => (c.R, c.G, c.B, c.A)).Distinct().Count();
        Assert.InRange(colors, 2, 16); // cabe numa paleta de 4 bits
        // o rosto morto é cinza (sem a cor de pele viva)
        Assert.DoesNotContain(Enumerable.Range(0, 32 * 32).Select(i => px[(i / 32) * 128 + 96 + i % 32]), c => c is { R: 220, G: 170, B: 130 });
    }

    [Fact]
    public void TheStyleCannotBeChangedDuringTheGame()
    {
        // o jogo usa só o estilo escolhido: não há mais a ação de trocar, e o SELECT sozinho não faz nada
        Assert.Equal(-1, GameControls.ActionIndex("HUD_ESTILO"));
        ControlsFile f = ControlsFile.Defaults();
        Assert.False(f.Bindings.ContainsKey("HUD_ESTILO"));
        int title = GameControls.ActionIndex("TITULO");
        Assert.Equal(GameControls.Actions.Length - 4, GameControls.ActionIndex("INTERAGIR")); // igual ao enum do C: ACT_INTERAGIR, ACT_LANTERNA, ACT_PULAR, ACT_FOTO, ACT_COUNT
        Assert.Equal(0u, GameControls.Resolve(f, new PadSnapshot(PadButton.Select)).Held);
        Assert.NotEqual(0u, GameControls.Resolve(f, new PadSnapshot(PadButton.Select | PadButton.Start)).Held & (1u << title));
        Assert.DoesNotContain("HUD_ESTILO", GameControls.Generate(f), StringComparison.Ordinal);
        string root = WorldRoomsCodegenTests.RepoRoot();
        Assert.DoesNotContain("HUD_ESTILO", File.ReadAllText(Path.Combine(root, "engines", "ps1", "include", "input_map.h")), StringComparison.Ordinal);
        Assert.DoesNotContain("HUD_NextStyle", File.ReadAllText(Path.Combine(root, "engines", "ps1", "src", "main.c")), StringComparison.Ordinal);

        // o controls.json antigo, com a ação, ainda abre (a ação é ignorada)
        string proj = Path.Combine(Path.GetTempPath(), "proj_ctl_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(proj);
        try
        {
            File.Copy(Path.Combine(root, "projects", "MeuJogoPS1", "controls.json"), ControlsFile.PathIn(proj));
            ControlsFile old = ControlsFile.LoadOrDefaults(proj);
            Assert.False(old.Bindings.ContainsKey("HUD_ESTILO"));
            Assert.Equal(GameControls.Actions.Length, old.Bindings.Count);
        }
        finally
        {
            Directory.Delete(proj, true);
        }
    }

    [Fact]
    public void PoisonIsPartOfTheProfileAndReachesTheC()
    {
        Assert.Contains("veneno", string.Join(";", new CharacterProfile { PoisonSeconds = 40 }.Validate()), StringComparison.Ordinal);
        Assert.Empty(new CharacterProfile { PoisonSeconds = 6 }.Validate());
        List<SceneObject> spider = CharacterPresets.Create("Aranha gigante", System.Numerics.Vector3.Zero);
        Assert.Equal(6f, spider[0].Profile!.PoisonSeconds);
        Assert.Equal(0f, CharacterPresets.Create("Cão monstro", System.Numerics.Vector3.Zero)[0].Profile!.PoisonSeconds);
        var problems = new List<string>();
        BakedCharacter baked = CharacterBuilder.Bake(spider, spider[0], problems);
        Assert.Empty(problems);
        string c = CharacterBuilder.Generate([baked]);
        Assert.Contains(", 6000 } }", c, StringComparison.Ordinal); // poison_ms no fim do perfil
    }
}
