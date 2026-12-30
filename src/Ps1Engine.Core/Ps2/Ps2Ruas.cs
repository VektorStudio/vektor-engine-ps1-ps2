using System.Numerics;

namespace Ps1Engine.Core.Ps2;

/// <summary>Uma rua desenhada (MV3): a linha do meio no chão (x, z, em metros), as faixas de cada mão, a largura de uma
/// faixa e a velocidade da rua (m/s). Mão única = <c>FaixasVolta</c> 0. Os números são do jogo: a malha não tem padrão.</summary>
public sealed record Ps2Rua(string Nome, IReadOnlyList<Vector2> Pontos, int FaixasIda, int FaixasVolta, float LarguraFaixa, float Velocidade);

/// <summary>Um semáforo num cruzamento: o ponto (perto do nó) e os segundos de verde e de amarelo de cada fase.</summary>
public sealed record Ps2Semaforo(Vector2 Ponto, float Verde, float Amarelo);

/// <summary>Um nó da malha: o ponto e o semáforo (-1 = sem).</summary>
public readonly record struct Ps2RuaNo(Vector2 Pos, int Semaforo, bool Cruzamento = false);

/// <summary>Uma faixa, sempre de um nó a outro e no sentido em que se anda: o começo e o fim já deslocados para a faixa
/// (a mão é a da direita), a velocidade, a rua e o trecho (o pedaço da rua entre os dois nós), a fase do semáforo no fim
/// (0 ou 1) e as faixas em que ela continua (<c>Ligacoes[Primeira .. Primeira + Quantas]</c>). O comprimento vai pronto
/// para o console não tirar a raiz.</summary>
public readonly record struct Ps2Faixa(int De, int Para, Vector2 Inicio, Vector2 Fim, float Velocidade, int Rua, int Trecho, int Fase,
                                       int Primeira, int Quantas)
{
    public float Comprimento => Vector2.Distance(Inicio, Fim);
}

/// <summary>O semáforo do nó, com o tempo de cada fase.</summary>
public readonly record struct Ps2RuaSinal(int No, float Verde, float Amarelo);

/// <summary>
/// A malha de ruas do PS2 (MV3, 28/11/2026): as ruas desenhadas viram um grafo de nós (os cruzamentos, as pontas e as
/// curvas) e faixas com as mãos, a velocidade, as ligações de cada faixa no cruzamento e os semáforos com duas fases (o eixo
/// da primeira rua que chega e o outro). Ruas se juntam onde têm um ponto em comum (até <c>juntar</c> metros); duas ruas
/// que se cruzam sem o ponto viram um problema, como o semáforo fora de um cruzamento. No cruzamento, a faixa não faz
/// retorno; na ponta sem saída, faz. O arquivo do jogo (<c>RUA1</c>, little-endian como o EE) é o que o trânsito do MV4 lê,
/// sem conta no console: as faixas já deslocadas e as ligações prontas.
/// </summary>
public sealed class Ps2Malha
{
    public const uint Magica = 0x31415552; /* "RUA1" */

    public List<Ps2RuaNo> Nos { get; } = [];
    public List<Ps2Faixa> Faixas { get; } = [];
    public List<int> Ligacoes { get; } = [];
    public List<Ps2RuaSinal> Sinais { get; } = [];
    public List<string> Problemas { get; } = [];

    /// <summary>A cidade de teste do bloco MV (MV8 e MV9): uma grade de 4 x 4 cruzamentos a cada 100 m, todas as ruas de mão
    /// dupla (1 + 1 faixas de 3,5 m a 13,9 m/s, os 50 km/h), semáforo nos 4 do meio (20 s de verde, 3 de amarelo) e os outros
    /// sem semáforo. Os números são do teste, não de uma cidade de verdade.</summary>
    public static Ps2Malha CidadeDeTeste()
    {
        var ruas = new List<Ps2Rua>();
        for (int i = 0; i < 4; i++)
        {
            ruas.Add(new Ps2Rua($"Norte {i}", [.. Enumerable.Range(0, 4).Select(k => new Vector2(i * 100f, k * 100f))], 1, 1, 3.5f, 13.9f));
            ruas.Add(new Ps2Rua($"Leste {i}", [.. Enumerable.Range(0, 4).Select(k => new Vector2(k * 100f, i * 100f))], 1, 1, 3.5f, 13.9f));
        }
        Ps2Semaforo[] sinais = [new(new(100, 100), 20f, 3f), new(new(200, 100), 20f, 3f), new(new(100, 200), 20f, 3f), new(new(200, 200), 20f, 3f)];
        return Montar(ruas, sinais);
    }

