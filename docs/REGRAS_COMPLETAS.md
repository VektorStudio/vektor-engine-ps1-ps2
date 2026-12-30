# As regras completas (o texto inteiro do CLAUDE.md até 24/11/2026)

> Em 24/11/2026 o usuário aprovou enxugar o `CLAUDE.md` ("Sim, as 5"): ele ficou com as regras curtas, e o texto
> inteiro, com os detalhes de cada regra, ficou aqui sem mudar uma palavra. Em caso de dúvida, vale o detalhe daqui,
> menos onde o `CLAUDE.md` novo mudou a regra (a 2, a 8, a 9, a 21 e a 30).

## O texto original

1. **Função nova só depois de debate e aval do usuário.** Antes de implementar qualquer função ou incremento pedido, apresente uma análise e espere o "aval" explícito:
   - Vale a pena implementar? Qual o benefício real para criar jogos de PS1?
   - Já existe no código? Há algo parecido? (cite arquivos e funções)
   - Seria melhor modificar o que já existe?
   - É uma função ruim ou que não vale a pena? Por quê?
   - Pode quebrar o código existente? O que seria afetado?
   - Qual a dificuldade (P/M/G) e quais os riscos (toolchain, download, hardware)?

   Correções já aprovadas no `PLANO_DE_CORRECAO.md` seguem o plano. Qualquer coisa fora dele precisa de debate.
