# A CENTRAL PRDS (ES16, 19/11/2026): a ferramenta de teste e de diagnóstico do PS2 numa ISO aberta pelo OPL.
# Compila build/CENTRAL.ELF com o ps2dev (ps2sdk, AFL-2.0), à parte do jogo e da bancada. A rede é o lwIP no EE
# (-lps2ip, com o netman e o smap.irx), e não a ponte ps2ips do IOP (o defeito dos bytes zerados do ES2).
# Precisa de PS2SDK apontando para a pasta ps2sdk do ps2dev (o verify.py faz isso).
#   make                  o ELF para o console (a ISO pelo ps1cli ps2 iso-elf)
#   make CENTRAL_TESTE=1  o roteiro do gate (aperta os botões sozinho)
#   make ENTREGA=1        a versão de entrega (a regra 27)
EE_BIN = build/CENTRAL.ELF
EE_OBJS = build/central.o build/central_tela.o build/central_rede.o build/central_medidas.o build/central_salto.o build/prds_protocolo.o \
          build/ps2dev9_irx.o build/netman_irx.o build/smap_irx.o \
          build/usbd_irx.o build/bdm_irx.o build/bdmfs_fatfs_irx.o build/usbmass_bd_irx.o
# 20/11: sem o elf-loader do ps2sdk (o código dele mora em 0x84000, a faixa do núcleo do OPL); o salto próprio fica no
# alto da memória (src/central_salto.S)
EE_LIBS = -lnetman -lps2ip -ldraw -lgraph -lpacket -ldma -lpad -lmc -lcdvd -lpatches -ldebug -lm
# só float de 32 bits, como a engine
EE_CFLAGS += -Wall -Wextra -Werror -Isrc -I../include -fsingle-precision-constant -Wno-double-promotion
ifeq ($(CENTRAL_TESTE),1)
EE_CFLAGS += -DCENTRAL_TESTE
endif
ifeq ($(ENTREGA),1)
EE_CFLAGS += -DPS2_ENTREGA
endif

all: build $(EE_BIN)
	cp -f $(EE_BIN) build/CENTRAL_simbolos.elf
	$(EE_STRIP) --strip-all $(EE_BIN)

build:
	mkdir -p build

build/%.o: src/%.c | build
	$(EE_CC) $(EE_CFLAGS) $(EE_INCS) -c $< -o $@

# PRDS5: o protocolo v1, o mesmo código do PC (engines/ps2/prds/include)
build/%.o: ../include/%.c | build
	$(EE_CC) $(EE_CFLAGS) $(EE_INCS) -c $< -o $@

build/%.o: src/%.S | build
	$(EE_CC) $(EE_INCS) -c $< -o $@

build/%_irx.c:$(PS2SDK)/iop/irx/%.irx | build
	$(PS2SDK)/bin/bin2c $< $@ $*_irx

build/%_irx.o: build/%_irx.c
	$(EE_CC) $(EE_CFLAGS) -Wno-unused $(EE_INCS) -c $< -o $@

clean:
	rm -rf build

include $(PS2SDK)/samples/Makefile.pref
include $(PS2SDK)/samples/Makefile.eeglobal
