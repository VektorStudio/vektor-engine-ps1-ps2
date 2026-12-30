using System.Numerics;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// A porta que recorta a parede no editor de cena do PS2 (item 52c, 2.4). O modelo da parede é de todas as salas que o
/// usam: o corte vira um modelo novo (<c>assets/ia/&lt;pasta&gt;_porta</c>, a malha cortada em
/// <c>modelo_importado.json</c> e o <c>colisao.json</c> com as caixas sem o vão), e só aquele objeto da sala passa a usar
/// o modelo novo. A porta da cena (<see cref="PortaCena"/>, o <c>ps2.porta</c>) é o vão. A grade das entidades (o campo.c)
/// sai das caixas no jogo, então acompanha sozinha.
/// </summary>
public static class Ps2PortaRecortada
{
    /// <summary>Quanto a porta passa da parede para cada lado (metros).</summary>
    public const float AlemDaParede = 0.3f;

    /// <summary>A malha de um modelo do projeto (eixos do Studio), como o editor de cena mostra; null = sem malha.</summary>
    public static SceneMesh? MalhaDoModelo(string projeto, string modelo, out string pasta)
    {
        pasta = "";
        string ia = IaOrquestrador.PastaIa(projeto);
        if (!Directory.Exists(ia)) return null;
        foreach (string dir in Directory.GetDirectories(ia).Order(StringComparer.Ordinal))
        {
            if (!File.Exists(Path.Combine(dir, IaObjeto.FileName)) || IaObjeto.Load(dir) is not { } o || o.Nome != modelo) continue;
            pasta = dir;
            string arq = Path.Combine(dir, o.Malha);
            if (o.Malha.Length == 0 || !File.Exists(arq) || o.Malha == IaOrquestrador.ArquivoPersonagem) return null;
            if (o.Malha == Ps2Importar.ArquivoModelo)
            {
                List<SceneObject> objs = SceneFile.Load(arq);
                return objs.Count == 1 && objs[0].LocalMatrix.IsIdentity ? objs[0].Mesh : null;
            }
            return IaOrquestrador.LerMalhaDoObjeto(arq, o);
        }
        return null;
    }

    /// <summary>
    /// As caixas de colisão do modelo cortado (no espaço do modelo do PS2: Y para cima): as do colisao.json do modelo
    /// original (ou a caixa do modelo inteiro), cada uma sem o vão (vira até 4 pedaços: os dois lados, em cima e, na
    /// janela, embaixo). O vão vem no espaço do objeto do Studio (Y para baixo).
    /// </summary>
    public static List<float[]> CaixasSemOVao(SceneMesh original, Modelagem.Ps2Colisao.Dados? colisao, Vector3 vaoMin, Vector3 vaoMax, int eixoComprimento)
    {
        Vector3 mn = original.Positions.Aggregate(Vector3.Min), mx = original.Positions.Aggregate(Vector3.Max);
        var cmin = new Vector3(mn.X, -mx.Y, mn.Z);
        var cmax = new Vector3(mx.X, -mn.Y, mx.Z);
        List<float[]> base_ = colisao is { Caixas.Count: > 0 } d ? Modelagem.Ps2Colisao.Ajustar(d, cmin, cmax) : [[cmin.X, cmin.Y, cmin.Z, cmax.X, cmax.Y, cmax.Z]];
        // o vão no espaço do PS2 (Y para cima)
        float u0 = PortaNaParede.Eixo(vaoMin, eixoComprimento), u1 = PortaNaParede.Eixo(vaoMax, eixoComprimento);
        float yBaixo = -vaoMax.Y, yAlto = -vaoMin.Y;
        int u = eixoComprimento;
        var r = new List<float[]>();
        foreach (float[] c in base_)
        {
            float c0 = c[u], c1 = c[3 + u];
            if (c1 <= u0 || c0 >= u1 || c[4] <= yBaixo || c[1] >= yAlto)
            {
                r.Add(c);
                continue;
            }
            float[] Parte(float a0, float a1, float y0, float y1)
            {
                var p = (float[])c.Clone();
                p[u] = a0;
                p[3 + u] = a1;
                p[1] = y0;
                p[4] = y1;
                return p;
            }
            if (u0 > c0) r.Add(Parte(c0, u0, c[1], c[4]));
            if (u1 < c1) r.Add(Parte(u1, c1, c[1], c[4]));
            float m0 = MathF.Max(c0, u0), m1 = MathF.Min(c1, u1);
            if (c[4] > yAlto) r.Add(Parte(m0, m1, yAlto, c[4]));
            if (c[1] < yBaixo) r.Add(Parte(m0, m1, c[1], yBaixo));
        }
        return r;
    }

