using System.Numerics;
using Ps1Engine.Core.Ps2.Captura;
using Ps1Engine.Core.Ps2.Modelagem;

namespace Ps1Engine.Core.Producao.Editor;

/// <summary>
/// PA3 (28/11/2026): a espera com a arma na mão. Uma peça presa na mão com a espera "baixa" ou "pronta" faz o Studio gerar
/// os clipes comuns <c>parado_arma_baixa</c> e <c>parado_arma_pronta</c> (2 s, repetem): o "parado" do personagem com o
/// braço da arma na pose (abaixada: o braço um pouco à frente e o cotovelo dobrado; pronta: o braço erguido à frente), a
/// respiração no tronco e, com <see cref="PecaPresa.OlharLados"/>, a cabeça virando para os lados. A escolhida também vira
/// o "parado" (o personagem fica com a arma na espera). Com <see cref="PecaPresa.DuasMaos"/>, a outra mão vai à arma pelo
/// IK de 2 ossos (o <see cref="PeTravado.Ik2"/>): o ponto no meio da arma, quadro a quadro. A peça segue o osso da mão
/// pelo skin (peso 1, <see cref="ConstrucaoConsole.Ps2"/>), como no jogo. Os ossos são achados pelo papel e pelo lado
/// (<see cref="Retarget.Papel"/>): o humano do Studio e os esqueletos de fora.
/// </summary>
public static class EsperaArma
{
    public const string Baixa = "baixa";
    public const string Pronta = "pronta";
    public const string ClipeBaixa = "parado_arma_baixa";
    public const string ClipePronta = "parado_arma_pronta";

    /// <summary>Os quadros dos clipes (2 s a 30 por segundo): uma respiração e uma ida e volta da cabeça. Com 120 a memória
    /// das matrizes (3 clipes de 18 ossos) faltou ao ps2gl no gate (o orwf sem memória).</summary>
    public const int Quadros = 60;

    /// <summary>O lado da mão do encaixe ('E' ou 'D'; ' ' = o encaixe não é de mão).</summary>
    public static char LadoDaMao(string encaixe) =>
        encaixe.StartsWith("Mão", StringComparison.Ordinal) || encaixe.StartsWith("Mao", StringComparison.Ordinal) ? Retarget.Lado(encaixe) : ' ';

    private static int Achar(IaOsso[] ossos, string papel, char lado) =>
        Array.FindIndex(ossos, o => Retarget.Papel(o.Nome) == papel && (lado == ' ' || Retarget.Lado(o.Nome) == lado));

