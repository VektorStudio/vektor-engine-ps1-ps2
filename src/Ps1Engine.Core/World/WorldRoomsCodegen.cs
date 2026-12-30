using System.Globalization;
using System.Text;

namespace Ps1Engine.Core.World;

/// <summary>Matriz pronta para a GTE: <see cref="M"/> 3x3 em Q12 (linha a linha), <see cref="T"/> em unidades do mundo.</summary>
public sealed record GteMatrix(short[] M, int[] T);

/// <summary>Entidade exportada: caminho do TMD no CD e matriz de mundo.</summary>
public sealed record RoomEntityExport(string MeshCdPath, GteMatrix World)
{
    /// <summary>Entidade que é um item: some quando o jogador pega o item com este número (0 = sempre aparece).</summary>
    public byte ItemId { get; init; }

    /// <summary>TMD dos níveis de detalhe LOD1..LOD3 (null = usa o nível anterior); vazio = sem LOD.</summary>
    public IReadOnlyList<string?> LodCdPaths { get; init; } = [];

    /// <summary>O número do nome do objeto no Viewport (<see cref="Scripting.ScriptCompiler.NomeHash"/>): o script acha a entidade por ele.</summary>
    public uint NameHash { get; init; }

    /// <summary>Item 60e: a força do reflexo de metal (0 = nenhum, 255 = cheio).</summary>
    public byte Reflexo { get; init; }
}

/// <summary>Item 60e: onde a textura de reflexo da sala está na VRAM (a página e a paleta do TMD, e o canto dela na página).</summary>
public sealed record RoomReflexoExport(ushort Tpage, ushort Clut, byte U, byte V)
{
    public static RoomReflexoExport From(Textures.PlannedTexture t)
    {
        ArgumentNullException.ThrowIfNull(t);
        return new RoomReflexoExport(t.Tsb, t.Cba, (byte)t.UOffset, (byte)t.VOffset);
    }
}

/// <summary>Interação exportada (unidades do mundo): caixa, tipo, item e as linhas (já para a fonte da BIOS).</summary>
public sealed record RoomInteractionExport(int[] Min, int[] Max, byte Kind, byte ItemId, string[] Lines)
{
    /// <summary>O estilo de texto da mensagem: 0 = o do jogo; n = o estilo n-1 do fonts.json.</summary>
    public byte Style { get; init; }

    /// <summary>A travessia: o destino (unidades), a sala de destino (0 = esta), o arco (unidades) e os quadros.</summary>
    public int[] Destino { get; init; } = [0, 0, 0];

    public uint SalaDestino { get; init; }
    public int Arco { get; init; }
    public int Quadros { get; init; }
}

/// <summary>Caixa de colisão em unidades: x0, z0, x1, z1 (chão) e y0, y1 (altura); some com o item ItemId.</summary>
/// <summary>Flags: bit 0 = caixa de chão (<see cref="RoomCollision.ColliderFloor"/>; y0 = topo, y1 = fundo).</summary>
/// <summary>Entity: a entidade da sala de onde a caixa veio, mais 1 (0 = do cenário; até 127): vai nos bits 1..7 das flags e some quando o script a esconde.</summary>
public sealed record RoomColliderExport(int X0, int Z0, int X1, int Z1, int Y0, int Y1, byte ItemId, byte Flags = 0, byte Entity = 0);

/// <summary>Área de piso com terreno (unidades) e o tipo (SurfaceKind).</summary>
public sealed record RoomSurfaceExport(int X0, int Z0, int X1, int Z1, byte Kind);

/// <summary>Zona de perigo exportada (unidades do mundo): caixa, vida por segundo e tipo.</summary>
public sealed record RoomHazardExport(int[] Min, int[] Max, int DamagePerSecond, byte Kind);

/// <summary>
/// Inimigo exportado: nome do personagem (em characters_data.c), posição dos pés (unidades) e direção para onde olha
/// (vetor no plano XZ, Q12: 4096 = 1,0).
/// </summary>
/// <summary>Luz da sala para o C: direção Q12 (aponta para a luz), ambiente e cor por canal em Q12 (4096 = 100%).</summary>
public sealed record RoomLightExport(short[] Direction, ushort[] Ambient, ushort[] Color)
{
    public static RoomLightExport From(WorldLightDef l) => From(l, false);

    /// <summary>Igual; com <paramref name="assada"/> (a sala com a luz assada, A2), as luzes fixas saem marcadas.</summary>
    public static RoomLightExport From(WorldLightDef l, bool assada)
    {
        System.Numerics.Vector3 d = l.DirectionVector();
        static ushort Q(int pct) => (ushort)(pct * 4096 / 100);
        return new RoomLightExport([(short)MathF.Round(d.X * 4096), (short)MathF.Round(d.Y * 4096), (short)MathF.Round(d.Z * 4096)],
            [Q(l.Ambient[0]), Q(l.Ambient[1]), Q(l.Ambient[2])], [Q(l.Color[0]), Q(l.Color[1]), Q(l.Color[2])])
        {
            Points = (l.Points ?? []).Take(WorldLightDef.MaxPoints).Select(p => PointLightExport.From(p, assada && !p.Ligavel)).ToList(),
        };
    }

    /// <summary>Luzes pontuais (postes, lâmpadas), no máximo <see cref="WorldLightDef.MaxPoints"/>.</summary>
    public IReadOnlyList<PointLightExport> Points { get; init; } = [];
}

/// <summary>
/// Pedaço do cenário da sala (um objeto da cena): onde começam as primitivas dele no TMD (bytes a partir da primeira
/// primitiva), quantas são e a esfera que o envolve (centro e raio em unidades do mundo). O jogo pula o pedaço inteiro
/// quando a esfera está fora do campo de visão da câmera.
/// </summary>
public sealed record RoomChunkExport(uint PrimOffset, ushort PrimCount, short[] Center, int Radius);

/// <summary>
/// Célula do carregamento por distância: TMD próprio no CD, esfera (unidades), os pedaços dela na tabela de pedaços da
/// sala (prim_offset relativo ao TMD da célula), as texturas da sala que ela usa (bits) e o tamanho, para o jogo
/// reservar as vagas da arena.
/// </summary>
/// <summary>Uma faixa da paleta que gira (item 58, 1c): a paleta na VRAM, o índice da textura na sala, a 1ª cor, quantas e os quadros por passo.</summary>
/// <summary>A cor média de uma textura da sala pela paleta dela (item 58, 1a): o jogo desenha o triângulo longe liso nesta cor.</summary>
public sealed record RoomTexMeanExport(ushort Clut, byte R, byte G, byte B);

public sealed record RoomPalCycleExport(ushort ClutX, ushort ClutY, byte Tex, byte First, byte Count, byte Frames);

public sealed record RoomCellExport(string TmdCdPath, short[] Center, int Radius, ushort ChunkFirst, ushort ChunkCount, uint TextureMask,
    uint TmdBytes, uint PrimCount);

/// <summary>Tentáculo procedural exportado para o runtime PS1 (<c>tentaculo.c</c>): posição base/alvo em unidades do mundo.</summary>
public sealed record RoomTentacleExport(
    short BaseX, short BaseY, short BaseZ,
    short TargetX, short TargetY, short TargetZ,
    short Length, short Amplitude, short RadiusBase, short RadiusTip, short CurlRadius,
    ushort BlendQ12, byte Nodes, byte Mode, byte SemiTrans, byte FreqQ4,
    byte RBase, byte GBase, byte BBase, byte RTip, byte GTip, byte BTip);

/// <summary>
/// Um inimigo da sala e as regras de spawn dele (item 48d): quantos ao mesmo tempo, no total (0 = sem fim), ao entrar ou
/// pela proximidade (em decímetros), a espera entre um e o próximo, o bit do "uma vez só" (0xFF = volta sempre) e a
/// variação de cor (DT-232: 0 = em roda, 1 = a base, k + 1 = a variação k do editor de personagem).
/// </summary>
public sealed record RoomEnemyExport(string Character, int[] Position, short FacingX, short FacingZ, byte MaxAlive = 1, byte Total = 1,
                                     bool Near = false, ushort NearDm = 50, ushort CooldownMs = 2000, byte OnceBit = 0xFF, byte Palette = 0,
                                     byte Flag = 0);

/// <summary>
/// Bloco 3 (29/10): um NPC da sala (o personagem Neutro marcado como NPC): onde está, para onde olha, a caixa onde anda
/// (meias medidas em unidades; 0 = parado), o timbre da voz e as linhas da fala.
/// </summary>
/// 02/11: a flag que mostra e a que tira o NPC (0 = nenhuma) vão no pad[2] da struct, e o seguir no bit 7 do timbre.
public sealed record RoomNpcExport(string Character, int[] Position, short FacingX, short FacingZ, ushort HalfW, ushort HalfD, byte Timbre,
                                   IReadOnlyList<string> Lines, byte FlagOn = 0, byte FlagOff = 0, bool Seguir = false);

