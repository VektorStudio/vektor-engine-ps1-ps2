using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Build;

/// <summary>Erro de compilação estruturado (extraído da saída real do GCC/ld).</summary>
public sealed record BuildDiagnostic(string File, int Line, int Column, string Severity, string Message);

public sealed class Ps1BuildResult
{
    public bool Success { get; set; }
    public string ProjectPath { get; set; } = string.Empty;
    public string ExePath { get; set; } = string.Empty;
    public string CdExePath { get; set; } = string.Empty;
    public string SystemCnfPath { get; set; } = string.Empty;
    public string MapPath { get; set; } = string.Empty;
    public string BinPath { get; set; } = string.Empty;
    public string CuePath { get; set; } = string.Empty;
    public string TempDir { get; set; } = string.Empty;
    public string TempBinPath { get; set; } = string.Empty;
    public string TempCuePath { get; set; } = string.Empty;
    public int ExeSizeBytes { get; set; }
    public int BinSizeBytes { get; set; }
    public int ErrorCount { get; set; }
    public List<string> Errors { get; set; } = [];
    public List<BuildDiagnostic> Diagnostics { get; set; } = [];
    public string CompilerOutput { get; set; } = string.Empty;

    /// <summary>Relatório de certificação (todas as auditorias numa tabela), gravado em build/certificacao.txt/.json.</summary>
    public CertificationReport? Certification { get; set; }
    public long DurationMs { get; set; }
    public uint TextBytes { get; set; }
    public uint RodataBytes { get; set; }
    public uint DataBytes { get; set; }
    public uint BssBytes { get; set; }
    public uint ScratchpadBytes { get; set; }
    public uint TotalRamUsedBytes { get; set; }
    public uint KernelBytes { get; set; } = 64U * 1024U;
    public uint StackBytes { get; set; } = 16U * 1024U;
    public uint ProgramBytes { get; set; }
    public int DynamicHeapAvailableBytes { get; set; }
    public bool HeapCriticalWarning { get; set; }
    public bool RamOverflow { get; set; }
    public bool ScratchpadOverflow { get; set; }

    /// <summary>Multi-CD (DT-119): os discos gravados um por um (null = o build não chegou lá; Total 1 = disco único).</summary>
    public CdRom.MultiDiscoResult? Discos { get; set; }
}

/// <summary>
/// Compila um projeto de jogo PS1 de verdade: <c>make all iso</c> com o GCC MIPS, lê o mapa gerado pelo
/// linker, valida o PS-X EXE e a imagem ISO9660 produzidos.
/// <para>
/// Bugs R-03/R-04/R-33: a versão anterior não compilava nada. Gerava um MAIN.EXE de zeros, um output.map com
/// texto fixo, um CD de 16 setores vazios e copiava tudo para o projeto real (inclusive quando chamada pelos
/// testes). Esta classe não fabrica artefatos: se uma etapa falha, <see cref="Ps1BuildResult.Success"/> é falso
/// e <see cref="Ps1BuildResult.Errors"/> traz o motivo real.
/// </para>
/// </summary>
public static partial class Ps1ProjectBuilder
{
    public const uint Ps1RamTotalBytes = 2048U * 1024U;
    public const uint Ps1BiosReservedBytes = 64U * 1024U;
    public const uint Ps1StackReservedBytes = 16U * 1024U;
    public const uint Ps1UsableRamBytes = Ps1RamTotalBytes - Ps1BiosReservedBytes;
    public const uint Ps1ScratchpadTotalBytes = 1024U;
    public const string DefaultProjectRelativePath = "projects/MeuJogoPS1";
    private static readonly string[] LintFolders = ["src", "include"];

    /// <summary>Verifica se há instruções de hardware FPU MIPS CP1 proibidas no silício R3000A.</summary>
    public static bool HasHardwareFpuInstructions(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;
        return FpuRegex().IsMatch(code);
    }

    /// <summary>Verifica se há uso proibido de ponto flutuante (float/double) no código-fonte.</summary>
    public static bool HasSiliconFloatViolation(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;

        string clean = Regex.Replace(code, @"/\*.*?\*/", " ", RegexOptions.Singleline);
        clean = Regex.Replace(clean, @"""(\\[\s\S]|[^""\\])*""", "\" \"");
        clean = Regex.Replace(clean, @"'(\\[\s\S]|[^'\\])*'", "' '");

        foreach (string rawLine in clean.Split(["\r\n", "\r", "\n"], StringSplitOptions.None))
        {
            string line = rawLine.Trim();
            int commentIdx = line.IndexOf("//", StringComparison.Ordinal);
            if (commentIdx >= 0)
            {
                line = line[..commentIdx].Trim();
            }
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#')) continue;
            if (line.Contains("-msoft-float", StringComparison.Ordinal) || line.Contains("-mno-fpu", StringComparison.Ordinal)) continue;
            if (FloatRegex().IsMatch(line)) return true;
        }
        return HasHardwareFpuInstructions(clean);
    }

