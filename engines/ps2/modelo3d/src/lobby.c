#include "lobby.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <libpad.h>

const char *const g_LobbyFrases[LOBBY_FRASES] = { "OLA!", "VAMOS!", "ESPERA!", "PRONTO!", "OBRIGADO!", "CUIDADO!", "BOA!", "TCHAU!" };

static const char *const s_teclas[4] = { "ABCDEFGHIJ", "KLMNOPQRST", "UVWXYZ.-_ ", "0123456789" };
#define TECLAS 40

/* os campos da tela REDE (a ordem da tela; os do IP fixo só aparecem com o DHCP desligado) */
enum { C_DHCP, C_IP, C_MASCARA, C_ROTEADOR, C_DNS, C_DNS2, C_VELOCIDADE, C_SERVIDOR, C_PORTA, C_NOME, C_TESTAR, C_CONECTAR, C_VOLTAR, C_CAMPOS };
static const char *const s_campos[C_CAMPOS] = { "DHCP", "IP", "MASCARA", "ROTEADOR", "DNS", "DNS 2", "VELOCIDADE", "SERVIDOR", "PORTA", "NOME",
                                                 "TESTAR A REDE", "CONECTAR", "VOLTAR" };

/* os campos do IP fixo (somem com o DHCP ligado: o roteador dá tudo) */
static int CampoDoIpFixo(int c) { return c == C_IP || c == C_MASCARA || c == C_ROTEADOR || c == C_DNS || c == C_DNS2; }

/* o IP do campo (os 4 bytes no RedeCfg) */
static unsigned char *IpDoCampo(RedeCfg *c, int campo)
{
    return campo == C_IP ? c->ip : campo == C_MASCARA ? c->mascara : campo == C_ROTEADOR ? c->roteador : campo == C_DNS ? c->dns
           : campo == C_DNS2 ? c->dns2 : c->servidor;
}

/* os itens da tela REDE agora (sem os do IP fixo, com o DHCP ligado) */
static int Itens(const Lobby *l, int *it)
{
    int n = 0;
    for (int c = 0; c < C_CAMPOS; c++)
        if (!l->cfg.dhcp || !CampoDoIpFixo(c)) it[n++] = c;
    return n;
}

const char *Lobby_Nome(int e)
{
    static const char *const n[] = { "FORA", "REDE", "TECLADO", "LIGANDO", "LISTA", "FILTROS", "CRIAR", "SENHA", "ESPERA", "JOGO", "ERRO" };
    return e >= 0 && e <= LOBBY_ERRO ? n[e] : "?";
}

const char *Lobby_NomeDe(const Lobby *l, int id)
{
    for (int k = 0; k < LOBBY_NOMES; k++)
        if (l->nomes[k].id == id && l->nomes[k].nome[0]) return l->nomes[k].nome;
    static char t[24];
    snprintf(t, sizeof t, "JOGADOR %d", id);
    return t;
}

static struct { int n; char nome[13]; } s_itens[LOBBY_ITEM_NOMES];

static int s_item_modo = LOBBY_ITEM_TEXTO;
void Lobby_ItemModo(int modo) { s_item_modo = (modo & (LOBBY_ITEM_TEXTO | LOBBY_ITEM_3D)) ? (modo & (LOBBY_ITEM_TEXTO | LOBBY_ITEM_3D)) : LOBBY_ITEM_TEXTO; }
int Lobby_ItemModoAtual(void) { return s_item_modo; }

int Lobby_NomeItem(int n, const char *nome)
{
    if (!nome) {
        memset(s_itens, 0, sizeof s_itens);
        return 1;
    }
    if (n <= 0 || n > 65535) return 0;
    int livre = -1;
    for (int k = 0; k < LOBBY_ITEM_NOMES; k++) {
        if (s_itens[k].n == n) {
            livre = k;
            break;
        }
        if (livre < 0 && s_itens[k].n == 0) livre = k;
    }
    if (livre < 0) return 0;
    s_itens[livre].n = n;
    snprintf(s_itens[livre].nome, sizeof s_itens[livre].nome, "%s", nome);
    return 1;
}

/* O nome do item n para a tela (o que o jogo deu em Lobby_NomeItem; senão "ITEM n"). */
static const char *Lobby_TextoItem(int n)
{
    for (int k = 0; k < LOBBY_ITEM_NOMES; k++)
        if (s_itens[k].n == n && n > 0) return s_itens[k].nome;
    static char t[16];
    snprintf(t, sizeof t, "ITEM %d", n);
    return t;
}

int Lobby_ItemDe(const Lobby *l, int id, int *qtd)
{
    for (int k = 0; k < LOBBY_NOMES; k++)
        if (l->nomes[k].id == id) {
            if (qtd) *qtd = l->nomes[k].qtd;
            return l->nomes[k].item;
        }
    if (qtd) *qtd = 0;
    return 0;
}

static void GuardarNome(Lobby *l, int id, const char *nome, int item, int qtd)
{
    int livre = -1;
    for (int k = 0; k < LOBBY_NOMES; k++) {
        if (l->nomes[k].id == id) {
            livre = k;
            break;
        }
        if (livre < 0 && l->nomes[k].id < 0) livre = k;
    }
    if (livre < 0) livre = id % LOBBY_NOMES;
    l->nomes[livre].id = id;
    memcpy(l->nomes[livre].nome, nome, 12);
    l->nomes[livre].nome[12] = 0;
    l->nomes[livre].item = item;
    l->nomes[livre].qtd = qtd;
}

static void Ir(Lobby *l, int estado, int item)
{
    l->estado = estado;
    l->item = item;
    l->quadros = 0;
}

static void Erro(Lobby *l, const char *msg)
{
    snprintf(l->msg, sizeof l->msg, "%s", msg);
    Ir(l, LOBBY_ERRO, 0);
}

void Lobby_Abrir(Lobby *l, const RedeCfg *cfg, int (*mandar)(const unsigned char *, int), int (*receber)(unsigned char *, int))
{
    memset(l, 0, sizeof *l);
    if (cfg) l->cfg = *cfg;
    else Rede_CfgPadrao(&l->cfg);
    for (int k = 0; k < LOBBY_NOMES; k++) l->nomes[k].id = -1;
    l->mandar = mandar;
    l->receber = receber;
    l->meu_id = -1;
    l->sala = -1;
    l->resposta = -1;
    l->filtro = 1 << LS_SOZINHO; /* o padrão: as salas com o líder sozinho */
    l->vagas = 4;
    l->antes = 0xFFFFFFFFu;
    Canal_Iniciar(&l->canal);
    /* com o servidor no REDE.CFG, o cursor já fica no CONECTAR */
    int it[C_CAMPOS], n = Itens(l, it);
    Ir(l, LOBBY_REDE, 0);
    for (int k = 0; k < n; k++)
        if (it[k] == C_CONECTAR && l->cfg.servidor[0]) l->item = k;
}

/* ------------------------------------------------------------------ a conversa com o servidor */

static int Enviar(Lobby *l, int tipo, const unsigned char *d, int n, int confiavel, int quadro)
{
    RedePacote p;
    memset(&p, 0, sizeof p);
    p.tipo = (unsigned char)tipo;
    p.de = l->meu_id < 0 ? REDE_SEM_ID : (unsigned char)l->meu_id;
    if (d) memcpy(p.d, d, (size_t)(n < REDE_DADOS - 1 ? n : REDE_DADOS - 1));
    return Lobby_Mandar(l, &p, confiavel, quadro);
}

int Lobby_Mandar(Lobby *l, RedePacote *p, int confiavel, int quadro)
{
    if (!Canal_Enviar(&l->canal, p, confiavel, quadro)) return 0;
    l->mandou_quadro = quadro;
    unsigned char b[REDE_PACOTE];
    Rede_Montar(p, b);
    return l->mandar ? l->mandar(b, REDE_PACOTE) : 0;
}

static void PedirLista(Lobby *l, int quadro)
{
    unsigned char d[2] = { (unsigned char)l->pagina, (unsigned char)l->filtro };
    Enviar(l, RP_LISTA, d, 2, 1, quadro);
    l->q_pedido = quadro;
}

static const char *Resposta(int r)
{
    static const char *const n[] = { "OK", "A SALA ESTA CHEIA", "SENHA ERRADA", "A SALA NAO EXISTE MAIS", "A PARTIDA JA COMECOU",
                                     "3 SENHAS ERRADAS: ESPERE 30 S", "AS 25 SALAS ESTAO OCUPADAS" };
    return r >= 0 && r <= RE_SEM_SALA ? n[r] : "RESPOSTA ESTRANHA";
}

