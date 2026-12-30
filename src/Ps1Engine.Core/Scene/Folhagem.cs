using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>A forma do volume que a folhagem enche.</summary>
public enum VolumeFolhagem
{
    Caixa,
    Esfera,
}

/// <summary>
/// As opções do gerador de folhagem (item 8 das ferramentas estilo Blender, 04/11/2026). Medidas em metros, Y para baixo
/// como no Studio (o chão do volume é o Y = 0 do objeto; as folhas sobem para −Y).
/// </summary>
/// <param name="Volume">Caixa ou esfera (a esfera é a moita: os tufos no chão dentro do círculo, mais baixos na borda).</param>
/// <param name="Largura">Largura do volume em X.</param>
/// <param name="Profundidade">Profundidade em Z.</param>
/// <param name="Tufos">Quantos tufos (cada um com <paramref name="Planos"/> cartões cruzados).</param>
/// <param name="Altura">Altura do cartão.</param>
/// <param name="LarguraCartao">Largura do cartão.</param>
/// <param name="Planos">Cartões por tufo, cruzados no meio (2 = em X, 3 = em estrela).</param>
/// <param name="DoisLados">Cada cartão com as duas faces (o PS1 não desenha a de costas): o dobro de triângulos.</param>
/// <param name="Variacao">Quanto o tamanho de cada tufo varia (0 = todos iguais, 0,3 = ±30%).</param>
/// <param name="Semente">A semente: a mesma semente dá a mesma folhagem.</param>
public sealed record FolhagemOpcoes(
    VolumeFolhagem Volume = VolumeFolhagem.Caixa,
    float Largura = 2f,
    float Profundidade = 2f,
    int Tufos = 12,
    float Altura = 0.6f,
    float LarguraCartao = 0.5f,
    int Planos = 2,
    bool DoisLados = true,
    float Variacao = 0.3f,
    int Semente = 1);

/// <summary>Um tufo gerado: o pé (metros, no chão do objeto), o giro em Y (graus), a altura e a largura.</summary>
public readonly record struct TufoFolhagem(Vector3 Pe, float GiroGraus, float Altura, float Largura);

/// <summary>
/// O gerador de folhagem (item 8): um volume cheio de tufos de cartões cruzados, cada cartão com a textura inteira (UV de
/// 0 a 1, a textura em pé; a cor transparente da TIM recorta a folha).
/// <list type="bullet">
/// <item>PS1: a malha inteira entra no cenário da sala (<see cref="Gerar"/>; o TMD único da sala, sem custo por quadro além
/// dos triângulos), e uns poucos tufos viram sprites da sala, que olham sempre para a câmera (<see cref="Virados"/>).</item>
/// <item>PS2: um tufo só vira um objeto do projeto (<see cref="Tufo"/>), posto na sala uma vez por tufo, cada um com a
/// posição, o giro e o tamanho dele (<see cref="Escala"/>). Os cartões cruzados parecem cheios de qualquer lado; a engine
/// não muda.</item>
/// </list>
/// </summary>
public static class Folhagem
{
    /// <summary>O máximo de tufos de uma vez.</summary>
    public const int MaxTufos = 200;

    /// <summary>Triângulos de um tufo.</summary>
    public static int TriangulosPorTufo(FolhagemOpcoes o) => Math.Clamp(o.Planos, 1, 4) * 2 * (o.DoisLados ? 2 : 1);

    /// <summary>Triângulos da malha inteira (<see cref="Gerar"/>).</summary>
    public static int Triangulos(FolhagemOpcoes o) => Math.Clamp(o.Tufos, 0, MaxTufos) * TriangulosPorTufo(o);

    /// <summary>
    /// Os tufos do volume (sempre os mesmos para a mesma semente): espalhados no chão, tentando manter metade da largura
    /// do cartão entre um e outro; na esfera, dentro do círculo e mais baixos perto da borda.
    /// </summary>
    public static List<TufoFolhagem> Pontos(FolhagemOpcoes o)
    {
        var rnd = new Random(o.Semente);
        int n = Math.Clamp(o.Tufos, 0, MaxTufos);
        float hx = Math.Max(0.01f, o.Largura / 2), hz = Math.Max(0.01f, o.Profundidade / 2);
        float minDist = o.LarguraCartao * 0.5f;
        var r = new List<TufoFolhagem>(n);
        for (int i = 0; i < n; i++)
        {
            Vector3 pe = default;
            float centro = 1;
            for (int tentativa = 0; tentativa < 12; tentativa++)
            {
                float x, z;
                do
                {
                    x = (float)(rnd.NextDouble() * 2 - 1);
                    z = (float)(rnd.NextDouble() * 2 - 1);
                }
                while (o.Volume == VolumeFolhagem.Esfera && x * x + z * z > 1);
                pe = new Vector3(x * hx, 0, z * hz);
                centro = o.Volume == VolumeFolhagem.Esfera ? 1 - MathF.Sqrt(x * x + z * z) : 1;
                Vector3 p = pe;
                if (r.All(t => Vector2.Distance(new(t.Pe.X, t.Pe.Z), new(p.X, p.Z)) >= minDist)) break;
            }
            float v = 1 + (float)(rnd.NextDouble() * 2 - 1) * Math.Clamp(o.Variacao, 0, 0.9f);
            float alt = o.Altura * v * (o.Volume == VolumeFolhagem.Esfera ? 0.5f + 0.5f * centro : 1);
            r.Add(new TufoFolhagem(pe, (float)(rnd.NextDouble() * 180), alt, o.LarguraCartao * v));
        }
        return r;
    }

