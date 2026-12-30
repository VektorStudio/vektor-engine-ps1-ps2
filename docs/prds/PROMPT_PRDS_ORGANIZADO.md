# PRDS — PlayStation Remote Development & Diagnostic System (o prompt organizado em unidades)

Pedido do usuário (18/11/2026): "Com tudo em cheque para depois eu resolver as dívidas e o processo. Coloque isso para
fazer agora: Prompt supremo, organize-o porque está fora de ordem, crie blocos de unidade 1, 2, 3, 4, 5...". O prompt
original (o "PROMPT MESTRE — DESENVOLVIMENTO DO PRDS", com o roadmap e a árvore de pastas) foi reorganizado aqui, sem tirar
nada, em unidades executadas **uma por vez**, cada uma com a entrega, a prova e o gate (as regras do `CLAUDE.md` continuam
valendo: 1, 2, 3, 17, 18, 21, 22, 24). Tudo o mais do projeto fica em espera (a `docs/RETOMADA_2026-11-18.md`).

**Alvo:** o PS2 Slim do usuário, **SCPH-90006** (a série 9000x, NTSC-J, a rede DEV9 dentro do console; a regra 24), ligado
ao PC com Windows por Ethernet RJ-45 (direto ou por um switch).

**A meta:** uma plataforma única de diagnóstico remoto do PS2: a coleta distribuída no console (o núcleo, os serviços, os
adaptadores e o agente do jogo) e a interpretação centralizada no Windows (a aplicação, a análise, o gravador de sessões).

---

## Unidade 0 — As regras (valem para todas as unidades)

**Engenharia:** nada fictício; nenhum dado simulado mostrado como real; nada "concluído" sem teste; **o PCSX2 não é o
console** (prova de lógica, não do aparelho); não mudar componentes originais sem necessidade; não remover funções que
existem; nada destrutivo sem autorização; não pesar o PS2 (medir o custo de cada instrumentação); documentação em dia;
compatível com o que o projeto já tem. **Não inventar APIs, registradores, portas nem formatos** (a regra 3: o que faltar
vira pergunta e dívida).

**Segurança:** o padrão é **somente leitura**; escrita só com validação, limite, autorização e registro; a ROM, a NVM/NVRAM
e as regiões críticas da memória protegidas (a regra da bancada: a NVM nunca é gravada); cancelar e voltar com segurança.

**A classificação de cada função:** SUPPORTED, PARTIAL, EXPERIMENTAL, UNSUPPORTED ou NOT TESTED. E de cada dado: medido,
calculado, estimado, instrumentado, indisponível ou não testado.

**Cada módulo entrega:** os requisitos, as dependências, os testes automáticos (quando der), os de integração, as evidências,
as limitações, o resultado da compilação, o do emulador (quando couber) e o do console (quando disponível).

**Pesquisa antes de construir:** antes de cada componente, procurar o que já existe (o código, a licença, a versão, as
dependências, a compatibilidade com o 9000x, se ainda é mantido). Não reimplementar sem justificar.

---

## Unidade 1 — Auditoria do console SCPH-90006 (bloqueadora; a "Fase 0")

- A revisão da placa (GH-070/071/072), o firmware e a ROM (ROMVER), pelo PS2Ident e pela bancada do projeto.
- A rede funcionando (o DEV9 interno), o jeito de abrir homebrew (hoje: o OPL, aba Apps, pelo pendrive).
- O inventário do hardware, com o que já se sabe (a regra 24, `docs/bancada/`).
- **Entrega:** o relatório de compatibilidade do SCPH-90006 (`docs/prds/U1_AUDITORIA_CONSOLE.md`).

## Unidade 2 — Pesquisa e o inventário do que já existe

- Pesquisar: o PS2SDK, o PS2Link, o ps2client, o ps2gdb, o PS2NetFS, o gsKit, o Open PS2 Loader e as bibliotecas ligadas
  (o código, a licença, a versão, as dependências, a compatibilidade, a manutenção).
- O que o projeto **já tem** (não refazer): o ps2link e o `ps1cli ps2 console preparar|enviar|reiniciar`
  (`docs/ps2/TESTE_NO_CONSOLE.md`); o Doutor e o FPS na tela (`doutor.c`, `fps.c`, os códigos E70–E73); a bancada de
  diagnóstico do PS2 (a temperatura pelo Mechacon, `sondas.c`); a depuração pela rede **RD1–RD3** (pronta, sem commit, na
  sessão das skills: `docs/retomada/2026-11-18_skills-designed.md`); o kit S1–S9 na fila; o online (`rede.c`, `online.c`).
