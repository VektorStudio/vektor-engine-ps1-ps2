using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// A aba 🧱 Modelagem 3D da janela do PS2 (item 38): o mapa e a cidade (o OpenStreetMap, o relevo GeoTIFF e o print do
/// mapa), a planta baixa → 3D, a modelagem procedural e a nuvem de pontos (<see cref="Procedural"/>), as animações de
/// outro esqueleto no personagem (<see cref="Retarget"/>), a otimização para o PS2 (a redução quádrica, a memória e os
/// LODs que o lod.c faz) e editar fora (Blender ou MeshLab instalados). Toda saída vira um asset de <c>assets/ia</c> com a
/// origem e a licença.
/// </summary>
public sealed partial class Ps2ModelagemViewModel : ObservableObject
{
    private static readonly System.Text.Json.JsonSerializerOptions JsonOrigem = new() { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase, WriteIndented = true };

    public string Pasta { get; }

    public ObservableCollection<string> Assets { get; } = [];

    /// <summary>As fontes do relevo, com a atribuição que cada licença pede.</summary>
    public static IReadOnlyList<string> FontesRelevo { get; } = ["Copernicus DEM GLO-30", "SRTM (NASA/USGS)", "Outro (dados meus)"];

    [ObservableProperty] private int _assetIndex = -1;
    [ObservableProperty] private string _memoriaInfo = "";
    [ObservableProperty] private double _facesAlvo = 1500;
    [ObservableProperty] private string _nome = "cidade";
    [ObservableProperty] private int _fonteRelevoIndex;
    [ObservableProperty] private double _metrosPorPixel = 0.05;
    [ObservableProperty] private double _alturaParede = 2.6;
    [ObservableProperty] private bool _piso = true;
    [ObservableProperty] private string _status = "";

    /// <summary>Os exemplos da receita procedural (o 1º item é "a receita do quadro", a que a pessoa escreveu).</summary>
    public static IReadOnlyList<string> ExemplosProcedural { get; } = [.. Procedural.Exemplos.Keys];
    [ObservableProperty] private int _exemploIndex;
    [ObservableProperty] private string _receita = Procedural.Gravar(Procedural.Exemplos.Values.First());
    [ObservableProperty] private double _celulas = 48;

    /// <summary>Os personagens com esqueleto do projeto (o caminho do .glb, relativo ao projeto) que recebem animações.</summary>
    public ObservableCollection<string> Personagens { get; } = [];
    [ObservableProperty] private int _personagemIndex = -1;
    [ObservableProperty] private string _nomeClipe = "";

    public string Indisponiveis { get; } =
        "Indisponível nesta aba (com o motivo): o rigging automático do mesh2motion é um app web externo (as animações CC0 dele " +
        "entram pelo 🦴 Passar animação, como .glb); o Google Maps/Earth está bloqueado pelos termos de uso (proíbem extrair e guardar). " +
        "A imagem → 3D e o rigging automático dos personagens já existem na aba 🤖 Produção IA (o TripoSR e o esqueleto ajustado à malha). " +
        "A modelagem procedural e o retargeting são código próprio do Studio (no lugar do build123d, do sdf, do pyntcloud e do soma-retargeter, " +
        "que pediriam pacotes Python novos).";

    public Ps2ModelagemViewModel(string pasta)
    {
        Pasta = Path.GetFullPath(pasta);
        AtualizarAssets();
        AtualizarPersonagens();
        IniciarCatalogoELowPoly();
    }

    partial void OnExemploIndexChanged(int value)
    {
        if (value >= 0 && value < ExemplosProcedural.Count) Receita = Procedural.Gravar(Procedural.Exemplos[ExemplosProcedural[value]]);
    }

    // MJ8b (28/11/2026): os moldes do kit de fase. A "largura" é a da casa ou o comprimento da rua e da cerca; a "medida" é
    // o fundo da casa, a pista da rua ou a altura do poste e da cerca.
    public static IReadOnlyList<string> MoldesTipos { get; } = ["Casa", "Rua", "Poste", "Cerca"];
    [ObservableProperty] private int _moldeIndex;
    [ObservableProperty] private double _moldeLargura = 6, _moldeMedida = 5, _moldeAndares = 1;
    [ObservableProperty] private bool _moldeDuasAguas = true;

