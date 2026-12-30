# Claude Code Game Studios: comparação com o projeto (14/11/2026)

Pedido do usuário (14/11): analisar a pasta `Downloads/Claude-Code-Game-Studios-main` pelas regras de desenvolvimento dos
jogos de PS1 e PS2 deste projeto. Responder se dá para aproveitar algo, se ela serve para a IA entregar resultado dentro
do hardware de cada console, e o que falta baixar. Só leitura: nenhum script da pasta foi rodado.

## 1. O que é

- **O quê:** um modelo de "estúdio" para o Claude Code, sem jogo nem engine dentro. São só regras, agentes e skills.
- **Versão:** a 1.3.0 (`project.yaml`, 09/11/2026).
- **Licença:** MIT (Donchitos, 2026). Pode usar e adaptar, mantendo o aviso de copyright no que for copiado.
- **Tamanho:** 794 arquivos e 8,9 MB, quase tudo em Markdown e shell.

**O que tem dentro de `.claude/`:**

| Parte | Quantos | O que é |
|---|---|---|
| `agents/` | 49 | Papéis de estúdio: diretor criativo, produtor, designer, programadores, QA, release, áudio. Inclui 14 especialistas de Godot, Unity e Unreal |
| `skills/` | 78 pastas (209 arquivos) | Fluxos: `/start`, `/prototype`, GDD, épicos e histórias, sprint, code review, bug, playtest, balanceamento, localização, release |
| `rules/` | 14 | Regras por pasta: código de engine, de IA, de gameplay, de rede, de shader, de UI, de testes, de narrativa, dos arquivos de dados |
| `hooks/` | 18 | Scripts bash ligados no `settings.json`: SessionStart, PreToolUse (confere leitura, escrita e commit), Stop, PreCompact, Subagent |
| `scripts/` | 54 | Ajudantes bash e awk: o estado do projeto, o registro, as dívidas, o "one-shot" do protótipo web, o empacotamento para o itch.io |
| `engines/` | 4 linhas | Godot, Unity, Unreal e Web (Phaser, Pixi e Three, com `package-lock.json`) |
| `docs/templates/` | cerca de 60 | GDD, conceito, pilares, bíblia de arte, ficha de personagem, nível, curva de dificuldade, checklist de certificação |

- **O protocolo** (`CLAUDE.md`): "Pergunta → Opções → Decisão → Rascunho → Aprovação". O agente pede licença antes de cada
  escrita e nunca faz commit sem ordem.
- **A configuração** fica no `project.yaml`: a engine, o modo de rigor e a automação.

## 2. PS1 e PS2: o que ele sabe

- **Nada técnico.** A busca por PS1, PSX, PS2, MIPS, PSn00bSDK, ps2sdk, GTE e ponto fixo só acha citações de estilo
  visual (`genres/art-direction.md`: o "PS1 dithered" de *Signalis*, *Crow Country*, *ULTRAKILL*) e nomes dentro dos
  `package-lock.json` da Web.
- **As engines:** só Godot 4, Unity, Unreal 5 e Web. Os comandos de build, teste e smoke (`engines.tsv`) são dessas engines
  (gdUnit4, `npm test`).
- **As regras de código** valem para PC moderno, por exemplo:
  - "a IA cabe em 2 ms por quadro";
  - "zero alocação no laço quente";
  - "seguro entre threads";
  - "RAII".
- **Nenhuma conta dos limites dos consoles:** os 2 MB de RAM e 1 MB de VRAM do PS1, os 32 MB do PS2, a GTE em Q12, o
  "sem float" do PS1, os 16 KB da VU1, o orçamento de linhas por quadro, a SPU e o CD.
- **A certificação de console** (`templates/certification-console.md`): é o TRC de console atual (troféus, controle dos
  pais, suspender e voltar). Disso, só o cuidado com o save corrompido e com o cartão cheio vale para nós.

**Conclusão:** como está, ele não serve para a IA entregar resultado dentro do hardware de cada console. O que ele dá é
processo de produção genérico, e a parte técnica dele mira as engines modernas.

## 3. Comparação, item por item

