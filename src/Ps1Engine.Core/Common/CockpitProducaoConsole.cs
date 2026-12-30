using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.Common;

public enum PlataformaConsole
{
    Ps1,
    Ps2
}

public enum NivelSaude
{
    Ok,
    Alerta,
    Critico
}

public sealed record MetricaSilicio(
    string Nome,
    double Usado,
    double Limite,
    string Unidade,
    NivelSaude Nivel,
    string Resumo,
    string DicaHardware,
    string AbaDestino);

public sealed record AcaoRapidaCockpit(
    string Titulo,
    string Descricao,
    NivelSaude Nivel,
    string AbaDestino);

public sealed record PresetHardwareConsole(
    string Id,
    PlataformaConsole Plataforma,
    string Nome,
    string Resumo,
    string DetalhesTecnicos);

public sealed record RelatorioCockpitConsole(
    PlataformaConsole Plataforma,
    string NomeProjeto,
    string PastaProjeto,
    int PontuacaoProntidao,
    string Veredito,
    IReadOnlyList<MetricaSilicio> Metricas,
    IReadOnlyList<AcaoRapidaCockpit> Acoes,
    IReadOnlyList<PresetHardwareConsole> Presets,
    string BriefingIaMarkdown,
    DateTimeOffset GeradoEmUtc);

/// <summary>
/// Cockpit unificado de produção (Manual + Assistido por IA) para PlayStation 1 e PlayStation 2.
/// Lê somente dados reais do projeto em disco, confronta com os limites físicos do silício
/// (PS1: R3000A 2 MB, VRAM 1 MB, SPU 512 KB, GTE OT 4096; PS2: EE 32 MB, GS eDRAM 4 MB 16/32-bit, VU1 16 KB, SPU2 2 MB)
/// e exporta um Briefing de Silício pronto para orientar qualquer desenvolvedor ou agente de IA.
/// </summary>
public static class CockpitProducaoConsole
{
    private static readonly JsonSerializerOptions s_jsonIndented = new() { WriteIndented = true };

    public static IReadOnlyList<PresetHardwareConsole> PresetsPs1() =>
    [
        new(
            "ps1_terror_30",
            PlataformaConsole.Ps1,
            "Sobrevivência / Terror 3D (320×240 · 30 FPS)",
            "Neblina GTE ativa, texturas 4bpp/8bpp econômicas e teto de 900 triângulos por sala.",
            "Resolução 320×240 dupla (307 KB FB), ~512 KB livres para páginas de textura CLUT, subdivisão anti-warping na GTE."),
        new(
            "ps1_acao_60",
            PlataformaConsole.Ps1,
            "Ação / Plataforma 3D (320×240 · 60 FPS)",
            "Geometria enxuta (≤ 500 triângulos/sala), Gouraud rápido em Q12 e máxima folga de quadros.",
            "Foco em 16,6 ms/quadro, zero stalls na Ordering Table de 4096 entradas e áudio ADPCM VAG compacto."),
        new(
            "ps1_2d_arcade",
            PlataformaConsole.Ps1,
            "2D Pixel Art / Arcade (320×240 · 60 FPS)",
            "Atlas de sprites 4bpp/8bpp com paletas CLUT dedicadas e streaming SPU de baixa latência.",
            "Ideal para plataforma, top-down, luta e shmup usando libvektor_ps1_2d.a sem sobrecarga 3D.")
    ];

