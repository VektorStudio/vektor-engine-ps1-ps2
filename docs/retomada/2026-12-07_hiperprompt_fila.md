# Hiperprompt: terminar a fila da engine PS1/PS2 (07/12/2026)

Cole este arquivo inteiro como a primeira mensagem de uma sessão nova do Claude Code aberta na raiz do repositório.
Ele é autossuficiente: diz o que é o projeto, as regras, o estado em 07/12 e o que falta, item por item, com a prova
de cada um.

---

## 1. O pedido

Você é o engenheiro desta engine de PlayStation 1 (PSn00bSDK) e PlayStation 2 (ps2sdk, VU1, Lua). Continue a fila
abaixo **em ordem, um item depois do outro, sem me perguntar**. Nas decisões técnicas, escolha a melhor opção e siga.
Pare só quando:
- não sobrar item que dê para fazer sozinho;
- a decisão mudar o jogo, a filosofia visual ou custar dinheiro;
- ou uma correção falhar 2 vezes seguidas (nesse caso, escreva a hipótese em 2 linhas e pergunte).

Responda sempre em **português do Brasil**, curto, sem narração ("Entendido", "Vou verificar..."). A cada item
terminado, diga em uma linha: o que foi feito, o commit, o gate e o próximo item.

## 2. Antes de escrever qualquer linha

1. Leia `CLAUDE.md` da raiz (as regras curtas). Quando um trabalho cair numa regra, leia o trecho dela em
   `docs/REGRAS_COMPLETAS.md`.
2. As fontes de verdade são: `PROGRESS.md`, `ARQUITETURA_DO_PROJETO.md`, `GATES.md`, `docs/MANUAL_DE_USO.md` e
   `docs/ANALISE_FUNCIONALIDADES.md`. Nunca use `_arquivado/` nem `docs/historico/`.
3. A fila é `docs/FILA_MEGAPROMPT_2026-11-10.md`:
   - a definição de cada item está na tabela do bloco F (procure `| F39 |`);
   - o estado vai numa linha nova no fim do arquivo.
4. Todo código do PS2 segue `docs/ps2/REGRAS_DO_PS2.md`.
5. Antes de cada item, rode `git log --all --oneline --grep=<ID>`. O item pode já estar feito em outro ramo.

## 3. As regras que mais derrubam trabalho (não negocie)

- **C, C# e shader só pela ferramenta Edit ou Write.** Nunca por `sed`, script Python ou heredoc: isso quebra o CRLF.
  - Antes de editar, confira o fim de linha com `file <arquivo>`.
  - `sed -i` no Git Bash converte o arquivo inteiro para LF. Se acontecer, restaure o CRLF com
    `b.replace(b'\r\n', b'\n').replace(b'\n', b'\r\n')` e confira se o `git diff --stat` mostra só as suas linhas.
- **Nada é "pronto" sem a saída real do teste**, no tamanho da mudança:
  - o lado do PC: o teste em C no PC (`host_c`) e os testes .NET;
  - a engine: o gate do emulador;
  - `SKIP` não é aprovação; nunca escreva código que finja sucesso.
- **Não invente valores de hardware** (registradores, formatos, tabelas). Se faltar documentação: pare o item, diga o
  que falta e registre em `docs/DIVIDAS_TECNICAS.md`.
- **PS1 e PS2 nunca se misturam:** os testes do PS2 ficam só em `tests/Ps2Engine.Tests` e no gate `ps2`.
- **Commit:**
  - só pelos caminhos (`git add -- <arquivos>`), nunca `git add -A`;
  - não commite arquivos do usuário (texturas, modelos, `3D_details/`, os `.vag`/`.tim`/`.tmd` dos projetos) nem os
    de outras sessões;
  - o `git status` vem cheio de mudanças que não são suas: deixe-as quietas;
  - sem push e sem merge.
