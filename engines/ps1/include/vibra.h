#ifndef VIBRA_H
#define VIBRA_H

#include <stdbool.h>
#include <stdint.h>

/*
 * C1 (27/10): a vibração do DualShock. O leitor de controle da BIOS só lê os botões; para mandar a força dos motores, o
 * jogo fala com o controle da porta 1 pela porta serial (SIO0) ele mesmo, uma vez por quadro. Tudo pela documentação
 * pública do hardware (psx-spx, "Controllers - Configuration Commands", "Vibration/Rumble Control" e "Serial
 * Interfaces"): o comando 43h entra e sai do modo de configuração, o 4Dh com 00h 01h FFh FFh FFh FFh destrava os dois
 * motores, e o 42h lê os botões levando a força do motor pequeno (ligado/desligado) e do grande (00h a FFh).
 *
 * Só funciona com a vibração ligada nas Opções (desligada por padrão): aí o leitor da BIOS para (StopPAD) e este o
 * substitui, gravando a resposta no mesmo buffer (o jogo lê os botões igual). Desligada, nada muda. O cartão de
 * memória religa o leitor da BIOS (o StartPAD do MemCard_BiosBegin): Vibra_DepoisDoCartao o para de novo. O controle
 * que fica ~1 s sem conversa (uma carga do CD, o cartão) reinicia e trava os motores (o "watchdog" do psx-spx): o
 * leitor destrava de novo quando passa tempo demais entre duas leituras.
 */

/* o buffer do controle 1 do jogo (o mesmo do InitPAD); a leitura própria grava nele, no VBlank */
void Vibra_Iniciar(uint8_t *pad_buf);
void Vibra_Ligar(bool on);
bool Vibra_Ligada(void);

/* uma leitura (chamada no VBlank com a vibração ligada): lê o controle (grava o buffer do jogo, o mesmo formato do leitor da BIOS) e manda os motores */
void Vibra_Quadro(uint8_t *pad_buf);

/* depois de uma operação de cartão (o leitor da BIOS voltou): para ele de novo e destrava na próxima leitura */
void Vibra_DepoisDoCartao(void);

/* um tremor: o motor grande na força (0 a 255) por ms milissegundos, e o pequeno junto se pequeno */
void Vibra_Pulso(uint8_t forca, uint32_t ms, bool pequeno);

/* o que a última conversa devolveu (o autoteste): o id do controle e se o 4Dh respondeu F3h 5Ah */
uint8_t Vibra_UltimoId(void);
bool Vibra_Destravou(void);
/* BC34 (só a bancada usa): pede o modelo do controle (o 45h no modo de configuração, no próximo VBlank) e o devolve:
 * 01h = o analógico/DualShock, 03h = o DualShock 2; -1 = ainda não respondeu, -2 = sem resposta */
void Vibra_PedirModelo(void);
int Vibra_Modelo(void);
uint8_t Vibra_MotorGrande(void);

/* F52: o multitap na porta 1 (4 controles). Ligado, o leitor próprio pede os 4 a cada VBlank; o controle A continua no
 * buffer do jogo (o jogador 1). Multitap_Pad(i) = os 8 bytes do controle i (0 = A) no formato do leitor da BIOS (o estado
 * 00h = ligado, o id, os botões e o analógico). Presente = a última leitura respondeu como multitap. */
void Multitap_Ligar(bool on);
bool Multitap_Presente(void);
const uint8_t *Multitap_Pad(int i);

#endif
