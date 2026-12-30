# PRDS, Unidade 1: a auditoria do console SCPH-90006 (18/11/2026)

**O que é:** o relatório de compatibilidade do console de teste do usuário com o PRDS, feito só com o que o projeto já
sabe (a regra 24 do `CLAUDE.md`, `docs/bancada/`, `docs/ps2/`, as notas de retomada de 18/11). Nada aqui foi medido
agora: esta unidade é só leitura. O que só o console responde vira o **roteiro da seção 4**, para o usuário rodar.

**A classe de cada dado** (a Unidade 0): **medido** (lido do console), **declarado** (a etiqueta ou o usuário),
**comunidade** (PS2Ident, psdevwiki, consolemods: não lido no aparelho), **emulador** (só o PCSX2) e **não testado**.

---

## 1. O que já se sabe

### 1.1 O aparelho

| Item | Valor | Classe | Fonte |
|---|---|---|---|
| Modelo | PS2 Slim **SCPH-90006** (série 9000x, a última) | declarado (fotos da etiqueta, 13/11) | regra 24 |
| Região | NTSC-J, modelo da Ásia (o final 06 é Hong Kong) | declarado | regra 24 |
| Vídeo | NTSC, 60 Hz | declarado | regra 24 |
| Fabricação | 2008, Foxconn, série HE8788857; 220–240 V com a fonte dentro | declarado | regra 24 |
| Placa | GH-070, GH-071 ou GH-072 | comunidade; **a conferir** | regra 24 |
| BIOS | família 9000x, ROMVER **0220 ou 0230** | comunidade; **a conferir** | regra 24 |
| IOP | o PowerPC com o DECKARD rodando o código MIPS do IOP (do SCPH-750xx em diante) | comunidade | `docs/ps2/REGRAS_DO_PS2.md` (16/11), psdevwiki |
| GS | separado do EE de novo nos 790xx/900xx | comunidade | `docs/ps2/PSDEVWIKI_NOTAS.md` |
| Rede | o DEV9 (SMAP) **dentro** do console; sem baia de expansão, sem HD | comunidade | regra 24 |
| USB | 2 portas USB 1.1 | comunidade | regra 24 |
| Menu da BIOS | só inglês e chinês (a região na ROM e na NVM; a NVM nunca é gravada) | declarado | regra 24 |
| Defeito | não guarda a data, a hora nem as configurações ao desligar (provável bateria do relógio) | declarado | regra 24 |
| Leitor | DVD-R gravado não dá boot (o console não tem desbloqueio) | **medido** (17/11, o Ponto Morto) | `REGRAS_DO_PS2.md` seção 11 |

### 1.2 O que já rodou nele (provado no aparelho)

| O quê | Resultado | Data | Fonte |
|---|---|---|---|
| Abrir um ELF pela **aba Apps do OPL**, do pendrive | funciona | 14/11 a 17/11 | a bancada e o Ponto Morto |
| A bancada do PS2 abre | abre, depois de duas correções achadas no console (o IOP zerado antes dos módulos; o `sceCdInit(SCECdINoD)`) | 14/11 | `docs/bancada/ESTADO_E_PLANO_PROMPT_MESTRE.md` |
| Uma ISO da engine pelo OPL (USB, pasta `DVD/`) | roda; a de **teste** travou (os autotestes desenham na TV); a de entrega é a regra | 17/11 | `REGRAS_DO_PS2.md` seção 11, regra 27 |
| Os módulos IRX da engine no IOP do DECKARD | carregam (a ISO rodou) | 17/11 | idem |
| O vídeo da marca da engine | ficou parado no 1º quadro (no emulador andava) | 17/11 | idem |

### 1.3 O que **nunca** foi provado nele (importa ao PRDS)

| O quê | Estado | Dívida |
|---|---|---|
| **A rede (DEV9/SMAP) com um ELF nosso ou com o ps2link** | não testado: o pendrive do ps2link está pronto, nunca rodou no console | DT-94, RD4 |
| O ps2gdb (o stub do GDB pela rede) | não testado no console | DT-97, RD4 |
| A sessão completa da bancada (o Rápido, o Geral, o relatório no PC) | não testado | DT-466, BM7 |
| O ROMVER, o Mechacon, o modelo pelo `sceCdRM`, o ID do i.LINK, a temperatura | não medidos (só o PCSX2, que devolve um Mechacon 6.2 com a BIOS 1.60) | DT-466 |
| A placa (GH-07x) | não conferida | regra 24 |

