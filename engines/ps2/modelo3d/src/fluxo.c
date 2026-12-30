#include "fluxo.h"
#include "icone_ia.h"
#include "idioma.h"
#ifndef JOGO_VERSAO
#define JOGO_VERSAO "" /* ED5: o Makefile passa o commit (git describe) */
#endif

#include <stdio.h>
#include <string.h>
#include <libpad.h>

static void Fluxo_Opcoes_Padrao(FluxoOpcoes *op)
{
    op->musica = 80;
    op->efeitos = 80;
    op->vibracao = 1;
    op->tela_larga = 0;
    op->tela_x = 0;
    op->tela_y = 0;
    op->brilho = 0;
    op->dificuldade = 1;
    op->legendas = 1;
    op->idioma = 0;
    op->mono = 0;
    op->texto = 1;
    op->mira_auto = 0;
    op->botoes = 0;
    op->pausa_solto = 1;
    op->video = 0;
    op->voz = 100;
    op->cam_inverter = 0;
    op->cam_sens = 5;
}

void Fluxo_Iniciar(Fluxo *f, int tem_save, const FluxoOpcoes *op)
{
    memset(f, 0, sizeof *f);
    f->estado = FLUXO_TITULO;
    f->tem_save = tem_save;
    if (op) f->op = *op;
    else Fluxo_Opcoes_Padrao(&f->op);
    f->opcoes_mudaram = 1;
    f->antes = 0xFFFFFFFFu; /* o que já estava apertado no começo não conta */
}

const char *Fluxo_Nome(int e)
{
    static const char *const n[] = { "TITULO", "MENU", "OPCOES", "CARREGANDO", "JOGO", "ONLINE" };
    return e >= 0 && e <= FLUXO_ONLINE ? n[e] : "?";
}

static void Ir(Fluxo *f, int estado, int item)
{
    f->estado = estado;
    f->item = item;
    f->quadros = 0;
}

enum { M_COMECAR, M_CONTINUAR, M_ONLINE, M_OPCOES, M_ITENS };

/* o item aparece e escolhe: o Continuar só com save, o Jogar online só com o online */
static int Ativo(const Fluxo *f, int item) { return (item != M_CONTINUAR || f->tem_save) && (item != M_ONLINE || f->online); }
static int Visivel(const Fluxo *f, int item) { return item != M_ONLINE || f->online; }
enum { O_MUSICA, O_EFEITOS, O_VOZ, O_VIBRACAO, O_LARGA, O_X, O_Y, O_BRILHO, O_DIFICULDADE, O_LEGENDAS, O_IDIOMA, O_MONO, O_TEXTO,
       O_MIRA, O_CAM_INV, O_CAM_SENS, O_BOTOES, O_PAUSA_SOLTO, O_VIDEO, O_VOLTAR, O_ITENS };
#define O_JANELA 7 /* as linhas de texto do menu (0..6): a lista rola em volta do item escolhido */

static int Limita(int v, int a, int b) { return v < a ? a : (v > b ? b : v); }

/* o próximo idioma registrado no sentido d (o português, o 0, sempre existe; os sem nome são pulados) */
static int ProximoIdioma(int atual, int d)
{
    for (int k = 1; k <= IDIOMA_MAX; k++) {
        int id = ((atual + d * k) % IDIOMA_MAX + IDIOMA_MAX) % IDIOMA_MAX;
        if (id == 0 || Idioma_Nome(id)[0]) return id;
    }
    return 0;
}

