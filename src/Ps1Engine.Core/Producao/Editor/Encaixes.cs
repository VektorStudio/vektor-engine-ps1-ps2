using System.Numerics;

namespace Ps1Engine.Core.Producao.Editor;

/// <summary>Um encaixe (socket, 53b): o nome, o osso de edição e o ponto sobre ele (a mesma conta das regiões).</summary>
public sealed record EncaixeDef(string Nome, string Osso, float T, float Frente, float Fora, float Cima);

/// <summary>Um encaixe ajustado ao personagem: o osso de edição e o espaço dele (a origem, +Y ao longo do osso, +Z para a frente).</summary>
public sealed record EncaixeEditado(string Nome, int Osso, Matrix4x4 Espaco);

/// <summary>
/// Os encaixes do personagem (item 53b): pontos com nome no esqueleto de edição (as mãos, as costas, a cintura, a cabeça,
/// os ombros, os pés e as orelhas) onde se prende um objeto. O objeto segue o osso nas animações:
/// <list type="bullet">
/// <item>no PS2, ele vira parte da malha do personagem com peso 1 no osso do console do encaixe (ou no osso de edição,
/// se ele ficou na redução): o mesmo que a arma que vem num .glb preso à mão;</item>
/// <item>no PS1, entra na peça rígida do osso (o <c>PutWeaponInHand</c>, generalizado, sem peça a mais).</item>
/// </list>
/// </summary>
public static class Encaixes
{
    /// <summary>Os encaixes de cada família.</summary>
    public static List<EncaixeDef> De(FamiliaEdicao f, EsqueletoEditado? e = null)
    {
        var r = new List<EncaixeDef>();
        switch (f)
        {
            case FamiliaEdicao.Humano or FamiliaEdicao.Monstro:
                foreach (string l in new[] { "E", "D" })
                {
                    r.Add(new("Mão" + l, "Mão" + l, 0.6f, 0, 0, 0));
                    r.Add(new("Ombro" + l, "Ombro" + l, 1, 0, 0, 0.035f));
                    r.Add(new("Pé" + l, "Pé" + l, 0.4f, 0, 0, 0.02f));
                    r.Add(new("Orelha" + l, "Cabeça", 0.45f, 0, 0.065f, 0));
                    r.Add(new("Cintura" + l, "Barriga", 0.15f, 0, 0.11f, 0));
                }
                r.Add(new("Costas", "Peito", 0.55f, -0.08f, 0, 0));
                r.Add(new("Cabeça", "Cabeça", 1, 0, 0, 0));
                break;
            case FamiliaEdicao.Quadrupede:
                r.Add(new("Cabeça", "Cabeça", 0.6f, 0, 0, 0.06f));
                r.Add(new("Costas", "Coluna3", 0.5f, 0, 0, 0.09f));
                r.Add(new("Pescoço", "Pescoço", 0.5f, 0, 0, 0));
                r.Add(new("Cauda", "Cauda4", 1, 0, 0, 0));
                break;
            case FamiliaEdicao.Voador:
                r.Add(new("Cabeça", "Cabeça", 1, 0, 0, 0));
                r.Add(new("Costas", "Corpo", 0.6f, 0, 0, 0.05f));
                break;
            default:
                // genérico: um encaixe na ponta de cada osso
                foreach (OssoEditado o in e?.Ossos ?? []) r.Add(new(o.Nome, o.Nome, 1, 0, 0, 0));
                break;
        }
        return r;
    }