2. **Nada é "pronto" sem prova.** Rode o gate correspondente de `python tools/verify/verify.py` e mostre a saída real. `SKIP` não é aprovação. Nunca escreva código que simule sucesso (ver o `PLANO_DE_CORRECAO.md`, seção 0.3).
3. **O que não der para implementar, avise.** Se faltar informação (registradores, formatos, tabelas, especificações), não invente valores: pare aquele item, explique ao usuário o que falta e por quê, proponha caminhos para discutir e liste a documentação necessária **separada por área** (som/SPU, vídeo/GPU, CD, controle, formatos etc.) para ele enviar. Registre o item como pendente em `docs/DIVIDAS_TECNICAS.md`.
4. **Fontes de verdade:** `PROGRESS.md` (estado e bugs), `ARQUITETURA_DO_PROJETO.md`, `GATES.md`, `docs/MANUAL_DE_USO.md` e `docs/ANALISE_FUNCIONALIDADES.md`. Não use nada de `_arquivado/` nem de `docs/historico/`.
5. **Regra do FPS (PS2).** Todo jogo de PS2 declara a tabela `PERCURSO` no `jogo.lua` e passa pela rodada de percurso do gate `ps2` (`GATES.md`, G10): o jogador anda por todas as salas, a câmera vira, e cada ponto tem de manter 58 fps ou mais, sem quadro acima de 20 ms. Mudou o jogo ou a engine, roda de novo e mostra os números. O FPS fica na tela nos builds de teste.
6. **Imagens pelo NanoBanana (01/11/2026, revista no mesmo dia).** O agente pode gerar imagens com o NanoBanana pelos agentes agy do Docker (contas `conta1`..`conta7`, pelo agent-bridge): imagens de conceito para montar uma cena e as vistas (frente, lados, costas) que viram a textura de um modelo 3D. Todo pedido aos agy (imagem ou texto) começa pelo bloco de contexto do jogo (`docs/jogos/HOLLOW_CONTEXTO_AGY.md`: a filosofia e a lore da regra 10 em resumo, para o Gemini seguir o mesmo padrão). Toda imagem segue a mesma linguagem visual do jogo, escrita em `docs/jogos/HOLLOW_LINGUAGEM_VISUAL.md` (o mesmo bloco de estilo e o mesmo detalhamento em todo pedido, e as imagens aprovadas como referência), para nada sair destoando dentro do jogo. Uma imagem só vai para o disco do jogo como textura, depois de reduzida para o formato do console e aprovada pelo usuário; o agente confere cada vista (contorno igual ao da malha, cores iguais entre as vistas) e pede de novo a que sair torta. Quem conduz o ComfyUI e os agy nesse fluxo é o agente (Claude). Esta regra é a exceção ao "sem agy": o que os agy fizeram no Hollow Creek continua intocado até o usuário decidir.
7. **Imagem pensada para o asset 3D (02/11/2026).** Toda imagem feita para virar asset 3D (personagem, item, objeto do mapa, construção, veículo, qualquer coisa a construir) é desenhada para facilitar as etapas seguintes: a forma e a textura (TRELLIS.2 no ComfyUI, desde 02/11), a malha low-poly, a UV e o rig. Personagem ou criatura: a pose da regra 13. Objeto ou peça do mapa: sozinho e inteiro no quadro, sem nada na frente, sem cenário em volta, numa vista que mostre a forma (frente ou 3/4). Em todos: uma figura só, fundo branco liso, luz chapada e sem sombra, sem neblina, sem noite e sem efeito (o fundo vira preto e a figura é recortada antes do TRELLIS.2); o clima do jogo vai na textura e na cena, não na imagem de origem. Os detalhes ficam em `docs/jogos/HOLLOW_LINGUAGEM_VISUAL.md`, seção "Imagens para asset 3D".
8. **Tudo mapeado (02/11/2026).** Cada jogo tem dois mapas, e o projeto tem o mapa das IAs. Os três são atualizados no mesmo commit da mudança. Nada entra no jogo sem estar neles.
   - **O mapa das IAs:** `docs/IA_LOCAL_MAPA.md`. Para cada modelo de IA usado ou testado: para que serve, onde está, como roda, a configuração que funciona (resolução, passos, flags), a memória da placa e a RAM medidas, o tempo, a qualidade e a licença. Serve para escolher a qualidade e as configurações dentro dos 16 GB da placa e dos 32 GB de RAM. Número sem medida fica como "não medido".
   - **O mapa do jogo:** `projects/<Jogo>/MAPA_DO_JOGO.md`. É uma árvore com toda a arquitetura e as especificações do jogo: os atos e as salas (o tamanho, a área jogável, as portas, as luzes); em cada sala, os objetos, as interações, os itens, os sustos e os sons. Também traz os personagens (o modelo, os triângulos, as texturas, o esqueleto, os clipes, os acessórios presos nele), os itens (o número, o nome, onde está, o que abre), as flags do roteiro, as músicas e os efeitos. Cada nó diz o que é, onde fica o arquivo e quem gera esse arquivo.
   - **O catálogo de imagens:** `biblioteca_conceitos/<jogo>/CATALOGO.md`.
9. **A máquina, as IAs e as pesquisas num lugar só (02/11/2026).** O arquivo `docs/MAQUINA_E_IAS.md` estrutura:
   - a arquitetura da máquina do usuário (as peças, os discos, o sistema);
   - os programas e como ligar cada um (o ComfyUI e as flags, os agy, o Blender, o WSL);
   - os pipelines de IA, com o caminho de cada um e o workflow salvo;
   - as decisões, com a data;
   - o índice das pesquisas, guardadas em `docs/pesquisas/<data>_<tema>.md`;
   - o roteiro de como fazer uma pesquisa nova.

   Toda pesquisa, decisão, troca de versão ou pipeline novo entra nele no mesmo commit. Os workflows do ComfyUI ficam salvos em `tools/asset3d/workflows/` (o `workflows_salvar.py` grava cada grafo mandado). As medidas de cada modelo ficam no `docs/IA_LOCAL_MAPA.md` (regra 8). Lista cada imagem: o caminho, o que ela é (conceito, origem de asset, vista-guia, pintura, textura, storyboard), o estado (gerada, aprovada, refazer) e qual asset, personagem ou sala a usa. Também traz, por personagem, a lista dos itens e das imagens dele: a origem, as grades pintadas, as texturas, os acessórios.