int Fluxo_Quadro(Fluxo *f, u32 botoes)
{
    u32 novos = botoes & ~f->antes;
    f->antes = botoes;
    f->quadros++;
    switch (f->estado) {
    case FLUXO_TITULO:
        if (novos & (PAD_START | PAD_CROSS)) Ir(f, FLUXO_MENU, f->tem_save ? M_CONTINUAR : M_COMECAR);
        break;
    case FLUXO_MENU:
        if (novos & PAD_DOWN) {
            do f->item = (f->item + 1) % M_ITENS;
            while (!Ativo(f, f->item));
        }
        if (novos & PAD_UP) {
            do f->item = (f->item + M_ITENS - 1) % M_ITENS;
            while (!Ativo(f, f->item));
        }
        if (novos & (PAD_CROSS | PAD_START)) {
            if (f->item == M_OPCOES) Ir(f, FLUXO_OPCOES, O_MUSICA);
            else if (f->item == M_ONLINE) Ir(f, FLUXO_ONLINE, 0);
            else {
                f->pediu = f->item == M_CONTINUAR ? FLUXO_CONTINUAR : FLUXO_COMECAR;
                f->progresso = 0;
                Ir(f, FLUXO_CARREGANDO, 0);
            }
        } else if (novos & (PAD_CIRCLE | PAD_TRIANGLE)) Ir(f, FLUXO_TITULO, 0);
        break;
    case FLUXO_OPCOES: {
        /* o 480p em teste: o X confirma; sem confirmar em 10 s (ou saindo das opções), volta ao 480i */
        if (f->video_teste > 0) {
            if (novos & PAD_CROSS) {
                f->video_teste = 0;
                novos &= ~PAD_CROSS;
            } else if (--f->video_teste == 0 || (novos & (PAD_CIRCLE | PAD_TRIANGLE))) {
                f->video_teste = 0;
                f->op.video = 0;
                f->opcoes_mudaram = 1;
            }
        }
        if (novos & PAD_DOWN) f->item = (f->item + 1) % O_ITENS;
        if (novos & PAD_UP) f->item = (f->item + O_ITENS - 1) % O_ITENS;
        int d = (novos & PAD_RIGHT) ? 1 : ((novos & PAD_LEFT) ? -1 : 0);
        if (d) {
            FluxoOpcoes *o = &f->op;
            switch (f->item) {
            case O_MUSICA: o->musica = Limita(o->musica + 10 * d, 0, 100); break;
            case O_EFEITOS: o->efeitos = Limita(o->efeitos + 10 * d, 0, 100); break;
            case O_VOZ: o->voz = Limita(o->voz + 10 * d, 0, 100); break;
            case O_CAM_INV: o->cam_inverter = !o->cam_inverter; break;
            case O_CAM_SENS: o->cam_sens = Limita(o->cam_sens + d, 1, 10); break;
            case O_VIBRACAO: o->vibracao = !o->vibracao; break;
            case O_LARGA: o->tela_larga = (o->tela_larga + 3 + d) % 3; break;
            case O_X: o->tela_x = Limita(o->tela_x + 2 * d, -32, 32); break;
            case O_Y: o->tela_y = Limita(o->tela_y + 2 * d, -32, 32); break;
            case O_BRILHO: o->brilho = Limita(o->brilho + d, -5, 5); break;
            case O_DIFICULDADE: o->dificuldade = Limita(o->dificuldade + d, 0, 2); break;
            case O_LEGENDAS: o->legendas = !o->legendas; break;
            case O_IDIOMA: o->idioma = ProximoIdioma(o->idioma, d); break;
            case O_MONO: o->mono = !o->mono; break;
            case O_TEXTO: o->texto = Limita(o->texto + d, 0, 2); break;
            case O_MIRA: o->mira_auto = !o->mira_auto; break;
            case O_BOTOES: o->botoes = !o->botoes; break;
            case O_PAUSA_SOLTO: o->pausa_solto = !o->pausa_solto; break;
            case O_VIDEO:
                o->video = !o->video;
                f->video_teste = o->video ? FLUXO_VIDEO_TESTE : 0; /* para o 480p: em teste até o X */
                break;
            default: break;
            }
            if (f->item != O_VOLTAR) f->opcoes_mudaram = 1;
        }
        if ((novos & (PAD_CIRCLE | PAD_TRIANGLE)) || ((novos & PAD_CROSS) && f->item == O_VOLTAR)) {
            f->salvar_opcoes = 1;
            Ir(f, FLUXO_MENU, M_OPCOES);
        }
        break;
    }
    case FLUXO_CARREGANDO:
    case FLUXO_JOGO:
    default:
        break;
    }
    return f->estado;
}

