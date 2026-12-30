using System.Diagnostics;
using System.Globalization;
using Ps1Engine.Core.Scripting;

namespace Ps1Engine.Core.World;

/// <summary>Um problema achado pelo simulador: a sala, o lugar (unidades da GTE, 1 m = 1024) e o motivo.</summary>
public sealed record SimFalha(uint Sala, int X, int Z, string Motivo);

/// <summary>O resultado do <see cref="SimuladorSemEmulador"/>.</summary>
public sealed record SimResultado(ProvaResultado Prova, bool Detector, int Salas, int Pontos, int Pulados, int Spawns, int Interacoes,
    int Portas, IReadOnlyList<SimFalha> Falhas, IReadOnlyList<string> Avisos, double Segundos)
{
    /// <summary>Aprovado: o jogo pode ser terminado (a prova do final), o detector funciona e nenhum ponto falhou.</summary>
    public bool Ok => Prova.Ok && Detector && Falhas.Count == 0;
}

/// <summary>
/// H1 (11/11/2026): o jogo conferido sem emulador, em segundos, pelo rooms.json, as cenas, o roteiro e os scripts.
/// <list type="bullet">
/// <item>(a) o softlock: a prova do final (<see cref="ProvaDoFinal"/>, H8): do começo, cada porta trancada tem a chave
/// alcançável antes dela, o final é alcançável e nenhum estado fica sem saída (um item gasto antes da hora);</item>
/// <item>(b) a queda e o andar: o robô do ROBOTEST do PS1 com a mesma conta da colisão do jogo (o collision.c em
/// <see cref="RoomCollision"/>: o empurrão das caixas, o "não cabe no vão" do DT-414, o degrau e a gravidade), numa grade
/// de 0,5 m em cada sala (o ROBOTEST, no emulador, fica em até 7 x 7 pontos por causa do desenho): de cada ponto anda
/// 1 m para os 4 lados a 4 m/s e não pode atravessar caixa, ficar dentro dela nem sair dos limites da sala; os inimigos
/// nascem dentro da sala e fora das caixas; as interações e as portas têm lugar para o jogador ficar.</item>
/// </list>
/// O que fica de fora (o ROBOTEST do emulador cobre): as linhas do quadro, as entidades escondidas pelos scripts e o
/// terreno de altura (a sala com terreno anda no chão plano aqui).
/// </summary>
public static class SimuladorSemEmulador
{
    /// <summary>O passo do robô: 4 m/s a 60 quadros por segundo (ROBO_PASSO no main.c).</summary>
    public const int Passo = 68;

    /// <summary>A grade dos pontos de partida: 0,5 m.</summary>
    public const int Grade = 512;

    /// <summary>A altura do corpo (BODY_HEIGHT no collision.c: 1,8 m).</summary>
    public const int Corpo = 1843;

    /// <summary>O máximo de pontos por sala (a grade cresce em salas enormes).</summary>
    public const int MaxPontosPorSala = 20_000;

