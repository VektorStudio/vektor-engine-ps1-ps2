# Item 51 — A pasta "ps1ps2 2d e 3d" (2026-10-16): análise

Pedido do usuário em 2026-10-16: avaliar todas as pastas, arquivos e PDFs de `Downloads\ps1ps2 2d e 3d`; pôr no manual
principal da engine em PDF, com as especificações técnicas; fazer a engine 2D do PS1 e do PS2 com a documentação e a
forma de produzir o jogo 2D; aplicar o que servir em cada engine; avisar o que faltar.

## O que tem na pasta (145 MB, 2820 arquivos)

| Item | O que é | Licença | Serve para quê aqui |
|---|---|---|---|
| `PS2Docs-main/` — 9 manuais da Sony (GS, GS Supplement, EE Overview, EE User's, EE Core User's, EE Core Instruction Set, VU User's, VU Instruction, SPU2 Overview) | Os manuais oficiais de hardware do PS2 | "SCE Confidential" (cópias de arquivo) | **Muito útil como referência** para escrever código próprio: têm o que travava as DTs 101 (o TPC da VU1), 102 (o arranjo do PSMZ32 lido como textura), 104 (a transferência do GS para a memória, "Local → Host", seção 4.2.2), 106 (o arranjo das páginas e blocos do GS) e a regra do FBA (DT-107). **Não podem ser copiados** para o manual da engine (são da Sony): o manual cita as seções |
| `PS2Docs-main/LESSONS_LEARNED` (.md e .pdf, 63 páginas) | Regras práticas de PS2 (GS, EE, IOP, SPU2, ps2gl, recorte, vídeo, cartão, emuladores × console) | Sem licença declarada | Referência: conferir a engine regra por regra; não copiar o texto |
| `PS2Docs-main/ps2textures.md`, `BOOKMARKS.md`, `COPETTI_PS2_ARCHITECTURE.md` | O formato TIM2 (.tm2), um índice dos manuais e um artigo sobre a arquitetura | TIM2: do OpenKh (Apache-2.0); o artigo do Copetti tem licença própria | O TIM2 vira importação/exportação no Studio do PS2; os outros, referência |
| `Manual-de-Desenvolvimento-Games-Site-Download.pdf` (442 páginas) | Livro genérico de jogos em **C# com Unity e Godot**: POO, arquivos, colisão (caixa, círculo, polígono, quadtree), câmera, design de níveis, um jogo de tênis 2D | © Condor Digital, "proibida a reprodução" | **Não é documentação de PS1 nem de PS2.** Os conceitos de jogo 2D (laço do jogo, sprites, colisão, câmera, níveis, pontuação, menu) orientam o desenho da engine 2D; o texto não pode ir para o manual |
| `OpenKh-master/` (2532 arquivos) | Ferramentas de Kingdom Hearts em C# (formatos dos jogos KH, TIM2, o arranjo de texturas do GS) | Apache-2.0 | O leitor de TIM2 e o arranjo (swizzle) das texturas de 8 e 4 bits do GS podem ser reaproveitados (com o aviso de licença); os formatos do KH são de um jogo só |
| `psyqo-madnight-engine-main/` | Uma engine 3D de PS1 sobre o psyqo | LGPL-2.1 | Só referência de ideias (o código LGPL não entra no jogo de PS1, que é ligado estático) |
| `OmegaTech-main/`, `OTEditor-main/` | Uma engine e um editor de PC (raylib) com "visual de PS1" | MIT | Não rodam no console. As ideias (emissores de ruído, linguagem de script, nível em texto, filtros de tela) já existem na engine; nada novo a aplicar |
| `PS-GTE-master/` | A GTE do PS1 refeita em Verilog (FPGA) | GPLv2 | Nada a aplicar (é hardware; o PS1 de verdade já tem a GTE) |

## O que dá para fazer (item 51, em partes)

- **51a — As dívidas destravadas pelos manuais da Sony**, com código próprio e prova no gate: DT-104 (o leitor do GS
  para a memória, que destrava a mira na tela de 16 bits), DT-101 (o TPC da VU1 na tela de crash), DT-106 (o .txd nativo
  de PS2, com o arranjo do GS), DT-102 (o PSMZ32 lido como textura). A DT-107 ainda depende do console.
- **51b — TIM2 (.tm2)** no Studio do PS2: importar e exportar (pelo formato do OpenKh).
- **51c — A conferência da engine pelo LESSONS_LEARNED:** cada regra do livro contra o que a engine faz, com a lista
  do que falta.
- **51d — A engine 2D do PS1** (`runtime` próprio de 2D sobre o PSn00bSDK): mapas de blocos (tiles) em camadas com
  rolagem e paralaxe, sprites animados, câmera, colisão com o mapa e entre sprites, HUD e texto, som, menu e save; no
  Studio, o editor de mapa e de sprites e o 2D liberado na tela inicial; a prova no gate do emulador.
- **51e — A engine 2D do PS2** (`engines/ps2/modelo2d`): o mesmo pelo GS (SPRITE, texturas de 4 e 8 bits), em
  640x448; a prova no gate ps2.
- **51f — O manual principal em PDF** (PS1 e PS2): texto próprio, com as especificações técnicas de cada console (os
  números do hardware e as seções dos manuais onde estão), como fazer o jogo 3D e o 2D em cada engine, os comandos e
  os limites; gerado pelo Studio a partir dos documentos do projeto.

## O que falta (precisa de você)

1. **A documentação de 2D de console:** o livro da pasta é de Unity e Godot (PC). Para a engine 2D, eu sigo os
   conceitos dele com o hardware que já conheço (a GPU do PS1 e agora o manual do GS). Se você tiver um documento sobre
   o **tipo de jogo 2D** que quer (plataforma, visão de cima, luta, navinha, RPG), ele define o que vem primeiro.
2. **Os direitos:** os manuais da Sony e o livro da Condor Digital não podem ser copiados para o manual da engine. O
   manual leva o nosso texto e cita onde está cada coisa.

## As escolhas do usuário (2026-10-16)

- A engine 2D atende os **quatro tipos**: plataforma, visão de cima (RPG/aventura), navinha e luta. Isso pede, em cada
  engine: mapa de blocos em camadas com rolagem e paralaxe (plataforma, visão de cima), rolagem automática e muitos
  objetos na tela (navinha), sprites grandes com caixas de golpe por quadro (luta), e as peças comuns (sprites
  animados, câmera, colisão, HUD, texto, som, menu e save).
- O manual em PDF: **texto próprio com as citações** (os PDFs com direitos ficam na pasta do usuário).
- A ordem: **as dívidas destravadas (51a) e o TIM2 (51b) → a engine 2D (51d PS1, 51e PS2) → o manual (51f)**; a 51c
  (a conferência pelo LESSONS_LEARNED) junto das dívidas.
