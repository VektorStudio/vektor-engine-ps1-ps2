# As ferramentas do ps2dev e como entram na engine de PS2

**Atualizado em:** 2026-11-20 (a seção 4: as correções novas do ps2sdk; antes, 2026-10-13). Avaliação pedida pelo usuário: os sites <https://ps2dev.github.io/> e <https://ps2dev.github.io/ps2sdk/> e a pasta de ferramentas abertas `Downloads/ps2 documentação 4` (o código-fonte do ecossistema ps2dev). A regra: **tudo ligado à engine**, nada solto. O que não dá para usar como está foi reescrito com código próprio.

## 1. Os sites do ps2dev

| Site | O que tem | Como entra |
|---|---|---|
| ps2dev.github.io | A página do projeto ps2dev: como instalar a toolchain (versões prontas para Windows, Linux e macOS, e o Docker), e a lista de projetos (ps2sdk, ps2sdk-ports, gsKit, ps2link, ps2client...) | O `tools/ps2_setup/instalar.sh` baixa a versão pronta para Windows (ps2dev v2.0.0). O que falta nela (o ps2link) é compilado pelo `tools/ps2_setup/ps2link.sh` |
| ps2dev.github.io/ps2sdk | A referência das funções do ps2sdk (gerada da fonte), por biblioteca: kernel, DMA, GS (libgraph, libdraw, libpacket, libpacket2), VU, pad, memory card, áudio (audsrv), USB, rede, MPEG... | É a referência das funções usadas pela engine; cada módulo da engine cita a biblioteca no [MODULOS_DA_ENGINE_PS2.md](MODULOS_DA_ENGINE_PS2.md) |

O ps2dev v2.0.0 instalado já traz quase tudo dos sites: o ps2sdk, o gsKit, o ps2sdk-ports (Lua, SDL2, zlib, png, jpeg, ogg, vorbis, theora, ps2gl, ps2stuff, ps2_drivers, curl...), os módulos do IOP (USB, rede, som, disco), o `ps2client`, o `ps2-packer` e a toolchain da VU (`dvp-as`). Faltava só o **ps2link** (o lado do console), que agora é compilado da fonte oficial.

## 2. A pasta de ferramentas (`ps2 documentação 4`)

| Ferramenta | O que é | Licença | Como entra na engine |
|---|---|---|---|
| **ps2toolchain** (+ `-ee`, `-iop`, `-dvp`), **gcc**, **binutils-gdb**, **newlib**, **pthread-embedded** | As receitas e as fontes da toolchain (compiladores do EE, do IOP e da VU; a biblioteca C; as threads) | GPL/LGPL (as ferramentas); a newlib, BSD | **Já instalada** pronta (ps2dev v2.0.0): compilar a toolchain da fonte leva horas e dá o mesmo resultado. O `dvp-as` (da `ps2toolchain-dvp`) monta o microprograma da VU1 (`src/vu1.vsm`) |
| **ps2sdk** | O SDK aberto: kernel, DMA, GS, VU, pad, memory card, som, USB, rede, MPEG | AFL-2.0 | É a base da engine. A fonte foi lida para: achar a corrida do `libmpeg` (corrigida na cópia `src/libmpeg`), o remendo do LOADFILE (IOPPATCH), as convenções do `libkbd`/`libmouse` e o formato dos pacotes do `libdraw` |
| **ps2sdk-ports** | Bibliotecas de PC portadas para o PS2 | as de cada uma | Já instaladas. Usadas: **Lua 5.4** (scripts), **libtheoradec** (vídeo Theora), **ps2gl/ps2stuff** (desenho `"ps2gl"`). O **libogg** foi trocado por uma leitura própria do Ogg (ele falha com números de série com o bit 31 no PCSX2) |
| **gsKit** | Biblioteca de desenho 2D/3D no GS | AFL-2.0 | Instalada. A engine usa o `libdraw`/`libgraph` do ps2sdk (mais baixo nível); o gsKit fica disponível |
| **ps2gl** + **ps2stuff** | OpenGL simplificado para o PS2, que desenha pela VU1 | LGPL-2.1 | O desenho `"ps2gl"` (`src/mundo_gl.cpp`), à escolha no projeto. Lido a fonte para entender a cor por vértice (só com luz) e a escala das cores |
| **lua** | A linguagem Lua | MIT | Os scripts do jogo (`src/script.c`) |
| **fluidsynth** | Sintetizador de MIDI com SoundFont (para PC) | LGPL-2.1 | **Não roda no PS2**: precisa do glib (sem porte para o PS2) e sintetiza em `double` (por software no EE). A mesma função foi feita com código próprio: o leitor de MIDI e SoundFont em C# (`Ps2Musica.cs`) e o sequenciador e mixer no PS2 (`src/musica.c`) |
| **mymc** | Ferramenta de imagens de memory card de PS2 (Python 2) | Domínio público | **Reescrito em C#** (`Ps2Cartao.cs`): formatar, listar, ler, gravar, apagar, `.psu`, ECC. Comando `ps1cli ps2 cartao`; o PCSX2 da engine usa o cartão formatado por ele |
| **ps2link** | O carregador que roda no console e recebe o jogo pela rede | AFL-2.0 | Compilado pelo `tools/ps2_setup/ps2link.sh`; `ps1cli ps2 console preparar/cartao/enviar/reiniciar` |
| **ps2client** | O lado do PC do ps2link (manda o ELF, serve o `host:`, mostra o console) | (sem arquivo de licença na fonte; o binário vem no ps2dev) | O `ps1cli ps2 console enviar` chama o `ps2client` do ps2dev (não é redistribuído pela engine) |
| **ps2eth** | Driver antigo do adaptador de rede | AFL-2.0 | Não é usado: o ps2sdk tem os módulos novos (`netman`, `smap`, `ps2ip`), que o ps2link usa |
| **ps2gdb** | Depurador remoto (o stub do GDB para o EE, pela rede, porta 12) | **Só não comercial** (c) 2003 Ray Donnelly: uso acadêmico, de pesquisa e não comercial; num produto vendido, só falando com o autor. O código feito com ele não tem restrição | Só no **build de depuração**: `sh tools/ps2_setup/ps2gdb.sh` compila fora do git, `ps1cli ps2 build --depurar` / `ps1cli ps2 console depurar <IP>` (o GDB do PC, `mips64r5900el-ps2-elf-gdb`, vem no ps2dev; as DLLs dele pelo `msys_dlls.py`). O `ps1cli ps2 iso` e o Makefile recusam o disco com ele. Falta provar num console com rede (DT-94) |
| **lwip** | Pilha TCP/IP | BSD | Já está dentro do ps2sdk (`ps2ip`), usada pelo ps2link |
| **libconfuse**, **libtap** | Leitor de arquivos de configuração; testes no formato TAP | ISC; LGPL | Instalados no ps2sdk-ports. Não usados: a engine guarda a configuração no `ps2projeto.json` (lido no PC) e os testes dela são os autotestes `PS2ENGINE:` |
| **masp** | Montador de macros (usado com o openvcl) | GPL-2 | Não usado: o microprograma da VU1 da engine é escrito direto para o `dvp-as` |
| **openvcl** | Otimizador de microprogramas da VU (o "VCL" aberto) | AFL-2.0 | Não usado ainda: o microprograma próprio é pequeno e direto. Útil se um dia o microprograma crescer |
| **ps2-packer** | Comprime ELFs | AFL-2.0 | Já vem no ps2dev (o ps2link usa). A engine não comprime o jogo (o disco tem espaço; comprimir atrasa a partida) |
| **ps2dev-docker** | A toolchain num contêiner Docker | — | Não usado: a engine usa a versão pronta para Windows (decisão anterior do usuário: sem Docker) |
| **ps2dev.github.io** | A fonte do site | — | Ver a seção 1 |

