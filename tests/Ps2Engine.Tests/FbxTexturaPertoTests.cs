using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// 11/11/2026 (o bloco S, o Characters PSX): o FBX cita a textura por um caminho da máquina do autor
/// ("<AUTHOR_HOME>\...\Textures\Character_Male_37.png"); no pacote, o modelo fica em Extras/Male e a textura em Textures,
/// irmã de Extras. A busca acha pelo nome exato do arquivo até a pasta avó, e não pega uma imagem de nome parecido.
/// </summary>
public sealed class FbxTexturaPertoTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("fbxtex_").FullName;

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

    [Fact]
    public void AchaATexturaNaPastaIrmaDaAvo()
    {
        string modelos = Path.Combine(_dir, "Characters_Extras", "Extras", "Male");
        string texturas = Path.Combine(_dir, "Characters_Extras", "Textures");
        Directory.CreateDirectory(modelos);
        Directory.CreateDirectory(texturas);
        byte[] certa = [1, 2, 3, 4];
        File.WriteAllBytes(Path.Combine(texturas, "Character_Male_37.png"), certa);
        File.WriteAllBytes(Path.Combine(texturas, "Character_Male_37_01.png"), [9, 9]); // nome parecido: não serve
        var avisos = new List<string>();
        byte[]? achada = Ps2Fbx.ImagemPerto(modelos, [@"<AUTHOR_HOME>\Paquete\Characters_psx\Textures\Character_Male_37.png"],
            "Character_Male_37.png", avisos);
        Assert.Equal(certa, achada);
        Assert.Empty(avisos);
        Assert.Null(Ps2Fbx.ImagemPerto(modelos, [@"C:\x\Nao_Existe.png"], "Nao_Existe.png", avisos));
    }
}