    /// <summary>
    /// Os clipes da espera acrescentados ao rig do PS2 (os de antes ficam; o "parado" vira o da espera escolhida). A peça
    /// com a espera é a 1ª da mão com <see cref="PecaPresa.Espera"/>; <paramref name="ondeNaMao"/> dá o osso do console e
    /// o espaço de ligação de um encaixe (null = não tem). Sem peça com espera, devolve os clipes como estão.
    /// </summary>
    public static List<IaClipeRig> Acrescentar(IaRigResultado rig, IReadOnlyList<PecaPresa> pecas, Func<string, (int Osso, Matrix4x4 Espaco)?> ondeNaMao,
        List<string> avisos)
    {
        var clipes = new List<IaClipeRig>(rig.Clipes);
        PecaPresa? arma = pecas.FirstOrDefault(x => x.Espera is Baixa or Pronta && LadoDaMao(x.Encaixe) != ' ');
        if (arma == null) return clipes;
        IaOsso[] o = rig.Ossos;
        char lado = LadoDaMao(arma.Encaixe), outro = lado == 'E' ? 'D' : 'E';
        int braco = Achar(o, "braco", lado), ante = Achar(o, "antebraco", lado), tronco = Achar(o, "tronco", ' '), cabeca = Achar(o, "cabeca", ' ');
        if (braco < 0 || ante < 0)
        {
            avisos.Add($"a espera da arma ({arma.Nome}) precisa do braço e do antebraço do lado {lado}: não gerei os clipes da espera");
            return clipes;
        }
        int bracoApoio = Achar(o, "braco", outro), anteApoio = Achar(o, "antebraco", outro);
        (Vector3 Ponto, int Osso)? apoio = null; // o ponto da arma que a outra mão segura (no espaço de ligação) e o osso dela
        (Vector3 Ponto, int Osso)? pulsoApoio = null; // o encaixe da outra mão (o pulso que vai à arma)
        if (arma.DuasMaos)
        {
            string encOutro = arma.Encaixe[..^1] + outro;
            if (ondeNaMao(arma.Encaixe) is { } m && ondeNaMao(encOutro) is { } mo && bracoApoio >= 0 && anteApoio >= 0 && arma.Pos.Count > 0)
            {
                // o meio da arma: metade do caminho do punho (a origem da peça) ao canto mais longe
                Vector3 longe = arma.Pos.MaxBy(v => v.LengthSquared());
                apoio = (Vector3.Transform(longe * 0.5f, arma.Ajuste() * m.Espaco), m.Osso);
                pulsoApoio = (mo.Espaco.Translation, mo.Osso);
            }
            else avisos.Add($"a arma de 2 mãos ({arma.Nome}) precisa do encaixe e do braço da outra mão: ficou com uma mão só");
        }
        int ip = Ps2.Ps2Personagem.Escolher([.. clipes.Select(c => c.Nome)], "parado");
        IaClipeRig? parado = ip >= 0 ? clipes[ip] : null;
        foreach (string espera in new[] { Baixa, Pronta })
        {
            var rot = new Quaternion[Quadros][];
            var raiz = new Vector3[Quadros];
            for (int f = 0; f < Quadros; f++)
            {
                int fb = parado == null ? 0 : f % parado.Rot.Length;
                rot[f] = parado != null ? (Quaternion[])parado.Rot[fb].Clone() : [.. Enumerable.Range(0, o.Length).Select(b => IaRig.RotacaoLocalDeLiga(o, b))];
                raiz[f] = parado != null ? parado.Raiz[fb] : o.FirstOrDefault(x => x.Pai < 0)?.Liga.Translation ?? Vector3.Zero;
                float t = f / (float)Quadros;
                // o braço à frente (o giro em volta do X do jogo leva o braço caído para +Z) e o cotovelo dobrado
                (float ombro, float cotovelo) = espera == Pronta ? (65f, 45f) : (20f, 30f);
                Girar(o, rot[f], braco, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -ombro * MathF.PI / 180));
                Girar(o, rot[f], ante, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -cotovelo * MathF.PI / 180));
                // a respiração: o tronco sobe e desce 1,5° uma vez no clipe
                if (tronco >= 0) Girar(o, rot[f], tronco, Quaternion.CreateFromAxisAngle(Vector3.UnitX, 1.5f * MathF.PI / 180 * MathF.Sin(2 * MathF.PI * t)));
                // olhar para os lados: a cabeça vai a 30° de um lado e do outro
                if (cabeca >= 0 && arma.OlharLados) Girar(o, rot[f], cabeca, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 30f * MathF.PI / 180 * MathF.Sin(2 * MathF.PI * t)));
                if (apoio is { } ap && pulsoApoio is { } pu)
                {
                    var c = new IaClipeRig("", true, [rot[f]], [raiz[f]]);
                    Matrix4x4[] g = IaRig.Pose(o, c, 0);
                    Vector3 alvo = Vector3.Transform(ap.Ponto, Inversa(o[ap.Osso].Liga) * g[ap.Osso]);
                    Vector3 sh = g[bracoApoio].Translation, el = g[anteApoio].Translation;
                    Vector3 pulso = Vector3.Transform(pu.Ponto, Inversa(o[pu.Osso].Liga) * g[pu.Osso]);
                    float l1 = Vector3.Distance(sh, el), l2 = Vector3.Distance(el, pulso);
                    var (el2, pulso2) = PeTravado.Ik2(sh, el + new Vector3(0, -0.2f, -0.2f), alvo, l1, l2);
                    Girar(o, rot[f], bracoApoio, IaRig.Giro(el - sh, el2 - sh));
                    g = IaRig.Pose(o, c, 0);
                    Vector3 el3 = g[anteApoio].Translation, pulso3 = Vector3.Transform(pu.Ponto, Inversa(o[pu.Osso].Liga) * g[pu.Osso]);
                    Girar(o, rot[f], anteApoio, IaRig.Giro(pulso3 - el3, pulso2 - el2));
                }
            }
            clipes.RemoveAll(c => c.Nome == (espera == Baixa ? ClipeBaixa : ClipePronta));
            var novo = new IaClipeRig(espera == Baixa ? ClipeBaixa : ClipePronta, true, rot, raiz);
            clipes.Add(novo);
            if (espera == arma.Espera && ip >= 0) clipes[ip] = novo with { Nome = clipes[ip].Nome };
        }
        // o "fechar_mao" e o "apontar" são o "parado" com os dedos (DT-236): passam a ser a espera com os dedos deles
        // (o tamanho de cada um fica)
        if (parado != null && ip >= 0)
            for (int k = 0; k < clipes.Count; k++)
            {
                if (Array.IndexOf(AnimacaoEdicao.ClipesDeMao, clipes[k].Nome) < 0) continue;
                IaClipeRig m = clipes[k], esp = clipes[ip];
                bool[] dedo = [.. Enumerable.Range(0, o.Length).Select(b => m.Rot[0][b] != parado.Rot[0][b])];
                var r = new Quaternion[m.Rot.Length][];
                var rz = new Vector3[m.Rot.Length];
                for (int f = 0; f < r.Length; f++)
                {
                    r[f] = (Quaternion[])esp.Rot[f % esp.Rot.Length].Clone();
                    rz[f] = esp.Raiz[f % esp.Raiz.Length];
                    for (int b = 0; b < o.Length; b++)
                        if (dedo[b]) r[f][b] = m.Rot[f][b];
                }
                clipes[k] = m with { Rot = r, Raiz = rz };
            }
        return clipes;
    }

    private static Matrix4x4 Inversa(Matrix4x4 m) => Matrix4x4.Invert(m, out Matrix4x4 i) ? i : Matrix4x4.Identity;

    /// <summary>Gira o osso <paramref name="b"/> por <paramref name="mundo"/> (no espaço do jogo, em volta da junta dele); os filhos vão junto.</summary>
    private static void Girar(IaOsso[] o, Quaternion[] rot, int b, Quaternion mundo)
    {
        // o global do pai: qg = q[raiz] * ... * q[pai] (Hamilton; o mesmo do IaRig.Pose)
        Quaternion pai = Global(o, rot, o[b].Pai);
        rot[b] = Quaternion.Normalize(Quaternion.Inverse(pai) * mundo * pai * rot[b]);
    }

    private static Quaternion Global(IaOsso[] o, Quaternion[] rot, int b)
    {
        Quaternion g = Quaternion.Identity;
        var cadeia = new List<int>();
        for (int a = b; a >= 0; a = o[a].Pai) cadeia.Add(a);
        for (int k = cadeia.Count - 1; k >= 0; k--) g *= rot[cadeia[k]];
        return g;
    }
}