    public static Ps2Malha Montar(IReadOnlyList<Ps2Rua> ruas, IReadOnlyList<Ps2Semaforo> semaforos, float juntar = 0.5f)
    {
        var m = new Ps2Malha();
        var trechos = new List<(int A, int B, int Rua)>();
        for (int r = 0; r < ruas.Count; r++)
        {
            var rua = ruas[r];
            if (rua.Pontos.Count < 2 || rua.FaixasIda < 0 || rua.FaixasVolta < 0 || rua.FaixasIda + rua.FaixasVolta < 1
                || rua.LarguraFaixa <= 0f || rua.Velocidade <= 0f)
            {
                m.Problemas.Add($"a rua \"{rua.Nome}\" precisa de 2 pontos, de uma faixa, da largura e da velocidade");
                continue;
            }
            int antes = m.No(rua.Pontos[0], juntar);
            for (int i = 1; i < rua.Pontos.Count; i++)
            {
                int n = m.No(rua.Pontos[i], juntar);
                if (n != antes) trechos.Add((antes, n, r));
                antes = n;
            }
        }
        /* MV8: no cruzamento (3 trechos ou mais), as faixas param na boca dele: o recuo é a metade da rua mais larga que
           chega ali e meio metro; a travessia é a curva de uma faixa para a outra (o simulador achou o carro parado na
           linha dentro da faixa que cruza) */
        var recuo = new float[m.Nos.Count];
        for (int n = 0; n < m.Nos.Count; n++)
        {
            var aqui = trechos.Where(t => t.A == n || t.B == n).ToList();
            /* a esquina (2 trechos que viram mais de 10 graus) também: sem o recuo, a curva de uma mão cruzava a outra */
            bool esquina = false;
            if (aqui.Count == 2)
            {
                Vector2 Sai((int A, int B, int Rua) t) => Vector2.Normalize(m.Nos[t.A == n ? t.B : t.A].Pos - m.Nos[n].Pos);
                esquina = Vector2.Dot(Sai(aqui[0]), Sai(aqui[1])) > -0.985f;
            }
            if (aqui.Count >= 3 || esquina)
                recuo[n] = aqui.Max(t => (ruas[t.Rua].FaixasIda + ruas[t.Rua].FaixasVolta) * ruas[t.Rua].LarguraFaixa * 0.5f) + 0.5f;
        }
        for (int t = 0; t < trechos.Count; t++)
        {
            var (a, b, r) = trechos[t];
            var rua = ruas[r];
            Vector2 pa = m.Nos[a].Pos, pb = m.Nos[b].Pos, d = Vector2.Normalize(pb - pa), dir = new(d.Y, -d.X);
            if (recuo[a] + recuo[b] >= Vector2.Distance(pa, pb) - 1f)
            {
                m.Problemas.Add($"a rua \"{rua.Nome}\" tem um trecho mais curto que os dois cruzamentos dele");
                continue;
            }
            pa += d * recuo[a];
            pb -= d * recuo[b];
            float w = rua.LarguraFaixa, meio = rua.FaixasVolta == 0 ? rua.FaixasIda * 0.5f : 0f;
            for (int i = 0; i < rua.FaixasIda; i++)
            {
                var o = dir * ((i + 0.5f - meio) * w);
                m.Faixas.Add(new Ps2Faixa(a, b, pa + o, pb + o, rua.Velocidade, r, t, 0, 0, 0));
            }
            meio = rua.FaixasIda == 0 ? rua.FaixasVolta * 0.5f : 0f;
            for (int i = 0; i < rua.FaixasVolta; i++)
            {
                var o = -dir * ((i + 0.5f - meio) * w);
                m.Faixas.Add(new Ps2Faixa(b, a, pb + o, pa + o, rua.Velocidade, r, t, 0, 0, 0));
            }
        }
        m.Ligar();
        for (int i = 0; i < m.Nos.Count; i++)
            if (m.Grau(i) >= 3) m.Nos[i] = m.Nos[i] with { Cruzamento = true }; /* onde o trânsito sem semáforo dá a vez (MV4) */
        m.Semaforos(semaforos, juntar);
        m.Cruzamentos(trechos, ruas);
        return m;
    }

