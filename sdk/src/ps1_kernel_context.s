# ==============================================================================
# PS1 ENGINE - MIPS R3000A KERNEL CONTEXT & LOW-LEVEL DISPATCH
# ==============================================================================
# Implementação em Assembly MIPS das rotinas canónicas de troca de contexto (TCB),
# seções críticas de software e flush seguro de I-Cache (LIBREF46 pág. 1-28).
# ==============================================================================

.set noreorder

## -----------------------------------------------------------------------------
## ChangeTh: Troca de Contexto Cooperativa entre Tarefas (TCBs)
## Entrada: $a0 = novo thread_id (0..7)
## -----------------------------------------------------------------------------
.section .text.Ps1Kernel_ContextSwitch, "ax", @progbits
.global Ps1Kernel_ContextSwitch
.type Ps1Kernel_ContextSwitch, @function

Ps1Kernel_ContextSwitch:
	# $a0: ponteiro para TCB atual (origem onde salvar)
	# $a1: ponteiro para nova TCB (destino de onde restaurar)
	beqz  $a0, .L_skip_save
	nop

	# Salva registradores callee-saved e frame da tarefa atual
	sw    $s0, 64($a0)   # reg[16]
	sw    $s1, 68($a0)   # reg[17]
	sw    $s2, 72($a0)   # reg[18]
	sw    $s3, 76($a0)   # reg[19]
	sw    $s4, 80($a0)   # reg[20]
	sw    $s5, 84($a0)   # reg[21]
	sw    $s6, 88($a0)   # reg[22]
	sw    $s7, 92($a0)   # reg[23]
	sw    $gp, 112($a0)  # reg[28]
	sw    $sp, 116($a0)  # reg[29]
	sw    $fp, 120($a0)  # reg[30]
	sw    $ra, 124($a0)  # reg[31]

	mfhi  $t0
	mflo  $t1
	sw    $t0, 128($a0)  # reg[32]: HI
	sw    $t1, 132($a0)  # reg[33]: LO

.L_skip_save:
	beqz  $a1, .L_switch_done
	nop

	# Restaura registradores da nova tarefa
	lw    $s0, 64($a1)
	lw    $s1, 68($a1)
	lw    $s2, 72($a1)
	lw    $s3, 76($a1)
	lw    $s4, 80($a1)
	lw    $s5, 84($a1)
	lw    $s6, 88($a1)
	lw    $s7, 92($a1)
	lw    $gp, 112($a1)
	lw    $sp, 116($a1)
	lw    $fp, 120($a1)
	lw    $ra, 124($a1)

	lw    $t0, 128($a1)
	lw    $t1, 132($a1)
	mthi  $t0
	mtlo  $t1

.L_switch_done:
	jr    $ra
	nop

## -----------------------------------------------------------------------------
## Ps1Kernel_SafeFlushCache: Flush de I-Cache com Barreira de Segurança de DMA
## Previne o congelamento de barramento (bus hang) alertado na página 1-28.
## Saída: $v0 = 0 (flush feito) ou -1 (um canal não parou dentro do limite; sem flush)
## -----------------------------------------------------------------------------
.section .text.Ps1Kernel_SafeFlushCache, "ax", @progbits
.global Ps1Kernel_SafeFlushCache
.type Ps1Kernel_SafeFlushCache, @function

Ps1Kernel_SafeFlushCache:
	# P19: o "ocupado" de cada canal é o bit 24 do CHCR (0x1F801088 + 0x10*n), n = 0, 1, 2 (MDEC in, MDEC out, GPU).
	# Antes lia os bits 3/7/11 do DPCR, que são de habilitação: o canal 2 fica sempre habilitado e o laço nunca saía.
	lui   $t0, 0x1F80
	ori   $t0, $t0, 0x1088      # CHCR do canal 0
	li    $t3, 3                # canais a esperar
	lui   $t4, 0x0100           # bit 24 (start/busy)

.L_canal:
	lui   $t5, 0x0010           # limite: 0x100000 leituras por canal (~0,2 s), muito mais que um quadro de DMA
.L_espera:
	lw    $t1, 0($t0)
	nop                         # atraso do load (R3000)
	and   $t2, $t1, $t4
	beqz  $t2, .L_livre
	addiu $t5, $t5, -1
	bnez  $t5, .L_espera
	nop
	jr    $ra                   # o canal não parou: volta sem o flush
	li    $v0, -1

.L_livre:
	addiu $t3, $t3, -1
	bnez  $t3, .L_canal
	addiu $t0, $t0, 0x10        # próximo CHCR

	# FlushCache da BIOS (tabela A0, função 0x44). Chamada de verdade, com o $ra guardado e os 16 bytes de argumentos
	# do o32 (antes era um salto que dependia do $ra de quem chamou).
	addiu $sp, $sp, -24
	sw    $ra, 20($sp)
	li    $t2, 0xA0
	jalr  $t2
	li    $t1, 0x44
	lw    $ra, 20($sp)
	addiu $sp, $sp, 24
	jr    $ra
	move  $v0, $zero

# P19: o Ps1Kernel_AtomicHalt saiu (só fazia "jr $ra" e ninguém o chamava).
