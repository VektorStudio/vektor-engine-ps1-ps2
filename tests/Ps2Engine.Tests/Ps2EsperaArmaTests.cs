using System.Numerics;
using Ps1Engine.Core.Producao.Editor;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// PA3: a arma na mão com a espera animada. O herói do editor com a espada na mão direita e a espera "pronta": o .glb do
/// PS2 ganha o parado_arma_baixa e o parado_arma_pronta (120 quadros, repetem), o "parado" vira o da espera, a espada segue
/// o osso da mão (rígida com ele em todo quadro), na pronta ela fica mais à frente que na baixa, a cabeça olha para os lados
/// e, com 2 mãos, a mão esquerda vai à espada.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2EsperaArmaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2espera_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2EsperaArmaTests() => Directory.CreateDirectory(_dir);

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

    private Ps2PersonagemDados Gravar(bool duasMaos, string nome)
    {
        PersonagemEditavel p = EditorDemo.Heroi();
        PecaPresa espada = p.Pecas.Single(x => x.Nome == "Espada");
        (espada.Espera, espada.OlharLados, espada.DuasMaos) = (EsperaArma.Pronta, true, duasMaos);
        PersonagemEditavel salvo = PersonagemEditavel.Ler(Salvar(p)) ?? throw new InvalidDataException("o edicao.json não voltou");
        Assert.Equal((EsperaArma.Pronta, true, duasMaos), (salvo.Pecas[^1].Espera, salvo.Pecas[^1].OlharLados, salvo.Pecas[^1].DuasMaos));
        var (r, info) = ConstrucaoConsole.Ps2(p);
        Assert.DoesNotContain(info.Avisos, a => a.Contains("espera", StringComparison.Ordinal) || a.Contains("2 mãos", StringComparison.Ordinal));
        string glb = Path.Combine(_dir, nome + ".glb");
        File.WriteAllBytes(glb, r.Glb);
        return Ps2Personagem.Ler(glb, []) ?? throw new InvalidDataException("o .glb não abre");
    }

    private string Salvar(PersonagemEditavel p)
    {
        string d = Path.Combine(_dir, "edicao_" + Guid.NewGuid().ToString("N")[..6]);
        p.Salvar(d);
        return d;
    }

    private static readonly string[] MaoEsquerda = ["AntebraçoE", "Polegar1E", "Indicador1E", "Médio1E"];

    private static int Clipe(Ps2PersonagemDados d, string nome) => d.Clipes.FindIndex(c => c.Nome == nome);

    /// <summary>Os vértices do osso (com o peso de <paramref name="minimo"/> 255 avos ou mais nele).</summary>
    private static List<int> DoOsso(Ps2PersonagemDados d, string osso, int minimo = 255)
    {
        int b = d.NomesOssos!.ToList().IndexOf(osso);
        Assert.True(b >= 0, string.Join(", ", d.NomesOssos!));
        return [.. Enumerable.Range(0, d.Pos.Count).Where(v => d.Ossos[v][0] == b && d.Pesos[v][0] >= minimo)];
    }

    private static Vector3 Meio(Ps2PersonagemDados d, int c, int f, IEnumerable<int> vs)
    {
        List<Vector3> q = [.. vs.Select(v => Ps2Personagem.PosicaoNoJogo(d, c, f, v))];
        return q.Aggregate(Vector3.Zero, (a, b) => a + b) / q.Count;
    }

    [Fact]
    public void TheWeaponFollowsTheHandInBothIdleStancesAndTheHeadLooksAround()
    {
        Ps2PersonagemDados d = Gravar(false, "uma_mao");
        int baixa = Clipe(d, EsperaArma.ClipeBaixa), pronta = Clipe(d, EsperaArma.ClipePronta), parado = Clipe(d, "parado");
        Assert.True(baixa >= 0 && pronta >= 0 && parado >= 0, string.Join(", ", d.Clipes.Select(c => c.Nome)));
        Assert.Equal(EsperaArma.Quadros, d.Clipes[pronta].Quadros.Count);
        Assert.True(d.Clipes[pronta].Laco && d.Clipes[baixa].Laco);
        Assert.Equal(EsperaArma.Quadros, d.Clipes[parado].Quadros.Count); // o parado é a espera escolhida

        // a mão da espada (o antebraço direito, com a peça de peso 1): rígida em todo quadro (a peça segue o osso)
        List<int> mao = DoOsso(d, "AntebraçoD");
        Assert.True(mao.Count > 30);
        int a = mao[0], b = mao[^1];
        float d0 = Vector3.Distance(Ps2Personagem.PosicaoNoJogo(d, pronta, 0, a), Ps2Personagem.PosicaoNoJogo(d, pronta, 0, b));
        foreach (int f in new[] { 15, 30, 45 })
            Assert.Equal(d0, Vector3.Distance(Ps2Personagem.PosicaoNoJogo(d, pronta, f, a), Ps2Personagem.PosicaoNoJogo(d, pronta, f, b)), 3);
        // o fechar_mao é o parado (a espera) com os dedos: a mão da arma no mesmo lugar (o DEDOSJOGO do jogo)
        int punho = Clipe(d, "fechar_mao");
        Assert.True(punho >= 0);
        Assert.True(Vector3.Distance(Meio(d, parado, 0, mao), Meio(d, punho, 0, mao)) < 1e-3f);
        // pronta: a mão da arma mais à frente (+Z) e mais alta que na baixa
        Vector3 mp = Meio(d, pronta, 0, mao), mb = Meio(d, baixa, 0, mao);
        Assert.True(mp.Z > mb.Z + 0.1f && mp.Y > mb.Y + 0.1f, $"pronta {mp} baixa {mb}");
        // olhar para os lados: a cabeça vai para um lado (quadro 15) e para o outro (quadro 45)
        List<int> cabeca = DoOsso(d, "Cabeça");
        Vector3 c30 = Meio(d, pronta, 15, cabeca), c90 = Meio(d, pronta, 45, cabeca);
        Assert.True(MathF.Abs(c30.X - c90.X) > 0.02f, $"a cabeça não virou: {c30} {c90}");
    }

    [Fact]
    public void WithTwoHandsTheOtherHandGoesToTheWeapon()
    {
        Ps2PersonagemDados um = Gravar(false, "uma"), dois = Gravar(true, "duas");
        int p1 = Clipe(um, EsperaArma.ClipePronta), p2 = Clipe(dois, EsperaArma.ClipePronta);
        // a mão de apoio: o antebraço esquerdo e os dedos dele (a mão do herói mora quase toda nos ossos dos dedos)
        List<int> arma = DoOsso(um, "AntebraçoD");
        List<int> apoio = [.. MaoEsquerda.SelectMany(o => DoOsso(um, o, 128))];
        Assert.True(apoio.Count > 10 && arma.Count > 10);
        float antes = Vector3.Distance(Meio(um, p1, 0, apoio), Meio(um, p1, 0, arma));
        float depois = Vector3.Distance(Meio(dois, p2, 0, apoio), Meio(dois, p2, 0, arma));
        Assert.True(depois < antes * 0.7f, $"a mão de apoio não chegou perto: {antes} m → {depois} m");
    }
}
