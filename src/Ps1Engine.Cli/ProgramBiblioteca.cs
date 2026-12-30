using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Cli;

public static partial class Program
{
    private const string UsoBiblioteca = """
        Uso: ps1cli biblioteca <comando> ... (30/10: os modelos dos pacotes de artista, prontos para o PS1, em biblioteca/pacotes)
          importar <arquivo|pasta> --pacote NOME [--triangulos 400] [--altura M] [--licenca arquivo.txt] [--so nome1,nome2]
                    [--comercial sim|nao] [--credito "texto do LEIAME"] [--separar sim]
                    (--separar: um modelo por objeto do arquivo, para o pacote que traz vários lado a lado numa cena só)
                    lê GLB/glTF/OBJ/FBX/DAE/PLY e .blend pelo Blender (de uma pasta: um modelo por nome, o GLB antes do OBJ e do FBX), corta os
                    triângulos, põe em pé na origem e grava o prefab e a textura (até 128 px) no pacote
          listar                                          os modelos (pacote/nome, triângulos, tamanho em metros, se vende)
          por <projeto> <lista.json> [--permitir-sem-licenca sim]   põe os modelos nas cenas do projeto: a lista tem
                    [{"cena": "scenes/z1.ps1scene.json", "modelo": "Pacote/nome", "pos": [x, y, z], "giro": 0, "escala": 1,
                      "colisao": "automatico|solido|atravessavel"}]; a textura vira TIM do projeto. Um pacote sem
                    licença comercial conferida (pacote.json) é recusado; o crédito de cada pacote usado vai para o
                    creditos_biblioteca.json do projeto (o LEIAME)
          previa <pacote|pacote/nome> <saida.png> [--lado 160]   a folha com os modelos desenhados (a textura e a luz)
          --raiz <pasta>  outra biblioteca (o padrão é biblioteca/pacotes, ou a variável PS1_BIBLIOTECA_MODELOS)
        """;

    private static readonly string[] OrdemFormatos = [".glb", ".gltf", ".obj", ".fbx", ".dae", ".ply", ".blend"];

