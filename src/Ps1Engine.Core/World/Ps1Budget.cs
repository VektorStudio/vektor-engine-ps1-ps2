using System.Globalization;
using System.Numerics;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.World;

/// <summary>Nível de uma regra de peso: cabe com folga, no limite, ou passa do que o PS1 aguenta.</summary>
public enum BudgetLevel
{
    Ok,
    Aviso,
    Excesso,
}

/// <summary>Uma regra de peso do PS1 avaliada: o que foi medido, o limite, o nível e o que fazer.</summary>
public sealed record BudgetRule(string Name, string Value, string Limit, BudgetLevel Level, string Advice);

/// <summary>O que entra na conta de uma sala.</summary>
public sealed class BudgetInput
{
    /// <summary>Triângulos do cenário e das entidades simples, já divididos como na exportação (mundo, metros).</summary>
    public List<(Vector3 A, Vector3 B, Vector3 C)> RoomTriangles { get; } = [];

    /// <summary>Para cada triângulo de <see cref="RoomTriangles"/>: tem textura (custa mais no PS1)?</summary>
    public List<bool> RoomTextured { get; } = [];

    /// <summary>Triângulos de cada personagem na sala (inimigos) e do jogador.</summary>
    public List<(string Name, int Triangles)> Characters { get; } = [];

    /// <summary>Matriz de mundo da câmera do jogo (null = vista padrão: origem olhando para +Z).</summary>
    public Matrix4x4? GameCamera { get; set; }

    /// <summary>
    /// A câmera que segue o jogador (rooms.json "cameraSeguir": distância atrás e altura, em metros), ou null para a
    /// câmera fixa. Com ela, a vista do jogo é a pior de vários lugares do jogador dentro de <see cref="WalkBounds"/>.
    /// </summary>
    public float[]? FollowCamera { get; set; }

    /// <summary>Os limites da sala (onde o jogador anda), em metros; usado com <see cref="FollowCamera"/>.</summary>
    public (Vector3 Min, Vector3 Max)? WalkBounds { get; set; }

    /// <summary>Distância de projeção da GTE (H) da atmosfera da sala.</summary>
    public int ProjectionH { get; set; } = 256;

    /// <summary>Onde a neblina fecha, em metros (0 = sem neblina): o jogo não desenha o que está inteiro além dela.</summary>
    public float FogFarMeters { get; set; }

    /// <summary>Carregamento por distância (metros; 0 = a sala inteira).</summary>
    public float LoadRadiusMeters { get; set; }

    /// <summary>Objetos do cenário (centro, raio, triângulos), para montar as células como o exportador.</summary>
    public List<(Vector3 Center, float Radius, int Triangles)> SceneryObjects { get; } = [];

    /// <summary>Modelos por categoria (jogador, inimigos, objetos do cenário, objetos soltos), para o limite de cada um.</summary>
    public List<(string Name, AssetCategory Category, int Triangles)> Models { get; } = [];

    public int Enemies { get; set; }

    /// <summary>RAM usada pelo jogo (código + dados + BSS) do último build, se houver.</summary>
    public long? RamBytes { get; set; }

    /// <summary>Pior caminho de pilha do último build (grafo de chamadas do GCC, <see cref="Build.StackCheck"/>), ou null.</summary>
    public Build.StackReport? Stack { get; set; }

    /// <summary>Bytes de textura na VRAM (imagens + paletas).</summary>
    public long VramTextureBytes { get; set; }

    /// <summary>Bytes de sons do jogo na Sound RAM.</summary>
    public long SoundBytes { get; set; }

    /// <summary>H1: a área do banco de sons neste projeto (vai até o eco maior das salas; ver GameSounds.TetoDoProjeto).</summary>
    public long SoundAreaBytes { get; set; } = Ps1Budget.SoundAreaBytes;

    /// <summary>Resolução da tela do jogo (game_flow.json): o GPU pinta mais pixels numa tela maior.</summary>
    public int ScreenWidth { get; set; } = 320;

    /// <summary>A sala tem neblina em imagem: o GPU pinta a tela inteira mais uma vez, com textura.</summary>
    public bool FogImage { get; set; }

    /// <summary>
    /// Quantas camadas a neblina em imagem tem (item 61d: 1 a 3); cada uma pinta a tela inteira de novo (medido no
    /// FOGLAYERSTEST: ~54 linhas de GPU por camada na tela de 320x240).
    /// </summary>
    public int FogLayers { get; set; } = 1;

    /// <summary>O roteiro tem lanterna (game_flow.json): a luz dela custa CPU em cada triângulo na tela.</summary>
    public bool Flashlight { get; set; }

    /// <summary>Textura perto da câmera (roteiro): 0 desligada, 1 normal, 2 alta.</summary>
    public int TextureCorrection { get; set; }

    /// <summary>O brilho pode ficar diferente de 0 (item da tela de Opções ou valor inicial): um retângulo da tela inteira.</summary>
    public bool Brightness { get; set; }

    public int ScreenHeight { get; set; } = 240;

    /// <summary>QH5 (12/11/2026): os quadros por segundo do jogo (o <c>framesPerSecond</c> do game_flow.json, 60 ou 30): a
    /// 30 o quadro tem 2 vblanks (526 linhas, a regra 16) e o aviso vai até a queda permitida de 26 por segundo.</summary>
    public int FramesPerSecond { get; set; } = 60;
}

/// <summary>
/// Regra padrão de peso do PS1: estima se a sala, os personagens, as texturas e os sons cabem no console. O tempo de
/// CPU usa o custo <b>medido no jogo</b> (marcador <c>PERFPARTS</c> do emulador, quadro 240 da sala 1: sala 114 linhas
/// para 167 triângulos na tela; jogador (204 triângulos no modelo) 50 linhas; cão + corvo (252 + 132) 103 linhas; barra
/// de vida 5) — um quadro do PS1
/// tem 263 linhas a 60 Hz. É uma estimativa (o DuckStation não reproduz cada ciclo do console); a medida de verdade é o
/// <c>PERF</c> do emulador.
/// </summary>
public static class Ps1Budget
{
    public const int LinesPerFrame = 263;
    /// <summary>
    /// Triângulo da sala na tela (laço rápido do room_render.c, luz pronta): medido no emulador na sala 1, 102 linhas
    /// para 183 triângulos desenhados (177 com textura, 6 lisos; inclui os de costas descartados). Liso e com textura
    /// passam pelo mesmo laço e custam o mesmo.
    /// </summary>
    public const double RoomLinesPerTriangle = 102.0 / 183.0;