    /// <summary>Os encaixes ajustados ao esqueleto de edição.</summary>
    public static List<EncaixeEditado> Ajustar(EsqueletoEditado e)
    {
        var r = new List<EncaixeEditado>();
        foreach (EncaixeDef d in De(e.Familia, e))
        {
            int b = e.Osso(d.Osso);
            if (b < 0) continue;
            OssoEditado o = e.Ossos[b];
            float h = e.Altura, lado = d.Nome.EndsWith('D') ? -1 : 1;
            Vector3 origem = o.Inicio + (o.Fim - o.Inicio) * d.T + new Vector3(d.Fora * lado * h, d.Cima * h, d.Frente * h);
            Vector3 y = o.Fim - o.Inicio;
            y = y.LengthSquared() > 1e-10f ? Vector3.Normalize(y) : Vector3.UnitY;
            // a frente: o +Z do personagem sem a parte ao longo do osso (num osso que aponta para a frente, o +Y)
            Vector3 z = Vector3.UnitZ - y * Vector3.Dot(Vector3.UnitZ, y);
            if (z.LengthSquared() < 1e-4f) z = Vector3.UnitY - y * Vector3.Dot(Vector3.UnitY, y);
            z = Vector3.Normalize(z);
            Vector3 x = Vector3.Cross(y, z);
            var m = new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, origem.X, origem.Y, origem.Z, 1);
            r.Add(new EncaixeEditado(d.Nome, b, m));
        }
        return r;
    }

    /// <summary>O encaixe mais perto de um ponto (o objeto solto no viewport); null se nenhum está a menos de <paramref name="raio"/> metros.</summary>
    public static EncaixeEditado? MaisPerto(EsqueletoEditado e, Vector3 ponto, float raio = 0.35f)
    {
        EncaixeEditado? m = null;
        float d = raio;
        foreach (EncaixeEditado x in Ajustar(e))
        {
            float dx = Vector3.Distance(x.Espaco.Translation, ponto);
            if (dx < d)
            {
                d = dx;
                m = x;
            }
        }
        return m;
    }

    /// <summary>A matriz que leva o espaço da peça para o espaço do personagem (o ajuste fino e o encaixe).</summary>
    public static Matrix4x4 Mundo(PersonagemEditavel p, PecaPresa peca)
    {
        EncaixeEditado enc = Ajustar(p.Edicao).FirstOrDefault(x => x.Nome == peca.Encaixe)
                             ?? throw new IaException($"O encaixe \"{peca.Encaixe}\" não existe neste personagem ({p.Edicao.Familia}).");
        return peca.Ajuste() * enc.Espaco;
    }

    /// <summary>
    /// Prende <paramref name="malha"/> (uma malha de objeto: o maior lado vira o +Y, a pega fica na ponta de baixo, como a
    /// arma na mão do PS1) no encaixe <paramref name="encaixe"/>. Uma peça com o mesmo nome é trocada.
    /// </summary>
    public static PecaPresa Prender(PersonagemEditavel p, string nome, string encaixe, IReadOnlyList<Vector3> pos, IReadOnlyList<(int A, int B, int C)> tris,
        IReadOnlyList<Vector3> corTri, FaixaCor faixa = FaixaCor.Outro, bool deitar = true)
    {
        if (!Ajustar(p.Edicao).Any(x => x.Nome == encaixe)) throw new IaException($"O encaixe \"{encaixe}\" não existe neste personagem.");
        if (pos.Count == 0 || tris.Count == 0) throw new IaException("A peça está vazia.");
        if (corTri.Count != tris.Count) throw new IaException("A peça precisa de uma cor por triângulo.");
        bool espelhou = false;
        List<Vector3> v = deitar ? Deitar(pos, out espelhou) : [.. pos];
        var t = espelhou ? tris.Select(x => (x.A, x.C, x.B)).ToList() : [.. tris];
        var peca = new PecaPresa { Nome = nome, Encaixe = encaixe, Pos = v, Tris = t, CorTri = [.. corTri], Faixa = faixa };
        p.Pecas.RemoveAll(x => x.Nome == nome);
        p.Pecas.Add(peca);
        return peca;
    }

    /// <summary>O maior lado da caixa vira o +Y, o meio fica em X = Z = 0 e a ponta de baixo em Y = 0 (a pega).</summary>
    public static List<Vector3> Deitar(IReadOnlyList<Vector3> pos, out bool espelhou)
    {
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (Vector3 q in pos)
        {
            mn = Vector3.Min(mn, q);
            mx = Vector3.Max(mx, q);
        }
        Vector3 s = mx - mn;
        int eixo = s.X >= s.Y && s.X >= s.Z ? 0 : s.Y >= s.Z ? 1 : 2;
        espelhou = false;
        // giros que levam o maior eixo para Y sem espelhar: X → Y (90° em Z), Z → Y (-90° em X)
        Func<Vector3, Vector3> giro = eixo switch
        {
            0 => q => new Vector3(-q.Y, q.X, q.Z),
            2 => q => new Vector3(q.X, q.Z, -q.Y),
            _ => q => q,
        };
        var r = pos.Select(giro).ToList();
        Vector3 a = new(float.MaxValue), b = new(float.MinValue);
        foreach (Vector3 q in r)
        {
            a = Vector3.Min(a, q);
            b = Vector3.Max(b, q);
        }
        Vector3 c = new((a.X + b.X) / 2, a.Y, (a.Z + b.Z) / 2);
        return [.. r.Select(q => q - c)];
    }
}