    private int No(Vector2 p, float juntar)
    {
        for (int i = 0; i < Nos.Count; i++)
            if (Vector2.Distance(Nos[i].Pos, p) <= juntar) return i;
        Nos.Add(new Ps2RuaNo(p, -1));
        return Nos.Count - 1;
    }

    private int Grau(int n)
    {
        var t = new HashSet<int>();
        foreach (var f in Faixas)
            if (f.De == n || f.Para == n) t.Add(f.Trecho);
        return t.Count;
    }

    /* cada faixa continua nas que saem do nó em que ela acaba, menos o retorno (o mesmo trecho), que só vale sem saída */
    private void Ligar()
    {
        for (int i = 0; i < Faixas.Count; i++)
        {
            var f = Faixas[i];
            int primeira = Ligacoes.Count;
            for (int k = 0; k < Faixas.Count; k++)
                if (Faixas[k].De == f.Para && Faixas[k].Trecho != f.Trecho) Ligacoes.Add(k);
            if (Ligacoes.Count == primeira)
                for (int k = 0; k < Faixas.Count; k++)
                    if (Faixas[k].De == f.Para) Ligacoes.Add(k);
            Faixas[i] = f with { Primeira = primeira, Quantas = Ligacoes.Count - primeira };
        }
    }

    /* o semáforo vai ao nó mais perto; a fase 0 é o eixo do primeiro trecho que chega ao nó, a 1 o outro (mais de 45 graus) */
    private void Semaforos(IReadOnlyList<Ps2Semaforo> semaforos, float juntar)
    {
        foreach (var s in semaforos)
        {
            int n = -1;
            for (int i = 0; i < Nos.Count; i++)
                if (Vector2.Distance(Nos[i].Pos, s.Ponto) <= juntar) n = i;
            if (n < 0 || Grau(n) < 3 || Nos[n].Semaforo >= 0 || s.Verde <= 0f || s.Amarelo < 0f)
            {
                Problemas.Add($"o semáforo em ({s.Ponto.X:0.##}, {s.Ponto.Y:0.##}) precisa de um cruzamento só dele e do tempo do verde");
                continue;
            }
            Nos[n] = Nos[n] with { Semaforo = Sinais.Count };
            Sinais.Add(new Ps2RuaSinal(n, s.Verde, s.Amarelo));
            Vector2? eixo = null;
            for (int i = 0; i < Faixas.Count; i++)
            {
                var f = Faixas[i];
                if (f.Para != n) continue;
                var d = Vector2.Normalize(f.Fim - f.Inicio);
                eixo ??= d;
                Faixas[i] = f with { Fase = MathF.Abs(Vector2.Dot(d, eixo.Value)) >= 0.7071f ? 0 : 1 };
            }
        }
    }

    /* dois trechos de ruas diferentes que se cruzam fora de um nó: o desenho esqueceu o ponto do cruzamento */
    private void Cruzamentos(List<(int A, int B, int Rua)> t, IReadOnlyList<Ps2Rua> ruas)
    {
        for (int i = 0; i < t.Count; i++)
            for (int k = i + 1; k < t.Count; k++)
            {
                if (t[i].Rua == t[k].Rua || t[i].A == t[k].A || t[i].A == t[k].B || t[i].B == t[k].A || t[i].B == t[k].B) continue;
                if (Cruza(Nos[t[i].A].Pos, Nos[t[i].B].Pos, Nos[t[k].A].Pos, Nos[t[k].B].Pos))
                    Problemas.Add($"as ruas \"{ruas[t[i].Rua].Nome}\" e \"{ruas[t[k].Rua].Nome}\" se cruzam sem um ponto em comum");
            }
    }

