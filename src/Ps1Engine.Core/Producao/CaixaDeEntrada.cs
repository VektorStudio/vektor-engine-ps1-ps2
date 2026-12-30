using System.Globalization;
using System.Text;

namespace Ps1Engine.Core.Producao;

public enum TipoEntrada { Desconhecido, Modelo, Textura, Imagem, Som, Musica, Video }

/// <summary>Um arquivo esperando na caixa de entrada, com o tipo que o Studio reconheceu.</summary>
public sealed record ArquivoEntrada(string Caminho, TipoEntrada Tipo);

/// <summary>O que o usuário diz do arquivo: de onde veio, o autor, a licença, o tipo, o nome no jogo e para onde vai.</summary>
public sealed class PedidoEntrada
{
    public string Origem { get; set; } = "fora";
    public string Autor { get; set; } = "";
    public string Licenca { get; set; } = "";
    public TipoEntrada Tipo { get; set; }
    /// <summary>O nome no jogo; vazio = o nome do arquivo.</summary>
    public string Nome { get; set; } = "";
    /// <summary>Um dos <see cref="CaixaDeEntrada.Destinos"/> ("som:TIRO", "sala:2"), ou vazio (só entra no projeto).</summary>
    public string Destino { get; set; } = "";
}

public sealed record ResultadoEntrada(bool Ok, string Chave, string Erro, List<string> Avisos);

/// <summary>
/// CT2 (28/11/2026): a caixa de entrada do projeto. O arquivo de fora entra em <c>entrada/</c>; o Studio reconhece o tipo,
/// pede a origem, o autor e a licença, converte com os limites do console pelos conversores que já existem (PS1: o TMD de
/// até 128 px de textura, o TIM de 4 ou 8 bits, o som pelo espaço do sounds.json na taxa dele; PS2: o objeto da Produção
/// IA, o VAG a 22050 Hz, a música e o vídeo que o build converte) e grava o destino, o <c>conteudo.json</c> (CT1), o
/// <c>MAPA_DO_JOGO.md</c> do projeto e, nas imagens, o <c>CATALOGO.md</c> do jogo (regra 8). O original vai para
/// <c>entrada/importados/</c>.
/// </summary>
public static class CaixaDeEntrada
{
    public const string PastaNome = "entrada";
    private static readonly string[] ExtModelo = [".obj", ".gltf", ".glb", ".fbx", ".ply", ".dae", ".tmd", ".dff"];
    private static readonly string[] ExtImagem = [".png", ".jpg", ".jpeg", ".bmp"];
    private static readonly string[] ExtAudio = [".wav", ".ogg", ".mp3", ".flac"];
    private static readonly string[] ExtMidi = [".mid", ".midi"];

    /// <summary>Um WAV até este tamanho é um efeito (o espaço mais longo do PS1 tem 8 s); mais longo, uma música.</summary>
    public const float SomMaxSegundos = 8f;

    public static string Pasta(string projectDir) => Path.Combine(projectDir, PastaNome);

    public static List<ArquivoEntrada> Listar(string projectDir)
    {
        string d = Pasta(projectDir);
        return Directory.Exists(d)
            ? [.. Directory.GetFiles(d).Order(StringComparer.Ordinal).Select(f => new ArquivoEntrada(f, Reconhecer(f)))]
            : [];
    }

    public static TipoEntrada Reconhecer(string arquivo)
    {
        string ext = Path.GetExtension(arquivo).ToLowerInvariant();
        if (ExtModelo.Contains(ext)) return TipoEntrada.Modelo;
        if (ExtImagem.Contains(ext)) return TipoEntrada.Imagem;
        if (ExtMidi.Contains(ext)) return TipoEntrada.Musica;
        if (Ps2.Ps2Projeto.ExtensoesVideo.Contains(ext)) return TipoEntrada.Video;
        if (ext == ".wav")
        {
            try
            {
                var (pcm, taxa) = Assets.Audio.WavReader.Read(arquivo);
                return pcm.Length <= SomMaxSegundos * taxa ? TipoEntrada.Som : TipoEntrada.Musica;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException) { return TipoEntrada.Som; }
        }
        return ExtAudio.Contains(ext) ? TipoEntrada.Musica : TipoEntrada.Desconhecido;
    }