static void Tratar(Lobby *l, const RedePacote *p, int quadro)
{
    const unsigned char *d = p->d;
    switch (p->tipo) {
    case RP_OLA:
        if (l->estado == LOBBY_LIGANDO) {
            l->meu_id = d[0];
            GuardarNome(l, l->meu_id, l->cfg.nome, l->meu_item, l->meu_item_qtd);
            Ir(l, LOBBY_LISTA, 0);
            l->pagina = 0;
            PedirLista(l, quadro);
        }
        break;
    case RP_LISTA:
        l->pagina = d[0];
        l->total = d[1];
        l->paginas = d[2] ? d[2] : 1;
        l->n_salas = 0;
        for (int k = 0; k < LOBBY_POR_PAGINA; k++) {
            const unsigned char *s = d + 3 + 5 * k;
            if (s[0] == 0xFF) continue;
            LobbySalaInfo *i = &l->salas[l->n_salas++];
            i->id = s[0];
            i->situacao = s[1] & 0x7F;
            i->senha = (s[1] & 0x80) != 0;
            i->jogadores = s[2];
            i->vagas = s[3];
            i->lider = s[4];
        }
        if (l->estado == LOBBY_LISTA && l->item >= l->n_salas) l->item = l->n_salas ? l->n_salas - 1 : 0;
        break;
    case RP_CRIAR:
    case RP_ENTRAR:
        l->resposta = d[1];
        if (d[1] == RE_OK) {
            l->sala = d[0];
            l->eu_pronto = 0;
            l->msg[0] = 0;
            Ir(l, LOBBY_ESPERA, 0);
        } else {
            snprintf(l->msg, sizeof l->msg, "%s", Resposta(d[1]));
            if (d[1] == RE_SENHA && l->estado == LOBBY_SENHA) l->senha_n = 0; /* tenta de novo */
            else Ir(l, LOBBY_LISTA, 0);
            PedirLista(l, quadro);
        }
        break;
    case RP_SALA: {
        int lider_antes = l->lider;
        l->sala = d[0];
        l->lider = d[1];
        l->n_jog = d[2] > LOBBY_JOGADORES ? LOBBY_JOGADORES : d[2];
        for (int k = 0; k < LOBBY_JOGADORES; k++) l->ids[k] = d[3 + k] == 0xFF ? -1 : d[3 + k];
        l->prontos = d[7];
        l->situacao = d[8];
        l->vagas_sala = d[9];
        l->eu_pronto = 0;
        for (int k = 0; k < l->n_jog; k++)
            if (l->ids[k] == l->meu_id) l->eu_pronto = (l->prontos >> k) & 1;
        if (l->estado == LOBBY_JOGO && lider_antes != l->lider)
            snprintf(l->msg, sizeof l->msg, "%s E O LIDER AGORA", l->lider == l->meu_id ? "VOCE" : Lobby_NomeDe(l, l->lider));
        break;
    }
    case RP_NOME: {
        /* com o nome, o item do cartão (DT-163): d[13..14] o número, d[15..16] a quantidade */
        int item = d[13] | d[14] << 8, qtd = d[15] | d[16] << 8;
        GuardarNome(l, d[0], (const char *)d + 1, item, qtd);
        if (item && d[0] != l->meu_id) l->item_chegou = d[0] + 1;
        break;
    }
    case RP_FRASE:
        if (d[0] < LOBBY_FRASES) {
            l->balao.quem = d[1];
            l->balao.frase = d[0];
            l->balao.quadros = 180;
            l->frase_ouvida = d[0] + 1;
            l->frase_quem = d[1];
        }
        break;
    case RP_ESTADO:
    case RP_EVENTO:
    case RP_BOTOES: /* a luta por botões (item 55, E8) */
        if (l->estado == LOBBY_JOGO && l->n_fila < (int)(sizeof l->fila / sizeof l->fila[0])) l->fila[l->n_fila++] = *p;
        break;
    case RP_COMECAR:
        l->semente = (unsigned int)d[0] | (unsigned int)d[1] << 8 | (unsigned int)d[2] << 16 | (unsigned int)d[3] << 24;
        l->comecou = 1;
        Ir(l, LOBBY_JOGO, 0);
        break;
    default:
        break;
    }
}

/* ------------------------------------------------------------------ as telas */

static void AbrirTeclado(Lobby *l, int campo)
{
    char t[16] = "";
    RedeCfg *c = &l->cfg;
    const unsigned char *ip = IpDoCampo(c, campo);
    if (campo == C_PORTA) snprintf(t, sizeof t, "%d", c->porta);
    else if (campo == C_NOME) snprintf(t, sizeof t, "%s", c->nome);
    else if (ip[0]) snprintf(t, sizeof t, "%d.%d.%d.%d", ip[0], ip[1], ip[2], ip[3]);
    snprintf(l->edit, sizeof l->edit, "%s", t);
    l->campo = campo;
    l->volta = l->item;
    l->tecla = campo == C_NOME ? 0 : 30; /* os números ficam na última linha */
    Ir(l, LOBBY_TECLADO, l->volta);
}

/* o que o teclado escreveu volta para a configuração; 0 = não vale (o IP errado) */
static int FecharTeclado(Lobby *l)
{
    RedeCfg *c = &l->cfg;
    if (l->campo == C_NOME) {
        if (!l->edit[0]) return 0;
        memcpy(c->nome, l->edit, sizeof c->nome - 1); /* (o teclado escreve até 12 letras no nome) */
        c->nome[sizeof c->nome - 1] = 0;
    } else if (l->campo == C_PORTA) {
        int p = atoi(l->edit);
        if (p <= 0 || p > 65535) return 0;
        c->porta = p;
    } else {
        unsigned char *ip = IpDoCampo(c, l->campo);
        /* o DNS pode ficar vazio (nenhum) */
        if ((l->campo == C_DNS || l->campo == C_DNS2) && !l->edit[0]) memset(ip, 0, 4);
        else if (!Rede_LerIp(l->edit, ip)) return 0;
    }
    l->salvar_cfg = 1;
    return 1;
}

static void QuadroTeclado(Lobby *l, u32 novos)
{
    int lin = l->tecla / 10, col = l->tecla % 10;
    if (novos & PAD_RIGHT) col = (col + 1) % 10;
    if (novos & PAD_LEFT) col = (col + 9) % 10;
    if (novos & PAD_DOWN) lin = (lin + 1) % 4;
    if (novos & PAD_UP) lin = (lin + 3) % 4;
    l->tecla = lin * 10 + col;
    size_t n = strlen(l->edit);
    int max = l->campo == C_NOME ? 12 : 15;
    if ((novos & PAD_CROSS) && (int)n < max) {
        l->edit[n] = s_teclas[lin][col];
        l->edit[n + 1] = 0;
    }
    if ((novos & PAD_SQUARE) && n > 0) l->edit[n - 1] = 0;
    if (novos & PAD_START) {
        if (FecharTeclado(l)) {
            l->msg[0] = 0;
            Ir(l, LOBBY_REDE, l->volta);
        } else snprintf(l->msg, sizeof l->msg, "%s", l->campo == C_PORTA ? "A PORTA VAI DE 1 A 65535" : l->campo == C_NOME ? "ESCREVA UM NOME" : "O IP E 4 NUMEROS DE 0 A 255");
    }
    if (novos & PAD_CIRCLE) Ir(l, LOBBY_REDE, l->volta);
}

