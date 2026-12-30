using Ps1Engine.Core.Sprites;
using Avalonia.Headless.XUnit;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O sprite de um modelo 3D sem o Blender (22/10): o .glb com esqueleto do repositório (o personagem de teste da engine do
/// PS2) desenhado pelo Studio em 8 direções, com a mesma escala em todos os quadros, fundo transparente e os sprites do
/// projeto montados pelo mesmo Montar do caminho do Blender; e o botão da aba 🎭 Sprites.
/// </summary>
[Collection("Studio")]
public sealed class SpriteDesenho3dTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "desenho3d_" + Guid.NewGuid().ToString("N")[..8]);

    public SpriteDesenho3dTests() => Directory.CreateDirectory(_dir);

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

    private static string Glb => Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "engines", "ps2", "modelo3d", "teste", "personagem_teste.glb");

    [Fact]
    public void TheModelIsDrawnInEightDirectionsWithoutBlender()
    {
        string png = Path.Combine(_dir, "png");
        var o = new Render3dOpcoes(8, 2, 32, 48, 15);
        var log = new List<string>();
        double escala = SpriteDesenho3d.DesenharPngs(Glb, png, o, log.Add);
        Assert.InRange(escala, 1.6, 2.6);                                  // o personagem do jogo tem 1,70 m (a altura do quadro, com a folga)
        string[] arqs = Directory.GetFiles(png, "*.png");
        var anims = arqs.Select(a => Path.GetFileName(a).Split("__")[0]).Distinct().ToList();
        Assert.Equal(anims.Count * 8 * 2, arqs.Length);                    // cada animação, 8 direções, 2 quadros
        // o tamanho do desenho (4 vezes o quadro), o fundo transparente e o personagem no meio
        ImagemRgba frente = ImagemRgba.Abrir(Path.Combine(png, $"{anims[0]}__0__000.png"));
        Assert.Equal((32 * SpriteRender3d.Super, 48 * SpriteRender3d.Super), (frente.Largura, frente.Altura));
        int opacos = frente.Px.Count(c => c.A == 255);
        Assert.True(opacos > frente.Px.Length / 20, $"o personagem aparece ({opacos} pixels)");
        Assert.Equal(0, frente[0, 0].A);
        Assert.True(frente[frente.Largura / 2, frente.Altura / 2].A == 255 || opacos > frente.Px.Length / 10);
        // de lado (90 graus) o desenho é outro; o de costas é o espelho da silhueta do de frente
        ImagemRgba lado = ImagemRgba.Abrir(Path.Combine(png, $"{anims[0]}__2__000.png"));
        int diferentes = frente.Px.Zip(lado.Px).Count(p => (p.First.A == 255) != (p.Second.A == 255));
        Assert.True(diferentes > 50, $"de lado a silhueta muda ({diferentes} pixels)");
        Assert.Contains(log, l => l.StartsWith("DESENHO3D ESCALA", StringComparison.Ordinal));

        // os sprites do projeto (DT-340): uma pasta por animação com as 8 direções juntas (2 quadros cada), o sprite.json
        // com direcoes = 8, e o Ps1Sprites escreve as direções na tabela do jogo
        List<Render3dSprite> feitos = SpriteDesenho3d.Gerar(Glb, _dir, "boneco", o);
        Assert.Equal(anims.Count, feitos.Count);
        Assert.All(feitos, f => Assert.Equal(16, Directory.GetFiles(f.Pasta, "*.png").Length));
        Assert.All(feitos, f => Assert.Equal("d0,d1,d2,d3,d4,d5,d6,d7", f.Direcao));
        var avisos = new List<string>();
        SpriteInfo info = SpriteInfo.Ler(feitos[0].Pasta, avisos);
        Assert.Empty(avisos);
        Assert.Equal(8, info.Direcoes);
        Assert.InRange(info.Altura, 1.6f, 2.6f);
        Assert.True(File.Exists(Path.Combine(_dir, "assets", "sprites", "boneco_render3d.json")));
        // o atlas do PS1 monta com esses quadros (32x48, 15 cores): 8 direções x 2 quadros num atlas só
        Assert.True(SpriteAtlas.DaPasta(feitos[0].Pasta).Quadros.Count == 16);
        var problemas = new List<string>();
        Assert.Equal(feitos.Count, Ps1Sprites.Gerar(_dir, problemas));
        string dados = File.ReadAllText(Path.Combine(_dir, "src", "sprites_data.c"));
        Assert.Contains(", 16, s_spr0_ret, ", dados, StringComparison.Ordinal);
        Assert.Contains("SPR1_CILINDRICO, 8 },", dados, StringComparison.Ordinal);
        // --separar: uma pasta por direção, como antes
        List<Render3dSprite> separados = SpriteDesenho3d.Gerar(Glb, _dir, "solto", o with { Separar = true });
        Assert.Equal(anims.Count * 8, separados.Count);
        Assert.Contains(separados, f => f.Direcao == "d0" && f.Angulo == 0);
        Assert.Throws<ArgumentException>(() => SpriteDesenho3d.DesenharPngs(Glb, png, o with { Anims = ["nao_existe"] }));
    }

    [AvaloniaFact]
    public void TheSpritesTabMakesSpritesFromAModel()
    {
        var vm = new SpritesViewModel(() => _dir) { NovoNome = "guarda", Largura = 24, Altura = 32, OitoDirecoes = false, Quadros3d = 1 };
        int n = vm.GerarDeModelo(Glb);
        Assert.True(n >= 1, vm.Status);                                    // ao menos uma animação (as 2 direções juntas)
        Assert.Contains("desenhados no Studio", vm.Status, StringComparison.Ordinal);
        Assert.Contains(vm.Sprites, s => s.StartsWith("guarda_", StringComparison.Ordinal));
        Assert.Equal(2, SpriteInfo.Ler(Path.Combine(_dir, "assets", "sprites", vm.Sprites.First(s => s.StartsWith("guarda_", StringComparison.Ordinal))), []).Direcoes);
        Assert.Equal(2, vm.Quadros.Count);                                 // 1 quadro em cada uma das 2 direções
        Assert.Equal((24, 32), (ImagemRgba.Abrir(Directory.GetFiles(Path.Combine(_dir, "assets", "sprites", vm.Escolhido!), "*.png")[0]).Largura,
            ImagemRgba.Abrir(Directory.GetFiles(Path.Combine(_dir, "assets", "sprites", vm.Escolhido!), "*.png")[0]).Altura));
    }
}