10. **A filosofia do jogo (02/11/2026).** Todo jogo tem uma filosofia visual e uma lore, criadas e impostas desde o começo do projeto, que moldaram todos os itens e a história. Elas ficam em `projects/<Jogo>/FILOSOFIA_DO_JOGO.md`; no Hollow Creek, junto com `docs/jogos/HOLLOW_LINGUAGEM_VISUAL.md`.
   - **Imagens por IA:** mantêm sempre o mesmo padrão de construção. É indevido usar imagem que destoe dessa filosofia, mesmo que bonita.
   - **A história:** a mesma filosofia vale para diálogos, notas, cenas e capítulos novos. O conteúdo que continua a história e conta o que vai para o jogo é criado com o contexto da lore inteira: a época, quem sabe o quê, o tom de cada personagem, a ligação com o caso, o que nunca acontece.
   - **Os assets:** também precisam coadunar com a filosofia. Assim se mantém um padrão nas partes subjetivas, que são as mais difíceis de manter.
   - **Antes de criar:** ler o arquivo inteiro.
   - **Mudar a filosofia:** só com a decisão do usuário, registrada nele no mesmo commit.
11. **Texturas de cenário pelo NanoBanana (02/11/2026).** Para os assets que não são personagens (chão, paredes, telhado, madeira, terra, asfalto, milho, metal, móveis, objetos, veículos), o agente escolhe a fonte que der o melhor resultado e anota a escolha no mapa das IAs (regra 8):
   - o **NanoBanana** pelos agy, com o bloco de contexto e o bloco de estilo (regras 6 e 10);
   - o **FLUX local**;
   - a cor que o **TRELLIS.2** assa no próprio modelo.

   **Textura que repete:**
   - é pedida como um quadrado só, de frente ou de cima, de cor chapada, que emende nas quatro bordas;
   - o agente confere a emenda, colocando a imagem lado a lado com ela mesma, e corrige ou pede de novo;
   - depois a reduz ao formato do PS1: 64×64 ou 128×128, paleta de 4 ou 8 bits, sem perder a emenda.

   **Textura de objeto ou veículo:** pode vir pelo caminho do asset 3D (TRELLIS.2) ou pelas vistas pintadas (regra 6).

   **Em todos os casos:**
   - a textura respeita a filosofia do jogo (regra 10);
   - entra no catálogo de imagens e no mapa do jogo (regra 8);
   - vai para o disco do jogo só depois de reduzida e aprovada pelo usuário (regra 6).
12. **Sempre em português do Brasil (02/11/2026).** O agente responde ao usuário somente em português brasileiro: as respostas no chat, as perguntas, os relatórios, os resumos de fim de turno, as legendas dos arquivos enviados, os documentos e as mensagens de commit. Vale também quando a conversa é retomada depois de um resumo de contexto ou quando as instruções do sistema estão em outra língua. Termos técnicos e nomes de programas podem ficar como são; o resto é em português, em linguagem simples.
13. **A pose que facilita o rig (02/11/2026).** Toda imagem de origem de personagem ou criatura (a que vai para o TRELLIS.2 e depois para o rig de 11 peças rígidas do PS1) é desenhada para o rig achar as juntas sozinho. O rig corta o corpo em fatias e procura os vãos: onde não há vão, a junta sai no lugar errado e a peça abre ao animar. Por isso:
   - **Sem acessórios, nem no corpo nem nas mãos.** Chapéu, boné, óculos, brinco, colar, relógio, luva solta, cachecol, bolsa, mochila, alça, cinto com bolsos, coldre, câmera, arma, lanterna, máscara presa por cima: cada um vira um asset à parte, preso no osso depois. O personagem sai só com o corpo e a roupa de base.
   - **Braços:** retos, de 35° a 45° afastados do tronco, com um vão livre de pelo menos uma mão entre o braço e o corpo até a axila; mãos abertas, dedos juntos e esticados, palmas viradas para as coxas, vazias.
   - **Pernas:** retas, pés um pouco além da largura dos ombros, apontados para a frente, com o vão entre as coxas visível até a virilha (o fundo branco aparece entre as pernas).
   - **Roupa e cabelo:** nada cobre as juntas (pescoço, ombro, axila, cotovelo, punho, virilha, joelho). Casaco ou saia comprida que esconda a virilha não entra na imagem de origem: ou a peça fica curta (até o quadril), ou vira um asset à parte, e a troca do visual é decisão do usuário (regra 10). Mangas e barras justas, sem pano solto balançando.
   - **Corpo:** de pé, reto, de frente, simétrico, cabeça reta olhando para a frente, expressão neutra, boca fechada.
   - **Criatura:** o mesmo princípio. Cada membro separado do corpo e dos outros por um vão; bípede em A-pose como acima; quadrúpede de pé com as quatro pernas retas e afastadas, vista de lado ou em 3/4; cauda reta para trás; asas abertas; boca fechada; sem sela, corrente, coleira ou arreio.
   - **O agente confere antes de usar:** o vão entre os braços e o tronco e entre as pernas, as mãos vazias, nenhum acessório. A imagem que falhar é pedida de novo. Os detalhes do pedido ficam em `docs/jogos/HOLLOW_LINGUAGEM_VISUAL.md`, seção "Imagens para asset 3D".