    public static SimResultado Simular(string projectDir)
    {
        var relogio = Stopwatch.StartNew();
        var falhas = new List<SimFalha>();
        var avisos = new List<string>();
        ProvaResultado prova = ProvaDoFinal.Analisar(projectDir);
        bool detector = Detector();
        int salas = 0, pontos = 0, pulados = 0, spawns = 0, inters = 0, portas = 0;
        WorldFile? mundo = WorldFile.TryLoadQuiet(projectDir, avisos);
        if (mundo != null)
        {
            GameFlowDef fluxo;
            try
            {
                fluxo = GameFlowDef.Load(projectDir);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
            {
                avisos.Add("game_flow.json ilegível: " + ex.Message);
                fluxo = new GameFlowDef();
            }
            foreach (WorldRoomDef r in mundo.Rooms)
            {
                var problemas = new List<string>();
                WorldBuilder.ColisaoDaSalaSemBuild(projectDir, mundo, fluxo, r, problemas, out List<RoomColliderExport> caixas, out List<(int[] Pos, string Nome)> inimigos);
                avisos.AddRange(problemas);
                int x0 = WorldBuilder.ToUnits(r.BoundsMin[0]), z0 = WorldBuilder.ToUnits(r.BoundsMin[2]);
                int x1 = WorldBuilder.ToUnits(r.BoundsMax[0]), z1 = WorldBuilder.ToUnits(r.BoundsMax[2]);
                var lim = new Limites(x0, z0, x1, z1);
                int r0 = RoomCollision.PlayerRadiusUnits;
                if (x1 - x0 <= 2 * r0 || z1 - z0 <= 2 * r0) continue;
                salas++;
                int passo = Grade;
                while ((long)((x1 - x0) / passo + 1) * ((z1 - z0) / passo + 1) > MaxPontosPorSala) passo += Grade;
                for (int z = z0 + r0; z <= z1 - r0; z += passo)
                {
                    for (int x = x0 + r0; x <= x1 - r0; x += passo)
                    {
                        if (Dentro(caixas, x, z, 0))
                        {
                            pulados++;
                            continue;
                        }
                        pontos++;
                        int ruim = 0;
                        ruim |= Andar(caixas, x, z, 0, Passo, 0, 15, lim);
                        ruim |= Andar(caixas, x, z, 0, -Passo, 0, 15, lim);
                        ruim |= Andar(caixas, x, z, 0, 0, Passo, 15, lim);
                        ruim |= Andar(caixas, x, z, 0, 0, -Passo, 15, lim);
                        if (ruim != 0) falhas.Add(new SimFalha(r.Id, x, z, Motivos(ruim)));
                    }
                }
                foreach ((int[] p, string nome) in inimigos)
                {
                    spawns++;
                    bool naSala = p[0] >= x0 && p[0] <= x1 && p[2] >= z0 && p[2] <= z1;
                    if (!naSala) falhas.Add(new SimFalha(r.Id, p[0], p[2], $"inimigo '{nome}' nasce fora da sala"));
                    else if (Dentro(caixas, p[0], p[2], p[1])) falhas.Add(new SimFalha(r.Id, p[0], p[2], $"inimigo '{nome}' nasce dentro de uma caixa"));
                }
                foreach (WorldInteractionDef it in r.Interactions)
                {
                    if ((byte)it.Kind == 3) continue; // o alvo se acerta de longe, com o tiro (sem lugar para ficar), como no ROBOTEST
                    if (it.Min is not { Length: 3 } || it.Max is not { Length: 3 }) continue;
                    inters++;
                    int[] mn = [.. it.Min.Select(WorldBuilder.ToUnits)], mx = [.. it.Max.Select(WorldBuilder.ToUnits)];
                    if (!Alcanca(caixas, mn, mx, mx[1]))
                        falhas.Add(new SimFalha(r.Id, (mn[0] + mx[0]) / 2, (mn[2] + mx[2]) / 2, $"interação \"{it.Lines.FirstOrDefault()}\" sem lugar para ficar"));
                }
                foreach (WorldPortalDef pt in mundo.Portals.Where(p => p.From == r.Id))
                {
                    if (pt.TriggerMin is not { Length: 3 } || pt.TriggerMax is not { Length: 3 }) continue;
                    portas++;
                    int[] mn = [.. pt.TriggerMin.Select(WorldBuilder.ToUnits)], mx = [.. pt.TriggerMax.Select(WorldBuilder.ToUnits)];
                    if (!Alcanca(caixas, mn, mx, mx[1]))
                        falhas.Add(new SimFalha(r.Id, (mn[0] + mx[0]) / 2, (mn[2] + mx[2]) / 2, $"porta para a sala {pt.To} sem lugar para ficar"));
                }
            }
        }
        relogio.Stop();
        return new SimResultado(prova, detector, salas, pontos, pulados, spawns, inters, portas, falhas, avisos, relogio.Elapsed.TotalSeconds);
    }

    /// <summary>As linhas do relatório (a última diz se passou).</summary>
    public static List<string> Linhas(SimResultado r, int maxFalhas = 40)
    {
        var ci = CultureInfo.InvariantCulture;
        var l = new List<string>(ProvaDoFinal.Linhas(r.Prova));
        l.Add(string.Create(ci, $"Robô sem emulador (H1): {r.Salas} salas, {r.Pontos} pontos de partida ({r.Pulados} dentro de objetos), {r.Spawns} inimigos, {r.Interacoes} interações, {r.Portas} portas; {r.Falhas.Count} falha(s); detector {(r.Detector ? "ok" : "FALHOU")}."));
        foreach (SimFalha f in r.Falhas.Take(maxFalhas))
            l.Add(string.Create(ci, $"  sala {f.Sala} em ({f.X / 1024.0:0.00}, {f.Z / 1024.0:0.00}) m: {f.Motivo}"));
        if (r.Falhas.Count > maxFalhas) l.Add($"  ... e mais {r.Falhas.Count - maxFalhas}.");
        l.AddRange(r.Avisos.Select(a => "  aviso: " + a));
        l.Add(string.Create(ci, $"Tempo: {r.Segundos:0.00} s."));
        return l;
    }

    /// <summary>Os limites da sala (a caixa do rooms.json, em unidades).</summary>
    public readonly record struct Limites(int X0, int Z0, int X1, int Z1);

    private static string Motivos(int ruim) => string.Join(" ", new[] { (1, "atravessou"), (2, "dentro"), (4, "saiu_da_sala") }.Where(m => (ruim & m.Item1) != 0).Select(m => m.Item2));

    /// <summary>robo_solid: a caixa conta para o corpo nesta altura (a de um item some quando ele é pego: não conta).</summary>
    public static bool Solida(RoomColliderExport b, int pes)
    {
        if (b.ItemId != 0) return false;
        if (b.Y1 < pes - Corpo || b.Y0 > pes) return false;
        if ((b.Flags & RoomCollision.ColliderFloor) != 0 && b.Y0 >= pes - RoomCollision.StepUpUnits) return false;
        return true;
    }

    /// <summary>robo_inside: o centro mais perto que o raio de alguma caixa sólida (folga de 4 unidades).</summary>
    public static bool Dentro(IReadOnlyList<RoomColliderExport> caixas, int x, int z, int pes)
    {
        int r = RoomCollision.PlayerRadiusUnits - 4;
        foreach (RoomColliderExport b in caixas)
        {
            if (!Solida(b, pes)) continue;
            int cx = Math.Clamp(x, b.X0, b.X1), cz = Math.Clamp(z, b.Z0, b.Z1);
            int dx = x - cx, dz = z - cz;
            if (dx * dx + dz * dz < r * r) return true;
        }
        return false;
    }

    /// <summary>robo_crossed: o segmento do passo corta o miolo de alguma caixa sólida (1 unidade para dentro)?</summary>
    public static bool Atravessou(IReadOnlyList<RoomColliderExport> caixas, int x0, int z0, int x1, int z1, int pes)
    {
        foreach (RoomColliderExport b in caixas)
        {
            if (!Solida(b, pes)) continue;
            int bx0 = b.X0 + 1, bx1 = b.X1 - 1, bz0 = b.Z0 + 1, bz1 = b.Z1 - 1;
            if (bx0 >= bx1 || bz0 >= bz1) continue;
            int t0 = 0, t1 = 1024;
            int[] d = [x1 - x0, z1 - z0], p = [x0, z0], lo = [bx0, bz0], hi = [bx1, bz1];
            bool bate = true;
            for (int e = 0; e < 2 && bate; e++)
            {
                if (d[e] == 0)
                {
                    if (p[e] < lo[e] || p[e] > hi[e]) bate = false;
                    continue;
                }
                int u = (lo[e] - p[e]) * 1024 / d[e], v = (hi[e] - p[e]) * 1024 / d[e];
                if (u > v) (u, v) = (v, u);
                if (u > t0) t0 = u;
                if (v < t1) t1 = v;
                if (t0 > t1) bate = false;
            }
            if (bate) return true;
        }
        return false;
    }

    /// <summary>Collision_Penetra (com nenhum item pego): o corpo invade alguma caixa?</summary>
    public static bool Penetra(IReadOnlyList<RoomColliderExport> caixas, int x, int z, int pes, int raio)
    {
        int r = raio - 4;
        foreach (RoomColliderExport b in caixas)
        {
            if (x + r <= b.X0 || x - r >= b.X1 || z + r <= b.Z0 || z - r >= b.Z1) continue;
            if (b.Y1 < pes - Corpo || b.Y0 > pes) continue;
            if ((b.Flags & RoomCollision.ColliderFloor) != 0 && b.Y0 >= pes - RoomCollision.StepUpUnits) continue;
            int dx = x - Math.Clamp(x, b.X0, b.X1), dz = z - Math.Clamp(z, b.Z0, b.Z1);
            if (dx * dx + dz * dz < r * r) return true;
        }
        return false;
    }

    /// <summary>robo_reachable: alguém de pé cabe em algum dos 5 x 5 pontos do chão da caixa?</summary>
    public static bool Alcanca(IReadOnlyList<RoomColliderExport> caixas, int[] min, int[] max, int pes)
    {
        for (int i = 0; i < 5; i++)
            for (int k = 0; k < 5; k++)
                if (!Dentro(caixas, min[0] + (max[0] - min[0]) * i / 4, min[2] + (max[2] - min[2]) * k / 4, pes)) return true;
        return false;
    }

    /// <summary>
    /// robo_walk: n passos de (x, z) na direção (dx, dz) pelo passo do PlayerPhysics (Collision_KeepInRoom,
    /// Collision_Resolve, o "não cabe no vão" e Collision_StepY); devolve os motivos: 1 atravessou, 2 dentro, 4 saiu.
    /// Sem limites (null), o passo não segura o jogador na sala (o detector).
    /// </summary>
    public static int Andar(IReadOnlyList<RoomColliderExport> caixas, int x, int z, int y, int dx, int dz, int n, Limites? lim)
    {
        int ruim = 0, queda = 0, repouso = y, raio = RoomCollision.PlayerRadiusUnits;
        for (int s = 0; s < n; s++)
        {
            int px = x, pz = z;
            x += dx;
            z += dz;
            if (lim is { } l)
            {
                x = Math.Clamp(x, l.X0, l.X1);
                z = Math.Clamp(z, l.Z0, l.Z1);
            }
            (x, z) = RoomCollision.ResolveUnits(caixas, x, z, y, raio);
            if (Penetra(caixas, x, z, y, raio) && !Penetra(caixas, px, pz, y, raio))
            {
                x = px;
                z = pz;
            }
            RoomCollision.StepUnits(caixas, x, z, ref y, ref queda, repouso);
            if (queda == 0) repouso = y;
            if (Atravessou(caixas, px, pz, x, z, y)) ruim |= 1;
            if (Dentro(caixas, x, z, y)) ruim |= 2;
            if (lim is { } m && (x < m.X0 - raio || x > m.X1 + raio || z < m.Z0 - raio || z > m.Z1 + raio)) ruim |= 4;
        }
        return ruim;
    }

    /// <summary>
    /// O detector (o mesmo do ROBOTEST): andando contra uma parede fina de 10 cm não acusa nada; o salto de 20 cm por
    /// cima dela e o centro dentro dela, acusa; o vão de 41 cm do DT-414 não deixa passar nem fica dentro.
    /// </summary>
    public static bool Detector()
    {
        RoomColliderExport[] parede = [new(1024, -1024, 1126, 1024, -1843, 0, 0)];
        int andou = Andar(parede, 0, 0, 0, Passo, 0, 40, null);
        bool salto = Atravessou(parede, 1000, 0, 1200, 0, 0), dentro = Dentro(parede, 1070, 0, 0);
        RoomColliderExport[] vao = [new(-4301, 4096, -922, 4301, -1843, -154, 0), new(-3482, 2867, -3277, 3686, -1024, -154, 0)];
        int vaoRuim = Andar(vao, -2304, 3840, 0, -Passo, 0, 15, null);
        return andou == 0 && vaoRuim == 0 && salto && dentro;
    }
}
