using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Ps2.Captura;

namespace Ps1Engine.Core.Filme3d;

/// <summary>De onde vem a câmera do filme.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CameraFilme>))]
public enum CameraFilme
{
    /// <summary>A trajetória do celular (o ARCore) gravada na tomada; sem ARCore, o celular parado onde estava.</summary>
    Celular,

    /// <summary>Uma câmera parada, na posição e no alvo dados (no espaço da âncora).</summary>
    Fixa,

    /// <summary>Nenhuma: fica a câmera da cena (a cinemática do PS2 ou a cena do PS1) ou a do jogo.</summary>
    Jogo,
}

/// <summary>
/// Um flash na linha do tempo do filme (item 57: o único efeito da linha do tempo; tremor, filtros e partículas são das
/// engines, no jogo): a tela fica branca na <see cref="Forca"/> no tempo <see cref="T"/> e volta ao normal em linha reta em
/// <see cref="Segundos"/>. Vai junto em todas as saídas: pintado em cada quadro do vídeo (MP4, STR e MPEG), a marca
/// <c>flash</c> da cinemática no tempo real do PS2 e o fade "do branco" da cena no PS1.
/// </summary>
public sealed class FlashFilme
{
    /// <summary>O momento do flash, em segundos desde o começo do corte (o quadro 0 do filme).</summary>
    public double T { get; set; }

    /// <summary>Quanto tempo o branco leva para sumir (até <see cref="Filme3dArquivo.FlashSegundosMax"/>).</summary>
    public double Segundos { get; set; } = 0.25;

    /// <summary>O quanto de branco no começo (0 a 1; 1 = a tela toda branca). No PS1, o fade do branco é sempre cheio.</summary>
    public float Forca { get; set; } = 1;

    public FlashFilme Clone() => (FlashFilme)MemberwiseClone();
}

/// <summary>A conta do flash (a mesma no vídeo, na prévia e nos testes).</summary>
public static class Filme3dFlash
{
    /// <summary>O branco no tempo <paramref name="t"/> do filme (0 a 1): o maior dos flashes que estão sumindo agora.</summary>
    public static float Alfa(IReadOnlyList<FlashFilme> flashes, double t)
    {
        float a = 0;
        foreach (FlashFilme f in flashes)
        {
            if (t < f.T - 1e-9 || f.Segundos <= 0 || t >= f.T + f.Segundos) continue;
            a = MathF.Max(a, Math.Clamp(f.Forca, 0, 1) * (float)(1 - (t - f.T) / f.Segundos));
        }
        return a;
    }

    /// <summary>Pinta o branco no quadro (ARGB/BGRA de 8 bits por canal): cada cor vai em direção ao 255 pelo alfa.</summary>
    public static int[] Aplicar(int[] px, float alfa)
    {
        if (alfa <= 0) return px;
        int k = (int)MathF.Round(Math.Clamp(alfa, 0, 1) * 256);
        var o = new int[px.Length];
        for (int i = 0; i < px.Length; i++)
        {
            int c = px[i];
            int r = (c >> 16) & 0xFF, g = (c >> 8) & 0xFF, b = c & 0xFF;
            r += (255 - r) * k >> 8;
            g += (255 - g) * k >> 8;
            b += (255 - b) * k >> 8;
            o[i] = (int)(c & 0xFF000000) | (r << 16) | (g << 8) | b;
        }
        return o;
    }
}

/// <summary>
/// Um filme da aba 🎬 Filme 3D (item 54c): uma tomada .PSMOV3D do app (54b) posta no personagem do projeto, com o corte,
/// as 5 pistas (corpo, rosto, mãos, câmera e áudio), a âncora (onde o ator fica na sala) e as opções da exportação (54d).
/// Os filmes ficam no <c>filme3d.json</c> do projeto e as tomadas em <c>filme3d/tomadas/</c>; não é um sistema de cena
/// novo: a exportação em tempo real grava nas cenas que já existem (as <c>cinematicas.json</c> do PS2 e as
/// <c>cutscenes.json</c> do PS1).
/// </summary>
public sealed class Filme3dDef
{
    /// <summary>O nome (letras minúsculas, números e _; até <see cref="Filme3dArquivo.NomeMax"/>): o clipe no jogo é <c>f3d_nome</c>.</summary>
    public string Nome { get; set; } = "filme1";

    /// <summary>A tomada, relativa à pasta do projeto (ex.: <c>filme3d/tomadas/cena1.psmov3d</c>).</summary>
    public string Tomada { get; set; } = "";