    /// <summary>
    /// Grava o modelo da parede cortada: uma pasta nova ao lado da original (cópia dos arquivos dela, a textura junto), o
    /// objeto.json com o nome novo e a malha cortada em <see cref="Ps2Importar.ArquivoModelo"/>, e o colisao.json sem o vão.
    /// Devolve o nome do modelo novo.
    /// </summary>
    public static string GravarModelo(string projeto, string modelo, SceneMesh original, SceneMesh cortada, Vector3 vaoMinLocal, Vector3 vaoMaxLocal, int eixoComprimento) =>
        GravarModelo(projeto, modelo, original, cortada, vaoMinLocal, vaoMaxLocal, eixoComprimento, out _);

    /// <summary>Como o outro, e diz o nome da pasta nova (em assets/ia), para o desfazer tirar (DT-211).</summary>
    public static string GravarModelo(string projeto, string modelo, SceneMesh original, SceneMesh cortada, Vector3 vaoMinLocal, Vector3 vaoMaxLocal, int eixoComprimento,
        out string pastaNova)
    {
        if (MalhaDoModelo(projeto, modelo, out string pasta) == null && pasta.Length == 0) throw new InvalidDataException($"o modelo \"{modelo}\" não está em assets/ia");
        string ia = IaOrquestrador.PastaIa(projeto);
        var nomes = new HashSet<string>(Ps2Projeto.NomesModelos(projeto), StringComparer.Ordinal);
        int n = 1;
        string Nome(int i) => i == 1 ? $"{modelo} com porta" : $"{modelo} com porta {i}";
        while (nomes.Contains(Nome(n)) || Directory.Exists(Path.Combine(ia, $"{Path.GetFileName(pasta)}_porta{n}"))) n++;
        string nova = Path.Combine(ia, $"{Path.GetFileName(pasta)}_porta{n}");
        Directory.CreateDirectory(nova);
        IaObjeto o = IaObjeto.Load(pasta);
        foreach (string f in Directory.GetFiles(pasta))
        {
            string nome = Path.GetFileName(f);
            if (nome is IaObjeto.FileName or Modelagem.Ps2Colisao.Arquivo || nome == o.Malha) continue;
            File.Copy(f, Path.Combine(nova, nome));
        }
        // a origem (a licença e o crédito) do modelo original vale para o cortado
        string origem = Modelagem.Ps2Modelagem.ArquivoOrigem(projeto, Path.GetFileName(pasta));
        if (File.Exists(origem)) File.Copy(origem, Modelagem.Ps2Modelagem.ArquivoOrigem(projeto, Path.GetFileName(nova)), true);
        List<float[]> caixas = CaixasSemOVao(original, Modelagem.Ps2Colisao.Ler(pasta), vaoMinLocal, vaoMaxLocal, eixoComprimento);
        var so = new SceneObject { Name = Nome(n), Mesh = cortada };
        SceneFile.SaveObjects([so], Path.Combine(nova, Ps2Importar.ArquivoModelo));
        Modelagem.Ps2Colisao.Salvar(nova, caixas);
        o.Nome = Nome(n);
        o.Pasta = Path.GetFileName(nova);
        o.Malha = Ps2Importar.ArquivoModelo;
        o.Faces = cortada.Triangles.Count;
        o.Save(nova);
        pastaNova = Path.GetFileName(nova);
        return o.Nome;
    }

