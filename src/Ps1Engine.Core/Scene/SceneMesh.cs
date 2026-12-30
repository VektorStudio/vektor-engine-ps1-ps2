using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// Triângulo de uma malha da cena: índices de vértice e cor da face (RGB 0..255, flat como no TMD). <see cref="Uv"/>
/// opcional: a coordenada de textura de cada canto, feita à mão (ilhas de UV); sem ela, a textura é projetada pelo mundo.
/// </summary>
public readonly record struct MeshTriangle(int I0, int I1, int I2, byte R, byte G, byte B)
{
    /// <summary>UV própria dos três cantos (0..1 da textura; U para a direita, V para baixo). null = projeção automática.</summary>
    public TriangleUv? Uv { get; init; }

    /// <summary>Textura própria desta face (nome curto TIM; null = usa a textura do objeto).</summary>
    public string? TextureName { get; init; }

    /// <summary>
    /// HE1 (21/11): a cor de cada canto (RGB 0..255), a luz assada por vértice do mapa e dos props importados. null = a cor
    /// da face (<see cref="R"/>, <see cref="G"/>, <see cref="B"/>, que segue sendo a média dos cantos para quem desenha
    /// flat, como o PS1). Quem troca a ordem dos cantos (I1 com I2) troca também estas, como a <see cref="Uv"/>.
    /// </summary>
    public TriangleCores? Cores { get; init; }
}

/// <summary>A cor dos três cantos de um triângulo (HE1), na ordem I0, I1 e I2.</summary>
public readonly record struct TriangleCores(CorCanto A, CorCanto B, CorCanto C)
{
    /// <summary>A mesma troca dos cantos que vira a face (I1 com I2).</summary>
    public TriangleCores Flipped() => new(A, C, B);
}

/// <summary>A cor de um canto (RGB 0..255).</summary>
public readonly record struct CorCanto(byte R, byte G, byte B);

/// <summary>
/// UV dos cantos de um triângulo, em fração da textura (0..1; U para a direita, V para baixo, como a TIM). No PS1 a UV
/// é um byte por eixo dentro da página de textura: <see cref="ToByte"/> converte (centro do texel, até 255).
/// </summary>
public readonly record struct TriangleUv(Vector2 A, Vector2 B, Vector2 C)
{
    /// <summary>
    /// UV de um arquivo importado para a página: o triângulo é deslocado por números inteiros para começar dentro de
    /// 0..1 (a repetição de um ladrilho continua igual) e o que ainda passar é preso na borda. flipV: o OBJ mede V de
    /// baixo para cima; o glTF e a TIM, de cima para baixo.
    /// </summary>
    public static TriangleUv FromTexcoords(Vector2 a, Vector2 b, Vector2 c, bool flipV = false)
    {
        if (flipV)
        {
            a.Y = 1 - a.Y;
            b.Y = 1 - b.Y;
            c.Y = 1 - c.Y;
        }
        var shift = new Vector2(MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X)) + 1e-5f), MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)) + 1e-5f));
        Vector2 F(Vector2 p) => Vector2.Clamp(p - shift, Vector2.Zero, Vector2.One);
        return new TriangleUv(F(a), F(b), F(c));
    }

    /// <summary>Os cantos 1 e 2 trocados (quando o triângulo é virado).</summary>
    public TriangleUv Flipped() => new(A, C, B);

    /// <summary>Uma coordenada (0..1) em byte da página de textura de <paramref name="size"/> texels (0..size-1, máximo 255).</summary>
    public static byte ToByte(float f, int size) => (byte)Math.Clamp((int)MathF.Floor(f * size), 0, Math.Min(size, 256) - 1);
}

/// <summary>
/// Malha editável do viewport. Unidade: metro. Eixos do PS1 (os mesmos da GTE no jogo): X para a direita,
/// <b>Y para baixo</b>, Z para frente (afastando da câmera). Os leitores convertem os arquivos (Blender, glTF,
/// OBJ usam Y ou Z para cima) para este sistema; o TMD já vem nele.
/// </summary>
public sealed class SceneMesh
{
    public string Name { get; set; } = "Malha";
    public List<Vector3> Positions { get; } = [];
    public List<MeshTriangle> Triangles { get; } = [];

    /// <summary>
    /// Textura de quem a malha veio (só nas cópias "assadas" para exportar, <see cref="SceneDocument.BakedMeshes"/>);
    /// a textura pertence ao objeto, não à malha.
    /// </summary>
    public Textures.ObjectTexture? Texture { get; set; }

    /// <summary>
    /// Imagem de textura que veio no arquivo importado (glTF baseColorTexture, OBJ map_Kd), junto com a UV de cada
    /// triângulo. Só existe logo depois da importação: o Studio converte para a biblioteca do projeto
    /// (<see cref="Textures.ModelTextureImport"/>) e liga o objeto a ela.
    /// </summary>
    public ImportedImage? SourceImage { get; set; }

    /// <summary>
    /// A faixa da paleta de cada triângulo (item 53f, o editor de personagem: 0 = nenhuma; 1 pele, 2 olhos, 3 cabelo,
    /// 4 roupa 1, 5 roupa 2). null = a malha não tem. No PS1 vai no pad do RenderTri: as variações de cor do personagem
    /// trocam a cor dos triângulos de cada faixa.
    /// </summary>
    public List<byte>? Faixas { get; set; }

    /// <summary>A mistura de quem a malha veio (DT-421; só nas cópias "assadas" para exportar; 0 = opaco).</summary>
    public byte Mistura { get; set; }

    /// <summary>B5: o modo de decalque de quem a malha veio (0 = não é; só nas cópias "assadas" para exportar).</summary>
    public byte Decalque { get; set; }

    /// <summary>
    /// Número da versão da malha: sobe a cada mudança feita no lugar (arrastar vértices). Quem guarda cópias
    /// derivadas (ex.: a malha dividida do desenho) compara para saber se precisa refazer.
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>Avisa que posições ou triângulos mudaram no lugar.</summary>
    public void Touch() => Revision++;

    public SceneMesh Clone()
    {
        var m = new SceneMesh { Name = Name, Texture = Texture, Faixas = Faixas == null ? null : [.. Faixas], Mistura = Mistura, Decalque = Decalque };
        m.Positions.AddRange(Positions);
        m.Triangles.AddRange(Triangles);
        return m;
    }

    public (Vector3 Min, Vector3 Max) Bounds()
    {
        if (Positions.Count == 0) return (Vector3.Zero, Vector3.Zero);
        Vector3 min = Positions[0], max = Positions[0];
        foreach (Vector3 p in Positions)
        {
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        return (min, max);
    }
}

/// <summary>Imagem de textura de um arquivo 3D (bytes PNG/JPG como vieram) e o nome dela.</summary>
public sealed record ImportedImage(string Name, byte[] Data);

/// <summary>Eixo que aponta para cima no arquivo de origem.</summary>
public enum SourceUpAxis
{
    /// <summary>Padrão por formato: OBJ e glTF = Y; PLY = Z (o padrão de exportação do Blender).</summary>
    Auto,
    Y,
    Z,
}

/// <summary>Resultado da leitura de um arquivo 3D.</summary>
public sealed class LoadedModel
{
    public string SourcePath { get; init; } = string.Empty;
    public string Format { get; init; } = string.Empty;
    public List<SceneMesh> Meshes { get; } = [];
    public List<string> Warnings { get; } = [];

    public int VertexCount => Meshes.Sum(m => m.Positions.Count);
    public int TriangleCount => Meshes.Sum(m => m.Triangles.Count);
}