    /// <summary>Triângulo com textura (POLY_FT3): o mesmo laço rápido do liso (ver <see cref="RoomLinesPerTriangle"/>).</summary>
    public const double TexturedLinesPerTriangle = RoomLinesPerTriangle;

    /// <summary>
    /// Por triângulo do modelo inteiro (jogador 204, cão 252, corvo 132; parte fica de costas e nem é desenhada), no
    /// laço rápido dos personagens: jogador 39 linhas, inimigos 79, no mesmo quadro do emulador (PERFPARTS).
    /// </summary>
    public const double CharacterLinesPerTriangle = (39.0 + 79.0) / (204.0 + 252.0 + 132.0);
    public const int HudLines = 5;

    /// <summary>
    /// Lanterna ligada: medido no emulador (FLASHTEST, sala 1 do MeuJogoPS1, alcance 8 m, cone de 40°): o desenho da sala
    /// foi de 125 para 174 linhas com 189 triângulos na tela — cada vértice dos triângulos desenhados passa pela conta do
    /// cone. ~0,26 linha por triângulo na tela.
    /// </summary>
    public const double FlashLinesPerTriangle = 49.0 / 189.0;

    /// <summary>Resto do laço (controle, combate, som, troca de buffers) medido no mesmo quadro: 277 − 272.</summary>
    public const int BaseLines = 5;

    public const long RamBytesTotal = 2 * 1024 * 1024;

    /// <summary>Área de texturas da VRAM: à direita das duas telas 320×240 (704 × 480 unidades de 16 bits) e as linhas das paletas.</summary>
    public const long VramTextureAreaBytes = (1024L - 320) * 480 * 2 + 1024L * 32 * 2;

    public const long SoundAreaBytes = Audio.GameSounds.SpuEnd - Audio.GameSounds.SpuStart;

    /// <summary>Tela do jogo (SetGeomOffset 160,120).</summary>
    private const float ScreenW = 320, ScreenH = 240;

    /*
     * GPU (DT-80): medido no DuckStation pelo GPUTEST (main.c) na CasaFechada, em 256/320/368/512/640 x 240 e
     * 512/640 x 480. A CPU monta o quadro seguinte enquanto o GPU pinta este, então o quadro leva o maior dos dois.
     * - 4 telas lisas: 74/88/99/131/159 linhas para 0,8/1/1,15/1,6/2 telas de 320x240 → 2,31e-4 linha por pixel + ~15
     *   fixas (o DMA percorre a OT inteira e o DrawSync); com textura de 4 bits: 4,75e-4 por pixel (o dobro);
     * - a sala 1 da CasaFechada (180 tri): 56/63/68/84/99 linhas, 141 em 512x480 e 170 em 640x480 = ~28 + 35 x (pixels / 320x240):
     *   tirando as 15 fixas, ~0,07 linha por triângulo;
     * - entrelaçado: o DuckStation cobra a tela inteira (512x480 custou o dobro de 512x240), não só o campo.
     * É o tempo do emulador, não do console; a limpeza da tela e os personagens não entram (só o cenário).
     */
    public const double GpuBaseLines = 15;
    public const double GpuLinesPerTriangle = 13.0 / 180.0;

    /// <summary>Brilho (Opções) na tela de 320x240: o retângulo semitransparente da tela inteira. Medido no OPTIONSTEST.</summary>
    public const int BrightnessLines = 26;
    public const double FlatLinesPerPixel = 71.0 / 307200.0;
    public const double TexturedLinesPerPixel = 146.0 / 307200.0;

    /// <summary>
    /// Pixels que os triângulos visíveis cobrem numa tela de 320x240 (somando as sobreposições, como o GPU pinta),
    /// lisos e com textura, recortados na borda da tela. Triângulos que atravessam o plano da câmera ficam de fora.
    /// </summary>
    public static (double FlatPixels, double TexturedPixels, int Triangles) CoveredPixels(IReadOnlyList<(Vector3 A, Vector3 B, Vector3 C)> tris,
        IReadOnlyList<bool>? textured, Matrix4x4? cameraWorld, int h, float fogFar = 0)
    {
        Matrix4x4 view = cameraWorld is { } cw ? WorldBuilder.ViewFromCamera(cw) : Matrix4x4.Identity;
        double flat = 0, tex = 0;
        int n = 0;
        var poly = new List<Vector2>(8);
        var next = new List<Vector2>(8);
        for (int i = 0; i < tris.Count; i++)
        {
            var (a, b, c) = tris[i];
            Vector3 va = Vector3.Transform(a, view), vb = Vector3.Transform(b, view), vc = Vector3.Transform(c, view);
            const float near = 0.05f;
            if (va.Z < near || vb.Z < near || vc.Z < near) continue;
            if (fogFar > 0 && va.Z > fogFar && vb.Z > fogFar && vc.Z > fogFar) continue;
            Vector2 pa = P(va, h), pb = P(vb, h), pc = P(vc, h);
            float nclip = (pb.X - pa.X) * (pc.Y - pa.Y) - (pb.Y - pa.Y) * (pc.X - pa.X);
            if (nclip >= 0) continue; // de costas
            poly.Clear();
            poly.Add(pa);
            poly.Add(pb);
            poly.Add(pc);
            // recorte na tela (Sutherland–Hodgman nas 4 bordas)
            for (int edge = 0; edge < 4 && poly.Count > 0; edge++)
            {
                next.Clear();
                for (int k = 0; k < poly.Count; k++)
                {
                    Vector2 cur = poly[k], prev = poly[(k + poly.Count - 1) % poly.Count];
                    bool inCur = Inside(cur, edge), inPrev = Inside(prev, edge);
                    if (inCur != inPrev) next.Add(Cross(prev, cur, edge));
                    if (inCur) next.Add(cur);
                }
                (poly, next) = (next, poly);
            }
            if (poly.Count < 3) continue;
            double area = 0;
            for (int k = 0; k < poly.Count; k++)
            {
                Vector2 p0 = poly[k], p1 = poly[(k + 1) % poly.Count];
                area += (double)p0.X * p1.Y - (double)p1.X * p0.Y;
            }
            area = Math.Abs(area) / 2;
            n++;
            if (textured != null && i < textured.Count && textured[i]) tex += area;
            else flat += area;
        }
        return (flat, tex, n);

        static Vector2 P(Vector3 v, int h) => new(ScreenW / 2 + v.X * h / v.Z, ScreenH / 2 + v.Y * h / v.Z);
        static bool Inside(Vector2 p, int edge) => edge switch { 0 => p.X >= 0, 1 => p.X <= ScreenW, 2 => p.Y >= 0, _ => p.Y <= ScreenH };
        static Vector2 Cross(Vector2 p, Vector2 q, int edge)
        {
            float t = edge switch
            {
                0 => (0 - p.X) / (q.X - p.X),
                1 => (ScreenW - p.X) / (q.X - p.X),
                2 => (0 - p.Y) / (q.Y - p.Y),
                _ => (ScreenH - p.Y) / (q.Y - p.Y),
            };
            return p + (q - p) * t;
        }
    }

