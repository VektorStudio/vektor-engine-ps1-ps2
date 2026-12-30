using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ps1Engine.Core.Producao;

/// <summary>O estado de uma coisa que o jogo precisa (CT1, 28/11/2026), na ordem em que ela anda.</summary>
public enum EstadoConteudo
{
    /// <summary>O projeto pede, mas o arquivo não existe (ou o espaço está vazio).</summary>
    Falta,
    /// <summary>O arquivo existe, mas ninguém registrou de onde veio.</summary>
    SemOrigem,
    /// <summary>Feito no próprio Studio (a cena, a cartela do vídeo).</summary>
    FeitoNoStudio,
    FeitoPelaIa,
    TrazidoDeFora,
    /// <summary>O usuário aprovou (as regras 6 e 15).</summary>
    Aprovado,
    /// <summary>Aprovado e já entrou num build.</summary>
    NoDisco,
}

/// <summary>CT3: por onde a linha "gerar pela IA" vai (<see cref="ConteudoDoJogo.Rota"/>).</summary>
public enum RotaIa { Nenhuma, Esteira, Efeito, Musica, ImagemAgy }

public enum TipoConteudo { Sala, Personagem, Objeto, Item, Som, Musica, Cena, Fala, Video, Imagem }

/// <summary>Uma linha da lista: <see cref="Chave"/> é o arquivo relativo ao projeto ou, sem arquivo, "tipo:nome".</summary>
public sealed record ItemConteudo(TipoConteudo Tipo, string Nome, string Chave, EstadoConteudo Estado, string Origem);

/// <summary>O que se sabe de um arquivo: de onde veio (ia, fora, studio), o autor, a licença e a aprovação.</summary>
public sealed class RegistroConteudo
{
    public string Origem { get; set; } = "";
    public string Autor { get; set; } = "";
    public string Licenca { get; set; } = "";
    /// <summary>Para onde vai no jogo (a caixa de entrada, CT2): "som:TIRO", "sala:2"; vazio = só no projeto.</summary>
    public string Destino { get; set; } = "";
    public bool Aprovado { get; set; }
    public bool NoDisco { get; set; }
}