    private static bool Cruza(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        static float X(Vector2 o, Vector2 p, Vector2 q) => (p.X - o.X) * (q.Y - o.Y) - (p.Y - o.Y) * (q.X - o.X);
        return X(a, b, c) * X(a, b, d) < 0f && X(c, d, a) * X(c, d, b) < 0f;
    }

    /// <summary>O arquivo do jogo: "RUA1", as 4 contagens (u16) e as tabelas (os nós, as faixas, as ligações e os
    /// semáforos), cada uma alinhada a 4 bytes.</summary>
    public byte[] Gravar()
    {
        if (Nos.Count > ushort.MaxValue || Faixas.Count > ushort.MaxValue || Ligacoes.Count > ushort.MaxValue)
            throw new InvalidOperationException("a malha passou de 65535 nós, faixas ou ligações");
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(Magica);
        w.Write((ushort)Nos.Count); w.Write((ushort)Faixas.Count); w.Write((ushort)Ligacoes.Count); w.Write((ushort)Sinais.Count);
        foreach (var n in Nos) { w.Write(n.Pos.X); w.Write(n.Pos.Y); w.Write((short)n.Semaforo); w.Write((ushort)(n.Cruzamento ? 1 : 0)); }
        foreach (var f in Faixas)
        {
            w.Write((ushort)f.De); w.Write((ushort)f.Para);
            w.Write(f.Inicio.X); w.Write(f.Inicio.Y); w.Write(f.Fim.X); w.Write(f.Fim.Y); w.Write(f.Velocidade); w.Write(f.Comprimento);
            w.Write((ushort)f.Rua); w.Write((ushort)f.Trecho); w.Write((ushort)f.Fase); w.Write((ushort)f.Primeira); w.Write((ushort)f.Quantas);
            w.Write((ushort)0);
        }
        foreach (var l in Ligacoes) w.Write((ushort)l);
        if ((Ligacoes.Count & 1) != 0) w.Write((ushort)0);
        foreach (var s in Sinais) { w.Write((ushort)s.No); w.Write((ushort)0); w.Write(s.Verde); w.Write(s.Amarelo); }
        w.Flush();
        return ms.ToArray();
    }

    public static Ps2Malha Ler(byte[] dados)
    {
        using var r = new BinaryReader(new MemoryStream(dados));
        if (r.ReadUInt32() != Magica) throw new InvalidDataException("não é uma malha de ruas (RUA1)");
        int nn = r.ReadUInt16(), nf = r.ReadUInt16(), nl = r.ReadUInt16(), ns = r.ReadUInt16();
        var m = new Ps2Malha();
        for (int i = 0; i < nn; i++)
        {
            var p = new Vector2(r.ReadSingle(), r.ReadSingle());
            int s = r.ReadInt16();
            bool cruza = (r.ReadUInt16() & 1) != 0;
            m.Nos.Add(new Ps2RuaNo(p, s, cruza));
        }
        for (int i = 0; i < nf; i++)
        {
            int de = r.ReadUInt16(), para = r.ReadUInt16();
            var ini = new Vector2(r.ReadSingle(), r.ReadSingle());
            var fim = new Vector2(r.ReadSingle(), r.ReadSingle());
            float vel = r.ReadSingle();
            r.ReadSingle(); /* o comprimento sai do começo e do fim */
            int rua = r.ReadUInt16(), trecho = r.ReadUInt16(), fase = r.ReadUInt16(), pri = r.ReadUInt16(), qt = r.ReadUInt16();
            r.ReadUInt16();
            m.Faixas.Add(new Ps2Faixa(de, para, ini, fim, vel, rua, trecho, fase, pri, qt));
        }
        for (int i = 0; i < nl; i++) m.Ligacoes.Add(r.ReadUInt16());
        if ((nl & 1) != 0) r.ReadUInt16();
        for (int i = 0; i < ns; i++)
        {
            int no = r.ReadUInt16();
            r.ReadUInt16();
            m.Sinais.Add(new Ps2RuaSinal(no, r.ReadSingle(), r.ReadSingle()));
        }
        return m;
    }
}
