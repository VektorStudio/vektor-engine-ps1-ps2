using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Core.Sprites;

/// <summary>As escolhas do <c>ps1cli sprite render3d</c> (item 56c).</summary>
/// <param name="Direcoes">8 (de 45 em 45 graus, para o inimigo tipo Doom) ou 2 (de lado: direita e esquerda).</param>
/// <param name="Quadros">Quantos quadros de cada animação.</param>
/// <param name="Cores">A paleta de todos os quadros juntos (15 = cabe na CLUT de 4 bits do PS1; null = as cores do render).</param>
/// <param name="Anims">As animações do .glb (vazio = todas).</param>
/// <param name="Elevacao">A câmera acima do horizonte, em graus.</param>
/// <param name="Virar">Graus para pôr a frente do modelo para a câmera (os .glb da engine já olham para o +Z).</param>
public sealed record Render3dOpcoes(int Direcoes = 8, int Quadros = 4, int Largura = 32, int Altura = 48, int? Cores = 15,
    bool Contorno = false, IReadOnlyList<string>? Anims = null, float Elevacao = 10, float Virar = 0, int Fps = 8, bool Separar = false);

/// <summary>Um sprite gravado: a pasta, a animação, a direção e o ângulo da câmera.</summary>
public sealed record Render3dSprite(string Pasta, string Anim, string Direcao, float Angulo, int Quadros);

/// <summary>
/// O item 56c: um modelo .glb da engine vira sprites em 8 direções (ou 2, de lado), com as animações dele, pelo Blender
/// instalado no PC (<c>tools/sprites/render3d_blender.py</c>, sem janela). O Blender desenha cada animação de cada direção
/// numa escala só (o personagem não muda de tamanho entre os quadros) em 4 vezes o tamanho final; aqui cada quadro é
/// reduzido pela média, o alfa fica duro e todos os quadros ganham a MESMA paleta (as cores não piscam entre as direções).
/// <para>Cada animação de cada direção vira uma pasta de sprite comum, <c>assets/sprites/&lt;nome&gt;_&lt;anim&gt;_&lt;direção&gt;/</c>
/// (o build do PS1 e o do PS2 leem uma animação por pasta), mais o <c>&lt;nome&gt;_render3d.json</c> com a lista. O jogo
/// ainda não escolhe a direção pelo ângulo da câmera (DT-340): hoje cada pasta é um sprite à parte.</para>
/// Ideia do <c>um/render3d.py</c> do universal-modder (MIT, © 2026 Rehan e colaboradores); o código é próprio.
/// </summary>
public static class SpriteRender3d
{
    /// <summary>Quantas vezes o Blender desenha maior que o quadro final (a redução pela média tira o serrilhado).</summary>
    public const int Super = 4;

    private static readonly JsonSerializerOptions Indentado = new() { WriteIndented = true };

    public const string BlenderPadrao = @"C:\Program Files\Blender Foundation\Blender 5.0\blender.exe";

    /// <summary>O Blender: a variável PS1_BLENDER, o do lugar de costume, senão o do PATH (null = não tem).</summary>
    public static string? AcharBlender()
    {
        string? env = Environment.GetEnvironmentVariable("PS1_BLENDER");
        if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;
        if (OperatingSystem.IsWindows() && File.Exists(BlenderPadrao)) return BlenderPadrao;
        string exe = OperatingSystem.IsWindows() ? "blender.exe" : "blender";
        foreach (string d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string c = Path.Combine(d.Trim(), exe);
            if (File.Exists(c)) return c;
        }
        return null;
    }

    /// <summary>
    /// As direções: o nome da pasta e o ângulo da câmera (0 = de frente; 90 = a câmera do lado esquerdo do personagem, que
    /// aparece virado para a esquerda da tela; giro anti-horário visto de cima). Com 2: "direita" (virado para a direita da
    /// tela, a câmera à direita dele, 270) e "esquerda" (90).
    /// </summary>
    public static List<(string Nome, float Angulo)> Direcoes(int n) => n switch
    {
        8 => [.. Enumerable.Range(0, 8).Select(k => ($"d{k}", k * 45f))],
        2 => [("direita", 270f), ("esquerda", 90f)],
        _ => throw new ArgumentException($"{n} direções não vale (8 ou 2)"),
    };

