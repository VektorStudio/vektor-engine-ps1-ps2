using System.Numerics;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.Ps2.Modelagem;

/// <summary>
/// MJ8b (28/11/2026): os moldes por parâmetro do kit de fase (a casa, a rua com calçada e meio-fio, o poste e a cerca),
/// feitos de caixas retas como a <see cref="Planta"/> (no sistema do Studio: o Y para baixo, o chão em 0). Saem só com
/// as cores dos vértices (sem textura, então sem CLUT a montar) e viram objetos do projeto pelo
/// <see cref="Ps2Modelagem.CriarObjeto"/>; a colisão vem sozinha no build (as caixas da malha do MJ5 nos grandes, a caixa
/// inteira nos pequenos).
/// </summary>
public static class Moldes
{
    public static readonly IReadOnlyList<string> Tipos = ["casa", "rua", "poste", "cerca"];

    /// <summary>Uma caixa de <paramref name="y0"/> até <paramref name="y1"/> metros acima do chão (as 5 faces da <see cref="Planta.Caixa"/>).</summary>
    private static void Caixa(SceneMesh m, float x0, float z0, float x1, float z1, float y0, float y1, byte r, byte g, byte b)
    {
        int i = m.Positions.Count;
        Planta.Caixa(m, x0, z0, x1, z1, y1 - y0, r, g, b);
        for (int k = i; k < m.Positions.Count; k++) m.Positions[k] -= new Vector3(0, y0, 0);
    }

    /// <summary>Um triângulo dos dois lados (o telhado e as empenas: a face certa aparece de qualquer lado).</summary>
    private static void Duplo(SceneMesh m, Vector3 a, Vector3 b, Vector3 c, byte r, byte g, byte bl)
    {
        int i = m.Positions.Count;
        m.Positions.AddRange([a, b, c]);
        m.Triangles.Add(new MeshTriangle(i, i + 1, i + 2, r, g, bl));
        m.Triangles.Add(new MeshTriangle(i, i + 2, i + 1, r, g, bl));
    }

    /// <summary>
    /// A casa oca: 4 paredes de 20 cm com a porta de 1 x 2,1 m no meio da frente (o -Z), os andares de 2,8 m e o telhado
    /// de duas águas (a cumeeira em X, a 1/3 da profundidade de altura) ou plano.
    /// </summary>
    public static SceneMesh Casa(float largura = 6, float profundidade = 5, int andares = 1, bool duasAguas = true)
    {
        if (largura is < 2 or > 30 || profundidade is < 2 or > 30) throw new ArgumentOutOfRangeException(nameof(largura), "a casa vai de 2 a 30 m de lado.");
        if (andares is < 1 or > 5) throw new ArgumentOutOfRangeException(nameof(andares), "a casa tem de 1 a 5 andares.");
        var m = new SceneMesh { Name = "casa" };
        const float e = 0.2f, porta = 1f, portaAltura = 2.1f, andar = 2.8f;
        float x0 = -largura / 2, x1 = largura / 2, z0 = -profundidade / 2, z1 = profundidade / 2, h = andar * andares;
        const byte r = 205, g = 198, b = 184;
        Caixa(m, x0, z1 - e, x1, z1, 0, h, r, g, b);           // o fundo
        Caixa(m, x0, z0 + e, x0 + e, z1 - e, 0, h, r, g, b);   // o lado esquerdo
        Caixa(m, x1 - e, z0 + e, x1, z1 - e, 0, h, r, g, b);   // o lado direito
        Caixa(m, x0, z0, -porta / 2, z0 + e, 0, h, r, g, b);   // a frente, à esquerda da porta
        Caixa(m, porta / 2, z0, x1, z0 + e, 0, h, r, g, b);    // à direita
        Caixa(m, -porta / 2, z0, porta / 2, z0 + e, portaAltura, h, r, g, b); // em cima da porta
        for (int a = 1; a < andares; a++) Caixa(m, x0 + e, z0 + e, x1 - e, z1 - e, a * andar - 0.15f, a * andar, 150, 140, 128); // o piso de cada andar
        const byte tr = 150, tg = 64, tb = 52;
        if (!duasAguas)
        {
            Caixa(m, x0 - 0.1f, z0 - 0.1f, x1 + 0.1f, z1 + 0.1f, h, h + 0.2f, tr, tg, tb);
            return m;
        }
        float topo = h + profundidade / 3, beiral = 0.3f;
        Vector3 Ponto(float x, float y, float z) => new(x, -y, z);
        float xa = x0 - beiral, xb = x1 + beiral, za = z0 - beiral, zb = z1 + beiral;
        // as duas águas (a da frente e a do fundo) e as empenas (os triângulos das pontas)
        Duplo(m, Ponto(xa, h, za), Ponto(xb, h, za), Ponto(xb, topo, 0), tr, tg, tb);
        Duplo(m, Ponto(xa, h, za), Ponto(xb, topo, 0), Ponto(xa, topo, 0), tr, tg, tb);
        Duplo(m, Ponto(xa, h, zb), Ponto(xa, topo, 0), Ponto(xb, topo, 0), tr, tg, tb);
        Duplo(m, Ponto(xa, h, zb), Ponto(xb, topo, 0), Ponto(xb, h, zb), tr, tg, tb);
        Duplo(m, Ponto(x0, h, z0), Ponto(x0, topo, 0), Ponto(x0, h, z1), r, g, b);
        Duplo(m, Ponto(x1, h, z0), Ponto(x1, h, z1), Ponto(x1, topo, 0), r, g, b);
        return m;
    }