- **Conferir as portas do PS2Link** antes de escolher as do PRDS: a proposta do usuário fala em 4711/4712, mas no código do
  ps2link elas costumam ser escritas em hexadecimal (0x4711 = 18193, 0x4712 = 18194). Confirmar na fonte antes de reservar
  o intervalo 4750–4755.
- **Entrega:** `docs/prds/U2_PESQUISA_E_INVENTARIO.md` (o que reaproveitar, o que falta, com as licenças).

## Unidade 3 — O ambiente e a comunicação básica (as Fases 1 e 2)

- O PS2SDK compilando os exemplos; o PS2Link no console; o ps2client no PC; um ELF de teste mandado pela rede.
- O servidor do lado do PC; receber os logs; rodar o ELF remotamente; o heartbeat; testar a desconexão e a volta.
- **Entrega:** a comunicação nos dois sentidos, estável, **provada no SCPH-90006**.

## Unidade 4 — O protocolo PRDS v1 (o "PRDS Transport Protocol")

- O cabeçalho dos pacotes, a versão, a serialização, os canais separados, a numeração em sequência, os timestamps, a
  integridade (CRC), a compressão, o controle de fluxo, as filas limitadas, a reconexão, a negociação das capacidades e a
  prioridade da telemetria crítica.
- Os serviços e as portas (a proposta do usuário, a confirmar na Unidade 2; nada de ocupar as do PS2Link): o controle do
  agente (TCP 4750), a telemetria (UDP 4751), a instrumentação do jogo (UDP 4752), a captura (UDP 4753), os eventos
  (TCP ou UDP 4754), a sincronização da sessão (TCP 4755). São portas internas do projeto, não padrões do PS2.
- **Entrega:** a especificação v1 (`docs/prds/PROTOCOLO_V1.md`) e os testes da codificação nos dois lados.

## Unidade 5 — O PRDS Core e os serviços do EE e do IOP

- O núcleo: a comunicação e a identificação do console, os serviços, a descoberta das capacidades, a mudança de ambiente,
  os adaptadores, a recuperação da conexão, o registro dos eventos, as versões.
- O EE e o IOP: quem faz o quê, os módulos compatíveis com o PS2SDK, os serviços residentes, **notar o IOP reiniciado** e
  recuperar; nunca supor que um módulo continua carregado depois de trocar de ambiente.
- **Entrega:** o núcleo rodando no console, com o custo medido.

## Unidade 6 — O aplicativo Windows (a base)