    /// <summary>Linhas do GPU para pintar o cenário (pixels cobertos na tela de 320x240, levados à tela de verdade).</summary>
    public static int EstimateGpuLines(double flatPixels, double texturedPixels, int triangles, int screenW = 320, int screenH = 240)
    {
        double scale = screenW * (double)screenH / (320.0 * 240.0);
        return (int)Math.Round(GpuBaseLines + triangles * GpuLinesPerTriangle + (flatPixels * FlatLinesPerPixel + texturedPixels * TexturedLinesPerPixel) * scale);
    }

    /// <summary>
    /// Triângulos que a câmera do jogo vê: na frente da câmera, de frente (NCLIP) e tocando a tela 320×240, com a mesma
    /// projeção da GTE (x·H/z + 160, y·H/z + 120; eixos do PS1).
    /// </summary>
    public static int VisibleFromCamera(IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> tris, Matrix4x4? cameraWorld, int h) =>
        VisibleSplit(tris.ToList(), null, cameraWorld, h).Flat;

    /// <summary>Os triângulos que a câmera do jogo vê, separados em lisos e com textura.</summary>
    public static (int Flat, int Textured) VisibleSplit(IReadOnlyList<(Vector3 A, Vector3 B, Vector3 C)> tris, IReadOnlyList<bool>? textured,
        Matrix4x4? cameraWorld, int h, float fogFar = 0)
    {
        Matrix4x4 view = cameraWorld is { } cw ? WorldBuilder.ViewFromCamera(cw) : Matrix4x4.Identity;
        int n = 0, nt = 0;
        for (int i = 0; i < tris.Count; i++)
        {
            var (a, b, c) = tris[i];
            Vector3 va = Vector3.Transform(a, view), vb = Vector3.Transform(b, view), vc = Vector3.Transform(c, view);
            const float near = 0.05f;
            if (va.Z < near && vb.Z < near && vc.Z < near) continue;
            if (fogFar > 0 && va.Z > fogFar && vb.Z > fogFar && vc.Z > fogFar) continue; // inteiro na neblina: invisível
            // perto da câmera o jogo divide e desenha os pedaços; aqui conta o triângulo se algum vértice está na frente
            Vector3 pa = Proj(va, h), pb = Proj(vb, h), pc = Proj(vc, h);
            float minX = MathF.Min(pa.X, MathF.Min(pb.X, pc.X)), maxX = MathF.Max(pa.X, MathF.Max(pb.X, pc.X));
            float minY = MathF.Min(pa.Y, MathF.Min(pb.Y, pc.Y)), maxY = MathF.Max(pa.Y, MathF.Max(pb.Y, pc.Y));
            if (maxX < 0 || minX > ScreenW || maxY < 0 || minY > ScreenH) continue;
            if (va.Z >= near && vb.Z >= near && vc.Z >= near)
            {
                float nclip = (pb.X - pa.X) * (pc.Y - pa.Y) - (pb.Y - pa.Y) * (pc.X - pa.X);
                if (nclip >= 0) continue; // de costas (no jogo, a face da frente tem NCLIP negativo)
            }
            if (textured != null && i < textured.Count && textured[i]) nt++;
            else n++;
        }
        return (n, nt);

        static Vector3 Proj(Vector3 v, int h)
        {
            float z = MathF.Max(v.Z, 0.05f);
            return new Vector3(ScreenW / 2 + v.X * h / z, ScreenH / 2 + v.Y * h / z, z);
        }
    }

    /// <summary>Arena de uma sala no jogo (SCENE_ARENA_SIZE do scene_manager.h) e o limite de vagas (ROOM_MAX_PIECES).</summary>
    public const long ArenaBytes = 256 * 1024;

    public const int MaxCellSlots = 32;

    /// <summary>As células como o exportador monta: objetos agrupados pelo centro em quadrados de <see cref="WorldRoomDef.CellMeters"/>.</summary>
    public static List<(Vector3 Center, float Radius, int Triangles)> Cells(IEnumerable<(Vector3 Center, float Radius, int Triangles)> objects, float loadRadius)
    {
        float cell = WorldRoomDef.CellMeters(loadRadius);
        var list = new List<(Vector3, float, int)>();
        foreach (var g in objects.GroupBy(o => ((int)MathF.Floor(o.Center.X / cell), (int)MathF.Floor(o.Center.Z / cell))))
        {
            Vector3 min = g.Select(o => o.Center - new Vector3(o.Radius)).Aggregate(Vector3.Min);
            Vector3 max = g.Select(o => o.Center + new Vector3(o.Radius)).Aggregate(Vector3.Max);
            Vector3 c = (min + max) / 2;
            list.Add((c, g.Max(o => Vector3.Distance(o.Center, c) + o.Radius), g.Sum(o => o.Triangles)));
        }
        return list;
    }