    /// <summary>
    /// Resolve o diretório do projeto. Com caminho explícito, usa-o (e falha se não existir). Sem caminho, usa
    /// <c>projects/MeuJogoPS1</c> dentro da raiz do repositório (pasta com Ps1EngineStudio.sln). Não procura
    /// cópias soltas em outras pastas (bug R-23).
    /// </summary>
    public static string ResolveProjectDirectory(string? projectDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(projectDirectory))
        {
            return Path.GetFullPath(projectDirectory);
        }
        string root = WorkspaceLocator.FindRoot()
            ?? throw new InvalidOperationException($"Raiz do repositório não encontrada ({WorkspaceLocator.SolutionFile}); informe o diretório do projeto.");
        return Path.GetFullPath(Path.Combine(root, DefaultProjectRelativePath));
    }

    /// <summary>Com "1", compila no modo ao vivo (PS1_HOTRELOAD: o jogo lê da pasta do PC pelo PCDrv; ver LiveSession).</summary>
    public const string LiveModeVariable = "PS1_BUILD_LIVE";

    /// <summary>"gravar" (PS1_HOTRELOAD + PS1_RECORD) ou "repetir" (PS1_REPLAY): os builds de fita (TapeSession);
    /// "diario": o disco de análise para o console (make DIARIO=1: o jogo final com o diário no cartão, em
    /// output/game_analise.cue); "final": o disco do jogador, sem os autotestes (make FINAL=1, output/game_final.cue).</summary>
    public const string TapeModeVariable = "PS1_BUILD_TAPE";

    /// <summary>Compila o projeto com <c>make all iso</c>. <paramref name="onOutputLine"/> recebe a saída ao vivo.</summary>
    public static Ps1BuildResult BuildProject(string? projectDirectory = null, Action<string>? onOutputLine = null,
        ToolchainManager? toolchain = null)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var result = new Ps1BuildResult();
        try
        {
            result.ProjectPath = ResolveProjectDirectory(projectDirectory);
            BuildCore(result, toolchain ?? new ToolchainManager(), onOutputLine);
        }
        catch (InvalidOperationException ex)
        {
            Fail(result, ex.Message);
        }
        result.DurationMs = sw.ElapsedMilliseconds;
        result.ErrorCount = result.Errors.Count;
        result.Success = result.Errors.Count == 0;
        return result;
    }

    private static void BuildCore(Ps1BuildResult result, ToolchainManager toolchain, Action<string>? log)
    {
        string dir = result.ProjectPath;
        if (!Directory.Exists(dir) || !File.Exists(Path.Combine(dir, "Makefile")))
        {
            Fail(result, $"Projeto inválido: '{dir}' não existe ou não tem Makefile.");
            return;
        }

        Ps1ToolchainReport tc = toolchain.CheckPs1();
        if (!tc.Ready)
        {
            foreach (ToolInfo t in tc.All.Where(t => !t.Ok))
            {
                Fail(result, $"Toolchain: {t.Name} {t.Problem}.");
            }
            return;
        }
        log?.Invoke($"Toolchain: GCC {tc.Gcc.Version} ({tc.Gcc.Path}), make {tc.Make.Version}, python {tc.Python.Version}");

        if (!LintFloat(result, dir))
        {
            return;
        }

        BuildProfile profile = Ps1Certification.ProfileFor(dir);
        // o jogo 2D (item 51d): o jogo2d.json no lugar do mundo 3D; o C sai do Jogo2dGerador
        if (Jogo2d.Jogo2dInfo.Eh2d(dir))
        {
            var prob2d = new List<string>();
            bool ok2d = Jogo2d.Ps1Jogo2d.Preparar(dir, prob2d);
            foreach (string p2 in prob2d) log?.Invoke("Jogo 2D: " + p2);
            if (!ok2d)
            {
                foreach (string p2 in prob2d.Where(p2 => !p2.StartsWith("aviso", StringComparison.Ordinal))) Fail(result, "Jogo 2D: " + p2);
                return;
            }
            log?.Invoke("Jogo 2D: src/jogo2d_dados.c gerado.");
            // DT-451 (03/12/2026): o vídeo da marca da engine na abertura do 2D, o mesmo do 3D (o video2d.c toca)
            if (File.Exists(Path.Combine(dir, "src", "video2d.c")))
            {
                var v2d = Video.GameVideos.Build(dir, log);
                foreach (string line in v2d.Log) log?.Invoke(line);
                if (!v2d.Ok)
                {
                    foreach (string p in v2d.Problems) Fail(result, p);
                    return;
                }
                string cdVideo = Path.Combine(dir, "cd", "ASSETS", "VIDEO"), video = Path.Combine(dir, "assets", "video");
                if (Directory.Exists(cdVideo)) Directory.Delete(cdVideo, true);
                if (v2d.Videos.Count > 0)
                {
                    Directory.CreateDirectory(cdVideo);
                    foreach (string str in Directory.GetFiles(video, "*.str", SearchOption.TopDirectoryOnly))
                        File.Copy(str, Path.Combine(cdVideo, Path.GetFileNameWithoutExtension(str).ToUpperInvariant() + ".STR"), true);
                }
            }
        }
        else
        {
            // mundo (rooms.json + cenas do viewport) -> world_rooms_data.c e TMD das salas, antes de copiar os assets
            var world = World.WorldBuilder.BuildIfPresent(dir);
            if (world != null)
            {
                foreach (string line in world.Log) log?.Invoke("Mundo: " + line);
                if (!world.Ok)
                {
                    foreach (string p in world.Problems) Fail(result, $"Mundo: {p}");
                    return;
                }
            }

            // personagens (characters/*.ps1char.json) -> src/characters_data.c
            var chars = World.CharacterBuilder.Build(dir);
            foreach (string line in chars.Log) log?.Invoke(line);
            if (!chars.Ok)
            {
                foreach (string p in chars.Problems) Fail(result, $"Personagens: {p}");
                return;
            }

            // barra de vida (hud.json) -> src/hud_data.c e o retrato provisório (antes de copiar os assets)
            var hud = Hud.GameHud.Build(dir);
            foreach (string line in hud.Log) log?.Invoke(line);
            if (!hud.Ok)
            {
                foreach (string p in hud.Problems) Fail(result, $"Barra de vida: {p}");
                return;
            }

            // controles (controls.json) -> src/controls_data.c
            var controls = Input.GameControls.Build(dir);
            foreach (string w in controls.Warnings) log?.Invoke("Controles: " + w);
            if (!controls.Ok)
            {
                foreach (string p in controls.Problems) Fail(result, $"Controles: {p}");
                return;
            }

            // sons do jogo (sounds.json + biblioteca local) -> assets/audio/m_*.vag e src/sound_bank_data.c
            // H8: a prova de que o jogo pode ser terminado (só o log: um jogo em construção ainda pode não ter final)
            if (world != null)
                foreach (string l in Scripting.ProvaDoFinal.Linhas(Scripting.ProvaDoFinal.Analisar(dir))) log?.Invoke(l);
            var sounds = Audio.GameSounds.Build(dir, null, world?.Rooms.Select(r => r.Reverb).ToList());
            foreach (string line in sounds.Log) log?.Invoke(line);
            if (!sounds.Ok)
            {
                foreach (string p in sounds.Problems) Fail(result, p);
                return;
            }

            // fontes (fonts.json) -> assets/fonts/*.tim e src/font_data.c
            var fonts = Fonts.FontBuilder.Build(dir);
            foreach (string line in fonts.Log) log?.Invoke(line);
            if (!fonts.Ok)
            {
                foreach (string p in fonts.Problems) Fail(result, p);
                return;
            }

            // músicas (music.json + FFmpeg) -> music/NN_*.wav (faixas do CD) e src/music_data.c
            var music = Audio.MusicBuilder.Build(dir, log);
            foreach (string line in music.Log) log?.Invoke(line);
            if (!music.Ok)
            {
                foreach (string p in music.Problems) Fail(result, p);
                return;
            }

            // vídeos (videos.json + psxavenc) -> assets/video/*.str e src/video_data.c
            var videos = Video.GameVideos.Build(dir, log);
            foreach (string line in videos.Log) log?.Invoke(line);
            if (!videos.Ok)
            {
                foreach (string p in videos.Problems) Fail(result, p);
                return;
            }

            // scripts do projeto (eventos.ps1s) -> src/scripts_data.c (bytecode da VM); erro de script para o build
            if (File.Exists(Scripting.DialogoArquivo.PathIn(dir)))
            {
                Scripting.DialogoArquivo dlg = Scripting.DialogoArquivo.LoadOrDefaults(dir);
                Scripting.ArvoreDialogo.SincronizarNoEventosPs1s(dir, dlg);
            }
            var arsenalRes = Gameplay.ArsenalCodegen.BuildIfPresent(dir);
            foreach (string line in arsenalRes.Log) log?.Invoke(line);
            if (!arsenalRes.Ok)
            {
                foreach (string p in arsenalRes.Problems) Fail(result, p);
                return;
            }
            var m2dRes = Jogo2d.Motor2dCodegen.BuildIfPresent(dir);
            foreach (string line in m2dRes.Log) log?.Invoke(line);
            if (!m2dRes.Ok)
            {
                foreach (string p in m2dRes.Problems) Fail(result, p);
                return;
            }
            Scripting.CompiledScript scripts = Scripting.ScriptCompiler.BuildProject(dir);
            if (!scripts.Ok)
            {
                foreach (string p in scripts.Errors) Fail(result, $"Scripts ({Scripting.ScriptCompiler.FileName}): {p}");
                return;
            }
            log?.Invoke($"Scripts: {scripts.Handlers.Count} 'quando', {scripts.Code.Length} bytes de bytecode, {scripts.Strings.Count} frase(s).");

            // IA dos personagens (ia/*.ps1ia) -> src/ai_data.c; erro de IA para o build
            List<string> aiErrors = Scripting.AiCompiler.BuildProject(dir);
            if (aiErrors.Count > 0)
            {
                foreach (string p in aiErrors) Fail(result, $"IA ({Scripting.AiCompiler.Folder}/): {p}");
                return;
            }
            int aiCount = Scripting.AiCompiler.CompileProject(dir).Count;
            log?.Invoke(aiCount > 0 ? $"IA: {aiCount} personagem(ns) com IA por script." : "IA: nenhum script (os inimigos usam a IA de sempre).");

            // os sprites 2D (assets/sprites) -> assets/textures/spr_NN.tim e src/sprites_data.c (antes da cópia para o CD)
            if (AtualizarEngine.TemModuloPs1(dir, "sprite3d.c")) // P07: no projeto ou na engine única
            {
                var avisos = new List<string>();
                int sprites = Sprites.Ps1Sprites.Gerar(dir, avisos);
                foreach (string a in avisos) log?.Invoke("Sprites: " + a);
                log?.Invoke($"Sprites 2D: {sprites} atlas.");
            }

            // E3: os idiomas (src/lang_data.c), depois de todos os dados gerados (os textos vêm deles)
            if (AtualizarEngine.TemModuloPs1(dir, "lang.c"))
            {
                var probIdioma = new List<string>();
                log?.Invoke(World.Idiomas.Gerar(dir, probIdioma));
                foreach (string p in probIdioma) Fail(result, p);
                if (probIdioma.Count > 0) return;
            }

            var staged = Assets.AssetCdStager.Stage(dir);
            if (!staged.Success)
            {
                foreach (string e in staged.Errors)
                {
                    Fail(result, $"Asset inválido: {e}");
                }
                return;
            }
            foreach (string w in staged.Warnings) log?.Invoke("Aviso: " + w);
            log?.Invoke($"Assets: {staged.Staged.Count} arquivo(s) validados e copiados para cd/ASSETS");
            // CT1: o que o jogo pede e não tem, e o aprovado que agora vai para o disco
            foreach (string w in Producao.ConteudoDoJogo.AvisosDoBuild(dir)) log?.Invoke("Aviso: " + w);
            Producao.ConteudoDoJogo.MarcarNoDisco(dir);

            // CP5: o código do jogo (codigo/*.c) entra no link; o ganchos.h é sempre o da engine atual
            if (Directory.Exists(Path.Combine(dir, GanchosDoJogo.Pasta)))
            {
                GanchosDoJogo.Preparar(dir);
                foreach (string a in GanchosDoJogo.Conferir(dir)) log?.Invoke("Aviso: " + a);
            }

            // CP1: os parâmetros do jogo no cd/PARAM.BIN (o global e cada sala na ordem do rooms.json, pelo id da sala)
            World.WorldFile? wfParam = World.WorldFile.TryLoadQuiet(dir, []);
            bool temRegraSala = wfParam != null && wfParam.Rooms.Any(r => r.PermitirPulo == false || r.ImpedirQuedaBorda || r.AlturaDanoQueda > 0f);
            if (File.Exists(Path.Combine(dir, Common.ParametrosDoJogo.Arquivo)) || temRegraSala)
            {
                try
                {
                    var salas = (wfParam ?? World.WorldFile.Load(Path.Combine(dir, World.WorldFile.FileName))).Rooms.Select(r => r.Id.ToString(CultureInfo.InvariantCulture)).ToList();
                    var p = Common.ParametrosDoJogo.Carregar(dir, ps2: false);
                    p.AplicarRegrasDeSalas(wfParam);
                    byte[] bloco = p.Compilar(salas);
                    File.WriteAllBytes(Path.Combine(dir, "cd", Common.ParametrosDoJogo.ArquivoDisco), bloco);
                    log?.Invoke($"Parâmetros: cd/{Common.ParametrosDoJogo.ArquivoDisco} com {salas.Count} sala(s), {bloco.Length} bytes");
                }
                catch (InvalidDataException ex)
                {
                    Fail(result, ex.Message);
                    return;
                }
            }

            // distribuição: a auditoria roda antes de compilar e para o build (nada de disco com recurso acima do limite)
            if (profile == BuildProfile.Distribuicao)
            {
                CertificationReport pre = Ps1Certification.Audit(dir, profile);
                if (pre.BuildFailed)
                {
                    Ps1Certification.Write(dir, pre);
                    result.Certification = pre;
                    log?.Invoke(pre.ToText());
                    foreach (AuditEntry e in pre.Entries.Where(e => e.Severity == AuditSeverity.BuildFalhou))
                    {
                        Fail(result, $"BUILD FALHOU (distribuição): {e.Resource} ({e.Type}) {e.Current}, permitido {e.Allowed}. {e.Advice}");
                    }
                    return;
                }
            }

        }

        var env = new Dictionary<string, string> { ["PATH"] = tc.BuildPath(Environment.GetEnvironmentVariable("PATH") ?? string.Empty) };
        // modo ao vivo (PS1_HOTRELOAD) ou normal: trocar de modo limpa os objetos (o make não sabe que a opção mudou, e um
        // objeto do modo ao vivo num disco normal travaria o console de verdade)
        bool live = Environment.GetEnvironmentVariable(LiveModeVariable) == "1";
        string? tape = Environment.GetEnvironmentVariable(TapeModeVariable);
        string mode = tape is "gravar" or "repetir" or "diario" or "final" ? tape : live ? "vivo" : "normal", modeFile = Path.Combine(dir, "build", "modo.txt");
        string oldMode = File.Exists(modeFile) ? File.ReadAllText(modeFile).Trim() : "normal";
        if (oldMode != mode)
        {
            log?.Invoke($"Modo do build: {oldMode} -> {mode} (limpando os objetos).");
            // o clean apaga o output/game.*: o disco de teste (game_teste.*) não pode levar junto o disco final
            string[] guardar = mode is "diario" or "final" ? ["game.bin", "game.cue"] : [];
            var guardados = new List<(string De, string Para)>();
            foreach (string nome in guardar)
            {
                string de = Path.Combine(dir, "output", nome), para = de + ".guardado";
                if (File.Exists(de))
                {
                    File.Move(de, para, overwrite: true);
                    guardados.Add((para, de));
                }
            }
            ProcessRunner.Run(tc.Make.Path!, ["-C", dir, "clean"], dir, TimeSpan.FromMinutes(2), env, log);
            foreach ((string de, string para) in guardados) File.Move(de, para, overwrite: true);
        }
        string[] makeArgs = mode switch
        {
            "vivo" => ["-C", dir, "all", "iso", "EXTRA_CFLAGS=-DPS1_HOTRELOAD"],
            "gravar" => ["-C", dir, "all", "iso", "EXTRA_CFLAGS=-DPS1_HOTRELOAD -DPS1_RECORD"],
            // P2 (30/10): a repetição lê a fita do PC aos pedaços (o PCDrv): a partida inteira, sem o limite do CD
            "repetir" => ["-C", dir, "all", "iso", "EXTRA_CFLAGS=-DPS1_HOTRELOAD -DPS1_REPLAY"],
            "diario" => ["-C", dir, "all", "iso", "DIARIO=1"],
            "final" => ["-C", dir, "all", "iso", "FINAL=1"],
            _ => ["-C", dir, "all", "iso"],
        };
        // A entrada Lite compila os dados do jogo contra a biblioteca binária distribuída, sem localizar
        // engines/ps1 ou sdk no workspace. A toolchain continua sendo instalada/configurada pelo usuário.
        if (Environment.GetEnvironmentVariable("PS1ENGINE_LITE") == "1")
        {
            string? liteHome = AtualizarEngine.LiteHomePs1() ?? Environment.GetEnvironmentVariable("PS1ENGINE_LITE_HOME");
            bool demo = File.Exists(Path.Combine(dir, "cd", "DEMO.BIN")) && mode is not ("gravar" or "repetir");
            string variante = mode switch
            {
                "final" => "final",
                "diario" => "diario",
                "vivo" => "vivo",
                "gravar" => "gravar",
                "repetir" => "repetir",
                _ => "dev",
            };
            string libName = variante switch
            {
                "dev" when !demo => "libvektor_ps1.a",
                "final" when !demo => "libvektor_ps1_final.a",
                _ => $"libvektor_ps1_{variante}{(demo ? "_demo" : string.Empty)}.a",
            };
            if (string.IsNullOrWhiteSpace(liteHome) || !File.Exists(Path.Combine(liteHome, "lib", libName)))
            {
                Fail(result, $"Pacote PS1 Lite incompleto: configure PS1ENGINE_LITE_HOME para a pasta que contém lib/{libName}.");
                return;
            }
            string makefileText = File.ReadAllText(Path.Combine(dir, "Makefile"));
            if (!makefileText.Contains("LITE_ENGINE", StringComparison.Ordinal))
            {
                Fail(result, "O Makefile deste projeto não suporta o modo binário Lite (LITE_ENGINE=1). Atualize a engine do projeto antes de compilar.");
                return;
            }
            string liteHomeMake;
            try
            {
                liteHomeMake = Ps1Engine.Core.Ps2.Ps2Ferramentas.SemEspacos(liteHome);
            }
            catch (InvalidOperationException ex)
            {
                Fail(result, $"Pacote PS1 Lite: {ex.Message}");
                return;
            }
            string liteLibMake = Ps1Engine.Core.Ps2.Ps2Ferramentas.SemEspacos(Path.Combine(liteHome!, "lib", libName)).Replace('\\', '/');
            makeArgs = [.. makeArgs, "LITE_ENGINE=1", $"LITE_HOME={liteHomeMake}", $"LITE_ENGINE_LIB={liteLibMake}"];
        }
        log?.Invoke($"$ make {string.Join(' ', makeArgs)}");
        ProcessResult make = ProcessRunner.Run(tc.Make.Path!, makeArgs, dir, TimeSpan.FromMinutes(10), env, log);
        if (make.Succeeded)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(modeFile)!);
            File.WriteAllText(modeFile, mode);
        }
        result.CompilerOutput = make.CombinedOutput;
        result.Diagnostics.AddRange(ParseDiagnostics(make.CombinedOutput));
        if (!make.Succeeded)
        {
            string reason = make.StartError ?? (make.TimedOut ? "make excedeu 10 minutos" : $"make saiu com código {make.ExitCode}");
            Fail(result, $"Compilação falhou: {reason}.");
            foreach (BuildDiagnostic d in result.Diagnostics.Where(d => d.Severity == "error"))
            {
                result.Errors.Add($"{d.File}:{d.Line}:{d.Column}: {d.Message}");
            }
            if (!result.Diagnostics.Any(d => d.Severity == "error"))
            {
                result.Errors.AddRange(make.CombinedOutput.Split('\n').Where(l => l.Contains("***", StringComparison.Ordinal) || l.Contains("undefined reference", StringComparison.Ordinal)).Select(l => l.Trim()).Take(20));
            }
            return;
        }

        result.ExePath = Path.Combine(dir, "build", "MAIN.EXE");
        result.CdExePath = Path.Combine(dir, "cd", "MAIN.EXE");
        result.SystemCnfPath = Path.Combine(dir, "cd", "SYSTEM.CNF");
        result.MapPath = Path.Combine(dir, "build", "output.map");
        string disco = mode switch { "diario" => "game_analise", "final" => "game_final", _ => "game" };
        result.BinPath = Path.Combine(dir, "output", disco + ".bin");
        result.CuePath = Path.Combine(dir, "output", disco + ".cue");

        if (!File.Exists(result.MapPath))
        {
            Fail(result, $"O linker não gerou {result.MapPath}.");
            return;
        }
        ParseAndValidateMemoryMap(File.ReadAllText(result.MapPath), result);

        string? exeProblem = ValidatePsxExe(result.ExePath);
        if (exeProblem != null)
        {
            Fail(result, exeProblem);
            return;
        }
        result.ExeSizeBytes = (int)new FileInfo(result.ExePath).Length;

        string? discProblem = ValidateDisc(result.BinPath, result.CuePath);
        if (discProblem != null)
        {
            Fail(result, discProblem);
            return;
        }
        result.BinSizeBytes = (int)new FileInfo(result.BinPath).Length;
        log?.Invoke($"MAIN.EXE {result.ExeSizeBytes} B, game.bin {result.BinSizeBytes} B, RAM do programa {result.ProgramBytes / 1024} KB");
        // H6: o mapa da RAM (as partes, os maiores arquivos e variáveis, a pilha) no log e em build/ram_mapa.txt
        if (RamMapa.Ler(dir, tc.Gcc.Path) is { } ramMapa)
        {
            foreach (string l in RamMapa.Linhas(ramMapa)) log?.Invoke(l);
            File.WriteAllText(Path.Combine(dir, "build", "ram_mapa.txt"), RamMapa.Tabela(ramMapa));
        }

        // Multi-CD: com salas em mais de um disco, um .bin/.cue por disco e o game.m3u (o game.bin continua com tudo)
        // (o jogo 2D é de um disco só: não tem salas)
        if (!Jogo2d.Jogo2dInfo.Eh2d(dir))
        {
            result.Discos = CdRom.Ps1MultiDisco.Masterizar(dir, tc.Python.Path!, log);
            foreach (string e in result.Discos.Erros) Fail(result, e);
            if (!result.Discos.Ok) return;
        }

        // certificação: todas as auditorias numa tabela (build/certificacao.txt e .json)
        CertificationReport report = Ps1Certification.Audit(dir, profile, World.Ps1Budget.RamFromMap(dir), result.BinSizeBytes);
        Ps1Certification.Write(dir, report);
        result.Certification = report;
        log?.Invoke($"Certificação ({profile}): {report.Entries.Count} auditorias, {report.Exceeded} acima do limite — build/{Ps1Certification.ReportText}");
        foreach (AuditEntry e in report.Entries.Where(e => e.Severity != AuditSeverity.Ok))
        {
            log?.Invoke($"  {CertificationReport.Mark(e.Severity)} {e.Resource} ({e.Type}): {e.Current}, permitido {e.Allowed}");
        }
        foreach (AuditEntry e in report.Entries.Where(e => e.Severity >= AuditSeverity.Erro))
        {
            Fail(result, $"{CertificationReport.Mark(e.Severity)} ({profile}): {e.Resource} ({e.Type}) {e.Current}, permitido {e.Allowed}. {e.Advice}");
        }
    }

    private static bool LintFloat(Ps1BuildResult result, string dir)
    {
        // P07: a engine única (engines/ps1) entra no linter junto com o src/ e o include/ do jogo
        string? engine = AtualizarEngine.EngineUnicaPs1(dir);
        IEnumerable<string> files = LintFolders
            .Select(d => Path.Combine(dir, d))
            .Concat(engine != null ? LintFolders.Select(d => Path.Combine(engine, d)) : [])
            .Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.*", SearchOption.AllDirectories))
            .Where(f => f.EndsWith(".c", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".h", StringComparison.OrdinalIgnoreCase));
        bool ok = true;
        foreach (string file in files)
        {
            // o linter de silício (bloco 4 das ferramentas, 23/10): o ponto flutuante e o buffer de DMA sem o alinhamento
            // de 4 bytes, com a linha e a coluna (vão para o log e para os diagnósticos do editor)
            string code = File.ReadAllText(file);
            string rel = Path.GetRelativePath(dir, file);
            foreach (LintAchado a in SilicioLinter.Flutuantes(code).Concat(SilicioLinter.Alinhamentos(code)))
            {
                Fail(result, $"{rel}:{a.Linha}:{a.Coluna}: Violação de silício R3000A: {a.Mensagem}");
                result.Diagnostics.Add(new BuildDiagnostic(rel, a.Linha, a.Coluna, "error", "silício: " + a.Mensagem));
                ok = false;
            }
            if (!ok) continue;
            if (HasHardwareFpuInstructions(code))
            {
                Fail(result, $"Violação de silício R3000A: instrução de FPU em '{rel}'.");
                ok = false;
            }
        }
        return ok;
    }

    private static void Fail(Ps1BuildResult result, string message)
    {
        result.Errors.Add(message);
        result.Success = false;
    }

    /// <summary>Extrai "arquivo:linha:coluna: error|warning: mensagem" da saída do GCC.</summary>
    public static IEnumerable<BuildDiagnostic> ParseDiagnostics(string output)
    {
        foreach (Match m in DiagnosticRegex().Matches(output ?? string.Empty))
        {
            yield return new BuildDiagnostic(m.Groups["file"].Value.Trim(),
                int.Parse(m.Groups["line"].Value, CultureInfo.InvariantCulture),
                m.Groups["col"].Success ? int.Parse(m.Groups["col"].Value, CultureInfo.InvariantCulture) : 0,
                m.Groups["sev"].Value.Contains("error", StringComparison.Ordinal) ? "error" : "warning",
                m.Groups["msg"].Value.Trim());
        }
    }

    /// <summary>Valida um PS-X EXE. Retorna null se válido, ou o motivo.</summary>
    public static string? ValidatePsxExe(string path)
    {
        if (!File.Exists(path)) return $"Executável não gerado: {path}";
        byte[] d = File.ReadAllBytes(path);
        if (d.Length >= 4 && d[0] == 0x7F && d[1] == (byte)'E' && d[2] == (byte)'L' && d[3] == (byte)'F')
            return $"{path} é um ELF renomeado (o elf2exe falhou).";
        if (d.Length < 0x800 || !d.AsSpan(0, 8).SequenceEqual("PS-X EXE"u8))
            return $"{path} não é um PS-X EXE.";
        uint tSize = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(0x1C));
        if (tSize == 0 || d.Length != 0x800 + tSize)
            return string.Create(CultureInfo.InvariantCulture, $"{path}: tamanho {d.Length} incoerente com t_size {tSize}.");
        if (d.AsSpan(0x800).IndexOfAnyExcept((byte)0) < 0)
            return $"{path}: corpo do executável todo zerado.";
        return null;
    }

    /// <summary>Valida a imagem: .cue presente, .bin múltiplo de 2352 com PVD ISO9660 ("CD001") no setor 16.</summary>
    public static string? ValidateDisc(string binPath, string cuePath)
    {
        if (!File.Exists(cuePath)) return $"Imagem não gerada: {cuePath}";
        if (!File.Exists(binPath)) return $"Imagem não gerada: {binPath}";
        long len = new FileInfo(binPath).Length;
        if (len % 2352 != 0 || len < 17 * 2352) return $"{binPath}: tamanho {len} não é uma imagem Mode 2/2352 válida.";
        using var fs = File.OpenRead(binPath);
        fs.Seek(16 * 2352 + 24, SeekOrigin.Begin);
        Span<byte> pvd = stackalloc byte[6];
        fs.ReadExactly(pvd);
        return pvd.SequenceEqual("\u0001CD001"u8) ? null : $"{binPath}: setor 16 sem Primary Volume Descriptor ISO9660.";
    }

    /// <summary>Analisa o output.map do GNU ld e valida a ocupação de RAM e Scratchpad.</summary>
    public static void ParseAndValidateMemoryMap(string mapContent, Ps1BuildResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        uint text = 0, rodata = 0, data = 0, bss = 0, sp = 0;
        using var reader = new StringReader(mapContent ?? string.Empty);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            if (!line.StartsWith('.')) continue;
            var parts = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) continue;

            uint size = ParseHexOrDec(parts[2]);
            switch (parts[0].TrimStart('.'))
            {
                case "text": text += size; break;
                case "rodata": rodata += size; break;
                case "data": case "sdata": data += size; break;
                case "bss": case "sbss": bss += size; break;
                case "scratchpad": sp += size; break;
            }
        }

        result.TextBytes = text;
        result.RodataBytes = rodata;
        result.DataBytes = data;
        result.BssBytes = bss;
        result.ScratchpadBytes = sp;
        result.KernelBytes = Ps1BiosReservedBytes;
        result.StackBytes = Ps1StackReservedBytes;
        result.ProgramBytes = text + rodata + data + bss;
        result.TotalRamUsedBytes = result.ProgramBytes;
        result.DynamicHeapAvailableBytes = (int)(Ps1RamTotalBytes - Ps1StackReservedBytes - Ps1BiosReservedBytes - result.ProgramBytes);
        result.HeapCriticalWarning = result.DynamicHeapAvailableBytes <= (64 * 1024);
        result.RamOverflow = result.TotalRamUsedBytes > Ps1UsableRamBytes || result.DynamicHeapAvailableBytes < 0;
        result.ScratchpadOverflow = result.ScratchpadBytes > Ps1ScratchpadTotalBytes;

        if (result.RamOverflow)
        {
            result.Errors.Add(string.Create(CultureInfo.InvariantCulture, $"Ocupação total de RAM ({result.TotalRamUsedBytes / 1024U} KB) excedeu o teto físico de {Ps1UsableRamBytes / 1024U} KB."));
            result.Success = false;
        }
        if (result.ScratchpadOverflow)
        {
            result.Errors.Add(string.Create(CultureInfo.InvariantCulture, $"Ocupação do Scratchpad ({result.ScratchpadBytes} B) excedeu o teto de {Ps1ScratchpadTotalBytes} B."));
            result.Success = false;
        }
    }

    private static uint ParseHexOrDec(string token)
    {
        if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && ulong.TryParse(token[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong h))
        {
            return (uint)Math.Min(h, uint.MaxValue);
        }
        return uint.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint d) ? d : 0;
    }

    /// <summary>
    /// Copia a imagem REAL já compilada (output/game.bin|cue) para &lt;projeto&gt;/.tmp, para o emulador abrir sem
    /// travar o arquivo de saída. Lança <see cref="FileNotFoundException"/> se o projeto ainda não foi compilado.
    /// </summary>
    public static (string tempCuePath, string tempBinPath, string tempDir) BuildTempDiscPackage(string? projectDirectory = null)
    {
        string baseDir = ResolveProjectDirectory(projectDirectory);
        string bin = Path.Combine(baseDir, "output", "game.bin");
        string cue = Path.Combine(baseDir, "output", "game.cue");
        string? problem = ValidateDisc(bin, cue);
        if (problem != null)
        {
            throw new FileNotFoundException($"Compile o projeto antes de executar (F5). {problem}");
        }
        string tempDir = Path.Combine(baseDir, ".tmp");
        Directory.CreateDirectory(tempDir);
        string tempBin = Path.Combine(tempDir, "game_temp.bin");
        string tempCue = Path.Combine(tempDir, "game_temp.cue");
        File.Copy(bin, tempBin, overwrite: true);
        File.WriteAllText(tempCue, "FILE \"game_temp.bin\" BINARY\n  TRACK 01 MODE2/2352\n    INDEX 01 00:00:00\n");
        return (tempCue, tempBin, tempDir);
    }

    /// <summary>Remove &lt;projeto&gt;/.tmp. Retorna false (com o motivo em <paramref name="error"/>) se falhar.</summary>
    public static bool CleanupTempDiscPackage(string? projectDirectory, out string? error)
    {
        error = null;
        string tempDir = Path.Combine(ResolveProjectDirectory(projectDirectory), ".tmp");
        if (!Directory.Exists(tempDir))
        {
            return true;
        }
        try
        {
            Directory.Delete(tempDir, recursive: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = ex.Message;
            return false;
        }
    }

    [GeneratedRegex(@"^(?<file>[^:\r\n]+(?::[\\/][^:\r\n]+)?):(?<line>\d+):(?:(?<col>\d+):)?\s*(?<sev>fatal error|error|warning):\s*(?<msg>.+)$", RegexOptions.Multiline)]
    private static partial Regex DiagnosticRegex();

    [GeneratedRegex(@"\b(float|double)\b", RegexOptions.CultureInvariant)]
    private static partial Regex FloatRegex();

    [GeneratedRegex(@"\b(lwc1|swc1|mtc1|mfc1|ctc1|cfc1|add\.s|sub\.s|mul\.s|div\.s|sqrt\.s|abs\.s|mov\.s|neg\.s|c\.eq\.s|c\.lt\.s|c\.le\.s|bc1t|bc1f)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FpuRegex();
}
