using System.Globalization;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;

namespace Ps1Engine.Cli;

/// <summary>
/// <c>ps1cli ps2 modelagem</c> (item 38, a aba 🧱 Modelagem 3D pela linha de comando):
/// <list type="bullet">
/// <item><c>osm &lt;recorte.osm&gt; [projeto] [--nome N]</c>: os prédios e as ruas do OpenStreetMap como um objeto;</item>
/// <item><c>planta &lt;imagem&gt; [projeto] [--nome N] [--mpp M] [--altura A] [--sem-piso]</c>: a planta baixa → paredes;</item>
/// <item><c>relevo &lt;geotiff&gt; [projeto]</c>: o relevo como o terreno do projeto;</item>
/// <item><c>reduzir &lt;asset&gt; [projeto] --faces F</c>: a redução quádrica do objeto assets/ia/&lt;asset&gt;;</item>
/// <item><c>uv &lt;asset&gt; [projeto] [--detalhe D] [--lado L]</c>: abre em UV e pinta a textura (item 49g);</item>
/// <item><c>procedural &lt;receita.json ou exemplo&gt; [projeto] [--nome N]</c>: a modelagem procedural (as formas por
/// distância, <see cref="Procedural"/>); o exemplo pelo nome ("Barril", "Arco de pedra"...);</item>
/// <item><c>nuvem &lt;pontos.ply|.xyz&gt; [projeto] [--nome N] [--celulas C]</c>: a nuvem de pontos vira malha;</item>
/// <item><c>retarget &lt;alvo.glb&gt; &lt;fonte.bvh|.glb|.gltf|.fbx&gt; [--clipe C] [--nome NOVO] [--saida x.glb] [--mapa alvo=fonte,...]</c>:
/// passa as animações de outro esqueleto para o personagem (<see cref="Retarget"/>; sem <c>--saida</c>, grava no próprio alvo);</item>
/// <item><c>animar &lt;personagem.glb&gt; &lt;clipe&gt; [--quadros N] [--uma-vez] --chave osso@quadro=x,y,z ...</c>: o clipe feito à
/// mão por chaves (PA2, a linha do tempo da aba 🎞 Animação).</item>
/// </list>
/// </summary>
public static partial class Program
{
    private static int ExecuteModelagemPs2(string[] args, string root)
    {
        string acao = args.FirstOrDefault()?.ToLowerInvariant() ?? "";
        string[] rest = args.Skip(1).ToArray();
        if (acao == "retarget") return RetargetCli(rest);
        if (acao == "animar") return AnimarCli(rest);
        string? Opt(string n)
        {
            int i = Array.FindIndex(rest, a => a.Equals(n, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < rest.Length ? rest[i + 1] : null;
        }
        float Num(string n, float padrao) => float.TryParse(Opt(n), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : padrao;
        var livres = rest.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !rest[i - 1].StartsWith("--", StringComparison.Ordinal) || rest[i - 1] == "--sem-piso")).ToList();
        if (livres.Count == 0 || acao is not ("osm" or "planta" or "relevo" or "reduzir" or "uv" or "procedural" or "nuvem"))
        {
            Console.Error.WriteLine("Uso: ps1cli ps2 modelagem osm|planta|relevo|reduzir|uv|procedural|nuvem <arquivo ou asset> [projeto] [--nome N] [--mpp M] [--altura A] [--sem-piso] [--faces F] [--detalhe D] [--lado L] [--celulas C]");
            Console.Error.WriteLine("     ps1cli ps2 modelagem retarget <alvo.glb> <fonte.bvh|.glb|.gltf|.fbx> [--clipe C] [--nome NOVO] [--saida x.glb] [--mapa alvo=fonte,...]");
            Console.Error.WriteLine("     exemplos da procedural: " + string.Join(", ", Procedural.Exemplos.Keys));
            return 2;
        }
        string projeto = Path.GetFullPath(livres.Count > 1 ? livres[1] : Path.Combine(root, "projects_ps2", "MeuJogoPS2"));
        var vm = new ModelagemCli(projeto, Opt("--nome") ?? Path.GetFileNameWithoutExtension(livres[0]));
        try
        {
            string r = acao switch
            {
                "osm" => vm.Osm(livres[0]),
                "planta" => vm.Planta(livres[0], Num("--mpp", 0.05f), Num("--altura", 2.6f), !rest.Contains("--sem-piso")),
                "relevo" => vm.Relevo(livres[0]),
                "uv" => vm.Uv(livres[0], Num("--detalhe", 0.35f), (int)Num("--lado", 128)),
                "procedural" => vm.Procedural(livres[0]),
                "nuvem" => vm.Nuvem(livres[0], (int)Num("--celulas", 64)),
                _ => vm.Reduzir(livres[0], (int)Num("--faces", Ps2Modelagem.LimiteFaces)),
            };
            Console.WriteLine($"[PS2 MODELAGEM OK] {r}");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or System.Xml.XmlException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }

    /// <summary>O <c>ps1cli ps2 modelagem retarget</c>: as animações de outro esqueleto no .glb do personagem.</summary>
    private static int RetargetCli(string[] rest)
    {
        string? Opt(string n)
        {
            int i = Array.FindIndex(rest, a => a.Equals(n, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < rest.Length ? rest[i + 1] : null;
        }
        var livres = rest.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !rest[i - 1].StartsWith("--", StringComparison.Ordinal))).ToList();
        if (livres.Count < 2)
        {
            Console.Error.WriteLine("Uso: ps1cli ps2 modelagem retarget <alvo.glb> <fonte.bvh|.glb|.gltf|.fbx> [--clipe C] [--nome NOVO] [--saida x.glb] [--mapa alvo=fonte,...]");
            return 2;
        }
        try
        {
            Dictionary<string, string>? mapa = Opt("--mapa") is { } m
                ? m.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => x.Split('=', 2))
                    .ToDictionary(x => x[0].Trim(), x => x.Length > 1 ? x[1].Trim() : throw new ArgumentException($"o par \"{x[0]}\" do --mapa não tem o osso da fonte (alvo=fonte)"))
                : null;
            string alvo = Path.GetFullPath(livres[0]);
            RetargetResultado r = Retarget.Arquivo(alvo, Path.GetFullPath(livres[1]), Path.GetFullPath(Opt("--saida") ?? alvo),
                Opt("--clipe") is { } c ? [c] : null, Opt("--nome"), mapa);
            Console.WriteLine("  pares: " + string.Join(", ", r.Mapa.Select(kv => $"{kv.Key}←{kv.Value}")));
            foreach (string a in r.Avisos) Console.WriteLine("  ! " + a);
            Console.WriteLine($"[PS2 RETARGET OK] {string.Join(", ", r.Clipes.Select(x => $"\"{x.Nome}\" ({x.R.Length} quadros{(x.Laco ? ", repete" : "")})"))} em {Opt("--saida") ?? livres[0]}");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }

    /// <summary>
    /// PA2: <c>animar &lt;personagem.glb&gt; &lt;clipe&gt; [--quadros N] [--uma-vez] --chave osso@quadro=x,y,z ...</c>: o clipe
    /// feito à mão pela linha do tempo da aba 🎞 Animação (<see cref="LinhaDoTempoPs2"/>), com o giro em graus nos eixos do
    /// osso desde o repouso; o clipe do mesmo nome é trocado por inteiro.
    /// </summary>
    private static int AnimarCli(string[] rest)
    {
        var chaves = new List<string>();
        var livres = new List<string>();
        int quadros = 30;
        bool laco = true;
        for (int i = 0; i < rest.Length; i++)
        {
            if (rest[i] == "--chave" && i + 1 < rest.Length) chaves.Add(rest[++i]);
            else if (rest[i] == "--quadros" && i + 1 < rest.Length) quadros = int.Parse(rest[++i], CultureInfo.InvariantCulture);
            else if (rest[i] == "--uma-vez") laco = false;
            else livres.Add(rest[i]);
        }
        if (livres.Count < 2 || chaves.Count == 0)
        {
            Console.Error.WriteLine("Uso: ps1cli ps2 modelagem animar <personagem.glb> <clipe> [--quadros N] [--uma-vez] --chave osso@quadro=x,y,z [--chave ...]");
            return 2;
        }
        try
        {
            LinhaDoTempoPs2 l = LinhaDoTempoPs2.Abrir(Path.GetFullPath(livres[0]));
            l.Clipes.RemoveAll(c => c.Nome == livres[1]);
            int ci = l.NovoClipe(livres[1], quadros, laco);
            foreach (string ch in chaves)
            {
                string[] a = ch.Split('=', 2);
                string[] oq = a[0].Split('@', 2);
                if (a.Length < 2 || oq.Length < 2) throw new ArgumentException($"a chave \"{ch}\" não está no formato osso@quadro=x,y,z");
                int no = l.No(oq[0]);
                if (no < 0) throw new ArgumentException($"o osso \"{oq[0]}\" não existe ({string.Join(", ", l.Esqueleto.Nomes)})");
                float[] g = [.. a[1].Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture))];
                if (g.Length != 3) throw new ArgumentException($"a chave \"{ch}\" precisa dos 3 giros x,y,z");
                l.PorChave(ci, no, int.Parse(oq[1], CultureInfo.InvariantCulture), l.DeGraus(no, new System.Numerics.Vector3(g[0], g[1], g[2])), l.Esqueleto.T[no]);
            }
            l.Salvar();
            Console.WriteLine($"[PS2 ANIMAR OK] \"{livres[1]}\" ({quadros} quadros{(laco ? ", repete" : "")}, {chaves.Count} chaves) em {livres[0]}");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or FormatException or System.Text.Json.JsonException or KeyNotFoundException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }

    private sealed class ModelagemCli(string projeto, string nome)
    {
        public string Procedural(string receita)
        {
            Ps1Engine.Core.Ps2.Modelagem.ReceitaSdf r = Core.Ps2.Modelagem.Procedural.Exemplos.TryGetValue(receita, out var ex) ? ex
                : Core.Ps2.Modelagem.Procedural.LerReceita(File.ReadAllText(receita));
            Core.Scene.SceneMesh m = Core.Ps2.Modelagem.Procedural.Malha(r, nome);
            var a = Ps2Modelagem.CriarAsset(projeto, nome, m, new OrigemAsset { Fonte = "procedural: " + Path.GetFileName(receita), Licenca = "do autor do jogo", Arquivo = Path.GetFileName(receita) });
            File.WriteAllText(Path.Combine(a.Pasta, "receita.json"), Core.Ps2.Modelagem.Procedural.Gravar(r));
            return $"{r.Pecas.Count} peça(s), {m.Triangles.Count} triângulos → {a.Triangulos} em {a.Pasta}: {a.Memoria}";
        }

        public string Nuvem(string arquivo, int celulas)
        {
            Core.Ps2.Modelagem.Procedural.Nuvem n = Core.Ps2.Modelagem.Procedural.LerNuvem(arquivo);
            Core.Scene.SceneMesh m = Core.Ps2.Modelagem.Procedural.MalhaDaNuvem(n, celulas, nome);
            var a = Ps2Modelagem.CriarAsset(projeto, nome, m, new OrigemAsset { Fonte = "nuvem de pontos: " + Path.GetFileName(arquivo), Licenca = "a do arquivo de pontos", Arquivo = Path.GetFileName(arquivo) });
            return $"{n.Pos.Length} pontos{(n.Normais != null ? " com normais" : "")}, {m.Triangles.Count} triângulos → {a.Triangulos} em {a.Pasta}: {a.Memoria}";
        }