static void QuadroRede(Lobby *l, u32 novos, int quadro)
{
    int it[C_CAMPOS], n = Itens(l, it);
    if (novos & PAD_DOWN) l->item = (l->item + 1) % n;
    if (novos & PAD_UP) l->item = (l->item + n - 1) % n;
    int c = it[l->item];
    /* RM5: o TESTAR esperando a rede; o resultado fica na linha da mensagem */
    if (l->testando) {
        if (l->rede == REDE_PRONTA) {
            unsigned char eu[4], dns[4];
            Rede_MeuIp(eu);
            int d = Rede_TesteDns("pool.ntp.org", dns);
            snprintf(l->msg, sizeof l->msg, "OK: IP %d.%d.%d.%d, DNS %s", eu[0], eu[1], eu[2], eu[3], d == 1 ? "OK" : "FALHOU (CONFIRA O DNS)");
            l->testando = 0;
        } else if (l->rede == REDE_SEM_PLACA || l->rede == REDE_ERRO || l->rede == REDE_SEM_SUPORTE || l->rede == REDE_SEM_CABO) {
            snprintf(l->msg, sizeof l->msg, "%s", l->rede == REDE_SEM_PLACA ? "SEM O ADAPTADOR DE REDE" : l->rede == REDE_SEM_SUPORTE ? "ESTE JOGO NAO TEM A REDE"
                                                  : l->rede == REDE_SEM_CABO ? "SEM O CABO DE REDE" : "A REDE NAO LIGOU (O CABO? O ROTEADOR?)");
            l->testando = 0;
        }
    }
    if (novos & (PAD_LEFT | PAD_RIGHT)) {
        if (c == C_DHCP) {
            l->cfg.dhcp = !l->cfg.dhcp;
            l->salvar_cfg = 1;
            l->item = 0;
        } else if (c == C_VELOCIDADE) {
            l->cfg.velocidade = (l->cfg.velocidade + ((novos & PAD_LEFT) ? REDE_VELOCIDADES - 1 : 1)) % REDE_VELOCIDADES;
            l->salvar_cfg = 1;
        }
    }
    if (novos & PAD_CROSS) {
        if (c == C_DHCP) {
            l->cfg.dhcp = !l->cfg.dhcp;
            l->salvar_cfg = 1;
            l->item = 0;
        } else if (c == C_VELOCIDADE) {
            l->cfg.velocidade = (l->cfg.velocidade + 1) % REDE_VELOCIDADES;
            l->salvar_cfg = 1;
        } else if (c == C_TESTAR) {
            snprintf(l->msg, sizeof l->msg, "TESTANDO A REDE...");
            l->ligar_rede = 1;
            l->testando = 1;
        } else if (c == C_CONECTAR) {
            if (!l->cfg.servidor[0]) snprintf(l->msg, sizeof l->msg, "ESCREVA O IP DO SERVIDOR (O PC)");
            else {
                l->msg[0] = 0;
                l->ligar_rede = 1;
                l->q_ola = 0;
                Ir(l, LOBBY_LIGANDO, 0);
            }
        } else if (c == C_VOLTAR) Ir(l, LOBBY_FORA, 0);
        else AbrirTeclado(l, c);
    }
    if (novos & PAD_CIRCLE) Ir(l, LOBBY_FORA, 0);
    (void)quadro;
}

static void QuadroLigando(Lobby *l, int quadro)
{
    if (l->rede == REDE_SEM_PLACA || l->rede == REDE_ERRO || l->rede == REDE_SEM_SUPORTE) {
        Erro(l, l->rede == REDE_SEM_PLACA ? "SEM O ADAPTADOR DE REDE" : l->rede == REDE_SEM_SUPORTE ? "ESTE JOGO NAO TEM O ONLINE" : "A REDE NAO LIGOU");
        return;
    }
    if (l->rede != REDE_PRONTA) return;
    if (!l->q_ola) {
        /* o nome (12 letras) e o item do cartão (DT-163): d[12..13] o número, d[14..15] a quantidade */
        unsigned char d[16];
        memset(d, 0, sizeof d);
        memcpy(d, l->cfg.nome, strlen(l->cfg.nome) < 12 ? strlen(l->cfg.nome) : 12);
        d[12] = (unsigned char)l->meu_item;
        d[13] = (unsigned char)(l->meu_item >> 8);
        d[14] = (unsigned char)l->meu_item_qtd;
        d[15] = (unsigned char)(l->meu_item_qtd >> 8);
        Enviar(l, RP_OLA, d, 16, 1, quadro);
        l->q_ola = quadro ? quadro : 1;
    } else if (quadro - l->q_ola > 5 * 60)
        Erro(l, "O SERVIDOR NAO RESPONDEU (O IP? O PC?)");
}

static void QuadroLista(Lobby *l, u32 novos, int quadro)
{
    if (novos & PAD_DOWN && l->n_salas) l->item = (l->item + 1) % l->n_salas;
    if (novos & PAD_UP && l->n_salas) l->item = (l->item + l->n_salas - 1) % l->n_salas;
    int pag = l->pagina;
    if ((novos & PAD_R1) && l->pagina + 1 < l->paginas) pag++;
    if ((novos & PAD_L1) && l->pagina > 0) pag--;
    if (pag != l->pagina) {
        l->pagina = pag;
        l->item = 0;
        PedirLista(l, quadro);
    }
    if ((novos & PAD_CROSS) && l->n_salas) {
        const LobbySalaInfo *s = &l->salas[l->item];
        l->sala_alvo = s->id;
        l->msg[0] = 0;
        if (s->senha) {
            l->criando = 0;
            l->senha_n = 0;
            Ir(l, LOBBY_SENHA, 0);
        } else {
            unsigned char d[2] = { (unsigned char)s->id, 0 };
            Enviar(l, RP_ENTRAR, d, 2, 1, quadro);
        }
    }
    if (novos & PAD_TRIANGLE) Ir(l, LOBBY_CRIAR, 0);
    if (novos & PAD_SQUARE) Ir(l, LOBBY_FILTROS, 0);
    if (novos & PAD_CIRCLE) {
        Lobby_Fechar(l, quadro);
        return;
    }
    if (quadro - l->q_pedido > 120) PedirLista(l, quadro); /* a lista se atualiza a cada 2 s */
}

static void QuadroFiltros(Lobby *l, u32 novos, int quadro)
{
    if (novos & PAD_DOWN) l->item = (l->item + 1) % (LS_SITUACOES + 1);
    if (novos & PAD_UP) l->item = (l->item + LS_SITUACOES) % (LS_SITUACOES + 1);
    int voltar = (novos & PAD_CIRCLE) || ((novos & PAD_CROSS) && l->item == LS_SITUACOES);
    if ((novos & (PAD_CROSS | PAD_LEFT | PAD_RIGHT)) && l->item < LS_SITUACOES) {
        int f = l->filtro ^ (1 << l->item);
        if (f) l->filtro = f; /* pelo menos um ligado */
    }
    if (voltar) {
        l->pagina = 0;
        Ir(l, LOBBY_LISTA, 0);
        PedirLista(l, quadro);
    }
}

static void QuadroCriar(Lobby *l, u32 novos, int quadro)
{
    if (novos & PAD_DOWN) l->item = (l->item + 1) % 4;
    if (novos & PAD_UP) l->item = (l->item + 3) % 4;
    int d = (novos & PAD_RIGHT) ? 1 : (novos & PAD_LEFT) ? -1 : 0;
    if (d && l->item == 0) l->vagas = 2 + (l->vagas - 2 + 3 + d) % 3;
    if ((d || (novos & PAD_CROSS)) && l->item == 1) l->com_senha = !l->com_senha;
    if ((novos & PAD_CROSS) && l->item == 2) {
        if (l->com_senha) {
            l->criando = 1;
            l->senha_n = 0;
            Ir(l, LOBBY_SENHA, 0);
        } else {
            unsigned char dd[3] = { (unsigned char)l->vagas, 0, 0 };
            Enviar(l, RP_CRIAR, dd, 3, 1, quadro);
        }
    }
    if ((novos & PAD_CIRCLE) || ((novos & PAD_CROSS) && l->item == 3)) Ir(l, LOBBY_LISTA, 0);
}

/* a senha: 4 botões, 2 bits cada (triângulo 0, círculo 1, X 2, quadrado 3), o 1º nos bits de cima */
static unsigned char Senha(const Lobby *l)
{
    return (unsigned char)(l->senha_bot[0] << 6 | l->senha_bot[1] << 4 | l->senha_bot[2] << 2 | l->senha_bot[3]);
}

static void QuadroSenha(Lobby *l, u32 novos, int quadro)
{
    static const u32 bot[4] = { PAD_TRIANGLE, PAD_CIRCLE, PAD_CROSS, PAD_SQUARE };
    for (int k = 0; k < 4 && l->senha_n < 4; k++)
        if (novos & bot[k]) l->senha_bot[l->senha_n++] = (unsigned char)k;
    if (novos & PAD_SELECT) {
        if (l->senha_n == 0) Ir(l, l->criando ? LOBBY_CRIAR : LOBBY_LISTA, 0);
        else l->senha_n--;
    }
    if (l->senha_n == 4) {
        if (l->criando) {
            unsigned char d[3] = { (unsigned char)l->vagas, Senha(l), 1 };
            Enviar(l, RP_CRIAR, d, 3, 1, quadro);
        } else {
            unsigned char d[2] = { (unsigned char)l->sala_alvo, Senha(l) };
            Enviar(l, RP_ENTRAR, d, 2, 1, quadro);
        }
        l->senha_n = 5; /* esperando a resposta */
    }
}

