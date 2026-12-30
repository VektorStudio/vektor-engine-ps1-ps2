# PS2 ENGINE (modelo 3D): compila build/jogo.elf com o ps2dev (ps2sdk, licença AFL-2.0).
# Precisa de PS2SDK apontando para a pasta ps2sdk do ps2dev (o ps1cli e o verify.py fazem isso; caminhos sem espaço).
EE_BIN = build/jogo.elf
EE_OBJS = build/main.o build/mapa.o build/mundo.o build/som.o build/cartao.o build/texto.o build/fonte_ps2.o build/disco.o build/jogador.o build/personagem.o build/personagem_ia.o build/musica.o build/musica_combate.o build/rede_pacote.o build/rede.o build/lobby.o build/online.o build/musica_ia.o build/recorte.o build/pacote.o build/script.o build/arena.o build/script_jogo.o build/usb.o build/terreno.o build/terreno_ia.o build/doutor.o build/luz.o build/faixa.o build/particulas.o build/sprite3d.o build/sprites_ia.o build/camada2d.o build/inventario.o build/spawn.o build/luz_assada.o build/luz_viva.o build/ator.o build/atores_ia.o build/cinematica.o build/ambiente.o build/fita.o build/musica_audio.o build/avisos_ia.o build/sombra.o build/decal.o build/lanterna.o build/rosto.o build/clima.o build/telafx.o build/diario.o build/idioma.o build/sustos.o build/caderno.o build/combate.o build/hudvida.o build/pilha.o build/impactos.o build/fisica.o build/fonemas.o build/savever.o build/pausa.o build/som3d.o build/creditos.o build/reverb.o build/voz.o build/simd.o build/persia_carga.o build/lod.o build/octree.o build/lz4.o build/estresse.o build/crash.o build/crash_fonte.o build/controle.o build/agua.o build/mar.o build/ik.o build/ik_rampa.o build/fantasma.o build/pedacos.o build/enigma.o build/ragdoll.o build/filme_mat.o build/filme3d.o build/filme3d_ia.o build/efeitos.o build/reflexo.o build/inspetor.o build/anel.o build/fluxo.o build/marcas.o build/sala.o build/camera.o build/fundo.o build/ceu.o build/campo.o build/entidade.o build/dialogo.o build/rw.o build/rw_nativo_teste.o build/rw_txdps2.o build/rw_txdps2_teste.o build/orwf_core.o build/orwf_clump.o build/orwf_world.o build/orwf_txd.o build/orwf_anim.o build/icone_ia.o build/colisoes_ia.o build/fps.o build/pose_ao_vivo.o build/gs_leitor.o build/ogg_leitor.o build/video.o build/som_video.o build/video_teste.o build/video_intro.o build/libsd_irx.o build/audsrv_irx.o build/ps2snd_irx.o build/usbd_irx.o build/ps2kbd_irx.o build/ps2mouse_irx.o build/boca.o build/boca_ia.o build/ritmo.o build/lutador.o build/luta_rede.o build/script_luta.o build/dados.o build/dados_ia.o build/param_ia.o build/depurar.o build/captura.o build/tentaculo_ps2.o build/arsenal_rpg_ps2.o build/fisica_mundo_ps2.o build/realismo_ps2.o build/blinn_bump_ps2.o build/streaming_vchk.o build/anim_q15.o build/obb_ps2.o build/vert_compacto.o build/ps2_hw_opt.o
# GP3 (29/11): o capim e as pedrinhas por setor do terreno (detalhe.h)
EE_OBJS += build/detalhe.o
# os objetos e os sons da Produção IA: embutidos (src/modelos_ia.c e src/sons_ia.c) ou, no build do disco
# (make PS2_ASSETS_DISCO=1, o ps1cli ps2 iso), do ASSETS/PACOTE.BIN, com as tabelas embutidas vazias (src/vazio_ia.c)
ifeq ($(PS2_ASSETS_DISCO),1)
EE_OBJS += build/vazio_ia.o
EE_CFLAGS += -DPS2_ASSETS_DISCO
# item 55, E6: o mesmo ELF rodando pela aba Apps do OPL lê do pendrive (mass:); a pilha USB de armazenamento do ps2sdk
# (AFL-2.0) vai dentro do ELF para quando o loader não deixou uma no IOP (disco.c)
EE_OBJS += build/bdm_irx.o build/bdmfs_fatfs_irx.o build/usbmass_bd_irx.o
# F25: a leitura grande sem esperar (leitura.c): o iomanX e o fileXio do ps2sdk (AFL-2.0) dentro do ELF
EE_OBJS += build/leitura.o build/iomanX_irx.o build/fileXio_irx.o
else
EE_OBJS += build/modelos_ia.o build/sons_ia.o
endif
# o mapa dos 32 MB (DT-105, src/mapa.h): o linkfile do ps2sdk com a arena do nível em endereço fixo e o heap limitado por ela
EE_LINKFILE = linkfile
ifeq ($(PS2_ASSETS_DISCO),1)
EE_LIBS_DISCO = -lfileXio
endif
# o Lua 5.4 (scripts do jogo, MIT), o Theora e o Vorbis (vídeo e o som dele, BSD) vêm do ps2sdk-ports, que o ps2dev já traz
EE_LIBS = -ldraw -lgraph -lmath3d -lpacket -ldma -lpad -laudsrv -lmc -lpatches -lkbd -lmouse -ldebug -leedebug -llua -ltheoradec -lvorbis -logg -lm $(EE_LIBS_DISCO)
# só float de 32 bits (a FPU do EE não tem double: um double vira conta por software): as constantes sem o "f" viram float
# e qualquer conversão escondida para double é erro de compilação (o documento mestre, 2.1)
EE_CFLAGS += -Wall -Wextra -Werror -Isrc -fsingle-precision-constant -Wdouble-promotion
# ED5 (21/11): a versão do código (o commit) na tela de título e na tela de erro, para saber qual disco rodou
# ES11 (29/11): o commit e a data dele ("adfa916b-dirty 2026-11-28"); fora do git, vazio
# ENG1 (29/11): a versão da engine na frente ("E1.0 adfa916b-dirty 2026-11-28"; a mesma do GameFlowCodegen.EngineVersao)
ENGINE_VERSAO := 1.0
JOGO_VERSAO_TXT := $(strip E$(ENGINE_VERSAO) $(shell git describe --always --dirty 2>/dev/null) $(shell git log -1 --format=%cs 2>/dev/null))
EE_CFLAGS += -DJOGO_VERSAO='"$(JOGO_VERSAO_TXT)"'
# P39: a pilha de cada função e o grafo de chamadas (build/*.su e *.ci), como no PS1; o ps1cli pilha --ps2 acha o pior
# caminho a partir do main contra os 128 KB do _stack_size do linkfile (só informação para o compilador: o código é o mesmo)
EE_CFLAGS += -fstack-usage -fcallgraph-info=su
# P11: a conta das alocações dentro do quadro (malloc_conta.c): o link embrulha o alocador, inclusive o das bibliotecas
EE_OBJS += build/malloc_conta.o
EE_LDFLAGS += -Wl,--wrap=malloc -Wl,--wrap=calloc -Wl,--wrap=realloc -Wl,--wrap=memalign
# o desenho: vu1 (o padrão: microprograma próprio da VU1, src/vu1.vsm, para o que está inteiro na tela; o recorte do EE
# para o resto) ou ee (tudo pelo EE). O ps1cli passa o "desenho" do ps2projeto.json.
DESENHO ?= vu1
# o MPEG no IPU (com a cópia do libmpeg do ps2sdk em src/libmpeg; ver o LEIAME de lá), em todos os desenhos (no ps2gl,
# quadro a quadro como textura); a tela do vídeo Theora pelo libdraw só fora do ps2gl (lá é o mundo_gl.cpp)
EE_OBJS += build/mpeg.o build/mpeg_teste.o build/mpeg_grande.o build/imagem.o build/imagens_ia.o build/abertura.o build/abertura_ia.o build/demo.o build/contadores.o build/multidao.o build/imagem_tela.o build/imagem_textura.o build/libmpeg.o build/libmpeg_core.o build/libmpeg_op.o
ifneq ($(DESENHO),ps2gl)
EE_OBJS += build/tela_video.o
endif
# a tela: 32 (o padrão: tela de 32 bits e zbuffer de 32) ou 16 (PSMCT16 e PSMZ16, com o pontilhado do GS ligado: libera
# ~1,1 MB da VRAM para as texturas). O ps1cli passa o "tela" do ps2projeto.json. O ps2gl cuida da tela dele (só 32).
TELA ?= 32
# o vídeo (8.2b): 480i (o padrão: segurar triângulo + X no começo passa para 480p), 480p (começa progressivo: só pelo
# cabo componente) ou 480i_fixo (sem a troca); a tela larga (8.2c): auto (a opção 16:9 da BIOS), sim ou nao
VIDEO ?= 480i
LARGA ?= auto
# o anel de texturas (anel.c): auto = só quando as texturas não cabem; forcado = todas as texturas dos objetos sobem
# pelo anel a cada quadro (para o gate provar o caminho)
ANEL ?= auto
# os pacotes da VIF1 escritos pelo UCAB (o espelho 0x30000000 sem cache, item 20 da fila): desligado por padrão
# o recorte dos objetos que cruzam a borda (o plano próximo): ee = o recorte do EE (o padrão); vu1 = na VU1 (item 24)
RECORTE ?= ee
ifeq ($(RECORTE),vu1)
EE_CFLAGS += -DPS2_RECORTE_VU1
endif
# P12: o modelo da luz no começo do jogo: sh = o padrão; hl = o Half-Lambert (o jogo troca pelo ps2.luz_modo)
LUZ ?= sh
ifeq ($(LUZ),hl)
EE_CFLAGS += -DPS2_LUZ_HL
endif
# Field Rendering 480i (offset vertical 0,5 px por campo + letterbox GS opcional via ps2.letterbox)
FIELD ?= nao
ifeq ($(FIELD),sim)
EE_CFLAGS += -DPS2_FIELD_RENDER
endif
# o personagem com esqueleto que cruza a borda da tela (DT-130, o "skinNaBorda" do ps2projeto.json): ee = o skin e o
# recorte exato pelo EE (o padrão); vu1 = o skin pela VU1 assim mesmo (somem os triângulos com um vértice fora do volume)
SKINBORDA ?= ee
ifeq ($(SKINBORDA),vu1)
EE_CFLAGS += -DPS2_SKIN_BORDA_VU1
endif
# vu1recorte (DT-300): o mesmo, com o triângulo cortado na VU1 (a entrada SkinRecorte) em vez de sumir pelo ADC
ifeq ($(SKINBORDA),vu1recorte)
EE_CFLAGS += -DPS2_SKIN_BORDA_VU1 -DPS2_SKIN_BORDA_RECORTE
endif
# o tamanho dos 2 pacotes do quadro em KB (DT-143: o "pacoteKb" do ps2projeto.json, medido pelo PACOTEPICO); vazio = o
# pior caso de todos os limites (MUNDO_QWORDS, ~5,3 MB cada)
ifneq ($(PACOTE_KB),)
EE_CFLAGS += -DPS2_PACOTE_KB=$(PACOTE_KB)
endif
# HE12 (21/11): o tamanho de cada um dos 2 pacotes da cadeia da VIF1 em KB (o "pacoteVu1Kb" do ps2projeto.json, medido pelo
# VU1PICO); vazio = 24.000 qwords (375 KB)
ifneq ($(VU1KB),)
EE_CFLAGS += -DPS2_VU1_PACOTE_KB=$(VU1KB)
endif
# HE2 (22/11): quantos objetos o jogo aceita (o "modelosMax" do ps2projeto.json, de 64 a 512; vazio = 64). Um mapa cortado
# em células (os materiais do HL2) passa dos 64; a soma dos vértices segue no MODELOS_MAX_VERTS
ifneq ($(MODELOS),)
EE_CFLAGS += -DMODELOS_MAX=$(MODELOS)
endif
# HE2 etapa 2 (22/11): o modo sala do pacote (o "pacoteSalas" do ps2projeto.json): os objetos lidos do disco por sala,
# numa região de PACOTE_SALA_KB da RAM e VRAM_SALA_KB da VRAM, que voltam ao zero na troca de sala (só o build do disco)
ifneq ($(PACOTE_SALA_KB),)
EE_CFLAGS += -DPS2_PACOTE_SALAS -DPACOTE_SALA_KB=$(PACOTE_SALA_KB) -DVRAM_SALA_KB=$(VRAM_SALA_KB)
endif
# quantas cópias de cada tipo de ator aparecem juntas (o "personagensNaTela": um jogo de luta com 4 lutadores do mesmo
# corpo põe 4); o pacote do quadro não fica abaixo do mínimo delas (vazio = 1)
ifneq ($(PERSONAGENS),)
EE_CFLAGS += -DPS2_PERSONAGENS_NA_TELA=$(PERSONAGENS)
endif
# o menu (fluxo.c, item 25): MENU=sim liga o título, o menu e as opções antes do jogo; MENU_TESTE=sim aperta os botões
# sozinho (o gate)
MENU ?= nao
ifeq ($(MENU),sim)
EE_CFLAGS += -DPS2_MENU
endif
# o modo demonstração (M12, demo.h): DEMO_SEGUNDOS parados no título tocam a fita DEMO.BIN (o "demonstracao" do
# ps2projeto.json; 0 = desligado)
DEMO_SEGUNDOS ?= 0
EE_CFLAGS += -DPS2_DEMO_SEGUNDOS=$(DEMO_SEGUNDOS)
ifeq ($(MENU_TESTE),sim)
EE_CFLAGS += -DPS2_MENU_TESTE
endif
# PORTA_TESTE=sim: o PORTAPASSA (item 52c) anda pela porta recortada da sala (o gate)
ifeq ($(PORTA_TESTE),sim)
EE_CFLAGS += -DPS2_PORTA_TESTE
endif
UCAB ?= nao
# a rede (item 50c): REDE=sim (o "online": true do ps2projeto.json) põe os módulos da placa de rede do ps2sdk dentro do
# ELF (ps2dev9, netman, smap, ps2ip-nm e ps2ips: ~142 KB) e a ponte do EE (-lps2ips); a rede só liga quando o jogo pede.
# REDE_TESTE=sim (com REDE_SERVIDOR=a.b.c.d): o REDEIOP liga a rede no boot e fala com o ps1cli ps2 servidor do PC (a
# rodada opcional do PCSX2 com rede)
REDE ?= nao
ifeq ($(REDE),sim)
EE_CFLAGS += -DPS2_REDE
EE_OBJS += build/ps2dev9_irx.o build/netman_irx.o build/smap_irx.o build/ps2ipnm_irx.o build/ps2ips_irx.o
EE_LIBS += -lps2ips -lnetman
ifeq ($(REDE_TESTE),sim)
EE_CFLAGS += -DPS2_REDE_TESTE -DPS2_REDE_SERVIDOR=\"$(REDE_SERVIDOR)\"
endif
endif
# o HTTPS (RM1, 23/11/2026): HTTPS=sim (o "https": true do ps2projeto.json, sempre junto com REDE=sim) liga o https.c ao
# curl 8.17 e ao wolfSSL 5.8.2 do ps2dev (TLS 1.2 e 1.3, sobre o TCP/IP do IOP do REDE) e embute as raízes da Mozilla
# (src/raizes_mozilla.pem, MPL-2.0). Sem, o https.c só tem as funções vazias (HTTPS_SEM_SUPORTE). O wolfSSL é GPLv3.
EE_OBJS += build/https.o
# o ENet nas partidas (RM4): com REDE=sim, o ENet 1.3 do ps2dev (MIT; o .a fica em ports/lib/static)
EE_OBJS += build/enet_jogo.o
ifeq ($(REDE),sim)
EE_LIBS := $(PS2SDK)/ports/lib/static/libenet.a $(EE_LIBS)
endif
HTTPS ?= nao
ifeq ($(HTTPS),sim)
ifneq ($(REDE),sim)
$(error HTTPS=sim precisa de REDE=sim: o HTTPS roda sobre a rede do rede.c)
endif
EE_CFLAGS += -DPS2_HTTPS
EE_OBJS += build/raizes_pem.o
EE_LIBS := -lcurl -lwolfssl -lz $(EE_LIBS)
endif
# ENTREGA=sim (o ps1cli ps2 entrega): a ISO para o console, sem os ~220 autotestes do boot e do laço (os que desenham na
# tela da TV, leem a VRAM, gravam saves de teste no cartão e estressam o GS e a VU1). No PS2 do usuário (17/11) a ISO com
# eles parou no meio, com a tela de teste na TV; os autotestes ficam para os builds de teste e o gate
ENTREGA ?= nao
ifeq ($(ENTREGA),sim)
EE_CFLAGS += -DPS2_ENTREGA -Wno-unused-function -Wno-unused-variable -Wno-unused-but-set-variable
# LP1 (28/11/2026): o ligador descarta o que a entrega não usa (os autotestes e os clipes de teste embutidos): o ELF
# do projeto novo cai de 2,54 MB para 1,89 MB e a memória fixa (bss) 984 KB, que voltam para o heap
EE_CFLAGS += -ffunction-sections -fdata-sections
EE_LDFLAGS += -Wl,--gc-sections
# LP2 (28/11/2026): o maior personagem do projeto (o jogador e os atores; o Studio conta) no lugar dos 13.500 vértices
ifdef PERS_MAX
EE_CFLAGS += -DPERS_MAX_VERTS=$(PERS_MAX)
endif
endif
# RELATORIO=sim (o ps1cli ps2 entrega --teste, 18/11): a versão de teste grava o RELATORIO/ ao lado do ELF (o registro,
# o FPS por sala e as fotos da tela; relatorio.h); pela aba Apps do OPL, no pendrive
EE_OBJS += build/relatorio.o
# MJ1 (24/11): a vigia de trava (vigia.h): o VIGIATEST em todos os builds; ligada só no RELATORIO
EE_OBJS += build/vigia.o
# PRDS (19/11): a telemetria do jogo (telemetria.h): a conta em todos os builds (o TELEMETRIATEST), as linhas só no RELATORIO
EE_OBJS += build/telemetria.o
# PRDS10 (04/12): o agente do jogo (prds_agente.h), pela telemetria: a linha PRDS:AG a cada 60 quadros
EE_OBJS += build/prds_agente.o
RELATORIO ?= nao
ifeq ($(RELATORIO),sim)
EE_CFLAGS += -DPS2_RELATORIO
endif
# AE7: COBERTURA=sim conta as linhas que rodam no percurso do gate (cobertura.c; tools/verify/cobertura_ps2.py). Nunca na
# entrega: o código fica maior e mais lento
ifeq ($(COBERTURA),sim)
ifeq ($(ENTREGA),sim)
$(error COBERTURA=sim não vale com ENTREGA=sim)
endif
EE_OBJS += build/cobertura.o
EE_CFLAGS += -DPS2_COBERTURA --coverage -fprofile-info-section=gcov_info
EE_LIBS += -lgcov
endif
# o FPS no canto da tela (fps.h): nos builds de teste; FPS=nao (a ISO final do jogo) tira da tela
ifneq ($(FPS),nao)
EE_CFLAGS += -DPS2_FPS
endif
# a queda segura para 30 fps fixos (item 55, E5; ritmo.h): QUEDA30=sim (o "queda30": true do ps2projeto.json);
# QUEDA30_TESTE=sim liga a carga de mentira do RITMO30 (o gate)
ifeq ($(QUEDA30),sim)
EE_CFLAGS += -DPS2_QUEDA30
ifeq ($(QUEDA30_TESTE),sim)
EE_CFLAGS += -DPS2_QUEDA30_TESTE
endif
endif
ifeq ($(FITA),gravar)
EE_CFLAGS += -DPS2_FITA_GRAVAR
else ifeq ($(FITA),repetir)
EE_CFLAGS += -DPS2_FITA_REPETIR
endif
ifeq ($(FITA_TESTE),sim)
EE_CFLAGS += -DPS2_FITA_TESTE
endif
ifneq ($(FITA_QUADROS),)
EE_CFLAGS += -DPS2_FITA_QUADROS=$(FITA_QUADROS)
endif
ifeq ($(UCAB),sim)
EE_CFLAGS += -DPS2_UCAB
endif
ifeq ($(ANEL),forcado)
EE_CFLAGS += -DPS2_ANEL_FORCADO
endif
ifeq ($(VIDEO),480p)
EE_CFLAGS += -DPS2_480P
else ifeq ($(VIDEO),480i_fixo)
EE_CFLAGS += -DPS2_SEM_480P
endif
ifeq ($(LARGA),sim)
EE_CFLAGS += -DPS2_TELA_LARGA=1
else ifeq ($(LARGA),nao)
EE_CFLAGS += -DPS2_TELA_LARGA=0
endif
ifeq ($(TELA),16)
ifeq ($(DESENHO),ps2gl)
$(error TELA=16 não vale com DESENHO=ps2gl: o ps2gl cuida da tela dele)
endif
EE_CFLAGS += -DPS2_TELA16
else ifneq ($(TELA),32)
$(error TELA=$(TELA): use 32 ou 16)
endif
# o fim de cada quadro (quadro.c) e, com a VU1, o quadro em paralelo (DT-303): o EE monta o quadro seguinte enquanto o
# DMA, a VU1 e o GS desenham este. SOBREPOR=nao (o padrão: o laço em série) ou sim (só com DESENHO=vu1). O padrão é nao
# porque o Play! do gate desenha dentro do próprio envio (sem o paralelo, nada a ganhar; com ele, 2 quadros de 33 ms no
# percurso do Farol, 21/10): o ganho só se mede no console (DT-94). O
# quadro.h entra em todo arquivo (-include): com o PS2_SOBREPOR, os envios de DMA, as esperas do GS, o free e o realloc
# terminam antes o quadro em voo
EE_OBJS += build/quadro.o
# o bloco MV (28/11): o veículo (veiculo.c, só a lógica)
EE_OBJS += build/veiculo.o build/transito.o build/script_mundo.o
EE_CFLAGS += -include quadro.h
SOBREPOR ?= nao
ifeq ($(DESENHO),vu1)
EE_OBJS += build/vu1.o build/vu1_mc.o
EE_CFLAGS += -DPS2_DESENHO_VU1
EE_LIBS += -lpacket2
ifeq ($(SOBREPOR),sim)
EE_CFLAGS += -DPS2_SOBREPOR
else ifneq ($(SOBREPOR),nao)
$(error SOBREPOR=$(SOBREPOR): use sim ou nao)
endif
else ifeq ($(DESENHO),ps2gl)
# o ps2gl e o ps2stuff (ps2sdk-ports, LGPL-2.1; C++): o mundo_gl.cpp desenha por eles
# no disco não: o ELF do disco junta tudo num arquivo só, e a LGPL pede que quem tem o jogo possa trocar a biblioteca
ifeq ($(PS2_ASSETS_DISCO),1)
$(error DESENHO=ps2gl não vai para o disco: o ps2gl e o ps2stuff são LGPL-2.1; use DESENHO=vu1 ou ee)
endif
EE_OBJS += build/mundo_gl.o
EE_CFLAGS += -DPS2_DESENHO_PS2GL
EE_CXXFLAGS += -DPS2_DESENHO_PS2GL -Isrc -fno-exceptions -fno-rtti
EE_LIBS := -lps2gl -lps2stuff $(EE_LIBS) -lstdc++
else ifneq ($(DESENHO),ee)
$(error DESENHO=$(DESENHO): use vu1, ee ou ps2gl)
endif
# o port do Lua foi compilado com LUA_USE_PS2 (inteiros e floats de 32 bits): o jogo tem de ver os mesmos tipos
EE_CFLAGS += -DLUA_USE_PS2
EE_INCS += -I$(PS2SDK)/ports/include
EE_LDFLAGS += -L$(PS2SDK)/ports/lib
# o ODE (a física de corpos, TJ5a; BSD; C++): instalado pelo tools/ps2_setup/ode.sh
EE_LIBS += -lode -lstdc++
# o multitap (item 55, E3; lutador.h): MULTITAP=sim troca o libpad (o rom0:PADMAN) pelo libpadx e o libmtap (os módulos
# XSIO2MAN, XMTAPMAN e XPADMAN da ROM ou, sem eles, os sio2man, mtapman e padman do ps2sdk dentro do ELF): até 4 controles
# na porta 1. O "multitap": true do ps2projeto.json
MULTITAP ?= nao
ifeq ($(MULTITAP),sim)
EE_CFLAGS += -DPS2_MULTITAP
EE_LIBS := $(patsubst -lpad,-lpadx -lmtap,$(EE_LIBS))
EE_OBJS += build/sio2man_irx.o build/mtapman_irx.o build/padman_irx.o
endif