/// <summary>
/// CT1: a lista do que o jogo precisa, tirada do próprio projeto (PS1: o rooms.json, os personagens, o sounds.json, o
/// music.json, as cenas, os vídeos e as falas da Produção IA; PS2: os objetos e personagens da Produção IA, os sons, as
/// músicas, os vídeos e as cinemáticas). O estado vem do arquivo no disco e do <c>conteudo.json</c> do projeto (a origem,
/// o autor, a licença, a aprovação). As salas do PS2 vivem no jogo.lua e ficam fora (ler o Lua leva até 30 s).
/// </summary>
public static class ConteudoDoJogo
{
    public const string FileName = "conteudo.json";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
    };

    public static Dictionary<string, RegistroConteudo> LerRegistro(string projectDir)
    {
        string p = Path.Combine(projectDir, FileName);
        if (!File.Exists(p)) return new(StringComparer.Ordinal);
        var d = JsonSerializer.Deserialize<Dictionary<string, RegistroConteudo>>(File.ReadAllText(p), Json);
        return d == null ? new(StringComparer.Ordinal) : new(d, StringComparer.Ordinal);
    }

    public static void GravarRegistro(string projectDir, Dictionary<string, RegistroConteudo> registro) =>
        File.WriteAllText(Path.Combine(projectDir, FileName), JsonSerializer.Serialize(new SortedDictionary<string, RegistroConteudo>(registro, StringComparer.Ordinal), Json));

    /// <summary>Grava (ou troca) o registro de uma chave.</summary>
    public static void Registrar(string projectDir, string chave, RegistroConteudo r)
    {
        var reg = LerRegistro(projectDir);
        reg[chave] = r;
        GravarRegistro(projectDir, reg);
    }

    public static List<ItemConteudo> Listar(string projectDir)
    {
        var reg = LerRegistro(projectDir);
        var brutos = Ps2.Ps2Projeto.EhPs2(projectDir) ? DoPs2(projectDir) : DoPs1(projectDir);
        return [.. brutos.Select(b => new ItemConteudo(b.Tipo, b.Nome, b.Chave, Estado(b, reg, out string origem), origem))];
    }

    /// <summary>Os avisos do build: cada coisa que falta e a conta do que ainda não foi aprovado.</summary>
    public static List<string> AvisosDoBuild(string projectDir)
    {
        List<ItemConteudo> itens;
        try { itens = Listar(projectDir); }
        catch (Exception e) when (e is IOException or JsonException) { return [$"Conteúdo: a lista não abriu ({e.Message})."]; }
        var r = itens.Where(i => i.Estado == EstadoConteudo.Falta).Select(i => $"Conteúdo: falta {Nome(i.Tipo)} \"{i.Nome}\" ({i.Chave}).").ToList();
        int semAval = itens.Count(i => i.Estado is EstadoConteudo.SemOrigem or EstadoConteudo.FeitoPelaIa or EstadoConteudo.TrazidoDeFora);
        if (semAval > 0) r.Add($"Conteúdo: {semAval} coisa(s) sem a aprovação do usuário (a lista do conteúdo).");
        return r;
    }

    /// <summary>Depois de um build que deu certo: o que estava aprovado passa a "no disco". Devolve quantos mudaram.</summary>
    public static int MarcarNoDisco(string projectDir)
    {
        var reg = LerRegistro(projectDir);
        int n = 0;
        foreach (var r in reg.Values.Where(r => r.Aprovado && !r.NoDisco))
        {
            r.NoDisco = true;
            n++;
        }
        if (n > 0) GravarRegistro(projectDir, reg);
        return n;
    }

    /// <summary>CT3: a aprovação do usuário (o botão da lista): a coisa passa a "aprovada".</summary>
    public static void Aprovar(string projectDir, string chave)
    {
        var reg = LerRegistro(projectDir);
        if (!reg.TryGetValue(chave, out RegistroConteudo? r)) reg[chave] = r = new RegistroConteudo();
        r.Aprovado = true;
        GravarRegistro(projectDir, reg);
    }

    /// <summary>
    /// CT3: a IA certa para o tipo. A esteira do 🤖 Criar com IA faz o objeto, o personagem, o item e a voz da fala; o
    /// Stable Audio, o efeito; a IA de música, a música; a imagem (e o conceito da sala) é pedida aos agy pelo NanoBanana
    /// (regra 6), fora do Studio. A cena e o vídeo não têm IA: são feitos no Studio ou trazidos de fora.
    /// </summary>
    public static RotaIa Rota(TipoConteudo t) => t switch
    {
        TipoConteudo.Objeto or TipoConteudo.Personagem or TipoConteudo.Item or TipoConteudo.Fala => RotaIa.Esteira,
        TipoConteudo.Som => RotaIa.Efeito,
        TipoConteudo.Musica => RotaIa.Musica,
        TipoConteudo.Imagem or TipoConteudo.Sala => RotaIa.ImagemAgy,
        _ => RotaIa.Nenhuma,
    };

    /// <summary>
    /// O bloco de contexto da <c>FILOSOFIA_DO_JOGO.md</c> do projeto (as linhas "&gt; " depois de "Bloco de contexto", a
    /// regra 10); sem o arquivo ou sem o bloco, null: nada se gera sem a filosofia.
    /// </summary>
    public static string? BlocoDeContexto(string projectDir)
    {
        string f = Path.Combine(projectDir, "FILOSOFIA_DO_JOGO.md");
        if (!File.Exists(f)) return null;
        string[] ls = File.ReadAllLines(f);
        int i = Array.FindIndex(ls, l => l.Contains("Bloco de contexto", StringComparison.OrdinalIgnoreCase));
        if (i < 0) return null;
        var bloco = ls.Skip(i + 1).SkipWhile(l => !l.StartsWith('>')).TakeWhile(l => l.StartsWith('>')).Select(l => l.TrimStart('>').Trim());
        string t = string.Join(" ", bloco).Trim();
        return t.Length > 0 ? t : null;
    }

    /// <summary>O pedido à IA para uma linha da lista: o que fazer e o bloco de contexto do jogo; null sem a filosofia.</summary>
    public static string? PedidoIa(string projectDir, ItemConteudo i)
    {
        if (BlocoDeContexto(projectDir) is not { } ctx) return null;
        string oQue = i.Tipo switch
        {
            TipoConteudo.Som => $"O efeito sonoro \"{i.Nome}\" do jogo",
            TipoConteudo.Musica => $"A música \"{i.Nome}\" do jogo",
            TipoConteudo.Sala => $"A imagem de conceito da sala \"{i.Nome}\"",
            TipoConteudo.Fala => $"A voz da fala {i.Nome}",
            _ => $"{char.ToUpperInvariant(Nome(i.Tipo)[0])}{Nome(i.Tipo)[1..]} \"{i.Nome}\"",
        };
        return $"{oQue}, que segue o contexto do jogo: {ctx}";
    }

    public static string Nome(TipoConteudo t) => t switch
    {
        TipoConteudo.Sala => "a sala", TipoConteudo.Personagem => "o personagem", TipoConteudo.Objeto => "o objeto",
        TipoConteudo.Item => "o item", TipoConteudo.Som => "o som", TipoConteudo.Musica => "a música",
        TipoConteudo.Cena => "a cena", TipoConteudo.Fala => "a voz da fala", TipoConteudo.Imagem => "a imagem", _ => "o vídeo",
    };

    private sealed record Bruto(TipoConteudo Tipo, string Nome, string Chave, bool Existe, string OrigemDoProjeto);

    private static EstadoConteudo Estado(Bruto b, Dictionary<string, RegistroConteudo> reg, out string origem)
    {
        reg.TryGetValue(b.Chave, out RegistroConteudo? r);
        origem = r?.Origem is { Length: > 0 } o ? o : b.OrigemDoProjeto;
        if (!b.Existe) return EstadoConteudo.Falta;
        if (r?.NoDisco == true) return EstadoConteudo.NoDisco;
        if (r?.Aprovado == true) return EstadoConteudo.Aprovado;
        return origem switch
        {
            "ia" => EstadoConteudo.FeitoPelaIa,
            "fora" => EstadoConteudo.TrazidoDeFora,
            "studio" => EstadoConteudo.FeitoNoStudio,
            _ => EstadoConteudo.SemOrigem,
        };
    }

    private static string Rel(string projectDir, string caminho) =>
        Path.GetRelativePath(projectDir, caminho).Replace('\\', '/');

    private static bool Existe(string projectDir, string rel) =>
        rel.Length > 0 && File.Exists(Path.Combine(projectDir, rel));

    /// <summary>Os objetos e personagens da Produção IA (os dois consoles) e as vozes das falas deles.</summary>
    private static IEnumerable<Bruto> DaIa(string projectDir)
    {
        string raiz = IaOrquestrador.PastaIa(projectDir);
        if (!Directory.Exists(raiz)) yield break;
        foreach (string dir in Directory.GetDirectories(raiz).Order(StringComparer.Ordinal))
        {
            if (!File.Exists(Path.Combine(dir, IaObjeto.FileName))) continue;
            IaObjeto o = IaObjeto.Load(dir);
            string nome = o.Nome.Length > 0 ? o.Nome : Path.GetFileName(dir);
            bool pers = o.Personagem.Length > 0 || o.Tipo is nameof(IaTipo.Personagem) or nameof(IaTipo.Monstro) or nameof(IaTipo.PersonagemIa) or nameof(IaTipo.MonstroIa);
            string arq = o.Personagem.Length > 0 ? o.Personagem : o.Malha;
            string chave = arq.Length > 0 ? Rel(projectDir, Path.Combine(dir, arq)) : $"{(pers ? "personagem" : "objeto")}:{nome}";
            yield return new Bruto(pers ? TipoConteudo.Personagem : TipoConteudo.Objeto, nome, chave, arq.Length > 0 && File.Exists(Path.Combine(dir, arq)), "ia");
            foreach (IaFala f in o.Falas)
            {
                string fchave = f.Vag.Length > 0 ? Rel(projectDir, Path.Combine(dir, f.Vag)) : $"fala:{nome}/{f.Id}";
                yield return new Bruto(TipoConteudo.Fala, $"{nome}: {f.Texto}", fchave, f.Vag.Length > 0 && File.Exists(Path.Combine(dir, f.Vag)), "ia");
            }
        }
    }

    private static List<Bruto> DoPs1(string projectDir)
    {
        var r = new List<Bruto>();
        World.WorldFile? mundo = World.WorldFile.TryLoadQuiet(projectDir, []);
        foreach (World.WorldRoomDef s in mundo?.Rooms ?? [])
        {
            r.Add(new Bruto(TipoConteudo.Sala, s.Name, s.Scene.Length > 0 ? s.Scene.Replace('\\', '/') : $"sala:{s.Name}", Existe(projectDir, s.Scene), "studio"));
            foreach (World.WorldInteractionDef i in s.Interactions.Where(i => i.Kind == World.InteractionKind.Item))
            {
                string nome = i.Lines.Count > 0 ? i.Lines[0] : $"item {i.ItemId}";
                // o item aparece pelo objeto da cena que ele esconde ao ser pego: sem objeto, o item não tem o que mostrar
                r.Add(new Bruto(TipoConteudo.Item, nome, $"item:{i.ItemId}", i.ItemObject.Length > 0, "studio"));
            }
        }
        string pers = Path.Combine(projectDir, World.CharacterBuilder.Folder);
        if (Directory.Exists(pers))
            foreach (string f in Directory.GetFiles(pers, "*" + World.CharacterBuilder.Extension).Order(StringComparer.Ordinal))
                r.Add(new Bruto(TipoConteudo.Personagem, Path.GetFileName(f).Replace(World.CharacterBuilder.Extension, ""), Rel(projectDir, f), true, ""));
        string modelos = Path.Combine(projectDir, "assets", "models"); // os TMD de fora (a caixa de entrada, CT2)
        if (Directory.Exists(modelos))
            foreach (string f in Directory.GetFiles(modelos, "*.tmd").Order(StringComparer.Ordinal))
                r.Add(new Bruto(TipoConteudo.Objeto, Path.GetFileNameWithoutExtension(f), Rel(projectDir, f), true, ""));
        foreach (var (espaco, e) in Audio.SoundsFile.LoadOrDefaults(projectDir).Slots.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            // o som vem da biblioteca de sons (fora do projeto) ou da Produção IA ("ia:<nome>.wav")
            string origem = e.Sample.StartsWith("ia:", StringComparison.Ordinal) ? "ia" : e.Sample.Length > 0 ? "fora" : "";
            r.Add(new Bruto(TipoConteudo.Som, espaco, e.Sample.Length > 0 ? e.Sample : $"som:{espaco}", e.Sample.Length > 0, origem));
        }
        foreach (Audio.MusicTrackDef m in Audio.MusicFile.Load(projectDir).Tracks)
            r.Add(new Bruto(TipoConteudo.Musica, m.Title, m.Source.Length > 0 ? m.Source.Replace('\\', '/') : $"musica:{m.Id}", Existe(projectDir, m.Source), ""));
        foreach (Cutscenes.CutsceneDef c in Cutscenes.CutscenesFile.Load(projectDir).Cutscenes)
            r.Add(new Bruto(TipoConteudo.Cena, c.Name, $"cena:{c.Id}", true, "studio"));
        foreach (Video.VideoDef v in Video.VideosFile.Load(projectDir).Videos)
        {
            bool gerado = v.Source.StartsWith("gerado:", StringComparison.Ordinal);
            r.Add(new Bruto(TipoConteudo.Video, v.Name, v.Source.Length > 0 && !gerado ? v.Source.Replace('\\', '/') : $"video:{v.Id}",
                gerado || Existe(projectDir, v.Source), gerado ? "studio" : ""));
        }
        r.AddRange(DaIa(projectDir));
        return r;
    }

    private static List<Bruto> DoPs2(string projectDir)
    {
        var r = new List<Bruto>(DaIa(projectDir));
        foreach (string s in Ps2.Ps2Projeto.ListarSons(projectDir))
            r.Add(new Bruto(TipoConteudo.Som, s, $"assets/sons/{s}.vag", true, ""));
        string mus = Path.Combine(projectDir, "assets", "musica");
        if (Directory.Exists(mus))
            foreach (string f in Directory.GetFiles(mus).Order(StringComparer.Ordinal))
                r.Add(new Bruto(TipoConteudo.Musica, Path.GetFileNameWithoutExtension(f), Rel(projectDir, f), true, ""));
        foreach (string v in Ps2.Ps2Videos.Listar(projectDir))
            r.Add(new Bruto(TipoConteudo.Video, Path.GetFileNameWithoutExtension(v), Rel(projectDir, v), true, ""));
        foreach (string t in Ps2.Ps2Imagens.Fontes(projectDir))
            r.Add(new Bruto(TipoConteudo.Imagem, Path.GetFileNameWithoutExtension(t), Rel(projectDir, t), true, ""));
        foreach (Ps2.Cinematica c in Ps2.Ps2Cinematicas.Ler(projectDir))
            r.Add(new Bruto(TipoConteudo.Cena, c.Nome, $"cena:{c.Nome}", true, "studio"));
        return r;
    }
}
