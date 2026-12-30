# Compila o SDK binário da Vektor Engine Lite para PS2 (EE por variante, IOP IRX separados e microprograma VU1).
# Deve ser invocado com ROOT, PS2DEV e PS2SDK sem espaços (caminhos curtos 8.3 no Windows).
.DEFAULT_GOAL := all
LITE_PS2_MK := $(lastword $(MAKEFILE_LIST))

ROOT ?= ../../..
ENGINE_DIR := $(ROOT)/engines/ps2/modelo3d
ENGINE_SRC := $(ENGINE_DIR)/src
ENGINE_TESTE := $(ENGINE_DIR)/teste
OUT_DIR ?= $(ROOT)/VektorEngineLite/PS2
BUILD_BASE ?= <TEMP_DIR>/vektor_lite_ps2_sdk
PYTHON ?= python

ENGINE_VERSAO := 1.0
GIT_REV := $(shell git -C "$(ROOT)" describe --always --dirty 2>/dev/null)
GIT_DATE := $(shell git -C "$(ROOT)" log -1 --format=%cs 2>/dev/null)
JOGO_VERSAO_TXT := $(strip E$(ENGINE_VERSAO) $(if $(GIT_REV),$(GIT_REV),lite) $(GIT_DATE))

EE_GEN_C := main mapa mundo som cartao texto disco jogador personagem musica musica_combate \
	rede_pacote rede lobby online recorte pacote script arena usb terreno doutor luz faixa \
	particulas sprite3d camada2d inventario spawn luz_assada luz_viva ator cinematica ambiente \
	fita musica_audio sombra decal lanterna rosto clima telafx diario idioma sustos caderno \
	combate hudvida pilha impactos fisica fonemas savever pausa som3d creditos reverb voz simd \
	persia_carga lod octree lz4 estresse crash crash_fonte controle agua mar ik ik_rampa fantasma \
	pedacos enigma ragdoll filme_mat filme3d efeitos reflexo inspetor anel fluxo marcas sala \
	camera fundo ceu campo entidade dialogo rw rw_nativo_teste rw_txdps2 rw_txdps2_teste \
	orwf_core orwf_clump orwf_world orwf_txd orwf_anim fps pose_ao_vivo gs_leitor ogg_leitor \
	video som_video boca ritmo lutador luta_rede script_luta dados depurar captura detalhe \
	malloc_conta mpeg imagem abertura demo contadores multidao https enet_jogo relatorio vigia \
	telemetria prds_agente quadro veiculo transito script_mundo tela_video \
	tentaculo_ps2 arsenal_rpg_ps2 fisica_mundo_ps2 realismo_ps2 blinn_bump_ps2 \
	streaming_vchk anim_q15 obb_ps2 vert_compacto ps2_hw_opt

IOP_BASE_NAMES := libsd audsrv ps2snd usbd ps2kbd ps2mouse
IOP_DISCO_NAMES := bdm bdmfs_fatfs usbmass_bd iomanX fileXio
IOP_REDE_NAMES := ps2dev9 netman smap ps2ipnm ps2ips
IOP_MTAP_NAMES := sio2man mtapman padman

EE_LIB_DIR := $(OUT_DIR)/lib/ee
IOP_LIB_DIR := $(OUT_DIR)/lib/iop
VU1_LIB_DIR := $(OUT_DIR)/lib/vu1
INC_OUT_DIR := $(OUT_DIR)/include
TPL_OUT_DIR := $(OUT_DIR)/templates

# Matriz de variantes EE (id: desenho_tela_menu_rede_modo)
VARIANTES := \
	vu1_t32_dev \
	vu1_t32_disco \
	vu1_t32_menu_dev \
	vu1_t32_menu_disco \
	vu1_t16_dev \
	vu1_t16_disco \
	vu1_t16_menu_dev \
	vu1_t16_menu_disco \
	ee_t32_dev \
	ee_t32_disco \
	vu1_t32_rede_dev \
	vu1_t32_rede_disco

# Quando invocado com VARIANTE=<id>, compila aquela variante específica
ifdef VARIANTE

V_BUILD := $(BUILD_BASE)/ee_$(VARIANTE)
EE_AR_OUT := $(EE_LIB_DIR)/libvektor_ps2_$(VARIANTE).a

DESENHO := $(if $(findstring ee_,$(VARIANTE)),ee,vu1)
TELA := $(if $(findstring _t16_,$(VARIANTE)),16,32)
DISCO := $(if $(findstring _disco,$(VARIANTE)),1,0)
MENU := $(if $(findstring _menu_,$(VARIANTE)),sim,nao)
REDE := $(if $(findstring _rede_,$(VARIANTE)),sim,nao)
ENTREGA := $(DISCO)
FPS := $(if $(filter 1,$(DISCO)),nao,sim)