    /// <summary>Linhas de CPU estimadas para um quadro com estes triângulos de sala e de personagens na tela.</summary>
    public static int EstimateLines(int roomTrianglesOnScreen, int characterTriangles, int texturedOnScreen = 0) =>
        BaseLines + HudLines + (int)Math.Round(roomTrianglesOnScreen * RoomLinesPerTriangle + texturedOnScreen * TexturedLinesPerTriangle +
                                               characterTriangles * CharacterLinesPerTriangle);

    private static string Fps(int lines) => lines <= LinesPerFrame ? "60 quadros/s" : lines <= 2 * LinesPerFrame ? "30 quadros/s" : "menos de 30 quadros/s";

    /// <summary>Folga: a estimativa ficou ~4% abaixo do medido na sala 1 (o jogo ainda divide os triângulos colados na câmera).</summary>
    public const int SafeLines = LinesPerFrame * 9 / 10;

    /// <summary>QH5: as linhas de um quadro no FPS do jogo (60: 263; 30: 526, os 2 vblanks da regra 16).</summary>
    public static int FrameLines(int fps) => fps == 30 ? 2 * LinesPerFrame : LinesPerFrame;

    /// <summary>QH5: até onde o quadro pode ir com aviso: a 60, até cair para 30 (526); a 30, até a queda permitida de 26 por
    /// segundo (a regra 16: 526 × 30 / 26 = 606 linhas de média).</summary>
    public static int WarnLines(int fps) => fps == 30 ? FrameLines(30) * 30 / 26 : 2 * LinesPerFrame;

    private static BudgetLevel ByLines(int lines, int fps = 60) =>
        lines <= FrameLines(fps) * 9 / 10 ? BudgetLevel.Ok : lines <= WarnLines(fps) ? BudgetLevel.Aviso : BudgetLevel.Excesso;

    private static string CpuAdvice(int lines, string fix, int fps = 60)
    {
        if (fps == 30)
        {
            int b = FrameLines(30);
            return lines <= b * 9 / 10 ? "Cabe em 30 quadros/s com folga." :
                lines <= b ? "No limite de 30 quadros/s. " + fix :
                lines <= WarnLines(30) ? "Passa dos 30 quadros/s, dentro da queda permitida até 26 (a regra 16). " + fix :
                "Cai abaixo de 26 quadros/s (a regra 16). " + fix;
        }
        return lines <= SafeLines ? "Cabe em 60 quadros/s com folga." :
            lines <= LinesPerFrame ? "No limite de 60 quadros/s: qualquer coisa a mais faz o jogo cair para 30. " + fix :
            $"O jogo cai para {Fps(lines)}. " + fix;
    }

    /// <summary>QH5: o nível de um quadro medido (o pior ponto do gate de sala) no FPS do jogo.</summary>
    public static BudgetLevel NivelMedido(int linhas, int fps) => ByLines(linhas, fps == 30 ? 30 : 60);

    /// <summary>QH5: o conselho para um quadro medido no FPS do jogo.</summary>
    public static string ConselhoMedido(int linhas, int fps) =>
        CpuAdvice(linhas, "Veja o perfil do quadro (o ROBOCENA e o depurador) antes de tirar qualquer efeito (a regra 16).", fps == 30 ? 30 : 60);

    /// <summary>QH5: o texto do limite de linhas no FPS do jogo.</summary>
    public static string LimiteMedido(int fps) => LimiteTexto(fps == 30 ? 30 : 60);

    /// <summary>QH5: o texto do limite de linhas no FPS do jogo.</summary>
    private static string LimiteTexto(int fps) => fps == 30
        ? $"{FrameLines(30)} linhas = 30 quadros/s (folga: {FrameLines(30) * 9 / 10}; aviso até {WarnLines(30)}, a queda até 26)"
        : $"{LinesPerFrame} linhas = 60 quadros/s (folga: {SafeLines})";

    private static BudgetLevel ByShare(double used, double total, double warn = 0.8) =>
        used <= total * warn ? BudgetLevel.Ok : used <= total ? BudgetLevel.Aviso : BudgetLevel.Excesso;

    private static string Kb(long bytes) => (bytes / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB";

    /// <summary>
    /// As vistas da câmera que segue (DT-406, 22/10), como o camera_follow.c monta: o jogador em pé (pés em y = 0) numa
    /// grade de até 7 x 7 pontos dentro dos limites da sala, virado para os 4 lados; o olho a <c>dist</c> atrás e
    /// <c>altura</c> acima dos pés, olhando a cabeça (1,3 m) 0,6 m adiante. O braço encurtado pela parede não entra: a
    /// conta fica do lado de ver mais (o que está atrás da parede, de costas, já não conta).
    /// </summary>
    public static List<Matrix4x4> FollowViews(float dist, float height, Vector3 min, Vector3 max)
    {
        const float head = 1.3f, ahead = 0.6f, edge = 0.5f;
        var views = new List<Matrix4x4>();
        float x0 = MathF.Min(min.X, max.X) + edge, x1 = MathF.Max(min.X, max.X) - edge;
        float z0 = MathF.Min(min.Z, max.Z) + edge, z1 = MathF.Max(min.Z, max.Z) - edge;
        if (x1 < x0) x0 = x1 = (min.X + max.X) / 2;
        if (z1 < z0) z0 = z1 = (min.Z + max.Z) / 2;
        int nx = Math.Clamp((int)MathF.Ceiling((x1 - x0) / 1.5f) + 1, 1, 7), nz = Math.Clamp((int)MathF.Ceiling((z1 - z0) / 1.5f) + 1, 1, 7);
        Vector2[] dirs = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];
        for (int i = 0; i < nx; i++)
        {
            for (int k = 0; k < nz; k++)
            {
                float px = nx == 1 ? x0 : x0 + (x1 - x0) * i / (nx - 1), pz = nz == 1 ? z0 : z0 + (z1 - z0) * k / (nz - 1);
                foreach (Vector2 d in dirs)
                {
                    // eixos do PS1 (Y para baixo): acima = menos
                    var eye = new Vector3(px - d.X * dist, -height, pz - d.Y * dist);
                    var at = new Vector3(px + d.X * ahead, -head, pz + d.Y * ahead);
                    Vector3 f = Vector3.Normalize(at - eye);
                    Vector3 r = Vector3.Normalize(new Vector3(f.Z, 0, -f.X));
                    Vector3 down = Vector3.Cross(f, r);
                    views.Add(new Matrix4x4(r.X, r.Y, r.Z, 0, down.X, down.Y, down.Z, 0, f.X, f.Y, f.Z, 0, eye.X, eye.Y, eye.Z, 1));
                }
            }
        }
        return views;
    }