# DEPURAR=1: o build de depuração com o ps2gdb (o stub do GDB, tools/ps2_setup/ps2gdb.sh; PS2GDB = a pasta dele): o
# jogo espera o GDB do PC na porta 12 logo depois do boot, o ELF fica com os símbolos e o ps2ips.irx vai para o build/
# (o stub o carrega do host: do ps2client). A licença do ps2gdb é só não comercial: nunca no disco nem num jogo
# distribuído (o ps1cli ps2 iso recusa).
DEPURAR ?= 0
ifeq ($(DEPURAR),1)
ifeq ($(PS2GDB),)
$(error DEPURAR=1 precisa de PS2GDB=<a pasta tools/ps2/ps2gdb> (sh tools/ps2_setup/ps2gdb.sh))
endif
ifeq ($(PS2_ASSETS_DISCO),1)
$(error DEPURAR=1 não vai para o disco: o ps2gdb tem licença não comercial)
endif
EE_CFLAGS += -DPS2_DEPURAR -g
EE_LIBS += -lps2gdbStub -lps2ips
EE_LDFLAGS += -L$(PS2GDB)/lib

all: build $(EE_BIN)
	cp -f $(PS2GDB)/ps2ips.irx build/
else
all: build $(EE_BIN)
	cp -f $(EE_BIN) build/jogo_simbolos.elf
	$(EE_STRIP) --strip-all $(EE_BIN)
