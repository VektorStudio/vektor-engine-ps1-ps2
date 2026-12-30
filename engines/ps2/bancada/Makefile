# A BANCADA DE DIAGNÓSTICO DO PS2 (P77): compila build/BANCADA.ELF com o ps2dev (ps2sdk, AFL-2.0), à parte do jogo.
# A fonte é própria (src/fonte_bancada.c: PT Sans Bold 14, OFL, gerada pelo Ps2Projeto.GerarFonte do Studio a partir de
# tools/fonts/ptsans; proporcional, cabe a linha inteira na tela de 640 e ocupa 16 KB de VRAM, metade da Press Start).
# Reaproveita da engine (engines/ps2/modelo3d/src, sem cópia): o texto (texto.c), o DualShock 2
# (controle.c), o leitor da VRAM (gs_leitor.c), o pendrive pela pilha USB da engine (disco.c, usb.c), o fim do quadro
# (quadro.c) e o ícone 3D do cartão (icone_ia.c). O motor de laudo e a base vêm do P75 (src/bancada_laudo.c e
# src/bancada_base_dados.c, gerada por tools/bancada/gerar_base.py).
# Precisa de PS2SDK apontando para a pasta ps2sdk do ps2dev (o verify.py faz isso).
#   make                  o ELF para o console (a aba Apps do OPL, o LaunchELF, o disco da suíte)
#   make BANCADA_TESTE=1  o roteiro do gate (aperta os botões sozinho)
ENGINE = ../modelo3d/src
EE_BIN = build/BANCADA.ELF
EE_OBJS = build/bancada.o build/bancada_console.o build/sondas.o build/sondas_geral.o build/bancada_relatorio.o build/bancada_laudo.o build/bancada_base_dados.o \
          build/ps2dev9_irx.o build/leitor_iop_irx.o build/som_iop_irx.o build/libsd_irx.o build/audsrv_irx.o build/netman_irx.o build/smap_irx.o build/rmman2_irx.o \
          build/texto.o build/fonte_bancada.o build/controle.o build/gs_leitor.o build/disco.o build/usb.o build/quadro.o build/icone_ia.o \
          build/usbd_irx.o build/ps2kbd_irx.o build/ps2mouse_irx.o build/bdm_irx.o build/bdmfs_fatfs_irx.o build/usbmass_bd_irx.o
EE_LIBS = -laudsrv -lnetman -lrm -lelf-loader -ldraw -lgraph -lmath3d -lpacket -ldma -lpad -lmc -lcdvd -lpatches -lkbd -lmouse -ldebug -lm
# só float de 32 bits, como a engine (o documento mestre, 2.1); o disco.c com a pilha USB de armazenamento
EE_CFLAGS += -Wall -Wextra -Werror -Isrc -I$(ENGINE) -fsingle-precision-constant -Wdouble-promotion -include quadro.h -DPS2_ASSETS_DISCO
# BM6 (28/11): cada .o depende dos .h que ele inclui (o build/*.d do -MMD), para o build à mão depois de mudar um cabeçalho
EE_CFLAGS += -MMD -MP
ifeq ($(BANCADA_TESTE),1)
EE_CFLAGS += -DBANCADA_TESTE
endif

all: build $(EE_BIN)
	cp -f $(EE_BIN) build/BANCADA_simbolos.elf
	$(EE_STRIP) --strip-all $(EE_BIN)

build:
	mkdir -p build

build/%.o: src/%.c | build
	$(EE_CC) $(EE_CFLAGS) $(EE_INCS) -c $< -o $@

build/%.o: $(ENGINE)/%.c | build
	$(EE_CC) $(EE_CFLAGS) $(EE_INCS) -c $< -o $@

build/%_irx.c: $(PS2SDK)/iop/irx/%.irx | build
	$(PS2SDK)/bin/bin2c $< $@ $*_irx

# o módulo próprio do IOP (BC6: o leitor medido no IOP), compilado em iop/ e embutido como os do ps2sdk
iop/build/leitor_iop.irx: iop/leitor_iop.c iop/imports.lst iop/irx_imports.h src/leitor_iop.h
	$(MAKE) -C iop

build/leitor_iop_irx.c: iop/build/leitor_iop.irx | build
	$(PS2SDK)/bin/bin2c $< $@ leitor_iop_irx

# BC17: o teste da memória de som (som_iop.irx, sobre o libsd.irx do ps2sdk); o tom guiado pelo audsrv.irx do ps2sdk
iop_som/build/som_iop.irx: iop_som/som_iop.c iop_som/imports.lst iop_som/irx_imports.h src/som_iop.h
	$(MAKE) -C iop_som

build/som_iop_irx.c: iop_som/build/som_iop.irx | build
	$(PS2SDK)/bin/bin2c $< $@ som_iop_irx

build/%_irx.o: build/%_irx.c
	$(EE_CC) $(EE_CFLAGS) -Wno-unused $(EE_INCS) -c $< -o $@

clean:
	rm -rf build iop/build iop_som/build

include $(PS2SDK)/samples/Makefile.pref
-include $(wildcard build/*.d)
include $(PS2SDK)/samples/Makefile.eeglobal