    /// <summary>
    /// O modelo está em uso no disco (DT-211): numa sala do cena.json gravado ou num script (o nome entre aspas num
    /// scripts/*.lua, o ps2.objeto). As salas que o editor tem na memória o editor confere à parte.
    /// </summary>
    public static bool ModeloUsadoNoDisco(string projeto, string modelo)
    {
        try
        {
            if (Ps2Cena.Ler(projeto).Any(s => s.Objetos.Any(o => o.Modelo == modelo))) return true;
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            return true; // o cena.json não abre: na dúvida, o modelo fica
        }
        string scripts = Path.Combine(projeto, "scripts");
        return Directory.Exists(scripts) && Directory.EnumerateFiles(scripts, "*.lua", SearchOption.AllDirectories)
            .Any(f => File.ReadAllText(f).Contains("\"" + modelo + "\"", StringComparison.Ordinal));
    }

    /// <summary>
    /// Tira a pasta do modelo cortado do jogo (DT-211, no desfazer do corte): vai, com a origem, para a lixeira do projeto
    /// (<c>assets/ia_fora</c>, a mesma do "tirar do jogo" da prévia: o build não lê e dá para trazer de volta). Devolve o
    /// nome da pasta na lixeira (outro, se já houver uma com o mesmo nome lá).
    /// </summary>
    public static string TirarModelo(string projeto, string pasta)
    {
        string de = Path.Combine(IaOrquestrador.PastaIa(projeto), pasta);
        if (!Directory.Exists(de)) throw new DirectoryNotFoundException($"o modelo {pasta} não está em assets/ia");
        string fora = Ps2Previa.Fora(projeto);
        Directory.CreateDirectory(fora);
        string nome = pasta;
        for (int i = 2; Directory.Exists(Path.Combine(fora, nome)) || File.Exists(Path.Combine(fora, nome + ".origem.json")); i++) nome = $"{pasta}_{i}";
        Directory.Move(de, Path.Combine(fora, nome));
        string origem = Modelagem.Ps2Modelagem.ArquivoOrigem(projeto, pasta);
        if (File.Exists(origem)) File.Move(origem, Path.Combine(fora, nome + ".origem.json"));
        return nome;
    }

    /// <summary>Traz de volta o que o <see cref="TirarModelo"/> tirou (no refazer do corte): a mesma pasta, igual.</summary>
    public static void VoltarModelo(string projeto, string naLixeira, string pasta)
    {
        string fora = Ps2Previa.Fora(projeto), para = Path.Combine(IaOrquestrador.PastaIa(projeto), pasta);
        string de = Path.Combine(fora, naLixeira);
        if (!Directory.Exists(de)) throw new DirectoryNotFoundException($"o modelo {naLixeira} não está em assets/{Ps2Previa.PastaFora}");
        if (Directory.Exists(para)) throw new IOException($"já existe {pasta} em assets/ia");
        Directory.Move(de, para);
        string origem = Path.Combine(fora, naLixeira + ".origem.json");
        if (File.Exists(origem)) File.Move(origem, Modelagem.Ps2Modelagem.ArquivoOrigem(projeto, pasta));
    }

    /// <summary>O eixo do comprimento da parede no espaço do modelo (0 = X, 2 = Z): o horizontal mais comprido.</summary>
    public static int EixoComprimentoLocal(SceneMesh m)
    {
        Vector3 t = m.Positions.Aggregate(Vector3.Max) - m.Positions.Aggregate(Vector3.Min);
        return t.X <= t.Z ? 2 : 0;
    }

