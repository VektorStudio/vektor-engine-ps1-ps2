/* projects/MeuJogoPS1/include/discos.h
 *
 * Multi-CD (DT-119): o jogo em mais de um disco. Cada sala diz em que disco fica (rooms.json, campo "disco"; a tabela
 * g_WorldRoomDisc do world_rooms_data.c). Cada disco gravado pelo build tem na raiz o DISCO.ID:
 *     PS1DISCO\n<id do jogo, 8 letras>\n<disco>\n<total>\n
 * (o mesmo formato do CdRom.Ps1MultiDisco do Studio). A imagem de sempre (output/game.bin) não tem o DISCO.ID: tem
 * todas as salas, e o jogo nunca pede troca.
 *
 * A troca, como o psx-spx descreve ("CDROM - Status Commands"): o jogo para o disco (CdlStop) e manda CdlNop até o bit
 * ShellOpen (bit 4 do status, CdlStatShellOpen no psxcd.h) aparecer, que diz que a tampa abriu; depois manda CdlNop
 * até o bit sumir (o CdlNop limpa o bit quando a tampa já fechou). O psxcd lê de novo o sistema de arquivos sozinho
 * depois que a tampa abre (_cd_media_changed), e o jogo lê o DISCO.ID do disco novo: só segue com o jogo certo e o
 * disco certo; senão diz "DISCO ERRADO", para o disco de novo e espera outra troca.
 */
#ifndef DISCOS_H
#define DISCOS_H

#include <stdint.h>
#include <stdbool.h>

#define DISCOS_ESPERANDO 0   /* esperando a tampa abrir, fechar ou o disco girar */
#define DISCOS_OK        1   /* o disco pedido está no leitor */

/* Lê o DISCO.ID do disco que está no leitor (no começo do jogo, depois do CdInit). */
void Discos_Init(void);

/* O disco que está no leitor: 0 = disco único (sem DISCO.ID: tem todas as salas), 1..total. */
int Discos_Atual(void);

/* Quantos discos o jogo tem (g_WorldDiscCount; 1 = um só). */
int Discos_Total(void);

/* O disco de uma sala (1..total). */
int Discos_DaSala(uint32_t room_id);

/* A sala está no disco do leitor (disco único: sempre). */
bool Discos_SalaPresente(uint32_t room_id);

/* Começa a troca: para o disco (CdlStop) e espera a tampa. */
void Discos_PedirTroca(int disco);

/* Desiste da troca (o autoteste): liga o motor de novo (CdlStandby) e fica com o disco do leitor. */
void Discos_Cancelar(void);

/* Um passo por quadro da troca: DISCOS_ESPERANDO ou DISCOS_OK. */
int Discos_Atualizar(void);

/* A frase da tela da troca ("INSIRA O DISCO 2", "DISCO ERRADO", "LENDO O DISCO"). */
const char *Discos_Mensagem(void);

/* Para o autoteste DISCTEST: quantas vezes a tampa abriu e quantos discos errados entraram desde o PedirTroca. */
uint32_t Discos_TampaAbriu(void);
uint32_t Discos_Errados(void);

#endif /* DISCOS_H */
