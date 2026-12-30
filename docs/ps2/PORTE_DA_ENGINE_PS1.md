# Porte da engine do PS1 para o PS2 na interface (fila de 07/11/2026)

Pedido do usuário em 07/11: tudo o que a janela do PS1 tem vai para a do PS2, adaptado ao hardware (32 MB de RAM, 4 MB de VRAM do GS, 2 MB de RAM de som, VU1, 640x448), e a interface do PS2 precisa responder a cada clique. Aval total, gate e commit por parte. Esta é a fila; cada item sai daqui quando estiver feito, com o gate rodado.

## 1. A interface do PS2 que parecia morta

A auditoria de 07/11 não achou botão sem ação nem ligação com nome errado. A sensação vem disto:

- [x] A1. Compilar e Jogar ignoram o que não foi salvo em Cena, Spawns e Cinemáticas: salvar os três antes do build e no 💾 do topo.
- [x] A2. Nada marca "não salvo": mostrar no título e perguntar ao fechar.
- [x] A3. O "gravados" não diz que a opção só vale depois de compilar: acrescentar isso e a hora.
- [x] A4. O status de Cena e Modelagem fica no fim da rolagem: repassar ao rodapé e ao balão.
- [x] A5. Exceção fora da lista derruba o Studio e deixa `Ocupado` preso: `try/finally` e mensagem.
- [x] A6. Com `Ocupado`, os botões só fazem `return` calado: dizer o que está em andamento.
- [x] A7. A lista de objetos da Cena só é lida ao abrir: recarregar ao entrar na aba e um 🔄.
- [x] A8. Jogar regrava o `jogo.lua` por cima de edição externa: recarregar se o arquivo mudou.
- [x] A9. A exportação do Filme 3D não recarrega as Cinemáticas, e o 💾 dela apaga a exportação.
- [x] A10. Build sem progresso: log ao vivo, indicador e ir para a aba certa quando falhar.
- [x] A11. `return` mudo sem seleção: "Escolha X primeiro" (lista na seção 4).
- [x] A12. Campos de porta, lâmpada e som editáveis sem item escolhido.
- [x] A13. Atualizar o conteúdo descarta a Mistura não salva.
- [x] A14. Trocar MPEG/Theora não atualiza o texto da intro.
- [x] A15. Combinações inválidas avisadas ao escolher (07/11, seção 7.2).
- [x] A16. Erros sem tratamento em handlers síncronos.
- [x] A17. Lua do PC e manual fora da thread da interface (07/11, seção 7.2).
- [x] A18. Evento único "conteúdo mudou" entre os painéis (07/11, seção 7.2).
- [x] A19. Vigia e prévia UDP sem desligar ao fechar.
- [x] A20. Rótulos que enganam: Região/Versão (só a ISO), Comandos (só o manual), Inverter (só o relevo IA), Música do lobby sem item vazio, controles de terreno e oclusão.
- [x] A21. IPs e opções da captura sem persistência.
- [x] A22. (07/11: conferidos e consertados na seção 7.1, C1 a C8) Suspeitos a confirmar rodando: `AmbSom` zerado ao trocar de sala, `SalaVista` nula, combos com `{Binding}` em propriedade estática, `Ocupado` até FRAME 300, `ImportarZip` sem `try`, `GravarAsync` sem `catch`.

## 2. O que falta no PS2 (ordem de valor)

Já iguais nas duas janelas: Produção IA, Editor de personagem, Filme 3D, Nós, Atualizar engine, Editor 2D, Capa, Saves, UV, Pintura, Folhagem, Perfil.