    /// <summary>
    /// 29/10 (PS1): de quem é o clipe: "" = o jogador; senão o nome de um personagem (de characters/ ou um inimigo ou NPC
    /// das cenas, ex.: "Otis"). Um filme de outro personagem é só o clipe dele (sem a cena, a câmera e o som).
    /// </summary>
    public string Personagem { get; set; } = "";

    /// <summary>
    /// 29/10 (PS1): o nome do clipe no personagem: "" = <c>f3d_nome</c>; senão esse nome, trocando o clipe que o personagem
    /// já tem com ele (ex.: "morrer", "queimar", "de joelhos", "ser atingido cabeca"). Um filme com o nome do clipe é só o
    /// clipe (sem a cena).
    /// </summary>
    public string ClipeNome { get; set; } = "";

    /// <summary>29/10: o filme é só um clipe de personagem (o de outro personagem ou com o nome do clipe): sem cena nem câmera.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool SoClipe => Personagem.Length > 0 || ClipeNome.Length > 0;

    /// <summary>O corte: o começo e o fim, em segundos da tomada (pelo relógio do áudio). Fim 0 = até o fim.</summary>
    public double Inicio { get; set; }

    public double Fim { get; set; }

    public bool Corpo { get; set; } = true;
    public bool Rosto { get; set; } = true;
    public bool Maos { get; set; } = true;
    public bool Audio { get; set; } = true;
    public CameraFilme Camera { get; set; } = CameraFilme.Celular;

    /// <summary>
    /// A distância do celular ao ator no começo da tomada (metros, medida na hora de filmar). O celular comum não mede a
    /// profundidade (a correção 2 do item 54): sem ela não dá para pôr a câmera do celular no espaço do jogo, e a pista da
    /// câmera pelo celular fica parada (a validação avisa). Nulo = não informada.
    /// </summary>
    public float? DistanciaM { get; set; }

    /// <summary>A câmera fixa: x, y, z da posição e x, y, z do alvo, em metros, no espaço da âncora (o ator nos pés, olhando +Z).</summary>
    public float[] CameraFixa { get; set; } = [0, 1.5f, 3, 0, 1.2f, 0];

    /// <summary>A âncora: onde o ator fica na sala (x, z em metros do jogo) e para onde olha (graus; 0 = +Z).</summary>
    public float AncoraX { get; set; }

    public float AncoraZ { get; set; }
    public float AncoraYaw { get; set; }

    /// <summary>
    /// 31/10 (DT-334): o ator anda pela sala: com os pontos na imagem e a lente do ARCore na tomada, o quadril sai de onde
    /// estava em cada quadro (<see cref="QuadrilPelaImagem"/>), e a distância do celular ao ator fica medida. Desligado (ou
    /// sem os pontos), o ator fica na âncora, como antes. Só no filme com cena: o clipe de personagem fica no lugar (o
    /// jogo é que anda com ele).
    /// </summary>
    public bool AtorAnda { get; set; } = true;

    /// <summary>O filtro 1€ nos pontos (o mesmo da captura, item 36b): tira o tremor do MediaPipe sem atrasar os gestos rápidos.</summary>
    public bool Suavizar { get; set; } = true;

    /// <summary>
    /// O corte mínimo do filtro 1€ (Hz) e o beta (o quanto o corte sobe com a velocidade, por metro por segundo). São
    /// escolhas de animação, não medidas: os pontos do filme estão em metros, e o beta 0,007 do artigo do 1€ (feito para o
    /// mouse, em pixels) deixaria o corte parado em 1 Hz e apagaria um aceno. Com 2 Hz e beta 2, a mão a 1 m/s corta em
    /// 4 Hz, e o aceno de 1,25 Hz passa com mais da metade do giro (o teste mede); o tremor parado é cortado em 2 Hz.
    /// </summary>
    public float SuavizarCorte { get; set; } = 2.0f;

    public float SuavizarBeta { get; set; } = 2.0f;

    /// <summary>O peso da respiração (camada aditiva no peito; 0 = desligada, o padrão: a captura já tem o peito se mexendo).</summary>
    public float Respiracao { get; set; }

    /// <summary>Os passos pelo piso (o foley automático): os toques dos pés viram o som de passo do projeto.</summary>
    public bool Foley { get; set; } = true;

    /// <summary>Abaixa a música enquanto alguém fala (o "ducking").</summary>
    public bool Ducking { get; set; } = true;

    /// <summary>O volume da música durante a fala (0 a 100) com o <see cref="Ducking"/>.</summary>
    public int VolumeNaFala { get; set; } = 50;