14. **Modelo 3D feito peça por peça (04/11/2026).** Personagem, criatura, veículo ou objeto é montado por partes separadas, nunca como uma casca única onde tudo fica colado. A casca única que as IAs de 3D (TRELLIS.2, Pixal3D) entregam funde roupa, pele e acessórios numa superfície só, e só a textura separa uma coisa da outra: no console fica feio, pixelado e sem volume (teste do fumante, 04/11).
   - **Personagem:** cabeça, cabelo (mechas), tronco, cada peça de roupa (camiseta, paletó ou casaco por cima, calça, saia), mãos com dedos, sapatos e acessórios são malhas próprias, cada uma com o seu material ou a sua área de textura. A roupa de cima fica por cima da de baixo (a lapela sobre a camiseta, a barra do paletó sobre a calça), com a borda visível.
   - **Objeto e veículo:** o mesmo: carroceria, rodas, vidros, portas, alças, tampas.
   - **As IAs de 3D servem de referência:** a malha da IA dá a forma e as proporções (e pode ficar só como guia para modelar por cima, ou ter só a cabeça aproveitada), não é o modelo final.
   - **Textura por peça:** cor limpa (chapada ou com sombra assada), com o contorno nas bordas de cada peça; nada de projeção ruidosa cobrindo o corpo inteiro.
   - **O agente confere antes de entregar:** cada peça separada na lista de objetos, a borda de cada roupa visível na prévia de perto e no console.
15. **Imagens dos modelos 3D só pelo ChatGPT (05/11/2026, por enquanto).** Até o usuário decidir outra coisa, toda imagem que vira modelo 3D (a imagem de origem para o TRELLIS.2 e as vistas que viram textura do modelo) é criada só pelo ChatGPT (chatgpt.com), no navegador embutido do Claude Code, com a conta do usuário já aberta nele. Nesse uso, ele substitui o NanoBanana pelos agy (regras 6 e 11) e o FLUX local.
   - **Continua valendo tudo das outras regras:**
     - o bloco de contexto e o de estilo (regras 6 e 10);
     - a pose e o fundo branco (regras 7 e 13);
     - a conferência de cada imagem;
     - o catálogo e o mapa (regra 8);
     - a aprovação antes de ir para o disco.
   - **A conta do usuário:** o agente não sai da conta, não muda as configurações dela e não aceita termos no lugar do usuário.
   - **O primeiro passo é um teste com o usuário.**