    public static IReadOnlyList<string> OpcoesOrganicas { get; } = ["Base Humana Orgânica (16 peças)", "Base Criatura / Monstro Orgânico", .. BlocosOrganicos.Nomes];
    [ObservableProperty] private int _organicoIndex;
    [ObservableProperty] private bool _organicoSuavizar = true;

    /// <summary>O molde escolhido vira um objeto do projeto (MJ8b).</summary>
    [RelayCommand]
    public void CriarMolde()
    {
        try
        {
            float l = (float)MoldeLargura, md = (float)MoldeMedida;
            var (tipo, m, par) = MoldeIndex switch
            {
                1 => ("rua", Moldes.Rua(l, md), $"{l:0.#} m, pista de {md:0.#} m"),
                2 => ("poste", Moldes.Poste(md), $"{md:0.#} m"),
                3 => ("cerca", Moldes.Cerca(l, md), $"{l:0.#} x {md:0.#} m"),
                _ => ("casa", Moldes.Casa(l, md, (int)MoldeAndares, MoldeDuasAguas), $"{l:0.#} x {md:0.#} m, {(int)MoldeAndares} andar(es), {(MoldeDuasAguas ? "duas águas" : "telhado plano")}"),
            };
            var (pasta, nome) = Moldes.Criar(Pasta, tipo, m, par);
            AtualizarAssets();
            AssetIndex = Assets.IndexOf(Path.GetFileName(pasta));
            Status = $"✔ {nome} ({par}): {m.Triangles.Count} triângulos em assets/ia/{Path.GetFileName(pasta)}. Ponha na sala pela 🏠 Cena.";
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IOException or UnauthorizedAccessException)
        {
            Status = "✖ O molde não saiu: " + e.Message;
        }
    }