        public string Osm(string arquivo)
        {
            var (predios, ruas) = Core.Ps2.Modelagem.Osm.Ler(File.ReadAllText(arquivo));
            if (predios.Count == 0 && ruas.Count == 0) throw new InvalidDataException("o recorte não tem prédios nem ruas");
            var r = Ps2Modelagem.CriarAsset(projeto, nome, Core.Ps2.Modelagem.Osm.Malha(predios, ruas, nome),
                new OrigemAsset { Fonte = "OpenStreetMap: " + Path.GetFileName(arquivo), Licenca = "ODbL 1.0", Atribuicao = Core.Ps2.Modelagem.Osm.Atribuicao, Arquivo = Path.GetFileName(arquivo) });
            return $"{predios.Count} prédios e {ruas.Count} ruas em {r.Pasta}: {r.Memoria}";
        }

        public string Planta(string imagem, float mpp, float altura, bool piso)
        {
            using SkiaSharp.SKBitmap img = SkiaSharp.SKBitmap.Decode(imagem) ?? throw new InvalidDataException("a imagem não abre");
            List<Parede> p = Core.Ps2.Modelagem.Planta.Paredes(img, mpp);
            if (p.Count == 0) throw new InvalidDataException("nenhuma parede (escuras num fundo claro)");
            var r = Ps2Modelagem.CriarAsset(projeto, nome, Core.Ps2.Modelagem.Planta.Malha(p, altura, piso, nome),
                new OrigemAsset { Fonte = "planta baixa: " + Path.GetFileName(imagem), Licenca = "do autor do jogo", Arquivo = Path.GetFileName(imagem) });
            Ps2Colisao.Salvar(r.Pasta, Core.Ps2.Modelagem.Planta.Caixas(p, altura)); // cada parede colide sozinha no PS2 (DT-112)
            return $"{p.Count} paredes em {r.Pasta}: {r.Memoria}";
        }