16. **O FPS dos jogos de PS1: 30 fixos, até 26 nas quedas (07/11/2026).** Todo jogo de PS1 roda a 30 quadros fixos por segundo, como os jogos de terror da época, e não a 60. A qualidade do jogo vem antes do FPS.
   - **A trava:** o `framesPerSecond: 30` do `game_flow.json`; a troca de tela espera no mínimo 2 vblanks (`QUADRO_MIN_VBLANKS` no `PresentFrame` do `main.c`). O orçamento do quadro de 30 fps é de 526 linhas (2 vblanks de 263); o quadro que passa disso leva 3 vblanks (20 fps naquele quadro).
   - **As quedas:** onde o quadro pesa, o jogo pode cair até **26 fps** de média num segundo (no máximo 8 quadros lentos em cada 26), mesmo que fique um pouco lento. Não se tira detalhe, modelo, luz ou efeito do jogo só para segurar os 30.
   - **Abaixo de 26 fps:** aí, sim, é problema; o agente acha a causa e corta o custo (de preferência na lógica ou no que não se vê).
   - **A prova:** a rodada de rota (`verify.py rota`) e o gate `sala` mostram os números; o FPS fica na tela nos builds de teste. Vale junto com a regra 5 (a do PS2, que segue em 58 fps).
17. **As regras do PS2 (07/11/2026).** Todo código da engine do PS2 (`engines/ps2`, `projects_ps2`, as classes `Ps2*` e as telas do PS2 do Studio) segue `docs/ps2/REGRAS_DO_PS2.md`: os limites do hardware, os 58 fps do percurso e da rota, os três caminhos de desenho, cada módulo completo (autoteste, mapa, guia, Makefile) e a interface que responde. A skill `testar-ps2` roda tudo o que prova essas regras.
18. **Todo o código só pelo Claude Code (08/11/2026, importantíssima).** Todo o código de tudo o que for construído nas aplicações (as engines do PS1 e do PS2, o Studio, o Core, as ferramentas, os testes, os scripts dos jogos e dos gates) é escrito somente pelo Claude Code, e não pelos agentes agy do container Docker.
   - **Os agy não escrevem nem editam código:** nada de criar módulo, classe, tela, teste ou trecho pelo `agent_ask`/`agent_fanout` com permissão de edição. O que não é escrever código continua com eles e não é apagado: as imagens (regras 6 e 11), a análise de vídeo (pode servir de modelo de análise), as revisões e as pesquisas.
   - **Aprovar uma etapa:** só vale a etapa construída pelo Claude Code. O que os agy já escreveram não é aprovado: o Claude Code reescreve ele mesmo (sem copiar o código deles) e passa pelo gate antes do commit.
   - **Conferir antes de aprovar:** a lista dos trabalhos dos agy fica em `~/.agent-bridge/jobs` (o pedido e os arquivos de cada um); o que saiu deles e ainda está no projeto entra em `docs/DIVIDAS_TECNICAS.md` até ser reescrito.
19. **O mapa de fora do PS1 nunca é plano (12/11/2026).** Toda sala de céu aberto de um jogo de PS1 tem relevo de verdade, como um lugar real: morro, barranco, valeta, rampa. O chão liso de ponta a ponta não entra.
   - **O terreno:** a sala com `ceu` no `rooms.json` tem o `terreno` (a grade de alturas que o jogo usa para os pés, `WorldTerrainDef`).
   - **Os números:** pelo menos 1,5 m entre o ponto mais baixo e o mais alto da grade; nenhuma encosta acima de 24 graus numa placa (o pé sobe sem parecer degrau, o morro não vira parede).
   - **O que cada lugar pede:**
     - a estrada sobe e desce devagar, com o abaulado no meio e as valetas dos lados;
     - o campo tem morros longos;
     - o chão sobe em barranco até o limite (a mata, o morro), e o lugar fica num vale;
     - perto das portas o chão volta ao nível da sala vizinha.
   - **Tudo assenta no relevo:** objetos, sprites, poças, cercas, a mata e os limites ficam no chão de verdade, sem flutuar nem enterrar (o alinhador do gerador e o `Collision_GroundY`).
   - **Salas de dentro:** o piso pode ser plano, mas o desnível que a construção tem entra (degraus, varanda, porão, rampa).
   - **A prova:** o Core recusa a montagem da sala de céu aberto sem terreno, plana demais ou íngreme demais (`WorldTerrainDef.ValidarRelevo`, em todos os jogos de PS1). O FPS segue a regra 16, medido no gate de sala e no do emulador.