    /// <summary>
    /// Desenha o .glb pelo Blender e grava os sprites no projeto. Devolve os sprites gravados; <paramref name="log"/>
    /// recebe as linhas do Blender que começam com RENDER3D (os avisos e o resultado).
    /// </summary>
    public static List<Render3dSprite> Gerar(string glb, string projectDir, string nome, Render3dOpcoes o, string repoRoot, Action<string>? log = null)
    {
        if (!File.Exists(glb)) throw new ArgumentException($"o modelo não existe: {glb}");
        if (!Directory.Exists(projectDir)) throw new ArgumentException($"a pasta do projeto não existe: {projectDir}");
        if (o.Quadros is < 1 or > 32) throw new ArgumentException($"{o.Quadros} quadros não vale (de 1 a 32)");
        if (o.Largura is < 4 or > 256 || o.Altura is < 4 or > 256) throw new ArgumentException($"o quadro {o.Largura}x{o.Altura} não vale (de 4 a 256)");
        var dirs = Direcoes(o.Direcoes);
        string blender = AcharBlender() ?? throw new InvalidOperationException("o Blender não está instalado (blender.org; ou ponha o caminho em PS1_BLENDER)");
        string script = Path.Combine(repoRoot, "tools", "sprites", "render3d_blender.py");
        if (!File.Exists(script)) throw new InvalidOperationException($"falta o script do Blender: {script}");
        string tmp = Path.Combine(Path.GetTempPath(), "ps1_render3d_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tmp);
        try
        {
            string cfg = Path.Combine(tmp, "config.json");
            File.WriteAllText(cfg, JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["glb"] = Path.GetFullPath(glb),
                ["saida"] = Path.Combine(tmp, "png"),
                ["largura"] = o.Largura * Super,
                ["altura"] = o.Altura * Super,
                ["angulos"] = dirs.Select(d => d.Angulo).ToArray(),
                ["elevacao"] = o.Elevacao,
                ["virar"] = o.Virar,
                ["quadros"] = o.Quadros,
                ["anims"] = (o.Anims ?? []).ToArray(),
            }));
            var psi = new ProcessStartInfo(blender) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string a in new[] { "-b", "--factory-startup", "--python", script, "--", cfg }) psi.ArgumentList.Add(a);
            using Process p = Process.Start(psi) ?? throw new InvalidOperationException("o Blender não abriu");
            Task<string> err = p.StandardError.ReadToEndAsync();
            string saida = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(TimeSpan.FromMinutes(30)))
            {
                p.Kill(true);
                throw new InvalidOperationException("o Blender passou de 30 minutos");
            }
            var linhas = saida.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("RENDER3D", StringComparison.Ordinal)).ToList();
            foreach (string l in linhas) log?.Invoke(l);
            if (p.ExitCode != 0 || !linhas.Any(l => l.StartsWith("RENDER3D OK", StringComparison.Ordinal)))
                throw new InvalidOperationException("o Blender falhou: " + string.Join(" | ", linhas.Where(l => !l.StartsWith("RENDER3D OK", StringComparison.Ordinal)))
                    + " " + string.Concat((saida + err.Result).TakeLast(600)));
            double escala = linhas.Select(l => l.Split(' ')).Where(t => t.Length >= 3 && t[1] == "ESCALA")
                .Select(t => double.Parse(t[2], CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Last();
            return Montar(Path.Combine(tmp, "png"), projectDir, nome, o, escala);
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Dos PNG do Blender (<c>&lt;anim&gt;__&lt;k&gt;__&lt;quadro&gt;.png</c>, k = o índice da direção) aos sprites do
    /// projeto: reduz cada quadro para o tamanho final (sem aparar: a escala é a mesma em todos), alfa duro, a paleta única e o
    /// contorno opcional. <paramref name="escala"/> = a largura (ou a altura, a maior) que o quadro mostra em metros, para a
    /// altura do sprite no jogo (0 = 1 m).
    /// </summary>
    public static List<Render3dSprite> Montar(string pastaPng, string projectDir, string nome, Render3dOpcoes o, double escala = 0)
    {
        if (string.IsNullOrWhiteSpace(nome) || nome.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || nome.Contains('.', StringComparison.Ordinal))
            throw new ArgumentException($"nome de sprite inválido: \"{nome}\"");
        var dirs = Direcoes(o.Direcoes);
        var grupos = new SortedDictionary<(string Anim, int Dir), SortedDictionary<int, ImagemRgba>>();
        foreach (string arq in Directory.GetFiles(pastaPng, "*.png"))
        {
            string[] t = Path.GetFileNameWithoutExtension(arq).Split("__");
            if (t.Length != 3 || !int.TryParse(t[1], CultureInfo.InvariantCulture, out int k) || !int.TryParse(t[2], CultureInfo.InvariantCulture, out int q) || k < 0 || k >= dirs.Count)
                continue;
            ImagemRgba im = ImagemRgba.Abrir(arq);
            ImagemRgba p = SpriteFerramentas.AlfaDuro(SpriteFerramentas.EscalarMedia(im, o.Largura, o.Altura), 110);
            if (!grupos.TryGetValue((t[0], k), out var l)) grupos[(t[0], k)] = l = [];
            l[q] = p;
        }
        if (grupos.Count == 0) throw new InvalidDataException($"o Blender não deixou nenhum quadro em {pastaPng}");
        // a mesma paleta em todos os quadros (as k-médias no CIELAB sobre tudo junto)
        if (o.Cores is { } cores)
        {
            if (cores is < 1 or > 255) throw new ArgumentException($"{cores} cores não vale (de 1 a 255)");
            RgbaColor[] todos = [.. grupos.Values.SelectMany(g => g.Values).SelectMany(im => im.Px).Where(c => c.A != 0)];
            if (todos.Length > 0)
            {
                RgbaColor[] pal = Ps2Paleta.PaletaLab(todos, o.Contorno ? Math.Max(1, cores - 1) : cores);
                foreach (var g in grupos.Values)
                    foreach (int q in g.Keys.ToList()) g[q] = SpriteFerramentas.AjustarPaleta(g[q], pal);
            }
        }
        float altura = escala > 0 ? (float)Math.Clamp(escala * o.Altura / Math.Max(o.Largura, o.Altura), 0.01, 100) : 1f;
        var feitos = new List<Render3dSprite>();
        // DT-340: as direções de uma animação num atlas só (o jogo escolhe a direção pelo ângulo da câmera); --separar
        // grava uma pasta por direção, como antes
        if (!o.Separar)
        {
            foreach (var anim in grupos.Keys.Select(g => g.Anim).Distinct())
            {
                var porDir = Enumerable.Range(0, dirs.Count).Select(k => grupos.GetValueOrDefault((anim, k))).ToList();
                if (porDir.Any(g => g == null) || porDir.Select(g => g!.Count).Distinct().Count() != 1)
                    throw new InvalidDataException($"a animação {anim} não tem o mesmo número de quadros nas {dirs.Count} direções");
                var quadros = porDir.SelectMany(g => g!.Values).Select(q => o.Contorno ? SpriteFerramentas.Contorno(q) : q).ToList();
                string pasta = SpriteFerramentas.GravarNoProjeto(projectDir, $"{nome}_{anim}", quadros,
                    new SpriteInfo { Fps = o.Fps, Altura = altura, Modo = "cilindrico", Direcoes = dirs.Count });
                feitos.Add(new Render3dSprite(pasta, anim, string.Join(",", dirs.Select(d => d.Nome)), 0, quadros.Count));
            }
        }
        foreach (var ((anim, k), g) in o.Separar ? grupos : [])
        {
            var quadros = g.Values.Select(q => o.Contorno ? SpriteFerramentas.Contorno(q) : q).ToList();
            string pasta = SpriteFerramentas.GravarNoProjeto(projectDir, $"{nome}_{anim}_{dirs[k].Nome}", quadros,
                new SpriteInfo { Fps = o.Fps, Altura = altura, Modo = "cilindrico" });
            feitos.Add(new Render3dSprite(pasta, anim, dirs[k].Nome, dirs[k].Angulo, quadros.Count));
        }
        var resumo = new
        {
            nome,
            direcoes = dirs.Select(d => new { pasta = d.Nome, angulo = d.Angulo }),
            animacoes = feitos.Select(f => f.Anim).Distinct(),
            quadro = $"{o.Largura}x{o.Altura}",
            quadrosPorAnimacao = o.Quadros,
            cores = o.Cores,
            sprites = feitos.Select(f => Path.GetFileName(f.Pasta)),
        };
        File.WriteAllText(Path.Combine(projectDir, "assets", "sprites", $"{nome}_render3d.json"),
            JsonSerializer.Serialize(resumo, Indentado));
        return feitos;
    }
}
