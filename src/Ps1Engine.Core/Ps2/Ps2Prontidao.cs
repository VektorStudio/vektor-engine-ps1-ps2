using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Ps2;

/// <summary>O estado de uma etapa do projeto: pronta, falta algo, tem erro, ou não é obrigatória e está vazia.</summary>
public enum Ps2Sinal
{
    /// <summary>A etapa não é obrigatória e não tem nada (o jogo sai sem ela).</summary>
    Opcional,

    /// <summary>A etapa tem o que precisa.</summary>
    Feito,

    /// <summary>Falta algo para a ISO sair como manda a regra.</summary>
    Falta,

    /// <summary>Tem um erro que o build ou a regra recusa.</summary>
    Erro,
}

/// <summary>Uma coisa que falta, presa à etapa da janela do PS2 onde ela se resolve (o nome da aba, como AbaMundo).</summary>
public sealed record Ps2Pendencia(string Aba, Ps2Sinal Sinal, string Texto);

/// <summary>
/// O último relatório da versão de teste que voltou ao PC (build/RELATORIO e o ps2engine.log, pela ps2link ou pelo host:
/// do emulador): o pior FPS e o pior quadro entre os resumos de sala, contra a regra 5 (58 fps, nenhum quadro acima de
/// 20 ms).
/// </summary>
public sealed record Ps2UltimoTeste(DateTime Quando, int Resumos, double PiorFps, string SalaPiorFps, double PiorQuadroMs, bool DentroDaRegra);

/// <summary>A conta inteira: o sinal de cada etapa, a lista do que falta e o último teste.</summary>
public sealed record Ps2EstadoProjeto(IReadOnlyDictionary<string, Ps2Sinal> Etapas, IReadOnlyList<Ps2Pendencia> Pendencias, Ps2UltimoTeste? UltimoTeste);

/// <summary>
/// DS10 (20/11/2026, o pacote D da docs/AUDITORIA_DESIGN_PS2.md: "melhor que o PS1"): o que falta para o disco sair, lido
/// dos arquivos do projeto, sem compilar nada e sem mexer em nada. Cada conferência usa uma regra que já existe no Core
/// (Ps2Cena.Validar, Ps2Cinematicas.Validar, Ps2Iso.ConferirId) ou um arquivo que o build grava; o Studio mostra o sinal
/// ao lado de cada etapa e a lista no ⚙ Projeto. Nada aqui inventa número: sem o arquivo, a linha diz que falta.
/// </summary>
public static partial class Ps2Prontidao
{
    /// <summary>A regra 5: o mínimo de quadros por segundo em cada ponto.</summary>
    public const double FpsMinimo = 58;

    /// <summary>A regra 5: nenhum quadro acima disto.</summary>
    public const double QuadroMaximoMs = 20;

    /// <summary>As etapas da janela do PS2 que a conta olha (os nomes das abas em Views/Ps2Window.axaml).</summary>
    public static IReadOnlyList<string> Abas { get; } = ["AbaProjeto", "AbaModelos", "AbaMundo", "AbaDiretor", "AbaSom", "AbaLogica", "AbaTestar"];

    [GeneratedRegex(@"^\s*PERCURSO\s*=", RegexOptions.Multiline)]
    private static partial Regex RePercurso();

    /// <summary>Faz a conta para a pasta do projeto.</summary>
    public static Ps2EstadoProjeto Calcular(string projectDir)
    {
        var p = new List<Ps2Pendencia>();
        var opcionais = new HashSet<string>(StringComparer.Ordinal);

        // ⚙ Projeto: o ID do disco, se escolhido, tem de estar no formato (o vazio é sorteado na primeira ISO, regra 27)
        string json = Path.Combine(projectDir, Ps2ProjetoInfo.FileName);
        if (!File.Exists(json)) p.Add(new("AbaProjeto", Ps2Sinal.Erro, "Falta o ps2projeto.json do projeto."));
        else
        {
            string? id = null;
            try
            {
                id = (JsonNode.Parse(File.ReadAllText(json)) as JsonObject)?["id"]?.GetValue<string>();
            }
            catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException or IOException)
            {
                p.Add(new("AbaProjeto", Ps2Sinal.Erro, "O ps2projeto.json não abre como JSON: " + e.Message));
            }
            if (id != null && Ps2Iso.ConferirId(id, [], out string erro) == null)
                p.Add(new("AbaProjeto", Ps2Sinal.Erro, "ID do disco: " + erro));
        }

        // 🧱 Modelos 3D: o jogo precisa de pelo menos um objeto com malha
        if (Ps2Projeto.NomesModelos(projectDir).Count == 0)
            p.Add(new("AbaModelos", Ps2Sinal.Falta, "Nenhum modelo 3D com malha no projeto (crie ou importe em 🧱 Modelos 3D)."));

        // 🗺 Mundo: a validação das salas do cena.json. Sem sala nele não é falta: muitos jogos montam as salas pelo
        // jogo.lua (o Farol, o Ponto Morto), e ler o mundo do script pede o Lua do PC (até 30 s), que fica na 👾 Spawns
        List<SalaCena> salas = Ps2Cena.Ler(projectDir);
        if (salas.Count == 0) opcionais.Add("AbaMundo");
        else
        {
            var (erros, _) = Ps2Cena.Validar(salas, Ps2Projeto.NomesModelos(projectDir));
            foreach (string e in erros.Take(3)) p.Add(new("AbaMundo", Ps2Sinal.Erro, "Cena: " + e));
            if (erros.Count > 3) p.Add(new("AbaMundo", Ps2Sinal.Erro, $"Cena: mais {erros.Count - 3} erro(s)."));
        }

