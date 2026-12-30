using System.Numerics;

namespace Ps1Engine.Core.Producao.Editor;

/// <summary>A pose da mão nos clipes (DT-236).</summary>
public enum PoseMao
{
    Aberta,
    Relaxada,
    Punho,
    Apontar,
}

/// <summary>
/// As animações dos ossos de edição que vão para o console (DT-236). Os personagens prontos não animam dedos, então os
/// ossos extras seguiam o pai parados. Aqui eles ganham movimento próprio, calculado das animações do corpo:
/// <list type="bullet">
/// <item><b>Os dedos</b> (PS2: o polegar, o indicador e os outros três juntos no "Médio1", 6 ossos nas duas mãos; PS1: uma
/// peça "Médio1" por mão com os quatro dedos, o polegar fica na mão): cada clipe tem uma pose de mão (<see cref="PoseDoClipe"/>:
/// o punho no "atacar", a mão relaxada no resto) e há dois clipes novos, "fechar_mao" e "apontar" (o corpo do "parado").
/// O dedo dobra em volta do eixo que atravessa a palma, para o lado da palma (a normal dela sai da direção da mão e do
/// lado do polegar).</item>
/// <item><b>O pescoço</b> fica com metade do giro da cabeça e <b>o ombro</b> com 30% do giro do braço: a pele entre os
/// dois não estica de uma vez.</item>
/// </list>
/// Tudo vira a rotação local de cada osso extra em cada quadro, no mesmo formato do <see cref="IaRig"/> (a conta é a do
/// <see cref="IaRig.Pose"/>: a rotação no mundo do osso é a local vezes a do pai).
/// </summary>
public static class AnimacaoEdicao
{
    /// <summary>Os clipes de mão que o personagem com dedos ganha (o corpo do "parado").</summary>
    public static readonly string[] ClipesDeMao = ["fechar_mao", "apontar"];

    /// <summary>Os quadros dos clipes de mão: só o começo do "parado", sem laço (a mão fica na pose; no PS2, ~8,6 KB por clipe).</summary>
    public const int QuadrosDeMao = 10;

    /// <summary>A pose da mão de cada clipe: o punho nos golpes, ao segurar a arma ("mirar", "atirar") e no "fechar_mao", o
    /// indicador esticado no "apontar".</summary>
    public static PoseMao PoseDoClipe(string clipe) => clipe switch
    {
        "atacar" or "socar" or "golpe" or "atirar" or "mirar" or "fechar_mao" => PoseMao.Punho,
        "apontar" => PoseMao.Apontar,
        "aberta" or "abrir_mao" => PoseMao.Aberta,
        _ => PoseMao.Relaxada,
    };

    /// <summary>Quanto o dedo dobra (graus) na pose: <paramref name="dedo"/> é "Polegar", "Indicador" ou "Médio" (os 3 de trás).</summary>
    public static float Curva(PoseMao pose, string dedo) => (pose, dedo) switch
    {
        (PoseMao.Aberta, _) => 0,
        (PoseMao.Relaxada, "Polegar") => 10,
        (PoseMao.Relaxada, "Indicador") => 18,
        (PoseMao.Relaxada, _) => 25,
        (PoseMao.Punho, "Polegar") => 45,
        (PoseMao.Punho, _) => 90,
        (PoseMao.Apontar, "Indicador") => 0,
        (PoseMao.Apontar, "Polegar") => 45,
        (PoseMao.Apontar, _) => 90,
        _ => 0,
    };

    /// <summary>A parte da cabeça que o pescoço acompanha e a do braço que o ombro acompanha.</summary>
    public const float PescocoDaCabeca = 0.5f, OmbroDoBraco = 0.3f;

    private static bool TemDedos(EsqueletoEditado e) =>
        e.Familia is FamiliaEdicao.Humano or FamiliaEdicao.Monstro && e.Osso("Médio1E") >= 0 && e.Osso("Médio1D") >= 0;

