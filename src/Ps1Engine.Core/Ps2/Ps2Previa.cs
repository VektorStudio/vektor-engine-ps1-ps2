using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.Ps2;

/// <summary>A prévia de um objeto do projeto como o PS2 vai mostrar (item 49d).</summary>
public sealed record PreviaPs2(
    string Pasta, string Nome, bool ForaDoJogo, SceneMesh? Malha, Ps2Projeto.Ps2Textura? Textura,
    int Triangulos, int Vertices, int BytesRam, int BytesVram, IReadOnlyList<int> LodTriangulos, IReadOnlyList<string> Problemas)
{
    /// <summary>O resumo para a tela.</summary>
    public string Resumo()
    {
        string tex = Textura == null ? "sem textura (só as cores)" : $"textura {Textura.Lado}x{Textura.Lado} em {Textura.Bits} bits ({Textura.BytesVram / 1024.0:0.0} KB da VRAM com a paleta)";
        string lods = LodTriangulos.Count > 0 ? $"; de longe, a redução quádrica daria {string.Join(", ", LodTriangulos)} triângulos" : "";
        return $"{Triangulos} triângulos, {Vertices} vértices ({BytesRam / 1024.0:0.0} KB na RAM do EE); {tex}{lods}.";
    }
}

/// <summary>
/// A prévia dos objetos da Produção IA e da Modelagem 3D antes de irem para o disco (item 49d): a malha (eixos do
/// Studio), a textura do jeito que o jogo leva (o lado, os 4 ou 8 bits e a paleta do <c>ps2projeto.json</c>, a mesma
/// conversão do build), os números e os LODs. Descartar move o objeto para <c>assets/ia_fora</c> (o build não lê; dá
/// para trazer de volta).
/// </summary>
public static class Ps2Previa
{
    public const string PastaFora = "ia_fora";

    public static string Fora(string projectDir) => Path.Combine(projectDir, "assets", PastaFora);

    /// <summary>As pastas dos objetos fora do jogo.</summary>
    public static List<string> ObjetosFora(string projectDir) =>
        Directory.Exists(Fora(projectDir)) ? [.. Directory.GetDirectories(Fora(projectDir)).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)] : [];

    /// <summary>A prévia do objeto <paramref name="pasta"/> (em assets/ia ou, se descartado, em assets/ia_fora).</summary>
    public static PreviaPs2 De(string projectDir, string pasta)
    {
        string dir = Path.Combine(IaOrquestrador.PastaIa(projectDir), pasta);
        bool fora = !Directory.Exists(dir);
        if (fora) dir = Path.Combine(Fora(projectDir), pasta);
        if (!Directory.Exists(dir)) throw new DirectoryNotFoundException($"o objeto {pasta} não está em assets/ia nem em assets/{PastaFora}");
        IaObjeto o = IaObjeto.Load(dir);
        var problemas = new List<string>();
        Ps2ProjetoInfo info = Ps2Projeto.Info(projectDir) ?? new Ps2ProjetoInfo();
        Ps2Projeto.Ps2Textura? tex = Ps2Projeto.TexturaDoObjeto(dir, o, problemas, (info.Texturas ?? "auto").Trim().ToLowerInvariant(), (info.Paleta ?? "rgb").Trim().ToLowerInvariant());
        Ps2Projeto.Ps2Malha? m = Ps2Projeto.MalhaDoObjeto(dir, o, tex != null);
        if (m == null)
            problemas.Add(o.Falas.Count > 0 && string.IsNullOrEmpty(o.Malha)
                // (21/10) a pasta só com as falas de um personagem (a voz da Produção IA) aparecia como um objeto vazio
                ? $"🔊 não é um modelo 3D: é a voz de um personagem, com {o.Falas.Count} fala(s) (ouça e troque na aba 🔊 Som): " + string.Join(" | ", o.Falas.Select(f => f.Texto))
                : "o objeto ainda não tem malha que o PS2 use (o personagem tem o próprio caminho).");
        SceneMesh? studio = MalhaStudio(dir, o);
        if (tex != null && m?.St == null) tex = null; // sem S,T a textura não vai
        int tri = (m?.Pos.Count ?? 0) / 3;
        var mem = studio != null ? Otimizacao.Memoria(studio, tex?.Lado ?? 0, tex?.Bits ?? 8) : new MemoriaModelo(tri, m?.Pos.Count ?? 0, 0, 0);
        List<int> lods = studio != null && studio.Triangles.Count >= 8 ? [.. Otimizacao.Lods(studio).Select(l => l.Triangles.Count)] : [];
        return new PreviaPs2(Path.GetFileName(dir), o.Nome, fora, studio, tex, tri, m?.Pos.Count ?? 0, mem.BytesRam, tex?.BytesVram ?? 0, lods, problemas);
    }

    /// <summary>A malha do objeto nos eixos do Studio (Y para baixo), como a aba de Modelagem lê.</summary>
    public static SceneMesh? MalhaStudio(string dir, IaObjeto o)
    {
        string arq = Path.Combine(dir, o.Malha);
        if (o.Malha.Length == 0 || !File.Exists(arq) || o.Malha == IaOrquestrador.ArquivoPersonagem) return null;
        if (o.Malha == Ps2Importar.ArquivoModelo)
        {
            var objs = SceneFile.Load(arq);
            return objs.Count == 1 ? objs[0].Mesh : null;
        }
        return IaOrquestrador.LerMalhaDoObjeto(arq, o);
    }

    /// <summary>Tira o objeto do jogo (para assets/ia_fora) ou traz de volta. Devolve a pasta nova.</summary>
    public static string Descartar(string projectDir, string pasta, bool descartar)
    {
        string de = Path.Combine(descartar ? IaOrquestrador.PastaIa(projectDir) : Fora(projectDir), pasta);
        string para = Path.Combine(descartar ? Fora(projectDir) : IaOrquestrador.PastaIa(projectDir), pasta);
        if (!Directory.Exists(de)) throw new DirectoryNotFoundException($"o objeto {pasta} não está em {Path.GetFileName(Path.GetDirectoryName(de))}");
        if (Directory.Exists(para)) throw new IOException($"já existe {pasta} no destino");
        Directory.CreateDirectory(Path.GetDirectoryName(para)!);
        Directory.Move(de, para);
        return para;
    }
}