void Fluxo_Pronto(Fluxo *f)
{
    f->progresso = 100;
    Ir(f, FLUXO_JOGO, 0);
}

void Fluxo_OnlineVoltou(Fluxo *f) { Ir(f, FLUXO_MENU, M_ONLINE); }

void Fluxo_OnlineComecou(Fluxo *f)
{
    f->pediu = FLUXO_PARTIDA_ONLINE;
    f->progresso = 0;
    Ir(f, FLUXO_CARREGANDO, 0);
}

int Fluxo_Linha(const Fluxo *f, int i, char *t, int max, int *x, int *y, int *r, int *g, int *b)
{
    /* (as linhas 0..6: a 7 é da engine) */
    *x = 200;
    *y = 120 + 28 * i;
    *r = *g = *b = 110;
    t[0] = 0;
    switch (f->estado) {
    case FLUXO_TITULO:
        if (i == 0) {
            snprintf(t, (size_t)max, "%s", g_TituloJogo); /* o nome do jogo (icone_ia.c, do ps2projeto.json) */
            *y = 140;
            *r = *g = *b = 128;
        } else if (i == 1 && (f->quadros / 30) % 2 == 0) { /* pisca: meio segundo aceso, meio apagado */
            snprintf(t, (size_t)max, "APERTE START");
            *y = 300;
        } else if (i == 2 && JOGO_VERSAO[0]) { /* ED5 (21/11): a versão do código, para saber qual disco rodou */
            snprintf(t, (size_t)max, "%s", JOGO_VERSAO);
            *x = 20;
            *y = 420;
            *r = *g = *b = 60;
        }
        break;
    case FLUXO_MENU: {
        static const char *const nomes[M_ITENS] = { "NOVO JOGO", "CONTINUAR", "JOGAR ONLINE / MULTIPLAYER", "OPCOES" };
        /* a linha i é o i-ésimo item visível (o Jogar online só aparece no jogo com o online) */
        int item = -1;
        for (int k = 0, v = 0; k < M_ITENS; k++)
            if (Visivel(f, k) && v++ == i) item = k;
        if (item >= 0) {
            snprintf(t, (size_t)max, "%s %s", item == f->item ? ">" : " ", nomes[item]);
            if (!Ativo(f, item)) *r = *g = *b = 50;
            else if (item == f->item) {
                *r = *g = 128;
                *b = 40;
            }
        }
        break;
    }
    case FLUXO_OPCOES: {
        const FluxoOpcoes *o = &f->op;
        static const char *const larga[3] = { "DA TV", "16:9", "4:3" };
        static const char *const dific[3] = { "FACIL", "NORMAL", "DIFICIL" };
        static const char *const ritmo[3] = { "LENTO", "NORMAL", "RAPIDO" };
        /* a janela de O_JANELA linhas em volta do escolhido (07/11: mais itens que as linhas de texto) */
        int primeiro = f->item - O_JANELA / 2;
        if (primeiro > O_ITENS - O_JANELA) primeiro = O_ITENS - O_JANELA;
        if (primeiro < 0) primeiro = 0;
        int linha = i;
        if (i >= O_JANELA) break;
        i += primeiro;
        const char *sel = i == f->item ? ">" : " ";
        switch (i) {
        case O_MUSICA: snprintf(t, (size_t)max, "%s MUSICA      %3d", sel, o->musica); break;
        case O_EFEITOS: snprintf(t, (size_t)max, "%s EFEITOS     %3d", sel, o->efeitos); break;
        case O_VOZ: snprintf(t, (size_t)max, "%s VOZ         %3d", sel, o->voz); break;
        case O_CAM_INV: snprintf(t, (size_t)max, "%s CAMERA      %s", sel, o->cam_inverter ? "INVERTIDA" : "NORMAL"); break;
        case O_CAM_SENS: snprintf(t, (size_t)max, "%s SENSIBILIDADE %2d", sel, o->cam_sens); break;
        case O_VIBRACAO: snprintf(t, (size_t)max, "%s VIBRACAO    %s", sel, o->vibracao ? "SIM" : "NAO"); break;
        case O_LARGA: snprintf(t, (size_t)max, "%s TELA        %s", sel, larga[o->tela_larga]); break;
        case O_X: snprintf(t, (size_t)max, "%s POSICAO X   %+d", sel, o->tela_x); break;
        case O_Y: snprintf(t, (size_t)max, "%s POSICAO Y   %+d", sel, o->tela_y); break;
        case O_BRILHO: snprintf(t, (size_t)max, "%s BRILHO      %+d", sel, o->brilho); break;
        case O_DIFICULDADE: snprintf(t, (size_t)max, "%s DIFICULDADE %s", sel, dific[o->dificuldade % 3]); break;
        case O_LEGENDAS: snprintf(t, (size_t)max, "%s LEGENDAS    %s", sel, o->legendas ? "SIM" : "NAO"); break;
        case O_IDIOMA: snprintf(t, (size_t)max, "%s IDIOMA      %s", sel, o->idioma ? Idioma_Nome(o->idioma) : "PORTUGUES"); break;
        case O_MONO: snprintf(t, (size_t)max, "%s SOM         %s", sel, o->mono ? "MONO" : "ESTEREO"); break;
        case O_TEXTO: snprintf(t, (size_t)max, "%s TEXTO       %s", sel, ritmo[o->texto % 3]); break;
        case O_MIRA: snprintf(t, (size_t)max, "%s MIRA AUTO   %s", sel, o->mira_auto ? "SIM" : "NAO"); break;
        case O_BOTOES: snprintf(t, (size_t)max, "%s CONFIRMAR   %s", sel, o->botoes ? "BOLA" : "X"); break;
        case O_PAUSA_SOLTO: snprintf(t, (size_t)max, "%s PAUSA SEM CONTROLE %s", sel, o->pausa_solto ? "SIM" : "NAO"); break;
        case O_VIDEO:
            if (f->video_teste > 0) snprintf(t, (size_t)max, "%s X MANTEM O 480P (VOLTA EM %d S)", sel, (f->video_teste + 59) / 60);
            else snprintf(t, (size_t)max, "%s VIDEO       %s", sel, o->video ? "TV MODERNA 480P" : "TV DE TUBO 480I");
            break;
        case O_VOLTAR: snprintf(t, (size_t)max, "%s VOLTAR", sel); break;
        default: break;
        }
        *x = 160;
        *y = 80 + 32 * linha;
        if (i == f->item) {
            *r = *g = 128;
            *b = 40;
        }
        break;
    }
    case FLUXO_CARREGANDO:
        if (i == 0) {
            /* a barra: 20 casas, cheias pela fração do que já carregou */
            char barra[21];
            int cheias = f->progresso * 20 / 100;
            for (int k = 0; k < 20; k++) barra[k] = k < cheias ? '#' : '.';
            barra[20] = 0;
            snprintf(t, (size_t)max, "CARREGANDO [%s] %d%%", barra, f->progresso);
            *x = 120;
            *y = 360;
        }
        break;
    default:
        break;
    }
    return t[0] != 0;
}