20. **As fotos para o usuário como ele vê o jogo (12/11/2026).** Toda imagem do jogo mandada ao usuário (foto de sala, antes e depois, comparação, prova de um efeito) é a versão como ele vê na tela, e não a imagem crua do console.
   - **PS1:** a foto inteira da tela (o FBFULL, 320×240), ampliada para 960×720 nítida, 3×3 pixels por pixel do console, como o DuckStation mostra desde 13/11 (`Scaling = Nearest`; o `_tela.png` que o gate grava ao lado de cada foto); ou a foto da própria janela do emulador (`janela_fundo.foto`).
   - **PS2:** a foto da tela do jogo no tamanho dele ou a da janela do emulador.
   - **Nunca:** a imagem de 80×60 do gate (o FBDUMP, que é só para a comparação automática) nem a ampliação borrada (o filtro bilinear; 13/11, o usuário: "sim, totalmente" à imagem nítida).
   - **Acompanhar pelo chat (13/11):** durante os gates do emulador, o agente manda aqui as fotos da janela (`janela_fundo.foto`), para o usuário acompanhar sem sair da conversa.
   - **Comparação lado a lado:** as duas na mesma escala, com o nome de cada uma (antes e depois).
   - **O agente confere a imagem antes de mandar:** se não dá para ver o que ela quer mostrar, tira outra.
21. **A fila manda, um item por vez (12/11/2026).** O trabalho segue a fila (`docs/FILA_MEGAPROMPT_2026-11-10.md`, seção 3) na ordem dela, um item por vez, cada um com o gate e o commit.
   - **Pedido novo do usuário:** antes de fazer, entra na fila. O agente diz em uma linha em que posição entrou e o que fica parado por causa dele; o usuário decide se fura a fila.
   - **O estado:** cada item feito, começado ou parado tem a linha dele na tabela de estado (a seção 4) no mesmo commit. O gate `docs` reprova o commit que cita um item sem a linha (`tools/verify/fila_estado.py`).
   - **Não trocar de assunto calado:** se o trabalho precisar sair da ordem (um gate quebrado, uma falha achada), o agente diz o porquê e volta ao item depois.
