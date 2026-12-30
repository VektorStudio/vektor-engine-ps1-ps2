using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ps1Engine.Core.Jogo2d;

/// <summary>
/// O jogo 2D (item 51d/51e), o mesmo formato no PS1 e no PS2: o <c>jogo2d.json</c> na raiz do projeto (o título e a ordem
/// das fases), um mapa por fase em <c>assets/mapas2d/&lt;fase&gt;.json</c>, os blocos (tileset) em
/// <c>assets/blocos/&lt;nome&gt;.png</c> e os sprites em <c>assets/sprites/&lt;nome&gt;/</c> (os quadros em PNG e o
/// <c>sprite.json</c>, com as animações e as caixas de cada quadro). O C que o jogo usa sai do <see cref="Jogo2dGerador"/>;
/// a regra é a do núcleo 2D (<c>engines/nucleo2d</c>).
/// </summary>
public sealed class Jogo2dInfo
{
    public const string Arquivo = "jogo2d.json";

    public string Titulo { get; set; } = "MEU JOGO 2D";
    /// <summary>Os nomes das fases, em ordem (cada uma é <c>assets/mapas2d/&lt;nome&gt;.json</c>).</summary>
    public List<string> Fases { get; set; } = [];

    public static bool Eh2d(string projectDir) => File.Exists(Path.Combine(projectDir, Arquivo));

    public static Jogo2dInfo? Ler(string projectDir)
    {
        string p = Path.Combine(projectDir, Arquivo);
        if (!File.Exists(p)) return null;
        return JsonSerializer.Deserialize<Jogo2dInfo>(File.ReadAllText(p), Jogo2dJson.Opcoes) ?? new Jogo2dInfo();
    }

    public void Gravar(string projectDir) =>
        File.WriteAllText(Path.Combine(projectDir, Arquivo), JsonSerializer.Serialize(this, Jogo2dJson.Opcoes));
}

/// <summary>As opções de JSON do jogo 2D (nomes em camelCase, com recuo, comentários aceitos).</summary>
public static class Jogo2dJson
{
    public static readonly JsonSerializerOptions Opcoes = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}

/// <summary>Os 4 gêneros (os N2_* do nucleo2d.h, na mesma ordem).</summary>
public static class Genero2d
{
    public static readonly string[] Nomes = ["plataforma", "cima", "navinha", "luta"];
    public static readonly string[] Titulos = ["Plataforma", "Visão de cima (RPG/aventura)", "Navinha (rolagem automática)", "Luta (sprites grandes)"];

    public static int Numero(string? nome)
    {
        int i = Array.IndexOf(Nomes, (nome ?? "").ToLowerInvariant());
        return i < 0 ? 0 : i;
    }
}

/// <summary>Os tipos de objeto (os N2O_* do nucleo2d.h).</summary>
public static class Objeto2dTipo
{
    public static readonly string[] Nomes = ["", "jogador", "inimigo", "item", "saida", "rival"];

    public static int Numero(string? nome) => Math.Max(0, Array.IndexOf(Nomes, (nome ?? "").ToLowerInvariant()));
}

public sealed class Camada2d
{
    public string Nome { get; set; } = "chao";
    /// <summary>Em % da câmera: 100 anda junto (o chão), menos que isso fica para trás (o fundo, que repete na horizontal).</summary>
    public int Paralaxe { get; set; } = 100;
    /// <summary>Os blocos desta camada seguram o jogador.</summary>
    public bool Colide { get; set; }
    /// <summary>largura x altura números de bloco (0 = vazio; 1 = o 1º bloco do tileset, da esquerda para a direita, de cima para baixo).</summary>
    public List<int> Dados { get; set; } = [];
}

public sealed class Objeto2d
{
    /// <summary>jogador, inimigo, item, saida ou rival (o adversário da luta).</summary>
    public string Tipo { get; set; } = "inimigo";
    public string Sprite { get; set; } = "";
    /// <summary>O pé do objeto, em pixels do mapa.</summary>
    public int X { get; set; }
    public int Y { get; set; }
    /// <summary>Navinha: 0 = reto, 1 = em onda, 2 = gerador (solta inimigos).</summary>
    public int Comport { get; set; }
    /// <summary>Inimigo: a vida (golpes para derrubar); 0 = 1.</summary>
    public int Extra { get; set; }
}

public sealed class Mapa2d
{
    public const string Pasta = "assets/mapas2d";

    public string Nome { get; set; } = "Fase";
    public string Genero { get; set; } = "plataforma";
    public int Bloco { get; set; } = 16;
    public int Largura { get; set; } = 40;
    public int Altura { get; set; } = 15;
    /// <summary>O tileset: <c>assets/blocos/&lt;blocos&gt;.png</c>.</summary>
    public string Blocos { get; set; } = "";
    public int[] Fundo { get; set; } = [40, 40, 60];
    /// <summary>Navinha: quantos 1/16 de pixel a tela anda por quadro (16 = 1 pixel, 60 pixels por segundo).</summary>
    public int Rolagem { get; set; }
    public List<Camada2d> Camadas { get; set; } = [];
    public List<Objeto2d> Objetos { get; set; } = [];

    public static string Caminho(string projectDir, string fase) => Path.Combine(projectDir, "assets", "mapas2d", fase + ".json");

    public static Mapa2d Ler(string arquivo) =>
        JsonSerializer.Deserialize<Mapa2d>(File.ReadAllText(arquivo), Jogo2dJson.Opcoes) ?? throw new InvalidDataException($"{Path.GetFileName(arquivo)} vazio");

