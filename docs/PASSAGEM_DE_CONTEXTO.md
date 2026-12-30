# Passagem de contexto (21/10/2026)

Este documento é para quem começa uma conversa nova sobre o projeto (outra aba do Claude, ou outra pessoa). Ele junta
o estado do código, as regras, o que está no computador fora do git, as dívidas técnicas e a fila do que falta.
**Leia inteiro antes de mexer em qualquer coisa.** Os detalhes de cada dívida estão em
[DIVIDAS_TECNICAS.md](DIVIDAS_TECNICAS.md); o estado de cada parte, em [../PROGRESS.md](../PROGRESS.md).

## 1. O que é o projeto

Um estúdio (a **Vektor Engine**, em C# com Avalonia) para fazer jogos de PlayStation 1 e de PlayStation 2, com uma
engine própria para cada console:

| Parte | Onde | O que é |
|---|---|---|
| Studio (janela) | `src/Ps1Engine.Studio/` | A janela do PS1 (`MainWindow`) e a janela do PS2 (`Views/Ps2Window`), separadas |
| Core (a regra) | `src/Ps1Engine.Core/` | Conversores, build, Produção IA (`Producao/`), tudo do PS2 em `Ps2/` |
| CLI | `src/Ps1Engine.Cli/` | O `ps1cli` (o mesmo que o Studio faz, pela linha de comando) |
| Engine do PS1 | `runtime/` e o jogo `projects/MeuJogoPS1/` | C sobre o PSn00bSDK (MPL) |
| Engine do PS2 | `engines/ps2/modelo3d/` | C sobre o ps2sdk/gsKit (AFL-2.0), VU1 em `vu1.vsm`, Lua 5.4 no jogo |
| Jogo de demonstração do PS2 | `projects_ps2/OFarolDaIlhaCinza/` | "O Farol da Ilha Cinza": a vitrine da engine e o percurso do FPS |
| Testes | `tests/Ps1Engine.Tests/` (PS1) e `tests/Ps2Engine.Tests/` (PS2) | xUnit; o que é comum fica em `tests/Comum/` |
| Gates | `tools/verify/verify.py` | A prova de que algo funciona (ver a seção 3) |

## 2. As regras do usuário (valem sempre)

1. **Tudo em português do Brasil, em linguagem simples.** O usuário não lê inglês. Nada de termos em inglês sem
   explicar; relatórios, mensagens e documentos em pt-BR.
2. **Função nova só depois de debate e aval** (`CLAUDE.md`, regra 1): vale a pena? já existe? quebra algo? dificuldade?
   Espere o "aval" explícito. IA nova: análise de prós e contras e licença antes.
3. **Nada é "pronto" sem o gate** e a saída real dele. `SKIP` não é aprovação. Nunca simular sucesso.
4. **Não inventar valores.** Se falta documentação (registrador, formato), pare, explique, peça a documentação
   separada por área e registre em `DIVIDAS_TECNICAS.md`.
5. **Nunca misturar PS1 e PS2:** testes do PS2 só em `tests/Ps2Engine.Tests` (rodam no gate `ps2`); nada de PS2 na
   janela ou nos testes do PS1.
6. **Regra do FPS (PS2):** todo jogo de PS2 declara a tabela `PERCURSO` no `jogo.lua`; cada ponto com 58 fps ou mais e
   nenhum quadro acima de 20 ms (gate `ps2`, `GATES.md` G10).
7. **Não commitar os arquivos do usuário:** `3D_details/`, os assets em `projects/*` e `projects_ps2/*` que ele cria no
   Studio, `cache/`, `docs/imagens_viewport/`, o `ik.c` (só o fim de linha mudou, nos dois lugares), o
   `pipeline_de_c_digo_ps2_e_megaprompt_para_engine_pr_pria.md` e `projects_ps2/MeuJogoPS2Novo2/`. Adicione ao git
   **arquivo por arquivo**, nunca `git add -A`.
8. **Licenças:** nada da Sony, do RenderWare original nem do PsyQ; nada de IA não comercial ou AGPL (o modelo padrão do
   rembg, o BRIA RMBG-2.0, é não comercial: não usar). Manuais da Sony só como consulta: texto próprio com citação.
9. **Segurança:** nunca digitar senha, token ou dados pessoais (o login do Hugging Face e o registro da Stability são do
   usuário); download só com permissão; nunca capturar a tela do usuário nem mandar teclas para as janelas dele.
10. **Fim de linha:** muitos arquivos são CRLF. Ao reescrever um arquivo inteiro, confira que continua CRLF (o
    `git diff --stat` mostrando centenas de linhas num arquivo com 2 mudanças é sinal de que virou LF).

## 3. Como provar (os gates)

```
python tools/verify/verify.py <gate> [<gate> ...]
```

| Gate | O que prova | Tempo |
|---|---|---|
| `dotnet` | Compila tudo e roda os testes .NET do PS1 (último: 666 aprovados, 0 falhas) | ~11 min |
| `ps2` | Compila a engine do PS2, roda no Play! e no PCSX2, boot pela ISO, o percurso do FPS do Farol e os testes .NET do PS2 (último: 126 aprovados, 0 falhas) | ~27 min |
| `emulator` | O jogo do PS1 no DuckStation com os marcadores (ex.: `TALKTEST`) | — |
| `auditoria` | O código das engines contra o Studio, o Lua e os mapas (`docs/MAPA_DA_ENGINE_PS1.md`, `docs/ps2/MAPA_DA_ENGINE_PS2.md`) | segundos |
| `docs` | Todo caminho citado nos documentos existe | segundos |
| `pytools` | Os testes das ferramentas em Python (último: 39) | segundos |
| `depurador` | O depurador do PS1 pelo GDB do DuckStation | — |

Os outros: `runtime`, `game`, `iso`, `assets`, `antifake`, `material`, `pilha`, `hotreload`, `estrutura`, `fita`.
Ver [../GATES.md](../GATES.md). Rodar os testes de uma parte só (mais rápido, mas **não substitui o gate**):
`dotnet test tests/Ps2Engine.Tests --filter "FullyQualifiedName~Ps2ModelosTests"`.

## 4. O que está no computador, fora do git

| Pasta | O que tem |
|---|---|
| `tools/ia/` | As IAs da Produção IA: `llamacpp/`, `sdcpp/`, `py/` (Python 3.11 do TripoSR e do Kokoro), `modelos/` (Qwen2.5-1.5B e Coder-14B, Qwen3-Coder-30B, FLUX, SD 1.5, TripoSR, Kokoro, Depth-Anything). Instaladas por `tools/ia_workers/instalar.sh` |
| `tools/ia/python312/` e `tools/ia/rocm/` | O Python 3.12 e o PyTorch da AMD (ROCm 7.2.1, placa RX 9060 XT de 16 GB): `tools/ia_workers/instalar_amd.sh` |
| `tools/ia/sf3d/` | O código do Stable Fast 3D, com as extensões C++ já compiladas (os ajustes do MSVC em `tools/ia_workers/amd/`) |
| `tools/ps2/ps2dev/ps2dev` | O compilador do PS2 (ps2dev v2.0.0) |
| `Documents/ps2-bios-todos-os-bios` | As BIOS do PS2 do usuário (o PCSX2 do gate usa) |
| `Documents/RW-OpenSpec` | O projeto à parte do usuário: a biblioteca **orwf** (MIT) que lê o RenderWare. Os 7 arquivos `orwf_*` dentro de `engines/ps2/modelo3d/src` são **idênticos** aos dele (conferido em 16/10) |

O PC do usuário: Windows 11, Ryzen 7 5700X (sem NPU), 32 GB de RAM, AMD RX 9060 XT (16 GB, driver Adrenalin 26.8.1).
O DuckStation fica com o servidor GDB sempre ligado (porta 2345), para o depurador MCP do PS1 (`.mcp.json`,
[DEPURADOR_PS1.md](DEPURADOR_PS1.md)).

## 5. O que foi feito na sessão de 16/10/2026 (os commits)

| Commit | O que entrou |
|---|---|
| `00397df` | **A janela do PS2 em 6 abas por etapa** (⚙ Projeto, 🧱 Modelos 3D, 🗺 Mundo, 🔊 Som, 📜 Lógica (Lua), ▶ Testar e lançar). A aba 🧱 Modelos 3D (`Views/Ps2ModelosPanel`): a lista, o modelo aberto na vista 3D, importar `.obj/.fbx/.gltf/.glb/.ply/.dff`; com esqueleto **pergunta** se é o jogador, um ator ou um objeto (antes todo `.glb` trocava o jogador). O gizmo X, Y, Z do PS2 dizia "PS1": agora "Y para cima (PS2)" (`Viewport3DControl.EixosPs2`) |
| `097af5c` | As IAs da placa AMD: efeitos sonoros (Stable Audio Open, `Producao/IaEfeitos.cs`), o 2º motor de modelagem com UV e textura assada (Stable Fast 3D), o Qwen3-Coder como opção do script Lua. Ver [IAS_AMD.md](IAS_AMD.md) |
| `f7b547c` | O facho girando do farol, a luz por pedaço em fatias (60 fps) e a regra da conversa (o jogador fica parado falando com um NPC, nas duas engines) |
| `af3197f` | O depurador do PS1 (servidor MCP, 36 ferramentas, `tools/ps1debug/`) e o Farol pela ISO no gate |
| `bec08a5` | O Laboratório do PS1 com um teste por número ([LABORATORIO.md](LABORATORIO.md)) |

O último commit da sessão (depois do `00397df`): a prévia da 🤖 Criar com IA dentro da janela do PS2 desenhava como o
PS1 (240 linhas, cor de 15 bits); agora desenha como o PS2 (`Views/Ps2Window.axaml.cs`, teste
`Ps2StudioTests.TodosOsViewportsDaJanelaDoPs2MostramOsEixosDoPs2`, conferido que ele reprova sem a correção), as
dívidas DT-118 a DT-122 e este documento. Gates: docs, auditoria e ps2 (126 testes do PS2, 0 falhas).

## 5b. A rodada de dívidas de 17/10/2026

- **DT-121:** a escolha do motor de modelagem (TripoSR ou Stable Fast 3D) fica no `config.ini`. Achado **DT-123:** na janela
  do PS2 a escolha nem chegava à IA.
- **DT-110:** a câmera do PS2 que segue o jogador não entra mais no chão (`Camera_AcimaDoChao`); o SOMBRATEST no chão plano do
  teste; rodada nova **"relevo extremo (DT-110)"** no gate `ps2` (antes 2 FAIL, depois 0).
- **TEXTOTEST com a fonte de 10 px (achado da DT-100):** o erro era do teste (a faixa lida começava abaixo do til do "ã").
- **DT-118 (parte):** o `.gltf` com o `.bin` e a imagem ao lado entra como jogador ou ator (`Ps2Importar.GltfParaGlb`).
- **DT-115 (parte):** a auditoria confere as opções do roteiro do PS1 contra o Studio. Achou a **DT-124**: o texto e o tempo da
  tela de carregamento do PS1 sem campo no Studio (agora no Submódulo 6).
- As cópias da engine em `projects_ps2/MeuJogoPS2` e no Farol seguem a `engines/ps2/modelo3d` (como nos commits anteriores).
- Gates: docs, auditoria, pytools (41), **dotnet: 667 aprovados, 0 falhas**, **ps2: 127 testes do PS2, 0 falhas; relevo extremo 110 OK, 0 falhas; percurso do Farol 101 pontos a 60 fps, pior quadro 16,7 ms**.

## 5c. As dívidas que esperavam arquivos (17/10/2026)

- **DT-106** (o `.txd` nativo de PS2) e **DT-109** (o personagem `.dff` com skin + `.anm`): portados do librw (MIT) em
  código próprio e conferidos contra arquivos **gravados e relidos pelo próprio librw** (`tools/ps2_gs/rw_nativo/`), mais os
  exemplos do SDK das pastas do usuário (só leitura). O jogo lê o `.txd` nativo (`rw_txdps2.c`, autoteste `RWTXDPS2`).
  Ver [ps2/RENDERWARE_PS2.md](ps2/RENDERWARE_PS2.md). Ficou de fora: DT-170 e DT-171.
- **DT-108** (o ícone animado do save): as fontes abertas lidas e o navegador da BIOS no PCSX2 decidiu; o ícone do jogo
  anima. Rodada nova no gate `ps2` (`tools/verify/icone_bios.py`). Ver [ps2/ICONE_ANIMADO.md](ps2/ICONE_ANIMADO.md).
- O librw do usuário já estava em `Documents/RW-OpenSpec-ref/librw` (não precisou baixar).

## 5d. O personagem humano por IA (17/10/2026, DT-122)

- O usuário pediu que os personagens do Farol fossem **criados pelas IAs locais da engine**, sem baixar modelo pronto (no
  lugar do plano do Mixamo). Feito na 🤖 Criar com IA, só no PS2: os tipos **Personagem humano por IA** e **Monstro por IA**
  (`src/Ps1Engine.Core/Producao/IaHumano.cs`, `src/Ps1Engine.Core/Producao/IaRig.cs`, `src/Ps1Engine.Core/Producao/IaGlb.cs`). O FLUX faz a vista (gente em pose T; cão e corvo de lado), o TripoSR a
  malha, e o código próprio reduz para 4.500 triângulos, projeta a vista numa textura 256, ajusta o esqueleto do personagem
  pronto à malha (até 2 ossos por vértice), passa as animações dele e grava o `personagem.glb` (o jogador ou um ator). Ver
  [PRODUCAO_IA.md](PRODUCAO_IA.md), "Personagem humano por IA".
- Os personagens do Farol foram feitos assim (o jogador, o fantasma do faroleiro, o cão e a aranha). As pastas da IA ficam em
  `projects_ps2/OFarolDaIlhaCinza/assets/ia/` (`jogador`, `fantasma_faroleiro`, `cao_monstro`, `aranha_gigante`), os atores em
  `assets/atores/*.glb` e a lista no `personagens_ia.json`. **No jogo do Farol desde 20/10** (DT-130, seção 5h). Estes assets **são da demonstração gerada pela engine e vão para o git** (a regra 7 continua valendo para o que o
  usuário faz à mão).
- A ISO de teste do console pode levar esses personagens: `ps1cli ps2 iso-teste --personagens projects_ps2/OFarolDaIlhaCinza`.
- Achados: **DT-126** (todo ator vira 1,70 m no jogo), **DT-127** (a aranha de frente não separa as patas), **DT-128** (o ícone
  do cartão cai no cubo com o personagem de 4.500 triângulos) e **DT-129** (corrigida: a água e o skin dos atores usavam o
  mesmo buffer no `mundo.c`) e **DT-130** (aberta, Alta: a RAM e o FPS do Farol com os personagens da IA; as medidas estão na
  dívida). O jogador tem 4.500 triângulos; cada ator, até 2.000 (a RAM: os pacotes do quadro têm ~5 MB
  cada).
- Para rodar as IAs num worktree (sem o `tools/ia`): a variável `PS1_IA_DIR` aponta a pasta das IAs (a CLI e os
  trabalhadores Python usam). Para compilar o PS2 num worktree: uma junção `tools/ps2` para a pasta principal.

## 5e. As frentes em paralelo de 17/10/2026 (juntadas no master)

O usuário pediu tudo de uma vez e escolheu sessões em paralelo, cada uma no seu worktree; no fim, os 10 ramos foram
juntados no master um por um (`926d6ee` … `e94a7d9`, mais `58234e8`).

| Frente | O que entrou |
|---|---|
| Decisões do Studio | DT-116 (o árbitro de DMA saiu do Laboratório), DT-119 (o Multi-CD de verdade no PS1, `discos.c`, `docs/MULTI_CD.md`; o "Verificar atualizações" saiu), DT-125 (`ps1cli atualizar-engine` / `ps1cli ps2 atualizar-engine` e o botão nas janelas), DT-99 registrada. Fica a DT-150 (a troca pela tampa no DuckStation) |
| Formatos do PS2 | DT-106 (`.txd` nativo), DT-108 (o ícone animado, conferido no navegador da BIOS do PCSX2), DT-109 (`.dff` com skin + `.anm`), pelo librw do usuário |
| DTs da VU1 | DT-101 (o TPC da VU1 na tela de crash), DT-102 (o morph pela VU1, `ps2.morph_pesos`; a profundidade de campo pelo Z como opção), DT-103 (a recarga de textura, também pelo anel, e do microprograma), DT-105 (o mapa dos 32 MB ajustado, `mapa.c`, `ARENA_NIVEL`), o item 8 (lotes prontos só para objetos parados) |
| Humanos por IA | Seção 5d |
| Captura (itens 32–36, 39) | O pipeline do PC (`tools/captura_pc`, o corpo Anny, o DINO + SAM 2, o LaMa, o Whisper small), o app Android (compila, testes), gerar o personagem no Studio, a prévia ao vivo, o manual dentro do app, a pose ao vivo no jogo do PS2 (`pose_ao_vivo.c`, o botão 🎮 Pose no jogo) e a ponte do FreeMoCap; o celular de teste é o Galaxy A52s 5G |
| FBX (DT-118) | `Ps2Fbx.cs`: o `.fbx` com esqueleto entra como jogador ou ator, conferido com o Blender |
| 52a | A oclusão de ambiente e o rebote de cor na luz assada (PS1: `AOTEST`; PS2: `OCLUSAOTEST`) e o robô de QA com o mapa de calor no viewport (`ROBOTEST`, `teste/robo.lua`) |
| 52b | O lip-sync pelas falas (`LIPSYNCTEST`, `BOCATEST`) e o som abafado atrás da parede com o reverb pelo tamanho da sala (PS1 `OCLUSAOTEST`; PS2 `OCLUSAOSOM`, renomeado na junção, e `REVERBAUTO`) |
| 52c | Os scripts visuais por nós (gera `.ps1s`/`.ps1ia` e `jogo.lua`) e a porta que recorta a parede (`PORTAPASSA`) |
| 52d | A mistura de animações e a inclinação nas curvas (`MISTURATEST`, `BLENDTEST`), a câmera com amortecimento, tremor e braço que encosta na parede, e o modo foto (`SUAVETEST`, `BRACOTEST`, `FOTOTEST`, `SHAKETEST`) |
| Online (item 50) | 50a a 50g: o servidor `ps1cli ps2 servidor` (PC e rede local), o pacote de 32 bytes, a pilha do IOP (`rede.c`), o lobby, a aba 🌐 Rede & Jogo Online, o cooperativo no Farol e a música de combate. A rede de verdade espera o PCSX2 com rede ou o console (DT-160) |

**Na junção:** dois números de dívida colidiram (a DT-130 da captura virou DT-144; as DT-200/201 dos nós viraram
DT-210/211) e dois autotestes do PS2 tinham o mesmo nome (o do som virou `OCLUSAOSOM`). O `main.c` do PS1 tinha virado LF num
dos ramos e voltou a CRLF. **A trava dos emuladores** (ver a seção 9) nasceu porque várias sessões rodavam o gate ao mesmo
tempo e fechavam o Play! umas das outras.

## 5f. O item 55: o Mesh Depth - PvP (18/10/2026)

O jogo de luta 2.5D da sessão do Mesh Depth (outra máquina, o servidor Linux) virou o projeto `projects_ps2/MeshDepth`. O
combate é dela (`combate/`, cópia exata; `scripts/combate.lua` e `scripts/quadros.lua` iguais, conferido por teste); a
engine ganhou: a queda para 30 fps (`ritmo.c`), o ELF pela aba Apps do OPL (`disco.c`, `ps1cli ps2 opl`), os lutadores
(`lutador.c`: botões no formato do ESPEC, multitap, ponto fixo, corpo de ator, plano, plataformas, câmera lateral), a API
de combate (`script_luta.c`, `ps2.dados`, os módulos `require`), o visual de anime (as entradas Cel da VU1 e o contorno
pelo alfa de destino), a luta pela rede com rollback (`luta_rede.c`, o tipo RP_BOTOES = 15) e o servidor sozinho
(`src/Ps2Servidor`). As provas estão nas rodadas do gate `ps2` (`tools/verify/ps2_luta.py`) e o detalhe no Anexo C (55)
do documento mestre e na seção 63 do `COMO_CRIAR_JOGOS_PS2.md`. Pendências: DT-220 a DT-222 e DT-226 (o console e os
modelos), DT-380 e DT-381 (decisões). Em 19/10 saíram a DT-223 (o xadrez de teste não aparece com objetos postos), a
DT-224 (o combate v0.2 com as plataformas do `ps2.chao_em` e as esferas nos ossos, `combate/ESPEC.md`) e a DT-225 (o
contorno com as linhas de dentro pelo descarte das faces na VU1, entrada `SkinCasco`, e no recorte do EE, também na
tela de 16 bits; as faixas também pelo EE). O Lua do PC agora tem a
versão de 64 bits (`tools/ps2/lua_pc/lua64.exe`, pelo `tools/ps2_setup/lua_pc.sh`).

## 5g. A junção de 18/10/2026, o container Linux e o item 56

- **Juntados no master, um por um:** o Farol (DT-130, DT-143, DT-202: o pacote do quadro pelo projeto, o terreno e a
  água em pedaços; `c22854e`), o item 53 (o editor de personagem, a boca na fala DT-180, a altura de cada ator DT-126;
  `5627a8d`), o item 54a/54b (a matemática e o modo Filme 3D no app; `6bf5d15`) e o item 55 (o Mesh Depth; `4bad702`).
  Na junção, o guia do PS2 ficou com a seção 62 do editor de personagem e a 63 dos jogos de luta. O projeto
  `projects_ps2/MeshDepth` recebeu o código novo da engine pelo `ps1cli ps2 atualizar-engine --aplicar` e ganhou
  `"personagensNaTela": 4`.
- **A rede do PCSX2 foi desligada** (`EthEnable = false` no `Documents/PCSX2/inis/PCSX2.ini`, decisão do usuário em
  18/10): a rodada "rede" do gate `ps2` dá SKIP até o DHCP ser configurado (DT-160).
- **A prova:** `python tools/verify/verify.py all` depois da junção: **17 PASS, 0 FAIL, 0 SKIP** (dotnet 745/0, os
  testes .NET do PS2 277/0, o Farol a 60 fps no percurso).
- **o container Linux** (`docker/linux-ci/LEIAME.md`): compila e testa a engine (builds e ISO do PS1 e do PS2, dotnet
  717/0 lá, os gates sem emulador), com o Claude Code dentro; falta o usuário fazer o `/login`. O código chega por
  `git push origin main` e `docker exec -w /engine engine-ps1ps2 git pull`.
- **O item 56** (o universal-modder, só a parte do Claude; aval de 56a, 56b, 56d e 56e): o plugin
  `claude/plugin-engine-ps` com 8 skills (cópia em `.claude/skills`, conferida pelo gate `docs`), o `ps1cli sprite`, o
  `ps1cli vitrine` e as notas de campo em `docs/notas_de_campo/`. O 56c (sprites em 8 direções pelo Blender) ficou sem aval.

## 5h. O item 57: o app com Modelo 3D e Filme 3D (20/10/2026)

- **A tela de escolha no app** (`Inicio.kt`, `Modos.kt`): 🧍 Modelo 3D e 🎬 Filme 3D, cada um com o passo a passo, a voz,
  o checklist e o manual. O manifesto leva o `tipo` e o `jeito`; o Studio roteia sozinho (`RotaCaptura.cs`): o filme
  para a aba 🎬 Filme 3D, o modelo para a lista da aba 📱 Captura.
- **O Modelo 3D exato:** o jeito 1 (`ModeloVoltaActivity.kt`: alguém anda em volta; o ARCore com a câmera compartilhada,
  as travas, a pose e a profundidade de cada foto, a `Cobertura` em 3 voltas) e o jeito 2 (o tripé, 6 s por quarto de
  volta). No PC, `tools/captura_pc/fotogrametria.py` (o COLMAP e o OpenMVS pela CPU, instalados por
  `sh tools/fotogrametria_setup/instalar.sh` fora do git; a AGPL do OpenMVS só no uso local) e `ModeloExato.cs` (a malha
  exata em `assets/modelo_exato`, a reduzida nos dois consoles pelo `IaHumano`/`ConstrucaoConsole`); `ps1cli ps2 modelo-exato`.
- **O flash no Filme 3D** (o único efeito da linha do tempo): a pista na aba, no vídeo, a marca `flash` da cinemática do
  PS2 (`cinematica.c`, camada 2D 28; o CINEMATEST mede) e o fade do branco do PS1.
- **Num worktree:** os testes do app pedem o `local.properties` e os modelos de `app/src/main/assets` copiados do
  repositório principal; os testes do PS2 pedem a junção `tools/ps2` (o Lua do PC). Pendências no celular: DT-390 a DT-395.

## 5i. O item 51 (19/10/2026): o TIM2, as engines 2D e o manual

- **51b, o TIM2:** `Ps2Tim2.cs` (ler e gravar, 4/8/16/24/32 bits, a paleta CSM1 ou linear), conferido nos `.tm2` do OpenKh
  e por um leitor independente em Python (`tools/ps2_gs/tim2.py`); no Studio do PS2 (🌫 Sprites 2D) e `ps1cli ps2 tm2`.
  Ver [ps2/TIM2.md](ps2/TIM2.md).
- **51c:** a engine do PS2 conferida regra por regra ([ps2/CONFERENCIA_LESSONS_LEARNED.md](ps2/CONFERENCIA_LESSONS_LEARNED.md),
  o que falta na DT-321).
- **51d/51e, as engines 2D:** um núcleo comum em C só com inteiros (`engines/nucleo2d`: plataforma, visão de cima, navinha e
  luta com as caixas de golpe por quadro; a paralaxe, a câmera, a colisão, o HUD, o menu, o save), copiado igual para o
  PS1 (`projects/MeuJogoPS1_2D`, a GPU, o SPU, o cartão pela BIOS) e para o PS2 (`engines/ps2/modelo2d`, o GS em dobro, o
  audsrv, o `cartao.c`, o Lua com a tabela `PERCURSO`). O mesmo projeto (`jogo2d.json`, `assets/mapas2d`, `assets/blocos`,
  `assets/sprites`) monta nos dois (`Jogo2dGerador`). O exemplo "Quatro Mundos" (a arte feita por código:
  `tools/jogo2d/gerar_exemplo.py`). As provas: a rodada "engine 2D (51d)" do gate `emulator` e a "2D: Quatro Mundos" do gate
  `ps2` (com o percurso do FPS). Ver [ENGINE_2D.md](ENGINE_2D.md).
- **O Studio:** a tela de projeto novo com o 2D (item 46) e o **Editor 2D** (`Views/Editor2dWindow`, os mapas e os
  sprites; abre qualquer projeto com o `jogo2d.json`, de PS1 ou de PS2). `ps1cli jogo2d previa|quadro|conferir`.
- **51f, o manual:** [MANUAL_PRINCIPAL.md](MANUAL_PRINCIPAL.md) (texto próprio) em PDF pelo `ps1cli manual pdf` ou pelo botão
  📘 da aba 📄 Manuais do PS2 (`ManualPdf.cs`, o SkiaSharp; o texto vai como texto).

## 5j. Os personagens da IA no jogo do Farol (20/10/2026, DT-130 e DT-180)

- O Farol usa o jogador e os atores feitos pelas IAs locais (`assets/personagem/personagem.glb` e o `atores.json` com os
  `.glb` de `assets/atores`), com a mandíbula no jogador e no faroleiro (o lip-sync, DT-180).
- O FPS caía (21 fps no pior ponto) porque, com a câmera colada no personagem, o EE refazia o skin, a luz e o recorte dele.
  A opção nova `"skinNaBorda": "vu1"` (aba ⚙ Projeto; o `SKINBORDA` do make; o gate passa o do projeto na rodada do Farol)
  deixa o skin na VU1 e só apaga os triângulos colados na câmera. O jogador foi refeito com 1.400 triângulos (e os outros jogadores do cooperativo com o companheiro, de 300) pela própria
  Produção IA (`ps1cli ia rig ... --triangulos 2000`, opção nova): com 4.500 a VU1 ficava no limite perto do farol.
- A correção do usuário no mesmo dia ("se movimenta como um robô e as mãos estão em sentido contrário abertas"): no rig de
  todos os humanos da IA (`IaRig`), o giro do antebraço pelo plano da mão (a mão de lado, a palma para a coxa) e os clipes de
  gente (`CharacterPresets.HumanClipsNaturais`); os prontos ficam com os deles. O jogador e o faroleiro foram refeitos.
- O percurso: 60 fps nos 101 pontos. Ficam DT-300 (o recorte de verdade no skin da VU1), DT-301 (a altura do cão e da aranha)
  e DT-302 (voltar o jogador a 4.500).

## 5k. As 11 frentes de 19 a 21/10/2026 (juntadas no master)

O usuário deu aval para tudo o que faltava (19/10) e, ao dormir, para decidir sem perguntar e fazer as opções quando
houver mais de um caminho (20/10). Juntados no master, um por um: o editor de personagem (DT-230 a 236), a captura com a
aranha e os itens 37/38, o Filme 3D (54c, 54d, DT-229), as decisões (DT-128, 85, 86, 99, 115, 82) com o item 56c, o item 57
(seção 5h), o online (o resto do item 50, DT-163, 164, 350), o Mesh Depth (DT-223 a 225), o 41d com as dívidas do PS1
(DT-181, 182, 190 a 193, 200, 201, 210, 211), o item 51 (seção 5i) e a DT-130 (seção 5j).

- **Na junção:** o Makefile do PS1 ficou com o `camera_follow.c` dentro do `$(wildcard ...)` do banco de sons, e o banco
  saiu vazio (o OPTIONSTEST e o SCARETEST reprovaram); consertado em `4e393fb`. O IKPESTEST voltou ao mapa do PS1.
- **O FPS do Farol com tudo junto** (os personagens da IA e os 3 remotos do percurso): caiu a 40 fps e voltou a 60 nos
  101 pontos com os remotos usando o corpo do companheiro (300 triângulos) e o jogador com 1.400 (`9ba416c`).
- **As provas:** o `verify.py all` em `bdbb616` deu 14 PASS e 3 FAIL; depois dos consertos, `antifake`, `game`, `pilha` e
  `emulator` passaram em `4e393fb`, e o `ps2` (380/0, o Farol a 60 fps) passou no commit que virou o master `9ba416c`.
- **O PCSX2 pelo Studio** (o "erro de patch" que o usuário viu): o Jogar usa `tools/ps2/pcsx2_jogar`, com os patches ligados,
  e recusa um segundo PCSX2 aberto (`0923bf5`).
- **Para a próxima conversa:** comece por esta passagem, numa conversa nova. As sessões longas gastam muito do plano Pro,
  porque cada passo relê a conversa inteira. Use poucas sessões em paralelo e não deixe nenhuma espera "solta" em segundo
  plano (nohup, `&` em subshell).

## 6. O que espera o usuário (não dá para fazer sem ele)

| O quê | O que ele precisa fazer | Dívida |
|---|---|---|
| Os pesos do Stable Audio Open e do Stable Fast 3D | Aceitar a licença em `huggingface.co/stabilityai/stable-audio-open-1.0` e `.../stable-fast-3d`; criar um token de leitura e rodar `tools/ia/rocm/Scripts/hf.exe auth login`; registrar-se em stability.ai/community-license. Depois: `sh tools/ia_workers/instalar_amd.sh` e medir (tempo, memória) em `IAS_AMD.md` | DT-117 |
| O teste num PS2 de verdade | Um console com rede e um jeito de abrir homebrew ([ps2/TESTE_NO_CONSOLE.md](ps2/TESTE_NO_CONSOLE.md)) | DT-94 |
| As decisões da esteira de IA do PS2 | Ler [ps2/ANALISE_IA_ESTEIRA_PS2.md](ps2/ANALISE_IA_ESTEIRA_PS2.md) e decidir | DT-99 |
| As chaves comprimidas do `.anm` e o skin nativo de PS2; os `.txd` de 24 bits e os mipmaps antigos | Um arquivo de exemplo de cada (só leitura) | DT-170, DT-171 |
| O app de captura no celular dele | Instalar pelo cabo e fazer o roteiro de teste de [ps2/CAPTURA_GUIA.md](ps2/CAPTURA_GUIA.md) (seções 8, 8.1 e 8.2, esta do item 57: DT-390 a DT-395); pedir o acesso aos pesos do SAM 3D Body (os downloads do Anny, do DINO + SAM 2, do LaMa e do Whisper small foram aprovados e feitos em 17/10) | DT-131, DT-134, DT-135 |
| A rede de verdade do jogo online (item 50, feito em 17/10) | Ligar a rede do PCSX2 (Configurações > Rede e HDD > Ethernet: Ativar, Sockets, Auto, Interceptar DHCP) ou testar no console; o UPnP no roteador de casa | DT-160, DT-161 |
| A voz do app de captura | O TTS do Android ou o Piper | — |

## 7. As dívidas técnicas abertas (resumo; o detalhe está em `DIVIDAS_TECNICAS.md`)

As DT-01 a DT-39 estão todas resolvidas ou arquivadas. As abertas depois de 17/10 (ver o "Resumo" do `DIVIDAS_TECNICAS.md`):

- **Esperam algo do usuário:** DT-94, DT-97 e DT-107 (o console), DT-150 (a troca de disco pela tampa), DT-160 e DT-161 (a rede
  do PCSX2 ou o console; o UPnP), DT-134 (o app no celular dele), DT-135 (o SAM 3D Body), DT-117 e DT-120 (os pesos da
  Stability), DT-170 e DT-171 (arquivos de exemplo), DT-87 (o 2D, com o item 51).
- **Esperam uma decisão:** DT-301 (a altura do cão e da aranha da IA no Farol), DT-99, DT-85, DT-86.
- **Dá para fazer sem ninguém:** DT-115, DT-82. Em 19/10: DT-127 (a aranha), DT-138 e DT-140 feitas; DT-136, DT-139 e DT-142 em parte (o que falta está
  em cada uma); DT-137 espera o celular; DT-370 nova (a caixa da silhueta). Em 20/10: DT-181, DT-182, DT-190 a DT-193, DT-200, DT-201, DT-210, DT-211, DT-163, DT-164 e o 41d feitos.

## 8. A fila do que falta implementar

A fila mestre está no Anexo C de [ps2/DOCUMENTO_MESTRE_PS2.md](ps2/DOCUMENTO_MESTRE_PS2.md). O que ainda não foi feito:

| Item | O que falta | Situação |
|---|---|---|
| **51** | ✅ **Feito em 19/10** (ver a seção 5h): 51a (as DT-101/102/104/106 já estavam feitas; a 51c conferiu a engine pelo LESSONS_LEARNED, DT-321), 51b o TIM2 (`.tm2`), 51d a engine 2D do PS1 (`projects/MeuJogoPS1_2D`), 51e a do PS2 (`engines/ps2/modelo2d`), o núcleo 2D comum (`engines/nucleo2d`, os 4 gêneros), o Editor 2D do Studio e 51f o manual principal em PDF. Ficou: DT-320 (TIM2 com mipmaps) e DT-322 (rampas, plataformas atravessáveis, música nas fases 2D) | Feito |
| **32** | Captura, fase B: feito em 17/10 (`tools/captura_pc`, com o Anny); o recorte do fone pela IA só com a placa | DT-131 |
| **33** e **35** | Captura, fase C: feito em 17/10 (o APK compila, 17 testes); falta o teste no celular do usuário | DT-134 |
| **34** | Captura, fase D: feito em 17/10 (gerar o personagem, achar o celular, a prévia ao vivo, os pedidos da voz) | ✅ |
| **36** | 36d a 36m feitos em 17/10 (com o LaMa e o Whisper small; a grade do rosto mede em 2D, deformar a malha é a DT-136) | DT-136 |
| **39** | O manual do app (39a a 39i): feito em 17/10 | ✅ |
| **37** | ✅ O pacote ps2e: o personagem DFF + ANM (17/10, DT-109) e, em 19/10, o "Importar personagem RenderWare" na aba 🧱 Modelos 3D e o `ps1cli ps2 importar-rw` (jogador ou ator). Ver `ps2/PS2E_INTEGRACAO.md` | Feito |
| **38** | ✅ O rigging automático (`IaRig`) e, em 19/10, a modelagem procedural (`Modelagem/Procedural.cs`) e o retargeting de animações de outro esqueleto (`Modelagem/Retarget.cs`), com código próprio. Ver `ps2/MODELAGEM_3D_TABELA.md` | Feito |
| **41d** | ✅ Feito em 19/10: o inimigo do PS1 fora da câmera, parado e longe pensa a cada 8 quadros (o spawn nasce "na tela" até o 1º desenho; quem persegue nunca dorme); `DORMETEST` | Feito |
| **46** | ✅ O 2D liberado na tela de projeto novo (19/10, com o item 51): PS1 ou PS2 → 2D abre o Editor 2D com o exemplo "Quatro Mundos" | Feito |
| **8, 15, 16, 18, 20** | ✅ Feitos em 17/10 (o 18 já em 16/10, DT-104): os lotes prontos da VU1 só para objetos parados, o morph pela VU1 e a profundidade de campo pelo Z (opção), a recarga de textura e do microprograma, o mapa dos 32 MB ajustado. Ver `DIVIDAS_TECNICAS.md` (DT-101 a DT-105) | Feito |
| **50** | ✅ O online feito em 17/10 (50a a 50g: o servidor no PC, o protocolo, a placa de rede, o lobby, a aba 🌐 Rede & Jogo Online, o cooperativo no Farol, a música de combate; ver o fim de [ps2/ANALISE_PEDIDO_50_ONLINE.md](ps2/ANALISE_PEDIDO_50_ONLINE.md)); falta a prova pela rede de verdade (DT-160) e o resto da sala de espera (DT-163) | Feito (a rede de verdade espera o usuário) |
| Modelos do Farol | ✅ Feitos pelas IAs locais (DT-122, seção 5c) e na ISO de teste do console. No jogo do Farol desde 20/10 (DT-130, seção 5h). Falta melhorar a aranha (DT-127) e, com os pesos do Stable Fast 3D (DT-117), refazer com o UV e a textura assada | Parcial |
| **52** | ✅ Feito em 17/10 (52a a 52d; ver a seção 5e) | Feito |
| **53** | O editor de personagem por partes e por conversa (o esqueleto de edição com dedos, os encaixes, a conversa da textura e da malha, as variações de NPC, a aparência: cabelo, rosto, pele, olhos, barba). Análise: [ps2/ANALISE_PEDIDO_53_EDITOR_DE_PERSONAGEM.md](ps2/ANALISE_PEDIDO_53_EDITOR_DE_PERSONAGEM.md) | Aval dado; a sessão está como cartão para o usuário iniciar (parte do ramo dos humanos, já no master) |
| **54c/54d** | ✅ Feitos em 19–20/10 (ramo `claude/competent-cori-610735`): a aba 🎬 Filme 3D, a exportação em 3 modos, o `ps1cli filme3d` e a DT-229 (seção 5 da [ps2/ANALISE_PEDIDO_54_FILME_3D.md](ps2/ANALISE_PEDIDO_54_FILME_3D.md)); pendências DT-330 a DT-339 | Feito |
| **54** | O Estúdio de Filme 3D (54a a matemática, 54b o app com as 52 feições, os dedos e a câmera virtual, 54c a aba, 54d a exportação). Análise com as correções das fórmulas: [ps2/ANALISE_PEDIDO_54_FILME_3D.md](ps2/ANALISE_PEDIDO_54_FILME_3D.md); os erros do código colado pelo usuário estão listados para a sessão. ✅ **54a e 54b feitos em 18/10** (a seção 4 da análise; o teste no celular é a DT-227) | 54c/54d depois do 52b, do 52d e do 53 no master |
| **58** | O prompt de otimização do PS1 (23/10): textura→Gouraud pela distância, ciclo de paleta (fogo, água, neon), efeitos de framebuffer (rastro, distorção, fundo congelado do inventário), LZSS no scratchpad, as salas no disco na ordem dos vizinhos (hoje é a alfabética, `tools/cdrom_master.py`), `.text.hot`. Já existem: LOD1-3, a sombra redonda subtrativa, as faixas de paleta, a fita/replay, o som dos passos por terreno, a grade de navegação, o índice do disco (DT-418). A tabela "existe / falta / conflita" e a análise da regra 1 estão em [ANALISE_ITEM_58_OTIMIZACAO_PS1.md](ANALISE_ITEM_58_OTIMIZACAO_PS1.md) (23/10); nada no `desktop_studio_c` arquivado | ✅ Feito em 23/10 (aval na ordem 0, 3b, 1c, 1a, 3c, 4b, 2a/2b): o 3c medido e desfeito, o 3a cancelado pela medida; os números na análise |
| **59** | O mundo sem telas de carregamento (aval 23/10), depois do 58, adaptado: no Studio C# e no `projects/MeuJogoPS1`, com gate e os números medidos no emulador (não os do texto colado: arenas de 384 KB, 1.000 polígonos, 0,25 s). Ordem: 59a o recorte da sala B pela moldura da porta (`DR_AREA`, porta de costas ou fora da tela descarta a sala B) e a sala B desenhada na posição de A, com a troca da origem ao cruzar; 59b a leitura antes de chegar à porta e as texturas enviadas aos poucos; 59c a foto da sala B na moldura enquanto carrega e a distância de desenho de B pelo tempo medido do quadro; 59d no Studio, a moldura e a prévia no Viewport e o medidor "leitura do CD × tempo até a porta". Um tipo novo de transição, opcional por porta: as portas atuais seguem iguais. Fora: o "timer do CP0" (o R3000A não tem contador de ciclos; usar o `ps1_profiler`). Riscos: RAM e VRAM com duas salas, a colisão e a navegação na passagem, os scripts de entrar na sala, a névoa, as luzes e a sombra da lanterna | ✅ 24/10: 59a–59d feitos (a porta sem tela, a sala vizinha lida em segundo plano, o fundo da abertura e o medidor no Studio) |
| **60** | Foto para 3D do PS1 (23/10, sem pedir aval a cada parte): 60a o redutor QEM, 60b a entrada "minha foto" e o caminho sem IA (silhueta inflada), 60c a paleta median-cut, 60d o auto-smooth (normal por vértice no TMD e a luz pronta por vértice), 60e o reflexo de metal, 60f o painel 📸 Foto → 3D na Produção IA. Fora: os quads, o `assets.c` à mão, o `desktop_studio_c`, os números do texto. Análise: [ANALISE_ITEM_60_FOTO_PARA_3D.md](ANALISE_ITEM_60_FOTO_PARA_3D.md) | ✅ 24/10: 60a QEM, 60b a sua foto e o rascunho pela silhueta, 60c já existia, 60d a luz suavizada (SMN1), 60e o reflexo de metal, 60f 📸 Foto → 3D (Ctrl+G) |
| **61** | O clima do PS1 (24/10, sem pedir aval a cada parte): 61a partículas (chuva, neve, folhas) por sala e pelo script, 61b o raio desenhado + a neblina piscando + o trovão com atraso, 61c o trovão no sintetizador e a chuva ligada ao laço, 61d a neblina em até 3 camadas, 61e as poças (sem redesenhar o cenário), 61f o painel 🌧️ Clima. Já existem: o clarão, o laço de chuva, uma camada de neblina. Análise: [ANALISE_ITEM_61_CLIMA_PS1.md](ANALISE_ITEM_61_CLIMA_PS1.md) | ✅ 24/10: 61a partículas, 61b raio e trovão, 61c o trovão e a chuva em laço no banco, 61d neblina em 3 camadas (~54 linhas de GPU cada, medido), 61e poças, 61f o painel 🌧️ Clima |

**Não aprovados (não fazer sem perguntar):** HY-Motion, AccuRIG, TRELLIS (pede NVIDIA), Docker/CI do Krakaton, PsyQ.

## 9. Coisas do código que valem saber

- **Eixos:** o Studio guarda as malhas no espaço do PS1 (metros, **Y para baixo**). O jogo de PS2 usa o **Y para
  cima**: a conversão é feita no build (`Ps2Projeto.cs`, o `-Y`) e na cena do PS2 (`Ps2CenaViewModel`). As telas do PS2
  ligam `EixosPs2 = true` e `Ps1Preview = false` no `Viewport3DControl`.
- **Objetos do PS2:** cada um é uma pasta em `assets/ia/<nome>/` com o `objeto.json` (`IaObjeto`) e a malha:
  `malha.obj` (da IA; agora com `vt` quando tem UV) ou `modelo_importado.json` (o importador, com UV). Tirados do jogo
  vão para `assets/ia_fora/`. A prévia: `Ps2Previa.De`.
- **Importar no PS2:** `Ps2Importar.Modelo` (todos os formatos), `Ps2Importar.Dff`, `Ps2Importar.Ator` (`.glb` →
  `assets/atores` + `atores.json`), `Ps2Importar.TemEsqueleto`. O jogador: `assets/personagem/personagem.glb`
  (`Ps2Personagem`).
- **A Produção IA** é a mesma nas duas janelas (`Views/IaProducaoPanel`); os limites do console vêm da marca do projeto
  (`IaPerfil.Do`: o `ps2projeto.json` marca o PS2).
- **Os executores falsos dos testes:** `tests/Comum/IaExecutorFalso.cs` responde como cada IA (llama, sd, TripoSR,
  SF3D, Stable Audio, Kokoro). Os testes com a IA de verdade ficam separados e dependem do que está em `tools/ia`.
- **O mapa das abas:** o gate `auditoria` lê todos os `<TabItem Header=...>` da janela do PS2 e compara com a tabela
  "As abas do Studio" de `docs/ps2/MAPA_DA_ENGINE_PS2.md`. Ao criar ou renomear uma aba, atualize o mapa.
- **Os testes de janela** procuram controles pelo nome (`x:Name`): ao mudar uma tela, mantenha os nomes. Numa sub-aba,
  selecione também a aba de cima, senão o controle não aparece na tela (ver `Ps2StudioTests`).
- **Commits:** terminam com a linha `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- **A trava dos emuladores (17/10):** o Play!, o PCSX2 e o DuckStation são um só para todas as sessões. Antes de qualquer
  gate ou teste que abra um deles: `until mkdir "<TEMP_DIR>/ps2_gate_lock" 2>/dev/null; do sleep 30; done`,
  um `dono.txt` com o nome e a hora, e `rm -rf` da pasta no fim (passando ou não). Com mais de 90 min e nenhum emulador
  aberto, pode apagar. Os gates sem emulador (dotnet, docs, auditoria, pytools) não precisam dela.
- **Cópia para fora desta máquina:** o permissionamento do Claude Code bloqueia mandar arquivos do projeto para outro
  computador (ex.: o compartilhamento do servidor Linux, `\\\\<LAN_SERVER>\\<SHARE>`), mesmo com o pedido do usuário no chat: ou ele
  copia à mão, ou libera a regra nas configurações.

## 10. Por onde começar na conversa nova

1. Leia este documento, o `CLAUDE.md`, o [../PROGRESS.md](../PROGRESS.md) e o [DIVIDAS_TECNICAS.md](DIVIDAS_TECNICAS.md).
2. Rode `git status` e `git log -3`: o que aparece modificado fora da lista da regra 7 é trabalho novo, não do usuário.
3. Pergunte ao usuário o que ele quer primeiro. As sugestões, pela ordem de valor: os cartões do item 53 e do item 54a/54b, o item 51 (o TIM2 e as engines 2D) e o
   teste no console com a ISO de teste dos humanos.