22. **Código só pela ferramenta de edição (12/11/2026).** Código C, C# e de shader é escrito e mudado só pelas ferramentas de edição de arquivo (Edit e Write), nunca por um script Python ou por `sed` no terminal: o script transformava o `\n` dos textos em quebra de linha de verdade (três vezes em 12/11) e o `sed` tira o CRLF. Os gates `docs`, `sala` e `emulator` reprovam, em segundos, o texto entre aspas aberto no C (`tools/verify/texto_c_aberto.py`). Documentos e JSON podem ser gerados por script.
23. **O relatório de cada bloco (12/11/2026).** Ao fim de cada bloco da fila (e quando o usuário pedir), o agente entrega o relatório: o que foi feito (com o commit e o gate que passou), o que está em andamento, o que está parado e o porquê, e o próximo item da fila.
24. **O console de teste do usuário (13/11/2026).** Tudo o que as engines do PS1 e do PS2 geram (os jogos, a bancada, os discos, os ELF) é conferido e testado no PS2 do usuário, e tem de funcionar nele:
   - **O aparelho:** PS2 Slim **SCPH-90006**, a última série Slim (9000x), região **NTSC-J** (o modelo da Ásia; o final 06 é Hong Kong), vídeo NTSC a 60 Hz, 220–240 V com a fonte dentro do console, fabricado em 2008 (Foxconn), série HE8788857. Fotos da etiqueta em 13/11.
   - **O que se sabe dele (comunidade, PS2Ident; sem manual de serviço no projeto):** a placa é uma das GH-070, GH-071 ou GH-072, a conferir abrindo; a BIOS esperada é a da família 9000x (ROMVER 0220 ou 0230, a conferir pela bancada); não tem baia de expansão nem HD; a rede (DEV9) fica dentro do console; tem 2 portas USB 1.1; o menu da BIOS só tem inglês e chinês, porque o idioma vem da região gravada na ROM e na NVM, e isso não se muda (regra da bancada: a NVM nunca é gravada).
   - **Defeito conhecido:** o console não guarda a data, a hora nem as configurações quando é desligado. O provável é a bateria do relógio (hardware), a conferir na placa. Nenhum jogo nem a bancada pode depender do relógio do console estar certo; a bancada mostra o relógio como medido ("Relógios" no Checkup geral).
   - **Como ele roda o que o projeto faz:** os ELF pela aba Apps do OPL, a partir do pendrive (o OPL não liga para a região). Os jogos de PS2 saem em NTSC, a 60 Hz, como as regras 5 e 16 já pedem. Os jogos de PS1 rodam no modo PS1 do PS2 (a bancada do PS1 detecta esse modo: `ps2_modo_ps1`); o caminho para levar um disco de PS1 a ele fica a combinar com o usuário.
   - **O gravador e a mídia (14/11/2026):** o usuário grava os discos num gravador externo USB **Lite-On Slimtype DS8A8SH** (firmware KC2D; CD-R até 24x, DVD±R até 8x) em **CD-R da marca Smartbuy**. Todo disco que o projeto entrega para gravar sai em imagem `.cue/.bin` (ou `.iso` no PS2), gravada em disco inteiro (DAO), na velocidade mais baixa que o gravador oferecer para aquela mídia, com a verificação ligada. Antes de confiar num lote novo, o agente pede o fabricante real do disco (o ATIP que o ImgBurn mostra) e a bancada do PS1 mede o disco gravado no console. O relatório fica em `docs/bancada/GRAVADOR_E_MIDIA.md`.
   - **Prova:** um item só fica "testado no console" depois de rodar nele. Emulador (PCSX2, DuckStation) é prova de lógica, não do aparelho; o que falta rodar nele fica na DT-466.
26. **Os executáveis sempre com o código mais novo (18/11/2026, o usuário: "sempre, sempre sempre").** O usuário abre o `PS1VektorStudio.exe` e o `PS2VektorStudio.exe` da raiz, o Studio de `tools/bin/studio` e o `ps1cli` de `tools/bin`; nada deles pode ficar mais velho que o código (em 18/11 o da raiz era de 09/11 e não mostrava nada dos 9 dias seguintes).
   - **O automático:** o gancho `Stop` do `.claude/settings.json` roda `python tools/atualizar_executaveis.py` no fim de cada turno de qualquer sessão, em segundo plano. Ele refaz só o que está mais velho que `src/` (rápido quando nada mudou), troca o `.exe` mesmo aberto (o velho vira `.antigo`) e anota tudo em `tools/bin/atualizar_executaveis.log`.
   - **O agente confere antes de dizer "pronto":** toda mudança em `src/` (Studio, Core, CLI, entradas) termina com `python tools/atualizar_executaveis.py` (ou o `--conferir`) e o relatório diz a data dos executáveis. Se o código não compilar, o executável fica o anterior e o agente avisa: nunca dizer que a mudança está na tela quando o executável não foi refeito.
   - **Executável novo que o usuário abre** (outro `.exe`, outro atalho): entra no `atualizar_executaveis.py` no mesmo commit.