    /// <summary>A rua ao longo do Z: a pista no meio, as calçadas de 15 cm dos dois lados e o meio-fio na borda delas.</summary>
    public static SceneMesh Rua(float comprimento = 10, float pista = 6, float calcada = 1.5f)
    {
        if (comprimento is < 1 or > 60 || pista is < 2 or > 20 || calcada is < 0 or > 5) throw new ArgumentOutOfRangeException(nameof(comprimento), "a rua: 1 a 60 m de comprimento, 2 a 20 de pista, 0 a 5 de calçada.");
        var m = new SceneMesh { Name = "rua" };
        float z0 = -comprimento / 2, z1 = comprimento / 2, p = pista / 2;
        const float meioFio = 0.15f, largMeioFio = 0.15f;
        Caixa(m, -p, z0, p, z1, 0, 0.02f, 60, 60, 64); // o asfalto
        foreach (int lado in new[] { -1, 1 })
        {
            float a = lado * p, b = lado * (p + largMeioFio);
            Caixa(m, MathF.Min(a, b), z0, MathF.Max(a, b), z1, 0, meioFio, 170, 168, 160); // o meio-fio
            if (calcada > 0)
            {
                float c = lado * (p + largMeioFio + calcada);
                Caixa(m, MathF.Min(b, c), z0, MathF.Max(b, c), z1, 0, meioFio - 0.01f, 140, 136, 128); // a calçada
            }
        }
        return m;
    }

    /// <summary>O poste de luz: a coluna, o braço para o +Z e a luminária na ponta.</summary>
    public static SceneMesh Poste(float altura = 5)
    {
        if (altura is < 2 or > 12) throw new ArgumentOutOfRangeException(nameof(altura), "o poste vai de 2 a 12 m.");
        var m = new SceneMesh { Name = "poste" };
        Caixa(m, -0.08f, -0.08f, 0.08f, 0.08f, 0, altura, 80, 84, 88);
        Caixa(m, -0.04f, -0.04f, 0.04f, 1.2f, altura - 0.1f, altura, 80, 84, 88);
        Caixa(m, -0.15f, 1f, 0.15f, 1.35f, altura - 0.25f, altura - 0.1f, 240, 230, 180);
        return m;
    }

    /// <summary>A cerca ao longo do X: os mourões a cada 2 m (no máximo) e duas réguas.</summary>
    public static SceneMesh Cerca(float comprimento = 6, float altura = 1.2f)
    {
        if (comprimento is < 1 or > 40 || altura is < 0.4f or > 3) throw new ArgumentOutOfRangeException(nameof(comprimento), "a cerca: 1 a 40 m de comprimento e 0,4 a 3 m de altura.");
        var m = new SceneMesh { Name = "cerca" };
        int vaos = (int)MathF.Ceiling(comprimento / 2);
        for (int i = 0; i <= vaos; i++)
        {
            float x = -comprimento / 2 + comprimento * i / vaos;
            Caixa(m, x - 0.05f, -0.05f, x + 0.05f, 0.05f, 0, altura, 120, 92, 64);
        }
        foreach (float y in new[] { altura * 0.35f, altura * 0.8f })
            Caixa(m, -comprimento / 2, -0.025f, comprimento / 2, 0.025f, y, y + 0.08f, 140, 108, 76);
        return m;
    }

    /// <summary>MJ11: o bloco liso (o chão e as plataformas dos modelos de gênero), com o topo em <paramref name="altura"/>.</summary>
    public static SceneMesh Bloco(float largura = 2, float profundidade = 2, float altura = 0.5f, byte r = 120, byte g = 110, byte b = 100)
    {
        var m = new SceneMesh();
        Caixa(m, -largura / 2, -profundidade / 2, largura / 2, profundidade / 2, 0, altura, r, g, b);
        return m;
    }

    /// <summary>
    /// O molde como objeto do projeto (o nome não repete: "Casa", "Casa 2"...), com a origem dizendo os parâmetros.
    /// Devolve a pasta e o nome (o que a 🏠 Cena usa).
    /// </summary>
    public static (string Pasta, string Nome) Criar(string projectDir, string tipo, SceneMesh malha, string parametros)
    {
        var (min, max) = malha.Bounds();
        string nomeBase = char.ToUpperInvariant(tipo[0]) + tipo[1..];
        return Ps2Modelagem.CriarObjeto(projectDir, nomeBase, malha, null, $"molde {tipo} ({parametros})", "Moldes do Studio (MJ8b)", MathF.Max(0.01f, max.Y - min.Y));
    }
}
