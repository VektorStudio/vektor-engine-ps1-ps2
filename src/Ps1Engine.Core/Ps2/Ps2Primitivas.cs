using System.Globalization;
using System.Numerics;
using System.Text;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// As formas prontas do PS2 (o "Adicionar (Shift+A)" do Viewport do PS1, na aba 🏠 Cena). A malha vem do mesmo gerador do
/// PS1 (<see cref="Primitives"/>, poucos triângulos: cubo 12, plano 2, cilindro 32, esfera 64, cone 16) e entra no projeto
/// pelo mesmo caminho de um modelo de fora: vira um .obj temporário (Y para cima, em metros, com UV) e passa por
/// <see cref="Ps2Importar.Modelo"/>, que a põe em assets/ia/&lt;nome&gt;/ de pé no chão.
/// </summary>
public static class Ps2Primitivas
{
    /// <summary>As formas que dá para criar (os nomes do gerador do PS1).</summary>
    public static IReadOnlyList<string> Nomes => Primitives.Names;

    /// <summary>
    /// Cria a forma <paramref name="forma"/> como o objeto <paramref name="nome"/> do projeto e devolve o nome dele (o mesmo
    /// que aparece em <see cref="Ps2Projeto.NomesModelos"/>). Forma desconhecida ou nome vazio: ArgumentException.
    /// </summary>
    public static string Criar(string projectDir, string forma, string nome)
    {
        if (!Nomes.Contains(forma, StringComparer.Ordinal))
            throw new ArgumentException($"Forma desconhecida: '{forma}'. As formas são: {string.Join(", ", Nomes)}.", nameof(forma));
        if (string.IsNullOrWhiteSpace(nome)) throw new ArgumentException("Dê um nome ao objeto.", nameof(nome));
        SceneMesh malha = Primitives.Create(forma);
        var (min, max) = malha.Bounds();
        float altura = max.Y - min.Y;
        string pasta = Directory.CreateTempSubdirectory("ps2forma_").FullName;
        try
        {
            string obj = Path.Combine(pasta, forma + ".obj");
            File.WriteAllText(obj, Obj(malha));
            // o importador põe de pé na altura pedida: a da própria forma (o plano, sem altura, fica como está)
            Ps2Importacao imp = Ps2Importar.Modelo(projectDir, obj, nome, altura > 0.01f ? altura : 1f);
            return imp.Objeto.Nome;
        }
        finally
        {
            Directory.Delete(pasta, true);
        }
    }

    /// <summary>
    /// A malha (eixos do PS1: Y para baixo) num .obj (Y para cima). O leitor do Studio faz (x, -y, -z) ao abrir, então aqui
    /// vai a mesma rotação de 180° em X, que não espelha nem troca a ordem dos vértices. A cor de cada vértice é a da forma
    /// (o cinza do gerador) e a UV de cada triângulo é a projeção na caixa da forma pelo lado para onde a face aponta (0..1).
    /// </summary>
    private static string Obj(SceneMesh malha)
    {
        var sb = new StringBuilder();
        sb.Append("# forma pronta do Studio (Ps2Primitivas)\n");
        var (min, max) = malha.Bounds();
        Vector3 tam = Vector3.Max(max - min, new Vector3(1e-6f));
        float c = malha.Triangles[0].R / 255f; // as formas são de uma cor só
        foreach (Vector3 p in malha.Positions)
        {
            sb.Append(CultureInfo.InvariantCulture, $"v {p.X:0.######} {-p.Y:0.######} {-p.Z:0.######} {c:0.####} {c:0.####} {c:0.####}\n");
        }
        int vt = 0;
        var faces = new StringBuilder();
        foreach (MeshTriangle t in malha.Triangles)
        {
            Vector3 a = malha.Positions[t.I0], b = malha.Positions[t.I1], d = malha.Positions[t.I2];
            Vector3 n = Vector3.Abs(Vector3.Cross(b - a, d - a));
            foreach (Vector3 p in (Vector3[])[a, b, d])
            {
                Vector3 q = (p - min) / tam;
                // o eixo maior da normal some; os outros dois viram U e V (V do .obj cresce para cima, como o Y do .obj)
                Vector2 uv = n.X >= n.Y && n.X >= n.Z ? new Vector2(q.Z, 1 - q.Y)
                    : n.Y >= n.Z ? new Vector2(q.X, q.Z)
                    : new Vector2(q.X, 1 - q.Y);
                sb.Append(CultureInfo.InvariantCulture, $"vt {uv.X:0.######} {uv.Y:0.######}\n");
            }
            faces.Append(CultureInfo.InvariantCulture, $"f {t.I0 + 1}/{vt + 1} {t.I1 + 1}/{vt + 2} {t.I2 + 1}/{vt + 3}\n");
            vt += 3;
        }
        sb.Append(faces);
        return sb.ToString();
    }
}
