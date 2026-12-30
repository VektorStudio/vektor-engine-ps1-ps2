using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Producao;

namespace Ps1Engine.Core.Ps2;

/// <summary>O resultado de gerar um script: o texto, se passou na conferência, o que a conferência disse e as tentativas.</summary>
public sealed record Ps2ScriptGerado(bool Ok, string Script, string Conferencia, int Tentativas, List<string> Log);

/// <summary>
/// Gera o <c>scripts/jogo.lua</c> do jogo de PS2 a partir de uma descrição em português, com o
/// <b>Qwen2.5-Coder-14B-Instruct</b> (Apache-2.0, Q4_K_M, ~9 GB; roda no llama.cpp do projeto, com a placa de vídeo pelo
/// Vulkan), aprovado pelo usuário em 2026-10-14. O modelo recebe a API "ps2" do jogo e as regras do PS2 (sem io/os, 1 MB
/// de memória, um quadro tem 1/60 s) e devolve um bloco de Lua. Cada resposta é conferida no PC pelo Lua 5.4.6 de 32 bits
/// (o mesmo do jogo; <c>tools/ps2_setup/lua_pc.sh</c>) com <c>tools/ps2_lua/validar.lua</c>, que imita a API do jogo com
/// as mesmas checagens; se der erro, o erro volta para o modelo corrigir (até <see cref="Tentativas"/> vezes). O gate do
/// PS2 confere o resto no jogo de verdade (LUAJOGO no emulador). Nada é gravado: quem chama decide (o Studio põe no
/// editor do script).
/// </summary>
public sealed class Ps2ScriptIa
{
    public const string Modelo = "qwen2.5-coder-14b-instruct-q4_k_m.gguf";
    /// <summary>
    /// O Qwen3-Coder-30B-A3B-Instruct (Apache-2.0, Q4_K_M de 18,6 GB, aprovado em 2026-10-16): 30 bilhões de parâmetros,
    /// 3 bilhões ativos por token. Na RX 9060 XT de 16 GB, os especialistas de <see cref="CamadasNaRam"/> camadas ficam na
    /// RAM (o resto na placa, pelo Vulkan): ~18 tokens/s, contra ~34 do 14B, que cabe inteiro na placa.
    /// </summary>
    public const string Modelo30 = "qwen3-coder-30b-a3b-instruct-q4_k_m.gguf";
    /// <summary>Opção ultraleve para notebooks/viagem (~1,93 GiB, Apache-2.0).</summary>
    public const string ModeloLeve3B = "qwen2.5-coder-3b-instruct-q4_k_m.gguf";
    public const int CamadasNaRam = 4;
    public const int Tentativas = 3;

    /// <summary>"qwen25" (o 14B) ou "qwen3" (o 30B); null = o padrão (<see cref="ModeloPadrao"/>, quando o arquivo está lá).</summary>
    public string? ModeloForcado { get; set; }

    /// <summary>O padrão quando os dois estão baixados (decidido pela comparação de 2026-10-16, docs/IAS_AMD.md).</summary>
    public const string ModeloPadrao = "qwen25";

    /// <summary>O arquivo do modelo que vai rodar.</summary>
    public string ModeloUsado
    {
        get
        {
            if (_ia.ArquivoModeloCodigoCustom != null && !string.IsNullOrWhiteSpace(_ia.ModeloCodigoForcado))
                return _ia.ModeloCodigoForcado!;
            string q = ModeloForcado ?? ModeloPadrao;
            if (q == "qwen3" && File.Exists(_ia.Modelo(Modelo30))) return Modelo30;
            if (q == "qwen25" && !File.Exists(_ia.Modelo(Modelo)) && File.Exists(_ia.Modelo(Modelo30))) return Modelo30;
            if (q == "qwen25" && !File.Exists(_ia.Modelo(Modelo)) && File.Exists(_ia.Modelo(ModeloLeve3B))) return ModeloLeve3B;
            return q == "qwen3" ? Modelo30 : Modelo;
        }
    }