/// <summary>Sala do grafo de salas (limites em unidades do mundo: 1 m = 1024).</summary>
public sealed record RoomGraphRoom(
    uint Id,
    string Name,
    string TmdAsset,
    string TimAsset,
    int MinX, int MinY, int MinZ,
    int MaxX, int MaxY, int MaxZ,
    uint EstimatedRamBytes,
    uint AmbientSfxId,
    byte CddaTrack,
    byte ReverbMode,
    byte Atmosphere = 0)
{
    /// <summary>Caminho do TMD da sala no CD (ex.: <c>\ASSETS\MODELS\SALA001.TMD;1</c>) ou null (sala sem geometria).</summary>
    public string? TmdCdPath { get; init; }

    /// <summary>Vista da câmera da sala (mundo → câmera) ou null.</summary>
    public GteMatrix? Camera { get; init; }

    /// <summary>As câmeras com gatilho (item 6): a área no chão em unidades e a vista de cada uma.</summary>
    public IReadOnlyList<RoomCameraZoneExport> CameraZones { get; init; } = [];

    public IReadOnlyList<RoomEntityExport> Entities { get; init; } = [];

    public IReadOnlyList<RoomHazardExport> Hazards { get; init; } = [];

    public IReadOnlyList<RoomEnemyExport> Enemies { get; init; } = [];

    public IReadOnlyList<RoomNpcExport> Npcs { get; init; } = [];

    /// <summary>Texturas que a sala usa (caminhos das TIM no CD): o jogo carrega só estas ao entrar na sala.</summary>
    public IReadOnlyList<string> Textures { get; init; } = [];

    public RoomLightExport Light { get; init; } = RoomLightExport.From(new WorldLightDef());

    /// <summary>Pedaços do cenário (um por objeto), para o jogo não desenhar o que está fora da câmera.</summary>
    public IReadOnlyList<RoomChunkExport> Chunks { get; init; } = [];

    /// <summary>Neblina da sala em unidades (início e fim); 0 e 0 = a da atmosfera.</summary>
    public int FogNear { get; init; }

    public int FogFar { get; init; }

    /// <summary>A cor livre da neblina (0 = a da atmosfera; 0x01RRGGBB = a cor), ver <see cref="WorldRoomDef.FogColorCode"/>.</summary>
    public uint FogColor { get; init; }

    /// <summary>As faixas da paleta que giram (item 58, 1c).</summary>
    public IReadOnlyList<RoomPalCycleExport> PalCycles { get; init; } = [];

    /// <summary>Textura até (item 58, 1a), em unidades; 0 = sempre com textura.</summary>
    public int TexFar { get; init; }

    /// <summary>O céu (N1, 11/11/2026): as cores do alto e do meio (0x01RRGGBB; o alto 0 = sem céu), as estrelas, o brilho e a semente.</summary>
    public uint SkyTop { get; init; }

    public uint SkyMid { get; init; }

    public int SkyStars { get; init; }

    public int SkyBright { get; init; }

    public int SkySeed { get; init; }

    /// <summary>Bloco AQ: o mar da sala (<see cref="WorldSeaDef.Codigo"/>: 8 números; tudo zero = sem mar).</summary>
    public short[] Mar { get; init; } = new short[8];

    /// <summary>Fundo pré-renderizado 320×240 da câmera padrão da sala (null = sala 3D tradicional).</summary>
    public RoomPreBgExport? DefaultPreBg { get; init; }

    /// <summary>Céu estilo Ocarina of Time e ciclo dia/noite (sky_oot.h).</summary>
    public byte SkyOotFlags { get; init; }
    public byte SkyOotCloudSpeed { get; init; } = 16;
    public ushort SkyOotStartTime { get; init; }
    public ushort SkyOotDaySecs { get; init; }

    /// <summary>Tentáculos procedurais vivos desta sala (Morpha / monstros / cipós, <c>tentaculo.c</c>).</summary>
    public IReadOnlyList<RoomTentacleExport> Tentacles { get; init; } = [];

    /// <summary>Itens 12-15/15: preset visual (0..4), dither desligado (0/1), transicao (0..4), VFX cap (0..128), camera livre (0/1).</summary>
    public byte VisualPreset { get; init; }
    public byte DitheringOff { get; init; }
    public byte TransicaoEntrada { get; init; }
    public byte OrcamentoVfx { get; init; }
    public byte CameraLivre { get; init; }

    /// <summary>A cor média de cada textura da sala, pela paleta (item 58, 1a).</summary>
    public IReadOnlyList<RoomTexMeanExport> TexMeans { get; init; } = [];

    /// <summary>Células do carregamento por distância (vazio = a sala inteira num TMD só).</summary>
    public IReadOnlyList<RoomCellExport> Cells { get; init; } = [];

    /// <summary>Raio de carregamento em unidades (0 = a sala inteira).</summary>
    public int LoadRadius { get; init; }

    /// <summary>Texturas que ficam sempre carregadas (as das entidades), em bits da lista da sala.</summary>
    public uint AlwaysTextureMask { get; init; }

    /// <summary>Interações (mensagens e itens).</summary>
    public IReadOnlyList<RoomInteractionExport> Interactions { get; init; } = [];

    /// <summary>Caixas de colisão (RoomCollision).</summary>
    public IReadOnlyList<RoomColliderExport> Colliders { get; init; } = [];

    /// <summary>Áreas de piso com terreno e o terreno padrão da sala.</summary>
    public IReadOnlyList<RoomSurfaceExport> Surfaces { get; init; } = [];

    public byte Surface { get; init; }

    /// <summary>Neblina em imagem da sala (null = sem).</summary>
    public RoomFogImageExport? FogImage { get; init; }

    /// <summary>Item 60e: a textura de reflexo da sala (null = nenhuma entidade com reflexo).</summary>
    public RoomReflexoExport? Reflexo { get; init; }

    /// <summary>Item 61a: o clima da sala (o tipo, as partículas e o vento em unidades por quadro Q4); tipo 0 = nenhum.</summary>
    public byte WeatherKind { get; init; }

    public byte WeatherCount { get; init; }

    /// <summary>Item 61e: as poças em unidades [x0, z0, x1, z1] (x0 &lt; x1, z0 &lt; z1).</summary>
    public IReadOnlyList<short[]> Pocas { get; init; } = [];

    /// <summary>10/11/2026: o terreno em unidades (x, z e as alturas) e as diagonais; vazio = a sala sem terreno.</summary>
    public short[] TerrenoX { get; init; } = [];

    public short[] TerrenoZ { get; init; } = [];

    public short[] TerrenoY { get; init; } = [];

    public byte[] TerrenoDiagonal { get; init; } = [];

    /// <summary>
    /// A4: a grade da luz dos personagens (as sondas da luz assada): 4 bytes por ponto (R, G, B: 128 = 1,0; o sol 0..128),
    /// do canto (X0, Z0, unidades) a cada Passo unidades, Nx por Nz pontos. null = a sala sem luz assada.
    /// </summary>
    public byte[]? Sondas { get; init; }
    public short SondaX0 { get; init; }
    public short SondaZ0 { get; init; }
    public ushort SondaPasso { get; init; }
    public byte SondaNx { get; init; }
    public byte SondaNz { get; init; }
    public short WindX { get; init; }
    public short WindZ { get; init; }

    /// <summary>Multi-CD: o disco onde a sala fica (1 a 4).</summary>
    public int Disc { get; init; } = 1;

    /// <summary>A câmera de seguir (DT-191) em unidades: a distância atrás e a altura (0 e 0 = a câmera fixa da sala).</summary>
    public int FollowDist { get; init; }

    public int FollowHeight { get; init; }
}

/// <summary>
/// Neblina em imagem pronta para o fog_layer.c: onde a textura está na VRAM (x em unidades de 16 bits, y), a paleta
/// (CBA), a mistura (ABR), a cor e o vento por quadro em texels Q12.
/// </summary>
public sealed record RoomFogImageExport(int TexX, int TexY, int Clut, int Blend, int R, int G, int B, int SpeedU, int SpeedV)
{
    /// <summary>Item 61d: as camadas a mais (mistura, cor e vento por quadro em Q12), até 2.</summary>
    public IReadOnlyList<(int Blend, int R, int G, int B, int SpeedU, int SpeedV)> Extras { get; init; } = [];

    public static RoomFogImageExport From(WorldFogImageDef f, Textures.PlannedTexture t)
    {
        ArgumentNullException.ThrowIfNull(f);
        ArgumentNullException.ThrowIfNull(t);
        int pageX = (t.Tsb & 0xF) * 64, pageY = ((t.Tsb >> 4) & 1) * 256;
        int[] c = f.Color is { Length: 3 } cc ? cc : [128, 128, 128];
        return new RoomFogImageExport(pageX + t.UOffset / 4, pageY + t.VOffset, t.Cba, (int)f.Blend, c[0], c[1], c[2],
            WorldFogImageDef.PerFrameQ12(f.SpeedU), WorldFogImageDef.PerFrameQ12(f.SpeedV))
        {
            Extras = [.. (f.Camadas ?? []).Take(WorldFogImageDef.MaxExtras).Select(x => ((int)x.Blend, x.Color[0], x.Color[1], x.Color[2],
                (int)WorldFogImageDef.PerFrameQ12(x.SpeedU), (int)WorldFogImageDef.PerFrameQ12(x.SpeedV)))],
        };
    }
}

/// <summary>
/// Conexão (portal) entre duas salas. TransitionType: 0=Instant, 1=DoorAnim, 2=Streaming. Caixa de disparo
/// (na sala de origem) e ponto de chegada (na sala de destino) em unidades do mundo (1 m = 1024).
/// </summary>
public sealed record RoomGraphLink(uint FromRoomId, uint ToRoomId, uint TransitionType)
{
    public int[] TriggerMin { get; init; } = [-512, -512, -512];
    public int[] TriggerMax { get; init; } = [512, 512, 512];
    public int[] Spawn { get; init; } = [0, 0, 0];

    /// <summary>Porta trancada: precisa deste item (0 = aberta) e a mensagem sem ele.</summary>
    public byte RequiresItem { get; init; }

    public string LockedText { get; init; } = string.Empty;

    /// <summary>O número do nome da entidade que gira quando a porta abre (0 = sem modelo) e os graus.</summary>
    public uint DoorHash { get; init; }

    public int DoorDegrees { get; init; }

    /// <summary>Sem tela de carregamento (item 59): onde fica a origem da sala de destino nas coordenadas desta sala.</summary>
    public int[] LinkOffset { get; init; } = [0, 0, 0];

    /// <summary>Sem tela de carregamento: os 4 cantos da abertura (x, y, z de cada um), nas coordenadas desta sala.</summary>
    public int[] Opening { get; init; } = new int[12];

    /// <summary>Direção de chegada em unidades angulares PS1 (0..4095) ou -1 para manter a atual.</summary>
    public int SpawnYaw { get; init; } = -1;

    /// <summary>Índice da câmera fixa ao chegar (-1 = automático pela zona).</summary>
    public int TargetCameraZone { get; init; } = -1;
}

/// <summary>Resultado da escrita dos arquivos do grafo de salas no projeto.</summary>
public sealed record WorldRoomsWriteResult(bool HeaderWritten, bool DataWritten, string Message);

/// <summary>Uma câmera com gatilho (item 6, 23/10): com o jogador no retângulo (unidades, no chão), a sala usa a vista dela.</summary>
public sealed record RoomCameraZoneExport(int X0, int Z0, int X1, int Z1, GteMatrix View)
{
    public RoomPreBgExport? PreBg { get; init; }
}