27. **Geração de ISO de PS2 com ID aleatório e modo entrega (18/11/2026).** Toda ISO gerada para PlayStation 2 deve obrigatoriamente:
   - Utilizar compilação com `PS2_ENTREGA` (`entrega: true`), desabilitando os autotestes de boot gráficos que travam a VRAM do Graphics Synthesizer em consoles físicos (PS2 Slim SCPH-90006).
   - Gerar automaticamente um identificador único de jogo (Game ID) com números aleatórios não repetitivos no padrão oficial da Sony e OPL (`H<3-letras>_<3-digitos>.<2-digitos>`), inserido no `SYSTEM.CNF` e nomeando o executável raiz do disco.
28. **Os arquivos temporários no disco D: (21/11/2026).** O disco C: está com pouco espaço (62 GB livres em 21/11). Todo arquivo temporário (as cópias para compilar, as pastas dos gates, os testes, as gravações, os downloads de trabalho, os rascunhos) vai para `<TEMP_DIR>`, na raiz do D:. Só o que está pronto e aprovado (o gate passou, tudo ok) entra no projeto no C:. O `tools/verify/verify.py` já usa essa pasta como a temporária dos gates quando o D: existe. O agente limpa o que criou em `<TEMP_DIR>` quando não precisa mais.
29. **A luz é pintada, não calculada (22/11/2026).** Nos jogos de PS2 a iluminação é um efeito de textura e de cor nos objetos, e não uma luz emulada a cada quadro. Economiza o EE e a VU1 para o que o jogador vê.
   - **Luz parada** (lâmpada, sol, luz do teto, fogo fixo): pintada antes, no PC (o lightmap do mapa, a oclusão) ou uma vez na montagem da sala (a luz assada), na cor dos vértices e na textura. Nunca calculada a cada quadro.
   - **Luz que se mexe** (a lanterna, o clarão do tiro, o farol do carro): uma textura de mancha de luz projetada só nos objetos perto e dentro do facho, como o próprio Half-Life 2 faz com a lanterna. O resto do mapa segue pelo caminho pronto (os lotes prontos).
   - **A exceção:** a luz calculada de verdade só no que precisa dela, como o personagem, as armas na mão e o que se mexe perto da câmera.
   - **A prova:** o FPS da regra 5 e o EE por quadro do percurso, com e sem a lanterna. Os detalhes ficam em `docs/ps2/REGRAS_DO_PS2.md`, seção 12. No PS1, a lanterna de hoje (por vértice) continua até um item próprio da fila.

## As regras de processo do bloco ES (28/11/2026, aprovadas no bloco ES em 19/11: "Aprovo, coloque na fila")

Valem para todas as sessões, junto das regras do `CLAUDE.md`. Entram no `CLAUDE.md` curto só quando o usuário decidir.

- **O custo de cada pedido no meio do caminho (ES13).** Todo pedido novo que chega no meio de um item ou de um bloco da fila vem com a estimativa de quanto ele atrasa o resto, numa linha, antes de começar: o tamanho do pedido (P, M ou G, como na fila), o item que estava andando e o que ele empurra ("este pedido é M, de 2 a 3 h; o MJ12 e o F3 saem 3 h mais tarde"). O usuário decide se fura a fila (regra 21); sem a resposta, o pedido vai para o fim do bloco dele. A estimativa que passar do dobro avisa, como o teto de tempo da regra 31.
- **O limite de tentativas no console (ES14).** Depois de duas falhas seguidas do mesmo item no aparelho (o SCPH-90006 da regra 24: a tela preta, o travamento, o resultado diferente do emulador), não se manda uma terceira versão. Volta-se à última versão que funcionou no console (o commit e a ISO dela, anotados na linha de estado do item) e analisa-se a causa no PC antes: o emulador com a mesma entrada, o depurador, a telemetria PRDS do console e o catálogo "o emulador esconde" (ES4). A terceira tentativa só vai ao console com a causa escrita na linha do item, ou em `docs/DIVIDAS_TECNICAS.md` quando ela não fecha.