### 1.4 A rede de casa (o que já está preparado)

| Item | Valor | Fonte |
|---|---|---|
| A rede do PC | 192.0.2.x, máscara 255.255.255.0, gateway 192.0.2.1 | `docs/retomada/2026-11-18_skills-designed.md` |
| O IP do PS2 (fixo) | **192.0.2.80** | o `IPCONFIG.DAT` em `tools/bin/pendrive_ps2link/APPS/PS2LINK/` |
| O caminho | PS2 → switch → roteador 192.0.2.1 → PC | idem (RD4) |
| O ps2link | `PS2LINK.ELF` + `IPCONFIG.DAT` + `title.cfg`, prontos para a pasta `APPS` do pendrive (aba Apps do OPL) | idem |

### 1.5 Uma informação conflitante no projeto (corrigir depois)

`docs/ps2/PSDEVWIKI_NOTAS.md` (14/10) e `docs/ps2/TESTE_NO_CONSOLE.md` (seção 0 e seção 6) chamam o console do usuário de
**SCPH-90001** (NTSC-U, chassi R, placa GH-071-42, BIOS 2.30). A regra 24 (13/11, com as fotos da etiqueta) diz
**SCPH-90006** (NTSC-J Ásia). **Vale a regra 24.** A placa GH-071-42 e a BIOS 2.30 dessas notas são de antes da etiqueta e
**não** foram lidas no aparelho. A correção dos dois textos não é desta unidade (só leitura): fica anotada no fim
(seção 6) e entra quando a U1 for confirmada no console.

---

## 2. A compatibilidade com o PRDS (o que se espera, sem prova ainda)

| Peça do PRDS | No SCPH-90006 | Classe | Por quê |
|---|---|---|---|
| Abrir homebrew | **SUPPORTED** | medido | a aba Apps do OPL já abriu a bancada e os jogos |
| Rede pelo DEV9 interno (ps2dev9 + smap + ps2ip/netman) | **NOT TESTED** | — | o slim tem a rede dentro; o ps2link do projeto carrega `ps2ip.irx`, `netman.irx`, `smap.irx` e `udptty.irx` (o Makefile do ps2link). Falta o primeiro ping (o roteiro, passo B) |
| O ps2link e o ps2client (os ELF pelo cabo, os logs, o `host:`) | **NOT TESTED** | — | depende da rede |
| O ps2gdb (a depuração do EE) | **NOT TESTED** | — | depende da rede; só o EE, um contexto só (o README do ps2gdb) |
| A temperatura pelo Mechacon (S 0x03/0xEF) | **NOT TESTED** | — | nos 9000x o PS2Temps funciona pela comunidade; a bancada diz "não medida" quando o Mechacon não responde |
| Os contadores do EE (PCR0/PCR1) | **NOT TESTED** | — | o mesmo R5900 de todos os modelos; a ordem dos eventos de cache está na DT-456 |
| Ler a VRAM do GS (a captura interna) | **NOT TESTED** | emulador | o `gs_leitor.c` passou no PCSX2; o caminho Local → Host do GS é o mesmo em todos os modelos |
| O IOP do DECKARD | **PARTIAL** | medido em parte | os IRX da engine carregam; os **tempos** do IOP medem diferente do emulador (REGRAS_DO_PS2, 16/11) |
| A data e a hora do console | **UNSUPPORTED** (para o PRDS) | declarado | o relógio não se guarda: o PRDS usa o relógio do PC como a referência da sessão e o do EE (`cpu_ticks`) só como o tempo relativo |
| O Browser e a Configuração do Sistema (sem ELF nosso) | **NOT TESTED**; o esperado é UNSUPPORTED sem um módulo residente | — | a Unidade 11 prova |

**Conclusão provisória:** nada do que se sabe impede o PRDS no SCPH-90006. **O bloqueio é um só e é de prova, não de
compatibilidade:** a rede nunca rodou no aparelho. O passo B do roteiro abaixo (o ping no ps2link) destrava a
Unidade 3, e ele já está pronto para o usuário rodar (é o mesmo RD4 da sessão do Studio).

---

## 3. As perguntas que só o usuário responde

1. **Como o OPL abre no seu console?** (o FreeMcBoot pelo OpenTuna/FunTuna no cartão, o PS2BBL, o FreeDVDBoot ou outro).
   Os documentos do projeto não dizem. Importa para a Unidade 11 (os adaptadores: o que roda antes do OPL) e para saber se
   o uLaunchELF está à mão.