static void QuadroEspera(Lobby *l, u32 novos, int quadro)
{
    if (l->balao.quadros > 0) l->balao.quadros--;
    if (l->roda) {
        if (novos & PAD_RIGHT) l->roda_item = (l->roda_item + 1) % LOBBY_FRASES;
        if (novos & PAD_LEFT) l->roda_item = (l->roda_item + LOBBY_FRASES - 1) % LOBBY_FRASES;
        if (novos & PAD_CROSS) {
            unsigned char d[1] = { (unsigned char)l->roda_item };
            Enviar(l, RP_FRASE, d, 1, 1, quadro);
            l->roda = 0;
        }
        if (novos & (PAD_L2 | PAD_CIRCLE)) l->roda = 0;
        return;
    }
    if (novos & PAD_L2) {
        l->roda = 1;
        return;
    }
    if (novos & PAD_START) {
        if (l->lider == l->meu_id && l->situacao == LS_ESPERANDO_START) Enviar(l, RP_COMECAR, 0, 0, 1, quadro);
        else {
            unsigned char d[1] = { (unsigned char)!l->eu_pronto };
            Enviar(l, RP_PRONTO, d, 1, 1, quadro);
        }
    }
    if (novos & PAD_CIRCLE) {
        Enviar(l, RP_SAIR_SALA, 0, 0, 1, quadro);
        l->sala = -1;
        Ir(l, LOBBY_LISTA, 0);
        PedirLista(l, quadro);
    }
}

/* o ack que ficou devendo: se nada saiu neste quadro, um ping leva (o servidor guarda só 8 confiáveis sem ack) */
static void AckDevido(Lobby *l, int quadro)
{
    if (l->deve_ack && l->mandou_quadro != quadro && l->meu_id >= 0) {
        unsigned char d[4] = { (unsigned char)quadro, (unsigned char)(quadro >> 8), (unsigned char)(quadro >> 16), (unsigned char)(quadro >> 24) };
        Enviar(l, RP_PING, d, 4, 0, quadro);
    }
    l->deve_ack = 0;
}

int Lobby_Quadro(Lobby *l, u32 botoes, int quadro)
{
    u32 novos = botoes & ~l->antes;
    l->antes = botoes;
    l->quadros++;
    /* o cabo saiu (o netman, item 52): a conversa com o servidor acabou, sem travar */
    if (l->rede == REDE_SEM_CABO && l->estado >= LOBBY_LIGANDO && l->estado <= LOBBY_JOGO && l->estado != LOBBY_FILTROS) {
        l->meu_id = -1;
        l->sala = -1;
        Erro(l, "O CABO DE REDE SAIU");
    }
    /* o que chegou e os reenvios (com a rede pronta) */
    if (l->rede == REDE_PRONTA && l->estado != LOBBY_FORA) {
        unsigned char b[64];
        int n;
        for (int k = 0; k < 16 && (n = l->receber ? l->receber(b, sizeof b) : 0) > 0; k++) {
            RedePacote p;
            /* um confiável (até o repetido: o ack de antes pode ter se perdido) pede o ack */
            if (Rede_Ler(b, n, &p) && p.tipo != RP_ESTADO && p.tipo != RP_PING && p.tipo != RP_PONG && p.tipo != RP_BOTOES) l->deve_ack = 1;
            if (Canal_Receber(&l->canal, b, n, &p, quadro)) Tratar(l, &p, quadro);
        }
        RedePacote r;
        while (Canal_Reenviar(&l->canal, &r, quadro)) {
            Rede_Montar(&r, b);
            if (l->mandar) l->mandar(b, REDE_PACOTE);
            l->mandou_quadro = quadro;
        }
        /* o ping (o servidor derruba quem fica 5 s calado) */
        if (l->meu_id >= 0 && quadro % 60 == 0) {
            unsigned char d[4] = { (unsigned char)quadro, (unsigned char)(quadro >> 8), (unsigned char)(quadro >> 16), (unsigned char)(quadro >> 24) };
            Enviar(l, RP_PING, d, 4, 0, quadro);
        }
    }
    switch (l->estado) {
    case LOBBY_REDE: QuadroRede(l, novos, quadro); break;
    case LOBBY_TECLADO: QuadroTeclado(l, novos); break;
    case LOBBY_LIGANDO:
        QuadroLigando(l, quadro);
        if (l->estado == LOBBY_LIGANDO && (novos & PAD_CIRCLE)) Ir(l, LOBBY_REDE, 0);
        break;
    case LOBBY_LISTA: QuadroLista(l, novos, quadro); break;
    case LOBBY_FILTROS: QuadroFiltros(l, novos, quadro); break;
    case LOBBY_CRIAR: QuadroCriar(l, novos, quadro); break;
    case LOBBY_SENHA: QuadroSenha(l, novos, quadro); break;
    case LOBBY_ESPERA: QuadroEspera(l, novos, quadro); break;
    case LOBBY_ERRO:
        if (novos & (PAD_CROSS | PAD_CIRCLE)) Ir(l, LOBBY_REDE, 0);
        break;
    case LOBBY_JOGO:
        if (l->balao.quadros > 0) l->balao.quadros--;
        break;
    default: break;
    }
    AckDevido(l, quadro);
    return l->estado;
}

int Lobby_Pacote(Lobby *l, RedePacote *p)
{
    if (l->n_fila == 0) return 0;
    *p = l->fila[0];
    memmove(&l->fila[0], &l->fila[1], sizeof l->fila[0] * (size_t)(l->n_fila - 1));
    l->n_fila--;
    return 1;
}

void Lobby_Fechar(Lobby *l, int quadro)
{
    if (l->meu_id >= 0 && l->rede == REDE_PRONTA) Enviar(l, RP_TCHAU, 0, 0, 0, quadro);
    l->meu_id = -1;
    l->sala = -1;
    Ir(l, LOBBY_FORA, 0);
}

/* ------------------------------------------------------------------ os textos */

/* O ping em ms (pelo ack; -1 = ainda não medido) e a cor dele na tela: verde < 40 ms, amarelo de 40 a 80, vermelho > 80. */
static int Lobby_PingMs(const Lobby *l) { return l->canal.rtt < 0.0f ? -1 : (int)(l->canal.rtt * 1000.0f / 60.0f + 0.5f); }

static void Lobby_CorPing(int ms, int *r, int *g, int *b)
{
    /* verde abaixo de 40 ms, amarelo de 40 a 80, vermelho acima (o pedido 52) */
    *r = ms < 40 ? 40 : 128;
    *g = ms <= 80 ? 128 : 40;
    *b = 40;
}

static void Amarelo(int *r, int *g, int *b)
{
    *r = *g = 128;
    *b = 40;
}

static const char *Situacao(int s)
{
    static const char *const n[] = { "SOZINHO", "COM VAGA", "CHEIA", "EM JOGO", "ESPERA START" };
    return s >= 0 && s < LS_SITUACOES ? n[s] : "?";
}

