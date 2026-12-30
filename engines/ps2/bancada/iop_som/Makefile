# O módulo do IOP do teste de som da bancada (BC17): build/som_iop.irx. O Makefile da bancada chama este e embute o .irx
# no BANCADA.ELF (bin2c). O último passo (o iopfixup) é chamado pelo caminho do PS2SDK: o PATH do gate não tem ps2sdk/bin.
IOP_BIN = build/som.irx
IOP_OBJS = som_iop.o imports.o
IOP_OBJS_DIR = build/
IOP_SRC_DIR = ./
IOP_INC_DIR = ../src/
IOP_WARNFLAGS = -Wall -Wextra -Werror
IOP_DBGINFOFLAGS =

all: build/som_iop.irx

build/som_iop.irx: build/som.notiopmod.stripped.elf
	$(PS2SDK)/bin/iopfixup $(IOP_SRXFIXUP_FLAGS) -o $@ $<

clean:
	rm -rf build

include $(PS2SDK)/samples/Makefile.pref
include $(PS2SDK)/samples/Makefile.iopglobal
