using System.Numerics;
using Ps1Engine.Core.Filme3d;
using Ps1Engine.Core.Ps2.Captura;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// 31/10 (DT-334, item C da captura): o ator anda. A tomada sintética com <c>andaM</c> leva a lente e os 32 pontos na
/// imagem (a projeção exata), com o ator andando 1 m de lado enquanto a câmera do ARCore gira em volta do ponto de
/// partida. A conta do quadril pela imagem tem de achar onde ele estava, a distância do celular sai medida e o clipe do
/// PS1 leva o andar (só no filme com cena).
/// </summary>
public sealed class QuadrilAndaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "anda_" + Guid.NewGuid().ToString("N"));

    public QuadrilAndaTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // o antivírus segurando um arquivo: a pasta temporária fica
        }
    }

    private string Tomada(float anda)
    {
        string p = Path.Combine(_dir, anda > 0 ? "anda.psmov3d" : "parado.psmov3d");
        Filme3dExemplo.Gravar(p, 4.0, anda);
        return p;
    }

    [Fact]
    public void ALenteEmPeEAMesmaDoSensorGirada()
    {
        Psmov3d t = Psmov3d.Ler(Tomada(1));
        LenteEmPe l = QuadrilPelaImagem.Lente(t)!.Value;
        // um raio da câmera em pé (x, y normalizados) e o pixel em pé; o mesmo pixel no sensor pelo giro de 90° do
        // Android (em pé (x', y') = (A − v, u)) tem de dar o raio girado: sensor (y, −x)
        foreach (var (x, y) in new[] { (0.1, -0.2), (-0.3, 0.25), (0.0, 0.0) })
        {
            double xe = l.Fx * x + l.Cx, ye = l.Fy * y + l.Cy;
            double u = ye, v = Filme3dExemplo.SensorAltura - xe;
            Assert.Equal(y, (u - Filme3dExemplo.LenteCx) / Filme3dExemplo.LenteFx, 9);
            Assert.Equal(-x, (v - Filme3dExemplo.LenteCy) / Filme3dExemplo.LenteFy, 9);
        }
        Assert.Equal(Filme3dExemplo.SensorAltura, l.Largura);
        Assert.Null(QuadrilPelaImagem.Lente(Psmov3d.Ler(Tomada(0)))); // a tomada antiga não tem a lente
    }

    [Fact]
    public void AContaAchaOQuadrilEmCadaQuadro()
    {
        Psmov3d t = Psmov3d.Ler(Tomada(1));
        LenteEmPe l = QuadrilPelaImagem.Lente(t)!.Value;
        foreach (int i in (int[])[0, 40, 120])
        {
            QuadroFilme3d q = t.Quadros[i];
            Vector3 T = QuadrilPelaImagem.Medir(q.Corpo!, q.Imagem!, l)!.Value;
            // o quadril no mundo: a câmera mais o quadril visto por ela (o giro da imagem em pé)
            var (cp, cq) = q.Camera!.Value;
            Quaternion rz = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Filme3dExemplo.Rotacao * MathF.PI / 180f);
            Vector3 mundo = cp + Vector3.Transform(T, Quaternion.Normalize(cq * rz));
            Vector3 certo = Filme3dExemplo.QuadrilNoMundo(q.T, 4.0, 1);
            Assert.True(Vector3.Distance(mundo, certo) < 0.002f, $"quadro {i}: {mundo} em vez de {certo}");
        }
        // poucos pontos visíveis: sem conta
        var pouco = t.Quadros[0].Imagem!.Select((p, k) => k < 4 ? p : (p.X, p.Y, 0f)).ToArray();
        Assert.Null(QuadrilPelaImagem.Medir(t.Quadros[0].Corpo!, pouco, l));
    }

    [Fact]
    public void OAtorAndaNoAssadoEADistanciaSaiMedida()
    {
        var f = new Filme3dDef { Nome = "anda", Tomada = "anda.psmov3d", Camera = CameraFilme.Celular, Suavizar = false };
        Filme3dAssado a = Filme3dAssar.Assar(Psmov3d.Ler(Tomada(1)), f, ModoVideo.Ntsc);
        Assert.True(a.TemTranslacao);
        float d0 = Vector3.Distance(Filme3dExemplo.Camera(0, 4).Pos, new Vector3(0, Filme3dExemplo.AlturaQuadril, 0));
        Assert.InRange(a.DistanciaMedida!.Value, d0 - 0.005f, d0 + 0.005f);
        Assert.InRange(a.Quadros[0].Desloca.Length(), 0, 0.002f);
        // no fim, 1 m de lado (o personagem tem a altura do ator: a escala é 1)
        Assert.InRange(a.Quadros[^1].Desloca.Length(), 0.97f, 1.0f);
        Assert.InRange(MathF.Abs(a.Quadros[^1].Desloca.Y), 0, 0.005f);
        // a câmera da cena fica onde o celular estava (o ator no começo na origem): a mesma distância medida
        Assert.InRange((a.Quadros[0].CamPos - new Vector3(0, a.Quadros[0].CamPos.Y, 0)).Length(), 0, 3);
        // a validação não pede mais a distância
        var arq = new Filme3dArquivo { Filmes = [f] };
        Assert.Empty(arq.Validar(_dir).Erros);
        // a tomada antiga (sem os pontos): o ator no lugar, com o aviso
        var g = new Filme3dDef { Nome = "parado", Tomada = "parado.psmov3d", Camera = CameraFilme.Jogo };
        Filme3dAssado b = Filme3dAssar.Assar(Psmov3d.Ler(Tomada(0)), g, ModoVideo.Ntsc);
        Assert.False(b.TemTranslacao);
        Assert.Contains(b.Avisos, x => x.Contains("lente", StringComparison.Ordinal));
        Assert.All(b.Quadros, q => Assert.Equal(Vector3.Zero, q.Desloca));
        // desligado pelo filme: no lugar, sem aviso
        Filme3dDef desligado = f.Clone();
        desligado.AtorAnda = false;
        desligado.DistanciaM = 2.5f; // sem a medida, a câmera pelo celular volta a pedir a distância
        Assert.False(Filme3dAssar.Assar(Psmov3d.Ler(Tomada(1)), desligado, ModoVideo.Ntsc).TemTranslacao);
    }

    [Fact]
    public void OClipeDoPs1AndaSoNoFilmeComCena()
    {
        List<SceneObject> objs = CharacterPresets.Create("Humano", Vector3.Zero);
        SceneObject root = objs[0];
        root.Name = "Jogador";
        root.Profile = new CharacterProfile { Role = CharacterRole.Jogador };
        CharacterBuilder.Save(_dir, objs, root);
        Tomada(1);
        var f = new Filme3dDef { Nome = "anda", Tomada = "anda.psmov3d", Camera = CameraFilme.Celular };
        new Filme3dArquivo { Filmes = [f] }.Salvar(_dir);
        var (r, o, _) = Filme3dPs1.Jogador(_dir)!.Value;
        SceneObject quadril = o.First(x => x.Name == "Quadril");
        var (_, q) = Assert.Single(Filme3dPs1.Clipes(_dir, o, r, []));
        float anda = Vector3.Distance(q[0][quadril.Id].Translation, q[^1][quadril.Id].Translation);
        Assert.InRange(anda, 0.9f, 1.1f);
        // o mesmo filme como clipe do personagem (com o nome do clipe): no lugar
        f.ClipeNome = "andar_capturado";
        new Filme3dArquivo { Filmes = [f] }.Salvar(_dir);
        var (_, q2) = Assert.Single(Filme3dPs1.Clipes(_dir, o, r, []));
        Assert.InRange(Vector3.Distance(q2[0][quadril.Id].Translation, q2[^1][quadril.Id].Translation), 0, 0.1f);
    }

    [Fact]
    public void AAnaliseUsaOQuadrilQueAnda()
    {
        var f = new Filme3dDef { Nome = "anda", Tomada = "anda.psmov3d", Camera = CameraFilme.Celular };
        Filme3dAssado a = Filme3dAssar.Assar(Psmov3d.Ler(Tomada(1)), f, ModoVideo.Ntsc);
        var (q, r) = AnaliseMovimento.Analisar(a);
        Assert.False(r.NoLugar);
        Assert.DoesNotContain("esteira", r.Texto(), StringComparison.Ordinal);
        // o pé andou junto com o quadril (1 m de lado)
        Assert.InRange(MathF.Abs(q[^1].Pe[0].X - q[0].Pe[0].X), 0.8f, 1.2f);
    }
}