        public string Relevo(string tif)
        {
            Relevo rel = GeoTiff.Ler(File.ReadAllBytes(tif));
            var (png, tamanho, altura) = GeoTiff.MapaDeAltura(rel);
            string dir = Path.Combine(projeto, "assets", "terreno");
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "altura.png"), png);
            Ps2ProjetoInfo info = Ps2Projeto.Info(projeto) ?? new Ps2ProjetoInfo();
            info.TerrenoTamanho = MathF.Max(1f, tamanho);
            info.TerrenoAltura = MathF.Max(0.1f, altura);
            Ps2Projeto.Salvar(projeto, info);
            return $"terreno de {rel.Largura}x{rel.Altura} pontos, {tamanho:0} m de lado e {altura:0.0} m de altura em assets/terreno/altura.png";
        }

        public string Uv(string asset, float detalhe, int lado)
        {
            AtlasResultado r = Ps2Modelagem.UvEPintar(projeto, asset, detalhe, lado);
            return $"{asset}: {r.Ilhas} ilhas numa textura de {r.Lado}x{r.Lado} ({r.Aproveitamento:P0} usada), o detalhe do material em {detalhe:0.00}";
        }

        public string Reduzir(string asset, int faces)
        {
            string dir = Path.Combine(Core.Producao.IaOrquestrador.PastaIa(projeto), asset);
            Core.Producao.IaObjeto o = Core.Producao.IaObjeto.Load(dir);
            if (o.Malha != Ps2Importar.ArquivoModelo && !o.Malha.EndsWith(".obj", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("só objetos com malha (o personagem tem o próprio caminho)");
            Core.Scene.SceneMesh m = o.Malha == Ps2Importar.ArquivoModelo
                ? Core.Scene.SceneFile.Load(Path.Combine(dir, o.Malha))[0].Mesh
                : Core.Producao.IaOrquestrador.LerMalhaDoObjeto(Path.Combine(dir, o.Malha), o);
            Core.Scene.SceneMesh r = Otimizacao.Reduzir(m, Math.Max(4, faces));
            Core.Scene.SceneFile.SaveObjects([new Core.Scene.SceneObject { Name = o.Nome, Mesh = r }], Path.Combine(dir, Ps2Importar.ArquivoModelo));
            o.Malha = Ps2Importar.ArquivoModelo;
            o.Faces = r.Triangles.Count;
            o.Save(dir);
            return $"{o.Nome}: de {m.Triangles.Count} para {r.Triangles.Count} triângulos ({Otimizacao.Memoria(r)})";
        }
    }
}
