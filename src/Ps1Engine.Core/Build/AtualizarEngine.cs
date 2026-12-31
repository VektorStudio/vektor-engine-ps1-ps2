using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Ps1Engine.Core.Build;

/// <summary>O que a atualização faria num projeto: cada lista com os caminhos relativos (com '/').</summary>
public sealed class PlanoDaEngine
{
    public string Referencia { get; init; } = string.Empty;
    public string Projeto { get; init; } = string.Empty;

    /// <summary>P07: a pasta da engine única do PS1 (<c>engines/ps1</c>) quando o projeto migra para ela; null no resto.</summary>
    public string? EngineUnica { get; init; }

    /// <summary>Arquivos da engine que o projeto não tem: vão ser copiados.</summary>
    public List<string> Novos { get; } = [];

    /// <summary>Arquivos da engine diferentes no projeto: vão ser trocados (o antigo vai para a cópia de segurança).</summary>
    public List<string> Trocados { get; } = [];

    /// <summary>Iguais (a diferença só no fim de linha não conta).</summary>
    public List<string> Iguais { get; } = [];

    /// <summary>Gerados pelo build (os dados do projeto): ficam como estão.</summary>
    public List<string> Gerados { get; } = [];

    /// <summary>Só no projeto (código do usuário ou de uma versão antiga): ficam como estão; nada é apagado.</summary>
    public List<string> SoNoProjeto { get; } = [];

    /// <summary>
    /// P07 (a engine única do PS1): cópias da engine que o projeto ainda leva no src/ ou no include/. Saem do projeto e
    /// vão para a cópia de segurança, porque o Makefile novo compila a engine de <c>engines/ps1</c> e a cópia do projeto
    /// passaria na frente dela (a regra do <c>src/</c> e o <c>-I./include</c> vêm primeiro).
    /// </summary>
    public List<string> Removidos { get; } = [];

    public bool NadaAMudar => Novos.Count == 0 && Trocados.Count == 0 && Removidos.Count == 0;

    public string Texto()
    {
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"Engine de referência: {Referencia}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Projeto: {Projeto}");
        if (NadaAMudar) sb.AppendLine("A engine do projeto já está igual à de referência: nada a mudar.");
        foreach (string f in Novos) sb.AppendLine("  + novo:    " + f);
        foreach (string f in Trocados) sb.AppendLine("  ~ trocado: " + f);
        foreach (string f in Removidos) sb.AppendLine("  - sai (a engine única): " + f);
        if (Removidos.Count > 0)
        {
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"A engine única (P07): o projeto passa a compilar a engine de {EngineUnica}; as {Removidos.Count} cópia(s) da engine saem do projeto e ficam na cópia de segurança.");
            foreach (string f in SoNoProjeto.Where(f => f.EndsWith(".c", StringComparison.OrdinalIgnoreCase)))
                sb.AppendLine("  ! o Makefile novo não compila " + f + " (código só do projeto): ponha-o no GAME_SRCS e no OBJ_ORDEM do Makefile");
        }
        sb.AppendLine(CultureInfo.InvariantCulture,
            $"{Novos.Count} novo(s), {Trocados.Count} trocado(s), {Removidos.Count} removido(s), {Iguais.Count} igual(is); ficam como estão: {Gerados.Count} gerado(s) pelo build e {SoNoProjeto.Count} só do projeto.");
        return sb.ToString();
    }
}

/// <summary>O resultado da atualização: onde ficou a cópia do que foi trocado.</summary>
public sealed record AtualizacaoFeita(PlanoDaEngine Plano, string? CopiaDeSeguranca);

/// <summary>Uma cópia de segurança gravada antes de atualizar a engine do projeto.</summary>
public sealed record CopiaEngineInfo(string Nome, string Caminho, DateTime? DataUtc, int QuantidadeArquivos, string? Plataforma, string? Origem);

/// <summary>O resultado de restaurar uma versão anterior da engine do projeto.</summary>
public sealed record RestauracaoFeita(string CopiaRestaurada, int Restaurados, int RemovidosNovos, string? CopiaAntesRestaurar);