endif
# (o build/jogo_simbolos.elf é a cópia com os nomes, antes do strip: o 🐞 Depurador do EE do Studio acha as variáveis por
# ele; o disco leva só o jogo.elf)

build:
	mkdir -p build

build/%.o: src/%.c
	$(EE_CC) $(EE_CFLAGS) $(EE_INCS) -c $< -o $@

build/%.o: src/%.cpp
	$(EE_CXX) $(EE_CXXFLAGS) $(EE_INCS) -c $< -o $@

# o clipe de teste do VIDEOTEST (Theora, gerado pelo ffmpeg a partir de cores sólidas) dentro do ELF
build/video_teste.c: teste/video_teste.ogv | build
	$(PS2SDK)/bin/bin2c $< $@ video_teste

build/video_teste.o: build/video_teste.c
	$(EE_CC) $(EE_CFLAGS) -Wno-unused $(EE_INCS) -c $< -o $@

# o clipe de teste do MPEGTEST (MPEG-2 de 1 s, cor sólida, gerado pelo ffmpeg)
build/mpeg_teste.c: teste/video_teste.m2v | build
	$(PS2SDK)/bin/bin2c $< $@ mpeg_teste

build/mpeg_grande.c: teste/video_grande.m2v | build
	$(PS2SDK)/bin/bin2c $< $@ mpeg_grande

