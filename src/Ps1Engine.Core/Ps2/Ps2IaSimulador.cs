namespace Ps1Engine.Core.Ps2;

/// <summary>
/// O simulador da IA dos inimigos do PS2 no Studio (07/11, a parte da IA do porte do PS1): a mesma conta do
/// <c>Ent_Quadro</c> do <c>entidade.c</c> da engine, quadro a quadro (1/60 s), para uma entidade só e sem paredes (sem o
/// campo de direções: ela vai direto ao jogador). Os padrões de fábrica são os do <c>Ent_Criar</c>; o que o spawn diz (a
/// visão, o alcance, a velocidade, a vida, a recarga do ataque e a patrulha) troca o padrão, como no <c>spawn.c</c>.
/// </summary>
public sealed class Ps2IaSimulador
{
    public enum EstadoIa { Parado, Olhar, Patrulha, Perseguir, Atacar, Dano, Morto }

    /// <summary>Um evento do quadro, como os do <c>Ent_Eventos</c>: "falar" (o NPC) ou "ataque" (com o estágio).</summary>
    public readonly record struct EventoIa(int Quadro, string Nome, int Valor);

    public string Tipo { get; }
    public float X { get; private set; }
    public float Z { get; private set; }
    public float Yaw { get; private set; }
    public float Visao { get; }
    public float Alcance { get; }
    /// <summary>Metros por quadro (a 60 quadros por segundo).</summary>
    public float Velocidade { get; }
    public int Hp { get; private set; }
    public int HpMax { get; }
    public int Recarga { get; }
    public EstadoIa Estado { get; private set; }
    public int QuadrosNoEstado { get; private set; }
    public int Quadro { get; private set; }
    public List<EventoIa> Eventos { get; } = [];

    private readonly List<(float X, float Z)> _patrulha;
    private int _patI, _espera;
    private const int Estagio = 1;

    /// <summary>Os padrões de fábrica de cada tipo (o <c>Ent_Criar</c>): (visão, alcance, velocidade, vida, recarga).</summary>
    public static (float Visao, float Alcance, float Velocidade, int Hp, int Recarga) Padrao(string tipo) => tipo switch
    {
        "npc" => (3f, 1.5f, 0.05f, 1, 60),
        "chefe" => (8f, 1.5f, 0.06f, 300, 60),
        _ => (8f, 1.5f, 0.05f, 30, 60),
    };

    public Ps2IaSimulador(PontoSpawn p)
    {
        Tipo = p.Tipo;
        var d = Padrao(p.Tipo);
        X = p.X;
        Z = p.Z;
        Yaw = p.Yaw;
        Visao = p.Visao > 0 ? p.Visao : d.Visao;
        Alcance = p.Alcance > 0 ? p.Alcance : d.Alcance;
        Velocidade = p.Velocidade > 0 ? p.Velocidade : d.Velocidade;
        Hp = HpMax = p.Hp > 0 ? p.Hp : d.Hp;
        Recarga = p.Ataque > 0 ? p.Ataque : d.Recarga;
        _patrulha = [];
        for (int k = 0; k + 1 < p.Patrulha.Count; k += 2) _patrulha.Add((p.Patrulha[k], p.Patrulha[k + 1]));
        Estado = p.Tipo == "npc" ? EstadoIa.Parado : EstadoIa.Patrulha;
    }

    private void Mudar(EstadoIa e)
    {
        if (Estado == e) return;
        Estado = e;
        QuadrosNoEstado = 0;
    }

    private void Virar(float x, float z)
    {
        float alvo = MathF.Atan2(x - X, z - Z), d = alvo - Yaw;
        while (d > MathF.PI) d -= 2 * MathF.PI;
        while (d < -MathF.PI) d += 2 * MathF.PI;
        Yaw += Math.Clamp(d, -0.1f, 0.1f);
    }

    private void Andar(float dx, float dz)
    {
        X += dx * Velocidade;
        Z += dz * Velocidade;
    }

    /// <summary>O golpe do jogador: tira a vida; com 0, morre; senão, o estado de dano (15 quadros).</summary>
    public void Dano(int quanto)
    {
        if (Estado == EstadoIa.Morto) return;
        Hp = Math.Max(0, Hp - quanto);
        Mudar(Hp == 0 ? EstadoIa.Morto : EstadoIa.Dano);
    }

    /// <summary>Um quadro com o jogador em (jx, jz); <paramref name="xNovo"/>: o X apertado neste quadro (o NPC fala).</summary>
    public void Passo(float jx, float jz, bool xNovo = false)
    {
        Quadro++;
        QuadrosNoEstado++;
        float dx = jx - X, dz = jz - Z, d = MathF.Sqrt(dx * dx + dz * dz);
        if (Tipo == "npc")
        {
            if (d < Visao)
            {
                Mudar(EstadoIa.Olhar);
                Virar(jx, jz);
                if (xNovo && d < Alcance + 0.5f) Eventos.Add(new EventoIa(Quadro, "falar", 0));
            }
            else Mudar(EstadoIa.Parado);
        }
        else if (Estado == EstadoIa.Morto)
        {
            // fica no chão
        }
        else if (Estado == EstadoIa.Dano)
        {
            if (QuadrosNoEstado >= 15) Mudar(d < Visao ? EstadoIa.Perseguir : EstadoIa.Patrulha);
        }
        else if (d < Alcance)
        {
            Mudar(EstadoIa.Atacar);
            Virar(jx, jz);
            if (_espera > 0) _espera--;
            else
            {
                Eventos.Add(new EventoIa(Quadro, "ataque", Estagio));
                _espera = Recarga;
            }
        }
        else if (d < Visao)
        {
            Mudar(EstadoIa.Perseguir);
            float fx = dx / d, fz = dz / d;
            Virar(X + fx, Z + fz);
            Andar(fx, fz);
        }
        else
        {
            Mudar(EstadoIa.Patrulha);
            if (_patrulha.Count > 0)
            {
                var (ax, az) = _patrulha[_patI];
                float px = ax - X, pz = az - Z, pd = MathF.Sqrt(px * px + pz * pz);
                if (pd < 0.2f) _patI = (_patI + 1) % _patrulha.Count;
                else
                {
                    Virar(ax, az);
                    Andar(px / pd, pz / pd);
                }
            }
        }
    }

    /// <summary>O nome do estado como na tela do Studio.</summary>
    public static string Nome(EstadoIa e) => e switch
    {
        EstadoIa.Parado => "parado",
        EstadoIa.Olhar => "olhando",
        EstadoIa.Patrulha => "patrulhando",
        EstadoIa.Perseguir => "perseguindo",
        EstadoIa.Atacar => "atacando",
        EstadoIa.Dano => "levou dano",
        _ => "morto",
    };
}
