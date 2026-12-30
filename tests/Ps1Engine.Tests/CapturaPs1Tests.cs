using System.Numerics;
using Ps1Engine.Core.Filme3d;
using Ps1Engine.Core.MathFix;
using Ps1Engine.Core.Ps2.Captura;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// 31/10 (item B da captura): o .SKEL32 do Modelo 3D (ou do FreeMoCap) vira clipe do personagem do PS1 pelo caminho do
/// Filme 3D. O esqueleto é o andar sintético do <see cref="Filme3dExemplo.AndarSkel32"/> (1 passada por segundo).
/// </summary>
public sealed class CapturaPs1Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "cap1_" + Guid.NewGuid().ToString("N"));

    public CapturaPs1Tests() => Directory.CreateDirectory(_dir);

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

    [Fact]
    public void OSkel32ELidoComoUmaTomadaSoComOCorpo()
    {
        string sk = Path.Combine(_dir, "andar.skel32");
        Filme3dExemplo.GravarSkel32(sk, 2);
        File.WriteAllText(Path.Combine(_dir, "manifesto.json"), """{"versao":1,"modo":1,"tipo":"modelo3d","altura_pessoa":1.62,"arquivos":[]}""");
        Psmov3d t = Psmov3d.Ler(sk);
        Assert.True(t.DoSkel32);
        Assert.Equal(61, t.Quadros.Count);
        Assert.InRange(t.Segundos, 2 - 1e-6, 2 + 1e-6);
        Assert.All(t.Quadros, q => Assert.NotNull(q.Corpo));
        Assert.All(t.Quadros, q => Assert.Null(q.Feicoes));
        Assert.Equal(0, t.AudioBytes);
        Assert.Equal(1.62f, Filme3dAssar.InfoDaTomada(t).AlturaAtorM, 3);
        // o arquivo que não é nem um nem outro continua recusado
        File.WriteAllBytes(Path.Combine(_dir, "x.bin"), new byte[40]);
        Assert.Throws<InvalidDataException>(() => Psmov3d.Ler(Path.Combine(_dir, "x.bin")));
    }

    [Fact]
    public void OAndarCapturadoTrocaOAndarDoJogadorDoPs1ComLacoEPassos()
    {
        List<SceneObject> objs = CharacterPresets.Create("Humano", Vector3.Zero);
        SceneObject root = objs[0];
        root.Name = "Jogador";
        root.Profile = new CharacterProfile { Role = CharacterRole.Jogador };
        CharacterBuilder.Save(_dir, objs, root);
        string sk = Path.Combine(_dir, "minha_passada.skel32");
        Filme3dExemplo.GravarSkel32(sk, 2);

        var arq = new Filme3dArquivo();
        Filme3dDef f = arq.Importar(_dir, sk);
        Assert.EndsWith(".skel32", f.Tomada, StringComparison.Ordinal);
        Assert.False(f.Rosto || f.Maos || f.Audio);
        Assert.Equal(CameraFilme.Jogo, f.Camera);
        f.ClipeNome = "andar";
        f.Fim = 1.0; // uma passada inteira: o laço
        arq.Salvar(_dir);
        var (erros, avisos) = arq.Validar(_dir);
        Assert.Empty(erros);
        Assert.Empty(avisos);

        CharacterBuildResult r = CharacterBuilder.Build(_dir);
        Assert.True(r.Ok, string.Join("\n", r.Problems));
        BakedClip andar = Assert.Single(r.Characters[0].Clips, c => c.Name == "andar");
        Assert.Equal(30, andar.Frames);
        Assert.True(andar.Loop, "o andar capturado perdeu o laço do andar que ele trocou");
        Assert.InRange(andar.Steps.Length, 2, 4); // os dois pés trocam de apoio uma vez cada
        // as pernas mexem de verdade: a coxa esquerda gira entre a frente e trás da passada
        var (rootL, objsL, _) = Filme3dPs1.Jogador(_dir)!.Value;
        var clipes = Filme3dPs1.Clipes(_dir, objsL, rootL, []);
        var (_, quadros) = Assert.Single(clipes);
        SceneObject coxa = objsL.First(o => o.Name == "CoxaE");
        float giro = Quaternios.Angulo(Quaternion.CreateFromRotationMatrix(quadros[7][coxa.Id]), Quaternion.CreateFromRotationMatrix(quadros[22][coxa.Id]));
        Assert.True(giro > 0.4f, $"a coxa quase não girou ({giro:0.000} rad)");
    }

    [Fact]
    public void AEmendaDoLacoEspalhaOSaltoPelosUltimosQuadros()
    {
        Guid id = Guid.NewGuid();
        var q = new List<Dictionary<Guid, Matrix4x4>>();
        for (int i = 0; i < 30; i++)
            q.Add(new() { [id] = Matrix4x4.CreateRotationZ(0.9f) * Matrix4x4.CreateRotationX(i * 0.05f) * Matrix4x4.CreateRotationY(i * 0.04f) * Matrix4x4.CreateTranslation(0, 0, i * 0.01f) });
        // o fim fica longe do começo (o começo já girado e os giros em dois eixos: a ordem da conta importa; com a ordem trocada o fim fica a 1,18 rad) e 29 cm: sem a emenda o laço pula
        List<Dictionary<Guid, Matrix4x4>> e = CharacterBuilder.Emendar(q);
        int k = Math.Min((int)MathF.Round(CharacterBuilder.EmendaSegundos * 30), 30 / 4);
        Quaternion Q(Matrix4x4 m) => Quaternion.CreateFromRotationMatrix(m);
        float antes = Quaternios.Angulo(Q(q[29][id]), Q(q[0][id]));
        float depois = Quaternios.Angulo(Q(e[29][id]), Q(e[0][id]));
        Assert.InRange(depois, 0, antes / (k + 1) + 1e-3f);
        Assert.InRange(Vector3.Distance(e[29][id].Translation, e[0][id].Translation), 0, 0.29f / (k + 1) + 1e-3f);
        // o começo não muda
        for (int i = 0; i < 30 - k; i++) Assert.Equal(q[i][id], e[i][id]);
    }
}