# as imagens de teste do IMAGEMTEST (quadros MPEG-2 de 640x448 e 128x128 com 4 cores, gerados pelo ffmpeg)
build/imagem_tela.c: teste/imagem_tela.m2v | build
	$(PS2SDK)/bin/bin2c $< $@ imagem_tela

build/imagem_textura.c: teste/imagem_textura.m2v | build
	$(PS2SDK)/bin/bin2c $< $@ imagem_textura

build/imagem_tela.o: build/imagem_tela.c
	$(EE_CC) $(EE_CFLAGS) -Wno-unused $(EE_INCS) -c $< -o $@

build/imagem_textura.o: build/imagem_textura.c
	$(EE_CC) $(EE_CFLAGS) -Wno-unused $(EE_INCS) -c $< -o $@

build/mpeg_teste.o: build/mpeg_teste.c
	$(EE_CC) $(EE_CFLAGS) -Wno-unused $(EE_INCS) -c $< -o $@

build/mpeg_grande.o: build/mpeg_grande.c
	$(EE_CC) $(EE_CFLAGS) -Wno-unused $(EE_INCS) -c $< -o $@

# o libmpeg (cópia do ps2sdk, AFL-2.0): o código de outro projeto compila com os avisos dele
build/libmpeg.o: src/libmpeg/libmpeg.c | build
	$(EE_CC) $(EE_CFLAGS) -Wno-error -w -Isrc/libmpeg $(EE_INCS) -c $< -o $@