    /// <summary>A vista do jogo para a conta: a câmera fixa, ou a pior vista da câmera que segue (e quantas foram vistas).</summary>
    private static (Matrix4x4? Camera, int Views) GameView(BudgetInput input)
    {
        if (input.FollowCamera is not { Length: 2 } fc || WorldRoomDef.ValidateFollow(fc).Count > 0 || input.WalkBounds is not { } wb) return (input.GameCamera, 0);
        List<Matrix4x4> views = FollowViews(fc[0], fc[1], wb.Min, wb.Max);
        Matrix4x4? worst = null;
        double worstCost = -1;
        foreach (Matrix4x4 v in views)
        {
            var (fl, tx) = VisibleSplit(input.RoomTriangles, input.RoomTextured, v, input.ProjectionH, input.FogFarMeters);
            double cost = fl * RoomLinesPerTriangle + tx * (RoomLinesPerTriangle + TexturedLinesPerTriangle);
            if (cost <= worstCost) continue;
            worstCost = cost;
            worst = v;
        }
        return (worst, views.Count);
    }

    /// <summary>Avalia todas as regras de uma sala.</summary>
    /// <summary>
    /// O medidor de polígonos (bloco 4 das ferramentas, 23/10): a sala com os objetos e os personagens, somados como o
    /// buffer do quadro os soma. Âmbar a partir de <see cref="PoligonosAviso"/> e vermelho a partir de
    /// <see cref="PoligonosLimite"/> (os limites de produção pedidos pelo usuário; o do hardware é o buffer de primitivas).
    /// </summary>
    public const int PoligonosAviso = 2500, PoligonosLimite = 3000;

    public static int ContarPoligonos(BudgetInput input) => input.RoomTriangles.Count + input.Characters.Sum(c => c.Triangles);

    public static BudgetLevel NivelPoligonos(int poligonos) =>
        poligonos >= PoligonosLimite ? BudgetLevel.Excesso : poligonos >= PoligonosAviso ? BudgetLevel.Aviso : BudgetLevel.Ok;