    /// <summary>Gera uma base humana/criatura orgânica articulada ou peça orgânica suave em <c>assets/ia</c>.</summary>
    [RelayCommand]
    public void CriarOrganico()
    {
        try
        {
            string baseNome = string.IsNullOrWhiteSpace(Nome) || Nome == "cidade" ? "organico" : Nome.Trim();
            SceneMesh m = MontarMalhaOrganica(OrganicoIndex, baseNome, OrganicoSuavizar);
            var a = Ps2Modelagem.CriarAsset(Pasta, baseNome, m, new OrigemAsset { Fonte = "blocos orgânicos do Studio", Licenca = "do autor do jogo" });
            Criado($"{OpcoesOrganicas[Math.Clamp(OrganicoIndex, 0, OpcoesOrganicas.Count - 1)]} ({m.Triangles.Count} tris)", a);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
        {
            Status = "✖ O modelo orgânico não saiu: " + e.Message;
        }
    }

    public static SceneMesh MontarMalhaOrganica(int opcaoIndex, string nome, bool suavizar)
    {
        SceneMesh m;
        if (opcaoIndex is 0 or 1)
        {
            List<SceneObject> pecas = opcaoIndex == 0
                ? BlocosOrganicos.BaseHumanaOrganica(System.Numerics.Vector3.Zero)
                : BlocosOrganicos.BaseCriaturaOrganica(System.Numerics.Vector3.Zero);
            var porId = pecas.ToDictionary(o => o.Id);
            System.Numerics.Vector3 MundoPos(SceneObject o)
            {
                System.Numerics.Vector3 p = o.Position;
                Guid? cur = o.ParentId;
                while (cur is { } pid && porId.TryGetValue(pid, out SceneObject? pai))
                {
                    p += pai.Position;
                    cur = pai.ParentId;
                }
                return p;
            }
            m = new SceneMesh { Name = nome };
            foreach (SceneObject o in pecas)
            {
                if (o.Mesh == null) continue;
                int v0 = m.Positions.Count;
                System.Numerics.Vector3 off = MundoPos(o);
                foreach (System.Numerics.Vector3 v in o.Mesh.Positions) m.Positions.Add(v + off);
                foreach (MeshTriangle t in o.Mesh.Triangles) m.Triangles.Add(new MeshTriangle(v0 + t.I0, v0 + t.I1, v0 + t.I2, t.R, t.G, t.B) { Cores = t.Cores });
            }
        }
        else
        {
            string peca = BlocosOrganicos.Nomes[Math.Clamp(opcaoIndex - 2, 0, BlocosOrganicos.Nomes.Length - 1)];
            m = BlocosOrganicos.Criar(peca);
            m.Name = nome;
        }
        if (suavizar) ModelagemOrganica.Suavizar(m, new MeshEditState(), 0.38f, 1);
        return m;
    }

    /// <summary>A receita do quadro (o JSON) vira um objeto do projeto, com a receita guardada ao lado (receita.json).</summary>
    [RelayCommand]
    public void CriarProcedural()
    {
        try
        {
            ReceitaSdf r = Procedural.LerReceita(Receita);
            r.Celulas = (int)Math.Clamp(Celulas, Procedural.MinCelulas, Procedural.MaxCelulas);
            SceneMesh m = Procedural.Malha(r, Nome);
            var a = Ps2Modelagem.CriarAsset(Pasta, Nome, m, new OrigemAsset { Fonte = "procedural (receita do Studio)", Licenca = "do autor do jogo", Arquivo = "receita.json" });
            File.WriteAllText(Path.Combine(a.Pasta, "receita.json"), Procedural.Gravar(r));
            Criado($"{r.Pecas.Count} peça(s) da receita ({m.Triangles.Count} triângulos antes da redução)", a);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            Status = "✖ A receita não virou 3D: " + e.Message;
        }
    }

    /// <summary>Uma nuvem de pontos (.ply ou .xyz) vira um objeto do projeto.</summary>
    public void ImportarNuvem(string arquivo)
    {
        try
        {
            Procedural.Nuvem n = Procedural.LerNuvem(arquivo);
            SceneMesh m = Procedural.MalhaDaNuvem(n, (int)Math.Clamp(Celulas, Procedural.MinCelulas, Procedural.MaxCelulas), Nome);
            var a = Ps2Modelagem.CriarAsset(Pasta, Nome, m, new OrigemAsset { Fonte = "nuvem de pontos: " + Path.GetFileName(arquivo), Licenca = "a do arquivo de pontos", Arquivo = Path.GetFileName(arquivo) });
            Criado($"{n.Pos.Length} pontos{(n.Normais != null ? " (com as normais do arquivo)" : " (normais estimadas)")}", a);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or FormatException or UnauthorizedAccessException)
        {
            Status = "✖ A nuvem não virou 3D: " + e.Message;
        }
    }

    /// <summary>Os .glb com esqueleto do projeto: o jogador, os atores do atores.json e os personagens da Produção IA.</summary>
    [RelayCommand]
    public void AtualizarPersonagens()
    {
        var l = new SortedSet<string>(StringComparer.Ordinal);
        string jog = Path.Combine(Pasta, Ps2Personagem.PastaPersonagem);
        if (Directory.Exists(jog))
            foreach (string f in Directory.GetFiles(jog, "*.glb")) l.Add(Path.GetRelativePath(Pasta, f).Replace('\\', '/'));
        try
        {
            foreach (AtorDef a in Ps2Atores.Ler(Pasta))
                if (a.Fonte.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(Pasta, a.Fonte))) l.Add(a.Fonte.Replace('\\', '/'));
        }
        catch (System.Text.Json.JsonException)
        {
            // o atores.json quebrado não esconde os outros
        }
        string ia = IaOrquestrador.PastaIa(Pasta);
        if (Directory.Exists(ia))
            foreach (string d in Directory.GetDirectories(ia))
                foreach (string f in new[] { IaHumano.ArquivoGlb, IaHumano.ArquivoGlbAtor }.Select(x => Path.Combine(d, x)).Where(File.Exists))
                    l.Add(Path.GetRelativePath(Pasta, f).Replace('\\', '/'));
        Personagens.Clear();
        foreach (string x in l) Personagens.Add(x);
        if (Personagens.Count > 0 && (PersonagemIndex < 0 || PersonagemIndex >= Personagens.Count)) PersonagemIndex = 0;
    }