    /// <summary>O nome que aparece no progresso.</summary>
    public string NomeModelo => ModeloUsado switch
    {
        Modelo30 => "Qwen3-Coder-30B",
        Modelo => "Qwen2.5-Coder-14B",
        ModeloLeve3B => "Qwen2.5-Coder-3B",
        _ => Path.GetFileNameWithoutExtension(ModeloUsado),
    };

    private readonly IaFerramentas _ia;
    private readonly string _raiz;
    private readonly IIaExecutor _x;

    public Ps2ScriptIa(string repoRoot, IIaExecutor executor)
        : this(repoRoot, IaFerramentas.DoAmbienteOuRepositorio(repoRoot), executor)
    {
    }

    public Ps2ScriptIa(string repoRoot, IaFerramentas ia, IIaExecutor executor)
    {
        _raiz = repoRoot;
        _ia = ia;
        _x = executor;
    }

    public string ArquivoModelo => _ia.Modelo(ModeloUsado);
    public string LuaPc
    {
        get
        {
            string nome = OperatingSystem.IsWindows() ? "lua.exe" : "lua";
            string? env = Environment.GetEnvironmentVariable("VEKTOR_PS2_LUA_PC");
            if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return Path.GetFullPath(env);
            if (!string.IsNullOrWhiteSpace(_raiz))
            {
                string repo = Path.Combine(_raiz, "tools", "ps2", "lua_pc", nome);
                if (File.Exists(repo)) return repo;
            }
            string lite = Path.Combine(AppContext.BaseDirectory, "tools", "ps2", "lua_pc", nome);
            if (File.Exists(lite)) return lite;
            string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VektorEngineLite", "tools", "ps2", "lua_pc", nome);
            return File.Exists(local) ? local : Path.Combine(_raiz, "tools", "ps2", "lua_pc", nome);
        }
    }