    /// <summary>A pista do flash (item 57): os flashes na ordem do tempo.</summary>
    public List<FlashFilme> Flashes { get; set; } = [];

    /// <summary>
    /// (05/11/2026) O fundo do vídeo do filme (os modos 2 e 3: o STR, o MPEG e o MP4): "ceu" (o degradê de antes), "cor"
    /// (<see cref="FundoCor"/>), "imagem" (<see cref="FundoImagem"/>: outro ambiente, outro lugar, a foto de uma sala do
    /// jogo) ou "verde" (o verde de recorte, sem o chão, para juntar com outro vídeo depois). O modo 1 (em tempo real no
    /// console) usa a sala do jogo.
    /// </summary>
    public string Fundo { get; set; } = "ceu";

    /// <summary>A cor do fundo "cor" (R, G, B de 0 a 255).</summary>
    public int[] FundoCor { get; set; } = [40, 40, 48];

    /// <summary>A imagem do fundo "imagem", relativa à pasta do projeto (PNG ou JPG; cobre a tela inteira, cortando as bordas).</summary>
    public string FundoImagem { get; set; } = "";

    /// <summary>O chão quadriculado de 1 m (no fundo "verde" ele nunca aparece).</summary>
    public bool Chao { get; set; } = true;

    /// <summary>A neblina (a atmosfera): a cor vai cobrindo o que está longe, de <see cref="NeblinaPerto"/> a <see cref="NeblinaLonge"/> metros.</summary>
    public bool Neblina { get; set; }

    public int[] NeblinaCor { get; set; } = [150, 160, 175];
    public float NeblinaPerto { get; set; } = 3f;
    public float NeblinaLonge { get; set; } = 14f;

    /// <summary>Os fundos aceitos.</summary>
    public static readonly string[] Fundos = ["ceu", "cor", "imagem", "verde"];

    public Filme3dDef Clone()
    {
        var c = (Filme3dDef)MemberwiseClone();
        c.CameraFixa = [.. CameraFixa];
        c.FundoCor = [.. FundoCor];
        c.NeblinaCor = [.. NeblinaCor];
        c.Flashes = [.. Flashes.Select(x => x.Clone())];
        return c;
    }
}

/// <summary>O <c>filme3d.json</c> do projeto: a versão e os filmes.</summary>
public sealed partial class Filme3dArquivo
{
    public const string Arquivo = "filme3d.json";
    public const string PastaTomadas = "filme3d/tomadas";
    public const int NomeMax = 20;

    /// <summary>O maior filme (segundos): o PS1 leva até 600 quadros de 30/s num clipe (o <c>AnimationClip.MaxFrames</c>).</summary>
    public const double SegundosMax = 20;

    /// <summary>
    /// Os flashes de um filme: até 7 (a cena do PS1 leva até 8 fades, <see cref="Cutscenes.CutsceneDef.MaxFades"/>, e o
    /// primeiro é a entrada do preto do filme), cada um sumindo em até 2 s.
    /// </summary>
    public const int FlashesMax = 7;

    public const double FlashSegundosMax = 2;

    public int Versao { get; set; } = 1;
    public List<Filme3dDef> Filmes { get; set; } = [];

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    [GeneratedRegex("^[a-z][a-z0-9_]*$")]
    private static partial Regex NomeValido();

    /// <summary>O nome vale para um filme (letras minúsculas, números e _, começando por letra, até <see cref="NomeMax"/>).</summary>
    public static bool NomeValidoPublico(string nome) => nome.Length <= NomeMax && NomeValido().IsMatch(nome);

    public static string Caminho(string projectDir) => Path.Combine(projectDir, Arquivo);

    public static Filme3dArquivo Ler(string projectDir)
    {
        string p = Caminho(projectDir);
        if (!File.Exists(p)) return new Filme3dArquivo();
        return JsonSerializer.Deserialize<Filme3dArquivo>(File.ReadAllText(p), Json) ?? new Filme3dArquivo();
    }

    public void Salvar(string projectDir) => File.WriteAllText(Caminho(projectDir), JsonSerializer.Serialize(this, Json));

    /// <summary>O caminho completo da tomada de um filme.</summary>
    public static string Tomada(string projectDir, Filme3dDef f) => Path.GetFullPath(Path.Combine(projectDir, f.Tomada));