    /// <summary>A malha de todos os tufos do volume (a cor de cada face é o tom; a textura dá o desenho).</summary>
    public static SceneMesh Gerar(FolhagemOpcoes o, byte r = 255, byte g = 255, byte b = 255)
    {
        var m = new SceneMesh { Name = "Folhagem" };
        foreach (TufoFolhagem t in Pontos(o)) PorTufo(m, t, o, r, g, b);
        m.Touch();
        return m;
    }

    /// <summary>Um tufo só, no meio (pé em 0,0,0), sem giro, com a altura e a largura das opções: o objeto do PS2.</summary>
    public static SceneMesh Tufo(FolhagemOpcoes o, byte r = 255, byte g = 255, byte b = 255)
    {
        var m = new SceneMesh { Name = "Tufo" };
        PorTufo(m, new TufoFolhagem(Vector3.Zero, 0, o.Altura, o.LarguraCartao), o, r, g, b);
        m.Touch();
        return m;
    }

    /// <summary>O tamanho de um tufo em relação ao <see cref="Tufo"/> (o PS2 só tem um tamanho por objeto: a altura manda).</summary>
    public static float Escala(TufoFolhagem t, FolhagemOpcoes o) => o.Altura > 0 ? t.Altura / o.Altura : 1;

    /// <summary>
    /// Os <paramref name="quantos"/> tufos que viram sprites virados para a câmera (no PS1): escolhidos espalhados pela
    /// lista (o primeiro, depois de passo em passo), sem repetir.
    /// </summary>
    public static List<TufoFolhagem> Virados(FolhagemOpcoes o, int quantos)
    {
        List<TufoFolhagem> todos = Pontos(o);
        int n = Math.Clamp(quantos, 0, todos.Count);
        var r = new List<TufoFolhagem>(n);
        for (int i = 0; i < n; i++) r.Add(todos[i * todos.Count / n]);
        return r;
    }

    private static void PorTufo(SceneMesh m, TufoFolhagem t, FolhagemOpcoes o, byte r, byte g, byte b)
    {
        int planos = Math.Clamp(o.Planos, 1, 4);
        var cima = new Vector3(0, -t.Altura, 0); // Y para baixo: a folha sobe para −Y
        Vector2 eb = new(0, 1), db = new(1, 1), dc = new(1, 0), ec = new(0, 0); // a textura em pé (V = 0 em cima)
        for (int k = 0; k < planos; k++)
        {
            float ang = (t.GiroGraus + k * 180f / planos) * MathF.PI / 180f;
            var dir = new Vector3(MathF.Cos(ang), 0, MathF.Sin(ang)) * (t.Largura / 2);
            int i0 = m.Positions.Count;
            m.Positions.Add(t.Pe - dir);
            m.Positions.Add(t.Pe + dir);
            m.Positions.Add(t.Pe + dir + cima);
            m.Positions.Add(t.Pe - dir + cima);
            m.Triangles.Add(new MeshTriangle(i0, i0 + 1, i0 + 2, r, g, b) { Uv = new TriangleUv(eb, db, dc) });
            m.Triangles.Add(new MeshTriangle(i0, i0 + 2, i0 + 3, r, g, b) { Uv = new TriangleUv(eb, dc, ec) });
            if (o.DoisLados)
            {
                m.Triangles.Add(new MeshTriangle(i0, i0 + 2, i0 + 1, r, g, b) { Uv = new TriangleUv(eb, dc, db) });
                m.Triangles.Add(new MeshTriangle(i0, i0 + 3, i0 + 2, r, g, b) { Uv = new TriangleUv(eb, ec, dc) });
            }
        }
    }
}
