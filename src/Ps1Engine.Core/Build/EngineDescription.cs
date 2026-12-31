using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Build;

/// <summary>Uma função C do runtime do jogo (lida do cabeçalho).</summary>
public sealed record ApiFunction(string Name, string Signature, string Comment);

/// <summary>Um cabeçalho do jogo: o resumo (o comentário do topo) e as funções.</summary>
public sealed record ApiHeader(string Header, string Summary, List<ApiFunction> Functions);

/// <summary>Um arquivo que o projeto pode ter: onde fica, para que serve, se existe neste projeto e onde ler mais.</summary>
public sealed record ProjectFileInfo(string Path, string Purpose, bool Exists, string Doc);

/// <summary>Um formato de arquivo aceito.</summary>
public sealed record FormatInfo(string Extension, string What, string Where);

/// <summary>
/// O que um agente de IA precisa saber para criar um jogo com esta engine (F12, T12.4: <c>ps1cli describe --json</c>):
/// limites do PS1 (os mesmos que o build e a regra de peso usam), formatos aceitos, arquivos do projeto, as duas
/// linguagens de script (eventos e IA, com as palavras que os compiladores aceitam), os comandos verificados e a API C
/// do jogo — lida dos cabeçalhos de verdade do projeto (include/*.h), então nunca fica desatualizada.
/// </summary>
public sealed class EngineDescription
{
    public string Engine { get; init; } = "Vektor Engine";

    public Dictionary<string, object> Hardware { get; init; } = [];

    public List<FormatInfo> Formats { get; init; } = [];

    public List<ProjectFileInfo> ProjectFiles { get; init; } = [];

    public Dictionary<string, List<string>> Languages { get; init; } = [];

    public List<string> Commands { get; init; } = [];

    public List<ApiHeader> RuntimeApi { get; init; } = [];

    public List<string> Docs { get; init; } = [];

