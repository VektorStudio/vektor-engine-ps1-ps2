using Ps1Engine.Core.Ps2.Modelagem;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A captura pela webcam no PS2 (item 14 do pedido 2): o .bvh de exemplo do tools/captura_webcam (o braço esquerdo
/// subindo) passa pelo retarget da aba de modelagem para o corpo base dos modelos padrão (o .glb do MakeHuman): o braço
/// esquerdo da captura cai no braço esquerdo do esqueleto e o .glb sai com a animação.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2CapturaWebcamTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2cap_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2CapturaWebcamTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static string Repo(string rel)
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            string f = Path.Combine(d.FullName, rel);
            if (File.Exists(f)) return f;
        }
        throw new FileNotFoundException(rel);
    }

    [Fact]
    public void ACapturaDaWebcamPassaParaOEsqueletoDoPs2()
    {
        string alvo = Repo(Path.Combine("tools", "modelos_padrao", "corpo_m_1200.glb"));
        string bvh = Repo(Path.Combine("tools", "captura_webcam", "exemplo_braco.bvh"));
        string saida = Path.Combine(_dir, "corpo_com_captura.glb");
        RetargetResultado r = Retarget.Arquivo(alvo, bvh, saida, nomeNovo: "captura");
        Assert.True(File.Exists(saida));
        Assert.Contains(r.Clipes, c => c.Nome == "captura");
        // o braço esquerdo do esqueleto do MakeHuman recebe o braço esquerdo da captura
        string braco = r.Mapa.Keys.First(k => Retarget.Papel(k) == "braco" && Retarget.Lado(k) == 'E');
        Assert.Equal("LeftArm", r.Mapa[braco]);
        EsqueletoAnim lido = Retarget.Ler(saida);
        Assert.Contains(lido.Clipes, c => c.Nome == "captura" && c.R.Length >= 30);
    }
}