    /// <summary>Os ossos dos dedos que ficam no PS2 (6: o polegar, o indicador e o médio de cada mão; vazio = sem dedos).</summary>
    public static IReadOnlyList<string> DedosPs2(EsqueletoEditado e) =>
        TemDedos(e) ? ["Polegar1E", "Indicador1E", "Médio1E", "Polegar1D", "Indicador1D", "Médio1D"] : [];

    /// <summary>As peças dos dedos no PS1 (2: os quatro dedos de cada mão numa peça; o polegar fica na mão).</summary>
    public static IReadOnlyList<string> DedosPs1(EsqueletoEditado e) => TemDedos(e) ? ["Médio1E", "Médio1D"] : [];

    /// <summary>
    /// Para onde vai um dedo que não fica (a junta dos dedos na redução): o anelar e o mínimo vão para o "Médio1" do lado
    /// quando ele fica; o indicador também, se ele próprio não fica. Null = o caminho de sempre (o pai).
    /// </summary>
    public static string? Juntar(string nome, IReadOnlySet<string> ficam)
    {
        if (nome.Length < 2 || ficam.Contains(nome)) return null;
        char l = nome[^1];
        if (l is not ('E' or 'D')) return null;
        string medio = "Médio1" + l;
        if (!ficam.Contains(medio)) return null;
        string sem = nome[..^1];
        return sem is "Anelar1" or "Mínimo1" or "Indicador1" ? medio : null;
    }

    /// <summary>O grupo do osso de dedo ("Polegar", "Indicador" ou "Médio") ou null.</summary>
    private static string? Dedo(string nome) =>
        nome.StartsWith("Polegar1", StringComparison.Ordinal) ? "Polegar" :
        nome.StartsWith("Indicador1", StringComparison.Ordinal) ? "Indicador" :
        nome.StartsWith("Médio1", StringComparison.Ordinal) ? "Médio" : null;

    /// <summary>
    /// O eixo (no espaço de ligação do modelo, o do PS2) em volta do qual o dedo dobra para a palma: a palma tem a normal
    /// lado × (a direção da mão × o lado do polegar), e o eixo é a direção do dedo × a normal da palma (o giro positivo
    /// leva a ponta para a palma).
    /// </summary>
    public static (Vector3 Eixo, Vector3 Palma) EixoDaCurva(EsqueletoEditado e, string dedo)
    {
        char l = dedo[^1];
        OssoEditado mao = e.Ossos[e.Osso("Mão" + l)], o = e.Ossos[e.Osso(dedo)];
        Vector3 dMao = Vector3.Normalize(mao.Fim - mao.Inicio);
        Vector3 s = e.Ossos[e.Osso("Polegar1" + l)].Inicio - e.Ossos[e.Osso("Médio1" + l)].Inicio;
        s -= Vector3.Dot(s, dMao) * dMao;
        Vector3 palma = Vector3.Normalize(Vector3.Cross(dMao, s) * (l == 'E' ? 1 : -1));
        Vector3 d = Vector3.Normalize(o.Fim - o.Inicio);
        Vector3 eixo = Vector3.Cross(d, palma);
        if (eixo.LengthSquared() < 1e-8f) eixo = Vector3.Cross(dMao, palma);
        return (Vector3.Normalize(eixo), palma);
    }

    private static Matrix4x4 Rot(Matrix4x4 m) => m with { M41 = 0, M42 = 0, M43 = 0 };

    private static Matrix4x4 Rot(Quaternion q) => Matrix4x4.CreateFromQuaternion(q);

    /// <summary>O giro local (no espaço do osso: a rotação de ligação dele) da curva do dedo na pose; Identity se não é dedo.</summary>
    public static Matrix4x4 CurvaLocal(EsqueletoEditado e, IaOsso osso, PoseMao pose)
    {
        if (Dedo(osso.Nome) is not { } g || e.Osso(osso.Nome) < 0) return Matrix4x4.Identity;
        float graus = Curva(pose, g);
        if (graus == 0) return Matrix4x4.Identity;
        Vector3 eixo = EixoDaCurva(e, osso.Nome).Eixo;
        // o eixo no espaço do osso (vetor-linha: local = mundo · Rᵀ)
        Vector3 local = Vector3.Normalize(Vector3.TransformNormal(eixo, Matrix4x4.Transpose(Rot(osso.Liga))));
        return Matrix4x4.CreateFromAxisAngle(local, graus * MathF.PI / 180f);
    }

