using System.Numerics;
using Ps1Engine.Core.Assets.Compilers;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Etapa D: luz por sala (a conta do Studio = a do room_render.c em Q12; o padrão é a luz de sempre; predefinições;
/// ângulos) e os pedaços do cenário para o recorte pela câmera (cada objeto da cena, onde começam as primitivas dele no
/// TMD e a esfera que contém todos os vértices). No PS1: LIGHTTEST (comparado em Python com o rooms.json) e CULLTEST.
/// </summary>
public class RoomLightCullTests
{
    /// <summary>A conta do room_render.c (inteiros, Q12).</summary>
    private static (int R, int G, int B) GameShade(WorldLightDef l, byte r, byte g, byte b, Vector3 n)
    {
        RoomLightExport q = RoomLightExport.From(l);
        int nx = (int)MathF.Round(n.X * 4096), ny = (int)MathF.Round(n.Y * 4096), nz = (int)MathF.Round(n.Z * 4096);
        int d = Math.Clamp((nx * q.Direction[0] + ny * q.Direction[1] + nz * q.Direction[2]) >> 12, 0, 4096);
        int C(byte c, int i) => Math.Min(255, (c * (q.Ambient[i] + ((q.Color[i] * d) >> 12))) >> 12);
        return (C(r, 0), C(g, 1), C(b, 2));
    }

    [Fact]
    public void DefaultLightIsTheOldOneAndTheStudioMatchesTheGame()
    {
        var def = new WorldLightDef();
        RoomLightExport q = RoomLightExport.From(def);
        Assert.Equal(new short[] { 1241, -3310, -2069 }, q.Direction); // LIGHT_X/Y/Z do room_render.c
        Assert.Equal(new ushort[] { 2048, 2048, 2048 }, q.Ambient);   // 50%
        Assert.Equal(new ushort[] { 2048, 2048, 2048 }, q.Color);
        var rnd = new Random(7);
        foreach (var (name, light) in WorldLightDef.Presets)
        {
            Assert.Empty(light.Validate());
            for (int i = 0; i < 200; i++)
            {
                Vector3 n = Vector3.Normalize(new Vector3(rnd.NextSingle() * 2 - 1, rnd.NextSingle() * 2 - 1, rnd.NextSingle() * 2 - 1));
                byte r = (byte)rnd.Next(256), g = (byte)rnd.Next(256), b = (byte)rnd.Next(256);
                var studio = light.Shade(r, g, b, n);
                var game = GameShade(light, r, g, b, n);
                Assert.InRange(Math.Abs(studio.R - game.R), 0, 3);
                Assert.InRange(Math.Abs(studio.G - game.G), 0, 3);
                Assert.InRange(Math.Abs(studio.B - game.B), 0, 3);
            }
        }
        // o padrão é 50% + 50% do cosseno, como antes
        Vector3 toLight = def.DirectionVector();
        Assert.Equal(((byte)200, (byte)200, (byte)200), def.Shade(200, 200, 200, toLight));
        Assert.Equal(((byte)100, (byte)100, (byte)100), def.Shade(200, 200, 200, -toLight));
    }

    [Fact]
    public void AnglesAndValidation()
    {
        float[] d = WorldLightDef.FromAngles(120, 40);
        var l = new WorldLightDef { Direction = d };
        var (yaw, h) = l.Angles();
        Assert.Equal(120f, yaw, 2);
        Assert.Equal(40f, h, 2);
        Assert.True(d[1] < 0, "luz de cima tem Y negativo (Y para baixo)");
        Assert.NotEmpty(new WorldLightDef { Color = [10, 10] }.Validate());
        Assert.NotEmpty(new WorldLightDef { Ambient = [10, 300, 10] }.Validate());
        Assert.NotEmpty(new WorldLightDef { Direction = [0, 0, 0] }.Validate());
    }

    private static int I(string v) => int.Parse(v, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void RoomExportHasLightAndChunksThatCoverTheTmd()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            WorldBuildResult r = WorldBuilder.BuildIfPresent(proj)!;
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c"));
            // sala 1 com a luz padrão, sala 2 com "Noite azulada"
            Assert.Contains("{ {1241, -3310, -2069}, {2048, 2048, 2048}, {2048, 2048, 2048}, 0, { { {0, 0, 0}, 0, {0, 0, 0}, 0 } } }, 7, s_Room0_Chunks, 0, 0, 0, NULL, 0, 2u, 1, s_Room0_Interactions, ", c, StringComparison.Ordinal);
            RoomLightExport night = RoomLightExport.From(WorldLightDef.Presets.Single(p => p.Name == "Noite azulada").Light);
            Assert.Contains($"{{{night.Ambient[0]}, {night.Ambient[1]}, {night.Ambient[2]}}}, {{{night.Color[0]}, {night.Color[1]}, {night.Color[2]}}}, 0, {{ {{ {{0, 0, 0}}, 0, {{0, 0, 0}}, 0 }} }} }}, 4, s_Room1_Chunks, 0, 0, 0, NULL, 0, 0u, 0, NULL, ", c, StringComparison.Ordinal);
            // sala 3 (rua): 3 postes de 2 m com luz amarela de 5 m de alcance (posição e alcance em unidades, cor em Q12)
            Assert.Contains("3, { { {-3482, -2048, 1536}, 5120, {6144, 5120, 2457}, 0 }, { {3482, -2048, 5120}, 5120, {6144, 5120, 2457}, 0 }, { {-3482, -2048, 8704}, 5120, {6144, 5120, 2457}, 0 } } }", c, StringComparison.Ordinal);

            // os pedaços da sala 1 percorrem o TMD inteiro, na ordem, e cada esfera contém os vértices do seu pedaço
            byte[] tmd = File.ReadAllBytes(Path.Combine(proj, "assets", "models", "sala001.tmd"));
            int primTop = 12 + (int)BitConverter.ToUInt32(tmd, 12 + 16), nPrim = (int)BitConverter.ToInt32(tmd, 12 + 20);
            int vertTop = 12 + (int)BitConverter.ToUInt32(tmd, 12);
            var chunkLines = c[c.IndexOf("s_Room0_Chunks[", StringComparison.Ordinal)..];
            chunkLines = chunkLines[..chunkLines.IndexOf("};", StringComparison.Ordinal)];
            var chunks = System.Text.RegularExpressions.Regex.Matches(chunkLines, @"\{ (\d+), (\d+), 0, \{(-?\d+), (-?\d+), (-?\d+), 0\}, (\d+) \}")
                .Select(m => (Off: I(m.Groups[1].Value), Count: I(m.Groups[2].Value),
                    C: new Vector3(I(m.Groups[3].Value), I(m.Groups[4].Value), I(m.Groups[5].Value)), R: I(m.Groups[6].Value))).ToList();
            Assert.Equal(7, chunks.Count);
            int pos = primTop, prim = 0;
            foreach (var ch in chunks)
            {
                Assert.Equal(pos - primTop, ch.Off);
                for (int k = 0; k < ch.Count; k++, prim++)
                {
                    int ilen = tmd[pos + 1];
                    bool textured = (tmd[pos + 3] & 0xFC) == 0x24;
                    int vOff = textured ? 18 : 10;
                    for (int v = 0; v < 3; v++)
                    {
                        int vi = BitConverter.ToUInt16(tmd, pos + vOff + v * 2);
                        var p = new Vector3(BitConverter.ToInt16(tmd, vertTop + vi * 8), BitConverter.ToInt16(tmd, vertTop + vi * 8 + 2), BitConverter.ToInt16(tmd, vertTop + vi * 8 + 4));
                        Assert.True(Vector3.Distance(p, ch.C) <= ch.R + 1, $"vértice fora da esfera do pedaço em {ch.Off}");
                    }
                    pos += 4 + ilen * 4;
                }
            }
            Assert.Equal(nPrim, prim);

            // luz inválida no rooms.json: o build acusa
            string rooms = Path.Combine(proj, "rooms.json");
            File.WriteAllText(rooms, File.ReadAllText(rooms).Replace("\"color\": [\r\n          30,", "\"color\": [\r\n          300,", StringComparison.Ordinal)
                .Replace("\"color\": [\n          30,", "\"color\": [\n          300,", StringComparison.Ordinal));
            Assert.Contains(WorldBuilder.BuildIfPresent(proj)!.Problems, p => p.Contains("luz", StringComparison.Ordinal));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}