- [x] B1. Sprites + Pixel art: `SpritesPanel`, `SpritesViewModel`, `PixelArtWindow` com limites injetados (256, 8 bits).
- [x] B2. Compositor + Editor de som: `CompositorPanel` com saída `assets/musica/*.mid`; `EditorSomWindow` com taxa por parâmetro.
- [x] B3. Vitrine: hospedar `VitrinePanel`.
- [x] B4. Sons: volume, tom, medidor da SPU2 (1,5 MB, `SonsBytesMax`).
- [x] B5. FMV: lista MPEG-2 até 640x448, com `ps2.video` no runtime (`R/mpeg.c` existe; hoje só a intro toca). Depois o Editor de vídeo (`EditRenderer`).
- [x] B6. Jogar encaixado (`PlayActions` para Play!/PCSX2) e Logs com filtro (`ERR_*`, PACOTECHEIO). Feito em 07/11: a aba 🕹 Jogar aqui dentro (o PCSX2 encaixado, com o console do EE ao vivo); o Play! segue na janela própria.
- [x] B7. Viewport: gatilhos, prefabs, chaves/IK sobre `cena.json`. Feito em 07/11: itens no chão, gatilhos de área e portas com chave na 🏠 Cena (o IK segue nas ferramentas estilo Blender).
- [ ] B8. Game Director (07/11, conferido: só créditos, menu e pausa; faltam abertura, cartão, estrutura e roteiro): menu e créditos primeiro, depois abertura e cartão (`pausa.c`, `creditos.c`, `cartao.c`, `Ps2Icone`), prévia 640x448.
- [ ] B9. Controles (pressão e motores), IA (visão, alcance, velocidade, simulador), Fontes (estilos, prévia, atlas até 256).
- [x] B10. Mapa de VRAM no PC (512 páginas de 8 KB) e Depurador (R5900 pelo GDB do EE). Feito em 07/11: o 🐞 Depurador do EE pelo PINE do PCSX2 (variáveis, memória, estado); o PCSX2 2.8 não tem GDB, então sem ponto de parada nem registradores.
- [ ] B11. Grafo de Salas, Material por objeto (`decal.c`, `reflexo.c`), Idioma (tabela + opção).
- [x] B12. Editor de código, Pipeline (instalar, F5), caminhos de emulador e BIOS, Capacidades/Limitações/Hardware gerados das constantes.
- [x] B13. Laboratório: pacote VU1, GS, SPU2, IPU.

Não portar (não faz sentido no PS2): Ateliê de Ativos (coberto pela aba Modelos), Propriedades em ponto fixo, a linguagem `.ps1s` de Scripts, a VM `.ps1ia` e o Multi-CD.

## 3. Os números conferidos

- A tela de 16 bits deixa ~2,4 MB livres e a de 32, ~736 KB (`Ps2Orcamento.VramLivre`, igual ao que o `main.c` reserva). O texto antigo de ~1,1 MB foi corrigido.
- `TexturasBytesMax` (1,8 MB) passa do que cabe na tela de 32 bits de propósito: o resto vai pelo anel de texturas.

## 4. Os `return` mudos do A11

`Ps2ModelosPanel.axaml.cs`:287,300; `Ps2CenaViewModel.cs`:325,546,659,766; `Ps2SpawnsViewModel.cs`:247; `Ps2CinematicasViewModel.cs`:237,248,264,273; `Ps2ModelagemViewModel.cs`:410; `Ps2ProjetoViewModel.cs`:328; `Ps2CenaPanel.axaml.cs`:44. Os números são de 07/11; confira antes de editar.

## 5. Os temas

Feito em 07/11: `src/Ps1Engine.Studio/Temas/` (Tema, AparenciaWindow, JanelaViva), o botão 🎨 Aparência, a busca Ctrl+K e o balão de aviso, nas duas engines. Regra: cor na interface é `{tm:C 313244}` no XAML e `Tema.Pincel("#313244")` no C#; o teste `Nenhuma_tela_com_cor_fixa` barra o resto.

## 6. O que entrou em 07/11 (a noite)

> **08/11, regra 18 (o código só pelo Claude Code):** parte do que entrou em 07/11 (o commit `2d35c718`) foi escrita pelos agy e **não está aprovada** até eu reescrever: a lista dos arquivos está na DT-452 do `docs/DIVIDAS_TECNICAS.md`. Os módulos da engine de 08/11 (diário, idioma, sustos, caderno, combate, barra de vida, fonemas) já foram reescritos por mim.

- Janela do PS2: 🔤 Fontes, 🎮 Controles, 🎬 Diretor (créditos, menu e pausa), 🎭 Sprites, 🕸 Grafo de salas, 🔈 Sons do jogo, 🎼 Compositor, 📣 Vitrine, 📊 Hardware e VRAM, 💻 Código C e Lua, 🧪 Laboratório (janela), 🎙 Editor de som, formas prontas e prefabs na 🏠 Cena, filtro e log ao vivo no ▶ Jogar.
- Runtime do PS2: `ps2.video("nome")` toca `assets/videos/nome.*` do disco no meio do jogo (VIDEOLUA no PCSX2: 90 quadros, o jogo segue; LUAQUADRO pior 611 us).
- PS1: ⚖ Regras do jogo (as 13 opções do game_flow.json que não tinham campo).
- Ainda faltam: a parte da IA (simulador). B6, B7, B10 e o editor de vídeo do PS2 foram feitos em 07/11.

