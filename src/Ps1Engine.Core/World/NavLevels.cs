using System.Numerics;

namespace Ps1Engine.Core.World;

/// <summary>
/// A grade de navegação dos inimigos com andares, igual ao nav.c do jogo (inteiros, unidades, a mesma ordem): células de
/// <see cref="CellSize"/> unidades no piso da sala, cada uma com até <see cref="UsedLevels"/> lugares em pé (o chão e o
/// topo das caixas de piso, na altura do Collision_GroundY); um lugar é bloqueado se a colisão empurraria quem está
/// parado nele. As passagens seguem a física: saindo de um lugar na altura h para a célula vizinha, chega-se ao lugar
/// da altura do chão de lá para quem tem os pés em h (sobe um degrau ou cai). O Studio mostra cada andar no Viewport
/// (🧭) e os testes conferem os mesmos números que o PS1 imprime (NAVFLOORTEST, NAV3TEST).
/// </summary>
/// <remarks>
/// QH2m3 (12/11/2026, os mapas maiores): a grade é montada pelo tamanho da sala. Os lugares de cada célula vêm juntos
/// (célula × níveis em uso + nível: 1 nível numa sala sem caixa de piso, 3 com), e a célula começa em <see cref="Cell"/>
/// (0,5 m) e cresce de 0,25 m em 0,25 m só quando a sala passaria de <see cref="NodeBudget"/> lugares. Antes eram 64 × 64
/// células × 3 níveis fixos (12.288 lugares, 32 m de lado no máximo): a sala de fora de 48 m não cabia, e cada uma das 5
/// tabelas do PS1 tinha 24 KB.
/// </remarks>
public sealed class NavLevels
{
    /// <summary>O lado da célula nas salas que cabem (0,5 m), e o passo do aumento (a metade).</summary>
    public const int Cell = 512;
    public const int Levels = 3;
    /// <summary>QH2m3: os lugares da grade (as tabelas do nav.c têm este tamanho: 6.144 × 2 bytes = 12 KB cada).</summary>
    public const int NodeBudget = 6144;
    public const int Far = ushort.MaxValue;
    public const short None = 0x7FFF;
    public const int WalkMax = 96;

    private static readonly int[] Dx = [1, -1, 0, 0, 1, 1, -1, -1];
    private static readonly int[] Dz = [0, 0, 1, -1, 1, -1, 1, -1];
    private static readonly int[] Back = [1, 0, 3, 2, 7, 6, 5, 4];

    private readonly IReadOnlyList<RoomColliderExport> _walk;
    private readonly short[] _hgt;
    private readonly ushort[] _trans;
    private readonly int[] _dist;
    private int _goal = -1;

    public int X0 { get; }
    public int Z0 { get; }
    public int Width { get; }
    public int Height { get; }

    /// <summary>QH2m3: o lado da célula desta sala em unidades (<see cref="Cell"/>, ou mais na sala grande).</summary>
    public int CellSize { get; }

    /// <summary>Níveis em uso (1 numa sala sem caixa de piso).</summary>
    public int UsedLevels { get; }

    private NavLevels(int x0, int z0, int w, int h, int cell, IReadOnlyList<RoomColliderExport> walk)
    {
        X0 = x0;
        Z0 = z0;
        Width = w;
        Height = h;
        CellSize = cell;
        _walk = walk;
        UsedLevels = _walk.Count > 0 ? Levels : 1;
        _hgt = new short[w * h * UsedLevels];
        _trans = new ushort[w * h * UsedLevels];
        _dist = new int[w * h * UsedLevels];
        Array.Fill(_dist, Far);
    }

    /// <summary>QH2m3: o lado da célula e as dimensões da grade de uma sala de <paramref name="dx"/> × <paramref name="dz"/>
    /// unidades com <paramref name="levels"/> níveis (a mesma conta do Nav_EnterRoom).</summary>
    public static (int Cell, int W, int H) Layout(int dx, int dz, int levels)
    {
        int cell = Cell;
        while (true)
        {
            int w = (dx + cell - 1) / cell, h = (dz + cell - 1) / cell;
            if ((long)w * h * levels <= NodeBudget) return (cell, w, h);
            cell += Cell / 2;
        }
    }

