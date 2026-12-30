# PS2 ENGINE (modelo 2D, item 51e): compila build/jogo.elf com o ps2dev (ps2sdk, licença AFL-2.0).
# A regra do jogo é a do núcleo 2D (src/nucleo2d.c, a mesma do PS1); o desenho é pelo GS (src/tela2d_ps2.c).
# Precisa de PS2SDK apontando para a pasta ps2sdk do ps2dev (o ps1cli e o verify.py fazem isso; caminhos sem espaço).
EE_BIN = build/jogo.elf
EE_OBJS = build/main2d.o build/tela2d_ps2.o build/nucleo2d.o build/nucleo2d_teste.o build/jogo2d_dados.o build/script2d.o \
          build/script_jogo.o build/arena.o build/fps.o build/controle.o build/texto.o build/fonte_ps2.o build/cartao.o \
          build/icone_ia.o build/libsd_irx.o build/audsrv_irx.o
# DT-451 (03/12/2026): o vídeo da marca da engine na abertura (Theora dentro do ELF, src/video_intro.c gerado pelo ps1cli),
# com os arquivos do vídeo da engine 3D copiados iguais (tela_video, video, som_video, ogg_leitor; o Ps2Engine.Tests confere)
EE_OBJS += build/video2d.o build/tela_video.o build/video.o build/som_video.o build/ogg_leitor.o build/video_intro.o
EE_LIBS = -ldraw -lgraph -lpacket -ldma -lpad -laudsrv -lmc -lpatches -ldebug -llua -ltheoradec -lvorbis -logg -lm
# só float de 32 bits (a FPU do EE não tem double), como a engine 3D
EE_CFLAGS += -Wall -Wextra -Werror -Isrc -fsingle-precision-constant -Wdouble-promotion
# o port do Lua foi compilado com LUA_USE_PS2 (inteiros e floats de 32 bits): o jogo tem de ver os mesmos tipos
EE_CFLAGS += -DLUA_USE_PS2
EE_INCS += -I$(PS2SDK)/ports/include
EE_LDFLAGS += -L$(PS2SDK)/ports/lib
# o FPS no canto da tela (fps.h): nos builds de teste; FPS=nao (a ISO final do jogo) tira da tela
ifneq ($(FPS),nao)
EE_CFLAGS += -DPS2_FPS
endif
# as opções da engine 3D que o ps1cli passa a todo projeto de PS2 (o 2D não usa: desenha pelo GS, sem VU1 nem zbuffer)
DESENHO ?= ee
TELA ?= 32

all: build $(EE_BIN)
	$(EE_STRIP) --strip-all $(EE_BIN)

build:
	mkdir -p build

build/%.o: src/%.c
	$(EE_CC) $(EE_CFLAGS) $(EE_INCS) -c $< -o $@

# os arquivos do vídeo vindos da engine 3D chamam o Quadro_Esperar do quadro.h de lá: o do 2D é vazio
build/tela_video.o build/video.o build/som_video.o build/ogg_leitor.o: EE_CFLAGS += -include quadro.h

# os módulos do som (libsd.irx e audsrv.irx do ps2sdk) vão dentro do ELF
build/%_irx.c: $(PS2SDK)/iop/irx/%.irx | build
	$(PS2SDK)/bin/bin2c $< $@ $*_irx

build/%_irx.o: build/%_irx.c
	$(EE_CC) $(EE_CFLAGS) -Wno-unused $(EE_INCS) -c $< -o $@

clean:
	rm -rf build

include $(PS2SDK)/samples/Makefile.pref
include $(PS2SDK)/samples/Makefile.eeglobal