/// <summary>
/// "Atualizar a engine do projeto" (DT-125): o projeto leva uma cópia do código da engine, feita na criação, e os
/// projetos antigos não recebiam os módulos novos (a CasaFechada sem o inventory.c e o sprite3d.c). Esta classe copia o
/// código da engine de referência para o projeto: no PS1, o jogo de referência (<c>projects/MeuJogoPS1</c>: o src/, o
/// include/, o Makefile e o ps1_custom.ld); no PS2, o modelo do projeto (<c>engines/ps2/&lt;modelo&gt;</c>: o src/ e o
/// Makefile). Nunca toca nos arquivos que o build gera (os dados do projeto: <c>*_data.c</c>, <c>*_ia.c</c> e os da lista
/// de <see cref="Gerado"/>) nem nos assets, e nunca apaga nada. Antes mostra o plano (<see cref="Planejar"/>); ao
/// aplicar, guarda os arquivos trocados em <c>engine_anterior/&lt;data&gt;/</c> dentro do projeto.
/// P07 (a engine única do PS1): com o jogo de referência já compilando <c>engines/ps1</c>, o PS1 deixa de copiar a engine
/// para o projeto: o projeto recebe o Makefile novo, e as cópias antigas da engine saem dele (guardadas na mesma pasta),
/// porque o src/ e o include/ do projeto passariam na frente da engine única (<see cref="EngineUnicaPs1"/>).
/// </summary>
public static class AtualizarEngine
{
    public const string PastaDaCopia = "engine_anterior";
    public const string ArquivoManifestoRollback = "rollback-manifesto.json";
    private static readonly JsonSerializerOptions JsonOpcoes = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

    /// <summary>
    /// Os arquivos que o build (ou o Studio) grava no projeto a partir dos dados dele, tirados do código dos geradores
    /// (WorldRoomsCodegen, GameFlowCodegen, ScreenMode, AssetCdStager no PS1; Ps2Projeto.GerarScript/GerarVideos/GerarFonte
    /// no PS2), além dos padrões <c>*_data.c</c>, <c>*_data.h</c> e <c>*_ia.c</c>. A marca "gerado" no começo do arquivo não
    /// serve de regra: a crash_fonte.c do PS2 diz "AUTO-GERADO" e é da engine (feita uma vez por uma ferramenta).
    /// </summary>
    private static readonly string[] GeradosPs1 = ["include/assets_cd_paths.h", "include/game_flow.h", "include/screen_config.h", "include/world_rooms.h", "include/versao.h"];
    private static readonly string[] GeradosPs2 = ["src/script_jogo.c", "src/video_intro.c", "src/fonte_ps2.c"];

    /// <summary>As pastas e arquivos que são a engine, por console.</summary>
    private static (string[] Pastas, string[] Arquivos) PartesDa(bool ps2) =>
        ps2 ? (["src"], ["Makefile"]) : (["src", "include"], ["Makefile", "ps1_custom.ld"]);

    /// <summary>
    /// A engine de referência de um projeto de PS1: o jogo de referência do repositório; o de 2D (o jogo2d.json, item 51d)
    /// para um projeto 2D.
    /// </summary>
    public static string? ReferenciaPs1(string? raiz = null, string? projeto = null)
    {
        string? root = raiz ?? WorkspaceLocator.FindRoot();
        string nome = projeto != null && Jogo2d.Jogo2dInfo.Eh2d(projeto) ? ProjectTemplate.Reference2dProjectName : ProjectTemplate.ReferenceProjectName;
        string? r = root != null ? Path.Combine(root, "projects", nome) : null;
        if (r != null && File.Exists(Path.Combine(r, "Makefile"))) return r;
        if (raiz == null && LiteHomePs1() is { } lite)
        {
            string tmpl = Path.Combine(lite, "templates");
            if (File.Exists(Path.Combine(tmpl, "Makefile"))) return tmpl;
        }
        return null;
    }