/// <summary>
/// Gera o código C do grafo de salas consumido pelo runtime do jogo.
/// <para>
/// Divisão de responsabilidades (bug R-24/R-34):
/// <list type="bullet">
/// <item><c>include/world_rooms.h</c>: API canônica (tipos e funções), sempre igual a <see cref="CanonicalHeader"/>.</item>
/// <item><c>src/world_rooms.c</c>: implementação do runtime, escrita à mão. NUNCA é gerado.</item>
/// <item><c>src/world_rooms_data.c</c>: tabela de dados gerada por este compilador.</item>
/// </list>
/// Um <c>world_rooms_data.c</c> que não tenha o marcador <see cref="GeneratorMarker"/> foi produzido por outra
/// ferramenta ou editado à mão, e não é sobrescrito.
/// </para>
/// </summary>
public static class WorldRoomsCodegen
{
    private static string FogImageC(RoomFogImageExport? f) => f == null
        ? "0, 0, 0, 0, 0, {0, 0, 0}, 0, 0, 0, 0, 0"
        : string.Create(CultureInfo.InvariantCulture,
            $"1, {f.Blend}, {f.R}, {f.G}, {f.B}, {{0, 0, 0}}, {f.TexX}, {f.TexY}, {f.Clut}, {f.SpeedU}, {f.SpeedV}");

    private static string FogExtrasC(RoomFogImageExport? f)
    {
        var e = f?.Extras ?? [];
        (int Blend, int R, int G, int B, int SpeedU, int SpeedV) X(int k) => k < e.Count ? e[k] : (0, 0, 0, 0, 0, 0);
        return string.Create(CultureInfo.InvariantCulture,
            $"{e.Count}, {{{X(0).Blend}, {X(1).Blend}}}, 0, {{{{{X(0).R}, {X(0).G}, {X(0).B}}}, {{{X(1).R}, {X(1).G}, {X(1).B}}}}}, {{{X(0).SpeedU}, {X(1).SpeedU}}}, {{{X(0).SpeedV}, {X(1).SpeedV}}}");
    }

    private static string MarC(short[] m) => "{" + string.Join(", ", m.Select(v => v.ToString(CultureInfo.InvariantCulture))) + "}";

    private static string PocasC(IReadOnlyList<short[]> p)
    {
        string Q(int k) => k < p.Count ? $"{{{p[k][0]}, {p[k][1]}, {p[k][2]}, {p[k][3]}}}" : "{0, 0, 0, 0}";
        return string.Create(CultureInfo.InvariantCulture, $"{p.Count}, {{0, 0, 0}}, {{{Q(0)}, {Q(1)}, {Q(2)}, {Q(3)}}}");
    }

    private static string TerrenoC(RoomGraphRoom r, int i) => r.TerrenoX.Length > 1
        ? string.Create(CultureInfo.InvariantCulture, $"s_Room{i}_TerrX, s_Room{i}_TerrZ, s_Room{i}_TerrY, s_Room{i}_TerrDiag, {r.TerrenoX.Length - 1}, {r.TerrenoZ.Length - 1}, {{0, 0}}")
        : "NULL, NULL, NULL, NULL, 0, 0, {0, 0}";

    private static void EmitPreBg(StringBuilder sb, CultureInfo ci, string varName, RoomPreBgExport bg)
    {
        string masksRef = "NULL";
        if (bg.Masks.Count > 0)
        {
            masksRef = varName + "_Masks";
            sb.Append(ci, $"static const RoomBgMask {masksRef}[{bg.Masks.Count}] __attribute__((aligned(4))) = {{\n");
            foreach (RoomBgMaskExport m in bg.Masks)
            {
                bool hasPoly = m.RecortePoligono && m.PolyX is { Length: 4 } && m.PolyY is { Length: 4 } && m.PolyU is { Length: 4 } && m.PolyV is { Length: 4 };
                uint flags = (m.SemiTransparente != 0 ? 1u : 0u) | (hasPoly ? 2u : 0u);
                string px = hasPoly ? $"{{ {m.PolyX![0]}, {m.PolyX[1]}, {m.PolyX[2]}, {m.PolyX[3]} }}" : "{ 0, 0, 0, 0 }";
                string py = hasPoly ? $"{{ {m.PolyY![0]}, {m.PolyY[1]}, {m.PolyY[2]}, {m.PolyY[3]} }}" : "{ 0, 0, 0, 0 }";
                string pu = hasPoly ? $"{{ {m.PolyU![0]}, {m.PolyU[1]}, {m.PolyU[2]}, {m.PolyU[3]} }}" : "{ 0, 0, 0, 0 }";
                string pv = hasPoly ? $"{{ {m.PolyV![0]}, {m.PolyV[1]}, {m.PolyV[2]}, {m.PolyV[3]} }}" : "{ 0, 0, 0, 0 }";
                sb.Append(ci, $"    {{ {m.X}, {m.Y}, {m.W}, {m.H}, {m.Otz}, {m.U}, {m.V}, 0x{m.Tpage:X4}u, 0x{m.Clut:X4}u, {flags}u, 0u, {px}, {py}, {pu}, {pv}, 0u }},\n");
            }
            sb.Append("};\n");
        }
        string right = string.IsNullOrWhiteSpace(bg.TimRightCdPath) ? "NULL" : $"\"{CString(bg.TimRightCdPath)}\"";
        sb.Append(ci, $"static const RoomPreBg {varName} __attribute__((aligned(4))) = {{ \"{CString(bg.TimLeftCdPath)}\", {right}, 0x{bg.TpageLeft:X4}u, 0x{bg.TpageRight:X4}u, 0x{bg.Clut:X4}u, {bg.Is15Bit}, {bg.Masks.Count}, {masksRef} }};\n\n");
    }

    private static string ReflexoC(RoomReflexoExport? x) => x == null
        ? "0, 0, 0, 0, 0, 0"
        : string.Create(CultureInfo.InvariantCulture, $"{x.Tpage}, {x.Clut}, {x.U}, {x.V}, 1, 0");

    public const string GeneratorMarker = "AUTO-GERADO PELO PS1 ROOM GRAPH COMPILER";