## 3. O que precisou de cuidado

- **Licenças.** O que vai dentro do jogo: ps2sdk (AFL-2.0), Lua (MIT), libtheoradec (BSD) e, só no desenho `"ps2gl"`, o ps2gl/ps2stuff (LGPL-2.1: quem distribuir o jogo tem de permitir trocar a biblioteca). O libmpeg vai como cópia modificada (AFL-2.0, com o aviso no `src/libmpeg/LEIAME.md`).
- **BIOS.** O PCSX2 precisa da BIOS de um console de verdade; a engine usa a que o usuário pôs na pasta do PCSX2 e nunca baixa BIOS.
- **Erros achados nas ferramentas** (todos contornados na engine, com a prova no gate): a corrida da marca `s_CSCFlag` no libmpeg; o libogg recusando números de série com o bit 31 no PCSX2; o `draw_texture_sampling`/`draw_texture_wrapping` do libdraw fechando o pacote GIF sem fim de pacote (trava quando nada vem depois); a BIOS de verdade sem carregar módulos da memória do EE sem o remendo.

## 4. As correções novas do ps2sdk (20/11/2026, o bloco SDK da fila)

A conferência dos 30 repositórios de <https://github.com/ps2dev>: a lista bate com a seção 2 (o que mudou desde 13/10 é o ODE, compilado pelo `tools/ps2_setup/ode.sh`, e o ps2gdb já instalado). O ps2dev v2.0.0 (17/05/2026) continua a única versão pronta. Até o commit `cf9557d3` (17/11) o ps2sdk teve 232 commits; só entra o que corrige uma parte que a engine liga e que ela ainda não tem consertada:

| Correção do ps2sdk | Na engine |
|---|---|
| `11daa5d` e `a2b78da`: o `sys_now()` do lwIP do EE vinha do `clock()` de 32 bits e voltava a zero aos 71,6 minutos (o TCP, o ARP, o DHCP e o DNS paravam para sempre); o prazo das esperas estourava acima de 71,6 minutos | **Entrou**: o `tools/ps2_setup/ps2ip.sh` refaz o `libps2ip.a` (e o `libsocket.a`, a mesma biblioteca) da fonte fixada, com o SHA-256 conferido; o antigo fica em `libps2ip_v2.0.0.a` (`--voltar`). Quem liga: a Central PRDS (`-lps2ip`). A prova: `tools/verify/tests/test_ps2ip_relogio.py` |
| `a529d580`: os tamanhos trocados no DMA do MPEG | Já estava: a cópia `src/libmpeg` corrigiu em 13/10 |
| `0c81286`: o `errno` fraco desalinhado com o `-lps2ip` (tela preta no console) | Não acontece: no nosso link o `errno` é o da newlib, alinhado (conferido no ELF da Central) |
| `mcman`: a gravação fora do limite ao corrigir o ECC | Não usado: a engine usa o `mcman` do ROM do console |
| `libcglue`: o `lseek` de 64 bits, os descritores, o `select` | Fora: só arquivos acima de 2 GB e casos de erro que a engine não provoca |
| O resto (HD, SMB, `atad`, amostras, refatorações) | Fora: a engine não usa |
