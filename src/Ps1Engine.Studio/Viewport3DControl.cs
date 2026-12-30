using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Silicon;
using Ps1Engine.Core.Textures;

namespace Ps1Engine.Studio;

/// <summary>Modo de exibição das faces, como no Blender (Z: arame / sólido).</summary>
public enum ViewportShading
{
    Solid,
    Wireframe,
    SolidWire,
}

/// <summary>
/// Canal do Inspetor de Modelos: o que a cor de cada face mostra. Padrão = a luz de edição; Final Render = a Prévia PS1
/// (a conta do jogo); Cor Base = a cor/textura sem luz; Metalidade, Rugosidade e Especular F0 = o valor do material de
/// prévia em tons de cinza (o PS1 não tem PBR: só no Studio); Matcap = esfera de material pela normal na vista;
/// Normais = a normal suave de cada vértice como cor (X vermelho, Y para cima verde, Z azul).
/// </summary>
public enum ViewportChannel
{
    Padrao,
    FinalRender,
    CorBase,
    Metalidade,
    Rugosidade,
    EspecularF0,
    Matcap,
    Normais,
    /// <summary>30/10: quantas camadas a GPU pinta em cada pixel (sem z-buffer, só as faces de frente, como o NCLIP).</summary>
    Overdraw,
}

/// <summary>Ferramenta ativa da barra lateral (como a "Toolbar" do Blender): define o gizmo que aparece no objeto.</summary>
public enum ViewportTool
{
    Select,
    Move,
    Rotate,
    Scale,
}

/// <summary>Uma malha desenhada no viewport, com a matriz de mundo (System.Numerics: vetor-linha) e se está selecionada.</summary>
public sealed record ViewportItem(SceneMesh Mesh, Matrix4x4 World, bool Selected = false, bool Active = false, Guid Id = default, ObjectTexture? Texture = null,
    PreviewMaterial? Material = null);

/// <summary>
/// Caixa desenhada por cima da cena, que não é objeto dela: limites da sala, área de um portal (com o rótulo) e,
/// opcionalmente, um marcador (ponto de chegada do jogador). Metros, eixos do PS1.
/// </summary>
/// <summary>Prévia de uma cena no Viewport: faixas de cinema, legenda (quem fala e as linhas) e fade (0 a 1).</summary>
public sealed record CinemaOverlay(bool Letterbox, string? Speaker, IReadOnlyList<string> Lines, float Fade, bool FadeWhite, string Caption);

/// <summary>Uma caixa tracejada com rótulo por cima da cena (as portas, as lâmpadas, os spawns). Id >= 0: o clique nela avisa
/// pelo <see cref="Viewport3DControl.MarcaClicada"/> (o editor escolhe o item da lista).</summary>
public sealed record ViewportOverlay(Vector3 Min, Vector3 Max, Color Color, string Label, Vector3? Marker = null, int Id = -1, float YawDegrees = 0f);

/// <summary>
/// Um ponto do mapa de calor do robô de QA (item 52a): um ladrilho no chão (lado em metros) em volta do centro, na cor do
/// nível (verde, amarelo, vermelho), com o rótulo (a medida do quadro e as falhas) quando há falha.
/// </summary>
public sealed record CalorMarca(Vector3 Centro, float Lado, Color Cor, string Rotulo);