    public void Gravar(string arquivo)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(arquivo)!);
        File.WriteAllText(arquivo, JsonSerializer.Serialize(this, Jogo2dJson.Opcoes));
    }

    /// <summary>Uma camada vazia do tamanho do mapa.</summary>
    public Camada2d NovaCamada(string nome, int paralaxe, bool colide)
    {
        var c = new Camada2d { Nome = nome, Paralaxe = paralaxe, Colide = colide, Dados = [.. new int[Largura * Altura]] };
        Camadas.Add(c);
        return c;
    }

    /// <summary>Muda o tamanho mantendo o que cabe (o canto de cima à esquerda fica).</summary>
    public void MudarTamanho(int largura, int altura)
    {
        foreach (Camada2d c in Camadas)
        {
            var novo = new int[largura * altura];
            for (int y = 0; y < Math.Min(altura, Altura); y++)
                for (int x = 0; x < Math.Min(largura, Largura); x++)
                    if (y * Largura + x < c.Dados.Count) novo[y * largura + x] = c.Dados[y * Largura + x];
            c.Dados = [.. novo];
        }
        Largura = largura;
        Altura = altura;
    }

    /// <summary>Os problemas do mapa (vazio = pronto para o jogo).</summary>
    public List<string> Conferir(string fase)
    {
        var p = new List<string>();
        if (Bloco is not (8 or 16 or 32)) p.Add($"{fase}: o bloco tem de ser 8, 16 ou 32 pixels (é {Bloco})");
        if (Largura is < 1 or > 1024 || Altura is < 1 or > 256) p.Add($"{fase}: o mapa vai de 1x1 a 1024x256 blocos (é {Largura}x{Altura})");
        if (Camadas.Count is 0 or > 4) p.Add($"{fase}: o mapa tem de 1 a 4 camadas (tem {Camadas.Count})");
        foreach (Camada2d c in Camadas)
        {
            if (c.Dados.Count != Largura * Altura) p.Add($"{fase}: a camada {c.Nome} tem {c.Dados.Count} blocos; o mapa pede {Largura * Altura}");
            if (c.Dados.Any(d => d is < 0 or > 255)) p.Add($"{fase}: a camada {c.Nome} tem bloco fora de 0..255");
            if (c.Paralaxe is < 0 or > 400) p.Add($"{fase}: a paralaxe da camada {c.Nome} vai de 0 a 400");
        }
        if (Fundo.Length != 3) p.Add($"{fase}: o fundo é [r, g, b]");
        int jog = Objetos.Count(o => o.Tipo == "jogador");
        if (jog != 1) p.Add($"{fase}: o mapa precisa de um jogador (tem {jog})");
        if (Genero == "luta" && Objetos.Count(o => o.Tipo == "rival") != 1) p.Add($"{fase}: a luta precisa de um rival");
        if (Genero2d.Nomes.All(g => g != Genero)) p.Add($"{fase}: o gênero \"{Genero}\" não existe (plataforma, cima, navinha ou luta)");
        foreach (Objeto2d o in Objetos.Where(o => Objeto2dTipo.Numero(o.Tipo) == 0)) p.Add($"{fase}: objeto do tipo \"{o.Tipo}\" não existe");
        return p;
    }
}

public sealed class Anim2d
{
    public string Nome { get; set; } = "parado";
    public int Ini { get; set; }
    public int N { get; set; } = 1;
    public int Fps { get; set; } = 8;
    public bool Laco { get; set; } = true;
}

public sealed class Caixa2d
{
    public int Quadro { get; set; }
    /// <summary>corpo (onde apanha e o tamanho no mapa) ou golpe (onde bate).</summary>
    public string Tipo { get; set; } = "corpo";
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; }
    public int H { get; set; }
}

/// <summary>
/// A parte 2D do <c>sprite.json</c> (o mesmo arquivo dos sprites no mundo 3D, com campos a mais): a âncora (o pé), as
/// animações com nome (parado, andar, pular, ataque, chute, dano) e as caixas de cada quadro (corpo e golpe), relativas à
/// âncora, com o y para baixo e o pé no 0.
/// </summary>
public sealed class Sprite2dInfo
{
    public int Fps { get; set; } = 8;
    /// <summary>[ax, ay] dentro do quadro; sem ela, embaixo no meio de cada quadro.</summary>
    public int[]? Ancora { get; set; }
    public List<Anim2d> Animacoes { get; set; } = [];
    public List<Caixa2d> Caixas { get; set; } = [];

    public static Sprite2dInfo Ler(string pasta)
    {
        string p = Path.Combine(pasta, Sprites.SpriteInfo.Arquivo);
        if (!File.Exists(p)) return new Sprite2dInfo();
        return JsonSerializer.Deserialize<Sprite2dInfo>(File.ReadAllText(p), Jogo2dJson.Opcoes) ?? new Sprite2dInfo();
    }

    /// <summary>Grava mantendo os campos do 3D (altura, modo) que já estavam no arquivo.</summary>
    public void Gravar(string pasta)
    {
        string p = Path.Combine(pasta, Sprites.SpriteInfo.Arquivo);
        var no = File.Exists(p) ? System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(p)) as System.Text.Json.Nodes.JsonObject : null;
        no ??= [];
        var meu = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(this, Jogo2dJson.Opcoes))!.AsObject();
        foreach (var kv in meu.ToList())
        {
            meu.Remove(kv.Key);
            no[kv.Key] = kv.Value;
        }
        File.WriteAllText(p, no.ToJsonString(Jogo2dJson.Opcoes));
    }
}