int Lobby_Linha(const Lobby *l, int i, char *t, int max, int *x, int *y, int *r, int *g, int *b)
{
    *x = 24;
    *y = 64 + 44 * i;
    *r = *g = *b = 110;
    t[0] = 0;
    switch (l->estado) {
    case LOBBY_REDE: {
        int it[C_CAMPOS], n = Itens(l, it);
        if (i == 0) {
            snprintf(t, (size_t)max, "JOGO ONLINE - A REDE");
            *r = *g = *b = 128;
            break;
        }
        if (i == 6 && l->msg[0]) {
            snprintf(t, (size_t)max, "%s", l->msg);
            *r = 128;
            *g = *b = 40;
            break;
        }
        /* 5 itens por vez (as linhas 1 a 5), andando com o cursor */
        int ini = l->item < 5 ? 0 : l->item - 4, k = ini + i - 1;
        if (i > 5 || k >= n) break;
        int c = it[k];
        RedeCfg *cf = (RedeCfg *)&l->cfg;
        const unsigned char *ip = IpDoCampo(cf, c);
        const char *sel = k == l->item ? ">" : " ";
        if (c == C_DHCP) snprintf(t, (size_t)max, "%s DHCP       %s", sel, cf->dhcp ? "SIM" : "NAO (IP FIXO)");
        else if (c == C_PORTA) snprintf(t, (size_t)max, "%s PORTA      %d", sel, cf->porta);
        else if (c == C_NOME) snprintf(t, (size_t)max, "%s NOME       %s", sel, cf->nome);
        else if (c == C_VELOCIDADE) snprintf(t, (size_t)max, "%s VELOCIDADE < %s >", sel, Rede_NomeVelocidade(cf->velocidade));
        else if (c == C_TESTAR || c == C_CONECTAR || c == C_VOLTAR) snprintf(t, (size_t)max, "%s %s", sel, s_campos[c]);
        else if (c == C_SERVIDOR && !ip[0]) snprintf(t, (size_t)max, "%s SERVIDOR   (O IP DO PC)", sel);
        else if ((c == C_DNS || c == C_DNS2) && !ip[0]) snprintf(t, (size_t)max, "%s %-10s (NENHUM)", sel, s_campos[c]);
        else snprintf(t, (size_t)max, "%s %-10s %d.%d.%d.%d", sel, s_campos[c], ip[0], ip[1], ip[2], ip[3]);
        if (k == l->item) Amarelo(r, g, b);
        break;
    }
    case LOBBY_TECLADO:
        if (i == 0) snprintf(t, (size_t)max, "%s: %s_", s_campos[l->campo], l->edit);
        else if (i <= 4) {
            /* a linha do teclado com o cursor entre colchetes */
            int lin = i - 1, n = 0;
            for (int c = 0; c < 10 && n < max - 4; c++) {
                int sel = l->tecla == lin * 10 + c;
                t[n++] = sel ? '[' : ' ';
                t[n++] = s_teclas[lin][c] == ' ' ? '_' : s_teclas[lin][c];
                t[n++] = sel ? ']' : ' ';
            }
            t[n] = 0;
            *x = 120;
            if (l->tecla / 10 == lin) Amarelo(r, g, b);
        } else if (i == 5) snprintf(t, (size_t)max, "X ESCREVE  [] APAGA  START OK");
        else if (i == 6 && l->msg[0]) {
            snprintf(t, (size_t)max, "%s", l->msg);
            *r = 128;
            *g = *b = 40;
        }
        if (i == 0) *r = *g = *b = 128;
        break;
    case LOBBY_LIGANDO:
        if (i == 0) snprintf(t, (size_t)max, "JOGO ONLINE");
        else if (i == 2) snprintf(t, (size_t)max, "%s", l->rede == REDE_PRONTA ? "FALANDO COM O SERVIDOR..." : "ESPERANDO O IP DA REDE...");
        else if (i == 3)
            snprintf(t, (size_t)max, "SERVIDOR %d.%d.%d.%d:%d", l->cfg.servidor[0], l->cfg.servidor[1], l->cfg.servidor[2], l->cfg.servidor[3], l->cfg.porta);
        else if (i == 6) snprintf(t, (size_t)max, "O VOLTA");
        break;
    case LOBBY_LISTA:
        if (i == 0) {
            snprintf(t, (size_t)max, "SALAS  PAGINA %d DE %d  (%d)", l->pagina + 1, l->paginas ? l->paginas : 1, l->total);
            *r = *g = *b = 128;
        } else if (i <= LOBBY_POR_PAGINA) {
            if (l->n_salas == 0 && i == 1) snprintf(t, (size_t)max, "  NENHUMA SALA NESTE FILTRO");
            else if (i - 1 < l->n_salas) {
                const LobbySalaInfo *s = &l->salas[i - 1];
                snprintf(t, (size_t)max, "%s SALA %02d  %d/%d  %-12s%s", i - 1 == l->item ? ">" : " ", s->id + 1, s->jogadores, s->vagas, Situacao(s->situacao),
                         s->senha ? " *" : "");
                if (i - 1 == l->item) Amarelo(r, g, b);
            }
        } else if (i == 4) {
            int n = snprintf(t, (size_t)max, "FILTRO:");
            for (int k = 0; k < LS_SITUACOES && n < max - 14; k++)
                if (l->filtro >> k & 1) n += snprintf(t + n, (size_t)(max - n), " %s", Situacao(k));
        } else if (i == 5) snprintf(t, (size_t)max, "L1/R1 PAG X ENTRA /\\ CRIA [] FILTRO");
        else if (i == 6) {
            if (l->msg[0]) {
                snprintf(t, (size_t)max, "%s", l->msg);
                *r = 128;
                *g = *b = 40;
            } else if (l->canal.rtt >= 0.0f) {
                snprintf(t, (size_t)max, "PING %d MS   (* = COM SENHA)", Lobby_PingMs(l));
                Lobby_CorPing(Lobby_PingMs(l), r, g, b);
            }
        }
        break;
    case LOBBY_FILTROS:
        if (i == 0) {
            snprintf(t, (size_t)max, "FILTROS DA LISTA");
            *r = *g = *b = 128;
        } else if (i - 1 < LS_SITUACOES) {
            snprintf(t, (size_t)max, "%s [%c] %s", i - 1 == l->item ? ">" : " ", l->filtro >> (i - 1) & 1 ? 'X' : ' ', Situacao(i - 1));
            if (i - 1 == l->item) Amarelo(r, g, b);
        } else if (i - 1 == LS_SITUACOES) {
            snprintf(t, (size_t)max, "%s VOLTAR", l->item == LS_SITUACOES ? ">" : " ");
            if (l->item == LS_SITUACOES) Amarelo(r, g, b);
        }
        break;
    case LOBBY_CRIAR: {
        if (i == 0) {
            snprintf(t, (size_t)max, "CRIAR UMA SALA");
            *r = *g = *b = 128;
            break;
        }
        const char *sel = i - 1 == l->item ? ">" : " ";
        if (i == 1) snprintf(t, (size_t)max, "%s VAGAS   %d", sel, l->vagas);
        else if (i == 2) snprintf(t, (size_t)max, "%s SENHA   %s", sel, l->com_senha ? "SIM (4 BOTOES)" : "NAO");
        else if (i == 3) snprintf(t, (size_t)max, "%s CRIAR", sel);
        else if (i == 4) snprintf(t, (size_t)max, "%s VOLTAR", sel);
        else if (i == 6 && l->msg[0]) {
            snprintf(t, (size_t)max, "%s", l->msg);
            *r = 128;
            *g = *b = 40;
        }
        if (i >= 1 && i <= 4 && i - 1 == l->item) Amarelo(r, g, b);
        break;
    }
    case LOBBY_SENHA: {
        static const char *const nb[4] = { "/\\", "O", "X", "[]" };
        if (i == 0) snprintf(t, (size_t)max, "%s", l->criando ? "A SENHA DA SALA NOVA" : "A SENHA DA SALA");
        else if (i == 2) {
            int n = snprintf(t, (size_t)max, "       ");
            for (int k = 0; k < 4; k++) n += snprintf(t + n, (size_t)(max - n), " %s", k < l->senha_n && l->senha_n <= 4 ? nb[l->senha_bot[k]] : (l->senha_n > 4 ? "*" : "_"));
            Amarelo(r, g, b);
        } else if (i == 4) snprintf(t, (size_t)max, "/\\ O X [] - SELECT APAGA");
        else if (i == 6 && l->msg[0]) {
            snprintf(t, (size_t)max, "%s", l->msg);
            *r = 128;
            *g = *b = 40;
        }
        break;
    }
    case LOBBY_ESPERA:
        if (i == 0) {
            snprintf(t, (size_t)max, "SALA %02d  %d/%d  %s", l->sala + 1, l->n_jog, l->vagas_sala, Situacao(l->situacao));
            *r = *g = *b = 128;
        } else if (i <= LOBBY_JOGADORES) {
            int k = i - 1;
            if (k < l->n_jog && l->ids[k] >= 0) {
                int id = l->ids[k];
                snprintf(t, (size_t)max, "%s %-12s %-7s%s", id == l->meu_id ? ">" : " ", Lobby_NomeDe(l, id), (l->prontos >> k & 1) ? "PRONTO" : "",
                         id == l->lider ? " LIDER" : "");
                if (l->prontos >> k & 1) {
                    *r = 40;
                    *g = 128;
                    *b = 40;
                }
                int qtd, item = Lobby_ItemDe(l, id, &qtd);
                if (item > 0 && (s_item_modo & LOBBY_ITEM_TEXTO)) { /* o item do cartão (DT-163; só em 3D, a DT-350, não escreve) */
                    if (qtd > 1) snprintf(t + strlen(t), (size_t)(max - (int)strlen(t)), " [%s x%d]", Lobby_TextoItem(item), qtd);
                    else snprintf(t + strlen(t), (size_t)(max - (int)strlen(t)), " [%s]", Lobby_TextoItem(item));
                }
                if (l->balao.quadros > 0 && l->balao.quem == id) snprintf(t + strlen(t), (size_t)(max - (int)strlen(t)), " \"%s\"", g_LobbyFrases[l->balao.frase]);
            }
        } else if (i == 5) {
            if (l->roda) {
                snprintf(t, (size_t)max, "< %s >  X FALA", g_LobbyFrases[l->roda_item]);
                Amarelo(r, g, b);
            } else snprintf(t, (size_t)max, "%s", l->lider == l->meu_id && l->situacao == LS_ESPERANDO_START ? "START COMECA A PARTIDA" : "START PRONTO  L2 FRASES  O SAI");
        } else if (i == 6) {
            if (l->msg[0]) snprintf(t, (size_t)max, "%s", l->msg);
            else if (l->canal.rtt >= 0.0f) {
                snprintf(t, (size_t)max, "PING %d MS", Lobby_PingMs(l));
                Lobby_CorPing(Lobby_PingMs(l), r, g, b);
            }
        }
        break;
    case LOBBY_ERRO:
        if (i == 1) {
            snprintf(t, (size_t)max, "%s", l->msg);
            *r = 128;
            *g = *b = 40;
        } else if (i == 3) snprintf(t, (size_t)max, "X VOLTA PARA A REDE");
        break;
    default: break;
    }
    return t[0] != 0;
}