    public string Validador
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(_raiz))
            {
                string repo = Path.Combine(_raiz, "tools", "ps2_lua", "validar.lua");
                if (File.Exists(repo)) return repo;
            }
            string lite = Path.Combine(AppContext.BaseDirectory, "tools", "ps2_lua", "validar.lua");
            return File.Exists(lite) ? lite : Path.Combine(_raiz, "tools", "ps2_lua", "validar.lua");
        }
    }

    /// <summary>O que falta para gerar (o llama.cpp, o modelo, o Lua do PC); vazio = pronto.</summary>
    public List<string> Falta()
    {
        var r = new List<string>();
        if (!File.Exists(_ia.Llama)) r.Add("o llama.cpp (tools/ia/llamacpp: sh tools/ia_workers/instalar.sh)");
        if (!File.Exists(ArquivoModelo)) r.Add($"o modelo {ModeloUsado} (tools/ia/modelos: sh tools/ia/baixar_modelos.sh)");
        if (!File.Exists(LuaPc)) r.Add("o Lua do PC para conferir (sh tools/ps2_setup/lua_pc.sh)");
        return r;
    }

    /// <summary>As regras e a API que vão para o modelo (o "system"). A API é a do engines/ps2/modelo3d/src/script.h.</summary>
    public const string Regras = """
        Você escreve scripts Lua 5.4 para um jogo 3D de PlayStation 2 feito com uma engine própria (C no ps2sdk).
        O script é o arquivo scripts/jogo.lua e pode definir:
          function iniciar()   -- roda uma vez, quando o mundo está pronto
          function quadro(n)   -- roda 60 vezes por segundo (n = 1, 2, 3...), antes de desenhar
        A API fica na tabela ps2 (e só ela):
          ps2.log(texto)                              -- uma linha no registro do jogo
          ps2.texto(linha, x, y, texto [, r, g, b])   -- linha do HUD de 1 a 6 (inteiro); x de 0 a 639 e y de 0 a 447 em pixels (inteiros); texto vazio apaga; cor 0..128 (128 = a cor da fonte)
          ps2.jogador() -> x, y, z, no_chao           -- os pés do jogador em metros (y para cima; o chão é y = 0; o jogador começa em 0, 0, -4)
          ps2.teleportar(x, y, z)                     -- põe o jogador num lugar (zera a queda)
          ps2.botao(nome) -> boolean                  -- só estes nomes: "cima" "baixo" "esquerda" "direita" "x" "quadrado" "circulo" "triangulo" "l1" "r1" "l2" "r2" "start" "select"
          ps2.som(i [, volume]) -> canal              -- toca o som i (0, 1...) do projeto; volume 0..100; devolve -1 se não tocou
          ps2.quadro() -> n                           -- o quadro atual
          ps2.tecla(hid) -> boolean                   -- tecla do teclado USB pelo código HID (0x04 = A, 0x2C = espaço)
          ps2.mouse() -> dx, dy, botoes               -- o mouse USB neste quadro
          ps2.luz(i, dx, dy, dz, r, g, b)             -- a luz i (1 a 3): de onde vem e a cor (1 = normal)
          ps2.luz_ambiente(r, g, b)                   -- a luz ambiente (1, 1, 1 = as cores como são)
          ps2.luz_padrao() / ps2.luz_neutra()         -- as 3 luzes prontas / sem luz (a de fábrica)
          ps2.particulas(x, y, z, n, r, g, b [, vel, vida, tam]) -> quantas -- explosão de partículas (até 512 vivas)
          ps2.vibrar(s_pequeno, forca_grande, s_grande)  -- os 2 motores do DualShock 2 (força 0..255)
          ps2.pressao("x") -> 0..255                    -- o quanto o botão está apertado
          ps2.analogico() -> lx, ly, rx, ry              -- os direcionais analógicos de -1 a 1
          ps2.tela_larga(true/false)                     -- a imagem em 16:9 ou 4:3
          ps2.agua(x, z, larg, prof, nivel [, amp, r, g, b]) / ps2.agua_desligar() -- um lago com ondas
          ps2.olhar(x, y, z) / ps2.olhar_parar()         -- a cabeça do personagem vira para o ponto
          ps2.bloom(forca)                               -- o brilho que vaza dos claros (0 a 128)
          ps2.neblina(comeco, fim [, r, g, b]) / ps2.neblina_desligar() -- a neblina pela distância
          ps2.reflexo(objeto, forca)                     -- o reflexo de metal no objeto (1 = o 1º; 0 a 128)
          ps2.inspetor_vram(liga)                        -- a grade da memória de vídeo na tela (ferramenta)
          ps2.mira()                                     -- metros até o que está no centro da tela (nil = céu)
          ps2.rw_modelo(caminho, x, y, z) / ps2.rw_mover(n, x, y, z) / ps2.rw_apagar(n) -- modelo .dff/.bsp do disco
          ps2.rw_texturas(caminho)                       -- as texturas de um .txd (antes dos modelos)
          ps2.rw_instancias(n, {x, y, z, yaw, ...})      -- o mesmo modelo em muitos lugares (árvores, pedras)
          ps2.rw_sombra(n, true)                         -- a sombra do modelo achatada no chão (50% de escuro)
          ps2.sombra_luz(dx, dy, dz)                     -- para onde a luz das sombras vai (dy negativo)
          ps2.decal(x, y, z, nx, ny, nz, tam, r, g, b)   -- marca colada no chão/parede (tiro, sangue); até 64
          ps2.decals_limpar()                            -- apaga as marcas
          ps2.pausa(true)                                -- o Start pausa o jogo (padrão com o menu)
          ps2.pausa_item(n)                              -- o modelo que gira na tela da pausa
          ps2.pausado()                                  -- true se está pausado
          ps2.som3d(n, x, y, z, vol, alcance)            -- som num ponto do mundo (volume e lado pela câmera)
          ps2.som_mover(canal, x, y, z)                  -- o som anda junto (carro, inimigo)
          ps2.creditos({"# Titulo", "Nome", ""}, vel)    -- os créditos subindo; no fim chama creditos_fim()
          ps2.reverb("salao", 40)                        -- o eco da sala (sala, estudio1-3, salao, espaco, eco, atraso, cano, desligado)
          ps2.voz("VOZ/FALA01.VAG", 100)                 -- fala longa do disco em fluxo, por cima da música
          ps2.salvar(texto [, versao]) / ps2.carregar()  -- o jogo salvo no cartão (carregar devolve o texto e a versão)
          ps2.opcoes()                                   -- as opções do menu (musica, efeitos, vibracao, tela)
          ps2.marca(n [, valor]) / ps2.marcas_salvar()   -- as 32.768 marcas do mundo (porta aberta, item pego)
          ps2.ir_para(sala [, x, y, z, yaw])             -- troca de sala (o fade; o entrar_sala(nome) carrega a nova)
          ps2.porta(x1, y1, z1, x2, y2, z2, destino, x, y, z [, yaw]) -- uma porta da sala atual
          function entrar_sala(nome)                     -- carregue aqui o conteúdo da sala
          ps2.camera_fixa(x1, y1, z1, x2, y2, z2, cx, cy, cz) -- na zona, a câmera parada olhando para o jogador
          ps2.camera_trilho(x1, y1, z1, x2, y2, z2, {x, y, z, ...}) -- na zona, a câmera andando pelo trilho
          ps2.fundo("FUNDOS/COZ1.FND", x1, y1, z1, x2, y2, z2) -- na zona, a câmera e o cenário pré-renderizado do arquivo
          ps2.camera_suave(0.85, 0.4) / ps2.camera_parede(true) -- a câmera que segue macia e à frente; o braço encosta na parede
          ps2.tremor(0.6)                                -- a tela treme (golpe, explosão) e para sozinha em 1 s
          ps2.modo_foto(false)                           -- tira o modo foto da pausa (Triângulo; ligado por padrão)
          ps2.entidade("npc"/"mob"/"chefe", x, y, z [, modelo]) -- devolve o número; patrulha, hitbox, dano, acertar
          function entidade_evento(n, evento, valor)    -- "falar", "ataque", "morte", "estagio"
          ps2.dialogo(nome, texto) / ps2.legenda(texto, segundos) -- a caixa de diálogo e a legenda; function dialogo_fim(n)
          function novo_jogo() / function continuar(dados) -- chamadas pelo menu (projeto com "menu": true)
        O jogador já anda com o direcional, pula com X e a câmera gira com L1/R1: o script só acrescenta regras.
        Regras do PS2 (obrigatórias):
          - só existem as bibliotecas base, table, string, math, utf8 e coroutine; NÃO existem io, os, require, dofile nem loadfile;
          - o Lua tem 1 MB de memória fixa: nada de tabelas que crescem sem parar; reaproveite tabelas;
          - um quadro tem 1/60 s para o jogo inteiro: nada de laços longos dentro de quadro(n);
          - números são de 32 bits (inteiros até 2147483647);
          - use string.format para montar textos; o texto aceita acentos (UTF-8);
          - funções e variáveis do script devem ser local, menos iniciar e quadro.
        Responda SÓ com um bloco ```lua ... ``` com o script inteiro, sem explicações fora do bloco.
        """;

    /// <summary>O prompt no formato de conversa do Qwen (ChatML).</summary>
    public static string Prompt(string descricao, string? anterior = null, string? erro = null)
    {
        var sb = new StringBuilder();
        sb.Append("<|im_start|>system\n").Append(Regras.Trim()).Append("<|im_end|>\n<|im_start|>user\n");
        sb.Append("Escreva o scripts/jogo.lua para: ").Append(descricao.Trim()).Append('\n');
        if (anterior != null)
        {
            sb.Append("\nEste script deu erro na conferência:\n```lua\n").Append(anterior.Trim()).Append("\n```\nErro: ").Append(erro?.Trim()).Append("\nCorrija e mande o script inteiro.\n");
        }
        sb.Append("<|im_end|>\n<|im_start|>assistant\n");
        return sb.ToString();
    }

    /// <summary>O Lua da resposta: o 1º bloco ```lua (ou ``` sem nome); sem bloco, o texto inteiro.</summary>
    public static string ExtrairLua(string resposta)
    {
        string t = resposta.Replace("[end of text]", "", StringComparison.Ordinal).Replace("<|im_end|>", "", StringComparison.Ordinal);
        Match m = Regex.Match(t, "```(?:lua)?[ \\t]*\\r?\\n(.*?)```", RegexOptions.Singleline);
        if (!m.Success) m = Regex.Match(t, "```(?:lua)?[ \\t]*\\r?\\n(.*)$", RegexOptions.Singleline); // a resposta parou no meio do bloco
        string s = (m.Success ? m.Groups[1].Value : t).Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        return s + "\n";
    }

    /// <summary>Confere o script no Lua do PC (o validar.lua). Devolve (ok, a linha do validador).</summary>
    public async Task<(bool Ok, string Linha)> Conferir(string script, CancellationToken ct = default)
    {
        string tmp = Path.Combine(Path.GetTempPath(), "ps2_jogo_" + Guid.NewGuid().ToString("N")[..8] + ".lua");
        await File.WriteAllTextAsync(tmp, script, new UTF8Encoding(false), ct).ConfigureAwait(false);
        try
        {
            IaExecucao r = await _x.RodarAsync(LuaPc, [Validador, tmp, "300"], null, TimeSpan.FromSeconds(60), ct).ConfigureAwait(false);
            string linha = (r.Texto + "\n" + r.Erros).Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("VALIDO", StringComparison.Ordinal) || l.StartsWith("ERRO", StringComparison.Ordinal))
                           ?? (r.Estourou ? "ERRO a conferência passou de 60 s" : "ERRO o validador não respondeu: " + r.Erros.Trim());
            return (r.Saida == 0 && linha.StartsWith("VALIDO", StringComparison.Ordinal), linha.Replace(tmp, "scripts/jogo.lua", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(tmp);
        }
    }

    /// <summary>Uma resposta do modelo para o prompt (ChatML), pelo llama.cpp; a semente muda a cada tentativa. CP8 reusa.</summary>
    public Task<IaExecucao> Responder(string prompt, int tentativa, CancellationToken ct = default)
    {
        string ngl = _ia.PerfilHardware == "cpu" ? "0" : "99";
        var args = new List<string> { "-m", ArquivoModelo, "-p", prompt, "-n", "1500", "-c", "8192", "-no-cnv", "--no-display-prompt",
             "--temp", "0.2", "-s", (1234 + tentativa).ToString(CultureInfo.InvariantCulture), "-ngl", ngl };
        if (ModeloUsado == Modelo30) args.AddRange(["--n-cpu-moe", CamadasNaRam.ToString(CultureInfo.InvariantCulture)]);
        return _x.RodarAsync(_ia.Llama, args, null, TimeSpan.FromMinutes(8), ct);
    }

    /// <summary>Gera o script para a descrição, conferindo e pedindo correção até <see cref="Tentativas"/> vezes.</summary>
    public async Task<Ps2ScriptGerado> Gerar(string descricao, Action<string>? progresso = null, CancellationToken ct = default)
    {
        var log = new List<string>();
        void Diz(string s)
        {
            log.Add(s);
            progresso?.Invoke(s);
        }
        List<string> falta = Falta();
        if (falta.Count > 0)
        {
            Diz("Falta: " + string.Join("; ", falta));
            return new Ps2ScriptGerado(false, "", "ERRO falta: " + string.Join("; ", falta), 0, log);
        }
        if (string.IsNullOrWhiteSpace(descricao)) return new Ps2ScriptGerado(false, "", "ERRO descreva o que o script deve fazer", 0, log);
        string? anterior = null, erro = null, script = "", linha = "";
        for (int t = 1; t <= Tentativas; t++)
        {
            Diz($"Tentativa {t}: o {NomeModelo} está escrevendo o script...");
            IaExecucao r = await Responder(Prompt(descricao, anterior, erro), t, ct).ConfigureAwait(false);
            if (r.Saida != 0 || r.Estourou)
            {
                Diz($"O llama.cpp falhou ({r.Saida}{(r.Estourou ? ", passou do prazo" : "")}): {string.Join(" ", r.Erros.Split('\n').TakeLast(3))}");
                return new Ps2ScriptGerado(false, script, "ERRO o llama.cpp falhou", t, log);
            }
            script = ExtrairLua(r.Texto);
            (bool ok, linha) = await Conferir(script, ct).ConfigureAwait(false);
            Diz($"Conferência no Lua do PC: {linha}");
            if (ok) return new Ps2ScriptGerado(true, script, linha, t, log);
            anterior = script;
            erro = linha;
        }
        return new Ps2ScriptGerado(false, script, linha, Tentativas, log);
    }
}