    /// <summary>A engine de referência de um projeto de PS2: o modelo dele (ps2projeto.json, "modelo"; o padrão é modelo3d), ou os templates da Lite.</summary>
    public static string? ReferenciaPs2(string projeto, string? raiz = null)
    {
        string? root = raiz ?? WorkspaceLocator.FindRoot();
        if (root != null)
        {
            string modelo = "modelo3d";
            string json = Path.Combine(projeto, "ps2projeto.json");
            if (File.Exists(json))
            {
                try
                {
                    using JsonDocument d = JsonDocument.Parse(File.ReadAllText(json));
                    foreach (JsonProperty p in d.RootElement.EnumerateObject())
                    {
                        if (p.Name.Equals("modelo", StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String
                            && p.Value.GetString() is { Length: > 0 } m && m.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
                        {
                            modelo = m;
                        }
                    }
                }
                catch (JsonException)
                {
                    // ps2projeto.json ilegível: fica o modelo padrão
                }
            }
            string r = Path.Combine(root, "engines", "ps2", modelo);
            if (File.Exists(Path.Combine(r, "Makefile"))) return r;
        }
        if (raiz == null && LiteHomePs2() is { } lite)
        {
            string tmpl = Path.Combine(lite, "templates");
            if (File.Exists(Path.Combine(tmpl, "Makefile"))) return tmpl;
        }
        return null;
    }

    /// <summary>Um arquivo que o build gera (fica com o projeto).</summary>
    public static bool Gerado(string rel, bool ps2)
    {
        string nome = Path.GetFileName(rel);
        if (nome.EndsWith("_data.c", StringComparison.OrdinalIgnoreCase) || nome.EndsWith("_data.h", StringComparison.OrdinalIgnoreCase)
            || nome.EndsWith("_ia.c", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return (ps2 ? GeradosPs2 : GeradosPs1).Contains(rel, StringComparer.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> ArquivosDaEngine(string dir, bool ps2)
    {
        var (pastas, arquivos) = PartesDa(ps2);
        foreach (string a in arquivos.Where(a => File.Exists(Path.Combine(dir, a)))) yield return a;
        foreach (string p in pastas.Where(p => Directory.Exists(Path.Combine(dir, p))))
        {
            foreach (string f in Directory.EnumerateFiles(Path.Combine(dir, p), "*", SearchOption.AllDirectories))
            {
                string ext = Path.GetExtension(f);
                if (ext.Equals(".o", StringComparison.OrdinalIgnoreCase) || ext.Equals(".d", StringComparison.OrdinalIgnoreCase)) continue;
                yield return Path.GetRelativePath(dir, f).Replace('\\', '/');
            }
        }
    }

    /// <summary>O conteúdo sem a diferença do fim de linha (CRLF e LF contam igual).</summary>
    private static bool Iguais(string a, string b)
    {
        byte[] x = File.ReadAllBytes(a), y = File.ReadAllBytes(b);
        if (x.AsSpan().SequenceEqual(y)) return true;
        static byte[] Lf(byte[] d) => [.. Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(d).Replace("\r\n", "\n", StringComparison.Ordinal))];
        return Lf(x).AsSpan().SequenceEqual(Lf(y));
    }

    /// <summary>O plano: o que muda, o que fica. Não mexe em nada.</summary>
    public static PlanoDaEngine Planejar(string referencia, string projeto, bool ps2)
    {
        string r = Path.GetFullPath(referencia), p = Path.GetFullPath(projeto);
        if (string.Equals(r.TrimEnd(Path.DirectorySeparatorChar), p.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Este projeto é a própria engine de referência: não há o que atualizar.");
        }
        if (!File.Exists(Path.Combine(p, "Makefile"))) throw new InvalidOperationException($"'{p}' não é um projeto (sem Makefile).");
        if (!ps2 && EngineUnicaPs1(r) is { } unica) return PlanejarEngineUnica(r, p, unica);
        var plano = new PlanoDaEngine { Referencia = r, Projeto = p };
        var daEngine = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string rel in ArquivosDaEngine(r, ps2).OrderBy(x => x, StringComparer.Ordinal))
        {
            daEngine.Add(rel);
            string origem = Path.Combine(r, rel), destino = Path.Combine(p, rel);
            if (Gerado(rel, ps2)) plano.Gerados.Add(rel);
            else if (!File.Exists(destino)) plano.Novos.Add(rel);
            else if (Iguais(origem, destino)) plano.Iguais.Add(rel);
            else plano.Trocados.Add(rel);
        }
        foreach (string rel in ArquivosDaEngine(p, ps2).Where(x => !daEngine.Contains(x)).OrderBy(x => x, StringComparer.Ordinal))
        {
            if (Gerado(rel, ps2)) plano.Gerados.Add(rel);
            else plano.SoNoProjeto.Add(rel);
        }
        return plano;
    }

    /// <summary>Arquivos do projeto que são dele mesmo quando têm o nome de um da engine (nenhum hoje; o jogo_config.h do P07 é do jogo).</summary>
    private static readonly string[] DoJogoPs1 = ["include/jogo_config.h"];

    /// <summary>
    /// P07: a engine única do PS1, quando o jogo de referência já compila a engine de <c>engines/ps1</c> (ele não tem o
    /// <c>src/main.c</c> e a pasta existe ao lado de <c>projects/</c>). O jogo 2D, que ainda leva a engine dele, fica de fora.
    /// </summary>
    public static string? EngineUnicaPs1(string referencia)
    {
        string r = Path.GetFullPath(referencia);
        string e = Path.GetFullPath(Path.Combine(r, "..", "..", "engines", "ps1"));
        return File.Exists(Path.Combine(e, "src", "main.c")) && !File.Exists(Path.Combine(r, "src", "main.c")) ? e : null;
    }

    public static string? LiteHomePs2() => Ps2.Ps2Ferramentas.ResolverLiteHome();

    public static string? LiteHomePs1()
    {
        string? env = Environment.GetEnvironmentVariable("PS1ENGINE_LITE_HOME");
        string[] candidatos = env is { Length: > 0 }
            ? [env, AppContext.BaseDirectory]
            : Environment.GetEnvironmentVariable("PS1ENGINE_LITE") == "1"
                ? [AppContext.BaseDirectory]
                : [];
        foreach (string c in candidatos)
        {
            string full = Path.GetFullPath(c);
            if (Directory.Exists(Path.Combine(full, "include", "engine")) &&
                (File.Exists(Path.Combine(full, "lib", "libvektor_ps1.a")) ||
                 File.Exists(Path.Combine(full, "lib", "libvektor_ps1_final.a"))))
            {
                return full;
            }
        }
        return null;
    }

    /// <summary>
    /// P07: o caminho de um arquivo do projeto de PS1 (rel com '/'): o do próprio projeto se existir; senão, num projeto
    /// na engine única, o de <c>engines/ps1</c> (o main.c, os módulos e os headers da engine); na Lite, os headers do pacote;
    /// senão o do projeto.
    /// </summary>
    public static string CaminhoPs1(string projeto, string rel)
    {
        string local = Path.Combine(projeto, rel.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(local)) return local;
        if (EngineUnicaPs1(projeto) is { } engine)
        {
            string daEngine = Path.Combine(engine, rel.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(daEngine)) return daEngine;
        }
        if (LiteHomePs1() is { } lite)
        {
            string norm = rel.Replace('\\', '/').TrimStart('/');
            if (norm.StartsWith("include/", StringComparison.OrdinalIgnoreCase))
            {
                string sub = norm["include/".Length..].Replace('/', Path.DirectorySeparatorChar);
                string engInc = Path.Combine(lite, "include", "engine", sub);
                if (File.Exists(engInc)) return engInc;
                string sdkInc = Path.Combine(lite, "include", "sdk", sub);
                if (File.Exists(sdkInc)) return sdkInc;
            }
        }
        return local;
    }

    /// <summary>P07: o projeto de PS1 compila o módulo (<c>src/&lt;nome&gt;</c> no projeto, na engine única ou no pacote Lite).</summary>
    public static bool TemModuloPs1(string projeto, string nome)
    {
        if (File.Exists(CaminhoPs1(projeto, "src/" + nome))) return true;
        if (LiteHomePs1() is { } lite)
        {
            string header = Path.ChangeExtension(Path.GetFileName(nome), ".h");
            if (File.Exists(Path.Combine(lite, "include", "engine", header))) return true;
        }
        return false;
    }

    /// <summary>
    /// O plano da migração para a engine única: o Makefile e o ps1_custom.ld vêm do jogo de referência; no src/ e no
    /// include/ do projeto, o que tem o mesmo nome de um arquivo de <c>engines/ps1</c> é cópia da engine e sai (para a cópia
    /// de segurança); os gerados e o código só do projeto ficam.
    /// </summary>
    private static PlanoDaEngine PlanejarEngineUnica(string r, string p, string unica)
    {
        var plano = new PlanoDaEngine { Referencia = r, Projeto = p, EngineUnica = unica };
        foreach (string rel in PartesDa(ps2: false).Arquivos.Where(a => File.Exists(Path.Combine(r, a))))
        {
            string destino = Path.Combine(p, rel);
            if (!File.Exists(destino)) plano.Novos.Add(rel);
            else if (Iguais(Path.Combine(r, rel), destino)) plano.Iguais.Add(rel);
            else plano.Trocados.Add(rel);
        }
        foreach (string rel in ArquivosDaEngine(p, ps2: false).Where(x => x.StartsWith("src/", StringComparison.Ordinal) || x.StartsWith("include/", StringComparison.Ordinal))
                     .OrderBy(x => x, StringComparer.Ordinal))
        {
            if (Gerado(rel, ps2: false)) plano.Gerados.Add(rel);
            else if (!DoJogoPs1.Contains(rel, StringComparer.OrdinalIgnoreCase) && File.Exists(Path.Combine(unica, rel))) plano.Removidos.Add(rel);
            else plano.SoNoProjeto.Add(rel);
        }
        return plano;
    }

    /// <summary>
    /// Copia o que o plano diz. O plano é feito de novo na hora (o que foi mostrado pode ter ficado velho); os trocados vão
    /// antes para <c>engine_anterior/&lt;data&gt;/</c>. Devolve o plano aplicado e a pasta da cópia (null se nada foi trocado).
    /// </summary>
    public static AtualizacaoFeita Aplicar(string referencia, string projeto, bool ps2, DateTime? agora = null)
    {
        PlanoDaEngine plano = Planejar(referencia, projeto, ps2);
        string? copia = null;
        DateTime ts = agora ?? DateTime.Now;
        if (plano.Trocados.Count > 0 || plano.Removidos.Count > 0)
        {
            copia = Path.Combine(plano.Projeto, PastaDaCopia, ts.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture));
            foreach (string rel in plano.Trocados.Concat(plano.Removidos))
            {
                string dst = Path.Combine(copia, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                CopiarAtomicamente(Path.Combine(plano.Projeto, rel), dst);
            }
            GravarManifestoRollback(copia, ts, ps2, plano.Referencia, plano);
        }
        // P07: as cópias da engine saem só depois de guardadas; e os .o/.d velhos do build (as dependências apontam para o
        // src/ do projeto) saem junto, para o make não procurar o arquivo que saiu
        foreach (string rel in plano.Removidos) File.Delete(Path.Combine(plano.Projeto, rel));
        if (plano.Removidos.Count > 0)
        {
            string build = Path.Combine(plano.Projeto, "build");
            if (Directory.Exists(build))
            {
                foreach (string f in Directory.EnumerateFiles(build, "*.d").Concat(Directory.EnumerateFiles(build, "*.o"))) File.Delete(f);
            }
        }
        foreach (string rel in plano.Novos.Concat(plano.Trocados))
        {
            string dst = Path.Combine(plano.Projeto, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            CopiarAtomicamente(Path.Combine(plano.Referencia, rel), dst);
        }
        return new AtualizacaoFeita(plano, copia);
    }

    /// <summary>
    /// Planeja a atualização segura na edição Lite usando apenas os arquivos de build do SDK pré-compilado
    /// (Makefile, ps1_custom.ld ou linkfile), validando plataforma e compatibilidade de API antes de qualquer cópia.
    /// </summary>
    public static PlanoDaEngine PlanejarLite(string liteHome, string projeto, bool ps2, IReadOnlyCollection<string>? somenteArquivos = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(liteHome);
        ArgumentException.ThrowIfNullOrWhiteSpace(projeto);
        string home = Path.GetFullPath(liteHome);
        string p = Path.GetFullPath(projeto);
        string refDir = Path.Combine(home, "templates");
        if (!File.Exists(Path.Combine(refDir, "Makefile")))
            throw new InvalidOperationException($"Os templates do pacote Lite não foram encontrados em '{refDir}'.");
        if (!File.Exists(Path.Combine(p, "Makefile")))
            throw new InvalidOperationException($"'{p}' não é um projeto (sem Makefile).");

        ValidarPlataformaProjeto(p, ps2);
        ValidarCompatibilidadeApi(p);

        string[] candidatos = ps2 ? ["Makefile", "linkfile"] : ["Makefile", "ps1_custom.ld"];
        HashSet<string>? filtro = somenteArquivos is { Count: > 0 }
            ? new HashSet<string>(somenteArquivos.Select(s => s.Replace('\\', '/')), StringComparer.OrdinalIgnoreCase)
            : null;

        var plano = new PlanoDaEngine { Referencia = refDir, Projeto = p };
        foreach (string rel in candidatos)
        {
            if (filtro != null && !filtro.Contains(rel)) continue;
            string origem = Path.Combine(refDir, rel);
            if (!File.Exists(origem)) continue;
            string destino = Path.Combine(p, rel);
            if (!File.Exists(destino)) plano.Novos.Add(rel);
            else if (Iguais(origem, destino)) plano.Iguais.Add(rel);
            else plano.Trocados.Add(rel);
        }
        foreach (string rel in ArquivosDaEngine(p, ps2).OrderBy(x => x, StringComparer.Ordinal))
        {
            if (Gerado(rel, ps2)) plano.Gerados.Add(rel);
            else if (!candidatos.Contains(rel, StringComparer.OrdinalIgnoreCase)) plano.SoNoProjeto.Add(rel);
        }
        return plano;
    }

    /// <summary>Aplica uma atualização Lite com cópia de segurança atômica + manifesto de rollback.</summary>
    public static AtualizacaoFeita AplicarLite(string liteHome, string projeto, bool ps2, IReadOnlyCollection<string>? somenteArquivos = null, DateTime? agora = null)
    {
        PlanoDaEngine plano = PlanejarLite(liteHome, projeto, ps2, somenteArquivos);
        string? copia = null;
        DateTime ts = agora ?? DateTime.Now;
        if (!plano.NadaAMudar)
        {
            string nomePasta = GerarNomePastaCopiaUnico(plano.Projeto, ts);
            copia = Path.Combine(plano.Projeto, PastaDaCopia, nomePasta);
            Directory.CreateDirectory(copia);
            foreach (string rel in plano.Trocados.Concat(plano.Removidos))
            {
                string src = Path.Combine(plano.Projeto, rel);
                if (!File.Exists(src)) continue;
                string dst = Path.Combine(copia, rel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                CopiarAtomicamente(src, dst);
            }
            GravarManifestoRollback(copia, ts, ps2, plano.Referencia, plano);
        }
        foreach (string rel in plano.Novos.Concat(plano.Trocados))
        {
            string dst = Path.Combine(plano.Projeto, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            CopiarAtomicamente(Path.Combine(plano.Referencia, rel.Replace('/', Path.DirectorySeparatorChar)), dst);
        }
        if (plano.Trocados.Count > 0 || plano.Removidos.Count > 0)
        {
            string build = Path.Combine(plano.Projeto, "build");
            if (Directory.Exists(build))
            {
                foreach (string f in Directory.EnumerateFiles(build, "*.d").Concat(Directory.EnumerateFiles(build, "*.o"))) File.Delete(f);
            }
        }
        return new AtualizacaoFeita(plano, copia);
    }

    /// <summary>Lista as cópias de segurança gravadas em <c>engine_anterior/</c>, da mais recente para a mais antiga.</summary>
    public static IReadOnlyList<CopiaEngineInfo> ListarCopias(string projeto)
    {
        if (string.IsNullOrWhiteSpace(projeto)) return [];
        string raizCopias = Path.Combine(Path.GetFullPath(projeto), PastaDaCopia);
        if (!Directory.Exists(raizCopias)) return [];

        var lista = new List<CopiaEngineInfo>();
        foreach (string dir in Directory.GetDirectories(raizCopias))
        {
            string nome = Path.GetFileName(dir);
            if (nome.StartsWith("pre_rollback_", StringComparison.OrdinalIgnoreCase)) continue;
            string manPath = Path.Combine(dir, ArquivoManifestoRollback);
            ManifestoRollback? man = LerManifestoRollback(manPath);
            int qtd = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                .Count(f => !Path.GetFileName(f).Equals(ArquivoManifestoRollback, StringComparison.OrdinalIgnoreCase));
            if (qtd == 0 && man is null) continue;
            DateTime? dataUtc = man?.TimestampUtc ?? Directory.GetCreationTimeUtc(dir);
            lista.Add(new CopiaEngineInfo(nome, dir, dataUtc, qtd, man?.Plataforma, man?.Origem));
        }
        return lista.OrderByDescending(c => c.DataUtc ?? DateTime.MinValue).ThenByDescending(c => c.Nome, StringComparer.Ordinal).ToArray();
    }

    /// <summary>
    /// Restaura a versão anterior da engine a partir de <c>engine_anterior/</c>, preservando assets, scripts,
    /// código do usuário e arquivos gerados pelo build. Grava uma cópia preventiva do estado atual antes de sobrescrever.
    /// </summary>
    public static RestauracaoFeita RestaurarCopia(string projeto, string? nomeCopia = null, DateTime? agora = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projeto);
        string p = Path.GetFullPath(projeto);
        string raizCopias = Path.Combine(p, PastaDaCopia);
        IReadOnlyList<CopiaEngineInfo> copias = ListarCopias(p);
        CopiaEngineInfo alvo = !string.IsNullOrWhiteSpace(nomeCopia)
            ? copias.FirstOrDefault(c => c.Nome.Equals(nomeCopia, StringComparison.OrdinalIgnoreCase))
              ?? throw new DirectoryNotFoundException($"Cópia de segurança não encontrada: '{nomeCopia}'.")
            : (copias.Count > 0 ? copias[0] : throw new InvalidOperationException("Nenhuma cópia de segurança anterior foi encontrada em engine_anterior/."));

        string manPath = Path.Combine(alvo.Caminho, ArquivoManifestoRollback);
        ManifestoRollback? man = LerManifestoRollback(manPath);
        List<string> paraRestaurar = [];
        foreach (string arq in Directory.EnumerateFiles(alvo.Caminho, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(alvo.Caminho, arq).Replace('\\', '/');
            if (rel.Equals(ArquivoManifestoRollback, StringComparison.OrdinalIgnoreCase)) continue;
            if (!PermitidoEmRollback(rel)) continue;
            paraRestaurar.Add(rel);
        }
        List<string> paraRemoverNovos = man?.Novos.Where(PermitidoEmRollback).ToList() ?? [];

        DateTime ts = agora ?? DateTime.Now;
        string? preRollback = null;
        if (paraRestaurar.Count > 0 || paraRemoverNovos.Count > 0)
        {
            string pastaPre = Path.Combine(raizCopias, "pre_rollback_" + ts.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture));
            foreach (string rel in paraRestaurar.Concat(paraRemoverNovos).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string atual = ResolverSeguro(p, rel);
                if (!File.Exists(atual)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(pastaPre, rel.Replace('/', Path.DirectorySeparatorChar)))!);
                CopiarAtomicamente(atual, Path.Combine(pastaPre, rel.Replace('/', Path.DirectorySeparatorChar)));
                preRollback = pastaPre;
            }
        }

        int restaurados = 0;
        foreach (string rel in paraRestaurar)
        {
            string src = ResolverSeguro(alvo.Caminho, rel);
            string dst = ResolverSeguro(p, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            CopiarAtomicamente(src, dst);
            restaurados++;
        }

        int removidos = 0;
        foreach (string rel in paraRemoverNovos)
        {
            string dst = ResolverSeguro(p, rel);
            if (!File.Exists(dst)) continue;
            File.Delete(dst);
            removidos++;
        }

        string build = Path.Combine(p, "build");
        if (Directory.Exists(build))
        {
            foreach (string f in Directory.EnumerateFiles(build, "*.d").Concat(Directory.EnumerateFiles(build, "*.o"))) File.Delete(f);
        }
        return new RestauracaoFeita(alvo.Nome, restaurados, removidos, preRollback);
    }

    private static void ValidarPlataformaProjeto(string projeto, bool ps2)
    {
        bool ehPs2 = File.Exists(Path.Combine(projeto, "ps2projeto.json"));
        if (!ps2 && ehPs2)
            throw new InvalidOperationException("Este projeto é de PlayStation 2 (ps2projeto.json) e não pode receber atualização do PS1 Lite.");
        if (ps2 && !ehPs2)
            throw new InvalidOperationException("Este projeto não possui ps2projeto.json e não pode receber atualização do PS2 Lite.");
    }

    private static void ValidarCompatibilidadeApi(string projeto)
    {
        string arqVersao = Path.Combine(projeto, GanchosDoJogo.Pasta, GanchosDoJogo.ArquivoVersao);
        if (File.Exists(arqVersao))
        {
            string txt = File.ReadAllText(arqVersao).Trim();
            if (int.TryParse(txt, NumberStyles.Integer, CultureInfo.InvariantCulture, out int versaoProj)
                && versaoProj > GanchosDoJogo.VersaoApi)
            {
                throw new InvalidOperationException(
                    $"A pasta codigo/ do projeto pede API {versaoProj}, mas esta versão da Lite suporta até a API {GanchosDoJogo.VersaoApi}.");
            }
        }
    }

    private static bool PermitidoEmRollback(string rel)
    {
        string norm = rel.Replace('\\', '/').TrimStart('/');
        if (norm.StartsWith("assets/", StringComparison.OrdinalIgnoreCase)
            || norm.StartsWith("scripts/", StringComparison.OrdinalIgnoreCase)
            || norm.StartsWith("codigo/", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("project.json", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("ps2projeto.json", StringComparison.OrdinalIgnoreCase)
            || Gerado(norm, ps2: false)
            || Gerado(norm, ps2: true))
        {
            return false;
        }
        return true;
    }

    private static string ResolverSeguro(string baseDir, string rel)
    {
        string baseFull = Path.GetFullPath(baseDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string combinado = Path.GetFullPath(Path.Combine(baseFull, rel.Replace('/', Path.DirectorySeparatorChar)));
        if (!combinado.StartsWith(baseFull, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Caminho fora da pasta do projeto: '{rel}'.");
        return combinado;
    }

    private static string GerarNomePastaCopiaUnico(string projeto, DateTime ts)
    {
        string baseNome = ts.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture);
        string candidato = baseNome;
        int n = 1;
        while (Directory.Exists(Path.Combine(projeto, PastaDaCopia, candidato)))
        {
            candidato = $"{baseNome}_{n++}";
        }
        return candidato;
    }

    private static void CopiarAtomicamente(string origem, string destino)
    {
        string dir = Path.GetDirectoryName(destino)!;
        Directory.CreateDirectory(dir);
        string tmp = Path.Combine(dir, "." + Path.GetFileName(destino) + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp");
        try
        {
            File.Copy(origem, tmp, overwrite: true);
            File.Move(tmp, destino, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    private static void GravarManifestoRollback(string pastaCopia, DateTime ts, bool ps2, string referencia, PlanoDaEngine plano)
    {
        var man = new ManifestoRollback(
            1,
            ts.ToUniversalTime(),
            ps2 ? "ps2" : "ps1",
            referencia,
            [.. plano.Trocados],
            [.. plano.Removidos],
            [.. plano.Novos]);
        string dest = Path.Combine(pastaCopia, ArquivoManifestoRollback);
        string tmp = dest + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(man, JsonOpcoes));
            File.Move(tmp, dest, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    private static ManifestoRollback? LerManifestoRollback(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<ManifestoRollback>(File.ReadAllText(path), JsonOpcoes);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record ManifestoRollback(
        int SchemaVersion,
        DateTime TimestampUtc,
        string Plataforma,
        string Origem,
        List<string> Trocados,
        List<string> Removidos,
        List<string> Novos);
}