    public static List<BudgetRule> Evaluate(BudgetInput input)
    {
        var rules = new List<BudgetRule>();
        int fps = input.FramesPerSecond == 30 ? 30 : 60;
        int roomTotal = input.RoomTriangles.Count;
        int chars = input.Characters.Sum(c => c.Triangles);
        var (camera, followViews) = GameView(input);
        string viewNote = followViews > 0 ? $" (câmera que segue: o pior de {followViews} lugares do jogador)" : "";
        var (flatVis, texVis) = VisibleSplit(input.RoomTriangles, input.RoomTextured, camera, input.ProjectionH, input.FogFarMeters);
        int visible = flatVis + texVis;

        int lines = EstimateLines(flatVis, chars, texVis);
        int flashLines = input.Flashlight ? (int)Math.Round(visible * FlashLinesPerTriangle) : 0;
        lines += flashLines;
        // textura perto da câmera: medido na sala 1 do exemplo (TEXSUBCURVE), +23% (normal) e +55% (alta) na conta dos
        // triângulos texturizados da sala; depende de quantas paredes ficam de lado para a câmera
        double roomLines = visible * RoomLinesPerTriangle + texVis * TexturedLinesPerTriangle;
        int texSubLines = texVis == 0 ? 0 : (int)Math.Round(roomLines * input.TextureCorrection switch { 1 => 0.23, 2 => 0.55, _ => 0 });
        lines += texSubLines;
        rules.Add(new BudgetRule("Processador (vista do jogo)",
            $"~{lines} linhas: {visible} tri da sala na tela ({texVis} com textura) + {chars} tri de personagens" + (flashLines > 0 ? $" + lanterna ~{flashLines}" : "") + (texSubLines > 0 ? $" + textura perto da câmera ~{texSubLines}" : "") + viewNote,
            LimiteTexto(fps), ByLines(lines, fps),
            CpuAdvice(lines, "Tire triângulos do que a câmera vê, use menos inimigos ao mesmo tempo ou divida a sala em duas (portal).", fps)));

        // GPU: pinta o quadro enquanto a CPU monta o seguinte; o quadro leva o maior dos dois (DT-80)
        var (fpx, tpx, gtris) = CoveredPixels(input.RoomTriangles, input.RoomTextured, camera, input.ProjectionH, input.FogFarMeters);
        if (input.FogImage) tpx += ScreenW * ScreenH * Math.Clamp(input.FogLayers, 1, 3); // cada camada cobre a tela toda, com textura (semitransparente)
        int gpu = EstimateGpuLines(fpx, tpx, gtris, input.ScreenWidth, input.ScreenHeight);
        double scaleNow = input.ScreenWidth * (double)input.ScreenHeight / (320.0 * 240.0);
        int brightLines = input.Brightness ? (int)Math.Round(BrightnessLines * scaleNow) : 0;
        gpu += brightLines;
        rules.Add(new BudgetRule("Placa de vídeo (GPU)",
            string.Create(CultureInfo.InvariantCulture,
                $"~{gpu} linhas para pintar o cenário na tela {input.ScreenWidth}x{input.ScreenHeight} (~{(fpx + tpx) * scaleNow / 1000:0}k pixels, {tpx * 100 / Math.Max(1, fpx + tpx):0}% com textura){(brightLines > 0 ? $" + brilho ~{brightLines}" : "")}"),
            $"{FrameLines(fps)} linhas (medido no DuckStation; sem os personagens)", ByLines(gpu, fps),
            CpuAdvice(gpu, "Use uma tela menor, menos textura nas superfícies grandes ou menos paredes grandes de frente para a câmera.", fps)));

        int texTotal = input.RoomTextured.Count(t => t);
        // com carregamento por raio, o pior caso é o que pode estar carregado ao mesmo tempo (as células perto do
        // jogador + as entidades, que ficam sempre), não a sala inteira
        int worstTris = roomTotal;
        string worstWhat = $"os {roomTotal} tri da sala";
        if (input.LoadRadiusMeters > 0 && input.SceneryObjects.Count > 0)
        {
            List<(Vector3 Center, float Radius, int Triangles)> wc = Cells(input.SceneryObjects, input.LoadRadiusMeters);
            int sceneryTris = input.SceneryObjects.Sum(o => o.Triangles);
            int loaded = wc.Max(f => wc.Where(c => Vector2.Distance(new(c.Center.X, c.Center.Z), new(f.Center.X, f.Center.Z)) < input.LoadRadiusMeters + c.Radius).Sum(c => c.Triangles));
            int candidate = Math.Max(0, roomTotal - sceneryTris) + loaded;
            if (candidate < roomTotal)
            {
                worstTris = candidate;
                worstWhat = string.Create(CultureInfo.InvariantCulture, $"{candidate} tri carregados juntos (de {roomTotal}; raio {input.LoadRadiusMeters:0.#} m)");
            }
        }
        int worstTex = roomTotal == 0 ? 0 : (int)Math.Round(texTotal * (double)worstTris / roomTotal);
        int worst = EstimateLines(worstTris - worstTex, chars, worstTex);
        rules.Add(new BudgetRule("Pior caso (a sala inteira na tela)",
            $"~{worst} linhas com {worstWhat}", $"{FrameLines(fps)} linhas", ByLines(worst, fps),
            CpuAdvice(worst, "Salas fechadas (casa, corredor) ligadas por portal evitam ver tudo de uma vez; em área aberta, diminua o raio de carregamento.", fps)));

        if (input.FogFarMeters > 0)
        {
            // largura vista no fim da neblina: W = 2·D·tan(FOV/2), com tan(FOV/2) = 160 / H (a tela da GTE)
            float width = 2 * input.FogFarMeters * ScreenW / 2 / input.ProjectionH;
            var (flatAll, texAll) = VisibleSplit(input.RoomTriangles, input.RoomTextured, camera, input.ProjectionH);
            int hidden = flatAll + texAll - visible;
            rules.Add(new BudgetRule("Neblina",
                string.Create(CultureInfo.InvariantCulture, $"fecha em {input.FogFarMeters:0.#} m (a câmera vê {width:0.#} m de largura lá) · {hidden} tri na tela somem nela"),
                "o que está inteiro além dela não é desenhado", BudgetLevel.Ok,
                hidden > 0 ? "Esses triângulos não custam nada no jogo." : "Nada da vista do jogo chega à neblina total."));
        }

        if (input.LoadRadiusMeters > 0 && input.SceneryObjects.Count > 0)
        {
            List<(Vector3 Center, float Radius, int Triangles)> cells = Cells(input.SceneryObjects, input.LoadRadiusMeters);
            int maxTris = cells.Max(c => c.Triangles);
            // vaga = TMD da maior célula em setores (~40 bytes por triângulo com os vértices) + luz pronta (12 por triângulo)
            int slotBytes = (maxTris * 40 + 64 + 2047) / 2048 * 2048 + maxTris * 12;
            int slots = (int)Math.Min(MaxCellSlots, ArenaBytes / Math.Max(1, slotBytes));
            int together = cells.Max(f => cells.Count(c => Vector2.Distance(new(c.Center.X, c.Center.Z), new(f.Center.X, f.Center.Z)) < input.LoadRadiusMeters + c.Radius));
            BudgetLevel level = together > slots ? BudgetLevel.Excesso : input.FogFarMeters > input.LoadRadiusMeters ? BudgetLevel.Aviso : BudgetLevel.Ok;
            string advice = together > slots ? "Não cabe: diminua o raio de carregamento ou divida os objetos grandes."
                : input.FogFarMeters > input.LoadRadiusMeters ? "O raio é menor que a neblina: coisas vão aparecer do nada. Use raio maior ou igual à neblina."
                : "Ok: só o que está perto fica na memória (geometria e texturas).";
            rules.Add(new BudgetRule("Carregamento",
                string.Create(CultureInfo.InvariantCulture, $"{cells.Count} células de {WorldRoomDef.CellMeters(input.LoadRadiusMeters):0.#} m (maior: {maxTris} tri, ~{slotBytes / 1024} KB) · até {together} na memória ao mesmo tempo"),
                string.Create(CultureInfo.InvariantCulture, $"carrega até {input.LoadRadiusMeters:0.#} m; {slots} vagas na arena"), level, advice));
        }

        int buffer = roomTotal + chars;
        rules.Add(new BudgetRule("Polígonos (sala, objetos e personagens)", $"{buffer} polígonos", $"âmbar em {PoligonosAviso}, vermelho em {PoligonosLimite}",
            NivelPoligonos(buffer), buffer >= PoligonosLimite ? "Passou do limite de produção: tire detalhe da sala ou divida-a com um portal."
                : buffer >= PoligonosAviso ? "Perto do limite de produção." : "Ok."));
        rules.Add(new BudgetRule("Buffer de primitivas", $"{buffer} tri", $"{WorldBuilder.MaxTrianglesPerFrame} tri por quadro",
            ByShare(buffer, WorldBuilder.MaxTrianglesPerFrame), buffer > WorldBuilder.MaxTrianglesPerFrame ? "O build para: o buffer do quadro não comporta." : "Ok."));

        string bigChar = string.Join(", ", input.Characters.Where(c => c.Triangles > CharacterBuilder.MaxTriangles).Select(c => c.Name));
        int maxChar = input.Characters.Count == 0 ? 0 : input.Characters.Max(c => c.Triangles);
        rules.Add(new BudgetRule("Personagens", $"{input.Characters.Count} (maior: {maxChar} tri) · {input.Enemies} inimigo(s)",
            $"{CharacterBuilder.MaxTriangles} tri cada · {WorldBuilder.MaxEnemiesPerRoom} inimigos",
            bigChar.Length > 0 || input.Enemies > WorldBuilder.MaxEnemiesPerRoom ? BudgetLevel.Excesso : input.Enemies > 4 ? BudgetLevel.Aviso : BudgetLevel.Ok,
            bigChar.Length > 0 ? $"Grandes demais: {bigChar}." : input.Enemies > 4 ? "Muitos inimigos ao mesmo tempo pesam no processador." : "Ok."));

        if (input.Models.Count > 0)
        {
            var over = input.Models.Where(m => AssetCategories.Level(m.Category, m.Triangles) != BudgetLevel.Ok)
                .OrderByDescending(m => m.Triangles - AssetCategories.Limit(m.Category)).ToList();
            BudgetLevel level = over.Count == 0 ? BudgetLevel.Ok : over.Max(m => AssetCategories.Level(m.Category, m.Triangles));
            var heaviest = input.Models.GroupBy(m => m.Category).OrderBy(g => g.Key)
                .Select(g => $"{AssetCategories.Name(g.Key)} {g.Max(m => m.Triangles)}/{AssetCategories.Limit(g.Key)}");
            rules.Add(new BudgetRule("Peso por categoria", string.Join(" · ", heaviest),
                "jogador e inimigo 300 tri · objeto do cenário 300 · objeto solto 120", level,
                over.Count == 0 ? "Ok: cada modelo dentro do limite da categoria."
                    : "Acima do limite: " + string.Join(", ", over.Take(4).Select(m => $"{m.Name} ({m.Triangles} tri, {AssetCategories.Name(m.Category)})")) +
                      (over.Count > 4 ? $" e mais {over.Count - 4}" : string.Empty) + ". Simplifique o modelo."));
        }

        if (input.RamBytes is { } ram)
        {
            rules.Add(new BudgetRule("Memória principal (RAM)", Kb(ram), "2048 KB", ByShare(ram, RamBytesTotal, 0.75),
                ram > RamBytesTotal * 0.75 ? "Pouca folga para a pilha e as salas: diminua animações, personagens ou vídeos." : "Ok."));
        }
        else
        {
            rules.Add(new BudgetRule("Memória principal (RAM)", "compile o jogo (F5) para medir", "2048 KB", BudgetLevel.Ok, "Sem build ainda."));
        }

        if (input.Stack is { } st)
        {
            BudgetLevel lv = st.Recursion.Count > 0 || st.WorstBytes + Build.StackReport.Margin > st.FreeBytes ? BudgetLevel.Excesso
                : st.WorstBytes * 4 > st.FreeBytes ? BudgetLevel.Aviso : BudgetLevel.Ok;
            rules.Add(new BudgetRule("Pilha (pior caminho)", Build.StackCheck.Describe(st), Kb(st.FreeBytes) + " livres (menos 16 KB de folga)", lv,
                st.Recursion.Count > 0 ? "Recursão sem limite declarado: " + string.Join(", ", st.Recursion) + " (escreva \"pilha: FUNCAO repete no máximo N vezes\" no código ou tire a recursão)."
                : lv == BudgetLevel.Ok ? "Ok. A medida de verdade é o STACKTEST no emulador." : "Pouca pilha: diminua vetores locais grandes ou a RAM usada pelas salas e animações."));
        }

        rules.Add(new BudgetRule("Texturas (VRAM)", Kb(input.VramTextureBytes), Kb(VramTextureAreaBytes) + " livres para texturas",
            ByShare(input.VramTextureBytes, VramTextureAreaBytes), input.VramTextureBytes > VramTextureAreaBytes ? "Não cabe: use 4 bits por pixel ou texturas menores." : "Ok."));

        rules.Add(new BudgetRule("Sons (Sound RAM)", Kb(input.SoundBytes), Kb(input.SoundAreaBytes), ByShare(input.SoundBytes, input.SoundAreaBytes, 0.9),
            input.SoundBytes > input.SoundAreaBytes ? "Não cabe: diminua a duração ou a taxa dos sons." : "Ok."));
        return rules;
    }