| Tema | Claude Code Game Studios | Este projeto | Quem cobre melhor o PS1/PS2 |
|---|---|---|---|
| Regras do hardware | Nenhuma (engines modernas) | Regras 5, 16, 17, 19, 24 do `CLAUDE.md`, `docs/ps2/REGRAS_DO_PS2.md`, skills `jogo-ps1`, `jogo-ps2`, `testar-ps2` | **O projeto** |
| Prova de que funciona | Skills de QA (`/regression-suite`, `/soak-test`, `/smoke-check`) que chamam o teste da engine escolhida | `verify.py` com os gates `sala`, `rota`, `emulator`, `ps2`, `bancada`, os autotestes dentro do EXE/ELF, as fotos de referência e o FPS medido | **O projeto** (o deles nem roda sem Godot, Unity ou npm) |
| Sem alocação no quadro, perfil antes e depois | Regra `engine-code.md` (texto) | Regras do prompt Reversa, o gate P11 do malloc, a medida de linhas do quadro | **O projeto** (medido, não só escrito) |
| Processo de decisão | Pergunta a cada escrita; nada de commit sem ordem | Aval por função nova (regra 1), fila com um item por vez (regra 21), "decidir sozinha" no técnico, commit e gate por item | Os dois funcionam, mas o deles bate de frente com o modo autônomo que você aprovou |
| Documento de design (GDD) | Modelos completos: conceito, pilares, GDD, nível, curva de dificuldade, economia, facção | `FILOSOFIA_DO_JOGO.md` e `MAPA_DO_JOGO.md` (regras 8 e 10), `CATALOGO.md` | **Aproveitável:** os modelos deles têm seções que faltam aqui (pilares, curva de dificuldade, ritmo dos sustos) |
| Consistência da história | `/consistency-check`, `rules/narrative.md`, a ficha de personagem | Regra 10 (a lore inteira antes de criar) | **Aproveitável:** um conferidor da lore contra os diálogos e notas novos |
| Playtest e balanceamento | `/playtest-report`, `/balance-check`, `/difficulty-curve` | O robô de QA e a rota (medem o FPS e se trava), sem relatório de diversão nem de dificuldade | **Aproveitável** |
| Acessibilidade e localização | Checklist de acessibilidade, `/localize` | Idiomas e legendas no PS1/PS2 (LANGTEST), opções de brilho e volume | Em parte (o checklist ajuda a revisar as opções) |
| Escopo e corte | `/scope-check`, `/cut` | A fila e as DTs | Em parte |
| Memória entre sessões | `production/session-state/active.md` | `docs/PASSAGEM_DE_CONTEXTO.md`, `PROGRESS.md`, a memória do Claude | Equivalentes |
| Ganchos (hooks) | 18 hooks em bash que barram escrita, leitura e commit fora das regras deles | Os gates rodam no commit pelo `verify.py`; sem hooks próprios | Os deles não servem aqui (as regras são as deles) |

## 4. O que dá para aproveitar (e o que não)

**Dá para aproveitar** (adaptado, reescrito pelo Claude Code em português e com as regras deste projeto; cada um precisa
do seu aval antes, pela regra 1):

1. **Os modelos de documento de design:** pilares, curva de dificuldade, ficha de personagem, documento de nível. Entram
   como seções novas da `FILOSOFIA_DO_JOGO.md` e do `MAPA_DO_JOGO.md`, e não como arquivos soltos.
2. **Um conferidor de consistência da lore:** uma skill que lê a filosofia e o roteiro e aponta contradições nos diálogos e
   notas novos. Seria a regra 10 em forma de verificação.
3. **O relatório de playtest e de dificuldade:** um modelo para registrar o que você sentiu jogando no console (regra 24),
   ao lado dos números do robô.
4. **O checklist de acessibilidade:** para revisar a tela de Opções (contraste, legendas, mono, remapear botões) nos dois
   consoles.
5. **A ideia do "soak test":** deixar o jogo rodando horas no emulador e no SCPH-90006, conferindo o vazamento de memória e
   o cartão. Os gates de hoje rodam minutos.

**Não dá (ou não vale):**

- **Instalar o modelo inteiro no projeto.** Ele troca o `CLAUDE.md` e o `.claude/settings.json` (os hooks barrariam as
  nossas escritas e commits). Também põe mais 78 skills que se misturam com as nossas (`code-review`, `help`, `start`)
  e traz um protocolo que pede licença a cada arquivo.
- **Os 14 especialistas de Godot, Unity e Unreal, o "one-shot" Web e o empacotamento para o itch.io:** não têm nada a ver
  com o CD do PS1 nem com a ISO do PS2.
- **As regras técnicas dele:** as nossas já são mais duras e medidas (sem float no PS1, sem malloc no quadro, o orçamento de
  linhas, os 30 fps fixos do PS1 e os 58 fps do PS2).
- **A certificação de console:** é a das lojas atuais (troféus, controle dos pais), não a do PS1/PS2.

## 5. Ferramentas que faltam no PC

| Ferramenta | O modelo pede | No seu PC |
|---|---|---|
| Git | Obrigatório | Tem (Git for Windows, com o Git Bash) |
| Bash | Obrigatório (os hooks) | Tem (o Git Bash) |
| Python 3 | Obrigatório | Tem (3.14) |
| Claude Code | Obrigatório | Tem |
| Node.js | Só o caminho Web (Phaser, Pixi, Three) | Tem (v26.13.0) |
| **jq** | Recomendado (8 hooks) | **Não tem.** É opcional: sem ele os hooks leem o JSON pelo grep e nada se perde (`setup-requirements.md`) |
| Godot, Unity ou Unreal | Só se escolher essa engine | Não precisa: este projeto usa o PSn00bSDK e o ps2sdk, que já estão aqui |

Não é preciso baixar nada. Se um dia você quiser rodar o modelo à parte, numa pasta de teste e fora deste projeto, o único
que falta é o jq: `winget install jqlang.jq`. Isso é download e instalação, então fica para você decidir.

## 6. Recomendação

Não instalar o modelo neste projeto. Ele foi feito para jogos de PC em engines modernas, e o que dá a vantagem aqui
(as regras do hardware, os gates no emulador e no console, a fila e as provas) ele não tem. Trazer para dentro só as
partes de processo de design da seção 4 (itens 1 a 5), reescritas e ligadas às regras 8 e 10, se você aprovar. Elas
entram na fila depois do bloco atual (Reversa: P12, P28, P07, P08).