2. **A versão do OPL** (aparece no canto da tela de configurações ou no nome do ELF).
3. **O switch e o cabo:** o PS2 vai ao switch que vai ao roteador 192.0.2.1, ou direto ao PC? (O roteiro supõe o switch.)
4. **Uma placa de captura** (a pergunta da Unidade 12): tem ou não.

---

## 4. O roteiro para o usuário (o que só o console responde)

Cada passo é **só leitura**: nada grava na NVM, na ROM nem no Mechacon. Leva uns 20 minutos. Traga as fotos da TV e os
arquivos indicados.

### Passo A — a identidade do console (a bancada do projeto)

A bancada já está no pendrive (`<LOCAL_BENCH_DIR>\PENDRIVE\APPS\BANCADA\BANCADA.ELF`, o ELF do gate de 16/11).

1. Pendrive no PS2, abra o OPL, aba **Apps**, **BANCADA**.
2. Escolha o modo **Rápido**.
3. No fim, tire uma foto da tela da ficha (o modelo, a BIOS, o Mechacon, a temperatura).
4. Desligue, ponha o pendrive no PC e traga a pasta **`OPL\BANCADA`** (ou `BANCADA\` na raiz) inteira.

O que isso responde: o **ROMVER** (a versão, a região, a data da BIOS), o **modelo pelo `sceCdRM`**, a **versão do
Mechacon** (`sceCdMV`), o **ID do i.LINK**, a **temperatura**, a RAM e a resposta do DEV9 (a sonda de expansão). É o
mesmo BM7/DT-466 que já esperava.

### Passo A2 (opcional) — o PS2Ident

O PS2Ident (do SP193) dá a **revisão da placa** (GH-07x) e os números dos chips, que a bancada não lê. Se você já tem o
PS2Ident no pendrive, abra-o pela aba Apps e fotografe as telas (ou traga o relatório que ele grava). O projeto não
distribui o PS2Ident: é por sua conta, e só a leitura (não use nenhuma opção de gravar ou de "dump" do Mechacon).

### Passo B — a rede (o primeiro ping)

1. Copie `tools\bin\pendrive_ps2link\APPS\PS2LINK` para a pasta `APPS` do pendrive.
2. Ligue o cabo do PS2 ao switch (o mesmo do PC).
3. No OPL, aba Apps, **PS2LINK (depurar pela rede)**. A tela do ps2link aparece com o IP **192.0.2.80**.
4. No PC, num terminal:

```powershell
ping 192.0.2.80
```

5. Se responder, mande a mim: "o ping respondeu". Daí eu rodo, do PC, `ps1cli ps2 console enviar 192.0.2.80 ...` com
   você olhando a TV (é o começo da Unidade 3).
6. Se não responder: a luz da porta de rede do PS2 acende? O firewall do Windows deixa passar o `ps2client.exe` (TCP
   18193, UDP 18194)?

**O que isso responde:** se o DEV9 interno funciona com o ps2sdk do projeto. É a única coisa que bloqueia a Unidade 3.

---

## 5. A tabela para preencher (depois do roteiro)

| Item | Esperado | Lido no console |
|---|---|---|
| Placa | GH-070/071/072 | |
| ROMVER | 0220 ou 0230, região J | |
| Modelo (`sceCdRM`) | SCPH-90006 | |
| Mechacon (`sceCdMV`) | a versão da família 9000x | |
| Temperatura | 0–100 °C ou "não medida" | |
| DEV9 respondeu | sim | |
| Ping no ps2link | responde | |
| Como o OPL abre | | |
| Versão do OPL | | |
| Placa de captura | | |

---

## 6. O que fica para depois desta unidade

- Corrigir o "SCPH-90001" em `docs/ps2/PSDEVWIKI_NOTAS.md` e `docs/ps2/TESTE_NO_CONSOLE.md` para SCPH-90006 (com a nota
  de que a placa e a BIOS de lá eram suposição). O `TESTE_NO_CONSOLE.md` está sem commit de outra sessão hoje (a do
  Studio, RD1–RD3): a correção dele entra depois do commit dela; a do `PSDEVWIKI_NOTAS.md` entra junto.
- Preencher a seção 5 e reclassificar a seção 2 (NOT TESTED → SUPPORTED, PARTIAL ou UNSUPPORTED), com a data.
