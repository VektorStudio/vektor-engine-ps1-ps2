using System.Globalization;
using System.Text.Json.Nodes;
using Ps1Engine.Core.Ps2.Modelagem;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// MJ11 (28/11/2026): os modelos de gênero do PS2. O <c>ps1cli ps2 novo X --genero G</c> cria o projeto
/// com a fase de exemplo feita dos moldes do MJ8b (o chão, a casa e os blocos), o <c>scripts/jogo.lua</c> do gênero com
/// o <c>PERCURSO</c> (a regra 5) e o alvo de 30 fps do jogo de ação no <c>ps2projeto.json</c> (o <c>fps_alvo</c> do gate
/// e a queda segura para 30, o <c>queda30</c>). Só a API que a engine já tem: a câmera sobre o ombro com a mira do kit
/// RE4 (KA1 a KA4) não existe ainda; a terceira pessoa usa a câmera que segue e o <c>ps2.mirar</c>.
/// </summary>
public static class Ps2Generos
{
    public static readonly IReadOnlyList<string> Nomes = ["terceira", "fixa", "primeira", "plataforma"];

    public static string Descricao(string genero) => genero switch
    {
        "terceira" => "terceira pessoa: a câmera atrás, R1 segura a mira",
        "fixa" => "câmera fixa: uma câmera parada por zona, como nos jogos de terror",
        "primeira" => "primeira pessoa: a câmera nos olhos",
        "plataforma" => "plataforma: blocos em escada, X pula",
        _ => throw new ArgumentException($"Gênero \"{genero}\" não existe (use {string.Join(", ", Nomes)}).", nameof(genero)),
    };

    private static string F(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Põe o gênero no projeto recém-criado: os objetos da fase, o jogo.lua e o alvo de 30 fps. Devolve o caminho do script.</summary>
    public static string Aplicar(string projectDir, string genero)
    {
        Descricao(genero); // (recusa o nome errado antes de mexer no projeto)
        string chao = Moldes.Criar(projectDir, "chao", Moldes.Bloco(40, 40, 0.2f, 70, 75, 70), "40 x 40 m").Nome;
        var fase = new List<string> { $"  ps2.objeto(\"{chao}\", 0, -0.2, 0)" };
        if (genero == "plataforma")
        {
            string bloco = Moldes.Criar(projectDir, "bloco", Moldes.Bloco(2, 2, 0.5f, 150, 110, 60), "2 x 2 x 0,5 m").Nome;
            // a escada de blocos: cada um 0,5 m mais alto e 2,5 m mais longe (o pulo alcança; o degrau não)
            for (int i = 0; i < 5; i++)
                fase.Add($"  for k = 0, {i} do ps2.objeto(\"{bloco}\", {F(i % 2 == 0 ? 0 : 1.5f)}, k * 0.5, {F(4 + i * 2.5f)}) end");
        }
        else
        {
            string casa = Moldes.Criar(projectDir, "casa", Moldes.Casa(6, 5, 1, true), "6 x 5 m, 1 andar").Nome;
            fase.Add($"  ps2.objeto(\"{casa}\", 0, 0, 8)");
            fase.Add($"  ps2.objeto(\"{casa}\", -9, 0, 2, 1.5708)");
        }

        string pasta = Path.Combine(projectDir, "scripts");
        Directory.CreateDirectory(pasta);
        string arq = Path.Combine(pasta, "jogo.lua");
        File.WriteAllText(arq, Script(genero, string.Join("\n", fase)));

        // o alvo de 30 fps (MJ12, o GATES.md) e a queda segura para 30 (QUEDA30=sim): o jogo de ação a 30 fixos
        string json = Path.Combine(projectDir, Ps2ProjetoInfo.FileName);
        JsonObject o = JsonNode.Parse(File.ReadAllText(json))!.AsObject();
        o["fps_alvo"] = new JsonObject { ["media"] = 28, ["quadro_maximo_ms"] = 50, ["motivo"] = $"modelo de gênero ({genero}): o jogo de ação a 30 fps fixos (MJ11)" };
        o["queda30"] = true;
        o["genero"] = genero;
        File.WriteAllText(json, o.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        return arq;
    }

    private static string Script(string genero, string fase)
    {
        string camera = genero switch
        {
            "terceira" => "  ps2.camera_modo(\"terceira\")\n  ps2.camera_suave(0.85, 0.4) -- a câmera corre atrás do jogador e olha adiante\n  ps2.camera_parede(true)",
            "fixa" => "  -- uma câmera parada por zona (a caixa x0, y0, z0, x1, y1, z1 e o ponto da câmera): a rua e a frente da casa\n" +
                      "  ps2.camera_fixa(-20, -1, -20, 20, 5, 4, 16, 7, -16)\n  ps2.camera_fixa(-20, -1, 4, 20, 5, 20, -16, 7, 18)",
            "primeira" => "  ps2.camera_modo(\"primeira\", 1.6) -- os olhos a 1,6 m; o analógico direito mira",
            _ => "  ps2.camera_modo(\"terceira\")\n  ps2.camera_suave(0.8, 0.3)\n  ps2.degrau(0.2) -- o degrau baixo: os blocos de 0,5 m pedem o pulo (X)",
        };
        string quadro = genero == "terceira"
            ? "function quadro(n)\n  ps2.mirar(ps2.botao(\"r1\")) -- R1 segura a mira: o corpo vira para onde a câmera olha\nend\n"
            : "function quadro(n)\nend\n";
        string percurso = genero switch
        {
            "plataforma" => "  { sala = \"\", x0 = 0, x1 = 0, z0 = 0, z1 = 12, passo = 6, y = 1 },",
            _ => "  { sala = \"\", x0 = -6, x1 = 6, z0 = -6, z1 = 4, passo = 6, y = 1 },",
        };
        return $$"""
            -- Modelo de gênero do PS2 (MJ11): {{Descricao(genero)}}.
            -- A fase é de exemplo (os moldes da 🧱 Modelagem 3D); troque pelos seus objetos e salas.

            function iniciar()
            {{camera}}
            {{fase}}
            end

            {{quadro}}
            -- a regra 5 do FPS: os pontos que o gate percorre medindo (o alvo de 30 fps está no ps2projeto.json)
            PERCURSO = {
            {{percurso}}
            }

            """.Replace("\r\n", "\n", StringComparison.Ordinal);
    }
}