u32 Fluxo_RoteiroTeste(int quadro)
{
    /* o título aparece; Start; no menu (sem save) desce para Opções; entra; música +10; sobe uma vez (dá a volta até o
     * Voltar, o último: vale com qualquer número de itens, 07/11); sai; sobe para o Começar; entra. Um botão por quadro
     * marcado (segurado 2 quadros) */
    static const struct {
        int q;
        u32 b;
    } r[] = { { 40, PAD_START }, { 60, PAD_DOWN }, { 70, PAD_CROSS }, { 80, PAD_RIGHT }, { 90, PAD_UP }, { 125, PAD_CROSS }, { 140, PAD_UP }, { 150, PAD_CROSS } };
    for (unsigned k = 0; k < sizeof r / sizeof r[0]; k++)
        if (quadro >= r[k].q && quadro < r[k].q + 2) return r[k].b;
    return 0;
}

/* solta e aperta (um botão novo) */
static void Passo(Fluxo *f, u32 b)
{
    Fluxo_Quadro(f, 0);
    Fluxo_Quadro(f, b);
}

int Fluxo_Teste(char *msg, int max)
{
    Fluxo f;
    Fluxo_Iniciar(&f, 0, 0);
    int erros = 0, q;
    char caminho[160] = "";
    for (q = 0; q < 200; q++) {
        u32 b = Fluxo_RoteiroTeste(q);
        int antes = f.estado;
        Fluxo_Quadro(&f, b);
        if (f.estado != antes) {
            size_t l = strlen(caminho);
            snprintf(caminho + l, sizeof caminho - l, "%s%s", l ? ">" : "", Fluxo_Nome(f.estado));
        }
        if (f.estado == FLUXO_CARREGANDO) Fluxo_Pronto(&f);
    }
    if (f.estado != FLUXO_JOGO || f.pediu != FLUXO_COMECAR) erros++;
    if (f.op.musica != 90 || !f.salvar_opcoes) erros++;
    if (strcmp(caminho, "MENU>OPCOES>MENU>CARREGANDO") != 0) erros++;
    /* com save: o menu começa no Continuar, e o X continua */
    Fluxo g;
    Fluxo_Iniciar(&g, 1, 0);
    Fluxo_Quadro(&g, 0);
    Fluxo_Quadro(&g, PAD_START);
    int item_inicial = g.item;
    Passo(&g, PAD_CROSS);
    if (item_inicial != M_CONTINUAR || g.estado != FLUXO_CARREGANDO || g.pediu != FLUXO_CONTINUAR) erros++;
    /* as opções no limite: a música não passa de 100 nem a posição de 32 */
    Fluxo h;
    Fluxo_Iniciar(&h, 0, 0);
    h.estado = FLUXO_OPCOES;
    h.item = O_MUSICA;
    for (int k = 0; k < 5; k++) Passo(&h, PAD_RIGHT);
    h.item = O_X;
    for (int k = 0; k < 40; k++) Passo(&h, PAD_LEFT);
    h.item = O_BRILHO;
    for (int k = 0; k < 9; k++) Passo(&h, PAD_RIGHT);
    h.item = O_DIFICULDADE;
    for (int k = 0; k < 4; k++) Passo(&h, PAD_LEFT);
    /* 09/11: os itens novos (o texto não passa do rápido; o idioma sem tabela fica no português; os de liga e desliga) */
    h.item = O_TEXTO;
    for (int k = 0; k < 4; k++) Passo(&h, PAD_RIGHT);
    h.item = O_IDIOMA;
    Passo(&h, PAD_RIGHT);
    h.item = O_MONO;
    Passo(&h, PAD_RIGHT);
    h.item = O_BOTOES;
    Passo(&h, PAD_LEFT);
    h.item = O_PAUSA_SOLTO;
    Passo(&h, PAD_RIGHT);
    /* 21/11 (ED1, ED2): a voz não passa de 100, a sensibilidade fica de 1 a 10, o inverter liga */
    h.item = O_VOZ;
    for (int k = 0; k < 3; k++) Passo(&h, PAD_RIGHT);
    h.item = O_CAM_SENS;
    for (int k = 0; k < 12; k++) Passo(&h, PAD_LEFT);
    h.item = O_CAM_INV;
    Passo(&h, PAD_RIGHT);
    int novos_ok = h.op.texto == 2 && (h.op.idioma == 0 || Idioma_Nome(h.op.idioma)[0]) && h.op.mono == 1 && h.op.botoes == 1 &&
                   h.op.pausa_solto == 0 && h.op.voz == 100 && h.op.cam_sens == 1 && h.op.cam_inverter == 1;
    if (!novos_ok) erros++;
    h.item = O_MUSICA;
    int lim_ok = h.op.musica == 100 && h.op.tela_x == -32 && h.op.brilho == 5 && h.op.dificuldade == 0;
    if (!lim_ok) erros++;
    char t[64];
    int x, y, r, gg, b;
    int linhas = 0;
    for (int i = 0; i < 8; i++) linhas += Fluxo_Linha(&h, i, t, sizeof t, &x, &y, &r, &gg, &b);
    if (linhas != 7) erros++;
    /* com o online (item 50d): o Jogar online entre o Continuar e as Opções; sem save, o direcional vai do Começar a ele */
    Fluxo o;
    Fluxo_Iniciar(&o, 0, 0);
    o.online = 1;
    Fluxo_Quadro(&o, 0);
    Fluxo_Quadro(&o, PAD_START);
    Passo(&o, PAD_DOWN);
    int no_online = o.item == M_ONLINE;
    Passo(&o, PAD_CROSS);
    int abriu = o.estado == FLUXO_ONLINE;
    Fluxo_OnlineVoltou(&o);
    int voltou = o.estado == FLUXO_MENU && o.item == M_ONLINE;
    Fluxo_OnlineComecou(&o);
    int partida = o.estado == FLUXO_CARREGANDO && o.pediu == FLUXO_PARTIDA_ONLINE;
    int menu_linhas = 0;
    o.estado = FLUXO_MENU;
    for (int i = 0; i < 8; i++) menu_linhas += Fluxo_Linha(&o, i, t, sizeof t, &x, &y, &r, &gg, &b);
    if (!no_online || !abriu || !voltou || !partida || menu_linhas != 4) erros++;
    /* 17/11: o vídeo. Para o 480p fica em teste; sem o X em 10 s volta ao 480i; com o X fica */
    Fluxo v;
    Fluxo_Iniciar(&v, 0, 0);
    v.estado = FLUXO_OPCOES;
    v.item = O_VIDEO;
    Passo(&v, PAD_RIGHT);
    int em_teste = v.op.video == 1 && v.video_teste == FLUXO_VIDEO_TESTE;
    for (int k = 0; k < FLUXO_VIDEO_TESTE; k++) Fluxo_Quadro(&v, 0);
    int voltou_480i = v.op.video == 0 && v.video_teste == 0 && v.opcoes_mudaram;
    Passo(&v, PAD_RIGHT);
    Passo(&v, PAD_CROSS);
    for (int k = 0; k < FLUXO_VIDEO_TESTE + 10; k++) Fluxo_Quadro(&v, 0);
    int ficou_480p = v.op.video == 1 && v.video_teste == 0 && v.estado == FLUXO_OPCOES;
    int video_ok = em_teste && voltou_480i && ficou_480p;
    if (!video_ok) erros++;

    snprintf(msg, (size_t)max, "o roteiro sem save: TITULO>%s>JOGO (comecar), musica %d; com save: o menu no Continuar e continuar; limites musica %d posicao %d; %d linhas nas opcoes; os itens novos (texto, idioma, mono, botoes, pausa) %s; online %s; o video 480p em teste, de volta ao 480i sem o X e mantido com o X %s",
             caminho, f.op.musica, h.op.musica, h.op.tela_x, linhas, novos_ok ? "ok" : "ERRO", no_online && abriu && voltou && partida && menu_linhas == 4 ? "ok" : "ERRO",
             video_ok ? "ok" : "ERRO");
    return erros == 0;
}