/* ------------------------------------------------------------------ o autoteste: um servidor de mentira */

/* O servidor de mentira do teste: 25 salas (a 3 com senha, a 7 cheia), o canal dele, e as respostas como o
 * Ps2RedeServidor.cs (o mesmo protocolo). Os pacotes vão por uma fila em memória, sem perda. */
static struct {
    RedeCanal canal;
    unsigned char fila[32][REDE_PACOTE];
    int n;
    int salas, eu_na_sala, prontos, lider, outro, comecou, erros_senha, cheio, mandou;
    int item_ola, qtd_ola; /* o item do cartão que chegou no OLA (DT-163) */
} s_srv;
static unsigned char s_para_srv[32][REDE_PACOTE];
static int s_n_para_srv;

static int TesteMandar(const unsigned char *b, int n)
{
    if (s_n_para_srv < 32) memcpy(s_para_srv[s_n_para_srv++], b, (size_t)n);
    return 1;
}

static int TesteReceber(unsigned char *b, int max)
{
    if (s_srv.n == 0 || max < REDE_PACOTE) return 0;
    memcpy(b, s_srv.fila[0], REDE_PACOTE);
    memmove(s_srv.fila[0], s_srv.fila[1], (size_t)(s_srv.n - 1) * REDE_PACOTE);
    s_srv.n--;
    return REDE_PACOTE;
}

static void SrvMandar(int tipo, const unsigned char *d, int n, int quadro)
{
    RedePacote p;
    memset(&p, 0, sizeof p);
    p.tipo = (unsigned char)tipo;
    memcpy(p.d, d, (size_t)n);
    if (!Canal_Enviar(&s_srv.canal, &p, tipo != RP_PONG, quadro)) {
        s_srv.cheio++; /* (o servidor de verdade também descarta com a fila cheia) */
        return;
    }
    if (s_srv.n < 32) Rede_Montar(&p, s_srv.fila[s_srv.n++]);
    s_srv.mandou = 1;
}

static void SrvSala(int quadro)
{
    unsigned char d[19];
    memset(d, 0xFF, sizeof d);
    d[0] = 3;
    d[1] = (unsigned char)s_srv.lider;
    d[2] = s_srv.outro >= 0 ? 2 : 1;
    d[3] = 7; /* o jogador do teste é o 7 */
    if (s_srv.outro >= 0) d[4] = (unsigned char)s_srv.outro;
    d[7] = (unsigned char)s_srv.prontos;
    d[8] = s_srv.comecou ? LS_EM_JOGO : (s_srv.outro >= 0 && s_srv.prontos == 3 ? LS_ESPERANDO_START : (s_srv.outro >= 0 ? LS_COM_VAGA : LS_SOZINHO));
    d[9] = 4;
    d[10] = 0;
    SrvMandar(RP_SALA, d, 19, quadro);
}

static void SrvQuadro(int quadro)
{
    int deve_ack = 0;
    s_srv.mandou = 0;
    for (int k = 0; k < s_n_para_srv; k++) {
        RedePacote p;
        if (Rede_Ler(s_para_srv[k], REDE_PACOTE, &p) && p.tipo != RP_ESTADO && p.tipo != RP_PING && p.tipo != RP_PONG) deve_ack = 1;
        if (!Canal_Receber(&s_srv.canal, s_para_srv[k], REDE_PACOTE, &p, quadro)) continue;
        unsigned char d[19];
        memset(d, 0, sizeof d);
        switch (p.tipo) {
        case RP_OLA:
            s_srv.item_ola = p.d[12] | p.d[13] << 8;
            s_srv.qtd_ola = p.d[14] | p.d[15] << 8;
            d[0] = 7;
            d[1] = 25;
            SrvMandar(RP_OLA, d, 2, quadro);
            break;
        case RP_LISTA: {
            /* as 25 salas passam no filtro "sozinho"; com "em jogo", nenhuma */
            int filtro = p.d[1] ? p.d[1] : 1, total = (filtro & 1) ? s_srv.salas : 0, paginas = total ? (total + 2) / 3 : 1;
            int pag = p.d[0] < paginas ? p.d[0] : paginas - 1;
            d[0] = (unsigned char)pag;
            d[1] = (unsigned char)total;
            d[2] = (unsigned char)paginas;
            for (int s = 0; s < 3; s++) {
                int id = pag * 3 + s;
                unsigned char *e = d + 3 + 5 * s;
                if (id >= total) {
                    e[0] = 0xFF;
                    continue;
                }
                e[0] = (unsigned char)id;
                e[1] = (unsigned char)(LS_SOZINHO | (id == 3 ? 0x80 : 0));
                e[2] = 1;
                e[3] = 4;
                e[4] = (unsigned char)(10 + id);
            }
            SrvMandar(RP_LISTA, d, 19, quadro);
            break;
        }
        case RP_ENTRAR:
            d[0] = p.d[0];
            /* a sala 3 tem a senha triângulo, círculo, X, quadrado = 0b00011011 */
            if (p.d[0] == 3 && p.d[1] != 0x1B) d[1] = ++s_srv.erros_senha >= 3 ? RE_BLOQUEADO : RE_SENHA;
            else d[1] = RE_OK;
            SrvMandar(RP_ENTRAR, d, 2, quadro);
            if (d[1] == RE_OK) {
                s_srv.lider = 13;
                s_srv.outro = 13;
                /* os nomes com o item do cartão (DT-163): o do outro (o item 2, 1 unidade) e o meu de volta */
                d[0] = 13;
                memcpy(d + 1, "FAROLEIRO", 9);
                d[13] = 2;
                d[15] = 1;
                SrvMandar(RP_NOME, d, 17, quadro);
                memset(d, 0, sizeof d);
                d[0] = 7;
                memcpy(d + 1, "TESTE", 5);
                d[13] = (unsigned char)s_srv.item_ola;
                d[14] = (unsigned char)(s_srv.item_ola >> 8);
                d[15] = (unsigned char)s_srv.qtd_ola;
                d[16] = (unsigned char)(s_srv.qtd_ola >> 8);
                SrvMandar(RP_NOME, d, 17, quadro);
                SrvSala(quadro);
            }
            break;
        case RP_PRONTO:
            s_srv.prontos = p.d[0] ? (s_srv.prontos | 1) : (s_srv.prontos & ~1);
            SrvSala(quadro);
            break;
        case RP_FRASE:
            d[0] = p.d[0];
            d[1] = 7;
            SrvMandar(RP_FRASE, d, 2, quadro);
            break;
        case RP_COMECAR:
            if (s_srv.lider == 7 && s_srv.prontos == 3) {
                s_srv.comecou = 1;
                d[0] = 0x78;
                d[1] = 0x56;
                d[2] = 0x34;
                d[3] = 0x12;
                SrvMandar(RP_COMECAR, d, 4, quadro);
                SrvSala(quadro);
            }
            break;
        default: break;
        }
    }
    if (deve_ack && !s_srv.mandou) SrvMandar(RP_PONG, (const unsigned char *)"", 0, quadro);
    s_n_para_srv = 0;
}

/* um quadro do teste: o botão apertado (e solto no quadro seguinte), o servidor responde; os laços do roteiro param no
 * LIMITE (um erro no lobby não pode travar o jogo no gate) */