    /// <summary>
    /// Copia uma tomada .PSMOV3D (conferida pela leitura) para <c>filme3d/tomadas</c> e cria o filme dela (o nome pelo
    /// arquivo, sem repetir). Devolve o filme novo, já na lista (falta salvar).
    /// </summary>
    public Filme3dDef Importar(string projectDir, string psmov3d)
    {
        Psmov3d t = Psmov3d.Ler(psmov3d); // recusa o arquivo estragado antes de copiar
        if (t.Quadros.Count < 2) throw new InvalidDataException("a tomada tem menos de 2 quadros");
        string pasta = Path.Combine(projectDir, PastaTomadas);
        Directory.CreateDirectory(pasta);
        string baseNome = Limpo(Path.GetFileNameWithoutExtension(psmov3d));
        string nome = baseNome;
        for (int k = 2; Filmes.Any(f => f.Nome == nome); k++) nome = (baseNome.Length > NomeMax - 3 ? baseNome[..(NomeMax - 3)] : baseNome) + "_" + k.ToString(CultureInfo.InvariantCulture);
        // 31/10: o .SKEL32 (o Modelo 3D, ou o FreeMoCap) fica com a extensão dele: é lido como uma tomada só com o corpo
        string destino = Path.Combine(pasta, nome + (t.DoSkel32 ? ".skel32" : ".psmov3d"));
        if (!Path.GetFullPath(psmov3d).Equals(Path.GetFullPath(destino), StringComparison.OrdinalIgnoreCase)) File.Copy(psmov3d, destino, true);
        var f = new Filme3dDef
        {
            Nome = nome,
            Tomada = Path.GetRelativePath(projectDir, destino).Replace('\\', '/'),
            Camera = t.ModoCamera == Psmov3d.CameraArCore ? CameraFilme.Celular : CameraFilme.Fixa,
            Fim = Math.Min(t.Segundos, SegundosMax),
        };
        if (t.DoSkel32)
        {
            // só o corpo veio: as outras pistas começam desligadas (sem os avisos de "a tomada não tem...")
            f.Rosto = f.Maos = f.Audio = false;
            f.Camera = CameraFilme.Jogo;
        }
        Filmes.Add(f);
        return f;
    }