/// <summary>
/// Viewport 3D do Studio: desenha a <see cref="SceneDocument"/> e edita os objetos como o Modo Objeto do Blender.
/// Atalhos conferidos no keymap padrão do Blender (código-fonte na documentação do projeto):
/// <list type="bullet">
/// <item>Navegação: botão do meio gira, Shift + meio move a vista, Ctrl + meio ou roda dá zoom, Home enquadra,
/// teclado numérico 1/3/7 (Ctrl = oposto) e 5 (perspectiva). Alternativas: arrastar com o esquerdo no vazio gira;
/// 1/3/7/5 da fileira de cima.</item>
/// <item>Seleção: clique seleciona, Shift + clique alterna, clique no vazio limpa, A tudo, Alt+A nada, Ctrl+I inverte.</item>
/// <item>Transformação: G mover, R girar, S escalar; X/Y/Z travam o eixo, Shift + X/Y/Z o plano; números digitados;
/// Ctrl encaixa; Enter/Espaço/clique confirma; Esc/botão direito cancela. Ou arrastar as setas/anéis/alças do gizmo.</item>
/// <item>Objetos: Shift+D duplica, X/Delete apaga, H oculta, Shift+H oculta os outros, Alt+H mostra, Ctrl+P define pai,
/// Alt+P remove pai, Shift+A adicionar, F2 renomear, Ctrl+Z / Ctrl+Shift+Z desfazer / refazer.</item>
/// </list>
/// Cores do tema padrão do Blender (fundo 3D3D3D→303030, grade 545454, eixos X FF3352, Y 8BDC00, Z 2890FF,
/// selecionado F15800, ativo FFAA40).
/// </summary>
public sealed class Viewport3DControl : Control
{
    private static readonly IBrush BackTop = new ImmutableSolidColorBrush(Color.FromRgb(0x3D, 0x3D, 0x3D));
    private static readonly IBrush BackBottom = new ImmutableSolidColorBrush(Color.FromRgb(0x30, 0x30, 0x30));
    internal static readonly Color AxisX = Color.FromRgb(0xFF, 0x33, 0x52);
    internal static readonly Color AxisY = Color.FromRgb(0x8B, 0xDC, 0x00);
    internal static readonly Color AxisZ = Color.FromRgb(0x28, 0x90, 0xFF);
    private static readonly IPen GridPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0x80, 0x54, 0x54, 0x54)), 1);
    private static readonly IPen GridMajorPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0xFF, 0x54, 0x54, 0x54)), 1);
    private static readonly IPen WireOverlayPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0x90, 0, 0, 0)), 0.7);
    private static readonly IPen WireOnlyPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8)), 0.8);
    private static readonly IPen SelectedPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0xF1, 0x58, 0x00)), 1.2);
    private static readonly IPen ActivePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0xFF, 0xAA, 0x40)), 1.4);
    private static readonly IBrush TextBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xE6, 0xE6, 0xE6));
    private static readonly IBrush HintBrush = new ImmutableSolidColorBrush(Color.FromArgb(0xB0, 0xC8, 0xC8, 0xC8));
    private static readonly IBrush ModalBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xFF, 0xD0, 0x60));

    /// <summary>Limite de triângulos desenhados por quadro (a interface fica lenta acima disso).</summary>
    public const int MaxDrawnTriangles = 40000;
    /// <summary>A distância da câmera do jogo até o que ela olha (a da "Ver pela câmera do jogo"): na Prévia PS1, a neblina
    /// conta a partir dela, e afastar a vista do editor não apaga o mapa.</summary>
    public const float DistanciaCameraJogo = 5f;

    /// <summary>Tamanho do gizmo na tela, em pixels (constante, como no Blender).</summary>
    public const float GizmoPixels = 80f;

    private SceneDocument _scene = new();
    private Point _lastPointer;
    private Point _pressPoint;
    private bool _pressMoved;
    private DragMode _drag = DragMode.None;
    private TransformSessionBase? _session;
    private bool _boxArmed, _boxDragging;
    private Point _boxStart, _boxEnd;
    private bool _sessionFromGizmo;
    private bool _rightMouseDown;

    private enum DragMode
    {
        None,
        Orbit,
        Pan,
        Zoom,
        ClickOrOrbit,

        /// <summary>Apertou em cima de um objeto: soltar sem mexer seleciona; arrastar move o objeto (pelo chão).</summary>
        ClickOrGrab,

        /// <summary>IK ligado e apertou num membro do personagem: arrastar leva a ponta (mão ou pé) pelo plano da tela.</summary>
        Ik,
    }

    /// <summary>
    /// IK ligado (o botão 🦾 IK da linha do tempo): arrastar o braço, o antebraço, a coxa ou a canela de um personagem leva
    /// a ponta do membro (a mão, o pé) até o mouse, num plano de frente para a tela, e as duas peças giram para chegar lá
    /// (<see cref="CharacterPose.SolveTwoBone"/>). Um arraste é um passo do desfazer; a chave continua sendo o I.
    /// </summary>
    public bool IkLigado { get; set; }

    private IkChain? _ikChain;
    private SceneObject? _ikEffector;
    private Vector3 _ikPonto, _ikNormal;
    private bool _ikComecou;

    /// <summary>Alt apertado ao começar a arrastar o objeto: move na vertical em vez de pelo chão.</summary>
    private bool _grabVertical;

    public Viewport3DControl()
    {
        Focusable = true;
        ClipToBounds = true;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, OnDrop);
        AddHandler(DragDrop.DragOverEvent, (_, e) => e.DragEffects = e.Data.Contains(DataFormats.Files) || e.Data.Contains(FormatoObjetoIa) ? DragDropEffects.Copy : DragDropEffects.None);
        _scene.Changed += OnSceneChanged;
    }

    public OrbitCamera Camera { get; } = new();

    /// <summary>
    /// O pincel da pintura na malha (item 4): quando ligado, o botão esquerdo chama com a fase 0 (apertou), 1 (arrastou) e
    /// 2 (soltou) no ponto do controle. Na fase 0, devolver false deixa o clique seguir o caminho de sempre (girar a vista).
    /// </summary>
    public Func<Point, int, bool>? Pincel { get; set; }

    private bool _pincelAtivo;
    private bool _pintandoVertice;

    /// <summary>Pinta AO ou cor por vértice diretamente sob o cursor na malha atingida.</summary>
    public bool PintarVerticeNaTela(Point screenPos, bool checkpoint = false)
    {
        if (SomenteVer) return false;
        var (ro, rd) = Camera.Ray((float)screenPos.X, (float)screenPos.Y, W, H);
        if (_scene.Pick(ro, rd, out float dist) is not { } hit) return false;
        if (_scene.Edit is { } ed && hit.Id != ed.ObjectId) return false;
        if (checkpoint) _scene.Checkpoint(PincelVerticeAo ? "Pintar AO" : "Pintar vértices");
        Vector3 hitWorld = ro + rd * dist;
        bool mudou = ModelagemOrganica.PintarVertices(hit.Mesh, _scene.WorldMatrix(hit), hitWorld,
            RaioPincelVertice, CorPincelVertice, ForcaPincelVertice, PincelVerticeAo);
        if (mudou)
        {
            _scene.NotifyChanged();
            InvalidateVisual();
        }
        return mudou;
    }

    /// <summary>O raio do mouse no mundo (origem e direção) no ponto do controle.</summary>
    public (Vector3 Origem, Vector3 Direcao) RaioNaTela(Point p) => Camera.Ray((float)p.X, (float)p.Y, W, H);

    public ViewportShading Shading { get; set; } = ViewportShading.Solid;

    /// <summary>Canal do Inspetor de Modelos (o Final Render é a Prévia PS1: <see cref="Ps1Preview"/>).</summary>
    public ViewportChannel Channel { get; set; } = ViewportChannel.Padrao;

    /// <summary>Cor do aramado dos objetos não escolhidos (0 = a padrão do Studio).</summary>
    public uint WireColor { get; set; }

    /// <summary>Dithering na Prévia PS1 (o GPU com dtd = 1, como o jogo: pontilha degradês e texturas antes dos 15 bits).</summary>
    public bool Dithering { get; set; } = true;

    /// <summary>Filtro leve de TV CRT (linhas de varredura, sangria composta e tríade de fósforo RGB).</summary>
    public bool FiltroCrt { get; set; }

    /// <summary>Pincel de pintura por vértice (Gouraud / Oclusão Ambiente) direto no viewport.</summary>
    public bool PinturaVerticeAtiva { get; set; }

    /// <summary>Verdadeiro = escurece frestas (AO); falso = aplica <see cref="CorPincelVertice"/>.</summary>
    public bool PincelVerticeAo { get; set; } = true;

    public CorCanto CorPincelVertice { get; set; } = new(96, 84, 76);

    public float RaioPincelVertice { get; set; } = 0.35f;

    public float ForcaPincelVertice { get; set; } = 0.45f;

    /// <summary>
    /// O gizmo de eixos no espaço do jogo de PS2 (Y para cima), para as telas do PS2. A malha continua guardada no espaço
    /// do Studio (Y para baixo, o do PS1): só o desenho do Y e a etiqueta mudam, como a cena do PS2 mostra os números.
    /// </summary>
    public bool EixosPs2 { get; set; }

    /// <summary>Lado único: esconde as faces de costas também na edição (o PS1 sempre esconde).</summary>
    public bool SingleSided { get; set; }

    /// <summary>A cor do canal Matcap para uma normal na vista (X direita, Y cima, Z para o olho): argila com uma luz
    /// de cima à esquerda e um brilho de borda. base = a cor do objeto (0..255).</summary>
    public static Color MatcapColor(Vector3 viewNormal, byte r, byte g, byte b)
    {
        Vector3 n = viewNormal.LengthSquared() > 1e-12f ? Vector3.Normalize(viewNormal) : Vector3.UnitZ;
        Vector3 l = Vector3.Normalize(new Vector3(-0.45f, 0.6f, 0.66f));
        float diff = MathF.Max(0, Vector3.Dot(n, l)), rim = MathF.Pow(1 - MathF.Max(0, n.Z), 3) * 0.35f;
        float k = 0.22f + 0.85f * diff;
        byte C(byte c) => (byte)Math.Clamp(c * k + 255 * rim, 0, 255);
        return Color.FromRgb(C(r), C(g), C(b));
    }

    /// <summary>A cor do canal Normais: componentes de −1..1 em 0..255 (Y do mundo é para baixo: invertido, cima = verde).</summary>
    public static Color NormalColor(Vector3 worldNormal)
    {
        Vector3 n = worldNormal.LengthSquared() > 1e-12f ? Vector3.Normalize(worldNormal) : Vector3.Zero;
        byte C(float v) => (byte)Math.Clamp(MathF.Round((v * 0.5f + 0.5f) * 255), 0, 255);
        return Color.FromRgb(C(n.X), C(-n.Y), C(n.Z));
    }

    private static (int, int, int) PosKey(Vector3 p) => ((int)MathF.Round(p.X * 1000), (int)MathF.Round(p.Y * 1000), (int)MathF.Round(p.Z * 1000));

    public ViewportTool Tool { get; set; } = ViewportTool.Select;

    /// <summary>
    /// Prévia do PS1: imagem de 240 linhas ampliada sem suavizar, vértices em pixels inteiros (o "tremido" do console),
    /// cor de 15 bits, ordem do pintor sem z-buffer (Ordering Table) e faces de costas ocultas (NCLIP).
    /// </summary>
    public bool Ps1Preview { get; set; } = true; // ligada por padrão: o viewport mostra como o PS1 desenha

    /// <summary>
    /// Atmosfera da sala na prévia do PS1: cor de fundo e neblina pela mesma conta da GTE do jogo
    /// (<see cref="Ps1GteDepthQueuing"/>, IR0 do 3º vértice, como o DPCS em room_render.c). Null = sem sala.
    /// </summary>
    public Ps1AtmospherePresets.Preset? Atmosphere { get; set; }

    /// <summary>Caixas da sala e dos portais (ver <see cref="ViewportOverlay"/>).</summary>
    public List<ViewportOverlay> Overlays { get; } = [];

    /// <summary>Mostra ou esconde o texto dos rótulos de overlay (portais, luzes, chegadas), mantendo as caixas.</summary>
    public bool ShowOverlayLabels { get; set; } = true;

    /// <summary>Visão Raio-X de cenário pré-renderizado: mostra pirâmides de câmera, planos 320×240 flutuantes e walkmesh colorido.</summary>
    public bool ModoRaioXPreRender { get; set; }

    /// <summary>Imagem 320×240 ativa (0xAARRGGBB) desenhada atrás da cena quando olhando por uma câmera fixa.</summary>
    public int[]? FundoCameraPixels { get; set; }
    public int FundoCameraLargura { get; set; } = 320;
    public int FundoCameraAltura { get; set; } = 240;

    /// <summary>Opacidade dos painéis pré-renderizados (0..1; &lt; 1 faz fade revelando os oclusores 3D verdes por trás, como no vídeo do Mercado OoT).</summary>
    public float FundoCameraOpacidade { get; set; } = 1f;

    /// <summary>Instância de partícula flipbook 32×32 animada no Viewport 3D.</summary>
    public sealed record ViewportPoeiraParticula(
        Vector3 Pos, Vector3 Vel, float Idade, float Duracao, float EscalaIni, float EscalaFim,
        int QuadroIni, int QuadroFim, byte R, byte G, byte B);

    /// <summary>Partículas flipbook 8×(32×32) ativas no Viewport (poeira Epona, impactos densos, debug magenta).</summary>
    public List<ViewportPoeiraParticula> PoeiraParticulas { get; } = [];

    /// <summary>Guia visual ao vivo da cadeia de tentáculos (nós azuis = procedural sway, amarelos = pose/curl + curva-guia).</summary>
    public (Vector3 WorldBase, Matrix4x4 World, TentaculoCadeia Cadeia)? TentaculoGuiaAtivo { get; set; }

    /// <summary>Máscaras de profundidade (recortes de primeiro plano) da câmera fixa ativa.</summary>
    public IReadOnlyList<FundoMascaraDef>? MascarasCameraAtiva { get; set; }

    /// <summary>Preview de oclusão de boneco (cápsula 1,7 m) sobre o fundo pré-renderizado no PS1.</summary>
    public bool PreviewOclusaoBoneco { get; set; }
    public float PreviewOclusaoZ { get; set; } = 5.0f;

    /// <summary>Configuração do céu OoT / degradê da sala para prévia ao vivo no Viewport 3D.</summary>
    public Ps1Engine.Core.World.WorldSkyDef? SkyConfig { get; set; }

    /// <summary>Hora do dia (0..24) mostrada na prévia do céu OoT.</summary>
    public float SkyPreviewHour { get; set; } = 10f;

    /// <summary>Giro acumulado das nuvens do skybox (em radianos) para animação em tempo real.</summary>
    public float SkyCloudYaw { get; set; }

    /// <summary>Fornece os pixels 320×240 de qualquer câmera fixa para os planos flutuantes do modo Raio-X.</summary>
    public Func<SceneObject, (int[] Pixels, int W, int H)?>? CameraBackdropPreviewLookup { get; set; }

    /// <summary>O fantasma da animação (item 6): segmentos no mundo, em arame, desenhados por cima da cena.</summary>
    public List<(Vector3 A, Vector3 B, Color Cor)> Fantasmas { get; } = [];

    /// <summary>O mapa de calor do robô de QA (item 52a): os ladrilhos no chão, por cima da cena (ver <see cref="CalorMarca"/>).</summary>
    public List<CalorMarca> MapaCalor { get; } = [];

    /// <summary>
    /// Os ladrilhos dos pontos do robô (no espaço do Studio, Y para baixo): o lado é 80% da menor distância entre dois
    /// pontos (de 0,3 a 2 m), 2 cm acima do chão do ponto, na cor do nível.
    /// </summary>
    public static List<CalorMarca> MarcasDoRobo(IReadOnlyList<Ps1Engine.Core.Common.RoboPonto> pontos, Func<Ps1Engine.Core.Common.RoboPonto, string> rotulo)
    {
        float menor = float.MaxValue;
        for (int i = 0; i < pontos.Count && i < 400; i++)
            for (int k = i + 1; k < pontos.Count && k < 400; k++)
            {
                float d = MathF.Max(MathF.Abs(pontos[i].Lugar.X - pontos[k].Lugar.X), MathF.Abs(pontos[i].Lugar.Z - pontos[k].Lugar.Z));
                if (d > 0.01f && d < menor) menor = d;
            }
        float lado = menor == float.MaxValue ? 1f : Math.Clamp(menor * 0.8f, 0.3f, 2f);
        return
        [
            .. pontos.Select(p =>
            {
                var (r, g, b) = Ps1Engine.Core.Common.RoboQa.Cor(p.Nivel);
                return new CalorMarca(p.Lugar - new Vector3(0, 0.02f, 0), lado, Color.FromRgb(r, g, b), rotulo(p));
            }),
        ];
    }

    /// <summary>
    /// A luz por vértice de quem usa o viewport (fora da Prévia PS1, no canal padrão): o item, a normal da face (no
    /// mundo, unitária), o ponto (no mundo) e a cor da face; devolve a cor pintada. A aba 🏠 Cena do PS2 usa para mostrar
    /// a luz pré-calculada como o jogo (item 49c). null = a luz de sempre do viewport.
    /// </summary>
    public Func<ViewportItem, Vector3, Vector3, Color, Color>? VertexLight { get; set; }

    /// <summary>Prévia da cena (editor de cenas): desenhada por cima de tudo, na proporção da tela do PS1 (320x240).</summary>
    public CinemaOverlay? Cinema { get; set; }

    /// <summary>Luz do jogo (room_render.c: LIGHT_X/Y/Z em Q12), usada na prévia do PS1.</summary>
    internal static readonly Vector3 GameLight = new Vector3(1241, -3310, -2069) / 4096f;

    /// <summary>Luz da sala aberta (a Prévia PS1 usa a mesma conta do room_render.c).</summary>
    public Ps1Engine.Core.World.WorldLightDef RoomLight { get; set; } = new();

    /// <summary>
    /// A5: a luz assada da sala aberta (o botão 💡 Luz assada): na Prévia PS1, o cenário sai com a cor de cada canto pela
    /// luz assada (sombras e rebatimento), como o console. null = a luz da sala de sempre.
    /// </summary>
    public Ps1Engine.Core.Luz.LuzAssadaPrevia? LuzAssada { get; set; }

    /// <summary>B4: as faixas de acabamento de uma textura (as linhas de cada uma), para a Prévia PS1; null = sem faixas.</summary>
    public Func<string, IReadOnlyList<(int Y0, int Y1)>>? FaixasDe { get; set; }

    /// <summary>Último quadro: quantos triângulos foram desenhados (para os testes e a barra de status).</summary>
    public int LastDrawnTriangles { get; private set; }
    /// <summary>Transformação interativa em andamento (G/R/S ou arrasto do gizmo), ou null.</summary>
    public TransformSessionBase? Session => _session;

    /// <summary>
    /// Teclas de animação (I, Alt+I, Espaço, setas) tratadas pela janela quando o objeto ativo é de um personagem.
    /// Devolve true se usou a tecla. Só no Modo Objeto.
    /// </summary>
    public Func<Key, KeyModifiers, bool>? AnimationKeyHandler { get; set; }

    /// <summary>B: a próxima arrastada com o botão esquerdo desenha a caixa de seleção.</summary>
    public bool BoxSelectArmed => _boxArmed;

    /// <summary>Arquivos soltos no viewport (arrastar e soltar).</summary>
    public event Action<IReadOnlyList<string>>? FilesDropped;

    /// <summary>O formato do arrastar de um objeto da Produção IA (o texto é o nome da pasta dele em assets/ia).</summary>
    public const string FormatoObjetoIa = "ps1engine/objeto-ia";

    /// <summary>
    /// Um objeto da Produção IA solto em cima de algo do viewport (DT-235): o nome dele e o ponto da cena (o espaço do
    /// Studio) em que o raio do cursor tocou. Solto no vazio, não avisa.
    /// </summary>
    public event Action<string, Vector3>? ObjetoIaSolto;

    /// <summary>
    /// O ponto da cena em que o raio que sai do pixel <paramref name="p"/> toca um objeto (null = nada embaixo). É o que o
    /// soltar de um objeto da Produção IA usa (e o teste da janela).
    /// </summary>
    public Vector3? PontoNaCena(Point p)
    {
        var (o, d) = Camera.Ray((float)p.X, (float)p.Y, W, H);
        return _scene.Pick(o, d, out float dist) != null ? o + d * dist : null;
    }

    /// <summary>Solta o objeto da Produção IA <paramref name="nome"/> no pixel <paramref name="p"/>. true = caiu em algo.</summary>
    public bool SoltarObjetoIa(string nome, Point p)
    {
        if (PontoNaCena(p) is not { } ponto) return false;
        ObjetoIaSolto?.Invoke(nome, ponto);
        return true;
    }

    /// <summary>A câmera mudou (girar, mover, zoom, vista).</summary>
    public event Action? CameraChanged;

    /// <summary>Mensagem para a barra de status (ação feita ou transformação em andamento).</summary>
    public event Action<string>? StatusMessage;

    /// <summary>O objeto encaixou (juntou faces ou alinhou) neste movimento: o Studio toca um som curto (item 44b).</summary>
    public event Action? Encaixou;

    /// <summary>O encaixe pelas caixas e as guias (item 44); Shift+Tab liga e desliga.</summary>
    public bool EncaixeAtivo { get; set; } = true;

    /// <summary>Snap para vértice (V): ao mover, gruda no vértice debaixo do cursor (até 16 px).</summary>
    public bool VertexSnap { get; set; }

    /// <summary>Edição proporcional (O): G/R/S no Modo Edição puxa suavemente os vértices dentro do raio.</summary>
    public bool EdicaoProporcional { get; set; }
    public float RaioProporcional { get; set; } = 0.45f;

    internal Vector3? FindSnapVertex(float mx, float my)
    {
        float bestD2 = 16f * 16f;
        Vector3? best = null;
        if (_scene.Edit is { } e && _scene.EditObject is { } eo)
        {
            HashSet<int> moved = e.AffectedVertices(eo.Mesh);
            Matrix4x4 wm = _scene.WorldMatrix(eo);
            for (int i = 0; i < eo.Mesh.Positions.Count; i++)
            {
                if (moved.Contains(i)) continue;
                Vector3 wp = Vector3.Transform(eo.Mesh.Positions[i], wm);
                ScreenPoint sp = Camera.Project(wp, W, H);
                if (!sp.Visible) continue;
                float d2 = (sp.X - mx) * (sp.X - mx) + (sp.Y - my) * (sp.Y - my);
                if (d2 <= bestD2) { bestD2 = d2; best = wp; }
            }
            return best;
        }
        foreach (SceneObject o in _scene.Objects.Where(x => !x.Hidden && !_scene.IsSelected(x.Id) && x.Kind != ObjectKind.Camera))
        {
            Matrix4x4 wm = _scene.WorldMatrix(o);
            foreach (Vector3 lp in o.Mesh.Positions)
            {
                Vector3 wp = Vector3.Transform(lp, wm);
                ScreenPoint sp = Camera.Project(wp, W, H);
                if (!sp.Visible) continue;
                float d2 = (sp.X - mx) * (sp.X - mx) + (sp.Y - my) * (sp.Y - my);
                if (d2 <= bestD2) { bestD2 = d2; best = wp; }
            }
        }
        return best;
    }

    private bool _encaixouAntes;

    private static readonly IPen GuiaPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0xF9, 0xE2, 0xAF)), 1.2, new ImmutableDashStyle([4, 3], 0));
    private static readonly IPen GuiaExataPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0xA6, 0xE3, 0xA1)), 1.6, new ImmutableDashStyle([4, 3], 0));

    /// <summary>Shift+A: a janela mostra o menu de adicionar na posição do mouse.</summary>
    public event Action<Point>? AddMenuRequested;

    /// <summary>F2: a janela leva o foco para o nome do objeto ativo.</summary>
    public event Action? RenameRequested;

    /// <summary>Ctrl+Espaço: alterna Modo Foco (painéis recolhidos).</summary>
    public event Action? FocusModeRequested;

    public SceneDocument Scene
    {
        get => _scene;
        set
        {
            _scene.Changed -= OnSceneChanged;
            _scene = value ?? new SceneDocument();
            _scene.Changed += OnSceneChanged;
            InvalidateVisual();
        }
    }

    /// <summary>O que está sendo desenhado (objetos visíveis com a matriz de mundo).</summary>
    public IReadOnlyList<ViewportItem> Items =>
        _scene.Objects.Where(o => !o.Hidden)
            .Select(o => new ViewportItem(o.Mesh, _scene.WorldMatrix(o), _scene.IsSelected(o.Id), _scene.ActiveId == o.Id, o.Id, EffectiveTexture(o), o.Material))
            .ToList();

    private ObjectTexture? EffectiveTexture(SceneObject o)
    {
        if (o.Texture != null) return o.Texture;
        if (CharacterRig.RootOf(_scene, o) is { Profile: { } prof } && o.Mesh.Triangles.Any(t => t.Uv != null))
        {
            if (o.Name == "Cabeça" && prof.RostoTextura != null) return new ObjectTexture(prof.RostoTextura);
            if (prof.CorpoTextura != null) return new ObjectTexture(prof.CorpoTextura);
        }
        return null;
    }

    /// <summary>
    /// O que é desenhado junto com a cena sem ser dela (não dá para escolher nem mexer): a sala do outro lado de uma porta
    /// sem tela de carregamento (item 59, na posição em que o jogo a mostra pela abertura).
    /// </summary>
    public List<ViewportItem> ExtraItems { get; } = [];

    private void OnSceneChanged() => InvalidateVisual();

    /// <summary>Enquadra todos os objetos (Home no Blender).</summary>
    public void FrameAll() => FramePoints(Items.SelectMany(i => i.Mesh.Positions.Select(p => Vector3.Transform(p, i.World))).ToList());

    /// <summary>Enquadra uma caixa da cena (o "Ir para" dos editores: uma sala, uma porta, um spawn).</summary>
    public void FrameCaixa(Vector3 min, Vector3 max) => FramePoints([min, max]);

    /// <summary>
    /// O modo de pôr um ponto: o próximo clique esquerdo (sem arrastar) não escolhe objeto; devolve, pelo
    /// <see cref="PontoEscolhido"/>, o ponto da cena embaixo do mouse ou, no vazio, o do chão (Y = 0) e desliga sozinho.
    /// </summary>
    public bool PontoArmado { get; set; }

    /// <summary>Só mostra: os objetos não se movem, giram nem mudam de tamanho (o mapa da aba 👾 Spawns, que não grava a sala).</summary>
    public bool SomenteVer { get; set; }

    /// <summary>
    /// A vista não gira (as vistas fixas Frente, Direita e Topo da tela em 4 vistas, como no Blender): arrastar move a
    /// vista e a roda aproxima; o resto (escolher, G/R/S, Modo Edição) funciona igual.
    /// </summary>
    public bool GiroTravado { get; set; }

    /// <summary>
    /// 07/11 (C3): o Modo Edição (Tab) mexe na malha do objeto. A Cena do PS2 guarda só o nome do modelo de cada objeto: a
    /// malha editada ali sumia ao salvar a sala. Com false, o Tab avisa e manda para a janela de editar a malha do modelo.
    /// </summary>
    public bool EdicaoMalhaLiberada { get; set; } = true;

    /// <summary>Ctrl+Alt+Q: a janela liga ou desliga a tela em 4 vistas.</summary>
    public event Action? QuatroVistasPedidas;

    /// <summary>O ponto do clique no modo <see cref="PontoArmado"/> (o espaço do Studio: Y para baixo).</summary>
    public event Action<Vector3>? PontoEscolhido;

    /// <summary>O clique caiu numa marca com Id (<see cref="ViewportOverlay.Id"/>).</summary>
    public event Action<int>? MarcaClicada;

    /// <summary>O ponto da cena embaixo do pixel ou, no vazio, o do plano do chão (Y = 0); null se o raio não desce até ele.</summary>
    public Vector3? PontoOuChao(Point p)
    {
        if (PontoNaCena(p) is { } v) return v;
        var (o, d) = Camera.Ray((float)p.X, (float)p.Y, W, H);
        if (MathF.Abs(d.Y) < 1e-6f) return null;
        float t = -o.Y / d.Y;
        return t > 0 ? o + d * t : null;
    }

    /// <summary>A marca com Id mais perto do pixel (a cruz do marcador ou o meio da caixa), até 14 pixels; -1 se nenhuma.</summary>
    public int MarcaEm(Point p)
    {
        int achou = -1;
        double melhor = 14;
        foreach (ViewportOverlay o in Overlays)
        {
            if (o.Id < 0) continue;
            Vector3 c = o.Marker ?? (o.Min + o.Max) / 2;
            ScreenPoint s = Camera.Project(c, W, H);
            if (!s.Visible) continue;
            double d = Math.Sqrt((s.X - p.X) * (s.X - p.X) + (s.Y - p.Y) * (s.Y - p.Y));
            if (d < melhor)
            {
                melhor = d;
                achou = o.Id;
            }
        }
        return achou;
    }

    /// <summary>Enquadra os ladrilhos do mapa de calor do robô de QA (item 52a).</summary>
    public void FrameMapaCalor() => FramePoints([.. MapaCalor.SelectMany(m => new[] { m.Centro - new Vector3(m.Lado, 0, m.Lado), m.Centro + new Vector3(m.Lado, -1.5f, m.Lado) })]);

    /// <summary>Enquadra só os selecionados (ponto do numérico no Blender); sem seleção, enquadra tudo.</summary>
    public void FrameSelected()
    {
        var pts = Items.Where(i => i.Selected).SelectMany(i => i.Mesh.Positions.Select(p => Vector3.Transform(p, i.World))).ToList();
        if (pts.Count == 0) FrameAll();
        else FramePoints(pts);
    }

    private void FramePoints(List<Vector3> pts)
    {
        if (pts.Count == 0)
        {
            Camera.Frame(new Vector3(-1, -1, -1), new Vector3(1, 1, 1), Aspect());
        }
        else
        {
            Vector3 min = pts[0], max = pts[0];
            foreach (Vector3 p in pts)
            {
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            Camera.Frame(min, max, Aspect());
        }
        Changed();
    }

    public void SetView(ViewPreset v)
    {
        Camera.SetView(v);
        Changed();
    }

    public void ToggleOrthographic()
    {
        Camera.Orthographic = !Camera.Orthographic;
        Changed();
    }

    private float W => (float)Math.Max(1, Bounds.Width);

    private float H => (float)Math.Max(1, Bounds.Height);

    private float Aspect() => Bounds.Height > 0 ? (float)(Bounds.Width / Bounds.Height) : 1.5f;

    private void Changed()
    {
        InvalidateVisual();
        CameraChanged?.Invoke();
    }

    private void Status(string s) => StatusMessage?.Invoke(s);

    // ------------------------------------------------------------------ transformações (G/R/S e gizmo)

    /// <summary>Começa uma transformação interativa a partir de um ponto da tela (G, R ou S).</summary>
    public bool BeginTransform(TransformMode mode, Point at, AxisLock axis = AxisLock.None, bool fromGizmo = false, Vector3? constraint = null)
    {
        if (_session != null || SomenteVer) return false;
        TransformSessionBase s = _scene.Edit != null
            ? new MeshTransformSession(_scene, Camera, W, H, mode, (float)at.X, (float)at.Y) { ConstraintAxis = constraint }
            : new TransformSession(_scene, Camera, W, H, mode, (float)at.X, (float)at.Y);
        if (!s.HasTargets)
        {
            Status(_scene.Edit != null ? "Nada escolhido: clique num vértice ou numa face primeiro." : "Nada selecionado: clique num objeto primeiro.");
            return false;
        }
        s.EncaixeAtivo = EncaixeAtivo && _scene.Edit == null;
        s.VertexSnap = VertexSnap;
        s.VertexSnapLookup = FindSnapVertex;
        if (s is MeshTransformSession ms) ms.ProportionalRadius = EdicaoProporcional ? RaioProporcional : 0f;
        _encaixouAntes = false;
        if (constraint != null) s.MouseMove((float)at.X, (float)at.Y); // aplica a trava na normal desde o início
        if (axis != AxisLock.None) s.SetLock(axis);
        _session = s;
        _sessionFromGizmo = fromGizmo;
        Status(s.Description);
        InvalidateVisual();
        return true;
    }

    public void ConfirmTransform()
    {
        if (_session == null) return;
        _session.Confirm();
        Status("✔ " + _session.Description);
        bool moveu = _session is TransformSession { Mode: TransformMode.Move };
        _session = null;
        InvalidateVisual();
        if (moveu) ObjetoSolto?.Invoke();
    }

    /// <summary>Um movimento de objeto (G ou arrastar) foi confirmado: a janela confere se é a porta sobre a parede (item 52c).</summary>
    public event Action? ObjetoSolto;

    /// <summary>Clique num objeto (no modo objeto): o objeto e o triângulo dele sob o mouse (o editor de personagem, item 53).</summary>
    public event Action<SceneObject, int>? FaceClicada;

    public void CancelTransform()
    {
        if (_session == null) return;
        _session.Cancel();
        _session = null;
        Status("Transformação cancelada.");
        InvalidateVisual();
    }

    /// <summary>Centro da seleção no mundo (onde o gizmo é desenhado).</summary>
    private Vector3? SelectionPivot()
    {
        if (_scene.Edit is { } e && _scene.EditObject is { } eo)
        {
            HashSet<int> v = e.AffectedVertices(eo.Mesh);
            v.RemoveWhere(i => i >= eo.Mesh.Positions.Count);
            if (v.Count == 0) return null;
            Matrix4x4 wm = _scene.WorldMatrix(eo);
            return v.Aggregate(Vector3.Zero, (acc, i) => acc + Vector3.Transform(eo.Mesh.Positions[i], wm)) / v.Count;
        }
        var sel = _scene.SelectedObjects.Where(o => !o.Hidden).ToList();
        if (sel.Count == 0) return null;
        return sel.Aggregate(Vector3.Zero, (s, o) => s + _scene.WorldPosition(o)) / sel.Count;
    }

    /// <summary>Alça do gizmo sob o mouse (eixo X/Y/Z), ou None.</summary>
    internal AxisLock GizmoHit(Point p)
    {
        if (Tool == ViewportTool.Select || SelectionPivot() is not { } pivot) return AxisLock.None;
        var best = (Axis: AxisLock.None, Dist: 9.0);
        foreach (var (lockAxis, pts) in GizmoShapes(pivot))
        {
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                double d = DistToSegment(p, pts[i], pts[i + 1]);
                if (d < best.Dist) best = (lockAxis, d);
            }
        }
        return best.Axis;
    }

    /// <summary>Linhas (na tela) de cada alça do gizmo da ferramenta ativa.</summary>
    private List<(AxisLock Axis, List<Point> Points)> GizmoShapes(Vector3 pivot)
    {
        var result = new List<(AxisLock, List<Point>)>();
        ScreenPoint c = Camera.Project(pivot, W, H);
        if (!c.Visible) return result;
        float worldLen = GizmoPixels * (Camera.Orthographic ? Camera.WorldPerPixel(H) : Camera.WorldPerPixel(H) * c.Depth / Camera.Distance);
        foreach (var (axis, dir) in new[] { (AxisLock.X, Vector3.UnitX), (AxisLock.Y, Vector3.UnitY), (AxisLock.Z, Vector3.UnitZ) })
        {
            var pts = new List<Point>();
            if (Tool == ViewportTool.Rotate)
            {
                // anel no plano perpendicular ao eixo
                Vector3 a = Math.Abs(dir.X) > 0.5f ? Vector3.UnitY : Vector3.UnitX;
                Vector3 b = Vector3.Cross(dir, a);
                a = Vector3.Cross(b, dir);
                for (int i = 0; i <= 40; i++)
                {
                    float t = i * MathF.PI * 2 / 40;
                    ScreenPoint sp = Camera.Project(pivot + (a * MathF.Cos(t) + b * MathF.Sin(t)) * worldLen * 0.8f, W, H);
                    if (sp.Visible) pts.Add(new Point(sp.X, sp.Y));
                }
            }
            else
            {
                ScreenPoint e = Camera.Project(pivot + dir * worldLen, W, H);
                if (e.Visible)
                {
                    pts.Add(new Point(c.X, c.Y));
                    pts.Add(new Point(e.X, e.Y));
                }
            }
            result.Add((axis, pts));
        }
        return result;
    }

    private static double DistToSegment(Point p, Point a, Point b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, len2 = dx * dx + dy * dy;
        double t = len2 < 1e-9 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2, 0, 1);
        double x = a.X + t * dx - p.X, y = a.Y + t * dy - p.Y;
        return Math.Sqrt(x * x + y * y);
    }

    // ------------------------------------------------------------------ entrada: mouse

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        PointerPointProperties p = e.GetCurrentPoint(this).Properties;
        _rightMouseDown = p.IsRightButtonPressed;
        Point pos = e.GetPosition(this);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift), ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        _lastPointer = pos;

        if (_session != null)
        {
            // durante G/R/S: clique esquerdo confirma, direito cancela (mapa modal do Blender)
            if (p.IsLeftButtonPressed) ConfirmTransform();
            else if (p.IsRightButtonPressed) CancelTransform();
            e.Handled = true;
            return;
        }
        if (Pincel != null && p.IsLeftButtonPressed && !e.KeyModifiers.HasFlag(KeyModifiers.Alt) && Pincel(pos, 0))
        {
            _pincelAtivo = true;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }
        if (PinturaVerticeAtiva && p.IsLeftButtonPressed && !e.KeyModifiers.HasFlag(KeyModifiers.Alt) && PintarVerticeNaTela(pos, checkpoint: true))
        {
            _pintandoVertice = true;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }
        if ((PontoArmado || MarcaEm(pos) >= 0) && p.IsLeftButtonPressed && !shift && !ctrl)
        {
            // o modo de pôr um ponto ou o clique numa marca: o soltar sem arrastar decide (arrastando, gira a vista)
            _drag = DragMode.ClickOrOrbit;
            _pressPoint = pos;
            _pressMoved = false;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }
        if (_boxArmed && p.IsLeftButtonPressed)
        {
            _boxDragging = true;
            _boxStart = _boxEnd = pos;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }
        if (_boxArmed && p.IsRightButtonPressed)
        {
            _boxArmed = false; // botão direito cancela, como no Blender
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (p.IsLeftButtonPressed && !shift && !ctrl && GizmoHit(pos) is var axis && axis != AxisLock.None)
        {
            TransformMode mode = Tool switch { ViewportTool.Rotate => TransformMode.Rotate, ViewportTool.Scale => TransformMode.Scale, _ => TransformMode.Move };
            BeginTransform(mode, pos, axis, fromGizmo: true);
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }
        // IK: apertar num membro de personagem e arrastar leva a ponta dele até o mouse
        if (IkLigado && p.IsLeftButtonPressed && !shift && !ctrl && !SomenteVer && _scene.Edit == null)
        {
            var (ro, rd) = Camera.Ray((float)pos.X, (float)pos.Y, W, H);
            if (_scene.Pick(ro, rd, out _) is { } hit && CharacterPose.ChainFor(_scene, hit) is { } chain)
            {
                SceneObject? effector = hit.Id != chain.Lower.Id ? hit : null;
                Vector3? tip = effector != null ? (CharacterPose.TipWorld(_scene, effector) ?? _scene.WorldPosition(effector)) : CharacterPose.TipWorld(_scene, chain.Lower);
                if (tip is { } tp)
                {
                    _scene.SelectOnly(hit.Id);
                    _ikChain = chain;
                    _ikEffector = effector;
                    _ikPonto = tp;
                    _ikNormal = Camera.Basis().Forward;
                    _ikComecou = false;
                    _drag = DragMode.Ik;
                    _pressPoint = pos;
                    e.Pointer.Capture(this);
                    e.Handled = true;
                    return;
                }
            }
        }
        // arrastar um objeto com o botão esquerdo o move (pelo chão; com Alt, na vertical). Clique sem mexer seleciona.
        if (p.IsLeftButtonPressed && !shift && !ctrl && !SomenteVer && _scene.Edit == null && Tool is ViewportTool.Select or ViewportTool.Move)
        {
            var (ro, rd) = Camera.Ray((float)pos.X, (float)pos.Y, W, H);
            if (_scene.Pick(ro, rd, out _) is { } hit)
            {
                if (!_scene.IsSelected(hit.Id)) _scene.SelectOnly(hit.Id); // já selecionado: arrasta a seleção toda
                _drag = DragMode.ClickOrGrab;
                _grabVertical = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
                _pressPoint = pos;
                _pressMoved = false;
                e.Pointer.Capture(this);
                e.Handled = true;
                return;
            }
        }
        if (p.IsMiddleButtonPressed || p.IsLeftButtonPressed || p.IsRightButtonPressed)
        {
            _drag = shift && !p.IsLeftButtonPressed ? DragMode.Pan
                : ctrl && !p.IsLeftButtonPressed ? DragMode.Zoom
                : p.IsLeftButtonPressed && !ctrl ? DragMode.ClickOrOrbit
                : DragMode.Orbit;
            if (p.IsLeftButtonPressed && shift) _drag = DragMode.ClickOrOrbit; // Shift + clique esquerdo = alternar seleção
            if (p.IsMiddleButtonPressed && shift) _drag = DragMode.Pan;
            if (p.IsMiddleButtonPressed && ctrl) _drag = DragMode.Zoom;
            _pressPoint = pos;
            _pressMoved = false;
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Point pos = e.GetPosition(this);
        if (_pincelAtivo)
        {
            Pincel?.Invoke(pos, 1);
            _lastPointer = pos;
            e.Handled = true;
            return;
        }
        if (_pintandoVertice)
        {
            PintarVerticeNaTela(pos, checkpoint: false);
            _lastPointer = pos;
            e.Handled = true;
            return;
        }
        if (_session != null)
        {
            _session.Snap = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            _session.FineSnap = _session.Snap && e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            _session.MouseMove((float)pos.X, (float)pos.Y);
            AvisarEncaixe();
            Status(_session.Description);
            _lastPointer = pos;
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (_boxDragging)
        {
            _boxEnd = pos;
            _lastPointer = pos;
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (_drag == DragMode.Ik && _ikChain is { } ik)
        {
            _lastPointer = pos;
            if (!_ikComecou && Math.Abs(pos.X - _pressPoint.X) + Math.Abs(pos.Y - _pressPoint.Y) < 4) return;
            var (ro, rd) = Camera.Ray((float)pos.X, (float)pos.Y, W, H);
            float den = Vector3.Dot(rd, _ikNormal);
            if (MathF.Abs(den) < 1e-6f) return;
            Vector3 alvo = ro + rd * (Vector3.Dot(_ikPonto - ro, _ikNormal) / den);
            if (!_ikComecou)
            {
                _scene.Checkpoint("IK " + ik.Lower.Name);
                _ikComecou = true;
            }
            float sobra = CharacterPose.SolveTwoBone(_scene, ik, alvo, _ikEffector);
            _scene.NotifyChanged();
            Status(sobra > 0.005f
                ? string.Create(CultureInfo.InvariantCulture, $"IK {ik.Upper.Name} + {ik.Lower.Name}: o alvo está {sobra:0.00} m além do alcance (o membro estica). I grava a chave.")
                : $"IK {ik.Upper.Name} + {ik.Lower.Name}: a ponta segue o mouse. I grava a chave.");
            e.Handled = true;
            return;
        }
        float dx = (float)(pos.X - _lastPointer.X), dy = (float)(pos.Y - _lastPointer.Y);
        _lastPointer = pos;
        if (_drag == DragMode.None) return;
        if (_drag == DragMode.ClickOrGrab)
        {
            if (Math.Abs(pos.X - _pressPoint.X) + Math.Abs(pos.Y - _pressPoint.Y) < 4) return;
            // passou de 4 pixels: começa a mover a partir de onde apertou (como a alça do gizmo: soltar confirma)
            _drag = DragMode.None;
            if (BeginTransform(TransformMode.Move, _pressPoint, _grabVertical ? AxisLock.Y : AxisLock.PlaneY, fromGizmo: true) && _session != null)
            {
                _session.Snap = e.KeyModifiers.HasFlag(KeyModifiers.Control);
                _session.MouseMove((float)pos.X, (float)pos.Y);
                Status(_session.Description + (_grabVertical ? " · arrastando na vertical (Alt)" : " · arrastando pelo chão (Alt: vertical, Ctrl: encaixa)"));
                InvalidateVisual();
            }
            e.Handled = true;
            return;
        }
        if (_drag == DragMode.ClickOrOrbit)
        {
            if (!_pressMoved && Math.Abs(pos.X - _pressPoint.X) + Math.Abs(pos.Y - _pressPoint.Y) < 4) return;
            _pressMoved = true;
            if (FundoCameraPixels != null) { FundoCameraPixels = null; MascarasCameraAtiva = null; }
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                Camera.Pan(dx, dy, H); // Shift + arrastar com o esquerdo também move a vista
                Changed();
                return;
            }
            if (GiroTravado) Camera.Pan(dx, dy, H); // vista fixa (Frente, Direita, Topo): arrastar move em vez de girar
            else Camera.Orbit(dx, dy);
            Changed();
            e.Handled = true;
            return;
        }
        if (FundoCameraPixels != null && _drag is DragMode.Orbit or DragMode.Pan or DragMode.Zoom && Math.Abs(dx) + Math.Abs(dy) > 1.5f)
        {
            FundoCameraPixels = null;
            MascarasCameraAtiva = null;
        }
        switch (_drag)
        {
            case DragMode.Orbit when GiroTravado: Camera.Pan(dx, dy, H); break;
            case DragMode.Orbit: Camera.Orbit(dx, dy); break;
            case DragMode.Pan: Camera.Pan(dx, dy, H); break;
            case DragMode.Zoom: Camera.Zoom(-dy / 20f); break;
        }
        Changed();
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!e.GetCurrentPoint(this).Properties.IsRightButtonPressed) _rightMouseDown = false;
        if (_pincelAtivo)
        {
            _pincelAtivo = false;
            Pincel?.Invoke(e.GetPosition(this), 2);
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }
        if (_pintandoVertice)
        {
            _pintandoVertice = false;
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }
        if (_drag == DragMode.Ik)
        {
            _drag = DragMode.None;
            _ikChain = null;
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }
        if (_boxDragging)
        {
            _boxDragging = false;
            _boxArmed = false;
            BoxSelect(_boxStart, e.GetPosition(this), deselect: e.KeyModifiers.HasFlag(KeyModifiers.Control));
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }
        if (_session != null && _sessionFromGizmo)
        {
            ConfirmTransform(); // soltar a alça do gizmo confirma
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }
        if (_drag == DragMode.ClickOrOrbit && !_pressMoved && PontoArmado)
        {
            if (PontoOuChao(_pressPoint) is { } ponto)
            {
                PontoArmado = false;
                PontoEscolhido?.Invoke(ponto);
            }
        }
        else if (_drag == DragMode.ClickOrOrbit && !_pressMoved && MarcaEm(_pressPoint) is var marca && marca >= 0)
        {
            MarcaClicada?.Invoke(marca);
        }
        else if (_drag == DragMode.ClickOrOrbit && !_pressMoved)
        {
            ClickSelect(_pressPoint, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        }
        if (_drag == DragMode.ClickOrGrab)
        {
            ClickSelect(_pressPoint, false); // soltou sem arrastar: só seleciona (o objeto de baixo do mouse)
        }
        if (_drag != DragMode.None)
        {
            _drag = DragMode.None;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    /// <summary>Clique: escolhe o objeto sob o mouse (Shift alterna); no vazio, limpa a seleção (como o Blender).</summary>
    public void ClickSelect(Point p, bool shift)
    {
        if (_scene.Edit is { } edit && _scene.EditObject is { } eo)
        {
            if (edit.Mode == MeshSelectMode.Edge)
            {
                // tecla 2: a aresta mais perto do clique (os 2 vértices dela)
                if (ModelagemExtra.Aresta(eo.Mesh, _scene.WorldMatrix(eo), Camera, W, H, (float)p.X, (float)p.Y) is { } ar) edit.PickAresta(ar.A, ar.B, shift);
                else if (!shift) edit.Clear();
                _scene.NotifyChanged();
                Status(EditStatus());
                return;
            }
            int? hitIndex = PickElement(edit, eo, p);
            if (hitIndex is { } hi && (edit.PorVertices ? edit.VerticesOcultos(eo.Mesh).Contains(hi) : edit.Ocultas.Contains(hi))) hitIndex = null;
            if (hitIndex == null)
            {
                if (!shift) edit.Clear();
            }
            else
            {
                edit.Pick(hitIndex.Value, shift);
            }
            _scene.NotifyChanged();
            Status(EditStatus());
            return;
        }
        var (o, d) = Camera.Ray((float)p.X, (float)p.Y, W, H);
        SceneObject? hit = _scene.Pick(o, d, out _);
        if (hit == null)
        {
            if (!shift) _scene.DeselectAll();
            return;
        }
        if (shift) _scene.ToggleSelect(hit.Id);
        else _scene.SelectOnly(hit.Id);
        Status($"Selecionado: {hit.Name}");
        if (FaceClicada != null && MeshPick.Face(hit.Mesh, _scene.WorldMatrix(hit), o, d) is int face) FaceClicada(hit, face);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_session is MeshTransformSession ms && EdicaoProporcional)
        {
            RaioProporcional = Math.Clamp(RaioProporcional * (e.Delta.Y > 0 ? 1.15f : 0.87f), 0.05f, 3.0f);
            ms.ProportionalRadius = RaioProporcional;
            ms.MouseMove((float)_lastPointer.X, (float)_lastPointer.Y);
            Status($"[Proporcional {RaioProporcional:0.00} m] · {ms.Description}");
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (_session != null) return;
        Camera.Zoom((float)e.Delta.Y);
        Changed();
        e.Handled = true;
    }

    // ------------------------------------------------------------------ entrada: teclado

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        bool alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        if (_session == null && e.Key == Key.Escape && _boxArmed)
        {
            _boxArmed = false;
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Tab && shift && !ctrl && !alt)
        {
            EncaixeAtivo = !EncaixeAtivo;
            if (_session != null) _session.EncaixeAtivo = EncaixeAtivo && _scene.Edit == null;
            Status(EncaixeAtivo ? "Encaixe ligado: as faces se juntam a 15 cm e as guias aparecem (Shift+Tab desliga)." : "Encaixe desligado (Shift+Tab liga).");
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (_session == null && e.Key == Key.Q && ctrl && alt && !shift)
        {
            QuatroVistasPedidas?.Invoke(); // Ctrl+Alt+Q, o atalho do Blender para a tela em 4 vistas
            e.Handled = true;
            return;
        }
        if (_session == null && e.Key == Key.Space && ctrl && !shift && !alt)
        {
            FocusModeRequested?.Invoke();
            e.Handled = true;
            return;
        }
        if (_rightMouseDown && _session == null && !ctrl && !alt && e.Key is Key.W or Key.A or Key.S or Key.D or Key.Q or Key.E)
        {
            var (fwd, right, up) = Camera.Basis();
            float step = Math.Max(0.25f, Camera.Distance * 0.08f);
            Vector3 move = e.Key switch
            {
                Key.W => fwd * step,
                Key.S => -fwd * step,
                Key.D => right * step,
                Key.A => -right * step,
                Key.Q => up * step,
                Key.E => -up * step,
                _ => Vector3.Zero,
            };
            Camera.Target += move;
            Changed();
            e.Handled = true;
            return;
        }
        if (_session == null && e.Key == Key.Tab && !ctrl && !alt)
        {
            ToggleEditMode();
            e.Handled = true;
            return;
        }
        e.Handled = _session != null ? ModalKey(e.Key, shift)
            : _scene.Edit != null ? EditModeKey(e.Key, ctrl, shift, alt) || ObjectModeKey(e.Key, ctrl, shift, alt)
            : ObjectModeKey(e.Key, ctrl, shift, alt);
    }

    /// <summary>Teclas durante G/R/S (mapa "Transform Modal Map" do Blender).</summary>
    private bool ModalKey(Key key, bool shift)
    {
        TransformSessionBase s = _session!;
        switch (key)
        {
            case Key.Enter or Key.Space: ConfirmTransform(); return true;
            case Key.Escape: CancelTransform(); return true;
            case Key.X: s.SetLock(shift ? AxisLock.PlaneX : AxisLock.X); break;
            case Key.Y: s.SetLock(shift ? AxisLock.PlaneY : AxisLock.Y); break;
            case Key.Z: s.SetLock(shift ? AxisLock.PlaneZ : AxisLock.Z); break;
            case Key.V when !shift:
                VertexSnap = !VertexSnap;
                s.VertexSnap = VertexSnap;
                s.MouseMove((float)_lastPointer.X, (float)_lastPointer.Y);
                break;
            case Key.G or Key.R or Key.S:
                // trocar de modo no meio (G→R etc.): cancela e começa o outro no mesmo ponto (a trava da normal sai)
                TransformMode next = key == Key.G ? TransformMode.Move : key == Key.R ? TransformMode.Rotate : TransformMode.Scale;
                CancelTransform();
                BeginTransform(next, _lastPointer);
                return true;
            case Key.Back: s.Type('\b'); break;
            case Key.OemMinus or Key.Subtract: s.Type('-'); break;
            case Key.OemPeriod or Key.Decimal or Key.OemComma: s.Type('.'); break;
            default:
                char? digit = key switch
                {
                    >= Key.D0 and <= Key.D9 => (char)('0' + (key - Key.D0)),
                    >= Key.NumPad0 and <= Key.NumPad9 => (char)('0' + (key - Key.NumPad0)),
                    _ => null,
                };
                if (digit is not { } d) return false;
                s.Type(d);
                break;
        }
        Status(s.Description);
        InvalidateVisual();
        return true;
    }

    // ------------------------------------------------------------------ Modo Edição (Tab)

    /// <summary>Tab: entra/sai do Modo Edição do objeto ativo.</summary>
    public bool ToggleEditMode()
    {
        if (!EdicaoMalhaLiberada && _scene.Edit == null)
        {
            Status("✏ Aqui a malha não se edita: use ✏ Editar malha do modelo (a sala guarda só o nome do modelo).");
            return false;
        }
        if (_scene.Edit != null)
        {
            _scene.ExitEditMode();
            Status("Modo Objeto.");
            return true;
        }
        if (_scene.EnterEditMode())
        {
            Status("Modo Edição: " + _scene.EditObject!.Name + " — 1 vértices, 3 faces; Tab volta ao Modo Objeto.");
            return true;
        }
        Status("Para editar a malha, clique num objeto (câmeras não têm malha do jogo).");
        return false;
    }

    /// <summary>1 / 3: modo de seleção (a seleção é convertida, como no Blender).</summary>
    public void SetSelectMode(MeshSelectMode mode)
    {
        if (_scene.Edit is not { } e || _scene.EditObject is not { } o) return;
        e.SetMode(mode, o.Mesh);
        _scene.NotifyChanged();
        Status(EditStatus());
    }

    /// <summary>Texto do Modo Edição para a tela e a barra de status.</summary>
    public string EditStatus()
    {
        if (_scene.Edit is not { } e || _scene.EditObject is not { } o) return string.Empty;
        string mode = e.Mode switch { MeshSelectMode.Vertex => "Vértice", MeshSelectMode.Edge => "Aresta", _ => "Face" };
        return $"Modo Edição · {o.Name} · {mode} · escolhidos: {e.Count} · {o.Mesh.Positions.Count} vértices, {o.Mesh.Triangles.Count} triângulos";
    }

    private int? PickElement(MeshEditState e, SceneObject o, Point p)
    {
        Matrix4x4 world = _scene.WorldMatrix(o);
        if (e.PorVertices) return MeshPick.Vertex(o.Mesh, world, Camera, W, H, (float)p.X, (float)p.Y);
        var (ro, rd) = Camera.Ray((float)p.X, (float)p.Y, W, H);
        return MeshPick.Face(o.Mesh, world, ro, rd);
    }

    /// <summary>B: caixa de seleção (Modo Edição: vértices/faces visíveis; Modo Objeto: objetos com a origem dentro).</summary>
    public void BoxSelect(Point a, Point b, bool deselect = false)
    {
        if (_scene.Edit is { } e && _scene.EditObject is { } o)
        {
            List<int> hits = MeshPick.InRect(o.Mesh, _scene.WorldMatrix(o), Camera, W, H, e.Mode, (float)a.X, (float)a.Y, (float)b.X, (float)b.Y);
            HashSet<int> set = e.PorVertices ? e.Vertices : e.Faces;
            if (deselect) set.ExceptWith(hits);
            else set.UnionWith(hits);
            _scene.NotifyChanged();
            Status(EditStatus());
            return;
        }
        var r = new Rect(a, b).Normalize();
        foreach (SceneObject obj in _scene.Objects.Where(x => !x.Hidden))
        {
            ScreenPoint sp = Camera.Project(_scene.WorldPosition(obj), W, H);
            if (!sp.Visible || !r.Contains(new Point(sp.X, sp.Y))) continue;
            if (_scene.IsSelected(obj.Id) == deselect) _scene.ToggleSelect(obj.Id);
        }
        _scene.NotifyChanged();
    }

    /// <summary>Direção da vista no espaço do objeto em edição (para "criar face" ficar de frente).</summary>
    private Vector3 LocalViewForward(SceneObject o)
    {
        Matrix4x4.Invert(_scene.WorldMatrix(o), out Matrix4x4 inv);
        Vector3 f = Vector3.TransformNormal(Camera.Basis().Forward, inv);
        return f.LengthSquared() > 1e-12f ? Vector3.Normalize(f) : Vector3.UnitZ;
    }

    /// <summary>Operação de malha com mensagem (o que foi feito, ou por que não).</summary>
    public bool MeshCommand(string label, Func<SceneMesh, MeshEditState, SceneMesh?> op, string whenNothing)
    {
        bool ok = _scene.ApplyMeshEdit(label, op);
        Status(ok ? $"✔ {label} · " + EditStatus() : whenNothing);
        return ok;
    }

    /// <summary>E: extruda e já move ao longo da normal (como o Blender); Esc deixa a parte nova no lugar.</summary>
    public bool ExtrudeAndMove(Point at)
    {
        if (_scene.EditObject is not { } o) return false;
        Vector3 n = default;
        if (!MeshCommand("Extrudar", (m, s) => MeshOps.Extrude(m, s, out n), "Extrudar: escolha faces, arestas ou vértices."))
        {
            return false;
        }
        Matrix4x4.Invert(_scene.WorldMatrix(o), out Matrix4x4 inv);
        Vector3 wn = Vector3.TransformNormal(n, Matrix4x4.Transpose(inv));
        return BeginTransform(TransformMode.Move, at, constraint: wn.LengthSquared() > 1e-12f ? Vector3.Normalize(wn) : null);
    }

    /// <summary>Largura do chanfro (Ctrl+B), em metros do objeto.</summary>
    public float LarguraChanfro { get; set; } = 0.1f;

    /// <summary>Quanto o inset (I) encolhe a região para o centro (0,01 a 0,95).</summary>
    public float FracaoInset { get; set; } = 0.25f;

    /// <summary>Ctrl+B: chanfra as arestas escolhidas.</summary>
    public bool Chanfrar()
    {
        string? motivo = null;
        bool ok = _scene.ApplyMeshEdit("Chanfro", (m, s) => ModelagemExtra.Chanfrar(m, s, LarguraChanfro, out motivo));
        Status(ok ? "✔ Chanfro · " + EditStatus() : motivo ?? "Chanfro: escolha arestas.");
        return ok;
    }

    /// <summary>Ctrl+R: o corte em laço pela aresta escolhida (os vértices novos ficam escolhidos para mover com G).</summary>
    public bool CorteEmLaco() =>
        MeshCommand("Corte em laço", (m, s) => ModelagemExtra.CorteEmLaco(m, s), "Corte em laço (Ctrl+R): escolha uma aresta só (tecla 2) de uma malha de quadrados.");

    /// <summary>I: inset das faces escolhidas.</summary>
    public bool Inset() =>
        MeshCommand("Inset", (m, s) => ModelagemExtra.Inset(m, s, FracaoInset), "Inset (I): escolha faces com borda (uma malha fechada inteira não tem).");

    /// <summary>K: corta as arestas escolhidas no meio em qualquer malha triangulada.</summary>
    public bool CortarAresta() =>
        MeshCommand("Cortar aresta", ModelagemExtra.CortarAresta, "Cortar aresta (K): escolha arestas (ou 2 vértices ligados) para dividir no meio.");

    /// <summary>Ponte (Bridge): liga 2 arestas ou 2 faces opostas.</summary>
    public bool Ponte() =>
        MeshCommand("Ponte", ModelagemExtra.Ponte, "Ponte: escolha 2 arestas disjuntas (ou 2 faces opostas com mesmo contorno).");

    /// <summary>P: separa as faces escolhidas num objeto novo.</summary>
    public bool Separar()
    {
        SceneObject? n = _scene.SepararEdicao();
        Status(n != null ? $"✔ Separado: '{n.Name}' · " + EditStatus() : "Separar (P): escolha parte das faces (não a malha inteira).");
        return n != null;
    }

    public bool FillSelection() => _scene.EditObject is { } o &&
        MeshCommand("Criar face", (m, s) => MeshOps.Fill(m, s, LocalViewForward(o)), "Criar face (F): escolha 3 ou 4 vértices que ainda não tenham face.");

    /// <summary>Teclas do Modo Edição; o que não for daqui cai nas do Modo Objeto (vistas, desfazer...).</summary>
    private bool EditModeKey(Key key, bool ctrl, bool shift, bool alt)
    {
        Point at = Bounds.Contains(_lastPointer) ? _lastPointer : new Point(W / 2, H / 2);
        MeshEditState e = _scene.Edit!;
        SceneObject? o = _scene.EditObject;
        if (o == null) return false;
        switch (key)
        {
            case Key.D1 when !ctrl && !alt: SetSelectMode(MeshSelectMode.Vertex); break;
            case Key.D3 when !ctrl && !alt: SetSelectMode(MeshSelectMode.Face); break;
            case Key.D2 when !ctrl && !alt: SetSelectMode(MeshSelectMode.Edge); break;
            case Key.B when ctrl: Chanfrar(); break;
            case Key.R when ctrl: CorteEmLaco(); break;
            case Key.I when !ctrl && !alt: Inset(); break;
            case Key.K when !ctrl && !alt: CortarAresta(); break;
            case Key.P when !ctrl && !alt: Separar(); break;
            case Key.V when !ctrl && !alt && !shift:
                VertexSnap = !VertexSnap;
                Status(VertexSnap ? "Snap de vértice ligado (V desliga)." : "Snap de vértice desligado.");
                InvalidateVisual();
                break;
            case Key.H when alt:
                e.Ocultas.Clear();
                _scene.NotifyChanged();
                break;
            case Key.H when !ctrl:
                e.Ocultar(o.Mesh, outras: shift);
                _scene.NotifyChanged();
                break;
            case Key.G when !ctrl && !alt: BeginTransform(TransformMode.Move, at); break;
            case Key.O when !ctrl && !alt:
                EdicaoProporcional = !EdicaoProporcional;
                Status(EdicaoProporcional ? $"🎯 Edição proporcional ligada (raio {RaioProporcional:0.00} m; roda ajusta durante G/R/S)." : "Edição proporcional desligada.");
                InvalidateVisual();
                break;
            case Key.S when alt && !ctrl:
                MeshCommand(shift ? "Afinar" : "Engrossar", (m, st) => ModelagemOrganica.Inflar(m, st, shift ? -0.03f : 0.03f), "Nada para inflar.");
                break;
            case Key.R when !ctrl && !alt: BeginTransform(TransformMode.Rotate, at); break;
            case Key.S when !ctrl && !alt: BeginTransform(TransformMode.Scale, at); break;
            case Key.E when !ctrl && !alt: ExtrudeAndMove(at); break;
            case Key.F when !ctrl && !alt: FillSelection(); break;
            case Key.M when !ctrl && !alt:
                MeshCommand("Mesclar no centro", MeshOps.MergeAtCenter, "Mesclar (M): escolha 2 ou mais vértices.");
                break;
            case Key.X or Key.Delete when !ctrl:
                MeshCommand("Apagar", MeshOps.Delete, "Nada escolhido para apagar.");
                break;
            case Key.D when shift:
                if (MeshCommand("Duplicar", MeshOps.Duplicate, "Duplicar: escolha faces.")) BeginTransform(TransformMode.Move, at);
                break;
            case Key.N when alt: MeshCommand("Virar normais", MeshOps.Flip, "Virar: escolha faces."); break;
            case Key.A when alt:
                e.Clear();
                _scene.NotifyChanged();
                break;
            case Key.A when !ctrl && !shift:
                e.SelectAll(o.Mesh);
                _scene.NotifyChanged();
                break;
            case Key.I when ctrl:
                e.Invert(o.Mesh);
                _scene.NotifyChanged();
                break;
            case Key.L when ctrl:
                MeshOps.SelectLinked(o.Mesh, e);
                _scene.NotifyChanged();
                break;
            case Key.L when !alt:
            {
                // L: o que está ligado ao elemento sob o mouse
                MeshEditState probe = e.Clone();
                if (PickElement(probe, o, at) is not { } hit)
                {
                    Status("L: aponte para a malha.");
                    break;
                }
                int seed = e.PorVertices ? hit : o.Mesh.Triangles[hit].I0;
                MeshOps.SelectLinked(o.Mesh, e, seed);
                _scene.NotifyChanged();
                break;
            }
            case Key.Decimal or Key.OemPeriod:
                if (SelectionPivot() is { } piv)
                {
                    Camera.Target = piv;
                    Changed();
                }
                break;
            case Key.H or Key.P when !ctrl:
                return true; // não deixa cair no Modo Objeto
            default: return false;
        }
        Status(EditStatus());
        InvalidateVisual();
        return true;
    }

    /// <summary>Teclas do Modo Objeto (fora de uma transformação).</summary>
    private bool ObjectModeKey(Key key, bool ctrl, bool shift, bool alt)
    {
        Point at = Bounds.Contains(_lastPointer) ? _lastPointer : new Point(W / 2, H / 2);
        if (_scene.Edit == null && AnimationKeyHandler is { } anim)
        {
            KeyModifiers mods = (ctrl ? KeyModifiers.Control : 0) | (shift ? KeyModifiers.Shift : 0) | (alt ? KeyModifiers.Alt : 0);
            if (anim(key, mods)) return true;
        }
        switch (key)
        {
            case Key.NumPad1 or Key.D1: SetView(ctrl ? ViewPreset.Back : ViewPreset.Front); break;
            case Key.NumPad3 or Key.D3: SetView(ctrl ? ViewPreset.Left : ViewPreset.Right); break;
            case Key.NumPad7 or Key.D7: SetView(ctrl ? ViewPreset.Bottom : ViewPreset.Top); break;
            case Key.NumPad5 or Key.D5: ToggleOrthographic(); break;
            case Key.Home: FrameAll(); break;
            case Key.Decimal or Key.OemPeriod: FrameSelected(); break;
            case Key.Add or Key.OemPlus: Camera.Zoom(1); Changed(); break;
            case Key.Subtract or Key.OemMinus: Camera.Zoom(-1); Changed(); break;
            case Key.G when !ctrl && !alt: BeginTransform(TransformMode.Move, at); break;
            case Key.O when !ctrl && !alt:
                EdicaoProporcional = !EdicaoProporcional;
                Status(EdicaoProporcional ? $"🎯 Edição proporcional ligada (raio {RaioProporcional:0.00} m; roda ajusta durante G/R/S)." : "Edição proporcional desligada.");
                InvalidateVisual();
                break;
            case Key.S when alt && !ctrl:
                MeshCommand(shift ? "Afinar" : "Engrossar", (m, st) => ModelagemOrganica.Inflar(m, st, shift ? -0.03f : 0.03f), "Nada para inflar.");
                break;
            case Key.R when !ctrl && !alt: BeginTransform(TransformMode.Rotate, at); break;
            case Key.S when !ctrl && !alt: BeginTransform(TransformMode.Scale, at); break;
            case Key.D when shift:
                if (_scene.DuplicateSelected().Count > 0) BeginTransform(TransformMode.Move, at); // Shift+D: duplica e já move
                break;
            case Key.X or Key.Delete when !ctrl:
                int n = _scene.DeleteSelected();
                Status(n > 0 ? $"{n} objeto(s) apagado(s)." : "Nada selecionado para apagar.");
                break;
            case Key.B when !ctrl && !alt:
                _boxArmed = true;
                Status("Caixa de seleção: arraste com o botão esquerdo (Ctrl ao soltar tira da seleção; botão direito ou Esc cancela).");
                InvalidateVisual();
                break;
            case Key.A when shift: AddMenuRequested?.Invoke(at); break;
            case Key.A when alt: _scene.DeselectAll(); break;
            case Key.A when !ctrl: _scene.SelectAll(); break;
            case Key.I when ctrl: _scene.InvertSelection(); break;
            case Key.H when alt: _scene.RevealAll(); break;
            case Key.H: _scene.HideSelected(unselected: shift); break;
            case Key.P when ctrl: Status(_scene.ParentSelectedToActive() ? "Pai definido (o ativo é o pai)." : "Selecione os filhos e, por último, o pai."); break;
            case Key.P when alt: _scene.ClearParentOfSelected(); break;
            case Key.J when ctrl: Status(_scene.JoinSelected() is { } joined ? $"✔ Objetos unidos em '{joined.Name}'." : "Unir (Ctrl+J): selecione 2 ou mais objetos (e um ativo que não seja câmera/personagem)."); break;
            case Key.V when !ctrl && !alt && !shift:
                VertexSnap = !VertexSnap;
                Status(VertexSnap ? "Snap de vértice ligado (V desliga)." : "Snap de vértice desligado.");
                InvalidateVisual();
                break;
            case Key.Z when ctrl && shift: Status(_scene.Redo() is { } r ? $"Refeito: {r}" : "Nada para refazer."); break;
            case Key.Z when ctrl: Status(_scene.Undo() is { } u ? $"Desfeito: {u}" : "Nada para desfazer."); break;
            case Key.Y when ctrl: Status(_scene.Redo() is { } r2 ? $"Refeito: {r2}" : "Nada para refazer."); break;
            case Key.F2: RenameRequested?.Invoke(); break;
            default: return false;
        }
        return true;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (e.Data.Get(FormatoObjetoIa) is string nome)
        {
            if (!SoltarObjetoIa(nome, e.GetPosition(this))) Status("Solte o objeto em cima do personagem (perto do encaixe).");
            return;
        }
        var files = e.Data.GetFiles()?.Select(f => f.TryGetLocalPath()).Where(p => p != null).Cast<string>().ToList();
        if (files is { Count: > 0 }) FilesDropped?.Invoke(files);
    }

    // ------------------------------------------------------------------ desenho

    /// <summary>Tempo (ms) do último desenho do viewport (malhas, grade, gizmos e textos), medido aqui dentro.</summary>
    public double LastRenderMilliseconds { get; private set; }

    // ---- espelhos: as vistas fixas da tela em 4 vistas (QuatroVistas.cs) seguem esta vista no jeito de desenhar e na cena
    private readonly List<Viewport3DControl> _espelhos = [];

    /// <summary>Liga uma vista que desenha a mesma cena do mesmo jeito que esta (só a câmera é dela).</summary>
    public void LigarEspelho(Viewport3DControl v)
    {
        _espelhos.Add(v);
        v.CopiarAparencia(this);
    }

    /// <summary>Solta as vistas ligadas por <see cref="LigarEspelho"/> (elas largam a cena desta vista).</summary>
    public void SoltarEspelhos()
    {
        foreach (Viewport3DControl v in _espelhos)
        {
            v.Scene = new SceneDocument();
            v.AnimationKeyHandler = null;
        }
        _espelhos.Clear();
    }

    private bool AparenciaDiferente(Viewport3DControl p) =>
        !ReferenceEquals(Scene, p.Scene) || Shading != p.Shading || Channel != p.Channel || WireColor != p.WireColor
        || SingleSided != p.SingleSided || Dithering != p.Dithering || Tool != p.Tool || TextureLookup != p.TextureLookup
        || LuzAssada != p.LuzAssada || EixosPs2 != p.EixosPs2 || SomenteVer != p.SomenteVer || AnimationKeyHandler != p.AnimationKeyHandler
        || Overlays.Count != p.Overlays.Count || !Overlays.SequenceEqual(p.Overlays);

    private void CopiarAparencia(Viewport3DControl p)
    {
        if (!ReferenceEquals(Scene, p.Scene)) Scene = p.Scene;
        Shading = p.Shading;
        Channel = p.Channel;
        WireColor = p.WireColor;
        SingleSided = p.SingleSided;
        Dithering = p.Dithering;
        Tool = p.Tool;
        TextureLookup = p.TextureLookup;
        LuzAssada = p.LuzAssada;
        EixosPs2 = p.EixosPs2;
        SomenteVer = p.SomenteVer;
        AnimationKeyHandler = p.AnimationKeyHandler;
        Overlays.Clear();
        Overlays.AddRange(p.Overlays);
    }

    public override void Render(DrawingContext context)
    {
        foreach (Viewport3DControl v in _espelhos)
        {
            if (!v.AparenciaDiferente(this)) continue;
            v.CopiarAparencia(this);
            v.InvalidateVisual();
        }
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        RenderScene(context);
        LastRenderMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    private void RenderScene(DrawingContext context)
    {
        DrawingContext ctx = context;
        float w = (float)Bounds.Width, h = (float)Bounds.Height;
        if (w < 2 || h < 2) return;
        if (Ps1Preview && Atmosphere is { } atmo)
        {
            // fundo da sala no jogo: a cor da atmosfera (a mesma da limpeza de tela)
            ctx.FillRectangle(new ImmutableSolidColorBrush(Color.FromRgb(atmo.R, atmo.G, atmo.B)), new Rect(0, 0, w, h));
        }
        else
        {
            ctx.FillRectangle(BackTop, new Rect(0, 0, w, h / 2));
            ctx.FillRectangle(BackBottom, new Rect(0, h / 2, w, h / 2));
            DrawGrid(ctx, w, h);
        }
        IReadOnlyList<ViewportItem> items = ExtraItems.Count == 0 ? Items : [.. Items, .. ExtraItems];
        DrawMeshes(ctx, items, w, h);
        DrawMapaCalor(ctx, w, h);
        DrawOverlays(ctx, w, h);
        if (_scene.Edit != null) DrawEditPoints(ctx, w, h);
        else DrawOrigins(ctx, items, w, h);
        DrawGuias(ctx, w, h);
        DrawFantasmas(ctx, w, h);
        DrawGizmo(ctx);
        DrawBox(ctx);
        DrawAxisGizmo(ctx, h);
        DrawOverlayText(ctx, items, w, h);
        if (Cinema is { } cin) DrawCinema(ctx, cin, w, h);
        DrawTentaculoGuia(ctx, w, h);
    }

    private void DrawTentaculoGuia(DrawingContext ctx, float w, float h)
    {
        if (TentaculoGuiaAtivo is not var (_, wm, chain)) return;
        var (fwd, right, up) = Camera.Basis();
        var proj = new FrameProjector
        {
            Eye = Camera.Eye, F = fwd, R = right, U = up, Orthographic = Camera.Orthographic,
            Focal = h / 2f / MathF.Tan(Camera.FovYDegrees * MathF.PI / 360f),
            Ortho = h / (Camera.WorldPerPixel(h) * h), Cx = w / 2f, Cy = h / 2f, Near = Camera.NearPlane,
        };
        bool ProjectPt(Vector3 local, out Point p)
        {
            Vector3 wp = Vector3.Transform(local, wm);
            ViewVertex vv = proj.View(wp);
            if (!proj.Orthographic && vv.Z < proj.Near) { p = default; return false; }
            var (sx, sy, _) = proj.Screen(vv);
            p = new Point(sx, sy);
            return sx >= -40 && sx <= w + 40 && sy >= -40 && sy <= h + 40;
        }
        var dashPen = new Pen(new SolidColorBrush(Color.Parse("#A6ADC8")), 1.4, new DashStyle([4, 4], 0));
        for (int i = 0; i + 1 < chain.GuiaAlvo.Length; i++)
        {
            if (ProjectPt(chain.GuiaAlvo[i], out Point ga) && ProjectPt(chain.GuiaAlvo[i + 1], out Point gb))
                ctx.DrawLine(dashPen, ga, gb);
        }
        var blueBrush = new ImmutableSolidColorBrush(Color.Parse("#58B4FF"));
        var yellowBrush = new ImmutableSolidColorBrush(Color.Parse("#F9C74F"));
        var linePen = new Pen(new SolidColorBrush(Color.Parse("#CDD6F4")), 1.6);
        for (int i = 0; i < chain.Pontos.Length; i++)
        {
            if (!ProjectPt(chain.Pontos[i], out Point p)) continue;
            if (i > 0 && ProjectPt(chain.Pontos[i - 1], out Point prev)) ctx.DrawLine(linePen, prev, p);
            ctx.DrawRectangle(chain.EhPosePreset[i] ? yellowBrush : blueBrush, null, new Rect(p.X - 3.5, p.Y - 3.5, 7, 7));
        }
    }

    /// <summary>A tela do PS1 (4:3) no meio do Viewport, com fade, faixas de cinema e legenda como o cutscene.c desenha.</summary>
    private static void DrawCinema(DrawingContext ctx, CinemaOverlay c, float w, float h)
    {
        // área da tela do jogo (4:3) centrada; fora dela, escurecido
        float sh = Math.Min(h, w * 3 / 4), sw = sh * 4 / 3, sx = (w - sw) / 2, sy = (h - sh) / 2;
        var outside = new ImmutableSolidColorBrush(Color.FromArgb(170, 0, 0, 0));
        if (sx > 0)
        {
            ctx.FillRectangle(outside, new Rect(0, 0, sx, h));
            ctx.FillRectangle(outside, new Rect(sx + sw, 0, w - sx - sw, h));
        }
        if (sy > 0)
        {
            ctx.FillRectangle(outside, new Rect(sx, 0, sw, sy));
            ctx.FillRectangle(outside, new Rect(sx, sy + sh, sw, h - sy - sh));
        }
        float k = sh / 240f; // pixels do Viewport por linha do PS1
        if (c.Fade > 0)
        {
            byte a = (byte)Math.Clamp(c.Fade * 255, 0, 255);
            ctx.FillRectangle(new ImmutableSolidColorBrush(c.FadeWhite ? Color.FromArgb(a, 255, 255, 255) : Color.FromArgb(a, 0, 0, 0)), new Rect(sx, sy, sw, sh));
        }
        if (c.Letterbox)
        {
            ctx.FillRectangle(Brushes.Black, new Rect(sx, sy, sw, 28 * k));
            ctx.FillRectangle(Brushes.Black, new Rect(sx, sy + 212 * k, sw, 28 * k));
        }
        // legenda: fonte da BIOS (8 px por linha), começando na linha 20 do texto (y = 16 + 20 x 8)
        var lines = new List<string>();
        if (!string.IsNullOrEmpty(c.Speaker)) lines.Add(" " + c.Speaker + ":");
        lines.AddRange(c.Lines.Select(l => " " + l));
        float ty = sy + (16 + 20 * 8) * k;
        foreach (string l in lines)
        {
            var ft = new FormattedText(l, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Consolas"), 8 * k, Brushes.White);
            ctx.DrawText(ft, new Point(sx + 16 * k, ty));
            ty += 8 * k;
        }
        if (c.Caption.Length > 0)
        {
            ctx.DrawText(new FormattedText(c.Caption, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11, new ImmutableSolidColorBrush(Color.Parse("#F38BA8"))),
                new Point(sx + 6, sy + 6));
        }
    }

    private void DrawGrid(DrawingContext ctx, float w, float h)
    {
        // espaçamento adaptativo (potência de 10) para manter ~20 linhas visíveis em volta do alvo
        float step = MathF.Pow(10, MathF.Round(MathF.Log10(Math.Max(Camera.Distance, 0.01f) / 10f)));
        int n = 20;
        float cx = MathF.Round(Camera.Target.X / step) * step, cz = MathF.Round(Camera.Target.Z / step) * step;
        for (int i = -n; i <= n; i++)
        {
            float x = cx + i * step, z = cz + i * step;
            bool xAxis = Math.Abs(z) < step * 0.01f, zAxis = Math.Abs(x) < step * 0.01f;
            IPen pz = zAxis ? new Pen(new SolidColorBrush(AxisZ), 1.5) : (i % 10 == 0 ? GridMajorPen : GridPen);
            IPen px = xAxis ? new Pen(new SolidColorBrush(AxisX), 1.5) : (i % 10 == 0 ? GridMajorPen : GridPen);
            DrawSegment(ctx, new Vector3(x, 0, cz - n * step), new Vector3(x, 0, cz + n * step), pz, w, h);
            DrawSegment(ctx, new Vector3(cx - n * step, 0, z), new Vector3(cx + n * step, 0, z), px, w, h);
        }
    }

    /// <summary>Segmento 3D recortado no plano próximo da câmera.</summary>
    /// <summary>As guias do encaixe (item 44b): tracejadas, amarelas perto do alinhamento e verdes no exato.</summary>
    private void DrawFantasmas(DrawingContext ctx, float w, float h)
    {
        if (Fantasmas.Count == 0) return;
        var pens = new Dictionary<Color, Pen>();
        foreach (var (a, b, cor) in Fantasmas)
        {
            if (!pens.TryGetValue(cor, out Pen? pen)) pens[cor] = pen = new Pen(new SolidColorBrush(cor), 1);
            DrawSegment(ctx, a, b, pen, w, h);
        }
    }

    private void DrawGuias(DrawingContext ctx, float w, float h)
    {
        if (_session == null) return;
        foreach (GuiaEncaixe g in _session.Guias) DrawSegment(ctx, g.A, g.B, g.Exata ? GuiaExataPen : GuiaPen, w, h);
    }

    /// <summary>O som curto quando o objeto passa a encaixar.</summary>
    private void AvisarEncaixe()
    {
        bool agora = _session?.Encaixou ?? false;
        if (agora && !_encaixouAntes) Encaixou?.Invoke();
        _encaixouAntes = agora;
    }

    private void DrawSegment(DrawingContext ctx, Vector3 a, Vector3 b, IPen pen, float w, float h)
    {
        var (f, _, _) = Camera.Basis();
        float near = Camera.NearPlane * 2;
        float da = Vector3.Dot(a - Camera.Eye, f), db = Vector3.Dot(b - Camera.Eye, f);
        if (!Camera.Orthographic)
        {
            if (da < near && db < near) return;
            if (da < near) a = Vector3.Lerp(a, b, (near - da) / (db - da));
            else if (db < near) b = Vector3.Lerp(b, a, (near - db) / (da - db));
        }
        ScreenPoint pa = Camera.Project(a, w, h), pb = Camera.Project(b, w, h);
        if (!pa.Visible || !pb.Visible) return;
        // corta na borda da tela: perto da câmera a linha projetada fica com milhares de pixels (e o tracejado das
        // caixas virava milhares de traços fora da tela a cada quadro, deixando o zoom lento)
        if (ClipToRect(pa.X, pa.Y, pb.X, pb.Y, -2, -2, w + 2, h + 2) is { } c)
        {
            ctx.DrawLine(pen, new Point(c.X0, c.Y0), new Point(c.X1, c.Y1));
        }
    }

    /// <summary>Recorte de segmento num retângulo (Liang–Barsky); null se fica todo fora.</summary>
    internal static (float X0, float Y0, float X1, float Y1)? ClipToRect(float x0, float y0, float x1, float y1, float minX, float minY, float maxX, float maxY)
    {
        float t0 = 0, t1 = 1, dx = x1 - x0, dy = y1 - y0;
        bool Edge(float p, float q, ref float a, ref float b)
        {
            if (p == 0) return q >= 0;
            float r = q / p;
            if (p < 0)
            {
                if (r > b) return false;
                if (r > a) a = r;
            }
            else
            {
                if (r < a) return false;
                if (r < b) b = r;
            }
            return true;
        }
        if (!Edge(-dx, x0 - minX, ref t0, ref t1) || !Edge(dx, maxX - x0, ref t0, ref t1) ||
            !Edge(-dy, y0 - minY, ref t0, ref t1) || !Edge(dy, maxY - y0, ref t0, ref t1))
        {
            return null;
        }
        return (x0 + t0 * dx, y0 + t0 * dy, x0 + t1 * dx, y0 + t1 * dy);
    }

    /// <summary>
    /// Aresta máxima (metros, no mundo) dos triângulos na Prévia PS1: a mesma com que o WorldBuilder exporta a sala
    /// para o jogo, então a prévia ordena (pintor) os mesmos triângulos que o PS1.
    /// </summary>
    public const float DrawMaxEdgeMeters = MeshSubdivision.DefaultMaxEdge;

    private sealed record SplitCache(float Edge, int Vertices, int Triangles, int Revision, SceneMesh Mesh);

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<SceneMesh, SplitCache> _split = new();

    /// <summary>Malha dividida para o desenho (guardada por malha e escala; volta a original se ficar grande demais).</summary>
    private SceneMesh DrawMesh(ViewportItem item)
    {
        Matrix4x4 m = item.World;
        float scale = MathF.Max(1e-3f, MathF.Max(new Vector3(m.M11, m.M12, m.M13).Length(),
            MathF.Max(new Vector3(m.M21, m.M22, m.M23).Length(), new Vector3(m.M31, m.M32, m.M33).Length())));
        float edge = DrawMaxEdgeMeters / scale;
        SceneMesh mesh = item.Mesh;
        if (_split.TryGetValue(mesh, out SplitCache? c) && MathF.Abs(c.Edge - edge) < edge * 0.05f &&
            c.Vertices == mesh.Positions.Count && c.Triangles == mesh.Triangles.Count && c.Revision == mesh.Revision)
        {
            return c.Mesh;
        }
        SceneMesh result;
        try
        {
            result = MeshSubdivision.Subdivide(mesh, edge, maxTriangles: Math.Max(mesh.Triangles.Count, 20000));
        }
        catch (ArgumentException)
        {
            result = mesh; // grande demais para dividir: desenha como está
        }
        _split.AddOrUpdate(mesh, new SplitCache(edge, mesh.Positions.Count, mesh.Triangles.Count, mesh.Revision, result));
        return result;
    }

    private readonly SoftRaster _raster = new();

    /// <summary>Para os testes: guarda qual objeto (índice em <see cref="Items"/> + 1) ficou em cada pixel.</summary>
    internal bool TrackRasterIds
    {
        get => _raster.TrackIds;
        set => _raster.TrackIds = value;
    }

    /// <summary>Imagem do último quadro (largura, altura, objeto por pixel) — só com <see cref="TrackRasterIds"/>.</summary>
    internal (int Width, int Height, int[]? Ids) RasterIds => (_raster.Width, _raster.Height, _raster.Ids);

    /// <summary>Cores do último quadro do rasterizador (0xAARRGGBB), para os testes.</summary>
    internal int[] RasterPixels => _raster.Pixels;

    /// <summary>Vértice na vista da câmera: x à direita, y para cima, z para a frente (metros).</summary>
    /// <summary>Degradê do triângulo (3 vértices na tela, 3 cores): a cor como um plano na tela, por canal.</summary>
    private static void SetGouraud(ref RasterTri rt, ScreenVertex[] sp, Color[] c)
    {
        double x1 = sp[1].X - sp[0].X, y1 = sp[1].Y - sp[0].Y, x2 = sp[2].X - sp[0].X, y2 = sp[2].Y - sp[0].Y;
        double det = x1 * y2 - x2 * y1;
        if (Math.Abs(det) < 1e-9) return;
        (float dx, float dy) Grad(int a0, int a1, int a2)
        {
            double d1 = a1 - a0, d2 = a2 - a0;
            return ((float)((d1 * y2 - d2 * y1) / det), (float)((d2 * x1 - d1 * x2) / det));
        }
        rt.Gouraud = true;
        rt.GX = sp[0].X;
        rt.GY = sp[0].Y;
        rt.R0 = c[0].R + 0.5f;
        rt.G0 = c[0].G + 0.5f;
        rt.B0 = c[0].B + 0.5f;
        (rt.RdX, rt.RdY) = Grad(c[0].R, c[1].R, c[2].R);
        (rt.GdX, rt.GdY) = Grad(c[0].G, c[1].G, c[2].G);
        (rt.BdX, rt.BdY) = Grad(c[0].B, c[1].B, c[2].B);
    }

    private readonly struct ViewVertex(float x, float y, float z, float s = 0, float t = 0)
    {
        public float X { get; } = x;
        public float Y { get; } = y;
        public float Z { get; } = z;

        /// <summary>UV do vértice (varia em linha reta no espaço 3D, então o recorte no plano próximo a interpola).</summary>
        public float S { get; } = s;
        public float T { get; } = t;

        public ViewVertex WithUv(Vector2 uv) => new(X, Y, Z, uv.X, uv.Y);

        public ViewVertex Lerp(ViewVertex o, float t) => new(X + (o.X - X) * t, Y + (o.Y - Y) * t, Z + (o.Z - Z) * t, S + (o.S - S) * t, T + (o.T - T) * t);
    }

    /// <summary>Projeção da câmera para os pixels da imagem do rasterizador (base calculada uma vez por quadro).</summary>
    private sealed class FrameProjector
    {
        public Vector3 Eye, F, R, U;
        public float Focal, Ortho, Cx, Cy, Near;
        public bool Orthographic;

        public ViewVertex View(Vector3 p)
        {
            Vector3 d = p - Eye;
            return new ViewVertex(Vector3.Dot(d, R), Vector3.Dot(d, U), Vector3.Dot(d, F));
        }

        /// <summary>Pixel e chave de profundidade (maior = mais perto: 1/z em perspectiva, −z na ortográfica).</summary>
        public (float X, float Y, float Key) Screen(ViewVertex v)
        {
            if (Orthographic) return (Cx + v.X * Ortho, Cy - v.Y * Ortho, -v.Z);
            float k = Focal / v.Z;
            return (Cx + v.X * k, Cy - v.Y * k, 1f / v.Z);
        }
    }

    private static int Argb(Color c) => (c.A << 24) | (c.R << 16) | (c.G << 8) | c.B;

    private static int PenColor(IPen pen) => pen.Brush is ISolidColorBrush b ? Argb(b.Color) : unchecked((int)0xFFFFFFFF);

    /// <summary>Vértice projetado: pixel, chave de profundidade e UV que varia em linha reta na tela.</summary>
    internal readonly record struct ScreenVertex(float X, float Y, float Key, float U, float V)
    {
        public ScreenVertex Lerp(ScreenVertex o, float t) =>
            new(X + (o.X - X) * t, Y + (o.Y - Y) * t, Key + (o.Key - Key) * t, U + (o.U - U) * t, V + (o.V - V) * t);
    }

    /// <summary>Triângulo de origem de um objeto: posições no mundo, UV por vértice (repetições na edição, texels na prévia), face e textura opcional da face.</summary>
    private readonly record struct SourceTri(Vector3 W0, Vector3 W1, Vector3 W2, Vector2 Uv0, Vector2 Uv1, Vector2 Uv2, MeshTriangle T, int Face, bool Baked = false, TextureEntry? Tex = null, bool Affine = false);

    /// <summary>Texturas da biblioteca do projeto pelo nome (o Studio liga isto à pasta assets/textures).</summary>
    public Func<string, TextureEntry?>? TextureLookup { get; set; }

    private sealed record TexPieces(int Revision, ObjectTexture Texture, Matrix4x4 World, int W, int H, List<(TexturedTriangle Piece, Vector3 Normal)> Pieces);

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<SceneMesh, TexPieces> _texPieces = new();

    /// <summary>
    /// Triângulos de um objeto para desenhar. Prévia PS1 com textura: os mesmos pedaços da exportação (corte por
    /// repetição, UV em texels) — o PS1 interpola a UV em linha reta na tela, então a deformação aparece igual. Edição com
    /// textura: os triângulos da malha com a UV em repetições (perspectiva certa, repetindo). Sem textura: como antes.
    /// </summary>
    private List<SourceTri> SourceTriangles(ViewportItem item, bool editing, bool scenery, TextureEntry? tex, bool allowTex)
    {
        var list = new List<SourceTri>();
        Matrix4x4 w = item.World;
        var scale = new Vector3(new Vector3(w.M11, w.M12, w.M13).Length(), new Vector3(w.M21, w.M22, w.M23).Length(), new Vector3(w.M31, w.M32, w.M33).Length());
        // a repetição é medida em metros: cenário no mundo (como a exportação, que assa o cenário), entidade na escala do objeto
        Func<Vector3, Vector3> uvSpace = scenery ? p => Vector3.Transform(p, w) : p => p * scale;
        bool hasFaceTex = allowTex && item.Mesh.Triangles.Any(t => t.TextureName != null);
        if (hasFaceTex && Ps1Preview && !editing)
        {
            string? fallback = item.Texture?.Name;
            float tile = Math.Clamp(item.Texture?.TileMeters ?? 2f, ObjectTexture.MinTile, ObjectTexture.MaxTile);
            var texCache = new Dictionary<string, TextureEntry?>(StringComparer.Ordinal);
            foreach (var grp in item.Mesh.Triangles.GroupBy(t => t.TextureName ?? fallback ?? string.Empty))
            {
                TextureEntry? gt = null;
                if (grp.Key.Length > 0 && !texCache.TryGetValue(grp.Key, out gt))
                    texCache[grp.Key] = gt = TextureLookup?.Invoke(grp.Key) is { Width: > 0 } te ? te : null;
                var sub = new SceneMesh { Name = item.Mesh.Name };
                sub.Positions.AddRange(item.Mesh.Positions);
                sub.Triangles.AddRange(grp);
                if (gt != null)
                {
                    var white = new MeshTriangle(0, 0, 0, 128, 128, 128);
                    try
                    {
                        foreach (var (pc, _) in TexturePlan.MapMesh(sub, uvSpace, tile, gt.Width, gt.Height))
                            list.Add(new SourceTri(Vector3.Transform(pc.P0, w), Vector3.Transform(pc.P1, w), Vector3.Transform(pc.P2, w), pc.Uv0, pc.Uv1, pc.Uv2, white, -1, Tex: gt, Affine: true));
                    }
                    catch (ArgumentException ex)
                    {
                        System.Diagnostics.Trace.TraceWarning($"[Viewport3D] Mapeamento de textura ignorado: {ex.Message}");
                    }
                }
                else
                {
                    SceneMesh dm = MeshSubdivision.Subdivide(sub, Ps1Engine.Core.World.WorldBuilder.MaxEdgeMeters);
                    foreach (MeshTriangle dt in dm.Triangles)
                        list.Add(new SourceTri(Vector3.Transform(dm.Positions[dt.I0], w), Vector3.Transform(dm.Positions[dt.I1], w), Vector3.Transform(dm.Positions[dt.I2], w), default, default, default, dt, -1));
                }
            }
            return list;
        }
        if (!hasFaceTex && tex != null && item.Texture is { } ot && Ps1Preview && !editing)
        {
            SceneMesh m = item.Mesh;
            if (!_texPieces.TryGetValue(m, out TexPieces? cache) || cache.Revision != m.Revision || cache.Texture != ot || cache.World != w ||
                cache.W != tex.Width || cache.H != tex.Height)
            {
                List<(TexturedTriangle, Vector3)> pieces;
                try
                {
                    // B4: a faixa de acabamento escolhida (as linhas dela, do faixas.json), como a exportação
                    (int, int)? faixa = ot.Faixa > 0 && FaixasDe?.Invoke(ot.Name) is { } fl && ot.Faixa <= fl.Count ? fl[ot.Faixa - 1] : null;
                    pieces = TexturePlan.MapMesh(m, uvSpace, ot.TileMeters, tex.Width, tex.Height, faixa);
                }
                catch (ArgumentException)
                {
                    pieces = []; // repetição pequena demais: o build acusa
                }
                cache = new TexPieces(m.Revision, ot, w, tex.Width, tex.Height, pieces);
                _texPieces.AddOrUpdate(m, cache);
            }
            var white = new MeshTriangle(0, 0, 0, 128, 128, 128);
            foreach (var (pc, _) in cache.Pieces)
            {
                list.Add(new SourceTri(Vector3.Transform(pc.P0, w), Vector3.Transform(pc.P1, w), Vector3.Transform(pc.P2, w), pc.Uv0, pc.Uv1, pc.Uv2, white, -1));
            }
            return list;
        }
        SceneMesh mesh = !hasFaceTex && Ps1Preview && !editing && tex == null ? DrawMesh(item) : item.Mesh;
        var world = new Vector3[mesh.Positions.Count];
        for (int i = 0; i < world.Length; i++) world[i] = Vector3.Transform(mesh.Positions[i], w);
        HashSet<int>? ocultas = editing && _scene.Edit is { Ocultas.Count: > 0 } oe ? oe.Ocultas : null;
        Dictionary<string, TextureEntry?>? faceTexCache = hasFaceTex ? new(StringComparer.Ordinal) : null;
        for (int fi = 0; fi < mesh.Triangles.Count; fi++)
        {
            if (ocultas != null && ocultas.Contains(fi)) continue; // H: escondida no Modo Edição
            MeshTriangle t = mesh.Triangles[fi];
            TextureEntry? triTex = tex;
            if (faceTexCache != null && t.TextureName is { } fn)
            {
                if (!faceTexCache.TryGetValue(fn, out triTex))
                    faceTexCache[fn] = triTex = TextureLookup?.Invoke(fn) is { Width: > 0 } fte ? fte : null;
            }
            Vector2 a = default, b = default, c = default;
            if (triTex != null && t.Uv is { } own)
            {
                // UV própria: fração da textura (1 = a textura inteira), igual à repetição
                a = own.A;
                b = own.B;
                c = own.C;
            }
            else if (triTex != null)
            {
                Vector3 ua = uvSpace(mesh.Positions[t.I0]), ub = uvSpace(mesh.Positions[t.I1]), uc = uvSpace(mesh.Positions[t.I2]);
                Vector3 nu = Vector3.Cross(ub - ua, uc - ua);
                if (nu.LengthSquared() > 1e-14f)
                {
                    nu = Vector3.Normalize(nu);
                    float tile = Math.Clamp(item.Texture?.TileMeters ?? 2f, ObjectTexture.MinTile, ObjectTexture.MaxTile);
                    a = TextureMapping.BoxSt(ua, nu, tile);
                    b = TextureMapping.BoxSt(ub, nu, tile);
                    c = TextureMapping.BoxSt(uc, nu, tile);
                }
            }
            list.Add(new SourceTri(world[t.I0], world[t.I1], world[t.I2], a, b, c, t, fi, Tex: triTex));
        }
        return list;
    }

    private void DrawMeshes(DrawingContext ctx, IReadOnlyList<ViewportItem> items, float w, float h)
    {
        // imagem do rasterizador: na edição, um pixel por pixel da tela; na Prévia PS1, 240 linhas (como o console)
        double scaling = Math.Clamp(VisualRoot?.RenderScaling ?? 1.0, 1.0, 3.0);
        if (w * h * scaling * scaling > 8_000_000) scaling = 1.0;
        int rh = Ps1Preview ? 240 : Math.Max(1, (int)Math.Ceiling(h * scaling));
        int rw = Ps1Preview ? Math.Max(1, (int)MathF.Round(w * 240f / h)) : Math.Max(1, (int)Math.Ceiling(w * scaling));
        RenderRasterCore(_raster, items, rw, rh, w, h, allowBackdrop: true, allowXray: true);
        PresentRaster(ctx, w, h);
    }

    /// <summary>Renderiza a cena 3D pura pela câmera atual em RGBA8888 (<paramref name="targetW"/>×<paramref name="targetH"/>) para salvar como fundo pré-renderizado.</summary>
    public byte[] CapturarPreviaRgba(int targetW = 320, int targetH = 240)
    {
        var cap = new SoftRaster();
        bool prevPs1 = Ps1Preview;
        Ps1Preview = true;
        try
        {
            IReadOnlyList<ViewportItem> items = ExtraItems.Count == 0 ? Items : [.. Items, .. ExtraItems];
            RenderRasterCore(cap, items, targetW, targetH, targetW, targetH, allowBackdrop: false, allowXray: false, allowSky: true);
        }
        finally
        {
            Ps1Preview = prevPs1;
        }
        byte bgR = Atmosphere?.R ?? 20, bgG = Atmosphere?.G ?? 24, bgB = Atmosphere?.B ?? 30;
        byte[] rgba = new byte[targetW * targetH * 4];
        int[] px = cap.Pixels;
        for (int i = 0; i < px.Length; i++)
        {
            int c = px[i];
            int o = i * 4;
            if (c == 0)
            {
                rgba[o] = bgR; rgba[o + 1] = bgG; rgba[o + 2] = bgB; rgba[o + 3] = 255;
            }
            else
            {
                rgba[o] = (byte)((c >> 16) & 255);
                rgba[o + 1] = (byte)((c >> 8) & 255);
                rgba[o + 2] = (byte)(c & 255);
                rgba[o + 3] = 255;
            }
        }
        return rgba;
    }

    private void RenderRasterCore(SoftRaster raster, IReadOnlyList<ViewportItem> items, int rw, int rh, float w, float h, bool allowBackdrop, bool allowXray, bool allowSky = true)
    {
        raster.Resize(rw, rh);
        raster.Clear();

        var (fwd, right, up) = Camera.Basis();
        var proj = new FrameProjector
        {
            Eye = Camera.Eye, F = fwd, R = right, U = up, Orthographic = Camera.Orthographic,
            Focal = rh / 2f / MathF.Tan(Camera.FovYDegrees * MathF.PI / 360f),
            Ortho = rh / (Camera.WorldPerPixel(h) * h), Cx = rw / 2f, Cy = rh / 2f, Near = Camera.NearPlane,
        };
        short dqa = 0;
        int dqb = 0, fogH = Ps1AtmospherePresets.DefaultH;
        Ps1AtmospherePresets.Preset? fog = Ps1Preview && Atmosphere is { HasFog: true } a0 ? a0 : null;
        // 09/11/2026: a neblina conta a partir de onde o jogador estaria (o alvo da vista, a DistanciaCameraJogo dele, como na
        // "Ver pela câmera do jogo"), não da câmera do editor: de longe, a neblina de 3-7 m apagava o mapa inteiro
        float recuoNeblina = MathF.Max(0f, Camera.Distance - DistanciaCameraJogo);
        if (fog != null)
        {
            fogH = Ps1AtmospherePresets.EffectiveH(fog);
            Ps1GteDepthQueuing.ComputeFogCoefficients(fog.NearZ, fog.FarZ, fogH, out dqa, out dqb);
        }
        // luz da sala para o C (uma vez por quadro): as luzes pontuais usam a conta inteira do jogo
        Ps1Engine.Core.World.RoomLightExport? pointLight = Ps1Preview && RoomLight.Points.Count > 0 ? Ps1Engine.Core.World.RoomLightExport.From(RoomLight) : null;
        Guid? editId = _scene.Edit?.ObjectId;
        HashSet<int>? editFaces = _scene.Edit is { Mode: MeshSelectMode.Face } fe ? fe.Faces : null;
        bool fill = Shading != ViewportShading.Wireframe;
        var tris = new List<RasterTri>();
        var depths = new List<float>(); // profundidade média (ordem do pintor na prévia)
        var lines = new List<RasterLine>();
        var poly = new ViewVertex[4];
        var clipped = new ViewVertex[4];
        for (int it = 0; it < items.Count && tris.Count < MaxDrawnTriangles; it++)
        {
            ViewportItem item = items[it];
            bool editing = editId == item.Id;
            bool mirrored = item.World.GetDeterminant() < 0;
            SceneObject? obj = _scene.Find(item.Id);
            bool scenery = obj?.Kind == ObjectKind.Scenery;
            Ps1Engine.Core.World.CollisionMode? colMode = obj?.Collision;
            bool ehWalkmesh = colMode is Ps1Engine.Core.World.CollisionMode.SoArea or Ps1Engine.Core.World.CollisionMode.SoChao
                or Ps1Engine.Core.World.CollisionMode.ImpedimentoInvisivel or Ps1Engine.Core.World.CollisionMode.EscadaRampaInvisivel
                or Ps1Engine.Core.World.CollisionMode.ZonaQueda or Ps1Engine.Core.World.CollisionMode.OclusorPreRender;
            bool fadeRevelaOclusor = FundoCameraPixels != null && FundoCameraOpacidade < 0.99f && colMode == Ps1Engine.Core.World.CollisionMode.OclusorPreRender;
            bool xrayFill = (allowXray && ModoRaioXPreRender && ehWalkmesh) || fadeRevelaOclusor;
            bool soContorno = ehWalkmesh && !xrayFill;
            bool fillItem = fill && !soContorno;
            if (soContorno && (Ps1Preview || !allowXray) && !item.Selected && !item.Active) continue; // a prévia mostra o que o jogo desenha
            // na prévia, o chão do cenário vai por trás de tudo, como o room_render.c faz no jogo (RR_FLOOR_NY)
            bool floorBack = Ps1Preview && scenery;
            bool texChannel = (Ps1Preview || Channel is ViewportChannel.Padrao or ViewportChannel.FinalRender or ViewportChannel.CorBase) && !xrayFill;
            TextureEntry? texEntry = fillItem && texChannel && item.Texture is { } ot && TextureLookup?.Invoke(ot.Name) is { Width: > 0 } te ? te : null;
            IPen? wirePen = editing ? EditWirePen : Shading switch
            {
                ViewportShading.Wireframe => item.Active ? ActivePen : item.Selected ? SelectedPen : WireOnlyPen,
                ViewportShading.SolidWire => item.Active ? ActivePen : item.Selected ? SelectedPen : WireOverlayPen,
                _ => item.Active ? ActivePen : item.Selected ? SelectedPen : null,
            };
            int wire = wirePen != null ? PenColor(wirePen) : 0;
            // cor do aramado escolhida no Inspetor (o ativo, o escolhido e a edição mantêm as cores de destaque)
            if (WireColor != 0 && (wirePen == WireOnlyPen || wirePen == WireOverlayPen))
            {
                wire = unchecked((int)((WireColor & 0x00FFFFFFu) | (wirePen == WireOverlayPen ? 0xC0000000u : 0xFF000000u)));
            }
            if (soContorno && wirePen == null)
            {
                wire = colMode switch
                {
                    Ps1Engine.Core.World.CollisionMode.ImpedimentoInvisivel => unchecked((int)0x90FF8822u),
                    Ps1Engine.Core.World.CollisionMode.EscadaRampaInvisivel => unchecked((int)0x90FF66CCu),
                    Ps1Engine.Core.World.CollisionMode.ZonaQueda => unchecked((int)0x90F34B5Du),
                    Ps1Engine.Core.World.CollisionMode.OclusorPreRender => unchecked((int)0xB01DB954u),
                    Ps1Engine.Core.World.CollisionMode.SoChao => unchecked((int)0x7038D366u),
                    _ => unchecked((int)0x3894E2D5u),
                };
            }
            if (xrayFill && wirePen == null) wire = unchecked((int)0xC011111Bu);
            List<SourceTri> src = SourceTriangles(item, editing, scenery, texEntry, fillItem && texChannel);
            PreviewMaterial mat = item.Material ?? PreviewMaterial.Default;
            // normais suaves por vértice (Matcap e Normais): a soma das normais das faces que tocam a mesma posição
            Dictionary<(int, int, int), Vector3>? vnormals = null;
            if (!Ps1Preview && Channel is ViewportChannel.Matcap or ViewportChannel.Normais)
            {
                vnormals = [];
                foreach (SourceTri s0 in src)
                {
                    Vector3 fn = Vector3.Cross(s0.W1 - s0.W0, s0.W2 - s0.W0);
                    if (mirrored && !s0.Baked) fn = -fn;
                    float fl = fn.Length();
                    if (fl <= 0) continue;
                    foreach (Vector3 pw in new[] { s0.W0, s0.W1, s0.W2 })
                    {
                        var key = PosKey(pw);
                        vnormals[key] = (vnormals.TryGetValue(key, out Vector3 acc) ? acc : Vector3.Zero) + fn / fl;
                    }
                }
            }
            bool affine = texEntry != null && Ps1Preview && !editing; // PS1: UV em linha reta na tela (texels)
            for (int si = 0; si < src.Count && tris.Count < MaxDrawnTriangles; si++)
            {
                SourceTri st = src[si];
                MeshTriangle t = st.T;
                int fi = st.Face;
                ViewVertex va = proj.View(st.W0).WithUv(st.Uv0), vb = proj.View(st.W1).WithUv(st.Uv1), vc = proj.View(st.W2).WithUv(st.Uv2);
                if (!proj.Orthographic && va.Z < proj.Near && vb.Z < proj.Near && vc.Z < proj.Near) continue;
                Vector3 n = Vector3.Cross(st.W1 - st.W0, st.W2 - st.W0);
                if (mirrored && !st.Baked) n = -n;
                float len = n.Length();
                float facing = len > 0 ? Vector3.Dot(n / len, -fwd) : 0;
                if (Ps1Preview)
                {
                    // face de costas: o PS1 descarta com NCLIP (a ordem dos vértices na tela), que equivale a ver de
                    // que lado da face está o OLHO. Pela direção central da câmera, perto das bordas da tela as faces de
                    // fora das paredes passavam e eram pintadas por cima da face de dentro (manchas que mudavam de lugar)
                    float side = proj.Orthographic ? Vector3.Dot(n, -fwd) : Vector3.Dot(n, proj.Eye - st.W0);
                    if (side <= 0) continue;
                }
                if (Ps1Preview && (va.Z < proj.Near || vb.Z < proj.Near || vc.Z < proj.Near)) continue; // o PS1 não recorta: descarta
                if (!Ps1Preview && (SingleSided || Channel == ViewportChannel.Overdraw))
                {
                    // lado único (Inspetor): esconde a face de costas, pelo lado em que está o olho (como o NCLIP)
                    float side1 = proj.Orthographic ? Vector3.Dot(n, -fwd) : Vector3.Dot(n, proj.Eye - st.W0);
                    if (side1 <= 0) continue;
                }
                TextureEntry? triTex = st.Tex ?? texEntry;
                bool triAffine = st.Tex != null ? st.Affine : affine;
                // com textura a cor é a modulação (128 = a cor da textura), como no POLY_FT3
                byte xR = t.R, xG = t.G, xB = t.B;
                if (xrayFill)
                {
                    (xR, xG, xB) = colMode switch
                    {
                        Ps1Engine.Core.World.CollisionMode.EscadaRampaInvisivel => ((byte)235, (byte)95, (byte)195),
                        Ps1Engine.Core.World.CollisionMode.ImpedimentoInvisivel => ((byte)245, (byte)135, (byte)35),
                        Ps1Engine.Core.World.CollisionMode.ZonaQueda => ((byte)235, (byte)65, (byte)85),
                        Ps1Engine.Core.World.CollisionMode.SoChao => ((byte)60, (byte)200, (byte)95),
                        _ => ((byte)130, (byte)215, (byte)205),
                    };
                }
                byte br = triTex != null ? (byte)128 : xR, bg = triTex != null ? (byte)128 : xG, bb = triTex != null ? (byte)128 : xB;
                (byte R, byte G, byte B) tc0 = t.Cores is { } tca ? (triTex != null ? ((byte)(128 * tca.A.R / 255), (byte)(128 * tca.A.G / 255), (byte)(128 * tca.A.B / 255)) : (tca.A.R, tca.A.G, tca.A.B)) : (br, bg, bb);
                (byte R, byte G, byte B) tc1 = t.Cores is { } tcb ? (triTex != null ? ((byte)(128 * tcb.B.R / 255), (byte)(128 * tcb.B.G / 255), (byte)(128 * tcb.B.B / 255)) : (tcb.B.R, tcb.B.G, tcb.B.B)) : (br, bg, bb);
                (byte R, byte G, byte B) tc2 = t.Cores is { } tcc ? (triTex != null ? ((byte)(128 * tcc.C.R / 255), (byte)(128 * tcc.C.G / 255), (byte)(128 * tcc.C.B / 255)) : (tcc.C.R, tcc.C.G, tcc.C.B)) : (br, bg, bb);
                Color col;
                Color[]? vcols = null; // cor por vértice (degradê) perto de um poste, como a luz pronta do jogo
                if (Ps1Preview)
                {
                    // a mesma luz do jogo (a luz da sala: ambiente + cor x cosseno, por canal); depois a neblina da sala
                    int ir0 = fog != null ? Ps1GteDepthQueuing.EvaluateDepthCueFactor(dqa, dqb, fogH, (int)(MathF.Max(0f, vc.Z - recuoNeblina) * 1024)) : 0;
                    Color Fogged((byte R, byte G, byte B) c)
                    {
                        if (fog == null) return Color.FromRgb(c.R, c.G, c.B);
                        Ps1GteDepthQueuing.ApplyDepthCueColor(ir0, c.R, c.G, c.B, fog.R, fog.G, fog.B, out byte r, out byte g, out byte bl);
                        return Color.FromRgb(r, g, bl);
                    }
                    if (LuzAssada != null && scenery && len > 0 &&
                        LuzAssada.Luz(st.W0, n / len) is { } l0 && LuzAssada.Luz(st.W1, n / len) is { } l1 && LuzAssada.Luz(st.W2, n / len) is { } l2)
                    {
                        // A5: a luz assada de cada canto (a mesma conta do build), como o console pinta
                        Color c0 = Fogged(Ps1Engine.Core.Luz.LuzAssadaPrevia.Pintar(tc0.R, tc0.G, tc0.B, l0));
                        Color c1 = Fogged(Ps1Engine.Core.Luz.LuzAssadaPrevia.Pintar(tc1.R, tc1.G, tc1.B, l1));
                        Color c2 = Fogged(Ps1Engine.Core.Luz.LuzAssadaPrevia.Pintar(tc2.R, tc2.G, tc2.B, l2));
                        col = c0;
                        if (c0 != c1 || c0 != c2) vcols = [c0, c1, c2];
                    }
                    else if (pointLight != null && scenery && len > 0)
                    {
                        // cenário: a cor em cada vértice (luz da sala pela normal, postes pela distância até o vértice)
                        Vector3 nu = n / len;
                        short[] nq = [(short)MathF.Round(nu.X * 4096), (short)MathF.Round(nu.Y * 4096), (short)MathF.Round(nu.Z * 4096)];
                        Color V(Vector3 w, (byte R, byte G, byte B) cBase) => Fogged(Ps1Engine.Core.World.PointLightMath.Shade(pointLight, [cBase.R, cBase.G, cBase.B], nq,
                            [(int)MathF.Round(w.X * 1024), (int)MathF.Round(w.Y * 1024), (int)MathF.Round(w.Z * 1024)], Ps1Engine.Core.World.PointLightMath.AllLights));
                        Color c0 = V(st.W0, tc0), c1 = V(st.W1, tc1), c2 = V(st.W2, tc2);
                        col = c0;
                        if (c0 != c1 || c0 != c2) vcols = [c0, c1, c2];
                    }
                    else
                    {
                        // modelos (entidades, personagens): as luzes pontuais pela posição do modelo, somadas na ambiente
                        Color ShadeC((byte R, byte G, byte B) cBase) => Fogged(pointLight != null && !scenery
                            ? RoomLight.ShadeModel(cBase.R, cBase.G, cBase.B, len > 0 ? n / len : Vector3.Zero, item.World.Translation)
                            : len > 0 ? RoomLight.Shade(cBase.R, cBase.G, cBase.B, n / len) : RoomLight.Shade(cBase.R, cBase.G, cBase.B, Vector3.Zero));
                        Color c0 = ShadeC(tc0);
                        col = c0;
                        if (t.Cores != null)
                        {
                            Color c1 = ShadeC(tc1), c2 = ShadeC(tc2);
                            if (c0 != c1 || c0 != c2) vcols = [c0, c1, c2];
                        }
                    }
                }
                else
                {
                    switch (Channel)
                    {
                        case ViewportChannel.CorBase:
                            col = Color.FromRgb(tc0.R, tc0.G, tc0.B); // sem luz: a cor (ou a textura, modulada por 128)
                            if (t.Cores != null)
                            {
                                Color c1 = Color.FromRgb(tc1.R, tc1.G, tc1.B), c2 = Color.FromRgb(tc2.R, tc2.G, tc2.B);
                                if (col != c1 || col != c2) vcols = [col, c1, c2];
                            }
                            break;
                        case ViewportChannel.Metalidade:
                        case ViewportChannel.Rugosidade:
                        case ViewportChannel.EspecularF0:
                        {
                            float v = Channel == ViewportChannel.Metalidade ? mat.Metalness : Channel == ViewportChannel.Rugosidade ? mat.Roughness : mat.SpecularF0;
                            byte gv = (byte)Math.Clamp(MathF.Round(v * 255), 0, 255);
                            col = Color.FromRgb(gv, gv, gv);
                            break;
                        }
                        case ViewportChannel.Matcap:
                        case ViewportChannel.Normais:
                        {
                            Vector3 Vn(Vector3 pw) => vnormals != null && vnormals.TryGetValue(PosKey(pw), out Vector3 sum) ? sum : n;
                            Color Vc(Vector3 pw)
                            {
                                Vector3 wn = Vn(pw);
                                return Channel == ViewportChannel.Normais
                                    ? NormalColor(wn)
                                    : MatcapColor(new Vector3(Vector3.Dot(wn, right), -Vector3.Dot(wn, up), Vector3.Dot(wn, -fwd)),
                                        triTex != null ? (byte)200 : br, triTex != null ? (byte)195 : bg, triTex != null ? (byte)185 : bb);
                            }
                            Color m0 = Vc(st.W0), m1 = Vc(st.W1), m2 = Vc(st.W2);
                            col = m0;
                            if (m0 != m1 || m0 != m2) vcols = [m0, m1, m2];
                            break;
                        }
                        case var _ when VertexLight != null && len > 0:
                        {
                            Vector3 nu = n / len;
                            Color l0 = VertexLight(item, nu, st.W0, Color.FromRgb(tc0.R, tc0.G, tc0.B));
                            Color l1 = VertexLight(item, nu, st.W1, Color.FromRgb(tc1.R, tc1.G, tc1.B));
                            Color l2 = VertexLight(item, nu, st.W2, Color.FromRgb(tc2.R, tc2.G, tc2.B));
                            col = l0;
                            if (l0 != l1 || l0 != l2) vcols = [l0, l1, l2];
                            break;
                        }
                        default:
                        {
                            float light = 0.35f + 0.65f * Math.Abs(facing);
                            col = Color.FromRgb((byte)(tc0.R * light), (byte)(tc0.G * light), (byte)(tc0.B * light));
                            if (t.Cores != null)
                            {
                                Color c1 = Color.FromRgb((byte)(tc1.R * light), (byte)(tc1.G * light), (byte)(tc1.B * light));
                                Color c2 = Color.FromRgb((byte)(tc2.R * light), (byte)(tc2.G * light), (byte)(tc2.B * light));
                                if (col != c1 || col != c2) vcols = [col, c1, c2];
                            }
                            break;
                        }
                    }
                }
                if (editing && editFaces != null && editFaces.Contains(fi))
                {
                    // face escolhida: puxada para o laranja de seleção do Blender
                    col = Color.FromRgb((byte)((col.R + 0xFF) / 2), (byte)((col.G + 0x8A) / 2), (byte)(col.B / 2));
                }
                // recorte no plano próximo (na edição): o pedaço na frente da câmera continua visível
                poly[0] = va;
                poly[1] = vb;
                poly[2] = vc;
                int count = 3;
                if (!proj.Orthographic && (va.Z < proj.Near || vb.Z < proj.Near || vc.Z < proj.Near))
                {
                    count = ClipNear(poly, 3, proj.Near, clipped);
                    Array.Copy(clipped, poly, count);
                }
                if (count < 3) continue;
                var sp = new ScreenVertex[count];
                for (int k = 0; k < count; k++)
                {
                    var (x, y, key) = proj.Screen(poly[k]);
                    if (Ps1Preview) (x, y) = (MathF.Round(x), MathF.Round(y)); // vértices inteiros, como na GPU
                    // UV que varia em linha reta na tela: afim = a própria UV; com perspectiva = UV × (1/z)
                    bool persp = triTex != null && !triAffine && !proj.Orthographic;
                    sp[k] = new ScreenVertex(x, y, key, persp ? poly[k].S * key : poly[k].S, persp ? poly[k].T * key : poly[k].T);
                }
                float avg = (va.Z + vb.Z + vc.Z) / 3;
                if (floorBack && len > 0 && n.Y / len <= FloorNormalY)
                {
                    float yAvg = (st.W0.Y + st.W1.Y + st.W2.Y) / 3; // Y para baixo: altura = −y
                    if (-yAvg <= FloorMaxHeight) avg = 1e6f + yAvg; // chão por trás de tudo; o mais alto (y menor) depois
                }
                int argb = Argb(col);
                if (fillItem)
                {
                    // perto da câmera a projeção dá coordenadas enormes e a conta perde precisão (fatias pintadas
                    // erradas que mudavam de lugar ao girar): recorta numa margem em volta da imagem antes de pintar
                    var fan = GuardClip(sp, rw, rh);
                    for (int k = 1; k + 1 < fan.Count; k++)
                    {
                        var rt = new RasterTri
                        {
                            X0 = fan[0].X, Y0 = fan[0].Y, Z0 = fan[0].Key, X1 = fan[k].X, Y1 = fan[k].Y, Z1 = fan[k].Key,
                            X2 = fan[k + 1].X, Y2 = fan[k + 1].Y, Z2 = fan[k + 1].Key, Color = argb, Id = it + 1,
                        };
                        if (vcols != null && count == 3) SetGouraud(ref rt, sp, vcols);
                        if (triTex != null)
                        {
                            rt.Tex = triTex.Argb;
                            rt.TexW = triTex.Width;
                            rt.TexH = triTex.Height;
                            rt.Perspective = !triAffine && !proj.Orthographic;
                            rt.U0 = fan[0].U; rt.V0 = fan[0].V; rt.U1 = fan[k].U; rt.V1 = fan[k].V; rt.U2 = fan[k + 1].U; rt.V2 = fan[k + 1].V;
                            if (proj.Orthographic && !triAffine)
                            {
                                // ortográfica: a UV já varia em linha reta; repete pela textura
                                rt.Perspective = false;
                                rt.U0 *= triTex.Width; rt.U1 *= triTex.Width; rt.U2 *= triTex.Width;
                                rt.V0 *= triTex.Height; rt.V1 *= triTex.Height; rt.V2 *= triTex.Height;
                                rt.Wrap = true;
                            }
                        }
                        tris.Add(rt);
                        depths.Add(avg);
                    }
                }
                if (wire != 0)
                {
                    for (int k = 0; k < count; k++)
                    {
                        var p0 = sp[k];
                        var p1 = sp[(k + 1) % count];
                        if (ClipToRect(p0.X, p0.Y, p1.X, p1.Y, -2, -2, rw + 2, rh + 2) is not { } c) continue;
                        // a chave de profundidade varia em linha reta na tela: o recorte a interpola junto
                        float span = MathF.Max(1e-6f, MathF.Abs(p1.X - p0.X) + MathF.Abs(p1.Y - p0.Y));
                        float t0 = (MathF.Abs(c.X0 - p0.X) + MathF.Abs(c.Y0 - p0.Y)) / span, t1 = (MathF.Abs(c.X1 - p0.X) + MathF.Abs(c.Y1 - p0.Y)) / span;
                        lines.Add(new RasterLine
                        {
                            X0 = c.X0, Y0 = c.Y0, Z0 = p0.Key + (p1.Key - p0.Key) * t0, X1 = c.X1, Y1 = c.Y1, Z1 = p0.Key + (p1.Key - p0.Key) * t1, Color = wire,
                        });
                    }
                }
            }
        }
        if (allowXray && ModoRaioXPreRender && CameraBackdropPreviewLookup != null)
        {
            // Planos 320x240 flutuantes na frente de cada câmera fixa (técnica mostrada no vídeo)
            foreach (SceneObject cam in _scene.Objects.Where(o => o.Kind == ObjectKind.Camera && !o.Hidden && !string.IsNullOrWhiteSpace(o.FundoImagem)))
            {
                if (CameraBackdropPreviewLookup(cam) is not { Pixels.Length: > 0 } bp) continue;
                Matrix4x4 wm = _scene.WorldMatrix(cam);
                Vector3 pos = Vector3.Transform(Vector3.Zero, wm);
                Vector3 cFwd = Vector3.TransformNormal(Vector3.UnitZ, wm);
                if (cFwd.LengthSquared() < 1e-8f) cFwd = Vector3.UnitZ;
                cFwd = Vector3.Normalize(cFwd);
                float cFov = cam.CameraFov ?? (Atmosphere is { } at0 ? 2f * MathF.Atan(120f / Ps1AtmospherePresets.EffectiveH(at0)) * 180f / MathF.PI : 50.2f);
                Vector3[] q = CameraFixaOps.CantosFrustum(pos, cFwd, -Vector3.UnitY, cFov, 4f / 3f, 2.2f);
                (Vector3 A, Vector3 B, Vector3 C, Vector2 Ua, Vector2 Ub, Vector2 Uc)[] quad =
                [
                    (q[0], q[1], q[2], new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1)),
                    (q[0], q[2], q[3], new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, 1)),
                ];
                foreach (var tri in quad)
                {
                    ViewVertex[] qPoly = [proj.View(tri.A).WithUv(tri.Ua), proj.View(tri.B).WithUv(tri.Ub), proj.View(tri.C).WithUv(tri.Uc), default];
                    int qCount = 3;
                    if (!proj.Orthographic && (qPoly[0].Z < proj.Near || qPoly[1].Z < proj.Near || qPoly[2].Z < proj.Near))
                    {
                        qCount = ClipNear(qPoly, 3, proj.Near, clipped);
                        Array.Copy(clipped, qPoly, qCount);
                    }
                    if (qCount < 3) continue;
                    var qSp = new ScreenVertex[qCount];
                    bool qPersp = !Ps1Preview && !proj.Orthographic;
                    for (int k = 0; k < qCount; k++)
                    {
                        var (qx, qy, qkey) = proj.Screen(qPoly[k]);
                        qSp[k] = new ScreenVertex(qx, qy, qkey,
                            qPersp ? qPoly[k].S * qkey : qPoly[k].S * bp.W,
                            qPersp ? qPoly[k].T * qkey : qPoly[k].T * bp.H);
                    }
                    var fan = GuardClip(qSp, rw, rh);
                    float qAvg = (qPoly[0].Z + qPoly[1].Z + qPoly[2].Z) / 3f;
                    for (int k = 1; k + 1 < fan.Count; k++)
                    {
                        tris.Add(new RasterTri
                        {
                            X0 = fan[0].X, Y0 = fan[0].Y, Z0 = fan[0].Key,
                            X1 = fan[k].X, Y1 = fan[k].Y, Z1 = fan[k].Key,
                            X2 = fan[k + 1].X, Y2 = fan[k + 1].Y, Z2 = fan[k + 1].Key,
                            Color = unchecked((int)0xFF808080),
                            Tex = bp.Pixels, TexW = bp.W, TexH = bp.H, Perspective = qPersp,
                            U0 = fan[0].U, V0 = fan[0].V, U1 = fan[k].U, V1 = fan[k].V, U2 = fan[k + 1].U, V2 = fan[k + 1].V,
                        });
                        depths.Add(qAvg);
                    }
                }
            }
        }
        int[]? bgPixels = allowBackdrop && FundoCameraPixels is { Length: > 0 } bpx && FundoCameraLargura > 0 && FundoCameraAltura > 0 ? bpx : null;
        Ps1Engine.Core.World.WorldSkyDef? skyCfg = bgPixels == null && allowSky ? SkyConfig : null;
        if (bgPixels != null && MascarasCameraAtiva is { Count: > 0 } mascaras)
        {
            // Máscaras de primeiro plano da foto 320x240 inseridas na profundidade exata para cobrir objetos atrás delas
            float sx = rw / 320f, sy = rh / 240f;
            float uScale = FundoCameraLargura / 320f, vScale = FundoCameraAltura / 240f;
            foreach (FundoMascaraDef m in mascaras)
            {
                if (m.W <= 0 || m.H <= 0) continue;
                float x0 = m.X * sx, y0 = m.Y * sy, x1 = (m.X + m.W) * sx, y1 = (m.Y + m.H) * sy;
                float u0 = m.X * uScale, v0 = m.Y * vScale, u1 = (m.X + m.W) * uScale, v1 = (m.Y + m.H) * vScale;
                float depthM = MathF.Max(0.2f, m.ProfundidadeMetros);
                float key = proj.Orthographic ? -depthM : 1f / depthM;
                int[] maskTex = m.Poligono is { Count: >= 3 } maskPoly
                    ? Ps1Engine.Core.World.Ps1FundoPreBuilder.AplicarRecortePoligono(bgPixels, maskPoly)
                    : bgPixels;
                tris.Add(new RasterTri
                {
                    X0 = x0, Y0 = y0, Z0 = key, X1 = x1, Y1 = y0, Z1 = key, X2 = x1, Y2 = y1, Z2 = key,
                    Color = unchecked((int)0xFF808080), Tex = maskTex, TexW = FundoCameraLargura, TexH = FundoCameraAltura,
                    U0 = u0, V0 = v0, U1 = u1, V1 = v0, U2 = u1, V2 = v1,
                });
                depths.Add(depthM);
                tris.Add(new RasterTri
                {
                    X0 = x0, Y0 = y0, Z0 = key, X1 = x1, Y1 = y1, Z1 = key, X2 = x0, Y2 = y1, Z2 = key,
                    Color = unchecked((int)0xFF808080), Tex = maskTex, TexW = FundoCameraLargura, TexH = FundoCameraAltura,
                    U0 = u0, V0 = v0, U1 = u1, V1 = v1, U2 = u0, V2 = v1,
                });
                depths.Add(depthM);
            }
        }
        if (bgPixels != null && PreviewOclusaoBoneco)
        {
            float pz = Math.Clamp(PreviewOclusaoZ, 0.5f, 40f);
            float pKey = proj.Orthographic ? -pz : 1f / pz;
            float cx = rw * 0.5f, footY = rh * 0.78f;
            float capH = Math.Clamp(rh * (1.7f / MathF.Max(1.8f, pz * 0.75f)), 24f, rh * 0.72f);
            float capW = capH * 0.28f;
            int col = unchecked((int)0xFF4ADE80);
            tris.Add(new RasterTri
            {
                X0 = cx - capW * 0.5f, Y0 = footY - capH, Z0 = pKey,
                X1 = cx + capW * 0.5f, Y1 = footY - capH, Z1 = pKey,
                X2 = cx + capW * 0.5f, Y2 = footY, Z2 = pKey, Color = col,
            });
            depths.Add(pz);
            tris.Add(new RasterTri
            {
                X0 = cx - capW * 0.5f, Y0 = footY - capH, Z0 = pKey,
                X1 = cx + capW * 0.5f, Y1 = footY, Z1 = pKey,
                X2 = cx - capW * 0.5f, Y2 = footY, Z2 = pKey, Color = col,
            });
            depths.Add(pz);
        }
        LastDrawnTriangles = tris.Count;
        if (Ps1Preview)
        {
            // algoritmo do pintor: do mais longe para o mais perto (a Ordering Table do PS1), sem z-buffer
            RasterTri[] sorted = [.. tris];
            float[] keys = [.. depths];
            for (int i = 0; i < keys.Length; i++) keys[i] = -keys[i]; // mais longe primeiro
            Array.Sort(keys, sorted);
            raster.Fill(sorted, depthTest: false);
            raster.Lines(lines, depthTest: false);
            if (bgPixels != null) BlitFundoNosVazios(raster, bgPixels, FundoCameraLargura, FundoCameraAltura, FundoCameraOpacidade);
            else if (skyCfg != null) BlitCeuOotNosVazios(raster, proj, skyCfg, SkyPreviewHour, SkyCloudYaw, Ps1Preview);
            BlitPoeiraFlipbookNoRaster(raster, proj, PoeiraParticulas, rh, Ps1Preview);
            raster.QuantizeTo15Bit(Dithering); // framebuffer de 15 bits (com o pontilhado do GPU nos degradês e texturas)
            if (FiltroCrt) raster.ApplyCrtFilter();
        }
        else if (Channel == ViewportChannel.Overdraw)
        {
            LastOverdraw = raster.Overdraw(tris); // 30/10: a contagem de camadas, sem o arame
        }
        else
        {
            raster.Fill(tris, depthTest: true);
            raster.Lines(lines, depthTest: fill);
            if (bgPixels != null) BlitFundoNosVazios(raster, bgPixels, FundoCameraLargura, FundoCameraAltura, FundoCameraOpacidade);
            else if (skyCfg != null) BlitCeuOotNosVazios(raster, proj, skyCfg, SkyPreviewHour, SkyCloudYaw, Ps1Preview);
            BlitPoeiraFlipbookNoRaster(raster, proj, PoeiraParticulas, rh, Ps1Preview);
            if (FiltroCrt) raster.ApplyCrtFilter();
        }
    }

    private static void BlitCeuOotNosVazios(SoftRaster raster, FrameProjector proj, Ps1Engine.Core.World.WorldSkyDef cfg, float hour, float cloudYaw, bool ps1Preview)
    {
        int[] px = raster.Pixels;
        int rw = raster.Width, rh = raster.Height;
        if (rw <= 0 || rh <= 0) return;

        bool ootFlags = cfg.CicloDiaNoite || cfg.SkyboxNuvens || cfg.MostrarSolELua || cfg.SincronizarLuzENeblina;
        Ps1Engine.Core.World.SkySample s = Ps1Engine.Core.World.SkyCycleMath.Sample(hour);
        byte zr, zg, zb, mr, mg, mb, hr, hg, hb;
        if (ootFlags)
        {
            zr = s.Zenith.R; zg = s.Zenith.G; zb = s.Zenith.B;
            mr = s.Mid.R; mg = s.Mid.G; mb = s.Mid.B;
            hr = s.Horizon.R; hg = s.Horizon.G; hb = s.Horizon.B;
        }
        else
        {
            zr = (byte)cfg.Topo[0]; zg = (byte)cfg.Topo[1]; zb = (byte)cfg.Topo[2];
            int[] mid = cfg.Meio ?? [(cfg.Topo[0] + 140) / 2, (cfg.Topo[1] + 160) / 2, (cfg.Topo[2] + 185) / 2];
            mr = (byte)mid[0]; mg = (byte)mid[1]; mb = (byte)mid[2];
            hr = 180; hg = 200; hb = 220;
        }

        // Pré-calcula projeção de tela para Sol e Lua (se ativados)
        bool drawSun = cfg.MostrarSolELua && s.SunAlpha > 0.03f;
        bool drawMoon = cfg.MostrarSolELua && s.MoonAlpha > 0.03f;
        float sunSx = 0, sunSy = 0, moonSx = 0, moonSy = 0;
        float fovScale = proj.Orthographic ? rh * 0.65f : proj.Focal;
        if (drawSun)
        {
            float sz = Vector3.Dot(s.SunDirection, proj.F);
            if (sz > 0.05f)
            {
                float inv = fovScale / sz;
                sunSx = proj.Cx + Vector3.Dot(s.SunDirection, proj.R) * inv;
                sunSy = proj.Cy - Vector3.Dot(s.SunDirection, proj.U) * inv;
            }
            else drawSun = false;
        }
        if (drawMoon)
        {
            float mz = Vector3.Dot(s.MoonDirection, proj.F);
            if (mz > 0.05f)
            {
                float inv = fovScale / mz;
                moonSx = proj.Cx + Vector3.Dot(s.MoonDirection, proj.R) * inv;
                moonSy = proj.Cy - Vector3.Dot(s.MoonDirection, proj.U) * inv;
            }
            else drawMoon = false;
        }

        static byte LerpB(byte a, byte b, float t) => (byte)Math.Clamp((int)MathF.Round(a + (b - a) * t), 0, 255);
        static float SmoothNoise(float u, float v)
        {
            float a = MathF.Sin(u * 6.283185f + MathF.Cos(v * 6.283185f));
            float b = MathF.Sin((u * 13.0f - v * 7.0f) * 3.14159f) * 0.5f;
            float c = MathF.Cos((u * 23.0f + v * 19.0f) * 3.14159f) * 0.25f;
            return Math.Clamp((a + b + c + 1.4f) * 0.34f, 0f, 1f);
        }

        float invF = 1f / MathF.Max(1f, fovScale);
        float sunRad = (ps1Preview ? 14f : rh * 0.055f) * (1f + 0.35f * s.EveningBlend);
        float moonRad = ps1Preview ? 10f : rh * 0.04f;
        uint starSeed = (uint)(cfg.Semente * 2654435761u + 0x9E37u);

        for (int y = 0; y < rh; y++)
        {
            int dstRow = y * rw;
            float py = (proj.Cy - y) * invF;
            for (int x = 0; x < rw; x++)
            {
                if (px[dstRow + x] != 0) continue;
                float ppx = (x - proj.Cx) * invF;
                Vector3 ray = Vector3.Normalize(proj.F + proj.R * ppx + proj.U * py);
                float upY = -ray.Y; // PS1: Y para baixo => acima do horizonte é negativo
                float absUp = MathF.Abs(upY);
                float tSky = Math.Clamp(absUp * 1.15f, 0f, 1f);
                byte rr, gg, bb;
                if (tSky < 0.4f)
                {
                    float u = tSky / 0.4f;
                    rr = LerpB(hr, mr, u); gg = LerpB(hg, mg, u); bb = LerpB(hb, mb, u);
                }
                else
                {
                    float u = (tSky - 0.4f) / 0.6f;
                    byte topR = upY >= 0 ? zr : mr, topG = upY >= 0 ? zg : mg, topB = upY >= 0 ? zb : mb;
                    rr = LerpB(mr, topR, u); gg = LerpB(mg, topG, u); bb = LerpB(mb, topB, u);
                }

                // Estrelas noturnas acima do horizonte
                if (upY > 0.06f && cfg.Estrelas > 0 && s.StarAlpha > 0.05f)
                {
                    uint bx = (uint)((MathF.Atan2(ray.X, ray.Z) + MathF.PI) * 32f);
                    uint by = (uint)(absUp * 48f);
                    uint hh = (bx * 73856093u) ^ (by * 19349663u) ^ starSeed;
                    if ((hh & 511u) < (uint)Math.Clamp(cfg.Estrelas / 8, 1, 16))
                    {
                        float sb = s.StarAlpha * (cfg.Brilho / 255f);
                        rr = (byte)Math.Min(255, rr + (int)(220 * sb));
                        gg = (byte)Math.Min(255, gg + (int)(225 * sb));
                        bb = (byte)Math.Min(255, bb + (int)(245 * sb));
                    }
                }

                // Nuvens OoT rotativas (espelhadas abaixo do horizonte)
                if (cfg.SkyboxNuvens)
                {
                    float az = (MathF.Atan2(ray.X, ray.Z) + cloudYaw) / (2f * MathF.PI) + 0.5f;
                    float el = MathF.Min(0.95f, absUp);
                    float n = SmoothNoise(az * 2f, el * 1.4f);
                    float mask = Math.Clamp((n - 0.48f) * 2.4f, 0f, 1f) * (0.28f + 0.72f * Math.Clamp(absUp * 2.5f, 0f, 1f));
                    if (upY < 0f) mask *= 0.65f;
                    if (mask > 0.01f)
                    {
                        rr = LerpB(rr, s.CloudTint.R, mask * 0.75f);
                        gg = LerpB(gg, s.CloudTint.G, mask * 0.75f);
                        bb = LerpB(bb, s.CloudTint.B, mask * 0.75f);
                    }
                }

                if (drawSun && upY > -0.08f)
                {
                    float dx = x - sunSx, dy = y - sunSy;
                    float d = MathF.Sqrt(dx * dx + dy * dy);
                    if (d < sunRad * 2.2f)
                    {
                        float glow = Math.Clamp(1f - d / (sunRad * 2.2f), 0f, 1f) * s.SunAlpha;
                        glow = glow * glow;
                        rr = (byte)Math.Min(255, rr + (int)(s.SunColor.R * glow));
                        gg = (byte)Math.Min(255, gg + (int)(s.SunColor.G * glow));
                        bb = (byte)Math.Min(255, bb + (int)(s.SunColor.B * glow));
                    }
                }
                if (drawMoon && upY > -0.05f)
                {
                    float dx = x - moonSx, dy = y - moonSy;
                    float d = MathF.Sqrt(dx * dx + dy * dy);
                    if (d < moonRad)
                    {
                        float shade = (0.78f + 0.22f * MathF.Sin((dx / moonRad) * 2.1f + (dy / moonRad) * 1.7f)) * s.MoonAlpha;
                        rr = LerpB(rr, (byte)(232 * shade), s.MoonAlpha);
                        gg = LerpB(gg, (byte)(236 * shade), s.MoonAlpha);
                        bb = LerpB(bb, (byte)(248 * shade), s.MoonAlpha);
                    }
                }

                px[dstRow + x] = unchecked((int)0xFF000000u) | (rr << 16) | (gg << 8) | bb;
            }
        }
    }

    private static void BlitPoeiraFlipbookNoRaster(SoftRaster raster, FrameProjector proj,
        IReadOnlyList<ViewportPoeiraParticula> parts, int rh, bool ps1Preview)
    {
        if (parts.Count == 0) return;
        int[] px = raster.Pixels;
        int rw = raster.Width, rH = raster.Height;
        int[][] frames = Ps1Engine.Core.Assets.Ps1PoeiraFlipbook.GerarQuadros32x32();
        float scaleFactor = ps1Preview ? rh / 240f : rh / 240f;

        foreach (ViewportPoeiraParticula p in parts)
        {
            ViewVertex vv = proj.View(p.Pos);
            if (!proj.Orthographic && vv.Z < proj.Near) continue;
            var (sx, sy, _) = proj.Screen(vv);
            float t = p.Duracao > 0f ? Math.Clamp(p.Idade / p.Duracao, 0f, 0.999f) : 0f;
            int span = Math.Max(1, p.QuadroFim - p.QuadroIni + 1);
            int frameIdx = Math.Clamp(p.QuadroIni + (int)(t * span), 0, 7);
            int[] tex = frames[frameIdx];

            float sizeWorld = p.EscalaIni + (p.EscalaFim - p.EscalaIni) * t;
            float pxRadius = proj.Orthographic
                ? sizeWorld * 28f * scaleFactor
                : (proj.Focal * sizeWorld * 0.42f) / Math.Max(0.4f, vv.Z);
            int half = Math.Clamp((int)MathF.Round(pxRadius), 4, Math.Max(rH / 2, 120));

            int x0 = Math.Max(0, (int)MathF.Round(sx - half)), x1 = Math.Min(rw - 1, (int)MathF.Round(sx + half));
            int y0 = Math.Max(0, (int)MathF.Round(sy - half)), y1 = Math.Min(rH - 1, (int)MathF.Round(sy + half));
            if (x1 <= x0 || y1 <= y0) continue;

            float fadeAlpha = 1f - t * 0.35f;
            int denom = Math.Max(1, half * 2);
            for (int y = y0; y <= y1; y++)
            {
                int ty = Math.Clamp((int)((y - (sy - half)) * 32f / denom), 0, 31);
                int row = y * rw;
                int trow = ty * 32;
                for (int x = x0; x <= x1; x++)
                {
                    int tx = Math.Clamp((int)((x - (sx - half)) * 32f / denom), 0, 31);
                    int tc = tex[trow + tx];
                    int a = (int)(((tc >> 24) & 255) * fadeAlpha);
                    if (a < 8) continue;
                    int lum = (tc >> 16) & 255;
                    int fr = p.R * lum / 255, fg = p.G * lum / 255, fb = p.B * lum / 255;
                    int bg = px[row + x];
                    int br = (bg >> 16) & 255, bgc = (bg >> 8) & 255, bb = bg & 255;
                    int nr = (br * (255 - a) + fr * a) / 255;
                    int ng = (bgc * (255 - a) + fg * a) / 255;
                    int nb = (bb * (255 - a) + fb * a) / 255;
                    px[row + x] = unchecked((int)0xFF000000u) | (nr << 16) | (ng << 8) | nb;
                }
            }
        }
    }

    private static void BlitFundoNosVazios(SoftRaster raster, int[] bg, int bw, int bh, float opacidade = 1f)
    {
        int[] px = raster.Pixels;
        int rw = raster.Width, rh = raster.Height;
        int alpha = Math.Clamp((int)MathF.Round(opacidade * 255f), 0, 255);
        for (int y = 0; y < rh; y++)
        {
            int sy = Math.Clamp(y * bh / Math.Max(1, rh), 0, bh - 1);
            int dstRow = y * rw;
            int srcRow = sy * bw;
            for (int x = 0; x < rw; x++)
            {
                int cur = px[dstRow + x];
                if (cur != 0 && alpha >= 254) continue;
                int sx = Math.Clamp(x * bw / Math.Max(1, rw), 0, bw - 1);
                int bgc = bg[srcRow + sx];
                if (cur == 0 && alpha >= 254)
                {
                    px[dstRow + x] = bgc;
                    continue;
                }
                if (alpha <= 1) continue;
                // Quando os painéis pré-renderizados estão em fade (<100%), mistura com a geometria 3D / oclusores verdes por baixo
                int r0 = (cur >> 16) & 255, g0 = (cur >> 8) & 255, b0 = cur & 255;
                int r1 = (bgc >> 16) & 255, g1 = (bgc >> 8) & 255, b1 = bgc & 255;
                int nr = (r0 * (255 - alpha) + r1 * alpha) / 255;
                int ng = (g0 * (255 - alpha) + g1 * alpha) / 255;
                int nb = (b0 * (255 - alpha) + b1 * alpha) / 255;
                px[dstRow + x] = unchecked((int)0xFF000000u) | (nr << 16) | (ng << 8) | nb;
            }
        }
    }

    /// <summary>
    /// Recorta o polígono projetado na margem de uma imagem de largura w e altura h (uma imagem de folga para cada lado).
    /// A chave de profundidade (1/z ou −z) varia em linha reta na tela, então a interpolação do recorte é exata.
    /// </summary>
    internal static List<ScreenVertex> GuardClip(ScreenVertex[] poly, int w, int h)
    {
        var cur = new List<ScreenVertex>(poly);
        float minX = -w, minY = -h, maxX = 2f * w, maxY = 2f * h;
        if (cur.TrueForAll(p => p.X >= minX && p.X <= maxX && p.Y >= minY && p.Y <= maxY)) return cur;
        foreach (int side in new[] { 0, 1, 2, 3 })
        {
            var next = new List<ScreenVertex>(cur.Count + 2);
            float D(ScreenVertex p) => side switch { 0 => p.X - minX, 1 => maxX - p.X, 2 => p.Y - minY, _ => maxY - p.Y };
            for (int i = 0; i < cur.Count; i++)
            {
                var a = cur[i];
                var b = cur[(i + 1) % cur.Count];
                float da = D(a), db = D(b);
                if (da >= 0) next.Add(a);
                if ((da >= 0) != (db >= 0))
                {
                    // sempre do vértice de dentro para o de fora (16/11/2026): a aresta comum de dois triângulos é
                    // percorrida de A para B num e de B para A no outro; em float os dois pontos de corte saíam diferentes
                    // e abriam uma fresta de 1 pixel entre eles (o ViewportRayCheckTests achou no piso visto de perto)
                    var (p, q, dp, dq) = da >= 0 ? (a, b, da, db) : (b, a, db, da);
                    next.Add(p.Lerp(q, dp / (dp - dq)));
                }
            }
            cur = next;
            if (cur.Count < 3) return cur;
        }
        return cur;
    }

    /// <summary>Faces do cenário com a normal mais para cima que isto (Y para baixo) são chão: −3686/4096 no jogo.</summary>
    public const float FloorNormalY = -3686f / 4096f;

    /// <summary>Até esta altura (metros) a face voltada para cima conta como chão (RR_FLOOR_MAX_H no jogo).</summary>
    public const float FloorMaxHeight = 307f / 1024f;

    /// <summary>Recorta o polígono (na vista) no plano z = near; devolve quantos vértices sobraram (0, 3 ou 4).</summary>
    private static int ClipNear(ViewVertex[] input, int n, float near, ViewVertex[] output)
    {
        int m = 0;
        for (int i = 0; i < n; i++)
        {
            ViewVertex a = input[i], b = input[(i + 1) % n];
            bool ina = a.Z >= near, inb = b.Z >= near;
            if (ina && m < output.Length) output[m++] = a;
            if (ina != inb && m < output.Length)
            {
                // do vértice de dentro para o de fora, como no GuardClip: a aresta comum dá o mesmo ponto nos dois triângulos
                ViewVertex p = ina ? a : b, q = ina ? b : a;
                output[m++] = p.Lerp(q, (near - p.Z) / (q.Z - p.Z));
            }
        }
        return m;
    }

    /// <summary>Entrega a imagem do rasterizador ao compositor (cópia própria por quadro, ver RasterDrawOperation).</summary>
    private void PresentRaster(DrawingContext ctx, float w, float h)
    {
        // Prévia PS1: pixels grandes, sem suavizar; edição: a imagem já tem o tamanho da tela
        ctx.Custom(new RasterDrawOperation(new Rect(0, 0, w, h), _raster.Pixels, _raster.Width, _raster.Height, nearest: Ps1Preview));
    }

    /// <summary>Caixas de arame da sala e dos portais, com rótulo e marcador de chegada.</summary>
    /// <summary>O mapa de calor do robô de QA: cada ponto vira um ladrilho meio transparente no chão, com a borda da cor.</summary>
    private void DrawMapaCalor(DrawingContext ctx, float w, float h)
    {
        foreach (CalorMarca m in MapaCalor)
        {
            float r = m.Lado / 2;
            Vector3[] c = [m.Centro + new Vector3(-r, 0, -r), m.Centro + new Vector3(r, 0, -r), m.Centro + new Vector3(r, 0, r), m.Centro + new Vector3(-r, 0, r)];
            ScreenPoint[] s = [.. c.Select(p => Camera.Project(p, w, h))];
            if (s.Any(p => !p.Visible)) continue;
            var g = new StreamGeometry();
            using (StreamGeometryContext gc = g.Open())
            {
                gc.BeginFigure(new Point(s[0].X, s[0].Y), true);
                for (int i = 1; i < 4; i++) gc.LineTo(new Point(s[i].X, s[i].Y));
                gc.EndFigure(true);
            }
            ctx.DrawGeometry(new ImmutableSolidColorBrush(Color.FromArgb(0x80, m.Cor.R, m.Cor.G, m.Cor.B)), new Pen(new ImmutableSolidColorBrush(m.Cor), 1.2), g);
            if (m.Rotulo.Length > 0)
            {
                ScreenPoint lp = Camera.Project(m.Centro, w, h);
                if (lp.Visible) Text(ctx, m.Rotulo, new Point(lp.X + 4, lp.Y - 14), 10, new ImmutableSolidColorBrush(m.Cor));
            }
        }
    }

    private void DrawOverlays(DrawingContext ctx, float w, float h)
    {
        foreach (ViewportOverlay o in Overlays)
        {
            var pen = new Pen(new ImmutableSolidColorBrush(o.Color), 1.6, dashStyle: DashStyle.Dash);
            Vector3 a = o.Min, b = o.Max;
            Vector3[] c =
            [
                new(a.X, a.Y, a.Z), new(b.X, a.Y, a.Z), new(b.X, a.Y, b.Z), new(a.X, a.Y, b.Z),
                new(a.X, b.Y, a.Z), new(b.X, b.Y, a.Z), new(b.X, b.Y, b.Z), new(a.X, b.Y, b.Z),
            ];
            if (MathF.Abs(o.YawDegrees) > 0.01f)
            {
                Vector3 ctr = (a + b) * 0.5f;
                var rot = Matrix4x4.CreateRotationY(o.YawDegrees * (MathF.PI / 180f));
                for (int i = 0; i < 8; i++)
                    c[i] = ctr + Vector3.Transform(c[i] - ctr, rot);
            }
            for (int i = 0; i < 4; i++)
            {
                DrawSegment(ctx, c[i], c[(i + 1) % 4], pen, w, h);
                DrawSegment(ctx, c[i + 4], c[(i + 1) % 4 + 4], pen, w, h);
                DrawSegment(ctx, c[i], c[i + 4], pen, w, h);
            }
            // rótulo no meio do lado de cima (Y menor = mais alto no PS1)
            ScreenPoint lp = Camera.Project(new Vector3((a.X + b.X) / 2, MathF.Min(a.Y, b.Y), (a.Z + b.Z) / 2), w, h);
            if (ShowOverlayLabels && lp.Visible && o.Label.Length > 0)
            {
                // o contorno escuro deixa o rótulo legível sobre a parede clara e sobre o céu
                foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
                    Text(ctx, o.Label, new Point(lp.X + 4 + dx, lp.Y - 16 + dy), 11, Brushes.Black);
                Text(ctx, o.Label, new Point(lp.X + 4, lp.Y - 16), 11, new ImmutableSolidColorBrush(o.Color));
            }
            if (o.Marker is { } m)
            {
                var mp = new Pen(new ImmutableSolidColorBrush(o.Color), 2);
                const float r = 0.25f;
                DrawSegment(ctx, m - new Vector3(r, 0, 0), m + new Vector3(r, 0, 0), mp, w, h);
                DrawSegment(ctx, m - new Vector3(0, 0, r), m + new Vector3(0, 0, r), mp, w, h);
                DrawSegment(ctx, m, m - new Vector3(0, 1.5f, 0), mp, w, h); // altura do jogador
            }
        }
        if (ModoRaioXPreRender)
        {
            // Pirâmides de visão (frustum) das câmeras fixas + rótulo
            foreach (SceneObject cam in _scene.Objects.Where(o => o.Kind == ObjectKind.Camera && !o.Hidden))
            {
                bool sel = _scene.IsSelected(cam.Id);
                var cp = new Pen(new ImmutableSolidColorBrush(Color.Parse(sel ? "#F9E2AF" : "#E6EDF3")), sel ? 2.0 : 1.3);
                Matrix4x4 wm = _scene.WorldMatrix(cam);
                Vector3 pos = Vector3.Transform(Vector3.Zero, wm);
                Vector3 cFwd = Vector3.TransformNormal(Vector3.UnitZ, wm);
                if (cFwd.LengthSquared() < 1e-8f) cFwd = Vector3.UnitZ;
                cFwd = Vector3.Normalize(cFwd);
                float cFov = cam.CameraFov ?? (Atmosphere is { } at0 ? 2f * MathF.Atan(120f / Ps1AtmospherePresets.EffectiveH(at0)) * 180f / MathF.PI : 50.2f);
                Vector3[] q = CameraFixaOps.CantosFrustum(pos, cFwd, -Vector3.UnitY, cFov, 4f / 3f, 2.2f);
                for (int i = 0; i < 4; i++)
                {
                    DrawSegment(ctx, pos, q[i], cp, w, h);
                    DrawSegment(ctx, q[i], q[(i + 1) % 4], cp, w, h);
                }
                ScreenPoint sp = Camera.Project(pos, w, h);
                if (ShowOverlayLabels && sp.Visible)
                {
                    string lbl = string.IsNullOrWhiteSpace(cam.FundoImagem) ? $"📷 {cam.Name}" : $"📷 {cam.Name} [320×240]";
                    Text(ctx, lbl, new Point(sp.X + 6, sp.Y - 14), 11, new ImmutableSolidColorBrush(Color.Parse(sel ? "#F9E2AF" : "#E6EDF3")));
                }
            }
        }
        if (FundoCameraPixels != null && MascarasCameraAtiva is { Count: > 0 } masks)
        {
            float sx = w / 320f, sy = h / 240f;
            var mPen = new Pen(new ImmutableSolidColorBrush(Color.Parse("#89DCEB")), 1.6, dashStyle: DashStyle.Dash);
            foreach (FundoMascaraDef mk in masks)
            {
                var rect = new Rect(mk.X * sx, mk.Y * sy, mk.W * sx, mk.H * sy);
                ctx.DrawRectangle(null, mPen, rect);
                Text(ctx, string.Create(CultureInfo.InvariantCulture, $"Máscara Z={mk.ProfundidadeMetros:0.##}m"),
                    new Point(rect.X + 3, rect.Y + 2), 10, new ImmutableSolidColorBrush(Color.Parse("#89DCEB")));
            }
        }
    }

    private static readonly IPen EditWirePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x10, 0x10, 0x10)), 1);
    private static readonly IBrush VertexBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x10, 0x10, 0x10));
    private static readonly IBrush VertexSelectedBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x00));

    /// <summary>Acima disso o desenho não testa se cada ponto está escondido (fica lento).</summary>
    private const int VisibilityTestMaxTriangles = 4000;

    /// <summary>Modo Edição: pontos dos vértices (modo vértice) ou dos centros das faces de frente (modo face).</summary>
    private void DrawEditPoints(DrawingContext ctx, float w, float h)
    {
        if (_scene.Edit is not { } e || _scene.EditObject is not { } o) return;
        SceneMesh m = o.Mesh;
        Matrix4x4 world = _scene.WorldMatrix(o);
        bool test = m.Triangles.Count <= VisibilityTestMaxTriangles;
        if (e.PorVertices)
        {
            HashSet<int> ocultos = e.VerticesOcultos(m);
            if (e.Mode == MeshSelectMode.Edge) DrawArestasEscolhidas(ctx, e, m, world, w, h);
            for (int i = 0; i < m.Positions.Count; i++)
            {
                if (ocultos.Contains(i)) continue;
                Vector3 p = Vector3.Transform(m.Positions[i], world);
                ScreenPoint sp = Camera.Project(p, w, h);
                if (!sp.Visible) continue;
                bool sel = e.Vertices.Contains(i);
                if (!sel && test && !MeshPick.IsVisible(m, world, Camera, p)) continue;
                ctx.DrawEllipse(sel ? VertexSelectedBrush : VertexBrush, null, new Point(sp.X, sp.Y), sel ? 3.5 : 2.5, sel ? 3.5 : 2.5);
            }
        }
        else
        {
            var (fwd, _, _) = Camera.Basis();
            for (int f = 0; f < m.Triangles.Count; f++)
            {
                if (e.Ocultas.Contains(f)) continue;
                MeshTriangle t = m.Triangles[f];
                Vector3 a = Vector3.Transform(m.Positions[t.I0], world), b = Vector3.Transform(m.Positions[t.I1], world),
                    c = Vector3.Transform(m.Positions[t.I2], world);
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(n, fwd) >= 0) continue;
                Vector3 center = (a + b + c) / 3 + Vector3.Normalize(n) * 1e-3f;
                bool sel = e.Faces.Contains(f);
                if (!sel && test && !MeshPick.IsVisible(m, world, Camera, center)) continue;
                ScreenPoint sp = Camera.Project(center, w, h);
                if (sp.Visible) ctx.FillRectangle(sel ? VertexSelectedBrush : VertexBrush, new Rect(sp.X - 2.5, sp.Y - 2.5, 5, 5));
            }
        }
    }

    private static readonly IPen ArestaEscolhidaPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x00)), 2.5);

    /// <summary>Modo aresta (tecla 2): as arestas com os 2 vértices escolhidos, em laranja por cima.</summary>
    private void DrawArestasEscolhidas(DrawingContext ctx, MeshEditState e, SceneMesh m, Matrix4x4 world, float w, float h)
    {
        if (e.Vertices.Count < 2) return;
        foreach (var (a, b) in ModelagemExtra.ArestasEscolhidas(m, e))
        {
            ScreenPoint pa = Camera.Project(Vector3.Transform(m.Positions[a], world), w, h), pb = Camera.Project(Vector3.Transform(m.Positions[b], world), w, h);
            if (pa.Visible && pb.Visible) ctx.DrawLine(ArestaEscolhidaPen, new Point(pa.X, pa.Y), new Point(pb.X, pb.Y));
        }
    }

    private void DrawBox(DrawingContext ctx)
    {
        if (!_boxDragging) return;
        var r = new Rect(_boxStart, _boxEnd).Normalize();
        ctx.DrawRectangle(new ImmutableSolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
            new Pen(Brushes.White, 1, dashStyle: DashStyle.Dash), r);
    }

    /// <summary>Ponto de origem dos objetos selecionados (como o Blender).</summary>
    private void DrawOrigins(DrawingContext ctx, IReadOnlyList<ViewportItem> items, float w, float h)
    {
        foreach (ViewportItem it in items.Where(i => i.Selected))
        {
            ScreenPoint p = Camera.Project(Vector3.Transform(Vector3.Zero, it.World), w, h);
            if (p.Visible) ctx.DrawEllipse(it.Active ? Brushes.Orange : Brushes.DarkOrange, new Pen(Brushes.Black, 1), new Point(p.X, p.Y), 3.5, 3.5);
        }
    }

    private void DrawGizmo(DrawingContext ctx)
    {
        if (Tool == ViewportTool.Select || _session is { } s && !_sessionFromGizmo || SelectionPivot() is not { } pivot) return;
        AxisLock locked = _session?.Lock ?? AxisLock.None;
        foreach (var (axis, pts) in GizmoShapes(pivot))
        {
            if (pts.Count < 2) continue;
            if (locked != AxisLock.None && locked != axis) continue; // durante o arrasto, só a alça usada
            Color c = axis == AxisLock.X ? AxisX : axis == AxisLock.Y ? AxisY : AxisZ;
            var pen = new Pen(new SolidColorBrush(c), 3);
            for (int i = 0; i + 1 < pts.Count; i++) ctx.DrawLine(pen, pts[i], pts[i + 1]);
            if (Tool != ViewportTool.Rotate)
            {
                Point tip = pts[^1];
                if (Tool == ViewportTool.Scale) ctx.FillRectangle(new SolidColorBrush(c), new Rect(tip.X - 5, tip.Y - 5, 10, 10));
                else ctx.DrawEllipse(new SolidColorBrush(c), null, tip, 6, 6);
            }
        }
    }

    private void DrawAxisGizmo(DrawingContext ctx, float h)
    {
        var (f, r, u) = Camera.Basis();
        var center = new Point(50, h - 58);
        var axes = new (Vector3 Dir, Color Color, string Label)[]
        {
            (Vector3.UnitX, AxisX, "X"), (EixosPs2 ? -Vector3.UnitY : Vector3.UnitY, AxisY, "Y"), (Vector3.UnitZ, AxisZ, "Z"),
        };
        foreach (var (dir, color, label) in axes.OrderByDescending(a => Vector3.Dot(a.Dir, f)))
        {
            var tip = new Point(center.X + Vector3.Dot(dir, r) * 32, center.Y - Vector3.Dot(dir, u) * 32);
            var brush = new ImmutableSolidColorBrush(color);
            ctx.DrawLine(new Pen(brush, 2), center, tip);
            ctx.DrawEllipse(brush, null, tip, 8, 8);
            var ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 10, Brushes.Black);
            ctx.DrawText(ft, new Point(tip.X - ft.Width / 2, tip.Y - ft.Height / 2));
        }
        Text(ctx, EixosPs2 ? "Y para cima (PS2)" : "Y para baixo (PS1)", new Point(center.X - 38, center.Y + 34), 9, HintBrush);
    }

    /// <summary>30/10: o último overdraw medido (o canal Overdraw).</summary>
    internal OverdrawStats LastOverdraw { get; private set; }

    private string SelectionDimensionsText()
    {
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        bool any = false;
        if (_scene.Edit is { } e && _scene.EditObject is { } eo)
        {
            Matrix4x4 wm = _scene.WorldMatrix(eo);
            foreach (int i in e.AffectedVertices(eo.Mesh))
            {
                if (i < 0 || i >= eo.Mesh.Positions.Count) continue;
                Vector3 wp = Vector3.Transform(eo.Mesh.Positions[i], wm);
                min = Vector3.Min(min, wp); max = Vector3.Max(max, wp); any = true;
            }
        }
        else
        {
            foreach (SceneObject o in _scene.SelectedObjects.Where(x => !x.Hidden && x.Kind != ObjectKind.Camera))
            {
                Matrix4x4 wm = _scene.WorldMatrix(o);
                foreach (Vector3 lp in o.Mesh.Positions)
                {
                    Vector3 wp = Vector3.Transform(lp, wm);
                    min = Vector3.Min(min, wp); max = Vector3.Max(max, wp); any = true;
                }
            }
        }
        if (!any) return string.Empty;
        Vector3 d = max - min;
        return string.Create(CultureInfo.InvariantCulture, $" · {d.X:0.00}×{d.Y:0.00}×{d.Z:0.00} m");
    }

    private void DrawOverlayText(DrawingContext ctx, IReadOnlyList<ViewportItem> items, float w, float h)
    {
        string mode = (Camera.Orthographic ? "Ortográfica" : "Perspectiva") + (Camera.ViewName == "Livre" ? string.Empty : " · " + Camera.ViewName);
        if (!Ps1Preview && Channel == ViewportChannel.Overdraw)
        {
            OverdrawStats o = LastOverdraw;
            mode += string.Create(CultureInfo.InvariantCulture,
                $" · Overdraw: {o.Media:0.0} camadas em média ({o.PctCoberto:0}% da tela), pior {o.Pior}, {o.Pct4Mais:0.0}% com 4 ou mais (azul 1, verde 2, amarelo 3, laranja 4, vermelho 5+, branco 8+)");
        }
        if (Ps1Preview)
        {
            mode += w < 760
                ? " · Prévia PS1 (240p, 15 bits)" + (Atmosphere is { } at0 ? $" · {at0.Name}" : "")
                : " · Prévia PS1 (240 linhas, cor de 15 bits, ordem do PS1, sem faces de costas, luz do jogo" + (Atmosphere is { } at ? $", atmosfera: {at.Name}" + (at.HasFog ? string.Create(CultureInfo.InvariantCulture, $", neblina {at.NearZ / 1024f:0.#}–{at.FarZ / 1024f:0.#} m a partir do alvo da vista)") : ")") : ")");
        }
        Text(ctx, mode, new Point(10, 8), 12, TextBrush);
        int sel = items.Count(i => i.Selected);
        string dims = SelectionDimensionsText();
        string vSnap = VertexSnap ? " · [Snap Vértice]" : string.Empty;
        string propTxt = _scene.Edit != null && EdicaoProporcional ? string.Create(CultureInfo.InvariantCulture, $" · [Proporcional {RaioProporcional:0.00}m]") : string.Empty;
        string vPaintTxt = PinturaVerticeAtiva
            ? (PincelVerticeAo ? string.Create(CultureInfo.InvariantCulture, $" · [🎨 Pintar AO {RaioPincelVertice:0.00}m]") : string.Create(CultureInfo.InvariantCulture, $" · [🎨 Pintar cor {RaioPincelVertice:0.00}m]"))
            : string.Empty;
        if (_scene.Edit != null) Text(ctx, EditStatus() + dims + vSnap + propTxt + vPaintTxt, new Point(10, 26), 11, ModalBrush);
        else Text(ctx, $"Objetos: {_scene.Objects.Count} · selecionados: {sel}{dims}{vSnap}{vPaintTxt}", new Point(10, 26), 11, HintBrush);
        if (_boxArmed && !_boxDragging) Text(ctx, "Caixa de seleção: arraste com o botão esquerdo", new Point(10, 44), 12, ModalBrush);
        if (_session != null)
        {
            Text(ctx, _session.Description + "   (Enter/clique confirma · Esc cancela · X/Y/Z trava · Ctrl encaixa)", new Point(10, 44), 12, ModalBrush);
        }
        if (_scene.Objects.Count == 0)
        {
            var ft = new FormattedText("Arraste um arquivo 3D para cá, clique em \"Importar modelo...\"\nou use Shift+A para adicionar uma forma\n(OBJ, glTF/GLB, FBX, PLY ou TMD)",
                CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 14, HintBrush) { TextAlignment = TextAlignment.Center };
            ctx.DrawText(ft, new Point((w - ft.Width) / 2, (h - ft.Height) / 2));
        }
        Text(ctx, _scene.Edit != null
                ? "Tab: sair · 1/2/3: V/A/F · G/R/S · E: extrudar · I: inset · K: cortar · F: face · M: mesclar · V: snap"
                : SomenteVer ? (PontoArmado ? "📍 Clique no chão para pôr o ponto · arrastar gira a vista · roda: aproximar" : "Clique numa marca para escolher · arrastar ou botão do meio: girar a vista · Shift + meio: mover · roda: aproximar · Home: ver tudo")
                : "Clique: selecionar · Tab: editar malha · G/R/S · V: snap · Ctrl+J: unir · Botão direito+WASD: navegar · Ctrl+Z: desfazer",
            new Point(124, h - 20), 10, HintBrush);
        if (LastDrawnTriangles >= MaxDrawnTriangles)
        {
            Text(ctx, $"Desenhando só {MaxDrawnTriangles} triângulos (cena grande demais para a prévia)", new Point(10, 62), 11, Brushes.Orange);
        }
        if (BudgetSummary is { Length: > 0 } summary)
        {
            // regra de peso do PS1: resumo no canto de cima à direita (detalhe no painel da sala)
            var ft = new FormattedText(summary, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 12, new ImmutableSolidColorBrush(BudgetColor));
            var box = new Rect(w - ft.Width - 18, 26, ft.Width + 12, ft.Height + 6); // segunda linha: a primeira é o modo da vista
            ctx.FillRectangle(new ImmutableSolidColorBrush(Color.FromArgb(0xC0, 0x11, 0x11, 0x1B)), box);
            ctx.DrawText(ft, new Point(box.X + 6, box.Y + 3));
        }
    }

    /// <summary>Resumo da regra de peso do PS1 da sala aberta (vazio = não mostra).</summary>
    public string BudgetSummary { get; set; } = string.Empty;

    public Color BudgetColor { get; set; } = Colors.White;

    private static void Text(DrawingContext ctx, string s, Point at, double size, IBrush brush) =>
        ctx.DrawText(new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush), at);
}