    /// <summary>ps1cli biblioteca ...: a biblioteca de modelos (<see cref="BibliotecaModelos"/>).</summary>
    private static int ExecuteBiblioteca(string[] args)
    {
        var pos = new List<string>();
        var opt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith("--", StringComparison.Ordinal) && i + 1 < args.Length) opt[args[i]] = args[++i];
            else pos.Add(args[i]);
        }
        if (pos.Count == 0)
        {
            Console.Error.WriteLine(UsoBiblioteca);
            return 2;
        }
        string? raiz = opt.GetValueOrDefault("--raiz") ?? BibliotecaModelos.Raiz();
        if (raiz == null && pos[0] == "importar")
        {
            raiz = Path.Combine(Directory.GetCurrentDirectory(), "biblioteca", "pacotes");
            Directory.CreateDirectory(raiz);
        }
        if (raiz == null)
        {
            Console.Error.WriteLine("ERRO: a biblioteca (biblioteca/pacotes) não existe; importe um pacote antes.");
            return 2;
        }
        try
        {
            switch (pos[0])
            {
                case "importar" when pos.Count >= 2 && opt.TryGetValue("--pacote", out string? pacote):
                    return BibliotecaImportar(raiz, pos[1], pacote, opt);
                case "listar":
                    foreach (ModeloBiblioteca m in BibliotecaModelos.Listar(raiz))
                    {
                        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                            $"{m.Id,-48} {m.Triangulos,5} triângulos  {m.Tamanho.X:0.00} x {m.Tamanho.Y:0.00} x {m.Tamanho.Z:0.00} m  {(BibliotecaModelos.LerPacote(Path.GetDirectoryName(m.Arquivo)!).Comercial ? "vende" : "SEM LICENÇA COMERCIAL")}"));
                    }
                    return 0;
                case "previa" when pos.Count >= 3:
                    return BibliotecaPrevia(raiz, pos[1], pos[2], int.Parse(opt.GetValueOrDefault("--lado") ?? "160", CultureInfo.InvariantCulture));
                case "por" when pos.Count >= 3:
                    return BibliotecaPor(raiz, pos[1], pos[2], opt.GetValueOrDefault("--permitir-sem-licenca") == "sim");
                default:
                    Console.Error.WriteLine(UsoBiblioteca);
                    return 2;
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException or FormatException
                                       or JsonException or ArgumentException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }

    private static int BibliotecaImportar(string raiz, string entrada, string pacote, Dictionary<string, string> opt)
    {
        int tri = int.Parse(opt.GetValueOrDefault("--triangulos") ?? BibliotecaModelos.TriangulosPadrao.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        float? altura = opt.TryGetValue("--altura", out string? a) ? float.Parse(a, CultureInfo.InvariantCulture) : null;
        HashSet<string>? so = opt.TryGetValue("--so", out string? s)
            ? new HashSet<string>(s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), StringComparer.OrdinalIgnoreCase)
            : null;
        string dir = Path.Combine(raiz, pacote);
        Directory.CreateDirectory(dir);
        if (opt.TryGetValue("--licenca", out string? lic)) BibliotecaModelos.GravarLicenca(dir, File.ReadAllText(lic));
        if (opt.TryGetValue("--comercial", out string? com))
        {
            BibliotecaModelos.GravarPacote(dir, new BibliotecaModelos.PacoteInfo(com == "sim", opt.GetValueOrDefault("--credito") ?? ""));
        }

        // um arquivo por nome: o GLB antes do glTF, do OBJ e do FBX (o mesmo modelo em vários formatos)
        List<string> arquivos = File.Exists(entrada)
            ? [entrada]
            : [.. Directory.GetFiles(entrada, "*", SearchOption.AllDirectories)
                .Where(f => !f.Contains("__MACOSX", StringComparison.Ordinal) && Array.IndexOf(OrdemFormatos, Path.GetExtension(f).ToLowerInvariant()) >= 0)
                .GroupBy(f => Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase)
                .Select(g => g.OrderBy(f => Array.IndexOf(OrdemFormatos, Path.GetExtension(f).ToLowerInvariant())).First())
                .Order(StringComparer.OrdinalIgnoreCase)];
        int ok = 0, falhas = 0;
        var nomesDoPacote = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string f in arquivos)
        {
            string nome = Path.GetFileNameWithoutExtension(f);
            if (so != null && !so.Contains(nome)) continue;
            var avisos = new List<string>();
            try
            {
                List<ModeloBiblioteca> feitos = opt.GetValueOrDefault("--separar") == "sim"
                    ? BibliotecaModelos.ImportarSeparado(f, dir, tri, altura, avisos, nomesDoPacote)
                    : [BibliotecaModelos.Importar(f, dir, nome, tri, altura, avisos)];
                foreach (ModeloBiblioteca m in feitos)
                {
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"OK {m.Id}: {m.Triangulos} triângulos, {m.Tamanho.X:0.00} x {m.Tamanho.Y:0.00} x {m.Tamanho.Z:0.00} m ({Path.GetFileName(f)})"));
                    ok++;
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException or FormatException
                                           or JsonException or ArgumentException or IndexOutOfRangeException or KeyNotFoundException)
            {
                Console.WriteLine($"FALHA {Path.GetFileName(f)}: {ex.Message}");
                falhas++;
            }
            foreach (string w in avisos.Distinct()) Console.WriteLine("  aviso: " + w);
        }
        Console.WriteLine($"[BIBLIOTECA] {pacote}: {ok} modelo(s) gravados em {dir}; {falhas} falha(s)");
        return ok > 0 ? 0 : 1;
    }

    private static int BibliotecaPrevia(string raiz, string qual, string saida, int lado)
    {
        var ms = BibliotecaModelos.Listar(raiz).Where(m => string.Equals(m.Pacote, qual, StringComparison.OrdinalIgnoreCase)
                                                        || string.Equals(m.Id, qual, StringComparison.OrdinalIgnoreCase)).ToList();
        if (ms.Count == 0)
        {
            Console.Error.WriteLine($"ERRO: nada na biblioteca com '{qual}'");
            return 2;
        }
        int col = Math.Min(8, ms.Count), lin = (ms.Count + col - 1) / col, legenda = 14;
        using var folha = new SkiaSharp.SKBitmap(col * lado, lin * (lado + legenda));
        using (var c = new SkiaSharp.SKCanvas(folha))
        {
            c.Clear(new SkiaSharp.SKColor(20, 20, 24));
            using var fonte = new SkiaSharp.SKFont { Size = 11 };
            using var tinta = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.White, IsAntialias = true };
            for (int i = 0; i < ms.Count; i++)
            {
                using SkiaSharp.SKBitmap p = BibliotecaModelos.Previa(ms[i], lado);
                float x = i % col * lado, y = i / col * (lado + legenda);
                c.DrawBitmap(p, x, y);
                c.DrawText($"{ms[i].Nome} ({ms[i].Triangulos})", x + 3, y + lado + 11, fonte, tinta);
            }
        }
        using SkiaSharp.SKData png = folha.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(saida, png.ToArray());
        Console.WriteLine($"[BIBLIOTECA] prévia de {ms.Count} modelo(s): {saida}");
        return 0;
    }

    private static readonly JsonSerializerOptions ListaJson = new() { PropertyNameCaseInsensitive = true };

    private sealed record ItemPor(string Cena, string Modelo, float[] Pos, float Giro = 0, float Escala = 1, string? Colisao = null, string? Nome = null);

    private static int BibliotecaPor(string raiz, string projeto, string lista, bool permitirSemLicenca)
    {
        var itens = JsonSerializer.Deserialize<List<ItemPor>>(File.ReadAllText(lista), ListaJson) ?? [];
        var modelos = BibliotecaModelos.Listar(raiz).ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
        var porHash = new Dictionary<string, string>(StringComparer.Ordinal);
        int n = 0;
        foreach (var cena in itens.GroupBy(i => i.Cena))
        {
            string arq = Path.Combine(projeto, cena.Key);
            List<SceneObject> objs = SceneFile.Load(arq);
            int k = 0;
            foreach (ItemPor it in cena)
            {
                if (!modelos.TryGetValue(it.Modelo, out ModeloBiblioteca? m)) throw new InvalidDataException($"o modelo '{it.Modelo}' não está na biblioteca");
                if (it.Pos is not { Length: 3 }) throw new InvalidDataException($"'{it.Modelo}': pos precisa de 3 números");
                if (BibliotecaModelos.ConferirUso(projeto, m, permitirSemLicenca) is { } erro) throw new InvalidDataException(erro);
                // 31/10: os Ids pela cena e pelo lugar na lista (rodar a lista de novo dá a mesma cena)
                List<SceneObject> novos = BibliotecaModelos.Por(projeto, m, new Vector3(it.Pos[0], it.Pos[1], it.Pos[2]), it.Giro, it.Escala, porHash,
                                                                $"{cena.Key}#{k++}");
                Ps1Engine.Core.World.CollisionMode col = (it.Colisao ?? "automatico").ToLowerInvariant() switch
                {
                    "solido" => Ps1Engine.Core.World.CollisionMode.Solido,
                    "atravessavel" => Ps1Engine.Core.World.CollisionMode.Atravessavel,
                    "automatico" => Ps1Engine.Core.World.CollisionMode.Automatico,
                    string x => throw new InvalidDataException($"colisão '{x}' (use automatico, solido ou atravessavel)")
                };
                foreach (SceneObject o in novos)
                {
                    o.Collision = col;
                    if (o.ParentId == null && it.Nome != null) o.Name = it.Nome;
                }
                objs.AddRange(novos);
                n++;
            }
            SceneFile.SaveObjects(objs, arq);
            Console.WriteLine($"  {cena.Key}: {cena.Count()} modelo(s)");
        }
        Console.WriteLine($"[BIBLIOTECA] {n} modelo(s) postos; {porHash.Count} textura(s) novas no projeto");
        return 0;
    }
}