    /// <summary>Para onde o tipo pode ir neste projeto: (o valor de <see cref="PedidoEntrada.Destino"/>, o texto).</summary>
    public static List<(string Valor, string Texto)> Destinos(string projectDir, TipoEntrada tipo)
    {
        var r = new List<(string, string)>();
        if (Ps2.Ps2Projeto.EhPs2(projectDir)) return r; // no PS2 o lugar é escolhido no jogo.lua e na cena
        if (tipo == TipoEntrada.Som)
            foreach (Audio.SoundSlot s in Audio.GameSounds.Slots) r.Add(($"som:{s.Id}", $"o som: {s.Name}"));
        if (tipo == TipoEntrada.Musica)
            foreach (World.WorldRoomDef s in World.WorldFile.TryLoadQuiet(projectDir, [])?.Rooms ?? [])
                r.Add(($"sala:{s.Id}", $"a música da sala {s.Name}"));
        return r;
    }

    public static ResultadoEntrada Importar(string projectDir, string arquivo, PedidoEntrada p)
    {
        if (!File.Exists(arquivo)) return Erro($"{Path.GetFileName(arquivo)} não existe.");
        if (p.Autor.Trim().Length == 0 || p.Licenca.Trim().Length == 0) return Erro("Diga o autor e a licença do arquivo (regra 8: tudo com a origem).");
        TipoEntrada tipo = p.Tipo == TipoEntrada.Desconhecido ? Reconhecer(arquivo) : p.Tipo;
        if (tipo == TipoEntrada.Desconhecido) return Erro($"O tipo de {Path.GetFileName(arquivo)} não foi reconhecido.");
        bool ps2 = Ps2.Ps2Projeto.EhPs2(projectDir);
        string nome = Limpo(p.Nome.Length > 0 ? p.Nome : Path.GetFileNameWithoutExtension(arquivo), ps2 ? 31 : 8);
        var avisos = new List<string>();
        string chave;
        try
        {
            chave = ps2 ? ParaPs2(projectDir, arquivo, tipo, nome, avisos) : ParaPs1(projectDir, arquivo, tipo, nome, p.Destino, avisos);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return Erro(e.Message);
        }
        ConteudoDoJogo.Registrar(projectDir, chave, new RegistroConteudo { Origem = p.Origem, Autor = p.Autor.Trim(), Licenca = p.Licenca.Trim(), Destino = p.Destino });
        string linha = $"- **{nome}** ({Texto(tipo)}): `{chave}`; a origem: {p.Origem}, o autor: {p.Autor.Trim()}, a licença: {p.Licenca.Trim()}" +
                       $"{(p.Destino.Length > 0 ? $", vai para {p.Destino}" : "")}; entrou em {DateTime.Now.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} pela caixa de entrada.";
        Anotar(Path.Combine(projectDir, "MAPA_DO_JOGO.md"), "## A caixa de entrada (CT2)", linha);
        if (tipo is TipoEntrada.Imagem or TipoEntrada.Textura)
        {
            if (Catalogo(projectDir) is { } cat)
                Anotar(cat, "## A caixa de entrada (CT2)", linha + " **Espera a aprovação do usuário** (regra 6).");
            else avisos.Add("O jogo não tem o biblioteca_conceitos/<jogo>/CATALOGO.md: a imagem ficou só no mapa do jogo.");
        }
        string dest = Path.Combine(Pasta(projectDir), "importados");
        Directory.CreateDirectory(dest);
        string alvo = Path.Combine(dest, Path.GetFileName(arquivo));
        if (Path.GetFullPath(arquivo).StartsWith(Path.GetFullPath(Pasta(projectDir)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            File.Move(arquivo, alvo, overwrite: true);
        return new ResultadoEntrada(true, chave, "", avisos);
    }

    public static string Texto(TipoEntrada t) => t switch
    {
        TipoEntrada.Modelo => "modelo", TipoEntrada.Textura => "textura", TipoEntrada.Imagem => "imagem", TipoEntrada.Som => "som",
        TipoEntrada.Musica => "música", TipoEntrada.Video => "vídeo", _ => "desconhecido",
    };

    private static ResultadoEntrada Erro(string e) => new(false, "", e, []);

    private static string Limpo(string s, int max)
    {
        string b = new([.. s.ToLowerInvariant().Normalize(NormalizationForm.FormD).Where(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_')]);
        if (b.Length == 0) b = "arquivo";
        return b.Length > max ? b[..max] : b;
    }

    private static string Rel(string projectDir, string caminho) => Path.GetRelativePath(projectDir, caminho).Replace('\\', '/');

    private static string Copiar(string projectDir, string arquivo, string pasta, string nome)
    {
        string d = Path.Combine(projectDir, pasta);
        Directory.CreateDirectory(d);
        string alvo = Path.Combine(d, nome + Path.GetExtension(arquivo).ToLowerInvariant());
        File.Copy(arquivo, alvo, overwrite: true);
        return Rel(projectDir, alvo);
    }

    private static string ParaPs1(string projectDir, string arquivo, TipoEntrada tipo, string nome, string destino, List<string> avisos)
    {
        switch (tipo)
        {
            case TipoEntrada.Modelo:
            {
                string tmp = Path.Combine(Path.GetDirectoryName(arquivo)!, nome + Path.GetExtension(arquivo));
                bool renomear = !string.Equals(Path.GetFileName(arquivo), Path.GetFileName(tmp), StringComparison.OrdinalIgnoreCase);
                if (renomear) File.Copy(arquivo, tmp, overwrite: true);
                try
                {
                    var (caminho, info) = Assets.Compilers.MeshImporter.ImportIntoProject(renomear ? tmp : arquivo, projectDir);
                    avisos.Add($"O TMD: {info.Vertices} vértices e {info.Primitives} faces.");
                    return Rel(projectDir, caminho);
                }
                finally { if (renomear) File.Delete(tmp); }
            }
            case TipoEntrada.Imagem or TipoEntrada.Textura:
            {
                string? tex = Textures.ModelTextureImport.Import(projectDir, new Scene.ImportedImage(nome, File.ReadAllBytes(arquivo)))
                              ?? throw new InvalidDataException($"{Path.GetFileName(arquivo)} não abre como imagem.");
                avisos.Add($"A textura '{tex}': no máximo {Textures.ModelTextureImport.MaxSide} px, em potência de 2, 4 ou 8 bits.");
                return Rel(projectDir, Textures.TextureLibrary.PathFor(projectDir, tex));
            }
            case TipoEntrada.Som:
            {
                if (!string.Equals(Path.GetExtension(arquivo), ".wav", StringComparison.OrdinalIgnoreCase)) throw new NotSupportedException("O som do PS1 entra em WAV.");
                string rel = Copiar(projectDir, arquivo, IaEfeitos.PastaPs1, nome);
                string amostra = IaEfeitos.Prefixo + Path.GetFileName(rel);
                if (destino.StartsWith("som:", StringComparison.Ordinal))
                {
                    string id = destino[4..];
                    Audio.SoundSlot slot = Audio.GameSounds.Slots.FirstOrDefault(s => s.Id == id) ?? throw new ArgumentException($"O espaço de som '{id}' não existe.");
                    Audio.SoundsFile f = Audio.SoundsFile.LoadOrDefaults(projectDir);
                    if (!f.Slots.TryGetValue(id, out Audio.SoundChoice? e)) f.Slots[id] = e = new Audio.SoundChoice { Rate = slot.Rate, MaxSeconds = slot.MaxSeconds, Volume = slot.Volume };
                    e.Sample = amostra;
                    f.Save(projectDir);
                    avisos.Add($"O som vai no espaço '{slot.Name}': o build converte para VAG a {e.Rate} Hz e corta em {e.MaxSeconds:0.#} s.");
                }
                return amostra;
            }
            case TipoEntrada.Musica:
            {
                string rel = Copiar(projectDir, arquivo, "audio/musicas", nome);
                Audio.MusicFile m = Audio.MusicFile.Load(projectDir);
                string id = nome.ToUpperInvariant();
                m.Tracks.RemoveAll(t => t.Id == id);
                m.Tracks.Add(new Audio.MusicTrackDef { Id = id, Title = nome, Source = rel, Order = m.Tracks.Count });
                if (destino.StartsWith("sala:", StringComparison.Ordinal) && int.TryParse(destino[5..], out int sala))
                {
                    if (!m.Rooms.TryGetValue(sala, out Audio.RoomMusicDef? rm)) m.Rooms[sala] = rm = new Audio.RoomMusicDef();
                    rm.Music = id;
                }
                m.Save(projectDir);
                return rel;
            }
            default:
            {
                string rel = Copiar(projectDir, arquivo, "videos", nome);
                Video.VideosFile v = Video.VideosFile.Load(projectDir);
                string id = nome.ToUpperInvariant();
                v.Videos.RemoveAll(x => x.Id == id);
                v.Videos.Add(new Video.VideoDef { Id = id, Name = nome, Source = rel });
                v.Save(projectDir);
                avisos.Add("O vídeo é convertido no build pelo psxavenc (até 320x240).");
                return rel;
            }
        }
    }

    private static string ParaPs2(string projectDir, string arquivo, TipoEntrada tipo, string nome, List<string> avisos)
    {
        switch (tipo)
        {
            case TipoEntrada.Modelo:
            {
                Ps2.Ps2Importacao imp = Ps2.Ps2Importar.Modelo(projectDir, arquivo, nome);
                avisos.Add($"O objeto: {imp.Triangulos} triângulos, {imp.Texturas} textura(s).");
                avisos.AddRange(imp.Avisos);
                return Rel(projectDir, Path.Combine(imp.Pasta, imp.Objeto.Malha));
            }
            case TipoEntrada.Imagem:
                avisos.Add("A imagem entra como tela (assets/telas); o build a converte.");
                return Copiar(projectDir, arquivo, Ps2.Ps2Imagens.Pasta, nome);
            case TipoEntrada.Textura:
                throw new NotSupportedException("No PS2 a textura entra com o modelo (ao lado dele, ou dentro do .glb).");
            case TipoEntrada.Som:
            {
                if (!string.Equals(Path.GetExtension(arquivo), ".wav", StringComparison.OrdinalIgnoreCase)) throw new NotSupportedException("O som do PS2 entra em WAV.");
                var (pcm, taxa) = Assets.Audio.WavReader.Read(arquivo);
                short[] baixo = Audio.GameSounds.Resample(pcm, taxa, Ps2.Ps2Projeto.TaxaEfeitos);
                string d = Path.Combine(projectDir, "assets", "sons");
                Directory.CreateDirectory(d);
                string alvo = Path.Combine(d, nome + ".vag");
                File.WriteAllBytes(alvo, Assets.Audio.VagAdpcmEncoder.Encode(baixo, Ps2.Ps2Projeto.TaxaEfeitos, nome.ToUpperInvariant()));
                const int taxaPs2 = Ps2.Ps2Projeto.TaxaEfeitos;
                avisos.Add($"O som: VAG a {taxaPs2} Hz, {baixo.Length / (float)taxaPs2:0.0} s.");
                return Rel(projectDir, alvo);
            }
            case TipoEntrada.Musica:
                avisos.Add("A música entra em assets/musica; o build a converte (o .mid pelo SoundFont, o áudio a 48 kHz).");
                return Copiar(projectDir, arquivo, "assets/musica", nome);
            default:
                return Copiar(projectDir, arquivo, "assets/videos", nome);
        }
    }

    /// <summary>O CATALOGO.md do jogo: <c>biblioteca_conceitos/&lt;nome da pasta do projeto em minúsculas&gt;/</c>, acima do projeto.</summary>
    public static string? Catalogo(string projectDir)
    {
        string jogo = Path.GetFileName(Path.GetFullPath(projectDir).TrimEnd(Path.DirectorySeparatorChar)).ToLowerInvariant();
        for (DirectoryInfo? d = Directory.GetParent(Path.GetFullPath(projectDir)); d != null; d = d.Parent)
        {
            string c = Path.Combine(d.FullName, "biblioteca_conceitos", jogo, "CATALOGO.md");
            if (File.Exists(c)) return c;
        }
        return null;
    }

    private static void Anotar(string md, string secao, string linha)
    {
        string t = File.Exists(md) ? File.ReadAllText(md) : "";
        string nl = t.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        if (!t.Contains(secao, StringComparison.Ordinal)) t = t.TrimEnd() + (t.Length > 0 ? nl + nl : "") + secao + nl + nl;
        else if (!t.EndsWith(nl, StringComparison.Ordinal)) t += nl;
        File.WriteAllText(md, t + linha + nl);
    }
}