    /// <summary>
    /// Monta a conta de uma sala a partir da cena, como a exportação faz (WorldBuilder): cenário e entidades divididos
    /// em até 4 m, personagens (raiz com clipes) separados — os inimigos da sala e o jogador dado.
    /// </summary>
    public static BudgetInput FromScene(SceneDocument doc, int projectionH, int playerTriangles = 0, Textures.TexturePlan? plan = null)
    {
        var input = new BudgetInput { ProjectionH = projectionH };
        // a mesma geometria da exportação: divisão de 4 m nas lisas, corte por repetição nas com textura
        void Add(SceneMesh mesh, Func<Vector3, Vector3> toWorld, Func<Vector3, Vector3>? uvSpace)
        {
            if (plan == null || mesh.Texture == null)
            {
                foreach (MeshTriangle t in mesh.Triangles)
                {
                    input.RoomTriangles.Add((toWorld(mesh.Positions[t.I0]), toWorld(mesh.Positions[t.I1]), toWorld(mesh.Positions[t.I2])));
                    input.RoomTextured.Add(false);
                }
                return;
            }
            Assets.Model.MeshData md = plan.ToMeshData([mesh], uvSpace, [], new HashSet<string>());
            for (int i = 0; i < md.Triangles.Count; i++)
            {
                Assets.Model.TriangleFace f = md.Triangles[i];
                input.RoomTriangles.Add((toWorld(md.Positions[f.I0]), toWorld(md.Positions[f.I1]), toWorld(md.Positions[f.I2])));
                input.RoomTextured.Add(md.FaceTextures[i] != null);
            }
        }
        foreach (SceneMesh m in doc.BakedMeshes(kind: ObjectKind.Scenery))
        {
            int before = input.RoomTriangles.Count;
            Add(plan != null ? WorldBuilder.PrepareForExport(m, WorldBuilder.MaxEdgeMeters) : MeshSubdivision.Subdivide(m, WorldBuilder.MaxEdgeMeters), p => p, null);
            if (m.Positions.Count == 0) continue;
            Vector3 min = m.Positions.Aggregate(Vector3.Min), max = m.Positions.Aggregate(Vector3.Max), c = (min + max) / 2;
            input.SceneryObjects.Add((c, m.Positions.Max(p => Vector3.Distance(p, c)), input.RoomTriangles.Count - before));
        }
        var characterParts = new HashSet<Guid>();
        foreach (SceneObject ch in doc.Objects.Where(o => o.Clips != null))
        {
            foreach (SceneObject part in CharacterRig.Parts(doc, ch)) characterParts.Add(part.Id);
            if (ch.Profile is not { Role: CharacterRole.Inimigo } || ch.Hidden) continue;
            input.Enemies++;
            input.Characters.Add((ch.Name, CharacterRig.Parts(doc, ch).Sum(p => p.Hidden ? 0 : p.Mesh.Triangles.Count)));
        }
        foreach (SceneObject e in doc.Objects.Where(o => o.Kind == ObjectKind.Entity && !o.Hidden && !characterParts.Contains(o.Id)))
        {
            Matrix4x4 w = doc.WorldMatrix(e);
            var withTex = e.Mesh.Clone();
            withTex.Texture = e.Texture;
            SceneMesh local = plan != null ? WorldBuilder.PrepareForExport(withTex, WorldBuilder.MaxEdgeMeters / WorldBuilder.MaxScale(w))
                : MeshSubdivision.Subdivide(e.Mesh, WorldBuilder.MaxEdgeMeters / WorldBuilder.MaxScale(w));
            var scale = new Vector3(new Vector3(w.M11, w.M12, w.M13).Length(), new Vector3(w.M21, w.M22, w.M23).Length(), new Vector3(w.M31, w.M32, w.M33).Length());
            Add(local, p => Vector3.Transform(p, w), p => p * scale);
        }
        if (playerTriangles > 0) input.Characters.Add(("Jogador", playerTriangles));
        input.Models.AddRange(AssetCategories.FromScene(doc));
        if (playerTriangles > 0) input.Models.Add(("Jogador", AssetCategory.Jogador, playerTriangles));
        if (doc.Objects.FirstOrDefault(o => o.Kind == ObjectKind.Camera) is { } cam) input.GameCamera = doc.WorldMatrix(cam);
        return input;
    }

