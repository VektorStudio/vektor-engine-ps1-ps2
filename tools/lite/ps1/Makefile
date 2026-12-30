# Monta bibliotecas binárias PS1 para a Lite sem alterar o Makefile normal do jogo.
# Execute pelo projeto: make -f ../../tools/lite/ps1/Makefile FINAL=1
.DEFAULT_GOAL := lite_engine

LITE_MAKEFILE := $(abspath $(lastword $(MAKEFILE_LIST)))
ROOT := $(abspath $(dir $(LITE_MAKEFILE))/../../..)

LITE_VARIANT ?= $(if $(filter 1,$(FINAL)),final,dev)
ifeq ($(LITE_VARIANT),final)
FINAL := 1
else ifeq ($(LITE_VARIANT),diario)
DIARIO := 1
else ifeq ($(LITE_VARIANT),vivo)
EXTRA_CFLAGS += -DPS1_HOTRELOAD
else ifeq ($(LITE_VARIANT),gravar)
EXTRA_CFLAGS += -DPS1_HOTRELOAD -DPS1_RECORD
else ifeq ($(LITE_VARIANT),repetir)
EXTRA_CFLAGS += -DPS1_HOTRELOAD -DPS1_REPLAY
else ifeq ($(LITE_VARIANT),dev_demo)
EXTRA_CFLAGS += -DPS1_DEMO
else ifeq ($(LITE_VARIANT),final_demo)
FINAL := 1
EXTRA_CFLAGS += -DPS1_DEMO
else ifeq ($(LITE_VARIANT),diario_demo)
DIARIO := 1
EXTRA_CFLAGS += -DPS1_DEMO
else ifeq ($(LITE_VARIANT),vivo_demo)
EXTRA_CFLAGS += -DPS1_HOTRELOAD -DPS1_DEMO
else ifneq ($(filter $(LITE_VARIANT),dev final),$(LITE_VARIANT))
$(error LITE_VARIANT inválida: $(LITE_VARIANT))
endif

# Reaproveita a lista canônica de módulos e as flags de silício do Makefile do projeto.
include $(ROOT)/projects/MeuJogoPS1/Makefile

TOOLCHAIN := $(ROOT)/tools/toolchains/ps1/bin
override CC := "$(TOOLCHAIN)/mipsel-none-elf-gcc.exe"
override AR := "$(TOOLCHAIN)/mipsel-none-elf-ar.exe"
LITE_BUILD_DIR ?= <TEMP_DIR>/vektor_lite_ps1/$(LITE_VARIANT)
LITE_LIB_DIR ?= $(ROOT)/VektorEngineLite/PS1/lib
ifeq ($(LITE_VARIANT),dev)
LITE_LIB_NAME := libvektor_ps1.a
else ifeq ($(LITE_VARIANT),final)
LITE_LIB_NAME := libvektor_ps1_final.a
else
LITE_LIB_NAME := libvektor_ps1_$(LITE_VARIANT).a
endif

LITE_ENGINE_OBJS := $(ENGINE_C:%=$(LITE_BUILD_DIR)/engine_%.o)
LITE_SDK_C_OBJS := $(SDK_CSRCS:%.c=$(LITE_BUILD_DIR)/sdk_%.o)
LITE_SDK_AS_OBJS := $(SDK_ASRCS:%.s=$(LITE_BUILD_DIR)/sdk_%.o)
LITE_ARCHIVE_OBJS := $(LITE_ENGINE_OBJS) $(LITE_SDK_C_OBJS) $(LITE_SDK_AS_OBJS)
LITE_COLD_OBJS := $(patsubst build/%.o,$(LITE_BUILD_DIR)/engine_%.o,$(COLD_OBJS))
$(LITE_COLD_OBJS): COMPILE_CFLAGS += -Os
LITE_LIB := $(LITE_LIB_DIR)/$(LITE_LIB_NAME)

.PHONY: lite_engine
lite_engine: $(LITE_LIB)

$(LITE_BUILD_DIR)/engine_%.o: $(ENGINE_DIR)/src/%.c
	@mkdir -p "$(LITE_BUILD_DIR)"
	$(CC) $(COMPILE_CFLAGS) -fmacro-prefix-map=$(ENGINE_DIR)/= $(INCLUDES) -c $< -o $@

$(LITE_BUILD_DIR)/sdk_%.o: $(SDK_DIR)/src/%.c
	@mkdir -p "$(LITE_BUILD_DIR)"
	$(CC) $(COMPILE_CFLAGS) $(INCLUDES) -c $< -o $@

$(LITE_BUILD_DIR)/sdk_%.o: $(SDK_DIR)/src/%.s
	@mkdir -p "$(LITE_BUILD_DIR)"
	$(CC) $(COMPILE_CFLAGS) $(INCLUDES) -c $< -o $@

$(LITE_LIB): $(LITE_ARCHIVE_OBJS)
	@mkdir -p "$(LITE_LIB_DIR)"
	$(AR) rcs $@ $^