    public const string CanonicalHeader =
"""
/**
 * AUTO-GERADO PELO PS1 ROOM GRAPH COMPILER
 * Hardware Target: Sony PlayStation 1 (MIPS R3000A / PSn00bSDK)
 * Restricoes: Zero Float, Zero Malloc.
 * Unidade do mundo: a da GTE, 1 metro = 1024 (a mesma dos vértices do TMD). Eixos do PS1: Y para baixo.
 */

#ifndef WORLD_ROOMS_H
#define WORLD_ROOMS_H

#include <stdint.h>
#include <stddef.h>
#include <stdbool.h>
#include "ps1_opt.h"
#include "ps1_libgte.h"

/* Unidades por metro (posições, limites e portais das salas, vértices do TMD) */
#define WORLD_UNITS_PER_METER      1024

/* SVECTOR canônico (struct _SVECTOR) vem do psxgte.h: não redefinir aqui. */
#include "psxgte.h"

#define ROOM_TRANSITION_INSTANT          0
#define ROOM_TRANSITION_DOOR_ANIM        1
#define ROOM_TRANSITION_STREAMING        2
#define ROOM_TRANSITION_SEAMLESS         3 /* item 59: sem tela de carregamento (a sala do outro lado pela abertura) */
#define ROOM_TRANSITION_PASSAGEM         4 /* estrada / caminho / passagem automática (fade suave, sem botão) */
#define ROOM_TRANSITION_CORTE_PRERENDER  5 /* troca rápida entre telas pré-renderizadas (fade ágil, sem botão) */

typedef struct RoomAABB {
    SVECTOR min;
    SVECTOR max;
} RoomAABB;

typedef struct PortalDefinition {
    uint32_t target_room_id;
    uint32_t transition_type;
    RoomAABB trigger_box;
    SVECTOR spawn_point;
    uint32_t requires_item;        /* porta trancada: precisa deste item (0 = aberta) */
    const char *locked_text;       /* mensagem quando o jogador chega sem o item */
    /* sem tela de carregamento (item 59): a origem da sala de destino nas coordenadas desta e a abertura (4 cantos) */
    SVECTOR link_offset;
    SVECTOR opening[4];
    uint32_t door_hash;            /* a entidade que gira quando a porta abre (o número do nome; 0 = sem modelo) */
    int32_t door_degrees;          /* quantos graus ela gira */
    int16_t spawn_yaw;             /* direção de chegada em 0..4095 (-1 = mantém a direção atual) */
    int16_t target_cam_zone;       /* zona de câmera fixa ao chegar (-1 = automática pela posição) */
} PortalDefinition;

/* Luz pontual (poste, lâmpada, tocha): posição e alcance em unidades do mundo (1 m = 1024), cor por canal em Q12. */
typedef struct RoomPointLight {
    int16_t  pos[3];
    uint16_t radius;
    uint16_t color[3];
    uint16_t flags;   /* 1 = já está na luz assada da sala (A2): o cenário não soma de novo; os modelos somam */
} RoomPointLight;

#define ROOM_MAX_POINT_LIGHTS 4

/* Luz da sala (Q12): cor = base x (ambiente + cor x cos(normal, dir) + luzes pontuais), por canal; dir aponta PARA a
 * luz. As luzes pontuais só valem para as faces viradas para elas e dentro do alcance (room_render.c). */
typedef struct RoomLight {
    int16_t  dir[3];
    uint16_t ambient[3];
    uint16_t color[3];
    uint16_t point_count;
    RoomPointLight points[ROOM_MAX_POINT_LIGHTS];
} RoomLight;

/* Célula do carregamento por distância: TMD próprio, esfera (mundo), pedaços [chunk_first, +chunk_count) da tabela
 * da sala (prim_offset relativo ao TMD da célula), texturas da sala que usa (bits) e tamanhos para as vagas da arena. */
typedef struct RoomCell {
    const char *tmd_asset;
    SVECTOR  center;
    int32_t  radius;
    uint16_t chunk_first;
    uint16_t chunk_count;
    uint32_t texture_mask;
    uint32_t tmd_bytes;
    uint32_t prim_count;
} RoomCell;

/* Pedaço do cenário: primitivas [prim_offset, +prim_count) do TMD da sala e a esfera que as envolve (mundo). */
typedef struct RoomChunk {
    uint32_t prim_offset;          /* bytes a partir da primeira primitiva */
    uint16_t prim_count;
    uint16_t pad;
    SVECTOR  center;
    int32_t  radius;
} RoomChunk;

typedef struct RoomDefinition {
    uint32_t id;
    const char *name;
    const char *tmd_asset_name;
    const char *tim_asset_name;
    uint32_t aabb_count;
    const RoomAABB *aabbs;
    uint32_t portal_count;
    const PortalDefinition *portals;
    uint32_t estimated_ram_bytes;
    uint32_t ambient_sfx_id;
    uint8_t  cdda_track;
    uint8_t  reverb_mode;
    uint8_t  atmosphere;   /* AtmospherePreset (atmosphere.h): neblina/fundo/FOV da sala */
    uint8_t  pad_audio;
    const MATRIX *camera;          /* vista da câmera da sala (mundo -> câmera, pronta para a GTE) ou NULL */
    uint32_t entity_count;
    const struct RoomEntity *entities;
    uint32_t hazard_count;
    const struct RoomHazard *hazards;
    uint32_t enemy_count;
    const struct RoomEnemy *enemies;
    uint32_t texture_count;        /* texturas da sala (TIM no CD), carregadas na VRAM ao entrar */
    const char *const *textures;
    RoomLight light;               /* luz da sala (direção, ambiente, cor) */
    uint32_t chunk_count;          /* pedaços do cenário para o recorte pela câmera (0 = desenha tudo) */
    const RoomChunk *chunks;
    int32_t  fog_near;             /* neblina da sala em unidades (início e fim); 0 e 0 = a da atmosfera */
    int32_t  fog_far;
    uint32_t cell_count;           /* carregamento por distância: células do cenário (0 = a sala inteira no tmd) */
    const struct RoomCell *cells;
    int32_t  load_radius;          /* só as células a até esta distância do jogador ficam na memória (unidades) */
    uint32_t always_texture_mask;  /* com células: texturas sempre carregadas (as das entidades) */
    uint32_t interaction_count;    /* interações da sala (mensagens e itens) */
    const struct RoomInteraction *interactions;
    uint16_t collider_count;       /* caixas de colisão (collision.c): o jogador e os inimigos não atravessam */
    uint16_t surface_count;        /* áreas de piso com terreno (som dos passos) */
    const struct RoomCollider *colliders;
    const struct RoomSurface *surfaces;
    uint8_t  surface;              /* terreno do resto do piso (SURFACE_*; 0 = passo padrão) */
    uint8_t  pad_surface[3];
    /* neblina em imagem (fog_layer.c): ligada, mistura (ABR), cor; textura na VRAM (x em unidades, y) e paleta; vento por
     * quadro em texels Q12 */
    uint8_t  fogimg_on, fogimg_blend, fogimg_r, fogimg_g, fogimg_b, fogimg_pad[3];
    uint16_t fogimg_tex_x, fogimg_tex_y, fogimg_clut;
    int16_t  fogimg_su, fogimg_sv;
    /* a câmera que segue o jogador (DT-191, camera_follow.c): distância atrás e altura em unidades; 0 = a câmera fixa */
    uint16_t follow_dist, follow_height;
    /* as câmeras com gatilho (item 6, 23/10): com o jogador num retângulo, a sala é vista pela câmera dele; fora de
     * todos, fica a última (estilo Resident Evil). 0 = só a câmera da sala */
    uint16_t cam_zone_count, cam_zone_pad;
    const struct RoomCamZone *cam_zones;
    /* a cor livre da neblina da GTE e do fundo (23/10): 0 = a da atmosfera; 0x01RRGGBB = a cor */
    uint32_t fog_color;
    /* a paleta animada (item 58, 1c): faixas da paleta de texturas da sala que giram no jogo */
    uint16_t pal_cycle_count, pal_cycle_pad;
    const struct RoomPalCycle *pal_cycles;
    /* textura até (item 58, 1a): além desta profundidade (unidades), o triângulo com textura sai liso na cor média da
     * textura (tex_means, pela paleta); 0 = sempre com textura */
    int32_t tex_far;
    uint16_t tex_mean_count, tex_mean_pad;
    const struct RoomTexMean *tex_means;
    /* o reflexo de metal (item 60e): a textura de reflexo (página, paleta e o canto dela na página) para as entidades
     * com reflexo; refl_on = 0: nenhuma */
    uint16_t refl_tpage, refl_clut;
    uint8_t refl_u, refl_v, refl_on, refl_pad;
    /* o clima (item 61a): 0 nenhum, 1 chuva, 2 neve, 3 folhas; quantas partículas (até 96) e o vento em unidades por
     * quadro Q4 (16 = 1 unidade por quadro) */
    uint8_t weather_kind, weather_count;
    int16_t wind_x, wind_z, weather_pad;
    /* a neblina em imagem em camadas (item 61d): quantas camadas a mais (0 a 2) com a mesma textura; de cada uma, a
     * mistura (ABR), a cor e o vento por quadro em texels Q12 */
    uint8_t fogx_count, fogx_blend[2], fogx_pad;
    uint8_t fogx_rgb[2][3];
    int16_t fogx_su[2], fogx_sv[2];
    /* as poças (item 61e): retângulos no chão (y = 0) em unidades, x0 z0 x1 z1 */
    uint8_t puddle_count, puddle_pad[3];
    int16_t puddles[4][4];
    /* a luz dos personagens (A4): a grade da luz assada a 1 m do chão, do canto (probe_x0, probe_z0) a cada probe_step
     * unidades, probe_nx x probe_nz pontos de 4 bytes (R, G, B da luz que chega de todos os lados, 128 = 1,0; e a parte
     * do sol que chega, 0..128); NULL = a sala sem luz assada (os modelos usam a luz da sala, como sempre) */
    const uint8_t *probes;
    int16_t probe_x0, probe_z0;
    uint16_t probe_step;
    uint8_t probe_nx, probe_nz;
    /* os NPCs (Bloco 3, npc.c): os personagens neutros da sala que andam numa caixa, olham o jogador e falam */
    uint16_t npc_count, npc_pad;
    const struct RoomNpc *npcs;
    /* o terreno da sala aberta (10/11/2026): a altura do chão numa grade com o mesmo corte das placas da malha desenhada;
     * o Collision_GroundY tira a altura dos pés do triângulo certo dela. terrain_x (nx + 1) e terrain_z (nz + 1) em
     * unidades, crescentes; terrain_y [ix * (nz + 1) + iz] (negativo = para cima); terrain_diag [ix * nz + iz]: 0 = a placa
     * partida de (x0, z0) a (x1, z1), 1 = de (x1, z0) a (x0, z1). NULL = a sala sem terreno (o chão só pelas caixas) */
    const int16_t *terrain_x, *terrain_z, *terrain_y;
    const uint8_t *terrain_diag;
    uint8_t terrain_nx, terrain_nz, terrain_pad[2];
    /* o céu (N1, 11/11/2026): o degradê do alto (sky_top) passando pelo meio (sky_mid, a 40%; 0 = a média) até o
     * horizonte na cor da neblina, atrás de tudo; e sky_stars estrelas fixas em direções do mundo (a semente sky_seed),
     * piscando até sky_bright. 0x01RRGGBB; sky_top 0 = sem céu. Com chuva ou neve na sala, as estrelas não aparecem */
    uint32_t sky_top, sky_mid;
    uint8_t sky_stars, sky_bright;
    uint16_t sky_seed;
    /* o mar (bloco AQ, 17/11/2026; sea.c): x0, z0, x1, z1 e o nível (y) em unidades, os bits (0x80 ligado, 1 ciano,
     * 2 sem espuma) e a correnteza x, z em unidades por segundo; sea[5] = 0: a sala sem mar */
    int16_t sea[8];
    /* cenário pré-renderizado 320x240 da câmera principal (NULL = sala 3D padrão) */
    const struct RoomPreBg *pre_bg;
    /* céu OoT + ciclo dia/noite (sky_oot.h): bit0=ciclo, bit1=skybox nuvens, bit2=sol/lua, bit3=luz/neblina */
    uint8_t  sky_oot_flags;
    uint8_t  sky_oot_cloud_speed;
    uint16_t sky_oot_start_time;
    uint16_t sky_oot_day_secs;
    uint16_t sky_oot_pad;
    /* tentáculos procedurais vivos (tentaculo.c) */
    uint16_t tentacle_count;
    uint16_t tentacle_pad;
    const struct RoomTentacle *tentacles;
} RoomDefinition;

/* Tentáculo procedural em ponto fixo (tentaculo.c) */
typedef struct RoomTentacle {
    int16_t  bx, by, bz;
    int16_t  tx, ty, tz;
    int16_t  length, amplitude, r_base, r_tip, curl_radius;
    uint16_t blend_q12;
    uint8_t  nodes, mode, semi, freq_q4;
    uint8_t  col_base[3], col_tip[3], pad[2];
} RoomTentacle;

/* Máscara de profundidade para fundo pré-renderizado (sprite ou POLY_FT4 recortado com STP opcional na OT) */
typedef struct RoomBgMask {
    int16_t x, y;
    uint16_t w, h, otz;
    uint8_t u, v;
    uint16_t tpage, clut;
    uint8_t flags, pad;
    int16_t px[4], py[4];
    uint8_t pu[4], pv[4];
    uint16_t pad2;
} RoomBgMask;

/* Par de TIMs 320x240 + máscaras de uma câmera fixa pré-renderizada */
typedef struct RoomPreBg {
    const char *tim_left, *tim_right;
    uint16_t tpage_left, tpage_right, clut;
    uint8_t is_15bit, mask_count;
    const RoomBgMask *masks;
} RoomPreBg;

/* A cor média de uma textura da sala (item 58, 1a), achada pela paleta (CBA) do triângulo. */
typedef struct RoomTexMean {
    uint16_t clut;
    uint8_t r, g, b, pad;
} RoomTexMean;

/* Uma faixa da paleta que gira: a paleta na VRAM (x, y), a textura (índice em textures, para saber se já carregou), a
 * 1ª cor, quantas (par, até 64) e os quadros de vídeo por passo. */
typedef struct RoomPalCycle {
    uint16_t clut_x, clut_y;
    uint8_t tex, first, count, frames;
} RoomPalCycle;

/* Uma câmera com gatilho: o retângulo no chão (unidades) e a vista dela (mundo -> câmera, pronta para a GTE). */
typedef struct RoomCamZone {
    int16_t x0, z0, x1, z1;
    MATRIX view;
    const struct RoomPreBg *pre_bg;
} RoomCamZone;

/* Caixa de colisão (unidades): no chão de (x0, z0) a (x1, z1), na altura de y0 a y1 (Y para baixo). Bloqueia o jogador e
 * os inimigos; item_id != 0: some quando o jogador pega o item. flags & COLLIDER_PISO: caixa de chão (degrau, rampa,
 * plataforma, andar): y0 = topo; quem tem os pés até um degrau abaixo do topo sobe nela, o resto bate como numa parede. */
#define COLLIDER_PISO 1
typedef struct RoomCollider {
    int16_t x0, z0, x1, z1, y0, y1;
    uint8_t item_id, flags;
} RoomCollider;
/* flags bits 1..7: a entidade da sala de onde a caixa veio + 1 (0 = cenário): some quando o script a esconde (room_state.c) */
#define COLLIDER_ENTITY(b) ((uint32_t)(b)->flags >> 1)

/* Terreno do piso (som dos passos) */
#define SURFACE_PADRAO   0
#define SURFACE_MADEIRA  1
#define SURFACE_PEDRA    2
#define SURFACE_TERRA    3
#define SURFACE_MOLHADO  4
#define SURFACE_GRAMA    5
#define SURFACE_METAL    6
#define SURFACE_CARPETE  7
#define SURFACE_AGUA     8
typedef struct RoomSurface {
    int16_t x0, z0, x1, z1;
    uint8_t kind, pad[3];
} RoomSurface;

/* Entidade da sala: malha própria (TMD no CD) desenhada com a própria matriz de mundo (GTE: v' = m·v + t). */
typedef struct RoomEntity {
    const char *mesh_asset;        /* caminho no CD, ex.: "\\ASSETS\\MODELS\\BAU.TMD;1" */
    MATRIX world;                  /* m em Q12 (4096 = 1,0; inclui a escala), t em unidades do mundo */
    uint32_t item_id;              /* entidade que é um item: some quando o jogador pega (0 = sempre aparece) */
    const char *lod_assets[3];     /* LOD1..LOD3 (~50%, 25%, 10% dos triângulos); NULL = usa o nível anterior */
    int32_t lod_dist[3];           /* profundidade na câmera (unidades) a partir da qual cada nível é usado; 0 = sem LOD */
    uint32_t name_hash;            /* o número do nome no Viewport (FNV-1a): o script esconde, mostra e gira por ele */
    uint8_t reflexo;               /* item 60e: a força do reflexo de metal (0 = nenhum, 255 = cheio) */
    uint8_t reflexo_pad[3];
} RoomEntity;

/* Interação da sala: o jogador dentro da caixa aperta "Interagir": mensagem (até 3 linhas) ou pega o item item_id
 * (lines[0] é o nome dele; a entidade com o mesmo item_id some). */
typedef struct RoomInteraction {
    RoomAABB box;                  /* unidades do mundo */
    uint8_t  kind;                 /* 0 = mensagem, 1 = item */
    uint8_t  item_id;              /* item: 1..16 */
    uint8_t  line_count;
    uint8_t  style;                /* o estilo de texto da mensagem: 0 = o do jogo; n = o estilo n-1 */
    const char *lines[3];
    /* a travessia (kind 5): onde chega (unidades), a sala (0 = esta), o arco (unidades) e os quadros de vídeo do voo */
    int16_t  trav_x, trav_y, trav_z;
    int16_t  trav_arc;
    uint16_t trav_room;
    uint16_t trav_frames;
} RoomInteraction;

/* Zona de perigo: o jogador com os pés dentro da caixa perde damage_per_second de vida (cheia = 100) por segundo. */
#define HAZARD_GENERICO  0
#define HAZARD_FOGO      1
#define HAZARD_ACIDO     2
#define HAZARD_ESPINHOS  3
#define HAZARD_ELETRICO  4
typedef struct RoomHazard {
    RoomAABB box;                  /* unidades do mundo */
    uint16_t damage_per_second;
    uint8_t  kind;                 /* HAZARD_* */
    uint8_t  pad;
} RoomHazard;

/* Inimigo da sala: personagem de characters_data.c pelo nome, pés em position, olhando para (facing_x, facing_z). As
 * regras de spawn (item 48d, o perfil do inimigo no Studio): quantos ao mesmo tempo, quantos no total, ao entrar ou pela
 * proximidade, a espera entre um e o próximo e o "uma vez só" (um bit do save). O padrão (1, 1, ao entrar) é o de sempre. */
typedef struct RoomEnemy {
    const char *character;
    SVECTOR position;              /* unidades do mundo */
    int16_t facing_x;              /* Q12 */
    int16_t facing_z;              /* Q12 */
    uint8_t max_alive;             /* ao mesmo tempo (1 a 8) */
    uint8_t total;                 /* no total enquanto o jogador está na sala (0 = sem fim) */
    uint8_t near;                  /* 1 = nasce quando o jogador chega a near_dm */
    uint8_t once_bit;              /* 0xFF = volta sempre; senão, o bit do "já vencido" (vai para o save) */
    uint16_t near_dm;              /* a distância da proximidade, em decímetros */
    uint16_t cooldown_ms;          /* a espera entre um nascer e o próximo */
    uint8_t palette;               /* a variação de cor (DT-232): 0 = em roda, 1 = a base, k + 1 = a variação k */
    uint8_t flag;                  /* 0 = sempre; N = só com a flag N dos scripts; 0x80 | N = só com ela desligada */
} RoomEnemy;

/* Bloco 3 (29/10): o NPC da sala: o personagem de characters_data.c pelo nome, os pés em position, olhando para
 * (facing_x, facing_z); anda devagar na caixa de half_w x half_d (meias medidas em volta de position; 0 = parado no
 * lugar), vira a cabeça para o jogador perto e fala as linhas com a voz por fonema no timbre (voz.h). */
typedef struct RoomNpc {
    const char *character;
    SVECTOR position;              /* unidades do mundo */
    int16_t facing_x, facing_z;    /* Q12 */
    uint16_t half_w, half_d;       /* unidades */
    uint8_t timbre, line_count, pad[2];
    const char *const *lines;
} RoomNpc;

typedef struct RoomDefinition WorldRoom;

extern const WorldRoom g_WorldRooms[];
extern const uint32_t g_WorldRoomCount;

/* Conferência do autoteste COLLISIONTEST: pontos da 1ª sala com colisão e onde o Studio (RoomCollision.ResolveUnits)
 * diz que o jogador fica depois de empurrado para fora das caixas (raio 256, pés em 0). */
typedef struct { uint32_t room_id; int32_t x, z, ex, ez; } CollisionCheck;
extern const CollisionCheck g_CollisionCheck[4];
extern const uint32_t g_CollisionCheckCount;

/* Conferência do FOGROOMTEST: a cor 15 da paleta da textura de neblina (FogTexture do Studio) e a 1ª unidade (4 texels)
 * da imagem, para ler da VRAM depois que a sala carregou a textura. */
extern const uint16_t g_FogImageCheck[2];

const RoomDefinition* WorldRooms_GetRoom(uint32_t room_id);
const PortalDefinition* WorldRooms_FindPortal(const RoomDefinition *room, uint32_t target_id);

#endif /* WORLD_ROOMS_H */

""";