    /// <summary>Monta a grade (a conta do Nav_EnterRoom) a partir da caixa da sala e das caixas de colisão, em unidades.</summary>
    public static NavLevels Build(int minX, int minZ, int maxX, int maxZ, IReadOnlyList<RoomColliderExport> boxes)
    {
        List<RoomColliderExport> walk = [.. boxes.Where(b => (b.Flags & RoomCollision.ColliderFloor) != 0).Take(WalkMax)];
        var (cell, w, h) = Layout(maxX - minX, maxZ - minZ, walk.Count > 0 ? Levels : 1);
        if (w < 1 || h < 1) w = h = 0;
        var g = new NavLevels(minX, minZ, w, h, cell, walk);
        g.Fill(boxes);
        return g;
    }

    private int Ground(int x, int z, int footY)
    {
        int g = 0;
        foreach (RoomColliderExport b in _walk)
        {
            if (x < b.X0 || x >= b.X1 || z < b.Z0 || z >= b.Z1) continue;
            if (b.Y0 < footY - RoomCollision.StepUpUnits) continue;
            if (b.Y0 < g) g = b.Y0;
        }
        return g;
    }

    public int CenterX(int c) => X0 + c % Width * CellSize + CellSize / 2;

    public int CenterZ(int c) => Z0 + c / Width * CellSize + CellSize / 2;

    private int LevelAt(int c, int h)
    {
        for (int l = 0; l < UsedLevels; l++)
        {
            if (_hgt[c * UsedLevels + l] == h) return l;
        }
        return -1;
    }

    private int NodeNear(int c, int y)
    {
        int best = -1, bd = int.MaxValue;
        for (int l = 0; l < UsedLevels; l++)
        {
            int h = _hgt[c * UsedLevels + l];
            if (h == None) continue;
            int d = Math.Abs(h - y);
            if (d < bd)
            {
                bd = d;
                best = c * UsedLevels + l;
            }
        }
        return best;
    }

    private int TransOf(int node, int k) => (_trans[node] >> (k * 2)) & 3;

    private void Fill(IReadOnlyList<RoomColliderExport> boxes)
    {
        for (int c = 0; c < Width * Height; c++)
        {
            int x = CenterX(c), z = CenterZ(c), n = 0;
            for (int l = 0; l < UsedLevels; l++) _hgt[c * UsedLevels + l] = None;
            for (int i = -1; i < _walk.Count && n < UsedLevels; i++)
            {
                if (i >= 0 && (x < _walk[i].X0 || x >= _walk[i].X1 || z < _walk[i].Z0 || z >= _walk[i].Z1)) continue;
                int h = Ground(x, z, i < 0 ? 0 : _walk[i].Y0);
                if (LevelAt(c, h) >= 0) continue;
                if (RoomCollision.ResolveUnits(boxes, x, z, h, RoomCollision.PlayerRadiusUnits) != (x, z)) continue;
                _hgt[c * UsedLevels + n++] = (short)h;
            }
        }
        for (int node = 0; node < Width * Height * UsedLevels; node++)
        {
            int t = 0xFFFF, h = _hgt[node], c = node / UsedLevels, cx = c % Width, cz = c / Width;
            if (h != None)
            {
                for (int k = 0; k < 8; k++)
                {
                    int nx = cx + Dx[k], nz = cz + Dz[k];
                    if (nx < 0 || nz < 0 || nx >= Width || nz >= Height) continue;
                    if (k >= 4)
                    {
                        int sideX = Dx[k] > 0 ? 0 : 1, sideZ = Dz[k] > 0 ? 2 : 3;
                        if (((t >> (sideX * 2)) & 3) == 3 || ((t >> (sideZ * 2)) & 3) == 3) continue;
                    }
                    int nc = nz * Width + nx;
                    int l = LevelAt(nc, Ground(CenterX(nc), CenterZ(nc), h));
                    if (l < 0) continue;
                    t = (t & ~(3 << (k * 2))) | (l << (k * 2));
                }
            }
            _trans[node] = (ushort)t;
        }
    }