## 7. A fila da noite de 07/11 (aval total: tudo do PS1 no PS2)

Conferência de 07/11 (dois levantamentos pelo código): o B8, o B9 (a IA) e o B11 (o idioma) estavam marcados sem existir;
voltaram para [ ]. O robô de QA e o percurso de FPS já existem no PS2 (`teste/robo.lua`, `teste/percurso.lua`). Um item por
vez, gate e commit por item.

### 7.1 Bugs da janela do PS2 (A22 e os achados)
- [x] C1. `AmbSom` zerado ao trocar de sala grava o ambiente errado (`Ps2CenaViewModel.AtualizarAmbientes`).
- [x] C2. `SalaVista`/`SalaMundo`/`SalaPrevia` nulos derrubam o Studio (`Ps2SpawnsViewModel`, `Ps2CenaViewModel.Mundo`, `Ps2CinematicasViewModel`).
- [x] C3. Tab na Cena do PS2 entra na edição de malha e o objeto some ao salvar.
- [x] C4. O clique no Grafo de salas não abre a sala na Cena.
- [x] C5. Vitrine, Webcam e IA de música/efeito sem `try/finally`: o `Ocupado` fica preso.
- [x] C6. `ImportarZip` no evento do vigia sem pegar o resto das exceções.
- [x] C7. Combos com `{Binding}` em propriedade estática viram `{x:Static}`.
- [x] C8. Console: cancelar e não matar o ps2client no fim.

### 7.2 A interface pendente
- [x] A15. A combinação inválida avisada na hora (07/11): o texto vermelho na aba, o pacote abaixo de 1024 KB, o vídeo com o ps2gl, o recorte e o skin na borda desligados fora da VU1.
- [x] A17. O mapa do jogo (Spawns e Cinemáticas) lido depois da janela abrir, em segundo plano, e o manual gerado fora da thread da interface (07/11).
- [x] A18. `Ps2Conteudo` (07/11): o aviso "conteúdo mudou"; a Cena ouve os modelos novos, os Spawns ouvem as salas salvas.

### 7.3 Viewport 3D da Cena do PS2 igual ao do PS1
- [x] V1. Barra da 🏠 Cena (07/11): selecionar, mover, girar (só em Y), escalar; sólido/arame; vistas; enquadrar; desfazer e refazer.
- [~] V2. As mensagens do viewport no status e o Shift+A (objetos, formas prontas, prefabs) (07/11). Faltam o F2 e o soltar arquivos.
- [x] V3. A textura dos objetos na vista da 🏠 Cena (07/11): a textura.png de cada objeto, com a projeção em caixa de 1 m do PS2 nos triângulos sem coordenadas..
- [x] V4. A lista dos objetos da sala e as propriedades em números (07/11: X, Y, Z do jogo, o giro em Y e a escala uniforme, com o desfazer).
- [~] V5. A neblina, a lanterna e a música por sala na Cena (07/11). Falta a câmera fixa por sala.
- [~] V6. Os gatilhos "perigo" (a zona de perigo da sala) e "esconder" (07/11, na 🏠 Cena, testados no Lua do PC). Faltam a superfície dos passos por objeto, o "Alvo" e a área do final.

### 7.4 IA voltada ao PS2
- [x] I1. Visão, alcance, velocidade, vida, recarga do ataque e patrulha no spawn (07/11: `PontoSpawn`, a aba 👾 Spawns, `ps2.spawn`, `spawn.c`).
- [x] I2. `Ps2IaSimulador` (07/11: a mesma conta do `Ent_Quadro`, conferida à mão no teste) e o ▶ Simular na aba 👾 Spawns.
- [x] I3. O círculo da visão, o do alcance e os pontos da patrulha do spawn escolhido no mapa 3D da aba 👾 Spawns (07/11).
- [x] I4. Percepção: a parede tapa a visão (pela linha do mundo, `ps2.visao_paredes`) e o som atrai (`ps2.ouvir`); `AISENSETEST`.
- [x] I5. NPC companheiro que segue, sólido (09/11, Claude Code: `ENT_COMPANHEIRO` no `entidade.c`, `ps2.entidade("companheiro", ...)` e o `perto` no `ps2.entidade_config`; COMPANHEIROTEST). O 2º campo não foi preciso: o campo de direções dos inimigos já aponta para o jogador, e o companheiro anda por ele; corre a mais de 6 m, para a 1,6 m, sai de dentro das outras entidades e empurra o jogador para fora do corpo (`Ent_Empurrar`).