    public static IReadOnlyList<PresetHardwareConsole> PresetsPs2() =>
    [
        new(
            "ps2_16bit_vram",
            PlataformaConsole.Ps2,
            "PS2 Alta VRAM (16-bit + Dither CRT · VU1 · ~2,4 MB Texturas)",
            "Libera +1,7 MB extras na GS eDRAM ativando PSMCT16 + Dither 4×4 e pipeline completo na VU1.",
            "desenho=vu1, tela=16, texturas=auto, recorte=vu1, skinNaBorda=vu1. Recomendado para mapas densos e realistas."),
        new(
            "ps2_32bit_cinema",
            PlataformaConsole.Ps2,
            "PS2 Cinemático / Noir (32-bit · VU1 · PRT + Neblina em Fatias)",
            "Cores plenas de 32 bits com iluminação indireta PRT assada, reflexos rasantes e ~736 KB residentes na GS.",
            "desenho=vu1, tela=32, texturas=auto, recorte=vu1, skinNaBorda=vu1. Ideal para interiores selados por portais."),
        new(
            "ps2_60fps_arena",
            PlataformaConsole.Ps2,
            "PS2 Ação 60 FPS / Mundo Aberto (16-bit · VU1 1024 KB · 4-bit CLUT)",
            "Cadeia DMA/VIF expandida para 1024 KB, texturas 4bpp (dobro de capacidade) e margem >25% no EE.",
            "desenho=vu1, tela=16, pacoteVu1Kb=1024, texturas=4bits, recorte=vu1, skinNaBorda=vu1.")
    ];

    public static RelatorioCockpitConsole AnalisarPs1(string projectDir, string? workspaceRoot = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDir);
        string fullDir = Path.GetFullPath(projectDir);
        string nome = Path.GetFileName(fullDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(nome)) nome = "ProjetoPS1";