    /// <summary>Altura dos pés no lugar (célula, nível), ou null se ele não existe ou está bloqueado.</summary>
    public int? HeightAt(int cx, int cz, int level)
    {
        if (cx < 0 || cz < 0 || cx >= Width || cz >= Height || level < 0 || level >= UsedLevels) return null;
        short h = _hgt[(cz * Width + cx) * UsedLevels + level];
        return h == None ? null : h;
    }

    /// <summary>Lugares em pé (Nav_NodeCount).</summary>
    public int NodeCount => _hgt.Count(h => h != None);

    /// <summary>Células sem nenhum lugar livre (Nav_BlockedCount).</summary>
    public int BlockedCount => Enumerable.Range(0, Width * Height).Count(c => NodeNear(c, 0) < 0);

    private int CellOf(int x, int z)
    {
        if (x < X0 || z < Z0) return -1;
        int cx = (x - X0) / CellSize, cz = (z - Z0) / CellSize;
        return cx >= Width || cz >= Height ? -1 : cz * Width + cx;
    }

    private int FreeNear(int c, int y)
    {
        if (c < 0) return -1;
        int n = NodeNear(c, y);
        if (n >= 0) return n;
        int cx = c % Width, cz = c / Width;
        for (int r = 1; r <= 3; r++)
        {
            for (int dz = -r; dz <= r; dz++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (dx > -r && dx < r && dz > -r && dz < r) continue;
                    int nx = cx + dx, nz = cz + dz;
                    if (nx < 0 || nz < 0 || nx >= Width || nz >= Height) continue;
                    n = NodeNear(nz * Width + nx, y);
                    if (n >= 0) return n;
                }
            }
        }
        return -1;
    }

    /// <summary>O alvo (o jogador, pés em y): a busca em largura de trás para a frente (Nav_SetGoal).</summary>
    public void SetGoal(int x, int y, int z)
    {
        int g = FreeNear(CellOf(x, z), y);
        if (g < 0 || g == _goal) return;
        _goal = g;
        Array.Fill(_dist, Far);
        var q = new Queue<int>();
        _dist[g] = 0;
        q.Enqueue(g);
        while (q.Count > 0)
        {
            int node = q.Dequeue(), c = node / UsedLevels, l = node % UsedLevels, cx = c % Width, cz = c / Width;
            for (int k = 0; k < 8; k++)
            {
                int nx = cx + Dx[k], nz = cz + Dz[k];
                if (nx < 0 || nz < 0 || nx >= Width || nz >= Height) continue;
                int nc = nz * Width + nx;
                for (int pl = 0; pl < UsedLevels; pl++)
                {
                    int p = nc * UsedLevels + pl;
                    if (_dist[p] != Far || _hgt[p] == None) continue;
                    if (TransOf(p, Back[k]) != l) continue;
                    _dist[p] = _dist[node] + 1;
                    q.Enqueue(p);
                }
            }
        }
    }

    /// <summary>Passos até o alvo de quem está em (x, z) com os pés em y (Nav_DistanceAt).</summary>
    public int DistanceAt(int x, int y, int z)
    {
        int c = CellOf(x, z);
        if (c < 0 || _goal < 0) return Far;
        int n = NodeNear(c, y);
        return n < 0 ? Far : _dist[n];
    }

    /// <summary>Distância até o alvo do lugar (célula, nível), ou <see cref="Far"/>.</summary>
    public int DistanceOfNode(int cx, int cz, int level) =>
        cx < 0 || cz < 0 || cx >= Width || cz >= Height || level < 0 || level >= UsedLevels ? Far : _dist[(cz * Width + cx) * UsedLevels + level];

    /// <summary>Direção (Q12) para a próxima célula do caminho (Nav_Direction); null = sem caminho ou já no alvo.</summary>
    public (int X, int Z)? Direction(int x, int y, int z)
    {
        int c = CellOf(x, z);
        if (c < 0 || _goal < 0) return null;
        int node = NodeNear(c, y);
        if (node < 0 || _dist[node] == Far || _dist[node] == 0) return null;
        int cx = c % Width, cz = c / Width, best = -1, bd = _dist[node];
        for (int k = 0; k < 8; k++)
        {
            int l = TransOf(node, k);
            if (l == 3) continue;
            int d = _dist[((cz + Dz[k]) * Width + cx + Dx[k]) * UsedLevels + l];
            if (d < bd)
            {
                bd = d;
                best = k;
            }
        }
        if (best < 0) return null;
        int tx = X0 + (cx + Dx[best]) * CellSize + CellSize / 2 - x, tz = Z0 + (cz + Dz[best]) * CellSize + CellSize / 2 - z;
        int ax = Math.Abs(tx), az = Math.Abs(tz);
        int len = ax > az ? ax + az / 2 : az + ax / 2;
        if (len <= 0) return null;
        return (tx * 4096 / len, tz * 4096 / len);
    }

    /// <summary>As células sem nenhum lugar livre, juntadas em retângulos no chão (metros), para o Viewport.</summary>
    public List<(Vector3 Min, Vector3 Max)> BlockedRects()
    {
        var cells = new HashSet<(int, int)>();
        for (int c = 0; c < Width * Height; c++)
        {
            if (NodeNear(c, 0) < 0) cells.Add((c % Width, c / Width));
        }
        return RoomCollision.Merge(cells).Select(r => (new Vector3(M(X0 + r.X0 * CellSize), -0.02f, M(Z0 + r.Z0 * CellSize)),
            new Vector3(M(X0 + r.X1 * CellSize), 0, M(Z0 + r.Z1 * CellSize)))).ToList();
    }

    /// <summary>
    /// Os lugares em pé do nível (0 = o primeiro de cada célula: o chão ou o degrau; 1 e 2 = os pisos de cima), acima do
    /// chão da sala, juntados em retângulos na altura deles (metros), para o Viewport.
    /// </summary>
    public List<(Vector3 Min, Vector3 Max)> LevelRects(int level)
    {
        var byHeight = new Dictionary<int, HashSet<(int, int)>>();
        if (level < 0 || level >= UsedLevels) return [];
        for (int c = 0; c < Width * Height; c++)
        {
            int h = _hgt[c * UsedLevels + level];
            if (h == None || h == 0) continue;
            if (!byHeight.TryGetValue(h, out var set)) byHeight[h] = set = [];
            set.Add((c % Width, c / Width));
        }
        var list = new List<(Vector3, Vector3)>();
        foreach (var (h, cells) in byHeight)
        {
            float y = M(h);
            list.AddRange(RoomCollision.Merge(cells).Select(r => (new Vector3(M(X0 + r.X0 * CellSize), y - 0.03f, M(Z0 + r.Z0 * CellSize)),
                new Vector3(M(X0 + r.X1 * CellSize), y, M(Z0 + r.Z1 * CellSize)))));
        }
        return list;
    }

    /// <summary>Lugares em pé por nível (para o painel).</summary>
    public int NodesAtLevel(int level) =>
        level < 0 || level >= UsedLevels ? 0 : Enumerable.Range(0, Width * Height).Count(c => _hgt[c * UsedLevels + level] != None);

    private static float M(int units) => units / 1024f;

    /// <summary>
    /// Anda como os inimigos andam (o percurso do NAVFLOORTEST/NAV3TEST do jogo): segue <see cref="Direction"/> em passos
    /// de <paramref name="stepDiv"/> avos da direção, com a colisão e o Collision_StepY, até chegar ou parar.
    /// </summary>
    public (int X, int Y, int Z, int Steps, bool Reached) Walk(IReadOnlyList<RoomColliderExport> boxes, int x, int y, int z, int maxSteps, int stepDiv = 32)
    {
        int fall = 0, steps = 0;
        while (DistanceAt(x, y, z) > 0 && steps < maxSteps)
        {
            if (Direction(x, y, z) is not { } d) break;
            x += d.X / stepDiv;
            z += d.Z / stepDiv;
            (x, z) = RoomCollision.ResolveUnits(boxes, x, z, y, RoomCollision.PlayerRadiusUnits);
            RoomCollision.StepUnits(boxes, x, z, ref y, ref fall);
            steps++;
        }
        return (x, y, z, steps, DistanceAt(x, y, z) == 0);
    }
}