#define LIMITE 20000
static int s_q;
static void Aperta(Lobby *l, u32 b)
{
    Lobby_Quadro(l, b, s_q++);
    SrvQuadro(s_q);
    Lobby_Quadro(l, 0, s_q++);
    SrvQuadro(s_q);
}

static void Espera(Lobby *l, int n)
{
    for (int k = 0; k < n; k++) {
        Lobby_Quadro(l, 0, s_q++);
        SrvQuadro(s_q);
    }
}

int Lobby_Teste(char *msg, int max)
{
    static Lobby l;
    memset(&s_srv, 0, sizeof s_srv);
    Canal_Iniciar(&s_srv.canal);
    s_srv.salas = 25;
    s_srv.outro = -1;
    s_n_para_srv = 0;
    s_q = 1;
    int erros = 0;
    RedeCfg cfg;
    Rede_CfgPadrao(&cfg);
    Lobby_Abrir(&l, &cfg, TesteMandar, TesteReceber);
    /* o item do cartão (DT-163): o meu é o 300 (3 unidades, sem nome dado: "ITEM 300"); o 2 do outro tem nome */
    l.meu_item = 300;
    l.meu_item_qtd = 3;
    Lobby_NomeItem(0, 0);
    Lobby_NomeItem(2, "FUSIVEL");
    Espera(&l, 1); /* (o botão que já estava apertado ao abrir não conta) */
    /* o teclado: o servidor 192.0.2.252 escrito letra a letra (o cursor começa nos números, a linha de baixo) */
    int it[C_CAMPOS], n = Itens(&l, it), k_srv = 0;
    for (int k = 0; k < n; k++)
        if (it[k] == C_SERVIDOR) k_srv = k;
    for (int k = 0; k < k_srv; k++) Aperta(&l, PAD_DOWN);
    Aperta(&l, PAD_CROSS);
    int teclado = l.estado == LOBBY_TECLADO;
    static const char ip[] = "192.0.2.252";
    for (const char *c = ip; *c; c++) {
        int alvo = -1;
        for (int t = 0; t < TECLAS; t++)
            if (s_teclas[t / 10][t % 10] == *c) alvo = t;
        while (l.tecla / 10 != alvo / 10 && s_q < LIMITE) Aperta(&l, PAD_DOWN);
        while (l.tecla % 10 != alvo % 10 && s_q < LIMITE) Aperta(&l, PAD_RIGHT);
        Aperta(&l, PAD_CROSS);
    }
    Aperta(&l, PAD_SQUARE); /* apaga o último 2 e escreve de novo */
    Aperta(&l, PAD_CROSS);
    Aperta(&l, PAD_START);
    int escreveu = teclado && l.estado == LOBBY_REDE && l.cfg.servidor[0] == 10 && l.cfg.servidor[3] == 252 && l.salvar_cfg;
    erros += !escreveu;
    /* o CONECTAR: a rede (de mentira) pronta, o OLA, a lista */
    while (it[l.item] != C_CONECTAR && s_q < LIMITE) Aperta(&l, PAD_DOWN);
    Aperta(&l, PAD_CROSS);
    erros += l.estado != LOBBY_LIGANDO || !l.ligar_rede;
    l.rede = REDE_PRONTA;
    Espera(&l, 6);
    int conectou = l.estado == LOBBY_LISTA && l.meu_id == 7 && l.total == 25 && l.paginas == 9 && l.n_salas == 3;
    erros += !conectou;
    /* L1 na 1ª página não anda; R1 até a última: 9 páginas, a última com 1 sala; R1 de novo não passa */
    Aperta(&l, PAD_L1);
    int pag0 = l.pagina;
    for (int k = 0; k < 10; k++) {
        Aperta(&l, PAD_R1);
        Espera(&l, 2);
    }
    int ultima = l.pagina == 8 && l.n_salas == 1 && l.salas[0].id == 24;
    char linha[96];
    int x, y, r, g, b;
    Lobby_Linha(&l, 0, linha, sizeof linha, &x, &y, &r, &g, &b);
    int texto_pag = strstr(linha, "PAGINA 9 DE 9") != 0;
    erros += pag0 != 0 || !ultima || !texto_pag;
    /* o filtro "em jogo" sozinho: nenhuma sala; de volta ao padrão (o último ligado não desliga) */
    Aperta(&l, PAD_SQUARE);
    Aperta(&l, PAD_CROSS); /* o "sozinho" é o único: fica */
    int um_fica = l.filtro == 1 << LS_SOZINHO;
    for (int k = 0; k < 3; k++) Aperta(&l, PAD_DOWN);
    Aperta(&l, PAD_CROSS); /* liga o "em jogo" */
    for (int k = 0; k < 3; k++) Aperta(&l, PAD_UP);
    Aperta(&l, PAD_CROSS); /* tira o "sozinho" */
    int so_em_jogo = um_fica && l.filtro == 1 << LS_EM_JOGO;
    for (int k = 0; k < 5; k++) Aperta(&l, PAD_DOWN);
    Aperta(&l, PAD_CROSS); /* voltar */
    Espera(&l, 2);
    int vazia = l.estado == LOBBY_LISTA && l.total == 0 && l.n_salas == 0;
    Lobby_Linha(&l, 1, linha, sizeof linha, &x, &y, &r, &g, &b);
    vazia = vazia && strstr(linha, "NENHUMA SALA") != 0;
    Aperta(&l, PAD_SQUARE);
    Aperta(&l, PAD_CROSS); /* liga o "sozinho" */
    for (int k = 0; k < 3; k++) Aperta(&l, PAD_DOWN);
    Aperta(&l, PAD_CROSS); /* desliga o "em jogo" */
    for (int k = 0; k < 2; k++) Aperta(&l, PAD_DOWN);
    Aperta(&l, PAD_CROSS); /* voltar */
    Espera(&l, 2);
    erros += !so_em_jogo || !vazia || l.total != 25;
    /* a "SALA 04" (a 1ª da página 2) tem senha: duas erradas, a certa */
    Aperta(&l, PAD_R1);
    Espera(&l, 2);
    Aperta(&l, PAD_CROSS);
    int pediu_senha = l.estado == LOBBY_SENHA;
    for (int tentativa = 0; tentativa < 2; tentativa++) {
        Aperta(&l, PAD_CROSS);
        Aperta(&l, PAD_CROSS);
        Aperta(&l, PAD_CROSS);
        Aperta(&l, PAD_CROSS);
        Espera(&l, 3);
    }
    int errou = l.estado == LOBBY_SENHA && l.resposta == RE_SENHA && strstr(l.msg, "SENHA ERRADA") != 0;
    Aperta(&l, PAD_TRIANGLE);
    Aperta(&l, PAD_CIRCLE);
    Aperta(&l, PAD_CROSS);
    Aperta(&l, PAD_SQUARE);
    Espera(&l, 3);
    int entrou = s_srv.cheio == 0 && l.estado == LOBBY_ESPERA && l.sala == 3 && l.n_jog == 2 && l.lider == 13 && strcmp(Lobby_NomeDe(&l, 13), "FAROLEIRO") == 0;
    erros += !pediu_senha || !errou || !entrou;
    /* o item do cartão de cada um na sala de espera: o do outro com o nome do jogo, o meu com a quantidade */
    char l_eu[96], l_outro[96];
    Lobby_Linha(&l, 1, l_eu, sizeof l_eu, &x, &y, &r, &g, &b);
    Lobby_Linha(&l, 2, l_outro, sizeof l_outro, &x, &y, &r, &g, &b);
    int itens = s_srv.item_ola == 300 && s_srv.qtd_ola == 3 && strstr(l_eu, "[ITEM 300 x3]") != 0 && strstr(l_outro, "FAROLEIRO") != 0 &&
                strstr(l_outro, "[FUSIVEL]") != 0 && l.item_chegou == 14;
    erros += !itens;
    char diag[120];
    snprintf(diag, sizeof diag, "NAO entrou (pediu %d errou %d est %s sala %d n %d lider %d nome %.12s, fila cheia %d)", pediu_senha, errou, Lobby_Nome(l.estado),
             l.sala, l.n_jog, l.lider, Lobby_NomeDe(&l, 13), s_srv.cheio);
    /* a sala de espera: a frase pela roda, o pronto pelo Start */
    Aperta(&l, PAD_L2);
    Aperta(&l, PAD_RIGHT);
    Aperta(&l, PAD_CROSS);
    Espera(&l, 3);
    int falou = l.balao.quadros > 0 && l.balao.frase == 1 && l.balao.quem == 7 && l.frase_ouvida == 2;
    Aperta(&l, PAD_START);
    Espera(&l, 3);
    int pronto = l.eu_pronto && (l.prontos & 1);
    /* o outro também pronto e o líder sai: o jogador do teste vira o líder e começa com o Start */
    s_srv.prontos = 3;
    s_srv.lider = 7;
    SrvSala(s_q);
    Espera(&l, 3);
    Lobby_Linha(&l, 5, linha, sizeof linha, &x, &y, &r, &g, &b);
    int pode = l.lider == 7 && l.situacao == LS_ESPERANDO_START && strstr(linha, "START COMECA") != 0;
    Aperta(&l, PAD_START);
    Espera(&l, 3);
    int comecou = l.estado == LOBBY_JOGO && l.comecou && l.semente == 0x12345678u;
    erros += !falou || !pronto || !pode || !comecou;
    if (s_q >= LIMITE) {
        snprintf(msg, (size_t)max, "o roteiro passou de %d quadros (parado em %s, item %d, tecla %d, \"%s\")", LIMITE, Lobby_Nome(l.estado), l.item, l.tecla, l.edit);
        return 0;
    }
    /* o ping colorido (verde < 40 ms, amarelo de 40 a 80, vermelho > 80) e o cabo que sai na partida */
    int r1, g1, b1, r2, g2, b2, r3, g3, b3;
    Lobby_CorPing(30, &r1, &g1, &b1);
    Lobby_CorPing(60, &r2, &g2, &b2);
    Lobby_CorPing(120, &r3, &g3, &b3);
    int cores = r1 == 40 && g1 == 128 && r2 == 128 && g2 == 128 && r3 == 128 && g3 == 40;
    l.rede = REDE_SEM_CABO;
    Espera(&l, 1);
    int cabo = l.estado == LOBBY_ERRO && strstr(l.msg, "CABO") != 0;
    erros += !cores || !cabo;
    if (!cores || !cabo) {
        snprintf(msg, (size_t)max, "o ping colorido %s; o cabo que saiu %s", cores ? "ok" : "ERRADO", cabo ? "virou o aviso" : "NAO avisou");
        return 0;
    }
    Lobby_NomeItem(0, 0);
    snprintf(msg, (size_t)max, "teclado %s; 25 salas em %d paginas (L1/R1); filtro vazio %s; senha errada 2x e a certa %s; item do cartao %s; frase %s, pronto %s, lider %s, comecou %s (%d quadros)",
             escreveu ? "escreveu 192.0.2.252" : "ERROU", l.paginas, vazia ? "ok" : "ERRO", entrou ? "entrou" : diag,
             itens ? "ok" : "ERRO", falou ? "ok" : "ERRO", pronto ? "ok" : "ERRO", pode ? "ok" : "ERRO",
             comecou ? "ok" : "NAO", s_q);
    return erros == 0;
}

