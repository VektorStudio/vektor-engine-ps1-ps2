# O módulo do IOP da bancada (BC6): build/leitor_iop.irx, o leitor medido no IOP. O Makefile da bancada chama este e
# embute o .irx no BANCADA.ELF (bin2c). Precisa de PS2SDK e do compilador do IOP (ps2dev/iop/bin) no PATH.
# O último passo (o iopfixup) é chamado pelo caminho do PS2SDK: o PATH do gate não tem a pasta ps2sdk/bin.
IOP_BIN = build/leitor.irx
IOP_OBJS = leitor_iop.o imports.o
IOP_OBJS_DIR = build/
IOP_SRC_DIR = ./
IOP_INC_DIR = ../src/
IOP_WARNFLAGS = -Wall -Wextra -Werror
IOP_DBGINFOFLAGS =

all: build/leitor_iop.irx

build/leitor_iop.irx: build/leitor.notiopmod.stripped.elf
	$(PS2SDK)/bin/iopfixup $(IOP_SRXFIXUP_FLAGS) -o $@ $<

clean:
	rm -rf build

include $(PS2SDK)/samples/Makefile.pref
include $(PS2SDK)/samples/Makefile.iopglobal