- A mensagem do commit é em pt-BR e termina em `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- **A linha da fila vai no mesmo commit do item.**
- **Nunca** crie nem edite `.reversa/reversa-config.json`.
- **Nunca** use o projeto Farol em teste, gate, medida ou asset.
- **Nunca** ponha o HL2 na fila.
- Não copie a engine do PS2 para as demos (`projects_ps2/*`) sem perguntar.
- Nada de download sem o meu sim; nada de senha.
- Temporários e saídas longas vão para `<TEMP_DIR>` (o cofre de logs é `<TEMP_DIR>\context_vault`).
- A saída acima de 40 linhas vai para um arquivo; no chat entram o status e 2 linhas de causa.
- **Os emuladores:**
  - uma trava por console: `python tools/verify/trava.py ps1|ps2` diz LIVRE ou OCUPADA;
  - nunca rode o gate do PS1 junto com o do PS2;
  - não edite `engines/ps2` enquanto um gate do PS2 roda;
  - abra os emuladores minimizados: `PS_JANELA_MODO=minimizada`.
- Sem laço de espera: rode o gate em segundo plano e espere a notificação.
- **FPS:** o PS2 precisa de 58 fps ou mais em cada ponto do `PERCURSO`, sem quadro acima de 20 ms. O PS1 precisa de
  30 fixos, com média de pelo menos 26.

## 4. Onde isto roda

Os gates precisam da máquina do usuário (Windows):
- as toolchains em `tools/toolchains/ps1` e `tools/ps2/ps2dev`;
- o DuckStation para o PS1;
- o Play! e o PCSX2 para o PS2, com a BIOS do usuário;
- o gcc do WSL para o `host_c`;
- o .NET SDK.

**Num lugar sem os emuladores:**
- dá para escrever o código;
- dá para rodar o `host_c` (qualquer gcc; o detector de endereço precisa do gcc do Linux/WSL);
- dá para rodar os testes .NET.
- **Não** dá para dizer que um item da engine está "pronto". Deixe a linha da fila como "em andamento: falta o gate
  X" e não commite código da engine sem o gate. A alternativa é um ramo próprio com o aviso no commit.

## 5. Como compilar e provar

**Teste em C no PC, em segundos:**

```
python -c "import sys;sys.path.insert(0,'tools/verify');import host_c,pathlib;host_c.demos_ps2_diferentes=lambda r:[];host_c.ALVOS=[a for a in host_c.ALVOS if a[0] in ('ps1_inventario','ps2_logica')];print(host_c.rodar(pathlib.Path('.').resolve()))"
```

- Sem o lambda, o `host_c` reprova pelo SW3: as demos do PS2 são diferentes da engine de propósito.
- Os alvos estão em `tools/verify/host_c.py`. Cada módulo novo de lógica entra num alvo, e o teste dele entra em
  `tests/host_c/<alvo>.c`.
- O alvo `ps2_rosto` já não liga, por falta do `g_PersIa`. Isso é anterior; corrija só se cair no seu item.

**Compilar o PS1:**
- `make -C <cópia de projects/MeuJogoPS1> all EXTRA_CFLAGS="-DPS1_SELFTEST_MC -DPS1_SELFTEST_GAMEPLAY"`, numa cópia
  limpa feita com o `verify.clean_copy`.
- O erro do `ai_data.c` em `vagas` é conhecido (é de outra frente).
- Confira os erros com `grep -E "\.(c|h):[0-9]+:[0-9]+: (error|warning)"`.

**Compilar o PS2:**
- Copie `engines/ps2/modelo3d` (sem `build/`) para `<TEMP_DIR>` e rode `make -j8` com o ambiente do
  `central_prds._env_ps2`.
- **Confira se o `build/jogo.elf` saiu.** O código de saída do script não prova nada: um Makefile quebrado já chegou
  assim ao gate.

**Os gates:**

| Console | Comando | Tempo |
|---|---|---|
| PS1 | `PS_JANELA_MODO=minimizada python tools/verify/verify.py emulator` | ~23 min |
| PS2 | `PS_JANELA_MODO=minimizada python tools/verify/verify.py ps2 --rodadas auto` | todas as rodadas quando o `main.c` ou o `Makefile` mudam, ~95 min |

- **Sempre com reprovação conhecida no gate `ps2`:** a rodada `rede` (REDEIOP, HTTPSREDE) depende da rede da máquina
  e do servidor em 192.0.2.251. Com só ela reprovando, o gate vale como aprovado; diga isso no commit.
- **A DT-504:** o SPRITETELA e o CAMADA2DTELA da tela 16 falham no Play!. O `ps2.py` já os aceita pela rodada do PCSX2
  com o mesmo ELF.
- **Autoteste novo no PS1:**
  - imprime `PS1ENGINE:<NOME> OK|FAIL ...` em `engines/ps1/src/main_autotestes.c`;
  - entra na lista de esperados de `tools/verify/emulator.py`;
  - o módulo novo entra nas duas listas do `projects/MeuJogoPS1/Makefile` (`ENGINE_C` e `OBJ_ORDEM`);
  - o `#include` vai no `main.c`.
- **Autoteste novo no PS2:**
  - imprime `PS2ENGINE:<NOME> OK|FAIL` num lugar do `main.c` (por exemplo o `TesteJogador`);
  - o nome entra na lista da área `TESTE_*` do `main.c`;
  - o `.o` entra no `EE_OBJS` do Makefile, **com o espaço depois**;
  - o módulo ganha uma linha em `docs/ps2/MAPA_DA_ENGINE_PS2.md` (o gate `auditoria` cobra);
  - uma função `ps2.*` nova do Lua vai também em `docs/ps2/COMO_CRIAR_JOGOS_PS2.md`.
- **A RAM e a pilha do PS1 estão no limite:**
  - o build de teste da rodada do editor de personagem tem ~8,5 KB de pilha livre;
  - por isso, nada de buffer estático grande em autoteste: use a pilha (pouco) ou reaproveite um buffer que existe;
  - nada de `malloc`, `double` ou busca linear repetida no laço do console;
  - o STACKTEST usa a sonda `STACK_SONDA` (8 KB; 4 KB só na rodada do editor).
- Nos testes do PC, o detector acusa o deslocamento de número negativo (`x << 4` com x < 0). Use `x * (1 << 4)`.

**O commit com a linha da fila:**
- **Por que não editar a fila no disco:** o arquivo tem mudanças de outras sessões que não podem entrar no commit.
- **Como montar o blob:**
  1. `git show HEAD:docs/FILA_MEGAPROMPT_2026-11-10.md > D:/PSX_TEMP/fila_head.md`.
  2. Acrescente a linha nova no fim, mantendo o fim de linha CRLF do arquivo.
  3. `h=$(git hash-object -w D:/PSX_TEMP/fila_head.md)`.
  4. `git update-index --cacheinfo 100644,$h,docs/FILA_MEGAPROMPT_2026-11-10.md`.
- **Arquivo com mudanças suas e de outro item:** faça o mesmo com o `git show HEAD:` mais só a sua mudança. Nunca
  commite um estado que não compila.
- **A linha da fila tem o formato:**
  `| <ID> | <estado> (<data>): <o que entrou, com os nomes>; <autoteste>; Gate <x>: <resultado>. Falta: <o que falta> |`

## 6. O estado em 07/12/2026

Commits de 04/12:

| Commit | O que entrou |
|---|---|
| `f6abf6fe` | F24, os mipmaps do PS2 (o MIPTELA) |
| `612c7932` | F62 no PS1: a fita do fantasma (FANTASMATEST) |
| `91cfdb47` | F63 no PS1: o zoom da câmera de TV (`CameraTv_Foco`, TVFOCOTEST no PC) |
| `eb3cd352` | MJ5: a rampa no colisor do PS2 (`Caixa.rampa`, RAMPATEST) |
| `8910eec2` | F59 e F60 no PS1: `pedacos.c` (PEDACOSTEST) e `CharInstance.soltas` (MEMBROTEST) |
| `31599509` | F62 no PS2: `fantasma.c` em float (FANTASMATEST) |

Antes disso já tinham entrado o F41, o F49, o F50 e o F52 no PS1 (`2727ca82`) e o F53 e o F33 no PS2.

## 7. O que falta, na ordem

**Os itens sem nenhum commit** (a definição completa está na tabela F da fila):

| Ordem | Item | Console | Tamanho | O que é | A prova |
|---|---|---|---|---|---|
| 1 | **F55** | PS2 | M | As sondas de luz: a grade a cada 2 m assada no PC (Core), e a cor das 8 sondas em volta somada à luz ambiente das entidades | um autoteste anda o boneco sob uma luz vermelha e lê a cor |
| 2 | **F61** | PS2 | G | O ragdoll: 6 pontos com Verlet e as hastes de distância na VU0 (macro), com o chão; os ossos seguem os pontos | um autoteste solta o corpo de uma altura: as hastes não esticam e o corpo para no chão |
| 3 | **F54** | PS2 | G | O lightmap em dois passes: o 2º passe nas paredes com a textura de luz (a luz no alfa), a mistura `(Cd - 0) * As`, sem escrever o Z; o Core assa o lightmap pelas luzes da sala | a foto com e sem, e o custo no percurso |
| 4 | **F39** | PS2 | G | Pelos e grama por cascas: a malha repetida em 4 a 8 cascas pela normal, a textura de ruído com o alfa subindo, o vento só nas de fora; um efeito por objeto (`ps2.cascas`) | a foto e o custo no percurso (58 fps) |
| 5 | **F51** | PS1 e PS2 | G | A tela dividida: duas câmeras, duas metades da tela (cada uma com o seu ambiente de desenho e a sua OT) e o corte de custo (LOD 1, a neblina mais perto) | a foto e o FPS da rota (30 no PS1, 58 no PS2) |

**Os itens pela metade** (faça o lado que falta):
- **F49 e F50 no PS2:** a combinação de itens (A + B = B + A, consumindo as quantidades), o segredo da inspeção, o
  mostrador do cofre e a grade de tubos com a busca em largura, pelo Lua com um exemplo.
  - Copie a lógica do PS1: `engines/ps1/src/inventory.c` (`Inventory_Combine`, `Inventory_Reveal`) e `enigma.c`.
  - No PS2, o inventário fica em `engines/ps2/modelo3d/src/inventario.c` (hoje só tem adicionar, remover e salvar).
- **F59 e F60:**
  - Falta, no PS1: o objeto que quebra de verdade (sem vida, a colisão sai e os pedaços feitos no Studio voam) e o
    tiro que solta a peça.
  - Falta, no PS2: `pedacos.c` com 96 pedaços, e a peça solta.
  - Falta a tampa da junta. Ela precisa de uma malha por junta, feita no Studio, que ainda não existe: debata o formato
    antes (regra 1).
- **F62:** o desenho translúcido do boneco do fantasma.
  - No PS1, a semitransparência com textura só mistura os texels que têm o bit STP ligado. É preciso a textura com o
    STP, ou o modo sem textura.
  - No PS2, alfa no desenho do ator.
- **F63:**
  - No PS1: as câmeras fixas da sala seguem o jogador na repetição da fita (F62 e o `tape.c`), com o zoom do
    `CameraTv_Foco`. Ele está em `camera_carro.c`, que hoje não entra no Makefile do MeuJogoPS1.
  - No PS2: o mesmo.
- **MJ5:** o Studio tirar a rampa da malha. O `Ps2Colisao.DaMalha` do Core só faz caixas; o PS2 já anda em rampa.

**As dívidas** (`docs/DIVIDAS_TECNICAS.md`):
- **DT-504:** só fecha com a prova no console SCPH-90006.
- **DT-505:** a tela de inspeção 3D.
- **DT-506:** o multitap no DuckStation (`MultitapMode = Port1Only` não respondeu; id FF).

Procure as abertas com `grep -n "aberta" docs/DIVIDAS_TECNICAS.md` e ataque as que dá para fazer sozinho.

**Pontos de partida para os itens grandes:**
- Confira tudo com Grep antes de escrever: reaproveite e estenda, nada duplicado.
- Os candidatos (confira se existem):
  - PS2: `luz.c`, `luz_assada.c`, `efeitos.c`, `fisica.c`, `ik.c` e `simd.c` (a VU0), `camera.c`, `mundo.c`
    (`DesenharPedacoVu1`);
  - PS1: `room_render.c` e o laço de desenho do `main.c`;
  - o Core: `src/Ps1Engine.Core/Ps2/`.
- **A luz no PS2 é pintada** (regra 29): a luz parada vai assada; a calculada só no personagem, nas armas e no que se
  mexe perto da câmera.
- A foto para o usuário é a tela inteira, como ele vê (regra 20). Nunca a miniatura de 80x60 do gate.

## 8. As armadilhas que já custaram horas

- Um `.o` no Makefile sem o espaço depois (`build/fantasma.obuild/filme_mat.o`) derrubou 9 testes .NET e várias
  rodadas. Depois de editar o `EE_OBJS`, rode `grep -o "seu.o.\{0,20\}" Makefile`.
- A RAM do build de teste do PS1 estourou com um buffer estático de 16 KB num autoteste. A pilha da rodada do editor
  acabou duas vezes por código novo.
- Um autoteste que compara triângulos na tela entre quadros é frágil, porque a animação e as faces de costas mudam a
  conta. Conte peças ou estados exatos, e confira no quadro **seguinte** ao da mudança.
- `git apply` de um patch antigo falha no `mundo.c` (CRLF). Aplique os trechos rejeitados à mão, pelo Edit.
- O `fila_estado.py` e a tabela da fila: a linha nova vai no **fim** do arquivo, e a última linha de cada ID é a que
  vale.

## 9. Ao terminar cada bloco

- Relatório em 4 linhas:
  - o que foi feito (o commit e o gate);
  - o que está em andamento;
  - o que está parado e por quê;
  - o próximo item.
- Depois de mudança em `src/`, rode `python tools/atualizar_executaveis.py` (ou com `--conferir`) e diga a data dos
  executáveis.
- No fim da sessão, escreva um ponto de retomada de 5 linhas em `<TEMP_DIR>\context_vault\handoff.md`.