    /// <summary>Bytes das texturas do projeto na VRAM (imagem + paleta de cada TIM em assets/textures).</summary>
    public static long VramBytes(string projectDir)
    {
        string dir = Path.Combine(projectDir, "assets", "textures");
        if (!Directory.Exists(dir)) return 0;
        long total = 0;
        var paletas = new HashSet<string>(StringComparer.Ordinal); // a paleta igual (B1, a da sala) conta uma vez, como na VRAM
        foreach (string f in Directory.EnumerateFiles(dir, "*.tim"))
        {
            try
            {
                byte[] tim = File.ReadAllBytes(f);
                var (_, w, h, cw, chh) = Assets.Textures.VramAllocator.ReadTimGeometry(tim);
                total += (long)w * h * 2;
                if (cw > 0 && paletas.Add(Convert.ToHexString(tim.AsSpan(16, cw * chh * 2 + 4)))) total += (long)cw * chh * 2;
            }
            catch (InvalidDataException)
            {
                // TIM inválida: o build já acusa
            }
        }
        return total;
    }

    /// <summary>
    /// Bytes dos sons do jogo que vão para a Sound RAM: os efeitos (assets/audio/m_*.vag), os sustos (s_*.vag) e as falas (f_*.vag, item 52b), sem o
    /// cabeçalho de 48 bytes, arredondados aos blocos de 64 bytes do DMA (a mesma conta do banco de sons).
    /// </summary>
    public static long SoundBytes(string projectDir)
    {
        // QH5 (12/11/2026): o banco de verdade (o src/sound_bank_data.c que o GameSounds.Build grava: só os sons em uso, sem os
        // opcionais que não couberam). A soma da pasta contava os VAG que ficaram de fora (o Hollow: 537 KB da pasta contra o
        // banco dentro dos 494 KB) e acusava estouro que o jogo não tem.
        if (BancoDeSons(projectDir) is { } banco) return banco;
        string dir = Path.Combine(projectDir, "assets", "audio");
        if (!Directory.Exists(dir)) return 0;
        return Directory.EnumerateFiles(dir, "m_*.vag").Concat(Directory.EnumerateFiles(dir, "s_*.vag")).Concat(Directory.EnumerateFiles(dir, "f_*.vag"))
            .Concat(Directory.EnumerateFiles(dir, "a_*.vag")) // as cópias abafadas (DT-181)
            .Sum(f => (long)Audio.GameSounds.SpuSize((int)Math.Max(0, new FileInfo(f).Length - 48)));
    }

    /// <summary>QH5: o tamanho na Sound RAM do banco gerado (<c>src/sound_bank_data.c</c>: o 5º campo de cada entrada são os
    /// bytes ADPCM, alinhados a 64 como o jogo envia), ou null sem o arquivo.</summary>
    public static long? BancoDeSons(string projectDir)
    {
        string path = Path.Combine(projectDir, "src", "sound_bank_data.c");
        if (!File.Exists(path)) return null;
        var rx = new System.Text.RegularExpressions.Regex(@"\{\s*""[^""]*""\s*,\s*""[^""]*""\s*,\s*\d+\s*,\s*\d+\s*,\s*(\d+)\s*,");
        long total = 0;
        foreach (System.Text.RegularExpressions.Match m in rx.Matches(File.ReadAllText(path)))
            total += Audio.GameSounds.SpuSize(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
        return total;
    }

    public static BudgetLevel Worst(IEnumerable<BudgetRule> rules) => rules.Select(r => r.Level).DefaultIfEmpty(BudgetLevel.Ok).Max();

    /// <summary>
    /// RAM usada pelo último build: o endereço de <c>_bss_end</c> no <c>build/output.map</c> (código, dados e áreas fixas
    /// como as arenas das salas e o buffer de primitivas), contando os 64 KB do kernel. A pilha usa o que sobra no topo.
    /// </summary>
    public static long? RamFromMap(string projectDir)
    {
        string map = Path.Combine(projectDir, "build", "output.map");
        if (!File.Exists(map)) return null;
        foreach (string line in File.ReadLines(map))
        {
            string t = line.Trim();
            if (!t.Contains("_bss_end = .", StringComparison.Ordinal)) continue;
            string hex = t.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
            if (hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
                long.TryParse(hex[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long end))
            {
                return end & 0x1FFFFFFF;
            }
        }
        return null;
    }
}