EE_CFLAGS := -Wall -Wextra -Werror -I$(ENGINE_SRC) -fsingle-precision-constant -Wdouble-promotion \
	-ffunction-sections -fdata-sections -fmacro-prefix-map=$(ENGINE_SRC)/= \
	-DJOGO_VERSAO='"$(JOGO_VERSAO_TXT)"' -DLUA_USE_PS2 -DPS2_DEMO_SEGUNDOS=0 -include quadro.h
EE_INCS := -I$(PS2SDK)/ports/include

ifeq ($(DESENHO),vu1)
EE_CFLAGS += -DPS2_DESENHO_VU1
EE_GEN_C += vu1
endif
ifeq ($(TELA),16)
EE_CFLAGS += -DPS2_TELA16
endif
ifeq ($(DISCO),1)
EE_CFLAGS += -DPS2_ASSETS_DISCO
EE_GEN_C += leitura
endif
ifeq ($(ENTREGA),1)
EE_CFLAGS += -DPS2_ENTREGA -Wno-unused-function -Wno-unused-variable -Wno-unused-but-set-variable
endif
ifeq ($(FPS),sim)
EE_CFLAGS += -DPS2_FPS
endif
ifeq ($(MENU),sim)
EE_CFLAGS += -DPS2_MENU
endif
ifeq ($(REDE),sim)
EE_CFLAGS += -DPS2_REDE
endif

V_OBJS := $(EE_GEN_C:%=$(V_BUILD)/%.o) \
	$(V_BUILD)/libmpeg.o $(V_BUILD)/libmpeg_core.o $(V_BUILD)/libmpeg_op.o \
	$(V_BUILD)/video_teste.o $(V_BUILD)/mpeg_teste.o $(V_BUILD)/mpeg_grande.o \
	$(V_BUILD)/imagem_tela.o $(V_BUILD)/imagem_textura.o

.PHONY: build_variante
build_variante: $(EE_AR_OUT)

$(V_BUILD):
	mkdir -p "$(V_BUILD)"

$(V_BUILD)/%.o: $(ENGINE_SRC)/%.c | $(V_BUILD)
	$(EE_CC) $(EE_CFLAGS) $(EE_INCS) -c $< -o $@

$(V_BUILD)/libmpeg.o: $(ENGINE_SRC)/libmpeg/libmpeg.c | $(V_BUILD)
	$(EE_CC) $(EE_CFLAGS) -Wno-error -w -I$(ENGINE_SRC)/libmpeg $(EE_INCS) -c $< -o $@

$(V_BUILD)/libmpeg_core.o: $(ENGINE_SRC)/libmpeg/libmpeg_core.c | $(V_BUILD)
	$(EE_CC) $(EE_CFLAGS) -Wno-error -w -I$(ENGINE_SRC)/libmpeg $(EE_INCS) -c $< -o $@

$(V_BUILD)/libmpeg_op.o: $(ENGINE_SRC)/libmpeg/libmpeg_op.s | $(V_BUILD)
	$(EE_CC) $(EE_CFLAGS) -I$(ENGINE_SRC)/libmpeg $(EE_INCS) -c $< -o $@

$(V_BUILD)/video_teste.c: $(ENGINE_TESTE)/video_teste.ogv | $(V_BUILD)
	$(PS2SDK)/bin/bin2c $< $@ video_teste

$(V_BUILD)/mpeg_teste.c: $(ENGINE_TESTE)/video_teste.m2v | $(V_BUILD)
	$(PS2SDK)/bin/bin2c $< $@ mpeg_teste

$(V_BUILD)/mpeg_grande.c: $(ENGINE_TESTE)/video_grande.m2v | $(V_BUILD)
	$(PS2SDK)/bin/bin2c $< $@ mpeg_grande

$(V_BUILD)/imagem_tela.c: $(ENGINE_TESTE)/imagem_tela.m2v | $(V_BUILD)
	$(PS2SDK)/bin/bin2c $< $@ imagem_tela

$(V_BUILD)/imagem_textura.c: $(ENGINE_TESTE)/imagem_textura.m2v | $(V_BUILD)
	$(PS2SDK)/bin/bin2c $< $@ imagem_textura

$(V_BUILD)/video_teste.o: $(V_BUILD)/video_teste.c
	$(EE_CC) $(EE_CFLAGS) -Wno-unused $(EE_INCS) -c $< -o $@

$(V_BUILD)/mpeg_teste.o: $(V_BUILD)/mpeg_teste.c
	$(EE_CC) $(EE_CFLAGS) -Wno-unused $(EE_INCS) -c $< -o $@

$(V_BUILD)/mpeg_grande.o: $(V_BUILD)/mpeg_grande.c
	$(EE_CC) $(EE_CFLAGS) -Wno-unused $(EE_INCS) -c $< -o $@

