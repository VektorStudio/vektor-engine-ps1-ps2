/*
 * Central PRDS (ES16, 20/11/2026): o salto para o jogo, copiado para o alto da memória e rodado de lá.
 *
 * Por que existe: o carregador de ELF do ps2sdk (elf-loader e elf-loader2) põe o código dele em 0x84000 e os argumentos em
 * 0x88000. Aberta pelo OPL, a Central roda com o núcleo do OPL morando nessa faixa baixa: o jogo [disco] não abriu no
 * SCPH-90006 (a TV sem imagem) e o [PC] não tinha onde ficar (o pendrive é do OPL). Este trecho fica no alto (0x01F00000),
 * lê o jogo do buffer alto (0x01A00000), copia os segmentos para o lugar deles, zera o resto de cada um, esvazia os caches
 * e chama o ExecPS2 da BIOS (a chamada 7): nada abaixo de 0x100000 é tocado.
 *
 * Só desvios relativos (b, beqz): o código roda em qualquer endereço para onde for copiado. Nenhuma pilha.
 *
 * a0 aponta para a informação (u32): [0] o número de itens, [1] a entrada do jogo, [2] argc, [3] argv; a partir de [4],
 * os itens de 4 palavras: o destino, a origem, os bytes a copiar, os bytes a zerar depois.
 */
	.set noreorder
	.set noat
	.text
	.globl central_salto
	.globl central_salto_fim
	.align 4
central_salto:
	di
	move	$16, $4			/* s0 = a informação */
	lw	$17, 0($16)		/* s1 = o número de itens */
	addiu	$18, $16, 16		/* s2 = o primeiro item */
1:	beqz	$17, 5f
	nop
	lw	$8, 0($18)		/* t0 = o destino */
	lw	$9, 4($18)		/* t1 = a origem */
	lw	$10, 8($18)		/* t2 = os bytes a copiar */
	lw	$11, 12($18)		/* t3 = os bytes a zerar */
2:	beqz	$10, 3f
	nop
	lbu	$12, 0($9)
	sb	$12, 0($8)
	addiu	$9, $9, 1
	addiu	$8, $8, 1
	b	2b
	addiu	$10, $10, -1
3:	beqz	$11, 4f
	nop
	sb	$0, 0($8)
	addiu	$8, $8, 1
	b	3b
	addiu	$11, $11, -1
4:	addiu	$18, $18, 16
	b	1b
	addiu	$17, $17, -1
5:	/* FlushCache(0): grava os dados; FlushCache(2): esquece as instruções velhas (a chamada 100) */
	li	$3, 100
	move	$4, $0
	syscall
	nop
	li	$3, 100
	li	$4, 2
	syscall
	nop
	/* ExecPS2(a entrada, gp = 0, argc, argv): a chamada 7 da BIOS, sem volta */
	lw	$4, 4($16)
	move	$5, $0
	lw	$6, 8($16)
	lw	$7, 12($16)
	li	$3, 7
	syscall
	nop
6:	b	6b
	nop
central_salto_fim:
	nop