    public static EngineDescription Build(string projectDir)
    {
        ArgumentNullException.ThrowIfNull(projectDir);
        bool E(string rel) => File.Exists(Path.Combine(projectDir, rel)) || Directory.Exists(Path.Combine(projectDir, rel));
        return new EngineDescription
        {
            Hardware = new Dictionary<string, object>
            {
                ["cpu"] = "MIPS R3000A a 33,87 MHz, sem ponto flutuante e sem cache de dados (1 KB de scratchpad)",
                ["gte"] = "coprocessador de geometria: matriz 3x3 + translação em Q12 (4096 = 1,0), projeção H/Z, NCLIP, neblina (DPCS)",
                ["ram_bytes"] = World.Ps1Budget.RamBytesTotal,
                ["vram"] = "1 MB, 1024x512 unidades de 16 bits; framebuffers à esquerda, texturas depois (ScreenMode.TextureAreaX)",
                ["spu_bytes"] = World.Ps1Budget.SoundAreaBytes,
                ["lines_per_frame_ntsc"] = World.Ps1Budget.LinesPerFrame,
                ["screen_widths"] = World.ScreenMode.Widths,
                ["screen_heights"] = new[] { 240, 480 },
                ["max_triangles_per_frame"] = World.WorldBuilder.MaxTrianglesPerFrame,
                ["max_enemies_per_room"] = World.WorldBuilder.MaxEnemiesPerRoom,
                ["max_triangles_per_character"] = World.CharacterBuilder.MaxTriangles,
                ["units_per_meter"] = World.WorldBuilder.UnitsPerMeter,
                ["gpu_lines_per_textured_pixel"] = World.Ps1Budget.TexturedLinesPerPixel,
                ["cpu_lines_per_room_triangle"] = World.Ps1Budget.RoomLinesPerTriangle,
            },
            Formats =
            [
                new(".glb/.gltf/.obj/.fbx/.ply", "modelo 3D (importado com UV e textura)", "Viewport 3D → Abrir"),
                new(".png/.bmp/.jpg/.tga", "imagem: vira TIM de 4 ou 8 bits (textura) ou 16 bits (abertura, capas)", "assets/textures"),
                new(".tim", "textura do PS1 (o build acha o lugar na VRAM)", "assets/textures"),
                new(".tmd", "malha do PS1 (o build gera das cenas)", "assets/models"),
                new(".wav", "som (vira VAG) ou faixa de música do CD", "audio/, music/"),
                new(".vag", "som ADPCM da SPU", "assets/audio"),
                new(".str", "vídeo MDEC + som XA (psxavenc)", "assets/video"),
                new(".xa", "música XA intercalada", "assets/xa"),
                new(".ttf/.otf", "fonte (vira atlas TIM)", "fonts.json"),
                new(".ps1s", "scripts de eventos (linguagem pt-BR)", "eventos.ps1s"),
                new(".ps1ia", "IA de um personagem (linguagem pt-BR)", "ia/"),
                new(".CHR", "malha e poses de um personagem (gerado)", "assets/chars"),
            ],
            ProjectFiles =
            [
                new("rooms.json", "as salas: cena, atmosfera, neblina, luz, interações, perigos, neblina em imagem", E("rooms.json"), "docs/MANUAL_DE_USO.md"),
                new("scenes/sala_N.ps1scene.json", "a geometria de cada sala (Viewport 3D)", E("scenes"), "docs/VIEWPORT_3D.md"),
                new("characters/*.ps1char.json", "personagens com peças e animações", E("characters"), "docs/PERSONAGENS_NO_CD.md"),
                new("ia/*.ps1ia", "a IA de cada personagem (sem arquivo: a IA de sempre)", E("ia"), "docs/IA_DOS_PERSONAGENS.md"),
                new("eventos.ps1s", "os eventos do jogo (mensagens, flags, itens, sons)", E("eventos.ps1s"), "docs/SCRIPTS.md"),
                new("game_flow.json", "roteiro: título, final, abertura, carregamento, resolução, lanterna", E("game_flow.json"), "docs/MANUAL_DE_USO.md"),
                new("controls.json", "botões de cada ação", E("controls.json"), "docs/MANUAL_DE_USO.md"),
                new("sounds.json", "sons do jogo", E("sounds.json"), "docs/SONS_DO_JOGO.md"),
                new("music.json", "músicas (CD-DA e XA), ambientes e sustos", E("music.json"), "docs/MANUAL_DE_USO.md"),
                new("videos.json", "vídeos (FMV)", E("videos.json"), "docs/VIDEO_FMV.md"),
                new("fonts.json", "fontes e estilos de texto", E("fonts.json"), "docs/MANUAL_DE_USO.md"),
                new("hud.json", "estilo da barra de vida", E("hud.json"), "docs/MANUAL_DE_USO.md"),
                new("cutscenes.json", "cenas (câmera, trilha, legendas)", E("cutscenes.json"), "docs/MANUAL_DE_USO.md"),
                new("certificacao.json", "perfil do build e orçamentos", E("certificacao.json"), "docs/CERTIFICACAO.md"),
                new("src/*.c, include/*.h", "o jogo em C (os *_data.c são gerados pelo build: não edite)", E("src"), "docs/RECEITAS_C.md"),
            ],
            Languages = new Dictionary<string, List<string>>
            {
                ["eventos.ps1s: quando"] = [.. Scripting.ScriptCompiler.EventNames],
                ["eventos.ps1s: comandos"] = [.. Scripting.ScriptCompiler.CommandNames],
                ["ia: funções"] = [.. Scripting.AiCompiler.Funcs.Keys.Order(StringComparer.Ordinal)],
                ["ia: ações"] = ["parar", "andar_para_jogador [correndo]", "fugir_do_jogador [correndo]", "andar_frente [correndo]", "olhar_para_jogador", "girar N", "atacar", "animar \"clipe\"", "som ID", "emitir N"],
                ["ia: estrutura"] = ["personagem \"Nome\"", "var nome = 0", "estado nome", "se / senao / fim", "ir estado", "x = expressão", "números: 8m 50cm 2s 300ms 90°"],
            },
            Commands =
            [
                "ps1cli new <nome> [--modelo referencia|casa]  — projeto novo que compila e dá boot",
                "ps1cli build [projeto] [--perfil desenvolvimento|certificacao|distribuicao] [--json]  — compila e gera o CD",
                "ps1cli run [projeto] [--seconds N] [--until MARCADOR] [--sem-build] [--json]  — roda no DuckStation e lê o TTY",
                "ps1cli describe [projeto] --json  — esta descrição",
                "ps1cli vivo iniciar|atualizar|parar [projeto]  — atualização ao vivo: o jogo no emulador recarrega a sala e os scripts sem reiniciar",
                "ps1cli pilha [projeto] --json  — pior caminho de pilha do último build (grafo de chamadas do GCC) contra a RAM livre",
                "ps1cli fita gravar|parar|repetir [projeto] [--fita arquivo] --json  — grava uma partida, repete sem janela (estado igual: REPLAYTEST) e gera o gráfico do custo por quadro",
                "ps1cli assets [projeto] [--json]  — só o estágio dos assets",
                "ps1cli convert texture|audio|mesh <entrada> <saída> [--json]",
                "ps1cli toolchain [--json]  — confere o GCC MIPS",
                "python tools/verify/verify.py all  — o gate completo (o que vale como prova)",
            ],
            RuntimeApi = LerApiDoProjeto(projectDir),
            Docs = ["docs/IA_CRIANDO_JOGOS.md", "docs/RECEITAS_C.md", "docs/ATUALIZACAO_AO_VIVO.md", "docs/MANUAL_DE_USO.md", "docs/IA_DOS_PERSONAGENS.md", "docs/SCRIPTS.md", "GATES.md"],
        };
    }

