using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Producao.Editor;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using SkiaSharp;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O corpo do PS1 com textura (27/10): o personagem da IA (o boneco do executor falso) vai para o PS1 com a textura da
/// IA e a UV de cada triângulo, os com textura primeiro em cada peça; a UV aponta para a cor certa da textura (a cor do
/// triângulo, que veio da mesma vista, bate com a textura na UV e não bate com ela de cabeça para baixo); e o
/// characters_data.c sai com a tabela do corpo (g_CharSkins) que o PELETEST do jogo confere.
/// </summary>
[Collection("Studio")]
public sealed class PeleTexturaPs1Tests
{
    private static PersonagemEditavel Boneco() =>
        PersonagemEditavel.DeIa(IaHumano.Preparar(IaExecutorFalso.MalhaBoneco(), IaExecutorFalso.Imagem(512, false), "Humano", "Boneco", 1.75f));

    [Fact]
    public void OPersonagemDaIaLevaATexturaDoCorpo()
    {
        var (objs, info) = ConstrucaoConsole.Ps1(Boneco());
        Assert.NotNull(info.Corpo);
        Assert.Equal(ConstrucaoConsole.NomeTexturaCorpo("Boneco"), objs[0].Profile?.CorpoTextura);
        Assert.Contains(info.Avisos, a => a.Contains("corpo do PS1 com textura", StringComparison.Ordinal));
        int comUv = 0;
        foreach (SceneObject o in objs.Skip(1).Where(o => o.Name != "Cabeça"))
        {
            List<MeshTriangle> t = o.Mesh.Triangles;
            int fim = t.FindIndex(x => x.Uv == null);
            if (fim < 0) fim = t.Count;
            Assert.All(t.Skip(fim), x => Assert.Null(x.Uv)); // depois do 1º liso, só lisos
            comUv += fim;
        }
        Assert.True(comUv > 100, $"só {comUv} triângulos com textura fora da cabeça");
        // sem o corpo, nada muda (o liso de sempre)
        var (lisos, info2) = ConstrucaoConsole.Ps1(Boneco(), corpo: false);
        Assert.Null(info2.Corpo);
        Assert.Null(lisos[0].Profile?.CorpoTextura);
    }

    [Fact]
    public void AUvApontaParaACorDoTriangulo()
    {
        PersonagemEditavel p = Boneco();
        var (objs, info) = ConstrucaoConsole.Ps1(p);
        using SKBitmap tex = SKBitmap.Decode(info.Corpo!);
        double certo = 0, virado = 0;
        int n = 0;
        foreach (MeshTriangle t in objs.SelectMany(o => o.Mesh.Triangles).Where(t => t.Uv != null))
        {
            TriangleUv uv = t.Uv!.Value;
            System.Numerics.Vector2 c = (uv.A + uv.B + uv.C) / 3;
            SKColor a = tex.GetPixel(Math.Clamp((int)(c.X * tex.Width), 0, tex.Width - 1), Math.Clamp((int)(c.Y * tex.Height), 0, tex.Height - 1));
            SKColor v = tex.GetPixel(Math.Clamp((int)(c.X * tex.Width), 0, tex.Width - 1), Math.Clamp((int)((1 - c.Y) * tex.Height), 0, tex.Height - 1));
            certo += Math.Abs(a.Red - t.R) + Math.Abs(a.Green - t.G) + Math.Abs(a.Blue - t.B);
            virado += Math.Abs(v.Red - t.R) + Math.Abs(v.Green - t.G) + Math.Abs(v.Blue - t.B);
            n++;
        }
        Assert.True(n > 100);
        Assert.True(certo < virado * 0.7, $"a cor na UV não bate mais que a virada: {certo / n:0.0} contra {virado / n:0.0} por triângulo");
    }

    [Fact]
    public void OCharactersDataSaiComACorpoDoPersonagem()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            string arq = ConstrucaoConsole.SalvarPs1(proj, Boneco(), out ConstrucaoResultado info);
            string nome = ConstrucaoConsole.NomeTexturaCorpo("Boneco");
            Assert.True(File.Exists(Ps1Engine.Core.Textures.TextureLibrary.PathFor(proj, nome)));
            CharacterBuildResult r = CharacterBuilder.Build(proj);
            Assert.True(r.Ok, string.Join("\n", r.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "characters_data.c"));
            Assert.Contains("const CharSkin g_CharSkins[1]", c, StringComparison.Ordinal);
            Assert.Contains("const uint32_t g_CharSkinCount = 1;", c, StringComparison.Ordinal);
            Assert.Contains(r.Log, l => l.Contains("o corpo com textura", StringComparison.Ordinal));
            Assert.True(File.Exists(arq));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}