$(V_BUILD)/imagem_tela.o: $(V_BUILD)/imagem_tela.c
	$(EE_CC) $(EE_CFLAGS) -Wno-unused $(EE_INCS) -c $< -o $@

$(V_BUILD)/imagem_textura.o: $(V_BUILD)/imagem_textura.c
	$(EE_CC) $(EE_CFLAGS) -Wno-unused $(EE_INCS) -c $< -o $@

$(EE_AR_OUT): $(V_OBJS)
	mkdir -p "$(EE_LIB_DIR)"
	rm -f $@
	$(EE_AR) rcs $@ $^

include $(PS2SDK)/samples/Makefile.pref
include $(PS2SDK)/samples/Makefile.eeglobal

else
# Modo principal: gera VU1, IOP, headers, linkfile, todas as variantes EE e variantes.json

IOP_BUILD := $(BUILD_BASE)/iop
IRX_CFLAGS := -Wall -Wextra -Wno-unused -ffunction-sections -fdata-sections

.PHONY: all vu1 iop headers variantes manifesto clean
all: vu1 iop headers variantes manifesto

vu1: $(VU1_LIB_DIR)/vu1_mc.o

$(VU1_LIB_DIR)/vu1_mc.o: $(ENGINE_SRC)/vu1.vsm
	mkdir -p "$(VU1_LIB_DIR)"
	$(PS2DEV)/dvp/bin/dvp-as $< -o $@

$(IOP_BUILD):
	mkdir -p "$(IOP_BUILD)"

$(IOP_BUILD)/%_irx.c: $(PS2SDK)/iop/irx/%.irx | $(IOP_BUILD)
	$(PS2SDK)/bin/bin2c $< $@ $*_irx

$(IOP_BUILD)/ps2ipnm_irx.c: $(PS2SDK)/iop/irx/ps2ip-nm.irx | $(IOP_BUILD)
	$(PS2SDK)/bin/bin2c $< $@ ps2ipnm_irx

$(IOP_BUILD)/%_irx.o: $(IOP_BUILD)/%_irx.c
	$(EE_CC) $(IRX_CFLAGS) -c $< -o $@

$(IOP_LIB_DIR)/libvektor_ps2_iop_base.a: $(IOP_BASE_NAMES:%=$(IOP_BUILD)/%_irx.o)
	mkdir -p "$(IOP_LIB_DIR)"
	rm -f $@
	$(EE_AR) rcs $@ $^

$(IOP_LIB_DIR)/libvektor_ps2_iop_disco.a: $(IOP_DISCO_NAMES:%=$(IOP_BUILD)/%_irx.o)
	mkdir -p "$(IOP_LIB_DIR)"
	rm -f $@
	$(EE_AR) rcs $@ $^

$(IOP_LIB_DIR)/libvektor_ps2_iop_rede.a: $(IOP_REDE_NAMES:%=$(IOP_BUILD)/%_irx.o)
	mkdir -p "$(IOP_LIB_DIR)"
	rm -f $@
	$(EE_AR) rcs $@ $^

$(IOP_LIB_DIR)/libvektor_ps2_iop_mtap.a: $(IOP_MTAP_NAMES:%=$(IOP_BUILD)/%_irx.o)
	mkdir -p "$(IOP_LIB_DIR)"
	rm -f $@
	$(EE_AR) rcs $@ $^

iop: $(IOP_LIB_DIR)/libvektor_ps2_iop_base.a \
     $(IOP_LIB_DIR)/libvektor_ps2_iop_disco.a \
     $(IOP_LIB_DIR)/libvektor_ps2_iop_rede.a \
     $(IOP_LIB_DIR)/libvektor_ps2_iop_mtap.a

headers:
	mkdir -p "$(INC_OUT_DIR)" "$(TPL_OUT_DIR)/starter"
	cp -f $(ENGINE_SRC)/*.h "$(INC_OUT_DIR)/"
	cp -f $(ENGINE_DIR)/linkfile "$(TPL_OUT_DIR)/starter/linkfile"

variantes:
	@for v in $(VARIANTES); do \
		echo "=== Compilando variante PS2 Lite: $$v ==="; \
		$(MAKE) --no-print-directory -j4 -f "$(LITE_PS2_MK)" VARIANTE=$$v ROOT="$(ROOT)" PS2DEV="$(PS2DEV)" PS2SDK="$(PS2SDK)" OUT_DIR="$(OUT_DIR)" BUILD_BASE="$(BUILD_BASE)" build_variante || exit 1; \
	done

manifesto:
	$(PYTHON) "$(ROOT)/tools/lite/ps2/gerar_manifesto.py" --lite-ps2 "$(OUT_DIR)" --engine-versao "$(ENGINE_VERSAO)"

clean:
	rm -rf "$(BUILD_BASE)"

include $(PS2SDK)/samples/Makefile.pref
include $(PS2SDK)/samples/Makefile.eeglobal

endif