build/libmpeg_core.o: src/libmpeg/libmpeg_core.c | build
	$(EE_CC) $(EE_CFLAGS) -Wno-error -w -Isrc/libmpeg $(EE_INCS) -c $< -o $@

build/libmpeg_op.o: src/libmpeg/libmpeg_op.s | build
	$(EE_CC) $(EE_CFLAGS) -Isrc/libmpeg $(EE_INCS) -c $< -o $@

# o microprograma da VU1, montado pelo dvp-as do ps2dev
build/vu1_mc.o: src/vu1.vsm | build
	$(PS2DEV)/dvp/bin/dvp-as $< -o $@

# os módulos do IOP (o som: libsd.irx e audsrv.irx; o USB: usbd.irx, ps2kbd.irx e ps2mouse.irx, do ps2sdk) vão dentro do
# ELF: o jogo não depende da ROM nem de arquivo de fora
build/%_irx.c: $(PS2SDK)/iop/irx/%.irx | build
	$(PS2SDK)/bin/bin2c $< $@ $*_irx

# as raízes de confiança do HTTPS (o pacote da Mozilla pelo certifi; o bin2c não põe o zero no fim: o https.c sabe)
build/raizes_pem.c: src/raizes_mozilla.pem | build
	$(PS2SDK)/bin/bin2c $< $@ raizes_pem

build/raizes_pem.o: build/raizes_pem.c
	$(EE_CC) $(EE_CFLAGS) -Wno-unused $(EE_INCS) -c $< -o $@

# (o ps2ip-nm.irx tem o "-" no nome, que não vale num nome de C)
build/ps2ipnm_irx.c: $(PS2SDK)/iop/irx/ps2ip-nm.irx | build
	$(PS2SDK)/bin/bin2c $< $@ ps2ipnm_irx

build/%_irx.o: build/%_irx.c
	$(EE_CC) $(EE_CFLAGS) -Wno-unused $(EE_INCS) -c $< -o $@

clean:
	rm -rf build

include $(PS2SDK)/samples/Makefile.pref
ifeq ($(DESENHO),ps2gl)
include $(PS2SDK)/samples/Makefile.eeglobal_cpp
else
include $(PS2SDK)/samples/Makefile.eeglobal
endif