### 7.5 O motor do jogo (o que o PS1 tem e o PS2 não)
- [x] M1. Lanterna (07/11, `lanterna.c`): o funil aditivo e a mancha onde o facho bate (raio contra as caixas, `Mundo_Raio`, e o chão), do peito, inclinada, com o balanço; `ps2.lanterna`, LANTERNATEST. Como no PS1 com o funil, sem a luz por vértice no cenário (a VU1 só acende objetos e personagens); a sombra fica pela própria batida (o facho para na 1ª caixa).
- [x] M2. Neblina e lanterna por sala no `cena.json` (07/11): a 🏠 Cena grava, a `cena_sala` chama `ps2.neblina`/`ps2.neblina_desligar`/`ps2.lanterna`. A troca das 8 camadas pela neblina de hardware do GS (FOG/FOGCOL) fica como otimização (precisa mexer no microprograma da VU1).
- [x] M3. Clima (07/11, `clima.c`): chuva e neve numa caixa que acompanha o jogador, poças com respingos, relâmpago com o trovão atrasado e o automático; `ps2.clima`, `ps2.relampago`, `ps2.relampagos`, `ps2.poca`; CLIMATEST.
- [x] M4. Sustos (07/11, `sustos.c`, feito reescrito pelo Claude Code em 08/11, regra 18): ao entrar ou numa área, som, clarão, tremor, vibração, uma vez pela marca; `ps2.susto`; SCARETEST. A tensão pela distância (07/11, `ps2.tensao`: a faixa de combate com o inimigo perto).
- [~] M5. Combate (07/11, `combate.c` reescrito pelo Claude Code em 08/11, regra 18): fôlego, veneno, zonas de perigo (fogo, ácido, elétrico), esconder (a IA só vê a 1 m); COMBATETEST. Faltam a arma com munição do inventário, a mira automática, os clipes de reação por membro, o fogo no inimigo, a finalização e as frestas na tela.
- [x] M6. A barra de vida em 4 estilos (07/11, `hudvida.c` reescrito pelo Claude Code em 08/11, regra 18; `ps2.vida_hud`; HUDTEST). E os impactos prontos (07/11, `impactos.c`, `ps2.impacto`, IMPACTOTEST).
- [x] M7. Interação (08/11, Claude Code): o aviso "X  EXAMINAR/USAR" do gatilho no botão (a ação a cada aperto, não a cada quadro seguro), o cadeado da 🏠 Cena (até 4 chaves, gasta ou não, liga a marca da porta) e a folha da porta que gira 90 graus em volta da dobradiça no escurecer da troca (`ps2.porta_modelo`, `Mundo_ObjetoDobradica`, PORTAGIRO); testados no Lua do PC e no PCSX2.
- [x] M8. Caderno (`caderno.c`) e diário (`diario.c`) no cartão (07/11, reescrito pelo Claude Code em 08/11, regra 18): notas, salas vistas, mapa na camada 2D; CADERNOTEST, DIARIOTEST. A versão do save (08/11, `savever.c`: `ps2.salvar(texto, versao)`, o `continuar(dados, versao)`, `ps2.lugar_bom`; SAVEVERTEST).
- [~] M9. Efeitos de tela (07/11, `telafx.c`): grão, escurecer no corte, clarão colorido, vinheta e o brilho; TELAFXTEST. Faltam o rastro e a distorção (o quadro anterior como textura) e a camada de neblina em imagem.
- [x] M10. Idiomas (`idioma.c`, `ps2.idioma_tabela`, LANGTEST: o texto, a legenda e o diálogo traduzidos) e opções (07/11): brilho, dificuldade e legendas no menu do PS2 (a lista rola), `ps2.opcoes` com os campos novos. Em 09/11 (Claude Code), o resto no menu e no `ps2.opcoes`: o idioma (passa pelos registrados), o som mono (o lado do som 3D e do ambiente no meio, o fluxo da música e da voz somado), a velocidade do texto (metade, normal, o dobro), a mira automática (o valor para o script; quem mira é o jogo), a bola que confirma (troca X e bola) e a pausa com o controle solto; FLUXOTEST confere os itens novos.
- [ ] M11. Luz pontual em tempo real, sondas para os personagens, paleta animada, salas sem tela de carregamento.
- [x] M12. A fala pelos fonemas (07/11, `fonemas.c` reescrito pelo Claude Code em 08/11, regra 18, `ps2.fala`: a boca sem áudio; FONEMASTEST); a vibração por evento já é o `ps2.vibrar`; o game over e os finais pelo Lua (`ps2.clarao`, `ps2.texto`, `ps2.creditos`, no guia). Em 10/11 (Claude Code), a abertura em fases (`abertura.c`, o `"abertura"` do `ps2projeto.json` pelo `Ps2Abertura`: até 6 fases com a cor, a imagem de `assets/telas` decodificada pelo IPU uma vez na VRAM e o fade pela cor dos vértices; ABERTURATEST lê o meio da tela no meio do ficar e do aparecer). E o modo demonstração (`demo.c`, o `"demonstracao"` do `ps2projeto.json`: o título parado toca o `disco/DEMO.BIN`, uma fita do `fita.c`; um botão ou o fim dela volta ao título pelo reinício do programa, `LoadExecPS2` com o argumento `titulo`; DEMOTEST e a rodada "demonstracao pelo disco"). Fica de fora o som de cada fase da abertura.
- [x] M13. A pilha do EE (07/11, `pilha.c`: a marca d'água e o `PILHA usado` no registro; PILHATEST). Em 09/11 (Claude Code), o menu de depuração (`depurar.c`, L1 + L2 + R1 + R2 + Select, só nos builds de teste: a sala, o invencível, os itens pelo `depurar("itens")` do Lua, pular a cena, o relato no diário e no cartão, a captura; DEPURARTEST e DEPURARTELA) e a captura de um quadro (`captura.c`: a cadeia de DMA inteira em `host:quadro.bin` e a tela em `.ppm`, lida pelo `tools/ps2debug/quadro.py`; CAPTURACADEIA e CAPTURATEST). No PS2 a captura é a cadeia, e não a ordering table do PS1: os triângulos da VU1 saem do microprograma, e o relatório conta os vértices que subiram.
- [~] M14. A rota (07/11, `teste/rota.lua`, no gate depois do robô): a pé, ponto a ponto, o FPS de cada segundo, 58 fps; testada no Lua do PC. Falta o robô com as interações e a lanterna ligada.

### 7.6 O Studio do PS2 (o resto do PS1)
- [ ] S1. Diretor: abertura, ícone do cartão, estrutura do jogo, roteiro.
- [~] S2. A música por sala (07/11: a 🏠 Cena, `ps2.musica` sem recomeçar a mesma) e a lanterna por sala. Faltam as regras do jogo e as músicas por evento (início, menu, final, créditos).
- [~] S3. ↻ Atualizar ao vivo pelo `Ps2Recarga` (07/11, em ▶ Testar › Console) e o registro do ▶ Jogar com 📋 Copiar o erro e 📂 Abrir a pasta do build. Faltam a telemetria, o explorador de arquivos, as preferências e o desfazer global.
- [ ] S4. Perfil do personagem e NPC que fala.

### 7.7 Depurador do EE
- [x] D1. Conferido em 07/11: no PS2 de verdade, o ponto de parada e os registradores pelo `ps2gdb` (o build `DEPURAR=1`, o `ps1cli ps2 console depurar`) com o botão 🐞 Depurar no PS2 (GDB) em ▶ Testar › Console; no PCSX2 não há caminho (o PINE só lê e escreve a memória e o PCSX2 2.8 não tem servidor GDB): lá fica o 🐞 Depurador do EE pelo PINE.

### 7.8 Regras e provas
- [~] R1. As regras do PS2 em `docs/ps2/REGRAS_DO_PS2.md` (e a regra 17 do `CLAUDE.md`), a skill `testar-ps2` (07/11). Falta o gate ps2 inteiro com tudo ligado.