    /// <summary>Gera <c>world_rooms_data.c</c> compatível com <c>world_rooms_data.h</c>.</summary>
    /// <param name="cantosLuz">LC2: os cantos por primitiva da luz pronta do cenário (3; 4 com os quads do mundo), para o
    /// PS1 reservar a memória das células (<c>g_WorldLitCantos</c>).</param>
    public static string GenerateDataSource(string title, IReadOnlyList<RoomGraphRoom> rooms, IReadOnlyList<RoomGraphLink> links,
                                            int cantosLuz = 3)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        ArgumentNullException.ThrowIfNull(links);
        if (rooms.Count == 0)
        {
            throw new ArgumentException("O grafo de salas precisa de pelo menos uma sala.", nameof(rooms));
        }

        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("/**\n * ").Append(GeneratorMarker).Append(": ").Append(CComment(title)).Append('\n');
        sb.Append(" * Hardware Target: Sony PlayStation 1 (MIPS R3000A / PSn00bSDK)\n");
        sb.Append(" * Restricoes de Silicio: Zero Float, Zero Malloc, Arrays ALIGN4 em ROM.\n */\n\n");
        sb.Append("#include \"ps1_opt.h\"\n#include \"world_rooms.h\"\n#include \"world_rooms_data.h\"\n\n");