    /// <summary>Um nome de arquivo como nome de filme: minúsculas sem acento, números e _, começando por letra.</summary>
    public static string Limpo(string s)
    {
        string n = new([.. Ps2.Ps2Personagem.NomeSimples(s).Select(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' ? c : '_')]);
        n = n.Trim('_');
        if (n.Length == 0 || !char.IsAsciiLetterLower(n[0])) n = "f" + n;
        return n.Length > NomeMax ? n[..NomeMax] : n;
    }

    /// <summary>Os erros (o filme não sai) e os avisos de todos os filmes.</summary>
    /// <summary>O nome mais comprido do clipe de um filme (29/10: "ser atingido cabeca" cabe).</summary>
    public const int ClipeNomeMax = 31;

    public (List<string> Erros, List<string> Avisos) Validar(string projectDir)
    {
        var erros = new List<string>();
        var avisos = new List<string>();
        var nomes = new HashSet<string>(StringComparer.Ordinal);
        foreach (Filme3dDef f in Filmes)
        {
            string q = $"o filme \"{f.Nome}\"";
            if (!NomeValido().IsMatch(f.Nome) || f.Nome.Length > NomeMax) erros.Add($"{q}: o nome vai com letras minúsculas, números e _ (começando por letra), até {NomeMax}.");
            else if (!nomes.Add(f.Nome)) erros.Add($"{q} aparece duas vezes.");
            string tomada = Tomada(projectDir, f);
            if (!File.Exists(tomada))
            {
                erros.Add($"{q}: a tomada {f.Tomada} não existe.");
                continue;
            }
            Psmov3d t;
            try
            {
                t = Psmov3d.Ler(tomada);
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or EndOfStreamException)
            {
                erros.Add($"{q}: a tomada {f.Tomada} não abre ({ex.Message}).");
                continue;
            }
            double fim = f.Fim > 0 ? f.Fim : t.Segundos;
            if (f.Inicio < 0 || fim <= f.Inicio) erros.Add($"{q}: o corte vai do começo ({f.Inicio:0.##} s) a um fim maior ({fim:0.##} s).");
            else if (fim > t.Segundos + 1e-6) erros.Add($"{q}: o fim ({fim:0.##} s) passa da tomada ({t.Segundos:0.##} s).");
            else if (fim - f.Inicio > SegundosMax + 1e-6) erros.Add($"{q}: o corte tem {fim - f.Inicio:0.##} s; o máximo é {SegundosMax:0} s (o clipe do PS1 leva 600 quadros de 30/s).");
            if (!f.Corpo && !f.Rosto && !f.Maos && !f.Audio && f.Camera == CameraFilme.Jogo) erros.Add($"{q}: todas as pistas estão desligadas.");
            if (f.Corpo && t.Quadros.All(x => x.Corpo == null)) avisos.Add($"{q}: a tomada não tem o corpo (o ator fica parado).");
            if (f.Rosto && t.Quadros.All(x => x.Feicoes == null)) avisos.Add($"{q}: a tomada não tem o rosto.");
            if (f.Maos && t.Quadros.All(x => x.MaoEsquerda == null && x.MaoDireita == null)) avisos.Add($"{q}: a tomada não tem as mãos.");
            if (f.Audio && t.AudioBytes == 0) avisos.Add($"{q}: a tomada não tem áudio.");
            if (f.ClipeNome.Length > 0 && (f.ClipeNome.Length > ClipeNomeMax || f.ClipeNome.Trim() != f.ClipeNome || f.ClipeNome.Any(ch => ch < ' ' || ch == '"' || ch == '\\')))
                erros.Add($"{q}: o nome do clipe vai sem aspas nem barras, sem espaço nas pontas, até {ClipeNomeMax} letras.");
            if (f.SoClipe && !f.Corpo) erros.Add($"{q}: o clipe do personagem precisa da pista do corpo.");
            if (f.Camera == CameraFilme.Celular && !f.SoClipe)
            {
                // 31/10 (DT-334): com os pontos na imagem e a lente, a distância sai da tomada
                if (!(f.DistanciaM > 0) && !(f.AtorAnda && Filme3dAssar.MedeOQuadril(t)))
                    erros.Add($"{q}: a câmera pelo celular precisa da distância do celular ao ator no começo (metros, medida na hora de filmar): esta tomada não tem os pontos na imagem com a lente (o app antigo ou sem o ARCore).");
                if (t.ModoCamera != Psmov3d.CameraArCore || t.Quadros.All(x => x.Camera == null)) avisos.Add($"{q}: a tomada não tem a trajetória do ARCore: a câmera fica parada onde o celular estava.");
            }
            if (f.Camera == CameraFilme.Fixa)
            {
                float[] c = f.CameraFixa;
                if (c.Length != 6 || c.Any(x => !float.IsFinite(x))) erros.Add($"{q}: a câmera fixa precisa de 6 números (a posição e o alvo).");
                else if (Math.Abs(c[0] - c[3]) + Math.Abs(c[1] - c[4]) + Math.Abs(c[2] - c[5]) < 1e-3f) erros.Add($"{q}: a câmera fixa está no mesmo ponto do alvo.");
            }
            if (f.Respiracao is < 0 or > 1) erros.Add($"{q}: o peso da respiração vai de 0 a 1.");
            if (f.Flashes.Count > FlashesMax) erros.Add($"{q}: tem {f.Flashes.Count} flashes; o máximo é {FlashesMax} (a cena do PS1 leva 8 fades, e um é a entrada).");
            double corte = Math.Min(fim, t.Segundos) - f.Inicio;
            foreach (FlashFilme fl in f.Flashes)
            {
                if (!(fl.Segundos > 0) || fl.Segundos > FlashSegundosMax) erros.Add($"{q}: o flash em {fl.T:0.##} s some em {fl.Segundos:0.##} s; vai de mais de 0 até {FlashSegundosMax:0} s.");
                if (!(fl.Forca > 0) || fl.Forca > 1) erros.Add($"{q}: a força do flash em {fl.T:0.##} s vai de mais de 0 até 1.");
                if (fl.T < 0 || fl.T > corte + 1e-6) erros.Add($"{q}: o flash em {fl.T:0.##} s fica fora do corte (0 a {corte:0.##} s).");
            }
            if (f.Suavizar && (!(f.SuavizarCorte > 0) || f.SuavizarCorte > 30 || !(f.SuavizarBeta >= 0) || f.SuavizarBeta > 100)) erros.Add($"{q}: o filtro 1€ vai com o corte de 0 a 30 Hz e o beta de 0 a 100.");
            if (f.VolumeNaFala is < 0 or > 100) erros.Add($"{q}: o volume na fala vai de 0 a 100.");
            if (t.TaxaAudio is not (48000 or 44100 or 32000 or 24000 or 22050 or 16000)) avisos.Add($"{q}: a taxa do áudio é {t.TaxaAudio} Hz (o relógio usa ela mesma).");
        }
        return (erros, avisos);
    }
}