    /// <summary>O vão (do mundo do Studio) no espaço do objeto (a caixa dos cantos levados pela inversa da matriz).</summary>
    public static (Vector3 Min, Vector3 Max) NoObjeto(VaoDaPorta vao, Matrix4x4 mundo)
    {
        Matrix4x4.Invert(mundo, out Matrix4x4 inv);
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        for (int i = 0; i < 8; i++)
        {
            var p = new Vector3((i & 1) != 0 ? vao.Max.X : vao.Min.X, (i & 2) != 0 ? vao.Max.Y : vao.Min.Y, (i & 4) != 0 ? vao.Max.Z : vao.Min.Z);
            Vector3 l = Vector3.Transform(p, inv);
            mn = Vector3.Min(mn, l);
            mx = Vector3.Max(mx, l);
        }
        return (mn, mx);
    }

    /// <summary>A porta da cena no vão (no espaço do jogo: Y para cima), para a sala de destino, chegando em (0, 0, 0).</summary>
    public static PortaCena Porta(VaoDaPorta vao, string destino)
    {
        int e = vao.EixoEspessura;
        float f0 = MathF.Min(vao.FaceA, vao.FaceB) - AlemDaParede, f1 = MathF.Max(vao.FaceA, vao.FaceB) + AlemDaParede;
        Vector3 a = PortaNaParede.ComEixo(vao.Min, e, f0), b = PortaNaParede.ComEixo(vao.Max, e, f1);
        return new PortaCena { Min = [a.X, -b.Y, a.Z], Max = [b.X, -a.Y, b.Z], Destino = destino };
    }

    /// <summary>
    /// O corte inteiro sem o editor (o ps1cli e o gate): o objeto <paramref name="objeto"/> da sala vira a parede cortada
    /// por uma porta de <paramref name="largura"/> × <paramref name="altura"/> m no ponto <paramref name="noComprimento"/>
    /// (metros, no mundo), e a sala ganha a porta para <paramref name="destino"/>. Grava o modelo novo e o cena.json.
    /// </summary>
    public static PortaCena CortarNoProjeto(string projeto, string sala, int objeto, float noComprimento, float largura, float altura, string destino)
    {
        List<SalaCena> salas = Ps2Cena.Ler(projeto);
        SalaCena s = salas.FirstOrDefault(x => x.Nome == sala) ?? throw new InvalidDataException($"a sala \"{sala}\" não está no cena.json");
        if (!salas.Any(x => x.Nome == destino)) throw new InvalidDataException($"a sala de destino \"{destino}\" não está no cena.json");
        if (objeto < 0 || objeto >= s.Objetos.Count) throw new InvalidDataException($"a sala \"{sala}\" não tem o objeto {objeto}");
        ObjetoCena oc = s.Objetos[objeto];
        SceneMesh malha = MalhaDoModelo(projeto, oc.Modelo, out _) ?? throw new InvalidDataException($"o modelo \"{oc.Modelo}\" não tem malha");
        var doc = new SceneDocument();
        SceneObject parede = doc.Add(malha, oc.Modelo, new Vector3(oc.X, -oc.Y, oc.Z));
        parede.RotationDegrees = new Vector3(0, oc.Giro * 180f / MathF.PI, 0);
        parede.Scale = new Vector3(oc.Escala);
        var r = World.PortaRecortada.NaCena(doc, parede, noComprimento, largura, altura, out string erro) ?? throw new InvalidDataException(erro);
        (Vector3 lmin, Vector3 lmax) = NoObjeto(r.Corte.Vao, doc.WorldMatrix(parede));
        oc.Modelo = GravarModelo(projeto, oc.Modelo, malha, r.Corte.Malha, lmin, lmax, EixoComprimentoLocal(malha));
        PortaCena p = Porta(r.Corte.Vao, destino);
        s.Portas.Add(p);
        Ps2Cena.Salvar(projeto, salas);
        return p;
    }
}