        for (int i = 0; i < rooms.Count; i++)
        {
            RoomGraphRoom r = rooms[i];
            CheckQ12Range(r);
            sb.Append(ci, $"static const RoomAABB s_Room{i}_AABBs[1] __attribute__((aligned(4))) = {{\n");
            sb.Append(ci, $"    {{ {{{r.MinX}, {r.MinY}, {r.MinZ}, 0}}, {{{r.MaxX}, {r.MaxY}, {r.MaxZ}, 0}} }}\n}};\n\n");

            List<RoomGraphLink> outgoing = links.Where(l => l.FromRoomId == r.Id).ToList();
            if (outgoing.Count > 0)
            {
                sb.Append(ci, $"static const PortalDefinition s_Room{i}_Portals[{outgoing.Count}] __attribute__((aligned(4))) = {{\n");
                foreach (RoomGraphLink l in outgoing)
                {
                    CheckInt16(l.TriggerMin.Concat(l.TriggerMax).Concat(l.Spawn), $"portal {l.FromRoomId}->{l.ToRoomId}");
                    sb.Append(ci, $"    {{ {l.ToRoomId}, {l.TransitionType}, {{ {{{l.TriggerMin[0]}, {l.TriggerMin[1]}, {l.TriggerMin[2]}, 0}}, ");
                    sb.Append(ci, $"{{{l.TriggerMax[0]}, {l.TriggerMax[1]}, {l.TriggerMax[2]}, 0}} }}, {{{l.Spawn[0]}, {l.Spawn[1]}, {l.Spawn[2]}, 0}}, ");
                    CheckInt16(l.LinkOffset.Concat(l.Opening), $"abertura do portal {l.FromRoomId}->{l.ToRoomId}");
                    int[] o = l.Opening;
                    sb.Append(ci, $"{l.RequiresItem}, \"{CString(l.LockedText ?? string.Empty)}\", {{{l.LinkOffset[0]}, {l.LinkOffset[1]}, {l.LinkOffset[2]}, 0}}, ");
                    sb.Append(ci, $"{{ {{{o[0]}, {o[1]}, {o[2]}, 0}}, {{{o[3]}, {o[4]}, {o[5]}, 0}}, {{{o[6]}, {o[7]}, {o[8]}, 0}}, {{{o[9]}, {o[10]}, {o[11]}, 0}} }}, {l.DoorHash}u, {l.DoorDegrees}, {l.SpawnYaw}, {l.TargetCameraZone} }},\n");
                }
                sb.Append("};\n\n");
            }
            if (r.Camera is { } cam)
            {
                sb.Append(ci, $"static const MATRIX s_Room{i}_Camera __attribute__((aligned(4))) = {MatrixInit(cam)};\n\n");
            }
            if (r.TexMeans.Count > 0)
            {
                sb.Append(ci, $"static const RoomTexMean s_Room{i}_TexMeans[{r.TexMeans.Count}] __attribute__((aligned(4))) = {{\n");
                foreach (RoomTexMeanExport t in r.TexMeans) sb.Append(ci, $"    {{ {t.Clut}, {t.R}, {t.G}, {t.B}, 0 }},\n");
                sb.Append("};\n\n");
            }
            if (r.Sondas is { Length: > 0 } sondas)
            {
                sb.Append(ci, $"static const uint8_t s_Room{i}_Probes[{sondas.Length}] __attribute__((aligned(4))) = {{");
                for (int k = 0; k < sondas.Length; k++) sb.Append(ci, $"{(k % 24 == 0 ? "\n    " : " ")}{sondas[k]},");
                sb.Append("\n};\n\n");
            }
            if (r.TerrenoX.Length > 1)
            {
                // o terreno (10/11/2026): os pontos, as alturas e as diagonais
                static string Lista<T>(IEnumerable<T> v) => string.Join(", ", v.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)));
                sb.Append(ci, $"static const int16_t s_Room{i}_TerrX[{r.TerrenoX.Length}] = {{ {Lista(r.TerrenoX)} }};\n");
                sb.Append(ci, $"static const int16_t s_Room{i}_TerrZ[{r.TerrenoZ.Length}] = {{ {Lista(r.TerrenoZ)} }};\n");
                sb.Append(ci, $"static const int16_t s_Room{i}_TerrY[{r.TerrenoY.Length}] __attribute__((aligned(4))) = {{");
                for (int k = 0; k < r.TerrenoY.Length; k++) sb.Append(ci, $"{(k % 16 == 0 ? "\n    " : " ")}{r.TerrenoY[k]},");
                sb.Append("\n};\n");
                sb.Append(ci, $"static const uint8_t s_Room{i}_TerrDiag[{r.TerrenoDiagonal.Length}] = {{ {Lista(r.TerrenoDiagonal)} }};\n\n");
            }
            if (r.PalCycles.Count > 0)
            {
                sb.Append(ci, $"static const RoomPalCycle s_Room{i}_PalCycles[{r.PalCycles.Count}] __attribute__((aligned(4))) = {{\n");
                foreach (RoomPalCycleExport p in r.PalCycles) sb.Append(ci, $"    {{ {p.ClutX}, {p.ClutY}, {p.Tex}, {p.First}, {p.Count}, {p.Frames} }},\n");
                sb.Append("};\n\n");
            }
            if (r.DefaultPreBg is { } defBg) EmitPreBg(sb, ci, $"s_Room{i}_PreBg", defBg);
            if (r.CameraZones.Count > 0)
            {
                CheckInt16(r.CameraZones.SelectMany(z => new[] { z.X0, z.Z0, z.X1, z.Z1 }), $"gatilho de câmera da sala {r.Id}");
                for (int kz = 0; kz < r.CameraZones.Count; kz++)
                {
                    if (r.CameraZones[kz].PreBg is { } zBg) EmitPreBg(sb, ci, $"s_Room{i}_CamZone{kz}_PreBg", zBg);
                }
                sb.Append(ci, $"static const RoomCamZone s_Room{i}_CamZones[{r.CameraZones.Count}] __attribute__((aligned(4))) = {{\n");
                for (int kz = 0; kz < r.CameraZones.Count; kz++)
                {
                    RoomCameraZoneExport z = r.CameraZones[kz];
                    string bgRef = z.PreBg != null ? $"&s_Room{i}_CamZone{kz}_PreBg" : "NULL";
                    sb.Append(ci, $"    {{ {z.X0}, {z.Z0}, {z.X1}, {z.Z1}, {MatrixInit(z.View)}, {bgRef} }},\n");
                }
                sb.Append("};\n\n");
            }
            if (r.Entities.Count > 0)
            {
                sb.Append(ci, $"static const RoomEntity s_Room{i}_Entities[{r.Entities.Count}] __attribute__((aligned(4))) = {{\n");
                foreach (RoomEntityExport e in r.Entities)
                {
                    string lods = string.Join(", ", Enumerable.Range(0, 3).Select(k => k < e.LodCdPaths.Count && e.LodCdPaths[k] is { } lp ? $"\"{CString(lp)}\"" : "NULL"));
                    string dists = string.Join(", ", Enumerable.Range(0, 3).Select(k => e.LodCdPaths.Count > 0 ? WorldBuilder.ToUnits(Scene.MeshLod.DistancesMeters[k]).ToString(ci) : "0"));
                    sb.Append(ci, $"    {{ \"{CString(e.MeshCdPath)}\", {MatrixInit(e.World)}, {e.ItemId}, {{ {lods} }}, {{ {dists} }}, {e.NameHash}u, {e.Reflexo}, {{ 0, 0, 0 }} }},\n");
                }
                sb.Append("};\n\n");
            }
            if (r.Hazards.Count > 0)
            {
                sb.Append(ci, $"static const RoomHazard s_Room{i}_Hazards[{r.Hazards.Count}] __attribute__((aligned(4))) = {{\n");
                foreach (RoomHazardExport h in r.Hazards)
                {
                    CheckInt16(h.Min.Concat(h.Max), $"zona de perigo da sala {r.Id}");
                    sb.Append(ci, $"    {{ {{ {{{h.Min[0]}, {h.Min[1]}, {h.Min[2]}, 0}}, {{{h.Max[0]}, {h.Max[1]}, {h.Max[2]}, 0}} }}, {h.DamagePerSecond}, {h.Kind}, 0 }},\n");
                }
                sb.Append("};\n\n");
            }
            if (r.Interactions.Count > 0)
            {
                sb.Append(ci, $"static const RoomInteraction s_Room{i}_Interactions[{r.Interactions.Count}] __attribute__((aligned(4))) = {{\n");
                foreach (RoomInteractionExport it in r.Interactions)
                {
                    CheckInt16(it.Min.Concat(it.Max), $"interação da sala {r.Id}");
                    string ls = string.Join(", ", Enumerable.Range(0, 3).Select(k => k < it.Lines.Length ? $"\"{CString(it.Lines[k])}\"" : "NULL"));
                    sb.Append(ci, $"    {{ {{ {{{it.Min[0]}, {it.Min[1]}, {it.Min[2]}, 0}}, {{{it.Max[0]}, {it.Max[1]}, {it.Max[2]}, 0}} }}, {it.Kind}, {it.ItemId}, {it.Lines.Length}, {it.Style}, {{ {ls} }}, {it.Destino[0]}, {it.Destino[1]}, {it.Destino[2]}, {it.Arco}, {it.SalaDestino}, {it.Quadros} }},\n");
                }
                sb.Append("};\n\n");
            }
            if (r.Colliders.Count > 0)
            {
                sb.Append(ci, $"static const RoomCollider s_Room{i}_Colliders[{r.Colliders.Count}] __attribute__((aligned(4))) = {{\n");
                foreach (RoomColliderExport c in r.Colliders)
                {
                    CheckInt16([c.X0, c.Z0, c.X1, c.Z1, c.Y0, c.Y1], $"colisão da sala {r.Id}");
                    sb.Append(ci, $"    {{ {c.X0}, {c.Z0}, {c.X1}, {c.Z1}, {c.Y0}, {c.Y1}, {c.ItemId}, {c.Flags | (c.Entity << 1)} }},\n");
                }
                sb.Append("};\n\n");
            }
            if (r.Surfaces.Count > 0)
            {
                sb.Append(ci, $"static const RoomSurface s_Room{i}_Surfaces[{r.Surfaces.Count}] __attribute__((aligned(4))) = {{\n");
                foreach (RoomSurfaceExport s in r.Surfaces)
                {
                    CheckInt16([s.X0, s.Z0, s.X1, s.Z1], $"terreno da sala {r.Id}");
                    sb.Append(ci, $"    {{ {s.X0}, {s.Z0}, {s.X1}, {s.Z1}, {s.Kind}, {{0, 0, 0}} }},\n");
                }
                sb.Append("};\n\n");
            }
            if (r.Cells.Count > 0)
            {
                sb.Append(ci, $"static const RoomCell s_Room{i}_Cells[{r.Cells.Count}] __attribute__((aligned(4))) = {{\n");
                foreach (RoomCellExport c in r.Cells)
                {
                    sb.Append(ci, $"    {{ \"{CString(c.TmdCdPath)}\", {{{c.Center[0]}, {c.Center[1]}, {c.Center[2]}, 0}}, {c.Radius}, {c.ChunkFirst}, {c.ChunkCount}, {c.TextureMask}u, {c.TmdBytes}, {c.PrimCount} }},\n");
                }
                sb.Append("};\n\n");
            }
            if (r.Chunks.Count > 0)
            {
                sb.Append(ci, $"static const RoomChunk s_Room{i}_Chunks[{r.Chunks.Count}] __attribute__((aligned(4))) = {{\n");
                foreach (RoomChunkExport c in r.Chunks)
                {
                    CheckInt16(c.Center.Select(v => (int)v), $"pedaço do cenário da sala {r.Id}");
                    sb.Append(ci, $"    {{ {c.PrimOffset}, {c.PrimCount}, 0, {{{c.Center[0]}, {c.Center[1]}, {c.Center[2]}, 0}}, {c.Radius} }},\n");
                }
                sb.Append("};\n\n");
            }
            if (r.Textures.Count > 0)
            {
                sb.Append(ci, $"static const char *const s_Room{i}_Textures[{r.Textures.Count}] = {{\n");
                foreach (string t in r.Textures) sb.Append(ci, $"    \"{CString(t)}\",\n");
                sb.Append("};\n\n");
            }
            if (r.Enemies.Count > 0)
            {
                sb.Append(ci, $"static const RoomEnemy s_Room{i}_Enemies[{r.Enemies.Count}] __attribute__((aligned(4))) = {{\n");
                foreach (RoomEnemyExport e in r.Enemies)
                {
                    CheckInt16(e.Position, $"inimigo '{e.Character}' da sala {r.Id}");
                    sb.Append(ci, $"    {{ \"{CString(e.Character)}\", {{{e.Position[0]}, {e.Position[1]}, {e.Position[2]}, 0}}, {e.FacingX}, {e.FacingZ}, {e.MaxAlive}, {e.Total}, {(e.Near ? 1 : 0)}, {e.OnceBit}, {e.NearDm}, {e.CooldownMs}, {e.Palette}, {e.Flag} }},\n");
                }
                sb.Append("};\n\n");
            }
            if (r.Npcs.Count > 0)
            {
                for (int k = 0; k < r.Npcs.Count; k++)
                {
                    if (r.Npcs[k].Lines.Count == 0) continue;
                    sb.Append(ci, $"static const char *const s_Room{i}_Npc{k}_Fala[{r.Npcs[k].Lines.Count}] = {{ {string.Join(", ", r.Npcs[k].Lines.Select(l => $"\"{CString(l)}\""))} }};\n");
                }
                sb.Append(ci, $"static const RoomNpc s_Room{i}_Npcs[{r.Npcs.Count}] __attribute__((aligned(4))) = {{\n");
                for (int k = 0; k < r.Npcs.Count; k++)
                {
                    RoomNpcExport n = r.Npcs[k];
                    CheckInt16(n.Position, $"NPC '{n.Character}' da sala {r.Id}");
                    string fala = n.Lines.Count > 0 ? $"s_Room{i}_Npc{k}_Fala" : "NULL";
                    sb.Append(ci, $"    {{ \"{CString(n.Character)}\", {{{n.Position[0]}, {n.Position[1]}, {n.Position[2]}, 0}}, {n.FacingX}, {n.FacingZ}, {n.HalfW}, {n.HalfD}, {n.Timbre | (n.Seguir ? 0x80 : 0)}, {n.Lines.Count}, {{{n.FlagOn}, {n.FlagOff}}}, {fala} }},\n");
                }
                sb.Append("};\n\n");
            }
            if (r.Tentacles.Count > 0)
            {
                sb.Append(ci, $"static const RoomTentacle s_Room{i}_Tentacles[{r.Tentacles.Count}] __attribute__((aligned(4))) = {{\n");
                foreach (RoomTentacleExport t in r.Tentacles)
                {
                    sb.Append(ci, $"    {{ {t.BaseX}, {t.BaseY}, {t.BaseZ}, {t.TargetX}, {t.TargetY}, {t.TargetZ}, {t.Length}, {t.Amplitude}, {t.RadiusBase}, {t.RadiusTip}, {t.CurlRadius}, {t.BlendQ12}u, {t.Nodes}u, {t.Mode}u, {t.SemiTrans}u, {t.FreqQ4}u, {{ {t.RBase}, {t.GBase}, {t.BBase} }}, {{ {t.RTip}, {t.GTip}, {t.BTip} }}, {{ 0, 0 }} }},\n");
                }
                sb.Append("};\n\n");
            }
        }

        sb.Append(ci, $"const WorldRoom g_WorldRooms[{rooms.Count}] __attribute__((aligned(4))) = {{\n");
        for (int i = 0; i < rooms.Count; i++)
        {
            RoomGraphRoom r = rooms[i];
            int portalCount = links.Count(l => l.FromRoomId == r.Id);
            string portals = portalCount > 0 ? $"s_Room{i}_Portals" : "NULL";
            string tmd = r.TmdCdPath is { } path ? $"\"{CString(path)}\"" : "NULL";
            string camera = r.Camera != null ? $"&s_Room{i}_Camera" : "NULL";
            string entities = r.Entities.Count > 0 ? $"s_Room{i}_Entities" : "NULL";
            string hazards = r.Hazards.Count > 0 ? $"s_Room{i}_Hazards" : "NULL";
            string enemies = r.Enemies.Count > 0 ? $"s_Room{i}_Enemies" : "NULL";
            string npcs = r.Npcs.Count > 0 ? $"s_Room{i}_Npcs" : "NULL";
            string textures = r.Textures.Count > 0 ? $"s_Room{i}_Textures" : "NULL";
            string chunks = r.Chunks.Count > 0 ? $"s_Room{i}_Chunks" : "NULL";
            string cells = r.Cells.Count > 0 ? $"s_Room{i}_Cells" : "NULL";
            string interactions = r.Interactions.Count > 0 ? $"s_Room{i}_Interactions" : "NULL";
            string colliders = r.Colliders.Count > 0 ? $"s_Room{i}_Colliders" : "NULL";
            string surfaces = r.Surfaces.Count > 0 ? $"s_Room{i}_Surfaces" : "NULL";
            RoomLightExport L = r.Light;
            string points = string.Concat(L.Points.Select(p =>
                $", {{ {{{p.Position[0]}, {p.Position[1]}, {p.Position[2]}}}, {p.Radius}, {{{p.Color[0]}, {p.Color[1]}, {p.Color[2]}}}, {p.Flags} }}"));
            string pointList = L.Points.Count > 0 ? $", {{ {points[2..]} }}" : ", { { {0, 0, 0}, 0, {0, 0, 0}, 0 } }";
            string light = $"{{ {{{L.Direction[0]}, {L.Direction[1]}, {L.Direction[2]}}}, {{{L.Ambient[0]}, {L.Ambient[1]}, {L.Ambient[2]}}}, {{{L.Color[0]}, {L.Color[1]}, {L.Color[2]}}}, {L.Points.Count}{pointList} }}";
            sb.Append(ci, $"    {{ {r.Id}, \"{CString(r.Name)}\", {tmd}, \"{CString(r.TimAsset)}\", ");
            sb.Append(ci, $"1, s_Room{i}_AABBs, {portalCount}, {portals}, {r.EstimatedRamBytes}, {r.AmbientSfxId}, {r.CddaTrack}, {r.ReverbMode}, {r.Atmosphere}, 0, ");
            sb.Append(ci, $"{camera}, {r.Entities.Count}, {entities}, {r.Hazards.Count}, {hazards}, {r.Enemies.Count}, {enemies}, {r.Textures.Count}, {textures}, {light}, {r.Chunks.Count}, {chunks}, {r.FogNear}, {r.FogFar}, {r.Cells.Count}, {cells}, {r.LoadRadius}, {r.AlwaysTextureMask}u, {r.Interactions.Count}, {interactions}, {r.Colliders.Count}, {r.Surfaces.Count}, {colliders}, {surfaces}, {r.Surface}, {{0, 0, 0}}, {FogImageC(r.FogImage)}, {r.FollowDist}, {r.FollowHeight}, {r.CameraZones.Count}, 0, {(r.CameraZones.Count > 0 ? $"s_Room{i}_CamZones" : "NULL")}, 0x{r.FogColor:X8}u, {r.PalCycles.Count}, 0, {(r.PalCycles.Count > 0 ? $"s_Room{i}_PalCycles" : "NULL")}, {r.TexFar}, {r.TexMeans.Count}, 0, {(r.TexMeans.Count > 0 ? $"s_Room{i}_TexMeans" : "NULL")}, {ReflexoC(r.Reflexo)}, {r.WeatherKind}, {r.WeatherCount}, {r.WindX}, {r.WindZ}, 0, {FogExtrasC(r.FogImage)}, {PocasC(r.Pocas)}, {(r.Sondas is { Length: > 0 } ? $"s_Room{i}_Probes" : "NULL")}, {r.SondaX0}, {r.SondaZ0}, {r.SondaPasso}, {r.SondaNx}, {r.SondaNz}, {r.Npcs.Count}, 0, {npcs}, {TerrenoC(r, i)}, 0x{r.SkyTop:X8}u, 0x{r.SkyMid:X8}u, {r.SkyStars}, {r.SkyBright}, {r.SkySeed}, {MarC(r.Mar)}, {(r.DefaultPreBg != null ? $"&s_Room{i}_PreBg" : "NULL")}, {r.SkyOotFlags}, {r.SkyOotCloudSpeed}, {r.SkyOotStartTime}, {r.SkyOotDaySecs}, 0, {r.Tentacles.Count}, 0, {(r.Tentacles.Count > 0 ? $"s_Room{i}_Tentacles" : "NULL")} }},\n");
        }
        sb.Append("};\n\n");
        sb.Append(ci, $"const uint32_t g_WorldRoomCount = {rooms.Count};\n\n");
        // LC2: os cantos por primitiva da luz pronta (o room_render.c que conhece o quad declara o extern)
        sb.Append(ci, $"const uint8_t g_WorldLitCantos = {(cantosLuz == 4 ? 4 : 3)};\n\n");
        // Multi-CD (DT-119, discos.c): o disco de cada sala na ordem de g_WorldRooms, o total e a identidade do jogo (a
        // mesma do DISCO.ID de cada disco, CdRom.Ps1MultiDisco)
        sb.Append("/* Multi-CD: o disco de cada sala (na ordem de g_WorldRooms), quantos discos e a identidade do jogo */\n");
        sb.Append(ci, $"const uint8_t g_WorldRoomDisc[{rooms.Count}] = {{ {string.Join(", ", rooms.Select(r => r.Disc.ToString(ci)))} }};\n");
        sb.Append(ci, $"const uint8_t g_WorldDiscCount = {rooms.Max(r => r.Disc)};\n");
        sb.Append(ci, $"const char g_WorldDiscGameId[9] = \"{CdRom.Ps1MultiDisco.IdDoJogo(title)}\";\n\n");
        sb.Append("/* Itens 12-15/15: configuracao visual/VFX/camera por sala (preset, dither_off, transicao, vfx_cap, cam_livre) */\n");
        sb.Append(ci, $"const uint8_t g_RoomVisualCfg[{rooms.Count}][5] = {{\n");
        foreach (var rv in rooms)
            sb.Append(ci, $"    {{ {rv.VisualPreset}, {rv.DitheringOff}, {rv.TransicaoEntrada}, {rv.OrcamentoVfx}, {rv.CameraLivre} }},\n");
        sb.Append("};\n\n");
        byte[] fogIdx = FogTexture.Indices();
        sb.Append(ci, $"const uint16_t g_FogImageCheck[2] = {{ {FogTexture.Clut()[15]}, {fogIdx[0] | fogIdx[1] << 4 | fogIdx[2] << 8 | fogIdx[3] << 12} }};\n\n");
        // conferência da colisão: o centro da 1ª caixa, encostado nela pela esquerda, a quina e um ponto longe
        RoomGraphRoom? cr = rooms.FirstOrDefault(x => x.Colliders.Count > 0);
        sb.Append("const CollisionCheck g_CollisionCheck[4] = {\n");
        for (int k = 0; k < 4; k++)
        {
            if (cr == null)
            {
                sb.Append("    { 0, 0, 0, 0, 0 },\n");
                continue;
            }
            RoomColliderExport b0 = cr.Colliders[0];
            (int px, int pz) = k switch
            {
                0 => ((b0.X0 + b0.X1) / 2, (b0.Z0 + b0.Z1) / 2),
                1 => (b0.X0 - 100, (b0.Z0 + b0.Z1) / 2),
                2 => (b0.X0 - 120, b0.Z0 - 120),
                _ => (b0.X0 - 3000, b0.Z0 - 3000),
            };
            var (ex, ez) = RoomCollision.ResolveUnits(cr.Colliders, px, pz, 0, 256);
            sb.Append(ci, $"    {{ {cr.Id}, {px}, {pz}, {ex}, {ez} }},\n");
        }
        sb.Append("};\n");
        sb.Append(ci, $"const uint32_t g_CollisionCheckCount = {(cr != null ? 4 : 0)};\n\n");
        sb.Append("/* O grafo de salas não define entidades; a tabela fica vazia (o tamanho mínimo em C é 1). */\n");
        sb.Append("const WorldEntityDefinition g_ExportedWorldEntities[1] __attribute__((aligned(4))) = { { 0 } };\n");
        sb.Append("const uint32_t g_ExportedWorldEntityCount = 0;\n\n");
        sb.Append("""
const RoomDefinition* WorldRoomsData_GetRoom(uint32_t room_id)
{
    uint32_t i;
    for (i = 0; i < g_WorldRoomCount; ++i) {
        if (g_WorldRooms[i].id == room_id) {
            return &g_WorldRooms[i];
        }
    }
    return NULL;
}

const PortalDefinition* WorldRoomsData_FindPortal(const RoomDefinition *room, uint32_t target_id)
{
    uint32_t i;
    if (room == NULL || room->portals == NULL) {
        return NULL;
    }
    for (i = 0; i < room->portal_count; ++i) {
        if (room->portals[i].target_room_id == target_id) {
            return &room->portals[i];
        }
    }
    return NULL;
}

uint32_t WorldRoomsData_GetRoomEntities(uint32_t room_id, const WorldEntityDefinition **out_entities)
{
    (void)room_id;
    if (out_entities != NULL) {
        *out_entities = NULL;
    }
    return 0;
}

""");
        return sb.ToString();
    }

    /// <summary>
    /// Grava o header canônico e os dados no projeto. Não toca em <c>src/world_rooms.c</c> e não sobrescreve
    /// um <c>world_rooms_data.c</c> que não tenha sido produzido por este compilador.
    /// </summary>
    /// <summary>
    /// Item 58, 3b (23/10): os arquivos das salas na ordem em que o jogo os lê, para o disco: a partir da sala inicial,
    /// pelas portas (a vizinha mais perto primeiro), cada sala com o modelo, as texturas, as entidades (e os LODs) e as
    /// células; as salas sem caminho até lá vão no fim. Caminhos do CD sem a barra inicial e sem o ";1".
    /// </summary>
    public static List<string> DiscOrder(IReadOnlyList<RoomGraphRoom> rooms, IReadOnlyList<RoomGraphLink> links, uint startRoomId)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        ArgumentNullException.ThrowIfNull(links);
        var byId = rooms.ToDictionary(r => r.Id);
        var visit = new List<uint>();
        var queue = new Queue<uint>();
        if (byId.ContainsKey(startRoomId)) queue.Enqueue(startRoomId);
        else if (rooms.Count > 0) queue.Enqueue(rooms[0].Id);
        while (queue.Count > 0 || visit.Count < rooms.Count)
        {
            if (queue.Count == 0) queue.Enqueue(rooms.First(r => !visit.Contains(r.Id)).Id); // sem caminho até a inicial
            uint id = queue.Dequeue();
            if (visit.Contains(id)) continue;
            visit.Add(id);
            foreach (RoomGraphLink l in links)
            {
                uint other = l.FromRoomId == id ? l.ToRoomId : l.ToRoomId == id ? l.FromRoomId : 0;
                if (other != 0 && byId.ContainsKey(other) && !visit.Contains(other)) queue.Enqueue(other);
            }
        }
        var order = new List<string>();
        void Add(string? cd)
        {
            if (string.IsNullOrEmpty(cd)) return;
            string p = cd.Split(';')[0].TrimStart('\\').Replace('\\', '/').ToUpperInvariant();
            if (!order.Contains(p)) order.Add(p);
        }
        // Ordem física de abertura (LBA contíguo perto da borda interna): boot, índice, parâmetros e arquivos permanentes
        Add("SYSTEM.CNF");
        Add("MAIN.EXE");
        Add("CDINDEX.BIN");
        Add("PARAM.BIN");
        Add("ASSETS/TEXTURES/TEST_PAT.TIM");
        Add("ASSETS/CHARS/PLAYER.CHR");
        Add("ASSETS/FONT/FONT.TIM");
        Add("ASSETS/SPLASH/SPLASH.TIM");
        foreach (uint id in visit)
        {
            RoomGraphRoom r = byId[id];
            Add(r.TmdCdPath);
            Add(r.DefaultPreBg?.TimLeftCdPath);
            Add(r.DefaultPreBg?.TimRightCdPath);
            foreach (RoomCameraZoneExport z in r.CameraZones)
            {
                Add(z.PreBg?.TimLeftCdPath);
                Add(z.PreBg?.TimRightCdPath);
            }
            foreach (string t in r.Textures) Add(t);
            foreach (RoomEntityExport e in r.Entities)
            {
                Add(e.MeshCdPath);
                foreach (string? lod in e.LodCdPaths) Add(lod);
            }
            foreach (RoomCellExport c in r.Cells) Add(c.TmdCdPath);
        }
        return order;
    }

    public static WorldRoomsWriteResult WriteToProject(string projectDir, string title,
        IReadOnlyList<RoomGraphRoom> rooms, IReadOnlyList<RoomGraphLink> links, int cantosLuz = 3)
    {
        string headerPath = Path.Combine(projectDir, "include", "world_rooms.h");
        string dataPath = Path.Combine(projectDir, "src", "world_rooms_data.c");
        Directory.CreateDirectory(Path.GetDirectoryName(headerPath)!);
        Directory.CreateDirectory(Path.GetDirectoryName(dataPath)!);

        bool headerWritten = false;
        if (!File.Exists(headerPath) || NormalizeNewlines(File.ReadAllText(headerPath)) != CanonicalHeader)
        {
            File.WriteAllText(headerPath, CanonicalHeader);
            headerWritten = true;
        }

        string newData = GenerateDataSource(title, rooms, links, cantosLuz);
        if (File.Exists(dataPath))
        {
            string existing = File.ReadAllText(dataPath);
            if (!existing.Contains(GeneratorMarker, StringComparison.Ordinal))
            {
                return new WorldRoomsWriteResult(headerWritten, false,
                    $"'{dataPath}' não foi gerado pelo compilador de salas (sem o marcador '{GeneratorMarker}') " +
                    "e foi preservado. Apague-o manualmente para que o grafo de salas passe a gerá-lo.");
            }
            if (NormalizeNewlines(existing) == newData)
            {
                return new WorldRoomsWriteResult(headerWritten, false, "Dados do grafo de salas inalterados.");
            }
        }

        File.WriteAllText(dataPath, newData);
        return new WorldRoomsWriteResult(headerWritten, true,
            string.Create(CultureInfo.InvariantCulture, $"{rooms.Count} salas e {links.Count} conexões gravadas em '{dataPath}'."));
    }

    /// <summary>Inicializador C de um MATRIX do PSn00bSDK: {{m00, m01, m02}, ...}, {tx, ty, tz}}.</summary>
    private static string MatrixInit(GteMatrix g)
    {
        if (g.M.Length != 9 || g.T.Length != 3) throw new ArgumentException("Matriz da GTE precisa de 9 + 3 valores.");
        return string.Create(CultureInfo.InvariantCulture,
            $"{{ {{ {{{g.M[0]}, {g.M[1]}, {g.M[2]}}}, {{{g.M[3]}, {g.M[4]}, {g.M[5]}}}, {{{g.M[6]}, {g.M[7]}, {g.M[8]}}} }}, {{ {g.T[0]}, {g.T[1]}, {g.T[2]} }} }}");
    }

    private static void CheckInt16(IEnumerable<int> values, string what)
    {
        foreach (int v in values)
        {
            if (v < short.MinValue || v > short.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(values), string.Create(CultureInfo.InvariantCulture,
                    $"{what}: coordenada {v} fora de int16 (±32 m com 1 m = 1024)."));
            }
        }
    }

    private static void CheckQ12Range(RoomGraphRoom r)
    {
        foreach (int v in new[] { r.MinX, r.MinY, r.MinZ, r.MaxX, r.MaxY, r.MaxZ })
        {
            if (v < short.MinValue || v > short.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(r),
                    string.Create(CultureInfo.InvariantCulture, $"Sala {r.Id}: coordenada {v} não cabe em SVECTOR (int16)."));
            }
        }
    }

    private static string NormalizeNewlines(string s) => s.Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>Mesmo texto que os outros geradores (UTF-8 escapado): o nome do inimigo bate com o do characters_data.c.</summary>
    private static string CString(string s) => CText.Literal(s);

    private static string CComment(string s) => CString(s).Replace("*/", "* /", StringComparison.Ordinal);
}
