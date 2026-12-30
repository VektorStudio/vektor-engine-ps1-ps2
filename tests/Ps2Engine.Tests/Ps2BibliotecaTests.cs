using System.Numerics;
using System.Text.Json;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// S3 (11/11/2026): o modelo da biblioteca da engine (biblioteca/pacotes, a mesma do PS1) como objeto de um jogo de PS2. Um
/// pacote de mentira com um cubo de 2 m com textura: vendável, entra com os 12 triângulos, a textura e o crédito no
/// creditos_biblioteca.json; sem a licença comercial, a importação é recusada, a não ser que o jogo aceite de propósito.
/// </summary>
public sealed class Ps2BibliotecaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2bib_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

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

    private ModeloBiblioteca Pacote(string nome, bool comercial)
    {
        string pac = Path.Combine(_dir, "biblioteca", nome);
        Directory.CreateDirectory(Path.Combine(pac, BibliotecaModelos.TexturasFolder));
        var cubo = new SceneObject { Name = "Cubo", Mesh = Primitives.Cube(2), Position = new Vector3(0, -1, 0) };
        SceneFile.SaveObjects([cubo], Path.Combine(pac, "Cubo" + Prefabs.Extension));
        using (var bmp = new SKBitmap(8, 8))
        {
            bmp.Erase(new SKColor(200, 30, 30));
            using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(pac, BibliotecaModelos.TexturasFolder, "vermelho.png"), png.ToArray());
        }
        var lidos = SceneFile.Load(Path.Combine(pac, "Cubo" + Prefabs.Extension));
        File.WriteAllText(Path.Combine(pac, "Cubo" + BibliotecaModelos.TexturasSufixo),
            JsonSerializer.Serialize(new Dictionary<string, string> { [lidos[0].Id.ToString()] = BibliotecaModelos.TexturasFolder + "/vermelho.png" }));
        BibliotecaModelos.GravarPacote(pac, new BibliotecaModelos.PacoteInfo(comercial, comercial ? "Cubos, de Fulano" : ""));
        return BibliotecaModelos.Listar(Path.Combine(_dir, "biblioteca")).Single(m => m.Pacote == nome);
    }

    [Fact]
    public void OModeloDaBibliotecaEntraComATexturaEOCreditoEOSemLicencaERecusado()
    {
        Directory.CreateDirectory(_dir);
        string p = Ps2Projeto.Criar(_f, _dir, "JogoBib");
        ModeloBiblioteca vende = Pacote("Vende", true);
        Assert.Equal(12, BibliotecaModelos.Malhas(vende).Sum(m => m.Triangles.Count));
        Assert.NotNull(BibliotecaModelos.Malhas(vende)[0].SourceImage);
        Ps2Importacao r = Ps2Importar.DaBiblioteca(p, vende);
        Assert.Equal(12, r.Triangulos);
        Assert.Equal(1, r.Texturas);
        Assert.Contains("Cubos, de Fulano", File.ReadAllText(Path.Combine(p, BibliotecaModelos.CreditosArquivo)));
        ModeloBiblioteca naoVende = Pacote("NaoVende", false);
        Assert.Throws<InvalidOperationException>(() => Ps2Importar.DaBiblioteca(p, naoVende));
        // o mesmo nome de objeto não entra duas vezes (como a importação de arquivo); tirado o primeiro, entra aceitando o risco
        Assert.Throws<IOException>(() => Ps2Importar.DaBiblioteca(p, naoVende, permitirSemLicenca: true));
        Directory.Delete(r.Pasta, true);
        Assert.Equal(12, Ps2Importar.DaBiblioteca(p, naoVende, permitirSemLicenca: true).Triangulos);
    }
}