        // 🎬 Diretor: as cinemáticas, se houver, sem erro
        List<Cinematica> cenas = Ps2Cinematicas.Ler(projectDir);
        if (cenas.Count == 0) opcionais.Add("AbaDiretor");
        else
            foreach (string e in Ps2Cinematicas.Validar(cenas).Erros.Take(3)) p.Add(new("AbaDiretor", Ps2Sinal.Erro, "Cinemática: " + e));

        // 🔊 Som: os efeitos e as músicas não são obrigatórios
        string musica = Path.Combine(projectDir, "assets", "musica");
        bool temMusica = Directory.Exists(musica) && Directory.EnumerateFiles(musica).Any();
        if (Ps2Projeto.ListarSons(projectDir).Count == 0 && !temMusica) opcionais.Add("AbaSom");

        // 📜 Lógica: o jogo.lua e a tabela PERCURSO da regra 5
        string lua = Path.Combine(projectDir, "scripts", "jogo.lua");
        if (!File.Exists(lua)) p.Add(new("AbaLogica", Ps2Sinal.Erro, "Falta o scripts/jogo.lua."));
        else if (!RePercurso().IsMatch(File.ReadAllText(lua)))
            p.Add(new("AbaLogica", Ps2Sinal.Falta, "O jogo.lua não declara a tabela PERCURSO (regra 5: o percurso do FPS por todas as salas)."));

        // ▶ Testar e lançar: compilado, a ISO gerada e o último teste dentro da regra 5
        string build = Path.Combine(projectDir, "build");
        if (!File.Exists(Path.Combine(build, "jogo.elf"))) p.Add(new("AbaTestar", Ps2Sinal.Falta, "O jogo ainda não foi compilado (▶ Testar e lançar → ▶ Jogar → 🔨 Compilar)."));
        // a ISO de entrega (regra 27) fica em entrega/OPL/DVD; a antiga, em build
        string dvd = Path.Combine(Ps2Entrega.RaizOpl(projectDir), "DVD");
        bool temEntrega = Directory.Exists(dvd) && Directory.EnumerateFiles(dvd, "*.iso").Any();
        if (!temEntrega)
            p.Add(new("AbaTestar", Ps2Sinal.Falta, Directory.Exists(build) && Directory.EnumerateFiles(build, "*.iso").Any()
                ? "A ISO que existe é a antiga, sem o modo entrega (regra 27): gere de novo em ▶ Testar e lançar → 💿 Disco, capa e saves."
                : "A ISO ainda não foi gerada (▶ Testar e lançar → 💿 Disco, capa e saves)."));
        Ps2UltimoTeste? teste = UltimoTeste(build);
        if (teste == null)
            p.Add(new("AbaTestar", Ps2Sinal.Falta, "Sem relatório da versão de teste: mande o jogo ao console com \"Com o relatório\" (📡 Console, regra 24)."));
        else if (!teste.DentroDaRegra)
            p.Add(new("AbaTestar", Ps2Sinal.Erro, $"O último teste ficou fora da regra 5: {teste.PiorFps:0.0} fps na sala {teste.SalaPiorFps} (mínimo {FpsMinimo:0}), pior quadro {teste.PiorQuadroMs:0.0} ms (máximo {QuadroMaximoMs:0})."));

        var etapas = new Dictionary<string, Ps2Sinal>(StringComparer.Ordinal);
        foreach (string aba in Abas)
        {
            var dela = p.Where(x => x.Aba == aba).ToList();
            etapas[aba] = dela.Count > 0 ? dela.Max(x => x.Sinal) : opcionais.Contains(aba) ? Ps2Sinal.Opcional : Ps2Sinal.Feito;
        }
        return new Ps2EstadoProjeto(etapas, p.OrderByDescending(x => x.Sinal).ToList(), teste);
    }

    /// <summary>O último relatório de FPS que voltou para a pasta build, ou null se nenhum voltou.</summary>
    public static Ps2UltimoTeste? UltimoTeste(string pastaBuild)
    {
        List<Ps2ResumoFps> r = Ps2ConsoleAoVivo.Resumos(Ps2ConsoleAoVivo.LerLinhas(pastaBuild));
        if (r.Count == 0) return null;
        DateTime quando = new[] { Path.Combine(pastaBuild, "ps2engine.log"), Path.Combine(pastaBuild, Ps2ConsoleAoVivo.PastaRelatorio, "REGISTRO.TXT") }
            .Where(File.Exists).Select(File.GetLastWriteTime).DefaultIfEmpty(DateTime.MinValue).Max();
        Ps2ResumoFps pior = r.MinBy(x => x.Fps)!;
        double piorMs = r.Max(x => x.PiorMs);
        return new Ps2UltimoTeste(quando, r.Count, pior.Fps, pior.Sala, piorMs, pior.Fps >= FpsMinimo && piorMs <= QuadroMaximoMs);
    }

    /// <summary>O símbolo do sinal, para a coluna das etapas e a lista.</summary>
    public static string Simbolo(Ps2Sinal s) => s switch
    {
        // os símbolos de texto (✓ e ✕), e não os emojis ✔ e ✖, que o Windows pinta com a cor dele e não com a do tema
        Ps2Sinal.Feito => "✓",
        Ps2Sinal.Falta => "⚠",
        Ps2Sinal.Erro => "✕",
        _ => "·",
    };
}