        int salasCount = 0;
        int piorSalaTris = 0;
        int objetosTotal = 0;
        string worldPath = Path.Combine(fullDir, "world.json");
        if (File.Exists(worldPath))
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(worldPath));
                if (doc.RootElement.TryGetProperty("rooms", out JsonElement rooms) && rooms.ValueKind == JsonValueKind.Array)
                {
                    salasCount = rooms.GetArrayLength();
                    foreach (JsonElement room in rooms.EnumerateArray())
                    {
                        int roomObjs = room.TryGetProperty("objects", out JsonElement objs) && objs.ValueKind == JsonValueKind.Array
                            ? objs.GetArrayLength()
                            : 0;
                        objetosTotal += roomObjs;
                        int estTris = 24 + roomObjs * 64;
                        if (estTris > piorSalaTris) piorSalaTris = estTris;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                System.Diagnostics.Trace.TraceWarning($"[CockpitPS1] Falha ao ler world.json: {ex.Message}");
            }
        }

        Dictionary<uint, OrcamentoMedido.Sala> medidos = OrcamentoMedido.Load(fullDir);
        if (medidos.Count > 0)
        {
            int maxLinhas = medidos.Values.Max(s => s.ComLanterna);
            if (maxLinhas > piorSalaTris) piorSalaTris = maxLinhas;
        }

        // Mede apenas texturas de jogo em assets/textures (exclui splash/logo.tim e titulo.tim que não ficam residentes na VRAM durante o gameplay)
        string assetsDir = Path.Combine(fullDir, "assets");
        string texturesDir = Path.Combine(assetsDir, "textures");
        long timBytes = Directory.Exists(texturesDir)
            ? SomarArquivosPorExtensao(texturesDir, [".tim"], maxDepth: 2)
            : 0;
        long pngBytes = timBytes > 0
            ? 0
            : SomarArquivosPorExtensao(Directory.Exists(texturesDir) ? texturesDir : assetsDir, [".png", ".bmp"], maxDepth: 2);
        double vramUsadaKb = Math.Round((timBytes + pngBytes * 0.35) / 1024.0, 1);
        const double VramLimiteTexturasKb = 512.0; // 1024 KB total - ~307 KB double buffer 320x240 - CLUTs/fontes

        // Na SPU 512 KB entram apenas os efeitos ADPCM (.vag); WAVs grandes (CD-XA / música / intro) vão por streaming do CD-ROM!
        long vagBytes = SomarArquivosPorExtensao(assetsDir, [".vag"], maxDepth: 4);
        if (vagBytes == 0)
        {
            string sfxDir = Path.Combine(assetsDir, "sounds");
            vagBytes = (long)(SomarArquivosPorExtensao(sfxDir, [".wav"], maxDepth: 2) * 0.28);
        }
        double spuUsadaKb = Math.Round(vagBytes / 1024.0, 1);
        const double SpuLimiteKb = 512.0;

        long exeBytes = 0;
        foreach (string sub in new[] { "build", "output", "." })
        {
            string p = Path.Combine(fullDir, sub);
            if (!Directory.Exists(p)) continue;
            foreach (string f in Directory.EnumerateFiles(p, "*.exe", SearchOption.TopDirectoryOnly))
            {
                long len = new FileInfo(f).Length;
                if (len > exeBytes) exeBytes = len;
            }
        }
        double ramExeKb = exeBytes > 0 ? Math.Round(exeBytes / 1024.0, 1) : 192.0;
        const double RamSeguraKb = 1536.0; // 2048 KB total - kernel BIOS 64 KB - stack/OT/buffers

        const double LimiteTrisSala = 1200.0;
        var tm = new ToolchainManager(workspaceRoot);
        Ps1ToolchainReport tc = tm.CheckPs1();
        string? duck = ToolchainManager.FindDuckStation(workspaceRoot);

        var metricas = new List<MetricaSilicio>
        {
            CriarMetrica(
                "RAM Principal R3000A (Código + Dados)",
                ramExeKb,
                RamSeguraKb,
                "KB",
                exeBytes > 0 ? $"PS-EXE medido: {ramExeKb.ToString("0.#", CultureInfo.InvariantCulture)} KB (de 2.048 KB físicos)." : "Estimativa base pré-build (compile com F5 para medir o PS-EXE real).",
                "Mantenha zero malloc no laço do jogo e ponto fixo Q12/Q16.16 (zero float/double).",
                "build"),
            CriarMetrica(
                "VRAM de Texturas & CLUTs (1024×512)",
                vramUsadaKb,
                VramLimiteTexturasKb,
                "KB",
                $"Páginas estimadas após os 2 framebuffers de 320×240 (16-bit).",
                "Prefira texturas 4bpp (16 cores) e 8bpp (256 cores) alinhadas às páginas de 64×256 da GPU.",
                "vram"),
            CriarMetrica(
                "SPU Sound RAM (24 Vozes ADPCM .VAG)",
                spuUsadaKb,
                SpuLimiteKb,
                "KB",
                $"Amostras residentes no chip de som Sony SPU (limite físico rígido: 512 KB).",
                "Músicas longas devem ir por CD-XA / streaming; reserve os 512 KB da SPU para efeitos curtos.",
                "sons"),
            CriarMetrica(
                "Orçamento GTE / Pior Sala (Triângulos)",
                piorSalaTris,
                LimiteTrisSala,
                "tris",
                salasCount > 0 ? $"{salasCount} sala(s) e {objetosTotal} objeto(s) no grafo do mundo." : "Nenhuma sala pesada detectada ainda.",
                "Subdivida pisos e paredes próximos da câmera para eliminar deformação afim (texture warping) na GTE.",
                "mundo")
        };

        var acoes = new List<AcaoRapidaCockpit>();
        if (!tc.Ready)
        {
            string faltando = string.Join(", ", tc.All.Where(t => !t.Ok).Select(t => t.Name));
            acoes.Add(new AcaoRapidaCockpit(
                "Configurar Toolchain MIPS PS1",
                $"Ferramentas ausentes ou inacessíveis: {faltando}. Abra o Diagnóstico Lite para verificar caminhos.",
                NivelSaude.Critico,
                "diagnostico"));
        }
        if (duck == null)
        {
            acoes.Add(new AcaoRapidaCockpit(
                "Apontar Emulador DuckStation",
                "DuckStation não localizado automaticamente. Configure em Preferências ou instale duckstation-qt.",
                NivelSaude.Alerta,
                "preferencias"));
        }
        foreach (MetricaSilicio m in metricas.Where(x => x.Nivel != NivelSaude.Ok))
        {
            acoes.Add(new AcaoRapidaCockpit(
                $"Otimizar {m.Nome}",
                $"{m.Resumo} {m.DicaHardware}",
                m.Nivel,
                m.AbaDestino));
        }
        if (acoes.Count == 0)
        {
            acoes.Add(new AcaoRapidaCockpit(
                "Pronto para Compilar & Testar (F5)",
                "Todos os orçamentos de silício do PS1 estão com margem saudável para produção manual ou com IA.",
                NivelSaude.Ok,
                "jogar"));
        }

        int score = CalcularPontuacao(metricas, tc.Ready ? 0 : 1, duck == null ? 1 : 0);
        string veredito = score >= 85
            ? "Silício PS1 saudável: folga excelente de RAM, VRAM, SPU e GTE."
            : score >= 60
                ? "Atenção aos alertas de orçamento ou ferramentas antes de fechar o CD-ROM."
                : "Orçamento crítico ou toolchain pendente: corrija os itens destacados.";

        string briefing = GerarBriefingMarkdown(PlataformaConsole.Ps1, nome, fullDir, score, veredito, metricas, acoes, extraPs2: null);
        return new RelatorioCockpitConsole(
            PlataformaConsole.Ps1,
            nome,
            fullDir,
            score,
            veredito,
            metricas,
            acoes,
            PresetsPs1(),
            briefing,
            DateTimeOffset.UtcNow);
    }

    public static RelatorioCockpitConsole AnalisarPs2(string projectDir, string? repoRoot = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDir);
        string fullDir = Path.GetFullPath(projectDir);
        Ps2ProjetoInfo? info = Ps2Projeto.Info(fullDir);
        string nome = !string.IsNullOrWhiteSpace(info?.Nome)
            ? info.Nome
            : Path.GetFileName(fullDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(nome)) nome = "ProjetoPS2";

        string telaBits = string.Equals(info?.Tela?.Trim(), "16", StringComparison.Ordinal) ? "16" : "32";
        string desenho = info?.Desenho ?? "vu1";

        List<GastoModelo> modelos = [];
        List<SalaCena> salas = [];
        List<PontoSpawn> spawns = [];
        List<string> recusas = [];
        int sonsBytes = 0;

        if (Directory.Exists(fullDir) && Ps2Projeto.EhPs2(fullDir))
        {
            modelos = Ps2Orcamento.Modelos(fullDir);
            salas = Ps2Cena.Ler(fullDir);
            spawns = Ps2Spawns.Ler(fullDir);
            recusas = Ps2Orcamento.Recusas(fullDir);
            sonsBytes = Ps2Projeto.ColetarSons(fullDir, []).Sum(s => s.Apcm.Length);
        }

        int piorSalaVerts = 0;
        int piorSalaCaixas = 0;
        int piorSalaSpawns = 0;
        string nomePiorSala = "(nenhuma)";
        var porNome = modelos.GroupBy(m => m.Nome).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (SalaCena s in salas)
        {
            int v = s.Objetos.Sum(o => porNome.TryGetValue(o.Modelo, out GastoModelo? g) ? g.Vertices : 0);
            int cx = s.Objetos.Where(o => o.Colide).Sum(o => porNome.TryGetValue(o.Modelo, out GastoModelo? g) ? g.Caixas : 1);
            int sp = spawns.Where(p => string.Equals(p.Sala, s.Nome, StringComparison.Ordinal)).Sum(p => Math.Max(0, p.Maximo));
            if (v >= piorSalaVerts)
            {
                piorSalaVerts = v;
                nomePiorSala = s.Nome;
            }
            if (cx > piorSalaCaixas) piorSalaCaixas = cx;
            if (sp > piorSalaSpawns) piorSalaSpawns = sp;
        }
        if (salas.Count == 0 && spawns.Count > 0)
        {
            piorSalaSpawns = spawns.Sum(p => Math.Max(0, p.Maximo));
        }

        double vramTexKb = Math.Round(modelos.Sum(m => m.BytesVram) / 1024.0, 1);
        double vramLivreGsKb = Math.Round(Ps2Orcamento.VramLivre(telaBits) / 1024.0, 1);
        double ramModelosKb = Math.Round(piorSalaVerts * Ps2Orcamento.BytesPorVertice / 1024.0, 1);
        double ramModelosLimKb = Math.Round(Ps2Projeto.MaxVertsModelos * Ps2Orcamento.BytesPorVertice / 1024.0, 1);
        double spu2Kb = Math.Round(sonsBytes / 1024.0, 1);
        double spu2LimKb = Math.Round(Ps2Projeto.SonsBytesMax / 1024.0, 1);

        Ps2EstadoProjeto estado = Directory.Exists(fullDir) && Ps2Projeto.EhPs2(fullDir)
            ? Ps2Prontidao.Calcular(fullDir)
            : new Ps2EstadoProjeto(new Dictionary<string, Ps2Sinal>(), [], null);

        string raizEfetiva = repoRoot ?? Ps2Ferramentas.ResolverLiteHome() ?? WorkspaceLocator.FindRoot() ?? AppContext.BaseDirectory;
        var ferr = new Ps2Ferramentas(raizEfetiva);
        List<Ps2Ferramenta> stFerr = ferr.Status();
        int ferrFaltando = stFerr.Count(f => !f.Pronta);

        var metricas = new List<MetricaSilicio>
        {
            CriarMetrica(
                $"GS eDRAM Texturas (Tela {telaBits}-bit)",
                vramTexKb,
                vramLivreGsKb,
                "KB",
                telaBits == "16"
                    ? "Tela 16-bit ativa: ~2.457 KB livres para atlas/CLUTs nos 4 MB do GS."
                    : "Tela 32-bit ativa: sobram ~736 KB residentes (troque para 16-bit + Dither CRT para ganhar +1,7 MB!).",
                "Use bin-packing determinístico de páginas de 8 KB e texturas 4bpp/8bpp com CLUT.",
                "AbaHardware"),
            CriarMetrica(
                $"VU1 & Geometria (Pior Sala: {nomePiorSala})",
                piorSalaVerts,
                Ps2Projeto.MaxVertsModelos,
                "vértices",
                $"Pipeline ativo: {desenho.ToUpperInvariant()} · {modelos.Count} modelo(s) único(s) no projeto.",
                "Prefira Vertex AO/PRT pré-assado na VU1 + HLOD/portais para manter 60 FPS com margem livre >25%.",
                "AbaMundo"),
            CriarMetrica(
                "EE RAM de Objetos & Arenas (32 MB)",
                ramModelosKb,
                ramModelosLimKb,
                "KB",
                "Alocação determinística em arenas alinhadas a 128B (zero malloc no laço do quadro).",
                "Empacote cenas grandes em .vktpak (seções 128B / QWC 16B) para streaming DMA sem cópia.",
                "AbaProjeto"),
            CriarMetrica(
                "SPU2 Áudio ADPCM (2 MB Físicos)",
                spu2Kb,
                spu2LimKb,
                "KB",
                "Amostras ADPCM residentes para mistura por hardware + reverb nativo da SPU2.",
                "Use loops alinhados a blocos ADPCM de 16 bytes sem clique e oclusão acústica leve.",
                "AbaSom"),
            CriarMetrica(
                "Colisão Simplificada EE (Caixas/Sala)",
                piorSalaCaixas,
                Ps2LuzAssada.CaixasMax,
                "caixas",
                "Limite de 72 caixas AABB por sala para teste instantâneo no EE sem testar triângulos visuais.",
                "Separe sempre a malha visual detalhada da caixa de colisão enxuta.",
                "AbaMundo"),
            CriarMetrica(
                "Entidades / Spawns Simultâneos (EE/VU1)",
                piorSalaSpawns,
                Ps2Spawns.EntidadesMax,
                "entidades",
                $"Limite físico da engine: {Ps2Spawns.EntidadesMax} entidades ativas (alerta de custo acima de {Ps2Spawns.AvisoCusto}).",
                "Use gatilho por proximidade/onda para manter até 20 entidades vivas e 60 FPS estáveis.",
                "AbaMundo")
        };

        var acoes = new List<AcaoRapidaCockpit>();
        if (ferrFaltando > 0)
        {
            string nomesFalta = string.Join(", ", stFerr.Where(f => !f.Pronta).Select(f => f.Nome));
            acoes.Add(new AcaoRapidaCockpit(
                "Verificar Toolchain ps2dev / Emulador Play!",
                $"Itens pendentes no ambiente atual: {nomesFalta}.",
                NivelSaude.Alerta,
                "AbaProjeto"));
        }
        foreach (string rec in recusas.Take(4))
        {
            acoes.Add(new AcaoRapidaCockpit(
                "Resolver Estouro de Orçamento de Entrega",
                rec,
                NivelSaude.Critico,
                "AbaHardware"));
        }
        foreach (Ps2Pendencia pend in estado.Pendencias.Where(p => p.Sinal != Ps2Sinal.Feito).Take(4))
        {
            acoes.Add(new AcaoRapidaCockpit(
                pend.Sinal == Ps2Sinal.Erro ? "Corrigir Erro do Projeto" : "Concluir Etapa Pendente",
                pend.Texto,
                pend.Sinal == Ps2Sinal.Erro ? NivelSaude.Critico : NivelSaude.Alerta,
                pend.Aba));
        }
        if (telaBits == "32" && vramTexKb > 500)
        {
            acoes.Add(new AcaoRapidaCockpit(
                "Liberar +1,7 MB de VRAM com Perfil 16-bit + Dither CRT",
                "Suas texturas estão próximas dos 736 KB do modo 32-bit. Aplique o perfil 'PS2 Alta VRAM (16-bit)' com 1 clique.",
                NivelSaude.Alerta,
                "AbaProjeto"));
        }
        if (acoes.Count == 0)
        {
            acoes.Add(new AcaoRapidaCockpit(
                "Pronto para Jogar / Gerar ISO de Entrega (PS2_ENTREGA)",
                "Orçamentos de EE, VU1, GS 4 MB e SPU2 aprovados com folga para cenários detalhados.",
                NivelSaude.Ok,
                "AbaTestar"));
        }

        int errosEstado = recusas.Count + estado.Pendencias.Count(p => p.Sinal == Ps2Sinal.Erro);
        int avisosEstado = estado.Pendencias.Count(p => p.Sinal == Ps2Sinal.Falta);
        int score = CalcularPontuacao(metricas, errosEstado, avisosEstado);
        string veredito = score >= 85
            ? "Silício PS2 otimizado: EE, VU1, GS 4 MB e SPU2 com ampla margem para cenas ultra detalhadas."
            : score >= 60
                ? "Projeto funcional com ajustes recomendados de VRAM/cena antes da ISO final."
                : "Há estouros de orçamento ou pendências críticas que impedem a ISO de entrega.";

        string extraPs2 =
            "- **Raytracing Híbrido PS2:** use **Bake PRT/SH1 + Rebote Difuso + Vertex AO no PC** (0 ciclos de raio na VU1) combinado com **≤ 64 raios coerentes/quadro no EE** (< 3% da CPU) para sombras de sonda e oclusão acústica SPU2.\n" +
            "- **ISO de Entrega:** toda ISO final compila obrigatoriamente em `PS2_ENTREGA` (sem autotestes de boot) com ID único `H<3-letras>_<3-digitos>.<2-digitos>`.";

        string briefing = GerarBriefingMarkdown(PlataformaConsole.Ps2, nome, fullDir, score, veredito, metricas, acoes, extraPs2);
        return new RelatorioCockpitConsole(
            PlataformaConsole.Ps2,
            nome,
            fullDir,
            score,
            veredito,
            metricas,
            acoes,
            PresetsPs2(),
            briefing,
            DateTimeOffset.UtcNow);
    }

    public static (bool Ok, string Mensagem) AplicarPreset(string projectDir, PlataformaConsole plataforma, string presetId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDir);
        ArgumentException.ThrowIfNullOrWhiteSpace(presetId);

        if (!Directory.Exists(projectDir))
            return (false, $"A pasta do projeto não existe: {projectDir}");

        try
        {
            if (plataforma == PlataformaConsole.Ps2)
            {
                string arq = Path.Combine(projectDir, Ps2ProjetoInfo.FileName);
                JsonObject raiz = File.Exists(arq)
                    ? (JsonNode.Parse(File.ReadAllText(arq)) as JsonObject ?? new JsonObject())
                    : new JsonObject();

                switch (presetId)
                {
                    case "ps2_16bit_vram":
                        raiz["desenho"] = "vu1";
                        raiz["tela"] = "16";
                        raiz["texturas"] = "auto";
                        raiz["recorte"] = "vu1";
                        raiz["skinNaBorda"] = "vu1";
                        break;
                    case "ps2_32bit_cinema":
                        raiz["desenho"] = "vu1";
                        raiz["tela"] = "32";
                        raiz["texturas"] = "auto";
                        raiz["recorte"] = "vu1";
                        raiz["skinNaBorda"] = "vu1";
                        break;
                    case "ps2_60fps_arena":
                        raiz["desenho"] = "vu1";
                        raiz["tela"] = "16";
                        raiz["pacoteVu1Kb"] = 1024;
                        raiz["texturas"] = "4bits";
                        raiz["recorte"] = "vu1";
                        raiz["skinNaBorda"] = "vu1";
                        break;
                    default:
                        return (false, $"Perfil PS2 desconhecido: {presetId}");
                }

                File.WriteAllText(arq, raiz.ToJsonString(s_jsonIndented), new UTF8Encoding(false));
                return (true, $"Perfil '{presetId}' gravado em ps2projeto.json preservando todos os dados do jogo.");
            }
            else
            {
                PresetHardwareConsole? preset = PresetsPs1().FirstOrDefault(p => p.Id == presetId);
                if (preset == null)
                    return (false, $"Perfil PS1 desconhecido: {presetId}");

                var nodo = new JsonObject
                {
                    ["presetId"] = preset.Id,
                    ["nome"] = preset.Nome,
                    ["resumo"] = preset.Resumo,
                    ["detalhes"] = preset.DetalhesTecnicos,
                    ["aplicadoEmUtc"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture)
                };
                string destino = Path.Combine(projectDir, "perfil_console.json");
                File.WriteAllText(destino, nodo.ToJsonString(s_jsonIndented), new UTF8Encoding(false));
                return (true, $"Perfil '{preset.Nome}' salvo em perfil_console.json.");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return (false, $"Falha ao aplicar perfil: {ex.Message}");
        }
    }

    public static string SalvarBriefingIaNoProjeto(RelatorioCockpitConsole relatorio)
    {
        ArgumentNullException.ThrowIfNull(relatorio);
        Directory.CreateDirectory(relatorio.PastaProjeto);
        string caminho = Path.Combine(relatorio.PastaProjeto, "briefing_ia_console.md");
        File.WriteAllText(caminho, relatorio.BriefingIaMarkdown, new UTF8Encoding(false));
        return caminho;
    }

    private static MetricaSilicio CriarMetrica(
        string nome,
        double usado,
        double limite,
        string unidade,
        string resumo,
        string dica,
        string aba)
    {
        double limSeguro = limite <= 0 ? 1.0 : limite;
        double ratio = usado / limSeguro;
        NivelSaude nivel = ratio > 1.0
            ? NivelSaude.Critico
            : ratio >= 0.80
                ? NivelSaude.Alerta
                : NivelSaude.Ok;
        return new MetricaSilicio(nome, usado, limite, unidade, nivel, resumo, dica, aba);
    }

    private static int CalcularPontuacao(IReadOnlyList<MetricaSilicio> metricas, int errosExtras, int avisosExtras)
    {
        int pts = 100;
        foreach (MetricaSilicio m in metricas)
        {
            if (m.Nivel == NivelSaude.Critico) pts -= 22;
            else if (m.Nivel == NivelSaude.Alerta) pts -= 8;
        }
        pts -= errosExtras * 15;
        pts -= avisosExtras * 5;
        return Math.Clamp(pts, 5, 100);
    }

    private static long SomarArquivosPorExtensao(string raiz, string[] extensoes, int maxDepth)
    {
        if (!Directory.Exists(raiz)) return 0;
        var set = new HashSet<string>(extensoes, StringComparer.OrdinalIgnoreCase);
        var opts = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            MaxRecursionDepth = maxDepth,
            IgnoreInaccessible = true
        };
        long soma = 0;
        try
        {
            foreach (string arq in Directory.EnumerateFiles(raiz, "*", opts))
            {
                if (set.Contains(Path.GetExtension(arq)))
                    soma += new FileInfo(arq).Length;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning($"[Cockpit] Leitura parcial em {raiz}: {ex.Message}");
        }
        return soma;
    }

    private static string GerarBriefingMarkdown(
        PlataformaConsole plat,
        string nome,
        string pasta,
        int score,
        string veredito,
        IReadOnlyList<MetricaSilicio> metricas,
        IReadOnlyList<AcaoRapidaCockpit> acoes,
        string? extraPs2)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        string consoleNome = plat == PlataformaConsole.Ps1 ? "PlayStation 1 (MIPS R3000A + GTE + SPU)" : "PlayStation 2 (Emotion Engine + VU1 + GS 4 MB + SPU2)";
        sb.AppendLine(ci, $"# Briefing Técnico de Silício (Manual + IA) — {nome}");
        sb.AppendLine();
        sb.AppendLine(ci, $"- **Console Alvo:** {consoleNome}");
        sb.AppendLine(ci, $"- **Pasta do Projeto:** `{pasta}`");
        sb.AppendLine(ci, $"- **Prontidão de Hardware:** **{score}%** — {veredito}");
        sb.AppendLine();
        sb.AppendLine("## 1. Orçamento Atual Medido no Disco");
        sb.AppendLine();
        sb.AppendLine("| Subsistema | Usado | Limite | Folga | Estado |");
        sb.AppendLine("|---|---:|---:|---:|---|");
        foreach (MetricaSilicio m in metricas)
        {
            double folga = Math.Max(0.0, m.Limite - m.Usado);
            string estadoTxt = m.Nivel switch
            {
                NivelSaude.Critico => "CRÍTICO (Estourou)",
                NivelSaude.Alerta => "ALERTA (>80%)",
                _ => "OK (Com margem)"
            };
            sb.AppendLine(ci, $"| {m.Nome} | {m.Usado:0.#} {m.Unidade} | {m.Limite:0.#} {m.Unidade} | {folga:0.#} {m.Unidade} | {estadoTxt} |");
        }
        sb.AppendLine();
        sb.AppendLine("## 2. Regras Inegociáveis do Silício para Geração de Código e Assets");
        sb.AppendLine();
        if (plat == PlataformaConsole.Ps1)
        {
            sb.AppendLine("- **Zero `float` / `double` no console:** toda matemática 3D/física deve usar ponto fixo Q12 (`4096 = 1.0`) ou Q16.16.");
            sb.AppendLine("- **Zero `malloc` no laço do jogo:** buffers estáticos ou pools pré-alocados dentro dos 2 MB de RAM.");
            sb.AppendLine("- **VRAM 1024×512 (1 MB):** texturas indexadas 4bpp (16 cores) ou 8bpp (256 cores) com CLUTs alinhadas; subdividir polígonos próximos para evitar affine texture warping na GTE.");
            sb.AppendLine("- **Áudio SPU 512 KB:** efeitos sonoros em ADPCM `.VAG` mono; trilhas longas via streaming CD-XA.");
        }
        else
        {
            sb.AppendLine("- **Zero `double` e zero `malloc` em runtime:** usar apenas `float` 32-bit (`-fsingle-precision-constant -Wdouble-promotion`) e as 5 Arenas alinhadas a 128 bytes nos 32 MB do EE.");
            sb.AppendLine("- **GS eDRAM 4 MB:** preferir texturas 4bpp/8bpp swizzled + CLUT e modo 16-bit com Dither CRT 4×4 quando precisar de ~2,4 MB livres de texturas.");
            sb.AppendLine("- **VU1 & Overdraw:** iluminação indireta pré-assada em PRT/SH1 + Vertex AO (zero custo de raio por pixel), portais/PVS em interiores e folhagem podada com anéis de HLOD em matas.");
            if (!string.IsNullOrWhiteSpace(extraPs2))
                sb.AppendLine(extraPs2);
        }
        sb.AppendLine();
        sb.AppendLine("## 3. Ações Prioritárias Recomendadas");
        sb.AppendLine();
        foreach (AcaoRapidaCockpit a in acoes)
        {
            sb.AppendLine(ci, $"- **[{a.Nivel}] {a.Titulo}:** {a.Descricao}");
        }
        return sb.ToString();
    }
}