/* o índice do campo na lista de itens de agora (-1 se não está) */
static int IndiceDe(const Lobby *l, int campo)
{
    int it[C_CAMPOS], n = Itens(l, it);
    for (int k = 0; k < n; k++)
        if (it[k] == campo) return k;
    return -1;
}

/* anda com o cursor até o campo (pelo direcional, como o jogador) */
static void IrAo(Lobby *l, int campo)
{
    int alvo = IndiceDe(l, campo);
    while (alvo >= 0 && l->item < alvo && s_q < LIMITE) Aperta(l, PAD_DOWN);
    while (alvo >= 0 && l->item > alvo && s_q < LIMITE) Aperta(l, PAD_UP);
}

/* a linha da tela que tem o texto (as 8 primeiras) */
static int TemLinha(const Lobby *l, const char *texto)
{
    char t[80];
    for (int i = 0; i < 8; i++) {
        int x = 0, y = 0, r = 0, g = 0, b = 0;
        t[0] = 0;
        Lobby_Linha(l, i, t, sizeof t, &x, &y, &r, &g, &b);
        if (strstr(t, texto)) return 1;
    }
    return 0;
}

int Lobby_TesteRede(char *msg, int max)
{
    static Lobby l;
    memset(&s_srv, 0, sizeof s_srv);
    Canal_Iniciar(&s_srv.canal);
    s_n_para_srv = 0;
    s_q = 1;
    int erros = 0;
    RedeCfg cfg;
    Rede_CfgPadrao(&cfg);
    Lobby_Abrir(&l, &cfg, TesteMandar, TesteReceber);
    Espera(&l, 1);
    int it[C_CAMPOS];
    /* com o DHCP: sem os 5 campos do IP fixo; desligado: com eles (o IP, a máscara, o roteador e os 2 DNS) */
    int n_dhcp = Itens(&l, it);
    IrAo(&l, C_DHCP);
    Aperta(&l, PAD_CROSS);
    int n_fixo = Itens(&l, it);
    int campos_ok = l.cfg.dhcp == 0 && n_fixo == n_dhcp + 5 && IndiceDe(&l, C_DNS) > 0 && IndiceDe(&l, C_DNS2) > 0;
    erros += !campos_ok;
    /* a velocidade: direita 2 vezes (10 FULL), esquerda 1 (10), e a linha na tela */
    IrAo(&l, C_VELOCIDADE);
    Aperta(&l, PAD_RIGHT);
    Aperta(&l, PAD_RIGHT);
    int v2 = l.cfg.velocidade;
    Aperta(&l, PAD_LEFT);
    int vel_ok = v2 == REDE_VEL_10_FULL && l.cfg.velocidade == REDE_VEL_10 && TemLinha(&l, "VELOCIDADE < 10 >") && l.salvar_cfg;
    erros += !vel_ok;
    /* o DNS: o 300 recusado (fica no teclado com o aviso), o 1.1.1.1 aceito, e o vazio aceito (nenhum) */
    IrAo(&l, C_DNS);
    Aperta(&l, PAD_CROSS);
    int no_teclado = l.estado == LOBBY_TECLADO && l.campo == C_DNS;
    snprintf(l.edit, sizeof l.edit, "300.1.1.1");
    Aperta(&l, PAD_START);
    int recusou = l.estado == LOBBY_TECLADO && l.cfg.dns[0] == 0;
    snprintf(l.edit, sizeof l.edit, "1.1.1.1");
    Aperta(&l, PAD_START);
    int aceitou = l.estado == LOBBY_REDE && l.cfg.dns[0] == 1 && l.cfg.dns[3] == 1 && TemLinha(&l, "DNS        1.1.1.1");
    Aperta(&l, PAD_CROSS);
    l.edit[0] = 0;
    Aperta(&l, PAD_START);
    int vazio = l.estado == LOBBY_REDE && l.cfg.dns[0] == 0 && TemLinha(&l, "(NENHUM)");
    int dns_ok = no_teclado && recusou && aceitou && vazio;
    erros += !dns_ok;
    /* o TESTAR: pede a rede ao main.c (ligar_rede) e mostra o resultado sem sair da tela */
    IrAo(&l, C_TESTAR);
    l.ligar_rede = 0;
    l.rede = REDE_ESPERANDO_IP;
    Aperta(&l, PAD_CROSS);
    int pediu = l.ligar_rede == 1 && l.testando && strstr(l.msg, "TESTANDO") != NULL;
    l.rede = REDE_SEM_PLACA;
    Espera(&l, 1);
    int sem_placa = !l.testando && strstr(l.msg, "SEM O ADAPTADOR") != NULL && l.estado == LOBBY_REDE;
    /* de novo, como o main.c faz: o Rede_Ligar do pedido muda o estado antes do quadro da tela (esperando o IP) */
    l.rede = REDE_ESPERANDO_IP;
    Aperta(&l, PAD_CROSS);
    l.rede = REDE_PRONTA;
    Espera(&l, 1);
    int pronta = !l.testando && strncmp(l.msg, "OK: IP ", 7) == 0 && strstr(l.msg, "DNS ") != NULL;
    int testar_ok = pediu && sem_placa && pronta;
    erros += !testar_ok;
    snprintf(msg, (size_t)max, "campos com DHCP %d, com o IP fixo %d (os 2 DNS); velocidade %s (10 FULL e de volta 10); DNS 300 %s, 1.1.1.1 %s, vazio %s; "
             "TESTAR %s, sem placa %s, pronta \"%s\"",
             n_dhcp, n_fixo, vel_ok ? "certa" : "ERRADA", recusou ? "recusado" : "ACEITO", aceitou ? "aceito" : "RECUSADO", vazio ? "nenhum" : "ERRADO",
             pediu ? "pediu a rede" : "NAO PEDIU", sem_placa ? "avisou" : "NAO AVISOU", l.msg);
    return erros == 0;
}