- O gerenciador da conexão e das sessões, o painel, os logs. Fica **dentro do Studio** (C#/Avalonia, uma aba do PS2) em
  vez de um programa separado, para não ter duas aplicações (decisão a confirmar com o usuário).
- **Entrega:** a aba conectando, mostrando o console e os logs ao vivo.

## Unidade 7 — O motor de análise (no PC)

- Receber, validar, decodificar, normalizar, correlacionar os timestamps, achar as anomalias, classificar a severidade,
  atualizar os gráficos, gerar os alertas, guardar as evidências; separar sempre o dado medido do calculado, do estimado,
  do instrumentado, do indisponível e do não testado.
- **Entrega:** o motor com os testes de cada passo.

## Unidade 8 — O monitor do hardware

- O EE, o IOP, o DMA, o SIF, a memória, o GS, a SPU2, a temperatura (o sensor do Mechacon que a bancada já lê); cada um
  validado sozinho.
- **Entrega:** os módulos de telemetria do hardware, medidos no console.

## Unidade 9 — O depurador e a memória

- O ps2gdb integrado, a inspeção da memória (só leitura por padrão), os registradores, os breakpoints que o console
  aceita, as exceções, o histórico da execução.
- **Entrega:** o depurador remoto dentro da aplicação.

## Unidade 10 — O agente do jogo (o SDK de instrumentação)

- Nos jogos próprios e na engine: o FPS, o tempo do quadro, a memória, as alocações, os objetos, os NPCs, as posições XYZ,
  as colisões, as hitboxes, as animações, os estados da IA, as texturas, os recursos, os eventos de áudio, as exceções e o
  desenho.
- A API de entidades, as métricas do desenho e da física, os eventos e os exemplos.
- **Entrega:** um jogo de demonstração instrumentado (o MeuJogoPS2 ou o Ponto Morto), com o custo medido.

## Unidade 11 — Os adaptadores dos ambientes

- O OPL, o Browser, a Configuração do Sistema, o Memory Card, o homebrew e os jogos instrumentados: cada adaptador declara
  as capacidades, as limitações, a versão, as dependências e o estado de validação.
- **A verdade técnica a provar primeiro:** fora de um ELF nosso (o Browser e a Configuração do Sistema da BIOS) não há
  como rodar código sem um módulo residente; a viabilidade é pesquisada e medida, e o que não der fica UNSUPPORTED, sem
  fingir.
- **Entrega:** os adaptadores comprovados, cada um com a sua classificação.

## Unidade 12 — A captura de vídeo e de áudio

- **Interna, pela rede, sem placa de captura (a principal):** ler o framebuffer do GS para a memória, converter, comprimir
  e mandar pela LAN; o áudio pela SPU2 e pelos caminhos que existirem. Sem declarar captura universal sem demonstrar.
- **Externa, com uma placa de captura (opcional):** o roadmap original pede "selecionar a capturadora", e o objetivo pede
  "sem placa de captura": as duas entram, a interna como a principal e a externa só se o usuário tiver uma placa.
- **Entrega:** a captura interna experimental do GS, medida (os quadros por segundo e o custo no jogo).

## Unidade 13 — O gravador de sessões e os relatórios

- Gravar a sessão inteira sincronizada (o vídeo, o áudio, a telemetria, os logs, os eventos, os alertas, as exceções, o
  ambiente e o build); reproduzir, comparar e exportar; o banco das sessões e os relatórios de erro.
- **Entrega:** o histórico completo na aplicação.

## Unidade 14 — A validação final

- Os testes unitários, de integração, de carga e de estabilidade; o PCSX2; **o SCPH-90006**; a auditoria de segurança.
- **O critério final (do prompt):** o PS2 fala com o Windows; o Windows interpreta; funciona fora dos jogos nos ambientes
  comprovados; o agente do jogo dá o diagnóstico fundo; a captura funciona como medida; as sessões gravam, reproduzem e
  analisam; os adaptadores declaram certo as capacidades; tudo validado no console físico; a documentação diz o estado
  real.
- **Entrega:** a versão candidata.

---

## Onde cada parte fica no projeto (a árvore do prompt, adaptada)

A árvore original (`PS2-Remote-Diagnostic-System/` com `host/`, `ps2-agent/`, `game-sdk/`, `protocol/`, `emulator/`,
`tests/`, `docs/`, `tools/`) entra **dentro deste repositório**, para aproveitar o que já existe:

| No prompt | Neste projeto |
|---|---|
| `ps2-agent/` (core, modules, network, instrumentation, capture) | `engines/ps2/prds/` (o agente no console, sobre o ps2sdk) |
| `game-sdk/` | `engines/ps2/modelo3d/src/prds_agente.c/.h` (o agente, dentro da engine; o jogo de demonstração em `engines/ps2/prds/sdk/`) |
| `protocol/` (a especificação, os cabeçalhos, os esquemas) | `docs/prds/PROTOCOLO_V1.md` e `engines/ps2/prds/include/prds_protocolo.h` |
| `host/` (a aplicação, o painel, a rede, o depurador, a captura, os analisadores, as sessões, os relatórios) | `src/Ps1Engine.Core/Ps2/Prds/` e uma aba do Studio do PS2 |
| `emulator/` (o adaptador do PCSX2) | `tools/verify/` (o gate) |
| `tests/` | `tests/Ps2Engine.Tests/` e os autotestes do console (os dois consoles não se misturam) |
| `docs/` | `docs/prds/` |

## A documentação contínua

Em `docs/prds/`: a arquitetura, as decisões, os repositórios usados, as licenças, as dependências, os arquivos criados e
mudados, as compilações, os testes, as falhas, as evidências, as pendências, as limitações e as próximas tarefas; o
estado de cada unidade na fila (`docs/FILA_MEGAPROMPT_2026-11-10.md`, o bloco PRDS).

## As decisões que esperam o usuário (antes da Unidade 3)

1. A aplicação Windows dentro do Studio (a recomendação) ou um programa à parte.
2. Se há uma placa de captura (a Unidade 12 externa) ou só a interna.
3. A ordem: a Unidade 1 e a 2 são só leitura e pesquisa; da 3 em diante mexe no console e na engine do PS2.

**As respostas do usuário (18/11/2026, depois das unidades 1 e 2):**
1. **Dentro do Studio**: a aba do PS2, crescendo do 📡 Console que já existe (o RD1–RD3).
2. **Sem placa de captura**: "Fabrique você mesmo o monitor para que leia os quadros, diante da rede e imprima no
   computador". A Unidade 12 fica só com a captura interna: o jogo lê a tela do GS (`gs_leitor.c`) e manda os quadros
   pela rede, e o Studio mostra. A externa sai do plano.