    /// <summary>
    /// As rotações dos ossos extras de cada clipe (os ossos de 0 a <paramref name="nConsole"/>-1 ficam como estão) e, se o
    /// personagem tem dedos, os clipes de mão a mais. <paramref name="ossos"/> é o rig reduzido (os pais antes dos filhos).
    /// </summary>
    public static List<IaClipeRig> Animar(EsqueletoEditado e, IaOsso[] ossos, int nConsole, IReadOnlyList<IaClipeRig> clipes)
    {
        int n = ossos.Length;
        var lista = new List<IaClipeRig>(clipes);
        bool dedos = ossos.Skip(nConsole).Any(o => Dedo(o.Nome) != null);
        if (dedos && lista.FirstOrDefault(c => c.Nome == "parado") is { } parado)
            foreach (string nome in ClipesDeMao)
                if (lista.All(c => c.Nome != nome))
                    lista.Add(new IaClipeRig(nome, false, [.. parado.Rot.Take(QuadrosDeMao).Select(r => (Quaternion[])r.Clone())], [.. parado.Raiz.Take(QuadrosDeMao)]));
        int cab = Array.FindIndex(ossos, o => o.Nome == "Cabeça");
        // o que cada extra acompanha: (o osso, a fração)
        var acompanha = new (int Osso, float Fracao)[n];
        var curva = new Matrix4x4[n];
        for (int b = 0; b < n; b++)
        {
            acompanha[b] = (-1, 0);
            if (b < nConsole) continue;
            string nome = ossos[b].Nome;
            if (nome == "Pescoço" && cab >= 0) acompanha[b] = (cab, PescocoDaCabeca);
            else if (nome is "OmbroE" or "OmbroD" && Array.FindIndex(ossos, o => o.Nome == "Braço" + nome[^1]) is int br and >= 0) acompanha[b] = (br, OmbroDoBraco);
        }
        var fixo = new Matrix4x4[n];
        for (int b = nConsole; b < n; b++) fixo[b] = Rot(IaRig.RotacaoLocalDeLiga(ossos, b));
        var r = new List<IaClipeRig>(lista.Count);
        foreach (IaClipeRig c in lista)
        {
            PoseMao pose = PoseDoClipe(c.Nome);
            for (int b = nConsole; b < n; b++) curva[b] = CurvaLocal(e, ossos[b], pose);
            var rot = new Quaternion[c.Rot.Length][];
            var g = new Matrix4x4[n];
            for (int f = 0; f < rot.Length; f++)
            {
                rot[f] = (Quaternion[])c.Rot[f].Clone();
                for (int b = 0; b < n; b++)
                {
                    int pai = ossos[b].Pai;
                    Matrix4x4 gp = pai >= 0 ? g[pai] : Matrix4x4.Identity;
                    if (b >= nConsole)
                    {
                        // seguindo o pai (como antes) e, por cima, o que este osso faz sozinho
                        Matrix4x4 segue = fixo[b] * gp;
                        Matrix4x4 desejo = curva[b] * segue;
                        if (acompanha[b].Osso is int a and >= 0)
                        {
                            // a rotação que o osso teria preso ao outro (a ligação dele relativa à do outro, levada pelo outro agora)
                            Matrix4x4 preso = Rot(ossos[b].Liga) * Matrix4x4.Transpose(Rot(ossos[a].Liga)) * g[a];
                            Quaternion q = Quaternion.Slerp(Quaternion.CreateFromRotationMatrix(segue), Quaternion.CreateFromRotationMatrix(preso), acompanha[b].Fracao);
                            desejo = curva[b] * Rot(q);
                        }
                        rot[f][b] = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(desejo * Matrix4x4.Transpose(gp)));
                    }
                    g[b] = Rot(rot[f][b]) * gp;
                }
            }
            r.Add(new IaClipeRig(c.Nome, c.Laco, rot, c.Raiz));
        }
        return r;
    }
}
