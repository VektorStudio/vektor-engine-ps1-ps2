using System.Text.Json.Nodes;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Cli;

/// <summary>
/// Os comandos da engine de PS2 (separados dos do PS1; projetos de PS2 ficam em <c>projects_ps2/</c>):
/// <list type="bullet">
/// <item><c>ps1cli ps2 status [--json]</c>: as ferramentas (ps2dev, DLLs, Play!, make) e o que falta;</item>
/// <item><c>ps1cli ps2 novo &lt;nome&gt; [--modelo modelo3d]</c>: projeto novo a partir de <c>engines/ps2/&lt;modelo&gt;</c>;</item>
/// <item><c>ps1cli ps2 build [projeto] [--json]</c>: gera os modelos da Produção IA e compila <c>build/jogo.elf</c>;</item>
/// <item><c>ps1cli ps2 iso [projeto]</c>: compila e grava o disco <c>build/jogo.iso</c> (ISO9660, boot pelo SYSTEM.CNF);</item>
/// <item><c>ps1cli ps2 iso-elf &lt;elf&gt; &lt;saida.iso&gt; [--nome X.ELF] [--volume NOME] [--arquivo DISCO=arquivo]...</c>: a ISO de um ELF
/// pronto (a bancada de diagnóstico, BC5);</item>
/// <item><c>ps1cli ps2 entrega [projeto] [--teste] [--sem-build] [--id ABCD_123.45]</c>: a entrega para o console (com --teste, a versão de
/// teste só pela aba Apps, com o FPS na tela e o relatório no pendrive): o build sem os autotestes
/// (ENTREGA=sim), a ISO com o ID do jogo em <c>entrega/OPL/DVD/&lt;ID&gt;.&lt;Nome&gt;.iso</c> e a pasta da aba Apps em
/// <c>entrega/OPL/APPS</c>; <c>--id</c> grava o ID escolhido no projeto antes (GID3);</item>
/// <item><c>ps1cli ps2 id [projeto] [ABCD_123.45 | --sortear | --limpar]</c>: mostra, escolhe, sorteia ou apaga o ID do
/// jogo no disco (o campo <c>id</c> do ps2projeto.json, GID3; vazio, a próxima ISO sorteia e grava);</item>
/// <item><c>ps1cli ps2 opl [projeto] [--saida PASTA] [--sem-build]</c>: a pasta <c>APPS/&lt;NOME&gt;</c> da aba Apps do OPL (o ELF do
/// disco, o title.cfg e os arquivos da ISO, lidos ao lado do ELF; item 55 E6, <see cref="Ps2Opl"/>);</item>
/// <item><c>ps1cli ps2 recarregar [projeto] [--textura OBJETO]... [--vu1] [--vigiar [--segundos N]]</c> (F4: --vigiar manda sozinho a cada mudança): copia o scripts/jogo.lua para a pasta do ELF, de onde o jogo rodando pelo
/// ps2link o relê com L3 + R3 (sem reiniciar o PS2); com <c>--textura</c>, a textura do objeto em <c>build/texN.bin</c>, e com <c>--vu1</c>,
/// o <c>src/vu1.vsm</c> montado em <c>build/vu1.bin</c> (DT-103, <see cref="Ps2Recarga"/>);</item>
/// <item><c>ps1cli ps2 icone [projeto]</c>: gera o ícone 3D do save no navegador da BIOS (<see cref="Ps2Icone"/>);</item>
/// <item><c>ps1cli ps2 iso-teste [pasta] [--personagens projeto]</c>: a ISO de teste do console (um projeto limpo com tudo o que a engine tem;
/// com <c>--personagens</c>, o jogador e os atores .glb daquele projeto; <see cref="Ps2TesteConsole"/>);</item>
/// <item><c>ps1cli ps2 run [projeto] [--disco] [--seconds N] [--until MARCADOR] [--sem-build] [--abrir] [--json]</c>:
/// compila, roda no Play! (com <c>--disco</c>, dá boot pela ISO) e mostra os autotestes de <c>host:ps2engine.log</c>
/// (<c>--abrir</c> deixa o emulador aberto);</item>
/// <item><c>ps1cli ps2 importar &lt;modelo.dff&gt; [projeto] [--nome N] [--altura M]</c>: importa um modelo RenderWare;</item>
/// <item><c>ps1cli ps2 importar-rw &lt;personagem.dff&gt; [projeto] [--ator NOME]</c>: o personagem RenderWare com skin e os .anm
/// dele como o jogador ou um ator (item 37.5 do pacote ps2e);</item>
/// <item><c>ps1cli ps2 modelo-exato &lt;sessão&gt; [projeto] [--jogador | --ator NOME] [--ps1 PROJETO_PS1] [--sem-gerar]</c>: o Modelo 3D
/// exato da sessão do celular pela fotogrametria (item 57, ProgramPs2Exato.cs);</item>
/// <item><c>ps1cli ps2 modelagem osm|planta|relevo|reduzir ...</c>: a aba 🧱 Modelagem 3D pela linha de comando (ProgramPs2Modelagem.cs);</item>
/// <item><c>ps1cli ps2 compor &lt;nome&gt; [projeto] [--estilo E] ...</c>: o compositor de músicas (ProgramPs2Musica.cs, item 49i);</item>
/// <item><c>ps1cli ps2 fita gravar|repetir [projeto]</c>: gravar e repetir uma partida (ProgramPs2Fita.cs, item 49k);</item>
/// <item><c>ps1cli ps2 run ... --emulador pcsx2 [--rede] [--multitap]</c>: roda no PCSX2 em vez do Play! (precisa da BIOS do console;
/// <c>--multitap</c> liga o multitap na porta 1 com 4 controles, item 55 E3;
/// <c>--rede</c> usa a rede que o usuário ligou no PCSX2 dele, item 50c; <c>--rede-gate</c> usa a rede própria da
/// engine, Sockets no "Auto", só na pasta de dados dela, ES2);</item>
/// <item><c>ps1cli ps2 cartao &lt;imagem.ps2&gt; formatar | listar [pasta] | ler &lt;caminho&gt; &lt;saida&gt; | gravar &lt;caminho&gt; &lt;arquivo&gt; |
/// salvar &lt;nome&gt; &lt;dados&gt; | carregar &lt;nome&gt; &lt;saida&gt; | pasta &lt;caminho&gt; | apagar &lt;caminho&gt; | exportar &lt;pasta&gt; &lt;saida.psu&gt; | importar &lt;save.psu&gt;</c>: o cartão de memória
/// (as imagens <c>.ps2</c> do PCSX2; <c>salvar</c>/<c>carregar</c> usam o formato de save da engine, na pasta /PS2ENGINE); <c>pcsx2</c> no lugar da imagem é o cartão 1 da pasta de dados da engine;</item>
/// <item><c>ps1cli ps2 console preparar &lt;pasta&gt; --ip IP | cartao &lt;imagem.ps2&gt; --ip IP | enviar &lt;IP&gt; [projeto] | reiniciar &lt;IP&gt;</c>:
/// o jogo num PS2 de verdade pela rede (ps2link no console, ps2client no PC);</item>
/// <item><c>ps1cli ps2 atualizar-engine &lt;projeto&gt; [--aplicar]</c>: o código do modelo (engines/ps2) no projeto (ProgramEngine.cs, DT-125).</item>
/// <item><c>ps1cli ps2 tm2 info|png|de-png ...</c>: o TIM2 (.tm2) para PNG e de volta (ProgramPs2Tim2.cs, item 51b).</item>
/// <item><c>ps1cli ps2 terreno-gerar [projeto] [--semente S] ...</c>: o terreno por regra (ProgramPs2Terreno.cs, GP1).</item>
/// <item><c>ps1cli ps2 fundo &lt;projeto&gt; --cena C --camera x,y,z --alvo x,y,z --nome F01 [--larga] | fundo --conferir</c>: o fundo
/// pré-renderizado com câmera fixa (ProgramPs2Fundo.cs, HE17).</item>
/// <item><c>ps1cli ps2 servidor [--porta 27200] [--max-salas 25] [--paginas 10] [--tick 20] [--upnp] [--segundos S] [--json]</c>: o servidor do jogo online no PC (ProgramPs2Rede.cs, item 50b).</item>
/// <item><c>ps1cli ps2 analisador [--perfil casa|ruim|pedido52] [--perda %] [--banda KB/s] [--csv arq]</c>: o analisador de rede entre o jogo e o servidor (ProgramRegras.cs).</item>
/// <item><c>ps1cli ps2 falas-roda [projeto] [--voz pf_dora]</c>: as 8 falas da roda de frases da sala de espera pela voz da IA local (disco/VOZ/RODA1..8.VAG; DT-163).</item>
/// </list>
/// </summary>
public static partial class Program
{
    private static int ExecutePs2(string[] args, bool isJson)
    {
        string action = args.FirstOrDefault()?.ToLowerInvariant() ?? "status";
        string[] rest = args.Skip(1).ToArray();
        string? root = RepoRoot();
        if (action is "modelos-padrao" or "padrao")
        {
            string baseRoot = root ?? Ps2Ferramentas.ResolverLiteHome() ?? AppContext.BaseDirectory;
            string sub = rest.FirstOrDefault() ?? "listar";
            if (string.Equals(sub, "importar", StringComparison.OrdinalIgnoreCase) && rest.Length >= 3)
            {
                string id = rest[1];
                string projAlvo = Path.GetFullPath(rest[2]);
                int idxNome = Array.FindIndex(rest, a => string.Equals(a, "--nome", StringComparison.OrdinalIgnoreCase));
                string? nome = idxNome >= 0 && idxNome + 1 < rest.Length ? rest[idxNome + 1] : null;
                bool semOtim = rest.Contains("--sem-otimizar", StringComparer.OrdinalIgnoreCase);
                var (item, imp, rel) = Ps2ModelosPadrao.ImportarParaProjeto(projAlvo, id, nome, !semOtim, baseRoot);
                Console.WriteLine($"[PS2 MODELO PADRAO OK] {item.Id} -> {imp.Objeto.Nome} ({(rel != null ? rel.Resumo : $"{imp.Triangulos} tris")})");
                return 0;
            }
            var lista = Ps2ModelosPadrao.Listar(baseRoot);
            Console.WriteLine($"[PS2 MODELOS PADRAO] {lista.Count} modelo(s) em {Ps2ModelosPadrao.ResolverPasta(baseRoot)}");
            foreach (ModeloPadraoPs2 m in lista)
                Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"  - {m.Id,-24} [{m.Categoria}] ({m.Bytes / 1024.0:0.#} KB, perfil={m.PerfilSugerido}, <= {m.TriangulosAlvoPs2} tris)"));
            return 0;
        }
        if (action is "lowpoly" or "reduzir")
        {
            string? ValorFlag(string flag)
            {
                int idx = Array.FindIndex(rest, a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));
                return idx >= 0 && idx + 1 < rest.Length ? rest[idx + 1] : null;
            }
            bool EhValorDeFlag(int i) => i > 0 && rest[i - 1] is "--saida" or "--projeto" or "--nome" or "--perfil" or "--tris";
            string? entrada = rest.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && !EhValorDeFlag(i)).FirstOrDefault();
            if (string.IsNullOrWhiteSpace(entrada) || !File.Exists(entrada))
            {
                Console.Error.WriteLine("Uso: ps1cli ps2 lowpoly <arquivo.obj|fbx|glb|gltf|ply> [--saida <out.obj> | --projeto <dir>] [--nome <n>] [--perfil arma|acessorio|prop|personagem|predio|mapa] [--tris <N>] [--sem-quinas] [--sem-ao] [--lods]");
                return 2;
            }
            string perfil = ValorFlag("--perfil") ?? "prop";
            int? tris = int.TryParse(ValorFlag("--tris"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int tv) ? tv : null;
            var op = Ps1Engine.Core.Ps2.Modelagem.Ps2LowPolyConversor.OpcoesDoPerfil(
                perfil, tris,
                preservarQuinas: !rest.Contains("--sem-quinas", StringComparer.OrdinalIgnoreCase),
                assarAo: !rest.Contains("--sem-ao", StringComparer.OrdinalIgnoreCase),
                gerarLods: rest.Contains("--lods", StringComparer.OrdinalIgnoreCase));
            string? proj = ValorFlag("--projeto");
            string nome = ValorFlag("--nome") ?? Path.GetFileNameWithoutExtension(entrada);
            if (!string.IsNullOrWhiteSpace(proj))
            {
                var (rel, imp) = Ps1Engine.Core.Ps2.Modelagem.Ps2LowPolyConversor.ConverterEImportarParaProjeto(Path.GetFullPath(entrada), Path.GetFullPath(proj), nome, op);
                Console.WriteLine($"[PS2 LOWPOLY OK] {imp.Objeto.Nome}: {rel.Resumo}");
                return 0;
            }
            string saida = Path.GetFullPath(ValorFlag("--saida") ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(entrada)) ?? ".", nome + "_ps2_lowpoly.obj"));
            var relOut = Ps1Engine.Core.Ps2.Modelagem.Ps2LowPolyConversor.ConverterArquivo(Path.GetFullPath(entrada), saida, op);
            Console.WriteLine($"[PS2 LOWPOLY OK] {relOut.Resumo} -> {relOut.ArquivoSaida}");
            if (relOut.LodsGerados.Count > 0) Console.WriteLine($"[PS2 LODS OK] {string.Join(", ", relOut.LodsGerados)}");
            return 0;
        }
        if (action is "blinn" or "bump")
        {
            string baseRoot = root ?? Ps2Ferramentas.ResolverLiteHome() ?? AppContext.BaseDirectory;
            string? ValorFlag(string flag)
            {
                int idx = Array.FindIndex(rest, a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));
                return idx >= 0 && idx + 1 < rest.Length ? rest[idx + 1] : null;
            }
            bool EhValorDeFlag(int i) => i > 0 && rest[i - 1] is "--material" or "--textura" or "--forca" or "--brilho" or "--bump";
            string projAlvo = Path.GetFullPath(rest.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && !EhValorDeFlag(i)).FirstOrDefault()
                ?? Path.Combine(baseRoot, "projects_ps2", "MeuJogoPS2"));
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            string? mat = ValorFlag("--material");
            string? tex = ValorFlag("--textura");
            float? forca = float.TryParse(ValorFlag("--forca"), System.Globalization.NumberStyles.Float, ci, out float fv) ? fv : null;
            float? brilho = float.TryParse(ValorFlag("--brilho"), System.Globalization.NumberStyles.Float, ci, out float bv) ? bv : null;
            float? bump = float.TryParse(ValorFlag("--bump"), System.Globalization.NumberStyles.Float, ci, out float bu) ? bu : null;
            ResultadoBlinnBumpPs2 res = Ps2BlinnBump.ExportarPacoteProjeto(projAlvo, mat, tex, forca, brilho, bump);
            Console.WriteLine(string.Create(ci, $"[PS2 BLINN+BUMP OK] matcap={res.LadoMatcap}x{res.LadoMatcap} ({res.BytesVramMatcap / 1024} KB VRAM GS) -> {res.CaminhoMatcapPng}"));
            if (res.CaminhoNormalPng != null)
                Console.WriteLine($"[PS2 NORMAL MAP OK] Sobel 3x3 toroidal -> {res.CaminhoNormalPng}");
            Console.WriteLine($"[PS2 HEADER C99 OK] {res.CaminhoHeaderC99}");
            return 0;
        }
        if (action is "world-bake" or "chunks")
        {
            string baseRoot = root ?? Ps2Ferramentas.ResolverLiteHome() ?? AppContext.BaseDirectory;
            string? ValorFlag(string flag)
            {
                int idx = Array.FindIndex(rest, a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));
                return idx >= 0 && idx + 1 < rest.Length ? rest[idx + 1] : null;
            }
            bool EhValorDeFlag(int i) => i > 0 && rest[i - 1] is "--saida" or "--chunk" or "--dist-vis" or "--dist-hlod";
            string projAlvo = Path.GetFullPath(rest.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && !EhValorDeFlag(i)).FirstOrDefault()
                ?? Path.Combine(baseRoot, "projects_ps2", "MeuJogoPS2"));
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var op = new OpcoesWorldBaker();
            if (float.TryParse(ValorFlag("--chunk"), System.Globalization.NumberStyles.Float, ci, out float ch)) op.TamanhoChunkMetros = ch;
            if (float.TryParse(ValorFlag("--dist-vis"), System.Globalization.NumberStyles.Float, ci, out float dv)) op.DistanciaVisivelMetros = dv;
            if (float.TryParse(ValorFlag("--dist-hlod"), System.Globalization.NumberStyles.Float, ci, out float dh)) op.DistanciaHlodMetros = dh;
            string? saida = ValorFlag("--saida");
            ResultadoWorldBaker wb = Ps2WorldBaker.AssarProjetoPs2(projAlvo, saida != null ? Path.GetFullPath(saida) : null, op);
            Console.WriteLine(string.Create(ci,
                $"[PS2 WORLD-BAKE OK] chunks={wb.Chunks.Count} PVS(vis={wb.ParesVisiveis}, blk={wb.ParesBloqueados}/{wb.ParesTotais}) HLOD=-{wb.ReducaoHlodPercentual:0.0}% ({wb.TriangulosEntrada}->{wb.TriangulosTotalHlod} tris)"));
            Console.WriteLine($"  manifesto: {wb.CaminhoManifestoJson}");
            Console.WriteLine($"  lua pvs:   {wb.CaminhoLuaHelper}");
            foreach (string al in wb.Alertas) Console.WriteLine("  ! " + al);
            return 0;
        }
        if (action is "controles" or "controls")
        {
            string baseRoot = root ?? Ps2Ferramentas.ResolverLiteHome() ?? AppContext.BaseDirectory;
            string? ValorFlag(string flag)
            {
                int idx = Array.FindIndex(rest, a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));
                return idx >= 0 && idx + 1 < rest.Length ? rest[idx + 1] : null;
            }
            bool EhValorDeFlag(int i) => i > 0 && rest[i - 1] is "--curva";
            string projAlvo = Path.GetFullPath(rest.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && !EhValorDeFlag(i)).FirstOrDefault()
                ?? Path.Combine(baseRoot, "projects_ps2", "MeuJogoPS2"));
            bool invY = rest.Contains("--inverter-y", StringComparer.OrdinalIgnoreCase);
            float curva = float.TryParse(ValorFlag("--curva"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float cv) ? cv : 1.6f;
            string luaPath = Ps2Controles.ExportarParaProjeto(projAlvo, invY, curva);
            Console.WriteLine($"[PS2 CONTROLES OK] paridade controls.json -> {luaPath} (inverterY={invY}, curva={curva.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)})");
            return 0;
        }
        if (action is "realismo" or "cockpit")
        {
            string baseRoot = root ?? Ps2Ferramentas.ResolverLiteHome() ?? AppContext.BaseDirectory;
            string projAlvo = Path.GetFullPath(rest.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).FirstOrDefault()
                ?? Path.Combine(baseRoot, "projects_ps2", "MeuJogoPS2"));
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var relCockpit = Ps1Engine.Core.Common.CockpitProducaoConsole.AnalisarPs2(projAlvo, baseRoot);
            var aud = Ps2RealismoEngine.AuditarBiomasEArenas32Mb(projAlvo);
            Console.WriteLine(string.Create(ci, $"[PS2 COCKPIT] {relCockpit.NomeProjeto}: prontidão={relCockpit.PontuacaoProntidao}% | {relCockpit.Veredito}"));
            Console.WriteLine(string.Create(ci, $"[PS2 RAYTRACING] {aud.Raytracing.VereditoTecnico}"));
            Console.WriteLine(string.Create(ci, $"[PS2 VRAM 4MB] {aud.VramGs.Resumo}"));
            if (rest.Contains("--bake", StringComparer.OrdinalIgnoreCase) || rest.Contains("--tudo", StringComparer.OrdinalIgnoreCase))
            {
                ResultadoBakePrtPs2 bake = Ps2RealismoEngine.AssarIluminacaoPrtRaytracing(projAlvo);
                Console.WriteLine(string.Create(ci, $"[PS2 GI PRT OK] sondas={bake.SondasGeradas} raios={bake.RaiosTracadosTotal} AO={bake.AoMedioGlobal:0.000} -> {bake.CaminhoHeaderC99}"));
            }
            if (rest.Contains("--vktpak", StringComparer.OrdinalIgnoreCase) || rest.Contains("--tudo", StringComparer.OrdinalIgnoreCase))
            {
                ResultadoVktPak pak = Ps2RealismoEngine.CompilarVktPak(projAlvo);
                Console.WriteLine(string.Create(ci, $"[PS2 VKTPAK OK] {pak.TotalBytes} B (128B/16B QWC) secoes={pak.Secoes} CRC32=0x{pak.Crc32:X8} -> {pak.CaminhoArquivo}"));
            }
            if (rest.Contains("--vram-png", StringComparer.OrdinalIgnoreCase) || rest.Contains("--tudo", StringComparer.OrdinalIgnoreCase))
            {
                string png = Ps2RealismoEngine.RenderizarMapaVramPng(aud.VramGs, Path.Combine(projAlvo, "build", "mapa_vram_gs_4mb.png"));
                Console.WriteLine($"[PS2 VRAM PNG OK] {png}");
            }
            if (rest.Contains("--briefing", StringComparer.OrdinalIgnoreCase) || rest.Contains("--tudo", StringComparer.OrdinalIgnoreCase))
            {
                string md = Ps1Engine.Core.Common.CockpitProducaoConsole.SalvarBriefingIaNoProjeto(relCockpit);
                Console.WriteLine($"[PS2 BRIEFING IA OK] {md}");
            }
            if (rest.Contains("--blinn", StringComparer.OrdinalIgnoreCase) || rest.Contains("--tudo", StringComparer.OrdinalIgnoreCase))
            {
                ResultadoBlinnBumpPs2 bb = Ps2BlinnBump.ExportarPacoteProjeto(projAlvo, "parede_umida_noir");
                Console.WriteLine(string.Create(ci, $"[PS2 BLINN+BUMP OK] matcap={bb.LadoMatcap}x{bb.LadoMatcap} ({bb.BytesVramMatcap / 1024} KB VRAM GS) -> {bb.CaminhoMatcapPng}"));
            }
            return 0;
        }
        if (root == null)
        {
            Console.Error.WriteLine("Rode dentro do repositório (a pasta com tools/verify).");
            return 2;
        }
        var f = new Ps2Ferramentas(root);
        string Projeto() => Path.GetFullPath(rest.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && !IsValueOf(rest, i)).FirstOrDefault()
                                             ?? Path.Combine(root, "projects_ps2", "MeuJogoPS2"));
        switch (action)
        {
            case "status":
            {
                List<Ps2Ferramenta> st = f.Status();
                if (isJson)
                {
                    var arr = new JsonArray();
                    foreach (Ps2Ferramenta s in st) arr.Add(new JsonObject { ["nome"] = s.Nome, ["caminho"] = s.Caminho, ["pronta"] = s.Pronta, ["detalhe"] = s.Detalhe });
                    var opc = new JsonArray();
                    foreach (Ps2Ferramenta s in f.Opcionais()) opc.Add(new JsonObject { ["nome"] = s.Nome, ["caminho"] = s.Caminho, ["pronta"] = s.Pronta, ["detalhe"] = s.Detalhe });
                    Console.WriteLine(new JsonObject { ["command"] = "ps2 status", ["pronto"] = f.Pronto, ["ferramentas"] = arr, ["opcionais"] = opc }.ToJsonString(RunJson));
                }
                else
                {
                    foreach (Ps2Ferramenta s in st) Console.WriteLine($"[{(s.Pronta ? "OK" : "FALTA")}] {s.Nome}: {s.Detalhe}");
                    foreach (Ps2Ferramenta o in f.Opcionais()) Console.WriteLine($"[{(o.Pronta ? "OK" : "OPCIONAL")}] {o.Nome}: {o.Detalhe}");
                    Console.WriteLine(f.Pronto ? "[PS2 PRONTO]" : "[PS2 INCOMPLETO] rode: sh tools/ps2_setup/instalar.sh");
                }
                return f.Pronto ? 0 : 1;
            }
            case "orcamento":
            {
                // E2: o perfil do console medido (o ELF e o registro do último teste) no MAPA_DO_JOGO.md
                string projeto = Path.GetFullPath(rest.Length > 0 && !rest[0].StartsWith("--", StringComparison.Ordinal) ? rest[0] : Path.Combine(root, "projects_ps2", "MeuJogoPS2"));
                var medidas = Ps1Engine.Core.Build.PerfilMedido.Ps2(projeto);
                foreach (var (item, valor, fonte) in medidas) Console.WriteLine($"  {item}: {valor} ({fonte})");
                int n = Ps1Engine.Core.Build.PerfilMedido.Preencher(projeto, ps2: true);
                Console.WriteLine($"[PS2 ORCAMENTO] {n} linha(s) do perfil no {Ps1Engine.Core.Build.GddInicial.Mapa}");
                return medidas.Count > 0 ? 0 : 1;
            }
            case "novo":
            {
                string? nome = rest.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && !IsValueOf(rest, i)).FirstOrDefault();
                int mi = Array.FindIndex(rest, a => a.Equals("--modelo", StringComparison.OrdinalIgnoreCase));
                string modelo = mi >= 0 && mi + 1 < rest.Length ? rest[mi + 1] : "modelo3d";
                int gi = Array.FindIndex(rest, a => a.Equals("--genero", StringComparison.OrdinalIgnoreCase));
                string? genero = gi >= 0 && gi + 1 < rest.Length ? rest[gi + 1].ToLowerInvariant() : null;
                if (nome == null || (genero != null && !Ps2Generos.Nomes.Contains(genero)))
                {
                    Console.Error.WriteLine($"Uso: ps1cli ps2 novo <nome> [--modelo modelo3d|modelo2d] [--genero {string.Join("|", Ps2Generos.Nomes)}]");
                    return 2;
                }
                try
                {
                    string dir = Ps2Projeto.Criar(f, Path.Combine(root, "projects_ps2"), nome, modelo);
                    // MJ11: o modelo de gênero (a fase de exemplo, o jogo.lua com o PERCURSO e o alvo de 30 fps)
                    if (genero != null) Console.WriteLine($"  gênero {Ps2Generos.Descricao(genero)}: {Ps2Generos.Aplicar(dir, genero)}");
                    Console.WriteLine($"[PS2 NOVO OK] {dir} (modelo: {modelo}). Próximo passo: ps1cli ps2 run {Path.GetRelativePath(root, dir)}");
                    return 0;
                }
                catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
                {
                    Console.Error.WriteLine("ERRO: " + ex.Message);
                    return 1;
                }
            }
            case "icone":
            {
                // o ícone 3D do save no navegador da BIOS (src/icone_ia.c): o personagem do projeto ou o cubo
                string projeto = Path.GetFullPath(rest.Length > 0 && !rest[0].StartsWith("--", StringComparison.Ordinal) ? rest[0] : Path.Combine(root, "projects_ps2", "MeuJogoPS2"));
                var problemas = new List<string>();
                int bytes = Ps2Icone.Gerar(projeto, problemas);
                foreach (string p in problemas) Console.WriteLine("  ! " + p);
                Console.WriteLine($"[PS2 ICONE OK] {Path.Combine(projeto, "src", "icone_ia.c")} ({bytes} bytes no JOGO.ICN)");
                return 0;
            }
            case "recarregar":
            {
                // a recarga do script pelo PC (item 16): copia scripts/jogo.lua para a pasta do ELF (o host: do ps2client);
                // no console, L3 + R3 lê de lá e troca o script sem reiniciar o PS2
                // DT-103: --textura <objeto> grava build/texN.bin (a textura avulsa) e --vu1 monta o src/vu1.vsm em build/vu1.bin;
                // L3 + R3 troca os dois junto com o script (Ps2Recarga)
                string projeto = Path.GetFullPath(rest.Length > 0 && !rest[0].StartsWith("--", StringComparison.Ordinal) ? rest[0] : Path.Combine(root, "projects_ps2", "MeuJogoPS2"));
                string origem = Path.Combine(projeto, "scripts", "jogo.lua"), pasta = Path.Combine(projeto, "build");
                var texturas = new List<string>();
                for (int i = 0; i + 1 < rest.Length; i++)
                    if (rest[i] == "--textura") texturas.Add(rest[i + 1]);
                bool vu1 = rest.Contains("--vu1");
                bool algo = texturas.Count > 0 || vu1;
                if (!File.Exists(origem) && !algo)
                {
                    Console.WriteLine($"[PS2 RECARREGAR FALHOU] não existe {origem}");
                    return 1;
                }
                Directory.CreateDirectory(pasta);
                var problemasR = new List<string>();
                if (File.Exists(origem))
                {
                    // MJ10: o script inteiro do build (o jogo.lua, os módulos e o Lua da cena, dos spawns e das fichas): mexer
                    // num JSON do projeto e recarregar troca também o que ele gera
                    var avisosR = new List<string>(); // (os avisos do script, como no build, não impedem a recarga)
                    File.WriteAllBytes(Path.Combine(pasta, "jogo.lua"), Ps2Projeto.ScriptCompleto(projeto, avisosR));
                    Console.WriteLine($"  script (com a cena, os spawns e as fichas dos JSON): {Path.Combine(pasta, "jogo.lua")}");
                    foreach (string a in avisosR) Console.WriteLine("  aviso: " + a);
                }
                foreach (string t in texturas)
                    if (Ps2Recarga.GravarTextura(projeto, t, problemasR) is { } arq) Console.WriteLine($"  textura \"{t}\": {arq}");
                if (vu1 && Ps2Recarga.GravarMicroprograma(f, projeto, problemasR) is { } bin) Console.WriteLine($"  microprograma da VU1: {bin}");
                foreach (string p in problemasR) Console.WriteLine("  ! " + p);
                if (problemasR.Count > 0)
                {
                    Console.WriteLine("[PS2 RECARREGAR FALHOU]");
                    return 1;
                }
                if (!rest.Contains("--vigiar"))
                {
                    Console.WriteLine($"[PS2 RECARREGAR OK] {pasta}: aperte L3 + R3 no jogo (rodando pelo ps2link) para trocar o que foi gravado");
                    return 0;
                }
                // F4: a recarga sozinha: olha os scripts e os JSON a cada segundo; quando mudam, grava e soma a marca que o jogo
                // de teste lê a cada 2 s (sem o L3 + R3). --segundos N para (o teste); sem ele, até o Ctrl+C
                int si = Array.IndexOf(rest, "--segundos");
                double limite = si >= 0 && si + 1 < rest.Length && double.TryParse(rest[si + 1], System.Globalization.CultureInfo.InvariantCulture, out double sv) ? sv : double.MaxValue;
                string assin = Ps2Recarga.Assinatura(projeto);
                Ps2Recarga.GravarEMarcar(projeto, []); // (a base: o jogo guarda o 1º número que vê)
                Console.WriteLine($"[PS2 RECARREGAR VIGIANDO] {projeto}: cada mudança nos scripts e nos JSON vai sozinha para o jogo (Ctrl+C para parar)");
                var relogio = System.Diagnostics.Stopwatch.StartNew();
                while (relogio.Elapsed.TotalSeconds < limite)
                {
                    Thread.Sleep(1000);
                    string agora = Ps2Recarga.Assinatura(projeto);
                    if (agora == assin) continue;
                    assin = agora;
                    var avisosV = new List<string>();
                    int n = Ps2Recarga.GravarEMarcar(projeto, avisosV);
                    Console.WriteLine("  " + DateTime.Now.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + $" mudou: gravado e marcado ({n}); o jogo troca em até 2 s");
                    foreach (string a in avisosV) Console.WriteLine("  aviso: " + a);
                }
                return 0;
            }
            case "personagem":
            {
                // só o src/personagem_ia.c do projeto (o "personagem" do ps2projeto.json ou o .glb de assets/personagem)
                string projeto = Path.GetFullPath(rest.Length > 0 && !rest[0].StartsWith("--", StringComparison.Ordinal) ? rest[0] : Path.Combine(root, "projects_ps2", "MeuJogoPS2"));
                var problemas = new List<string>();
                int verts = Ps2Personagem.Gerar(projeto, problemas);
                foreach (string p in problemas) Console.WriteLine("  ! " + p);
                Console.WriteLine($"[PS2 PERSONAGEM OK] {Path.Combine(projeto, "src", "personagem_ia.c")} ({verts / 3} triângulos)");
                return problemas.Count == 0 ? 0 : 1;
            }
            case "iso-elf":
            {
                // a ISO de um ELF pronto (BC5: a bancada de diagnóstico): ps1cli ps2 iso-elf <elf> <saida.iso> [--nome BANCADA.ELF]
                // [--volume BANCADA] [--arquivo CAMINHO_NO_DISCO=arquivo]... O SYSTEM.CNF (BOOT2, VER, VMODE NTSC) aponta para o ELF
                if (rest.Length < 2 || rest[0].StartsWith("--", StringComparison.Ordinal) || rest[1].StartsWith("--", StringComparison.Ordinal))
                {
                    Console.Error.WriteLine("USO: ps1cli ps2 iso-elf <elf> <saida.iso> [--nome BANCADA.ELF] [--volume NOME] [--arquivo DISCO=arquivo]...");
                    return 1;
                }
                string elfIso = Path.GetFullPath(rest[0]), saidaIso = Path.GetFullPath(rest[1]);
                string Opcao(string nome, string padrao)
                {
                    int i = Array.FindIndex(rest, a => a.Equals(nome, StringComparison.OrdinalIgnoreCase));
                    return i >= 0 && i + 1 < rest.Length ? rest[i + 1] : padrao;
                }
                var extras = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                try
                {
                    for (int i = 2; i < rest.Length; i++)
                    {
                        if (!rest[i].Equals("--arquivo", StringComparison.OrdinalIgnoreCase) || i + 1 >= rest.Length) continue;
                        string par = rest[++i];
                        int ig = par.IndexOf('=');
                        if (ig <= 0) throw new ArgumentException($"--arquivo '{par}': use CAMINHO_NO_DISCO=arquivo");
                        extras[par[..ig].Replace('\\', '/')] = File.ReadAllBytes(Path.GetFullPath(par[(ig + 1)..]));
                    }
                    if (!File.Exists(elfIso)) throw new FileNotFoundException($"o ELF não existe: {elfIso}");
                    string? pastaIso = Path.GetDirectoryName(saidaIso);
                    if (!string.IsNullOrEmpty(pastaIso)) Directory.CreateDirectory(pastaIso);
                    int setores = Ps2Iso.Gravar(saidaIso, File.ReadAllBytes(elfIso), extras, Opcao("--volume", "PS2GAME"), nomeElf: Opcao("--nome", Ps2Iso.NomeElf));
                    Console.WriteLine($"[PS2 ISO OK] {saidaIso} ({setores} setores, {new FileInfo(saidaIso).Length / 1024} KB, {extras.Count + 2} arquivos)");
                    return 0;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    Console.Error.WriteLine("ERRO: " + ex.Message);
                    return 1;
                }
            }
            case "iso-teste":
            {
                // a ISO de teste do console: um projeto limpo com tudo o que a engine tem (Ps2TesteConsole)
                string destino = Path.GetFullPath(rest.Length > 0 && !rest[0].StartsWith("--", StringComparison.Ordinal) ? rest[0] : Path.Combine(root, "ISO_TESTE_PS2"));
                // --personagens <projeto>: o jogador e os atores .glb daquele projeto (ex.: os do Farol, feitos pela Produção IA)
                int ip = Array.FindIndex(rest, a => a.Equals("--personagens", StringComparison.OrdinalIgnoreCase));
                string? personagens = ip >= 0 && ip + 1 < rest.Length ? Path.GetFullPath(rest[ip + 1]) : null;
                Ps2TesteConsoleIso r = Ps2TesteConsole.Gerar(f, Path.Combine(root, "projects_ps2"), destino, personagens);
                foreach (string p in r.Problemas) Console.WriteLine("  ! " + p);
                Console.WriteLine(r.Ok ? $"[PS2 ISO DE TESTE OK] {r.Iso} (o projeto em {r.Projeto}; como testar: docs/ps2/TESTE_NO_CONSOLE.md)" : "[PS2 ISO DE TESTE FALHOU]");
                return r.Ok ? 0 : 1;
            }
            case "id":
            {
                // o ID do jogo no disco (GID3, 20/11): ps1cli ps2 id [projeto] mostra; com ABCD_123.45 escolhe; --sortear sorteia
                // um novo; --limpar apaga (a próxima ISO sorteia e grava). Vai para o BOOT2, o nome do ELF e o nome da ISO do OPL
                // os valores: [projeto] [ID]; um valor só é o projeto quando a pasta existe, senão é o ID (o projeto padrão)
                string[] valores = rest.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray();
                string projeto = Path.GetFullPath(valores.Length >= 2 || (valores.Length == 1 && Directory.Exists(valores[0]))
                    ? valores[0] : Path.Combine(root, "projects_ps2", "MeuJogoPS2"));
                string? escolhido = valores.Length >= 2 ? valores[1] : valores.Length == 1 && !Directory.Exists(valores[0]) ? valores[0] : null;
                if (!File.Exists(Path.Combine(projeto, Ps2ProjetoInfo.FileName)))
                {
                    Console.Error.WriteLine($"ERRO: o projeto não tem o {Ps2ProjetoInfo.FileName}: {projeto}");
                    return 1;
                }
                try
                {
                    if (rest.Contains("--limpar"))
                    {
                        Ps2Iso.GravarId(projeto, null);
                        Console.WriteLine($"[PS2 ID OK] apagado: a próxima ISO de {projeto} sorteia um ID e grava");
                        return 0;
                    }
                    string? novo = null;
                    var avisosId = new List<string>();
                    if (rest.Contains("--sortear"))
                        novo = Ps2Iso.SortearId(Ps2Projeto.Info(projeto)?.Nome is { Length: > 0 } nm ? nm : Path.GetFileName(Path.TrimEndingDirectorySeparator(projeto)));
                    else if (escolhido != null)
                    {
                        novo = Ps2Iso.ConferirId(escolhido, avisosId, out string erroId);
                        if (novo == null)
                        {
                            Console.Error.WriteLine("ERRO: " + erroId);
                            return 1;
                        }
                    }
                    foreach (string a in avisosId) Console.WriteLine("  ! " + a);
                    if (novo != null) Ps2Iso.GravarId(projeto, novo);
                    string atual = Ps2Projeto.Info(projeto)?.Id ?? "";
                    Console.WriteLine(atual.Length > 0
                        ? $"[PS2 ID OK] {atual} ({projeto}): BOOT2 = cdrom0:\\{atual};1 e entrega/OPL/DVD/{atual}.<Nome>.iso"
                        : $"[PS2 ID OK] sem ID gravado ({projeto}): a próxima ISO sorteia um e grava");
                    return 0;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException)
                {
                    Console.Error.WriteLine("ERRO: " + ex.Message);
                    return 1;
                }
            }
            case "entrega":
            {
                // a entrega para o console (17/11): o build do disco sem os autotestes (ENTREGA=sim), a ISO com o ID do jogo
                // no BOOT2 em entrega/OPL/DVD/<ID>.<Nome>.iso (o nome que o OPL mostra) e a mesma versão na aba Apps
                // (entrega/OPL/APPS/<NOME>/). Copiar a pasta entrega/OPL inteira para a raiz do pendrive.
                string projeto = Projeto();
                // --id (GID3, 20/11): o ID escolhido pelo desenvolvedor vai para o projeto antes do build (as próximas
                // entregas usam o mesmo); sem ele, o ID do projeto ou o sorteado na primeira ISO
                int iId = Array.IndexOf(rest, "--id");
                if (iId >= 0)
                {
                    var avisosId = new List<string>();
                    string? idEsc = Ps2Iso.ConferirId(iId + 1 < rest.Length ? rest[iId + 1] : null, avisosId, out string erroId);
                    if (idEsc == null || !File.Exists(Path.Combine(projeto, Ps2ProjetoInfo.FileName)))
                    {
                        Console.Error.WriteLine("ERRO: " + (idEsc == null ? erroId : $"o projeto não tem o {Ps2ProjetoInfo.FileName}: {projeto}"));
                        return 1;
                    }
                    foreach (string a in avisosId) Console.WriteLine("  ! " + a);
                    Ps2Iso.GravarId(projeto, idEsc);
                }
                // --teste (18/11): a versão de teste, só pela aba Apps (APPS/<NOME>_TESTE, "Nome (TESTE)" no OPL): a mesma entrega
                // com o FPS na tela e o relatório gravado no pendrive (RELATORIO/: o registro, o FPS por sala e as fotos)
                bool teste = rest.Contains("--teste");
                if (!rest.Contains("--sem-build"))
                {
                    // DS11 (20/11): o mesmo build e a mesma montagem do 💿 Gerar a ISO do Studio (Core/Ps2/Ps2Entrega)
                    Ps2Build b = Ps2Entrega.Compilar(f, projeto, teste);
                    foreach (string p in b.Problemas) Console.WriteLine("  ! " + p);
                    if (!b.Ok)
                    {
                        Console.WriteLine("[PS2 BUILD FALHOU]");
                        foreach (string l in b.Log.TakeLast(20)) Console.WriteLine("    " + (l.Length > 200 ? l[..200] + "..." : l));
                        return 1;
                    }
                }
                try
                {
                    Ps2EntregaPronta e = Ps2Entrega.Montar(projeto, teste);
                    if (e.Disco == null)
                    {
                        foreach (string a in e.Apps.Avisos) Console.WriteLine("  ! " + a);
                        Console.WriteLine($"[PS2 ENTREGA TESTE OK] {e.Apps.Pasta} ({e.Apps.Bytes / 1024} KB): no OPL, aba Apps, a versão (TESTE); o relatório fica em APPS/{Path.GetFileName(e.Apps.Pasta)}/RELATORIO/ no pendrive");
                        Console.WriteLine("  no PC: python tools/ps2_relatorio/montar_relatorio.py <a pasta RELATORIO copiada do pendrive>");
                        return 0;
                    }
                    foreach (string a in e.Disco.Avisos) Console.WriteLine("  ! " + a);
                    foreach (string a in e.Apps.Avisos) Console.WriteLine("  ! " + a);
                    List<string> conf = Ps2Entrega.Conferir(e); // ES9 (29/11): o ID, o BOOT2 de dentro da ISO, o tamanho e o ELF dos Apps
                    foreach (string c in conf) Console.WriteLine("  ✖ " + c);
                    if (conf.Count > 0)
                    {
                        Console.WriteLine("[PS2 ENTREGA FALHOU] o disco pronto não passou na conferência");
                        return 1;
                    }
                    Console.WriteLine($"[PS2 ENTREGA OK] {e.Disco.Iso} ({e.Disco.Setores} setores; o boot pelo {e.Id} no SYSTEM.CNF) e {e.Apps.Pasta}");
                    Console.WriteLine($"  copie o conteúdo de {e.RaizOpl} para a raiz do pendrive (FAT32): DVD/ (lista de jogos) e APPS/ (aba Apps)");
                    return 0;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    Console.Error.WriteLine("ERRO: " + ex.Message);
                    return 1;
                }
            }
            case "opl":
            {
                // item 55, E6: a pasta da aba Apps do OPL (o ELF do build do disco, o title.cfg e os arquivos da ISO)
                string projeto = Projeto();
                int si = Array.FindIndex(rest, a => a.Equals("--saida", StringComparison.OrdinalIgnoreCase));
                string? saida = si >= 0 && si + 1 < rest.Length ? Path.GetFullPath(rest[si + 1]) : null;
                string elfOpl = Path.Combine(projeto, "build", "jogo.elf");
                if (!rest.Contains("--sem-build"))
                {
                    Ps2Build b = Ps2Projeto.Compilar(f, projeto, disco: true);
                    foreach (string p in b.Problemas) Console.WriteLine("  ! " + p);
                    if (!b.Ok)
                    {
                        Console.WriteLine("[PS2 BUILD FALHOU]");
                        foreach (string l in b.Log.TakeLast(20)) Console.WriteLine("    " + (l.Length > 200 ? l[..200] + "..." : l));
                        return 1;
                    }
                }
                if (!File.Exists(elfOpl))
                {
                    Console.Error.WriteLine("ERRO: compile antes (falta build/jogo.elf).");
                    return 1;
                }
                try
                {
                    Ps2PastaOpl o = Ps2Opl.Gerar(projeto, elfOpl, saida);
                    foreach (string a in o.Avisos) Console.WriteLine("  ! " + a);
                    Console.WriteLine($"[PS2 OPL OK] {o.Pasta} ({o.Arquivos} arquivos, {o.Bytes / 1024} KB): copie a pasta APPS de {o.Raiz} para a raiz do pendrive (FAT32); o jogo aparece na aba Apps do OPL");
                    return 0;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    Console.Error.WriteLine("ERRO: " + ex.Message);
                    return 1;
                }
            }
            case "build":
            case "run":
            case "iso":
            {
                string projeto = Projeto();
                var outp = new JsonObject { ["command"] = "ps2 " + action, ["project"] = projeto };
                bool build = !rest.Contains("--sem-build");
                string elf = Path.Combine(projeto, "build", "jogo.elf");
                if (build || action == "build")
                {
                    // o disco leva os assets no PACOTE.BIN. O "iso" e o "--disco" são o disco de TESTE (o dos gates e do
                    // emulador, com os autotestes, como o Ps2Iso.Gerar sem entrega); a ISO do console é o "ps2 entrega" (o
                    // Ps2Entrega, regra 27), ou o "--entrega" aqui. 21/11: o "iso" compilava sem os autotestes desde o DS11 a
                    // e as rodadas pelo disco do gate ps2 reprovavam sem eles.
                    Ps2Build b = Ps2Projeto.Compilar(f, projeto, disco: action == "iso" || rest.Contains("--disco"), entrega: rest.Contains("--entrega"), depurar: rest.Contains("--depurar"));
                    outp["build"] = new JsonObject
                    {
                        ["ok"] = b.Ok, ["elf"] = b.Elf, ["modelosIa"] = b.ModelosIa, ["sonsIa"] = b.SonsIa,
                        ["problemas"] = new JsonArray([.. b.Problemas.Select(p => (JsonNode?)p)]),
                    };
                    if (!isJson)
                    {
                        foreach (string p in b.Problemas) Console.WriteLine("  ! " + p);
                        Console.WriteLine(b.Ok ? $"[PS2 BUILD OK] {b.Elf} ({b.ModelosIa} objeto(s) e {b.SonsIa} som(ns) da Produção IA)" : "[PS2 BUILD FALHOU]");
                        if (!b.Ok) foreach (string l in b.Log.TakeLast(20)) Console.WriteLine("    " + (l.Length > 200 ? l[..200] + "..." : l));
                    }
                    if (!b.Ok || action == "build")
                    {
                        if (isJson) Console.WriteLine(outp.ToJsonString(RunJson));
                        return b.Ok ? 0 : 1;
                    }
                }
                // o disco: "iso" grava build/jogo.iso; "run --disco" grava e dá boot por ele
                if (action == "iso" || rest.Contains("--disco"))
                {
                    if (!File.Exists(elf))
                    {
                        Console.Error.WriteLine("ERRO: compile antes (falta build/jogo.elf).");
                        return 1;
                    }
                    try
                    {
                        Ps2Disco d = Ps2Iso.Gerar(projeto, elf);
                        outp["iso"] = new JsonObject { ["arquivo"] = d.Iso, ["setores"] = d.Setores, ["arquivos"] = d.Arquivos };
                        if (!isJson)
                        {
                            foreach (string a in d.Avisos) Console.WriteLine("  ! " + a);
                            Console.WriteLine($"[PS2 ISO OK] {d.Iso} ({d.Setores} setores de 2048 bytes, {d.Arquivos} arquivos)");
                        }
                        if (action == "iso")
                        {
                            if (isJson) Console.WriteLine(outp.ToJsonString(RunJson));
                            return 0;
                        }
                        elf = d.Iso;
                    }
                    catch (Exception ex) when (ex is IOException or ArgumentException)
                    {
                        Console.Error.WriteLine("ERRO: " + ex.Message);
                        return 1;
                    }
                }
                int seconds = 40;
                string ate = "PS2ENGINE:FRAME 300";
                for (int i = 0; i < rest.Length - 1; i++)
                {
                    if (rest[i] == "--seconds" && int.TryParse(rest[i + 1], out int s)) seconds = Math.Clamp(s, 5, 600);
                    else if (rest[i] == "--until") ate = rest[i + 1];
                }
                int ei = Array.FindIndex(rest, a => a.Equals("--emulador", StringComparison.OrdinalIgnoreCase));
                string emulador = ei >= 0 && ei + 1 < rest.Length ? rest[ei + 1].ToLowerInvariant() : "play";
                if (emulador is not ("play" or "pcsx2"))
                {
                    Console.Error.WriteLine("--emulador: play (o padrão) ou pcsx2");
                    return 2;
                }
                outp["emulador"] = emulador;
                Ps2Execucao r = emulador == "pcsx2"
                    ? Ps2Pcsx2.Rodar(f, elf, TimeSpan.FromSeconds(seconds), ate, fechar: !rest.Contains("--abrir"), rede: rest.Contains("--rede"),
                                     multitap: rest.Contains("--multitap"), jogar: rest.Contains("--abrir"), redeGate: rest.Contains("--rede-gate"))
                    : Ps2Projeto.Rodar(f, elf, TimeSpan.FromSeconds(seconds), ate, fechar: !rest.Contains("--abrir"));
                bool chegou = r.Linhas.Any(l => l.StartsWith(ate, StringComparison.Ordinal));
                bool falhou = r.Linhas.Any(l => l.Contains(" FAIL", StringComparison.Ordinal));
                outp["run"] = new JsonObject
                {
                    ["abriu"] = r.Abriu, ["chegou"] = chegou, ["falhou"] = falhou, ["problema"] = r.Problema,
                    ["linhas"] = new JsonArray([.. r.Linhas.Select(l => (JsonNode?)l)]),
                };
                if (isJson) Console.WriteLine(outp.ToJsonString(RunJson));
                else
                {
                    foreach (string l in r.Linhas) Console.WriteLine("  " + l);
                    if (r.Problema != null) Console.WriteLine("  ! " + r.Problema);
                    Console.WriteLine(chegou && !falhou ? $"[PS2 RUN OK] chegou em '{ate}'" : $"[PS2 RUN FALHOU] {(falhou ? "um autoteste falhou" : $"não chegou em '{ate}' em {seconds} s")}");
                }
                return chegou && !falhou ? 0 : 1;
            }
            case "importar":
            {
                string? Opt(string n)
                {
                    int i = Array.FindIndex(rest, a => a.Equals(n, StringComparison.OrdinalIgnoreCase));
                    return i >= 0 && i + 1 < rest.Length ? rest[i + 1] : null;
                }
                var livres = rest.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !rest[i - 1].StartsWith("--", StringComparison.Ordinal))).ToList();
                if (livres.Count == 0)
                {
                    Console.Error.WriteLine("Uso: ps1cli ps2 importar <modelo.glb|.gltf|.fbx|.obj|.ply|.dff> [projeto] [--nome N] [--altura METROS] [--previa]");
                    Console.Error.WriteLine("  --previa: um projeto novo na pasta temporária do sistema só com o objeto, compilado e aberto no PCSX2 (o projeto não é tocado)");
                    return 2;
                }
                float altura = float.TryParse(Opt("--altura"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float h) ? h : 1f;
                try
                {
                    // MJ7: a importação em um passo (a prévia do PS2, a colisão e o orçamento no relatório)
                    if (rest.Contains("--previa", StringComparer.OrdinalIgnoreCase))
                    {
                        string temp = Path.Combine(Path.GetTempPath(), "ps2_previa");
                        var (prev, rel) = Ps2ImportarUmPasso.ProjetoDePrevia(f, livres[0], altura, temp);
                        foreach (string l in rel.Linhas()) Console.WriteLine("  " + l);
                        Ps2Build b = Ps2Projeto.Compilar(f, prev);
                        if (!b.Ok || b.Elf == null)
                        {
                            foreach (string p in b.Problemas) Console.Error.WriteLine("  ! " + p);
                            Console.Error.WriteLine($"ERRO: a prévia não compilou ({prev}).");
                            return 1;
                        }
                        Ps2Execucao e = Ps2Pcsx2.Rodar(f, b.Elf, TimeSpan.FromSeconds(30), fechar: false, jogar: true);
                        if (e.Problema != null) Console.Error.WriteLine("  ! " + e.Problema);
                        Console.WriteLine($"[PS2 IMPORTAR PREVIA {(e.Abriu ? "OK" : "FALHOU")}] {prev}: o objeto na fila de teste, na frente do jogador (apague a pasta depois)");
                        return e.Abriu ? 0 : 1;
                    }
                    string projeto = Path.GetFullPath(livres.Count > 1 ? livres[1] : Path.Combine(root, "projects_ps2", "MeuJogoPS2"));
                    Ps2ImportacaoUmPasso r = Ps2ImportarUmPasso.Importar(projeto, livres[0], Opt("--nome"), altura);
                    foreach (string l in r.Linhas()) Console.WriteLine("  " + l);
                    Console.WriteLine($"[PS2 IMPORTAR OK] {r.Importacao.Pasta}: {r.Importacao.Triangulos} triângulos, {r.Caixas} caixa(s) de colisão, {altura:0.##} m. Próximo passo: ps1cli ps2 run {Path.GetRelativePath(root, projeto)}");
                    return 0;
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or ArgumentOutOfRangeException)
                {
                    Console.Error.WriteLine("ERRO: " + ex.Message);
                    return 1;
                }
            }
            case "biblioteca":
            {
                // S3 (11/11/2026): um modelo da biblioteca de modelos (a mesma do PS1, biblioteca/pacotes) como objeto do
                // projeto de PS2, com as texturas originais do pacote e a licença conferida
                var livres = rest.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToList();
                if (livres.Count == 0)
                {
                    Console.Error.WriteLine("Uso: ps1cli ps2 biblioteca <pacote/nome> [projeto] [--sem-licenca]  (a lista: ps1cli biblioteca listar)");
                    return 2;
                }
                string projeto = Path.GetFullPath(livres.Count > 1 ? livres[1] : Path.Combine(root, "projects_ps2", "MeuJogoPS2"));
                string? raiz = BibliotecaModelos.Raiz(root);
                ModeloBiblioteca? modelo = raiz == null ? null : BibliotecaModelos.Achar(raiz, livres[0]);
                if (modelo == null)
                {
                    Console.Error.WriteLine($"ERRO: '{livres[0]}' não está na biblioteca (ps1cli biblioteca listar).");
                    return 1;
                }
                try
                {
                    Ps2Importacao r = Ps2Importar.DaBiblioteca(projeto, modelo, rest.Contains("--sem-licenca", StringComparer.OrdinalIgnoreCase));
                    foreach (string a in r.Avisos) Console.WriteLine("  ! " + a);
                    Console.WriteLine($"[PS2 BIBLIOTECA OK] {modelo.Id} -> {r.Pasta}: {r.Triangulos} triângulos, {r.Texturas} textura(s), {modelo.Tamanho.Y:0.##} m");
                    return 0;
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException)
                {
                    Console.Error.WriteLine("ERRO: " + ex.Message);
                    return 1;
                }
            }
            case "importar-rw":
            {
                // o personagem RenderWare animado (item 37.5 do ps2e): o .dff com skin e os .anm da pasta dele
                int ia = Array.FindIndex(rest, a => a.Equals("--ator", StringComparison.OrdinalIgnoreCase));
                string? ator = ia >= 0 && ia + 1 < rest.Length ? rest[ia + 1] : null;
                var livres = rest.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !rest[i - 1].StartsWith("--", StringComparison.Ordinal))).ToList();
                if (livres.Count == 0)
                {
                    Console.Error.WriteLine("Uso: ps1cli ps2 importar-rw <personagem.dff> [projeto] [--ator NOME]  (sem --ator: vira o jogador)");
                    return 2;
                }
                string projeto = Path.GetFullPath(livres.Count > 1 ? livres[1] : Path.Combine(root, "projects_ps2", "MeuJogoPS2"));
                try
                {
                    string dff = Path.GetFullPath(livres[0]);
                    if (ator != null)
                    {
                        string nome = Ps2Importar.Ator(projeto, dff, ator);
                        Console.WriteLine($"[PS2 IMPORTAR-RW OK] o ator \"{nome}\" em {Ps2Importar.PastaAtores}/{nome}/ (atores.json): ps2.entidade_ator(n, \"{nome}\") no Lua");
                    }
                    else
                    {
                        string dest = Ps2Importar.Jogador(projeto, dff);
                        Console.WriteLine($"[PS2 IMPORTAR-RW OK] o jogador em {Path.GetRelativePath(projeto, dest)}");
                    }
                    var problemas = new List<string>();
                    Ps2PersonagemDados? d = Ps2Personagem.Ler(dff, problemas);
                    if (d != null) Console.WriteLine($"  {d.Pos.Count / 3} triângulos, {d.NOssos} ossos, {d.Clipes.Count} clipe(s): {string.Join(", ", d.Clipes.Select(c => c.Nome))}");
                    return 0;
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException)
                {
                    Console.Error.WriteLine("ERRO: " + ex.Message);
                    return 1;
                }
            }
            case "modelo-exato":
                return ExecuteModeloExatoPs2(rest, root);
            case "modelagem":
                return ExecuteModelagemPs2(rest, root);
            case "compor":
                return ExecuteComporPs2(rest, root);
            case "script":
                return ExecuteScriptIaPs2(rest, root);
            case "musica-ia":
                return ExecuteMusicaIaPs2(rest, root);
            case "sons":
                return ExecuteSonsPs2(rest, root);
            case "fita":
                return ExecuteFitaPs2(rest, f, root);
            case "cartao":
                return ExecuteCartaoPs2(rest);
            case "console":
                return ExecuteConsolePs2(rest, f, root);
            case "atualizar-engine":
                return ExecuteAtualizarEngine(rest, ps2: true);
            case "porta":
                return ExecutePortaPs2(rest);
            case "servidor":
                return ExecuteServidorPs2(rest);
            case "analisador":
                return ExecuteAnalisadorPs2(rest);
            case "upnp-teste":
                return ExecuteUpnpTestePs2(rest);
            case "falas-roda":
                return ExecuteFalasRodaPs2(rest, root);
            case "tm2":
                return ExecuteTim2Ps2(rest);
            case "terreno-gerar":
                return ExecuteTerrenoGerarPs2(rest, root);
            case "fundo":
                return ExecuteFundoPs2(rest);
            case "rw-sala":
                return ExecuteRwSalaPs2(rest);
            case "ceu":
                return ExecuteCeuPs2(rest);
            case "npcs":
            {
                // U4: a conta da memória e do DMA por tipo de NPC e a multidão medida no último percurso
                if (rest.Length == 0)
                {
                    Console.Error.WriteLine("Uso: ps1cli ps2 npcs <projeto>");
                    return 2;
                }
                Console.Write(Ps2Npcs.Relatorio(Path.GetFullPath(rest[0])));
                return 0;
            }
            default:
                Console.Error.WriteLine("Uso: ps1cli ps2 status | novo <nome> | build [projeto] | iso [projeto] | iso-teste [pasta] [--personagens projeto] | run [projeto] [--disco] [--emulador play|pcsx2] [--seconds N] [--until MARCADOR] [--sem-build] [--abrir] | importar <modelo.dff> [projeto] [--nome N] [--altura M] | importar-rw <personagem.dff> [projeto] [--ator NOME] | modelo-exato <sessão> [projeto] [--jogador | --ator NOME] [--ps1 PROJETO] [--sem-gerar] | cartao <imagem.ps2> <ação> | console preparar|cartao|enviar|reiniciar ... | compor <nome> [projeto] [--estilo E] [--compassos C] [--semente S] | script <pedido> [--modelo qwen25|qwen3] [--saida arquivo.lua] | fita gravar|repetir [projeto] | musica-ia <nome> [projeto] [--clima C] | atualizar-engine <projeto> [--aplicar] | servidor [--porta 27200] [--max-salas 25] [--paginas 10] [--tick 20] [--upnp] [--segundos S] [--json] | falas-roda [projeto] [--voz pf_dora|pm_alex|pm_santa] | tm2 info|png|de-png ... | terreno-gerar [projeto] [--semente S] [--morros F] [--barranco F] [--inclinacao G] [--estrada \"x,z;x,z\"] [--planos \"x,z,raio,altura;...\"] [--praia \"lado,nivel,linha,largura,fundo\"] | fundo <projeto> --cena <sala.blend|.glb> --camera x,y,z --alvo x,y,z --nome F01 [--larga] | fundo --conferir | rw-sala <projeto> --de rw_salas/<sala>.json");
                return 2;
        }
    }
}