    /// <summary>
    /// Passa as animações de <paramref name="fonte"/> (.bvh, .glb, .gltf ou .fbx de outro esqueleto) para o personagem
    /// escolhido, gravando no .glb dele (uma cópia do antes fica ao lado, <c>.glb.antes_retarget</c>, só na 1ª vez).
    /// </summary>
    public void PassarAnimacao(string fonte)
    {
        if (PersonagemIndex < 0 || PersonagemIndex >= Personagens.Count)
        {
            Status = "✖ Escolha o personagem que recebe a animação (🔄 para atualizar a lista).";
            return;
        }
        string alvo = Path.Combine(Pasta, Personagens[PersonagemIndex]);
        try
        {
            string antes = alvo + ".antes_retarget";
            if (!File.Exists(antes)) File.Copy(alvo, antes);
            RetargetResultado r = Retarget.Arquivo(alvo, fonte, alvo, null, NomeClipe.Trim().Length > 0 ? NomeClipe.Trim() : null);
            Status = $"✔ {string.Join(", ", r.Clipes.Select(c => $"\"{c.Nome}\" ({c.R.Length} quadros)"))} em {Personagens[PersonagemIndex]}. " +
                     $"Pares: {string.Join(", ", r.Mapa.Select(kv => $"{kv.Key}←{kv.Value}"))}." + (r.Avisos.Count > 0 ? " " + string.Join(" ", r.Avisos.Select(a => "⚠ " + a + ".")) : "") +
                     " O jogo escolhe o clipe pelo nome do papel (parado, andar, correr, pular, atacar, ser atingido, morrer): dê esse nome para trocar o clipe dele.";
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException or KeyNotFoundException or ArgumentException)
        {
            Status = "✖ A animação não passou: " + e.Message;
        }
    }

    /// <summary>(05/11/2026) A duração do movimento pela webcam (o índice em WebcamOpcoes.DuracoesMovimento).</summary>
    [ObservableProperty] private int _webcamDuracaoIndex = 1;

    /// <summary>(05/11/2026) O temporizador antes de gravar pela webcam (o índice em WebcamOpcoes.Temporizadores).</summary>
    [ObservableProperty] private int _webcamTemporizadorIndex;

    /// <summary>Quem roda o Python da webcam (os testes trocam).</summary>
    public IIaExecutor Executor { get; set; } = new IaExecutorProcesso();

    /// <summary>
    /// (05/11/2026) O movimento pela webcam do PC: a prévia, a contagem falada e a gravação num .bvh
    /// (<c>assets/captura_webcam/</c> do projeto), que vai para o personagem escolhido pelo <see cref="PassarAnimacao"/>.
    /// </summary>
    [RelayCommand]
    public async Task GravarWebcamAnimacao()
    {
        if (Program.ModoLite) { Status = "Captura por MediaPipe indisponível na Lite. Importe um clipe de animação (.bvh, .glb ou .fbx)."; return; }
        if (Personagens.Count == 0) AtualizarPersonagens();
        if (PersonagemIndex < 0 || PersonagemIndex >= Personagens.Count)
        {
            Status = "✖ Escolha o personagem que recebe a animação (🔄 para atualizar a lista).";
            return;
        }
        string? repo = Ps1Engine.Core.Ps2.Captura.WebcamOpcoes.Repo(Pasta);
        if (repo == null)
        {
            Status = "✖ Não achei o tools/captura_webcam do projeto.";
            return;
        }
        var w = new Ps1Engine.Core.Ps2.Captura.WebcamMovimento(repo, Executor)
        {
            Segundos = Ps1Engine.Core.Ps2.Captura.WebcamOpcoes.DuracoesMovimento[Math.Clamp(WebcamDuracaoIndex, 0, 4)],
            Temporizador = Ps1Engine.Core.Ps2.Captura.WebcamOpcoes.Temporizadores[Math.Clamp(WebcamTemporizadorIndex, 0, 3)],
        };
        string nome = NomeClipe.Trim().Length > 0 ? NomeClipe.Trim() : "webcam_" + DateTime.Now.ToString("HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        string saida = Path.Combine(Pasta, "assets", "captura_webcam", nome + ".bvh");
        Status = $"🎥 A prévia da webcam abre agora: fique de corpo inteiro; depois da contagem de {w.Temporizador} s, grava {w.Segundos} s (Esc para).";
        bool ok;
        string msg;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(saida)!);
            (ok, msg) = await w.GravarAsync(saida);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            (ok, msg) = (false, e.Message); // 07/11 (C5): antes o erro escapava do comando sem aviso
        }
        if (!ok)
        {
            Status = "✖ Webcam: " + msg;
            return;
        }
        PassarAnimacao(saida);
    }

    [RelayCommand]
    public void AtualizarAssets()
    {
        Assets.Clear();
        string ia = IaOrquestrador.PastaIa(Pasta);
        if (Directory.Exists(ia))
            foreach (string d in Directory.GetDirectories(ia).Order(StringComparer.Ordinal)) Assets.Add(Path.GetFileName(d));
        if (Assets.Count > 0 && AssetIndex < 0) AssetIndex = 0;
    }

    partial void OnAssetIndexChanged(int value) => MostrarMemoria();

    private (string Dir, IaObjeto O)? Escolhido()
    {
        if (AssetIndex < 0 || AssetIndex >= Assets.Count) return null;
        string dir = Path.Combine(IaOrquestrador.PastaIa(Pasta), Assets[AssetIndex]);
        try
        {
            return IaObjeto.Load(dir) is { } o ? (dir, o) : null;
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>A malha do asset no sistema do Studio (Y para baixo), para reduzir e para editar fora.</summary>
    private static SceneMesh? Malha(string dir, IaObjeto o)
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

    private void MostrarMemoria()
    {
        if (Escolhido() is not { } e || Malha(e.Dir, e.O) is not { } m)
        {
            MemoriaInfo = "Escolha um objeto (o personagem tem o próprio caminho e não entra aqui).";
            return;
        }
        int lado = 0;
        if (e.O.Textura.Length > 0 && File.Exists(Path.Combine(e.Dir, e.O.Textura)))
        {
            using var b = SkiaSharp.SKBitmap.Decode(Path.Combine(e.Dir, e.O.Textura));
            if (b != null) lado = Math.Max(b.Width, b.Height);
        }
        var lods = Otimizacao.Lods(m);
        MemoriaInfo = $"{Otimizacao.Memoria(m, lado)}. O lod.c do jogo faz os níveis mais simples sozinho ao carregar; uma redução quádrica " +
                      $"daria {string.Join(", ", lods.Select(l => l.Triangles.Count))} triângulos. O limite de um objeto no PS2 é {Ps2Modelagem.LimiteFaces}.";
    }

    /// <summary>Reduz o asset escolhido até as faces pedidas (a métrica quádrica, a borda presa) e grava por cima.</summary>
    [RelayCommand]
    public void Reduzir()
    {
        if (Escolhido() is not { } e || Malha(e.Dir, e.O) is not { } m)
        {
            Status = "✖ Escolha um objeto com malha.";
            return;
        }
        int alvo = (int)Math.Max(4, FacesAlvo);
        SceneMesh r = Otimizacao.Reduzir(m, alvo);
        SceneFile.SaveObjects([new SceneObject { Name = e.O.Nome, Mesh = r }], Path.Combine(e.Dir, Ps2Importar.ArquivoModelo));
        e.O.Malha = Ps2Importar.ArquivoModelo;
        e.O.Faces = r.Triangles.Count;
        e.O.Save(e.Dir);
        Status = $"✔ {e.O.Nome}: de {m.Triangles.Count} para {r.Triangles.Count} triângulos.";
        MostrarMemoria();
    }

    private void Criado(string titulo, (string Pasta, int Triangulos, MemoriaModelo Memoria) r)
    {
        AtualizarAssets();
        AssetIndex = Assets.IndexOf(Path.GetFileName(r.Pasta));
        Status = $"✔ {titulo}: assets/ia/{Path.GetFileName(r.Pasta)} com {r.Memoria}. Ele já vai para o jogo no próximo build.";
    }

    public void ImportarOsm(string arquivo)
    {
        try
        {
            var (predios, ruas) = Osm.Ler(File.ReadAllText(arquivo));
            if (predios.Count == 0 && ruas.Count == 0)
            {
                Status = "✖ O recorte não tem prédios nem ruas.";
                return;
            }
            var r = Ps2Modelagem.CriarAsset(Pasta, Nome, Osm.Malha(predios, ruas, Nome),
                new OrigemAsset { Fonte = "OpenStreetMap: " + Path.GetFileName(arquivo), Licenca = "ODbL 1.0", Atribuicao = Osm.Atribuicao, Arquivo = Path.GetFileName(arquivo) });
            Criado($"{predios.Count} prédios e {ruas.Count} ruas do OpenStreetMap", r);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Xml.XmlException or UnauthorizedAccessException)
        {
            Status = "✖ O recorte não abriu: " + e.Message;
        }
    }

    public void ImportarPlanta(string arquivo)
    {
        try
        {
            using SkiaSharp.SKBitmap? img = SkiaSharp.SKBitmap.Decode(arquivo) ?? throw new InvalidDataException("a imagem não abre");
            List<Parede> p = Planta.Paredes(img, (float)Math.Max(0.001, MetrosPorPixel));
            if (p.Count == 0)
            {
                Status = "✖ Nenhuma parede (as paredes têm de ser escuras num fundo claro).";
                return;
            }
            float altura = (float)Math.Max(0.1, AlturaParede);
            var r = Ps2Modelagem.CriarAsset(Pasta, Nome, Planta.Malha(p, altura, Piso, Nome),
                new OrigemAsset { Fonte = "planta baixa: " + Path.GetFileName(arquivo), Licenca = "do autor do jogo", Arquivo = Path.GetFileName(arquivo) });
            Ps2Colisao.Salvar(r.Pasta, Planta.Caixas(p, altura)); // cada parede colide sozinha no PS2 (DT-112)
            Criado($"{p.Count} paredes da planta", r);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Status = "✖ A planta não virou 3D: " + e.Message;
        }
    }

    /// <summary>O relevo GeoTIFF vira o terreno do projeto (assets/terreno/altura.png e as medidas no ps2projeto.json).</summary>
    public void ImportarRelevo(string arquivo)
    {
        try
        {
            Relevo rel = GeoTiff.Ler(File.ReadAllBytes(arquivo));
            var (png, tamanho, altura) = GeoTiff.MapaDeAltura(rel);
            string dir = Path.Combine(Pasta, "assets", "terreno");
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "altura.png"), png);
            Ps2ProjetoInfo info = Ps2Projeto.Info(Pasta) ?? new Ps2ProjetoInfo();
            info.TerrenoTamanho = MathF.Max(1f, tamanho);
            info.TerrenoAltura = MathF.Max(0.1f, altura);
            Ps2Projeto.Salvar(Pasta, info);
            string atribuicao = FonteRelevoIndex switch
            {
                0 => "Contém dados do Copernicus DEM GLO-30 (© DLR e.V. 2010-2014 e © Airbus Defence and Space GmbH 2014-2018, Programa Copernicus da União Europeia e ESA)",
                1 => "Relevo SRTM: NASA/USGS (domínio público)",
                _ => "",
            };
            string ia = IaOrquestrador.PastaIa(Pasta);
            Directory.CreateDirectory(ia);
            File.WriteAllText(Path.Combine(ia, "terreno.origem.json"), System.Text.Json.JsonSerializer.Serialize(
                new OrigemAsset { Fonte = FontesRelevo[Math.Clamp(FonteRelevoIndex, 0, FontesRelevo.Count - 1)] + ": " + Path.GetFileName(arquivo), Licenca = FonteRelevoIndex == 1 ? "domínio público" : FonteRelevoIndex == 0 ? "licença do Copernicus DEM (uso comercial com a atribuição)" : "do autor", Atribuicao = atribuicao, Arquivo = Path.GetFileName(arquivo) },
                JsonOrigem));
            Status = $"✔ Terreno de {rel.Largura}x{rel.Altura} pontos: {tamanho:0} m de lado e {altura:0.0} m de altura (assets/terreno/altura.png).";
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            Status = "✖ O relevo não abriu: " + e.Message;
        }
    }

    /// <summary>Abre o openstreetmap.org no navegador (para exportar o .osm ou para o print do mapa).</summary>
    [RelayCommand]
    public void AbrirOsm()
    {
        try
        {
            Ps1Engine.Core.Common.SistemaOperacional.AbrirOuLancar("https://www.openstreetmap.org/");
            Status = "No site: \"Exportar\" (em cima) grava o .osm do recorte; ou use 📸 para guardar um print do mapa.";
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Status = "✖ O navegador não abriu: " + e.Message;
        }
    }

    /// <summary>Grava o asset escolhido em OBJ (editar.obj) e abre no Blender ou no MeshLab instalados.</summary>
    public void EditarFora(string programa)
    {
        if (Escolhido() is not { } e || Malha(e.Dir, e.O) is not { } m)
        {
            Status = "✖ Escolha um objeto com malha.";
            return;
        }
        string? exe = Ps2Modelagem.Programa(programa);
        if (exe == null)
        {
            Status = $"✖ O {programa} não está instalado neste computador (o Studio só abre o programa que você instalou).";
            return;
        }
        string obj = Path.Combine(e.Dir, "editar.obj");
        File.WriteAllText(obj, Obj(m));
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
        if (programa == "blender")
        {
            psi.ArgumentList.Add("--python-expr");
            psi.ArgumentList.Add($"import bpy; bpy.ops.object.select_all(action='SELECT'); bpy.ops.object.delete(); bpy.ops.wm.obj_import(filepath=r'{obj}')");
        }
        else psi.ArgumentList.Add(obj);
        Process.Start(psi);
        Status = $"Abrindo {Path.GetFileName(obj)} no {programa}. Grave por cima do mesmo arquivo (OBJ) e toque em ↩ Reimportar.";
    }

    /// <summary>Lê o editar.obj de volta (depois de editar fora) e grava como a malha do asset.</summary>
    [RelayCommand]
    public void Reimportar()
    {
        if (Escolhido() is not { } e)
        {
            Status = "Escolha na lista o objeto que vai ser importado de novo.";
            return;
        }
        string obj = Path.Combine(e.Dir, "editar.obj");
        if (!File.Exists(obj))
        {
            Status = "✖ Ainda não há o editar.obj: use Editar no Blender ou no MeshLab antes.";
            return;
        }
        SceneMesh m = IaOrquestrador.LerObj(obj, e.O.Nome);
        SceneFile.SaveObjects([new SceneObject { Name = e.O.Nome, Mesh = m }], Path.Combine(e.Dir, Ps2Importar.ArquivoModelo));
        e.O.Malha = Ps2Importar.ArquivoModelo;
        e.O.Faces = m.Triangles.Count;
        e.O.Save(e.Dir);
        Status = $"✔ {e.O.Nome} reimportado: {m.Triangles.Count} triângulos.";
        MostrarMemoria();
    }

    private static string Obj(SceneMesh m)
    {
        var sb = new System.Text.StringBuilder("# exportado pela Vektor Engine (Y para cima)\n");
        foreach (var p in m.Positions) sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"v {p.X} {-p.Y} {p.Z}\n");
        foreach (MeshTriangle t in m.Triangles) sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"f {t.I0 + 1} {t.I2 + 1} {t.I1 + 1}\n");
        return sb.ToString();
    }

    /// <summary>Grava o recorte do print do mapa (38h) como imagem do projeto, com a atribuição do OpenStreetMap.</summary>
    public string SalvarPrintMapa(byte[] png)
    {
        try
        {
            string dir = Path.Combine(Pasta, "assets", "mapas");
            Directory.CreateDirectory(dir);
            string nome = $"mapa_{DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture)}.png";
            File.WriteAllBytes(Path.Combine(dir, nome), png);
            string ia = IaOrquestrador.PastaIa(Pasta);
            Directory.CreateDirectory(ia);
            File.WriteAllText(Path.Combine(ia, Path.GetFileNameWithoutExtension(nome) + ".origem.json"), System.Text.Json.JsonSerializer.Serialize(
                new OrigemAsset { Fonte = "print do openstreetmap.org", Licenca = "ODbL 1.0 (os dados) e CC BY-SA 2.0 (os ladrilhos do mapa)", Atribuicao = Osm.Atribuicao, Arquivo = "assets/mapas/" + nome },
                JsonOrigem));
            Status = $"✔ O recorte do mapa foi para assets/mapas/{nome}, com o \"{Osm.Atribuicao}\" nos créditos.";
            return nome;
        }
        catch (IOException e)
        {
            Status = "✖ Não gravou o print do mapa: " + e.Message;
            return "";
        }
        catch (UnauthorizedAccessException e)
        {
            Status = "✖ Não gravou o print do mapa: " + e.Message;
            return "";
        }
        catch (System.Text.Json.JsonException e)
        {
            Status = "✖ Não gravou o print do mapa: " + e.Message;
            return "";
        }
    }
}