    private static readonly Regex Proto = new(@"^(?<ret>[A-Za-z_][\w\s\*]*?)\b(?<name>[A-Za-z_]\w*)\s*\((?<args>[^;{}]*)\)\s*;", RegexOptions.Compiled);

    /// <summary>As funções públicas dos cabeçalhos do jogo (protótipos terminados em ';'), com o comentário logo acima.</summary>
    /// <summary>
    /// P07 (16/11/2026, o gate dotnet): os cabeçalhos do jogo de PS1. Desde a engine única, o projeto guarda só os dele
    /// (como o <c>jogo_config.h</c>); os da engine ficam em <c>engines/ps1/include</c> (<see cref="AtualizarEngine.EngineUnicaPs1"/>).
    /// O do projeto vale quando os dois têm o mesmo nome. Antes do conserto, o <c>ps1cli ia</c> lia só os do projeto e
    /// descrevia a engine com 4 funções.
    /// </summary>
    public static List<ApiHeader> LerApiDoProjeto(string projectDir)
    {
        List<ApiHeader> api = ReadApi(Path.Combine(projectDir, "include"));
        if (AtualizarEngine.EngineUnicaPs1(projectDir) is { } engine)
        {
            var doProjeto = new HashSet<string>(api.Select(h => h.Header), StringComparer.Ordinal);
            api.AddRange(ReadApi(Path.Combine(engine, "include")).Where(h => !doProjeto.Contains(h.Header)));
            api.Sort((a, b) => string.CompareOrdinal(a.Header, b.Header));
        }
        return api;
    }

    public static List<ApiHeader> ReadApi(string includeDir)
    {
        var list = new List<ApiHeader>();
        if (!Directory.Exists(includeDir)) return list;
        foreach (string f in Directory.EnumerateFiles(includeDir, "*.h").OrderBy(x => x, StringComparer.Ordinal))
        {
            string name = Path.GetFileName(f);
            if (name.StartsWith("psx", StringComparison.Ordinal) || name.StartsWith("ps1_lib", StringComparison.Ordinal)) continue; // SDK
            string[] lines = File.ReadAllLines(f);
            string summary = Summary(lines);
            var funcs = new List<ApiFunction>();
            string pending = "";
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i].Trim();
                if (l.StartsWith("/*", StringComparison.Ordinal) || l.StartsWith('*') || l.StartsWith("//", StringComparison.Ordinal))
                {
                    string text = l.TrimStart('/', '*', ' ').TrimEnd('*', '/', ' ');
                    if (l.StartsWith("/*", StringComparison.Ordinal)) pending = "";
                    if (text.Length > 0) pending = (pending + " " + text).Trim();
                    continue;
                }
                // protótipo que continua na linha de baixo
                string joined = l;
                int j = i;
                while (joined.Contains('(', StringComparison.Ordinal) && !joined.Contains(';', StringComparison.Ordinal) && j + 1 < lines.Length && j - i < 4)
                {
                    joined += " " + lines[++j].Trim();
                }
                Match m = Proto.Match(joined);
                if (m.Success && !joined.StartsWith("typedef", StringComparison.Ordinal) && !joined.StartsWith('#') &&
                    !joined.StartsWith("return", StringComparison.Ordinal) && !joined.Contains("static inline", StringComparison.Ordinal))
                {
                    funcs.Add(new ApiFunction(m.Groups["name"].Value, Regex.Replace(joined, @"\s+", " "), pending.Length > 240 ? pending[..240] + "…" : pending));
                    i = j;
                }
                if (l.Length > 0) pending = "";
            }
            if (funcs.Count > 0) list.Add(new ApiHeader(name, summary, funcs));
        }
        return list;
    }

    private static string Summary(string[] lines)
    {
        var sb = new List<string>();
        foreach (string raw in lines.Take(30))
        {
            string l = raw.Trim();
            if (l.StartsWith('#')) break;
            string t = l.TrimStart('/', '*', ' ').TrimEnd('*', '/', ' ');
            if (t.Length == 0 || t.All(c => c == '=')) continue;
            sb.Add(t);
            if (sb.Count >= 3) break;
        }
        return string.Join(" ", sb);
    }
}
